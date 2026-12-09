using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Cliente.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// Sugerencia 1617 (09/12/26): la pantalla de Eventos separa «En curso» (de hoy en adelante, el más cercano primero) de
    /// «Pasados» (del más reciente al más antiguo). Un evento pasa a «Pasados» al día siguiente de su fecha. Por defecto se abre
    /// «En curso» y lo de abajo (inscritos, asistencia…) sirve para las dos.
    /// </summary>
    [TestClass]
    public class EventosPestanasEnCursoPasadosTests
    {
        private static readonly DateTime Hoy = new(2026, 12, 9);

        private static EventoModel Evento(int id, DateTime fecha, string titulo = null, bool activo = true) =>
            new() { Id = id, Empresa = "1", Titulo = titulo ?? "Evento " + id, Fecha = fecha, Almacen = "REI", Activo = activo };

        private static List<int> Ids(IEnumerable<EventoModel> lista) => lista.Select(e => e.Id).ToList();

        // ---------------- La regla ----------------

        [TestMethod]
        public void ElDeHoy_SigueEnCurso_AunqueYaHayaEmpezado()
        {
            var deHoy = Evento(1, Hoy.AddHours(10));

            Assert.IsFalse(ReglasPestanasEventos.EsPasado(deHoy, Hoy.AddHours(23).AddMinutes(59)));
            Assert.AreEqual(ReglasPestanasEventos.PESTANA_EN_CURSO, ReglasPestanasEventos.Pestana(deHoy, Hoy.AddHours(23)));
        }

        [TestMethod]
        public void ElDeAyer_EsPasado_DesdeLasCeroHoras()
        {
            var deAyer = Evento(1, Hoy.AddDays(-1).AddHours(18));

            Assert.IsTrue(ReglasPestanasEventos.EsPasado(deAyer, Hoy));
            Assert.AreEqual(ReglasPestanasEventos.PESTANA_PASADOS, ReglasPestanasEventos.Pestana(deAyer, Hoy));
        }

        [TestMethod]
        public void EnCurso_ElMasCercanoPrimero_YAIgualFechaPorTitulo()
        {
            var lista = new List<EventoModel>
            {
                Evento(1, Hoy.AddDays(10)), Evento(2, Hoy, "Uñas"), Evento(3, Hoy.AddDays(-3)), Evento(4, Hoy, "Antiedad"),
                Evento(5, Hoy.AddDays(2))
            };

            CollectionAssert.AreEqual(new List<int> { 4, 2, 5, 1 }, Ids(ReglasPestanasEventos.EnCurso(lista, Hoy)));
        }

        [TestMethod]
        public void Pasados_DelMasRecienteAlMasAntiguo()
        {
            var lista = new List<EventoModel>
            {
                Evento(1, Hoy.AddDays(-30)), Evento(2, Hoy.AddDays(-1)), Evento(3, Hoy), Evento(4, Hoy.AddDays(-7)), Evento(5, Hoy.AddDays(4))
            };

            CollectionAssert.AreEqual(new List<int> { 2, 4, 1 }, Ids(ReglasPestanasEventos.Pasados(lista, Hoy)));
        }

        [TestMethod]
        public void Activo_NoCuenta_SoloLaFecha()
        {
            var lista = new List<EventoModel> { Evento(1, Hoy.AddDays(5), activo: false), Evento(2, Hoy.AddDays(-5), activo: true) };

            CollectionAssert.AreEqual(new List<int> { 1 }, Ids(ReglasPestanasEventos.EnCurso(lista, Hoy)));
            CollectionAssert.AreEqual(new List<int> { 2 }, Ids(ReglasPestanasEventos.Pasados(lista, Hoy)));
        }

        [TestMethod]
        public void SinLista_OConNulos_NoFalla()
        {
            Assert.AreEqual(0, ReglasPestanasEventos.EnCurso(null, Hoy).Count);
            Assert.AreEqual(0, ReglasPestanasEventos.Pasados(null, Hoy).Count);
            var conNulo = new List<EventoModel> { null, Evento(1, Hoy) };
            CollectionAssert.AreEqual(new List<int> { 1 }, Ids(ReglasPestanasEventos.EnCurso(conNulo, Hoy)));
            Assert.AreEqual(0, ReglasPestanasEventos.Pasados(conNulo, Hoy).Count);
            Assert.IsFalse(ReglasPestanasEventos.EsPasado(null, Hoy));
        }

        [TestMethod]
        public void DePestana_CualquierOtroNumero_EsEnCurso()
        {
            var lista = new List<EventoModel> { Evento(1, Hoy.AddDays(1)), Evento(2, Hoy.AddDays(-1)) };

            CollectionAssert.AreEqual(new List<int> { 1 }, Ids(ReglasPestanasEventos.DePestana(lista, 7, Hoy)));
            CollectionAssert.AreEqual(new List<int> { 2 }, Ids(ReglasPestanasEventos.DePestana(lista, ReglasPestanasEventos.PESTANA_PASADOS, Hoy)));
        }

        // ---------------- El ViewModel ----------------

        private readonly IEventosService eventos = A.Fake<IEventosService>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();

        public EventosPestanasEnCursoPasadosTests()
        {
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)).Returns(true);
            A.CallTo(() => configuracion.leerParametro(A<string>.Ignored, Parametros.Claves.AlmacenPedidoVta)).Returns("REI");
            A.CallTo(() => eventos.LeerInscripciones(A<int>.Ignored)).Returns(new List<InscripcionEventoModel>());
        }

        private async Task<MantenimientoEventosViewModel> Mantenimiento(params EventoModel[] lista)
        {
            // Como la API: de hoy en adelante primero y luego los pasados.
            A.CallTo(() => eventos.LeerEventos(false)).ReturnsLazily(() => lista.ToList());
            var vm = new MantenimientoEventosViewModel(eventos, configuracion, dialogos) { Ahora = () => Hoy.AddHours(12) };
            await vm.CargarAsync();
            return vm;
        }

        [TestMethod]
        public async Task PorDefecto_SeAbreEnCurso_ConLosDeHoyEnAdelante()
        {
            var vm = await Mantenimiento(Evento(1, Hoy), Evento(2, Hoy.AddDays(3)), Evento(3, Hoy.AddDays(-1)), Evento(4, Hoy.AddDays(-20)));

            Assert.AreEqual(ReglasPestanasEventos.PESTANA_EN_CURSO, vm.PestanaSeleccionada);
            CollectionAssert.AreEqual(new List<int> { 1, 2 }, Ids(vm.EventosVisibles));
            Assert.AreEqual("En curso (2)", vm.TextoPestanaEnCurso);
            Assert.AreEqual("Pasados (2)", vm.TextoPestanaPasados);
            Assert.AreEqual(4, vm.Eventos.Count, "Eventos sigue teniendo todos");
            A.CallTo(() => eventos.LeerEventos(false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task EnPasados_DelMasRecienteAlMasAntiguo()
        {
            var vm = await Mantenimiento(Evento(1, Hoy), Evento(3, Hoy.AddDays(-20)), Evento(4, Hoy.AddDays(-1)));

            vm.PestanaSeleccionada = ReglasPestanasEventos.PESTANA_PASADOS;

            CollectionAssert.AreEqual(new List<int> { 4, 3 }, Ids(vm.EventosVisibles));
        }

        [TestMethod]
        public async Task AlCambiarDePestana_ElSeleccionadoDeLaOtraDejaDeEstarlo_YElDeLaMismaSeQueda()
        {
            var vm = await Mantenimiento(Evento(1, Hoy.AddDays(1)), Evento(2, Hoy.AddDays(-1)));
            vm.Seleccionado = vm.EventosVisibles.Single();

            vm.PestanaSeleccionada = ReglasPestanasEventos.PESTANA_PASADOS;
            Assert.IsNull(vm.Seleccionado);

            vm.Seleccionado = vm.EventosVisibles.Single();
            vm.PestanaSeleccionada = ReglasPestanasEventos.PESTANA_PASADOS;
            Assert.AreEqual(2, vm.Seleccionado?.Id);
        }

        [TestMethod]
        public async Task UnPasadoSeleccionado_SigueCargandoSusInscritos()
        {
            var vm = await Mantenimiento(Evento(1, Hoy.AddDays(1)), Evento(2, Hoy.AddDays(-1)));
            vm.PestanaSeleccionada = ReglasPestanasEventos.PESTANA_PASADOS;

            vm.Seleccionado = vm.EventosVisibles.Single();
            await vm.CargarInscripcionesAsync();

            A.CallTo(() => eventos.LeerInscripciones(2)).MustHaveHappened();
        }

        [TestMethod]
        public async Task ElegirDesdeElCodigoUnoDeLaOtraPestana_PasaASuPestana()
        {
            var vm = await Mantenimiento(Evento(1, Hoy.AddDays(1)), Evento(2, Hoy.AddDays(-1)));

            vm.Seleccionado = vm.Eventos.Single(e => e.Id == 2);

            Assert.AreEqual(ReglasPestanasEventos.PESTANA_PASADOS, vm.PestanaSeleccionada);
            Assert.AreEqual(2, vm.Seleccionado?.Id);
            CollectionAssert.Contains(vm.EventosVisibles, vm.Seleccionado);
        }

        [TestMethod]
        public async Task AlRecargar_ElSeleccionadoSigueYSuPestanaTambien()
        {
            var vm = await Mantenimiento(Evento(1, Hoy.AddDays(1)), Evento(2, Hoy.AddDays(-1)));
            vm.PestanaSeleccionada = ReglasPestanasEventos.PESTANA_PASADOS;
            vm.Seleccionado = vm.EventosVisibles.Single();

            await vm.CargarAsync();

            Assert.AreEqual(ReglasPestanasEventos.PESTANA_PASADOS, vm.PestanaSeleccionada);
            Assert.AreEqual(2, vm.Seleccionado?.Id);
        }

        [TestMethod]
        public async Task AlDiaSiguiente_UnaRecargaLoPasaAPasados()
        {
            DateTime ahora = Hoy.AddHours(12);
            A.CallTo(() => eventos.LeerEventos(false)).ReturnsLazily(() => new List<EventoModel> { Evento(1, Hoy) });
            var vm = new MantenimientoEventosViewModel(eventos, configuracion, dialogos) { Ahora = () => ahora };
            await vm.CargarAsync();
            CollectionAssert.AreEqual(new List<int> { 1 }, Ids(vm.EventosVisibles));

            ahora = Hoy.AddDays(1).AddHours(8);
            await vm.CargarAsync();

            Assert.AreEqual(0, vm.EventosVisibles.Count);
            Assert.AreEqual("Pasados (1)", vm.TextoPestanaPasados);
        }
    }
}

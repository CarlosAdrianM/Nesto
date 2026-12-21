using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Novedad 1743 (21/12/26): «Abrir seguimiento» enseña los pasos del envío dentro de Nesto (GET api/EnviosAgencias/{id}/Seguimiento) y
    /// solo abre el navegador si la agencia no los da o la API no contesta. La API va con fakes; el navegador, también.
    /// </summary>
    [TestClass]
    public class MostradorSeguimientoEnvioTests
    {
        private const string ENLACE = "https://www.cttexpress.com/localizador-de-envios?sc=0082800082809800807576";

        private static (MostradorSeguimientoEnvio mostrador, IServicioDialogos dialogos, List<string> abiertos) Mostrador(Func<int, Task<SeguimientoEnvio>> leer,
            List<Exception> errores = null)
        {
            var dialogos = A.Fake<IServicioDialogos>();
            var abiertos = new List<string>();
            var mostrador = new MostradorSeguimientoEnvio(leer, dialogos, errores == null ? (Action<Exception>)null : errores.Add)
            {
                AbrirEnNavegador = abiertos.Add
            };
            return (mostrador, dialogos, abiertos);
        }

        [TestMethod]
        public void Contrato_RutaYMismosNombresQueElServidor()
        {
            Assert.AreEqual("EnviosAgencias/252300/Seguimiento", ServicioSeguimientoEnvios.Ruta(252300));
            CollectionAssert.AreEqual(new[] { "Agencia", "AgenciaConsultada", "CodigoSeguimiento", "Estado", "Eventos", "Mensaje", "NombreAgencia", "Numero", "TieneEventos", "Url" },
                typeof(SeguimientoEnvio).GetProperties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
            CollectionAssert.AreEqual(new[] { "Descripcion", "Detalle", "Estado", "Fecha", "Lugar" },
                typeof(EventoSeguimientoEnvio).GetProperties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        }

        [TestMethod]
        public void DeRespuesta_LeeLosPasos()
        {
            SeguimientoEnvio s = ServicioSeguimientoEnvios.DeRespuesta(
                "{\"Numero\":252300,\"Agencia\":13,\"NombreAgencia\":\"CTT\",\"CodigoSeguimiento\":\"0082800082809800807576\",\"Estado\":1," +
                "\"Url\":\"" + ENLACE + "\",\"TieneEventos\":true,\"AgenciaConsultada\":true,\"Eventos\":[{\"Fecha\":\"2026-12-19T10:20:00\"," +
                "\"Descripcion\":\"EN REPARTO\",\"Detalle\":null,\"Lugar\":null,\"Estado\":1}],\"Mensaje\":null}");

            Assert.IsTrue(s.TieneEventos);
            Assert.AreEqual("EN REPARTO", s.Eventos.Single().Descripcion);
            Assert.AreEqual(new DateTime(2026, 12, 19, 10, 20, 0), s.Eventos[0].Fecha);
            Assert.AreEqual((short?)1, s.Eventos[0].Estado);
            Assert.IsNull(ServicioSeguimientoEnvios.DeRespuesta(""));
        }

        [TestMethod]
        public async Task ConPasos_AbreLaVentanaYNoElNavegador()
        {
            var seguimiento = new SeguimientoEnvio { Numero = 252300, TieneEventos = true, AgenciaConsultada = true, Url = ENLACE,
                Eventos = new List<EventoSeguimientoEnvio> { new EventoSeguimientoEnvio { Descripcion = "EN REPARTO" } } };
            var (mostrador, dialogos, abiertos) = Mostrador(n => Task.FromResult(seguimiento));
            ParametrosDialogo parametros = null;
            A.CallTo(() => dialogos.ShowDialog(SeguimientoEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string n, ParametrosDialogo p, Action<ResultadoDialogo> c) => parametros = p);

            await mostrador.Mostrar(252300, ENLACE, "933000");

            Assert.IsNotNull(parametros);
            Assert.AreSame(seguimiento, parametros.GetValue<SeguimientoEnvio>(SeguimientoEnvioDialogViewModel.PARAMETRO_SEGUIMIENTO));
            Assert.AreEqual("933000", parametros.GetValue<string>(SeguimientoEnvioDialogViewModel.PARAMETRO_PEDIDO));
            Assert.AreEqual(0, abiertos.Count);
        }

        [TestMethod]
        public async Task AgenciaConsultadaSinPasos_LaVentanaConElMotivoNoElNavegadorACiegas()
        {
            var (mostrador, dialogos, abiertos) = Mostrador(n => Task.FromResult(new SeguimientoEnvio
            {
                Numero = n, AgenciaConsultada = true, Mensaje = "CTT no permite más consultas ahora mismo. Vuelva a intentarlo en unos minutos."
            }));

            await mostrador.Mostrar(252300, ENLACE, "933000");

            A.CallTo(() => dialogos.ShowDialog(SeguimientoEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, abiertos.Count);
        }

        [TestMethod]
        public async Task AgenciaSinHistorial_AbreElEnlaceComoAntes()
        {
            var (mostrador, dialogos, abiertos) = Mostrador(n => Task.FromResult(new SeguimientoEnvio
            {
                Numero = n, Mensaje = "Esta agencia no da el detalle del seguimiento: se abre su página.", Url = "https://otra"
            }));

            await mostrador.Mostrar(252300, ENLACE, "933000");

            CollectionAssert.AreEqual(new[] { ENLACE }, abiertos, "El enlace de la fila, como antes");
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ApiAnteriorOFalla_AbreElEnlaceYRegistraElError()
        {
            var errores = new List<Exception>();
            var (anterior, _, abiertosAnterior) = Mostrador(n => Task.FromResult<SeguimientoEnvio>(null));
            var (caida, _, abiertosCaida) = Mostrador(n => throw new InvalidOperationException("500"), errores);

            await anterior.Mostrar(252300, ENLACE, null);
            await caida.Mostrar(252300, ENLACE, null);

            CollectionAssert.AreEqual(new[] { ENLACE }, abiertosAnterior);
            CollectionAssert.AreEqual(new[] { ENLACE }, abiertosCaida);
            Assert.AreEqual(1, errores.Count);
        }

        [TestMethod]
        public async Task SinNumeroDeEnvio_NoPreguntaALaApi()
        {
            bool preguntado = false;
            var (mostrador, _, abiertos) = Mostrador(n => { preguntado = true; return Task.FromResult<SeguimientoEnvio>(null); });

            await mostrador.Mostrar(0, ENLACE, null);

            Assert.IsFalse(preguntado);
            CollectionAssert.AreEqual(new[] { ENLACE }, abiertos);
        }

        [TestMethod]
        public async Task SinEnlaceNiPasos_LoDiceEnVezDeAbrirNada()
        {
            var (mostrador, dialogos, abiertos) = Mostrador(n => Task.FromResult(new SeguimientoEnvio { Numero = n }));

            await mostrador.Mostrar(252300, " ", null);

            Assert.AreEqual(0, abiertos.Count);
            A.CallTo(() => dialogos.ShowNotification(SeguimientoEnvioDialogViewModel.TITULO, "Este envío no tiene enlace de seguimiento.")).MustHaveHappenedOnceExactly();
        }

        // ---- La ventana ----

        private static SeguimientoEnvioDialogViewModel Ventana(SeguimientoEnvio seguimiento, string enlace = ENLACE, string pedido = "933000")
        {
            var vm = new SeguimientoEnvioDialogViewModel();
            vm.OnDialogOpened(MostradorSeguimientoEnvio.Parametros(seguimiento, enlace, pedido));
            return vm;
        }

        [TestMethod]
        public void Ventana_CabeceraYPasosEnTexto()
        {
            var vm = Ventana(new SeguimientoEnvio
            {
                Numero = 252300, NombreAgencia = "CTT", CodigoSeguimiento = "0082800082809800807576", Estado = 3, TieneEventos = true,
                Eventos = new List<EventoSeguimientoEnvio>
                {
                    new EventoSeguimientoEnvio { Fecha = new DateTime(2026, 12, 19, 10, 12, 0), Descripcion = "REPARTO FALLIDO", Detalle = "Ausente", Lugar = "Madrid" },
                    new EventoSeguimientoEnvio { Descripcion = " " }
                }
            });

            Assert.AreEqual("Envío 252300 (pedido 933000)", vm.Cabecera);
            Assert.AreEqual("CTT", vm.Agencia);
            Assert.AreEqual("0082800082809800807576", vm.CodigoSeguimiento);
            Assert.AreEqual("Incidentado", vm.Estado);
            Assert.AreEqual(2, vm.Pasos.Count);
            Assert.AreEqual("19/12/2026 10:12", vm.Pasos[0].Fecha);
            Assert.AreEqual("Ausente · Madrid", vm.Pasos[0].Detalle);
            Assert.AreEqual("-", vm.Pasos[1].Fecha);
            Assert.AreEqual("-", vm.Pasos[1].Descripcion);
            Assert.IsTrue(vm.HayPasos);
            Assert.IsFalse(vm.HayMensaje);
        }

        [TestMethod]
        public void Ventana_SinPasos_ElMotivo()
        {
            var vm = Ventana(new SeguimientoEnvio { Numero = 252300, AgenciaConsultada = true, Mensaje = "CTT no encuentra todavía este envío." }, pedido: null);

            Assert.AreEqual("Envío 252300", vm.Cabecera);
            Assert.IsFalse(vm.HayPasos);
            Assert.AreEqual("CTT no encuentra todavía este envío.", vm.Mensaje);
            Assert.AreEqual("-", vm.Agencia);
        }

        [TestMethod]
        public void Ventana_CopiarYAbrirElEnlace()
        {
            var vm = Ventana(new SeguimientoEnvio { Numero = 252300, TieneEventos = true, Url = null });
            var copiados = new List<string>();
            var abiertos = new List<string>();
            vm.CopiarAlPortapapeles = copiados.Add;
            vm.AbrirEnNavegador = abiertos.Add;

            Assert.IsTrue(vm.HayEnlace, "Sin Url de la API, el enlace de la fila");
            vm.CopiarEnlaceCommand.Execute(null);
            vm.AbrirEnNavegadorCommand.Execute(null);

            CollectionAssert.AreEqual(new[] { ENLACE }, copiados);
            CollectionAssert.AreEqual(new[] { ENLACE }, abiertos);
            Assert.AreEqual(SeguimientoEnvioDialogViewModel.MENSAJE_COPIADO, vm.Aviso);
        }

        [TestMethod]
        public void Ventana_SinEnlace_LosBotonesNoSePueden()
        {
            var vm = Ventana(new SeguimientoEnvio { Numero = 252300, TieneEventos = true }, enlace: null);

            Assert.IsFalse(vm.HayEnlace);
            Assert.IsFalse(vm.CopiarEnlaceCommand.CanExecute(null));
            Assert.IsFalse(vm.AbrirEnNavegadorCommand.CanExecute(null));
        }

        [TestMethod]
        public void Ventana_SinParametros_NoRevienta()
        {
            var vm = new SeguimientoEnvioDialogViewModel();

            vm.OnDialogOpened(null);

            Assert.AreEqual("Envío 0", vm.Cabecera);
            Assert.IsFalse(vm.HayPasos);
        }
    }
}

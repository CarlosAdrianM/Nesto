using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Rapports;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RapportsTests
{
    /// <summary>
    /// Sugerencia 1628 (Carlos 10/12/26): en «Lista de Rapports», buscar una palabra trae por defecto los rapports de los clientes de quien
    /// busca (lo decide la API con el token). Quien puede ver los de todos tiene el interruptor «Ver rapports de todos los vendedores»,
    /// que se recuerda en el parámetro RapportsVerTodosLosVendedores. Con la API anterior, como siempre.
    /// </summary>
    [TestClass]
    public class RapportsFiltradosAlcanceTests
    {
        private IRapportService _servicio;
        private IConfiguracion _configuracion;
        private IServicioDialogos _dialogos;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IRapportService>();
            A.CallTo(() => _servicio.cargarListaRapports(A<string>._, A<DateTime>._))
                .Returns(Task.FromResult(new ObservableCollection<SeguimientoClienteDTO> { new SeguimientoClienteDTO { Id = 1 } }));
            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, A<bool>._))
                .Returns(Task.FromResult(new ObservableCollection<SeguimientoClienteDTO> { new SeguimientoClienteDTO { Id = 9 } }));
            _configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => _configuracion.usuario).Returns("usuario.prueba");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.Vendedor)).Returns(Task.FromResult("AA"));
            _dialogos = A.Fake<IServicioDialogos>();
        }

        private void ApiDice(bool? puede) => A.CallTo(() => _servicio.PuedeVerRapportsTodosLosVendedores()).Returns(Task.FromResult(puede));

        private void Preferencia(string valor) => A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.RapportsVerTodosLosVendedores))
            .Returns(Task.FromResult(valor));

        private ListaRapportsViewModel Nuevo() =>
            new ListaRapportsViewModel(A.Fake<IServicioNavegacion>(), _configuracion, _servicio, _dialogos, new WeakReferenceMessenger(),
                A.Fake<IServicioSugerenciasProductos>());

        private static async Task Buscar(ListaRapportsViewModel vm, string texto)
        {
            vm.Filtro = texto;
            await vm.UltimaBusqueda;
        }

        [TestMethod]
        public async Task PorDefecto_SoloLosDeSusClientes_YSinInterruptorSiNoPuede()
        {
            ApiDice(false);
            var vm = Nuevo();

            await Buscar(vm, "presoterapia");

            A.CallTo(() => _servicio.BuscarRapportsConAlcance("presoterapia", false)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.cargarListaRapportsFiltrada(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.PuedeVerTodosLosVendedores);
            Assert.AreEqual(9, vm.listaRapports.Single().Id);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.RapportsVerTodosLosVendedores)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task SinPermiso_NiConLaPreferenciaGuardadaEnUno_SePidenTodos()
        {
            ApiDice(false);
            Preferencia("1");
            var vm = Nuevo();

            await Buscar(vm, "presoterapia");

            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, true)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConPermiso_ElInterruptorSale_YRecuerdaLaPreferencia_SinVolverAGuardarla()
        {
            ApiDice(true);
            Preferencia("1");
            var vm = Nuevo();

            await vm.CargarListaRapportsAsync(); // al abrir la pantalla
            Assert.IsTrue(vm.PuedeVerTodosLosVendedores);
            Assert.IsTrue(vm.VerTodosLosVendedores);

            await Buscar(vm, "presoterapia");

            A.CallTo(() => _servicio.BuscarRapportsConAlcance("presoterapia", true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _configuracion.GuardarParametro(A<string>._, Parametros.Claves.RapportsVerTodosLosVendedores, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.PuedeVerRapportsTodosLosVendedores()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ConPermiso_SinFila_SaleDesmarcado()
        {
            ApiDice(true);
            Preferencia(null);
            var vm = Nuevo();

            await Buscar(vm, "presoterapia");

            Assert.IsFalse(vm.VerTodosLosVendedores);
            A.CallTo(() => _servicio.BuscarRapportsConAlcance("presoterapia", false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task AlCambiarElInterruptor_SeGuarda_YSeVuelveABuscar()
        {
            ApiDice(true);
            Preferencia("0");
            var vm = Nuevo();
            await Buscar(vm, "presoterapia");

            vm.VerTodosLosVendedores = true;
            await vm.UltimaBusqueda;

            A.CallTo(() => _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.RapportsVerTodosLosVendedores, "1"))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.BuscarRapportsConAlcance("presoterapia", true)).MustHaveHappenedOnceExactly();

            vm.VerTodosLosVendedores = false;
            await vm.UltimaBusqueda;

            A.CallTo(() => _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.RapportsVerTodosLosVendedores, "0"))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.BuscarRapportsConAlcance("presoterapia", false)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task AlCambiarElInterruptor_SinPalabra_NoBusca()
        {
            ApiDice(true);
            var vm = Nuevo();
            await vm.CargarListaRapportsAsync();

            vm.VerTodosLosVendedores = true;
            await vm.UltimaBusqueda;

            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task SinTexto_VuelveLaListaDelDia_EnVezDePedirTodosLosRapports()
        {
            ApiDice(false);
            var vm = Nuevo();

            await Buscar(vm, "");

            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.cargarListaRapportsFiltrada(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.cargarListaRapports(A<string>._, A<DateTime>._)).MustHaveHappened();
            Assert.AreEqual(1, vm.listaRapports.Single().Id);
        }

        [TestMethod]
        public async Task ApiAnterior_ComoSiempre_ConElParametroDeVerClientesDeTodos()
        {
            ApiDice(null);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.PermitirVerClientesTodosLosVendedores)).Returns(Task.FromResult("0"));
            var vm = Nuevo();
            vm.vendedor = "AA";

            await Buscar(vm, "presoterapia");

            A.CallTo(() => _servicio.cargarListaRapportsFiltrada("AA", "presoterapia")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, A<bool>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.PuedeVerTodosLosVendedores);
        }

        [TestMethod]
        public async Task SiLaApiNoDeja_SeEnsenaSuMensaje()
        {
            ApiDice(false);
            A.CallTo(() => _servicio.BuscarRapportsConAlcance(A<string>._, A<bool>._))
                .ThrowsAsync(new Exception("No tiene permiso para ver los rapports de todos los vendedores. Busque en los de sus clientes."));
            var vm = Nuevo();

            await Buscar(vm, "presoterapia");

            A.CallTo(() => _dialogos.ShowError("No tiene permiso para ver los rapports de todos los vendedores. Busque en los de sus clientes."))
                .MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaOcupado);
        }

        // ---------- El servicio ----------

        private sealed class RespuestaFija : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public HttpRequestMessage Peticion { get; private set; }

            public RespuestaFija(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                return Task.FromResult(new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo) });
            }
        }

        private static RapportService Servicio(RespuestaFija handler)
        {
            var factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("http://localhost/api/") });
            return new RapportService(A.Fake<IConfiguracion>(), null, A.Fake<IServicioAutenticacion>(), factory);
        }

        [TestMethod]
        public void Url_SinVendedor_ConLaPalabraEscapada()
        {
            Assert.AreEqual("SeguimientosClientes?filtro=presoterapia%20facial&todosLosVendedores=false",
                RapportService.UrlRapportsFiltrados(" presoterapia facial ", false));
            Assert.AreEqual("SeguimientosClientes?filtro=a%26b&todosLosVendedores=true", RapportService.UrlRapportsFiltrados("a&b", true));
        }

        [TestMethod]
        public async Task Servicio_Buscar_LeeLaLista()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, "[{\"Id\":5,\"Cliente\":\"100\"}]");

            ObservableCollection<SeguimientoClienteDTO> lista = await Servicio(handler).BuscarRapportsConAlcance("presoterapia", false);

            Assert.AreEqual(5, lista.Single().Id);
            Assert.AreEqual("/api/SeguimientosClientes", handler.Peticion.RequestUri.AbsolutePath);
            StringAssert.Contains(handler.Peticion.RequestUri.Query, "todosLosVendedores=false");
        }

        [TestMethod]
        public async Task Servicio_Buscar_403_LanzaConElMensajeDeLaApi()
        {
            var handler = new RespuestaFija(HttpStatusCode.Forbidden, "{\"Message\":\"No tiene permiso.\"}");

            Exception ex = await Assert.ThrowsExceptionAsync<Exception>(() => Servicio(handler).BuscarRapportsConAlcance("presoterapia", true));

            Assert.AreEqual("No tiene permiso.", ex.Message);
        }

        [DataTestMethod]
        [DataRow(HttpStatusCode.OK, "true", true)]
        [DataRow(HttpStatusCode.OK, "false", false)]
        [DataRow(HttpStatusCode.NotFound, "", null)]
        [DataRow(HttpStatusCode.BadRequest, "{}", null)]
        public async Task Servicio_PuedeVerTodos(HttpStatusCode codigo, string cuerpo, bool? esperado)
        {
            var handler = new RespuestaFija(codigo, cuerpo);

            bool? puede = await Servicio(handler).PuedeVerRapportsTodosLosVendedores();

            Assert.AreEqual(esperado, puede);
            Assert.AreEqual("/api/SeguimientosClientes/PuedeVerTodosLosVendedores", handler.Peticion.RequestUri.AbsolutePath);
        }
    }
}

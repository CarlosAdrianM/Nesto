using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    /// <summary>
    /// Carlos 11/12/26: «Crear albarán» solo lo pueden usar Compras, Administración, Dirección e Informática. Nesto pregunta UNA vez
    /// GET api/PedidosCompra/Albaran/PuedeCrear: false = el botón no se ve; si falla o la API no lo tiene, se ve como antes.
    /// Un 403 al crearlo enseña el mensaje de la API.
    /// </summary>
    [TestClass]
    [DoNotParallelize] // la respuesta del permiso se guarda en un estático del servicio
    public class PermisoCrearAlbaranPedidoCompraTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";
        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            PedidoCompraService.OlvidarPuedeCrearAlbaran();
        }

        [TestCleanup]
        public void Limpiar() => PedidoCompraService.OlvidarPuedeCrearAlbaran();

        private DetallePedidoCompraViewModel CrearVm() =>
            new DetallePedidoCompraViewModel(_servicio, _dialogos, A.Fake<IServicioNavegacion>(), null,
                A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());

        private static PedidoCompraDTO Pedido() => new PedidoCompraDTO
        {
            Empresa = "1",
            Id = 221022,
            Proveedor = "123",
            Lineas = new List<LineaPedidoCompraDTO>
            {
                new LineaPedidoCompraDTO { Id = 1, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "AAA", Cantidad = 5, PrecioUnitario = 10M }
            }
        };

        // ---------- ViewModel ----------

        [TestMethod]
        public void SinPermiso_ElBotonNoSeVeNiSePuedeUsar()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).Returns(Task.FromResult<bool?>(false));

            var vm = CrearVm();
            vm.Pedido = new PedidoCompraWrapper(Pedido(), _servicio);

            Assert.IsFalse(vm.PuedeCrearAlbaran);
            Assert.IsFalse(vm.CrearAlbaranCommand.CanExecute(null));
        }

        [TestMethod]
        public void ConPermiso_ElBotonSeVe()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).Returns(Task.FromResult<bool?>(true));

            var vm = CrearVm();
            vm.Pedido = new PedidoCompraWrapper(Pedido(), _servicio);

            Assert.IsTrue(vm.PuedeCrearAlbaran);
            Assert.IsTrue(vm.CrearAlbaranCommand.CanExecute(null));
        }

        [TestMethod]
        public void NoSeSabe_ElBotonSeVeComoAntes()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).Returns(Task.FromResult<bool?>(null));

            var vm = CrearVm();

            Assert.IsTrue(vm.PuedeCrearAlbaran);
        }

        [TestMethod]
        public void ElServicioLanza_ElBotonSeVeComoAntes()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).ThrowsAsync(new HttpRequestException("caída"));

            var vm = CrearVm();

            Assert.IsTrue(vm.PuedeCrearAlbaran);
        }

        [TestMethod]
        public void SePreguntaAlCrearElDetalle_NoAlCambiarDePedido()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).Returns(Task.FromResult<bool?>(true));

            var vm = CrearVm();
            vm.Pedido = new PedidoCompraWrapper(Pedido(), _servicio);
            vm.Pedido = new PedidoCompraWrapper(Pedido(), _servicio);

            A.CallTo(() => _servicio.PuedeCrearAlbaran()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Error403AlCrear_EnsenaElMensajeDeLaApi()
        {
            A.CallTo(() => _servicio.PuedeCrearAlbaran()).Returns(Task.FromResult<bool?>(null));
            const string MENSAJE = "El albarán de un pedido de compra solo lo pueden crear Compras, Administración y Dirección.";
            A.CallTo(() => _servicio.CrearAlbaran(A<string>._, A<int>._, A<PeticionAlbaranCompra>._))
                .ThrowsAsync(AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.Forbidden, "\"" + MENSAJE + "\""));
            var vm = CrearVm();
            vm.Pedido = new PedidoCompraWrapper(Pedido(), _servicio);

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains(MENSAJE))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void DesdeRespuesta_403ConElTextoDeLaApi()
        {
            AlbaranCompraApiException ex = AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.Forbidden,
                "\"El albarán de un pedido de compra solo lo pueden crear Compras, Administración y Dirección.\"");

            Assert.AreEqual("El albarán de un pedido de compra solo lo pueden crear Compras, Administración y Dirección.", ex.Message);
        }

        // ---------- Servicio ----------

        [TestMethod]
        public void Interpretar_TrueFalseYLoDemasNoSeSabe()
        {
            Assert.AreEqual(true, PedidoCompraService.InterpretarPuedeCrearAlbaran(true, "true"));
            Assert.AreEqual(false, PedidoCompraService.InterpretarPuedeCrearAlbaran(true, "false"));
            Assert.IsNull(PedidoCompraService.InterpretarPuedeCrearAlbaran(false, "{\"Message\":\"No HTTP resource was found\"}"));
            Assert.IsNull(PedidoCompraService.InterpretarPuedeCrearAlbaran(true, "\"hola\""));
            Assert.IsNull(PedidoCompraService.InterpretarPuedeCrearAlbaran(true, "<html>"));
            Assert.IsNull(PedidoCompraService.InterpretarPuedeCrearAlbaran(true, null));
        }

        private sealed class Respondedor : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public Respondedor(HttpStatusCode estado, string cuerpo) { _estado = estado; _cuerpo = cuerpo; }
            public List<Uri> Urls { get; } = new List<Uri>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri);
                return Task.FromResult(new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo) });
            }
        }

        private static PedidoCompraService Servicio(Respondedor respondedor)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(respondedor));
            return new PedidoCompraService(configuracion, autenticacion, fabrica);
        }

        [TestMethod]
        public async Task Servicio_PreguntaUnaVezPorSesion()
        {
            var respondedor = new Respondedor(HttpStatusCode.OK, "false");

            Assert.AreEqual(false, await Servicio(respondedor).PuedeCrearAlbaran());
            Assert.AreEqual(false, await Servicio(respondedor).PuedeCrearAlbaran());

            Assert.AreEqual(1, respondedor.Urls.Count);
            Assert.AreEqual(SERVIDOR + "PedidosCompra/Albaran/PuedeCrear", respondedor.Urls[0].ToString());
        }

        [TestMethod]
        public async Task Servicio_ApiAnterior404_NoSeSabeYNoSeGuarda()
        {
            var respondedor = new Respondedor(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found that matches the request URI.\"}");

            Assert.IsNull(await Servicio(respondedor).PuedeCrearAlbaran());
            Assert.IsNull(await Servicio(respondedor).PuedeCrearAlbaran());

            Assert.AreEqual(2, respondedor.Urls.Count);
        }
    }
}

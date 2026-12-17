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
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    /// <summary>Nesto#661: «Nuevo pedido» de compra, en blanco, con las condiciones del proveedor que da la API.</summary>
    [TestClass]
    public class PedidoCompraNuevoTests
    {
        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;
        private IServicioNavegacion _navegacion;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _navegacion = A.Fake<IServicioNavegacion>();
        }

        private ListaPedidosCompraViewModel CrearLista()
            => new ListaPedidosCompraViewModel(_servicio, _dialogos, new WeakReferenceMessenger()) { NavegacionAmbito = _navegacion };

        [TestMethod]
        public async Task NuevoPedido_ConProveedor_AbreElDetalleConElPedidoSinGrabar()
        {
            var pedido = new PedidoCompraDTO { Id = 0, Empresa = "1", Proveedor = "1252", FormaPago = "TRN", PlazosPago = "30D", Lineas = new List<LineaPedidoCompraDTO>() };
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns(" 1252 ");
            A.CallTo(() => _servicio.CargarPedidoNuevo("1", "1252")).Returns(Task.FromResult(pedido));
            ParametrosNavegacion recibidos = null;
            A.CallTo(() => _navegacion.RequestNavigate("DetallePedidoCompraRegion", "DetallePedidoCompraView", A<ParametrosNavegacion>._))
                .Invokes((string r, string d, ParametrosNavegacion p) => recibidos = p);

            await CrearLista().NuevoPedidoAsync();

            A.CallTo(() => _navegacion.QuitarVistas("DetallePedidoCompraRegion")).MustHaveHappened();
            Assert.IsNotNull(recibidos);
            Assert.AreSame(pedido, recibidos.GetValue<object>("PedidoParameter"));
            A.CallTo(() => _servicio.CrearPedido(A<PedidoCompraDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task NuevoPedido_SinProveedor_NoHaceNada()
        {
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns(null);

            await CrearLista().NuevoPedidoAsync();

            A.CallTo(() => _servicio.CargarPedidoNuevo(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task NuevoPedido_ProveedorSinCondiciones_EnsenaElMensajeYNoAbreNada()
        {
            const string mensaje = "El proveedor 1252 no tiene condiciones de pago. Póngale en su ficha la forma y los plazos de pago antes de hacerle un pedido.";
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns("1252");
            A.CallTo(() => _servicio.CargarPedidoNuevo("1", "1252")).ThrowsAsync(new PedidoCompraNuevoException(mensaje, HttpStatusCode.Conflict));

            await CrearLista().NuevoPedidoAsync();

            A.CallTo(() => _dialogos.ShowError(mensaje)).MustHaveHappened();
            A.CallTo(() => _navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void GuardarPedido_SinLineas_NoLlamaALaApiYLoDice()
        {
            var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, _navegacion, null, A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
            vm.Pedido = new PedidoCompraWrapper(new PedidoCompraDTO { Empresa = "1", Proveedor = "1252", Lineas = new List<LineaPedidoCompraDTO>() }, _servicio);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);

            vm.GuardarPedidoCommand.Execute(null);

            A.CallTo(() => _dialogos.ShowError(TextosPedidoCompraNuevo.SIN_LINEAS)).MustHaveHappened();
            A.CallTo(() => _servicio.CrearPedido(A<PedidoCompraDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void MotivoNoGuardar_ConUnaLinea_SePuede()
        {
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { new LineaPedidoCompraDTO { TipoLinea = "0", Texto = "Nota" } } };

            Assert.IsNull(TextosPedidoCompraNuevo.MotivoNoGuardar(pedido));
        }

        [TestMethod]
        public void MensajeError_DeLaApi_ElMensajeDeUsted()
        {
            string json = "{\"error\":{\"code\":\"PROVEEDOR_SIN_CONDICIONES_PAGO\",\"message\":\"El proveedor 1252 no tiene condiciones de pago.\"}}";

            Assert.AreEqual("El proveedor 1252 no tiene condiciones de pago.", TextosPedidoCompraNuevo.MensajeError(HttpStatusCode.Conflict, json));
        }

        [TestMethod]
        public void MensajeError_ApiAnteriorSinLaRuta_LoDiceClaro()
        {
            string json = "{\"Message\":\"No HTTP resource was found that matches the request URI\"}";

            Assert.AreEqual(TextosPedidoCompraNuevo.MENSAJE_SIN_API, TextosPedidoCompraNuevo.MensajeError(HttpStatusCode.NotFound, json));
        }

        [TestMethod]
        public void Url_ConEmpresaYProveedor()
        {
            Assert.AreEqual("PedidosCompra/1/Nuevo?proveedor=1252", TextosPedidoCompraNuevo.Url("1 ", " 1252"));
        }
    }
}

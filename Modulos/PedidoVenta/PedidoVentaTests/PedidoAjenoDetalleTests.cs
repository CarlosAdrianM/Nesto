using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Permisos de los pedidos (NestoAPI, Carlos 02/12/26): con el control encendido, el PUT o el DELETE de un pedido ajeno da 403
    /// PEDIDO_AJENO con un mensaje de usted. Se enseña tal cual y lo tecleado no se pierde. (Hoy el control está en sombra: no llega.)
    /// </summary>
    [TestClass]
    public class PedidoAjenoDetalleTests
    {
        private const string MENSAJE = "El pedido 930001 es de DV y lo creó MJ: solo ellos, su jefe de equipo, las tiendas, Almacén, Administración o Dirección pueden modificarlo.";

        private static string JsonError(string mensaje = MENSAJE) =>
            "{\"error\":{\"code\":\"PEDIDO_AJENO\",\"message\":\"" + mensaje + "\"}}";

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = "15191",
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, fechaEntrega = new DateTime(2026, 12, 3) }
            }
        };

        [TestMethod]
        public void InterpretarRespuestaError_PedidoAjeno_ConElMensajeLimpio()
        {
            Exception ex = PedidoVentaService.InterpretarRespuestaError(JsonError());

            Assert.IsInstanceOfType(ex, typeof(PedidoAjenoException));
            Assert.AreEqual(MENSAJE, ex.Message, "Sin «[PEDIDO_AJENO]» delante");
        }

        [TestMethod]
        public async Task Detalle_AlGuardar_403PedidoAjeno_SeEnsenaTalCual_YNoSePierdeLoTecleado()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(new PedidoAjenoException(MENSAJE));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            vm.MarcarComoGuardado();
            vm.pedido.Model.comentarios = "Lo que ha tecleado"; // el cambio del usuario

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowError(MENSAJE)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>.That.Contains("modificado correctamente"))).MustNotHaveHappened();
            Assert.AreEqual("Lo que ha tecleado", vm.pedido.Model.comentarios);
            Assert.IsTrue(vm.TieneCambiosSinGuardar, "No se ha guardado: sigue pendiente de guardar");
        }

        [TestMethod]
        public async Task Detalle_AlBorrar_403PedidoAjeno_SeEnsenaTalCual()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.BorrarPedido(A<string>._, A<int>._, A<bool>._)).ThrowsAsync(new PedidoAjenoException(MENSAJE));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());

            await vm.BorrarPedidoAsync();

            A.CallTo(() => dialogos.ShowError(MENSAJE)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(vm.pedido);
        }

        private class RespuestaFija : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public RespuestaFija(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo) });
        }

        private static PedidoVentaService Servicio(RespuestaFija handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            return new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory);
        }

        [TestMethod]
        public async Task Servicio_ModificarPedido_403PedidoAjeno_LlegaSinEnvolver()
        {
            var ex = await Assert.ThrowsExceptionAsync<PedidoAjenoException>(() =>
                Servicio(new RespuestaFija(HttpStatusCode.Forbidden, JsonError())).modificarPedido(Pedido()));

            Assert.AreEqual(MENSAJE, ex.Message, "Sin «Error al modificar el pedido:» delante");
        }

        [TestMethod]
        public async Task Servicio_BorrarPedido_403PedidoAjeno_ConSuMensaje()
        {
            var ex = await Assert.ThrowsExceptionAsync<PedidoAjenoException>(() =>
                Servicio(new RespuestaFija(HttpStatusCode.Forbidden, JsonError())).BorrarPedido("1", 930001, false));

            Assert.AreEqual(MENSAJE, ex.Message);
        }
    }
}

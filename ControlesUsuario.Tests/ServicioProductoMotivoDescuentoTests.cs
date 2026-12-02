using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// 02/12/26 (caso del 01/12/26, un 20 % de Outlet «que yo no le he puesto»): GET api/Productos trae de dónde sale el descuento
    /// (MotivoDescuento/OrigenDescuento, en PascalCase aunque el resto vaya en minúscula) y la línea del pedido lo enseña.
    /// </summary>
    [TestClass]
    public class ServicioProductoMotivoDescuentoTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            private readonly string _json;
            public HandlerFalso(string json) => _json = json;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_json, Encoding.UTF8, "application/json") });
        }

        private static ServicioProducto CrearServicio(string json)
        {
            var factoria = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factoria.Crear()).ReturnsLazily(() =>
                new HttpClient(new HandlerFalso(json), disposeHandler: true) { BaseAddress = new Uri("http://api.local/api/") });
            return new ServicioProducto(A.Fake<IConfiguracion>(), null, factoria);
        }

        [TestMethod]
        public async Task ConMotivo_LlegaAlProductoDTO()
        {
            var sut = CrearServicio("{\"producto\":\"44709\",\"nombre\":\"CAZCARRA\",\"precio\":10,\"aplicarDescuento\":true,\"descuento\":0.2," +
                                    "\"iva\":\"G21\",\"MotivoDescuento\":\"Descuento por Outlet\",\"OrigenDescuento\":\"Outlet\"}");

            ProductoDTO producto = await sut.BuscarProducto("1", "44709", "15191", "0", 1);

            Assert.AreEqual(0.2M, producto.Descuento);
            Assert.AreEqual("Descuento por Outlet", producto.MotivoDescuento);
            Assert.AreEqual("Outlet", producto.OrigenDescuento);
        }

        [TestMethod]
        public async Task SinElCampo_ApiAnterior_Null()
        {
            var sut = CrearServicio("{\"producto\":\"44709\",\"nombre\":\"CAZCARRA\",\"precio\":10,\"aplicarDescuento\":true,\"descuento\":0.1,\"iva\":\"G21\"}");

            ProductoDTO producto = await sut.BuscarProducto("1", "44709", "15191", "0", 1);

            Assert.AreEqual(0.1M, producto.Descuento);
            Assert.IsNull(producto.MotivoDescuento);
            Assert.IsNull(producto.OrigenDescuento);
        }

        [TestMethod]
        public void AyudaMotivoDescuento_SoloConMotivo()
        {
            Assert.AreEqual("Descuento por Outlet: lo aplica el sistema solo, no es un error ni hay que quitarlo.",
                ProductoDTO.AyudaMotivoDescuento(" Descuento por Outlet "));
            Assert.IsNull(ProductoDTO.AyudaMotivoDescuento(null));
            Assert.IsNull(ProductoDTO.AyudaMotivoDescuento("  "));
        }
    }
}

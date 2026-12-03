using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoCompra;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    /// <summary>
    /// Nesto#639: PedidoCompraService pide el HttpClient a la fábrica común (token, reintentos de los GET y aviso de bloqueos).
    /// Lo demás igual: la dirección base de la configuración, la autorización de siempre y la misma ruta.
    /// </summary>
    [TestClass]
    public class FabricaApiPedidoCompraTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class Grabador : HttpMessageHandler
        {
            public List<Uri> Urls { get; } = new List<Uri>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
            }
        }

        [TestMethod]
        public async Task CargarPedido_PasaPorLaFabrica()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });

            await new PedidoCompraService(configuracion, autenticacion, fabrica).CargarPedido("1", 221012);

            A.CallTo(() => fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, grabador.Urls.Count);
            Assert.AreEqual(SERVIDOR + "PedidosCompra/PedidoCompra?empresa=1&pedido=221012", grabador.Urls[0].ToString());
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() =>
                new PedidoCompraService(configuracion, autenticacion).CargarPedido("1", 221012));
        }
    }
}

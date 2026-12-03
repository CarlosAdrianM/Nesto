using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.CanalesExternos.Services;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CanalesExternosTests
{
    /// <summary>
    /// Nesto#639: PoisonPillsService y CanalesExternosProductosService piden el HttpClient a la fábrica común (token, reintentos de
    /// los GET y aviso de bloqueos). Lo demás igual: la dirección base de la configuración, la autorización de siempre y la misma ruta.
    /// </summary>
    [TestClass]
    public class FabricaApiCanalesExternosTests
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
        public async Task PoisonPills_PasaPorLaFabrica()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });

            await new PoisonPillsService(configuracion, autenticacion, fabrica).ObtenerPoisonPillsAsync();

            A.CallTo(() => fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, grabador.Urls.Count);
            StringAssert.StartsWith(grabador.Urls[0].ToString(), SERVIDOR + "sync/poisonpills?");
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() =>
                new PoisonPillsService(configuracion, autenticacion).ObtenerPoisonPillsAsync());
        }
    }
}

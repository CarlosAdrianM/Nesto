using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Tests
{
    /// <summary>
    /// Nesto#639 (segunda tanda): las llamadas largas con su propio tiempo de espera (Mayor y 347 en PDF, importar leads) piden a la
    /// fábrica un cliente con ese tiempo y SIN reintentos: no se relanza un trabajo pesado ni se convierte su error en un tiempo agotado.
    /// Conservan el token y el aviso de bloqueos de la fábrica.
    /// </summary>
    [TestClass]
    public class ClienteApiFactorySinReintentosTests
    {
        private const string DIAGNOSTICO = "Puede estar bloqueado por: NUEVAVISION\\Santiago.";

        private sealed class TransporteFalso : HttpMessageHandler
        {
            private readonly Func<HttpResponseMessage> _responder;
            public int Llamadas;
            public string Autorizacion;

            public TransporteFalso(Func<HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                _ = Interlocked.Increment(ref Llamadas);
                Autorizacion = request.Headers.Authorization?.ToString();
                return Task.FromResult(_responder());
            }
        }

        private static HttpResponseMessage Error500ConBloqueo()
        {
            var respuesta = new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("{\"Message\":\"error\"}") };
            _ = respuesta.Headers.TryAddWithoutValidation(AvisoBloqueosHandler.CABECERA, Uri.EscapeDataString(DIAGNOSTICO));
            return respuesta;
        }

        [TestMethod]
        public async Task CadenaSinReintentos_GetCon500_UnSoloIntento_ConTokenYAvisoDeBloqueo()
        {
            var canal = new CanalAvisosBloqueo(() => new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), TimeSpan.Zero);
            var avisos = new List<string>();
            canal.BloqueoDetectado += (s, e) => avisos.Add(e.Diagnostico);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ObtenerTokenValidoAsync()).Returns("TOKEN");
            var transporte = new TransporteFalso(Error500ConBloqueo);
            var factoria = new ClienteApiFactory("http://localhost/", autenticacion, canal);
            var cliente = new HttpClient(factoria.CrearCadena(transporte, conReintentos: false)) { BaseAddress = new Uri("http://localhost/") };

            HttpResponseMessage respuesta = await cliente.GetAsync("api/Contabilidades/MayorPdf");

            Assert.AreEqual(HttpStatusCode.InternalServerError, respuesta.StatusCode, "La respuesta llega tal cual");
            Assert.AreEqual(1, transporte.Llamadas, "Sin reintentos");
            Assert.AreEqual("Bearer TOKEN", transporte.Autorizacion);
            CollectionAssert.AreEqual(new[] { DIAGNOSTICO }, avisos);
        }

        [TestMethod]
        public async Task CadenaNormal_GetCon500_SigueReintentando()
        {
            // Lo de siempre no cambia: el GET de Crear() se intenta 3 veces
            var canal = new CanalAvisosBloqueo(() => DateTime.UtcNow, TimeSpan.Zero);
            var transporte = new TransporteFalso(Error500ConBloqueo);
            var factoria = new ClienteApiFactory("http://localhost/", null, canal);
            var cliente = new HttpClient(factoria.CrearCadena(transporte)) { BaseAddress = new Uri("http://localhost/") };

            _ = await cliente.GetAsync("api/Bancos");

            Assert.AreEqual(3, transporte.Llamadas);
        }

        [TestMethod]
        public void CrearSinReintentos_ConSuTiempoDeEsperaYLaDireccionDeLaFabrica()
        {
            var factoria = new ClienteApiFactory("http://localhost/api/", null);

            using HttpClient cliente = factoria.CrearSinReintentos(TimeSpan.FromSeconds(120));

            Assert.AreEqual(TimeSpan.FromSeconds(120), cliente.Timeout);
            Assert.AreEqual(new Uri("http://localhost/api/"), cliente.BaseAddress);
        }

        [TestMethod]
        public void PorDefectoEnLaInterfaz_EsCrearConElTiempoDeEspera()
        {
            // Las fábricas de mentira de los tests que solo implementan Crear() siguen sirviendo
            IClienteApiFactory fabrica = new FabricaSoloCrear();

            using HttpClient cliente = fabrica.CrearSinReintentos(TimeSpan.FromMinutes(5));

            Assert.AreEqual(TimeSpan.FromMinutes(5), cliente.Timeout);
            Assert.AreEqual(new Uri("http://falsa/"), cliente.BaseAddress);
        }

        private sealed class FabricaSoloCrear : IClienteApiFactory
        {
            public HttpClient Crear() => new HttpClient { BaseAddress = new Uri("http://falsa/") };
        }
    }
}

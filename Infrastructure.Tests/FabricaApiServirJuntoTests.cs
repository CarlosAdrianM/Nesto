using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services.ServirJunto;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Tests
{
    /// <summary>
    /// Nesto#639 (segunda tanda): ServirJuntoService pide su HttpClient a la fábrica común (token y aviso de bloqueos; es un POST,
    /// no se reintenta). Lo demás igual: la dirección base de la configuración, la autorización de siempre, la misma ruta y el
    /// «puede desmarcar» si algo falla.
    /// </summary>
    [TestClass]
    public class FabricaApiServirJuntoTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public List<(HttpMethod Metodo, Uri Url)> Llamadas { get; } = new List<(HttpMethod, Uri)>();

            public Grabador(HttpStatusCode estado, string cuerpo)
            {
                _estado = estado;
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Llamadas.Add((request.Method, request.RequestUri));
                return Task.FromResult(new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo) });
            }
        }

        private static (ServirJuntoService, IClienteApiFactory, IServicioAutenticacion, Grabador) Crear(HttpStatusCode estado, string cuerpo, bool conFabrica = true)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });
            return (new ServirJuntoService(configuracion, autenticacion, conFabrica ? fabrica : null), fabrica, autenticacion, grabador);
        }

        [TestMethod]
        public async Task Validar_PasaPorLaFabrica_ConLaMismaRutaYAutorizacion()
        {
            var (servicio, fabrica, autenticacion, grabador) = Crear(HttpStatusCode.OK, "{\"PuedeDesmarcar\":false,\"Mensaje\":\"No hay stock\"}");

            ValidarServirJuntoResponse respuesta = await servicio.Validar("ALG", new List<ProductoBonificadoConCantidadRequest>(), new List<ProductoBonificadoConCantidadRequest>());

            A.CallTo(() => fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, grabador.Llamadas.Count);
            Assert.AreEqual(HttpMethod.Post, grabador.Llamadas[0].Metodo);
            Assert.AreEqual(new Uri(SERVIDOR + "PedidosVenta/ValidarServirJunto"), grabador.Llamadas[0].Url);
            Assert.IsFalse(respuesta.PuedeDesmarcar);
            Assert.AreEqual("No hay stock", respuesta.Mensaje);
        }

        [TestMethod]
        public async Task Validar_ConError_PuedeDesmarcarComoAntes()
        {
            var (servicio, _, _, grabador) = Crear(HttpStatusCode.InternalServerError, "{\"Message\":\"error\"}");

            ValidarServirJuntoResponse respuesta = await servicio.Validar("ALG", null, null);

            Assert.IsTrue(respuesta.PuedeDesmarcar);
            Assert.AreEqual(1, grabador.Llamadas.Count);
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_PuedeDesmarcarComoAntes()
        {
            var (servicio, fabrica, autenticacion, _) = Crear(HttpStatusCode.OK, "{}", conFabrica: false);
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            ValidarServirJuntoResponse respuesta = await servicio.Validar("ALG", null, null);

            Assert.IsTrue(respuesta.PuedeDesmarcar);
            A.CallTo(() => fabrica.Crear()).MustNotHaveHappened();
        }
    }
}

using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Tests
{
    /// <summary>
    /// Un 401 de la API por token caducado no llega al usuario: la cadena de ClienteApiFactory pide otro token y repite la llamada
    /// una sola vez, con la petición entera.
    /// </summary>
    [TestClass]
    public class RenovacionTokenTests
    {
        private sealed class Envio
        {
            public HttpMethod Metodo;
            public Uri Direccion;
            public string Token;
            public string Cuerpo;
            public string TipoContenido;
            public string CabeceraPropia;
        }

        /// <summary>Lee el cuerpo como la red (consumiéndolo) y contesta según el token.</summary>
        private sealed class ApiFalsa : HttpMessageHandler
        {
            private readonly Func<Envio, HttpStatusCode> _contestar;
            private readonly Action<HttpRequestMessage> _trasEnviar;
            public readonly List<Envio> Envios = new List<Envio>();

            public ApiFalsa(Func<Envio, HttpStatusCode> contestar, Action<HttpRequestMessage> trasEnviar = null)
            {
                _contestar = contestar;
                _trasEnviar = trasEnviar;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var envio = new Envio
                {
                    Metodo = request.Method,
                    Direccion = request.RequestUri,
                    Token = request.Headers.Authorization?.Parameter,
                    TipoContenido = request.Content?.Headers.ContentType?.ToString(),
                    CabeceraPropia = request.Headers.TryGetValues("X-Prueba", out IEnumerable<string> valores) ? valores.Single() : null
                };
                if (request.Content != null)
                {
                    using var destino = new MemoryStream();
                    await request.Content.CopyToAsync(destino, cancellationToken);
                    envio.Cuerpo = Encoding.UTF8.GetString(destino.ToArray());
                }
                Envios.Add(envio);
                _trasEnviar?.Invoke(request);
                return new HttpResponseMessage(_contestar(envio)) { RequestMessage = request };
            }
        }

        /// <summary>Un flujo que solo se puede leer una vez, como el de una descarga.</summary>
        private sealed class FlujoDeUnSoloUso : MemoryStream
        {
            public FlujoDeUnSoloUso(string texto) : base(Encoding.UTF8.GetBytes(texto)) { }
            public override bool CanSeek => false;
        }

        private static HttpStatusCode SoloAceptaElNuevo(Envio envio)
            => envio.Token == "NUEVO" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized;

        private static IServicioAutenticacion Autenticacion(string actual = "CADUCADO", string nuevo = "NUEVO")
        {
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ObtenerTokenValidoAsync()).Returns(actual);
            A.CallTo(() => autenticacion.RenovarTokenAsync(A<string>._)).Returns(nuevo);
            return autenticacion;
        }

        private static HttpClient Cliente(HttpMessageHandler api, IServicioAutenticacion autenticacion, bool conReintentos = true)
            => new HttpClient(new ClienteApiFactory("http://localhost/", autenticacion).CrearCadena(api, conReintentos))
            {
                BaseAddress = new Uri("http://localhost/")
            };

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task Con401_RenuevaElTokenYRepite_Devuelve200(bool conReintentos)
        {
            var api = new ApiFalsa(SoloAceptaElNuevo);
            IServicioAutenticacion autenticacion = Autenticacion();

            HttpResponseMessage respuesta = await Cliente(api, autenticacion, conReintentos).GetAsync("api/Bancos?x=1");

            Assert.AreEqual(HttpStatusCode.OK, respuesta.StatusCode);
            CollectionAssert.AreEqual(new[] { "CADUCADO", "NUEVO" }, api.Envios.Select(e => e.Token).ToArray());
            Assert.AreEqual(api.Envios[0].Direccion, api.Envios[1].Direccion);
            A.CallTo(() => autenticacion.RenovarTokenAsync("CADUCADO")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Con401DosVeces_DevuelveEl401_SinBucle()
        {
            var api = new ApiFalsa(_ => HttpStatusCode.Unauthorized);
            IServicioAutenticacion autenticacion = Autenticacion();

            HttpResponseMessage respuesta = await Cliente(api, autenticacion).GetAsync("api/Bancos");

            Assert.AreEqual(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            Assert.AreEqual(2, api.Envios.Count);
            A.CallTo(() => autenticacion.RenovarTokenAsync(A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Sin401_NoPideTokenNuevo()
        {
            foreach (HttpStatusCode codigo in new[] { HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.BadRequest })
            {
                var api = new ApiFalsa(_ => codigo);
                IServicioAutenticacion autenticacion = Autenticacion();

                HttpResponseMessage respuesta = await Cliente(api, autenticacion).GetAsync("api/Bancos");

                Assert.AreEqual(codigo, respuesta.StatusCode);
                Assert.AreEqual(1, api.Envios.Count);
                A.CallTo(() => autenticacion.RenovarTokenAsync(A<string>._)).MustNotHaveHappened();
            }
        }

        [TestMethod]
        public async Task SiNoHayTokenNuevo_DevuelveEl401SinRepetir()
        {
            var api = new ApiFalsa(SoloAceptaElNuevo);

            HttpResponseMessage respuesta = await Cliente(api, Autenticacion(nuevo: null)).GetAsync("api/Bancos");

            Assert.AreEqual(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            Assert.AreEqual(1, api.Envios.Count);
        }

        [TestMethod]
        public async Task Post_ReenviaElCuerpoYLasCabecerasEnteros()
        {
            const string CUERPO = "{\"nombre\":\"Peluquería Ñandú\"}";
            var api = new ApiFalsa(SoloAceptaElNuevo);
            var peticion = new HttpRequestMessage(HttpMethod.Post, "api/PedidosVenta")
            {
                Content = new StringContent(CUERPO, Encoding.UTF8, "application/json")
            };
            peticion.Headers.Add("X-Prueba", "valor");

            HttpResponseMessage respuesta = await Cliente(api, Autenticacion()).SendAsync(peticion);

            Assert.AreEqual(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.AreEqual(2, api.Envios.Count);
            foreach (Envio envio in api.Envios)
            {
                Assert.AreEqual(HttpMethod.Post, envio.Metodo);
                Assert.AreEqual(CUERPO, envio.Cuerpo);
                Assert.AreEqual("application/json; charset=utf-8", envio.TipoContenido);
                Assert.AreEqual("valor", envio.CabeceraPropia);
            }
        }

        [TestMethod]
        public async Task Post_ConUnFlujoQueSoloSeLeeUnaVez_TambienSeReenviaEntero()
        {
            var api = new ApiFalsa(SoloAceptaElNuevo);

            HttpResponseMessage respuesta = await Cliente(api, Autenticacion())
                .PostAsync("api/Adjuntos", new StreamContent(new FlujoDeUnSoloUso("contenido del PDF")));

            Assert.AreEqual(HttpStatusCode.OK, respuesta.StatusCode);
            CollectionAssert.AreEqual(new[] { "contenido del PDF", "contenido del PDF" }, api.Envios.Select(e => e.Cuerpo).ToArray());
        }

        [TestMethod]
        public async Task SiUnaRedireccionCambioLaPeticion_SeRepiteLaOriginal()
        {
            // HttpClientHandler, al seguir una redirección, convierte el POST en GET, le quita el cuerpo y borra la autorización
            var api = new ApiFalsa(SoloAceptaElNuevo, peticion =>
            {
                peticion.Method = HttpMethod.Get;
                peticion.RequestUri = new Uri("http://localhost/otra");
                peticion.Content = null;
                peticion.Headers.Authorization = null;
            });
            IServicioAutenticacion autenticacion = Autenticacion();

            _ = await Cliente(api, autenticacion).PostAsync("api/PedidosVenta", new StringContent("cuerpo"));

            Assert.AreEqual(HttpMethod.Post, api.Envios[1].Metodo);
            Assert.AreEqual(new Uri("http://localhost/api/PedidosVenta"), api.Envios[1].Direccion);
            Assert.AreEqual("cuerpo", api.Envios[1].Cuerpo);
            A.CallTo(() => autenticacion.RenovarTokenAsync("CADUCADO")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ConElTokenPuestoPorConfigurarAutorizacion_TambienRenueva()
        {
            var api = new ApiFalsa(SoloAceptaElNuevo);
            IServicioAutenticacion autenticacion = Autenticacion();
            HttpClient cliente = Cliente(api, autenticacion);
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "VIEJO");

            HttpResponseMessage respuesta = await cliente.GetAsync("api/Bancos");

            Assert.AreEqual(HttpStatusCode.OK, respuesta.StatusCode);
            A.CallTo(() => autenticacion.RenovarTokenAsync("VIEJO")).MustHaveHappenedOnceExactly();
        }

        // ---- ServicioAutenticacion.RenovarTokenAsync ----

        private sealed class ServidorDeTokens : HttpMessageHandler
        {
            public int Pedidos;
            public bool Falla;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                int numero = Interlocked.Increment(ref Pedidos);
                await Task.Delay(20, cancellationToken);
                if (Falla)
                {
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }
                string token = new JwtSecurityTokenHandler().WriteToken(
                    new JwtSecurityToken(issuer: "prueba" + numero, expires: DateTime.UtcNow.AddHours(8)));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"token\":\"" + token + "\"}") };
            }

            protected override void Dispose(bool disposing) { } // ServicioAutenticacion libera el suyo en cada petición
        }

        [TestMethod]
        public async Task Renovar_VariasLlamadasALaVez_PidenUnSoloToken()
        {
            long ahora = 0;
            var servidor = new ServidorDeTokens();
            var servicio = new ServicioAutenticacion("http://localhost/api", () => servidor, () => ahora);
            string viejo = await servicio.ObtenerTokenValidoAsync();
            ahora = (long)TimeSpan.FromHours(1).TotalMilliseconds;

            string[] nuevos = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => servicio.RenovarTokenAsync(viejo)));

            Assert.AreEqual(2, servidor.Pedidos, "El primero y una sola renovación");
            Assert.AreEqual(1, nuevos.Distinct().Count());
            Assert.AreNotEqual(viejo, nuevos[0]);
            Assert.AreEqual(nuevos[0], servicio.ObtenerTokenActual());
        }

        [TestMethod]
        public async Task Renovar_ConElTokenRecienObtenido_NoPideOtro()
        {
            // La API también contesta 401 por falta de permisos: no puede costar un token nuevo cada vez
            long ahora = 0;
            var servidor = new ServidorDeTokens();
            var servicio = new ServicioAutenticacion("http://localhost/api", () => servidor, () => ahora);
            string token = await servicio.ObtenerTokenValidoAsync();
            ahora = (long)ServicioAutenticacion.TIEMPO_TOKEN_RECIENTE.TotalMilliseconds - 1;

            Assert.IsNull(await servicio.RenovarTokenAsync(token));

            Assert.AreEqual(1, servidor.Pedidos);
            Assert.AreEqual(token, servicio.ObtenerTokenActual(), "El que hay sigue valiendo");
        }

        [TestMethod]
        public async Task Renovar_SiNoSePuedePedir_DevuelveNullYOlvidaElRechazado()
        {
            long ahora = 0;
            var servidor = new ServidorDeTokens();
            var servicio = new ServicioAutenticacion("http://localhost/api", () => servidor, () => ahora);
            string token = await servicio.ObtenerTokenValidoAsync();
            ahora = (long)TimeSpan.FromHours(1).TotalMilliseconds;
            servidor.Falla = true;

            Assert.IsNull(await servicio.RenovarTokenAsync(token));

            Assert.IsFalse(servicio.TieneTokenValido());
        }
    }
}

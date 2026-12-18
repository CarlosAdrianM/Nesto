using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>Buscador asesor: las rutas del contrato, el 204 del reto y los errores de la API.</summary>
    [TestClass]
    public class ServicioAsesorTests
    {
        internal sealed class Grabador : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public List<(HttpMethod Metodo, string Url, string Cuerpo)> Peticiones { get; } = new();

            public Grabador(HttpStatusCode estado, string cuerpo)
            {
                _estado = estado;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                Peticiones.Add((request.Method, request.RequestUri.ToString(), cuerpo));
                var respuesta = new HttpResponseMessage(_estado);
                if (_cuerpo != null)
                {
                    respuesta.Content = new StringContent(_cuerpo);
                }
                return respuesta;
            }
        }

        private static (ServicioAsesor, Grabador, IClienteApiFactory) Servicio(HttpStatusCode estado, string cuerpo)
        {
            var grabador = new Grabador(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._)).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            return (new ServicioAsesor(fabrica), grabador, fabrica);
        }

        [TestMethod]
        public async Task Preguntar_SinReintentosYConElIdDePeticion()
        {
            (ServicioAsesor servicio, Grabador grabador, IClienteApiFactory fabrica) = Servicio(HttpStatusCode.OK,
                "{\"Charla\":\"3f2a0000-0000-0000-0000-000000000000\",\"Mensaje\":128,\"Tipo\":\"recomendar\"," +
                "\"Opciones\":[{\"Producto\":\"40123\",\"Precio\":24.9,\"UrlFoto\":\"https://x/40123.jpg\",\"Tamano\":50,\"UnidadMedida\":\"ml\",\"Disponible\":12}]," +
                "\"SegunRespuesta\":[{\"Si\":\"Para el día\",\"Producto\":\"40123\",\"Disponible\":3}],\"Puntos\":{\"Ganados\":1,\"Total\":37}}");

            RespuestaAsesorModel r = await servicio.Preguntar(new PreguntaAsesorModel { Pregunta = "crema", IdPeticion = "b1f0" });

            Assert.AreEqual("https://api/api/Buscador/Asesor/Preguntar", grabador.Peticiones[0].Url);
            Assert.AreEqual("b1f0", (string)JObject.Parse(grabador.Peticiones[0].Cuerpo)["IdPeticion"]);
            A.CallTo(() => fabrica.CrearSinReintentos(ServicioAsesor.TIEMPO_PREGUNTAR)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(128, r.Mensaje);
            Assert.AreEqual(24.9m, r.Opciones[0].Precio);
            Assert.AreEqual(50m, r.Opciones[0].Tamano);
            Assert.AreEqual(3, r.SegunRespuesta[0].Disponible);
            Assert.AreEqual(37, r.Puntos.Total);
        }

        [TestMethod]
        public async Task Reto_204EsQueNoHay()
        {
            (ServicioAsesor servicio, Grabador grabador, _) = Servicio(HttpStatusCode.NoContent, null);
            Assert.IsNull(await servicio.Reto(otro: true));
            Assert.AreEqual("https://api/api/Buscador/Asesor/Reto?otro=true", grabador.Peticiones[0].Url);
        }

        [TestMethod]
        public async Task Rutas_DelContrato()
        {
            (ServicioAsesor servicio, Grabador grabador, _) = Servicio(HttpStatusCode.OK, "[]");
            _ = await servicio.Charlas(2, 20);
            Assert.AreEqual("https://api/api/Buscador/Asesor/Charlas?pagina=2&tamano=20", grabador.Peticiones[0].Url);
            Assert.AreEqual("Buscador/Asesor/Mensajes/128/Valoracion", ServicioAsesor.RutaValoracion(128));
            Assert.AreEqual("Buscador/Asesor/Charlas/3f2a0000-0000-0000-0000-000000000000",
                ServicioAsesor.RutaCharla(Guid.Parse("3f2a0000-0000-0000-0000-000000000000")));
        }

        [TestMethod]
        public async Task Valorar_ManadaElJsonYLeeLosPuntos()
        {
            (ServicioAsesor servicio, Grabador grabador, _) = Servicio(HttpStatusCode.OK,
                "{\"Mensaje\":128,\"Puntos\":{\"Ganados\":7,\"Antes\":2,\"Total\":46,\"Desglose\":[{\"Concepto\":\"Juzgar\",\"Texto\":\"Juzgar una opción\",\"Puntos\":4}]}}");

            RespuestaValoracionModel r = await servicio.Valorar(128, new ValoracionAsesorModel { Dano = true, Comentario = "x" });

            Assert.AreEqual(HttpMethod.Post, grabador.Peticiones[0].Metodo);
            Assert.AreEqual(true, (bool)JObject.Parse(grabador.Peticiones[0].Cuerpo)["Daño"]);
            Assert.AreEqual(7, r.Puntos.Ganados);
            Assert.AreEqual("Juzgar una opción", r.Puntos.Desglose[0].Texto);
        }

        [TestMethod]
        public async Task Valorar_SinCuerpo_ApiAnterior_NoFalla()
        {
            (ServicioAsesor servicio, _, _) = Servicio(HttpStatusCode.OK, "");
            RespuestaValoracionModel r = await servicio.Valorar(5, new ValoracionAsesorModel());
            Assert.AreEqual(5, r.Mensaje);
            Assert.IsNull(r.Puntos);
        }

        [TestMethod]
        public async Task Error_429_ConElTextoDeLaApi()
        {
            (ServicioAsesor servicio, _, _) = Servicio((HttpStatusCode)429,
                "{\"error\":{\"code\":\"BUSCADOR_ASESOR_TOPE\",\"message\":\"Ha llegado a las 20 preguntas de hoy.\"}}");
            AsesorApiException ex = await Assert.ThrowsExactlyAsync<AsesorApiException>(() => servicio.Preguntar(new PreguntaAsesorModel { Pregunta = "x" }));
            Assert.AreEqual(429, ex.Estado);
            Assert.AreEqual("BUSCADOR_ASESOR_TOPE", ex.Codigo);
            Assert.AreEqual("Ha llegado a las 20 preguntas de hoy.", ex.Message);
        }

        [TestMethod]
        public async Task Error_JuegoSinTablas_EsJuegoNoDisponible()
        {
            (ServicioAsesor servicio, _, _) = Servicio(HttpStatusCode.ServiceUnavailable,
                "{\"error\":{\"code\":\"BUSCADOR_ASESOR_JUEGO_SIN_TABLAS\",\"message\":\"El juego del asesor todavía no está preparado.\"}}");
            AsesorApiException ex = await Assert.ThrowsExactlyAsync<AsesorApiException>(() => servicio.Marcador());
            Assert.IsTrue(ex.JuegoNoDisponible);
            Assert.AreEqual("El asesor no está disponible ahora mismo.", ex.Message);
        }

        [TestMethod]
        public void Error_LosFormatosDeLaApi()
        {
            Assert.AreEqual("No es suya.", ServicioAsesor.Error(404, "\"No es suya.\"").MensajeApi);
            Assert.AreEqual("La referencia 999 no existe.", ServicioAsesor.Error(400, "{\"Message\":\"La referencia 999 no existe.\"}").MensajeApi);
            Assert.IsNull(ServicioAsesor.Error(500, "<html>error</html>").MensajeApi, "Una página de error no se enseña");
            Assert.AreEqual("texto corto", ServicioAsesor.Error(500, "texto corto").MensajeApi);
            Assert.IsTrue(ServicioAsesor.Error(404, null).JuegoNoDisponible, "Una API anterior sin la ruta: el juego se esconde");
        }

        [TestMethod]
        public async Task Puede_UnErrorEsNull()
        {
            (ServicioAsesor servicio, _, _) = Servicio(HttpStatusCode.InternalServerError, "fallo");
            Assert.IsNull(await servicio.Puede());
            (ServicioAsesor bueno, _, _) = Servicio(HttpStatusCode.OK, "{\"Puede\":true}");
            Assert.AreEqual(true, await bueno.Puede());
        }

        [TestMethod]
        public async Task EstadoAsesor_UnErrorSeReintentaYUnNoNo()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Puede()).ReturnsNextFromSequence(null, false, true);
            var estado = new EstadoAsesor(servicio);

            Assert.IsFalse(await estado.ComprobarAsync(), "Error: la pantalla de siempre");
            Assert.IsFalse(await estado.ComprobarAsync(), "Se reintenta tras un error: ahora dice que no");
            Assert.IsFalse(await estado.ComprobarAsync(), "Un «no» se recuerda: no se pregunta más");
            A.CallTo(() => servicio.Puede()).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public void EstadoAsesor_MarcadorYTotal()
        {
            var estado = new EstadoAsesor(A.Fake<IServicioAsesor>());
            Assert.IsFalse(estado.JuegoDisponible);
            estado.Actualizar(new MarcadorAsesorModel { Yo = new YoMarcadorModel { Usuario = "carlos", Puntos = 34, PuestoSemana = 3 } });
            Assert.IsTrue(estado.JuegoDisponible);
            Assert.AreEqual("34 puntos · 3.º esta semana", estado.TextoMarcador);
            estado.ActualizarTotal(null);
            Assert.AreEqual(34, estado.Total, "Sin puntos (null), nada");
            estado.ActualizarTotal(40);
            Assert.AreEqual(40, estado.Total);
            estado.JuegoNoDisponible();
            Assert.IsFalse(estado.JuegoDisponible);
        }
    }
}

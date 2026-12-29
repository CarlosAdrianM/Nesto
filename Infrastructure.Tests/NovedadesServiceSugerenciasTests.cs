using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Infrastructure.Tests
{
    /// <summary>
    /// Nesto#487 (NestoAPI#526/#527): el servicio habla con los endpoints de sugerencias y buscador
    /// sin ámbito (la API entiende que es el escritorio) y con el mismo cuerpo que los comentarios.
    /// </summary>
    [TestClass]
    public class NovedadesServiceSugerenciasTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<(HttpMethod Metodo, string Url, string Cuerpo)> Peticiones = new List<(HttpMethod, string, string)>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "[]";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                Peticiones.Add((request.Method, request.RequestUri.PathAndQuery, cuerpo));
                return new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        private HandlerFalso handler;
        private NovedadesService servicio;

        [TestInitialize]
        public void Setup()
        {
            handler = new HandlerFalso();
            servicio = new NovedadesService(new FactoriaFalsa(handler));
        }

        [TestMethod]
        public async Task LeerSugerencias_PideSinAmbitoYDeserializaLosCamposDeLaSugerencia()
        {
            handler.Respuesta = "[{\"Id\":50,\"Version\":null,\"Titulo\":\"Duplicar\",\"TextoOriginal\":\"poder duplicar\",\"SugeridaNombre\":\"Carlos\",\"Estado\":\"Pendiente\",\"TieneImagen\":true,\"VotosPositivos\":3}]";

            List<NovedadUsuario> sugerencias = await servicio.LeerSugerencias();

            Assert.AreEqual("/api/Novedades/Sugerencias", handler.Peticiones[0].Url);
            Assert.AreEqual(HttpMethod.Get, handler.Peticiones[0].Metodo);
            Assert.AreEqual(1, sugerencias.Count);
            Assert.IsTrue(sugerencias[0].EsSugerencia);
            Assert.AreEqual("poder duplicar", sugerencias[0].TextoOriginal);
            Assert.IsTrue(sugerencias[0].TieneImagen);
            Assert.AreEqual(3, sugerencias[0].VotosPositivos);
        }

        [TestMethod]
        public async Task Sugerir_MandaTextoCapturaYVersion()
        {
            handler.Respuesta = "{\"Id\":60,\"Titulo\":\"Duplicar\",\"TextoOriginal\":\"Duplicar\",\"TieneImagen\":true}";

            NovedadUsuario creada = await servicio.Sugerir("Duplicar", new[] { new byte[] { 1, 2 } });

            Assert.AreEqual(HttpMethod.Post, handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/Novedades/Sugerencias", handler.Peticiones[0].Url);
            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual("Duplicar", (string)cuerpo["Texto"]);
            Assert.AreEqual(Convert.ToBase64String(new byte[] { 1, 2 }), (string)cuerpo["ImagenBase64"]);
            Assert.AreEqual("image/png", (string)cuerpo["ImagenTipo"]);
            StringAssert.StartsWith((string)cuerpo["VersionCliente"], "Nesto");
            Assert.AreEqual(60, creada.Id);
        }

        // Nesto#532 (NestoAPI#650): la privada es el mismo POST con "Privada": true; la normal no lo manda.
        [TestMethod]
        public async Task SugerirPrivada_MandaElMismoCuerpoConPrivada()
        {
            handler.Respuesta = "{\"Id\":61,\"Titulo\":\"Duplicar\",\"Privada\":true}";

            NovedadUsuario creada = await servicio.SugerirPrivada("Duplicar", null);
            _ = await servicio.Sugerir("Otra", null);

            Assert.AreEqual("/api/Novedades/Sugerencias", handler.Peticiones[0].Url);
            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual("Duplicar", (string)cuerpo["Texto"]);
            Assert.IsTrue((bool)cuerpo["Privada"]);
            StringAssert.StartsWith((string)cuerpo["VersionCliente"], "Nesto");
            Assert.IsTrue(creada.Privada);
            Assert.IsNull(JObject.Parse(handler.Peticiones[1].Cuerpo)["Privada"], "Sin casilla, como siempre");
        }

        // NestoAPI#936: invitados a una privada.
        [TestMethod]
        public async Task SugerirPrivadaConInvitados_MandaSusClaves()
        {
            handler.Respuesta = "{\"Id\":62,\"Privada\":true,\"PuedeCambiarInvitados\":true,\"Invitados\":[{\"Nombre\":\"Laura\",\"Clave\":\"NUEVAVISION\\\\Laura\",\"Aplicacion\":\"Nesto\"}]}";

            NovedadUsuario creada = await servicio.SugerirPrivadaConInvitados("Duplicar", null, new[] { "NUEVAVISION\\Laura" });

            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.IsTrue((bool)cuerpo["Privada"]);
            Assert.AreEqual("NUEVAVISION\\Laura", (string)cuerpo["Invitados"][0]);
            Assert.AreEqual("Laura", creada.Invitados[0].Nombre);
            Assert.IsTrue(creada.PuedeCambiarInvitados);
        }

        [TestMethod]
        public async Task LeerInvitables_ConYSinAmbito_YVaciaConUnaApiAnterior()
        {
            handler.Respuesta = "[{\"Nombre\":\"Laura\",\"Clave\":\"Laura\",\"Aplicacion\":\"NestoApp\"}]";
            Assert.AreEqual("Laura", (await servicio.LeerInvitables("NestoApp"))[0].Clave);
            _ = await servicio.LeerInvitables(null);
            handler.Codigo = HttpStatusCode.NotFound;
            handler.Respuesta = "{}";

            Assert.AreEqual(0, (await servicio.LeerInvitables(null)).Count);
            Assert.AreEqual("/api/Novedades/Invitables?ambito=NestoApp", handler.Peticiones[0].Url);
            Assert.AreEqual("/api/Novedades/Invitables", handler.Peticiones[1].Url);
        }

        [TestMethod]
        public async Task CambiarInvitados_MandaLaListaCompleta_TambienVacia()
        {
            _ = await servicio.CambiarInvitados(70, new List<string>());

            Assert.AreEqual(HttpMethod.Put, handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/Novedades/70/Invitados", handler.Peticiones[0].Url);
            Assert.AreEqual("{\"Invitados\":[]}", handler.Peticiones[0].Cuerpo);
        }

        // NestoAPI#558: «Algo no funciona» es el mismo POST, marcado como incidencia y con la pantalla.
        [TestMethod]
        public async Task AvisarAlgoNoFunciona_MandaElMismoCuerpoConEsIncidenciaYPantalla()
        {
            handler.Respuesta = "{\"Id\":558,\"Categoria\":\"Incidencia\",\"EsIncidencia\":true}";

            NovedadUsuario creada = await servicio.AvisarAlgoNoFunciona("Se queda colgado", null, " PlantillaVenta ");

            Assert.AreEqual(HttpMethod.Post, handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/Novedades/Sugerencias", handler.Peticiones[0].Url);
            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual("Se queda colgado", (string)cuerpo["Texto"]);
            Assert.IsTrue((bool)cuerpo["EsIncidencia"]);
            Assert.AreEqual("PlantillaVenta", (string)cuerpo["Pantalla"]);
            StringAssert.StartsWith((string)cuerpo["VersionCliente"], "Nesto");
            Assert.IsTrue(creada.EsIncidencia);
        }

        [TestMethod]
        public async Task AvisarAlgoNoFunciona_BadRequest_LanzaConElMotivoDeLaApi()
        {
            handler.Codigo = HttpStatusCode.BadRequest;
            handler.Respuesta = "{\"Message\":\"El texto es obligatorio\"}";

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => servicio.AvisarAlgoNoFunciona(" ", null, null));

            Assert.AreEqual("No se pudo enviar el aviso: El texto es obligatorio", ex.Message);
        }

        [TestMethod]
        public async Task Sugerir_BadRequest_LanzaConElMotivoDeLaApi()
        {
            handler.Codigo = HttpStatusCode.BadRequest;
            handler.Respuesta = "{\"Message\":\"El texto es obligatorio\"}";

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => servicio.Sugerir(" ", null));

            Assert.AreEqual("No se pudo enviar la sugerencia: El texto es obligatorio", ex.Message);
        }

        [TestMethod]
        public async Task Buscar_EscapaElTexto()
        {
            await servicio.Buscar("reembolso envío");

            Assert.AreEqual("/api/Novedades/Buscar?texto=reembolso%20env%C3%ADo", handler.Peticiones[0].Url);
        }

        // Nesto#578 (NestoAPI#754): varias capturas. Todas en ImagenesBase64 y la primera también en ImagenBase64, para
        // que una API que aún no conoce la lista guarde al menos esa.
        [TestMethod]
        public async Task Sugerir_VariasCapturas_TodasEnLaListaYLaPrimeraEnImagenBase64()
        {
            handler.Respuesta = "{\"Id\":62}";
            var primera = new byte[] { 1, 2 };
            var segunda = new byte[] { 3, 4, 5 };

            await servicio.Sugerir("Dos pantallas", new[] { primera, segunda });

            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual(Convert.ToBase64String(primera), (string)cuerpo["ImagenBase64"]);
            CollectionAssert.AreEqual(new[] { Convert.ToBase64String(primera), Convert.ToBase64String(segunda) },
                ((JArray)cuerpo["ImagenesBase64"]).Select(t => (string)t).ToList());
        }

        [TestMethod]
        public async Task Comentar_SinCapturas_NoMandaImagenes()
        {
            handler.Respuesta = "{\"Id\":63}";

            await servicio.Comentar(7, "Sin capturas", new List<byte[]>());

            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual("/api/Novedades/7/Comentarios", handler.Peticiones[0].Url);
            Assert.AreEqual(JTokenType.Null, cuerpo["ImagenBase64"].Type);
            Assert.AreEqual(JTokenType.Null, cuerpo["ImagenesBase64"].Type);
        }

        [TestMethod]
        public async Task AvisarAlgoNoFunciona_ConCapturas_LasMandaEnLaLista()
        {
            handler.Respuesta = "{\"Id\":64}";

            await servicio.AvisarAlgoNoFunciona("Falla", new[] { new byte[] { 1 }, new byte[] { 2 } }, "Pedidos");

            JObject cuerpo = JObject.Parse(handler.Peticiones[0].Cuerpo);
            Assert.AreEqual(2, ((JArray)cuerpo["ImagenesBase64"]).Count);
            Assert.IsTrue((bool)cuerpo["EsIncidencia"]);
        }

        [TestMethod]
        public async Task LeerCaptura_PideLaCapturaPorSuId()
        {
            await servicio.LeerCaptura(15);

            Assert.AreEqual("/api/Novedades/Capturas/15", handler.Peticiones[0].Url);
        }

        [TestMethod]
        public async Task LeerSugerencias_DeserializaLasCapturas()
        {
            handler.Respuesta = "[{\"Id\":50,\"TieneImagen\":true,\"Capturas\":[{\"Id\":1,\"Tipo\":\"image/png\",\"Bytes\":10,\"Orden\":1},{\"Id\":2,\"Tipo\":\"image/jpeg\",\"Bytes\":20,\"Orden\":2}]}]";

            List<NovedadUsuario> sugerencias = await servicio.LeerSugerencias();

            Assert.AreEqual(2, sugerencias[0].Capturas.Count);
            Assert.AreEqual("image/jpeg", sugerencias[0].Capturas[1].Tipo);
        }

        [TestMethod]
        public async Task LeerImagenNovedad_PideLaDeLaNovedad()
        {
            await servicio.LeerImagenNovedad(50);

            Assert.AreEqual("/api/Novedades/50/Imagen", handler.Peticiones[0].Url);
        }

        // Nesto#491 (NestoAPI#537): a quién se puede mencionar con @, sin ámbito (usuarios de Nesto).
        [TestMethod]
        public async Task LeerMencionables_PideSinAmbitoYDeserializa()
        {
            handler.Respuesta = "[{\"Nombre\":\"Alfredo\",\"Clave\":\"NUEVAVISION\\\\Alfredo\",\"Aplicacion\":\"Nesto\"}]";

            List<Mencionable> mencionables = await servicio.LeerMencionables();

            Assert.AreEqual(HttpMethod.Get, handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/Novedades/Mencionables", handler.Peticiones[0].Url);
            Assert.AreEqual(1, mencionables.Count);
            Assert.AreEqual("Alfredo", mencionables[0].Nombre);
            Assert.AreEqual("NUEVAVISION\\Alfredo", mencionables[0].Clave);
        }

        [TestMethod]
        public async Task LeerMencionables_SiLaApiFalla_Lanza()
        {
            handler.Codigo = HttpStatusCode.InternalServerError;
            handler.Respuesta = "{}";

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => servicio.LeerMencionables());
        }

        // ---- Campana: la novedad del aviso por su id (GET api/Novedades/{id}, NestoAPI#822) ----

        [TestMethod]
        public async Task LeerPorId_PideUnaSolaNovedadPorSuId()
        {
            handler.Respuesta = "{\"Id\":1053,\"Version\":null,\"Titulo\":\"Duplicar\",\"Ambito\":\"Ariadna\",\"EsIncidencia\":true}";

            NovedadUsuario novedad = await servicio.LeerPorId(1053);

            Assert.AreEqual(1, handler.Peticiones.Count);
            Assert.AreEqual(HttpMethod.Get, handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/Novedades/1053", handler.Peticiones[0].Url);
            Assert.AreEqual(1053, novedad.Id);
            Assert.IsTrue(novedad.EsSugerencia);
            Assert.IsTrue(novedad.EsIncidencia);
            Assert.AreEqual("Ariadna", novedad.Ambito);
        }

        [TestMethod]
        public async Task LeerPorId_NoEncontradaOApiAnterior_DevuelveNullSinLanzar()
        {
            handler.Codigo = HttpStatusCode.NotFound;
            handler.Respuesta = "{}";

            Assert.IsNull(await servicio.LeerPorId(999));
        }

        [TestMethod]
        public async Task LeerPorId_SiLaApiFalla_DevuelveNullSinLanzar()
        {
            handler.Codigo = HttpStatusCode.InternalServerError;
            handler.Respuesta = "{}";

            Assert.IsNull(await servicio.LeerPorId(1));
        }

        [TestMethod]
        public async Task LeerPorId_OtroIdEnLaRespuesta_DevuelveNull()
        {
            handler.Respuesta = "{\"Id\":7,\"Version\":\"1.10.1.0\"}";

            Assert.IsNull(await servicio.LeerPorId(1));
        }
    }
}

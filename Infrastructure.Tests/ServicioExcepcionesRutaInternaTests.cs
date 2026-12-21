using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Infrastructure.Tests
{
    /// <summary>NestoAPI 21/12/26 (dbc281c3): las excepciones del día de reparto de nuestra ruta contra api/Festivos/RutaInterna.</summary>
    [TestClass]
    public class ServicioExcepcionesRutaInternaTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Cuerpos = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "[]";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.AbsolutePath + request.RequestUri.Query);
                Cuerpos.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                return new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        [TestMethod]
        public async Task Leer_PideDesdeLaFechaYLeeLasExcepciones()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "[{\"FechaNominal\":\"2026-12-24T00:00:00\",\"FechaReparto\":\"2026-12-23T00:00:00\",\"Motivo\":\"Nochebuena\"," +
                            "\"Usuario\":\"NUEVAVISION\\\\Carlos\",\"FechaModificacion\":\"2026-12-21T15:20:39\",\"Texto\":\"jueves 24/12/2026 → miércoles 23/12/2026\"}]"
            };

            List<ExcepcionRutaInterna> excepciones = await new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Leer(new DateTime(2026, 12, 21, 9, 30, 0));

            Assert.AreEqual("GET /api/Festivos/RutaInterna?desde=2026-12-21", handler.Urls[0]);
            Assert.AreEqual(1, excepciones.Count);
            Assert.AreEqual(new DateTime(2026, 12, 24), excepciones[0].FechaNominal);
            Assert.AreEqual(new DateTime(2026, 12, 23), excepciones[0].FechaReparto);
            Assert.AreEqual("La ruta del jueves 24/12 sale el miércoles 23/12 — Nochebuena", excepciones[0].Descripcion);
        }

        [TestMethod]
        public async Task Guardar_MandaLasFechasSinHoraYElMotivoRecortado()
        {
            var handler = new HandlerFalso { Respuesta = "{\"FechaNominal\":\"2026-12-25T00:00:00\",\"FechaReparto\":\"2026-12-28T00:00:00\",\"Motivo\":\"Navidad\"}" };

            ExcepcionRutaInterna guardada = await new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Guardar(new PeticionExcepcionRutaInterna
            {
                FechaNominal = new DateTime(2026, 12, 25, 11, 0, 0),
                FechaReparto = new DateTime(2026, 12, 28, 8, 0, 0),
                Motivo = "  Navidad  "
            });

            Assert.AreEqual("POST /api/Festivos/RutaInterna", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual(new DateTime(2026, 12, 25), (DateTime)cuerpo["FechaNominal"]);
            Assert.AreEqual(new DateTime(2026, 12, 28), (DateTime)cuerpo["FechaReparto"]);
            Assert.AreEqual("Navidad", (string)cuerpo["Motivo"]);
            Assert.AreEqual(new DateTime(2026, 12, 28), guardada.FechaReparto);
        }

        [TestMethod]
        public async Task Borrar_LaFechaNominalSinHora()
        {
            var handler = new HandlerFalso { Respuesta = string.Empty };

            await new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Borrar(new DateTime(2027, 1, 1, 17, 0, 0));

            Assert.AreEqual("DELETE /api/Festivos/RutaInterna/2027-01-01", handler.Urls[0]);
        }

        [TestMethod]
        public async Task Con400_LanzaConElMensajeDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.BadRequest,
                Respuesta = "{\"Message\":\"No se puede mover la ruta más de 7 días.\"}"
            };

            ExcepcionesRutaInternaException ex = await Assert.ThrowsExceptionAsync<ExcepcionesRutaInternaException>(() =>
                new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Guardar(new PeticionExcepcionRutaInterna
                {
                    FechaNominal = new DateTime(2026, 12, 24),
                    FechaReparto = new DateTime(2027, 1, 8),
                    Motivo = "x"
                }));

            Assert.AreEqual(400, ex.Codigo);
            Assert.AreEqual("No se puede mover la ruta más de 7 días.", ex.Message);
            Assert.IsFalse(ex.NoDisponible);
        }

        [TestMethod]
        public async Task Con403_LanzaConElMensajeDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Forbidden,
                Respuesta = "\"Solo Dirección, Informática, Almacén o Administración pueden cambiar los días de reparto de nuestra ruta.\""
            };

            ExcepcionesRutaInternaException ex = await Assert.ThrowsExceptionAsync<ExcepcionesRutaInternaException>(() =>
                new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Borrar(new DateTime(2026, 12, 24)));

            Assert.AreEqual(403, ex.Codigo);
            Assert.AreEqual("Solo Dirección, Informática, Almacén o Administración pueden cambiar los días de reparto de nuestra ruta.", ex.Message);
        }

        [TestMethod]
        public async Task Con503_TextoTranquiloEnVezDelDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.ServiceUnavailable,
                Respuesta = "\"Todavía no existe la tabla RutasDiaRepartoExcepciones: hay que lanzar Scripts/RutasDiaRepartoExcepciones.sql.\""
            };

            ExcepcionesRutaInternaException ex = await Assert.ThrowsExceptionAsync<ExcepcionesRutaInternaException>(() =>
                new ServicioExcepcionesRutaInterna(new FactoriaFalsa(handler)).Leer(new DateTime(2026, 12, 21)));

            Assert.IsTrue(ex.NoDisponible);
            Assert.AreEqual(TextosExcepcionRutaInterna.NO_DISPONIBLE, ex.Message);
        }

        [TestMethod]
        public void Descripcion_SinMotivo_SoloLasFechas()
        {
            var excepcion = new ExcepcionRutaInterna { FechaNominal = new DateTime(2027, 1, 1), FechaReparto = new DateTime(2027, 1, 4) };

            Assert.AreEqual("La ruta del viernes 01/01 sale el lunes 04/01", excepcion.Descripcion);
            Assert.IsNull(TextosExcepcionRutaInterna.Descripcion(null));
        }
    }
}

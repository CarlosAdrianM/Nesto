using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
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
    /// La tienda prepara y termina la reposición que manda a Algete (NestoAPI#553) con api/Reposiciones: Nesto no
    /// decide nada, solo manda lo que pide el usuario y enseña lo que contesta el servidor.
    /// </summary>
    [TestClass]
    public class EnvioReposicionesServicioTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Cuerpos = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "{}";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.PathAndQuery);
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

        private const string REPOSICION = "{\"Empresa\":\"1\",\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Diario\":\"_RepALC\",\"Fecha\":\"2026-10-06T00:00:00\"," +
            "\"Usuario\":\"NUEVAVISION\\\\Paloma\",\"Lineas\":[{\"NumeroOrden\":561483500,\"Producto\":\"17404\",\"Nombre\":\"Cera\"," +
            "\"CodigoBarras\":\"8411\",\"Cantidad\":3,\"StockOrigen\":7}],\"Unidades\":3}";

        [TestMethod]
        public async Task LeerEnPreparacion_PideLaDelOrigen()
        {
            var handler = new HandlerFalso { Respuesta = REPOSICION };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ReposicionEnPreparacion reposicion = await servicio.LeerEnPreparacion("1  ", "ALC");

            Assert.AreEqual("GET /api/Reposiciones/EnPreparacion?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual(561483500, reposicion.Lineas[0].NumeroOrden);
            Assert.AreEqual(7, reposicion.Lineas[0].StockOrigen);
            Assert.AreEqual(3, reposicion.Unidades);
        }

        [TestMethod]
        public async Task LeerEnPreparacion_LeeSinCodigoAdmitido_YSinElCampoEsFalse()
        {
            // Nesto#605 (NestoAPI#797): las muestras (MMP) sin código se mandan sin etiqueta
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Empresa\":\"1\",\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Lineas\":[" +
                            "{\"NumeroOrden\":1,\"Producto\":\"50001\",\"CodigosBarras\":[],\"SinCodigoAdmitido\":true,\"Cantidad\":5}," +
                            "{\"NumeroOrden\":2,\"Producto\":\"17404\",\"CodigosBarras\":[],\"Cantidad\":3}]}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ReposicionEnPreparacion reposicion = await servicio.LeerEnPreparacion("1", "ALC");

            Assert.IsTrue(reposicion.Lineas.Single(l => l.Producto == "50001").SinCodigoAdmitido);
            Assert.IsFalse(reposicion.Lineas.Single(l => l.Producto == "17404").SinCodigoAdmitido, "Una API anterior no lo manda: como siempre");
        }

        [TestMethod]
        public async Task BuscarProductoPuntual_PideElCodigoConElStockDeLaTienda()
        {
            // Sugerencia 581
            var handler = new HandlerFalso
            {
                Respuesta = "[{\"Producto\":\"41980\",\"Nombre\":\"Guantes M\",\"CodigoBarras\":\"8437\",\"UnidadesPorLectura\":6,\"StockOrigen\":9}]"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            List<ProductoReposicionPuntual> productos = await servicio.BuscarProductoPuntual("1  ", "ALC", " 8437 0 ");

            Assert.AreEqual("GET /api/Reposiciones/Puntual/Producto?origen=ALC&empresa=1&codigo=8437%200", handler.Urls[0]);
            Assert.AreEqual(6, productos[0].UnidadesPorLectura);
            Assert.AreEqual(9, productos[0].StockOrigen);
        }

        [TestMethod]
        public async Task CrearPuntual_MandaSoloLasLineasYDevuelveElTraspaso()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Created,
                Respuesta = "{\"NumTraspaso\":80951,\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Lineas\":[{\"Producto\":\"41980\",\"Cantidad\":2}]}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ResultadoTerminarReposicion resultado = await servicio.CrearPuntual(new CrearReposicion
            {
                Empresa = "1", Origen = "ALC", Destino = "ALG",
                Lineas = new List<LineaCrearReposicion> { new LineaCrearReposicion { Producto = "41980", Cantidad = 2 } }
            });

            Assert.AreEqual("POST /api/Reposiciones/Puntual", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual("41980", (string)cuerpo["Lineas"][0]["Producto"]);
            Assert.AreEqual(2, (int)cuerpo["Lineas"][0]["Cantidad"]);
            Assert.AreEqual(80951, resultado.NumTraspaso);
            Assert.AreEqual(2, resultado.Unidades);
        }

        [TestMethod]
        public async Task CrearPuntual_ConLaDelCalendarioSinEnviar_DaElMotivoDelServidor()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Conflict, Respuesta = "{\"Message\":\"ALC tiene una reposición a ALG en preparación\"}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException error = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(
                () => servicio.CrearPuntual(new CrearReposicion { Origen = "ALC" }));

            StringAssert.Contains(error.Message, "en preparación");
            Assert.AreEqual(409, error.Codigo);
        }

        [TestMethod]
        public async Task LeerEstadoPuntual_LeeSituacionMotivoYRecogida_YConUnaApiAnteriorNull()
        {
            // Sugerencia 581 (Carlos, 13/10/26): días con viaje, rellena, enviada y hasta la recogida
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Situacion\":\"Recogida\",\"SePuede\":false," +
                    "\"Motivo\":\"El repartidor ya se ha llevado la reposición de hoy (a las 12:10): lo que quede va en la siguiente.\"," +
                    "\"CierreHoy\":\"2026-10-13T09:00:00\",\"FechaRecogida\":\"2026-10-13T12:10:31\",\"UsuarioRecogida\":\"NUEVAVISION\\\\Paloma\",\"PuedeMarcarRecogida\":false}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EstadoReposicionPuntual estado = await servicio.LeerEstadoPuntual("1", "ALC");

            Assert.AreEqual("GET /api/Reposiciones/Puntual/Estado?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual(EstadoReposicionPuntual.RECOGIDA, estado.Situacion);
            Assert.IsFalse(estado.SePuede);
            Assert.AreEqual(new DateTime(2026, 10, 13, 12, 10, 31), estado.FechaRecogida);
            Assert.AreEqual("NUEVAVISION\\Paloma", estado.UsuarioRecogida);
            Assert.AreEqual(new DateTime(2026, 10, 13, 9, 0, 0), estado.CierreHoy);
            StringAssert.Contains(estado.Motivo, "(a las 12:10)");
            var anterior = new ServicioEnvioReposiciones(new FactoriaFalsa(new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "" }));
            Assert.IsNull(await anterior.LeerEstadoPuntual("1", "ALC"));
        }

        [TestMethod]
        public async Task LeerEstadoPuntual_LeeLosBultosRecogidos_NestoAPI772()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Situacion\":\"Abierta\",\"SePuede\":true,\"BultosRecogidos\":6,\"BultosTotal\":7," +
                    "\"RepartidorRecogida\":\"Andre\",\"FechaUltimoBultoRecogido\":\"2026-10-31T12:10:00\"}"
            };

            EstadoReposicionPuntual estado = await new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).LeerEstadoPuntual("1", "ALC");

            Assert.AreEqual(6, estado.BultosRecogidos);
            Assert.AreEqual(7, estado.BultosTotal);
            Assert.AreEqual("Andre", estado.RepartidorRecogida);
            Assert.AreEqual(new DateTime(2026, 10, 31, 12, 10, 0), estado.FechaUltimoBultoRecogido);
        }

        [TestMethod]
        public async Task LeerSeguimiento_PideElDelTraspaso_YCon404Null()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Empresa\":\"1\",\"Traspaso\":81010,\"Origen\":\"REI\",\"Destino\":\"ALG\",\"Herramienta\":\"Automatico\"," +
                    "\"Eventos\":[{\"FechaHora\":\"2026-10-31T09:00:00\",\"Tipo\":\"Creada\",\"Usuario\":\"Automatico\"}]," +
                    "\"Bultos\":[{\"Codigo\":\"R81010-1\",\"Bulto\":1,\"Total\":1,\"Estado\":\"Recibido\",\"Eventos\":[{\"FechaHora\":\"2026-10-31T12:10:00\"," +
                    "\"Tipo\":\"Recogido\",\"Usuario\":\"NUEVAVISION\\\\Andre\",\"Origen\":\"Repartidor\"}]}]}"
            };

            SeguimientoReposicion seguimiento = await new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).LeerSeguimiento("1", 81010);

            Assert.AreEqual("GET /api/Reposiciones/81010/Seguimiento?empresa=1", handler.Urls[0]);
            Assert.AreEqual("REI", seguimiento.Origen);
            Assert.AreEqual("Creada", seguimiento.Eventos[0].Tipo);
            Assert.AreEqual("Recogido", seguimiento.Bultos[0].Eventos[0].Tipo);
            Assert.AreEqual("Repartidor", seguimiento.Bultos[0].Eventos[0].Origen);
            var noSabe = new ServicioEnvioReposiciones(new FactoriaFalsa(new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "" }));
            Assert.IsNull(await noSabe.LeerSeguimiento("1", 81999));
        }

        [TestMethod]
        public async Task MarcarRecogida_PostConLaRuta_YDevuelveElEstadoNuevo_O409ConElMotivo()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Situacion\":\"Recogida\",\"FechaRecogida\":\"2026-10-13T12:10:00\",\"UsuarioRecogida\":\"Paloma\"}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EstadoReposicionPuntual estado = await servicio.MarcarRecogida(new MarcarRecogidaReposicion { Empresa = "1", Origen = "ALC", Destino = "ALG" });

            Assert.AreEqual("POST /api/Reposiciones/Recogida", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual("ALC", (string)cuerpo["Origen"]);
            Assert.AreEqual("ALG", (string)cuerpo["Destino"]);
            Assert.AreEqual(EstadoReposicionPuntual.RECOGIDA, estado.Situacion);
            Assert.AreEqual(new DateTime(2026, 10, 13, 12, 10, 0), estado.FechaRecogida);

            var rechazo = new ServicioEnvioReposiciones(new FactoriaFalsa(new HandlerFalso
            {
                Codigo = HttpStatusCode.Conflict, Respuesta = "{\"Message\":\"Primero envía la de hoy.\"}"
            }));
            EnvioReposicionException error = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(
                () => rechazo.MarcarRecogida(new MarcarRecogidaReposicion { Origen = "ALC" }));
            Assert.AreEqual("Primero envía la de hoy.", error.Message);
            Assert.AreEqual(409, error.Codigo);
        }

        [TestMethod]
        public async Task BuscarProductoPuntual_ConLoComprometidoYLoDisponible()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "[{\"Producto\":\"41980\",\"StockOrigen\":5,\"Comprometido\":4,\"Disponible\":1}]"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ProductoReposicionPuntual producto = (await servicio.BuscarProductoPuntual("1", "ALC", "41980"))[0];

            Assert.AreEqual(4, producto.Comprometido);
            Assert.AreEqual(1, producto.Disponible);
        }

        [TestMethod]
        public async Task LeerEnPreparacion_SiNoHayNinguna_DevuelveNull()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            Assert.IsNull(await servicio.LeerEnPreparacion("1", "ALC"));
        }

        [TestMethod]
        public async Task Crear_SinLineas_PideLaPropuestaAlServidor()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Created, Respuesta = REPOSICION };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ReposicionEnPreparacion creada = await servicio.Crear(new CrearReposicion { Empresa = "1", Origen = "ALC", Destino = "ALG" });

            Assert.AreEqual("POST /api/Reposiciones", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual("ALC", (string)cuerpo["Origen"]);
            Assert.AreEqual("ALG", (string)cuerpo["Destino"]);
            Assert.IsNull(cuerpo["Lineas"], "Sin líneas el servidor calcula la propuesta");
            Assert.AreEqual(1, creada.Lineas.Count);
        }

        [TestMethod]
        public async Task Crear_ConInventarioEnCurso_DaElMotivoDelServidor()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Conflict,
                Respuesta = "{\"Message\":\"El almacén ALC tiene un inventario en curso: termínalo antes de crear una reposición.\"}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() =>
                servicio.Crear(new CrearReposicion { Empresa = "1", Origen = "ALC", Destino = "ALG" }));

            StringAssert.Contains(ex.Message, "inventario en curso");
        }

        [TestMethod]
        public async Task CambiarCantidad_MandaLaCantidadDeEsaLinea()
        {
            var handler = new HandlerFalso { Respuesta = REPOSICION };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            await servicio.CambiarCantidad("1", "ALC", 561483500, 0);

            Assert.AreEqual("PUT /api/Reposiciones/EnPreparacion/Lineas/561483500?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual(0, (int)JObject.Parse(handler.Cuerpos[0])["Cantidad"]);
        }

        [TestMethod]
        public async Task Terminar_DevuelveElTraspaso()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"NumTraspaso\":80999,\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Lineas\":[{\"Producto\":\"17404\",\"Nombre\":\"Cera\",\"Cantidad\":3}],\"Unidades\":3}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ResultadoTerminarReposicion resultado = await servicio.Terminar("1", "ALC");

            Assert.AreEqual("POST /api/Reposiciones/EnPreparacion/Terminar?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual(80999, resultado.NumTraspaso);
            Assert.AreEqual(3, resultado.Unidades);
        }

        [TestMethod]
        public async Task Terminar_SiFallaLaContabilizacion_DaElMotivoDelServidor()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.BadRequest, Respuesta = "\"El producto 17404 quedaría con stock negativo en ALC.\"" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() => servicio.Terminar("1", "ALC"));

            StringAssert.Contains(ex.Message, "stock negativo");
        }

        [TestMethod]
        public async Task Crear_MandaQueLaCreaNesto()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Created, Respuesta = REPOSICION };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            await servicio.Crear(new CrearReposicion { Empresa = "1", Origen = "ALC", Destino = "ALG", Herramienta = "Nesto" });

            Assert.AreEqual("Nesto", (string)JObject.Parse(handler.Cuerpos[0])["Herramienta"]);
        }

        [TestMethod]
        public async Task Crear_SinPermiso_DaElMotivoDelServidorYQueEsUn403()
        {
            const string motivo = "Solo el proceso automático y las personas autorizadas pueden rellenar reposiciones a mano.";
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Forbidden, Respuesta = "{\"Message\":\"" + motivo + "\"}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() =>
                servicio.Crear(new CrearReposicion { Empresa = "1", Origen = "ALC", Destino = "ALG" }));

            Assert.AreEqual(motivo, ex.Message);
            Assert.IsTrue(ex.EsSinPermiso);
        }

        [TestMethod]
        [DataRow("true", true)]
        [DataRow("false", false)]
        public async Task PuedeRellenarManual_DevuelveLoQueDiceElServidor(string respuesta, bool esperado)
        {
            var handler = new HandlerFalso { Respuesta = respuesta };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            bool puede = await servicio.PuedeRellenarManual();

            Assert.AreEqual("GET /api/Reposiciones/PuedeRellenarManual", handler.Urls[0]);
            Assert.AreEqual(esperado, puede);
        }

        [TestMethod]
        public async Task PuedeRellenarManual_ConUnaApiAnteriorA577_NoLoRestringe()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            Assert.IsTrue(await servicio.PuedeRellenarManual());
        }

        [TestMethod]
        public async Task PuedeRellenarManual_SiElServidorFalla_NoDejaRellenar()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.InternalServerError, Respuesta = "" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            Assert.IsFalse(await servicio.PuedeRellenarManual());
        }

        [TestMethod]
        public async Task LeerProximaLlegada_PideLaDeLaRutaYLeeElCierre()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"CierraEl\":\"2026-10-09T10:00:00\",\"LlegaEl\":\"2026-10-09T16:00:00\"," +
                    "\"PedidoSaleEl\":\"2026-10-12T00:00:00\",\"DiasHastaSalida\":4}"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            ProximaReposicion proxima = await servicio.LeerProximaLlegada("1  ", "ALC", "ALG");

            Assert.AreEqual("GET /api/Reposiciones/ProximaLlegada?origen=ALC&destino=ALG&empresa=1", handler.Urls[0]);
            Assert.AreEqual(new DateTime(2026, 10, 9, 10, 0, 0), proxima.CierraEl);
            Assert.AreEqual(4, proxima.DiasHastaSalida);
        }

        [TestMethod]
        public async Task LeerAvisosAutomatica_PideLosDelOrigen_YConUnaApiAnteriorDevuelveVacia()
        {
            // NestoAPI#622
            var handler = new HandlerFalso
            {
                Respuesta = "[{\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Corte\":\"2026-10-13T09:00:00\",\"Tipo\":\"Completada\"," +
                    "\"Texto\":\"La reposición a ALG (corte de hoy a las 09:00) se ha sumado a la que tenías sin enviar del 09/10.\"}]"
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            List<AvisoReposicionAutomatica> avisos = await servicio.LeerAvisosAutomatica("1  ", "ALC");

            Assert.AreEqual("GET /api/Reposiciones/AvisosAutomatica?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual(AvisoReposicionAutomatica.COMPLETADA, avisos.Single().Tipo);
            Assert.AreEqual(new DateTime(2026, 10, 13, 9, 0, 0), avisos.Single().Corte);
            StringAssert.Contains(avisos.Single().Texto, "sin enviar del 09/10");
            var anterior = new ServicioEnvioReposiciones(new FactoriaFalsa(new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "" }));
            Assert.AreEqual(0, (await anterior.LeerAvisosAutomatica("1", "ALC")).Count);
        }

        [TestMethod]
        public async Task LeerProximaLlegada_SinCalendario_DevuelveNull()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "\"No hay calendario de reposiciones activo de ALC a ALG.\"" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            Assert.IsNull(await servicio.LeerProximaLlegada("1", "ALC", "ALG"));
        }

        // ---- Sugerencia 564: la reposición en PDF ----

        [TestMethod]
        public async Task DescargarListadoPdf_PideElDeLaEnPreparacionDelOrigen()
        {
            var handler = new HandlerFalso { Respuesta = "%PDF" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            byte[] pdf = await servicio.DescargarListadoPdf("1", "ALC");

            Assert.AreEqual("GET /api/Reposiciones/EnPreparacion/Pdf?origen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual("%PDF", Encoding.ASCII.GetString(pdf));
        }

        [TestMethod]
        public async Task DescargarListadoPdf_SinNingunaEnPreparacion_LanzaConElMotivoDeLaApi()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "{\"Message\":\"ALC no tiene ninguna reposición en preparación.\"}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() => servicio.DescargarListadoPdf("1", "ALC"));

            Assert.AreEqual("ALC no tiene ninguna reposición en preparación.", ex.Message);
        }

        [TestMethod]
        public async Task DescargarListadoPdfRecepcion_PideElDelTraspasoEnElAlmacen()
        {
            var handler = new HandlerFalso { Respuesta = "%PDF" };
            var servicio = new ServicioRecepcionReposiciones(new FactoriaFalsa(handler));

            byte[] pdf = await servicio.DescargarListadoPdf("1", "ALC", " 80893 ");

            Assert.AreEqual("GET /api/Reposiciones/Recepcion/80893/Pdf?almacen=ALC&empresa=1", handler.Urls[0]);
            Assert.AreEqual("%PDF", Encoding.ASCII.GetString(pdf));
        }

        [TestMethod]
        public async Task DescargarListadoPdfRecepcion_QueYaNoEstaPendiente_Lanza()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "{\"Message\":\"La reposición 80893 no está pendiente de recibir en ALC.\"}" };
            var servicio = new ServicioRecepcionReposiciones(new FactoriaFalsa(handler));

            RecepcionReposicionException ex = await Assert.ThrowsExceptionAsync<RecepcionReposicionException>(() => servicio.DescargarListadoPdf("1", "ALC", "80893"));

            Assert.AreEqual("La reposición 80893 no está pendiente de recibir en ALC.", ex.Message);
        }

        // ---------------------------------------------------------------- 02/12/26: descartar la reposición en preparación

        [TestMethod]
        public async Task LeerEnPreparacion_LeePuedeDescartarYAMedias()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"Lineas\":[],\"PuedeDescartar\":true,\"AMedias\":true," +
                            "\"ResumenAMedias\":\"1 de 169 líneas ya está bajada a 0.\"}"
            };

            ReposicionEnPreparacion reposicion = await new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).LeerEnPreparacion("1", "ALC");

            Assert.AreEqual(true, reposicion.PuedeDescartar);
            Assert.IsTrue(reposicion.AMedias);
            Assert.AreEqual("1 de 169 líneas ya está bajada a 0.", reposicion.ResumenAMedias);
        }

        [TestMethod]
        public async Task Descartar_MandaMotivoYLoLeidoEnLaConsulta_YLeeElResultado()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Empresa\":\"1\",\"Origen\":\"ALC\",\"Destino\":\"ALG\",\"LineasBorradas\":169,\"Unidades\":412,\"AMedias\":true," +
                            "\"CabecerasCerradas\":1,\"Mensaje\":\"Reposición de Alcobendas a Algete descartada: 169 líneas, 412 unidades.\"}"
            };

            ResultadoDescartarReposicion resultado = await new ServicioEnvioReposiciones(new FactoriaFalsa(handler))
                .Descartar("1", "ALC", "La tienda la deja para otro día", true, 12, 37);

            Assert.AreEqual("DELETE /api/Reposiciones/EnPreparacion?origen=ALC&empresa=1&motivo=La%20tienda%20la%20deja%20para%20otro%20d%C3%ADa" +
                "&confirmarAMedias=true&productosLeidos=12&unidadesLeidas=37", handler.Urls[0]);
            Assert.AreEqual(169, resultado.LineasBorradas);
            Assert.AreEqual("Reposición de Alcobendas a Algete descartada: 169 líneas, 412 unidades.", resultado.Mensaje);
        }

        [TestMethod]
        public async Task Descartar_409AMedias_LanzaReposicionAMediasConSuTexto()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Conflict,
                Respuesta = "{\"Codigo\":\"REPOSICION_A_MEDIAS\",\"Message\":\"Esta reposición está a medio preparar: tiene 12 de 169 productos ya leídos (37 unidades). " +
                            "Si la descarta, se pierde lo leído. Confírmelo expresamente.\",\"Resumen\":\"Tiene 12 de 169 productos ya leídos (37 unidades).\"," +
                            "\"Lineas\":169,\"Unidades\":412,\"LineasBajadas\":0,\"ProductosLeidos\":12,\"UnidadesLeidas\":37}"
            };

            ReposicionAMediasException ex = await Assert.ThrowsExceptionAsync<ReposicionAMediasException>(() =>
                new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).Descartar("1", "ALC", "otro día", false, 12, 37));

            StringAssert.StartsWith(ex.Message, "Esta reposición está a medio preparar: tiene 12 de 169");
            Assert.AreEqual(12, ex.Conflicto.ProductosLeidos);
            Assert.AreEqual(409, ex.Codigo);
        }

        [TestMethod]
        public async Task Descartar_Otro409_LanzaConSuTexto()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Conflict, Respuesta = "{\"Message\":\"La reposición ha cambiado mientras tanto: vuelva a cargarla.\"}" };

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() =>
                new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).Descartar("1", "ALC", "otro día", false, 0, 0));

            Assert.IsNotInstanceOfType(ex, typeof(ReposicionAMediasException));
            Assert.AreEqual("La reposición ha cambiado mientras tanto: vuelva a cargarla.", ex.Message);
        }

        [TestMethod]
        public async Task Descartar_403_EsSinPermisoConSuTexto()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Forbidden, Respuesta = "{\"Message\":\"Usted no puede descartar la reposición de Alcobendas.\"}" };

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(() =>
                new ServicioEnvioReposiciones(new FactoriaFalsa(handler)).Descartar("1", "ALC", "otro día", false, 0, 0));

            Assert.IsTrue(ex.EsSinPermiso);
            Assert.AreEqual("Usted no puede descartar la reposición de Alcobendas.", ex.Message);
        }

        // ---------------------------------------------------------------- NestoAPI 03/12/26: reimprimir en otra impresora y un solo bulto

        [TestMethod]
        public async Task ReimprimirBultos_SinElegirNada_SinCuerpoComoSiempre()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Traspaso\":\"81198\",\"Bultos\":[]}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            await servicio.ReimprimirBultos("1", "81198", null, "  ");

            Assert.AreEqual("POST /api/Reposiciones/81198/Bultos/Reimprimir?empresa=1", handler.Urls[0]);
            Assert.AreEqual(string.Empty, handler.Cuerpos[0], "Sin bulto ni impresora: la misma llamada que entiende una API anterior");
        }

        [TestMethod]
        public async Task ReimprimirBultos_ConBultoEImpresora_LosMandaYLeeElMensaje()
        {
            var handler = new HandlerFalso
            {
                Respuesta = new JObject
                {
                    ["Traspaso"] = "81198",
                    ["Impresora"] = @"\\RDS2016\etiquetas2",
                    ["Bultos"] = new JArray(new JObject { ["Codigo"] = "R81198-2", ["Bulto"] = 2, ["Total"] = 3 }),
                    ["Mensaje"] = @"1 etiqueta mandada a \\RDS2016\etiquetas2. Si no sale, revise la impresora (papel, cinta, luz roja) o elija otra y vuelva a reimprimir."
                }.ToString()
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            BultosReposicion resultado = await servicio.ReimprimirBultos("1", "81198", 2, @" \\RDS2016\etiquetas2 ");

            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual(2, (int)cuerpo["Bulto"]);
            Assert.AreEqual(@"\\RDS2016\etiquetas2", (string)cuerpo["Impresora"]);
            StringAssert.StartsWith(resultado.Mensaje, @"1 etiqueta mandada a \\RDS2016\etiquetas2.");
        }

        [TestMethod]
        public async Task ReimprimirBultos_SoloUnBulto_NoMandaImpresora()
        {
            var handler = new HandlerFalso();
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            await servicio.ReimprimirBultos("1", "81198", 3, null);

            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual(3, (int)cuerpo["Bulto"]);
            Assert.IsNull(cuerpo["Impresora"], "Sin impresora elegida, la del usuario: no se manda");
        }

        [TestMethod]
        public async Task ReimprimirBultos_ImpresoraQueNoVale_LanzaConElTextoDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.BadRequest,
                Respuesta = new JObject { ["Message"] = @"La impresora \\PC\zebra no es una impresora de etiquetas conocida. Elíjala de la lista." }.ToString()
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            EnvioReposicionException ex = await Assert.ThrowsExceptionAsync<EnvioReposicionException>(
                () => servicio.ReimprimirBultos("1", "81198", null, @"\\PC\zebra"));

            Assert.AreEqual(400, ex.Codigo);
            Assert.AreEqual(@"La impresora \\PC\zebra no es una impresora de etiquetas conocida. Elíjala de la lista.", ex.Message);
        }

        [TestMethod]
        public async Task LeerImpresorasBultos_LeeLaLista()
        {
            var handler = new HandlerFalso
            {
                Respuesta = new JArray(
                    new JObject { ["Almacen"] = "ALG", ["Nombre"] = "Algete", ["Impresora"] = @"\\RDS2016\etiquetas", ["EsLaDelUsuario"] = false },
                    new JObject { ["Almacen"] = "ALC", ["Nombre"] = "Alcobendas", ["Impresora"] = @"\\RDS2016\etiquetasalc", ["EsLaDelUsuario"] = true }).ToString()
            };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            List<ImpresoraEtiquetasBultos> lista = await servicio.LeerImpresorasBultos("1");

            Assert.AreEqual("GET /api/Reposiciones/Bultos/Impresoras?empresa=1", handler.Urls[0]);
            Assert.AreEqual(2, lista.Count);
            Assert.AreEqual(@"\\RDS2016\etiquetasalc", lista[1].Impresora);
            Assert.IsTrue(lista[1].EsLaDelUsuario);
        }

        [TestMethod]
        [DataRow(HttpStatusCode.NotFound)]
        [DataRow(HttpStatusCode.InternalServerError)]
        public async Task LeerImpresorasBultos_ApiAnteriorOError_Null(HttpStatusCode codigo)
        {
            var handler = new HandlerFalso { Codigo = codigo, Respuesta = "{\"Message\":\"No HTTP resource was found\"}" };
            var servicio = new ServicioEnvioReposiciones(new FactoriaFalsa(handler));

            Assert.IsNull(await servicio.LeerImpresorasBultos("1"));
        }
    }
}

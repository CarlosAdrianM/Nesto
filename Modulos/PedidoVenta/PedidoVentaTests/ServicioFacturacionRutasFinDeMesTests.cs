using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoVenta.Models.Facturas;
using Nesto.Modulos.PedidoVenta.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1522: las llamadas del fin de mes (previa, facturar y preferencia del cliente) por IClienteApiFactory, con los
    /// nombres exactos de la API y tolerantes a los campos del plazo legal (rama de la API sin mezclar).
    /// </summary>
    [TestClass]
    public class ServicioFacturacionRutasFinDeMesTests
    {
        private class RespuestaFija : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public HttpMethod Metodo { get; private set; }
            public string Url { get; private set; }
            public string Cuerpo { get; private set; }

            public RespuestaFija(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Metodo = request.Method;
                Url = request.RequestUri.ToString();
                Cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo ?? string.Empty, Encoding.UTF8, "application/json") };
            }
        }

        private IServicioAutenticacion autenticacion;

        private ServicioFacturacionRutas Servicio(RespuestaFija handler)
        {
            autenticacion = A.Fake<IServicioAutenticacion>();
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("https://api.prueba.test/api/") });
            return new ServicioFacturacionRutas(factory, autenticacion);
        }

        private const string PREVIA_SIN_PLAZO_LEGAL = "{\"Empresa\":\"1\",\"FechaCorte\":\"2026-11-30T00:00:00\",\"Grupos\":[{\"Clave\":\"1|2341|2|G21\"," +
            "\"Huella\":\"ab12\",\"Empresa\":\"1\",\"Cliente\":\"2341\",\"Contacto\":\"2\",\"JuntarContactos\":false,\"ContactosIncluidos\":[\"2\"],\"IVA\":\"G21\"," +
            "\"PedidoDestino\":930002,\"Pedidos\":[{\"Pedido\":930002,\"Contacto\":\"2\",\"Albaranes\":[700003,700004],\"Lineas\":4,\"BaseImponible\":200.0,\"Total\":242.0}]," +
            "\"BaseImponible\":200.0,\"Total\":242.0,\"FormaPago\":\"RCB\",\"PlazosPago\":\"1/30\",\"Nombre\":\"Peluquería Prueba\",\"Direccion\":\"Calle 1\"," +
            "\"CodigoPostal\":\"28001\",\"Poblacion\":\"Madrid\",\"Provincia\":\"Madrid\",\"Aviso\":null}],\"Saltados\":[{\"Empresa\":\"1\",\"Cliente\":\"27593\"," +
            "\"Contacto\":null,\"Clave\":null,\"Pedidos\":[929999],\"Motivo\":\"Con P.O.\"}],\"Errores\":[],\"Avisos\":[],\"BaseImponible\":200.0,\"Total\":242.0}";

        [TestMethod]
        public async Task Previa_PostAPrevia_ConEmpresaYFecha_YLeeLosGrupos()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, PREVIA_SIN_PLAZO_LEGAL);

            PreviaFinDeMesDTO previa = await Servicio(handler).PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "3", FechaCorte = "2026-11-30" });

            Assert.AreEqual(HttpMethod.Post, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes/Previa", handler.Url);
            var cuerpo = JObject.Parse(handler.Cuerpo);
            Assert.AreEqual("3", (string)cuerpo["Empresa"]);
            Assert.AreEqual("2026-11-30", (string)cuerpo["FechaCorte"]);
            Assert.IsNull(cuerpo["ClientesExcluidos"], "lo que no se manda va ausente");
            Assert.IsNull(cuerpo["GruposConfirmados"]);
            Assert.IsNull(cuerpo["PlazoLegalAceptado"]);
            Assert.IsNull(cuerpo["Cliente"]);
            GrupoPreviaFinDeMesDTO grupo = previa.Grupos[0];
            Assert.AreEqual("1|2341|2|G21", grupo.Clave);
            Assert.AreEqual("ab12", grupo.Huella);
            Assert.AreEqual(930002, grupo.PedidoDestino);
            CollectionAssert.AreEqual(new[] { 700003, 700004 }, grupo.Pedidos[0].Albaranes);
            Assert.AreEqual("1/30", grupo.PlazosPago);
            Assert.IsNull(grupo.PlazoLegal, "sin la rama del plazo legal no viene");
            Assert.IsNull(previa.GruposQueSuperanPlazoLegal);
            Assert.AreEqual(929999, previa.Saltados[0].PrimerPedido);
        }

        /// <summary>El contrato real de la API (01/12/26): plazo legal, sin completar, fecha de cada albarán y retenidos.</summary>
        private const string PREVIA_COMPLETA = "{\"Empresa\":\"1\",\"FechaCorte\":\"2026-11-30T00:00:00\",\"Grupos\":[{\"Clave\":\"1|12345|0|G21\",\"Huella\":\"h1\"," +
            "\"Empresa\":\"1\",\"Cliente\":\"12345\",\"Contacto\":\"0\",\"PedidoDestino\":930001,\"Pedidos\":[{\"Pedido\":930001,\"Contacto\":\"0\",\"Albaranes\":[732380,732400]," +
            "\"AlbaranesDetalle\":[{\"Numero\":732380,\"Fecha\":\"2026-11-03T00:00:00\"},{\"Numero\":732400,\"Fecha\":\"2026-11-20T00:00:00\"}],\"Lineas\":2,\"BaseImponible\":100.0,\"Total\":121.0}]," +
            "\"PlazoLegal\":{\"Calculable\":true,\"Supera\":true,\"DiasMaximos\":60,\"AlbaranMasAntiguo\":732380,\"FechaEntregaMasAntigua\":\"2026-11-03T00:00:00\"," +
            "\"UltimoVencimiento\":\"2027-01-20T00:00:00\",\"Dias\":78,\"DiasDeExceso\":18,\"Vencimientos\":[\"2026-12-20T00:00:00\",\"2027-01-20T00:00:00\"]," +
            "\"FormaPago\":\"RCB\",\"PlazosPago\":\"2/30/60\",\"Texto\":\"El cliente 12345/0 pagaría a 78 días\"}," +
            "\"SinCompletar\":true,\"PedidosSinCompletar\":[{\"Pedido\":930001,\"LineasPendientes\":3}]}]," +
            "\"Saltados\":[{\"Empresa\":\"1\",\"Cliente\":\"40183\",\"Clave\":\"1|40183|0|G21\",\"Pedidos\":[930050],\"Motivo\":\"Retenido por manuel hasta el 15/12: espera\",\"Codigo\":\"RETENIDO\"}]," +
            "\"GruposQueSuperanPlazoLegal\":{\"Cantidad\":1,\"Claves\":[\"1|12345|0|G21\"],\"DiasMaximos\":60}," +
            "\"GruposSinCompletar\":{\"Cantidad\":1,\"Claves\":[\"1|12345|0|G21\"]}," +
            "\"Retenidos\":[{\"Empresa\":\"1\",\"Cliente\":\"40183\",\"Nombre\":\"Centro Prueba\",\"Mes\":\"2026-11-01T00:00:00\",\"Motivo\":\"espera\",\"Usuario\":\"manuel\"," +
            "\"FechaTope\":\"2026-12-15T00:00:00\",\"Albaranes\":[{\"Numero\":732500,\"Fecha\":\"2026-11-10T00:00:00\",\"Pedido\":930050,\"Base\":0.0,\"BaseCero\":true}],\"Base\":0.0}]}";

        /// <summary>Novedad 1811 (en la API, apagada): la previa puede traer AlCompletar y PedidoAlCompletar; aún no se usan y no estorban.</summary>
        [TestMethod]
        public async Task Previa_ConLosCamposNuevosDeAlCompletar_SeLeeIgual()
        {
            string json = PREVIA_COMPLETA.Substring(0, PREVIA_COMPLETA.Length - 1)
                .Replace("\"LineasPendientes\":3}", "\"LineasPendientes\":3,\"Tramo\":\"NecesitaDecision\",\"Decision\":null,\"MesesSinCompletar\":2}")
                .Replace("\"SinCompletar\":true,", "\"SinCompletar\":true,\"PedidoAlCompletar\":930001,")
                + ",\"AlCompletar\":{\"Modo\":\"Apagado\",\"Aplica\":false,\"Cierre\":\"2026-12\",\"FaltaTabla\":true,\"PendientesDeDecidir\":0,\"Pedidos\":[]}}";

            PreviaFinDeMesDTO previa = await Servicio(new RespuestaFija(HttpStatusCode.OK, json)).PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" });

            Assert.AreEqual("1|12345|0|G21", previa.Grupos.Single().Clave);
            Assert.AreEqual(3, previa.Grupos[0].PedidosSinCompletar[0].LineasPendientes);
        }

        [TestMethod]
        public async Task Previa_ContratoReal_PlazoLegalSinCompletarFechasYRetenidos()
        {
            PreviaFinDeMesDTO previa = await Servicio(new RespuestaFija(HttpStatusCode.OK, PREVIA_COMPLETA)).PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" });

            GrupoPreviaFinDeMesDTO grupo = previa.Grupos[0];
            PlazoLegalFinDeMesDTO plazo = grupo.PlazoLegal;
            Assert.IsTrue(plazo.Calculable);
            Assert.IsTrue(plazo.Supera);
            Assert.AreEqual(60, plazo.DiasMaximos);
            Assert.AreEqual(732380, plazo.AlbaranMasAntiguo);
            Assert.AreEqual(new DateTime(2026, 11, 3), plazo.FechaEntregaMasAntigua);
            Assert.AreEqual(78, plazo.Dias);
            Assert.AreEqual(18, plazo.DiasDeExceso);
            CollectionAssert.AreEqual(new[] { new DateTime(2026, 12, 20), new DateTime(2027, 1, 20) }, plazo.Vencimientos);
            Assert.AreEqual("2/30/60", plazo.PlazosPago);
            Assert.AreEqual(1, previa.GruposQueSuperanPlazoLegal.Cantidad);
            Assert.AreEqual("1|12345|0|G21", previa.GruposQueSuperanPlazoLegal.Claves[0]);
            Assert.IsTrue(grupo.SinCompletar);
            Assert.AreEqual(3, grupo.PedidosSinCompletar[0].LineasPendientes);
            Assert.AreEqual(1, previa.GruposSinCompletar.Cantidad);
            Assert.AreEqual(new DateTime(2026, 11, 3), grupo.Pedidos[0].AlbaranesDetalle[0].Fecha);
            Assert.AreEqual(732400, grupo.Pedidos[0].AlbaranesDetalle[1].Numero);
            Assert.AreEqual("RETENIDO", previa.Saltados[0].Codigo);
            RetenidoFinDeMesDTO retenido = previa.Retenidos[0];
            Assert.AreEqual("40183", retenido.Cliente);
            Assert.AreEqual(new DateTime(2026, 11, 1), retenido.Mes);
            Assert.AreEqual(new DateTime(2026, 12, 15), retenido.FechaTope);
            Assert.AreEqual("manuel", retenido.Usuario);
            Assert.IsTrue(retenido.Albaranes[0].BaseCero);
            Assert.AreEqual("noviembre de 2026", retenido.TextoMes);
        }

        [TestMethod]
        public async Task Facturar_LeeElPlazoLegalDeLaFacturaYDelSaltado()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK,
                "{\"Facturas\":[{\"Clave\":\"1|1|0|G21\",\"NumeroFactura\":\"NV26/9\",\"PlazoLegal\":{\"Calculable\":true,\"Supera\":true,\"Dias\":70,\"DiasDeExceso\":10,\"Texto\":\"70 días\"}}]," +
                "\"Saltados\":[{\"Clave\":\"1|2|0|G21\",\"Codigo\":\"PLAZO_LEGAL_SIN_ACEPTAR\",\"PlazoLegal\":{\"Calculable\":true,\"Supera\":true,\"Texto\":\"80 días\"},\"Motivo\":\"80 días. No se ha facturado\"}]}");

            ResultadoFacturacionFinDeMesDTO resultado = await Servicio(handler).FacturarFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" });

            Assert.AreEqual("70 días", resultado.Facturas[0].TextoPlazoLegal);
            Assert.AreEqual(10, resultado.Facturas[0].PlazoLegal.DiasDeExceso);
            Assert.AreEqual("80 días", resultado.Saltados[0].PlazoLegal.Texto);
        }

        // ---------- Cambiar forma y plazos de pago de un grupo ----------

        private const string CAMBIO_PLAZOS = "{\"Ensayo\":true,\"Grupo\":{\"Clave\":\"1|12345|0|G21\",\"Huella\":\"h2\",\"PlazosPago\":\"1/30\"," +
            "\"PlazoLegal\":{\"Calculable\":true,\"Supera\":false,\"Dias\":47,\"Vencimientos\":[\"2026-12-20T00:00:00\"]}}," +
            "\"Pedidos\":[{\"Pedido\":930001,\"FormaPagoAnterior\":\"RCB\",\"PlazosPagoAnterior\":\"2/30/60\",\"PrimerVencimientoAnterior\":\"2026-12-20T00:00:00\"," +
            "\"FormaPago\":\"RCB\",\"PlazosPago\":\"1/30\",\"PrimerVencimiento\":\"2026-12-20T00:00:00\",\"CccCambiada\":false}],\"Avisos\":[\"Aviso X\"]}";

        [TestMethod]
        public async Task CambiarPlazos_PutConClaveHuellaYEnsayo_YLeeElGrupoRecalculado()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, CAMBIO_PLAZOS);

            CambioPlazosGrupoFinDeMesDTO cambio = await Servicio(handler).CambiarPlazosGrupoFinDeMes(new CambiarPlazosGrupoFinDeMesRequestDTO
            {
                Empresa = "1",
                FechaCorte = "2026-11-30",
                Clave = "1|12345|0|G21",
                Huella = "h1",
                FormaPago = null,
                PlazosPago = "1/30",
                Ensayo = true
            });

            Assert.AreEqual(HttpMethod.Put, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes/Grupos/Plazos", handler.Url);
            var cuerpo = JObject.Parse(handler.Cuerpo);
            Assert.AreEqual("1", (string)cuerpo["Empresa"]);
            Assert.AreEqual("2026-11-30", (string)cuerpo["FechaCorte"]);
            Assert.AreEqual("1|12345|0|G21", (string)cuerpo["Clave"]);
            Assert.AreEqual("h1", (string)cuerpo["Huella"]);
            Assert.AreEqual(JTokenType.Null, cuerpo["FormaPago"].Type, "null = no cambia la forma de pago");
            Assert.AreEqual("1/30", (string)cuerpo["PlazosPago"]);
            Assert.IsTrue((bool)cuerpo["Ensayo"]);
            Assert.IsTrue(cambio.Ensayo);
            Assert.AreEqual("h2", cambio.Grupo.Huella);
            Assert.IsFalse(cambio.Grupo.PlazoLegal.Supera);
            Assert.AreEqual(47, cambio.Grupo.PlazoLegal.Dias);
            Assert.AreEqual("2/30/60", cambio.Pedidos[0].PlazosPagoAnterior);
            Assert.AreEqual("Pedido 930001: RCB 2/30/60 (1.er vto. 20/12/2026) → RCB 1/30 (1.er vto. 20/12/2026)", cambio.Pedidos[0].TextoCambio);
            Assert.AreEqual("Aviso X", cambio.Avisos[0]);
        }

        [DataTestMethod]
        [DataRow(HttpStatusCode.BadRequest, "{\"Message\":\"La forma de pago XYZ no existe en la empresa 1.\"}", "La forma de pago XYZ no existe en la empresa 1.")]
        [DataRow(HttpStatusCode.Conflict, "\"El grupo ha cambiado desde la vista previa: actualice la vista previa y vuelva a intentarlo.\"", "El grupo ha cambiado desde la vista previa: actualice la vista previa y vuelva a intentarlo.")]
        public async Task CambiarPlazos_400Y409_LanzanConElTextoYElCodigo(HttpStatusCode codigo, string cuerpo, string texto)
        {
            var handler = new RespuestaFija(codigo, cuerpo);

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFinDeMesException>(() => Servicio(handler).CambiarPlazosGrupoFinDeMes(
                new CambiarPlazosGrupoFinDeMesRequestDTO { Clave = "1|1|0|G21", Huella = "h", PlazosPago = "1/30", Ensayo = true }));

            Assert.AreEqual(texto, ex.Message);
            Assert.AreEqual(codigo, ex.StatusCode);
        }

        // ---------- Retenciones y albaranes del mes anterior ----------

        [TestMethod]
        public async Task Retener_PutConEmpresaYMotivo_SinMesSiNoSeDice()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK,
                "{\"Empresa\":\"1\",\"Cliente\":\"40183\",\"Mes\":\"2026-11-01T00:00:00\",\"Motivo\":\"espera\",\"Usuario\":\"Alfredo\",\"Fecha\":\"2026-12-01T10:00:00\",\"FechaTope\":\"2026-12-15T00:00:00\",\"DiasHastaTope\":14}");

            RetenidoFinDeMesDTO retenido = await Servicio(handler).RetenerClienteFinDeMes(" 1 ", " 40183 ", " espera al siguiente pedido ", null);

            Assert.AreEqual(HttpMethod.Put, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes/Retenciones/40183", handler.Url);
            var cuerpo = JObject.Parse(handler.Cuerpo);
            Assert.AreEqual("1", (string)cuerpo["Empresa"]);
            Assert.AreEqual("espera al siguiente pedido", (string)cuerpo["Motivo"]);
            Assert.IsNull(cuerpo["Mes"], "sin mes, el de la API por defecto");
            Assert.AreEqual(14, retenido.DiasHastaTope);
            Assert.AreEqual(new DateTime(2026, 12, 15), retenido.FechaTope);
        }

        [TestMethod]
        public async Task Retener_403ConTexto_LanzaConElTexto()
        {
            var handler = new RespuestaFija(HttpStatusCode.Forbidden, "\"Solo pueden retener los albaranes del cliente 40183 Facturación, Administración, Dirección, su vendedor o su jefe de ventas.\"");

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFinDeMesException>(() => Servicio(handler).RetenerClienteFinDeMes("1", "40183", "x", null));

            StringAssert.StartsWith(ex.Message, "Solo pueden retener los albaranes del cliente 40183");
            Assert.AreEqual(HttpStatusCode.Forbidden, ex.StatusCode);
        }

        [TestMethod]
        public async Task Levantar_DeleteConEmpresaYMes_DevuelveElTexto()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, "\"Levantada la retención del cliente 40183 (noviembre de 2026): entrará en el próximo fin de mes.\"");

            string texto = await Servicio(handler).LevantarRetencionFinDeMes("3", "40183", new DateTime(2026, 11, 1));

            Assert.AreEqual(HttpMethod.Delete, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes/Retenciones/40183?empresa=3&mes=2026-11", handler.Url);
            Assert.IsNull(handler.Cuerpo);
            StringAssert.StartsWith(texto, "Levantada la retención del cliente 40183");
        }

        [TestMethod]
        public async Task AlbaranesMesAnterior_GetSinParametros_YLeeElInforme()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK,
                "{\"Mes\":\"2026-11-01T00:00:00\",\"FechaTope\":\"2026-12-15T00:00:00\",\"DiasHastaTope\":14,\"Texto\":\"Quedan 3 albaranes de noviembre sin facturar\"," +
                "\"Retenidos\":[{\"Empresa\":\"1\",\"Cliente\":\"40183\",\"Nombre\":\"A\",\"Albaranes\":[{\"Numero\":1,\"Fecha\":\"2026-11-10T00:00:00\",\"Pedido\":9,\"Base\":10.0}],\"Base\":10.0,\"Motivo\":\"espera\",\"Usuario\":\"manuel\",\"Retenido\":true}]," +
                "\"NoRetenidos\":[{\"Empresa\":\"3\",\"Cliente\":\"5\",\"Nombre\":\"B\",\"Albaranes\":[{\"Numero\":2,\"Pedido\":8,\"Base\":20.0}],\"Base\":20.0,\"Retenido\":false}]," +
                "\"AlbaranesBaseCero\":[{\"Empresa\":\"1\",\"Cliente\":\"6\",\"Numero\":3,\"Pedido\":7,\"Base\":0.0,\"BaseCero\":true}],\"Albaranes\":3,\"Base\":30.0}");

            InformeAlbaranesSinFacturarDTO informe = await Servicio(handler).AlbaranesMesAnteriorSinFacturar(null, null);

            Assert.AreEqual(HttpMethod.Get, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/AlbaranesMesAnteriorSinFacturar", handler.Url);
            Assert.AreEqual(3, informe.Albaranes);
            Assert.AreEqual(14, informe.DiasHastaTope);
            Assert.IsTrue(informe.Retenidos[0].Retenido);
            Assert.AreEqual("manuel", informe.Retenidos[0].Usuario);
            Assert.AreEqual(20m, informe.NoRetenidos[0].Base);
            Assert.AreEqual(3, informe.AlbaranesBaseCero[0].Numero);

            await Servicio(handler).AlbaranesMesAnteriorSinFacturar("3", "2026-10");
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/AlbaranesMesAnteriorSinFacturar?empresa=3&mes=2026-10", handler.Url);
        }

        [TestMethod]
        public async Task Facturar_MandaGruposConfirmadosExcluidosYPlazoLegalAceptado_YLeeElResultado()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK,
                "{\"Empresa\":\"1\",\"Facturas\":[{\"Empresa\":\"1\",\"Cliente\":\"2341\",\"Contacto\":\"2\",\"Clave\":\"1|2341|2|G21\",\"PedidoDestino\":930002," +
                "\"PedidosReunidos\":[930002],\"LineasMovidas\":0,\"NumeroFactura\":\"NV26/1\"}],\"Saltados\":[{\"Clave\":\"1|1|0|G21\",\"Codigo\":\"PLAZO_LEGAL_SIN_ACEPTAR\"," +
                "\"Motivo\":\"Supera\"}],\"Errores\":[],\"Avisos\":[\"El grupo X de la vista previa ya no está en el fin de mes\"]}");

            ResultadoFacturacionFinDeMesDTO resultado = await Servicio(handler).FacturarFinDeMes(new FacturarFinDeMesRequestDTO
            {
                Empresa = "1",
                FechaCorte = "2026-11-30",
                ClientesExcluidos = new List<string> { "40183" },
                GruposConfirmados = new List<GrupoConfirmadoFinDeMesDTO> { new() { Clave = "1|2341|2|G21", Huella = "ab12" } },
                PlazoLegalAceptado = new List<string> { "1|2341|2|G21" }
            });

            Assert.AreEqual(HttpMethod.Post, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes", handler.Url);
            var cuerpo = JObject.Parse(handler.Cuerpo);
            Assert.AreEqual("40183", (string)cuerpo["ClientesExcluidos"][0]);
            Assert.AreEqual("1|2341|2|G21", (string)cuerpo["GruposConfirmados"][0]["Clave"]);
            Assert.AreEqual("ab12", (string)cuerpo["GruposConfirmados"][0]["Huella"]);
            Assert.AreEqual("1|2341|2|G21", (string)cuerpo["PlazoLegalAceptado"][0]);
            Assert.AreEqual("NV26/1", resultado.Facturas[0].NumeroFactura);
            Assert.AreEqual("1|2341|2|G21", resultado.Facturas[0].Clave);
            Assert.AreEqual("2", resultado.Facturas[0].Contacto);
            Assert.AreEqual("PLAZO_LEGAL_SIN_ACEPTAR", resultado.Saltados[0].Codigo);
            Assert.AreEqual(1, resultado.Avisos.Count);
        }

        [TestMethod]
        public async Task Facturar_400_LanzaConElTextoDeLaApi()
        {
            var handler = new RespuestaFija(HttpStatusCode.BadRequest, "{\"Message\":\"No ha confirmado ningún grupo de la vista previa: no hay nada que facturar.\"}");

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFinDeMesException>(() => Servicio(handler).FacturarFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" }));

            Assert.AreEqual("No ha confirmado ningún grupo de la vista previa: no hay nada que facturar.", ex.Message);
        }

        [TestMethod]
        public async Task Previa_401_LimpiaElToken()
        {
            var handler = new RespuestaFija(HttpStatusCode.Unauthorized, string.Empty);
            ServicioFacturacionRutas servicio = Servicio(handler);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() => servicio.PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" }));

            A.CallTo(() => autenticacion.LimpiarToken()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task GuardarPreferencia_PutConEmpresaYJuntarContactos()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK,
                "{\"Empresa\":\"3\",\"Cliente\":\"2341\",\"JuntarContactos\":true,\"PorDefecto\":false,\"Usuario\":\"Alfredo\",\"Fecha\":\"2026-12-01T10:00:00\"}");

            PreferenciaClienteFinDeMesDTO preferencia = await Servicio(handler).GuardarPreferenciaClienteFinDeMes("3  ", " 2341 ", true);

            Assert.AreEqual(HttpMethod.Put, handler.Metodo);
            Assert.AreEqual("https://api.prueba.test/api/FacturacionRutas/FinDeMes/Clientes/2341", handler.Url);
            var cuerpo = JObject.Parse(handler.Cuerpo);
            Assert.AreEqual("3", (string)cuerpo["Empresa"]);
            Assert.IsTrue((bool)cuerpo["JuntarContactos"]);
            Assert.IsTrue(preferencia.JuntarContactos);
            Assert.IsFalse(preferencia.PorDefecto);
        }

        [TestMethod]
        public async Task GuardarPreferencia_403SinCuerpo_DiceQuienPuede()
        {
            var handler = new RespuestaFija(HttpStatusCode.Forbidden, string.Empty);

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFinDeMesException>(() => Servicio(handler).GuardarPreferenciaClienteFinDeMes("1", "2341", false));

            StringAssert.Contains(ex.Message, "Administración, Facturación, Dirección e Informática");
        }
    }
}

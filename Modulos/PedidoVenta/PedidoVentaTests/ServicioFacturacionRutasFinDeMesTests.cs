using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoVenta.Models.Facturas;
using Nesto.Modulos.PedidoVenta.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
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

        [TestMethod]
        public async Task Previa_ConElPlazoLegal_LoLee_SeaNumeroOLista()
        {
            string json = "{\"Grupos\":[{\"Clave\":\"1|1|0|G21\",\"PlazoLegal\":{\"FechaEntregaMasAntigua\":\"2026-10-02T00:00:00\",\"UltimoVencimiento\":\"2026-12-16T00:00:00\"," +
                "\"Dias\":75,\"DiasDeExceso\":15,\"Supera\":true,\"Texto\":\"75 días\",\"OtroCampoNuevo\":1}}],\"GruposQueSuperanPlazoLegal\":1}";
            PreviaFinDeMesDTO previa = await Servicio(new RespuestaFija(HttpStatusCode.OK, json)).PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" });

            PlazoLegalFinDeMesDTO plazo = previa.Grupos[0].PlazoLegal;
            Assert.IsTrue(plazo.Supera);
            Assert.AreEqual(15, plazo.DiasDeExceso);
            Assert.AreEqual(new DateTime(2026, 12, 16), plazo.UltimoVencimiento);
            Assert.AreEqual("75 días", plazo.Texto);
            Assert.AreEqual(1, (int)previa.GruposQueSuperanPlazoLegal);

            PreviaFinDeMesDTO conLista = await Servicio(new RespuestaFija(HttpStatusCode.OK, "{\"GruposQueSuperanPlazoLegal\":[\"1|1|0|G21\"]}"))
                .PreviaFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" });
            Assert.AreEqual(JTokenType.Array, conLista.GruposQueSuperanPlazoLegal.Type);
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

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Servicio(handler).FacturarFinDeMes(new FacturarFinDeMesRequestDTO { Empresa = "1" }));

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

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Servicio(handler).GuardarPreferenciaClienteFinDeMes("1", "2341", false));

            StringAssert.Contains(ex.Message, "Administración, Facturación, Dirección e Informática");
        }
    }
}

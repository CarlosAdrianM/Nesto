using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// NestoAPI#849 (01/12/26): el enlace de pago creado desde un pedido manda PedidoRelacionado (el enlace guarda su pedido aunque el
    /// concepto sea texto libre). Si la API no ha podido guardarlo, la respuesta trae el aviso PedidoNoGuardado (el enlace se crea igual).
    /// </summary>
    [TestClass]
    public class EnlacePagoPedidoRelacionadoTests
    {
        private class Respuesta : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public List<string> Cuerpos { get; } = new List<string>();
            public List<string> Urls { get; } = new List<string>();

            public Respuesta(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri.ToString());
                Cuerpos.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo ?? string.Empty) };
            }
        }

        private static PedidoVentaService Servicio(Respuesta handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            return new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory);
        }

        [TestMethod]
        public async Task EnviarCobroTarjeta_MandaElPedidoRelacionado_YDevuelveLaPagina()
        {
            var handler = new Respuesta(HttpStatusCode.OK, "{\"IdPago\":55,\"UrlPaginaPago\":\"https://pago.example/abc\",\"Avisos\":[]}");

            RespuestaEnlacePago respuesta = await Servicio(handler).EnviarCobroTarjeta("cliente@example.com", null, 121M, "927295", "1  ", "30676 ");

            StringAssert.EndsWith(handler.Urls[0], "api/Pagos");
            JObject solicitud = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual(927295, (int)solicitud["PedidoRelacionado"]);
            Assert.AreEqual("Pago pedido 927295 de Nueva Visión", (string)solicitud["Descripcion"], "El concepto, como siempre");
            Assert.AreEqual("1", (string)solicitud["Empresa"]);
            Assert.AreEqual("30676", (string)solicitud["Cliente"]);
            Assert.AreEqual("https://pago.example/abc", respuesta.UrlPaginaPago);
            Assert.IsNull(respuesta.TextoAviso);
        }

        [TestMethod]
        public async Task EnviarCobroTarjeta_ConPedidoNoGuardado_DevuelveElAvisoSinLanzar()
        {
            var handler = new Respuesta(HttpStatusCode.OK,
                "{\"UrlPaginaPago\":\"https://pago.example/abc\",\"Avisos\":[{\"Codigo\":\"PedidoNoGuardado\",\"Texto\":\"No se ha podido asociar el pedido 927295 al enlace (no existe o no es de este cliente): el enlace se ha creado igual, sin pedido.\"}]}");

            RespuestaEnlacePago respuesta = await Servicio(handler).EnviarCobroTarjeta("cliente@example.com", null, 121M, "927295", "1", "30676");

            Assert.AreEqual("https://pago.example/abc", respuesta.UrlPaginaPago);
            Assert.AreEqual("No se ha podido asociar el pedido 927295 al enlace (no existe o no es de este cliente): el enlace se ha creado igual, sin pedido.",
                respuesta.TextoAviso);
        }

        [TestMethod]
        public async Task EnviarCobroTarjeta_SinNumeroDePedido_NoMandaPedidoRelacionado()
        {
            var handler = new Respuesta(HttpStatusCode.OK, "{\"UrlPaginaPago\":\"https://pago.example/abc\"}");

            _ = await Servicio(handler).EnviarCobroTarjeta("cliente@example.com", null, 121M, "0", "1", "30676");

            JObject solicitud = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual(JTokenType.Null, solicitud["PedidoRelacionado"].Type);
        }

        [TestMethod]
        public async Task EnviarCobroTarjeta_ConError_SigueLanzando()
        {
            var handler = new Respuesta(HttpStatusCode.BadRequest, "{\"Message\":\"El importe no es válido\"}");

            Exception ex = await Assert.ThrowsExceptionAsync<Exception>(() => Servicio(handler).EnviarCobroTarjeta("c@example.com", null, 0M, "927295", "1", "30676"));

            StringAssert.Contains(ex.Message, "El importe no es válido");
        }

        [TestMethod]
        public void TextoAviso_SoloElDePedidoNoGuardado()
        {
            RespuestaEnlacePago respuesta = RespuestaEnlacePago.Leer(
                "{\"Avisos\":[{\"Codigo\":\"PedidoContraReembolso\",\"Texto\":\"Va contra reembolso\"},{\"Codigo\":\"PedidoNoGuardado\",\"Texto\":\"Sin pedido\"}]}");

            Assert.AreEqual("Sin pedido", respuesta.TextoAviso);
            Assert.AreEqual(2, respuesta.Avisos.Count, "Los demás avisos se conservan");
        }

        [TestMethod]
        public void Leer_SinCuerpoOConBasura_DevuelveUnaRespuestaVacia()
        {
            Assert.IsNull(RespuestaEnlacePago.Leer(null).UrlPaginaPago);
            Assert.AreEqual(0, RespuestaEnlacePago.Leer("no es json").Avisos.Count);
            Assert.IsNull(RespuestaEnlacePago.Leer("{\"Avisos\":null}").TextoAviso);
        }

        [DataTestMethod]
        [DataRow("927295", 927295)]
        [DataRow(" 927295 ", 927295)]
        [DataRow("0", null)]
        [DataRow("", null)]
        [DataRow(null, null)]
        [DataRow("abc", null)]
        public void PedidoRelacionado_SoloUnNumeroPositivo(string pedido, int? esperado)
        {
            Assert.AreEqual(esperado, RespuestaEnlacePago.PedidoRelacionado(pedido));
        }
    }
}

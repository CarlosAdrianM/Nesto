using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Infrastructure.Tests
{
    /// <summary>Nesto#546 (NestoAPI#693): los pedidos con la fecha en riesgo contra api/PedidosVenta/PromesaEnRiesgo.</summary>
    [TestClass]
    public class PedidosPromesaRiesgoServicioTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Cuerpos = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "[]";

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.PathAndQuery);
                Cuerpos.Add(request.Content == null ? null : request.Content.ReadAsStringAsync().Result);
                return Task.FromResult(new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") });
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        private const string RIESGO = "{\"Id\":3,\"Empresa\":\"1\",\"Pedido\":928908,\"Cliente\":\"40353\",\"Contacto\":\"0\",\"NombreCliente\":\"Peluquería Prueba\"," +
            "\"Vendedor\":\"JGP\",\"VendedorPeluqueria\":null,\"Ruta\":\"16\",\"FechaPrometida\":\"2026-10-22T00:00:00\",\"FechaNueva\":null,\"SinFecha\":true," +
            "\"DiasRetraso\":null,\"Motivo\":\"Faltan 2 de 3 del producto 42485: Reina mandó 1 de 3 en la reposición 81094.\",\"Evento\":\"reposición 81094 de Reina\"," +
            "\"Detectado\":\"2026-10-21T10:05:00\",\"Actualizado\":\"2026-10-21T10:05:00\",\"AvisadoCampana\":\"2026-10-21T10:05:01\",\"AvisadoCorreo\":null," +
            "\"Resuelto\":null,\"MotivoResolucion\":null,\"EstaResuelto\":false}";

        [TestMethod]
        public async Task Leer_PideLaEmpresa_YPorDefectoSoloPendientes()
        {
            var handler = new HandlerFalso { Respuesta = "[" + RIESGO + "]" };

            List<PedidoPromesaRiesgo> filas = await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).Leer("1  ", false);

            Assert.AreEqual("GET /api/PedidosVenta/PromesaEnRiesgo?empresa=1", handler.Urls[0]);
            Assert.AreEqual(1, filas.Count);
            Assert.AreEqual(928908, filas[0].Pedido);
            Assert.AreEqual("Peluquería Prueba", filas[0].NombreCliente);
            Assert.IsTrue(filas[0].SinFecha);
            Assert.IsNull(filas[0].DiasRetraso);
            Assert.IsFalse(filas[0].EstaResuelto);
            Assert.AreEqual(new DateTime(2026, 10, 22), filas[0].FechaPrometida);
        }

        [TestMethod]
        public async Task Leer_ConResueltos_LoPide()
        {
            var handler = new HandlerFalso();

            await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).Leer("1", true);

            Assert.AreEqual("GET /api/PedidosVenta/PromesaEnRiesgo?empresa=1&resueltos=true", handler.Urls[0]);
        }

        [TestMethod]
        public async Task Leer_Si403_LanzaConElMensajeDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Forbidden,
                Respuesta = "{\"Message\":\"Solo puede ver los pedidos de su vendedor o de los vendedores de su equipo.\"}"
            };

            try
            {
                await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).Leer("1", false);
                Assert.Fail("Tenía que lanzar");
            }
            catch (PedidosPromesaRiesgoException ex)
            {
                Assert.AreEqual(403, ex.Codigo);
                StringAssert.Contains(ex.Message, "Solo puede ver los pedidos de su vendedor");
            }
        }

        [TestMethod]
        public void DiasRetraso_EsLaDiferenciaEnDias()
        {
            var riesgo = new PedidoPromesaRiesgo { FechaPrometida = new DateTime(2026, 10, 22), FechaNueva = new DateTime(2026, 10, 24, 15, 0, 0) };

            Assert.AreEqual(2, riesgo.DiasRetraso);
            Assert.IsFalse(riesgo.SinFecha);
        }

        // ---------- Sugerencia 1585 (03/12/26): «solo mis pedidos», aparte del canal ----------

        private const string AVISOS_CON_ALCANCE = "{\"Valor\":\"Todo\",\"Texto\":\"Campana y correo resumen\",\"Opciones\":[{\"Valor\":\"Todo\",\"Texto\":\"Campana y correo resumen\"}]," +
            "\"Alcance\":\"SoloMios\",\"TextoAlcance\":\"Solo mis pedidos (los que llevo o grabé)\",\"OpcionesAlcance\":[" +
            "{\"Valor\":\"Todos\",\"Texto\":\"Todos los que me tocan (también los de mi equipo)\"},{\"Valor\":\"SoloMios\",\"Texto\":\"Solo mis pedidos (los que llevo o grabé)\"}]}";

        [TestMethod]
        public async Task LeerAvisos_TraeElAlcanceYSusOpciones_1585()
        {
            var handler = new HandlerFalso { Respuesta = AVISOS_CON_ALCANCE };

            AvisosPromesaRiesgo avisos = await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).LeerAvisos();

            Assert.AreEqual("GET /api/PedidosVenta/PromesaEnRiesgo/Avisos", handler.Urls[0]);
            Assert.AreEqual("Todo", avisos.Valor);
            Assert.AreEqual("SoloMios", avisos.Alcance);
            Assert.AreEqual("Solo mis pedidos (los que llevo o grabé)", avisos.TextoAlcance);
            Assert.AreEqual(2, avisos.OpcionesAlcance.Count);
            Assert.AreEqual("Todos", avisos.OpcionesAlcance[0].Valor);
        }

        [TestMethod]
        public async Task LeerAvisos_ConUnaApiAnterior_SinAlcanceNiOpciones_1585()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Valor\":\"Todo\",\"Texto\":\"Campana y correo resumen\",\"Opciones\":[]}" };

            AvisosPromesaRiesgo avisos = await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).LeerAvisos();

            Assert.IsNull(avisos.Alcance);
            Assert.IsNotNull(avisos.OpcionesAlcance);
            Assert.AreEqual(0, avisos.OpcionesAlcance.Count);
        }

        [TestMethod]
        public async Task GuardarAlcance_MandaSoloElAlcance_1585()
        {
            var handler = new HandlerFalso { Respuesta = AVISOS_CON_ALCANCE };

            AvisosPromesaRiesgo guardado = await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).GuardarAlcance("SoloMios");

            Assert.AreEqual("PUT /api/PedidosVenta/PromesaEnRiesgo/Avisos", handler.Urls[0]);
            Assert.AreEqual("{\"Alcance\":\"SoloMios\"}", handler.Cuerpos[0]);
            Assert.AreEqual("SoloMios", guardado.Alcance);
        }

        [TestMethod]
        public async Task GuardarAvisos_SigueMandandoSoloElValor_1585()
        {
            var handler = new HandlerFalso { Respuesta = AVISOS_CON_ALCANCE };

            await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).GuardarAvisos("SoloCorreo");

            Assert.AreEqual("{\"Valor\":\"SoloCorreo\"}", handler.Cuerpos[0]);
        }

        [TestMethod]
        public async Task GuardarAlcance_Si400_LanzaConElMensajeDeLaApi_1585()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.BadRequest, Respuesta = "{\"Message\":\"El alcance tiene que ser uno de: Todos, SoloMios.\"}" };

            try
            {
                await new ServicioPedidosPromesaRiesgo(new FactoriaFalsa(handler)).GuardarAlcance("Otro");
                Assert.Fail("Tenía que lanzar");
            }
            catch (PedidosPromesaRiesgoException ex)
            {
                Assert.AreEqual(400, ex.Codigo);
                StringAssert.Contains(ex.Message, "El alcance tiene que ser uno de");
            }
        }
    }
}

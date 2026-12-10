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
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): el regalo de bienvenida del primer pedido. Un solo cliente de la API (plantilla y pedido nuevo),
    /// tolerante: 204, 404 (API anterior), error o tiempo agotado = nada. Y el «una vez por cliente» común a los dos sitios.
    /// </summary>
    [TestClass]
    public class RegaloPrimerPedidoTests
    {
        /// <summary>
        /// El JSON que contesta HOY la API (RegaloPrimerPedidoDTO de NestoAPI desde el 03/12/26): sin «HayStock» ni «AvisoStock», porque
        /// sin disponible ya no hay propuesta (204).
        /// </summary>
        private const string REGALO = "{\"Producto\":\"39322\",\"Texto\":\"PLANNING NV\",\"Cantidad\":1,\"Precio\":4.0,\"Descuento\":1.0," +
            "\"AplicarDescuento\":true,\"Iva\":\"G21\",\"Familia\":\"NV\",\"Grupo\":\"COS\",\"Subgrupo\":\"MMP\"," +
            "\"Motivo\":\"Regalo de bienvenida por su primer pedido\",\"Almacen\":\"ALG\",\"Disponible\":7}";

        private sealed class RegistroFalso : IServicioRegistroErrores
        {
            public readonly List<(Exception Excepcion, string Contexto)> Registrados = new List<(Exception, string)>();
            public Task RegistrarErrorAsync(Exception excepcion, string contexto = null)
            {
                Registrados.Add((excepcion, contexto));
                return Task.CompletedTask;
            }
        }

        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "";
            public bool Lanzar;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.PathAndQuery);
                if (Lanzar)
                {
                    throw new TaskCanceledException("Tiempo agotado");
                }
                return Task.FromResult(new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") });
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        [TestMethod]
        public async Task Leer_PideConTodo_YLoDevuelve()
        {
            var handler = new HandlerFalso { Respuesta = REGALO };
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(handler));

            RegaloPrimerPedidoDTO regalo = await servicio.Leer("1", "42197 ", "0", "ALG");

            CollectionAssert.AreEqual(new[] { "GET /api/PedidosVenta/RegaloPrimerPedido?empresa=1&cliente=42197&contacto=0&almacen=ALG" }, handler.Urls);
            Assert.AreEqual("39322", regalo.Producto);
            Assert.AreEqual(1, regalo.Cantidad);
            Assert.AreEqual(1M, regalo.Descuento);
            Assert.AreEqual(4M, regalo.Precio);
            Assert.AreEqual(7, regalo.Disponible);
            Assert.IsNull(regalo.AvisoStock);
        }

        [TestMethod]
        public async Task Leer_ElJsonDeHoy_NoDaAvisoDeStock()
        {
            // Regresión 10/12/26: la API ya no manda HayStock y el aviso propio salía siempre («Ahora no hay stock…»)
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(new HandlerFalso { Respuesta = REGALO }));

            RegaloPrimerPedidoDTO regalo = await servicio.Leer("1", "99001", "0", "ALG");

            Assert.IsNull(ReglasRegaloPrimerPedido.AvisoStock(regalo));
        }

        [TestMethod]
        public async Task Leer_TiempoAgotado_DejaRastroYNoPropone()
        {
            var registro = new RegistroFalso();
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(new HandlerFalso { Lanzar = true }), registro);

            Assert.IsNull(await servicio.Leer("1", "99001", "0", "ALG"));

            Assert.AreEqual(1, registro.Registrados.Count);
            StringAssert.Contains(registro.Registrados[0].Excepcion.Message, "[Regalo primer pedido #912]");
            StringAssert.Contains(registro.Registrados[0].Excepcion.Message, "99001");
        }

        [TestMethod]
        public async Task Leer_ErrorQueNoEsTiempoAgotado_NoDejaRastro()
        {
            var registro = new RegistroFalso();
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(new HandlerFalso { Codigo = HttpStatusCode.InternalServerError }), registro);

            Assert.IsNull(await servicio.Leer("1", "99001", "0", "ALG"));
            Assert.AreEqual(0, registro.Registrados.Count, "Un 500 ya queda en ELMAH en la propia API");
        }

        [TestMethod]
        public async Task Leer_ConPedido_LoManda()
        {
            var handler = new HandlerFalso { Respuesta = REGALO };
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(handler));

            await servicio.Leer(null, "42197", null, null, 932100);

            CollectionAssert.AreEqual(new[] { "GET /api/PedidosVenta/RegaloPrimerPedido?empresa=1&cliente=42197&pedido=932100" }, handler.Urls);
        }

        [TestMethod]
        public async Task Leer_204_404_500_Lanza_SinProducto_Null()
        {
            foreach (var handler in new[]
            {
                new HandlerFalso { Codigo = HttpStatusCode.NoContent },
                new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "{\"Message\":\"No HTTP resource was found\"}" },
                new HandlerFalso { Codigo = HttpStatusCode.InternalServerError, Respuesta = "{\"Message\":\"Error\"}" },
                new HandlerFalso { Lanzar = true },
                new HandlerFalso { Respuesta = "{\"Producto\":null}" },
                new HandlerFalso { Respuesta = "no es json" }
            })
            {
                var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(handler));
                Assert.IsNull(await servicio.Leer("1", "42197", "0", "ALG"), $"{handler.Codigo} / lanzar={handler.Lanzar}: no se propone nada");
            }
        }

        [TestMethod]
        public async Task Leer_SinCliente_NiSePregunta()
        {
            var handler = new HandlerFalso { Respuesta = REGALO };
            var servicio = new ServicioRegaloPrimerPedido(new FactoriaFalsa(handler));

            Assert.IsNull(await servicio.Leer("1", " ", "0", "ALG"));
            Assert.AreEqual(0, handler.Urls.Count);
        }

        [TestMethod]
        public void Propuesta_UnaVezPorCliente_YOtroClienteOtraVez()
        {
            var propuesta = new PropuestaRegaloPrimerPedido();

            Assert.IsTrue(propuesta.EmpezarSiEsOtroCliente("1|42197", out int primera));
            Assert.IsFalse(propuesta.EmpezarSiEsOtroCliente("1|42197", out _), "El mismo cliente no se vuelve a preguntar");
            Assert.IsTrue(propuesta.EmpezarSiEsOtroCliente("1|15191", out int segunda));
            Assert.IsFalse(propuesta.Aplicar(primera, new RegaloPrimerPedidoDTO { Producto = "39322" }), "La respuesta del anterior llega tarde");
            Assert.IsTrue(propuesta.Aplicar(segunda, new RegaloPrimerPedidoDTO { Producto = "39322" }));
            Assert.AreEqual("39322", propuesta.Regalo.Producto);
            Assert.IsFalse(propuesta.EmpezarSiEsOtroCliente(null, out _));

            propuesta.Reiniciar();
            Assert.IsNull(propuesta.Regalo);
            Assert.IsTrue(propuesta.EmpezarSiEsOtroCliente("1|15191", out _), "Otro pedido: se vuelve a preguntar");
        }

        [TestMethod]
        public void Reglas_Textos()
        {
            var conStock = new RegaloPrimerPedidoDTO { Producto = "39322", Texto = "PLANNING NV", Motivo = "Regalo de bienvenida por su primer pedido" };
            var sinMotivo = new RegaloPrimerPedidoDTO { Producto = "39322" };
            var conAvisoDeLaApi = new RegaloPrimerPedidoDTO { Producto = "39322", AvisoStock = " Quedan pocas unidades. " };

            Assert.AreEqual("1|42197", ReglasRegaloPrimerPedido.Clave(null, " 42197 "));
            Assert.IsNull(ReglasRegaloPrimerPedido.Clave("1", ""));
            Assert.IsNull(ReglasRegaloPrimerPedido.AvisoStock(conStock));
            Assert.IsNull(ReglasRegaloPrimerPedido.AvisoStock(sinMotivo), "Nunca un aviso propio: solo el que mande la API");
            Assert.IsNull(ReglasRegaloPrimerPedido.AvisoStock(null));
            Assert.AreEqual("Quedan pocas unidades.", ReglasRegaloPrimerPedido.AvisoStock(conAvisoDeLaApi));
            Assert.IsFalse(ReglasRegaloPrimerPedido.EsOtroProducto("39322", " 39322 "));
            Assert.IsTrue(ReglasRegaloPrimerPedido.EsOtroProducto("39322", "17404"));
            Assert.AreEqual(ReglasRegaloPrimerPedido.MOTIVO_POR_DEFECTO, ReglasRegaloPrimerPedido.Motivo(sinMotivo));
            Assert.AreEqual(1M, ReglasRegaloPrimerPedido.Descuento(new RegaloPrimerPedidoDTO { Descuento = 5M }));
            Assert.AreEqual(1, ReglasRegaloPrimerPedido.Cantidad(new RegaloPrimerPedidoDTO { Cantidad = 0 }));
            Assert.AreEqual("Regalo de bienvenida por su primer pedido: se ha añadido 1 u. del 39322 (PLANNING NV) al 100 % de descuento. " +
                "Si no lo quiere, quítelo: no se volverá a añadir en este pedido.", ReglasRegaloPrimerPedido.TextoPropuesta(conStock));
            Assert.IsNull(ReglasRegaloPrimerPedido.TextoPropuesta(new RegaloPrimerPedidoDTO()));
        }
    }
}

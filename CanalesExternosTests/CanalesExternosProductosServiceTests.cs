using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Modulos.CanalesExternos.Services;
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CanalesExternosTests
{
    /// <summary>
    /// Incidencia 1586 (Laura, cursos 90079 y 90080): la API guarda la ficha pero la puerta de publicación no deja pasar el producto y
    /// lo dice en <c>Aviso</c> del PUT/POST de api/PrestashopProductos. Nesto lo ignoraba y decía «actualizado».
    /// </summary>
    [TestClass]
    public class CanalesExternosProductosServiceTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";
        private const string AVISO = "Guardado en Nesto, pero el producto 90079 no se publica en la tienda: no está en Tienda.CursosPublicables.";

        private sealed class ApiDeMentira : HttpMessageHandler
        {
            public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; }
            public int Llamadas { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Llamadas++;
                return Task.FromResult(Responder(request));
            }
        }

        private static HttpResponseMessage Respuesta(HttpStatusCode estado, string cuerpo = null)
        {
            var respuesta = new HttpResponseMessage(estado);
            if (cuerpo != null)
            {
                respuesta.Content = new StringContent(cuerpo);
            }
            return respuesta;
        }

        private static CanalesExternosProductosService Servicio(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            var api = new ApiDeMentira { Responder = responder };
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api));
            return new CanalesExternosProductosService(configuracion, autenticacion, fabrica);
        }

        private static string Ficha(string aviso) =>
            "{\"ProductoId\":\"90079\",\"Nombre\":\"Curso\",\"VistoBueno\":true,\"Aviso\":" +
            (aviso == null ? "null" : Newtonsoft.Json.JsonConvert.ToString(aviso)) + "}";

        // ------------------------------------------------------------------ PUT

        [TestMethod]
        public async Task Save_ConAviso_DevuelveElAvisoYDejaElProductoLimpio()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.OK, Ficha(AVISO)));
            var producto = new ProductoCanalExterno { ProductoId = "90079" };

            string aviso = await servicio.SaveProductoAsync(producto);

            Assert.AreEqual(AVISO, aviso);
            Assert.IsFalse(producto.IsDirty, "Lo guardado está guardado: el aviso es de la tienda, no de Nesto.");
        }

        [TestMethod]
        public async Task Save_SinAviso_DevuelveNullComoHastaAhora()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.OK, Ficha(null)));

            Assert.IsNull(await servicio.SaveProductoAsync(new ProductoCanalExterno { ProductoId = "90079" }));
        }

        [TestMethod]
        public async Task Save_RespuestaSinAvisoOVaciaONoJson_DevuelveNull()
        {
            // Una API anterior: sin el campo, sin cuerpo o con algo que no es JSON. Nada de eso es un error.
            foreach (string cuerpo in new[] { "{\"ProductoId\":\"90079\"}", "", "Guardado", "[1,2]", "{\"Aviso\":\"   \"}" })
            {
                var servicio = Servicio(_ => Respuesta(HttpStatusCode.OK, cuerpo));
                Assert.IsNull(await servicio.SaveProductoAsync(new ProductoCanalExterno { ProductoId = "90079" }), cuerpo);
            }
        }

        [TestMethod]
        public void LeerAviso_SinImportarMayusculas()
        {
            Assert.AreEqual(AVISO, CanalesExternosProductosService.LeerAviso("{\"aviso\":" + Newtonsoft.Json.JsonConvert.ToString(AVISO) + "}"));
        }

        [TestMethod]
        public async Task Save_ErrorSinCuerpo_DiceAlMenosElCodigoDeEstado()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.InternalServerError));

            var ex = await Assert.ThrowsExceptionAsync<Exception>(() => servicio.SaveProductoAsync(new ProductoCanalExterno { ProductoId = "90079" }));

            StringAssert.Contains(ex.Message, "500");
        }

        // ------------------------------------------------------------------ POST

        [TestMethod]
        public async Task Add_ConAviso_LoDejaEnElProducto()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.Created, Ficha(AVISO)));

            ProductoCanalExterno producto = await servicio.AddProductoAsync("90079");

            Assert.AreEqual(AVISO, producto.Aviso);
            Assert.IsFalse(producto.IsDirty);
        }

        [TestMethod]
        public async Task Add_SinAviso_ComoHastaAhora()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.Created, Ficha(null)));

            ProductoCanalExterno producto = await servicio.AddProductoAsync("90079");

            Assert.AreEqual("90079", producto.ProductoId);
            Assert.IsNull(producto.Aviso);
        }

        [TestMethod]
        public async Task Add_Conflict_DiceQueYaEstaEnLaListaYComoAbrirla()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.Conflict));

            var ex = await Assert.ThrowsExceptionAsync<ProductoYaEnListaTiendaException>(() => servicio.AddProductoAsync("90079 "));

            Assert.AreEqual("90079", ex.ProductoId);
            Assert.AreEqual("El producto 90079 ya está en la lista de la tienda. Escríbalo en «Buscar» y pulse Intro para abrir su ficha.", ex.Message);
        }

        [TestMethod]
        public async Task Add_OtroErrorSinCuerpo_DiceAlMenosElCodigoDeEstado()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.Forbidden));

            var ex = await Assert.ThrowsExceptionAsync<Exception>(() => servicio.AddProductoAsync("90079"));

            StringAssert.Contains(ex.Message, "Error al añadir producto 90079");
            StringAssert.Contains(ex.Message, "403");
        }

        [TestMethod]
        public async Task Add_OtroErrorConCuerpo_EnseñaElMotivo()
        {
            var servicio = Servicio(_ => Respuesta(HttpStatusCode.BadRequest, "ProductoId es obligatorio"));

            var ex = await Assert.ThrowsExceptionAsync<Exception>(() => servicio.AddProductoAsync("90079"));

            Assert.AreEqual("Error al añadir producto 90079: ProductoId es obligatorio", ex.Message);
        }
    }
}

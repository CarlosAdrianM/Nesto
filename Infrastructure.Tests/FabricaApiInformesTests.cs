using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Tests
{
    /// <summary>
    /// Nesto#639 (segunda tanda): InformesService (por ahí pasan todos los informes) pide su HttpClient a la fábrica común, sin
    /// reintentos y con el tiempo de espera de siempre (100 s, el de HttpClient por defecto): son informes pesados y no se relanzan.
    /// Lo demás igual: la dirección base de la configuración, la autorización de siempre, las mismas rutas y los mismos errores.
    /// </summary>
    [TestClass]
    public class FabricaApiInformesTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public List<Uri> Urls { get; } = new List<Uri>();

            public Grabador(HttpStatusCode estado, string cuerpo)
            {
                _estado = estado;
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri);
                return Task.FromResult(new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo) });
            }
        }

        private IConfiguracion _configuracion;
        private IServicioAutenticacion _autenticacion;
        private IClienteApiFactory _fabrica;
        private Grabador _grabador;

        private InformesService Crear(HttpStatusCode estado, string cuerpo, bool conFabrica = true)
        {
            _configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => _configuracion.servidorAPI).Returns(SERVIDOR);
            _autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            _grabador = new Grabador(estado, cuerpo);
            _fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => _fabrica.CrearSinReintentos(A<TimeSpan>._))
                .ReturnsLazily((TimeSpan espera) => new HttpClient(_grabador) { BaseAddress = new Uri("https://otra/api/"), Timeout = espera });
            return new InformesService(_configuracion, _autenticacion, conFabrica ? _fabrica : null);
        }

        private void ComprobarQuePasaPorLaFabrica(string ruta)
        {
            A.CallTo(() => _fabrica.CrearSinReintentos(TimeSpan.FromSeconds(100))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _fabrica.Crear()).MustNotHaveHappened();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, _grabador.Urls.Count);
            Assert.AreEqual(new Uri(SERVIDOR + ruta), _grabador.Urls[0]);
        }

        [TestMethod]
        public async Task LeerJson_PasaPorLaFabricaSinReintentos()
        {
            InformesService servicio = Crear(HttpStatusCode.OK, "42");

            int ultimo = await servicio.LeerUltimoPicking();

            Assert.AreEqual(42, ultimo);
            ComprobarQuePasaPorLaFabrica("Informes/UltimoPicking");
        }

        [TestMethod]
        public async Task DescargarPdf_PasaPorLaFabricaSinReintentos()
        {
            InformesService servicio = Crear(HttpStatusCode.OK, "%PDF");

            byte[] pdf = await servicio.DescargarControlPedidosPdf();

            Assert.AreEqual(4, pdf.Length);
            ComprobarQuePasaPorLaFabrica("Informes/ControlPedidos/Pdf");
        }

        [TestMethod]
        public async Task PdfConTextoDeError_ElTextoDeLaApiComoAntes()
        {
            InformesService servicio = Crear(HttpStatusCode.BadRequest, "{\"Message\":\"Fechas mal\"}");

            Exception ex = await Assert.ThrowsExceptionAsync<Exception>(() =>
                servicio.DescargarResumenVentasUnionLaserPdf(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30), false));

            StringAssert.Contains(ex.Message, "Fechas mal");
            ComprobarQuePasaPorLaFabrica(InformesService.UrlResumenVentasPdf(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30), false, true));
        }

        [TestMethod]
        public async Task PedidoCompraQueNoExiste_NullComoAntes()
        {
            InformesService servicio = Crear(HttpStatusCode.NotFound, "");

            Assert.IsNull(await servicio.LeerPedidoCompra("1", 7));
            ComprobarQuePasaPorLaFabrica("Informes/PedidoCompra?empresa=1&pedido=7");
        }

        [TestMethod]
        public void SinFabrica_ElClienteAManoDeAntes()
        {
            InformesService servicio = Crear(HttpStatusCode.OK, "", conFabrica: false);

            using HttpClient cliente = servicio.CrearCliente();

            Assert.AreEqual(TimeSpan.FromSeconds(100), cliente.Timeout);
            Assert.AreEqual(new Uri(SERVIDOR), cliente.BaseAddress);
            A.CallTo(() => _fabrica.CrearSinReintentos(A<TimeSpan>._)).MustNotHaveHappened();
        }
    }
}

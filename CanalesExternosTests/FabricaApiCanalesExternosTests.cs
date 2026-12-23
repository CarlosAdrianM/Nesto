using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Modulos.CanalesExternos.Services;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CanalesExternosTests
{
    /// <summary>
    /// Nesto#639: PoisonPillsService y CanalesExternosProductosService piden el HttpClient a la fábrica común (token, reintentos de
    /// los GET y aviso de bloqueos). Lo demás igual: la dirección base de la configuración, la autorización de siempre y la misma ruta.
    /// </summary>
    [TestClass]
    public class FabricaApiCanalesExternosTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly string _cuerpo;
            public List<Uri> Urls { get; } = new List<Uri>();

            public Grabador(string cuerpo = "{}")
            {
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_cuerpo) });
            }
        }

        [TestMethod]
        public async Task PoisonPills_PasaPorLaFabrica()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });

            await new PoisonPillsService(configuracion, autenticacion, fabrica).ObtenerPoisonPillsAsync();

            A.CallTo(() => fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, grabador.Urls.Count);
            StringAssert.StartsWith(grabador.Urls[0].ToString(), SERVIDOR + "sync/poisonpills?");
        }

        /// <summary>Los que antes creaban su HttpClient a mano (sin renovar el token ante un 401): ahora, siempre por la fábrica.</summary>
        private static async Task<List<Uri>> UrlsPorLaFabrica(string cuerpo, Func<IConfiguracion, IServicioAutenticacion, IClienteApiFactory, Task> llamada)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador(cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });

            await llamada(configuracion, autenticacion, fabrica);

            A.CallTo(() => fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, grabador.Urls.Count);
            return grabador.Urls;
        }

        [TestMethod]
        public async Task ClientesPorTelefono_PasaPorLaFabrica()
        {
            List<Uri> urls = await UrlsPorLaFabrica("[]", (c, a, f) => new ClientesPorTelefonoService(c, a, f).BuscarClientesPorTelefonoAsync("916280000"));

            Assert.AreEqual(SERVIDOR + "Clientes/PorTelefono?telefono=916280000", urls[0].ToString());
        }

        [TestMethod]
        public async Task FacturasAmazonService_PasaPorLaFabrica()
        {
            List<Uri> urls = await UrlsPorLaFabrica("{}", (c, a, f) => new FacturasAmazonService(c, a, f).FacturarYSubirAsync("1", 900000));

            Assert.AreEqual(SERVIDOR + "CanalesExternos/Amazon/SubirFactura", urls[0].ToString());
        }

        [TestMethod]
        public async Task CanalFacturasAmazon_SusConsultas_PasanPorLaFabrica()
        {
            DateTime desde = new DateTime(2026, 11, 1), hasta = new DateTime(2026, 11, 30);

            StringAssert.StartsWith((await UrlsPorLaFabrica("[]", (c, a, f) => new CanalExternoFacturasAmazon(c, a, f).GetFacturasYaContabilizadasAsync(desde, hasta)))[0].ToString(),
                SERVIDOR + "PedidosCompra/FacturasContabilizadasProveedor?");
            StringAssert.StartsWith((await UrlsPorLaFabrica("[]", (c, a, f) => new CanalExternoFacturasAmazon(c, a, f).GetExtractoProveedorAsync(desde, hasta)))[0].ToString(),
                SERVIDOR + "Informes/ExtractoProveedor?");
            StringAssert.StartsWith((await UrlsPorLaFabrica("[]", (c, a, f) => new CanalExternoFacturasAmazon(c, a, f).GetPedidosCanalAsync("Amazon", desde, hasta)))[0].ToString(),
                SERVIDOR + "PedidosVenta/PorCanalExterno?");
            // El alta de la factura es un POST: también por la fábrica (que nunca reintenta los POST)
            StringAssert.StartsWith((await UrlsPorLaFabrica("{}", (c, a, f) => new CanalExternoFacturasAmazon(c, a, f)
                    .ContabilizarFacturaAsync(new FacturaCanalExterno { InvoiceId = "ES-1", BaseImponible = 10M, FechaFactura = desde })))[0].ToString(),
                SERVIDOR + "PedidosCompra/CrearAlbaranYFactura");
        }

        [TestMethod]
        public async Task CanalFacturasAmazon_Saldos555_SinReintentos_ConSusCincoMinutos()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._))
                .ReturnsLazily((TimeSpan espera) => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/"), Timeout = espera });

            await new CanalExternoFacturasAmazon(configuracion, autenticacion, fabrica).CalcularSaldos555Async(new DateTime(2026, 11, 30));

            A.CallTo(() => fabrica.CrearSinReintentos(TimeSpan.FromMinutes(5))).MustHaveHappenedOnceExactly();
            A.CallTo(() => fabrica.Crear()).MustNotHaveHappened();
            Assert.AreEqual(CanalExternoFacturasAmazon.ConstruirListaCuentas555().Count, grabador.Urls.Count);
            StringAssert.StartsWith(grabador.Urls[0].ToString(), SERVIDOR + "Informes/SaldoCuenta555?");
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() =>
                new PoisonPillsService(configuracion, autenticacion).ObtenerPoisonPillsAsync());
        }
    }
}

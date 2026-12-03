using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CajasTests
{
    /// <summary>
    /// Nesto#639: los servicios de Cajas que creaban su HttpClient a mano lo piden a la fábrica común (token, reintentos de los GET y
    /// aviso de bloqueos). Lo demás igual: la dirección base de la configuración, la autorización de siempre y la misma ruta.
    /// </summary>
    [TestClass]
    public class FabricaApiCajasTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly string _cuerpo;
            public List<Uri> Urls { get; } = new List<Uri>();

            public Grabador(string cuerpo)
            {
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri!);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_cuerpo) });
            }
        }

        private static (IConfiguracion, IServicioAutenticacion, IClienteApiFactory, Grabador) Dependencias(string cuerpo)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var grabador = new Grabador(cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/") });
            return (configuracion, autenticacion, fabrica, grabador);
        }

        private static void ComprobarQuePasaPorLaFabrica(IClienteApiFactory fabrica, Grabador grabador, string ruta)
        {
            A.CallTo(() => fabrica.Crear()).MustHaveHappened();
            Assert.AreEqual(1, grabador.Urls.Count);
            StringAssert.StartsWith(grabador.Urls[0].ToString(), SERVIDOR + ruta);
        }

        [TestMethod]
        public async Task FacturasVerifactu_PasaPorLaFabrica()
        {
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("[]");

            await new FacturasVerifactuService(configuracion, autenticacion, fabrica).LeerFacturasPendientes();

            ComprobarQuePasaPorLaFabrica(fabrica, grabador, "Verifactu/FacturasPendientes");
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
        }

        [TestMethod]
        public async Task AuditoriaEnlacesPago_PasaPorLaFabrica()
        {
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("[]");

            await new AuditoriaEnlacesPagoService(configuracion, autenticacion, fabrica).Buscar(new FiltroAuditoriaEnlacesPago());

            ComprobarQuePasaPorLaFabrica(fabrica, grabador, "Pagos/Auditoria");
        }

        [TestMethod]
        public async Task TableroKpi_PasaPorLaFabrica()
        {
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("{}");

            await new TableroKpiService(configuracion, autenticacion, fabrica).LeerTablero(null);

            ComprobarQuePasaPorLaFabrica(fabrica, grabador, "Calidad/Tablero");
        }

        [TestMethod]
        public async Task Proyectos_PasaPorLaFabrica()
        {
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("[]");

            await new ProyectosService(configuracion, autenticacion, fabrica).Listar("1", true, null, null);

            ComprobarQuePasaPorLaFabrica(fabrica, grabador, "Proyectos");
        }

        [TestMethod]
        public async Task Inmovilizados_PasaPorLaFabrica()
        {
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("[]");

            await new InmovilizadosService(configuracion, autenticacion, fabrica).Buscar("1", null, null, true);

            ComprobarQuePasaPorLaFabrica(fabrica, grabador, "Inmovilizados");
        }

        [TestMethod]
        public void MayorCuenta_PideALaFabricaSinReintentos_ConSusCientoVeinteSegundos()
        {
            // Segunda tanda: el Mayor en PDF tiene su propio tiempo de espera; un GET pesado no se relanza
            var (configuracion, autenticacion, fabrica, grabador) = Dependencias("");
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._))
                .ReturnsLazily((TimeSpan espera) => new HttpClient(grabador) { BaseAddress = new Uri("https://otra/api/"), Timeout = espera });

            using HttpClient cliente = new Nesto.Modulos.Cajas.ViewModels.MayorCuentaViewModel(configuracion, A.Fake<IServicioDialogos>(), autenticacion, fabrica).CrearCliente();

            A.CallTo(() => fabrica.CrearSinReintentos(TimeSpan.FromSeconds(120))).MustHaveHappenedOnceExactly();
            A.CallTo(() => fabrica.Crear()).MustNotHaveHappened();
            Assert.AreEqual(TimeSpan.FromSeconds(120), cliente.Timeout);
            Assert.AreEqual(new Uri(SERVIDOR), cliente.BaseAddress);
        }

        [TestMethod]
        public void MayorCuenta_SinFabrica_ComoAntes()
        {
            var (configuracion, autenticacion, _, _) = Dependencias("");

            using HttpClient cliente = new Nesto.Modulos.Cajas.ViewModels.MayorCuentaViewModel(configuracion, A.Fake<IServicioDialogos>(), autenticacion).CrearCliente();

            Assert.AreEqual(TimeSpan.FromSeconds(120), cliente.Timeout);
            Assert.AreEqual(new Uri(SERVIDOR), cliente.BaseAddress);
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            // Sin fábrica (tests antiguos): el cliente a mano y, si no hay autorización, la misma excepción de siempre
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() =>
                new FacturasVerifactuService(configuracion, autenticacion).LeerFacturasPendientes());
        }
    }
}

using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// Nesto#639: los servicios del módulo de clientes que creaban su HttpClient a mano lo piden a la fábrica común (token, reintentos
    /// de los GET y aviso de bloqueos). Lo demás igual: la dirección base de la configuración, la autorización de siempre y la misma ruta.
    /// </summary>
    [TestClass]
    public class FabricaApiClienteTests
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
                Urls.Add(request.RequestUri);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_cuerpo) });
            }
        }

        private IConfiguracion _configuracion;
        private IServicioAutenticacion _autenticacion;
        private IClienteApiFactory _fabrica;
        private Grabador _grabador;

        private void Preparar(string cuerpo)
        {
            _configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => _configuracion.servidorAPI).Returns(SERVIDOR);
            _autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            _grabador = new Grabador(cuerpo);
            _fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => _fabrica.Crear()).ReturnsLazily(() => new HttpClient(_grabador) { BaseAddress = new Uri("https://otra/api/") });
        }

        private void ComprobarQuePasaPorLaFabrica(string ruta)
        {
            A.CallTo(() => _fabrica.Crear()).MustHaveHappened();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, _grabador.Urls.Count);
            StringAssert.StartsWith(_grabador.Urls[0].ToString(), SERVIDOR + ruta);
        }

        [TestMethod]
        public async Task NotaCobro_PasaPorLaFabrica()
        {
            Preparar("[]");

            await new NotaCobroService(_configuracion, _autenticacion, _fabrica).LeerRepartidores();

            ComprobarQuePasaPorLaFabrica("RepartoPropio/Repartidores");
        }

        [TestMethod]
        public async Task ExtractoCliente_PasaPorLaFabrica()
        {
            Preparar("[]");

            await new ExtractoClienteService(_configuracion, _autenticacion, _fabrica).LeerExtractoPendiente("15191", false);

            ComprobarQuePasaPorLaFabrica("ExtractosCliente?cliente=15191");
        }

        [TestMethod]
        public async Task DiaReparto_PasaPorLaFabrica()
        {
            Preparar("{}");

            await new DiaRepartoClienteService(_configuracion, _autenticacion, _fabrica).Leer("1", "15191", "0");

            ComprobarQuePasaPorLaFabrica("Clientes/DiaReparto");
        }

        [TestMethod]
        public async Task CodigosPostales_BuscarYGuardar_PasanPorLaFabrica()
        {
            Preparar("[]");
            await new CodigosPostalesService(_configuracion, _autenticacion, _fabrica).Buscar("28110");
            ComprobarQuePasaPorLaFabrica("CodigosPostales?filtro=28110");

            Preparar("{}");
            await new CodigosPostalesService(_configuracion, _autenticacion, _fabrica).Guardar(new Nesto.Modulos.Cliente.Models.CodigoPostalModel());
            ComprobarQuePasaPorLaFabrica("CodigosPostales");
        }

        [TestMethod]
        public async Task Eventos_ElAyudanteComunYElDosier_PasanPorLaFabrica()
        {
            Preparar("[]");
            await new EventosService(_configuracion, _autenticacion, _fabrica).LeerEventos(true);
            ComprobarQuePasaPorLaFabrica("Eventos?empresa=1&soloActivos=true");

            Preparar("%PDF");
            await new EventosService(_configuracion, _autenticacion, _fabrica).DescargarDosier(12);
            ComprobarQuePasaPorLaFabrica("Eventos/12/Dosier");
        }

        // ---- Segunda tanda: los que tienen su propio tiempo de espera, sin reintentos ----

        private void PrepararSinReintentos(string cuerpo)
        {
            Preparar(cuerpo);
            A.CallTo(() => _fabrica.CrearSinReintentos(A<TimeSpan>._))
                .ReturnsLazily((TimeSpan espera) => new HttpClient(_grabador) { BaseAddress = new Uri("https://otra/api/"), Timeout = espera });
        }

        [TestMethod]
        public async Task ImportarLeadsMeta_PasaPorLaFabricaSinReintentos_ConSusCincoMinutos()
        {
            PrepararSinReintentos("{}");

            await new ImportarLeadsMetaService(_configuracion, _autenticacion, _fabrica).Importar("META", true, new byte[] { 1 }, "leads.csv");

            A.CallTo(() => _fabrica.CrearSinReintentos(TimeSpan.FromMinutes(5))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _fabrica.Crear()).MustNotHaveHappened();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, _grabador.Urls.Count);
            StringAssert.StartsWith(_grabador.Urls[0].ToString(), SERVIDOR + "Clientes/Origenes/ImportarLeads?origen=META&ensayo=true");
        }

        [TestMethod]
        public void Modelo347_PideALaFabricaSinReintentos_ConSusSesentaSegundos()
        {
            PrepararSinReintentos("");

            using HttpClient cliente = new Modelo347ViewModel(_configuracion, A.Fake<IServicioDialogos>(), _autenticacion, _fabrica).CrearCliente();

            A.CallTo(() => _fabrica.CrearSinReintentos(TimeSpan.FromSeconds(60))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(TimeSpan.FromSeconds(60), cliente.Timeout);
            Assert.AreEqual(new Uri(SERVIDOR), cliente.BaseAddress);
        }

        [TestMethod]
        public void SinFabrica_LosDeTiempoPropio_ConservanSuTiempo()
        {
            Preparar("");

            using HttpClient cliente = new Modelo347ViewModel(_configuracion, A.Fake<IServicioDialogos>(), _autenticacion).CrearCliente();

            Assert.AreEqual(TimeSpan.FromSeconds(60), cliente.Timeout);
            Assert.AreEqual(TimeSpan.FromMinutes(5), ImportarLeadsMetaService.TIEMPO_ESPERA);
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            // Sin fábrica (tests antiguos): el cliente a mano y, si no hay autorización, la misma excepción de siempre
            Preparar("[]");
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

            await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() =>
                new NotaCobroService(_configuracion, _autenticacion).LeerRepartidores());
            A.CallTo(() => _fabrica.Crear()).MustNotHaveHappened();
        }
    }
}

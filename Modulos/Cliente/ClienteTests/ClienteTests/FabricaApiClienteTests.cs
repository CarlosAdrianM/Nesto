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

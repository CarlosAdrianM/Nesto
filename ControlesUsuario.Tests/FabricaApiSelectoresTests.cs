using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Nesto#639 (segunda tanda): SelectorClienteService y SelectorProveedorService piden el HttpClient a la fábrica común (token,
    /// reintentos de los GET y aviso de bloqueos), que les da el contenedor por constructor. Lo demás igual: la configuración y la
    /// autenticación del contenedor (Contenedor.Actual), la dirección base de la configuración, la autorización de siempre y las
    /// mismas rutas.
    /// </summary>
    [TestClass]
    public class FabricaApiSelectoresTests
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

        private IServicioAutenticacion _autenticacion;
        private IClienteApiFactory _fabrica;
        private Grabador _grabador;

        private IDisposable Preparar(string cuerpo)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            _autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IConfiguracion>()).Returns(configuracion);
            A.CallTo(() => resolutor.Resolver<IServicioAutenticacion>()).Returns(_autenticacion);
            _grabador = new Grabador(cuerpo);
            _fabrica = A.Fake<IClienteApiFactory>();
            // La fábrica pone su dirección; el servicio sigue usando la de la configuración, como antes
            A.CallTo(() => _fabrica.Crear()).ReturnsLazily(() => new HttpClient(_grabador) { BaseAddress = new Uri("https://otra/api/") });
            return Contenedor.Sustituir(resolutor);
        }

        private void ComprobarQuePasaPorLaFabrica(string ruta)
        {
            A.CallTo(() => _fabrica.Crear()).MustHaveHappenedOnceExactly();
            A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).MustHaveHappened();
            Assert.AreEqual(1, _grabador.Urls.Count);
            Assert.AreEqual(new Uri(SERVIDOR + ruta), _grabador.Urls[0]);
        }

        [TestMethod]
        public async Task SelectorCliente_CargarCliente_PasaPorLaFabrica()
        {
            using (Preparar("{}"))
            {
                await new SelectorClienteService(_fabrica).CargarCliente("1", "15191", "0");

                ComprobarQuePasaPorLaFabrica("Clientes?empresa=1&cliente=15191&contacto=0");
            }
        }

        [TestMethod]
        public async Task SelectorProveedor_CargarProveedor_PasaPorLaFabrica()
        {
            using (Preparar("{}"))
            {
                await new SelectorProveedorService(_fabrica).CargarProveedor("1", "7", "0");

                ComprobarQuePasaPorLaFabrica("Proveedores?empresa=1&proveedor=7&contacto=0");
            }
        }

        [TestMethod]
        public async Task SelectorProveedor_BuscarProveedores_PasaPorLaFabrica()
        {
            using (Preparar("[]"))
            {
                await new SelectorProveedorService(_fabrica).BuscarProveedores("1", "nueva");

                ComprobarQuePasaPorLaFabrica("Proveedores?empresa=1&filtro=nueva");
            }
        }

        [TestMethod]
        public async Task SinFabrica_SinAutorizacion_ComoAntes()
        {
            using (Preparar("{}"))
            {
                A.CallTo(() => _autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(false);

                await Assert.ThrowsExceptionAsync<UnauthorizedAccessException>(() => new SelectorClienteService().CargarCliente("1", "15191", "0"));
                A.CallTo(() => _fabrica.Crear()).MustNotHaveHappened();
            }
        }
    }
}

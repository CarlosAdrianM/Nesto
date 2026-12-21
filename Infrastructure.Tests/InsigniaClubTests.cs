using FakeItEasy;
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
    /// <summary>NestoAPI#918: la insignia del club Oro y Platino en la ficha del cliente y en la plantilla de venta.</summary>
    [TestClass]
    public class InsigniaClubTests
    {
        private static NivelClubClienteDTO Nivel(string nivel, bool vigente = true, bool suspendido = false, string motivo = null)
            => new NivelClubClienteDTO { Vigente = vigente, Nivel = nivel, Suspendido = suspendido, Motivo = motivo };

        // ===== LA REGLA =====

        [TestMethod]
        public void Texto_PlatinoYOro()
        {
            Assert.AreEqual("Club Platino", ReglaInsigniaClub.Texto(Nivel("Platino")));
            Assert.AreEqual("Club Oro", ReglaInsigniaClub.Texto(Nivel(" oro ")));
        }

        [TestMethod]
        public void Texto_Suspendida_LoDice()
        {
            Assert.AreEqual("Club Oro · beneficios suspendidos", ReglaInsigniaClub.Texto(Nivel("Oro", suspendido: true)));
        }

        [TestMethod]
        public void Texto_SinClubEnVigor_SinNivelOSinRespuesta_Nada()
        {
            Assert.IsNull(ReglaInsigniaClub.Texto(Nivel("Platino", vigente: false)), "Club apagado o antes del 01/01/2027");
            Assert.IsNull(ReglaInsigniaClub.Texto(Nivel(string.Empty)));
            Assert.IsNull(ReglaInsigniaClub.Texto(Nivel(null)));
            Assert.IsNull(ReglaInsigniaClub.Texto(Nivel("Bronce")));
            Assert.IsNull(ReglaInsigniaClub.Texto(null));
            Assert.IsNull(ReglaInsigniaClub.Ayuda(null));
            Assert.IsNull(ReglaInsigniaClub.Ayuda(Nivel("Oro", vigente: false)));
        }

        [TestMethod]
        public void Ayuda_ConElMotivoDeLaApiSiEstaSuspendida()
        {
            Assert.AreEqual("Es del club Oro y Platino, nivel Platino.", ReglaInsigniaClub.Ayuda(Nivel("Platino")));
            Assert.AreEqual("Tiene un impagado sin liquidar de hace más de 30 días.",
                ReglaInsigniaClub.Ayuda(Nivel("Oro", suspendido: true, motivo: " Tiene un impagado sin liquidar de hace más de 30 días. ")));
            StringAssert.Contains(ReglaInsigniaClub.Ayuda(Nivel("Oro", suspendido: true)), "beneficios suspendidos");
        }

        // ===== La vista =====

        [TestMethod]
        public async Task Vista_ConNivel_PintaLaInsignia()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer("1", "12345", A<CancellationToken>.Ignored)).Returns(Nivel("Platino"));
            var vista = new InsigniaClubVista(servicio);

            await vista.CargarAsync("1", "12345");

            Assert.AreEqual("Club Platino", vista.Texto);
            Assert.IsTrue(vista.HayInsignia);
            Assert.IsFalse(vista.Suspendido);
        }

        [TestMethod]
        public async Task Vista_Suspendida_SeMarca()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).Returns(Nivel("Oro", suspendido: true));
            var vista = new InsigniaClubVista(servicio);

            await vista.CargarAsync("1", "12345");

            Assert.IsTrue(vista.Suspendido);
            Assert.AreEqual("Club Oro · beneficios suspendidos", vista.Texto);
        }

        [TestMethod]
        public async Task Vista_SinRespuestaOConError_NadaYNoLanza()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer("1", "1", A<CancellationToken>.Ignored)).Returns((NivelClubClienteDTO)null);
            A.CallTo(() => servicio.Leer("1", "2", A<CancellationToken>.Ignored)).ThrowsAsync(new HttpRequestException("caída"));
            var vista = new InsigniaClubVista(servicio);

            await vista.CargarAsync("1", "1");
            Assert.IsFalse(vista.HayInsignia);
            await vista.CargarAsync("1", "2");
            Assert.IsFalse(vista.HayInsignia);
        }

        [TestMethod]
        public async Task Vista_MismoCliente_NoVuelveAPreguntar()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).Returns(Nivel("Oro"));
            var vista = new InsigniaClubVista(servicio);

            await vista.CargarAsync("1", "12345");
            await vista.CargarAsync("1", "12345  ");

            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).MustHaveHappenedOnceExactly();
            Assert.AreEqual("Club Oro", vista.Texto);
        }

        [TestMethod]
        public async Task Vista_OtroClienteMientrasPregunta_CancelaYNoPintaLaDelAnterior()
        {
            var lenta = new TaskCompletionSource<NivelClubClienteDTO>();
            CancellationToken tokenPrimera = default;
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer("1", "111", A<CancellationToken>.Ignored))
                .Invokes((string e, string c, CancellationToken t) => tokenPrimera = t)
                .ReturnsLazily(() => lenta.Task);
            A.CallTo(() => servicio.Leer("1", "222", A<CancellationToken>.Ignored)).Returns((NivelClubClienteDTO)null);
            var vista = new InsigniaClubVista(servicio);

            Task primera = vista.CargarAsync("1", "111");
            await vista.CargarAsync("1", "222");
            Assert.IsTrue(tokenPrimera.IsCancellationRequested, "La pregunta del cliente anterior se cancela");
            lenta.SetResult(Nivel("Platino"));
            await primera;

            Assert.IsFalse(vista.HayInsignia, "La respuesta del anterior no se pinta en el nuevo");
        }

        [TestMethod]
        public async Task Vista_AlCambiarDeCliente_QuitaLaDelAnteriorAntesDePreguntar()
        {
            var lenta = new TaskCompletionSource<NivelClubClienteDTO>();
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer("1", "111", A<CancellationToken>.Ignored)).Returns(Nivel("Platino"));
            A.CallTo(() => servicio.Leer("1", "222", A<CancellationToken>.Ignored)).ReturnsLazily(() => lenta.Task);
            var vista = new InsigniaClubVista(servicio);
            await vista.CargarAsync("1", "111");
            Assert.IsTrue(vista.HayInsignia);

            Task segunda = vista.CargarAsync("1", "222");

            Assert.IsFalse(vista.HayInsignia, "Mientras pregunta por el nuevo no se ve la del anterior");
            lenta.SetResult(Nivel("Oro"));
            await segunda;
            Assert.AreEqual("Club Oro", vista.Texto);
        }

        [TestMethod]
        public async Task Vista_SinCliente_OSinServicio_NadaYSinPreguntar()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            var vista = new InsigniaClubVista(servicio);

            await vista.CargarAsync("1", null);
            await vista.CargarAsync("1", "  ");
            await new InsigniaClubVista(null).CargarAsync("1", "12345");

            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).MustNotHaveHappened();
            Assert.IsFalse(vista.HayInsignia);
        }

        [TestMethod]
        public async Task Vista_Cancelar_QuitaLaInsigniaYPermiteVolverAPreguntar()
        {
            var servicio = A.Fake<IServicioNivelClubCliente>();
            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).Returns(Nivel("Oro"));
            var vista = new InsigniaClubVista(servicio);
            await vista.CargarAsync("1", "12345");

            vista.Cancelar();
            Assert.IsFalse(vista.HayInsignia);
            await vista.CargarAsync("1", "12345");

            Assert.IsTrue(vista.HayInsignia);
            A.CallTo(() => servicio.Leer(A<string>.Ignored, A<string>.Ignored, A<CancellationToken>.Ignored)).MustHaveHappenedTwiceExactly();
        }

        // ===== El servicio =====

        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "{}";
            public bool Lanzar;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.AbsolutePath + request.RequestUri.Query);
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
        public async Task Servicio_PideElNivelDeEsaClientaYLoLee()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Empresa\":\"1\",\"Cliente\":\"12345\",\"Titular\":\"12345\",\"Vigente\":true,\"Nivel\":\"Platino\",\"Suspendido\":false," +
                            "\"Motivo\":null,\"Compras12Meses\":5230.0,\"Minimo\":5000.0}"
            };

            NivelClubClienteDTO nivel = await new ServicioNivelClubCliente(new FactoriaFalsa(handler)).Leer("1", " 12345 ", CancellationToken.None);

            Assert.AreEqual("GET /api/Club/Clientes/12345?empresa=1", handler.Urls[0]);
            Assert.AreEqual("Club Platino", ReglaInsigniaClub.Texto(nivel));
        }

        [TestMethod]
        public async Task Servicio_SinEmpresa_LaPorDefecto()
        {
            var handler = new HandlerFalso();

            await new ServicioNivelClubCliente(new FactoriaFalsa(handler)).Leer(null, "12345", CancellationToken.None);

            Assert.AreEqual("GET /api/Club/Clientes/12345?empresa=1", handler.Urls[0]);
        }

        [TestMethod]
        public async Task Servicio_ErrorDeLaApi_TiempoAgotadoOJsonRaro_Null()
        {
            var con403 = new HandlerFalso { Codigo = HttpStatusCode.Forbidden, Respuesta = "\"Solo puede consultar su propio nivel del club.\"" };
            var con500 = new HandlerFalso { Codigo = HttpStatusCode.InternalServerError, Respuesta = "{\"Message\":\"Error\"}" };
            var agotado = new HandlerFalso { Lanzar = true };
            var raro = new HandlerFalso { Respuesta = "<html>" };

            Assert.IsNull(await new ServicioNivelClubCliente(new FactoriaFalsa(con403)).Leer("1", "12345", CancellationToken.None));
            Assert.IsNull(await new ServicioNivelClubCliente(new FactoriaFalsa(con500)).Leer("1", "12345", CancellationToken.None));
            Assert.IsNull(await new ServicioNivelClubCliente(new FactoriaFalsa(agotado)).Leer("1", "12345", CancellationToken.None));
            Assert.IsNull(await new ServicioNivelClubCliente(new FactoriaFalsa(raro)).Leer("1", "12345", CancellationToken.None));
            Assert.IsNull(await new ServicioNivelClubCliente(null).Leer("1", "12345", CancellationToken.None));
            Assert.IsNull(await new ServicioNivelClubCliente(new FactoriaFalsa(con403)).Leer("1", " ", CancellationToken.None));
        }

        [TestMethod]
        public async Task Servicio_ClubApagado_LaRespuestaNoPintaNada()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Vigente\":false,\"Nivel\":\"\",\"Suspendido\":false}" };

            NivelClubClienteDTO nivel = await new ServicioNivelClubCliente(new FactoriaFalsa(handler)).Leer("1", "12345", CancellationToken.None);

            Assert.IsNotNull(nivel);
            Assert.IsNull(ReglaInsigniaClub.Texto(nivel));
        }
    }
}

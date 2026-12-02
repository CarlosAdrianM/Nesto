using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Sugerencia 1560 (Almacén, 02/12/26): «Dar por entregado…» un envío del reparto propio que nadie cerró en la parada
    /// (POST api/RepartoPropio/Envios/{id}/DarPorEntregado): el servicio, el paso común y el diálogo.
    /// </summary>
    [TestClass]
    public class DarPorEntregadoRepartoTests
    {
        private static readonly DateTime AHORA = new DateTime(2026, 12, 2, 10, 15, 0);

        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Cuerpos = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "{}";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.PathAndQuery);
                Cuerpos.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                return new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        // ------------------------------------------------------------------ el servicio

        [TestMethod]
        public async Task Servicio_PostConMotivoFechaYClave_YLeeLaRespuesta()
        {
            var handler = new HandlerFalso { Respuesta = "{\"EnvioId\":251511,\"Estado\":\"Entregado\",\"BultosEntregados\":0}" };
            var clave = Guid.NewGuid();

            EstadoEnvioRepartoModel entregado = await new ServicioEntregaOficinaReparto(new FactoriaFalsa(handler)).DarPorEntregado(251511,
                new PeticionDarPorEntregadoReparto { Motivo = "Lo entregó Miguel sin leer", FechaEntrega = new DateTime(2026, 11, 27), ClaveIdempotencia = clave });

            Assert.AreEqual("POST /api/RepartoPropio/Envios/251511/DarPorEntregado", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual("Lo entregó Miguel sin leer", (string)cuerpo["Motivo"]);
            StringAssert.Contains(handler.Cuerpos[0], "\"FechaEntrega\":\"2026-11-27T00:00:00\"");
            Assert.AreEqual(clave.ToString(), (string)cuerpo["ClaveIdempotencia"]);
            Assert.AreEqual("Entregado", entregado.Estado);
        }

        [TestMethod]
        public void Servicio_SinFecha_NoLaManda()
        {
            JObject cuerpo = JObject.Parse(ServicioEntregaOficinaReparto.Cuerpo(new PeticionDarPorEntregadoReparto { Motivo = "x", ClaveIdempotencia = Guid.NewGuid() }));

            Assert.IsNull(cuerpo["FechaEntrega"]);
        }

        [TestMethod]
        public async Task Servicio_409EnFurgoneta_LanzaConSuMensajeYCodigo()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Conflict,
                Respuesta = "{\"error\":\"EN_FURGONETA\",\"Message\":\"El envío 251511 va en la furgoneta de Andre desde las 9:10.\",\"Codigo\":\"EN_FURGONETA\",\"Repartidor\":\"Andre\"}"
            };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(() =>
                new ServicioEntregaOficinaReparto(new FactoriaFalsa(handler)).DarPorEntregado(251511, new PeticionDarPorEntregadoReparto { Motivo = "x" }));

            Assert.AreEqual("El envío 251511 va en la furgoneta de Andre desde las 9:10.", ex.Message);
            Assert.AreEqual("EN_FURGONETA", ex.CodigoApi);
        }

        [TestMethod]
        public async Task Servicio_ApiVieja404_ServidorSinActualizar()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.NotFound,
                Respuesta = "{\"Message\":\"No HTTP resource was found that matches the request URI 'http://x/api/RepartoPropio/Envios/251511/DarPorEntregado'.\"}"
            };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(() =>
                new ServicioEntregaOficinaReparto(new FactoriaFalsa(handler)).DarPorEntregado(251511, new PeticionDarPorEntregadoReparto { Motivo = "x" }));

            Assert.IsTrue(ex.ServidorSinActualizar);
        }

        // ------------------------------------------------------------------ el paso común

        private IServicioDialogos _dialogos;
        private ParametrosDialogo _parametros;
        private readonly List<PeticionDarPorEntregadoReparto> _peticiones = new List<PeticionDarPorEntregadoReparto>();

        [TestInitialize]
        public void Preparar()
        {
            _dialogos = A.Fake<IServicioDialogos>();
            _parametros = null;
            _peticiones.Clear();
        }

        private void ElUsuarioContesta(string motivo, DateTime? fecha)
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(DarPorEntregadoDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .ReturnsLazily((string _, ParametrosDialogo p) =>
                {
                    _parametros = p;
                    return Task.FromResult(motivo == null
                        ? new ResultadoDialogo(ResultadoBoton.Cancel)
                        : new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                        {
                            { DarPorEntregadoDialogViewModel.PARAMETRO_MOTIVO, motivo },
                            { DarPorEntregadoDialogViewModel.PARAMETRO_FECHA, fecha }
                        }));
                });
        }

        private DadorPorEntregadoReparto Dador(Func<int, PeticionDarPorEntregadoReparto, Task<EstadoEnvioRepartoModel>> llamada = null)
            => new DadorPorEntregadoReparto(llamada ?? ((id, p) =>
            {
                _peticiones.Add(p);
                return Task.FromResult(new EstadoEnvioRepartoModel { EnvioId = id, Estado = "Entregado" });
            }), _dialogos, null, () => AHORA);

        [TestMethod]
        public async Task Cancelado_NoLlama()
        {
            ElUsuarioContesta(null, null);

            EstadoEnvioRepartoModel resultado = await Dador().DarPorEntregado(251511, 930999, "15191", "0", "SALÓN EJEMPLO", new DateTime(2026, 11, 25));

            Assert.IsNull(resultado);
            Assert.AreEqual(0, _peticiones.Count);
        }

        [TestMethod]
        public async Task ElDialogo_DiceElEnvioPedidoYCliente_YLimitaLasFechas()
        {
            ElUsuarioContesta(null, null);

            await Dador().DarPorEntregado(251511, 930999, "15191", "0", "SALÓN EJEMPLO", new DateTime(2026, 11, 25, 18, 0, 0));

            string mensaje = _parametros.GetValue<string>(DarPorEntregadoDialogViewModel.PARAMETRO_MENSAJE);
            StringAssert.StartsWith(mensaje, "Envío 251511 · pedido 930999 · cliente 15191/0 SALÓN EJEMPLO");
            Assert.AreEqual(AHORA.Date, _parametros.GetValue<DateTime>(DarPorEntregadoDialogViewModel.PARAMETRO_HOY));
            Assert.AreEqual(new DateTime(2026, 11, 25), _parametros.GetValue<DateTime?>(DarPorEntregadoDialogViewModel.PARAMETRO_FECHA_MINIMA));
        }

        [TestMethod]
        public async Task SinMotivo_NoLlamaYLoDice()
        {
            ElUsuarioContesta("   ", AHORA.Date);

            await Dador().DarPorEntregado(251511, 930999, "15191", "0", "X", new DateTime(2026, 11, 25));

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(DarPorEntregadoDialogViewModel.MENSAJE_FALTA_MOTIVO)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Hoy_NoMandaFecha_OtroDia_LaManda_YCadaIntentoConClaveNueva()
        {
            ElUsuarioContesta("  Lo entregó Miguel  ", AHORA.Date);
            DadorPorEntregadoReparto dador = Dador();

            await dador.DarPorEntregado(251511, 930999, "15191", "0", "X", new DateTime(2026, 11, 25));
            ElUsuarioContesta("Lo entregó Miguel", new DateTime(2026, 11, 27));
            await dador.DarPorEntregado(251511, 930999, "15191", "0", "X", new DateTime(2026, 11, 25));

            Assert.AreEqual(2, _peticiones.Count);
            Assert.AreEqual("Lo entregó Miguel", _peticiones[0].Motivo);
            Assert.IsNull(_peticiones[0].FechaEntrega, "Hoy: la API pone la hora de ahora");
            Assert.AreEqual(new DateTime(2026, 11, 27), _peticiones[1].FechaEntrega);
            Assert.IsNotNull(_peticiones[0].ClaveIdempotencia);
            Assert.AreNotEqual(_peticiones[0].ClaveIdempotencia, _peticiones[1].ClaveIdempotencia);
            A.CallTo(() => _dialogos.ShowNotification(DadorPorEntregadoReparto.TITULO, A<string>.That.Contains("dado por entregado"))).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task FechaAnteriorAlEnvio_NoLlama()
        {
            ElUsuarioContesta("x", new DateTime(2026, 11, 20));

            await Dador().DarPorEntregado(251511, 930999, "15191", "0", "X", new DateTime(2026, 11, 25));

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("anterior al envío (25/11/2026)"))).MustHaveHappenedOnceExactly();
        }

        [DataTestMethod]
        [DataRow(403, "{\"Message\":\"Dar por entregado un envío del reparto propio es cosa de Almacén, Dirección e Informática.\"}",
            "Dar por entregado un envío del reparto propio es cosa de Almacén, Dirección e Informática.")]
        [DataRow(409, "{\"Message\":\"El envío 251511 lleva 45,00 € de reembolso: desde la oficina no se da por entregado.\",\"Codigo\":\"CON_REEMBOLSO\"}",
            "El envío 251511 lleva 45,00 € de reembolso: desde la oficina no se da por entregado.")]
        [DataRow(409, "{\"Message\":\"El envío 251511 ya está entregado.\"}", "El envío 251511 ya está entregado.")]
        [DataRow(404, "{\"Message\":\"No HTTP resource was found that matches the request URI 'x'.\"}", DadorPorEntregadoReparto.MENSAJE_SERVIDOR_SIN_ACTUALIZAR)]
        public async Task Errores_SeEnsenanConSuTexto(int codigo, string cuerpo, string esperado)
        {
            ElUsuarioContesta("x", AHORA.Date);

            EstadoEnvioRepartoModel resultado = await Dador((id, p) => throw ErroresApiReparto.Excepcion(codigo, cuerpo, ServicioEntregaOficinaReparto.MENSAJE_SIN_PERMISO))
                .DarPorEntregado(251511, 930999, "15191", "0", "X", new DateTime(2026, 11, 25));

            Assert.IsNull(resultado);
            A.CallTo(() => _dialogos.ShowError(esperado)).MustHaveHappenedOnceExactly();
        }

        // ------------------------------------------------------------------ el diálogo

        [TestMethod]
        public void Dialogo_HoyPorDefecto_SoloSeAceptaConMotivoYFechaValida()
        {
            var dialogo = new DarPorEntregadoDialogViewModel();
            ResultadoDialogo cerrado = null;
            dialogo.RequestClose += r => cerrado = r;
            dialogo.OnDialogOpened(new ParametrosDialogo
            {
                { DarPorEntregadoDialogViewModel.PARAMETRO_HOY, AHORA.Date },
                { DarPorEntregadoDialogViewModel.PARAMETRO_FECHA_MINIMA, (DateTime?)new DateTime(2026, 11, 25) }
            });

            Assert.AreEqual(AHORA.Date, dialogo.Fecha);
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null), "sin motivo");
            dialogo.Motivo = "Lo entregó Miguel";
            Assert.IsTrue(dialogo.AceptarCommand.CanExecute(null));
            dialogo.Fecha = AHORA.Date.AddDays(1);
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null), "futura");
            dialogo.Fecha = new DateTime(2026, 11, 24);
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null), "anterior al envío");
            dialogo.Fecha = new DateTime(2026, 11, 27);

            dialogo.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, cerrado.Result);
            Assert.AreEqual("Lo entregó Miguel", cerrado.Parameters.GetValue<string>(DarPorEntregadoDialogViewModel.PARAMETRO_MOTIVO));
            Assert.AreEqual(new DateTime(2026, 11, 27), cerrado.Parameters.GetValue<DateTime?>(DarPorEntregadoDialogViewModel.PARAMETRO_FECHA));
        }

        [TestMethod]
        public void Dialogo_Cancelar_DevuelveCancel()
        {
            var dialogo = new DarPorEntregadoDialogViewModel();
            ResultadoDialogo cerrado = null;
            dialogo.RequestClose += r => cerrado = r;

            dialogo.CancelarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.Cancel, cerrado.Result);
        }
    }
}

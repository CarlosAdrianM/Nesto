using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): el servicio (api/EnviosAgencias/{id}/Perdido y …/Perdidos), el
    /// paso común con los diálogos (<see cref="GestorEnviosPerdidos"/>) y los dos diálogos.
    /// </summary>
    [TestClass]
    public class EnviosPerdidosTests
    {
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

        private IServicioEnviosPerdidos _servicio;
        private IServicioDialogos _dialogos;
        private GestorEnviosPerdidos _gestor;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IServicioEnviosPerdidos>();
            _dialogos = A.Fake<IServicioDialogos>();
            _gestor = new GestorEnviosPerdidos(_servicio, _dialogos);
        }

        private static EnvioPerdidoPropuestaModel Propuesta(bool puede = true) => new EnvioPerdidoPropuestaModel
        {
            Envio = 251300,
            Pedido = 925137,
            Cliente = "10001",
            Contacto = "0",
            Nombre = "PELUQUERÍA EJEMPLO",
            Agencia = 1,
            NombreAgencia = "GLS",
            PuedeRegistrar = puede,
            MotivoNoPuede = puede ? null : "El envío ya está entregado: no se puede dar por perdido.",
            Lineas = new List<LineaEnvioPerdidoModel>
            {
                new LineaEnvioPerdidoModel { NumeroOrden = 1, Producto = "12345", Texto = "CHAMPÚ", Cantidad = 3, Coste = 2.5M, Disponible = 10 },
                new LineaEnvioPerdidoModel { NumeroOrden = 2, Producto = "67890", Texto = "MASCARILLA", Cantidad = 1, Coste = 4M, Disponible = 0 }
            },
            Coste = 11.5M,
            Kilos = 2.5M,
            PortesEnvio = 6.9M,
            MaximoReclamable = 23.57M,
            CuentaCoste = "62400016",
            NombreCuentaCoste = "Pérdidas GLS",
            EfectosARetener = new List<EfectoARetenerModel>
            {
                new EfectoARetenerModel { Documento = "NV26/000123", Efecto = "1", Importe = 30.25M, Vencimiento = new DateTime(2027, 1, 15) }
            },
            Avisos = new List<string> { "El envío no lleva reembolso." }
        };

        private static EnvioPerdidoModel Perdido(bool reclamar = true, bool resolver = true, bool aparecer = true) => new EnvioPerdidoModel
        {
            Envio = 251300,
            Pedido = 925137,
            NombreAgencia = "GLS",
            Estado = EnvioPerdidoModel.POR_RECLAMAR,
            Coste = 11.5M,
            MaximoLegal = 23.57M,
            NotaReposicion = 933500,
            PuedeReclamar = reclamar,
            PuedeResolver = resolver,
            PuedeAparecer = aparecer
        };

        private void DialogoPerdidoDevuelve(RegistrarPerdidoPeticion peticion)
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(PerdidoAgenciaDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                {
                    { PerdidoAgenciaDialogViewModel.PARAMETRO_PETICION, peticion }
                })));
        }

        // ------------------------------------------------------------------ el servicio

        [TestMethod]
        public async Task Servicio_LeerPropuesta_GetYLeeLosCampos_LoQueFaltaNoRompe()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Envio\":251300,\"Pedido\":925137,\"PuedeRegistrar\":true,\"Lineas\":[{\"NumeroOrden\":1,\"Producto\":\"12345\",\"Cantidad\":3}],"
                    + "\"Facturas\":[{\"Numero\":\"NV26/000123\"},\"NV26/000124\"],\"CampoNuevo\":\"x\"}"
            };

            EnvioPerdidoPropuestaModel propuesta = await new ServicioEnviosPerdidos(new FactoriaFalsa(handler)).LeerPropuesta(251300);

            Assert.AreEqual("GET /api/EnviosAgencias/251300/Perdido", handler.Urls[0]);
            Assert.IsTrue(propuesta.PuedeRegistrar);
            Assert.AreEqual(3, propuesta.Lineas.Single().Cantidad);
            Assert.IsNull(propuesta.Coste);
            CollectionAssert.AreEqual(new[] { "NV26/000123", "NV26/000124" }, propuesta.TextosFacturas);
            Assert.AreEqual(0, propuesta.EfectosARetener.Count);
        }

        [TestMethod]
        public async Task Servicio_Registrar_PostConEnsayoYSinLineasSiSonTodas()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Ensayo\":true,\"NotaReposicion\":933500,\"Avisos\":[\"a\"]}" };

            EnvioPerdidoResultadoModel resultado = await new ServicioEnviosPerdidos(new FactoriaFalsa(handler))
                .Registrar(251300, new RegistrarPerdidoPeticion { Motivo = "No aparece" });

            Assert.AreEqual("POST /api/EnviosAgencias/251300/Perdido", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.AreEqual("Reponer", (string)cuerpo["Solucion"]);
            Assert.IsTrue((bool)cuerpo["Ensayo"]);
            Assert.IsTrue((bool)cuerpo["RetenerRecibo"]);
            Assert.IsNull(cuerpo["Lineas"]);
            Assert.AreEqual(933500, resultado.NotaReposicion);
        }

        [TestMethod]
        public async Task Servicio_Cargar_SoloAbiertosEnLaRuta()
        {
            var handler = new HandlerFalso { Respuesta = "[{\"Envio\":251300,\"Estado\":\"Reclamada\",\"DiasDesdeReclamada\":5,\"PuedeResolver\":true}]" };
            var servicio = new ServicioEnviosPerdidos(new FactoriaFalsa(handler));

            List<EnvioPerdidoModel> abiertos = await servicio.Cargar(true);
            await servicio.Cargar(false);

            Assert.AreEqual("GET /api/EnviosAgencias/Perdidos?soloAbiertos=true", handler.Urls[0]);
            Assert.AreEqual("GET /api/EnviosAgencias/Perdidos?soloAbiertos=false", handler.Urls[1]);
            Assert.AreEqual("Reclamada hace 5 días", abiertos.Single().TextoEstadoReclamacion);
            Assert.IsTrue(abiertos.Single().PuedeResolver);
        }

        [TestMethod]
        public async Task Servicio_Pasos_RutasYCuerpos()
        {
            var handler = new HandlerFalso();
            var servicio = new ServicioEnviosPerdidos(new FactoriaFalsa(handler));

            await servicio.Reclamada(1, null);
            await servicio.Aceptada(2, 20.5M, true);
            await servicio.Rechazada(3, " No hay seguro ");
            await servicio.Aparecido(4, QueHaAparecido.HA_VUELTO, "Llegó la caja", false);

            CollectionAssert.AreEqual(new[]
            {
                "POST /api/EnviosAgencias/1/Perdido/Reclamada",
                "POST /api/EnviosAgencias/2/Perdido/Aceptada",
                "POST /api/EnviosAgencias/3/Perdido/Rechazada",
                "POST /api/EnviosAgencias/4/Perdido/Aparecido"
            }, handler.Urls);
            Assert.AreEqual(20.5M, (decimal)JObject.Parse(handler.Cuerpos[1])["Importe"]);
            Assert.IsTrue((bool)JObject.Parse(handler.Cuerpos[1])["Ensayo"]);
            Assert.AreEqual("No hay seguro", (string)JObject.Parse(handler.Cuerpos[2])["Motivo"]);
            Assert.AreEqual("HaVuelto", (string)JObject.Parse(handler.Cuerpos[3])["Que"]);
            Assert.IsFalse((bool)JObject.Parse(handler.Cuerpos[3])["Ensayo"]);
        }

        [TestMethod]
        public async Task Servicio_503SinScript_MensajeDeUsted()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.ServiceUnavailable, Respuesta = "{\"Message\":\"Falta el script\",\"Codigo\":\"SIN_SCRIPT\"}" };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(
                () => new ServicioEnviosPerdidos(new FactoriaFalsa(handler)).Registrar(251300, new RegistrarPerdidoPeticion()));

            Assert.AreEqual(GestorEnviosPerdidos.MENSAJE_SIN_SCRIPT, GestorEnviosPerdidos.MensajeError(ex));
            Assert.IsTrue(GestorEnviosPerdidos.EsServidorSinPerdidos(ex));
        }

        [TestMethod]
        public async Task Servicio_404DeRuta_ServidorSinActualizar()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.NotFound, Respuesta = "{\"Message\":\"No HTTP resource was found that matches the request URI\"}" };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(
                () => new ServicioEnviosPerdidos(new FactoriaFalsa(handler)).Cargar(true));

            Assert.AreEqual(GestorEnviosPerdidos.MENSAJE_SERVIDOR_SIN_ACTUALIZAR, GestorEnviosPerdidos.MensajeError(ex));
            Assert.IsTrue(GestorEnviosPerdidos.EsServidorSinPerdidos(ex));
        }

        [TestMethod]
        public async Task Servicio_409ConMensaje_ElDeLaApi()
        {
            var handler = new HandlerFalso { Codigo = HttpStatusCode.Conflict, Respuesta = "{\"Message\":\"El envío lleva reembolso.\",\"Codigo\":\"CON_REEMBOLSO\"}" };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(
                () => new ServicioEnviosPerdidos(new FactoriaFalsa(handler)).Registrar(251300, new RegistrarPerdidoPeticion()));

            Assert.AreEqual("El envío lleva reembolso.", GestorEnviosPerdidos.MensajeError(ex));
            Assert.AreEqual("CON_REEMBOLSO", ex.CodigoApi);
            Assert.IsFalse(GestorEnviosPerdidos.EsServidorSinPerdidos(ex));
        }

        // ------------------------------------------------------------------ el modelo

        [TestMethod]
        public void Modelo_TextosEnEspannol()
        {
            var perdido = new EnvioPerdidoModel { Envio = 1, Coste = 1234.5M, MaximoReclamable = 20M, ImporteAceptado = null, FechaRegistro = new DateTime(2026, 12, 17), EstadoReclamacion = "PorReclamar" };

            Assert.AreEqual("1.234,50 €", perdido.TextoCoste);
            Assert.AreEqual("20,00 €", perdido.TextoMaximo);
            Assert.AreEqual(string.Empty, perdido.TextoAceptado);
            Assert.AreEqual("17/12/26", perdido.TextoFecha);
            Assert.AreEqual("Por reclamar", perdido.TextoEstadoReclamacion);
        }

        [TestMethod]
        public void Efecto_Texto()
        {
            var efecto = new EfectoARetenerModel { Documento = "NV26/000123", Efecto = "1", Importe = 30.25M, Vencimiento = new DateTime(2027, 1, 15) };

            Assert.AreEqual("Recibo 1 de la factura NV26/000123 (30,25 €, vence el 15/01/27)", efecto.Texto);
        }

        // ------------------------------------------------------------------ «Perdido por la agencia…»

        [TestMethod]
        public async Task RegistrarPerdido_NoPuede_EnsennaElMotivoYNoAbreElDialogo()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Returns(Propuesta(puede: false));

            bool hecho = await _gestor.RegistrarPerdido(251300);

            Assert.IsFalse(hecho);
            A.CallTo(() => _dialogos.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, "El envío ya está entregado: no se puede dar por perdido.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task RegistrarPerdido_EnsayoSinAvisos_LoHaceDeVerdadSinPreguntarYDiceLaNota()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Returns(Propuesta());
            DialogoPerdidoDevuelve(new RegistrarPerdidoPeticion { Motivo = "No aparece" });
            var ensayos = new List<bool>();
            A.CallTo(() => _servicio.Registrar(251300, A<RegistrarPerdidoPeticion>._))
                .ReturnsLazily((int _, RegistrarPerdidoPeticion p) =>
                {
                    ensayos.Add(p.Ensayo);
                    return Task.FromResult(new EnvioPerdidoResultadoModel { Ensayo = p.Ensayo, NotaReposicion = p.Ensayo ? (int?)null : 933500 });
                });

            bool hecho = await _gestor.RegistrarPerdido(251300);

            Assert.IsTrue(hecho);
            CollectionAssert.AreEqual(new[] { true, false }, ensayos);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, A<string>.That.Contains("nota de entrega 933500"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task RegistrarPerdido_EnsayoConAvisos_PreguntaYSiDiceQueNoNoLoHace()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Returns(Propuesta());
            DialogoPerdidoDevuelve(new RegistrarPerdidoPeticion { Motivo = "No aparece" });
            A.CallTo(() => _servicio.Registrar(251300, A<RegistrarPerdidoPeticion>.That.Matches(p => p.Ensayo)))
                .Returns(new EnvioPerdidoResultadoModel { Ensayo = true, Avisos = new List<string> { "El pedido tiene un reenvío pendiente: 251400." } });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(GestorEnviosPerdidos.TITULO_PERDIDO, A<string>.That.Contains("251400"), true)).Returns(false);

            bool hecho = await _gestor.RegistrarPerdido(251300);

            Assert.IsFalse(hecho);
            A.CallTo(() => _servicio.Registrar(251300, A<RegistrarPerdidoPeticion>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task RegistrarPerdido_EnsayoConAvisos_ConfirmadoLoHace()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Returns(Propuesta());
            DialogoPerdidoDevuelve(new RegistrarPerdidoPeticion { Motivo = "No aparece" });
            A.CallTo(() => _servicio.Registrar(251300, A<RegistrarPerdidoPeticion>.That.Matches(p => p.Ensayo)))
                .Returns(new EnvioPerdidoResultadoModel { Ensayo = true, Avisos = new List<string> { "Aviso" } });
            A.CallTo(() => _servicio.Registrar(251300, A<RegistrarPerdidoPeticion>.That.Matches(p => !p.Ensayo)))
                .Returns(new EnvioPerdidoResultadoModel { NotaReposicion = 933500, Mensaje = "Hecho." });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);

            bool hecho = await _gestor.RegistrarPerdido(251300);

            Assert.IsTrue(hecho);
            A.CallTo(() => _dialogos.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, "Hecho. Nota de reposición: 933500.")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task RegistrarPerdido_Cancelado_NoLlamaAlPost()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Returns(Propuesta());
            A.CallTo(() => _dialogos.ShowDialogAsync(PerdidoAgenciaDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.Cancel)));

            Assert.IsFalse(await _gestor.RegistrarPerdido(251300));
            A.CallTo(() => _servicio.Registrar(A<int>._, A<RegistrarPerdidoPeticion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task RegistrarPerdido_ServidorSinActualizar_AvisoClaroSinError()
        {
            A.CallTo(() => _servicio.LeerPropuesta(251300)).Throws(new ApiRepartoException(ErroresApiReparto.MENSAJE_SERVIDOR_SIN_ACTUALIZAR, 404, null, true));
            bool registrado = false;
            var gestor = new GestorEnviosPerdidos(_servicio, _dialogos, _ => registrado = true);

            Assert.IsFalse(await gestor.RegistrarPerdido(251300));

            A.CallTo(() => _dialogos.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, GestorEnviosPerdidos.MENSAJE_SERVIDOR_SIN_ACTUALIZAR)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(registrado);
        }

        [TestMethod]
        public void TextoRegistrado_Abonar_ConRectificativa()
        {
            string texto = GestorEnviosPerdidos.TextoRegistrado(251300, new EnvioPerdidoResultadoModel { Rectificativa = "RV26/000045", Avisos = new List<string> { "Ojo" } });

            Assert.AreEqual("Registrado el envío 251300 como perdido por la agencia. Se le ha abonado al cliente con la rectificativa RV26/000045.\r\r• Ojo", texto);
        }

        // ------------------------------------------------------------------ la pestaña Perdidos

        [TestMethod]
        public async Task Reclamada_ConfirmaYLlama()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(GestorEnviosPerdidos.TITULO_RECLAMADA, A<string>._)).Returns(true);

            Assert.IsTrue(await _gestor.Reclamada(Perdido()));

            A.CallTo(() => _servicio.Reclamada(251300, null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Reclamada_SinPermisoDeLaApi_NoHaceNada()
        {
            Assert.IsFalse(await _gestor.Reclamada(Perdido(reclamar: false)));
            A.CallTo(() => _servicio.Reclamada(A<int>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Aceptada_EnsayoConfirmadoYDeVerdad()
        {
            A.CallTo(() => _dialogos.GetAmount(GestorEnviosPerdidos.TITULO_ACEPTADA, A<string>.That.Contains("23,57 €"))).Returns(20M);
            A.CallTo(() => _servicio.Aceptada(251300, 20M, true)).Returns(new PasoPerdidoResultadoModel { Ensayo = true, Mensaje = "Se cargarán 20,00 € a GLS." });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(GestorEnviosPerdidos.TITULO_ACEPTADA, A<string>.That.StartsWith("Se cargarán 20,00 € a GLS."), true)).Returns(true);

            Assert.IsTrue(await _gestor.Aceptada(Perdido()));

            A.CallTo(() => _servicio.Aceptada(251300, 20M, false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Aceptada_ImporteCero_NoLlama()
        {
            A.CallTo(() => _dialogos.GetAmount(A<string>._, A<string>._)).Returns(0M);

            Assert.IsFalse(await _gestor.Aceptada(Perdido()));

            A.CallTo(() => _servicio.Aceptada(A<int>._, A<decimal>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Rechazada_PideMotivoYLlama()
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(MotivoObligatorioDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO, "Sin seguro" } })));

            Assert.IsTrue(await _gestor.Rechazada(Perdido()));

            A.CallTo(() => _servicio.Rechazada(251300, "Sin seguro")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Aparecido_EnsayoConfirmadoYDeVerdad()
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(AparecidoEnvioPerdidoDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                {
                    { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_QUE, QueHaAparecido.ENTREGADO },
                    { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO, "Lo dice la clienta" }
                })));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(GestorEnviosPerdidos.TITULO_APARECIDO, A<string>._, true)).Returns(true);

            Assert.IsTrue(await _gestor.Aparecido(Perdido()));

            A.CallTo(() => _servicio.Aparecido(251300, QueHaAparecido.ENTREGADO, "Lo dice la clienta", true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.Aparecido(251300, QueHaAparecido.ENTREGADO, "Lo dice la clienta", false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Aparecido_NoConfirmado_SoloEnsaya()
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(AparecidoEnvioPerdidoDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                {
                    { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_QUE, QueHaAparecido.ANTES_DE_REPONER },
                    { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO, "Estaba en el almacén" }
                })));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(false);

            Assert.IsFalse(await _gestor.Aparecido(Perdido()));

            A.CallTo(() => _servicio.Aparecido(A<int>._, A<string>._, A<string>._, false)).MustNotHaveHappened();
        }

        // ------------------------------------------------------------------ los diálogos

        private static PerdidoAgenciaDialogViewModel DialogoAbierto()
        {
            var vm = new PerdidoAgenciaDialogViewModel();
            vm.OnDialogOpened(new ParametrosDialogo { { PerdidoAgenciaDialogViewModel.PARAMETRO_PROPUESTA, Propuesta() } });
            return vm;
        }

        [TestMethod]
        public void Dialogo_PorDefectoReponerTodoYFraseDeLaFactura()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();

            Assert.IsTrue(vm.EsReponer);
            Assert.AreEqual("La factura del cliente no se toca: él no verá abonos ni cargos por esto.", vm.TextoFacturaNoSeToca);
            Assert.AreEqual(2, vm.Lineas.Count);
            Assert.AreEqual(3, vm.Lineas[0].Cantidad);
            Assert.IsTrue(vm.HayRecibos);
            Assert.AreEqual("Se retiene hasta que el cliente reciba la reposición: Recibo 1 de la factura NV26/000123 (30,25 €, vence el 15/01/27).", vm.TextoRecibos);
            Assert.AreEqual("Coste: 11,50 €, a la cuenta 62400016 (Pérdidas GLS), como gasto de la agencia.", vm.TextoCoste);
            Assert.AreEqual("A la agencia se le puede reclamar como mucho 23,57 € (2,5 kg; portes 6,90 €).", vm.TextoMaximo);
            Assert.IsTrue(vm.HayAvisos);
            Assert.IsTrue(vm.Lineas[1].SinStockSuficiente);
            Assert.IsFalse(vm.PuedeAceptar); // falta el motivo
        }

        [TestMethod]
        public void Dialogo_SinCambiarCantidades_PeticionSinLineas()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();
            vm.Motivo = "  GLS no lo encuentra ";

            RegistrarPerdidoPeticion peticion = vm.Peticion();

            Assert.IsTrue(vm.PuedeAceptar);
            Assert.IsNull(peticion.Lineas);
            Assert.AreEqual("Reponer", peticion.Solucion);
            Assert.AreEqual("GLS no lo encuentra", peticion.Motivo);
            Assert.IsTrue(peticion.RetenerRecibo);
            Assert.IsTrue(peticion.Ensayo);
        }

        [TestMethod]
        public void Dialogo_CantidadesCambiadas_SoloLasQueLlevanCantidad_YNoPasaDeLoQueSalio()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();
            vm.Motivo = "Falta una caja";
            vm.Lineas[0].Cantidad = 99;
            Assert.AreEqual(3, vm.Lineas[0].Cantidad);
            vm.Lineas[0].Cantidad = 2;
            vm.Lineas[1].Cantidad = 0;

            RegistrarPerdidoPeticion peticion = vm.Peticion();

            Assert.AreEqual(1, peticion.Lineas.Count);
            Assert.AreEqual(1, peticion.Lineas[0].NumeroOrden);
            Assert.AreEqual(2, peticion.Lineas[0].Cantidad);
            StringAssert.Contains(vm.TextoCoste, "será menos");
        }

        [TestMethod]
        public void Dialogo_Abonar_SinFraseSinReciboYNoRetiene()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();
            vm.Motivo = "Ya no lo quiere";
            vm.EsAbonar = true;

            Assert.IsFalse(vm.EsReponer);
            Assert.IsFalse(vm.HayRecibos);
            Assert.AreEqual("Registrar y abonar", vm.TextoAceptar);
            Assert.AreEqual("Abonar", vm.Peticion().Solucion);
            Assert.IsFalse(vm.Peticion().RetenerRecibo);
        }

        [TestMethod]
        public void Dialogo_TodasACero_NoSePuedeAceptar()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();
            vm.Motivo = "x";
            foreach (LineaPerdidoEditable linea in vm.Lineas)
            {
                linea.Cantidad = 0;
            }

            Assert.IsFalse(vm.PuedeAceptar);
        }

        [TestMethod]
        public void Dialogo_Aceptar_DevuelveLaPeticion()
        {
            PerdidoAgenciaDialogViewModel vm = DialogoAbierto();
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;
            vm.Motivo = "Perdido";

            vm.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
            Assert.AreEqual("Perdido", resultado.Parameters.GetValue<RegistrarPerdidoPeticion>(PerdidoAgenciaDialogViewModel.PARAMETRO_PETICION).Motivo);
        }

        [TestMethod]
        public void Dialogo_PropuestaVacia_NoRompe()
        {
            var vm = new PerdidoAgenciaDialogViewModel();
            vm.OnDialogOpened(new ParametrosDialogo { { PerdidoAgenciaDialogViewModel.PARAMETRO_PROPUESTA, JsonConvert.DeserializeObject<EnvioPerdidoPropuestaModel>("{\"Envio\":1}") } });

            Assert.AreEqual(0, vm.Lineas.Count);
            Assert.AreEqual("Coste: la API no lo ha calculado.", vm.TextoCoste);
            Assert.AreEqual("El envío no tiene peso: no se sabe cuánto se le puede reclamar a la agencia.", vm.TextoMaximo);
            Assert.IsFalse(vm.HayRecibos);
            Assert.IsFalse(vm.HayAvisos);
        }

        [TestMethod]
        public void DialogoAparecido_TresOpcionesYMotivo()
        {
            var vm = new AparecidoEnvioPerdidoDialogViewModel();
            vm.OnDialogOpened(new ParametrosDialogo
            {
                { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_DESCRIPCION, "envío 251300 (pedido 925137)" },
                { AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_NOTA_REPOSICION, (int?)933500 }
            });
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;

            StringAssert.Contains(vm.Cabecera, "nota 933500");
            Assert.IsFalse(vm.PuedeAceptar);
            vm.EsHaVuelto = true;
            Assert.IsFalse(vm.PuedeAceptar);
            vm.Motivo = "Ha llegado la caja";
            vm.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
            Assert.AreEqual(QueHaAparecido.HA_VUELTO, resultado.Parameters.GetValue<string>(AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_QUE));
            Assert.AreEqual("Ha llegado la caja", resultado.Parameters.GetValue<string>(AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO));
            Assert.AreEqual("La caja ha vuelto al almacén", vm.TextoHaVuelto);
        }
    }
}

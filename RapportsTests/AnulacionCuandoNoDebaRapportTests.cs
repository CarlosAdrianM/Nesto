using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Rapports;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RapportsTests
{
    /// <summary>
    /// Carlos 28/12/26: «Quitar de mi listado» con «pasar a nulo» y deuda: la misma pregunta que en la ficha comercial y, con «Sí», se pide que
    /// se anule sola cuando no deba.
    /// </summary>
    [TestClass]
    public class AnulacionCuandoNoDebaRapportTests
    {
        private const string RECHAZO = "{\"Message\":\"El cliente 10001 tiene pendientes en el extracto.\",\"Codigo\":\"CLIENTE_NO_ANULABLE\",\"details\":{\"puedeAnularCuandoNoDeba\":true,\"contacto\":\"2\"}}";

        private class ApiFalsa : HttpMessageHandler
        {
            public readonly List<(string Peticion, string Cuerpo)> Peticiones = new List<(string, string)>();
            public Func<HttpRequestMessage, (HttpStatusCode, string)> Contestar;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticiones.Add(($"{request.Method} {request.RequestUri.PathAndQuery}", request.Content == null ? null : await request.Content.ReadAsStringAsync()));
                (HttpStatusCode estado, string cuerpo) = Contestar(request);
                return new HttpResponseMessage(estado) { Content = new StringContent(cuerpo) };
            }
        }

        private readonly IServicioDialogos dialogo = A.Fake<IServicioDialogos>();
        private readonly IRapportService servicio = A.Fake<IRapportService>();

        private RapportViewModel ViewModel(bool contestaSi)
        {
            A.CallTo(() => dialogo.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo parametros, Action<ResultadoDialogo> callback) => callback(new ResultadoDialogo(ResultadoBoton.Cancel)));
            A.CallTo(() => dialogo.ShowConfirmationAnswer(AnulacionCuandoNoDeba.TITULO, A<string>._)).Returns(contestaSi);
            A.CallTo(() => servicio.crearRapport(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult("Guardado"));
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(A<SeguimientoClienteDTO>._)).Returns(Task.FromResult<List<OtroContactoDejarDeVisitar>>(null));
            A.CallTo(() => servicio.PedirAnulacionCuandoNoDeba(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new RespuestaAnulacionPendiente { Id = 7, Mensaje = "Se anulará sola." }));
            return new RapportViewModel(A.Fake<IConfiguracion>(), servicio, dialogo, new WeakReferenceMessenger())
            {
                rapport = new SeguimientoClienteDTO { Usuario = "laura", Empresa = "1", Cliente = "10001", Contacto = "0", Comentarios = "pasar a nulo" },
                ClienteCompleto = new ControlesUsuario.Models.ClienteDTO { cliente = "10001", contacto = "0", estado = 9 },
                QuitarDeMiListado = true
            };
        }

        private void NoSePuedeAnular(string contacto)
        {
            A.CallTo(() => servicio.QuitarDeMiListado(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._, A<string>._))
                .Throws(new ClienteNoAnulableException("Tiene deuda.", contacto));
        }

        [TestMethod]
        public void ConDeuda_DiceSi_SePideParaElContactoDelRapport_YSeDesmarca()
        {
            RapportViewModel vm = ViewModel(contestaSi: true);
            NoSePuedeAnular(null);

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowConfirmationAnswer(AnulacionCuandoNoDeba.TITULO, AnulacionCuandoNoDeba.TextoPregunta("Tiene deuda."))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.PedirAnulacionCuandoNoDeba(vm.rapport, "0", null, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogo.ShowNotification("Rapport", A<string>.That.Matches(t => t.StartsWith("Guardado") && t.EndsWith("Se anulará sola.")))).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogo.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.QuitarDeMiListado);
        }

        [TestMethod]
        public void ConDeuda_DiceNo_NoSePide_YSigueMarcado()
        {
            RapportViewModel vm = ViewModel(contestaSi: false);
            NoSePuedeAnular(null);

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.PedirAnulacionCuandoNoDeba(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogo.ShowNotification("Rapport", A<string>.That.Contains("no se ha quitado de su listado: Tiene deuda."))).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.QuitarDeMiListado);
        }

        [TestMethod]
        public void SiPedirlaFalla_SeDice()
        {
            RapportViewModel vm = ViewModel(contestaSi: true);
            NoSePuedeAnular(null);
            A.CallTo(() => servicio.PedirAnulacionCuandoNoDeba(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._)).Throws(new Exception("No tiene permiso."));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowError(A<string>.That.Matches(t => t.StartsWith("El rapport se ha guardado, pero") && t.EndsWith("No tiene permiso.")))).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.QuitarDeMiListado);
        }

        [TestMethod]
        public void ConOtrosContactos_SePideParaElQueDiceLaApi_YSeDiceQueLosDemasSiguen()
        {
            RapportViewModel vm = ViewModel(contestaSi: true);
            A.CallTo(() => dialogo.ShowConfirmationAnswer(RapportViewModel.TITULO_OTROS_CONTACTOS, A<string>._, true)).Returns(true);
            A.CallTo(() => servicio.LeerOtrosContactosDejarDeVisitar(A<SeguimientoClienteDTO>._))
                .Returns(Task.FromResult(new List<OtroContactoDejarDeVisitar> { new OtroContactoDejarDeVisitar { Contacto = "2" } }));
            A.CallTo(() => servicio.QuitarDeMiListadoConOtrosContactos(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._, A<string>._, A<List<string>>._))
                .Throws(new ClienteNoAnulableException("Tiene deuda.", "2"));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => servicio.PedirAnulacionCuandoNoDeba(vm.rapport, "2", null, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogo.ShowNotification("Rapport", A<string>.That.Contains("Solo se ha pedido para el contacto 2"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void OtroError_ComoSiempre()
        {
            RapportViewModel vm = ViewModel(contestaSi: true);
            A.CallTo(() => servicio.QuitarDeMiListado(A<SeguimientoClienteDTO>._, A<string>._, A<string>._, A<string>._, A<string>._)).Throws(new Exception("otra cosa"));

            vm.cmdGuardarCambios.Execute(null);

            A.CallTo(() => dialogo.ShowConfirmationAnswer(AnulacionCuandoNoDeba.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogo.ShowError("otra cosa")).MustHaveHappenedOnceExactly();
        }

        private static (RapportService, ApiFalsa) Servicio(Func<HttpRequestMessage, (HttpStatusCode, string)> contestar)
        {
            var api = new ApiFalsa { Contestar = contestar };
            var fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api, false) { BaseAddress = new Uri("http://localhost/api/") });
            return (new RapportService(A.Fake<IConfiguracion>(), null, A.Fake<IServicioAutenticacion>(), fabrica), api);
        }

        [TestMethod]
        public async Task Servicio_ElRechazoQueLoOfrece_LlegaConSuMensajeYSuContacto_YSePideConElPost()
        {
            var (rapports, api) = Servicio(p => p.Method == HttpMethod.Put ? (HttpStatusCode.BadRequest, RECHAZO) : (HttpStatusCode.OK, "{\"Id\":7,\"Mensaje\":\"Se anulará sola.\"}"));
            var rapport = new SeguimientoClienteDTO { Empresa = "1  ", Cliente = "10001 ", Contacto = "0" };

            var error = await Assert.ThrowsExceptionAsync<ClienteNoAnulableException>(() => rapports.QuitarDeMiListado(rapport, "JE", "", null, null));
            Assert.AreEqual("El cliente 10001 tiene pendientes en el extracto.", error.Message);
            Assert.AreEqual("2", error.Contacto);

            Assert.AreEqual("Se anulará sola.", (await rapports.PedirAnulacionCuandoNoDeba(rapport, error.Contacto, "Duplicado", "otra ficha")).Mensaje);
            Assert.AreEqual("POST /api/Clientes/1/10001/AnulacionPendiente", api.Peticiones[1].Peticion);
            JObject cuerpo = JObject.Parse(api.Peticiones[1].Cuerpo);
            Assert.AreEqual("2", (string)cuerpo["Contacto"]);
            Assert.AreEqual("Duplicado", (string)cuerpo["Motivo"]);
            Assert.AreEqual("otra ficha", (string)cuerpo["Comentario"]);
        }

        [TestMethod]
        public async Task Servicio_ApiAnterior_ElErrorDeSiempre()
        {
            var (rapports, _) = Servicio(p => (HttpStatusCode.BadRequest, "{\"Message\":\"El cliente 10001 tiene pendientes en el extracto.\"}"));

            var error = await Assert.ThrowsExceptionAsync<Exception>(() => rapports.QuitarDeMiListado(new SeguimientoClienteDTO { Empresa = "1", Cliente = "10001", Contacto = "0" }, "JE", "", null, null));

            Assert.AreEqual("Se ha producido un error al quitar el cliente del listado", error.Message);
        }

        [TestMethod]
        public void SeOfrece_SoloConElCodigoYElDetalle()
        {
            Assert.IsTrue(AnulacionCuandoNoDeba.SeOfrece(HttpStatusCode.BadRequest, RECHAZO));
            Assert.IsFalse(AnulacionCuandoNoDeba.SeOfrece(HttpStatusCode.Conflict, RECHAZO));
            Assert.IsFalse(AnulacionCuandoNoDeba.SeOfrece(HttpStatusCode.BadRequest, RECHAZO.Replace("true", "false")));
            Assert.IsFalse(AnulacionCuandoNoDeba.SeOfrece(HttpStatusCode.BadRequest, "\"un texto\""));
            Assert.IsFalse(AnulacionCuandoNoDeba.SeOfrece(HttpStatusCode.BadRequest, null));
            Assert.IsNull(AnulacionCuandoNoDeba.Contacto("no es json"));
        }
    }
}

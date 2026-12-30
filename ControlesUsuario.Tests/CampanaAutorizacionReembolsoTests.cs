using ControlesUsuario.Dialogs;
using ControlesUsuario.Notificaciones;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Nesto#591 (NestoAPI#773): el repartidor pide entregar un reembolso sin cobrar; Administración o Dirección lo autoriza o lo deniega
    /// desde la campana (POST api/RepartoPropio/Autorizaciones/{id}/Responder).
    /// </summary>
    [TestClass]
    public class CampanaAutorizacionReembolsoTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 10, 31, 10, 0, 0);

        private IBuzonNotificacionesService buzon;
        private CampanaNotificacionesViewModel vm;

        [TestInitialize]
        public void Setup()
        {
            buzon = A.Fake<IBuzonNotificacionesService>();
            vm = new CampanaNotificacionesViewModel(buzon, A.Fake<IServicioDialogos>(), null, null, () => Ahora, new Random(1));
        }

        private static NotificacionBuzonItem Aviso(string tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, string id = "12", bool leida = false)
            => new NotificacionBuzonItem(new NotificacionBuzon
            {
                Id = 7,
                Titulo = "Autorización: entregar sin cobrar 45,30 € (envío 251300)",
                Cuerpo = "Miguel pide entregar sin cobrar…",
                Leida = leida,
                FechaCreacion = Ahora,
                Datos = new Dictionary<string, string> { { "tipo", tipo }, { "autorizacionId", id }, { "envio", "251300" } }
            }, Ahora);

        [TestMethod]
        public void SoloLaPeticionDeAutorizacion_LlevaLosBotones()
        {
            Assert.IsTrue(Aviso().MostrarBotonesAutorizacionReembolso);
            Assert.IsFalse(Aviso(NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_TELEFONICA).MostrarBotonesAutorizacionReembolso, "La telefónica es solo aviso");
            Assert.IsFalse(Aviso(id: null).MostrarBotonesAutorizacionReembolso);
            Assert.IsFalse(Aviso().MostrarBotonesAvisoFicha);
        }

        [TestMethod]
        public async Task Autorizar_LlamaALaApi_CierraElAviso_YLoDaPorLeido()
        {
            NotificacionBuzonItem item = Aviso();
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).Returns(Task.FromResult("Autorizada"));

            await vm.AutorizarReembolsoCommand.ExecuteAsync(item);

            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => buzon.MarcarLeida(7)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(item.AvisoCerrado);
            Assert.IsFalse(item.MostrarBotonesAutorizacionReembolso);
            StringAssert.Contains(vm.Mensaje, "Autorizado");
        }

        [TestMethod]
        public async Task Denegar_MandaFalse()
        {
            NotificacionBuzonItem item = Aviso(leida: true);

            await vm.DenegarReembolsoCommand.ExecuteAsync(item);

            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, false, null)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(vm.Mensaje, "Reembolso no cobrado");
        }

        [TestMethod]
        public async Task YaContestadaPorOtro_EnseñaElMotivo_YCierra_SinPermiso_SigueAbierta()
        {
            NotificacionBuzonItem contestada = Aviso();
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null))
                .Throws(new InvalidOperationException("Esta autorización ya está contestada (denegada por Laura)."));

            await vm.AutorizarReembolsoCommand.ExecuteAsync(contestada);

            Assert.IsTrue(contestada.AvisoCerrado);
            StringAssert.Contains(vm.Mensaje, "Laura");

            NotificacionBuzonItem sinPermiso = Aviso(id: "13");
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(13, true, null))
                .Throws(new InvalidOperationException("Solo Administración o Dirección pueden autorizar que un reembolso se quede sin cobrar."));

            await vm.AutorizarReembolsoCommand.ExecuteAsync(sinPermiso);

            Assert.IsFalse(sinPermiso.AvisoCerrado);
            A.CallTo(() => buzon.MarcarLeida(A<int>._)).MustHaveHappenedOnceExactly();
        }

        // ---- 30/12/26, envío 252868: contestada en la ventana roja, la campana seguía enseñando los botones

        private sealed class AvisosFalsos : IAvisosEnTiempoReal, IAvisosUrgentesTiempoReal
        {
#pragma warning disable CS0067 // solo hace falta «notificacionResuelta»
            public event EventHandler HayNotificacionesNuevas;
            public event EventHandler HayNotificacionUrgente;
            public event EventHandler EstadoCambiado;
#pragma warning restore CS0067
            public event EventHandler<NotificacionResuelta> NotificacionResuelta;
            public EstadoConexionTiempoReal Estado => EstadoConexionTiempoReal.Desactivado;
            public void Resolver(NotificacionResuelta resuelta) => NotificacionResuelta?.Invoke(this, resuelta);
        }

        private static NotificacionBuzon Pregunta(int id = 7, string tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, string accion = null)
            => new NotificacionBuzon
            {
                Id = id,
                Titulo = "SIN RESPUESTA: Autorización: entregar sin cobrar 38,15 € (envío 252868)",
                FechaCreacion = Ahora,
                Datos = new Dictionary<string, string> { { "tipo", tipo }, { "autorizacionId", "12" }, { "id", "12" }, { "referencia", "12" }, { "accion", accion ?? "" } }
            };

        private void EnElBuzon(params NotificacionBuzon[] notificaciones)
            => A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).ReturnsLazily(() => Task.FromResult(new List<NotificacionBuzon>(notificaciones)));

        private static EstadoSolicitudNotificacion Contestada(string resultado = "Autorizada", string quien = "Carlos")
            => new EstadoSolicitudNotificacion { Resuelta = true, Resultado = resultado, Respondio = quien, Fecha = Ahora.Date.AddHours(10).AddMinutes(59) };

        [TestMethod]
        public async Task AlAbrirLaCampana_LaYaContestada_NoEnseñaBotones_SinoElResultado_YNoSeVuelveAPreguntar()
        {
            EnElBuzon(Pregunta(7), Pregunta(8));
            A.CallTo(() => buzon.LeerEstadoSolicitud(A<NotificacionBuzon>._)).Returns(Task.FromResult(Contestada()));

            await vm.CargarPanel();
            await vm.CargarPanel(); // antes, al volver a abrir salían otra vez los botones

            Assert.AreEqual(2, vm.Notificaciones.Count, "La primera y la escalada a Dirección");
            foreach (NotificacionBuzonItem item in vm.Notificaciones)
            {
                Assert.IsFalse(item.MostrarBotonesAutorizacionReembolso);
                Assert.AreEqual("Autorizada por Carlos a las 10:59", item.Resolucion);
            }
            A.CallTo(() => buzon.LeerEstadoSolicitud(A<NotificacionBuzon>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task AlAbrirLaCampana_HastaSaberloNoHayBotones_YSiSiguePendienteONoSeSabe_Salen()
        {
            var respuesta = new TaskCompletionSource<EstadoSolicitudNotificacion>();
            EnElBuzon(Pregunta());
            A.CallTo(() => buzon.LeerEstadoSolicitud(A<NotificacionBuzon>._)).Returns(respuesta.Task);

            Task carga = vm.CargarPanel();
            NotificacionBuzonItem item = vm.Notificaciones[0];
            Assert.IsTrue(item.Comprobando);
            Assert.IsFalse(item.MostrarBotonesAutorizacionReembolso);

            respuesta.SetResult(new EstadoSolicitudNotificacion());
            await carga;
            Assert.IsFalse(item.Comprobando);
            Assert.IsTrue(item.MostrarBotonesAutorizacionReembolso);
            Assert.IsFalse(item.HayResolucion);

            A.CallTo(() => buzon.LeerEstadoSolicitud(A<NotificacionBuzon>._)).Throws(new InvalidOperationException("Sin red"));
            await vm.CargarPanel();
            Assert.IsTrue(vm.Notificaciones[0].MostrarBotonesAutorizacionReembolso);
        }

        [TestMethod]
        public async Task ConLaCampanaAbierta_SeContestaEnLaVentanaRoja_YSuEntradaCambia()
        {
            var avisos = new AvisosFalsos();
            vm = new CampanaNotificacionesViewModel(buzon, A.Fake<IServicioDialogos>(), avisos, null, () => Ahora, new Random(1));
            NotificacionBuzon otra = Pregunta(9);
            otra.Datos["referencia"] = otra.Datos["autorizacionId"] = "13";
            EnElBuzon(Pregunta(7), otra);
            await vm.CargarPanel();

            avisos.Resolver(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, Referencia = "12", Respondio = "Laura", Resultado = "Denegada" });

            NotificacionBuzonItem contestada = vm.Notificaciones.Single(n => n.Id == 7);
            Assert.IsFalse(contestada.MostrarBotonesAutorizacionReembolso);
            Assert.AreEqual("Denegada por Laura a las 10:00", contestada.Resolucion);
            Assert.IsTrue(vm.Notificaciones.Single(n => n.Id == 9).MostrarBotonesAutorizacionReembolso, "Es otra autorización");
        }

        [TestMethod]
        public async Task PulsarSobreUnaYaContestada_DiceQuienYCuando_YLaEntradaSeActualiza()
        {
            NotificacionBuzonItem item = Aviso();
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).Throws(new InvalidOperationException("409"));
            A.CallTo(() => buzon.LeerEstadoSolicitud(item.Notificacion)).Returns(Task.FromResult(Contestada()));

            await vm.AutorizarReembolsoCommand.ExecuteAsync(item);

            Assert.AreEqual("Ya la autorizó Carlos a las 10:59.", vm.Mensaje);
            Assert.AreEqual("Autorizada por Carlos a las 10:59", item.Resolucion);
            Assert.IsFalse(item.MostrarBotonesAutorizacionReembolso);
            Assert.IsTrue(item.Leida);
        }

        [TestMethod]
        public async Task LasPreguntasSinBotones_TambienEnseñanElResultado_YLasRespuestasNo()
        {
            EnElBuzon(Pregunta(1, NotificacionBuzon.TIPO_AUTORIZACION_PEDIDO_PEDIDA), Pregunta(2, NotificacionBuzon.TIPO_AMPLIACION_PEDIDO, "pregunta"),
                Pregunta(3, NotificacionBuzon.TIPO_AMPLIACION_PEDIDO, "respuesta"));
            A.CallTo(() => buzon.LeerEstadoSolicitud(A<NotificacionBuzon>._))
                .ReturnsLazily((NotificacionBuzon n) => Task.FromResult(Contestada(n.Id == 1 ? "Denegada" : "Entra", "Alfredo")));

            await vm.CargarPanel();

            string De(int id) => vm.Notificaciones.Single(n => n.Id == id).Resolucion;
            Assert.AreEqual("Denegada por Alfredo a las 10:59", De(1));
            Assert.AreEqual("Contestada por Alfredo a las 10:59: entra en el envío de hoy", De(2));
            Assert.IsNull(De(3));
        }
    }
}

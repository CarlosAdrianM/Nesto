using ControlesUsuario.Dialogs;
using ControlesUsuario.Notificaciones;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Nesto#477: campana de la cinta con el buzón de notificaciones (contador, panel, marcar, borrar y el
    /// salto a Novedades cuando el asistente contesta un comentario).
    /// </summary>
    [TestClass]
    public class CampanaNotificacionesViewModelTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 9, 24, 12, 0, 0);

        private IBuzonNotificacionesService buzon;
        private IServicioDialogos dialogos;
        private IAbridorNovedades abridorNovedades;
        private IServicioNavegacion navegacion;
        private IAbridorPedidos abridorPedidos;
        private CampanaNotificacionesViewModel vm;

        [TestInitialize]
        public void Setup()
        {
            buzon = A.Fake<IBuzonNotificacionesService>();
            dialogos = A.Fake<IServicioDialogos>();
            abridorNovedades = A.Fake<IAbridorNovedades>();
            navegacion = A.Fake<IServicioNavegacion>();
            abridorPedidos = A.Fake<IAbridorPedidos>();
            avisos = new AvisosFalsos();
            reloj = Ahora;
            A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).Returns(Task.FromResult(new List<NotificacionBuzon>()));
            vm = new CampanaNotificacionesViewModel(buzon, dialogos, avisos, abridorNovedades, () => reloj, new Random(1), navegacion, abridorPedidos);
        }

        private AvisosFalsos avisos;
        private DateTime reloj;

        private sealed class AvisosFalsos : IAvisosEnTiempoReal
        {
            public event EventHandler HayNotificacionesNuevas;
            public EstadoConexionTiempoReal Estado => EstadoConexionTiempoReal.Desactivado;
            public event EventHandler EstadoCambiado { add { } remove { } }
            public void Avisar() => HayNotificacionesNuevas?.Invoke(this, EventArgs.Empty);
        }

        // ---- Disparadores del refresco (sin sondeo cada poco: no cargar el servidor) ----

        [TestMethod]
        public void AvisoDeNotificacionesNuevas_RefrescaElContador()
        {
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(1));

            avisos.Avisar();

            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.NoLeidas);
        }

        [TestMethod]
        public async Task AlActivarseLaVentana_LaPrimeraVez_Refresca()
        {
            await vm.AlActivarseLaVentana();

            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task AlActivarseLaVentana_ComoMuchoUnRefrescoCada5Minutos()
        {
            await vm.AlActivarseLaVentana();
            reloj = Ahora.AddMinutes(4).AddSeconds(59);
            await vm.AlActivarseLaVentana();
            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedOnceExactly();

            reloj = Ahora.AddMinutes(5);
            await vm.AlActivarseLaVentana();

            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task AlActivarseLaVentana_ElMinimoSeCuentaDesdeElUltimoRefrescoPorFoco()
        {
            await vm.AlActivarseLaVentana();
            reloj = Ahora.AddMinutes(6);
            await vm.AlActivarseLaVentana();
            reloj = Ahora.AddMinutes(9);
            await vm.AlActivarseLaVentana();

            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public void PrimerSondeo_Entre30Y35Minutos()
        {
            var azar = new Random(7);
            for (int i = 0; i < 200; i++)
            {
                TimeSpan primero = CampanaNotificacionesViewModel.PrimerSondeo(azar);
                Assert.IsTrue(primero >= TimeSpan.FromMinutes(30) && primero <= TimeSpan.FromMinutes(35), primero.ToString());
            }
            Assert.AreEqual(TimeSpan.FromMinutes(30), CampanaNotificacionesViewModel.INTERVALO_SONDEO);
        }

        private static NotificacionBuzon Respuesta(int id, bool leida = false)
            => new NotificacionBuzon
            {
                Id = id,
                Titulo = "Te han contestado en Novedades",
                Cuerpo = "Claude (asistente IA): ya está",
                FechaCreacion = Ahora.AddMinutes(-5),
                Leida = leida,
                Datos = new Dictionary<string, string> { ["tipo"] = "NovedadComentario", ["novedadId"] = "338", ["comentarioId"] = "77" }
            };

        private static NotificacionBuzon NuevaVersion(int id, bool leida = false)
            => new NotificacionBuzon
            {
                Id = id,
                Titulo = "Nesto 1.10.32.0 ya está publicado",
                Cuerpo = "Cuando os venga bien, cerrad Nesto y volved a abrirlo para actualizar a la versión 1.10.32.0. En Novedades tenéis lo que trae.",
                FechaCreacion = Ahora.AddMinutes(-5),
                Leida = leida,
                // Lo que manda NestoAPI en POST api/Notificaciones/NuevaVersionNesto
                Datos = new Dictionary<string, string> { ["tipo"] = "NuevaVersionNesto", ["version"] = "1.10.32.0" }
            };

        private static NotificacionBuzon Otra(int id, bool leida = false)
            => new NotificacionBuzon { Id = id, Titulo = "Aviso", Cuerpo = "Un texto largo", FechaCreacion = Ahora.AddDays(-3), Leida = leida };

        private async Task CargarCon(params NotificacionBuzon[] notificaciones)
        {
            A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).Returns(Task.FromResult(notificaciones.ToList()));
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(notificaciones.Count(n => !n.Leida)));
            await vm.CargarPanel();
        }

        // ---- Contador ----

        [TestMethod]
        public async Task RefrescarContador_PintaLasNoLeidas()
        {
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(3));

            await vm.RefrescarContador();

            Assert.AreEqual(3, vm.NoLeidas);
            Assert.IsTrue(vm.HayNoLeidas);
            Assert.AreEqual("3", vm.TextoNoLeidas);
        }

        [TestMethod]
        public async Task RefrescarContador_ConCero_ElGloboSeOculta()
        {
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(0));

            await vm.RefrescarContador();

            Assert.IsFalse(vm.HayNoLeidas);
        }

        [TestMethod]
        public async Task RefrescarContador_ConMasDe99_Pinta99Mas()
        {
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(150));

            await vm.RefrescarContador();

            Assert.AreEqual("99+", vm.TextoNoLeidas);
        }

        [TestMethod]
        public async Task RefrescarContador_SiFallaLaRed_EsSilenciosoYConservaElQueHabia()
        {
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(2));
            await vm.RefrescarContador();
            A.CallTo(() => buzon.ContarNoLeidas()).Throws(new HttpRequestException("sin red"));

            await vm.RefrescarContador();

            Assert.AreEqual(2, vm.NoLeidas);
            Assert.IsFalse(vm.HayMensaje, "Un fallo del refresco no se enseña");
        }

        // ---- Panel ----

        [TestMethod]
        public async Task AbrirElPanel_CargaLaListaYRefrescaElContador()
        {
            A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).Returns(Task.FromResult(new List<NotificacionBuzon> { Otra(1), Respuesta(2) }));
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(2));

            vm.PanelAbierto = true;

            Assert.AreEqual(2, vm.Notificaciones.Count);
            Assert.AreEqual(2, vm.Notificaciones[0].Id, "La más reciente, arriba");
            Assert.AreEqual("hace 5 min", vm.Notificaciones[0].FechaRelativa);
            Assert.AreEqual(2, vm.NoLeidas);
            A.CallTo(() => buzon.LeerBuzon(false, 1, CampanaNotificacionesViewModel.TAMANO_PANEL)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CerrarElPanel_RefrescaElContador()
        {
            vm.PanelAbierto = true;
            Fake.ClearRecordedCalls(buzon);

            vm.PanelAbierto = false;

            A.CallTo(() => buzon.ContarNoLeidas()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CargarPanel_SinNotificaciones_LoDice()
        {
            await CargarCon();

            Assert.AreEqual("No tienes notificaciones.", vm.Mensaje);
        }

        [TestMethod]
        public async Task CargarPanel_SiFalla_EnseñaElMotivo()
        {
            A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).Throws(new InvalidOperationException("No se pudo leer las notificaciones (error 500)."));

            await vm.CargarPanel();

            Assert.AreEqual("No se pudo leer las notificaciones (error 500).", vm.Mensaje);
        }

        // ---- Pulsar una notificación ----

        [TestMethod]
        public async Task PulsarRespuestaDeNovedades_LaMarcaLeidaYAbreNovedadesEnElComentario()
        {
            await CargarCon(Respuesta(7));
            vm.PanelAbierto = true;
            A.CallTo(() => buzon.ContarNoLeidas()).Returns(Task.FromResult(0));
            ParametrosDialogo parametros = null;
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo p, Action<ResultadoDialogo> cb) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(7)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Notificaciones[0].Leida);
            Assert.AreEqual(0, vm.NoLeidas);
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => dialogos.ShowDialog("NovedadesDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(338, parametros.GetValue<int>(NovedadesDialogViewModel.PARAMETRO_NOVEDAD_ID));
            Assert.AreEqual(77, parametros.GetValue<int>(NovedadesDialogViewModel.PARAMETRO_COMENTARIO_ID));
        }

        [TestMethod]
        public async Task PulsarUnaYaLeida_NoLaVuelveAMarcar()
        {
            await CargarCon(Respuesta(7, leida: true));

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(A<int>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowDialog("NovedadesDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PulsarElRecordatorioDeFacturasVerifactu_AbreEsaVentana()
        {
            // NestoAPI#522: la nota diaria a administración lleva a la ventana de facturas pendientes de Verifactu
            await CargarCon(new NotificacionBuzon
            {
                Id = 9,
                Titulo = "Facturas pendientes de Verifactu",
                Cuerpo = "Hay 2 facturas que Verifactu todavía no da por buenas",
                FechaCreacion = Ahora.AddHours(-3),
                Datos = new Dictionary<string, string> { ["tipo"] = "FacturasPendientesVerifactu", ["cantidad"] = "2" }
            });
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(9)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "FacturasPendientesVerifactuView")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarElAvisoDeDiferenciaDeReposicion_AbreLaListaDeDiferencias()
        {
            // Nesto#526 (NestoAPI#634): «38631: enviado 1, leído 0» lleva a la ventana de diferencias de reposición
            await CargarCon(new NotificacionBuzon
            {
                Id = 11,
                Titulo = "Reposición 80915 recibida con diferencias",
                Cuerpo = "38631: enviado 1, leído 0, diferencia -1",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "RecepcionReposicion", ["vista"] = "DiferenciasReposicion" }
            });
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(11)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "DiferenciasReposicionView")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public async Task PulsarUnAvisoDelClubOroPlatino_AbreLaVentanaDelClub()
        {
            // NestoAPI#918: los avisos del club (ReglaAvisosClub) traen Datos["vista"] = "ClubOroPlatino"
            await CargarCon(new NotificacionBuzon
            {
                Id = 12,
                Titulo = "Club Oro y Platino: 3 propuestas nuevas",
                Cuerpo = "Propuesta 15: entrar en Platino",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "ClubPropuestas", ["vista"] = "ClubOroPlatino" }
            });
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(12)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "ClubOroPlatinoView")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PulsarUnAvisoDeRecepcionSinVista_SoloSeDespliega()
        {
            // Los avisos de recepción anteriores a NestoAPI#634 no traen «vista»: se leen enteros, como siempre
            await CargarCon(new NotificacionBuzon
            {
                Id = 12,
                Titulo = "Reposición 80906 recibida con diferencias",
                Cuerpo = "39001: enviado 6, leído 7, diferencia 1",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "RecepcionReposicion" }
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsTrue(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public async Task PulsarElAvisoDePropuestasDeStock_AbreEsaVentana()
        {
            // Nesto#529 (NestoAPI#631): el aviso a Compras de propuestas de stock nuevas lleva a la ventana de propuestas
            await CargarCon(new NotificacionBuzon
            {
                Id = 12,
                Titulo = "Propuestas de stock de octubre 2026",
                Cuerpo = "Hay 120 propuestas pendientes de decidir",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "PropuestasStock" }
            });
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(12)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "PropuestasStockView")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public async Task PulsarElAvisoDePromesaEnRiesgo_AbreLaPantallaDePedidosConLaFechaEnRiesgo_EnEsePedido()
        {
            // Nesto#546 (NestoAPI#693): el aviso trae el pedido, pero no abre el pedido suelto: abre la lista con ese pedido elegido
            await CargarCon(new NotificacionBuzon
            {
                Id = 13,
                Titulo = "El pedido 928908 se queda sin fecha",
                Cuerpo = "El pedido 928908 del cliente 40353 tenía la entrega a la agencia prometida para el 22/10/2026 y ahora se queda sin fecha.",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "PromesaEnRiesgo", ["empresa"] = "1", ["pedido"] = "928908", ["cliente"] = "40353" }
            });
            vm.PanelAbierto = true;
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "PedidosPromesaRiesgoView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(13)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "PedidosPromesaRiesgoView", A<ParametrosNavegacion>._)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(parametros);
            Assert.AreEqual(928908, parametros.GetValue<int>("pedido"));
            Assert.AreEqual("1", parametros.GetValue<string>("empresa"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        private async Task PulsarAutorizacionPedido(Dictionary<string, string> datos)
        {
            await CargarCon(new NotificacionBuzon { Id = 31, Titulo = "Autorización de pedido", Cuerpo = "…", FechaCreacion = Ahora.AddMinutes(-2), Datos = datos });
            vm.PanelAbierto = true;
            await vm.AbrirNotificacion(vm.Notificaciones[0]);
        }

        [TestMethod]
        public async Task PulsarAutorizacionPedidoPedida_AbreLaVentanaDeAutorizacionesEnEsaSolicitud()
        {
            // Novedades 1258
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AutorizacionesPedidoView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await PulsarAutorizacionPedido(new Dictionary<string, string> { ["tipo"] = "AutorizacionPedidoPedida", ["id"] = "7" });

            Assert.IsFalse(vm.PanelAbierto);
            Assert.AreEqual(7, parametros.GetValue<int>("id"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarAutorizacionPedidoAutorizada_OfreceAbrirElPedidoCreado()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains("931200"))).Returns(true);

            await PulsarAutorizacionPedido(new Dictionary<string, string> { ["tipo"] = "AutorizacionPedidoResuelta", ["id"] = "7", ["estado"] = "Autorizada", ["pedido"] = "931200" });

            A.CallTo(() => abridorPedidos.Abrir("1", 931200)).MustHaveHappenedOnceExactly();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, "AutorizacionesPedidoView", A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarAutorizacionPedidoAutorizada_SiNoQuiereAbrirlo_AbreLaVentana()
        {
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            await PulsarAutorizacionPedido(new Dictionary<string, string> { ["tipo"] = "AutorizacionPedidoResuelta", ["id"] = "7", ["estado"] = "Autorizada", ["pedido"] = "931200" });

            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AutorizacionesPedidoView", A<ParametrosNavegacion>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PulsarAutorizacionPedidoDenegada_AbreLaVentanaQueEnsenaElMotivo_SinPreguntar()
        {
            await PulsarAutorizacionPedido(new Dictionary<string, string> { ["tipo"] = "AutorizacionPedidoResuelta", ["id"] = "8", ["estado"] = "Denegada" });

            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AutorizacionesPedidoView", A<ParametrosNavegacion>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PulsarAutorizacionPedidoCerrada_ConElPedidoCreado_AbreEsePedidoSinPreguntar()
        {
            // Nesto#657 (01/12/26): la ha autorizado OTRO y la API manda el pedido creado (AutorizacionesPedido.CerradaParaLosDemas)
            await PulsarAutorizacionPedido(new Dictionary<string, string>
            {
                ["tipo"] = "AutorizacionPedidoCerrada", ["id"] = "7", ["estado"] = "Autorizada", ["empresa"] = "3", ["pedido"] = "931200"
            });

            Assert.IsFalse(vm.PanelAbierto);
            A.CallTo(() => abridorPedidos.Abrir("3", 931200)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
        }

        [DataTestMethod]
        [DataRow("Denegada")]
        [DataRow("Anulada")]
        public async Task PulsarAutorizacionPedidoCerrada_SinPedido_AbreLaVentanaDeAutorizacionesEnEsaSolicitud(string estado)
        {
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "AutorizacionesPedidoView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await PulsarAutorizacionPedido(new Dictionary<string, string> { ["tipo"] = "AutorizacionPedidoCerrada", ["id"] = "8", ["estado"] = estado, ["empresa"] = "1" });

            Assert.IsFalse(vm.PanelAbierto);
            Assert.AreEqual(8, parametros.GetValue<int>("id"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada, "No se queda solo desplegada, como un tipo desconocido");
        }

        [TestMethod]
        public async Task PulsarLaConsultaDeReembolso_AbreElDialogoParaContestar_EnEsePedido()
        {
            // Nesto#568 (NestoAPI#734): Administración contesta en el diálogo, no se abre el pedido suelto
            await CargarCon(new NotificacionBuzon
            {
                Id = 21,
                Titulo = "Pedido 929300: ¿sale con o sin reembolso?",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "ConsultaReembolso", ["accion"] = "consulta", ["consulta"] = "3", ["empresa"] = "1", ["pedido"] = "929300", ["cliente"] = "40026" }
            });
            vm.PanelAbierto = true;
            ParametrosDialogo parametros = null;
            A.CallTo(() => dialogos.ShowDialog("ConsultaReembolsoDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string _, ParametrosDialogo p, Action<ResultadoDialogo> _) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            Assert.IsFalse(vm.PanelAbierto);
            Assert.IsNotNull(parametros);
            Assert.AreEqual(929300, parametros.GetValue<int>("pedido"));
            Assert.AreEqual("1", parametros.GetValue<string>("empresa"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarLaRespuestaDeLaConsultaDeReembolso_AbreElPedido()
        {
            await CargarCon(new NotificacionBuzon
            {
                Id = 22,
                Titulo = "Pedido 929300: sale con reembolso",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "ConsultaReembolso", ["accion"] = "respuesta", ["empresa"] = "1", ["pedido"] = "929300", ["conReembolso"] = "true" }
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => abridorPedidos.Abrir("1", 929300)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowDialog("ConsultaReembolsoDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
        }

        [DataTestMethod]
        [DataRow(NotificacionBuzon.TIPO_PICKING_CON_FALTAS, "true")]
        [DataRow(NotificacionBuzon.TIPO_PICKING_CON_FALTAS, null)]
        [DataRow(NotificacionBuzon.TIPO_PEDIDO_RETENIDO_POR_FALTA_ESPERAR, null)]
        public async Task PulsarUnAvisoDeRetencionPorFalta_AbreElPedido(string tipo, string retenido)
        {
            // NestoAPI#858: el picking con faltas (retenido o no) y el plazo vencido abren el pedido, donde sale la banda para decidir
            var datos = new Dictionary<string, string> { ["tipo"] = tipo, ["empresa"] = "1", ["pedido"] = "930500" };
            if (retenido != null)
            {
                datos["retenido"] = retenido;
                datos["plazo"] = "2026-11-12T12:30:00";
            }
            await CargarCon(new NotificacionBuzon
            {
                Id = 23,
                Titulo = "Pedido 930500 retenido: falta 17404; decida",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = datos
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => abridorPedidos.Abrir("1", 930500)).MustHaveHappenedOnceExactly();
        }

        [DataTestMethod]
        [DataRow("PagoAPlazosAprobado", "Aprobado")]
        [DataRow("PagoAPlazosRechazado", "Rechazado")]
        [DataRow("PagoAPlazosPlazoCerca", "Aprobado")]
        [DataRow("PagoAPlazosPerdido", "Cancelado")]
        public async Task PulsarUnAvisoDelPagoAPlazos_AbreElPedido_YNadaMas(string tipo, string estado)
        {
            // Nesto#640 (NestoAPI#864): los cuatro avisos del pago a plazos traen Datos["pedido"] y Datos["empresa"], así que abren
            // el pedido por el salto genérico (cualquier aviso que hable de un pedido), sin código propio. En el pedido se ve el
            // estado de la solicitud. Ni «cliente» ni «importe» ni «idSolicitud» lo desvían a otra pantalla.
            await CargarCon(new NotificacionBuzon
            {
                Id = 24,
                Titulo = "Pedido 930500: pago a plazos",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string>
                {
                    ["tipo"] = tipo, ["empresa"] = "3", ["pedido"] = "930500", ["idSolicitud"] = "7", ["cliente"] = "9238",
                    ["estado"] = estado, ["proveedor"] = "Prueba", ["importe"] = "250.50", ["fechaLimite"] = "2026-11-28", ["dias"] = "3"
                }
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            Assert.IsFalse(vm.PanelAbierto);
            A.CallTo(() => abridorPedidos.Abrir("3", 930500)).MustHaveHappenedOnceExactly();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
        }

        [DataTestMethod]
        [DataRow("LeadNuevo")]
        [DataRow("LeadSinLlamar")]
        public async Task PulsarUnAvisoDeLead_AbreLaFichaDeEseClienteYContacto(string tipo)
        {
            // Nesto#634 (NestoAPI#623): los avisos de leads abren la ficha del cliente con su empresa, cliente y contacto
            await CargarCon(new NotificacionBuzon
            {
                Id = 31,
                Titulo = "Nuevo lead de Harmonia 09/26",
                Cuerpo = "Nuevo lead de Harmonia 09/26: CENTRO PRUEBA (MADRID), cliente 54321. Llámele hoy.",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = tipo, ["empresa"] = "1", ["cliente"] = "54321", ["contacto"] = "2", ["origen"] = "META-HARMONIA-0926" }
            });
            vm.PanelAbierto = true;
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "CrearClienteView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(31)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ficha");
            Assert.IsNotNull(parametros);
            Assert.AreEqual("1", parametros.GetValue<string>("empresaParameter"));
            Assert.AreEqual("54321", parametros.GetValue<string>("clienteParameter"));
            Assert.AreEqual("2", parametros.GetValue<string>("contactoParameter"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public async Task PulsarUnAvisoDeLeadSinCliente_SoloSeDespliega()
        {
            await CargarCon(new NotificacionBuzon
            {
                Id = 32,
                Titulo = "Nuevo lead",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "LeadNuevo", ["cliente"] = " " }
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
            Assert.IsTrue(vm.Notificaciones[0].Desplegada);
        }

        [DataTestMethod]
        [DataRow("RecogidaSolicitada", false)]
        [DataRow("RecogidaSolicitadaSinRespuesta", false)]
        [DataRow("RecogidaSolicitadaAnulada", true)]
        public async Task PulsarUnAvisoDeRecogidaSolicitada_AbreLaPantallaEnEsaSolicitud(string tipo, bool anulada)
        {
            // Nesto#635 (NestoAPI#855): los avisos de recogidas solicitadas abren «Recogidas solicitadas», no la ficha ni un pedido
            await CargarCon(new NotificacionBuzon
            {
                Id = 41,
                Titulo = "Recogida solicitada",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = tipo, ["id"] = "12", ["empresa"] = "1", ["cliente"] = "15191", ["contacto"] = "0" }
            });
            vm.PanelAbierto = true;
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "RecogidasSolicitadasView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la pantalla");
            Assert.IsNotNull(parametros);
            Assert.AreEqual(12, parametros.GetValue<int>("id"));
            Assert.AreEqual("1", parametros.GetValue<string>("empresa"));
            Assert.AreEqual("15191", parametros.GetValue<string>("cliente"));
            Assert.AreEqual("0", parametros.GetValue<string>("contacto"));
            Assert.AreEqual(anulada, parametros.GetValue<bool>("anulada"));
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "CrearClienteView", A<ParametrosNavegacion>._)).MustNotHaveHappened();
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarUnAvisoDeCompraSeguimientoPorAsignar_AbreLosEnviosPorAsignarEnEseCorreo()
        {
            // Nesto#636 (NestoAPI#857): el correo de seguimiento que la API no ha sabido asignar abre «Envíos de proveedor por asignar»
            await CargarCon(new NotificacionBuzon
            {
                Id = 42,
                Titulo = "Envío de proveedor por asignar",
                FechaCreacion = Ahora.AddHours(-1),
                Datos = new Dictionary<string, string> { ["tipo"] = "CompraSeguimientoPorAsignar", ["correo"] = "1234", ["agencia"] = "UPS", ["codigo"] = "1Z0001" }
            });
            vm.PanelAbierto = true;
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "EnviosProveedorPorAsignarView", A<ParametrosNavegacion>._))
                .Invokes((string _, string _, ParametrosNavegacion p) => parametros = p);

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la pantalla");
            Assert.IsNotNull(parametros);
            Assert.AreEqual(1234, parametros.GetValue<int>("correo"));
            A.CallTo(() => abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ParametrosCompraSeguimientoPorAsignar_SinCorreo_SoloAbre()
        {
            ParametrosNavegacion p = CampanaNotificacionesViewModel.ParametrosCompraSeguimientoPorAsignar(new NotificacionBuzon
            {
                Datos = new Dictionary<string, string> { ["tipo"] = "CompraSeguimientoPorAsignar", ["correo"] = "x" }
            });

            Assert.IsFalse(p.ContainsKey("correo"));
            Assert.AreEqual(0, CampanaNotificacionesViewModel.ParametrosCompraSeguimientoPorAsignar(null).Count);
        }

        [TestMethod]
        public void ParametrosProductoIncompleto_LlevaLaFicha_YSinIdSoloAbre()
        {
            // Nesto#653 (NestoAPI#902): el aviso a Compras abre «Unidades incompletas» con esa ficha
            ParametrosNavegacion p = CampanaNotificacionesViewModel.ParametrosProductoIncompleto(new NotificacionBuzon
            {
                Datos = new Dictionary<string, string> { ["tipo"] = NotificacionBuzon.TIPO_PRODUCTO_INCOMPLETO, ["id"] = "7" }
            });
            Assert.AreEqual(7, p.GetValue<int>(NotificacionBuzon.PARAMETRO_PRODUCTO_INCOMPLETO_ID));

            ParametrosNavegacion sinId = CampanaNotificacionesViewModel.ParametrosProductoIncompleto(new NotificacionBuzon
            {
                Datos = new Dictionary<string, string> { ["tipo"] = NotificacionBuzon.TIPO_PRODUCTO_INCOMPLETO }
            });
            Assert.AreEqual(0, sinId.Count);
            Assert.AreEqual(0, CampanaNotificacionesViewModel.ParametrosProductoIncompleto(null).Count);
        }

        [TestMethod]
        public void ParametrosRecogidaSolicitada_SinEmpresaNiId_PoneLa1YNoInventaElId()
        {
            ParametrosNavegacion p = CampanaNotificacionesViewModel.ParametrosRecogidaSolicitada(new NotificacionBuzon
            {
                Datos = new Dictionary<string, string> { ["tipo"] = "RecogidaSolicitada" }
            });

            Assert.IsFalse(p.ContainsKey("id"));
            Assert.IsFalse(p.ContainsKey("cliente"));
            Assert.AreEqual("1", p.GetValue<string>("empresa"));
            Assert.IsFalse(p.GetValue<bool>("anulada"));
            Assert.AreEqual(0, CampanaNotificacionesViewModel.ParametrosRecogidaSolicitada(null).Count);
        }

        [TestMethod]
        public void ParametrosFichaCliente_SinEmpresaNiContacto_PoneLa1YEl0()
        {
            ParametrosNavegacion p = CampanaNotificacionesViewModel.ParametrosFichaCliente(new NotificacionBuzon
            {
                Datos = new Dictionary<string, string> { ["tipo"] = "LeadSinLlamar", ["cliente"] = " 54321 " }
            });

            Assert.AreEqual("1", p.GetValue<string>("empresaParameter"));
            Assert.AreEqual("54321", p.GetValue<string>("clienteParameter"));
            Assert.AreEqual("0", p.GetValue<string>("contactoParameter"));
            Assert.IsNull(CampanaNotificacionesViewModel.ParametrosFichaCliente(null));
        }

        [TestMethod]
        public void ParametrosPromesaRiesgo_SinPedido_VanVacios_YSinEmpresaLaPonePorDefecto()
        {
            Assert.AreEqual(0, CampanaNotificacionesViewModel.ParametrosPromesaRiesgo(new NotificacionBuzon { Datos = new Dictionary<string, string> { ["tipo"] = "PromesaEnRiesgo" } }).Count);
            Assert.AreEqual(0, CampanaNotificacionesViewModel.ParametrosPromesaRiesgo(null).Count);

            ParametrosNavegacion sinEmpresa = CampanaNotificacionesViewModel.ParametrosPromesaRiesgo(new NotificacionBuzon { Datos = new Dictionary<string, string> { ["pedido"] = "929000" } });

            Assert.AreEqual(929000, sinEmpresa.GetValue<int>("pedido"));
            Assert.AreEqual("1", sinEmpresa.GetValue<string>("empresa"));
        }

        [TestMethod]
        public async Task PulsarUnAvisoConPedido_AbreEsePedido()
        {
            // NestoAPI#555: «El pedido 927075 ha cogido picking» lleva al pedido
            await CargarCon(new NotificacionBuzon
            {
                Id = 11,
                Titulo = "El pedido 927075 ha cogido picking",
                Cuerpo = "Cliente 15191: 121,00 € a cobrar (IVA incluido).",
                FechaCreacion = Ahora.AddMinutes(-5),
                Datos = new Dictionary<string, string> { ["tipo"] = "AvisoPickingConImporte", ["empresa"] = "1", ["pedido"] = "927075" }
            });
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(11)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto);
            A.CallTo(() => abridorPedidos.Abrir("1", 927075)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public async Task PulsarUnAvisoConPedidoSinEmpresa_AbreEnLaEmpresaPorDefecto()
        {
            await CargarCon(new NotificacionBuzon
            {
                Id = 12,
                Titulo = "NIF incorrecto",
                FechaCreacion = Ahora.AddMinutes(-5),
                Datos = new Dictionary<string, string> { ["tipo"] = "Otro", ["pedido"] = "927075" }
            });

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => abridorPedidos.Abrir("1", 927075)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PulsarOtroTipo_SoloLaMarcaLeidaYLaDespliega()
        {
            await CargarCon(Otra(8));

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(8)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Notificaciones[0].Desplegada);
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PulsarAvisoDeVersionNueva_LaMarcaLeidaYAbreNovedadesEnEsaVersion()
        {
            // Nesto#501: antes solo se desplegaba el texto («En Novedades tenéis lo que trae»)
            await CargarCon(NuevaVersion(9));
            vm.PanelAbierto = true;

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            A.CallTo(() => buzon.MarcarLeida(9)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Notificaciones[0].Leida);
            Assert.IsFalse(vm.PanelAbierto, "El panel se cierra antes de abrir la ventana");
            A.CallTo(() => abridorNovedades.Abrir("1.10.32.0")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Notificaciones[0].Desplegada);
        }

        [TestMethod]
        public void BotonNovedades_AbreNovedadesYCierraElPanel()
        {
            // Nesto#501: el botón junto a la campana
            vm.PanelAbierto = true;

            Assert.IsTrue(vm.AbrirNovedadesCommand.CanExecute(null));
            vm.AbrirNovedadesCommand.Execute(null);

            A.CallTo(() => abridorNovedades.Abrir(null)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PanelAbierto);
        }

        [TestMethod]
        public async Task PulsarYFallaElMarcar_SeAbreIgualYSeDice()
        {
            await CargarCon(Respuesta(7));
            A.CallTo(() => buzon.MarcarLeida(7)).Throws(new InvalidOperationException("No se pudo marcar"));

            await vm.AbrirNotificacion(vm.Notificaciones[0]);

            Assert.IsFalse(vm.Notificaciones[0].Leida);
            Assert.AreEqual(1, vm.NoLeidas);
            A.CallTo(() => dialogos.ShowDialog("NovedadesDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustHaveHappenedOnceExactly();
        }

        // ---- Marcar todas y borrar ----

        [TestMethod]
        public async Task MarcarTodasLeidas_LasMarcaYPoneElContadorACero()
        {
            await CargarCon(Respuesta(1), Otra(2));
            Assert.IsTrue(vm.MarcarTodasLeidasCommand.CanExecute(null));

            await vm.MarcarTodasLeidas();

            A.CallTo(() => buzon.MarcarTodasLeidas()).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Notificaciones.All(n => n.Leida));
            Assert.AreEqual(0, vm.NoLeidas);
            Assert.IsFalse(vm.MarcarTodasLeidasCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Borrar_UnaNoLeida_LaQuitaYBajaElContador()
        {
            await CargarCon(Respuesta(1), Otra(2, leida: true));

            await vm.BorrarNotificacion(vm.Notificaciones.Single(n => n.Id == 1));

            A.CallTo(() => buzon.Eliminar(1)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.Notificaciones.Count);
            Assert.AreEqual(0, vm.NoLeidas);
        }

        [TestMethod]
        public async Task Borrar_SiFalla_NoLaQuitaYLoDice()
        {
            await CargarCon(Respuesta(1));
            A.CallTo(() => buzon.Eliminar(1)).Throws(new InvalidOperationException("No se pudo borrar la notificación: no existe"));

            await vm.BorrarNotificacion(vm.Notificaciones[0]);

            Assert.AreEqual(1, vm.Notificaciones.Count);
            Assert.AreEqual("No se pudo borrar la notificación: no existe", vm.Mensaje);
        }

        // ---- Fecha relativa ----

        [TestMethod]
        public void FechaRelativa()
        {
            Assert.AreEqual("ahora", NotificacionBuzonItem.CalcularFechaRelativa(Ahora.AddSeconds(-20), Ahora));
            Assert.AreEqual("hace 12 min", NotificacionBuzonItem.CalcularFechaRelativa(Ahora.AddMinutes(-12), Ahora));
            Assert.AreEqual("hace 3 h", NotificacionBuzonItem.CalcularFechaRelativa(Ahora.AddHours(-3), Ahora));
            Assert.AreEqual("ayer a las 18:30", NotificacionBuzonItem.CalcularFechaRelativa(new DateTime(2026, 9, 23, 18, 30, 0), Ahora));
            Assert.AreEqual("02/09 08:15", NotificacionBuzonItem.CalcularFechaRelativa(new DateTime(2026, 9, 2, 8, 15, 0), Ahora));
            Assert.AreEqual("02/09/2025", NotificacionBuzonItem.CalcularFechaRelativa(new DateTime(2025, 9, 2, 8, 15, 0), Ahora));
        }
    }
}

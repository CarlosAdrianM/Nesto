using ControlesUsuario.Notificaciones.Urgentes;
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
    /// Nesto#593 (NestoAPI#775): las notificaciones urgentes abren su ventana roja, pitan cada 20 s mientras siguen pendientes (como mucho
    /// unos minutos) y se cierran en todos los Nesto cuando alguien contesta.
    /// </summary>
    [TestClass]
    public class NotificacionesUrgentesTests
    {
        private DateTime ahora = new DateTime(2026, 10, 31, 10, 0, 0);
        private IBuzonNotificacionesService buzon;
        private AvisosFalsos avisos;
        private PresentadorFalso presentador;
        private List<NotificacionUrgente> pendientes;
        private GestorNotificacionesUrgentes gestor;

        [TestInitialize]
        public void Setup()
        {
            buzon = A.Fake<IBuzonNotificacionesService>();
            pendientes = new List<NotificacionUrgente>();
            A.CallTo(() => buzon.LeerUrgentes()).ReturnsLazily(() => Task.FromResult(pendientes.ToList()));
            avisos = new AvisosFalsos();
            presentador = new PresentadorFalso();
            gestor = new GestorNotificacionesUrgentes(buzon, avisos, presentador, () => ahora);
        }

        private static NotificacionUrgente Autorizacion(string id = "12", bool escalada = false) => new NotificacionUrgente
        {
            IdBuzon = 500,
            Tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO,
            Referencia = id,
            Titulo = "Autorización: entregar sin cobrar 45,30 € (envío 251300)",
            Escalada = escalada,
            Datos = new Dictionary<string, string>
            {
                ["tipo"] = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, ["autorizacionId"] = id, ["referencia"] = id, ["envio"] = "251300",
                ["pedido"] = "912345", ["cliente"] = "15191", ["nombre"] = "Peluquería Lucía", ["importe"] = "45.30", ["repartidor"] = "Andre",
                ["motivo"] = "Paga por transferencia"
            }
        };

        [TestMethod]
        public async Task AlIniciar_AbreLaVentanaConLosDatos_YPita()
        {
            pendientes.Add(Autorizacion());

            gestor.Iniciar();
            await Task.Yield();

            AvisoUrgenteViewModel aviso = presentador.Abiertas.Single();
            Assert.AreEqual("Andre", aviso.Repartidor);
            Assert.AreEqual("15191 · Peluquería Lucía", aviso.Cliente);
            Assert.AreEqual("45,30 €", aviso.Importe);
            Assert.AreEqual("Paga por transferencia", aviso.Motivo);
            Assert.AreEqual("Envío 251300 · pedido 912345", aviso.Envio);
            Assert.IsTrue(aviso.PuedeContestar);
            Assert.AreEqual(1, presentador.Pitidos);
            Assert.AreEqual(1, presentador.Atenciones, "Parpadeo de la barra de tareas si no está delante");
        }

        [TestMethod]
        public async Task HayNotificacionUrgente_AbreSoloLasNuevas_SinRepetirLaQueYaEstaAbierta()
        {
            gestor.Iniciar();
            pendientes.Add(Autorizacion("12"));
            avisos.LlegaUrgente();
            await Task.Yield();
            pendientes.Add(Autorizacion("13"));
            avisos.LlegaUrgente();
            await Task.Yield();

            CollectionAssert.AreEquivalent(new[] { "12", "13" }, presentador.Abiertas.Select(a => a.Notificacion.Referencia).ToList());
            Assert.AreEqual(2, gestor.Abiertos.Count);
        }

        [TestMethod]
        public async Task Pitido_Cada20Segundos_MientrasSiguePendiente_YComoMuchoUnosMinutos()
        {
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            Assert.AreEqual(1, presentador.Pitidos);

            ahora = ahora.AddSeconds(10);
            gestor.Tic();
            Assert.AreEqual(1, presentador.Pitidos, "Aún no han pasado 20 s");

            ahora = ahora.AddSeconds(10);
            gestor.Tic();
            Assert.AreEqual(2, presentador.Pitidos);

            ahora = ahora.Add(GestorNotificacionesUrgentes.MAXIMO_PITANDO);
            gestor.Tic();
            Assert.AreEqual(2, presentador.Pitidos, "Pasado el máximo deja de pitar (la ventana sigue a la vista)");
            Assert.AreEqual(1, gestor.Abiertos.Count);
        }

        [TestMethod]
        public async Task Escalada_VuelveAPitarDesdeEseMomento()
        {
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            ahora = ahora.Add(GestorNotificacionesUrgentes.MAXIMO_PITANDO).AddMinutes(1);
            gestor.Tic();
            int antes = presentador.Pitidos;

            pendientes[0] = Autorizacion(escalada: true);
            avisos.LlegaUrgente();
            await Task.Yield();

            Assert.AreEqual(antes + 1, presentador.Pitidos);
            Assert.IsTrue(gestor.Abiertos.Single().Escalada);
            StringAssert.Contains(gestor.Abiertos.Single().Cabecera, "Administración no ha contestado");
        }

        [TestMethod]
        public async Task NotificacionResuelta_PorOtro_LoDiceYSeCierra_YDejaDePitar()
        {
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            avisos.LlegaResuelta(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, Referencia = "12", Respondio = "Laura", Resultado = "Autorizada" });

            Assert.AreEqual("Lo ha autorizado Laura.", aviso.Mensaje);
            Assert.IsTrue(aviso.Resuelta);
            Assert.IsFalse(aviso.PuedeContestar);
            Assert.AreEqual(GestorNotificacionesUrgentes.RETRASO_CIERRE, presentador.Cierres.Single(c => c.Aviso == aviso).Retraso);
            presentador.CerrarDeVerdad(aviso);
            Assert.AreEqual(0, gestor.Abiertos.Count);

            ahora = ahora.AddSeconds(20);
            gestor.Tic();
            Assert.AreEqual(1, presentador.Pitidos);
        }

        [TestMethod]
        public void TextoResuelta_DenegadaYTelefonica()
        {
            Assert.AreEqual("Lo ha denegado Marta.", AvisoUrgenteViewModel.TextoResuelta(new NotificacionResuelta { Respondio = "Marta", Resultado = "Denegada" }));
            StringAssert.Contains(AvisoUrgenteViewModel.TextoResuelta(new NotificacionResuelta { Respondio = "Me lo dijo Laura", Resultado = "Telefonica" }), "por teléfono");
        }

        [TestMethod]
        public async Task ResueltaDeOtraReferencia_NoCierraNada()
        {
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();

            avisos.LlegaResuelta(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, Referencia = "99", Respondio = "Laura", Resultado = "Autorizada" });

            Assert.IsFalse(gestor.Abiertos.Single().Resuelta);
            Assert.AreEqual(0, presentador.Cierres.Count);
        }

        [TestMethod]
        public async Task Autorizar_DesdeLaVentana_ContestaEnLaApi_MarcaLeida_YSeCierra()
        {
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).Returns(Task.FromResult("Autorizada"));
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            await aviso.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).MustHaveHappenedOnceExactly();
            A.CallTo(() => buzon.MarcarLeida(500)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(aviso.Resuelta);
            StringAssert.StartsWith(aviso.Mensaje, "Autorizado");
            Assert.AreEqual(1, presentador.Cierres.Count(c => c.Aviso == aviso && c.Retraso == GestorNotificacionesUrgentes.RETRASO_CIERRE));

            // Luego llega su propio «notificacionResuelta»: no cambia el mensaje
            avisos.LlegaResuelta(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO, Referencia = "12", Respondio = "Carlos", Resultado = "Autorizada" });
            StringAssert.StartsWith(aviso.Mensaje, "Autorizado");
        }

        [TestMethod]
        public async Task Denegar_SiOtroLaContestoALaVez_EnsenaEl409YSeCierra()
        {
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, false, null))
                .ThrowsAsync(new InvalidOperationException("Esta autorización ya está contestada (autorizada por Laura)."));
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            await aviso.DenegarCommand.ExecuteAsync(null);

            Assert.AreEqual("Esta autorización ya está contestada (autorizada por Laura).", aviso.Mensaje);
            Assert.IsTrue(aviso.Resuelta);
            Assert.AreEqual(1, presentador.Cierres.Count);
        }

        [TestMethod]
        public async Task Autorizar_SinRed_SeQuedaAbiertaParaReintentar()
        {
            A.CallTo(() => buzon.ResponderAutorizacionReembolso(12, true, null)).ThrowsAsync(new InvalidOperationException("No se puede conectar con el servidor"));
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            await aviso.AutorizarCommand.ExecuteAsync(null);

            Assert.IsFalse(aviso.Resuelta);
            Assert.IsTrue(aviso.AutorizarCommand.CanExecute(null));
            Assert.AreEqual(0, presentador.Cierres.Count);
        }

        [TestMethod]
        public async Task MasTarde_LaCierraAqui_YVuelveASalirSiSiguePendiente()
        {
            pendientes.Add(Autorizacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            aviso.OcultarCommand.Execute(null);

            Assert.AreEqual(0, gestor.Abiertos.Count);
            avisos.LlegaUrgente(); // reconexión, escalado…
            await Task.Yield();
            Assert.AreEqual(1, gestor.Abiertos.Count);
            Assert.AreNotSame(aviso, gestor.Abiertos.Single());
        }

        // ================================================================ NestoAPI#734: consulta de reembolso urgente

        private static NotificacionUrgente ConsultaReembolso(bool escalada = false) => new NotificacionUrgente
        {
            IdBuzon = 700,
            Tipo = NotificacionBuzon.TIPO_CONSULTA_REEMBOLSO,
            Referencia = "1/929559",
            Titulo = "Pedido 929559: ¿sale con o sin reembolso?",
            Cuerpo = "Alfredo ha retenido el pedido 929559…",
            Escalada = escalada,
            Datos = new Dictionary<string, string>
            {
                ["tipo"] = NotificacionBuzon.TIPO_CONSULTA_REEMBOLSO, ["accion"] = "consulta", ["referencia"] = "1/929559", ["empresa"] = "1",
                ["pedido"] = "929559", ["consulta"] = "3"
            }
        };

        [TestMethod]
        public async Task ConsultaReembolso_ContestarAbreElDialogoConEmpresaYPedido_YSeCierraAlResolverse()
        {
            var dialogos = A.Fake<IServicioDialogos>();
            ParametrosDialogo parametros = null;
            A.CallTo(() => dialogos.ShowDialog(NotificacionBuzon.DIALOGO_CONSULTA_REEMBOLSO, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string n, ParametrosDialogo p, Action<ResultadoDialogo> c) => parametros = p);
            gestor = new GestorNotificacionesUrgentes(buzon, avisos, presentador, () => ahora, dialogos);
            pendientes.Add(ConsultaReembolso());

            gestor.Iniciar();
            await Task.Yield();

            AvisoUrgenteViewModel aviso = presentador.Abiertas.Single();
            Assert.IsTrue(aviso.EsConsultaReembolso);
            Assert.IsFalse(aviso.PuedeContestar, "no son los botones de Autorizar/Denegar");
            Assert.IsTrue(aviso.PuedeContestarConsulta);
            StringAssert.Contains(aviso.Cabecera, "¿sale con o sin reembolso?");
            Assert.AreEqual(1, presentador.Pitidos);

            aviso.ContestarConsultaCommand.Execute(null);
            Assert.IsNotNull(parametros);
            Assert.AreEqual("1", parametros.GetValue<string>("empresa"));
            Assert.AreEqual(929559, parametros.GetValue<int>("pedido"));
            Assert.IsFalse(aviso.Resuelta, "sigue abierta hasta que la API diga que está contestada");

            avisos.LlegaResuelta(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_CONSULTA_REEMBOLSO, Referencia = "1/929559", Respondio = "Paloma", Resultado = "SinReembolso" });

            Assert.IsTrue(aviso.Resuelta);
            Assert.IsFalse(aviso.PuedeContestarConsulta);
            Assert.AreEqual("Lo ha contestado Paloma: sale sin reembolso.", aviso.Mensaje);
            Assert.AreEqual(GestorNotificacionesUrgentes.RETRASO_CIERRE, presentador.Cierres.Single().Retraso);
        }

        [TestMethod]
        public async Task ConsultaReembolso_SinServicioDeDialogos_NoOfreceContestar()
        {
            pendientes.Add(ConsultaReembolso(escalada: true));

            gestor.Iniciar();
            await Task.Yield();

            AvisoUrgenteViewModel aviso = presentador.Abiertas.Single();
            Assert.IsFalse(aviso.PuedeContestarConsulta);
            Assert.AreEqual("URGENTE (Administración no ha contestado): ¿sale con o sin reembolso?", aviso.Cabecera);
            Assert.AreEqual("Lo ha contestado Laura: sale con reembolso.",
                AvisoUrgenteViewModel.TextoResuelta(new NotificacionResuelta { Respondio = "Laura", Resultado = "ConReembolso" }));
        }

        // ================================================================ Caso 931007: ¿entra en el envío de hoy lo añadido?

        private static NotificacionUrgente Ampliacion() => new NotificacionUrgente
        {
            IdBuzon = 800,
            Tipo = NotificacionBuzon.TIPO_AMPLIACION_PEDIDO,
            Referencia = "12",
            Titulo = "Pedido 931007: ¿entra en el envío de hoy?",
            Cuerpo = "Laura ha añadido 39284 (1 ud.) al pedido 931007, que ya está en preparación (picking 100125). ¿Entra en el envío de hoy?",
            Datos = new Dictionary<string, string>
            {
                ["tipo"] = NotificacionBuzon.TIPO_AMPLIACION_PEDIDO, ["accion"] = "pregunta", ["referencia"] = "12", ["id"] = "12", ["empresa"] = "1",
                ["pedido"] = "931007", ["productos"] = "39284 (1 ud.)"
            }
        };

        [TestMethod]
        public async Task Ampliacion_SiLoMetemos_ContestaEnLaApi_EnsenaLoQuePasaYSeCierra()
        {
            A.CallTo(() => buzon.ResponderAmpliacionPedido(12, true, null))
                .Returns(Task.FromResult("Hecho: lo añadido al pedido 931007 va en el picking 100140. Al hacer su envío se suma al que está en curso."));
            pendientes.Add(Ampliacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();
            Assert.IsTrue(aviso.EsAmpliacionPedido);
            Assert.IsTrue(aviso.PuedeContestarAmpliacion);
            Assert.IsFalse(aviso.PuedeContestar, "No son los botones de la autorización de reembolso");
            Assert.AreEqual("URGENTE: ¿entra en el envío de hoy?", aviso.Cabecera);

            await aviso.EntraCommand.ExecuteAsync(null);

            A.CallTo(() => buzon.ResponderAmpliacionPedido(12, true, null)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(aviso.Mensaje, "picking 100140");
            Assert.IsTrue(aviso.Resuelta);
            Assert.AreEqual(1, presentador.Cierres.Count(c => c.Aviso == aviso));
        }

        [TestMethod]
        public async Task Ampliacion_NoLlega_SiYaLaContestoOtro_EnsenaEl409YSeCierra()
        {
            A.CallTo(() => buzon.ResponderAmpliacionPedido(12, false, null))
                .ThrowsAsync(new InvalidOperationException("Ya la ha contestado Pedro: lo añadido al pedido 931007 entra en el envío de hoy."));
            pendientes.Add(Ampliacion());
            gestor.Iniciar();
            await Task.Yield();
            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();

            await aviso.NoLlegaCommand.ExecuteAsync(null);

            Assert.IsTrue(aviso.Resuelta);
            StringAssert.StartsWith(aviso.Mensaje, "Ya la ha contestado Pedro");
        }

        [TestMethod]
        public async Task Ampliacion_ContestadaEnOtroNesto_SeCierraConQuienYQue()
        {
            pendientes.Add(Ampliacion());
            gestor.Iniciar();
            await Task.Yield();

            avisos.LlegaResuelta(new NotificacionResuelta { Tipo = NotificacionBuzon.TIPO_AMPLIACION_PEDIDO, Referencia = "12", Respondio = "Alfredo", Resultado = "NoEntra" });

            AvisoUrgenteViewModel aviso = gestor.Abiertos.Single();
            Assert.IsTrue(aviso.Resuelta);
            Assert.AreEqual("Lo ha contestado Alfredo: no llega; va en un pedido nuevo.", aviso.Mensaje);
            Assert.AreEqual("Nadie lo contestó a tiempo: lo añadido va en un pedido nuevo.",
                AvisoUrgenteViewModel.TextoResuelta(new NotificacionResuelta { Resultado = "SinRespuesta" }));
        }

        [TestMethod]
        public async Task SiFallaLaApi_NoPasaNada()
        {
            A.CallTo(() => buzon.LeerUrgentes()).ThrowsAsync(new InvalidOperationException("sin red"));

            gestor.Iniciar();
            await Task.Yield();

            Assert.AreEqual(0, presentador.Abiertas.Count);
            Assert.AreEqual(0, presentador.Pitidos);
        }

        private sealed class AvisosFalsos : IAvisosUrgentesTiempoReal
        {
            public event EventHandler HayNotificacionUrgente;
            public event EventHandler<NotificacionResuelta> NotificacionResuelta;
            public void LlegaUrgente() => HayNotificacionUrgente?.Invoke(this, EventArgs.Empty);
            public void LlegaResuelta(NotificacionResuelta r) => NotificacionResuelta?.Invoke(this, r);
        }

        private sealed class PresentadorFalso : IPresentadorAvisosUrgentes
        {
            private readonly Dictionary<AvisoUrgenteViewModel, Action<AvisoUrgenteViewModel>> _alCerrarse = new Dictionary<AvisoUrgenteViewModel, Action<AvisoUrgenteViewModel>>();
            public List<AvisoUrgenteViewModel> Abiertas { get; } = new List<AvisoUrgenteViewModel>();
            public List<(AvisoUrgenteViewModel Aviso, TimeSpan Retraso)> Cierres { get; } = new List<(AvisoUrgenteViewModel, TimeSpan)>();
            public int Pitidos { get; private set; }
            public int Atenciones { get; private set; }

            public void Abrir(AvisoUrgenteViewModel aviso, Action<AvisoUrgenteViewModel> alCerrarse)
            {
                Abiertas.Add(aviso);
                _alCerrarse[aviso] = alCerrarse;
            }

            public void Cerrar(AvisoUrgenteViewModel aviso, TimeSpan retraso)
            {
                if (retraso > TimeSpan.Zero)
                {
                    Cierres.Add((aviso, retraso));
                }
            }

            /// <summary>La ventana se cierra de verdad (pasado el retraso).</summary>
            public void CerrarDeVerdad(AvisoUrgenteViewModel aviso)
            {
                if (_alCerrarse.TryGetValue(aviso, out Action<AvisoUrgenteViewModel> accion))
                {
                    _ = _alCerrarse.Remove(aviso);
                    accion(aviso);
                }
            }

            public void Pitar() => Pitidos++;
            public void LlamarLaAtencion() => Atenciones++;
        }
    }
}

using ControlesUsuario.Globos;
using ControlesUsuario.Notificaciones;
using ControlesUsuario.Notificaciones.GlobosCampana;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ControlesUsuario.Tests
{
    /// <summary>Carlos 30/12/26: los globos que apuntan a la campana (avisos sin leer de esta semana y dudas técnicas del asesor).</summary>
    [TestClass]
    public class GlobosCampanaTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 30, 9, 0, 0);

        private static NotificacionBuzon Aviso(int id, double dias = 0, bool leida = false)
            => new NotificacionBuzon { Id = id, Titulo = "Aviso " + id, FechaCreacion = Hoy.AddDays(-dias), Leida = leida };

        // ---- La regla (pura) ----

        [TestMethod]
        public void Avisos_CeroOSoloAntiguos_NoSale()
        {
            Assert.IsNull(ReglaGlobosCampana.Avisos(null, Hoy, null));
            Assert.IsNull(ReglaGlobosCampana.Avisos(new NotificacionBuzon[0], Hoy, null));
            Assert.IsNull(ReglaGlobosCampana.Avisos(new[] { Aviso(1, 7.1), Aviso(2, 30), null, Aviso(3, 1, leida: true) }, Hoy, null));
        }

        [TestMethod]
        public void Avisos_SoloCuentaLosDeEstaSemana_SingularYPlural()
        {
            IEnumerable<NotificacionBuzon> antiguos = Enumerable.Range(1, 40).Select(i => Aviso(i, 20));
            Assert.AreEqual("Tiene 1 aviso sin leer de esta semana. Puede ser importante.",
                ReglaGlobosCampana.Avisos(antiguos.Append(Aviso(50, 6.9)), Hoy, null).Texto);
            GloboCampana varios = ReglaGlobosCampana.Avisos(antiguos.Concat(new[] { Aviso(50), Aviso(51, 1), Aviso(52, 2), Aviso(53, 3) }), Hoy, null, 50);
            Assert.AreEqual("Tiene 4 avisos sin leer de esta semana. Alguno puede ser importante.", varios.Texto);
            Assert.AreEqual("Ver", varios.TextoAceptar);
            // Todas las que se leen del buzón son de esta semana: puede haber más
            StringAssert.StartsWith(ReglaGlobosCampana.Avisos(Enumerable.Range(1, 50).Select(i => Aviso(i)), Hoy, null, 50).Texto, "Tiene 50 o más avisos");
        }

        [TestMethod]
        public void Avisos_YaVistoHoy_NoSale_MananaSi()
        {
            var lista = new[] { Aviso(5), Aviso(6) };
            AvisosVistos vistos = ReglaGlobosCampana.TrasVerlos(lista, Hoy, null);
            Assert.AreEqual(new AvisosVistos(Hoy.Date, 6, 1), vistos);
            Assert.IsNull(ReglaGlobosCampana.Avisos(lista, Hoy.AddHours(8), vistos));
            Assert.IsNotNull(ReglaGlobosCampana.Avisos(lista, Hoy.AddDays(1), vistos));
        }

        [TestMethod]
        public void Avisos_LlegaUnoNuevo_SaleUnaVezMas_YYaNoHastaManana()
        {
            var lista = new List<NotificacionBuzon> { Aviso(5) };
            AvisosVistos vistos = ReglaGlobosCampana.TrasVerlos(lista, Hoy, null);
            lista.Add(Aviso(6));
            Assert.IsNotNull(ReglaGlobosCampana.Avisos(lista, Hoy, vistos));
            vistos = ReglaGlobosCampana.TrasVerlos(lista, Hoy, vistos);
            Assert.AreEqual(2, vistos.Veces);
            lista.Add(Aviso(7));
            Assert.IsNull(ReglaGlobosCampana.Avisos(lista, Hoy, vistos));
            Assert.IsNotNull(ReglaGlobosCampana.Avisos(lista, Hoy.AddDays(1), vistos));
            Assert.AreEqual(1, ReglaGlobosCampana.TrasVerlos(lista, Hoy.AddDays(1), vistos).Veces, "las de ayer no cuentan");
        }

        [TestMethod]
        public void AvisosVistos_IdaYVuelta_YLoQueNoSeEntiendeEsNuncaVisto()
        {
            var vistos = new AvisosVistos(Hoy.Date, 1234, 2);
            Assert.AreEqual("2026-12-30|1234|2", vistos.ToString());
            Assert.AreEqual(vistos, AvisosVistos.Leer(" 2026-12-30|1234|2   "));
            foreach (string malo in new[] { null, "", "0", "2026-12-30", "30/12/2026|1|1", "2026-12-30|x|1" })
            {
                Assert.IsNull(AvisosVistos.Leer(malo), malo);
            }
        }

        [TestMethod]
        public void Dudas_SingularPluralCeroYCerrado()
        {
            Assert.AreEqual("Hay 4 dudas técnicas del asesor que esperan su respuesta. Lo que conteste decide qué recomienda el asesor.",
                ReglaGlobosCampana.Dudas(4, false).Texto);
            StringAssert.StartsWith(ReglaGlobosCampana.Dudas(1, false).Texto, "Hay 1 duda técnica del asesor que espera su respuesta. ");
            Assert.AreEqual("Contestar", ReglaGlobosCampana.Dudas(1, false).TextoAceptar);
            Assert.IsNull(ReglaGlobosCampana.Dudas(0, false));
            Assert.IsNull(ReglaGlobosCampana.Dudas(4, true));
        }

        [TestMethod]
        public void Elegir_LasDudasPrimero_YConElPanelAbiertoNinguno()
        {
            GloboCampana dudas = ReglaGlobosCampana.Dudas(2, false), avisos = ReglaGlobosCampana.Avisos(new[] { Aviso(1) }, Hoy, null);
            Assert.AreSame(dudas, ReglaGlobosCampana.Elegir(dudas, avisos, false));
            Assert.AreSame(avisos, ReglaGlobosCampana.Elegir(null, avisos, false));
            Assert.AreSame(dudas, ReglaGlobosCampana.Elegir(dudas, null, false));
            Assert.IsNull(ReglaGlobosCampana.Elegir(dudas, avisos, true));
            Assert.IsNull(ReglaGlobosCampana.Elegir(null, null, false));
        }

        [TestMethod]
        public void Popup_PegadoALaDerecha_VaHaciaLaIzquierda()
        {
            Assert.IsTrue(PopupGlobo.NoCabeALaDerecha(1890, 1920), "la campana");
            Assert.IsFalse(PopupGlobo.NoCabeALaDerecha(1000, 1920));
            Assert.IsFalse(PopupGlobo.NoCabeALaDerecha(100, 350), "ventana estrecha y control a la izquierda: como siempre");
        }

        // ---- El gestor, con la campana de verdad ----

        private sealed class PresentadorFalso : IPresentadorGloboCampana
        {
            public bool Ocupado;
            public GloboCampana Actual;
            public int Mostrados;
            private Action _aceptar, _cerrar;
            public event EventHandler Libre;
            public event EventHandler Retirado;

            public bool Mostrar(GloboCampana globo, Action alAceptar, Action alCerrar)
            {
                if (Ocupado)
                {
                    return false;
                }
                (Actual, _aceptar, _cerrar) = (globo, alAceptar, alCerrar);
                Mostrados++;
                return true;
            }

            public void Cerrar() => Actual = null;
            public void PulsarAceptar() => _aceptar();
            public void PulsarCerrar() => _cerrar();
            public void Liberar() { Ocupado = false; Libre?.Invoke(this, EventArgs.Empty); }
            public void Retirar() { Actual = null; Retirado?.Invoke(this, EventArgs.Empty); }
        }

        private DateTime ahora;
        private List<NotificacionBuzon> buzonDePrueba;
        private IBuzonNotificacionesService buzon;
        private IConfiguracion configuracion;
        private CampanaNotificacionesViewModel campana;
        private PresentadorFalso presentador;
        private GestorGlobosCampana gestor;
        private int contestar;

        [TestInitialize]
        public void Setup()
        {
            ahora = Hoy;
            contestar = 0;
            buzonDePrueba = new List<NotificacionBuzon>();
            buzon = A.Fake<IBuzonNotificacionesService>();
            A.CallTo(() => buzon.ContarNoLeidas()).ReturnsLazily(() => Task.FromResult(buzonDePrueba.Count(n => !n.Leida)));
            A.CallTo(() => buzon.LeerBuzon(A<bool>._, A<int>._, A<int>._)).ReturnsLazily((bool solo, int p, int t) =>
                Task.FromResult(buzonDePrueba.Where(n => !solo || !n.Leida).ToList()));
            configuracion = A.Fake<IConfiguracion>();
            Guardado(string.Empty);
            campana = new CampanaNotificacionesViewModel(buzon, A.Fake<IServicioDialogos>(), null, null, () => ahora, new Random(1));
            presentador = new PresentadorFalso();
            gestor = new GestorGlobosCampana(campana, presentador, configuracion, () => contestar++, () => ahora);
        }

        private void Guardado(string valor)
            => A.CallTo(() => configuracion.leerParametro("1", Parametros.Claves.GloboAvisosSinLeerVisto)).Returns(Task.FromResult(valor));

        [TestMethod]
        public async Task AlArrancar_ConAvisosDeEstaSemana_Sale_YVerAbreLaCampanaYLoApunta()
        {
            buzonDePrueba.AddRange(new[] { Aviso(1, 30), Aviso(8, 1), Aviso(9) });

            await campana.RefrescarContador();

            StringAssert.StartsWith(presentador.Actual.Texto, "Tiene 2 avisos");
            presentador.PulsarAceptar();
            Assert.IsTrue(campana.PanelAbierto);
            Assert.IsNull(presentador.Actual);
            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.GloboAvisosSinLeerVisto, "2026-12-30|9|1")).MustHaveHappenedOnceExactly();

            campana.PanelAbierto = false;
            await campana.RefrescarContador();
            Assert.AreEqual(1, presentador.Mostrados, "ya visto hoy");
        }

        [TestMethod]
        public async Task SinAvisosDeEstaSemana_NoSaleNiSeLeeElParametro()
        {
            buzonDePrueba.Add(Aviso(1, 30));
            await campana.RefrescarContador();
            Assert.IsNull(presentador.Actual);
            A.CallTo(configuracion).Where(c => c.Method.Name == nameof(IConfiguracion.leerParametro)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task YaVistoHoyEnOtroArranque_NoSale_ConUnoNuevoSi()
        {
            Guardado("2026-12-30|9|1");
            buzonDePrueba.Add(Aviso(9));
            await campana.RefrescarContador();
            Assert.IsNull(presentador.Actual);

            buzonDePrueba.Add(Aviso(10));
            await campana.RefrescarContador();
            StringAssert.StartsWith(presentador.Actual.Texto, "Tiene 2 avisos");
        }

        [TestMethod]
        public async Task Cerrado_NoVuelveHoy_YAlDiaSiguienteConLaSesionAbiertaSi()
        {
            buzonDePrueba.Add(Aviso(9));
            await campana.RefrescarContador();
            presentador.PulsarCerrar();
            presentador.PulsarCerrar(); // el segundo clic no cuenta otra vez
            await campana.RefrescarContador();
            Assert.IsNull(presentador.Actual);
            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.GloboAvisosSinLeerVisto, "2026-12-30|9|1")).MustHaveHappenedOnceExactly();

            ahora = Hoy.AddDays(1);
            await campana.RefrescarContador();
            Assert.IsNotNull(presentador.Actual);
        }

        [TestMethod]
        public async Task AlLeerlosOCambiarElNumero_ElGloboSeQuitaOSeActualiza()
        {
            buzonDePrueba.AddRange(new[] { Aviso(8), Aviso(9) });
            await campana.RefrescarContador();
            buzonDePrueba[0].Leida = true;
            await campana.RefrescarContador();
            StringAssert.StartsWith(presentador.Actual.Texto, "Tiene 1 aviso ");
            buzonDePrueba[1].Leida = true; // leído en otro sitio
            await campana.RefrescarContador();
            Assert.IsNull(presentador.Actual);
        }

        [TestMethod]
        public async Task SinElParametro_SaleIgual_YValeLaMemoria()
        {
            A.CallTo(() => configuracion.leerParametro(A<string>._, A<string>._)).Throws(new Exception("No se puede leer el parámetro"));
            A.CallTo(() => configuracion.GuardarParametro(A<string>._, A<string>._, A<string>._)).Throws(new Exception("404"));
            buzonDePrueba.Add(Aviso(9));
            await campana.RefrescarContador();
            presentador.PulsarCerrar();
            await campana.RefrescarContador();
            Assert.AreEqual(1, presentador.Mostrados);
        }

        [TestMethod]
        public async Task DudasSinAvisos_ContestarAbreLaPantalla_YNoVuelveEnEstaSesion()
        {
            await gestor.PonerDudasPendientes(4);
            StringAssert.StartsWith(presentador.Actual.Texto, "Hay 4 dudas técnicas");
            presentador.PulsarAceptar();
            Assert.AreEqual(1, contestar);
            await gestor.PonerDudasPendientes(4);
            await campana.RefrescarContador();
            Assert.IsNull(presentador.Actual);

            // Otro arranque: vuelve a salir
            var otro = new PresentadorFalso();
            await new GestorGlobosCampana(campana, otro, configuracion, null, () => ahora).PonerDudasPendientes(3);
            StringAssert.StartsWith(otro.Actual.Texto, "Hay 3 dudas técnicas");
        }

        [TestMethod]
        public async Task ConDudasYAvisos_LasDudasDelante_YAlCerrarlasElDeLosAvisos()
        {
            buzonDePrueba.Add(Aviso(9));
            await campana.RefrescarContador();
            Assert.AreEqual(TipoGloboCampana.AvisosSinLeer, presentador.Actual.Tipo);
            await gestor.PonerDudasPendientes(1);
            Assert.AreEqual(TipoGloboCampana.DudasAsesor, presentador.Actual.Tipo);
            presentador.PulsarCerrar();
            Assert.AreEqual(TipoGloboCampana.AvisosSinLeer, presentador.Actual.Tipo);
            Assert.AreEqual(0, contestar);
        }

        [TestMethod]
        public async Task AlContestarLasDudas_NoSaleElDeLosAvisosEncima_SinoEnElSiguienteRefresco()
        {
            buzonDePrueba.Add(Aviso(9));
            await gestor.PonerDudasPendientes(2);
            await campana.RefrescarContador();
            presentador.PulsarAceptar();
            await gestor.PonerDudasPendientes(2);
            Assert.IsNull(presentador.Actual);
            await campana.RefrescarContador();
            Assert.AreEqual(TipoGloboCampana.AvisosSinLeer, presentador.Actual.Tipo);
        }

        [TestMethod]
        public async Task ContestadasPorOtroCamino_ElGloboSeQuitaSolo_YSinDudasNoSale()
        {
            await gestor.PonerDudasPendientes(2);
            await gestor.PonerDudasPendientes(1);
            StringAssert.StartsWith(presentador.Actual.Texto, "Hay 1 duda técnica");
            await gestor.PonerDudasPendientes(0);
            Assert.IsNull(presentador.Actual);
        }

        [TestMethod]
        public async Task ConElPanelAbierto_LasDudasEsperan_YVuelvenAlCerrarlo()
        {
            await gestor.PonerDudasPendientes(2);
            campana.PanelAbierto = true;
            Assert.IsNull(presentador.Actual);
            campana.PanelAbierto = false;
            Assert.IsNotNull(presentador.Actual);
        }

        [TestMethod]
        public async Task ConUnConsejoEnPantalla_Espera_YSaleAlTerminar_YSiSeRetiraSoloVuelve()
        {
            presentador.Ocupado = true;
            await gestor.PonerDudasPendientes(2);
            Assert.IsNull(presentador.Actual);
            presentador.Liberar();
            Assert.IsNotNull(presentador.Actual);

            presentador.Retirar();
            await campana.RefrescarContador();
            Assert.IsNotNull(presentador.Actual);
        }

        // ---- El presentador de verdad, con la campana en una ventana ----

        [TestMethod]
        public void PresentadorWpf_SaleJuntoALaCampana_YSoloConEllaALaVista()
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    var vista = new CampanaNotificaciones { HorizontalAlignment = HorizontalAlignment.Right };
                    var ventana = new Window
                    {
                        Content = vista, Left = -10000, Top = -10000, Width = 900, Height = 400,
                        ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual
                    };
                    var real = new PresentadorGloboCampanaWpf();
                    int retirados = 0;
                    real.Retirado += (s, e) => retirados++;
                    GloboCampana globo = ReglaGlobosCampana.Dudas(2, false);
                    ventana.Show();
                    try
                    {
                        Bombear();
                        Assert.IsTrue(real.Mostrar(globo, () => { }, () => { }));
                        Assert.IsTrue(real.Mostrar(globo with { Texto = "Otro" }, () => { }, () => { }), "sustituye al suyo");
                        Assert.IsFalse(PresentadorGlobos.OcuparConGloboFijo(), "los consejos y otros globos esperan");

                        vista.Visibility = Visibility.Collapsed;
                        Bombear();
                        Assert.IsFalse(real.EnPantalla);
                        Assert.AreEqual(1, retirados);
                        Assert.IsFalse(real.Mostrar(globo, () => { }, () => { }), "sin campana a la vista no sale");
                        Assert.IsTrue(PresentadorGlobos.OcuparConGloboFijo(), "y deja libre la pantalla");
                        PresentadorGlobos.SoltarGloboFijo();
                    }
                    finally
                    {
                        real.Cerrar();
                        ventana.Close();
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.Message, error);
            }
        }

        private static void Bombear()
        {
            for (int i = 0; i < 3; i++)
            {
                var marco = new DispatcherFrame();
                _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle, new Action(() => marco.Continue = false));
                Dispatcher.PushFrame(marco);
            }
        }
    }
}

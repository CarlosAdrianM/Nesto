using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// NestoAPI#936: invitar a otros usuarios a una sugerencia privada, al crearla (selector bajo la casilla «Privada») o después
    /// («Invitados…» en la propia sugerencia, solo si la API dice que se puede).
    /// </summary>
    [TestClass]
    public class NovedadesInvitadosTests
    {
        private const string LAURA = "NUEVAVISION\\Laura";
        private const string ALFREDO = "NUEVAVISION\\Alfredo";
        private INovedadesService servicio;
        private List<string> preguntas;

        [TestInitialize]
        public void Setup()
        {
            servicio = A.Fake<INovedadesService>();
            preguntas = new List<string>();
            A.CallTo(() => servicio.LeerSugerencias()).Returns(Task.FromResult(new List<NovedadUsuario>()));
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).Returns(Task.FromResult(new List<Mencionable> { U(LAURA), U(ALFREDO) }));
        }

        private static Mencionable U(string clave) => new Mencionable { Clave = clave, Nombre = clave.Substring(clave.IndexOf('\\') + 1), Aplicacion = "Nesto" };

        private static NovedadUsuario Privada(bool puedeCambiar, params string[] invitados) => new NovedadUsuario
        {
            Id = 70, Titulo = "Sugerencia privada", TextoOriginal = "Sugerencia privada", Categoria = "Nuevo", Estado = "Pendiente", SugeridaNombre = "Manuel",
            Privada = true, PuedeCambiarInvitados = puedeCambiar, Invitados = invitados.Select(U).ToList(), VotosPositivos = 0, VotosNegativos = 0, NumeroComentarios = 0
        };

        private NovedadItem Item(NovedadUsuario novedad) => new NovedadItem(novedad, servicio, null, _ => true);

        private async Task<NovedadesDialogViewModel> CuadroConPrivada()
        {
            var vm = new NovedadesDialogViewModel(servicio, null, p => { preguntas.Add(p); return true; });
            await vm.AbrirOCerrarSugerencia();
            vm.TextoSugerencia = "Entre nosotros";
            vm.SugerenciaPrivada = true;
            return vm;
        }

        private static InvitableItem De(SelectorInvitadosNovedades selector, string clave) => selector.Visibles.Single(v => v.Clave == clave);

        [TestMethod]
        public async Task ElSelector_SoloConLaCasillaPrivada_YNoSePideHastaMarcarla()
        {
            var vm = new NovedadesDialogViewModel(servicio, null, _ => true);
            await vm.AbrirOCerrarSugerencia();
            Assert.IsFalse(vm.EligiendoInvitados);
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).MustNotHaveHappened();

            vm.SugerenciaPrivada = true;
            vm.SugerenciaPrivada = false;
            vm.SugerenciaPrivada = true;

            Assert.IsTrue(vm.EligiendoInvitados);
            CollectionAssert.AreEqual(new[] { "Alfredo", "Laura" }, vm.InvitadosSugerencia.Visibles.Select(v => v.Nombre).ToArray());
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).MustHaveHappenedOnceExactly();
            await vm.AbrirOCerrarIncidencia();
            Assert.IsFalse(vm.EligiendoInvitados, "«Algo no funciona» no es privada");
        }

        [TestMethod]
        public async Task Enviar_ConInvitados_LosMandaYElAvisoDiceQuienesLaVeran()
        {
            A.CallTo(() => servicio.SugerirPrivadaConInvitados(A<string>._, A<IReadOnlyList<byte[]>>._, A<IReadOnlyList<string>>._))
                .Returns(Task.FromResult(Privada(true, LAURA)));
            NovedadesDialogViewModel vm = await CuadroConPrivada();
            De(vm.InvitadosSugerencia, LAURA).Invitado = true;

            await vm.EnviarSugerencia();

            A.CallTo(() => servicio.SugerirPrivadaConInvitados("Entre nosotros", null, A<IReadOnlyList<string>>.That.IsSameSequenceAs(new[] { LAURA }))).MustHaveHappenedOnceExactly();
            StringAssert.Contains(preguntas.Last(), "los invitados (Laura)");
            Assert.AreEqual(NovedadesDialogViewModel.MENSAJE_PRIVADA_ENVIADA_CON_INVITADOS, vm.MensajeSugerencias);
            Assert.AreEqual(0, vm.InvitadosSugerencia.Claves.Count, "Para la siguiente, sin nadie marcado");
        }

        [TestMethod]
        public async Task Enviar_SinInvitadosOConUnaApiAnterior_ComoSiempre()
        {
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).Returns(Task.FromResult(new List<Mencionable>()));
            A.CallTo(() => servicio.SugerirPrivada(A<string>._, A<IReadOnlyList<byte[]>>._)).Returns(Task.FromResult(Privada(false)));
            NovedadesDialogViewModel vm = await CuadroConPrivada();

            await vm.EnviarSugerencia();

            Assert.IsFalse(vm.InvitadosSugerencia.HayUsuarios);
            A.CallTo(() => servicio.SugerirPrivada("Entre nosotros", null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(NovedadesDialogViewModel.AVISO_SUGERENCIA_PRIVADA, preguntas.Last());
            Assert.AreEqual(NovedadesDialogViewModel.MENSAJE_PRIVADA_ENVIADA, vm.MensajeSugerencias);
        }

        [TestMethod]
        public async Task ElFiltro_NoPierdeLosMarcadosQueEsconde()
        {
            var selector = new SelectorInvitadosNovedades(servicio);
            await selector.Cargar();
            De(selector, LAURA).Invitado = true;

            selector.Filtro = "álf";

            Assert.AreEqual(ALFREDO, selector.Visibles.Single().Clave);
            CollectionAssert.AreEqual(new[] { LAURA }, selector.Claves);
            Assert.AreEqual("Invitados: Laura", selector.TextoElegidos);
        }

        [TestMethod]
        public async Task SiFallaLaLista_SeDiceYSeReintentaAlVolver()
        {
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).Throws(new InvalidOperationException("Sin conexión")).Once()
                .Then.Returns(Task.FromResult(new List<Mencionable> { U(LAURA) }));
            var selector = new SelectorInvitadosNovedades(servicio);

            await selector.Cargar();
            Assert.AreEqual("Sin conexión", selector.Aviso);
            await selector.Cargar();

            Assert.IsNull(selector.Aviso);
            Assert.IsTrue(selector.HayUsuarios);
        }

        [TestMethod]
        public void LaPrivada_DiceQuienesEstanInvitados_YElBotonSoloSiLaApiLoPermite()
        {
            NovedadItem suya = Item(Privada(true, ALFREDO, LAURA));
            NovedadItem invitado = Item(Privada(false, LAURA));

            StringAssert.EndsWith(suya.TextoPrivada, "Invitados: Alfredo y Laura");
            Assert.IsTrue(suya.PuedeCambiarInvitados);
            Assert.IsFalse(invitado.PuedeCambiarInvitados);
        }

        [TestMethod]
        public async Task Cambiar_AbreConLosDeAhoraMarcados_TambienSiYaNoSonInvitables_YGuardaLaListaCompleta()
        {
            const string ANTIGUA = "NUEVAVISION\\Antigua";
            A.CallTo(() => servicio.CambiarInvitados(70, A<IReadOnlyList<string>>._)).Returns(Task.FromResult(new List<Mencionable> { U(ALFREDO) }));
            NovedadItem item = Item(Privada(true, LAURA, ANTIGUA));

            await item.AbrirOCerrarInvitados();
            CollectionAssert.AreEquivalent(new[] { LAURA, ANTIGUA }, item.SelectorInvitados.Claves);
            De(item.SelectorInvitados, LAURA).Invitado = false;
            De(item.SelectorInvitados, ALFREDO).Invitado = true;
            await item.GuardarInvitados();

            A.CallTo(() => servicio.CambiarInvitados(70, A<IReadOnlyList<string>>.That.IsSameSequenceAs(new[] { ALFREDO, ANTIGUA }))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(item.CambiandoInvitados);
            StringAssert.EndsWith(item.TextoPrivada, "Invitados: Alfredo");
        }

        [TestMethod]
        public async Task Cambiar_SiNoSeHanPodidoLeerLosUsuarios_NoSeGuardaNada()
        {
            A.CallTo(() => servicio.LeerInvitables(A<string>._)).Throws(new InvalidOperationException("Sin conexión"));
            NovedadItem item = Item(Privada(true, LAURA));

            await item.AbrirOCerrarInvitados();
            await item.GuardarInvitados();

            A.CallTo(() => servicio.CambiarInvitados(A<int>._, A<IReadOnlyList<string>>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cambiar_SiLaApiLoRechaza_SeDiceYSigueAbierto()
        {
            A.CallTo(() => servicio.CambiarInvitados(A<int>._, A<IReadOnlyList<string>>._)).Throws(new InvalidOperationException("No se pudo cambiar los invitados."));
            NovedadItem item = Item(Privada(true, LAURA));

            await item.AbrirOCerrarInvitados();
            await item.GuardarInvitados();

            Assert.IsTrue(item.CambiandoInvitados);
            Assert.IsTrue(item.HayMensaje);
        }

        /// <summary>La vista de verdad, con los dos selectores abiertos; deja la captura en %TEMP%\novedades-invitados.png.</summary>
        [TestMethod]
        public void LaVista_PintaLosDosSelectores()
        {
            EnSTA(() =>
            {
                A.CallTo(() => servicio.LeerSugerencias()).Returns(Task.FromResult(new List<NovedadUsuario> { Privada(true, LAURA) }));
                NovedadesDialogViewModel vm = CuadroConPrivada().GetAwaiter().GetResult();
                De(vm.InvitadosSugerencia, ALFREDO).Invitado = true;
                vm.Novedades.Single().AbrirOCerrarInvitados().GetAwaiter().GetResult();
                var vista = new NovedadesDialog { DataContext = vm, Width = 760, Height = 700 };
                vista.Measure(new Size(760, 700));
                vista.Arrange(new Rect(0, 0, 760, 700));
                vista.UpdateLayout();

                var imagen = new RenderTargetBitmap(760, 700, 96, 96, PixelFormats.Pbgra32);
                imagen.Render(vista);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(imagen));
                using (FileStream fichero = File.Create(Path.Combine(Path.GetTempPath(), "novedades-invitados.png")))
                {
                    png.Save(fichero);
                }

                Assert.AreEqual(4, Casillas(vista).Count(c => c.DataContext is InvitableItem && c.IsVisibleEnElArbol()), "Alfredo y Laura en los dos");
            });
        }

        private static IEnumerable<System.Windows.Controls.CheckBox> Casillas(DependencyObject raiz)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(raiz, i);
                if (hijo is System.Windows.Controls.CheckBox casilla)
                {
                    yield return casilla;
                }
                foreach (var otra in Casillas(hijo))
                {
                    yield return otra;
                }
            }
        }

        private static void EnSTA(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }
    }

    internal static class ArbolVisualExtensiones
    {
        /// <summary>Ha tenido sitio en el layout (sin ventana, IsVisible es siempre false).</summary>
        public static bool IsVisibleEnElArbol(this UIElement elemento) => elemento.RenderSize.Width > 0 && elemento.RenderSize.Height > 0;
    }
}

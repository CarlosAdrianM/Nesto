using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): la pantalla de la barra se puede llamar encima de las pestañas abiertas (Ctrl+K o la lupa),
    /// como una pestaña nueva del navegador, y se esconde con Esc con la barra vacía, al abrir algo o al cambiar de pestaña. Sin
    /// pestañas, como siempre: a la vista y Esc no la esconde. Quien no puede usar el asesor conserva el Ctrl+K de siempre.
    /// </summary>
    [TestClass]
    public class LlamadaPantallaAsesorTests
    {
        private sealed class Ventana
        {
            public int Pestanas { get; set; }
            public LlamadaPantallaAsesor Llamada { get; }
            public List<AccionPantallaAsesor> Acciones { get; } = new List<AccionPantallaAsesor>();

            public Ventana(bool montada = true)
            {
                Llamada = new LlamadaPantallaAsesor(() => Pestanas);
                Llamada.AccionPedida += a => Acciones.Add(a);
                if (montada)
                {
                    Llamada.Montar();
                }
            }

            public void CtrlK() => Llamada.BuscarCommand.Execute(null);
        }

        [TestMethod]
        public void SinPestanas_SeVeSiempre_CtrlKSoloEnfoca_YEscNoLaEsconde()
        {
            var v = new Ventana();
            Assert.IsTrue(v.Llamada.Visible);

            v.CtrlK();
            Assert.AreEqual(AccionPantallaAsesor.Enfocar, v.Acciones.Single());
            Assert.IsTrue(v.Llamada.Visible);

            Assert.AreEqual(AccionPantallaAsesor.Nada, v.Llamada.Cerrar());
            Assert.IsTrue(v.Llamada.Visible);
        }

        [TestMethod]
        public void ConPestanas_CtrlKLaEnsena_YOtraVezLaEsconde()
        {
            var v = new Ventana { Pestanas = 1 };
            Assert.IsFalse(v.Llamada.Visible, "Con pestañas, escondida");

            v.CtrlK();
            Assert.IsTrue(v.Llamada.Visible);
            v.CtrlK();
            Assert.IsFalse(v.Llamada.Visible);
            CollectionAssert.AreEqual(new[] { AccionPantallaAsesor.Ensenar, AccionPantallaAsesor.Esconder }, v.Acciones);
        }

        [TestMethod]
        public void LaLupa_EsLoMismoQueCtrlK()
        {
            var v = new Ventana { Pestanas = 2 };
            Assert.AreEqual(AccionPantallaAsesor.Ensenar, v.Llamada.Conmutar());
            Assert.IsTrue(v.Llamada.Visible);
            Assert.AreEqual(AccionPantallaAsesor.Esconder, v.Llamada.Conmutar());
            Assert.IsFalse(v.Llamada.Visible);
        }

        [TestMethod]
        public void EscConLaBarraVacia_LaEsconde()
        {
            var v = new Ventana { Pestanas = 1 };
            v.CtrlK();

            Assert.AreEqual(AccionPantallaAsesor.Esconder, v.Llamada.Cerrar());
            Assert.IsFalse(v.Llamada.Visible);
            Assert.AreEqual(AccionPantallaAsesor.Nada, v.Llamada.Cerrar(), "Ya escondida: nada");
        }

        [TestMethod]
        public void AbrirOCambiarDePestana_LaEsconde_YSinPestanasVuelveASalir()
        {
            var v = new Ventana { Pestanas = 1 };
            v.CtrlK();

            v.Pestanas = 2;
            v.Llamada.PestanasCambiadas();
            Assert.IsFalse(v.Llamada.Visible, "Se abre una pestaña");

            v.CtrlK();
            v.Llamada.PestanasCambiadas(); // se elige otra
            Assert.IsFalse(v.Llamada.Visible, "Se elige otra pestaña");

            v.Pestanas = 0;
            v.Llamada.PestanasCambiadas();
            Assert.IsTrue(v.Llamada.Visible, "Sin pestañas, a la vista como siempre");
        }

        [TestMethod]
        public void AbrirUnResultadoSinPestanaNueva_LaEscondeIgual()
        {
            var v = new Ventana { Pestanas = 1 };
            v.CtrlK();

            Assert.AreEqual(AccionPantallaAsesor.Esconder, v.Llamada.ResultadoAbierto(), "P. ej. un vídeo en el navegador");
            Assert.IsFalse(v.Llamada.Visible);
        }

        [TestMethod]
        public void SinElAsesor_CtrlKEsElDeSiempre_YConLaCintaNoHaceNada()
        {
            var v = new Ventana(montada: false) { Pestanas = 1 };
            Assert.IsFalse(v.Llamada.Visible);
            Assert.IsFalse(v.Llamada.BuscarCommand.CanExecute(null), "Con la cinta, Ctrl+K no hace nada (como antes)");
            v.CtrlK();
            Assert.AreEqual(0, v.Acciones.Count);

            var panel = new AsesorViewModelsTests.Comando();
            v.Llamada.AtajoDeSiempre = panel;
            Assert.IsTrue(v.Llamada.BuscarCommand.CanExecute(null));
            v.CtrlK();
            Assert.AreEqual(1, panel.Ejecuciones, "Con el menú lateral, la búsqueda del panel");
            Assert.AreEqual(0, v.Acciones.Count);
            Assert.IsFalse(v.Llamada.Visible);
        }

        [TestMethod]
        public void ConElAsesor_CtrlKYaNoEsElDelPanel()
        {
            var v = new Ventana { Pestanas = 1 };
            var panel = new AsesorViewModelsTests.Comando();
            v.Llamada.AtajoDeSiempre = panel;

            v.CtrlK();

            Assert.AreEqual(0, panel.Ejecuciones);
            Assert.IsTrue(v.Llamada.Visible);
        }

        #region La barra: Esc y avisos a la ventana

        private static InicioAsesorViewModel Barra(IServicioNavegacion navegacion = null)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            return new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), navegacion ?? A.Fake<IServicioNavegacion>(),
                () => CatalogoMenu.Vacio, null, null, (ms, ct) => Task.CompletedTask);
        }

        [TestMethod]
        public void Barra_EscConTexto_SoloLimpia_YConLaBarraVaciaPideCerrar()
        {
            InicioAsesorViewModel vm = Barra();
            int cerrar = 0;
            vm.CerrarPedido += (s, e) => cerrar++;
            vm.Texto = "crema";

            vm.Escape();
            Assert.AreEqual(string.Empty, vm.Texto);
            Assert.IsFalse(vm.HaySugerencias);
            Assert.AreEqual(0, cerrar, "El primer Esc solo limpia");

            vm.Escape();
            Assert.AreEqual(1, cerrar, "Con la barra vacía, pide cerrar");
        }

        [TestMethod]
        public void Barra_AlAbrirAlgo_AvisaALaVentana()
        {
            InicioAsesorViewModel vm = Barra();
            int abiertos = 0;
            vm.ResultadoAbierto += (s, e) => abiertos++;
            vm.Texto = "crema para piel seca";

            Assert.IsTrue(vm.Ejecutar());

            Assert.AreEqual(1, abiertos);
        }

        [TestMethod]
        public void Barra_SiNoSePuedeAbrir_NoAvisa()
        {
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            A.CallTo(() => navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).Throws(new InvalidOperationException("falla"));
            InicioAsesorViewModel vm = Barra(navegacion);
            int abiertos = 0;
            vm.ResultadoAbierto += (s, e) => abiertos++;
            vm.Texto = "crema";

            Assert.IsFalse(vm.Ejecutar());

            Assert.AreEqual(0, abiertos, "Con el error a la vista, la pantalla no se esconde");
        }

        [TestMethod]
        public void Barra_Preparar_LaDejaLimpia()
        {
            InicioAsesorViewModel vm = Barra();
            vm.Texto = "lo de antes";

            vm.Preparar();

            Assert.AreEqual(string.Empty, vm.Texto);
            Assert.IsFalse(vm.HaySugerencias);
            Assert.IsNull(vm.Error);
        }

        #endregion
    }
}

using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Cinta;
using Nesto.Infrastructure.Composicion;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Navegacion;
using Nesto.Infrastructure.Shared;
using Nesto.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Ribbon;
using System.Windows.Threading;

namespace Nesto.Tests
{
    /// <summary>
    /// Nesto#490 (4C.5, tramo 4): la prueba de arranque sombra. Hace el mismo arranque que la aplicación salvo la red y el
    /// <c>Show()</c> (contenedor, shell, <c>AlCrearShell</c>, los 13 módulos) y compara lo que sale con lo que salía con
    /// Prism: la cinta (pestañas, grupos, botones y el DataContext de cada uno), el orden en que los módulos ponen su
    /// menú, <c>MainRegion</c>, el DataContext de cada menú de la cinta y el ViewModel de cada vista y diálogo que se
    /// pide por su nombre.
    /// <para>
    /// Las listas de referencia se sacaron ejecutando esta misma prueba con el arranque de Prism (PrismApplication:
    /// Unity, el catálogo de módulos y el ModuleManager), antes de quitarlo. Si MS.DI elige otro constructor sin avisar
    /// (p. ej. <c>PedidoVentaMenuBar</c> con <c>New()</c> y <c>New(viewModel)</c>), el DataContext no coincide y falla.
    /// Comprobado a mano: con el menú de pedidos de venta creado por <c>New()</c> (ValidateOnBuild no protesta) fallan la
    /// de los menús (DataContext null) y la de la cinta (el botón «Pedidos» se queda con el ViewModel de la plantilla).
    /// </para>
    /// <para>
    /// Desde el tramo 4, el arranque es el de la aplicación (<see cref="ArranqueNesto"/>) sobre MS.DI con ValidateOnBuild.
    /// </para>
    /// <para>
    /// Se arranca una sola vez para toda la clase, en un hilo STA con una <see cref="System.Windows.Application"/> (la de
    /// Nesto, con sus recursos: sin ellos las vistas no encuentran sus estilos), y cada prueba mira una parte de lo que
    /// salió. Al terminar se deja el proceso sin Application, como lo esperan las demás pruebas.
    /// </para>
    /// </summary>
    [TestClass]
    public class ArranqueSombraTests
    {
        private static Resultado _resultado;
        private static Exception _errorAlArrancar;

        private sealed class Resultado
        {
            public List<string> Menus { get; } = new List<string>();
            public List<string> Cinta { get; } = new List<string>();
            public List<string> Vistas { get; } = new List<string>();
            public List<string> Dialogos { get; } = new List<string>();
            public bool MainRegionRegistrada { get; set; }
            public bool MainRegionEsLaDelShell { get; set; }
            // Nesto#490 (panel lateral, tramo 1): el catálogo del menú lateral que sale del arranque
            public List<string> Catalogo { get; } = new List<string>();
            public List<string> FuentesYComandosDistintos { get; } = new List<string>();
            public List<string> SinMapear { get; } = new List<string>();
            public List<string> MenuAplicacion { get; } = new List<string>();
            public bool CatalogoEsElDelServicio { get; set; }
            // Y el menú lateral montado sobre el shell de verdad (como con NavegacionLateral = "1")
            public List<string> PanelMontado { get; } = new List<string>();
            public List<string> BandaBloqueo { get; } = new List<string>();
            // Buscador asesor (18/12/26): la pantalla de la barra llamada encima de las pestañas
            public List<string> PantallaAsesor { get; } = new List<string>();
            public List<string> AtajoConCinta { get; } = new List<string>();
        }

        private sealed class Arranque
        {
            public IResolutorNesto Resolutor { get; set; }
            public Window Shell { get; set; }
            public RegionesDelShell Regiones { get; set; }
            public List<UIElement> MenusEnLaCinta { get; } = new List<UIElement>();
            public List<string> Vistas { get; } = new List<string>();
            public List<string> Dialogos { get; } = new List<string>();
        }

        /// <summary>La cinta de verdad (la de MainWindow), apuntando además qué menú llega y en qué orden.</summary>
        private sealed class CintaQueApunta : IServicioCinta
        {
            private readonly IServicioCinta _real;
            private readonly List<UIElement> _menus;

            public CintaQueApunta(IServicioCinta real, List<UIElement> menus)
            {
                _real = real;
                _menus = menus;
            }

            public void AnadirMenu(UIElement menu)
            {
                _menus.Add(menu);
                _real.AnadirMenu(menu);
            }

            public CatalogoMenu Completar() => _real.Completar();

            public CatalogoMenu Catalogo => _real.Catalogo;
        }

        private sealed class ApiQueNoContesta : System.Net.Http.HttpMessageHandler
        {
            protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(
                System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
                => new System.Threading.Tasks.TaskCompletionSource<System.Net.Http.HttpResponseMessage>().Task;
        }

        /// <summary>Solo apunta los nombres de las vistas y de los diálogos (para saber qué hay que resolver).</summary>
        private sealed class RegistroQueApunta : RegistroNestoBase
        {
            private readonly Arranque _arranque;

            public RegistroQueApunta(Arranque arranque)
            {
                _arranque = arranque;
            }

            public override void Transitorio(Type servicio, Type implementacion) { }
            public override void Singleton(Type servicio, Type implementacion) { }
            public override void Singleton(Type servicio, Func<IResolutorNesto, object> fabrica) { }
            public override void Instancia(Type servicio, object instancia) { }
            public override void Vista(string nombre, Type tipoVista) => _arranque.Vistas.Add(nombre);
            public override void Dialogo(string nombre, DialogoRegistrado dialogo) => _arranque.Dialogos.Add(nombre);
        }

        [ClassInitialize]
        public static void ClassInitialize(TestContext _)
        {
            var hilo = new Thread(() =>
            {
                try
                {
                    // Como en la aplicación, lo que sigue a un await vuelve al hilo de la interfaz. Aquí ese dispatcher no
                    // se llega a ejecutar: las cargas que las vistas lanzan al crearse (contra la API falsa) se quedan a
                    // medias en lugar de tirar el proceso desde un async void.
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    _resultado = ArrancarYMirar();
                }
                catch (Exception ex)
                {
                    _errorAlArrancar = ex;
                }
                finally
                {
                    QuitarApplication();
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            if (!hilo.Join(TimeSpan.FromMinutes(3)))
            {
                _errorAlArrancar = new TimeoutException("El arranque sombra no terminó en 3 minutos (¿una ventana modal o una espera síncrona?)");
            }
        }

        private static Resultado ArrancarYMirar()
        {
            // Sin esto, las imágenes de los XAML del exe con rutas relativas (images/cliente.png) se buscarían en el
            // ensamblado de vstest (la otra clase de pruebas lo fija igual; aquí se cambia por debajo si ya estaba fijado)
            typeof(System.Windows.Application)
                .GetField("_resourceAssembly", BindingFlags.NonPublic | BindingFlags.Static)
                ?.SetValue(null, typeof(MenuBarView).Assembly);

            // La Application de Nesto, sin Run (no hay OnStartup): solo para tener sus recursos (Dictionary.xaml)
            var aplicacion = new Nesto.Views.Application();
            aplicacion.InitializeComponent();

            Arranque arranque = Arrancar();
            var resultado = new Resultado();
            foreach (FrameworkElement menu in arranque.MenusEnLaCinta.Cast<FrameworkElement>())
            {
                resultado.Menus.Add($"{menu.GetType().Name} | {NombreDelTipo(menu.DataContext)}");
            }
            resultado.Cinta.AddRange(VolcarCinta(((IMainWindow)arranque.Shell).mainRibbon));
            resultado.MainRegionRegistrada = arranque.Regiones.GestorShell.Contiene("MainRegion");
            resultado.MainRegionEsLaDelShell = ReferenceEquals(GestorRegiones.GetGestor(arranque.Shell), arranque.Regiones.GestorShell);
            MirarCatalogo(arranque, resultado);
            MirarAtajoConCinta(arranque, resultado);
            using (Contenedor.Sustituir(arranque.Resolutor))
            {
                foreach (string nombre in arranque.Vistas)
                {
                    try
                    {
                        object vista = arranque.Resolutor.ResolverVista(nombre);
                        resultado.Vistas.Add($"{nombre} | {vista.GetType().Name} | {NombreDelTipo((vista as FrameworkElement)?.DataContext)}");
                    }
                    catch (Exception ex)
                    {
                        resultado.Vistas.Add($"{nombre} | ERROR {ex.GetType().Name}: {ex.Message}");
                    }
                }
                foreach (string nombre in arranque.Dialogos)
                {
                    try
                    {
                        FrameworkElement dialogo = ControlesUsuario.Dialogs.RegistroDialogos.CrearDialogo(arranque.Resolutor, nombre);
                        resultado.Dialogos.Add($"{nombre} | {dialogo.GetType().Name} | {NombreDelTipo(dialogo.DataContext)}");
                    }
                    catch (Exception ex)
                    {
                        resultado.Dialogos.Add($"{nombre} | ERROR {ex.GetType().Name}: {ex.Message}");
                    }
                }
            }
            // Lo último, porque carga WPF-UI: el menú lateral sobre el shell de verdad, como con el piloto encendido
            MirarPanelMontado(arranque, resultado);
            // Buscador asesor: después del panel (el Ctrl+K de siempre ya está montado)
            MirarPantallaAsesor(arranque, resultado);
            // La banda del aviso de bloqueos, en la ventana de verdad
            MirarBandaBloqueo(arranque, resultado);
            return resultado;
        }

        // Nesto#490 (panel lateral, tramo 1): el catálogo que deja InicializarModulos (IServicioCinta.Completar), comparado
        // con los botones de la cinta: el mismo DataContext (Fuente) y el MISMO ICommand, elemento a elemento
        private static void MirarCatalogo(Arranque arranque, Resultado resultado)
        {
            IServicioCinta servicio = arranque.Resolutor.Resolver<IServicioCinta>();
            CatalogoMenu catalogo = servicio.Catalogo;
            resultado.CatalogoEsElDelServicio = catalogo != null && !ReferenceEquals(catalogo, CatalogoMenu.Vacio);
            if (catalogo == null)
            {
                return;
            }
            foreach (ElementoMenuBase elemento in catalogo.Elementos)
            {
                resultado.Catalogo.Add(NombreDelTipo(elemento.Fuente));
                var origen = elemento.Origen as FrameworkElement;
                if (!ReferenceEquals(origen?.DataContext, elemento.Fuente))
                {
                    resultado.FuentesYComandosDistintos.Add(elemento.Clave + ": Fuente distinta del DataContext de la cinta");
                }
                if (elemento is ElementoMenu boton && !ReferenceEquals(ComandoDeLaCinta(origen), boton.Comando))
                {
                    resultado.FuentesYComandosDistintos.Add(elemento.Clave + ": ICommand distinto del de la cinta");
                }
                // Sin bombear el dispatcher: el catálogo copia los Binding de la cinta con el DataContext como Source, así
                // que tiene el comando ya al completar (los de la cinta se activan después, a prioridad DataBind)
                if (elemento is ElementoMenu sinComando && sinComando.Comando == null)
                {
                    resultado.FuentesYComandosDistintos.Add(elemento.Clave + ": sin ICommand");
                }
            }
            resultado.SinMapear.AddRange(catalogo.SinMapear);
            resultado.MenuAplicacion.AddRange(catalogo.MenuAplicacion.Select(e => e.Titulo + " [" + NombreDelTipo(e.Fuente) + "]"));
        }

        // El ICommand que tendrá el botón de la cinta: el de su Binding, leído del DataContext (su Command aún no está
        // activado sin dispatcher) o, si no está enlazado, el que tenga
        private static object ComandoDeLaCinta(FrameworkElement boton)
        {
            // Sugerencia 1533: también el botón desplegable (su propio Command) y las entradas de su flecha (las de MenuItem)
            DependencyProperty propiedad = boton switch
            {
                RibbonSplitButton => RibbonSplitButton.CommandProperty,
                System.Windows.Controls.MenuItem => System.Windows.Controls.MenuItem.CommandProperty,
                _ => System.Windows.Controls.Primitives.ButtonBase.CommandProperty
            };
            var enlace = System.Windows.Data.BindingOperations.GetBinding(boton, propiedad);
            if (enlace == null)
            {
                return boton.GetValue(propiedad);
            }
            return boton.DataContext?.GetType().GetProperty(enlace.Path.Path)?.GetValue(boton.DataContext);
        }

        private static void MirarPanelMontado(Arranque arranque, Resultado resultado)
        {
            try
            {
                var ventana = (MainWindow)arranque.Shell;
                CatalogoMenu catalogo = arranque.Resolutor.Resolver<IServicioCinta>().Catalogo;
                PanelNavegacionLateral panel = ventana.MontarNavegacionLateral(catalogo,
                    new Nesto.Infrastructure.Menu.ConmutadorNavegacionLateral(() => "1"));
                Ribbon cinta = ((IMainWindow)ventana).mainRibbon;
                resultado.PanelMontado.Add("cinta " + cinta.Visibility);
                resultado.PanelMontado.Add("campana en la cinta: " + (cinta.HelpPaneContent != null));
                resultado.PanelMontado.Add("campana con su ViewModel: " + NombreDelTipo(ventana.CampanaNotificaciones.DataContext));
                resultado.PanelMontado.Add("campana en la cabecera: " + NombreDelTipo(ventana.CampanaNotificaciones.Parent));
                resultado.PanelMontado.Add("lupa a la vista sin el asesor: " + ventana.LupaVisible);
                resultado.PanelMontado.Add("items: " + panel.ItemsDeElementos.Count);
                resultado.PanelMontado.Add("pie: " + string.Join(", ", panel.ItemsDelPie.Select(i => i.Content)));
                resultado.PanelMontado.Add("WPF-UI en Application.Resources: " + System.Windows.Application.Current.Resources.MergedDictionaries
                    .Any(d => d.Source != null && d.Source.ToString().Contains("Wpf.Ui")));
                // Tramo 2: Ctrl+K en la ventana; sin el asesor, con el comando de la búsqueda del panel (buscador asesor: el
                // comando de la ventana decide al pulsarse y, sin el asesor, ejecuta el del panel)
                System.Windows.Input.KeyBinding atajo = ventana.AtajoBuscar;
                resultado.PanelMontado.Add("Ctrl+K: " + (atajo != null && ventana.InputBindings.Contains(atajo)
                    && atajo.Key == System.Windows.Input.Key.K && atajo.Modifiers == System.Windows.Input.ModifierKeys.Control
                    && ReferenceEquals(atajo.Command, ventana.LlamadaAsesor.BuscarCommand)
                    && ReferenceEquals(ventana.LlamadaAsesor.AtajoDeSiempre, panel.Buscador.ActivarCommand)
                    && atajo.Command.CanExecute(null)));
                CapturarPanel(panel);
                CapturarBusqueda(panel);
            }
            catch (Exception ex)
            {
                resultado.PanelMontado.Add("ERROR " + ex);
            }
        }

        // Buscador asesor (18/12/26): con la cinta y sin el asesor, el Ctrl+K de la ventana está pero no se puede ejecutar (la tecla
        // sigue su camino, como cuando no había atajo)
        private static void MirarAtajoConCinta(Arranque arranque, Resultado resultado)
        {
            try
            {
                var ventana = (MainWindow)arranque.Shell;
                System.Windows.Input.KeyBinding atajo = ventana.AtajoBuscar;
                resultado.AtajoConCinta.Add("en la ventana: " + (atajo != null && ventana.InputBindings.Contains(atajo)));
                resultado.AtajoConCinta.Add("se puede ejecutar: " + atajo?.Command.CanExecute(null));
                resultado.AtajoConCinta.Add("lupa a la vista: " + ventana.LupaVisible);
                atajo?.Command.Execute(null); // no hace nada ni lanza
                resultado.AtajoConCinta.Add("asesor montado: " + ventana.LlamadaAsesor.Montada);
            }
            catch (Exception ex)
            {
                resultado.AtajoConCinta.Add("ERROR " + ex);
            }
        }

        // Buscador asesor (18/12/26): la pantalla de la barra en la ventana de verdad, llamada encima de las pestañas. Las pestañas
        // entran y salen por la región MainRegion, como al navegar (vistas de mentira: un Border)
        private static void MirarPantallaAsesor(Arranque arranque, Resultado resultado)
        {
            List<string> r = resultado.PantallaAsesor;
            try
            {
                var ventana = (MainWindow)arranque.Shell;
                RegionNesto region = arranque.Regiones.GestorShell.Region("MainRegion");
                System.Windows.Input.ICommand ctrlK = ventana.AtajoBuscar.Command;
                Nesto.Modulos.Buscador.ViewModels.InicioAsesorViewModel barra = ventana.InicioAsesor;
                void Apuntar(string que) => r.Add(que + ": " + ventana.PantallaAsesorVisible);

                ventana.MontarPantallaAsesor();
                r.Add("lupa a la vista: " + ventana.LupaVisible);
                Apuntar("montada sin pestañas");
                r.Add("volver sin pestañas: " + (ventana.TextoVolverAPestana ?? "(no se ve)"));
                ctrlK.Execute(null);
                Apuntar("Ctrl+K sin pestañas (sigue)");
                barra.Escape();
                Apuntar("Esc sin pestañas (no se esconde)");

                var plantilla = new Border { DataContext = new { Titulo = "Plantilla Ventas" } };
                region.Anadir(plantilla);
                region.Activar(plantilla);
                Apuntar("abro la plantilla");
                barra.Texto = "búsqueda de antes";
                ctrlK.Execute(null);
                Apuntar("Ctrl+K con pestañas");
                r.Add("barra limpia al llamarla: " + (barra.Texto == string.Empty));
                r.Add("volver: " + ventana.TextoVolverAPestana);
                barra.Texto = "algo";
                barra.Escape();
                Apuntar("Esc con texto (solo limpia)");
                r.Add("texto tras Esc: «" + barra.Texto + "»");
                barra.Escape();
                Apuntar("Esc con la barra vacía");

                ctrlK.Execute(null);
                Apuntar("Ctrl+K");
                ctrlK.Execute(null);
                Apuntar("Ctrl+K otra vez (conmutador)");

                ctrlK.Execute(null);
                var ficha = new Border();
                region.Anadir(ficha);
                region.Activar(ficha);
                Apuntar("abro otra pestaña");

                ctrlK.Execute(null);
                region.Activar(plantilla);
                Apuntar("elijo otra pestaña");

                ctrlK.Execute(null);
                region.Quitar(ficha);
                region.Quitar(plantilla);
                Apuntar("cierro todas");
                barra.Escape();
                Apuntar("Esc sin pestañas");
            }
            catch (Exception ex)
            {
                r.Add("ERROR " + ex);
            }
        }

        // Aviso vertical de bloqueos (13/11/26): la banda de MainWindow está enlazada a su AvisoBloqueoViewModel, que escucha el
        // canal común (el que usa AvisoBloqueosHandler al ver la cabecera X-Nesto-Bloqueo). Aquí no hay Dispatcher en marcha
        // (vaciar la cola del shell de verdad deja colgada la prueba), así que se mira cómo está montada: a qué propiedad se
        // enlaza cada cosa y que esa propiedad existe. El comportamiento, en Infrastructure.Tests (AvisoBloqueosTests).
        private static void MirarBandaBloqueo(Arranque arranque, Resultado resultado)
        {
            try
            {
                var ventana = (MainWindow)arranque.Shell;
                var banda = (Border)ventana.FindName("BandaBloqueo");
                object vm = banda.DataContext;
                string Enlace(DependencyObject objeto, DependencyProperty propiedad)
                {
                    string ruta = System.Windows.Data.BindingOperations.GetBinding(objeto, propiedad)?.Path.Path;
                    return ruta + (ruta != null && vm.GetType().GetProperty(ruta) != null ? "" : " (NO EXISTE)");
                }
                var panel = (DockPanel)banda.Child;
                var boton = (Button)panel.Children[0];
                var textos = (StackPanel)panel.Children[1];

                resultado.BandaBloqueo.Add("ViewModel: " + NombreDelTipo(vm) + ", el de la ventana: " + ReferenceEquals(vm, ventana.AvisoBloqueo));
                resultado.BandaBloqueo.Add("fila " + Grid.GetRow(banda) + " de " + ((Grid)banda.Parent).RowDefinitions.Count + ", columnas " + Grid.GetColumnSpan(banda));
                resultado.BandaBloqueo.Add("sin aviso: " + banda.Visibility + ", visible: " + ventana.AvisoBloqueo.Visible);
                resultado.BandaBloqueo.Add("se ve con: " + Enlace(banda, UIElement.VisibilityProperty));
                resultado.BandaBloqueo.Add("título: " + Enlace(textos.Children[0], TextBlock.TextProperty) + " = " + ventana.AvisoBloqueo.Titulo);
                resultado.BandaBloqueo.Add("detalle: " + Enlace(textos.Children[1], TextBlock.TextProperty));
                resultado.BandaBloqueo.Add("botón: " + boton.Content + " → " + Enlace(boton, System.Windows.Controls.Primitives.ButtonBase.CommandProperty)
                    + ", coge el foco: " + (boton.Focusable || banda.Focusable));
            }
            catch (Exception ex)
            {
                resultado.BandaBloqueo.Add("ERROR " + ex);
            }
        }

        // Para verlo sin abrir Nesto: el panel abierto, con todas las secciones desplegadas (con lo que vería el usuario
        // de prueba, que no está en ningún grupo), en %TEMP%\panel-lateral-arranque.png. Nunca falla la prueba.
        private static void CapturarPanel(PanelNavegacionLateral panel)
        {
            try
            {
                panel.Navegacion.IsPaneOpen = true;
                foreach (var seccion in panel.ItemsDeSecciones.Values)
                {
                    seccion.IsExpanded = true;
                }
                var tamano = new Size(280, 2400);
                panel.Measure(tamano);
                panel.Arrange(new Rect(tamano));
                panel.UpdateLayout();
                var mapa = new System.Windows.Media.Imaging.RenderTargetBitmap(280, 2400, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                mapa.Render(panel);
                var codificador = new System.Windows.Media.Imaging.PngBitmapEncoder();
                codificador.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(mapa));
                string ruta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "panel-lateral-arranque.png");
                using (var fichero = System.IO.File.Create(ruta))
                {
                    codificador.Save(fichero);
                }
                Console.WriteLine("Captura: " + ruta);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Sin captura del panel: " + ex.Message);
            }
        }

        // Tramo 2: la búsqueda sobre el catálogo del arranque real, en %TEMP%\panel-lateral-busqueda.png (con lo que puede
        // usar el usuario de prueba). Nunca falla la prueba.
        private static void CapturarBusqueda(PanelNavegacionLateral panel)
        {
            try
            {
                foreach (var seccion in panel.ItemsDeSecciones.Values)
                {
                    seccion.IsExpanded = false;
                }
                panel.Navegacion.IsPaneOpen = true;
                panel.Buscador.Texto = "pedidos";
                Console.WriteLine("Búsqueda «pedidos»: " + string.Join(" | ", panel.Buscador.Resultados.Select(x => x.Ruta)));
                var tamano = new Size(300, 640);
                panel.Measure(tamano);
                panel.Arrange(new Rect(tamano));
                panel.UpdateLayout();
                var mapa = new System.Windows.Media.Imaging.RenderTargetBitmap(300, 640, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                mapa.Render(panel);
                var codificador = new System.Windows.Media.Imaging.PngBitmapEncoder();
                codificador.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(mapa));
                string ruta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "panel-lateral-busqueda.png");
                using (var fichero = System.IO.File.Create(ruta))
                {
                    codificador.Save(fichero);
                }
                Console.WriteLine("Captura: " + ruta);
                panel.Buscador.Texto = string.Empty;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Sin captura de la búsqueda: " + ex.Message);
            }
        }

        private static string NombreDelTipo(object objeto) => objeto?.GetType().Name ?? "null";

        // Las demás pruebas del proceso cuentan con que no hay Application (Application.Current es null)
        private static void QuitarApplication()
        {
            const BindingFlags estatico = BindingFlags.NonPublic | BindingFlags.Static;
            typeof(System.Windows.Application).GetField("_appInstance", estatico)?.SetValue(null, null);
            typeof(System.Windows.Application).GetField("_appCreatedInThisAppDomain", estatico)?.SetValue(null, false);
            if (System.Windows.Application.Current != null)
            {
                _errorAlArrancar ??= new InvalidOperationException("No se pudo quitar la Application de la prueba (¿cambió WPF por dentro?)");
            }
        }

        // Sin red: la configuración, el cliente de la API y la autenticación son fakes. La cinta, la de verdad.
        private static void RegistrarFakes(IRegistroNesto registro, Arranque arranque)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            _ = A.CallTo(() => configuracion.servidorAPI).Returns("http://localhost/NestoAPI-pruebas/");
            _ = A.CallTo(() => configuracion.usuario).Returns(@"NUEVAVISION\Pruebas");
            _ = A.CallTo(() => configuracion.UsuarioSinDominio).Returns("Pruebas");
            _ = A.CallTo(() => configuracion.LeerParametroSync(A<string>._, Parametros.Claves.AlmacenRuta)).Returns(Constantes.Sedes.ListaSedes.First().Codigo);
            registro.Instancia(configuracion);
            // La API no contesta nunca: lo que las vistas cargan al crearse se queda esperando, sin pasar por los avisos
            // de error (que abrirían ventanas modales y dejarían la prueba colgada)
            IClienteApiFactory api = A.Fake<IClienteApiFactory>();
            _ = A.CallTo(() => api.Crear()).ReturnsLazily(() => new System.Net.Http.HttpClient(new ApiQueNoContesta())
            {
                BaseAddress = new Uri("http://localhost/NestoAPI-pruebas/")
            });
            registro.Instancia(api);
            registro.Instancia(A.Fake<IServicioDialogos>());
            registro.Instancia(A.Fake<IServicioAutenticacion>());
            registro.Instancia(A.Fake<IServicioRegistroErrores>());
            registro.Singleton<IServicioCinta>(r => new CintaQueApunta(new ServicioCinta(r.Resolver<IMainWindow>().mainRibbon), arranque.MenusEnLaCinta));
        }

        // El arranque de la aplicación (ArranqueNesto, lo mismo que hace Application.OnStartup), con los fakes registrados
        // encima de todo y sin Show(). Hasta el tramo 4 aquí estaba el de PrismApplication.Initialize (Unity, CreateShell con
        // AlCrearShell y el ModuleManager de Prism), con el que se sacaron las listas de referencia.
        private static Arranque Arrancar()
        {
            var arranque = new Arranque();
            // Los nombres de las vistas y de los diálogos, para pedirlos todos después
            var apunta = new RegistroQueApunta(arranque);
            ComposicionNesto.Registrar(apunta);
            foreach (Type tipoModulo in ComposicionNesto.Modulos)
            {
                ((IModuloNesto)Activator.CreateInstance(ImplementacionDe(tipoModulo))).Registrar(apunta);
            }

            ArranqueNesto arranqueNesto = ArranqueNesto.Componer(registro => RegistrarFakes(registro, arranque));
            arranque.Resolutor = arranqueNesto.Resolutor;
            using (Contenedor.Sustituir(arranqueNesto.Resolutor))
            {
                arranque.Shell = arranqueNesto.CrearShell();
                arranque.Regiones = arranqueNesto.Resolutor.Resolver<RegionesDelShell>();
                arranqueNesto.InicializarModulos();
            }
            return arranque;
        }

        // El tipo que se crea para cada módulo del catálogo: el registrado para él en ComposicionNesto
        private static Type ImplementacionDe(Type tipoModulo)
        {
            var contenedor = new ContenedorMicrosoft();
            ComposicionNesto.Registrar(contenedor);
            return contenedor.Servicios.LastOrDefault(r => !r.IsKeyedService && r.ServiceType == tipoModulo)?.ImplementationType ?? tipoModulo;
        }

        private static Resultado ResultadoDelArranque()
        {
            if (_errorAlArrancar != null)
            {
                throw new AssertFailedException("El arranque sombra falló: " + _errorAlArrancar, _errorAlArrancar);
            }
            return _resultado;
        }

        [TestMethod]
        public void LosModulos_PonenSuMenuEnLaCinta_EnElOrdenDePrism_ConSuViewModel()
        {
            // El orden importa: los grupos y botones que se fusionan en la misma pestaña salen en el orden en que llegan
            CompararConPrism(MenusConPrism, ResultadoDelArranque().Menus, "menús de la cinta (menú | DataContext)");
        }

        [TestMethod]
        public void LaCinta_TieneLasMismasPestanasGruposYBotonesQueConPrism()
        {
            CompararConPrism(CintaConPrism, ResultadoDelArranque().Cinta, "cinta (tipo «texto» [DataContext])");
        }

        [TestMethod]
        public void ElCatalogoDelMenuLateral_TieneLosMismosBotonesYDataContextsQueLaCinta()
        {
            Resultado r = ResultadoDelArranque();
            Assert.IsTrue(r.CatalogoEsElDelServicio, "InicializarModulos no llamó a IServicioCinta.Completar()");
            // Los elementos de la cinta de referencia: lo que cuelga de un grupo (cuatro espacios), en el mismo orden
            // (y, sugerencia 1533, las entradas de la flecha de un botón desplegable, que el panel enseña como botones)
            var esperados = CintaConPrism
                .Where(l => (l.StartsWith("    ") && !l.StartsWith("     ")) || l.StartsWith("      RibbonMenuItem"))
                .Select(l => l.Substring(l.LastIndexOf('[') + 1).TrimEnd(']'))
                .ToList();
            CompararConPrism(esperados, r.Catalogo, "fuentes del catálogo del menú lateral (DataContext de cada elemento)");
            Assert.AreEqual(0, r.FuentesYComandosDistintos.Count, string.Join("\n", r.FuentesYComandosDistintos));
            Assert.AreEqual(0, r.SinMapear.Count,
                "Hay elementos de la cinta que no están en MapaMenuPorRol (han ido a «Otros»):\n" + string.Join("\n", r.SinMapear));
            CollectionAssert.AreEqual(new[] { "Parámetros [MenuBarViewModel]", "Novedades [MenuBarViewModel]" }, r.MenuAplicacion);
        }

        [TestMethod]
        public void ConElPilotoEncendido_LaCintaSeEsconde_LaCampanaVaALaCabecera_YElPanelLoTieneTodo()
        {
            Resultado r = ResultadoDelArranque();
            int botones = CintaConPrism.Count(l => l.StartsWith("    RibbonButton") || l.StartsWith("    RibbonSplitButton")
                || l.StartsWith("      RibbonMenuItem"));
            CollectionAssert.AreEqual(new[]
            {
                "cinta Collapsed",
                "campana en la cinta: False",
                "campana con su ViewModel: CampanaNotificacionesViewModel",
                "campana en la cabecera: DockPanel",
                "lupa a la vista sin el asesor: False",
                // Cada botón tiene su item y, además, «Opciones de los informes» (fechas e «Incluir Global») y los dos del pie
                "items: " + (botones + 1 + 2),
                "pie: Parámetros, Novedades",
                "WPF-UI en Application.Resources: False",
                "Ctrl+K: True",
            }, r.PanelMontado, string.Join("\n", r.PanelMontado));
        }

        [TestMethod]
        public void ConLaCintaYSinElAsesor_CtrlKNoHaceNada_YNoHayLupa()
        {
            CollectionAssert.AreEqual(new[]
            {
                "en la ventana: True",
                "se puede ejecutar: False",
                "lupa a la vista: False",
                "asesor montado: False",
            }, ResultadoDelArranque().AtajoConCinta, string.Join("\n", ResultadoDelArranque().AtajoConCinta));
        }

        [TestMethod]
        public void ConElAsesor_LaPantallaSeLlamaEncimaDeLasPestanas_YSeEscondeConEscOAlCambiarDePestana()
        {
            List<string> r = ResultadoDelArranque().PantallaAsesor;
            CollectionAssert.AreEqual(new[]
            {
                "lupa a la vista: True",
                "montada sin pestañas: True",
                "volver sin pestañas: (no se ve)",
                "Ctrl+K sin pestañas (sigue): True",
                "Esc sin pestañas (no se esconde): True",
                "abro la plantilla: False",
                "Ctrl+K con pestañas: True",
                "barra limpia al llamarla: True",
                "volver: ←  Volver a «Plantilla Ventas» (Esc)",
                "Esc con texto (solo limpia): True",
                "texto tras Esc: «»",
                "Esc con la barra vacía: False",
                "Ctrl+K: True",
                "Ctrl+K otra vez (conmutador): False",
                "abro otra pestaña: False",
                "elijo otra pestaña: False",
                "cierro todas: True",
                "Esc sin pestañas: True",
            }, r, string.Join("\n", r));
        }

        [TestMethod]
        public void LaBandaDelAvisoDeBloqueos_EstaEnLaVentanaPrincipal_EnlazadaASuViewModel_YSinAvisoNoSeVe()
        {
            Resultado r = ResultadoDelArranque();
            CollectionAssert.AreEqual(new[]
            {
                "ViewModel: AvisoBloqueoViewModel, el de la ventana: True",
                "fila 2 de 3, columnas 2",
                "sin aviso: Collapsed, visible: False",
                "se ve con: Visible",
                "título: Titulo = La base de datos está ocupada.",
                "detalle: Detalle",
                "botón: Cerrar → CerrarCommand, coge el foco: False",
            }, r.BandaBloqueo, string.Join("\n", r.BandaBloqueo));
        }

        [TestMethod]
        public void MainRegion_SeRegistraEnElGestorDelShell()
        {
            Resultado r = ResultadoDelArranque();
            Assert.IsTrue(r.MainRegionEsLaDelShell, "AlCrearShell no colgó el gestor de regiones del shell");
            Assert.IsTrue(r.MainRegionRegistrada, "MainRegion no está registrada en el gestor del shell");
        }

        [TestMethod]
        public void CadaVistaPorNombre_SeResuelveConSuViewModel()
        {
            CompararConPrism(VistasConPrism, ResultadoDelArranque().Vistas, "vistas por nombre (nombre | vista | DataContext)");
        }

        [TestMethod]
        public void CadaDialogo_SeCreaConSuViewModel()
        {
            CompararConPrism(DialogosConPrism, ResultadoDelArranque().Dialogos, "diálogos (nombre | vista | DataContext)");
        }

        private static void CompararConPrism(IReadOnlyList<string> conPrism, IReadOnlyList<string> ahora, string que)
        {
            var diferencias = new List<string>();
            int total = Math.Max(conPrism.Count, ahora.Count);
            for (int i = 0; i < total; i++)
            {
                string esperado = i < conPrism.Count ? conPrism[i] : "(nada)";
                string actual = i < ahora.Count ? ahora[i] : "(nada)";
                if (esperado != actual)
                {
                    diferencias.Add($"[{i}] con Prism: {esperado}\n     ahora:     {actual}");
                }
            }
            Assert.AreEqual(0, diferencias.Count,
                $"Las {que} no son las de Prism:\n{string.Join("\n", diferencias.Take(20))}\n\nTodo lo de ahora:\n{string.Join("\n", ahora)}");
        }

        // Las listas de referencia: las que salían con el arranque de Prism (23/10/26, antes de quitarlo)
        private static readonly string[] MenusConPrism =
        {
            "MenuBarView | MenuBarViewModel",
            "PlantillaVentaMenuBar | PlantillaVentaViewModel",
            "InventarioMenuBar | InventarioViewModel",
            "CarteraPagosMenuBar | CarteraPagosViewModel",
            "PedidoVentaMenuBar | PedidoVentaViewModel",
            "RapportsMenuBar | ListaRapportsViewModel",
            "CanalesExternosMenuBar | CanalesExternosMenuBarViewModel",
            "ProductoMenuBar | ProductoMenuBarViewModel",
            "ClienteMenuBar | CrearClienteViewModel",
            "PedidoCompraMenuBar | PedidoCompraViewModel",
            "CajasMenuBar | CajasMenuBarViewModel",
            "GanavisionesMenuBar | GanavisionesMenuBarViewModel",
            "OfertasCombinadasMenuBar | OfertasCombinadasMenuBarViewModel",
            "BuscadorMenuBar | BuscadorMenuBarViewModel", // Buscador asesor (18/12/26), después de la referencia de Prism
        };

        private static readonly string[] CintaConPrism =
        {
            "RibbonApplicationMenu «» [null]",
            "  RibbonApplicationMenuItem «_Parámetros» [MenuBarViewModel]",
            "  RibbonApplicationMenuItem «_Novedades» [MenuBarViewModel]",
            "RibbonTab «Clientes» [MenuBarViewModel]",
            "  RibbonGroup «Mantenimiento» [MenuBarViewModel]",
            "    RibbonButton «Ficha» [MenuBarViewModel]",
            "    RibbonButton «Alquileres» [MenuBarViewModel]",
            "    RibbonButton «Remesas» [MenuBarViewModel]",
            "    RibbonButton «Agencias» [MenuBarViewModel]",
            "    RibbonButton «Mant. agencias» [MenuBarViewModel]",
            "    RibbonButton «Mant. familias» [MenuBarViewModel]",
            "    RibbonButton «Crear Cliente» [CrearClienteViewModel]",
            "    RibbonButton «Importar leads de Meta» [CrearClienteViewModel]", // NestoAPI#623 corte 4, después de la referencia de Prism
            "    RibbonButton «NIF incorrectos» [CrearClienteViewModel]",
            "    RibbonButton «Códigos Postales» [CrearClienteViewModel]",
            "    RibbonButton «Horarios por revisar» [CrearClienteViewModel]", // Nesto#584, después de la referencia de Prism
            "  RibbonGroup «Ventas» [PlantillaVentaViewModel]",
            "    RibbonButton «Plantilla» [PlantillaVentaViewModel]",
            "    RibbonButton «Pedidos» [PedidoVentaViewModel]",
            "    RibbonButton «Pendientes de entregar» [PedidoVentaViewModel]", // Nesto#552, después de la referencia de Prism
            "    RibbonButton «Fecha en riesgo» [PedidoVentaViewModel]", // Nesto#546, después de la referencia de Prism
            "    RibbonButton «Autorizaciones» [PedidoVentaViewModel]", // Novedades 1258, después de la referencia de Prism
            "  RibbonGroup «Rapports» [ListaRapportsViewModel]",
            "    RibbonButton «Rapports» [ListaRapportsViewModel]",
            "    RibbonButton «Fichas sin contactar» [ListaRapportsViewModel]", // Sugerencia 1776, después de la referencia de Prism
            "  RibbonGroup «Documentos» [CrearClienteViewModel]",
            "    RibbonButton «Modelo 347» [CrearClienteViewModel]",
            "  RibbonGroup «Cartera» [CrearClienteViewModel]",
            "    RibbonButton «Extracto Cliente» [CrearClienteViewModel]",
            "  RibbonGroup «Eventos» [CrearClienteViewModel]",
            "    RibbonButton «Eventos» [CrearClienteViewModel]",
            "    RibbonButton «Señales de eventos» [CrearClienteViewModel]",
            "  RibbonGroup «Club» [CrearClienteViewModel]", // NestoAPI#918 corte 3, después de la referencia de Prism
            "    RibbonButton «Club Oro y Platino» [CrearClienteViewModel]", // NestoAPI#918 corte 3, después de la referencia de Prism
            "RibbonTab «Vendedores» [MenuBarViewModel]",
            "  RibbonGroup «Clientes» [MenuBarViewModel]",
            "    RibbonButton «Ficha» [MenuBarViewModel]",
            "    RibbonButton «Planes de Ventajas» [MenuBarViewModel]",
            "  RibbonGroup «Comisiones» [MenuBarViewModel]",
            "    RibbonButton «Comisiones» [MenuBarViewModel]",
            "RibbonTab «Herramientas» [MenuBarViewModel]",
            "  RibbonGroup «Contenido» [MenuBarViewModel]",
            "    RibbonButton «Videos» [MenuBarViewModel]",
            "  RibbonGroup «Recursos Humanos» [MenuBarViewModel]", // Nesto#616, después de la referencia de Prism
            "    RibbonButton «Festivos» [MenuBarViewModel]", // Nesto#616, después de la referencia de Prism
            "  RibbonGroup «Canales Externos» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Pedidos» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Pagos» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Facturas» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Cuadre facturas» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Productos» [CanalesExternosMenuBarViewModel]",
            "    RibbonButton «Poison Pills» [CanalesExternosMenuBarViewModel]",
            "RibbonTab «Informes» [MenuBarViewModel]",
            "  RibbonGroup «Vendedores Teléfono» [MenuBarViewModel]",
            "    RibbonButton «Rapport» [MenuBarViewModel]",
            "  RibbonGroup «Grupo de Empresas» [MenuBarViewModel]",
            "    RibbonSplitButton «Ventas» [MenuBarViewModel]", // sugerencia 1533 (desplegable), después de la referencia de Prism
            "      RibbonMenuItem «Resumen de ventas con Unión Láser aparte» [MenuBarViewModel]", // sugerencia 1533
            "  RibbonGroup «Informes de Control» [MenuBarViewModel]",
            "    RibbonButton «Pedidos» [MenuBarViewModel]",
            "  RibbonGroup «Inventario» [MenuBarViewModel]",
            "    RibbonButton «Inventario» [MenuBarViewModel]",
            "  RibbonGroup «Almacén» [MenuBarViewModel]",
            "    RibbonButton «Picking» [MenuBarViewModel]",
            "    RibbonButton «Packing» [MenuBarViewModel]",
            "  RibbonGroup «Ratios» [MenuBarViewModel]",
            "  RibbonGroup «Contabilidad» [MenuBarViewModel]",
            "    RibbonButton «Balance Pymes» [MenuBarViewModel]",
            "    RibbonButton «PyG Pymes» [MenuBarViewModel]",
            "    RibbonButton «Explotación por sedes» [MenuBarViewModel]", // 02/12/26, después de la referencia de Prism
            "    RibbonCheckBox «Incluir Global» [MenuBarViewModel]",
            "  RibbonGroup «Fechas» [MenuBarViewModel]",
            "    StackPanel «» [MenuBarViewModel]",
            "  RibbonGroup «Clientes» [ListaRapportsViewModel]", // Sugerencia 1795, después de la referencia de Prism
            "    RibbonButton «Fichas sin contactar» [ListaRapportsViewModel]", // Sugerencia 1795
            "    RibbonButton «Informe completo de clientes» [ListaRapportsViewModel]", // Sugerencia 1795
            "  RibbonGroup «Calidad» [CajasMenuBarViewModel]", // NestoAPI#914, después de la referencia de Prism
            "    RibbonButton «Tablero de KPI» [CajasMenuBarViewModel]", // NestoAPI#914, después de la referencia de Prism
            "RibbonTab «Productos» [InventarioViewModel]",
            "  RibbonGroup «Inventarios» [InventarioViewModel]",
            "    RibbonButton «Tienda» [InventarioViewModel]",
            "  RibbonGroup «Mantenimiento» [ProductoMenuBarViewModel]",
            "    RibbonButton «Ficha» [ProductoMenuBarViewModel]",
            "    RibbonButton «Extracto» [ProductoMenuBarViewModel]", // sugerencia 1482, después de la referencia de Prism
            "  RibbonGroup «Reposición» [ProductoMenuBarViewModel]",
            "    RibbonButton «Diarios» [ProductoMenuBarViewModel]",
            "    RibbonButton «Recibir» [ProductoMenuBarViewModel]",
            "    RibbonButton «Enviar» [ProductoMenuBarViewModel]",
            "    RibbonButton «Calendario» [ProductoMenuBarViewModel]",
            "    RibbonButton «Fechas de inventario» [ProductoMenuBarViewModel]", // NestoAPI#883, después de la referencia de Prism
            "    RibbonButton «» [ProductoMenuBarViewModel]",
            "  RibbonGroup «Tienda» [ProductoMenuBarViewModel]", // sugerencia 648, después de la referencia de Prism
            "    RibbonButton «Facturado en tienda» [ProductoMenuBarViewModel]",
            "  RibbonGroup «Almacén» [ProductoMenuBarViewModel]",
            "    RibbonButton «Etiquetas de hueco» [ProductoMenuBarViewModel]",
            "    RibbonButton «Muestras» [ProductoMenuBarViewModel]", // Nesto#650, después de la referencia de Prism
            "    RibbonButton «Recorrido» [ProductoMenuBarViewModel]", // Nesto#528, después de la referencia de Prism
            "    RibbonButton «Recogidas solicitadas» [ProductoMenuBarViewModel]", // Nesto#635, después de la referencia de Prism
            "    RibbonButton «Envíos internos» [ProductoMenuBarViewModel]", // sugerencia 1277, después de la referencia de Prism
            "    RibbonButton «Almacenes ficticios» [ProductoMenuBarViewModel]", // Nesto#651, después de la referencia de Prism
            "    RibbonButton «Unidades incompletas» [ProductoMenuBarViewModel]", // Nesto#653, después de la referencia de Prism
            "  RibbonGroup «Compras» [ProductoMenuBarViewModel]",
            "    RibbonButton «Propuestas de stock» [ProductoMenuBarViewModel]",
            "    RibbonButton «Cambiar estado» [ProductoMenuBarViewModel]", // Nesto#624, después de la referencia de Prism
            "    RibbonButton «Envíos por asignar» [ProductoMenuBarViewModel]", // Nesto#636, después de la referencia de Prism
            "  RibbonGroup «Asesor» [BuscadorMenuBarViewModel]", // Buscador asesor (18/12/26), después de la referencia de Prism
            "    RibbonButton «Asesor» [BuscadorMenuBarViewModel]", // Buscador asesor (18/12/26), después de la referencia de Prism
            "    RibbonButton «Gestión» [BuscadorMenuBarViewModel]", // Supervisión del asesor (18/12/26)
            "RibbonTab «Proveedores» [CarteraPagosViewModel]",
            "  RibbonGroup «Cartera Pagos» [CarteraPagosViewModel]",
            "    RibbonButton «Remesa» [CarteraPagosViewModel]",
            "  RibbonGroup «Pedidos» [PedidoCompraViewModel]",
            "    RibbonButton «Pedidos» [PedidoCompraViewModel]",
            "    RibbonButton «Extracto Proveedor» [PedidoCompraViewModel]", // Nesto#668, después de la referencia de Prism
            "  RibbonGroup «Facturas» [PedidoCompraViewModel]", // Nesto#660, después de la referencia de Prism
            "    RibbonButton «Factura de proveedor» [PedidoCompraViewModel]", // Nesto#660, después de la referencia de Prism
            "  RibbonGroup «Mantenimientos» [GanavisionesMenuBarViewModel]",
            "    RibbonButton «Ganavisiones» [GanavisionesMenuBarViewModel]",
            "    RibbonButton «Ofertas y descuentos» [OfertasCombinadasMenuBarViewModel]",
            "RibbonTab «Contabilidad» [CajasMenuBarViewModel]",
            "  RibbonGroup «Cajas» [CajasMenuBarViewModel]",
            "    RibbonButton «Cajas» [CajasMenuBarViewModel]",
            "    RibbonButton «Bancos» [CajasMenuBarViewModel]",
            "    RibbonButton «Mayor Cuenta» [CajasMenuBarViewModel]",
            "  RibbonGroup «Verifactu» [CajasMenuBarViewModel]",
            "    RibbonButton «Facturas Verifactu» [CajasMenuBarViewModel]",
            "  RibbonGroup «Cobros» [CajasMenuBarViewModel]",
            "    RibbonButton «Enlaces de pago» [CajasMenuBarViewModel]",
            "  RibbonGroup «Inmovilizados» [CajasMenuBarViewModel]", // 25/11/26, después de la referencia de Prism
            "    RibbonButton «Inmovilizados» [CajasMenuBarViewModel]", // 25/11/26, después de la referencia de Prism
            "  RibbonGroup «Proyectos» [CajasMenuBarViewModel]", // NestoAPI#901, después de la referencia de Prism
            "    RibbonButton «Proyectos» [CajasMenuBarViewModel]", // NestoAPI#901, después de la referencia de Prism
            "  RibbonGroup «Diario contable» [CajasMenuBarViewModel]", // Nesto#669, después de la referencia de Prism
            "    RibbonButton «Diario contable» [CajasMenuBarViewModel]", // Nesto#669, después de la referencia de Prism
        };

        private static readonly string[] VistasConPrism =
        {
            "PlantillaVentaView | PlantillaVentaView | PlantillaVentaViewModel",
            "InventarioView | InventarioView | InventarioViewModel",
            "DiferenciasInventarioView | DiferenciasInventarioView | DiferenciasInventarioViewModel", // Nesto#597, después de la referencia de Prism
            "CarteraPagosView | CarteraPagosView | CarteraPagosViewModel",
            "PedidoVentaView | PedidoVentaView | PedidoVentaViewModel",
            "DetallePedidoView | DetallePedidoView | DetallePedidoViewModel",
            "PendientesEntregarView | PendientesEntregarView | PendientesEntregarViewModel", // Nesto#628, después de la referencia de Prism
            "ListaRapportsView | ListaRapportsView | ListaRapportsViewModel",
            "RapportView | RapportView | RapportViewModel",
            "CanalesExternosPedidosView | CanalesExternosPedidosView | CanalesExternosPedidosViewModel",
            "CanalesExternosPagosView | CanalesExternosPagosView | CanalesExternosPagosViewModel",
            "CanalesExternosProductosView | CanalesExternosProductosView | CanalesExternosProductosViewModel",
            "CanalesExternosFacturasView | CanalesExternosFacturasView | CanalesExternosFacturasViewModel",
            "CanalesExternosCuadreFacturasView | CanalesExternosCuadreFacturasView | CanalesExternosCuadreFacturasViewModel",
            "PoisonPillsView | PoisonPillsView | PoisonPillsViewModel",
            "ProductoView | ProductoView | ProductoViewModel",
            "ReposicionView | ReposicionView | ReposicionViewModel",
            "VideosView | VideosView | VideosViewModel",
            "EtiquetasHuecoView | EtiquetasHuecoView | EtiquetasHuecoViewModel",
            "RecibirReposicionView | RecibirReposicionView | RecibirReposicionViewModel",
            "EnviarReposicionView | EnviarReposicionView | EnviarReposicionViewModel",
            "CalendarioReposicionesView | CalendarioReposicionesView | CalendarioReposicionesViewModel",
            "DiferenciasReposicionView | DiferenciasReposicionView | DiferenciasReposicionViewModel",
            "PropuestasStockView | PropuestasStockView | PropuestasStockViewModel",
            "FacturacionTiendaView | FacturacionTiendaView | FacturacionTiendaViewModel", // sugerencia 648, después de la referencia de Prism
            "CambiarEstadoProductosView | CambiarEstadoProductosView | CambiarEstadoProductosViewModel", // Nesto#624, después de la referencia de Prism
            "RecorridoAlmacenView | RecorridoAlmacenView | RecorridoAlmacenViewModel", // Nesto#528, después de la referencia de Prism
            "RecogidasSolicitadasView | RecogidasSolicitadasView | RecogidasSolicitadasViewModel", // Nesto#635, después de la referencia de Prism
            "EnviosInternosView | EnviosInternosView | EnviosInternosViewModel", // sugerencia 1277, después de la referencia de Prism
            "FechasInventarioView | FechasInventarioView | FechasInventarioViewModel", // NestoAPI#883, después de la referencia de Prism
            "EnviosProveedorPorAsignarView | EnviosProveedorPorAsignarView | EnviosProveedorPorAsignarViewModel", // Nesto#636, después de la referencia de Prism
            "ExtractoProductoView | ExtractoProductoView | ExtractoProductoViewModel", // sugerencia 1482, después de la referencia de Prism
            "BultosPendientesView | BultosPendientesView | BultosPendientesViewModel", // NestoAPI#880 corte 2, después de la referencia de Prism
            "MuestrasView | MuestrasView | MuestrasViewModel", // Nesto#650, después de la referencia de Prism
            "AlmacenesFicticiosView | AlmacenesFicticiosView | AlmacenesFicticiosViewModel", // Nesto#651, después de la referencia de Prism
            "ProductosIncompletosView | ProductosIncompletosView | ProductosIncompletosViewModel", // Nesto#653, después de la referencia de Prism
            "CrearClienteView | CrearClienteView | CrearClienteViewModel",
            "Modelo347View | Modelo347View | Modelo347ViewModel",
            "ExtractoClienteView | ExtractoClienteView | ExtractoClienteViewModel",
            "ClientesNifIncorrectosView | ClientesNifIncorrectosView | ClientesNifIncorrectosViewModel",
            "MantenimientoCodigosPostalesView | MantenimientoCodigosPostalesView | MantenimientoCodigosPostalesViewModel",
            "MantenimientoEventosView | MantenimientoEventosView | MantenimientoEventosViewModel",
            "SenalesEventosView | SenalesEventosView | SenalesEventosViewModel",
            "PedidosPromesaRiesgoView | PedidosPromesaRiesgoView | PedidosPromesaRiesgoViewModel", // Nesto#546, después de la referencia de Prism
            "AutorizacionesPedidoView | AutorizacionesPedidoView | AutorizacionesPedidoViewModel", // Novedades 1258, después de la referencia de Prism
            "ClubOroPlatinoView | ClubOroPlatinoView | ClubOroPlatinoViewModel", // NestoAPI#918 corte 3, después de la referencia de Prism
            "HorariosPorRevisarView | HorariosPorRevisarView | HorariosPorRevisarViewModel", // Nesto#584, después de la referencia de Prism
            "ImportarLeadsMetaView | ImportarLeadsMetaView | ImportarLeadsMetaViewModel", // NestoAPI#623 corte 4, después de la referencia de Prism
            "PedidoCompraView | PedidoCompraView | PedidoCompraViewModel",
            "DetallePedidoCompraView | DetallePedidoCompraView | DetallePedidoCompraViewModel",
            "ListaPedidosCompraView | ListaPedidosCompraView | ListaPedidosCompraViewModel",
            "ExtractoProveedorView | ExtractoProveedorView | ExtractoProveedorViewModel", // Nesto#668
            "FacturaProveedorView | FacturaProveedorView | FacturaProveedorViewModel", // Nesto#660
            "CajasView | CajasView | CajasViewModel",
            "BancosView | BancosView | BancosViewModel",
            "MayorCuentaView | MayorCuentaView | MayorCuentaViewModel",
            "FacturasPendientesVerifactuView | FacturasPendientesVerifactuView | FacturasPendientesVerifactuViewModel",
            "AuditoriaEnlacesPagoView | AuditoriaEnlacesPagoView | AuditoriaEnlacesPagoViewModel",
            "InmovilizadosView | InmovilizadosView | InmovilizadosViewModel", // 25/11/26, después de la referencia de Prism
            "ProyectosView | ProyectosView | ProyectosViewModel", // NestoAPI#901, después de la referencia de Prism
            "TableroKpiView | TableroKpiView | TableroKpiViewModel", // NestoAPI#914, después de la referencia de Prism
            "DiarioContableView | DiarioContableView | DiarioContableViewModel", // Nesto#669, después de la referencia de Prism
            "GanavisionesView | GanavisionesView | GanavisionesViewModel",
            "OfertasCombinadasView | OfertasCombinadasView | OfertasCombinadasViewModel",
            "AsesorView | AsesorView | AsesorViewModel", // Buscador asesor (18/12/26), después de la referencia de Prism
            "GestionAsesorView | GestionAsesorView | GestionAsesorViewModel", // Supervisión del asesor (18/12/26)
        };

        private static readonly string[] DialogosConPrism =
        {
            "ConfirmationDialog | ConfirmationDialog | ConfirmationDialogViewModel",
            "NotificationDialog | NotificationDialog | NotificationDialogViewModel",
            "InputAmountDialog | InputAmountDialog | InputAmountDialogViewModel",
            "InputTextDialog | InputTextDialog | InputTextDialogViewModel",
            "InputDateDialog | InputDateDialog | InputDateDialogViewModel",
            "ConfirmacionEscribiendoDialog | ConfirmacionEscribiendoDialog | ConfirmacionEscribiendoDialogViewModel", // Inventario (25/11/26)
            "MotivoObligatorioDialog | MotivoObligatorioDialog | MotivoObligatorioDialogViewModel", // 02/12/26 (descartar una reposición)
            "ConfirmacionCasillaDialog | ConfirmacionCasillaDialog | ConfirmacionCasillaDialogViewModel", // 02/12/26 (descartar una reposición)
            "DarPorEntregadoDialog | DarPorEntregadoDialog | DarPorEntregadoDialogViewModel", // Sugerencia 1560 (reparto propio)
            "CorreccionVideoProductoView | CorreccionVideoProductoView | CorreccionVideoProductoViewModel",
            "ActualizarControlesStockPopupView | ActualizarControlesStockPopupView | ActualizarControlesStockPopupViewModel",
            "SelectorProductoDuplicadoDialog | SelectorProductoDuplicadoDialog | SelectorProductoDuplicadoDialogViewModel",
            "NovedadesDialog | NovedadesDialog | NovedadesDialogViewModel",
            "ParametrosUsuarioDialog | ParametrosUsuarioDialog | ParametrosUsuarioDialogViewModel",
            "RevisionConceptoDialog | RevisionConceptoDialog | RevisionConceptoDialogViewModel",
            "MotivoCambioEstadoDialog | MotivoCambioEstadoDialog | MotivoCambioEstadoDialogViewModel", // Nesto#558
            "CambioSinAgenciaDialog | CambioSinAgenciaDialog | CambioSinAgenciaDialogViewModel", // Nesto#564
            "PruebaEntregaDialog | PruebaEntregaDialog | PruebaEntregaDialogViewModel", // Nesto#571
            "SeguimientoEnvioDialog | SeguimientoEnvioDialog | SeguimientoEnvioDialogViewModel", // Novedad 1743 (seguimiento dentro de Nesto)
            "ReenviarEnvioDialog | ReenviarEnvioDialog | ReenviarEnvioDialogViewModel", // NestoAPI#699 (Devueltos)
            "DireccionEntregaEnvioDialog | DireccionEntregaEnvioDialog | DireccionEntregaEnvioDialogViewModel", // Nesto#625 (NestoAPI#726)
            "EnviarPorCorreoDialog | EnviarPorCorreoDialog | EnviarPorCorreoDialogViewModel", // Nesto#563
            "FacturaeDialog | FacturaeDialog | FacturaeDialogViewModel", // Nesto#652 (Facturae para FACe)
            "ExcesoReposicionDialog | ExcesoReposicionDialog | ExcesoReposicionDialogViewModel", // Sugerencia 1429 (devolver exceso a Algete)
            "ApuntarGestionImpagoDialog | ApuntarGestionImpagoDialog | ApuntarGestionImpagoDialogViewModel", // NestoAPI#896 (gestión de un recibo)
            "AbonarEnvioDevueltoDialog | AbonarEnvioDevueltoDialog | AbonarEnvioDevueltoDialogViewModel", // Circuito de devoluciones (abonar escaneando)
            "CambiarDecisionEnvioDialog | CambiarDecisionEnvioDialog | CambiarDecisionEnvioDialogViewModel", // Circuito de devoluciones (cambiar decisión)
            "PerdidoAgenciaDialog | PerdidoAgenciaDialog | PerdidoAgenciaDialogViewModel", // Envío perdido por la agencia (17/12/26)
            "AparecidoEnvioPerdidoDialog | AparecidoEnvioPerdidoDialog | AparecidoEnvioPerdidoDialogViewModel", // Envío perdido: ha aparecido
            "ElegirEventoCursoDialog | ElegirEventoCursoDialog | ElegirEventoCursoDialogViewModel",
            "ElegirPedidoPendienteDialog | ElegirPedidoPendienteDialog | ElegirPedidoPendienteDialogViewModel",
            "ComprobacionesInventarioDialog | ComprobacionesInventarioDialog | ComprobacionesInventarioDialogViewModel", // Nesto#597
            "PickingPopupView | PickingPopupView | PickingPopupViewModel",
            "SugerenciasRutaPickingPopup | SugerenciasRutaPickingPopup | SugerenciasRutaPickingPopupViewModel",
            "QuitarPickingLineasPopup | QuitarPickingLineasPopup | QuitarPickingLineasPopupViewModel", // novedad 1146
            "FacturarRutasPopup | FacturarRutasPopup | FacturarRutasPopupViewModel",
            "ErroresFacturacionRutasPopup | ErroresFacturacionRutasPopup | ErroresFacturacionRutasPopupViewModel",
            "FacturarFinDeMesDialog | FacturarFinDeMesDialog | FacturarFinDeMesDialogViewModel", // NestoAPI#727
            "CopiarFacturaView | CopiarFacturaView | CopiarFacturaViewModel",
            "SelectorGrupoComisionDialog | SelectorGrupoComisionDialog | SelectorGrupoComisionDialogViewModel",
            "RetenerPedidoDialog | RetenerPedidoDialog | RetenerPedidoDialogViewModel", // NestoAPI#698
            "ConsultaReembolsoDialog | ConsultaReembolsoDialog | ConsultaReembolsoDialogViewModel", // Nesto#568 (NestoAPI#734)
            "PagoAPlazosDialog | PagoAPlazosDialog | PagoAPlazosDialogViewModel", // Nesto#640 (pago a plazos de un pedido)
            "FacturarLoServidoDialog | FacturarLoServidoDialog | FacturarLoServidoDialogViewModel", // Carlos 01/12/26 (facturar lo servido)
            "CopiarSeguimientosView | CopiarSeguimientosView | CopiarSeguimientosViewModel",
            "PeriodoInformeClientesDialog | PeriodoInformeClientesDialog | PeriodoInformeClientesDialogViewModel", // Sugerencia 1795
            "ElegirEventoDialog | ElegirEventoDialog | ElegirEventoDialogViewModel",
            "DesliquidarDialog | DesliquidarDialog | DesliquidarDialogViewModel", // Sugerencia 1714 (Desliquidar en el Extracto de Cliente)
            "InscribirEventoDialog | InscribirEventoDialog | InscribirEventoDialogViewModel",
            "AnunciarEventoDialog | AnunciarEventoDialog | AnunciarEventoDialogViewModel",
            "CursoACuponDialog | CursoACuponDialog | CursoACuponDialogViewModel", // Carlos 02/12/26 (pasar el curso a cupón con IVA)
            "CambiarFormaPagoDialog | CambiarFormaPagoDialog | CambiarFormaPagoDialogViewModel", // Sugerencia 1777 (cambiar la forma de pago de una inscripción)
            "NotificacionTelefonoView | NotificacionTelefonoView | NotificacionTelefonoViewModel",
            "NotaCobroDialog | NotaCobroDialog | NotaCobroDialogViewModel", // NestoAPI#786 (nota de cobro)
            "CambioFiscalPedidosDialog | CambioFiscalPedidosDialog | CambioFiscalPedidosDialogViewModel", // NestoAPI#876 (cambio de forma fiscal)
            "ElegirMovimientoProveedorDialog | ElegirMovimientoProveedorDialog | ElegirMovimientoProveedorDialogViewModel", // Nesto#668 («Liquidar con»)
            "ContabilizarHorasProyectoDialog | ContabilizarHorasProyectoDialog | ContabilizarHorasProyectoDialogViewModel", // Carlos 02/12/26 (horas de los cursos subvencionados)
            "ConcesionProyectoDialog | ConcesionProyectoDialog | ConcesionProyectoDialogViewModel", // Carlos 03/12/26 (concesión de los cursos subvencionados)
            "CosteProfesoraProyectoDialog | CosteProfesoraProyectoDialog | CosteProfesoraProyectoDialogViewModel", // Carlos 09/12/26 (coste de la profesora en nómina, NestoAPI#901 corte 2c)
            "PegarLineasDiarioDialog | PegarLineasDiarioDialog | PegarLineasDiarioDialogViewModel", // Nesto#669 (diario)
            "RepetirAsientoDialog | RepetirAsientoDialog | RepetirAsientoDialogViewModel", // Nesto#669 (diario)
            "CobroCajaDialog | CobroCajaDialog | CobroCajaDialogViewModel", // Nesto#645 (cobro en caja de la factura)
        };

        // La cinta, de arriba abajo: cada elemento con su tipo, su texto y el tipo de su DataContext (el ViewModel del
        // módulo que lo puso, que FusionCinta conserva al moverlo).
        private static IEnumerable<string> VolcarCinta(Ribbon cinta)
        {
            var lineas = new List<string>();
            if (cinta.ApplicationMenu != null)
            {
                Volcar(cinta.ApplicationMenu, 0, lineas);
            }
            if (cinta.QuickAccessToolBar != null)
            {
                Volcar(cinta.QuickAccessToolBar, 0, lineas);
            }
            foreach (object grupo in cinta.ContextualTabGroups)
            {
                lineas.Add("Contextual «" + Texto(grupo) + "»");
            }
            foreach (object elemento in cinta.Items)
            {
                Volcar(elemento, 0, lineas);
            }
            return lineas;
        }

        private static void Volcar(object elemento, int nivel, List<string> lineas)
        {
            lineas.Add($"{new string(' ', nivel * 2)}{elemento.GetType().Name} «{Texto(elemento)}» [{NombreDelTipo((elemento as FrameworkElement)?.DataContext)}]");
            if (elemento is ItemsControl itemsControl && elemento is not RibbonGallery)
            {
                foreach (object hijo in itemsControl.Items)
                {
                    Volcar(hijo, nivel + 1, lineas);
                }
            }
        }

        private static string Texto(object elemento)
        {
            object texto = elemento switch
            {
                RibbonButton b => b.Label,
                RibbonToggleButton t => t.Label,
                RibbonComboBox cb => cb.Label,
                RibbonMenuButton m => m.Label,
                RibbonCheckBox c => c.Label,
                RibbonTextBox tb => tb.Label,
                HeaderedItemsControl h => h.Header,
                HeaderedContentControl hc => hc.Header,
                FrameworkElement f => f.Name,
                _ => elemento.ToString()
            };
            return texto as string ?? texto?.ToString() ?? string.Empty;
        }
    }
}

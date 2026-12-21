using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace PedidoVentaTests
{
    /// <summary>
    /// Incidencia 1751 (21/12/26, Alberto en la tienda de Alcobendas): en la pestaña «Líneas» del detalle, tras meter la primera línea y
    /// pulsar Intro en «Cantidad», desaparecía la fila en blanco para añadir otra y ni Intro ni flecha abajo la devolvían. Intro en
    /// «Cantidad» abre la fila nueva (AddNew) en MoverASiguienteLineaProducto; la comprobación diferida de «línea vacía» que dejaba la
    /// confirmación de la fila anterior miraba un campo que ya apuntaba a esa fila nueva, la encontraba vacía y la quitaba de la colección
    /// en plena transacción: el DataGrid se quedaba con la fila de añadir oculta. Se prueba con la vista REAL en una ventana, en STA.
    /// </summary>
    [TestClass]
    public class FilaNuevaLineasVistaTests
    {
        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(int hilo, EnumVentanas cb, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
        private delegate bool EnumVentanas(IntPtr h, IntPtr p);

        private const int PESTANA_LINEAS = 3;
        private const int COLUMNA_CANTIDAD = 4;

        private sealed class Pantalla
        {
            public DetallePedidoViewModel Vm;
            public DetallePedidoView Vista;
            public Window Ventana;
            public DataGrid Grid;
            public readonly List<string> Cambios = new List<string>();
        }

        // Los selectores de la cabecera (forma de pago, plazos…) llaman a la API al cargarse y, sin servidor, sacan un MessageBox modal:
        // se cierran solos para que el test no se quede esperando.
        private static Timer CerrarMessageBoxes(int hiloNativo)
        {
            return new Timer(_ => EnumThreadWindows(hiloNativo, (h, p) =>
            {
                var sb = new System.Text.StringBuilder(64);
                _ = GetClassName(h, sb, 64);
                if (sb.ToString() == "#32770")
                {
                    _ = PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                }
                return true;
            }, IntPtr.Zero), null, 200, 200);
        }

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                using Timer cerrador = CerrarMessageBoxes(GetCurrentThreadId());
                using IDisposable contenedor = Contenedor.Sustituir(A.Fake<IResolutorNesto>()); // SelectorCliente lo pide al crearse desde XAML
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                Dispatcher.CurrentDispatcher.UnhandledException += (s, e) => e.Handled = true; // los selectores sin API
                OlvidarDiccionarioWpfUi();
                try { accion(); } catch (Exception ex) { error = ex; }
                finally
                {
                    OlvidarDiccionarioWpfUi();
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error is AssertInconclusiveException inconcluso)
            {
                throw inconcluso;
            }
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }

        /// <summary>
        /// La botonera del detalle fusiona <see cref="RecursosWpfUi.Diccionario"/>, uno para todo el proceso (en Nesto hay un solo hilo
        /// de interfaz). En los tests cada uno tiene su hilo STA y los pinceles de ese diccionario son del hilo que lo creó: se olvida
        /// antes y después de este test para que lo cree el suyo y el siguiente que lo use no reciba uno de un hilo ya cerrado.
        /// </summary>
        private static void OlvidarDiccionarioWpfUi()
            => typeof(RecursosWpfUi).GetField("_diccionario", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .SetValue(null, null);

        private static void Bombear()
        {
            var frame = new DispatcherFrame();
            var reloj = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(300) };
            reloj.Tick += (s, e) => { reloj.Stop(); frame.Continue = false; };
            reloj.Start();
            Dispatcher.PushFrame(frame);
        }

        private static Pantalla AbrirPedidoNuevoEnLineas()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarProducto(A<string>._, A<string>._, A<string>._, A<string>._, A<short>._))
                .ReturnsLazily(() => System.Threading.Tasks.Task.FromResult(new PedidoVentaModel.Producto
                {
                    producto = "43383", nombre = "PRODUCTO DE PRUEBA", precio = 258.66M, aplicarDescuento = true, iva = "G21"
                }));
            var p = new Pantalla
            {
                Vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio,
                    new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>())
            };
            p.Vm.pedido = new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 0, Lineas = new ObservableCollection<LineaPedidoVentaDTO>() });
            p.Vm.pedido.Lineas.CollectionChanged += (o, e) => p.Cambios.Add(e.Action.ToString());
            p.Vista = new DetallePedidoView(p.Vm);
            p.Ventana = new Window { Content = p.Vista, Width = 1400, Height = 900 };
            p.Ventana.Show();
            Bombear();
            ((TabControl)p.Vista.FindName("TabControl")).SelectedIndex = PESTANA_LINEAS; // como al entrar: cursor en Producto de la fila nueva
            Bombear();
            Bombear();
            p.Grid = (DataGrid)p.Vista.FindName("grdLineas");
            if (!p.Grid.IsLoaded && System.Windows.Application.Current != null && System.Windows.Application.Current.Dispatcher != Dispatcher.CurrentDispatcher)
            {
                // Otro test de este proceso (BotoneraDetallePedidoTests) ha creado la Application en SU hilo, ya cerrado: la vista no
                // llega a cargarse aquí. Es cosa del entorno de pruebas; este test se ejecuta solo (--filter) y entonces sí vale.
                Assert.Inconclusive("La vista no se carga con la Application de otro hilo de pruebas; ejecútelo solo: --filter FilaNuevaLineasVistaTests");
            }
            return p;
        }

        /// <summary>Producto con Intro (lo que hace el lector) y luego la cantidad de esa misma línea con Intro, como Alberto.</summary>
        private static void PrimeraLineaConCantidadEIntro(Pantalla p)
        {
            Escribir(p.Grid, "43383");
            Tecla(p.Grid, Key.Enter);
            Bombear();
            p.Grid.CurrentCell = new DataGridCellInfo(p.Grid.Items[0], p.Grid.Columns[COLUMNA_CANTIDAD]);
            _ = p.Grid.BeginEdit();
            Bombear();
            Escribir(p.Grid, "1");
            p.Cambios.Clear();
            Tecla(p.Grid, Key.Enter);
            Bombear();
            Bombear();
        }

        private static DataGridCell CeldaActual(DataGrid grid)
        {
            if (grid.CurrentCell.Column == null || grid.CurrentItem == null)
            {
                return null;
            }
            return grid.CurrentCell.Column.GetCellContent(grid.CurrentItem)?.Parent as DataGridCell;
        }

        private static void Escribir(DataGrid grid, string texto)
        {
            TextBox caja = Hijo<TextBox>(CeldaActual(grid));
            if (caja == null)
            {
                // Al entrar en la pestaña la vista ya abre la celda; si la ventana del test no tiene el foco (con otros tests a la
                // vez), se abre aquí como lo haría el usuario al escribir
                _ = grid.BeginEdit();
                Bombear();
                caja = Hijo<TextBox>(CeldaActual(grid));
            }
            Assert.IsNotNull(caja, $"La celda actual debería estar en edición: columna {grid.CurrentCell.Column?.Header}, fila {grid.Items.IndexOf(grid.CurrentItem)} de {grid.Items.Count}, " +
                $"añadiendo {((IEditableCollectionView)grid.Items).IsAddingNew}, celda {(CeldaActual(grid) == null ? "sin generar" : "generada")}, cargada {grid.IsLoaded}, visible {grid.IsVisible}, ventana {Window.GetWindow(grid)?.IsVisible}, " +
                $"pestaña {((TabControl)Window.GetWindow(grid)?.FindName("x"))?.SelectedIndex}, padre {VisualTreeHelper.GetParent(grid)?.GetType().Name}, app {System.Windows.Application.Current != null}");
            caja.Text = texto;
        }

        private static HwndSource _fuente;

        private static void Tecla(DataGrid grid, Key tecla)
        {
            _fuente ??= new HwndSource(new HwndSourceParameters("teclas"));
            UIElement destino = (UIElement)Hijo<TextBox>(CeldaActual(grid)) ?? (UIElement)CeldaActual(grid) ?? grid;
            foreach ((RoutedEvent previo, RoutedEvent evento) in new[] { (Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent), (Keyboard.PreviewKeyUpEvent, Keyboard.KeyUpEvent) })
            {
                var argsPrevio = new KeyEventArgs(Keyboard.PrimaryDevice, _fuente, 0, tecla) { RoutedEvent = previo };
                destino.RaiseEvent(argsPrevio);
                if (!argsPrevio.Handled)
                {
                    destino.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, _fuente, 0, tecla) { RoutedEvent = evento });
                }
                if (previo == Keyboard.PreviewKeyDownEvent)
                {
                    Bombear();
                }
            }
        }

        private static T Hijo<T>(DependencyObject padre) where T : DependencyObject
        {
            if (padre == null)
            {
                return null;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(padre); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(padre, i);
                if (hijo is T t)
                {
                    return t;
                }
                T r = Hijo<T>(hijo);
                if (r != null)
                {
                    return r;
                }
            }
            return null;
        }

        private static Visibility? VisibilidadFilaDeAnadir(DataGrid grid)
            => (grid.ItemContainerGenerator.ContainerFromItem(CollectionView.NewItemPlaceholder) as DataGridRow)?.Visibility;

        // Un solo test (un solo hilo de interfaz): con dos hilos STA en el mismo proceso los pinceles de los estilos compartidos fallan
        // al crear la segunda vista («SolidColorBrush inmovilizable»), que es cosa del test y no de la pantalla.
        [TestMethod]
        public void IntroEnCantidad_LaFilaNuevaSeQuedaAbiertaYSiSeDejaVaciaSeQuitaYVuelveLaDeAnadir()
        {
            EnSta(() =>
            {
                Pantalla p = AbrirPedidoNuevoEnLineas();

                PrimeraLineaConCantidadEIntro(p);

                var vista = (IEditableCollectionView)p.Grid.Items;
                CollectionAssert.DoesNotContain(p.Cambios, nameof(NotifyCollectionChangedAction.Remove), "La fila nueva no se quita en plena edición");
                Assert.IsTrue(vista.IsAddingNew, "Intro en Cantidad deja abierta la fila nueva");
                Assert.AreEqual(2, p.Vm.pedido.Lineas.Count, "La línea tecleada y la nueva, en blanco");
                Assert.AreSame(p.Vm.pedido.Lineas[1], vista.CurrentAddItem);
                Assert.AreEqual(1, p.Grid.Items.IndexOf(p.Grid.CurrentItem), "El cursor, en la fila nueva");
                Assert.AreEqual("43383", p.Vm.pedido.Lineas[0].Producto);

                // Y si se sale de la fila nueva sin escribir nada, se quita como siempre y la fila de añadir vuelve a verse
                Tecla(p.Grid, Key.Escape); // la vista confirma la fila (CancelEdit da problemas con las plantillas, #258)
                Bombear();
                Bombear();

                Assert.IsFalse(vista.IsAddingNew);
                Assert.AreEqual(1, p.Vm.pedido.Lineas.Count, "La fila nueva que se queda vacía se quita");
                Assert.AreEqual("43383", p.Vm.pedido.Lineas[0].Producto);
                Assert.AreEqual(Visibility.Visible, VisibilidadFilaDeAnadir(p.Grid), "Y la fila de añadir se ve");
                p.Ventana.Close();
            });
        }
    }
}

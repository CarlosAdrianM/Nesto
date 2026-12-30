using ControlesUsuario.Behaviors;
using Microsoft.Xaml.Behaviors;
using Nesto.Modulos.Buscador.ViewModels;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): la pestaña «Asesor». El código de aquí es solo de vista: bajar hasta el último turno, el
    /// foco en la caja, arrastrar tarjetas para ordenarlas y recoger el producto elegido en «¿Echa en falta algún producto?».
    /// Todo null-safe: la pestaña se puede cerrar en cualquier momento.
    /// </summary>
    public partial class AsesorView : UserControl
    {
        private const string FORMATO_TARJETA = "Nesto.Asesor.Tarjeta";
        private AsesorViewModel _suscrito;
        private Point? _inicioArrastre;

        public AsesorView()
        {
            InitializeComponent();
            DataContextChanged += (s, e) => Suscribir(e.NewValue as AsesorViewModel);
            Unloaded += (s, e) => Suscribir(null);
            PreviewTextInput += OnPreviewTextInput;
            Loaded += (s, e) =>
            {
                Suscribir(DataContext as AsesorViewModel);
                EnfocarCaja();
            };
        }

        public AsesorView(AsesorViewModel viewModel) : this()
        {
            DataContext = viewModel;
        }

        /// <summary>
        /// Atajos del trivial de la espera (S / N / ?), solo si no se está escribiendo en una caja de texto (allí son letras).
        /// </summary>
        private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            if (e == null || string.IsNullOrEmpty(e.Text) || e.OriginalSource is TextBox || _suscrito == null)
            {
                return;
            }
            if (_suscrito.AtajoTrivial(e.Text))
            {
                e.Handled = true;
            }
        }

        private void Suscribir(AsesorViewModel viewModel)
        {
            if (_suscrito == viewModel)
            {
                return;
            }
            if (_suscrito != null)
            {
                _suscrito.TurnoActualizado -= OnTurnoActualizado;
                _suscrito.FocoEnCajaPedido -= OnFocoEnCajaPedido;
                _suscrito.TrivialMostrado -= OnTrivialMostrado;
                _suscrito.VerificacionMostrada -= OnVerificacionMostrada;
            }
            _suscrito = viewModel;
            if (_suscrito != null)
            {
                _suscrito.TurnoActualizado += OnTurnoActualizado;
                _suscrito.FocoEnCajaPedido += OnFocoEnCajaPedido;
                _suscrito.TrivialMostrado += OnTrivialMostrado;
                _suscrito.VerificacionMostrada += OnVerificacionMostrada;
            }
        }

        private void OnFocoEnCajaPedido(object sender, EventArgs e) => EnfocarCaja();

        /// <summary>Con la caja desactivada, el foco a la propia vista para que lleguen S / N / ? (si no está ya en otra caja).</summary>
        private void OnTrivialMostrado(object sender, EventArgs e)
        {
            try
            {
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (IsLoaded && Keyboard.FocusedElement is not TextBox { IsEnabled: true })
                    {
                        Focusable = true;
                        FocusVisualStyle = null;
                        _ = Focus();
                    }
                }));
            }
            catch (Exception)
            {
                // Al desmontar: nada que enfocar
            }
        }

        /// <summary>
        /// La carta «¿Es correcta esta respuesta?»: arriba del todo y el foco en la carta (no en «Sí», que un Intro de más votaría); con el
        /// tabulador se va a sus enlaces y botones.
        /// </summary>
        private void OnVerificacionMostrada(object sender, EventArgs e)
        {
            Enfocar(CartaVerificacion);
        }

        /// <summary>La caja del motivo al salir y «Siguiente» al terminar: el teclado sigue donde toca.</summary>
        private void EnfocarAlMostrarse(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true)
            {
                Enfocar(sender as UIElement);
            }
        }

        private void Enfocar(UIElement elemento)
        {
            try
            {
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (IsLoaded && elemento != null && elemento.IsVisible)
                    {
                        _ = elemento.Focus();
                        // Con lo que lleva al lado (el contador y «Enviar»), que en una pantalla baja quedarían debajo
                        ((elemento as FrameworkElement)?.Parent as FrameworkElement ?? elemento as FrameworkElement)?.BringIntoView();
                    }
                }));
            }
            catch (Exception)
            {
                // El foco nunca rompe nada
            }
        }

        private void EnfocarCaja()
        {
            try
            {
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (CajaPregunta != null && CajaPregunta.IsVisible && CajaPregunta.IsEnabled)
                    {
                        _ = CajaPregunta.Focus();
                    }
                }));
            }
            catch (Exception)
            {
                // El foco nunca rompe nada
            }
        }

        /// <summary>Baja hasta el principio del turno nuevo (la pregunta y lo que se contesta), no hasta el final de las tarjetas.</summary>
        private void OnTurnoActualizado(object sender, TurnoAsesorViewModel turno)
        {
            try
            {
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (Desplazamiento == null || turno == null)
                    {
                        return;
                    }
                    FrameworkElement contenedor = BuscarContenedor(Desplazamiento, turno);
                    if (contenedor == null)
                    {
                        Desplazamiento.ScrollToEnd();
                        return;
                    }
                    Point arriba = contenedor.TransformToAncestor(Desplazamiento).Transform(new Point(0, 0));
                    Desplazamiento.ScrollToVerticalOffset(Math.Max(0, Desplazamiento.VerticalOffset + arriba.Y - 12));
                }));
            }
            catch (Exception)
            {
                // Desplazar nunca rompe nada
            }
        }

        private static FrameworkElement BuscarContenedor(DependencyObject raiz, object dato)
        {
            int hijos = VisualTreeHelper.GetChildrenCount(raiz);
            for (int i = 0; i < hijos; i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(raiz, i);
                if (hijo is ContentPresenter presentador && ReferenceEquals(presentador.Content, dato))
                {
                    return presentador;
                }
                FrameworkElement encontrado = BuscarContenedor(hijo, dato);
                if (encontrado != null)
                {
                    return encontrado;
                }
            }
            return null;
        }

        #region Arrastrar tarjetas para ordenarlas

        private void Tarjeta_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Solo desde zonas que no son botones ni cajas de texto
            _inicioArrastre = e.OriginalSource is DependencyObject origen && EsControlInteractivo(origen, sender as DependencyObject)
                ? null
                : e.GetPosition(null);
        }

        private void Tarjeta_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_inicioArrastre == null || e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement elemento
                || elemento.DataContext is not TarjetaOpcionViewModel tarjeta)
            {
                return;
            }
            Vector distancia = _inicioArrastre.Value - e.GetPosition(null);
            if (Math.Abs(distancia.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(distancia.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }
            _inicioArrastre = null;
            try
            {
                _ = DragDrop.DoDragDrop(elemento, new DataObject(FORMATO_TARJETA, tarjeta), DragDropEffects.Move);
            }
            catch (Exception)
            {
                // Arrastrar nunca rompe nada
            }
        }

        private void Tarjeta_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(FORMATO_TARJETA) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void Tarjeta_Drop(object sender, DragEventArgs e)
        {
            if (sender is not FrameworkElement destino || destino.DataContext is not TarjetaOpcionViewModel sobre
                || e.Data.GetData(FORMATO_TARJETA) is not TarjetaOpcionViewModel arrastrada || ReferenceEquals(sobre, arrastrada))
            {
                return;
            }
            TurnoAsesorViewModel turno = BuscarTurno(destino);
            if (turno == null || !turno.Tarjetas.Contains(sobre) || !turno.Tarjetas.Contains(arrastrada))
            {
                return;
            }
            turno.MoverTarjetaA(arrastrada, turno.Tarjetas.IndexOf(sobre));
            e.Handled = true;
        }

        private static TurnoAsesorViewModel BuscarTurno(DependencyObject desde)
        {
            DependencyObject actual = desde;
            while (actual != null)
            {
                if (actual is FrameworkElement fe && fe.DataContext is TurnoAsesorViewModel turno)
                {
                    return turno;
                }
                actual = VisualTreeHelper.GetParent(actual);
            }
            return null;
        }

        private static bool EsControlInteractivo(DependencyObject origen, DependencyObject hasta)
        {
            DependencyObject actual = origen;
            while (actual != null && actual != hasta)
            {
                if (actual is ButtonBase || actual is TextBoxBase || actual is ToggleButton)
                {
                    return true;
                }
                actual = actual is Visual || actual is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(actual)
                    : LogicalTreeHelper.GetParent(actual);
            }
            return false;
        }

        #endregion

        #region ¿Echa en falta algún producto?

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, EventHandler<AutocompleteSeleccionEventArgs>> _manejadores = new();

        private void CajaEnFalta_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox caja)
            {
                return;
            }
            CajaEnFalta_Unloaded(sender, e);
            EventHandler<AutocompleteSeleccionEventArgs> manejador = (s, args) => OnProductoEnFaltaElegido(caja, args);
            _manejadores.AddOrUpdate(caja, manejador);
            foreach (AutocompleteBehavior comportamiento in Comportamientos(caja))
            {
                comportamiento.ItemSeleccionado += manejador;
            }
        }

        private void CajaEnFalta_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox caja || !_manejadores.TryGetValue(caja, out EventHandler<AutocompleteSeleccionEventArgs> manejador))
            {
                return;
            }
            foreach (AutocompleteBehavior comportamiento in Comportamientos(caja))
            {
                comportamiento.ItemSeleccionado -= manejador;
            }
            _ = _manejadores.Remove(caja);
        }

        private static AutocompleteBehavior[] Comportamientos(TextBox caja)
            => caja == null ? Array.Empty<AutocompleteBehavior>() : Interaction.GetBehaviors(caja).OfType<AutocompleteBehavior>().ToArray();

        private void OnProductoEnFaltaElegido(TextBox caja, AutocompleteSeleccionEventArgs e)
        {
            if (e?.Item == null || caja?.DataContext is not TurnoAsesorViewModel turno)
            {
                return;
            }
            turno.AnadirEnFalta(e.Item.Id, e.Item.Texto);
            // La caja se queda limpia para el siguiente (después de que el comportamiento termine con ella)
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (caja != null)
                {
                    caja.Text = string.Empty;
                }
            }));
        }

        #endregion
    }
}

using Nesto.Modulos.Buscador.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Nesto.Modulos.Buscador.Views
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): el centro de la pantalla principal. Solo pinta y pasa las teclas al ViewModel (flechas,
    /// Intro, Esc). La ventana principal la enseña a quien puede usar el asesor y le pide el foco (<see cref="EnfocarBarra"/>).
    /// </summary>
    public partial class InicioAsesorView : UserControl
    {
        private RotacionTextoAyuda _rotacion;
        private Window _ventana;

        public InicioAsesorView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += OnIsVisibleChanged;
        }

        public InicioAsesorView(InicioAsesorViewModel viewModel) : this()
        {
            DataContext = viewModel;
        }

        private InicioAsesorViewModel ViewModel => DataContext as InicioAsesorViewModel;

        #region Rotación del texto de fondo

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SoltarRotacion(); // Loaded puede llegar más de una vez
            InicioAsesorViewModel vm = ViewModel;
            if (vm == null)
            {
                return;
            }
            _rotacion = vm.RotacionAyuda;
            _ventana = Window.GetWindow(this);
            if (_ventana != null)
            {
                _ventana.Activated += OnVentanaCambiada;
                _ventana.Deactivated += OnVentanaCambiada;
                _ventana.StateChanged += OnVentanaCambiada;
            }
            _rotacion.Enganchar(new TemporizadorDispatcher());
            ActualizarSeVe();
            _ = vm.CargarEjemplosAsync();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e) => SoltarRotacion();

        private void OnVentanaCambiada(object sender, EventArgs e) => ActualizarSeVe();

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                _rotacion?.Reiniciar(); // al volver a enseñarse, por el texto inicial
            }
            ActualizarSeVe();
        }

        private void ActualizarSeVe()
        {
            if (_rotacion != null)
            {
                _rotacion.SeVe = IsVisible && _ventana != null && _ventana.IsActive && _ventana.WindowState != WindowState.Minimized;
            }
        }

        /// <summary>Para y suelta el temporizador y los eventos de la ventana. No mira el DataContext (puede ser ya null).</summary>
        private void SoltarRotacion()
        {
            if (_ventana != null)
            {
                _ventana.Activated -= OnVentanaCambiada;
                _ventana.Deactivated -= OnVentanaCambiada;
                _ventana.StateChanged -= OnVentanaCambiada;
                _ventana = null;
            }
            if (_rotacion != null)
            {
                _rotacion.SeVe = false;
                _rotacion.Soltar();
                _rotacion = null;
            }
        }

        #endregion

        /// <summary>Pone el foco en la barra (al arrancar y al quedarse sin pestañas). Nunca lanza.</summary>
        public void EnfocarBarra()
        {
            try
            {
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (CajaBarra != null && CajaBarra.IsVisible)
                    {
                        _ = CajaBarra.Focus();
                        _ = Keyboard.Focus(CajaBarra);
                    }
                }));
            }
            catch (Exception)
            {
                // El foco nunca rompe nada
            }
        }

        private void CajaBarra_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            InicioAsesorViewModel vm = ViewModel;
            if (vm == null)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Down:
                    vm.Mover(+1);
                    VerElegida(vm);
                    e.Handled = true;
                    break;
                case Key.Up:
                    vm.Mover(-1);
                    VerElegida(vm);
                    e.Handled = true;
                    break;
                case Key.Right when Keyboard.Modifiers == ModifierKeys.None:
                    // Con la caja vacía la flecha derecha no hacía nada (Tab sí: salta al reto y a las demás tarjetas)
                    if (vm.AceptarEjemplo())
                    {
                        CajaBarra.CaretIndex = CajaBarra.Text.Length;
                        e.Handled = true;
                    }
                    break;
                case Key.Enter:
                    // 29/12/26: el soltar de este Intro no le llega a la pantalla que se abre (saltaba al campo siguiente)
                    ControlesUsuario.Behaviors.SoltarIntro.Tragar(this);
                    _ = vm.Ejecutar();
                    e.Handled = true;
                    break;
                case Key.Escape:
                    // Con algo escrito, limpia; con la barra vacía, pide cerrar la pantalla (si está encima de las pestañas)
                    vm.Escape();
                    e.Handled = true;
                    break;
            }
        }

        /// <summary>Con las flechas, la fila elegida a la vista (con los vídeos, en 1366 la lista no cabe entera). Nunca lanza.</summary>
        private void VerElegida(InicioAsesorViewModel vm)
        {
            try
            {
                if (vm.Seleccionada != null && ListaSugerencias?.ItemContainerGenerator.ContainerFromItem(vm.Seleccionada) is FrameworkElement fila)
                {
                    fila.BringIntoView();
                }
            }
            catch (Exception)
            {
                // Desplazar nunca rompe nada
            }
        }

        private void Borrar_Click(object sender, RoutedEventArgs e)
        {
            ViewModel?.Cancelar();
            EnfocarBarra();
        }
    }
}

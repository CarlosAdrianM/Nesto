using Microsoft.Win32;
using Nesto.Modulos.Buscador.ViewModels;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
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
                SystemEvents.SessionSwitch += OnSesionCambiada; // estático: se suelta al descargar la vista
            }
            _rotacion.Enganchar(new TemporizadorDispatcher());
            ActualizarSeVe();
            _ = vm.CargarEjemplosAsync();
            RecuperarFoco(); // al arrancar, si la ventana ya estaba activa cuando sale esta pantalla
        }

        private void OnUnloaded(object sender, RoutedEventArgs e) => SoltarRotacion();

        private void OnVentanaCambiada(object sender, EventArgs e)
        {
            ActualizarSeVe();
            RecuperarFoco();
        }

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
                SystemEvents.SessionSwitch -= OnSesionCambiada;
                DejarDeEsperarAlRaton();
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

        #region El foco al volver a Nesto (Carlos 30/12/26)

        /// <summary>Las pruebas no activan ninguna ventana de verdad (le quitarían el foco a quien esté trabajando).</summary>
        internal Func<Window, bool> EstaActiva { get; set; } = v => v.IsActive && v.WindowState != WindowState.Minimized;

        /// <summary>
        /// La ventana ha vuelto (Alt+Tab, restaurar, escritorio remoto): si toca, el foco a la barra. Después de que WPF devuelva el suyo,
        /// que si ya es una caja donde se escribía no se toca. Las reglas, en <see cref="ReglaFocoBuscador"/>. Nunca lanza.
        /// </summary>
        internal void RecuperarFoco()
        {
            try
            {
                if (_ventana == null || !IsVisible || !EstaActiva(_ventana))
                {
                    return;
                }
                _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(DecidirFoco));
            }
            catch (Exception)
            {
                // El foco nunca rompe nada
            }
        }

        private void DecidirFoco()
        {
            try
            {
                Window ventana = _ventana;
                if (ventana == null || CajaBarra == null)
                {
                    return; // descargada entretanto
                }
                DejarDeEsperarAlRaton();
                switch (ReglaFocoBuscador.Decidir(LeerSituacion(ventana)))
                {
                    case DecisionFoco.Tomar:
                        _ = CajaBarra.Focus();
                        _ = Keyboard.Focus(CajaBarra);
                        CajaBarra.Select(CajaBarra.Text.Length, 0); // lo escrito, sin seleccionar y con el cursor al final
                        break;
                    case DecisionFoco.EsperarAlRaton:
                        ventana.PreviewMouseUp += OnRatonSoltado;
                        break;
                }
            }
            catch (Exception)
            {
                // El foco nunca rompe nada
            }
        }

        private SituacionFoco LeerSituacion(Window ventana)
        {
            var foco = Keyboard.FocusedElement as DependencyObject;
            bool pulsado = Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed;
            return new SituacionFoco
            {
                PantallaVisible = IsVisible,
                VentanaActiva = EstaActiva(ventana),
                HayModal = ComponentDispatcher.IsThreadModal,
                FocoEnLaBarra = ReferenceEquals(foco, CajaBarra),
                EscribiendoEnOtraCaja = foco is UIElement { IsVisible: true, IsEnabled: true } caja && !ReferenceEquals(caja, CajaBarra)
                    && (caja is TextBoxBase || caja is PasswordBox),
                FocoEnOtraVentana = foco is System.Windows.Media.Visual visual && PresentationSource.FromVisual(visual) is PresentationSource suya
                    && !ReferenceEquals(suya, PresentationSource.FromVisual(ventana)),
                MenuAbierto = Mouse.Captured != null && !pulsado,
                RatonPulsado = pulsado
            };
        }

        private void OnRatonSoltado(object sender, MouseButtonEventArgs e)
        {
            DejarDeEsperarAlRaton();
            RecuperarFoco();
        }

        private void DejarDeEsperarAlRaton()
        {
            if (_ventana != null)
            {
                _ventana.PreviewMouseUp -= OnRatonSoltado;
            }
        }

        /// <summary>Volver por escritorio remoto o desbloquear puede no activar la ventana (ya lo estaba). Llega en otro hilo.</summary>
        private void OnSesionCambiada(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason is SessionSwitchReason.RemoteConnect or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.SessionUnlock)
            {
                try
                {
                    _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(RecuperarFoco));
                }
                catch (Exception)
                {
                    // Cerrándose: nada que enfocar
                }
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

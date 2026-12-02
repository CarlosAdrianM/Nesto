using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Circuito de devoluciones: «Abonar lo que ha vuelto» (ver <see cref="AbonarEnvioDevueltoDialogViewModel"/>). Solo el foco: el cuadro
    /// de lectura lo tiene al abrir y lo recupera al terminar de tocar una cantidad (Intro) o una casilla, para seguir leyendo.
    /// </summary>
    public partial class AbonarEnvioDevueltoDialog : UserControl
    {
        public AbonarEnvioDevueltoDialog()
        {
            InitializeComponent();
            Loaded += (s, e) => VolverALaLectura();
        }

        private void VolverALaLectura()
        {
            // Después de lo que esté haciendo WPF con el control que se acaba de tocar
            Dispatcher?.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (CuadroLectura != null && CuadroLectura.IsLoaded && CuadroLectura.IsEnabled)
                {
                    CuadroLectura.Focus();
                    Keyboard.Focus(CuadroLectura);
                }
            }));
        }

        private void CantidadVuelve_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
            {
                return;
            }
            (sender as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            e.Handled = true;
            VolverALaLectura();
        }

        private void CasillaNoVendible_Click(object sender, RoutedEventArgs e) => VolverALaLectura();
    }
}

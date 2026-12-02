using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario.Dialogs
{
    /// <summary>Confirmación con casilla (ver <see cref="ConfirmacionCasillaDialogViewModel"/>). Al abrirse, el foco va a la casilla (sin marcar).</summary>
    public partial class ConfirmacionCasillaDialog : UserControl
    {
        public ConfirmacionCasillaDialog()
        {
            InitializeComponent();
            Loaded += AlCargar;
            Unloaded += AlDescargar;
        }

        private void AlCargar(object sender, RoutedEventArgs e)
        {
            // La casilla con el foco: Espacio la marca (a propósito); Intro sigue siendo «Cancelar»
            CasillaConfirmacion?.Focus();
        }

        private void AlDescargar(object sender, RoutedEventArgs e)
        {
            Loaded -= AlCargar;
            Unloaded -= AlDescargar;
        }
    }
}

using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario.Dialogs
{
    /// <summary>Dar por entregado un envío del reparto propio (ver <see cref="DarPorEntregadoDialogViewModel"/>). El cursor empieza en el motivo.</summary>
    public partial class DarPorEntregadoDialog : UserControl
    {
        public DarPorEntregadoDialog()
        {
            InitializeComponent();
            Loaded += AlCargar;
            Unloaded += AlDescargar;
        }

        private void AlCargar(object sender, RoutedEventArgs e)
        {
            TextoMotivo?.Focus();
        }

        private void AlDescargar(object sender, RoutedEventArgs e)
        {
            Loaded -= AlCargar;
            Unloaded -= AlDescargar;
        }
    }
}

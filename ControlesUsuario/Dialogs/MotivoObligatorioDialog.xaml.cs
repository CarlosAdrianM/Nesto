using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario.Dialogs
{
    /// <summary>El motivo obligatorio (ver <see cref="MotivoObligatorioDialogViewModel"/>). Al abrirse, el cursor va al cuadro del motivo.</summary>
    public partial class MotivoObligatorioDialog : UserControl
    {
        public MotivoObligatorioDialog()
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

using System.Windows.Controls;

namespace Nesto.Modules.Producto.Views
{
    /// <summary>
    /// NestoAPI#913 (30/12/26): pestaña «Pasar a inmovilizado» de la ventana de Alquileres. El DataContext (PasarAInmovilizadoViewModel) lo
    /// pone la ventana que la incrusta.
    /// </summary>
    public partial class PasarAInmovilizadoView : UserControl
    {
        public PasarAInmovilizadoView()
        {
            InitializeComponent();
        }
    }
}

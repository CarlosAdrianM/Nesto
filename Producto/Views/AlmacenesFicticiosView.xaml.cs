using Nesto.Modules.Producto.ViewModels;
using System.Windows.Controls;

namespace Nesto.Modules.Producto.Views
{
    /// <summary>Nesto#651: la ventana «Almacenes ficticios». La lógica está en <see cref="AlmacenesFicticiosViewModel"/> (lee al llegar).</summary>
    public partial class AlmacenesFicticiosView : UserControl
    {
        public AlmacenesFicticiosView(AlmacenesFicticiosViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}

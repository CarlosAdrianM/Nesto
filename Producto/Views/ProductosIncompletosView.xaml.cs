using Nesto.Modules.Producto.ViewModels;
using System.Windows.Controls;

namespace Nesto.Modules.Producto.Views
{
    /// <summary>Nesto#653: la ventana «Unidades incompletas». La lógica está en <see cref="ProductosIncompletosViewModel"/> (lee al llegar).</summary>
    public partial class ProductosIncompletosView : UserControl
    {
        public ProductosIncompletosView(ProductosIncompletosViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}

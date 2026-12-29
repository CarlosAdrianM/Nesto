using Nesto.Modulos.PedidoCompra.ViewModels;
using System.Windows.Controls;

namespace Nesto.Modulos.PedidoCompra.Views
{
    /// <summary>Nesto#668: la ventana «Extracto de proveedor». La lógica está en <see cref="ExtractoProveedorViewModel"/>.</summary>
    public partial class ExtractoProveedorView : UserControl
    {
        public ExtractoProveedorView(ExtractoProveedorViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}

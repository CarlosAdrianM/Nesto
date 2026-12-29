using Nesto.Modulos.PedidoCompra.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace Nesto.Modulos.PedidoCompra.Views
{
    /// <summary>Nesto#660: la ventana «Factura de proveedor». La lógica está en <see cref="FacturaProveedorViewModel"/>; aquí, soltar el PDF.</summary>
    public partial class FacturaProveedorView : UserControl
    {
        public FacturaProveedorView(FacturaProveedorViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }

        // Preview: las casillas de texto rechazarían el fichero antes de que llegara a la ventana
        private void Vista_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        private void Vista_PreviewDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] rutas)
            {
                e.Handled = true;
                _ = (DataContext as FacturaProveedorViewModel)?.SoltarAsync(rutas);
            }
        }
    }
}

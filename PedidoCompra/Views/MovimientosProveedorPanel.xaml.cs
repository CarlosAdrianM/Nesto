using Nesto.Modulos.PedidoCompra.ViewModels;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nesto.Modulos.PedidoCompra.Views
{
    /// <summary>Nesto#668: la rejilla de los movimientos pendientes de un proveedor (ver <see cref="MovimientosProveedorViewModel"/>).</summary>
    public partial class MovimientosProveedorPanel : UserControl
    {
        public MovimientosProveedorPanel()
        {
            InitializeComponent();
        }

        // En la fila y no en la rejilla: así el doble clic en la cabecera o en la barra de desplazamiento no elige nada
        private void Fila_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ICommand elegir = (DataContext as MovimientosProveedorViewModel)?.ElegirCommand;
            if (elegir?.CanExecute(null) == true)
            {
                elegir.Execute(null);
            }
        }
    }
}

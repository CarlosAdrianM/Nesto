using Nesto.Modulos.Cajas.ViewModels;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nesto.Modulos.Cajas.Views
{
    /// <summary>Calidad: tablero de KPI (NestoAPI#914), solo lectura.</summary>
    public partial class TableroKpiView : UserControl
    {
        public TableroKpiView(TableroKpiViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }

        // Hay una tabla por indicador: la vista le pasa al ViewModel la fila elegida (null-safe: al desmontar no hay ViewModel).
        private void TablaKpi_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DataContext is TableroKpiViewModel vm && e?.AddedItems != null)
            {
                FilaValorKpi? fila = e.AddedItems.OfType<FilaValorKpi>().FirstOrDefault();
                if (fila != null)
                {
                    vm.FilaSeleccionada = fila;
                }
            }
        }

        // Las tablas van dentro de un ScrollViewer: la rueda del ratón sobre ellas mueve la página, no se la quedan.
        private void TablaKpi_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e == null || e.Handled || sender is not UIElement origen)
            {
                return;
            }
            e.Handled = true;
            var reenviado = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = origen
            };
            (System.Windows.Media.VisualTreeHelper.GetParent(origen) as UIElement)?.RaiseEvent(reenviado);
        }
    }
}

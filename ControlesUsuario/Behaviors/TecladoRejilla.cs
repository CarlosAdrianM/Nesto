using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Nesto#669 (Carlos): en un DataGrid, Intro termina la celda y pasa a la SIGUIENTE en la que se puede escribir (de la última, a la primera
    /// de la línea siguiente); Mayús+Intro, hacia atrás. Si se estaba escribiendo se sigue escribiendo, como con Tab. Salta las columnas ocultas
    /// y de solo lectura, las celdas deshabilitadas y las filas que no se ven.
    /// <code>&lt;DataGrid behaviors:TecladoRejilla.IntroPasaAlSiguienteCampo="True" …&gt;</code>
    /// Se mira el Intro en la CELDA y al subir: así antes lo ven la casilla y sus behaviors (elegir de la lista de sugerencias, cambiar el
    /// atajo por su fecha…) y después no lo ve el DataGrid, que además bajaría una fila.
    /// </summary>
    public static class TecladoRejilla
    {
        public static readonly DependencyProperty IntroPasaAlSiguienteCampoProperty =
            DependencyProperty.RegisterAttached("IntroPasaAlSiguienteCampo", typeof(bool), typeof(TecladoRejilla), new PropertyMetadata(false));
        public static bool GetIntroPasaAlSiguienteCampo(DependencyObject d) => (bool)d.GetValue(IntroPasaAlSiguienteCampoProperty);
        public static void SetIntroPasaAlSiguienteCampo(DependencyObject d, bool valor) => d.SetValue(IntroPasaAlSiguienteCampoProperty, valor);

        static TecladoRejilla()
        {
            // También los ya atendidos: un ComboBox con la lista abierta se queda el Intro para elegir, y ahí también hay que avanzar
            EventManager.RegisterClassHandler(typeof(DataGridCell), UIElement.KeyDownEvent, new KeyEventHandler(AlPulsarEnLaCelda), true);
        }

        private static void AlPulsarEnLaCelda(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || !(sender is DataGridCell celda))
            {
                return;
            }
            DataGrid rejilla = Ancestro<DataGrid>(celda);
            ModifierKeys teclas = Keyboard.Modifiers;
            if (rejilla == null || !GetIntroPasaAlSiguienteCampo(rejilla) || (teclas != ModifierKeys.None && teclas != ModifierKeys.Shift)
                || (e.Handled && !(e.OriginalSource is ComboBoxItem) && Ancestro<ComboBox>(e.OriginalSource as DependencyObject) == null))
            {
                return;
            }
            e.Handled = true;
            Avanzar(rejilla, celda, teclas == ModifierKeys.Shift);
        }

        /// <summary>Termina la celda y va a la siguiente. Si la celda no se puede terminar (lo escrito no vale), se queda en ella.</summary>
        internal static void Avanzar(DataGrid rejilla, DataGridCell celda, bool haciaAtras)
        {
            bool escribiendo = celda.IsEditing;
            object linea = Ancestro<DataGridRow>(celda)?.Item;
            List<DataGridColumn> columnas = rejilla.Columns.OrderBy(c => c.DisplayIndex).ToList();
            int columna = columnas.IndexOf(celda.Column);
            if (linea == null || columna < 0 || (escribiendo && !rejilla.CommitEdit(DataGridEditingUnit.Cell, true)))
            {
                return;
            }
            int fila = rejilla.Items.IndexOf(linea), filaDePartida = fila;
            List<ColumnaCelda> como = columnas.Select(c => new ColumnaCelda(c.Visibility == Visibility.Visible, EsDeSoloLectura(rejilla, c))).ToList();
            while (NavegacionCeldas.Siguiente(fila, columna, como, rejilla.Items.Count, haciaAtras) is (int, int) siguiente)
            {
                if (siguiente.Item1 != filaDePartida && !rejilla.CommitEdit(DataGridEditingUnit.Row, true))
                {
                    return;
                }
                (fila, columna) = siguiente;
                object destino = rejilla.Items[fila];
                rejilla.ScrollIntoView(destino, columnas[columna]);
                rejilla.UpdateLayout();
                var contenedor = rejilla.ItemContainerGenerator.ContainerFromIndex(fila) as DataGridRow;
                if (contenedor == null || contenedor.Visibility != Visibility.Visible)
                {
                    columna = haciaAtras ? 0 : columnas.Count - 1; // la fila entera no se ve: a la de al lado
                    continue;
                }
                DataGridCell suya = Celda(columnas[columna], contenedor);
                if (suya != null && suya.IsEnabled && !suya.IsReadOnly)
                {
                    Ir(rejilla, destino, suya, escribiendo);
                    return;
                }
            }
            _ = celda.Focus(); // no hay más: se queda donde estaba, con la celda ya terminada
        }

        private static void Ir(DataGrid rejilla, object linea, DataGridCell celda, bool escribiendo)
        {
            var donde = new DataGridCellInfo(linea, celda.Column);
            rejilla.CurrentCell = donde;
            if (rejilla.SelectionUnit == DataGridSelectionUnit.FullRow)
            {
                if (!ReferenceEquals(rejilla.SelectedItem, linea) || (rejilla.SelectionMode == DataGridSelectionMode.Extended && rejilla.SelectedItems.Count > 1))
                {
                    rejilla.SelectedItem = linea;
                }
            }
            else
            {
                rejilla.UnselectAllCells();
                rejilla.SelectedCells.Add(donde);
            }
            _ = celda.Focus();
            if (!escribiendo || !rejilla.BeginEdit())
            {
                return;
            }
            rejilla.UpdateLayout();
            // La de «nueva línea» se convierte en otra al empezar a escribir: se mira la actual y no la de llegada
            DataGridCell actual = rejilla.CurrentCell.Column == null ? null
                : Celda(rejilla.CurrentCell.Column, rejilla.ItemContainerGenerator.ContainerFromItem(rejilla.CurrentCell.Item) as DataGridRow);
            // Las columnas de texto y de lista se ponen el foco solas; las de plantilla, no
            if (actual?.Column is DataGridTemplateColumn && Descendiente(actual) is Control editor && !editor.IsKeyboardFocusWithin)
            {
                _ = editor.Focus();
                (editor as TextBox)?.SelectAll();
            }
        }

        private static bool EsDeSoloLectura(DataGrid rejilla, DataGridColumn columna)
            => rejilla.IsReadOnly || columna.IsReadOnly
                || (columna is DataGridTemplateColumn plantilla && plantilla.CellEditingTemplate == null && plantilla.CellEditingTemplateSelector == null);

        private static DataGridCell Celda(DataGridColumn columna, DataGridRow fila)
            => fila == null ? null : Ancestro<DataGridCell>(columna.GetCellContent(fila));

        private static Control Descendiente(DependencyObject desde)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(desde, i);
                Control encontrado = hijo is TextBox || hijo is ComboBox || hijo is DatePicker ? (Control)hijo : Descendiente(hijo);
                if (encontrado != null)
                {
                    return encontrado;
                }
            }
            return null;
        }

        private static T Ancestro<T>(DependencyObject nodo) where T : DependencyObject
        {
            while (nodo != null && !(nodo is T))
            {
                nodo = (nodo is Visual ? VisualTreeHelper.GetParent(nodo) : null) ?? LogicalTreeHelper.GetParent(nodo);
            }
            return nodo as T;
        }
    }
}

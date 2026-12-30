using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.ViewModels;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Nesto.Modulos.Cajas.Views
{
    /// <summary>
    /// Nesto#669: la ventana «Diario contable». Aquí solo lo que es de la rejilla: en qué celda está, qué hay elegido, las teclas y qué columnas se ven.
    /// </summary>
    public partial class DiarioContableView : UserControl
    {
        private const string FECHA = "Fecha";
        private const string NOMBRE_CUENTA = "Nombre";
        private bool _enganchada;

        public DiarioContableView(DiarioContableViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
            Loaded += (s, e) => Enganchar();
            Unloaded += (s, e) => Desenganchar();
            AplicarColumnas();
        }

        private DiarioContableViewModel? Vm => DataContext as DiarioContableViewModel;

        // ---- columnas a la vista

        private void Enganchar()
        {
            if (!_enganchada && Vm != null)
            {
                _enganchada = true;
                foreach (ColumnaDiarioItem columna in Vm.Columnas)
                {
                    columna.PropertyChanged += Columna_PropertyChanged;
                }
                AplicarColumnas();
            }
        }

        private void Desenganchar()
        {
            if (_enganchada && Vm != null)
            {
                foreach (ColumnaDiarioItem columna in Vm.Columnas)
                {
                    columna.PropertyChanged -= Columna_PropertyChanged;
                }
            }
            _enganchada = false;
        }

        private void Columna_PropertyChanged(object? sender, PropertyChangedEventArgs e) => AplicarColumnas();

        private void AplicarColumnas()
        {
            foreach (ColumnaDiarioItem columna in Vm?.Columnas ?? new List<ColumnaDiarioItem>())
            {
                DataGridColumn? suya = grdLineas.Columns.FirstOrDefault(c => c.SortMemberPath == columna.Clave);
                if (suya != null)
                {
                    suya.Visibility = columna.Visible ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        /// <summary>
        /// Mientras se lee, todo se deshabilita y se pierde el foco: si estaba en la empresa o en el diario vuelve ahí, para seguir con el teclado.
        /// </summary>
        private void Contenido_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var foco = e.NewFocus as DependencyObject;
            ocupado.FocusAfterBusy = Ancestro<ComboBox>(foco) is ComboBox lista && (ReferenceEquals(lista, cmbDiario) || Ancestro<ControlesUsuario.SelectorEmpresa>(lista) != null)
                ? lista
                : null;
        }

        // ---- en qué celda está

        private void grdLineas_CurrentCellChanged(object sender, EventArgs e)
        {
            if (Vm != null && grdLineas.CurrentCell.Item is LineaDiarioItem linea)
            {
                Vm.ColumnaActual = grdLineas.CurrentCell.Column?.SortMemberPath;
                Vm.LineaActual = linea;
            }
        }

        /// <summary>Lo escrito llega a la línea al salir de la celda, no al salir de la fila (que es cuando lo haría la rejilla).</summary>
        private void grdLineas_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction == DataGridEditAction.Commit)
            {
                Descendiente<TextBox>(e.EditingElement)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            }
        }

        private void grdLineas_IsKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!grdLineas.IsKeyboardFocusWithin)
            {
                TerminarEdicion();
                Vm?.AlDejarLaRejilla();
            }
        }

        private void TerminarEdicion() => _ = grdLineas.CommitEdit(DataGridEditingUnit.Row, true);

        // ---- teclas

        private void Vista_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F5 && Vm != null)
            {
                e.Handled = true;
                TerminarEdicion();
                Ejecutar(Vm.ActualizarCommand);
            }
        }

        private void grdLineas_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Vm == null)
            {
                return;
            }
            bool editando = e.OriginalSource is TextBox;
            ModifierKeys teclas = Keyboard.Modifiers;
            if (e.Key == Key.F9 && teclas == ModifierKeys.None)
            {
                e.Handled = true;
                TerminarEdicion();
                Ejecutar(Vm.CuadrarCommand);
            }
            else if (e.Key == Key.C && teclas == ModifierKeys.Control && !editando)
            {
                e.Handled = true;
                Copiar();
            }
            else if (e.Key == Key.C && teclas == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                TerminarEdicion();
                CopiarLineasElegidas();
            }
            else if (e.Key == Key.V && teclas == ModifierKeys.Control && (!editando || Vm.HayFilasEnElPortapapeles()))
            {
                e.Handled = true;
                if (editando)
                {
                    _ = grdLineas.CancelEdit(DataGridEditingUnit.Cell);
                }
                Ejecutar(Vm.PegarCommand);
            }
            else if (e.Key == Key.Delete && teclas == ModifierKeys.None && !editando)
            {
                e.Handled = true;
                if (FilasEnteras().Count > 0)
                {
                    BorrarLineas(FilasEnteras());
                }
                else
                {
                    Vm.VaciarCelda();
                }
            }
        }

        private static void Ejecutar(ICommand comando)
        {
            if (comando.CanExecute(null))
            {
                comando.Execute(null);
            }
        }

        // ---- lo elegido

        /// <summary>Las líneas elegidas enteras: por su cabecera de la izquierda o con todas sus celdas.</summary>
        private List<LineaDiarioItem> FilasEnteras()
        {
            List<LineaDiarioItem> porCabecera = grdLineas.SelectedItems.OfType<LineaDiarioItem>().ToList();
            if (porCabecera.Count > 0)
            {
                return porCabecera;
            }
            int visibles = grdLineas.Columns.Count(c => c.Visibility == Visibility.Visible);
            List<IGrouping<LineaDiarioItem, DataGridCellInfo>> porLinea = CeldasPorLinea();
            return porLinea.Count > 0 && porLinea.All(g => g.Count() >= visibles) ? porLinea.Select(g => g.Key).ToList() : new List<LineaDiarioItem>();
        }

        private List<IGrouping<LineaDiarioItem, DataGridCellInfo>> CeldasPorLinea()
            => grdLineas.SelectedCells.Where(c => c.Item is LineaDiarioItem).GroupBy(c => (LineaDiarioItem)c.Item).ToList();

        /// <summary>Las líneas en las que hay algo elegido y, si no, la actual.</summary>
        private List<LineaDiarioItem> LineasElegidas()
        {
            List<LineaDiarioItem> lineas = grdLineas.SelectedItems.OfType<LineaDiarioItem>().Union(CeldasPorLinea().Select(g => g.Key)).ToList();
            return lineas.Count == 0 && Vm?.LineaActual != null ? new List<LineaDiarioItem> { Vm.LineaActual } : lineas;
        }

        private void Copiar()
        {
            List<LineaDiarioItem> filas = FilasEnteras();
            if (filas.Count > 0)
            {
                CopiarLineas(filas);
                return;
            }
            string texto = string.Join("\r\n", CeldasPorLinea()
                .OrderBy(g => grdLineas.Items.IndexOf(g.Key))
                .Select(g => string.Join("\t", g.OrderBy(c => c.Column.DisplayIndex).Select(c => Texto(g.Key, c.Column.SortMemberPath)))));
            _ = Vm?.CopiarTexto(texto);
        }

        private static string Texto(LineaDiarioItem linea, string clave)
            => clave == NOMBRE_CUENTA ? linea.NombreCuenta ?? string.Empty : CamposDiario.PorClave(clave)?.Leer(linea) ?? string.Empty;

        private void CopiarLineasElegidas() => CopiarLineas(LineasElegidas());

        private void CopiarLineas(List<LineaDiarioItem> lineas)
            => _ = Vm?.CopiarLineas(lineas, grdLineas.Columns.Where(c => c.Visibility == Visibility.Visible).OrderBy(c => c.DisplayIndex).Select(c => c.SortMemberPath).ToList());

        private void BorrarLineas(List<LineaDiarioItem> lineas) => _ = Vm?.BorrarAsync(lineas);

        private void btnCopiar_Click(object sender, RoutedEventArgs e) => CopiarLineasElegidas();

        private void btnBorrar_Click(object sender, RoutedEventArgs e) => BorrarLineas(LineasElegidas());

        // ---- doble clic en la fecha

        private void grdLineas_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || Ancestro<DataGridCell>(e.OriginalSource as DependencyObject)?.Column?.SortMemberPath != FECHA || Vm == null)
            {
                return;
            }
            e.Handled = true;
            _ = grdLineas.CancelEdit(DataGridEditingUnit.Cell);
            ICommand comando = Vm.FechaParaTodasCommand;
            // Fuera del clic: el diálogo es modal y la rejilla tiene que acabar antes con el ratón
            _ = Dispatcher.BeginInvoke(new Action(() => Ejecutar(comando)));
        }

        private static T? Ancestro<T>(DependencyObject? desde) where T : DependencyObject
        {
            while (desde != null && !(desde is T))
            {
                desde = desde is Visual ? VisualTreeHelper.GetParent(desde) : LogicalTreeHelper.GetParent(desde);
            }
            return desde as T;
        }

        private static T? Descendiente<T>(DependencyObject? desde) where T : DependencyObject
        {
            if (desde == null || desde is T)
            {
                return desde as T;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                if (Descendiente<T>(VisualTreeHelper.GetChild(desde, i)) is T encontrado)
                {
                    return encontrado;
                }
            }
            return null;
        }
    }
}

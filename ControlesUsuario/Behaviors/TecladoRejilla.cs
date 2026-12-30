using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Nesto#669 (Carlos: «escribir una línea sin tocar el ratón»): en un DataGrid, Intro termina la celda y pasa a la SIGUIENTE en la que se
    /// puede escribir (de la última, a la primera de la línea siguiente); Mayús+Intro, hacia atrás. Si se estaba escribiendo se sigue
    /// escribiendo, como con Tab. Salta las columnas ocultas y de solo lectura, las celdas deshabilitadas y las filas que no se ven. Además, al
    /// teclear sobre una celda de lista se empieza a editar sola.
    /// <code>&lt;DataGrid behaviors:TecladoRejilla.IntroPasaAlSiguienteCampo="True" …&gt;</code>
    /// Se mira el Intro en la CELDA y al subir: así antes lo ven la casilla y sus behaviors (elegir de la lista de sugerencias, cambiar el
    /// atajo por su fecha…) y después no lo ve el DataGrid, que además bajaría una fila.
    /// </summary>
    public static class TecladoRejilla
    {
        public static readonly DependencyProperty IntroPasaAlSiguienteCampoProperty =
            DependencyProperty.RegisterAttached("IntroPasaAlSiguienteCampo", typeof(bool), typeof(TecladoRejilla), new PropertyMetadata(false, AlActivar));
        public static bool GetIntroPasaAlSiguienteCampo(DependencyObject d) => (bool)d.GetValue(IntroPasaAlSiguienteCampoProperty);
        public static void SetIntroPasaAlSiguienteCampo(DependencyObject d, bool valor) => d.SetValue(IntroPasaAlSiguienteCampoProperty, valor);

        /// <summary>
        /// El recuadro con más campos de la línea elegida, si no caben en la rejilla: tras la última celda, Intro sigue por sus casillas y de la
        /// última vuelve a la rejilla, a la línea siguiente. Si no se ve o está deshabilitado, no se pasa por él.
        /// </summary>
        public static readonly DependencyProperty RecuadroDeLaLineaProperty =
            DependencyProperty.RegisterAttached("RecuadroDeLaLinea", typeof(FrameworkElement), typeof(TecladoRejilla), new PropertyMetadata(null, AlCambiarRecuadro));
        public static FrameworkElement GetRecuadroDeLaLinea(DependencyObject d) => (FrameworkElement)d.GetValue(RecuadroDeLaLineaProperty);
        public static void SetRecuadroDeLaLinea(DependencyObject d, FrameworkElement valor) => d.SetValue(RecuadroDeLaLineaProperty, valor);

        /// <summary>Añade una línea al llegar con Intro al final de la última (las rejillas sin línea de «nueva»). Si no se puede ejecutar, se queda.</summary>
        public static readonly DependencyProperty ComandoLineaNuevaProperty = DependencyProperty.RegisterAttached("ComandoLineaNueva", typeof(ICommand), typeof(TecladoRejilla));
        public static ICommand GetComandoLineaNueva(DependencyObject d) => (ICommand)d.GetValue(ComandoLineaNuevaProperty);
        public static void SetComandoLineaNueva(DependencyObject d, ICommand valor) => d.SetValue(ComandoLineaNuevaProperty, valor);

        /// <summary>
        /// Con Mayús+&gt; (la tecla «&lt;» y «&gt;», a la izquierda de la Z), como en Nesto viejo: trae a la celda lo que hay en la misma columna de la línea de
        /// encima y se queda escribiendo, con el cursor al final. Como si se hubiera tecleado: se guarda al salir de la celda y Escape lo deshace.
        /// </summary>
        public static readonly DependencyProperty MayusMayorCopiaDeArribaProperty =
            DependencyProperty.RegisterAttached("MayusMayorCopiaDeArriba", typeof(bool), typeof(TecladoRejilla), new PropertyMetadata(false));
        public static bool GetMayusMayorCopiaDeArriba(DependencyObject d) => (bool)d.GetValue(MayusMayorCopiaDeArribaProperty);
        public static void SetMayusMayorCopiaDeArriba(DependencyObject d, bool valor) => d.SetValue(MayusMayorCopiaDeArribaProperty, valor);

        /// <summary>Solo para leer lo que daría el enlace de una casilla en otra línea.</summary>
        private static readonly DependencyProperty LeidoProperty = DependencyProperty.RegisterAttached("Leido", typeof(object), typeof(TecladoRejilla));

        /// <summary>En el recuadro: de qué rejilla es.</summary>
        private static readonly DependencyProperty RejillaProperty = DependencyProperty.RegisterAttached("Rejilla", typeof(DataGrid), typeof(TecladoRejilla));

        /// <summary>En el recuadro: desde qué línea se entró.</summary>
        private static readonly DependencyProperty LineaProperty = DependencyProperty.RegisterAttached("Linea", typeof(object), typeof(TecladoRejilla));

        static TecladoRejilla()
        {
            // También los ya atendidos: un ComboBox con la lista abierta se queda el Intro para elegir, y ahí también hay que avanzar
            EventManager.RegisterClassHandler(typeof(DataGridCell), UIElement.KeyDownEvent, new KeyEventHandler(AlPulsarEnLaCelda), true);
            EventManager.RegisterClassHandler(typeof(DataGridCell), UIElement.PreviewKeyDownEvent, new KeyEventHandler(AntesDePulsarEnLaCelda));
            EventManager.RegisterClassHandler(typeof(DataGridCell), UIElement.PreviewTextInputEvent, new TextCompositionEventHandler(AlTeclearEnLaCelda));
        }

        private static void AlActivar(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is DataGrid rejilla)
            {
                rejilla.PreparingCellForEdit -= AlEmpezarAEditar;
                if ((bool)e.NewValue)
                {
                    rejilla.PreparingCellForEdit += AlEmpezarAEditar;
                }
            }
        }

        private static void AlCambiarRecuadro(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue is FrameworkElement anterior)
            {
                anterior.RemoveHandler(UIElement.KeyDownEvent, new KeyEventHandler(AlPulsarEnElRecuadro));
                anterior.ClearValue(RejillaProperty);
            }
            if (e.NewValue is FrameworkElement recuadro)
            {
                recuadro.SetValue(RejillaProperty, d as DataGrid);
                recuadro.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(AlPulsarEnElRecuadro), true);
            }
        }

        // ---- las teclas

        private static void AlPulsarEnLaCelda(object sender, KeyEventArgs e)
        {
            if (sender is DataGridCell celda && Ancestro<DataGrid>(celda) is DataGrid rejilla && GetIntroPasaAlSiguienteCampo(rejilla) && EsIntroParaAvanzar(e, out bool haciaAtras))
            {
                e.Handled = true;
                Avanzar(rejilla, celda, haciaAtras);
            }
        }

        /// <summary>Antes que la casilla: si no, escribiría el «&gt;».</summary>
        private static void AntesDePulsarEnLaCelda(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Oem102 && Keyboard.Modifiers == ModifierKeys.Shift && sender is DataGridCell celda
                && Ancestro<DataGrid>(celda) is DataGrid rejilla && GetMayusMayorCopiaDeArriba(rejilla))
            {
                e.Handled = true;
                _ = CopiarDeArriba(rejilla, celda);
            }
        }

        private static void AlPulsarEnElRecuadro(object sender, KeyEventArgs e)
        {
            var recuadro = (FrameworkElement)sender;
            List<Control> casillas = Casillas(recuadro);
            var origen = e.OriginalSource as DependencyObject;
            Control actual = Ancestro<ComboBox>(origen) ?? (Control)Ancestro<TextBox>(origen);
            int donde = casillas.IndexOf(actual);
            if (donde < 0 || !(recuadro.GetValue(RejillaProperty) is DataGrid rejilla) || !EsIntroParaAvanzar(e, out bool haciaAtras))
            {
                return; // en un botón, Intro es pulsarlo
            }
            e.Handled = true;
            int otra = haciaAtras ? donde - 1 : donde + 1;
            if (otra >= 0 && otra < casillas.Count)
            {
                Entrar(casillas[otra]);
                return;
            }
            // Con el foco fuera, la rejilla puede quedarse sin celda actual: manda la línea elegida y, si se eligen celdas, la de la que se vino
            int fila = rejilla.Items.IndexOf(rejilla.SelectedItem ?? recuadro.GetValue(LineaProperty));
            if (fila >= 0)
            {
                _ = Mover(rejilla, fila, haciaAtras ? rejilla.Columns.Count : rejilla.Columns.Count - 1, haciaAtras, true, true);
            }
        }

        private static bool EsIntroParaAvanzar(KeyEventArgs e, out bool haciaAtras)
        {
            ModifierKeys teclas = Keyboard.Modifiers;
            haciaAtras = teclas == ModifierKeys.Shift;
            if (e.Key != Key.Enter || (teclas != ModifierKeys.None && teclas != ModifierKeys.Shift))
            {
                return false;
            }
            ComboBox lista = Ancestro<ComboBox>(e.OriginalSource as DependencyObject);
            return lista == null ? !e.Handled : !ListaConTeclado.RetieneElIntro(lista);
        }

        /// <summary>WPF solo empieza a editar al teclear en las columnas de texto. En las de lista, aquí.</summary>
        private static void AlTeclearEnLaCelda(object sender, TextCompositionEventArgs e)
        {
            if (!(sender is DataGridCell celda) || celda.IsEditing || celda.IsReadOnly || e.Handled || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])
                || !(Ancestro<DataGrid>(celda) is DataGrid rejilla) || !GetIntroPasaAlSiguienteCampo(rejilla) || EsDeSoloLectura(rejilla, celda.Column)
                || !(celda.Column is DataGridComboBoxColumn || (celda.Column is DataGridTemplateColumn plantilla && !EdicionCeldaConTeclado.TieneBehaviorDeEdicion(plantilla))))
            {
                return;
            }
            rejilla.CurrentCell = new DataGridCellInfo(celda);
            if (!rejilla.BeginEdit())
            {
                return;
            }
            rejilla.UpdateLayout();
            e.Handled = true;
            DataGridCell actual = CeldaActual(rejilla);
            switch (actual == null ? null : Casillas(actual).FirstOrDefault())
            {
                case ComboBox lista when !lista.IsEditable:
                    _ = lista.Focus();
                    ListaConTeclado.Escribir(lista, e.Text);
                    break;
                case Control casilla:
                    _ = casilla.Focus();
                    if ((casilla as TextBox ?? Descendiente<TextBox>(casilla)) is TextBox caja)
                    {
                        caja.Text = e.Text; // como en una columna de texto: sustituye lo que había
                        caja.CaretIndex = caja.Text.Length;
                    }
                    break;
            }
        }

        /// <summary>Las columnas de texto y de lista se ponen el foco solas; las de plantilla, no.</summary>
        private static void AlEmpezarAEditar(object sender, DataGridPreparingCellForEditEventArgs e)
        {
            if (e.Column is DataGridTemplateColumn && e.EditingElement != null)
            {
                e.EditingElement.UpdateLayout();
                if (Ancestro<DataGridCell>(e.EditingElement)?.IsKeyboardFocusWithin == true && Casillas(e.EditingElement).FirstOrDefault() is Control casilla)
                {
                    Entrar(casilla);
                }
            }
        }

        // ---- copiar de la línea de encima

        /// <summary>False si no hay nada que copiar (la primera línea, una columna en la que no se escribe…).</summary>
        internal static bool CopiarDeArriba(DataGrid rejilla, DataGridCell celda)
        {
            int fila = rejilla.Items.IndexOf(Ancestro<DataGridRow>(celda)?.Item);
            var columna = new ColumnaCelda(celda.Column.Visibility == Visibility.Visible, EsDeSoloLectura(rejilla, celda.Column) || celda.IsReadOnly || !celda.IsEnabled);
            // La que aún no tiene contenedor está fuera de la pantalla, no oculta
            int? otra = NavegacionCeldas.FilaDeLaQueCopiar(fila, columna, i => (rejilla.ItemContainerGenerator.ContainerFromIndex(i) as DataGridRow)?.Visibility != Visibility.Collapsed);
            if (otra == null)
            {
                return false;
            }
            object deArriba = rejilla.Items[otra.Value];
            if (!celda.IsEditing)
            {
                rejilla.CurrentCell = new DataGridCellInfo(celda);
                if (!rejilla.BeginEdit())
                {
                    return false;
                }
                rejilla.UpdateLayout();
            }
            DataGridCell actual = CeldaActual(rejilla) ?? celda; // la de «nueva línea» se convierte en otra al empezar a escribir
            Control casilla = Casillas(actual).FirstOrDefault() ?? Descendiente<CheckBox>(actual);
            DependencyProperty valor = new[] { TextBox.TextProperty, Selector.SelectedValueProperty, Selector.SelectedItemProperty, ComboBox.TextProperty,
                ToggleButton.IsCheckedProperty, DatePicker.SelectedDateProperty }.FirstOrDefault(p => casilla?.GetBindingExpression(p) != null);
            if (valor == null)
            {
                return false;
            }
            casilla.SetCurrentValue(valor, Leer(casilla.GetBindingExpression(valor).ParentBinding, deArriba, valor));
            _ = casilla.Focus();
            if ((casilla as TextBox ?? (casilla is ComboBox lista && lista.IsEditable ? Descendiente<TextBox>(lista) : null)) is TextBox caja)
            {
                caja.Select(caja.Text.Length, 0);
            }
            return true;
        }

        /// <summary>Lo que enseñaría esa casilla si fuera de la otra línea: con su mismo formato y convertidor.</summary>
        private static object Leer(Binding enlace, object linea, DependencyProperty valor)
        {
            var enLaOtra = new Binding
            {
                Path = enlace.Path, Source = linea, Mode = BindingMode.OneWay, Converter = enlace.Converter, ConverterParameter = enlace.ConverterParameter,
                ConverterCulture = enlace.ConverterCulture, StringFormat = enlace.StringFormat, TargetNullValue = enlace.TargetNullValue, FallbackValue = enlace.FallbackValue
            };
            bool esTexto = valor.PropertyType == typeof(string);
            var lector = esTexto ? new TextBlock() : new FrameworkElement();
            DependencyProperty donde = esTexto ? TextBlock.TextProperty : LeidoProperty;
            _ = lector.SetBinding(donde, enLaOtra);
            return lector.GetValue(donde);
        }

        // ---- moverse

        /// <summary>Termina la celda y va a la siguiente. Si la celda no se puede terminar (lo escrito no vale), se queda en ella.</summary>
        internal static void Avanzar(DataGrid rejilla, DataGridCell celda, bool haciaAtras)
        {
            bool escribiendo = celda.IsEditing;
            object linea = Ancestro<DataGridRow>(celda)?.Item;
            int columna = rejilla.Columns.OrderBy(c => c.DisplayIndex).ToList().IndexOf(celda.Column);
            if (linea == null || columna < 0 || (escribiendo && !rejilla.CommitEdit(DataGridEditingUnit.Cell, true)))
            {
                return;
            }
            if (!Mover(rejilla, rejilla.Items.IndexOf(linea), columna, haciaAtras, escribiendo, false))
            {
                _ = celda.Focus(); // no hay más: se queda donde estaba, con la celda ya terminada
            }
        }

        private static bool Mover(DataGrid rejilla, int fila, int columna, bool haciaAtras, bool escribiendo, bool desdeElRecuadro)
        {
            List<DataGridColumn> columnas = rejilla.Columns.OrderBy(c => c.DisplayIndex).ToList();
            List<ColumnaCelda> como = columnas.Select(c => new ColumnaCelda(c.Visibility == Visibility.Visible, EsDeSoloLectura(rejilla, c))).ToList();
            int filaDePartida = fila;
            bool recuadroVisto = desdeElRecuadro || haciaAtras;
            while (true)
            {
                (int Fila, int Columna)? siguiente = NavegacionCeldas.Siguiente(fila, columna, como, rejilla.Items.Count, haciaAtras);
                if (siguiente?.Fila != filaDePartida)
                {
                    if (!rejilla.CommitEdit(DataGridEditingUnit.Row, true))
                    {
                        return false;
                    }
                    if (!recuadroVisto)
                    {
                        recuadroVisto = true;
                        if (IrAlRecuadro(rejilla, rejilla.Items[filaDePartida]))
                        {
                            return true;
                        }
                    }
                }
                if (siguiente == null)
                {
                    int habia = rejilla.Items.Count;
                    ICommand nueva = haciaAtras ? null : GetComandoLineaNueva(rejilla);
                    if (nueva == null || !nueva.CanExecute(null))
                    {
                        return false;
                    }
                    nueva.Execute(null);
                    if (rejilla.Items.Count <= habia)
                    {
                        return false;
                    }
                    continue;
                }
                (fila, columna) = siguiente.Value;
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
                    return true;
                }
            }
        }

        private static bool IrAlRecuadro(DataGrid rejilla, object linea)
        {
            FrameworkElement recuadro = GetRecuadroDeLaLinea(rejilla);
            recuadro?.UpdateLayout();
            Control primera = recuadro == null ? null : Casillas(recuadro).FirstOrDefault();
            if (primera == null)
            {
                return false;
            }
            recuadro.SetValue(LineaProperty, linea);
            Entrar(primera);
            return true;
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
            if (escribiendo && rejilla.BeginEdit())
            {
                rejilla.UpdateLayout();
                // La de «nueva línea» se convierte en otra al empezar a escribir: se mira la actual y no la de llegada
                if (rejilla.CurrentCell.Column is DataGridTemplateColumn && CeldaActual(rejilla) is DataGridCell actual
                    && Casillas(actual).FirstOrDefault() is Control editor && !editor.IsKeyboardFocusWithin)
                {
                    Entrar(editor);
                }
            }
        }

        private static void Entrar(Control casilla)
        {
            _ = casilla.Focus();
            (casilla as TextBox ?? (casilla is ComboBox lista && lista.IsEditable ? Descendiente<TextBox>(lista) : null))?.SelectAll();
        }

        private static bool EsDeSoloLectura(DataGrid rejilla, DataGridColumn columna)
            => rejilla.IsReadOnly || columna.IsReadOnly
                || (columna is DataGridTemplateColumn plantilla && plantilla.CellEditingTemplate == null && plantilla.CellEditingTemplateSelector == null);

        private static DataGridCell CeldaActual(DataGrid rejilla)
            => rejilla.CurrentCell.Column == null ? null : Celda(rejilla.CurrentCell.Column, rejilla.ItemContainerGenerator.ContainerFromItem(rejilla.CurrentCell.Item) as DataGridRow);

        private static DataGridCell Celda(DataGridColumn columna, DataGridRow fila)
            => fila == null ? null : Ancestro<DataGridCell>(columna.GetCellContent(fila));

        /// <summary>Las casillas en las que se puede escribir o elegir, en orden. No entra en ellas (un ComboBox lleva dentro un TextBox).</summary>
        private static List<Control> Casillas(DependencyObject desde)
        {
            var casillas = new List<Control>();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(desde, i);
                if (hijo is TextBox || hijo is ComboBox || hijo is DatePicker)
                {
                    var casilla = (Control)hijo;
                    if (casilla.IsVisible && casilla.IsEnabled)
                    {
                        casillas.Add(casilla);
                    }
                }
                else
                {
                    casillas.AddRange(Casillas(hijo));
                }
            }
            return casillas;
        }

        private static T Descendiente<T>(DependencyObject desde) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(desde, i);
                if ((hijo as T ?? Descendiente<T>(hijo)) is T encontrado)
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

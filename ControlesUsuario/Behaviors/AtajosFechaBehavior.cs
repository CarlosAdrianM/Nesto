using Microsoft.Xaml.Behaviors;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Nesto#669: los atajos de <see cref="AtajosFecha"/> en un campo de fecha. Al salir del campo (o con Intro, Tab o F9) cambia lo escrito por su
    /// fecha, antes de que el enlace la lea. Vale para un TextBox y para un DatePicker:
    /// <code>
    /// &lt;DatePicker SelectedDate="{Binding Fecha}"&gt;
    ///     &lt;i:Interaction.Behaviors&gt;&lt;behaviors:AtajosFechaBehavior/&gt;&lt;/i:Interaction.Behaviors&gt;
    /// &lt;/DatePicker&gt;
    /// </code>
    /// Lo que no entiende lo deja como está (que lo rechace el campo como siempre). En una columna de plantilla de un DataGrid, además, se
    /// empieza a editar al escribir (<see cref="EdicionCeldaConTeclado"/>).
    /// </summary>
    public class AtajosFechaBehavior : Behavior<Control>
    {
        /// <summary>Qué día es hoy (para los tests).</summary>
        internal Func<DateTime> Hoy { get; set; } = () => DateTime.Today;

        protected override void OnAttached()
        {
            base.OnAttached();
            AssociatedObject.PreviewKeyDown += AlPulsar;
            AssociatedObject.PreviewLostKeyboardFocus += AlPerderElFoco;
            AssociatedObject.Loaded += AlCargar;
        }

        protected override void OnDetaching()
        {
            if (AssociatedObject != null)
            {
                AssociatedObject.PreviewKeyDown -= AlPulsar;
                AssociatedObject.PreviewLostKeyboardFocus -= AlPerderElFoco;
                AssociatedObject.Loaded -= AlCargar;
            }
            base.OnDetaching();
        }

        private void AlCargar(object sender, RoutedEventArgs e) => EdicionCeldaConTeclado.AlCargarEditor(AssociatedObject as TextBox);

        private void AlPulsar(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Tab || e.Key == Key.F9)
            {
                Aplicar();
            }
        }

        private void AlPerderElFoco(object sender, KeyboardFocusChangedEventArgs e) => Aplicar();

        /// <summary>Cambia el atajo escrito por su fecha.</summary>
        internal void Aplicar()
        {
            TextBox caja = Caja();
            if (caja == null || string.IsNullOrWhiteSpace(caja.Text) || !AtajosFecha.TryInterpretar(caja.Text, Hoy(), out DateTime? fecha))
            {
                return;
            }
            string texto = AtajosFecha.Texto(fecha);
            if (AssociatedObject is DatePicker selector)
            {
                if (selector.SelectedDate?.Date != fecha)
                {
                    selector.SetCurrentValue(DatePicker.SelectedDateProperty, fecha);
                }
                // El DatePicker vuelve a leer su texto al perder el foco: que lea la fecha y no el atajo, en el formato del equipo
                caja.Text = selector.Text;
            }
            else if (caja.Text != texto)
            {
                caja.Text = texto;
                caja.CaretIndex = texto.Length;
            }
        }

        private TextBox Caja() => AssociatedObject as TextBox
            ?? (AssociatedObject is DatePicker selector ? selector.Template?.FindName("PART_TextBox", selector) as DatePickerTextBox : null);
    }
}

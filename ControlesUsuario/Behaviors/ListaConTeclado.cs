using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ControlesUsuario.Behaviors
{
    /// <summary>Nesto#669: qué opción de una lista corresponde a lo tecleado. Puro.</summary>
    public static class BusquedaEnLista
    {
        private static readonly CompareInfo COMPARADOR = CultureInfo.GetCultureInfo("es-ES").CompareInfo;
        private const CompareOptions SIN_MAYUSCULAS_NI_TILDES = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

        /// <summary>
        /// El código exacto; si no, el primero que empieza por lo tecleado; si no, la primera descripción que empieza así. Sin distinguir
        /// mayúsculas ni tildes.
        /// </summary>
        /// <param name="opciones">Código y texto de cada una. El texto puede llevar el código delante («ALG - Algete»).</param>
        /// <returns>La posición, o -1 si no hay ninguna.</returns>
        public static int Buscar(string tecleado, IReadOnlyList<(string Codigo, string Texto)> opciones)
        {
            string limpio = tecleado?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return -1;
            }
            foreach (Func<(string Codigo, string Texto), bool> casa in new Func<(string Codigo, string Texto), bool>[]
            {
                o => COMPARADOR.Compare(o.Codigo?.Trim() ?? string.Empty, limpio, SIN_MAYUSCULAS_NI_TILDES) == 0,
                o => Empieza(o.Codigo, limpio),
                o => Empieza(Descripcion(o.Codigo, o.Texto), limpio)
            })
            {
                for (int i = 0; i < opciones.Count; i++)
                {
                    if (casa(opciones[i]))
                    {
                        return i;
                    }
                }
            }
            return -1;
        }

        private static bool Empieza(string texto, string por) => COMPARADOR.IsPrefix(texto?.Trim() ?? string.Empty, por, SIN_MAYUSCULAS_NI_TILDES);

        private static string Descripcion(string codigo, string texto)
        {
            string c = codigo?.Trim() ?? string.Empty, t = texto?.Trim() ?? string.Empty;
            return c.Length > 0 && t.StartsWith(c, StringComparison.OrdinalIgnoreCase) && (t.Length == c.Length || !char.IsLetterOrDigit(t[c.Length]))
                ? t.Substring(c.Length).TrimStart(' ', '-', '·', '(') : t;
        }
    }

    /// <summary>
    /// Nesto#669 (Carlos: «sin tocar el ratón»): en un ComboBox en el que solo se puede elegir, se teclea el código (o el principio de la
    /// descripción) y queda elegido, sin desplegarlo. Si no hay ninguna opción que case se dice, y el primer Intro o Tab no sale de la casilla:
    /// si no, se quedaría lo que hubiera antes creyendo que se ha cambiado.
    /// <code>&lt;ComboBox behaviors:ListaConTeclado.Activa="True" SelectedValuePath="Codigo" DisplayMemberPath="Texto" …/&gt;</code>
    /// </summary>
    public static class ListaConTeclado
    {
        /// <summary>Pasado este tiempo, una letra que no continúa lo tecleado empieza de nuevo («ALG», pausa, «REI»).</summary>
        internal static readonly TimeSpan PAUSA = TimeSpan.FromSeconds(1);

        public static readonly DependencyProperty ActivaProperty = DependencyProperty.RegisterAttached("Activa", typeof(bool), typeof(ListaConTeclado),
            new PropertyMetadata(false, AlCambiarActiva));
        public static bool GetActiva(DependencyObject d) => (bool)d.GetValue(ActivaProperty);
        public static void SetActiva(DependencyObject d, bool valor) => d.SetValue(ActivaProperty, valor);

        private static readonly DependencyProperty TecleoProperty = DependencyProperty.RegisterAttached("Tecleo", typeof(Tecleo), typeof(ListaConTeclado));

        private sealed class Tecleo
        {
            public string Texto { get; set; } = string.Empty;
            public DateTime Ultima { get; set; }
            public bool SinEncontrar { get; set; }
            public bool Retenido { get; set; }
            public ToolTip Aviso { get; set; }
        }

        private static void AlCambiarActiva(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is ComboBox lista))
            {
                return;
            }
            lista.PreviewTextInput -= AlTeclear;
            lista.PreviewKeyDown -= AlPulsar;
            lista.IsKeyboardFocusWithinChanged -= AlEntrarOSalir;
            lista.Unloaded -= AlQuitarla;
            if ((bool)e.NewValue)
            {
                lista.PreviewTextInput += AlTeclear;
                lista.PreviewKeyDown += AlPulsar;
                lista.IsKeyboardFocusWithinChanged += AlEntrarOSalir;
                lista.Unloaded += AlQuitarla;
            }
        }

        private static void AlTeclear(object sender, TextCompositionEventArgs e)
        {
            var lista = (ComboBox)sender;
            if (!lista.IsEditable && !string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]))
            {
                Escribir(lista, e.Text);
                e.Handled = true; // si no, WPF buscaría también a su manera
            }
        }

        private static void AlPulsar(object sender, KeyEventArgs e)
        {
            var lista = (ComboBox)sender;
            if (!(lista.GetValue(TecleoProperty) is Tecleo tecleo))
            {
                return;
            }
            tecleo.Retenido = false;
            switch (e.Key)
            {
                case Key.Enter:
                case Key.Tab:
                    if (tecleo.SinEncontrar)
                    {
                        Olvidar(lista);
                        lista.SetValue(TecleoProperty, new Tecleo { Retenido = true });
                        SystemSounds.Beep.Play();
                        e.Handled = true;
                    }
                    break;
                case Key.Back:
                    if (tecleo.Texto.Length > 0)
                    {
                        tecleo.Texto = tecleo.Texto.Substring(0, tecleo.Texto.Length - 1);
                        Elegir(lista, tecleo);
                        e.Handled = true;
                    }
                    break;
                case Key.Escape:
                case Key.Up:
                case Key.Down:
                case Key.PageUp:
                case Key.PageDown:
                case Key.Home:
                case Key.End:
                    Olvidar(lista);
                    break;
            }
        }

        private static void AlEntrarOSalir(object sender, DependencyPropertyChangedEventArgs e) => Olvidar((ComboBox)sender);

        private static void AlQuitarla(object sender, RoutedEventArgs e) => Olvidar((ComboBox)sender);

        /// <summary>¿El último Intro se ha quedado en la lista porque lo tecleado no está en ella?</summary>
        internal static bool RetieneElIntro(ComboBox lista) => lista?.GetValue(TecleoProperty) is Tecleo tecleo && tecleo.Retenido;

        internal static void Escribir(ComboBox lista, string texto)
        {
            var tecleo = lista.GetValue(TecleoProperty) as Tecleo;
            if (tecleo == null)
            {
                lista.SetValue(TecleoProperty, tecleo = new Tecleo());
            }
            DateTime ahora = DateTime.UtcNow;
            bool traspausa = ahora - tecleo.Ultima > PAUSA;
            tecleo.Ultima = ahora;
            tecleo.Texto = (tecleo.Texto + texto).TrimStart();
            if (traspausa && tecleo.Texto.Length > texto.Length && Buscar(lista, tecleo.Texto) < 0)
            {
                tecleo.Texto = texto.TrimStart();
            }
            Elegir(lista, tecleo);
        }

        private static void Elegir(ComboBox lista, Tecleo tecleo)
        {
            int cual = Buscar(lista, tecleo.Texto);
            tecleo.SinEncontrar = cual < 0 && tecleo.Texto.Trim().Length > 0;
            if (cual >= 0)
            {
                lista.SetCurrentValue(Selector.SelectedItemProperty, lista.Items[cual]);
            }
            if (tecleo.Aviso != null)
            {
                tecleo.Aviso.IsOpen = false;
                tecleo.Aviso = null;
            }
            if (tecleo.SinEncontrar)
            {
                tecleo.Aviso = new ToolTip { PlacementTarget = lista, Placement = PlacementMode.Top, Content = $"No hay ninguna opción que empiece por «{tecleo.Texto.Trim()}».", IsOpen = true };
            }
        }

        private static void Olvidar(ComboBox lista)
        {
            if (lista.GetValue(TecleoProperty) is Tecleo tecleo)
            {
                if (tecleo.Aviso != null)
                {
                    tecleo.Aviso.IsOpen = false;
                }
                lista.ClearValue(TecleoProperty);
            }
        }

        private static int Buscar(ComboBox lista, string texto) => BusquedaEnLista.Buscar(texto, ((IEnumerable)lista.Items).Cast<object>()
            .Select(o => (Valor(o, lista.SelectedValuePath), Valor(o, lista.DisplayMemberPath))).ToList());

        private static string Valor(object opcion, string propiedad)
            => string.IsNullOrEmpty(propiedad) ? opcion?.ToString() : opcion?.GetType().GetProperty(propiedad)?.GetValue(opcion)?.ToString();
    }
}

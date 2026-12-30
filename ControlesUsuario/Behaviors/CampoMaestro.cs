using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Nesto#669: una casilla enlazada con una tabla de códigos (<see cref="CamposMaestros"/>). Al salir de ella (o con Intro o Tab) lo escrito
    /// se cambia por el código como está en la tabla («ca» → «CA») y el comando recibe el <see cref="ResultadoCodigoMaestro"/>, con lo que hay
    /// que rellenar; quién lo pone es cosa del modelo de la línea (<see cref="CodigosMaestrosDeLinea"/>). Pasar por la casilla sin cambiar nada
    /// no hace nada. Vale para un TextBox y para un ComboBox en el que se puede escribir, sueltos o en un DataGrid:
    /// <code>
    /// &lt;TextBox Text="{Binding CentroCoste}" behaviors:CampoMaestro.Campo="CentroCoste"
    ///          behaviors:CampoMaestro.Empresa="{Binding Empresa}" behaviors:CampoMaestro.Comando="{Binding CodigoMaestroCommand}"/&gt;
    /// </code>
    /// Son propiedades adjuntas (y no un Behavior) para poder ponerlas en el EditingElementStyle de una DataGridTextColumn. Sin la API, la
    /// casilla se queda como si no estuviera enlazada.
    /// </summary>
    public static class CampoMaestro
    {
        /// <summary>El nombre del campo en <see cref="CamposMaestros"/>.</summary>
        public static readonly DependencyProperty CampoProperty = DependencyProperty.RegisterAttached("Campo", typeof(string), typeof(CampoMaestro),
            new PropertyMetadata(null, AlCambiarElCampo));
        public static string GetCampo(DependencyObject d) => (string)d.GetValue(CampoProperty);
        public static void SetCampo(DependencyObject d, string valor) => d.SetValue(CampoProperty, valor);

        public static readonly DependencyProperty EmpresaProperty = DependencyProperty.RegisterAttached("Empresa", typeof(string), typeof(CampoMaestro));
        public static string GetEmpresa(DependencyObject d) => (string)d.GetValue(EmpresaProperty);
        public static void SetEmpresa(DependencyObject d, string valor) => d.SetValue(EmpresaProperty, valor);

        /// <summary>Lo que hay en el campo del que depende este (en el departamento, la delegación). Vacío: se busca en todas.</summary>
        public static readonly DependencyProperty DentroDeProperty = DependencyProperty.RegisterAttached("DentroDe", typeof(string), typeof(CampoMaestro));
        public static string GetDentroDe(DependencyObject d) => (string)d.GetValue(DentroDeProperty);
        public static void SetDentroDe(DependencyObject d, string valor) => d.SetValue(DentroDeProperty, valor);

        /// <summary>Recibe el <see cref="ResultadoCodigoMaestro"/>, también si el código no existe.</summary>
        public static readonly DependencyProperty ComandoProperty = DependencyProperty.RegisterAttached("Comando", typeof(ICommand), typeof(CampoMaestro));
        public static ICommand GetComando(DependencyObject d) => (ICommand)d.GetValue(ComandoProperty);
        public static void SetComando(DependencyObject d, ICommand valor) => d.SetValue(ComandoProperty, valor);

        /// <summary>Solo mientras se escribe: cómo estaba la casilla al entrar.</summary>
        private static readonly DependencyProperty EdicionProperty = DependencyProperty.RegisterAttached("Edicion", typeof(Edicion), typeof(CampoMaestro));

        private sealed class Edicion
        {
            public string Original { get; set; }
            public DataGrid Rejilla { get; set; }
            public EventHandler<DataGridCellEditEndingEventArgs> AlTerminarLaCelda { get; set; }
        }

        private static void AlCambiarElCampo(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is TextBox) && !(d is ComboBox))
            {
                return;
            }
            var control = (Control)d;
            control.IsKeyboardFocusWithinChanged -= AlEntrarOSalir;
            control.PreviewLostKeyboardFocus -= AlPerderElFoco;
            control.PreviewKeyDown -= AlPulsar;
            if (control is ComboBox anterior)
            {
                anterior.DropDownClosed -= AlCerrarLaLista;
            }
            if (string.IsNullOrEmpty(e.NewValue as string))
            {
                return;
            }
            control.IsKeyboardFocusWithinChanged += AlEntrarOSalir;
            control.PreviewLostKeyboardFocus += AlPerderElFoco;
            control.PreviewKeyDown += AlPulsar;
            if (control is ComboBox lista)
            {
                lista.DropDownClosed += AlCerrarLaLista;
            }
        }

        private static void AlEntrarOSalir(object sender, DependencyPropertyChangedEventArgs e)
        {
            if ((bool)e.NewValue)
            {
                Empezar((Control)sender);
            }
            else
            {
                Terminar((Control)sender);
            }
        }

        private static void AlPerderElFoco(object sender, KeyboardFocusChangedEventArgs e)
        {
            var control = (Control)sender;
            // En un ComboBox el foco va y viene entre la casilla y su lista: eso no es salir
            if ((control is ComboBox lista && lista.IsDropDownOpen) || EstaDentro(e.NewFocus as DependencyObject, control))
            {
                return;
            }
            Confirmar(control);
        }

        private static void AlPulsar(object sender, KeyEventArgs e)
        {
            if ((e.Key == Key.Enter || e.Key == Key.Tab) && !(sender is ComboBox lista && lista.IsDropDownOpen))
            {
                Confirmar((Control)sender);
            }
        }

        private static void AlCerrarLaLista(object sender, EventArgs e) => Confirmar((Control)sender);

        /// <summary>El usuario entra en la casilla: se apunta cómo está y se van leyendo los códigos.</summary>
        internal static void Empezar(Control control)
        {
            Terminar(control);
            var edicion = new Edicion { Original = Texto(control), Rejilla = Ancestro<DataGrid>(control) };
            control.SetValue(EdicionProperty, edicion);
            if (edicion.Rejilla != null)
            {
                // F9, F5… terminan la celda sin que la casilla pierda antes el foco
                edicion.AlTerminarLaCelda = (s, e) =>
                {
                    if (!EstaDentro(control, e.EditingElement))
                    {
                        return;
                    }
                    if (e.EditAction == DataGridEditAction.Commit)
                    {
                        Confirmar(control);
                    }
                    Terminar(control);
                };
                edicion.Rejilla.CellEditEnding += edicion.AlTerminarLaCelda;
            }
            string empresa = GetEmpresa(control), campo = GetCampo(control);
            IServicioCodigosMaestros servicio = Servicio();
            if (servicio != null && !string.IsNullOrWhiteSpace(empresa) && !servicio.Catalogo(empresa).Conoce(campo))
            {
                _ = servicio.CargarAsync(empresa, new[] { campo });
            }
        }

        private static void Terminar(Control control)
        {
            if (control.GetValue(EdicionProperty) is Edicion edicion)
            {
                if (edicion.Rejilla != null)
                {
                    edicion.Rejilla.CellEditEnding -= edicion.AlTerminarLaCelda;
                }
                control.ClearValue(EdicionProperty);
            }
        }

        /// <summary>Si lo escrito ha cambiado desde que se entró, busca su código. Al cerrar la vista ya no hay empresa ni comando: no hace nada.</summary>
        internal static void Confirmar(Control control)
        {
            string campo = GetCampo(control), empresa = GetEmpresa(control), escrito = Texto(control);
            IServicioCodigosMaestros servicio = Servicio();
            if (!(control.GetValue(EdicionProperty) is Edicion edicion) || servicio == null || string.IsNullOrWhiteSpace(campo) || string.IsNullOrWhiteSpace(empresa)
                || string.Equals(escrito?.Trim() ?? string.Empty, edicion.Original?.Trim() ?? string.Empty, StringComparison.Ordinal))
            {
                return;
            }
            bool soloMayusculas = string.Equals(escrito?.Trim(), edicion.Original?.Trim(), StringComparison.OrdinalIgnoreCase);
            edicion.Original = escrito;
            ICommand comando = GetComando(control);
            string dentroDe = GetDentroDe(control);
            CatalogoCodigosMaestros catalogo = servicio.Catalogo(empresa);
            if (catalogo.Conoce(campo))
            {
                Aplicar(control, edicion, comando, ResolvedorCodigoMaestro.Resolver(catalogo, campo, escrito, dentroDe), soloMayusculas);
            }
            else
            {
                EsperarYAplicar(control, edicion, servicio, comando, empresa, campo, escrito, dentroDe, soloMayusculas);
            }
        }

        /// <summary>Los códigos aún no han llegado: se deja seguir al usuario y se pone cuando lleguen (el comando ya sabe de qué línea es).</summary>
        private static async void EsperarYAplicar(Control control, Edicion edicion, IServicioCodigosMaestros servicio, ICommand comando, string empresa, string campo,
            string escrito, string dentroDe, bool soloMayusculas)
        {
            try
            {
                CatalogoCodigosMaestros catalogo = await servicio.CargarAsync(empresa, new[] { campo });
                Aplicar(control, edicion, comando, ResolvedorCodigoMaestro.Resolver(catalogo, campo, escrito, dentroDe), soloMayusculas);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[CampoMaestro] {ex.Message}"); // la casilla se queda como la escribió el usuario
            }
        }

        private static void Aplicar(Control control, Edicion edicion, ICommand comando, ResultadoCodigoMaestro resultado, bool soloMayusculas)
        {
            if (resultado == null)
            {
                return;
            }
            // Solo si sigue en la misma edición: esperando, el control se puede haber quedado con otra línea
            if (ReferenceEquals(control.GetValue(EdicionProperty), edicion) && string.Equals(Texto(control)?.Trim(), resultado.Escrito, StringComparison.Ordinal))
            {
                if (resultado.Encontrado && Texto(control) != resultado.Codigo)
                {
                    edicion.Original = resultado.Codigo;
                    control.SetCurrentValue(PropiedadTexto(control), resultado.Codigo);
                    if (control is TextBox caja)
                    {
                        caja.CaretIndex = caja.Text.Length;
                    }
                }
                BindingExpression enlace = BindingOperations.GetBindingExpression(control, PropiedadTexto(control));
                enlace?.UpdateSource();
            }
            if (soloMayusculas)
            {
                // El mismo código escrito de otra forma: lo que el usuario cambió después de elegirlo no se toca
                resultado.Rellena = new System.Collections.Generic.Dictionary<string, string>();
            }
            if (comando != null && comando.CanExecute(resultado))
            {
                comando.Execute(resultado);
            }
        }

        private static DependencyProperty PropiedadTexto(Control control) => control is ComboBox ? ComboBox.TextProperty : TextBox.TextProperty;

        private static string Texto(Control control) => (string)control.GetValue(PropiedadTexto(control));

        private static IServicioCodigosMaestros Servicio()
        {
            try
            {
                return Contenedor.Actual?.Resolver<IServicioCodigosMaestros>();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[CampoMaestro] {ex.Message}");
                return null;
            }
        }

        private static bool EstaDentro(DependencyObject nodo, DependencyObject contenedor)
        {
            while (nodo != null && !ReferenceEquals(nodo, contenedor))
            {
                nodo = Padre(nodo);
            }
            return nodo != null;
        }

        private static T Ancestro<T>(DependencyObject nodo) where T : DependencyObject
        {
            while (nodo != null && !(nodo is T))
            {
                nodo = Padre(nodo);
            }
            return nodo as T;
        }

        private static DependencyObject Padre(DependencyObject nodo)
            => (nodo is Visual ? VisualTreeHelper.GetParent(nodo) : null) ?? LogicalTreeHelper.GetParent(nodo);
    }
}

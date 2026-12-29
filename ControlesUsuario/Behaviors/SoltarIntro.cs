using System;
using System.Windows;
using System.Windows.Input;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Un Intro que abre una pantalla al PULSAR: al SOLTAR, el foco ya está en la pantalla nueva y ese KeyUp le llegaba a su primer
    /// control (los que saltan al siguiente o buscan con Intro al soltar: filtros, selectores, la ficha de producto…), así que el
    /// foco acababa en el control de después (Carlos 17/11/26, «Buscar pantalla» del menú; 29/12/26, la barra del asesor). Se traga
    /// ese único KeyUp en la ventana; con un tope de tiempo por si el soltar no llega nunca (se cambió de ventana con la tecla pulsada).
    /// EL sitio único: lo usan el panel lateral y la barra de Ctrl+K.
    /// </summary>
    public static class SoltarIntro
    {
        public const double SEGUNDOS_TOPE = 3;

        /// <summary>Traga el siguiente soltar de Intro en la ventana de <paramref name="origen"/>. Nunca lanza; sin ventana no hace nada.</summary>
        public static void Tragar(DependencyObject origen, Func<DateTime> ahora = null)
        {
            try
            {
                Window ventana = origen as Window ?? (origen == null ? null : Window.GetWindow(origen));
                if (ventana == null)
                {
                    return;
                }
                Func<DateTime> reloj = ahora ?? (() => DateTime.UtcNow);
                DateTime pulsado = reloj();
                KeyEventHandler manejador = null;
                manejador = (s, e) =>
                {
                    if (e.Key != Key.Enter)
                    {
                        return;
                    }
                    ventana.PreviewKeyUp -= manejador;
                    if ((reloj() - pulsado).TotalSeconds <= SEGUNDOS_TOPE)
                    {
                        e.Handled = true;
                    }
                };
                ventana.PreviewKeyUp += manejador;
            }
            catch (Exception)
            {
                // Tragar una tecla nunca rompe nada
            }
        }
    }
}

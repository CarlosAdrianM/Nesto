using ControlesUsuario.Globos;
using Nesto.Infrastructure.Globos;
using System;
using System.Windows;
using System.Windows.Threading;

namespace ControlesUsuario.Notificaciones.GlobosCampana
{
    /// <summary>
    /// Carlos 30/12/26: el globo que apunta a la campana, con las mismas piezas que los consejos (<see cref="PopupGlobo"/> y
    /// <see cref="VistaGlobo"/>) y por turnos con ellos (<see cref="PresentadorGlobos.OcuparConGloboFijo"/>). A diferencia de un consejo,
    /// no captura Esc ni coge el foco: puede quedarse a la vista mientras se trabaja.
    /// </summary>
    public sealed class PresentadorGloboCampanaWpf : IPresentadorGloboCampana
    {
        /// <summary>La que ya lleva la campana en su XAML.</summary>
        internal const string ANCLA = "Principal.CampanaAutorizaciones";

        private PopupGlobo _popup;

        public PresentadorGloboCampanaWpf()
        {
            PresentadorGlobos.ConsejosTerminados += (s, e) => Libre?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler Libre;
        public event EventHandler Retirado;

        internal bool EnPantalla => _popup != null;

        public bool Mostrar(GloboCampana globo, Action alAceptar, Action alCerrar)
        {
            FrameworkElement ancla = RegistroAnclas.Visible(ANCLA);
            bool sustituye = _popup != null;
            if (globo == null || ancla == null || (!sustituye && !PresentadorGlobos.OcuparConGloboFijo()))
            {
                Cerrar();
                return false;
            }
            _popup?.Terminar();
            _popup = new PopupGlobo(Window.GetWindow(ancla));
            _popup.AnclaOculta += AlOcultarseAncla;
            _popup.Mostrar(ancla, (flecha, derecha) =>
            {
                var vista = new VistaGlobo(new DatosGlobo { Titulo = globo.Titulo, Texto = globo.Texto }, flecha, null, globo.TextoAceptar, globo.TextoCerrar, derecha);
                // Después del clic: «Ver» abre el panel de la campana, que se cerraría con ese mismo clic
                vista.Aceptado += (s, e) => _ = vista.Dispatcher.BeginInvoke(DispatcherPriority.Input, alAceptar);
                vista.Cerrado += (s, e) => _ = vista.Dispatcher.BeginInvoke(DispatcherPriority.Input, alCerrar);
                return vista;
            });
            return true;
        }

        public void Cerrar()
        {
            if (_popup == null)
            {
                return;
            }
            _popup.Terminar();
            _popup = null;
            PresentadorGlobos.SoltarGloboFijo();
        }

        private void AlOcultarseAncla(object sender, EventArgs e)
        {
            Cerrar();
            Retirado?.Invoke(this, EventArgs.Empty);
        }
    }
}

using System.Windows;
using System.Windows.Controls;

namespace ControlesUsuario.Notificaciones
{
    /// <summary>
    /// Nesto#657: el aviso de pedidos pendientes de autorización (encima de la lista de pedidos). Mientras está en pantalla, su
    /// ViewModel lee y escucha el aviso de SignalR; al quitarse, deja de escucharlo (null-safe).
    /// </summary>
    public partial class AvisoAutorizacionesPendientes : UserControl
    {
        public AvisoAutorizacionesPendientes()
        {
            InitializeComponent();
            Loaded += (s, e) => _ = (DataContext as AvisoAutorizacionesPendientesViewModel)?.Activar();
            Unloaded += (s, e) => (DataContext as AvisoAutorizacionesPendientesViewModel)?.Desactivar();
            DataContextChanged += AlCambiarDataContext;
        }

        private void AlCambiarDataContext(object sender, DependencyPropertyChangedEventArgs e)
        {
            (e.OldValue as AvisoAutorizacionesPendientesViewModel)?.Desactivar();
            if (IsLoaded)
            {
                _ = (e.NewValue as AvisoAutorizacionesPendientesViewModel)?.Activar();
            }
        }
    }
}

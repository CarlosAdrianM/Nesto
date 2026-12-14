namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Nesto#490 (4C.4): navegación propia de Nesto, para dejar de depender del <c>IRegionManager</c>
    /// de Prism en los ViewModels. Mismo plan que el de los diálogos (4C.2):
    /// 1. Esta interfaz, primero con una implementación que delegaba en el IRegionManager
    ///    (<c>ServicioNavegacionPrism</c>, ya quitada).
    /// 2. Migrar las llamadas módulo a módulo. Los métodos se llaman IGUAL que en Prism
    ///    (<c>RequestNavigate</c>) para que la migración sea mecánica.
    /// 3. Cambiar la implementación por una sin Prism: <c>Nesto.Infrastructure.Navegacion.ServicioNavegacionNesto</c>,
    ///    para todos desde el tramo 4. Por eso aquí NO aparece ningún tipo de Prism: los parámetros son
    ///    <see cref="ParametrosNavegacion"/>.
    ///
    /// Cubre navegar a una vista por nombre, saber cuál es la vista activa de una región y cerrarla, abrir
    /// pestañas nuevas y, desde el 7.º tramo, los maestro-detalle con su propio ámbito de regiones
    /// (<see cref="AbrirVistaConAmbito"/> e <see cref="IConAmbitoNavegacion"/>). Lo que recibe la navegación
    /// va por <see cref="IReceptorNavegacion"/>.
    /// </summary>
    public interface IServicioNavegacion
    {
        void RequestNavigate(string regionName, string source);
        void RequestNavigate(string regionName, string source, ParametrosNavegacion parameters);

        /// <summary>La vista activa de la región; null si no hay ninguna o la región no existe. Nunca lanza.</summary>
        object VistaActiva(string regionName);

        /// <summary>Cierra la vista activa de la región (la desactiva y la quita), si la hay.</summary>
        void CerrarVistaActiva(string regionName);

        /// <summary>
        /// Quita <paramref name="vista"/> de la región, esté activa o no (la X de una pestaña del shell). Si la región no
        /// existe o la vista no está en ella, no hace nada.
        /// </summary>
        void CerrarVista(string regionName, object vista);

        /// <summary>
        /// Quita TODAS las vistas de la región (activas o no), p. ej. antes de navegar al detalle de otro elemento:
        /// en una región de una sola vista activa, las anteriores se quedan desactivadas pero dentro. Si la región
        /// no existe, no hace nada.
        /// </summary>
        void QuitarVistas(string regionName);

        /// <summary>
        /// Abre <paramref name="vista"/> como una pestaña NUEVA de la región y la activa (aunque ya haya otra igual
        /// abierta). Si ya hay una vista con <paramref name="nombre"/>, le añade un número (Clientes, Clientes2…).
        /// </summary>
        /// <remarks>Si la vista o su DataContext es un <see cref="IConAmbitoNavegacion"/>, recibe esta misma navegación
        /// (la del ámbito al que pertenece la región) antes de activarse.</remarks>
        void AbrirVistaNueva(string regionName, object vista, string nombre);

        /// <summary>
        /// Maestro-detalle: abre <paramref name="vista"/> como una pestaña NUEVA de la región, con su PROPIO ámbito de
        /// regiones (las que declara la vista no chocan con las de otra pestaña igual), y la activa. Devuelve la
        /// navegación de ese ámbito; antes de activar la vista se la entrega a ella y a su DataContext si son
        /// <see cref="IConAmbitoNavegacion"/>.
        /// </summary>
        IServicioNavegacion AbrirVistaConAmbito(string regionName, object vista);

        /// <summary>
        /// Nesto#544 (corte 2): trae al frente una vista que ya está en la región. Vale la vista o su ViewModel (su
        /// DataContext). Devuelve false si no está (p. ej. una pestaña ya cerrada cuyo ViewModel sigue vivo). Nunca lanza.
        /// </summary>
        bool ActivarVista(string regionName, object vistaOViewModel);

        /// <summary>
        /// Sugerencia 1677: el ViewModel (el DataContext) de cada vista de la región, en el orden en que entraron; la propia vista
        /// si no tiene DataContext. Vacía si la región no existe. Nunca lanza. Para buscar una pestaña abierta (p. ej. la de
        /// «Pedidos») por el tipo de su ViewModel, sin que el ViewModel conozca el tipo de la vista; para traerla al frente,
        /// <see cref="ActivarVista"/> con ese ViewModel.
        /// </summary>
        System.Collections.Generic.IReadOnlyList<object> ViewModelsDeLaRegion(string regionName);
    }

    /// <summary>
    /// Nesto#490 (4C.4): parámetros de una navegación, sin tipos de Prism. Mismo uso que
    /// <c>NavigationParameters</c>: <c>new ParametrosNavegacion { { "clienteParameter", cliente } }</c>.
    /// Quien recibe la navegación los sigue leyendo de <c>NavigationContext.Parameters</c> con las
    /// mismas claves.
    /// </summary>
    public class ParametrosNavegacion : ParametrosNesto
    {
    }
}

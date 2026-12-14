namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// NestoAPI#555: abre un pedido de venta en una pestaña. La campana de notificaciones lo usa para que
    /// pulsar un aviso que habla de un pedido (p. ej. «el pedido ha cogido picking») lleve a ese pedido.
    /// La implementación vive en la aplicación (módulo de pedidos), así ControlesUsuario no depende de él.
    /// </summary>
    public interface IAbridorPedidos
    {
        void Abrir(string empresa, int pedido);

        /// <summary>
        /// Sugerencia 1677: el pedido que se acaba de grabar desde la plantilla (nuevo, modificado o ampliado). Si hay una pestaña
        /// «Pedidos» abierta sin nada sin guardar, se reutiliza (su lista se pone al día y el pedido se lee de la API tal como ha
        /// quedado, aunque esa pestaña ya lo enseñara); si no, una pestaña nueva, como <see cref="Abrir"/>. Solo para ese camino:
        /// abrir un pedido desde cualquier otro sitio sigue siendo <see cref="Abrir"/>.
        /// </summary>
        void AbrirRecienGrabado(string empresa, int pedido);
    }
}

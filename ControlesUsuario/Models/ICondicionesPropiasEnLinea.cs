namespace ControlesUsuario.Models
{
    /// <summary>
    /// Sugerencia 1660 (11/12/26): una línea cuyo precio y descuentos no son los de hoy, sino los que pone quien la pinta (hoy, una
    /// línea nueva de abono, que copia los de la última venta de ese producto a ese cliente). <see cref="Behaviors.ProductoBehavior"/>
    /// sigue poniendo el producto, el nombre y el IVA, pero no escribe ni el precio, ni «Aplicar Dto.», ni el descuento del producto.
    /// </summary>
    public interface ICondicionesPropiasEnLinea
    {
        /// <summary>True mientras el precio y los descuentos de la línea los decida quien la pinta.</summary>
        bool CondicionesPropias { get; }
    }
}

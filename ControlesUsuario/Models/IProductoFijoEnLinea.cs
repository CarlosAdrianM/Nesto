namespace ControlesUsuario.Models
{
    /// <summary>
    /// NestoAPI#912 (10/12/26): una línea cuyo producto no se cambia desde la casilla de producto (hoy, la del regalo de bienvenida
    /// del primer pedido). <see cref="Behaviors.ProductoBehavior"/> no escribe nada en ella: leer o elegir otro producto encima no
    /// la pisa. Quien la pinta decide dónde va ese otro producto (una línea nueva).
    /// </summary>
    public interface IProductoFijoEnLinea
    {
        /// <summary>True mientras la línea no admita otro producto.</summary>
        bool ProductoFijo { get; }
    }
}

using Nesto.Infrastructure.Models;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Nesto#668: elegir UN movimiento pendiente del extracto de un proveedor (el «Liquidar con» de la factura de proveedor). Quien lo use lo
    /// recibe por constructor y no conoce la ventana: la pone el módulo PedidoCompra.
    /// </summary>
    public interface ISelectorMovimientoProveedor
    {
        /// <summary>
        /// Abre los movimientos con importe pendiente distinto de 0 del proveedor y devuelve el elegido, o null si se cancela o se cierra.
        /// </summary>
        /// <param name="empresa">Solo los de esa empresa (dos movimientos de empresas distintas no se pueden liquidar); null = todos.</param>
        Task<MovimientoExtractoProveedor> Elegir(string proveedor, string empresa = null);
    }
}

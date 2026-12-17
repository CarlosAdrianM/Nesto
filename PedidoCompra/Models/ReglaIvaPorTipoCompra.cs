using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.PedidoCompra.Models
{
    /// <summary>
    /// NestoAPI#933 (épica Nesto#660): el total de un pedido de compra COMO LA FACTURA. La misma regla que ReglaIvaPorTipoCompra de NestoAPI:
    /// las bases se agrupan por tipo de IVA y de recargo, el IVA y el recargo se redondean a 2 por tipo y el total es la suma de los tipos.
    /// </summary>
    public static class ReglaIvaPorTipoCompra
    {
        private static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

        public static decimal Total(IEnumerable<LineaPedidoCompraDTO> lineas)
            => (lineas ?? Enumerable.Empty<LineaPedidoCompraDTO>())
                .Where(l => l != null)
                .GroupBy(l => new { l.PorcentajeIva, l.PorcentajeRecargoEquivalencia })
                .Sum(g =>
                {
                    decimal baseTipo = Redondear(g.Sum(l => l.BaseImponible));
                    return baseTipo + Redondear(baseTipo * g.Key.PorcentajeIva) + Redondear(baseTipo * g.Key.PorcentajeRecargoEquivalencia);
                });
    }
}

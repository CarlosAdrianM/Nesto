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

        /// <summary>
        /// Lo que se debe al proveedor: bases e IVA por tipo MENOS el IRPF, como LinPedidoCmp.Total, prdCrearFacturaCmp y la API (17/12/26).
        /// </summary>
        public static decimal Total(IEnumerable<LineaPedidoCompraDTO> lineas) => TotalAntesIrpf(lineas) - Irpf(lineas);

        /// <summary>El IRPF retenido: round(sum(base × % IRPF) agrupado por porcentaje, 2), como prdCrearFacturaCmp.</summary>
        public static decimal Irpf(IEnumerable<LineaPedidoCompraDTO> lineas)
            => Redondear((lineas ?? Enumerable.Empty<LineaPedidoCompraDTO>())
                .Where(l => l != null && l.PorcentajeIrpf != 0)
                .GroupBy(l => l.PorcentajeIrpf)
                .Sum(g => g.Sum(l => l.BaseImponible) * g.Key));

        public static decimal TotalAntesIrpf(IEnumerable<LineaPedidoCompraDTO> lineas)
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

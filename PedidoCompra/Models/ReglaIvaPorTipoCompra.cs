using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.PedidoCompra.Models
{
    /// <summary>Nesto#663: la base, el IVA y el total de un tipo de IVA, para enseñarlos debajo de las líneas.</summary>
    public class ImporteTipoIvaCompra
    {
        public decimal PorcentajeIva { get; set; }
        public decimal PorcentajeRecargo { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal ImporteIva { get; set; }
        public decimal ImporteRecargo { get; set; }
        public decimal Total => BaseImponible + ImporteIva + ImporteRecargo;

        public string Texto
        {
            get
            {
                CultureInfo es = CultureInfo.GetCultureInfo("es-ES");
                string recargo = PorcentajeRecargo == 0 ? string.Empty
                    : $" + recargo {ReglaImputacionCompra.TextoPorcentaje(PorcentajeRecargo)} {ImporteRecargo.ToString("C", es)}";
                return $"IVA {ReglaImputacionCompra.TextoPorcentaje(PorcentajeIva)}: base {BaseImponible.ToString("C", es)} + IVA {ImporteIva.ToString("C", es)}{recargo} = {Total.ToString("C", es)}";
            }
        }
    }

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

        public static decimal TotalAntesIrpf(IEnumerable<LineaPedidoCompraDTO> lineas) => PorTipo(lineas).Sum(t => t.Total);

        /// <summary>Nesto#663: los importes de cada tipo de IVA (y de recargo), del más alto al más bajo.</summary>
        public static List<ImporteTipoIvaCompra> PorTipo(IEnumerable<LineaPedidoCompraDTO> lineas)
            => (lineas ?? Enumerable.Empty<LineaPedidoCompraDTO>())
                .Where(l => l != null)
                .GroupBy(l => new { l.PorcentajeIva, l.PorcentajeRecargoEquivalencia })
                .OrderByDescending(g => g.Key.PorcentajeIva).ThenByDescending(g => g.Key.PorcentajeRecargoEquivalencia)
                .Select(g =>
                {
                    decimal baseTipo = Redondear(g.Sum(l => l.BaseImponible));
                    return new ImporteTipoIvaCompra
                    {
                        PorcentajeIva = g.Key.PorcentajeIva,
                        PorcentajeRecargo = g.Key.PorcentajeRecargoEquivalencia,
                        BaseImponible = baseTipo,
                        ImporteIva = Redondear(baseTipo * g.Key.PorcentajeIva),
                        ImporteRecargo = Redondear(baseTipo * g.Key.PorcentajeRecargoEquivalencia)
                    };
                })
                .ToList();
    }
}

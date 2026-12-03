using Nesto.Modulos.CanalesExternos.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>
    /// Diferencia de cambio al liquidar pedidos de Amazon en otra divisa (Carlos 03/12/26: «lo que deberíamos hacer es un ajuste
    /// contra la cuenta de "cambios de divisa" cuando contabilizamos y vemos que el cambio de Amazon no coincide con el nuestro»).
    ///
    /// El prepago se apunta en euros al cambio del día en que baja el pedido (DEBE «Prepago Amazon.xx {OrderId}» en la cuenta de pago
    /// del marketplace, DatosMarkets); Amazon liquida en euros a su cambio (HABER «Liq. Pago Pedido {OrderId}» por detalle.Importe y
    /// DEBE «Liq. Promociones {OrderId}» por la promoción). La diferencia entre lo que se apuntó de prepago y lo liquidado del pedido va
    /// a diferencias de cambio para que la cuenta de pago de ese pedido quede a cero:
    /// pérdida (prepago &gt; liquidado) → HABER cuenta de pago / DEBE 66800001; ganancia → DEBE cuenta de pago / HABER 76800000.
    ///
    /// Solo se ajusta si: el pago no es en euros; el pedido no tiene devoluciones en este pago; se conoce su prepago; y la diferencia
    /// no pasa de <see cref="TOPE_PORCENTAJE"/> del prepago (si pasa no es cambio: liquidación parcial, pedido en dos pagos, prepago
    /// mal…; no se ajusta y se avisa). Regla pura: el prepago de cada pedido lo tiene que traer quien la llama (hoy no hay endpoint en
    /// la API que lo dé: ver CLAUDE.md, «Diferencia de cambio al liquidar»).
    /// </summary>
    internal static class ReglaDiferenciaCambioAmazon
    {
        /// <summary>Diferencias negativas de cambio (plan de cuentas de la empresa 1; confirmada por Carlos 03/12/26).</summary>
        internal const string CUENTA_DIFERENCIA_NEGATIVA_CAMBIO = "66800001";

        /// <summary>Diferencias positivas de cambio (plan de cuentas de la empresa 1; confirmada por Carlos 03/12/26).</summary>
        internal const string CUENTA_DIFERENCIA_POSITIVA_CAMBIO = "76800000";

        /// <summary>Más de un 3 % del prepago no es diferencia de cambio entre el día del pedido y el de la liquidación.</summary>
        internal const decimal TOPE_PORCENTAJE = 0.03M;

        internal const string MONEDA_CONTABILIDAD = "EUR";

        private static readonly Regex RegexAmazonOrderId = new Regex(@"\d{3}-\d{7}-\d{7}", RegexOptions.Compiled);

        internal sealed class AjusteCambio
        {
            internal string AmazonOrderId { get; set; }
            internal string CuentaPago { get; set; }
            internal decimal Prepago { get; set; }
            internal decimal Liquidado { get; set; }

            /// <summary>Prepago − liquidado: positiva = perdemos (66800001), negativa = ganamos (76800000).</summary>
            internal decimal Diferencia => Prepago - Liquidado;
        }

        internal sealed class Resultado
        {
            internal List<AjusteCambio> Ajustes { get; } = new List<AjusteCambio>();
            internal List<string> Avisos { get; } = new List<string>();
        }

        /// <summary>El AmazonOrderId (123-1234567-1234567) de un texto («FBA 406-…», «Amazon.co.uk 202-…»); null si no hay.</summary>
        internal static string OrderId(string texto)
        {
            Match m = RegexAmazonOrderId.Match(texto ?? string.Empty);
            return m.Success ? m.Value : null;
        }

        /// <param name="monedaPago">Moneda original del pago de Amazon (PagoCanalExterno.MonedaOriginal).</param>
        /// <param name="detalles">Detalles del pago, con los importes ya pasados a euros al cambio del pago.</param>
        /// <param name="prepagos">AmazonOrderId → prepago en euros apuntado para ese pedido (null: no se sabe, no se ajusta nada).</param>
        internal static Resultado Calcular(string monedaPago, IEnumerable<DetallePagoCanalExterno> detalles, IReadOnlyDictionary<string, decimal> prepagos)
        {
            var resultado = new Resultado();
            if (string.IsNullOrWhiteSpace(monedaPago) || string.Equals(monedaPago.Trim(), MONEDA_CONTABILIDAD, StringComparison.OrdinalIgnoreCase)
                || detalles == null)
            {
                return resultado;
            }
            if (prepagos == null)
            {
                resultado.Avisos.Add("No se ha podido leer el prepago de los pedidos: no se ajusta la diferencia de cambio de ninguno.");
                return resultado;
            }

            CultureInfo es = new CultureInfo("es-ES");
            foreach (var grupo in detalles.Where(d => OrderId(d.ExternalId) != null).GroupBy(d => OrderId(d.ExternalId)))
            {
                string orderId = grupo.Key;
                if (grupo.Any(d => d.Importe < 0))
                {
                    if (grupo.Any(d => d.Importe > 0))
                    {
                        resultado.Avisos.Add($"{orderId}: tiene una devolución en este pago; la diferencia de cambio no se ajusta.");
                    }
                    continue;
                }
                if (grupo.Select(d => d.CuentaContablePago).Distinct().Count() != 1)
                {
                    resultado.Avisos.Add($"{orderId}: viene de más de un marketplace; no se ajusta.");
                    continue;
                }
                decimal liquidado = grupo.Sum(d => d.Importe + d.Promociones);
                if (liquidado <= 0)
                {
                    continue;
                }
                if (!prepagos.TryGetValue(orderId, out decimal prepago) || prepago <= 0)
                {
                    resultado.Avisos.Add($"{orderId}: no se encuentra su prepago; la diferencia de cambio no se ajusta.");
                    continue;
                }
                var ajuste = new AjusteCambio
                {
                    AmazonOrderId = orderId,
                    CuentaPago = grupo.First().CuentaContablePago,
                    Prepago = prepago,
                    Liquidado = liquidado
                };
                if (ajuste.Diferencia == 0)
                {
                    continue;
                }
                if (Math.Abs(ajuste.Diferencia) > Math.Round(prepago * TOPE_PORCENTAJE, 2, MidpointRounding.AwayFromZero))
                {
                    resultado.Avisos.Add($"{orderId}: prepago {prepago.ToString("C", es)} y liquidado {liquidado.ToString("C", es)}: " +
                        $"la diferencia ({ajuste.Diferencia.ToString("C", es)}) pasa del {TOPE_PORCENTAJE:P0} y no es de cambio " +
                        "(¿liquidación parcial o en dos pagos?); no se ajusta: hay que mirarlo.");
                    continue;
                }
                resultado.Ajustes.Add(ajuste);
            }
            return resultado;
        }
    }
}

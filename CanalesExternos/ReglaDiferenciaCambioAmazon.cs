using Nesto.Modulos.CanalesExternos.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
    /// mal…; no se ajusta y se avisa). Regla pura: el prepago de cada pedido lo trae quien la llama (POST api/Prepagos/CanalExterno/Buscar,
    /// <see cref="PrepagosAjustables"/>; ver CLAUDE.md, «Diferencia de cambio al liquidar»).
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

            /// <summary>Lo que se pierde (prepago &gt; liquidado): va al DEBE de 66800001.</summary>
            internal decimal TotalNegativas => Ajustes.Where(a => a.Diferencia > 0).Sum(a => a.Diferencia);

            /// <summary>Lo que se gana (prepago &lt; liquidado): va al HABER de 76800000.</summary>
            internal decimal TotalPositivas => Ajustes.Where(a => a.Diferencia < 0).Sum(a => -a.Diferencia);
        }

        /// <summary>Cuántos avisos se enseñan en la confirmación; el resto, «y N más».</summary>
        internal const int MAXIMO_AVISOS_A_LA_VISTA = 15;

        /// <summary>
        /// Los prepagos de la API (Carlos 03/12/26, POST api/Prepagos/CanalExterno/Buscar) que se pueden usar para ajustar: los ids con
        /// varios prepagos (<see cref="PrepagosAmazonLeidos.ConVariosPrepagos"/>) y los apuntados en otra cuenta que la del pago no se
        /// ajustan a ciegas: quedan fuera con su aviso en <paramref name="avisos"/>. Los no encontrados no se dan: <see cref="Calcular"/> ya
        /// avisa de cada pedido del pago sin prepago. Null si no se han podido leer.
        /// </summary>
        /// <param name="excluidos">Los ids que quedan fuera con su aviso ya dado (para <see cref="Calcular"/>, que no repite el suyo).</param>
        internal static IReadOnlyDictionary<string, decimal> PrepagosAjustables(PrepagosAmazonLeidos leidos, IEnumerable<DetallePagoCanalExterno> detalles,
            List<string> avisos, out HashSet<string> excluidos)
        {
            excluidos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (leidos == null || !leidos.Leidos)
            {
                return null;
            }
            var varios = new HashSet<string>(leidos.ConVariosPrepagos ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> cuentaDelPago = (detalles ?? Enumerable.Empty<DetallePagoCanalExterno>())
                .Where(d => OrderId(d.ExternalId) != null)
                .GroupBy(d => OrderId(d.ExternalId))
                .ToDictionary(g => g.Key, g => g.First().CuentaContablePago?.Trim(), StringComparer.OrdinalIgnoreCase);
            var resultado = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, PrepagoCanalExternoModel> par in leidos.Prepagos)
            {
                string id = par.Key;
                if (!cuentaDelPago.TryGetValue(id, out string cuenta))
                {
                    continue; // no está en este pago
                }
                if (varios.Contains(id) || par.Value.NumeroPrepagos > 1)
                {
                    avisos?.Add($"{id}: tiene {Math.Max(2, par.Value.NumeroPrepagos)} prepagos apuntados; la diferencia de cambio no se ajusta: hay que mirarlo.");
                    excluidos.Add(id);
                    continue;
                }
                string cuentaPrepago = par.Value.CuentaContable?.Trim();
                if (!string.IsNullOrEmpty(cuentaPrepago) && !string.IsNullOrEmpty(cuenta) && cuentaPrepago != cuenta)
                {
                    avisos?.Add($"{id}: el prepago está en la cuenta {cuentaPrepago} y el pago en la {cuenta}; la diferencia de cambio no se ajusta.");
                    excluidos.Add(id);
                    continue;
                }
                resultado[id] = par.Value.Importe;
            }
            return resultado;
        }

        /// <summary>
        /// La parte de la confirmación de «Contabilizar pago» sobre la diferencia de cambio: lo que se va a apuntar (cuántos pedidos, total
        /// de diferencias negativas y positivas) y los avisos; o por qué no se ajusta nada. Null con un pago en euros.
        /// </summary>
        internal static string TextoConfirmacion(string monedaPago, Resultado resultado, string motivoSinLeer)
        {
            if (string.IsNullOrWhiteSpace(monedaPago) || string.Equals(monedaPago.Trim(), MONEDA_CONTABILIDAD, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            CultureInfo es = new CultureInfo("es-ES");
            var texto = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(motivoSinLeer))
            {
                texto.Append($"Diferencia de cambio: NO se ajusta ninguna, porque {motivoSinLeer.Trim()} Se contabiliza como hasta ahora.");
                return texto.ToString();
            }
            resultado ??= new Resultado();
            if (resultado.Ajustes.Count == 0)
            {
                texto.Append("Diferencia de cambio: no se ajusta ningún pedido.");
            }
            else
            {
                int pedidos = resultado.Ajustes.Count;
                texto.Append($"Diferencia de cambio: se ajusta{(pedidos == 1 ? "" : "n")} {pedidos} pedido{(pedidos == 1 ? "" : "s")}:");
                texto.Append($"\n  · Diferencias negativas: {resultado.TotalNegativas.ToString("C", es)} al debe de {CUENTA_DIFERENCIA_NEGATIVA_CAMBIO} " +
                    $"({Pedidos(resultado.Ajustes.Count(a => a.Diferencia > 0))}).");
                texto.Append($"\n  · Diferencias positivas: {resultado.TotalPositivas.ToString("C", es)} al haber de {CUENTA_DIFERENCIA_POSITIVA_CAMBIO} " +
                    $"({Pedidos(resultado.Ajustes.Count(a => a.Diferencia < 0))}).");
            }
            if (resultado.Avisos.Count > 0)
            {
                texto.Append($"\n\nAvisos ({resultado.Avisos.Count}; en esos pedidos no se ajusta nada):");
                foreach (string aviso in resultado.Avisos.Take(MAXIMO_AVISOS_A_LA_VISTA))
                {
                    texto.Append("\n  · ").Append(aviso);
                }
                if (resultado.Avisos.Count > MAXIMO_AVISOS_A_LA_VISTA)
                {
                    texto.Append($"\n  · … y {resultado.Avisos.Count - MAXIMO_AVISOS_A_LA_VISTA} más.");
                }
            }
            return texto.ToString();
        }

        private static string Pedidos(int n) => n == 1 ? "1 pedido" : $"{n} pedidos";

        /// <summary>El AmazonOrderId (123-1234567-1234567) de un texto («FBA 406-…», «Amazon.co.uk 202-…»); null si no hay.</summary>
        internal static string OrderId(string texto)
        {
            Match m = RegexAmazonOrderId.Match(texto ?? string.Empty);
            return m.Success ? m.Value : null;
        }

        /// <param name="monedaPago">Moneda original del pago de Amazon (PagoCanalExterno.MonedaOriginal).</param>
        /// <param name="detalles">Detalles del pago, con los importes ya pasados a euros al cambio del pago.</param>
        /// <param name="prepagos">AmazonOrderId → prepago en euros apuntado para ese pedido (null: no se sabe, no se ajusta nada).</param>
        /// <param name="excluidos">Ids que no se ajustan y de los que ya se ha avisado (<see cref="PrepagosAjustables"/>): se saltan sin otro aviso.</param>
        internal static Resultado Calcular(string monedaPago, IEnumerable<DetallePagoCanalExterno> detalles, IReadOnlyDictionary<string, decimal> prepagos,
            ISet<string> excluidos = null)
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
                if (excluidos != null && excluidos.Contains(orderId))
                {
                    continue;
                }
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

using FikaAmazonAPI.AmazonSpApiSDK.Models.Orders;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>
    /// IVA de cabecera y texto fiscal de los pedidos de Amazon en los que Amazon recauda el impuesto del destino
    /// (Carlos 03/12/26: «Si podemos saber cuáles son, sí, prefiero que sea automático»). Son los que tienen alguna línea que
    /// <see cref="ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon"/>. La regla COPIA lo que Administración (Enrique) ponía a mano en
    /// 2026 en la cabecera del pedido; el texto va al PRINCIPIO de los comentarios, antes del bloque «FBA 406-… / nombre / dirección».
    ///
    /// Reino Unido con «IM» es DELIBERADO: Carlos (03/12/26) dudó porque «IM» es el IVA de las importaciones con la base en el
    /// DUA, pero rectificó: «si lo están haciendo así será que lo controlan de alguna forma. No lo vamos a cambiar si está
    /// funcionando como lo hacen». El resto de países, «EX». La tabla está PENDIENTE de que Enrique la valide (el final del texto
    /// de Noruega no lo teníamos: «conforme a la legislación noruega.» es una suposición).
    ///
    /// No toca los pedidos en que Amazon NO recauda: los «Operación exenta… Canarias» y los de Reino Unido «El IVA de importación
    /// será liquidado en Reino Unido por el comprador» siguen a mano. Para añadir un país: una fila en <see cref="Paises"/>.
    /// </summary>
    internal static class ReglaFiscalImpuestoRecaudadoAmazon
    {
        internal const string IVA_IMPORTACION = "IM";
        internal const string IVA_EXENTO = "EX";

        internal sealed class DatosFiscales
        {
            internal DatosFiscales(string iva, string texto)
            {
                Iva = iva;
                Texto = texto;
            }

            /// <summary>IVA de la cabecera del pedido.</summary>
            internal string Iva { get; }

            /// <summary>Texto fiscal, primera línea de los comentarios del pedido.</summary>
            internal string Texto { get; }
        }

        /// <summary>País de destino (ISO 3166-1 alfa-2, como ShippingAddress.CountryCode) → IVA y texto.</summary>
        internal static readonly IReadOnlyDictionary<string, DatosFiscales> Paises = new Dictionary<string, DatosFiscales>(StringComparer.OrdinalIgnoreCase)
        {
            ["GB"] = new DatosFiscales(IVA_IMPORTACION,
                "El IVA ha sido recaudado y remitido a HMRC por Amazon EU S.à.r.l. conforme a la normativa de Reino Unido."),
            ["CH"] = new DatosFiscales(IVA_EXENTO,
                "El IVA ha sido recaudado y remitido a las autoridades suizas por Amazon EU S.à.r.l. conforme a las Consideraciones fiscales y reglamentarias de Suiza."),
            ["NO"] = new DatosFiscales(IVA_EXENTO,
                "El IVA ha sido recaudado y remitido a las autoridades noruegas por Amazon EU S.à.r.l. conforme a la legislación noruega."),
        };

        /// <summary>Cualquier otro país en que Amazon recaude.</summary>
        internal static readonly DatosFiscales OtroPais = new DatosFiscales(IVA_EXENTO,
            "El IVA ha sido recaudado y remitido a las autoridades correspondientes por Amazon EU S.à.r.l. conforme a la normativa del país de destino.");

        /// <summary>IVA y texto del país de destino (otro país o sin país: el genérico con «EX»).</summary>
        internal static DatosFiscales Para(string paisIso)
        {
            return !string.IsNullOrWhiteSpace(paisIso) && Paises.TryGetValue(paisIso.Trim(), out DatosFiscales datos) ? datos : OtroPais;
        }

        /// <summary>Amazon recauda el impuesto de alguna línea del pedido.</summary>
        internal static bool LoRecaudaAmazon(IEnumerable<OrderItem> lineasAmazon)
        {
            return lineasAmazon != null && lineasAmazon.Any(ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon);
        }

        /// <summary>Todos los textos fiscales que pone esta regla.</summary>
        internal static IEnumerable<string> Textos => Paises.Values.Select(d => d.Texto).Concat(new[] { OtroPais.Texto });

        /// <summary>
        /// Si Amazon recauda el impuesto de alguna línea, pone el IVA de cabecera del país y su texto fiscal al principio de los
        /// comentarios, y devuelve true (las líneas se tienen que calcular sin IVA). Si no, no toca nada y devuelve false.
        /// Idempotente: si los comentarios ya llevan uno de los textos fiscales de la regla no se añade otro.
        /// </summary>
        internal static bool AplicarAlPedido(PedidoCanalExterno pedido, IEnumerable<OrderItem> lineasAmazon)
        {
            if (pedido?.Pedido == null || !LoRecaudaAmazon(lineasAmazon))
            {
                return false;
            }
            DatosFiscales datos = Para(pedido.PaisISO);
            pedido.Pedido.iva = datos.Iva;
            string comentarios = pedido.Pedido.comentarios ?? string.Empty;
            if (!Textos.Any(t => comentarios.Contains(t)))
            {
                pedido.Pedido.comentarios = datos.Texto + "\r\n" + comentarios;
            }
            return true;
        }
    }
}

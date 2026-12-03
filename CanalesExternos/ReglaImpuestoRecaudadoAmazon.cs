using FikaAmazonAPI.AmazonSpApiSDK.Models.Orders;
using Nesto.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>
    /// Impuesto que recauda y remite Amazon (Carlos 03/12/26, caso 932434, novedad 1545).
    /// Cuando una línea viene con TaxCollection.Model = MarketplaceFacilitator o LowValueGoods (Suiza, a veces Reino Unido…), Amazon cobra al
    /// cliente el impuesto del país de destino, lo ingresa él y no nos lo paga: ItemPrice/ShippingPrice vienen CON ese impuesto y
    /// el OrderTotal también. El prepago tiene que ser lo que nos pagan (OrderTotal − impuesto recaudado) y las líneas se calculan
    /// sobre el importe sin ese impuesto. En las líneas sin facilitador no cambia nada.
    /// El IVA de la cabecera y el texto fiscal los pone ReglaFiscalImpuestoRecaudadoAmazon (Carlos 03/12/26); aquí solo el prepago
    /// y una línea informativa del prepago al final de los comentarios.
    /// </summary>
    internal static class ReglaImpuestoRecaudadoAmazon
    {
        /// <summary>Línea informativa del prepago al final de los comentarios. Que el IVA lo recauda Amazon solo lo dice el texto
        /// fiscal de la primera línea (ReglaFiscalImpuestoRecaudadoAmazon): un único texto fiscal; esta línea solo explica por qué
        /// el prepago no es el TOTAL PEDIDO de la línea de antes.</summary>
        internal const string PREFIJO_COMENTARIO = "PREPAGO:";

        /// <summary>Amazon recauda el impuesto de esta línea: TaxCollection.Model = MarketplaceFacilitator o LowValueGoods.</summary>
        internal static bool LoRecaudaAmazon(OrderItem linea)
        {
            // Model es un enum en la librería (FikaAmazonAPI 1.9.23: TaxCollection.ModelEnum solo tiene MarketplaceFacilitator y
            // LowValueGoods). Carlos 03/12/26: LowValueGoods (envíos de poco valor en que Amazon también recauda) se trata IGUAL
            // que el facilitador: el prepago y las líneas sin ese impuesto.
            TaxCollection.ModelEnum? modelo = linea?.TaxCollection?.Model;
            return modelo == TaxCollection.ModelEnum.MarketplaceFacilitator || modelo == TaxCollection.ModelEnum.LowValueGoods;
        }

        /// <summary>ItemTax + ShippingTax − ShippingDiscountTax − PromotionDiscountTax de la línea si lo recauda Amazon; si no, 0.
        /// (La librería no trae GiftWrapTax en OrderItem.)</summary>
        internal static decimal ImpuestoLinea(OrderItem linea)
        {
            if (!LoRecaudaAmazon(linea))
            {
                return 0;
            }
            return Importe(linea.ItemTax) + Importe(linea.ShippingTax) - Importe(linea.ShippingDiscountTax) - Importe(linea.PromotionDiscountTax);
        }

        /// <summary>Impuesto recaudado por Amazon de todo el pedido, en la divisa del pedido.</summary>
        internal static decimal ImpuestoRecaudado(IEnumerable<OrderItem> lineas)
        {
            return lineas == null ? 0 : lineas.Sum(ImpuestoLinea);
        }

        /// <summary>Importe del producto sobre el que se calcula la base: ItemPrice, menos ItemTax si lo recauda Amazon.</summary>
        internal static decimal PrecioProducto(OrderItem linea)
        {
            return Importe(linea.ItemPrice) - (LoRecaudaAmazon(linea) ? Importe(linea.ItemTax) : 0);
        }

        /// <summary>Importe de los portes: ShippingPrice, menos ShippingTax si lo recauda Amazon.</summary>
        internal static decimal PrecioPortes(OrderItem linea)
        {
            return Importe(linea.ShippingPrice) - (LoRecaudaAmazon(linea) ? Importe(linea.ShippingTax) : 0);
        }

        /// <summary>Importe del descuento de portes: ShippingDiscount, menos ShippingDiscountTax si lo recauda Amazon.</summary>
        internal static decimal DescuentoPortes(OrderItem linea)
        {
            return Importe(linea.ShippingDiscount) - (LoRecaudaAmazon(linea) ? Importe(linea.ShippingDiscountTax) : 0);
        }

        /// <summary>Importe del prepago: (OrderTotal − impuesto recaudado) × cambio, a 2 decimales AwayFromZero.</summary>
        internal static decimal ImportePrepago(decimal totalPedidoDivisa, decimal impuestoRecaudado, decimal cambioDivisas)
        {
            return Math.Round((totalPedidoDivisa - impuestoRecaudado) * cambioDivisas, 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>«PREPAGO: 55,11 € (sin los 4,46 CHF de impuesto que recauda Amazon)»; sin prepago, solo lo de dentro del paréntesis.</summary>
        internal static string TextoComentario(decimal? importePrepago, decimal impuestoRecaudado, string divisa)
        {
            CultureInfo es = new CultureInfo("es-ES");
            string sinImpuesto = string.Format("sin los {0} {1} de impuesto que recauda Amazon", impuestoRecaudado.ToString("N2", es), divisa);
            return importePrepago.HasValue
                ? string.Format("{0} {1} ({2})", PREFIJO_COMENTARIO, importePrepago.Value.ToString("C", es), sinImpuesto)
                : string.Format("{0} {1}", PREFIJO_COMENTARIO, sinImpuesto);
        }

        /// <summary>
        /// Ajusta el prepago del canal externo y el comentario del pedido con las líneas ya leídas de Amazon. Idempotente: el prepago
        /// se recalcula siempre desde el total original guardado al transformar el pedido (no se resta sobre lo ya restado) y la línea
        /// del comentario solo se añade si no está. Sin impuesto recaudado no se toca nada (el prepago queda exactamente como hoy).
        /// </summary>
        internal static void AplicarAlPedido(PedidoCanalExterno pedido, IEnumerable<OrderItem> lineasAmazon, string divisa)
        {
            if (pedido?.Pedido == null)
            {
                return;
            }
            decimal impuesto = ImpuestoRecaudado(lineasAmazon);
            if (impuesto <= 0)
            {
                return;
            }

            decimal? importePrepago = null;
            if (pedido.TotalPedidoDivisa.HasValue)
            {
                PrepagoDTO prepago = pedido.Pedido.Prepagos?.FirstOrDefault(p => p.Origen == PrepagoDTO.ORIGEN_CANAL_EXTERNO);
                if (prepago != null)
                {
                    prepago.Importe = ImportePrepago(pedido.TotalPedidoDivisa.Value, impuesto, pedido.CambioDivisasPedido);
                    importePrepago = prepago.Importe;
                }
            }

            string comentarios = pedido.Pedido.comentarios ?? string.Empty;
            if (!comentarios.Contains(PREFIJO_COMENTARIO))
            {
                if (comentarios.Length > 0 && !comentarios.EndsWith("\n"))
                {
                    comentarios += "\r\n";
                }
                pedido.Pedido.comentarios = comentarios + TextoComentario(importePrepago, impuesto, divisa) + "\r\n";
            }
        }

        private static decimal Importe(Money dinero)
        {
            if (dinero == null || string.IsNullOrWhiteSpace(dinero.Amount))
            {
                return 0;
            }
            return decimal.TryParse(dinero.Amount, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal valor) ? valor : 0;
        }
    }
}

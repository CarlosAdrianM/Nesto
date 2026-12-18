using Nesto.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.PedidoCompra.Models
{
    public class PedidoCompraDTO : PedidoBase<LineaPedidoCompraDTO>
    {
        public PedidoCompraDTO()
        {
            Lineas = new List<LineaPedidoCompraDTO>();
        }
        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Proveedor { get; set; }
        public string Contacto { get; set; }
        public DateTime Fecha { get; set; }
        public string FormaPago { get; set; }
        public string PlazosPago { get; set; }
        public DateTime PrimerVencimiento { get; set; }
        public int DiasEnServir { get; set; }
        public string CodigoIvaProveedor { get; set; }
        public string FacturaProveedor { get; set; }
        public string Comentarios { get; set; }
        public string Nombre { get; set; }
        public string Direccion { get; set; }
        public string PeriodoFacturacion { get; set; }
        public string PathPedido { get; set; }
        public string CorreoRecepcionPedidos { get; set; }
        /// <summary>
        /// Nesto#662 (NestoAPI#932): la versión que da el GET del pedido; se devuelve al guardar los cambios (PUT …/Cambios) y si en el
        /// servidor ya no está igual, 409 PEDIDO_COMPRA_CAMBIADO. Null con una API anterior o en un pedido sin crear.
        /// </summary>
        public string Version { get; set; }
        /*
        public decimal BaseImponible => Math.Round(Lineas.Sum(l => l.BaseImponible), 2, MidpointRounding.AwayFromZero);
        public decimal Total => Math.Round(Lineas.Sum(l => l.Total), 2, MidpointRounding.AwayFromZero);
        
        public string Usuario { get; set; }
        */

        /// <summary>
        /// NestoAPI#933: el total como la factura (y como la API): bases agrupadas por tipo de IVA y de recargo, IVA y recargo redondeados
        /// POR TIPO. Con un solo tipo, lo mismo que antes; con varios, puede cambiar un céntimo.
        /// </summary>
        public override decimal Total => ReglaIvaPorTipoCompra.Total(Lineas);

        /// <summary>El IRPF retenido del pedido (17/12/26): el Total ya lo resta, como LinPedidoCmp.Total.</summary>
        public decimal ImporteIrpf => ReglaIvaPorTipoCompra.Irpf(Lineas);
        public decimal TotalAntesIrpf => ReglaIvaPorTipoCompra.TotalAntesIrpf(Lineas);

        public override ICollection<LineaPedidoCompraDTO> Lineas { get; set; }
        public new IEnumerable<ParametrosIvaBase> ParametrosIva { get; set; }
    }
}

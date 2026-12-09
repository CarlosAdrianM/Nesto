using System;
using System.Collections.Generic;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Respuesta de GET api/Bancos/PagoMetaPendiente (NestoAPI, Infraestructure/PedidosCompra/FacturasMeta/PagoMetaPendiente.cs,
    /// Carlos 09/12/26): la factura de Meta (proveedor 1252) pendiente de pago de ese importe y a ±5 días del cargo de PayPal.
    /// </summary>
    public class PagoMetaPendienteDTO
    {
        public string Empresa { get; set; }
        public string Proveedor { get; set; }
        public decimal Importe { get; set; }
        public DateTime Fecha { get; set; }
        public bool Encontrada { get; set; }
        /// <summary>Varias igual de cercanas: la API no elige ninguna (van todas en <see cref="Candidatas"/>).</summary>
        public bool Dudoso { get; set; }
        /// <summary>La que se paga (null si no hay o es dudoso).</summary>
        public FacturaMetaPendienteDTO Factura { get; set; }
        /// <summary>Las de ese importe en la ventana, de la más cercana a la más lejana.</summary>
        public List<FacturaMetaPendienteDTO> Candidatas { get; set; } = [];
        public string Mensaje { get; set; }
    }

    /// <summary>Una cartera pendiente del proveedor de Meta (ExtractoProveedor).</summary>
    public class FacturaMetaPendienteDTO
    {
        /// <summary>ExtractoProveedor.[NºOrden]: lo que se liquida al pagar.</summary>
        public int NumeroOrden { get; set; }
        public string Contacto { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>Nuestro número de factura (NºDocumento).</summary>
        public string Documento { get; set; }
        /// <summary>El número de Meta (FBADS-…).</summary>
        public string DocumentoProveedor { get; set; }
        public decimal ImportePendiente { get; set; }
        public string Delegacion { get; set; }
        public string FormaVenta { get; set; }
        /// <summary>Días entre la factura y el cargo.</summary>
        public int Dias { get; set; }
    }
}

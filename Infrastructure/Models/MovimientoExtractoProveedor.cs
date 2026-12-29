using System;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// Nesto#668: un movimiento pendiente del extracto de un proveedor (GET api/ExtractoProveedores/Pendientes). Importe positivo = se le debe
    /// (factura o efecto); negativo = a favor nuestro (pago, abono o anticipo).
    /// </summary>
    public class MovimientoExtractoProveedor
    {
        /// <summary>El nº de orden del extracto: con <see cref="Empresa"/>, lo que identifica el movimiento para liquidar contra él.</summary>
        public int Id { get; set; }
        public string Empresa { get; set; }
        public int Asiento { get; set; }
        public string Proveedor { get; set; }
        public string Contacto { get; set; }
        public DateTime Fecha { get; set; }
        public string TipoApunte { get; set; }
        public string Documento { get; set; }
        /// <summary>El número de factura del proveedor.</summary>
        public string DocumentoProveedor { get; set; }
        public string Efecto { get; set; }
        public string Concepto { get; set; }
        public decimal Importe { get; set; }
        public decimal ImportePendiente { get; set; }
        public DateTime? Vencimiento { get; set; }
        public string Estado { get; set; }
        public string FormaPago { get; set; }
        public string Delegacion { get; set; }
        public string FormaVenta { get; set; }
    }
}

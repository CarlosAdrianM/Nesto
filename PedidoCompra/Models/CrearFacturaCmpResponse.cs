namespace Nesto.Modulos.PedidoCompra.Models
{
    public class CrearFacturaCmpResponse
    {      
        public int AsientoFactura { get; set; }
        public int AsientoPago { get; set; }
        public bool Exito { get; set; }
        public int Factura { get; set; }
        public int Pedido { get; set; }
        /// <summary>NestoAPI#384: la factura del proveedor ya estaba contabilizada y el
        /// servidor no ha creado nada (idempotencia al reintentar tras un error).</summary>
        public bool YaExistia { get; set; }

        // ---- Nesto#660 (NestoAPI#930 y #939)
        public decimal ImporteFactura { get; set; }
        public bool Ensayo { get; set; }
        /// <summary>Solo en el ensayo.</summary>
        public PrevisualizacionFacturaCompra Previsualizacion { get; set; }
        /// <summary>El pago por banco o la liquidación hechos (null si no se pidieron).</summary>
        public PagoFacturaCompra Pago { get; set; }
    }
}

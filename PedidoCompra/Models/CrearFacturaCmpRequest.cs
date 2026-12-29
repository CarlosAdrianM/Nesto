using Newtonsoft.Json;

namespace Nesto.Modulos.PedidoCompra.Models
{
    public class CrearFacturaCmpRequest
    {
        public PedidoCompraDTO Pedido { get; set; }        
        public bool CrearPago { get; set; }
        public string ContraPartidaPago { get; set; }
        public string Documento { get; set; } // para poner datos que nos interese guardar
        /// <summary>
        /// NestoAPI#668 / Nesto#536: opcional. Si viene, el pedido, el albarán y la factura van con esta
        /// fecha y el pago se queda con la del pedido (la del movimiento del banco).
        /// </summary>
        public System.DateTime? FechaFactura { get; set; }

        // ---- Nesto#660, ventana «Factura de proveedor»: aditivos. Sin ellos no viajan y todo es como siempre.
        /// <summary>El total de la factura en papel: si no coincide, la API avisa (NestoAPI#930).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public decimal? TotalEsperado { get; set; }
        /// <summary>No escribe nada: devuelve la previsión.</summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Ensayo { get; set; }
        /// <summary>NestoAPI#939: pagarla por este banco con <see cref="FechaApunte"/>. No con <see cref="LiquidarConOrden"/>.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Banco { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public System.DateTime? FechaApunte { get; set; }
        /// <summary>NestoAPI#939: liquidarla con este movimiento del extracto del proveedor (su nº de orden), sin otro pago.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? LiquidarConOrden { get; set; }
    }
}

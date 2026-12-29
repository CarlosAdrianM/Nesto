using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra.Models;
using Newtonsoft.Json;
using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra
{
    /// <summary>Nesto#660: lo que la ventana «Factura de proveedor» pide a la API.</summary>
    public interface IServicioFacturaProveedor
    {
        /// <summary>GET api/FacturasProveedor/PuedeUsar: de momento, solo Carlos. Decide quién VE la ventana, nada más.</summary>
        Task<bool> PuedeUsar();
        /// <summary>El pedido en blanco del proveedor (forma y plazos de pago, IVA) con el vencimiento contado desde esa fecha. No graba nada.</summary>
        /// <exception cref="PedidoCompraNuevoException">No existe, no tiene condiciones de pago…, con el mensaje de la API.</exception>
        Task<PedidoCompraDTO> Cabecera(string empresa, string proveedor, DateTime fecha);
        /// <summary>Los datos de la factura leídos del PDF. La API no lo guarda.</summary>
        Task<LecturaFacturaPdf> LeerPdf(string ruta);
        /// <summary>POST api/PedidosCompra/CrearAlbaranYFactura: con Ensayo no escribe nada; sin él, todo o nada.</summary>
        /// <exception cref="FechaCompraNoPermitidaException">Compras cerradas en esa fecha. No se ha creado nada.</exception>
        /// <exception cref="FacturaCompraApiException">La API ha dicho que no, con su mensaje. No se ha creado nada.</exception>
        Task<CrearFacturaCmpResponse> Contabilizar(CrearFacturaCmpRequest peticion);
        /// <summary>Une el PDF a una factura ya creada y a su asiento. Repetirlo es inocuo. Lanza con el mensaje de la API.</summary>
        Task UnirPdf(string empresa, int factura, string ruta);
    }

    public class ServicioFacturaProveedor : IServicioFacturaProveedor
    {
        internal const string URL_PUEDE_USAR = "FacturasProveedor/PuedeUsar";
        internal const string URL_LEER = "FacturasProveedor/Leer";
        internal const string URL_CONTABILIZAR = "PedidosCompra/CrearAlbaranYFactura";

        private readonly IClienteApiFactory _clienteApiFactory;
        private readonly ServicioAdjuntosApi _nucleo;

        public ServicioFacturaProveedor(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
            _nucleo = new ServicioAdjuntosApi(_clienteApiFactory);
        }

        public Task<bool> PuedeUsar() => _nucleo.Leer<bool>(URL_PUEDE_USAR, "comprobar el permiso de la factura de proveedor");

        public async Task<PedidoCompraDTO> Cabecera(string empresa, string proveedor, DateTime fecha)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage respuesta = await client.GetAsync(TextosFacturaProveedor.UrlCabecera(empresa, proveedor, fecha)).ConfigureAwait(false);
                string json = await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                return respuesta.IsSuccessStatusCode
                    ? JsonConvert.DeserializeObject<PedidoCompraDTO>(json)
                    : throw new PedidoCompraNuevoException(TextosPedidoCompraNuevo.MensajeError(respuesta.StatusCode, json), respuesta.StatusCode);
            }
        }

        public Task<LecturaFacturaPdf> LeerPdf(string ruta) => _nucleo.SubirUno<LecturaFacturaPdf>(URL_LEER, ruta, "leer la factura");

        public async Task<CrearFacturaCmpResponse> Contabilizar(CrearFacturaCmpRequest peticion)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json"))
            {
                HttpResponseMessage respuesta = await client.PostAsync(URL_CONTABILIZAR, contenido).ConfigureAwait(false);
                string json = await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw (Exception)FechaCompraNoPermitidaException.DesdeRespuesta((int)respuesta.StatusCode, json)
                        ?? FacturaCompraApiException.DesdeRespuesta(respuesta.StatusCode, json);
                }
                return JsonConvert.DeserializeObject<CrearFacturaCmpResponse>(json);
            }
        }

        public async Task UnirPdf(string empresa, int factura, string ruta)
            => _ = await _nucleo.SubirUno<object>(TextosFacturaProveedor.UrlDocumentos(empresa, factura), ruta, "unir el PDF a la factura").ConfigureAwait(false);
    }
}

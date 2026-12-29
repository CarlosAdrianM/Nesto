using Nesto.Modulos.PedidoCompra.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra
{
    public interface IPedidoCompraService
    {
        Task<PedidoCompraDTO> CargarPedido(string empresa, int pedido);
        Task<ObservableCollection<PedidoCompraLookup>> CargarPedidos();
        Task<List<PedidoCompraDTO>> CargarPedidosAutomaticos(string empresa);
        Task<LineaPedidoCompraDTO> LeerProducto(string empresa, string producto, string proveedor, string ivaCabecera);
        /// <summary>Nesto#647: los productos de un código de barras (la llamada del núcleo común); null si la API no contesta bien.</summary>
        Task<List<ControlesUsuario.Models.ProductoCodigoBarrasDuplicado>> BuscarProductosPorCodigoBarras(string empresa, string codigo);
        Task<PedidoCompraDTO> AmpliarHastaStockMaximo(PedidoCompraDTO model);
        Task<int> CrearPedido(PedidoCompraDTO pedido);
        /// <summary>
        /// Nesto#661: un pedido nuevo en blanco (Id 0, sin líneas) con la forma y los plazos de pago, el IVA y el primer vencimiento del
        /// proveedor (GET api/PedidosCompra/{empresa}/Nuevo). No graba nada.
        /// </summary>
        /// <exception cref="PedidoCompraNuevoException">404 (no existe), 409 (sin condiciones de pago) o 400, con el mensaje de la API.</exception>
        Task<PedidoCompraDTO> CargarPedidoNuevo(string empresa, string proveedor);
        Task ModificarPedido(PedidoCompraDTO pedido);
        /// <summary>
        /// Nesto#662: guarda los cambios de cabecera y líneas de un pedido que ya existe (PUT api/PedidosCompra/{empresa}/{pedido}/Cambios,
        /// NestoAPI#932) con la versión que dio el GET. Las líneas con albarán no se tocan y vienen en LineasNoModificables.
        /// </summary>
        /// <exception cref="GuardarPedidoCompraApiException">409 PEDIDO_COMPRA_CAMBIADO, 404, 400 o 403 con el mensaje de la API.</exception>
        Task<ResultadoGuardarPedidoCompra> GuardarCambios(string empresa, int pedido, PeticionGuardarPedidoCompra peticion);
        Task<CrearFacturaCmpResponse> CrearAlbaranYFactura(CrearFacturaCmpRequest request);
        /// <summary>
        /// Carlos 11/12/26: SOLO el albarán de un pedido de compra que ya existe (POST api/PedidosCompra/{empresa}/{pedido}/Albaran).
        /// Con <see cref="PeticionAlbaranCompra.Ensayo"/> no escribe nada.
        /// </summary>
        /// <exception cref="AlbaranCompraApiException">404, 409 o 400 con el mensaje de la API y, si viene, el detalle por línea.</exception>
        Task<ResultadoAlbaranCompra> CrearAlbaran(string empresa, int pedido, PeticionAlbaranCompra peticion);
        /// <summary>
        /// Carlos 11/12/26: ¿quien usa Nesto puede crear el albarán de un pedido de compra? (GET api/PedidosCompra/Albaran/PuedeCrear;
        /// solo Compras, Administración, Dirección e Informática). Se pregunta UNA vez por sesión (la respuesta se guarda); null si no se
        /// sabe (fallo, 404 de una API anterior o respuesta rara), y entonces no se guarda y el botón se ve como antes. Nunca lanza.
        /// </summary>
        Task<bool?> PuedeCrearAlbaran();
        /// <summary>
        /// Nesto#665: la factura de un pedido de compra que ya tiene albarán (POST api/PedidosCompra/{empresa}/{pedido}/Factura).
        /// Con <see cref="PeticionFacturaCompra.Ensayo"/> no escribe nada.
        /// </summary>
        /// <exception cref="FacturaCompraApiException">404, 409, 403 o 400 con el mensaje de la API.</exception>
        Task<ResultadoFacturaCompra> CrearFactura(string empresa, int pedido, PeticionFacturaCompra peticion);
        /// <summary>
        /// Nesto#665: ¿quien usa Nesto puede crear la factura de un pedido de compra? (GET api/PedidosCompra/Factura/PuedeCrear). Una vez
        /// por sesión; null si no se sabe (fallo o API anterior). Nunca lanza.
        /// </summary>
        Task<bool?> PuedeCrearFactura();
        /// <summary>Nesto#663: una cuenta del plan (el servicio común de cuentas contables); null si no existe, está anulada o no se ha podido leer.</summary>
        Task<ControlesUsuario.Models.CuentaContableDTO> BuscarCuenta(string empresa, string cuenta);
        /// <summary>Nesto#663: las formas de venta (el servicio común).</summary>
        Task<List<ControlesUsuario.Models.FormaVentaItem>> CargarFormasVenta(string empresa);
        /// <summary>
        /// Nesto#663 (NestoAPI#931): las últimas facturas del proveedor y la propuesta sacada de la última (cuenta, texto, IVA, delegación,
        /// forma de venta, departamento y centro de coste). Solo lectura.
        /// </summary>
        /// <exception cref="FacturasAnterioresCompraException">403 (sin permiso) u otro error, con el mensaje que hay que enseñar.</exception>
        Task<FacturasAnterioresCompra> LeerFacturasAnteriores(string empresa, string proveedor);
    }
}

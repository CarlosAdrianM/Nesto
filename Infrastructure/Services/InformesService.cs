using Nesto.Informes;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// Cliente de los endpoints api/Informes/* de NestoAPI. Todos los informes se consumen
    /// a través de esta clase para centralizar autenticación, URL base y serialización JSON.
    public class InformesService : IInformesService
    {
        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        /// <summary>El tiempo de espera de siempre (el de HttpClient por defecto).</summary>
        internal static readonly TimeSpan TIEMPO_ESPERA = TimeSpan.FromSeconds(100);

        public InformesService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        /// <summary>
        /// Nesto#639: de la fábrica común (token y aviso de bloqueos), sin reintentos y con el tiempo de espera de siempre: son
        /// informes que el servidor tarda en generar y no se relanzan. Sin fábrica (tests), a mano como antes. La dirección base, la
        /// de la configuración.
        /// </summary>
        internal HttpClient CrearCliente()
        {
            HttpClient client = _clienteApiFactory != null ? _clienteApiFactory.CrearSinReintentos(TIEMPO_ESPERA) : new HttpClient();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);
            return client;
        }

        public async Task<List<ResumenVentasModel>> LeerResumenVentas(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas)
            => await GetAsync<List<ResumenVentasModel>>(
                $"Informes/ResumenVentas?fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}&soloFacturas={soloFacturas.ToString().ToLower()}",
                "el resumen de ventas").ConfigureAwait(false);

        public async Task<byte[]> DescargarResumenVentasPdf(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas)
            => await GetBytesAsync(UrlResumenVentasPdf(fechaDesde, fechaHasta, soloFacturas, separarUnionLaser: false),
                "el PDF del resumen de ventas").ConfigureAwait(false);

        public async Task<byte[]> DescargarResumenVentasUnionLaserPdf(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas)
            => await GetBytesConTextoDeErrorAsync(UrlResumenVentasPdf(fechaDesde, fechaHasta, soloFacturas, separarUnionLaser: true)).ConfigureAwait(false);

        /// <summary>GET api/Informes/ResumenVentas/Pdf; con <paramref name="separarUnionLaser"/>, la variante de la sugerencia 1533.</summary>
        public static string UrlResumenVentasPdf(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas, bool separarUnionLaser)
            => $"Informes/ResumenVentas/Pdf?fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}&soloFacturas={soloFacturas.ToString().ToLower()}"
               + (separarUnionLaser ? "&separarUnionLaser=true" : string.Empty);

        public async Task<List<ControlPedidosModel>> LeerControlPedidos()
            => await GetAsync<List<ControlPedidosModel>>("Informes/ControlPedidos", "el control de pedidos").ConfigureAwait(false);

        public async Task<byte[]> DescargarControlPedidosPdf()
            => await GetBytesAsync("Informes/ControlPedidos/Pdf", "el PDF del control de pedidos").ConfigureAwait(false);

        public async Task<List<DetalleRapportsModel>> LeerDetalleRapports(DateTime fechaDesde, DateTime fechaHasta, string listaVendedores)
            => await GetAsync<List<DetalleRapportsModel>>(
                $"Informes/DetalleRapports?fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}&listaVendedores={Uri.EscapeDataString(listaVendedores ?? string.Empty)}",
                "el detalle de rapports").ConfigureAwait(false);

        public async Task<byte[]> DescargarDetalleRapportsPdf(DateTime fechaDesde, DateTime fechaHasta, string listaVendedores)
            => await GetBytesAsync(
                $"Informes/DetalleRapports/Pdf?fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}&listaVendedores={Uri.EscapeDataString(listaVendedores ?? string.Empty)}",
                "el PDF del detalle de rapports").ConfigureAwait(false);

        // NestoAPI#350: balances y cuentas de resultados (BPY, PGP...) generados por el servidor.
        public async Task<byte[]> DescargarBalancePdf(string empresa, string numero, DateTime desde, DateTime hasta)
            => await GetBytesAsync(
                $"Informes/Balance/Pdf?empresa={Uri.EscapeDataString(empresa)}&numero={Uri.EscapeDataString(numero)}&desde={desde:yyyy-MM-dd}&hasta={hasta:yyyy-MM-dd}",
                "el PDF del balance").ConfigureAwait(false);

        /// <summary>Lo que se enseña si la API publicada todavía no tiene el endpoint (404).</summary>
        public const string MENSAJE_INFORME_NO_ESTA_EN_EL_SERVIDOR = "Este informe todavía no está en el servidor: hay que actualizar NestoAPI.";

        // Carlos 02/12/26: la cuenta de explotación por sedes (Algete, Reina, Alcobendas). Sin empresa: el informe ya junta las que tocan.
        public async Task<byte[]> DescargarCuentaExplotacionSedesPdf(DateTime desde, DateTime hasta)
            => await GetBytesConTextoDeErrorAsync(UrlCuentaExplotacionSedesPdf(desde, hasta), MENSAJE_INFORME_NO_ESTA_EN_EL_SERVIDOR).ConfigureAwait(false);

        public async Task<bool> PuedeVerCuentaExplotacionSedes()
            => await GetAsync<bool>("Informes/CuentaExplotacionSedes/PuedeVer", "si puede ver la cuenta de explotación por sedes").ConfigureAwait(false);

        /// <summary>GET api/Informes/CuentaExplotacionSedes/Pdf (separarCursos, el de la API por defecto).</summary>
        public static string UrlCuentaExplotacionSedesPdf(DateTime desde, DateTime hasta)
            => $"Informes/CuentaExplotacionSedes/Pdf?desde={desde:yyyy-MM-dd}&hasta={hasta:yyyy-MM-dd}";

        public async Task<List<ExtractoContableModel>> LeerExtractoContable(string empresa, string cuenta, DateTime fechaDesde, DateTime fechaHasta)
            => await GetAsync<List<ExtractoContableModel>>(
                $"Informes/ExtractoContable?empresa={Uri.EscapeDataString(empresa)}&cuenta={Uri.EscapeDataString(cuenta)}&fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}",
                "el extracto contable").ConfigureAwait(false);

        public async Task<byte[]> DescargarExtractoContablePdf(string empresa, string cuenta, DateTime fechaDesde, DateTime fechaHasta)
            => await GetBytesAsync(
                $"Informes/ExtractoContable/Pdf?empresa={Uri.EscapeDataString(empresa)}&cuenta={Uri.EscapeDataString(cuenta)}&fechaDesde={fechaDesde:yyyy-MM-dd}&fechaHasta={fechaHasta:yyyy-MM-dd}",
                "el PDF del extracto contable").ConfigureAwait(false);

        public async Task<List<UbicacionesInventarioModel>> LeerUbicacionesInventario(string empresa = "1")
            => await GetAsync<List<UbicacionesInventarioModel>>(
                $"Informes/UbicacionesInventario?empresa={Uri.EscapeDataString(empresa)}",
                "las ubicaciones de inventario").ConfigureAwait(false);

        public async Task<byte[]> DescargarUbicacionesInventarioPdf(string empresa = "1")
            => await GetBytesAsync(
                $"Informes/UbicacionesInventario/Pdf?empresa={Uri.EscapeDataString(empresa)}",
                "el PDF de las ubicaciones de inventario").ConfigureAwait(false);

        public async Task<List<KitsQueSePuedenMontarModel>> LeerKitsQueSePuedenMontar(string empresa, string fecha, string almacen, string filtroRutas)
            => await GetAsync<List<KitsQueSePuedenMontarModel>>(
                $"Informes/KitsQueSePuedenMontar?empresa={Uri.EscapeDataString(empresa)}&fecha={Uri.EscapeDataString(fecha)}&almacen={Uri.EscapeDataString(almacen)}&filtroRutas={Uri.EscapeDataString(filtroRutas)}",
                "los kits que se pueden montar").ConfigureAwait(false);

        public async Task<byte[]> DescargarKitsQueSePuedenMontarPdf(string empresa, string fecha, string almacen, string filtroRutas)
            => await GetBytesAsync(
                $"Informes/KitsQueSePuedenMontar/Pdf?empresa={Uri.EscapeDataString(empresa)}&fecha={Uri.EscapeDataString(fecha)}&almacen={Uri.EscapeDataString(almacen)}&filtroRutas={Uri.EscapeDataString(filtroRutas)}",
                "el PDF de los kits que se pueden montar").ConfigureAwait(false);

        public async Task<List<MontarKitProductosModel>> LeerMontarKitProductos(int traspaso)
            => await GetAsync<List<MontarKitProductosModel>>(
                $"Informes/MontarKitProductos?traspaso={traspaso}",
                "los productos del kit a montar").ConfigureAwait(false);

        public async Task<byte[]> DescargarMontarKitProductosPdf(int traspaso)
            => await GetBytesAsync(
                $"Informes/MontarKitProductos/Pdf?traspaso={traspaso}",
                "el PDF del kit a montar").ConfigureAwait(false);

        public async Task<List<ManifiestoAgenciaModel>> LeerManifiestoAgencia(string empresa, int agencia, DateTime fecha)
            => await GetAsync<List<ManifiestoAgenciaModel>>(
                $"Informes/ManifiestoAgencia?empresa={Uri.EscapeDataString(empresa)}&agencia={agencia}&fecha={fecha:yyyy-MM-dd}",
                "el manifiesto de la agencia").ConfigureAwait(false);

        // Nesto#340 (RDLC→QuestPDF): el manifiesto lo renderiza el backend; aquí solo se descarga.
        public async Task<byte[]> DescargarManifiestoAgenciaPdf(string empresa, int agencia, DateTime fecha)
            => await GetBytesAsync(
                $"Informes/ManifiestoAgencia/Pdf?empresa={Uri.EscapeDataString(empresa)}&agencia={agencia}&fecha={fecha:yyyy-MM-dd}",
                "el PDF del manifiesto de la agencia").ConfigureAwait(false);

        public async Task<List<PickingModel>> LeerPicking(int picking, string empresa = "1", int personas = 1)
            => await GetAsync<List<PickingModel>>(
                $"Informes/Picking?picking={picking}&empresa={Uri.EscapeDataString(empresa)}&personas={personas}",
                "el picking").ConfigureAwait(false);

        public async Task<int> LeerUltimoPicking()
            => await GetAsync<int>("Informes/UltimoPicking", "el último picking").ConfigureAwait(false);

        public async Task<List<PackingModel>> LeerPacking(int picking, int personas = 1)
            => await GetAsync<List<PackingModel>>(
                $"Informes/Packing?picking={picking}&personas={personas}",
                "el packing").ConfigureAwait(false);

        public async Task<byte[]> DescargarPickingPdf(int picking, string empresa = "1", int personas = 1)
            => await GetBytesAsync(
                $"Informes/Picking/Pdf?picking={picking}&empresa={Uri.EscapeDataString(empresa)}&personas={personas}",
                "el PDF del picking").ConfigureAwait(false);

        public async Task<byte[]> DescargarPackingPdf(int picking, int personas = 1)
            => await GetBytesAsync(
                $"Informes/Packing/Pdf?picking={picking}&personas={personas}",
                "el PDF del packing").ConfigureAwait(false);

        public async Task<byte[]> DescargarEtiquetasTiendaPdf(List<string> productos, int etiquetaPrimera)
        {
            string csv = Uri.EscapeDataString(string.Join(",", productos ?? new List<string>()));
            return await GetBytesAsync(
                $"Informes/EtiquetasTienda/Pdf?productos={csv}&etiquetaPrimera={etiquetaPrimera}",
                "el PDF de las etiquetas de tienda").ConfigureAwait(false);
        }

        public async Task<PedidoCompraModel> LeerPedidoCompra(string empresa, int pedido)
        {
            using (var client = CrearCliente())
            {
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client).ConfigureAwait(false))
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");

                string url = $"Informes/PedidoCompra?empresa={Uri.EscapeDataString(empresa)}&pedido={pedido}";
                var response = await client.GetAsync(url).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                if (!response.IsSuccessStatusCode)
                    throw new Exception($"Error al obtener el pedido de compra: {response.StatusCode}");

                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return JsonConvert.DeserializeObject<PedidoCompraModel>(body);
            }
        }

        public async Task<byte[]> DescargarPedidoCompraPdf(string empresa, int pedido)
            => await GetBytesAsync(
                $"Informes/PedidoCompra/Pdf?empresa={Uri.EscapeDataString(empresa)}&pedido={pedido}",
                "el PDF del pedido de compra").ConfigureAwait(false);

        public async Task<byte[]> DescargarPedidoCompraExcel(string empresa, int pedido)
            => await GetBytesAsync(
                $"Informes/PedidoCompra/Excel?empresa={Uri.EscapeDataString(empresa)}&pedido={pedido}",
                "el Excel del pedido de compra").ConfigureAwait(false);

        private async Task<T> GetAsync<T>(string urlRelativa, string descripcion)
        {
            using (var client = CrearCliente())
            {
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client).ConfigureAwait(false))
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");

                var response = await client.GetAsync(urlRelativa).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new Exception($"Error al obtener {descripcion}: {response.StatusCode}");

                string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return JsonConvert.DeserializeObject<T>(body);
            }
        }

        // Como GetBytesAsync, pero si la API dice que no (400, 503...), el texto de la API tal cual. Con mensajeSiNoExiste, un 404
        // (la API publicada aún no tiene el endpoint) lanza con ese texto en vez del de IIS.
        private async Task<byte[]> GetBytesConTextoDeErrorAsync(string urlRelativa, string mensajeSiNoExiste = null)
        {
            using (var client = CrearCliente())
            {
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client).ConfigureAwait(false))
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");

                var response = await client.GetAsync(urlRelativa).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound && mensajeSiNoExiste != null)
                    throw new Exception(mensajeSiNoExiste);
                if (!response.IsSuccessStatusCode)
                {
                    string cuerpo = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    throw new Exception(string.IsNullOrWhiteSpace(cuerpo)
                        ? $"El servidor no ha podido generar el informe ({(int)response.StatusCode} {response.StatusCode})."
                        : Shared.HttpErrorHelper.ParsearErrorHttp(cuerpo));
                }
                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }

        // Para endpoints que devuelven binario (p.ej. PDFs generados con QuestPDF) en vez de JSON.
        private async Task<byte[]> GetBytesAsync(string urlRelativa, string descripcion)
        {
            using (var client = CrearCliente())
            {
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client).ConfigureAwait(false))
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");

                var response = await client.GetAsync(urlRelativa).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new Exception($"Error al obtener {descripcion}: {response.StatusCode}");

                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }
    }
}

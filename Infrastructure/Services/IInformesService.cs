using Nesto.Informes;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// Cliente de los endpoints api/Informes/* de NestoAPI. Se extrae en interfaz
    /// para que los ViewModels puedan ser testeados con mocks (FakeItEasy).
    public interface IInformesService
    {
        Task<List<ResumenVentasModel>> LeerResumenVentas(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas);
        Task<byte[]> DescargarResumenVentasPdf(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas);
        /// <summary>
        /// Sugerencia 1533 (Carlos 01/12/26): el mismo informe con Unión Láser aparte (separarUnionLaser=true). Si la API dice que no
        /// (400 antes del 01/01/2022, 503 si tarda demasiado), lanza con su texto tal cual.
        /// </summary>
        Task<byte[]> DescargarResumenVentasUnionLaserPdf(DateTime fechaDesde, DateTime fechaHasta, bool soloFacturas);
        Task<List<ControlPedidosModel>> LeerControlPedidos();
        Task<byte[]> DescargarControlPedidosPdf();
        Task<List<DetalleRapportsModel>> LeerDetalleRapports(DateTime fechaDesde, DateTime fechaHasta, string listaVendedores);
        Task<byte[]> DescargarDetalleRapportsPdf(DateTime fechaDesde, DateTime fechaHasta, string listaVendedores);

        /// <summary>NestoAPI#350: balance o cuenta de resultados (BPY, PGP...) calculado por el
        /// servidor desde las tablas Balances/LinBalance, con el periodo y su año anterior.</summary>
        Task<byte[]> DescargarBalancePdf(string empresa, string numero, DateTime desde, DateTime hasta);
        /// <summary>
        /// Carlos 02/12/26: la cuenta de explotación por sedes en PDF (api/Informes/CuentaExplotacionSedes/Pdf), con las fechas de los
        /// balances. Si la API dice que no (403 sin permiso, 400 con fechas que no valen, 500), lanza con su texto; con 404, que hay
        /// que actualizar NestoAPI.
        /// </summary>
        Task<byte[]> DescargarCuentaExplotacionSedesPdf(DateTime desde, DateTime hasta);
        /// <summary>
        /// Carlos 02/12/26: si el usuario puede ver la cuenta de explotación por sedes (GET api/Informes/CuentaExplotacionSedes/PuedeVer:
        /// Dirección, Informática y quien tenga su permiso propio). Lanza si la API no contesta bien.
        /// </summary>
        Task<bool> PuedeVerCuentaExplotacionSedes();
        Task<List<ExtractoContableModel>> LeerExtractoContable(string empresa, string cuenta, DateTime fechaDesde, DateTime fechaHasta);
        Task<byte[]> DescargarExtractoContablePdf(string empresa, string cuenta, DateTime fechaDesde, DateTime fechaHasta);
        Task<List<UbicacionesInventarioModel>> LeerUbicacionesInventario(string empresa = "1");
        Task<byte[]> DescargarUbicacionesInventarioPdf(string empresa = "1");
        Task<List<KitsQueSePuedenMontarModel>> LeerKitsQueSePuedenMontar(string empresa, string fecha, string almacen, string filtroRutas);
        Task<byte[]> DescargarKitsQueSePuedenMontarPdf(string empresa, string fecha, string almacen, string filtroRutas);
        Task<List<MontarKitProductosModel>> LeerMontarKitProductos(int traspaso);
        Task<byte[]> DescargarMontarKitProductosPdf(int traspaso);
        Task<List<ManifiestoAgenciaModel>> LeerManifiestoAgencia(string empresa, int agencia, DateTime fecha);
        Task<byte[]> DescargarManifiestoAgenciaPdf(string empresa, int agencia, DateTime fecha);
        Task<List<PickingModel>> LeerPicking(int picking, string empresa = "1", int personas = 1);
        Task<int> LeerUltimoPicking();
        Task<List<PackingModel>> LeerPacking(int picking, int personas = 1);
        Task<byte[]> DescargarPickingPdf(int picking, string empresa = "1", int personas = 1);
        Task<byte[]> DescargarPackingPdf(int picking, int personas = 1);
        Task<PedidoCompraModel> LeerPedidoCompra(string empresa, int pedido);
        Task<byte[]> DescargarPedidoCompraPdf(string empresa, int pedido);
        Task<byte[]> DescargarPedidoCompraExcel(string empresa, int pedido);
        /// <summary>Nesto#340 (Fase 2): PDF de etiquetas de tienda generado por NestoAPI
        /// (QuestPDF). Unico camino desde el 21/08/26; el RDLC local se elimino.</summary>
        Task<byte[]> DescargarEtiquetasTiendaPdf(List<string> productos, int etiquetaPrimera);
    }
}

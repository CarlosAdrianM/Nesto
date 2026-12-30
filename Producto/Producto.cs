using Nesto.Infrastructure.Contracts;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.Views;

namespace Nesto.Modulos.Producto
{
    public class Producto : IModuloNesto, IProducto
    {
        public void Registrar(IRegistroNesto registro)
        {
            registro.Vista<ProductoView>("ProductoView");
            registro.Vista<ReposicionView>("ReposicionView");
            registro.Vista<VideosView>("VideosView");
            registro.Vista<EtiquetasHuecoView>("EtiquetasHuecoView");
            registro.Vista<RecibirReposicionView>("RecibirReposicionView");
            registro.Vista<EnviarReposicionView>("EnviarReposicionView");
            registro.Vista<CalendarioReposicionesView>("CalendarioReposicionesView");
            // Nesto#526: lo recibido que no coincide con lo enviado (también la abre el aviso de la campana)
            registro.Vista<DiferenciasReposicionView>("DiferenciasReposicionView");
            // Lo que suena al leer en Enviar y Recibir reposición
            registro.Singleton<ISonidosLector, SonidosLectorSistema>();

            // Nesto#490 (4C.5): lo que Unity construía sin registrar
            registro.Transitorio<ProductoMenuBar>();
            registro.Transitorio<ProductoMenuBarViewModel>();
            // Los ViewModels de sus vistas
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.ProductoViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.ReposicionViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.VideosViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.EtiquetasHuecoViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.RecibirReposicionViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.EnviarReposicionViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.CalendarioReposicionesViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.DiferenciasReposicionViewModel>();

            // Nesto#529 (NestoAPI#631): propuestas de stock (Compras decide; la campana con tipo PropuestasStock abre aquí)
            registro.Vista<PropuestasStockView>(NotificacionBuzon.VISTA_PROPUESTAS_STOCK);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.PropuestasStockViewModel>();
            registro.Singleton<IServicioPropuestasStock, ServicioPropuestasStock>();

            // Sugerencia 648 (NestoAPI#658): el Excel de lo facturado en la tienda (las cifras de la semana)
            registro.Vista<FacturacionTiendaView>(ProductoMenuBarViewModel.VISTA_FACTURACION_TIENDA);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.FacturacionTiendaViewModel>();
            registro.Singleton<IServicioFacturacionTienda, ServicioFacturacionTienda>();
            // Nesto#559: guardar el Excel del acumulado o del comparativo donde diga el usuario (no se abre aquí)
            registro.Singleton<IGuardadorFicheros, GuardadorFicherosSistema>();

            // Nesto#624 (NestoAPI#738, sugerencia 793 de Manuel): cambiar el estado de muchos productos (la ficha usa el mismo servicio)
            registro.Vista<CambiarEstadoProductosView>(ProductoMenuBarViewModel.VISTA_CAMBIAR_ESTADO_PRODUCTOS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.CambiarEstadoProductosViewModel>();
            registro.Singleton<IServicioEstadoProductos, ServicioEstadoProductos>();

            // Nesto#528 (corte 4 de NestoAPI#639, API en NestoAPI#642): las calles del recorrido de preparación del almacén
            registro.Vista<RecorridoAlmacenView>(ProductoMenuBarViewModel.VISTA_RECORRIDO_ALMACEN);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.RecorridoAlmacenViewModel>();
            registro.Singleton<IServicioRecorridoAlmacen, ServicioRecorridoAlmacen>();

            // Nesto#635 (NestoAPI#855): las recogidas que piden los vendedores (la campana con RecogidaSolicitada… abre aquí)
            registro.Vista<RecogidasSolicitadasView>(NotificacionBuzon.VISTA_RECOGIDAS_SOLICITADAS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.RecogidasSolicitadasViewModel>();
            registro.Singleton<IServicioRecogidasSolicitadas, ServicioRecogidasSolicitadas>();
            // Carlos 20/11/26: las no recogidas (volver a mandar o cerrar del todo) y «Anular recogida»
            registro.Singleton<ControlesUsuario.Services.IServicioRecogidasReparto, ControlesUsuario.Services.ServicioRecogidasReparto>();

            // Sugerencia 1277 (Carlos 20/11/26): envíos internos entre sedes (material sin stock, aparatos), con etiqueta EI por bulto
            registro.Vista<EnviosInternosView>(NotificacionBuzon.VISTA_ENVIOS_INTERNOS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.EnviosInternosViewModel>();
            registro.Singleton<IServicioEnviosInternos, ServicioEnviosInternos>();

            // NestoAPI#913 (corte 1): historia y descuadres de los aparatos, en dos pestañas de la ventana de Alquileres (Nesto)
            registro.Singleton<IServicioAparatos, ServicioAparatos>();

            // NestoAPI#906: «Ver fotos de los bultos» en Diferencias de reposición y Recibir reposición
            registro.Singleton<IServicioFotosBultosReposicion, ServicioFotosBultosReposicion>();

            // NestoAPI#883 (corte 1): la fecha del inventario de cada almacén y las reposiciones que lo tocan
            registro.Vista<FechasInventarioView>(ProductoMenuBarViewModel.VISTA_FECHAS_INVENTARIO);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.FechasInventarioViewModel>();
            registro.Singleton<IServicioFechasInventario, ServicioFechasInventario>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.HistoriaAparatoViewModel>();
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.DescuadresAparatosViewModel>();
            // NestoAPI#913 (30/12/26): pestaña «Pasar a inmovilizado», eligiendo la serie
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.PasarAInmovilizadoViewModel>();

            // Nesto#636 (NestoAPI#857, fase 3): los envíos de proveedor que la API no ha sabido asignar a un pedido de compra (la campana
            // con CompraSeguimientoPorAsignar abre aquí)
            registro.Vista<EnviosProveedorPorAsignarView>(NotificacionBuzon.VISTA_ENVIOS_PROVEEDOR_POR_ASIGNAR);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.EnviosProveedorPorAsignarViewModel>();
            registro.Singleton<IServicioEnviosProveedorPorAsignar, ServicioEnviosProveedorPorAsignar>();

            // Sugerencia 1482 (Manuel, Compras): el extracto del producto en una ventana aparte (botón «Extracto» de la ficha y la cinta)
            registro.Vista<ExtractoProductoView>(Nesto.Modules.Producto.ViewModels.ExtractoProductoViewModel.NOMBRE_VISTA);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.ExtractoProductoViewModel>();
            registro.Singleton<IServicioExtractoProducto, ServicioExtractoProducto>();

            // NestoAPI#880 (corte 2): los bultos que faltaron en una entrega incompleta (la campana con BultosPendientesReparto abre aquí;
            // también una pestaña de Agencias y la pestaña «Entrega» del pedido, con BultosPendientesPanel)
            registro.Vista<ControlesUsuario.BultosPendientes.BultosPendientesView>(NotificacionBuzon.VISTA_BULTOS_PENDIENTES_REPARTO);
            registro.Transitorio<ControlesUsuario.BultosPendientes.BultosPendientesViewModel>();
            registro.Singleton<ControlesUsuario.BultosPendientes.IServicioBultosPendientes, ControlesUsuario.BultosPendientes.ServicioBultosPendientes>();

            // Nesto#650 (NestoAPI#884): muestras sin código: etiquetas de cajón o gaveta, código interno en bloque y hoja por marca
            // (IGuardadorFicherosDescarga lo registra ComposicionNesto, Nesto#652)
            registro.Vista<MuestrasView>(ProductoMenuBarViewModel.VISTA_MUESTRAS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.MuestrasViewModel>();
            registro.Singleton<IServicioMuestras, ServicioMuestras>();

            // Nesto#651 (gemela de NestoAPI#894): los almacenes ficticios y meter o sacar contra el almacén propio (deja Nesto viejo)
            registro.Vista<AlmacenesFicticiosView>(ProductoMenuBarViewModel.VISTA_ALMACENES_FICTICIOS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.AlmacenesFicticiosViewModel>();
            registro.Singleton<IServicioAlmacenesFicticios, ServicioAlmacenesFicticios>();

            // Nesto#653 (gemela de NestoAPI#902): unidades incompletas y «Sacar una pieza» sin que sea un inventario
            registro.Vista<ProductosIncompletosView>(NotificacionBuzon.VISTA_PRODUCTOS_INCOMPLETOS);
            registro.Transitorio<Nesto.Modules.Producto.ViewModels.ProductosIncompletosViewModel>();
            registro.Singleton<IServicioProductosIncompletos, ServicioProductosIncompletos>();
        }

        public void Inicializar(IResolutorNesto resolutor)
        {
            var view = resolutor.Resolver<ProductoMenuBar>();
            if (view != null)
            {
                resolutor.Resolver<IServicioCinta>().AnadirMenu(view);
            }
        }
    }
}

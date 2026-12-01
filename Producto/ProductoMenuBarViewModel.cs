using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modules.Producto
{
    public class ProductoMenuBarViewModel : ViewModelBase
    {
        private IServicioNavegacion Navegacion { get; }
        private IConfiguracion Configuracion { get; }
        private IServicioDiferenciasReposicion Diferencias { get; }
        public ProductoMenuBarViewModel(IServicioNavegacion navegacion, IConfiguracion configuracion, IServicioDiferenciasReposicion diferencias)
        {
            Navegacion = navegacion;
            Configuracion = configuracion;
            Diferencias = diferencias;

            AbrirModuloFichaCommand = new RelayCommand(OnAbrirModuloFicha, CanAbrirModuloFicha);
            AbrirExtractoProductoCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", Nesto.Modules.Producto.ViewModels.ExtractoProductoViewModel.NOMBRE_VISTA)); // Sugerencia 1482
            AbrirModuloReposicionCommand = new RelayCommand(OnAbrirModuloReposicion, CanAbrirModuloReposicion);
            AbrirEtiquetasHuecoCommand = new RelayCommand(OnAbrirEtiquetasHueco, CanAbrirEtiquetasHueco);
            AbrirRecibirReposicionCommand = new RelayCommand(OnAbrirRecibirReposicion, CanAbrirRecibirReposicion);
            AbrirEnviarReposicionCommand = new RelayCommand(OnAbrirEnviarReposicion, CanAbrirRecibirReposicion);
            AbrirCalendarioReposicionesCommand = new RelayCommand(OnAbrirCalendarioReposiciones);
            AbrirFechasInventarioCommand = new RelayCommand(OnAbrirFechasInventario, CanAbrirFechasInventario);
            AbrirPropuestasStockCommand = new RelayCommand(OnAbrirPropuestasStock, () => PuedeVerPropuestasStock);
            AbrirDiferenciasReposicionCommand = new RelayCommand(OnAbrirDiferenciasReposicion, CanAbrirRecibirReposicion);
            AbrirFacturacionTiendaCommand = new RelayCommand(OnAbrirFacturacionTienda, CanAbrirFacturacionTienda);
            AbrirCambiarEstadoProductosCommand = new RelayCommand(OnAbrirCambiarEstadoProductos, () => PuedeCambiarEstadoProductos);
            AbrirRecorridoAlmacenCommand = new RelayCommand(OnAbrirRecorridoAlmacen);
            AbrirRecogidasSolicitadasCommand = new RelayCommand(OnAbrirRecogidasSolicitadas, CanAbrirRecogidasSolicitadas);
            AbrirEnviosProveedorPorAsignarCommand = new RelayCommand(OnAbrirEnviosProveedorPorAsignar, CanAbrirEnviosProveedorPorAsignar);
            AbrirEnviosInternosCommand = new RelayCommand(OnAbrirEnviosInternos, CanAbrirEnviosInternos);
            AbrirMuestrasCommand = new RelayCommand(OnAbrirMuestras, CanAbrirMuestras);
            AbrirAlmacenesFicticiosCommand = new RelayCommand(OnAbrirAlmacenesFicticios);
            AbrirProductosIncompletosCommand = new RelayCommand(OnAbrirProductosIncompletos, CanAbrirProductosIncompletos);

            if (Diferencias != null && CanAbrirRecibirReposicion())
            {
                Diferencias.DiferenciasCambiadas += (_, _) => _ = ActualizarDiferenciasPendientesAsync();
                _ = ActualizarDiferenciasPendientesAsync();
            }
        }

        public const string ETIQUETA_DIFERENCIAS = "Diferencias";
        public const string VISTA_FACTURACION_TIENDA = "FacturacionTiendaView";
        public const string VISTA_CAMBIAR_ESTADO_PRODUCTOS = "CambiarEstadoProductosView";
        public const string VISTA_RECORRIDO_ALMACEN = "RecorridoAlmacenView";
        public const string VISTA_MUESTRAS = "MuestrasView";
        public const string VISTA_FECHAS_INVENTARIO = "FechasInventarioView";
        public const string VISTA_ALMACENES_FICTICIOS = "AlmacenesFicticiosView";

        /// <summary>
        /// Nesto#651 (gemela de NestoAPI#894): lo que tiene cada almacén ficticio y meter o sacar contra el almacén propio. La abre
        /// cualquiera: la API decide qué almacenes ve cada uno (cada vendedor el suyo) y quién puede traspasar.
        /// </summary>
        public ICommand AbrirAlmacenesFicticiosCommand { get; private set; }
        private void OnAbrirAlmacenesFicticios()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_ALMACENES_FICTICIOS);
        }

        /// <summary>
        /// Nesto#653 (gemela de NestoAPI#902): las unidades incompletas y «Sacar una pieza». Almacén, Compras, Tiendas, Dirección e
        /// Informática; qué ve y qué puede hacer cada uno lo decide la API (Compras solo consulta; las tiendas, lo suyo).
        /// </summary>
        public ICommand AbrirProductosIncompletosCommand { get; private set; }
        internal bool CanAbrirProductosIncompletos() => Nesto.Modules.Producto.ViewModels.ProductosIncompletosViewModel.PuedeUsarProductosIncompletos(Configuracion);
        private void OnAbrirProductosIncompletos()
        {
            Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_PRODUCTOS_INCOMPLETOS);
        }

        /// <summary>
        /// NestoAPI#883 (corte 1): la fecha del inventario de cada almacén y las reposiciones que lo tocan («Quitar» o «Mantener»). Junto al
        /// calendario de reposiciones. Almacén, Dirección e Informática; la API lo vuelve a comprobar.
        /// </summary>
        public ICommand AbrirFechasInventarioCommand { get; private set; }
        internal bool CanAbrirFechasInventario() => Nesto.Modules.Producto.ViewModels.FechasInventarioViewModel.PuedeUsarFechasInventario(Configuracion);
        private void OnAbrirFechasInventario()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_FECHAS_INVENTARIO);
        }

        /// <summary>
        /// Nesto#650 (NestoAPI#884): las etiquetas de cajón o gaveta de las muestras, el código interno en bloque y la hoja por marca.
        /// La abren los mismos que la etiqueta de producto (Almacén, Compras, Tiendas, Dirección e Informática); la API lo vuelve a comprobar.
        /// </summary>
        public ICommand AbrirMuestrasCommand { get; private set; }
        internal bool CanAbrirMuestras() => Nesto.Modules.Producto.ViewModels.MuestrasViewModel.PuedeUsarMuestras(Configuracion);
        private void OnAbrirMuestras()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_MUESTRAS);
        }

        /// <summary>
        /// Nesto#528 (corte 4 de NestoAPI#639): las calles del recorrido de preparación del almacén. La abre cualquiera (leer solo pide
        /// sesión); para quien no es de Almacén ni Dirección es de solo lectura (la API da 403 al guardar).
        /// </summary>
        public ICommand AbrirRecorridoAlmacenCommand { get; private set; }
        private void OnAbrirRecorridoAlmacen()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_RECORRIDO_ALMACEN);
        }

        /// <summary>
        /// Nesto#635 (NestoAPI#855): las recogidas que piden los vendedores. Solo Almacén, Administración, Dirección e Informática (los
        /// que la API deja ver las pendientes y contestarlas); a los demás, si llegan desde la campana, la API les da 403 y se explica.
        /// </summary>
        public ICommand AbrirRecogidasSolicitadasCommand { get; private set; }
        internal bool CanAbrirRecogidasSolicitadas()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }
        private void OnAbrirRecogidasSolicitadas()
        {
            Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_RECOGIDAS_SOLICITADAS);
        }

        /// <summary>
        /// Sugerencia 1277 (Carlos 20/11/26): los envíos internos entre sedes. Solo Almacén, Dirección e Informática (la API da 403 al resto).
        /// </summary>
        public ICommand AbrirEnviosInternosCommand { get; private set; }
        internal bool CanAbrirEnviosInternos() => Nesto.Modules.Producto.ViewModels.EnviosInternosViewModel.PuedeUsarEnviosInternos(Configuracion);
        private void OnAbrirEnviosInternos()
        {
            Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_ENVIOS_INTERNOS);
        }

        /// <summary>
        /// Nesto#636 (NestoAPI#857, fase 3): los envíos de proveedor por asignar a un pedido de compra. Solo Compras, Dirección e
        /// Informática (los que la API deja verlos y asignarlos); a los demás, si llegan desde la campana, la API les da 403 y se explica.
        /// </summary>
        public ICommand AbrirEnviosProveedorPorAsignarCommand { get; private set; }
        internal bool CanAbrirEnviosProveedorPorAsignar()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }
        private void OnAbrirEnviosProveedorPorAsignar()
        {
            Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_ENVIOS_PROVEEDOR_POR_ASIGNAR);
        }

        /// <summary>Nesto#636: el grupo «Compras» de la cinta, para quien pueda abrir alguno de sus botones.</summary>
        public bool PuedeVerGrupoCompras => PuedeVerPropuestasStock || PuedeCambiarEstadoProductos || CanAbrirEnviosProveedorPorAsignar();

        /// <summary>
        /// Nesto#624 (NestoAPI#738, sugerencia 793 de Manuel): cambiar el estado de muchos productos a la vez. Solo Compras y
        /// Dirección (la API lo comprueba igual al aplicar). Carlos 17/11/26: tiene su propio permiso; las propuestas de stock ya
        /// son solo de Dirección, pero esto sigue para Compras.
        /// </summary>
        public bool PuedeCambiarEstadoProductos => Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)
            || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        public ICommand AbrirCambiarEstadoProductosCommand { get; private set; }
        private void OnAbrirCambiarEstadoProductos()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_CAMBIAR_ESTADO_PRODUCTOS);
        }

        /// <summary>
        /// Sugerencia 648 (Paloma, NestoAPI#658): el Excel con lo facturado en la tienda para el informe de cifras de la semana.
        /// Las tiendas sacan la suya; Dirección, Administración e Informática, cualquiera (lo comprueba la API).
        /// </summary>
        public ICommand AbrirFacturacionTiendaCommand { get; private set; }
        internal bool CanAbrirFacturacionTienda()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }
        private void OnAbrirFacturacionTienda()
        {
            Navegacion.RequestNavigate("MainRegion", VISTA_FACTURACION_TIENDA);
        }

        /// <summary>
        /// Nesto#526 (NestoAPI#634): lo recibido que no coincide con lo enviado, pendiente de comprobar en el origen. La ven
        /// los mismos que reciben reposiciones; la API decide cuáles ve cada uno (Almacén y Dirección todas; el resto, las de
        /// su almacén) y quién resuelve.
        /// </summary>
        public ICommand AbrirDiferenciasReposicionCommand { get; private set; }
        private void OnAbrirDiferenciasReposicion()
        {
            Navegacion.RequestNavigate("MainRegion", "DiferenciasReposicionView");
            _ = ActualizarDiferenciasPendientesAsync();
        }

        private int _diferenciasPendientes;
        /// <summary>Las pendientes que puede ver el usuario (0 si no se ha podido leer).</summary>
        public int DiferenciasPendientes
        {
            get => _diferenciasPendientes;
            private set
            {
                if (SetProperty(ref _diferenciasPendientes, value))
                {
                    OnPropertyChanged(nameof(EtiquetaDiferencias));
                    OnPropertyChanged(nameof(AyudaDiferencias));
                }
            }
        }

        /// <summary>«Diferencias» o «Diferencias (2)».</summary>
        public string EtiquetaDiferencias => DiferenciasPendientes > 0 ? $"{ETIQUETA_DIFERENCIAS} ({DiferenciasPendientes})" : ETIQUETA_DIFERENCIAS;

        public string AyudaDiferencias => DiferenciasPendientes switch
        {
            0 => "Diferencias entre lo enviado y lo recibido en las reposiciones",
            1 => "1 diferencia de reposición pendiente de comprobar",
            _ => $"{DiferenciasPendientes} diferencias de reposición pendientes de comprobar"
        };

        /// <summary>Lee el contador de la API; si falla (sin permiso, sin conexión…) se queda como estaba, sin molestar.</summary>
        internal async Task ActualizarDiferenciasPendientesAsync()
        {
            try
            {
                ContadorDiferenciasReposicion contador = await Diferencias.ContarPendientes(Constantes.Empresas.EMPRESA_DEFECTO, null).ConfigureAwait(true);
                DiferenciasPendientes = contador?.Pendientes ?? 0;
            }
            catch (Exception)
            {
                // El contador es una ayuda: la ventana enseña el error si lo hay
            }
        }

        /// <summary>
        /// Nesto#529 (NestoAPI#631): las propuestas mensuales de máximo y mínimo. Carlos 17/11/26: solo las ven y deciden los de
        /// Dirección (antes también Compras; la API contesta 403 al resto); los demás no ven la opción en la cinta.
        /// </summary>
        public bool PuedeVerPropuestasStock => Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        public ICommand AbrirPropuestasStockCommand { get; private set; }
        private void OnAbrirPropuestasStock()
        {
            Navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_PROPUESTAS_STOCK);
        }

        /// <summary>
        /// NestoAPI#577: el calendario de reposiciones (días, hora de cierre y de llegada de cada ruta). Lo ve cualquiera;
        /// cambiarlo solo pueden quienes rellenan reposiciones a mano (lo decide la API y la ventana queda en solo lectura).
        /// </summary>
        public ICommand AbrirCalendarioReposicionesCommand { get; private set; }
        private void OnAbrirCalendarioReposiciones()
        {
            Navegacion.RequestNavigate("MainRegion", "CalendarioReposicionesView");
        }

        /// <summary>
        /// NestoAPI#553: la tienda prepara y termina la reposición que manda a Algete (antes en Nesto viejo). Escribir solo
        /// puede quien tiene como AlmacénPedidoVta el almacén de origen, o Almacén o Dirección (lo comprueba la API).
        /// </summary>
        public ICommand AbrirEnviarReposicionCommand { get; private set; }
        private void OnAbrirEnviarReposicion()
        {
            Navegacion.RequestNavigate("MainRegion", "EnviarReposicionView");
        }

        /// <summary>
        /// NestoAPI#553: recibir en la tienda la reposición que sale de Algete. Terminarla solo puede quien tiene como
        /// AlmacénPedidoVta el almacén de destino (lo comprueba la API).
        /// </summary>
        public ICommand AbrirRecibirReposicionCommand { get; private set; }
        private bool CanAbrirRecibirReposicion()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        }
        private void OnAbrirRecibirReposicion()
        {
            Navegacion.RequestNavigate("MainRegion", "RecibirReposicionView");
        }

        /// <summary>Etiquetas de hueco del almacén (la API comprueba además que sea de Almacén o Dirección).</summary>
        public ICommand AbrirEtiquetasHuecoCommand { get; private set; }
        private bool CanAbrirEtiquetasHueco()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                || Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        }
        private void OnAbrirEtiquetasHueco()
        {
            Navegacion.RequestNavigate("MainRegion", "EtiquetasHuecoView");
        }

        public ICommand AbrirModuloFichaCommand { get; private set; }
        /// <summary>Sugerencia 1482: el extracto del producto, sin ficha (se teclea la referencia). Quién lo ve lo decide la API.</summary>
        public ICommand AbrirExtractoProductoCommand { get; private set; }
        private bool CanAbrirModuloFicha()
        {
            return true;
        }
        private void OnAbrirModuloFicha()
        {
            Navegacion.RequestNavigate("MainRegion", "ProductoView");
        }

        public ICommand AbrirModuloReposicionCommand { get; private set; }
        private bool CanAbrirModuloReposicion()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN);
        }
        private void OnAbrirModuloReposicion()
        {
            Navegacion.RequestNavigate("MainRegion", "ReposicionView");
        }
    }
}

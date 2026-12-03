using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto.Models;
using Nesto.Modulos.Producto;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nesto.Modules.Producto.ViewModels
{
    public class ProductoViewModel : ObservableObject, IReceptorNavegacionPestanaNueva
    {
        public event EventHandler DatosCargados;
        public event Action<VideoModel> VideoCompletoSeleccionadoCambiado;
        private IServicioNavegacion _navegacion { get; }
        private IConfiguracion _configuracion { get; }
        private IProductoService _servicio { get; }
        private IMessenger _messenger { get; }
        private IServicioDialogos _dialogService { get; }

        private string _filtroNombre;
        private string _filtroFamilia;
        private string _filtroSubgrupo;
        private Pestannas _pestannaSeleccionada;
        private ProductoModel _productoActual;
        private ProductoModel _productoResultadoSeleccionado;
        private ObservableCollection<ProductoClienteModel> _clientesResultadoBusqueda;
        private ColeccionFiltrable _productosResultadoBusqueda;
        private string _referenciaBuscar;
        public bool EsDelGrupoCompras { get; }
        public bool EsDelGrupoTiendas { get; }
        public bool EsDelGrupoTiendaOnline { get; }
        public bool EsDeGrupoPermitido => EsDelGrupoCompras || EsDelGrupoTiendas;
        // La pestaña Web la mantienen Compras y Tienda Online. Tiendas NO: son las tiendas
        // físicas, y esto es cosa de la tienda online.
        public bool PuedeEditarDatosWeb => EsDelGrupoCompras || EsDelGrupoTiendaOnline;
        public string AlmacenDefecto { get; set; }


        private readonly Nesto.Infrastructure.Services.InformesService _servicioInformes;

        public ProductoViewModel(IServicioNavegacion navegacion, IConfiguracion configuracion, IProductoService servicio, IMessenger messenger, IServicioDialogos dialogService, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _navegacion = navegacion;
            _configuracion = configuracion;
            _servicio = servicio;
            _messenger = messenger;
            _dialogService = dialogService;
            _servicioInformes = new Nesto.Infrastructure.Services.InformesService(configuracion, servicioAutenticacion, clienteApiFactory); // Nesto#639: sin ella (tests), a mano
            ServicioSustituciones = new ServicioSustitucionesProducto(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // NestoAPI#581
            ServicioEtiquetasProducto = new ServicioEtiquetasProducto(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // Nesto#534
            ServicioEstadoProductos = new ServicioEstadoProductos(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // Nesto#624
            ServicioProximaEntrada = new ServicioProximaEntradaProducto(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // NestoAPI#869
            ServicioVecinos = new ServicioVecinosProducto(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // Sugerencia 1478
            ServicioExtracto = new ServicioExtractoProducto(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // Sugerencia 1482
            ServicioDisponibles = new ServicioDisponiblesProductos(new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)); // Sugerencia 1555
            AbrirExtractoProductoCommand = new RelayCommand(OnAbrirExtractoProducto, () => !string.IsNullOrWhiteSpace(ProductoActual?.Producto)); // Sugerencia 1482
            IrAReferenciaAnteriorCommand = new RelayCommand(() => ReferenciaBuscar = ReferenciaAnterior, () => !string.IsNullOrWhiteSpace(ReferenciaAnterior));
            IrAReferenciaSiguienteCommand = new RelayCommand(() => ReferenciaBuscar = ReferenciaSiguiente, () => !string.IsNullOrWhiteSpace(ReferenciaSiguiente));

            AbrirActualizarControlesStockCommand = new RelayCommand(OnAbrirActualizarControlesStock);
            AbrirModuloCommand = new RelayCommand(OnAbrirModulo, CanAbrirModulo);
            AbrirProductoCommand = new RelayCommand<string>(OnAbrirProducto);
            AbrirPendientesEntregarCommand = new RelayCommand<ProductoModel.StockProducto>(OnAbrirPendientesEntregar, CanAbrirPendientesEntregar);
            AbrirProductoWebCommand = new RelayCommand(OnAbrirProductoWeb, CanAbrirProductoWeb);
            BuscarProductoCommand = new RelayCommand(OnBuscarProducto, CanBuscarProducto);
            BuscarContextualCommand = new RelayCommand<string>(OnBuscarContextual, CanBuscarContextual);
            BuscarClientesCommand = new RelayCommand(OnBuscarClientes, CanBuscarClientes);
            CorrigeVideoProductoCommand = new RelayCommand(OnCorrigeVideoProducto, CanCorrigeVideoProducto);
            GuardarProductoCommand = new RelayCommand(OnGuardarProducto, CanGuardarProducto);
            GuardarGruposComisionablesCommand = new RelayCommand(OnGuardarGruposComisionables, () => ProductoActual != null);
            GuardarExclusivoProfesionalCommand = new RelayCommand(OnGuardarExclusivoProfesional, () => ProductoActual != null);
            AnnadirCategoriaSecundariaCommand = new RelayCommand(OnAnnadirCategoriaSecundaria, () => SubgrupoWebSeleccionado != null);
            QuitarCategoriaSecundariaCommand = new RelayCommand(OnQuitarCategoriaSecundaria, () => CategoriaSecundariaSeleccionada != null);
            SubirCategoriaSecundariaCommand = new RelayCommand(OnSubirCategoriaSecundaria, CanSubirCategoriaSecundaria);
            BajarCategoriaSecundariaCommand = new RelayCommand(OnBajarCategoriaSecundaria, CanBajarCategoriaSecundaria);
            GuardarCategoriasSecundariasCommand = new RelayCommand(OnGuardarCategoriasSecundarias, () => ProductoActual != null);
            AnnadirVarianteCommand = new RelayCommand(OnAnnadirVariante, CanAnnadirVariante);
            QuitarVarianteCommand = new RelayCommand(OnQuitarVariante, () => VarianteSeleccionada != null);
            SubirVarianteCommand = new RelayCommand(OnSubirVariante, CanSubirVariante);
            BajarVarianteCommand = new RelayCommand(OnBajarVariante, CanBajarVariante);
            GuardarVariantesCommand = new RelayCommand(OnGuardarVariantes, () => ProductoActual != null);
            ImprimirEtiquetasProductoCommand = new RelayCommand(OnImprimirEtiquetasProducto, CanImprimirEtiquetasProducto);
            MontarKitCommand = new RelayCommand(OnMontarKit, CanMontarKit);
            SeleccionarProductoCommand = new RelayCommand(OnSeleccionarProducto, CanSeleccionarProducto);
            AnnadirCodigoBarrasCommand = new RelayCommand(OnAnnadirCodigoBarras, CanAnnadirCodigoBarras);
            HacerPrincipalCodigoBarrasCommand = new RelayCommand(OnHacerPrincipalCodigoBarras, CanCambiarCodigoBarrasSeleccionado);
            DarDeBajaCodigoBarrasCommand = new RelayCommand(OnDarDeBajaCodigoBarras, CanCambiarCodigoBarrasSeleccionado);
            GuardarSustitucionCommand = new RelayCommand(OnGuardarSustitucion, CanGuardarSustitucion);
            AnularSustitucionCommand = new RelayCommand(OnAnularSustitucion, CanAnularSustitucion);
            ImprimirEtiquetaCodigoBarrasCommand = new AsyncRelayCommand(ImprimirEtiquetaCodigoBarrasAsync, () => ProductoActual != null);

            Titulo = "Producto";

            EsDelGrupoCompras = configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS);
            EsDelGrupoTiendas = configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS);
            EsDelGrupoTiendaOnline = configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE);
            // Nesto#624 (NestoAPI#738): el estado lo cambian Compras y Dirección (la API lo comprueba igual)
            PuedeCambiarEstado = EsDelGrupoCompras || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
            // Nesto#534: los mismos grupos que deja la API (los que gestionan los códigos de barras)
            PuedeImprimirEtiquetaCodigoBarras = EsDelGrupoCompras || EsDelGrupoTiendas
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }

        /// <summary>
        /// Novedades 17/11/26 (44950, Manuel): cada carga lleva su número. Si mientras se espera a la API empieza otra (se ha buscado
        /// otro producto), la vieja no escribe nada más: antes la respuesta lenta del producto anterior llegaba después y la ficha
        /// enseñaba la referencia de uno con los máximos y mínimos de otro.
        /// </summary>
        private int _cargaProductoActual;

        private bool EsCargaVigente(int carga) => carga == _cargaProductoActual;

        /// <summary>El control de stock es de ese producto (sin ProductoId no se puede saber y se da por bueno, como antes).</summary>
        internal static bool EsDelProducto(ControlStockProductoModel control, string producto)
            => control != null && (string.IsNullOrWhiteSpace(control.ProductoId)
                || string.Equals(control.ProductoId.Trim(), producto?.Trim(), StringComparison.OrdinalIgnoreCase));

        public async Task CargarProducto(string productoId)
        {
            int carga = ++_cargaProductoActual;
            try
            {
                EstaCargandoControlesStock = true;
                ControlStock = null;
                ProximaEntrada = null;
                ReferenciasProveedor = null; // Sugerencia 1482
                PonerVecinos(null, null); // Sugerencia 1478: las flechas del producto anterior no valen para el que se está cargando
                ProductoModel producto;
                try
                {
                    producto = await _servicio.LeerProducto(productoId);
                }
                catch (Exception errorReferencia) when (EsCargaVigente(carga))
                {
                    // Nesto#582 (sugerencia 908): primero la referencia exacta, como siempre; si no existe, el código de barras.
                    string porCodigoBarras = await ResolverCodigoBarrasAsync(productoId, errorReferencia);
                    if (porCodigoBarras is null)
                    {
                        return;
                    }
                    productoId = porCodigoBarras;
                    producto = await _servicio.LeerProducto(productoId);
                    if (!EsCargaVigente(carga))
                    {
                        return;
                    }
                    _referenciaBuscar = productoId;
                    OnPropertyChanged(nameof(ReferenciaBuscar));
                }
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                ProductoActual = producto;
                if (ProductoActual is not null)
                {
                    Titulo = "Producto " + ProductoActual.Producto;
                }
                else
                {
                    Titulo = "Producto";
                    return;
                }
                // Sugerencia 1478: los vecinos, en segundo plano (no retrasan la ficha); se descartan si llegan con otro producto en pantalla
                _ = CargarVecinosAsync();
                await SincronizarEstadoProductoAsync(); // Nesto#624: el desplegable del estado, con el de la ficha
                if (!EsCargaVigente(carga))
                {
                    return;
                }

                if (ProductoActual.Estado == Constantes.Productos.Estados.EN_STOCK && (EsDelGrupoCompras || EsDelGrupoTiendas))
                {
                    ControlStockProductoModel controlLeido = await _servicio.LeerControlStock(ProductoActual.Producto).ConfigureAwait(true);
                    // Si mientras tanto se ha buscado otro producto, esta carga es vieja y no pinta nada
                    if (!EsCargaVigente(carga))
                    {
                        return;
                    }
                    // Y nunca el control de otro producto: si la respuesta dice ser de otro, la ficha se queda sin máximos ni mínimos
                    if (!EsDelProducto(controlLeido, ProductoActual.Producto))
                    {
                        controlLeido = new ControlStockProductoModel();
                    }
                    ControlStock = new ControlStockProductoWrapper(controlLeido);
                    foreach (ControlStockAlmacenWrapper controlAlmacen in ControlStock.ControlesStocksAlmacen)
                    {
                        controlAlmacen.IsActive = EsDelGrupoCompras || controlAlmacen.Model.Almacen == AlmacenDefecto;
                    }
                    ControlStock.DesbloquearControlesStock = EsDelGrupoCompras;
                }
                else
                {
                    ControlStock = new ControlStockProductoWrapper(new ControlStockProductoModel());
                }
                DatosCargados?.Invoke(this, EventArgs.Empty);
                ControlStock.StockChanged += ControlStockChanged;
                var videos = await _servicio.BuscarVideosRelacionados(ProductoActual.Producto);
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                VideosRelacionados = videos;
                if (PestannaSeleccionada == Pestannas.Videos && !TieneVideosRelacionados)
                {
                    PestannaSeleccionada = Pestannas.Filtros;
                }
                var kits = await _servicio.LeerKitsContienePertenece(productoId);
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                ProductosKit = kits;
                _ = CargarDisponiblesKitAsync(); // Sugerencia 1555: en segundo plano, como los vecinos (no retrasa la ficha)
                // NestoAPI#421: la casilla refleja lo que hay en la ficha. No guarda al cargar:
                // se guarda con su botón, como los grupos comisionables.
                ExclusivoProfesional = ProductoActual.ExclusivoProfesional;
                GuardarExclusivoProfesionalCommand.NotifyCanExecuteChanged();
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarCategoriasWebAsync(productoId);
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarVariantesAsync(productoId);
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarCodigosBarrasAsync();
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarSustitucionesAsync();
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarProximaEntradaAsync();
                ReferenciasProveedorEnCurso = CargarReferenciasProveedorAsync(); // Sugerencia 1482: sin esperar, no bloquea la ficha
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                await CargarGruposComisionablesAsync(productoId);
                if (!EsCargaVigente(carga))
                {
                    return;
                }
                if (PestannaSeleccionada == Pestannas.Kits && !ProductosKit.Any())
                {
                    PestannaSeleccionada = Pestannas.Filtros;
                }
            }
            catch (Exception ex) when (EsCargaVigente(carga))
            {
                _dialogService.ShowError(ex.Message);
                EstaCargandoControlesStock = false;
            }
            catch (Exception)
            {
                // De una carga vieja: no se enseña (la ficha ya es de otro producto)
            }
            finally
            {
                if (EsCargaVigente(carga))
                {
                    EstaCargandoControlesStock = false;
                }
            }
        }


        #region "Propiedades Nesto"
        private int _cantidadKitMontar = 1;
        public int CantidadKitMontar
        {
            get => _cantidadKitMontar;
            set
            {
                _ = SetProperty(ref _cantidadKitMontar, value);
                MontarKitCommand.NotifyCanExecuteChanged();
                RecalcularDisponiblesKit(); // Sugerencia 1555: los colores dependen de cuántos kits se montan
            }
        }
        public ObservableCollection<ProductoClienteModel> ClientesResultadoBusqueda
        {
            get => _clientesResultadoBusqueda; set => SetProperty(ref _clientesResultadoBusqueda, value);
        }
        public ControlStockProductoWrapper ControlStock { get; set; }
        private bool _estaCargandoControlesStock;
        public bool EstaCargandoControlesStock
        {
            get => _estaCargandoControlesStock;
            set => SetProperty(ref _estaCargandoControlesStock, value);
        }

        private bool _estaCargandoProductos;
        public bool EstaCargandoProductos
        {
            get => _estaCargandoProductos;
            private set => SetProperty(ref _estaCargandoProductos, value);
        }

        private int _etiquetaPrimera = 1;
        public int EtiquetaPrimera
        {
            get => _etiquetaPrimera;
            set => SetProperty(ref _etiquetaPrimera, value);
        }
        public List<int> EtiquetasPosibles { get; set; } = Enumerable.Range(1, 18).ToList();


        public string FiltroFamilia
        {
            get => _filtroFamilia;
            set
            {
                _ = SetProperty(ref _filtroFamilia, value);
                BuscarProductoCommand.NotifyCanExecuteChanged();
            }
        }

        public string FiltroNombre
        {
            get => _filtroNombre;
            set
            {
                _ = SetProperty(ref _filtroNombre, value);
                BuscarProductoCommand.NotifyCanExecuteChanged();
                BuscarContextualCommand.NotifyCanExecuteChanged();
            }
        }

        public string FiltroSubgrupo
        {
            get => _filtroSubgrupo;
            set
            {
                _ = SetProperty(ref _filtroSubgrupo, value);
                BuscarProductoCommand.NotifyCanExecuteChanged();
            }
        }

        public bool HayVideosProductosSinReferencia => OtrosProductosEnEsteVideo is not null &&
                                                       OtrosProductosEnEsteVideo.Any(p => !string.IsNullOrWhiteSpace(p.NombreProducto) &&
                                                            string.IsNullOrWhiteSpace(p.Referencia));

        public bool MostrarBarraBusqueda => ProductosResultadoBusqueda != null && ProductosResultadoBusqueda.Lista != null && ProductosResultadoBusqueda.Lista.Any();
        public bool MostrarPestannaKits => ProductosKit != null && ProductosKit.Any();

        public Pestannas PestannaSeleccionada
        {
            get => _pestannaSeleccionada;
            set
            {
                if (SetProperty(ref _pestannaSeleccionada, value))
                {
                    if (PestannaSeleccionada == Pestannas.Clientes)
                    {
                        BuscarClientesCommand.Execute(null);
                    }
                }
            }
        }

        private ObservableCollection<ProductoVideoModel> _otrosProductosEnEsteVideo;
        public ObservableCollection<ProductoVideoModel> OtrosProductosEnEsteVideo
        {
            get => _otrosProductosEnEsteVideo;
            set
            {
                if (SetProperty(ref _otrosProductosEnEsteVideo, value))
                {
                    OnPropertyChanged(nameof(HayVideosProductosSinReferencia));
                }
            }
        }

        public ProductoModel ProductoActual
        {
            get => _productoActual;
            set
            {
                string productoAnterior = _productoActual?.Producto?.Trim();
                if (SetProperty(ref _productoActual, value))
                {
                    // Sugerencia 734 (Reina): al cambiar de referencia, las copias de la etiqueta vuelven a 1
                    if (!string.Equals(productoAnterior, value?.Producto?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        CopiasEtiquetaCodigoBarras = 1;
                    }
                    if (PestannaSeleccionada == Pestannas.Clientes)
                    {
                        BuscarClientesCommand.Execute(null);
                    }
                    AbrirProductoWebCommand.NotifyCanExecuteChanged();
                    AbrirExtractoProductoCommand?.NotifyCanExecuteChanged(); // Sugerencia 1482
                    ImprimirEtiquetaCodigoBarrasCommand?.NotifyCanExecuteChanged();
                    MensajeEtiquetaCodigoBarras = null; // sugerencia 1359: el aviso es de la ficha anterior
                    AbrirPendientesEntregarCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Nesto#582 (sugerencia 908): lo tecleado o leído en la casilla de referencia no es una referencia. Se busca como código
        /// de barras (GET api/Productos/PorCodigoBarras): uno → ese producto; varios → se deja elegir (el selector de Nesto#368);
        /// ninguno → mensaje claro. Null si no hay que cargar nada (se canceló el selector). Si la API no ha podido mirar el
        /// código, o lo tecleado no parece un código de barras, se queda el error de la referencia, como antes.
        /// </summary>
        private async Task<string> ResolverCodigoBarrasAsync(string texto, Exception errorReferencia)
        {
            string codigo = texto?.Trim();
            if (string.IsNullOrEmpty(codigo))
            {
                throw errorReferencia;
            }
            List<ProductoCodigoBarrasDuplicado> candidatos = await _servicio.BuscarProductosPorCodigoBarras(codigo);
            if (candidatos is null)
            {
                throw errorReferencia;
            }
            if (candidatos.Count == 0)
            {
                if (PareceCodigoBarras(codigo))
                {
                    throw new Exception($"No hay ningún producto con el código de barras {codigo}.");
                }
                throw errorReferencia;
            }
            // Nesto#647: uno → ese; varios → el selector común de todas las pantallas.
            return await ElectorProductoCodigoBarras.ElegirAsync(_dialogService, candidatos, codigo);
        }

        /// <summary>Solo cifras y al menos 8 (EAN-8, UPC, EAN-13, GTIN-14): para no llamar «código de barras» a una referencia mal tecleada.</summary>
        internal static bool PareceCodigoBarras(string texto)
        {
            return !string.IsNullOrEmpty(texto) && texto.Length >= 8 && texto.All(char.IsDigit);
        }

        /// <summary>
        /// Nesto#617: lo que en la ficha se trata como referencia y no como nombre: solo cifras, es decir, una referencia numérica
        /// o un código de barras leído con la pistola. En la casilla de la referencia no abre la lista del autocompletado de
        /// productos (AutocompleteBehavior, PatronSinBusqueda), para que el Intro cargue ese producto y no el primero de la lista;
        /// en el filtro de nombre, con Intro abre directamente su ficha (<see cref="AbrirReferenciaDelFiltroNombre"/>).
        /// </summary>
        public const string PATRON_REFERENCIA = @"^\d+$";

        /// <summary>Nesto#617: lo escrito es una referencia (o un código de barras), no un trozo del nombre.</summary>
        internal static bool EsReferencia(string texto)
        {
            return !string.IsNullOrWhiteSpace(texto) && Regex.IsMatch(texto.Trim(), PATRON_REFERENCIA);
        }

        /// <summary>
        /// Nesto#617: Intro en el filtro de nombre. Si lo tecleado es una referencia o un código de barras, se abre ese producto
        /// como si se hubiera puesto en la casilla de la referencia (la misma carga, con el respaldo del código de barras de
        /// Nesto#582), sin pasar por la lista de resultados. Devuelve false si no es una referencia: la vista sigue como siempre.
        /// </summary>
        public bool AbrirReferenciaDelFiltroNombre()
        {
            if (!EsReferencia(FiltroNombre))
            {
                return false;
            }
            ReferenciaBuscar = FiltroNombre.Trim();
            return true;
        }

        public ProductoModel ProductoResultadoSeleccionado
        {
            get => _productoResultadoSeleccionado;
            set
            {
                _ = SetProperty(ref _productoResultadoSeleccionado, value);
                if (ProductoResultadoSeleccionado != null)
                {
                    ReferenciaBuscar = ProductoResultadoSeleccionado.Producto;
                }
            }
        }

        public List<KitContienePerteneceModel> _productosKit;
        public List<KitContienePerteneceModel> ProductosKit
        {
            get => _productosKit;
            set
            {
                if (SetProperty(ref _productosKit, value))
                {
                    OnPropertyChanged(nameof(MostrarPestannaKits));
                    TextoKitsMontables = null; // Sugerencia 1555: el de otro kit no vale; lo pone CargarDisponiblesKitAsync
                }
            }
        }

        public ColeccionFiltrable ProductosResultadoBusqueda
        {
            get => _productosResultadoBusqueda; set => SetProperty(ref _productosResultadoBusqueda, value);
        }

        public string ReferenciaBuscar
        {
            get => _referenciaBuscar;
            set
            {
                if (value != _referenciaBuscar)
                {
                    // Nesto#582: primero se guarda lo tecleado; si era un código de barras, CargarProducto la cambia por la referencia.
                    _ = SetProperty(ref _referenciaBuscar, value);
                    _ = CargarProducto(value);
                }
            }
        }

        public bool TieneVideosRelacionados => VideosRelacionados is not null && VideosRelacionados.Any();

        public string Titulo { get; private set; }

        public string UrlVideoProductoSeleccionado => VideoCompletoSeleccionado != null && VideoCompletoSeleccionado.Productos != null ?
            VideoCompletoSeleccionado.Productos.FirstOrDefault(p => p.Referencia == ProductoActual.Producto).UrlVideo :
            string.Empty;

        private VideoModel _videoCompletoSeleccionado;
        public VideoModel VideoCompletoSeleccionado
        {
            get => _videoCompletoSeleccionado;
            set
            {
                if (SetProperty(ref _videoCompletoSeleccionado, value))
                {
                    VideoCompletoSeleccionadoCambiado?.Invoke(value);
                    OnPropertyChanged(nameof(UrlVideoProductoSeleccionado));

                    // Filtrar productos del video que mencionan al producto actual (por referencia o por nombre)
                    OtrosProductosEnEsteVideo = new ObservableCollection<ProductoVideoModel>(
                         (_videoCompletoSeleccionado?.Productos != null && ProductoActual != null
                             ? _videoCompletoSeleccionado.Productos
                                 .ToList()
                             : null
                         ) ?? []
                     );

                    OnPropertyChanged(nameof(HayVideosProductosSinReferencia));
                    CorrigeVideoProductoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private VideoLookupModel _videoRelacionadoSeleccionado;
        public VideoLookupModel VideoRelacionadoSeleccionado
        {
            get => _videoRelacionadoSeleccionado;
            set
            {
                if (SetProperty(ref _videoRelacionadoSeleccionado, value))
                {
                    if (value != null)
                    {
                        // Cargar el video completo
                        _ = Task.Run(async () =>
                        {
                            VideoModel videoCompleto = await _servicio.CargarVideoCompleto(value.Id);

                            // IMPORTANTE: Actualizar en el UI thread
                            Application.Current.Dispatcher.Invoke(() =>
                            {
                                VideoCompletoSeleccionado = videoCompleto;
                            });
                        });
                    }
                    else
                    {
                        // Si no hay selección, limpiar el video completo
                        VideoCompletoSeleccionado = null;
                    }
                }
            }
        }

        private List<VideoLookupModel> _videosRelacionados;
        public List<VideoLookupModel> VideosRelacionados
        {
            get => _videosRelacionados;
            set
            {
                if (SetProperty(ref _videosRelacionados, value))
                {
                    OnPropertyChanged(nameof(TieneVideosRelacionados));
                }
            }
        }

        #endregion

        #region "Comandos"
        public RelayCommand AbrirActualizarControlesStockCommand { get; }
        private async void OnAbrirActualizarControlesStock()
        {
            await _dialogService.ShowDialogAsync("ActualizarControlesStockPopupView", new ParametrosDialogo());
        }

        public ICommand AbrirModuloCommand { get; private set; }
        private bool CanAbrirModulo()
        {
            return true;
        }
        private void OnAbrirModulo()
        {
            _navegacion.RequestNavigate("MainRegion", "ProductoView");
        }


        public RelayCommand<string> AbrirProductoCommand { get; private set; }
        private async void OnAbrirProducto(string productoId)
        {
            if (!string.IsNullOrEmpty(productoId))
            {
                var parameters = new ParametrosNavegacion
                {
                    { "numeroProductoParameter", productoId }
                };
                _navegacion.RequestNavigate("MainRegion", "ProductoView", parameters);
            }
        }

        // ── Sugerencia 1482 (Manuel, Compras; OK de Carlos 26/11/26): la referencia del proveedor y el extracto del producto ──────────

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioExtractoProducto ServicioExtracto { get; set; }

        /// <summary>Para los tests: la lectura de las referencias lanzada al cargar el producto.</summary>
        internal System.Threading.Tasks.Task ReferenciasProveedorEnCurso { get; private set; } = System.Threading.Tasks.Task.CompletedTask;

        private List<ReferenciaProveedorProducto> _referenciasProveedor;
        /// <summary>Las de la API (solo Compras, Dirección e Informática; a los demás, 403: null y no se pinta nada).</summary>
        public List<ReferenciaProveedorProducto> ReferenciasProveedor
        {
            get => _referenciasProveedor;
            private set
            {
                if (SetProperty(ref _referenciasProveedor, value))
                {
                    OnPropertyChanged(nameof(TextoReferenciaProveedor));
                    OnPropertyChanged(nameof(AyudaReferenciaProveedor));
                    OnPropertyChanged(nameof(HayReferenciaProveedor));
                }
            }
        }

        /// <summary>«Ref. proveedor: ABC-123» del proveedor habitual (bajo la familia).</summary>
        public string TextoReferenciaProveedor => ReglasReferenciaProveedor.Texto(ReferenciasProveedor);
        /// <summary>El nombre del proveedor y, si hay más de uno, los demás.</summary>
        public string AyudaReferenciaProveedor => ReglasReferenciaProveedor.Ayuda(ReferenciasProveedor);
        public bool HayReferenciaProveedor => TextoReferenciaProveedor != null;

        internal async System.Threading.Tasks.Task CargarReferenciasProveedorAsync()
        {
            try
            {
                string producto = ProductoActual?.Producto?.Trim();
                if (string.IsNullOrEmpty(producto) || ServicioExtracto == null)
                {
                    return;
                }
                List<ReferenciaProveedorProducto> leidas = await ServicioExtracto.LeerReferenciasProveedor(Constantes.Empresas.EMPRESA_DEFECTO, producto);
                if (string.Equals(ProductoActual?.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase))
                {
                    ReferenciasProveedor = leidas;
                }
            }
            catch (Exception)
            {
                // Con 403, error o sin referencias, la línea no se pinta (sin avisos)
            }
        }

        /// <summary>«Extracto»: la ventana aparte del extracto de este producto (como el extracto de cliente).</summary>
        public RelayCommand AbrirExtractoProductoCommand { get; private set; }
        private void OnAbrirExtractoProducto()
        {
            string producto = ProductoActual?.Producto?.Trim();
            if (string.IsNullOrEmpty(producto))
            {
                return;
            }
            _navegacion.RequestNavigate("MainRegion", ExtractoProductoViewModel.NOMBRE_VISTA,
                new ParametrosNavegacion { { ExtractoProductoViewModel.PARAMETRO_PRODUCTO, producto } });
        }

        /// <summary>
        /// Nesto#628 (sugerencia 1106, Alfredo): el número «Pendientes de Entregar» de un almacén abre la pantalla «Pendientes de
        /// entregar» (módulo PedidoVenta) filtrada por este producto y ese almacén. Con 0 pendientes, deshabilitado.
        /// </summary>
        public RelayCommand<ProductoModel.StockProducto> AbrirPendientesEntregarCommand { get; private set; }
        private bool CanAbrirPendientesEntregar(ProductoModel.StockProducto stock)
        {
            return stock != null && stock.PendienteEntregar > 0 && !string.IsNullOrWhiteSpace(ProductoActual?.Producto);
        }
        private void OnAbrirPendientesEntregar(ProductoModel.StockProducto stock)
        {
            if (!CanAbrirPendientesEntregar(stock))
            {
                return;
            }
            var parameters = new ParametrosNavegacion
            {
                { NavegacionPendientesEntregar.PARAMETRO_PRODUCTO, ProductoActual.Producto.Trim() },
                { NavegacionPendientesEntregar.PARAMETRO_ALMACEN, stock.Almacen?.Trim() }
            };
            _navegacion.RequestNavigate("MainRegion", NavegacionPendientesEntregar.NOMBRE_VISTA, parameters);
        }

        public RelayCommand AbrirProductoWebCommand { get; private set; }
        private bool CanAbrirProductoWeb()
        {
            return ProductoActual != null && !string.IsNullOrEmpty(ProductoActual.UrlEnlace);
        }
        private async void OnAbrirProductoWeb()
        {
            _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ProductoActual.UrlEnlace + "&utm_medium=ficha_producto") { UseShellExecute = true });
        }

        public RelayCommand BuscarClientesCommand { get; private set; }
        private bool CanBuscarClientes()
        {
            return ProductoActual != null && !string.IsNullOrEmpty(ProductoActual.Producto);
        }
        private async void OnBuscarClientes()
        {
            ICollection<ProductoClienteModel> resultadoBusqueda = await _servicio.BuscarClientes(ProductoActual.Producto);
            ClientesResultadoBusqueda = [.. resultadoBusqueda];
        }

        public RelayCommand BuscarProductoCommand { get; private set; }
        private bool CanBuscarProducto()
        {
            return (FiltroNombre != null && FiltroNombre.Trim() != "") || (FiltroFamilia != null && FiltroFamilia.Trim() != "") || (FiltroSubgrupo != null && FiltroSubgrupo.Trim() != "");
        }
        private async void OnBuscarProducto()
        {
            EstaCargandoProductos = true;
            try
            {

                ICollection<ProductoModel> resultadoBusqueda = await _servicio.BuscarProductos(FiltroNombre, FiltroFamilia, FiltroSubgrupo);
                ObservableCollection<ProductoModel> listaResultadoBusqueda = [.. resultadoBusqueda];
                ProductosResultadoBusqueda = new ColeccionFiltrable(listaResultadoBusqueda)
                {
                    TieneDatosIniciales = true
                };
                ProductosResultadoBusqueda.FijarFiltroCommand.Execute("-stock:0");
                if (!ProductosResultadoBusqueda.Lista.Any())
                {
                    ProductosResultadoBusqueda.QuitarFiltroCommand.Execute("-stock:0");
                }
                OnPropertyChanged(nameof(MostrarBarraBusqueda));
                ImprimirEtiquetasProductoCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"Se ha producido un error al cargar los productos:\n{ex.Message}");
            }
            finally
            {
                EstaCargandoProductos = false;
            }

        }

        /// <summary>
        /// Issue #341: búsqueda contextual (Lucene) complementaria a la búsqueda por filtros.
        /// Usa el filtro como texto libre y llama al motor de búsqueda contextual ya existente
        /// (mismo que PlantillaVenta). El filtro que se pasa como CommandParameter suele ser
        /// FiltroNombre, pero lo recibimos como parámetro para poder atajar con Alt+C aunque
        /// el foco esté en otro textbox.
        /// </summary>
        public RelayCommand<string> BuscarContextualCommand { get; private set; }
        private bool CanBuscarContextual(string filtro)
        {
            return !string.IsNullOrWhiteSpace(filtro);
        }
        private async void OnBuscarContextual(string filtro)
        {
            EstaCargandoProductos = true;
            try
            {
                ICollection<ProductoModel> resultadoBusqueda = await _servicio.BuscarProductosContextual(filtro, usarBusquedaConAND: false);

                // Issue #341: si el usuario tiene filtros de familia/subgrupo activos en el panel
                // de búsqueda por filtros, los aplicamos también al resultado contextual para que
                // ambos modos de búsqueda sean coherentes.
                if (!string.IsNullOrWhiteSpace(FiltroFamilia))
                {
                    resultadoBusqueda = resultadoBusqueda
                        .Where(p => !string.IsNullOrEmpty(p.Familia) &&
                                    p.Familia.IndexOf(FiltroFamilia.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList();
                }
                if (!string.IsNullOrWhiteSpace(FiltroSubgrupo))
                {
                    resultadoBusqueda = resultadoBusqueda
                        .Where(p => !string.IsNullOrEmpty(p.Subgrupo) &&
                                    p.Subgrupo.IndexOf(FiltroSubgrupo.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList();
                }

                ObservableCollection<ProductoModel> listaResultadoBusqueda = [.. resultadoBusqueda];
                ProductosResultadoBusqueda = new ColeccionFiltrable(listaResultadoBusqueda)
                {
                    TieneDatosIniciales = true
                };
                ProductosResultadoBusqueda.FijarFiltroCommand.Execute("-stock:0");
                if (!ProductosResultadoBusqueda.Lista.Any())
                {
                    ProductosResultadoBusqueda.QuitarFiltroCommand.Execute("-stock:0");
                }
                OnPropertyChanged(nameof(MostrarBarraBusqueda));
                ImprimirEtiquetasProductoCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"Se ha producido un error al buscar productos:\n{ex.Message}");
            }
            finally
            {
                EstaCargandoProductos = false;
            }
        }


        public RelayCommand CorrigeVideoProductoCommand { get; }

        private async void OnCorrigeVideoProducto()
        {
            if (VideoCompletoSeleccionado == null)
            {
                return;
            }

            var dialogParameters = new ParametrosDialogo
            {
                { "producto", VideoCompletoSeleccionado }
            };

            var result = await _dialogService.ShowDialogAsync("CorreccionVideoProductoView", dialogParameters);

            if (result.Result == ResultadoBoton.OK)
            {
                VideoCompletoSeleccionado = await _servicio.CargarVideoCompleto(VideoCompletoSeleccionado.Id);
            }
        }

        private bool CanCorrigeVideoProducto()
        {
            return VideoCompletoSeleccionado != null;
        }


        public RelayCommand GuardarProductoCommand { get; private set; }
        private bool CanGuardarProducto()
        {
            return ControlStock != null &&
                (ControlStock.Model.StockMinimoActual != ControlStock.Model.StockMinimoInicial ||
                 ControlStock.MultiplosActual != ControlStock.Model.MultiplosInicial || // Nesto#392
                 ControlStock.Model.ControlesStocksAlmacen.Any(c => c.StockMaximoInicial != c.StockMaximoActual));
        }
        private async void OnGuardarProducto()
        {
            try
            {
                // Novedades 17/11/26: nunca guardar los máximos y mínimos de un producto que no es el de la ficha
                if (ProductoActual != null && ControlStock?.Model != null && !EsDelProducto(ControlStock.Model, ProductoActual.Producto))
                {
                    _dialogService.ShowError("Los stocks máximos y mínimos que se ven no son de este producto. Vuelva a abrir la ficha antes de guardar.");
                    return;
                }
                List<ControlStock> modificados = ControlStock.ToListModificados;
                foreach (ControlStock controlStock in modificados)
                {
                    if (controlStock.YaExiste)
                    {
                        await _servicio.GuardarControlStock(controlStock);
                    }
                    else
                    {
                        // Nesto#512: si al final ya existía (409), el servicio lo modifica
                        await _servicio.CrearControlStock(controlStock);
                    }
                    ControlStockAlmacenModel controlAlmacen = ControlStock.Model.ControlesStocksAlmacen.Single(c => c.Almacen == controlStock.Almacén);
                    controlAlmacen.StockMaximoInicial = controlStock.StockMáximo;
                    // Nesto#512: ya está creado; el siguiente guardado con la ficha abierta va por el PUT
                    // (antes repetía el POST y la API contestaba 409)
                    controlAlmacen.YaExiste = true;
                }
                // Refrescar los valores iniciales para que el botón Guardar se desactive tras guardar.
                ControlStock.Model.StockMinimoInicial = ControlStock.Model.StockMinimoActual;
                ControlStock.Model.MultiplosInicial = ControlStock.MultiplosActual;
                GuardarProductoCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                // Nesto#512: el motivo que da la API, al usuario (antes la excepción escapaba del async void)
                _dialogService.ShowError(ex.Message);
            }
        }

        // NestoAPI#249: grupo alternativo por el que puede comisionar el producto (pestaña Comisiones).
        // Se listan todos los grupos menos el de la ficha como radio buttons: aunque la tabla y la API
        // admiten varios (many-to-many), desde la UI solo se marca UNO (la conversión es a un único
        // grupo y permitir varios solo añadiría ambigüedad de desempate).
        public ObservableCollection<GrupoComisionableModel> GruposComisionables { get; } = new();

        private bool _ningunGrupoComisionable = true;
        public bool NingunGrupoComisionable
        {
            get => _ningunGrupoComisionable;
            set
            {
                if (SetProperty(ref _ningunGrupoComisionable, value) && value)
                {
                    foreach (GrupoComisionableModel grupo in GruposComisionables)
                    {
                        grupo.Seleccionado = false;
                    }
                }
            }
        }

        private async Task CargarGruposComisionablesAsync(string productoId)
        {
            GruposComisionables.Clear();
            List<string> disponibles = await _servicio.LeerGruposProducto();
            List<string> marcados = await _servicio.LeerGruposComisionables(productoId) ?? new List<string>();
            string grupoFicha = ProductoActual?.Grupo?.Trim();
            foreach (string grupo in disponibles.Where(g => !g.Equals(grupoFicha, StringComparison.OrdinalIgnoreCase)))
            {
                GruposComisionables.Add(new GrupoComisionableModel
                {
                    Grupo = grupo,
                    Seleccionado = marcados.Any(m => m != null && m.Trim().Equals(grupo, StringComparison.OrdinalIgnoreCase))
                });
            }
            NingunGrupoComisionable = !GruposComisionables.Any(g => g.Seleccionado);
            GuardarGruposComisionablesCommand.NotifyCanExecuteChanged();
        }

        public RelayCommand GuardarGruposComisionablesCommand { get; private set; }
        private async void OnGuardarGruposComisionables()
        {
            try
            {
                List<string> grupos = GruposComisionables.Where(g => g.Seleccionado).Select(g => g.Grupo).ToList();
                await _servicio.GuardarGruposComisionables(ProductoActual.Producto, grupos);
                _dialogService.ShowNotification("Grupos comisionables guardados correctamente");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }


        // NestoAPI#421 / prestashop-nestosync#19: "exclusivo profesional" es un dato de la ficha,
        // NO se deduce de las categorías. Los subgrupos EP* (COS/EPC, APA/EXP, PEL/EXP...) son
        // categorías navegables normales y sus productos se venden al público con normalidad.
        private bool _exclusivoProfesional;
        public bool ExclusivoProfesional
        {
            get => _exclusivoProfesional;
            set => SetProperty(ref _exclusivoProfesional, value);
        }

        public RelayCommand GuardarExclusivoProfesionalCommand { get; private set; }
        private async void OnGuardarExclusivoProfesional()
        {
            try
            {
                await _servicio.GuardarExclusivoProfesional(ProductoActual.Producto, ExclusivoProfesional);
                ProductoActual.ExclusivoProfesional = ExclusivoProfesional;
                _dialogService.ShowNotification(ExclusivoProfesional
                    ? "El producto deja de venderse al público en la tienda online"
                    : "El producto vuelve a venderse al público en la tienda online");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        // Nesto#456 / NestoAPI#414: categorías comerciales SECUNDARIAS del producto en la tienda
        // online. La principal (Grupo/Subgrupo de la ficha) se ve arriba en solo lectura, para que
        // no haya duda de qué es principal y qué secundario.
        //
        // Se muestran siempre con el código delante ("COS/OFE — Ofertas Estética"): quien mantiene
        // esto son Laura y Enrique, no informática, y con una lista plana de descripciones no hay
        // manera de saber de qué grupo cuelga cada una.
        public ObservableCollection<CategoriaSecundariaModel> CategoriasSecundarias { get; } = new();

        private List<SubgrupoProductoModel> _todosLosSubgrupos = new();
        private string _grupoPrincipal;
        private string _subgrupoPrincipal;

        public ObservableCollection<string> GruposWeb { get; } = new();
        public ObservableCollection<SubgrupoProductoModel> SubgruposDelGrupoWeb { get; } = new();

        private string _avisoPackRegalo;
        /// <summary>Sugerencia 780: si lo que tiene ya incumple la regla del Pack Regalo, el aviso; null si la cumple.</summary>
        public string AvisoPackRegalo
        {
            get => _avisoPackRegalo;
            set => SetProperty(ref _avisoPackRegalo, value);
        }

        private void RefrescarAvisoPackRegalo()
        {
            AvisoPackRegalo = ReglaPackRegalo.Aviso(_grupoPrincipal, _subgrupoPrincipal, CategoriasSecundarias);
        }

        private string _categoriaPrincipalTexto;
        public string CategoriaPrincipalTexto
        {
            get => _categoriaPrincipalTexto;
            set => SetProperty(ref _categoriaPrincipalTexto, value);
        }

        private string _grupoWebSeleccionado;
        public string GrupoWebSeleccionado
        {
            get => _grupoWebSeleccionado;
            set
            {
                if (SetProperty(ref _grupoWebSeleccionado, value))
                {
                    RellenarSubgruposDelGrupo();
                }
            }
        }

        private SubgrupoProductoModel _subgrupoWebSeleccionado;
        public SubgrupoProductoModel SubgrupoWebSeleccionado
        {
            get => _subgrupoWebSeleccionado;
            set
            {
                if (SetProperty(ref _subgrupoWebSeleccionado, value))
                {
                    AnnadirCategoriaSecundariaCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private CategoriaSecundariaModel _categoriaSecundariaSeleccionada;
        public CategoriaSecundariaModel CategoriaSecundariaSeleccionada
        {
            get => _categoriaSecundariaSeleccionada;
            set
            {
                if (SetProperty(ref _categoriaSecundariaSeleccionada, value))
                {
                    RefrescarComandosDeCategorias();
                }
            }
        }

        private async Task CargarCategoriasWebAsync(string productoId)
        {
            // En su propio try: que no se pueda cargar la pestaña Web no puede impedir abrir la
            // ficha del producto, que es para lo que la mayoría entra aquí.
            try
            {
                if (!_todosLosSubgrupos.Any())
                {
                    _todosLosSubgrupos = await _servicio.LeerSubgruposProducto();
                    GruposWeb.Clear();
                    foreach (string grupo in _todosLosSubgrupos
                        .Select(sg => sg.Grupo?.Trim())
                        .Where(g => !string.IsNullOrEmpty(g))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(g => g))
                    {
                        GruposWeb.Add(grupo);
                    }
                }

                // La ficha trae el código del subgrupo aparte de su descripción, así que la
                // principal se identifica por código y no emparejando textos.
                _grupoPrincipal = ProductoActual?.Grupo?.Trim();
                _subgrupoPrincipal = ProductoActual?.SubgrupoCodigo?.Trim();
                CategoriaPrincipalTexto = string.IsNullOrEmpty(_subgrupoPrincipal)
                    ? $"{_grupoPrincipal} — {ProductoActual?.Subgrupo?.Trim()}"
                    : $"{_grupoPrincipal}/{_subgrupoPrincipal} — {ProductoActual?.Subgrupo?.Trim()}";

                CategoriasSecundarias.Clear();
                foreach (CategoriaSecundariaModel categoria in await _servicio.LeerCategoriasSecundarias(productoId))
                {
                    CategoriasSecundarias.Add(categoria);
                }
                CategoriaSecundariaSeleccionada = null;
                GrupoWebSeleccionado = null;
                RellenarSubgruposDelGrupo();
                RefrescarComandosDeCategorias();
                RefrescarAvisoPackRegalo();
                GuardarCategoriasSecundariasCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("No se han podido cargar las categorías web: " + ex.Message);
            }
        }

        private void RellenarSubgruposDelGrupo()
        {
            SubgruposDelGrupoWeb.Clear();
            SubgrupoWebSeleccionado = null;
            if (string.IsNullOrEmpty(GrupoWebSeleccionado))
            {
                return;
            }
            foreach (SubgrupoProductoModel subgrupo in _todosLosSubgrupos
                .Where(sg => string.Equals(sg.Grupo?.Trim(), GrupoWebSeleccionado.Trim(), StringComparison.OrdinalIgnoreCase))
                // La principal no se puede añadir como secundaria de sí misma
                .Where(sg => !(string.Equals(sg.Grupo?.Trim(), _grupoPrincipal, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(sg.Subgrupo?.Trim(), _subgrupoPrincipal, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(sg => sg.Nombre))
            {
                SubgruposDelGrupoWeb.Add(subgrupo);
            }
        }

        private void RefrescarComandosDeCategorias()
        {
            QuitarCategoriaSecundariaCommand.NotifyCanExecuteChanged();
            SubirCategoriaSecundariaCommand.NotifyCanExecuteChanged();
            BajarCategoriaSecundariaCommand.NotifyCanExecuteChanged();
        }

        public RelayCommand AnnadirCategoriaSecundariaCommand { get; private set; }
        private void OnAnnadirCategoriaSecundaria()
        {
            SubgrupoProductoModel elegido = SubgrupoWebSeleccionado;
            if (elegido == null)
            {
                return;
            }
            if (CategoriasSecundarias.Any(c => c.EsLaMisma(elegido.Grupo, elegido.Subgrupo)))
            {
                _dialogService.ShowNotification($"El producto ya está en {elegido.Descripcion}");
                return;
            }
            // Sugerencia 780: Pack Regalo solo como principal y, si lo es, sin ninguna otra salvo las de Outlet
            string motivo = ReglaPackRegalo.MotivoNoSePuedeAnnadir(_grupoPrincipal, _subgrupoPrincipal, elegido.Grupo, elegido.Subgrupo);
            if (motivo != null)
            {
                _dialogService.ShowError(motivo);
                return;
            }
            CategoriasSecundarias.Add(new CategoriaSecundariaModel
            {
                Grupo = elegido.Grupo?.Trim(),
                Subgrupo = elegido.Subgrupo?.Trim(),
                DescripcionSubgrupo = elegido.Nombre?.Trim()
            });
            RefrescarComandosDeCategorias();
            RefrescarAvisoPackRegalo();
        }

        public RelayCommand QuitarCategoriaSecundariaCommand { get; private set; }
        private void OnQuitarCategoriaSecundaria()
        {
            if (CategoriaSecundariaSeleccionada == null)
            {
                return;
            }
            _ = CategoriasSecundarias.Remove(CategoriaSecundariaSeleccionada);
            CategoriaSecundariaSeleccionada = null;
            RefrescarAvisoPackRegalo();
        }

        public RelayCommand SubirCategoriaSecundariaCommand { get; private set; }
        private bool CanSubirCategoriaSecundaria()
        {
            return CategoriaSecundariaSeleccionada != null
                && CategoriasSecundarias.IndexOf(CategoriaSecundariaSeleccionada) > 0;
        }
        private void OnSubirCategoriaSecundaria()
        {
            MoverCategoriaSecundaria(-1);
        }

        public RelayCommand BajarCategoriaSecundariaCommand { get; private set; }
        private bool CanBajarCategoriaSecundaria()
        {
            int indice = CategoriaSecundariaSeleccionada == null
                ? -1
                : CategoriasSecundarias.IndexOf(CategoriaSecundariaSeleccionada);
            return indice >= 0 && indice < CategoriasSecundarias.Count - 1;
        }
        private void OnBajarCategoriaSecundaria()
        {
            MoverCategoriaSecundaria(1);
        }

        private void MoverCategoriaSecundaria(int desplazamiento)
        {
            CategoriaSecundariaModel seleccionada = CategoriaSecundariaSeleccionada;
            int indice = CategoriasSecundarias.IndexOf(seleccionada);
            int destino = indice + desplazamiento;
            if (indice < 0 || destino < 0 || destino >= CategoriasSecundarias.Count)
            {
                return;
            }
            CategoriasSecundarias.Move(indice, destino);
            CategoriaSecundariaSeleccionada = seleccionada;   // el orden es lo que viaja: no se pierde el foco
            RefrescarComandosDeCategorias();
        }

        public RelayCommand GuardarCategoriasSecundariasCommand { get; private set; }
        private async void OnGuardarCategoriasSecundarias()
        {
            try
            {
                await _servicio.GuardarCategoriasSecundarias(ProductoActual.Producto, CategoriasSecundarias.ToList());
                _dialogService.ShowNotification(CategoriasSecundarias.Any()
                    ? "Categorías web guardadas. El producto se republica en unos minutos"
                    : "El producto se queda sin categorías secundarias en la web");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }


        #region Variantes para la tienda (NestoAPI#477)

        // NestoAPI#477: familia de variantes (color, tapizado...) de la que forma parte el producto.
        // En la tienda es UNA ficha —la de la principal— con una combinación por referencia; el dato
        // vive en Nesto y viaja por el bus. Misma mecánica que las categorías web: la lista completa
        // se guarda de una vez y el orden es la posición. Vale para cualquier casa, no solo Mirplay.
        public ObservableCollection<VarianteModel> Variantes { get; } = new();

        private string _principalVariantes;
        /// <summary>La referencia cuya ficha es la de la tienda. Con familia, la suya; sin familia, esta ficha.</summary>
        public string PrincipalVariantes
        {
            get => _principalVariantes;
            set => SetProperty(ref _principalVariantes, value);
        }

        private string _textoPrincipalVariantes;
        public string TextoPrincipalVariantes
        {
            get => _textoPrincipalVariantes;
            set => SetProperty(ref _textoPrincipalVariantes, value);
        }

        private VarianteModel _varianteSeleccionada;
        public VarianteModel VarianteSeleccionada
        {
            get => _varianteSeleccionada;
            set
            {
                if (SetProperty(ref _varianteSeleccionada, value))
                {
                    RefrescarComandosDeVariantes();
                }
            }
        }

        private string _nuevaVarianteReferencia;
        public string NuevaVarianteReferencia
        {
            get => _nuevaVarianteReferencia;
            set
            {
                if (SetProperty(ref _nuevaVarianteReferencia, value))
                {
                    AnnadirVarianteCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private string _nuevaVarianteAtributo = "Color";
        public string NuevaVarianteAtributo
        {
            get => _nuevaVarianteAtributo;
            set
            {
                if (SetProperty(ref _nuevaVarianteAtributo, value))
                {
                    AnnadirVarianteCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private string _nuevaVarianteValor;
        public string NuevaVarianteValor
        {
            get => _nuevaVarianteValor;
            set
            {
                if (SetProperty(ref _nuevaVarianteValor, value))
                {
                    AnnadirVarianteCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private async Task CargarVariantesAsync(string productoId)
        {
            // En su propio try, como las categorías: que esto falle no puede impedir abrir la ficha.
            try
            {
                Variantes.Clear();
                foreach (VarianteModel variante in await _servicio.LeerVariantes(productoId))
                {
                    Variantes.Add(variante);
                }
                // Con familia manda su principal; sin familia, si se crea una, la principal es esta ficha.
                PrincipalVariantes = Variantes.FirstOrDefault()?.Principal?.Trim() ?? productoId?.Trim();
                bool esEstaFicha = string.Equals(PrincipalVariantes, productoId?.Trim(), StringComparison.OrdinalIgnoreCase);
                TextoPrincipalVariantes = !Variantes.Any()
                    ? $"{PrincipalVariantes} (esta ficha; todavía sin familia)"
                    : esEstaFicha
                        ? $"{PrincipalVariantes} (esta ficha)"
                        : $"{PrincipalVariantes} — esta ficha es una variante suya";
                VarianteSeleccionada = null;
                NuevaVarianteReferencia = null;
                NuevaVarianteValor = null;
                RefrescarComandosDeVariantes();
                GuardarVariantesCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("No se han podido cargar las variantes: " + ex.Message);
            }
        }

        private void RefrescarComandosDeVariantes()
        {
            QuitarVarianteCommand.NotifyCanExecuteChanged();
            SubirVarianteCommand.NotifyCanExecuteChanged();
            BajarVarianteCommand.NotifyCanExecuteChanged();
        }

        public RelayCommand AnnadirVarianteCommand { get; private set; }
        private bool CanAnnadirVariante()
        {
            return !string.IsNullOrWhiteSpace(NuevaVarianteReferencia)
                && !string.IsNullOrWhiteSpace(NuevaVarianteAtributo)
                && !string.IsNullOrWhiteSpace(NuevaVarianteValor);
        }
        private async void OnAnnadirVariante()
        {
            try
            {
                string referencia = NuevaVarianteReferencia?.Trim();
                if (Variantes.Any(v => v.EsLaMisma(referencia)))
                {
                    _dialogService.ShowNotification($"La referencia {referencia} ya está en la familia");
                    return;
                }
                // Se lee la ficha para tener el nombre en la lista y para no añadir referencias que no existen.
                ProductoModel producto = await _servicio.LeerProducto(referencia);
                if (producto == null)
                {
                    _dialogService.ShowError($"La referencia {referencia} no existe");
                    return;
                }
                Variantes.Add(new VarianteModel
                {
                    Numero = referencia,
                    Principal = PrincipalVariantes,
                    Atributo = NuevaVarianteAtributo?.Trim(),
                    Valor = NuevaVarianteValor?.Trim(),
                    Nombre = producto.Nombre?.Trim(),
                    Orden = Variantes.Count + 1
                });
                NuevaVarianteReferencia = null;
                NuevaVarianteValor = null;
                RefrescarComandosDeVariantes();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        public RelayCommand QuitarVarianteCommand { get; private set; }
        private void OnQuitarVariante()
        {
            if (VarianteSeleccionada == null)
            {
                return;
            }
            _ = Variantes.Remove(VarianteSeleccionada);
            VarianteSeleccionada = null;
        }

        public RelayCommand SubirVarianteCommand { get; private set; }
        private bool CanSubirVariante()
        {
            return VarianteSeleccionada != null && Variantes.IndexOf(VarianteSeleccionada) > 0;
        }
        private void OnSubirVariante()
        {
            MoverVariante(-1);
        }

        public RelayCommand BajarVarianteCommand { get; private set; }
        private bool CanBajarVariante()
        {
            int indice = VarianteSeleccionada == null ? -1 : Variantes.IndexOf(VarianteSeleccionada);
            return indice >= 0 && indice < Variantes.Count - 1;
        }
        private void OnBajarVariante()
        {
            MoverVariante(1);
        }

        private void MoverVariante(int desplazamiento)
        {
            VarianteModel seleccionada = VarianteSeleccionada;
            int indice = Variantes.IndexOf(seleccionada);
            int destino = indice + desplazamiento;
            if (indice < 0 || destino < 0 || destino >= Variantes.Count)
            {
                return;
            }
            Variantes.Move(indice, destino);
            VarianteSeleccionada = seleccionada;
            RefrescarComandosDeVariantes();
        }

        public RelayCommand GuardarVariantesCommand { get; private set; }
        private async void OnGuardarVariantes()
        {
            try
            {
                await _servicio.GuardarVariantes(PrincipalVariantes, Variantes.ToList());
                _dialogService.ShowNotification(Variantes.Any()
                    ? "Variantes guardadas. La familia se republica en la web en unos minutos"
                    : "La familia de variantes se ha deshecho: sus referencias vuelven a ser productos sueltos en la web");
                await CargarVariantesAsync(ProductoActual.Producto);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        #endregion

        #region Códigos de barras (NestoAPI#605)

        // NestoAPI#605: un producto tiene varios códigos de barras (el proveedor lo cambia por lote, la caja
        // de 100 lleva el suyo...). El principal sigue siendo Productos.CodBarras y lo mantiene la API; aquí
        // se añaden, se cambia cuál es el principal y se dan de baja. Cada acción va directa a la API (no
        // hay "Guardar"): la lista se recarga después de cada una.
        public ObservableCollection<CodigoBarrasProductoModel> CodigosBarras { get; } = new();

        /// <summary>Mismo criterio que el resto de datos de la ficha que se editan aquí: el grupo Compras.</summary>
        public bool PuedeEditarCodigosBarras => EsDelGrupoCompras;

        private bool _hayCodigosBarras;
        /// <summary>False si la API publicada todavía no tiene el endpoint: entonces la pestaña no se ve.</summary>
        public bool HayCodigosBarras
        {
            get => _hayCodigosBarras;
            private set => SetProperty(ref _hayCodigosBarras, value);
        }

        private string _codigoBarrasPrincipal;
        public string CodigoBarrasPrincipal
        {
            get => _codigoBarrasPrincipal;
            private set => SetProperty(ref _codigoBarrasPrincipal, value);
        }

        private CodigoBarrasProductoModel _codigoBarrasSeleccionado;
        public CodigoBarrasProductoModel CodigoBarrasSeleccionado
        {
            get => _codigoBarrasSeleccionado;
            set
            {
                if (SetProperty(ref _codigoBarrasSeleccionado, value))
                {
                    RefrescarComandosDeCodigosBarras();
                }
            }
        }

        private string _nuevoCodigoBarras;
        public string NuevoCodigoBarras
        {
            get => _nuevoCodigoBarras;
            set
            {
                if (SetProperty(ref _nuevoCodigoBarras, value))
                {
                    AnnadirCodigoBarrasCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private int _nuevaCantidadCodigoBarras = 1;
        public int NuevaCantidadCodigoBarras
        {
            get => _nuevaCantidadCodigoBarras;
            set
            {
                if (SetProperty(ref _nuevaCantidadCodigoBarras, value))
                {
                    AnnadirCodigoBarrasCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private string _nuevoProveedorCodigoBarras;
        public string NuevoProveedorCodigoBarras
        {
            get => _nuevoProveedorCodigoBarras;
            set => SetProperty(ref _nuevoProveedorCodigoBarras, value);
        }

        internal async Task CargarCodigosBarrasAsync()
        {
            // En su propio try, como las variantes: que esto falle no puede impedir abrir la ficha.
            try
            {
                CodigosBarras.Clear();
                CodigoBarrasSeleccionado = null;
                string producto = ProductoActual?.Producto?.Trim();
                List<CodigoBarrasProductoModel> codigos = string.IsNullOrEmpty(producto)
                    ? null
                    : await _servicio.LeerCodigosBarras(producto);
                // TODO NestoAPI#605: con la API nueva en producción, null (404) ya no debería llegar nunca.
                HayCodigosBarras = codigos != null;
                foreach (CodigoBarrasProductoModel codigo in (codigos ?? new List<CodigoBarrasProductoModel>())
                    .Where(c => c.Activo)
                    .OrderByDescending(c => c.Principal)
                    .ThenBy(c => c.Cantidad)
                    .ThenByDescending(c => c.Fecha))
                {
                    CodigosBarras.Add(codigo);
                }
                CodigoBarrasPrincipal = CodigosBarras.FirstOrDefault(c => c.Principal)?.Codigo?.Trim()
                    ?? ProductoActual?.CodigoBarras?.Trim();
                if (ProductoActual != null && HayCodigosBarras)
                {
                    ProductoActual.CodigoBarras = CodigoBarrasPrincipal;
                }
            }
            catch (Exception ex)
            {
                HayCodigosBarras = false;
                _dialogService.ShowError("No se han podido cargar los códigos de barras: " + ex.Message);
            }
            finally
            {
                RefrescarComandosDeCodigosBarras();
            }
        }

        private void RefrescarComandosDeCodigosBarras()
        {
            AnnadirCodigoBarrasCommand.NotifyCanExecuteChanged();
            HacerPrincipalCodigoBarrasCommand.NotifyCanExecuteChanged();
            DarDeBajaCodigoBarrasCommand.NotifyCanExecuteChanged();
        }

        public RelayCommand AnnadirCodigoBarrasCommand { get; private set; }
        private bool CanAnnadirCodigoBarras()
        {
            return PuedeEditarCodigosBarras && HayCodigosBarras && ProductoActual != null
                && !string.IsNullOrWhiteSpace(NuevoCodigoBarras) && NuevaCantidadCodigoBarras > 0;
        }
        private async void OnAnnadirCodigoBarras()
        {
            try
            {
                string producto = ProductoActual.Producto.Trim();
                string codigo = NuevoCodigoBarras.Trim();
                RespuestaAnnadirCodigoBarras respuesta = await _servicio.AnnadirCodigoBarras(
                    producto, codigo, NuevaCantidadCodigoBarras, NuevoProveedorCodigoBarras, permitirCompartido: false);

                if (respuesta.Resultado == ResultadoAnnadirCodigoBarras.EnOtroProducto)
                {
                    // Caso guantes: el proveedor manda el mismo código para dos tallas. Se comparte solo si
                    // quien edita la ficha lo confirma expresamente.
                    if (!await _dialogService.ShowConfirmationAsync("Código de barras de otro producto", TextoCodigoEnOtroProducto(codigo, respuesta)))
                    {
                        return;
                    }
                    respuesta = await _servicio.AnnadirCodigoBarras(
                        producto, codigo, NuevaCantidadCodigoBarras, NuevoProveedorCodigoBarras, permitirCompartido: true);
                }

                if (respuesta.Resultado == ResultadoAnnadirCodigoBarras.YaEraDelProducto)
                {
                    _dialogService.ShowNotification($"El código {codigo} ya era de este producto");
                }
                NuevoCodigoBarras = null;
                NuevaCantidadCodigoBarras = 1;
                NuevoProveedorCodigoBarras = null;
                await CargarCodigosBarrasAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        internal static string TextoCodigoEnOtroProducto(string codigo, RespuestaAnnadirCodigoBarras respuesta)
        {
            List<ProductoDelCodigoBarrasModel> productos = respuesta?.Productos ?? new List<ProductoDelCodigoBarrasModel>();
            if (!productos.Any())
            {
                string mensaje = string.IsNullOrWhiteSpace(respuesta?.Mensaje)
                    ? $"El código {codigo} ya es de otro producto."
                    : respuesta.Mensaje.Trim();
                return mensaje + Environment.NewLine + Environment.NewLine + "¿Añadirlo también a este?";
            }
            string lista = string.Join(", ", productos.Select(p => $"{p.Producto?.Trim()} {p.Nombre?.Trim()}".Trim()));
            string de = productos.Count == 1 ? "del producto" : "de los productos";
            return $"Ese código ya es {de} {lista}." + Environment.NewLine + Environment.NewLine + "¿Añadirlo también a este?";
        }

        public RelayCommand HacerPrincipalCodigoBarrasCommand { get; private set; }
        public RelayCommand DarDeBajaCodigoBarrasCommand { get; private set; }
        private bool CanCambiarCodigoBarrasSeleccionado()
        {
            // El principal ni se vuelve a hacer principal ni se puede dar de baja (la API lo rechaza con 400):
            // para quitarlo, antes se hace principal otro.
            return PuedeEditarCodigosBarras && ProductoActual != null
                && CodigoBarrasSeleccionado != null && !CodigoBarrasSeleccionado.Principal;
        }

        private async void OnHacerPrincipalCodigoBarras()
        {
            try
            {
                CodigoBarrasProductoModel elegido = CodigoBarrasSeleccionado;
                await _servicio.HacerPrincipalCodigoBarras(ProductoActual.Producto.Trim(), elegido.Id);
                await CargarCodigosBarrasAsync();
                _dialogService.ShowNotification($"El código principal del producto es ahora el {elegido.Codigo?.Trim()}");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        private async void OnDarDeBajaCodigoBarras()
        {
            try
            {
                CodigoBarrasProductoModel elegido = CodigoBarrasSeleccionado;
                if (!await _dialogService.ShowConfirmationAsync("Dar de baja código de barras",
                    $"¿Dar de baja el código {elegido.Codigo?.Trim()}? Al leerlo con el escáner ya no saldrá este producto."))
                {
                    return;
                }
                await _servicio.DarDeBajaCodigoBarras(ProductoActual.Producto.Trim(), elegido.Id);
                await CargarCodigosBarrasAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        #endregion

        #region Sustitución temporal (NestoAPI#581)

        // NestoAPI#581: «mientras tanto, servid la 45685 en lugar de la 25539». Compras la da de alta aquí y quien mete
        // el pedido (plantilla, detalle, NestoApp) lo ve al meter el producto, con la opción de cambiarlo. Una sola
        // activa por producto: dar de alta otra anula la anterior. Cuándo deja de avisar lo decide la API.

        // NestoAPI#869: «Próxima entrada» de Algete. La API decide (pedido en el aire con su fecha, o la orientativa de los plazos del
        // proveedor habitual, o nada con el motivo) y da la frase; aquí solo se pinta.

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioProximaEntradaProducto ServicioProximaEntrada { get; set; }

        private ProximaEntradaProducto _proximaEntrada;
        /// <summary>Null si la API no la ha dado (falla o es anterior al endpoint): no se ve la línea.</summary>
        public ProximaEntradaProducto ProximaEntrada
        {
            get => _proximaEntrada;
            private set
            {
                if (SetProperty(ref _proximaEntrada, value))
                {
                    OnPropertyChanged(nameof(HayProximaEntrada));
                    OnPropertyChanged(nameof(TextoProximaEntrada));
                    OnPropertyChanged(nameof(AyudaProximaEntrada));
                }
            }
        }

        public bool HayProximaEntrada => !string.IsNullOrWhiteSpace(ProximaEntrada?.Texto);

        /// <summary>«Próxima entrada: Pedido 220856: 27/11 (fecha aproximada, …)» u «Orientativa: no hay pedido; si se pidiera hoy…».</summary>
        public string TextoProximaEntrada => HayProximaEntrada ? $"Próxima entrada: {ProximaEntrada.Texto.Trim()}" : null;

        /// <summary>El detalle de las cuentas (proveedor habitual, cada cuánto se le pide, cuánto tarda), para el ToolTip.</summary>
        public string AyudaProximaEntrada
        {
            get
            {
                ProximaEntradaProducto p = ProximaEntrada;
                if (p == null)
                {
                    return null;
                }
                var lineas = new List<string>();
                if (!string.IsNullOrWhiteSpace(p.EtiquetaCerteza))
                {
                    lineas.Add($"Certeza: {p.EtiquetaCerteza.Trim()}");
                }
                if (!string.IsNullOrWhiteSpace(p.NombreProveedorPedido) && p.Pedido.HasValue)
                {
                    lineas.Add($"Proveedor del pedido {p.Pedido}: {p.NombreProveedorPedido.Trim()}");
                }
                if (!string.IsNullOrWhiteSpace(p.ProveedorHabitual))
                {
                    string nombre = string.IsNullOrWhiteSpace(p.NombreProveedorHabitual) ? string.Empty : $" ({p.NombreProveedorHabitual.Trim()})";
                    lineas.Add($"Proveedor habitual: {p.ProveedorHabitual.Trim()}{nombre}");
                }
                if (p.CadenciaDias.HasValue)
                {
                    lineas.Add($"Se le suele pedir cada {p.CadenciaDias} días");
                }
                if (p.PlazoDias.HasValue)
                {
                    lineas.Add(p.PlazoPropio
                        ? $"Suele tardar hasta {p.PlazoDias} días (8 de cada 10 pedidos llegan antes)"
                        : $"Sin historial suficiente de este proveedor: se cuenta con el plazo general ({p.PlazoDias} días)");
                }
                if (p.Tipo == ProximaEntradaProducto.TIPO_PEDIDO && p.FechaSiSePidieraHoy.HasValue)
                {
                    lineas.Add($"Si se pidiera hoy, llegaría hacia el {p.FechaSiSePidieraHoy.Value:dd/MM/yyyy}");
                }
                return lineas.Any() ? string.Join(Environment.NewLine, lineas) : null;
            }
        }

        internal async Task CargarProximaEntradaAsync()
        {
            // En su propio try, como las sustituciones: que esto falle no puede impedir abrir la ficha.
            try
            {
                ProximaEntrada = null;
                string producto = ProductoActual?.Producto?.Trim();
                if (string.IsNullOrEmpty(producto) || ServicioProximaEntrada == null)
                {
                    return;
                }
                ProximaEntradaProducto leida = await ServicioProximaEntrada.Leer(Constantes.Empresas.EMPRESA_DEFECTO, producto, Constantes.Almacenes.ALMACEN_ALGETE);
                // Si mientras tanto se ha cargado otro producto, no se pinta la de este
                if (leida != null && string.Equals(ProductoActual?.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase))
                {
                    ProximaEntrada = leida;
                }
            }
            catch (Exception)
            {
                // Información de apoyo: sin ella, la ficha se abre igual
            }
        }

        // Sugerencia 1478 (Manuel, Compras): flechas para pasar a la referencia anterior o a la siguiente que exista sin teclearla.
        // Qué referencia va antes o después lo dice la API (GET api/Productos/Vecinos); aquí solo se guarda y se navega.

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioVecinosProducto ServicioVecinos { get; set; }

        private string _referenciaAnterior;
        /// <summary>Null si no hay (primera referencia) o la API no lo ha dicho: la flecha queda deshabilitada.</summary>
        public string ReferenciaAnterior
        {
            get => _referenciaAnterior;
            private set
            {
                if (SetProperty(ref _referenciaAnterior, value))
                {
                    OnPropertyChanged(nameof(AyudaReferenciaAnterior));
                    IrAReferenciaAnteriorCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        private string _referenciaSiguiente;
        /// <summary>Null si no hay (última referencia) o la API no lo ha dicho: la flecha queda deshabilitada.</summary>
        public string ReferenciaSiguiente
        {
            get => _referenciaSiguiente;
            private set
            {
                if (SetProperty(ref _referenciaSiguiente, value))
                {
                    OnPropertyChanged(nameof(AyudaReferenciaSiguiente));
                    IrAReferenciaSiguienteCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        public string AyudaReferenciaAnterior => string.IsNullOrWhiteSpace(ReferenciaAnterior)
            ? "No hay referencia anterior"
            : $"Referencia anterior ({ReferenciaAnterior}) · Alt+Izquierda";

        public string AyudaReferenciaSiguiente => string.IsNullOrWhiteSpace(ReferenciaSiguiente)
            ? "No hay referencia siguiente"
            : $"Referencia siguiente ({ReferenciaSiguiente}) · Alt+Derecha";

        public RelayCommand IrAReferenciaAnteriorCommand { get; }

        public RelayCommand IrAReferenciaSiguienteCommand { get; }

        private void PonerVecinos(string anterior, string siguiente)
        {
            ReferenciaAnterior = string.IsNullOrWhiteSpace(anterior) ? null : anterior.Trim();
            ReferenciaSiguiente = string.IsNullOrWhiteSpace(siguiente) ? null : siguiente.Trim();
        }

        internal async Task CargarVecinosAsync()
        {
            // En su propio try: que esto falle no puede impedir abrir la ficha (sin respuesta, sin flechas)
            int carga = _cargaProductoActual;
            try
            {
                string producto = ProductoActual?.Producto?.Trim();
                if (string.IsNullOrEmpty(producto) || ServicioVecinos == null)
                {
                    return;
                }
                VecinosProducto leidos = await ServicioVecinos.Leer(Constantes.Empresas.EMPRESA_DEFECTO, producto);
                if (leidos == null)
                {
                    return;
                }
                // Si mientras tanto se ha cargado otro producto, o la respuesta dice ser de otro, no se pinta
                bool sigueEnPantalla = EsCargaVigente(carga) && string.Equals(ProductoActual?.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase);
                bool esDeEste = string.IsNullOrWhiteSpace(leidos.Producto)
                    || string.Equals(leidos.Producto.Trim(), producto, StringComparison.OrdinalIgnoreCase);
                if (sigueEnPantalla && esDeEste)
                {
                    PonerVecinos(leidos.Anterior, leidos.Siguiente);
                }
            }
            catch (Exception)
            {
                // Ayuda para moverse: sin ella, la ficha se abre igual
            }
        }

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioSustitucionesProducto ServicioSustituciones { get; set; }

        /// <summary>Todas las del producto (la activa primero), con su estado.</summary>
        public ObservableCollection<SustitucionProductoDTO> Sustituciones { get; } = new();

        /// <summary>Mismo criterio que el resto de datos de la ficha que se editan aquí: el grupo Compras.</summary>
        public bool PuedeEditarSustituciones => EsDelGrupoCompras;

        private SustitucionProductoDTO _sustitucionActiva;
        /// <summary>La no anulada (vigente, sin efecto porque hay stock, o caducada). Null si no hay.</summary>
        public SustitucionProductoDTO SustitucionActiva
        {
            get => _sustitucionActiva;
            private set
            {
                if (SetProperty(ref _sustitucionActiva, value))
                {
                    OnPropertyChanged(nameof(HaySustitucionActiva));
                    OnPropertyChanged(nameof(TextoSustitucionActiva));
                    AnularSustitucionCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public bool HaySustitucionActiva => SustitucionActiva != null;

        /// <summary>Lo que se ve en la ficha a todo el mundo: el aviso y, si ahora no avisa, por qué.</summary>
        public string TextoSustitucionActiva
        {
            get
            {
                if (SustitucionActiva == null)
                {
                    return null;
                }
                string aviso = SustitucionActiva.Aviso?.Trim();
                return SustitucionActiva.Vigente || string.IsNullOrWhiteSpace(SustitucionActiva.Estado)
                    ? aviso
                    : $"{aviso} (ahora no avisa: {SustitucionActiva.Estado.Trim().ToLowerInvariant()})";
            }
        }

        private string _nuevoSustituto;
        public string NuevoSustituto
        {
            get => _nuevoSustituto;
            set
            {
                if (SetProperty(ref _nuevoSustituto, value))
                {
                    GuardarSustitucionCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private string _nuevoMotivoSustitucion;
        public string NuevoMotivoSustitucion
        {
            get => _nuevoMotivoSustitucion;
            set => SetProperty(ref _nuevoMotivoSustitucion, value);
        }

        private bool _nuevaSustitucionMientrasNoHayaStock = true;
        /// <summary>Por defecto, sí: se apaga sola en cuanto llega la mercancía del original.</summary>
        public bool NuevaSustitucionMientrasNoHayaStock
        {
            get => _nuevaSustitucionMientrasNoHayaStock;
            set
            {
                if (SetProperty(ref _nuevaSustitucionMientrasNoHayaStock, value))
                {
                    GuardarSustitucionCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private DateTime? _nuevaSustitucionFechaHasta;
        public DateTime? NuevaSustitucionFechaHasta
        {
            get => _nuevaSustitucionFechaHasta;
            set
            {
                if (SetProperty(ref _nuevaSustitucionFechaHasta, value))
                {
                    GuardarSustitucionCommand.NotifyCanExecuteChanged();
                }
            }
        }

        internal async Task CargarSustitucionesAsync()
        {
            // En su propio try, como los códigos de barras: que esto falle no puede impedir abrir la ficha.
            try
            {
                Sustituciones.Clear();
                SustitucionActiva = null;
                string producto = ProductoActual?.Producto?.Trim();
                if (string.IsNullOrEmpty(producto) || ServicioSustituciones == null)
                {
                    return;
                }
                // Null: la API publicada aún no tiene el endpoint. Se queda vacía y no se ve nada.
                List<SustitucionProductoDTO> lista = await ServicioSustituciones.Listar(Constantes.Empresas.EMPRESA_DEFECTO, producto);
                foreach (SustitucionProductoDTO sustitucion in lista ?? new List<SustitucionProductoDTO>())
                {
                    Sustituciones.Add(sustitucion);
                }
                SustitucionActiva = Sustituciones.FirstOrDefault(s => s.EstaActiva);
            }
            catch (Exception)
            {
                // Es información de apoyo en la ficha: sin ella, la ficha se abre igual
            }
            finally
            {
                GuardarSustitucionCommand.NotifyCanExecuteChanged();
                AnularSustitucionCommand.NotifyCanExecuteChanged();
            }
        }

        public RelayCommand GuardarSustitucionCommand { get; private set; }
        private bool CanGuardarSustitucion()
        {
            return PuedeEditarSustituciones && ProductoActual != null && !string.IsNullOrWhiteSpace(NuevoSustituto)
                && (NuevaSustitucionMientrasNoHayaStock || NuevaSustitucionFechaHasta.HasValue);
        }
        internal async Task GuardarSustitucionAsync()
        {
            string producto = ProductoActual.Producto.Trim();
            string sustituto = NuevoSustituto.Trim();
            if (SustitucionActiva != null && !await _dialogService.ShowConfirmationAsync("Sustitución del producto",
                $"Ahora se sustituye por la {SustitucionActiva.ProductoSustituto?.Trim()}. ¿Cambiarla por la {sustituto}?"))
            {
                return;
            }
            _ = await ServicioSustituciones.Crear(producto, new NuevaSustitucionProductoDTO
            {
                Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                ProductoSustituto = sustituto,
                Motivo = string.IsNullOrWhiteSpace(NuevoMotivoSustitucion) ? null : NuevoMotivoSustitucion.Trim(),
                MientrasNoHayaStock = NuevaSustitucionMientrasNoHayaStock,
                FechaHasta = NuevaSustitucionFechaHasta?.Date
            });
            NuevoSustituto = null;
            NuevoMotivoSustitucion = null;
            NuevaSustitucionMientrasNoHayaStock = true;
            NuevaSustitucionFechaHasta = null;
            await CargarSustitucionesAsync();
            _dialogService.ShowNotification($"Desde ahora, al meter la {producto} en un pedido se avisará de que hay que servir la {sustituto}");
        }
        private async void OnGuardarSustitucion()
        {
            try
            {
                await GuardarSustitucionAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        public RelayCommand AnularSustitucionCommand { get; private set; }
        private bool CanAnularSustitucion()
        {
            return PuedeEditarSustituciones && ProductoActual != null && SustitucionActiva != null;
        }
        internal async Task AnularSustitucionAsync()
        {
            SustitucionProductoDTO activa = SustitucionActiva;
            if (activa == null || !await _dialogService.ShowConfirmationAsync("Anular sustitución",
                $"¿Dejar de avisar de que hay que servir la {activa.ProductoSustituto?.Trim()} en lugar de la {activa.Producto?.Trim()}?"))
            {
                return;
            }
            await ServicioSustituciones.Anular(Constantes.Empresas.EMPRESA_DEFECTO, ProductoActual.Producto.Trim(), activa.Id);
            await CargarSustitucionesAsync();
        }
        private async void OnAnularSustitucion()
        {
            try
            {
                await AnularSustitucionAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        #endregion

        #region Estado del producto (Nesto#624, NestoAPI#738, sugerencia 793 de Manuel)

        // Antes el estado era una casilla de texto que se escribía pero no se guardaba. Ahora es un desplegable: al cambiarlo,
        // el mismo flujo que la ventana masiva con una lista de un producto (vista previa → pregunta de los controles de stock
        // o confirmación con los avisos → aplicar → se vuelve a cargar la ficha). Si se cancela o falla, vuelve al que tenía.

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioEstadoProductos ServicioEstadoProductos { get; set; }

        private const string MENSAJE_SIN_PERMISO_ESTADO = global::Nesto.Modules.Producto.ServicioEstadoProductos.MENSAJE_SIN_PERMISO;

        /// <summary>Compras y Dirección: los mismos que deja la API.</summary>
        public bool PuedeCambiarEstado { get; }

        /// <summary>Los estados de la tabla EstadosProducto (GET api/Productos/Estados).</summary>
        public ObservableCollection<EstadoProductoDTO> EstadosProducto { get; } = new ObservableCollection<EstadoProductoDTO>();

        private bool _estadosProductoLeidos;
        private bool _sincronizandoEstado;

        private EstadoProductoDTO _estadoProductoSeleccionado;
        /// <summary>El elegido en el desplegable. Si lo cambia el usuario, empieza el cambio de estado.</summary>
        public EstadoProductoDTO EstadoProductoSeleccionado
        {
            get => _estadoProductoSeleccionado;
            set
            {
                if (!SetProperty(ref _estadoProductoSeleccionado, value) || _sincronizandoEstado || value == null)
                {
                    return;
                }
                if (ProductoActual == null || value.Estado == ProductoActual.Estado)
                {
                    return;
                }
                CambioEstadoEnCurso = CambiarEstadoAsync(value);
            }
        }

        /// <summary>El último cambio de estado lanzado desde el desplegable (para esperarlo en los tests).</summary>
        internal Task CambioEstadoEnCurso { get; private set; } = Task.CompletedTask;

        private bool _estaCambiandoEstado;
        public bool EstaCambiandoEstado
        {
            get => _estaCambiandoEstado;
            private set
            {
                if (SetProperty(ref _estaCambiandoEstado, value))
                {
                    OnPropertyChanged(nameof(DesplegableEstadoHabilitado));
                }
            }
        }

        public bool DesplegableEstadoHabilitado => PuedeCambiarEstado && !EstaCambiandoEstado;

        public string AyudaEstado => PuedeCambiarEstado
            ? "Al cambiarlo se le enseña antes lo que va a pasar (pedidos pendientes, stock, controles de stock) y se le pide confirmación"
            : MENSAJE_SIN_PERMISO_ESTADO;

        /// <summary>Pone el desplegable en el estado de la ficha (lee los estados la primera vez) sin lanzar ningún cambio.</summary>
        internal async Task SincronizarEstadoProductoAsync()
        {
            if (!_estadosProductoLeidos && ServicioEstadoProductos != null)
            {
                try
                {
                    List<EstadoProductoDTO> estados = await ServicioEstadoProductos.LeerEstados(Constantes.Empresas.EMPRESA_DEFECTO);
                    EstadosProducto.Clear();
                    foreach (EstadoProductoDTO estado in (estados ?? new List<EstadoProductoDTO>()).OrderBy(e => e.Estado))
                    {
                        EstadosProducto.Add(estado);
                    }
                    _estadosProductoLeidos = true;
                }
                catch (Exception)
                {
                    // Sin la lista se enseña al menos el estado que tiene (y se vuelve a intentar con el siguiente producto)
                }
            }
            PonerEstadoDeLaFicha();
        }

        private void PonerEstadoDeLaFicha()
        {
            EstadoProductoDTO actual = null;
            if (ProductoActual != null)
            {
                actual = EstadosProducto.FirstOrDefault(e => e.Estado == ProductoActual.Estado);
                if (actual == null)
                {
                    actual = new EstadoProductoDTO { Estado = ProductoActual.Estado };
                    EstadosProducto.Add(actual);
                }
            }
            _sincronizandoEstado = true;
            try
            {
                // Se avisa después de volver (o de no cambiar): el ComboBox no siempre se entera si se le cambia dentro de su setter
                _estadoProductoSeleccionado = actual;
                OnPropertyChanged(nameof(EstadoProductoSeleccionado));
            }
            finally
            {
                _sincronizandoEstado = false;
            }
        }

        private string TextoEstadoProducto(short estado) =>
            EstadosProducto.FirstOrDefault(e => e.Estado == estado)?.Texto ?? estado.ToString();

        internal async Task CambiarEstadoAsync(EstadoProductoDTO nuevo)
        {
            string producto = ProductoActual?.Producto?.Trim();
            if (string.IsNullOrEmpty(producto) || nuevo == null || ServicioEstadoProductos == null || !PuedeCambiarEstado)
            {
                PonerEstadoDeLaFicha();
                return;
            }
            bool cambiado = false;
            EstaCambiandoEstado = true;
            try
            {
                VistaPreviaEstadoProductosDTO vista = await ServicioEstadoProductos.VistaPrevia(Constantes.Empresas.EMPRESA_DEFECTO,
                    new FiltroEstadoProductos { Productos = new List<string> { producto } }, nuevo.Estado);
                ProductoEstadoVistaPreviaDTO fila = vista?.Productos?.FirstOrDefault(p => string.Equals(p.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase))
                    ?? vista?.Productos?.FirstOrDefault();
                if (vista == null)
                {
                    return;
                }
                if (!vista.PuedeCambiar)
                {
                    _dialogService.ShowError(MENSAJE_SIN_PERMISO_ESTADO);
                    return;
                }
                if (!string.IsNullOrWhiteSpace(fila?.MotivoNoSeCambia))
                {
                    _dialogService.ShowNotification(FlujoCambioEstadoProductos.TITULO, fila.MotivoNoSeCambia.Trim());
                    return;
                }
                string resumen = $"¿Cambia el estado de {producto} de «{TextoEstadoProducto(ProductoActual.Estado)}» a «{nuevo.Texto}»?";
                IEnumerable<string> avisos = fila?.Avisos != null && fila.Avisos.Count > 0 ? fila.Avisos : vista.Avisos;
                DecisionCambioEstado decision = FlujoCambioEstadoProductos.Preguntar(_dialogService, vista, avisos, resumen, confirmarSiempre: true);
                if (decision == DecisionCambioEstado.Cancelar)
                {
                    return;
                }
                ResultadoCambioEstadoProductosDTO resultado = await ServicioEstadoProductos.Cambiar(Constantes.Empresas.EMPRESA_DEFECTO,
                    new[] { producto }, nuevo.Estado, decision == DecisionCambioEstado.AplicarQuitandoControles);
                _dialogService.ShowNotification(FlujoCambioEstadoProductos.TITULO, FlujoCambioEstadoProductos.TextoResultado(resultado));
                cambiado = resultado != null && resultado.Cambiados > 0;
            }
            catch (Exception ex)
            {
                // Los 400/403/500 de la API traen su texto en castellano
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCambiandoEstado = false;
                if (!cambiado)
                {
                    // Cancelado, no permitido, sin cambio o error: el desplegable vuelve al estado que tiene
                    PonerEstadoDeLaFicha();
                }
            }
            if (cambiado)
            {
                // Se vuelve a cargar: el estado nuevo y, si vuelve a Disponible, sus controles de stock
                await CargarProducto(producto);
            }
        }

        #endregion

        #region Etiqueta de código de barras (Nesto#534, NestoAPI#654)

        // Sugerencia 546 (Paloma): la etiqueta de 30×20 mm con el código de barras del producto, para pegarla en lo que no
        // tiene un código que se pueda leer. La monta e imprime la API, en la impresora de etiquetas del usuario.

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioEtiquetasProducto ServicioEtiquetasProducto { get; set; }

        /// <summary>Compras, Almacén, Tiendas, Dirección e Informática: los mismos que deja la API.</summary>
        public bool PuedeImprimirEtiquetaCodigoBarras { get; }

        private int _copiasEtiquetaCodigoBarras = 1;
        /// <summary>Cuántas etiquetas iguales (de 1 a 100).</summary>
        public int CopiasEtiquetaCodigoBarras
        {
            get => _copiasEtiquetaCodigoBarras;
            set => SetProperty(ref _copiasEtiquetaCodigoBarras, Math.Max(1, Math.Min(100, value)));
        }

        public IAsyncRelayCommand ImprimirEtiquetaCodigoBarrasCommand { get; }

        /// <summary>
        /// Sugerencia 1355 (Paloma): la etiqueta ya ha salido y el aviso está cerrado. La vista pone el cursor en «Referencia»
        /// para teclear la siguiente sin tocar el ratón.
        /// </summary>
        public event Action EtiquetaCodigoBarrasImpresa;

        private string _mensajeEtiquetaCodigoBarras;
        /// <summary>
        /// Sugerencia 1359 (Paloma): lo que ha pasado con la última etiqueta, escrito junto al botón, sin ventana que cerrar.
        /// La ventana solo sale cuando hay algo que conviene leer: al producto se le acaba de dar un código interno, o ha fallado.
        /// </summary>
        public string MensajeEtiquetaCodigoBarras
        {
            get => _mensajeEtiquetaCodigoBarras;
            private set => SetProperty(ref _mensajeEtiquetaCodigoBarras, value);
        }

        internal async Task ImprimirEtiquetaCodigoBarrasAsync()
        {
            string producto = ProductoActual?.Producto?.Trim();
            if (string.IsNullOrEmpty(producto) || ServicioEtiquetasProducto == null)
            {
                return;
            }
            MensajeEtiquetaCodigoBarras = null;
            try
            {
                ResultadoEtiquetasProducto resultado = await ServicioEtiquetasProducto
                    .Imprimir(Constantes.Empresas.EMPRESA_DEFECTO, producto, CopiasEtiquetaCodigoBarras).ConfigureAwait(true);
                string texto = TextoEtiquetaImpresa(producto, resultado);
                MensajeEtiquetaCodigoBarras = texto;
                if (resultado?.CodigoAsignado == true)
                {
                    _dialogService.ShowNotification(texto);
                }
                EtiquetaCodigoBarrasImpresa?.Invoke();
                if (resultado?.CodigoAsignado == true && !string.IsNullOrWhiteSpace(resultado.CodigoBarras))
                {
                    // Nesto#598: el código interno recién dado tiene que salir en la lista de códigos de la ficha
                    await CargarCodigosBarrasAsync().ConfigureAwait(true);
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"No se ha podido imprimir la etiqueta.\n{ex.Message}");
            }
        }

        /// <summary>
        /// Nesto#598 (NestoAPI#791): lo que dice la API, el código impreso (si su texto no lo lleva) y, si la API se lo acaba de
        /// dar, que es el código interno nuevo del producto.
        /// </summary>
        internal static string TextoEtiquetaImpresa(string producto, ResultadoEtiquetasProducto resultado)
        {
            var texto = new StringBuilder(string.IsNullOrWhiteSpace(resultado?.Mensaje)
                ? $"Etiqueta de {producto} mandada a la impresora."
                : resultado.Mensaje.Trim());
            string codigo = resultado?.CodigoBarras?.Trim();
            if (!string.IsNullOrEmpty(codigo))
            {
                if (resultado.CodigoAsignado)
                {
                    texto.Append($"\nEl producto no tenía código de barras: se le ha dado el código interno {codigo}.");
                }
                else if (!texto.ToString().Contains(codigo))
                {
                    texto.Append($"\nCódigo impreso: {codigo}.");
                }
            }
            return texto.ToString();
        }

        #endregion

        public RelayCommand ImprimirEtiquetasProductoCommand { get; private set; }
        private bool CanImprimirEtiquetasProducto()
        {
            return ProductosResultadoBusqueda != null && ProductosResultadoBusqueda.Lista != null && ProductosResultadoBusqueda.Lista.Any();
        }
        private async void OnImprimirEtiquetasProducto()
        {
            EstaCargandoProductos = true;
            try
            {
                List<string> listaDeProductos = ProductosResultadoBusqueda.Lista.Select(item => (item as ProductoModel).Producto).ToList();
                // Nesto#340 (Fase 2, 21/08/26): flag MotorPdfEtiquetasTienda retirado. El piloto
                // se comparó contra el papel precortado real y nadie tiene ya el parámetro en RDLC.
                // Era el ÚLTIMO informe que renderizaba en local: con esto se va ReportViewer.
                byte[] pdf = await _servicioInformes.DescargarEtiquetasTiendaPdf(listaDeProductos, EtiquetaPrimera);
                string fileName = Path.GetTempPath() + "InformeEtiquetasTienda.pdf";
                File.WriteAllBytes(fileName, pdf);
                _ = Process.Start(new ProcessStartInfo(fileName) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"No se han podido imprimir las etiquetas.\n{ex.Message}");
            }
            finally
            {
                EstaCargandoProductos = false;
            }

        }

        // Sugerencia 1555 (Carlos, 02/12/26): en la pestaña «Kit», lo disponible de cada componente en el almacén con el que se monta,
        // la línea del color de la plantilla de venta y cuántos kits se pueden montar. El disponible lo da la API
        // (GET api/Productos/Disponibles, todos los productos de una vez); las cuentas, ReglaDisponibleKit.

        /// <summary>El cliente de la API (sustituible en los tests).</summary>
        internal IServicioDisponiblesProductos ServicioDisponibles { get; set; }

        private string _almacenKit;
        /// <summary>El almacén con el que «Montar kit» monta (parámetro AlmacenInventario); ALG si no lo tiene.</summary>
        public string AlmacenKit
        {
            get => _almacenKit;
            private set => SetProperty(ref _almacenKit, value);
        }

        private string _textoKitsMontables;
        /// <summary>«Se pueden montar N kits con lo disponible en ALG (M contando los demás almacenes)»; null si no se sabe.</summary>
        public string TextoKitsMontables
        {
            get => _textoKitsMontables;
            private set
            {
                if (SetProperty(ref _textoKitsMontables, value))
                {
                    OnPropertyChanged(nameof(HayTextoKitsMontables));
                }
            }
        }

        public bool HayTextoKitsMontables => !string.IsNullOrWhiteSpace(TextoKitsMontables);

        internal async Task CargarDisponiblesKitAsync()
        {
            // En su propio try: que esto falle no impide abrir la ficha ni montar el kit (sin respuesta, la pestaña como siempre)
            int carga = _cargaProductoActual;
            List<KitContienePerteneceModel> lineas = ProductosKit;
            try
            {
                if (lineas == null || !lineas.Any() || ServicioDisponibles == null)
                {
                    return;
                }
                string almacen = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenInventario);
                List<DisponibleProducto> disponibles = await ServicioDisponibles.Leer(lineas.Select(l => l.ProductoId));
                // Si mientras tanto se ha cargado otro producto, esto ya no es de la pestaña que se ve
                if (!EsCargaVigente(carga) || !ReferenceEquals(lineas, ProductosKit) || disponibles == null)
                {
                    return;
                }
                AlmacenKit = string.IsNullOrWhiteSpace(almacen) ? Constantes.Almacenes.ALMACEN_CENTRAL : almacen.Trim();
                ReglaDisponibleKit.PonerDisponibles(lineas, disponibles, AlmacenKit);
                RecalcularDisponiblesKit();
            }
            catch (Exception)
            {
                // Ayuda para montar: sin ella, la pestaña se ve como siempre
            }
        }

        private void RecalcularDisponiblesKit()
        {
            List<KitContienePerteneceModel> lineas = ProductosKit;
            if (lineas == null)
            {
                TextoKitsMontables = null;
                return;
            }
            ReglaDisponibleKit.PintarLineas(lineas, CantidadKitMontar);
            TextoKitsMontables = ReglaDisponibleKit.TextoKitsMontables(lineas, AlmacenKit);
        }

        public RelayCommand MontarKitCommand { get; private set; }
        private bool CanMontarKit()
        {
            return CantidadKitMontar != 0;
        }
        private async void OnMontarKit()
        {
            try
            {
                string almacen = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenInventario);
                int traspaso = await _servicio.MontarKit(almacen, ProductoActual.Producto, CantidadKitMontar);
                if (traspaso != 0)
                {
                    ProductoActual = await _servicio.LeerProducto(ProductoActual.Producto);
                    await CargarDisponiblesKitAsync(); // Sugerencia 1555: los componentes ya han salido
                    _dialogService.ShowNotification($"Creado el kit con nº de traspaso {traspaso}");
                    if (almacen == Constantes.Almacenes.ALMACEN_CENTRAL)
                    {
                        await AbrirInformeMontarKitProductos(traspaso, _servicioInformes);
                    }
                }
                else
                {
                    _dialogService.ShowError("No se ha podido crear el kit");
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        // Nesto#340 (Fase 2 RDLC→QuestPDF): el PDF se genera en NestoAPI y se descarga, en vez de
        // renderizar MontarKitProductos.rdlc en local. Informe interno de almacén → switch directo
        // sin flag (la lección del flag aplica a los informes que salen al cliente/almacén externo).
        private static async Task AbrirInformeMontarKitProductos(int traspaso, Nesto.Infrastructure.Services.InformesService servicioInformes)
        {
            byte[] pdf = await servicioInformes.DescargarMontarKitProductosPdf(traspaso);
            string fileName = Path.GetTempPath() + "InformeMontarKitProductos.pdf";
            File.WriteAllBytes(fileName, pdf);
            _ = Process.Start(new ProcessStartInfo(fileName) { UseShellExecute = true });
        }

        public ICommand SeleccionarProductoCommand { get; private set; }

        private bool CanSeleccionarProducto()
        {
            return true;
        }
        private void OnSeleccionarProducto()
        {
            if (ProductoResultadoSeleccionado != null)
            {
                _messenger.Send(new ProductoSeleccionadoMensaje(ProductoResultadoSeleccionado.Producto));
                // Elegido el producto, se cierra la ficha de Productos si es la pestaña activa. Se reconoce por
                // su ViewModel (el DataContext de su contenido), sin conocer el tipo de la vista (Nesto#490).
                object vista = _navegacion.VistaActiva("MainRegion");
                object vmActivo = (vista as FrameworkElement)?.DataContext
                    ?? ((vista as ContentControl)?.Content as FrameworkElement)?.DataContext;
                if (vmActivo is ProductoViewModel vm && vm.Titulo == Titulo)
                {
                    _navegacion.CerrarVistaActiva("MainRegion");
                }
            }
        }

        #endregion


        // Nesto#490 (4C.4): cada navegación abre una ficha de productos nueva (antes IsNavigationTarget = false).
        // Mismas claves que con Prism; GetValue<object> devuelve null si no vienen, como su indexador.
        public async void AlLlegar(ParametrosNavegacion parametros)
        {
            AlmacenDefecto = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta);

            // Issue #343: permitir llegar con un texto de búsqueda contextual (p. ej. desde
            // el diálogo "Reportar Error" de Videos) para lanzar directamente la búsqueda por
            // nombre, igual que un Alt+C.
            string busquedaContextual = parametros?.GetValue<object>("busquedaContextualParameter") as string;
            if (!string.IsNullOrWhiteSpace(busquedaContextual))
            {
                FiltroNombre = busquedaContextual;
                if (BuscarContextualCommand.CanExecute(busquedaContextual))
                {
                    BuscarContextualCommand.Execute(busquedaContextual);
                }
                return;
            }

            object parametro = parametros?.GetValue<object>("numeroProductoParameter");
            ReferenciaBuscar = parametro != null
                ? parametro.ToString()
                : await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.UltNumProducto);
        }

        private void ControlStockChanged(object sender, EventArgs e)
        {
            GuardarProductoCommand.NotifyCanExecuteChanged();
        }
    }

    public enum Pestannas
    {
        Filtros = 0,
        Clientes = 1,
        Videos = 2,
        Kits = 3
    }
}

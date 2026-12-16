using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.OfertasCombinadas.Interfaces;
using Nesto.Modulos.OfertasCombinadas.Models;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;

namespace Nesto.Modulos.OfertasCombinadas.ViewModels
{
    public delegate void NuevaOfertaCombinadaCreadaHandler(OfertaCombinadaWrapper nuevoItem);
    public delegate void NuevaOfertaFamiliaCreadaHandler(OfertaPermitidaFamiliaWrapper nuevoItem);
    public delegate void NuevaCampanaCreadaHandler(CampanaWrapper nuevoItem);
    public delegate void NuevaOfertaProductoCreadaHandler(OfertaProductoWrapper nuevoItem);
    public delegate void NuevaOfertaEscalonadaCreadaHandler(OfertaEscalonadaWrapper nuevoItem);

    public class OfertasCombinadasViewModel : ViewModelBase
    {
        private readonly IOfertasCombinadasService _service;
        private readonly IConfiguracion _configuracion;
        private readonly IServicioDialogos _dialogService;
        private readonly IServicioProducto _servicioProducto;

        public OfertasCombinadasViewModel(IOfertasCombinadasService service, IConfiguracion configuracion, IServicioDialogos dialogService, IServicioProducto servicioProducto)
        {
            _service = service;
            _configuracion = configuracion;
            _dialogService = dialogService;
            _servicioProducto = servicioProducto;

            OfertasCombinadas = new ObservableCollection<OfertaCombinadaWrapper>();
            OfertasFamilia = new ObservableCollection<OfertaPermitidaFamiliaWrapper>();
            OfertasEscalonadas = new ObservableCollection<OfertaEscalonadaWrapper>();
            Campanas = new ObservableCollection<CampanaWrapper>();
            ResumenCampanas = new ObservableCollection<ResumenCampanaModel>();
            OfertasProducto = new ObservableCollection<OfertaProductoWrapper>();

            CargarCommand = new RelayCommand(async () => await OnCargar());
            NuevaOfertaCombinadaCommand = new RelayCommand(OnNuevaOfertaCombinada);
            GuardarOfertaCombinadaCommand = new RelayCommand<object>(async (o) => await OnGuardarOfertaCombinada(o as OfertaCombinadaWrapper));
            EliminarOfertaCombinadaCommand = new RelayCommand<object>(async (o) => await OnEliminarOfertaCombinada(o as OfertaCombinadaWrapper));

            NuevaOfertaFamiliaCommand = new RelayCommand(OnNuevaOfertaFamilia);
            GuardarOfertaFamiliaCommand = new RelayCommand<object>(async (o) => await OnGuardarOfertaFamilia(o as OfertaPermitidaFamiliaWrapper));
            EliminarOfertaFamiliaCommand = new RelayCommand<object>(async (o) => await OnEliminarOfertaFamilia(o as OfertaPermitidaFamiliaWrapper));

            NuevaOfertaEscalonadaCommand = new RelayCommand(OnNuevaOfertaEscalonada);
            GuardarOfertaEscalonadaCommand = new RelayCommand<object>(async (o) => await OnGuardarOfertaEscalonada(o as OfertaEscalonadaWrapper));
            EliminarOfertaEscalonadaCommand = new RelayCommand<object>(async (o) => await OnEliminarOfertaEscalonada(o as OfertaEscalonadaWrapper));
            AnadirReferenciasCommand = new RelayCommand(async () => await AnadirReferenciasAsync(), () => OfertaEscalonadaSeleccionada != null);
            NuevoProductoEscalonadoCommand = new RelayCommand(OnNuevoProductoEscalonado, () => OfertaEscalonadaSeleccionada != null);
            EliminarProductoEscalonadoCommand = new RelayCommand<object>(OnEliminarProductoEscalonado);
            NuevoTramoCommand = new RelayCommand(OnNuevoTramo, () => OfertaEscalonadaSeleccionada != null);
            EliminarTramoCommand = new RelayCommand<object>(OnEliminarTramo);

            NuevaCampanaCommand = new RelayCommand(OnNuevaCampana);
            GuardarCampanaCommand = new RelayCommand<object>(async (o) => await OnGuardarCampana(o as CampanaWrapper));
            EliminarCampanaCommand = new RelayCommand<object>(async (o) => await OnEliminarCampana(o as CampanaWrapper));
            CerrarCampanaCommand = new RelayCommand(async () => await OnCerrarCampana(), () => CampanaSeleccionada != null);
            BorrarCampanaCommand = new RelayCommand(async () => await OnBorrarCampana(), () => CampanaSeleccionada != null);
            QuitarFiltroCampanaCommand = new RelayCommand(() => CampanaSeleccionada = null, () => CampanaSeleccionada != null);
            NuevaOfertaProductoCommand = new RelayCommand(OnNuevaOfertaProducto);
            GuardarOfertaProductoCommand = new RelayCommand<object>(async (o) => await OnGuardarOfertaProducto(o as OfertaProductoWrapper));
            EliminarOfertaProductoCommand = new RelayCommand<object>(async (o) => await OnEliminarOfertaProducto(o as OfertaProductoWrapper));

            // «Para quién» y «En la web» (16/12/26): filtro y «Para las seleccionadas» en las dos rejillas N+M.
            PublicoProducto = new ControlesPublicoRejilla();
            PublicoProducto.FiltroCambiado += AplicarFiltroOfertasProducto;
            PublicoFamilia = new ControlesPublicoRejilla();
            PublicoFamilia.FiltroCambiado += AplicarFiltroOfertasFamilia;
            AplicarPublicoProductoCommand = new RelayCommand<object>(async (o) => await AplicarPublicoEnBloque(
                Filas<OfertaProductoWrapper>(o), PublicoProducto, GuardarOfertaProductoEnServidor, AplicarFiltroOfertasProducto));
            AplicarPublicoFamiliaCommand = new RelayCommand<object>(async (o) => await AplicarPublicoEnBloque(
                Filas<OfertaPermitidaFamiliaWrapper>(o), PublicoFamilia, GuardarOfertaFamiliaEnServidor, AplicarFiltroOfertasFamilia));

            NuevoDetalleCommand = new RelayCommand(OnNuevoDetalle, () => OfertaCombinadaSeleccionada != null);
            NuevoDetalleAlternativoCommand = new RelayCommand(OnNuevoDetalleAlternativo, () => DetalleSeleccionado != null);
            EliminarDetalleCommand = new RelayCommand<object>(OnEliminarDetalle);

            // Nesto#459: la ventana ya tiene de todo (combinadas, por familia, escalonadas,
            // campanas y ofertas de producto): el nombre historico se quedaba corto.
            Titulo = "Ofertas y descuentos";
            Empresa = Constantes.Empresas.EMPRESA_DEFECTO;
            _soloActivas = true;

            _ = CargarDatosIniciales();
        }

        private async Task CargarDatosIniciales()
        {
            await ConsultarPermisoAcumulable();
            await OnCargar(mostrarConfirmacion: false);
            await CargarSubgrupos();
        }

        // NestoAPI#289: subgrupos para el combo de las filas de filtro. La primera opción (en
        // blanco) deja la fila sin filtro de subgrupo; si la carga falla, el combo queda solo
        // con esa opción y la pantalla sigue siendo usable.
        private async Task CargarSubgrupos()
        {
            var opcionEnBlanco = new SubgrupoComboModel { Grupo = string.Empty, Subgrupo = string.Empty, Nombre = "(sin subgrupo)" };
            try
            {
                List<SubgrupoComboModel> subgrupos = await _service.GetSubgrupos() ?? new List<SubgrupoComboModel>();
                subgrupos.Insert(0, opcionEnBlanco);
                Subgrupos = subgrupos;
            }
            catch
            {
                Subgrupos = new List<SubgrupoComboModel> { opcionEnBlanco };
            }
        }

        #region Propiedades

        private string _empresa;
        public string Empresa
        {
            get => _empresa;
            set => SetProperty(ref _empresa, value);
        }

        private bool _estaCargando;
        public bool EstaCargando
        {
            get => _estaCargando;
            set => SetProperty(ref _estaCargando, value);
        }

        // NestoAPI#289: items del combo de subgrupos (compartido por todas las filas del grid).
        private List<SubgrupoComboModel> _subgrupos;
        public List<SubgrupoComboModel> Subgrupos
        {
            get => _subgrupos;
            set => SetProperty(ref _subgrupos, value);
        }

        // «Solo activas» manda en TODAS las pestañas, también en «Campañas» y «Ofertas de Producto»
        // (Carlos 03/12/26: la desmarcó para consultar el Black Friday ya caducado y no salía,
        // porque esas dos pestañas tenían su propia casilla «Ver también las caducadas»). Ahora es
        // la única casilla: marcada, solo lo vigente hoy; desmarcada, todo (caducado y futuro, en gris).
        private bool _soloActivas;
        public bool SoloActivas
        {
            get => _soloActivas;
            set
            {
                if (SetProperty(ref _soloActivas, value))
                {
                    OnPropertyChanged(nameof(TextoDelFiltro));
                    _ = OnCargar(mostrarConfirmacion: true);
                }
            }
        }

        // Ofertas Combinadas (tab 1)
        private ObservableCollection<OfertaCombinadaWrapper> _ofertasCombinadas;
        public ObservableCollection<OfertaCombinadaWrapper> OfertasCombinadas
        {
            get => _ofertasCombinadas;
            set { if (SetProperty(ref _ofertasCombinadas, value) && !string.IsNullOrWhiteSpace(FiltroOfertasCombinadas)) AplicarFiltro(value, FiltroOfertasCombinadas, CoincideOfertaCombinada); }
        }

        private OfertaCombinadaWrapper _ofertaCombinadaSeleccionada;
        public OfertaCombinadaWrapper OfertaCombinadaSeleccionada
        {
            get => _ofertaCombinadaSeleccionada;
            set
            {
                if (SetProperty(ref _ofertaCombinadaSeleccionada, value))
                {
                    ((IRelayCommand)NuevoDetalleCommand).NotifyCanExecuteChanged();
                    CargarDetalles();
                }
            }
        }

        private ObservableCollection<DetalleOfertaCombinadaWrapper> _detallesOfertaSeleccionada;
        public ObservableCollection<DetalleOfertaCombinadaWrapper> DetallesOfertaSeleccionada
        {
            get => _detallesOfertaSeleccionada;
            set => SetProperty(ref _detallesOfertaSeleccionada, value);
        }

        private DetalleOfertaCombinadaWrapper _detalleSeleccionado;
        public DetalleOfertaCombinadaWrapper DetalleSeleccionado
        {
            get => _detalleSeleccionado;
            set
            {
                if (SetProperty(ref _detalleSeleccionado, value))
                {
                    ((IRelayCommand)NuevoDetalleAlternativoCommand).NotifyCanExecuteChanged();
                }
            }
        }

        // Ofertas por Familia (tab 2)
        private ObservableCollection<OfertaPermitidaFamiliaWrapper> _ofertasFamilia;
        public ObservableCollection<OfertaPermitidaFamiliaWrapper> OfertasFamilia
        {
            get => _ofertasFamilia;
            set { if (SetProperty(ref _ofertasFamilia, value) && (!string.IsNullOrWhiteSpace(FiltroOfertasFamilia) || PublicoFamilia?.HayFiltro == true)) AplicarFiltroOfertasFamilia(); }
        }

        // Ofertas Escalonadas (tab 3)
        private ObservableCollection<OfertaEscalonadaWrapper> _ofertasEscalonadas;
        public ObservableCollection<OfertaEscalonadaWrapper> OfertasEscalonadas
        {
            get => _ofertasEscalonadas;
            set { if (SetProperty(ref _ofertasEscalonadas, value) && !string.IsNullOrWhiteSpace(FiltroOfertasEscalonadas)) AplicarFiltro(value, FiltroOfertasEscalonadas, CoincideOfertaEscalonada); }
        }

        private OfertaEscalonadaWrapper _ofertaEscalonadaSeleccionada;
        public OfertaEscalonadaWrapper OfertaEscalonadaSeleccionada
        {
            get => _ofertaEscalonadaSeleccionada;
            set
            {
                if (SetProperty(ref _ofertaEscalonadaSeleccionada, value))
                {
                    ((IRelayCommand)AnadirReferenciasCommand).NotifyCanExecuteChanged();
                    ((IRelayCommand)NuevoProductoEscalonadoCommand).NotifyCanExecuteChanged();
                    ((IRelayCommand)NuevoTramoCommand).NotifyCanExecuteChanged();
                }
            }
        }

        // Campañas (tab 4, NestoAPI#423)
        private ObservableCollection<CampanaWrapper> _campanas;
        public ObservableCollection<CampanaWrapper> Campanas
        {
            get => _campanas;
            set { if (SetProperty(ref _campanas, value) && !string.IsNullOrWhiteSpace(FiltroCampanas)) AplicarFiltro(value, FiltroCampanas, CoincideCampana); }
        }

        // Los nombres de campana que existen, con sus recuentos. Llena el desplegable y, sobre
        // todo, ensena los numeros ANTES de operar en bloque.
        private ObservableCollection<ResumenCampanaModel> _resumenCampanas;
        public ObservableCollection<ResumenCampanaModel> ResumenCampanas
        {
            get => _resumenCampanas;
            set => SetProperty(ref _resumenCampanas, value);
        }

        private ResumenCampanaModel _campanaSeleccionada;
        public ResumenCampanaModel CampanaSeleccionada
        {
            get => _campanaSeleccionada;
            set
            {
                if (SetProperty(ref _campanaSeleccionada, value))
                {
                    // La rejilla tiene que ENSENAR lo que la operacion en bloque va a tocar. Sin
                    // esto, el boton de "Borrar campana" queda al lado de una lista con TODAS las
                    // filas, y da la impresion de que se las va a llevar todas por delante.
                    AplicarFiltroDeCampana();
                    ((IRelayCommand)CerrarCampanaCommand).NotifyCanExecuteChanged();
                    ((IRelayCommand)BorrarCampanaCommand).NotifyCanExecuteChanged();
                    ((IRelayCommand)QuitarFiltroCampanaCommand).NotifyCanExecuteChanged();
                    OnPropertyChanged(nameof(HayFiltroDeCampana));
                    OnPropertyChanged(nameof(TextoDelFiltro));
                }
            }
        }

        // Ofertas "6+2" de producto (pestana nueva)
        private ObservableCollection<OfertaProductoWrapper> _ofertasProducto;
        public ObservableCollection<OfertaProductoWrapper> OfertasProducto
        {
            get => _ofertasProducto;
            set { if (SetProperty(ref _ofertasProducto, value) && (!string.IsNullOrWhiteSpace(FiltroOfertasProducto) || PublicoProducto?.HayFiltro == true)) AplicarFiltroOfertasProducto(); }
        }

        #region Filtro de texto por pestana (peticion 01/09/26)

        // La ventana ya junta cientos de filas entre pestanas y va a crecer: un filtro de texto
        // por pestana, EN LOCAL (ICollectionView sobre la coleccion ya cargada, sin volver a la
        // API), que ignora mayusculas y acentos. Al recargar una coleccion, su setter reengancha
        // el filtro vigente: la vista por defecto es de la instancia y se pierde al sustituirla.

        private string _filtroOfertasCombinadas;
        public string FiltroOfertasCombinadas
        {
            get => _filtroOfertasCombinadas;
            set { if (SetProperty(ref _filtroOfertasCombinadas, value)) AplicarFiltro(OfertasCombinadas, value, CoincideOfertaCombinada); }
        }

        private string _filtroOfertasFamilia;
        public string FiltroOfertasFamilia
        {
            get => _filtroOfertasFamilia;
            set { if (SetProperty(ref _filtroOfertasFamilia, value)) AplicarFiltroOfertasFamilia(); }
        }

        private string _filtroOfertasEscalonadas;
        public string FiltroOfertasEscalonadas
        {
            get => _filtroOfertasEscalonadas;
            set { if (SetProperty(ref _filtroOfertasEscalonadas, value)) AplicarFiltro(OfertasEscalonadas, value, CoincideOfertaEscalonada); }
        }

        private string _filtroCampanas;
        public string FiltroCampanas
        {
            get => _filtroCampanas;
            set { if (SetProperty(ref _filtroCampanas, value)) AplicarFiltro(Campanas, value, CoincideCampana); }
        }

        private string _filtroOfertasProducto;
        public string FiltroOfertasProducto
        {
            get => _filtroOfertasProducto;
            set { if (SetProperty(ref _filtroOfertasProducto, value)) AplicarFiltroOfertasProducto(); }
        }

        internal static bool CoincideOfertaCombinada(OfertaCombinadaWrapper oferta, string filtro) =>
            Contiene(oferta.Nombre, filtro);

        internal static bool CoincideOfertaFamilia(OfertaPermitidaFamiliaWrapper oferta, string filtro) =>
            Contiene(oferta.Familia, filtro) || Contiene(oferta.FamiliaDescripcion, filtro) || Contiene(oferta.FiltroProducto, filtro)
            || Contiene(oferta.SubGrupo, filtro);

        internal static bool CoincideOfertaEscalonada(OfertaEscalonadaWrapper oferta, string filtro) =>
            Contiene(oferta.Nombre, filtro);

        internal static bool CoincideCampana(CampanaWrapper campana, string filtro) =>
            Contiene(campana.Campana, filtro) || Contiene(campana.Producto, filtro)
            || Contiene(campana.Familia, filtro) || Contiene(campana.Grupo, filtro);

        internal static bool CoincideOfertaProducto(OfertaProductoWrapper oferta, string filtro) =>
            Contiene(oferta.Producto, filtro) || Contiene(oferta.ProductoNombre, filtro) || Contiene(oferta.FiltroProducto, filtro);

        private static bool Contiene(string texto, string filtro) =>
            !string.IsNullOrEmpty(texto) &&
            CultureInfo.InvariantCulture.CompareInfo.IndexOf(texto, filtro, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        // OJO: GetDefaultView CREA la vista si no existe, y la vista es afin al hilo que la
        // crea. Por eso los setters de las colecciones solo llaman aqui cuando HAY filtro: crear
        // la vista en balde ataria la coleccion a un hilo (y en tests sin Dispatcher, cualquier
        // recarga posterior desde otro hilo revienta con NotSupportedException).
        internal static void AplicarFiltro<T>(ObservableCollection<T> coleccion, string filtro, Func<T, string, bool> coincide)
        {
            AplicarFiltro(coleccion, filtro, coincide, null);
        }

        /// <summary>
        /// El filtro de texto y, si lo hay, otro más (el de «Para quién» y «En la web» de las rejillas N+M), a la vez.
        /// </summary>
        internal static void AplicarFiltro<T>(ObservableCollection<T> coleccion, string filtro, Func<T, string, bool> coincide, Func<T, bool> otroFiltro)
        {
            if (coleccion == null)
            {
                return;
            }
            ICollectionView vista = CollectionViewSource.GetDefaultView(coleccion);
            if (vista == null)
            {
                return;
            }
            string texto = filtro?.Trim();
            bool hayTexto = !string.IsNullOrEmpty(texto);
            if (!hayTexto && otroFiltro == null)
            {
                vista.Filter = null;
                return;
            }
            vista.Filter = o => o is T fila && (!hayTexto || coincide(fila, texto)) && (otroFiltro == null || otroFiltro(fila));
        }

        internal void AplicarFiltroOfertasProducto() =>
            AplicarFiltro(OfertasProducto, FiltroOfertasProducto, CoincideOfertaProducto,
                PublicoProducto?.HayFiltro == true ? (Func<OfertaProductoWrapper, bool>)(f => PublicoProducto.Coincide(f.Publico)) : null);

        internal void AplicarFiltroOfertasFamilia() =>
            AplicarFiltro(OfertasFamilia, FiltroOfertasFamilia, CoincideOfertaFamilia,
                PublicoFamilia?.HayFiltro == true ? (Func<OfertaPermitidaFamiliaWrapper, bool>)(f => PublicoFamilia.Coincide(f.Publico)) : null);

        #endregion

        /// <summary>
        /// Todas las filas tal como llegaron del servidor. `Campanas` es lo que se ve, que puede
        /// ser un subconjunto si hay filtro; esta es la lista de la que se parte para filtrar sin
        /// tener que volver a pedirlas.
        /// </summary>
        private readonly List<CampanaWrapper> _todasLasCampanas = new List<CampanaWrapper>();

        public bool HayFiltroDeCampana => CampanaSeleccionada != null;

        /// <summary>Lo que se ensena junto al boton de quitar el filtro, para que se vea que la
        /// rejilla NO esta mostrando todo.</summary>
        public string TextoDelFiltro => CampanaSeleccionada == null
            ? string.Empty
            : $"Viendo solo la campaña '{CampanaSeleccionada.Campana}'" + AvisoFilasNoVigentesOcultas(CampanaSeleccionada, SoloActivas);

        /// <summary>
        /// Con «Solo activas» marcada, las filas de la campaña que no están vigentes hoy no se ven
        /// (una campaña caducada sale vacía): se dice cuántas y cómo verlas. Las operaciones en
        /// bloque (cerrar, borrar) van por nombre en la API y alcanzan a TODAS sus filas, se vean o no.
        /// </summary>
        internal static string AvisoFilasNoVigentesOcultas(ResumenCampanaModel campana, bool soloActivas)
        {
            if (campana == null || !soloActivas) return string.Empty;
            int ocultas = campana.Filas - campana.Vigentes;
            if (ocultas <= 0) return string.Empty;
            return ocultas == 1
                ? " (1 fila no vigente hoy no se ve: desmarque «Solo activas» para verla)"
                : $" ({ocultas} filas no vigentes hoy no se ven: desmarque «Solo activas» para verlas)";
        }

        // Por defecto se ven TODOS los descuentos de tarifa, no solo los que llevan fechas o
        // audiencia. Los que hay que mantener hoy (las rebajas metidas antes de que existieran las
        // campanas) no llevan ni lo uno ni lo otro: esconderlos obligaria a seguir borrandolos por
        // SQL, que es justo lo que esta pantalla viene a evitar.
        private bool _soloCampanas;
        public bool SoloCampanas
        {
            get => _soloCampanas;
            set
            {
                if (SetProperty(ref _soloCampanas, value))
                {
                    _ = OnCargarCampanas();
                }
            }
        }


        /// <summary>
        /// NestoAPI#423: a quien se le publica el descuento en la tienda. El 3 ("solo publico") NO
        /// esta y no es un olvido: lo prohibe CK_DescuentosProducto_Audiencia, porque el motor de
        /// precios no mira la audiencia y le descontaria igual al profesional en el pedido — la
        /// tienda diria una cosa y Nesto cobraria otra.
        /// </summary>
        public List<AudienciaCampanaOpcion> AudienciasCampana { get; } = new List<AudienciaCampanaOpcion>
        {
            new AudienciaCampanaOpcion { Valor = 0, Texto = "No va a la web" },
            new AudienciaCampanaOpcion { Valor = 1, Texto = TextosPublicoOferta.SOLO_PROFESIONALES },
            new AudienciaCampanaOpcion { Valor = 2, Texto = TextosPublicoOferta.PROFESIONALES_Y_PUBLICO }
        };

        /// <summary>
        /// «Para quién» de una oferta N+M (16/12/26). Los valores 1 y 2 significan lo mismo que en la audiencia de las
        /// campañas y llevan sus mismos textos; el 0 aquí es «sin elegir» (vale para todos), no «no va a la web»: la web
        /// es la casilla aparte.
        /// </summary>
        public List<AudienciaCampanaOpcion> DestinatariosOferta { get; } = new List<AudienciaCampanaOpcion>
        {
            new AudienciaCampanaOpcion { Valor = PublicoOferta.SIN_ELEGIR, Texto = TextosPublicoOferta.SIN_ELEGIR },
            new AudienciaCampanaOpcion { Valor = PublicoOferta.SOLO_PROFESIONALES, Texto = TextosPublicoOferta.SOLO_PROFESIONALES },
            new AudienciaCampanaOpcion { Valor = PublicoOferta.PROFESIONALES_Y_PUBLICO, Texto = TextosPublicoOferta.PROFESIONALES_Y_PUBLICO }
        };

        public ControlesPublicoRejilla PublicoProducto { get; }
        public ControlesPublicoRejilla PublicoFamilia { get; }
        public List<OpcionPublicoOferta> OpcionesFiltroDestinatarios => ControlesPublicoRejilla.OpcionesFiltroDestinatarios;
        public List<OpcionPublicoOferta> OpcionesFiltroEnLaWeb => ControlesPublicoRejilla.OpcionesFiltroEnLaWeb;
        public List<OpcionPublicoOferta> OpcionesBloqueDestinatarios => ControlesPublicoRejilla.OpcionesBloqueDestinatarios;
        public List<OpcionPublicoOferta> OpcionesBloqueEnLaWeb => ControlesPublicoRejilla.OpcionesBloqueEnLaWeb;

        private bool _apiConDestinatarios;
        /// <summary>
        /// Si la API conectada admite «Para quién» y «En la web»: lo dice el GET (la API nueva siempre manda «En la web»).
        /// Sin ellos, las columnas, el filtro y «Para las seleccionadas» quedan desactivados y no se manda nada.
        /// </summary>
        public bool ApiConDestinatarios
        {
            get => _apiConDestinatarios;
            private set => SetProperty(ref _apiConDestinatarios, value);
        }

        private void ActualizarApiConDestinatarios()
        {
            ApiConDestinatarios = OfertasProducto.Any(o => o.Publico.Disponible) || OfertasFamilia.Any(o => o.Publico.Disponible);
        }

        // Texto pegado con las referencias separadas por comas, espacios o saltos de línea.
        private string _referenciasTexto;
        public string ReferenciasTexto
        {
            get => _referenciasTexto;
            set => SetProperty(ref _referenciasTexto, value);
        }

        #endregion

        #region Comandos

        public ICommand CargarCommand { get; }
        public ICommand NuevaOfertaCombinadaCommand { get; }
        public ICommand GuardarOfertaCombinadaCommand { get; }
        public ICommand EliminarOfertaCombinadaCommand { get; }
        public ICommand NuevoDetalleCommand { get; }
        public ICommand NuevoDetalleAlternativoCommand { get; }
        public ICommand EliminarDetalleCommand { get; }

        public ICommand NuevaOfertaFamiliaCommand { get; }
        public ICommand GuardarOfertaFamiliaCommand { get; }
        public ICommand EliminarOfertaFamiliaCommand { get; }

        public ICommand NuevaOfertaEscalonadaCommand { get; }
        public ICommand GuardarOfertaEscalonadaCommand { get; }
        public ICommand EliminarOfertaEscalonadaCommand { get; }
        public ICommand AnadirReferenciasCommand { get; }
        public ICommand NuevoProductoEscalonadoCommand { get; }
        public ICommand EliminarProductoEscalonadoCommand { get; }
        public ICommand NuevoTramoCommand { get; }
        public ICommand EliminarTramoCommand { get; }

        public ICommand NuevaCampanaCommand { get; }
        public ICommand GuardarCampanaCommand { get; }
        public ICommand EliminarCampanaCommand { get; }
        public ICommand CerrarCampanaCommand { get; }
        public ICommand BorrarCampanaCommand { get; }
        public ICommand QuitarFiltroCampanaCommand { get; }

        public ICommand NuevaOfertaProductoCommand { get; }
        public ICommand GuardarOfertaProductoCommand { get; }
        public ICommand EliminarOfertaProductoCommand { get; }
        public ICommand AplicarPublicoProductoCommand { get; }
        public ICommand AplicarPublicoFamiliaCommand { get; }

        public event NuevaOfertaCombinadaCreadaHandler NuevaOfertaCombinadaCreada;
        public event NuevaOfertaFamiliaCreadaHandler NuevaOfertaFamiliaCreada;
        public event NuevaOfertaEscalonadaCreadaHandler NuevaOfertaEscalonadaCreada;
        public event NuevaCampanaCreadaHandler NuevaCampanaCreada;
        public event NuevaOfertaProductoCreadaHandler NuevaOfertaProductoCreada;

        #endregion

        #region Ofertas Combinadas

        private async Task OnCargar(bool mostrarConfirmacion = true)
        {
            if (mostrarConfirmacion && TieneCambiosSinGuardar())
            {
                var confirmacion = _dialogService.ShowConfirmationAnswer(
                    "Cambios sin guardar",
                    "Hay cambios sin guardar que se perderan. Desea continuar?");
                if (!confirmacion) return;
            }

            try
            {
                EstaCargando = true;
                OfertasCombinadas.Clear();
                OfertasFamilia.Clear();
                OfertasEscalonadas.Clear();
                Campanas.Clear();
                OfertasProducto.Clear();
                DetallesOfertaSeleccionada = null;
                OfertaEscalonadaSeleccionada = null;

                var ofertas = await _service.GetOfertasCombinadas(Empresa, SoloActivas);
                foreach (var item in ofertas.OrderByDescending(o => o.Id))
                {
                    OfertasCombinadas.Add(new OfertaCombinadaWrapper(item));
                }

                var ofertasFamilia = await _service.GetOfertasPermitidasFamilia(Empresa);
                foreach (var item in ofertasFamilia
                    .Where(o => !SoloActivas || EstaVigente(o.FechaDesde, o.FechaHasta, DateTime.Today))
                    .OrderBy(o => o.Familia).ThenBy(o => o.FiltroProducto))
                {
                    OfertasFamilia.Add(new OfertaPermitidaFamiliaWrapper(item));
                }

                var ofertasEscalonadas = await _service.GetOfertasEscalonadas(Empresa, SoloActivas);
                foreach (var item in (ofertasEscalonadas ?? new List<OfertaEscalonadaModel>()).OrderByDescending(o => o.Id))
                {
                    OfertasEscalonadas.Add(new OfertaEscalonadaWrapper(item));
                }

                await CargarCampanas();
                await CargarOfertasProducto();
                ActualizarApiConDestinatarios();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        internal const string ERROR_FECHAS_AL_REVES = "La fecha «Hasta» no puede ser anterior a la fecha «Desde».";
        internal const string AVISO_ACUMULABLE_SIN_FECHA_FIN =
            "Ha marcado la oferta como acumulable con precio especial y no tiene fecha «Hasta». " +
            "Lo normal es que sea una promoción puntual: sin fecha de fin seguirá vigente hasta que la quite.\n\n" +
            "¿Desea guardarla sin fecha de fin?";

        internal static bool FechasAlReves(DateTime? desde, DateTime? hasta) =>
            desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date;

        /// <summary>
        /// Sugerencia 643: la regla de «Solo activas» para las pestañas que se filtran aquí (por
        /// familia y de producto). La misma que la API: nulas = sin límite; inclusivas, por días.
        /// Se calcula con las fechas y no con el Vigente del servidor para no depender de él.
        /// </summary>
        internal static bool EstaVigente(DateTime? desde, DateTime? hasta, DateTime hoy)
        {
            return (desde == null || desde.Value.Date <= hoy.Date)
                && (hasta == null || hasta.Value.Date >= hoy.Date);
        }

        private bool TieneCambiosSinGuardar()
        {
            return OfertasCombinadas.Any(o => o.HaCambiado || o.Id == 0)
                || OfertasFamilia.Any(o => o.HaCambiado || o.NOrden == 0)
                || OfertasEscalonadas.Any(o => o.HaCambiado || o.Id == 0)
                || Campanas.Any(o => o.HaCambiado || o.Id == 0)
                || OfertasProducto.Any(o => o.HaCambiado || o.NOrden == 0);
        }

        private void OnNuevaOfertaCombinada()
        {
            var nuevo = new OfertaCombinadaWrapper();
            OfertasCombinadas.Add(nuevo);
            OfertaCombinadaSeleccionada = nuevo;
            NuevaOfertaCombinadaCreada?.Invoke(nuevo);
        }

        private void CargarDetalles()
        {
            if (OfertaCombinadaSeleccionada == null)
            {
                DetallesOfertaSeleccionada = null;
                return;
            }
            DetallesOfertaSeleccionada = OfertaCombinadaSeleccionada.Detalles;
        }

        private void OnNuevoDetalle()
        {
            if (OfertaCombinadaSeleccionada == null) return;

            var detalle = new DetalleOfertaCombinadaWrapper();
            OfertaCombinadaSeleccionada.Detalles.Add(detalle);
            OfertaCombinadaSeleccionada.HaCambiado = true;
        }

        // Añade una alternativa intercambiable a la línea seleccionada: una nueva línea en su
        // mismo grupo (heredando cantidad y precio). Si la seleccionada aún no tenía grupo, se le
        // asigna uno nuevo y pasa a ser la primera alternativa. Ej.: camiseta de regalo en
        // cualquier talla → cada talla es una alternativa del mismo grupo.
        private void OnNuevoDetalleAlternativo()
        {
            if (OfertaCombinadaSeleccionada == null || DetalleSeleccionado == null) return;

            // Los grupos de alternativas son solo de producto concreto (limitación de NestoAPI#282).
            if (DetalleSeleccionado.EsFiltro)
            {
                _dialogService.ShowError("Las líneas de filtro no pueden pertenecer a un grupo de alternativas.");
                return;
            }

            int grupo = DetalleSeleccionado.GrupoAlternativa ?? SiguienteGrupoAlternativa();
            DetalleSeleccionado.GrupoAlternativa = grupo;

            var alternativa = new DetalleOfertaCombinadaWrapper
            {
                Cantidad = DetalleSeleccionado.Cantidad,
                Precio = DetalleSeleccionado.Precio,
                GrupoAlternativa = grupo
            };
            OfertaCombinadaSeleccionada.Detalles.Add(alternativa);
            OfertaCombinadaSeleccionada.HaCambiado = true;
            DetalleSeleccionado = alternativa;
        }

        private int SiguienteGrupoAlternativa()
        {
            var gruposExistentes = OfertaCombinadaSeleccionada.Detalles
                .Where(d => d.GrupoAlternativa.HasValue)
                .Select(d => d.GrupoAlternativa.Value)
                .ToList();
            return gruposExistentes.Count == 0 ? 1 : gruposExistentes.Max() + 1;
        }

        private void OnEliminarDetalle(object parameter)
        {
            if (parameter is not DetalleOfertaCombinadaWrapper detalle) return;
            if (OfertaCombinadaSeleccionada == null) return;

            OfertaCombinadaSeleccionada.Detalles.Remove(detalle);
            OfertaCombinadaSeleccionada.HaCambiado = true;
        }

        private async Task OnGuardarOfertaCombinada(OfertaCombinadaWrapper oferta)
        {
            if (oferta == null) return;

            if (string.IsNullOrWhiteSpace(oferta.Nombre))
            {
                _dialogService.ShowError("Debe introducir un nombre para la oferta.");
                return;
            }

            if (oferta.Detalles.Count == 0)
            {
                _dialogService.ShowError("Una oferta combinada debe tener al menos un producto.");
                return;
            }

            // Se admiten ofertas de un solo producto (p. ej. 2ª unidad al 50 %): varias
            // líneas con precio, o una sola línea con el precio total en el importe mínimo.
            // Una sola línea sin importe mínimo no la podría autorizar el validador de precios,
            // SALVO con "Regalo menor importe" (NestoAPI#289/#290): el suelo dinámico la hace
            // autorizable — es la config natural del 2+1 por filtro de subgrupo.
            if (oferta.Detalles.Count == 1 && oferta.ImporteMinimo <= 0 && !oferta.RegalarMenorImporte)
            {
                _dialogService.ShowError("Una oferta combinada de una sola línea debe tener un importe mínimo mayor que cero.");
                return;
            }

            // NestoAPI#292: mismas reglas que el servidor para las unidades regaladas.
            if (oferta.UnidadesRegaladas > 1 && !oferta.RegalarMenorImporte)
            {
                _dialogService.ShowError("Para regalar más de una unidad, la oferta debe tener marcado 'Regalo menor imp.' (sin la regla, el regalo se expresa con líneas a precio 0).");
                return;
            }
            if (oferta.RegalarMenorImporte && oferta.UnidadesPorInstancia > 0 && oferta.UnidadesRegaladas >= oferta.UnidadesPorInstancia)
            {
                _dialogService.ShowError($"Las unidades regaladas ({oferta.UnidadesRegaladas}) deben ser menores que el total de unidades de la oferta ({oferta.UnidadesPorInstancia}): al menos una unidad debe cobrarse.");
                return;
            }

            // NestoAPI#282: cada línea es de producto concreto O de filtro (familia, prefijo del
            // nombre, grupo y/o subgrupo — NestoAPI#289), nunca ambas cosas ni ninguna. Mismas
            // reglas que valida el servidor.
            foreach (var d in oferta.Detalles)
            {
                bool tieneProducto = !string.IsNullOrWhiteSpace(d.Producto);
                bool tieneFiltro = !string.IsNullOrWhiteSpace(d.Familia) || !string.IsNullOrWhiteSpace(d.FiltroProducto)
                    || !string.IsNullOrWhiteSpace(d.Grupo) || !string.IsNullOrWhiteSpace(d.Subgrupo);
                if (!tieneProducto && !tieneFiltro)
                {
                    _dialogService.ShowError("Cada línea debe llevar un producto o un filtro (familia, principio del nombre y/o subgrupo).");
                    return;
                }
                if (tieneProducto && tieneFiltro)
                {
                    _dialogService.ShowError($"La línea del producto '{d.Producto.Trim()}' no puede llevar también familia o filtro: una línea es de producto concreto O de filtro.");
                    return;
                }
                if (!tieneProducto && d.GrupoAlternativa.HasValue)
                {
                    _dialogService.ShowError("Las líneas de filtro no pueden pertenecer a un grupo de alternativas.");
                    return;
                }
            }

            try
            {
                EstaCargando = true;

                var createModel = new OfertaCombinadaCreateModel
                {
                    Empresa = Empresa,
                    Nombre = oferta.Nombre,
                    ImporteMinimo = oferta.ImporteMinimo,
                    FechaDesde = oferta.FechaDesde,
                    FechaHasta = oferta.FechaHasta,
                    RegalarMenorImporte = oferta.RegalarMenorImporte,
                    UnidadesRegaladas = oferta.UnidadesRegaladas,
                    Detalles = oferta.Detalles.Select(d => new OfertaCombinadaDetalleCreateModel
                    {
                        Id = d.Id,
                        // Null (no cadena vacía) en las filas de filtro: el servidor distingue
                        // fila de producto y fila de filtro por Producto == null.
                        Producto = string.IsNullOrWhiteSpace(d.Producto) ? null : d.Producto.Trim(),
                        Familia = string.IsNullOrWhiteSpace(d.Familia) ? null : d.Familia.Trim(),
                        FiltroProducto = string.IsNullOrWhiteSpace(d.FiltroProducto) ? null : d.FiltroProducto.Trim(),
                        Grupo = string.IsNullOrWhiteSpace(d.Grupo) ? null : d.Grupo.Trim(),
                        Subgrupo = string.IsNullOrWhiteSpace(d.Subgrupo) ? null : d.Subgrupo.Trim(),
                        Cantidad = d.Cantidad,
                        Precio = d.Precio,
                        GrupoAlternativa = d.GrupoAlternativa,
                        PermitirCantidadMenor = d.PermitirCantidadMenor
                    }).ToList()
                };

                OfertaCombinadaModel resultado;
                bool esNueva = oferta.Id == 0;
                if (esNueva)
                {
                    resultado = await _service.CreateOfertaCombinada(createModel);
                }
                else
                {
                    resultado = await _service.UpdateOfertaCombinada(oferta.Id, createModel);
                }

                oferta.ActualizarDesdeServidor(resultado);
                CargarDetalles();
                await PreguntarSiInformarVendedores(TIPO_OFERTA_COMBINADA, resultado.Id, esNueva,
                    $"Oferta combinada '{resultado.Nombre}' {(esNueva ? "creada" : "actualizada")}.");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        // NestoAPI#233: claves del tipo de oferta en la API (y en la ruta del deeplink de NestoApp).
        internal const string TIPO_OFERTA_COMBINADA = "combinada";
        internal const string TIPO_OFERTA_FAMILIA = "familia";
        internal const string TIPO_OFERTA_ESCALONADA = "escalonada";
        internal const string PREGUNTA_INFORMAR_VENDEDORES = "¿Desea informar a los vendedores de la oferta que se acaba de autorizar?";

        /// <summary>
        /// NestoAPI#233 (Carlos, 29/09/26): guardar una oferta NO avisa a nadie. Tras un guardado correcto se
        /// pregunta si se quiere informar a los vendedores de NestoApp, y solo si se dice que sí se manda la push.
        /// Si el aviso falla, la oferta ya está guardada: se dice así para que nadie la vuelva a guardar.
        /// </summary>
        private async Task PreguntarSiInformarVendedores(string tipo, int id, bool esNueva, string mensajeGuardado)
        {
            EstaCargando = false;
            bool informar = _dialogService.ShowConfirmationAnswer("Informar a los vendedores",
                mensajeGuardado + Environment.NewLine + Environment.NewLine + PREGUNTA_INFORMAR_VENDEDORES);
            if (!informar)
            {
                return;
            }

            try
            {
                EstaCargando = true;
                ResultadoInformarVendedoresModel resultado = await _service.InformarVendedores(tipo, id, esNueva);
                _dialogService.ShowNotification(
                    $"Se ha informado a los vendedores ({resultado?.DispositivosNotificados ?? 0} dispositivos):{Environment.NewLine}{Environment.NewLine}{resultado?.Cuerpo}");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"La oferta se ha guardado, pero no se ha podido informar a los vendedores: {ex.Message}");
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task OnEliminarOfertaCombinada(OfertaCombinadaWrapper oferta)
        {
            if (oferta == null) return;

            if (oferta.Id == 0)
            {
                OfertasCombinadas.Remove(oferta);
                return;
            }

            var confirmacion = _dialogService.ShowConfirmationAnswer(
                "Eliminar oferta combinada",
                $"Se eliminara la oferta '{oferta.Nombre}' y todos sus productos. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                await _service.DeleteOfertaCombinada(oferta.Id);
                OfertasCombinadas.Remove(oferta);
                _dialogService.ShowNotification("Oferta combinada eliminada");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        #endregion

        #region Ofertas Escalonadas

        private void OnNuevaOfertaEscalonada()
        {
            var nuevo = new OfertaEscalonadaWrapper();
            OfertasEscalonadas.Add(nuevo);
            OfertaEscalonadaSeleccionada = nuevo;
            NuevaOfertaEscalonadaCreada?.Invoke(nuevo);
        }

        /// <summary>
        /// Convierte el texto pegado (separado por comas, puntos y coma, espacios, tabuladores o
        /// saltos de línea — lo típico de un Excel o un correo) en la lista de referencias, sin
        /// vacíos ni duplicados.
        /// </summary>
        public static List<string> ParsearReferencias(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return new List<string>();
            }
            return texto
                .Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(r => r.Trim())
                .Where(r => r.Length > 0)
                .Distinct()
                .ToList();
        }

        /// <summary>«Añadir referencias» de la oferta escalonada (público para los tests, Nesto#647).</summary>
        public async Task AnadirReferenciasAsync()
        {
            if (OfertaEscalonadaSeleccionada == null) return;

            var referencias = ParsearReferencias(ReferenciasTexto);
            if (referencias.Count == 0) return;

            var yaExistentes = OfertaEscalonadaSeleccionada.Productos
                .Select(p => p.Producto?.Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .ToHashSet();

            try
            {
                EstaCargando = true;
                foreach (var referencia in referencias.Where(r => !yaExistentes.Contains(r)))
                {
                    var wrapper = new OfertaEscalonadaProductoWrapper { Producto = referencia };
                    try
                    {
                        // Sin cliente/contacto devuelve el precio de tarifa, que es el precio base
                        // de la oferta (editable). Las referencias que no existan se marcan en rojo.
                        ControlesUsuario.Models.ProductoDTO producto;
                        try
                        {
                            producto = await _servicioProducto.BuscarProducto(Empresa, referencia, null, null, 1);
                        }
                        catch (CodigoBarrasDuplicadoException duplicado)
                        {
                            // Nesto#647: antes se tragaba y se añadía como «NO EXISTE». Se pregunta cuál es (el selector
                            // común); si se cancela, esa referencia no se añade.
                            string elegido = await ElectorProductoCodigoBarras.ElegirAsync(_dialogService, duplicado.Candidatos, referencia);
                            if (string.IsNullOrEmpty(elegido) || yaExistentes.Contains(elegido))
                            {
                                continue;
                            }
                            producto = await _servicioProducto.BuscarProducto(Empresa, elegido, null, null, 1);
                        }
                        if (producto != null)
                        {
                            wrapper.Producto = producto.Producto?.Trim() ?? referencia;
                            wrapper.ProductoNombre = producto.Nombre;
                            wrapper.PrecioBase = producto.Precio;
                        }
                        else
                        {
                            wrapper.NoEncontrado = true;
                            wrapper.ProductoNombre = "*** NO EXISTE ***";
                        }
                    }
                    catch
                    {
                        wrapper.NoEncontrado = true;
                        wrapper.ProductoNombre = "*** NO EXISTE ***";
                    }
                    OfertaEscalonadaSeleccionada.AnadirProducto(wrapper);
                }

                ReferenciasTexto = string.Empty;
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private void OnNuevoProductoEscalonado()
        {
            if (OfertaEscalonadaSeleccionada == null) return;
            OfertaEscalonadaSeleccionada.AnadirProducto(new OfertaEscalonadaProductoWrapper());
        }

        private void OnEliminarProductoEscalonado(object parameter)
        {
            if (parameter is not OfertaEscalonadaProductoWrapper producto) return;
            if (OfertaEscalonadaSeleccionada == null) return;

            OfertaEscalonadaSeleccionada.Productos.Remove(producto);
            OfertaEscalonadaSeleccionada.HaCambiado = true;
        }

        private void OnNuevoTramo()
        {
            if (OfertaEscalonadaSeleccionada == null) return;

            // Sugerimos continuar la escala: una unidad más que el último tramo.
            short siguienteCantidad = (short)(OfertaEscalonadaSeleccionada.Tramos
                .Select(t => (int)t.CantidadMinima)
                .DefaultIfEmpty(1)
                .Max() + 1);
            OfertaEscalonadaSeleccionada.AnadirTramo(new OfertaEscalonadaTramoWrapper { CantidadMinima = siguienteCantidad });
        }

        private void OnEliminarTramo(object parameter)
        {
            if (parameter is not OfertaEscalonadaTramoWrapper tramo) return;
            if (OfertaEscalonadaSeleccionada == null) return;

            OfertaEscalonadaSeleccionada.Tramos.Remove(tramo);
            OfertaEscalonadaSeleccionada.HaCambiado = true;
        }

        private async Task OnGuardarOfertaEscalonada(OfertaEscalonadaWrapper oferta)
        {
            if (oferta == null) return;

            if (string.IsNullOrWhiteSpace(oferta.Nombre))
            {
                _dialogService.ShowError("Debe introducir un nombre para la oferta.");
                return;
            }

            if (!oferta.Productos.Any(p => !string.IsNullOrWhiteSpace(p.Producto)))
            {
                _dialogService.ShowError("Una oferta escalonada debe tener al menos un producto.");
                return;
            }

            if (oferta.Tramos.Count == 0)
            {
                _dialogService.ShowError("Una oferta escalonada debe tener al menos un tramo (cantidad mínima y descuento).");
                return;
            }

            try
            {
                EstaCargando = true;

                var createModel = new OfertaEscalonadaCreateModel
                {
                    Empresa = Empresa,
                    Nombre = oferta.Nombre,
                    FechaDesde = oferta.FechaDesde,
                    FechaHasta = oferta.FechaHasta,
                    Productos = oferta.Productos
                        .Where(p => !string.IsNullOrWhiteSpace(p.Producto))
                        .Select(p => new OfertaEscalonadaProductoCreateModel
                        {
                            Id = p.Id,
                            Producto = p.Producto?.Trim(),
                            PrecioBase = p.PrecioBase
                        }).ToList(),
                    Tramos = oferta.Tramos.Select(t => new OfertaEscalonadaTramoCreateModel
                    {
                        Id = t.Id,
                        CantidadMinima = t.CantidadMinima,
                        Descuento = t.DescuentoPorcentaje / 100m
                    }).ToList()
                };

                OfertaEscalonadaModel resultado;
                bool esNueva = oferta.Id == 0;
                if (esNueva)
                {
                    resultado = await _service.CreateOfertaEscalonada(createModel);
                }
                else
                {
                    resultado = await _service.UpdateOfertaEscalonada(oferta.Id, createModel);
                }

                oferta.ActualizarDesdeServidor(resultado);
                await PreguntarSiInformarVendedores(TIPO_OFERTA_ESCALONADA, resultado.Id, esNueva,
                    $"Oferta escalonada '{resultado.Nombre}' {(esNueva ? "creada" : "actualizada")}.");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task OnEliminarOfertaEscalonada(OfertaEscalonadaWrapper oferta)
        {
            if (oferta == null) return;

            if (oferta.Id == 0)
            {
                OfertasEscalonadas.Remove(oferta);
                return;
            }

            var confirmacion = _dialogService.ShowConfirmationAnswer(
                "Eliminar oferta escalonada",
                $"Se eliminara la oferta '{oferta.Nombre}' con todos sus productos y tramos. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                await _service.DeleteOfertaEscalonada(oferta.Id);
                OfertasEscalonadas.Remove(oferta);
                _dialogService.ShowNotification("Oferta escalonada eliminada");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }


        /// <summary>
        /// Cerrar una campana entera: le pone fecha de fin y deja de aplicarse. Es la operacion
        /// PREFERIBLE al borrado —deja traza de que hubo campana, permite consultarla despues y se
        /// deshace quitando la fecha—, asi que es la que se ofrece primero.
        /// </summary>
        private async Task OnCerrarCampana()
        {
            ResumenCampanaModel campana = CampanaSeleccionada;
            if (campana == null) return;

            bool confirmacion = _dialogService.ShowConfirmationAnswer(
                "Cerrar campana",
                $"Se pondra fecha de fin a las {campana.Filas} filas de '{campana.Campana}', " +
                $"de las que {campana.FilasQueViajan} se anuncian en la tienda. " +
                "Dejaran de aplicarse en los pedidos y se retiraran de la web. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                ResultadoOperacionCampanaModel resultado = await _service.CerrarCampana(campana.Campana);
                _dialogService.ShowNotification(
                    $"Campana cerrada: {resultado.FilasAfectadas} filas, {resultado.ProductosEncolados} productos a republicar");
                await CargarCampanas();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        /// <summary>
        /// Borrar la campana entera. Es lo que el 31/08/2026 hubo que hacer con un DELETE por SQL
        /// sobre una ventana de cinco minutos del reloj. Se avisa de que no hay vuelta atras porque
        /// aqui NO la hay: las filas desaparecen.
        /// </summary>
        private async Task OnBorrarCampana()
        {
            ResumenCampanaModel campana = CampanaSeleccionada;
            if (campana == null) return;

            bool confirmacion = _dialogService.ShowConfirmationAnswer(
                "Borrar campana",
                $"Se BORRARAN las {campana.Filas} filas de '{campana.Campana}'. Esto no se puede deshacer. " +
                "Si solo quieres que deje de aplicarse, usa Cerrar campana, que si es reversible. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                ResultadoOperacionCampanaModel resultado = await _service.DeleteCampanaPorNombre(campana.Campana);
                _dialogService.ShowNotification(
                    $"Campana borrada: {resultado.FilasAfectadas} filas, {resultado.ProductosEncolados} productos a republicar");
                CampanaSeleccionada = null;
                await CargarCampanas();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        #endregion

        #region Ofertas de producto ("6+2")

        private bool _puedeMarcarAcumulable = true;
        /// <summary>
        /// NestoAPI#589 (02/12/26): la casilla «Acumulable con precio especial» solo la cambian Compras y Dirección.
        /// Se pregunta una vez al abrir la pantalla. Si la llamada falla o la API aún no tiene el endpoint (404),
        /// se queda en true, como antes; si aun así el usuario no tiene permiso, el 403 de la API se enseña al guardar.
        /// </summary>
        public bool PuedeMarcarAcumulable
        {
            get => _puedeMarcarAcumulable;
            private set
            {
                if (!SetProperty(ref _puedeMarcarAcumulable, value)) return;
                foreach (var oferta in OfertasProducto)
                {
                    oferta.UsuarioPuedeMarcarAcumulable = value;
                }
            }
        }

        internal async Task ConsultarPermisoAcumulable()
        {
            try
            {
                PuedeMarcarAcumulable = await _service.PuedeMarcarAcumulable();
            }
            catch
            {
                PuedeMarcarAcumulable = true;
            }
        }

        private async Task CargarOfertasProducto()
        {
            OfertasProducto.Clear();
            // «Solo activas» desmarcada pide también las caducadas a la API (las futuras las manda
            // siempre); marcada, aquí se quitan también las que aún no han empezado.
            var ofertas = await _service.GetOfertasProducto(incluirCaducadas: !SoloActivas);
            foreach (var item in (ofertas ?? new List<OfertaProductoModel>())
                .Where(o => !SoloActivas || EstaVigente(o.FechaDesde, o.FechaHasta, DateTime.Today)))
            {
                OfertasProducto.Add(new OfertaProductoWrapper(item) { UsuarioPuedeMarcarAcumulable = PuedeMarcarAcumulable });
            }
        }

        // 6+2 de salida: es con diferencia la oferta mas comun, y es la que pedia el correo que
        // origino esta pestana.
        private void OnNuevaOfertaProducto()
        {
            var nuevo = new OfertaProductoWrapper { CantidadConPrecio = 6, CantidadRegalo = 2, UsuarioPuedeMarcarAcumulable = PuedeMarcarAcumulable };
            nuevo.Publico.Nueva(ApiConDestinatarios);
            OfertasProducto.Add(nuevo);
            NuevaOfertaProductoCreada?.Invoke(nuevo);
        }

        /// <summary>
        /// Solo lo que se ve a simple vista: los solapes de fechas y que el producto exista los comprueba la API, que es
        /// la única que puede. null = nada que objetar.
        /// </summary>
        internal static string ErrorAntesDeGuardar(OfertaProductoWrapper oferta)
        {
            if (string.IsNullOrWhiteSpace(oferta.Producto)) return "Debe introducir el producto.";
            if (oferta.CantidadConPrecio < 1 || oferta.CantidadRegalo < 1) return "Las cantidades tienen que ser al menos 1.";
            if (FechasAlReves(oferta.FechaDesde, oferta.FechaHasta)) return ERROR_FECHAS_AL_REVES;
            return oferta.Publico.ErrorAntesDeGuardar();
        }

        /// <summary>El guardado de una oferta de producto, sin diálogos: lo usan «Guardar» y «Para las seleccionadas». Lanza si falla.</summary>
        private async Task<string> GuardarOfertaProductoEnServidor(OfertaProductoWrapper oferta)
        {
            string error = ErrorAntesDeGuardar(oferta);
            if (error != null) throw new InvalidOperationException(error);

            OfertaProductoModel aGuardar = oferta.AModelo();
            OfertaProductoModel resultado = oferta.NOrden == 0
                ? await _service.CreateOfertaProducto(aGuardar)
                : await _service.UpdateOfertaProducto(oferta.NOrden, aGuardar);

            oferta.ActualizarDesdeServidor(resultado);
            return resultado.Producto;
        }

        private async Task OnGuardarOfertaProducto(OfertaProductoWrapper oferta)
        {
            if (oferta == null) return;

            string error = ErrorAntesDeGuardar(oferta);
            if (error != null)
            {
                _dialogService.ShowError(error);
                return;
            }
            // Nesto#506: lo acumulable con el precio especial suele ser una promo puntual; se recuerda
            // la fecha de fin, pero se puede guardar sin ella.
            if (oferta.AcumulaPrecioEspecial && oferta.FechaHasta == null &&
                !_dialogService.ShowConfirmationAnswer("Oferta acumulable sin fecha de fin", AVISO_ACUMULABLE_SIN_FECHA_FIN))
            {
                return;
            }

            try
            {
                EstaCargando = true;
                string producto = await GuardarOfertaProductoEnServidor(oferta);
                _dialogService.ShowNotification($"Oferta de {producto} guardada");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task OnEliminarOfertaProducto(OfertaProductoWrapper oferta)
        {
            if (oferta == null) return;

            if (oferta.NOrden == 0)
            {
                OfertasProducto.Remove(oferta);
                return;
            }

            bool confirmacion = _dialogService.ShowConfirmationAnswer(
                "Eliminar oferta",
                $"Se eliminara la oferta {oferta.Resumen} del producto {oferta.Producto}. " +
                "Los pedidos que la lleven dejaran de estar autorizados. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                await _service.DeleteOfertaProducto(oferta.NOrden);
                OfertasProducto.Remove(oferta);
                _dialogService.ShowNotification("Oferta eliminada");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        #endregion

        #region Ofertas por Familia

        private void OnNuevaOfertaFamilia()
        {
            var nuevo = new OfertaPermitidaFamiliaWrapper { CantidadConPrecio = 6, CantidadRegalo = 1 };
            nuevo.Publico.Nueva(ApiConDestinatarios);
            OfertasFamilia.Add(nuevo);
            NuevaOfertaFamiliaCreada?.Invoke(nuevo);
        }

        internal static string ErrorAntesDeGuardar(OfertaPermitidaFamiliaWrapper oferta)
        {
            if (string.IsNullOrWhiteSpace(oferta.Familia)) return "Debe introducir una familia.";
            if (FechasAlReves(oferta.FechaDesde, oferta.FechaHasta)) return ERROR_FECHAS_AL_REVES;
            return oferta.Publico.ErrorAntesDeGuardar();
        }

        /// <summary>El guardado de una oferta por familia, sin diálogos: lo usan «Guardar» y «Para las seleccionadas». Lanza si falla.</summary>
        private async Task<OfertaPermitidaFamiliaModel> GuardarOfertaFamiliaEnServidor(OfertaPermitidaFamiliaWrapper oferta)
        {
            string error = ErrorAntesDeGuardar(oferta);
            if (error != null) throw new InvalidOperationException(error);

            var createModel = oferta.CrearModeloGuardado(Empresa);
            OfertaPermitidaFamiliaModel resultado = oferta.NOrden == 0
                ? await _service.CreateOfertaPermitidaFamilia(createModel)
                : await _service.UpdateOfertaPermitidaFamilia(oferta.NOrden, createModel);

            oferta.ActualizarDesdeServidor(resultado);
            return resultado;
        }

        private async Task OnGuardarOfertaFamilia(OfertaPermitidaFamiliaWrapper oferta)
        {
            if (oferta == null) return;

            string error = ErrorAntesDeGuardar(oferta);
            if (error != null)
            {
                _dialogService.ShowError(error);
                return;
            }

            try
            {
                EstaCargando = true;

                bool esNueva = oferta.NOrden == 0;
                OfertaPermitidaFamiliaModel resultado = await GuardarOfertaFamiliaEnServidor(oferta);
                string mensajeGuardado = $"Oferta por familia '{resultado.Familia}' {(esNueva ? "creada" : "actualizada")}.";
                if (resultado.Denegar)
                {
                    // NestoAPI#564: una denegación no es una oferta que comunicar a los vendedores.
                    _dialogService.ShowNotification(mensajeGuardado);
                }
                else
                {
                    await PreguntarSiInformarVendedores(TIPO_OFERTA_FAMILIA, resultado.NOrden, esNueva, mensajeGuardado);
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task OnEliminarOfertaFamilia(OfertaPermitidaFamiliaWrapper oferta)
        {
            if (oferta == null) return;

            if (oferta.NOrden == 0)
            {
                OfertasFamilia.Remove(oferta);
                return;
            }

            var confirmacion = _dialogService.ShowConfirmationAnswer(
                "Eliminar oferta por familia",
                $"Se eliminara la oferta de familia '{oferta.Familia}'. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                await _service.DeleteOfertaPermitidaFamilia(oferta.NOrden);
                OfertasFamilia.Remove(oferta);
                _dialogService.ShowNotification("Oferta por familia eliminada");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        #endregion

        #region «Para quién» y «En la web» en bloque (16/12/26)

        internal const string ERROR_BLOQUE_SIN_FILAS =
            "Seleccione antes las ofertas en la rejilla: Ctrl o Mayús + clic, o «Seleccionar todas».";
        internal const string ERROR_BLOQUE_SIN_VALORES = "Elija qué poner: «Para quién», «En la web» o los dos.";

        internal static List<T> Filas<T>(object seleccion) =>
            (seleccion as System.Collections.IEnumerable)?.OfType<T>().ToList() ?? new List<T>();

        /// <summary>
        /// Pone el mismo «Para quién» y/o «En la web» a varias ofertas y las guarda una a una por el camino de siempre
        /// (su PUT), sin parar si una falla: al final se dice cuáles se han guardado, cuáles no y por qué. Las que no
        /// se pueden tocar (sin guardar, con otros cambios pendientes o denegaciones) se dejan como están y se dicen.
        /// Una que falla vuelve a lo que tenía.
        /// </summary>
        internal async Task AplicarPublicoEnBloque<T>(List<T> filas, ControlesPublicoRejilla controles, Func<T, Task> guardar, Action reaplicarFiltro)
            where T : IOfertaConPublico
        {
            if (!ApiConDestinatarios)
            {
                _dialogService.ShowError(TextosPublicoOferta.TOOLTIP_API_ANTERIOR);
                return;
            }
            if (filas == null || filas.Count == 0)
            {
                _dialogService.ShowError(ERROR_BLOQUE_SIN_FILAS);
                return;
            }
            int destinatarios = controles.BloqueDestinatarios;
            int enLaWeb = controles.BloqueEnLaWeb;
            if (destinatarios == OpcionPublicoOferta.NINGUNA && enLaWeb == OpcionPublicoOferta.NINGUNA)
            {
                _dialogService.ShowError(ERROR_BLOQUE_SIN_VALORES);
                return;
            }
            if (destinatarios == PublicoOferta.SIN_ELEGIR && enLaWeb == 1)
            {
                _dialogService.ShowError(TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS);
                return;
            }

            string queSePone = string.Join(" y ", new[]
            {
                destinatarios == OpcionPublicoOferta.NINGUNA ? null : $"«Para quién»: {PublicoOferta.Texto((byte)destinatarios)}",
                enLaWeb == OpcionPublicoOferta.NINGUNA ? null : $"«En la web»: {(enLaWeb == 1 ? "sí" : "no")}"
            }.Where(t => t != null));
            string cuantas = filas.Count == 1 ? "la oferta seleccionada" : $"las {filas.Count} ofertas seleccionadas";
            if (!_dialogService.ShowConfirmationAnswer("Para las seleccionadas",
                $"Se va a poner {queSePone} en {cuantas} y se guardará cada una. ¿Desea continuar?"))
            {
                return;
            }

            int guardadas = 0;
            int yaEstaban = 0;
            var omitidas = new List<string>();
            var fallos = new List<string>();
            try
            {
                EstaCargando = true;
                foreach (T fila in filas)
                {
                    if (fila.NOrden == 0)
                    {
                        omitidas.Add($"{fila.Descripcion}: aún no está guardada");
                        continue;
                    }
                    if (fila.HaCambiado)
                    {
                        omitidas.Add($"{fila.Descripcion}: tiene otros cambios sin guardar");
                        continue;
                    }
                    if (fila.Denegar)
                    {
                        omitidas.Add($"{fila.Descripcion}: es una denegación (vale para todos)");
                        continue;
                    }

                    var antes = fila.Publico.Instantanea();
                    if (destinatarios != OpcionPublicoOferta.NINGUNA)
                    {
                        fila.Publico.Destinatarios = (byte)destinatarios;
                    }
                    if (enLaWeb != OpcionPublicoOferta.NINGUNA)
                    {
                        fila.Publico.EnLaWeb = enLaWeb == 1;
                    }
                    if (enLaWeb == 1 && !fila.Publico.EnLaWeb)
                    {
                        fila.Publico.Restaurar(antes);
                        fila.HaCambiado = false;
                        fallos.Add($"{fila.Descripcion}: {TextosPublicoOferta.TOOLTIP_WEB_SIN_DESTINATARIOS}");
                        continue;
                    }
                    if (!fila.Publico.TieneCambios)
                    {
                        fila.HaCambiado = false;
                        yaEstaban++;
                        continue;
                    }

                    try
                    {
                        await guardar(fila);
                        guardadas++;
                    }
                    catch (Exception ex)
                    {
                        fila.Publico.Restaurar(antes);
                        fila.HaCambiado = false;
                        fallos.Add($"{fila.Descripcion}: {SinPrefijoError(ex.Message)}");
                    }
                }
            }
            finally
            {
                EstaCargando = false;
            }

            reaplicarFiltro?.Invoke();
            string resumen = ResumenBloque(guardadas, yaEstaban, omitidas, fallos);
            if (fallos.Count == 0 && omitidas.Count == 0)
            {
                _dialogService.ShowNotification("Para las seleccionadas", resumen);
            }
            else
            {
                _dialogService.ShowError(resumen);
            }
        }

        private static string SinPrefijoError(string mensaje) =>
            mensaje != null && mensaje.StartsWith("Error: ") ? mensaje.Substring("Error: ".Length) : mensaje;

        internal static string ResumenBloque(int guardadas, int yaEstaban, List<string> omitidas, List<string> fallos)
        {
            var texto = new System.Text.StringBuilder();
            texto.Append(guardadas == 1 ? "Se ha guardado 1 oferta." : $"Se han guardado {guardadas} ofertas.");
            if (yaEstaban > 0)
            {
                texto.Append(yaEstaban == 1 ? " 1 ya estaba así." : $" {yaEstaban} ya estaban así.");
            }
            if (fallos.Count > 0)
            {
                texto.Append(fallos.Count == 1 ? "\n\nNo se ha podido guardar 1:" : $"\n\nNo se han podido guardar {fallos.Count}:");
                foreach (string fallo in fallos) texto.Append("\n- ").Append(fallo);
            }
            if (omitidas.Count > 0)
            {
                texto.Append(omitidas.Count == 1 ? "\n\nSe ha dejado como estaba 1:" : $"\n\nSe han dejado como estaban {omitidas.Count}:");
                foreach (string omitida in omitidas) texto.Append("\n- ").Append(omitida);
            }
            return texto.ToString();
        }

        #endregion

        #region Campanas (NestoAPI#423)

        // Se recarga sola al cambiar «Solo campañas», sin tocar el resto de pestanas: es
        // una consulta distinta al servidor, no un filtro en memoria.
        private async Task OnCargarCampanas()
        {
            try
            {
                EstaCargando = true;
                await CargarCampanas();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task CargarCampanas()
        {
            ResumenCampanas.Clear();
            foreach (var resumen in await _service.GetNombresDeCampana() ?? new List<ResumenCampanaModel>())
            {
                ResumenCampanas.Add(resumen);
            }

            _todasLasCampanas.Clear();
            // La misma regla que «Ofertas de Producto»: la API manda siempre las futuras y, si se
            // le piden, las caducadas; con «Solo activas» marcada solo queda lo vigente hoy.
            var campanas = await _service.GetCampanas(incluirCaducadas: !SoloActivas, soloCampanas: SoloCampanas);
            foreach (var item in (campanas ?? new List<CampanaModel>())
                .Where(c => !SoloActivas || EstaVigente(c.FechaDesde, c.FechaHasta, DateTime.Today)))
            {
                _todasLasCampanas.Add(new CampanaWrapper(item));
            }

            // Si la campana que estaba filtrada ya no existe (se acaba de borrar), se quita el
            // filtro solo: dejarlo puesto ensenaria una rejilla vacia sin explicar por que.
            if (CampanaSeleccionada != null &&
                !ResumenCampanas.Any(r => string.Equals(r.Campana, CampanaSeleccionada.Campana, StringComparison.OrdinalIgnoreCase)))
            {
                CampanaSeleccionada = null;
            }

            AplicarFiltroDeCampana();
        }

        /// <summary>
        /// Deja en `Campanas` lo que el usuario tiene que ver: todo, o solo las filas de la
        /// campana elegida.
        /// </summary>
        private void AplicarFiltroDeCampana()
        {
            Campanas.Clear();

            IEnumerable<CampanaWrapper> aMostrar = CampanaSeleccionada == null
                ? _todasLasCampanas
                : _todasLasCampanas.Where(c => string.Equals(c.Campana, CampanaSeleccionada.Campana, StringComparison.OrdinalIgnoreCase));

            foreach (CampanaWrapper campana in aMostrar)
            {
                Campanas.Add(campana);
            }
        }

        private void OnNuevaCampana()
        {
            // Audiencia 2 (profesional y publico) y vigente desde hoy: es lo que se quiere el 99 %
            // de las veces, y lo que menos sorprende si alguien guarda sin mirar.
            var nuevo = new CampanaWrapper
            {
                AudienciaOferta = 2,
                FechaDesde = DateTime.Today
            };
            _todasLasCampanas.Add(nuevo);
            Campanas.Add(nuevo);
            NuevaCampanaCreada?.Invoke(nuevo);
        }

        private async Task OnGuardarCampana(CampanaWrapper campana)
        {
            if (campana == null) return;

            // Las validaciones de verdad estan en la API (es la unica que puede comprobar solapes
            // y niveles del motor de precios). Aqui solo se atajan las dos que se ven a simple
            // vista, para no gastar una llamada en decir lo obvio.
            bool tieneProducto = !string.IsNullOrWhiteSpace(campana.Producto);
            bool tieneFamilia = !string.IsNullOrWhiteSpace(campana.Familia);
            if (tieneProducto == tieneFamilia)
            {
                _dialogService.ShowError("La campana tiene que ser de un producto O de una familia, no de las dos cosas ni de ninguna.");
                return;
            }
            // NestoAPI#437: una fila puede llevar descuento, precio fijo o las dos cosas — pero
            // alguna de las dos, que una campana que no hace nada no es una campana.
            if (campana.DescuentoPorcentaje <= 0 && !(campana.PrecioFijo > 0))
            {
                _dialogService.ShowError("La campana tiene que llevar un descuento o un precio fijo mayor que cero.");
                return;
            }

            try
            {
                EstaCargando = true;

                var aGuardar = campana.AModelo();

                CampanaModel resultado = campana.Id == 0
                    ? await _service.CreateCampana(aGuardar)
                    : await _service.UpdateCampana(campana.Id, aGuardar);

                campana.ActualizarDesdeServidor(resultado);
                _dialogService.ShowNotification(campana.Id == 0
                    ? "Campana creada"
                    : "Campana guardada. Los productos se republicaran en los proximos minutos");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        private async Task OnEliminarCampana(CampanaWrapper campana)
        {
            if (campana == null) return;

            if (campana.Id == 0)
            {
                _ = _todasLasCampanas.Remove(campana);
                _ = Campanas.Remove(campana);
                return;
            }

            var confirmacion = _dialogService.ShowConfirmationAnswer(
                "Eliminar campana",
                $"Se eliminara la campana de '{campana.Ambito}'. Los productos volveran a su precio normal en la tienda. Continuar?");
            if (!confirmacion) return;

            try
            {
                EstaCargando = true;
                await _service.DeleteCampana(campana.Id);
                _ = _todasLasCampanas.Remove(campana);
                _ = Campanas.Remove(campana);
                _dialogService.ShowNotification("Campana eliminada. Los productos se republicaran en los proximos minutos");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaCargando = false;
            }
        }

        #endregion
    }

    #region Wrappers

    public class OfertaCombinadaWrapper : ObservableObject
    {
        private bool _rastreandoCambios = true;

        public OfertaCombinadaWrapper()
        {
            Detalles = new ObservableCollection<DetalleOfertaCombinadaWrapper>();
        }

        public OfertaCombinadaWrapper(OfertaCombinadaModel model)
        {
            _rastreandoCambios = false;
            Id = model.Id;
            Nombre = model.Nombre;
            ImporteMinimo = model.ImporteMinimo;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            RegalarMenorImporte = model.RegalarMenorImporte;
            UnidadesRegaladas = model.UnidadesRegaladas < 1 ? (short)1 : model.UnidadesRegaladas;
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
            Detalles = new ObservableCollection<DetalleOfertaCombinadaWrapper>(
                (model.Detalles ?? new List<OfertaCombinadaDetalleModel>())
                    .Select(d => new DetalleOfertaCombinadaWrapper(d)));
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        public void ActualizarDesdeServidor(OfertaCombinadaModel model)
        {
            _rastreandoCambios = false;
            Id = model.Id;
            Nombre = model.Nombre;
            ImporteMinimo = model.ImporteMinimo;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            RegalarMenorImporte = model.RegalarMenorImporte;
            UnidadesRegaladas = model.UnidadesRegaladas < 1 ? (short)1 : model.UnidadesRegaladas;
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
            Detalles = new ObservableCollection<DetalleOfertaCombinadaWrapper>(
                (model.Detalles ?? new List<OfertaCombinadaDetalleModel>())
                    .Select(d => new DetalleOfertaCombinadaWrapper(d)));
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        public int Id { get; set; }

        private string _nombre;
        public string Nombre
        {
            get => _nombre;
            set { if (SetProperty(ref _nombre, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private decimal _importeMinimo;
        public decimal ImporteMinimo
        {
            get => _importeMinimo;
            set { if (SetProperty(ref _importeMinimo, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaDesde;
        public DateTime? FechaDesde
        {
            get => _fechaDesde;
            set { if (SetProperty(ref _fechaDesde, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta
        {
            get => _fechaHasta;
            set { if (SetProperty(ref _fechaHasta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // NestoAPI#290: la unidad a base 0 debe ser la de menor tarifa del conjunto y las pagadas
        // cubrir su tarifa. Por defecto true en ofertas nuevas; desmarcar para promos que regalan
        // a propósito un artículo más caro que lo comprado (p. ej. la de Lisap con el aparato).
        private bool _regalarMenorImporte = true;
        public bool RegalarMenorImporte
        {
            get => _regalarMenorImporte;
            set
            {
                if (SetProperty(ref _regalarMenorImporte, value) && _rastreandoCambios) HaCambiado = true;
                OnPropertyChanged(nameof(ResumenOferta));
            }
        }

        // NestoAPI#292: el usuario piensa en "3+2" (3 cobradas + 2 regaladas). Regaladas se
        // persiste (UnidadesRegaladas); Cobradas se deriva del total de unidades por instancia
        // y, al editarla, ajusta sola la cantidad de la fila en la config natural (un grupo de
        // alternativas o una única fila). De cada oferta salen gratis las Regaladas unidades
        // MÁS BARATAS del conjunto y las cobradas van a su tarifa.
        private short _unidadesRegaladas = 1;
        public short UnidadesRegaladas
        {
            get => _unidadesRegaladas;
            set
            {
                short valor = value < 1 ? (short)1 : value;
                int cobradasAntes = UnidadesCobradas;
                if (SetProperty(ref _unidadesRegaladas, valor) && _rastreandoCambios) HaCambiado = true;
                // Al cambiar las regaladas se conservan las cobradas (3+1 → 3+2 pasa el total
                // de 4 a 5), que es como piensa el usuario.
                if (cobradasAntes > 0)
                {
                    UnidadesCobradas = cobradasAntes;
                }
                OnPropertyChanged(nameof(UnidadesCobradas));
                OnPropertyChanged(nameof(ResumenOferta));
            }
        }

        // Total de unidades por instancia: la cantidad de cada grupo de alternativas (una vez
        // por grupo, la cantidad es del grupo) más las cantidades de las filas sueltas.
        public int UnidadesPorInstancia => Detalles == null
            ? 0
            : Detalles.Where(d => d.GrupoAlternativa.HasValue)
                  .GroupBy(d => d.GrupoAlternativa.Value)
                  .Sum(g => (int)g.First().Cantidad)
              + Detalles.Where(d => !d.GrupoAlternativa.HasValue).Sum(d => (int)d.Cantidad);

        public int UnidadesCobradas
        {
            get => Math.Max(UnidadesPorInstancia - UnidadesRegaladas, 0);
            set
            {
                // Editable en la config natural (un único grupo de alternativas o una única
                // fila): la cantidad de la fila se pone sola a cobradas + regaladas. En configs
                // complejas, las cantidades se editan en las propias filas.
                if (value < 1 || Detalles == null)
                {
                    return;
                }
                short total = (short)(value + UnidadesRegaladas);
                var grupos = Detalles.Where(d => d.GrupoAlternativa.HasValue).GroupBy(d => d.GrupoAlternativa.Value).ToList();
                var sueltas = Detalles.Where(d => !d.GrupoAlternativa.HasValue).ToList();
                if (grupos.Count == 1 && sueltas.Count == 0)
                {
                    foreach (var d in grupos[0])
                    {
                        d.Cantidad = total;
                    }
                }
                else if (grupos.Count == 0 && sueltas.Count == 1)
                {
                    sueltas[0].Cantidad = total;
                }
                OnPropertyChanged(nameof(UnidadesCobradas));
                OnPropertyChanged(nameof(ResumenOferta));
            }
        }

        // Columna informativa "3+2" para leer la oferta de un vistazo.
        public string ResumenOferta => RegalarMenorImporte && UnidadesPorInstancia > 0
            ? $"{UnidadesCobradas}+{UnidadesRegaladas}"
            : string.Empty;

        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }

        private ObservableCollection<DetalleOfertaCombinadaWrapper> _detalles;
        public ObservableCollection<DetalleOfertaCombinadaWrapper> Detalles
        {
            get => _detalles;
            set
            {
                // Enganchamos cada detalle (y los que se añadan después) para que cualquier edición
                // de una línea marque la oferta como cambiada y aparezca el botón Guardar.
                if (_detalles != null)
                {
                    _detalles.CollectionChanged -= DetallesCollectionChanged;
                }
                SetProperty(ref _detalles, value);
                if (_detalles != null)
                {
                    foreach (var detalle in _detalles)
                    {
                        Vincular(detalle);
                    }
                    _detalles.CollectionChanged += DetallesCollectionChanged;
                }
            }
        }

        // Añadir o quitar líneas también es un cambio; y las líneas nuevas hay que engancharlas.
        private void DetallesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (DetalleOfertaCombinadaWrapper detalle in e.NewItems)
                {
                    Vincular(detalle);
                }
            }
            if (_rastreandoCambios)
            {
                HaCambiado = true;
            }
        }

        private void Vincular(DetalleOfertaCombinadaWrapper detalle)
        {
            detalle.AlCambiar = () =>
            {
                if (_rastreandoCambios) HaCambiado = true;
                // NestoAPI#292: editar cantidades en las filas también mueve el "3+2" de la cabecera.
                OnPropertyChanged(nameof(UnidadesCobradas));
                OnPropertyChanged(nameof(ResumenOferta));
            };
        }

        private bool _haCambiado;
        public bool HaCambiado
        {
            get => _haCambiado;
            set => SetProperty(ref _haCambiado, value);
        }
    }

    public class DetalleOfertaCombinadaWrapper : ObservableObject
    {
        public DetalleOfertaCombinadaWrapper() { }

        public DetalleOfertaCombinadaWrapper(OfertaCombinadaDetalleModel model)
        {
            Id = model.Id;
            Producto = model.Producto;
            ProductoNombre = model.ProductoNombre;
            Familia = model.Familia;
            FiltroProducto = model.FiltroProducto;
            Grupo = model.Grupo;
            Subgrupo = model.Subgrupo;
            Cantidad = model.Cantidad;
            Precio = model.Precio;
            GrupoAlternativa = model.GrupoAlternativa;
            PermitirCantidadMenor = model.PermitirCantidadMenor;
        }

        // La oferta engancha aquí para enterarse de cualquier edición del detalle y marcarse como
        // cambiada (mostrar el botón Guardar). Lo asigna OfertaCombinadaWrapper al vincular el detalle.
        internal Action AlCambiar { get; set; }

        public int Id { get; set; }

        private string _producto;
        public string Producto
        {
            get => _producto;
            set { if (SetProperty(ref _producto, value)) AlCambiar?.Invoke(); }
        }

        private string _productoNombre;
        public string ProductoNombre
        {
            get => _productoNombre;
            set
            {
                if (SetProperty(ref _productoNombre, value))
                {
                    OnPropertyChanged(nameof(texto));
                }
            }
        }

        public string texto
        {
            get => ProductoNombre;
            set => ProductoNombre = value;
        }

        // NestoAPI#282: fila de FILTRO. Con el producto vacío, la línea casa las líneas del pedido
        // por familia y/o prefijo del nombre, y la cantidad se cuenta agregada entre todas.
        private string _familia;
        public string Familia
        {
            get => _familia;
            set { if (SetProperty(ref _familia, value)) AlCambiar?.Invoke(); }
        }

        private string _filtroProducto;
        public string FiltroProducto
        {
            get => _filtroProducto;
            set { if (SetProperty(ref _filtroProducto, value)) AlCambiar?.Invoke(); }
        }

        // NestoAPI#289: el filtro también puede casar por Grupo/Subgrupo del producto (AND con
        // familia/prefijo). Se editan juntos desde el combo de subgrupos (GrupoSubgrupoClave).
        private string _grupo;
        public string Grupo
        {
            get => _grupo;
            set
            {
                if (SetProperty(ref _grupo, value))
                {
                    OnPropertyChanged(nameof(GrupoSubgrupoClave));
                    AlCambiar?.Invoke();
                }
            }
        }

        private string _subgrupo;
        public string Subgrupo
        {
            get => _subgrupo;
            set
            {
                if (SetProperty(ref _subgrupo, value))
                {
                    OnPropertyChanged(nameof(GrupoSubgrupoClave));
                    AlCambiar?.Invoke();
                }
            }
        }

        // SelectedValue del combo de subgrupos: "Grupo|Subgrupo" ("|" = opción en blanco).
        // El separador evita ambigüedad si el grupo tiene menos de 3 letras.
        public string GrupoSubgrupoClave
        {
            get => $"{Grupo?.Trim()}|{Subgrupo?.Trim()}";
            set
            {
                string[] partes = (value ?? "|").Split('|');
                Grupo = partes.Length > 0 && !string.IsNullOrWhiteSpace(partes[0]) ? partes[0].Trim() : null;
                Subgrupo = partes.Length > 1 && !string.IsNullOrWhiteSpace(partes[1]) ? partes[1].Trim() : null;
            }
        }

        public bool EsFiltro => string.IsNullOrWhiteSpace(Producto)
            && (!string.IsNullOrWhiteSpace(Familia) || !string.IsNullOrWhiteSpace(FiltroProducto)
                || !string.IsNullOrWhiteSpace(Grupo) || !string.IsNullOrWhiteSpace(Subgrupo));

        private short _cantidad;
        public short Cantidad
        {
            get => _cantidad;
            set { if (SetProperty(ref _cantidad, value)) AlCambiar?.Invoke(); }
        }

        private decimal _precio;
        public decimal Precio
        {
            get => _precio;
            set { if (SetProperty(ref _precio, value)) AlCambiar?.Invoke(); }
        }

        // Líneas con el mismo GrupoAlternativa son intercambiables ("elige 1"); null = obligatoria.
        private int? _grupoAlternativa;
        public int? GrupoAlternativa
        {
            get => _grupoAlternativa;
            set { if (SetProperty(ref _grupoAlternativa, value)) AlCambiar?.Invoke(); }
        }

        // Si true, Cantidad es un MÁXIMO: el pedido puede llevar de 0 a Cantidad (extra opcional).
        private bool _permitirCantidadMenor;
        public bool PermitirCantidadMenor
        {
            get => _permitirCantidadMenor;
            set { if (SetProperty(ref _permitirCantidadMenor, value)) AlCambiar?.Invoke(); }
        }
    }

    public class OfertaEscalonadaWrapper : ObservableObject
    {
        private bool _rastreandoCambios = true;

        public OfertaEscalonadaWrapper()
        {
            Productos = new ObservableCollection<OfertaEscalonadaProductoWrapper>();
            Tramos = new ObservableCollection<OfertaEscalonadaTramoWrapper>();
        }

        public OfertaEscalonadaWrapper(OfertaEscalonadaModel model)
        {
            CargarDesdeModelo(model);
        }

        public void ActualizarDesdeServidor(OfertaEscalonadaModel model)
        {
            CargarDesdeModelo(model);
        }

        private void CargarDesdeModelo(OfertaEscalonadaModel model)
        {
            _rastreandoCambios = false;
            Id = model.Id;
            Nombre = model.Nombre;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
            Productos = new ObservableCollection<OfertaEscalonadaProductoWrapper>(
                (model.Productos ?? new List<OfertaEscalonadaProductoModel>())
                    .Select(p => Vincular(new OfertaEscalonadaProductoWrapper(p))));
            Tramos = new ObservableCollection<OfertaEscalonadaTramoWrapper>(
                (model.Tramos ?? new List<OfertaEscalonadaTramoModel>())
                    .OrderBy(t => t.CantidadMinima)
                    .Select(t => Vincular(new OfertaEscalonadaTramoWrapper(t))));
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        // Las ediciones dentro de los grids hijos marcan la oferta como cambiada para que
        // aparezca el botón Guardar.
        private OfertaEscalonadaProductoWrapper Vincular(OfertaEscalonadaProductoWrapper producto)
        {
            producto.AlCambiar = () => { if (_rastreandoCambios) HaCambiado = true; };
            return producto;
        }

        private OfertaEscalonadaTramoWrapper Vincular(OfertaEscalonadaTramoWrapper tramo)
        {
            tramo.AlCambiar = () => { if (_rastreandoCambios) HaCambiado = true; };
            return tramo;
        }

        public void AnadirProducto(OfertaEscalonadaProductoWrapper producto)
        {
            Productos.Add(Vincular(producto));
            HaCambiado = true;
        }

        public void AnadirTramo(OfertaEscalonadaTramoWrapper tramo)
        {
            Tramos.Add(Vincular(tramo));
            HaCambiado = true;
        }

        public int Id { get; set; }

        private string _nombre;
        public string Nombre
        {
            get => _nombre;
            set { if (SetProperty(ref _nombre, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaDesde;
        public DateTime? FechaDesde
        {
            get => _fechaDesde;
            set { if (SetProperty(ref _fechaDesde, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta
        {
            get => _fechaHasta;
            set { if (SetProperty(ref _fechaHasta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // Con notificación (a diferencia del resto de wrappers): tras guardar, ActualizarDesdeServidor
        // rellena usuario y fecha en la fila recién creada y el grid debe refrescarlos sin recargar.
        private string _usuario;
        public string Usuario
        {
            get => _usuario;
            set => SetProperty(ref _usuario, value);
        }

        private DateTime _fechaModificacion;
        public DateTime FechaModificacion
        {
            get => _fechaModificacion;
            set => SetProperty(ref _fechaModificacion, value);
        }

        private ObservableCollection<OfertaEscalonadaProductoWrapper> _productos;
        public ObservableCollection<OfertaEscalonadaProductoWrapper> Productos
        {
            get => _productos;
            set => SetProperty(ref _productos, value);
        }

        private ObservableCollection<OfertaEscalonadaTramoWrapper> _tramos;
        public ObservableCollection<OfertaEscalonadaTramoWrapper> Tramos
        {
            get => _tramos;
            set => SetProperty(ref _tramos, value);
        }

        private bool _haCambiado;
        public bool HaCambiado
        {
            get => _haCambiado;
            set => SetProperty(ref _haCambiado, value);
        }
    }

    public class OfertaEscalonadaProductoWrapper : ObservableObject
    {
        public OfertaEscalonadaProductoWrapper() { }

        public OfertaEscalonadaProductoWrapper(OfertaEscalonadaProductoModel model)
        {
            Id = model.Id;
            Producto = model.Producto;
            ProductoNombre = model.ProductoNombre;
            PrecioBase = model.PrecioBase;
        }

        internal Action AlCambiar { get; set; }

        public int Id { get; set; }

        private string _producto;
        public string Producto
        {
            get => _producto;
            set
            {
                if (SetProperty(ref _producto, value))
                {
                    // Al corregir la referencia a mano se quita la marca de "no existe"; si sigue
                    // sin existir, el ProductoBehavior del grid lo vuelve a señalar al validar.
                    NoEncontrado = false;
                    AlCambiar?.Invoke();
                }
            }
        }

        private string _productoNombre;
        public string ProductoNombre
        {
            get => _productoNombre;
            set
            {
                if (SetProperty(ref _productoNombre, value))
                {
                    OnPropertyChanged(nameof(texto));
                }
            }
        }

        public string texto
        {
            get => ProductoNombre;
            set => ProductoNombre = value;
        }

        // Null = al guardar, el servidor precarga el PVP de ficha del producto.
        private decimal? _precioBase;
        public decimal? PrecioBase
        {
            get => _precioBase;
            set { if (SetProperty(ref _precioBase, value)) AlCambiar?.Invoke(); }
        }

        // La referencia pegada no existe en la empresa: se pinta en rojo para que el usuario la
        // corrija o la quite (si se guarda tal cual, el servidor la rechaza indicando cuál es).
        private bool _noEncontrado;
        public bool NoEncontrado
        {
            get => _noEncontrado;
            set => SetProperty(ref _noEncontrado, value);
        }
    }

    public class OfertaEscalonadaTramoWrapper : ObservableObject
    {
        public OfertaEscalonadaTramoWrapper() { }

        public OfertaEscalonadaTramoWrapper(OfertaEscalonadaTramoModel model)
        {
            Id = model.Id;
            CantidadMinima = model.CantidadMinima;
            DescuentoPorcentaje = model.Descuento * 100m;
        }

        internal Action AlCambiar { get; set; }

        public int Id { get; set; }

        private short _cantidadMinima;
        public short CantidadMinima
        {
            get => _cantidadMinima;
            set { if (SetProperty(ref _cantidadMinima, value)) AlCambiar?.Invoke(); }
        }

        // El usuario teclea el porcentaje (25 = 25 %); el API trabaja en tanto por uno.
        private decimal _descuentoPorcentaje;
        public decimal DescuentoPorcentaje
        {
            get => _descuentoPorcentaje;
            set { if (SetProperty(ref _descuentoPorcentaje, value)) AlCambiar?.Invoke(); }
        }
    }

    public class OfertaPermitidaFamiliaWrapper : ObservableObject, IOfertaConPublico
    {
        private bool _rastreandoCambios = true;

        public OfertaPermitidaFamiliaWrapper()
        {
            Publico.Cambiado += () => { if (_rastreandoCambios) HaCambiado = true; };
        }

        public OfertaPermitidaFamiliaWrapper(OfertaPermitidaFamiliaModel model) : this()
        {
            _rastreandoCambios = false;
            NOrden = model.NOrden;
            Familia = model.Familia;
            FamiliaDescripcion = model.FamiliaDescripcion;
            CantidadConPrecio = model.CantidadConPrecio;
            CantidadRegalo = model.CantidadRegalo;
            FiltroProducto = model.FiltroProducto;
            SubGrupo = model.SubGrupo;
            Denegar = model.Denegar;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            Vigente = model.Vigente;
            Publico.Cargar(model.Destinatarios, model.EnLaWeb, model.Denegar);
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        public void ActualizarDesdeServidor(OfertaPermitidaFamiliaModel model)
        {
            _rastreandoCambios = false;
            NOrden = model.NOrden;
            Familia = model.Familia;
            FamiliaDescripcion = model.FamiliaDescripcion;
            CantidadConPrecio = model.CantidadConPrecio;
            CantidadRegalo = model.CantidadRegalo;
            FiltroProducto = model.FiltroProducto;
            SubGrupo = model.SubGrupo;
            Denegar = model.Denegar;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            Vigente = model.Vigente;
            Publico.Cargar(model.Destinatarios, model.EnLaWeb, model.Denegar);
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        /// <summary>
        /// Lo que se manda a la API al guardar. NestoAPI#564: SubGrupo y Denegar viajan siempre; sin
        /// subgrupo se manda "" (no null), porque en el PUT null significa «conserva lo que haya».
        /// </summary>
        public OfertaPermitidaFamiliaCreateModel CrearModeloGuardado(string empresa)
        {
            return new OfertaPermitidaFamiliaCreateModel
            {
                Empresa = empresa,
                Familia = Familia?.Trim(),
                CantidadConPrecio = CantidadConPrecio,
                CantidadRegalo = CantidadRegalo,
                FiltroProducto = FiltroProducto,
                SubGrupo = SubGrupo?.Trim().ToUpperInvariant() ?? string.Empty,
                Denegar = Denegar,
                // Sugerencia 643: sin «Hasta» la oferta es permanente.
                FechaDesde = FechaDesde?.Date,
                FechaHasta = FechaHasta?.Date,
                ActualizarFechas = true,
                // Solo si el usuario los ha cambiado: null = no tocar (y no se mandan).
                Destinatarios = Publico.DestinatariosParaEnviar,
                EnLaWeb = Publico.EnLaWebParaEnviar
            };
        }

        public int NOrden { get; set; }

        private string _familia;
        public string Familia
        {
            get => _familia;
            set { if (SetProperty(ref _familia, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private string _familiaDescripcion;
        public string FamiliaDescripcion
        {
            get => _familiaDescripcion;
            set => SetProperty(ref _familiaDescripcion, value);
        }

        private short _cantidadConPrecio;
        public short CantidadConPrecio
        {
            get => _cantidadConPrecio;
            set { if (SetProperty(ref _cantidadConPrecio, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private short _cantidadRegalo;
        public short CantidadRegalo
        {
            get => _cantidadRegalo;
            set { if (SetProperty(ref _cantidadRegalo, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private string _filtroProducto;
        public string FiltroProducto
        {
            get => _filtroProducto;
            set { if (SetProperty(ref _filtroProducto, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // NestoAPI#564: la regla puede limitarse a un subgrupo de la familia (Genéricos + DES).
        private string _subGrupo;
        public string SubGrupo
        {
            get => _subGrupo;
            set { if (SetProperty(ref _subGrupo, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // NestoAPI#564: al revés que las demás, PROHÍBE el N+M en vez de permitirlo.
        private bool _denegar;
        public bool Denegar
        {
            get => _denegar;
            set
            {
                if (!SetProperty(ref _denegar, value)) return;
                if (_rastreandoCambios) HaCambiado = true;
                // Una denegación vale para todos: ni «Para quién» ni web.
                Publico.Denegar = value;
            }
        }

        /// <summary>«Para quién» y «En la web» (16/12/26): la misma regla que en las ofertas de producto.</summary>
        public PublicoOferta Publico { get; } = new PublicoOferta();

        public string Descripcion => $"familia {Familia?.Trim()}" +
            (string.IsNullOrWhiteSpace(SubGrupo) ? string.Empty : $"/{SubGrupo.Trim()}") +
            (string.IsNullOrWhiteSpace(FiltroProducto) ? string.Empty : $" «{FiltroProducto.Trim()}»") +
            $" {CantidadConPrecio}+{CantidadRegalo}";

        // Sugerencia 643: caducidad de la oferta. Sin «Hasta» = permanente.
        private DateTime? _fechaDesde;
        public DateTime? FechaDesde
        {
            get => _fechaDesde;
            set { if (SetProperty(ref _fechaDesde, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta
        {
            get => _fechaHasta;
            set { if (SetProperty(ref _fechaHasta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private bool _vigente = true;
        public bool Vigente
        {
            get => _vigente;
            set => SetProperty(ref _vigente, value);
        }

        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }

        private bool _haCambiado;
        public bool HaCambiado
        {
            get => _haCambiado;
            set => SetProperty(ref _haCambiado, value);
        }
    }

    /// <summary>
    /// NestoAPI#423: una campana en la rejilla. El usuario teclea PORCENTAJES (20 = 20 %) porque
    /// es como se habla de una campana; la tabla y la API trabajan en tanto por uno (0,20). La
    /// conversion vive aqui, en un solo sitio: meter un 20 en la columna equivocada seria un
    /// 2.000 % de descuento.
    /// </summary>
    public class CampanaWrapper : ObservableObject
    {
        private bool _rastreandoCambios = true;

        public CampanaWrapper() { }

        public CampanaWrapper(CampanaModel model)
        {
            _rastreandoCambios = false;
            Volcar(model);
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        public void ActualizarDesdeServidor(CampanaModel model)
        {
            _rastreandoCambios = false;
            Volcar(model);
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        private void Volcar(CampanaModel model)
        {
            Id = model.Id;
            Producto = model.Producto;
            Familia = model.Familia;
            Grupo = model.Grupo;
            SubGrupo = model.SubGrupo;
            DescuentoPorcentaje = model.Descuento * 100M;
            DescuentoPublicoPorcentaje = model.DescuentoPublico.HasValue
                ? model.DescuentoPublico.Value * 100M
                : (decimal?)null;
            PrecioFijo = model.PrecioFijo;
            AudienciaOferta = model.AudienciaOferta;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            Campana = model.Campana;
            Vigente = model.Vigente;
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
        }

        public CampanaModel AModelo()
        {
            return new CampanaModel
            {
                Id = Id,
                Producto = string.IsNullOrWhiteSpace(Producto) ? null : Producto.Trim(),
                Familia = string.IsNullOrWhiteSpace(Familia) ? null : Familia.Trim(),
                Grupo = string.IsNullOrWhiteSpace(Grupo) ? null : Grupo.Trim(),
                SubGrupo = string.IsNullOrWhiteSpace(SubGrupo) ? null : SubGrupo.Trim(),
                Descuento = DescuentoPorcentaje / 100M,
                DescuentoPublico = DescuentoPublicoPorcentaje.HasValue
                    ? DescuentoPublicoPorcentaje.Value / 100M
                    : (decimal?)null,
                PrecioFijo = PrecioFijo,
                AudienciaOferta = AudienciaOferta,
                FechaDesde = FechaDesde,
                FechaHasta = FechaHasta,
                Campana = string.IsNullOrWhiteSpace(Campana) ? null : Campana.Trim()
            };
        }

        public int Id { get; set; }

        /// <summary>A que se aplica, para los mensajes y para ordenar de un vistazo.</summary>
        public string Ambito => !string.IsNullOrWhiteSpace(Familia)
            ? (string.IsNullOrWhiteSpace(Grupo) ? Familia
                : string.IsNullOrWhiteSpace(SubGrupo) ? $"{Familia} / {Grupo}" : $"{Familia} / {Grupo}/{SubGrupo}")
            : Producto;

        // Nesto#470 (NestoAPI#467): la categoria (grupo + subgrupo) se elige en el mismo combo de
        // subgrupos que usan las lineas de filtro de las ofertas combinadas. La clave es
        // "Grupo|Subgrupo"; la opcion en blanco ("|") deja solo el grupo que hubiera tecleado.
        private string _subGrupo;
        public string SubGrupo
        {
            get => _subGrupo;
            set
            {
                if (SetProperty(ref _subGrupo, value) && _rastreandoCambios) HaCambiado = true;
                OnPropertyChanged(nameof(Ambito));
                OnPropertyChanged(nameof(GrupoSubgrupoClave));
            }
        }

        public string GrupoSubgrupoClave
        {
            get => string.IsNullOrWhiteSpace(SubGrupo) ? "|" : $"{Grupo?.Trim()}|{SubGrupo?.Trim()}";
            set
            {
                string[] partes = (value ?? "|").Split('|');
                string grupo = partes.Length > 0 && !string.IsNullOrWhiteSpace(partes[0]) ? partes[0].Trim() : null;
                string subGrupo = partes.Length > 1 && !string.IsNullOrWhiteSpace(partes[1]) ? partes[1].Trim() : null;
                if (subGrupo != null)
                {
                    Grupo = grupo; // el combo lleva los dos: el subgrupo solo tiene sentido con SU grupo
                }
                SubGrupo = subGrupo;
            }
        }

        private string _producto;
        public string Producto
        {
            get => _producto;
            set { if (SetProperty(ref _producto, value) && _rastreandoCambios) HaCambiado = true; OnPropertyChanged(nameof(Ambito)); }
        }

        private string _familia;
        public string Familia
        {
            get => _familia;
            set { if (SetProperty(ref _familia, value) && _rastreandoCambios) HaCambiado = true; OnPropertyChanged(nameof(Ambito)); }
        }

        private string _grupo;
        public string Grupo
        {
            get => _grupo;
            set { if (SetProperty(ref _grupo, value) && _rastreandoCambios) HaCambiado = true; OnPropertyChanged(nameof(Ambito)); OnPropertyChanged(nameof(GrupoSubgrupoClave)); }
        }

        // El usuario teclea 20 para un 20 %.
        private decimal _descuentoPorcentaje;
        public decimal DescuentoPorcentaje
        {
            get => _descuentoPorcentaje;
            set { if (SetProperty(ref _descuentoPorcentaje, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // Vacio = el publico se lleva el mismo porcentaje que el profesional.
        private decimal? _descuentoPublicoPorcentaje;
        public decimal? DescuentoPublicoPorcentaje
        {
            get => _descuentoPublicoPorcentaje;
            set { if (SetProperty(ref _descuentoPublicoPorcentaje, value) && _rastreandoCambios) HaCambiado = true; }
        }

        // NestoAPI#437: en euros, sin conversion (a diferencia de los descuentos). Vacio = sin
        // precio fijo. Solo filas de producto; el servidor rechaza familia/grupo con precio.
        private decimal? _precioFijo;
        public decimal? PrecioFijo
        {
            get => _precioFijo;
            set { if (SetProperty(ref _precioFijo, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private byte _audienciaOferta;
        public byte AudienciaOferta
        {
            get => _audienciaOferta;
            set { if (SetProperty(ref _audienciaOferta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaDesde;
        public DateTime? FechaDesde
        {
            get => _fechaDesde;
            set { if (SetProperty(ref _fechaDesde, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta
        {
            get => _fechaHasta;
            set { if (SetProperty(ref _fechaHasta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private string _campana;
        public string Campana
        {
            get => _campana;
            set { if (SetProperty(ref _campana, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private bool _vigente;
        public bool Vigente
        {
            get => _vigente;
            set => SetProperty(ref _vigente, value);
        }

        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }

        private bool _haCambiado;
        public bool HaCambiado
        {
            get => _haCambiado;
            set => SetProperty(ref _haCambiado, value);
        }
    }

    /// <summary>NestoAPI#423: una opcion del desplegable de audiencia de las campanas.</summary>
    public class AudienciaCampanaOpcion
    {
        public byte Valor { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>
    /// Una oferta "6+2" en la rejilla. A diferencia de las campanas, aqui no hay conversion de
    /// unidades: las cantidades son las que son.
    /// </summary>
    public class OfertaProductoWrapper : ObservableObject, IOfertaConPublico
    {
        private bool _rastreandoCambios = true;

        public OfertaProductoWrapper()
        {
            Publico.Cambiado += () => { if (_rastreandoCambios) HaCambiado = true; };
        }

        public OfertaProductoWrapper(OfertaProductoModel model) : this()
        {
            _rastreandoCambios = false;
            Volcar(model);
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        public void ActualizarDesdeServidor(OfertaProductoModel model)
        {
            _rastreandoCambios = false;
            Volcar(model);
            _rastreandoCambios = true;
            HaCambiado = false;
        }

        private void Volcar(OfertaProductoModel model)
        {
            NOrden = model.NOrden;
            Producto = model.Producto;
            ProductoNombre = model.ProductoNombre;
            CantidadConPrecio = model.CantidadConPrecio;
            CantidadRegalo = model.CantidadRegalo;
            Denegar = model.Denegar;
            AcumulaPrecioEspecial = model.AcumulaPrecioEspecial && !model.Denegar;
            Publico.Cargar(model.Destinatarios, model.EnLaWeb, model.Denegar);
            FiltroProducto = model.FiltroProducto;
            FechaDesde = model.FechaDesde;
            FechaHasta = model.FechaHasta;
            Vigente = model.Vigente;
            Usuario = model.Usuario;
            FechaModificacion = model.FechaModificacion;
        }

        public OfertaProductoModel AModelo()
        {
            return new OfertaProductoModel
            {
                NOrden = NOrden,
                Producto = Producto?.Trim(),
                CantidadConPrecio = CantidadConPrecio,
                CantidadRegalo = CantidadRegalo,
                Denegar = Denegar,
                AcumulaPrecioEspecial = AcumulaPrecioEspecial,
                // Solo si el usuario los ha cambiado: null = no tocar (y no se mandan).
                Destinatarios = Publico.DestinatariosParaEnviar,
                EnLaWeb = Publico.EnLaWebParaEnviar,
                FiltroProducto = string.IsNullOrWhiteSpace(FiltroProducto) ? null : FiltroProducto.Trim(),
                FechaDesde = FechaDesde,
                FechaHasta = FechaHasta
            };
        }

        public int NOrden { get; set; }

        /// <summary>Como se lee la oferta: "6+2".</summary>
        public string Resumen => $"{CantidadConPrecio}+{CantidadRegalo}";

        /// <summary>«Para quién» y «En la web» (16/12/26): la misma regla que en las ofertas por familia.</summary>
        public PublicoOferta Publico { get; } = new PublicoOferta();

        public string Descripcion => $"producto {Producto?.Trim()} {Resumen}";

        private string _producto;
        public string Producto
        {
            get => _producto;
            set { if (SetProperty(ref _producto, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private string _productoNombre;
        public string ProductoNombre
        {
            get => _productoNombre;
            set => SetProperty(ref _productoNombre, value);
        }

        private short _cantidadConPrecio;
        public short CantidadConPrecio
        {
            get => _cantidadConPrecio;
            set { if (SetProperty(ref _cantidadConPrecio, value) && _rastreandoCambios) HaCambiado = true; OnPropertyChanged(nameof(Resumen)); }
        }

        private short _cantidadRegalo;
        public short CantidadRegalo
        {
            get => _cantidadRegalo;
            set { if (SetProperty(ref _cantidadRegalo, value) && _rastreandoCambios) HaCambiado = true; OnPropertyChanged(nameof(Resumen)); }
        }

        private bool _denegar;
        public bool Denegar
        {
            get => _denegar;
            set
            {
                if (!SetProperty(ref _denegar, value)) return;
                if (_rastreandoCambios) HaCambiado = true;
                // Nesto#506: una oferta denegada no puede acumular con el precio especial (la API da 400).
                if (value) AcumulaPrecioEspecial = false;
                // Ni lleva «Para quién» ni va a la web.
                Publico.Denegar = value;
                OnPropertyChanged(nameof(PuedeAcumularPrecioEspecial));
            }
        }

        private bool _acumulaPrecioEspecial;
        /// <summary>
        /// Nesto#506: «Acumulable con precio especial». El N+M se admite aunque el producto vaya a su
        /// precio especial. Con <see cref="Denegar"/> marcado no se puede marcar.
        /// </summary>
        public bool AcumulaPrecioEspecial
        {
            get => _acumulaPrecioEspecial;
            set
            {
                if (value && Denegar) value = false;
                if (SetProperty(ref _acumulaPrecioEspecial, value) && _rastreandoCambios) HaCambiado = true;
            }
        }

        internal const string TOOLTIP_ACUMULABLE =
            "El N+M se admite aunque el producto vaya a su precio especial (lo normal es que exija el precio de ficha). " +
            "Suele ser una promoción puntual: póngale fecha «Hasta». No se puede marcar en una oferta denegada.";
        internal const string TOOLTIP_ACUMULABLE_SIN_PERMISO = "Solo Compras o Dirección pueden cambiarla.";

        private bool _usuarioPuedeMarcarAcumulable = true;
        /// <summary>
        /// NestoAPI#589 (02/12/26): solo Compras y Dirección cambian la casilla. Lo pone el ViewModel con lo que
        /// diga GET OfertasPermitidasProducto/PuedeMarcarAcumulable; por defecto true (API vieja o sin respuesta).
        /// Solo desactiva la casilla en la View: el valor que llega del servidor se enseña igual.
        /// </summary>
        public bool UsuarioPuedeMarcarAcumulable
        {
            get => _usuarioPuedeMarcarAcumulable;
            set
            {
                if (!SetProperty(ref _usuarioPuedeMarcarAcumulable, value)) return;
                OnPropertyChanged(nameof(PuedeAcumularPrecioEspecial));
                OnPropertyChanged(nameof(TooltipAcumulable));
            }
        }

        /// <summary>Para la View: la casilla se desactiva con «Denegar» marcado o si el usuario no tiene permiso.</summary>
        public bool PuedeAcumularPrecioEspecial => !Denegar && UsuarioPuedeMarcarAcumulable;

        public string TooltipAcumulable => UsuarioPuedeMarcarAcumulable ? TOOLTIP_ACUMULABLE : TOOLTIP_ACUMULABLE_SIN_PERMISO;

        private string _filtroProducto;
        public string FiltroProducto
        {
            get => _filtroProducto;
            set { if (SetProperty(ref _filtroProducto, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaDesde;
        public DateTime? FechaDesde
        {
            get => _fechaDesde;
            set { if (SetProperty(ref _fechaDesde, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta
        {
            get => _fechaHasta;
            set { if (SetProperty(ref _fechaHasta, value) && _rastreandoCambios) HaCambiado = true; }
        }

        private bool _vigente;
        public bool Vigente
        {
            get => _vigente;
            set => SetProperty(ref _vigente, value);
        }

        public string Usuario { get; set; }
        public DateTime FechaModificacion { get; set; }

        private bool _haCambiado;
        public bool HaCambiado
        {
            get => _haCambiado;
            set => SetProperty(ref _haCambiado, value);
        }
    }

    #endregion
}

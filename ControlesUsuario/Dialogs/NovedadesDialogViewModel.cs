using Nesto.Infrastructure.Contracts;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Nesto#372: muestra el changelog de novedades en lenguaje de usuario. El llamante carga las
    /// novedades (popup tras actualizar o menú Ayuda → Novedades) y las pasa por parámetro.
    /// Las novedades pueden abarcar VARIAS versiones (al actualizar saltándose versiones); para no
    /// mezclarlas, se agrupan por versión y se muestra SOLO una a la vez, empezando por la más nueva,
    /// con navegación anterior/siguiente entre versiones.
    /// Nesto#487 (NestoAPI#526/#527): por delante de la versión más nueva está la página «Sugerencias
    /// pendientes» (las pide la propia ventana al llegar a ella), con el botón para sugerir una
    /// característica nueva; y un buscador que salta a la versión (o a Sugerencias) de lo encontrado.
    /// </summary>
    public class NovedadesDialogViewModel : DialogoNestoBase
    {
        /// <summary>Índice de página de las sugerencias: por delante de la versión más nueva (índice 0).</summary>
        internal const int INDICE_SUGERENCIAS = -1;
        internal const string TITULO_SUGERENCIAS = "Sugerencias pendientes";
        internal const string TITULO_INCIDENCIAS = "Avisos de cosas que no funcionan";
        internal const string MENSAJE_SIN_SUGERENCIAS = "Todavía no hay sugerencias pendientes. ¿Echa algo en falta? Cuéntenoslo con «Sugerir una mejora».";
        internal const string MENSAJE_SIN_INCIDENCIAS = "No hay avisos pendientes de cosas que no funcionan. Si algo no va bien, cuéntanoslo con «Algo no funciona».";

        // NestoAPI#520: feedback de los usuarios (votos y comentarios). Sin servicio (tests antiguos) o si la
        // API no trae los contadores, la ventana se ve exactamente como antes.
        private readonly INovedadesService _servicio;
        private readonly IPortapapelesImagenes _portapapeles;
        private readonly Func<string, bool> _preguntar;
        private readonly ListaMencionables _mencionables;
        /// <summary>Nesto#519: adjuntos de las novedades (null en los tests antiguos: sin chips ni botón).</summary>
        private readonly ContextoAdjuntosNovedades _adjuntos;
        /// <summary>NestoAPI#711: el vídeo de las novedades (null en los tests antiguos: sin botón).</summary>
        private readonly ContextoVideosNovedades _videos;
        /// <summary>Sugerencia 551: a quién afecta cada novedad y los perfiles del usuario.</summary>
        private readonly ContextoPerfilesNovedades _perfiles;

        /// <summary>Nesto#491: el desplegable de @menciones del cuadro «Sugerir nueva característica».</summary>
        public AutocompletadoMenciones MencionesSugerencia { get; }

        public NovedadesDialogViewModel() : this(null, null, null) { }

        /// <summary>Sin adjuntos (Prism/Unity elige el constructor con más parámetros resolubles: el de abajo).</summary>
        public NovedadesDialogViewModel(INovedadesService servicio)
            : this(servicio, new PortapapelesImagenesWpf(), PreguntarConMessageBox) { }

        /// <summary>
        /// El que usa el contenedor (el más largo). Nesto#519 (NestoAPI#616): con los adjuntos; el grupo del usuario
        /// decide si puede adjuntar y borrar, y el borrado se confirma con el servicio de diálogos. NestoAPI#711: y el
        /// vídeo de las novedades.
        /// </summary>
        public NovedadesDialogViewModel(INovedadesService servicio, IServicioAdjuntosNovedades servicioAdjuntos,
            IConfiguracion configuracion, IServicioDialogos dialogos, IServicioVideosNovedades servicioVideos)
            : this(servicio, new PortapapelesImagenesWpf(), PreguntarConMessageBox,
                  ContextoAdjuntosNovedades.Crear(servicioAdjuntos, configuracion, dialogos),
                  ContextoVideosNovedades.Crear(servicioVideos)) { }

        internal NovedadesDialogViewModel(INovedadesService servicio, IPortapapelesImagenes portapapeles, Func<string, bool> preguntar,
            ContextoAdjuntosNovedades adjuntos = null, ContextoVideosNovedades videos = null)
        {
            _servicio = servicio;
            _adjuntos = adjuntos;
            _videos = videos;
            _portapapeles = portapapeles;
            _preguntar = preguntar ?? (_ => false);
            // Nesto#491: una sola petición de mencionables por ventana, compartida por todos los cuadros.
            _mencionables = new ListaMencionables(servicio);
            MencionesSugerencia = new AutocompletadoMenciones(_mencionables);
            InvitadosSugerencia = new SelectorInvitadosNovedades(servicio);
            // Sugerencia 551: los perfiles del usuario llegan de la API al abrir (CargarMisPerfiles).
            _perfiles = new ContextoPerfilesNovedades();
            Title = "Novedades de Nesto";

            AbrirSugerenciaCommand = new AsyncRelayCommand(AbrirOCerrarSugerencia, () => PuedeSugerir);
            AbrirIncidenciaCommand = new AsyncRelayCommand(AbrirOCerrarIncidencia, () => PuedeSugerir);
            EnviarSugerenciaCommand = new AsyncRelayCommand(EnviarSugerencia, () => PuedeSugerir && !string.IsNullOrWhiteSpace(TextoSugerencia) && !EnviandoSugerencia);
            PegarImagenSugerenciaCommand = new RelayCommand(() => PegarImagenSugerencia());
            CapturasSugerencia.Cambiadas += (s, e) => OnPropertyChanged(nameof(TieneImagenSugerencia));
            BuscarCommand = new AsyncRelayCommand(Buscar, () => _servicio != null && !string.IsNullOrWhiteSpace(TextoBusqueda));
            CerrarBusquedaCommand = new RelayCommand(CerrarBusqueda);
        }

        private static bool PreguntarConMessageBox(string pregunta)
            => MessageBox.Show(pregunta, "Novedades", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

        private RelayCommand _closeDialogCommand;
        public RelayCommand CloseDialogCommand =>
            _closeDialogCommand ?? (_closeDialogCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.OK)));

        // Todas las novedades cargadas (envueltas UNA vez: al navegar se conserva su estado) y agrupadas
        // por versión, de la más NUEVA (índice 0) a la más antigua.
        private List<NovedadItem> _items = new List<NovedadItem>();
        private List<IGrouping<string, NovedadItem>> _porVersion = new List<IGrouping<string, NovedadItem>>();
        private int _indice;
        // Nesto#487: null = aún sin pedir a la API (o falló: se reintenta al volver).
        private List<NovedadItem> _sugerencias;

        private List<NovedadItem> _novedades = new List<NovedadItem>();
        public List<NovedadItem> Novedades
        {
            get { return _novedades; }
            set { SetProperty(ref _novedades, value); }
        }

        // Texto de la versión que se está mostrando (p. ej. "Versión 1.10.8.0").
        private string _versionActual;
        public string VersionActual
        {
            get { return _versionActual; }
            set { SetProperty(ref _versionActual, value); }
        }

        // "Versión anterior" = una más antigua (índice mayor, porque están de nueva a antigua).
        private RelayCommand _versionAnteriorCommand;
        public RelayCommand VersionAnteriorCommand =>
            _versionAnteriorCommand ?? (_versionAnteriorCommand = new RelayCommand(
                () => MostrarVersion(_indice + 1), () => _indice < _porVersion.Count - 1));

        // "Versión siguiente" = una más nueva (índice menor). Nesto#487: desde la más nueva, a Sugerencias.
        private RelayCommand _versionSiguienteCommand;
        public RelayCommand VersionSiguienteCommand =>
            _versionSiguienteCommand ?? (_versionSiguienteCommand = new RelayCommand(
                () =>
                {
                    if (_indice - 1 == INDICE_SUGERENCIAS)
                    {
                        _ = IrASugerencias();
                    }
                    else
                    {
                        MostrarVersion(_indice - 1);
                    }
                },
                () => _indice > 0 || (_indice == 0 && PuedeSugerir)));

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            if (parameters.ContainsKey("title"))
            {
                Title = parameters.GetValue<string>("title");
            }
            // NestoAPI#558: la pantalla que había abierta, para el contexto de «Algo no funciona»
            _pantalla = parameters.ContainsKey(PARAMETRO_PANTALLA) ? parameters.GetValue<string>(PARAMETRO_PANTALLA) : null;

            List<NovedadUsuario> todas = parameters.ContainsKey("novedades")
                ? (parameters.GetValue<List<NovedadUsuario>>("novedades") ?? new List<NovedadUsuario>())
                : new List<NovedadUsuario>();

            _items = todas.Where(n => n != null).Select(CrearItem).ToList();
            Reagrupar();
            MostrarVersion(IndiceDeVersion(parameters.ContainsKey(PARAMETRO_VERSION) ? parameters.GetValue<string>(PARAMETRO_VERSION) : null));

            // Nesto#477: desde la campana (te han contestado): directos a la novedad y al comentario.
            if (parameters.ContainsKey(PARAMETRO_NOVEDAD_ID))
            {
                int? comentarioId = parameters.ContainsKey(PARAMETRO_COMENTARIO_ID)
                    ? parameters.GetValue<int>(PARAMETRO_COMENTARIO_ID)
                    : (int?)null;
                _ = IrANovedadComentario(parameters.GetValue<int>(PARAMETRO_NOVEDAD_ID), comentarioId);
            }

            // Sugerencia 551: para decirle de qué perfiles son las que ve y ofrecerle «Ver todas».
            _ = CargarMisPerfiles();
        }

        /// <summary>Nesto#477: parámetros del diálogo para abrirlo en una novedad y en uno de sus comentarios.</summary>
        public const string PARAMETRO_NOVEDAD_ID = "novedadId";
        public const string PARAMETRO_COMENTARIO_ID = "comentarioId";
        /// <summary>Nesto#501: abrir en esa versión (el aviso de versión nueva de la campana).</summary>
        public const string PARAMETRO_VERSION = "version";
        /// <summary>NestoAPI#558: la pantalla activa al abrir Novedades (va en el contexto de las incidencias).</summary>
        public const string PARAMETRO_PANTALLA = "pantalla";
        private string _pantalla;

        /// <summary>
        /// Nesto#501: la página de esa versión; sin ella o si no tiene novedades, la más nueva (0).
        /// Nesto#549: la página es la de su versión «grande»: el aviso de la campana de la 1.10.47.2 abre la de la 1.10.47.
        /// </summary>
        private int IndiceDeVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return 0;
            }
            return Math.Max(0, IndiceDelGrupoDe(version));
        }

        /// <summary>Nesto#549: índice de la página que contiene esa versión exacta (-1 si no hay).</summary>
        private int IndiceDelGrupoDe(string version)
        {
            string clave = ClaveGrupo(version);
            return _porVersion.FindIndex(g => g.Key == clave);
        }

        private NovedadItem CrearItem(NovedadUsuario n) => new NovedadItem(n, _servicio, _portapapeles, _preguntar, _mencionables, _adjuntos, _videos);

        /// <summary>
        /// Nesto#549 (22/10/26: quien saltó de la 1.10.46.0 a la 1.10.47.2 vio solo la novedad de la .2 y se perdió las
        /// gordas de la .0): las revisiones de una misma versión (1.10.47.0, .1 y .2) van juntas en una página, la de
        /// «1.10.47» (Major.Minor.Build). Una versión que no parsea (o vacía) es su propio grupo, como antes.
        /// </summary>
        internal static string ClaveGrupo(string version)
        {
            string texto = (version ?? string.Empty).Trim();
            return Version.TryParse(texto, out Version v) && v.Build >= 0
                ? $"{v.Major}.{v.Minor}.{v.Build}"
                : texto;
        }

        // Agrupar por versión (Nesto#549: por Major.Minor.Build) y ordenar de la más nueva a la más antigua (por
        // System.Version si parsea; si no, por texto, para no romper con versiones con formato raro).
        private void Reagrupar()
        {
            // Sugerencia 551: sin «Ver todas», solo las de sus perfiles (y las que son para todos).
            _porVersion = _items
                .Where(EsVisible)
                .GroupBy(n => ClaveGrupo(n.Version))
                .OrderByDescending(g => ParsearVersion(g.Key))
                .ThenByDescending(g => g.Key, StringComparer.Ordinal)
                .ToList();
        }

        private void MostrarVersion(int indice)
        {
            EnSugerencias = false;
            if (_porVersion.Count == 0)
            {
                _indice = 0;
                Novedades = new List<NovedadItem>();
                VersionActual = null;
            }
            else
            {
                _indice = Math.Max(0, Math.Min(indice, _porVersion.Count - 1));
                IGrouping<string, NovedadItem> grupo = _porVersion[_indice];
                // Nesto#549: dentro de la página, de la revisión más nueva a la más antigua (y dentro de cada revisión,
                // en el orden en que vienen de la API). Si la página mezcla revisiones, cada tarjeta enseña la suya.
                List<NovedadItem> pagina = grupo.OrderByDescending(n => ParsearVersion(n.Version)).ToList();
                List<string> revisiones = pagina.Select(n => (n.Version ?? string.Empty).Trim()).Distinct().ToList();
                foreach (NovedadItem n in pagina)
                {
                    n.VersionVisible = revisiones.Count > 1;
                }
                Novedades = pagina;
                VersionActual = TituloPagina(grupo.Key, revisiones, grupo.Min(n => n.Fecha));
            }
            NotificarNavegacion();
        }

        /// <summary>
        /// Título de la página: «Versión 1.10.8.0 · 17/09/26» si solo tiene una revisión; con varias (Nesto#549),
        /// «Versión 1.10.47.0 – 1.10.47.2 · 22/10/26» (de la más antigua a la más nueva). Sin versión, «Novedades».
        /// </summary>
        internal static string TituloPagina(string clave, IReadOnlyList<string> revisiones, DateTime fecha)
        {
            if (string.IsNullOrWhiteSpace(clave))
            {
                return "Novedades";
            }
            string version = revisiones.Count == 1
                ? revisiones[0]
                : $"{revisiones[revisiones.Count - 1]} – {revisiones[0]}";
            return ConFecha($"Versión {version}", fecha);
        }

        private void NotificarNavegacion()
        {
            VersionAnteriorCommand.NotifyCanExecuteChanged();
            VersionSiguienteCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Carlos (25/09/26): la fecha de cada versión junto a su número, para saber si un arreglo es anterior o
        /// posterior a un día concreto («Versión 1.10.28.2 · 17/09/26»). Sin fecha (datos antiguos), solo el número.
        /// </summary>
        internal static string ConFecha(string texto, DateTime fecha)
            => fecha == default ? texto : $"{texto} · {fecha:dd/MM/yy}";

        private static Version ParsearVersion(string version)
            => Version.TryParse(version, out Version v) ? v : new Version(0, 0);

        #region Sugerencia 551: novedades por perfil

        /// <summary>
        /// Sugerencia 551: la API ya manda solo las de los perfiles del usuario; con «Ver todas» se piden también las
        /// demás (una vez) y se enseñan todas. Al quitarlo, se vuelven a esconder sin preguntar a la API.
        /// </summary>
        private bool _verTodas;
        public bool VerTodas
        {
            get => _verTodas;
            set
            {
                if (value != _verTodas)
                {
                    _ = CambiarVerTodas(value);
                }
            }
        }

        // Ya se han pedido a la API las de todos los perfiles (GET api/Novedades?todas=true).
        private bool _todasCargadas;

        /// <summary>El conmutador solo tiene sentido si al usuario se le filtra algo (no a Dirección ni a Informática).</summary>
        public bool MostrarConmutadorPerfiles => _perfiles.TieneFiltro;

        /// <summary>«Te enseñamos las novedades de Almacén y Tiendas y las que son para todos.»</summary>
        public string TextoPerfiles => _perfiles.TieneFiltro
            ? $"Te enseñamos las novedades de {ContextoPerfilesNovedades.Unir(_perfiles.MisPerfiles.Perfiles)} y las que son para todos."
            : null;

        private bool EsVisible(NovedadItem item) => _verTodas || _perfiles.EsParaMi(item.Perfiles.Actuales);

        /// <summary>Pide a la API los perfiles del usuario. Si falla (o es una API antigua), todo sigue como antes.</summary>
        internal async Task CargarMisPerfiles()
        {
            if (_servicio == null)
            {
                return;
            }
            try
            {
                _perfiles.MisPerfiles = await _servicio.LeerMisPerfiles();
            }
            catch (Exception)
            {
                return;
            }
            OnPropertyChanged(nameof(MostrarConmutadorPerfiles));
            OnPropertyChanged(nameof(TextoPerfiles));
            RefrescarVista();
        }

        internal async Task CambiarVerTodas(bool verTodas)
        {
            _verTodas = verTodas;
            OnPropertyChanged(nameof(VerTodas));
            try
            {
                if (verTodas && !_todasCargadas)
                {
                    await CargarTodasSinFiltro();
                }
            }
            catch (Exception)
            {
                // Nunca debe tirar la ventana: se enseña lo que hay
            }
            RefrescarVista();
        }

        /// <summary>Añade a las cargadas las de todos los perfiles (nunca lanza: si falla, se sigue con lo que hay).</summary>
        private async Task CargarTodasSinFiltro()
        {
            if (_servicio == null)
            {
                return;
            }
            List<NovedadUsuario> todas = await _servicio.ObtenerTodasLasNovedades() ?? new List<NovedadUsuario>();
            var cargadas = new HashSet<int>(_items.Select(i => i.Id));
            _items.AddRange(todas.Where(n => n != null && !n.EsSugerencia && cargadas.Add(n.Id)).Select(CrearItem));
            _todasCargadas = todas.Count > 0;
        }

        /// <summary>Vuelve a agrupar y se queda en la versión que se estaba viendo (si sigue teniendo novedades).</summary>
        private void RefrescarVista()
        {
            if (EnSugerencias)
            {
                Reagrupar();
                NotificarNavegacion();
                return;
            }
            string version = _indice >= 0 && _indice < _porVersion.Count ? _porVersion[_indice].Key : null;
            Reagrupar();
            MostrarVersion(version == null ? 0 : Math.Max(0, _porVersion.FindIndex(g => g.Key == version)));
        }

        #endregion

        #region Nesto#487: sugerencias de los usuarios (NestoAPI#526)

        /// <summary>Hay API con la que hablar: existe la página de sugerencias y se puede sugerir.</summary>
        public bool PuedeSugerir => _servicio != null;

        private bool _enSugerencias;
        public bool EnSugerencias { get => _enSugerencias; private set => SetProperty(ref _enSugerencias, value); }

        private bool _cargandoSugerencias;
        public bool CargandoSugerencias { get => _cargandoSugerencias; private set => SetProperty(ref _cargandoSugerencias, value); }

        private string _mensajeSugerencias;
        /// <summary>Aviso de la página de sugerencias (error al cargarlas, lista vacía, gracias por sugerir...).</summary>
        public string MensajeSugerencias
        {
            get => _mensajeSugerencias;
            private set
            {
                if (SetProperty(ref _mensajeSugerencias, value))
                {
                    OnPropertyChanged(nameof(HayMensajeSugerencias));
                }
            }
        }
        public bool HayMensajeSugerencias => !string.IsNullOrWhiteSpace(MensajeSugerencias);

        /// <summary>Página de sugerencias: la lista se pide a la API la primera vez que se llega a ella.</summary>
        internal async Task IrASugerencias()
        {
            if (!PuedeSugerir)
            {
                return;
            }
            _indice = INDICE_SUGERENCIAS;
            EnSugerencias = true;
            MostrarListaSugerencias();
            NotificarNavegacion();
            await AsegurarSugerencias();
        }

        // La lista de sugerencias ya ha llegado de la API (si falló, se reintenta al volver). _sugerencias puede tener
        // ya alguna sin la lista: la del aviso de la campana, la recién enviada...
        private bool _sugerenciasCargadas;
        private Task _cargaSugerencias;

        /// <summary>Pide la lista si aún no ha llegado; si ya se está pidiendo, espera a esa misma petición.</summary>
        private Task AsegurarSugerencias()
        {
            if (_sugerenciasCargadas)
            {
                return Task.CompletedTask;
            }
            if (_cargaSugerencias == null || _cargaSugerencias.IsCompleted)
            {
                _cargaSugerencias = CargarSugerencias();
            }
            return _cargaSugerencias;
        }

        private async Task CargarSugerencias()
        {
            CargandoSugerencias = true;
            MensajeSugerencias = null;
            try
            {
                List<NovedadUsuario> lista = await _servicio.LeerSugerencias() ?? new List<NovedadUsuario>();
                _sugerencias = Fusionar(lista.Where(n => n != null).ToList(), _sugerencias);
                _sugerenciasCargadas = true;
            }
            catch (Exception ex)
            {
                MensajeSugerencias = ex.Message;
            }
            finally
            {
                CargandoSugerencias = false;
            }
            if (EnSugerencias && _sugerencias != null)
            {
                MostrarListaSugerencias();
            }
            // Las capturas, después de pintar la lista: ni la retrasan ni hacen esperar a quien la pide (20/11/26).
            if (_sugerenciasCargadas)
            {
                CapturasSugerencias = CargarCapturasSugerencias();
            }
        }

        /// <summary>
        /// La lista que llega de la API, conservando las que ya se enseñaban (la del aviso de la campana, con sus
        /// comentarios abiertos, sigue siendo la misma); las que ya había y la lista no trae (cerradas, de otra
        /// aplicación) se quedan delante.
        /// </summary>
        private List<NovedadItem> Fusionar(List<NovedadUsuario> llegadas, List<NovedadItem> previas)
        {
            Dictionary<int, NovedadItem> porId = (previas ?? new List<NovedadItem>())
                .GroupBy(p => p.Id)
                .ToDictionary(g => g.Key, g => g.First());
            var idsLlegados = new HashSet<int>(llegadas.Select(n => n.Id));
            List<NovedadItem> resultado = (previas ?? new List<NovedadItem>()).Where(p => !idsLlegados.Contains(p.Id)).Distinct().ToList();
            resultado.AddRange(llegadas
                .GroupBy(n => n.Id)
                .Select(g => porId.TryGetValue(g.Key, out NovedadItem previa) ? previa : CrearItem(g.First())));
            return resultado;
        }

        /// <summary>Cuántas capturas de sugerencias se piden a la vez.</summary>
        internal const int CAPTURAS_A_LA_VEZ = 4;

        /// <summary>Las capturas de todas las sugerencias que se están cargando (para quien quiera esperarlas). Nunca falla.</summary>
        internal Task CapturasSugerencias { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// Las capturas de la abierta desde la campana y de sus comentarios, que van antes que las demás. Nunca falla.
        /// </summary>
        private Task _capturasPrioritarias = Task.CompletedTask;

        /// <summary>
        /// Primero las de la que se está mirando (y sus comentarios); luego la destacada, las de la página y el resto, unas
        /// pocas a la vez. Cada una dice si no ha llegado: nunca lanza.
        /// </summary>
        private async Task CargarCapturasSugerencias()
        {
            try
            {
                await _capturasPrioritarias;
            }
            catch (Exception)
            {
                // Las prioritarias ya dicen cada una si no han llegado
            }
            List<NovedadItem> todas = _sugerencias?.ToList() ?? new List<NovedadItem>();
            IEnumerable<NovedadItem> enOrden = todas
                .OrderBy(s => s == NovedadDestacada ? 0 : (Novedades?.Contains(s) == true ? 1 : 2));
            using (var turnos = new System.Threading.SemaphoreSlim(CAPTURAS_A_LA_VEZ))
            {
                await Task.WhenAll(enOrden.Select(async s =>
                {
                    await turnos.WaitAsync();
                    try
                    {
                        await s.CargarImagenNovedad();
                    }
                    catch (Exception)
                    {
                        // Una captura que no llega no estropea las demás
                    }
                    finally
                    {
                        turnos.Release();
                    }
                }).ToList());
            }
        }

        private bool _listaDeIncidencias;
        /// <summary>
        /// Novedades (08/10/26): la página separa las dos listas. Entrando por «Sugerir una mejora» (o con la
        /// flecha) solo se ven las sugerencias; por «Algo no funciona», solo los avisos de fallos. Sigue al modo
        /// del cuadro y, al saltar desde el buscador o la campana, a lo que se abre.
        /// </summary>
        public bool ListaDeIncidencias
        {
            get => _listaDeIncidencias;
            private set
            {
                if (SetProperty(ref _listaDeIncidencias, value))
                {
                    OnPropertyChanged(nameof(TextoCabeceraSugerencias));
                    if (EnSugerencias)
                    {
                        MostrarListaSugerencias();
                    }
                }
            }
        }

        public string TextoCabeceraSugerencias => ListaDeIncidencias
            ? "Avisos de los usuarios de cosas que no funcionan y aún no están arregladas. Vote las que también le pasen a usted y coméntelas; las más votadas salen arriba."
            : "Ideas de los usuarios que aún no están hechas. Vote las que le interesen y coméntelas; las más votadas salen arriba.";

        private string _mensajeListaVacia;
        /// <summary>Lista del modo vacía (ya cargada): qué decir según sea de sugerencias o de avisos.</summary>
        public string MensajeListaVacia
        {
            get => _mensajeListaVacia;
            private set
            {
                if (SetProperty(ref _mensajeListaVacia, value))
                {
                    OnPropertyChanged(nameof(HayMensajeListaVacia));
                }
            }
        }
        public bool HayMensajeListaVacia => !string.IsNullOrWhiteSpace(MensajeListaVacia);

        /// <summary>Pinta las sugerencias o los avisos (según <see cref="ListaDeIncidencias"/>) con su título y su aviso de lista vacía.</summary>
        private void MostrarListaSugerencias()
        {
            VersionActual = ListaDeIncidencias ? TITULO_INCIDENCIAS : TITULO_SUGERENCIAS;
            Novedades = _sugerencias?.Where(s => s.EsIncidencia == ListaDeIncidencias).ToList() ?? new List<NovedadItem>();
            MensajeListaVacia = _sugerenciasCargadas && Novedades.Count == 0
                ? (ListaDeIncidencias ? MENSAJE_SIN_INCIDENCIAS : MENSAJE_SIN_SUGERENCIAS)
                : null;
        }

        private bool _formularioSugerenciaAbierto;
        public bool FormularioSugerenciaAbierto { get => _formularioSugerenciaAbierto; private set => SetProperty(ref _formularioSugerenciaAbierto, value); }

        private bool _formularioEsIncidencia;
        /// <summary>
        /// NestoAPI#558: el cuadro está en modo «Algo no funciona» (mismo formulario que sugerir: texto y
        /// captura; la API lo guarda como incidencia y le añade el contexto).
        /// </summary>
        public bool FormularioEsIncidencia
        {
            get => _formularioEsIncidencia;
            private set
            {
                if (SetProperty(ref _formularioEsIncidencia, value))
                {
                    OnPropertyChanged(nameof(TextoAyudaFormulario));
                    OnPropertyChanged(nameof(TextoBotonEnviarFormulario));
                    OnPropertyChanged(nameof(PuedeSerPrivada));
                    OnPropertyChanged(nameof(EligiendoInvitados));
                }
                ListaDeIncidencias = value;
            }
        }

        public string TextoAyudaFormulario => FormularioEsIncidencia
            ? "¿Qué no funciona? Cuéntenos qué estaba haciendo y qué ha pasado (puede pegar una o varias capturas con Ctrl+V):"
            : "¿Qué echa en falta? Cuéntelo con sus palabras (puede pegar una o varias capturas con Ctrl+V):";

        public string TextoBotonEnviarFormulario => FormularioEsIncidencia ? "Enviar aviso" : "Enviar sugerencia";

        // ---- Nesto#532 (NestoAPI#650): sugerencias privadas ----

        /// <summary>El texto de NestoAPI#650: se pregunta antes de enviar una privada, para desanimarlo.</summary>
        internal const string AVISO_SUGERENCIA_PRIVADA =
            "Le recomendamos que la sugerencia sea pública: así otros compañeros pueden aprender de ella y de las respuestas, " +
            "y pueden apoyarla con «Me gusta». Las privadas solo las vemos usted y nosotros, no se pueden votar y tienen " +
            "menos prioridad. ¿Quiere enviarla como privada?";
        internal const string MENSAJE_PRIVADA_ENVIADA =
            "¡Gracias! Su sugerencia privada ya está en la lista: solo la vemos usted y nosotros.";
        internal const string MENSAJE_PRIVADA_ENVIADA_CON_INVITADOS =
            "¡Gracias! Su sugerencia privada ya está en la lista: solo la vemos usted, sus invitados y nosotros. A los invitados les ha llegado un aviso.";
        internal const string MENSAJE_PRIVADA_NO_ADMITIDA =
            "Su sugerencia se ha enviado, pero como pública: el servidor todavía no admite sugerencias privadas.";
        internal const string MENSAJE_PRIVADA_DESMARCADA =
            "Se ha desmarcado «Privada». Pulse «Enviar sugerencia» para enviarla como pública.";

        /// <summary>La casilla solo está en las sugerencias, no en los avisos de «Algo no funciona».</summary>
        public bool PuedeSerPrivada => !FormularioEsIncidencia;

        private bool _sugerenciaPrivada;
        /// <summary>La casilla «Privada» del cuadro (desmarcada por defecto).</summary>
        public bool SugerenciaPrivada
        {
            get => _sugerenciaPrivada;
            set
            {
                if (SetProperty(ref _sugerenciaPrivada, value))
                {
                    OnPropertyChanged(nameof(EligiendoInvitados));
                    if (value)
                    {
                        _ = InvitadosSugerencia.Cargar(); // nunca lanza
                    }
                }
            }
        }

        /// <summary>NestoAPI#936: a quién más se enseña la privada que se está escribiendo.</summary>
        public SelectorInvitadosNovedades InvitadosSugerencia { get; }
        /// <summary>El selector solo sale con la casilla «Privada» marcada.</summary>
        public bool EligiendoInvitados => SugerenciaPrivada && PuedeSerPrivada;

        /// <summary>NestoAPI#936: el aviso de siempre y, si hay invitados, quiénes la van a ver también.</summary>
        internal static string AvisoSugerenciaPrivada(string invitados)
            => string.IsNullOrEmpty(invitados) ? AVISO_SUGERENCIA_PRIVADA
                : AVISO_SUGERENCIA_PRIVADA.Replace("solo las vemos usted y nosotros", $"solo las vemos usted, nosotros y los invitados ({invitados})");

        private string _textoSugerencia;
        public string TextoSugerencia
        {
            get => _textoSugerencia;
            set
            {
                if (SetProperty(ref _textoSugerencia, value))
                {
                    EnviarSugerenciaCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Nesto#578 (sugerencia 900): las capturas pegadas en el cuadro de la sugerencia o del aviso (una o varias, cada
        /// una con su «Quitar»).
        /// </summary>
        public CapturasPegadas CapturasSugerencia { get; } = new CapturasPegadas();
        public bool TieneImagenSugerencia => CapturasSugerencia.HayCapturas;

        private bool _enviandoSugerencia;
        public bool EnviandoSugerencia
        {
            get => _enviandoSugerencia;
            private set
            {
                if (SetProperty(ref _enviandoSugerencia, value))
                {
                    EnviarSugerenciaCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public IAsyncRelayCommand AbrirSugerenciaCommand { get; }
        public IAsyncRelayCommand AbrirIncidenciaCommand { get; }
        public IAsyncRelayCommand EnviarSugerenciaCommand { get; }
        public IRelayCommand PegarImagenSugerenciaCommand { get; }

        /// <summary>«Sugerir una mejora»: lleva a Sugerencias y abre (o cierra) el cuadro.</summary>
        internal Task AbrirOCerrarSugerencia() => AbrirOCerrarFormulario(false);

        /// <summary>NestoAPI#558: «Algo no funciona»: el mismo cuadro, en modo aviso.</summary>
        internal Task AbrirOCerrarIncidencia() => AbrirOCerrarFormulario(true);

        private async Task AbrirOCerrarFormulario(bool incidencia)
        {
            if (!PuedeSugerir)
            {
                return;
            }
            if (FormularioSugerenciaAbierto)
            {
                if (FormularioEsIncidencia == incidencia)
                {
                    FormularioSugerenciaAbierto = false;
                    return;
                }
                // NestoAPI#558: con el cuadro abierto, el otro botón solo cambia de modo (no se pierde lo escrito)
                FormularioEsIncidencia = incidencia;
                return;
            }
            FormularioEsIncidencia = incidencia;
            FormularioSugerenciaAbierto = true;
            // Igual que al comentar: si hay una imagen copiada, se ofrece adjuntarla una vez por apertura.
            if (!CapturasSugerencia.HayCapturas && _portapapeles != null && _portapapeles.HayImagen()
                && _preguntar("Tiene una imagen copiada en el portapapeles. ¿Quiere adjuntarla a su "
                    + (incidencia ? "aviso?" : "sugerencia?")))
            {
                PegarImagenSugerencia();
            }
            if (!EnSugerencias)
            {
                await IrASugerencias();
            }
        }

        /// <summary>
        /// Mismo mecanismo que en los comentarios: true si lo copiado era una imagen (así Ctrl+V solo se «come» la tecla
        /// entonces). Nesto#578: cada vez, una captura más.
        /// </summary>
        internal bool PegarImagenSugerencia()
        {
            if (!CapturaPortapapeles.Leer(_portapapeles, out byte[] png, out string aviso))
            {
                return false;
            }
            MensajeSugerencias = png == null ? aviso : CapturasSugerencia.Anadir(png);
            return true;
        }

        internal async Task EnviarSugerencia()
        {
            if (!PuedeSugerir || string.IsNullOrWhiteSpace(TextoSugerencia))
            {
                return;
            }
            if (CapturasSugerencia.AlgunaDemasiadoGrande)
            {
                MensajeSugerencias = "Alguna captura supera los 2 MB: quítela o haga un recorte más pequeño.";
                return;
            }
            bool privada = SugerenciaPrivada && PuedeSerPrivada;
            List<string> invitados = privada ? InvitadosSugerencia.Claves : new List<string>();
            if (privada && !_preguntar(AvisoSugerenciaPrivada(InvitadosSugerencia.NombresElegidos)))
            {
                // Nesto#532: con «No» no se envía nada; se le deja lista para enviarla como pública
                SugerenciaPrivada = false;
                MensajeSugerencias = MENSAJE_PRIVADA_DESMARCADA;
                return;
            }
            EnviandoSugerencia = true;
            MensajeSugerencias = null;
            try
            {
                IReadOnlyList<byte[]> capturas = CapturasSugerencia.ParaEnviar();
                bool incidencia = FormularioEsIncidencia;
                NovedadUsuario creada = incidencia
                    ? await _servicio.AvisarAlgoNoFunciona(TextoSugerencia.Trim(), capturas, _pantalla)
                    : privada
                        ? (invitados.Count > 0
                            ? await _servicio.SugerirPrivadaConInvitados(TextoSugerencia.Trim(), capturas, invitados)
                            : await _servicio.SugerirPrivada(TextoSugerencia.Trim(), capturas))
                        : await _servicio.Sugerir(TextoSugerencia.Trim(), capturas);
                TextoSugerencia = null;
                CapturasSugerencia.Vaciar();
                SugerenciaPrivada = false;
                InvitadosSugerencia.Vaciar();
                FormularioSugerenciaAbierto = false;
                ListaDeIncidencias = incidencia;
                if (!EnSugerencias || !_sugerenciasCargadas)
                {
                    // Si la lista aún no estaba cargada, al cargarla ya viene la nueva.
                    await IrASugerencias();
                }
                NovedadItem item = _sugerencias?.FirstOrDefault(s => s.Id == creada.Id);
                if (item == null)
                {
                    item = CrearItem(creada);
                    if (_sugerencias == null)
                    {
                        _sugerencias = new List<NovedadItem>();
                    }
                    // Arriba del todo: acaba de llegar y así se ve que ya está.
                    _sugerencias.Insert(0, item);
                }
                item.MostrarCapturasEnviadas(capturas);
                MostrarListaSugerencias();
                Destacar(item);
                MensajeSugerencias = incidencia
                    ? "¡Gracias por avisar! Lo revisaremos y le diremos en qué versión queda arreglado."
                    : privada
                        // Nesto#532: una API que aún no conoce las privadas ignora la casilla y la crea pública
                        ? (!creada.Privada ? MENSAJE_PRIVADA_NO_ADMITIDA
                            : creada.Invitados?.Count > 0 ? MENSAJE_PRIVADA_ENVIADA_CON_INVITADOS : MENSAJE_PRIVADA_ENVIADA)
                        : "¡Gracias! Tu sugerencia ya está en la lista: los demás pueden votarla y comentarla.";
            }
            catch (Exception ex)
            {
                MensajeSugerencias = ex.Message;
            }
            finally
            {
                EnviandoSugerencia = false;
            }
        }

        #endregion

        #region Nesto#487: buscador de novedades (NestoAPI#527)

        private string _textoBusqueda;
        public string TextoBusqueda
        {
            get => _textoBusqueda;
            set
            {
                if (SetProperty(ref _textoBusqueda, value))
                {
                    BuscarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private List<ResultadoBusquedaNovedad> _resultadosBusqueda;
        public List<ResultadoBusquedaNovedad> ResultadosBusqueda
        {
            get => _resultadosBusqueda;
            private set
            {
                if (SetProperty(ref _resultadosBusqueda, value))
                {
                    OnPropertyChanged(nameof(HayResultadosBusqueda));
                }
            }
        }
        public bool HayResultadosBusqueda => ResultadosBusqueda != null && ResultadosBusqueda.Count > 0;

        private string _mensajeBusqueda;
        public string MensajeBusqueda
        {
            get => _mensajeBusqueda;
            private set
            {
                if (SetProperty(ref _mensajeBusqueda, value))
                {
                    OnPropertyChanged(nameof(HayMensajeBusqueda));
                }
            }
        }
        public bool HayMensajeBusqueda => !string.IsNullOrWhiteSpace(MensajeBusqueda);

        private ResultadoBusquedaNovedad _resultadoSeleccionado;
        /// <summary>Al elegir un resultado se salta a su versión (o a Sugerencias) con la novedad resaltada.</summary>
        public ResultadoBusquedaNovedad ResultadoSeleccionado
        {
            get => _resultadoSeleccionado;
            set
            {
                if (SetProperty(ref _resultadoSeleccionado, value) && value != null)
                {
                    _ = IrAResultado(value.Novedad);
                }
            }
        }

        private NovedadItem _novedadDestacada;
        /// <summary>La novedad elegida en el buscador (o la sugerencia recién creada): la vista la hace visible.</summary>
        public NovedadItem NovedadDestacada { get => _novedadDestacada; private set => SetProperty(ref _novedadDestacada, value); }

        public IAsyncRelayCommand BuscarCommand { get; }
        public IRelayCommand CerrarBusquedaCommand { get; }

        internal async Task Buscar()
        {
            if (_servicio == null || string.IsNullOrWhiteSpace(TextoBusqueda))
            {
                return;
            }
            MensajeBusqueda = null;
            try
            {
                List<NovedadUsuario> encontradas = await _servicio.Buscar(TextoBusqueda.Trim()) ?? new List<NovedadUsuario>();
                ResultadosBusqueda = encontradas.Where(n => n != null)
                    .Select(n => new ResultadoBusquedaNovedad(n))
                    .ToList();
                if (ResultadosBusqueda.Count == 0)
                {
                    MensajeBusqueda = "No hay ninguna novedad ni sugerencia con esas palabras.";
                }
            }
            catch (Exception ex)
            {
                ResultadosBusqueda = null;
                MensajeBusqueda = ex.Message;
            }
        }

        private void CerrarBusqueda()
        {
            ResultadosBusqueda = null;
            MensajeBusqueda = null;
            TextoBusqueda = null;
        }

        /// <summary>
        /// Salta a la página de la novedad encontrada y la resalta. Si su versión no está entre las cargadas
        /// (p. ej. en el popup de arranque solo vienen las nuevas), se piden todas a la API.
        /// </summary>
        internal async Task IrAResultado(NovedadUsuario encontrada)
        {
            if (encontrada == null)
            {
                return;
            }

            if (encontrada.EsSugerencia)
            {
                ListaDeIncidencias = encontrada.EsIncidencia;
                await IrASugerencias();
                NovedadItem sugerencia = _sugerencias?.FirstOrDefault(s => s.Id == encontrada.Id);
                if (sugerencia == null)
                {
                    // Cerrada (o recién creada por otro): se enseña igual para poder comentarla.
                    sugerencia = CrearItem(encontrada);
                    if (_sugerencias == null)
                    {
                        _sugerencias = new List<NovedadItem>();
                    }
                    _sugerencias.Add(sugerencia);
                    MostrarListaSugerencias();
                    await sugerencia.CargarImagenNovedad();
                }
                Destacar(sugerencia);
                return;
            }

            if (!_items.Any(i => i.Id == encontrada.Id))
            {
                // Si falla, se sigue con la novedad del propio buscador.
                await CargarTodasLasNovedades();
            }
            if (!_items.Any(i => i.Id == encontrada.Id))
            {
                // Sugerencia 551: puede ser de otro perfil
                await CargarTodasSinFiltro();
            }
            NovedadItem item = _items.FirstOrDefault(i => i.Id == encontrada.Id);
            if (item == null)
            {
                item = CrearItem(encontrada);
                _items.Add(item);
            }
            MostrarConVersion(item);
        }

        /// <summary>Añade a las cargadas todas las publicadas (en el popup de arranque solo vienen las nuevas).</summary>
        private async Task CargarTodasLasNovedades()
        {
            if (_servicio == null)
            {
                return;
            }
            // ObtenerNovedades nunca lanza: si falla, se sigue con lo que hay.
            List<NovedadUsuario> todas = await _servicio.ObtenerNovedades() ?? new List<NovedadUsuario>();
            var cargadas = new HashSet<int>(_items.Select(i => i.Id));
            _items.AddRange(todas.Where(n => n != null && !n.EsSugerencia && cargadas.Add(n.Id)).Select(CrearItem));
        }

        private void MostrarConVersion(NovedadItem item)
        {
            if (!EsVisible(item))
            {
                // Sugerencia 551: se salta a una novedad de otro perfil: se enseñan todas para que se vea
                _verTodas = true;
                OnPropertyChanged(nameof(VerTodas));
            }
            Reagrupar();
            MostrarVersion(IndiceDelGrupoDe(item.Version));
            Destacar(item);
        }

        #endregion

        #region Nesto#477: abrir en una novedad y un comentario (la campana de notificaciones)

        internal const string MENSAJE_NOVEDAD_NO_ENCONTRADA = "No encuentro la novedad de la notificación: puede que ya no esté publicada.";

        /// <summary>
        /// Salta a la novedad <paramref name="novedadId"/> (con versión: a su versión; sin ella es una
        /// sugerencia: a Sugerencias), la resalta, le abre los comentarios y resalta el comentario
        /// <paramref name="comentarioId"/>. De la notificación solo se tiene el id: se busca en las cargadas,
        /// luego en todas las publicadas, en las sugerencias y, si no está, en las de Ariadna y NestoApp (Nesto#623).
        /// Reutiliza el salto del buscador (#487).
        /// </summary>
        /// <remarks>
        /// Campana (20/11/26, «tarda mucho al abrir desde una notificación»): si no está entre las cargadas, se pide PRIMERO esa
        /// novedad por su id (GET api/Novedades/{id}), se salta a ella y se abren sus comentarios sin esperar a las listas ni a
        /// ninguna captura. Las listas (para navegar por el resto) y las capturas llegan después, en segundo plano
        /// (<see cref="CargaEnSegundoPlano"/>): primero las de la abierta y sus comentarios, luego las demás. Con una API sin
        /// ese GET (o si no la encuentra), se busca en las listas como antes. Nunca lanza.
        /// </remarks>
        internal async Task IrANovedadComentario(int novedadId, int? comentarioId)
        {
            try
            {
                NovedadItem item = _items.FirstOrDefault(i => i.Id == novedadId);
                bool porId = false;
                if (item != null)
                {
                    MostrarConVersion(item);
                }
                else
                {
                    item = await SaltarPorId(novedadId);
                    porId = item != null;
                    if (item == null)
                    {
                        item = await IrANovedad(novedadId);
                    }
                }
                if (item == null)
                {
                    return;
                }

                Task abrir = item.AbrirComentarios(comentarioId);
                _capturasPrioritarias = CargarCapturasDe(item, abrir);
                if (porId)
                {
                    CargaEnSegundoPlano = CargarRestoEnSegundoPlano(item);
                }
                await abrir;
            }
            catch (Exception ex)
            {
                // La ventana se queda como esté: nunca a medias por un fallo de la API
                MensajeSugerencias = ex.Message;
            }
        }

        /// <summary>Lo que se carga detrás del salto por id (las listas y las capturas). Nunca falla.</summary>
        internal Task CargaEnSegundoPlano { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// La novedad del aviso por su id: se enseña en su versión (o en Sugerencias, o en la lista de avisos si es una
        /// incidencia) y se resalta. null si la API no la da (no existe, API anterior, falla).
        /// </summary>
        private async Task<NovedadItem> SaltarPorId(int novedadId)
        {
            NovedadUsuario encontrada = _servicio == null ? null : await _servicio.LeerPorId(novedadId);
            if (encontrada == null || encontrada.Id != novedadId)
            {
                return null;
            }
            // Mientras se esperaba puede haber llegado otra cosa con ella (p. ej. la lista)
            NovedadItem item = (encontrada.EsSugerencia ? _sugerencias : _items)?.FirstOrDefault(i => i.Id == novedadId)
                ?? CrearItem(encontrada);
            if (!encontrada.EsSugerencia)
            {
                if (!_items.Contains(item))
                {
                    _items.Add(item);
                }
                MostrarConVersion(item);
                return item;
            }

            if (_sugerencias == null)
            {
                _sugerencias = new List<NovedadItem>();
            }
            if (!_sugerencias.Contains(item))
            {
                _sugerencias.Insert(0, item);
            }
            _indice = INDICE_SUGERENCIAS;
            EnSugerencias = true;
            ListaDeIncidencias = encontrada.EsIncidencia;
            MostrarListaSugerencias();
            NotificarNavegacion();
            Destacar(item);
            return item;
        }

        /// <summary>Las capturas de la novedad abierta y, en cuanto llegan los comentarios, las de ellos. Nunca falla.</summary>
        private static async Task CargarCapturasDe(NovedadItem item, Task comentariosAbiertos)
        {
            try
            {
                Task propias = item.CargarImagenNovedad();
                await comentariosAbiertos;
                await Task.WhenAll(propias, item.CapturasComentarios);
            }
            catch (Exception)
            {
                // Cada captura dice si no ha llegado
            }
        }

        /// <summary>
        /// Tras el salto por id: las novedades publicadas y las sugerencias a la vez (para navegar por el resto), sin mover
        /// de la página que se ve, y luego las capturas de las sugerencias. Nunca falla.
        /// </summary>
        private async Task CargarRestoEnSegundoPlano(NovedadItem abierta)
        {
            try
            {
                await Task.WhenAll(CargarNovedadesYRefrescar(), AsegurarSugerencias());
                if (NovedadDestacada == abierta && Novedades.Contains(abierta))
                {
                    // La lista se ha vuelto a pintar: que la vista la vuelva a buscar (y su comentario)
                    OnPropertyChanged(nameof(NovedadDestacada));
                }
            }
            catch (Exception)
            {
                // Se sigue con lo que hay
            }
            try
            {
                await CapturasSugerencias;
            }
            catch (Exception)
            {
                // Cada captura dice si no ha llegado
            }
        }

        private async Task CargarNovedadesYRefrescar()
        {
            try
            {
                await CargarTodasLasNovedades();
            }
            catch (Exception)
            {
                return;
            }
            RefrescarVista();
        }

        private async Task<NovedadItem> IrANovedad(int novedadId)
        {
            NovedadItem item = _items.FirstOrDefault(i => i.Id == novedadId);
            if (item == null)
            {
                await CargarTodasLasNovedades();
                item = _items.FirstOrDefault(i => i.Id == novedadId);
            }
            if (item == null)
            {
                // Sugerencia 551: una novedad de otro perfil (p. ej. te contestan en una que comentaste con «Ver todas»)
                await CargarTodasSinFiltro();
                item = _items.FirstOrDefault(i => i.Id == novedadId);
            }
            if (item != null)
            {
                MostrarConVersion(item);
                return item;
            }

            await IrASugerencias();
            NovedadItem sugerencia = _sugerencias?.FirstOrDefault(s => s.Id == novedadId);
            if (sugerencia == null)
            {
                // Nesto#623: puede ser de Ariadna o de NestoApp (p. ej. una sugerencia de la PDA que llega a la campana)
                return await IrANovedadDeOtraAplicacion(novedadId);
            }
            ListaDeIncidencias = sugerencia.EsIncidencia;
            Destacar(sugerencia);
            return sugerencia;
        }

        /// <summary>
        /// Nesto#623: lo que pide Nesto viene sin ámbito (solo el escritorio). Si la novedad del aviso no está, se busca en
        /// Ariadna y NestoApp y se enseña con su etiqueta («Sugerencia de Ariadna») para leerla, votarla y contestarla como
        /// las demás (votos y comentarios van por id). Si tampoco está, el mensaje de siempre.
        /// </summary>
        private async Task<NovedadItem> IrANovedadDeOtraAplicacion(int novedadId)
        {
            NovedadUsuario encontrada = _servicio == null ? null : await _servicio.LeerDeOtraAplicacion(novedadId);
            if (encontrada == null || encontrada.Id != novedadId)
            {
                MensajeSugerencias = MENSAJE_NOVEDAD_NO_ENCONTRADA;
                return null;
            }

            NovedadItem item = CrearItem(encontrada);
            if (encontrada.EsSugerencia)
            {
                ListaDeIncidencias = encontrada.EsIncidencia;
                if (_sugerencias == null)
                {
                    _sugerencias = new List<NovedadItem>();
                }
                _sugerencias.Insert(0, item);
                MostrarListaSugerencias();
                Destacar(item);
                // Sus capturas, con las de sus comentarios (IrANovedadComentario): no retrasan el salto
                return item;
            }

            _items.Add(item);
            MostrarConVersion(item);
            return item;
        }

        private void Destacar(NovedadItem item)
        {
            if (NovedadDestacada != null)
            {
                NovedadDestacada.Destacada = false;
            }
            if (item != null)
            {
                item.Destacada = true;
            }
            NovedadDestacada = item;
        }

        #endregion
    }

    /// <summary>Nesto#487: una línea de resultados del buscador de novedades.</summary>
    public class ResultadoBusquedaNovedad
    {
        public ResultadoBusquedaNovedad(NovedadUsuario novedad)
        {
            Novedad = novedad ?? throw new ArgumentNullException(nameof(novedad));
        }

        public NovedadUsuario Novedad { get; }
        public string Titulo => Novedad.Titulo;
        /// <summary>Dónde está: «Versión 1.10.30.0 · 23/09/26» o «Sugerencia».</summary>
        public string Donde => Novedad.EsSugerencia
            ? "Sugerencia"
            : NovedadesDialogViewModel.ConFecha($"Versión {Novedad.Version.Trim()}", Novedad.Fecha);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>NestoAPI#918 corte 3: lo que decide la pantalla del club (textos y filtros). PURA, con tests.</summary>
    public static class ReglasPantallaClub
    {
        public const string TODOS = "Todos";
        public const string ORO = "Oro";
        public const string PLATINO = "Platino";
        public const string EQUIPO_CALLE = "Calle";
        public const string EQUIPO_TELEFONO = "Teléfono";
        /// <summary>El valor de la API para el equipo de teléfono (sin tilde).</summary>
        public const string APROBADOR_TELEFONO = "Telefono";

        public const string MENSAJE_APAGADO = "El club todavía no está activado. Puede revisar y aprobar las propuestas: los niveles no se aplican hasta que se active.";
        public const string MENSAJE_SIN_TABLAS = "El club todavía no está preparado en el servidor: no hay propuestas ni miembros.";
        public const string MENSAJE_SIN_FOTO = "Todavía no se ha calculado el club: no hay propuestas ni cifras.";
        public const string SIN_PROPUESTAS = "No hay propuestas pendientes.";
        public const string SIN_PROPUESTAS_FILTRO = "Ninguna propuesta pendiente con estos filtros.";
        public const string SIN_MIEMBROS = "Todavía no hay miembros del club.";
        public const string SIN_MIEMBROS_FILTRO = "Ningún miembro con estos filtros.";

        /// <summary>Lo que se enseña arriba si el club no está en vigor: «todavía no está activado» o la fecha de entrada en vigor de la API.</summary>
        public static string TextoNoVigente(bool vigente, string motivoApi)
        {
            if (vigente)
            {
                return null;
            }
            if (string.IsNullOrWhiteSpace(motivoApi) || motivoApi.IndexOf("apagado", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return MENSAJE_APAGADO;
            }
            return motivoApi.Trim() + " Puede revisar y aprobar las propuestas: los niveles no se aplican hasta entonces.";
        }

        /// <summary>El aviso de la API (sin tablas, sin ningún cálculo) en palabras de la pantalla; otro aviso, tal cual.</summary>
        public static string TextoAviso(string avisoApi)
        {
            if (string.IsNullOrWhiteSpace(avisoApi))
            {
                return null;
            }
            if (avisoApi.IndexOf("Faltan las tablas", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return MENSAJE_SIN_TABLAS;
            }
            if (avisoApi.IndexOf("ningún cálculo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return MENSAJE_SIN_FOTO;
            }
            return avisoApi.Trim();
        }

        /// <summary>
        /// El aviso de arriba: sin tablas, solo eso (no hay nada que revisar); si no, lo de la vigencia y el aviso de la API juntos.
        /// Null si no hay nada que decir.
        /// </summary>
        public static string AvisoArriba(string textoNoVigente, string avisoApi)
        {
            string aviso = TextoAviso(avisoApi);
            if (aviso == MENSAJE_SIN_TABLAS)
            {
                return aviso;
            }
            string texto = string.Join(" ", new[] { textoNoVigente, aviso }.Where(t => !string.IsNullOrWhiteSpace(t)));
            return texto.Length == 0 ? null : texto;
        }

        /// <summary>«Entrada», «Subida», «Bajada», «Salida» (con «por impagados» si es la causa).</summary>
        public static string TextoTipo(string tipo, string causa)
        {
            string texto = string.Equals(tipo?.Trim(), PropuestaClubModel.TIPO_ALTA, StringComparison.OrdinalIgnoreCase) ? "Entrada" : tipo?.Trim();
            return string.Equals(causa?.Trim(), PropuestaClubModel.CAUSA_IMPAGADOS, StringComparison.OrdinalIgnoreCase) ? texto + " por impagados" : texto;
        }

        public static string TextoEquipo(string aprobador)
            => string.Equals(aprobador?.Trim(), APROBADOR_TELEFONO, StringComparison.OrdinalIgnoreCase) ? EQUIPO_TELEFONO
               : string.IsNullOrWhiteSpace(aprobador) ? string.Empty : EQUIPO_CALLE;

        /// <summary>Si una fila pasa los filtros. Nivel: cualquiera de los que toca (el actual o el propuesto). Búsqueda: número o nombre.</summary>
        public static bool Pasa(string cliente, string nombre, string vendedor, string aprobador, IEnumerable<string> niveles,
            string nivelFiltro, string equipoFiltro, string vendedorFiltro, string busqueda)
        {
            if (!EsTodos(nivelFiltro) && !(niveles ?? Enumerable.Empty<string>()).Any(n => string.Equals(n?.Trim(), nivelFiltro.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
            if (!EsTodos(equipoFiltro) && !string.Equals(TextoEquipo(aprobador), equipoFiltro.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (!EsTodos(vendedorFiltro) && !string.Equals(vendedor?.Trim(), vendedorFiltro.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string b = busqueda?.Trim();
            if (string.IsNullOrEmpty(b))
            {
                return true;
            }
            return string.Equals(cliente?.Trim(), b, StringComparison.OrdinalIgnoreCase)
                || (cliente?.Trim().StartsWith(b, StringComparison.OrdinalIgnoreCase) ?? false)
                || (nombre?.IndexOf(b, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
        }

        private static bool EsTodos(string filtro) => string.IsNullOrWhiteSpace(filtro) || string.Equals(filtro.Trim(), TODOS, StringComparison.OrdinalIgnoreCase);

        /// <summary>«Va a aprobar 3 propuestas:» con una línea por propuesta (hasta 15; el resto, «y N más»).</summary>
        public static string TextoConfirmacion(string verbo, IReadOnlyList<FilaPropuestaClub> filas)
        {
            int n = filas?.Count ?? 0;
            var texto = new StringBuilder(n == 1 ? $"Va a {verbo} esta propuesta:" : $"Va a {verbo} {n} propuestas:");
            foreach (FilaPropuestaClub f in (filas ?? Array.Empty<FilaPropuestaClub>()).Take(15))
            {
                texto.Append("\r\n• ").Append(f.ClienteYNombre).Append(": ").Append(f.Motivo);
            }
            if (n > 15)
            {
                texto.Append($"\r\n… y {n - 15} más.");
            }
            return texto.ToString();
        }

        /// <summary>El resumen tras aprobar o rechazar varias: cuántas sí y, de las que no, el texto de la API de cada una.</summary>
        public static string TextoResultado(string participio, int hechas, IReadOnlyList<string> fallos)
        {
            int total = hechas + (fallos?.Count ?? 0);
            if (fallos == null || fallos.Count == 0)
            {
                return hechas == 1 ? $"Propuesta {participio}." : $"{hechas} propuestas {participio}s.";
            }
            var texto = new StringBuilder(hechas == 0 ? $"No se ha podido hacer ninguna de las {total}:" : $"{participio.Substring(0, 1).ToUpperInvariant()}{participio.Substring(1)}s {hechas} de {total}. No se han podido:");
            foreach (string fallo in fallos)
            {
                texto.Append("\r\n• ").Append(fallo);
            }
            return texto.ToString();
        }
    }

    /// <summary>NestoAPI#918: una propuesta en la lista, con la casilla para hacerla en bloque.</summary>
    public class FilaPropuestaClub : ObservableObject
    {
        public FilaPropuestaClub(PropuestaClubModel propuesta)
        {
            Propuesta = propuesta ?? throw new ArgumentNullException(nameof(propuesta));
        }

        public PropuestaClubModel Propuesta { get; }
        public int Id => Propuesta.Id;
        public string Cliente => Propuesta.Cliente?.Trim();
        public string Nombre => Propuesta.Nombre?.Trim();
        public string ClienteYNombre => string.IsNullOrEmpty(Nombre) ? Cliente : $"{Cliente} {Nombre}";
        public string Vendedor => Propuesta.Vendedor?.Trim();
        public string Equipo => ReglasPantallaClub.TextoEquipo(Propuesta.Aprobador);
        public string Tipo => ReglasPantallaClub.TextoTipo(Propuesta.Tipo, Propuesta.Causa);
        public string NivelActual => Propuesta.NivelActual?.Trim();
        public string NivelPropuesto => Propuesta.NivelPropuesto?.Trim();
        public decimal Compras12Meses => Propuesta.Compras12Meses;
        public decimal Minimo => Propuesta.Minimo;
        public decimal? Porcentaje => Propuesta.Porcentaje;
        public int Impagados => Propuesta.Impagados;
        public DateTime? Creada => Propuesta.Creada;
        /// <summary>El texto de la API o, si no viene, el tipo.</summary>
        public string Motivo => string.IsNullOrWhiteSpace(Propuesta.Texto) ? Tipo : Propuesta.Texto.Trim();
        public IEnumerable<string> Niveles => new[] { NivelActual, NivelPropuesto };

        private bool _marcada;
        public bool Marcada { get => _marcada; set => SetProperty(ref _marcada, value); }
    }

    /// <summary>NestoAPI#918: un miembro vigente (de solo lectura).</summary>
    public class FilaMiembroClub
    {
        public FilaMiembroClub(MiembroClubModel miembro)
        {
            Miembro = miembro ?? throw new ArgumentNullException(nameof(miembro));
        }

        public MiembroClubModel Miembro { get; }
        public string Cliente => Miembro.Cliente?.Trim();
        public string Nombre => Miembro.Nombre?.Trim();
        public string Vendedor => Miembro.Vendedor?.Trim();
        public string NombreVendedor => Miembro.NombreVendedor?.Trim();
        public string Equipo => ReglasPantallaClub.TextoEquipo(Miembro.Aprobador);
        public string Nivel => Miembro.Nivel?.Trim();
        public DateTime Desde => Miembro.Desde;
        public decimal Compras12Meses => Miembro.Compras12Meses;
        public decimal Minimo => Miembro.Minimo;
        public decimal? Porcentaje => Miembro.Porcentaje;
        public decimal Falta => Miembro.Falta;
        public bool Suspendido => Miembro.Suspendido;
        public string TextoSuspendido => Miembro.Suspendido ? "Suspendida" : string.Empty;
        public string TextoExcepcion => Miembro.Excepcion ? "Excepción" + (string.IsNullOrWhiteSpace(Miembro.MotivoExcepcion) ? string.Empty : ": " + Miembro.MotivoExcepcion.Trim()) : string.Empty;
        public string AprobadoPor => Miembro.AprobadoPor?.Trim();
        /// <summary>«Por debajo del mínimo» / «Bajo el umbral de salida» / vacío.</summary>
        public string Situacion => Miembro.BajoUmbralSalida ? "Bajo el umbral de salida" : Miembro.ZonaAviso ? "Por debajo del mínimo" : string.Empty;
        public IEnumerable<string> Niveles => new[] { Nivel };
    }

    /// <summary>
    /// NestoAPI#918 corte 3 (Carlos 14/12/26): «Club Oro y Platino». Lista de PROPUESTAS pendientes (aprobar y rechazar, de una en una
    /// o las marcadas), MIEMBROS vigentes (solo lectura) y «Proponer una excepción» (con ensayo). Quién ve qué y quién puede aprobar lo
    /// decide la API (403 con su texto): no hay un «puede aprobar» que leer, así que los botones están para todos.
    /// </summary>
    public class ClubOroPlatinoViewModel : ObservableObject, IReceptorNavegacion
    {
        public const string TITULO = "Club Oro y Platino";
        public const string TITULO_APROBAR = "Aprobar propuestas del club";
        public const string TITULO_RECHAZAR = "Rechazar propuestas del club";
        public const string TITULO_EXCEPCION = "Excepción del club";
        public const string MENSAJE_MOTIVO_VACIO = "Escriba el motivo del rechazo.";
        public const int LONGITUD_MAXIMA_MOTIVO = 500;
        public static readonly string MENSAJE_MOTIVO_LARGO = $"El motivo no puede pasar de {LONGITUD_MAXIMA_MOTIVO} caracteres.";
        public const string PREGUNTA_MOTIVO = "¿Por qué las rechaza? El motivo queda apuntado en cada propuesta. Si rechaza la bajada o la salida de una clienta " +
            "que no llega al mínimo, se mantiene en su nivel como excepción (dentro del tope).";

        private readonly IServicioClubOroPlatino _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly List<FilaPropuestaClub> _propuestas = new List<FilaPropuestaClub>();
        private readonly List<FilaMiembroClub> _miembros = new List<FilaMiembroClub>();
        private string _ensayoExcepcionVigente;

        public ClubOroPlatinoViewModel(IServicioClubOroPlatino servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            CargarCommand = new AsyncRelayCommand(CargarAsync, () => !EstaOcupado);
            AprobarCommand = new AsyncRelayCommand(AprobarAsync, () => !EstaOcupado && Objetivo().Count > 0);
            RechazarCommand = new AsyncRelayCommand(RechazarAsync, () => !EstaOcupado && Objetivo().Count > 0);
            MarcarVisiblesCommand = new RelayCommand(() => Marcar(true), () => PropuestasVisibles.Count > 0);
            DesmarcarCommand = new RelayCommand(() => Marcar(false), () => _propuestas.Any(p => p.Marcada));
            ComprobarExcepcionCommand = new AsyncRelayCommand(ComprobarExcepcionAsync, () => !EstaOcupado && ExcepcionCompleta);
            HacerExcepcionCommand = new AsyncRelayCommand(HacerExcepcionAsync, () => !EstaOcupado && HayEnsayoExcepcionVigente);
        }

        public string Titulo => TITULO;
        public string Empresa { get; set; } = Constantes.Empresas.EMPRESA_DEFECTO;

        public ObservableCollection<FilaPropuestaClub> PropuestasVisibles { get; } = new ObservableCollection<FilaPropuestaClub>();
        public ObservableCollection<FilaMiembroClub> MiembrosVisibles { get; } = new ObservableCollection<FilaMiembroClub>();

        public IReadOnlyList<string> OpcionesNivel { get; } = new[] { ReglasPantallaClub.TODOS, ReglasPantallaClub.PLATINO, ReglasPantallaClub.ORO };
        public IReadOnlyList<string> OpcionesEquipo { get; } = new[] { ReglasPantallaClub.TODOS, ReglasPantallaClub.EQUIPO_CALLE, ReglasPantallaClub.EQUIPO_TELEFONO };
        public ObservableCollection<string> OpcionesVendedor { get; } = new ObservableCollection<string> { ReglasPantallaClub.TODOS };
        public IReadOnlyList<string> NivelesExcepcion { get; } = new[] { ReglasPantallaClub.ORO, ReglasPantallaClub.PLATINO };

        private string _nivelFiltro = ReglasPantallaClub.TODOS;
        public string NivelFiltro { get => _nivelFiltro; set { if (SetProperty(ref _nivelFiltro, value)) { Filtrar(); } } }

        private string _equipoFiltro = ReglasPantallaClub.TODOS;
        public string EquipoFiltro { get => _equipoFiltro; set { if (SetProperty(ref _equipoFiltro, value)) { Filtrar(); } } }

        private string _vendedorFiltro = ReglasPantallaClub.TODOS;
        public string VendedorFiltro { get => _vendedorFiltro; set { if (SetProperty(ref _vendedorFiltro, value ?? ReglasPantallaClub.TODOS)) { Filtrar(); } } }

        private string _busqueda;
        /// <summary>Número de cliente (o su principio) o parte del nombre.</summary>
        public string Busqueda { get => _busqueda; set { if (SetProperty(ref _busqueda, value)) { Filtrar(); } } }

        private FilaPropuestaClub _seleccionada;
        /// <summary>La fila elegida: sin ninguna marcada, las acciones van sobre ella.</summary>
        public FilaPropuestaClub Seleccionada { get => _seleccionada; set { if (SetProperty(ref _seleccionada, value)) { AvisarComandos(); } } }

        private bool _estaOcupado;
        public bool EstaOcupado { get => _estaOcupado; private set { if (SetProperty(ref _estaOcupado, value)) { AvisarComandos(); } } }

        private string _mensaje;
        public string Mensaje { get => _mensaje; set => SetProperty(ref _mensaje, value); }

        private string _avisoClub;
        /// <summary>Arriba, en amarillo: el club apagado, aún no en vigor, sin tablas o sin ningún cálculo.</summary>
        public string AvisoClub { get => _avisoClub; private set { if (SetProperty(ref _avisoClub, value)) { OnPropertyChanged(nameof(HayAvisoClub)); } } }
        public bool HayAvisoClub => !string.IsNullOrWhiteSpace(AvisoClub);

        private string _textoFoto;
        /// <summary>«Cifras del cálculo del 13/12/2026».</summary>
        public string TextoFoto { get => _textoFoto; private set => SetProperty(ref _textoFoto, value); }

        private bool _propuestasLeidas;
        private bool _miembrosLeidos;

        /// <summary>«No hay propuestas pendientes.» (o con estos filtros); null si hay alguna visible o aún no se ha leído.</summary>
        public string TextoSinPropuestas => !_propuestasLeidas || PropuestasVisibles.Count > 0 ? null
            : _propuestas.Count == 0 ? ReglasPantallaClub.SIN_PROPUESTAS : ReglasPantallaClub.SIN_PROPUESTAS_FILTRO;
        public bool HayTextoSinPropuestas => TextoSinPropuestas != null;
        public string TextoSinMiembros => !_miembrosLeidos || MiembrosVisibles.Count > 0 ? null
            : _miembros.Count == 0 ? ReglasPantallaClub.SIN_MIEMBROS : ReglasPantallaClub.SIN_MIEMBROS_FILTRO;
        public bool HayTextoSinMiembros => TextoSinMiembros != null;

        public string ResumenPropuestas
        {
            get
            {
                int marcadas = _propuestas.Count(p => p.Marcada);
                string texto = PropuestasVisibles.Count == 1 ? "1 propuesta pendiente" : $"{PropuestasVisibles.Count} propuestas pendientes";
                if (PropuestasVisibles.Count != _propuestas.Count)
                {
                    texto += $" (de {_propuestas.Count})";
                }
                return marcadas == 0 ? texto : texto + $" · {marcadas} marcada{(marcadas == 1 ? string.Empty : "s")}";
            }
        }

        public string ResumenMiembros
        {
            get
            {
                int platino = MiembrosVisibles.Count(m => string.Equals(m.Nivel, ReglasPantallaClub.PLATINO, StringComparison.OrdinalIgnoreCase));
                int oro = MiembrosVisibles.Count(m => string.Equals(m.Nivel, ReglasPantallaClub.ORO, StringComparison.OrdinalIgnoreCase));
                int suspendidas = MiembrosVisibles.Count(m => m.Suspendido);
                return $"Platino: {platino} · Oro: {oro}" + (suspendidas > 0 ? $" · suspendidas: {suspendidas}" : string.Empty);
            }
        }

        /// <summary>El texto de los botones: «Aprobar (3)» con marcadas; «Aprobar» sobre la elegida.</summary>
        public string TextoAprobar => _propuestas.Any(p => p.Marcada) ? $"Aprobar las marcadas ({Objetivo().Count})" : "Aprobar";
        public string TextoRechazar => _propuestas.Any(p => p.Marcada) ? $"Rechazar las marcadas ({Objetivo().Count})" : "Rechazar…";

        public IAsyncRelayCommand CargarCommand { get; }
        public IAsyncRelayCommand AprobarCommand { get; }
        public IAsyncRelayCommand RechazarCommand { get; }
        public IRelayCommand MarcarVisiblesCommand { get; }
        public IRelayCommand DesmarcarCommand { get; }
        public IAsyncRelayCommand ComprobarExcepcionCommand { get; }
        public IAsyncRelayCommand HacerExcepcionCommand { get; }

        public void AlLlegar(ParametrosNavegacion parametros)
        {
            if (!EstaOcupado)
            {
                _ = CargarAsync();
            }
        }

        public async Task CargarAsync()
        {
            if (_servicio == null)
            {
                return;
            }
            Mensaje = null;
            EstaOcupado = true;
            var errores = new List<string>();
            string avisoNoVigente = null;
            string avisoApi = null;
            DateTime? foto = null;
            try
            {
                try
                {
                    ListadoPropuestasClubModel listado = await _servicio.LeerPropuestas(Empresa).ConfigureAwait(true);
                    PonerPropuestas(listado?.Pendientes);
                    avisoApi = listado?.Aviso;
                    foto = listado?.FotoFecha;
                    _propuestasLeidas = true;
                }
                catch (Exception ex)
                {
                    PonerPropuestas(null);
                    _propuestasLeidas = false;
                    errores.Add(TextoError(ex, "No se han podido leer las propuestas"));
                }
                try
                {
                    ListadoMiembrosClubModel miembros = await _servicio.LeerMiembros(Empresa).ConfigureAwait(true);
                    PonerMiembros(miembros?.Miembros);
                    avisoNoVigente = miembros == null ? null : ReglasPantallaClub.TextoNoVigente(miembros.Vigente, miembros.MotivoNoVigente);
                    avisoApi ??= miembros?.Aviso;
                    foto ??= miembros?.FotoFecha;
                    _miembrosLeidos = true;
                }
                catch (Exception ex)
                {
                    PonerMiembros(null);
                    _miembrosLeidos = false;
                    string error = TextoError(ex, "No se han podido leer los miembros");
                    if (!errores.Contains(error))
                    {
                        errores.Add(error);
                    }
                }
            }
            finally
            {
                EstaOcupado = false;
            }
            AvisoClub = ReglasPantallaClub.AvisoArriba(avisoNoVigente, avisoApi);
            TextoFoto = foto.HasValue ? $"Cifras del cálculo del {foto.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : null;
            Filtrar();
            if (errores.Count > 0)
            {
                Mensaje = string.Join("\r\n", errores);
            }
        }

        private void PonerPropuestas(IEnumerable<PropuestaClubModel> leidas)
        {
            foreach (FilaPropuestaClub f in _propuestas)
            {
                f.PropertyChanged -= AlCambiarFila;
            }
            _propuestas.Clear();
            foreach (PropuestaClubModel p in (leidas ?? Enumerable.Empty<PropuestaClubModel>()).Where(p => p != null))
            {
                var fila = new FilaPropuestaClub(p);
                fila.PropertyChanged += AlCambiarFila;
                _propuestas.Add(fila);
            }
        }

        private void PonerMiembros(IEnumerable<MiembroClubModel> leidos)
        {
            _miembros.Clear();
            _miembros.AddRange((leidos ?? Enumerable.Empty<MiembroClubModel>()).Where(m => m != null).Select(m => new FilaMiembroClub(m)));
        }

        private void AlCambiarFila(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(FilaPropuestaClub.Marcada))
            {
                AvisarComandos();
            }
        }

        /// <summary>Aplica los filtros a las dos listas (sin volver a leer). Lo marcado que deja de verse se desmarca: nunca se aprueba lo que no se ve.</summary>
        internal void Filtrar()
        {
            int? elegida = Seleccionada?.Id;
            RellenarVendedores();
            PropuestasVisibles.Clear();
            foreach (FilaPropuestaClub f in _propuestas)
            {
                if (ReglasPantallaClub.Pasa(f.Cliente, f.Nombre, f.Vendedor, f.Propuesta.Aprobador, f.Niveles, NivelFiltro, EquipoFiltro, VendedorFiltro, Busqueda))
                {
                    PropuestasVisibles.Add(f);
                }
                else
                {
                    f.Marcada = false;
                }
            }
            MiembrosVisibles.Clear();
            foreach (FilaMiembroClub m in _miembros)
            {
                if (ReglasPantallaClub.Pasa(m.Cliente, m.Nombre, m.Vendedor, m.Miembro.Aprobador, m.Niveles, NivelFiltro, EquipoFiltro, VendedorFiltro, Busqueda))
                {
                    MiembrosVisibles.Add(m);
                }
            }
            Seleccionada = elegida.HasValue ? PropuestasVisibles.FirstOrDefault(p => p.Id == elegida.Value) : null;
            OnPropertyChanged(nameof(TextoSinPropuestas));
            OnPropertyChanged(nameof(HayTextoSinPropuestas));
            OnPropertyChanged(nameof(TextoSinMiembros));
            OnPropertyChanged(nameof(HayTextoSinMiembros));
            OnPropertyChanged(nameof(ResumenMiembros));
            AvisarComandos();
        }

        private void RellenarVendedores()
        {
            var vendedores = _propuestas.Select(p => p.Vendedor).Concat(_miembros.Select(m => m.Vendedor))
                .Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
            var deseadas = new List<string> { ReglasPantallaClub.TODOS };
            deseadas.AddRange(vendedores);
            if (!string.IsNullOrWhiteSpace(VendedorFiltro) && !deseadas.Contains(VendedorFiltro, StringComparer.OrdinalIgnoreCase))
            {
                deseadas.Add(VendedorFiltro); // el elegido no se pierde aunque ya no tenga filas
            }
            if (deseadas.SequenceEqual(OpcionesVendedor))
            {
                return;
            }
            string elegido = VendedorFiltro;
            OpcionesVendedor.Clear();
            foreach (string v in deseadas)
            {
                OpcionesVendedor.Add(v);
            }
            _vendedorFiltro = elegido;
            OnPropertyChanged(nameof(VendedorFiltro));
        }

        private void Marcar(bool marcar)
        {
            foreach (FilaPropuestaClub f in marcar ? PropuestasVisibles.ToList() : _propuestas)
            {
                f.Marcada = marcar;
            }
            AvisarComandos();
        }

        /// <summary>Sobre qué se aprueba o rechaza: las marcadas que se ven; sin ninguna, la elegida.</summary>
        internal IReadOnlyList<FilaPropuestaClub> Objetivo()
        {
            List<FilaPropuestaClub> marcadas = PropuestasVisibles.Where(p => p.Marcada).ToList();
            if (marcadas.Count > 0)
            {
                return marcadas;
            }
            return Seleccionada != null && PropuestasVisibles.Contains(Seleccionada) ? new[] { Seleccionada } : Array.Empty<FilaPropuestaClub>();
        }

        private async Task AprobarAsync()
        {
            IReadOnlyList<FilaPropuestaClub> filas = Objetivo();
            if (filas.Count == 0 || _dialogos == null)
            {
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO_APROBAR, ReglasPantallaClub.TextoConfirmacion("aprobar", filas) + "\r\n\r\n¿Desea continuar?", true))
            {
                return;
            }
            await Resolver(filas, f => _servicio.Aprobar(f.Id), "aprobada").ConfigureAwait(true);
        }

        private async Task RechazarAsync()
        {
            IReadOnlyList<FilaPropuestaClub> filas = Objetivo();
            if (filas.Count == 0 || _dialogos == null)
            {
                return;
            }
            string motivo = PedirMotivo(ReglasPantallaClub.TextoConfirmacion("rechazar", filas) + "\r\n\r\n" + PREGUNTA_MOTIVO);
            if (motivo == null)
            {
                return;
            }
            await Resolver(filas, f => _servicio.Rechazar(f.Id, motivo), "rechazada").ConfigureAwait(true);
        }

        /// <summary>Una llamada por propuesta (la API resuelve cada una en su transacción); los errores se juntan y se enseñan tal cual; después se vuelve a leer.</summary>
        private async Task Resolver(IReadOnlyList<FilaPropuestaClub> filas, Func<FilaPropuestaClub, Task<ResultadoCambioClubModel>> accion, string participio)
        {
            EstaOcupado = true;
            int hechas = 0;
            var fallos = new List<string>();
            try
            {
                foreach (FilaPropuestaClub fila in filas)
                {
                    try
                    {
                        await accion(fila).ConfigureAwait(true);
                        hechas++;
                    }
                    catch (Exception ex)
                    {
                        fallos.Add(filas.Count == 1 ? TextoError(ex, "No se ha podido hacer") : $"{fila.ClienteYNombre}: {TextoError(ex, "error")}");
                    }
                }
            }
            finally
            {
                EstaOcupado = false;
            }
            await CargarAsync().ConfigureAwait(true);
            if (fallos.Count == 0)
            {
                Mensaje = ReglasPantallaClub.TextoResultado(participio, hechas, fallos);
            }
            else
            {
                string texto = filas.Count == 1 ? fallos[0] : ReglasPantallaClub.TextoResultado(participio, hechas, fallos);
                _dialogos.ShowError(texto);
                Mensaje = texto;
            }
        }

        private string PedirMotivo(string pregunta)
        {
            while (true)
            {
                string texto = _dialogos.GetText(TITULO_RECHAZAR, pregunta);
                if (texto == null)
                {
                    return null;
                }
                texto = texto.Trim();
                if (texto.Length == 0)
                {
                    _dialogos.ShowError(MENSAJE_MOTIVO_VACIO);
                    continue;
                }
                if (texto.Length > LONGITUD_MAXIMA_MOTIVO)
                {
                    _dialogos.ShowError(MENSAJE_MOTIVO_LARGO);
                    continue;
                }
                return texto;
            }
        }

        // ------------------------------------------------------------------------------------------------ Excepción a mano

        private string _excepcionCliente;
        public string ExcepcionCliente { get => _excepcionCliente; set { if (SetProperty(ref _excepcionCliente, value)) { AlCambiarExcepcion(); } } }

        private string _excepcionNivel = ReglasPantallaClub.ORO;
        public string ExcepcionNivel { get => _excepcionNivel; set { if (SetProperty(ref _excepcionNivel, value)) { AlCambiarExcepcion(); } } }

        private string _excepcionMotivo;
        public string ExcepcionMotivo { get => _excepcionMotivo; set { if (SetProperty(ref _excepcionMotivo, value)) { AlCambiarExcepcion(); } } }

        private string _resultadoExcepcion;
        /// <summary>Lo que dice la API del ensayo o de la excepción hecha (también sus 403/409, tal cual).</summary>
        public string ResultadoExcepcion { get => _resultadoExcepcion; private set => SetProperty(ref _resultadoExcepcion, value); }

        private bool _resultadoExcepcionEsError;
        public bool ResultadoExcepcionEsError { get => _resultadoExcepcionEsError; private set => SetProperty(ref _resultadoExcepcionEsError, value); }

        public bool ExcepcionCompleta => !string.IsNullOrWhiteSpace(ExcepcionCliente) && !string.IsNullOrWhiteSpace(ExcepcionNivel) && !string.IsNullOrWhiteSpace(ExcepcionMotivo);

        /// <summary>«Hacer la excepción» solo tras un ensayo bueno de estos mismos datos.</summary>
        public bool HayEnsayoExcepcionVigente => _ensayoExcepcionVigente != null && _ensayoExcepcionVigente == ClaveExcepcion();

        private string ClaveExcepcion() => $"{ExcepcionCliente?.Trim()}|{ExcepcionNivel?.Trim()}|{ExcepcionMotivo?.Trim()}";

        private void AlCambiarExcepcion()
        {
            OnPropertyChanged(nameof(ExcepcionCompleta));
            OnPropertyChanged(nameof(HayEnsayoExcepcionVigente));
            AvisarComandos();
        }

        private async Task ComprobarExcepcionAsync()
        {
            if (!ExcepcionCompleta || _servicio == null)
            {
                return;
            }
            string clave = ClaveExcepcion();
            _ensayoExcepcionVigente = null;
            EstaOcupado = true;
            try
            {
                ResultadoCambioClubModel r = await _servicio.Excepcion(Empresa, ExcepcionCliente, ExcepcionNivel, ExcepcionMotivo, true).ConfigureAwait(true);
                ResultadoExcepcion = r?.Mensaje?.Trim();
                ResultadoExcepcionEsError = false;
                _ensayoExcepcionVigente = clave;
            }
            catch (Exception ex)
            {
                ResultadoExcepcion = TextoError(ex, "No se ha podido comprobar");
                ResultadoExcepcionEsError = true;
            }
            finally
            {
                EstaOcupado = false;
                AlCambiarExcepcion();
            }
        }

        private async Task HacerExcepcionAsync()
        {
            if (!HayEnsayoExcepcionVigente || _dialogos == null)
            {
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO_EXCEPCION,
                $"Va a hacer {ExcepcionCliente.Trim()} socia {ExcepcionNivel} como excepción, con el motivo «{ExcepcionMotivo.Trim()}». ¿Desea continuar?", true))
            {
                return;
            }
            bool hecha = false;
            EstaOcupado = true;
            try
            {
                ResultadoCambioClubModel r = await _servicio.Excepcion(Empresa, ExcepcionCliente, ExcepcionNivel, ExcepcionMotivo, false).ConfigureAwait(true);
                ResultadoExcepcion = r?.Mensaje?.Trim();
                ResultadoExcepcionEsError = false;
                hecha = true;
            }
            catch (Exception ex)
            {
                ResultadoExcepcion = TextoError(ex, "No se ha podido hacer la excepción");
                ResultadoExcepcionEsError = true;
            }
            finally
            {
                _ensayoExcepcionVigente = null;
                EstaOcupado = false;
                AlCambiarExcepcion();
            }
            if (hecha)
            {
                string texto = ResultadoExcepcion;
                await CargarAsync().ConfigureAwait(true);
                Mensaje = texto;
            }
        }

        private static string TextoError(Exception ex, string queFallo) => ex is ApiRepartoException ? ex.Message : $"{queFallo}: {ex.Message}";

        private void AvisarComandos()
        {
            OnPropertyChanged(nameof(ResumenPropuestas));
            OnPropertyChanged(nameof(TextoAprobar));
            OnPropertyChanged(nameof(TextoRechazar));
            CargarCommand?.NotifyCanExecuteChanged();
            AprobarCommand?.NotifyCanExecuteChanged();
            RechazarCommand?.NotifyCanExecuteChanged();
            MarcarVisiblesCommand?.NotifyCanExecuteChanged();
            DesmarcarCommand?.NotifyCanExecuteChanged();
            ComprobarExcepcionCommand?.NotifyCanExecuteChanged();
            HacerExcepcionCommand?.NotifyCanExecuteChanged();
        }
    }
}

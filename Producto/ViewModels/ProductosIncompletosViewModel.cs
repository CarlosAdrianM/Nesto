using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto.ViewModels
{
    /// <summary>
    /// Nesto#653 (gemela de NestoAPI#902): «Unidades incompletas» (Productos › Almacén; menú lateral Almacén y envíos › Almacén). Las unidades
    /// de las que se ha sacado una pieza sin que sea un inventario: el listado (vivas o todas, por almacén y producto) con el valor inmovilizado
    /// a PVP, y sobre una ficha viva «Completar», «Dar de baja» y «Reimprimir etiqueta». «Sacar una pieza» da de alta una ficha nueva. Todo con
    /// ensayo primero y «Confirmar» después. Permisos y validaciones, de la API (sus mensajes tal cual, de usted): Nesto no los repite.
    /// </summary>
    public class ProductosIncompletosViewModel : ObservableObject, IReceptorNavegacion
    {
        public const string NOMBRE_VISTA = "ProductosIncompletosView";
        public const string TITULO = "Unidades incompletas";
        public const string TODOS = "Todos";
        public const string ACCION_COMPLETAR = "Completar";
        public const string ACCION_BAJA = "Baja";
        public const string MENSAJE_SIN_FICHAS = "No hay ninguna unidad incompleta con estos filtros.";
        public const string MENSAJE_FALTA_DONANTE = "Escriba la referencia o lea el código de barras del producto del que sale la pieza.";
        public const string MENSAJE_FALTA_PIEZA = "Escriba o lea la pieza que se saca (o elija una de las que ya se han sacado otras veces).";
        public const string MENSAJE_CANTIDAD = "La cantidad tiene que ser un número mayor que cero.";
        public const string MENSAJE_PEDIDO = "El pedido tiene que ser un número (o déjelo en blanco).";
        public const string MENSAJE_FALTA_MOTIVO = "Escriba el motivo de la baja.";
        public const string MENSAJE_COMPROBAR_OTRA_VEZ = "Pulse «Comprobar» otra vez y, si está bien, «Confirmar».";
        public const int LONGITUD_MOTIVO = 500;

        private readonly IServicioProductosIncompletos _servicio;
        private readonly IServicioProducto _productos;
        private readonly IServicioDialogos _dialogos;
        private readonly IConfiguracion _configuracion;
        private int? _idAElegir;
        private bool _almacenDelUsuarioLeido;

        private ResultadoProductoIncompleto _ensayoSacar;
        private Guid? _claveSacar;
        private ResultadoProductoIncompleto _ensayoFicha;

        public ProductosIncompletosViewModel(IServicioProductosIncompletos servicio, IServicioProducto productos, IServicioDialogos dialogos, IConfiguracion configuracion)
        {
            _servicio = servicio;
            _productos = productos;
            _dialogos = dialogos;
            _configuracion = configuracion;

            CargarCommand = new AsyncRelayCommand(CargarAsync, () => !EstaOcupado);
            EmpezarCompletarCommand = new RelayCommand(() => EmpezarAccion(ACCION_COMPLETAR), () => HayFichaViva && !EstaOcupado && !EnSacar);
            EmpezarBajaCommand = new RelayCommand(() => EmpezarAccion(ACCION_BAJA), () => HayFichaViva && !EstaOcupado && !EnSacar);
            ReimprimirEtiquetaCommand = new AsyncRelayCommand(ReimprimirEtiquetaAsync, () => HayFichaViva && !EstaOcupado);
            ComprobarFichaCommand = new AsyncRelayCommand(ComprobarFichaAsync, () => AccionFicha != null && !EstaOcupado);
            ConfirmarFichaCommand = new AsyncRelayCommand(ConfirmarFichaAsync, () => HayEnsayoFicha && !EstaOcupado);
            CancelarFichaCommand = new RelayCommand(CancelarAccion, () => AccionFicha != null && !EstaOcupado);

            EmpezarSacarCommand = new RelayCommand(EmpezarSacar, () => !EnSacar && AccionFicha == null && !EstaOcupado);
            BuscarDonanteCommand = new AsyncRelayCommand(BuscarDonanteAsync, () => EnSacar && !EstaOcupado);
            ComprobarSacarCommand = new AsyncRelayCommand(ComprobarSacarAsync, () => EnSacar && !EstaOcupado);
            ConfirmarSacarCommand = new AsyncRelayCommand(ConfirmarSacarAsync, () => HayEnsayoSacar && !EstaOcupado);
            CancelarSacarCommand = new RelayCommand(CancelarSacar, () => EnSacar && !EstaOcupado);
        }

        public string Titulo => TITULO;
        public string Ayuda => "Las unidades de las que se ha sacado una pieza (no cuentan como disponibles). Sobre una viva: «Completar» cuando llega la pieza, " +
            "«Dar de baja» si no tiene arreglo y «Reimprimir etiqueta». «Sacar una pieza» aparta la unidad e imprime su etiqueta. Siempre «Comprobar» y después «Confirmar».";

        /// <summary>Quién ve el botón (Almacén, Compras, Tiendas, Dirección e Informática); lo demás lo decide la API.</summary>
        public static bool PuedeUsarProductosIncompletos(IConfiguracion configuracion)
            => configuracion != null
                && (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)
                    || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)
                    || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)
                    || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
                    || configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA));

        public IAsyncRelayCommand CargarCommand { get; }
        public IRelayCommand EmpezarCompletarCommand { get; }
        public IRelayCommand EmpezarBajaCommand { get; }
        public IAsyncRelayCommand ReimprimirEtiquetaCommand { get; }
        public IAsyncRelayCommand ComprobarFichaCommand { get; }
        public IAsyncRelayCommand ConfirmarFichaCommand { get; }
        public IRelayCommand CancelarFichaCommand { get; }
        public IRelayCommand EmpezarSacarCommand { get; }
        public IAsyncRelayCommand BuscarDonanteCommand { get; }
        public IAsyncRelayCommand ComprobarSacarCommand { get; }
        public IAsyncRelayCommand ConfirmarSacarCommand { get; }
        public IRelayCommand CancelarSacarCommand { get; }

        public List<string> AlmacenesFiltro { get; } = new List<string> { TODOS, Constantes.Almacenes.ALMACEN_ALGETE, Constantes.Almacenes.ALMACEN_REINA, Constantes.Almacenes.ALMACEN_ALCOBENDAS };
        public List<string> AlmacenesSacar { get; } = new List<string>(Constantes.Almacenes.ALMACENES_STOCK);

        #region Listado

        private bool _soloVivas = true;
        public bool SoloVivas { get => _soloVivas; set { if (SetProperty(ref _soloVivas, value)) _ = CargarAsync(); } }

        private string _filtroAlmacen = TODOS;
        public string FiltroAlmacen { get => _filtroAlmacen; set { if (SetProperty(ref _filtroAlmacen, value)) _ = CargarAsync(); } }

        private string _filtroProducto;
        /// <summary>Referencia del donante (se aplica con «Actualizar» o Intro).</summary>
        public string FiltroProducto { get => _filtroProducto; set => SetProperty(ref _filtroProducto, value); }

        private ObservableCollection<ProductoIncompleto> _fichas = new ObservableCollection<ProductoIncompleto>();
        public ObservableCollection<ProductoIncompleto> Fichas { get => _fichas; private set => SetProperty(ref _fichas, value); }

        private ProductoIncompleto _fichaSeleccionada;
        public ProductoIncompleto FichaSeleccionada
        {
            get => _fichaSeleccionada;
            set
            {
                if (SetProperty(ref _fichaSeleccionada, value))
                {
                    CancelarAccion();
                    OnPropertyChanged(nameof(HayFichaViva));
                    Notificar();
                }
            }
        }

        public bool HayFichaViva => FichaSeleccionada?.EstaViva == true;

        private string _textoTotales;
        public string TextoTotales { get => _textoTotales; private set => SetProperty(ref _textoTotales, value); }

        /// <summary>PURA. «2 unidades incompletas, 1.234,00 € inmovilizados a PVP (3 fichas).»</summary>
        public static string Totales(ListadoProductosIncompletos listado)
        {
            if (listado == null || (listado.Fichas?.Count ?? 0) == 0)
            {
                return MENSAJE_SIN_FICHAS;
            }
            int fichas = listado.Fichas.Count;
            string unidades = listado.UnidadesIncompletas == 1 ? "1 unidad incompleta" : $"{listado.UnidadesIncompletas} unidades incompletas";
            return $"{unidades}, {listado.ValorPvp.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € inmovilizados a PVP ({fichas} {(fichas == 1 ? "ficha" : "fichas")}).";
        }

        #endregion

        #region Completar o dar de baja una ficha viva

        private string _accionFicha;
        /// <summary>«Completar», «Baja» o null.</summary>
        public string AccionFicha
        {
            get => _accionFicha;
            private set
            {
                if (SetProperty(ref _accionFicha, value))
                {
                    OnPropertyChanged(nameof(EnCompletar));
                    OnPropertyChanged(nameof(EnBaja));
                    OnPropertyChanged(nameof(ConHuecoCompletar));
                    OnPropertyChanged(nameof(TextoAccionFicha));
                    Notificar();
                }
            }
        }

        public bool EnCompletar => AccionFicha == ACCION_COMPLETAR;
        public bool EnBaja => AccionFicha == ACCION_BAJA;

        /// <summary>En Algete se puede decir el hueco de donde sale la pieza que llega (si no, lo busca la API).</summary>
        public bool ConHuecoCompletar => EnCompletar && EsAlgete(FichaSeleccionada?.Almacen);

        public string TextoAccionFicha => FichaSeleccionada == null || AccionFicha == null
            ? null
            : EnCompletar
                ? $"Completar {FichaSeleccionada.ProductoDonante?.Trim()} {SerieTexto(FichaSeleccionada.NumeroSerie)}con {FichaSeleccionada.TextoPieza}"
                : $"Dar de baja {FichaSeleccionada.ProductoDonante?.Trim()} {SerieTexto(FichaSeleccionada.NumeroSerie)}({FichaSeleccionada.NombreDonante?.Trim()})";

        private string _pasilloCompletar;
        public string PasilloCompletar { get => _pasilloCompletar; set { if (SetProperty(ref _pasilloCompletar, value)) OlvidarEnsayoFicha(); } }
        private string _filaCompletar;
        public string FilaCompletar { get => _filaCompletar; set { if (SetProperty(ref _filaCompletar, value)) OlvidarEnsayoFicha(); } }
        private string _columnaCompletar;
        public string ColumnaCompletar { get => _columnaCompletar; set { if (SetProperty(ref _columnaCompletar, value)) OlvidarEnsayoFicha(); } }
        private string _comentarioCompletar;
        public string ComentarioCompletar { get => _comentarioCompletar; set { if (SetProperty(ref _comentarioCompletar, value)) OlvidarEnsayoFicha(); } }
        private string _motivoBaja;
        public string MotivoBaja { get => _motivoBaja; set { if (SetProperty(ref _motivoBaja, value)) OlvidarEnsayoFicha(); } }

        public bool HayEnsayoFicha => _ensayoFicha != null && AccionFicha != null;

        private string _resultadoFicha;
        /// <summary>Lo que dice el ensayo (o el resultado) de completar o dar de baja.</summary>
        public string ResultadoFicha { get => _resultadoFicha; private set => SetProperty(ref _resultadoFicha, value); }

        #endregion

        #region Sacar una pieza

        private bool _enSacar;
        public bool EnSacar
        {
            get => _enSacar;
            private set
            {
                if (SetProperty(ref _enSacar, value))
                {
                    Notificar();
                }
            }
        }

        private string _almacenSacar = Constantes.Almacenes.ALMACEN_ALGETE;
        public string AlmacenSacar
        {
            get => _almacenSacar;
            set
            {
                if (SetProperty(ref _almacenSacar, value))
                {
                    OnPropertyChanged(nameof(ConHuecoDonante));
                    OlvidarEnsayoSacar();
                }
            }
        }

        /// <summary>En Algete se puede decir de qué hueco sale la unidad (si no, la API propone uno).</summary>
        public bool ConHuecoDonante => EsAlgete(AlmacenSacar);

        private string _donanteTexto;
        /// <summary>Lo escrito o leído del donante (referencia o código de barras).</summary>
        public string DonanteTexto
        {
            get => _donanteTexto;
            set
            {
                if (SetProperty(ref _donanteTexto, value))
                {
                    if (!string.Equals(value?.Trim(), Donante?.Producto?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        Donante = null;
                    }
                    OlvidarEnsayoSacar();
                }
            }
        }

        private ProductoDTO _donante;
        /// <summary>El donante ya encontrado (con su nombre).</summary>
        public ProductoDTO Donante
        {
            get => _donante;
            private set
            {
                if (SetProperty(ref _donante, value))
                {
                    OnPropertyChanged(nameof(NombreDonante));
                    if (value == null)
                    {
                        PiezasPropuestas = new List<PiezaSacada>();
                    }
                }
            }
        }

        public string NombreDonante => Donante?.Nombre?.Trim();

        private List<PiezaSacada> _piezasPropuestas = new List<PiezaSacada>();
        /// <summary>Lo que ya se ha sacado alguna vez de este donante (solo se propone: se puede sacar cualquier producto).</summary>
        public List<PiezaSacada> PiezasPropuestas
        {
            get => _piezasPropuestas;
            private set
            {
                if (SetProperty(ref _piezasPropuestas, value ?? new List<PiezaSacada>()))
                {
                    OnPropertyChanged(nameof(HayPiezasPropuestas));
                }
            }
        }

        public bool HayPiezasPropuestas => PiezasPropuestas.Count > 0;

        private PiezaSacada _piezaPropuesta;
        public PiezaSacada PiezaPropuesta
        {
            get => _piezaPropuesta;
            set
            {
                if (SetProperty(ref _piezaPropuesta, value) && value != null)
                {
                    PiezaTexto = value.Pieza?.Trim();
                }
            }
        }

        private string _piezaTexto;
        public string PiezaTexto { get => _piezaTexto; set { if (SetProperty(ref _piezaTexto, value)) OlvidarEnsayoSacar(); } }

        private string _numeroSerie;
        public string NumeroSerie { get => _numeroSerie; set { if (SetProperty(ref _numeroSerie, value)) OlvidarEnsayoSacar(); } }

        private string _pasilloDonante;
        public string PasilloDonante { get => _pasilloDonante; set { if (SetProperty(ref _pasilloDonante, value)) OlvidarEnsayoSacar(); } }
        private string _filaDonante;
        public string FilaDonante { get => _filaDonante; set { if (SetProperty(ref _filaDonante, value)) OlvidarEnsayoSacar(); } }
        private string _columnaDonante;
        public string ColumnaDonante { get => _columnaDonante; set { if (SetProperty(ref _columnaDonante, value)) OlvidarEnsayoSacar(); } }

        private string _cantidadTexto = "1";
        public string CantidadTexto { get => _cantidadTexto; set { if (SetProperty(ref _cantidadTexto, value)) OlvidarEnsayoSacar(); } }

        private string _pedidoTexto;
        public string PedidoTexto { get => _pedidoTexto; set { if (SetProperty(ref _pedidoTexto, value)) OlvidarEnsayoSacar(); } }

        private string _comentarioSacar;
        public string ComentarioSacar { get => _comentarioSacar; set { if (SetProperty(ref _comentarioSacar, value)) OlvidarEnsayoSacar(); } }

        private string _huecoDestino;
        public string HuecoDestino { get => _huecoDestino; set { if (SetProperty(ref _huecoDestino, value)) OlvidarEnsayoSacar(); } }

        public bool HayEnsayoSacar => _ensayoSacar != null && EnSacar;

        /// <summary>La clave de la operación de sacar que se está confirmando (un reintento manda la misma).</summary>
        public Guid? ClaveSacar => _claveSacar;

        private string _resultadoSacar;
        /// <summary>Lo que dice el ensayo de sacar la pieza (hueco, lo que se apunta…).</summary>
        public string ResultadoSacar { get => _resultadoSacar; private set => SetProperty(ref _resultadoSacar, value); }

        #endregion

        private string _mensaje;
        public string Mensaje { get => _mensaje; private set => SetProperty(ref _mensaje, value); }

        private bool _hayError;
        public bool HayError { get => _hayError; private set => SetProperty(ref _hayError, value); }

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    Notificar();
                }
            }
        }

        private void Notificar()
        {
            CargarCommand?.NotifyCanExecuteChanged();
            EmpezarCompletarCommand?.NotifyCanExecuteChanged();
            EmpezarBajaCommand?.NotifyCanExecuteChanged();
            ReimprimirEtiquetaCommand?.NotifyCanExecuteChanged();
            ComprobarFichaCommand?.NotifyCanExecuteChanged();
            ConfirmarFichaCommand?.NotifyCanExecuteChanged();
            CancelarFichaCommand?.NotifyCanExecuteChanged();
            EmpezarSacarCommand?.NotifyCanExecuteChanged();
            BuscarDonanteCommand?.NotifyCanExecuteChanged();
            ComprobarSacarCommand?.NotifyCanExecuteChanged();
            ConfirmarSacarCommand?.NotifyCanExecuteChanged();
            CancelarSacarCommand?.NotifyCanExecuteChanged();
        }

        private void Informar(string mensaje, bool error = false)
        {
            Mensaje = mensaje;
            HayError = error && !string.IsNullOrWhiteSpace(mensaje);
        }

        private static bool EsAlgete(string almacen) => string.Equals(almacen?.Trim(), Constantes.Almacenes.ALMACEN_ALGETE, StringComparison.OrdinalIgnoreCase);

        private static string SerieTexto(string serie) => string.IsNullOrWhiteSpace(serie) ? string.Empty : $"nº de serie {serie.Trim()} ";

        /// <summary>PURA. Une el texto principal y los que haya de la API (sin repetir los vacíos).</summary>
        internal static string Juntar(params string[] partes)
            => string.Join(" ", partes.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));

        // ------------------------------------------------------------------ llegar y leer

        /// <summary>Desde la campana (aviso ProductoIncompleto) llega el parámetro «id»: se deja elegida esa ficha.</summary>
        public void AlLlegar(ParametrosNavegacion parametros)
        {
            _idAElegir = LeerEntero(parametros, NotificacionBuzon.PARAMETRO_PRODUCTO_INCOMPLETO_ID);
            LlegadaEnCurso = LlegarAsync();
        }

        /// <summary>Lo que se está leyendo al llegar (los tests lo esperan).</summary>
        internal Task LlegadaEnCurso { get; private set; } = Task.CompletedTask;

        private async Task LlegarAsync()
        {
            await LeerAlmacenDelUsuarioAsync().ConfigureAwait(true);
            await CargarAsync().ConfigureAwait(true);
        }

        private static int? LeerEntero(ParametrosNavegacion parametros, string clave)
        {
            if (parametros == null || !parametros.ContainsKey(clave))
            {
                return null;
            }
            object valor = parametros.GetValue<object>(clave);
            return valor switch
            {
                int i => i,
                string s when int.TryParse(s, out int n) => n,
                _ => null
            };
        }

        /// <summary>Una vez: las tiendas sacan por defecto en su almacén (AlmacénPedidoVta); los demás, en Algete.</summary>
        private async Task LeerAlmacenDelUsuarioAsync()
        {
            if (_almacenDelUsuarioLeido || _configuracion == null)
            {
                return;
            }
            _almacenDelUsuarioLeido = true;
            try
            {
                string almacen = (await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta).ConfigureAwait(true))?.Trim();
                string suyo = AlmacenesSacar.FirstOrDefault(a => string.Equals(a, almacen, StringComparison.OrdinalIgnoreCase));
                if (suyo != null)
                {
                    AlmacenSacar = suyo;
                }
            }
            catch (Exception)
            {
                // Solo es el almacén que sale elegido: se queda Algete
            }
        }

        /// <summary>Lee el listado con los filtros (conserva la ficha elegida si sigue; o la de la campana).</summary>
        public async Task CargarAsync()
        {
            if (EstaOcupado)
            {
                return;
            }
            int? elegida = _idAElegir ?? FichaSeleccionada?.Id;
            string almacen = FiltroAlmacen == TODOS ? null : FiltroAlmacen;
            ListadoProductosIncompletos listado = null;
            await Ocupado(async () => listado = await _servicio.Listar(SoloVivas, almacen, FiltroProducto)).ConfigureAwait(true);
            if (listado == null)
            {
                return;
            }
            List<ProductoIncompleto> fichas = listado.Fichas ?? new List<ProductoIncompleto>();
            if (_idAElegir.HasValue && !fichas.Any(f => f.Id == _idAElegir.Value))
            {
                // La de la campana no entra en los filtros (ya cerrada u otro almacén): se lee sola y se pone arriba
                ProductoIncompleto sola = null;
                int id = _idAElegir.Value;
                await Ocupado(async () => sola = await _servicio.Leer(id)).ConfigureAwait(true);
                if (sola != null)
                {
                    fichas.Insert(0, sola);
                }
            }
            _idAElegir = null;
            Fichas = new ObservableCollection<ProductoIncompleto>(fichas);
            FichaSeleccionada = elegida.HasValue ? Fichas.FirstOrDefault(f => f.Id == elegida.Value) : null;
            TextoTotales = Totales(listado);
        }

        // ------------------------------------------------------------------ completar, baja y etiqueta

        private void EmpezarAccion(string accion)
        {
            if (!HayFichaViva)
            {
                return;
            }
            CancelarAccion();
            AccionFicha = accion;
            Informar(accion == ACCION_COMPLETAR
                ? (ConHuecoCompletar
                    ? "Si sabe de qué hueco sale la pieza, dígalo; si no, la API lo busca. Pulse «Comprobar»."
                    : "Pulse «Comprobar».")
                : "Escriba el motivo de la baja y pulse «Comprobar».");
        }

        private void CancelarAccion()
        {
            AccionFicha = null;
            _pasilloCompletar = _filaCompletar = _columnaCompletar = _comentarioCompletar = _motivoBaja = null;
            OnPropertyChanged(nameof(PasilloCompletar));
            OnPropertyChanged(nameof(FilaCompletar));
            OnPropertyChanged(nameof(ColumnaCompletar));
            OnPropertyChanged(nameof(ComentarioCompletar));
            OnPropertyChanged(nameof(MotivoBaja));
            _ensayoFicha = null;
            ResultadoFicha = null;
            OnPropertyChanged(nameof(HayEnsayoFicha));
            ConfirmarFichaCommand?.NotifyCanExecuteChanged();
        }

        private void OlvidarEnsayoFicha()
        {
            if (_ensayoFicha == null)
            {
                return;
            }
            _ensayoFicha = null;
            ResultadoFicha = null;
            OnPropertyChanged(nameof(HayEnsayoFicha));
            ConfirmarFichaCommand?.NotifyCanExecuteChanged();
        }

        private CompletarProductoIncompletoPeticion PeticionCompletar()
        {
            bool hayHueco = ConHuecoCompletar && !(string.IsNullOrWhiteSpace(PasilloCompletar) && string.IsNullOrWhiteSpace(FilaCompletar) && string.IsNullOrWhiteSpace(ColumnaCompletar));
            return new CompletarProductoIncompletoPeticion
            {
                Pasillo = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(PasilloCompletar) : null,
                Fila = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(FilaCompletar) : null,
                Columna = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(ColumnaCompletar) : null,
                Comentario = string.IsNullOrWhiteSpace(ComentarioCompletar) ? null : ComentarioCompletar.Trim()
            };
        }

        private Task<ResultadoProductoIncompleto> LlamarFicha(int id, bool ensayo)
            => EnCompletar
                ? _servicio.Completar(id, PeticionCompletar(), ensayo)
                : _servicio.Baja(id, MotivoBaja?.Trim(), ensayo);

        /// <summary>El ensayo de completar o dar de baja: la API lo comprueba y dice lo que hará. No escribe nada.</summary>
        public async Task ComprobarFichaAsync()
        {
            ProductoIncompleto ficha = FichaSeleccionada;
            if (AccionFicha == null || ficha == null)
            {
                return;
            }
            if (EnBaja && string.IsNullOrWhiteSpace(MotivoBaja))
            {
                Informar(MENSAJE_FALTA_MOTIVO, true);
                return;
            }
            if (EnBaja && MotivoBaja.Trim().Length > LONGITUD_MOTIVO)
            {
                Informar($"El motivo no puede pasar de {LONGITUD_MOTIVO} caracteres.", true);
                return;
            }
            ResultadoProductoIncompleto resultado = null;
            await Ocupado(async () => resultado = await LlamarFicha(ficha.Id, true)).ConfigureAwait(true);
            if (resultado == null || ficha != FichaSeleccionada)
            {
                return;
            }
            _ensayoFicha = resultado;
            OnPropertyChanged(nameof(HayEnsayoFicha));
            ConfirmarFichaCommand.NotifyCanExecuteChanged();
            ResultadoFicha = TextoResultado(resultado);
            Informar(Juntar("Comprobado: no se ha guardado nada todavía. Revíselo y pulse «Confirmar».", resultado.Mensaje));
        }

        /// <summary>Completar o dar de baja de verdad, con lo comprobado. Un segundo clic no hace nada (está ocupado o ya no hay ensayo).</summary>
        public async Task ConfirmarFichaAsync()
        {
            ProductoIncompleto ficha = FichaSeleccionada;
            if (!HayEnsayoFicha || EstaOcupado || ficha == null)
            {
                return;
            }
            string pregunta = EnCompletar
                ? $"¿Completar {ficha.ProductoDonante?.Trim()} {SerieTexto(ficha.NumeroSerie)}con {ficha.TextoPieza}?"
                : $"¿Dar de baja {ficha.ProductoDonante?.Trim()} {SerieTexto(ficha.NumeroSerie)}? La unidad sale del stock.";
            if (!Preguntar(pregunta))
            {
                return;
            }
            bool completar = EnCompletar;
            ResultadoProductoIncompleto resultado = null;
            bool haCambiado = false;
            _ensayoFicha = null; // un segundo «Confirmar» necesita otro ensayo
            OnPropertyChanged(nameof(HayEnsayoFicha));
            await Ocupado(async () =>
            {
                try
                {
                    resultado = await LlamarFicha(ficha.Id, false);
                }
                catch (ProductosIncompletosApiException ex) when (ex.HaCambiado)
                {
                    haCambiado = true;
                    throw;
                }
            }).ConfigureAwait(true);
            if (haCambiado)
            {
                string error = Mensaje;
                CancelarAccion();
                await CargarAsync().ConfigureAwait(true);
                Informar(error, true);
                return;
            }
            if (resultado == null)
            {
                return; // el error ya está en el mensaje
            }
            string hecho = completar ? $"Completada la ficha {ficha.Id}." : $"Dada de baja la ficha {ficha.Id}.";
            string informe = Juntar(hecho, resultado.Mensaje);
            CancelarAccion();
            await CargarAsync().ConfigureAwait(true);
            if (!HayError)
            {
                Informar(informe);
            }
        }

        public async Task ReimprimirEtiquetaAsync()
        {
            ProductoIncompleto ficha = FichaSeleccionada;
            if (ficha == null || EstaOcupado)
            {
                return;
            }
            EtiquetaIncompleto etiqueta = null;
            await Ocupado(async () => etiqueta = await _servicio.ReimprimirEtiqueta(ficha.Id)).ConfigureAwait(true);
            if (etiqueta == null)
            {
                return;
            }
            Informar(string.IsNullOrWhiteSpace(etiqueta.Mensaje)
                ? (etiqueta.Impresa ? $"Etiqueta {etiqueta.Codigo?.Trim()} mandada a {etiqueta.Impresora?.Trim()}." : "La etiqueta no ha salido.")
                : etiqueta.Mensaje.Trim(), !etiqueta.Impresa);
        }

        // ------------------------------------------------------------------ sacar una pieza

        private void EmpezarSacar()
        {
            CancelarAccion();
            LimpiarSacar();
            EnSacar = true;
            Informar("Lea o escriba el producto del que sale la pieza y la pieza; después «Comprobar».");
        }

        private void CancelarSacar()
        {
            LimpiarSacar();
            EnSacar = false;
        }

        private void LimpiarSacar()
        {
            _donanteTexto = _piezaTexto = _numeroSerie = _pasilloDonante = _filaDonante = _columnaDonante = _pedidoTexto = _comentarioSacar = _huecoDestino = null;
            _cantidadTexto = "1";
            foreach (string propiedad in new[] { nameof(DonanteTexto), nameof(PiezaTexto), nameof(NumeroSerie), nameof(PasilloDonante), nameof(FilaDonante),
                nameof(ColumnaDonante), nameof(PedidoTexto), nameof(ComentarioSacar), nameof(HuecoDestino), nameof(CantidadTexto) })
            {
                OnPropertyChanged(propiedad);
            }
            Donante = null;
            _piezaPropuesta = null;
            OnPropertyChanged(nameof(PiezaPropuesta));
            _ensayoSacar = null;
            _claveSacar = null;
            ResultadoSacar = null;
            OnPropertyChanged(nameof(HayEnsayoSacar));
            ConfirmarSacarCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>Lo comprobado ya no vale (se ha tocado algo): hay que volver a «Comprobar» y la clave será otra.</summary>
        private void OlvidarEnsayoSacar()
        {
            if (_ensayoSacar == null && _claveSacar == null)
            {
                return;
            }
            _ensayoSacar = null;
            _claveSacar = null;
            ResultadoSacar = null;
            OnPropertyChanged(nameof(HayEnsayoSacar));
            ConfirmarSacarCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Busca el producto (referencia o código de barras, el buscador de siempre; si el código es de varios pregunta cuál, Nesto#647).
        /// Devuelve null si no está o se cancela (y lo dice).
        /// </summary>
        private async Task<ProductoDTO> BuscarProductoAsync(string texto)
        {
            ProductoDTO producto = null;
            bool cancelado = false;
            try
            {
                producto = await _productos.BuscarProducto(Constantes.Empresas.EMPRESA_DEFECTO, texto, null, null, 1).ConfigureAwait(true);
            }
            catch (CodigoBarrasDuplicadoException ex)
            {
                string elegido = await ElectorProductoCodigoBarras.ElegirAsync(_dialogos, ex.Candidatos, texto).ConfigureAwait(true);
                if (string.IsNullOrEmpty(elegido))
                {
                    cancelado = true;
                }
                else
                {
                    producto = await _productos.BuscarProducto(Constantes.Empresas.EMPRESA_DEFECTO, elegido, null, null, 1).ConfigureAwait(true);
                }
            }
            if (cancelado)
            {
                return null;
            }
            if (producto == null || string.IsNullOrWhiteSpace(producto.Producto))
            {
                Informar($"No se ha encontrado el producto «{texto}».", true);
                return null;
            }
            return producto;
        }

        /// <summary>Intro en el donante: lo busca, lo deja con su referencia y propone las piezas que ya se le han sacado otras veces.</summary>
        public async Task BuscarDonanteAsync()
        {
            string texto = DonanteTexto?.Trim();
            if (string.IsNullOrEmpty(texto))
            {
                Informar(MENSAJE_FALTA_DONANTE, true);
                return;
            }
            ProductoDTO encontrado = null;
            List<PiezaSacada> piezas = null;
            await Ocupado(async () =>
            {
                encontrado = await BuscarProductoAsync(texto);
                if (encontrado != null)
                {
                    try
                    {
                        piezas = await _servicio.PiezasSacadas(encontrado.Producto.Trim());
                    }
                    catch (ProductosIncompletosApiException)
                    {
                        piezas = new List<PiezaSacada>(); // solo es una propuesta: sin ella se puede seguir
                    }
                }
            }).ConfigureAwait(true);
            if (encontrado == null)
            {
                return;
            }
            DonanteTexto = encontrado.Producto.Trim();
            Donante = encontrado;
            PiezasPropuestas = piezas ?? new List<PiezaSacada>();
            if (!HayError)
            {
                Informar(HayPiezasPropuestas
                    ? $"{Donante.Producto.Trim()} {NombreDonante}: elija la pieza de las que ya se han sacado o escriba otra."
                    : $"{Donante.Producto.Trim()} {NombreDonante}: escriba o lea la pieza que se saca.");
            }
        }

        /// <summary>Lo que falta o está mal escrito antes de llamar a la API (de usted), o null. Las reglas de negocio son de la API.</summary>
        internal string MotivoNoSePuedeComprobarSacar(out int cantidad, out int? pedido)
        {
            cantidad = 0;
            pedido = null;
            if (string.IsNullOrWhiteSpace(DonanteTexto))
            {
                return MENSAJE_FALTA_DONANTE;
            }
            if (string.IsNullOrWhiteSpace(PiezaTexto))
            {
                return MENSAJE_FALTA_PIEZA;
            }
            if (!int.TryParse(CantidadTexto?.Trim(), out cantidad) || cantidad <= 0)
            {
                return MENSAJE_CANTIDAD;
            }
            if (!string.IsNullOrWhiteSpace(PedidoTexto))
            {
                if (!int.TryParse(PedidoTexto.Trim(), out int numero) || numero <= 0)
                {
                    return MENSAJE_PEDIDO;
                }
                pedido = numero;
            }
            if (ComentarioSacar != null && ComentarioSacar.Trim().Length > SacarPiezaPeticion.LONGITUD_COMENTARIO)
            {
                return $"El comentario no puede pasar de {SacarPiezaPeticion.LONGITUD_COMENTARIO} caracteres.";
            }
            return null;
        }

        private SacarPiezaPeticion PeticionSacar(string donante, string pieza, int cantidad, int? pedido, Guid? clave)
        {
            bool hayHueco = ConHuecoDonante && !(string.IsNullOrWhiteSpace(PasilloDonante) && string.IsNullOrWhiteSpace(FilaDonante) && string.IsNullOrWhiteSpace(ColumnaDonante));
            return new SacarPiezaPeticion
            {
                Almacen = AlmacenSacar,
                ProductoDonante = donante,
                Pasillo = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(PasilloDonante) : null,
                Fila = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(FilaDonante) : null,
                Columna = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(ColumnaDonante) : null,
                NumeroSerie = string.IsNullOrWhiteSpace(NumeroSerie) ? null : NumeroSerie.Trim(),
                Pieza = pieza,
                Cantidad = cantidad,
                Pedido = pedido,
                Comentario = string.IsNullOrWhiteSpace(ComentarioSacar) ? null : ComentarioSacar.Trim(),
                HuecoDestino = string.IsNullOrWhiteSpace(HuecoDestino) ? null : HuecoDestino.Trim(),
                Clave = clave
            };
        }

        private SacarPiezaPeticion _peticionComprobada;

        /// <summary>
        /// El ensayo de sacar la pieza: busca el donante y la pieza (referencia o código de barras) y la API comprueba, propone el hueco
        /// y dice lo que apuntará. No escribe nada.
        /// </summary>
        public async Task ComprobarSacarAsync()
        {
            string motivo = MotivoNoSePuedeComprobarSacar(out int cantidad, out int? pedido);
            if (motivo != null)
            {
                Informar(motivo, true);
                return;
            }
            string textoDonante = DonanteTexto.Trim();
            string textoPieza = PiezaTexto.Trim();
            ProductoDTO donante = Donante;
            ProductoDTO pieza = null;
            ResultadoProductoIncompleto resultado = null;
            SacarPiezaPeticion peticion = null;
            await Ocupado(async () =>
            {
                if (donante == null)
                {
                    donante = await BuscarProductoAsync(textoDonante);
                    if (donante == null)
                    {
                        return;
                    }
                }
                pieza = await BuscarProductoAsync(textoPieza);
                if (pieza == null)
                {
                    return;
                }
                peticion = PeticionSacar(donante.Producto.Trim(), pieza.Producto.Trim(), cantidad, pedido, null);
                resultado = await _servicio.SacarPieza(peticion, true);
            }).ConfigureAwait(true);
            if (resultado == null)
            {
                return;
            }
            // Lo encontrado se queda escrito con su referencia (sin perder el ensayo que se va a guardar)
            _donanteTexto = donante.Producto.Trim();
            OnPropertyChanged(nameof(DonanteTexto));
            Donante = donante;
            _piezaTexto = pieza.Producto.Trim();
            OnPropertyChanged(nameof(PiezaTexto));
            _ensayoSacar = resultado;
            _claveSacar = Guid.NewGuid();
            _peticionComprobada = peticion;
            OnPropertyChanged(nameof(HayEnsayoSacar));
            ConfirmarSacarCommand.NotifyCanExecuteChanged();
            ResultadoSacar = TextoResultado(resultado);
            Informar(Juntar("Comprobado: no se ha guardado nada todavía. Revíselo y pulse «Confirmar».", resultado.Mensaje));
        }

        /// <summary>
        /// Sacar la pieza de verdad, con lo comprobado y la clave de esta operación: si se repite (doble clic o un reintento tras un fallo),
        /// la API devuelve la misma ficha sin hacerlo dos veces. Después enseña el Mensaje de la API y el de la etiqueta.
        /// </summary>
        public async Task ConfirmarSacarAsync()
        {
            if (!HayEnsayoSacar || EstaOcupado || _peticionComprobada == null)
            {
                return;
            }
            SacarPiezaPeticion comprobada = _peticionComprobada;
            int cantidad = comprobada.Cantidad;
            string pregunta = $"¿Sacar {cantidad} {(cantidad == 1 ? "unidad" : "unidades")} de {comprobada.Pieza} de {comprobada.ProductoDonante} " +
                $"{SerieTexto(comprobada.NumeroSerie)}en {comprobada.Almacen}? La unidad queda incompleta y sale su etiqueta.";
            if (!Preguntar(pregunta))
            {
                return;
            }
            Guid clave = _claveSacar ?? Guid.NewGuid();
            _claveSacar = clave;
            SacarPiezaPeticion peticion = PeticionSacar(comprobada.ProductoDonante, comprobada.Pieza, comprobada.Cantidad, comprobada.Pedido, clave);
            ResultadoProductoIncompleto resultado = null;
            bool haCambiado = false;
            await Ocupado(async () =>
            {
                try
                {
                    resultado = await _servicio.SacarPieza(peticion, false);
                }
                catch (ProductosIncompletosApiException ex) when (ex.HaCambiado)
                {
                    haCambiado = true;
                    throw;
                }
            }).ConfigureAwait(true);
            if (haCambiado)
            {
                string error = Mensaje;
                OlvidarEnsayoSacar();
                Informar(Juntar(error, MENSAJE_COMPROBAR_OTRA_VEZ), true);
                return;
            }
            if (resultado == null)
            {
                return; // el error ya está en el mensaje; la clave se conserva para reintentar
            }
            string hecho = resultado.Ficha == null
                ? "Hecho."
                : string.IsNullOrWhiteSpace(resultado.Ficha.CodigoEtiqueta)
                    ? $"Hecha la ficha {resultado.Ficha.Id}."
                    : $"Hecha la ficha {resultado.Ficha.Id} ({resultado.Ficha.CodigoEtiqueta.Trim()}).";
            string informe = Juntar(hecho, resultado.Mensaje, resultado.Etiqueta?.Mensaje);
            bool etiquetaSinSalir = resultado.Etiqueta != null && !resultado.Etiqueta.Impresa;
            CancelarSacar();
            if (resultado.Ficha != null)
            {
                _idAElegir = resultado.Ficha.Id;
            }
            await CargarAsync().ConfigureAwait(true);
            if (!HayError)
            {
                Informar(informe, etiquetaSinSalir);
            }
        }

        /// <summary>PURA. Lo que dice el ensayo o el resultado: hueco, lo pendiente de ubicar, las fichas que se cierran y los apuntes.</summary>
        internal static string TextoResultado(ResultadoProductoIncompleto resultado)
        {
            if (resultado == null)
            {
                return null;
            }
            List<string> lineas = new List<string>();
            if (!string.IsNullOrWhiteSpace(resultado.Hueco))
            {
                lineas.Add($"Hueco: {resultado.Hueco.Trim()}{(resultado.HuecoPropuesto ? " (propuesto)" : string.Empty)}.");
            }
            if (resultado.UnidadesPendientesDeUbicar > 0)
            {
                lineas.Add($"Pendiente de ubicar: {resultado.UnidadesPendientesDeUbicar}.");
            }
            if (resultado.FichasCerradas != null && resultado.FichasCerradas.Count > 0)
            {
                lineas.Add("Se cierran también las fichas " + string.Join(", ", resultado.FichasCerradas) + ".");
            }
            foreach (ApunteProductoIncompleto apunte in resultado.Apuntes ?? new List<ApunteProductoIncompleto>())
            {
                lineas.Add($"{(apunte.Cantidad > 0 ? "+" : string.Empty)}{apunte.Cantidad} {apunte.Producto?.Trim()} en {apunte.Almacen?.Trim()} ({apunte.Diario?.Trim()})");
            }
            return string.Join(Environment.NewLine, lineas);
        }

        /// <summary>Pregunta con «ocupado» puesto: un segundo clic no abre otra confirmación.</summary>
        private bool Preguntar(string pregunta)
        {
            EstaOcupado = true;
            try
            {
                return _dialogos == null || _dialogos.ShowConfirmationAnswer(TITULO, pregunta);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task Ocupado(Func<Task> accion)
        {
            EstaOcupado = true;
            HayError = false;
            try
            {
                await accion().ConfigureAwait(true);
            }
            catch (ProductosIncompletosApiException ex)
            {
                Informar(ex.Message, true);
            }
            catch (Exception ex)
            {
                Informar("No se ha podido hablar con el servidor: " + ex.Message, true);
            }
            finally
            {
                EstaOcupado = false;
            }
        }
    }
}

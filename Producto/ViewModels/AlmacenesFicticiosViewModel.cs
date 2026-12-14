using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto.ViewModels
{
    /// <summary>Una línea del traspaso que se está preparando (producto, cantidad y, al entregar desde Algete, el hueco).</summary>
    public class LineaTraspasoFicticioFila : ObservableObject
    {
        public LineaTraspasoFicticioFila(string producto, string nombre, int cantidad)
        {
            Producto = producto?.Trim();
            _nombre = nombre?.Trim();
            _cantidad = cantidad;
        }

        /// <summary>Cualquier cambio de lo que se manda (cantidad o hueco): el ensayo deja de valer.</summary>
        public event EventHandler Cambiada;

        public string Producto { get; }

        private string _nombre;
        public string Nombre { get => _nombre; set => SetProperty(ref _nombre, value); }

        private int _cantidad;
        public int Cantidad { get => _cantidad; set { if (SetProperty(ref _cantidad, value)) Cambiada?.Invoke(this, EventArgs.Empty); } }

        private string _pasillo;
        public string Pasillo { get => _pasillo; set { if (SetProperty(ref _pasillo, value)) Cambiada?.Invoke(this, EventArgs.Empty); } }

        private string _fila;
        public string Fila { get => _fila; set { if (SetProperty(ref _fila, value)) Cambiada?.Invoke(this, EventArgs.Empty); } }

        private string _columna;
        public string Columna { get => _columna; set { if (SetProperty(ref _columna, value)) Cambiada?.Invoke(this, EventArgs.Empty); } }

        private string _hueco;
        /// <summary>El hueco como lo escribe la API (tras el ensayo).</summary>
        public string Hueco { get => _hueco; private set => SetProperty(ref _hueco, value); }

        private bool _huecoPropuesto;
        public bool HuecoPropuesto { get => _huecoPropuesto; private set => SetProperty(ref _huecoPropuesto, value); }

        private int _pendienteDeUbicar;
        public int PendienteDeUbicar { get => _pendienteDeUbicar; private set => SetProperty(ref _pendienteDeUbicar, value); }

        /// <summary>Lo que dice el ensayo de esta línea (sin avisar de cambio: lo pone la API).</summary>
        internal void PonerDeLaApi(LineaTraspasoFicticioHecha hecha)
        {
            if (hecha == null)
            {
                return;
            }
            if (!string.IsNullOrWhiteSpace(hecha.Nombre))
            {
                Nombre = hecha.Nombre.Trim();
            }
            SetProperty(ref _pasillo, hecha.Pasillo?.Trim(), nameof(Pasillo));
            SetProperty(ref _fila, hecha.Fila?.Trim(), nameof(Fila));
            SetProperty(ref _columna, hecha.Columna?.Trim(), nameof(Columna));
            Hueco = hecha.Hueco?.Trim();
            HuecoPropuesto = hecha.HuecoPropuesto;
            PendienteDeUbicar = hecha.PendienteDeUbicar;
        }

        /// <summary>Se ha tocado algo después del ensayo: lo que dijo la API ya no vale.</summary>
        internal void OlvidarEnsayo()
        {
            Hueco = null;
            HuecoPropuesto = false;
            PendienteDeUbicar = 0;
        }

        /// <summary>Lo que se manda; el hueco solo si se pide (al entregar desde Algete) y alguna de sus casillas tiene algo.</summary>
        internal LineaTraspasoFicticio ParaEnviar(bool conHueco)
        {
            bool hayHueco = conHueco && !(string.IsNullOrWhiteSpace(Pasillo) && string.IsNullOrWhiteSpace(Fila) && string.IsNullOrWhiteSpace(Columna));
            return new LineaTraspasoFicticio
            {
                Producto = Producto,
                Cantidad = Cantidad,
                Pasillo = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(Pasillo) : null,
                Fila = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(Fila) : null,
                Columna = hayHueco ? AlmacenesFicticiosViewModel.NormalizarHueco(Columna) : null
            };
        }
    }

    /// <summary>
    /// Nesto#651 (gemela de NestoAPI#894): «Almacenes ficticios» (Productos › Almacén; menú lateral Almacén y envíos › Almacén), para dejar
    /// la pantalla «Altas y bajas de almacén ficticio» de Nesto viejo. La ve todo el mundo: la API decide qué almacenes ve cada uno (Almacén,
    /// Tiendas, Dirección e Informática todos; cada vendedor el suyo; el jefe de equipo los de su equipo). Meter («Entregar») y sacar
    /// («Recoger») SIEMPRE contra el almacén propio que dice la API (AlmacenContra); si no puede, su MotivoNoPuedeTraspasar. Primero el
    /// ensayo (huecos propuestos y saldos que quedarán) y después «Confirmar» con una Clave por operación (un doble clic no lo repite).
    /// </summary>
    public class AlmacenesFicticiosViewModel : ObservableObject, IReceptorNavegacion
    {
        public const string ALMACEN_ALGETE = Constantes.Almacenes.ALMACEN_ALGETE;
        public const string MENSAJE_SIN_ALMACENES = "No tiene ningún almacén ficticio a la vista.";
        public const string MENSAJE_SIN_EXISTENCIAS = "Este almacén no tiene nada.";
        public const string MENSAJE_FALTA_PRODUCTO = "Escriba la referencia o lea el código de barras del producto.";
        public const string MENSAJE_CANTIDAD = "La cantidad tiene que ser un número mayor que cero.";
        public const string MENSAJE_SIN_LINEAS = "Añada al menos un producto.";
        public const string MENSAJE_HA_CAMBIADO = "Se han vuelto a leer las existencias: pulse «Comprobar» otra vez y, si está bien, «Confirmar».";

        private readonly IServicioAlmacenesFicticios _servicio;
        private readonly IServicioProducto _productos;
        private readonly IServicioDialogos _dialogos;
        private ResultadoTraspasoFicticio _ensayo;
        private Guid? _clave;

        public AlmacenesFicticiosViewModel(IServicioAlmacenesFicticios servicio, IServicioProducto productos, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _productos = productos;
            _dialogos = dialogos;
            Lineas.CollectionChanged += (_, e) =>
            {
                if (e.OldItems != null)
                {
                    foreach (LineaTraspasoFicticioFila fila in e.OldItems)
                    {
                        fila.Cambiada -= AlCambiarLinea;
                    }
                }
                if (e.NewItems != null)
                {
                    foreach (LineaTraspasoFicticioFila fila in e.NewItems)
                    {
                        fila.Cambiada += AlCambiarLinea;
                    }
                }
                OlvidarEnsayo();
                OnPropertyChanged(nameof(HayLineas));
                OnPropertyChanged(nameof(PuedeCambiarAlmacen));
                // Novedad 1675: «Comprobar» depende de HayLineas. AnadirLineaAsync deja de estar ocupada (y notifica) ANTES de añadir la
                // línea, así que con la primera línea el botón se quedaba apagado hasta que otra cosa lo refrescaba.
                Notificar();
            };

            CargarCommand = new AsyncRelayCommand(CargarAsync, () => !EstaOcupado);
            EntregarCommand = new RelayCommand(() => Empezar(TraspasoAlmacenFicticio.ENTREGAR), () => PuedeTraspasar);
            RecogerCommand = new RelayCommand(() => Empezar(TraspasoAlmacenFicticio.RECOGER), () => PuedeTraspasar);
            AnadirLineaCommand = new AsyncRelayCommand(AnadirLineaAsync, () => EnOperacion && !EstaOcupado);
            QuitarLineaCommand = new RelayCommand<LineaTraspasoFicticioFila>(f => Lineas.Remove(f), f => f != null && !EstaOcupado);
            ComprobarCommand = new AsyncRelayCommand(ComprobarAsync, () => EnOperacion && HayLineas && !EstaOcupado);
            ConfirmarCommand = new AsyncRelayCommand(ConfirmarAsync, () => HayEnsayoVigente && !EstaOcupado);
            CancelarCommand = new RelayCommand(Cancelar, () => EnOperacion && !EstaOcupado);
        }

        public string Titulo => "Almacenes ficticios";
        public string Ayuda => "Lo que tiene cada almacén ficticio (de vendedores, PRV, AMZ, EXT…). Meter («Entregar») y sacar («Recoger») se hace " +
            "siempre contra su almacén: primero «Comprobar» (enseña el hueco de cada línea y lo que quedará) y después «Confirmar».";

        public IAsyncRelayCommand CargarCommand { get; }
        public IRelayCommand EntregarCommand { get; }
        public IRelayCommand RecogerCommand { get; }
        public IAsyncRelayCommand AnadirLineaCommand { get; }
        public IRelayCommand<LineaTraspasoFicticioFila> QuitarLineaCommand { get; }
        public IAsyncRelayCommand ComprobarCommand { get; }
        public IAsyncRelayCommand ConfirmarCommand { get; }
        public IRelayCommand CancelarCommand { get; }

        #region Almacenes y existencias

        private ObservableCollection<AlmacenFicticio> _almacenes = new ObservableCollection<AlmacenFicticio>();
        public ObservableCollection<AlmacenFicticio> Almacenes { get => _almacenes; private set => SetProperty(ref _almacenes, value); }

        private AlmacenFicticio _almacenSeleccionado;
        public AlmacenFicticio AlmacenSeleccionado
        {
            get => _almacenSeleccionado;
            set
            {
                if (!SetProperty(ref _almacenSeleccionado, value))
                {
                    return;
                }
                Cancelar();
                Existencias = new List<ExistenciaAlmacenFicticio>();
                TextoTotales = null;
                OnPropertyChanged(nameof(HayAlmacen));
                OnPropertyChanged(nameof(PuedeTraspasar));
                OnPropertyChanged(nameof(AyudaTraspaso));
                OnPropertyChanged(nameof(TextoEntregar));
                OnPropertyChanged(nameof(TextoRecoger));
                Notificar();
                if (value != null)
                {
                    _ = CargarExistenciasAsync();
                }
            }
        }

        public bool HayAlmacen => AlmacenSeleccionado != null;

        /// <summary>Lo dice la API: si puede meter y sacar en este almacén.</summary>
        public bool PuedeTraspasar => AlmacenSeleccionado?.PuedeTraspasar == true && !string.IsNullOrWhiteSpace(AlmacenSeleccionado.AlmacenContra);

        /// <summary>El motivo de la API si no puede; si puede, contra qué almacén.</summary>
        public string AyudaTraspaso => AlmacenSeleccionado == null
            ? null
            : PuedeTraspasar
                ? $"Se mete y se saca contra {AlmacenSeleccionado.AlmacenContra.Trim()}."
                : (string.IsNullOrWhiteSpace(AlmacenSeleccionado.MotivoNoPuedeTraspasar)
                    ? "No puede meter ni sacar en este almacén."
                    : AlmacenSeleccionado.MotivoNoPuedeTraspasar.Trim());

        public string TextoEntregar => PuedeTraspasar ? $"Entregar ({AlmacenSeleccionado.AlmacenContra.Trim()} → {AlmacenSeleccionado.Codigo?.Trim()})" : "Entregar";
        public string TextoRecoger => PuedeTraspasar ? $"Recoger ({AlmacenSeleccionado.Codigo?.Trim()} → {AlmacenSeleccionado.AlmacenContra.Trim()})" : "Recoger";

        private List<ExistenciaAlmacenFicticio> _existencias = new List<ExistenciaAlmacenFicticio>();
        public List<ExistenciaAlmacenFicticio> Existencias
        {
            get => _existencias;
            private set
            {
                if (SetProperty(ref _existencias, value ?? new List<ExistenciaAlmacenFicticio>()))
                {
                    OnPropertyChanged(nameof(ExistenciasFiltradas));
                }
            }
        }

        private string _filtroExistencias;
        /// <summary>El buscador de la rejilla: referencia, nombre o familia.</summary>
        public string FiltroExistencias
        {
            get => _filtroExistencias;
            set
            {
                if (SetProperty(ref _filtroExistencias, value))
                {
                    OnPropertyChanged(nameof(ExistenciasFiltradas));
                }
            }
        }

        public List<ExistenciaAlmacenFicticio> ExistenciasFiltradas => Filtrar(Existencias, FiltroExistencias);

        /// <summary>PURA. Las existencias que contienen el texto (sin mayúsculas) en la referencia, el nombre o la familia.</summary>
        public static List<ExistenciaAlmacenFicticio> Filtrar(IEnumerable<ExistenciaAlmacenFicticio> existencias, string filtro)
        {
            List<ExistenciaAlmacenFicticio> todas = (existencias ?? Enumerable.Empty<ExistenciaAlmacenFicticio>()).ToList();
            string texto = filtro?.Trim();
            if (string.IsNullOrEmpty(texto))
            {
                return todas;
            }
            bool Contiene(string campo) => campo != null && campo.IndexOf(texto, StringComparison.CurrentCultureIgnoreCase) >= 0;
            return todas.Where(e => Contiene(e.Producto) || Contiene(e.Nombre) || Contiene(e.Familia) || Contiene(e.NombreFamilia)).ToList();
        }

        private string _textoTotales;
        public string TextoTotales { get => _textoTotales; private set => SetProperty(ref _textoTotales, value); }

        #endregion

        #region La operación (entregar o recoger)

        private string _sentido;
        /// <summary>«Entregar», «Recoger» o null (no se está preparando nada).</summary>
        public string Sentido
        {
            get => _sentido;
            private set
            {
                if (SetProperty(ref _sentido, value))
                {
                    OnPropertyChanged(nameof(EnOperacion));
                    OnPropertyChanged(nameof(ConHuecos));
                    OnPropertyChanged(nameof(TextoOperacion));
                    Notificar();
                }
            }
        }

        public bool EnOperacion => Sentido != null;

        /// <summary>Al entregar desde Algete cada línea sale de un hueco (lo propone la API y se puede cambiar).</summary>
        public bool ConHuecos => Sentido == TraspasoAlmacenFicticio.ENTREGAR
            && string.Equals(AlmacenSeleccionado?.AlmacenContra?.Trim(), ALMACEN_ALGETE, StringComparison.OrdinalIgnoreCase);

        public string TextoOperacion => !EnOperacion || AlmacenSeleccionado == null
            ? null
            : Sentido == TraspasoAlmacenFicticio.ENTREGAR
                ? $"Entregar: sale de {AlmacenSeleccionado.AlmacenContra?.Trim()} y entra en {AlmacenSeleccionado.Codigo?.Trim()}"
                : $"Recoger: sale de {AlmacenSeleccionado.Codigo?.Trim()} y entra en {AlmacenSeleccionado.AlmacenContra?.Trim()}";

        public ObservableCollection<LineaTraspasoFicticioFila> Lineas { get; } = new ObservableCollection<LineaTraspasoFicticioFila>();

        public bool HayLineas => Lineas.Count > 0;

        /// <summary>Con líneas puestas no se cambia de almacén sin «Cancelar» (no se pierden sin querer).</summary>
        public bool PuedeCambiarAlmacen => !HayLineas && !EstaOcupado;

        private string _productoTexto;
        public string ProductoTexto { get => _productoTexto; set => SetProperty(ref _productoTexto, value); }

        private string _cantidadTexto = "1";
        public string CantidadTexto { get => _cantidadTexto; set => SetProperty(ref _cantidadTexto, value); }

        private string _comentario;
        public string Comentario { get => _comentario; set { if (SetProperty(ref _comentario, value)) OlvidarEnsayo(); } }

        private List<SaldoAlmacenFicticio> _saldos = new List<SaldoAlmacenFicticio>();
        /// <summary>Tras el ensayo, lo que quedará en el ficticio; tras confirmar, lo que queda.</summary>
        public List<SaldoAlmacenFicticio> Saldos { get => _saldos; private set { if (SetProperty(ref _saldos, value ?? new List<SaldoAlmacenFicticio>())) OnPropertyChanged(nameof(HaySaldos)); } }

        public bool HaySaldos => Saldos.Count > 0;

        private string _tituloSaldos;
        public string TituloSaldos { get => _tituloSaldos; private set => SetProperty(ref _tituloSaldos, value); }

        public bool HayEnsayoVigente => _ensayo != null && EnOperacion;

        /// <summary>La clave de la operación que se está confirmando (para los tests: un reintento manda la misma).</summary>
        public Guid? Clave => _clave;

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
                    OnPropertyChanged(nameof(PuedeCambiarAlmacen));
                    Notificar();
                }
            }
        }

        private void Notificar()
        {
            CargarCommand?.NotifyCanExecuteChanged();
            EntregarCommand?.NotifyCanExecuteChanged();
            RecogerCommand?.NotifyCanExecuteChanged();
            AnadirLineaCommand?.NotifyCanExecuteChanged();
            QuitarLineaCommand?.NotifyCanExecuteChanged();
            ComprobarCommand?.NotifyCanExecuteChanged();
            ConfirmarCommand?.NotifyCanExecuteChanged();
            CancelarCommand?.NotifyCanExecuteChanged();
        }

        private void Informar(string mensaje, bool error = false)
        {
            Mensaje = mensaje;
            HayError = error && !string.IsNullOrWhiteSpace(mensaje);
        }

        public void AlLlegar(ParametrosNavegacion parametros)
        {
            if (Almacenes.Count == 0 && !EstaOcupado)
            {
                _ = CargarAsync();
            }
        }

        /// <summary>Lee la lista de la API (conserva el elegido si sigue).</summary>
        public async Task CargarAsync()
        {
            string elegido = AlmacenSeleccionado?.Codigo?.Trim();
            List<AlmacenFicticio> leidos = null;
            await Ocupado(async () => leidos = await _servicio.Listar()).ConfigureAwait(true);
            if (leidos == null)
            {
                return;
            }
            Almacenes = new ObservableCollection<AlmacenFicticio>(leidos);
            AlmacenFicticio nuevo = Almacenes.FirstOrDefault(a => string.Equals(a.Codigo?.Trim(), elegido, StringComparison.OrdinalIgnoreCase))
                ?? (Almacenes.Count == 1 || Almacenes.FirstOrDefault()?.EsSuyo == true ? Almacenes.FirstOrDefault() : null);
            // Son objetos nuevos: al ponerlo se vuelven a leer sus existencias
            AlmacenSeleccionado = nuevo;
            if (Almacenes.Count == 0)
            {
                Informar(MENSAJE_SIN_ALMACENES);
            }
        }

        public async Task CargarExistenciasAsync()
        {
            AlmacenFicticio almacen = AlmacenSeleccionado;
            if (almacen == null)
            {
                return;
            }
            ExistenciasAlmacenFicticio leidas = null;
            await Ocupado(async () => leidas = await _servicio.Existencias(almacen.Codigo)).ConfigureAwait(true);
            if (leidas == null || almacen != AlmacenSeleccionado)
            {
                return;
            }
            Existencias = (leidas.Productos ?? new List<ExistenciaAlmacenFicticio>()).OrderBy(p => p.Producto?.Trim()).ToList();
            TextoTotales = Existencias.Count == 0
                ? MENSAJE_SIN_EXISTENCIAS
                : $"{leidas.NumeroProductos} {(leidas.NumeroProductos == 1 ? "producto" : "productos")}, {leidas.TotalUnidades} {(leidas.TotalUnidades == 1 ? "unidad" : "unidades")}.";
        }

        private void Empezar(string sentido)
        {
            if (!PuedeTraspasar)
            {
                Informar(AyudaTraspaso, true);
                return;
            }
            if (Sentido != sentido)
            {
                Sentido = sentido;
                foreach (LineaTraspasoFicticioFila fila in Lineas)
                {
                    fila.OlvidarEnsayo();
                }
                OlvidarEnsayo();
            }
            Informar(ConHuecos
                ? "Añada los productos. Al comprobar, la API propone el hueco de Algete de cada línea (se puede cambiar antes de confirmar)."
                : "Añada los productos y pulse «Comprobar».");
        }

        private void Cancelar()
        {
            Lineas.Clear();
            Sentido = null;
            Comentario = null;
            ProductoTexto = null;
            CantidadTexto = "1";
            Saldos = new List<SaldoAlmacenFicticio>();
            TituloSaldos = null;
            OlvidarEnsayo();
        }

        private void AlCambiarLinea(object sender, EventArgs e)
        {
            if (sender is LineaTraspasoFicticioFila fila)
            {
                fila.OlvidarEnsayo();
            }
            OlvidarEnsayo();
        }

        /// <summary>Lo comprobado ya no vale (se ha tocado algo): hay que volver a «Comprobar» y la clave será otra.</summary>
        private void OlvidarEnsayo()
        {
            if (_ensayo == null && _clave == null)
            {
                return;
            }
            _ensayo = null;
            _clave = null;
            if (TituloSaldos != null && Saldos.Count > 0 && EnOperacion)
            {
                Saldos = new List<SaldoAlmacenFicticio>();
                TituloSaldos = null;
            }
            OnPropertyChanged(nameof(HayEnsayoVigente));
            ConfirmarCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>PURA. «1» → «001» (los huecos de Algete son de 3 caracteres); lo demás, sin espacios y en mayúsculas.</summary>
        public static string NormalizarHueco(string valor)
        {
            string limpio = valor?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return null;
            }
            return limpio.All(char.IsDigit) && limpio.Length < 3 ? limpio.PadLeft(3, '0') : limpio.ToUpperInvariant();
        }

        /// <summary>
        /// Añade el producto escrito o leído (referencia o código de barras, con el buscador de productos de siempre: si el código es de
        /// varios productos pregunta cuál, Nesto#647). Si ya estaba, suma la cantidad.
        /// </summary>
        public async Task AnadirLineaAsync()
        {
            string texto = ProductoTexto?.Trim();
            if (string.IsNullOrEmpty(texto))
            {
                Informar(MENSAJE_FALTA_PRODUCTO, true);
                return;
            }
            if (!int.TryParse(CantidadTexto?.Trim(), out int cantidad) || cantidad <= 0)
            {
                Informar(MENSAJE_CANTIDAD, true);
                return;
            }
            ProductoDTO producto = null;
            bool cancelado = false;
            await Ocupado(async () =>
            {
                try
                {
                    producto = await _productos.BuscarProducto(Constantes.Empresas.EMPRESA_DEFECTO, texto, null, null, 1);
                }
                catch (CodigoBarrasDuplicadoException ex)
                {
                    string elegido = await ElectorProductoCodigoBarras.ElegirAsync(_dialogos, ex.Candidatos, texto);
                    if (string.IsNullOrEmpty(elegido))
                    {
                        cancelado = true;
                        return;
                    }
                    producto = await _productos.BuscarProducto(Constantes.Empresas.EMPRESA_DEFECTO, elegido, null, null, 1);
                }
            }).ConfigureAwait(true);
            if (cancelado)
            {
                Informar(null);
                return;
            }
            if (HayError)
            {
                return;
            }
            if (producto == null || string.IsNullOrWhiteSpace(producto.Producto))
            {
                Informar($"No se ha encontrado el producto «{texto}».", true);
                return;
            }
            string referencia = producto.Producto.Trim();
            LineaTraspasoFicticioFila existente = Lineas.FirstOrDefault(l => string.Equals(l.Producto, referencia, StringComparison.OrdinalIgnoreCase));
            if (existente != null)
            {
                existente.Cantidad += cantidad;
                Informar($"{referencia}: {existente.Cantidad} {(existente.Cantidad == 1 ? "unidad" : "unidades")}.");
            }
            else
            {
                Lineas.Add(new LineaTraspasoFicticioFila(referencia, producto.Nombre, cantidad));
                Informar($"Añadido {referencia} {producto.Nombre?.Trim()} ({cantidad}).");
            }
            ProductoTexto = null;
            CantidadTexto = "1";
        }

        private TraspasoAlmacenFicticio Peticion(Guid? clave) => new TraspasoAlmacenFicticio
        {
            AlmacenFicticio = AlmacenSeleccionado?.Codigo?.Trim(),
            Sentido = Sentido,
            Lineas = Lineas.Select(l => l.ParaEnviar(ConHuecos)).ToList(),
            Comentario = string.IsNullOrWhiteSpace(Comentario) ? null : Comentario.Trim(),
            Clave = clave
        };

        /// <summary>Lo que falta antes de llamar a la API (de usted), o null.</summary>
        internal string MotivoNoSePuedeComprobar()
        {
            if (!EnOperacion || AlmacenSeleccionado == null)
            {
                return "Elija primero «Entregar» o «Recoger».";
            }
            if (Lineas.Count == 0)
            {
                return MENSAJE_SIN_LINEAS;
            }
            LineaTraspasoFicticioFila mala = Lineas.FirstOrDefault(l => l.Cantidad <= 0);
            if (mala != null)
            {
                return $"La cantidad de {mala.Producto} tiene que ser mayor que cero.";
            }
            if (Comentario != null && Comentario.Trim().Length > TraspasoAlmacenFicticio.LONGITUD_COMENTARIO)
            {
                return $"El comentario no puede pasar de {TraspasoAlmacenFicticio.LONGITUD_COMENTARIO} caracteres.";
            }
            return null;
        }

        /// <summary>El ensayo: la API comprueba, propone los huecos y dice los saldos que quedarán. No escribe nada.</summary>
        public async Task ComprobarAsync()
        {
            string motivo = MotivoNoSePuedeComprobar();
            if (motivo != null)
            {
                Informar(motivo, true);
                return;
            }
            ResultadoTraspasoFicticio resultado = null;
            await Ocupado(async () => resultado = await _servicio.Traspasar(Peticion(null), true)).ConfigureAwait(true);
            if (resultado == null)
            {
                return;
            }
            PonerLineasDeLaApi(resultado.Lineas);
            Saldos = resultado.Saldos ?? new List<SaldoAlmacenFicticio>();
            TituloSaldos = "Lo que quedará en " + AlmacenSeleccionado?.Codigo?.Trim();
            _ensayo = resultado;
            _clave = Guid.NewGuid();
            OnPropertyChanged(nameof(HayEnsayoVigente));
            ConfirmarCommand.NotifyCanExecuteChanged();
            string texto = "Comprobado: no se ha guardado nada todavía. Revise " + (ConHuecos ? "los huecos y " : string.Empty) + "lo que quedará, y pulse «Confirmar».";
            Informar(string.IsNullOrWhiteSpace(resultado.Mensaje) ? texto : $"{texto} {resultado.Mensaje.Trim()}");
        }

        /// <summary>
        /// El traspaso de verdad, con lo comprobado (los huecos que se ven) y la clave de esta operación: si se repite (doble clic o un
        /// reintento tras un fallo), la API devuelve la misma respuesta sin hacerlo dos veces.
        /// </summary>
        public async Task ConfirmarAsync()
        {
            if (!HayEnsayoVigente || EstaOcupado)
            {
                return;
            }
            int unidades = Lineas.Sum(l => l.Cantidad);
            string pregunta = Sentido == TraspasoAlmacenFicticio.ENTREGAR
                ? $"¿Entregar {unidades} {(unidades == 1 ? "unidad" : "unidades")} de {AlmacenSeleccionado.AlmacenContra?.Trim()} a {AlmacenSeleccionado.Codigo?.Trim()}?"
                : $"¿Recoger {unidades} {(unidades == 1 ? "unidad" : "unidades")} de {AlmacenSeleccionado.Codigo?.Trim()} a {AlmacenSeleccionado.AlmacenContra?.Trim()}?";
            EstaOcupado = true; // antes de preguntar: un segundo clic no abre otra confirmación
            bool seguir;
            try
            {
                seguir = _dialogos == null || _dialogos.ShowConfirmationAnswer("Almacenes ficticios", pregunta);
            }
            finally
            {
                EstaOcupado = false;
            }
            if (!seguir)
            {
                return;
            }
            Guid clave = _clave ?? Guid.NewGuid();
            _clave = clave;
            ResultadoTraspasoFicticio resultado = null;
            bool haCambiado = false;
            await Ocupado(async () =>
            {
                try
                {
                    resultado = await _servicio.Traspasar(Peticion(clave), false);
                }
                catch (AlmacenesFicticiosApiException ex) when (ex.HaCambiado)
                {
                    haCambiado = true;
                    throw;
                }
            }).ConfigureAwait(true);
            if (haCambiado)
            {
                string error = Mensaje;
                OlvidarEnsayo();
                await CargarExistenciasAsync().ConfigureAwait(true);
                Informar($"{error} {MENSAJE_HA_CAMBIADO}", true);
                return;
            }
            if (resultado == null)
            {
                return; // el error ya está en el mensaje; la clave se conserva para reintentar
            }
            List<SaldoAlmacenFicticio> saldos = resultado.Saldos ?? new List<SaldoAlmacenFicticio>();
            string almacen = AlmacenSeleccionado?.Codigo?.Trim();
            Cancelar();
            Saldos = saldos;
            TituloSaldos = "Lo que queda en " + almacen;
            string hecho = resultado.NumeroTraspaso.HasValue ? $"Hecho el traspaso {resultado.NumeroTraspaso.Value}." : "Hecho el traspaso.";
            Informar(string.IsNullOrWhiteSpace(resultado.Mensaje) ? hecho : $"{hecho} {resultado.Mensaje.Trim()}");
            string informe = Mensaje;
            await CargarExistenciasAsync().ConfigureAwait(true);
            if (!HayError)
            {
                Informar(informe);
            }
        }

        /// <summary>Pone en cada línea lo que dice la API (por orden si coinciden; si no, por producto).</summary>
        private void PonerLineasDeLaApi(List<LineaTraspasoFicticioHecha> hechas)
        {
            if (hechas == null)
            {
                return;
            }
            bool porOrden = hechas.Count == Lineas.Count
                && hechas.Select(h => h.Producto?.Trim()).SequenceEqual(Lineas.Select(l => l.Producto), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Lineas.Count; i++)
            {
                LineaTraspasoFicticioFila fila = Lineas[i];
                LineaTraspasoFicticioHecha hecha = porOrden
                    ? hechas[i]
                    : hechas.FirstOrDefault(h => string.Equals(h.Producto?.Trim(), fila.Producto, StringComparison.OrdinalIgnoreCase));
                fila.PonerDeLaApi(hecha);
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
            catch (AlmacenesFicticiosApiException ex)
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

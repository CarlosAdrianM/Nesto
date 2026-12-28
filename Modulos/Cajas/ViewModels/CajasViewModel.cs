using ControlesUsuario;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using Nesto.Informes;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Input;
using static ControlesUsuario.Models.SelectorProveedorModel;
using static Nesto.Infrastructure.Shared.FuncionesAuxiliares;

namespace Nesto.Modulos.Cajas.ViewModels
{
    public partial class CajasViewModel : ViewModelBase
    {
        public const string CUENTA_TESORERIA_PGC = "57";
        private const int DIAS_ATRAS_PERMITIDOS = 10; // Paloma (sugerencia 969, Carlos 04/11/26): antes 4
        private readonly IConfiguracion _configuracion;
        private readonly IServicioDialogos _dialogService;
        private readonly IClientesService _clientesService;
        private string _cuentaCajaDefecto;
        private string _cuentaTarjetaDefecto;
        private string _diarioCaja;
        private string _formaVentaUsuario;
        private decimal _saldoCuentaOrigen;

        public IContabilidadService Servicio { get; }

        private readonly Nesto.Infrastructure.Services.InformesService _servicioInformes;

        public CajasViewModel(IContabilidadService servicio, IConfiguracion configuracion, IServicioDialogos dialogService, IClientesService clientesService, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory? clienteApiFactory = null)
        {
            Titulo = "Cajas";
            Servicio = servicio;
            _configuracion = configuracion;
            _dialogService = dialogService;
            _clientesService = clientesService;
            _fechaCobro = _fechaHasta;
            _servicioInformes = new Nesto.Infrastructure.Services.InformesService(configuracion, servicioAutenticacion, clienteApiFactory); // Nesto#639: sin ella (tests), a mano

            ArqueoFondo = new();
            DeudasSeleccionadas = [];
            MovimientoCajaPendientesRecibirSeleccionado = null; // para que no haya ninguno selecciondo al iniciar

            CambiarEmpresaTraspasoCommand = new RelayCommand(OnCambiarEmpresaTraspaso);
            ContabilizarCobroCommand = new RelayCommand(OnContabilizarCobro, CanContabilizarCobro);
            ContabilizarGastoCommand = new RelayCommand(OnContabilizarGasto, CanContabilizarGasto);
            ContabilizarTraspasoCommand = new RelayCommand(OnContabilizarTraspaso, CanContabilizarTraspaso);
            ImprimirExtractoCommand = new RelayCommand(OnImprimirExtracto, CanImprimirExtracto);
            LoadedCommand = new RelayCommand(OnLoaded);
            SeleccionarDeudasCommand = new RelayCommand<IList>(OnSeleccionarDeudas);
            SeleccionarPendientesRecibirCommand = new RelayCommand<IList>(OnSeleccionarPendientesRecibir);
            CopiarNumeroDocumentoCommand = new RelayCommand(OnCopiarNumeroDocumento, CanCopiarNumeroDocumento);
            CopiarImportePendienteCommand = new RelayCommand(OnCopiarImportePendiente, CanCopiarImportePendiente);
            QuitarReservaEventoCommand = new RelayCommand(() => ReservaEventoSeleccionada = null, () => ReservaEventoSeleccionada is not null);
            CrearComandosEfectosLiquidados(); // «Pago de un efecto liquidado» (Carlos 11/12/26)

            // suscribirse a los cambios de ArqueoFondo.TotalArqueo para que cuando cambie actualicemos el importe del traspaso
            ArqueoFondo.PropertyChanged += ArqueoFondo_Changed;
        }


        #region "Propiedades"
        private ArqueoEfectivoModel _arqueoFondo;
        public ArqueoEfectivoModel ArqueoFondo
        {
            get => _arqueoFondo;
            set => SetProperty(ref _arqueoFondo, value);
        }
        private ClienteDTO _clienteCompletoSeleccionado;
        public ClienteDTO ClienteCompletoSeleccionado
        {
            get => _clienteCompletoSeleccionado;
            set => SetProperty(ref _clienteCompletoSeleccionado, value);
        }

        private string _clienteSeleccionado;
        public string ClienteSeleccionado
        {
            get => _clienteSeleccionado;
            set
            {
                if (SetProperty(ref _clienteSeleccionado, value))
                {
                    EntregaCliente = null; // Nesto#645: otro cliente, otra entrega
                    ReservaEventoSeleccionada = null; // 19/11/26: y sus reservas
                }
                _ = CargarDeudasCliente();
                (ContabilizarCobroCommand as IRelayCommand).NotifyCanExecuteChanged();
            }
        }

        private string _concepto;
        public string Concepto
        {
            get => _concepto;
            set
            {
                if (SetProperty(ref _concepto, TruncarSinTrim(value, 50)))
                {
                    ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
                }
            }
        }

        private string _conceptoAdicionalCobros;
        public string ConceptoAdicionalCobros
        {
            get => _conceptoAdicionalCobros;
            set => SetProperty(ref _conceptoAdicionalCobros, value);
        }

        private CuentaContableDTO _cuentaCobro;
        public CuentaContableDTO CuentaCobro
        {
            get => _cuentaCobro;
            set => SetProperty(ref _cuentaCobro, value);
        }
        private CuentaContableDTO _cuentaDestino;
        public CuentaContableDTO CuentaDestino
        {
            get => _cuentaDestino;
            set
            {
                _ = SetProperty(ref _cuentaDestino, value);
                ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
            }
        }

        private CuentaContableDTO _cuentaOrigen;
        public CuentaContableDTO CuentaOrigen
        {
            get => _cuentaOrigen;
            set
            {
                if (SetProperty(ref _cuentaOrigen, value))
                {
                    _ = CalcularSaldoCuentaOrigen();
                    ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
                }
            }
        }

        private string _delegacionUsuario;

        private IEnumerable<ExtractoClienteDTO> _deudasSeleccionadas;
        public IEnumerable<ExtractoClienteDTO> DeudasSeleccionadas
        {
            get => _deudasSeleccionadas;
            set => SetProperty(ref _deudasSeleccionadas, value);
        }
        private string _empresaTraspaso = Constantes.Empresas.EMPRESA_DEFECTO;
        public string EmpresaTraspaso
        {
            get => _empresaTraspaso;
            set
            {
                if (SetProperty(ref _empresaTraspaso, value))
                {
                    if (_empresaTraspaso == Constantes.Empresas.EMPRESA_ESPEJO)
                    {
                        FormaPagoEfectivoSeleccionada = true;
                    }
                    OnPropertyChanged(nameof(EmpresaTraspasoMarca));
                }
            }
        }
        public string EmpresaTraspasoMarca => EmpresaTraspaso == Constantes.Empresas.EMPRESA_DEFECTO ? string.Empty : "*";
        public bool EstaCuadradoConCajasPendientesRecibir => MovimientosCajaPendientesRecibirSeleccionados == null ||
            !MovimientosCajaPendientesRecibirSeleccionados.Any() ||
            MovimientosCajaPendientesRecibirSeleccionados.Sum(m => m.Importe) == ArqueoFondo.TotalArqueo;
        private bool _estaOcupado;
        /// <summary>
        /// Hay una contabilización en vuelo. Mientras está a true los tres botones de
        /// contabilizar se deshabilitan (Nesto#464: un doble clic en Cobros creó dos asientos
        /// porque la llamada tardó y el botón seguía vivo).
        /// </summary>
        public bool EstaOcupado
        {
            get => _estaOcupado;
            set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    (ContabilizarCobroCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                    (ContabilizarGastoCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                    (ContabilizarTraspasoCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }
        public bool EstaVisibleImporteACuenta => !PagoEfectoLiquidado && ImporteACuenta != 0; // con un efecto liquidado no hay «a cuenta»
        public bool EsUsuarioDeAdministracion => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION);
        private DateTime _fechaCobro;
        public DateTime FechaCobro
        {
            get => _fechaCobro;
            set => SetProperty(ref _fechaCobro, value);
        }
        private DateTime _fechaDesde = DateTime.Today;
        public DateTime FechaDesde
        {
            get => _fechaDesde;
            set
            {
                if (value > _fechaHasta)
                {
                    return;
                }
                if (!EsUsuarioDeAdministracion)
                {
                    TimeSpan dias = _fechaHasta - value;
                    if (dias.TotalDays > DIAS_ATRAS_PERMITIDOS)
                    {
                        return;
                    }
                }
                _ = SetProperty(ref _fechaDesde, value);
                OnPropertyChanged(nameof(FechaDesdeMinima));
                _ = CargarDatosIniciales();
            }
        }
        public DateTime FechaDesdeMinima => EsUsuarioDeAdministracion ? DateTime.MinValue : _fechaDesde.AddDays(-DIAS_ATRAS_PERMITIDOS);
        private DateTime _fechaHasta = DateTime.Today;
        public DateTime FechaHasta
        {
            get => _fechaHasta;
            set => SetProperty(ref _fechaHasta, value);
        }
        private decimal _fondoCaja;
        public decimal FondoCaja
        {
            get => _fondoCaja;
            set => SetProperty(ref _fondoCaja, value);
        }
        private bool _formaPagoEfectivoSeleccionada;
        public bool FormaPagoEfectivoSeleccionada
        {
            get => _formaPagoEfectivoSeleccionada;
            set
            {
                if (SetProperty(ref _formaPagoEfectivoSeleccionada, value))
                {
                    if (_formaPagoEfectivoSeleccionada)
                    {
                        FormaPagoTarjetaSeleccionada = false;
                        FormaPagoTransferenciaSeleccionada = false;
                        CuentaCobro = ListaCuentasCaja.Single(c => c.Cuenta == _cuentaCajaDefecto);
                        FormaPagoSeleccionada = FormaPagoDeLaLista(Constantes.FormasPago.EFECTIVO);
                    }
                    OnPropertyChanged(nameof(MostrarEntregaCliente)); // Nesto#645
                }
            }
        }
        private bool _formaPagoTarjetaSeleccionada;
        public bool FormaPagoTarjetaSeleccionada
        {
            get => _formaPagoTarjetaSeleccionada;
            set
            {
                if (value == true && EmpresaTraspaso == Constantes.Empresas.EMPRESA_ESPEJO)
                {
                    return;
                }
                if (SetProperty(ref _formaPagoTarjetaSeleccionada, value))
                {
                    if (_formaPagoTarjetaSeleccionada)
                    {
                        FormaPagoEfectivoSeleccionada = false;
                        FormaPagoTransferenciaSeleccionada = false;
                        CuentaCobro = ListaCuentasCaja.Single(c => c.Cuenta == _cuentaTarjetaDefecto);
                        FormaPagoSeleccionada = FormaPagoDeLaLista(Constantes.FormasPago.TARJETA);
                    }
                }
            }
        }
        private bool _formaPagoTransferenciaSeleccionada;
        public bool FormaPagoTransferenciaSeleccionada
        {
            get => _formaPagoTransferenciaSeleccionada;
            set
            {
                if (value == true && EmpresaTraspaso == Constantes.Empresas.EMPRESA_ESPEJO)
                {
                    return;
                }
                if (SetProperty(ref _formaPagoTransferenciaSeleccionada, value))
                {
                    if (_formaPagoTransferenciaSeleccionada)
                    {
                        FormaPagoEfectivoSeleccionada = false;
                        FormaPagoTarjetaSeleccionada = false;
                        CuentaCobro = ListaCuentasCaja.Single(c => c.Cuenta == _cuentaTarjetaDefecto);
                        FormaPagoSeleccionada = FormaPagoDeLaLista(Constantes.FormasPago.TRANSFERENCIA);
                    }
                }
            }
        }
        private FormaPago _formaPagoSeleccionada;
        public FormaPago FormaPagoSeleccionada
        {
            get => _formaPagoSeleccionada;
            set => SetProperty(ref _formaPagoSeleccionada, value);
        }
        private string _gastoNumeroFactura;
        public string GastoNumeroFactura
        {
            get => _gastoNumeroFactura;
            set
            {
                _ = SetProperty(ref _gastoNumeroFactura, value);
                (ContabilizarGastoCommand as IRelayCommand).NotifyCanExecuteChanged();
            }
        }
        private decimal _importe;
        public decimal Importe
        {
            get => _importe;
            set
            {
                if (SetProperty(ref _importe, value))
                {
                    ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
                    OnPropertyChanged(nameof(ImporteDescuadre));
                }
            }
        }
        public decimal ImporteACuenta => TotalCobrado > ImporteDeudasSeleccionadas ? TotalCobrado - ImporteDeudasSeleccionadas : 0;
        public decimal ImporteDescuadre => HayCajasPendientesDeRecibirSeleccionadas() ?
            ArqueoFondo.TotalArqueo - MovimientosCajaPendientesRecibirSeleccionados.Sum(m => m.Importe) :
            ArqueoFondo.TotalArqueo - _saldoCuentaOrigen - FondoCaja;
        private decimal _importeDeudasSeleccionadas;
        public decimal ImporteDeudasSeleccionadas
        {
            get => _importeDeudasSeleccionadas;
            set
            {
                _ = SetProperty(ref _importeDeudasSeleccionadas, value);
                OnPropertyChanged(nameof(ImporteACuenta));
                OnPropertyChanged(nameof(EstaVisibleImporteACuenta));
            }
        }
        private ObservableCollection<CuentaContableDTO> _listaCuentasCaja;
        public ObservableCollection<CuentaContableDTO> ListaCuentasCaja
        {
            get => _listaCuentasCaja;
            set => SetProperty(ref _listaCuentasCaja, value);
        }
        private ObservableCollection<ExtractoClienteDTO> _listaDeudas;
        public ObservableCollection<ExtractoClienteDTO> ListaDeudas
        {
            get => _listaDeudas;
            set => SetProperty(ref _listaDeudas, value);
        }
        private List<FormaPago> _listaFormaPago;
        public List<FormaPago> ListaFormaPago
        {
            get => _listaFormaPago;
            set => SetProperty(ref _listaFormaPago, value);
        }
        private IEnumerable<ContabilidadDTO> _movimientoCajaPendientesRecibirSeleccionado;
        public IEnumerable<ContabilidadDTO> MovimientoCajaPendientesRecibirSeleccionado
        {
            get => _movimientoCajaPendientesRecibirSeleccionado;
            set => SetProperty(ref _movimientoCajaPendientesRecibirSeleccionado, value);
        }
        private ObservableCollection<ContabilidadDTO> _movimientosCajaPendientesRecibir;
        public ObservableCollection<ContabilidadDTO> MovimientosCajaPendientesRecibir
        {
            get => _movimientosCajaPendientesRecibir;
            set => SetProperty(ref _movimientosCajaPendientesRecibir, value);
        }

        private IEnumerable<ContabilidadDTO> _movimientosCajaPendientesRecibirSeleccionados;
        public IEnumerable<ContabilidadDTO> MovimientosCajaPendientesRecibirSeleccionados
        {
            get => _movimientosCajaPendientesRecibirSeleccionados;
            set => SetProperty(ref _movimientosCajaPendientesRecibirSeleccionados, value);
        }

        private ObservableCollection<ContabilidadDTO> _movimientosEfectivoDia;
        public ObservableCollection<ContabilidadDTO> MovimientosEfectivoDia
        {
            get => _movimientosEfectivoDia;
            set
            {
                if (SetProperty(ref _movimientosEfectivoDia, value))
                {
                    OnPropertyChanged(nameof(ImporteDescuadre));
                }
            }
        }
        private ObservableCollection<ContabilidadDTO> _movimientosTarjetaDia;
        public ObservableCollection<ContabilidadDTO> MovimientosTarjetaDia
        {
            get => _movimientosTarjetaDia;
            set => SetProperty(ref _movimientosTarjetaDia, value);
        }
        private bool _puedeContabilizarDescuadrado;
        public bool PuedeContabilizarDescuadrado
        {
            get => _puedeContabilizarDescuadrado;
            set => SetProperty(ref _puedeContabilizarDescuadrado, value);
        }


        private ProveedorDTO _proveedorGasto;
        public ProveedorDTO ProveedorGasto
        {
            get => _proveedorGasto;
            set
            {
                _ = SetProperty(ref _proveedorGasto, value);
                (ContabilizarGastoCommand as IRelayCommand).NotifyCanExecuteChanged();
            }
        }

        private decimal _totalCobrado;
        public decimal TotalCobrado
        {
            get => _totalCobrado;
            set
            {
                _ = SetProperty(ref _totalCobrado, value);
                OnPropertyChanged(nameof(ImporteACuenta));
                OnPropertyChanged(nameof(EstaVisibleImporteACuenta));
                NotificarCambio();
                (ContabilizarCobroCommand as IRelayCommand).NotifyCanExecuteChanged();
            }
        }

        // ---------------- Nesto#645: «Entrega el cliente» y el cambio (tiendas, en efectivo) ----------------

        public bool EsUsuarioDeTienda => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS);

        /// <summary>Nesto#645: en las tiendas y cobrando en efectivo se teclea lo que entrega el cliente y Nesto da el cambio.</summary>
        public bool MostrarEntregaCliente => EsUsuarioDeTienda && FormaPagoEfectivoSeleccionada;

        private decimal? _entregaCliente;
        /// <summary>Nesto#645: lo que entrega el cliente en efectivo. Solo sirve para calcular el cambio: no se contabiliza.</summary>
        public decimal? EntregaCliente
        {
            get => _entregaCliente;
            set
            {
                if (SetProperty(ref _entregaCliente, value))
                {
                    NotificarCambio();
                }
            }
        }

        /// <summary>Nesto#645: entregado − total cobrado. Null sin entrega; negativo si lo entregado no llega.</summary>
        public decimal? Cambio => CalcularCambio(EntregaCliente, TotalCobrado);

        public string TextoCambio
        {
            get
            {
                decimal? cambio = Cambio;
                if (cambio is null)
                {
                    return string.Empty;
                }
                var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
                return cambio.Value >= 0
                    ? $"Cambio: {cambio.Value.ToString("C", es)}"
                    : $"Faltan {(-cambio.Value).ToString("C", es)}";
            }
        }

        /// <summary>Nesto#645: la regla del cambio. Sin entrega (o a cero), no hay cambio que dar.</summary>
        internal static decimal? CalcularCambio(decimal? entregado, decimal aCobrar)
        {
            if (entregado is null || entregado.Value <= 0)
            {
                return null;
            }
            return Math.Round(entregado.Value - aCobrar, 2, MidpointRounding.AwayFromZero);
        }

        private void NotificarCambio()
        {
            OnPropertyChanged(nameof(Cambio));
            OnPropertyChanged(nameof(TextoCambio));
        }

        // ---------------- Nesto#645: cobro de la factura recién creada (desde el detalle del pedido) ----------------

        /// <summary>Nesto#645: se lanza cuando el cobro se ha contabilizado (asiento creado). El diálogo de cobro se cierra con él.</summary>
        public event EventHandler CobroContabilizado;

        /// <summary>
        /// Nesto#645: las deudas que se han marcado solas (las del documento con el que se abrió el cobro). La vista las selecciona
        /// en la lista, que es la que marca lo que se cobra.
        /// </summary>
        public event EventHandler<IReadOnlyList<ExtractoClienteDTO>> DeudasPreseleccionadas;

        private (string Empresa, string Documento)? _preseleccion;

        /// <summary>
        /// Nesto#645: prepara el cobro de un documento (la factura recién creada): carga la caja, el cliente y sus deudas y deja
        /// marcados los efectos pendientes de ese documento (de esa empresa) con su importe como total cobrado.
        /// </summary>
        public async Task PrepararCobroAsync(string empresa, string cliente, string contacto, string documento)
        {
            _preseleccion = string.IsNullOrWhiteSpace(documento) ? null : (empresa?.Trim(), documento.Trim());
            try
            {
                await CargarDatosIniciales();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("No se han podido cargar los datos de la caja: " + ex.Message);
                return;
            }
            ClienteCompletoSeleccionado ??= new ClienteDTO { empresa = empresa?.Trim(), cliente = cliente?.Trim(), contacto = contacto?.Trim() };
            _clienteSeleccionado = cliente?.Trim();
            OnPropertyChanged(nameof(ClienteSeleccionado));
            try
            {
                await CargarDeudasCliente();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
            (ContabilizarCobroCommand as IRelayCommand).NotifyCanExecuteChanged();
        }

        /// <summary>Nesto#645: las deudas de la lista que son del documento a preseleccionar (con algo pendiente).</summary>
        internal static List<ExtractoClienteDTO> DeudasDelDocumento(IEnumerable<ExtractoClienteDTO> deudas, string empresa, string documento)
        {
            if (deudas is null || string.IsNullOrWhiteSpace(documento))
            {
                return [];
            }
            return deudas.Where(d => d.ImportePendiente != 0 &&
                    string.Equals(d.Documento?.Trim(), documento.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(empresa) || string.Equals(d.Empresa?.Trim(), empresa.Trim(), StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        private void AplicarPreseleccion()
        {
            if (_preseleccion is null || ListaDeudas is null)
            {
                return;
            }
            var marcadas = DeudasDelDocumento(ListaDeudas, _preseleccion.Value.Empresa, _preseleccion.Value.Documento);
            if (!marcadas.Any())
            {
                return;
            }
            TotalCobrado = 0; // para que el total cobrado se ponga con lo marcado
            OnSeleccionarDeudas(marcadas);
            DeudasPreseleccionadas?.Invoke(this, marcadas);
        }
        private decimal _totalGasto;
        public decimal TotalGasto
        {
            get => _totalGasto;
            set
            {
                _ = SetProperty(ref _totalGasto, value);
                (ContabilizarGastoCommand as IRelayCommand).NotifyCanExecuteChanged();
            }
        }

        #endregion





        // ---------------- 19/11/26 (caso 33895): reservas de eventos sin pagar, cobrables en Cajas ----------------

        private ObservableCollection<ReservaEventoCaja> _listaReservasEvento = [];
        /// <summary>Las reservas de eventos sin pagar del cliente: se cobran aquí, con la forma de pago de siempre.</summary>
        public ObservableCollection<ReservaEventoCaja> ListaReservasEvento
        {
            get => _listaReservasEvento;
            set
            {
                if (SetProperty(ref _listaReservasEvento, value))
                {
                    OnPropertyChanged(nameof(HayReservasEvento));
                }
            }
        }

        public bool HayReservasEvento => ListaReservasEvento?.Any() == true;

        private ReservaEventoCaja _reservaEventoSeleccionada;
        /// <summary>
        /// La reserva que se va a cobrar. Se cobra SOLA (sin facturas marcadas) y pone su señal en «Total cobrado» (la señal se
        /// cobra entera o no se cobra).
        /// </summary>
        public ReservaEventoCaja ReservaEventoSeleccionada
        {
            get => _reservaEventoSeleccionada;
            set
            {
                if (SetProperty(ref _reservaEventoSeleccionada, value))
                {
                    if (value is not null)
                    {
                        TotalCobrado = value.Importe;
                    }
                    else if (ImporteDeudasSeleccionadas == 0)
                    {
                        TotalCobrado = 0;
                    }
                    OnPropertyChanged(nameof(TextoReservaEvento));
                    QuitarReservaEventoCommand?.NotifyCanExecuteChanged();
                    (ContabilizarCobroCommand as IRelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Lo que se va a hacer al contabilizar con la reserva marcada (o por qué no se puede).</summary>
        public string TextoReservaEvento => ReservaEventoSeleccionada is null ? string.Empty
            : !ReservaEventoSeleccionada.Cobrable ? ReservaEventoSeleccionada.Motivo
            : $"Al contabilizar se cobra la señal ({Euros(ReservaEventoSeleccionada.Importe)}), la clienta queda inscrita, se factura " +
              "el curso y se emite su cupón. La señal se cobra sola, sin facturas.";

        public IRelayCommand QuitarReservaEventoCommand { get; private set; }

        private static string Euros(decimal importe) => importe.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));

        /// <summary>Por qué no se puede cobrar ahora la reserva marcada (de usted), o null.</summary>
        internal string MotivoNoCobrarReserva()
        {
            ReservaEventoCaja reserva = ReservaEventoSeleccionada;
            if (reserva is null)
            {
                return null;
            }
            if (!reserva.Cobrable)
            {
                return reserva.Motivo ?? "Esta reserva no se puede cobrar en Cajas.";
            }
            if (DeudasSeleccionadas?.Any() == true)
            {
                return "La señal del evento se cobra sola: quite la selección de las facturas (o cóbrelas antes) y vuelva a contabilizar.";
            }
            if (Math.Round(TotalCobrado, 2, MidpointRounding.AwayFromZero) != Math.Round(reserva.Importe, 2, MidpointRounding.AwayFromZero))
            {
                return $"La señal se cobra entera o no se cobra: el total cobrado tiene que ser {Euros(reserva.Importe)}.";
            }
            if (EmpresaTraspaso != Constantes.Empresas.EMPRESA_DEFECTO)
            {
                return "La señal del evento se cobra en la empresa 1: quite la marca de la otra empresa.";
            }
            if (FormaPagoSeleccionada is null || string.IsNullOrWhiteSpace(FormaPagoSeleccionada.formaPago))
            {
                return "Elija la forma de pago.";
            }
            return null;
        }

        private async Task CobrarReservaEvento()
        {
            string motivo = MotivoNoCobrarReserva();
            if (motivo is not null)
            {
                _dialogService.ShowError(motivo);
                return;
            }
            ReservaEventoCaja reserva = ReservaEventoSeleccionada;
            try
            {
                ResultadoCobroReservaEventoCaja resultado = await _clientesService.CobrarReservaEvento(reserva.InscripcionId, new CobroReservaEventoCaja
                {
                    FormaPago = FormaPagoSeleccionada.formaPago,
                    Importe = Math.Round(TotalCobrado, 2, MidpointRounding.AwayFromZero),
                    CuentaCobro = CuentaCobro?.Cuenta,
                    Fecha = FechaCobro.Date,
                    Diario = _diarioCaja,
                    Delegacion = _delegacionUsuario,
                    FormaVenta = _formaVentaUsuario,
                    ConceptoAdicional = ConceptoAdicionalCobros
                });
                _dialogService.ShowNotification(resultado?.Mensaje ?? $"Cobrada la señal de «{reserva.Evento}».");
                ConceptoAdicionalCobros = string.Empty;
                EntregaCliente = null;
                ReservaEventoSeleccionada = null;
                CobroContabilizado?.Invoke(this, EventArgs.Empty);
                await CargarDatosIniciales();
                await CargarDeudasCliente();
                TotalCobrado = 0;
            }
            catch (Exception ex)
            {
                // El mensaje de la API ya dice qué ha pasado (importe, permisos, ya cobrada…) y que no se ha cobrado nada
                _dialogService.ShowError(ex.Message);
                await CargarReservasEvento();
            }
        }

        private async Task CargarReservasEvento()
        {
            string cliente = ClienteSeleccionado;
            List<ReservaEventoCaja> reservas;
            try
            {
                reservas = string.IsNullOrWhiteSpace(cliente) ? [] : await _clientesService.LeerReservasEventoSinPagar(cliente) ?? [];
            }
            catch (Exception)
            {
                // Sin las reservas el cobro normal sigue funcionando: no se interrumpe a quien está cobrando
                reservas = [];
            }
            int? marcada = ReservaEventoSeleccionada?.InscripcionId;
            ListaReservasEvento = [.. reservas];
            ReservaEventoSeleccionada = marcada.HasValue ? ListaReservasEvento.FirstOrDefault(r => r.InscripcionId == marcada.Value) : null;
        }

        #region Comandos
        // Nesto#511 (incidencia 510 de Aida): copiar el documento o el pendiente de la deuda bajo el cursor con el botón
        // derecho. La lista selecciona por filas (así se marca la deuda a cobrar) y Ctrl+C copia la fila entera; la vista
        // fija la deuda en el clic derecho (hit-test, asunto de vista) sin tocar la selección, como en Agencias.
        private ExtractoClienteDTO _deudaBajoCursor;

        public void EstablecerDeudaBajoCursor(ExtractoClienteDTO deuda)
        {
            _deudaBajoCursor = deuda;
            CopiarNumeroDocumentoCommand?.NotifyCanExecuteChanged();
            CopiarImportePendienteCommand?.NotifyCanExecuteChanged();
        }

        /// <summary>Para los tests (el portapapeles exige STA).</summary>
        internal Action<string> CopiarAlPortapapeles { get; set; } =
            texto => ClipboardHelper.CopyToClipboard(System.Net.WebUtility.HtmlEncode(texto), texto);

        public IRelayCommand CopiarNumeroDocumentoCommand { get; private set; }
        private bool CanCopiarNumeroDocumento() => !string.IsNullOrWhiteSpace(_deudaBajoCursor?.Documento);
        private void OnCopiarNumeroDocumento() => Copiar(_deudaBajoCursor?.Documento?.Trim());

        public IRelayCommand CopiarImportePendienteCommand { get; private set; }
        private bool CanCopiarImportePendiente() => _deudaBajoCursor != null;
        private void OnCopiarImportePendiente()
        {
            if (_deudaBajoCursor != null)
            {
                Copiar(TextoImportePendiente(_deudaBajoCursor.ImportePendiente));
            }
        }

        /// <summary>«1234,50»: sin símbolo de moneda ni separador de miles, para pegarlo en un campo de importe.</summary>
        internal static string TextoImportePendiente(decimal importe) =>
            importe.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));

        private void Copiar(string texto)
        {
            if (string.IsNullOrEmpty(texto))
            {
                return;
            }
            try
            {
                CopiarAlPortapapeles(texto);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("No se ha podido copiar al portapapeles: " + ex.Message);
            }
        }

        public ICommand CambiarEmpresaTraspasoCommand { get; private set; }
        private void OnCambiarEmpresaTraspaso()
        {
            EmpresaTraspaso = (EmpresaTraspaso == Constantes.Empresas.EMPRESA_DEFECTO)
                ? Constantes.Empresas.EMPRESA_ESPEJO
                : Constantes.Empresas.EMPRESA_DEFECTO;
        }
        public ICommand ContabilizarCobroCommand { get; private set; }
        private bool CanContabilizarCobro()
        {
            if (PagoEfectoLiquidado)
            {
                return !EstaOcupado && EfectoLiquidadoSeleccionado is not null && TotalCobrado > 0 && ClienteSeleccionado is not null;
            }
            return !EstaOcupado && (ImporteDeudasSeleccionadas > 0 || TotalCobrado != 0 || ReservaEventoSeleccionada is not null) && ClienteSeleccionado is not null;
        }

        // Nesto#464: una sola contabilización a la vez. El guard de dentro es necesario además del
        // CanExecute porque RelayCommand.Execute no comprueba CanExecute.
        private async void OnContabilizarCobro()
        {
            if (EstaOcupado)
            {
                return;
            }
            // Carlos 28/12/26: ningún cobro (a cuenta, de una deuda, de un efecto o de una señal) a una ficha anulada. Devolver dinero, sí.
            if (TotalCobrado >= 0 && ClienteCompletoSeleccionado?.estado < 0)
            {
                _dialogService.ShowError(MensajeClienteAnulado(ClienteCompletoSeleccionado));
                return;
            }
            try
            {
                EstaOcupado = true;
                if (PagoEfectoLiquidado)
                {
                    await ContabilizarEfectoLiquidado(); // Carlos 11/12/26: por la API, que decide qué hacer
                }
                else if (ReservaEventoSeleccionada is not null)
                {
                    await CobrarReservaEvento(); // 19/11/26: la señal de un evento, por la API
                }
                else
                {
                    await ContabilizarCobro();
                }
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        internal static string MensajeClienteAnulado(ClienteDTO cliente) =>
            $"El cliente {cliente.cliente?.Trim()}, contacto {cliente.contacto?.Trim()}, está anulado: no se le puede apuntar un cobro. " +
            "Compruebe el número; si de verdad es esa ficha, recupérela antes de cobrar.";

        private async Task ContabilizarCobro()
        {

            List<PreContabilidadDTO> lineas = [];
            var importeRestante = Math.Round(TotalCobrado, 2, MidpointRounding.AwayFromZero);
            TotalCobrado = Math.Round(TotalCobrado, 2, MidpointRounding.AwayFromZero);

            // ELMAH 05/10/26 (Reina, cliente 26552): el reparto para en cuanto el importe llega a cero, así
            // que los abonos (pendiente negativo) van PRIMERO: suman a lo que hay que repartir. Si iban
            // detrás de las facturas no se aplicaban y lo de «a cuenta» no cuadraba.
            foreach (var deuda in DeudasSeleccionadas.OrderBy(d => d.ImportePendiente < 0 ? 0 : 1))
            {
                decimal importeApunte = 0;
                string esPagoACuenta = importeRestante < deuda.ImportePendiente ? " a cta." : string.Empty;

                if (deuda.ImportePendiente >= importeRestante)
                {
                    importeApunte = importeRestante;
                    importeRestante = 0;
                }
                else
                {
                    importeApunte = deuda.ImportePendiente;
                    importeRestante -= deuda.ImportePendiente;
                }
                string tipoApunte = NombreTipo(deuda);
                string pagoODevolucion = importeApunte > 0 ? "S/Pago" : "Devolución";

                PreContabilidadDTO linea = new()
                {
                    // Nesto#561: sin relleno, para que vaya en la misma contrapartida que lo «a cuenta» de su empresa
                    Empresa = deuda.Empresa?.Trim(),
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CLIENTE,
                    Cuenta = deuda.Cliente,
                    Contacto = deuda.Contacto,
                    Concepto = $"{pagoODevolucion} {tipoApunte} {deuda.Documento}/{deuda.Efecto}{esPagoACuenta}",
                    Debe = importeApunte < 0 ? -importeApunte : 0,
                    Haber = importeApunte > 0 ? importeApunte : 0,
                    Fecha = DateOnly.FromDateTime(FechaCobro),
                    FechaVto = DateOnly.FromDateTime(deuda.Vencimiento),
                    Documento = deuda.Documento,
                    Efecto = deuda.Efecto,
                    Asiento = 1,
                    Diario = _diarioCaja,
                    Delegacion = _delegacionUsuario,
                    FormaVenta = deuda.FormaVenta,
                    FormaPago = FormaPagoSeleccionada.formaPago,
                    Ruta = deuda.Ruta,
                    Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                    Liquidado = deuda.Id,
                    Vendedor = deuda.Vendedor,
                    Usuario = _configuracion.usuario,
                    FechaModificacion = DateTime.Now
                };
                if (!EsUsuarioDeAdministracion)
                {
                    linea.Concepto += $" a {_configuracion.UsuarioSinDominio}";
                }
                lineas.Add(linea);
                if (importeRestante <= 0)
                {
                    break;
                }
            }

            if (importeRestante != ImporteACuenta)
            {
                // Antes era una excepción sin controlar (se cerraba la acción y solo quedaba en ELMAH)
                _dialogService.ShowError($"No se ha contabilizado el cobro: al repartirlo entre las deudas elegidas quedan {importeRestante:c} " +
                    $"y a cuenta deberían quedar {ImporteACuenta:c}. Vuelve a elegir las deudas y el importe; si se repite, avisa a Administración.");
                return;
            }

            // Metemos una línea por el importe pagado a cuenta
            if (importeRestante != 0)  // no hay ninguna deuda seleccionada
            {
                PreContabilidadDTO linea = new()
                {
                    // Incidencia 1710: si todas las deudas son de una empresa, lo que sobra va a esa (salvo el atajo a mano).
                    // Sin relleno (Nesto#561), para que vaya en la misma contrapartida que las deudas de su empresa.
                    Empresa = ReglaEmpresaACuentaCobro.Empresa(EmpresaTraspaso, DeudasSeleccionadas?.Select(d => d.Empresa)),
                    TipoApunte = Constantes.TiposApunte.PAGO,
                    TipoCuenta = Constantes.TiposCuenta.CLIENTE,
                    Cuenta = ClienteCompletoSeleccionado.cliente,
                    Contacto = ClienteCompletoSeleccionado.contacto,
                    Concepto = $"S/Pago a cuenta",
                    Debe = importeRestante < 0 ? -importeRestante : 0,
                    Haber = importeRestante > 0 ? importeRestante : 0,
                    Fecha = DateOnly.FromDateTime(FechaCobro),
                    FechaVto = DateOnly.FromDateTime(FechaCobro),
                    Documento = "A CUENTA",
                    Asiento = 1,
                    Diario = _diarioCaja,
                    Delegacion = _delegacionUsuario,
                    FormaVenta = _formaVentaUsuario,
                    FormaPago = FormaPagoSeleccionada.formaPago,
                    Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                    Usuario = _configuracion.usuario,
                    FechaModificacion = DateTime.Now
                };
                if (!EsUsuarioDeAdministracion)
                {
                    linea.Concepto += $" a {_configuracion.UsuarioSinDominio}";
                }
                lineas.Add(linea);
            }


            // Creamos la contrapartida al banco: una por empresa y cada una por lo cobrado EN ESA EMPRESA
            // (Nesto#514: llevaban todas el total cobrado y, con facturas de dos empresas, descuadraban las dos).
            // Lo «a cuenta» va en la empresa que dice ReglaEmpresaACuentaCobro, así que entra en el importe de esa empresa.
            var empresas = lineas.Select(e => e.Empresa).Distinct().ToList();
            foreach (var empresa in empresas)
            {
                decimal importeEmpresa = lineas.Where(l => l.Empresa == empresa).Sum(l => l.Haber - l.Debe);
                var deudasEmpresa = DeudasSeleccionadas.Where(d => d.Empresa?.Trim() == empresa).ToList();
                var deudaConMayorImporte = deudasEmpresa.OrderByDescending(e => e.Importe).FirstOrDefault();
                string tipoApunteContrapartida = NombreTipo(deudaConMayorImporte);
                string pagoODevolucion = importeEmpresa > 0 ? "Pago" : "Devolución";
                if (deudaConMayorImporte is not null)
                {
                    string coletillaYOtros = string.Empty;
                    if (deudaConMayorImporte.ImportePendiente < importeEmpresa || deudasEmpresa.Count > 1)
                    {
                        coletillaYOtros = " y otros";
                    }
                    else if (deudaConMayorImporte.ImportePendiente > importeEmpresa)
                    {
                        coletillaYOtros = " a cta.";
                    }
                    PreContabilidadDTO contrapartida = new()
                    {
                        Empresa = empresa,
                        TipoApunte = Constantes.TiposApunte.PAGO,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = CuentaCobro.Cuenta,
                        Concepto = $"{pagoODevolucion} c/{deudaConMayorImporte.Cliente}/{deudaConMayorImporte.Contacto} {tipoApunteContrapartida} {deudaConMayorImporte.Documento}/{deudaConMayorImporte.Efecto}{coletillaYOtros}",
                        Debe = importeEmpresa > 0 ? importeEmpresa : 0,
                        Haber = importeEmpresa < 0 ? -importeEmpresa : 0,
                        Fecha = DateOnly.FromDateTime(FechaCobro),
                        FechaVto = DateOnly.FromDateTime(deudaConMayorImporte.Vencimiento),
                        Documento = deudaConMayorImporte.Documento,
                        Asiento = 1,
                        Diario = _diarioCaja,
                        Delegacion = deudaConMayorImporte.Delegacion,
                        FormaVenta = deudaConMayorImporte.FormaVenta,
                        FormaPago = FormaPagoSeleccionada.formaPago,
                        Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                        Usuario = _configuracion.usuario,
                        FechaModificacion = DateTime.Now
                    };
                    lineas.Add(contrapartida);
                }
                else
                {
                    // Empresa sin deudas elegidas: solo lleva lo «a cuenta»
                    PreContabilidadDTO contrapartida = new()
                    {
                        Empresa = empresa,
                        TipoApunte = Constantes.TiposApunte.PAGO,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = CuentaCobro.Cuenta,
                        Concepto = $"{pagoODevolucion} c/{ClienteCompletoSeleccionado.cliente}/{ClienteCompletoSeleccionado.contacto} {tipoApunteContrapartida}",
                        Debe = importeEmpresa > 0 ? importeEmpresa : 0,
                        Haber = importeEmpresa < 0 ? -importeEmpresa : 0,
                        Fecha = DateOnly.FromDateTime(FechaCobro),
                        FechaVto = DateOnly.FromDateTime(FechaCobro),
                        Documento = "A CUENTA",
                        Asiento = 1,
                        Diario = _diarioCaja,
                        Delegacion = _delegacionUsuario,
                        FormaVenta = _formaVentaUsuario,
                        FormaPago = FormaPagoSeleccionada.formaPago,
                        Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                        Usuario = _configuracion.usuario,
                        FechaModificacion = DateTime.Now
                    };
                    if (!EsUsuarioDeAdministracion)
                    {
                        contrapartida.Concepto += $" a {_configuracion.UsuarioSinDominio}";
                    }
                    if (contrapartida.Concepto.Length > 50)
                    {
                        contrapartida.Concepto = contrapartida.Concepto[..50];
                    }
                    lineas.Add(contrapartida);
                }
            }

            try
            {
                foreach (var linea in lineas)
                {
                    linea.Concepto = Truncar($"{linea.Concepto} {ConceptoAdicionalCobros}", 50);
                }
                int asiento = await Servicio.Contabilizar(lineas);
                if (asiento <= 0)
                {
                    _dialogService.ShowError($"No se ha podido contabilizar el cobro");
                }
                else
                {
                    // Nesto#561: la API contabiliza cada empresa por separado (un asiento por empresa) y devuelve el de la 1
                    _dialogService.ShowNotification(empresas.Count > 1
                        ? $"Creados los asientos del cobro, uno por empresa ({string.Join(" y ", empresas)}); el de la empresa {Constantes.Empresas.EMPRESA_DEFECTO.Trim()} es el {asiento}"
                        : empresas.Single() == Constantes.Empresas.EMPRESA_DEFECTO.Trim()
                            ? $"Creado asiento {asiento} correctamente"
                            : $"Creado asiento {asiento} de la empresa {empresas.Single()} correctamente");
                    ConceptoAdicionalCobros = string.Empty;
                    _preseleccion = null; // Nesto#645: lo marcado ya está cobrado
                    EntregaCliente = null;
                    CobroContabilizado?.Invoke(this, EventArgs.Empty);
                    await CargarDatosIniciales();
                    await CargarDeudasCliente();
                    TotalCobrado = 0;
                    if (!string.IsNullOrEmpty(EmpresaTraspasoMarca))
                    {
                        CambiarEmpresaTraspasoCommand.Execute(null);
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al contabilizar el diario.\n" + ex.Message);
            }
        }

        public ICommand ContabilizarGastoCommand { get; private set; }
        private bool CanContabilizarGasto()
        {
            return !EstaOcupado && ProveedorGasto is not null &&
            !string.IsNullOrEmpty(ProveedorGasto.Proveedor) &&
            TotalGasto != 0 &&
            !string.IsNullOrEmpty(GastoNumeroFactura);
        }

        private async void OnContabilizarGasto()
        {
            if (EstaOcupado)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                await ContabilizarGasto();
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task ContabilizarGasto()
        {
            if (TotalGasto < 0 && !_dialogService.ShowConfirmationAnswer("Gasto negativo", "¿Está seguro que desea contabilizar un gasto negativo?"))
            {
                return;
            }
            string subcadenaGastoNumeroFactura = GastoNumeroFactura.Length >= 10 ? GastoNumeroFactura[..10] : GastoNumeroFactura;
            PreContabilidadDTO linea = new()
            {
                Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                TipoApunte = Constantes.TiposApunte.PAGO,
                TipoCuenta = Constantes.TiposCuenta.PROVEEDOR,
                Cuenta = ProveedorGasto.Proveedor,
                Contacto = ProveedorGasto.Contacto,
                Concepto = $"N/Pago {GastoNumeroFactura} P/{ProveedorGasto.Proveedor}",
                Debe = TotalGasto,
                Fecha = DateOnly.FromDateTime(FechaCobro),
                FechaVto = DateOnly.FromDateTime(FechaCobro),
                Documento = subcadenaGastoNumeroFactura,
                FacturaProveedor = GastoNumeroFactura,
                Asiento = 1,
                Diario = _diarioCaja,
                Delegacion = _delegacionUsuario,
                FormaVenta = _formaVentaUsuario,
                FormaPago = Constantes.FormasPago.EFECTIVO,
                Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                Contrapartida = _cuentaCajaDefecto,
                Usuario = _configuracion.usuario,
                FechaModificacion = DateTime.Now
            };
            if (!EsUsuarioDeAdministracion)
            {
                linea.Concepto += $" caja {_configuracion.UsuarioSinDominio}";
            }
            try
            {
                int asiento = await Servicio.Contabilizar(linea);
                if (asiento <= 0)
                {
                    _dialogService.ShowError($"No se ha podido contabilizar el gasto");
                }
                else
                {
                    _dialogService.ShowNotification($"Creado asiento {asiento} correctamente");
                    await CargarDatosIniciales();
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al contabilizar el gasto.\n" + ex.Message);
            }
        }

        public ICommand ContabilizarTraspasoCommand { get; private set; }
        private bool CanContabilizarTraspaso()
        {
            return !EstaOcupado && Importe != 0 && CuentaOrigen is not null && CuentaDestino is not null && !string.IsNullOrEmpty(Concepto) && CuentaOrigen.Cuenta != CuentaDestino.Cuenta
                && ((PuedeContabilizarDescuadrado && EstaCuadradoConCajasPendientesRecibir) || ImporteDescuadre == 0);
        }
        private async void OnContabilizarTraspaso()
        {
            var delegacion = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto);
            var formaVenta = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.FormaVentaDefecto);

            decimal saldoEspejo = 0;
            try
            {
                EstaOcupado = true;
                if (!PuedeContabilizarDescuadrado)
                {
                    if (!string.IsNullOrEmpty(EmpresaTraspasoMarca))
                    {
                        CambiarEmpresaTraspasoCommand.Execute(null);
                    }
                    saldoEspejo = await Servicio.SaldoCuenta(Constantes.Empresas.EMPRESA_ESPEJO, CuentaOrigen.Cuenta, _fechaHasta);
                    if (saldoEspejo != 0)
                    {
                        PreContabilidadDTO lineaEspejo = new()
                        {
                            Empresa = Constantes.Empresas.EMPRESA_ESPEJO,
                            TipoApunte = Constantes.TiposApunte.PASO_A_CARTERA,
                            TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                            Cuenta = CuentaOrigen.Cuenta,
                            Concepto = Truncar(Concepto, 50),
                            Haber = saldoEspejo,
                            Fecha = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                            FechaVto = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                            Documento = "TRASP_CAJA",
                            Asiento = 1,
                            Diario = Constantes.DiariosContables.DIARIO_TRASPASOS_CAJA,
                            Delegacion = delegacion,
                            FormaVenta = formaVenta,
                            Contrapartida = CuentaDestino.Cuenta,
                            Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                            Usuario = _configuracion.usuario,
                            FechaModificacion = DateTime.Now
                        };
                        int asientoEspejo = await Servicio.Contabilizar(lineaEspejo);
                        if (asientoEspejo <= 0)
                        {
                            _dialogService.ShowError("No se ha podido contabilizar el asiento");
                        }
                        else
                        {
                            if (saldoEspejo == Importe)
                            {
                                _ = await Servicio.PuntearPorImporte(Constantes.Empresas.EMPRESA_ESPEJO, CuentaOrigen.Cuenta, Importe);
                                _dialogService.ShowNotification($"Creado asiento {asientoEspejo} correctamente");
                                await CargarDatosIniciales();
                                ArqueoFondo.VaciarArqueo();
                                Importe = 0;
                            }
                        }
                    }
                }

                if (saldoEspejo == Importe || Importe == 0)
                {
                    return;
                }

                List<PreContabilidadDTO> lineasContabilizar = [];

                if (HayCajasPendientesDeRecibirSeleccionadas())
                {
                    foreach (var mov in MovimientosCajaPendientesRecibirSeleccionados)
                    {
                        PreContabilidadDTO linea = new()
                        {
                            Empresa = mov.Empresa,
                            TipoApunte = Constantes.TiposApunte.PASO_A_CARTERA,
                            TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                            Cuenta = CuentaOrigen.Cuenta,
                            Concepto = Concepto,
                            Haber = mov.Importe,
                            Fecha = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                            FechaVto = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                            Documento = "TRASP_CAJA",
                            Asiento = 1,
                            Diario = Constantes.DiariosContables.DIARIO_TRASPASOS_CAJA,
                            Delegacion = delegacion,
                            FormaVenta = formaVenta,
                            Contrapartida = CuentaDestino.Cuenta,
                            Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                            Usuario = _configuracion.usuario,
                            FechaModificacion = DateTime.Now
                        };
                        lineasContabilizar.Add(linea);
                    }
                }
                else
                {
                    PreContabilidadDTO linea = new()
                    {
                        Empresa = EmpresaTraspaso,
                        TipoApunte = Constantes.TiposApunte.PASO_A_CARTERA,
                        TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                        Cuenta = CuentaOrigen.Cuenta,
                        Concepto = Concepto,
                        Haber = Importe - saldoEspejo,
                        Fecha = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                        FechaVto = new DateOnly(_fechaHasta.Year, _fechaHasta.Month, _fechaHasta.Day),
                        Documento = "TRASP_CAJA",
                        Asiento = 1,
                        Diario = Constantes.DiariosContables.DIARIO_TRASPASOS_CAJA,
                        Delegacion = delegacion,
                        FormaVenta = formaVenta,
                        Contrapartida = CuentaDestino.Cuenta,
                        Origen = Constantes.Empresas.EMPRESA_DEFECTO,
                        Usuario = _configuracion.usuario,
                        FechaModificacion = DateTime.Now
                    };
                    lineasContabilizar.Add(linea);
                }

                try
                {
                    List<(int asiento, decimal importe, string empresa)> asientos = [];

                    foreach (var lineaContabilizar in lineasContabilizar)
                    {
                        lineaContabilizar.Concepto = Truncar($"{lineaContabilizar.Concepto}", 50);
                        int asiento = await Servicio.Contabilizar(lineaContabilizar);
                        decimal importe = lineaContabilizar.Debe + lineaContabilizar.Haber;
                        string empresa = lineaContabilizar.Empresa;
                        asientos.Add((asiento, importe, empresa));
                    }

                    foreach (var (asiento, importe, empresa) in asientos)
                    {
                        if (asiento <= 0)
                        {
                            _dialogService.ShowError("No se ha podido contabilizar el asiento");
                        }
                        else
                        {
                            _ = await Servicio.PuntearPorImporte(empresa, CuentaOrigen.Cuenta, importe);
                            _dialogService.ShowNotification($"Creado asiento {asiento} correctamente");
                            await CargarDatosIniciales();
                            ArqueoFondo.VaciarArqueo();
                            Importe = 0;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _dialogService.ShowError("Error al contabilizar el diario.\n" + ex.Message);
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al contabilizar el traspaso.\n" + ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }


        }

        public ICommand ImprimirExtractoCommand { get; private set; }
        private bool CanImprimirExtracto()
        {
            return true;
        }

        private async void OnImprimirExtracto()
        {
            foreach (var empresa in MovimientosEfectivoDia.Select(e => e.Empresa).Distinct())
            {
                // Nesto#340 (retirada de flags 20/08/26): MotorPdfExtractoContable llevaba
                // semanas al 100% en QuestPDF (defecto incluido) — el RDLC local era código
                // muerto. El PDF lo genera SIEMPRE NestoAPI.
                byte[] pdf = await _servicioInformes.DescargarExtractoContablePdf(empresa, CuentaOrigen.Cuenta, FechaDesde, _fechaHasta);
                // Nesto#404: nombre único por impresión; con el nombre determinista, reimprimir la
                // misma cuenta con el PDF anterior abierto en el visor petaba en WriteAllBytes.
                string fileName = Path.GetTempPath() + $"ExtractoCuenta{CuentaOrigen.Cuenta}_{empresa}_{DateTime.Now:yyyyMMddHHmmss}.pdf";
                System.IO.File.WriteAllBytes(fileName, pdf);
                _ = System.Diagnostics.Process.Start(new ProcessStartInfo(fileName) { UseShellExecute = true });
            }
        }

        // Comando para el evento Loaded
        public ICommand LoadedCommand { get; }

        // Método para manejar el evento Loaded
        private async void OnLoaded()
        {
            try
            {
                await CargarDatosIniciales();
            }
            catch (Exception)
            {
                _dialogService.ShowError("Se ha producido un error al cargar los datos de caja necesarios, por favor, cierre la ventana y vuelva a abrirla");
            }
        }

        public ICommand SeleccionarDeudasCommand { get; private set; }
        private void OnSeleccionarDeudas(IList apuntes)
        {
            bool actualizarTotalCobrado = TotalCobrado == ImporteDeudasSeleccionadas;
            // Carlos 11/12/26: un cobro reservado a un recibo girado no se liquida aquí (se libera en «Cobros reservados»)
            var selectedItems = apuntes.OfType<ExtractoClienteDTO>().Where(a => !a.EstaReservado).ToList();
            DeudasSeleccionadas = selectedItems;
            ImporteDeudasSeleccionadas = selectedItems
                .Select(s => s.ImportePendiente)
                .DefaultIfEmpty(0)
                .Sum();
            ((IRelayCommand)ContabilizarCobroCommand).NotifyCanExecuteChanged();

            if (actualizarTotalCobrado)
            {
                TotalCobrado = ImporteDeudasSeleccionadas;
            }
        }

        public ICommand SeleccionarPendientesRecibirCommand { get; private set; }
        private void OnSeleccionarPendientesRecibir(IList cajas)
        {
            var selectedItems = cajas.OfType<ContabilidadDTO>();
            MovimientosCajaPendientesRecibirSeleccionados = selectedItems;
            OnPropertyChanged(nameof(ImporteDescuadre));
            ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
            var conceptoComun = selectedItems.FirstOrDefault()?.Concepto;
            if (conceptoComun is null)
            {
                return;
            }
            bool todosIguales = selectedItems.All(item => item.Concepto == conceptoComun);

            if (todosIguales)
            {
                Concepto = $"Traspaso {conceptoComun}";
            }
        }
        #endregion


        #region Funciones auxiliares
        private void ArqueoFondo_Changed(object? sender, PropertyChangedEventArgs e)
        {
            Importe = ArqueoFondo.TotalArqueo - FondoCaja;
            OnPropertyChanged(nameof(ImporteDescuadre));
            ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
        }
        private async Task CargarDatosIniciales()
        {
            if (ListaCuentasCaja is null || string.IsNullOrEmpty(_diarioCaja))
            {
                ListaCuentasCaja = [.. await Servicio.LeerCuentas(Constantes.Empresas.EMPRESA_DEFECTO, CUENTA_TESORERIA_PGC)];
                _cuentaCajaDefecto = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.CajaDefecto);
                _cuentaTarjetaDefecto = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.CuentaBancoTarjeta);
                _delegacionUsuario = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto);
                _formaVentaUsuario = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.FormaVentaDefecto);

                if (EsUsuarioDeAdministracion)
                {
                    PuedeContabilizarDescuadrado = true;
                    FondoCaja = 0;
                    FormaPagoTransferenciaSeleccionada = true;
                    _diarioCaja = Constantes.DiariosContables.DIARIO_CAJA;
                    if (CuentaOrigen is null)
                    {
                        CuentaOrigen = ListaCuentasCaja.Single(p => p.Cuenta == Constantes.Cuentas.CAJA_PENDIENTE_RECIBIR_TIENDAS);
                    }
                    else
                    {
                        await CalcularSaldoCuentaOrigen();
                    }
                    CuentaDestino ??= ListaCuentasCaja.Single(p => p.Cuenta == _cuentaCajaDefecto);
                    Concepto = "Traspaso entre cajas";
                }
                else
                {
                    PuedeContabilizarDescuadrado = false;
                    _ = decimal.TryParse(await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.FondoCaja), out _fondoCaja);
                    OnPropertyChanged(nameof(FondoCaja));
                    FormaPagoEfectivoSeleccionada = true;
                    _diarioCaja = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DiarioCaja);
                    CuentaOrigen = ListaCuentasCaja.Single(p => p.Cuenta == _cuentaCajaDefecto);
                    CuentaDestino = ListaCuentasCaja.Single(p => p.Cuenta == Constantes.Cuentas.CAJA_PENDIENTE_RECIBIR_TIENDAS);
                    Concepto = $"Cierre de caja de {_diarioCaja}";
                }
            }

            //MovimientosEfectivoDia = new ObservableCollection<ContabilidadDTO>(await Servicio.LeerApuntesContabilidad(string.Empty, CuentaOrigen.Cuenta, FechaDesde, _fechaHasta));
            await CalcularSaldoCuentaOrigen();
            MovimientosTarjetaDia = [.. (await Servicio.LeerApuntesContabilidad(string.Empty, _cuentaTarjetaDefecto, FechaDesde, _fechaHasta))
                .Where(c => c.Usuario == _configuracion.usuario)];
            if (EsUsuarioDeAdministracion)
            {
                MovimientosCajaPendientesRecibir = [.. await Servicio.LeerApuntesContabilidad(CuentaOrigen.Cuenta, false)];
            }

            if (string.IsNullOrWhiteSpace(_diarioCaja))
            {
                throw new Exception("No se ha podido determinar el diario de caja a usar");
            }
        }
        private async Task CargarDeudasCliente()
        {
            // Sin cliente (el selector no ha dejado elegir un anulado) no quedan a la vista las deudas del anterior
            ListaDeudas = string.IsNullOrWhiteSpace(ClienteSeleccionado)
                ? []
                : [.. (await _clientesService.LeerDeudas(ClienteSeleccionado)).OrderBy(e => e.Id)];
            AplicarPreseleccion(); // Nesto#645
            await CargarReservasEvento(); // 19/11/26
            if (PagoEfectoLiquidado)
            {
                await CargarEfectosLiquidados(); // Carlos 11/12/26: otro cliente o tras contabilizar
            }
        }
        private async Task CalcularSaldoCuentaOrigen()
        {
            if (CuentaOrigen is not null)
            {
                _saldoCuentaOrigen = await Servicio.SaldoCuenta(string.Empty, CuentaOrigen.Cuenta, _fechaHasta);
                MovimientosEfectivoDia = [.. await Servicio.LeerApuntesContabilidad(string.Empty, CuentaOrigen.Cuenta, FechaDesde, _fechaHasta)];
                if (EsUsuarioDeAdministracion)
                {
                    MovimientosCajaPendientesRecibir = [.. await Servicio.LeerApuntesContabilidad(CuentaOrigen.Cuenta, false)];
                }
            }
            else
            {
                _saldoCuentaOrigen = 0;
                MovimientosEfectivoDia = [];
                MovimientosCajaPendientesRecibir = [];
            }

            OnPropertyChanged(nameof(ImporteDescuadre));
            ((IRelayCommand)ContabilizarTraspasoCommand).NotifyCanExecuteChanged();
        }

        private bool HayCajasPendientesDeRecibirSeleccionadas()
        {
            return MovimientosCajaPendientesRecibirSeleccionados != null && MovimientosCajaPendientesRecibirSeleccionados.Any();
        }
        /// <summary>
        /// La forma de pago de la lista del selector. Nesto#645: la lista la rellena el control al cargarse y puede llegar después
        /// que los datos de la caja (también en el diálogo de cobro); entonces vale con el código, que es lo que se contabiliza.
        /// </summary>
        private FormaPago FormaPagoDeLaLista(string codigo)
            => ListaFormaPago?.SingleOrDefault(f => f.formaPago == codigo) ?? new FormaPago { formaPago = codigo };

        private static string NombreTipo(ExtractoClienteDTO deuda)
        {
            return deuda is null ? "a cuenta" : deuda.Tipo == Constantes.TiposApunte.IMPAGADO ? "Impagado" : "Factura";
        }

        #endregion
    }
}

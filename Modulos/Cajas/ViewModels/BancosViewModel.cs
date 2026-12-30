using ControlesUsuario.Behaviors;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using Microsoft.Win32;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.Cajas.Bancos;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoVenta;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;

namespace Nesto.Modulos.Cajas.ViewModels
{
    public class BancosViewModel : ViewModelBase
    {
        private readonly IBancosService _bancosService;
        private readonly IContabilidadService _contabilidadService;
        private readonly IConfiguracion _configuracion;
        private readonly IServicioDialogos _dialogService;
        private readonly IPedidoCompraService _pedidoCompraService;
        private readonly List<IReglaContabilizacion> _reglasContabilizacion;
        // Nesto#490 (4C.5, tramo 3a): el contenedor solo servía para abrir el pedido del prepago
        private readonly IAbridorPedidos _abridorPedidos;
        private readonly IRecursosHumanosService _recursosHumanosService;

        private const string SIMBOLO_PUNTEO_CONCILIACION = "*";

        public BancosViewModel(IBancosService bancosService, IContabilidadService contabilidadService, IConfiguracion configuracion, IServicioDialogos dialogService, IPedidoCompraService pedidoCompraService, IAbridorPedidos abridorPedidos, IRecursosHumanosService recursosHumanosService,
            IServicioExtractoProveedor servicioExtractoProveedor, ISelectorProveedorService servicioProveedores)
        {
            _bancosService = bancosService;
            _contabilidadService = contabilidadService;
            _configuracion = configuracion;
            _dialogService = dialogService;
            _pedidoCompraService = pedidoCompraService;
            _abridorPedidos = abridorPedidos;
            _recursosHumanosService = recursosHumanosService;
            ExtractoProveedor = new ExtractoProveedorCuadre(bancosService, servicioExtractoProveedor, servicioProveedores);

            ApuntesContabilidad = [];
            ContenidoCuaderno43 = new ContenidoCuaderno43
            {
                Cabecera = new RegistroCabeceraCuenta(),
                FinalCuenta = new RegistroFinalCuenta()
            };

            AbrirPedidoCommand = new RelayCommand<PrepagoDTO>(OnAbrirPedido);
            CargarArchivoCommand = new RelayCommand(OnCargarArchivo);
            CargarArchivoTarjetasCommand = new RelayCommand(OnCargarArchivoTarjetas);
            ContabilizarApunteCommand = new RelayCommand(OnContabilizarApunte, CanContabilizarApunte);
            CopiarConceptoPortapapelesCommand = new RelayCommand(OnCopiarConceptoPortapapeles);
            PuntearApuntesCommand = new RelayCommand(OnPuntearApuntes, CanPuntearApuntes);
            PuntearAutomaticamenteCommand = new RelayCommand(OnPuntearAutomaticamente, CanPuntearAutomaticamente);
            RegularizarDiferenciaCommand = new RelayCommand(OnRegularizarDiferencia, CanRegularizarDiferencia);
            SeleccionarApuntesBancoCommand = new RelayCommand<IList>(OnSeleccionarApuntesBanco);
            SeleccionarApuntesContabilidadCommand = new RelayCommand<IList>(OnSeleccionarApuntesContabilidad);
            DeshacerUltimaConciliacionCommand = new RelayCommand(OnDeshacerUltimaConciliacion);
            DeshacerConciliacionAnteriorCommand = new RelayCommand(OnDeshacerConciliacionAnterior, CanDeshacerConciliacionAnterior);

            // Caso real 21/08/26: las reglas corren dentro de un Task.Run (NestoAPI#384/#386,
            // para que sus llamadas HTTP sincronas no interbloqueen la ventana), pero varias le
            // PREGUNTAN COSAS AL USUARIO. WPF no puede crear una Window fuera del hilo de UI, asi
            // que Prism fallaba al resolver IDialogWindow: "An unexpected error occured while
            // resolving 'Prism.Services.Dialogs.IDialogWindow'". Se les pasa el servicio envuelto
            // para que sus dialogos salgan siempre en el hilo bueno.
            IServicioDialogos dialogServiceReglas = new ServicioDialogosEnHiloUi(_dialogService);

            _reglasContabilizacion =
            [
                // Carlos 09/12/26: la primera, solo reconoce el cargo de Meta en PayPal por su texto y no llama a la API
                new ReglaPagoMeta(_bancosService),
                new ReglaFinanciacionLineaRiesgo(dialogServiceReglas, _recursosHumanosService),
                new ReglaAdelantosNomina(),
                new ReglaComisionesBanco(),
                new ReglaComunidadPropietariosAlcobendas(),
                new ReglaComunidadPropietariosAlgete(),
                new ReglaComunidadPropietariosReina(),
                new ReglaSegurosSaludPrivados(),
                new ReglaSeguroAccidentesMapfre(), // Carlos 22/12/26: el recibo anual del seguro de accidentes del convenio
                new ReglaStripe(),
                new ReglaEmbargo(_bancosService), // Carlos 21/12/26: con el formato nuevo del banco pregunta a la API
                new ReglaAmazonPayComision(),
                new ReglaPaypal(),
                new ReglaAplazame(),
                new ReglaAsociacionEsteticistas(),
                new ReglaAyuntamientoAlgete(),
                new ReglaAyuntamientoAlcobendas(),
                new ReglaAyuntamientoMadrid(dialogServiceReglas),
                new ReglaSubvencionComunidadMadrid(_bancosService),
                new ReglaMiraviaComision(),
                new ReglaInteresesAplazamientoConfirming(dialogServiceReglas),
                new ReglaComisionRemesaRecibos(_bancosService),
                new ReglaPagoProveedor(_bancosService),
                new ReglaGastoPeriodico(_contabilidadService)
            ];
            ListaBancos =
            [
                new BancoCaixabank(_bancosService),
                new BancoPaypal(_bancosService)
            ];

            Titulo = "Bancos";
        }

        #region "Propiedades"

        private ICollectionView _apuntesBancoCollectionView;
        public ICollectionView ApuntesBancoCollectionView
        {
            get => _apuntesBancoCollectionView;
            set => SetProperty(ref _apuntesBancoCollectionView, value);
        }
        private ApunteBancarioWrapper _apunteBancoSeleccionado;
        public ApunteBancarioWrapper ApunteBancoSeleccionado
        {
            get => _apunteBancoSeleccionado;
            set
            {
                if (SetProperty(ref _apunteBancoSeleccionado, value))
                {
                    // Cancelar la tarea anterior si existe
                    _cargarMovimientosTPVCancellation?.Cancel();
                    _cargarMovimientosTPVCancellation = new CancellationTokenSource();

                    // Comprobamos las condiciones antes de cargar los movimientos relacionados
                    if (BancoSeleccionado.CumpleCondicionesTPV(_apunteBancoSeleccionado))
                    {
                        // Cargar los movimientos relacionados dependiendo del literal Concepto2

                        _ = CargarMovimientosRelacionadosTPV(ApunteBancoSeleccionado.RegistrosConcepto[0].Concepto2[..3],
                                _cargarMovimientosTPVCancellation.Token);
                    }
                    else
                    {
                        MovimientosRelacionados = [];
                        PrepagosPendientes = [];
                    }
                    ((IRelayCommand)ContabilizarApunteCommand).NotifyCanExecuteChanged();
                }
            }
        }
        private ObservableCollection<ApunteBancarioWrapper> _apuntesBanco;
        public ObservableCollection<ApunteBancarioWrapper> ApuntesBanco
        {
            get => _apuntesBanco;
            set
            {
                foreach (ApunteBancarioWrapper apunte in value)
                {
                    if (apunte.ClaveDebeOHaberMovimiento == "1")
                    {
                        apunte.ImporteMovimiento *= -1;
                    }
                }
                _ = SetProperty(ref _apuntesBanco, value);
            }
        }
        private IEnumerable<ApunteBancarioWrapper> _apuntesBancoSeleccionados;
        public IEnumerable<ApunteBancarioWrapper> ApuntesBancoSeleccionados
        {
            get => _apuntesBancoSeleccionados;
            set
            {
                _ = SetProperty(ref _apuntesBancoSeleccionados, value);
                ExtractoProveedor.CambiarSeleccionBanco(); // Carlos 30/12/26: no se queda el del apunte anterior
                ((IRelayCommand)RegularizarDiferenciaCommand).NotifyCanExecuteChanged();
                ProgramarEvaluacionReglasContabilizacion(); // Nesto#498: en segundo plano, no en CanExecute
            }
        }

        private ContabilidadWrapper _apunteContabilidadSeleccionado;
        public ContabilidadWrapper ApunteContabilidadSeleccionado
        {
            get => _apunteContabilidadSeleccionado;
            set
            {
                if (SetProperty(ref _apunteContabilidadSeleccionado, value))
                {
                    ExtractoProveedor.SeleccionarAsiento(value?.Asiento);
                    _ = CargarExtractoClienteAsiento(value);
                    ((IRelayCommand)ContabilizarApunteCommand).NotifyCanExecuteChanged();
                }
            }
        }

        private ObservableCollection<ContabilidadWrapper> _apuntesContabilidad;
        public ObservableCollection<ContabilidadWrapper> ApuntesContabilidad
        {
            get => _apuntesContabilidad;
            set
            {
                _ = SetProperty(ref _apuntesContabilidad, value);
                OnPropertyChanged(nameof(SaldoFinalContabilidad));
                OnPropertyChanged(nameof(DescuadreSaldoFinal));
            }
        }
        private ICollectionView _apuntesContabilidadCollectionView;
        public ICollectionView ApuntesContabilidadCollectionView
        {
            get => _apuntesContabilidadCollectionView;
            set => SetProperty(ref _apuntesContabilidadCollectionView, value);
        }
        private IEnumerable<ContabilidadWrapper> _apuntesContabilidadSeleccionados;
        public IEnumerable<ContabilidadWrapper> ApuntesContabilidadSeleccionados
        {
            get => _apuntesContabilidadSeleccionados;
            set
            {
                _ = SetProperty(ref _apuntesContabilidadSeleccionados, value);
                ((IRelayCommand)RegularizarDiferenciaCommand).NotifyCanExecuteChanged();
                ProgramarEvaluacionReglasContabilizacion(); // Nesto#498: en segundo plano, no en CanExecute
            }
        }

        private IBancoConciliacion _bancoSeleccionado;
        public IBancoConciliacion BancoSeleccionado
        {
            get => _bancoSeleccionado;
            set
            {
                if (SetProperty(ref _bancoSeleccionado, value))
                {
                    if (!_fechasDesdePorBanco.TryGetValue(value.Banco.Codigo, out var fechaDesdeStr))
                    {
                        // Inicializa con la fecha actual o la que prefieras
                        fechaDesdeStr = DateTime.Today.ToString("dd/MM/yy");
                        _fechasDesdePorBanco[value.Banco.Codigo] = fechaDesdeStr;
                        _ = _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaDesde, SerializarDiccionarioFechas(_fechasDesdePorBanco));
                    }
                    // Cambiamos la privada para que no se ejecute el setter y por lo tanto no ejecute CargarApuntes.
                    _fechaDesde = DateTime.ParseExact(fechaDesdeStr, "dd/MM/yy", null);

                    if (!_fechasHastaPorBanco.TryGetValue(value.Banco.Codigo, out var fechaHastaStr))
                    {
                        fechaHastaStr = DateTime.Today.ToString("dd/MM/yy");
                        _fechasHastaPorBanco[value.Banco.Codigo] = fechaHastaStr;
                        _ = _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaHasta, SerializarDiccionarioFechas(_fechasHastaPorBanco));
                    }
                    // Carlos 23/12/26: antes se asignaba FechaHasta y la carga dependía de su setter, que solo carga si la fecha
                    // CAMBIA. Si el banco nuevo tenía la misma fecha hasta que el anterior (lo normal), no se recargaba nada y
                    // había que cerrar la ventana. Al cambiar de banco se carga siempre.
                    _fechaHasta = DateTime.ParseExact(fechaHastaStr, "dd/MM/yy", null);
                    OnPropertyChanged(nameof(FechaDesde));
                    OnPropertyChanged(nameof(FechaHasta));
                    _ = CargarApuntes(FechaDesde, FechaHasta);
                    _ = _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaUltimoBanco, value.Banco.Codigo);
                }
            }
        }
        private CancellationTokenSource _cargarMovimientosTPVCancellation;
        private ContenidoCuaderno43 _contenidoCuaderno43;
        public ContenidoCuaderno43 ContenidoCuaderno43
        {
            get => _contenidoCuaderno43;
            set
            {
                _ = SetProperty(ref _contenidoCuaderno43, value);
                SaldoInicialBanco = _contenidoCuaderno43?.Cabecera?.ImporteSaldoInicial != null
                    ? _contenidoCuaderno43.Cabecera.ImporteSaldoInicial
                    : 0;
                SaldoFinalBanco = _contenidoCuaderno43?.FinalCuenta?.SaldoFinal != null
                    ? (decimal)_contenidoCuaderno43?.FinalCuenta?.SaldoFinal
                    : 0;
            }
        }
        public int ContadorApuntesBanco => ApuntesBancoCollectionView?.Cast<object>().Count() ?? 0;
        public int ContadorApuntesContabilidad => ApuntesContabilidadCollectionView?.Cast<object>().Count() ?? 0;
        public decimal DescuadrePunteo => SaldoPunteoApuntesBanco - SaldoPunteoApuntesContabilidad;
        public decimal DescuadreSaldoFinal => SaldoFinalBanco - SaldoFinalContabilidad;
        public decimal DescuadreSaldoInicial => SaldoInicialBanco - SaldoInicialContabilidad;
        /// <summary>El panel del extracto de proveedor: por el apunte de contabilidad seleccionado o por la regla del apunte del banco.</summary>
        public ExtractoProveedorCuadre ExtractoProveedor { get; }
        private List<ExtractoClienteDTO> _extractosClienteAsientoSeleccionado = []; // vacía, no null: con null la rejilla no se oculta
        public List<ExtractoClienteDTO>? ExtractosClienteAsientoSeleccionado
        {
            get => _extractosClienteAsientoSeleccionado;
            set => SetProperty(ref _extractosClienteAsientoSeleccionado, value);
        }
        private DateTime _fechaDesde;
        public DateTime FechaDesde
        {
            get => _fechaDesde;
            set
            {
                if (_fechaDesde != value)
                {
                    _ = SetProperty(ref _fechaDesde, value);
                    // Guardar la fecha en el diccionario y persistir
                    if (BancoSeleccionado?.Banco?.Codigo != null)
                    {
                        _fechasDesdePorBanco[BancoSeleccionado.Banco.Codigo] = value.ToString("dd/MM/yy");
                        _ = _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaDesde, SerializarDiccionarioFechas(_fechasDesdePorBanco));
                    }
                    _ = CargarApuntes(FechaDesde, FechaHasta);
                }
            }
        }
        private DateTime _fechaHasta;
        public DateTime FechaHasta
        {
            get => _fechaHasta;
            set
            {
                if (_fechaHasta != value)
                {
                    _ = SetProperty(ref _fechaHasta, value);
                    // Guardar la fecha en el diccionario y persistir
                    if (BancoSeleccionado?.Banco?.Codigo != null)
                    {
                        _fechasHastaPorBanco[BancoSeleccionado.Banco.Codigo] = value.ToString("dd/MM/yy");
                        _ = _configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaHasta, SerializarDiccionarioFechas(_fechasHastaPorBanco));
                    }
                    _ = CargarApuntes(FechaDesde, FechaHasta);
                }
            }
        }

        private Dictionary<string, string> _fechasDesdePorBanco = [];
        private Dictionary<string, string> _fechasHastaPorBanco = [];

        private bool _isBusyApuntesBanco;
        public bool IsBusyApuntesBanco
        {
            get => _isBusyApuntesBanco;
            set => SetProperty(ref _isBusyApuntesBanco, value);
        }
        private bool _isBusyApuntesContabilidad;
        public bool IsBusyApuntesContabilidad
        {
            get => _isBusyApuntesContabilidad;
            set => SetProperty(ref _isBusyApuntesContabilidad, value);
        }
        private bool _isBusyPunteando;
        public bool IsBusyPunteando
        {
            get => _isBusyPunteando;
            set
            {
                if (SetProperty(ref _isBusyPunteando, value))
                {
                    ((IRelayCommand)PuntearApuntesCommand).NotifyCanExecuteChanged();
                }
            }
        }
        public bool EsUsuarioAdministracion => _configuracion.UsuarioEnGrupo(Nesto.Infrastructure.Shared.Constantes.GruposSeguridad.ADMINISTRACION);
        private List<IBancoConciliacion> _listaBancos;
        public List<IBancoConciliacion> ListaBancos
        {
            get => _listaBancos;
            set => SetProperty(ref _listaBancos, value);
        }
        private bool _mostrarCompletamentePunteado = false;
        public bool MostrarCompletamentePunteado
        {
            get => _mostrarCompletamentePunteado;
            set
            {
                _ = SetProperty(ref _mostrarCompletamentePunteado, value);
                FiltrarRegistros();
            }
        }

        private bool _mostrarParcialmentePunteado = true;
        public bool MostrarParcialmentePunteado
        {
            get => _mostrarParcialmentePunteado;
            set
            {
                _ = SetProperty(ref _mostrarParcialmentePunteado, value);
                FiltrarRegistros();
            }
        }

        private bool _mostrarSinPuntear = true;
        public bool MostrarSinPuntear
        {
            get => _mostrarSinPuntear;
            set
            {
                _ = SetProperty(ref _mostrarSinPuntear, value);
                FiltrarRegistros();
            }
        }
        private ObservableCollection<MovimientoTPV> _movimientosRelacionados;

        public ObservableCollection<MovimientoTPV> MovimientosRelacionados
        {
            get => _movimientosRelacionados;
            set => SetProperty(ref _movimientosRelacionados, value);
        }


        private List<MovimientoTPV> _movimientosTPV;
        public List<MovimientoTPV> MovimientosTPV
        {
            get => _movimientosTPV;
            set => SetProperty(ref _movimientosTPV, value);
        }
        private MovimientoTPV _movimientoTPVSeleccionado;
        public MovimientoTPV MovimientoTPVSeleccionado
        {
            get => _movimientoTPVSeleccionado;
            set
            {
                if (SetProperty(ref _movimientoTPVSeleccionado, value))
                {
                    _ = CargarPrepagosPendientes();
                }
            }
        }

        private ObservableCollection<PrepagoDTO> _prepagosPendientes;
        public ObservableCollection<PrepagoDTO> PrepagosPendientes
        {
            get => _prepagosPendientes;
            set => SetProperty(ref _prepagosPendientes, value);
        }

        private decimal _saldoFinalBanco;
        public decimal SaldoFinalBanco
        {
            get => _saldoFinalBanco;
            set
            {
                _ = SetProperty(ref _saldoFinalBanco, value);
                OnPropertyChanged(nameof(DescuadreSaldoFinal));
            }
        }
        private decimal _saldoInicialBanco;
        public decimal SaldoInicialBanco
        {
            get => _saldoInicialBanco;
            set
            {
                _ = SetProperty(ref _saldoInicialBanco, value);
                OnPropertyChanged(nameof(DescuadreSaldoInicial));
            }
        }
        public decimal SaldoFinalContabilidad => (decimal)(SaldoInicialContabilidad + ApuntesContabilidad?.Sum(c => c.Importe));
        private decimal _saldoInicialContabilidad;
        public decimal SaldoInicialContabilidad
        {
            get => _saldoInicialContabilidad;
            set
            {
                _ = SetProperty(ref _saldoInicialContabilidad, value);
                OnPropertyChanged(nameof(DescuadreSaldoInicial));
            }
        }
        private decimal _saldoPunteoApuntesBanco;
        public decimal SaldoPunteoApuntesBanco
        {
            get => _saldoPunteoApuntesBanco;
            set
            {
                _ = SetProperty(ref _saldoPunteoApuntesBanco, value);
                OnPropertyChanged(nameof(DescuadrePunteo));
                ((IRelayCommand)PuntearApuntesCommand).NotifyCanExecuteChanged();
                // «Regularizar diferencia» depende de DescuadrePunteo: hay que avisarle AQUÍ, no solo al cambiar
                // la selección (que se asigna antes de recalcular el saldo y lo evaluaba con el descuadre viejo).
                ((IRelayCommand)RegularizarDiferenciaCommand).NotifyCanExecuteChanged();
            }
        }
        private decimal _saldoPunteoApuntesContabilidad;
        public decimal SaldoPunteoApuntesContabilidad
        {
            get => _saldoPunteoApuntesContabilidad;
            set
            {
                _ = SetProperty(ref _saldoPunteoApuntesContabilidad, value);
                OnPropertyChanged(nameof(DescuadrePunteo));
                ((IRelayCommand)PuntearApuntesCommand).NotifyCanExecuteChanged();
                ((IRelayCommand)RegularizarDiferenciaCommand).NotifyCanExecuteChanged();
            }
        }
        private Dictionary<string, string> _terminalesUsuarios;
        public Dictionary<string, string> TerminalesUsuarios
        {
            get => _terminalesUsuarios; set => SetProperty(ref _terminalesUsuarios, value);
        }
        private string _textoBotonContabilizar;
        public string TextoBotonContabilizar
        {
            get => _textoBotonContabilizar;
            set => SetProperty(ref _textoBotonContabilizar, value);
        }


        private ApunteBancarioWrapper _ultimoApunteBancoSeleccionado;
        private ContabilidadWrapper _ultimoApunteContabilidadSeleccionado;
        private int _ultimoIndiceBancoSeleccionado = -1;
        private int _ultimoIndiceContabilidadSeleccionado = -1;

        #endregion

        #region "Comandos"
        public ICommand AbrirPedidoCommand { get; private set; }
        private void OnAbrirPedido(PrepagoDTO prepago)
        {
            _abridorPedidos.Abrir(BancoSeleccionado.Banco.Empresa, prepago.Pedido);
        }


        public ICommand CargarArchivoCommand { get; private set; }
        private async void OnCargarArchivo()
        {
            string ruta = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, BancoSeleccionado.ParametroRutaFicherosMovimientos);

            // Configura el diálogo para abrir ficheros con selección múltiple
            OpenFileDialog openFileDialog = new()
            {
                InitialDirectory = ruta,
                Filter = "Todos los archivos (*.*)|*.*|Archivos de texto (*.txt)|*.txt",
                Multiselect = true // Permitir selección múltiple
            };

            if (openFileDialog.ShowDialog() == true)
            {
                List<(DateTime fechaApunte, string filePath)> apunteInfoList = [];
                ContenidoCuaderno43? ultimaContenidoCuaderno43 = null;
                DateTime maxFechaApunte = DateTime.MinValue;

                try
                {
                    IsBusyApuntesBanco = true;

                    // Procesar cada archivo seleccionado
                    foreach (string filePath in openFileDialog.FileNames)
                    {
                        try
                        {
                            string fileContent = File.ReadAllText(filePath);
                            ContenidoCuaderno43 = await BancoSeleccionado.CargarFicheroMovimientos(fileContent);
                            ultimaContenidoCuaderno43 = ContenidoCuaderno43;

                            // Guardar información para la notificación
                            DateTime fechaApunte = ContenidoCuaderno43.Cabecera.FechaFinal;
                            apunteInfoList.Add((fechaApunte, filePath));

                            // Actualizar la fecha mayor
                            if (fechaApunte > maxFechaApunte)
                            {
                                maxFechaApunte = fechaApunte;
                            }
                        }
                        catch (Exception ex)
                        {
                            _dialogService.ShowError($"Error al procesar el archivo {Path.GetFileName(filePath)}: " + ex.Message);
                        }
                    }
                }
                finally
                {
                    if (ultimaContenidoCuaderno43 != null)
                    {
                        // Solo actualizar Banco y la FechaHasta con la fecha mayor procesada
                        BancoSeleccionado.Banco = await _bancosService.LeerBanco(
                            ultimaContenidoCuaderno43.Cabecera.ClaveEntidad,
                            ultimaContenidoCuaderno43.Cabecera.ClaveOficina,
                            ultimaContenidoCuaderno43.Cabecera.NumeroCuenta
                        );

                        FechaHasta = maxFechaApunte;
                    }

                    IsBusyApuntesBanco = false;

                    // Generar el mensaje de notificación con la información acumulada
                    if (apunteInfoList.Count > 0)
                    {
                        string mensaje = "Apuntes cargados correctamente al sistema:\n\n";
                        foreach ((DateTime fechaApunte, string filePath) in apunteInfoList)
                        {
                            mensaje += $"• Apuntes del día {fechaApunte:dd/MM/yyyy} desde el archivo {Path.GetFileName(filePath)}.\n";
                        }
                        _dialogService.ShowNotification(mensaje);
                    }
                }
            }
        }




        public ICommand CargarArchivoTarjetasCommand { get; private set; }
        private async void OnCargarArchivoTarjetas()
        {
            string ruta = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PathNormaFB500);

            // Configura el diálogo para abrir ficheros con selección múltiple
            OpenFileDialog openFileDialog = new()
            {
                InitialDirectory = ruta,
                Filter = "Todos los archivos (*.*)|*.*",
                Multiselect = true // Permitir selección múltiple
            };

            if (openFileDialog.ShowDialog() == true)
            {
                List<(DateTime fechaApunte, string filePath)> apunteInfoList = [];
                List<MovimientoTPV>? movimientosTPVFinal = null;

                try
                {
                    // Procesar cada archivo seleccionado
                    foreach (string filePath in openFileDialog.FileNames)
                    {
                        try
                        {
                            // Lee el contenido del fichero
                            string fileContent = File.ReadAllText(filePath);

                            List<MovimientoTPV> movimientosTPV = await BancoSeleccionado.CargarFicheroMovimientosTarjeta(fileContent);

                            // Solo asignar los movimientos para el último archivo procesado
                            movimientosTPVFinal = movimientosTPV;

                            // Guardar información para la notificación
                            DateTime fechaApunte = movimientosTPV.First().FechaOperacion;
                            apunteInfoList.Add((fechaApunte, filePath));
                        }
                        catch (Exception ex)
                        {
                            _dialogService.ShowError($"Error al procesar el archivo {Path.GetFileName(filePath)}: " + ex.Message);
                        }
                    }
                }
                finally
                {
                    if (movimientosTPVFinal != null)
                    {
                        // Asigna la fecha del último archivo procesado a FechaHasta
                        FechaHasta = movimientosTPVFinal.First().FechaOperacion;
                    }

                    // Generar el mensaje de notificación con la información acumulada
                    if (apunteInfoList.Count > 0)
                    {
                        string mensaje = "Movimientos de tarjeta cargados correctamente al sistema:\n\n";
                        foreach ((DateTime fechaApunte, string filePath) in apunteInfoList)
                        {
                            mensaje += $"• Movimientos del día {fechaApunte:dd/MM/yyyy} desde el archivo {Path.GetFileName(filePath)}.\n";
                        }
                        _dialogService.ShowNotification(mensaje);
                    }
                }
            }
        }

        public ICommand ContabilizarApunteCommand { get; private set; }

        // Nesto#408: candado mientras dura una contabilización. Sin él, el botón seguía activo
        // durante el await y un doble clic lanzaba una SEGUNDA contabilización del mismo apunte
        // (riesgo de asiento/factura duplicados). Cubre también Regularizar diferencia.
        private bool _estaContabilizando;
        internal bool EstaContabilizando
        {
            get => _estaContabilizando;
            set
            {
                _estaContabilizando = value;
                ((IRelayCommand)ContabilizarApunteCommand).NotifyCanExecuteChanged();
                ((IRelayCommand)RegularizarDiferenciaCommand).NotifyCanExecuteChanged();
            }
        }

        // Nesto#498: CanExecute ya NO evalúa las reglas. Varias hacen llamadas HTTP síncronas por dentro
        // (ReglaPagoProveedor, ReglaGastoPeriodico...) y el botón pregunta CanExecute en el hilo de la UI
        // cada vez que cambia la selección: tras cada punteo eran 4 evaluaciones seguidas (hasta 8+
        // llamadas a la API) con la ventana congelada y «Puntear seleccionados» sin volver. Ahora las
        // reglas se evalúan una vez por selección, en un hilo del pool, y CanExecute lee el resultado.
        private IReglaContabilizacion? _reglaContabilizableSeleccion;
        private int _versionEvaluacionReglas;

        /// <summary>Las reglas en el orden en que se prueban (gana la primera). Para tests.</summary>
        internal IReadOnlyList<IReglaContabilizacion> ReglasContabilizacion => _reglasContabilizacion;

        /// <summary>La evaluación de reglas en curso (o la última). Para tests.</summary>
        internal Task EvaluacionReglasContabilizacion { get; private set; } = Task.CompletedTask;

        public bool CanContabilizarApunte()
        {
            return !EstaContabilizando && _reglaContabilizableSeleccion is not null;
        }

        private void ProgramarEvaluacionReglasContabilizacion()
        {
            // Se materializa la selección aquí, en el hilo de la UI (SelectedItems es del DataGrid).
            List<ApunteBancarioDTO>? apuntesBanco = ApuntesBancoSeleccionados?.Select(a => a.Model).ToList();
            List<ContabilidadDTO>? apuntesContabilidad = ApuntesContabilidadSeleccionados?.Select(c => c.Model).ToList();
            int version = ++_versionEvaluacionReglas;

            // Mientras se evalúa la selección nueva, el botón queda gris (no vale la regla de la anterior)
            _reglaContabilizableSeleccion = null;
            TextoBotonContabilizar = string.Empty;
            ((IRelayCommand)ContabilizarApunteCommand).NotifyCanExecuteChanged();

            EvaluacionReglasContabilizacion = EvaluarReglasContabilizacion(apuntesBanco, apuntesContabilidad, version);
        }

        private async Task EvaluarReglasContabilizacion(List<ApunteBancarioDTO>? apuntesBanco, List<ContabilidadDTO>? apuntesContabilidad, int version)
        {
            if ((apuntesBanco is null || apuntesBanco.Count == 0) && (apuntesContabilidad is null || apuntesContabilidad.Count == 0))
            {
                return; // Sin nada seleccionado no hay nada que contabilizar
            }
            // Se cede el turno: al restaurar la selección tras puntear cambian banco y contabilidad
            // seguidos, y solo merece la pena evaluar la última.
            await Task.Yield();
            if (version != _versionEvaluacionReglas)
            {
                return;
            }
            (IReglaContabilizacion? regla, ProveedorDeRegla? proveedor) = await Task.Run(() => BuscarReglaContabilizable(apuntesBanco, apuntesContabilidad, tragarErrores: true));
            if (version != _versionEvaluacionReglas)
            {
                return; // La selección cambió mientras tanto: este resultado ya no vale
            }
            _reglaContabilizableSeleccion = regla;
            TextoBotonContabilizar = regla?.Nombre ?? string.Empty;
            ((IRelayCommand)ContabilizarApunteCommand).NotifyCanExecuteChanged();
            ExtractoProveedor.MostrarProveedorDeRegla(proveedor); // después del botón: no espera a que se lea
        }

        /// <summary>Solo trabajo: no toca el ViewModel, puede correr fuera del hilo de la UI.</summary>
        private (IReglaContabilizacion? Regla, ProveedorDeRegla? Proveedor) BuscarReglaContabilizable(List<ApunteBancarioDTO>? apuntesBanco, List<ContabilidadDTO>? apuntesContabilidad, bool tragarErrores)
        {
            foreach (IReglaContabilizacion regla in _reglasContabilizacion)
            {
                try
                {
                    ProveedorDeRegla? proveedor = null;
                    if (regla is IReglaIdentificaProveedor reglaProveedor
                        ? reglaProveedor.EsContabilizable(apuntesBanco, apuntesContabilidad, out proveedor)
                        : regla.EsContabilizable(apuntesBanco, apuntesContabilidad))
                    {
                        return (regla, proveedor);
                    }
                }
                catch (Exception ex) when (tragarErrores)
                {
                    System.Diagnostics.Debug.WriteLine($"Error en regla {regla.Nombre}: {ex.Message}");
                }
            }
            return (null, null);
        }

        /// <summary>
        /// Carlos 28/09/26: por qué una regla no ha generado ninguna línea, para el usuario y para ELMAH.
        /// Pura: se testea sin ventana.
        /// </summary>
        internal static string DiagnosticoContabilizacionSinLineas(string regla,
            IList<ApunteBancarioDTO>? bancoSeleccionados, IList<ApunteBancarioDTO>? bancoSinPuntear,
            IList<ContabilidadDTO>? contabilidadSeleccionados, IList<ContabilidadDTO>? contabilidadSinPuntear)
        {
            int banco = bancoSeleccionados?.Count ?? 0;
            int bancoLibres = bancoSinPuntear?.Count ?? 0;
            int conta = contabilidadSeleccionados?.Count ?? 0;
            int contaLibres = contabilidadSinPuntear?.Count ?? 0;
            string motivo = bancoLibres == 0 && banco > 0
                ? "Los movimientos del banco seleccionados ya están punteados del todo."
                : contaLibres == 0 && conta > 0
                    ? "Los apuntes de contabilidad seleccionados ya están punteados del todo."
                    : "La regla no ha generado ningún apunte con lo seleccionado.";
            return $"{motivo} Regla «{regla}». Banco: {banco} seleccionados, {bancoLibres} sin puntear del todo" +
                (banco > 0 ? $" (Id {string.Join(", ", bancoSeleccionados!.Select(b => b.Id))})" : string.Empty) +
                $". Contabilidad: {conta} seleccionados, {contaLibres} sin puntear del todo" +
                (conta > 0 ? $" (Id {string.Join(", ", contabilidadSeleccionados!.Select(c => c.Id))})" : string.Empty) + ".";
        }

        private static void RegistrarEnElmah(Exception ex, string contexto)
        {
            try
            {
                _ = (Contenedor.Actual?.Resolver(typeof(IServicioRegistroErrores)) as IServicioRegistroErrores)?.RegistrarErrorAsync(ex, contexto);
            }
            catch
            {
                // El registro es un extra: nunca debe romper la conciliación
            }
        }

        private async void OnContabilizarApunte()
        {
            IReglaContabilizacion? reglaContabilizable = null;
            var idsAntesContabilizar = ApuntesContabilidad?.Select(a => a.Id).ToHashSet() ?? [];

            try
            {
                EstaContabilizando = true; // Nesto#408: botón gris hasta que termine
                IsBusyApuntesBanco = true;
                IsBusyApuntesContabilidad = true;
                // Nesto#498: también fuera del hilo de la UI (las reglas llaman a la API de forma síncrona)
                List<ApunteBancarioDTO>? apuntesBancoRegla = ApuntesBancoSeleccionados?.Select(a => a.Model).ToList();
                List<ContabilidadDTO>? apuntesContabilidadRegla = ApuntesContabilidadSeleccionados?.Select(c => c.Model).ToList();
                (reglaContabilizable, _) = await Task.Run(() => BuscarReglaContabilizable(apuntesBancoRegla, apuntesContabilidadRegla, tragarErrores: false));
                if (reglaContabilizable is null)
                {
                    return;
                }

                // NestoAPI#384/#386 (caso real 17/08/26, IsBusy pillado): las reglas hacen
                // llamadas HTTP síncronas por dentro (Task.Run + GetResult). Ejecutarlas EN el
                // hilo de UI podía interbloquear la ventana si la autorización necesitaba
                // refrescar el token (el hilo de UI esperaba algo que necesitaba al hilo de UI).
                // Se materializan las selecciones (colecciones enlazadas a la UI) y la regla
                // corre en un hilo de pool: la UI queda libre y el finally siempre llega.
                List<ApunteBancarioDTO>? apuntesBancoSeleccionados = ApuntesBancoSeleccionados?
                    .Where(b => b.EstadoPunteo != EstadoPunteo.CompletamentePunteado)
                    .Select(b => b.Model).ToList();
                List<ContabilidadDTO>? apuntesContabilidadSeleccionados = ApuntesContabilidadSeleccionados?
                    .Where(c => c.EstadoPunteo != EstadoPunteo.CompletamentePunteado)
                    .Select(c => c.Model).ToList();
                BancoDTO bancoRegla = BancoSeleccionado.Banco;
                ReglaContabilizacionResponse? respuesta = await Task.Run(() =>
                    reglaContabilizable.ApuntesContabilizar(
                        apuntesBancoSeleccionados, apuntesContabilidadSeleccionados, bancoRegla));

                if (respuesta is null)
                {
                    return;
                }

                // Carlos 28/09/26: la regla se elige con TODO lo seleccionado, pero contabiliza solo lo que
                // no está completamente punteado. Si ese filtro deja una lista vacía, la regla devuelve una
                // respuesta sin líneas y antes salía «Apunte contabilizado correctamente en asiento -1»
                // (el -1 lo ponía el cliente sin llegar a llamar a la API, así que ELMAH no veía nada).
                if (!respuesta.CrearFacturas && (respuesta.Lineas is null || !respuesta.Lineas.Any()))
                {
                    string diagnostico = DiagnosticoContabilizacionSinLineas(reglaContabilizable.Nombre,
                        apuntesBancoRegla, apuntesBancoSeleccionados, apuntesContabilidadRegla, apuntesContabilidadSeleccionados);
                    RegistrarEnElmah(new InvalidOperationException(diagnostico), "Bancos: contabilizar apunte sin líneas");
                    _dialogService.ShowError("No se ha contabilizado nada.\n" + diagnostico);
                    return;
                }

                string textoMensajeFinal;
                if (respuesta.CrearFacturas)
                {
                    // Nesto#536: si las compras están cerradas en la fecha del banco, se pregunta (una vez)
                    // si se contabiliza la factura con la primera fecha permitida
                    List<FacturaConciliacion> facturas = respuesta.Lineas
                        .Where(r => r.TipoApunte == Constantes.TiposApunte.FACTURA && r.TipoCuenta == Constantes.TiposCuenta.PROVEEDOR)
                        .Select(linea => new FacturaConciliacion(CrearPedidoDesdePreContabilidad(linea)!, linea.Documento))
                        .ToList();
                    var creador = new CreadorFacturasConciliacion(_pedidoCompraService, new ServicioDialogosEnHiloUi(_dialogService));
                    ResultadoFacturasConciliacion resultadoFacturas = await creador.CrearFacturas(
                        facturas, BancoSeleccionado.Banco.CuentaContable, respuesta.Documento);
                    CrearFacturaCmpResponse response = resultadoFacturas.Ultima ?? new();
                    respuesta.Lineas = respuesta.Lineas.Where(l => l.TipoApunte != Constantes.TiposApunte.FACTURA).ToList();
                    textoMensajeFinal = $"Facturas creadas: {resultadoFacturas.Creadas}" +
                        (resultadoFacturas.YaExistian > 0 ? $" ({resultadoFacturas.YaExistian} ya estaban contabilizadas y no se han duplicado)" : string.Empty) +
                        (resultadoFacturas.FechaFacturaAceptada.HasValue ? $"\nLas facturas con las compras cerradas van con fecha {resultadoFacturas.FechaFacturaAceptada:dd/MM/yyyy}; los pagos, con la fecha del banco" : string.Empty) +
                        $"\nÚltimo pedido: {response.Pedido}\nÚltima factura: {response.Factura}\nÚltimo asiento: {response.AsientoFactura}";
                }
                else
                {
                    int asiento = await _contabilidadService.Contabilizar(respuesta.Lineas);
                    if (asiento <= 0)
                    {
                        // prdContabilizar devuelve 0 cuando no queda nada que contabilizar en el diario
                        string diagnostico = $"La contabilidad ha devuelto el asiento {asiento} (regla «{reglaContabilizable.Nombre}», " +
                            $"{respuesta.Lineas.Count} líneas, diario {respuesta.Lineas.FirstOrDefault()?.Diario?.Trim()}).";
                        RegistrarEnElmah(new InvalidOperationException(diagnostico), "Bancos: contabilizar apunte devolvió asiento no válido");
                        throw new Exception(diagnostico + " No se ha contabilizado nada: vuelve a intentarlo y, si se repite, avisa a informática.");
                    }
                    textoMensajeFinal = $"Apunte contabilizado correctamente en asiento {asiento}";
                }
                ExtractoProveedor.OlvidarLeido(); // el pago puede haber saldado uno de sus movimientos
                await CargarApuntesContabilidad(FechaDesde, FechaHasta);
                FiltrarRegistros();

                // Seleccionar los apuntes que están después y no estaban antes
                if (ApuntesContabilidad?.Any() == true)
                {
                    var apuntesNuevos = ApuntesContabilidad
                        .Where(a => !idsAntesContabilizar.Contains(a.Id))
                        .ToList();

                    if (apuntesNuevos.Any())
                    {
                        ApunteContabilidadSeleccionado = apuntesNuevos.First();
                        ApuntesContabilidadSeleccionados = apuntesNuevos;
                    }
                }

                _dialogService.ShowNotification(textoMensajeFinal);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al contabilizar el apunte:\n" + ex.Message);
            }
            finally
            {
                IsBusyApuntesBanco = false;
                IsBusyApuntesContabilidad = false;
                EstaContabilizando = false; // Nesto#408
            }
        }

        public ICommand CopiarConceptoPortapapelesCommand { get; private set; }
        private void OnCopiarConceptoPortapapeles()
        {
            if (ApunteBancoSeleccionado is null ||
                ApunteBancoSeleccionado.RegistrosConcepto is null ||
                !ApunteBancoSeleccionado.RegistrosConcepto.Any())
            {
                return;
            }
            StringBuilder html = new();
            StringBuilder plainText = new();
            _ = html.Append(Constantes.Formatos.HTML_BANCO_P_TAG);
            foreach (RegistroComplementarioConcepto concepto in ApunteBancoSeleccionado.RegistrosConcepto)
            {
                _ = html.Append(concepto.ConceptoCompleto);
                _ = html.Append("<br/>");
                _ = plainText.AppendLine(concepto.ConceptoCompleto);
            }

            _ = html.Append("</p>");
            ClipboardHelper.CopyToClipboard(html.ToString(), plainText.ToString());
            _dialogService.ShowNotification("Conceptos copiados al portapapeles");
        }


        public ICommand PuntearApuntesCommand { get; private set; }
        private bool CanPuntearApuntes()
        {
            return !IsBusyPunteando &&
                DescuadrePunteo == 0 && ApuntesBancoSeleccionados is not null
                && ApuntesContabilidadSeleccionados is not null
                && (ApuntesBancoSeleccionados.Any()
                || ApuntesContabilidadSeleccionados.Any());
        }
        private async void OnPuntearApuntes()
        {
            try
            {
                IsBusyPunteando = true;
                GuardarPosicionesSeleccionadas();

                if (ApuntesBancoSeleccionados is not null && ApuntesContabilidadSeleccionados is not null &&
                    ApuntesBancoSeleccionados.Any() && ApuntesContabilidadSeleccionados.Any())
                {
                    await PuntearMovimientosBancoYContabilidad();
                }
                else if (ApuntesBancoSeleccionados is not null && ApuntesBancoSeleccionados.Any())
                {
                    await PuntearMovimientosSoloBanco();
                }
                else if (ApuntesContabilidadSeleccionados is not null && ApuntesContabilidadSeleccionados.Any())
                {
                    await PuntearMovimientosSoloContabilidad();
                }
                else
                {
                    throw new Exception("Tipo de apunte no permitido en el sistema");
                }
                FiltrarRegistros();

                RestaurarSeleccionSiguiente();
            }
            finally
            {
                IsBusyPunteando = false;
            }
        }


        public ICommand PuntearAutomaticamenteCommand { get; private set; }
        private bool CanPuntearAutomaticamente()
        {
            return true;
        }
        private async void OnPuntearAutomaticamente()
        {
            if (!_dialogService.ShowConfirmationAnswer("Punteo automático", "¿Desea proceder al punteo automático de apuntes de misma fecha e importe?"))
            {
                return;
            }
            // Guard: sin las dos listas cargadas no hay nada que puntear (antes: NullReferenceException).
            if (ApuntesBanco is null || ApuntesContabilidad is null)
            {
                _dialogService.ShowError("Carga primero los apuntes del banco y de contabilidad antes de puntear.");
                return;
            }
            try
            {
                int punteados = 0;
                foreach (ApunteBancarioWrapper? apunteBanco in ApuntesBanco.Where(a => a.EstadoPunteo != EstadoPunteo.CompletamentePunteado))
                {
                    IEnumerable<ContabilidadWrapper> apuntesContabilidadEncontrados = ApuntesContabilidad
                        .Where(c => c.Importe == apunteBanco.ImporteMovimiento && c.Fecha == apunteBanco.FechaOperacion && c.EstadoPunteo != EstadoPunteo.CompletamentePunteado);

                    ContabilidadWrapper apunteContabilidad;

                    if (apuntesContabilidadEncontrados is null || apuntesContabilidadEncontrados.Count() != 1)
                    {
                        continue;
                    }

                    apunteContabilidad = apuntesContabilidadEncontrados.Single();
                    _ = await _bancosService.CrearPunteo(apunteBanco.Id, apunteContabilidad.Id, apunteBanco.ImporteMovimiento, SIMBOLO_PUNTEO_CONCILIACION).ConfigureAwait(true);
                    apunteBanco.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                    apunteContabilidad.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                    punteados++;
                }
                _dialogService.ShowNotification($"Punteados automáticamente {punteados} apuntes");
                FiltrarRegistros();
            }
            catch (Exception ex)
            {
                // Este manejador es async void: relanzar aquí mata el PROCESO entero (nadie puede
                // observar la excepción; era el crash intermitente "Serie de pruebas anulada" de
                // CajasTests y el pantallazo en producción). Se muestra el error y se sigue vivo.
                _dialogService.ShowError("No se ha podido realizar el punteo automático:\n" + ex.Message);
            }
        }

        public ICommand RegularizarDiferenciaCommand { get; private set; }
        private bool CanRegularizarDiferencia()
        {
            return !EstaContabilizando // Nesto#408: candado compartido con Contabilizar apunte
                && ApuntesBancoSeleccionados != null && ApuntesContabilidadSeleccionados != null
                && DescuadrePunteo != 0
                && Math.Abs(DescuadrePunteo) < .5M;
        }
        private async void OnRegularizarDiferencia()
        {
            if (!_dialogService.ShowConfirmationAnswer("Regularizar", $"¿Desea proceder a la regularización de {DescuadrePunteo:c}?"))
            {
                return;
            }

            List<ContabilidadDTO> movimientosApunte;
            ContabilidadDTO apunteGasto = new();
            ContabilidadDTO ultimoApunteIngreso = new();
            ContabilidadDTO primerApunte = new();

            foreach (ContabilidadWrapper apunte in ApuntesContabilidadSeleccionados)
            {
                movimientosApunte = await _contabilidadService.LeerAsientoContable(Constantes.Empresas.EMPRESA_DEFECTO, apunte.Asiento);
                apunteGasto = movimientosApunte.Where(m => m.Cuenta.StartsWith("6")).FirstOrDefault();
                if (apunteGasto != null)
                {
                    break;
                }
                ultimoApunteIngreso = movimientosApunte.Where(m => m.Cuenta.StartsWith("7")).FirstOrDefault();
                primerApunte = movimientosApunte.FirstOrDefault();
            }

            if (apunteGasto is null && ultimoApunteIngreso is not null)
            {
                apunteGasto = ultimoApunteIngreso;
            }

            if (apunteGasto is null && BancoSeleccionado.CumpleCondicionesTPV(ApunteBancoSeleccionado) && primerApunte is not null)
            {
                apunteGasto = primerApunte;
                apunteGasto.Cuenta = Constantes.Cuentas.GASTOS_DATAFONO;
                if (string.IsNullOrEmpty(apunteGasto.CentroCoste))
                {
                    apunteGasto.CentroCoste = Constantes.Empresas.CENTRO_COSTE_DEFECTO;
                }
                if (string.IsNullOrEmpty(apunteGasto.Departamento))
                {
                    apunteGasto.Departamento = Constantes.Empresas.DEPARTAMENTO_DEFECTO;
                }
            }

            // #382: la delegación por defecto del usuario (mismo parámetro que usa CajasViewModel)
            string delegacionUsuario = await _configuracion.leerParametro(
                Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto);

            if (apunteGasto is null)
            {
                string cuentaIntroducida = _dialogService.GetText(
                    "Seleccionar cuenta",
                    "No se ha encontrado cuenta de gasto ni ingreso.\nIntroduzca la cuenta contable (ej: 629., 572.13):");
                if (string.IsNullOrWhiteSpace(cuentaIntroducida))
                {
                    return;
                }
                if (!CuentaContableHelper.TryExpandirCuenta(cuentaIntroducida, out string cuentaExpandida)
                    || !CuentaContableHelper.EsCuentaValida(cuentaExpandida))
                {
                    _dialogService.ShowNotification($"La cuenta '{cuentaIntroducida}' no tiene un formato válido");
                    return;
                }
                // #382: antes era "primerApunte ?? new {...defaults...}": primerApunte nunca es null
                // (es la línea del banco, 57x, SIN centro de coste/delegación/departamento), así que
                // los defaults eran código muerto y el trigger rechazaba el gasto.
                apunteGasto = CrearApunteRegularizacionManual(cuentaExpandida, delegacionUsuario);
            }

            AsegurarImputacion(apunteGasto, delegacionUsuario);
            try
            {
                EstaContabilizando = true; // Nesto#408: mismo candado que Contabilizar apunte
                PreContabilidadDTO apunteNuevo = apunteGasto.ToPreContabilidadDTO();
                apunteNuevo.Diario = "_ConcBanco";
                apunteNuevo.TipoApunte = Constantes.TiposApunte.PASO_A_CARTERA;
                apunteNuevo.TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE;
                apunteNuevo.Concepto = $"Reg. Dif. {ApunteContabilidadSeleccionado.Concepto}";
                apunteNuevo.Concepto = FuncionesAuxiliaresReglas.FormatearConcepto(apunteNuevo.Concepto);
                apunteNuevo.Documento = ApunteContabilidadSeleccionado.Documento;
                apunteNuevo.Fecha = new DateOnly(ApunteContabilidadSeleccionado.Fecha.Year, ApunteContabilidadSeleccionado.Fecha.Month, ApunteContabilidadSeleccionado.Fecha.Day);
                decimal importeRegularizacion = DescuadrePunteo;
                apunteNuevo.Debe = importeRegularizacion < 0 ? -importeRegularizacion : 0;
                apunteNuevo.Haber = importeRegularizacion > 0 ? importeRegularizacion : 0;
                apunteNuevo.Contrapartida = BancoSeleccionado.Banco.CuentaContable;
                int asientoCreado = await _contabilidadService.Contabilizar(apunteNuevo);
                await CargarApuntesContabilidad(FechaDesde, FechaHasta);
                _dialogService.ShowNotification($"Regularizado correctamente en asiento {asientoCreado}");
                FiltrarRegistros();
            }
            catch (Exception ex)
            {
                throw new Exception("No se pudo regularizar el movimiento", ex);
            }
            finally
            {
                EstaContabilizando = false; // Nesto#408
            }
        }

        /// <summary>
        /// Nesto#382: línea de regularización con cuenta introducida a mano. NO se reutiliza la
        /// línea del banco (57x, sin imputación): el trigger de contabilidad rechaza un gasto sin
        /// centro de coste, delegación ni departamento. Se imputa a la delegación por defecto del
        /// usuario más los defaults de centro de coste y departamento.
        /// </summary>
        internal static ContabilidadDTO CrearApunteRegularizacionManual(string cuentaExpandida, string delegacionUsuario)
        {
            return new ContabilidadDTO
            {
                Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                Cuenta = cuentaExpandida,
                Delegacion = string.IsNullOrWhiteSpace(delegacionUsuario) ? null : delegacionUsuario.Trim(),
                CentroCoste = Constantes.Empresas.CENTRO_COSTE_DEFECTO,
                Departamento = Constantes.Empresas.DEPARTAMENTO_DEFECTO
            };
        }

        /// <summary>
        /// Nesto#382: red de seguridad para las demás ramas (6xx/7xx heredadas de un asiento):
        /// si la línea elegida llega sin NINGUNA imputación, se completa igual que la manual.
        /// Una línea ya imputada no se toca (conserva la imputación original del asiento).
        /// </summary>
        internal static void AsegurarImputacion(ContabilidadDTO apunte, string delegacionUsuario)
        {
            if (apunte is null)
            {
                return;
            }
            if (!string.IsNullOrWhiteSpace(apunte.CentroCoste)
                || !string.IsNullOrWhiteSpace(apunte.Delegacion)
                || !string.IsNullOrWhiteSpace(apunte.Departamento))
            {
                return;
            }
            apunte.Delegacion = string.IsNullOrWhiteSpace(delegacionUsuario) ? null : delegacionUsuario.Trim();
            apunte.CentroCoste = Constantes.Empresas.CENTRO_COSTE_DEFECTO;
            apunte.Departamento = Constantes.Empresas.DEPARTAMENTO_DEFECTO;
        }


        public ICommand SeleccionarApuntesBancoCommand { get; private set; }
        private void OnSeleccionarApuntesBanco(IList apuntes)
        {
            IEnumerable<ApunteBancarioWrapper> selectedItems = apuntes.OfType<ApunteBancarioWrapper>();
            ApuntesBancoSeleccionados = selectedItems;
            SaldoPunteoApuntesBanco = selectedItems
                .Where(s => s.EstadoPunteo != EstadoPunteo.CompletamentePunteado)
                .Select(s => s.ImporteMovimiento)
                .DefaultIfEmpty(0)
                .Sum();
        }

        public ICommand SeleccionarApuntesContabilidadCommand { get; private set; }
        private void OnSeleccionarApuntesContabilidad(IList apuntes)
        {
            IEnumerable<ContabilidadWrapper> selectedItems = apuntes.OfType<ContabilidadWrapper>();
            ApuntesContabilidadSeleccionados = selectedItems;
            SaldoPunteoApuntesContabilidad = selectedItems
                .Where(s => s.EstadoPunteo != EstadoPunteo.CompletamentePunteado)
                .Select(s => s.Importe)
                .DefaultIfEmpty(0)
                .Sum();
        }

        public ICommand DeshacerUltimaConciliacionCommand { get; private set; }
        private async void OnDeshacerUltimaConciliacion()
        {
            try
            {
                ConciliacionEliminadaDTO conciliacion = await _bancosService.DeshacerUltimaConciliacion();

                if (conciliacion == null)
                {
                    _dialogService.ShowNotification("No hay conciliaciones que deshacer.");
                    return;
                }

                // Refrescamos los apuntes para que se actualice el estado de punteo
                await CargarApuntes(FechaDesde, FechaHasta);

                _dialogService.ShowNotification(
                    $"Se ha eliminado la conciliación:\n" +
                    $"ID: {conciliacion.Id}\n" +
                    $"Importe: {conciliacion.ImportePunteado:C}\n" +
                    $"Usuario: {conciliacion.Usuario}\n" +
                    $"Fecha: {conciliacion.FechaCreacion:g}");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"Error al deshacer la conciliación: {ex.Message}");
            }
        }

        public ICommand DeshacerConciliacionAnteriorCommand { get; private set; }
        private bool CanDeshacerConciliacionAnterior()
        {
            return EsUsuarioAdministracion;
        }
        private async void OnDeshacerConciliacionAnterior()
        {
            try
            {
                // Pedir el número de orden al usuario
                string? numeroOrdenStr = _dialogService.GetText(
                    "Deshacer conciliación anterior",
                    "Introduzca el número de orden (ApunteContabilidadId) a deshacer:");

                if (string.IsNullOrWhiteSpace(numeroOrdenStr))
                {
                    return;
                }

                if (!int.TryParse(numeroOrdenStr, out int apunteContabilidadId))
                {
                    _dialogService.ShowError("El número de orden debe ser un valor numérico válido.");
                    return;
                }

                // Confirmar la operación
                if (!_dialogService.ShowConfirmationAnswer(
                    "Confirmar eliminación",
                    $"¿Está seguro de que desea eliminar todas las conciliaciones asociadas al apunte de contabilidad {apunteContabilidadId}?"))
                {
                    return;
                }

                List<ConciliacionEliminadaDTO> conciliaciones = await _bancosService.DeshacerConciliacionPorApunte(apunteContabilidadId);

                if (conciliaciones == null || !conciliaciones.Any())
                {
                    _dialogService.ShowNotification($"No se encontraron conciliaciones para el apunte de contabilidad {apunteContabilidadId}.");
                    return;
                }

                // Refrescamos los apuntes para que se actualice el estado de punteo
                await CargarApuntes(FechaDesde, FechaHasta);

                decimal totalImporte = conciliaciones.Sum(c => c.ImportePunteado);
                _dialogService.ShowNotification(
                    $"Se han eliminado {conciliaciones.Count} conciliación(es):\n" +
                    $"Apunte Contabilidad: {apunteContabilidadId}\n" +
                    $"Importe total: {totalImporte:C}");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError($"Error al deshacer la conciliación: {ex.Message}");
            }
        }

        #endregion

        #region "Métodos Auxiliares"


        private bool ApuntesBancoFilter(object item)
        {
            return item is ApunteBancarioWrapper apunteBanco && apunteBanco.Visible;
        }
        private bool ApuntesContabilidadFilter(object item)
        {
            return item is ContabilidadWrapper apunteContabilidad && apunteContabilidad.Visible;
        }

        private Task _cargaApuntesTask;
        private async Task CargarApuntes(DateTime fechaDesde, DateTime fechaHasta)
        {
            if (fechaDesde == DateTime.MinValue || FechaHasta == DateTime.MinValue)
            {
                return;
            }
            if (fechaDesde > fechaHasta)
            {
                return;
            }
            if (BancoSeleccionado?.Banco is null)
            {
                return;
            }
            // Esperar la carga anterior si aún no ha terminado. OJO: sin ConfigureAwait(false),
            // para seguir en el hilo de UI después del await. La versión anterior usaba
            // ConfigureAwait(false) + ContinueWith(TaskScheduler.FromCurrentSynchronizationContext()),
            // y cuando DOS cargas se solapaban (cambiar fechas/banco rápido) el continuation corría
            // en un hilo del pool sin SynchronizationContext -> InvalidOperationException que nadie
            // observaba (los call sites son fire-and-forget) -> UnobservedTaskException en ELMAH
            // (caso real 17/07/26). Con async/await normal la vuelta al hilo de UI es automática y
            // la excepción siempre queda observada.
            if (_cargaApuntesTask != null && !_cargaApuntesTask.IsCompleted)
            {
                try
                {
                    await _cargaApuntesTask;
                }
                catch
                {
                    // El error de la carga anterior ya se mostró en su propia ejecución.
                }
            }

            ExtractoProveedor.OlvidarLeido();
            Task carga = Task.WhenAll(
                CargarApuntesBanco(fechaDesde, fechaHasta),
                CargarApuntesContabilidad(fechaDesde, fechaHasta));
            _cargaApuntesTask = carga;
            try
            {
                await carga;
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al cargar los apuntes:\n" + ex.Message);
                return;
            }
            FiltrarRegistros();
        }
        // Nesto#488: sin ConfigureAwait(false). Tras el await se asignan propiedades enlazadas y se crea la
        // CollectionView (que es del hilo que la crea): todo eso tiene que ocurrir en el hilo de la UI.
        private async Task CargarApuntesBanco(DateTime fechaDesde, DateTime fechaHasta)
        {
            try
            {
                IsBusyApuntesBanco = true;
                List<ApunteBancarioDTO> lista = await _bancosService.LeerApuntesBanco(Constantes.Empresas.EMPRESA_DEFECTO, BancoSeleccionado.Banco.Codigo, fechaDesde, fechaHasta);
                ApuntesBanco = [.. lista.Select(apunteBancarioDTO => new ApunteBancarioWrapper(apunteBancarioDTO))];
                ApuntesBancoCollectionView = CollectionViewSource.GetDefaultView(ApuntesBanco);
                SaldoInicialBanco = await _bancosService.SaldoBancoInicial(BancoSeleccionado.Banco.Entidad, BancoSeleccionado.Banco.Oficina, BancoSeleccionado.Banco.NumeroCuenta, fechaDesde);
                SaldoFinalBanco = await _bancosService.SaldoBancoFinal(BancoSeleccionado.Banco.Entidad, BancoSeleccionado.Banco.Oficina, BancoSeleccionado.Banco.NumeroCuenta, fechaHasta);
            }
            catch (Exception ex)
            {
                throw new Exception("No se han podido cargar los apuntes del banco", ex);
            }
            finally
            {
                IsBusyApuntesBanco = false;
            }

        }
        private async Task CargarApuntesContabilidad(DateTime fechaDesde, DateTime fechaHasta)
        {
            try
            {
                IsBusyApuntesContabilidad = true;
                List<ContabilidadDTO> lista = await _contabilidadService.LeerApuntesContabilidad(Constantes.Empresas.EMPRESA_DEFECTO, BancoSeleccionado.Banco.CuentaContable, fechaDesde, fechaHasta);
                ApuntesContabilidad = [.. lista.Select(contabilidadDTO => new ContabilidadWrapper(contabilidadDTO))];
                ApuntesContabilidadCollectionView = CollectionViewSource.GetDefaultView(ApuntesContabilidad);
                SaldoInicialContabilidad = await _contabilidadService.SaldoCuenta(BancoSeleccionado.Banco.Empresa, BancoSeleccionado.Banco.CuentaContable, fechaDesde.AddDays(-1));
            }
            catch (Exception ex)
            {
                throw new Exception("No se han podido cargar los apuntes de contabilidad", ex);
            }
            finally
            {
                IsBusyApuntesContabilidad = false;
            }

        }
        private async Task CargarExtractoClienteAsiento(ContabilidadWrapper value)
        {
            if (value is null)
            {
                ExtractosClienteAsientoSeleccionado = [];
                return;
            }
            ExtractosClienteAsientoSeleccionado = await _bancosService.LeerExtractoClienteAsiento(Constantes.Empresas.EMPRESA_DEFECTO, value.Asiento);
        }
        private async Task CargarMovimientosRelacionadosTPV(string tipoDatafono, CancellationToken cancellationToken = default)
        {
            try
            {
                // Guardar referencia al apunte actual para validación posterior
                var apunteActual = ApunteBancoSeleccionado;
                if (apunteActual == null)
                {
                    return;
                }

                string modoCaptura = tipoDatafono == "WEB" ? "3" : tipoDatafono == "ON " ? "1" : throw new Exception("Tipo de datáfono no contemplado");

                MovimientosTPV = await _bancosService.LeerMovimientosTPV(fechaCaptura: apunteActual.FechaOperacion.AddDays(-1), modoCaptura);

                // Verificar que no se canceló la operación y que el apunte sigue siendo el mismo
                if (cancellationToken.IsCancellationRequested || ApunteBancoSeleccionado != apunteActual)
                {
                    return;
                }

                PrepagosPendientes = [];
                MovimientosRelacionados = [.. MovimientosTPV];

                if (apunteActual.ImporteMovimiento != MovimientosRelacionados.Sum(m => m.ImporteOperacion))
                {
                    MovimientosTPV = await _bancosService.LeerMovimientosTPV(fechaCaptura: apunteActual.FechaOperacion.AddDays(-1), "4");

                    if (cancellationToken.IsCancellationRequested || ApunteBancoSeleccionado != apunteActual)
                    {
                        return;
                    }

                    // Nesto#490 (4C.5, tramo 4): el AddRange de las colecciones era una extensión de Prism.Core; hace lo
                    // mismo que hacía aquella: un Add por cada movimiento
                    foreach (MovimientoTPV movimiento in MovimientosTPV)
                    {
                        MovimientosRelacionados.Add(movimiento);
                    }
                }

                // Verificaciones finales con el apunte actual
                if (cancellationToken.IsCancellationRequested || ApunteBancoSeleccionado != apunteActual)
                {
                    return;
                }

                if (apunteActual.ImporteMovimiento != MovimientosRelacionados.Sum(m => m.ImporteOperacion))
                {
                    MovimientosRelacionados = new ObservableCollection<MovimientoTPV>(MovimientosRelacionados.Where(m => m.ModoCaptura == modoCaptura));
                }

                if (apunteActual.ImporteMovimiento != MovimientosRelacionados.Sum(m => m.ImporteOperacion))
                {
                    _dialogService.ShowError($"El cierre de datáfono descuadra en {-apunteActual.ImporteMovimiento + MovimientosTPV.Sum(m => m.ImporteOperacion):C}");
                }
            }
            catch (OperationCanceledException)
            {
                // Operación cancelada, no hacer nada
            }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    _dialogService.ShowError("Error al cargar movimientos relacionados: " + ex.Message);
                }
            }
        }
        private async Task CargarPrepagosPendientes()
        {
            PrepagosPendientes = MovimientoTPVSeleccionado is not null
                ? await _bancosService.LeerPrepagosPendientes(MovimientoTPVSeleccionado.ImporteOperacion)
                : null;
        }
        private PedidoCompraDTO? CrearPedidoDesdePreContabilidad(PreContabilidadDTO? linea)
        {
            if (linea == null)
            {
                return null;
            }
            PedidoCompraDTO pedido = new()
            {
                Empresa = BancoSeleccionado.Banco.Empresa,
                CodigoIvaProveedor = Constantes.Empresas.IVA_DEFECTO,
                Proveedor = linea.Cuenta,
                Contacto = linea.Contacto,
                Fecha = new DateTime(linea.Fecha.Year, linea.Fecha.Month, linea.Fecha.Day),
                PrimerVencimiento = new DateTime(linea.Fecha.Year, linea.Fecha.Month, linea.Fecha.Day),
                FacturaProveedor = linea.Documento,
                FormaPago = Constantes.FormasPago.TRANSFERENCIA,
                PlazosPago = Constantes.PlazosPago.CONTADO,
                PeriodoFacturacion = Constantes.PeriodosFacturacion.NORMAL
            };
            pedido.Lineas.Add(new LineaPedidoCompraDTO
            {
                TipoLinea = Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE,
                Producto = linea.Contrapartida,
                Cantidad = 1,
                PrecioUnitario = linea.Debe - linea.Haber,
                CodigoIvaProducto = Constantes.Empresas.IVA_DEFECTO,
                PorcentajeIva = .21M,
                FechaRecepcion = pedido.Fecha,
                Delegacion = linea.Delegacion,
                Departamento = linea.Departamento,
                CentroCoste = linea.CentroCoste,
                Texto = linea.Concepto,
                Enviado = true
            });
            return pedido;
        }
        public static PreContabilidadDTO CrearPrecontabilidadDefecto()
        {
            return new PreContabilidadDTO
            {
                Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                TipoCuenta = Constantes.TiposCuenta.CUENTA_CONTABLE,
                TipoApunte = Constantes.TiposApunte.PASO_A_CARTERA,
                Asiento = 1
            };
        }
        private void FiltrarRegistros()
        {
            if (ApuntesBanco != null)
            {
                foreach (ApunteBancarioWrapper apunteBanco in ApuntesBanco)
                {
                    if (apunteBanco != null)
                    {
                        apunteBanco.Visible = MostrarEstadoPunteo(apunteBanco.EstadoPunteo);
                    }
                }
                if (ApuntesBancoCollectionView != null)
                {
                    ApuntesBancoCollectionView.Filter = ApuntesBancoFilter;
                }
            }

            if (ApuntesContabilidad != null)
            {
                foreach (ContabilidadWrapper apunteContabilidad in ApuntesContabilidad)
                {
                    if (apunteContabilidad != null)
                    {
                        apunteContabilidad.Visible = MostrarEstadoPunteo(apunteContabilidad.EstadoPunteo);
                    }
                }
                if (ApuntesContabilidadCollectionView != null)
                {
                    ApuntesContabilidadCollectionView.Filter = ApuntesContabilidadFilter;
                }
            }

            OnPropertyChanged(nameof(ContadorApuntesBanco));
            OnPropertyChanged(nameof(ContadorApuntesContabilidad));
        }

        private void GuardarPosicionesSeleccionadas()
        {
            if (ApunteBancoSeleccionado != null && ApuntesBancoCollectionView != null)
            {
                _ultimoApunteBancoSeleccionado = ApunteBancoSeleccionado;
                var listaOrdenada = ApuntesBancoCollectionView.Cast<ApunteBancarioWrapper>().ToList();
                _ultimoIndiceBancoSeleccionado = listaOrdenada.IndexOf(ApunteBancoSeleccionado);
            }

            if (ApunteContabilidadSeleccionado != null && ApuntesContabilidadCollectionView != null)
            {
                _ultimoApunteContabilidadSeleccionado = ApunteContabilidadSeleccionado;
                var listaOrdenada = ApuntesContabilidadCollectionView.Cast<ContabilidadWrapper>().ToList();
                _ultimoIndiceContabilidadSeleccionado = listaOrdenada.IndexOf(ApunteContabilidadSeleccionado);
            }
        }
        private static Dictionary<string, string> LeerDiccionarioFechas(string valor, string codigoBanco)
        {
            // Si está vacío, devolvemos diccionario vacío
            if (string.IsNullOrWhiteSpace(valor))
            {
                return [];
            }

            // Intentamos deserializar como JSON
            try
            {
                var diccionario = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(valor);
                if (diccionario != null)
                {
                    return diccionario;
                }
            }
            catch
            {
                // Si falla, comprobamos si es una fecha en formato antiguo
                if (DateTime.TryParseExact(valor, "dd/MM/yy", null, System.Globalization.DateTimeStyles.None, out var fecha))
                {
                    // Creamos diccionario con el banco actual
                    return new Dictionary<string, string> { [codigoBanco] = fecha.ToString("dd/MM/yy") };
                }
            }
            // Si no es ni JSON ni fecha, devolvemos vacío
            return [];
        }

        private bool MostrarEstadoPunteo(EstadoPunteo estadoPunteo)
        {
            return estadoPunteo switch
            {
                EstadoPunteo.SinPuntear => MostrarSinPuntear,
                EstadoPunteo.CompletamentePunteado => MostrarCompletamentePunteado,
                EstadoPunteo.ParcialmentePunteado => MostrarParcialmentePunteado,
                _ => true,
            };
        }
        private async Task PuntearMovimientosSoloBanco()
        {
            int grupoPunteo = ApuntesBancoSeleccionados
                .OrderByDescending(apunte => apunte.ImporteMovimiento)
                .First()
                .Id;
            foreach (ApunteBancarioWrapper apunte in ApuntesBancoSeleccionados)
            {
                _ = await _bancosService.CrearPunteo(apunte.Id, null, apunte.ImporteMovimiento, SIMBOLO_PUNTEO_CONCILIACION, grupoPunteo);
                apunte.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
            }
            _dialogService.ShowNotification("Liquidado correctamente");
        }
        private async Task PuntearMovimientosSoloContabilidad()
        {
            int grupoPunteo = ApuntesContabilidadSeleccionados
                .OrderByDescending(apunte => apunte.Importe)
                .ThenBy(apunte => apunte.Debe)
                .First()
                .Id;
            foreach (ContabilidadWrapper apunte in ApuntesContabilidadSeleccionados)
            {
                _ = await _bancosService.CrearPunteo(null, apunte.Id, apunte.Importe, SIMBOLO_PUNTEO_CONCILIACION, grupoPunteo);
                apunte.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
            }
            _dialogService.ShowNotification("Liquidado correctamente");
        }
        private async Task PuntearMovimientosBancoYContabilidad()
        {
            Queue<ApunteBancarioWrapper> colaBanco = new(ApuntesBancoSeleccionados.Where(b => b.EstadoPunteo != EstadoPunteo.CompletamentePunteado));
            Queue<ContabilidadWrapper> colaContabilidad = new(ApuntesContabilidadSeleccionados.Where(c => c.EstadoPunteo != EstadoPunteo.CompletamentePunteado));

            ApunteBancarioWrapper? apunteBanco = colaBanco.Peek();
            ContabilidadWrapper? apunteContabilidad = colaContabilidad.Peek();

            decimal importeRestanteBanco = apunteBanco.ImporteMovimiento;
            decimal importeRestanteContabilidad = apunteContabilidad.Importe;
            decimal importePunteo = 0;
            try
            {
                while (colaBanco.Count > 0 && colaContabilidad.Count > 0)
                {
                    int apunteBancoId = apunteBanco.Id;
                    int apunteContabilidadId = apunteContabilidad.Id;

                    if (importeRestanteBanco == 0)
                    {
                        importeRestanteBanco = apunteBanco.ImporteMovimiento;
                    }
                    if (importeRestanteContabilidad == 0)
                    {
                        importeRestanteContabilidad = apunteContabilidad.Importe;
                    }

                    if (Math.Abs(importeRestanteBanco) > Math.Abs(importeRestanteContabilidad) ||
                        (importeRestanteBanco != importeRestanteContabilidad && colaBanco.Count == 1 && colaContabilidad.Count > 1))
                    {
                        importePunteo = importeRestanteContabilidad;
                        importeRestanteBanco -= importeRestanteContabilidad;
                        importeRestanteContabilidad = 0;
                        _ = colaContabilidad.Dequeue();
                        apunteBanco.EstadoPunteo = EstadoPunteo.ParcialmentePunteado;
                        apunteContabilidad.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                        apunteContabilidad = colaContabilidad.Count > 0 ? colaContabilidad.Peek() : null;
                    }
                    else if (Math.Abs(importeRestanteBanco) < Math.Abs(importeRestanteContabilidad) ||
                        (importeRestanteBanco != importeRestanteContabilidad && colaContabilidad.Count == 1 && colaBanco.Count > 1))
                    {
                        importePunteo = importeRestanteBanco;
                        importeRestanteContabilidad -= importeRestanteBanco;
                        importeRestanteBanco = 0;
                        _ = colaBanco.Dequeue();
                        apunteBanco.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                        apunteContabilidad.EstadoPunteo = EstadoPunteo.ParcialmentePunteado;
                        apunteBanco = colaBanco.Count > 0 ? colaBanco.Peek() : null;
                    }
                    else
                    {
                        importePunteo = importeRestanteBanco; // que es igual a importeRestanteContabilidad
                        importeRestanteContabilidad = 0;
                        importeRestanteBanco = 0;
                        _ = colaBanco.Dequeue();
                        _ = colaContabilidad.Dequeue();
                        apunteBanco.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                        apunteContabilidad.EstadoPunteo = EstadoPunteo.CompletamentePunteado;
                        apunteBanco = colaBanco.Count > 0 ? colaBanco.Peek() : null;
                        apunteContabilidad = colaContabilidad.Count > 0 ? colaContabilidad.Peek() : null;
                    }

                    _ = await _bancosService.CrearPunteo(apunteBancoId, apunteContabilidadId, importePunteo, SIMBOLO_PUNTEO_CONCILIACION);

                }
                _dialogService.ShowNotification("Liquidado correctamente");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError("Error al puntear:\n" + ex.Message);
            }
        }
        private void RestaurarSeleccionSiguiente()
        {
            // Restaurar selección en ApuntesBanco
            if (_ultimoApunteBancoSeleccionado != null && ApuntesBancoCollectionView != null)
            {
                var elementosVisibles = ApuntesBancoCollectionView.Cast<ApunteBancarioWrapper>()
                    .Where(a => a.Visible).ToList();

                if (elementosVisibles.Any())
                {
                    ApunteBancarioWrapper siguienteElemento = null;

                    // Verificar si el elemento seleccionado original aún está visible
                    if (_ultimoApunteBancoSeleccionado.Visible)
                    {
                        // Si el elemento original sigue visible, mantenerlo seleccionado
                        siguienteElemento = _ultimoApunteBancoSeleccionado;
                    }
                    else
                    {
                        // Si el elemento original desapareció, buscar el siguiente en la posición guardada
                        if (_ultimoIndiceBancoSeleccionado < elementosVisibles.Count)
                        {
                            siguienteElemento = elementosVisibles[_ultimoIndiceBancoSeleccionado];
                        }
                        else if (elementosVisibles.Count > 0)
                        {
                            // Si no hay elemento en esa posición, tomar el último disponible
                            siguienteElemento = elementosVisibles[^1];
                        }
                    }

                    ApunteBancoSeleccionado = siguienteElemento ?? elementosVisibles.FirstOrDefault();
                }
            }

            // Restaurar selección en ApuntesContabilidad
            if (_ultimoApunteContabilidadSeleccionado != null && ApuntesContabilidadCollectionView != null)
            {
                var elementosVisibles = ApuntesContabilidadCollectionView.Cast<ContabilidadWrapper>()
                    .Where(a => a.Visible).ToList();

                if (elementosVisibles.Any())
                {
                    ContabilidadWrapper siguienteElemento = null;

                    // Verificar si el elemento seleccionado original aún está visible
                    if (_ultimoApunteContabilidadSeleccionado.Visible)
                    {
                        // Si el elemento original sigue visible, mantenerlo seleccionado
                        siguienteElemento = _ultimoApunteContabilidadSeleccionado;
                    }
                    else
                    {
                        // Si el elemento original desapareció, buscar el siguiente en la posición guardada
                        if (_ultimoIndiceContabilidadSeleccionado < elementosVisibles.Count)
                        {
                            siguienteElemento = elementosVisibles[_ultimoIndiceContabilidadSeleccionado];
                        }
                        else if (elementosVisibles.Count > 0)
                        {
                            siguienteElemento = elementosVisibles[^1];
                        }
                    }

                    ApunteContabilidadSeleccionado = siguienteElemento ?? elementosVisibles.FirstOrDefault();
                }
            }

            // Limpiar las referencias guardadas
            _ultimoApunteBancoSeleccionado = null;
            _ultimoApunteContabilidadSeleccionado = null;
            _ultimoIndiceBancoSeleccionado = -1;
            _ultimoIndiceContabilidadSeleccionado = -1;
        }
        private static string SerializarDiccionarioFechas(Dictionary<string, string> diccionario)
        {
            return System.Text.Json.JsonSerializer.Serialize(diccionario);
        }

        #endregion


        // Nesto#490 (4C.4, 6.º tramo): lo que hacía OnNavigatedTo. Pestaña nueva en cada navegación, como antes.
        public override async void AlLlegar(ParametrosNavegacion parametros)
        {
            string parametroBanco = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaUltimoBanco);
            string fechasDesdeJson = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaDesde);
            _fechasDesdePorBanco = LeerDiccionarioFechas(fechasDesdeJson, parametroBanco);

            string fechasHastaJson = await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.ConciliacionBancariaFechaHasta);
            _fechasHastaPorBanco = LeerDiccionarioFechas(fechasHastaJson, parametroBanco);

            BancoSeleccionado = ListaBancos.Single(b => b.Banco.Codigo == parametroBanco);
        }
    }
}

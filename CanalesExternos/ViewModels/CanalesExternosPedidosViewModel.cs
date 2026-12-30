using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Nesto.ViewModels;
using Nesto.Modulos.PedidoVenta;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos.Interfaces;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using RelayCommand = CommunityToolkit.Mvvm.Input.RelayCommand;

namespace Nesto.Modulos.CanalesExternos.ViewModels
{
    public class CanalesExternosPedidosViewModel : ViewModelBase
    {
        private IConfiguracion Configuracion { get; }
        private IServicioDialogos DialogService { get; }
        public IPedidoVentaService PedidoVentaService { get; }

        public event EventHandler CanalSeleccionadoHaCambiado;

        private ICanalExternoPedidos _canalSeleccionado;
        private ColeccionFiltrable _listaPedidos;
        
        private Dictionary<string, ICanalExternoPedidos> _factory = new Dictionary<string, ICanalExternoPedidos>();
        // Nesto#490 (4C.5, tramo 3a): el contenedor solo servía para abrir el pedido de Nesto
        private readonly IAbridorPedidos _abridorPedidos;

        private readonly IFacturasAmazonService _facturasAmazonService;

        public CanalesExternosPedidosViewModel(IConfiguracion configuracion, IServicioDialogos dialogService, IPedidoVentaService pedidoVentaService, IAbridorPedidos abridorPedidos, IFacturasAmazonService facturasAmazonService, IClientesPorTelefonoService clientesPorTelefonoService)
        {
            Configuracion = configuracion;
            DialogService = dialogService;
            PedidoVentaService = pedidoVentaService;
            _abridorPedidos = abridorPedidos;
            _facturasAmazonService = facturasAmazonService;

            Factory.Add("Miravia", new CanalExternoPedidosMiravia(configuracion, clientesPorTelefonoService));
            // Nesto#499: si Amazon rechaza una confirmación (se comprueba en segundo plano), aviso no modal + ELMAH.
            // El Show no modal de IServicioDialogos ya abre en el hilo de UI (antes, DialogServiceEnHiloUi).
            var avisoConfirmacionAmazon = new ApisExternas.AvisoConfirmacionAmazonNoModal(
                dialogService,
                () => Contenedor.Actual?.Resolver<IServicioRegistroErrores>());
            Factory.Add("Amazon", new CanalExternoPedidosAmazon(configuracion, clientesPorTelefonoService, avisoConfirmacionAmazon));
            // Nesto#533: el cheque regalo canjeado en la tienda (reglas NVCHEQUE-*) entra como la línea del cheque
            Factory.Add("PrestashopNV", new CanalExternoPedidosPrestashopNuevaVision(configuracion, clientesPorTelefonoService,
                Contenedor.Actual?.Resolver<Nesto.Infrastructure.Services.IServicioChequesRegalo>(),
                Contenedor.Actual?.Resolver<Nesto.Infrastructure.Services.IServicioCupones>())); // Nesto#518
            // Nesto#520: la tienda de Eva Visnú (evavisnu.com), igual que la de Nueva Visión salvo la serie (EV)
            Factory.Add("PrestashopEV", new CanalExternoPedidosPrestashopEvaVisnu(configuracion, clientesPorTelefonoService));
            
            CrearComandos();

            ListaPedidos = new ColeccionFiltrable(new ObservableCollection<PedidoCanalExterno>());
            ListaPedidos.TieneDatosIniciales = true;
            ListaPedidos.ElementoSeleccionadoChanging += (sender, args) => 
            {
                
            };
            ListaPedidos.ElementoSeleccionadoChanged += (sender, args) => {
                CargarPedidoSeleccionado();                
            };

            Titulo = "Canales Externos Pedidos";
        }

        internal static bool EsFba(PedidoCanalExterno pedido)
        {
            return pedido?.PedidoCanalId?.StartsWith("FBA") == true || pedido?.Pedido?.comentarios?.StartsWith("FBA") == true;
        }

        private async void CargarPedidoSeleccionado()
        {
            PedidoCanalExterno pedidoSeleccionado = (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno);
            // Carlos 03/12/26: los pedidos en que Amazon recauda el IVA llevan el texto fiscal delante de «FBA 406-…» en los
            // comentarios: lo que dice si es FBA es la referencia del canal (los comentarios, por Miravia y los de siempre)
            if (pedidoSeleccionado?.Pedido.fecha != null && !EsFba(pedidoSeleccionado))
            {
                FechaDesde = (DateTime)(ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.fecha;
                List<PedidoVentaModel.EnvioAgenciaDTO> listaEnlaces = await PedidoVentaService.CargarEnlacesSeguimiento(pedidoSeleccionado.Pedido.empresa, pedidoSeleccionado.PedidoNestoId);
                // NestoAPI#258 slice (a): guardamos el envío completo (con los identificadores por
                // canal que declara la agencia en el servidor), no solo el enlace.
                PedidoVentaModel.EnvioAgenciaDTO ultimoEnvio = listaEnlaces.Where(e => e.Estado >= Constantes.Agencias.ESTADO_TRAMITADO_ENVIO).OrderByDescending(e => e.Numero).FirstOrDefault(); // 22/09/26: por número, la Fecha es solo el día
                pedidoSeleccionado.UltimoEnvio = ultimoEnvio;
                pedidoSeleccionado.UltimoSeguimiento = ultimoEnvio?.EnlaceSeguimiento;
            }
            if (pedidoSeleccionado != null && !pedidoSeleccionado.Pedido.Lineas.Any())
            {
                try
                {
                    EstaOcupadoLineas = true;
                    pedidoSeleccionado.Pedido.Lineas = await CanalSeleccionado.GetLineas(pedidoSeleccionado);
                }
                catch (Exception ex)
                {
                    EstaOcupadoLineas = false;
                    DialogService.ShowError(ex.Message);
                }
                finally
                {
                    EstaOcupadoLineas = false;
                }
            }
            OnPropertyChanged(nameof(PedidoSeleccionadoDireccion));
            OnPropertyChanged(nameof(PedidoSeleccionadoDireccion2));
            OnPropertyChanged(nameof(PedidoSeleccionadoNombre));
            OnPropertyChanged(nameof(PedidoSeleccionadoTelefonoFijo));
            OnPropertyChanged(nameof(PedidoSeleccionadoTelefonoMovil));
            OnPropertyChanged(nameof(PedidoSeleccionadoPoblacion));
            OnPropertyChanged(nameof(PedidoSeleccionadoObservaciones));
            OnPropertyChanged(nameof(PedidoSeleccionadoUltimoSeguimiento));
            OnPropertyChanged(nameof(PedidoSeleccionadoLineas));
            OnPropertyChanged(nameof(PedidoSeleccionadoTotalLineas));
            OnPropertyChanged(nameof(PedidoSeleccionadoCliente));
            OnPropertyChanged(nameof(PedidoSeleccionadoContacto));            
            CrearPedidoCommand.NotifyCanExecuteChanged();
            CrearEtiquetaCommand.NotifyCanExecuteChanged();
            ConfirmarEnvioCommand.NotifyCanExecuteChanged();
            FacturarYSubirCommand.NotifyCanExecuteChanged();
        }

        #region "Propiedades Nesto"

        public ICanalExternoPedidos CanalSeleccionado
        {
            get { return _canalSeleccionado; }
            set {
                // Solo si cambia de verdad: re-asignar el mismo canal (re-binding del combo,
                // Loaded al volver de un pedido...) relanzaba la descarga completa del canal.
                if (SetProperty(ref _canalSeleccionado, value))
                {
                    CanalSeleccionadoHaCambiado?.Invoke(this, new EventArgs());
                }
            }
        }

        private ClienteDTO _clienteSeleccionado;
        public ClienteDTO ClienteSeleccionado { 
            get => _clienteSeleccionado; 
            set {
                _clienteSeleccionado = value;
                if (ListaPedidos == null || ListaPedidos.ElementoSeleccionado == null)
                {
                    return;
                }
                PedidoVentaDTO pedido = (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido;
                if (pedido.vendedor?.Trim() != _clienteSeleccionado.vendedor?.Trim())
                {
                    pedido.vendedor = _clienteSeleccionado.vendedor?.Trim();
                }
            }
        }

        private bool _estaOcupado;

        public bool EstaOcupado
        {
            get { return _estaOcupado; }
            set { SetProperty(ref _estaOcupado, value); }
        }
        private bool _estaOcupadoLineas;

        public bool EstaOcupadoLineas
        {
            get { return _estaOcupadoLineas; }
            set { SetProperty(ref _estaOcupadoLineas, value); }
        }

        public Dictionary<string, ICanalExternoPedidos> Factory
        {
            get => _factory;
            set => SetProperty(ref _factory, value);
        }

        private DateTime _fechaDesde = DateTime.Today.AddDays(-4);
        public DateTime FechaDesde
        {
            get { return _fechaDesde; }
            set { SetProperty(ref _fechaDesde, value); }
        }

        //private object _clienteCompleto;

        private int _numeroMaxPedidos = 100;
        public int NumeroMaxPedidos
        {
            get { return _numeroMaxPedidos; }
            set { SetProperty(ref _numeroMaxPedidos, value); }
        }

        public ColeccionFiltrable ListaPedidos
        {
            get { return _listaPedidos; }
            set { SetProperty(ref _listaPedidos, value); }
        }
        
        //public PedidoCanalExterno PedidoSeleccionado
        //{
        //    get { return _pedidoSeleccionado; }
        //    set {
        //        SetProperty(ref _pedidoSeleccionado, value);
                
        //    }
        //}


        // Todas estas propiedades se podrían evitar creando un wrapper de PedidoCanalExterno que implemente INotifyPropertyChanged
        public string PedidoSeleccionadoDireccion
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Direccion; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Direccion = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        /// <summary>NestoAPI#878: la Dirección 2 de la tienda online (address2 + company), editable antes de crear la etiqueta.</summary>
        public string PedidoSeleccionadoDireccion2
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Direccion2; }
            set
            {
                if (ListaPedidos.ElementoSeleccionado is PedidoCanalExterno pedido)
                {
                    pedido.Direccion2 = value;
                }
            }
        }
        public string PedidoSeleccionadoNombre
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Nombre; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Nombre = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string PedidoSeleccionadoTelefonoFijo
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.TelefonoFijo; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).TelefonoFijo = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string PedidoSeleccionadoTelefonoMovil
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.TelefonoMovil; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).TelefonoMovil = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string PedidoSeleccionadoPoblacion
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Poblacion; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Poblacion = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string PedidoSeleccionadoObservaciones
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Observaciones; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Observaciones = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string PedidoSeleccionadoUltimoSeguimiento
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.UltimoSeguimiento; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno) != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).UltimoSeguimiento = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public decimal PedidoSeleccionadoTotalLineas => PedidoSeleccionadoLineas?.Sum(l => l.Total) ?? 0;

        public ICollection<LineaPedidoVentaDTO> PedidoSeleccionadoLineas
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido.Lineas; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido != null)
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.Lineas = value;
                    CrearPedidoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public string PedidoSeleccionadoCliente
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido.cliente; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido != null && (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.cliente.Trim() != value.Trim())
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.cliente = value;
                }
            }
        }

        public string PedidoSeleccionadoContacto
        {
            get { return (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido.contacto; }
            set
            {
                if ((ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.Pedido != null && (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.contacto?.Trim() != value?.Trim())
                {
                    (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).Pedido.contacto = value;
                }
            }
        }

        private bool _selectorClientesPausado;
        public bool SelectorClientesPausado
        {
            get => _selectorClientesPausado;
            set => SetProperty(ref _selectorClientesPausado, value);
        }
        #endregion

        #region "Comandos"


        public ICommand CargarPedidosCommand { get; private set; }
        private async void OnCargarPedidos()
        {
            if (CanalSeleccionado == null)
            {
                CanalSeleccionado = Factory["Miravia"];
            }
            try
            {
                EstaOcupado = true;
                ListaPedidos.Lista = new ObservableCollection<IFiltrableItem>(await CanalSeleccionado.GetAllPedidosAsync(FechaDesde, NumeroMaxPedidos));
                ListaPedidos.ListaOriginal = ListaPedidos.Lista;
                CrearPedidoCommand.NotifyCanExecuteChanged();
                await CargarEstadosFacturasAsync(); // Nesto#434: pinta la columna Factura
            } catch (Exception ex)
            {
                EstaOcupado = false;
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
                CrearPedidoCommand.NotifyCanExecuteChanged();
            }

        }

        public RelayCommand<object> ConfirmarEnvioCommand { get; private set; }
        private bool CanConfirmarEnvio(object pedidoExternoObj)
        {
            PedidoCanalExterno pedidoExterno = ListaPedidos.ElementoSeleccionado as PedidoCanalExterno;
            return pedidoExterno != null && pedidoExterno.PedidoNestoId != 0 && !string.IsNullOrEmpty(PedidoSeleccionadoUltimoSeguimiento);
        }
        private async void OnConfirmarEnvioAsync(object pedidoExternoObj)
        {
            try
            {
                PedidoCanalExterno pedidoExterno = ListaPedidos.ElementoSeleccionado as PedidoCanalExterno;
                bool continuar = DialogService.ShowConfirmationAnswer("Confirmar envío", "¿Desea confirmar el envío?");
                if (!continuar)
                {
                    return;
                }

                EstaOcupado = true;
                string resultado = await CanalSeleccionado.ConfirmarPedido(pedidoExterno);
                EstaOcupado = false;
                DialogService.ShowNotification("Confirmar envío", resultado);
            }
            catch (Exception ex)
            {
                // 22/09/26: el fallo se quedaba en el diálogo y no llegaba a ELMAH (primer día de CTT).
                _ = Contenedor.Actual?.Resolver<Nesto.Infrastructure.Contracts.IServicioRegistroErrores>()
                    ?.RegistrarErrorAsync(ex, $"CanalesExternos.ConfirmarEnvio canal={CanalSeleccionado?.GetType().Name} pedido={(ListaPedidos.ElementoSeleccionado as PedidoCanalExterno)?.PedidoNestoId}");
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }


        /// <summary>
        /// NestoAPI#878: la calle del pedido (que el usuario puede haber corregido en pantalla) con la Dirección 2 de la tienda online,
        /// por la regla del envío de la API (dirección si cabe en 80; si no, delante de las observaciones).
        /// </summary>
        internal static DireccionEnvioCompuesta DireccionEnvioEtiqueta(PedidoCanalExterno pedido)
            => DireccionEnvioPedidoExterno.Componer(pedido.Direccion, pedido.Direccion2, pedido.Observaciones);

        public RelayCommand<PedidoCanalExterno> CrearEtiquetaCommand { get; private set; }
        private bool CanCrearEtiqueta(PedidoCanalExterno pedido)
        {
            return pedido != null && pedido.PedidoNestoId != 0;
        }
        private async void OnCrearEtiquetaAsync(PedidoCanalExterno pedido)
        {
            try
            {
                EstaOcupado = true;

                DireccionEnvioCompuesta direccionEnvio = DireccionEnvioEtiqueta(pedido);
                EnvioAgenciaWrapper etiqueta = new EnvioAgenciaWrapper
                {
                    Pedido = pedido.PedidoNestoId,
                    Nombre = pedido.Nombre,
                    Direccion = direccionEnvio.Direccion,
                    Poblacion = pedido.Poblacion,
                    Provincia = pedido.Provincia,
                    CodPostal = pedido.CodigoPostal,
                    Email = pedido.CorreoElectronico,
                    Telefono = pedido.TelefonoFijo,
                    Movil = pedido.TelefonoMovil,
                    PaisISO = pedido.PaisISO, 
                    Observaciones = direccionEnvio.Observaciones
                };
                
                if (pedido.Pedido.formaPago == Constantes.FormasPago.EFECTIVO)
                {
                    etiqueta.Reembolso = pedido.Pedido.Total;
                }

                // Fallo 20/08/26: aquí se mostraba "Etiqueta creada" INCONDICIONALMENTE — si el
                // guardado fallaba (p. ej. el POST del A2 rechazado por el servidor), el usuario
                // veía el éxito y la etiqueta no existía. Además el async void no tenía catch:
                // una excepción del flujo (p. ej. "Agencia no contemplada") tumbaba el proceso.
                bool etiquetaCreada = AgenciasViewModel.CrearEtiquetaPendiente(etiqueta, Configuracion, DialogService);

                EstaOcupado = false;
                if (etiquetaCreada)
                {
                    DialogService.ShowNotification("Crear Etiqueta", direccionEnvio.Aviso == null
                        ? "Etiqueta creada"
                        : "Etiqueta creada. " + direccionEnvio.Aviso);
                }
                else
                {
                    DialogService.ShowError("La etiqueta NO se ha creado. Revise el error mostrado y, si persiste, créela desde la pantalla de Agencias.");
                }
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"La etiqueta NO se ha creado: {ex.Message}");
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public RelayCommand<PedidoCanalExterno> CrearPedidoCommand { get; private set; }
        private bool CanCrearPedido(PedidoCanalExterno pedidoExterno)
        {
            return pedidoExterno != null && 
                (!string.IsNullOrEmpty(pedidoExterno.Nombre) && !string.IsNullOrEmpty(pedidoExterno.Direccion) && 
                (!string.IsNullOrWhiteSpace(pedidoExterno.TelefonoFijo) || !string.IsNullOrWhiteSpace(pedidoExterno.TelefonoMovil)) || 
                pedidoExterno.PedidoCanalId.StartsWith("FBA"));
        }
        /// <summary>
        /// Miravia pone <c>PedidoNestoId = 1</c> a fuego en todos sus pedidos (CanalExternoPedidosMiravia, «BORRAR ESTA LÍNEA CUANDO PASEMOS A
        /// PRODUCCIÓN»): es un marcador, no un pedido de Nesto, y no cuenta como «ya está en Nesto».
        /// </summary>
        internal const int MARCADOR_MIRAVIA = 1;

        /// <summary>
        /// Novedad 1673: el mensaje si el pedido del canal ya está en Nesto (PedidoNestoId relleno al cargar la lista: PrestaShop por la
        /// referencia, Amazon por el SellerOrderId); null si se puede crear.
        /// </summary>
        internal static string MotivoYaEstaEnNesto(PedidoCanalExterno pedidoExterno)
        {
            if (pedidoExterno == null || pedidoExterno.PedidoNestoId == 0 || pedidoExterno.PedidoNestoId == MARCADOR_MIRAVIA)
            {
                return null;
            }
            return $"El pedido {pedidoExterno.PedidoCanalId} ya está en Nesto: es el pedido {pedidoExterno.PedidoNestoId}. No se crea otra vez. " +
                "Si aquel pedido está mal, corríjalo o bórrelo y vuelva a cargar la lista.";
        }

        /// <summary>Carlos 30/12/26: si el cliente ya tiene hoy un envío etiquetado, se dice con el resultado del pedido (no pregunta nada). Vacío si no.</summary>
        internal static string TextoEnvioTramitadoHoy(PedidoVentaDTO pedido)
        {
            string mensaje = AvisoPedidoModel.DelAlta(pedido).FirstOrDefault(a => a?.Tipo == AvisoPedidoModel.TIPO_ENVIO_TRAMITADO_HOY)?.Mensaje;
            return string.IsNullOrWhiteSpace(mensaje) ? string.Empty : "\n\n" + mensaje;
        }

        private async void OnCrearPedidoAsync(PedidoCanalExterno pedidoExterno)
        {
            try
            {
                EstaOcupado = true;
                // Novedad 1673 (Carlos 21/12/26): un pedido que ya está en Nesto no se crea otra vez (la API también lo corta con un 409).
                // Si aquel pedido se borró, sí: se comprueba que siga existiendo (en Amazon el número viene del SellerOrderId, que no se
                // entera de que se borró; en PrestaShop puede haberse borrado después de cargar la lista).
                string yaEnNesto = MotivoYaEstaEnNesto(pedidoExterno);
                if (yaEnNesto != null &&
                    await PedidoVentaService.cargarPedidoSiExiste(pedidoExterno.Pedido?.empresa, pedidoExterno.PedidoNestoId) != null)
                {
                    DialogService.ShowError(yaEnNesto);
                    return;
                }
                PedidoVentaDTO pedido = pedidoExterno.Pedido;
                // Novedades 548: sin líneas (p. ej. todas anuladas por el cliente en Amazon) no se crea
                if (pedido.Lineas == null || !pedido.Lineas.Any())
                {
                    DialogService.ShowError($"El pedido {pedidoExterno.PedidoCanalId} no tiene ninguna línea: no se crea.");
                    return;
                }
                // Nesto#378: usar el servicio (lleva el token JWT) en vez del método estático
                // legacy de PedidoVentaViewModel, que llamaba a la API sin autenticar.
                int numeroPedido = await PedidoVentaService.CrearPedido(pedido);
                EstaOcupado = false;
                string resultado = $"Pedido {numeroPedido} creado correctamente";
                (ListaPedidos.ElementoSeleccionado as PedidoCanalExterno).PedidoNestoId = numeroPedido;
                if (await CanalSeleccionado.EjecutarTrasCrearPedido(ListaPedidos.ElementoSeleccionado as PedidoCanalExterno))
                {
                    resultado += "\nCompletado el proceso";
                }
                resultado += TextoEnvioTramitadoHoy(pedido);
                CrearEtiquetaCommand.NotifyCanExecuteChanged();
                FacturarYSubirCommand.NotifyCanExecuteChanged();
                FacturarYSubirPendientesCommand.NotifyCanExecuteChanged();
                DialogService.ShowNotification("Crear Pedido", resultado);
            } catch(Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // Nesto#434: facturar el pedido de Nesto (si no lo está) y subir la factura PDF a Amazon.
        // Todo el trabajo lo hace NestoAPI (#366); aquí solo se llama y se pinta el resultado.
        private bool EsCanalAmazon => CanalSeleccionado is CanalExternoPedidosAmazon;

        public RelayCommand<PedidoCanalExterno> FacturarYSubirCommand { get; private set; }
        private bool CanFacturarYSubir(PedidoCanalExterno pedidoExterno)
        {
            return EsCanalAmazon && pedidoExterno != null && pedidoExterno.PedidoNestoId != 0;
        }
        private async void OnFacturarYSubirAsync(PedidoCanalExterno pedidoExterno)
        {
            string accion = pedidoExterno.FacturaSubida
                ? $"¿Volver a subir la factura del pedido {pedidoExterno.PedidoNestoId} a Amazon (reemplaza la anterior)?"
                : $"¿Facturar el pedido {pedidoExterno.PedidoNestoId} (si no lo está) y subir la factura a Amazon?";
            if (!DialogService.ShowConfirmationAnswer("Subir factura a Amazon", accion))
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                string resultado = await FacturarYSubirPedidoAsync(pedidoExterno);
                DialogService.ShowNotification("Subir factura a Amazon", resultado);
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
                FacturarYSubirPendientesCommand.NotifyCanExecuteChanged();
            }
        }

        public RelayCommand FacturarYSubirPendientesCommand { get; private set; }
        private bool CanFacturarYSubirPendientes()
        {
            return EsCanalAmazon && PedidosConFacturaPendiente().Any();
        }
        private async void OnFacturarYSubirPendientesAsync()
        {
            List<PedidoCanalExterno> pendientes = PedidosConFacturaPendiente().ToList();
            if (!DialogService.ShowConfirmationAnswer("Subir facturas a Amazon",
                $"Se van a facturar (si no lo están) y subir a Amazon las facturas de {pendientes.Count} pedidos. ¿Continuar?"))
            {
                return;
            }
            StringBuilder resumen = new();
            try
            {
                EstaOcupado = true;
                for (int i = 0; i < pendientes.Count; i++)
                {
                    try
                    {
                        resumen.AppendLine(await FacturarYSubirPedidoAsync(pendientes[i]));
                    }
                    catch (Exception ex)
                    {
                        resumen.AppendLine($"Pedido {pendientes[i].PedidoNestoId}: ERROR - {ex.Message}");
                    }
                    if (i < pendientes.Count - 1)
                    {
                        await Task.Delay(3100); // rate limit de Amazon: 1 subida cada 3 s
                    }
                }
            }
            finally
            {
                EstaOcupado = false;
                FacturarYSubirPendientesCommand.NotifyCanExecuteChanged();
            }
            DialogService.ShowNotification("Subir facturas a Amazon", resumen.ToString());
        }

        private IEnumerable<PedidoCanalExterno> PedidosConFacturaPendiente()
        {
            // Las OMITIDA son pedidos de clientes de factura simplificada (Amazon/tienda/público
            // final): el servidor no las sube, así que el lote no las intenta.
            return (ListaPedidos?.Lista ?? new ObservableCollection<IFiltrableItem>())
                .OfType<PedidoCanalExterno>()
                .Where(p => p.PedidoNestoId != 0 && !p.FacturaSubida && p.EstadoFacturaAmazon != "OMITIDA");
        }

        private async Task<string> FacturarYSubirPedidoAsync(PedidoCanalExterno pedidoExterno)
        {
            SubirFacturaAmazonResponse respuesta = await _facturasAmazonService.FacturarYSubirAsync(
                pedidoExterno.Pedido.empresa, pedidoExterno.PedidoNestoId);
            pedidoExterno.NumeroFactura = respuesta.NumeroFactura;
            pedidoExterno.EstadoFacturaAmazon = respuesta.Estado;
            string resultado = $"Pedido {respuesta.Pedido}: factura {respuesta.NumeroFactura} subida a Amazon ({respuesta.MarketplaceId})";
            if (respuesta.Avisos != null && respuesta.Avisos.Any())
            {
                resultado += "\n  " + string.Join("\n  ", respuesta.Avisos);
            }
            return resultado;
        }

        // Al recargar la lista se pregunta a la API qué pedidos tienen ya factura subida, para
        // pintar la columna Factura y que el lote solo coja los pendientes. Si falla, no rompe
        // la carga (el estado se queda vacío).
        private async Task CargarEstadosFacturasAsync()
        {
            if (!EsCanalAmazon)
            {
                return;
            }
            List<PedidoCanalExterno> conPedido = (ListaPedidos?.Lista ?? new ObservableCollection<IFiltrableItem>())
                .OfType<PedidoCanalExterno>()
                .Where(p => p.PedidoNestoId != 0)
                .ToList();
            if (!conPedido.Any())
            {
                return;
            }
            try
            {
                string empresa = conPedido.First().Pedido?.empresa ?? Constantes.Empresas.EMPRESA_DEFECTO;
                Dictionary<int, FacturaSubidaAmazon> subidas = await _facturasAmazonService
                    .ConsultarSubidasAsync(empresa, conPedido.Select(p => p.PedidoNestoId));
                foreach (PedidoCanalExterno pedido in conPedido)
                {
                    if (subidas.TryGetValue(pedido.PedidoNestoId, out FacturaSubidaAmazon subida))
                    {
                        pedido.NumeroFactura = subida.NumeroFactura;
                        pedido.EstadoFacturaAmazon = subida.Estado;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine("[AmazonDiag] No se pudo cargar el estado de facturas subidas: " + ex.Message);
            }
            FacturarYSubirPendientesCommand.NotifyCanExecuteChanged();
        }

        // Nesto#374: abrir el pedido de Nesto asignado (doble clic en la fila de la lista).
        public RelayCommand<PedidoCanalExterno> AbrirPedidoNestoCommand { get; private set; }
        private bool CanAbrirPedidoNesto(PedidoCanalExterno pedidoExterno)
        {
            return pedidoExterno != null && pedidoExterno.PedidoNestoId != 0 && pedidoExterno.Pedido != null;
        }
        private void OnAbrirPedidoNesto(PedidoCanalExterno pedidoExterno)
        {
            _abridorPedidos.Abrir(pedidoExterno.Pedido.empresa, pedidoExterno.PedidoNestoId);
        }

        #endregion

        private void CrearComandos()
        {
            CanalSeleccionadoHaCambiado += OnCanalSeleccionadoHaCambiadoAsync;

            CargarPedidosCommand = new RelayCommand(OnCargarPedidos);
            CrearEtiquetaCommand = new RelayCommand<PedidoCanalExterno>(OnCrearEtiquetaAsync, CanCrearEtiqueta);
            CrearPedidoCommand = new RelayCommand<PedidoCanalExterno>(OnCrearPedidoAsync, CanCrearPedido);
            ConfirmarEnvioCommand = new RelayCommand<object>(OnConfirmarEnvioAsync, CanConfirmarEnvio);
            AbrirPedidoNestoCommand = new RelayCommand<PedidoCanalExterno>(OnAbrirPedidoNesto, CanAbrirPedidoNesto);
            FacturarYSubirCommand = new RelayCommand<PedidoCanalExterno>(OnFacturarYSubirAsync, CanFacturarYSubir);
            FacturarYSubirPendientesCommand = new RelayCommand(OnFacturarYSubirPendientesAsync, CanFacturarYSubirPendientes);
        }
        
        async void OnCanalSeleccionadoHaCambiadoAsync(object sender, EventArgs e)
        {
            try
            {
                EstaOcupado = true;
                ListaPedidos.Lista = new ObservableCollection<IFiltrableItem>(await CanalSeleccionado.GetAllPedidosAsync(FechaDesde, NumeroMaxPedidos));
                ListaPedidos.ListaOriginal = ListaPedidos.Lista;
                CrearPedidoCommand.NotifyCanExecuteChanged();
                await CargarEstadosFacturasAsync(); // Nesto#434: pinta la columna Factura
            } catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }
    }
}

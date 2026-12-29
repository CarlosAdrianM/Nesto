using Azure.Identity;
using Microsoft.Graph;
using Nesto.Informes;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra.Events;
using Nesto.Modulos.PedidoCompra.Models;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    public class DetallePedidoCompraViewModel : ObservableObject, IReceptorNavegacionPestanaNueva
    {
        public IPedidoCompraService Servicio { get; }
        public IServicioDialogos DialogService { get; }
        public IServicioNavegacion Navegacion { get; }
        public IConfiguracion Configuracion { get; }
        private IMessenger Messenger { get; }

        private readonly Nesto.Infrastructure.Services.InformesService _servicioInformes;

        public DetallePedidoCompraViewModel(IPedidoCompraService servicio, IServicioDialogos dialogService, IServicioNavegacion navegacion, InteractiveBrowserCredential interactiveBrowserCredential, IConfiguracion configuracion, IMessenger messenger, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null, IServicioDocumentosProveedor servicioDocumentos = null)
        {
            Servicio = servicio;
            DialogService = dialogService;
            Navegacion = navegacion;
            InteractiveBrowserCredential = interactiveBrowserCredential;
            Configuracion = configuracion;
            Messenger = messenger;
            _servicioInformes = new Nesto.Infrastructure.Services.InformesService(configuracion, servicioAutenticacion, clienteApiFactory); // Nesto#639: sin ella (tests), a mano

            AmpliarHastaStockMaximoCommand = new RelayCommand(OnAmpliarHastaStockMaximo);
            CargarPedidoCommand = new RelayCommand<PedidoCompraLookup>(OnCargarPedido);
            // RelayCommand<T> del Toolkit lanza ArgumentException en CanExecute si el parámetro no es T ni null,
            // y el DataGrid manda CollectionView.NewItemPlaceholder (MS.Internal.NamedObject) cuando la fila
            // seleccionada es la de "nueva línea" (ELMAH 17/09/26, Manuel). Con object y un "as" se ignora.
            CargarProductoCommand = new RelayCommand<object>(p => OnCargarProducto(p as LineaPedidoCompraWrapper));
            EnviarPedidoCommand = new RelayCommand<PedidoCompraWrapper>(OnEnviarPedido, CanEnviarPedido);
            GuardarPedidoCommand = new RelayCommand(OnGuardarPedido, CanGuardarPedido);
            ImprimirPedidoCommand = new RelayCommand<PedidoCompraWrapper>(OnImprimirPedido); 
            InsertarLineaCommand = new RelayCommand(OnInsertarLinea);
            PedidoAmpliarCommand = new RelayCommand<string>(OnPedidoAmpliar, CanPedidoAmpliar);
            CrearAlbaranCommand = new RelayCommand(OnCrearAlbaran, CanCrearAlbaran);
            CrearFacturaCommand = new RelayCommand(OnCrearFactura, CanCrearFactura);
            OcultarCambiosNoGuardadosCommand = new RelayCommand(() => CambiosNoGuardados = null);
            // Carlos 10/12/26: sección «Adjuntos» (documentos de proveedor); sin el servicio (tests viejos), oculta
            Documentos = new DocumentosPedidoCompraViewModel(servicioDocumentos, dialogService);
            Imputacion = new ImputacionLineasCompraViewModel(servicio, dialogService);
            // Carlos 11/12/26: el permiso de «Crear albarán» se pregunta una vez (el servicio guarda la respuesta para la sesión)
            _ = CargarPermisoCrearAlbaran();
            _ = CargarPermisoCrearFactura();
        }

        private bool _puedeCrearFactura = true;
        /// <summary>
        /// Nesto#665: el botón «Crear factura» solo se ve si la API dice que quien usa Nesto puede crearla (los mismos que el albarán).
        /// Mientras no se sabe, o si no se puede saber, se ve: la API dirá 403 si no tiene permiso.
        /// </summary>
        public bool PuedeCrearFactura
        {
            get => _puedeCrearFactura;
            private set
            {
                if (SetProperty(ref _puedeCrearFactura, value))
                {
                    CrearFacturaCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Lee el permiso de crear la factura (nunca lanza; si no se sabe, el botón se ve).</summary>
        internal async Task CargarPermisoCrearFactura()
        {
            if (Servicio == null)
            {
                return;
            }
            try
            {
                bool? puede = await Servicio.PuedeCrearFactura();
                PuedeCrearFactura = puede != false;
            }
            catch (Exception)
            {
                PuedeCrearFactura = true;
            }
        }

        private bool _puedeCrearAlbaran = true;
        /// <summary>
        /// Carlos 11/12/26: el botón «Crear albarán» solo se ve si la API dice que quien usa Nesto puede crearlo (Compras, Administración,
        /// Dirección e Informática). Mientras no se sabe, o si no se puede saber (fallo o API anterior sin el GET), se ve como antes.
        /// </summary>
        public bool PuedeCrearAlbaran
        {
            get => _puedeCrearAlbaran;
            private set
            {
                if (SetProperty(ref _puedeCrearAlbaran, value))
                {
                    CrearAlbaranCommand?.NotifyCanExecuteChanged();
                    CrearFacturaCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Lee el permiso de crear el albarán (nunca lanza; si no se sabe, el botón se ve).</summary>
        internal async Task CargarPermisoCrearAlbaran()
        {
            if (Servicio == null)
            {
                return;
            }
            try
            {
                bool? puede = await Servicio.PuedeCrearAlbaran();
                PuedeCrearAlbaran = puede != false;
            }
            catch (Exception)
            {
                PuedeCrearAlbaran = true;
            }
        }

        /// <summary>Sección «Adjuntos» del pedido: solo visible si la API deja ver algún ámbito.</summary>
        public DocumentosPedidoCompraViewModel Documentos { get; }

        /// <summary>Nesto#663: la imputación (delegación, forma de venta, departamento y centro de coste) de la línea de cuenta elegida.</summary>
        public ImputacionLineasCompraViewModel Imputacion { get; }

        /// <summary>Carga los adjuntos del pedido que se enseña (nunca lanza; mismo pedido, no vuelve a preguntar).</summary>
        internal Task CargarDocumentos() => Documentos.Cargar(Pedido?.Model?.Empresa, Pedido?.Id ?? 0);

        bool ampliadoHastaStockMaximo;

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            set => SetProperty(ref _estaOcupado, value);
        }

        public InteractiveBrowserCredential InteractiveBrowserCredential { get; }

        private LineaPedidoCompraWrapper _lineaMaximaCantidad;
        public LineaPedidoCompraWrapper LineaMaximaCantidad
        {
            get => _lineaMaximaCantidad;
            set => SetProperty(ref _lineaMaximaCantidad, value);
        }

        private LineaPedidoCompraWrapper _lineaSeleccionada;
        public LineaPedidoCompraWrapper LineaSeleccionada
        {
            get => _lineaSeleccionada;
            set
            {
                if (SetProperty(ref _lineaSeleccionada, value))
                {
                    Imputacion.Linea = value;
                }
            }
        }

        private bool _mostrarLineasCantidadCero;
        public bool MostrarLineasCantidadCero
        {
            get => _mostrarLineasCantidadCero;
            set => SetProperty(ref _mostrarLineasCantidadCero, value);
        }
        
        private PedidoCompraWrapper _pedido;
        public PedidoCompraWrapper Pedido {
            get => _pedido;
            set {
                DejarDeVigilarCambios(_pedido);
                // Nesto#663: antes de avisar a la rejilla, que al recibir las líneas nuevas ya elige una
                LineaSeleccionada = null;
                Imputacion.EstablecerPedido(value);
                SetProperty(ref _pedido, value);
                _huellaGuardada = TextosAlbaranCompra.HuellaLineas(value?.Model?.Lineas);
                _huellaCabeceraGuardada = TextosGuardarPedidoCompra.HuellaCabecera(value?.Model);
                // Nesto#662: cómo estaba al cargarlo, para decir lo que se había cambiado si al guardar resulta que otro lo cambió
                _pedidoCargado = value?.Model != null && value.Id != 0 ? TextosGuardarPedidoCompra.Copia(value.Model) : null;
                VigilarCambios(value);
                ((IRelayCommand<PedidoCompraWrapper>)EnviarPedidoCommand).NotifyCanExecuteChanged();
                ((IRelayCommand)GuardarPedidoCommand).NotifyCanExecuteChanged();
                CrearAlbaranCommand?.NotifyCanExecuteChanged();
                CrearFacturaCommand?.NotifyCanExecuteChanged();
                _ = CargarDocumentos();
            }
        }

        /// <summary>Las líneas tal como se cargaron o se guardaron (para saber si hay cambios sin guardar).</summary>
        private string _huellaGuardada;

        /// <summary>
        /// Carlos 11/12/26: ¿las líneas han cambiado desde que se cargó o se guardó el pedido? El albarán sale de lo guardado en el
        /// servidor, así que con cambios sin guardar no se ofrece crearlo. Un pedido sin guardar (Id 0) siempre los tiene.
        /// </summary>
        public bool HayCambiosPendientes =>
            Pedido?.Model == null || Pedido.Id == 0 || TextosAlbaranCompra.HuellaLineas(Pedido.Model.Lineas) != _huellaGuardada
            || TextosGuardarPedidoCompra.HuellaCabecera(Pedido.Model) != _huellaCabeceraGuardada;

        /// <summary>Nesto#662: la cabecera tal como se cargó o se guardó.</summary>
        private string _huellaCabeceraGuardada;
        /// <summary>Nesto#662: copia del pedido tal como se cargó (para el resumen de lo cambiado tras un 409).</summary>
        private PedidoCompraDTO _pedidoCargado;

        private string _cambiosNoGuardados;
        /// <summary>
        /// Nesto#662: al recargar tras el 409 «ha cambiado», lo que el usuario había cambiado (cabecera y líneas), para que pueda repetirlo.
        /// Se ve encima de la rejilla hasta que lo oculta o carga otro pedido.
        /// </summary>
        public string CambiosNoGuardados
        {
            get => _cambiosNoGuardados;
            set
            {
                if (SetProperty(ref _cambiosNoGuardados, value))
                {
                    OnPropertyChanged(nameof(HayCambiosNoGuardados));
                }
            }
        }
        public bool HayCambiosNoGuardados => !string.IsNullOrWhiteSpace(CambiosNoGuardados);
        public ICommand OcultarCambiosNoGuardadosCommand { get; }

        /// <summary>Refresca los botones que dependen de si hay cambios sin guardar.</summary>
        private void AvisarCambios()
        {
            ((IRelayCommand)GuardarPedidoCommand)?.NotifyCanExecuteChanged();
            CrearAlbaranCommand?.NotifyCanExecuteChanged();
            CrearFacturaCommand?.NotifyCanExecuteChanged();
        }

        private void VigilarCambios(PedidoCompraWrapper pedido)
        {
            if (pedido?.Lineas == null)
            {
                return;
            }
            pedido.Lineas.CollectionChanged += LineasCollectionChanged;
            pedido.PropertyChanged += PedidoPropertyChanged;
            foreach (LineaPedidoCompraWrapper linea in pedido.Lineas)
            {
                if (linea != null)
                {
                    linea.PropertyChanged += LineaPropertyChanged;
                }
            }
        }

        private void DejarDeVigilarCambios(PedidoCompraWrapper pedido)
        {
            if (pedido?.Lineas == null)
            {
                return;
            }
            pedido.Lineas.CollectionChanged -= LineasCollectionChanged;
            pedido.PropertyChanged -= PedidoPropertyChanged;
            foreach (LineaPedidoCompraWrapper linea in pedido.Lineas)
            {
                if (linea != null)
                {
                    linea.PropertyChanged -= LineaPropertyChanged;
                }
            }
        }

        private void LineasCollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (LineaPedidoCompraWrapper linea in e.OldItems.OfType<LineaPedidoCompraWrapper>())
                {
                    linea.PropertyChanged -= LineaPropertyChanged;
                }
            }
            if (e.NewItems != null)
            {
                foreach (LineaPedidoCompraWrapper linea in e.NewItems.OfType<LineaPedidoCompraWrapper>())
                {
                    linea.PropertyChanged += LineaPropertyChanged;
                }
            }
            AvisarCambios();
        }

        private void LineaPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) => AvisarCambios();

        private void PedidoPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) => AvisarCambios();

        /// <summary>
        /// Carlos 11/12/26 (pedido 221022 de Santiago): «Crear albarán», SOLO el albarán de un pedido de compra ya guardado, sin factura
        /// (POST api/PedidosCompra/{empresa}/{pedido}/Albaran). Primero el ensayo con su resumen (lo que entra con cantidades e importes,
        /// lo que no y por qué, los avisos de stock de las devoluciones y el total); si puede crearse, confirmación y el real con el mismo
        /// cuerpo; al terminar, el número de albarán y el pedido recargado. Van todas las líneas pendientes: la rejilla no trabaja con
        /// selección múltiple (siempre tiene una fila seleccionada) y no se sabría si la selección es intencionada.
        /// </summary>
        public RelayCommand CrearAlbaranCommand { get; private set; }
        private bool CanCrearAlbaran() => PuedeCrearAlbaran && !EstaOcupado && Pedido?.Model != null && Pedido.Id != 0 && !HayCambiosPendientes;
        private async void OnCrearAlbaran() => await CrearAlbaranAsync();

        internal async Task CrearAlbaranAsync()
        {
            if (Pedido?.Model == null || Pedido.Id == 0)
            {
                return;
            }
            if (HayCambiosPendientes)
            {
                DialogService.ShowError(TextosAlbaranCompra.CAMBIOS_PENDIENTES);
                return;
            }
            string empresa = Pedido.Model.Empresa;
            int numeroPedido = Pedido.Id;

            ResultadoAlbaranCompra ensayo = await LlamarCrearAlbaran(empresa, numeroPedido, ensayo: true);
            if (ensayo == null)
            {
                return;
            }
            if (!ensayo.PuedeCrearse)
            {
                DialogService.ShowError($"No se puede crear el albarán del pedido {numeroPedido}.\n\n{TextosAlbaranCompra.Resumen(ensayo)}");
                return;
            }
            if (!DialogService.ShowConfirmationAnswer(TextosAlbaranCompra.TITULO, TextosAlbaranCompra.Confirmacion(numeroPedido, ensayo)))
            {
                return;
            }

            ResultadoAlbaranCompra creado = await LlamarCrearAlbaran(empresa, numeroPedido, ensayo: false);
            if (creado == null)
            {
                return;
            }
            DialogService.ShowNotification(TextosAlbaranCompra.TITULO, !string.IsNullOrWhiteSpace(creado.Mensaje)
                ? creado.Mensaje.Trim()
                : $"Creado el albarán {creado.Albaran} del pedido de compra {numeroPedido}.");
            try
            {
                EstaOcupado = true;
                PedidoCompraDTO recargado = await Servicio.CargarPedido(empresa, numeroPedido);
                ReglaImputacionCompra.ConservarGuardada(Pedido.Model, recargado, acabaDeGuardarse: false);
                Pedido = new PedidoCompraWrapper(recargado, Servicio);
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"El albarán se ha creado, pero no se ha podido recargar el pedido: {ex.Message}");
            }
            finally
            {
                EstaOcupado = false;
                CrearAlbaranCommand.NotifyCanExecuteChanged();
                CrearFacturaCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>Una llamada a la API (ensayo o real) con el aviso de error; null si ha fallado.</summary>
        private async Task<ResultadoAlbaranCompra> LlamarCrearAlbaran(string empresa, int numeroPedido, bool ensayo)
        {
            try
            {
                EstaOcupado = true;
                CrearAlbaranCommand.NotifyCanExecuteChanged();
                CrearFacturaCommand.NotifyCanExecuteChanged();
                return await Servicio.CrearAlbaran(empresa, numeroPedido, new PeticionAlbaranCompra { Ensayo = ensayo });
            }
            catch (AlbaranCompraApiException ex)
            {
                DialogService.ShowError(TextosAlbaranCompra.Error(ex));
                return null;
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"No se ha podido crear el albarán del pedido {numeroPedido}: {ex.Message}");
                return null;
            }
            finally
            {
                EstaOcupado = false;
                CrearAlbaranCommand.NotifyCanExecuteChanged();
                CrearFacturaCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>
        /// Nesto#665: «Crear factura» de un pedido de compra que ya tiene albarán (POST api/PedidosCompra/{empresa}/{pedido}/Factura). Pide el
        /// número y la fecha de la factura del proveedor, enseña el ensayo (bases, IVA, total, vencimientos y avisos); si las compras de esa
        /// fecha están cerradas, ofrece la que propone la API; solo contabiliza al confirmar y al acabar dice la factura y el asiento.
        /// </summary>
        public RelayCommand CrearFacturaCommand { get; private set; }
        private bool CanCrearFactura() => PuedeCrearFactura && !EstaOcupado && Pedido?.Model != null && Pedido.Id != 0 && !HayCambiosPendientes;
        private async void OnCrearFactura() => await CrearFacturaAsync();

        internal async Task CrearFacturaAsync()
        {
            if (Pedido?.Model == null || Pedido.Id == 0)
            {
                return;
            }
            if (HayCambiosPendientes)
            {
                DialogService.ShowError(TextosFacturaCompra.CAMBIOS_PENDIENTES);
                return;
            }
            string empresa = Pedido.Model.Empresa;
            int numeroPedido = Pedido.Id;

            string numero = DialogService.GetText(TextosFacturaCompra.TITULO, TextosFacturaCompra.PIDE_NUMERO, Pedido.Model.FacturaProveedor?.Trim() ?? string.Empty)?.Trim();
            if (string.IsNullOrWhiteSpace(numero))
            {
                return;
            }
            DateTime? fecha = DialogService.GetDate(TextosFacturaCompra.TITULO, TextosFacturaCompra.PIDE_FECHA, DateTime.Today);
            if (fecha == null)
            {
                return;
            }
            var peticion = new PeticionFacturaCompra { Ensayo = true, NumeroFactura = numero, Fecha = fecha.Value.Date };

            ResultadoFacturaCompra ensayo = await LlamarCrearFactura(empresa, numeroPedido, peticion);
            if (ensayo == null)
            {
                return;
            }
            DateTime? propuesta = ensayo.FechaPropuestaPorCierre;
            if (propuesta.HasValue && propuesta.Value.Date != peticion.Fecha)
            {
                if (!DialogService.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, TextosFacturaCompra.PreguntaFechaPropuesta(peticion.Fecha.Value, propuesta.Value)))
                {
                    return;
                }
                peticion.Fecha = propuesta.Value.Date;
                ensayo = await LlamarCrearFactura(empresa, numeroPedido, peticion);
                if (ensayo == null)
                {
                    return;
                }
            }
            if (!ensayo.PuedeCrearse)
            {
                DialogService.ShowError($"No se puede crear la factura del pedido {numeroPedido}.\n\n{TextosFacturaCompra.Resumen(ensayo)}");
                return;
            }
            if (!DialogService.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, TextosFacturaCompra.Confirmacion(numeroPedido, ensayo), porDefectoNo: true))
            {
                return;
            }

            peticion.Ensayo = false;
            ResultadoFacturaCompra creada = await LlamarCrearFactura(empresa, numeroPedido, peticion);
            if (creada == null)
            {
                return;
            }
            DialogService.ShowNotification(TextosFacturaCompra.TITULO, TextosFacturaCompra.Creada(numeroPedido, creada));
            try
            {
                EstaOcupado = true;
                PedidoCompraDTO recargado = await Servicio.CargarPedido(empresa, numeroPedido);
                ReglaImputacionCompra.ConservarGuardada(Pedido.Model, recargado, acabaDeGuardarse: false);
                Pedido = new PedidoCompraWrapper(recargado, Servicio);
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"La factura se ha creado, pero no se ha podido recargar el pedido: {ex.Message}");
            }
            finally
            {
                EstaOcupado = false;
                CrearFacturaCommand.NotifyCanExecuteChanged();
                CrearAlbaranCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>Una llamada a la API (ensayo o real) con el aviso de error; null si ha fallado.</summary>
        private async Task<ResultadoFacturaCompra> LlamarCrearFactura(string empresa, int numeroPedido, PeticionFacturaCompra peticion)
        {
            try
            {
                EstaOcupado = true;
                CrearFacturaCommand.NotifyCanExecuteChanged();
                // Copia: el ensayo y el real se mandan con el mismo cuerpo salvo Ensayo
                return await Servicio.CrearFactura(empresa, numeroPedido, new PeticionFacturaCompra
                {
                    Ensayo = peticion.Ensayo,
                    NumeroFactura = peticion.NumeroFactura,
                    Fecha = peticion.Fecha,
                    TotalEsperado = peticion.TotalEsperado
                });
            }
            catch (FacturaCompraApiException ex)
            {
                string texto = ex.Message;
                if (ex.Codigo == FacturaCompraApiException.CODIGO_FECHA && ex.FechaPropuesta.HasValue)
                {
                    texto += $"\n\nPruebe con el {ex.FechaPropuesta.Value:dd/MM/yy}.";
                }
                DialogService.ShowError(texto);
                return null;
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"No se ha podido crear la factura del pedido {numeroPedido}: {ex.Message}");
                return null;
            }
            finally
            {
                EstaOcupado = false;
                CrearFacturaCommand.NotifyCanExecuteChanged();
            }
        }

        public ICommand AmpliarHastaStockMaximoCommand { get; private set; }
        private async void OnAmpliarHastaStockMaximo()
        {
            try
            {
                EstaOcupado = true;
                var pedidoAmpliado = await Servicio.AmpliarHastaStockMaximo(Pedido.Model);
                Pedido = new PedidoCompraWrapper(pedidoAmpliado, Servicio);
                ampliadoHastaStockMaximo = true;
                PedidoAmpliarCommand.NotifyCanExecuteChanged();
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        public ICommand CargarPedidoCommand { get; private set; }
        private async void OnCargarPedido(PedidoCompraLookup pedidoCompraLookup)
        {
            if (pedidoCompraLookup == null)
            {
                return;
            }
            try
            {
                PedidoCompraDTO pedidoDTO = await Servicio.CargarPedido(pedidoCompraLookup.Empresa, pedidoCompraLookup.Pedido);
                CambiosNoGuardados = null;
                Pedido = new PedidoCompraWrapper(pedidoDTO, Servicio);
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
        }

        public ICommand CargarProductoCommand { get; private set; }
        private void OnCargarProducto(LineaPedidoCompraWrapper linea)
        {
            // Nesto#663: una línea de cuenta o de texto no tiene ficha de producto que abrir
            if (linea == null || string.IsNullOrWhiteSpace(linea.Producto) || linea.EsDeCuenta || linea.TipoLinea == Constantes.LineasPedido.TiposLinea.LINEA_TEXTO)
            {
                return;
            }
            ParametrosNavegacion parameters = new()
            {
                { "numeroProductoParameter", linea.Producto }
            };
            Navegacion.RequestNavigate("MainRegion", "ProductoView", parameters);
        }

        /// <summary>
        /// Carlos 26/11/26: que el proveedor dé a la agencia nuestro correo de Compras como correo de aviso del destinatario, para que
        /// el seguimiento nos llegue directamente (la API lo lee de ese buzón y pone sola la fecha de recepción, NestoAPI#857).
        /// </summary>
        internal const string TEXTO_SEGUIMIENTO_AGENCIA =
            "\n\nIMPORTANTE: al tramitar el envío, indiquen SIN FALTA a la agencia de transportes el correo " + Constantes.CorreosEmpresa.COMPRAS +
            " como correo de aviso del destinatario, para que la propia agencia nos envíe el seguimiento del envío a esa dirección.";

        public ICommand EnviarPedidoCommand { get; private set; }
        private bool CanEnviarPedido(PedidoCompraWrapper pedido)
        {
            return pedido != null && pedido.Id != 0;
        }

        private async void OnEnviarPedido(PedidoCompraWrapper pedido)
        {
            // Nesto#662: lo que se envía (PDF y Excel) sale de lo guardado en el servidor
            if (pedido != null && ReferenceEquals(pedido, Pedido) && HayCambiosPendientes)
            {
                DialogService.ShowError(TextosGuardarPedidoCompra.ENVIAR_CON_CAMBIOS);
                return;
            }
            if (pedido == null || !DialogService.ShowConfirmationAnswer("Enviar pedido", $"Se va a enviar el pedido por correo electrónico a {pedido.Model.CorreoRecepcionPedidos}. ¿Desea continuar?"))
            {
                return;
            }
            EstaOcupado = true;
            // Nesto#340 (retirada de flags 20/08/26): MotorPdfPedidoCompra llevaba semanas al
            // 100% en QuestPDF (defecto incluido) — el RDLC local era código muerto. PDF y
            // Excel los genera SIEMPRE NestoAPI.
            byte[] pdf = await _servicioInformes.DescargarPedidoCompraPdf(pedido.Model.Empresa, pedido.Id);
            byte[] xlsx = await _servicioInformes.DescargarPedidoCompraExcel(pedido.Model.Empresa, pedido.Id);

            string[] scopes = new string[] { "Mail.Send", "Mail.ReadWrite" };
            GraphServiceClient graphClient = new GraphServiceClient(InteractiveBrowserCredential, scopes);
            CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            string cuerpoCorreo;
            if (!string.IsNullOrEmpty(pedido.Model.Comentarios))
            {
                cuerpoCorreo = pedido.Model.Comentarios + "\n\n";
            }
            else
            {
                cuerpoCorreo = string.Empty;
            }
            cuerpoCorreo += "Adjuntamos nueva orden de compra en formato PDF y formato Excel (son el mismo pedido, para que ustedes puedan elegir entre ambas opciones a la hora de gestionar el pedido).";
            cuerpoCorreo += "\n\nRogamos nos informen a la mayor brevedad de la fecha estimada de recepción en nuestros almacenes y nos envíen el enlace de seguimiento de la agencia de transportes tan pronto como obre en su poder.";
            cuerpoCorreo += TEXTO_SEGUIMIENTO_AGENCIA;
            cuerpoCorreo += "\n\nMuchas gracias.";
            var message = new Message
            {
                Subject = $"[Nueva Visión] Pedido {pedido.Id}",
                Body = new ItemBody
                {
                    ContentType = BodyType.Text,
                    Content = cuerpoCorreo
                },
                ToRecipients = new List<Recipient>()
                {
                    new Recipient
                    {
                        EmailAddress = new EmailAddress
                        {
                            Address = !string.IsNullOrEmpty(pedido.Model.CorreoRecepcionPedidos) ? pedido.Model.CorreoRecepcionPedidos : Constantes.CorreosEmpresa.COMPRAS
                        }
                    }
                },
                Attachments = new MessageAttachmentsCollectionPage()
                {
                    new FileAttachment
                    {
                        Name = $"Pedido_{pedido.Id}.pdf",
                        ContentType = "application/pdf",
                        ContentBytes = pdf
                    },
                    new FileAttachment
                    {
                        Name = $"Pedido_{pedido.Id}.xlsx",
                        ContentType = "application/vnd.ms-excel",
                        ContentBytes = xlsx
                    }
                }
            };

            var saveToSentItems = true;

            try
            {
                await graphClient.Me
                .SendMail(message, saveToSentItems)
                .Request()
                .PostAsync(cts.Token);
                DialogService.ShowNotification("Pedido enviado con éxito");
            }
            catch (Exception ex) when (ex is OperationCanceledException || ex is Azure.Identity.AuthenticationFailedException)
            {
                DialogService.ShowError("No se han concedido los permisos de Office o se ha agotado el tiempo de espera");
                EstaOcupado = false;
                return;
            }
            catch
            {
                DialogService.ShowError("No se ha podido enviar el correo");
                EstaOcupado = false;
                return;
            }

            try
            {
                // Copiar el PDF en F:
                string rutaPDF = await Configuracion.leerParametro(pedido.Model.Empresa, Parametros.Claves.RutaPedidosCmp);
                string rutaCompleta = $"{rutaPDF}\\{pedido.Id}.pdf";
                System.IO.File.WriteAllBytes(rutaCompleta, pdf);

                // Actualizar cabecera PathPedido = {pedido.Id}.pdf y las líneas con enviado = 1 && FechaRecepción
                pedido.Model.PathPedido = $"{pedido.Id}.pdf";
                await Servicio.ModificarPedido(pedido.Model);
                // El PUT guarda el pedido entero: lo que se veía ya es lo guardado
                _huellaGuardada = TextosAlbaranCompra.HuellaLineas(pedido.Model.Lineas);
                _huellaCabeceraGuardada = TextosGuardarPedidoCompra.HuellaCabecera(pedido.Model);
                CrearAlbaranCommand.NotifyCanExecuteChanged();
                CrearFacturaCommand.NotifyCanExecuteChanged();
            }
            catch
            {
                DialogService.ShowError("No se han podido actualizar los datos del pedido");
                EstaOcupado = false;
                return;
            }

            EstaOcupado = false;
            // Nesto#662: al enviar cambian la ruta del PDF y la fecha de recepción de las líneas, y con ellas la versión: se recarga para
            // que el siguiente «Guardar cambios» no dé un 409 falso
            if (ReferenceEquals(pedido, Pedido) && !string.IsNullOrWhiteSpace(pedido.Model.Version))
            {
                _ = await RecargarAsync(pedido.Model.Empresa, pedido.Id, "El pedido se ha enviado, pero no se ha podido recargar", pedido.Model);
            }
            ((IRelayCommand<PedidoCompraWrapper>)EnviarPedidoCommand).NotifyCanExecuteChanged();
            ((IRelayCommand)GuardarPedidoCommand).NotifyCanExecuteChanged();
        }


        //private RelayCommand guardarPedidoCommand;
        //public ICommand GuardarPedidoCommand => guardarPedidoCommand ??= new RelayCommand(GuardarPedido, CanGuardarPedido);
        public ICommand GuardarPedidoCommand { get; private set; }
        /// <summary>
        /// Un pedido sin crear se graba con el POST de siempre; Nesto#662: uno que ya existe, si tiene cambios, con PUT …/Cambios.
        /// </summary>
        private bool CanGuardarPedido()
        {
            return Pedido?.Model != null && !EstaOcupado && (Pedido.Id == 0 || HayCambiosPendientes);
        }
        private async void OnGuardarPedido()
        {
            if (Pedido?.Model != null && Pedido.Id != 0)
            {
                await GuardarCambiosAsync();
                return;
            }
            // Nesto#661: un pedido nuevo en blanco no se graba vacío
            string motivo = TextosPedidoCompraNuevo.MotivoNoGuardar(Pedido?.Model);
            if (motivo != null)
            {
                DialogService.ShowError(motivo);
                return;
            }
            bool continuar = DialogService.ShowConfirmationAnswer("Guardar pedido", "Se va a guardar el pedido. ¿Desea continuar?");
            if (!continuar)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                Pedido.Id = await Servicio.CrearPedido(Pedido.Model);
                _huellaGuardada = TextosAlbaranCompra.HuellaLineas(Pedido.Model.Lineas);
                // Nesto#585: el pedido ya está creado; se refrescan «Enviar»/«Guardar» antes de avisar a la lista,
                // para que nada de lo que haga la lista al recibir el mensaje deje el botón de enviar sin habilitar.
                ((IRelayCommand<PedidoCompraWrapper>)EnviarPedidoCommand).NotifyCanExecuteChanged();
                ((IRelayCommand)GuardarPedidoCommand).NotifyCanExecuteChanged();
                CrearAlbaranCommand.NotifyCanExecuteChanged();
                CrearFacturaCommand.NotifyCanExecuteChanged();
                _ = CargarDocumentos();
                DialogService.ShowNotification($"Pedido {Pedido.Id} guardado correctamente");
                Messenger.Send(new PedidoCompraModificadoMensaje(Pedido.Model));
                await RecargarRecienCreadoAsync();
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        /// <summary>
        /// Nesto#662 (NestoAPI#932): guarda la cabecera (nº de documento, fecha, forma y plazos de pago, primer vencimiento y comentarios) y
        /// las líneas de un pedido que ya existe con la versión que dio el GET. Lo que la API no toca (líneas con albarán) lo dice su mensaje.
        /// 409 «ha cambiado»: ofrece recargarlo y deja escrito lo que el usuario había cambiado; los demás errores, el mensaje de la API.
        /// Al guardar, se recarga el pedido con su versión nueva.
        /// </summary>
        internal async Task GuardarCambiosAsync()
        {
            if (Pedido?.Model == null || Pedido.Id == 0)
            {
                return;
            }
            if (!HayCambiosPendientes)
            {
                DialogService.ShowNotification(TextosGuardarPedidoCompra.SIN_CAMBIOS);
                return;
            }
            if (string.IsNullOrWhiteSpace(Pedido.Model.Version))
            {
                DialogService.ShowError(TextosGuardarPedidoCompra.SIN_VERSION);
                return;
            }
            // Nesto#663: si hay líneas de cuenta cuya imputación no da la API, se dice cómo van a quedar y el «No» es lo que sale por defecto
            string aviso = TextosImputacionCompra.AvisoAlGuardar(Pedido.Model);
            string pregunta = $"Se van a guardar los cambios del pedido {Pedido.Id}. ¿Desea continuar?";
            bool continuar = aviso == string.Empty
                ? DialogService.ShowConfirmationAnswer(TextosGuardarPedidoCompra.TITULO, pregunta)
                : DialogService.ShowConfirmationAnswer(TextosGuardarPedidoCompra.TITULO, $"{aviso}\n\n{pregunta}", porDefectoNo: true);
            if (!continuar)
            {
                return;
            }
            string empresa = Pedido.Model.Empresa;
            int numeroPedido = Pedido.Id;
            ResultadoGuardarPedidoCompra resultado;
            try
            {
                EstaOcupado = true;
                AvisarCambios();
                resultado = await Servicio.GuardarCambios(empresa, numeroPedido, new PeticionGuardarPedidoCompra { Pedido = Pedido.Model, Version = Pedido.Model.Version });
            }
            catch (GuardarPedidoCompraApiException ex) when (ex.HaCambiado)
            {
                EstaOcupado = false;
                await OfrecerRecargarAsync(empresa, numeroPedido, ex.Message);
                return;
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex is GuardarPedidoCompraApiException ? ex.Message : $"No se han podido guardar los cambios del pedido {numeroPedido}: {ex.Message}");
                return;
            }
            finally
            {
                EstaOcupado = false;
                AvisarCambios();
            }

            CambiosNoGuardados = null;
            DialogService.ShowNotification(TextosGuardarPedidoCompra.TITULO, TextosGuardarPedidoCompra.Guardado(numeroPedido, resultado));
            if (!await RecargarAsync(empresa, numeroPedido, "Los cambios se han guardado, pero no se ha podido recargar el pedido", Pedido.Model, acabaDeGuardarse: true))
            {
                // Sin recargar, al menos la versión nueva y lo guardado como punto de partida
                Pedido.Model.Version = resultado?.Version;
                _huellaGuardada = TextosAlbaranCompra.HuellaLineas(Pedido.Model.Lineas);
                _huellaCabeceraGuardada = TextosGuardarPedidoCompra.HuellaCabecera(Pedido.Model);
                AvisarCambios();
            }
            Messenger?.Send(new PedidoCompraModificadoMensaje(Pedido.Model));
        }

        /// <summary>
        /// Nesto#662: tras crear el pedido se vuelve a leer, para tener los números de línea de verdad y la versión (sin ellos, el siguiente
        /// «Guardar» mandaría las líneas otra vez como nuevas). Sin mensajes: si falla, se queda como estaba y «Guardar» pedirá recargarlo.
        /// </summary>
        private async Task RecargarRecienCreadoAsync()
        {
            try
            {
                PedidoCompraDTO recargado = await Servicio.CargarPedido(Pedido.Model.Empresa, Pedido.Id);
                if (recargado != null && recargado.Id == Pedido.Id && recargado.Lineas != null && recargado.Lineas.Any())
                {
                    ReglaImputacionCompra.ConservarGuardada(Pedido.Model, recargado, acabaDeGuardarse: true);
                    Pedido = new PedidoCompraWrapper(recargado, Servicio);
                }
            }
            catch (Exception)
            {
                // Se queda el pedido como se creó
            }
        }

        /// <summary>Nesto#662: el 409 «ha cambiado». Si acepta, recarga y deja escrito lo que había cambiado; si no, se queda como está.</summary>
        private async Task OfrecerRecargarAsync(string empresa, int numeroPedido, string mensajeApi)
        {
            if (!DialogService.ShowConfirmationAnswer(TextosGuardarPedidoCompra.TITULO, TextosGuardarPedidoCompra.PreguntaRecargar(mensajeApi)))
            {
                return;
            }
            string resumen = TextosGuardarPedidoCompra.ResumenCambios(_pedidoCargado, Pedido?.Model);
            if (await RecargarAsync(empresa, numeroPedido, "No se ha podido recargar el pedido"))
            {
                CambiosNoGuardados = string.IsNullOrWhiteSpace(resumen) ? null : resumen;
            }
        }

        /// <summary>Vuelve a leer el pedido (con su versión nueva); false si falla (y lo dice).</summary>
        /// <remarks>Con <paramref name="anterior"/>, la imputación que ya se sabía de sus líneas de cuenta no se pierde (Nesto#663).</remarks>
        private async Task<bool> RecargarAsync(string empresa, int numeroPedido, string textoError, PedidoCompraDTO anterior = null, bool acabaDeGuardarse = false)
        {
            try
            {
                EstaOcupado = true;
                PedidoCompraDTO recargado = await Servicio.CargarPedido(empresa, numeroPedido);
                if (recargado == null)
                {
                    DialogService.ShowError($"{textoError}.");
                    return false;
                }
                ReglaImputacionCompra.ConservarGuardada(anterior, recargado, acabaDeGuardarse);
                Pedido = new PedidoCompraWrapper(recargado, Servicio);
                return true;
            }
            catch (Exception ex)
            {
                DialogService.ShowError($"{textoError}: {ex.Message}");
                return false;
            }
            finally
            {
                EstaOcupado = false;
                AvisarCambios();
            }
        }

        public ICommand ImprimirPedidoCommand { get; private set; }
        private async void OnImprimirPedido(PedidoCompraWrapper pedido)
        {
            if (pedido == null)
            {
                return;
            }
            // Nesto#340 (retirada de flags 20/08/26): el PDF lo genera SIEMPRE NestoAPI.
            byte[] pdf = await _servicioInformes.DescargarPedidoCompraPdf(pedido.Model.Empresa, pedido.Id);
            string fileName = Path.GetTempPath() + $"PedidoCompra{pedido.Id}.pdf";
            System.IO.File.WriteAllBytes(fileName, pdf);
            System.Diagnostics.Process.Start(new ProcessStartInfo(fileName) { UseShellExecute = true });
        }

        public ICommand InsertarLineaCommand { get; private set; }
        private void OnInsertarLinea() => InsertarLinea();

        /// <summary>
        /// Inserta una línea encima de la seleccionada. Nesto#664: sin ninguna seleccionada (pedido vacío, por ejemplo) la posición era −1 y
        /// la inserción fallaba; ahora va al final.
        /// </summary>
        internal void InsertarLinea()
        {
            if (Pedido?.Model == null || Pedido.Lineas == null)
            {
                return;
            }
            int posicion = LineaSeleccionada != null ? Pedido.Lineas.IndexOf(LineaSeleccionada) : -1;
            LineaPedidoCompraDTO nuevaLineaDTO = new()
            {
                Id = -1,
                Estado = Constantes.LineasPedido.ESTADO_SIN_FACTURAR,
                TipoLinea = Pedido.UltimoTipoLinea,
                FechaRecepcion = Pedido.UltimaFechaRecepcion,
                Cantidad = 1
            };
            LineaPedidoCompraWrapper nuevaLinea = new(nuevaLineaDTO, Servicio)
            {
                Pedido = Pedido
            };
            var lineasModelo = Pedido.Model.Lineas as List<LineaPedidoCompraDTO>;
            int posicionModelo = lineasModelo != null && LineaSeleccionada?.Model != null ? lineasModelo.IndexOf(LineaSeleccionada.Model) : -1;
            if (posicionModelo >= 0)
            {
                lineasModelo.Insert(posicionModelo, nuevaLineaDTO);
            }
            else
            {
                Pedido.Model.Lineas.Add(nuevaLineaDTO);
            }
            if (posicion >= 0)
            {
                Pedido.Lineas.Insert(posicion, nuevaLinea);
            }
            else
            {
                Pedido.Lineas.Add(nuevaLinea);
            }
            LineaSeleccionada = nuevaLinea;
        }

        public RelayCommand<string> PedidoAmpliarCommand { get; private set; }
        private bool CanPedidoAmpliar(string arg)
        {
            return ampliadoHastaStockMaximo;
        }

        private void OnPedidoAmpliar(string ampliarReducir)
        {
            try
            {
                EstaOcupado = true;
                // Nesto#488: en el hilo de la UI (antes, Task.Run). Es un cálculo en memoria de unas pocas líneas
                // y cambia propiedades enlazadas del pedido y de sus líneas: no hay nada que mandar al pool.
                LineaMaximaCantidad = Pedido.Lineas
                    .Where(l => l.Model.Subgrupo != Constantes.Productos.Grupos.MUESTRAS)
                    .OrderByDescending(l => l.Model.StockMaximo).FirstOrDefault();
                if (LineaMaximaCantidad.Model.StockMaximo <= 0)
                {
                    return;
                }
                decimal ratioIncremento = (decimal)(LineaMaximaCantidad.Model.CantidadBruta - LineaMaximaCantidad.CantidadOriginal + LineaMaximaCantidad.Model.Multiplos) / LineaMaximaCantidad.Model.StockMaximo;

                if (ampliarReducir == "reducir")
                {
                    ratioIncremento = (decimal)(LineaMaximaCantidad.Model.CantidadBruta - LineaMaximaCantidad.CantidadOriginal - LineaMaximaCantidad.Model.Multiplos) / LineaMaximaCantidad.Model.StockMaximo;
                }

                foreach (var linea in Pedido.Lineas)
                {
                    linea.Model.CantidadBruta = (int)Math.Round((decimal)linea.Model.StockMaximo * ratioIncremento) + linea.CantidadOriginal;
                    linea.Cantidad = linea.Model.CantidadBruta > 0 ? linea.Model.CantidadBruta : 0;
                    if (linea.Model.Multiplos != 0)
                    {
                        linea.Cantidad = (int)(linea.Cantidad % linea.Model.Multiplos == 0 ? linea.Cantidad : Math.Ceiling((double)linea.Cantidad / linea.Model.Multiplos) * linea.Model.Multiplos);
                    }
                }
                OnPropertyChanged(string.Empty);
                OnPropertyChanged(nameof(Pedido));
            }
            catch (Exception ex)
            {
                DialogService.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        // Nesto#490 (4C.4): cada navegación abre un detalle nuevo en DetallePedidoCompraRegion (antes
        // IsNavigationTarget = false). Mismas claves que con Prism; GetValue<object> devuelve null si no vienen.
        public void AlLlegar(ParametrosNavegacion parametros)
        {
            var pedidoLookup = parametros?.GetValue<object>("PedidoLookupParameter") as PedidoCompraLookup;
            if (pedidoLookup != null)
            {
                CargarPedidoCommand.Execute(pedidoLookup);
            }
            else
            {
                var pedido = parametros?.GetValue<object>("PedidoParameter") as PedidoCompraDTO;
                Pedido = new PedidoCompraWrapper(pedido, Servicio);
                if (Pedido.Model != null)
                {
                    CargarOfertasYDescuentos(Pedido);
                }
            }
        }

        /// <summary>
        /// Al abrir un pedido, carga en cada línea las ofertas y descuentos del producto para su proveedor.
        /// ELMAH 09/09/26 (Santiago, Nesto 1.10.25.6): tiraba NullReferenceException (como tarea no
        /// observada) cuando una línea no tenía producto, el producto no venía de la API o venía sin
        /// ofertas. Ahora esas líneas se saltan y el resto se sigue cargando.
        /// </summary>
        internal async Task CargarOfertasYDescuentos(PedidoCompraWrapper pedido)
        {
            if (pedido?.Lineas == null)
            {
                return;
            }
            for (var i = 0; i < pedido.Lineas.Count; i++)
            {
                var linea = pedido.Lineas[i];
                if (linea?.Model == null || linea.TipoLinea != Constantes.LineasPedido.TiposLinea.PRODUCTO || string.IsNullOrWhiteSpace(linea.Producto))
                {
                    continue;
                }
                var producto = await Servicio.LeerProducto(pedido.Model.Empresa, linea.Producto, pedido.Model.Proveedor, pedido.Model.CodigoIvaProveedor);
                if (producto == null)
                {
                    continue;
                }
                linea.Model.Ofertas = producto.Ofertas ?? new List<OfertaCompra>();
                linea.Model.Descuentos = producto.Descuentos ?? new List<DescuentoCantidadCompra>();
                linea.Cantidad = linea.Cantidad; // para que actualice descuentos y ofertas
                if (linea.Cantidad != 0 && linea.BaseImponible == 0)
                {
                    var lineaMismoProducto = pedido.Lineas.FirstOrDefault(l => l.Producto == linea.Producto);
                    if (lineaMismoProducto != null && lineaMismoProducto != linea && lineaMismoProducto.Model?.Ofertas != null && lineaMismoProducto.Model.Ofertas.Any())
                    {
                        //lineaMismoProducto.Model.AplicarDescuentos = false;
                        lineaMismoProducto.Cantidad += linea.Cantidad;
                        pedido.Lineas.Remove(linea);
                        i--;
                    }
                }

            }
        }

    }
}

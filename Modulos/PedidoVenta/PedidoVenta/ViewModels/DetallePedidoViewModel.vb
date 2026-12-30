Imports System.Collections.ObjectModel
Imports System.ComponentModel.DataAnnotations
Imports System.Globalization
Imports System.Text
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Models
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Services.ServirJunto
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Services
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging
Imports CommunityToolkit.Mvvm.ComponentModel
Imports System.Windows
Imports System.Windows.Media
Imports Newtonsoft.Json
Imports VendedorGrupoProductoDTO = Nesto.Models.VendedorGrupoProductoDTO

Public Class DetallePedidoViewModel
    Inherits ObservableObject
    Implements IReceptorNavegacionPestanaNueva

    Private estaActualizarFechaActivo As Boolean = True
    Private ReadOnly navegacion As IServicioNavegacion
    Public Property configuracion As IConfiguracion
    Private ReadOnly servicio As IPedidoVentaService
    Private ReadOnly messenger As IMessenger
    Private ReadOnly dialogService As IServicioDialogos
    ' Nesto#490 (4C.5, tramo 3a): el contenedor solo servía para abrir el pedido de origen de la nota de entrega
    Private ReadOnly abridorPedidos As IAbridorPedidos

    ' El IVA que devuelve el doble clic (OnCambiarIva) a un pedido sin IVA. Carlos 03/12/26: en un pedido nuevo se quedaba siempre en
    ' «G21» aunque la ficha del contacto tuviera otro (R52…) y, con el IVA "" o con espacios, no se podía volver a poner. Ahora es el
    ' primero no vacío de: el IVA del pedido al cargarlo, el de la dirección de entrega/contacto (la fuente del pedido nuevo) y el
    ' de por defecto (CalcularIvaOriginal).
    Private ivaOriginal As String
    ''' <summary>El IVA del pedido tal como se cargó (Nothing si venía vacío o es nuevo): manda sobre el de la ficha.</summary>
    Private _ivaPedidoAlCargar As String

    Private Const IVA_POR_DEFECTO = "G21"
    Private Const EMPRESA_POR_DEFECTO = "1"
    ''' <summary>
    ''' Valor especial para indicar que hay diferentes valores en las líneas.
    ''' Carlos 09/12/25: Usado por selectores de FormaVenta y Almacén.
    ''' </summary>
    Public Const VALOR_VARIOS = "VARIOS"

#Region "Issue #258: Tipos de línea para ComboBox"
    ''' <summary>
    ''' Clase para los items del ComboBox de TipoLinea.
    ''' </summary>
    Public Class TipoLineaItem
        Public Property Valor As Byte
        Public Property Descripcion As String

        Public Overrides Function ToString() As String
            Return Descripcion
        End Function
    End Class

    ''' <summary>
    ''' Lista de tipos de línea válidos para el ComboBox.
    ''' Issue #258: Evita que el usuario ponga valores inválidos como 33.
    ''' </summary>
    Public Shared ReadOnly TiposLinea As New List(Of TipoLineaItem) From {
        New TipoLineaItem With {.Valor = 0, .Descripcion = "0 - Texto"},
        New TipoLineaItem With {.Valor = 1, .Descripcion = "1 - Producto"},
        New TipoLineaItem With {.Valor = 2, .Descripcion = "2 - Cuenta"},
        New TipoLineaItem With {.Valor = 3, .Descripcion = "3 - Inmovilizado"}
    }
#End Region

    Private _servicioServirJunto As IServirJuntoService
    ' Las notas de entrega no llevan albarán: se procesan por el camino de Facturar rutas (NestoAPI#592).
    Friend Property Facturador As FacturadorPedido
    ''' <summary>Nesto#452: inyectable desde los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioServirJunto As IServirJuntoService
        Get
            Return _servicioServirJunto
        End Get
        Set(value As IServirJuntoService)
            _servicioServirJunto = value
        End Set
    End Property

    ''' <param name="avisosEnTiempoReal">Nesto#642: los avisos de SignalR («pedidoCambiado» del grupo del pedido). Sin él, solo el 409 de la API.</param>
    ''' <param name="clienteApiFactory">Nesto#639: la fábrica común del contenedor para «Servir junto». Sin ella (tests), su HttpClient a mano de antes.</param>
    Public Sub New(navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicio As IPedidoVentaService, messenger As IMessenger, dialogService As IServicioDialogos, abridorPedidos As IAbridorPedidos, servicioAutenticacion As IServicioAutenticacion, Optional avisosEnTiempoReal As IAvisosEnTiempoReal = Nothing, Optional clienteApiFactory As IClienteApiFactory = Nothing)
        Me.navegacion = navegacion
        Me.configuracion = configuracion
        Me.servicio = servicio
        Me.messenger = messenger
        Me.dialogService = dialogService
        AddHandler ServirPendienteAlHaberStock.CambiadaPorElUsuario, AddressOf OnServirPendienteCambiadaPorElUsuario ' NestoAPI#688
        Me.abridorPedidos = abridorPedidos
        _servicioServirJunto = New ServirJuntoService(configuracion, servicioAutenticacion, clienteApiFactory)
        ServicioFechaEntregaAgencia = New Nesto.Infrastructure.Services.ServicioFechaEntregaAgencia(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' NestoAPI#606
        ServicioDondeEstaLoQueFalta = New Nesto.Infrastructure.Services.ServicioDondeEstaLoQueFalta(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' «¿Dónde está lo que falta?» (pedido 930942)
        BultosPedido = New ControlesUsuario.BultosPedido.BultosPedidoViewModel(New Nesto.Infrastructure.Services.ServicioBultosAriadna(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)), configuracion.servidorAPI) ' Nesto#522
        ComprobadorSustitucion = New Nesto.Infrastructure.Services.ComprobadorSustitucionProducto(
            New Nesto.Infrastructure.Services.ServicioSustitucionesProducto(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))) ' NestoAPI#581
        ServicioChequesRegalo = New Nesto.Infrastructure.Services.ServicioChequesRegalo(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' NestoAPI#593
        AnadirChequeRegaloCommand = New RelayCommand(AddressOf AnadirChequeRegalo, Function() MostrarAvisoChequeRegalo) ' NestoAPI#593
        ServicioRegaloPrimerPedido = New Nesto.Infrastructure.Services.ServicioRegaloPrimerPedido(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' NestoAPI#912
        ServicioEstadoNifCliente = New Nesto.Infrastructure.Services.ServicioEstadoNifCliente(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' Retención por NIF incorrecto (16/12/26)
        ServicioCupones = New Nesto.Infrastructure.Services.ServicioCupones(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)) ' Nesto#518
        AnadirCuponCommand = New RelayCommand(AddressOf AnadirCupon, Function() MostrarAvisoCupon) ' Nesto#518
        QuitarCuponCommand = New RelayCommand(AddressOf QuitarCupon, Function() SePuedeQuitarCupon) ' Nesto#518
        AdelantarCuponCommand = New AsyncRelayCommand(AddressOf AdelantarCuponAsync, Function() MostrarAvisoCuponAdelantable) ' Nesto#648
        Facturador = New FacturadorPedido(New ServicioFacturacionRutas(configuracion, servicioAutenticacion), New ServicioImpresionDocumentos(), dialogService,
                                          New ResolutorReembolsosDesfasados(New ServicioReembolsoEnvios(configuracion, servicioAutenticacion), dialogService))
        cmdValidarServirJunto = New RelayCommand(AddressOf OnValidarServirJunto)

        cmdAbrirPicking = New RelayCommand(AddressOf OnAbrirPicking)
        AceptarPresupuestoCommand = New RelayCommand(AddressOf OnAceptarPresupuesto, AddressOf CanAceptarPresupuesto)
        PasarAPresupuestoCommand = New RelayCommand(AddressOf OnPasarAPresupuesto, AddressOf CanPasarAPresupuesto)
        DescargarPresupuestoCommand = New RelayCommand(AddressOf OnDescargarPresupuesto, AddressOf CanDescargarPresupuesto)
        ' Nesto#563 (NestoAPI#724): mandar el pedido y la factura por correo sin descargarlos (sugerencia 831)
        EnvioPorCorreo = New ControlesUsuario.Services.EnvioDocumentoPorCorreo(New ControlesUsuario.Services.ServicioEnvioCorreoDocumentos(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)), dialogService)
        EnviarPedidoPorCorreoCommand = New AsyncRelayCommand(AddressOf EnviarPedidoPorCorreoAsync, AddressOf CanDescargarPresupuesto)
        EnviarFacturaPorCorreoCommand = New AsyncRelayCommand(AddressOf EnviarFacturaPorCorreoAsync, AddressOf CanDescargarFactura)
        ' Nesto#570 (NestoAPI#737): el pedido y la factura por WhatsApp Web, con un enlace de descarga (sugerencias 866/867)
        EnvioPorWhatsApp = New ControlesUsuario.Services.EnvioDocumentoPorWhatsApp(New ControlesUsuario.Services.ServicioEnlacesDescarga(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)), dialogService)
        EnviarPedidoPorWhatsAppCommand = New AsyncRelayCommand(AddressOf EnviarPedidoPorWhatsAppAsync, AddressOf CanDescargarPresupuesto)
        EnviarFacturaPorWhatsAppCommand = New AsyncRelayCommand(AddressOf EnviarFacturaPorWhatsAppAsync, AddressOf CanDescargarFactura)
        cmdActualizarTotales = New RelayCommand(AddressOf OnActualizarTotales)
        cmdCambiarFechaEntrega = New RelayCommand(AddressOf OnCambiarFechaEntrega)
        cmdCambiarIva = New RelayCommand(AddressOf OnCambiarIva)
        cmdCargarPedido = New RelayCommand(Of ResumenPedido)(AddressOf OnCargarPedido)
        CargarProductoCommand = New RelayCommand(Of LineaPedidoVentaDTO)(AddressOf OnCargarProducto)
        AbrirPedidoOrigenCommand = New RelayCommand(AddressOf OnAbrirPedidoOrigen, Function() HayPedidoOrigen) ' Nesto#493
        AbrirCambioClienteCommand = New RelayCommand(AddressOf OnAbrirCambioCliente, Function() PuedeCambiarCliente) ' Nesto#496
        CancelarCambioClienteCommand = New RelayCommand(AddressOf OnCancelarCambioCliente)
        AplicarCambioClienteCommand = New AsyncRelayCommand(AddressOf AplicarCambioClienteAsync, Function() Not String.IsNullOrWhiteSpace(ClienteNuevo))
        CmdRetenerPedido = New AsyncRelayCommand(AddressOf RetenerPedidoAsync, Function() PuedeRetenerPedido) ' NestoAPI#698
        CmdLiberarPedido = New AsyncRelayCommand(AddressOf LiberarPedidoAsync, Function() EstaRetenido) ' NestoAPI#698
        ServirLoQueHayCommand = New AsyncRelayCommand(Function() DecidirRetencionPorFaltaAsync(ReglasRetencionPorFalta.DECISION_SERVIR_LO_QUE_HAY), Function() PuedeDecidirRetencionPorFalta) ' NestoAPI#858
        EsperarCompletoCommand = New AsyncRelayCommand(Function() DecidirRetencionPorFaltaAsync(ReglasRetencionPorFalta.DECISION_ESPERAR), Function() PuedeDecidirRetencionPorFalta) ' NestoAPI#858
        InicializarPagoAPlazos(servicioAutenticacion) ' Nesto#640
        InicializarDevueltos(servicioAutenticacion) ' Sugerencia 1356
        InicializarAccionesEnvio(servicioAutenticacion) ' Carlos 20/11/26: nota del envío
        BorrarPedidoCommand = New AsyncRelayCommand(AddressOf BorrarPedidoAsync, Function() PuedeBorrarPedido) ' Novedades 1283
        cmdCeldaModificada = New RelayCommand(Of DataGridCellEditEndingEventArgs)(AddressOf OnCeldaModificada)
        cmdModificarPedido = New RelayCommand(AddressOf OnModificarPedido, Function() Not PedidoCambiadoPorOtro) ' Nesto#642
        InicializarVersionPedido(avisosEnTiempoReal) ' Nesto#642
        cmdPonerDescuentoPedido = New RelayCommand(AddressOf OnPonerDescuentoPedido, AddressOf CanPonerDescuentoPedido)
        AbrirEnlaceSeguimientoCommand = New AsyncRelayCommand(Of EnvioAgenciaDTO)(AddressOf AbrirSeguimientoAsync)
        ' Novedad 1743: el seguimiento del envío dentro de Nesto, leído por la API (el navegador se abría en el servidor)
        MostradorSeguimientoEnvio = New ControlesUsuario.Services.MostradorSeguimientoEnvio(New ControlesUsuario.Services.ServicioSeguimientoEnvios(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)), dialogService)
        ' Prueba de entrega por agencia (10/11/26): la de cada envío entregado del pedido, como en Agencias › Tramitados
        MostradorPruebaEntrega = New ControlesUsuario.Services.MostradorPruebaEntrega(New ControlesUsuario.Services.ServicioPruebaEntregaEnvios(
            New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)), dialogService)
        VerPruebaEntregaCommand = New AsyncRelayCommand(Of EnvioAgenciaDTO)(AddressOf VerPruebaEntregaAsync)
        EnviarCobroTarjetaCommand = New RelayCommand(AddressOf OnEnviarCobroTarjeta, AddressOf CanEnviarCobroTarjeta)
        CopiarDatosTransferenciaCommand = New AsyncRelayCommand(AddressOf CopiarDatosTransferenciaAsync, AddressOf CanCopiarDatosTransferencia) ' Sugerencia 396
        CopiarAlPortapapelesCommand = New RelayCommand(AddressOf OnCopiarAlPortapapeles, AddressOf CanCopiarAlPortapapeles)
        CrearAlbaranVentaCommand = New RelayCommand(AddressOf OnCrearAlbaranVenta, AddressOf CanCrearAlbaranVenta)
        CrearFacturaVentaCommand = New RelayCommand(AddressOf OnCrearFacturaVenta, AddressOf CanCrearFacturaVenta)
        CrearAlbaranYFacturaVentaCommand = New RelayCommand(AddressOf OnCrearAlbaranYFacturaVenta, AddressOf CanCrearAlbaranYFacturaVenta)
        ImprimirFacturaCommand = New RelayCommand(AddressOf OnImprimirFactura, AddressOf CanDescargarFactura) ' 25/11/26: sin IVA no se descarga
        ImprimirFacturaDirectoCommand = New RelayCommand(AddressOf OnImprimirFacturaDirecto, AddressOf CanImprimirFactura)
        ImprimirAlbaranCommand = New RelayCommand(AddressOf OnImprimirAlbaran, AddressOf CanDescargarAlbaran) ' 25/11/26: sin IVA no se descarga
        ImprimirAlbaranDirectoCommand = New RelayCommand(AddressOf OnImprimirAlbaranDirecto, AddressOf CanImprimirAlbaran)
        CopiarEnlaceCommand = New RelayCommand(Of String)(AddressOf OnCopiarEnlace)
        AbrirFacturarRutasCommand = New RelayCommand(AddressOf OnAbrirFacturarRutas, AddressOf CanAbrirFacturarRutas)
        AbrirFacturarFinDeMesCommand = New RelayCommand(AddressOf OnAbrirFacturarFinDeMes, Function() PuedeFacturarFinDeMes) ' NestoAPI#727
        CopiarFacturaCommand = New RelayCommand(AddressOf OnCopiarFactura, AddressOf CanCopiarFactura)
        PonerSuPedidoFacturaCommand = New AsyncRelayCommand(AddressOf PonerSuPedidoFacturaAsync, AddressOf CanImprimirFactura) ' Nesto#562
        DescargarFacturaeCommand = New AsyncRelayCommand(AddressOf DescargarFacturaeAsync, AddressOf CanDescargarFacturae) ' Nesto#652

        ' Carlos 01/10/26: Administración también crea albaranes y facturas de venta
        EsGrupoQuePuedeFacturar = configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) OrElse configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS) OrElse
            configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)
        InicializarNotaEntrega() ' Nesto#579
        InicializarPagarTodo() ' Novedad 1564
        InicializarAbonoRecogida() ' Nesto#581
        InicializarFacturarLoServido() ' Carlos 01/12/26
        InicializarValoradoFacturacion(servicioAutenticacion) ' Incidencia 1534
        InicializarPrepagoAlExtracto(servicioAutenticacion) ' Carlos 21/12/26
        InicializarSaleHoy() ' Carlos 30/12/26

        ' Nesto#490 (4C.1): Messenger en vez de IEventAggregator (mismo hilo que quien envía, como antes).
        messenger.Register(Of ProductoSeleccionadoMensaje)(Me, Sub(r, m) DirectCast(r, DetallePedidoViewModel).InsertarProducto(m.Value))
        messenger.Register(Of SacarPickingMensaje)(Me, Sub(r, m) DirectCast(r, DetallePedidoViewModel).ActualizarLookup())
        messenger.Register(Of PedidoCreadoMensaje)(Me, Sub(r, m) DirectCast(r, DetallePedidoViewModel).OnPedidoCreadoEnDetalle(m.Value))
    End Sub

    Private Sub ActualizarLookup()
        If Not IsNothing(pedido) Then
            messenger.Send(New PedidoModificadoMensaje(pedido.Model))
        End If
    End Sub
    Private Async Sub InsertarProducto(productoSeleccionado As String)
        Await InsertarProductoAsync(productoSeleccionado)
    End Sub

    ''' <summary>El producto elegido en el buscador, en la línea actual (sobre la del regalo de bienvenida, en una nueva: NestoAPI#912).</summary>
    Friend Async Function InsertarProductoAsync(productoSeleccionado As String) As Task
        If IsNothing(lineaActual) Then
            Return
        End If
        Dim linea As LineaPedidoVentaWrapper = LineaDondeCargarProducto(lineaActual, productoSeleccionado)
        If Not ReferenceEquals(linea, lineaActual) Then
            lineaActual = linea
        End If
        linea.Producto = productoSeleccionado
        Await CargarDatosProductoEnLinea(linea, productoSeleccionado, linea.Cantidad, True)
    End Function

    ''' <summary>
    ''' NestoAPI#501: quién puede crear o modificar un pedido que no pasa la validación del
    ''' servidor. El criterio (grupos de Windows MÁS el parámetro de usuario) vive en
    ''' PermisosValidacionPedido, compartido con PlantillaVentaViewModel. Hasta hoy aquí solo se
    ''' miraban los grupos, y a quien solo tenía el parámetro no se le llegaba a ofrecer el
    ''' "¿Desea crearlo de todos modos?".
    ''' </summary>
    ''' <summary>17/12/26: para las pruebas; sin él, el del contenedor (módulo Cliente).</summary>
    Friend Property ServicioAutorizacionesPedido As Nesto.Modulos.Cliente.IServicioAutorizacionesPedido

    ''' <summary>
    ''' 17/12/26: el aviso de validación con «Pedir autorización» de los cambios en este pedido (el mismo núcleo que la plantilla,
    ''' SolicitudAutorizacionPedido). Sin servicio devuelve NoOfrecida y no enseña nada.
    ''' </summary>
    Friend Function OfrecerPedirAutorizacionAsync(pedidoAGuardar As PedidoVentaDTO, mensajeValidacion As String) As Task(Of Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion)
        Dim servicioAutorizaciones As Nesto.Modulos.Cliente.IServicioAutorizacionesPedido = ServicioAutorizacionesPedido
        If servicioAutorizaciones Is Nothing Then
            Try
                servicioAutorizaciones = Contenedor.Actual?.Resolver(Of Nesto.Modulos.Cliente.IServicioAutorizacionesPedido)()
            Catch
                servicioAutorizaciones = Nothing
            End Try
        End If
        Return New Nesto.Modulos.Cliente.SolicitudAutorizacionPedido(servicioAutorizaciones, dialogService).OfrecerAsync(pedidoAGuardar, mensajeValidacion)
    End Function

    Private Function PuedeOmitirValidacion() As Task(Of Boolean)
        Return PermisosValidacionPedido.PuedeOmitirValidacion(
            configuracion,
            Constantes.Empresas.EMPRESA_DEFECTO,
            Function() pedido.Lineas.All(Function(l) l.Almacen = AlmacenUsuario))
    End Function
#Region "Propiedades"

    Private _almacenUsuario As String
    Public Property AlmacenUsuario As String
        Get
            Return _almacenUsuario
        End Get
        Set(value As String)
            If SetProperty(_almacenUsuario, value) Then
                CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
                CrearFacturaVentaCommand.NotifyCanExecuteChanged()
                CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _celdaActual As DataGridCellInfo
    Public Property celdaActual As DataGridCellInfo
        Get
            Return _celdaActual
        End Get
        Set(value As DataGridCellInfo)
            Dim unused = SetProperty(_celdaActual, value)
        End Set
    End Property

    Private _cobroTarjetaCorreo As String
    Public Property CobroTarjetaCorreo As String
        Get
            Return _cobroTarjetaCorreo
        End Get
        Set(value As String)
            If Not SetProperty(_cobroTarjetaCorreo, value) Then
                Return
            End If
            EnviarCobroTarjetaCommand?.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _cobroTarjetaImporte As Decimal
    Public Property CobroTarjetaImporte As Decimal
        Get
            Return _cobroTarjetaImporte
        End Get
        Set(value As Decimal)
            Dim unused = SetProperty(_cobroTarjetaImporte, value)
            EnviarCobroTarjetaCommand.NotifyCanExecuteChanged()
            If IsNothing(pedido.Efectos) Then
                pedido.Efectos = New ListaEfectos(value, pedido.formaPago, pedido.ccc)
            Else
                pedido.Efectos.ImporteTotal = value
            End If
        End Set
    End Property

    Private _cobroTarjetaMovil As String
    Public Property CobroTarjetaMovil As String
        Get
            Return _cobroTarjetaMovil
        End Get
        Set(value As String)
            If Not SetProperty(_cobroTarjetaMovil, value) Then
                Return
            End If
            EnviarCobroTarjetaCommand?.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _delegacionUsuario As String
    Public Property DelegacionUsuario As String
        Get
            Return _delegacionUsuario
        End Get
        Set(value As String)
            Dim unused = SetProperty(_delegacionUsuario, value)
        End Set
    End Property

    Private _descuentoPedido As Decimal
    Public Property descuentoPedido As Decimal
        Get
            Return _descuentoPedido
        End Get
        Set(value As Decimal)
            If _descuentoPedido <> value Then
                If Not dialogService.ShowConfirmationAnswer("Descuento Pedido", "¿Desea aplicar el descuento a todas las líneas?") Then
                    Return
                End If
                Dim unused = SetProperty(_descuentoPedido, value)
                cmdPonerDescuentoPedido.Execute(Nothing)
            End If
        End Set
    End Property

    Private _direccionEntregaSeleccionada As DireccionesEntregaCliente
    Public Property DireccionEntregaSeleccionada As DireccionesEntregaCliente
        Get
            Return _direccionEntregaSeleccionada
        End Get
        Set(value As DireccionesEntregaCliente)
            If SetProperty(_direccionEntregaSeleccionada, value) Then
                ' Carlos 03/12/26: el IVA del doble clic sigue al contacto si el pedido no traía IVA al cargarlo (o es nuevo)
                If pedido IsNot Nothing AndAlso value IsNot Nothing Then
                    ivaOriginal = CalcularIvaOriginal(_ivaPedidoAlCargar, value.iva)
                End If
                ' Carlos 20/11/24: Logs deshabilitados - Ahora el SelectorCCC maneja el CCC
                ' LOG: Detectar cambios de dirección de entrega
                'Dim cccAnterior As String = If(IsNothing(pedido), "NULL", If(String.IsNullOrEmpty(pedido.ccc), "EMPTY", pedido.ccc))
                'Dim cccNuevo As String = If(IsNothing(value), "NULL", If(String.IsNullOrEmpty(value.ccc), "EMPTY", value.ccc))
                'Dim numeroPedido As Integer = If(IsNothing(pedido), -1, pedido.numero)
                'Dim contactoNuevo As String = If(IsNothing(value), "NULL", value.contacto)
                '
                'Debug.WriteLine($"[CCC] DireccionEntregaSeleccionada cambiada:")
                'Debug.WriteLine($"      Pedido #{numeroPedido}, EstaCreandoPedido={EstaCreandoPedido}")
                'Debug.WriteLine($"      Contacto nuevo: {contactoNuevo}")
                'Debug.WriteLine($"      CCC anterior del pedido: {cccAnterior}")
                'Debug.WriteLine($"      CCC de la dirección nueva: {cccNuevo}")

                ' Copiar datos de facturación desde la dirección de entrega seleccionada
                ' IMPORTANTE: El CCC está asociado a la dirección de entrega, NO al cliente
                ' Razón: Cada dirección puede tener su propio CCC para facturación
                ' Carlos 20/11/24: Mantenemos la copia de datos EXCEPTO el CCC (lo maneja SelectorCCC)
                If EstaCreandoPedido AndAlso Not IsNothing(pedido) Then
                    'Debug.WriteLine($"      → COPIANDO datos (pedido nuevo)")
                    CopiarDatosDireccionAlPedidoNuevo(value)
                    ' Carlos 20/11/24: NO copiar CCC aquí - lo maneja SelectorCCC automáticamente
                    ' pedido.ccc = value.ccc
                    'Debug.WriteLine($"      → CCC copiado: {If(String.IsNullOrEmpty(pedido.ccc), "EMPTY", pedido.ccc)}")
                    'Else
                    'Debug.WriteLine($"      → NO copiando (pedido existente o null)")
                End If
            End If
        End Set
    End Property

    ''' <summary>
    ''' Lo que un pedido nuevo toma de la ficha del contacto al elegir la dirección de entrega (forma y plazos de pago, IVA,
    ''' vendedor, ruta y periodo de facturación). El CCC no: lo pone el SelectorCCC.
    ''' </summary>
    Private Sub CopiarDatosDireccionAlPedidoNuevo(direccion As DireccionesEntregaCliente)
        pedido.formaPago = direccion.formaPago
        pedido.plazosPago = direccion.plazosPago
        pedido.iva = direccion.iva
        pedido.vendedor = direccion.vendedor
        pedido.ruta = direccion.ruta
        pedido.periodoFacturacion = direccion.periodoFacturacion
    End Sub

    Private _clienteCompleto As ControlesUsuario.Models.ClienteDTO
    Public Property ClienteCompleto As ControlesUsuario.Models.ClienteDTO
        Get
            Return _clienteCompleto
        End Get
        Set(value As ControlesUsuario.Models.ClienteDTO)
            If SetProperty(_clienteCompleto, value) Then
                ' Actualizar origen y contactoCobro solo en pedidos NUEVOS (Issue #254)
                Dim esPedidoNuevo = Not IsNothing(pedido) AndAlso pedido.numero = 0
                If PedidoVentaDTO.DebeSobrescribirDatosCliente(esPedidoNuevo) AndAlso Not IsNothing(pedido) AndAlso Not IsNothing(value) Then
                    pedido.Model.origen = value.empresa
                    pedido.Model.contactoCobro = value.contacto
                    ' Carlos 20/11/24: DESHABILITADO - Ahora el SelectorCCC maneja esto automáticamente
                    ' CargarCCCDisponibles()
                End If
            End If
        End Set
    End Property

    Private _esGrupoAlmacen As Boolean

    Public Property EsGrupoQuePuedeFacturar As Boolean
        Get
            Return _esGrupoAlmacen
        End Get
        Set(value As Boolean)
            If SetProperty(_esGrupoAlmacen, value) Then
                OnPropertyChanged(NameOf(MostrarBotonesFacturacion))
                OnPropertyChanged(NameOf(MostrarCopiarFactura))
                NotificarPagarTodo() ' Novedad 1564
            End If
        End Set
    End Property

    ' Nesto#413 (remate de Nesto#410): la VISIBILIDAD de los botones Crear Albarán/Factura estaba
    ' atada solo a EsGrupoQuePuedeFacturar, así que los usuarios de tienda online (fuera de
    ' almacén/tiendas) ni siquiera VEÍAN los botones aunque los Can* ya contemplaban el pedido
    ' online (caso real: Laura con pedido AMZ/STK). El habilitado fino lo siguen decidiendo los
    ' Can* de cada comando; esto solo decide si se muestran.
    Public Shared Function DebeMostrarBotonesFacturacion(esGrupoQuePuedeFacturar As Boolean, tieneLineaTiendaOnline As Boolean) As Boolean
        Return esGrupoQuePuedeFacturar OrElse tieneLineaTiendaOnline
    End Function

    Public ReadOnly Property MostrarBotonesFacturacion As Boolean
        Get
            Return DebeMostrarBotonesFacturacion(EsGrupoQuePuedeFacturar, PedidoTieneLineaTiendaOnline)
        End Get
    End Property

    Private _estaBloqueado As Boolean
    Public Property estaBloqueado() As Boolean
        Get
            Return _estaBloqueado
        End Get
        Set(ByVal value As Boolean)
            Dim unused = SetProperty(_estaBloqueado, value)
        End Set
    End Property

    ' Carlos 20/11/24: CÓDIGO VIEJO DE CCC - DESHABILITADO
    ' Ahora el control SelectorCCC maneja el CCC automáticamente con su propio servicio
    ' Este código compite con SelectorCCC y causa problemas de sincronización
    '
    '' Propiedades para el selector de CCC
    'Private _estaCargandoCCC As Boolean = False
    'Private _cccDisponibles As ObservableCollection(Of CCCDisponible)
    'Public Property CCCDisponibles As ObservableCollection(Of CCCDisponible)
    '    Get
    '        Return _cccDisponibles
    '    End Get
    '    Set(value As ObservableCollection(Of CCCDisponible))
    '        Dim unused = SetProperty(_cccDisponibles, value)
    '    End Set
    'End Property
    '
    'Private _cccSeleccionado As CCCDisponible
    'Public Property CCCSeleccionado As CCCDisponible
    '    Get
    '        Return _cccSeleccionado
    '    End Get
    '    Set(value As CCCDisponible)
    '        If SetProperty(_cccSeleccionado, value) Then
    '            ' Solo actualizar el CCC del pedido si es un cambio MANUAL del usuario
    '            ' (no cuando estamos cargando automáticamente)
    '            ' Carlos 20/11/24: Agregada validación adicional para evitar falsos positivos
    '            ' - Verificar que NO estamos en proceso de carga automática (_estaCargandoCCC)
    '            ' - Verificar que el valor del CCC realmente cambió (no solo la referencia del objeto)
    '            If Not _estaCargandoCCC AndAlso Not IsNothing(pedido) AndAlso Not IsNothing(value) Then
    '                Dim cccNuevo As String = If(String.IsNullOrEmpty(value.CCC), "", value.CCC?.Trim())
    '                Dim cccAnterior As String = If(String.IsNullOrEmpty(pedido.ccc), "", pedido.ccc?.Trim())
    '
    '                ' Solo logear y actualizar si el CCC realmente cambió de valor
    '                If cccAnterior <> cccNuevo Then
    '                    pedido.ccc = value.CCC
    '                    Debug.WriteLine($"[CCC] ✋ Usuario cambió CCC manualmente:")
    '                    Debug.WriteLine($"      Pedido #{pedido.numero}")
    '                    Debug.WriteLine($"      CCC anterior: {If(String.IsNullOrEmpty(cccAnterior), "EMPTY", cccAnterior)}")
    '                    Debug.WriteLine($"      CCC nuevo: {If(String.IsNullOrEmpty(cccNuevo), "EMPTY", cccNuevo)}")
    '                    Debug.WriteLine($"      Contacto seleccionado: {value.Contacto}")
    '                Else
    '                    ' El valor no cambió, solo actualizar silenciosamente
    '                    pedido.ccc = value.CCC
    '                End If
    '            End If
    '        End If
    '    End Set
    'End Property

    Public ReadOnly Property EstaCreandoPedido As Boolean
        Get
            Return Not IsNothing(pedido) AndAlso pedido.numero = 0
        End Get
    End Property

    ' Carlos 04/12/25: Snapshot del pedido guardado para detectar cambios sin guardar (Issue #254)
    Private _snapshotPedidoGuardado As PedidoVentaDTO

    ''' <summary>
    ''' Indica si el pedido tiene cambios sin guardar.
    ''' True si: es un pedido nuevo (numero=0) O si los datos actuales difieren del último guardado.
    ''' </summary>
    Public ReadOnly Property TieneCambiosSinGuardar As Boolean
        Get
            If IsNothing(pedido) Then Return False
            ' Pedido nuevo sin guardar
            If EstaCreandoPedido Then Return True
            ' Incidencia 1505: la línea del cupón añadida y sin guardar (la foto no compara las líneas)
            If HayCuponSinGuardar Then Return True
            ' Pedido existente: comparar con snapshot
            If IsNothing(_snapshotPedidoGuardado) Then Return False
            Return Not pedido.Model.Equals(_snapshotPedidoGuardado)
        End Get
    End Property

    Private _fechaEntrega As Date
    Public Property fechaEntrega As Date
        Get
            Return _fechaEntrega
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaEntrega, value)
            If estaActualizarFechaActivo Then
                cmdCambiarFechaEntrega.Execute(Nothing)
                OnPropertyChanged(NameOf(pedido))
            End If
        End Set
    End Property

#Region "Issue #51: Fechas de entrega individuales por línea"
    ''' <summary>
    ''' Indica si se usan fechas de entrega individuales por línea en lugar de una fecha global.
    ''' Se activa automáticamente para la serie CV (Cursos).
    ''' </summary>
    Private _usarFechasIndividuales As Boolean = False
    Public Property UsarFechasIndividuales As Boolean
        Get
            Return _usarFechasIndividuales
        End Get
        Set(value As Boolean)
            If SetProperty(_usarFechasIndividuales, value) Then
                OnPropertyChanged(NameOf(MostrarFechaEntregaGlobal))
            End If
        End Set
    End Property

    ''' <summary>
    ''' Indica si se debe mostrar el DatePicker de fecha de entrega global.
    ''' Se oculta cuando UsarFechasIndividuales está activo.
    ''' </summary>
    Public ReadOnly Property MostrarFechaEntregaGlobal As Boolean
        Get
            Return Not UsarFechasIndividuales
        End Get
    End Property

    ''' <summary>
    ''' Comprueba si las líneas del pedido tienen fechas de entrega diferentes.
    ''' Se usa para activar automáticamente el modo de fechas individuales al cargar un pedido.
    ''' </summary>
    Private Function TieneFechasEntregaDiferentes() As Boolean
        If IsNothing(pedido) OrElse IsNothing(pedido.Lineas) OrElse pedido.Lineas.Count < 2 Then
            Return False
        End If

        Dim lineasConFecha = pedido.Lineas.Where(Function(l) l.fechaEntrega <> Date.MinValue).ToList()
        If lineasConFecha.Count < 2 Then
            Return False
        End If

        Dim primeraFecha = lineasConFecha.First().fechaEntrega.Date
        Return lineasConFecha.Any(Function(l) l.fechaEntrega.Date <> primeraFecha)
    End Function
#End Region

    Private _formaVentaUsuario As String
    Public Property FormaVentaUsuario As String
        Get
            Return _formaVentaUsuario
        End Get
        Set(value As String)
            Dim unused = SetProperty(_formaVentaUsuario, value)
        End Set
    End Property

    Private _papelConMembrete As Boolean = False
    Public Property PapelConMembrete As Boolean
        Get
            Return _papelConMembrete
        End Get
        Set(value As Boolean)
            If SetProperty(_papelConMembrete, value) Then
                ' Guardar preferencia del usuario (sync porque estamos en un setter)
                configuracion.GuardarParametroSync(
                    Constantes.Empresas.EMPRESA_DEFECTO,
                    Parametros.Claves.PedidoVentaPapelMembrete,
                    value.ToString())
            End If
        End Set
    End Property

    Private _mostrarImagenes As Boolean = False
    Public Property MostrarImagenes As Boolean
        Get
            Return _mostrarImagenes
        End Get
        Set(value As Boolean)
            If SetProperty(_mostrarImagenes, value) Then
                configuracion.GuardarParametroSync(
                    Constantes.Empresas.EMPRESA_DEFECTO,
                    Parametros.Claves.PedidoVentaMostrarImagenes,
                    value.ToString())
            End If
        End Set
    End Property

#Region "Sugerencia 1565: cuadro de datos de la línea plegable"
    Private _datosLineaPlegados As Boolean = False
    ''' <summary>
    ''' Sugerencia 1565: el cuadro de datos de la línea (pestaña Líneas) va plegado y la rejilla ocupa todo el ancho. Se recuerda
    ''' por usuario en <see cref="Parametros.Claves.PedidoVentaDatosLineaPlegados"/>. Por defecto, desplegado como siempre.
    ''' </summary>
    Public Property DatosLineaPlegados As Boolean
        Get
            Return _datosLineaPlegados
        End Get
        Set(value As Boolean)
            If SetProperty(_datosLineaPlegados, value) Then
                OnPropertyChanged(NameOf(TextoPlegarDatosLinea))
                OnPropertyChanged(NameOf(TooltipPlegarDatosLinea))
                GuardarPreferenciaDatosLineaPlegados(value)
            End If
        End Set
    End Property

    Public ReadOnly Property TextoPlegarDatosLinea As String
        Get
            Return If(_datosLineaPlegados, "◂", "▸")
        End Get
    End Property

    Public ReadOnly Property TooltipPlegarDatosLinea As String
        Get
            Return If(_datosLineaPlegados, "Mostrar los datos de la línea", "Ocultar los datos de la línea")
        End Get
    End Property

    ''' <summary>"1" = plegado. Sin fila, otro valor o si no se puede leer: desplegado. Nunca lanza (Async Sub).</summary>
    Friend Async Sub CargarPreferenciaDatosLineaPlegados()
        Try
            Dim valor = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PedidoVentaDatosLineaPlegados)
            ' Sin pasar por el setter: leer la preferencia no la vuelve a guardar
            If SetProperty(_datosLineaPlegados, valor?.Trim() = "1", NameOf(DatosLineaPlegados)) Then
                OnPropertyChanged(NameOf(TextoPlegarDatosLinea))
                OnPropertyChanged(NameOf(TooltipPlegarDatosLinea))
            End If
        Catch
            ' Sin preferencia, desplegado
        End Try
    End Sub

    Private Async Sub GuardarPreferenciaDatosLineaPlegados(plegados As Boolean)
        Try
            Await configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PedidoVentaDatosLineaPlegados, If(plegados, "1", "0"))
        Catch
            ' Es una comodidad: si no se puede guardar, la próxima vez sale como estaba
        End Try
    End Sub
#End Region

    Private _lineaActual As LineaPedidoVentaWrapper
    Public Property lineaActual As LineaPedidoVentaWrapper
        Get
            Return _lineaActual
        End Get
        Set(value As LineaPedidoVentaWrapper)
            Dim cambiada As Boolean = SetProperty(_lineaActual, value)
            OnPropertyChanged(NameOf(pedido))
            ImprimirFacturaCommand?.NotifyCanExecuteChanged()
            ImprimirFacturaDirectoCommand.NotifyCanExecuteChanged()
            EnviarFacturaPorCorreoCommand?.NotifyCanExecuteChanged() ' Nesto#563
            EnviarFacturaPorWhatsAppCommand?.NotifyCanExecuteChanged() ' Nesto#570
            ImprimirAlbaranCommand?.NotifyCanExecuteChanged()
            ImprimirAlbaranDirectoCommand.NotifyCanExecuteChanged()
            PonerSuPedidoFacturaCommand?.NotifyCanExecuteChanged() ' Nesto#562
            DescargarFacturaeCommand?.NotifyCanExecuteChanged() ' Nesto#652
            If cambiada Then
                ActualizarUltimasVentasAbonoLineaActual() ' Sugerencia 1660
            End If
        End Set
    End Property

    ''' <summary>Nesto#522: los bultos del packing de Ariadna con su foto (ver, descargar, copiar el enlace para el cliente).</summary>
    Public ReadOnly Property BultosPedido As ControlesUsuario.BultosPedido.BultosPedidoViewModel

    Private _listaEnlacesSeguimiento As List(Of EnvioAgenciaDTO)
    Public Property ListaEnlacesSeguimiento As List(Of EnvioAgenciaDTO)
        Get
            Return _listaEnlacesSeguimiento
        End Get
        Set(value As List(Of EnvioAgenciaDTO))
            If SetProperty(_listaEnlacesSeguimiento, value) Then
                Dim unusedDevueltos = CargarDevueltosDelPedidoAsync() ' Sugerencia 1356: nunca lanza
                OnPropertyChanged(NameOf(AvisoEntregaIncompleta))
                OnPropertyChanged(NameOf(HayEntregaIncompleta))
            End If
        End Set
    End Property

    ''' <summary>
    ''' NestoAPI#880: los envíos del pedido entregados con algún bulto de menos, en una línea cada uno («Envío 251099: entregado con
    ''' 4 de 5 bultos. Falta RP251099-5»). Nothing si no hay ninguno (el bloque no se ve).
    ''' </summary>
    Public ReadOnly Property AvisoEntregaIncompleta As String
        Get
            Return TextoEntregaIncompleta(ListaEnlacesSeguimiento)
        End Get
    End Property

    Public ReadOnly Property HayEntregaIncompleta As Boolean
        Get
            Return AvisoEntregaIncompleta IsNot Nothing
        End Get
    End Property

    Friend Shared Function TextoEntregaIncompleta(envios As IEnumerable(Of EnvioAgenciaDTO)) As String
        If envios Is Nothing Then
            Return Nothing
        End If
        Const PREFIJO As String = "Entregado (reparto propio): "
        Dim lineas = envios.Where(Function(e) e IsNot Nothing AndAlso e.EntregaIncompleta).Select(
            Function(e)
                Dim detalle As String = If(e.DetalleEntregaIncompleta, String.Empty).Trim()
                If detalle.StartsWith(PREFIJO, StringComparison.Ordinal) Then
                    detalle = detalle.Substring(PREFIJO.Length)
                End If
                Return $"Envío {e.Numero}: entregado con {detalle}"
            End Function).ToList()
        Return If(lineas.Count = 0, Nothing, String.Join(Environment.NewLine, lineas))
    End Function

    Private _recogerProducto As Boolean
    Public Property RecogerProducto As Boolean
        Get
            Return _recogerProducto
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_recogerProducto, value)
        End Set
    End Property

#Region "Nesto#503: Recoge en tienda"

    ''' <summary>El almacén de las líneas vivas del pedido (Nothing si no hay o son de varios).</summary>
    Private ReadOnly Property AlmacenRecogeEnTienda As String
        Get
            Return RecogeEnTiendaReglas.AlmacenDelPedido(pedido?.Model?.Lineas)
        End Get
    End Property

    ''' <summary>
    ''' Nesto#503: solo al modificar un pedido de Algete, Alcobendas o Reina. Incidencia 1790 (29/12/26): también en una nota de entrega con
    ''' algo por entregar (no en las de recogida): la API ya admite cambiar cómo se entrega.
    ''' </summary>
    Public ReadOnly Property RecogeEnTiendaVisible As Boolean
        Get
            Return pedido?.Model IsNot Nothing AndAlso pedido.numero > 0 AndAlso Not EsNotaRecogida AndAlso
                RecogeEnTiendaReglas.AlmacenPermiteRecoger(AlmacenRecogeEnTienda)
        End Get
    End Property

    ''' <summary>Nesto#503: en Algete y sin picking, albarán ni factura (en Alcobendas y Reina se recoge siempre).</summary>
    Public ReadOnly Property PuedeCambiarRecogeEnTienda As Boolean
        Get
            Return RecogeEnTiendaVisible AndAlso Not RecogeEnTiendaReglas.AlmacenObligaARecoger(AlmacenRecogeEnTienda) AndAlso
                RecogeEnTiendaReglas.SePuedeCambiar(RecogeEnTiendaReglas.PorEntregar(pedido.Model.Lineas, EsNotaEntrega))
        End Get
    End Property

    Public ReadOnly Property AyudaRecogeEnTienda As String
        Get
            If RecogeEnTiendaReglas.AlmacenObligaARecoger(AlmacenRecogeEnTienda) Then
                Return If(EsNotaEntrega, RecogeEnTiendaReglas.AYUDA_FIJA_NOTA, RecogeEnTiendaReglas.AYUDA_FIJA)
            End If
            If Not PuedeCambiarRecogeEnTienda Then
                Return RecogeEnTiendaReglas.AYUDA_BLOQUEADA
            End If
            Return If(EsNotaEntrega, RecogeEnTiendaReglas.AYUDA_NOTA, RecogeEnTiendaReglas.AYUDA & " Se aplica al guardar el pedido.")
        End Get
    End Property

    ''' <summary>
    ''' Nesto#503: la casilla. Lee lo que trae la API (o, si no lo trae, la ruta); al tocarla se apunta para mandarla en el PUT, que
    ''' cambia la ruta y los portes y la comisión. Tras guardar se vuelve a leer el pedido.
    ''' </summary>
    Public Property RecogeEnTienda As Boolean
        Get
            Dim modelo = pedido?.Model
            If modelo Is Nothing Then
                Return False
            End If
            ' Lo marcado (o lo que trajo la API) manda; si la API no lo trae (versión vieja), la ruta
            Dim marcado As Boolean = If(modelo.RecogeEnTienda, RecogeEnTiendaReglas.EsRutaDeRecogida(modelo.ruta))
            Return RecogeEnTiendaReglas.Efectivo(AlmacenRecogeEnTienda, True, marcado, modelo.ruta)
        End Get
        Set(value As Boolean)
            Dim modelo = pedido?.Model
            If modelo Is Nothing OrElse Not PuedeCambiarRecogeEnTienda OrElse value = RecogeEnTienda Then
                OnPropertyChanged(NameOf(RecogeEnTienda))
                Return
            End If
            modelo.RecogeEnTienda = value
            modelo.RecogeEnTiendaTocado = True
            OnPropertyChanged(NameOf(RecogeEnTienda))
            AplicarRecogidaAFechaEntrega() ' Novedad 1745: el texto de la fecha sigue a la casilla aunque no se haya guardado
        End Set
    End Property

    Private Sub NotificarRecogeEnTienda()
        ' En Alcobendas y Reina se recoge siempre: lo que se hubiera tocado en Algete ya no se manda (desmarcado daría 400)
        If pedido?.Model IsNot Nothing AndAlso RecogeEnTiendaReglas.AlmacenObligaARecoger(AlmacenRecogeEnTienda) Then
            pedido.Model.RecogeEnTiendaTocado = False
        End If
        OnPropertyChanged(NameOf(RecogeEnTiendaVisible))
        OnPropertyChanged(NameOf(PuedeCambiarRecogeEnTienda))
        OnPropertyChanged(NameOf(AyudaRecogeEnTienda))
        OnPropertyChanged(NameOf(RecogeEnTienda))
        AplicarRecogidaAFechaEntrega()
    End Sub

    ''' <summary>
    ''' Novedad 1745 (Sancho, 21/12/26): con «Recoge en tienda» marcada, el pie no dice «Se entrega a la agencia» sino «Listo para
    ''' recoger en Algete …» (LA regla está en TextosFechaEntregaAgencia). Manda lo que enseña la casilla; sin casilla, la API.
    ''' </summary>
    Private Sub AplicarRecogidaAFechaEntrega()
        FechaEntregaAgencia.CambiarRecogida(If(RecogeEnTiendaVisible, CType(RecogeEnTienda, Boolean?), Nothing), AlmacenRecogeEnTienda)
    End Sub

    ''' <summary>
    ''' Nesto#503: si la API rechaza el cambio (400 «… «Recoge en tienda» …», que se enseña tal cual), la casilla vuelve a lo
    ''' guardado para no volver a mandarlo.
    ''' </summary>
    Friend Sub DeshacerRecogeEnTiendaSiLoRechaza(mensaje As String)
        Dim modelo = pedido?.Model
        ' Incidencia 1790: en una nota no se deshace: el usuario corrige lo demás y, si la casilla volviera sola, se guardaría «Recoge en Algete»
        If modelo Is Nothing OrElse Not modelo.RecogeEnTiendaTocado OrElse modelo.notaEntrega OrElse
            If(mensaje, String.Empty).IndexOf("Recoge en tienda", StringComparison.OrdinalIgnoreCase) < 0 Then
            Return
        End If
        modelo.RecogeEnTiendaTocado = False
        modelo.RecogeEnTienda = If(_snapshotPedidoGuardado?.RecogeEnTienda, RecogeEnTiendaReglas.EsRutaDeRecogida(modelo.ruta))
        OnPropertyChanged(NameOf(RecogeEnTienda))
    End Sub

#End Region

    Public Shared Function TieneEtiquetaRecogida(envios As List(Of EnvioAgenciaDTO)) As Boolean
        If envios Is Nothing Then Return False
        Return envios.Any(Function(e) e.Retorno > 0)
    End Function

    Public ReadOnly Property mostrarAceptarPresupuesto()
        Get
            Return (Not IsNothing(pedido)) AndAlso pedido.EsPresupuesto
        End Get
    End Property

    Private _pedido As PedidoVentaWrapper
    Public Property pedido As PedidoVentaWrapper
        Get
            Return _pedido
        End Get
        Set(ByVal value As PedidoVentaWrapper)
            If IsNothing(value) OrElse _pedido?.Equals(value) Then
                Return
            End If
            If Not IsNothing(_pedido) Then
                RemoveHandler _pedido.IvaCambiado, AddressOf OnIvaCambiado
                RemoveHandler _pedido.PeriodoFacturacionCambiado, AddressOf OnPeriodoFacturacionCambiado
                RemoveHandler _pedido.PropertyChanged, AddressOf OnPedidoPropertyChanged ' Carlos 09/12/25: Issue #245
            End If
            Dim unused = SetProperty(_pedido, value)
            ComprobadorSustitucion?.Olvidar() ' NestoAPI#581: en otro pedido se vuelve a avisar de todo
            ReiniciarPagarTodo() ' Novedad 1564: en otro pedido se vuelve a elegir cómo se sirve lo que falta
            If _abonoRecogida IsNot Nothing AndAlso (value Is Nothing OrElse value.numero <> _abonoRecogida.Pedido) Then
                _abonoRecogida = Nothing ' Nesto#581 (revisión 30/10/26): el modo abono solo vale para el pedido del abono; en otro, las líneas nacen en positivo
                NotificarCambioAbonoRecogida()
            End If
            If Not IsNothing(_pedido) Then
                _modoServicioPrevio = _pedido.ModoServicio ' Nesto#476
                ReiniciarModosPermitidos() ' Nesto#484: pedido nuevo en pantalla, se pregunta de nuevo
                ReiniciarModosFacturacionPermitidos() ' Nesto#493
                Dim unusedFecha = CargarFechaEntregaAgenciaAsync() ' NestoAPI#606: sin esperar, la carga sigue
                Dim unusedCheque = CargarChequeRegaloAsync() ' NestoAPI#593 (c5): sin esperar, la carga sigue
                Dim unusedCupon = CargarCuponAsync() ' Nesto#518: sin esperar, la carga sigue
                ProponerRegaloBienvenida() ' NestoAPI#912: otro pedido en pantalla; solo propone en uno nuevo con cliente
                CargarAvisoNifCliente() ' Retención por NIF incorrecto (16/12/26): sin esperar, no lanza
                Dim unusedSuPedido = CargarSuPedidoObligatorioAsync() ' Nesto#562: sin esperar, no lanza
                Dim unusedBultos = BultosPedido?.Cargar(_pedido.empresa, _pedido.numero) ' Nesto#522: sin esperar, no lanza
                Dim unusedRetencionFalta = CargarRetencionPorFaltaAsync() ' NestoAPI#858: sin esperar, no lanza
                Dim unusedPagoAPlazos = CargarPagoAPlazosAsync() ' Nesto#640: sin esperar, no lanza
                Dim unusedContactoCobro = RellenarContactoCobroTarjetaAsync() ' Sugerencia 1554: sin esperar, no lanza
                AddHandler _pedido.IvaCambiado, AddressOf OnIvaCambiado
                AddHandler _pedido.PeriodoFacturacionCambiado, AddressOf OnPeriodoFacturacionCambiado
                AddHandler _pedido.PropertyChanged, AddressOf OnPedidoPropertyChanged ' Carlos 09/12/25: Issue #245
            End If
            messenger.Send(New PedidoModificadoMensaje(pedido.Model, esCarga:=True)) ' Nesto#588: solo cargado, no modificado
            estaActualizarFechaActivo = False
            Dim linea As LineaPedidoVentaDTO = pedido.Model.Lineas.FirstOrDefault(Function(l) l.estado >= -1 And l.estado <= 1)
            If Not IsNothing(linea) AndAlso Not IsNothing(linea.fechaEntrega) Then
                fechaEntrega = linea.fechaEntrega
            End If
            ' Issue #51: Detectar si hay fechas de entrega diferentes en las líneas
            UsarFechasIndividuales = TieneFechasEntregaDiferentes() OrElse EsSerieCursos
            estaActualizarFechaActivo = True
            vendedorPorGrupo = pedido.VendedoresGrupoProducto?.FirstOrDefault
            If IsNothing(vendedorPorGrupo) Then
                vendedorPorGrupo = New VendedorGrupoProductoDTO With {
                    .vendedor = Nothing,
                    .grupoProducto = "PEL" 'lo ponemos así porque el programa está puesto solo para peluquería. Sería fácil modificarlo para más grupos
                }
                pedido.VendedoresGrupoProducto.Add(vendedorPorGrupo)
            End If
            OnPropertyChanged(NameOf(mostrarAceptarPresupuesto))
            OnPropertyChanged(NameOf(EstaCreandoPedido))
            OnPropertyChanged(NameOf(TextoBotonGuardar))
            OnPropertyChanged(NameOf(EsSerieCursos))
            OnPropertyChanged(NameOf(HayLineasEditables))
            OnPropertyChanged(NameOf(PuedeEditarSelectoresLinea))
            OnPropertyChanged(NameOf(PuedeEditarSelectorAlmacen)) ' Nesto#510
            NotificarRecogeEnTienda() ' Nesto#503
            OnPropertyChanged(NameOf(MostrarBotonesFacturacion)) ' Nesto#413: depende de las líneas del pedido
            Dim unused2 = CargarInfoPortes()
            InicializarFormaVentaParaLineas()
            InicializarAlmacenParaLineas() ' Carlos 09/12/25: Issue #253/#52
            AceptarPresupuestoCommand.NotifyCanExecuteChanged()
            PasarAPresupuestoCommand.NotifyCanExecuteChanged()
            BorrarPedidoCommand?.NotifyCanExecuteChanged() ' Novedades 1283
            DescargarPresupuestoCommand.NotifyCanExecuteChanged()
            OnPropertyChanged(NameOf(TieneDocumentosDescargables)) ' 25/11/26: pedidos sin IVA
            ImprimirFacturaCommand?.NotifyCanExecuteChanged()
            ImprimirAlbaranCommand?.NotifyCanExecuteChanged()
            EnviarFacturaPorCorreoCommand?.NotifyCanExecuteChanged()
            EnviarFacturaPorWhatsAppCommand?.NotifyCanExecuteChanged()
            EnviarPedidoPorCorreoCommand?.NotifyCanExecuteChanged() ' Nesto#563
            EnviarPedidoPorWhatsAppCommand?.NotifyCanExecuteChanged() ' Nesto#570
            EnviarValoradoAFacturacionCommand?.NotifyCanExecuteChanged() ' Incidencia 1534
            CopiarAlPortapapelesCommand.NotifyCanExecuteChanged() ' Nesto#385
            CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
            CrearFacturaVentaCommand.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
            NotificarFacturarLoServido() ' Carlos 01/12/26
            NotificarSaleHoy() ' Carlos 30/12/26
            ' Nesto#496: otro pedido en pantalla, el panel de cambio de cliente empieza cerrado
            MostrarCambioCliente = False
            OnPropertyChanged(NameOf(PuedeCambiarCliente))
            OnPropertyChanged(NameOf(HayPedidoParaCambiarCliente))
            OnPropertyChanged(NameOf(ToolTipCambiarCliente))
            AbrirCambioClienteCommand?.NotifyCanExecuteChanged()
            NotificarCambioRetencion() ' NestoAPI#698
            NotificarCambioDatosTransferencia() ' Sugerencia 396
            InicializarCabeceraNota() ' Nesto#579
            NotificarCambioAbonoRecogida() ' Nesto#581: otro pedido en pantalla, otro modo
        End Set
    End Property

    Private _plazoNoPermitido As Boolean
    ''' <summary>
    ''' True cuando el plazo guardado del pedido ya no está permitido al cliente
    ''' (cartera vencida, impagados, etc.). Bindeado al SelectorPlazosPago. Se usa
    ''' para resaltar la pestaña Pago y pedir confirmación antes de facturar
    ''' (Issue #254 - caso real pedido 917768).
    ''' </summary>
    Public Property PlazoNoPermitido As Boolean
        Get
            Return _plazoNoPermitido
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_plazoNoPermitido, value)
        End Set
    End Property

    Private _plazoPagoCompleto As PlazosPago
    Public Property PlazoPagoCompleto As PlazosPago
        Get
            Return _plazoPagoCompleto
        End Get
        Set(value As PlazosPago)
            ' Carlos 15/12/25: Guardar si es primera asignación (carga inicial) para no recalcular vencimiento
            Dim esPrimeraAsignacion = IsNothing(_plazoPagoCompleto)
            If SetProperty(_plazoPagoCompleto, value) Then
                ' Sugerencia 1686: con los datos de los plazos se sabe si tienen entrada (transferencia y enlace de pago)
                NotificarCambioDatosTransferencia()
                Dim unusedImporte = ProponerImporteCobroAsync()
                If IsNothing(PlazoPagoCompleto) Then
                    Return
                End If
                ' Carlos 15/12/25: Solo recalcular vencimiento si:
                ' - Es pedido nuevo (EstaCreandoPedido), O
                ' - El usuario cambió el plazo manualmente (no es primera carga)
                ' Esto evita sobrescribir el vencimiento guardado al cargar pedidos existentes (Issue #254)
                If EstaCreandoPedido OrElse Not esPrimeraAsignacion Then
                    pedido.primerVencimiento = pedido.fecha.Value
                    If PlazoPagoCompleto.diasPrimerPlazo <> 0 Then
                        pedido.primerVencimiento = pedido.primerVencimiento.Value.AddDays(PlazoPagoCompleto.diasPrimerPlazo)
                    End If
                    If PlazoPagoCompleto.mesesPrimerPlazo <> 0 Then
                        pedido.primerVencimiento = pedido.primerVencimiento.Value.AddMonths(PlazoPagoCompleto.mesesPrimerPlazo)
                    End If
                End If
            End If
        End Set
    End Property

#Region "Selector Forma de Venta (Issue #252)"

    ''' <summary>
    ''' Indica si el pedido es de la serie CV (Cursos) para mostrar el selector de forma de venta.
    ''' </summary>
    Public ReadOnly Property EsSerieCursos As Boolean
        Get
            Return Not IsNothing(pedido) AndAlso
                   Not String.IsNullOrEmpty(pedido.serie) AndAlso
                   pedido.serie.Trim().Equals(Constantes.Series.SERIE_CURSOS, StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    ''' <summary>
    ''' Indica si hay líneas editables (no albaraneadas ni facturadas) en el pedido.
    ''' Carlos 09/12/25: Usado para deshabilitar selectores cuando todo está facturado.
    ''' </summary>
    Public ReadOnly Property HayLineasEditables As Boolean
        Get
            Return Not IsNothing(pedido) AndAlso
                   Not IsNothing(pedido.Model.Lineas) AndAlso
                   pedido.Model.Lineas.Any(Function(l) Not l.estaAlbaraneada)
        End Get
    End Property

    ''' <summary>
    ''' Indica si los selectores de FormaVenta y Almacén deben estar habilitados.
    ''' Carlos 09/12/25: Combina EsSerieCursos Y HayLineasEditables.
    ''' Los selectores se habilitan solo si:
    ''' - Es serie CV (Cursos)
    ''' - Hay al menos una línea que no esté albaraneada/facturada
    ''' </summary>
    Public ReadOnly Property PuedeEditarSelectoresLinea As Boolean
        Get
            Return EsSerieCursos AndAlso HayLineasEditables
        End Get
    End Property

    Private _formaVentaSeleccionadaParaLineas As String
    ''' <summary>
    ''' Forma de venta seleccionada para aplicar a todas las líneas del pedido.
    ''' </summary>
    Public Property FormaVentaSeleccionadaParaLineas As String
        Get
            Return _formaVentaSeleccionadaParaLineas
        End Get
        Set(value As String)
            If SetProperty(_formaVentaSeleccionadaParaLineas, value) AndAlso Not String.IsNullOrEmpty(value) AndAlso value <> VALOR_VARIOS Then
                AplicarFormaVentaALineas(value)
            End If
        End Set
    End Property

    ''' <summary>
    ''' Aplica la forma de venta seleccionada a todas las líneas editables del pedido.
    ''' Carlos 09/12/25: Bug fix - No modifica líneas albaraneadas o facturadas (estado >= 2).
    ''' </summary>
    Private Sub AplicarFormaVentaALineas(formaVenta As String)
        If IsNothing(pedido) OrElse IsNothing(pedido.Model.Lineas) Then
            Return
        End If

        For Each linea In pedido.Model.Lineas
            ' Solo modificar líneas que no estén albaraneadas ni facturadas
            If Not linea.estaAlbaraneada Then
                linea.formaVenta = formaVenta
            End If
        Next

        OnPropertyChanged(NameOf(pedido))
    End Sub

    ''' <summary>
    ''' Inicializa la forma de venta para líneas basándose en las líneas del pedido.
    ''' Si todas las líneas tienen la misma forma de venta, la selecciona.
    ''' Si hay diferentes, muestra "VARIOS".
    ''' Carlos 09/12/25: Mejorado para detectar valores diferentes y usar valor por defecto.
    ''' Carlos 09/12/25: Siempre inicializa para mostrar valores (selector visible siempre, editable solo en CV).
    ''' </summary>
    Private Sub InicializarFormaVentaParaLineas()
        Debug.WriteLine($"[DetallePedidoVM] InicializarFormaVentaParaLineas - EsSerieCursos={EsSerieCursos}, Serie={pedido?.serie}")

        If IsNothing(pedido) OrElse IsNothing(pedido.Model.Lineas) OrElse Not pedido.Model.Lineas.Any() Then
            Debug.WriteLine($"[DetallePedidoVM] InicializarFormaVentaParaLineas - Sin líneas, usando defecto: '{FormaVentaUsuario}'")
            _formaVentaSeleccionadaParaLineas = FormaVentaUsuario
            OnPropertyChanged(NameOf(FormaVentaSeleccionadaParaLineas))
            Return
        End If

        ' Obtener todas las formas de venta distintas (no nulas ni vacías)
        Dim formasVentaDistintas = pedido.Model.Lineas _
            .Where(Function(l) Not String.IsNullOrWhiteSpace(l.formaVenta)) _
            .Select(Function(l) l.formaVenta.Trim()) _
            .Distinct() _
            .ToList()

        Debug.WriteLine($"[DetallePedidoVM] InicializarFormaVentaParaLineas - {formasVentaDistintas.Count} formas distintas: {String.Join(", ", formasVentaDistintas)}")

        If formasVentaDistintas.Count = 0 Then
            ' No hay formas de venta definidas en las líneas - usar valor por defecto
            _formaVentaSeleccionadaParaLineas = FormaVentaUsuario
        ElseIf formasVentaDistintas.Count = 1 Then
            ' Todas las líneas tienen la misma forma de venta
            _formaVentaSeleccionadaParaLineas = formasVentaDistintas.First()
        Else
            ' Hay diferentes formas de venta - mostrar valor especial
            _formaVentaSeleccionadaParaLineas = VALOR_VARIOS
        End If

        Debug.WriteLine($"[DetallePedidoVM] InicializarFormaVentaParaLineas - Resultado: '{_formaVentaSeleccionadaParaLineas}'")
        OnPropertyChanged(NameOf(FormaVentaSeleccionadaParaLineas))
    End Sub

#End Region

#Region "Selector Almacén (Issue #253/#52)"

    Private _almacenSeleccionadoParaLineas As String
    ''' <summary>
    ''' Almacén seleccionado para aplicar a las líneas con productos ficticios.
    ''' Carlos 09/12/25: Issue #253/#52
    ''' </summary>
    Public Property AlmacenSeleccionadoParaLineas As String
        Get
            Return _almacenSeleccionadoParaLineas
        End Get
        Set(value As String)
            Dim anterior As String = _almacenSeleccionadoParaLineas
            If SetProperty(_almacenSeleccionadoParaLineas, value) AndAlso Not String.IsNullOrEmpty(value) AndAlso value <> VALOR_VARIOS Then
                ' Nesto#510: antes de aplicarlo, avisar si hay stock viajando hacia el almacén actual de las líneas
                CambioAlmacenEnCurso = ConfirmarYAplicarAlmacenAsync(anterior, value)
            End If
        End Set
    End Property

    ''' <summary>Nesto#510: el último cambio de almacén lanzado desde el selector (para esperarlo en los tests).</summary>
    Friend Property CambioAlmacenEnCurso As Task = Task.CompletedTask

    ''' <summary>
    ''' Nesto#510 (sugerencia 508): el almacén del pedido entero se puede cambiar en cualquier serie cuando no hay nada que
    ''' lo impida: todas las líneas de producto pendientes, en curso o en presupuesto, sin picking, sin albarán ni factura.
    ''' La nota de entrega, el picking en curso y la etiqueta de agencia viva los revalida el servidor al guardar (400 con el
    ''' motivo). Sin líneas de producto solo en la serie de cursos, donde las líneas nuevas toman el almacén del selector.
    ''' La forma de venta sigue siendo solo de cursos (<see cref="PuedeEditarSelectoresLinea"/>).
    ''' </summary>
    Public ReadOnly Property PuedeEditarSelectorAlmacen As Boolean
        Get
            If EsNotaRecogida Then
                Return False ' Incidencia 1790: la API solo cambia el almacén de las notas de entrega
            End If
            Return PuedeCambiarseAlmacen(RecogeEnTiendaReglas.PorEntregar(pedido?.Model?.Lineas, EsNotaEntrega), EsSerieCursos AndAlso Not EsNotaEntrega)
        End Get
    End Property

    Friend Shared Function PuedeCambiarseAlmacen(lineas As IEnumerable(Of LineaPedidoVentaDTO), esSerieCursos As Boolean) As Boolean
        If IsNothing(lineas) Then
            Return False
        End If
        Dim deProducto = lineas.Where(Function(l) l.tipoLinea = 1).ToList()
        If Not deProducto.Any() Then
            Return esSerieCursos
        End If
        Return deProducto.All(Function(l) l.estado <= 1 AndAlso l.estado <> -2 AndAlso l.picking = 0 AndAlso
                                          Not l.Albaran.HasValue AndAlso String.IsNullOrWhiteSpace(l.Factura))
    End Function

    ''' <summary>
    ''' Nesto#510: pregunta si hay unidades de los productos del pedido viajando hacia el almacén ACTUAL de las líneas (una
    ''' reposición pendiente de recibir o en preparación, que puede ser justo para este pedido). Si el usuario no confirma, el
    ''' selector vuelve al almacén anterior y las líneas no se tocan. Si la consulta falla, se aplica igual: es un aviso.
    ''' </summary>
    Private Async Function ConfirmarYAplicarAlmacenAsync(anterior As String, nuevo As String) As Task
        Dim lineas = pedido?.Model?.Lineas
        If IsNothing(lineas) Then
            Return
        End If
        Dim editables = RecogeEnTiendaReglas.PorEntregar(lineas, EsNotaEntrega).Where(Function(l) Not l.estaAlbaraneada).ToList()
        Dim almacenesActuales = editables.Where(Function(l) Not String.IsNullOrWhiteSpace(l.almacen)) _
            .Select(Function(l) l.almacen.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim productos = editables.Where(Function(l) l.tipoLinea = 1 AndAlso Not String.IsNullOrWhiteSpace(l.Producto) AndAlso
                                                    Not String.Equals(l.almacen?.Trim(), nuevo.Trim(), StringComparison.OrdinalIgnoreCase)) _
            .Select(Function(l) l.Producto.Trim()).Distinct().ToList()

        If almacenesActuales.Count = 1 AndAlso productos.Any() AndAlso
           Not String.Equals(almacenesActuales(0), nuevo.Trim(), StringComparison.OrdinalIgnoreCase) Then
            Dim enTransito As List(Of ProductoEnTransito) = Nothing
            Try
                enTransito = Await servicio.LeerEnTransito(pedido.empresa, almacenesActuales(0), productos)
            Catch ex As Exception
                Debug.WriteLine($"[DetallePedidoVM] Nesto#510: no se ha podido leer lo que está en tránsito: {ex.Message}")
            End Try
            If enTransito IsNot Nothing AndAlso enTransito.Any() Then
                Dim confirmado As Boolean = Await dialogService.ShowConfirmationAsync("Cambiar almacén",
                    TextoAvisoEnTransito(enTransito, almacenesActuales(0)))
                If Not confirmado Then
                    _almacenSeleccionadoParaLineas = anterior
                    OnPropertyChanged(NameOf(AlmacenSeleccionadoParaLineas))
                    Return
                End If
            End If
        End If

        AplicarAlmacenALineas(nuevo)
        NotificarRecogeEnTienda() ' Nesto#503: de Algete a Alcobendas la casilla pasa a fija
    End Function

    ''' <summary>Nesto#510: «Hay 4 unidades de 45146 en la reposición 80885 que viajan a Alcobendas, puede que para este pedido.»</summary>
    Friend Shared Function TextoAvisoEnTransito(enTransito As IEnumerable(Of ProductoEnTransito), almacen As String) As String
        Dim nombreAlmacen As String = If(Constantes.Sedes.ListaSedes.FirstOrDefault(
            Function(s) String.Equals(s.Codigo, almacen?.Trim(), StringComparison.OrdinalIgnoreCase))?.Nombre, almacen?.Trim())
        Dim texto As New StringBuilder()
        For Each fila In enTransito
            Dim unidades As String = If(fila.Unidades = 1, "1 unidad", $"{fila.Unidades} unidades")
            Dim viajan As String = If(fila.Unidades = 1, "viaja", "viajan")
            Dim reposicion As String = If(fila.Traspaso.HasValue,
                                          $"la reposición {fila.Traspaso.Value}",
                                          $"una reposición en preparación en {fila.Origen}")
            texto.AppendLine($"Hay {unidades} de {fila.Producto} en {reposicion} que {viajan} a {nombreAlmacen}, puede que para este pedido.")
        Next
        texto.AppendLine()
        texto.Append("¿Cambiar el almacén de todas formas?")
        Return texto.ToString()
    End Function

    ''' <summary>
    ''' Aplica el almacén seleccionado a todas las líneas editables del pedido.
    ''' Carlos 09/12/25: Issue #253/#52 - Cambiado para aplicar a TODAS las líneas, no solo ficticias.
    ''' Carlos 09/12/25: Bug fix - No modifica líneas albaraneadas o facturadas (estado >= 2).
    ''' </summary>
    Private Sub AplicarAlmacenALineas(almacen As String)
        If IsNothing(pedido) OrElse IsNothing(pedido.Model.Lineas) Then
            Return
        End If

        For Each linea In RecogeEnTiendaReglas.PorEntregar(pedido.Model.Lineas, EsNotaEntrega)
            ' Solo modificar líneas que no estén albaraneadas ni facturadas
            If Not linea.estaAlbaraneada Then
                linea.almacen = almacen
            End If
        Next

        OnPropertyChanged(NameOf(pedido))
    End Sub

    ''' <summary>
    ''' Inicializa el almacén basándose en las líneas del pedido.
    ''' Si todas las líneas tienen el mismo almacén, lo selecciona.
    ''' Si hay diferentes, muestra "VARIOS".
    ''' Carlos 09/12/25: Issue #253/#52 - Mejorado para detectar valores diferentes y usar valor por defecto.
    ''' Carlos 09/12/25: Siempre inicializa para mostrar valores (selector visible siempre, editable solo en CV).
    ''' NOTA: Considera TODAS las líneas, no solo las ficticias, para consistencia con FormaVenta.
    ''' </summary>
    Private Sub InicializarAlmacenParaLineas()
        Debug.WriteLine($"[DetallePedidoVM] InicializarAlmacenParaLineas - EsSerieCursos={EsSerieCursos}, Serie={pedido?.serie}")

        If IsNothing(pedido) OrElse IsNothing(pedido.Model.Lineas) OrElse Not pedido.Model.Lineas.Any() Then
            Debug.WriteLine($"[DetallePedidoVM] InicializarAlmacenParaLineas - Sin líneas, usando defecto: '{AlmacenUsuario}'")
            _almacenSeleccionadoParaLineas = AlmacenUsuario
            OnPropertyChanged(NameOf(AlmacenSeleccionadoParaLineas))
            Return
        End If

        ' Obtener todos los almacenes distintos de TODAS las líneas (no nulos ni vacíos)
        ' (en una nota de entrega, solo las que faltan por entregar: las entregadas se quedan en el almacén del que salieron)
        Dim porEntregar = RecogeEnTiendaReglas.PorEntregar(pedido.Model.Lineas, EsNotaEntrega)
        Dim almacenesDistintos = If(porEntregar.Any(), porEntregar, pedido.Model.Lineas) _
            .Where(Function(l) Not String.IsNullOrWhiteSpace(l.almacen)) _
            .Select(Function(l) l.almacen.Trim()) _
            .Distinct() _
            .ToList()

        Debug.WriteLine($"[DetallePedidoVM] InicializarAlmacenParaLineas - {almacenesDistintos.Count} almacenes distintos: {String.Join(", ", almacenesDistintos)}")

        If almacenesDistintos.Count = 0 Then
            ' No hay almacenes definidos en las líneas - usar valor por defecto
            _almacenSeleccionadoParaLineas = AlmacenUsuario
        ElseIf almacenesDistintos.Count = 1 Then
            ' Todas las líneas tienen el mismo almacén
            _almacenSeleccionadoParaLineas = almacenesDistintos.First()
        Else
            ' Hay diferentes almacenes - mostrar valor especial
            _almacenSeleccionadoParaLineas = VALOR_VARIOS
        End If

        Debug.WriteLine($"[DetallePedidoVM] InicializarAlmacenParaLineas - Resultado: '{_almacenSeleccionadoParaLineas}'")
        OnPropertyChanged(NameOf(AlmacenSeleccionadoParaLineas))
    End Sub

#End Region

    Public ReadOnly Property TextoBotonGuardar As String
        Get
            Return If(EstaCreandoPedido, "Crear Pedido", "Modificar Pedido")
        End Get
    End Property

    Private _resultadoPortes As ResultadoPortesDTO

    Public ReadOnly Property TextoPortes As String
        Get
            If IsNothing(_resultadoPortes) Then Return ""
            ' Nesto#503: con la ruta de recogida guardada la API no pone ni portes ni comisión
            If RecogeEnTiendaReglas.EsRutaDeRecogida(pedido?.ruta) Then Return RecogeEnTiendaReglas.TEXTO_PORTES
            Dim importeFalta = _resultadoPortes.ImporteMinimoPedidoSinPortes - pedido.BaseImponible
            If importeFalta <= 0 Then
                Return "Pedido con portes pagados"
            Else
                Return $"Faltan {importeFalta:C} para portes pagados"
            End If
        End Get
    End Property

    Public ReadOnly Property PortesGratis As Boolean
        Get
            If IsNothing(_resultadoPortes) Then Return False
            Return pedido.BaseImponible >= _resultadoPortes.ImporteMinimoPedidoSinPortes
        End Get
    End Property

    ' Issue #159: visibilidad del importe de comisión contra reembolso
    Public ReadOnly Property EsContraReembolso As Boolean
        Get
            Return _resultadoPortes IsNot Nothing AndAlso _resultadoPortes.EsContraReembolso
        End Get
    End Property

    Public ReadOnly Property ImporteReembolsoMostrar As Decimal
        Get
            If IsNothing(_resultadoPortes) Then Return 0
            Return _resultadoPortes.ComisionReembolso
        End Get
    End Property

    Public ReadOnly Property TextoReembolso As String
        Get
            If Not EsContraReembolso Then Return ""
            If ImporteReembolsoMostrar <= 0 Then
                Return "Sin comisión por contra reembolso"
            End If
            Return $"Comisión contra reembolso: {ImporteReembolsoMostrar:C}"
        End Get
    End Property

    ' Aviso en UI de que la casilla dejará de estar disponible a partir de 2026-09-01.
    Public ReadOnly Property PermitirNoCobrarComisionReembolso As Boolean
        Get
            Return DateTime.Now < New DateTime(2026, 9, 1)
        End Get
    End Property

    Public ReadOnly Property AvisoFinFlagNoCobrarComisionReembolso As String
        Get
            Return "A partir del 1 de septiembre de 2026 esta casilla ya no estará disponible y la comisión se aplicará siempre."
        End Get
    End Property

    ''' <summary>
    ''' Actualiza TextoPortes y PortesGratis localmente usando el umbral cacheado.
    ''' No hace llamada al servidor.
    ''' </summary>
    Private Sub ActualizarEtiquetaPortes()
        If IsNothing(_resultadoPortes) Then Return
        OnPropertyChanged(NameOf(TextoPortes))
        OnPropertyChanged(NameOf(PortesGratis))
        OnPropertyChanged(NameOf(EsContraReembolso))
        OnPropertyChanged(NameOf(ImporteReembolsoMostrar))
        OnPropertyChanged(NameOf(TextoReembolso))
    End Sub

    ''' <summary>
    ''' Llama al servidor para obtener los parámetros de portes (umbral, reembolso, etc.).
    ''' Solo debe llamarse al cargar el pedido o cuando cambian factores estructurales.
    ''' </summary>
    Private Async Function CargarInfoPortes() As Task
        If IsNothing(pedido) OrElse pedido.numero = 0 Then Return
        Try
            Dim resultado = Await servicio.CalcularPortes(pedido.empresa, pedido.numero)
            If resultado IsNot Nothing Then
                _resultadoPortes = resultado
                ActualizarEtiquetaPortes()
            End If
        Catch ex As Exception
            ' Silenciar errores de red - la etiqueta simplemente no se muestra
        End Try
    End Function

    Private _textoBusyIndicator As String
    Public Property textoBusyIndicator As String
        Get
            Return _textoBusyIndicator
        End Get
        Set(value As String)
            Dim unused = SetProperty(_textoBusyIndicator, value)
        End Set
    End Property
    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            Dim unused = SetProperty(_titulo, value)
        End Set
    End Property
    Private _vendedorPorGrupo As VendedorGrupoProductoDTO
    Public Property vendedorPorGrupo As VendedorGrupoProductoDTO
        Get
            Return _vendedorPorGrupo
        End Get
        Set(value As VendedorGrupoProductoDTO)
            Dim unused = SetProperty(_vendedorPorGrupo, value)
            If IsNothing(pedido) Then
                Return
            End If
            If IsNothing(pedido.VendedoresGrupoProducto) Then
                pedido.VendedoresGrupoProducto = New ObservableCollection(Of VendedorGrupoProductoDTO)
            End If
            If IsNothing(pedido.VendedoresGrupoProducto.Count = 0) Then
                pedido.VendedoresGrupoProducto.Add(vendedorPorGrupo)
            End If
        End Set
    End Property

    Private _serieFacturacionDefecto As String
    Public Property SerieFacturacionDefecto As String
        Get
            Return _serieFacturacionDefecto
        End Get
        Set(value As String)
            Dim unused = SetProperty(_serieFacturacionDefecto, value)
        End Set
    End Property

    Private _vistoBuenoVentas As String
    Public Property VistoBuenoVentas As String
        Get
            Return _vistoBuenoVentas
        End Get
        Set(value As String)
            Dim unused = SetProperty(_vistoBuenoVentas, value)
        End Set
    End Property

#End Region

#Region "Comandos"
    Private _cmdAbrirPicking As RelayCommand
    Public Property cmdAbrirPicking As RelayCommand
        Get
            Return _cmdAbrirPicking
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdAbrirPicking, value)
        End Set
    End Property
    Private Sub OnAbrirPicking()
        ' Nesto#394: sin pedido cargado, pedido.Model lanzaba NullReferenceException al pulsar Abrir Picking.
        If IsNothing(pedido) Then
            Return
        End If
        dialogService.ShowDialog("PickingPopupView", New ParametrosDialogo From {
            {"pedidoPicking", pedido.Model}
        }, Nothing)
    End Sub

    Private _aceptarPresupuestoCommand As RelayCommand
    Public Property AceptarPresupuestoCommand As RelayCommand
        Get
            Return _aceptarPresupuestoCommand
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_aceptarPresupuestoCommand, value)
        End Set
    End Property
    Private Function CanAceptarPresupuesto() As Boolean
        Return (Not IsNothing(pedido)) AndAlso pedido.EsPresupuesto
    End Function
    Private Sub OnAceptarPresupuesto()
        pedido.EsPresupuesto = False
        cmdModificarPedido.Execute(Nothing)
    End Sub

    Private _pasarAPresupuestoCommand As RelayCommand
    Public Property PasarAPresupuestoCommand As RelayCommand
        Get
            Return _pasarAPresupuestoCommand
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_pasarAPresupuestoCommand, value)
        End Set
    End Property
    ''' <summary>
    ''' Indica si se puede pasar el pedido a presupuesto.
    ''' Es posible cuando el pedido no es presupuesto y tiene líneas en estado -1 (pendiente) o 1 (en curso)
    ''' que además no tengan picking asignado.
    ''' </summary>
    Private Function CanPasarAPresupuesto() As Boolean
        Return (Not IsNothing(pedido)) AndAlso
               (Not pedido.EsPresupuesto) AndAlso
               Not IsNothing(pedido.Lineas) AndAlso
               pedido.Lineas.Any(Function(l) (l.estado = Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE OrElse
                                              l.estado = Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO) AndAlso
                                              l.picking = 0)
    End Function
    ''' <summary>
    ''' Pasa las líneas pendientes o en curso (sin picking) a estado presupuesto (-3).
    ''' Las líneas con picking o en otros estados (albarán, factura) no se modifican.
    ''' </summary>
    Private Sub OnPasarAPresupuesto()
        If Not dialogService.ShowConfirmationAnswer("Pasar a Presupuesto", "¿Desea pasar las líneas pendientes a presupuesto?") Then
            Return
        End If

        AplicarPasarAPresupuestoEstado()

        ' Guardar los cambios
        cmdModificarPedido.Execute(Nothing)

        ' Actualizar visibilidad de botones
        OnPropertyChanged(NameOf(mostrarAceptarPresupuesto))
        AceptarPresupuestoCommand.NotifyCanExecuteChanged()
        PasarAPresupuestoCommand.NotifyCanExecuteChanged()
        CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>
    ''' Pone las líneas pendientes/en curso sin picking en estado presupuesto (-3) y marca
    ''' la cabecera como EsPresupuesto=True. Issue #356: el flag de cabecera es lo que permite
    ''' a NestoAPI#193 distinguir "pasar a presupuesto" de "aceptar presupuesto"; sin él, el
    ''' PUT vuelve a poner las líneas en EN_CURSO.
    ''' Público para que los tests puedan verificar el efecto sin disparar cmdModificarPedido.
    ''' </summary>
    Public Sub AplicarPasarAPresupuestoEstado()
        For Each linea In pedido.Lineas.Where(Function(l) (l.estado = Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE OrElse
                                                           l.estado = Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO) AndAlso
                                                           l.picking = 0)
            linea.estado = Constantes.LineasPedido.ESTADO_LINEA_PRESUPUESTO
        Next
        pedido.EsPresupuesto = True
    End Sub

    Private _cmdActualizarTotales As RelayCommand
    Public Property cmdActualizarTotales As RelayCommand
        Get
            Return _cmdActualizarTotales
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdActualizarTotales, value)
        End Set
    End Property
    Private Sub OnActualizarTotales()
        OnPropertyChanged(NameOf(pedido))
        Dim unusedImporte = ProponerImporteCobroAsync() ' Sugerencia 1686: la entrada si los plazos la tienen; lo escrito a mano no se pisa
    End Sub

    Private _cmdCambiarFechaEntrega As RelayCommand
    Public Property cmdCambiarFechaEntrega As RelayCommand
        Get
            Return _cmdCambiarFechaEntrega
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCambiarFechaEntrega, value)
        End Set
    End Property
    ''' <summary>
    ''' Propaga la fecha de entrega global a todas las líneas del pedido.
    ''' Issue #51: Solo propaga si no se están usando fechas individuales por línea.
    ''' </summary>
    Private Sub OnCambiarFechaEntrega()
        ' Issue #51: No propagar si se usan fechas individuales
        If UsarFechasIndividuales Then
            Return
        End If

        ' Nesto#481 (NestoAPI#508, pedido 926673): las líneas con picking, albarán o factura no cambian de
        ' fecha. Antes se propagaba a todas, el servidor las ignoraba en silencio y el correo salía con
        ' la fecha nueva; ahora el servidor las rechaza y aquí ni se intenta.
        Dim protegidas As Integer = 0
        For Each linea In pedido.Lineas
            If AdmiteCambioDeFechaEntrega(linea.picking, linea.estado) Then
                linea.fechaEntrega = fechaEntrega
            Else
                protegidas += 1
            End If
        Next

        OnPropertyChanged(NameOf(pedido))

        If protegidas > 0 Then
            Dim hayEditables As Boolean = pedido.Lineas.Any(Function(l) AdmiteCambioDeFechaEntrega(l.picking, l.estado))
            dialogService.ShowNotification("Fecha de entrega",
                If(hayEditables,
                   $"La fecha se ha cambiado solo en las líneas sin picking. {protegidas} línea(s) con picking, albarán o factura conservan la suya.",
                   "Ninguna línea admite cambiar la fecha: todas tienen picking, albarán o factura. Quita el picking primero."))
        End If
    End Sub

    ''' <summary>
    ''' Nesto#481: una línea admite cambiar su fecha de entrega si no tiene picking y aún no está en
    ''' albarán ni factura (presupuesto, pendiente o en curso). Misma regla que el servidor (NestoAPI#508).
    ''' </summary>
    Friend Shared Function AdmiteCambioDeFechaEntrega(picking As Integer, estado As Short) As Boolean
        Return picking = 0 AndAlso estado < ESTADO_LINEA_ALBARAN
    End Function

    Private Const ESTADO_LINEA_ALBARAN As Short = 2

    Private _cmdCambiarIva As RelayCommand
    Public Property cmdCambiarIva As RelayCommand
        Get
            Return _cmdCambiarIva
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCambiarIva, value)
        End Set
    End Property
    Private Sub OnCambiarIva()
        If IsNothing(pedido) Then
            Return
        End If
        pedido.iva = If(String.IsNullOrWhiteSpace(pedido.iva), CalcularIvaOriginal(ivaOriginal, Nothing), Nothing)
        OnPropertyChanged(NameOf(pedido))
    End Sub

    ''' <summary>El IVA que pone el doble clic: el primero no vacío (sin espacios) de los dos o, si no, el de por defecto (G21).</summary>
    Friend Shared Function CalcularIvaOriginal(ivaPedido As String, ivaContacto As String) As String
        For Each candidato As String In {ivaPedido, ivaContacto}
            If Not String.IsNullOrWhiteSpace(candidato) Then
                Return candidato.Trim()
            End If
        Next
        Return IVA_POR_DEFECTO
    End Function

    ''' <summary>Apunta el IVA del pedido al cargarlo (o Nothing en uno nuevo) y calcula con él el del doble clic.</summary>
    Private Sub RecordarIvaOriginal(ivaPedidoAlCargar As String, ivaContacto As String)
        _ivaPedidoAlCargar = If(String.IsNullOrWhiteSpace(ivaPedidoAlCargar), Nothing, ivaPedidoAlCargar.Trim())
        ivaOriginal = CalcularIvaOriginal(_ivaPedidoAlCargar, ivaContacto)
    End Sub

    ''' <summary>El IVA de la dirección de entrega elegida, solo si es la del contacto del pedido (al cargar puede quedar la del anterior).</summary>
    Private Function IvaDireccionDelPedido() As String
        Dim direccion As DireccionesEntregaCliente = DireccionEntregaSeleccionada
        If direccion Is Nothing OrElse pedido Is Nothing OrElse
            Not String.Equals(direccion.contacto?.Trim(), pedido.contacto?.Trim(), StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If
        Return direccion.iva
    End Function

    ''' <summary>Para los tests: el IVA que pondría ahora el doble clic en un pedido sin IVA.</summary>
    Friend ReadOnly Property IvaDelDobleClic As String
        Get
            Return CalcularIvaOriginal(ivaOriginal, Nothing)
        End Get
    End Property

    Private _cmdCargarPedido As RelayCommand(Of ResumenPedido)
    Public Property cmdCargarPedido As RelayCommand(Of ResumenPedido)
        Get
            Return _cmdCargarPedido
        End Get
        Private Set(value As RelayCommand(Of ResumenPedido))
            Dim unused = SetProperty(_cmdCargarPedido, value)
        End Set
    End Property
    Private Async Sub OnCargarPedido(resumen As ResumenPedido)
        Await CargarPedidoAsync(resumen)
    End Sub

    ''' <summary>Nesto#581: la carga de cmdCargarPedido, esperable (el abono por recogida abre el pedido y luego entra en modo abono).</summary>
    Friend Async Function CargarPedidoAsync(resumen As ResumenPedido) As Task
        Dim unused = Await CargarPedidoAsync(resumen, Nothing)
    End Function

    ''' <summary>
    ''' Nesto#642 (ampliación): con <paramref name="ponerEncima"/>, lo leído del servidor pasa antes por ahí (recibe una copia) y lo
    ''' que devuelve es lo que se enseña; si devuelve Nothing no se toca nada de la pantalla (se ha cancelado). La foto y el snapshot
    ''' son siempre los del servidor. Devuelve si se ha cargado.
    ''' </summary>
    Friend Async Function CargarPedidoAsync(resumen As ResumenPedido, ponerEncima As Func(Of PedidoVentaDTO, Task(Of PedidoVentaDTO))) As Task(Of Boolean)
        Try
            If Not IsNothing(resumen) Then
                ' CASO 1: Pedido nuevo (numero = 0)
                If resumen.numero = 0 Then
                    Titulo = "Nuevo Pedido"
                    pedido = Await CrearPedidoVentaWrapperNuevo(resumen.empresa)
                    _fotoAlCargar = Nothing ' Nesto#642
                    _versionConocidaDesde = Nothing ' Nesto#658
                    OlvidarGuardadoPropio()
                    fechaEntrega = Date.Today
                    ListaEnlacesSeguimiento = New List(Of EnvioAgenciaDTO)()
                    RecogerProducto = False
                    If Not IsNothing(pedido) Then
                        ' El de la ficha llega al elegir la dirección de entrega (DireccionEntregaSeleccionada)
                        RecordarIvaOriginal(Nothing, Nothing)
                        FijarImporteCobroPropuesto(0) ' Sugerencia 1686
                    End If

                    ' CASO 2: Pedido existente
                ElseIf resumen.numero > 0 Then
                    Dim momentoLectura As Date = Ahora.Invoke() ' Nesto#658: la versión que llega incluye todo lo guardado hasta aquí
                    Dim pedidoDTO As PedidoVentaDTO
                    If resumen.EsPedidoRecordado Then
                        pedidoDTO = Await LeerPedidoRecordadoAsync(resumen)
                        If pedidoDTO Is Nothing Then
                            messenger.Send(New PedidoRecordadoNoEncontradoMensaje(resumen))
                            Return False
                        End If
                    Else
                        pedidoDTO = Await servicio.cargarPedido(resumen.empresa, resumen.numero)
                    End If
                    ' Nesto#642: la foto del pedido tal como está guardado, para separar luego los cambios del usuario
                    Dim foto As PedidoVentaDTO = FusionCambiosPedido.ClonarPedido(pedidoDTO)
                    Dim enPantalla As PedidoVentaDTO = pedidoDTO
                    If ponerEncima IsNot Nothing Then
                        enPantalla = Await ponerEncima(FusionCambiosPedido.ClonarPedido(pedidoDTO))
                        If enPantalla Is Nothing Then
                            Return False ' cancelado: la pantalla sigue como estaba
                        End If
                    End If
                    Titulo = "Pedido Venta (" + resumen.numero.ToString + ")"
                    ' Nesto#642: las líneas nuevas (sin Nº de orden) se añaden como las del usuario, por el wrapper (que las mete en
                    ' el modelo al añadirlas); en el constructor se insertarían dos veces.
                    Dim lineasNuevas As List(Of LineaPedidoVentaDTO) = If(enPantalla.Lineas, New List(Of LineaPedidoVentaDTO)).
                        Where(Function(l) l IsNot Nothing AndAlso l.id <= 0).ToList()
                    For Each nueva In lineasNuevas
                        Dim unusedQuitada = enPantalla.Lineas.Remove(nueva)
                    Next
                    pedido = New PedidoVentaWrapper(enPantalla)
                    For Each nueva In lineasNuevas
                        pedido.Lineas.Add(New LineaPedidoVentaWrapper(nueva))
                    Next
                    _fotoAlCargar = foto
                    _versionConocidaDesde = If(String.IsNullOrWhiteSpace(pedidoDTO.Version), CType(Nothing, Date?), momentoLectura) ' Nesto#658
                    OlvidarGuardadoPropio()
                    ' Carlos 04/12/25: Guardar snapshot para detectar cambios sin guardar (Issue #254)
                    _snapshotPedidoGuardado = pedidoDTO.CrearSnapshot()
                    ListaEnlacesSeguimiento = Await servicio.CargarEnlacesSeguimiento(resumen.empresa, resumen.numero)
                    RecogerProducto = TieneEtiquetaRecogida(ListaEnlacesSeguimiento)
                    If Not IsNothing(pedido) Then
                        RecordarIvaOriginal(pedido.iva, IvaDireccionDelPedido())
                        Dim unusedImporte = ProponerImporteCobroAsync(forzar:=True) ' Sugerencia 1686: otro pedido, se propone de nuevo
                    End If
                End If
                AlCambiarElPedidoEnPantalla() ' Nesto#642: fuera la banda y al grupo de SignalR de este pedido
                Dim unusedSaleHoy = CargarPuedeMarcarSaleHoyAsync() ' Carlos 30/12/26: sin esperar, nunca lanza
                Return True
            Else
                Titulo = "Lista de Pedidos"
            End If
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        End Try
        Return False
    End Function

    ''' <summary>
    ''' Novedad 1674: el pedido recordado (UltNumPedidoVta) de la empresa por defecto puede estar en la otra empresa de la pareja 1 ↔ 3
    ''' (se traspasa a la espejo después de crearlo, y la API solo apunta el parámetro al crear). Primero en su empresa (una sola llamada
    ''' si está, como siempre); con 404, en la otra; si está allí, el resumen pasa a esa empresa. Nothing si no está en ninguna. Los
    ''' demás errores lanzan como siempre. El aviso solo vale para esta primera carga.
    ''' </summary>
    Private Async Function LeerPedidoRecordadoAsync(resumen As ResumenPedido) As Task(Of PedidoVentaDTO)
        resumen.EsPedidoRecordado = False
        Dim encontrado As PedidoVentaDTO = Await servicio.cargarPedidoSiExiste(resumen.empresa, resumen.numero)
        If encontrado IsNot Nothing Then
            Return encontrado
        End If
        Dim otraEmpresa As String = Constantes.Empresas.EmpresaDeLaPareja(resumen.empresa)
        If otraEmpresa Is Nothing Then
            Return Nothing
        End If
        encontrado = Await servicio.cargarPedidoSiExiste(otraEmpresa, resumen.numero)
        If encontrado IsNot Nothing Then
            resumen.empresa = If(String.IsNullOrWhiteSpace(encontrado.empresa), otraEmpresa, encontrado.empresa)
        End If
        Return encontrado
    End Function

    Private _cargarProductoCommand As RelayCommand(Of LineaPedidoVentaDTO)
    Public Property CargarProductoCommand As RelayCommand(Of LineaPedidoVentaDTO)
        Get
            Return _cargarProductoCommand
        End Get
        Private Set(value As RelayCommand(Of LineaPedidoVentaDTO))
            Dim unused = SetProperty(_cargarProductoCommand, value)
        End Set
    End Property
    Private Sub OnCargarProducto(linea As LineaPedidoVentaDTO)
        Dim parameters As New ParametrosNavegacion From {
            {"numeroProductoParameter", linea.Producto}
        }
        navegacion.RequestNavigate("MainRegion", "ProductoView", parameters)
    End Sub

    ' Carlos 20/11/24: MÉTODO VIEJO DE CCC - DESHABILITADO
    ' Ahora el control SelectorCCC maneja el CCC automáticamente
    '
    '''' <summary>
    '''' Carga el CCC del contacto actual del pedido
    '''' IMPORTANTE: Solo muestra el CCC del contacto específico para evitar errores de PK
    '''' </summary>
    'Private Async Sub CargarCCCDisponibles()
    '    If IsNothing(pedido) OrElse String.IsNullOrWhiteSpace(pedido.empresa) OrElse String.IsNullOrWhiteSpace(pedido.cliente) Then
    '        Debug.WriteLine("[CCC] No se pueden cargar CCC: pedido, empresa o cliente son null")
    '        Return
    '    End If
    '
    '    Try
    '        Using client As New System.Net.Http.HttpClient()
    '            client.BaseAddress = New Uri(configuracion.servidorAPI)
    '            Dim urlConsulta As String = $"PlantillaVentas/DireccionesEntrega?empresa={pedido.empresa}&clienteDirecciones={pedido.cliente}"
    '
    '            Debug.WriteLine($"[CCC] Cargando CCC disponibles desde API: {urlConsulta}")
    '            Dim response = Await client.GetAsync(urlConsulta)
    '
    '            If response.IsSuccessStatusCode Then
    '                Dim resultado As String = Await response.Content.ReadAsStringAsync()
    '                Dim direcciones = Newtonsoft.Json.JsonConvert.DeserializeObject(Of ObservableCollection(Of ControlesUsuario.Models.DireccionesEntregaCliente))(resultado)
    '
    '                ' FILTRAR solo la dirección del contacto actual del pedido
    '                Dim contactoActual As String = If(String.IsNullOrWhiteSpace(pedido.contacto), "0", pedido.contacto.Trim())
    '                Dim direccionContacto = direcciones.FirstOrDefault(Function(d) d.contacto?.Trim() = contactoActual)
    '
    '                ' Crear lista de CCC disponibles (solo 1 elemento: el del contacto actual)
    '                Dim listaCC As New ObservableCollection(Of CCCDisponible)
    '
    '                If Not IsNothing(direccionContacto) Then
    '                    Dim cccItem As New CCCDisponible(
    '                        If(String.IsNullOrWhiteSpace(direccionContacto.ccc), "", direccionContacto.ccc),
    '                        direccionContacto.contacto,
    '                        If(String.IsNullOrWhiteSpace(direccionContacto.nombre), "Sin nombre", direccionContacto.nombre)
    '                    )
    '                    listaCC.Add(cccItem)
    '                Else
    '                    Debug.WriteLine($"[CCC] ADVERTENCIA: No se encontró dirección para contacto '{contactoActual}'")
    '                End If
    '
    '                CCCDisponibles = listaCC
    '                Debug.WriteLine($"[CCC] Cargado CCC del contacto {contactoActual}")
    '
    '                ' Seleccionar automáticamente el CCC actual del pedido
    '                ' Carlos 20/11/24: Establecer flag para prevenir falsos positivos de "cambio manual"
    '                _estaCargandoCCC = True
    '                Try
    '                    If Not String.IsNullOrWhiteSpace(pedido.ccc) Then
    '                        Dim cccActual = CCCDisponibles.FirstOrDefault(Function(c) c.CCC?.Trim() = pedido.ccc?.Trim())
    '                        If Not IsNothing(cccActual) Then
    '                            CCCSeleccionado = cccActual
    '                            Debug.WriteLine($"[CCC] Auto-seleccionado CCC del pedido: {cccActual.Descripcion}")
    '                        Else
    '                            Debug.WriteLine($"[CCC] ADVERTENCIA: CCC del pedido '{pedido.ccc}' no encontrado en las direcciones disponibles")
    '                        End If
    '                    ElseIf CCCDisponibles.Count > 0 Then
    '                        ' Si no hay CCC en el pedido, seleccionar el primero (contacto 0 generalmente)
    '                        CCCSeleccionado = CCCDisponibles.FirstOrDefault()
    '                        Debug.WriteLine($"[CCC] Auto-seleccionado primer CCC disponible: {CCCSeleccionado.Descripcion}")
    '                    End If
    '                Finally
    '                    _estaCargandoCCC = False
    '                End Try
    '            Else
    '                Debug.WriteLine($"[CCC] ERROR: API retornó {response.StatusCode}")
    '            End If
    '        End Using
    '    Catch ex As Exception
    '        Debug.WriteLine($"[CCC] ERROR al cargar CCC disponibles: {ex.Message}")
    '    End Try
    'End Sub

    Private _cmdCeldaModificada As RelayCommand(Of DataGridCellEditEndingEventArgs)
    Public Property cmdCeldaModificada As RelayCommand(Of DataGridCellEditEndingEventArgs)
        Get
            Return _cmdCeldaModificada
        End Get
        Private Set(value As RelayCommand(Of DataGridCellEditEndingEventArgs))
            Dim unused = SetProperty(_cmdCeldaModificada, value)
        End Set
    End Property
    Private Async Sub OnCeldaModificada(eventArgs As DataGridCellEditEndingEventArgs)
        Dim lineaEditada As LineaPedidoVentaWrapper = CType(eventArgs.Row.DataContext, LineaPedidoVentaWrapper)
        If Not lineaEditada.Equals(lineaActual) Then
            lineaActual = lineaEditada
        End If
        CompletarDatosLineaNueva(lineaActual) ' Nesto#579: lo mismo sirve para la línea de texto de una nota de recogida
        Dim textoNuevo As String = String.Empty
        Dim esTextBox As Boolean = False
        ' Issue #258: Soporta tanto DataGridTextColumn (TextBox directo) como DataGridTemplateColumn (TextBox dentro de ContentPresenter)
        Dim textBoxEncontrado As TextBox = TryCast(eventArgs.EditingElement, TextBox)
        If textBoxEncontrado Is Nothing Then
            textBoxEncontrado = FindVisualChild(Of TextBox)(eventArgs.EditingElement)
        End If
        If textBoxEncontrado IsNot Nothing Then
            textoNuevo = textBoxEncontrado.Text
            esTextBox = True
        End If

        ' Issue #258: Solo buscar producto si TipoLinea=1 (producto) - las cuentas contables se manejan en CuentaContableBehavior
        If esTextBox AndAlso eventArgs.Column.Header = "Producto" AndAlso Not IsNothing(lineaActual) AndAlso textoNuevo <> lineaActual.Producto Then
            ' Inmovilizados (25/11/26): «I/1823» no es un producto. El TextBox se queda con el número y, al confirmarse la
            ' celda, LineaPedidoVentaWrapper.Producto pasa la línea a tipo inmovilizado (3); no se busca ningún producto.
            Dim numeroInmovilizado As String = Nothing
            If lineaActual.ProductoFijo Then
                ' NestoAPI#912 (10/12/26): la línea del regalo de bienvenida no cambia de producto. La celda se queda con el suyo (si
                ' no, al confirmarse lo pisaría el enlace) y lo leído va a una línea nueva (CargarDatosProductoEnLinea).
                textBoxEncontrado.Text = lineaActual.Producto
                If Not CodigoInmovilizado.EsCodigo(textoNuevo) Then
                    Await CargarDatosProducto(textoNuevo, 1)
                End If
            ElseIf CodigoInmovilizado.TryLeer(textoNuevo, numeroInmovilizado) Then
                lineaActual.Producto = textoNuevo
                textBoxEncontrado.Text = numeroInmovilizado
            ElseIf lineaActual.tipoLinea.HasValue AndAlso lineaActual.tipoLinea.Value = 1 Then
                Await CargarDatosProducto(textoNuevo, lineaActual.Cantidad)
            End If
        End If
        ' Issue #258: Verificar que textoNuevo sea un número válido antes de convertir
        ' Solo recalcular por cantidad si TipoLinea=1 (producto)
        Dim cantidadNueva As Short = 0
        If esTextBox AndAlso eventArgs.Column.Header = "Cantidad" AndAlso Not IsNothing(lineaActual) AndAlso Short.TryParse(textoNuevo, cantidadNueva) AndAlso cantidadNueva <> lineaActual.Cantidad Then
            If lineaActual.tipoLinea.HasValue AndAlso lineaActual.tipoLinea.Value = 1 Then
                Await CargarDatosProducto(lineaActual.Producto, cantidadNueva)
            End If
        End If
        ' Issue #266: Solo manejar Precio manualmente. Descuento lo maneja PercentageConverter
        If esTextBox AndAlso eventArgs.Column.Header = "Precio" Then
            If textBoxEncontrado IsNot Nothing Then
                ' Windows debería hacer que el teclado numérico escribiese coma en vez de punto
                ' pero como no lo hace, lo cambiamos nosotros
                textBoxEncontrado.Text = Replace(textBoxEncontrado.Text, ".", ",")
                Dim style As NumberStyles = NumberStyles.Number Or NumberStyles.AllowCurrencySymbol
                Dim culture As CultureInfo = CultureInfo.CurrentCulture

                If Not Double.TryParse(textBoxEncontrado.Text, style, culture, (lineaActual.PrecioUnitario)) Then
                    Return
                End If
            End If
        End If
        If eventArgs.Column.Header = "Aplicar Dto." Then
            cmdActualizarTotales.Execute(Nothing) ' ¿por qué no llamar directamente a raisepropertychanged?
        End If
    End Sub

    Private Function CargarDatosProducto(numeroProducto As String, cantidad As Short) As Task
        Return CargarDatosProductoEnLinea(lineaActual, numeroProducto, cantidad, True) 'la línea se fija aquí aunque cambie la linea actual durante el asíncrono
    End Function

    ''' <summary>Lo que hereda una línea nueva: almacén, forma de venta, delegación, fecha de entrega y visto bueno
    ''' (solo lo que esté vacío).</summary>
    Friend Sub CompletarDatosLineaNueva(linea As LineaPedidoVentaWrapper)
        If linea Is Nothing Then
            Return
        End If
        If IsNothing(linea.Almacen) Then
            linea.Almacen = pedido.Lineas.FirstOrDefault()?.Almacen
        End If
        If IsNothing(linea.Almacen) Then
            ' Carlos 09/12/25: Issue #253/#52 - Usar valor del selector para serie CV
            linea.Almacen = If(EsSerieCursos AndAlso Not String.IsNullOrEmpty(AlmacenSeleccionadoParaLineas) AndAlso AlmacenSeleccionadoParaLineas <> VALOR_VARIOS,
                                     AlmacenSeleccionadoParaLineas,
                                     AlmacenUsuario)
        End If
        If IsNothing(linea.formaVenta) Then
            linea.formaVenta = pedido.Lineas.FirstOrDefault()?.formaVenta
        End If
        If IsNothing(linea.formaVenta) Then
            ' Carlos 09/12/25: Issue #253/#52 - Usar valor del selector para serie CV
            linea.formaVenta = If(EsSerieCursos AndAlso Not String.IsNullOrEmpty(FormaVentaSeleccionadaParaLineas) AndAlso FormaVentaSeleccionadaParaLineas <> VALOR_VARIOS,
                                        FormaVentaSeleccionadaParaLineas,
                                        FormaVentaUsuario)
        End If
        If IsNothing(linea.delegacion) Then
            linea.delegacion = pedido.Lineas.FirstOrDefault()?.delegacion
        End If
        If IsNothing(linea.delegacion) Then
            linea.delegacion = DelegacionUsuario
        End If
        ' Issue #51: Asignar fecha de entrega a nueva línea
        If IsNothing(linea.fechaEntrega) OrElse linea.fechaEntrega = Date.MinValue Then
            If UsarFechasIndividuales Then
                ' Copiar fecha de la última línea con fecha válida
                Dim ultimaLineaConFecha = pedido.Lineas.LastOrDefault(Function(l) l.fechaEntrega <> Date.MinValue AndAlso l IsNot linea)
                linea.fechaEntrega = If(ultimaLineaConFecha IsNot Nothing, ultimaLineaConFecha.fechaEntrega, fechaEntrega)
            Else
                ' Usar fecha global
                linea.fechaEntrega = fechaEntrega
            End If
            ' Asegurar que nunca quede en MinValue
            If linea.fechaEntrega = Date.MinValue Then
                linea.fechaEntrega = Date.Today
            End If
        End If
        If linea.id = 0 AndAlso Not String.IsNullOrEmpty(VistoBuenoVentas) Then
            linea.vistoBueno = VistoBuenoVentas = "1" OrElse VistoBuenoVentas.ToLower() = "true"
        End If
    End Sub

    Friend Async Function CargarDatosProductoEnLinea(lineaCambio As LineaPedidoVentaWrapper, numeroProducto As String, cantidad As Short, comprobarSustitucion As Boolean) As Task
        ' Issue #258: Ignorar si el número de producto está vacío
        If String.IsNullOrWhiteSpace(numeroProducto) OrElse IsNothing(lineaCambio) Then
            Return
        End If
        ' NestoAPI#912 (10/12/26): otro producto sobre la línea del regalo de bienvenida va a una línea nueva; el regalo no se pisa
        Dim lineaDestino As LineaPedidoVentaWrapper = LineaDondeCargarProducto(lineaCambio, numeroProducto)
        If Not ReferenceEquals(lineaDestino, lineaCambio) Then
            lineaCambio = lineaDestino
            cantidad = lineaDestino.Cantidad
        ElseIf lineaCambio.ProductoFijo Then
            Return ' el mismo producto del regalo (p. ej. al cambiarle la cantidad): precio, 100 % y motivo se quedan como los propuso la API
        End If
        ' Sugerencia 1660: la línea nueva de abono ya tiene las condiciones de este producto (las de una venta anterior o las cambiadas
        ' a mano): cambiar la cantidad no las vuelve a cargar.
        If ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(lineaCambio, cantidad) AndAlso
            ReglasUltimasVentasAbono.MismoProducto(lineaCambio.ProductoCondicionesAbono, numeroProducto) Then
            Return
        End If

        Dim producto As Producto
        Try
            producto = Await servicio.cargarProducto(pedido.empresa, numeroProducto, pedido.cliente, pedido.contacto, cantidad)
        Catch ex As ControlesUsuario.Services.CodigoBarrasDuplicadoException
            ' Nesto#647: el código de barras lo llevan varios productos. Pregunta cuál es el selector de la casilla
            ' (ProductoBehavior, el núcleo común) y es él quien pone el elegido en la línea: aquí ni error ni se vacía.
            Return
        Catch ex As Exception
            ' Nesto#379: un error del API (p.ej. descuentos duplicados del cliente) debe mostrarse
            ' al usuario, no tirar la aplicación (esta cadena es Async Sub) ni confundirse con
            ' "el producto no existe".
            dialogService.ShowError(ex.Message)
            lineaCambio.Producto = String.Empty
            lineaCambio.texto = String.Empty
            lineaCambio.PrecioUnitario = 0
            Return
        End Try
        If Not IsNothing(producto) Then
            If lineaCambio.Producto <> producto.producto Then
                lineaCambio.Producto = producto.producto
            End If
            lineaCambio.PrecioUnitario = producto.precio
            lineaCambio.texto = producto.nombre
            lineaCambio.AplicarDescuento = producto.aplicarDescuento
            lineaCambio.DescuentoProducto = producto.descuento
            lineaCambio.iva = producto.iva
            If IsNothing(lineaCambio.Usuario) Then
                lineaCambio.Usuario = configuracion.usuario
            End If
        Else
            ' Issue #258: Mostrar error cuando no se encuentra el producto
            dialogService.ShowError($"El producto '{numeroProducto}' no existe")
            lineaCambio.Producto = String.Empty
            lineaCambio.texto = String.Empty
            lineaCambio.PrecioUnitario = 0
        End If
        If pedido.EsPresupuesto Then
            lineaCambio.estado = -3
        End If
        If Not IsNothing(producto) Then
            Await AplicarCondicionesAbonoAsync(lineaCambio, cantidad) ' Sugerencia 1660: en una línea nueva en negativo, las de la última venta
        End If
        If Not IsNothing(producto) AndAlso comprobarSustitucion Then
            Await ComprobarSustitucionAsync(lineaCambio, cantidad) ' NestoAPI#581
        End If
    End Function

    ''' <summary>NestoAPI#581: pregunta a la API si Compras pide servir otro producto en lugar de este (sustituible en los tests).</summary>
    Friend Property ComprobadorSustitucion As Nesto.Infrastructure.Services.ComprobadorSustitucionProducto

    ''' <summary>
    ''' NestoAPI#581: al meter en una línea un producto que Compras pide sustituir («servid la 45685 en lugar de la
    ''' 25539»), aviso no bloqueante con la opción de cambiarlo en la misma línea con un clic. Si dice que no, en este
    ''' pedido no se le vuelve a preguntar por ese producto. Si la consulta falla, no se avisa.
    ''' </summary>
    Friend Async Function ComprobarSustitucionAsync(linea As LineaPedidoVentaWrapper, cantidad As Integer) As Task
        If IsNothing(linea) OrElse IsNothing(ComprobadorSustitucion) OrElse IsNothing(pedido) OrElse String.IsNullOrWhiteSpace(linea.Producto) OrElse
            linea.ProductoFijo Then ' NestoAPI#912: el regalo de bienvenida no se sustituye por otro producto
            Return
        End If
        Dim productoOriginal As String = linea.Producto.Trim()
        Dim sustitucion As Nesto.Infrastructure.Models.SustitucionProductoDTO
        Try
            sustitucion = Await ComprobadorSustitucion.SustitucionAOfrecer(pedido.empresa, productoOriginal, cantidad)
        Catch ex As Exception
            Return
        End Try
        If IsNothing(sustitucion) OrElse Not String.Equals(linea.Producto?.Trim(), productoOriginal, StringComparison.OrdinalIgnoreCase) Then
            Return ' no hay que avisar, o mientras se preguntaba han cambiado el producto de la línea
        End If
        If Not dialogService.ShowConfirmationAnswer(Nesto.Infrastructure.Services.ComprobadorSustitucionProducto.TITULO,
                                                    Nesto.Infrastructure.Services.ComprobadorSustitucionProducto.Pregunta(sustitucion)) Then
            ComprobadorSustitucion.Rechazar(productoOriginal)
            Return
        End If
        Dim sustituto As String = sustitucion.ProductoSustituto.Trim()
        linea.Producto = sustituto
        Await CargarDatosProductoEnLinea(linea, sustituto, linea.Cantidad, False)
    End Function

    Private _copiarAlPortapapelesCommand As RelayCommand
    Public Property CopiarAlPortapapelesCommand As RelayCommand
        Get
            Return _copiarAlPortapapelesCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_copiarAlPortapapelesCommand, value)
        End Set
    End Property
    ' Nesto#385: el botón solo está habilitado si hay un pedido cargado.
    Private Function CanCopiarAlPortapapeles() As Boolean
        Return Not IsNothing(pedido)
    End Function

    Private Sub OnCopiarAlPortapapeles()
        Dim html As New StringBuilder()
        Dim unused2 = html.Append(Constantes.Formatos.HTML_CLIENTE_P_TAG)
        Dim unused1 = html.Append(ToString.Replace(vbCr, "<br/>"))
        Dim unused = html.Append("</p>")
        ClipboardHelper.CopyToClipboard(html.ToString, ToString)
        dialogService.ShowNotification("Datos del pedido copiados al portapapeles")
    End Sub

    Private _copiarEnlaceCommand As RelayCommand(Of String)
    Public Property CopiarEnlaceCommand As RelayCommand(Of String)
        Get
            Return _copiarEnlaceCommand
        End Get
        Private Set(value As RelayCommand(Of String))
            Dim unused = SetProperty(_copiarEnlaceCommand, value)
        End Set
    End Property
    Private Sub OnCopiarEnlace(url As String)
        Try
            If Not String.IsNullOrEmpty(url) Then
                Clipboard.SetText(url)
                Dim unused1 = MessageBox.Show("Enlace copiado al portapapeles", "Información", MessageBoxButton.OK, MessageBoxImage.Information)
            End If
        Catch ex As Exception
            Dim unused = MessageBox.Show($"Error al copiar enlace: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub


    Private _crearAlbaranVentaCommand As RelayCommand
    Public Property CrearAlbaranVentaCommand As RelayCommand
        Get
            Return _crearAlbaranVentaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_crearAlbaranVentaCommand, value)
        End Set
    End Property
    ' Nesto#410: los pedidos con alguna línea de tienda online (QRU/WEB/STK/BLT) se pueden
    ' facturar y albaranear aunque el usuario no sea del grupo almacén/tiendas ni tenga su
    ' almacén en las líneas. La lista de formas online vive en Constantes.FormasVenta.FORMAS_ONLINE.
    Public Shared Function TieneLineaTiendaOnline(formasVentaLineas As IEnumerable(Of String)) As Boolean
        Return formasVentaLineas IsNot Nothing AndAlso
            formasVentaLineas.Any(Function(f) f IsNot Nothing AndAlso
                Constantes.FormasVenta.FORMAS_ONLINE.Contains(f.Trim()))
    End Function

    Public ReadOnly Property PedidoTieneLineaTiendaOnline As Boolean
        Get
            Return Not IsNothing(pedido) AndAlso Not IsNothing(pedido.Lineas) AndAlso
                TieneLineaTiendaOnline(pedido.Lineas.Select(Function(l) l.formaVenta))
        End Get
    End Property

    Private Function CanCrearAlbaranVenta() As Boolean
        Return Not IsNothing(pedido) AndAlso Not IsNothing(pedido.Lineas) AndAlso
            pedido.Lineas.Any(Function(l) l.estado < Constantes.LineasPedido.ESTADO_ALBARAN AndAlso l.estado >= Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE) AndAlso
            (pedido.Lineas.Any(Function(l) l.Almacen = AlmacenUsuario) OrElse PedidoTieneLineaTiendaOnline)
    End Function

    Private Async Sub OnCrearAlbaranVenta()
        ' Carlos 04/12/25: Verificar cambios sin guardar antes de crear albarán (Issue #254)
        If Not Await VerificarYGuardarCambiosPendientes() Then
            Return
        End If

        If EsNotaEntrega Then
            Await ProcesarNotaEntregaAsync()
            Return
        End If

        If Not ConfirmarSiPlazoNoPermitido() Then
            Return
        End If

        If Not dialogService.ShowConfirmationAnswer("Crear albarán", "¿Desea crear el albarán del pedido?") Then
            Return
        End If
        Dim fallo As Boolean = False
        Try
            Dim albaran As Integer = Await servicio.CrearAlbaranVenta(pedido.empresa.ToString, pedido.numero.ToString)
            dialogService.ShowNotification($"Albarán {albaran} creado correctamente")
            Await PreguntarFechaNotasEntregaAsync(pedido.empresa.ToString, pedido.numero) ' NestoAPI#582

            ' Carlos 05/12/24: Recargar pedido para que las líneas muestren estado 2 (albarán)
            ' y se habilite el botón de crear factura
            cmdCargarPedido.Execute(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido crear el albarán: {ex.Message}")
            fallo = True
        Finally
            CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
            CrearFacturaVentaCommand.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
        End Try
        If fallo Then
            Await PonerseAlDiaTrasFalloAlFacturarAsync() ' Nesto#658: la API puede haber escrito en el pedido aunque no haya salido
        End If
    End Sub

    Friend ReadOnly Property EsNotaEntrega As Boolean
        Get
            Return pedido IsNot Nothing AndAlso pedido.notaEntrega
        End Get
    End Property

    ''' <summary>
    ''' ELMAH 01-02/10/26 (Andre): el albarán de una nota de entrega daba «El pedido es nota de entrega»
    ''' (prdCrearAlbaránVta no deja albaranear notas). Una nota no lleva albarán ni factura: se procesa como en
    ''' Facturar rutas (estado -2 y baja del stock de lo «de carpeta»). No imprime nada: eso lo hace Facturar rutas.
    ''' </summary>
    Friend Async Function ProcesarNotaEntregaAsync() As Task
        If Not dialogService.ShowConfirmationAnswer("Nota de entrega",
                $"El pedido {pedido.numero} es una nota de entrega: no lleva albarán ni factura.{vbCrLf}¿Quiere procesarla como en Facturar rutas?") Then
            Return
        End If
        Try
            Await Facturador.FacturarAsync(pedido.empresa.ToString, pedido.numero, imprimirDocumentos:=False)
            cmdCargarPedido.Execute(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido procesar la nota de entrega: {ex.Message}")
        Finally
            CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
            CrearFacturaVentaCommand.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
        End Try
    End Function

    ''' <summary>
    ''' NestoAPI#582: lo que se deja en carpeta va a una nota de entrega que nace sin fecha (para no colarse en el picking
    ''' de hoy). Justo después del albarán se pregunta cuándo se entrega; «Todavía no se sabe» la deja sin fecha.
    ''' Nunca rompe el albarán: si algo falla, lo dice y la fecha se pone luego a mano en la nota.
    ''' </summary>
    Friend Async Function PreguntarFechaNotasEntregaAsync(empresa As String, numeroPedido As Integer) As Task
        Try
            Dim notas As List(Of NotaEntregaSinFecha) = Await servicio.LeerNotasEntregaSinFecha(empresa, numeroPedido)
            For Each nota In notas
                Dim fecha As Date? = dialogService.GetDate("Fecha de entrega",
                    $"Lo que se queda en carpeta va en la nota de entrega {nota.Numero}. ¿Cuándo se entrega?", Date.Today.AddDays(1))
                If fecha.HasValue Then
                    Await servicio.PonerFechaEntregaNota(empresa, nota.Numero, fecha.Value)
                Else
                    dialogService.ShowNotification("Nota de entrega sin fecha",
                        $"La nota de entrega {nota.Numero} se queda sin fecha de entrega: no saldrá en el picking hasta que se la pongas.")
                End If
            Next
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido poner la fecha de entrega de la nota de entrega: {ex.Message}" & vbCrLf &
                "La nota está creada sin fecha; pónsela a mano cuando se sepa.")
        End Try
    End Function

    Private _crearFacturaVentaCommand As RelayCommand
    Public Property CrearFacturaVentaCommand As RelayCommand
        Get
            Return _crearFacturaVentaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_crearFacturaVentaCommand, value)
        End Set
    End Property
    Private Function CanCrearFacturaVenta() As Boolean
        ' La factura es un documento administrativo, no requiere estar en el almacén específico
        ' Solo verificamos que el usuario tenga permisos para facturar
        ' Nesto#410: los pedidos de tienda online los factura quien los gestiona, sea del grupo que sea
        Return Not IsNothing(pedido) AndAlso Not IsNothing(pedido.Lineas) AndAlso
            pedido.Lineas.Any(Function(l) l.estado = Constantes.LineasPedido.ESTADO_ALBARAN) AndAlso
            (EsGrupoQuePuedeFacturar OrElse PedidoTieneLineaTiendaOnline)
    End Function

    Private Async Sub OnCrearFacturaVenta()
        Await CrearFacturaVentaAsync()
    End Sub

    ''' <summary>«Crear factura» (Friend Function para los tests y para que las excepciones sean observables, Nesto#447).</summary>
    Friend Async Function CrearFacturaVentaAsync() As Task
        ' Carlos 04/12/25: Verificar cambios sin guardar antes de crear factura (Issue #254)
        If Not Await VerificarYGuardarCambiosPendientes() Then
            Return
        End If

        If Not ConfirmarSiPlazoNoPermitido() Then
            Return
        End If

        ' Nesto#658: la confirmación dice qué entra (lo que está en albarán) y qué se queda sin servir
        If Not dialogService.ShowConfirmationAnswer("Crear factura", TextoConfirmacionCrearFactura(pedido.Model?.Lineas)) Then
            Return
        End If
        Dim fallo As Boolean = False
        Try
            Dim cliente As String = pedido.cliente ' Nesto#645: para el cobro en caja (el pedido se recarga)
            Dim contacto As String = pedido.contacto
            ' Carlos 01/12/26 (Ley 3/2004): si supera los 60 días desde la entrega, se pregunta (No por defecto)
            Dim resultado As CrearFacturaResponseDTO = Await CrearFacturaConPlazoLegalAsync(pedido.empresa.ToString, pedido.numero)
            If resultado Is Nothing Then
                dialogService.ShowNotification("Crear factura", "No se ha creado la factura.")
                Return
            End If

            ' IMPORTANTE: Usar la empresa del resultado, no la original
            ' Si hubo traspaso a empresa espejo, resultado.Empresa contendrá la empresa correcta
            cmdCargarPedido.Execute(New ResumenPedido With {.empresa = resultado.Empresa, .numero = pedido.numero})

            dialogService.ShowNotification($"Factura {resultado.NumeroFactura} creada correctamente")
            Await TrasCrearFacturaAsync(resultado, cliente, contacto) ' Nesto#645: avisos, cobro en caja e impresión (Nesto#620)
        Catch ex As Exception
            dialogService.ShowError(TextoErrorCrearFactura(ex)) ' NestoAPI#915: el de «Al completar» tal cual
            fallo = True
        Finally
            CrearFacturaVentaCommand.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
        End Try
        If fallo Then
            ' Nesto#658 (pedido 931867): la API ya ha escrito en el pedido (visto bueno, recálculo) antes de decir que no; sin
            ' esto, el siguiente Guardar daba el 409 «lo ha modificado Javier» (o «usted mismo»)
            Await PonerseAlDiaTrasFalloAlFacturarAsync()
        End If
    End Function
    Private _imprimirFacturaCommand As RelayCommand
    Public Property ImprimirFacturaCommand As RelayCommand
        Get
            Return _imprimirFacturaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_imprimirFacturaCommand, value)
        End Set
    End Property
    Private Function CanImprimirFactura() As Boolean
        Return Not IsNothing(pedido) AndAlso
            Not IsNothing(lineaActual) AndAlso
            lineaActual.estaFacturada AndAlso
            Not String.IsNullOrEmpty(lineaActual.Factura)
    End Function
    Private Async Sub OnImprimirFactura()
        Await ImprimirFactura(lineaActual.Factura)
    End Sub
    Private Async Function ImprimirFactura(factura As String) As Task
        If Not dialogService.ShowConfirmationAnswer("Abrir factura", "¿Desea abrir el documento de la factura?") Then
            Return
        End If
        Try
            Dim pathFactura = Await servicio.DescargarFactura(pedido.empresa, factura, pedido.cliente, PapelConMembrete, MostrarImagenes)
            Dim unused = Process.Start(New ProcessStartInfo(pathFactura) With {
                .UseShellExecute = True
            })
        Catch ex As Exception
            Dim mensajeError = If(IsNothing(ex.InnerException), ex.Message, ex.InnerException.Message)
            dialogService.ShowError($"Error al abrir la factura: {mensajeError}")
        End Try
    End Function

    Private _imprimirAlbaranCommand As RelayCommand
    Public Property ImprimirAlbaranCommand As RelayCommand
        Get
            Return _imprimirAlbaranCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_imprimirAlbaranCommand, value)
        End Set
    End Property
    Private Function CanImprimirAlbaran() As Boolean
        Return Not IsNothing(pedido) AndAlso
            Not IsNothing(lineaActual) AndAlso
            lineaActual.estaAlbaraneada AndAlso
            lineaActual.Albaran.HasValue AndAlso
            lineaActual.Albaran.Value > 0
    End Function
    Private Async Sub OnImprimirAlbaran()
        Await ImprimirAlbaran(lineaActual.Albaran.Value)
    End Sub
    Private Async Function ImprimirAlbaran(numeroAlbaran As Integer) As Task
        If Not dialogService.ShowConfirmationAnswer("Abrir albarán", "¿Desea abrir el documento del albarán?") Then
            Return
        End If
        Try
            Dim pathAlbaran = Await servicio.DescargarAlbaran(pedido.empresa, numeroAlbaran, pedido.cliente, PapelConMembrete, MostrarImagenes)
            Dim unused = Process.Start(New ProcessStartInfo(pathAlbaran) With {
                .UseShellExecute = True
            })
        Catch ex As Exception
            Dim mensajeError = If(IsNothing(ex.InnerException), ex.Message, ex.InnerException.Message)
            dialogService.ShowError($"Error al abrir el albarán: {mensajeError}")
        End Try
    End Function

#Region "Issue #269: Impresión directa a impresora con selección de bandeja"
    Private _imprimirFacturaDirectoCommand As RelayCommand
    Public Property ImprimirFacturaDirectoCommand As RelayCommand
        Get
            Return _imprimirFacturaDirectoCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_imprimirFacturaDirectoCommand, value)
        End Set
    End Property

    Private Async Sub OnImprimirFacturaDirecto()
        Await ImprimirFacturaDirecto(lineaActual.Factura)
    End Sub

    ''' <summary>
    ''' Imprime la factura directamente a la impresora, seleccionando la bandeja según PapelConMembrete.
    ''' Issue #269: Soluciona el problema de que los lectores de PDF no respetan la bandeja.
    ''' </summary>
    Private Async Function ImprimirFacturaDirecto(factura As String) As Task
        If Not dialogService.ShowConfirmationAnswer("Imprimir factura", "¿Desea imprimir la factura directamente en la impresora?") Then
            Return
        End If
        Try
            ' Obtener bytes del PDF desde la API
            Dim bytesPdf = Await servicio.CargarFactura(pedido.empresa, factura, PapelConMembrete, MostrarImagenes)

            If bytesPdf Is Nothing OrElse bytesPdf.Length = 0 Then
                dialogService.ShowError("No se pudo obtener el PDF de la factura")
                Return
            End If

            ' Determinar bandeja según PapelConMembrete
            ' Upper = bandeja con papel preimpreso (membrete)
            ' Lower = bandeja con papel blanco normal
            Dim bandeja = If(PapelConMembrete, TipoBandejaImpresion.Upper, TipoBandejaImpresion.Lower)

            ' Crear datos de impresión
            Dim datosImpresion As New DocumentoParaImprimir With {
                .BytesPDF = bytesPdf,
                .NumeroCopias = 1,
                .TipoBandeja = bandeja
            }

            ' Crear factura DTO para el servicio de impresión
            Dim facturaDTO As New FacturaCreadaDTO With {
                .NumeroFactura = factura,
                .DatosImpresion = datosImpresion
            }

            ' Imprimir usando el servicio existente
            Dim servicioImpresion As New ServicioImpresionDocumentos()
            Dim resultado = Await servicioImpresion.ImprimirFacturas({facturaDTO})

            If resultado.TieneErrores Then
                dialogService.ShowError($"Error al imprimir: {resultado.Errores.First().MensajeError}")
            Else
                dialogService.ShowNotification($"Factura {factura} enviada a la impresora")
            End If

        Catch ex As Exception
            Dim mensajeError = If(IsNothing(ex.InnerException), ex.Message, ex.InnerException.Message)
            dialogService.ShowError($"Error al imprimir la factura: {mensajeError}")
        End Try
    End Function

    Private _imprimirAlbaranDirectoCommand As RelayCommand
    Public Property ImprimirAlbaranDirectoCommand As RelayCommand
        Get
            Return _imprimirAlbaranDirectoCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_imprimirAlbaranDirectoCommand, value)
        End Set
    End Property

    Private Async Sub OnImprimirAlbaranDirecto()
        Await ImprimirAlbaranDirecto(lineaActual.Albaran.Value)
    End Sub

    ''' <summary>
    ''' Imprime el albarán directamente a la impresora, seleccionando la bandeja según PapelConMembrete.
    ''' Issue #269: Soluciona el problema de que los lectores de PDF no respetan la bandeja.
    ''' </summary>
    Private Async Function ImprimirAlbaranDirecto(numeroAlbaran As Integer) As Task
        If Not dialogService.ShowConfirmationAnswer("Imprimir albarán", "¿Desea imprimir el albarán directamente en la impresora?") Then
            Return
        End If
        Try
            ' Obtener bytes del PDF desde la API
            Dim bytesPdf = Await servicio.CargarAlbaran(pedido.empresa, numeroAlbaran, PapelConMembrete, MostrarImagenes)

            If bytesPdf Is Nothing OrElse bytesPdf.Length = 0 Then
                dialogService.ShowError("No se pudo obtener el PDF del albarán")
                Return
            End If

            ' Determinar bandeja según PapelConMembrete
            Dim bandeja = If(PapelConMembrete, TipoBandejaImpresion.Upper, TipoBandejaImpresion.Lower)

            ' Crear datos de impresión
            Dim datosImpresion As New DocumentoParaImprimir With {
                .BytesPDF = bytesPdf,
                .NumeroCopias = 1,
                .TipoBandeja = bandeja
            }

            ' Crear albarán DTO para el servicio de impresión
            Dim albaranDTO As New AlbaranCreadoDTO With {
                .NumeroAlbaran = numeroAlbaran,
                .DatosImpresion = datosImpresion
            }

            ' Imprimir usando el servicio existente
            Dim servicioImpresion As New ServicioImpresionDocumentos()
            Dim resultado = Await servicioImpresion.ImprimirAlbaranes({albaranDTO})

            If resultado.TieneErrores Then
                dialogService.ShowError($"Error al imprimir: {resultado.Errores.First().MensajeError}")
            Else
                dialogService.ShowNotification($"Albarán {numeroAlbaran} enviado a la impresora")
            End If

        Catch ex As Exception
            Dim mensajeError = If(IsNothing(ex.InnerException), ex.Message, ex.InnerException.Message)
            dialogService.ShowError($"Error al imprimir el albarán: {mensajeError}")
        End Try
    End Function
#End Region

    Private _crearAlbaranYFacturaVentaCommand As RelayCommand
    Public Property CrearAlbaranYFacturaVentaCommand As RelayCommand
        Get
            Return _crearAlbaranYFacturaVentaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_crearAlbaranYFacturaVentaCommand, value)
        End Set
    End Property
    Private Function CanCrearAlbaranYFacturaVenta() As Boolean
        ' Reutilizamos la lógica: necesitamos poder crear albarán (líneas pendientes en nuestro almacén)
        ' Y que el pedido sea facturable (no FIN_DE_MES y usuario con permisos)
        Return CanCrearAlbaranVenta() AndAlso
               Not IsNothing(pedido) AndAlso
               (pedido.periodoFacturacion <> Constantes.PeriodosFacturacion.FIN_DE_MES OrElse pedido.Agrupada) AndAlso
               (EsGrupoQuePuedeFacturar OrElse PedidoTieneLineaTiendaOnline) ' Nesto#410
    End Function

    Private Async Sub OnCrearAlbaranYFacturaVenta()
        Await CrearAlbaranYFacturaVentaAsync()
    End Sub

    ''' <summary>«Crear albarán y factura» (Friend Function para los tests, Nesto#447).</summary>
    Friend Async Function CrearAlbaranYFacturaVentaAsync() As Task
        ' Carlos 04/12/25: Verificar cambios sin guardar antes de crear albarán y factura (Issue #254)
        If Not Await VerificarYGuardarCambiosPendientes() Then
            Return
        End If

        If EsNotaEntrega Then
            Await ProcesarNotaEntregaAsync()
            Return
        End If

        If Not ConfirmarSiPlazoNoPermitido() Then
            Return
        End If

        ' Nesto#658: como en «Crear factura», qué va al albarán, qué entra en la factura y qué se queda fuera
        If Not dialogService.ShowConfirmationAnswer("Crear albarán y factura", TextoConfirmacionCrearAlbaranYFactura(pedido.Model?.Lineas, Hoy.Invoke())) Then
            Return
        End If
        Dim falloAlbaran As Boolean = False
        Try
            Dim cliente As String = pedido.cliente ' Nesto#645: para el cobro en caja (el pedido se recarga)
            Dim contacto As String = pedido.contacto
            Dim albaran As Integer = Await servicio.CrearAlbaranVenta(pedido.empresa.ToString, pedido.numero.ToString)
            Await PreguntarFechaNotasEntregaAsync(pedido.empresa.ToString, pedido.numero) ' NestoAPI#582
            Try
                ' Carlos 01/12/26 (Ley 3/2004): si supera los 60 días desde la entrega, se pregunta (No por defecto)
                Dim resultado As CrearFacturaResponseDTO = Await CrearFacturaConPlazoLegalAsync(pedido.empresa.ToString, pedido.numero)
                If resultado Is Nothing Then
                    cmdCargarPedido.Execute(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
                    dialogService.ShowNotification("Crear albarán y factura",
                        $"El albarán {albaran} se ha creado, pero la factura no (no ha aceptado el plazo de pago). Puede facturarlo luego con «Crear factura».")
                    Return
                End If

                ' IMPORTANTE: Usar la empresa del resultado, no la original
                ' Si hubo traspaso a empresa espejo, resultado.Empresa contendrá la empresa correcta
                cmdCargarPedido.Execute(New ResumenPedido With {.empresa = resultado.Empresa, .numero = pedido.numero})

                dialogService.ShowNotification($"Albarán {albaran} y factura {resultado.NumeroFactura} creados correctamente")
                Await TrasCrearFacturaAsync(resultado, cliente, contacto) ' Nesto#645: avisos, cobro en caja e impresión (Nesto#620)
            Catch exFactura As Exception
                ' Nesto#421 (caso 922687): el albarán SÍ se creó pero la factura falló. Antes la
                ' pantalla se quedaba con las líneas pintadas en estado 1 y activas, el usuario
                ' reintentaba y el "no hay líneas para albaranear" desconcertaba en pleno
                ' mostrador. Hay que recargar para pintar el estado real (líneas en albarán,
                ' bloqueadas) y decir explícitamente qué se hizo y qué no.
                cmdCargarPedido.Execute(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
                dialogService.ShowError($"El albarán {albaran} se creó correctamente, pero la factura NO se pudo crear: {TextoErrorFacturaTrasAlbaran(exFactura)}" & vbCrLf &
                    "Corrija el problema y use 'Crear factura' para reintentar solo la factura.")
            End Try
        Catch ex As Exception
            ' Aquí no llegó a crearse el albarán; aun así la API pudo escribir en el pedido (Nesto#658): se mira después.
            dialogService.ShowError($"No se ha podido crear el albarán: {ex.Message}")
            falloAlbaran = True
        End Try
        If falloAlbaran Then
            Await PonerseAlDiaTrasFalloAlFacturarAsync()
        End If
    End Function

    ''' <summary>
    ''' NestoAPI#327: los avisos de la facturación (p. ej. NIF no registrado en la AEAT) le
    ''' tienen que SALTAR al que factura — la factura se ha creado, pero a partir del
    ''' 01/12/2026 no podría y el pedido quedaría retenido. Modal para que no pase de largo.
    ''' </summary>
    Friend Sub MostrarAvisosFacturacion(resultado As CrearFacturaResponseDTO)
        If resultado?.Avisos Is Nothing Then
            Return
        End If
        For Each aviso In resultado.Avisos
            dialogService.ShowError(aviso)
        Next
    End Sub

    ''' <summary>
    ''' Nesto#620 (NestoAPI#806): «Crear factura» del detalle trae la factura en papel («Factura física»… en los comentarios o en el
    ''' de picking) con la misma regla que Facturar rutas. Si la API ya la ha impreso en el servidor (ImpresoEnServidor), Nesto no la
    ''' imprime ni lo pregunta: solo dice dónde ha salido. Si no (servidor apagado para este usuario, sin impresora o con fallo, que
    ''' entonces viene en Avisos), se pregunta e imprime aquí, como en Facturar rutas, para que la factura física no se quede sin salir.
    ''' </summary>
    Friend Async Function ImprimirFacturaEnPapelAsync(resultado As CrearFacturaResponseDTO) As Task
        Dim datos = resultado?.DatosImpresion
        If datos Is Nothing Then
            Return
        End If
        If datos.EstaImpresoEnServidor Then
            dialogService.ShowNotification("Factura en papel",
                $"La factura {resultado.NumeroFactura} va en papel y ya se ha impreso en el servidor {ImpresionEnServidor.DondeSeHaImpreso({datos.ImpresoEnServidor})}.")
            Return
        End If
        If Not dialogService.ShowConfirmationAnswer("Factura en papel",
                $"La factura {resultado.NumeroFactura} va en papel ({datos.NumeroCopias} copia(s)).{vbCrLf}¿Desea imprimirla ahora?") Then
            Return
        End If
        Try
            Dim impresion = Await ServicioImpresion.ImprimirFacturas({New FacturaCreadaDTO With {
                .NumeroFactura = resultado.NumeroFactura,
                .Empresa = resultado.Empresa,
                .NumeroPedido = resultado.NumeroPedido,
                .DatosImpresion = datos
            }})
            If impresion IsNot Nothing AndAlso impresion.TieneErrores Then
                dialogService.ShowError($"Error al imprimir la factura {resultado.NumeroFactura}: {impresion.Errores.First().MensajeError}")
            End If
        Catch ex As Exception
            dialogService.ShowError($"Error al imprimir la factura {resultado.NumeroFactura}: {ex.Message}")
        End Try
    End Function

    ''' <summary>
    ''' Nesto#420: procesa los avisos operativos que devuelve el PUT del pedido. Para
    ''' "ReembolsoEnvioSinAjustar" con envío ajustable (pendiente/en curso), ofrece RESTAR la
    ''' comisión quitada del reembolso del envío — siempre con el visto bueno explícito del
    ''' usuario, nunca automático (el importe puede estar fijado a mano). Un envío ya
    ''' TRAMITADO no se puede ajustar (la agencia ya tiene el importe): solo se informa.
    ''' Tipos de aviso desconocidos se ignoran (forward-compatible).
    ''' </summary>
    Friend Const TITULO_FECHA_CAMBIADA_EN_AGENCIA As String = "Fecha cambiada en la agencia"

    Friend Async Function ProcesarAvisosModificacion(avisos As List(Of AvisoPedidoModel)) As Task
        If avisos Is Nothing Then
            Return
        End If
        ' NestoAPI#722: se ha aplazado la fecha de una línea con picking; el almacén ya tiene la campana
        For Each aviso In avisos.Where(Function(a) a?.Tipo = "AplazadoConPicking")
            dialogService.ShowNotification("Pedido aplazado con picking en curso", aviso.Mensaje)
        Next
        ' Caso 931007: se ha pedido a Almacén que meta lo añadido en el envío de hoy (la respuesta llega a la campana)
        For Each aviso In avisos.Where(Function(a) a?.Tipo = AmpliacionEnPreparacionPreguntando.TIPO_AVISO_PEDIDO_A_ALMACEN)
            dialogService.ShowNotification(AmpliacionPedidoEnPreparacion.TITULO, aviso.Mensaje)
        Next
        ' Nesto#629 (NestoAPI#722): el envío ya lo tenía la agencia y se le ha cambiado también la fecha (hoy, CTT)
        For Each aviso In avisos.Where(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_FECHA_CAMBIADA_EN_AGENCIA)
            dialogService.ShowNotification(TITULO_FECHA_CAMBIADA_EN_AGENCIA, aviso.Mensaje)
        Next
        ' Nesto#581 (NestoAPI#760): en el abono de una recogida, un producto que no está en la factura original (no bloquea)
        For Each aviso In avisos.Where(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_ABONO_PRODUCTO_FUERA_DE_FACTURA)
            dialogService.ShowNotification("Producto fuera de la factura", aviso.Mensaje)
        Next
        ' Nesto#567 (NestoAPI#732): ha dicho que sí a anular las inscripciones que justificaba el pedido
        For Each aviso In avisos.Where(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_INSCRIPCIONES_EVENTO_ANULADAS)
            dialogService.ShowNotification("Inscripciones anuladas", aviso.Mensaje)
        Next
        ' 19/11/26 (caso 33895): el curso de un evento vendido a mano (se ha guardado igual)
        AvisoPedidoModel.MostrarCursosVendidosAMano(avisos, Sub(titulo, mensaje) dialogService.ShowNotification(titulo, mensaje))
        ' NestoAPI#926 (incidencia 1685): la API ha cambiado el modo de facturación por los plazos, o no ha quedado el que se pidió
        AvisoPedidoModel.MostrarModoFacturacion(avisos, dialogService)
        ' Incidencia 1790: cómo queda la entrega de la nota y, si lo hay, el pedido de sus portes
        For Each aviso In avisos.Where(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_CAMBIO_ENTREGA_NOTA)
            dialogService.ShowNotification("Entrega de la nota", aviso.Mensaje)
        Next
        ' Nesto#588 (NestoAPI#764): va por nuestra ruta y el cliente cierra justo su día de reparto
        For Each aviso In avisos.Where(Function(a) a?.Tipo = "ClienteCierraDiaReparto")
            dialogService.ShowNotification("Día de reparto", aviso.Mensaje)
        Next
        For Each aviso In avisos.Where(Function(a) a?.Tipo = "ReembolsoEnvioSinAjustar")
            Dim envioNumero As Integer? = aviso.Datos?("Envio")?.ToObject(Of Integer)()
            Dim comision As Decimal? = aviso.Datos?("ComisionQuitada")?.ToObject(Of Decimal)()
            Dim ajustable As Boolean = If(aviso.Datos?("Ajustable")?.ToObject(Of Boolean)(), False)

            If ajustable AndAlso envioNumero.HasValue AndAlso comision.GetValueOrDefault() > 0 Then
                Dim confirmar = Await dialogService.ShowConfirmationAsync("Reembolso del envío",
                    aviso.Mensaje & vbCrLf & vbCrLf &
                    $"¿Restar la comisión ({comision.Value:N2} €) del reembolso del envío {envioNumero.Value}?")
                If confirmar Then
                    Try
                        Dim nuevoReembolso = Await servicio.RestarReembolsoEnvio(envioNumero.Value, comision.Value)
                        dialogService.ShowNotification("Reembolso ajustado",
                            $"El reembolso del envío {envioNumero.Value} queda en {nuevoReembolso:N2} €")
                    Catch ex As Exception
                        dialogService.ShowError($"No se pudo ajustar el reembolso del envío {envioNumero.Value}: {ex.Message}")
                    End Try
                End If
            Else
                ' No ajustable (envío ya tramitado) o datos incompletos: informar sin acción.
                dialogService.ShowError(aviso.Mensaje)
            End If
        Next
    End Function

    ''' <summary>
    ''' Si el plazo del pedido ya no está permitido al cliente (ej: cartera vencida),
    ''' avisa al usuario y pide confirmación antes de seguir con albarán/factura.
    ''' Retorna True si se puede continuar (no había problema, o el usuario confirmó).
    ''' Issue #254 (caso real pedido 917768).
    ''' </summary>
    Friend Function ConfirmarSiPlazoNoPermitido() As Boolean
        If Not PlazoNoPermitido Then
            Return True
        End If

        Dim plazo = If(pedido?.plazosPago, "(desconocido)")
        Dim mensaje = $"El plazo '{plazo}' ya no está permitido para este cliente. ¿Seguro que quieres seguir facturando con él?"
        Return dialogService.ShowConfirmationAnswer("Plazo de pago no permitido", mensaje)
    End Function

    ''' <summary>
    ''' Carlos 04/12/25: Verifica si hay cambios sin guardar y pregunta al usuario si desea guardarlos (Issue #254).
    ''' Retorna True si se puede continuar (no hay cambios, o se guardaron correctamente, o el usuario canceló).
    ''' Retorna False si hay cambios y el usuario no quiso guardar o hubo error al guardar.
    ''' </summary>
    Private Async Function VerificarYGuardarCambiosPendientes() As Task(Of Boolean)
        If Not TieneCambiosSinGuardar Then
            Return True ' No hay cambios, continuar
        End If

        ' Hay cambios sin guardar
        ' Carlos 19/05/26: diagnóstico de UNA sola vez (Issue #254). Loguea qué
        ' campos difieren respecto al snapshot, para saber qué setter los toca
        ' en la carga sin que el usuario cambie nada. Prefijo greppable [PedidoDiff].
        If Not EstaCreandoPedido AndAlso Not IsNothing(pedido) AndAlso Not IsNothing(_snapshotPedidoGuardado) Then
            Dim difs = pedido.Model.ObtenerCamposDiferentes(_snapshotPedidoGuardado)
            System.Diagnostics.Trace.WriteLine($"[PedidoDiff] Pedido {pedido.numero}: " &
                If(difs.Any(), String.Join(" | ", difs), "(sin diferencias detectadas)"))
        End If

        Dim titulo As String = "Cambios sin guardar"
        Dim mensaje As String
        If EstaCreandoPedido Then
            mensaje = "El pedido aún no ha sido guardado. Debe guardar el pedido antes de crear albarán o factura." & vbCrLf & vbCrLf &
                     "¿Desea guardar el pedido ahora?"
        ElseIf HayCuponSinGuardar Then
            ' Incidencia 1505 (Paloma, 27/11/26): se facturó sin el cupón porque no se guardó; se dice con todas las letras
            titulo = Nesto.Infrastructure.Models.ReglasCupon.TITULO_SIN_GUARDAR
            mensaje = Nesto.Infrastructure.Models.ReglasCupon.PREGUNTA_SIN_GUARDAR
        Else
            ' Caso pedido 918386 (Issue #254): forma de pago Recibo (RCB) sin CCC en BD.
            ' El SelectorCCC asigna el CCC automáticamente al cargar, lo que dispara este
            ' aviso sin que el usuario toque nada. Mostramos un mensaje explicativo.
            Dim mensajeCcc As String = If(IsNothing(pedido), Nothing, pedido.Model.ObtenerMensajeCccAsignadoPorRecibo(_snapshotPedidoGuardado))
            If mensajeCcc IsNot Nothing Then
                titulo = "Falta la cuenta de cobro (CCC)"
                mensaje = mensajeCcc
            Else
                mensaje = "El pedido tiene cambios sin guardar. Si continúa sin guardar, el albarán/factura se creará con los datos anteriores." & vbCrLf & vbCrLf &
                         "¿Desea guardar los cambios antes de continuar?"
            End If
        End If

        Dim confirmar As Boolean = Await dialogService.ShowConfirmationAsync(titulo, mensaje)

        If Not confirmar Then
            Return False ' Usuario no quiso guardar, cancelar operación
        End If

        ' Nesto#642: otra persona lo ha guardado desde que se cargó: no se guarda encima
        If PedidoCambiadoPorOtro Then
            Await ResolverPedidoCambiadoAsync(Nothing)
            Return False
        End If

        ' Issue #258: Eliminar líneas de producto (TipoLinea=1) sin referencia antes de guardar
        Dim lineasInvalidas = pedido.Model.Lineas.Where(
            Function(l) l.TipoLinea = 1 AndAlso String.IsNullOrWhiteSpace(l.Producto)
        ).ToList()
        For Each lineaInvalida In lineasInvalidas
            Dim unused = pedido.Model.Lineas.Remove(lineaInvalida)
            Dim wrapperInvalido = pedido.Lineas.FirstOrDefault(Function(w) w.Model Is lineaInvalida)
            If wrapperInvalido IsNot Nothing Then
                Dim unused2 = pedido.Lineas.Remove(wrapperInvalido)
            End If
        Next

        ' Intentar guardar el pedido
        Dim rechazoConPicking As ModoConPickingException = Nothing
        Dim rechazoYaEnAgencia As PedidoYaEnAgenciaException = Nothing ' Nesto#629
        Dim pedidoNuevoAmpliacion As Integer? = Nothing ' caso 931007
        Dim mensajePedidoNuevoAmpliacion As String = Nothing
        Dim modoDeseado As Byte = pedido.ModoServicio
        PrepararServirPendienteParaGuardar() ' NestoAPI#688
        pedido.Model.ConfirmarFechaEntregaLejana = False ' NestoAPI#712: cada guardado vuelve a preguntar si hace falta
        RestoAlContadoException.OlvidarAceptacion(pedido.Model) ' 15/12/26: la aceptación vale solo para este guardado
        Dim rechazoPedidoCambiado As PedidoCambiadoException = Nothing ' Nesto#642
        Dim falloTrasCrear As Exception = Nothing ' novedad 1453
        Dim pedidoBorradoAlGuardar As Boolean = False ' NestoAPI#538
        EmpezarGuardadoPedido() ' Nesto#642
        Try
            textoBusyIndicator = "Guardando pedido..."
            estaBloqueado = True

            Await PreguntarCampanasAntesDeGuardarAsync(EstaCreandoPedido) ' Feria online 11/26 (contado) y NestoAPI#889 (solo en stock)
            If EstaCreandoPedido Then
                Dim numeroPedidoCreado As Integer = Await CrearPedidoPreguntandoAsync() ' NestoAPI#712 y resto al contado (15/12/26)
                pedido.numero = numeroPedidoCreado
                Try ' novedad 1453: el pedido YA está creado; lo que falle a partir de aquí es de la pantalla
                    AvisoPedidoModel.MostrarCursosVendidosAMano(AvisoPedidoModel.DelAlta(pedido.Model), Sub(tituloAviso, textoAviso) dialogService.ShowNotification(tituloAviso, textoAviso)) ' NestoAPI#889
                    OnPropertyChanged(NameOf(EstaCreandoPedido))
                    OnPropertyChanged(NameOf(TextoBotonGuardar))
                    Titulo = $"Pedido Venta ({pedido.numero})"
                    AlCambiarElPedidoEnPantalla() ' Nesto#642: ya tiene número: al grupo de SignalR del pedido nuevo
                    _snapshotPedidoGuardado = pedido.Model.CrearSnapshot()
                    _fotoAlCargar = FotoTrasGuardar() ' Nesto#642
                    AdoptarPedidoGuardadoSiLoHay() ' Nesto#642 (ampliación): el pedido tal como ha quedado
                Catch ex As Exception
                    falloTrasCrear = ex
                End Try
                If falloTrasCrear IsNot Nothing Then
                    Exit Try ' se relee después del Finally y no se sigue con albarán/factura
                End If
                OlvidarCampanaSoloEnStock() ' NestoAPI#889
                Return True ' Guardado exitoso, continuar
            Else
                ' Nesto#420: procesar también aquí los avisos del guardado (este camino se usa
                ' al guardar cambios pendientes antes de crear albarán/factura).
                Dim avisosModificacion = Await GuardadoPedidoConAvisos.GuardarPreguntando(pedido.Model, Function() ModificarPreguntandoPortesNotaAsync(), AddressOf PreguntarFechaEntregaLejana,
                                                                                           AddressOf ElegirAmpliacionEnPreparacion, preguntarPorDefectoNo:=AddressOf PreguntarPorDefectoNo) ' NestoAPI#712, Nesto#567, caso 931007 y cobro de más (22/12/26)
                If pedido.Model.PedidoBorradoEnServidor Then
                    pedidoBorradoAlGuardar = True ' NestoAPI#538: se ha quedado sin líneas y ha dicho que se borre
                    Exit Try
                End If
                Await ProcesarAvisosModificacion(avisosModificacion)
                pedidoNuevoAmpliacion = AmpliacionPedidoEnPreparacion.PedidoNuevo(avisosModificacion) ' caso 931007
                mensajePedidoNuevoAmpliacion = avisosModificacion?.FirstOrDefault(Function(a) a?.Tipo = AmpliacionEnPreparacionPreguntando.TIPO_AVISO_PEDIDO_NUEVO)?.Mensaje
            End If

            ' Actualizar snapshot
            _snapshotPedidoGuardado = pedido.Model.CrearSnapshot()
            _fotoAlCargar = FotoTrasGuardar() ' Nesto#642
            AdoptarPedidoGuardadoSiLoHay() ' Nesto#642 (ampliación): el pedido tal como ha quedado
            ActualizarHuellaTrasGuardar() ' Carlos 26/11/26
            If pedidoNuevoAmpliacion.HasValue Then
                ' Caso 931007: lo añadido se ha ido a otro pedido; en pantalla aún está: se dice, se ofrece abrirlo y se recarga este
                Await ResolverPedidoNuevoAmpliacionAsync(pedidoNuevoAmpliacion.Value, mensajePedidoNuevoAmpliacion)
            End If
            OlvidarCampanaSoloEnStock() ' NestoAPI#889: la elección valía para este guardado (y sus reintentos)
            Return True ' Guardado exitoso, continuar

        Catch ex As GuardadoCanceladoPorFechaEntregaException
            Return False ' NestoAPI#712: el usuario va a corregir la fecha; no se sigue con albarán/factura
        Catch ex As ModoConPickingException
            rechazoConPicking = ex ' Nesto#489: se resuelve fuera del Catch (hay que esperar al diálogo)
        Catch ex As PedidoYaEnAgenciaException
            rechazoYaEnAgencia = ex ' Nesto#629: el diálogo con el botón de logística va fuera del Catch
        Catch ex As PedidoCambiadoException
            rechazoPedidoCambiado = ex ' Nesto#642: el diálogo (¿recargar?) va fuera del Catch
        Catch ex As PedidoAjenoException
            ' Permisos de los pedidos (02/12/26): 403 PEDIDO_AJENO; su mensaje tal cual. No se ha guardado nada y lo tecleado sigue en pantalla.
            dialogService.ShowError(ex.Message)
            Return False
        Catch ex As Exception
            dialogService.ShowError($"Error al guardar el pedido: {ex.Message}" & vbCrLf & vbCrLf &
                                   "No se puede crear el albarán/factura sin guardar primero.")
            Dim rechazoModo = TryCast(ex, ModoServicioNoPermitidoException)
            If rechazoModo?.ModoSugerido IsNot Nothing Then
                CambiarAModoValido(rechazoModo.ModoSugerido.Value, Nothing, avisar:=False) ' Nesto#484
            End If
            VolverAPedirModosFacturacion() ' Nesto#493: si el rechazo fue por el modo de facturación, que el combo lo refleje
            Return False ' Error al guardar, cancelar operación
        Finally
            estaBloqueado = False
            RestoAlContadoException.OlvidarAceptacion(pedido.Model) ' 15/12/26: no viaja en el guardado siguiente
            TerminarGuardadoPedido() ' Nesto#642
        End Try

        If falloTrasCrear IsNot Nothing Then
            Await ReleerTrasFalloAlTerminarDeCrearAsync(falloTrasCrear) ' novedad 1453
            Return False
        End If

        If pedidoBorradoAlGuardar Then
            TrasBorrarPedidoSinLineas() ' NestoAPI#538: ya no hay pedido con el que seguir
            Return False
        End If

        ' Nesto#642: PEDIDO_CAMBIADO: no se ha guardado nada; se ofrece recargar y no se sigue con albarán/factura.
        If rechazoPedidoCambiado IsNot Nothing Then
            Await ResolverPedidoCambiadoAsync(rechazoPedidoCambiado)
            Return False
        End If

        ' Solo se llega aquí con MODO_CON_PICKING o PEDIDO_YA_EN_AGENCIA: no se ha guardado, así que no se sigue con albarán/factura.
        If rechazoYaEnAgencia IsNot Nothing Then
            Await AvisoLogisticaAplazamiento.OfrecerAsync(dialogService, servicio, pedido.empresa, pedido.numero, rechazoYaEnAgencia) ' Nesto#629
            Return False
        End If
        Await ResolverModoConPicking(rechazoConPicking, modoDeseado)
        Return False
    End Function

    Private _abrirFacturarRutasCommand As RelayCommand
    Public Property AbrirFacturarRutasCommand As RelayCommand
        Get
            Return _abrirFacturarRutasCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_abrirFacturarRutasCommand, value)
        End Set
    End Property
    Private Sub OnAbrirFacturarRutas()
        ' Abrir el diálogo de Facturar Rutas (modal)
        System.Diagnostics.Debug.WriteLine("=== OnAbrirFacturarRutas - Llamando dialogService.ShowDialog ===")
        dialogService.ShowDialog("FacturarRutasPopup", Nothing, Sub(result)
                                                                    System.Diagnostics.Debug.WriteLine($"=== Diálogo cerrado. Result: {result.Result} ===")
                                                                End Sub)
    End Sub
    ''' <summary>
    ''' NestoAPI#727: «Fin de mes…» abre la ventana de facturar el fin de mes por la API. Solo Administración, Facturación, Dirección e
    ''' Informática (los mismos grupos que exige la API).
    ''' </summary>
    Public ReadOnly Property PuedeFacturarFinDeMes As Boolean
        Get
            Return FacturarFinDeMesDialogViewModel.TienePermiso(configuracion)
        End Get
    End Property

    Public ReadOnly Property AbrirFacturarFinDeMesCommand As RelayCommand

    Private Sub OnAbrirFacturarFinDeMes()
        dialogService.ShowDialog(FacturarFinDeMesDialogViewModel.NOMBRE, Nothing, Nothing)
    End Sub

    Private Function CanAbrirFacturarRutas() As Boolean
        ' Carlos 12/01/25: Solo el grupo Dirección puede acceder a facturar rutas
        Return configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) OrElse configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)
    End Function

#Region "Copiar Factura (Issue #85)"
    Private _copiarFacturaCommand As RelayCommand
    Public Property CopiarFacturaCommand As RelayCommand
        Get
            Return _copiarFacturaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_copiarFacturaCommand, value)
        End Set
    End Property

    Private Sub OnCopiarFactura()
        ' Abrir el diálogo de Copiar Factura / Crear Rectificativa
        Dim parameters As New ParametrosDialogo()

        ' Si tenemos un pedido cargado, pasar su empresa y cliente como valores iniciales
        If Not IsNothing(pedido) Then
            parameters.Add("empresa", pedido.empresa)
            parameters.Add("cliente", pedido.cliente)
        End If

        ' Si hay una linea seleccionada con factura, pasar el numero de factura
        If Not IsNothing(lineaActual) AndAlso Not String.IsNullOrWhiteSpace(lineaActual.Factura) Then
            parameters.Add("numeroFactura", lineaActual.Factura.Trim())
        End If

        dialogService.ShowDialog("CopiarFacturaView", parameters, Sub(result)
                                                                      If result.Result = ResultadoBoton.OK Then
                                                                          ' El usuario quiere abrir el pedido creado
                                                                          Dim numeroPedido = result.Parameters.GetValue(Of Integer)("numeroPedido")
                                                                          If numeroPedido > 0 Then
                                                                              ' Cargar el pedido creado en la vista actual
                                                                              Dim empresaPedido = If(Not IsNothing(pedido), pedido.empresa, "1")
                                                                              cmdCargarPedido.Execute(New ResumenPedido With {.empresa = empresaPedido, .numero = numeroPedido})
                                                                          End If
                                                                      End If
                                                                  End Sub)
    End Sub

    Private Function CanCopiarFactura() As Boolean
        Return PuedeCopiarFactura(configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN),
                                  configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE))
    End Function

    ''' <summary>
    ''' Incidencia 434 de Novedades (Laura, 30/09/26): la tienda online también copia facturas
    ''' (traspasos entre clientes) y no veía el botón. Pueden almacén y tienda online.
    ''' </summary>
    Public Shared Function PuedeCopiarFactura(esDeAlmacen As Boolean, esDeTiendaOnline As Boolean) As Boolean
        Return esDeAlmacen OrElse esDeTiendaOnline
    End Function

    ''' <summary>
    ''' El botón se enseña a quien puede usarlo y, como hasta ahora, a los grupos que facturan.
    ''' </summary>
    Public ReadOnly Property MostrarCopiarFactura As Boolean
        Get
            Return EsGrupoQuePuedeFacturar OrElse CanCopiarFactura()
        End Get
    End Property
#End Region

    Private _descargarPresupuestoCommand As RelayCommand
    Public Property DescargarPresupuestoCommand As RelayCommand
        Get
            Return _descargarPresupuestoCommand
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_descargarPresupuestoCommand, value)
        End Set
    End Property
    Private Function CanDescargarPresupuesto() As Boolean
        Return Not IsNothing(pedido) AndAlso TieneDocumentosDescargables 'AndAlso pedido.EsPresupuesto
    End Function

    ''' <summary>
    ''' Carlos 25/11/26: un pedido con el IVA de la cabecera vacío no tiene documentos que salgan hacia fuera (la API da 403 «El
    ''' documento N no se puede descargar.»). Sin él no se ven descargar el PDF, enviarlo por correo ni por WhatsApp. A propósito,
    ''' sin ningún texto que explique por qué: no se anuncia.
    ''' </summary>
    Public Shared Function TieneDocumentosDescargablesConIva(iva As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(iva)
    End Function

    Public ReadOnly Property TieneDocumentosDescargables As Boolean
        Get
            Return pedido IsNot Nothing AndAlso TieneDocumentosDescargablesConIva(pedido.iva)
        End Get
    End Property

    Private Function CanDescargarFactura() As Boolean
        Return CanImprimirFactura() AndAlso TieneDocumentosDescargables
    End Function

    Private Function CanDescargarAlbaran() As Boolean
        Return CanImprimirAlbaran() AndAlso TieneDocumentosDescargables
    End Function

    Private Async Sub OnDescargarPresupuesto()
        textoBusyIndicator = "Generando proforma..."
        estaBloqueado = True

        Try
            Dim path As String = Await servicio.DescargarFactura(pedido.empresa, pedido.numero.ToString, pedido.cliente, PapelConMembrete, MostrarImagenes)
            Dim pathDirectorio As String = path.Substring(0, path.LastIndexOf("\"))

            ' Abrimos la carpeta de descargas
            Dim unused = Process.Start(New ProcessStartInfo(pathDirectorio) With {
                .UseShellExecute = True
            })
        Catch ex As Exception
            Dim mensajeError = If(IsNothing(ex.InnerException), ex.Message, ex.InnerException.Message)
            dialogService.ShowError(mensajeError)
        Finally
            estaBloqueado = False
            textoBusyIndicator = String.Empty
        End Try
    End Sub

    ''' <summary>Nesto#563 (NestoAPI#724): el diálogo de envío + la llamada a la API. Friend para los tests.</summary>
    Friend Property EnvioPorCorreo As ControlesUsuario.Services.IEnvioDocumentoPorCorreo

    ''' <summary>Nesto#563: «Enviar por correo…» junto a «Descargar PDF»: el mismo PDF, sin pasar por el escritorio.</summary>
    Public Property EnviarPedidoPorCorreoCommand As AsyncRelayCommand

    Friend Async Function EnviarPedidoPorCorreoAsync() As Task
        If pedido Is Nothing OrElse EnvioPorCorreo Is Nothing Then
            Return
        End If
        Await EnvioPorCorreo.EnviarPedido(pedido.empresa?.Trim(), pedido.numero, pedido.cliente?.Trim(), pedido.contacto?.Trim())
    End Function

    ''' <summary>Nesto#563: la factura de la línea, por correo (en el menú de «Imprimir Factura», junto a «Descargar PDF»).</summary>
    Public Property EnviarFacturaPorCorreoCommand As AsyncRelayCommand

    Friend Async Function EnviarFacturaPorCorreoAsync() As Task
        If Not CanImprimirFactura() OrElse EnvioPorCorreo Is Nothing Then
            Return
        End If
        Await EnvioPorCorreo.EnviarFactura(pedido.empresa?.Trim(), lineaActual.Factura?.Trim(), pedido.cliente?.Trim(), pedido.contacto?.Trim())
    End Function

    ''' <summary>Nesto#570 (NestoAPI#737): el enlace de descarga + WhatsApp Web. Friend para los tests.</summary>
    Friend Property EnvioPorWhatsApp As ControlesUsuario.Services.IEnvioDocumentoPorWhatsApp

    ''' <summary>Nesto#570: «Enviar por WhatsApp…» junto a «Enviar por correo…»: abre WhatsApp Web con el mensaje y el enlace del PDF.</summary>
    Public Property EnviarPedidoPorWhatsAppCommand As AsyncRelayCommand

    Friend Async Function EnviarPedidoPorWhatsAppAsync() As Task
        If pedido Is Nothing OrElse EnvioPorWhatsApp Is Nothing Then
            Return
        End If
        Await EnvioPorWhatsApp.EnviarPedido(pedido.empresa?.Trim(), pedido.numero)
    End Function

    ''' <summary>Nesto#570: la factura de la línea, por WhatsApp (en el menú de «Imprimir Factura», junto a «Enviar por correo…»).</summary>
    Public Property EnviarFacturaPorWhatsAppCommand As AsyncRelayCommand

    Friend Async Function EnviarFacturaPorWhatsAppAsync() As Task
        If Not CanImprimirFactura() OrElse EnvioPorWhatsApp Is Nothing Then
            Return
        End If
        Await EnvioPorWhatsApp.EnviarFactura(pedido.empresa?.Trim(), lineaActual.Factura?.Trim())
    End Function

    ' Sugerencia 1554 (María José, aprobada por Carlos 02/12/26): el correo y el móvil del cobro con tarjeta salen ya rellenos con
    ' los de la ficha del cliente (su contacto), editables. Solo se rellena lo vacío o lo que se rellenó solo antes (de otro cliente
    ' o contacto): lo tecleado no se pisa. Una sola llamada por ficha (no se repite con la misma) y solo si hay algo que rellenar.
    Private _versionContactoCobro As Integer
    Private _fichaContactoCobro As String
    Private _correoCobroRellenado As String
    Private _movilCobroRellenado As String

    Friend Async Function RellenarContactoCobroTarjetaAsync() As Task
        _versionContactoCobro += 1
        Dim version As Integer = _versionContactoCobro
        Dim empresa As String = pedido?.empresa?.Trim()
        Dim cliente As String = pedido?.cliente?.Trim()
        Dim contacto As String = pedido?.contacto?.Trim()
        ' Sin empresa, cliente o contacto aún no hay ficha que leer (no se llama a la API; ELMAH 03/12/26, «No existe el cliente 1/41223/»)
        If servicio Is Nothing OrElse String.IsNullOrWhiteSpace(empresa) OrElse String.IsNullOrWhiteSpace(cliente) OrElse String.IsNullOrWhiteSpace(contacto) Then
            Return
        End If
        Dim ficha As String = $"{empresa}|{cliente}|{contacto}"
        If ficha = _fichaContactoCobro Then
            Return
        End If
        If Not ContactoCobroTarjeta.HayQueRellenar(CobroTarjetaCorreo, _correoCobroRellenado, CobroTarjetaMovil, _movilCobroRellenado) Then
            Return
        End If
        Dim datos As DatosContactoCobroTarjeta = Nothing
        Try
            datos = Await servicio.LeerContactoCobroTarjeta(empresa, cliente, contacto)
        Catch ex As Exception
            datos = Nothing
        End Try
        If version <> _versionContactoCobro OrElse datos Is Nothing Then
            Return
        End If
        CobroTarjetaCorreo = ContactoCobroTarjeta.Aplicar(CobroTarjetaCorreo, _correoCobroRellenado, ContactoCobroTarjeta.Correo(datos.Personas))
        CobroTarjetaMovil = ContactoCobroTarjeta.Aplicar(CobroTarjetaMovil, _movilCobroRellenado, ContactoCobroTarjeta.Movil(datos.Telefono))
        _fichaContactoCobro = ficha
    End Function

    Private _enviarCobroTarjetaCommand As RelayCommand
    Public Property EnviarCobroTarjetaCommand As RelayCommand
        Get
            Return _enviarCobroTarjetaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_enviarCobroTarjetaCommand, value)
        End Set
    End Property
    Private Function CanEnviarCobroTarjeta() As Boolean
        Return (Not String.IsNullOrEmpty(CobroTarjetaCorreo) OrElse Not String.IsNullOrEmpty(CobroTarjetaMovil)) AndAlso CobroTarjetaImporte > 0
    End Function

    Private Async Sub OnEnviarCobroTarjeta()
        If Not dialogService.ShowConfirmationAnswer("Cobro tarjeta", "¿Desea enviar el enlace de cobro con tarjeta?") Then
            Return
        End If
        Try
            Dim respuesta = Await servicio.EnviarCobroTarjeta(CobroTarjetaCorreo, CobroTarjetaMovil, CobroTarjetaImporte, pedido.numero.ToString, pedido.empresa, pedido.cliente)
            Dim enlace As String = respuesta?.UrlPaginaPago
            Dim mensaje As String
            If Not String.IsNullOrEmpty(enlace) Then
                Clipboard.SetText(enlace)
                mensaje = "Enlace de pago copiado al portapapeles:" & vbCrLf & enlace
            Else
                mensaje = "Enlace de pago creado correctamente."
            End If
            ' NestoAPI#849: el pedido no se ha podido asociar al enlace (se ha creado igual): aviso, no error
            If Not String.IsNullOrEmpty(respuesta?.TextoAviso) Then
                mensaje &= vbCrLf & vbCrLf & "Aviso: " & respuesta.TextoAviso
            End If
            dialogService.ShowNotification("Cobro tarjeta", mensaje)
        Catch ex As Exception
            dialogService.ShowError("No se ha podido crear el enlace de pago: " & ex.Message)
        End Try
    End Sub

    ' Sugerencia 396 de Novedades (Paloma): junto al enlace de pago con tarjeta, un botón que copia de una vez
    ' el IBAN, el beneficiario, el concepto y el importe para que el cliente pague por transferencia.
    Public Property CopiarDatosTransferenciaCommand As AsyncRelayCommand

    ''' <summary>Dónde se copia el texto. Se cambia en los tests para no tocar el portapapeles de verdad.</summary>
    Public Property Portapapeles As IPortapapelesTexto = New PortapapelesTextoWpf()

    Public ReadOnly Property EsPrepagoPorTransferencia As Boolean
        Get
            ' Sugerencia 1686: también con plazos con entrada (los datos de los plazos del selector)
            Return pedido IsNot Nothing AndAlso DatosTransferenciaPedido.EsPrepagoPorTransferencia(pedido.formaPago, pedido.plazosPago, PlazoPagoCompleto)
        End Get
    End Property

    Private Function CanCopiarDatosTransferencia() As Boolean
        ' El concepto lleva el número de pedido: un pedido sin guardar aún no lo tiene
        Return EsPrepagoPorTransferencia AndAlso pedido.numero > 0
    End Function

    Private Sub NotificarCambioDatosTransferencia()
        OnPropertyChanged(NameOf(EsPrepagoPorTransferencia))
        OnPropertyChanged(NameOf(ToolTipCopiarDatosTransferencia)) ' Sugerencia 1686
        CopiarDatosTransferenciaCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>Pide los datos a la API, los copia y devuelve el texto copiado (Nothing si no se ha podido).</summary>
    Friend Async Function CopiarDatosTransferenciaAsync() As Task(Of String)
        If Not CanCopiarDatosTransferencia() Then
            Return Nothing
        End If
        ' Sugerencia 1686: la API calcula con el pedido guardado; con la forma o los plazos cambiados no casaría con la pantalla
        If FormaOPlazosPagoSinGuardar Then
            dialogService.ShowError(DatosTransferenciaPedido.GUARDE_ANTES_PLAZOS)
            Return Nothing
        End If
        Try
            Dim datos As DatosTransferenciaPedidoModel = Await servicio.LeerDatosTransferencia(pedido.empresa, pedido.numero)
            If datos Is Nothing OrElse String.IsNullOrWhiteSpace(datos.Texto) Then
                dialogService.ShowError("No se han podido leer los datos de transferencia del pedido.")
                Return Nothing
            End If
            Portapapeles.CopiarTexto(datos.Texto)
            dialogService.ShowNotification(DatosTransferenciaPedido.TITULO, DatosTransferenciaPedido.MENSAJE_COPIADOS & vbCrLf & vbCrLf & datos.Texto)
            Return datos.Texto
        Catch ex As Exception
            dialogService.ShowError("No se han podido copiar los datos de transferencia: " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private _cmdModificarPedido As RelayCommand
    Public Property cmdModificarPedido As RelayCommand
        Get
            Return _cmdModificarPedido
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdModificarPedido, value)
        End Set
    End Property
    ' NestoAPI#352: tipo de línea 3 = inmovilizado (mismo valor que Constantes.TiposLineaVenta
    ' .INMOVILIZADO del servidor; el cliente no tiene la constante).
    Private Const TIPO_LINEA_INMOVILIZADO As Byte = 3

    ''' <summary>
    ''' NestoAPI#352 (decisión Carlos 20/08/26): las líneas de inmovilizado comisionan por el
    ''' grupo que elige quien mete el pedido — el servidor rechaza la línea sin grupo (la
    ''' comisión nunca sale vacía en silencio). Antes de guardar, se pregunta el grupo (combo
    ''' con los de GruposProducto) para cada línea de inmovilizado NUEVA sin grupo. Devuelve
    ''' False si el usuario cancela alguna: el guardado se aborta sin tocar nada.
    ''' </summary>
    ''' <summary>
    ''' ELMAH 02/10/26 (Javier, 927535): dos líneas nuevas llegaron al PUT sin usuario y la API no las guardó
    ''' («El campo Usuario es obligatorio»). El usuario de la línea solo se ponía al terminar de cargar el producto.
    ''' Una línea nueva (id 0) solo la ha podido meter quien está editando el pedido en esta ventana: es su autor.
    ''' Las líneas que ya existían conservan el suyo.
    ''' </summary>
    Friend Shared Sub AsignarAutorLineasNuevas(lineas As IEnumerable(Of LineaPedidoVentaDTO), usuario As String)
        If lineas Is Nothing Then Return
        For Each linea In lineas.Where(Function(l) l.id = 0 AndAlso String.IsNullOrWhiteSpace(l.Usuario))
            linea.Usuario = usuario
        Next
    End Sub

    Public Async Function PedirGrupoParaInmovilizados() As Task(Of Boolean)
        Dim sinGrupo = pedido.Model.Lineas.Where(
            Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = TIPO_LINEA_INMOVILIZADO AndAlso
                String.IsNullOrWhiteSpace(l.GrupoProducto) AndAlso
                (pedido.numero = 0 OrElse l.id = 0)).ToList()
        If Not sinGrupo.Any() Then
            Return True
        End If

        Dim grupos As List(Of GrupoProductoDTO) = Await servicio.LeerGruposProducto()
        For Each linea In sinGrupo
            Dim descripcionLinea As String = If(String.IsNullOrWhiteSpace(linea.texto), linea.Producto, linea.texto.Trim())
            Dim grupoElegido As String = Nothing
            Dim parametrosDialogo As New ParametrosDialogo From {
                {"mensaje", $"La línea de inmovilizado '{descripcionLinea}' tiene que comisionar por un grupo de producto. ¿Por cuál comisiona?"},
                {"grupos", grupos}
            }
            dialogService.ShowDialog("SelectorGrupoComisionDialog", parametrosDialogo,
                Sub(r)
                    If r.Result = ResultadoBoton.OK Then
                        grupoElegido = r.Parameters.GetValue(Of String)("grupo")
                    End If
                End Sub)
            If String.IsNullOrWhiteSpace(grupoElegido) Then
                Return False
            End If
            linea.GrupoProducto = grupoElegido
        Next
        Return True
    End Function

    Private Async Sub OnModificarPedido()
        Await ModificarPedidoAsync()
    End Sub

    ''' <summary>Nesto#447: cuerpo del comando como Function (Task) para que las excepciones
    ''' sean observables (en un Async Sub escapan al DispatcherUnhandledException y tiran la
    ''' aplicación, como el NRE de ELMAH del 17/08 al pulsar Modificar sin pedido cargado).</summary>
    Public Async Function ModificarPedidoAsync() As Task
        If IsNothing(pedido) OrElse IsNothing(pedido.Model) OrElse IsNothing(pedido.Model.Lineas) Then
            Exit Function ' sin pedido cargado no hay nada que modificar
        End If

        ' Nesto#642: otra persona lo ha guardado desde que se cargó: no se guarda (la API también lo pararía con un 409)
        If PedidoCambiadoPorOtro Then
            Await ResolverPedidoCambiadoAsync(Nothing)
            Exit Function
        End If

        ' NestoAPI#352: las líneas de inmovilizado comisionan por el grupo que elige quien mete
        ' el pedido; el servidor las rechaza sin grupo. Se pregunta AQUÍ, antes de guardar.
        If Not Await PedirGrupoParaInmovilizados() Then
            Exit Function ' el usuario canceló la elección: no se guarda nada
        End If

        textoBusyIndicator = "Modificando pedido..."
        estaBloqueado = True

        ' Quitamos el vendedor por grupo ficticio que se creó al cargar el pedido (si sigue existiendo)
        If Not IsNothing(pedido.VendedoresGrupoProducto) Then
            Dim vendedorPorGrupo As VendedorGrupoProductoDTO = pedido.VendedoresGrupoProducto.FirstOrDefault
            If Not IsNothing(vendedorPorGrupo) AndAlso vendedorPorGrupo.vendedor = String.Empty Then
                Dim unused = pedido.VendedoresGrupoProducto.Remove(vendedorPorGrupo)
            End If
        End If

        ' Modificamos el usuario del pedido
        pedido.Model.Usuario = configuracion.usuario
        AsignarAutorLineasNuevas(pedido.Model.Lineas, configuracion.usuario)

        ' Issue #258: Eliminar líneas de producto (TipoLinea=1) sin referencia
        ' Esto evita enviar la línea en blanco que se crea al dar Enter tras la última referencia
        Dim lineasInvalidas = pedido.Model.Lineas.Where(
            Function(l) l.TipoLinea = 1 AndAlso String.IsNullOrWhiteSpace(l.Producto)
        ).ToList()
        For Each lineaInvalida In lineasInvalidas
            Dim unused = pedido.Model.Lineas.Remove(lineaInvalida)
            ' También quitar del wrapper para mantener sincronizado
            Dim wrapperInvalido = pedido.Lineas.FirstOrDefault(Function(w) w.Model Is lineaInvalida)
            If wrapperInvalido IsNot Nothing Then
                Dim unused2 = pedido.Lineas.Remove(wrapperInvalido)
            End If
        Next

        Dim rechazoConPicking As ModoConPickingException = Nothing
        Dim rechazoYaEnAgencia As PedidoYaEnAgenciaException = Nothing ' Nesto#629
        Dim rechazoPedidoCambiado As PedidoCambiadoException = Nothing ' Nesto#642
        Dim pedidoNuevoAmpliacion As Integer? = Nothing ' caso 931007
        Dim mensajePedidoNuevoAmpliacion As String = Nothing
        Dim modoDeseado As Byte = pedido.ModoServicio
        PrepararServirPendienteParaGuardar() ' NestoAPI#688
        Dim guardado As Boolean = False ' NestoAPI#606
        EmpezarGuardadoPedido() ' Nesto#642
        Dim inicioGuardado As Date = Ahora.Invoke() ' Nesto#658: la versión que devuelva incluye todo lo guardado hasta aquí
        Dim versionAntesDeGuardar As String = pedido.Model.Version
        Dim recogeEnTiendaTocado As Boolean = pedido.Model.RecogeEnTiendaTocado ' Nesto#503: tras guardar se vuelve a leer
        pedido.Model.ConfirmarFechaEntregaLejana = False ' NestoAPI#712: cada guardado vuelve a preguntar si hace falta
        RestoAlContadoException.OlvidarAceptacion(pedido.Model) ' 15/12/26: la aceptación vale solo para este guardado
        Dim cambioEntregaNota As Boolean = False
        Dim quitoDescuentoSoloEnStock As Boolean = False ' NestoAPI#889
        Dim adoptadoTrasGuardar As Boolean = False
        Dim falloTrasCrear As Exception = Nothing ' novedad 1453
        Dim pedidoBorradoAlGuardar As Boolean = False ' NestoAPI#538
        Try
            Dim esPedidoNuevo As Boolean = pedido.numero = 0
            Dim crearModificarEx As Exception = Nothing

            Await PreguntarCampanasAntesDeGuardarAsync(esPedidoNuevo) ' Feria online 11/26 (contado) y NestoAPI#889 (solo en stock)
            quitoDescuentoSoloEnStock = pedido.Model.CampanaSoloEnStock = AvisoCampanaSoloEnStock.QUITAR_DESCUENTO

            If esPedidoNuevo Then
                Try
                    Dim numeroPedidoCreado As Integer = Await CrearPedidoPreguntandoAsync() ' NestoAPI#712 y resto al contado (15/12/26)
                    pedido.numero = numeroPedidoCreado
                Catch ex As ValidationException
                    crearModificarEx = ex
                End Try

                If crearModificarEx IsNot Nothing Then
                    ' NestoAPI#501: quien puede forzar son Dirección, Almacén, Tiendas con todas las
                    ' líneas en su almacén Y quien tenga el parámetro de usuario. Leerlo es asíncrono,
                    ' así que se comprueba fuera del Catch.
                    If Not Await PuedeOmitirValidacion() Then
                        Throw crearModificarEx
                    End If

                    ' Preguntar al usuario si desea forzar la creación
                    Dim mensaje As String = crearModificarEx.Message & vbCrLf & "¿Desea crearlo de todos modos?"
                    Dim confirmar As Boolean = Await dialogService.ShowConfirmationAsync("Pedido no válido", mensaje)

                    If confirmar Then
                        pedido.Model.CreadoSinPasarValidacion = True
                        ' 15/12/26: si ya aceptó el resto al contado en el primer intento, no se vuelve a preguntar
                        Dim numeroPedidoCreado As Integer = Await RestoAlContadoException.GuardarPreguntando(pedido.Model, Function() servicio.CrearPedido(pedido.Model), AddressOf PreguntarFechaEntregaLejana)
                        pedido.numero = numeroPedidoCreado
                    Else
                        Throw crearModificarEx
                    End If
                End If
                Try ' novedad 1453: el pedido YA está creado; lo que falle a partir de aquí es de la pantalla
                ' NestoAPI#889: avisos del alta («solo en stock», lo partido con QuitarDescuento, curso vendido a mano)
                AvisoPedidoModel.MostrarCursosVendidosAMano(AvisoPedidoModel.DelAlta(pedido.Model), Sub(titulo, mensaje) dialogService.ShowNotification(titulo, mensaje))
                OnPropertyChanged(NameOf(EstaCreandoPedido))
                OnPropertyChanged(NameOf(TextoBotonGuardar))
                NotificarCambioNotaEntrega() ' Nesto#579: la casilla ya no se puede tocar
                Await VincularFacturaOriginalTrasCrearAsync() ' Nesto#579

                ' Publicar evento con datos completos del cliente
                ' Calcular tieneProductos desde el wrapper (no desde el modelo)
                Dim tieneProductos As Boolean = False
                If Not IsNothing(pedido.Lineas) AndAlso pedido.Lineas.Count > 0 Then
                    ' Contar líneas con tipoLinea = 1
                    tieneProductos = pedido.Lineas.Any(Function(l) Not IsNothing(l.tipoLinea) AndAlso l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1)
                End If

                Dim eventArgs As New PedidoCreadoEventArgs With {
                    .Pedido = pedido.Model,
                    .NombreCliente = If(DireccionEntregaSeleccionada?.nombre, String.Empty),
                    .DireccionCliente = If(DireccionEntregaSeleccionada?.direccion, String.Empty),
                    .DireccionCompletaCliente = DireccionEntregaSeleccionada?.direccionCompleta,
                    .CodigoPostal = If(DireccionEntregaSeleccionada?.codigoPostal, String.Empty),
                    .Poblacion = If(DireccionEntregaSeleccionada?.poblacion, String.Empty),
                    .Provincia = If(DireccionEntregaSeleccionada?.provincia, String.Empty),
                    .TieneProductos = tieneProductos
                }
                messenger.Send(New PedidoCreadoMensaje(eventArgs))
                Titulo = $"Pedido Venta ({pedido.numero})"
                ' Carlos 04/12/25: Actualizar snapshot después de crear (Issue #254)
                _snapshotPedidoGuardado = pedido.Model.CrearSnapshot()
                _fotoAlCargar = FotoTrasGuardar() ' Nesto#642: recién creado, sus líneas no tienen Nº de orden: sin foto
                adoptadoTrasGuardar = AdoptarPedidoGuardadoSiLoHay() ' Nesto#642 (ampliación): salvo que la API devuelva el pedido creado
                AnotarVersionTrasGuardar(versionAntesDeGuardar, inicioGuardado) ' Nesto#658
                AlCambiarElPedidoEnPantalla() ' Nesto#642: ya tiene número: al grupo de SignalR del pedido nuevo
                Catch ex As Exception
                    falloTrasCrear = ex
                End Try
            Else
                Dim avisosModificacion As List(Of AvisoPedidoModel) = Nothing
                Try
                    avisosModificacion = Await GuardadoPedidoConAvisos.GuardarPreguntando(pedido.Model, Function() ModificarPreguntandoPortesNotaAsync(), AddressOf PreguntarFechaEntregaLejana,
                                                                                          AddressOf ElegirAmpliacionEnPreparacion, preguntarPorDefectoNo:=AddressOf PreguntarPorDefectoNo) ' NestoAPI#712, Nesto#567, caso 931007 y cobro de más (22/12/26)
                Catch ex As ValidationException
                    crearModificarEx = ex
                End Try

                If crearModificarEx IsNot Nothing Then
                    ' NestoAPI#501: mismo criterio que al crear, parámetro de usuario incluido.
                    If Not Await PuedeOmitirValidacion() Then
                        ' 17/12/26 (Novedades 1258): quien no puede modificarlo «de todos modos» puede pedir autorización de los cambios.
                        ' No se guarda nada: el pedido sigue como estaba y la pantalla se queda con lo tecleado.
                        Select Case Await OfrecerPedirAutorizacionAsync(pedido.Model, crearModificarEx.Message)
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.NoOfrecida
                                Throw crearModificarEx
                            Case Else
                                Exit Try
                        End Select
                    End If

                    ' Preguntar al usuario si desea forzar la modificación
                    Dim mensaje As String = crearModificarEx.Message & vbCrLf & "¿Desea modificarlo de todos modos?"
                    Dim confirmar As Boolean = Await dialogService.ShowConfirmationAsync("Pedido no válido", mensaje)

                    If confirmar Then
                        pedido.Model.CreadoSinPasarValidacion = True
                        avisosModificacion = Await InscripcionesEventoAnularException.GuardarPreguntando(pedido.Model,
                            Function() PedidoSinLineasException.GuardarPreguntando(pedido.Model,
                                Function() RestoAlContadoException.GuardarPreguntando(pedido.Model,
                                    Function() ProductosRepetidosException.GuardarPreguntando(pedido.Model,
                                        Function() CobroSuperaTotalException.GuardarPreguntando(pedido.Model, Function() ModificarPreguntandoPortesNotaAsync(), AddressOf PreguntarPorDefectoNo),
                                        AddressOf PreguntarFechaEntregaLejana),
                                    AddressOf PreguntarFechaEntregaLejana),
                                AddressOf PreguntarFechaEntregaLejana),
                            AddressOf PreguntarFechaEntregaLejana) ' Nesto#567, NestoAPI#538, productos repetidos (11/12/26), resto al contado (15/12/26) y cobro de más (22/12/26)
                    Else
                        Throw crearModificarEx
                    End If
                End If

                If pedido.Model.PedidoBorradoEnServidor Then
                    pedidoBorradoAlGuardar = True ' NestoAPI#538: se ha quedado sin líneas y ha dicho que se borre
                    Exit Try
                End If
                dialogService.ShowNotification("Pedido Modificado", "Pedido " + pedido.numero.ToString + " modificado correctamente")
                ' Carlos 04/12/25: Actualizar snapshot después de guardar (Issue #254)
                _snapshotPedidoGuardado = pedido.Model.CrearSnapshot()
                _fotoAlCargar = FotoTrasGuardar() ' Nesto#642
                adoptadoTrasGuardar = AdoptarPedidoGuardadoSiLoHay() ' Nesto#642 (ampliación): el pedido tal como ha quedado
                AnotarVersionTrasGuardar(versionAntesDeGuardar, inicioGuardado) ' Nesto#658
                messenger.Send(New PedidoModificadoMensaje(pedido.Model))
                cambioEntregaNota = avisosModificacion IsNot Nothing AndAlso avisosModificacion.Any(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_CAMBIO_ENTREGA_NOTA)
                ' Nesto#420: avisos operativos del servidor (p. ej. reembolso del envío sin ajustar)
                Await ProcesarAvisosModificacion(avisosModificacion)
                pedidoNuevoAmpliacion = AmpliacionPedidoEnPreparacion.PedidoNuevo(avisosModificacion) ' caso 931007
                mensajePedidoNuevoAmpliacion = avisosModificacion?.FirstOrDefault(Function(a) a?.Tipo = AmpliacionEnPreparacionPreguntando.TIPO_AVISO_PEDIDO_NUEVO)?.Mensaje
            End If

            ' Issue #135: Gestionar etiqueta de recogida
            If falloTrasCrear Is Nothing Then
                Await GestionarEtiquetaRecogida()
            End If
            guardado = True
            OlvidarCampanaSoloEnStock() ' NestoAPI#889: la elección valía para este guardado (y sus reintentos)
        Catch ex As GuardadoCanceladoPorFechaEntregaException
            ' NestoAPI#712: ha dicho que la fecha de entrega no es correcta; se vuelve a editar sin más mensajes
        Catch ex As ModoConPickingException
            rechazoConPicking = ex ' Nesto#489: en VB no se puede esperar un diálogo dentro del Catch
        Catch ex As FechaEntregaAgenciaRechazadaException
            ' Nesto#629 (NestoAPI#722): la agencia no acepta la fecha nueva (o no contesta). No se ha guardado nada: el pedido
            ' se queda en pantalla con sus cambios para que corrija la fecha.
            dialogService.ShowError(ex.Message)
        Catch ex As PedidoYaEnAgenciaException
            rechazoYaEnAgencia = ex ' Nesto#629: el diálogo con el botón de logística va fuera del Catch
        Catch ex As PedidoCambiadoException
            rechazoPedidoCambiado = ex ' Nesto#642: el diálogo (¿recargar?) va fuera del Catch
        Catch ex As ModoServicioNoPermitidoException
            ' Nesto#484 / NestoAPI#518: el modo ya no tiene sentido; se enseña el mensaje y se preselecciona el que sí.
            dialogService.ShowError(ex.Message)
            If ex.ModoSugerido.HasValue Then
                CambiarAModoValido(ex.ModoSugerido.Value, Nothing, avisar:=False)
            End If
        Catch ex As ValidationException
            dialogService.ShowError("Error de validación:" + vbCrLf + ex.Message)
        Catch ex As PedidoSinLineasException
            ' NestoAPI#538: se queda sin líneas y no se puede borrar (o la API no ha podido borrarlo): su mensaje tal cual; no se ha
            ' guardado nada y el pedido se queda en pantalla con lo tecleado.
            dialogService.ShowError(ex.Message)
        Catch ex As ProductosRepetidosException
            ' 11/12/26: productos repetidos que la API no deja confirmar: su mensaje tal cual; no se ha guardado nada.
            dialogService.ShowError(ex.Message)
        Catch ex As RestoAlContadoException
            ' 15/12/26: resto al contado que la API no deja aceptar: su mensaje tal cual; no se ha guardado nada.
            dialogService.ShowError(ex.Message)
        Catch ex As CobroSuperaTotalException
            ' 22/12/26: cobro de más que la API no deja confirmar: su mensaje tal cual; no se ha guardado nada.
            dialogService.ShowError(ex.Message)
        Catch ex As PortesNotaEnvioException
            ' Incidencia 1790: a la nota le corresponden portes y la API no ofrece cómo cobrarlos: su mensaje tal cual; no se ha guardado nada.
            dialogService.ShowError(ex.Message)
        Catch ex As PedidoAjenoException
            ' Permisos de los pedidos (02/12/26): 403 PEDIDO_AJENO (solo con el control encendido; en sombra no llega). Su mensaje de
            ' usted tal cual; no se ha guardado nada y el pedido se queda en pantalla con lo tecleado.
            dialogService.ShowError(ex.Message)
        Catch ex As Exception
            ' Nesto#493 / NestoAPI#542: un modo de facturación no permitido llega como 400 de texto (sin código):
            ' se enseña el mensaje de la API tal cual y se vuelve a preguntar qué modos valen, para que el combo
            ' deshabilite el que no.
            dialogService.ShowError(ex.Message)
            DeshacerRecogeEnTiendaSiLoRechaza(ex.Message) ' Nesto#503: el 400 de la API, tal cual
            VolverAPedirModosFacturacion()
        Finally
            estaBloqueado = False
            CrearAlbaranVentaCommand.NotifyCanExecuteChanged()
            CrearFacturaVentaCommand.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
            RestoAlContadoException.OlvidarAceptacion(pedido.Model) ' 15/12/26: no viaja en el guardado siguiente
            TerminarGuardadoPedido() ' Nesto#642: el «pedidoCambiado» que llegó mientras, ya con la versión nueva
        End Try

        If falloTrasCrear IsNot Nothing Then
            Await ReleerTrasFalloAlTerminarDeCrearAsync(falloTrasCrear) ' novedad 1453
            Return
        End If

        If pedidoBorradoAlGuardar Then
            TrasBorrarPedidoSinLineas() ' NestoAPI#538
            Return
        End If

        If rechazoPedidoCambiado IsNot Nothing Then
            Await ResolverPedidoCambiadoAsync(rechazoPedidoCambiado) ' Nesto#642
            Return
        End If

        ' Caso 931007: lo añadido ha ido a un pedido nuevo: se dice, se ofrece abrirlo y se vuelve a leer este (ya sin lo añadido)
        If guardado AndAlso pedidoNuevoAmpliacion.HasValue Then
            Await ResolverPedidoNuevoAmpliacionAsync(pedidoNuevoAmpliacion.Value, mensajePedidoNuevoAmpliacion)
            Return
        End If

        If rechazoConPicking IsNot Nothing Then
            Await ResolverModoConPicking(rechazoConPicking, modoDeseado)
        End If

        If rechazoYaEnAgencia IsNot Nothing AndAlso pedido IsNot Nothing Then
            Await AvisoLogisticaAplazamiento.OfrecerAsync(dialogService, servicio, pedido.empresa, pedido.numero, rechazoYaEnAgencia)
        End If

        ' Nesto#503: la API ha cambiado la ruta y ha quitado o puesto los portes y la comisión: se vuelve a leer el pedido
        ' (la carga ya pide la fecha de entrega, el cheque y el cupón)
        ' NestoAPI#889: con «QuitarDescuento» la API ha partido líneas; si no ha devuelto el pedido tal como ha quedado, se relee
        ' Incidencia 1790: al cambiar la entrega de una nota la API cambia ruta, fechas, modo y comentarios
        If guardado AndAlso (recogeEnTiendaTocado OrElse cambioEntregaNota OrElse (quitoDescuentoSoloEnStock AndAlso Not adoptadoTrasGuardar)) AndAlso pedido IsNot Nothing AndAlso pedido.numero > 0 Then
            Await CargarPedidoAsync(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
            Return
        End If

        ' NestoAPI#606: guardar puede cambiar el día (líneas, modo...). Ya sin bloquear la pantalla.
        If guardado Then
            ActualizarHuellaTrasGuardar() ' Carlos 26/11/26: la huella de la versión que acaba de quedar
            Await CargarFechaEntregaAgenciaAsync()
            Await CargarChequeRegaloAsync() ' NestoAPI#593 (c5): el cheque puede haber pasado a este pedido o haberse soltado
            Await CargarCuponAsync() ' Nesto#518: el cupón puede haber pasado a este pedido o haberse soltado
        End If
    End Function

    ''' <summary>
    ''' Novedad 1453 (pedido 931726): el pedido se ha creado en el servidor, pero lo que la pantalla hace después (adoptar el
    ''' pedido guardado, la foto, el aviso a la lista…) ha fallado. Sin esto la pantalla se quedaba con las líneas sin Nº de
    ''' orden y la versión de antes, y el siguiente guardado mandaba un PUT sin las líneas guardadas que la API tomó por
    ''' «pasar a presupuesto» (la línea quedó en -3). Se dice y se vuelve a leer el pedido tal como ha quedado.
    ''' </summary>
    Friend Async Function ReleerTrasFalloAlTerminarDeCrearAsync(fallo As Exception) As Task
        If pedido Is Nothing OrElse pedido.numero <= 0 Then
            Return
        End If
        Dim numero As Integer = pedido.numero
        dialogService.ShowError(TextoFalloAlTerminarDeCrear(numero, fallo?.Message))
        Await CargarPedidoAsync(New ResumenPedido With {.empresa = pedido.empresa, .numero = numero})
    End Function

    Friend Shared Function TextoFalloAlTerminarDeCrear(numero As Integer, detalle As String) As String
        Dim texto As String = $"El pedido {numero} se ha creado, pero la pantalla no ha podido terminar de ponerse al día. " &
            "Se vuelve a leer del servidor tal como ha quedado; revíselo antes de seguir."
        If Not String.IsNullOrWhiteSpace(detalle) Then
            texto &= vbCrLf & vbCrLf & "Detalle: " & detalle.Trim()
        End If
        Return texto
    End Function

    ''' <summary>
    ''' Feria online 12-16/11/26: antes de CREAR el pedido (o presupuesto), si lleva productos de una campaña que exige pago al
    ''' contado y no va ya al contado, la API lo dice y se pregunta. Sí → plazos de pago al contado (la forma de pago no se
    ''' toca); No → sigue igual. Si la consulta falla, no se pregunta nada. Solo se llama justo antes del primer POST.
    ''' </summary>
    Friend Async Function ProponerContadoPorCampanaAsync() As Task
        If pedido?.Model Is Nothing Then
            Return
        End If
        If Await AvisoCondicionesCampana.PreguntarYAplicar(pedido.Model,
                Function() servicio.ConsultarAvisoCondicionesCampana(pedido.Model),
                Function(titulo, mensaje) dialogService.ShowConfirmationAsync(titulo, mensaje)) Then
            pedido.plazosPago = pedido.Model.plazosPago ' para que la pantalla lo enseñe
        End If
    End Function

    ''' <summary>
    ''' NestoAPI#889 (Black Friday 2026, Carlos 24/11/26): por defecto lo que no hay en stock de una campaña «solo en stock» va sin su
    ''' descuento; si la API lo dice, se pregunta (Sí → QuitarDescuento, No → MantenerDescuento). Si ya está puesto (reintento del
    ''' mismo guardado) se respeta. Si la consulta falla, no se pregunta.
    ''' </summary>
    Friend Async Function PreguntarCampanaSoloEnStockAsync() As Task
        If pedido?.Model Is Nothing Then
            Return
        End If
        Await AvisoCampanaSoloEnStock.PreguntarYAplicar(pedido.Model,
                Function() servicio.ConsultarAvisoCampanaSoloEnStock(pedido.Model),
                Function(titulo, mensaje) dialogService.ShowConfirmationAsync(titulo, mensaje))
    End Function

    ''' <summary>
    ''' Las preguntas de campaña antes de guardar (primero el contado, después «solo en stock»). Al crear, siempre; al modificar, solo
    ''' si este guardado cambia algo que importa respecto a lo cargado o guardado la última vez (<see cref="ReglaPreguntasCampanaAlModificar"/>).
    ''' </summary>
    Friend Async Function PreguntarCampanasAntesDeGuardarAsync(esPedidoNuevo As Boolean) As Task
        If pedido?.Model Is Nothing Then
            Return
        End If
        If esPedidoNuevo Then
            Await ProponerContadoPorCampanaAsync()
            Await PreguntarCampanaSoloEnStockAsync()
            Return
        End If
        Dim original As PedidoVentaDTO = _fotoAlCargar
        Dim preguntarStock As Boolean = ReglaPreguntasCampanaAlModificar.HayQuePreguntarStock(original, pedido.Model)
        If ReglaPreguntasCampanaAlModificar.HayQuePreguntarContado(original, pedido.Model) Then
            Await ProponerContadoPorCampanaAsync()
        End If
        If preguntarStock Then
            Await PreguntarCampanaSoloEnStockAsync()
        End If
    End Function

    ''' <summary>NestoAPI#889: la elección vale para un guardado (con sus reintentos); el siguiente vuelve a decidir.</summary>
    Private Sub OlvidarCampanaSoloEnStock()
        If pedido?.Model IsNot Nothing Then
            pedido.Model.CampanaSoloEnStock = Nothing
        End If
    End Sub

    ''' <summary>NestoAPI#712: «La fecha de entrega de las líneas es el miércoles 27/10/2027 (dentro de 365 días). ¿Es correcta?»</summary>
    Private Function PreguntarFechaEntregaLejana(titulo As String, mensaje As String) As Task(Of Boolean)
        Return dialogService.ShowConfirmationAsync(titulo, mensaje)
    End Function

    ''' <summary>22/12/26: las preguntas con consecuencias (lo cobrado que sobra con el cambio), con «No» como botón por defecto.</summary>
    Private Function PreguntarPorDefectoNo(titulo As String, mensaje As String) As Task(Of Boolean)
        Return Task.FromResult(dialogService.ShowConfirmationAnswer(titulo, mensaje, True))
    End Function

    ''' <summary>El PUT, con la pregunta de los portes si es una nota de entrega que pasa a enviarse (incidencia 1790).</summary>
    Private Function ModificarPreguntandoPortesNotaAsync() As Task(Of List(Of AvisoPedidoModel))
        Return PortesNotaEnvioException.GuardarPreguntando(pedido.Model, Function() servicio.modificarPedido(pedido.Model), AddressOf ElegirPortesNota)
    End Function

    ''' <summary>El código de la opción elegida de las que manda la API (como mucho, las dos primeras), o Nothing si cancela.</summary>
    Friend Function ElegirPortesNota(aviso As PortesNotaEnvioException) As String
        Const CANCELAR As String = "Cancelar"
        Dim boton As Func(Of PortesNotaEnvioException.Opcion, String) =
            Function(o) If(o.Codigo = PortesNotaEnvioException.OPCION_FACTURA_SOLO_PORTES, "Factura solo de los portes", If(o.Texto, o.Codigo))
        If aviso.Opciones.Count > 1 Then
            Select Case ConfirmacionConBotones.PreguntarTres(dialogService, PortesNotaEnvioException.TITULO, aviso.Pregunta(),
                                                             boton(aviso.Opciones(0)), boton(aviso.Opciones(1)), CANCELAR)
                Case ResultadoBoton.OK
                    Return aviso.Opciones(0).Codigo
                Case ResultadoBoton.No
                    Return aviso.Opciones(1).Codigo
                Case Else
                    Return Nothing
            End Select
        End If
        Return If(ConfirmacionConBotones.Preguntar(dialogService, PortesNotaEnvioException.TITULO, aviso.Pregunta(), boton(aviso.Opciones(0)),
                                                   CANCELAR, porDefectoNo:=True), aviso.Opciones(0).Codigo, Nothing)
    End Function

    ''' <summary>
    ''' El POST del pedido nuevo con sus preguntas: fecha de entrega lejana (NestoAPI#712) y, 15/12/26, el resto al contado de un pedido
    ''' «Por entregas» con plazos partidos (se manda AvisaRestoAlContado; con «Sí» se repite aceptando, con «No» no se crea nada).
    ''' </summary>
    Private Function CrearPedidoPreguntandoAsync() As Task(Of Integer)
        Return FechaEntregaLejanaException.GuardarPreguntando(pedido.Model,
            Function() RestoAlContadoException.GuardarPreguntando(pedido.Model, Function() servicio.CrearPedido(pedido.Model), AddressOf PreguntarFechaEntregaLejana),
            AddressOf PreguntarFechaEntregaLejana)
    End Function

    ''' <summary>Caso 931007: el pedido está en preparación: pedido nuevo con lo añadido, pedírselo a Almacén o cancelar.</summary>
    Friend Function ElegirAmpliacionEnPreparacion(rechazo As PedidoEnPreparacionException) As String
        Return AmpliacionPedidoEnPreparacion.Elegir(dialogService, rechazo)
    End Function

    ''' <summary>
    ''' Caso 931007: tras guardar con «PedidoNuevo», lo añadido ya no está en este pedido (está en el nuevo): se dice con el número y se
    ''' ofrece abrirlo, y se vuelve a leer este para que la pantalla no siga enseñando lo que se ha ido.
    ''' </summary>
    Friend Async Function ResolverPedidoNuevoAmpliacionAsync(pedidoNuevo As Integer, mensaje As String) As Task
        Dim empresa As String = pedido?.empresa
        Dim numero As Integer = If(pedido?.numero, 0)
        Await AmpliacionPedidoEnPreparacion.OfrecerAbrirAsync(dialogService, abridorPedidos, empresa, pedidoNuevo, mensaje)
        If numero > 0 Then
            Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresa, .numero = numero})
        End If
    End Function

#Region "NestoAPI#593 (c5): cheque regalo"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioChequesRegalo As Nesto.Infrastructure.Services.IServicioChequesRegalo

    ''' <summary>El cheque regalo del cliente del pedido (nada si no tiene, si la campaña está apagada o si la API falla).</summary>
    Public ReadOnly Property ChequeRegalo As New Nesto.Infrastructure.Models.ChequeRegaloVista()

    Private _versionChequeRegalo As Integer

    Public Property AnadirChequeRegaloCommand As RelayCommand

    ''' <summary>
    ''' GET api/ChequesRegalo/Cliente al abrir el pedido (o al ponerle cliente a uno nuevo) y después de guardarlo. Si
    ''' mientras tanto se abre otro pedido, la respuesta del anterior se descarta. Nunca lanza: es una ayuda.
    ''' </summary>
    Friend Async Function CargarChequeRegaloAsync() As Task
        _versionChequeRegalo += 1
        Dim version As Integer = _versionChequeRegalo
        Dim servicioCheques = ServicioChequesRegalo
        Dim empresa As String = pedido?.empresa
        Dim cliente As String = pedido?.cliente
        If servicioCheques Is Nothing OrElse String.IsNullOrWhiteSpace(cliente) Then
            ChequeRegalo.Limpiar()
            NotificarChequeRegalo()
            Return
        End If
        Dim cheque As Nesto.Infrastructure.Models.ChequeRegaloClienteDTO = Nothing
        Try
            cheque = Await servicioCheques.LeerDelCliente(empresa, cliente)
        Catch ex As Exception
            cheque = Nothing
        End Try
        If version <> _versionChequeRegalo Then
            Return
        End If
        ChequeRegalo.Aplicar(cheque)
        NotificarChequeRegalo()
    End Function

    ''' <summary>El pedido ya lleva una línea del producto del cheque (puesta con el botón o tecleada a mano).</summary>
    Public ReadOnly Property PedidoLlevaChequeRegalo As Boolean
        Get
            Dim cheque = ChequeRegalo.Cheque
            Return cheque IsNot Nothing AndAlso pedido?.Lineas IsNot Nothing AndAlso
                pedido.Lineas.Any(Function(l) Nesto.Infrastructure.Models.ReglasChequeRegalo.EsLineaDelCheque(cheque, l.Producto))
        End Get
    End Property

    ''' <summary>
    ''' Cheque disponible y el pedido sin su línea: aviso con «Añadir el cheque regalo». Carlos (23/10/26, pedido 928889): no en
    ''' el pedido cuya factura generó el cheque (la API lo rechaza al guardar) ni en uno sin nada pendiente (servido o facturado
    ''' entero: no hay a qué descontarlo).
    ''' </summary>
    Public ReadOnly Property MostrarAvisoChequeRegalo As Boolean
        Get
            Return ChequeRegalo.SePuedeUsar AndAlso Not PedidoLlevaChequeRegalo AndAlso PedidoTieneAlgoPendiente AndAlso Not EsPedidoDeLaFacturaOrigen
        End Get
    End Property

    ''' <summary>Pedido nuevo (sin líneas) o con alguna línea sin albaranar (presupuesto, pendiente o en curso).</summary>
    Private ReadOnly Property PedidoTieneAlgoPendiente As Boolean
        Get
            Return pedido?.Lineas Is Nothing OrElse Not pedido.Lineas.Any() OrElse
                pedido.Lineas.Any(Function(l) l.estado <= Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO)
        End Get
    End Property

    ''' <summary>Alguna línea es de la factura que generó el cheque: es su pedido de origen.</summary>
    Private ReadOnly Property EsPedidoDeLaFacturaOrigen As Boolean
        Get
            Dim origen As String = ChequeRegalo.Cheque?.FacturaOrigen?.Trim()
            Return Not String.IsNullOrEmpty(origen) AndAlso pedido?.Lineas IsNot Nothing AndAlso
                pedido.Lineas.Any(Function(l) String.Equals(l.Factura?.Trim(), origen, StringComparison.OrdinalIgnoreCase))
        End Get
    End Property

    ''' <summary>
    ''' Añade la línea del cheque (producto del GET) y deja que el guardado normal la mande. Va ya como la dejará el
    ''' servidor (cantidad −1, precio = importe, sin descuentos) para que el total que se ve cuadre; el servidor la
    ''' normaliza igual venga como venga. Si no llega al mínimo, al guardar se enseña su mensaje.
    ''' </summary>
    Friend Sub AnadirChequeRegalo()
        Dim cheque = ChequeRegalo.Cheque
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse cheque Is Nothing OrElse Not MostrarAvisoChequeRegalo Then
            Return
        End If
        Dim modelo As LineaPedidoVentaWrapper = pedido.Lineas.FirstOrDefault(
            Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1 AndAlso Not String.IsNullOrWhiteSpace(l.Producto) AndAlso l.estado <= 1)
        Dim almacenLinea As String = If(modelo?.Almacen, AlmacenUsuario)
        Dim formaVentaLinea As String = If(modelo?.formaVenta, FormaVentaUsuario)
        Dim nueva As New LineaPedidoVentaDTO With {
            .estado = If(pedido.EsPresupuesto, -3S, 1S),
            .tipoLinea = 1,
            .Producto = cheque.Producto.Trim(),
            .texto = Nesto.Infrastructure.Models.ReglasChequeRegalo.TextoLinea(cheque),
            .Cantidad = -1,
            .PrecioUnitario = cheque.Importe,
            .DescuentoLinea = 0,
            .DescuentoProducto = 0,
            .AplicarDescuento = False,
            .fechaEntrega = If(modelo IsNot Nothing, modelo.fechaEntrega, fechaEntrega),
            .almacen = almacenLinea,
            .formaVenta = formaVentaLinea,
            .iva = modelo?.iva,
            .PorcentajeIva = If(modelo IsNot Nothing, modelo.Model.PorcentajeIva, 0D),
            .PorcentajeRecargoEquivalencia = If(modelo IsNot Nothing, modelo.Model.PorcentajeRecargoEquivalencia, 0D),
            .Usuario = configuracion?.usuario,
            .EsFicticio = True
        }
        pedido.Lineas.Add(New LineaPedidoVentaWrapper(nueva))
        NotificarChequeRegalo()
        OnActualizarTotales()
    End Sub

    Private Sub NotificarChequeRegalo()
        OnPropertyChanged(NameOf(ChequeRegalo))
        OnPropertyChanged(NameOf(PedidoLlevaChequeRegalo))
        OnPropertyChanged(NameOf(MostrarAvisoChequeRegalo))
        AnadirChequeRegaloCommand?.NotifyCanExecuteChanged()
    End Sub

#End Region

#Region "Nesto#518 (NestoAPI#613): cupón de descuento"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioCupones As Nesto.Infrastructure.Services.IServicioCupones

    ''' <summary>El cupón del cliente que se ofrece en este pedido, o el que ya lleva (nada si no tiene o si la API falla).</summary>
    Public ReadOnly Property Cupon As New Nesto.Infrastructure.Models.CuponVista()

    Private _versionCupon As Integer

    Public Property AnadirCuponCommand As RelayCommand
    Public Property QuitarCuponCommand As RelayCommand
    Public Property AdelantarCuponCommand As AsyncRelayCommand

    ''' <summary>
    ''' GET api/Clientes/{empresa}/{cliente}/Cupones?todos=true al abrir el pedido (o al ponerle cliente a uno nuevo) y después de
    ''' guardarlo: todos, para reconocer el que ya está aplicado en este pedido. Si mientras tanto se abre otro pedido, la
    ''' respuesta del anterior se descarta. Nunca lanza: es una ayuda.
    ''' </summary>
    Friend Async Function CargarCuponAsync() As Task
        _versionCupon += 1
        Dim version As Integer = _versionCupon
        Dim servicio = ServicioCupones
        Dim empresa As String = pedido?.empresa
        Dim cliente As String = pedido?.cliente
        Dim numero As Integer = If(pedido Is Nothing, 0, pedido.numero)
        If servicio Is Nothing OrElse String.IsNullOrWhiteSpace(cliente) Then
            Cupon.Limpiar()
            NotificarCupon()
            Return
        End If
        Dim cupones As List(Of Nesto.Infrastructure.Models.CuponDTO) = Nothing
        Try
            cupones = Await servicio.LeerDelCliente(empresa, cliente, True)
        Catch ex As Exception
            cupones = Nothing
        End Try
        If version <> _versionCupon Then
            Return
        End If
        Cupon.Aplicar(Nesto.Infrastructure.Models.ReglasCupon.ElegirParaPedido(cupones, If(numero = 0, CType(Nothing, Integer?), numero)))
        NotificarCupon()
    End Function

#Region "Nesto#562 (NestoAPI#723): P.O. obligatorio por cliente"
    Private _versionSuPedido As Integer
    Private _suPedidoObligatorio As Boolean
    ''' <summary>El cliente del pedido exige el P.O. («Su pedido») en todos sus pedidos: se resalta el campo.</summary>
    Public Property SuPedidoObligatorio As Boolean
        Get
            Return _suPedidoObligatorio
        End Get
        Set(value As Boolean)
            If SetProperty(_suPedidoObligatorio, value) Then
                OnPropertyChanged(NameOf(EtiquetaSuPedido))
                OnPropertyChanged(NameOf(TooltipSuPedido))
                OnPropertyChanged(NameOf(FaltaSuPedido))
            End If
        End Set
    End Property

    Public ReadOnly Property EtiquetaSuPedido As String
        Get
            Return If(SuPedidoObligatorio, ReglaSuPedidoObligatorio.TEXTO_ETIQUETA_OBLIGATORIO, ReglaSuPedidoObligatorio.TEXTO_ETIQUETA_NORMAL)
        End Get
    End Property

    Public ReadOnly Property TooltipSuPedido As String
        Get
            Return If(SuPedidoObligatorio, ReglaSuPedidoObligatorio.TOOLTIP_OBLIGATORIO, Nothing)
        End Get
    End Property

    ''' <summary>El cliente exige el P.O. y el pedido no lo tiene (el campo se marca en rojo).</summary>
    Public ReadOnly Property FaltaSuPedido As Boolean
        Get
            Return ReglaSuPedidoObligatorio.Falta(SuPedidoObligatorio, pedido?.suPedido)
        End Get
    End Property

    ''' <summary>
    ''' Pregunta a la API si el cliente del pedido exige el P.O. Si mientras tanto se abre otro pedido, la respuesta del
    ''' anterior se descarta. Nunca lanza: es una ayuda; quien manda al grabar y al facturar es el servidor.
    ''' </summary>
    Friend Async Function CargarSuPedidoObligatorioAsync() As Task
        _versionSuPedido += 1
        Dim version As Integer = _versionSuPedido
        Dim empresa As String = pedido?.empresa
        Dim cliente As String = pedido?.cliente
        SuPedidoObligatorio = False
        If servicio Is Nothing OrElse String.IsNullOrWhiteSpace(cliente) Then
            Return
        End If
        Dim exige As Boolean
        Try
            exige = Await servicio.LeerSuPedidoObligatorio(empresa, cliente)
        Catch ex As Exception
            exige = False
        End Try
        If version = _versionSuPedido Then
            SuPedidoObligatorio = exige
        End If
    End Function

    ''' <summary>Solo Administración, Dirección e Informática pueden poner el P.O. en una factura emitida (la API contesta 403 a los demás).</summary>
    Public ReadOnly Property PuedePonerSuPedidoFactura As Boolean
        Get
            Return configuracion IsNot Nothing AndAlso
                (configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) OrElse
                 configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) OrElse
                 configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA))
        End Get
    End Property

    Public Property PonerSuPedidoFacturaCommand As AsyncRelayCommand

    ''' <summary>
    ''' Botón «Poner P.O.»: pide el P.O. y lo pone en la factura de la línea seleccionada, y en su pedido, sin abonarla
    ''' (PUT Facturas/{empresa}/{numero}/SuPedido). Al reimprimirla ya sale con él.
    ''' </summary>
    Public Async Function PonerSuPedidoFacturaAsync() As Task
        Dim factura As String = lineaActual?.Factura?.Trim()
        If pedido Is Nothing OrElse String.IsNullOrWhiteSpace(factura) Then
            Return
        End If
        Dim texto As String = dialogService.GetText("Poner P.O. en la factura",
            $"Escriba el P.O. («Su pedido») que debe llevar la factura {factura}. También se pondrá en el pedido {pedido.numero}.",
            If(pedido.suPedido?.Trim(), String.Empty))
        If String.IsNullOrWhiteSpace(texto) Then
            Return ' canceló o lo dejó en blanco: no se toca nada
        End If
        texto = texto.Trim()
        If texto.Length > ReglaSuPedidoObligatorio.LONGITUD_MAXIMA Then
            dialogService.ShowError($"El P.O. no puede tener más de {ReglaSuPedidoObligatorio.LONGITUD_MAXIMA} caracteres (tiene {texto.Length}).")
            Return
        End If
        Try
            Dim respuesta As SuPedidoFacturaModel = Await ConVersionAlDiaAsync(Function() servicio.PonerSuPedidoFactura(pedido.empresa, factura, texto)) ' Nesto#642
            Dim puesto As String = If(String.IsNullOrWhiteSpace(respuesta?.SuPedido), texto, respuesta.SuPedido.Trim())
            ' El servidor también lo ha puesto en el pedido: así un «Guardar» posterior no lo vuelve a dejar como estaba
            pedido.suPedido = puesto
            If _snapshotPedidoGuardado IsNot Nothing Then
                _snapshotPedidoGuardado.suPedido = puesto
            End If
            dialogService.ShowNotification("P.O. puesto", ReglaSuPedidoObligatorio.TextoPuesto(respuesta, factura))
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido poner el P.O. en la factura {factura}: {If(ex.InnerException?.Message, ex.Message)}")
        End Try
    End Function
#End Region

    ''' <summary>La línea del cupón del pedido (la del producto del cupón), o nada.</summary>
    Friend ReadOnly Property LineaCupon As LineaPedidoVentaWrapper
        Get
            If pedido?.Lineas Is Nothing Then
                Return Nothing
            End If
            Return pedido.Lineas.FirstOrDefault(Function(l) Nesto.Infrastructure.Models.ReglasCupon.EsLineaDeCupon(l.Producto, Cupon.Cupon))
        End Get
    End Property

    ''' <summary>El pedido ya lleva una línea de cupón (de antes, puesta con el botón o de la tienda).</summary>
    Public ReadOnly Property PedidoLlevaCupon As Boolean
        Get
            Return LineaCupon IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' Cupón que se puede usar, el pedido sin línea de cupón y con alguna línea de producto pendiente de albarán: aviso con
    ''' «Añadir el cupón». Incidencia 1505: en un pedido ya albaranado o facturado no se ofrece (ver MotivoCuponNoSePuedeAnadir).
    ''' </summary>
    Public ReadOnly Property MostrarAvisoCupon As Boolean
        Get
            Return Cupon.SePuedeUsar AndAlso Not PedidoLlevaCupon AndAlso MotivoCuponNoSePuedeAnadir Is Nothing
        End Get
    End Property

    ''' <summary>
    ''' Incidencia 1505 (Paloma, 27/11/26): «Este pedido ya está facturado: el cupón se puede usar en el próximo pedido.» cuando
    ''' todas las líneas de producto están ya en albarán o factura; si no, nada. La regla, en ReglasCupon.MotivoNoSePuedeAnadir.
    ''' </summary>
    Public ReadOnly Property MotivoCuponNoSePuedeAnadir As String
        Get
            If pedido?.Lineas Is Nothing Then
                Return Nothing
            End If
            Return Nesto.Infrastructure.Models.ReglasCupon.MotivoNoSePuedeAnadir(
                pedido.Lineas.Where(Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1 AndAlso
                                        Not Nesto.Infrastructure.Models.ReglasCupon.EsLineaDeCupon(l.Producto, Cupon.Cupon)).
                              Select(Function(l) l.estado))
        End Get
    End Property

    ''' <summary>
    ''' Incidencia 1505: el cliente tiene un cupón (que vale ya o que se puede adelantar) pero este pedido ya no puede llevarlo:
    ''' en lugar del botón, el mensaje del cupón y el motivo.
    ''' </summary>
    Public ReadOnly Property MostrarCuponNoAplicable As Boolean
        Get
            Return (Cupon.SePuedeUsar OrElse Cupon.SePuedeAdelantar) AndAlso Not PedidoLlevaCupon AndAlso MotivoCuponNoSePuedeAnadir IsNot Nothing
        End Get
    End Property

    ' Incidencia 1505: la línea puesta con «Añadir el cupón» y la foto del guardado de ese momento. En cuanto el pedido se guarda
    ' (o se vuelve a leer) la foto es otra y la línea ya no está «sin guardar».
    Private _lineaCuponSinGuardar As LineaPedidoVentaWrapper
    Private _snapshotAlAnadirCupon As PedidoVentaDTO

    ''' <summary>
    ''' Incidencia 1505 (Paloma, 27/11/26): se ha añadido la línea del cupón y el pedido no se ha guardado desde entonces. Cuenta
    ''' como cambio sin guardar (TieneCambiosSinGuardar), porque la foto del guardado solo compara la cabecera.
    ''' </summary>
    Public ReadOnly Property HayCuponSinGuardar As Boolean
        Get
            Return _lineaCuponSinGuardar IsNot Nothing AndAlso pedido?.Lineas IsNot Nothing AndAlso
                pedido.Lineas.Contains(_lineaCuponSinGuardar) AndAlso ReferenceEquals(_snapshotPedidoGuardado, _snapshotAlAnadirCupon)
        End Get
    End Property

    ''' <summary>«El cupón no quedará aplicado hasta que guarde el pedido.» mientras HayCuponSinGuardar; si no, nada.</summary>
    Public ReadOnly Property AvisoCuponSinGuardar As String
        Get
            Return If(HayCuponSinGuardar, Nesto.Infrastructure.Models.ReglasCupon.AVISO_SIN_GUARDAR, Nothing)
        End Get
    End Property

    ''' <summary>
    ''' Nesto#648 (NestoAPI#885): el cupón todavía no vale (Emitido), la API dice que se puede adelantar y el pedido no lleva
    ''' ninguno: aviso con «Usar ya (excepción)». Sin SePuedeAdelantar no se ve nada (como antes).
    ''' </summary>
    Public ReadOnly Property MostrarAvisoCuponAdelantable As Boolean
        Get
            Return Cupon.SePuedeAdelantar AndAlso Not PedidoLlevaCupon AndAlso MotivoCuponNoSePuedeAnadir Is Nothing ' incidencia 1505
        End Get
    End Property

    ''' <summary>
    ''' «Usar ya (excepción)»: pide el motivo, POST api/Cupones/{codigo}/Adelantar y, si va bien, pone el cupón ya activo en el
    ''' aviso de siempre para que se añada con «Añadir el cupón» (no se añade solo). Si la API falla, se enseña su mensaje.
    ''' </summary>
    Friend Async Function AdelantarCuponAsync() As Task
        If Not MostrarAvisoCuponAdelantable Then
            Return
        End If
        Dim resultado = Await Nesto.Infrastructure.Services.AdelantoCupon.PedirMotivoYAdelantarAsync(ServicioCupones, dialogService, Cupon.Cupon)
        If Not resultado.Adelantado Then
            Return
        End If
        If resultado.Cupon Is Nothing Then
            Await CargarCuponAsync()
            Return
        End If
        _versionCupon += 1 ' lo que estuviera leyéndose ya no vale
        Cupon.Aplicar(resultado.Cupon)
        NotificarCupon()
    End Function

    ''' <summary>
    ''' La línea del cupón todavía se puede quitar: ni en albarán ni en factura ni con picking. Al guardar sin ella, el servidor
    ''' devuelve el cupón a Activo.
    ''' </summary>
    Public ReadOnly Property SePuedeQuitarCupon As Boolean
        Get
            Dim linea = LineaCupon
            ' El picking, del modelo: LineaPedidoVentaWrapper.picking no se rellena desde el modelo
            Return linea IsNot Nothing AndAlso linea.estado <= 1 AndAlso linea.Model.picking = 0
        End Get
    End Property

    ''' <summary>«El pedido lleva el cupón EV-2610-7K3Q de 50 €…» para la banda del cupón aplicado.</summary>
    Public ReadOnly Property TextoCuponAplicado As String
        Get
            Dim linea = LineaCupon
            If linea Is Nothing Then
                Return Nothing
            End If
            Dim c = Cupon.Cupon
            Dim queCupon As String = If(c IsNot Nothing AndAlso Nesto.Infrastructure.Models.ReglasCupon.EstaEnElPedido(c, pedido?.numero),
                $"el cupón {c.Codigo?.Trim()} de {Nesto.Infrastructure.Models.ReglasCupon.Euros(c.Importe)} (IVA incluido)",
                "un cupón de descuento")
            If Not SePuedeQuitarCupon Then
                Return $"El pedido lleva {queCupon}. La línea ya está servida o en picking: no se puede quitar."
            End If
            Return $"El pedido lleva {queCupon}. Si lo quita y guarda, el cupón vuelve a estar disponible para otro pedido."
        End Get
    End Property

    ''' <summary>
    ''' Añade la línea del cupón con su código (CodigoCupon) y deja que el guardado normal la mande. Va ya como la dejará el
    ''' servidor (cantidad −1, base = importe / (1 + IVA + RE) con los porcentajes de la primera línea, sin descuentos) para que
    ''' el total que se ve cuadre. Si no llega al mínimo, al guardar se enseña el mensaje de la API.
    ''' </summary>
    Friend Sub AnadirCupon()
        Dim c = Cupon.Cupon
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse c Is Nothing OrElse Not MostrarAvisoCupon Then
            Return
        End If
        Dim modelo As LineaPedidoVentaWrapper = pedido.Lineas.FirstOrDefault(
            Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1 AndAlso Not String.IsNullOrWhiteSpace(l.Producto) AndAlso l.estado <= 1)
        Dim porcentajeIva As Decimal = If(modelo IsNot Nothing AndAlso modelo.Model.PorcentajeIva > 0, modelo.Model.PorcentajeIva, 0.21D)
        Dim porcentajeRecargo As Decimal = If(modelo IsNot Nothing, modelo.Model.PorcentajeRecargoEquivalencia, 0D)
        Dim conIva As Boolean = Not String.IsNullOrWhiteSpace(pedido.iva)
        Dim nueva As New LineaPedidoVentaDTO With {
            .estado = If(pedido.EsPresupuesto, -3S, 1S),
            .tipoLinea = 1,
            .CodigoCupon = c.Codigo.Trim(),
            .Producto = Nesto.Infrastructure.Models.ReglasCupon.ProductoDe(c),
            .texto = Nesto.Infrastructure.Models.ReglasCupon.TextoLinea(c),
            .Cantidad = -1,
            .PrecioUnitario = Nesto.Infrastructure.Models.ReglasCupon.BaseLinea(c.Importe, conIva, porcentajeIva * 100D, porcentajeRecargo * 100D),
            .DescuentoLinea = 0,
            .DescuentoProducto = 0,
            .AplicarDescuento = False,
            .fechaEntrega = If(modelo IsNot Nothing, modelo.fechaEntrega, fechaEntrega),
            .almacen = If(modelo?.Almacen, AlmacenUsuario),
            .formaVenta = If(modelo?.formaVenta, FormaVentaUsuario),
            .iva = modelo?.iva,
            .PorcentajeIva = If(conIva, porcentajeIva, 0D),
            .PorcentajeRecargoEquivalencia = If(conIva, porcentajeRecargo, 0D),
            .Usuario = configuracion?.usuario,
            .EsFicticio = True
        }
        Dim lineaNueva As New LineaPedidoVentaWrapper(nueva)
        pedido.Lineas.Add(lineaNueva)
        _lineaCuponSinGuardar = lineaNueva ' incidencia 1505: hasta que se guarde
        _snapshotAlAnadirCupon = _snapshotPedidoGuardado
        NotificarCupon()
        OnActualizarTotales()
    End Sub

    ''' <summary>Quita la línea del cupón; al guardar, el servidor suelta el cupón (vuelve a Activo).</summary>
    Friend Sub QuitarCupon()
        Dim linea = LineaCupon
        If linea Is Nothing OrElse Not SePuedeQuitarCupon Then
            Return
        End If
        Dim unused = pedido.Lineas.Remove(linea)
        NotificarCupon()
        OnActualizarTotales()
    End Sub

    Private Sub NotificarCupon()
        OnPropertyChanged(NameOf(Cupon))
        OnPropertyChanged(NameOf(PedidoLlevaCupon))
        OnPropertyChanged(NameOf(MostrarAvisoCupon))
        OnPropertyChanged(NameOf(MostrarAvisoCuponAdelantable))
        OnPropertyChanged(NameOf(SePuedeQuitarCupon))
        OnPropertyChanged(NameOf(TextoCuponAplicado))
        OnPropertyChanged(NameOf(MotivoCuponNoSePuedeAnadir)) ' incidencia 1505
        OnPropertyChanged(NameOf(MostrarCuponNoAplicable))
        OnPropertyChanged(NameOf(HayCuponSinGuardar))
        OnPropertyChanged(NameOf(AvisoCuponSinGuardar))
        AnadirCuponCommand?.NotifyCanExecuteChanged()
        QuitarCuponCommand?.NotifyCanExecuteChanged()
        AdelantarCuponCommand?.NotifyCanExecuteChanged()
    End Sub

#End Region

#Region "NestoAPI#606: qué día se entrega el pedido a la agencia"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioFechaEntregaAgencia As Nesto.Infrastructure.Services.IServicioFechaEntregaAgencia

    ''' <summary>El «hoy» con el que se dice «hoy»/«mañana» (fijo en los tests).</summary>
    Friend Property Hoy As Func(Of Date) = Function() Date.Today

    ''' <summary>La calculada ahora («Se entrega a la agencia el jueves 15/10», con el motivo en el tooltip) y, si no
    ''' coincide, la que se prometió al crear el pedido («Prometida: …»).</summary>
    Public ReadOnly Property FechaEntregaAgencia As New Nesto.Infrastructure.Models.FechaEntregaAgenciaVista()

    Private _versionFechaEntregaAgencia As Integer

    ''' <summary>
    ''' GET api/PedidosVenta/{empresa}/{numero}/FechaEntregaAgencia. Al abrir el pedido y al guardarlo. Un pedido sin grabar
    ''' no tiene fecha que pedir; si la API falla o es anterior al endpoint no se enseña nada. Si mientras tanto se abre
    ''' otro pedido, la respuesta del anterior se descarta.
    ''' </summary>
    Friend Async Function CargarFechaEntregaAgenciaAsync() As Task
        RefrescarDondeEstaLoQueFalta() ' «¿Dónde está lo que falta?»: va con la fecha (al abrir y al guardar el pedido)
        _versionFechaEntregaAgencia += 1
        Dim version As Integer = _versionFechaEntregaAgencia
        Dim servicioFecha = ServicioFechaEntregaAgencia
        If pedido Is Nothing OrElse pedido.numero <= 0 OrElse servicioFecha Is Nothing Then
            FechaEntregaAgencia.Limpiar()
            Return
        End If
        Dim fecha As Nesto.Infrastructure.Models.FechaEntregaAgenciaDTO = Nothing
        Try
            fecha = Await servicioFecha.CalcularPedido(pedido.empresa, pedido.numero).ConfigureAwait(True)
        Catch ex As Exception
            fecha = Nothing ' es una ayuda: sin respuesta no se enseña nada
        End Try
        If version <> _versionFechaEntregaAgencia Then
            Return
        End If
        AplicarRecogidaAFechaEntrega() ' Novedad 1745: la casilla de este pedido
        FechaEntregaAgencia.Aplicar(fecha, Hoy.Invoke())
    End Function

#End Region

#Region "«¿Dónde está lo que falta?» (pedido 930942, 19/11/26)"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioDondeEstaLoQueFalta As Nesto.Infrastructure.Services.IServicioDondeEstaLoQueFalta

    Private _dondeEstaLoQueFalta As Nesto.Infrastructure.Models.DondeEstaLoQueFaltaVista
    ''' <summary>Una línea por producto que no está en Algete (dónde está y, si viene de camino, quién la lleva), o el mensaje.</summary>
    Public ReadOnly Property DondeEstaLoQueFalta As Nesto.Infrastructure.Models.DondeEstaLoQueFaltaVista
        Get
            If _dondeEstaLoQueFalta Is Nothing Then
                _dondeEstaLoQueFalta = New Nesto.Infrastructure.Models.DondeEstaLoQueFaltaVista(Function() ServicioDondeEstaLoQueFalta)
            End If
            Return _dondeEstaLoQueFalta
        End Get
    End Property

    Private _dondeEstaAbierto As Boolean
    ''' <summary>
    ''' La sección plegable «¿Dónde está lo que falta?». Se pide a la API al abrirla (no al abrir el pedido: casi nunca hace falta) y
    ''' al volver a cargar el MISMO pedido con ella abierta (tras guardar). Al cambiar de pedido se cierra.
    ''' </summary>
    Public Property DondeEstaAbierto As Boolean
        Get
            Return _dondeEstaAbierto
        End Get
        Set(value As Boolean)
            If SetProperty(_dondeEstaAbierto, value) Then
                If value Then
                    Dim unused = PedirDondeEstaLoQueFaltaAsync()
                Else
                    DondeEstaLoQueFalta.Limpiar()
                End If
            End If
        End Set
    End Property

    ''' <summary>Friend para los tests.</summary>
    Friend Function PedirDondeEstaLoQueFaltaAsync() As Task
        If pedido Is Nothing OrElse pedido.numero <= 0 Then
            DondeEstaLoQueFalta.Limpiar()
            Return Task.CompletedTask
        End If
        Return DondeEstaLoQueFalta.MostrarAsync(pedido.empresa, pedido.numero)
    End Function

    ''' <summary>Al cargar o guardar el pedido: si se ve el de otro pedido, se cierra; si es el mismo y está abierto, se vuelve a pedir.</summary>
    Friend Sub RefrescarDondeEstaLoQueFalta()
        If Not DondeEstaAbierto Then
            Return
        End If
        If pedido Is Nothing OrElse Not DondeEstaLoQueFalta.Pedido.HasValue OrElse DondeEstaLoQueFalta.Pedido.Value <> pedido.numero Then
            DondeEstaAbierto = False
            Return
        End If
        Dim unused = PedirDondeEstaLoQueFaltaAsync()
    End Sub

#End Region

    ''' <summary>
    ''' Nesto#489 / NestoAPI#533: la API no deja cambiar el modo porque el pedido ya tiene picking. El pedido no se
    ''' ha guardado: se vuelve a enseñar el modo guardado y se ofrece pedirle el cambio a almacén.
    ''' </summary>
    Private Async Function ResolverModoConPicking(ex As ModoConPickingException, modoDeseado As Byte) As Task
        RestaurarModoGuardado()
        Await SolicitudCambioModoAlmacen.OfrecerAsync(dialogService, servicio, pedido.empresa, pedido.numero, modoDeseado, ex.Message)
    End Function

    ''' <summary>Nesto#489: vuelve a poner en pantalla el modo del pedido guardado (sin contarlo como elección del
    ''' usuario ni disparar la validación de «servir junto», porque es lo que ya estaba grabado).</summary>
    Friend Sub RestaurarModoGuardado()
        If pedido Is Nothing OrElse _snapshotPedidoGuardado Is Nothing Then
            Return
        End If
        _aplicandoModoAutomatico = True
        _restaurandoModoGuardado = True
        Try
            pedido.ModoServicio = ModosServicio.Efectivo(_snapshotPedidoGuardado.modoServicio, _snapshotPedidoGuardado.servirJunto)
            ' Tal cual estaba (un pedido anterior al modo lo tiene a Nothing), para no dejarlo como «cambiado».
            pedido.Model.modoServicio = _snapshotPedidoGuardado.modoServicio
            pedido.Model.servirJunto = _snapshotPedidoGuardado.servirJunto
        Finally
            _aplicandoModoAutomatico = False
            _restaurandoModoGuardado = False
        End Try
        _modoElegidoEnEstaEdicion = False
        AvisoModoServicio = Nothing
    End Sub

    ''' <summary>Toma el pedido en pantalla como el guardado (lo que hace la carga). Para los tests.</summary>
    Friend Sub MarcarComoGuardado()
        _snapshotPedidoGuardado = pedido?.Model?.CrearSnapshot()
        _fotoAlCargar = FotoTrasGuardar() ' Nesto#642: lo de la pantalla es lo guardado
    End Sub

    ''' <summary>NestoAPI#494: agencia 0 en CrearEtiquetaPendiente = que la elija el comparador de la API.</summary>
    Friend Const AGENCIA_LA_ELIGE_EL_COMPARADOR As Integer = 0

    Public Async Function GestionarEtiquetaRecogida() As Task
        Dim etiquetaExistente = ListaEnlacesSeguimiento?.FirstOrDefault(Function(e) e.Retorno > 0)
        Dim teniaRecogida = etiquetaExistente IsNot Nothing

        If RecogerProducto AndAlso Not teniaRecogida Then
            ' Crear etiqueta pendiente de recogida. NestoAPI#494 (28/09/26): la agencia la elige el
            ' comparador de la API en modo envío + retorno (antes GLS, o la del primer envío del pedido).
            Try
                Await ConVersionAlDiaAsync(Function() servicio.CrearEtiquetaPendiente(pedido.empresa, pedido.numero, AGENCIA_LA_ELIGE_EL_COMPARADOR, 1)) ' Nesto#642
            Catch ex As Exception
                dialogService.ShowError("Error al crear etiqueta de recogida: " & ex.Message)
            End Try
        ElseIf Not RecogerProducto AndAlso teniaRecogida AndAlso etiquetaExistente.Estado < 0 Then
            ' Nesto#427: la etiqueta pendiente puede haberse creado a mano en la pantalla de
            ' Agencias con dirección o reembolso personalizados (el DTO no los trae, así que no
            ' se puede distinguir): borrarla sin preguntar perdía esos datos en silencio y al
            ' remarcar la casilla se creaba una nueva con los datos por defecto.
            Dim confirmado As Boolean = Await dialogService.ShowConfirmationAsync(
                "Eliminar etiqueta de recogida",
                $"Se va a eliminar la etiqueta de recogida pendiente {etiquetaExistente.Numero} ({etiquetaExistente.AgenciaNombre}).{vbCrLf}" &
                $"Si se creó a mano con dirección o reembolso personalizados, esos datos se perderán.{vbCrLf}¿Eliminarla?")
            If Not confirmado Then
                RecogerProducto = True ' la etiqueta se queda: la casilla vuelve a su estado
                Return
            End If
            ' Eliminar etiqueta pendiente de recogida
            Try
                Await ConVersionAlDiaAsync(Function() servicio.EliminarEtiquetaPendiente(etiquetaExistente.Numero)) ' Nesto#642
            Catch ex As Exception
                dialogService.ShowError("Error al eliminar etiqueta de recogida: " & ex.Message)
            End Try
        End If

        ' Recargar enlaces de seguimiento
        ListaEnlacesSeguimiento = Await servicio.CargarEnlacesSeguimiento(pedido.empresa, pedido.numero)
    End Function

    Private _cmdPonerDescuentoPedido As RelayCommand
    Public Property cmdPonerDescuentoPedido As RelayCommand
        Get
            Return _cmdPonerDescuentoPedido
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdPonerDescuentoPedido, value)
        End Set
    End Property
    Private Function CanPonerDescuentoPedido() As Boolean
        Return Not IsNothing(pedido) AndAlso Not IsNothing(pedido.Lineas)
    End Function
    Private Sub OnPonerDescuentoPedido()
        For Each linea In pedido.Lineas.Where(Function(l) l.AplicarDescuento AndAlso l.estado >= -1 AndAlso l.estado <= 1 AndAlso Not l.picking > 0)
            linea.DescuentoLinea = descuentoPedido
        Next
        OnPropertyChanged(NameOf(pedido))
    End Sub

    Public Property AbrirEnlaceSeguimientoCommand As AsyncRelayCommand(Of EnvioAgenciaDTO)

    ''' <summary>Novedad 1743: el mismo paso que Agencias › «Abrir seguimiento» (sustituible en los tests).</summary>
    Friend Property MostradorSeguimientoEnvio As ControlesUsuario.Services.IMostradorSeguimientoEnvio

    ''' <summary>
    ''' Novedad 1743 (21/12/26): el enlace de la columna «Enlace» ya no abre el navegador directamente (Nesto va por escritorio remoto
    ''' y el navegador se abría en el servidor, donde la web de CTT no enseña nada): pide el seguimiento a la API y enseña sus pasos en
    ''' la ventana «Seguimiento del envío». Si la agencia no los da, o la API es anterior o falla, abre el enlace como antes. Nada
    ''' propio de ninguna agencia.
    ''' </summary>
    Friend Async Function AbrirSeguimientoAsync(envio As EnvioAgenciaDTO) As Task
        If envio Is Nothing OrElse MostradorSeguimientoEnvio Is Nothing Then
            Return
        End If
        Await MostradorSeguimientoEnvio.Mostrar(envio.Numero, envio.EnlaceSeguimiento, If(pedido Is Nothing, String.Empty, pedido.numero.ToString()))
    End Function

    ''' <summary>Prueba de entrega por agencia (10/11/26): el mismo paso que Agencias › Tramitados (sustituible en los tests).</summary>
    Friend Property MostradorPruebaEntrega As ControlesUsuario.Services.IMostradorPruebaEntrega

    ''' <summary>
    ''' La prueba de entrega de UN envío del pedido (cada fila de la lista de envíos lleva su botón, visible si está entregado).
    ''' Cualquier agencia: si la agencia no la da, la API lo dice. Sin CanExecute: el botón de cada fila se ve o no por su estado.
    ''' </summary>
    Public Property VerPruebaEntregaCommand As AsyncRelayCommand(Of EnvioAgenciaDTO)
    Friend Async Function VerPruebaEntregaAsync(envio As EnvioAgenciaDTO) As Task
        If envio Is Nothing OrElse MostradorPruebaEntrega Is Nothing OrElse envio.Estado <> Constantes.Agencias.ESTADO_ENTREGADO_ENVIO Then
            Return
        End If
        Await MostradorPruebaEntrega.Mostrar(envio.Numero, If(pedido Is Nothing, String.Empty, pedido.numero.ToString()))
    End Function

    ' Issue NestoAPI#161: Validar si se puede desmarcar "Servir junto".
    ' El checkbox del XAML dispara este comando en su evento Unchecked.
    ' Si el backend devuelve PuedeDesmarcar=false, se revierte la marca y se
    ' muestra el mensaje al usuario.
    Public Property cmdValidarServirJunto As RelayCommand
    ' Nesto#476: modo que tenía el pedido antes del último cambio del selector. La validación de
    ' «desmarcar servir junto» solo aplica al SALIR del modo 1: ni al cargar el pedido, ni al
    ' revertir, ni al pasar de un modo parcial a otro (ya se validó al dejar el 1).
    Private _modoServicioPrevio As Byte = ModosServicio.SEGUN_VAYA_ENTRANDO
    ' Sugerencia 1340: el modo «todo junto» del que se salió (1 o 6), al que se vuelve si no se puede salir.
    Private _modoJuntoAlQueVolver As Byte = ModosServicio.TODO_JUNTO

    Private Async Sub OnValidarServirJunto()
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing Then Return
        If pedido.servirJunto Then Return  ' Se está marcando, no desmarcando

        Try
            Dim respuesta = Await ValidarDesmarcarServirJunto(pedido.Lineas).ConfigureAwait(True)

            ' Nesto#452: si el servidor deniega porque hay líneas que se quedarían pendientes (muestras
            ' MMP o bonificados sin stock), en vez de mandar a la usuaria a borrarlas a mano y volver a
            ' desmarcar, se lo ofrecemos en el mismo paso. Nunca se borra nada sin su confirmación, y
            ' antes de borrar se revalida SIN esas líneas: si el desmarcado sigue denegado por otro
            ' motivo, el pedido no se toca.
            Dim lineasABorrar As New List(Of LineaPedidoVentaWrapper)
            If Not respuesta.PuedeDesmarcar Then
                lineasABorrar = LineasQueImpidenDesmarcar(pedido.Lineas, respuesta.ProductosProblematicos)
                If Not SePuedeOfrecerBorrarlas(lineasABorrar, respuesta.ProductosProblematicos) Then
                    RevertirDesmarcadoServirJunto()
                    dialogService.ShowError(respuesta.Mensaje)
                    Return
                End If
                ' Nesto#527: los textos nombran el modo elegido (la casilla «Servir junto» ya no existe).
                Dim modoElegido As Byte = pedido.ModoServicio
                If Not dialogService.ShowConfirmationAnswer("Modo de servicio", ConstruirOfertaBorrarYDesmarcar(lineasABorrar, modoElegido, _modoJuntoAlQueVolver)) Then
                    RevertirDesmarcadoServirJunto()
                    Return
                End If
                Dim lineasQueQuedan = pedido.Lineas.Where(Function(l) Not lineasABorrar.Contains(l)).ToList()
                respuesta = Await ValidarDesmarcarServirJunto(lineasQueQuedan).ConfigureAwait(True)
                If Not respuesta.PuedeDesmarcar Then
                    Dim modoAlQueVuelve As Byte = _modoJuntoAlQueVolver
                    RevertirDesmarcadoServirJunto()
                    dialogService.ShowError($"No se ha borrado ninguna línea: aunque se borraran, el pedido seguiría sin poder pasar a «{ModosServicio.Nombre(modoElegido)}» y se queda en «{ModosServicio.Nombre(modoAlQueVuelve)}». " & respuesta.Mensaje)
                    Return
                End If
            End If

            ' Avisos no-bloqueantes al desmarcar: comisión contra reembolso (NestoAPI#187) y
            ' aparición de portes por líneas sobre pedido (NestoAPI#211/Nesto#365). Se muestran
            ' juntos en una confirmación; si el usuario cancela, revertimos el desmarcado.
            Dim avisos As New List(Of String)
            If Not String.IsNullOrEmpty(respuesta.Aviso) Then
                avisos.Add(respuesta.Aviso)
            End If
            Dim avisoPortes = ConstruirAvisoPortesAlDesmarcar(respuesta.BaseImponibleSinServirJunto)
            If Not String.IsNullOrEmpty(avisoPortes) Then
                avisos.Add(avisoPortes)
            End If

            If avisos.Any() Then
                Dim mensaje = String.Join(Environment.NewLine & Environment.NewLine, avisos)
                If Not dialogService.ShowConfirmationAnswer("Servir Junto", mensaje) Then
                    RevertirDesmarcadoServirJunto()
                    Return
                End If
            End If

            ' Nesto#452: solo ahora, con el desmarcado aceptado por el servidor y por la usuaria,
            ' se quitan del pedido las líneas que lo impedían.
            For Each linea In lineasABorrar
                Dim unused = pedido.Lineas.Remove(linea)
            Next
        Catch ex As Exception
            ' Fail-safe: si la validación falla por red o error inesperado, dejamos pasar.
        End Try
    End Sub

    Private Sub RevertirDesmarcadoServirJunto()
        ' Nesto#476: vuelve el selector y, con él, servirJunto. Sugerencia 1340: al «todo junto» que tenía (1 o 6).
        pedido.ModoServicio = If(ModosServicio.EsTodoJunto(_modoJuntoAlQueVolver), _modoJuntoAlQueVolver, ModosServicio.TODO_JUNTO)
        OnPropertyChanged(NameOf(pedido))
    End Sub

    ''' <summary>
    ''' Pide al servidor si se puede desmarcar "servir junto" con las líneas indicadas (todas las del
    ''' pedido, o las que quedarían tras borrar las problemáticas en Nesto#452).
    ''' </summary>
    Private Function ValidarDesmarcarServirJunto(lineas As IEnumerable(Of LineaPedidoVentaWrapper)) As Task(Of ValidarServirJuntoResponse)
        Dim almacenPedido As String = If(pedido.Lineas.FirstOrDefault()?.Almacen, "ALG")
        ' NestoAPI#175: marcamos como candidato a bonificado Ganavisiones toda línea
        ' a 0 EUR sin oferta. El servidor confirma contra la tabla Ganavision y
        ' descarta los falsos positivos (MMP, regalos por importe, etc.).
        Dim lineasDelPedido = lineas _
            .Where(Function(l) l.tipoLinea = 1 AndAlso Not String.IsNullOrWhiteSpace(l.producto) AndAlso l.Cantidad > 0) _
            .Select(Function(l) New ProductoBonificadoConCantidadRequest With {
                .ProductoId = l.producto,
                .Cantidad = CInt(l.Cantidad),
                .EsBonificadoGanavisiones = l.BaseImponible = 0 AndAlso (Not l.oferta.HasValue OrElse l.oferta.Value = 0)
            }) _
            .ToList()

        ' NestoAPI#211/Nesto#365: líneas de producto para que el backend calcule la base de
        ' portes que quedaría al desmarcar servir junto (excluyendo las líneas sobre pedido).
        Dim lineasParaPortes = lineas _
            .Where(Function(l) l.tipoLinea = 1 AndAlso Not String.IsNullOrWhiteSpace(l.producto)) _
            .Select(Function(l) New LineaPortesServirJuntoDTO With {
                .ProductoId = l.producto,
                .Almacen = l.Almacen,
                .Estado = l.estado,
                .Cantidad = CInt(l.Cantidad),
                .BaseImponible = l.BaseImponible
            }) _
            .ToList()

        ' NestoAPI#187: pasamos los datos del pedido para que el backend evalúe si
        ' aplica comisión contra reembolso y nos devuelva el aviso correspondiente.
        Return _servicioServirJunto.Validar(
            almacenPedido,
            New List(Of ProductoBonificadoConCantidadRequest)(),
            lineasDelPedido,
            pedido.formaPago,
            pedido.plazosPago,
            pedido.ccc,
            pedido.periodoFacturacion,
            pedido.notaEntrega,
            lineasParaPortes,
            pedido.numero,
            pedido.ModoServicio) ' NestoAPI#482: el mensaje nombra el modo elegido
    End Function

    ''' <summary>
    ''' Nesto#452: líneas de producto del pedido cuyo producto está entre los problemáticos que
    ''' devolvió el servidor (comparación sin relleno ni mayúsculas, como los char de BD).
    ''' </summary>
    Friend Shared Function LineasQueImpidenDesmarcar(lineas As IEnumerable(Of LineaPedidoVentaWrapper), problematicos As IEnumerable(Of ProductoSinStockDTO)) As List(Of LineaPedidoVentaWrapper)
        If lineas Is Nothing OrElse problematicos Is Nothing Then Return New List(Of LineaPedidoVentaWrapper)
        Dim ids = New HashSet(Of String)(problematicos.Where(Function(p) Not String.IsNullOrWhiteSpace(p?.ProductoId)).Select(Function(p) p.ProductoId.Trim()), StringComparer.OrdinalIgnoreCase)
        Return lineas _
            .Where(Function(l) l IsNot Nothing AndAlso l.tipoLinea = 1 AndAlso Not String.IsNullOrWhiteSpace(l.Producto) AndAlso ids.Contains(l.Producto.Trim())) _
            .ToList()
    End Function

    ''' <summary>
    ''' Nesto#452: solo se ofrece borrar si TODOS los productos problemáticos están en el pedido (si
    ''' no, borrar no resolvería nada) y todas esas líneas están pendientes o en curso y sin picking
    ''' (lo demás no se puede borrar desde aquí).
    ''' </summary>
    Friend Shared Function SePuedeOfrecerBorrarlas(lineasABorrar As IEnumerable(Of LineaPedidoVentaWrapper), problematicos As IEnumerable(Of ProductoSinStockDTO)) As Boolean
        If lineasABorrar Is Nothing OrElse problematicos Is Nothing Then Return False
        Dim lineas = lineasABorrar.ToList()
        If Not lineas.Any() OrElse Not problematicos.Any() Then Return False
        Dim productosEnLineas = New HashSet(Of String)(lineas.Select(Function(l) l.Producto.Trim()), StringComparer.OrdinalIgnoreCase)
        If problematicos.Any(Function(p) String.IsNullOrWhiteSpace(p?.ProductoId) OrElse Not productosEnLineas.Contains(p.ProductoId.Trim())) Then Return False
        Return lineas.All(Function(l) (l.estado = Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE OrElse l.estado = Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO) AndAlso l.picking = 0)
    End Function

    ''' <summary>
    ''' Nesto#452: texto de la confirmación que ofrece borrar las líneas y cambiar de modo en un paso.
    ''' Nesto#527: nombra el modo elegido (la casilla «Servir junto» ya no existe desde NestoAPI#482) y trata de usted.
    ''' </summary>
    Friend Shared Function ConstruirOfertaBorrarYDesmarcar(lineasABorrar As IEnumerable(Of LineaPedidoVentaWrapper), modoElegido As Byte, Optional modoAlQueVuelve As Byte = ModosServicio.TODO_JUNTO) As String
        Dim nombreModo As String = ModosServicio.Nombre(modoElegido)
        Dim sb As New StringBuilder()
        sb.AppendLine($"No se puede pasar el pedido a «{nombreModo}» porque estas líneas se quedarían pendientes y no está permitido:")
        For Each linea In lineasABorrar
            sb.AppendLine($" · {linea.Producto?.Trim()} {linea.texto?.Trim()}".TrimEnd())
        Next
        sb.AppendLine()
        sb.AppendLine($"¿Quiere borrarlas del pedido y pasarlo a «{nombreModo}»?")
        sb.Append($"Si no, el pedido se queda en «{ModosServicio.Nombre(modoAlQueVuelve)}».")
        Return sb.ToString()
    End Function

    ''' <summary>
    ''' NestoAPI#211/Nesto#365: devuelve el aviso si al desmarcar "servir junto" el pedido pasa de
    ''' "portes pagados" a llevar gastos de envío, porque las líneas sobre pedido dejan de contar
    ''' para la base de portes. Compara la base sin servir junto (calculada por el backend con stock)
    ''' con el umbral cacheado en _resultadoPortes. Cadena vacía si no hay que avisar.
    ''' </summary>
    Private Function ConstruirAvisoPortesAlDesmarcar(baseSinServirJunto As Decimal?) As String
        If _resultadoPortes Is Nothing Then
            Return String.Empty
        End If
        Return ConstruirAvisoPortesAlDesmarcar(baseSinServirJunto, pedido.BaseImponible, _resultadoPortes.ImporteMinimoPedidoSinPortes)
    End Function

    ''' <summary>Lógica pura del aviso (testeable). Avisa si con servir junto se llega al umbral pero sin él no.</summary>
    Friend Shared Function ConstruirAvisoPortesAlDesmarcar(baseSinServirJunto As Decimal?, baseConServirJunto As Decimal, umbral As Decimal) As String
        If Not baseSinServirJunto.HasValue Then
            Return String.Empty
        End If

        If baseConServirJunto >= umbral AndAlso baseSinServirJunto.Value < umbral Then
            Return $"Al desmarcar 'Servir junto', las líneas sobre pedido dejan de contar para portes y el pedido pasaría a llevar gastos de envío (base {baseSinServirJunto.Value:C} de {umbral:C} necesarios para portes pagados). ¿Quieres continuar?"
        End If

        Return String.Empty
    End Function

#End Region

#Region "Funciones Auxiliares"
    Private Async Function CrearPedidoVentaWrapperNuevo(empresa As String) As Task(Of PedidoVentaWrapper)
        ' Crear un PedidoVentaDTO base para pedido nuevo
        Dim pedidoNuevo As New PedidoVentaDTO With {
            .empresa = empresa,
            .numero = 0, ' Indica que es nuevo
            .fecha = Date.Today,
            .vendedor = String.Empty,
            .ruta = String.Empty,
            .periodoFacturacion = String.Empty,
            .serie = SerieFacturacionDefecto,
            .iva = IVA_POR_DEFECTO,
            .contacto = String.Empty,
            .cliente = String.Empty,
            .origen = String.Empty,
            .contactoCobro = String.Empty,
            .Usuario = configuracion.usuario,
            .Lineas = New ObservableCollection(Of LineaPedidoVentaDTO),
            .VendedoresGrupoProducto = New ObservableCollection(Of VendedorGrupoProductoDTO),
            .EsPresupuesto = False
        }

        ' NestoAPI#482: el pedido nuevo nace en el modo por defecto (parámetro del usuario o 3), sin
        ' arrastrar el ServirJunto de la ficha del cliente.
        Try
            pedidoNuevo.modoServicio = ModosServicio.ParsearPorDefecto(Await configuracion.leerParametro(empresa, Parametros.Claves.ModoServicioPorDefecto))
        Catch ex As Exception
            pedidoNuevo.modoServicio = ModosServicio.POR_DEFECTO
        End Try
        pedidoNuevo.servirJunto = ModosServicio.EsTodoJunto(pedidoNuevo.modoServicio.Value)

        ' Nesto#379: cargar los parámetros de IVA desde el principio para que las líneas que se
        ' tecleen antes de seleccionar cliente no se encuentren ParametrosIva sin cargar.
        Try
            pedidoNuevo.ParametrosIva = Await servicio.CargarParametrosIva(empresa, IVA_POR_DEFECTO)
        Catch ex As Exception
            ' Si falla, el guard de LineaPedidoVentaWrapper.set_iva deja los porcentajes a cero;
            ' no bloqueamos la creación del pedido por esto.
        End Try

        Return New PedidoVentaWrapper(pedidoNuevo)
    End Function

    Private Async Sub OnIvaCambiado(nuevoIva As String)
        Try
            If Not String.IsNullOrEmpty(nuevoIva) AndAlso Not IsNothing(pedido) Then
                pedido.Model.ParametrosIva = Await servicio.CargarParametrosIva(pedido.empresa, nuevoIva)

                ' Carlos 02/12/25: Actualizar PorcentajeIva en líneas existentes cuando cambia el IVA de cabecera (Issue #246)
                If pedido.Model.ParametrosIva IsNot Nothing AndAlso pedido.Model.ParametrosIva.Any() Then
                    For Each linea In pedido.Lineas.Where(Function(l) Not String.IsNullOrEmpty(l.iva))
                        Dim parametro = pedido.Model.ParametrosIva.SingleOrDefault(Function(p) p.CodigoIvaProducto.Equals(linea.iva.Trim(), StringComparison.OrdinalIgnoreCase))
                        If parametro IsNot Nothing Then
                            linea.Model.PorcentajeIva = parametro.PorcentajeIvaProducto
                            linea.Model.PorcentajeRecargoEquivalencia = parametro.PorcentajeIvaRecargoEquivalencia
                        End If
                    Next
                End If
            End If
        Catch ex As Exception
            dialogService.ShowError("Error al cargar los parámetros de IVA: " + ex.Message)
        End Try
    End Sub

    ' Carlos 26/11/24: Actualizar comandos de facturación cuando cambia el periodo
    Private Sub OnPeriodoFacturacionCambiado(nuevoPeriodo As String)
        CrearFacturaVentaCommand.NotifyCanExecuteChanged()
        CrearAlbaranYFacturaVentaCommand.NotifyCanExecuteChanged()
    End Sub

    ' Carlos 09/12/25: Issue #245 - Actualizar EsSerieCursos cuando cambia la serie
    ' Carlos 09/12/25: Issue #253/#52 - Reinicializar FormaVenta y Almacén cuando cambia la serie
    Private Sub OnPedidoPropertyChanged(sender As Object, e As ComponentModel.PropertyChangedEventArgs)
        If e.PropertyName = NameOf(pedido.suPedido) OrElse e.PropertyName = String.Empty Then
            OnPropertyChanged(NameOf(FaltaSuPedido)) ' Nesto#562
        End If

        ' Sugerencia 396: los datos de transferencia se ofrecen solo en prepago por transferencia de un pedido guardado
        If e.PropertyName = NameOf(pedido.formaPago) OrElse
           e.PropertyName = NameOf(pedido.plazosPago) OrElse
           e.PropertyName = NameOf(pedido.numero) OrElse
           e.PropertyName = String.Empty Then
            NotificarCambioDatosTransferencia()
        End If

        If e.PropertyName = NameOf(pedido.serie) Then
            OnPropertyChanged(NameOf(EsSerieCursos))
            OnPropertyChanged(NameOf(HayLineasEditables))
            OnPropertyChanged(NameOf(PuedeEditarSelectoresLinea))
            OnPropertyChanged(NameOf(PuedeEditarSelectorAlmacen)) ' Nesto#510
            OnPropertyChanged(NameOf(MostrarBotonesFacturacion)) ' Nesto#413: depende de las líneas del pedido
            ' Reinicializar selectores cuando cambia la serie (ej: al cambiar a CV)
            InicializarFormaVentaParaLineas()
            InicializarAlmacenParaLineas()
            ' Issue #51: Activar fechas individuales automáticamente para serie CV
            UsarFechasIndividuales = EsSerieCursos
        End If

        ' Actualizar etiqueta de portes localmente cuando cambia BaseImponible
        If e.PropertyName = NameOf(pedido.BaseImponible) OrElse
           e.PropertyName = String.Empty Then
            ActualizarEtiquetaPortes()
            NotificarChequeRegalo() ' NestoAPI#593 (c5): si se quita (o se teclea) la línea del cheque, vuelve (o se va) el aviso
            NotificarCupon() ' Nesto#518: lo mismo con la línea del cupón
            NotificarRegaloBienvenida() ' NestoAPI#912: si se borra la línea del regalo, se va su frase
        End If

        ' NestoAPI#593 (c5): pedido nuevo al que se le pone cliente (o se le cambia)
        If e.PropertyName = NameOf(pedido.cliente) Then
            Dim unusedCheque = CargarChequeRegaloAsync()
            Dim unusedCupon = CargarCuponAsync() ' Nesto#518
            ProponerRegaloBienvenida() ' NestoAPI#912: pedido nuevo al que se le pone (o cambia) el cliente
            CargarAvisoNifCliente() ' Retención por NIF incorrecto (16/12/26): otro cliente, otro aviso
        End If

        ' Sugerencia 1554: otro cliente o contacto, otro móvil y correo para el cobro con tarjeta (sin pisar lo tecleado)
        If e.PropertyName = NameOf(pedido.cliente) OrElse e.PropertyName = NameOf(pedido.contacto) Then
            Dim unusedContactoCobro = RellenarContactoCobroTarjetaAsync()
        End If

        ' Nesto#484: cambian las líneas (cantidades, productos, altas y bajas) o su almacén: los modos permitidos
        ' pueden ser otros. Con retardo y la protección de #517 (huella, una petición en vuelo).
        ' NestoAPI#688: una sola pregunta (OpcionesModos) para el modo de servicio, el de facturación y la casilla.
        If e.PropertyName = NameOf(pedido.BaseImponible) OrElse
           e.PropertyName = NameOf(pedido.AlmacenesLineas) OrElse
           e.PropertyName = String.Empty Then
            _peticionesModosFacturacion.Programar()
        End If

        ' Nesto#493: los modos de facturación permitidos dependen del cliente, sus plazos y el periodo.
        ' NestoAPI#686: y de la forma de pago y el CCC (al contado contra reembolso no hay «al completar»).
        If e.PropertyName = NameOf(pedido.plazosPago) OrElse
           e.PropertyName = NameOf(pedido.periodoFacturacion) OrElse
           e.PropertyName = NameOf(pedido.formaPago) OrElse
           e.PropertyName = NameOf(pedido.ccc) OrElse
           e.PropertyName = NameOf(pedido.contactoCobro) OrElse
           e.PropertyName = NameOf(pedido.contacto) OrElse
           e.PropertyName = NameOf(pedido.cliente) OrElse
           e.PropertyName = String.Empty Then
            _peticionesModosFacturacion.Programar()
        End If
        If e.PropertyName = NameOf(pedido.ModoFacturacion) Then
            If Not _aplicandoModoFacturacionAutomatico Then
                _modoFacturacionElegidoEnEstaEdicion = True
                AvisoModoFacturacion = Nothing
            End If
            ServirPendienteAlHaberStock.ModoFacturacionCambiado() ' NestoAPI#688: al elegir «Todo ahora», marcada por defecto
            ' NestoAPI#688: un «false» heredado (pedido «Todo ahora» antiguo, columna NULL) no puede viajar en la pregunta
            ' al volver a «Todo ahora»: con otro modo se pregunta con null y la API propone marcada; con el cargado, lo guardado.
            If pedido.Model IsNot Nothing Then
                pedido.Model.servirPendienteAlHaberStock = If(Nullable.Equals(_modoFacturacionAlCargar, CType(pedido.ModoFacturacion, Byte?)),
                    _servirPendienteAlCargar, Nothing)
            End If
            OnPropertyChanged(NameOf(EsModoFacturacionTodoAhora))
            NotificarAvisoTodoAhora() ' Carlos 01/12/26: solo mientras siga elegido «Todo ahora»
            _peticionesModosFacturacion.Programar() ' NestoAPI#688: la casilla solo se enseña con «Todo ahora»
        End If

        ' Nesto#476: el selector de modo de servicio sustituye a la casilla «Servir junto». La
        ' validación del servidor (NestoAPI#161/#220) se dispara solo al salir del modo 1; el
        ' selector no lleva EventTrigger porque SelectionChanged también salta al cargar el pedido.
        If e.PropertyName = NameOf(pedido.ModoServicio) Then
            ' Nesto#484: si no lo ha cambiado el propio ViewModel, es una elección del usuario en esta edición.
            If Not _aplicandoModoAutomatico Then
                _modoElegidoEnEstaEdicion = True
                AvisoModoServicio = Nothing
            End If
            Dim anterior As Byte = _modoServicioPrevio
            _modoServicioPrevio = pedido.ModoServicio
            ActualizarModoActualSelector() ' Sugerencia 1340
            _peticionesModosFacturacion.Programar() ' NestoAPI#688: con «Todo junto» la facturación no se enseña
            If ModosServicio.EsTodoJunto(anterior) AndAlso Not pedido.servirJunto AndAlso Not _restaurandoModoGuardado Then
                _modoJuntoAlQueVolver = anterior ' Sugerencia 1340: si no se puede salir, se vuelve al 1 o al 6, el que tenía
                OnValidarServirJunto()
            End If
        End If
    End Sub

#Region "Nesto#484 / NestoAPI#518: modos de servicio permitidos (lo común vive en Nesto.Models)"
    ' Mismo retardo que la plantilla: al terminar de editar, no en cada tecla.
    Private Const RETARDO_MODOS_MS As Integer = 1500

    Private ReadOnly _selectorModos As New SelectorModosServicio()
    Private _modoElegidoEnEstaEdicion As Boolean
    Private _aplicandoModoAutomatico As Boolean
    Private _restaurandoModoGuardado As Boolean ' Nesto#489

    ''' <summary>Las opciones del combo «Servir»: las que no tienen sentido para el pedido, deshabilitadas con su motivo.</summary>
    Public ReadOnly Property OpcionesModoServicio As IReadOnlyList(Of OpcionModo)
        Get
            ' NestoAPI#698: retenido, el combo (deshabilitado) solo enseña «Retenido»; el 5 no se elige nunca aquí.
            If EstaRetenido Then
                Return _opcionesRetenido
            End If
            Return _selectorModos.Opciones
        End Get
    End Property

    Private Shared ReadOnly _opcionesRetenido As IReadOnlyList(Of OpcionModo) = New List(Of OpcionModo) From {
        New OpcionModo(ModosServicio.ItemRetenido) With {.Habilitado = False}
    }

    ''' <summary>NestoAPI#698: mientras está retenido, el modo no se cambia en el selector (se libera con «Liberar»).</summary>
    Public ReadOnly Property PuedeElegirModoServicio As Boolean
        Get
            Return Not EstaRetenido
        End Get
    End Property

    Private _avisoModoServicio As String
    ''' <summary>Aviso visible cuando se cambia el modo que eligió el usuario porque dejó de tener sentido.</summary>
    Public Property AvisoModoServicio As String
        Get
            Return _avisoModoServicio
        End Get
        Set(value As String)
            If SetProperty(_avisoModoServicio, value) Then
                OnPropertyChanged(NameOf(HayAvisoModoServicio))
            End If
        End Set
    End Property

    Public ReadOnly Property HayAvisoModoServicio As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AvisoModoServicio)
        End Get
    End Property

    ''' <summary>NestoAPI#688: la pregunta es una sola para los dos modos (ver ReiniciarModosFacturacionPermitidos).</summary>
    Private Sub ReiniciarModosPermitidos()
        _modoElegidoEnEstaEdicion = False
        AvisoModoServicio = Nothing
        _selectorModos.Aplicar(Nothing)
        ActualizarModoActualSelector()
    End Sub

    ''' <summary>
    ''' Sugerencia 1340: el 6 («Junto con lo pendiente del cliente») solo aparece en el combo si la API lo ofrece o si es
    ''' el modo del pedido; y con él elegido, debajo, con qué saldrá junto (texto de la API).
    ''' </summary>
    Private Sub ActualizarModoActualSelector()
        _selectorModos.ModoActual = If(pedido Is Nothing, CType(Nothing, Byte?), pedido.ModoServicio)
        OnPropertyChanged(NameOf(ExplicacionModoServicio))
        OnPropertyChanged(NameOf(HayExplicacionModoServicio))
    End Sub

    ''' <summary>Sugerencia 1340: «Saldrá junto con la nota de entrega 929701.» (lo redacta la API), solo con el 6 elegido.</summary>
    Public ReadOnly Property ExplicacionModoServicio As String
        Get
            If pedido Is Nothing OrElse EstaRetenido OrElse pedido.ModoServicio <> ModosServicio.JUNTO_CON_LO_PENDIENTE Then
                Return Nothing
            End If
            Return _selectorModos.Explicacion(ModosServicio.JUNTO_CON_LO_PENDIENTE)
        End Get
    End Property

    Public ReadOnly Property HayExplicacionModoServicio As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(ExplicacionModoServicio)
        End Get
    End Property

    ''' <summary>
    ''' Refleja lo que dice la API. En un pedido ya grabado el modo NO se cambia solo (el servidor solo lo comprueba
    ''' si el modo CAMBIA): se deshabilitan las opciones y ya. Solo si el usuario eligió un modo en esta edición y deja
    ''' de tener sentido, se pasa al que vale y se avisa. En un pedido nuevo que el usuario no ha tocado, el modo por
    ''' defecto se sustituye por el sugerido si no vale (la preselección de la plantilla, sin aviso).
    ''' </summary>
    Friend Sub AplicarModosPermitidos(sugerencia As ModoServicioSugeridoDTO)
        _selectorModos.Aplicar(sugerencia)
        If sugerencia Is Nothing OrElse pedido Is Nothing OrElse Not ModosServicio.EsValido(sugerencia.Modo) OrElse EstaRetenido Then
            Return ' NestoAPI#698: un pedido retenido no cambia de modo solo
        End If
        If _selectorModos.EsPermitido(pedido.ModoServicio) Then
            Return
        End If
        If _modoElegidoEnEstaEdicion Then
            CambiarAModoValido(sugerencia.Modo, SelectorModosServicio.MotivoDe(sugerencia, pedido.ModoServicio), avisar:=True)
        ElseIf pedido.numero = 0 Then
            CambiarAModoValido(sugerencia.Modo, Nothing, avisar:=False)
        End If
    End Sub

    Friend Sub CambiarAModoValido(modoValido As Byte, motivo As String, avisar As Boolean)
        If pedido Is Nothing OrElse Not ModosServicio.EsValido(modoValido) OrElse EstaRetenido Then
            Return
        End If
        Dim anterior As Byte = pedido.ModoServicio
        If anterior = modoValido Then
            Return
        End If
        _aplicandoModoAutomatico = True
        Try
            pedido.ModoServicio = modoValido
        Finally
            _aplicandoModoAutomatico = False
        End Try
        AvisoModoServicio = If(avisar, SelectorModosServicio.TextoAvisoCambio(anterior, modoValido, motivo), Nothing)
    End Sub
#End Region

#Region "Nesto#493 / NestoAPI#542: modo de facturación (combo «Facturación» en vez de la casilla «Mantener junto»)"
    ' NestoAPI#688: una sola pregunta (POST api/PedidosVenta/OpcionesModos) para el modo de servicio, el de facturación
    ' (y si se enseña) y la casilla «Servir lo pendiente en cuanto haya stock», con la huella del pedido entero. Antes
    ' eran dos relojes (ModoServicioSugerido y ModoFacturacionSugerido). Con una API anterior el servicio monta lo de antes.
    Private ReadOnly _selectorModosFacturacion As New SelectorModosFacturacion()
    Private ReadOnly _peticionesModosFacturacion As New ProgramadorPeticionesConHuella(RETARDO_MODOS_MS,
        Sub() Application.Current?.Dispatcher?.InvokeAsync(
            Async Function() As Task
                Await RefrescarOpcionesModos()
            End Function))
    Private _modoFacturacionElegidoEnEstaEdicion As Boolean
    Private _aplicandoModoFacturacionAutomatico As Boolean

    ''' <summary>Las opciones del combo «Facturación»: las que no se pueden elegir, deshabilitadas con su motivo.</summary>
    Public ReadOnly Property OpcionesModoFacturacion As IReadOnlyList(Of OpcionModo)
        Get
            Return _selectorModosFacturacion.Opciones
        End Get
    End Property

    Private _facturacionVisible As Boolean = True
    ''' <summary>NestoAPI#688: con «Todo junto» la API dice que el combo «Facturación» no se enseña (decisión 6).
    ''' Sin respuesta o con una API anterior, se enseña.</summary>
    Public Property FacturacionVisible As Boolean
        Get
            Return _facturacionVisible
        End Get
        Private Set(value As Boolean)
            SetProperty(_facturacionVisible, value)
        End Set
    End Property

    ''' <summary>NestoAPI#688: la casilla «Servir lo pendiente en cuanto haya stock» (solo con «Todo ahora»). En la nota
    ''' de entrega se puede cambiar mientras no tenga picking (lo valida la API al guardar).</summary>
    Public ReadOnly Property ServirPendienteAlHaberStock As New CasillaServirPendiente()
    Private _modoFacturacionAlCargar As Byte?
    Private _servirPendienteAlCargar As Boolean?

    ''' <summary>
    ''' NestoAPI#688: lo que viaja en servirPendienteAlHaberStock al guardar: el valor de la casilla solo si se enseña y el
    ''' usuario la tocó. Si no, Nothing: el servidor no toca lo guardado y, al pasar a «Todo ahora», pone marcada por
    ''' defecto (así no viaja un «false» heredado). En una nota nunca: la casilla va por su endpoint, no por el PUT.
    ''' </summary>
    Friend Sub PrepararServirPendienteParaGuardar()
        If pedido?.Model Is Nothing Then
            Return
        End If
        pedido.Model.servirPendienteAlHaberStock = If(EsNotaEntrega, Nothing,
            ServirPendienteAlHaberStock.ValorParaGuardar(modoFacturacionCambiado:=False))
    End Sub

    ''' <summary>Las llamadas al endpoint de la nota (para los tests).</summary>
    Friend Property CambioServirPendienteNotaEnCurso As Task = Task.CompletedTask

    ''' <summary>
    ''' NestoAPI#688 (decisión 9): en una nota de entrega grabada, la casilla se cambia al momento con su propio endpoint
    ''' (marcar = sale en cuanto haya stock; desmarcar = vuelve a esperar). Si la API lo rechaza (con picking, BD sin
    ''' preparar...), se enseña su mensaje tal cual y la casilla vuelve a como estaba.
    ''' </summary>
    Private Sub OnServirPendienteCambiadaPorElUsuario(sender As Object, valor As Boolean)
        If Not EsNotaEntrega OrElse pedido.numero = 0 Then
            Return
        End If
        CambioServirPendienteNotaEnCurso = CambiarServirPendienteNotaAsync(valor)
    End Sub

    Private Async Function CambiarServirPendienteNotaAsync(valor As Boolean) As Task
        Try
            Await ConVersionAlDiaAsync(Function() servicio.CambiarServirPendienteNota(pedido.empresa, pedido.numero, valor, configuracion?.usuario)).ConfigureAwait(True) ' Nesto#642
            If pedido?.Model IsNot Nothing Then
                pedido.Model.servirPendienteAlHaberStock = valor
            End If
            _servirPendienteAlCargar = valor
            ServirPendienteAlHaberStock.Revertir(valor) ' ya está guardado: deja de contar como tocada
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
            ServirPendienteAlHaberStock.Revertir(Not valor)
        End Try
    End Function

    ''' <summary>Una nota de entrega no se factura: el combo se queda deshabilitado.</summary>
    Public ReadOnly Property PuedeElegirModoFacturacion As Boolean
        Get
            Return pedido IsNot Nothing AndAlso Not pedido.notaEntrega
        End Get
    End Property

    ''' <summary>Con «todo ahora» se enseña el aviso fijo de portes (Carlos, 25/09/26).</summary>
    Public ReadOnly Property EsModoFacturacionTodoAhora As Boolean
        Get
            Return pedido IsNot Nothing AndAlso ModosFacturacion.EsTodoAhora(pedido.ModoFacturacion)
        End Get
    End Property

    Public ReadOnly Property AvisoPortesTodoAhora As String
        Get
            Return ModosFacturacion.AVISO_PORTES_TODO_AHORA
        End Get
    End Property

    Private _avisoModoFacturacion As String
    ''' <summary>Aviso visible cuando se cambia el modo que eligió el usuario porque dejó de poder elegirse.</summary>
    Public Property AvisoModoFacturacion As String
        Get
            Return _avisoModoFacturacion
        End Get
        Set(value As String)
            If SetProperty(_avisoModoFacturacion, value) Then
                OnPropertyChanged(NameOf(HayAvisoModoFacturacion))
            End If
        End Set
    End Property

    Public ReadOnly Property HayAvisoModoFacturacion As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AvisoModoFacturacion)
        End Get
    End Property

    Private _avisoTodoAhoraApi As String
    ''' <summary>
    ''' Carlos 01/12/26 (pedidos 931412, 931784, 931867): lo que dice la API (OpcionesModos, Facturacion.AvisoTodoAhora) de un pedido
    ''' que pasa a «Todo ahora» con el albarán ya hecho: qué se factura ahora y qué cuando pase por el picking. Solo se enseña
    ''' mientras «Todo ahora» siga elegido.
    ''' </summary>
    Public ReadOnly Property AvisoTodoAhora As String
        Get
            Return If(EsModoFacturacionTodoAhora AndAlso Not String.IsNullOrWhiteSpace(_avisoTodoAhoraApi), _avisoTodoAhoraApi, Nothing)
        End Get
    End Property

    Public ReadOnly Property HayAvisoTodoAhora As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AvisoTodoAhora)
        End Get
    End Property

    Friend Sub PonerAvisoTodoAhora(texto As String)
        _avisoTodoAhoraApi = texto
        NotificarAvisoTodoAhora()
    End Sub

    Private Sub NotificarAvisoTodoAhora()
        OnPropertyChanged(NameOf(AvisoTodoAhora))
        OnPropertyChanged(NameOf(HayAvisoTodoAhora))
    End Sub

    ''' <summary>
    ''' Nesto#658 (pedido 931867): por qué no se puede elegir cada modo de facturación deshabilitado («Por entregas» con plazos
    ''' distintos de la ficha), visible bajo el combo y no solo en el tooltip de la opción. Nothing si se pueden elegir todos.
    ''' </summary>
    Public ReadOnly Property TextoModosFacturacionNoPermitidos As String
        Get
            Return _selectorModosFacturacion.TextoMotivosNoPermitidos()
        End Get
    End Property

    Public ReadOnly Property HayModosFacturacionNoPermitidos As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(TextoModosFacturacionNoPermitidos)
        End Get
    End Property

    Private Sub NotificarModosFacturacionNoPermitidos()
        OnPropertyChanged(NameOf(TextoModosFacturacionNoPermitidos))
        OnPropertyChanged(NameOf(HayModosFacturacionNoPermitidos))
    End Sub

    ''' <summary>NestoAPI#542: el pedido es una nota de entrega creada sola con lo pendiente de otro pedido.</summary>
    Public ReadOnly Property HayPedidoOrigen As Boolean
        Get
            Return pedido IsNot Nothing AndAlso pedido.pedidoOrigen.HasValue
        End Get
    End Property

    Public ReadOnly Property TextoPedidoOrigen As String
        Get
            If Not HayPedidoOrigen Then
                Return String.Empty
            End If
            Dim albaran As String = If(pedido.albaranOrigen.HasValue, $" (albarán {pedido.albaranOrigen.Value})", String.Empty)
            Return $"Nota de entrega del pedido {pedido.pedidoOrigen.Value}{albaran}"
        End Get
    End Property

    ''' <summary>Alguna línea tiene unidades a recoger (facturadas y aún no entregadas).</summary>
    Public ReadOnly Property HayLineasARecoger As Boolean
        Get
            Return pedido?.Model?.Lineas IsNot Nothing AndAlso pedido.Model.Lineas.Any(Function(l) l.recoger <> 0)
        End Get
    End Property

    Private _abrirPedidoOrigenCommand As RelayCommand
    ''' <summary>Abre el pedido del que sale esta nota de entrega.</summary>
    Public Property AbrirPedidoOrigenCommand As RelayCommand
        Get
            Return _abrirPedidoOrigenCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_abrirPedidoOrigenCommand, value)
        End Set
    End Property

    Private Sub OnAbrirPedidoOrigen()
        If Not HayPedidoOrigen OrElse abridorPedidos Is Nothing Then
            Return
        End If
        abridorPedidos.Abrir(pedido.empresa, pedido.pedidoOrigen.Value)
    End Sub

#Region "Nesto#496 / NestoAPI#519: cambiar el cliente del pedido"
    ''' <summary>
    ''' Si se ofrece el botón «Cambiar cliente…». El selector de la cabecera sigue bloqueado: está enlazado en los
    ''' dos sentidos al pedido y un «Guardar» mandaría el cliente nuevo por el PUT, que no recalcula nada.
    ''' </summary>
    Public ReadOnly Property PuedeCambiarCliente As Boolean
        Get
            Return pedido IsNot Nothing AndAlso CambioClientePedido.PuedeCambiarse(pedido.Model)
        End Get
    End Property

    ''' <summary>Carlos 26/11/26: el botón se enseña siempre que hay pedido; si no se puede, deshabilitado con el motivo.</summary>
    Public ReadOnly Property HayPedidoParaCambiarCliente As Boolean
        Get
            Return pedido IsNot Nothing
        End Get
    End Property

    Public Const TOOLTIP_CAMBIAR_CLIENTE As String = "Pasa el pedido a otro cliente y lo recalcula (condiciones de pago, IVA, precios, portes…). Solo si ninguna línea tiene picking, albarán ni factura."

    ''' <summary>Lo que explica el botón: qué hace o, si está deshabilitado, por qué.</summary>
    Public ReadOnly Property ToolTipCambiarCliente As String
        Get
            Dim motivo As String = If(pedido Is Nothing, Nothing, CambioClientePedido.MotivoNoSePuedeCambiar(pedido.Model))
            Return If(motivo, TOOLTIP_CAMBIAR_CLIENTE)
        End Get
    End Property

    Private _mostrarCambioCliente As Boolean
    Public Property MostrarCambioCliente As Boolean
        Get
            Return _mostrarCambioCliente
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_mostrarCambioCliente, value)
        End Set
    End Property

    Private _clienteNuevo As String
    Public Property ClienteNuevo As String
        Get
            Return _clienteNuevo
        End Get
        Set(value As String)
            If SetProperty(_clienteNuevo, value) Then
                AplicarCambioClienteCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _contactoNuevo As String
    Public Property ContactoNuevo As String
        Get
            Return _contactoNuevo
        End Get
        Set(value As String)
            Dim unused = SetProperty(_contactoNuevo, value)
        End Set
    End Property

    Private _clienteNuevoCompleto As ControlesUsuario.Models.ClienteDTO
    Public Property ClienteNuevoCompleto As ControlesUsuario.Models.ClienteDTO
        Get
            Return _clienteNuevoCompleto
        End Get
        Set(value As ControlesUsuario.Models.ClienteDTO)
            Dim unused = SetProperty(_clienteNuevoCompleto, value)
        End Set
    End Property

    Public Property AbrirCambioClienteCommand As RelayCommand
    Public Property CancelarCambioClienteCommand As RelayCommand
    Public Property AplicarCambioClienteCommand As AsyncRelayCommand

    Private Sub OnAbrirCambioCliente()
        ClienteNuevo = Nothing
        ContactoNuevo = Nothing
        ClienteNuevoCompleto = Nothing
        MostrarCambioCliente = True
    End Sub

    Private Sub OnCancelarCambioCliente()
        MostrarCambioCliente = False
    End Sub

    ''' <summary>
    ''' Confirma, llama a la API y recarga el pedido. Si con el cliente nuevo no pasa la validación, quien puede crear
    ''' pedidos con errores puede forzarlo (mismo criterio que al modificar). Friend para los tests.
    ''' </summary>
    Friend Async Function AplicarCambioClienteAsync() As Task
        If pedido Is Nothing OrElse String.IsNullOrWhiteSpace(ClienteNuevo) Then
            Return
        End If
        Dim empresa As String = pedido.empresa
        Dim numero As Integer = pedido.numero
        Dim contacto As String = If(String.IsNullOrWhiteSpace(ContactoNuevo), ClienteNuevoCompleto?.contacto, ContactoNuevo)
        Dim confirmacion As String = CambioClientePedido.TextoConfirmacion(numero, pedido.cliente, pedido.contacto,
                                                                            ClienteNuevo, contacto, ClienteNuevoCompleto?.nombre,
                                                                            TieneCambiosSinGuardar)
        If Not Await dialogService.ShowConfirmationAsync(CambioClientePedido.TITULO, confirmacion) Then
            Return
        End If

        Dim respuesta As CambiarClientePedidoRespuestaModel = Nothing
        Dim rechazoValidacion As ValidationException = Nothing
        Try
            respuesta = Await servicio.CambiarCliente(empresa, numero, ClienteNuevo, contacto, False)
        Catch ex As ValidationException
            rechazoValidacion = ex
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
            Return
        End Try

        If rechazoValidacion IsNot Nothing Then
            If Not Await PuedeOmitirValidacion() OrElse
               Not Await dialogService.ShowConfirmationAsync("Pedido no válido con el cliente nuevo",
                                                             rechazoValidacion.Message & vbCrLf & "¿Desea cambiar el cliente de todos modos?") Then
                dialogService.ShowError("No se ha cambiado el cliente:" & vbCrLf & rechazoValidacion.Message)
                Return
            End If
            Try
                respuesta = Await servicio.CambiarCliente(empresa, numero, ClienteNuevo, contacto, True)
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
                Return
            End Try
        End If

        MostrarCambioCliente = False
        dialogService.ShowNotification(CambioClientePedido.TITULO, CambioClientePedido.TextoResultado(respuesta))
        cmdCargarPedido.Execute(New ResumenPedido With {.empresa = empresa, .numero = numero})
    End Function
#End Region

#Region "NestoAPI#698: retener el pedido hasta nuevo aviso"
    ''' <summary>El pedido está retenido (modo 5): no entra en el picking hasta que alguien lo libere.</summary>
    Public ReadOnly Property EstaRetenido As Boolean
        Get
            Return pedido IsNot Nothing AndAlso RetencionPedido.EstaRetenido(pedido.Model)
        End Get
    End Property

    ''' <summary>«Retenido por Alfredo desde 22/10/2026 hasta 15/11/2026: motivo». Vacío si no está retenido.</summary>
    Public ReadOnly Property TextoRetenido As String
        Get
            If Not EstaRetenido Then
                Return String.Empty
            End If
            Return RetencionPedido.Texto(pedido.Model.retencion)
        End Get
    End Property

    Public ReadOnly Property PuedeRetenerPedido As Boolean
        Get
            Return pedido IsNot Nothing AndAlso RetencionPedido.PuedeRetenerse(pedido.Model)
        End Get
    End Property

    Public Property CmdRetenerPedido As AsyncRelayCommand
    Public Property CmdLiberarPedido As AsyncRelayCommand

    Private Sub NotificarCambioRetencion()
        OnPropertyChanged(NameOf(EstaRetenido))
        OnPropertyChanged(NameOf(TextoRetenido))
        OnPropertyChanged(NameOf(PuedeRetenerPedido))
        OnPropertyChanged(NameOf(PuedeElegirModoServicio))
        OnPropertyChanged(NameOf(OpcionesModoServicio))
        OnPropertyChanged(NameOf(ExplicacionModoServicio)) ' Sugerencia 1340
        OnPropertyChanged(NameOf(HayExplicacionModoServicio))
        CmdRetenerPedido?.NotifyCanExecuteChanged()
        CmdLiberarPedido?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>
    ''' Pide motivo y fecha (opcional), llama a la API y deja el pedido en pantalla como retenido. No se recarga: la API solo
    ''' cambia el modo de servicio y así no se pierden cambios sin guardar (un «Guardar» posterior manda el 5, que la API
    ''' acepta mientras siga retenido). Friend para los tests.
    ''' </summary>
    Friend Const TITULO_AVISO_PICKING_EN_CURSO As String = "Pedido retenido con picking en curso"

    Friend Async Function RetenerPedidoAsync() As Task
        If Not PuedeRetenerPedido Then
            Return
        End If
        Dim empresa As String = pedido.empresa
        Dim numero As Integer = pedido.numero
        Dim resultado As ResultadoDialogo = Await dialogService.ShowDialogAsync(RetenerPedidoDialogViewModel.NOMBRE,
            New ParametrosDialogo From {{RetenerPedidoDialogViewModel.PARAMETRO_NUMERO, numero}})
        If resultado Is Nothing OrElse resultado.Result <> ResultadoBoton.OK Then
            Return
        End If
        Dim motivo As String = resultado.Parameters.GetValue(Of String)(RetenerPedidoDialogViewModel.PARAMETRO_MOTIVO)
        Dim hastaFecha As Date? = resultado.Parameters.GetValue(Of Date?)(RetenerPedidoDialogViewModel.PARAMETRO_HASTA_FECHA)
        If String.IsNullOrWhiteSpace(motivo) Then
            dialogService.ShowError("Para retener el pedido hay que indicar el motivo.")
            Return
        End If

        Dim retencion As RetencionPedidoDTO
        Try
            retencion = Await ConVersionAlDiaAsync(Function() servicio.RetenerPedido(empresa, numero, motivo.Trim(), hastaFecha)) ' Nesto#642
        Catch ex As Exception
            dialogService.ShowError("No se ha retenido el pedido:" & vbCrLf & ex.Message)
            Return
        End Try
        If pedido Is Nothing OrElse pedido.numero <> numero Then
            Return ' mientras tanto se ha abierto otro pedido
        End If
        If retencion Is Nothing Then
            retencion = New RetencionPedidoDTO With {
                .Empresa = empresa, .Pedido = numero, .Motivo = motivo.Trim(), .HastaFecha = hastaFecha,
                .ModoServicioAnterior = pedido.Model.modoServicio, .Usuario = configuracion?.usuario, .Fecha = Date.Now
            }
        End If
        AplicarRetencion(retencion, ModosServicio.RETENIDO)
        If Not String.IsNullOrWhiteSpace(retencion.Aviso) Then
            ' NestoAPI#698 (28/10/26): el pedido ya tenía picking en el almacén; el modo 5 no lo para solo y el servidor ha avisado a Almacén
            dialogService.ShowNotification(TITULO_AVISO_PICKING_EN_CURSO, retencion.Aviso)
        End If
    End Function

    ''' <summary>Confirma, llama a la API y devuelve el pedido a su modo anterior. Friend para los tests.</summary>
    Friend Async Function LiberarPedidoAsync() As Task
        If Not EstaRetenido Then
            Return
        End If
        Dim empresa As String = pedido.empresa
        Dim numero As Integer = pedido.numero
        If Not Await dialogService.ShowConfirmationAsync(RetencionPedido.TITULO_LIBERAR, RetencionPedido.TextoConfirmacionLiberar(numero)) Then
            Return
        End If

        Dim liberada As RetencionPedidoDTO
        Try
            liberada = Await ConVersionAlDiaAsync(Function() servicio.LiberarPedido(empresa, numero)) ' Nesto#642
        Catch ex As Exception
            dialogService.ShowError("No se ha liberado el pedido:" & vbCrLf & ex.Message)
            Return
        End Try
        If pedido Is Nothing OrElse pedido.numero <> numero Then
            Return
        End If
        Dim modoAnterior As Byte? = If(liberada?.ModoServicioAnterior, pedido.Model.retencion?.ModoServicioAnterior)
        If modoAnterior.HasValue AndAlso ModosServicio.EsValido(modoAnterior.Value) Then
            AplicarRetencion(Nothing, modoAnterior.Value)
        Else
            ' Sin el modo anterior no sabemos a cuál ha vuelto: lo dice el pedido recién leído.
            pedido.Model.retencion = Nothing
            NotificarCambioRetencion()
            cmdCargarPedido.Execute(New ResumenPedido With {.empresa = empresa, .numero = numero})
        End If
    End Function

    ''' <summary>
    ''' Deja en pantalla lo que ya ha hecho la API: la retención y el modo de servicio. También en el snapshot, para que no
    ''' salte el falso «el pedido tiene cambios sin guardar» (Issue #254): no es un cambio del usuario.
    ''' </summary>
    Private Sub AplicarRetencion(retencion As RetencionPedidoDTO, modo As Byte)
        pedido.Model.retencion = retencion
        _aplicandoModoAutomatico = True
        _restaurandoModoGuardado = True
        Try
            pedido.ModoServicio = modo
        Finally
            _aplicandoModoAutomatico = False
            _restaurandoModoGuardado = False
        End Try
        AvisoModoServicio = Nothing
        If _snapshotPedidoGuardado IsNot Nothing Then
            _snapshotPedidoGuardado.modoServicio = pedido.Model.modoServicio
            _snapshotPedidoGuardado.servirJunto = pedido.Model.servirJunto
        End If
        NotificarCambioRetencion()
    End Sub
#End Region

#Region "NestoAPI#858: pedido «todo junto» retenido en el almacén por una falta"
    Private _versionRetencionPorFalta As Integer
    Private _decidiendoRetencionPorFalta As Boolean
    Private _retencionPorFalta As RetencionPorFaltaModel
    ''' <summary>La retención pendiente del pedido en pantalla (GET PedidosVenta/RetenidosPorFalta), o Nothing.</summary>
    Public Property RetencionPorFalta As RetencionPorFaltaModel
        Get
            Return _retencionPorFalta
        End Get
        Private Set(value As RetencionPorFaltaModel)
            If SetProperty(_retencionPorFalta, value) Then
                NotificarCambioRetencionPorFalta()
            End If
        End Set
    End Property

    Public ReadOnly Property EstaRetenidoPorFalta As Boolean
        Get
            Return ReglasRetencionPorFalta.EstaPendiente(RetencionPorFalta)
        End Get
    End Property

    ''' <summary>«Pedido retenido en el almacén: falta X. Decida antes de las HH:mm del dd/MM o se esperará a tenerlo completo.»</summary>
    Public ReadOnly Property TextoRetenidoPorFalta As String
        Get
            Return If(EstaRetenidoPorFalta, ReglasRetencionPorFalta.Texto(RetencionPorFalta), String.Empty)
        End Get
    End Property

    ''' <summary>Si el usuario no puede decidir, se le dice quién puede (los botones salen deshabilitados).</summary>
    Public ReadOnly Property TextoNoPuedeDecidirRetencionPorFalta As String
        Get
            Return If(EstaRetenidoPorFalta AndAlso Not RetencionPorFalta.PuedeDecidir, ReglasRetencionPorFalta.TEXTO_NO_PUEDE_DECIDIR, String.Empty)
        End Get
    End Property

    Public ReadOnly Property PuedeDecidirRetencionPorFalta As Boolean
        Get
            Return EstaRetenidoPorFalta AndAlso RetencionPorFalta.PuedeDecidir AndAlso Not _decidiendoRetencionPorFalta
        End Get
    End Property

    Public Property ServirLoQueHayCommand As AsyncRelayCommand
    Public Property EsperarCompletoCommand As AsyncRelayCommand

    Private Sub NotificarCambioRetencionPorFalta()
        OnPropertyChanged(NameOf(EstaRetenidoPorFalta))
        OnPropertyChanged(NameOf(TextoRetenidoPorFalta))
        OnPropertyChanged(NameOf(TextoNoPuedeDecidirRetencionPorFalta))
        OnPropertyChanged(NameOf(PuedeDecidirRetencionPorFalta))
        ServirLoQueHayCommand?.NotifyCanExecuteChanged()
        EsperarCompletoCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>
    ''' Pregunta a la API si el pedido en pantalla está retenido por una falta. Solo si puede estarlo (algo en un picking y sin
    ''' albarán). Nunca lanza: con un 503 (script sin lanzar) o cualquier error, como si no lo estuviera. Si mientras tanto se abre
    ''' otro pedido, la respuesta del anterior se descarta. Friend para los tests.
    ''' </summary>
    Friend Async Function CargarRetencionPorFaltaAsync() As Task
        _versionRetencionPorFalta += 1
        Dim version As Integer = _versionRetencionPorFalta
        RetencionPorFalta = Nothing
        Dim modelo As PedidoVentaDTO = pedido?.Model
        If servicio Is Nothing OrElse Not ReglasRetencionPorFalta.PuedeEstarRetenido(modelo) Then
            Return
        End If
        Dim empresa As String = modelo.empresa
        Dim numero As Integer = modelo.numero
        Dim retencion As RetencionPorFaltaModel
        Try
            retencion = ReglasRetencionPorFalta.DelPedido(Await servicio.LeerRetenidosPorFalta(), empresa, numero)
        Catch ex As Exception
            retencion = Nothing
        End Try
        If version = _versionRetencionPorFalta Then
            RetencionPorFalta = retencion
        End If
    End Function

    ''' <summary>
    ''' «Servir lo que hay» o «Esperar a tenerlo completo»: confirma explicando la consecuencia, llama a la API y recarga el
    ''' pedido (sin la banda). Si la API lo rechaza (409: ya decidido, picking sin terminar…) se enseña su mensaje tal cual y
    ''' también se recarga, para ver cómo está de verdad. Friend para los tests.
    ''' </summary>
    Friend Async Function DecidirRetencionPorFaltaAsync(decision As String) As Task
        If Not PuedeDecidirRetencionPorFalta Then
            Return
        End If
        Dim retencion As RetencionPorFaltaModel = RetencionPorFalta
        Dim empresa As String = If(pedido?.empresa, retencion.Empresa)
        Dim numero As Integer = retencion.Pedido
        Dim esServir As Boolean = decision = ReglasRetencionPorFalta.DECISION_SERVIR_LO_QUE_HAY
        Dim titulo As String = If(esServir, ReglasRetencionPorFalta.TITULO_SERVIR_LO_QUE_HAY, ReglasRetencionPorFalta.TITULO_ESPERAR)
        Dim texto As String = If(esServir, ReglasRetencionPorFalta.TextoConfirmacionServir(retencion), ReglasRetencionPorFalta.TextoConfirmacionEsperar(retencion))
        If Not Await dialogService.ShowConfirmationAsync(titulo, texto) Then
            Return
        End If

        _decidiendoRetencionPorFalta = True
        NotificarCambioRetencionPorFalta()
        Dim decidida As RetencionPorFaltaModel = Nothing
        Dim fallo As String = Nothing
        Try
            decidida = Await ConVersionAlDiaAsync(Function() servicio.DecidirRetencionPorFalta(empresa, numero, decision)) ' Nesto#642
        Catch ex As Exception
            fallo = ex.Message
        Finally
            _decidiendoRetencionPorFalta = False
        End Try

        If fallo IsNot Nothing Then
            dialogService.ShowError(fallo)
        Else
            RetencionPorFalta = Nothing
            If Not String.IsNullOrWhiteSpace(decidida?.Mensaje) Then
                dialogService.ShowNotification(titulo, decidida.Mensaje)
            End If
        End If
        NotificarCambioRetencionPorFalta()
        If pedido IsNot Nothing AndAlso pedido.numero = numero Then
            Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresa, .numero = numero})
        End If
    End Function
#End Region

    ''' <summary>Cuántas veces se ha preguntado de verdad al servidor (para los tests; protección de #517).</summary>
    Friend ReadOnly Property PeticionesOpcionesModosEnviadas As Integer
        Get
            Return _peticionesModosFacturacion.PeticionesEnviadas
        End Get
    End Property

    Private Sub ReiniciarModosFacturacionPermitidos()
        _modoFacturacionElegidoEnEstaEdicion = False
        AvisoModoFacturacion = Nothing
        _selectorModosFacturacion.Aplicar(Nothing)
        NotificarModosFacturacionNoPermitidos() ' Nesto#658
        PonerAvisoTodoAhora(Nothing) ' Carlos 01/12/26
        FacturacionVisible = True
        _modoFacturacionAlCargar = pedido?.ModoFacturacion
        _servirPendienteAlCargar = pedido?.Model?.servirPendienteAlHaberStock
        ServirPendienteAlHaberStock.Reiniciar(pedido?.Model?.servirPendienteAlHaberStock) ' NestoAPI#688
        _peticionesModosFacturacion.OlvidarHuella()
        _peticionesModosFacturacion.Programar()
        OnPropertyChanged(NameOf(PuedeElegirModoFacturacion))
        OnPropertyChanged(NameOf(EsModoFacturacionTodoAhora))
        OnPropertyChanged(NameOf(HayPedidoOrigen))
        OnPropertyChanged(NameOf(TextoPedidoOrigen))
        OnPropertyChanged(NameOf(HayLineasARecoger))
        AbrirPedidoOrigenCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>Tras un rechazo al guardar: la próxima pregunta sale aunque el pedido no haya cambiado.</summary>
    Private Sub VolverAPedirModosFacturacion()
        _peticionesModosFacturacion.OlvidarHuella()
        _peticionesModosFacturacion.Programar()
    End Sub

    ''' <summary>Friend para poder pedirlos a mano en los tests sin esperar al reloj.</summary>
    Friend Function RefrescarOpcionesModos() As Task
        Return _peticionesModosFacturacion.EjecutarAsync(Of PedidoVentaDTO)(
            AddressOf PedidoParaModosFacturacion, AddressOf HuellaPedidoOpcionesModos,
            Sub() AplicarOpcionesModos(Nothing), AddressOf PedirModosFacturacionAlServidor)
    End Function

    Private Function PedidoParaModosFacturacion() As PedidoVentaDTO
        Dim modelo As PedidoVentaDTO = pedido?.Model
        Return If(modelo Is Nothing OrElse String.IsNullOrWhiteSpace(modelo.cliente), Nothing, modelo)
    End Function

    ''' <summary>
    ''' NestoAPI#688: el pedido entero, porque en la misma pregunta va el modo de servicio (líneas y stock) y el de
    ''' facturación (cliente, plazos, periodo, forma de pago y CCC, NestoAPI#686), que ahora depende también del modo de
    ''' servicio. Con el pedido quieto no se vuelve a preguntar (NestoAPI#517).
    ''' </summary>
    Friend Shared Function HuellaPedidoOpcionesModos(modelo As PedidoVentaDTO) As String
        Return If(modelo Is Nothing, String.Empty, JsonConvert.SerializeObject(modelo))
    End Function

    Private Async Function PedirModosFacturacionAlServidor(modelo As PedidoVentaDTO) As Task
        AplicarOpcionesModos(Await servicio.OpcionesModos(modelo).ConfigureAwait(True))
    End Function

    ''' <summary>
    ''' NestoAPI#688: refleja la respuesta de OpcionesModos. El modo de servicio solo con líneas (sin líneas no hay stock
    ''' que mirar: todas las opciones habilitadas, como antes); el de facturación y si se enseña; y la casilla.
    ''' Nothing (la API falla) = todo habilitado, el combo visible y la casilla oculta.
    ''' </summary>
    Friend Sub AplicarOpcionesModos(opciones As OpcionesModosDTO)
        Dim conLineas As Boolean = pedido?.Model?.Lineas IsNot Nothing AndAlso pedido.Model.Lineas.Any()
        If conLineas Then
            AplicarModosPermitidos(opciones?.Servicio)
        Else
            _selectorModos.Aplicar(Nothing)
        End If
        ActualizarModoActualSelector() ' Sugerencia 1340: el 6 y su explicación dependen de la respuesta
        AplicarModosFacturacionPermitidos(opciones?.Facturacion)
        FacturacionVisible = If(opciones?.Facturacion Is Nothing, True, opciones.Facturacion.Visible)
        PonerAvisoTodoAhora(TryCast(opciones?.Facturacion, OpcionesFacturacionDTO)?.AvisoTodoAhora) ' Carlos 01/12/26
        ServirPendienteAlHaberStock.Aplicar(opciones?.ServirPendienteAlHaberStock)
    End Sub

    ''' <summary>
    ''' Refleja lo que dice la API. A diferencia del modo de servicio, la API comprueba el modo de facturación
    ''' SIEMPRE que se manda informado (y Nesto lo manda siempre, porque al leer viene con valor): si el que
    ''' tiene el pedido deja de valer (p. ej. al cambiar los plazos), guardar daría un 400. Por eso se pasa al que
    ''' vale y se AVISA (Carlos: nada de cambiar en silencio); es lo que el trigger de plazos hacía a escondidas
    ''' con «Mantener junto». En un pedido nuevo que el usuario no ha tocado es la preselección: sin aviso.
    ''' </summary>
    Friend Sub AplicarModosFacturacionPermitidos(sugerencia As ModoFacturacionSugeridoDTO)
        _selectorModosFacturacion.Aplicar(sugerencia)
        NotificarModosFacturacionNoPermitidos() ' Nesto#658: el motivo, visible bajo el combo
        If sugerencia Is Nothing OrElse pedido Is Nothing OrElse Not ModosFacturacion.EsValido(sugerencia.Modo) Then
            Return
        End If
        If _selectorModosFacturacion.EsPermitido(pedido.ModoFacturacion) Then
            Return
        End If
        Dim avisar As Boolean = _modoFacturacionElegidoEnEstaEdicion OrElse pedido.numero <> 0
        CambiarAModoFacturacionValido(sugerencia.Modo, If(avisar, SelectorModos.MotivoDe(sugerencia, pedido.ModoFacturacion), Nothing), avisar)
    End Sub

    Friend Sub CambiarAModoFacturacionValido(modoValido As Byte, motivo As String, avisar As Boolean)
        If pedido Is Nothing OrElse Not ModosFacturacion.EsValido(modoValido) Then
            Return
        End If
        Dim anterior As Byte = pedido.ModoFacturacion
        If anterior = modoValido Then
            Return
        End If
        _aplicandoModoFacturacionAutomatico = True
        Try
            pedido.ModoFacturacion = modoValido
        Finally
            _aplicandoModoFacturacionAutomatico = False
        End Try
        AvisoModoFacturacion = If(avisar, SelectorModosFacturacion.TextoAvisoCambio(anterior, modoValido, motivo), Nothing)
    End Sub
#End Region

    ''' <summary>
    ''' Novedad 1453 (pedido 931726, 26/11/26): desde Nesto#490 cada pedido tiene su propio detalle y el único que manda este
    ''' mensaje es el detalle que acaba de crear el pedido (y ya se ha puesto el número). Antes, cualquier OTRO detalle con un
    ''' pedido nuevo de la misma empresa se quedaba con el pedido recién creado (el mismo objeto, compartido entre los dos) y,
    ''' al envolverlo, saltaba «Collection was modified» dentro del alta: el pedido ya estaba creado, pero la pantalla que lo
    ''' creó se quedaba a medias. Ahora solo cuenta si el pedido del mensaje es el de este detalle.
    ''' </summary>
    Friend Shared Function EsElPedidoDeEsteDetalle(enPantalla As PedidoVentaDTO, creado As PedidoVentaDTO) As Boolean
        Return enPantalla IsNot Nothing AndAlso creado IsNot Nothing AndAlso ReferenceEquals(enPantalla, creado)
    End Function

    Private Sub OnPedidoCreadoEnDetalle(eventArgs As PedidoCreadoEventArgs)
        If IsNothing(pedido) OrElse Not EsElPedidoDeEsteDetalle(pedido.Model, eventArgs?.Pedido) Then
            Return ' es el pedido de otro detalle: el nuevo de esta pantalla sigue siendo suyo
        End If
        Titulo = $"Pedido Venta ({eventArgs.Pedido.numero})"
    End Sub
#End Region


    ' Nesto#490 (4C.4): cada pedido elegido abre un detalle nuevo en DetallePedidoRegion (antes IsNavigationTarget
    ' devolvía False). Misma clave que con Prism; GetValue(Of Object) devuelve Nothing si no viene, como su indexador.
    Public Async Sub AlLlegar(parametrosNavegacion As ParametrosNavegacion) Implements IReceptorNavegacion.AlLlegar
        Dim resumen = parametrosNavegacion?.GetValue(Of Object)("resumenPedidoParameter")

        ' Cargar parámetros de usuario
        AlmacenUsuario = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta)
        FormaVentaUsuario = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.FormaVentaDefecto)
        DelegacionUsuario = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto)
        SerieFacturacionDefecto = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.SerieFacturacionDefecto)
        VistoBuenoVentas = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.VistoBuenoVentas)
        Dim papelMembrete = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PedidoVentaPapelMembrete)
        _papelConMembrete = papelMembrete?.ToLower() = "true"
        OnPropertyChanged(NameOf(PapelConMembrete))

        Dim mostrarImg = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PedidoVentaMostrarImagenes)
        _mostrarImagenes = mostrarImg?.ToLower() = "true"
        OnPropertyChanged(NameOf(MostrarImagenes))
        CargarPreferenciaDatosLineaPlegados() ' Sugerencia 1565: sin esperar, nunca lanza
        Await CargarPermisoFacturarLoServidoAsync() ' Carlos 01/12/26: nunca lanza

        cmdCargarPedido.Execute(resumen)
    End Sub

    Public Overrides Function ToString() As String
        ' Nesto#385: sin pedido cargado (pedido = Nothing) no hay nada que copiar; evitamos el NRE.
        If IsNothing(pedido) Then
            Return String.Empty
        End If
        Dim pedidoString As String = $"Pedido {pedido.numero}" + vbCr + $"Cliente {pedido.cliente}/{pedido.contacto}"
        If Not IsNothing(DireccionEntregaSeleccionada) Then
            pedidoString += vbCr + DireccionEntregaSeleccionada.nombre
            pedidoString += vbCr + DireccionEntregaSeleccionada.DireccionMostrar ' NestoAPI#874: con la Dirección 2
            pedidoString += vbCr + $"{DireccionEntregaSeleccionada.codigoPostal} {DireccionEntregaSeleccionada.poblacion} ({DireccionEntregaSeleccionada.provincia})"
        End If
        pedidoString += vbCr + $"Vendedor estética: {pedido.vendedor}"
        If Not IsNothing(vendedorPorGrupo) AndAlso pedido.vendedor <> vendedorPorGrupo.vendedor AndAlso Not String.IsNullOrWhiteSpace(vendedorPorGrupo.vendedor) Then
            pedidoString += vbCr + $"Vendedor peluquería: {vendedorPorGrupo.vendedor}"
        End If
        Return pedidoString
    End Function

#Region "Helper Visual Tree"
    ''' <summary>
    ''' Busca un hijo de tipo T en el árbol visual.
    ''' Issue #258: Necesario para encontrar TextBox dentro de DataGridTemplateColumn.
    ''' </summary>
    Private Shared Function FindVisualChild(Of T As DependencyObject)(parent As DependencyObject) As T
        If parent Is Nothing Then Return Nothing

        For i As Integer = 0 To VisualTreeHelper.GetChildrenCount(parent) - 1
            Dim child As DependencyObject = VisualTreeHelper.GetChild(parent, i)
            If TypeOf child Is T Then
                Return DirectCast(child, T)
            End If

            Dim result As T = FindVisualChild(Of T)(child)
            If result IsNot Nothing Then
                Return result
            End If
        Next

        Return Nothing
    End Function
#End Region

End Class

''' <summary>
''' Representa una cuenta corriente disponible para el cliente/contacto
''' </summary>
' Carlos 20/11/24: CLASE VIEJA DE CCC - DESHABILITADA
' Ahora el control SelectorCCC usa su propio modelo (CCCItem en ControlesUsuario.Models)
'
'Public Class CCCDisponible
'    Public Property CCC As String
'    Public Property Descripcion As String
'    Public Property Contacto As String
'    Public Property NombreContacto As String
'
'    Public Sub New(ccc As String, contacto As String, nombreContacto As String)
'        Me.CCC = If(String.IsNullOrWhiteSpace(ccc), "", ccc.Trim())
'        Me.Contacto = contacto
'        Me.NombreContacto = nombreContacto
'
'        ' Generar descripción amigable
'        If String.IsNullOrWhiteSpace(Me.CCC) Then
'            Descripcion = $"Contacto {contacto}: Sin CCC"
'        Else
'            Dim cccCorto = If(Me.CCC.Length > 20, Me.CCC.Substring(0, 20) & "...", Me.CCC)
'            Descripcion = $"Contacto {contacto} ({nombreContacto}): ...{Me.CCC.Substring(Math.Max(0, Me.CCC.Length - 8))}"
'        End If
'    End Sub
'End Class

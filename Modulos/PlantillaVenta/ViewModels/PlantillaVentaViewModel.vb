Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.ComponentModel.DataAnnotations
Imports System.Net.Http
Imports System.Text
Imports ControlesUsuario.Models
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Services.ServirJunto
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports System.Windows
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Xceed.Wpf.Toolkit

Public Class PlantillaVentaViewModel
    Inherits ObservableObject
    Implements IReceptorNavegacionPestanaNueva, ITabCloseConfirmation

    Public Property configuracion As IConfiguracion
    ' Nesto#490 (4C.5, tramo 3a): el contenedor solo servía para abrir el pedido recién creado
    Private ReadOnly abridorPedidos As ControlesUsuario.Dialogs.IAbridorPedidos
    Private ReadOnly navegacion As IServicioNavegacion
    Private ReadOnly servicio As IPlantillaVentaService
    Private ReadOnly servicioPedidosVenta As IPedidoVentaService
    Private ReadOnly servicioBorradores As IBorradorPlantillaVentaService
    Private ReadOnly messenger As IMessenger
    Private ReadOnly dialogService As IServicioDialogos
    Private Const ESTADO_LINEA_CURSO As Integer = 1
    Private Const ESTADO_LINEA_PRESUPUESTO As Integer = -3

    ''' <summary>
    ''' Cache de IDs de productos bonificables (tabla Ganavisiones).
    ''' Issue #94: Sistema Ganavisiones - FASE 6
    ''' </summary>
    Private _productosBonificablesIds As HashSet(Of String)

    Private Const PAGINA_SELECCION_CLIENTE As String = "SeleccionCliente"
    Private Const PAGINA_SELECCION_PRODUCTOS As String = "SeleccionProductos"
    Private Const PAGINA_SELECCION_ENTREGA As String = "SeleccionEntrega"
    Private Const PAGINA_FINALIZAR As String = "Finalizar"


    Private formaVentaPedido, delegacionUsuario, almacenRutaUsuario, iva, vendedorUsuario As String
    Private ultimoClienteAbierto As String = ""

    ''' <summary>
    ''' Estado completo de la plantilla de venta.
    ''' Issue #287: Modelo unificado para el estado.
    ''' </summary>
    Private _estado As PlantillaVentaState
    Public Property Estado As PlantillaVentaState
        Get
            If _estado Is Nothing Then
                _estado = New PlantillaVentaState()
            End If
            Return _estado
        End Get
        Set(value As PlantillaVentaState)
            SetProperty(_estado, value)
        End Set
    End Property

    ' Nesto#527: Friend y con Set para que los tests pongan un servicio falso en vez del real.
    Friend Property ServicioServirJunto As IServirJuntoService
    ' Nesto#369: factoría que crea el HttpClient con BaseAddress + JWT (para que el usuario salga en ELMAH).
    Private ReadOnly _clienteApiFactory As IClienteApiFactory

    Public Sub New(abridorPedidos As ControlesUsuario.Dialogs.IAbridorPedidos, navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicio As IPlantillaVentaService, messenger As IMessenger, dialogService As IServicioDialogos, servicioPedidosVenta As IPedidoVentaService, servicioBorradores As IBorradorPlantillaVentaService, servicioAutenticacion As IServicioAutenticacion)
        Me.configuracion = configuracion
        Me.abridorPedidos = abridorPedidos
        Me.navegacion = navegacion
        Me.servicio = servicio
        Me.messenger = messenger
        Me.dialogService = dialogService
        CrearCintaSugerencias(configuracion) ' Nesto#537 / Nesto#544: «Puede ofrecer», común con el rapport
        Me.servicioPedidosVenta = servicioPedidosVenta
        Me.servicioBorradores = servicioBorradores
        _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
        ServicioServirJunto = New ServirJuntoService(configuracion, servicioAutenticacion, _clienteApiFactory) ' Nesto#639: con su fábrica, la de los demás servicios
        ServicioFechaEntregaAgencia = New Nesto.Infrastructure.Services.ServicioFechaEntregaAgencia(_clienteApiFactory) ' NestoAPI#606
        ComprobadorSustitucion = New Nesto.Infrastructure.Services.ComprobadorSustitucionProducto(
            New Nesto.Infrastructure.Services.ServicioSustitucionesProducto(_clienteApiFactory)) ' NestoAPI#581
        ServicioChequesRegalo = New Nesto.Infrastructure.Services.ServicioChequesRegalo(_clienteApiFactory) ' NestoAPI#593
        ServicioCupones = New Nesto.Infrastructure.Services.ServicioCupones(_clienteApiFactory) ' Nesto#518
        ServicioRegaloPrimerPedido = New Nesto.Infrastructure.Services.ServicioRegaloPrimerPedido(_clienteApiFactory) ' NestoAPI#912
        ServicioEstadoNifCliente = New Nesto.Infrastructure.Services.ServicioEstadoNifCliente(_clienteApiFactory) ' Retención por NIF incorrecto (16/12/26)
        InsigniaClub = New Nesto.Infrastructure.Models.InsigniaClubVista(New Nesto.Infrastructure.Services.ServicioNivelClubCliente(_clienteApiFactory)) ' NestoAPI#918
        AdelantarCuponCommand = New AsyncRelayCommand(AddressOf AdelantarCuponAsync, Function() PuedeAdelantarCupon) ' Nesto#648
        ServicioSugerenciasProductos = New Nesto.Infrastructure.Services.ServicioSugerenciasProductos(_clienteApiFactory) ' Nesto#537
        InicializarPagoAPlazos(servicioAutenticacion) ' Nesto#640

        Titulo = "Plantilla Ventas"

        cmdAbrirPlantillaVenta = New RelayCommand(Of Object)(AddressOf OnAbrirPlantillaVenta, AddressOf CanAbrirPlantillaVenta)
        cmdActualizarPrecioProducto = New RelayCommand(Of Object)(AddressOf OnActualizarPrecioProducto, AddressOf CanActualizarPrecioProducto)
        cmdActualizarProductosPedido = New RelayCommand(Of LineaPlantillaVenta)(AddressOf OnActualizarProductosPedido, AddressOf CanActualizarProductosPedido)
        BuscarContextualCommand = New RelayCommand(Of String)(AddressOf OnBuscarContextual, AddressOf CanBuscarContextual)
        cmdBuscarEnTodosLosProductos = New RelayCommand(Of String)(AddressOf OnBuscarEnTodosLosProductos, AddressOf CanBuscarEnTodosLosProductos)
        cmdCargarClientesVendedor = New RelayCommand(AddressOf OnCargarClientesVendedor, AddressOf CanCargarClientesVendedor)
        cmdCargarFormasVenta = New RelayCommand(Of Object)(AddressOf OnCargarFormasVenta, AddressOf CanCargarFormasVenta)
        CargarProductoCommand = New RelayCommand(Of Object)(AddressOf OnCargarProducto, AddressOf CanCargarProducto)
        cmdCargarProductosPlantilla = New RelayCommand(AddressOf OnCargarProductosPlantilla)
        cmdCargarStockProducto = New RelayCommand(Of LineaPlantillaVenta)(AddressOf OnCargarStockProducto)
        cmdCargarUltimasVentas = New RelayCommand(Of Object)(AddressOf OnCargarUltimasVentas, AddressOf CanCargarUltimasVentas)
        cmdComprobarPendientes = New RelayCommand(AddressOf OnComprobarPendientes)
        cmdCrearPedido = New RelayCommand(AddressOf OnCrearPedido, AddressOf CanCrearPedido)
        cmdInsertarProducto = New RelayCommand(Of Object)(AddressOf OnInsertarProducto, AddressOf CanInsertarProducto)
        cmdCalcularSePuedeServirPorGlovo = New RelayCommand(AddressOf OnCalcularSePuedeServirPorGlovo)
        CambiarIvaCommand = New RelayCommand(AddressOf OnCambiarIva)
        CargarCorreoYMovilTarjeta = New RelayCommand(AddressOf OnCargarCorreoYMovilTarjeta)
        NoAmpliarPedidoCommand = New RelayCommand(AddressOf OnNoAmpliarPedido, AddressOf CanNoAmpliarPedido)
        SoloConStockCommand = New RelayCommand(AddressOf OnSoloConStock, AddressOf CanSoloConStock)
        CopiarClientePortapapelesCommand = New RelayCommand(AddressOf OnCopiarClientePortapapeles)
        MostrarGanavisionesCommand = New RelayCommand(AddressOf OnMostrarGanavisiones, AddressOf CanMostrarGanavisiones)
        cmdCargarProductosBonificables = New RelayCommand(AddressOf OnCargarProductosBonificables, AddressOf CanCargarProductosBonificables)
        cmdActualizarRegalo = New RelayCommand(Of LineaRegalo)(AddressOf OnActualizarRegalo)
        cmdValidarServirJunto = New RelayCommand(AddressOf OnValidarServirJunto)
        AplicarOfertaSugeridaCommand = New RelayCommand(Of SugerenciaOfertaDTO)(AddressOf OnAplicarOfertaSugerida, AddressOf CanAplicarOfertaSugerida) ' Nesto#465

        ' Issue #286: Borradores de PlantillaVenta
        GuardarBorradorCommand = New RelayCommand(AddressOf OnGuardarBorrador, AddressOf CanGuardarBorrador)
        CargarBorradorCommand = New RelayCommand(Of BorradorPlantillaVenta)(AddressOf OnCargarBorrador)
        CopiarBorradorJsonCommand = New RelayCommand(Of BorradorPlantillaVenta)(AddressOf OnCopiarBorradorJson)
        EliminarBorradorCommand = New RelayCommand(Of BorradorPlantillaVenta)(AddressOf OnEliminarBorrador)
        ActualizarListaBorradoresCommand = New RelayCommand(AddressOf OnActualizarListaBorradores)
        CrearBorradorDesdeJsonCommand = New RelayCommand(AddressOf OnCrearBorradorDesdeJson)
        ' Cargar lista de borradores inmediatamente
        OnActualizarListaBorradores()
        ' Nesto#654: la casilla «actualizar el borrador cargado» enseña el valor del usuario desde el principio
        Dim leerPreferenciaBorrador As Task = CargarActualizarBorradorCargadoAsync()
        ' Issue #288: Comprobar si hay JSON válido en el portapapeles
        ComprobarPortapapeles()

        ListaFiltrableRegalos = New ColeccionFiltrable(New ObservableCollection(Of LineaRegalo)) With {
            .TieneDatosIniciales = True
        }

        ' Al leer los clientes lo lee del parámetro PermitirVerClientesTodosLosVendedores
        todosLosVendedores = False

        listaAlmacenes = New ObservableCollection(Of Sede)(Constantes.Sedes.ListaSedes)
        Dim almacenRuta As String = configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)
        almacenSeleccionado = listaAlmacenes.Single(Function(a) a.Codigo = almacenRuta)
        ' Issue NestoAPI#218: también Compras puede suprimir portes (la autorización real la hace el servidor)
        _visibilidadAnadirPortes = configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) OrElse
                                   configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)

        ListaFiltrableProductos = New ColeccionFiltrable(New ObservableCollection(Of LineaPlantillaVenta)) With {
            .TieneDatosIniciales = True
        }
        AddHandler ListaFiltrableProductos.FiltroChanged, Sub(sender As Object, args As EventArgs)
                                                              cmdBuscarEnTodosLosProductos.NotifyCanExecuteChanged()
                                                          End Sub
        AddHandler ListaFiltrableProductos.HayQueCargarDatos, Async Sub()
                                                                  Await Task.Delay(400)
                                                                  cmdBuscarEnTodosLosProductos.Execute(ListaFiltrableProductos.Filtro)
                                                              End Sub
        AddHandler ListaFiltrableProductos.ListaChanged, Sub()
                                                             AplicarIvaPublicoFinal()
                                                             ActualizarTotales()
                                                             SoloConStockCommand.NotifyCanExecuteChanged()
                                                         End Sub
        AddHandler ListaFiltrableProductos.ElementoSeleccionadoChanged, Sub(sender As Object, args As EventArgs)
                                                                            cmdCargarUltimasVentas.Execute(ListaFiltrableProductos.ElementoSeleccionado)
                                                                        End Sub

        EsBusquedaConAND = configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.UsarBusquedaContextualAND) = "1"
        EsBusquedaConOR = Not EsBusquedaConAND
        CargarPreferenciaAlmacenes() ' NestoAPI#256 / Nesto#390
        _cintaSugerencias.CargarPreferenciaPlegadas() ' Nesto#537

        ' Nesto#490 (4C.1): Messenger en vez de IEventAggregator (mismo hilo que quien envía, como antes).
        messenger.Register(Of ClienteCreadoMensaje)(Me, Sub(r, m) DirectCast(r, PlantillaVentaViewModel).ActualizarCliente(m.Value))
        ' Nesto#544 (corte 2): «✓ Añadir» desde la cinta del rapport, si esta plantilla es de ese cliente
        messenger.Register(Of AnadirProductoSugeridoMensaje)(Me, Sub(r, m) DirectCast(r, PlantillaVentaViewModel).AlPedirProductoSugerido(m))
        ' Caso 931892: el aviso «podría salir antes» sigue a la fecha y a la mínima
        AddHandler PropertyChanged, AddressOf AlCambiarFechaParaAvisoAdelantar

    End Sub



#Region "Propiedades"
    '*** Propiedades de Nesto
    Private vendedor As String
    Private ultimaOferta As Integer = 0

    ''' <summary>
    ''' Flag que indica que estamos cargando desde un borrador.
    ''' Issue #286: Se usa para evitar que otros procesos sobrescriban los datos del borrador.
    ''' </summary>
    Private _cargandoDesdeBorrador As Boolean = False

    ''' <summary>
    ''' Borrador que se está restaurando actualmente.
    ''' Issue #286: Contiene los datos originales para restaurar después de procesos async.
    ''' </summary>
    Private _borradorEnRestauracion As BorradorPlantillaVenta

    ''' <summary>
    ''' Nesto#397: si tiene valor, la plantilla está EDITANDO ese pedido existente y el guardado
    ''' hace PUT (modificar) en vez de POST (crear). Se establece al cargar un pedido con
    ''' "Modificar con plantilla" y se limpia al guardar con éxito.
    ''' </summary>
    Public Property NumeroPedidoEnEdicion As Integer?

    ''' <summary>
    ''' Flag que indica si ya se restauraron los valores del borrador en OnCargarFormasVenta.
    ''' Issue #286: Evita aplicar los valores múltiples veces si el usuario navega varias veces.
    ''' </summary>
    Private _borradorRestauradoEnFormasVenta As Boolean = False

    Public Property AlmacenAnterior As String

    Private _almacenEntregaUrgente As String
    Public Property AlmacenEntregaUrgente As String
        Get
            Return _almacenEntregaUrgente
        End Get
        Set(value As String)
            Dim unused = SetProperty(_almacenEntregaUrgente, value)
        End Set
    End Property

    ''' <summary>
    ''' Almacén seleccionado para el pedido. Sincroniza código con Estado.AlmacenCodigo.
    ''' </summary>
    Private _almacenSeleccionado As Sede
    Public Property almacenSeleccionado As Sede
        Get
            Return _almacenSeleccionado
        End Get
        Set(value As Sede)
            Dim unused = SetProperty(_almacenSeleccionado, value)
            ' Sincronizar código con Estado
            Estado.AlmacenCodigo = If(value IsNot Nothing, value.Codigo, Nothing)
            ActualizarAnadirPortesPorDefecto()
            NotificarRecogeEnTienda() ' Nesto#503: fija en Alcobendas y Reina, a elegir en Algete, no se ofrece en el resto
            ' Nesto#484: los modos permitidos dependen del almacén (en tienda, solo «según vaya entrando»).
            PedirSugerenciasConDebounce()
            If Not IsNothing(ListaFiltrableProductos) AndAlso Not IsNothing(ListaFiltrableProductos.Lista) Then
                Dim refrescarStocks As New Action(Async Sub()
                                                                     estaOcupado = True
                                                                     Dim listaCast As New ObservableCollection(Of LineaPlantillaVenta)
                                                                     For Each linea In ListaFiltrableProductos.ListaOriginal
                                                                         listaCast.Add(linea)
                                                                     Next
                                                                     Dim conStocks As ObservableCollection(Of LineaPlantillaVenta) = Await servicio.PonerStocks(listaCast, value.Codigo, AlmacenesStockUsuario)
                                                                     ' Novedad 750: los stocks se copian EN SITIO. Antes la lista se sustituía por
                                                                     ' las copias que devuelve PonerStock, cuyo modelo en la API no lleva los ids
                                                                     ' de línea del pedido en edición (ni la oferta personalizada ni el bloqueo por
                                                                     ' picking): modificar un pedido con la plantilla perdía TODOS los ids, el PUT
                                                                     ' borraba y recreaba las líneas y las que tenían picking no se dejaban guardar.
                                                                     ' Novedad 1215: cada línea con el disponible del almacén NUEVO (no el legado de PonerStock).
                                                                     Dim nuevosStocks As List(Of LineaPlantillaVenta) = CopiarStocksEnSitio(listaCast, conStocks, value.Codigo)
                                                                     Await CompletarStockDelAlmacenAsync(nuevosStocks, value.Codigo)
                                                                     ListaFiltrableProductos.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(nuevosStocks)
                                                                     ' Nesto#430 (slice 1): con el pedido empezado hay que refrescar las vistas del
                                                                     ' pedido y avisar (sin bloquear) de las líneas que se quedan sin stock suficiente
                                                                     ' en el nuevo almacén; su color ya lo pinta colorStock solo, con el disponible
                                                                     ' del almacén nuevo que acaba de poner CopiarStocksEnSitio (Novedad 1215).
                                                                     OnPropertyChanged(NameOf(hayProductosEnElPedido))
                                                                     OnPropertyChanged(NameOf(NoHayProductosEnElPedido))
                                                                     OnPropertyChanged(NameOf(listaProductosPedido))
                                                                     OnPropertyChanged(NameOf(baseImponiblePedido))
                                                                     OnPropertyChanged(NameOf(baseImponibleParaPortes))
                                                                     Dim sinStock As List(Of LineaPlantillaVenta) = LineasConFaltaDeStock(nuevosStocks)
                                                                     If sinStock.Any() Then
                                                                         dialogService.ShowNotification("Cambio de almacén",
                                                                             $"Ojo: {sinStock.Count} línea(s) del pedido no tienen stock suficiente en {value.Nombre}:" & vbCrLf &
                                                                             String.Join(vbCrLf, sinStock.Take(10).Select(Function(l) $"- {l.producto?.Trim()} {l.texto?.Trim()}: pedidas {l.cantidad + l.cantidadOferta}, disponibles {l.cantidadDisponible}")))
                                                                     End If
                                                                     estaOcupado = False
                                                                     ' Caso 931892: con el almacén nuevo, la mínima (y la fecha, si nadie la ha elegido)
                                                                     Await RecalcularFechaMinimaEntregaAsync()
                                                                 End Sub)
                If Application.Current?.Dispatcher IsNot Nothing Then
                    Application.Current.Dispatcher.Invoke(refrescarStocks)
                Else
                    refrescarStocks() ' tests (sin Application): mismo hilo
                End If
            End If
        End Set
    End Property


    ''' <summary>
    ''' Novedad 750: pone en las líneas de la plantilla los stocks que devuelve POST PlantillaVentas/PonerStock
    ''' SIN sustituirlas (la respuesta es una copia con el modelo de la API, que no lleva ids de línea, oferta
    ''' personalizada, descuento calculado ni bloqueo por picking). La API devuelve las líneas en el mismo orden;
    ''' si no cuadra, se busca por producto. Devuelve las líneas originales, ya con stock.
    ''' Novedad 1215: el disponible es el de <paramref name="almacen"/> (<see cref="PonerDisponibleDelAlmacen"/>).
    ''' </summary>
    Friend Shared Function CopiarStocksEnSitio(originales As IList(Of LineaPlantillaVenta), conStocks As IEnumerable(Of LineaPlantillaVenta), almacen As String) As List(Of LineaPlantillaVenta)
        Dim resultado As New List(Of LineaPlantillaVenta)(originales)
        If conStocks Is Nothing Then
            Return resultado
        End If
        Dim respuesta = conStocks.ToList()
        Dim mismoOrden As Boolean = respuesta.Count = originales.Count AndAlso
            Enumerable.Range(0, originales.Count).All(Function(i) originales(i).producto?.Trim() = respuesta(i).producto?.Trim())
        For i = 0 To respuesta.Count - 1
            Dim lineaConStock = respuesta(i)
            Dim original As LineaPlantillaVenta = If(mismoOrden, originales(i),
                originales.FirstOrDefault(Function(l) l.producto?.Trim() = lineaConStock.producto?.Trim()))
            If original Is Nothing Then
                Continue For
            End If
            original.stock = lineaConStock.stock
            original.cantidadDisponible = lineaConStock.cantidadDisponible
            original.cantidadPendienteRecibir = lineaConStock.cantidadPendienteRecibir
            original.stocks = lineaConStock.stocks
            If lineaConStock.StockDisponibleTodosLosAlmacenes > 0 Then
                original.StockDisponibleTodosLosAlmacenes = lineaConStock.StockDisponibleTodosLosAlmacenes
            ElseIf lineaConStock.stocks IsNot Nothing AndAlso lineaConStock.stocks.Count > 0 Then
                original.StockDisponibleTodosLosAlmacenes = lineaConStock.stocks.Sum(Function(s) s.cantidadDisponible)
            Else
                original.StockDisponibleTodosLosAlmacenes = 0
            End If
            original.stockActualizado = PonerDisponibleDelAlmacen(original, almacen)
        Next
        Return resultado
    End Function

    ''' <summary>
    ''' Novedad 1215 (Sancho): el stock del almacén <paramref name="almacen"/> en la lista por almacén que devuelve
    ''' POST PlantillaVentas/PonerStock (sin distinguir mayúsculas ni espacios). Nothing si la lista no lo trae.
    ''' </summary>
    Friend Shared Function StockDelAlmacen(stocks As IEnumerable(Of StockAlmacenDTO), almacen As String) As StockAlmacenDTO
        If stocks Is Nothing OrElse String.IsNullOrWhiteSpace(almacen) Then
            Return Nothing
        End If
        Return stocks.FirstOrDefault(Function(s) s IsNot Nothing AndAlso
            String.Equals(s.almacen?.Trim(), almacen.Trim(), StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' Novedad 1215 (Sancho): LA REGLA del disponible de una línea tras PonerStock. El campo legado cantidadDisponible
    ''' de esa respuesta es el del PRIMER almacén de la lista del usuario (casi siempre ALG), no el del elegido: al
    ''' cambiar a REI o ALC las líneas se quedaban verdes con el stock de Algete. Aquí se pone el del almacén elegido.
    ''' Devuelve si la línea tiene ese dato (es lo que va a stockActualizado):
    ''' - Con lista por almacén que trae el elegido: su disponible (y su stock). True.
    ''' - Con lista por almacén SIN el elegido (no está en los almacenes del usuario, «solo el mío»): disponible 0 y
    '''   False (gris, sin dato), nunca el de otro almacén. Las del pedido las completa CompletarStockDelAlmacenAsync;
    '''   las demás, cmdCargarStockProducto al ponerles cantidad.
    ''' - Sin lista por almacén (API anterior): se queda el dato legado, como siempre. True.
    ''' </summary>
    Friend Shared Function PonerDisponibleDelAlmacen(linea As LineaPlantillaVenta, almacen As String) As Boolean
        If linea Is Nothing Then
            Return False
        End If
        If linea.stocks Is Nothing OrElse linea.stocks.Count = 0 Then
            Return True
        End If
        Dim delAlmacen As StockAlmacenDTO = StockDelAlmacen(linea.stocks, almacen)
        If delAlmacen Is Nothing Then
            linea.cantidadDisponible = 0
            Return False
        End If
        linea.stock = delAlmacen.stock
        linea.cantidadDisponible = delAlmacen.cantidadDisponible
        Return True
    End Function

    ''' <summary>
    ''' Novedad 1215: la línea trae stocks por almacén pero no el del almacén elegido (ver PonerDisponibleDelAlmacen):
    ''' su disponible no se sabe todavía.
    ''' </summary>
    Friend Shared Function SinDatoDelAlmacen(linea As LineaPlantillaVenta) As Boolean
        Return linea IsNot Nothing AndAlso Not linea.stockActualizado AndAlso
            linea.stocks IsNot Nothing AndAlso linea.stocks.Count > 0
    End Function

    ''' <summary>
    ''' Novedad 1215: las líneas del PEDIDO (con cantidad) sin el dato del almacén elegido se piden una a una al mismo
    ''' endpoint que la carga de stock de una línea (GET PlantillaVentas/CargarStocks?almacen=). Si falla, la línea
    ''' se queda en gris (sin dato). Nunca lanza.
    ''' </summary>
    Friend Async Function CompletarStockDelAlmacenAsync(lineas As IEnumerable(Of LineaPlantillaVenta), almacen As String) As Task
        Try
            If lineas Is Nothing OrElse String.IsNullOrWhiteSpace(almacen) Then
                Return
            End If
            Dim sinDato As List(Of LineaPlantillaVenta) = lineas.Where(Function(l) SinDatoDelAlmacen(l) AndAlso
                                                                           Not l.esLineaPortes AndAlso
                                                                           l.cantidad + l.cantidadOferta > 0).ToList()
            If Not sinDato.Any() Then
                Return
            End If
            Dim empresa As String = If(clienteSeleccionado?.empresa, Constantes.Empresas.EMPRESA_DEFECTO)
            Dim resultados As StockProductoDTO() = Await Task.WhenAll(sinDato.Select(Function(l) servicio.CargarStockProducto(empresa, almacen, l.producto)))
            For i = 0 To sinDato.Count - 1
                Dim datos As StockProductoDTO = resultados(i)
                If datos Is Nothing Then
                    Continue For
                End If
                Dim linea As LineaPlantillaVenta = sinDato(i)
                linea.stock = datos.stock
                linea.cantidadDisponible = datos.cantidadDisponible
                linea.cantidadPendienteRecibir = datos.cantidadPendienteRecibir
                If datos.StockDisponibleTodosLosAlmacenes > 0 Then
                    linea.StockDisponibleTodosLosAlmacenes = datos.StockDisponibleTodosLosAlmacenes
                End If
                linea.stockActualizado = True
            Next
        Catch ex As Exception
            ' El stock nunca debe tumbar la plantilla: las líneas se quedan en gris (sin dato).
        End Try
    End Function

    Public ReadOnly Property baseImponiblePedido As Decimal
        Get
            Dim baseImponible As Decimal = 0
            ' Nesto#543: los cursos van en un pedido aparte (serie CV) y no suman al de productos
            Dim lineas = LineasPedidoSinCursos
            If lineas.Count > 0 Then
                baseImponible = lineas.Sum(Function(l) (l.cantidad * l.precio) - Math.Round(l.cantidad * l.precio * l.descuento, 2, MidpointRounding.AwayFromZero) + l.baseImponibleOferta)
            End If
            ' NestoAPI#593 (c5): el cheque regalo resta su importe (para portes no cuenta: baseImponibleParaPortes no lo mira)
            ' Nesto#518: el cupón resta su base (importe IVA incluido / 1,21); tampoco cuenta para portes
            Return baseImponible - ImporteChequeRegaloAplicado - BaseCuponAplicada
        End Get
    End Property

    Friend _resultadoPortes As ResultadoPortesDTO

    Public ReadOnly Property baseImponibleParaPortes As Decimal
        Get
            Dim baseImponible As Decimal = 0
            ' Nesto#543: los cursos no cuentan para la base ni para el umbral de portes
            Dim lineas = LineasPedidoSinCursos
            If lineas.Count > 0 Then
                ' NestoAPI#482: para portes cuentan como entrega única los modos 1 y 4 (misma regla que
                ' GestorPortes en la API), no solo «servir junto».
                Dim entregaUnica As Boolean = ModosServicio.EsEntregaUnica(ModoServicio)
                baseImponible = lineas.
                    Where(Function(l) Not EsSobrePedidoParaPortes(l, entregaUnica)).
                    Sum(Function(l) (l.cantidad * l.precio) - Math.Round(l.precio * l.descuento * l.cantidad, 2, MidpointRounding.AwayFromZero) + l.baseImponibleOferta)
            End If
            Return baseImponible
        End Get
    End Property

    ''' <summary>
    ''' Réplica de GestorPortes.CalcularBaseImponibleProductos de NestoAPI (NestoAPI#211).
    ''' - Servir junto MARCADO: es una única entrega, así que NINGUNA línea es sobre pedido
    '''   (todas cuentan para la base de portes, incondicionalmente, sin exigir stock).
    ''' - Servir junto DESMARCADO: estado 0 nunca es sobre pedido; las demás son sobre pedido si no
    '''   hay stock suficiente en el almacén del pedido (irán en otra entrega).
    ''' </summary>
    ''' <summary>
    ''' Nesto#430 (slice 1): líneas del pedido cuya cantidad (normal + oferta) supera el stock
    ''' disponible del almacén seleccionado. Se usa para AVISAR tras cambiar de almacén con el
    ''' pedido empezado — sin bloquear: el color de cada línea ya refleja la falta.
    ''' Novedad 1215: cantidadDisponible es ya el del almacén seleccionado (PonerDisponibleDelAlmacen); las líneas
    ''' cuyo disponible en ese almacén no se ha podido saber (SinDatoDelAlmacen) no se cuentan como falta.
    ''' </summary>
    Public Shared Function LineasConFaltaDeStock(lineas As IEnumerable(Of LineaPlantillaVenta)) As List(Of LineaPlantillaVenta)
        If lineas Is Nothing Then
            Return New List(Of LineaPlantillaVenta)
        End If
        Return lineas.Where(Function(l) Not l.esLineaPortes AndAlso
                                l.cantidad + l.cantidadOferta > 0 AndAlso
                                Not SinDatoDelAlmacen(l) AndAlso
                                l.cantidadDisponible < l.cantidad + l.cantidadOferta).ToList()
    End Function

    Friend Shared Function EsSobrePedidoParaPortes(linea As LineaPlantillaVenta, servirJunto As Boolean) As Boolean
        If servirJunto Then
            Return False
        End If
        If linea.estado = 0 Then
            Return False
        End If
        If Not linea.stockActualizado Then
            Return True
        End If
        Return linea.cantidadDisponible < linea.cantidad + linea.cantidadOferta
    End Function

    Public ReadOnly Property TextoPortes As String
        Get
            If IsNothing(_resultadoPortes) Then Return ""
            If RecogeEnTienda Then Return RecogeEnTiendaReglas.TEXTO_PORTES ' Nesto#503
            Dim importeFalta = _resultadoPortes.ImporteMinimoPedidoSinPortes - baseImponibleParaPortes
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
            If RecogeEnTienda Then Return True ' Nesto#503: lo recoge en la tienda, sin portes
            Return baseImponibleParaPortes >= _resultadoPortes.ImporteMinimoPedidoSinPortes
        End Get
    End Property

    ''' <summary>
    ''' Importe de portes a mostrar (solo informativo, no se envía al servidor).
    ''' Devuelve 0 si los portes son gratis o no se ha calculado aún.
    ''' </summary>
    Public ReadOnly Property ImportePortesMostrar As Decimal
        Get
            If IsNothing(_resultadoPortes) OrElse PortesGratis OrElse Not HayProductosQueNoSonCurso Then Return 0
            Return _resultadoPortes.ImportePortes
        End Get
    End Property

    ' Issue #159: visibilidad de la comisión por contra reembolso
    Public ReadOnly Property EsContraReembolso As Boolean
        Get
            Return _resultadoPortes IsNot Nothing AndAlso _resultadoPortes.EsContraReembolso
        End Get
    End Property

    Public ReadOnly Property ImporteReembolsoMostrar As Decimal
        Get
            If IsNothing(_resultadoPortes) OrElse Not HayProductosQueNoSonCurso OrElse RecogeEnTienda Then Return 0 ' Nesto#503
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

    Private _noCobrarComisionReembolso As Boolean
    Public Property NoCobrarComisionReembolso As Boolean
        Get
            Return _noCobrarComisionReembolso
        End Get
        Set(value As Boolean)
            If SetProperty(_noCobrarComisionReembolso, value) Then
                CargarInfoPortesConDebounce()
            End If
        End Set
    End Property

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
    ''' Base imponible del pedido incluyendo portes (solo informativo).
    ''' </summary>
    Public ReadOnly Property baseImponiblePedidoConPortes As Decimal
        Get
            Return baseImponiblePedido + ImportePortesMostrar + ImporteReembolsoMostrar
        End Get
    End Property

    ''' <summary>
    ''' Total del pedido incluyendo portes y comisión reembolso (solo informativo).
    ''' Los portes y la comisión reales los añade NestoAPI en el POST, esto es solo para mostrar al usuario.
    ''' </summary>
    Public ReadOnly Property totalPedidoConPortes As Decimal
        Get
            Dim tieneIva = Not IsNothing(clienteSeleccionado) AndAlso Not IsNothing(clienteSeleccionado.iva)
            Dim portesConIva = If(tieneIva, ImportePortesMostrar * 1.21D, ImportePortesMostrar)
            Dim reembolsoConIva = If(tieneIva, ImporteReembolsoMostrar * 1.21D, ImporteReembolsoMostrar)
            Return totalPedido + portesConIva + reembolsoConIva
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
        OnPropertyChanged(NameOf(ImportePortesMostrar))
        OnPropertyChanged(NameOf(baseImponiblePedidoConPortes))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        OnPropertyChanged(NameOf(listaProductosPedidoConPortes))
        OnPropertyChanged(NameOf(EsContraReembolso))
        OnPropertyChanged(NameOf(ImporteReembolsoMostrar))
        OnPropertyChanged(NameOf(TextoReembolso))
    End Sub

    ''' <summary>
    ''' Llama al servidor para recalcular los parámetros de portes (umbral, reembolso, etc.).
    ''' Solo debe llamarse cuando cambian factores estructurales (IVA, CP, ruta, forma pago...).
    ''' </summary>
    Private Sub CargarInfoPortesConDebounce()
        _timerPortes?.Dispose()
        _timerPortes = New System.Threading.Timer(
            Sub(state) Application.Current?.Dispatcher?.InvokeAsync(
                Async Function() As Task
                    Await CargarInfoPortes()
                End Function),
            Nothing, 500, System.Threading.Timeout.Infinite)
    End Sub

    Private _timerPortes As System.Threading.Timer

    Private Async Function CargarInfoPortes() As Task
        Try
            Dim input = New PedidoPortesInputDTO With {
                .CodigoPostal = direccionEntregaSeleccionada?.codigoPostal,
                .Ruta = Estado.Ruta,
                .FormaPago = Estado.FormaPago,
                .PlazosPago = Estado.PlazosPago,
                .CCC = Estado.Ccc,
                .PeriodoFacturacion = Estado.PeriodoFacturacion,
                .NotaEntrega = False,
                .EsTiendaOnline = False,
                .Iva = Estado.IvaCliente,
                .BaseImponibleProductos = baseImponibleParaPortes,
                .AnadirPortes = Estado.AnadirPortes,
                .NoCobrarComisionReembolso = _noCobrarComisionReembolso,
                .RecogeEnTienda = If(RecogeEnTienda, CType(True, Boolean?), Nothing) ' Nesto#503
            }
            Dim resultado = Await servicioPedidosVenta.CalcularPortesPost(input)
            If resultado IsNot Nothing Then
                _resultadoPortes = resultado
                ActualizarEtiquetaPortes()
            End If
        Catch ex As Exception
            ' Silenciar errores de red
        End Try
    End Function

#Region "Ganavisiones - FASE 7"
    ''' <summary>
    ''' Grupos de productos que generan Ganavisiones. La lista que manda es la del servidor
    ''' (GET api/Ganavisiones/GruposBonificables, NestoAPI#466), que se carga al navegar a la
    ''' plantilla con ActualizarGruposBonificables. Mientras no se haya podido cargar (sin red, API
    ''' anterior al endpoint) vale esta reserva: COS y ACC (la peluqueria quedo fuera el 09/09/26).
    ''' </summary>
    Public Shared ReadOnly GRUPOS_BONIFICABLES_POR_DEFECTO As String() = {"COS", "ACC"}
    Private Shared _gruposBonificables As String() = GRUPOS_BONIFICABLES_POR_DEFECTO

    ''' <summary>Etiqueta bajo la base bonificable: los grupos reales, no una lista fija (NestoAPI#466).</summary>
    Public ReadOnly Property TextoGruposBonificables As String
        Get
            Return $"(grupos {String.Join(", ", _gruposBonificables)})"
        End Get
    End Property

    ''' <summary>Con Nothing o vacia no se toca nada: nunca nos quedamos sin lista.</summary>
    Public Shared Sub ActualizarGruposBonificables(grupos As IEnumerable(Of String))
        If grupos Is Nothing Then
            Return
        End If
        Dim limpios = grupos.Where(Function(g) Not String.IsNullOrWhiteSpace(g)) _
                            .Select(Function(g) g.Trim().ToUpper()) _
                            .Distinct() _
                            .ToArray()
        If limpios.Length > 0 Then
            _gruposBonificables = limpios
        End If
    End Sub

    ''' <summary>
    ''' Valor en EUR de cada Ganavision (1 Ganavision = 10 EUR).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Private Const VALOR_GANAVISION_EN_EUROS As Decimal = 10D

    ''' <summary>
    ''' Base imponible de las lineas del pedido cuyos productos pertenecen a grupos bonificables (COS y ACC).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' NestoAPI#593 (Ganavisiones): menos lo que resta el cheque regalo si se usa. Al grabar, la línea del cheque (COS, −50) cuenta en la
    ''' base (ValidadorGanavisiones); aquí no estaba en la lista de productos y Javi vio 71 Ganavisiones en vez de 66.
    ''' </summary>
    Public ReadOnly Property BaseImponibleBonificable As Decimal
        Get
            ' Nesto#543: los cursos no generan Ganavisiones
            Dim lineas = LineasPedidoSinCursos
            If lineas.Count = 0 Then
                Return 0
            End If
            Dim baseProductos As Decimal = lineas _
                .Where(Function(l) Not String.IsNullOrEmpty(l.grupo) AndAlso _gruposBonificables.Contains(l.grupo.Trim().ToUpper())) _
                .Sum(Function(l) (l.cantidad * l.precio) - Math.Round(l.cantidad * l.precio * l.descuento, 2, MidpointRounding.AwayFromZero) + l.baseImponibleOferta)
            ' Nesto#518: la línea del cupón (CUPONEVENTO, COS, como el cheque) también cuenta al grabar
            Return Math.Max(0D, baseProductos - RestaChequeRegaloBaseBonificable - BaseCuponAplicada)
        End Get
    End Property

    ''' <summary>NestoAPI#593 (Ganavisiones): lo que resta el cheque regalo de la base bonificable (0 si no se usa).</summary>
    Public ReadOnly Property RestaChequeRegaloBaseBonificable As Decimal
        Get
            If ImporteChequeRegaloAplicado <= 0 Then
                Return 0D
            End If
            Return Nesto.Infrastructure.Models.ReglasChequeRegalo.RestaDeLaBaseGanavisiones(ChequeRegalo.Cheque)
        End Get
    End Property

    ''' <summary>
    ''' NestoAPI#593 (Ganavisiones): la frase cuando los regalos elegidos piden más Ganavisiones de los que da el pedido (p. ej. porque
    ''' se ha marcado el cheque regalo en Finalizar después de elegirlos).
    ''' </summary>
    Public ReadOnly Property MensajeGanavisionesExcedidos As String
        Get
            Dim cheque As String = If(RestaChequeRegaloBaseBonificable > 0,
                $" (el cheque regalo resta {RestaChequeRegaloBaseBonificable:N2} € de la base bonificable)", String.Empty)
            If BaseCuponAplicada > 0 Then
                cheque &= $" (el cupón resta {BaseCuponAplicada:N2} € de la base bonificable)"
            End If
            Return $"Los regalos elegidos suman {GanavisionesUsados} Ganavisiones y el pedido solo da {GanavisionesDisponibles}{cheque}. " &
                "Vuelva a la página de Ganavisiones y quite algún regalo, o amplíe el pedido."
        End Get
    End Property

    ''' <summary>
    ''' Ganavisiones disponibles segun la base imponible bonificable (truncado, no redondeado).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property GanavisionesDisponibles As Integer
        Get
            Return CInt(Math.Truncate(BaseImponibleBonificable / VALOR_GANAVISION_EN_EUROS))
        End Get
    End Property

    ''' <summary>
    ''' Ganavisiones consumidos por los regalos seleccionados.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property GanavisionesUsados As Integer
        Get
            If IsNothing(ListaRegalosSeleccionados) OrElse ListaRegalosSeleccionados.Count = 0 Then
                Return 0
            End If
            Return ListaRegalosSeleccionados.Sum(Function(r) r.cantidad * r.ganavisiones)
        End Get
    End Property

    ''' <summary>
    ''' Porcentaje de Ganavisiones usados sobre disponibles (para barra de progreso).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property PorcentajeGanavisionesUsados As Integer
        Get
            If GanavisionesDisponibles = 0 Then Return 0
            Return Math.Min(100, CInt((GanavisionesUsados / GanavisionesDisponibles) * 100))
        End Get
    End Property

    ''' <summary>
    ''' Indica si hay Ganavisiones disponibles para canjear regalos.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' Debe haber puntos disponibles Y productos bonificables en la tabla Ganavisiones.
    ''' </summary>
    Public ReadOnly Property HayGanavisionesDisponibles As Boolean
        Get
            Return GanavisionesDisponibles > 0 AndAlso
                   _productosBonificablesIds IsNot Nothing AndAlso
                   _productosBonificablesIds.Count > 0
        End Get
    End Property

    ''' <summary>
    ''' Indica si se han excedido los Ganavisiones disponibles.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property GanavisionesExcedidos As Boolean
        Get
            Return GanavisionesUsados > GanavisionesDisponibles
        End Get
    End Property

    ''' <summary>
    ''' Indica si se puede pasar de la página de regalos (no se han excedido los Ganavisiones).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property PuedePasarDePaginaRegalos As Boolean
        Get
            Return Not GanavisionesExcedidos
        End Get
    End Property

    Private _listaProductosBonificables As ObservableCollection(Of LineaRegalo)
    ''' <summary>
    ''' Lista de productos que se pueden seleccionar como regalo.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public Property ListaProductosBonificables As ObservableCollection(Of LineaRegalo)
        Get
            Return _listaProductosBonificables
        End Get
        Set(value As ObservableCollection(Of LineaRegalo))
            SetProperty(_listaProductosBonificables, value)
        End Set
    End Property

    ''' <summary>
    ''' Lista de regalos seleccionados (productos bonificables con cantidad > 0).
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public ReadOnly Property ListaRegalosSeleccionados As List(Of LineaRegalo)
        Get
            If IsNothing(ListaProductosBonificables) Then Return New List(Of LineaRegalo)()
            Return ListaProductosBonificables.Where(Function(r) r.cantidad > 0).ToList()
        End Get
    End Property

    Private _listaFiltrableRegalos As ColeccionFiltrable
    ''' <summary>
    ''' Colección filtrable de productos bonificables para el BarraFiltro.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public Property ListaFiltrableRegalos As ColeccionFiltrable
        Get
            Return _listaFiltrableRegalos
        End Get
        Set(value As ColeccionFiltrable)
            SetProperty(_listaFiltrableRegalos, value)
        End Set
    End Property

    Private _cmdCargarProductosBonificables As RelayCommand
    ''' <summary>
    ''' Comando para cargar los productos bonificables desde la API.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public Property cmdCargarProductosBonificables As RelayCommand
        Get
            Return _cmdCargarProductosBonificables
        End Get
        Private Set(value As RelayCommand)
            SetProperty(_cmdCargarProductosBonificables, value)
        End Set
    End Property
    Private Function CanCargarProductosBonificables() As Boolean
        Return Not IsNothing(clienteSeleccionado)
    End Function
    Private Async Sub OnCargarProductosBonificables()
        Await CargarProductosBonificablesAsync()
    End Sub

    ''' <summary>
    ''' Carga los productos bonificables de forma awaitable.
    ''' Issue #286: Separado para poder usar desde OnCargarBorrador.
    ''' </summary>
    Private Async Function CargarProductosBonificablesAsync() As Task
        Try
            estaOcupado = True

            ' Notificar los indicadores al entrar en la página
            OnPropertyChanged(NameOf(BaseImponibleBonificable))
            OnPropertyChanged(NameOf(GanavisionesDisponibles))

            ' Issue #286: Guardar los regalos del borrador antes de cargar la lista completa
            Dim regalosBorrador As List(Of LineaRegalo) = Nothing
            If _borradorEnRestauracion IsNot Nothing AndAlso _borradorEnRestauracion.LineasRegalo IsNot Nothing Then
                regalosBorrador = _borradorEnRestauracion.LineasRegalo.ToList()
            End If

            ' Si no hay Ganavisiones disponibles, no cargar productos (los regalos que el pedido ya lleva se quedan: novedades 1744/1746)
            If GanavisionesDisponibles <= 0 Then
                PonerListaRegalos(New ObservableCollection(Of LineaRegalo)(), regalosBorrador)
                ActualizarIndicadoresGanavisiones()
                Return
            End If

            Dim servirJunto As Boolean = If(direccionEntregaSeleccionada?.servirJunto, True)
            Dim almacen As String = If(almacenSeleccionado?.Codigo, "ALG")

            ' Novedades 1744/1746: al modificar, lo que el pedido ya tiene reservado cuenta como disponible para él
            Dim respuesta = Await servicio.CargarProductosBonificablesParaPedido(
                Constantes.Empresas.EMPRESA_DEFECTO,
                BaseImponibleBonificable,
                almacen,
                servirJunto,
                clienteSeleccionado.cliente,
                incluirBloqueados:=True,
                pedido:=NumeroPedidoEnEdicion).ConfigureAwait(True)

            If Not IsNothing(respuesta) AndAlso Not IsNothing(respuesta.Productos) Then
                ' Issue #314: Excluir productos que ya están en el pedido con precio
                Dim productosEnPedido As New HashSet(Of String)(
                    If(listaProductosPedido, New ObservableCollection(Of LineaPlantillaVenta)) _
                        .Where(Function(l) l.precio <> 0) _
                        .Select(Function(l) l.producto?.Trim()) _
                        .Where(Function(p) Not String.IsNullOrEmpty(p)),
                    StringComparer.OrdinalIgnoreCase)

                ' Issue #286 y novedades 1744/1746: cantidades del borrador y, aunque no vengan en la lista, los regalos ya guardados
                PonerListaRegalos(New ObservableCollection(Of LineaRegalo)(
                    respuesta.Productos _
                        .Where(Function(p) Not productosEnPedido.Contains(p.ProductoId?.Trim())) _
                        .Select(Function(p) New LineaRegalo With {
                        .producto = p.ProductoId,
                        .texto = p.ProductoNombre,
                        .precio = p.PVP,
                        .ganavisiones = p.Ganavisiones,
                        .iva = p.Iva,
                        .stocks = p.Stocks,
                        .importeParaDesbloquear = p.ImporteParaDesbloquear,
                        .bloqueado = p.Bloqueado
                    })), regalosBorrador)
            Else
                PonerListaRegalos(New ObservableCollection(Of LineaRegalo)(), regalosBorrador)
            End If

            ActualizarIndicadoresGanavisiones()
        Catch ex As Exception
            dialogService.ShowError("Error al cargar productos bonificables: " & ex.Message)
        Finally
            estaOcupado = False
        End Try
    End Function

    ''' <summary>
    ''' La lista de regalos de la página de Ganavisiones con lo del borrador aplicado (<see cref="RegalosGuardadosPlantilla"/>):
    ''' los regalos que el pedido ya lleva guardados se quedan aunque hoy no vengan en la lista (novedades 1744/1746).
    ''' </summary>
    Private Sub PonerListaRegalos(lista As ObservableCollection(Of LineaRegalo), regalosBorrador As List(Of LineaRegalo))
        Dim unused = RegalosGuardadosPlantilla.Aplicar(lista, regalosBorrador)
        ListaProductosBonificables = lista
        ListaFiltrableRegalos.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(ListaProductosBonificables)
        For Each linea In ListaProductosBonificables
            AddHandler linea.PropertyChanged, AddressOf OnRegaloPropertyChanged
        Next
    End Sub

    Private Sub OnRegaloPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
        If e.PropertyName = NameOf(LineaRegalo.cantidad) Then
            ActualizarIndicadoresGanavisiones()
        End If
    End Sub

    Private Sub ActualizarIndicadoresGanavisiones()
        OnPropertyChanged(NameOf(GanavisionesUsados))
        OnPropertyChanged(NameOf(PorcentajeGanavisionesUsados))
        OnPropertyChanged(NameOf(GanavisionesExcedidos))
        OnPropertyChanged(NameOf(PuedePasarDePaginaRegalos))
        OnPropertyChanged(NameOf(ListaRegalosSeleccionados))
    End Sub

    Private _cmdActualizarRegalo As RelayCommand(Of LineaRegalo)
    ''' <summary>
    ''' Comando para actualizar un regalo cuando cambia la cantidad.
    ''' Carga la imagen del producto desde la API.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public Property cmdActualizarRegalo As RelayCommand(Of LineaRegalo)
        Get
            Return _cmdActualizarRegalo
        End Get
        Private Set(value As RelayCommand(Of LineaRegalo))
            SetProperty(_cmdActualizarRegalo, value)
        End Set
    End Property

    Private Async Sub OnActualizarRegalo(regalo As LineaRegalo)
        If IsNothing(regalo) OrElse IsNothing(clienteSeleccionado) Then
            Return
        End If

        ' Si tiene cantidad y no tiene imagen, cargar la imagen
        If regalo.cantidad > 0 AndAlso String.IsNullOrEmpty(regalo.urlImagen) Then
            Try
                Using client As HttpClient = _clienteApiFactory.Crear()
                    Dim response As HttpResponseMessage

                    Dim almacen As String = If(almacenSeleccionado?.Codigo, "ALG")
                    response = Await client.GetAsync("PlantillaVentas/CargarStocks?empresa=" + clienteSeleccionado.empresa + "&almacen=" + almacen + "&productoStock=" + regalo.producto)

                    If response.IsSuccessStatusCode Then
                        Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                        Dim datosStock = JsonConvert.DeserializeObject(Of StockProductoDTO)(cadenaJson)
                        If datosStock IsNot Nothing Then
                            regalo.urlImagen = datosStock.urlImagen
                        End If
                    End If
                End Using
            Catch ex As Exception
                ' Ignorar errores de carga de imagen, no es crítico
            End Try
        End If

        ActualizarIndicadoresGanavisiones()
    End Sub

    Private _cmdValidarServirJunto As RelayCommand
    ''' <summary>
    ''' Comando para validar si se puede desmarcar ServirJunto con productos bonificados.
    ''' Issue #94: Sistema Ganavisiones - FASE 9
    ''' </summary>
    Public Property cmdValidarServirJunto As RelayCommand
        Get
            Return _cmdValidarServirJunto
        End Get
        Private Set(value As RelayCommand)
            SetProperty(_cmdValidarServirJunto, value)
        End Set
    End Property

    ''' <summary>
    ''' Nesto#476: el modo de servicio del selector, que sustituye a la casilla «Servir junto».
    ''' Sigue apoyándose en direccionEntregaSeleccionada.servirJunto (que es lo que leen portes,
    ''' bonificables y la validación): servirJunto marcado SIEMPRE es el modo 1; desmarcado, es el
    ''' modo parcial guardado en el Estado (2 o 4) o el 2 si no hay ninguno. Cambiar de modo escribe
    ''' las dos cosas, y al salir del modo 1 dispara la validación del servidor como hacía la casilla.
    ''' </summary>
    ''' <summary>
    ''' NestoAPI#482: modo con el que arranca el selector al elegir la dirección (parámetro
    ''' ModoServicioPorDefecto del usuario, o 3). No se arrastra el ServirJunto de la ficha del cliente.
    ''' Friend para poder fijarlo en los tests.
    ''' </summary>
    Friend Property ModoServicioPorDefecto As Byte = ModosServicio.POR_DEFECTO

    Private Async Function CargarModoServicioPorDefectoAsync() As Task
        Try
            ModoServicioPorDefecto = ModosServicio.ParsearPorDefecto(Await leerParametro(Parametros.Claves.ModoServicioPorDefecto))
        Catch ex As Exception
            ModoServicioPorDefecto = ModosServicio.POR_DEFECTO
        End Try
    End Function

    Public Property ModoServicio As Byte
        Get
            Dim servirJunto As Boolean = If(direccionEntregaSeleccionada?.servirJunto, Estado.ServirJunto)
            If servirJunto Then
                ' Sugerencia 1340: el 6 es «todo junto» refinado (servirJunto marcado); si no, el 1.
                If Estado.ModoServicio.HasValue AndAlso Estado.ModoServicio.Value = ModosServicio.JUNTO_CON_LO_PENDIENTE Then
                    Return ModosServicio.JUNTO_CON_LO_PENDIENTE
                End If
                Return ModosServicio.TODO_JUNTO
            End If
            If Estado.ModoServicio.HasValue AndAlso Not ModosServicio.EsTodoJunto(Estado.ModoServicio.Value) Then
                Return Estado.ModoServicio.Value
            End If
            ' Sin dirección todavía (carga inicial) el pedido nacerá en el modo por defecto: es lo que se enseña
            ' y con lo que se estiman portes y bonificables hasta que el usuario elija otra cosa.
            If direccionEntregaSeleccionada Is Nothing Then
                Return ModoServicioPorDefecto
            End If
            Return ModosServicio.SEGUN_VAYA_ENTRANDO
        End Get
        Set(value As Byte)
            Dim anterior As Byte = ModoServicio
            If anterior = value AndAlso Estado.ModoServicio.HasValue Then
                Return
            End If
            ' Nesto#483: la sugerencia del servidor entra POR AQUI, la misma ruta que el usuario (para que
            ' salir de «Todo junto» siga pasando por la validacion), pero NO cuenta como eleccion suya:
            ' si contase, la siguiente sugerencia ya no podria cambiar nada (trampa 1 de NestoApp#184).
            If Not _aplicandoSugerenciaModoServicio Then
                _modoServicioElegidoPorUsuario = True
                AvisoModoServicio = Nothing ' Nesto#484: el aviso de cambio automático ya no aplica
                ' Nesto#613: modificando o ampliando un pedido, solo se manda otro modo si el usuario lo cambia a propósito
                If _modoDelPedidoBase.HasValue AndAlso Not _restaurandoModoGuardado Then
                    _modoCambiadoAPropositoEnPedidoBase = value <> _modoDelPedidoBase.Value
                End If
            End If
            Estado.ModoServicio = value
            Estado.ServirJunto = ModosServicio.EsTodoJunto(value)
            If direccionEntregaSeleccionada IsNot Nothing Then
                direccionEntregaSeleccionada.servirJunto = ModosServicio.EsTodoJunto(value)
            End If
            OnPropertyChanged(NameOf(ModoServicio))
            OnPropertyChanged(NameOf(direccionEntregaSeleccionada))
            OnPropertyChanged(NameOf(baseImponibleParaPortes))
            OnPropertyChanged(NameOf(MotivoModoServicio)) ' Novedad 731: «Recomendado: …» solo si lo elegido no es lo recomendado
            OnPropertyChanged(NameOf(HayMotivoModoServicio))
            OnPropertyChanged(NameOf(DetalleMotivoModoServicio)) ' Nesto#599
            If ModosServicio.EsTodoJunto(anterior) AndAlso Not ModosServicio.EsTodoJunto(value) AndAlso Not _restaurandoModoGuardado Then
                _modoJuntoAlQueVolver = anterior ' Sugerencia 1340: si no se puede salir, se vuelve al 1 o al 6, el que tenía
                OnValidarServirJunto()
            End If
            PedirFechaEntregaAgenciaConDebounce() ' NestoAPI#606
            PedirModoFacturacionConDebounce() ' NestoAPI#688: con «Todo junto» la facturación no se enseña
        End Set
    End Property


#Region "Nesto#493 / NestoAPI#542: modo de facturación (combo «Facturación» en vez de la casilla «Mantener junto»)"

    ' NestoAPI#688: una sola pregunta (POST api/PedidosVenta/OpcionesModos) para el modo de servicio, el de facturación
    ' (y si se enseña) y la casilla «Servir lo pendiente en cuanto haya stock». Antes eran dos (ModoServicioSugerido con
    ' las ofertas y ModoFacturacionSugerido aparte); ahora las ofertas siguen en su reloj y esto va en el suyo, con la
    ' huella del pedido entero (líneas, modos, forma de pago, CCC...). Con una API anterior el servicio monta lo de antes.
    Private ReadOnly _selectorModosFacturacion As New SelectorModosFacturacion()
    Private ReadOnly _peticionesModoFacturacion As New ProgramadorPeticionesConHuella(RETARDO_SUGERENCIAS_MS,
        Sub() Application.Current?.Dispatcher?.InvokeAsync(
            Async Function() As Task
                Await RefrescarOpcionesModos()
            End Function))
    Private _modoFacturacionElegidoPorUsuario As Boolean
    Private _aplicandoSugerenciaModoFacturacion As Boolean

    ''' <summary>
    ''' El modo de facturación que se enseña en el combo. Sin elección ni sugerencia (Estado.ModoFacturacion
    ''' Nothing) rige el que deriva del «Mantener junto» de la ficha, que es lo que el servidor derivaría igual.
    ''' </summary>
    Public Property ModoFacturacion As Byte
        Get
            Return ModosFacturacion.Efectivo(Estado.ModoFacturacion, Estado.MantenerJunto)
        End Get
        Set(value As Byte)
            If ModoFacturacion = value AndAlso Estado.ModoFacturacion.HasValue Then
                Return
            End If
            ' La sugerencia del servidor entra por aquí, la misma ruta que el usuario, pero NO cuenta como
            ' elección suya (si contase, la siguiente sugerencia ya no podría cambiar nada).
            If Not _aplicandoSugerenciaModoFacturacion Then
                _modoFacturacionElegidoPorUsuario = True
                AvisoModoFacturacion = Nothing
            End If
            Dim modoAnterior As Byte = ModoFacturacion
            Estado.ModoFacturacion = value
            Estado.MantenerJunto = ModosFacturacion.EsAlCompletar(value)
            If modoAnterior <> value Then
                ServirPendienteAlHaberStock.ModoFacturacionCambiado() ' NestoAPI#688: al elegir «Todo ahora», marcada por defecto
            End If
            OnPropertyChanged(NameOf(ModoFacturacion))
            OnPropertyChanged(NameOf(EsModoFacturacionTodoAhora))
            PedirFechaEntregaAgenciaConDebounce() ' NestoAPI#606
            PedirModoFacturacionConDebounce() ' NestoAPI#688: la casilla solo se enseña con «Todo ahora»
        End Set
    End Property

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

    ''' <summary>NestoAPI#688: la casilla «Servir lo pendiente en cuanto haya stock» (solo con «Todo ahora»).</summary>
    Public ReadOnly Property ServirPendienteAlHaberStock As New CasillaServirPendiente()

    ''' <summary>Con «todo ahora» se enseña el aviso fijo de portes (Carlos, 25/09/26).</summary>
    Public ReadOnly Property EsModoFacturacionTodoAhora As Boolean
        Get
            Return ModosFacturacion.EsTodoAhora(ModoFacturacion)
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

    ''' <summary>Cuántas veces se ha preguntado de verdad al servidor (para los tests; protección de #517).</summary>
    Friend ReadOnly Property PeticionesOpcionesModosEnviadas As Integer
        Get
            Return _peticionesModoFacturacion.PeticionesEnviadas
        End Get
    End Property

    Private Sub PedirModoFacturacionConDebounce()
        _peticionesModoFacturacion.Programar()
    End Sub

    ''' <summary>Tras un rechazo al guardar: la próxima pregunta sale aunque el pedido no haya cambiado.</summary>
    Private Sub VolverAPedirModoFacturacion()
        _peticionesModoFacturacion.OlvidarHuella()
        _peticionesModoFacturacion.Programar()
    End Sub

    ''' <summary>Friend para poder pedirlo a mano en los tests sin esperar al reloj.</summary>
    Friend Function RefrescarOpcionesModos() As Task
        Return _peticionesModoFacturacion.EjecutarAsync(Of PedidoVentaDTO)(
            AddressOf PedidoParaModoFacturacion, AddressOf HuellaPedidoOpcionesModos,
            Sub() AplicarOpcionesModos(Nothing, conLineas:=False), AddressOf PedirModoFacturacionAlServidor)
    End Function

    ''' <summary>El pedido que se manda (las líneas, si las hay: el modo de servicio mira su stock), con el número si se
    ''' está modificando uno: así el servidor contesta con los modos que ya tiene guardados. La casilla no viaja en la
    ''' pregunta: lo que el usuario haya tocado lo guarda la propia casilla y marcarla no vuelve a preguntar.</summary>
    Private Function PedidoParaModoFacturacion() As PedidoVentaDTO
        Dim pedido As PedidoVentaDTO = PrepararPedidoParaSugerencias()
        If pedido Is Nothing OrElse String.IsNullOrWhiteSpace(pedido.cliente) Then
            Return Nothing
        End If
        pedido.numero = If(NumeroPedidoEnEdicion, 0)
        pedido.servirPendienteAlHaberStock = Nothing
        Return pedido
    End Function

    ''' <summary>
    ''' NestoAPI#688: el pedido entero, porque en la misma pregunta va el modo de servicio (líneas y stock) y el de
    ''' facturación (cliente, plazos, periodo, forma de pago y CCC, NestoAPI#686), que ahora depende también del modo de
    ''' servicio. Con el pedido quieto no se vuelve a preguntar (NestoAPI#517).
    ''' </summary>
    Friend Shared Function HuellaPedidoOpcionesModos(pedido As PedidoVentaDTO) As String
        Return HuellaPedidoSugerencias(pedido)
    End Function

    Private Async Function PedirModoFacturacionAlServidor(pedido As PedidoVentaDTO) As Task
        Dim conLineas As Boolean = pedido.Lineas IsNot Nothing AndAlso pedido.Lineas.Any()
        AplicarOpcionesModos(Await servicio.OpcionesModos(pedido).ConfigureAwait(True), conLineas)
    End Function

    ''' <summary>
    ''' NestoAPI#688: refleja la respuesta de OpcionesModos. El modo de servicio solo si el pedido tenía líneas (sin
    ''' líneas no hay stock que mirar: lo limpia el reloj de las ofertas, como antes); el de facturación y si se enseña;
    ''' y la casilla. Nothing (la API falla) = todo habilitado, el combo visible y la casilla oculta.
    ''' </summary>
    Friend Sub AplicarOpcionesModos(opciones As OpcionesModosDTO, conLineas As Boolean)
        If conLineas Then
            AplicarSugerenciaModoServicio(opciones?.Servicio)
        End If
        AplicarSugerenciaModoFacturacion(opciones?.Facturacion)
        FacturacionVisible = If(opciones?.Facturacion Is Nothing, True, opciones.Facturacion.Visible)
        ServirPendienteAlHaberStock.Aplicar(opciones?.ServirPendienteAlHaberStock)
    End Sub

    ''' <summary>Habilita/deshabilita las opciones con lo que manda la API (Nothing = todas).</summary>
    Friend Sub AplicarModosFacturacionPermitidos(sugerencia As ModoFacturacionSugeridoDTO)
        _selectorModosFacturacion.Aplicar(sugerencia)
    End Sub

    ''' <summary>
    ''' Refleja lo que dice la API: si el usuario eligió un modo que ya no se puede elegir, se pasa al sugerido
    ''' y se le avisa; si eligió uno que sigue valiendo, no se le toca; si no ha elegido nada, se preselecciona
    ''' el sugerido sin aviso (para un pedido en edición, el que ya tiene guardado).
    ''' </summary>
    Friend Sub AplicarSugerenciaModoFacturacion(sugerencia As ModoFacturacionSugeridoDTO)
        AplicarModosFacturacionPermitidos(sugerencia)
        If sugerencia Is Nothing OrElse Not ModosFacturacion.EsValido(sugerencia.Modo) Then
            Return
        End If
        If _modoFacturacionElegidoPorUsuario Then
            If Not _selectorModosFacturacion.EsPermitido(ModoFacturacion) Then
                CambiarAModoFacturacionValido(sugerencia.Modo, SelectorModos.MotivoDe(sugerencia, ModoFacturacion))
            End If
            Return
        End If
        AplicarModoFacturacionSugerido(sugerencia.Modo)
    End Sub

    Private Sub AplicarModoFacturacionSugerido(modo As Byte)
        _aplicandoSugerenciaModoFacturacion = True
        Try
            ModoFacturacion = modo
        Finally
            _aplicandoSugerenciaModoFacturacion = False
        End Try
    End Sub

    Friend Sub CambiarAModoFacturacionValido(modoValido As Byte, motivo As String)
        Dim anterior As Byte = ModoFacturacion
        If anterior = modoValido OrElse Not ModosFacturacion.EsValido(modoValido) Then
            Return
        End If
        AplicarModoFacturacionSugerido(modoValido)
        AvisoModoFacturacion = SelectorModosFacturacion.TextoAvisoCambio(anterior, modoValido, motivo)
    End Sub

    ''' <summary>
    ''' Al restaurar un borrador: el modo guardado manda; un borrador anterior al modo trae Nothing y entonces
    ''' rige lo que diga su MantenerJunto. Lo guardado es una elección, no un defecto: la sugerencia no lo pisa.
    ''' </summary>
    Friend Sub RestaurarModoFacturacion(modo As Byte?, mantenerJunto As Boolean)
        Estado.MantenerJunto = mantenerJunto
        Estado.ModoFacturacion = If(modo.HasValue AndAlso ModosFacturacion.EsValido(modo.Value), modo, Nothing)
        If Estado.ModoFacturacion.HasValue Then
            Estado.MantenerJunto = ModosFacturacion.EsAlCompletar(Estado.ModoFacturacion.Value)
        End If
        _modoFacturacionElegidoPorUsuario = Estado.ModoFacturacion.HasValue
        AvisoModoFacturacion = Nothing
        OnPropertyChanged(NameOf(ModoFacturacion))
        OnPropertyChanged(NameOf(EsModoFacturacionTodoAhora))
    End Sub

#End Region

#Region "Nesto#483 y Nesto#465: lo que calcula NestoAPI sobre el pedido que se esta montando"

    ' El modo de servicio (NestoAPI#506/#515) y las ofertas no aplicadas (NestoAPI#457) salen los dos del
    ' pedido a medio montar, asi que se piden juntos y con el mismo retardo: al terminar de editar, no en
    ' cada tecla. Toda la logica es del servidor; aqui no se replica ninguna regla de stock ni de ofertas.

    ' Un respiro largo a proposito: la respuesta de ofertas valida el pedido entero por cada candidata,
    ' asi que montar 40 lineas no puede convertirse en 40 llamadas. Al cambiar de pagina se pide ya.
    Private Const RETARDO_SUGERENCIAS_MS As Integer = 1500

    ' NestoAPI#517 (23/09/26): defensa en profundidad contra avalanchas de peticiones (temporizador único, huella
    ' del pedido y una sola petición en vuelo). Vive en Nesto.Models porque la comparte el detalle de pedido (Nesto#484).
    Private ReadOnly _peticionesSugerencias As New ProgramadorPeticionesConHuella(RETARDO_SUGERENCIAS_MS,
        Sub() Application.Current?.Dispatcher?.InvokeAsync(
            Async Function() As Task
                Await RefrescarSugerencias()
            End Function))

    ''' <summary>Cuántas veces se ha llamado de verdad al servidor (para los tests de NestoAPI#517).</summary>
    Friend ReadOnly Property PeticionesSugerenciasEnviadas As Integer
        Get
            Return _peticionesSugerencias.PeticionesEnviadas
        End Get
    End Property

    Friend Shared Function HuellaPedidoSugerencias(pedido As PedidoVentaDTO) As String
        Return If(pedido Is Nothing, String.Empty, JsonConvert.SerializeObject(pedido))
    End Function
    Private _sugerenciaModoServicio As ModoServicioSugeridoDTO
    Private _modoServicioElegidoPorUsuario As Boolean
    Private _aplicandoSugerenciaModoServicio As Boolean
    Private _restaurandoModoGuardado As Boolean ' Nesto#489: volver al modo grabado no pasa por la validación de salir de «Todo junto»
    Private _ultimoModoSugeridoAplicado As Byte?

#Region "Nesto#613: el modo del pedido que se modifica o amplía"
    ' Reina, pedido 929678 (04/11/26): modificando/ampliando un pedido con picking, la plantilla mandaba su propio modo (el por
    ' defecto o el sugerido), la API lo rechazaba (ModoConPickingException) y la ampliación, con el cheque, se perdía.

    ''' <summary>El modo efectivo con el que está grabado el pedido que se modifica o amplía (Nothing con un pedido nuevo).</summary>
    Private _modoDelPedidoBase As Byte?
    ''' <summary>El usuario ha elegido en el selector un modo distinto del que tiene el pedido.</summary>
    Private _modoCambiadoAPropositoEnPedidoBase As Boolean
    Private _versionModoPedidoAmpliado As Integer

    Friend ReadOnly Property ModoDelPedidoBase As Byte?
        Get
            Return _modoDelPedidoBase
        End Get
    End Property

    Friend ReadOnly Property ModoCambiadoAPropositoEnPedidoBase As Boolean
        Get
            Return _modoCambiadoAPropositoEnPedidoBase
        End Get
    End Property

    Friend Sub FijarModoDelPedidoBase(modo As Byte?)
        _modoDelPedidoBase = modo
        _modoCambiadoAPropositoEnPedidoBase = False
    End Sub

    ''' <summary>
    ''' Antes de grabar sobre un pedido que existe: si el usuario no ha cambiado el modo a propósito (o es el reintento tras
    ''' el rechazo por picking), el pedido viaja con el modo y el «servir junto» que tiene grabados, tal cual.
    ''' </summary>
    Friend Sub MandarModoDelPedidoExistente(pedido As PedidoVentaDTO, modoGuardado As Byte?, servirJuntoGuardado As Boolean,
                                            Optional forzar As Boolean = False)
        If pedido Is Nothing OrElse (_modoCambiadoAPropositoEnPedidoBase AndAlso Not forzar) Then
            Return
        End If
        pedido.modoServicio = modoGuardado
        pedido.servirJunto = servirJuntoGuardado
    End Sub

    Private Async Sub CargarModoDelPedidoAmpliado(numero As Integer)
        Try
            Await CargarModoDelPedidoAmpliadoAsync(numero)
        Catch ex As Exception
            ' Si no se puede leer, al grabar se vuelve a leer el pedido y se manda su modo igual
        End Try
    End Sub

    ''' <summary>
    ''' Al elegir «Ampliar en el pedido»: el selector pasa al modo que tiene ese pedido (GET api/PedidosVenta), y desde ahí
    ''' manda lo que elija el usuario a propósito. Con «Pedido nuevo» (0) se vuelve al comportamiento de siempre.
    ''' </summary>
    Friend Async Function CargarModoDelPedidoAmpliadoAsync(numero As Integer) As Task
        _versionModoPedidoAmpliado += 1
        Dim version As Integer = _versionModoPedidoAmpliado
        If NumeroPedidoEnEdicion.HasValue Then
            Return ' modificando un pedido manda el de ese pedido (se graba con PUT, no se amplía)
        End If
        If numero = 0 OrElse clienteSeleccionado Is Nothing Then
            FijarModoDelPedidoBase(Nothing)
            Return
        End If
        Dim pedido As PedidoVentaDTO = Await servicioPedidosVenta.cargarPedido(clienteSeleccionado.empresa, numero)
        If version <> _versionModoPedidoAmpliado OrElse pedido Is Nothing OrElse PedidoPendienteSeleccionado <> numero Then
            Return
        End If
        Dim modo As Byte = ModosServicio.Efectivo(pedido.modoServicio, pedido.servirJunto)
        FijarModoDelPedidoBase(modo)
        If Not ModosServicio.EsValido(modo) OrElse ModoServicio = modo Then
            Return ' retenido (5) no se enseña en el selector; al grabar viaja tal cual
        End If
        Dim anterior As Byte = ModoServicio
        _aplicandoSugerenciaModoServicio = True
        _restaurandoModoGuardado = True
        Try
            ModoServicio = modo
        Finally
            _restaurandoModoGuardado = False
            _aplicandoSugerenciaModoServicio = False
        End Try
        ' Nesto#525: nada de cambiar en silencio
        AvisoModoServicio = $"Se amplía el {NombreTipoPedido} {numero}: se queda en su modo de entrega, «{ModosServicio.Nombre(modo)}» (antes «{ModosServicio.Nombre(anterior)}»)."
    End Function
#End Region

    ''' <summary>Nesto#483: el texto que manda el servidor explicando el modo («2 líneas hay que traerlas
    ''' de las tiendas: se espera a la reposición»). Vacío mientras no ha contestado.
    ''' Novedad 731 (María José, 22/10/26): ese texto explica el modo RECOMENDADO, no el elegido. Con «Todo junto»
    ''' elegido leía «sale lo que hay y el resto en una sola entrega» y no se entendía. Si lo elegido no coincide
    ''' con lo recomendado, se dice que es la recomendación y cuál («Recomendado: «…». motivo»); si coincide, el
    ''' motivo solo, sin repetir el nombre del modo que ya se ve en el desplegable.</summary>
    Public ReadOnly Property MotivoModoServicio As String
        Get
            Return TextoRecomendacionModoServicio(_sugerenciaModoServicio, ModoServicio)
        End Get
    End Property

    Friend Shared Function TextoRecomendacionModoServicio(sugerencia As ModoServicioSugeridoDTO, modoElegido As Byte) As String
        If sugerencia Is Nothing OrElse String.IsNullOrWhiteSpace(sugerencia.Motivo) Then
            Return Nothing
        End If
        Dim motivo As String = sugerencia.Motivo.Trim()
        If sugerencia.Modo = modoElegido Then
            Return motivo
        End If
        Dim nombre As String = If(String.IsNullOrWhiteSpace(sugerencia.Nombre), ModosServicio.Nombre(sugerencia.Modo), sugerencia.Nombre.Trim())
        Return $"Recomendado: «{nombre}». {motivo}"
    End Function

    Public ReadOnly Property HayMotivoModoServicio As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(MotivoModoServicio)
        End Get
    End Property

    ''' <summary>
    ''' Nesto#599 (Carlos, novedad 962, pedido 929816): el tooltip del motivo del modo de servicio, producto a producto
    ''' («44873: 1 unidad sale desmontando el kit 43165.», «45363: 2 unidades en Reina: llegan con la reposición…»), para que
    ''' el usuario sepa por qué el pedido sale «Todo junto» y no piense que falla. Sale del desglose de la fecha de entrega a la
    ''' agencia (POST api/PedidosVenta/FechaEntregaAgencia, el mismo pedido). Nothing si no hay motivo que enseñar (el texto
    ''' está oculto), si todo está en Algete o si la API es anterior al desglose.
    ''' </summary>
    Public ReadOnly Property DetalleMotivoModoServicio As String
        Get
            If Not HayMotivoModoServicio Then
                Return Nothing
            End If
            Return FechaEntregaAgencia.DetallePorLinea
        End Get
    End Property

    ''' <summary>
    ''' Nesto#484 / NestoAPI#518: las opciones del combo «Servir». Las que no tienen sentido para el pedido
    ''' (según la API) salen deshabilitadas con su motivo. Sin respuesta del servidor, todas habilitadas.
    ''' </summary>
    Public ReadOnly Property OpcionesModoServicio As IReadOnlyList(Of OpcionModo)
        Get
            Return _selectorModos.Opciones
        End Get
    End Property
    Private ReadOnly _selectorModos As New SelectorModosServicio()

    Private _avisoModoServicio As String
    ''' <summary>Nesto#484: aviso visible cuando se cambia solo el modo porque el elegido dejó de tener sentido.</summary>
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

    ''' <summary>Nesto#484: habilita/deshabilita las opciones con lo que manda la API (Nothing = todas).</summary>
    Friend Sub AplicarModosPermitidos(sugerencia As ModoServicioSugeridoDTO)
        _selectorModos.Aplicar(sugerencia)
        ActualizarModoActualSelector() ' Sugerencia 1340: el 6 y su explicación dependen de la respuesta
    End Sub

    ''' <summary>
    ''' Sugerencia 1340: el 6 («Junto con lo pendiente del cliente») solo aparece en el combo si la API lo ofrece o si es
    ''' el modo elegido; y con él elegido, debajo, con qué saldrá junto (texto de la API).
    ''' </summary>
    Private Sub ActualizarModoActualSelector()
        _selectorModos.ModoActual = ModoServicio
        MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(ExplicacionModoServicio)))
        MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(HayExplicacionModoServicio)))
    End Sub

    ''' <summary>Sugerencia 1340: «Saldrá junto con la nota de entrega 929701.» (lo redacta la API), solo con el 6 elegido.</summary>
    Public ReadOnly Property ExplicacionModoServicio As String
        Get
            If ModoServicio <> ModosServicio.JUNTO_CON_LO_PENDIENTE Then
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

    Private Function ModoPermitido(modo As Byte) As Boolean
        Return _selectorModos.EsPermitido(modo)
    End Function

    ''' <summary>
    ''' Nesto#484: el modo elegido deja de tener sentido (cambian las líneas, el almacén o el stock): se pasa al que
    ''' vale y se AVISA (Carlos: nada de cambiar en silencio). Si el servidor rechazó al guardar, lo mismo.
    ''' </summary>
    Friend Sub CambiarAModoValido(modoValido As Byte, motivo As String)
        Dim anterior As Byte = ModoServicio
        If anterior = modoValido OrElse Not ModosServicio.EsValido(modoValido) Then
            Return
        End If
        _aplicandoSugerenciaModoServicio = True
        _avisoPuestoAlValidar = False
        Try
            ModoServicio = modoValido
        Finally
            _aplicandoSugerenciaModoServicio = False
        End Try
        _ultimoModoSugeridoAplicado = modoValido
        ' Sugerencia 1460: si al cambiar de modo la validación ya ha dejado dicho qué pasa (muestras sin stock en tienda), manda eso.
        If _avisoPuestoAlValidar Then
            Return
        End If
        AvisoModoServicio = SelectorModosServicio.TextoAvisoCambio(anterior, modoValido, motivo)
    End Sub

    Private ReadOnly _ofertasSugeridas As New ObservableCollection(Of SugerenciaOfertaDTO)
    ''' <summary>Nesto#465: las ofertas que el pedido podría aplicar y no está aplicando.</summary>
    Public ReadOnly Property OfertasSugeridas As ObservableCollection(Of SugerenciaOfertaDTO)
        Get
            Return _ofertasSugeridas
        End Get
    End Property

    Public ReadOnly Property HayOfertasSugeridas As Boolean
        Get
            Return _ofertasSugeridas IsNot Nothing AndAlso _ofertasSugeridas.Any()
        End Get
    End Property

    ' Sugerencia 1369 (Sancho): el panel de ofertas crecía sin límite y tapaba las líneas. Ahora tiene un alto máximo (se
    ' desplaza dentro) y se pliega a solo la cabecera «Ofertas (7)». Lo plegado se recuerda mientras la ventana siga abierta.
    Private _ofertasSugeridasPlegadas As Boolean
    Public Property OfertasSugeridasPlegadas As Boolean
        Get
            Return _ofertasSugeridasPlegadas
        End Get
        Set(value As Boolean)
            If SetProperty(_ofertasSugeridasPlegadas, value) Then
                OnPropertyChanged(NameOf(OfertasSugeridasDesplegadas))
                OnPropertyChanged(NameOf(TextoPlegarOfertasSugeridas))
            End If
        End Set
    End Property

    Public ReadOnly Property OfertasSugeridasDesplegadas As Boolean
        Get
            Return Not _ofertasSugeridasPlegadas
        End Get
    End Property

    Public ReadOnly Property TextoPlegarOfertasSugeridas As String
        Get
            Return If(_ofertasSugeridasPlegadas, "▸", "▾")
        End Get
    End Property

    ''' <summary>Sugerencia 1369: la cabecera del panel, con cuántas hay («Ofertas (7)»).</summary>
    Public ReadOnly Property CabeceraOfertasSugeridas As String
        Get
            Return $"Ofertas ({_ofertasSugeridas.Count})"
        End Get
    End Property

    Public ReadOnly Property PlegarOfertasSugeridasCommand As New RelayCommand(Sub() OfertasSugeridasPlegadas = Not OfertasSugeridasPlegadas)

    ''' <summary>
    ''' Nesto#483 (trampa 2 de NestoApp#184): el modo con el que arranca el selector al elegir dirección.
    ''' Una vez el servidor ha contestado, el «por defecto» del pedido ES esa respuesta: cambiar de
    ''' contacto no puede perder lo que ya se calculó. Mientras no hay respuesta, el parámetro del usuario.
    ''' </summary>
    Private Function ModoServicioPorDefectoEfectivo() As Byte
        If _sugerenciaModoServicio IsNot Nothing AndAlso ModosServicio.EsValido(_sugerenciaModoServicio.Modo) Then
            Return _sugerenciaModoServicio.Modo
        End If
        Return ModoServicioPorDefecto
    End Function

    ''' <summary>
    ''' Pide al servidor modo de servicio y ofertas tras un respiro, para no llamar en cada tecla. Mismo
    ''' patrón que CargarInfoPortesConDebounce: cada cambio reinicia el reloj.
    ''' </summary>
    Private Sub PedirSugerenciasConDebounce()
        _peticionesSugerencias.Programar() ' NestoAPI#517: un único temporizador que se reprograma
        PedirModoFacturacionConDebounce() ' NestoAPI#688: el modo de servicio va en OpcionesModos
        PedirFechaEntregaAgenciaConDebounce() ' NestoAPI#606: lo que cambia las sugerencias cambia también la fecha
    End Sub

    ''' <summary>
    ''' Friend para poder pedirlas a mano en los tests sin esperar al reloj. Si algo falla no se propaga:
    ''' esto es una ayuda y el pedido se tiene que poder cerrar igual.
    ''' </summary>
    Friend Function RefrescarSugerencias() As Task
        ' NestoAPI#517: huella + una sola petición en vuelo (ProgramadorPeticionesConHuella, compartido).
        Return _peticionesSugerencias.EjecutarAsync(Of PedidoVentaDTO)(
            AddressOf PedidoParaSugerencias, AddressOf HuellaPedidoSugerencias,
            AddressOf LimpiarSugerencias, AddressOf PedirSugerenciasAlServidor)
    End Function

    ''' <summary>El pedido que se manda, o Nothing si todavía no hay líneas que preguntar.</summary>
    Private Function PedidoParaSugerencias() As PedidoVentaDTO
        Dim pedido As PedidoVentaDTO = PrepararPedidoParaSugerencias()
        Return If(pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse Not pedido.Lineas.Any(), Nothing, pedido)
    End Function

#Region "NestoAPI#606: qué día se entrega el pedido a la agencia"

    ' Lo calcula la API (POST api/PedidosVenta/FechaEntregaAgencia) con el mismo pedido que ModoServicioSugerido.
    ' Su propio reloj y su huella (el pedido entero: líneas, modo de servicio y de facturación, ruta, fecha): un
    ' cambio de modo no tiene por qué pedir otra vez las sugerencias, pero sí la fecha.
    Private ReadOnly _peticionesFechaEntregaAgencia As New ProgramadorPeticionesConHuella(RETARDO_SUGERENCIAS_MS,
        Sub() Application.Current?.Dispatcher?.InvokeAsync(
            Async Function() As Task
                Await RefrescarFechaEntregaAgencia()
            End Function))
    Private _programacionesFechaEntregaAgencia As Integer

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioFechaEntregaAgencia As Nesto.Infrastructure.Services.IServicioFechaEntregaAgencia

    ''' <summary>El «hoy» con el que se dice «hoy»/«mañana» (fijo en los tests).</summary>
    Friend Property Hoy As Func(Of Date) = Function() Date.Today

    ''' <summary>«Se entrega a la agencia el jueves 15/10», con el motivo de la API para el tooltip.</summary>
    Public ReadOnly Property FechaEntregaAgencia As New Nesto.Infrastructure.Models.FechaEntregaAgenciaVista()

    ''' <summary>Cuántas veces se ha preguntado de verdad al servidor (para los tests; protección de #517).</summary>
    Friend ReadOnly Property PeticionesFechaEntregaAgenciaEnviadas As Integer
        Get
            Return _peticionesFechaEntregaAgencia.PeticionesEnviadas
        End Get
    End Property

    ''' <summary>Cuántas veces se ha (re)programado el reloj (para los tests: cada cambio reprograma, no llama).</summary>
    Friend ReadOnly Property ProgramacionesFechaEntregaAgencia As Integer
        Get
            Return _programacionesFechaEntregaAgencia
        End Get
    End Property

    Private Sub PedirFechaEntregaAgenciaConDebounce()
        _programacionesFechaEntregaAgencia += 1
        _peticionesFechaEntregaAgencia.Programar()
    End Sub

    ''' <summary>Friend para poder pedirla a mano en los tests sin esperar al reloj. Los fallos no se propagan.</summary>
    Friend Function RefrescarFechaEntregaAgencia() As Task
        Return _peticionesFechaEntregaAgencia.EjecutarAsync(Of PedidoVentaDTO)(
            AddressOf PedidoParaFechaEntregaAgencia, AddressOf HuellaPedidoSugerencias,
            Sub()
                FechaEntregaAgencia.Limpiar()
                OnPropertyChanged(NameOf(DetalleMotivoModoServicio)) ' Nesto#599
            End Sub, AddressOf PedirFechaEntregaAgenciaAlServidor)
    End Function

    ''' <summary>El pedido con líneas (si no, no hay nada que entregar), con el número si se está modificando uno: así la
    ''' API no cuenta sus líneas grabadas como pendientes de otros.</summary>
    Private Function PedidoParaFechaEntregaAgencia() As PedidoVentaDTO
        Dim pedido As PedidoVentaDTO = PedidoParaSugerencias()
        If pedido IsNot Nothing Then
            pedido.numero = If(NumeroPedidoEnEdicion, 0)
        End If
        Return pedido
    End Function

    Private Async Function PedirFechaEntregaAgenciaAlServidor(pedido As PedidoVentaDTO) As Task
        Dim servicioFecha = ServicioFechaEntregaAgencia
        If servicioFecha Is Nothing Then
            Return
        End If
        Dim fecha = Await servicioFecha.CalcularPlantilla(pedido).ConfigureAwait(True)
        FechaEntregaAgencia.Aplicar(fecha, Hoy.Invoke())
        OnPropertyChanged(NameOf(DetalleMotivoModoServicio)) ' Nesto#599
    End Function

#End Region

    ''' <summary>NestoAPI#688: el modo de servicio ya no se pregunta aquí sino en OpcionesModos (RefrescarOpcionesModos).</summary>
    Private Async Function PedirSugerenciasAlServidor(pedido As PedidoVentaDTO) As Task
        AplicarOfertasSugeridas(Await servicio.OfertasSugeridas(pedido).ConfigureAwait(True))
    End Function

    Private Sub LimpiarSugerencias()
        _sugerenciaModoServicio = Nothing
        _ultimoModoSugeridoAplicado = Nothing
        AplicarOfertasSugeridas(Nothing)
        AplicarModosPermitidos(Nothing)
        AvisoModoServicio = Nothing
        OnPropertyChanged(NameOf(MotivoModoServicio))
        OnPropertyChanged(NameOf(HayMotivoModoServicio))
        OnPropertyChanged(NameOf(DetalleMotivoModoServicio)) ' Nesto#599
    End Sub

    Friend Sub AplicarSugerenciaModoServicio(sugerencia As ModoServicioSugeridoDTO)
        If sugerencia Is Nothing OrElse Not ModosServicio.EsValido(sugerencia.Modo) Then
            Return
        End If
        _sugerenciaModoServicio = sugerencia
        OnPropertyChanged(NameOf(MotivoModoServicio))
        OnPropertyChanged(NameOf(HayMotivoModoServicio))
        OnPropertyChanged(NameOf(DetalleMotivoModoServicio)) ' Nesto#599
        AplicarModosPermitidos(sugerencia)

        ' Nesto#613: modificando o ampliando un pedido, su modo grabado no lo cambia la sugerencia (solo el usuario, a
        ' propósito). Con picking la API no lo dejaría cambiar y las líneas se perdían.
        If _modoDelPedidoBase.HasValue AndAlso Not _modoCambiadoAPropositoEnPedidoBase Then
            Return
        End If

        ' Nesto#484: si el usuario ELIGIÓ un modo que ya no se puede elegir, se pasa al sugerido y se le avisa.
        ' (Si no eligió nada, es la preselección de siempre: se aplica el sugerido sin aviso.)
        If _modoServicioElegidoPorUsuario AndAlso Not ModoPermitido(ModoServicio) Then
            CambiarAModoValido(sugerencia.Modo, SelectorModosServicio.MotivoDe(sugerencia, ModoServicio))
            Return
        End If

        ' Si el usuario ya eligió modo a mano, no se le pisa: solo se le enseña el motivo.
        If _modoServicioElegidoPorUsuario Then
            Return
        End If
        AplicarModoSugerido(sugerencia.Modo)
    End Sub

    Private Sub AplicarModoSugerido(modo As Byte)
        If ModoServicio = modo Then
            _ultimoModoSugeridoAplicado = modo
            Return
        End If
        ' Si ya se intentó ese modo y el pedido no se quedó en él, fue la validación del servidor la que no
        ' dejó salir de «Todo junto»: no se insiste (si no, un diálogo de error en cada recálculo).
        If _ultimoModoSugeridoAplicado.HasValue AndAlso _ultimoModoSugeridoAplicado.Value = modo Then
            Return
        End If
        _ultimoModoSugeridoAplicado = modo
        _aplicandoSugerenciaModoServicio = True
        Try
            ModoServicio = modo
        Finally
            _aplicandoSugerenciaModoServicio = False
        End Try
    End Sub

    Friend Sub AplicarOfertasSugeridas(sugerencias As List(Of SugerenciaOfertaDTO))
        _ofertasSugeridas.Clear()
        If sugerencias IsNot Nothing Then
            For Each sugerencia In sugerencias.Where(Function(o) o IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(o.Texto))
                _ofertasSugeridas.Add(sugerencia)
            Next
        End If
        OnPropertyChanged(NameOf(OfertasSugeridas))
        OnPropertyChanged(NameOf(HayOfertasSugeridas))
        OnPropertyChanged(NameOf(CabeceraOfertasSugeridas)) ' Sugerencia 1369
    End Sub

    ''' <summary>
    ''' El pedido tal y como se mandaría a guardar, pero SOLO para preguntar: no toca el contador de
    ''' ofertas (cogerSiguienteOferta) ni ningún otro estado, porque esto se llama muchas veces.
    ''' Nothing si todavía no hay con qué preguntar.
    ''' </summary>
    Friend Function PrepararPedidoParaSugerencias() As PedidoVentaDTO
        If clienteSeleccionado Is Nothing OrElse listaProductosPedido Is Nothing Then
            Return Nothing
        End If
        Try
            SincronizarListasAlEstado()
            Dim ofertaFicticia As Integer = 0
            Dim pedido = Estado.ToPedidoVentaDTO(
                If(formaVentaPedido, "DIR"),
                Function()
                    ofertaFicticia += 1
                    Return ofertaFicticia
                End Function,
                AddressOf CalcularSerie)
            pedido.Usuario = configuracion?.usuario
            For Each linea In pedido.Lineas
                linea.Usuario = configuracion?.usuario
                linea.delegacion = delegacionUsuario
            Next
            ' Nesto#543: modos, ofertas sugeridas, fecha de agencia... son del pedido de productos: sin cursos
            QuitarLineasCurso(pedido)
            ' Caso 931728 (NestoAPI, 30/11/26): la API sugiere «Según vaya entrando» a un pedido de Algete que se recoge en
            ' tienda si la ruta es de recogida o viene la marca. Aquí va lo que se VE en la casilla (también sin tocarla);
            ' al grabar solo viaja si se ha tocado (RecogeEnTiendaParaGuardar).
            pedido.RecogeEnTienda = If(RecogeEnTienda, CType(True, Boolean?), RecogeEnTiendaParaGuardar)
            pedido.RecogeEnTiendaTocado = pedido.RecogeEnTienda.HasValue
            Return pedido
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Private _aplicarOfertaSugeridaCommand As RelayCommand(Of SugerenciaOfertaDTO)
    ''' <summary>Nesto#465: aplicar de un clic la oferta sugerida, sin obligar a teclear las cantidades.</summary>
    Public Property AplicarOfertaSugeridaCommand As RelayCommand(Of SugerenciaOfertaDTO)
        Get
            Return _aplicarOfertaSugeridaCommand
        End Get
        Private Set(value As RelayCommand(Of SugerenciaOfertaDTO))
            Dim unused = SetProperty(_aplicarOfertaSugeridaCommand, value)
        End Set
    End Property

    Private Function CanAplicarOfertaSugerida(sugerencia As SugerenciaOfertaDTO) As Boolean
        Return sugerencia IsNot Nothing AndAlso sugerencia.EsAplicable
    End Function

    ''' <summary>
    ''' Sube la línea a la cantidad que pide la oferta y le pone las unidades de regalo, por la misma ruta
    ''' que usa el vendedor al teclear (cmdActualizarProductosPedido), para que el precio y el stock se
    ''' recalculen igual. Solo las sugerencias de cantidad: las de importe dicen lo que falta, no qué añadir.
    ''' </summary>
    Friend Sub OnAplicarOfertaSugerida(sugerencia As SugerenciaOfertaDTO)
        If Not CanAplicarOfertaSugerida(sugerencia) Then
            Return
        End If
        If sugerencia.Accion = AccionesSugerenciaOferta.ANADIR_LINEA Then
            AnadirRegaloSugerido(sugerencia) ' Nesto#524
            Return
        End If
        Dim linea = listaProductosPedido?.FirstOrDefault(Function(l) l.producto?.Trim() = sugerencia.Producto?.Trim())
        If linea Is Nothing Then
            dialogService.ShowError($"El producto {sugerencia.Producto?.Trim()} ya no está en el pedido.")
            Return
        End If

        If sugerencia.CantidadSugerida > sugerencia.CantidadActual Then
            linea.cantidad += sugerencia.CantidadSugerida - sugerencia.CantidadActual
        End If
        ' Nesto#524: el «ampliar» de una combinada solo sube lo que se paga; su regalo es de otro producto y
        ' lo propone la API como «añadir línea» en cuanto el pedido llega.
        If sugerencia.Tipo <> TiposSugerenciaOferta.AMPLIAR_CANTIDAD_COMBINADA Then
            linea.cantidadOferta = sugerencia.CantidadRegalo
        End If

        cmdActualizarProductosPedido.Execute(linea)
        ActualizarTotales()
    End Sub

    Private Async Sub AnadirRegaloSugerido(sugerencia As SugerenciaOfertaDTO)
        Try
            Await AnadirRegaloSugeridoAsync(sugerencia)
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido añadir el regalo de la oferta: {ex.Message}")
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#524 (NestoAPI#626): el regalo de una oferta combinada. Se añaden las unidades de regalo del producto
    ''' (cantidadOferta: van a precio 0, como la unidad gratis de un N+M) por la misma ruta que si lo tecleara el
    ''' vendedor, para que precio, stock y validaciones se recalculen igual. El producto se busca en la plantilla
    ''' del cliente y, si no lo ha comprado nunca, en todos los productos. Si el regalo es de un grupo de
    ''' alternativas, se pregunta cuál.
    ''' </summary>
    Friend Async Function AnadirRegaloSugeridoAsync(sugerencia As SugerenciaOfertaDTO) As Task
        Dim numero As String = sugerencia.Producto?.Trim()
        If sugerencia.Alternativas IsNot Nothing AndAlso sugerencia.Alternativas.Count > 1 Then
            Dim referencias As List(Of String) = sugerencia.Alternativas.Where(Function(a) Not String.IsNullOrWhiteSpace(a)).Select(Function(a) a.Trim()).ToList()
            Dim elegida As String = dialogService.GetText("Regalo de la oferta",
                $"¿Qué referencia quiere de regalo? Puede elegir entre: {String.Join(", ", referencias)}.", numero)
            If String.IsNullOrWhiteSpace(elegida) Then
                Return ' cancelado
            End If
            numero = referencias.FirstOrDefault(Function(a) String.Equals(a, elegida.Trim(), StringComparison.OrdinalIgnoreCase))
            If numero Is Nothing Then
                dialogService.ShowError($"La referencia {elegida.Trim()} no es ninguna de las de la oferta ({String.Join(", ", referencias)}).")
                Return
            End If
        End If

        Dim linea As LineaPlantillaVenta = Await BuscarLineaParaAnadirAsync(numero)
        If IsNothing(linea) Then
            dialogService.ShowError($"No se ha encontrado el producto {numero}. Búsquelo a mano y póngale las unidades de regalo.")
            Return
        End If
        linea.cantidadOferta += sugerencia.CantidadRegalo
        cmdActualizarProductosPedido.Execute(linea)
        ActualizarTotales()
    End Function

#End Region

    ''' <summary>Vuelve a «Todo junto» (servirJunto marcado) cuando el servidor o la usuaria no aceptan salir de él.</summary>
    Friend Sub RevertirAServirJunto()
        ' Nesto#525: si el modo del que se vuelve lo había puesto el sistema (con aviso) después de que el usuario
        ' eligiera, el aviso que se ve ya no es verdad: se cambia por el de la vuelta a «Todo junto».
        Dim anterior As Byte = ModoServicio
        Dim avisar As Boolean = _modoServicioElegidoPorUsuario AndAlso HayAvisoModoServicio AndAlso
            Not ModosServicio.EsTodoJunto(anterior)
        Dim modoJunto As Byte = ModoJuntoAlQueVolver
        Estado.ModoServicio = modoJunto
        Estado.ServirJunto = True
        If direccionEntregaSeleccionada IsNot Nothing Then
            direccionEntregaSeleccionada.servirJunto = True
        End If
        OnPropertyChanged(NameOf(ModoServicio))
        OnPropertyChanged(NameOf(direccionEntregaSeleccionada))
        OnPropertyChanged(NameOf(baseImponibleParaPortes))
        If avisar Then
            AvisoModoServicio = $"No se ha podido pasar a «{ModosServicio.Nombre(anterior)}»: el pedido se queda en «{ModosServicio.Nombre(modoJunto)}»."
        End If
    End Sub

    ' Sugerencia 1340: el modo «todo junto» del que se salió (1 o 6), al que se vuelve si no se puede salir.
    Private _modoJuntoAlQueVolver As Byte = ModosServicio.TODO_JUNTO

    Private ReadOnly Property ModoJuntoAlQueVolver As Byte
        Get
            Return If(ModosServicio.EsTodoJunto(_modoJuntoAlQueVolver), _modoJuntoAlQueVolver, ModosServicio.TODO_JUNTO)
        End Get
    End Property

    Private Async Sub OnValidarServirJunto()
        ' Issue #286: Si direccionEntregaSeleccionada es Nothing (durante restauración de borrador), salir
        If direccionEntregaSeleccionada Is Nothing Then
            Return
        End If

        ' Si se está marcando (no desmarcando), no validar
        If direccionEntregaSeleccionada.servirJunto Then
            Return
        End If

        Dim modoElegido As Byte = ModoServicio
        Dim modoJunto As Byte = ModoJuntoAlQueVolver ' Sugerencia 1340: 1 o 6
        ' Sugerencia 1460 (Sancho, ALC, 25/11/26): si la API ya ha dicho que «Todo junto» no vale para este pedido (en tienda
        ' solo «Según vaya entrando»), volver a él es un callejón sin salida: el combo enseña «Todo junto», pero al guardar la
        ' API lo pasa a «Según vaya entrando» y rechaza el pedido con el mismo mensaje. Ahí no se vuelve: se dice qué hacer.
        Dim almacen As String = If(almacenSeleccionado?.Codigo, "ALG")
        Dim sinVueltaATodoJunto As Boolean = Not ModoPermitido(ModosServicio.TODO_JUNTO) AndAlso ModoPermitido(modoElegido)
        Try
            Dim lineas As List(Of LineaPlantillaVenta) = LineasPedidoSinCursos ' Nesto#543: sin cursos
            Dim respuesta = Await ValidarSalirDeTodoJunto(lineas, modoElegido).ConfigureAwait(True)

            ' Nesto#527 (como Nesto#452 en el detalle del pedido): si el servidor deniega porque hay muestras
            ' (o bonificados) sin stock que se quedarían pendientes y todas están en el pedido, se ofrece
            ' quitarlas en el mismo paso. Nunca se quita nada sin confirmación, y antes de quitarlas se
            ' revalida SIN ellas: si seguiría denegado por otro motivo, el pedido no se toca.
            Dim lineasAQuitar As New List(Of LineaPlantillaVenta)
            If Not respuesta.PuedeDesmarcar Then
                lineasAQuitar = LineasQueImpidenSalirDeTodoJunto(lineas, respuesta.ProductosProblematicos)
                If Not SePuedeOfrecerQuitarlas(lineasAQuitar, respuesta.ProductosProblematicos) Then
                    If sinVueltaATodoJunto Then
                        QuedarseSinModoQueValgaAvisando(modoElegido, almacen)
                        dialogService.ShowError(TextoSinModoQueValga(respuesta.Mensaje, modoElegido, almacen))
                        Return
                    End If
                    VolverATodoJuntoAvisando(modoElegido)
                    dialogService.ShowError(AnadirVueltaATodoJunto(respuesta.Mensaje, modoJunto))
                    Return
                End If
                Dim oferta As String = If(sinVueltaATodoJunto,
                    ConstruirOfertaQuitarSinModoQueValga(lineasAQuitar, modoElegido, almacen),
                    ConstruirOfertaQuitarYCambiarModo(lineasAQuitar, modoElegido, modoJunto))
                If Not dialogService.ShowConfirmationAnswer("Modo de servicio", oferta) Then
                    If sinVueltaATodoJunto Then
                        QuedarseSinModoQueValgaAvisando(modoElegido, almacen)
                    Else
                        VolverATodoJuntoAvisando(modoElegido)
                    End If
                    Return
                End If
                Dim lineasQueQuedan = lineas.Where(Function(l) Not lineasAQuitar.Contains(l)).ToList()
                respuesta = Await ValidarSalirDeTodoJunto(lineasQueQuedan, modoElegido).ConfigureAwait(True)
                If Not respuesta.PuedeDesmarcar Then
                    Dim inicio As String = $"No se ha quitado ninguna línea: aunque se quitaran, el pedido seguiría sin poder pasar a «{ModosServicio.Nombre(modoElegido)}». "
                    If sinVueltaATodoJunto Then
                        QuedarseSinModoQueValgaAvisando(modoElegido, almacen)
                        dialogService.ShowError(inicio & TextoSinModoQueValga(respuesta.Mensaje, modoElegido, almacen))
                        Return
                    End If
                    VolverATodoJuntoAvisando(modoElegido)
                    dialogService.ShowError(inicio & AnadirVueltaATodoJunto(respuesta.Mensaje, modoJunto))
                    Return
                End If
            End If

            ' NestoAPI#187: aviso no-bloqueante (comisión por envío). Si el usuario
            ' cancela, revertimos el desmarcado; si acepta, lo dejamos tal cual.
            If Not String.IsNullOrEmpty(respuesta.Aviso) Then
                If Not dialogService.ShowConfirmationAnswer("Servir Junto", respuesta.Aviso) Then
                    RevertirAServirJunto()
                    Return
                End If
            End If

            ' Nesto#527: solo ahora, con el modo aceptado por el servidor y por la usuaria, se quitan del
            ' pedido las líneas que lo impedían (en la plantilla, quitar un producto es dejarlo a cantidad 0).
            If lineasAQuitar.Any() Then
                For Each linea In lineasAQuitar
                    linea.cantidad = 0
                    linea.cantidadOferta = 0
                    cmdActualizarProductosPedido.Execute(linea)
                Next
                ActualizarTotales()
            End If
        Catch ex As Exception
            ' Si hay error, permitir desmarcar (fail-safe)
        End Try
    End Sub

    ''' <summary>
    ''' Pide al servidor si el pedido puede salir de «Todo junto» con las líneas indicadas (todas las del
    ''' pedido, o las que quedarían tras quitar las problemáticas en Nesto#527).
    ''' </summary>
    Private Function ValidarSalirDeTodoJunto(lineas As IEnumerable(Of LineaPlantillaVenta), modo As Byte) As Task(Of ValidarServirJuntoResponse)
        ' Issue #141: No saltar validación si no hay regalos - dejar que el servidor decida
        ' Issue NestoAPI#161: se envían también las líneas del pedido para que el backend
        ' pueda detectar muestras (subgrupo MMP) que se quedarían pendientes.
        Dim almacen As String = If(almacenSeleccionado?.Codigo, "ALG")
        Dim regalosSeleccionados = ListaRegalosSeleccionados
        Dim productosConCantidad = If(
            regalosSeleccionados IsNot Nothing AndAlso regalosSeleccionados.Any(),
            regalosSeleccionados.Select(Function(r) New ProductoBonificadoConCantidadRequest With {
                .ProductoId = r.producto,
                .Cantidad = r.cantidad
            }).ToList(),
            New List(Of ProductoBonificadoConCantidadRequest)()
        )
        ' NestoAPI#175: marcamos como candidato a bonificado Ganavisiones toda línea
        ' a 0 EUR (descuento 100%). El servidor confirma contra la tabla Ganavision
        ' y descarta los falsos positivos (MMP, regalos por importe, etc.).
        Dim lineasDelPedido = lineas _
            .Where(Function(l) Not String.IsNullOrWhiteSpace(l.producto) AndAlso l.cantidad > 0) _
            .Select(Function(l) New ProductoBonificadoConCantidadRequest With {
                .ProductoId = l.producto,
                .Cantidad = l.cantidad,
                .EsBonificadoGanavisiones = l.baseImponible = 0
            }).ToList()

        ' NestoAPI#187: pasamos los datos del pedido para que el backend evalúe si
        ' aplica comisión contra reembolso y nos devuelva el aviso correspondiente.
        ' NotaEntrega no aplica en PlantillaVenta (pedidos nuevos desde cliente).
        ' Nesto#595: en la pantalla del modo de entrega aún no se han elegido la forma ni los plazos de pago:
        ' se mandan las condiciones efectivas (las elegidas o, si no, las de la ficha del contacto).
        Dim condiciones = CondicionesPagoParaValidar()
        Return ServicioServirJunto.Validar(
            almacen,
            productosConCantidad,
            lineasDelPedido,
            condiciones.FormaPago,
            condiciones.PlazosPago,
            condiciones.Ccc,
            condiciones.PeriodoFacturacion,
            False,
            modoServicio:=modo) ' NestoAPI#482: el mensaje nombra el modo elegido
    End Function

    ''' <summary>
    ''' Nesto#595 (Manuel, pedido 929816, 03/11/26): condiciones de pago con las que se valida el modo de servicio.
    ''' La forma y los plazos de Estado solo se rellenan en la pantalla de pago (al elegirlos en sus selectores);
    ''' antes de llegar a ella se usan los de la ficha del contacto, que la plantilla ya tiene en memoria
    ''' (FormaPagoCliente/PlazoPagoCliente, que salen de direccionEntregaSeleccionada). El CCC sigue la regla de
    ''' crear el pedido: solo va si la forma de pago lo lleva (elegida: cccObligatorio; de la ficha: recibo
    ''' bancario, o forma desconocida para no perder el dato).
    ''' </summary>
    Friend Function CondicionesPagoParaValidar() As (FormaPago As String, PlazosPago As String, Ccc As String, PeriodoFacturacion As String)
        Dim contacto As DireccionesEntregaCliente = direccionEntregaSeleccionada
        Dim formaPago As String = PrimeroNoVacio(Estado?.FormaPago, FormaPagoCliente, contacto?.formaPago)
        Dim plazosPago As String = PrimeroNoVacio(Estado?.PlazosPago, PlazoPagoCliente, contacto?.plazosPago)
        Dim periodoFacturacion As String = PrimeroNoVacio(Estado?.PeriodoFacturacion, contacto?.periodoFacturacion)
        Dim ccc As String
        If FormaPagoSeleccionada IsNot Nothing Then
            ' Ya elegida en la pantalla de pago: lo que vaya a llevar el pedido (CccSeleccionado puede estar vacío a propósito).
            ccc = If(FormaPagoSeleccionada.cccObligatorio, PrimeroNoVacio(Estado?.Ccc), Nothing)
        ElseIf String.IsNullOrWhiteSpace(formaPago) OrElse ControlesUsuario.ReglaCCCRecibo.EsReciboBancario(formaPago) Then
            ccc = PrimeroNoVacio(Estado?.Ccc, contacto?.ccc)
        Else
            ccc = Nothing
        End If
        Return (formaPago, plazosPago, ccc, periodoFacturacion)
    End Function

    Private Shared Function PrimeroNoVacio(ParamArray valores As String()) As String
        Return valores.FirstOrDefault(Function(v) Not String.IsNullOrWhiteSpace(v))
    End Function

    ''' <summary>
    ''' Nesto#527: vuelve a «Todo junto» y lo deja dicho junto al selector, para que no parezca que el modo
    ''' elegido se ha quedado puesto (María José, 15/10/26: 8 intentos seguidos sin saberlo).
    ''' </summary>
    Private Sub VolverATodoJuntoAvisando(modoElegido As Byte)
        Dim modoJunto As Byte = ModoJuntoAlQueVolver
        RevertirAServirJunto()
        AvisoModoServicio = $"No se ha podido pasar a «{ModosServicio.Nombre(modoElegido)}»: el pedido se queda en «{ModosServicio.Nombre(modoJunto)}»."
    End Sub

    ''' <summary>
    ''' Sugerencia 1460: «Todo junto» no vale para este pedido (en tienda solo «Según vaya entrando»), así que no se vuelve a él:
    ''' el modo elegido se queda y junto al selector queda dicho qué hay que hacer para poder guardarlo.
    ''' </summary>
    Private _avisoPuestoAlValidar As Boolean

    Private Sub QuedarseSinModoQueValgaAvisando(modoElegido As Byte, almacen As String)
        _avisoPuestoAlValidar = True
        AvisoModoServicio = $"En {almacen} el pedido solo puede salir «{ModosServicio.Nombre(modoElegido)}» y lleva productos sin stock allí que no pueden " &
            $"quedarse pendientes: quítelos del pedido o cambie el almacén a ALG."
    End Sub

    ''' <summary>
    ''' Sugerencia 1460: el mensaje del servidor sin la salida de «elija otro modo de servicio» (en tienda no hay otro) y con lo que
    ''' sí se puede hacer: quitar esos productos o servir el pedido desde Algete.
    ''' </summary>
    Friend Shared Function TextoSinModoQueValga(mensaje As String, modoElegido As Byte, almacen As String) As String
        Dim texto As String = QuitarOtroModoDeServicio(mensaje)
        Dim salida As String = $"En {almacen} el pedido solo puede salir «{ModosServicio.Nombre(modoElegido)}», así que no se podrá guardar mientras lleve " &
            $"esos productos: quítelos del pedido o cambie el almacén a ALG para servirlo desde Algete."
        If texto = String.Empty Then
            Return salida
        End If
        Return texto & " " & salida
    End Function

    ''' <summary>Sugerencia 1460: quita «O elija otro modo de servicio (…).» / «o elija otro modo de servicio (…).» del mensaje de la API.</summary>
    Friend Shared Function QuitarOtroModoDeServicio(mensaje As String) As String
        Dim texto As String = System.Text.RegularExpressions.Regex.Replace(If(mensaje, String.Empty), "\s*\b[Oo] elija otro modo de servicio(\s*\([^)]*\))?\.?", String.Empty).Trim()
        If texto <> String.Empty AndAlso Not (texto.EndsWith(".") OrElse texto.EndsWith("!") OrElse texto.EndsWith("?")) Then
            texto &= "."
        End If
        Return texto
    End Function

    ''' <summary>Sugerencia 1460: la oferta de quitar las líneas cuando no hay vuelta a «Todo junto» (en tienda).</summary>
    Friend Shared Function ConstruirOfertaQuitarSinModoQueValga(lineasAQuitar As IEnumerable(Of LineaPlantillaVenta), modoElegido As Byte, almacen As String) As String
        Dim nombreModo As String = ModosServicio.Nombre(modoElegido)
        Dim sb As New StringBuilder()
        sb.AppendLine($"En {almacen} el pedido solo puede salir «{nombreModo}» y estas líneas no tienen stock allí y no pueden quedarse pendientes:")
        For Each linea In lineasAQuitar
            sb.AppendLine($" · {linea.producto?.Trim()} {linea.texto?.Trim()}".TrimEnd())
        Next
        sb.AppendLine()
        sb.AppendLine("¿Quiere quitarlas del pedido?")
        sb.Append($"Si no, no se podrá guardar con ellas: cambie el almacén a ALG para servirlo desde Algete.")
        Return sb.ToString()
    End Function

    ''' <summary>Nesto#527: el mensaje del servidor, terminado con que el pedido se queda en «Todo junto».</summary>
    Friend Shared Function AnadirVueltaATodoJunto(mensaje As String, Optional modoAlQueVuelve As Byte = ModosServicio.TODO_JUNTO) As String
        Dim vuelta As String = $"El pedido se queda en «{ModosServicio.Nombre(modoAlQueVuelve)}»."
        Dim texto As String = If(mensaje, String.Empty).Trim()
        If texto = String.Empty Then
            Return vuelta
        End If
        If Not (texto.EndsWith(".") OrElse texto.EndsWith("!") OrElse texto.EndsWith("?")) Then
            texto &= "."
        End If
        Return texto & " " & vuelta
    End Function

    ''' <summary>
    ''' Nesto#527: líneas del pedido cuyo producto está entre los problemáticos que devolvió el servidor
    ''' (comparación sin relleno ni mayúsculas, como los char de BD).
    ''' </summary>
    Friend Shared Function LineasQueImpidenSalirDeTodoJunto(lineas As IEnumerable(Of LineaPlantillaVenta), problematicos As IEnumerable(Of ProductoSinStockDTO)) As List(Of LineaPlantillaVenta)
        If lineas Is Nothing OrElse problematicos Is Nothing Then Return New List(Of LineaPlantillaVenta)
        Dim ids = New HashSet(Of String)(problematicos.Where(Function(p) Not String.IsNullOrWhiteSpace(p?.ProductoId)).Select(Function(p) p.ProductoId.Trim()), StringComparer.OrdinalIgnoreCase)
        Return lineas _
            .Where(Function(l) l IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(l.producto) AndAlso l.cantidad > 0 AndAlso ids.Contains(l.producto.Trim())) _
            .ToList()
    End Function

    ''' <summary>
    ''' Nesto#527: solo se ofrece quitarlas si TODOS los productos problemáticos están en el pedido (si
    ''' alguno es, p. ej., un regalo de la lista de regalos, quitar las líneas no resolvería nada).
    ''' </summary>
    Friend Shared Function SePuedeOfrecerQuitarlas(lineasAQuitar As IEnumerable(Of LineaPlantillaVenta), problematicos As IEnumerable(Of ProductoSinStockDTO)) As Boolean
        If lineasAQuitar Is Nothing OrElse problematicos Is Nothing Then Return False
        Dim lineas = lineasAQuitar.ToList()
        If Not lineas.Any() OrElse Not problematicos.Any() Then Return False
        Dim productosEnLineas = New HashSet(Of String)(lineas.Select(Function(l) l.producto.Trim()), StringComparer.OrdinalIgnoreCase)
        Return problematicos.All(Function(p) Not String.IsNullOrWhiteSpace(p?.ProductoId) AndAlso productosEnLineas.Contains(p.ProductoId.Trim()))
    End Function

    ''' <summary>Nesto#527: texto de la confirmación que ofrece quitar las líneas y cambiar de modo en un paso.</summary>
    Friend Shared Function ConstruirOfertaQuitarYCambiarModo(lineasAQuitar As IEnumerable(Of LineaPlantillaVenta), modoElegido As Byte, Optional modoAlQueVuelve As Byte = ModosServicio.TODO_JUNTO) As String
        Dim nombreModo As String = ModosServicio.Nombre(modoElegido)
        Dim sb As New StringBuilder()
        sb.AppendLine($"No se puede pasar el pedido a «{nombreModo}» porque estas líneas se quedarían pendientes y no está permitido:")
        For Each linea In lineasAQuitar
            sb.AppendLine($" · {linea.producto?.Trim()} {linea.texto?.Trim()}".TrimEnd())
        Next
        sb.AppendLine()
        sb.AppendLine($"¿Quiere quitarlas del pedido y pasarlo a «{nombreModo}»?")
        sb.Append($"Si no, el pedido se queda en «{ModosServicio.Nombre(modoAlQueVuelve)}».")
        Return sb.ToString()
    End Function

    ''' <summary>
    ''' Nesto#531 (gemela de NestoAPI#649): en un pedido que sale por ruta desde Algete, las muestras
    ''' (subgrupo MMP) solo pueden llevar las unidades que hay en Algete; la API rechaza al grabar las que
    ''' pasan de ahí. Es la misma regla en la plantilla, para ofrecerlo ANTES de grabar: líneas nuevas de
    ''' muestra con el stock ya cargado del almacén del pedido (ALG) y menos disponible que cantidad.
    ''' Las líneas ya guardadas (edición) no se miran: la API solo cuenta lo que se añade y aquí el
    ''' disponible incluye la reserva de la propia línea. Presupuestos y pedidos de tienda, fuera.
    ''' </summary>
    Friend Shared Function MuestrasPorEncimaDeAlgete(lineas As IEnumerable(Of LineaPlantillaVenta), ruta As String, almacen As String, esPresupuesto As Boolean) As List(Of LineaPlantillaVenta)
        If lineas Is Nothing OrElse esPresupuesto OrElse Not SalePorRutaDesdeAlgete(ruta, almacen) Then
            Return New List(Of LineaPlantillaVenta)
        End If
        Return lineas.Where(Function(l) l IsNot Nothing AndAlso
                                EsMuestra(l) AndAlso
                                l.idLineaPedido = 0 AndAlso
                                l.stockActualizado AndAlso
                                l.cantidad > 0 AndAlso
                                l.cantidadDisponible < l.cantidad).ToList()
    End Function

    ''' <summary>Nesto#531: ruta de reparto (no recoger en tienda, Glovo…) y almacén del pedido ALG.</summary>
    Friend Shared Function SalePorRutaDesdeAlgete(ruta As String, almacen As String) As Boolean
        If String.IsNullOrWhiteSpace(ruta) OrElse String.IsNullOrWhiteSpace(almacen) Then Return False
        Return Constantes.Pedidos.RUTAS_QUE_SALEN_DE_ALGETE.Contains(ruta.Trim(), StringComparer.OrdinalIgnoreCase) AndAlso
            String.Equals(almacen.Trim(), Constantes.Almacenes.ALMACEN_ALGETE, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Nesto#531: la plantilla trae la descripción del subgrupo; se acepta también el código.</summary>
    Friend Shared Function EsMuestra(linea As LineaPlantillaVenta) As Boolean
        Dim subGrupo As String = linea?.subGrupo?.Trim()
        Return String.Equals(subGrupo, Constantes.Productos.Grupos.MUESTRAS, StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(subGrupo, Constantes.Productos.Grupos.DESCRIPCION_MUESTRAS, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Nesto#531: texto de la confirmación que ofrece dejar las muestras en lo que hay en Algete.</summary>
    Friend Shared Function ConstruirOfertaAjustarMuestrasAlgete(muestras As IEnumerable(Of LineaPlantillaVenta)) As String
        Dim lista = muestras.ToList()
        Dim sb As New StringBuilder()
        sb.AppendLine("Este pedido sale por ruta desde Algete y las muestras solo pueden llevar las unidades que hay allí (no se reponen para un pedido):")
        For Each linea In lista
            Dim hay As String = If(linea.cantidadDisponible <= 0, "no hay ninguna", $"solo hay {linea.cantidadDisponible}")
            sb.AppendLine($" · {linea.producto?.Trim()} {linea.texto?.Trim()}: pide {linea.cantidad}, {hay} en Algete")
        Next
        sb.AppendLine()
        sb.AppendLine(If(lista.Count = 1,
                         "¿Quiere dejarla en lo que hay en Algete (si no hay ninguna, se quita del pedido) y grabar el pedido?",
                         "¿Quiere dejarlas en lo que hay en Algete (las que no tienen ninguna se quitan del pedido) y grabar el pedido?"))
        sb.Append("Si no, el pedido no se graba y puede cambiarlas usted.")
        Return sb.ToString()
    End Function

    ''' <summary>Nesto#531: deja cada muestra en las unidades disponibles en Algete (0 = fuera del pedido).</summary>
    Friend Shared Sub AjustarMuestrasAAlgete(muestras As IEnumerable(Of LineaPlantillaVenta))
        For Each linea In muestras
            linea.cantidad = Math.Max(0, linea.cantidadDisponible)
        Next
    End Sub
#End Region

    Friend _clienteSeleccionado As ClienteJson
    Public Property clienteSeleccionado As ClienteJson
        Get
            Return _clienteSeleccionado
        End Get
        Set(ByVal value As ClienteJson)
            If Not IsNothing(value) AndAlso String.IsNullOrWhiteSpace(value.cifNif) Then
                If ultimoClienteAbierto = value.cliente Then
                    Dim mensajeError As String = String.Format("A este cliente le faltan datos. Si continua es{0}posible que no pueda finalizar el pedido. Elija entre rellenar los{0}datos que faltan (Cancel) o continuar con el pedido (OK)", Environment.NewLine)
                    Dim continuar As Boolean
                    dialogService.ShowConfirmation("Faltan datos en el cliente", mensajeError, Sub(r)
                                                                                                   continuar = r.Result = ResultadoBoton.OK
                                                                                               End Sub)
                    If continuar Then
                        SeleccionarElCliente(value)
                    Else
                        NavegarAClienteCrear(value)
                    End If
                Else
                    ultimoClienteAbierto = value.cliente
                    NavegarAClienteCrear(value)
                End If
            ElseIf Not IsNothing(value) Then
                SeleccionarElCliente(value)
            End If
            If _clienteSeleccionado.cliente = Constantes.Clientes.Especiales.EL_EDEN Then
                _peticionesFechaMinima += 1 ' caso 931892: una respuesta pendiente de antes no pisa el «hoy» de El Edén
                fechaMinimaEntrega = Date.Today
                PonerFechaEntregaAutomatica(Date.Today)
            End If
            OnPropertyChanged(NameOf(SePuedeFinalizar))
            Dim unusedIva = CargarIvaPublicoFinal()
        End Set
    End Property

    ' Sugerencia 1192: con un cliente de público final, los parámetros de IVA de su IVA para enseñar el precio con
    ' IVA en la lista de productos; Nothing si no es de público final (o no se han podido cargar: no se enseña).
    Private _parametrosIvaPublicoFinal As List(Of ParametrosIvaBase)

    Friend Async Function CargarIvaPublicoFinal() As Task
        Dim cliente = _clienteSeleccionado
        If cliente Is Nothing OrElse Not PrecioConIvaPublicoFinal.EsPublicoFinal(cliente.estado, cliente.iva, cliente.cliente) Then
            _parametrosIvaPublicoFinal = Nothing
        Else
            Try
                _parametrosIvaPublicoFinal = Await servicioPedidosVenta.CargarParametrosIva(
                    If(cliente.empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO), cliente.iva.Trim())
            Catch
                _parametrosIvaPublicoFinal = Nothing
            End Try
        End If
        AplicarIvaPublicoFinal()
    End Function

    ''' <summary>Sugerencia 1192: pone (o quita) a cada línea el porcentaje de IVA para el texto «con IVA: …».</summary>
    Friend Sub AplicarIvaPublicoFinal()
        If ListaFiltrableProductos Is Nothing Then Return
        Dim parametros = _parametrosIvaPublicoFinal
        Dim listas = {ListaFiltrableProductos.ListaOriginal, ListaFiltrableProductos.Lista, ListaFiltrableProductos.ListaFijada}
        For Each lista In listas
            If lista Is Nothing Then Continue For
            For Each linea In lista.OfType(Of LineaPlantillaVenta)().ToList()
                If parametros Is Nothing Then
                    linea.PorcentajeIvaPublicoFinal = Nothing
                Else
                    linea.PorcentajeIvaPublicoFinal = PrecioConIvaPublicoFinal.PorcentajeDe(linea.iva, parametros)
                End If
            Next
        Next
    End Sub

    ''' <summary>
    ''' Email para enviar cobro por tarjeta. Delegado a Estado.
    ''' </summary>
    Public Property CobroTarjetaCorreo As String
        Get
            Return Estado.CobroTarjetaCorreo
        End Get
        Set(value As String)
            If Estado.CobroTarjetaCorreo <> value Then
                Estado.CobroTarjetaCorreo = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ''' <summary>
    ''' Móvil para enviar cobro por tarjeta. Delegado a Estado.
    ''' </summary>
    Public Property CobroTarjetaMovil As String
        Get
            Return Estado.CobroTarjetaMovil
        End Get
        Set(value As String)
            If Estado.CobroTarjetaMovil <> value Then
                Estado.CobroTarjetaMovil = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ''' <summary>
    ''' «Su pedido / P.O.» del cliente. Delegado a Estado. Nesto#562: la vista ya bindeaba SuPedido, pero el ViewModel no
    ''' tenía la propiedad (solo Estado), así que lo escrito en la plantilla no llegaba nunca al pedido.
    ''' </summary>
    Public Property SuPedido As String
        Get
            Return Estado.SuPedido
        End Get
        Set(value As String)
            If Not String.Equals(Estado.SuPedido, value) Then
                Estado.SuPedido = value
                OnPropertyChanged()
                OnPropertyChanged(NameOf(FaltaSuPedido))
            End If
        End Set
    End Property

#Region "Nesto#562 (NestoAPI#723): P.O. obligatorio por cliente"
    Private _versionSuPedido As Integer
    Private _suPedidoObligatorio As Boolean
    ''' <summary>El cliente elegido exige el P.O. en todos sus pedidos: «Su pedido» se resalta. Quien manda al grabar es el servidor (400).</summary>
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

    ''' <summary>El cliente exige el P.O. y todavía no está escrito (el campo sale en rojo).</summary>
    Public ReadOnly Property FaltaSuPedido As Boolean
        Get
            Return ReglaSuPedidoObligatorio.Falta(SuPedidoObligatorio, SuPedido)
        End Get
    End Property

    Private Async Sub CargarSuPedidoObligatorio()
        Try
            Await CargarSuPedidoObligatorioAsync()
        Catch ex As Exception
            ' Es una ayuda: si algo falla, el campo no se resalta y el servidor sigue mandando
        End Try
    End Sub

    ''' <summary>Pregunta si el cliente elegido exige el P.O. Si mientras tanto se elige otro cliente, la respuesta se descarta.</summary>
    Friend Async Function CargarSuPedidoObligatorioAsync() As Task
        _versionSuPedido += 1
        Dim version As Integer = _versionSuPedido
        Dim cliente As ClienteJson = clienteSeleccionado
        SuPedidoObligatorio = cliente IsNot Nothing AndAlso cliente.suPedidoObligatorio
        If cliente Is Nothing OrElse servicioPedidosVenta Is Nothing OrElse String.IsNullOrWhiteSpace(cliente.cliente) Then
            Return
        End If
        Dim exige As Boolean
        Try
            exige = Await servicioPedidosVenta.LeerSuPedidoObligatorio(cliente.empresa, cliente.cliente)
        Catch ex As Exception
            Return
        End Try
        If version = _versionSuPedido Then
            SuPedidoObligatorio = exige
        End If
    End Function
#End Region

    ''' <summary>
    ''' Comentario para la ruta de entrega. Delegado a Estado.
    ''' </summary>
    Public Property ComentarioRuta As String
        Get
            Return Estado.ComentarioRuta
        End Get
        Set(value As String)
            If Estado.ComentarioRuta <> value Then
                Estado.ComentarioRuta = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ' NestoAPI#253 / Nesto#389: casilla "Avisar con importe cuando coja picking"
    Public Property AvisarConImporteAlCogerPicking As Boolean
        Get
            Return Estado.AvisarConImporteAlCogerPicking
        End Get
        Set(value As Boolean)
            If Estado.AvisarConImporteAlCogerPicking <> value Then
                Estado.AvisarConImporteAlCogerPicking = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ''' <summary>
    ''' Comentario de picking introducido por el usuario. Delegado a Estado.
    ''' Diferente de ComentarioPickingCliente que viene del cliente.
    ''' </summary>
    Public Property ComentarioPicking As String
        Get
            Return Estado.ComentarioPicking
        End Get
        Set(value As String)
            If Estado.ComentarioPicking <> value Then
                Estado.ComentarioPicking = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ''' <summary>
    ''' Código del contacto/dirección de entrega seleccionado. Delegado a Estado.
    ''' Usado para binding con SelectorDireccionEntrega.Seleccionada
    ''' </summary>
    Public Property ContactoSeleccionado As String
        Get
            Return Estado.Contacto
        End Get
        Set(value As String)
            If Estado.Contacto <> value Then
                Estado.Contacto = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    ''' <summary>
    ''' Dirección de entrega seleccionada. Sincroniza datos con Estado.
    ''' </summary>
    Friend _direccionEntregaSeleccionada As DireccionesEntregaCliente
    Public Property direccionEntregaSeleccionada As DireccionesEntregaCliente
        Get
            Return _direccionEntregaSeleccionada
        End Get
        Set(ByVal value As DireccionesEntregaCliente)
            If ComentarioRuta = _direccionEntregaSeleccionada?.comentarioRuta Then
                ComentarioRuta = String.Empty
            End If
            Dim codigoPostalAnterior = _direccionEntregaSeleccionada?.codigoPostal
            ' Nesto#525: el SelectorDireccionEntrega vuelve a empujar la dirección (otra instancia del MISMO
            ' contacto) al recargar su lista (cambia TotalPedido, la BarraFiltro, se vuelve a la pestaña...).
            ' Eso no es un cambio de dirección: no se reinicia nada de lo que el usuario ya eligió.
            Dim anteriorDireccion As DireccionesEntregaCliente = _direccionEntregaSeleccionada
            Dim mismoContacto As Boolean = _borradorEnRestauracion Is Nothing AndAlso
                EsMismoContacto(_clienteDireccionEntrega, anteriorDireccion, Estado.Cliente, value)
            ' Si estamos restaurando un borrador, aplicar valores ANTES de SetProperty
            ' para que PropertyChanged notifique los bindings con los valores correctos
            If value IsNot Nothing AndAlso _borradorEnRestauracion IsNot Nothing Then
                value.servirJunto = _borradorEnRestauracion.ServirJunto
                Estado.ModoServicio = _borradorEnRestauracion.ModoServicio ' Nesto#476
                ' Nesto#483: el modo que traiga el borrador manda sobre lo que sugiera el servidor.
                _modoServicioElegidoPorUsuario = _borradorEnRestauracion.ModoServicio.HasValue
            ElseIf mismoContacto Then
                ' Nesto#525: se conservan el modo de servicio, el de facturación, las marcas de elección del usuario
                ' y el último sugerido aplicado. Solo hay que pasar el servirJunto a la instancia nueva, porque
                ' de ahí lo leen el getter de ModoServicio, los portes, los bonificables y la validación.
                value.servirJunto = anteriorDireccion.servirJunto
            ElseIf value IsNot Nothing Then
                Dim modoAntesDelCambio As Byte = ModoServicio
                Dim habiaElegidoModo As Boolean = _modoServicioElegidoPorUsuario AndAlso anteriorDireccion IsNot Nothing
                ' NestoAPI#482: el pedido nuevo NACE en el modo por defecto (3 salvo parámetro). No se arrastra
                ' el ServirJunto de la ficha: dejaba pedidos «todo junto» sin servir nunca por una referencia
                ' agotada o anulada (Carlos, 16/09/26). El usuario puede cambiarlo en el selector.
                ' Nesto#483 (trampa 2): si el servidor ya ha contestado, ese es el defecto del pedido; cambiar
                ' de contacto no puede perder lo calculado. Y como el modo se reinicia, la eleccion manual
                ' anterior tambien: a partir de aqui vuelve a mandar la sugerencia.
                Dim modoInicial As Byte = ModoServicioPorDefectoEfectivo()
                Estado.ModoServicio = modoInicial
                value.servirJunto = ModosServicio.EsTodoJunto(modoInicial)
                _modoServicioElegidoPorUsuario = False
                _ultimoModoSugeridoAplicado = modoInicial
                ' Nesto#493: el modo de facturación también se reinicia con la dirección: arranca en el que deriva
                ' del «Mantener junto» de la ficha (como siempre) y lo completa el sugerido de la API.
                Estado.ModoFacturacion = Nothing
                _modoFacturacionElegidoPorUsuario = False
                ServirPendienteAlHaberStock.Reiniciar() ' NestoAPI#688
                ' Nesto#525: nada de cambiar en silencio. Si el usuario había elegido un modo y al cambiar de
                ' contacto se pierde, se le dice (no se nombra el nuevo: la sugerencia lo puede recalcular).
                AvisoModoServicio = If(habiaElegidoModo AndAlso modoAntesDelCambio <> modoInicial,
                    TextoAvisoModoReiniciadoPorDireccion(modoAntesDelCambio), Nothing)
            End If
            If value IsNot Nothing Then
                _clienteDireccionEntrega = Estado.Cliente
            End If
            Dim unused = SetProperty(_direccionEntregaSeleccionada, value)

            ' Sincronizar datos de dirección con Estado
            If value IsNot Nothing Then
                Estado.Contacto = value.contacto
                ' Pedido 929498 (MariaJose, 28/10/26): el IVA del pedido es el del CONTACTO de entrega (cada contacto es una ficha
                ' con su régimen: el 1 era de recargo, E52, y el pedido salió con el G21 del contacto 0). Si el usuario quitó el
                ' IVA a mano (Nothing, botón «Cambiar IVA») se respeta; al restaurar un borrador manda lo guardado.
                If Not mismoContacto AndAlso _borradorEnRestauracion Is Nothing AndAlso
                    Not String.IsNullOrWhiteSpace(value.iva) AndAlso Estado.IvaCliente IsNot Nothing AndAlso
                    Not String.Equals(Estado.IvaCliente?.Trim(), value.iva.Trim(), StringComparison.OrdinalIgnoreCase) Then
                    Estado.IvaCliente = value.iva.Trim()
                    iva = Estado.IvaCliente
                End If
                Estado.Vendedor = value.vendedor
                Estado.PeriodoFacturacion = value.periodoFacturacion
                Estado.Ruta = value.ruta
                ' Nesto#503: con otro contacto la casilla vuelve a lo que diga su ruta
                If Not mismoContacto AndAlso _borradorEnRestauracion Is Nothing Then
                    _recogeEnTiendaTocado = False
                End If
                NotificarRecogeEnTienda()
                ' Nesto#525: con el mismo contacto se respeta el CCC que haya elegido el usuario en la plantilla.
                If Not mismoContacto Then
                    Estado.Ccc = value.ccc
                End If
                OnPropertyChanged(NameOf(CccSeleccionado)) ' Nesto#486
                Estado.NoComisiona = value.noComisiona
                ' Nesto#493: el pedido ya no cuelga del mantenerJunto de la dirección: de un borrador se restaura lo
                ' guardado; si no, el de la ficha es solo el punto de partida del combo «Facturación».
                If _borradorEnRestauracion IsNot Nothing Then
                    RestaurarModoFacturacion(_borradorEnRestauracion.ModoFacturacion, _borradorEnRestauracion.MantenerJunto)
                ElseIf mismoContacto Then
                    ' Nesto#525: el MantenerJunto es el del modo de facturación que ya tiene el pedido: no se pisa.
                Else
                    Estado.MantenerJunto = value.mantenerJunto
                End If
                Estado.ServirJunto = value.servirJunto
            End If
            OnPropertyChanged(NameOf(ModoServicio)) ' Nesto#476
            OnPropertyChanged(NameOf(ModoFacturacion)) ' Nesto#493
            OnPropertyChanged(NameOf(EsModoFacturacionTodoAhora))
            PedirModoFacturacionConDebounce()
            PedirFechaEntregaAgenciaConDebounce() ' NestoAPI#606: cambian la ruta y los días de servir del contacto
            PedirSugerenciasProductosConDebounce() ' Nesto#537: el contacto va en la petición (si no cambia, no se pregunta)

            ' Nesto#525: con el mismo contacto, la forma y los plazos de pago que haya cambiado el usuario se
            ' respetan; la ficha solo rellena los que estén vacíos.
            If PlazoPagoCliente <> _direccionEntregaSeleccionada?.plazosPago AndAlso
                (Not mismoContacto OrElse String.IsNullOrWhiteSpace(PlazoPagoCliente)) Then
                PlazoPagoCliente = _direccionEntregaSeleccionada?.plazosPago
            End If

            If _direccionEntregaSeleccionada?.codigoPostal <> codigoPostalAnterior Then
                cmdCalcularSePuedeServirPorGlovo.Execute(Nothing)
                CargarInfoPortesConDebounce()
            End If

            If Not mismoContacto OrElse String.IsNullOrWhiteSpace(FormaPagoCliente) Then
                FormaPagoCliente = _direccionEntregaSeleccionada?.formaPago
            End If
            If String.IsNullOrEmpty(ComentarioRuta) AndAlso Not IsNothing(_direccionEntregaSeleccionada) Then
                ComentarioRuta = _direccionEntregaSeleccionada.comentarioRuta
            End If
            ' Nesto#362 (regresión #297): aquí NO se debe mostrar un diálogo
            ' "Comentario de picking personalizado" porque este setter se reasigna
            ' varias veces al añadir líneas en la pantalla de productos y el aviso
            ' saltaba por cada línea, dejando la plantilla inoperativa. La
            ' actualización del comentario por defecto del contacto se hace
            ' silenciosamente; el comentario personalizado del usuario (si lo
            ' tiene) se respeta y no se pisa.
            If value IsNot Nothing AndAlso _borradorEnRestauracion Is Nothing Then
                Dim nuevoComentario = value.comentarioPicking
                Dim respetarComentarioUsuario = Estado.UsuarioHaModificadoComentarioPicking()
                Estado.ActualizarComentarioPickingAlCambiarContacto(nuevoComentario, respetarComentarioUsuario)
                OnPropertyChanged(NameOf(ComentarioPicking))
            End If
            If fechaEntrega < fechaMinimaEntrega Then
                PonerFechaEntregaAutomatica(fechaMinimaEntrega)
            End If
            ' Caso 931892: otra ruta es otra fecha mínima (antes se quedaba la de la dirección o el cliente anterior)
            If value IsNot Nothing Then
                RecalcularFechaMinimaSiCambiaLaRuta()
            End If
            OnPropertyChanged(NameOf(textoFacturacionElectronica))
            'OnPropertyChanged(NameOf(fechaMinimaEntrega))
            ' Se hace así para que coja la fecha de hoy cuando se pueda
            ' Si lo hacemos en otro orden, da error porque ponemos una fecha
            ' menor a la que nos permite el datapicker
            'If fechaMinimaEntrega < fechaEntrega Then
            '    fechaEntrega = fechaMinimaEntrega
            'End If
        End Set
    End Property

    ' Nesto#525: el cliente al que pertenecía la dirección de entrega cuando se fijó (DireccionesEntregaCliente no lo
    ' lleva): el contacto "0" de otro cliente NO es la misma dirección.
    Private _clienteDireccionEntrega As String

    ''' <summary>
    ''' Nesto#525: ¿la dirección nueva es la misma que la actual (mismo cliente y mismo contacto)? Se compara como SQL
    ''' Server: sin el relleno de espacios y sin distinguir mayúsculas. Sin contacto no se puede saber: no es la misma
    ''' (salvo que sea la misma instancia).
    ''' </summary>
    Friend Shared Function EsMismoContacto(clienteAnterior As String, anterior As DireccionesEntregaCliente,
                                           clienteNuevo As String, nueva As DireccionesEntregaCliente) As Boolean
        If anterior Is Nothing OrElse nueva Is Nothing Then
            Return False
        End If
        If Not CampoIgualSql(clienteAnterior, clienteNuevo) Then
            Return False
        End If
        If ReferenceEquals(anterior, nueva) Then
            Return True
        End If
        If String.IsNullOrWhiteSpace(anterior.contacto) OrElse String.IsNullOrWhiteSpace(nueva.contacto) Then
            Return False
        End If
        Return CampoIgualSql(anterior.contacto, nueva.contacto)
    End Function

    Private Shared Function CampoIgualSql(a As String, b As String) As Boolean
        Return String.Equals(If(a, String.Empty).Trim(), If(b, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Nesto#525: el aviso cuando el modo que eligió el usuario se pierde al cambiar de dirección de entrega.</summary>
    Friend Shared Function TextoAvisoModoReiniciadoPorDireccion(modoAnterior As Byte) As String
        Return $"Al cambiar de dirección de entrega, el modo de servicio que habías elegido («{ModosServicio.Nombre(modoAnterior)}») " &
            "se ha vuelto a calcular: revísalo."
    End Function

    Private _direccionGoogleMaps As String
    Public Property DireccionGoogleMaps As String
        Get
            Return _direccionGoogleMaps
        End Get
        Set(value As String)
            Dim unused = SetProperty(_direccionGoogleMaps, value)
        End Set
    End Property

    ''' <summary>
    ''' Si se envía por Glovo (entrega urgente). Delegado a Estado.
    ''' El setter cambia el almacén automáticamente.
    ''' </summary>
    Public Property EnviarPorGlovo As Boolean
        Get
            Return Estado.EnviarPorGlovo
        End Get
        Set(value As Boolean)
            If Estado.EnviarPorGlovo <> value Then
                Estado.EnviarPorGlovo = value
                OnPropertyChanged()
                If Estado.EnviarPorGlovo Then
                    AlmacenAnterior = almacenSeleccionado.Codigo
                    almacenSeleccionado = listaAlmacenes.Single(Function(a) a.Codigo = AlmacenEntregaUrgente)
                Else
                    almacenSeleccionado = listaAlmacenes.Single(Function(a) a.Codigo = AlmacenAnterior)
                End If
            End If
        End Set
    End Property

    Private _esBusquedaConAND As Boolean
    Public Property EsBusquedaConAND As Boolean
        Get
            Return _esBusquedaConAND
        End Get
        Set(value As Boolean)
            If SetProperty(_esBusquedaConAND, value) Then
                configuracion.GuardarParametroSync(
                    Constantes.Empresas.EMPRESA_DEFECTO,
                    Parametros.Claves.UsarBusquedaContextualAND,
                    If(EsBusquedaConAND, "1", "0")
                )
                If value Then
                    EsBusquedaConOR = False
                End If
            End If
        End Set
    End Property

    ' NestoAPI#256 / Nesto#390: preferencia del usuario de ver el stock de los tres almacenes
    ' (más información) o solo el suyo (más rapidez). Se persiste en ParametrosUsuario
    ' (AlmacenesPlantillaVenta) y la API la usa como fuente de verdad; aquí además mandamos la
    ' lista coherente y refrescamos los stocks al cambiarla.
    Private _almacenesStockUsuario As List(Of String)
    Public ReadOnly Property AlmacenesStockUsuario As List(Of String)
        Get
            If _almacenesStockUsuario Is Nothing OrElse Not _almacenesStockUsuario.Any() Then
                Return Constantes.Almacenes.ALMACENES_STOCK.ToList()
            End If
            Return _almacenesStockUsuario
        End Get
    End Property

    Private _verStockTresAlmacenes As Boolean = True
    Public Property VerStockTresAlmacenes As Boolean
        Get
            Return _verStockTresAlmacenes
        End Get
        Set(value As Boolean)
            If SetProperty(_verStockTresAlmacenes, value) Then
                Dim valor As String = If(value,
                    String.Join(",", Constantes.Almacenes.ALMACENES_STOCK),
                    If(almacenSeleccionado?.Codigo, Constantes.Almacenes.ALMACEN_ALGETE))
                _almacenesStockUsuario = ParsearAlmacenes(valor)
                configuracion.GuardarParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenesPlantillaVenta, valor)
                RefrescarStocksTrasCambioDeAlmacenes()
            End If
        End Set
    End Property

    Private Sub CargarPreferenciaAlmacenes()
        Dim valor As String = configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenesPlantillaVenta)
        _almacenesStockUsuario = ParsearAlmacenes(valor)
        _verStockTresAlmacenes = AlmacenesStockUsuario.Count >= Constantes.Almacenes.ALMACENES_STOCK.Count
        OnPropertyChanged(NameOf(VerStockTresAlmacenes))
    End Sub

    Private Shared Function ParsearAlmacenes(valor As String) As List(Of String)
        If String.IsNullOrWhiteSpace(valor) Then
            Return Nothing ' sin parámetro: fallback a los tres (comportamiento de siempre)
        End If
        Return valor.Split(","c).
            Select(Function(a) a.Trim().ToUpper()).
            Where(Function(a) a <> String.Empty).
            Distinct().
            ToList()
    End Function

    ' Al cambiar la preferencia se repiden los stocks de lo ya cargado, actualizando las líneas
    ' EN SITIO (mismo patrón que la carga de borradores) para no romper referencias del pedido.
    Private Async Sub RefrescarStocksTrasCambioDeAlmacenes()
        Try
            If ListaFiltrableProductos?.ListaOriginal Is Nothing OrElse Not ListaFiltrableProductos.ListaOriginal.Any() OrElse almacenSeleccionado Is Nothing Then
                Return
            End If
            Dim lineas = ListaFiltrableProductos.ListaOriginal.Cast(Of LineaPlantillaVenta)().ToList()
            Dim conStocks = Await servicio.PonerStocks(New ObservableCollection(Of LineaPlantillaVenta)(lineas), almacenSeleccionado.Codigo, AlmacenesStockUsuario)
            If conStocks Is Nothing Then
                Return
            End If
            ' Novedad 1215: la misma regla que al cambiar de almacén (el disponible del almacén seleccionado)
            Dim actualizadas = CopiarStocksEnSitio(lineas, conStocks, almacenSeleccionado.Codigo)
            Await CompletarStockDelAlmacenAsync(actualizadas, almacenSeleccionado.Codigo)
        Catch ex As Exception
            ' La preferencia nunca debe tumbar la plantilla: los stocks se refrescarán en la
            ' siguiente carga.
        End Try
    End Sub

    Private _esBusquedaConOR As Boolean
    Public Property EsBusquedaConOR As Boolean
        Get
            Return _esBusquedaConOR
        End Get
        Set(value As Boolean)
            If SetProperty(_esBusquedaConOR, value) Then
                If value Then
                    EsBusquedaConAND = False
                End If
            End If
        End Set
    End Property

    ''' <summary>
    ''' Si se deben añadir portes al pedido. Delegado a Estado.
    ''' False automáticamente para almacenes REI/ALC.
    ''' El grupo Almacén puede verlo y modificarlo; para el resto está oculto (siempre True).
    ''' </summary>
    Public Property AnadirPortes As Boolean
        Get
            Return Estado.AnadirPortes
        End Get
        Set(value As Boolean)
            If Estado.AnadirPortes <> value Then
                Estado.AnadirPortes = value
                OnPropertyChanged()
                CargarInfoPortesConDebounce()
            End If
        End Set
    End Property

    ''' <summary>
    ''' Visible solo para el grupo de seguridad Almacén.
    ''' </summary>
    Private _visibilidadAnadirPortes As Boolean
    Public ReadOnly Property VisibilidadAnadirPortes As Boolean
        Get
            Return _visibilidadAnadirPortes
        End Get
    End Property

    ''' <summary>
    ''' Establece el valor por defecto de AnadirPortes según almacén y forma de venta.
    ''' </summary>
    Private Sub ActualizarAnadirPortesPorDefecto()
        Dim codigo = If(almacenSeleccionado?.Codigo, "")
        If codigo = Constantes.Almacenes.ALMACEN_REINA OrElse
           codigo = Constantes.Almacenes.ALMACEN_ALCOBENDAS Then
            AnadirPortes = False
        ElseIf _visibilidadAnadirPortes AndAlso
               codigo = Constantes.Almacenes.ALMACEN_ALGETE AndAlso
               formaVentaOtrasSeleccionada IsNot Nothing AndAlso
               formaVentaOtrasSeleccionada.numero = "TIE" Then
            AnadirPortes = False
        Else
            AnadirPortes = True
        End If
    End Sub

    ''' <summary>
    ''' Si es un presupuesto en lugar de un pedido. Delegado a Estado.
    ''' </summary>
    Public Property EsPresupuesto As Boolean
        Get
            Return Estado.EsPresupuesto
        End Get
        Set(value As Boolean)
            If Estado.EsPresupuesto <> value Then
                Estado.EsPresupuesto = value
                OnPropertyChanged()
                OnPropertyChanged(NameOf(SePuedeFinalizar))
                AlCambiarPresupuestoParaAmpliar() ' Sugerencia 1693
            End If
        End Set
    End Property
    Public ReadOnly Property EsTarjetaPrepago As Boolean
        Get
            Return Not IsNothing(FormaPagoSeleccionada) AndAlso Not IsNothing(plazoPagoSeleccionado) AndAlso
                FormaPagoSeleccionada.formaPago = Constantes.FormasPago.TARJETA AndAlso
                plazoPagoSeleccionado.plazoPago = Constantes.PlazosPago.PREPAGO
        End Get
    End Property

#Region "Datos de transferencia al terminar (sugerencia 864)"
    ''' <summary>
    ''' Sugerencia 864 (Paloma): el pedido se paga por transferencia (TRN con plazos PRE o CONTADO), así que al terminar se
    ''' ofrecen los datos para que el cliente la haga (los mismos que «Copiar datos transferencia» del pedido, sugerencia 396).
    ''' </summary>
    Public ReadOnly Property EsTransferencia As Boolean
        Get
            Return DatosTransferenciaPedido.EsPrepagoPorTransferencia(FormaPagoSeleccionada?.formaPago, plazoPagoSeleccionado?.plazoPago)
        End Get
    End Property

    Private _copiarDatosTransferencia As Boolean = True
    ''' <summary>Marcada de entrada: al terminar se copian los datos de transferencia al portapapeles y se enseñan.</summary>
    Public Property CopiarDatosTransferencia As Boolean
        Get
            Return _copiarDatosTransferencia AndAlso EsTransferencia
        End Get
        Set(value As Boolean)
            If _copiarDatosTransferencia <> value Then
                _copiarDatosTransferencia = value
                OnPropertyChanged()
            End If
        End Set
    End Property

    Private Sub NotificarCambioTransferencia()
        OnPropertyChanged(NameOf(EsTransferencia))
        OnPropertyChanged(NameOf(CopiarDatosTransferencia))
    End Sub

    ''' <summary>Dónde se copian los datos de transferencia. Se cambia en los tests para no tocar el portapapeles de verdad.</summary>
    Public Property PortapapelesTransferencia As IPortapapelesTexto = New PortapapelesTextoWpf()

    ''' <summary>
    ''' Pide a la API los datos de transferencia del pedido recién guardado (GET PedidosVenta/{empresa}/{numero}/DatosTransferencia),
    ''' los copia y los enseña. Nunca lanza: el pedido ya está guardado.
    ''' </summary>
    Friend Async Function CopiarDatosTransferenciaAlTerminarAsync(empresa As String, numPedido As String) As Task(Of String)
        Dim numero As Integer
        If Not Integer.TryParse(numPedido?.Trim(), numero) OrElse numero <= 0 Then
            Return Nothing
        End If
        Try
            Dim datos As DatosTransferenciaPedidoModel = Await servicioPedidosVenta.LeerDatosTransferencia(empresa, numero)
            If datos Is Nothing OrElse String.IsNullOrWhiteSpace(datos.Texto) Then
                dialogService.ShowError($"El pedido {numero} se ha guardado, pero no se han podido leer sus datos de transferencia. Cópielos desde el pedido.")
                Return Nothing
            End If
            PortapapelesTransferencia.CopiarTexto(datos.Texto)
            dialogService.ShowNotification(DatosTransferenciaPedido.TITULO, DatosTransferenciaPedido.MENSAJE_COPIADOS & vbCrLf & vbCrLf & datos.Texto)
            Return datos.Texto
        Catch ex As Exception
            dialogService.ShowError($"El pedido {numero} se ha guardado, pero no se han podido copiar sus datos de transferencia: {ex.Message}")
            Return Nothing
        End Try
    End Function
#End Region

    ''' <summary>
    ''' Nesto#486: con recibo bancario el paso de finalizar enseña el SelectorCCC (cuenta a cargar
    ''' y aviso si el cliente no tiene ninguna válida). Misma regla que el detalle de pedido.
    ''' </summary>
    Public ReadOnly Property EsReciboBancario As Boolean
        Get
            Return ControlesUsuario.ReglaCCCRecibo.EsReciboBancario(FormaPagoSeleccionada?.formaPago)
        End Get
    End Property

    ''' <summary>
    ''' Nesto#486: la cuenta que llevará el pedido (Estado.Ccc). Nace con la de la ficha del
    ''' contacto (direccionEntregaSeleccionada.ccc, la misma que pondría la API) y el usuario la
    ''' puede cambiar en el SelectorCCC. Al crear el pedido solo se manda si la forma de pago
    ''' lleva CCC obligatorio.
    ''' </summary>
    Public Property CccSeleccionado As String
        Get
            Return Estado.Ccc
        End Get
        Set(value As String)
            If Estado.Ccc <> value Then
                Estado.Ccc = value
                OnPropertyChanged()
                PedirModoFacturacionConDebounce() ' NestoAPI#686: con CCC no es contra reembolso
            End If
        End Set
    End Property

    Private _estanGanavisionesMostrados As Boolean
    Public Property EstanGanavisionesMostrados As Boolean
        Get
            Return _estanGanavisionesMostrados
        End Get
        Set(value As Boolean)
            Try
                If value Then
                    MostrarGanavisionesCommand.Execute(Nothing)
                End If
                Dim listaIntermedia As ObservableCollection(Of IFiltrableItem) = ListaFiltrableProductos.Lista
                ListaFiltrableProductos.Lista = New ObservableCollection(Of IFiltrableItem)(ListaProductosGanavisiones)
                ListaProductosGanavisiones = listaIntermedia
                Dim unused = SetProperty(_estanGanavisionesMostrados, value)
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            End Try
        End Set
    End Property

    Private _estaOcupado As Boolean = False
    Public Property estaOcupado As Boolean
        Get
            Return _estaOcupado
        End Get
        Set(ByVal value As Boolean)
            Dim unused = SetProperty(_estaOcupado, value)
        End Set
    End Property

    ''' <summary>
    ''' Fecha de entrega solicitada. Delegado a Estado.
    ''' </summary>
    Public Property fechaEntrega As Date
        Get
            Return Estado.FechaEntrega
        End Get
        Set(ByVal value As Date)
            If value < fechaMinimaEntrega AndAlso fechaMinimaEntrega > Date.MinValue Then
                value = fechaMinimaEntrega
            End If
            ' Caso 931892 (Carlos, 30/11/26): este setter es el de la vista (el DateTimePicker); los cálculos del propio
            ' ViewModel van por PonerFechaEntregaAutomatica. Elegir un día POSTERIOR a la mínima es «a mano» y se respeta;
            ' elegir la mínima es «lo antes posible» y vuelve a seguirla. Solo cuenta el día (Xceed le pone la hora).
            If value.Date <> Estado.FechaEntrega.Date Then
                _fechaEntregaElegidaAMano = value.Date > fechaMinimaEntrega.Date
            End If
            PonerFechaEntregaAutomatica(value)
        End Set
    End Property

    Private Sub PonerFechaEntregaAutomatica(value As Date)
        If value < fechaMinimaEntrega AndAlso fechaMinimaEntrega > Date.MinValue Then
            value = fechaMinimaEntrega
        End If
        If Estado.FechaEntrega <> value Then
            Estado.FechaEntrega = value
            OnPropertyChanged(NameOf(fechaEntrega))
            PedirFechaEntregaAgenciaConDebounce() ' NestoAPI#606: una entrega futura cambia el día
        End If
    End Sub

    ''' <summary>
    ''' Caso 931892: ¿ha elegido el usuario en la vista una fecha de entrega posterior a la mínima? Mientras no, la fecha
    ''' es siempre la mínima que da el servidor para el cliente, la dirección (ruta) y el almacén actuales, también cuando
    ''' la mínima BAJA (antes se quedaba la de una dirección o almacén anterior).
    ''' </summary>
    Friend ReadOnly Property FechaEntregaElegidaAMano As Boolean
        Get
            Return _fechaEntregaElegidaAMano
        End Get
    End Property
    Private _fechaEntregaElegidaAMano As Boolean

    Private _fechaMinimaEntrega As Date
    Public Property fechaMinimaEntrega As Date
        Get
            Return _fechaMinimaEntrega
        End Get
        Set
            If _fechaMinimaEntrega < Value Then
                ' Issue #288: No sobreescribir la fecha del borrador con la fecha mínima
                Dim fechaReferencia = fechaEntrega
                If HayFechaDeBorradorEnRestauracion() Then
                    fechaReferencia = _borradorEnRestauracion.FechaEntrega
                End If
                If fechaReferencia < Value Then
                    PonerFechaEntregaAutomatica(Value)
                    _fechaEntregaElegidaAMano = False ' caso 931892: la que eligió ya no se puede; desde aquí sigue a la mínima
                ElseIf Not _fechaEntregaElegidaAMano AndAlso Not HayFechaDeBorradorEnRestauracion() Then
                    PonerFechaEntregaAutomatica(Value) ' caso 931892: sin elegirla, la fecha ES la mínima
                End If
                ' Sugerencia 832: el mínimo NUNCA sube por encima de la fecha que tiene la vista (el DateTimePicker de Xceed
                ' revienta al tachar el día seleccionado). El borrador vuelve a poner la suya al terminar de restaurarse.
                If Estado.FechaEntrega < Value Then
                    Estado.FechaEntrega = Value
                    OnPropertyChanged(NameOf(fechaEntrega))
                End If
                Dim unused1 = SetProperty(_fechaMinimaEntrega, Value)
            End If

            If _fechaMinimaEntrega > Value Then
                Dim unused = SetProperty(_fechaMinimaEntrega, Value)
                Dim fechaReferencia2 = fechaEntrega
                If HayFechaDeBorradorEnRestauracion() Then
                    fechaReferencia2 = _borradorEnRestauracion.FechaEntrega
                End If
                If fechaReferencia2 < Value Then
                    PonerFechaEntregaAutomatica(Value)
                ElseIf Not _fechaEntregaElegidaAMano AndAlso Not HayFechaDeBorradorEnRestauracion() AndAlso Value > Date.MinValue Then
                    ' Caso 931892: la mínima BAJA (otra dirección, otro almacén, Glovo...) y nadie ha elegido la fecha: baja con
                    ' ella. Antes se quedaba la de antes y el pedido salía más tarde de lo que se podía servir.
                    PonerFechaEntregaAutomatica(Value)
                End If
            End If
        End Set
    End Property

    Private Function HayFechaDeBorradorEnRestauracion() As Boolean
        Return _borradorEnRestauracion IsNot Nothing AndAlso _borradorEnRestauracion.FechaEntrega > Date.MinValue
    End Function

    ' Caso 931892: la ruta y el almacén con los que se pidió la última fecha mínima (Nothing = aún no se ha pedido).
    Private _claveFechaMinimaPedida As String

    ''' <summary>
    ''' Caso 931892: vuelve a pedir la fecha mínima al servidor para el cliente, la dirección (ruta) y el almacén ACTUALES y
    ''' la aplica (el setter de <see cref="fechaMinimaEntrega"/> mueve la fecha si nadie la ha elegido). Si la API falla, no
    ''' se toca nada (antes se ponía 01/01/0001). Devuelve la tarea para los tests.
    ''' </summary>
    Friend Function RecalcularFechaMinimaEntregaAsync() As Task
        _claveFechaMinimaPedida = ClaveFechaMinima()
        _peticionesFechaMinima += 1
        Return PedirYAplicarFechaMinimaAsync(_peticionesFechaMinima)
    End Function

    ' Caso 931892: cada petición lleva su número; la que llega cuando ya se ha pedido otra (otra dirección, otro almacén)
    ' se descarta, para que una respuesta lenta de una selección anterior no pise la de la actual.
    Private _peticionesFechaMinima As Integer

    Private Async Function PedirYAplicarFechaMinimaAsync(peticion As Integer) As Task
        Dim fechaMinima As Date = Await ObtenerFechaMinimaEntregaAsync()
        If peticion <> _peticionesFechaMinima Then
            Return
        End If
        If fechaMinima > Date.MinValue Then
            fechaMinimaEntrega = fechaMinima
        End If
    End Function

    ''' <summary>Caso 931892: si la ruta de la dirección o el almacén han cambiado desde la última petición, se vuelve a pedir.</summary>
    Private Sub RecalcularFechaMinimaSiCambiaLaRuta()
        If _claveFechaMinimaPedida IsNot Nothing AndAlso _claveFechaMinimaPedida = ClaveFechaMinima() Then
            Return
        End If
        Dim unused = RecalcularFechaMinimaEntregaAsync()
    End Sub

    Private Function ClaveFechaMinima() As String
        Return $"{clienteSeleccionado?.cliente?.Trim()}|{RutaParaFechaMinima()?.Trim()}|{almacenSeleccionado?.Codigo?.Trim()}"
    End Function

    ''' <summary>
    ''' Caso 931892 (Carlos 30/11/26: «pudiendo servir antes, es tontería servir después»): con «Recoge en tienda», la ruta de
    ''' recogida del almacén (ALG → AM, ALC → ALC, REI → REI, como la pone la API al grabar); si no, la de la dirección de
    ''' entrega. En Algete, AM da hoy y la ruta de la dirección (p. ej. «00») daba el día siguiente después del corte.
    ''' </summary>
    Friend Function RutaParaFechaMinima() As String
        If RecogeEnTienda Then
            Dim rutaRecogida As String = RecogeEnTiendaReglas.RutaDeRecogida(almacenSeleccionado?.Codigo)
            If rutaRecogida IsNot Nothing Then
                Return rutaRecogida
            End If
        End If
        Return direccionEntregaSeleccionada?.ruta
    End Function

#Region "Caso 931892: al modificar un pedido, avisar si podría salir antes"
    ' Lo que se sabe del pedido cargado con «Modificar con la plantilla» (lo pone CargarPedidoParaModificarAsync). El aviso
    ' solo vale para ESE pedido y mientras su fecha siga siendo la que traía: adelantarla o cambiarla lo quita.
    Private _avisoFechaNumeroPedido As Integer?
    Private _avisoFechaPedido As Date
    Private _avisoFechaEsPresupuesto As Boolean
    Private _avisoFechaCliente As String
    Private _avisoFechaHayPicking As Boolean

    Friend Sub PrepararAvisoAdelantarFecha(pedido As PedidoParaPlantillaModel)
        If pedido Is Nothing OrElse pedido.NumeroPedido = 0 OrElse Not pedido.FechaEntrega.HasValue Then
            _avisoFechaNumeroPedido = Nothing
        Else
            _avisoFechaNumeroPedido = pedido.NumeroPedido
            _avisoFechaPedido = pedido.FechaEntrega.Value
            _avisoFechaEsPresupuesto = pedido.EsPresupuesto
            _avisoFechaCliente = pedido.Cliente
            _avisoFechaHayPicking = FechaEntregaLineasConPicking.HayLineasConPicking(pedido)
        End If
        NotificarAvisoAdelantarFecha()
    End Sub

    ''' <summary>
    ''' Caso 931892: el pedido que se modifica tiene una fecha de entrega posterior a la mínima que hoy da el servidor. Aviso que
    ''' no bloquea nada, con un botón para adelantar (<see cref="AvisoAdelantarFechaPedido"/>).
    ''' </summary>
    Public ReadOnly Property HayAvisoAdelantarFecha As Boolean
        Get
            Return _avisoFechaNumeroPedido.HasValue AndAlso Nullable.Equals(NumeroPedidoEnEdicion, _avisoFechaNumeroPedido) AndAlso
                fechaEntrega.Date = _avisoFechaPedido.Date AndAlso
                AvisoAdelantarFechaPedido.HayQueAvisar(_avisoFechaPedido, fechaMinimaEntrega, _avisoFechaEsPresupuesto, _avisoFechaCliente, _avisoFechaHayPicking)
        End Get
    End Property

    Public ReadOnly Property TextoAvisoAdelantarFecha As String
        Get
            Return If(HayAvisoAdelantarFecha, AvisoAdelantarFechaPedido.Texto(_avisoFechaPedido, fechaMinimaEntrega), String.Empty)
        End Get
    End Property

    Public ReadOnly Property TextoBotonAdelantarFecha As String
        Get
            Return If(HayAvisoAdelantarFecha, AvisoAdelantarFechaPedido.TextoBoton(fechaMinimaEntrega), String.Empty)
        End Get
    End Property

    Private _adelantarFechaEntregaCommand As RelayCommand
    Public ReadOnly Property AdelantarFechaEntregaCommand As RelayCommand
        Get
            If _adelantarFechaEntregaCommand Is Nothing Then
                _adelantarFechaEntregaCommand = New RelayCommand(AddressOf AdelantarFechaEntrega, Function() HayAvisoAdelantarFecha)
            End If
            Return _adelantarFechaEntregaCommand
        End Get
    End Property

    ''' <summary>
    ''' Pone la fecha de la plantilla en la mínima (y la del pedido en restauración, que es la que manda mientras se modifica);
    ''' al guardar la llevan las líneas sin picking, como cualquier fecha de la plantilla.
    ''' </summary>
    Friend Sub AdelantarFechaEntrega()
        If Not HayAvisoAdelantarFecha Then
            Return
        End If
        Dim nueva As Date = fechaMinimaEntrega
        If _borradorEnRestauracion IsNot Nothing Then
            _borradorEnRestauracion.FechaEntrega = nueva
        End If
        _fechaEntregaElegidaAMano = False
        PonerFechaEntregaAutomatica(nueva)
        NotificarAvisoAdelantarFecha()
    End Sub

    Private Sub NotificarAvisoAdelantarFecha()
        OnPropertyChanged(NameOf(HayAvisoAdelantarFecha))
        OnPropertyChanged(NameOf(TextoAvisoAdelantarFecha))
        OnPropertyChanged(NameOf(TextoBotonAdelantarFecha))
        _adelantarFechaEntregaCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Sub AlCambiarFechaParaAvisoAdelantar(sender As Object, e As PropertyChangedEventArgs)
        If e.PropertyName = NameOf(fechaEntrega) OrElse e.PropertyName = NameOf(fechaMinimaEntrega) Then
            NotificarAvisoAdelantarFecha()
        End If
    End Sub
#End Region

    Public Async Function ObtenerFechaMinimaEntregaAsync() As Task(Of Date)
        Try
            Return If(clienteSeleccionado?.cliente = Constantes.Clientes.Especiales.EL_EDEN,
                Await Task.FromResult(Date.Today),
                Await servicio.CalcularFechaEntrega(Date.Now, RutaParaFechaMinima(), almacenSeleccionado?.Codigo))
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
            Return Nothing
        End Try
    End Function

    Private _filtroCliente As String
    Public Property filtroCliente As String
        Get
            Return _filtroCliente
        End Get
        Set(ByVal value As String)
            Dim unused = SetProperty(_filtroCliente, value.ToLower)
            If Not IsNothing(listaClientes) Then
                listaClientes = New ObservableCollection(Of ClienteJson)(From l In listaClientesOriginal Where
                    ((l.nombre IsNot Nothing) AndAlso l.nombre.ToLower.Contains(filtroCliente)) OrElse
                    ((l.direccion IsNot Nothing) AndAlso l.direccion.ToLower.Contains(filtroCliente)) OrElse
                    ((l.telefono IsNot Nothing) AndAlso l.telefono.Contains(filtroCliente)) OrElse
                    ((l.poblacion IsNot Nothing) AndAlso l.poblacion.ToLower.Contains(filtroCliente))
                )
            End If
        End Set
    End Property


    Private _formaPagoCliente As String
    Public Property FormaPagoCliente As String
        Get
            Return _formaPagoCliente
        End Get
        Set(value As String)
            Dim unused = SetProperty(_formaPagoCliente, value)
            cmdCrearPedido.NotifyCanExecuteChanged()
        End Set
    End Property

    ''' <summary>
    ''' Forma de pago seleccionada. Sincroniza código con Estado.FormaPago.
    ''' </summary>
    Private _formaPagoSeleccionada As FormaPago
    Public Property FormaPagoSeleccionada() As FormaPago
        Get
            Return _formaPagoSeleccionada
        End Get
        Set(ByVal value As FormaPago)
            If IsNothing(_formaPagoSeleccionada) AndAlso IsNothing(value) Then
                Return
            End If
            Dim unused = SetProperty(_formaPagoSeleccionada, value)
            ' Sincronizar código con Estado
            Estado.FormaPago = If(value IsNot Nothing, value.formaPago, Nothing)
            cmdCrearPedido.NotifyCanExecuteChanged()
            OnPropertyChanged(NameOf(SePuedeFinalizar))
            OnPropertyChanged(NameOf(EsTarjetaPrepago))
            NotificarCambioTransferencia() ' Sugerencia 864
            OnPropertyChanged(NameOf(EsReciboBancario)) ' Nesto#486
            OnPropertyChanged(NameOf(MandarCobroTarjeta))
            OnPropertyChanged(NameOf(TieneSaldoAFavor))
            ' Issue #159: al cambiar forma de pago puede activar/desactivar EsContraReembolso,
            ' lo que cambia el importe de comisión y la visibilidad de la casilla.
            CargarInfoPortesConDebounce()
            PedirModoFacturacionConDebounce() ' NestoAPI#686: al contado contra reembolso no hay «al completar»
        End Set
    End Property

    Private ReadOnly _formaVentaDirecta As Boolean
    Public Property formaVentaDirecta() As Boolean
        Get
            Return formaVentaSeleccionada.Equals(1)
        End Get
        Set(ByVal value As Boolean)
            formaVentaSeleccionada = 1
        End Set
    End Property

    Private ReadOnly _formaVentaOtras As Boolean
    Public Property formaVentaOtras() As Boolean
        Get
            Return formaVentaSeleccionada.Equals(3)
        End Get
        Set(ByVal value As Boolean)
            formaVentaSeleccionada = 3
        End Set
    End Property

    Private ReadOnly _formaVentaTelefono As Boolean
    Public Property formaVentaTelefono() As Boolean
        Get
            Return formaVentaSeleccionada.Equals(2)
        End Get
        Set(ByVal value As Boolean)
            formaVentaSeleccionada = 2
        End Set
    End Property

    ''' <summary>
    ''' Forma de venta seleccionada (1=Directa, 2=Teléfono, 3+=Otras). Delegado a Estado.
    ''' </summary>
    Public Property formaVentaSeleccionada() As Integer
        Get
            Return Estado.FormaVenta
        End Get
        Set(ByVal value As Integer)
            If Estado.FormaVenta <> value Then
                Estado.FormaVenta = value
                OnPropertyChanged()
                OnPropertyChanged(NameOf(formaVentaDirecta))
                OnPropertyChanged(NameOf(formaVentaTelefono))
                OnPropertyChanged(NameOf(formaVentaOtras))
            End If
        End Set
    End Property

    ''' <summary>
    ''' Forma de venta "Otras" seleccionada. Sincroniza código con Estado.FormaVentaOtrasCodigo.
    ''' </summary>
    Private _formaVentaOtrasSeleccionada As FormaVentaDTO
    Public Property formaVentaOtrasSeleccionada As FormaVentaDTO
        Get
            Return _formaVentaOtrasSeleccionada
        End Get
        Set(ByVal value As FormaVentaDTO)
            Dim unused = SetProperty(_formaVentaOtrasSeleccionada, value)
            ' Sincronizar código con Estado
            Estado.FormaVentaOtrasCodigo = If(value IsNot Nothing, value.numero, Nothing)
            OnPropertyChanged(NameOf(listaFormasVenta))
            ActualizarAnadirPortesPorDefecto()
        End Set
    End Property

    Public ReadOnly Property hayProductosEnElPedido As Boolean
        Get
            Return Not IsNothing(listaProductosPedido) AndAlso listaProductosPedido.Count > 0
        End Get
    End Property

#Region "Nesto#543: cursos y eventos"
    ''' <summary>
    ''' Nesto#543 / NestoAPI#691: las líneas del pedido que no son cursos. Los cursos van en un pedido aparte (serie
    ''' CV), así que su importe no suma para nada del pedido de productos: portes (base y umbral), Ganavisiones,
    ''' regalos por importe, ofertas y mínimos, cupones. Todo lo que se calcula sobre el importe parte de aquí.
    ''' </summary>
    Friend ReadOnly Property LineasPedidoSinCursos As List(Of LineaPlantillaVenta)
        Get
            Dim lista = listaProductosPedido
            If lista Is Nothing Then
                Return New List(Of LineaPlantillaVenta)
            End If
            ' Carlos 20/11/26: la formación sin evento (EsFormacion) tampoco suma: va en su propio pedido CV, como los cursos.
            Return lista.Where(Function(l) Not l.EsCurso AndAlso Not l.EsFormacion).ToList()
        End Get
    End Property

    Friend ReadOnly Property LineasCursoEnElPedido As List(Of LineaPlantillaVenta)
        Get
            Dim lista = listaProductosPedido
            If lista Is Nothing Then
                Return New List(Of LineaPlantillaVenta)
            End If
            Return lista.Where(Function(l) l.EsCurso).ToList()
        End Get
    End Property

    ''' <summary>Nesto#543: hay líneas que no son cursos (sin ellas no hay portes ni comisión de reembolso).</summary>
    Public ReadOnly Property HayProductosQueNoSonCurso As Boolean
        Get
            Return LineasPedidoSinCursos.Count > 0
        End Get
    End Property

    Public ReadOnly Property HayCursosEnElPedido As Boolean
        Get
            Return LineasCursoEnElPedido.Count > 0
        End Get
    End Property

    ''' <summary>Nesto#543: lo que suman los cursos (van en otro pedido; se enseña aparte).</summary>
    Public ReadOnly Property BaseImponibleCursos As Decimal
        Get
            Return LineasCursoEnElPedido.Sum(Function(l) l.baseImponible)
        End Get
    End Property

    Public ReadOnly Property TextoCursos As String
        Get
            If Not HayCursosEnElPedido Then
                Return String.Empty
            End If
            Return String.Format(Globalization.CultureInfo.GetCultureInfo("es-ES"),
                "Cursos: {0:C2} de base imponible, en un pedido aparte con prepago (no suman al pedido de productos).", BaseImponibleCursos)
        End Get
    End Property

    ''' <summary>
    ''' Incidencia 1398 (Pilar, 20/11/26): las líneas de formación sin evento (EsFormacion). Se meten como una línea normal; al guardar
    ''' la API las separa en un pedido aparte de la serie CV. Como los cursos, NO suman para nada del pedido de productos (portes,
    ''' Ganavisiones, regalos por importe, cupones, mínimos): ver LineasPedidoSinCursos (Carlos 20/11/26).
    ''' </summary>
    Friend ReadOnly Property LineasFormacionEnElPedido As List(Of LineaPlantillaVenta)
        Get
            Dim lista = listaProductosPedido
            If lista Is Nothing Then
                Return New List(Of LineaPlantillaVenta)
            End If
            Return lista.Where(Function(l) l.EsFormacion AndAlso Not l.EsCurso AndAlso l.cantidad + l.cantidadOferta > 0).ToList()
        End Get
    End Property

    ''' <summary>Incidencia 1398: en la plantilla hay a la vez productos (ni curso ni formación) y formación.</summary>
    Public ReadOnly Property HayProductosYFormacion As Boolean
        Get
            Dim lista = listaProductosPedido
            If lista Is Nothing OrElse LineasFormacionEnElPedido.Count = 0 Then
                Return False
            End If
            Return lista.Any(Function(l) Not l.EsFormacion AndAlso Not l.EsCurso AndAlso l.cantidad + l.cantidadOferta > 0)
        End Get
    End Property

    Public Const TITULO_FORMACION As String = "Formación"
    Public Const MENSAJE_FORMACION_APARTE As String = "La formación irá en un pedido aparte (serie CV)."

    Public Const TITULO_CURSO As String = "Curso"
    Public Const MENSAJE_PREPAGO_FORZADO As String = "Los cursos se pagan por adelantado: se ha puesto el plazo de pago «Prepago». Compruebe la forma de pago, por favor."
    Public Const MENSAJE_PREPAGO_OBLIGATORIO As String = "El pedido lleva un curso y los cursos se pagan por adelantado. Elija el plazo de pago «Prepago» antes de guardar, por favor."
    Public Const MENSAJE_CURSO_EN_AMPLIACION As String = "Los cursos van en un pedido aparte y no se pueden añadir a un pedido que ya existe. Cree un pedido nuevo (sin ampliar el pendiente), por favor."
    Public Const TITULO_CORREO_CURSOS As String = "Correo de los cursos"

    ''' <summary>
    ''' Sugerencia 899 (Carlos, 30/10/26): la pregunta de si se le manda al cliente el correo de sus cursos, según la forma de pago
    ''' del pedido: con transferencia, los datos para transferir; en efectivo, que los paga en la tienda; si no, el enlace de tarjeta.
    ''' </summary>
    Public Shared Function PreguntaCorreoCursos(formaPago As String) As String
        Select Case formaPago?.Trim().ToUpperInvariant()
            Case Constantes.FormasPago.TRANSFERENCIA
                Return "¿Le mandamos al cliente un correo con sus cursos y los datos para pagarlos por transferencia (cuenta, concepto e importe)?"
            Case Constantes.FormasPago.EFECTIVO
                Return "¿Le mandamos al cliente un correo con sus cursos, diciéndole que los paga en la tienda?"
            Case Else
                Return "¿Le mandamos al cliente un correo con sus cursos y el enlace para pagarlos con tarjeta?"
        End Select
    End Function

    ''' <summary>
    ''' Sugerencia 899: al grabar un pedido nuevo con cursos se pregunta si se manda el correo al cliente. Nothing si no hay
    ''' cursos (la API hace lo de siempre); True o False con la respuesta.
    ''' </summary>
    Friend Function PreguntarCorreoCursos() As Boolean?
        If LineasCursoEnElPedido.Count = 0 OrElse NumeroPedidoEnEdicion.HasValue OrElse PedidoPendienteSeleccionado <> 0 Then
            Return Nothing
        End If
        Return dialogService.ShowConfirmationAnswer(TITULO_CORREO_CURSOS, PreguntaCorreoCursos(FormaPagoSeleccionada?.formaPago))
    End Function

    ''' <summary>Nesto#543: quita del pedido las líneas de curso (para todo lo que se pregunta sobre el de productos).</summary>
    Friend Sub QuitarLineasCurso(pedido As PedidoVentaDTO)
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing Then
            Return
        End If
        Dim cursos As New HashSet(Of String)(LineasCursoEnElPedido.
            Where(Function(l) Not String.IsNullOrWhiteSpace(l.producto)).
            Select(Function(l) l.producto.Trim()), StringComparer.OrdinalIgnoreCase)
        For Each linea In pedido.Lineas.ToList()
            If linea.EventoId.HasValue OrElse (linea.Producto IsNot Nothing AndAlso cursos.Contains(linea.Producto.Trim())) Then
                pedido.Lineas.Remove(linea)
            End If
        Next
    End Sub

    Private ReadOnly _cursosEligiendoEvento As New HashSet(Of LineaPlantillaVenta)

    Private Async Sub ElegirEventoCursoSinEsperar(linea As LineaPlantillaVenta)
        Try
            Await ElegirEventoCursoAsync(linea)
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#543: al meter un curso se pide el evento (si hay varios) y la modalidad. Sin eventos con plazas, o si se
    ''' cancela, la línea no se añade (cantidad a cero). Con evento y modalidad, el precio de la línea es el importe de
    ''' la modalidad, sin descuentos ni oferta, y el pedido pasa a prepago. True si la línea queda en el pedido.
    ''' </summary>
    Friend Async Function ElegirEventoCursoAsync(linea As LineaPlantillaVenta) As Task(Of Boolean)
        If linea Is Nothing OrElse Not linea.EsCurso Then
            Return True
        End If
        If linea.cantidad + linea.cantidadOferta <= 0 Then
            LimpiarEventoCurso(linea) ' al quitarlo, si se vuelve a meter se pregunta otra vez
            Return False
        End If
        If linea.TieneEventoElegido Then
            Return True
        End If
        If Not _cursosEligiendoEvento.Add(linea) Then
            Return False ' ya se está preguntando por esta línea
        End If
        Try
            Dim producto As String = linea.producto?.Trim()
            Dim empresa As String = If(clienteSeleccionado?.empresa, Constantes.Empresas.EMPRESA_DEFECTO)
            Dim eventos As List(Of EventoCursoDTO) = Await servicio.CargarEventosProducto(empresa, producto)
            If eventos Is Nothing Then
                QuitarLineaCurso(linea)
                dialogService.ShowError($"No se han podido consultar los eventos del curso {producto}. Inténtelo de nuevo, por favor.")
                Return False
            End If
            Dim conPlazas = eventos.Where(Function(e) e IsNot Nothing AndAlso e.PlazasLibres > 0 AndAlso
                                              e.Modalidades IsNot Nothing AndAlso e.Modalidades.Any()).
                                    OrderBy(Function(e) e.Fecha).ToList()
            If conPlazas.Count = 0 Then
                QuitarLineaCurso(linea)
                dialogService.ShowError($"El curso {producto} no tiene ningún evento con plazas libres, así que no se ha añadido al pedido.")
                Return False
            End If

            Dim parametros As New ParametrosDialogo From {
                {ElegirEventoCursoDialogViewModel.PARAMETRO_PRODUCTO, $"{producto} {linea.texto?.Trim()}".Trim()},
                {ElegirEventoCursoDialogViewModel.PARAMETRO_EVENTOS, conPlazas}
            }
            Dim resultado As ResultadoDialogo = Await dialogService.ShowDialogAsync(ElegirEventoCursoDialogViewModel.NOMBRE, parametros)
            Dim evento As EventoCursoDTO = Nothing
            Dim modalidad As ModalidadEventoDTO = Nothing
            If resultado Is Nothing OrElse resultado.Result <> ResultadoBoton.OK OrElse
                Not resultado.Parameters.TryGetValue(ElegirEventoCursoDialogViewModel.PARAMETRO_EVENTO, evento) OrElse
                Not resultado.Parameters.TryGetValue(ElegirEventoCursoDialogViewModel.PARAMETRO_MODALIDAD, modalidad) OrElse
                evento Is Nothing OrElse modalidad Is Nothing OrElse String.IsNullOrWhiteSpace(modalidad.Modalidad) Then
                ' Sin evento y modalidad elegidos no hay curso que vender
                QuitarLineaCurso(linea)
                Return False
            End If

            AplicarEventoALinea(linea, evento, modalidad)
            ForzarPrepagoPorCurso()
            ActualizarTotales()
            OnPropertyChanged(NameOf(hayProductosEnElPedido))
            OnPropertyChanged(NameOf(NoHayProductosEnElPedido))
            Return True
        Finally
            _cursosEligiendoEvento.Remove(linea)
        End Try
    End Function

    ''' <summary>Nesto#543: precio = importe de la modalidad, sin descuentos ni oferta; se ve el evento en la línea.</summary>
    Friend Shared Sub AplicarEventoALinea(linea As LineaPlantillaVenta, evento As EventoCursoDTO, modalidad As ModalidadEventoDTO)
        linea.EventoId = evento.Id
        linea.ModalidadEvento = modalidad.Modalidad.Trim()
        linea.TextoEvento = $"{evento.TextoEvento} · {modalidad.Nombre?.Trim()}"
        linea.aplicarDescuentoFicha = False
        linea.aplicarDescuento = False
        linea.descuentoProducto = 0
        linea.descuento = 0
        linea.cantidadOferta = 0
        linea.personalizarOferta = False
        linea.precio = modalidad.Importe
    End Sub

    Private Shared Sub LimpiarEventoCurso(linea As LineaPlantillaVenta)
        linea.EventoId = Nothing
        linea.ModalidadEvento = Nothing
        linea.TextoEvento = Nothing
    End Sub

    Private Sub QuitarLineaCurso(linea As LineaPlantillaVenta)
        LimpiarEventoCurso(linea)
        linea.cantidad = 0
        linea.cantidadOferta = 0
        ActualizarTotales()
        OnPropertyChanged(NameOf(hayProductosEnElPedido))
        OnPropertyChanged(NameOf(NoHayProductosEnElPedido))
    End Sub

    ''' <summary>
    ''' Nesto#543: con un curso el pedido va con prepago. El plazo «Prepago» (PRE) se pide al selector de plazos por
    ''' su código (PlazoPagoCliente, enlazado en las dos direcciones): si el cliente lo tiene, queda elegido. Si no
    ''' quedara, el guardado lo bloquea (ErrorCursosAlGuardar).
    ''' </summary>
    Friend Sub ForzarPrepagoPorCurso()
        If plazoPagoSeleccionado?.plazoPago?.Trim() = Constantes.PlazosPago.PREPAGO Then
            Return
        End If
        PlazoPagoCliente = Constantes.PlazosPago.PREPAGO
        dialogService.ShowNotification(TITULO_CURSO, MENSAJE_PREPAGO_FORZADO)
    End Sub

    ''' <summary>
    ''' Nesto#543: lo que impide guardar un pedido con cursos (Nothing si no hay nada): curso sin evento o modalidad,
    ''' ampliación de un pedido existente (los cursos van en un pedido aparte) o plazo de pago que no es prepago.
    ''' </summary>
    Friend Function ErrorCursosAlGuardar() As String
        Dim cursos = LineasCursoEnElPedido
        If cursos.Count = 0 Then
            Return Nothing
        End If
        Dim sinEvento = cursos.FirstOrDefault(Function(l) Not l.TieneEventoElegido)
        If sinEvento IsNot Nothing Then
            Return $"Falta elegir el evento y la modalidad del curso {sinEvento.producto?.Trim()}. Quítelo y vuelva a añadirlo, por favor."
        End If
        If Not NumeroPedidoEnEdicion.HasValue AndAlso PedidoPendienteSeleccionado <> 0 Then
            Return MENSAJE_CURSO_EN_AMPLIACION
        End If
        If plazoPagoSeleccionado?.plazoPago?.Trim() <> Constantes.PlazosPago.PREPAGO Then
            Return MENSAJE_PREPAGO_OBLIGATORIO
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' Nesto#543: el aviso cuando la API ha separado los cursos en otro pedido. Nothing si no hay pedidos adicionales.
    ''' «Se han creado dos pedidos: N (productos) y M (curso). Los cursos se facturan aparte.»
    ''' </summary>
    Public Shared Function MensajePedidosAdicionales(numero As String, adicionales As IEnumerable(Of PedidoAdicionalDTO)) As String
        Dim lista = If(adicionales, Enumerable.Empty(Of PedidoAdicionalDTO)()).Where(Function(a) a IsNot Nothing AndAlso a.Numero > 0).ToList()
        If lista.Count = 0 Then
            Return Nothing
        End If
        Dim cuantos As String = If(lista.Count = 1, "dos", (lista.Count + 1).ToString())
        Dim partes As New List(Of String) From {$"{numero?.Trim()} (productos)"}
        ' Incidencia 1398: la API dice en Motivo si el pedido aparte es de «Cursos» o de «Formación»
        partes.AddRange(lista.Select(Function(a) $"{a.Numero} ({If(EsPedidoDeFormacion(a), "formación", "curso")})"))
        Dim enumeracion As String = String.Join(", ", partes.Take(partes.Count - 1)) & " y " & partes.Last()
        Dim hayFormacion As Boolean = lista.Any(Function(a) EsPedidoDeFormacion(a))
        Dim hayCursos As Boolean = lista.Any(Function(a) Not EsPedidoDeFormacion(a))
        Dim cierre As String = If(hayFormacion AndAlso hayCursos, "Los cursos y la formación se facturan aparte.",
                                  If(hayFormacion, "La formación se factura aparte.", "Los cursos se facturan aparte."))
        Return $"Se han creado {cuantos} pedidos: {enumeracion}. {cierre}"
    End Function

    ''' <summary>Incidencia 1398: el pedido adicional es el de la formación (Motivo «Formación», sin mirar tildes ni mayúsculas).</summary>
    Friend Shared Function EsPedidoDeFormacion(adicional As PedidoAdicionalDTO) As Boolean
        Dim motivo As String = adicional?.Motivo?.Trim()
        Return Not String.IsNullOrEmpty(motivo) AndAlso
            String.Compare(motivo, TITULO_FORMACION, Globalization.CultureInfo.InvariantCulture,
                           Globalization.CompareOptions.IgnoreCase Or Globalization.CompareOptions.IgnoreNonSpace) = 0
    End Function

    ''' <summary>Nesto#543: avisa de los pedidos adicionales (si los hay). True si ha avisado.</summary>
    Friend Function AvisarPedidosAdicionales(respuesta As RespuestaCrearPedidoPlantilla) As Boolean
        Dim mensaje As String = MensajePedidosAdicionales(respuesta?.Numero, respuesta?.PedidosAdicionales)
        If mensaje Is Nothing Then
            Return False
        End If
        dialogService.ShowNotification("Pedidos creados", mensaje)
        Return True
    End Function
#End Region


    Public ReadOnly Property hayUnClienteSeleccionado As Boolean
        Get
            Return Not IsNothing(clienteSeleccionado)
        End Get
    End Property

    Private _listaAlmacenes As ObservableCollection(Of Sede)
    Public Property listaAlmacenes As ObservableCollection(Of Sede)
        Get
            Return _listaAlmacenes
        End Get
        Set(value As ObservableCollection(Of Sede))
            Dim unused = SetProperty(_listaAlmacenes, value)
        End Set
    End Property

    Private _listaClientes As ObservableCollection(Of ClienteJson)
    Public Property listaClientes As ObservableCollection(Of ClienteJson)
        Get
            Return _listaClientes
        End Get
        Set(ByVal value As ObservableCollection(Of ClienteJson))
            Dim unused = SetProperty(_listaClientes, value)
            cmdCargarClientesVendedor.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _listaClientesOriginal As ObservableCollection(Of ClienteJson)
    Public Property listaClientesOriginal As ObservableCollection(Of ClienteJson)
        Get
            Return _listaClientesOriginal
        End Get
        Set(ByVal value As ObservableCollection(Of ClienteJson))
            Dim unused = SetProperty(_listaClientesOriginal, value)
            listaClientes = listaClientesOriginal
        End Set
    End Property

    Private _listaFormasPago As ObservableCollection(Of FormaPagoDTO)
    Public Property listaFormasPago() As ObservableCollection(Of FormaPagoDTO)
        Get
            Return _listaFormasPago
        End Get
        Set(ByVal value As ObservableCollection(Of FormaPagoDTO))
            Dim unused = SetProperty(_listaFormasPago, value)
        End Set
    End Property
    Private _listaFormasVenta As ObservableCollection(Of FormaVentaDTO)
    Public Property listaFormasVenta() As ObservableCollection(Of FormaVentaDTO)
        Get
            Return _listaFormasVenta
        End Get
        Set(ByVal value As ObservableCollection(Of FormaVentaDTO))
            Dim unused = SetProperty(_listaFormasVenta, value)
        End Set
    End Property
    ''' <summary>Nesto#550: los pendientes del cliente (con su descripción) y «Pedido nuevo» (Numero = 0) al final.</summary>
    Private _listaPedidosPendientes As List(Of PedidoPendientePlantilla)
    Public Property ListaPedidosPendientes As List(Of PedidoPendientePlantilla)
        Get
            Return _listaPedidosPendientes
        End Get
        Set(value As List(Of PedidoPendientePlantilla))
            Dim unused = SetProperty(_listaPedidosPendientes, value)
            OnPropertyChanged(NameOf(TienePedidosPendientes))
        End Set
    End Property

    Private _listaFiltrableProductos As ColeccionFiltrable
    Public Property ListaFiltrableProductos As ColeccionFiltrable
        Get
            Return _listaFiltrableProductos
        End Get
        Set(value As ColeccionFiltrable)
            Dim unused = SetProperty(_listaFiltrableProductos, value)
        End Set
    End Property
    Private _listaProductosGanavisiones As ObservableCollection(Of IFiltrableItem)
    Public Property ListaProductosGanavisiones As ObservableCollection(Of IFiltrableItem)
        Get
            Return _listaProductosGanavisiones
        End Get
        Set(value As ObservableCollection(Of IFiltrableItem))
            Dim unused = SetProperty(_listaProductosGanavisiones, value)
        End Set
    End Property
    Public ReadOnly Property listaProductosPedido() As ObservableCollection(Of LineaPlantillaVenta)
        Get
            If Not IsNothing(ListaFiltrableProductos.ListaOriginal) Then
                Dim listaDevuelta As New ObservableCollection(Of LineaPlantillaVenta)
                Dim lista = From l In ListaFiltrableProductos.ListaOriginal Where CType(l, LineaPlantillaVenta).cantidad > 0 OrElse CType(l, LineaPlantillaVenta).cantidadOferta > 0 Order By CType(l, LineaPlantillaVenta).fechaInsercion
                For Each item In lista
                    listaDevuelta.Add(item)
                Next
                Return listaDevuelta
            Else
                Return Nothing
            End If
        End Get
    End Property

    Public ReadOnly Property listaProductosPedidoConPortes() As ObservableCollection(Of LineaPlantillaVenta)
        Get
            Dim lista = listaProductosPedido
            If lista Is Nothing Then Return Nothing
            ' NestoAPI#593 (c5): la línea del cheque regalo, como la de portes (la de verdad la manda PrepararPedido)
            If ImporteChequeRegaloAplicado > 0 Then
                lista.Add(New LineaPlantillaVenta With {
                    .esLineaChequeRegalo = True,
                    .producto = ChequeRegalo.Cheque?.Producto?.Trim(),
                    .texto = Nesto.Infrastructure.Models.ReglasChequeRegalo.TextoLinea(ChequeRegalo.Cheque),
                    .cantidad = -1,
                    .precio = ImporteChequeRegaloAplicado
                })
            End If
            ' Nesto#518: la línea del cupón, igual (la de verdad, con el código, la manda PrepararPedido)
            If BaseCuponAplicada > 0 Then
                lista.Add(New LineaPlantillaVenta With {
                    .esLineaCupon = True,
                    .producto = Nesto.Infrastructure.Models.ReglasCupon.ProductoDe(Cupon.Cupon),
                    .texto = Nesto.Infrastructure.Models.ReglasCupon.TextoLinea(Cupon.Cupon),
                    .cantidad = -1,
                    .precio = BaseCuponAplicada
                })
            End If
            If Not PortesGratis AndAlso HayProductosQueNoSonCurso AndAlso ImportePortesMostrar > 0 Then
                lista.Add(New LineaPlantillaVenta With {
                    .esLineaPortes = True,
                    .texto = "Portes",
                    .cantidad = 1,
                    .precio = ImportePortesMostrar
                })
            End If
            ' Issue #159: línea de comisión contra reembolso, análoga a la de portes.
            If EsContraReembolso AndAlso HayProductosQueNoSonCurso AndAlso ImporteReembolsoMostrar > 0 Then
                lista.Add(New LineaPlantillaVenta With {
                    .esLineaReembolso = True,
                    .texto = "Comisión contra reembolso",
                    .cantidad = 1,
                    .precio = ImporteReembolsoMostrar
                })
            End If
            Return lista
        End Get
    End Property

    Private _listaUltimasVentas As ObservableCollection(Of UltimasVentasProductoClienteDTO)
    Public Property listaUltimasVentas As ObservableCollection(Of UltimasVentasProductoClienteDTO)
        Get
            Return _listaUltimasVentas
        End Get
        Set(value As ObservableCollection(Of UltimasVentasProductoClienteDTO))
            Dim unused = SetProperty(_listaUltimasVentas, value)
        End Set
    End Property

    ''' <summary>
    ''' Si se debe enviar solicitud de cobro por tarjeta. Delegado a Estado.
    ''' La lógica del getter solo lo permite si es tarjeta prepago.
    ''' </summary>
    Public Property MandarCobroTarjeta As Boolean
        Get
            Return Estado.MandarCobroTarjeta AndAlso EsTarjetaPrepago
        End Get
        Set(value As Boolean)
            If Estado.MandarCobroTarjeta <> value Then
                Estado.MandarCobroTarjeta = value
                OnPropertyChanged()
                If MandarCobroTarjeta Then
                    CargarCorreoYMovilTarjeta.Execute(Nothing)
                End If
                ' Nesto#505: al ir a cobrar, avisar de lo que el cliente tiene a su favor
                Dim unused = CargarSaldoAFavorAsync()
            End If
        End Set
    End Property

#Region "Saldo a favor del cliente al mandar el cobro (Nesto#505)"
    Private _saldoAFavor As SaldoAFavorCliente
    ''' <summary>
    ''' Lo que el cliente tiene a su favor en el extracto. Solo se enseña: puede ser una entrega a
    ''' cuenta de otro pedido o una reserva para un evento, así que descontarlo lo decide el
    ''' usuario (<see cref="DescontarSaldoAFavor"/>), después de mirarlo en el extracto.
    ''' </summary>
    Public Property SaldoAFavor As SaldoAFavorCliente
        Get
            Return _saldoAFavor
        End Get
        Private Set(value As SaldoAFavorCliente)
            If SetProperty(_saldoAFavor, value) Then
                OnPropertyChanged(NameOf(TieneSaldoAFavor))
            End If
        End Set
    End Property

    Public ReadOnly Property TieneSaldoAFavor As Boolean
        Get
            Return MandarCobroTarjeta AndAlso SaldoAFavor IsNot Nothing AndAlso SaldoAFavor.HayAlgoAFavor
        End Get
    End Property

    Private _descontarSaldoAFavor As Boolean
    ''' <summary>Desmarcado siempre de entrada: sin confirmación expresa, el enlace sale por el total.</summary>
    Public Property DescontarSaldoAFavor As Boolean
        Get
            Return _descontarSaldoAFavor
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_descontarSaldoAFavor, value)
        End Set
    End Property

    Friend Async Function CargarSaldoAFavorAsync() As Task
        DescontarSaldoAFavor = False
        If Not MandarCobroTarjeta OrElse IsNothing(clienteSeleccionado) Then
            SaldoAFavor = Nothing
            Return
        End If
        Dim cliente As String = clienteSeleccionado.cliente
        Dim saldo As SaldoAFavorCliente = Nothing
        Try
            saldo = Await servicio.CargarSaldoAFavor(cliente)
        Catch ex As Exception
            ' Es un aviso: si no se puede leer, el cobro sigue como siempre
        End Try
        ' Si mientras tanto se ha desmarcado o se ha cambiado de cliente, este saldo ya no pinta nada
        If MandarCobroTarjeta AndAlso Not IsNothing(clienteSeleccionado) AndAlso clienteSeleccionado.cliente = cliente Then
            SaldoAFavor = saldo
        End If
    End Function
#End Region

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
    ' Lo que ha hecho el usuario con la casilla (solo cuenta en Algete). Sin tocar, manda la ruta.
    Private _recogeEnTiendaTocado As Boolean
    Private _recogeEnTiendaMarcado As Boolean

    ''' <summary>Nesto#503: solo en Algete, Alcobendas y Reina y si no va por Glovo.</summary>
    Public ReadOnly Property RecogeEnTiendaVisible As Boolean
        Get
            Return RecogeEnTiendaReglas.AlmacenPermiteRecoger(Estado?.AlmacenCodigo) AndAlso Not EnviarPorGlovo
        End Get
    End Property

    ''' <summary>Nesto#503: Alcobendas y Reina, marcada y sin poder desmarcarla.</summary>
    Public ReadOnly Property RecogeEnTiendaFijo As Boolean
        Get
            Return RecogeEnTiendaReglas.AlmacenObligaARecoger(Estado?.AlmacenCodigo)
        End Get
    End Property

    ''' <summary>Nesto#503: lo contrario de <see cref="RecogeEnTiendaFijo"/>, para el IsEnabled de la casilla.</summary>
    Public ReadOnly Property PuedeCambiarRecogeEnTienda As Boolean
        Get
            Return Not RecogeEnTiendaFijo
        End Get
    End Property

    Public ReadOnly Property AyudaRecogeEnTienda As String
        Get
            Return If(RecogeEnTiendaFijo, RecogeEnTiendaReglas.AYUDA_FIJA, RecogeEnTiendaReglas.AYUDA)
        End Get
    End Property

    ''' <summary>
    ''' Nesto#503 (NestoAPI#571): la casilla. Al cambiarla se vuelven a pedir los portes a la API, que con ella no pone ni portes
    ''' ni comisión contra reembolso. La ruta la pone la API al grabar (en Algete, AM).
    ''' </summary>
    Public Property RecogeEnTienda As Boolean
        Get
            Return RecogeEnTiendaVisible AndAlso
                RecogeEnTiendaReglas.Efectivo(Estado?.AlmacenCodigo, _recogeEnTiendaTocado, _recogeEnTiendaMarcado, Estado?.Ruta)
        End Get
        Set(value As Boolean)
            If Not RecogeEnTiendaVisible OrElse RecogeEnTiendaFijo OrElse value = RecogeEnTienda Then
                OnPropertyChanged(NameOf(RecogeEnTienda))
                Return
            End If
            _recogeEnTiendaMarcado = value
            _recogeEnTiendaTocado = True
            NotificarRecogeEnTienda()
            CargarInfoPortesConDebounce()
            ' Caso 931892: con recogida la fecha mínima es la de la ruta de recogida (en Algete, AM: hoy); la fecha la sigue
            ' mientras nadie la haya elegido a mano (setter de fechaMinimaEntrega)
            RecalcularFechaMinimaSiCambiaLaRuta()
            ' Caso 931728 (NestoAPI): un pedido de Algete que se recoge sugiere «Según vaya entrando»; la marca va en la
            ' pregunta (PrepararPedidoParaSugerencias), así que cambia la huella y se vuelve a preguntar
            PedirSugerenciasConDebounce()
        End Set
    End Property

    ''' <summary>Nesto#503: lo que viaja en el pedido. Nothing (no tocar) salvo que el usuario la haya tocado en Algete.</summary>
    Friend ReadOnly Property RecogeEnTiendaParaGuardar As Boolean?
        Get
            If Not RecogeEnTiendaVisible Then
                Return Nothing
            End If
            Return RecogeEnTiendaReglas.ParaGuardar(Estado?.AlmacenCodigo, _recogeEnTiendaTocado, _recogeEnTiendaMarcado)
        End Get
    End Property

    Private Sub NotificarRecogeEnTienda()
        OnPropertyChanged(NameOf(RecogeEnTiendaVisible))
        OnPropertyChanged(NameOf(RecogeEnTiendaFijo))
        OnPropertyChanged(NameOf(PuedeCambiarRecogeEnTienda))
        OnPropertyChanged(NameOf(AyudaRecogeEnTienda))
        OnPropertyChanged(NameOf(RecogeEnTienda))
        ActualizarEtiquetaPortes()
        ' Novedad 1745: con la casilla marcada el pie dice «Listo para recoger en …», no «Se entrega a la agencia» (al momento,
        ' sin esperar a la API; la regla está en TextosFechaEntregaAgencia)
        FechaEntregaAgencia.CambiarRecogida(If(RecogeEnTiendaVisible, CType(RecogeEnTienda, Boolean?), Nothing), Estado?.AlmacenCodigo)
    End Sub
#End Region

    Public ReadOnly Property NoHayProductosEnElPedido
        Get
            Return Not hayProductosEnElPedido
        End Get
    End Property

    Private _paginaActual As WizardPage
    Public Property PaginaActual As WizardPage
        Get
            Return _paginaActual
        End Get
        Set(value As WizardPage)
            If SetProperty(_paginaActual, value) Then
                ' Nesto#483 / Nesto#465: al cambiar de paso (sobre todo al llegar a entrega y finalizar,
                ' que es «antes de guardar») se pide ya lo que calcula el servidor, sin esperar al reloj.
                PedirSugerenciasConDebounce()
                PedirModoFacturacionConDebounce() ' Nesto#493
                ' Nesto#612: el cheque se pudo generar después de elegir el cliente: se vuelve a mirar al finalizar
                If value?.Name = PAGINA_FINALIZAR Then
                    RefrescarChequeRegaloAlFinalizar()
                End If
            End If
        End Set
    End Property

    Private _paginasWizard As New List(Of WizardPage)
    Public Property PaginasWizard As List(Of WizardPage)
        Get
            Return _paginasWizard
        End Get
        Set(value As List(Of WizardPage))
            Dim unused = SetProperty(_paginasWizard, value)
        End Set
    End Property
    Private _pedidoPendienteSeleccionado As Integer
    Public Property PedidoPendienteSeleccionado As Integer
        Get
            Return _pedidoPendienteSeleccionado
        End Get
        Set(value As Integer)
            If SetProperty(_pedidoPendienteSeleccionado, value) Then
                CargarModoDelPedidoAmpliado(value) ' Nesto#613
            End If
            NoAmpliarPedidoCommand.NotifyCanExecuteChanged()
        End Set
    End Property
    Private _plazoPagoCliente As String
    Public Property PlazoPagoCliente As String
        Get
            Return _plazoPagoCliente
        End Get
        Set(value As String)
            Dim unused = SetProperty(_plazoPagoCliente, value)
            cmdCrearPedido.NotifyCanExecuteChanged()
        End Set
    End Property
    ''' <summary>
    ''' Plazos de pago seleccionados. Sincroniza código y descuento con Estado.
    ''' </summary>
    Private _plazoPagoSeleccionado As PlazosPago
    Public Property plazoPagoSeleccionado As PlazosPago
        Get
            Return _plazoPagoSeleccionado
        End Get
        Set(ByVal value As PlazosPago)
            If (Not IsNothing(value) AndAlso Not IsNothing(_plazoPagoSeleccionado) AndAlso value.plazoPago = _plazoPagoSeleccionado.plazoPago) OrElse
            (IsNothing(value) AndAlso IsNothing(_plazoPagoSeleccionado)) Then
                Return
            End If
            Dim unused = SetProperty(_plazoPagoSeleccionado, value)
            ' Sincronizar con Estado
            Estado.PlazosPago = If(value IsNot Nothing, value.plazoPago, Nothing)
            Estado.DescuentoPP = If(value IsNot Nothing, value.descuentoPP, 0D)
            PedirModoFacturacionConDebounce() ' Nesto#493: la regla de los plazos decide qué modos de facturación valen
            cmdCrearPedido.NotifyCanExecuteChanged()
            OnPropertyChanged(NameOf(SePuedeFinalizar))
            OnPropertyChanged(NameOf(EsTarjetaPrepago))
            NotificarCambioTransferencia() ' Sugerencia 864
            OnPropertyChanged(NameOf(MandarCobroTarjeta))
            OnPropertyChanged(NameOf(TieneSaldoAFavor))
            If Not IsNothing(_plazoPagoSeleccionado) Then
                cmdCalcularSePuedeServirPorGlovo.Execute(Nothing)
            End If
        End Set
    End Property

    Private _portesGlovo As Decimal
    Public Property PortesGlovo As Decimal
        Get
            Return _portesGlovo
        End Get
        Set(value As Decimal)
            Dim unused = SetProperty(_portesGlovo, value)
        End Set
    End Property

    Private _productoPedidoSeleccionado As LineaPlantillaVenta
    Public Property productoPedidoSeleccionado As LineaPlantillaVenta
        Get
            Return _productoPedidoSeleccionado
        End Get
        Set(ByVal value As LineaPlantillaVenta)
            Dim unused = SetProperty(_productoPedidoSeleccionado, value)
        End Set
    End Property

    Private _respuestaGlovo As RespuestaAgencia
    Public Property RespuestaGlovo As RespuestaAgencia
        Get
            Return _respuestaGlovo
        End Get
        Set(value As RespuestaAgencia)
            Dim unused = SetProperty(_respuestaGlovo, value)
        End Set
    End Property

    Public ReadOnly Property SePuedeFinalizar As Boolean
        Get
            Return CanCrearPedido()
        End Get
    End Property

    Private _sePodriaServirConGlovoEnPrepago As Boolean = False
    Public Property SePodriaServirConGlovoEnPrepago As Boolean
        Get
            Return _sePodriaServirConGlovoEnPrepago
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_sePodriaServirConGlovoEnPrepago, value AndAlso Not SePuedeServirConGlovo)
        End Set
    End Property

    Private _sePuedeServirConGlovo As Boolean = False
    Public Property SePuedeServirConGlovo As Boolean
        Get
            Return _sePuedeServirConGlovo
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_sePuedeServirConGlovo, value)
            If Not _sePuedeServirConGlovo AndAlso EnviarPorGlovo Then
                EnviarPorGlovo = False
            End If
        End Set
    End Property

    Public ReadOnly Property textoFacturacionElectronica As String
        Get
            Return If(IsNothing(direccionEntregaSeleccionada),
                String.Empty,
                If(direccionEntregaSeleccionada.tieneFacturacionElectronica,
                "Este contacto tiene la facturación electrónica activada",
                If(direccionEntregaSeleccionada.tieneCorreoElectronico,
                "Este contacto tiene correo electrónico, pero NO tiene la facturación electrónica activada",
                "Recuerde pedir un correo electrónico al cliente para poder activar la facturación electrónica")))
        End Get
    End Property
    Public ReadOnly Property TienePedidosPendientes As Boolean
        Get
            Return Not IsNothing(ListaPedidosPendientes) AndAlso ListaPedidosPendientes.Where(Function(f) f.Numero <> 0).Any
        End Get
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

    Private _todosLosVendedores As Boolean
    Public Property todosLosVendedores As Boolean
        Get
            Return _todosLosVendedores
        End Get
        Set(ByVal value As Boolean)
            Dim unused = SetProperty(_todosLosVendedores, value)
        End Set
    End Property

    Public ReadOnly Property totalPedido As Decimal
        Get
            Return If(IsNothing(clienteSeleccionado),
                0,
                DirectCast(IIf(Not IsNothing(clienteSeleccionado.iva), baseImponiblePedido * 1.21D, baseImponiblePedido), Decimal))
        End Get
    End Property

    Public ReadOnly Property TotalPedidoPlazosPago As Decimal
        Get
            Return totalPedido
        End Get
    End Property

    ''' <summary>
    ''' Issue #266: Actualiza los totales en la UI sin recargar datos del servidor.
    ''' Se usa cuando el usuario modifica manualmente el precio o descuento.
    ''' </summary>
    Public Sub ActualizarTotales()
        OnPropertyChanged(NameOf(listaProductosPedido))
        OnPropertyChanged(NameOf(baseImponiblePedido))
        OnPropertyChanged(NameOf(baseImponibleParaPortes))
        OnPropertyChanged(NameOf(totalPedido))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        OnPropertyChanged(NameOf(TotalPedidoPlazosPago))
        OnPropertyChanged(NameOf(HayGanavisionesDisponibles))
        OnPropertyChanged(NameOf(BaseImponibleBonificable))
        OnPropertyChanged(NameOf(HayCursosEnElPedido)) ' Nesto#543
        OnPropertyChanged(NameOf(BaseImponibleCursos))
        OnPropertyChanged(NameOf(TextoCursos))
        OnPropertyChanged(NameOf(HayProductosYFormacion)) ' Incidencia 1398
        ActualizarEtiquetaPortes()
        OnPropertyChanged(NameOf(listaProductosPedidoConPortes))
        ' Nesto#483 / Nesto#465: han cambiado las lineas, asi que el modo de servicio y las ofertas que el
        ' pedido podria aplicar ya no valen. Se piden otra vez, con retardo (no en cada tecla).
        PedirSugerenciasConDebounce()
        PedirSugerenciasProductosConDebounce() ' Nesto#537
        NotificarRegaloBienvenida() ' NestoAPI#912: si lo han quitado (cantidad 0), se va la frase
    End Sub

    'Enum PaginasWizard
    '    SeleccionCliente
    '    SeleccionProductos
    '    SeleccionEntrega
    '    Finalizar
    'End Enum

#End Region

#Region "Comandos"

    Private _cmdAbrirPlantillaVenta As RelayCommand(Of Object)
    Public Property cmdAbrirPlantillaVenta As RelayCommand(Of Object)
        Get
            Return _cmdAbrirPlantillaVenta
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdAbrirPlantillaVenta, value)
        End Set
    End Property
    Private Function CanAbrirPlantillaVenta(arg As Object) As Boolean
        Return True
    End Function
    Private Sub OnAbrirPlantillaVenta(arg As Object)
        navegacion.RequestNavigate("MainRegion", "PlantillaVentaView")
    End Sub

    Private _cmdActualizarPrecioProducto As RelayCommand(Of Object)
    Public Property cmdActualizarPrecioProducto As RelayCommand(Of Object)
        Get
            Return _cmdActualizarPrecioProducto
        End Get
        Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdActualizarPrecioProducto, value)
        End Set
    End Property
    Private Function CanActualizarPrecioProducto(arg As Object) As Boolean
        Return True
    End Function
    Private Async Sub OnActualizarPrecioProducto(arg As Object)
        If IsNothing(clienteSeleccionado) Then
            Return
        End If
        ' Nesto#543: el precio de un curso es el importe de la modalidad elegida
        If TypeOf arg Is LineaPlantillaVenta AndAlso DirectCast(arg, LineaPlantillaVenta).EsCurso Then
            Return
        End If
        ' Novedad 750: una línea con picking se queda con el precio y el descuento que tiene
        If TypeOf arg Is LineaPlantillaVenta AndAlso DirectCast(arg, LineaPlantillaVenta).tienePicking Then
            Return
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            'estaOcupado = True

            Try
                Dim urlConsulta As String = "PlantillaVentas/CargarPrecio?empresa=" + clienteSeleccionado.empresa
                urlConsulta += "&cliente=" + clienteSeleccionado.cliente
                urlConsulta += "&contacto=" + clienteSeleccionado.contacto
                urlConsulta += "&productoPrecio=" + arg.producto
                urlConsulta += "&cantidad=" + arg.cantidad.ToString
                urlConsulta += "&aplicarDescuento=" + arg.aplicarDescuento.ToString
                ' Novedades 1263 (13/11/26): las unidades de oferta viajan también. Lo normal no cambia (con oferta, la
                ' unidad de pago va a precio de ficha), pero si la oferta permitida del producto está marcada como
                ' «admite además el precio especial» (los packs de la feria online), la API devuelve el precio especial.
                ' Una API anterior ignora el parámetro.
                urlConsulta += "&cantidadOferta=" + arg.cantidadOferta.ToString
                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim datosPrecio = JsonConvert.DeserializeObject(Of PrecioProductoDTO)(cadenaJson)
                    ' 02/09/26: un descuento que era el calculado sigue al calculado (p.ej. al acabar
                    ' las rebajas); el manual por encima se conserva. Ver DescuentoTrasRecalcular.
                    Dim descuentoProductoAnterior As Decimal = arg.descuentoProducto
                    Dim descuentoAntes As Decimal = arg.descuento ' NestoAPI#912: el regalo de bienvenida no lo pierde al recalcular
                    arg.precio = datosPrecio.precio
                    arg.descuentoProducto = datosPrecio.descuento
                    arg.aplicarDescuento = datosPrecio.aplicarDescuento
                    arg.descuento = LineaPlantillaVenta.DescuentoTrasRecalcular(
                        arg.descuento, descuentoProductoAnterior, datosPrecio.descuento, datosPrecio.aplicarDescuento)
                    ' 02/12/26: de dónde sale el descuento (Outlet, campaña); solo de pantalla. Sin el campo (API anterior), nada.
                    ' NestoAPI#912: el regalo de bienvenida conserva su motivo (y su 100 %, salvo que el vendedor lo haya bajado).
                    If TypeOf arg Is LineaPlantillaVenta Then
                        AplicarMotivoTrasRecalcular(DirectCast(arg, LineaPlantillaVenta), datosPrecio.MotivoDescuento, descuentoAntes)
                    End If
                Else
                    dialogService.ShowError("Se ha producido un error al cargar el precio y los descuentos especiales")
                End If

                'Carlos 04/07/18: desactivo porque lo controlamos con las ofertas permitidas
                'Await cmdComprobarCondicionesPrecio.Execute(arg)

                ActualizarTotales()
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                'estaOcupado = False
            End Try

        End Using

    End Sub

    Private _cmdActualizarProductosPedido As RelayCommand(Of LineaPlantillaVenta)
    Public Property cmdActualizarProductosPedido As RelayCommand(Of LineaPlantillaVenta)
        Get
            Return _cmdActualizarProductosPedido
        End Get
        Private Set(value As RelayCommand(Of LineaPlantillaVenta))
            Dim unused = SetProperty(_cmdActualizarProductosPedido, value)
        End Set
    End Property
    Private Function CanActualizarProductosPedido(arg As LineaPlantillaVenta) As Boolean
        Return True
    End Function
    Private Sub OnActualizarProductosPedido(arg As LineaPlantillaVenta)
        If IsNothing(arg) Then
            Return
        End If

        ' Issue #314: Eliminado diálogo de confirmación de producto bonificable.
        ' Dejamos que el vendedor añada el producto con precio sin interrupciones.

        If arg.EsCurso Then
            ' Nesto#543: el precio del curso es el de la modalidad (no se recalcula); al meterlo se elige evento
            If arg.cantidad + arg.cantidadOferta > 0 AndAlso Not arg.TieneEventoElegido Then
                ElegirEventoCursoSinEsperar(arg)
            ElseIf arg.cantidad + arg.cantidadOferta <= 0 Then
                LimpiarEventoCurso(arg)
            End If
        Else
            cmdActualizarPrecioProducto.Execute(arg)
        End If

        If arg.cantidadVendida = 0 AndAlso arg.cantidadAbonada = 0 Then
            cmdInsertarProducto.Execute(arg)
        End If

        If (arg.cantidad + arg.cantidadOferta <> 0) AndAlso (Not arg.stockActualizado OrElse String.IsNullOrEmpty(arg.urlImagen)) Then
            cmdCargarStockProducto.Execute(arg)
        End If
        OnPropertyChanged(NameOf(hayProductosEnElPedido))
        OnPropertyChanged(NameOf(NoHayProductosEnElPedido))
        OnPropertyChanged(NameOf(HayGanavisionesDisponibles))
        If Not IsNothing(ListaFiltrableProductos) AndAlso (IsNothing(ListaFiltrableProductos.ElementoSeleccionado) OrElse CType(ListaFiltrableProductos.ElementoSeleccionado, LineaPlantillaVenta).producto <> arg.producto) Then
            ListaFiltrableProductos.ElementoSeleccionado = arg
        End If

        OnPropertyChanged(NameOf(listaProductosPedido))
        OnPropertyChanged(NameOf(baseImponiblePedido))
        OnPropertyChanged(NameOf(baseImponibleParaPortes))
        OnPropertyChanged(NameOf(totalPedido))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        ActualizarEtiquetaPortes()
        PedirSugerenciasProductosConDebounce() ' Nesto#537: el carrito ha cambiado

        If arg.cantidad + arg.cantidadOferta > 0 AndAlso Not arg.EsCurso Then
            ComprobarSustitucion(arg) ' NestoAPI#581
        End If
    End Sub

    ''' <summary>NestoAPI#581: pregunta a la API si Compras pide servir otro producto en lugar de este (sustituible en los tests).</summary>
    Friend Property ComprobadorSustitucion As Nesto.Infrastructure.Services.ComprobadorSustitucionProducto

    Private Async Sub ComprobarSustitucion(linea As LineaPlantillaVenta)
        Try
            Await ComprobarSustitucionAsync(linea)
        Catch ex As Exception
            ' Es una ayuda al meter el pedido: si algo falla, no se avisa y el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>
    ''' NestoAPI#581: al meter un producto que Compras pide sustituir («servid la 45685 en lugar de la 25539»), aviso
    ''' no bloqueante con la opción de cambiarlo con un clic. Si dice que no, no se le vuelve a preguntar por ese
    ''' producto con este cliente.
    ''' </summary>
    Friend Async Function ComprobarSustitucionAsync(linea As LineaPlantillaVenta) As Task
        If IsNothing(linea) OrElse IsNothing(ComprobadorSustitucion) OrElse IsNothing(clienteSeleccionado) OrElse String.IsNullOrWhiteSpace(linea.producto) Then
            Return
        End If
        Dim producto As String = linea.producto.Trim()
        If Not _sustitucionesEnCurso.Add(producto) Then
            Return ' ya se está preguntando por este producto (dos ediciones seguidas): un solo diálogo
        End If
        Try
            Dim sustitucion = Await ComprobadorSustitucion.SustitucionAOfrecer(clienteSeleccionado.empresa, producto, linea.cantidad + linea.cantidadOferta)
            If IsNothing(sustitucion) OrElse linea.cantidad + linea.cantidadOferta <= 0 Then
                Return ' no hay que avisar, o mientras se preguntaba la han quitado
            End If
            If Not dialogService.ShowConfirmationAnswer(Nesto.Infrastructure.Services.ComprobadorSustitucionProducto.TITULO,
                                                        Nesto.Infrastructure.Services.ComprobadorSustitucionProducto.Pregunta(sustitucion)) Then
                ComprobadorSustitucion.Rechazar(producto)
                Return
            End If
            Await SustituirProductoAsync(linea, sustitucion.ProductoSustituto)
        Finally
            _sustitucionesEnCurso.Remove(producto)
        End Try
    End Function
    Private ReadOnly _sustitucionesEnCurso As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>
    ''' NestoAPI#581: pasa las unidades (y las de oferta) de la línea al sustituto, que se busca en la plantilla del
    ''' cliente y, si no lo ha comprado nunca, en todos los productos. La línea original se queda a cero.
    ''' </summary>
    Friend Async Function SustituirProductoAsync(linea As LineaPlantillaVenta, sustituto As String) As Task
        Dim numero As String = sustituto?.Trim()
        If String.IsNullOrEmpty(numero) Then
            Return
        End If
        If linea IsNot Nothing AndAlso linea.tienePicking Then
            OnIntentoCambiarLineaConPicking(linea, EventArgs.Empty) ' Novedad 750: no se puede quitar
            Return
        End If
        Dim nueva As LineaPlantillaVenta = Await BuscarLineaParaAnadirAsync(numero)
        If IsNothing(nueva) Then
            dialogService.ShowError($"No se ha encontrado el producto {numero}. Búscalo a mano y pásale las unidades.")
            Return
        End If

        nueva.cantidad += linea.cantidad
        nueva.cantidadOferta += linea.cantidadOferta
        linea.cantidad = 0
        linea.cantidadOferta = 0
        cmdActualizarProductosPedido.Execute(linea)
        cmdActualizarProductosPedido.Execute(nueva)
    End Function

    ''' <summary>
    ''' La línea de la plantilla de un producto para meterlo en el pedido: la de la plantilla del cliente y, si no
    ''' lo ha comprado nunca, la que devuelve la búsqueda de productos (NestoAPI#581, Nesto#524). Nothing si no existe.
    ''' </summary>
    Friend Async Function BuscarLineaParaAnadirAsync(numero As String) As Task(Of LineaPlantillaVenta)
        If String.IsNullOrWhiteSpace(numero) Then
            Return Nothing
        End If
        numero = numero.Trim()
        Dim linea As LineaPlantillaVenta = ListaFiltrableProductos.ListaOriginal?.OfType(Of LineaPlantillaVenta)().
            FirstOrDefault(Function(l) String.Equals(l.producto?.Trim(), numero, StringComparison.OrdinalIgnoreCase))
        If IsNothing(linea) Then
            linea = Await servicio.BuscarLineaProducto(clienteSeleccionado.empresa, numero)
            If Not IsNothing(linea) AndAlso (clienteSeleccionado.cliente = Constantes.Clientes.Especiales.EL_EDEN OrElse clienteSeleccionado.estado = Constantes.Clientes.ESTADO_DISTRIBUIDOR) Then
                linea.aplicarDescuento = True
                linea.aplicarDescuentoFicha = True
            End If
        End If
        Return linea
    End Function

    Private _soloConStockCommand As RelayCommand
    Public Property SoloConStockCommand As RelayCommand
        Get
            Return _soloConStockCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_soloConStockCommand, value)
        End Set
    End Property
    Private Function CanSoloConStock() As Boolean
        Return Not IsNothing(ListaFiltrableProductos) AndAlso Not IsNothing(ListaFiltrableProductos.Lista) AndAlso ListaFiltrableProductos.Lista.Any
    End Function
    Private Sub OnSoloConStock()
        ListaFiltrableProductos.Lista = New ObservableCollection(Of IFiltrableItem)(ListaFiltrableProductos.Lista.Where(Function(l) CType(l, LineaPlantillaVenta).cantidadDisponible > 0))
    End Sub

    Private _buscarContextualCommand As RelayCommand(Of String)
    Public Property BuscarContextualCommand As RelayCommand(Of String)
        Get
            Return _buscarContextualCommand
        End Get
        Private Set(value As RelayCommand(Of String))
            Dim unused = SetProperty(_buscarContextualCommand, value)
        End Set
    End Property
    Private Function CanBuscarContextual(filtro As String) As Boolean
        Return Not IsNothing(ListaFiltrableProductos) AndAlso Not IsNothing(ListaFiltrableProductos.Filtro) AndAlso ListaFiltrableProductos.Filtro.Length >= 1
    End Function
    ''' <summary>
    ''' Nesto#647 (cola, Carlos 26/11/26): la búsqueda contextual (PlantillaVentas/Buscar) tampoco sabe de códigos compartidos. Si lo
    ''' tecleado o leído es un código de barras de VARIOS productos, se pregunta cuál es y se busca esa referencia; si no, lo tecleado
    ''' tal cual (como siempre); Nothing si se cancela el selector.
    ''' </summary>
    Friend Async Function FiltroParaBuscarContextualAsync(filtro As String) As Task(Of String)
        Dim buscar As Func(Of String, Task(Of List(Of ProductoCodigoBarrasDuplicado))) = BuscarCandidatosCodigoBarras
        If buscar Is Nothing Then
            buscar = AddressOf BuscarCandidatosEnLaApiAsync
        End If
        Return Await ControlesUsuario.Services.ElectorProductoCodigoBarras.ReferenciaSiEsDeVariosAsync(dialogService, filtro, buscar)
    End Function

    Private Async Sub OnBuscarContextual(filtro As String)
        Dim referencia As String
        Try
            referencia = Await FiltroParaBuscarContextualAsync(filtro)
        Catch ex As Exception
            referencia = filtro
        End Try
        If referencia Is Nothing Then
            Return ' Nesto#647: código de varios productos y se ha cancelado el selector: no se busca nada
        End If
        Dim porCodigoBarras As Boolean = Not String.Equals(referencia, filtro, StringComparison.Ordinal)

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            estaOcupado = True
            Try
                Dim url As String = $"PlantillaVentas/Buscar?&q={referencia}&usarBusquedaConAND={EsBusquedaConAND}"
                response = Await client.GetAsync(url)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim encontradas = JsonConvert.DeserializeObject(Of ObservableCollection(Of LineaPlantillaVenta))(cadenaJson)
                    If porCodigoBarras Then
                        encontradas = SoloElElegido(encontradas, referencia)
                    End If
                    ListaFiltrableProductos.ListaFijada = New ObservableCollection(Of IFiltrableItem)(encontradas)
                    Dim listaPlantilla = New ObservableCollection(Of LineaPlantillaVenta)()
                    For Each item In ListaFiltrableProductos.ListaFijada
                        listaPlantilla.Add(item)
                    Next
                    ListaFiltrableProductos.ListaFijada = New ObservableCollection(Of IFiltrableItem)(Await servicio.PonerStocks(listaPlantilla, almacenSeleccionado.Codigo, AlmacenesStockUsuario))
                    Dim productoOriginal As LineaPlantillaVenta
                    Dim producto As LineaPlantillaVenta
                    For i = 0 To ListaFiltrableProductos.ListaFijada.Count - 1
                        producto = ListaFiltrableProductos.ListaFijada(i)
                        ' Calcular StockDisponibleTodosLosAlmacenes si no viene del API
                        If producto.StockDisponibleTodosLosAlmacenes = 0 AndAlso producto.stocks IsNot Nothing AndAlso producto.stocks.Count > 0 Then
                            producto.StockDisponibleTodosLosAlmacenes = producto.stocks.Sum(Function(s) s.cantidadDisponible)
                        End If
                        producto.stockActualizado = PonerDisponibleDelAlmacen(producto, almacenSeleccionado.Codigo) ' Novedad 1215
                        If clienteSeleccionado.cliente = Constantes.Clientes.Especiales.EL_EDEN OrElse clienteSeleccionado.estado = Constantes.Clientes.ESTADO_DISTRIBUIDOR Then
                            producto.aplicarDescuento = True
                            producto.aplicarDescuentoFicha = True
                        End If
                        productoOriginal = ListaFiltrableProductos.ListaOriginal.Where(Function(p) CType(p, LineaPlantillaVenta).producto = producto.producto).FirstOrDefault
                        If Not IsNothing(productoOriginal) Then
                            If productoOriginal.StockDisponibleTodosLosAlmacenes = 0 AndAlso productoOriginal.stocks IsNot Nothing AndAlso productoOriginal.stocks.Count > 0 Then
                                productoOriginal.StockDisponibleTodosLosAlmacenes = productoOriginal.stocks.Sum(Function(s) s.cantidadDisponible)
                            End If
                            ' Novedad 1215: la línea de la plantilla ya tiene su dato; si no lo tiene del almacén elegido, sigue sin él
                            If Not SinDatoDelAlmacen(productoOriginal) Then
                                productoOriginal.stockActualizado = True
                            End If
                            ListaFiltrableProductos.ListaFijada(i) = productoOriginal
                        End If
                    Next
                    estaOcupado = False
                Else
                    dialogService.ShowError("Se ha producido un error al cargar los productos")
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                estaOcupado = False
            End Try

        End Using
    End Sub

    Private _cmdBuscarEnTodosLosProductos As RelayCommand(Of String)
    Public Property cmdBuscarEnTodosLosProductos As RelayCommand(Of String)
        Get
            Return _cmdBuscarEnTodosLosProductos
        End Get
        Private Set(value As RelayCommand(Of String))
            Dim unused = SetProperty(_cmdBuscarEnTodosLosProductos, value)
        End Set
    End Property
    Private Function CanBuscarEnTodosLosProductos(filtro As String) As Boolean
        Return Not IsNothing(ListaFiltrableProductos) AndAlso Not IsNothing(ListaFiltrableProductos.Filtro) AndAlso ListaFiltrableProductos.Filtro.Length >= 3
    End Function
    ''' <summary>
    ''' Nesto#647 (Carlos 26/11/26: «la problemática es la misma y debería ir igual»): la búsqueda de la plantilla
    ''' (PlantillaVentas/BuscarProducto) solo mira el código de barras PRINCIPAL de la ficha y no avisa de un código compartido. Si lo
    ''' tecleado o leído es un código de barras, se pregunta antes con la llamada del núcleo común (Productos/PorCodigoBarras: todos
    ''' los códigos activos): de uno, esa referencia; de varios, la que se elija en el selector; Nothing si se cancela.
    ''' </summary>
    Friend Async Function FiltroParaBuscarAsync(filtro As String) As Task(Of String)
        Dim buscar As Func(Of String, Task(Of List(Of ProductoCodigoBarrasDuplicado))) = BuscarCandidatosCodigoBarras
        If buscar Is Nothing Then
            buscar = AddressOf BuscarCandidatosEnLaApiAsync
        End If
        Return Await ControlesUsuario.Services.ElectorProductoCodigoBarras.ReferenciaDeLoTecleadoAsync(dialogService, filtro, buscar)
    End Function

    ''' <summary>Nesto#647: para las pruebas (por defecto, la API).</summary>
    Friend Property BuscarCandidatosCodigoBarras As Func(Of String, Task(Of List(Of ProductoCodigoBarrasDuplicado)))

    Private Async Function BuscarCandidatosEnLaApiAsync(codigo As String) As Task(Of List(Of ProductoCodigoBarrasDuplicado))
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim empresa As String = If(clienteSeleccionado?.empresa, Constantes.Empresas.EMPRESA_DEFECTO)
            Return Await ControlesUsuario.Services.ElectorProductoCodigoBarras.BuscarCandidatosAsync(client, codigo, empresa)
        End Using
    End Function

    ''' <summary>Nesto#647: buscado por un código de barras, solo la línea del producto elegido (si viene en la búsqueda).</summary>
    Friend Shared Function SoloElElegido(lineas As ObservableCollection(Of LineaPlantillaVenta), referencia As String) As ObservableCollection(Of LineaPlantillaVenta)
        If lineas Is Nothing OrElse String.IsNullOrWhiteSpace(referencia) Then
            Return lineas
        End If
        Dim suyas = lineas.Where(Function(l) String.Equals(l.producto?.Trim(), referencia.Trim(), StringComparison.OrdinalIgnoreCase)).ToList()
        Return If(suyas.Any(), New ObservableCollection(Of LineaPlantillaVenta)(suyas), lineas)
    End Function

    Private Async Sub OnBuscarEnTodosLosProductos(filtro As String)
        Dim referencia As String
        Try
            referencia = Await FiltroParaBuscarAsync(filtro)
        Catch ex As Exception
            referencia = filtro
        End Try
        If referencia Is Nothing Then
            Return ' Nesto#647: código de varios productos y se ha cancelado el selector: no se busca nada
        End If
        Dim porCodigoBarras As Boolean = Not String.Equals(referencia, filtro, StringComparison.Ordinal)

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            estaOcupado = True

            Try
                Dim url As String = "PlantillaVentas/BuscarProducto?empresa=" + clienteSeleccionado.empresa + "&filtroProducto=" + referencia
                response = Await client.GetAsync(url)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim encontradas = JsonConvert.DeserializeObject(Of ObservableCollection(Of LineaPlantillaVenta))(cadenaJson)
                    If porCodigoBarras Then
                        encontradas = SoloElElegido(encontradas, referencia)
                    End If
                    ListaFiltrableProductos.ListaFijada = New ObservableCollection(Of IFiltrableItem)(encontradas)
                    Dim listaPlantilla = New ObservableCollection(Of LineaPlantillaVenta)()
                    For Each item In ListaFiltrableProductos.ListaFijada
                        listaPlantilla.Add(item)
                    Next
                    ListaFiltrableProductos.ListaFijada = New ObservableCollection(Of IFiltrableItem)(Await servicio.PonerStocks(listaPlantilla, almacenSeleccionado.Codigo, AlmacenesStockUsuario))
                    Dim productoOriginal As LineaPlantillaVenta
                    Dim producto As LineaPlantillaVenta
                    For i = 0 To ListaFiltrableProductos.ListaFijada.Count - 1
                        producto = ListaFiltrableProductos.ListaFijada(i)
                        ' Calcular StockDisponibleTodosLosAlmacenes si no viene del API
                        If producto.StockDisponibleTodosLosAlmacenes = 0 AndAlso producto.stocks IsNot Nothing AndAlso producto.stocks.Count > 0 Then
                            producto.StockDisponibleTodosLosAlmacenes = producto.stocks.Sum(Function(s) s.cantidadDisponible)
                        End If
                        producto.stockActualizado = PonerDisponibleDelAlmacen(producto, almacenSeleccionado.Codigo) ' Novedad 1215
                        If clienteSeleccionado.cliente = Constantes.Clientes.Especiales.EL_EDEN OrElse clienteSeleccionado.estado = Constantes.Clientes.ESTADO_DISTRIBUIDOR Then
                            producto.aplicarDescuento = True
                            producto.aplicarDescuentoFicha = True
                        End If
                        productoOriginal = ListaFiltrableProductos.ListaOriginal.Where(Function(p) CType(p, LineaPlantillaVenta).producto = producto.producto).FirstOrDefault
                        If Not IsNothing(productoOriginal) Then
                            If productoOriginal.StockDisponibleTodosLosAlmacenes = 0 AndAlso productoOriginal.stocks IsNot Nothing AndAlso productoOriginal.stocks.Count > 0 Then
                                productoOriginal.StockDisponibleTodosLosAlmacenes = productoOriginal.stocks.Sum(Function(s) s.cantidadDisponible)
                            End If
                            ' Novedad 1215: la línea de la plantilla ya tiene su dato; si no lo tiene del almacén elegido, sigue sin él
                            If Not SinDatoDelAlmacen(productoOriginal) Then
                                productoOriginal.stockActualizado = True
                            End If
                            ListaFiltrableProductos.ListaFijada(i) = productoOriginal
                        End If
                    Next
                    estaOcupado = False
                Else
                    dialogService.ShowError("Se ha producido un error al cargar los productos")
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                estaOcupado = False
            End Try

        End Using
    End Sub


    Private _cambiarIvaCommand As RelayCommand
    Public Property CambiarIvaCommand As RelayCommand
        Get
            Return _cambiarIvaCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cambiarIvaCommand, value)
        End Set
    End Property
    Private Sub OnCambiarIva()
        clienteSeleccionado.iva = IIf(Not String.IsNullOrWhiteSpace(clienteSeleccionado.iva), Nothing, iva)
        Estado.IvaCliente = clienteSeleccionado.iva
        Dim unusedIva = CargarIvaPublicoFinal()
        OnPropertyChanged(NameOf(clienteSeleccionado))
        OnPropertyChanged(NameOf(totalPedido))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        OnPropertyChanged(NameOf(SePuedeFinalizar))
        CargarInfoPortesConDebounce()
    End Sub

    Private _cmdCargarClientesVendedor As RelayCommand
    Public Property cmdCargarClientesVendedor As RelayCommand
        Get
            Return _cmdCargarClientesVendedor
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCargarClientesVendedor, value)
        End Set
    End Property
    Private Function CanCargarClientesVendedor() As Boolean
        ' Nesto#402: WPF evalúa los CanExecute en cada pulsación (CommandManager.TranslateInput),
        ' también durante navegación/teardown cuando filtroCliente aún es Nothing.
        Return String.IsNullOrEmpty(filtroCliente) OrElse IsNothing(listaClientes) OrElse listaClientes.Count = 0
    End Function
    Private Async Sub OnCargarClientesVendedor()

        ' No se puede filtrar por menos de 4 caracteres
        If IsNothing(filtroCliente) OrElse (filtroCliente.Length < 4 AndAlso Not IsNumeric(filtroCliente)) Then
            listaClientes = Nothing
            Return
        End If

        Try
            estaOcupado = True
            vendedor = Await leerParametro("Vendedor")
            Dim parametroClientesTodosVendedores As String = Await leerParametro("PermitirVerClientesTodosLosVendedores")
            todosLosVendedores = Parametros.EsSi(parametroClientesTodosVendedores)
            listaClientesOriginal = Await servicio.CargarClientesVendedor(filtroCliente, vendedor, todosLosVendedores)
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        Finally
            estaOcupado = False
        End Try

        Await RecalcularFechaMinimaEntregaAsync()
    End Sub

    Private _cargarCorreoYMovilTarjeta As RelayCommand
    Public Property CargarCorreoYMovilTarjeta As RelayCommand
        Get
            Return _cargarCorreoYMovilTarjeta
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_cargarCorreoYMovilTarjeta, value)
        End Set
    End Property
    ' Sugerencia 1554: mismo núcleo que el detalle del pedido (ContactoCobroTarjeta). Solo se rellena lo vacío o lo que se rellenó
    ' solo antes (otro cliente o contacto): lo tecleado o lo que trae el borrador no se pisa.
    Private _correoCobroRellenado As String
    Private _movilCobroRellenado As String

    Private Async Sub OnCargarCorreoYMovilTarjeta()
        Try
            Await RellenarCorreoYMovilTarjetaAsync()
        Catch ex As Exception
            ' Es una ayuda: si no se puede leer la ficha, los campos se quedan como estaban
        End Try
    End Sub

    Friend Async Function RellenarCorreoYMovilTarjetaAsync() As Task
        If clienteSeleccionado Is Nothing OrElse
            Not ContactoCobroTarjeta.HayQueRellenar(CobroTarjetaCorreo, _correoCobroRellenado, CobroTarjetaMovil, _movilCobroRellenado) Then
            Return
        End If
        Dim movil As String = ContactoCobroTarjeta.Movil(clienteSeleccionado.telefono)
        Dim contacto As String = If(direccionEntregaSeleccionada?.contacto, clienteSeleccionado.contacto)
        Dim cliente = Await servicio.CargarCliente(clienteSeleccionado.empresa, clienteSeleccionado.cliente, contacto)
        Dim personas As New List(Of PersonaContactoCorreo)
        If cliente?.PersonasContacto IsNot Nothing Then
            For Each persona In cliente.PersonasContacto
                personas.Add(New PersonaContactoCorreo(If(persona.FacturacionElectronica, 22S, 14S), persona.CorreoElectronico))
            Next
        End If
        Dim correo As String = ContactoCobroTarjeta.Correo(personas)
        CobroTarjetaCorreo = ContactoCobroTarjeta.Aplicar(CobroTarjetaCorreo, _correoCobroRellenado, correo)
        CobroTarjetaMovil = ContactoCobroTarjeta.Aplicar(CobroTarjetaMovil, _movilCobroRellenado, movil)
    End Function

    Private _cmdCargarFormasVenta As RelayCommand(Of Object)
    Public Property cmdCargarFormasVenta As RelayCommand(Of Object)
        Get
            Return _cmdCargarFormasVenta
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdCargarFormasVenta, value)
        End Set
    End Property
    Private Function CanCargarFormasVenta(arg As Object) As Boolean
        Return True
    End Function
    Private Async Sub OnCargarFormasVenta(arg As Object)
        If IsNothing(clienteSeleccionado) Then
            Return
        End If
        If almacenSeleccionado.Codigo = Constantes.Almacenes.ALMACEN_CENTRAL AndAlso clienteSeleccionado?.cliente <> Constantes.Clientes.Especiales.EL_EDEN Then
            Await RecalcularFechaMinimaEntregaAsync()
        End If


        OnPropertyChanged(NameOf(TotalPedidoPlazosPago))
        OnPropertyChanged(NameOf(SePuedeFinalizar))

        ' Issue #286: Guardar valores del borrador antes de la lógica automática
        ' Solo aplicar si hay borrador pendiente Y no se han restaurado ya los valores
        Dim hayBorradorPendiente As Boolean = _borradorEnRestauracion IsNot Nothing AndAlso Not _borradorRestauradoEnFormasVenta
        Dim formaVentaBorrador As Integer = 0
        Dim formaVentaOtrasCodigoBorrador As String = Nothing
        Dim fechaEntregaBorrador As Date = Date.MinValue
        Dim contactoBorrador As String = Nothing
        Dim formaPagoBorrador As String = Nothing
        Dim plazosPagoBorrador As String = Nothing
        Dim mantenerJuntoBorrador As Boolean = False
        Dim servirJuntoBorrador As Boolean = False
        Dim modoServicioBorrador As Byte? = Nothing ' Nesto#476
        Dim modoFacturacionBorrador As Byte? = Nothing ' Nesto#493

        If hayBorradorPendiente Then
            modoFacturacionBorrador = _borradorEnRestauracion.ModoFacturacion
            formaVentaBorrador = _borradorEnRestauracion.FormaVenta
            formaVentaOtrasCodigoBorrador = _borradorEnRestauracion.FormaVentaOtrasCodigo
            fechaEntregaBorrador = _borradorEnRestauracion.FechaEntrega
            contactoBorrador = _borradorEnRestauracion.Contacto
            formaPagoBorrador = _borradorEnRestauracion.FormaPago
            plazosPagoBorrador = _borradorEnRestauracion.PlazosPago
            mantenerJuntoBorrador = _borradorEnRestauracion.MantenerJunto
            servirJuntoBorrador = _borradorEnRestauracion.ServirJunto
            modoServicioBorrador = _borradorEnRestauracion.ModoServicio
        End If

        Dim esApoyoComercial As Boolean
        vendedorUsuario = Await leerParametro("Vendedor")
        Dim vendedoresEquipo = Await servicio.CargarVendedoresEquipo(vendedorUsuario)

        ' Issue #286: Solo aplicar lógica automática si NO hay borrador pendiente
        If Not hayBorradorPendiente Then
            If vendedorUsuario = clienteSeleccionado.vendedor Then
                formaVentaSeleccionada = 1 ' Directa
            ElseIf Not IsNothing(vendedoresEquipo) AndAlso Not IsNothing(vendedoresEquipo.SingleOrDefault(Function(v) v.Vendedor = clienteSeleccionado.vendedor)) Then
                formaVentaSeleccionada = 3 ' Otros
                esApoyoComercial = True
            Else
                formaVentaSeleccionada = 2 ' Telefono
            End If
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            estaOcupado = True

            Try
                response = Await client.GetAsync("FormasVenta?empresa=" + clienteSeleccionado.empresa)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    listaFormasVenta = JsonConvert.DeserializeObject(Of ObservableCollection(Of FormaVentaDTO))(cadenaJson)

                    ' Issue #286: Restaurar forma de venta del borrador ahora que listaFormasVenta está cargada
                    If hayBorradorPendiente AndAlso formaVentaBorrador > 0 Then
                        formaVentaSeleccionada = formaVentaBorrador
                        If formaVentaBorrador > 2 AndAlso Not String.IsNullOrEmpty(formaVentaOtrasCodigoBorrador) Then
                            Dim formaOtra = listaFormasVenta?.FirstOrDefault(Function(f) f.numero?.Trim() = formaVentaOtrasCodigoBorrador?.Trim())
                            If formaOtra IsNot Nothing Then
                                formaVentaOtrasSeleccionada = formaOtra
                            End If
                        End If
                    ElseIf esApoyoComercial Then
                        formaVentaOtrasSeleccionada = listaFormasVenta.Single(Function(f) f.numero = Constantes.FormasVenta.APOYO_COMERCIAL)
                    End If
                Else
                    dialogService.ShowError("Se ha producido un error al cargar las formas de venta")
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                estaOcupado = False
            End Try

        End Using

        ' Issue #286: Restaurar valores del borrador después de cargar los selectores
        ' Esperamos a que los selectores se carguen antes de asignar valores
        If hayBorradorPendiente Then
            Await Task.Delay(200)

            ' Restaurar contacto
            ' Issue #286: El SelectorDireccionEntrega no actualiza la selección si ya hay una dirección seleccionada.
            ' Necesitamos limpiar direccionEntregaSeleccionada primero para que el control vuelva a buscar.
            If Not String.IsNullOrEmpty(contactoBorrador) Then
                ' Primero establecer el contacto deseado
                ContactoSeleccionado = contactoBorrador
                Estado.Contacto = contactoBorrador

                ' Luego forzar al control a re-seleccionar limpiando la dirección actual
                ' Esto hará que el control use Seleccionada para encontrar la dirección correcta
                If direccionEntregaSeleccionada IsNot Nothing AndAlso direccionEntregaSeleccionada.contacto <> contactoBorrador Then
                    ' Limpiamos para forzar recarga
                    _direccionEntregaSeleccionada = Nothing
                    OnPropertyChanged(NameOf(direccionEntregaSeleccionada))

                    ' Esperamos a que el control recargue
                    Await Task.Delay(100)

                    ' Si aún no se seleccionó la correcta, forzamos
                    If direccionEntregaSeleccionada Is Nothing OrElse direccionEntregaSeleccionada.contacto <> contactoBorrador Then
                        ContactoSeleccionado = contactoBorrador
                        OnPropertyChanged(NameOf(ContactoSeleccionado))
                    End If
                End If
            End If

            ' Restaurar forma de pago y plazos
            If Not String.IsNullOrEmpty(formaPagoBorrador) Then
                FormaPagoCliente = formaPagoBorrador
            End If
            If Not String.IsNullOrEmpty(plazosPagoBorrador) Then
                PlazoPagoCliente = plazosPagoBorrador
            End If

            ' Restaurar fecha de entrega DESPUÉS de que fechaMinimaEntrega se haya calculado
            If fechaEntregaBorrador > Date.MinValue Then
                If fechaEntregaBorrador < fechaMinimaEntrega Then
                    fechaEntregaBorrador = fechaMinimaEntrega
                End If
                Estado.FechaEntrega = fechaEntregaBorrador
                OnPropertyChanged(NameOf(fechaEntrega))
            End If

            ' Restaurar MantenerJunto y ServirJunto
            If direccionEntregaSeleccionada IsNot Nothing Then
                RestaurarModoFacturacion(modoFacturacionBorrador, mantenerJuntoBorrador) ' Nesto#493
                If servirJuntoBorrador Then
                    direccionEntregaSeleccionada.servirJunto = True
                End If
                RestaurarModoServicio(modoServicioBorrador) ' Nesto#476
                OnPropertyChanged(NameOf(direccionEntregaSeleccionada))
            End If

            ' Restaurar ComentarioPicking
            If _borradorEnRestauracion IsNot Nothing AndAlso
               Not String.IsNullOrEmpty(_borradorEnRestauracion.ComentarioPicking) AndAlso
               clienteSeleccionado IsNot Nothing Then
                clienteSeleccionado.comentarioPicking = _borradorEnRestauracion.ComentarioPicking
                OnPropertyChanged(NameOf(clienteSeleccionado))
            End If

            ' Issue #286: Marcar que ya restauramos los valores de esta página
            ' Evita aplicar los valores múltiples veces si el usuario navega varias veces
            _borradorRestauradoEnFormasVenta = True

            ' NO resetear _borradorEnRestauracion aquí
            ' Se mantiene para que CargarProductosBonificablesAsync pueda preservar los regalos
            ' Se reseteará en OnCrearPedido cuando se cree el pedido exitosamente
        End If

    End Sub

    Private _cargarProductoCommand As RelayCommand(Of Object)
    Public Property CargarProductoCommand As RelayCommand(Of Object)
        Get
            Return _cargarProductoCommand
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cargarProductoCommand, value)
        End Set
    End Property
    Private Function CanCargarProducto(arg As Object) As Boolean
        Return True
    End Function
    Private Sub OnCargarProducto(arg As Object)
        If IsNothing(productoPedidoSeleccionado) Then
            Return
        End If

        Dim parameters As New ParametrosNavegacion From {
            {"numeroProductoParameter", productoPedidoSeleccionado.producto}
        }
        navegacion.RequestNavigate("MainRegion", "ProductoView", parameters)
    End Sub

    Private _cmdCargarProductosPlantilla As RelayCommand
    Public Property cmdCargarProductosPlantilla As RelayCommand
        Get
            Return _cmdCargarProductosPlantilla
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCargarProductosPlantilla, value)
        End Set
    End Property
    Private Async Sub OnCargarProductosPlantilla()
        Await CargarProductosPlantillaAsync()
    End Sub

    ''' <summary>
    ''' Carga los productos de la plantilla del cliente de forma awaitable.
    ''' Issue #286: Separado para poder usar desde OnCargarBorrador.
    ''' </summary>
    Private Async Function CargarProductosPlantillaAsync() As Task
        Try
            estaOcupado = True
            ListaFiltrableProductos.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(Await servicio.CargarProductosPlantilla(clienteSeleccionado))
            Dim listaPlantilla = New ObservableCollection(Of LineaPlantillaVenta)
            For Each item In ListaFiltrableProductos.ListaOriginal
                listaPlantilla.Add(item)
            Next
            ListaFiltrableProductos.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(Await servicio.PonerStocks(listaPlantilla, almacenSeleccionado.Codigo, AlmacenesStockUsuario))
            ' Issue #286: Marcar stockActualizado=True y calcular StockDisponibleTodosLosAlmacenes si no viene del API
            For Each item In ListaFiltrableProductos.ListaOriginal
                Dim linea = DirectCast(item, LineaPlantillaVenta)
                ' Si el API no devolvió StockDisponibleTodosLosAlmacenes, calcularlo de la lista de stocks
                If linea.StockDisponibleTodosLosAlmacenes = 0 AndAlso linea.stocks IsNot Nothing AndAlso linea.stocks.Count > 0 Then
                    linea.StockDisponibleTodosLosAlmacenes = linea.stocks.Sum(Function(s) s.cantidadDisponible)
                End If
                linea.stockActualizado = PonerDisponibleDelAlmacen(linea, almacenSeleccionado.Codigo) ' Novedad 1215
            Next
            Await CompletarStockDelAlmacenAsync(ListaFiltrableProductos.ListaOriginal.Cast(Of LineaPlantillaVenta)().ToList(), almacenSeleccionado.Codigo)
            estaOcupado = False
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        Finally
            estaOcupado = False
        End Try
    End Function

    Private _cmdCargarStockProducto As RelayCommand(Of LineaPlantillaVenta)
    Public Property cmdCargarStockProducto As RelayCommand(Of LineaPlantillaVenta)
        Get
            Return _cmdCargarStockProducto
        End Get
        Private Set(value As RelayCommand(Of LineaPlantillaVenta))
            Dim unused = SetProperty(_cmdCargarStockProducto, value)
        End Set
    End Property

    Private Async Sub OnCargarStockProducto(linea As LineaPlantillaVenta)

        If IsNothing(clienteSeleccionado) Then
            Return
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            'estaOcupado = True

            Dim datosStock As StockProductoDTO

            Try
                response = Await client.GetAsync("PlantillaVentas/CargarStocks?empresa=" + clienteSeleccionado.empresa + "&almacen=" + almacenSeleccionado.Codigo + "&productoStock=" + linea.producto)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    datosStock = JsonConvert.DeserializeObject(Of StockProductoDTO)(cadenaJson)
                    linea.stock = datosStock.stock
                    linea.cantidadDisponible = datosStock.cantidadDisponible
                    linea.cantidadPendienteRecibir = datosStock.cantidadPendienteRecibir
                    linea.StockDisponibleTodosLosAlmacenes = datosStock.StockDisponibleTodosLosAlmacenes
                    linea.urlImagen = datosStock.urlImagen
                    linea.stockActualizado = True
                    linea.fechaInsercion = Now
                    ActualizarTotales()
                Else
                    dialogService.ShowError("Se ha producido un error al cargar el stock del producto")
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                'estaOcupado = False
            End Try

        End Using
    End Sub

    Private _cmdCargarUltimasVentas As RelayCommand(Of Object)
    Public Property cmdCargarUltimasVentas As RelayCommand(Of Object)
        Get
            Return _cmdCargarUltimasVentas
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdCargarUltimasVentas, value)
        End Set
    End Property
    Private Function CanCargarUltimasVentas(arg As Object) As Boolean
        Return True
    End Function
    Private Async Sub OnCargarUltimasVentas(arg As Object)

        If IsNothing(clienteSeleccionado) OrElse IsNothing(arg) Then
            Return
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            'estaOcupado = True

            Try
                response = Await client.GetAsync("PlantillaVentas/UltimasVentasProductoCliente?empresa=" + clienteSeleccionado.empresa + "&clienteUltimasVentas=" + clienteSeleccionado.cliente + "&productoUltimasVentas=" + arg.producto)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    listaUltimasVentas = JsonConvert.DeserializeObject(Of ObservableCollection(Of UltimasVentasProductoClienteDTO))(cadenaJson)

                Else
                    dialogService.ShowError("Se ha producido un error al cargar las últimas ventas del producto")
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                'estaOcupado = False
            End Try

        End Using

    End Sub

#Region "Sugerencia 1693: ampliar un presupuesto o un pedido, nunca mezclados"
    ' Marta (15/12/26): «Ampliar en el pedido» solo enseñaba pedidos. Decisión de Carlos: si lo que se crea es un presupuesto
    ' (casilla «¿Crear como Presupuesto?»), solo presupuestos; si es un pedido, solo pedidos. La lista se vuelve a pedir al
    ' cambiar la casilla; manda la última petición (versión) y no se repite la que ya está pedida para el mismo cliente y tipo.
    Private _versionListaAmpliar As Integer
    Private _claveListaAmpliar As String

    ''' <summary>«pedido» o «presupuesto», según lo que se está creando.</summary>
    Friend ReadOnly Property NombreTipoPedido As String
        Get
            Return If(EsPresupuesto, "presupuesto", "pedido")
        End Get
    End Property

    ''' <summary>La etiqueta encima del desplegable.</summary>
    Public ReadOnly Property TextoAmpliarEn As String
        Get
            Return $"Ampliar en el {NombreTipoPedido}:"
        End Get
    End Property

    ''' <summary>El botón que deja la elección en «Pedido nuevo» o «Presupuesto nuevo».</summary>
    Public ReadOnly Property TextoNoAmpliar As String
        Get
            Return If(EsPresupuesto, "No ampliar ningún presupuesto", "No ampliar ningún pedido")
        End Get
    End Property

    ''' <summary>
    ''' Pide a la API lo que se puede ampliar (pedidos o presupuestos) y lo pone en el desplegable. Devuelve la lista, o Nothing si
    ''' no ha hecho falta pedirla (ya pedida para el mismo cliente y tipo, salvo <paramref name="forzar"/>) o si mientras tanto se
    ''' ha hecho otra petición (manda la última). Si la elegida ya no está, se queda en «Pedido nuevo» / «Presupuesto nuevo».
    ''' Lanza si la API falla. Friend para los tests.
    ''' </summary>
    Friend Async Function CargarListaParaAmpliarAsync(empresa As String, cliente As String, presupuestos As Boolean, forzar As Boolean) As Task(Of List(Of PedidoPendientePlantilla))
        Dim clave As String = $"{empresa?.Trim()}|{cliente?.Trim()}|{presupuestos}"
        If Not forzar AndAlso clave = _claveListaAmpliar Then
            Return Nothing
        End If
        _claveListaAmpliar = clave
        _versionListaAmpliar += 1
        Dim version As Integer = _versionListaAmpliar
        Dim deLaApi As List(Of PedidoPendientePlantilla)
        Try
            deLaApi = Await servicio.CargarListaPendientes(empresa, cliente, presupuestos)
        Catch
            If version <> _versionListaAmpliar Then
                Return Nothing ' ya hay otra petición después: su fallo no importa
            End If
            _claveListaAmpliar = Nothing ' que se pueda volver a pedir
            Throw
        End Try
        If version <> _versionListaAmpliar Then
            Return Nothing
        End If
        Dim lista = PedidoPendientePlantilla.ParaAmpliar(deLaApi, presupuestos)
        ListaPedidosPendientes = lista
        If PedidoPendienteSeleccionado <> 0 AndAlso Not lista.Any(Function(p) p.Numero = PedidoPendienteSeleccionado) Then
            PedidoPendienteSeleccionado = 0
        End If
        Return lista
    End Function

    ''' <summary>
    ''' Al marcar o desmarcar «¿Crear como Presupuesto?»: lo elegido era del otro tipo, así que se quita al momento (sin esperar a la
    ''' API) y, mientras llega la lista nueva, solo queda la opción de no ampliar.
    ''' </summary>
    Private Sub AlCambiarPresupuestoParaAmpliar()
        OnPropertyChanged(NameOf(TextoAmpliarEn))
        OnPropertyChanged(NameOf(TextoNoAmpliar))
        If PedidoPendienteSeleccionado <> 0 Then
            PedidoPendienteSeleccionado = 0
        End If
        If clienteSeleccionado Is Nothing Then
            Return
        End If
        ListaPedidosPendientes = PedidoPendientePlantilla.ParaAmpliar(Nothing, EsPresupuesto)
        RecargarListaParaAmpliar()
    End Sub

    Private Async Sub RecargarListaParaAmpliar()
        Await RecargarListaParaAmpliarAsync()
    End Sub

    ''' <summary>Nunca lanza: si la API falla, se dice y el desplegable se queda sin nada que ampliar. Friend para los tests.</summary>
    Friend Async Function RecargarListaParaAmpliarAsync() As Task
        If clienteSeleccionado Is Nothing Then
            Return
        End If
        Dim tipo As String = If(EsPresupuesto, "presupuestos", "pedidos")
        Try
            Await CargarListaParaAmpliarAsync(clienteSeleccionado.empresa, clienteSeleccionado.cliente, EsPresupuesto, forzar:=False)
        Catch ex As Exception
            dialogService.ShowError($"No se han podido leer los {tipo} pendientes del cliente para ampliarlos." & vbCrLf & ex.Message)
        End Try
    End Function
#End Region

    Private _cmdComprobarPendientes As RelayCommand
    Public Property cmdComprobarPendientes As RelayCommand
        Get
            Return _cmdComprobarPendientes
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdComprobarPendientes, value)
        End Set
    End Property
    Private Async Sub OnComprobarPendientes()
        Await ComprobarPendientesAsync()
    End Sub

    ''' <summary>
    ''' Novedad 735: si el cliente tiene pedidos pendientes y la plantilla está vacía (y no se está modificando ya un
    ''' pedido), se pregunta si se quiere modificar uno de ellos —así el cheque, los portes y Ganavisiones cuentan todo
    ''' el pedido, igual que «Modificar con plantilla»— o hacer uno nuevo. Si no, el aviso informativo de siempre.
    ''' </summary>
    Friend Async Function ComprobarPendientesAsync() As Task
        If IsNothing(clienteSeleccionado) Then
            Return
        End If

        Try
            Dim empresa As String = clienteSeleccionado.empresa
            ' Sugerencia 1693: la lista de «Ampliar en…» es del tipo que se está creando; el diálogo de pendientes, solo de pedidos
            Dim presupuestos As Boolean = EsPresupuesto
            Dim lista = Await CargarListaParaAmpliarAsync(empresa, clienteSeleccionado.cliente, presupuestos, forzar:=True)
            If presupuestos OrElse lista Is Nothing Then
                Return
            End If

            Dim todosLosPendientes = lista.Where(Function(f) f.Numero <> 0).GroupBy(Function(f) f.Numero).Select(Function(g) g.First()).ToList()
            If Not todosLosPendientes.Any() Then
                Return
            End If

            If Not PuedeOfrecerModificarPendiente() Then
                Dim textoMensaje As String = "Este cliente tiene otros pedidos pendientes." + vbCr + vbCr
                For Each p In todosLosPendientes
                    textoMensaje += p.Texto + vbCr
                Next
                textoMensaje += vbCr + "Por favor, revise que sea todo correcto."
                dialogService.ShowNotification("Pendientes", textoMensaje)
                Return
            End If

            ' Nesto#554 (sugerencia 775): las notas de entrega no se pueden modificar desde la plantilla, así que no se ofrecen
            Dim notasEntrega = todosLosPendientes.Where(Function(f) f.NotaEntrega).ToList()
            Dim pendientes = todosLosPendientes.Where(Function(f) Not f.NotaEntrega).ToList()
            If Not pendientes.Any() Then
                dialogService.ShowNotification("Pendientes", TextoAvisoSoloNotasEntrega(notasEntrega))
                Return
            End If

            Dim opciones As New List(Of OpcionPedidoPendiente)
            Dim mensaje As String
            If pendientes.Count = 1 Then
                mensaje = $"Este cliente tiene un pedido pendiente: {pendientes(0).Texto}. Si quiere añadirle productos, modifíquelo: así el cheque, los portes y Ganavisiones cuentan todo el pedido."
                opciones.Add(New OpcionPedidoPendiente With {.Numero = pendientes(0).Numero, .Texto = $"Modificar el pedido {pendientes(0).Numero}"})
            Else
                mensaje = $"Este cliente tiene {pendientes.Count} pedidos pendientes. Si quiere añadirle productos a uno de ellos, modifíquelo: así el cheque, los portes y Ganavisiones cuentan todo el pedido."
                For Each p In pendientes
                    opciones.Add(New OpcionPedidoPendiente With {.Numero = p.Numero, .Texto = $"Modificar el pedido {p.Texto}"})
                Next
            End If
            If notasEntrega.Any() Then
                mensaje += " " + TextoNotasEntregaAdemas(notasEntrega)
            End If
            opciones.Add(New OpcionPedidoPendiente With {.Numero = 0, .Texto = "Hacer un pedido nuevo"})

            Dim resultado As ResultadoDialogo = Await dialogService.ShowDialogAsync(ElegirPedidoPendienteDialogViewModel.NOMBRE, New ParametrosDialogo From {
                {ElegirPedidoPendienteDialogViewModel.PARAMETRO_MENSAJE, mensaje},
                {ElegirPedidoPendienteDialogViewModel.PARAMETRO_OPCIONES, opciones}
            })
            Dim elegido As Integer = 0
            If resultado IsNot Nothing AndAlso resultado.Result = ResultadoBoton.OK AndAlso resultado.Parameters IsNot Nothing AndAlso
                resultado.Parameters.ContainsKey(ElegirPedidoPendienteDialogViewModel.PARAMETRO_PEDIDO) Then
                elegido = resultado.Parameters.GetValue(Of Integer)(ElegirPedidoPendienteDialogViewModel.PARAMETRO_PEDIDO)
            End If

            If elegido <> 0 AndAlso pendientes.Any(Function(p) p.Numero = elegido) Then
                ' El mismo camino que «Modificar con plantilla» de la lista de pedidos (con su aviso de líneas albaranadas)
                Await CargarPedidoParaModificarAsync(empresa, elegido)
            End If
        Catch ex As Exception
            dialogService.ShowError("Se ha producido un error al comprobar los pedidos pendientes del cliente" + vbCrLf + ex.Message)
        End Try
    End Function

    ''' <summary>Novedad 735: solo se ofrece modificar un pendiente con la plantilla vacía y sin estar ya modificando un pedido.</summary>
    Private Function PuedeOfrecerModificarPendiente() As Boolean
        If NumeroPedidoEnEdicion.HasValue OrElse _cargandoDesdeBorrador Then
            Return False
        End If
        Dim lineas = If(ListaFiltrableProductos?.ListaOriginal Is Nothing, Nothing, listaProductosPedido)
        Dim hayLineas = lineas IsNot Nothing AndAlso lineas.Any()
        Return Not hayLineas AndAlso Not ListaRegalosSeleccionados.Any()
    End Function

    ''' <summary>Nesto#554: solo hay notas de entrega pendientes; aviso informativo, sin botón de modificar.</summary>
    Friend Shared Function TextoAvisoSoloNotasEntrega(notasEntrega As List(Of PedidoPendientePlantilla)) As String
        Dim numeros = String.Join(", ", notasEntrega.Select(Function(n) n.Numero.ToString()))
        If notasEntrega.Count = 1 Then
            Return $"Este cliente tiene una nota de entrega pendiente ({numeros}). Las notas de entrega no se pueden modificar desde la plantilla: se hará un pedido nuevo."
        End If
        Return $"Este cliente tiene {notasEntrega.Count} notas de entrega pendientes ({numeros}). Las notas de entrega no se pueden modificar desde la plantilla: se hará un pedido nuevo."
    End Function

    ''' <summary>Nesto#554: hay pedidos normales y, además, notas de entrega; estas se mencionan pero no se ofrecen.</summary>
    Friend Shared Function TextoNotasEntregaAdemas(notasEntrega As List(Of PedidoPendientePlantilla)) As String
        Dim numeros = String.Join(", ", notasEntrega.Select(Function(n) n.Numero.ToString()))
        If notasEntrega.Count = 1 Then
            Return $"Tiene además una nota de entrega pendiente ({numeros}), que no se puede modificar desde la plantilla."
        End If
        Return $"Tiene además {notasEntrega.Count} notas de entrega pendientes ({numeros}), que no se pueden modificar desde la plantilla."
    End Function

    Private _cmdCrearPedido As RelayCommand
    Public Property cmdCrearPedido As RelayCommand
        Get
            Return _cmdCrearPedido
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCrearPedido, value)
        End Set
    End Property
    Private Function CanCrearPedido() As Boolean
        ' Nesto#402: guard de clienteSeleccionado (mismo patrón de NRE que CanCargarClientesVendedor:
        ' los CanExecute se evalúan también con el VM a medio cargar o en teardown).
        Return Not IsNothing(clienteSeleccionado) AndAlso
            Not IsNothing(FormaPagoSeleccionada) AndAlso Not IsNothing(plazoPagoSeleccionado) AndAlso
            (Not String.IsNullOrEmpty(clienteSeleccionado.cifNif) OrElse String.IsNullOrEmpty(clienteSeleccionado.iva) OrElse EsPresupuesto)
    End Function
    ''' <summary>
    ''' Pedidos 932041 y 932042 (Bellsur, 30/11/26): dos pedidos iguales con 5 segundos de diferencia. El comando se ejecutó
    ''' dos veces mientras el servidor tardaba 12 segundos en crear el primero: nada impedía una segunda pulsación (o un Intro
    ''' sobre el botón) durante los avisos previos y la espera. Mientras haya una creación en marcha, la segunda no hace nada.
    ''' </summary>
    Private _creandoPedido As Boolean
    Private Async Sub OnCrearPedido()
        If _creandoPedido Then
            Return
        End If
        _creandoPedido = True
        Try
            Await CrearPedidoAsync()
        Finally
            _creandoPedido = False
        End Try
    End Sub

    ''' <summary>
    ''' Crea, modifica (Nesto#397) o amplía el pedido. Nesto#613: <paramref name="reintentoConModoDelPedido"/> es la
    ''' segunda vuelta tras un rechazo por picking: se graba con el modo que ya tiene el pedido para no perder las líneas.
    ''' </summary>
    Friend Async Function CrearPedidoAsync(Optional reintentoConModoDelPedido As Boolean = False) As Task

        If IsNothing(FormaPagoSeleccionada) OrElse IsNothing(plazoPagoSeleccionado) OrElse IsNothing(clienteSeleccionado) Then
            dialogService.ShowError("Compruebe que tiene seleccionados plazos y forma de pago, por favor.")
            Return
        End If

        ' Nesto#543: un pedido con cursos va con prepago, con evento y modalidad, y nunca ampliando otro pedido
        Dim errorCursos As String = ErrorCursosAlGuardar()
        If errorCursos IsNot Nothing Then
            dialogService.ShowError(errorCursos)
            Return
        End If

        ' Incidencia 1398: productos y formación juntos: la API separa la formación en otro pedido (serie CV); se avisa antes
        If HayProductosYFormacion Then
            dialogService.ShowNotification(TITULO_FORMACION, MENSAJE_FORMACION_APARTE)
        End If

        ' Nesto#612: antes de grabar se vuelve a mirar el cheque regalo. Si la casilla cambia sola (cheque recién
        ' generado o que ya no vale), no se graba sin que el vendedor lo vea.
        If Not reintentoConModoDelPedido AndAlso Await RefrescarChequeRegaloAsync() Then
            dialogService.ShowNotification("Cheque regalo", TextoCambioChequeAlGrabar())
            Return
        End If

        ' NestoAPI#593 (Ganavisiones): si los regalos no caben en los Ganavisiones del pedido, el servidor lo rechazaría con un
        ' «descuento no autorizado» que no explica nada; se avisa aquí con los números.
        If GanavisionesExcedidos Then
            dialogService.ShowError(MensajeGanavisionesExcedidos)
            Return
        End If

        delegacionUsuario = Await leerParametro(Parametros.Claves.DelegacionDefecto)
        ' Sugerencia 1261: solo al CREAR un pedido nuevo (Carlos 13/11/26): al modificar con plantilla o al ampliar un
        ' pedido pendiente se hace lo de siempre, aunque la casilla esté marcada. Se mira ya, antes de grabar (al grabar
        ' una modificación NumeroPedidoEnEdicion se vacía), y vale lo que tenga la casilla en este momento; si la
        ' preferencia aún no se había podido leer, se lee ahora para no meter una espera entre grabar y cerrar la pestaña.
        Dim esPedidoNuevo As Boolean = Not NumeroPedidoEnEdicion.HasValue AndAlso PedidoPendienteSeleccionado = 0
        If esPedidoNuevo AndAlso Not _mantenerPlantillaAbiertaCargada Then
            Await CargarMantenerPlantillaAbiertaAsync()
        End If
        Dim abrirPlantillaNueva As Boolean = esPedidoNuevo AndAlso MantenerPlantillaAbierta

        ' Sugerencia 1693: nunca un presupuesto en un pedido ni al revés (la casilla quita la elección al cambiar; esto es por si acaso)
        If Not NumeroPedidoEnEdicion.HasValue AndAlso PedidoPendienteSeleccionado <> 0 Then
            Dim elegido = ListaPedidosPendientes?.FirstOrDefault(Function(p) p IsNot Nothing AndAlso p.Numero = PedidoPendienteSeleccionado)
            Dim motivoTipo As String = PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(PedidoPendienteSeleccionado, EsPresupuesto, elegido, Nothing)
            If motivoTipo IsNot Nothing Then
                dialogService.ShowError(motivoTipo)
                Return
            End If
        End If

        If formaVentaSeleccionada = 1 Then
            formaVentaPedido = "DIR"
        ElseIf formaVentaSeleccionada = 2 Then
            formaVentaPedido = "TEL"
        Else
            If IsNothing(formaVentaOtrasSeleccionada) Then
                Return
            End If
            formaVentaPedido = formaVentaOtrasSeleccionada.numero
        End If

        If IsNothing(plazoPagoSeleccionado) AndAlso (IsNothing(direccionEntregaSeleccionada) OrElse IsNothing(direccionEntregaSeleccionada.plazosPago)) Then
            dialogService.ShowError("Este contacto no tiene plazos de pago asignados")
            Return
        End If

        ' Nesto#375: no permitir crear una oferta personalizada sin beneficio (la unidad de oferta
        ' al mismo precio o más cara que la de pago). Si todas las unidades van al mismo precio,
        ' deben meterse sin oferta (12 sin oferta en vez de 6+6 a precio completo).
        SincronizarListasAlEstado()
        For Each lineaOferta In Estado.LineasProducto
            If lineaOferta.ofertaPersonalizadaSinBeneficio Then
                dialogService.ShowError($"El producto {lineaOferta.producto?.Trim()} tiene una oferta personalizada que no aplica ningún descuento (la unidad de oferta sale al mismo precio o más cara que la de pago)." & vbCrLf &
                    "Si quieres todas las unidades al mismo precio, mételas como cantidad normal sin oferta.")
                Return
            End If
        Next

        ' Nesto#531 (NestoAPI#649): una muestra por encima de lo que hay en Algete en un pedido por ruta la
        ' rechaza la API. Se ofrece antes de grabar dejarlas en lo que hay; nunca sin confirmación.
        Dim muestrasSinStock = MuestrasPorEncimaDeAlgete(listaProductosPedido, direccionEntregaSeleccionada?.ruta, almacenSeleccionado?.Codigo, EsPresupuesto)
        If muestrasSinStock.Any() Then
            If Not dialogService.ShowConfirmationAnswer("Muestras sin stock en Algete", ConstruirOfertaAjustarMuestrasAlgete(muestrasSinStock)) Then
                Return
            End If
            AjustarMuestrasAAlgete(muestrasSinStock)
            For Each linea In muestrasSinStock
                cmdActualizarProductosPedido.Execute(linea)
            Next
            ActualizarTotales()
        End If

        ' Sugerencia 899: con cursos, ¿se le manda el correo al cliente? (la API lo adapta a la forma de pago)
        Dim enviarCorreoCursos As Boolean? = PreguntarCorreoCursos()
        If Not reintentoConModoDelPedido Then
            _eleccionCampanaSoloEnStock = Nothing ' NestoAPI#889: cada guardado nuevo vuelve a decidir
        End If

        estaOcupado = True
        Dim pedido As PedidoVentaDTO = PrepararPedido()
        pedido.ConfirmarFechaEntregaLejana = False ' NestoAPI#712: se pregunta si alguna línea va a más de 60 días
        pedido.EnviarCorreoCursos = enviarCorreoCursos
        Dim rechazoConPicking As ModoConPickingException = Nothing ' Nesto#489
        Dim modoGuardado As Byte? = Nothing
        Dim pedidoNuevoAmpliacion As Integer? = Nothing ' caso 931007: lo añadido ha ido a un pedido nuevo
        Dim mensajePedidoNuevoAmpliacion As String = Nothing

        Try

            Dim numPedido As String
            Dim respuestaCrear As RespuestaCrearPedidoPlantilla = Nothing ' Nesto#543

            If NumeroPedidoEnEdicion.HasValue Then
                ' Nesto#397: la plantilla está editando un pedido existente → PUT (modificar), no
                ' POST (crear). Las líneas llevan los ids originales (id=0 son nuevas y el PUT las
                ' crea; las ausentes las borra, protegiendo picking/albarán en el servidor).
                pedido.numero = NumeroPedidoEnEdicion.Value

                ' Las líneas con PICKING ya están preparadas en el almacén: no se pueden modificar
                ' ni quitar. Se valida contra el estado FRESCO del pedido (el almacén puede coger
                ' picking MIENTRAS se edita) para dar un mensaje claro antes del PUT.
                Dim estadoFresco = Await servicio.CargarPedidoParaPlantilla(clienteSeleccionado.empresa, NumeroPedidoEnEdicion.Value)
                If estadoFresco IsNot Nothing Then
                    modoGuardado = ModosServicio.Efectivo(estadoFresco.ModoServicio, estadoFresco.ServirJunto) ' Nesto#489
                    ' Nesto#613: sin cambio a propósito (o en el reintento), el modo que tiene grabado, tal cual
                    MandarModoDelPedidoExistente(pedido, estadoFresco.ModoServicio, estadoFresco.ServirJunto, forzar:=reintentoConModoDelPedido)
                End If
                Dim errorPicking As String = ComprobarLineasConPickingAntesDeGuardar(estadoFresco, pedido)
                If errorPicking IsNot Nothing Then
                    dialogService.ShowError(errorPicking)
                    Return
                End If
                ' Incidencia 1328: las líneas con picking viajan con la fecha que tenían (si no, el servidor lo toma por un aplazamiento)
                If FechaEntregaLineasConPicking.HayLineasConPicking(estadoFresco) Then
                    Await ConservarFechaLineasConPickingAsync(pedido, clienteSeleccionado.empresa, NumeroPedidoEnEdicion.Value)
                End If

                ' Black Friday 2026 (Carlos 24/11/26): al modificar, las preguntas de campaña solo si este guardado cambia algo que importa
                Dim originalCampana As PedidoVentaDTO = PedidoOriginalParaPreguntasCampana(estadoFresco)
                Dim preguntarStock As Boolean = ReglaPreguntasCampanaAlModificar.HayQuePreguntarStock(originalCampana, pedido)
                If Not reintentoConModoDelPedido AndAlso ReglaPreguntasCampanaAlModificar.HayQuePreguntarContado(originalCampana, pedido) Then
                    Await AvisoCondicionesCampana.PreguntarYAplicar(pedido,
                        Function() servicio.ConsultarAvisoCondicionesCampana(pedido),
                        Function(titulo, mensaje) dialogService.ShowConfirmationAsync(titulo, mensaje))
                End If
                If preguntarStock OrElse _eleccionCampanaSoloEnStock IsNot Nothing Then
                    Await PreguntarCampanaSoloEnStockAsync(pedido) ' NestoAPI#889
                End If

                Dim avisosModificacion As List(Of AvisoPedidoModel) = Nothing
                Dim modificarEx As ValidationException = Nothing
                Try
                    avisosModificacion = Await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, Function() servicioPedidosVenta.modificarPedido(pedido), AddressOf PreguntarFechaEntregaLejana,
                                                                                          AddressOf ElegirAmpliacionEnPreparacion, preguntarPorDefectoNo:=AddressOf PreguntarPorDefectoNo) ' NestoAPI#712, Nesto#567, caso 931007 y cobro de más (22/12/26)
                Catch ex As ModoConPickingException
                    rechazoConPicking = ex ' Nesto#489: se resuelve fuera del Catch (hay que esperar al diálogo)
                Catch ex As ValidationException
                    modificarEx = ex ' Sugerencia 1342: se pregunta fuera del Catch, como al crear
                End Try
                If rechazoConPicking IsNot Nothing Then
                    Exit Try ' no se ha guardado nada; se ofrece la solicitud a almacén después del Try
                End If
                If modificarEx IsNot Nothing Then
                    ' Sugerencia 1342 (Sancho, 18/11/26): al MODIFICAR con la plantilla el rechazo de la validación se enseñaba sin
                    ' más y nadie podía forzarlo (tampoco quien tiene permiso). Mismo criterio que al crear y que el detalle del pedido.
                    If Not Await PuedeOmitirValidacion(pedido) Then
                        ' 17/12/26: como al crear (Novedades 1258), quien no puede modificarlo «de todos modos» puede pedir autorización de
                        ' los cambios; el pedido sigue como estaba y la plantilla se queda con lo tecleado.
                        Select Case Await OfrecerPedirAutorizacionAsync(pedido, modificarEx.Message)
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.NoOfrecida
                                Throw modificarEx
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.Pedida, Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.YaPedida
                                Exit Try
                            Case Else
                                GuardarBorradorAutomatico(modificarEx.Message)
                                Exit Try
                        End Select
                    End If
                    Dim mensajeModificar As String = modificarEx.Message & vbCrLf & "¿Desea modificarlo de todos modos?"
                    If Not Await dialogService.ShowConfirmationAsync("Pedido no válido", mensajeModificar) Then
                        Throw modificarEx
                    End If
                    pedido.CreadoSinPasarValidacion = True
                    ' Reintento: si vuelve a fallar, la excepción la recoge el Catch exterior. Las confirmaciones ya dadas en el primer intento
                    ' (productos repetidos, inscripciones, borrar sin líneas) se conservan: no se vuelve a preguntar por ellas (11/12/26).
                    avisosModificacion = Await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, Function() servicioPedidosVenta.modificarPedido(pedido), AddressOf PreguntarFechaEntregaLejana,
                                                                                          AddressOf ElegirAmpliacionEnPreparacion, conservarConfirmaciones:=True,
                                                                                          preguntarPorDefectoNo:=AddressOf PreguntarPorDefectoNo)
                End If
                ' NestoAPI#538: se quedaba sin líneas y ha dicho que se borre: la API lo ha borrado. Como el borrado del detalle: se dice,
                ' se avisa a las listas y se cierra la plantilla (no hay pedido que abrir ni que cobrar).
                If pedido.PedidoBorradoEnServidor Then
                    TrasBorrarPedidoSinLineas(pedido.empresa, NumeroPedidoEnEdicion.Value)
                    Return
                End If
                ' Nesto#567 (NestoAPI#732): si ha dicho que sí a anular inscripciones, la API lo confirma en los avisos.
                For Each aviso In If(avisosModificacion, New List(Of AvisoPedidoModel)).Where(Function(a) a?.Tipo = AvisoPedidoModel.TIPO_INSCRIPCIONES_EVENTO_ANULADAS)
                    dialogService.ShowNotification("Inscripciones anuladas", aviso.Mensaje)
                Next
                ' 19/11/26 (caso 33895): el curso de un evento vendido a mano (se ha guardado igual)
                AvisoPedidoModel.MostrarCursosVendidosAMano(avisosModificacion, Sub(titulo, mensaje) dialogService.ShowNotification(titulo, mensaje))
                ' NestoAPI#926 (incidencia 1685): la API ha cambiado el modo de facturación por los plazos, o no ha quedado el que se pidió
                AvisoPedidoModel.MostrarModoFacturacion(avisosModificacion, dialogService)
                ' Caso 931007: lo añadido ha ido a un pedido nuevo, o se ha pedido a Almacén que lo meta en el envío de hoy
                pedidoNuevoAmpliacion = AmpliacionPedidoEnPreparacion.PedidoNuevo(avisosModificacion)
                mensajePedidoNuevoAmpliacion = avisosModificacion?.FirstOrDefault(Function(a) a?.Tipo = AmpliacionEnPreparacionPreguntando.TIPO_AVISO_PEDIDO_NUEVO)?.Mensaje
                For Each aviso In If(avisosModificacion, New List(Of AvisoPedidoModel)).Where(Function(a) a?.Tipo = AmpliacionEnPreparacionPreguntando.TIPO_AVISO_PEDIDO_A_ALMACEN)
                    dialogService.ShowNotification(AmpliacionPedidoEnPreparacion.TITULO, aviso.Mensaje)
                Next
                numPedido = NumeroPedidoEnEdicion.Value.ToString()
                NumeroPedidoEnEdicion = Nothing
                NotificarAvisoAdelantarFecha() ' caso 931892: ya no se modifica ningún pedido
                ' Refrescar ListaPedidosVenta (está suscrita, igual que tras modificar en DetallePedido)
                messenger.Send(New PedidoModificadoMensaje(pedido))
            ElseIf PedidoPendienteSeleccionado = 0 Then
                ' Feria online 11/26: con productos de una campaña al contado y sin ir al contado, se propone cambiar los plazos.
                ' Solo al crear (no al modificar ni al ampliar) y una vez por creación (el reintento de abajo no vuelve a preguntar).
                If Not reintentoConModoDelPedido Then
                    Await AvisoCondicionesCampana.PreguntarYAplicar(pedido,
                        Function() servicio.ConsultarAvisoCondicionesCampana(pedido),
                        Function(titulo, mensaje) dialogService.ShowConfirmationAsync(titulo, mensaje))
                End If
                Await PreguntarCampanaSoloEnStockAsync(pedido) ' NestoAPI#889 (en el reintento, la misma respuesta)
                Dim crearEx As Exception = Nothing
                Try
                    ' NestoAPI#712 y, 15/12/26, el resto al contado de un pedido «Por entregas» con plazos partidos
                    respuestaCrear = Await FechaEntregaLejanaException.GuardarPreguntando(pedido,
                        Function() RestoAlContadoException.GuardarPreguntando(pedido, Function() servicio.CrearPedido(pedido), AddressOf PreguntarFechaEntregaLejana),
                        AddressOf PreguntarFechaEntregaLejana)
                    numPedido = respuestaCrear?.Numero
                Catch ex As ValidationException
                    crearEx = ex
                End Try

                If crearEx IsNot Nothing Then
                    ' NestoAPI#501: el permiso también puede venir del parámetro de usuario, y leerlo
                    ' es asíncrono, así que la comprobación se hace aquí, fuera del Catch.
                    If Not Await PuedeOmitirValidacion(pedido) Then
                        ' Novedades 1258: quien no puede crearlo «de todos modos» puede pedir autorización con el borrador tal cual.
                        ' El aviso (con «Pedir autorización» y «Cerrar») sustituye al error de siempre; la plantilla se queda como estaba.
                        Select Case Await OfrecerPedirAutorizacionAsync(pedido, crearEx.Message)
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.NoOfrecida
                                Throw crearEx
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.Pedida, Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.YaPedida
                                Exit Try
                            Case Else
                                ' Ha cerrado o no se ha podido pedir: como antes, el borrador automático por si quiere recuperarlo
                                GuardarBorradorAutomatico(crearEx.Message)
                                Exit Try
                        End Select
                    End If

                    ' Ahora sí estamos fuera del Catch y podemos Await el diálogo
                    Dim mensaje As String = crearEx.Message & vbCrLf & "¿Desea crearlo de todos modos?"
                    Dim confirmar As Boolean = Await dialogService.ShowConfirmationAsync(TituloNoValido(pedido.Lineas IsNot Nothing AndAlso pedido.Lineas.Any(Function(l) l.estado = -3S)), mensaje)

                    If confirmar Then
                        pedido.CreadoSinPasarValidacion = True
                        ' Reintento (si vuelve a fallar, la excepción se propagará y será capturada por el Catch exterior)
                        ' 15/12/26: si ya aceptó el resto al contado en el primer intento, no se vuelve a preguntar
                        respuestaCrear = Await RestoAlContadoException.GuardarPreguntando(pedido, Function() servicio.CrearPedido(pedido), AddressOf PreguntarFechaEntregaLejana)
                        numPedido = respuestaCrear?.Numero
                    Else
                        ' El usuario no quiere forzar el pedido: relanzamos la excepción original para que la maneje el Catch exterior
                        Throw crearEx
                    End If
                End If
            Else
                ' Sugerencia 1693: el número elegido, fijo durante todo el guardado, y nunca un presupuesto en un pedido ni al revés:
                ' se mira lo que de verdad llevan las líneas que se mandan y las del pedido leído de la API.
                Dim pedidoAAmpliar As Integer = PedidoPendienteSeleccionado
                Dim creandoPresupuesto As Boolean = If(PedidoPendientePlantilla.EsPresupuestoPorLineas(pedido.Lineas?.Select(Function(l) l.estado)), EsPresupuesto)
                Dim tipoAmpliado As String = If(creandoPresupuesto, "presupuesto", "pedido")
                ' Issue #366: avisar si la ampliación lleva fechas de entrega que no coinciden con
                ' las del pedido existente, para que el usuario no mezcle fechas sin darse cuenta.
                Dim pedidoExistente As PedidoVentaDTO = Await servicioPedidosVenta.cargarPedido(clienteSeleccionado.empresa, pedidoAAmpliar)
                Dim motivoTipo As String = PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(pedidoAAmpliar, creandoPresupuesto,
                    ListaPedidosPendientes?.FirstOrDefault(Function(p) p IsNot Nothing AndAlso p.Numero = pedidoAAmpliar),
                    PedidoPendientePlantilla.EsPresupuestoPorLineas(pedidoExistente?.Lineas?.Select(Function(l) l.estado)))
                If motivoTipo IsNot Nothing Then
                    dialogService.ShowError(motivoTipo)
                    Return
                End If
                ' Nesto#613: la ampliación viaja con el modo del pedido que se amplía, salvo cambio a propósito del usuario
                If pedidoExistente IsNot Nothing Then
                    MandarModoDelPedidoExistente(pedido, pedidoExistente.modoServicio, pedidoExistente.servirJunto)
                End If
                Dim fechasExistente = pedidoExistente.Lineas.Where(Function(l) l.tipoLinea = 1).Select(Function(l) l.fechaEntrega)
                Dim fechasAmpliacion = pedido.Lineas.Where(Function(l) l.tipoLinea = 1).Select(Function(l) l.fechaEntrega)
                Dim conflicto = DetectarConflictoFechasUnion(pedidoAAmpliar, fechasExistente, fechasAmpliacion, creandoPresupuesto)
                If conflicto.HayConflicto Then
                    Dim unificar As Boolean = Await dialogService.ShowConfirmationAsync("Fechas de entrega distintas", conflicto.Mensaje)
                    If unificar Then
                        For Each linea In pedido.Lineas
                            linea.fechaEntrega = conflicto.FechaDestino
                        Next
                    End If
                End If

                ' Nesto#416: al ampliar un pedido existente también hay que ofrecer "¿de todas
                ' formas?" si falla la validación de precios/descuentos (antes solo se hacía al
                ' crear: el mismo vendedor veía la pregunta o un error seco según el cliente
                ' tuviera o no un pedido pendiente).
                Dim unirEx As Exception = Nothing
                Dim pedidoUnido As PedidoVentaDTO = Nothing
                Try
                    ' Caso 931007: si el pedido que se amplía está en preparación, se pregunta (pedido nuevo o pedírselo a Almacén) y se repite
                    pedidoUnido = Await AmpliacionEnPreparacionPreguntando.GuardarPreguntando(pedido,
                        Function() FechaEntregaLejanaException.GuardarPreguntando(pedido, Function() servicio.UnirPedidos(clienteSeleccionado.empresa, pedidoAAmpliar, pedido), AddressOf PreguntarFechaEntregaLejana),
                        AddressOf ElegirAmpliacionEnPreparacion) ' NestoAPI#712
                Catch ex As ValidationException
                    unirEx = ex
                End Try

                If unirEx IsNot Nothing Then
                    ' NestoAPI#501: igual que al crear, el permiso puede venir del parámetro.
                    If Not Await PuedeOmitirValidacion(pedido) Then
                        ' 17/12/26: quien no puede ampliarlo «de todos modos» puede pedir autorización: la API junta lo añadido con el
                        ' pedido como lo haría la unión y, si lo autorizan, lo guarda. El pedido sigue como estaba mientras tanto.
                        Select Case Await OfrecerPedirAutorizacionAsync(pedido, unirEx.Message, pedidoAAmpliar)
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.NoOfrecida
                                Throw unirEx
                            Case Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.Pedida, Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion.YaPedida
                                Exit Try
                            Case Else
                                GuardarBorradorAutomatico(unirEx.Message)
                                Exit Try
                        End Select
                    End If

                    Dim mensaje As String = unirEx.Message & vbCrLf & $"¿Desea ampliar el {tipoAmpliado} de todos modos?"
                    Dim confirmar As Boolean = Await dialogService.ShowConfirmationAsync(TituloNoValido(creandoPresupuesto), mensaje)

                    If confirmar Then
                        pedido.CreadoSinPasarValidacion = True
                        ' NestoAPI#324: el servidor propaga el flag de la ampliación al pedido original,
                        ' que es el que valida al persistir la unión.
                        pedidoUnido = Await servicio.UnirPedidos(clienteSeleccionado.empresa, pedidoAAmpliar, pedido)
                    Else
                        Throw unirEx
                    End If
                End If

                numPedido = pedidoUnido.numero.ToString
                ' Caso 931007: lo ampliado ha ido a un pedido nuevo (UnirPedidos devuelve el original con su número y el aviso)
                If pedidoUnido.PedidoNuevoAmpliacion.HasValue Then
                    pedidoNuevoAmpliacion = pedidoUnido.PedidoNuevoAmpliacion
                    mensajePedidoNuevoAmpliacion = $"El pedido {pedidoUnido.numero} ya estaba en preparación: lo ampliado va en el pedido nuevo " &
                        $"{pedidoUnido.PedidoNuevoAmpliacion.Value}, con sus propios portes."
                End If
            End If

            If MandarCobroTarjeta Then
                Dim pedidoCreado As PedidoVentaDTO = Await servicioPedidosVenta.cargarPedido(pedido.empresa, numPedido)
                ' Nesto#505: el saldo a favor solo se descuenta si el usuario lo ha marcado expresamente
                Dim descontado As Decimal = SaldoAFavorCliente.SaldoADescontar(SaldoAFavor, DescontarSaldoAFavor, clienteSeleccionado.cliente)
                Dim importeEnlace As Decimal = SaldoAFavorCliente.ImporteDelEnlace(pedidoCreado.Total, descontado)
                If importeEnlace <= 0 Then
                    dialogService.ShowNotification("Cobro tarjeta", "El saldo a favor del cliente cubre el pedido entero: no se ha mandado enlace de pago." & vbCrLf &
                                                   "Recuerda aplicar ese saldo al pedido en el extracto.")
                Else
                    Dim respuestaEnlace = Await servicio.EnviarCobroTarjeta(CobroTarjetaCorreo, CobroTarjetaMovil, importeEnlace, numPedido, pedido.empresa, clienteSeleccionado.cliente)
                    Dim enlace As String = respuestaEnlace?.UrlPaginaPago
                    ' NestoAPI#849: el pedido no se ha podido asociar al enlace (se ha creado igual): aviso, no error
                    Dim avisoEnlace As String = respuestaEnlace?.TextoAviso
                    If String.IsNullOrEmpty(enlace) AndAlso Not String.IsNullOrEmpty(avisoEnlace) Then
                        dialogService.ShowNotification("Cobro tarjeta", "Enlace de pago creado." & vbCrLf & vbCrLf & "Aviso: " & avisoEnlace)
                    End If
                    If Not String.IsNullOrEmpty(enlace) Then
                        Clipboard.SetText(enlace)
                        Dim aviso As String = "Enlace de pago copiado al portapapeles:" & vbCrLf & enlace
                        If descontado > 0 Then
                            aviso &= vbCrLf & vbCrLf & String.Format(Globalization.CultureInfo.GetCultureInfo("es-ES"),
                                "El enlace sale por {0:C2}: el pedido son {1:C2} y se han descontado {2:C2} del saldo a favor. Recuerda aplicar ese saldo al pedido en el extracto.",
                                importeEnlace, pedidoCreado.Total, descontado)
                        End If
                        If Not String.IsNullOrEmpty(avisoEnlace) Then
                            aviso &= vbCrLf & vbCrLf & "Aviso: " & avisoEnlace
                        End If
                        dialogService.ShowNotification("Cobro tarjeta", aviso)
                    End If
                End If
            End If

            ' Sugerencia 864 (Paloma): con transferencia (PRE o CONTADO), los datos para que el cliente la haga, como el enlace
            If CopiarDatosTransferencia Then
                Await CopiarDatosTransferenciaAlTerminarAsync(pedido.empresa, numPedido)
            End If

            ' Nesto#543: si la API ha separado los cursos en otro pedido (serie CV), se dice
            AvisarPedidosAdicionales(respuestaCrear)
            ' 19/11/26 (caso 33895): el curso de un evento vendido a mano en el pedido (se ha creado igual)
            AvisoPedidoModel.MostrarCursosVendidosAMano(respuestaCrear?.AvisosGrabacion, Sub(titulo, mensaje) dialogService.ShowNotification(titulo, mensaje))

            ' Issue #135: Crear etiqueta de recogida si se marcó
            If RecogerProducto Then
                Try
                    ' NestoAPI#494 (28/09/26): agencia 0 = la elige el comparador de la API (modo envío + retorno)
                    Await servicioPedidosVenta.CrearEtiquetaPendiente(clienteSeleccionado.empresa, CInt(numPedido), 0, 1)
                Catch ex As Exception
                    dialogService.ShowError("El pedido se creó correctamente, pero no se pudo crear la etiqueta de recogida: " & ex.Message)
                End Try
            End If

            ' Nesto#474: si el pedido nace de un borrador cargado, preguntar si se borra (nunca en silencio:
            ' un borrador puede ser una base que se reutiliza cada semana).
            OfrecerBorrarBorradorDeOrigen(numPedido, _borradorEnRestauracion)

            ' Issue #286: Limpiar borrador en restauración ya que el pedido se creó exitosamente
            _borradorEnRestauracion = Nothing
            _borradorRestauradoEnFormasVenta = False

            ' Nesto#640: con la casilla «Ofrecer el pago a plazos…» marcada y el pedido YA grabado, se abre el diálogo del
            ' pago a plazos de ese pedido (o se dice por qué no se puede). Antes de abrir el pedido, para que su pestaña
            ' nazca ya con el estado de la solicitud. No lanza.
            Await OfrecerPagoAPlazosAlTerminarAsync(clienteSeleccionado.empresa, numPedido, esPedidoNuevo)

            ' Cerramos la ventana
            navegacion.CerrarVistaActiva("MainRegion")

            ' Sugerencia 1261 (Lidia): con la casilla «Dejar una plantilla nueva abierta…» (parámetro
            ' PlantillaMantenerAbierta), queda una plantilla lista para el siguiente cliente. Es una plantilla NUEVA (la
            ' misma navegación del menú), no esta vaciada a mano: así no puede quedar ningún resto del pedido que se acaba
            ' de grabar (cliente, líneas, pago, borrador, cheque…). El pedido se abre DESPUÉS, así que es el que queda
            ' delante: que lo vea y lo cierre si quiere (Carlos 13/11/26).
            If abrirPlantillaNueva Then
                navegacion.RequestNavigate("MainRegion", "PlantillaVentaView")
            End If

            ' Abrimos el pedido. Sugerencia 1677: nuevo, modificado o ampliado, en la pestaña «Pedidos» que ya esté abierta sin nada
            ' sin guardar (si no hay ninguna, en una nueva, como antes), leído de la API tal como ha quedado.
            abridorPedidos.AbrirRecienGrabado(clienteSeleccionado.empresa, numPedido)
            ' Caso 931007: y, si lo añadido ha ido a un pedido nuevo, se dice con su número y se ofrece abrirlo también
            If pedidoNuevoAmpliacion.HasValue Then
                Await AmpliacionPedidoEnPreparacion.OfrecerAbrirAsync(dialogService, abridorPedidos, clienteSeleccionado.empresa,
                                                                     pedidoNuevoAmpliacion.Value, mensajePedidoNuevoAmpliacion)
            End If
        Catch ex As GuardadoCanceladoPorFechaEntregaException
            ' NestoAPI#712: ha dicho que la fecha de entrega no es correcta; se queda en la plantilla para corregirla
            ' (y NestoAPI#538: ha dicho que no borre el pedido que se queda sin líneas; la plantilla sigue como estaba)
        Catch ex As PedidoSinLineasException
            ' NestoAPI#538: se queda sin líneas y no se puede borrar (o la API no ha podido): su mensaje tal cual. No se ha guardado
            ' nada y no es un error de red: sin borrador automático.
            dialogService.ShowError(ex.Message)
        Catch ex As ProductosRepetidosException
            ' 11/12/26: productos repetidos que la API no deja confirmar: su mensaje tal cual, sin borrador automático.
            dialogService.ShowError(ex.Message)
        Catch ex As RestoAlContadoException
            ' 15/12/26: resto al contado que la API no deja aceptar: su mensaje tal cual, sin borrador automático.
            dialogService.ShowError(ex.Message)
        Catch ex As CobroSuperaTotalException
            ' 22/12/26: cobro de más que la API no deja confirmar: su mensaje tal cual, sin borrador automático.
            dialogService.ShowError(ex.Message)
        Catch ex As ModoServicioNoPermitidoException
            ' NestoAPI#518: el stock cambió y el modo ya no vale; se enseña el mensaje y se preselecciona el que sí.
            dialogService.ShowError(ex.Message)
            If ex.ModoSugerido.HasValue Then
                CambiarAModoValido(ex.ModoSugerido.Value, Nothing)
            End If
        Catch ex As Exception
            ' Nesto#493 / NestoAPI#542: un modo de facturación no permitido llega como 400 de texto (sin código): se
            ' enseña tal cual y se vuelve a preguntar qué modos valen, para que el combo deshabilite el que no.
            dialogService.ShowError(ex.Message)
            VolverAPedirModoFacturacion()

            ' Issue #286: Guardar borrador automáticamente en caso de error
            ' Esto permite recuperar el pedido si hay un error de red o del servidor
            GuardarBorradorAutomatico(ex.Message)
        Finally
            estaOcupado = False
            RestoAlContadoException.OlvidarAceptacion(pedido) ' 15/12/26: la aceptación valía solo para este guardado
        End Try

        If rechazoConPicking IsNot Nothing Then
            Await ResolverModoConPickingAsync(rechazoConPicking, pedido.empresa, pedido.numero,
                ModosServicio.Efectivo(pedido.modoServicio, pedido.servirJunto), modoGuardado)
            ' Nesto#613: conteste lo que conteste a la pregunta de almacén, las líneas (y el cheque) no se pierden: se
            ' vuelve a grabar con el modo que ya tiene el pedido. Una sola vez.
            If modoGuardado.HasValue AndAlso Not reintentoConModoDelPedido AndAlso NumeroPedidoEnEdicion.HasValue Then
                _modoCambiadoAPropositoEnPedidoBase = False
                Await CrearPedidoAsync(reintentoConModoDelPedido:=True)
            End If
        End If
    End Function

    ''' <summary>
    ''' NestoAPI#538: la API ha borrado el pedido que se modificaba con la plantilla porque se quedaba sin líneas. Lo mismo que el
    ''' borrado del detalle del pedido: se dice, se avisa a las listas (lo quitan y cierran su detalle) y se cierra la plantilla.
    ''' </summary>
    Friend Sub TrasBorrarPedidoSinLineas(empresa As String, numero As Integer)
        NumeroPedidoEnEdicion = Nothing
        NotificarAvisoAdelantarFecha() ' caso 931892: ya no se modifica ningún pedido
        dialogService.ShowNotification(PedidoSinLineasException.TITULO, $"Se ha borrado el pedido {numero}: se había quedado sin líneas.")
        messenger.Send(New PedidoBorradoMensaje(empresa?.Trim(), numero))
        navegacion.CerrarVistaActiva("MainRegion")
    End Sub

    ''' <summary>Nesto#612: por qué no se ha grabado todavía cuando la casilla del cheque cambia sola al grabar.</summary>
    Private Function TextoCambioChequeAlGrabar() As String
        If UsarChequeRegalo Then
            Return $"El cliente tiene disponible un cheque regalo de {Nesto.Infrastructure.Models.ReglasChequeRegalo.Euros(ChequeRegalo.Importe)} y se ha marcado «Usar el cheque regalo». " &
                "Revise el total y vuelva a pulsar para grabar el pedido."
        End If
        Return "El cheque regalo del cliente ya no se puede usar y se ha quitado del pedido. Revise el total y vuelva a pulsar para grabar el pedido."
    End Function

    ''' <summary>NestoAPI#712: «La fecha de entrega de las líneas es el miércoles 27/10/2027 (dentro de 365 días). ¿Es correcta?»</summary>
    Private Function PreguntarFechaEntregaLejana(titulo As String, mensaje As String) As Task(Of Boolean)
        Return dialogService.ShowConfirmationAsync(titulo, mensaje)
    End Function

    ''' <summary>22/12/26: las preguntas con consecuencias (lo cobrado que sobra con el cambio), con «No» como botón por defecto.</summary>
    Private Function PreguntarPorDefectoNo(titulo As String, mensaje As String) As Task(Of Boolean)
        Return Task.FromResult(dialogService.ShowConfirmationAnswer(titulo, mensaje, True))
    End Function

    ''' <summary>Caso 931007: el pedido que se modifica o amplía está en preparación: pedido nuevo con lo añadido, pedírselo a Almacén o cancelar.</summary>
    Friend Function ElegirAmpliacionEnPreparacion(rechazo As PedidoEnPreparacionException) As String
        Return AmpliacionPedidoEnPreparacion.Elegir(dialogService, rechazo)
    End Function

    ''' <summary>
    ''' Nesto#489 / NestoAPI#533: al modificar un pedido desde la plantilla, la API no deja cambiar el modo porque ya
    ''' tiene picking. No se ha guardado nada: se vuelve al modo guardado y se ofrece pedirle el cambio a almacén.
    ''' </summary>
    Friend Async Function ResolverModoConPickingAsync(ex As ModoConPickingException, empresa As String, numero As Integer,
                                                      modoDeseado As Byte, modoGuardado As Byte?) As Task
        If modoGuardado.HasValue Then
            Dim anterior As Byte = ModoServicio
            _restaurandoModoGuardado = True
            Try
                ModoServicio = modoGuardado.Value
            Finally
                _restaurandoModoGuardado = False
            End Try
            ' Nesto#525: nada de cambiar en silencio; además del diálogo, el aviso queda junto al selector.
            If anterior <> ModoServicio Then
                AvisoModoServicio = $"El pedido ya tiene picking: no se ha podido cambiar a «{ModosServicio.Nombre(anterior)}» y se queda en «{ModosServicio.Nombre(ModoServicio)}»."
            End If
        End If
        Await SolicitudCambioModoAlmacen.OfrecerAsync(dialogService, servicioPedidosVenta, empresa, numero, modoDeseado, ex.Message)
    End Function

    ''' <summary>Novedades 1258: para las pruebas; sin él, el del contenedor (módulo Cliente).</summary>
    Friend Property ServicioAutorizacionesPedido As Nesto.Modulos.Cliente.IServicioAutorizacionesPedido

    ''' <summary>
    ''' Novedades 1258: el aviso de validación con «Pedir autorización» (solo para quien no puede crearlo de todos modos). Sin servicio
    ''' devuelve NoOfrecida y no enseña nada.
    ''' </summary>
    Friend Function OfrecerPedirAutorizacionAsync(pedido As PedidoVentaDTO, mensajeValidacion As String, Optional ampliarPedido As Integer? = Nothing) As Task(Of Nesto.Modulos.Cliente.ResultadoOfrecerAutorizacion)
        Dim servicioAutorizaciones As Nesto.Modulos.Cliente.IServicioAutorizacionesPedido = ServicioAutorizacionesPedido
        If servicioAutorizaciones Is Nothing Then
            Try
                servicioAutorizaciones = Contenedor.Actual?.Resolver(Of Nesto.Modulos.Cliente.IServicioAutorizacionesPedido)()
            Catch
                servicioAutorizaciones = Nothing
            End Try
        End If
        ' 17/12/26: con el número del pedido (modificar) o la ampliación, la solicitud es de cambios en ese pedido
        Return New Nesto.Modulos.Cliente.SolicitudAutorizacionPedido(servicioAutorizaciones, dialogService).OfrecerAsync(pedido, mensajeValidacion, ampliarPedido)
    End Function

    ''' <summary>
    ''' Nesto#416: ¿este usuario puede saltarse la validación de precios/descuentos?
    ''' - Dirección o Almacén: siempre.
    ''' - Tiendas: solo si TODAS las líneas están en su almacén.
    ''' Se comparte entre crear pedido y ampliar (unir) para que la pregunta "¿de todas formas?"
    ''' se ofrezca exactamente a los mismos usuarios en los dos flujos.
    ''' </summary>
    ''' <summary>
    ''' NestoAPI#501: el criterio completo (grupos de Windows MÁS el parámetro de usuario) vive en
    ''' PermisosValidacionPedido, compartido con DetallePedidoViewModel, para que no se vuelvan a
    ''' separar. Hasta hoy aquí solo se miraban los grupos y a quien tenía el parámetro no se le
    ''' llegaba a ofrecer la pregunta.
    ''' </summary>
    Private Function PuedeOmitirValidacion(pedido As PedidoVentaDTO) As Task(Of Boolean)
        Return PermisosValidacionPedido.PuedeOmitirValidacion(
            configuracion,
            Constantes.Empresas.EMPRESA_DEFECTO,
            Function() pedido.Lineas.All(Function(l) l.almacen = almacenRutaUsuario))
    End Function

    ''' <summary>
    ''' Nesto#397: las líneas con PICKING ya están preparadas en el almacén y no se pueden
    ''' modificar ni quitar desde la plantilla (si se cambiara, lo enviado no coincidiría con lo
    ''' facturado). Compara el estado FRESCO del pedido (ParaPlantilla) con el DTO que se va a
    ''' enviar por PUT: toda línea original con picking debe seguir presente (mismo id) con la
    ''' misma cantidad, precio y descuento. Función pura para poder testearla.
    ''' Devuelve Nothing si todo está intacto, o el mensaje de error.
    ''' </summary>
    Public Shared Function ValidarLineasConPicking(estadoFresco As PedidoParaPlantillaModel, pedido As PedidoVentaDTO) As String
        Return PrimeraLineaConPickingAlterada(estadoFresco, pedido)?.Mensaje
    End Function

    ''' <summary>Novedad 750: la línea con picking que falta o ha cambiado en el DTO, para el mensaje y para ELMAH.</summary>
    Public Class LineaConPickingAlterada
        Public Property Mensaje As String
        Public Property Producto As String
        Public Property IdLinea As Integer
    End Class

    ''' <summary>
    ''' NestoAPI#889: el pedido tal como está guardado, en forma de PedidoVentaDTO, para <see cref="ReglaPreguntasCampanaAlModificar"/>
    ''' (forma y plazos de pago y, por Nº de orden, la cantidad de la línea de pago, la de oferta y los regalos). Nothing si no se sabe.
    ''' </summary>
    Friend Shared Function PedidoOriginalParaPreguntasCampana(estadoFresco As PedidoParaPlantillaModel) As PedidoVentaDTO
        If estadoFresco Is Nothing Then
            Return Nothing
        End If
        Dim original As New PedidoVentaDTO With {
            .formaPago = estadoFresco.FormaPago,
            .plazosPago = estadoFresco.PlazosPago,
            .Lineas = New List(Of LineaPedidoVentaDTO)
        }
        For Each linea In If(estadoFresco.Lineas, New List(Of LineaParaPlantillaModel))
            If linea.IdLineaPago > 0 Then
                original.Lineas.Add(New LineaPedidoVentaDTO With {.id = linea.IdLineaPago, .Producto = linea.Producto, .Cantidad = linea.Cantidad, .tipoLinea = 1})
            End If
            If linea.IdLineaOferta.HasValue AndAlso linea.IdLineaOferta.Value > 0 Then
                original.Lineas.Add(New LineaPedidoVentaDTO With {.id = linea.IdLineaOferta.Value, .Producto = linea.Producto, .Cantidad = linea.CantidadOferta, .tipoLinea = 1})
            End If
        Next
        For Each regalo In If(estadoFresco.Regalos, New List(Of RegaloParaPlantillaModel))
            If regalo.IdLinea > 0 Then
                original.Lineas.Add(New LineaPedidoVentaDTO With {.id = regalo.IdLinea, .Producto = regalo.Producto, .Cantidad = regalo.Cantidad, .tipoLinea = 1})
            End If
        Next
        Return original
    End Function

    ''' <summary>NestoAPI#889: la respuesta a «solo en stock» de este guardado, para que el reintento (modo con picking) no pregunte otra vez.</summary>
    Private _eleccionCampanaSoloEnStock As String

    ''' <summary>
    ''' NestoAPI#889 (Black Friday 2026, Carlos 24/11/26): pregunta «solo en stock» si la API lo pide (Sí → QuitarDescuento, No →
    ''' MantenerDescuento). En un reintento del mismo guardado se reutiliza la respuesta. Si la consulta falla, no se pregunta.
    ''' </summary>
    Private Async Function PreguntarCampanaSoloEnStockAsync(pedido As PedidoVentaDTO) As Task
        pedido.CampanaSoloEnStock = _eleccionCampanaSoloEnStock
        Await AvisoCampanaSoloEnStock.PreguntarYAplicar(pedido,
            Function() servicio.ConsultarAvisoCampanaSoloEnStock(pedido),
            Function(titulo, mensaje) dialogService.ShowConfirmationAsync(titulo, mensaje))
        _eleccionCampanaSoloEnStock = pedido.CampanaSoloEnStock
    End Function

    Friend Shared Function PrimeraLineaConPickingAlterada(estadoFresco As PedidoParaPlantillaModel, pedido As PedidoVentaDTO) As LineaConPickingAlterada
        If estadoFresco Is Nothing OrElse pedido Is Nothing Then
            Return Nothing
        End If

        For Each lineaOriginal In If(estadoFresco.Lineas, New List(Of LineaParaPlantillaModel))
            If lineaOriginal.PagoTienePicking Then
                Dim errorLinea = ComprobarLineaConPickingIntacta(pedido, lineaOriginal.IdLineaPago, lineaOriginal.Producto,
                    lineaOriginal.Cantidad, lineaOriginal.Precio, lineaOriginal.Descuento)
                If errorLinea IsNot Nothing Then Return Alterada(errorLinea, lineaOriginal.Producto, lineaOriginal.IdLineaPago)
            End If
            If lineaOriginal.OfertaTienePicking AndAlso lineaOriginal.IdLineaOferta.HasValue Then
                Dim precioOferta As Decimal = If(lineaOriginal.PersonalizarOferta, lineaOriginal.PrecioOferta, 0D)
                Dim descuentoOferta As Decimal = If(lineaOriginal.PersonalizarOferta, lineaOriginal.DescuentoOferta, 0D)
                Dim errorLinea = ComprobarLineaConPickingIntacta(pedido, lineaOriginal.IdLineaOferta.Value, lineaOriginal.Producto,
                    lineaOriginal.CantidadOferta, precioOferta, descuentoOferta)
                If errorLinea IsNot Nothing Then Return Alterada(errorLinea, lineaOriginal.Producto, lineaOriginal.IdLineaOferta.Value)
            End If
        Next

        For Each regalo In If(estadoFresco.Regalos, New List(Of RegaloParaPlantillaModel))
            If regalo.TienePicking Then
                ' En los regalos solo importa la cantidad (el precio/descuento se regeneran igual).
                Dim errorLinea = ComprobarLineaConPickingIntacta(pedido, regalo.IdLinea, regalo.Producto,
                    regalo.Cantidad, Nothing, Nothing)
                If errorLinea IsNot Nothing Then Return Alterada(errorLinea, regalo.Producto, regalo.IdLinea)
            End If
        Next

        Return Nothing
    End Function

    Private Shared Function Alterada(mensaje As String, producto As String, idLinea As Integer) As LineaConPickingAlterada
        Return New LineaConPickingAlterada With {.Mensaje = mensaje, .Producto = producto?.Trim(), .IdLinea = idLinea}
    End Function

    ''' <summary>
    ''' Novedad 750: valida las líneas con picking antes del PUT y, si la plantilla bloquea el guardado,
    ''' lo deja en ELMAH (POST api/Errores): como Nesto corta antes del PUT, si no, no queda rastro ni en
    ''' ELMAH ni en Modificaciones. Lleva el pedido, el producto y el id de la línea que falta o ha
    ''' cambiado, y los ids que sí lleva el DTO. Devuelve el mensaje para el usuario (Nothing si vale).
    ''' </summary>
    Friend Function ComprobarLineasConPickingAntesDeGuardar(estadoFresco As PedidoParaPlantillaModel, pedido As PedidoVentaDTO) As String
        Dim alterada = PrimeraLineaConPickingAlterada(estadoFresco, pedido)
        If alterada Is Nothing Then
            Return Nothing
        End If
        Try
            Dim registro = If(ServicioRegistroErrores, Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)())
            If registro IsNot Nothing Then
                Dim idsDto As String = String.Join(", ", If(pedido.Lineas, New List(Of LineaPedidoVentaDTO)).Select(Function(l) $"{l.id} ({l.Producto?.Trim()} x{l.Cantidad})"))
                Dim contexto As String = $"Plantilla de ventas, modificar el pedido {pedido.numero}: no deja guardar por una línea con picking. " &
                    $"Producto {alterada.Producto}, línea {alterada.IdLinea}. Ids que lleva el DTO: {String.Join(", ", If(pedido.Lineas, New List(Of LineaPedidoVentaDTO)).Select(Function(l) l.id))}. " &
                    $"Detalle: {idsDto}"
                Dim excepcion As New InvalidOperationException($"Pedido {pedido.numero}: {alterada.Mensaje} (línea {alterada.IdLinea})")
                Dim unused = registro.RegistrarErrorAsync(excepcion, contexto)
            End If
        Catch
            ' El registro nunca debe impedir enseñar el aviso
        End Try
        Return alterada.Mensaje
    End Function

    ''' <summary>
    ''' Incidencia 1328: ParaPlantilla no trae la fecha de cada línea, así que, solo si el pedido tiene líneas con picking,
    ''' se lee el pedido (GET api/PedidosVenta) y las líneas existentes con picking se mandan con su fecha de entrega
    ''' (<see cref="FechaEntregaLineasConPicking.ConservarFechaOriginal"/>). Si no se puede leer, se guarda como antes
    ''' (con la fecha de la plantilla) y queda en ELMAH.
    ''' </summary>
    Friend Async Function ConservarFechaLineasConPickingAsync(pedido As PedidoVentaDTO, empresa As String, numero As Integer) As Task
        Try
            Dim original As PedidoVentaDTO = Await servicioPedidosVenta.cargarPedido(empresa, numero)
            Dim unused = FechaEntregaLineasConPicking.ConservarFechaOriginal(pedido, original)
        Catch ex As Exception
            Try
                Dim registro = If(ServicioRegistroErrores, Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)())
                If registro IsNot Nothing Then
                    Dim sinEsperar = registro.RegistrarErrorAsync(ex, $"Plantilla de ventas, modificar el pedido {numero}: no se han podido leer las fechas de las líneas con picking (incidencia 1328); van con la fecha de la plantilla.")
                End If
            Catch
                ' El registro nunca debe impedir guardar
            End Try
        End Try
    End Function

    ''' <summary>Novedad 750: registro de errores en ELMAH (sustituible en los tests; si no, el del contenedor).</summary>
    Friend Property ServicioRegistroErrores As IServicioRegistroErrores

    ''' <summary>Novedad 750: se ha intentado cambiar una línea con picking; el cambio no se hace y se avisa en el momento.</summary>
    Private Sub OnIntentoCambiarLineaConPicking(sender As Object, e As EventArgs)
        Dim linea = TryCast(sender, LineaPlantillaVenta)
        dialogService.ShowNotification($"La línea del producto {linea?.producto?.Trim()} ya tiene picking en el almacén: no se puede cambiar ni quitar desde la plantilla. Sí puede añadir productos nuevos al pedido.")
    End Sub

    Private Shared Function ComprobarLineaConPickingIntacta(pedido As PedidoVentaDTO, idLinea As Integer,
            producto As String, cantidad As Integer, precio As Decimal?, descuento As Decimal?) As String
        Dim lineaEnviada = pedido.Lineas.FirstOrDefault(Function(l) l.id = idLinea)
        If lineaEnviada Is Nothing Then
            Return $"La línea del producto {producto?.Trim()} ya tiene picking en el almacén y no se puede quitar desde la plantilla."
        End If
        Dim cambiada As Boolean = lineaEnviada.Cantidad <> cantidad OrElse
            (precio.HasValue AndAlso lineaEnviada.PrecioUnitario <> precio.Value) OrElse
            (descuento.HasValue AndAlso lineaEnviada.DescuentoLinea <> descuento.Value)
        If cambiada Then
            Return $"La línea del producto {producto?.Trim()} ya tiene picking en el almacén y no se puede modificar desde la plantilla (debe quedarse con su cantidad y precio originales)."
        End If
        Return Nothing
    End Function

    ''' <summary>
    ''' Issue #366: comprueba si la ampliación lleva fechas de entrega que no coinciden con ninguna
    ''' del pedido existente al que se va a unir. Función pura (sin estado del VM) para poder testearla.
    ''' </summary>
    ''' <param name="numeroPedidoExistente">Número del pedido pendiente al que se ampliará.</param>
    ''' <param name="fechasExistente">Fechas de entrega de las líneas del pedido existente.</param>
    ''' <param name="fechasAmpliacion">Fechas de entrega de las líneas de la ampliación.</param>
    Public Shared Function DetectarConflictoFechasUnion(
            numeroPedidoExistente As Integer,
            fechasExistente As IEnumerable(Of Date),
            fechasAmpliacion As IEnumerable(Of Date),
            Optional esPresupuesto As Boolean = False) As ConflictoFechasUnionResultado

        Dim existentes = If(fechasExistente, Enumerable.Empty(Of Date)()).Distinct().OrderBy(Function(f) f).ToList()
        Dim ampliacion = If(fechasAmpliacion, Enumerable.Empty(Of Date)()).Distinct().OrderBy(Function(f) f).ToList()

        ' Sin fechas en el pedido existente no hay nada con qué comparar.
        If existentes.Count = 0 Then
            Return New ConflictoFechasUnionResultado With {.HayConflicto = False}
        End If

        Dim noCoinciden = ampliacion.Where(Function(f) Not existentes.Contains(f)).ToList()
        If noCoinciden.Count = 0 Then
            Return New ConflictoFechasUnionResultado With {.HayConflicto = False}
        End If

        ' Al unificar, alineamos a la fecha más temprana del pedido existente.
        Dim fechaDestino = existentes.First()
        Dim fechaDestinoTxt = fechaDestino.ToString("d")
        Dim noCoincidenTxt = String.Join(", ", noCoinciden.Select(Function(f) f.ToString("d")))
        Dim opciones = vbCrLf & $"(Sí: poner todas las líneas para el {fechaDestinoTxt} / No: dejar cada línea con su fecha)"

        Dim tipo As String = If(esPresupuesto, "presupuesto", "pedido") ' Sugerencia 1693
        Dim mensaje As String
        If existentes.Count = 1 Then
            mensaje = $"Todas las líneas del {tipo} {numeroPedidoExistente} tienen fecha de entrega para el {fechaDestinoTxt}, pero hay líneas para el {noCoincidenTxt} en la ampliación. ¿Desea poner todas para el {fechaDestinoTxt}?" & opciones
        Else
            Dim existentesTxt = String.Join(", ", existentes.Select(Function(f) f.ToString("d")))
            mensaje = $"El {tipo} {numeroPedidoExistente} tiene líneas con fechas de entrega {existentesTxt} y la ampliación añade líneas para el {noCoincidenTxt}, que no coinciden. ¿Desea poner las líneas de la ampliación para el {fechaDestinoTxt}?" & opciones
        End If

        Return New ConflictoFechasUnionResultado With {
            .HayConflicto = True,
            .FechaDestino = fechaDestino,
            .Mensaje = mensaje
        }
    End Function

    ''' <summary>Sugerencia 1693: el título de la pregunta «¿de todos modos?» cuando no pasa la validación.</summary>
    Friend Shared Function TituloNoValido(esPresupuesto As Boolean) As String
        Return If(esPresupuesto, "Presupuesto no válido", "Pedido no válido")
    End Function

    Private _noAmpliarPedidoCommand As RelayCommand
    Public Property NoAmpliarPedidoCommand As RelayCommand
        Get
            Return _noAmpliarPedidoCommand
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_noAmpliarPedidoCommand, value)
        End Set
    End Property
    Private Function CanNoAmpliarPedido() As Boolean
        Return PedidoPendienteSeleccionado <> 0
    End Function
    Private Sub OnNoAmpliarPedido()
        PedidoPendienteSeleccionado = 0
    End Sub

    Private _copiarClientePortapapelesCommand As RelayCommand
    Public Property CopiarClientePortapapelesCommand As RelayCommand
        Get
            Return _copiarClientePortapapelesCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_copiarClientePortapapelesCommand, value)
        End Set
    End Property
    Private Sub OnCopiarClientePortapapeles()
        Dim html As New StringBuilder()
        Dim unused2 = html.Append(Constantes.Formatos.HTML_CLIENTE_P_TAG)
        Dim unused1 = html.Append(clienteSeleccionado.ToString.Replace(vbCr, "<br/>"))
        Dim unused = html.Append("</p>")
        ClipboardHelper.CopyToClipboard(html.ToString, clienteSeleccionado.ToString)
        dialogService.ShowNotification("Datos del cliente copiados al portapapeles")
    End Sub

    Private _mostrarGanavisionesCommand As RelayCommand
    Public Property MostrarGanavisionesCommand As RelayCommand
        Get
            Return _mostrarGanavisionesCommand
        End Get
        Set(value As RelayCommand)
            Dim unused = SetProperty(_mostrarGanavisionesCommand, value)
        End Set
    End Property
    Private Function CanMostrarGanavisiones() As Boolean
        Return True
    End Function
    Private Sub OnMostrarGanavisiones()
        If IsNothing(ListaProductosGanavisiones) Then
            Try
                Dim lista = servicio.CargarProductosBonificables(clienteSeleccionado.cliente, LineasPedidoSinCursos) ' Nesto#543: sin cursos
                ListaProductosGanavisiones = New ObservableCollection(Of IFiltrableItem)(lista)
            Catch ex As Exception
                dialogService.ShowError("No se han podido cargar los Ganavisiones")
            End Try
        End If
    End Sub



    ''' <summary>
    ''' Issue #287: Refactorizado para usar Estado.ToPedidoVentaDTO().
    ''' Sincroniza las listas al Estado, llama a ToPedidoVentaDTO, y añade campos de contexto.
    ''' </summary>
    Friend Function PrepararPedido() As PedidoVentaDTO
        almacenRutaUsuario = almacenSeleccionado.Codigo

        ' Sincronizar listas de productos y regalos al Estado
        SincronizarListasAlEstado()

        ' Usar Estado.ToPedidoVentaDTO() para crear el pedido base
        Dim pedido = Estado.ToPedidoVentaDTO(
            formaVentaPedido,
            AddressOf cogerSiguienteOferta,
            AddressOf CalcularSerie
        )

        ' Añadir campos de contexto que no están en Estado
        pedido.Usuario = configuracion.usuario

        ' Issue #159: propagar flag elegido por el vendedor para no cobrar la comisión de reembolso
        pedido.NoCobrarComisionReembolso = _noCobrarComisionReembolso

        ' Nesto#503 (NestoAPI#571): solo si el usuario tocó «Recoge en tienda»; la API pone la ruta y quita portes y comisión
        pedido.RecogeEnTienda = RecogeEnTiendaParaGuardar
        pedido.RecogeEnTiendaTocado = pedido.RecogeEnTienda.HasValue

        ' Manejar ccc condicionalmente según forma de pago
        If IsNothing(FormaPagoSeleccionada) OrElse Not FormaPagoSeleccionada.cccObligatorio Then
            pedido.ccc = Nothing
        End If

        AnadirLineaChequeRegalo(pedido) ' NestoAPI#593 (c5)
        AnadirLineaCupon(pedido) ' Nesto#518

        ' Nesto#537: la API enlaza la sesión de «Puede ofrecer» con el pedido (qué sugerencias entraron)
        pedido.IdSesionSugerencias = IdSesionSugerencias

        ' NestoAPI#704 (caso 929152): la API registra si el modo de servicio lo eligió el vendedor o venía puesto
        pedido.OrigenModoServicio = CalcularOrigenModoServicio()
        pedido.ModoServicioSugerido = If(_sugerenciaModoServicio Is Nothing, Nothing, CType(_sugerenciaModoServicio.Modo, Byte?))

        ' Añadir Usuario y delegacion a cada línea
        For Each linea In pedido.Lineas
            linea.Usuario = configuracion.usuario
            linea.delegacion = delegacionUsuario
        Next

        Return pedido
    End Function

    ''' <summary>
    ''' NestoAPI#704: de dónde sale el modo de servicio con el que se graba. «Corregido» si el vendedor eligió uno y
    ''' Nesto lo cambió avisando (Nesto#484 o rechazo del servidor); «Usuario» si eligió y se respeta; «Sugerido» si
    ''' no eligió nada y el modo es el que sugirió el servidor; «PorDefecto» en el resto (parámetro del usuario).
    ''' </summary>
    Friend Function CalcularOrigenModoServicio() As String
        If _modoServicioElegidoPorUsuario Then
            Return If(HayAvisoModoServicio, OrigenesModoServicio.CORREGIDO, OrigenesModoServicio.USUARIO)
        End If
        If _sugerenciaModoServicio IsNot Nothing AndAlso ModoServicio = _sugerenciaModoServicio.Modo Then
            Return OrigenesModoServicio.SUGERIDO
        End If
        Return OrigenesModoServicio.POR_DEFECTO
    End Function

    ''' <summary>
    ''' Sincroniza al Estado lo que el usuario ha tocado en la pantalla: las listas de productos
    ''' y regalos, y los dos checkboxes que NO bindean contra Estado.
    '''
    ''' MariaJose 21/08/26: desmarcaba "Servir junto" en la plantilla, la pantalla lo mostraba
    ''' desmarcado, pero el pedido (y el borrador) salían con servirJunto=True. Los checkboxes
    ''' "Servir junto" y "Mantener junto" bindean contra direccionEntregaSeleccionada, mientras
    ''' que ToPedidoVentaDTO() y el borrador leen Estado.ServirJunto/MantenerJunto, que solo se
    ''' rellenaban al SELECCIONAR la dirección. Desmarcar despues no llegaba nunca al Estado.
    ''' CrearBorradorDesdeEstadoActual ya traía MantenerJunto a mano, pero PrepararPedido no
    ''' traía ninguno de los dos: por eso el pedido de verdad tambien salía mal.
    ''' Se sincronizan aquí, que es el único punto por el que pasan las dos rutas.
    ''' </summary>
    Friend Sub SincronizarListasAlEstado()
        ' Sincronizar productos
        Estado.LineasProducto = New List(Of LineaPlantillaVenta)
        If listaProductosPedido IsNot Nothing Then
            For Each linea In listaProductosPedido.Where(Function(p) p.cantidad <> 0 OrElse p.cantidadOferta <> 0)
                Estado.LineasProducto.Add(linea)
            Next
        End If

        ' Sincronizar regalos (Ganavisiones)
        Estado.LineasRegalo = New List(Of LineaRegalo)
        If ListaProductosBonificables IsNot Nothing Then
            For Each regalo In ListaProductosBonificables.Where(Function(r) r.cantidad > 0)
                Estado.LineasRegalo.Add(regalo)
            Next
        End If

        ' Servir junto todavía se lee de direccionEntregaSeleccionada; Mantener junto ya no (Nesto#493): vive en
        ' Estado, coherente con el combo «Facturación».
        If direccionEntregaSeleccionada IsNot Nothing Then
            Estado.ServirJunto = direccionEntregaSeleccionada.servirJunto
        End If
        ' Nesto#476: el modo efectivo (coherente con servirJunto) es lo que viaja en el DTO y al borrador
        Estado.ModoServicio = ModoServicio
        ' NestoAPI#688 (lección de Nesto#449: lo que se toca en pantalla tiene que llegar al Estado): la plantilla
        ' monta el pedido entero, así que la casilla viaja siempre que se enseña.
        Estado.ServirPendienteAlHaberStock = ServirPendienteAlHaberStock.ValorParaGuardar(modoFacturacionCambiado:=True)
    End Sub

    ''' <summary>
    ''' Nesto#476: al restaurar un borrador, el modo guardado manda sobre el servirJunto de la ficha
    ''' (un borrador anterior al modo trae Nothing y entonces se queda lo que ya restauró servirJunto).
    ''' </summary>
    Private Sub RestaurarModoServicio(modo As Byte?)
        If Not modo.HasValue OrElse direccionEntregaSeleccionada Is Nothing Then
            Return
        End If
        Estado.ModoServicio = modo
        Estado.ServirJunto = ModosServicio.EsTodoJunto(modo.Value)
        direccionEntregaSeleccionada.servirJunto = Estado.ServirJunto
        ' Nesto#483: lo guardado en el borrador es una eleccion, no un defecto: la sugerencia no lo pisa.
        _modoServicioElegidoPorUsuario = True
        OnPropertyChanged(NameOf(ModoServicio))
    End Sub

    Private Function CalcularSerie() As String
        Dim estadosValidos = {Constantes.Clientes.ESTADO_DISTRIBUIDOR, Constantes.Clientes.ESTADO_DISTRIBUIDOR_NO_VISITABLE}
        Return If(estadosValidos.Contains(clienteSeleccionado.estado) AndAlso listaProductosPedido.Where(Function(l) l.precio <> 0 AndAlso l.descuento <> 1 AndAlso l.descuentoProducto <> 1).All(Function(l) l.familia = Constantes.Familias.UNION_LASER_NOMBRE),
            Constantes.Series.UNION_LASER,
            If(estadosValidos.Contains(clienteSeleccionado.estado) AndAlso listaProductosPedido.Where(Function(l) l.precio <> 0 AndAlso l.descuento <> 1 AndAlso l.descuentoProducto <> 1).All(Function(l) l.familia = Constantes.Familias.EVA_VISNU_NOMBRE),
            Constantes.Series.EVA_VISNU,
            Constantes.Series.SERIE_DEFECTO))
    End Function


    Private _cmdInsertarProducto As RelayCommand(Of Object)
    Public Property cmdInsertarProducto As RelayCommand(Of Object)
        Get
            Return _cmdInsertarProducto
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdInsertarProducto, value)
        End Set
    End Property
    Private Function CanInsertarProducto(arg As Object) As Boolean
        Return True
    End Function
    Private Sub OnInsertarProducto(arg As Object)
        ' Solo insertamos si es un producto que no está en listaProductosOrigina
        If IsNothing(arg) OrElse Not IsNothing(ListaFiltrableProductos.ListaOriginal.Where(Function(p) CType(p, LineaPlantillaVenta).producto = arg.producto).FirstOrDefault) Then
            Return
        End If
        'arg.cantidadVendida = arg.cantidad + arg.cantidadOferta
        ListaFiltrableProductos.ListaOriginal.Add(arg)
        ActualizarTotales()
    End Sub

    Private _cmdCalcularSePuedeServirPorGlovo As RelayCommand

    Public Property cmdCalcularSePuedeServirPorGlovo As RelayCommand
        Get
            Return _cmdCalcularSePuedeServirPorGlovo
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCalcularSePuedeServirPorGlovo, value)
        End Set
    End Property
    Private Async Sub OnCalcularSePuedeServirPorGlovo()
        If PaginaActual?.Name <> PAGINA_FINALIZAR Then
            Return
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            estaOcupado = True
            Dim response As HttpResponseMessage

            Dim pedido As PedidoVentaDTO = PrepararPedido()
            QuitarLineasCurso(pedido) ' Nesto#543: los cursos no se envían

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")

            Try
                response = Await client.PostAsync("PedidosVenta/SePuedeServirPorAgencia", content)


                If response.IsSuccessStatusCode Then
                    Dim respuestaString As String = Await response.Content.ReadAsStringAsync()
                    RespuestaGlovo = JsonConvert.DeserializeObject(Of RespuestaAgencia)(respuestaString)
                    If Not IsNothing(RespuestaGlovo) Then
                        SePuedeServirConGlovo = RespuestaGlovo.CondicionesPagoValidas
                        SePodriaServirConGlovoEnPrepago = True
                        DireccionGoogleMaps = RespuestaGlovo.DireccionFormateada
                        PortesGlovo = RespuestaGlovo.Coste
                        AlmacenEntregaUrgente = RespuestaGlovo.Almacen
                    Else
                        SePuedeServirConGlovo = False
                        SePodriaServirConGlovoEnPrepago = False
                        DireccionGoogleMaps = String.Empty
                        PortesGlovo = 0
                        AlmacenEntregaUrgente = String.Empty
                    End If
                Else
                    Dim respuestaError = response.Content.ReadAsStringAsync().Result
                    Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)
                    ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                    Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)
                    dialogService.ShowError(contenido)
                End If
            Catch ex As Exception
                dialogService.ShowError(ex.Message)
            Finally
                estaOcupado = False
            End Try

        End Using
    End Sub

#End Region

#Region "Funciones Auxiliares"

    Private Function cogerSiguienteOferta() As Integer
        ultimaOferta += 1
        Return ultimaOferta
    End Function

    Private Async Function leerParametro(v As String) As Task(Of String)
        Dim empresa As String = "1"
        If Not IsNothing(clienteSeleccionado) Then
            empresa = clienteSeleccionado.empresa
        End If

        Return Await configuracion.leerParametro(empresa, v)
    End Function

    Public Const TEXTO_MANTENER_PLANTILLA_ABIERTA As String = "Dejar una plantilla nueva abierta al grabar el pedido"
    Public Const AYUDA_MANTENER_PLANTILLA_ABIERTA As String = "Al grabar el pedido se abre otra plantilla vacía para seguir con el siguiente cliente. Es una preferencia suya: solo cambia en su usuario. No se aplica al modificar ni al ampliar un pedido."
    Public Const AVISO_MANTENER_PLANTILLA_ABIERTA_NO_GUARDADA As String = "No se ha podido guardar esta preferencia. Inténtelo de nuevo más tarde, por favor."

    Private _mantenerPlantillaAbierta As Boolean
    ' True cuando la casilla ya dice lo que quiere el usuario: se ha leído su parámetro o la ha tocado él
    Private _mantenerPlantillaAbiertaCargada As Boolean

    ''' <summary>
    ''' Sugerencia 1261: la casilla del paso Finalizar. Refleja el parámetro PlantillaMantenerAbierta del usuario
    ''' (siempre de la empresa por defecto; marcada solo con «1»: sin fila, con otro valor o si no se puede leer, no) y,
    ''' al marcarla o desmarcarla, lo guarda para ESE usuario. Si no se puede guardar, vuelve a como estaba y se avisa
    ''' debajo de la casilla (sin diálogo): nunca impide grabar el pedido.
    ''' </summary>
    Public Property MantenerPlantillaAbierta As Boolean
        Get
            Return _mantenerPlantillaAbierta
        End Get
        Set(value As Boolean)
            If _mantenerPlantillaAbierta = value Then
                Return
            End If
            Dim anterior As Boolean = _mantenerPlantillaAbierta
            _mantenerPlantillaAbierta = value
            _mantenerPlantillaAbiertaCargada = True
            OnPropertyChanged()
            TareaGuardarMantenerPlantillaAbierta = GuardarMantenerPlantillaAbiertaAsync(anterior, value)
        End Set
    End Property

    ''' <summary>El último guardado de la casilla, para poder esperarlo en los tests.</summary>
    Friend Property TareaGuardarMantenerPlantillaAbierta As Task = Task.CompletedTask

    Private _avisoMantenerPlantillaAbierta As String
    ''' <summary>Aviso discreto bajo la casilla cuando la preferencia no se ha podido guardar.</summary>
    Public Property AvisoMantenerPlantillaAbierta As String
        Get
            Return _avisoMantenerPlantillaAbierta
        End Get
        Private Set(value As String)
            If _avisoMantenerPlantillaAbierta <> value Then
                _avisoMantenerPlantillaAbierta = value
                OnPropertyChanged()
                OnPropertyChanged(NameOf(HayAvisoMantenerPlantillaAbierta))
            End If
        End Set
    End Property

    Public ReadOnly Property HayAvisoMantenerPlantillaAbierta As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AvisoMantenerPlantillaAbierta)
        End Get
    End Property

    Public ReadOnly Property TextoMantenerPlantillaAbierta As String
        Get
            Return TEXTO_MANTENER_PLANTILLA_ABIERTA
        End Get
    End Property

    Public ReadOnly Property AyudaMantenerPlantillaAbierta As String
        Get
            Return AYUDA_MANTENER_PLANTILLA_ABIERTA
        End Get
    End Property

    ''' <summary>
    ''' Lee el parámetro del usuario (sin fila propia, la API da el de «(defecto)») y pone la casilla SIN guardar nada.
    ''' Si no se puede leer, la casilla se queda como está y se volverá a intentar al grabar. Si el usuario ya la ha
    ''' tocado mientras se leía, manda lo que ha puesto él.
    ''' </summary>
    Friend Async Function CargarMantenerPlantillaAbiertaAsync() As Task
        Dim valor As String
        Try
            valor = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PlantillaMantenerAbierta)
        Catch ex As Exception
            Return
        End Try
        If _mantenerPlantillaAbiertaCargada Then
            Return
        End If
        _mantenerPlantillaAbiertaCargada = True
        Dim marcada As Boolean = valor?.Trim() = "1"
        If _mantenerPlantillaAbierta <> marcada Then
            _mantenerPlantillaAbierta = marcada
            OnPropertyChanged(NameOf(MantenerPlantillaAbierta))
        End If
    End Function

    Private Async Function GuardarMantenerPlantillaAbiertaAsync(anterior As Boolean, nuevo As Boolean) As Task
        Try
            ' IConfiguracion.GuardarParametro lo guarda en la fila del usuario de Windows que tiene abierto Nesto
            Await configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PlantillaMantenerAbierta, If(nuevo, "1", "0"))
            If _mantenerPlantillaAbierta = nuevo Then
                AvisoMantenerPlantillaAbierta = Nothing
            End If
        Catch ex As Exception
            ' Solo se deshace si la casilla sigue como la dejó este cambio (puede haberla vuelto a tocar entretanto)
            If _mantenerPlantillaAbierta = nuevo Then
                _mantenerPlantillaAbierta = anterior
                OnPropertyChanged(NameOf(MantenerPlantillaAbierta))
            End If
            AvisoMantenerPlantillaAbierta = AVISO_MANTENER_PLANTILLA_ABIERTA_NO_GUARDADA
        End Try
    End Function

#Region "Nesto#537 (épica NestoAPI#669): productos que puede ofrecer"

    ' Nesto#544: la cinta «Puede ofrecer» (lógica y vista) es común con el rapport: CintaSugerenciasProductosViewModel y
    ' CintaSugerenciasProductosView, en ControlesUsuario. Aquí solo queda lo que es de la plantilla: qué se manda (cliente,
    ' contacto, vendedor y carrito), cómo entra en el pedido «✓ Añadir» y cuándo se pregunta (carrito, cliente o contacto).
    ' Lo de abajo son atajos a la cinta con los nombres de siempre (los usan los tests y PrepararPedido).
    Friend Const MAXIMO_SUGERENCIAS_PRODUCTOS As Integer = ControlesUsuario.SugerenciasProductos.CintaSugerenciasProductosViewModel.MAXIMO_SUGERENCIAS

    Private _cintaSugerencias As ControlesUsuario.SugerenciasProductos.CintaSugerenciasProductosViewModel

    ''' <summary>La cinta «Puede ofrecer» (su DataContext en la vista).</summary>
    Public ReadOnly Property CintaSugerencias As ControlesUsuario.SugerenciasProductos.CintaSugerenciasProductosViewModel
        Get
            Return _cintaSugerencias
        End Get
    End Property

    Private Sub CrearCintaSugerencias(configuracion As IConfiguracion)
        _cintaSugerencias = New ControlesUsuario.SugerenciasProductos.CintaSugerenciasProductosViewModel(
            AddressOf PeticionSugerenciasProductos, AddressOf CarritoSugerenciasProductos,
            Function() leerParametro(Parametros.Claves.Vendedor), configuracion, AddressOf AnadirLineaSugeridaAsync)
    End Sub

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioSugerenciasProductos As Nesto.Infrastructure.Services.IServicioSugerenciasProductos
        Get
            Return _cintaSugerencias.Servicio
        End Get
        Set(value As Nesto.Infrastructure.Services.IServicioSugerenciasProductos)
            _cintaSugerencias.Servicio = value
        End Set
    End Property

    ''' <summary>Las fichas de «Puede ofrecer» (3, como mucho 4), en el orden de sus huecos.</summary>
    Public ReadOnly Property SugerenciasProductos As ObservableCollection(Of Nesto.Infrastructure.Models.SugerenciaProductoDTO)
        Get
            Return _cintaSugerencias.Sugerencias
        End Get
    End Property

    Public ReadOnly Property HaySugerenciasProductos As Boolean
        Get
            Return _cintaSugerencias.HaySugerencias
        End Get
    End Property

    ''' <summary>La sesión de sugerencias de esta plantilla (la crea la API en la primera respuesta). Va en el pedido al grabar.</summary>
    Public Property IdSesionSugerencias As Guid?
        Get
            Return _cintaSugerencias.IdSesion
        End Get
        Set(value As Guid?)
            _cintaSugerencias.IdSesion = value
        End Set
    End Property

    Public ReadOnly Property AnadirSugerenciaProductoCommand As RelayCommand(Of Nesto.Infrastructure.Models.SugerenciaProductoDTO)
        Get
            Return _cintaSugerencias.AnadirCommand
        End Get
    End Property

    Public ReadOnly Property RechazarSugerenciaProductoCommand As RelayCommand(Of Nesto.Infrastructure.Models.SugerenciaProductoDTO)
        Get
            Return _cintaSugerencias.RechazarCommand
        End Get
    End Property

    ''' <summary>«🚫 Quitar»: no se lo ofrezco (sé que no lo quiere o no se lo puedo vender). Sale otra en su lugar.</summary>
    Public ReadOnly Property QuitarSugerenciaProductoCommand As RelayCommand(Of Nesto.Infrastructure.Models.SugerenciaProductoDTO)
        Get
            Return _cintaSugerencias.QuitarCommand
        End Get
    End Property

    Public ReadOnly Property PlegarSugerenciasProductosCommand As RelayCommand
        Get
            Return _cintaSugerencias.PlegarCommand
        End Get
    End Property

    ''' <summary>La franja plegada deja solo la cabecera. Se recuerda por usuario (parámetro SugerenciasPlantillaPlegadas).</summary>
    Public Property SugerenciasProductosPlegadas As Boolean
        Get
            Return _cintaSugerencias.Plegadas
        End Get
        Set(value As Boolean)
            _cintaSugerencias.Plegadas = value
        End Set
    End Property

    Public ReadOnly Property SugerenciasProductosDesplegadas As Boolean
        Get
            Return _cintaSugerencias.Desplegadas
        End Get
    End Property

    Public ReadOnly Property TextoPlegarSugerenciasProductos As String
        Get
            Return _cintaSugerencias.TextoPlegar
        End Get
    End Property

    ''' <summary>Cuántas veces se ha preguntado de verdad a la API (para los tests).</summary>
    Friend ReadOnly Property PeticionesSugerenciasProductosEnviadas As Integer
        Get
            Return _cintaSugerencias.PeticionesEnviadas
        End Get
    End Property

    Private Sub PedirSugerenciasProductosConDebounce()
        _cintaSugerencias.Programar()
    End Sub

    ''' <summary>
    ''' Con otro cliente, lo de antes no vale: sesión nueva, panel vacío y se vuelve a preguntar. Volver a elegir el mismo
    ''' cliente no reinicia nada (las fichas no bailan).
    ''' </summary>
    Friend Sub ReiniciarSugerenciasProductosSiCambiaElCliente(value As ClienteJson)
        _cintaSugerencias.ReiniciarSiCambiaElCliente(If(value Is Nothing, Nothing, $"{value.empresa?.Trim()}|{value.cliente?.Trim()}"))
    End Sub

    ''' <summary>Friend para pedirlas a mano en los tests sin esperar al reloj. Los fallos no se propagan.</summary>
    Friend Function RefrescarSugerenciasProductos() As Task
        Return _cintaSugerencias.RefrescarAsync()
    End Function

    ''' <summary>Lo que se manda a Calcular, o Nothing si todavía no hay cliente.</summary>
    Friend Function PeticionSugerenciasProductos() As Nesto.Infrastructure.Models.CalcularSugerenciasProductosDTO
        If clienteSeleccionado Is Nothing OrElse String.IsNullOrWhiteSpace(clienteSeleccionado.cliente) Then
            Return Nothing
        End If
        Return New Nesto.Infrastructure.Models.CalcularSugerenciasProductosDTO With {
            .Empresa = clienteSeleccionado.empresa?.Trim(),
            .Cliente = clienteSeleccionado.cliente.Trim(),
            .Contacto = If(String.IsNullOrWhiteSpace(Estado.Contacto), clienteSeleccionado.contacto, Estado.Contacto)?.Trim(),
            .Vendedor = vendedorUsuario?.Trim(),
            .IdSesion = IdSesionSugerencias,
            .Productos = CarritoSugerenciasProductos()
        }
    End Function

    ''' <summary>
    ''' Solo lo que cambia la respuesta: cliente, contacto y QUÉ productos hay (no cuántos). Cambiar una cantidad no vuelve a
    ''' preguntar; meter o quitar un producto, sí. La sesión no entra: si no, la propia respuesta provocaría otra petición.
    ''' </summary>
    Friend Shared Function HuellaSugerenciasProductos(peticion As Nesto.Infrastructure.Models.CalcularSugerenciasProductosDTO) As String
        Return ControlesUsuario.SugerenciasProductos.CintaSugerenciasProductosViewModel.Huella(peticion)
    End Function

    ''' <summary>Las líneas del pedido como las quiere la API: producto → unidades (las de oferta incluidas).</summary>
    Friend Function CarritoSugerenciasProductos() As List(Of Nesto.Infrastructure.Models.ProductoCarritoSugerenciaDTO)
        Dim lineas As List(Of LineaPlantillaVenta) = LineasPedidoSinCursos ' Nesto#543: sin cursos
        If lineas.Count = 0 Then
            Return New List(Of Nesto.Infrastructure.Models.ProductoCarritoSugerenciaDTO)
        End If
        Return lineas.Where(Function(l) Not String.IsNullOrWhiteSpace(l.producto)).
            GroupBy(Function(l) l.producto.Trim(), StringComparer.OrdinalIgnoreCase).
            Select(Function(g) New Nesto.Infrastructure.Models.ProductoCarritoSugerenciaDTO With {
                .Producto = g.Key,
                .Cantidad = g.Sum(Function(l) l.cantidad + l.cantidadOferta)
            }).
            ToList()
    End Function

    ''' <summary>
    ''' Pone las fichas que manda la API, en el orden de sus huecos, sin las que ya estén en el carrito (por si se ha metido
    ''' a mano mientras se preguntaba). Si son las mismas que ya se ven, no se toca nada.
    ''' </summary>
    Friend Sub AplicarSugerenciasProductos(sugerencias As IEnumerable(Of Nesto.Infrastructure.Models.SugerenciaProductoDTO))
        _cintaSugerencias.Aplicar(sugerencias)
    End Sub

    ''' <summary>
    ''' «✓ Añadir»: el producto entra en el pedido con 1 unidad (editable como cualquier línea), por la misma ruta que si lo
    ''' tecleara el vendedor (precio, stock y sustituciones igual). La ficha sale del panel, se apunta «Anadido» y, como el
    ''' carrito ha cambiado, su hueco se rellena al volver a preguntar.
    ''' </summary>
    Friend Function AnadirSugerenciaProductoAsync(sugerencia As Nesto.Infrastructure.Models.SugerenciaProductoDTO) As Task
        Return _cintaSugerencias.AnadirAsync(sugerencia)
    End Function

    ''' <summary>
    ''' Lo que hace la plantilla con «✓ Añadir» (la cinta pone el resto): busca la línea, le pone 1 unidad si no tenía y la
    ''' mete en el pedido. True si ha entrado. Si no se encuentra o falla, se le dice al vendedor (de usted).
    ''' </summary>
    Private Async Function AnadirLineaSugeridaAsync(sugerencia As Nesto.Infrastructure.Models.SugerenciaProductoDTO) As Task(Of Boolean)
        If sugerencia Is Nothing OrElse clienteSeleccionado Is Nothing Then
            Return False
        End If
        Try
            Dim linea As LineaPlantillaVenta = Await BuscarLineaParaAnadirAsync(sugerencia.Producto)
            If IsNothing(linea) Then
                dialogService.ShowError($"No se ha encontrado el producto {sugerencia.Producto?.Trim()}. Búsquelo a mano, por favor.")
                Return False
            End If
            If linea.cantidad + linea.cantidadOferta <= 0 Then
                linea.cantidad = 1
            End If
            cmdActualizarProductosPedido.Execute(linea)
            ActualizarTotales()
            Return True
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido añadir el producto sugerido: {ex.Message}")
            Return False
        End Try
    End Function

    ''' <summary>
    ''' «✗ No le interesa»: se apunta el rechazo y la sustituta que manda la API ocupa el mismo hueco. Si no hay sustituta
    ''' (o la API no contesta), la ficha simplemente se va.
    ''' </summary>
    Friend Function RechazarSugerenciaProductoAsync(sugerencia As Nesto.Infrastructure.Models.SugerenciaProductoDTO) As Task
        Return _cintaSugerencias.RechazarAsync(sugerencia)
    End Function

    ''' <summary>
    ''' «🚫 Quitar» (no se lo ofrezco: sé que no lo quiere o no se lo puedo vender): igual que «✗ No le interesa» en pantalla
    ''' (sale otra en su hueco y no se le vuelve a sugerir a este cliente en 60 días), pero la API lo registra aparte
    ''' («DescartadoVendedor»): no es un rechazo del cliente.
    ''' </summary>
    Friend Function QuitarSugerenciaProductoAsync(sugerencia As Nesto.Infrastructure.Models.SugerenciaProductoDTO) As Task
        Return _cintaSugerencias.QuitarAsync(sugerencia)
    End Function

#End Region

#Region "NestoAPI#593 (c5): cheque regalo"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioChequesRegalo As Nesto.Infrastructure.Services.IServicioChequesRegalo

    ''' <summary>El cheque regalo del cliente seleccionado (nada si no tiene, si la campaña está apagada o si la API falla).</summary>
    Public ReadOnly Property ChequeRegalo As New Nesto.Infrastructure.Models.ChequeRegaloVista()

    Private _versionChequeRegalo As Integer
    Private _clienteChequeRegalo As String

    Private Async Sub CargarChequeRegalo(Optional forzar As Boolean = False)
        Try
            Await CargarChequeRegaloAsync(forzar)
        Catch ex As Exception
            ' Es una ayuda: si algo falla, no se enseña nada y el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>
    ''' GET api/ChequesRegalo/Cliente al elegir el cliente, una vez por cliente. Con otro cliente se quita el cheque que
    ''' hubiera marcado. Si mientras tanto se elige otro cliente, la respuesta del anterior se descarta.
    ''' Novedad 749: <paramref name="forzar"/> lo vuelve a pedir aunque sea el mismo cliente (al cargar un pedido para
    ''' modificarlo o un borrador, que cambian el pedido en edición).
    ''' </summary>
    Friend Async Function CargarChequeRegaloAsync(Optional forzar As Boolean = False) As Task
        Dim cliente As ClienteJson = clienteSeleccionado
        Dim clave As String = If(cliente Is Nothing, Nothing, $"{cliente.empresa?.Trim()}|{cliente.cliente?.Trim()}")
        If Not forzar AndAlso clave = _clienteChequeRegalo Then
            Return ' el mismo cliente (otro contacto, se vuelve a seleccionar...): no se pregunta otra vez
        End If
        _clienteChequeRegalo = clave
        _versionChequeRegalo += 1
        Dim version As Integer = _versionChequeRegalo
        _usarChequeRegalo = False
        _chequeRegaloDecididoPorUsuario = False ' Nesto#612: otro cliente u otro pedido, otra decisión
        ChequeRegalo.Limpiar()
        NotificarChequeRegalo()

        Dim servicioCheques = ServicioChequesRegalo
        If cliente Is Nothing OrElse servicioCheques Is Nothing OrElse String.IsNullOrWhiteSpace(cliente.cliente) Then
            Return
        End If
        Dim cheque As Nesto.Infrastructure.Models.ChequeRegaloClienteDTO = Nothing
        Try
            cheque = Await servicioCheques.LeerDelCliente(cliente.empresa, cliente.cliente)
        Catch ex As Exception
            cheque = Nothing
        End Try
        If version <> _versionChequeRegalo Then
            Return
        End If
        ChequeRegalo.Aplicar(cheque)
        ' Nesto#397: modificando con la plantilla el pedido que ya lleva el cheque, la casilla sale marcada para que el
        ' PUT no lo suelte (la plantilla no carga las líneas ficticias del pedido).
        _usarChequeRegalo = ChequeEstaEnElPedidoEnEdicion
        NotificarChequeRegalo()
    End Function

    ''' <summary>
    ''' Nesto#612: el usuario ha marcado o desmarcado a mano la casilla del cheque en esta plantilla. Desde entonces la
    ''' plantilla no la vuelve a marcar sola (solo la quita si el cheque deja de poder usarse).
    ''' </summary>
    Private _chequeRegaloDecididoPorUsuario As Boolean

    Private Async Sub RefrescarChequeRegaloAlFinalizar()
        Try
            Await RefrescarChequeRegaloAsync()
        Catch ex As Exception
            ' Es una ayuda: si algo falla, se queda lo que había
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#612 (clienta 9238, pedido 929678): el cheque se leía UNA vez al elegir el cliente y, si se generaba después
    ''' (3 minutos antes de grabar), la casilla no salía. Al llegar a Finalizar y antes de grabar se vuelve a pedir
    ''' (como CargarChequeRegaloAsync con forzar), pero sin perder lo que haya marcado el usuario. Si no lo ha tocado y
    ''' el cheque está «Disponible» y la base computable supera el mínimo, la casilla sale MARCADA (decisión de Carlos,
    ''' 04/11/26). Devuelve True si la casilla ha cambiado. Si la API falla, se queda lo que había.
    ''' </summary>
    Friend Async Function RefrescarChequeRegaloAsync() As Task(Of Boolean)
        Dim cliente As ClienteJson = clienteSeleccionado
        Dim servicioCheques = ServicioChequesRegalo
        If cliente Is Nothing OrElse servicioCheques Is Nothing OrElse String.IsNullOrWhiteSpace(cliente.cliente) Then
            Return False
        End If
        Dim clave As String = $"{cliente.empresa?.Trim()}|{cliente.cliente?.Trim()}"
        If clave <> _clienteChequeRegalo Then
            _chequeRegaloDecididoPorUsuario = False ' cliente nuevo para el cheque: no hay decisión que respetar
        End If
        _versionChequeRegalo += 1
        Dim version As Integer = _versionChequeRegalo
        Dim cheque As Nesto.Infrastructure.Models.ChequeRegaloClienteDTO
        Try
            cheque = Await servicioCheques.LeerDelCliente(cliente.empresa, cliente.cliente)
        Catch ex As Exception
            Return False
        End Try
        If version <> _versionChequeRegalo OrElse Not Object.Equals(cliente, clienteSeleccionado) Then
            Return False
        End If
        _clienteChequeRegalo = clave
        Dim antes As Boolean = _usarChequeRegalo
        ChequeRegalo.Aplicar(cheque)
        If Not PuedeUsarChequeRegalo Then
            _usarChequeRegalo = False
        ElseIf Not _chequeRegaloDecididoPorUsuario Then
            _usarChequeRegalo = ChequeEstaEnElPedidoEnEdicion OrElse DebeMarcarseChequeRegaloPorDefecto()
        End If
        NotificarChequeRegalo()
        Return antes <> _usarChequeRegalo
    End Function

    ''' <summary>
    ''' Nesto#612: cheque «Disponible» y la base computable de la plantilla (la de <see cref="BaseComputableChequeRegalo"/>:
    ''' sin «PACK 26», sin el grupo PEL, sin cursos ni el propio cheque) SUPERA el mínimo. Si con el cheque los regalos
    ''' elegidos dejaran de caber en los Ganavisiones, no se marca solo (lo decide el vendedor, con el aviso de siempre).
    ''' </summary>
    Private Function DebeMarcarseChequeRegaloPorDefecto() As Boolean
        Dim cheque = ChequeRegalo.Cheque
        If cheque Is Nothing OrElse Not cheque.SePuedeUsar OrElse
            Not String.Equals(cheque.Estado, Nesto.Infrastructure.Models.ChequeRegaloClienteDTO.ESTADO_DISPONIBLE, StringComparison.OrdinalIgnoreCase) OrElse
            BaseComputableChequeRegalo <= cheque.MinimoCanje Then
            Return False
        End If
        Dim anterior As Boolean = _usarChequeRegalo
        _usarChequeRegalo = True
        Dim excedidos As Boolean
        Try
            excedidos = GanavisionesExcedidos
        Finally
            _usarChequeRegalo = anterior
        End Try
        Return Not excedidos
    End Function

    ''' <summary>El cheque ya está en el pedido que se está modificando con la plantilla (Nesto#397).</summary>
    Friend ReadOnly Property ChequeEstaEnElPedidoEnEdicion As Boolean
        Get
            Dim cheque = ChequeRegalo.Cheque
            Return cheque IsNot Nothing AndAlso NumeroPedidoEnEdicion.HasValue AndAlso cheque.PedidoCanje.HasValue AndAlso
                cheque.PedidoCanje.Value = NumeroPedidoEnEdicion.Value AndAlso
                String.Equals(cheque.Estado, Nesto.Infrastructure.Models.ChequeRegaloClienteDTO.ESTADO_EN_PEDIDO, StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    ''' <summary>Se enseña la casilla «Usar el cheque regalo de 50 €».</summary>
    Public ReadOnly Property PuedeUsarChequeRegalo As Boolean
        Get
            Return ChequeRegalo.SePuedeUsar OrElse ChequeEstaEnElPedidoEnEdicion
        End Get
    End Property

    ''' <summary>Tiene cheque pero ya está en otro pedido, canjeado, caducado...: solo el texto, sin casilla.</summary>
    Public ReadOnly Property MostrarInfoChequeRegalo As Boolean
        Get
            Return ChequeRegalo.HayCheque AndAlso Not PuedeUsarChequeRegalo
        End Get
    End Property

    Private _usarChequeRegalo As Boolean
    ''' <summary>
    ''' Casilla «Usar el cheque regalo»: el pedido lleva la línea del cheque (la normaliza el servidor) y el total de la
    ''' plantilla resta su importe. Desmarcarla la quita.
    ''' </summary>
    Public Property UsarChequeRegalo As Boolean
        Get
            Return _usarChequeRegalo
        End Get
        Set(value As Boolean)
            If value AndAlso Not PuedeUsarChequeRegalo Then
                value = False
            End If
            If SetProperty(_usarChequeRegalo, value) Then
                _chequeRegaloDecididoPorUsuario = True ' Nesto#612: no se vuelve a marcar sola en esta plantilla
                NotificarTotalesChequeRegalo()
                ' NestoAPI#593 (Ganavisiones): con el cheque la base bonificable baja; si ya había regalos elegidos, puede que no quepan
                If value AndAlso GanavisionesExcedidos Then
                    dialogService.ShowError(MensajeGanavisionesExcedidos)
                End If
            End If
        End Set
    End Property

    ''' <summary>Lo que resta el cheque de la base imponible (0 si no se usa).</summary>
    Public ReadOnly Property ImporteChequeRegaloAplicado As Decimal
        Get
            Return If(UsarChequeRegalo AndAlso PuedeUsarChequeRegalo, ChequeRegalo.Importe, 0D)
        End Get
    End Property

    ''' <summary>
    ''' Base computable para el mínimo, calculada aquí (aproximada: el grupo y el nombre son los de la plantilla); al
    ''' crear el pedido manda el servidor y, si no llega, su mensaje dice cuánto falta.
    ''' </summary>
    Public ReadOnly Property BaseComputableChequeRegalo As Decimal
        Get
            Dim cheque = ChequeRegalo.Cheque
            Dim lineas = LineasPedidoSinCursos ' Nesto#543: los cursos no cuentan para el mínimo del cheque
            If cheque Is Nothing Then
                Return 0D
            End If
            Return lineas.Where(Function(l) Nesto.Infrastructure.Models.ReglasChequeRegalo.CuentaParaElMinimo(cheque, l.producto, l.texto, l.grupo)).
                Sum(Function(l) l.baseImponible + l.baseImponibleOferta)
        End Get
    End Property

    ''' <summary>«Faltan … para superar los 250 €» mientras se pueda usar el cheque y no se llegue al mínimo.</summary>
    Public ReadOnly Property TextoFaltaChequeRegalo As String
        Get
            If Not PuedeUsarChequeRegalo Then
                Return Nothing
            End If
            Return Nesto.Infrastructure.Models.ReglasChequeRegalo.TextoFalta(ChequeRegalo.Cheque, BaseComputableChequeRegalo)
        End Get
    End Property

    Public ReadOnly Property HayTextoFaltaChequeRegalo As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(TextoFaltaChequeRegalo)
        End Get
    End Property

    ''' <summary>
    ''' Al crear (o modificar) el pedido: la línea del cheque con el producto del GET. El servidor la deja como debe
    ''' (cantidad −1, precio = importe, sin descuentos, IVA del producto y texto de la campaña) venga como venga; se manda
    ''' ya así para que el pedido que viaja cuadre con lo que se ve. Si ya hay una línea de ese producto (tecleada a
    ''' mano), no se añade otra.
    ''' </summary>
    Friend Sub AnadirLineaChequeRegalo(pedido As PedidoVentaDTO)
        Dim cheque = ChequeRegalo.Cheque
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse cheque Is Nothing OrElse ImporteChequeRegaloAplicado <= 0 Then
            Return
        End If
        If pedido.Lineas.Any(Function(l) Nesto.Infrastructure.Models.ReglasChequeRegalo.EsLineaDelCheque(cheque, l.Producto)) Then
            Return
        End If
        Dim primera As LineaPedidoVentaDTO = pedido.Lineas.FirstOrDefault(Function(l) l.tipoLinea = 1)
        pedido.Lineas.Add(New LineaPedidoVentaDTO With {
            .Pedido = pedido,
            .estado = If(Estado.EsPresupuesto, -3S, 1S),
            .tipoLinea = 1,
            .Producto = cheque.Producto.Trim(),
            .texto = Nesto.Infrastructure.Models.ReglasChequeRegalo.TextoLinea(cheque),
            .Cantidad = -1,
            .fechaEntrega = If(primera IsNot Nothing, primera.fechaEntrega, Estado.FechaEntrega),
            .PrecioUnitario = cheque.Importe,
            .DescuentoLinea = 0,
            .DescuentoProducto = 0,
            .AplicarDescuento = False,
            .vistoBueno = 0,
            .almacen = If(primera IsNot Nothing, primera.almacen, Estado.AlmacenCodigo),
            .iva = primera?.iva,
            .formaVenta = If(primera IsNot Nothing, primera.formaVenta, formaVentaPedido),
            .oferta = Nothing
        })
    End Sub

    Private Sub NotificarChequeRegalo()
        OnPropertyChanged(NameOf(ChequeRegalo))
        OnPropertyChanged(NameOf(PuedeUsarChequeRegalo))
        OnPropertyChanged(NameOf(MostrarInfoChequeRegalo))
        OnPropertyChanged(NameOf(UsarChequeRegalo))
        NotificarTotalesChequeRegalo()
    End Sub

    Private Sub NotificarTotalesChequeRegalo()
        OnPropertyChanged(NameOf(ImporteChequeRegaloAplicado))
        ' NestoAPI#593 (Ganavisiones): el cheque también mueve la base bonificable y los Ganavisiones
        OnPropertyChanged(NameOf(RestaChequeRegaloBaseBonificable))
        OnPropertyChanged(NameOf(BaseImponibleBonificable))
        OnPropertyChanged(NameOf(GanavisionesDisponibles))
        OnPropertyChanged(NameOf(HayGanavisionesDisponibles))
        ActualizarIndicadoresGanavisiones()
        OnPropertyChanged(NameOf(baseImponiblePedido))
        OnPropertyChanged(NameOf(totalPedido))
        OnPropertyChanged(NameOf(TotalPedidoPlazosPago))
        OnPropertyChanged(NameOf(baseImponiblePedidoConPortes))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        OnPropertyChanged(NameOf(listaProductosPedidoConPortes))
    End Sub

    ''' <summary>Lo que falta para el mínimo se recalcula cada vez que cambia la base del pedido, se cambie donde se cambie.</summary>
    Protected Overloads Overrides Sub OnPropertyChanged(e As PropertyChangedEventArgs)
        MyBase.OnPropertyChanged(e)
        If e IsNot Nothing AndAlso (e.PropertyName = NameOf(baseImponiblePedido) OrElse e.PropertyName = NameOf(listaProductosPedido)) Then
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(BaseComputableChequeRegalo)))
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(TextoFaltaChequeRegalo)))
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(HayTextoFaltaChequeRegalo)))
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(TotalComputableCupon))) ' Nesto#518
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(TextoFaltaCupon)))
            MyBase.OnPropertyChanged(New PropertyChangedEventArgs(NameOf(HayTextoFaltaCupon)))
        End If
        ' Sugerencia 1340: el modo cambia por muchos caminos (setter, vuelta a «Todo junto», dirección, pedido base…);
        ' aquí se recogen todos para que el 6 siga visible si es el elegido y su explicación esté al día.
        If e IsNot Nothing AndAlso (e.PropertyName = NameOf(ModoServicio) OrElse e.PropertyName = NameOf(direccionEntregaSeleccionada)) Then
            ActualizarModoActualSelector()
        End If
    End Sub

#End Region

#Region "Nesto#518 (NestoAPI#613): cupón de descuento"

    ''' <summary>El cliente de la API (sustituible en los tests).</summary>
    Friend Property ServicioCupones As Nesto.Infrastructure.Services.IServicioCupones

    ''' <summary>El cupón que se ofrece al cliente seleccionado (nada si no tiene, si la API es anterior a #613 o si falla).</summary>
    Public ReadOnly Property Cupon As New Nesto.Infrastructure.Models.CuponVista()

    Private _versionCupon As Integer
    Private _clienteCupon As String

    Private Async Sub CargarCupon(Optional forzar As Boolean = False)
        Try
            Await CargarCuponAsync(forzar)
        Catch ex As Exception
            ' Es una ayuda: si algo falla, no se enseña nada y el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>
    ''' GET api/Clientes/{empresa}/{cliente}/Cupones al elegir el cliente, una vez por cliente (como el cheque regalo). Modificando
    ''' un pedido con la plantilla (Nesto#397) se piden todos, para encontrar el que ya lleva. Si mientras tanto se elige otro
    ''' cliente, la respuesta del anterior se descarta. Novedad 749: <paramref name="forzar"/> lo vuelve a pedir aunque sea
    ''' el mismo cliente (al cargar un pedido para modificarlo o un borrador).
    ''' </summary>
    Friend Async Function CargarCuponAsync(Optional forzar As Boolean = False) As Task
        Dim cliente As ClienteJson = clienteSeleccionado
        Dim clave As String = If(cliente Is Nothing, Nothing, $"{cliente.empresa?.Trim()}|{cliente.cliente?.Trim()}")
        If Not forzar AndAlso clave = _clienteCupon Then
            Return
        End If
        _clienteCupon = clave
        _versionCupon += 1
        Dim version As Integer = _versionCupon
        _usarCupon = False
        Cupon.Limpiar()
        NotificarCupon()

        Dim servicio = ServicioCupones
        If cliente Is Nothing OrElse servicio Is Nothing OrElse String.IsNullOrWhiteSpace(cliente.cliente) Then
            Return
        End If
        Dim cupones As List(Of Nesto.Infrastructure.Models.CuponDTO) = Nothing
        Try
            cupones = Await servicio.LeerDelCliente(cliente.empresa, cliente.cliente, NumeroPedidoEnEdicion.HasValue)
        Catch ex As Exception
            cupones = Nothing
        End Try
        If version <> _versionCupon Then
            Return
        End If
        Cupon.Aplicar(Nesto.Infrastructure.Models.ReglasCupon.ElegirParaPedido(cupones, NumeroPedidoEnEdicion))
        ' Nesto#397: modificando el pedido que ya lleva el cupón, la casilla sale marcada para que el PUT no lo suelte
        ' (la plantilla no carga las líneas ficticias del pedido).
        _usarCupon = CuponEstaEnElPedidoEnEdicion
        NotificarCupon()
    End Function

    ''' <summary>El cupón ya está en el pedido que se está modificando con la plantilla (Nesto#397).</summary>
    Friend ReadOnly Property CuponEstaEnElPedidoEnEdicion As Boolean
        Get
            Return Nesto.Infrastructure.Models.ReglasCupon.EstaEnElPedido(Cupon.Cupon, NumeroPedidoEnEdicion)
        End Get
    End Property

    ''' <summary>Se enseña la casilla «Usar el cupón de 50 €».</summary>
    Public ReadOnly Property PuedeUsarCupon As Boolean
        Get
            Return Cupon.SePuedeUsar OrElse CuponEstaEnElPedidoEnEdicion
        End Get
    End Property

    ''' <summary>Nesto#648 (NestoAPI#885): el cupón todavía no vale pero la API deja adelantarlo: botón «Usar ya (excepción)».</summary>
    Public ReadOnly Property PuedeAdelantarCupon As Boolean
        Get
            Return Cupon.SePuedeAdelantar AndAlso Not CuponEstaEnElPedidoEnEdicion
        End Get
    End Property

    Public Property AdelantarCuponCommand As AsyncRelayCommand

    ''' <summary>
    ''' «Usar ya (excepción)»: pide el motivo y lo adelanta en la API; si va bien, sale la casilla «Usar el cupón» de siempre (sin
    ''' marcarla). Si la API falla, se enseña su mensaje.
    ''' </summary>
    Friend Async Function AdelantarCuponAsync() As Task
        If Not PuedeAdelantarCupon Then
            Return
        End If
        Dim resultado = Await Nesto.Infrastructure.Services.AdelantoCupon.PedirMotivoYAdelantarAsync(ServicioCupones, dialogService, Cupon.Cupon)
        If Not resultado.Adelantado Then
            Return
        End If
        If resultado.Cupon Is Nothing Then
            Await CargarCuponAsync(forzar:=True)
            Return
        End If
        _versionCupon += 1 ' lo que estuviera leyéndose ya no vale
        Cupon.Aplicar(resultado.Cupon)
        NotificarCupon()
    End Function

    Private _usarCupon As Boolean
    ''' <summary>
    ''' Casilla «Usar el cupón»: el pedido lleva la línea del cupón con su código (la completa el servidor) y el total de la
    ''' plantilla resta su importe. Desmarcarla la quita (el cupón vuelve a estar disponible).
    ''' </summary>
    Public Property UsarCupon As Boolean
        Get
            Return _usarCupon
        End Get
        Set(value As Boolean)
            If value AndAlso Not PuedeUsarCupon Then
                value = False
            End If
            If SetProperty(_usarCupon, value) Then
                NotificarTotalesCupon()
                ' El cupón (COS) baja la base de Ganavisiones, como el cheque: si los regalos ya elegidos no caben, se avisa
                If value AndAlso GanavisionesExcedidos Then
                    dialogService.ShowError(MensajeGanavisionesExcedidos)
                End If
            End If
        End Set
    End Property

    ''' <summary>¿Lleva IVA el pedido? (como totalPedido: el cliente tiene tipo de IVA)</summary>
    Private ReadOnly Property PedidoConIvaParaCupon As Boolean
        Get
            Return clienteSeleccionado IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(clienteSeleccionado.iva)
        End Get
    End Property

    ''' <summary>
    ''' Lo que resta el cupón de la base (0 si no se usa): el importe IVA incluido entre 1,21, o el importe si el pedido no lleva
    ''' IVA. Con recargo de equivalencia la API pone una base algo menor para que descuente los 50 € exactos.
    ''' </summary>
    Public ReadOnly Property BaseCuponAplicada As Decimal
        Get
            If Not (UsarCupon AndAlso PuedeUsarCupon) Then
                Return 0D
            End If
            Return Nesto.Infrastructure.Models.ReglasCupon.BaseLinea(Cupon.Importe, PedidoConIvaParaCupon)
        End Get
    End Property

    ''' <summary>
    ''' Productos para el pedido mínimo del cupón, IVA incluido, sin cursos (grupo CUR). Aproximado (el IVA es el de la plantilla);
    ''' al crear el pedido manda el servidor y, si no llega, su mensaje dice cuánto falta.
    ''' </summary>
    Public ReadOnly Property TotalComputableCupon As Decimal
        Get
            Dim lineas = listaProductosPedido
            If Not Cupon.HayCupon OrElse lineas Is Nothing Then
                Return 0D
            End If
            Dim base As Decimal = lineas.Where(Function(l) Not String.Equals(l.grupo?.Trim(), "CUR", StringComparison.OrdinalIgnoreCase)).
                Sum(Function(l) l.baseImponible + l.baseImponibleOferta)
            Return Math.Round(If(PedidoConIvaParaCupon, base * 1.21D, base), 2, MidpointRounding.AwayFromZero)
        End Get
    End Property

    ''' <summary>«Faltan … para el pedido mínimo del cupón» mientras se pueda usar y no se llegue.</summary>
    Public ReadOnly Property TextoFaltaCupon As String
        Get
            If Not PuedeUsarCupon Then
                Return Nothing
            End If
            Return Nesto.Infrastructure.Models.ReglasCupon.TextoFalta(Cupon.Cupon, TotalComputableCupon)
        End Get
    End Property

    Public ReadOnly Property HayTextoFaltaCupon As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(TextoFaltaCupon)
        End Get
    End Property

    ''' <summary>
    ''' Al crear (o modificar) el pedido: la línea del cupón con su código (CodigoCupon). El servidor pone el producto, la
    ''' cantidad (−1), la base con el IVA y el recargo del cliente, el texto y el IVA, venga como venga; se manda ya así para
    ''' que el pedido que viaja cuadre con lo que se ve. Si ya hay una línea del producto del cupón, no se añade otra.
    ''' </summary>
    Friend Sub AnadirLineaCupon(pedido As PedidoVentaDTO)
        Dim c = Cupon.Cupon
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse c Is Nothing OrElse BaseCuponAplicada <= 0 Then
            Return
        End If
        If pedido.Lineas.Any(Function(l) Nesto.Infrastructure.Models.ReglasCupon.EsLineaDeCupon(l.Producto, c) OrElse Not String.IsNullOrWhiteSpace(l.CodigoCupon)) Then
            Return
        End If
        Dim primera As LineaPedidoVentaDTO = pedido.Lineas.FirstOrDefault(Function(l) l.tipoLinea = 1)
        pedido.Lineas.Add(New LineaPedidoVentaDTO With {
            .Pedido = pedido,
            .estado = If(Estado.EsPresupuesto, -3S, 1S),
            .tipoLinea = 1,
            .CodigoCupon = c.Codigo.Trim(),
            .Producto = Nesto.Infrastructure.Models.ReglasCupon.ProductoDe(c),
            .texto = Nesto.Infrastructure.Models.ReglasCupon.TextoLinea(c),
            .Cantidad = -1,
            .fechaEntrega = If(primera IsNot Nothing, primera.fechaEntrega, Estado.FechaEntrega),
            .PrecioUnitario = BaseCuponAplicada,
            .DescuentoLinea = 0,
            .DescuentoProducto = 0,
            .AplicarDescuento = False,
            .vistoBueno = 0,
            .almacen = If(primera IsNot Nothing, primera.almacen, Estado.AlmacenCodigo),
            .iva = primera?.iva,
            .formaVenta = If(primera IsNot Nothing, primera.formaVenta, formaVentaPedido),
            .oferta = Nothing,
            .EsFicticio = True
        })
    End Sub

    Private Sub NotificarCupon()
        OnPropertyChanged(NameOf(Cupon))
        OnPropertyChanged(NameOf(PuedeUsarCupon))
        OnPropertyChanged(NameOf(PuedeAdelantarCupon))
        OnPropertyChanged(NameOf(UsarCupon))
        AdelantarCuponCommand?.NotifyCanExecuteChanged()
        NotificarTotalesCupon()
    End Sub

    Private Sub NotificarTotalesCupon()
        OnPropertyChanged(NameOf(BaseCuponAplicada))
        OnPropertyChanged(NameOf(TotalComputableCupon))
        OnPropertyChanged(NameOf(TextoFaltaCupon))
        OnPropertyChanged(NameOf(HayTextoFaltaCupon))
        OnPropertyChanged(NameOf(BaseImponibleBonificable))
        OnPropertyChanged(NameOf(GanavisionesDisponibles))
        OnPropertyChanged(NameOf(HayGanavisionesDisponibles))
        ActualizarIndicadoresGanavisiones()
        OnPropertyChanged(NameOf(baseImponiblePedido))
        OnPropertyChanged(NameOf(totalPedido))
        OnPropertyChanged(NameOf(TotalPedidoPlazosPago))
        OnPropertyChanged(NameOf(baseImponiblePedidoConPortes))
        OnPropertyChanged(NameOf(totalPedidoConPortes))
        OnPropertyChanged(NameOf(listaProductosPedidoConPortes))
    End Sub

#End Region

    Private Sub SeleccionarElCliente(value As ClienteJson)
        Dim unused = SetProperty(_clienteSeleccionado, value)
        ComprobadorSustitucion?.Olvidar() ' NestoAPI#581: con otro cliente se vuelve a avisar de todo
        CargarChequeRegalo() ' NestoAPI#593 (c5): sin esperar; una vez por cliente
        CargarCupon() ' Nesto#518: sin esperar; una vez por cliente
        CargarSuPedidoObligatorio() ' Nesto#562: sin esperar; no lanza
        ReiniciarSugerenciasProductosSiCambiaElCliente(value) ' Nesto#537
        OnPropertyChanged(NameOf(hayUnClienteSeleccionado))
        NotificarOfrecerPagoAPlazos() ' Nesto#640: en modo de pruebas la casilla solo sale con los clientes de prueba
        ' Sincronizar datos del cliente con Estado
        Estado.Empresa = value.empresa
        Estado.Cliente = value.cliente
        Estado.Contacto = value.contacto
        Estado.NombreCliente = value.nombre
        Estado.IvaCliente = value.iva
        Estado.EstadoCliente = value.estado
        Estado.ComentarioPickingCliente = value.comentarioPicking
        Estado.ComentarioPicking = value.comentarioPicking
        Titulo = String.Format("Plantilla Ventas ({0})", value.cliente)
        CargarProductosYProponerRegaloBienvenida() ' NestoAPI#912: el regalo del primer pedido, con la plantilla ya cargada
        CargarAvisoNifCliente() ' Retención por NIF incorrecto (16/12/26): aviso si sus pedidos van a quedar retenidos (sin esperar)
        CargarInsigniaClub(value) ' NestoAPI#918: «Club Platino» / «Club Oro» junto a sus datos (sin esperar; nada si el club no está en vigor)
        cmdComprobarPendientes.Execute(Nothing)
        iva = clienteSeleccionado.iva
        PaginaActual = PaginasWizard.Where(Function(p) p.Name = PAGINA_SELECCION_PRODUCTOS).First
        OnPropertyChanged(NameOf(clienteSeleccionado))
        CargarInfoPortesConDebounce()
    End Sub

    ''' <summary>
    ''' Selecciona un cliente de forma awaitable para restaurar borradores.
    ''' Issue #286: Permite esperar a que los productos se carguen completamente.
    ''' </summary>
    Private Async Function SeleccionarClienteParaBorradorAsync(value As ClienteJson) As Task
        Dim unused = SetProperty(_clienteSeleccionado, value)
        ' Novedad 749: «Modificar con plantilla», el aviso de pendientes y los borradores eligen el cliente por aquí, no por
        ' SeleccionarElCliente: sin esto no se pedía el cheque ni el cupón (o se quedaba el del cliente de antes). Se piden
        ' siempre, aunque sea el mismo cliente, porque ahora hay un pedido en edición (NumeroPedidoEnEdicion ya está puesto):
        ' el cupón se busca entre todos y la casilla sale marcada si ya están en ese pedido.
        CargarChequeRegalo(forzar:=True)
        CargarCupon(forzar:=True)
        CargarSuPedidoObligatorio() ' Nesto#562
        ReiniciarSugerenciasProductosSiCambiaElCliente(value) ' Nesto#537
        OnPropertyChanged(NameOf(hayUnClienteSeleccionado))
        NotificarOfrecerPagoAPlazos() ' Nesto#640: en modo de pruebas la casilla solo sale con los clientes de prueba
        ' Sincronizar datos del cliente con Estado
        Estado.Empresa = value.empresa
        Estado.Cliente = value.cliente
        Estado.Contacto = value.contacto
        Estado.NombreCliente = value.nombre
        Estado.IvaCliente = value.iva
        Estado.EstadoCliente = value.estado
        Estado.ComentarioPickingCliente = value.comentarioPicking
        Estado.ComentarioPicking = value.comentarioPicking
        Titulo = String.Format("Plantilla Ventas ({0})", value.cliente)
        Await CargarProductosPlantillaAsync() ' Awaitable en lugar de fire-and-forget
        cmdComprobarPendientes.Execute(Nothing)
        iva = clienteSeleccionado.iva
        PaginaActual = PaginasWizard.Where(Function(p) p.Name = PAGINA_SELECCION_PRODUCTOS).First
        OnPropertyChanged(NameOf(clienteSeleccionado))
        CargarInfoPortesConDebounce()
    End Function
    Private Sub NavegarAClienteCrear(value As ClienteJson)
        Dim parameters As New ParametrosNavegacion From {
            {"empresaParameter", value.empresa},
            {"clienteParameter", value.cliente},
            {"contactoParameter", value.contacto}
        }
        navegacion.RequestNavigate("MainRegion", "CrearClienteView", parameters)
    End Sub
    Private Sub ActualizarCliente(cliente As Clientes)
        Dim clienteEncontrado As ClienteJson = listaClientes?.SingleOrDefault(Function(c) c.empresa = cliente.Empresa.Trim() AndAlso c.cliente = cliente.Nº_Cliente.Trim() AndAlso c.contacto = cliente.Contacto.Trim())
        If Not IsNothing(clienteEncontrado) Then
            clienteEncontrado.nombre = cliente.Nombre
            ' NestoAPI#874: si cambia la dirección, la completa guardada ya no vale (se enseña la nueva hasta recargar)
            If Not String.Equals(clienteEncontrado.direccion?.Trim(), cliente.Dirección?.Trim()) Then
                clienteEncontrado.direccionCompleta = Nothing
            End If
            clienteEncontrado.direccion = cliente.Dirección
            clienteEncontrado.poblacion = cliente.Población
            clienteEncontrado.comentarios = cliente.Comentarios
            clienteEncontrado.estado = cliente.Estado
            clienteEncontrado.cifNif = cliente.CIF_NIF
        End If
    End Sub


    ' Nesto#490 (4C.4, 6.º tramo): IReceptorNavegacionPestanaNueva en vez de INavigationAware (IsNavigationTarget = False):
    ' cada navegación sigue abriendo una plantilla nueva. AlLlegar hace lo de OnNavigatedTo, con las mismas claves.
    Public Async Sub AlLlegar(parametrosNavegacion As ParametrosNavegacion) Implements IReceptorNavegacion.AlLlegar
        ' Issue #94: Cargar cache de productos bonificables (Ganavisiones)
        If _productosBonificablesIds Is Nothing Then
            ' Usar ConfigureAwait(True) para que OnPropertyChanged se ejecute en el hilo de la UI
            _productosBonificablesIds = Await servicio.CargarProductosBonificablesIds().ConfigureAwait(True)
            ' NestoAPI#466: la lista de grupos que generan Ganavisiones la manda el servidor.
            ActualizarGruposBonificables(Await servicio.CargarGruposBonificables().ConfigureAwait(True))
            ' Notificar que HayGanavisionesDisponibles puede haber cambiado ahora que tenemos los IDs
            OnPropertyChanged(NameOf(HayGanavisionesDisponibles))
            OnPropertyChanged(NameOf(BaseImponibleBonificable))
            OnPropertyChanged(NameOf(GanavisionesDisponibles))
            OnPropertyChanged(NameOf(TextoGruposBonificables))
        End If

        ' Issue #286: Cargar lista de borradores guardados
        OnActualizarListaBorradores()

        ' NestoAPI#482: modo de servicio por defecto del usuario (antes de que se elija ninguna dirección)
        Await CargarModoServicioPorDefectoAsync().ConfigureAwait(True)

        ' Sugerencia 1261: la casilla «Dejar una plantilla nueva abierta al grabar el pedido» sale como la tiene el usuario
        Await CargarMantenerPlantillaAbiertaAsync().ConfigureAwait(True)

        ' Nesto#640: la casilla «Ofrecer el pago a plazos al grabar el pedido» solo sale si la API lo tiene encendido.
        ' Sin esperar: no lanza y no puede retrasar la carga de la plantilla.
        Dim unusedPagoAPlazos = CargarOfrecerPagoAPlazosAsync()

        ' Nesto#397: si se navega con un pedido a modificar (botón "Modificar con plantilla" de
        ' ListaPedidosVenta), cargarlo en modo edición.
        If parametrosNavegacion IsNot Nothing AndAlso parametrosNavegacion.ContainsKey("pedidoAModificar") Then
            Dim numeroPedido As Integer = CInt(parametrosNavegacion.GetValue(Of Object)("pedidoAModificar"))
            Dim empresaPedido As String = If(parametrosNavegacion.ContainsKey("empresaPedido"),
                parametrosNavegacion.GetValue(Of Object)("empresaPedido").ToString(),
                Constantes.Empresas.EMPRESA_DEFECTO)
            Await CargarPedidoParaModificarAsync(empresaPedido, numeroPedido)
        End If

        ' Nesto#544 (corte 2): «✓ Añadir» desde la cinta del rapport sin plantilla abierta de ese cliente
        Dim sugerido As ProductoSugeridoParaPlantilla = ProductoSugeridoDeLaNavegacion(parametrosNavegacion)
        If sugerido IsNot Nothing Then
            Await AbrirConProductoSugeridoAsync(sugerido)
        End If
    End Sub

#Region "Nesto#544 (corte 2): «✓ Añadir» desde la cinta del rapport"

    ' El rapport pregunta por el mensajero si hay una plantilla abierta del cliente (AnadirProductoSugeridoMensaje): la
    ' primera que lo sea se trae al frente y mete el producto. Si no contesta ninguna, el rapport navega a una plantilla
    ' nueva con los parámetros de ProductoSugeridoParaPlantilla y AlLlegar elige el cliente (como al cargar un borrador),
    ' deja el wizard en la página de productos y lo mete. En los dos casos el producto entra por AnadirLineaSugeridaAsync
    ' (la misma ruta que «✓ Añadir» en la plantilla), la plantilla se queda con la sesión del rapport y «Anadido» se apunta
    ' contra la sugerencia del rapport, con el carrito de la plantilla. No se simula ningún clic en la cinta.

    ''' <summary>Los parámetros de la navegación del rapport, o Nothing si no los trae (la navegación de siempre).</summary>
    Friend Shared Function ProductoSugeridoDeLaNavegacion(parametros As ParametrosNavegacion) As ProductoSugeridoParaPlantilla
        If parametros Is Nothing OrElse Not parametros.ContainsKey(ProductoSugeridoParaPlantilla.PARAMETRO_CLIENTE) OrElse
            Not parametros.ContainsKey(ProductoSugeridoParaPlantilla.PARAMETRO_PRODUCTO) Then
            Return Nothing
        End If
        Dim texto = Function(clave As String) As String
                        Return If(parametros.ContainsKey(clave), parametros.GetValue(Of Object)(clave)?.ToString()?.Trim(), Nothing)
                    End Function
        Dim idSugerencia As Integer
        Integer.TryParse(texto(ProductoSugeridoParaPlantilla.PARAMETRO_ID_SUGERENCIA), idSugerencia)
        Dim idSesion As Guid
        Dim sesion As Guid? = If(Guid.TryParse(texto(ProductoSugeridoParaPlantilla.PARAMETRO_ID_SESION), idSesion), idSesion, CType(Nothing, Guid?))
        Dim sugerido As New ProductoSugeridoParaPlantilla With {
            .Empresa = If(texto(ProductoSugeridoParaPlantilla.PARAMETRO_EMPRESA), Constantes.Empresas.EMPRESA_DEFECTO),
            .Cliente = texto(ProductoSugeridoParaPlantilla.PARAMETRO_CLIENTE),
            .Contacto = texto(ProductoSugeridoParaPlantilla.PARAMETRO_CONTACTO),
            .Producto = texto(ProductoSugeridoParaPlantilla.PARAMETRO_PRODUCTO),
            .IdSugerencia = idSugerencia,
            .IdSesion = sesion
        }
        If String.IsNullOrWhiteSpace(sugerido.Cliente) OrElse String.IsNullOrWhiteSpace(sugerido.Producto) Then
            Return Nothing
        End If
        Return sugerido
    End Function

    ''' <summary>Plantilla nueva: elige el cliente esperando a que carguen sus productos y luego mete el sugerido.</summary>
    Friend Async Function AbrirConProductoSugeridoAsync(sugerido As ProductoSugeridoParaPlantilla) As Task(Of Boolean)
        If sugerido Is Nothing Then
            Return False
        End If
        If Not Await BuscarYSeleccionarClienteAsync(sugerido.Cliente, sugerido.Contacto).ConfigureAwait(True) Then
            Return False
        End If
        Return Await AnadirProductoSugeridoAsync(sugerido).ConfigureAwait(True)
    End Function

    ''' <summary>
    ''' El rapport pregunta por una plantilla de este cliente. Contesta solo la primera, si es de ese cliente y sigue abierta
    ''' en su pestaña (una plantilla cerrada cuyo ViewModel todavía no se ha liberado no está en la región y no contesta).
    ''' </summary>
    Friend Sub AlPedirProductoSugerido(mensaje As AnadirProductoSugeridoMensaje)
        If mensaje Is Nothing OrElse mensaje.HasReceivedResponse OrElse Not EsDeEsteCliente(mensaje.Producto) Then
            Return
        End If
        If navegacion Is Nothing OrElse Not navegacion.ActivarVista("MainRegion", Me) Then
            Return
        End If
        mensaje.Reply(AnadirProductoSugeridoAsync(mensaje.Producto))
    End Sub

    Private Function EsDeEsteCliente(sugerido As ProductoSugeridoParaPlantilla) As Boolean
        If sugerido Is Nothing OrElse clienteSeleccionado Is Nothing Then
            Return False
        End If
        Dim empresa As String = If(String.IsNullOrWhiteSpace(sugerido.Empresa), Constantes.Empresas.EMPRESA_DEFECTO, sugerido.Empresa.Trim())
        Return String.Equals(clienteSeleccionado.cliente?.Trim(), sugerido.Cliente?.Trim(), StringComparison.OrdinalIgnoreCase) AndAlso
            String.Equals(If(clienteSeleccionado.empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO), empresa, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Mete el producto por la misma ruta que «✓ Añadir» de la plantilla. Si entra: la plantilla se queda con la sesión del
    ''' rapport, la ficha de ese producto (si la había) sale de su cinta y se apunta «Anadido» contra la sugerencia del rapport.
    ''' True si ha entrado. Nunca lanza: lo que falle se le dice al vendedor dentro de AnadirLineaSugeridaAsync.
    ''' </summary>
    Friend Async Function AnadirProductoSugeridoAsync(sugerido As ProductoSugeridoParaPlantilla) As Task(Of Boolean)
        Try
            Dim ficha As New Nesto.Infrastructure.Models.SugerenciaProductoDTO With {
                .IdSugerencia = sugerido.IdSugerencia,
                .Producto = sugerido.Producto?.Trim()
            }
            If Not Await AnadirLineaSugeridaAsync(ficha).ConfigureAwait(True) Then
                Return False
            End If
            If sugerido.IdSesion.HasValue AndAlso sugerido.IdSesion.Value <> Guid.Empty Then
                IdSesionSugerencias = sugerido.IdSesion
            End If
            _cintaSugerencias.OlvidarProducto(sugerido.Producto)
            If sugerido.IdSugerencia > 0 Then
                Await _cintaSugerencias.ApuntarAnadidoAsync(sugerido.IdSugerencia).ConfigureAwait(True)
            End If
            Return True
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>
    ''' Busca el cliente entre los del vendedor y lo elige esperando a que carguen sus productos (deja el wizard en la página
    ''' de productos). Con el contacto exacto si está; si no, el primero del cliente. False (y se le dice) si no se encuentra.
    ''' Issue #286: lo usaba solo la carga de borradores; Nesto#544 (corte 2) también la sugerencia del rapport.
    ''' </summary>
    Private Async Function BuscarYSeleccionarClienteAsync(cliente As String, contacto As String) As Task(Of Boolean)
        ' Establecer el filtro con el número de cliente para que la búsqueda funcione
        filtroCliente = cliente.Trim()
        OnPropertyChanged(NameOf(filtroCliente))

        ' Cargar clientes usando el número de cliente como filtro
        Try
            vendedorUsuario = Await leerParametro(Parametros.Claves.Vendedor)
            Dim parametroClientesTodosVendedores As String = Await leerParametro("PermitirVerClientesTodosLosVendedores")
            todosLosVendedores = Parametros.EsSi(parametroClientesTodosVendedores)
            Dim clientes = Await servicio.CargarClientesVendedor(filtroCliente, vendedorUsuario, todosLosVendedores)
            listaClientes = New ObservableCollection(Of ClienteJson)(clientes)
        Catch ex As Exception
            dialogService.ShowError($"Error al buscar cliente: {ex.Message}")
            Return False
        End Try

        ' Buscar el cliente y contacto en la lista cargada
        Dim clienteEncontrado = listaClientes?.FirstOrDefault(Function(c) _
            c.cliente?.Trim() = cliente?.Trim() AndAlso
            c.contacto?.Trim() = contacto?.Trim())

        ' Si no encuentra con el contacto exacto, buscar solo por cliente
        If clienteEncontrado Is Nothing Then
            clienteEncontrado = listaClientes?.FirstOrDefault(Function(c) c.cliente?.Trim() = cliente?.Trim())
        End If

        If clienteEncontrado Is Nothing Then
            dialogService.ShowError($"No se encontró el cliente {cliente} en sus clientes asignados")
            Return False
        End If

        ' Issue #286: Usar método awaitable para cargar cliente y productos
        ' Esto espera a que los productos estén completamente cargados antes de aplicar cantidades
        Await SeleccionarClienteParaBorradorAsync(clienteEncontrado)
        Return True
    End Function

#End Region

    Public Function ConfirmTabClose() As Boolean Implements ITabCloseConfirmation.ConfirmTabClose
        Dim hayAlgunProducto = listaProductosPedido IsNot Nothing AndAlso
                               listaProductosPedido.Any(Function(p) p.cantidad <> 0 OrElse p.cantidadOferta <> 0)

        If hayAlgunProducto Then
            ' Issue #286: Ofrecer guardar borrador antes de salir
            Dim puedeGuardarBorrador = clienteSeleccionado IsNot Nothing

            If puedeGuardarBorrador Then
                Dim deseaGuardar = dialogService.ShowConfirmationAnswer("Confirmar cierre",
                    "Hay productos en la plantilla que no se han enviado." & vbCrLf & vbCrLf &
                    "¿Desea guardar un borrador para continuar más tarde?")

                ' Nesto#654: con el parámetro encendido y un borrador cargado del disco, se pregunta si se actualiza ese
                Dim cargado As BorradorPlantillaVenta = If(deseaGuardar, BorradorCargadoParaActualizar(), Nothing)
                If cargado IsNot Nothing Then
                    Return GuardarAlSalirConBorradorCargado(cargado)
                End If

                If deseaGuardar Then
                    Try
                        Dim borrador = CrearBorradorDesdeEstadoActual("Guardado manualmente al salir")
                        servicioBorradores.GuardarBorrador(borrador)
                        dialogService.ShowNotification("Borrador guardado",
                            "Borrador guardado correctamente. Podrá recuperarlo la próxima vez que abra la Plantilla de Ventas.")
                    Catch ex As Exception
                        dialogService.ShowError($"Error al guardar el borrador: {ex.Message}")
                    End Try
                    Return True
                Else
                    ' No quiere guardar, preguntar si quiere salir sin guardar
                    Return dialogService.ShowConfirmationAnswer("Confirmar cierre",
                        "¿Salir sin guardar el borrador?")
                End If
            Else
                Return dialogService.ShowConfirmationAnswer("Confirmar cierre",
                    "Hay productos en la plantilla que no se han enviado." & vbCrLf &
                    "(No se puede guardar borrador porque no hay cliente seleccionado)" & vbCrLf & vbCrLf &
                    "¿Seguro que desea salir?")
            End If
        End If

        Return True ' Cerrar sin confirmación si no hay productos
    End Function

#End Region

#Region "Borradores - Issue #286"
    ''' <summary>
    ''' Lista de borradores guardados localmente
    ''' </summary>
    Private _listaBorradores As ObservableCollection(Of BorradorPlantillaVenta)
    Public Property ListaBorradores As ObservableCollection(Of BorradorPlantillaVenta)
        Get
            Return _listaBorradores
        End Get
        Set(value As ObservableCollection(Of BorradorPlantillaVenta))
            Dim unused = SetProperty(_listaBorradores, value)
        End Set
    End Property

    ''' <summary>
    ''' Indica si hay borradores guardados
    ''' </summary>
    Public ReadOnly Property HayBorradores As Boolean
        Get
            Return ListaBorradores IsNot Nothing AndAlso ListaBorradores.Count > 0
        End Get
    End Property

    ''' <summary>
    ''' Número de borradores guardados
    ''' </summary>
    Public ReadOnly Property NumeroBorradores As Integer
        Get
            Return If(ListaBorradores IsNot Nothing, ListaBorradores.Count, 0)
        End Get
    End Property

    Private _guardarBorradorCommand As RelayCommand
    Public Property GuardarBorradorCommand As RelayCommand
        Get
            Return _guardarBorradorCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_guardarBorradorCommand, value)
        End Set
    End Property

    Private Function CanGuardarBorrador() As Boolean
        ' Se puede guardar si hay un cliente seleccionado y al menos una línea con cantidad
        Return clienteSeleccionado IsNot Nothing AndAlso
               direccionEntregaSeleccionada IsNot Nothing AndAlso
               listaProductosPedido IsNot Nothing AndAlso
               listaProductosPedido.Any(Function(p) p.cantidad <> 0 OrElse p.cantidadOferta <> 0)
    End Function

    ''' <summary>
    ''' Crea un borrador desde el estado actual de la PlantillaVenta.
    ''' Issue #287: Usa SincronizarListasAlEstado() y lee todo desde Estado.
    ''' </summary>
    Private Function CrearBorradorDesdeEstadoActual(Optional mensajeError As String = Nothing) As BorradorPlantillaVenta
        ' Sincroniza listas y los checkboxes con binding directo (MantenerJunto y ServirJunto)
        SincronizarListasAlEstado()

        Dim borrador As New BorradorPlantillaVenta With {
            .FechaCreacion = DateTime.Now,
            .Usuario = configuracion?.usuario,
            .MensajeError = mensajeError,
            .NumeroPedidoEnEdicion = NumeroPedidoEnEdicion, ' Nesto#397: al retomar, seguirá siendo PUT
            .Empresa = Estado.Empresa,
            .Cliente = Estado.Cliente,
            .Contacto = Estado.Contacto,
            .NombreCliente = Estado.NombreCliente,
            .ComentarioRuta = Estado.ComentarioRuta,
            .ComentarioPicking = Estado.ComentarioPicking,
            .SuPedido = Estado.SuPedido, ' Nesto#562
            .EsPresupuesto = Estado.EsPresupuesto,
            .FormaVenta = Estado.FormaVenta,
            .FormaVentaOtrasCodigo = Estado.FormaVentaOtrasCodigo,
            .FormaPago = Estado.FormaPago,
            .PlazosPago = Estado.PlazosPago,
            .FechaEntrega = Estado.FechaEntrega,
            .AlmacenCodigo = Estado.AlmacenCodigo,
            .MantenerJunto = Estado.MantenerJunto,
            .ServirJunto = Estado.ServirJunto,
            .ModoServicio = Estado.ModoServicio,
            .ModoFacturacion = Estado.ModoFacturacion, ' Nesto#493
            .LineasProducto = Estado.LineasProducto,
            .LineasRegalo = Estado.LineasRegalo,
            .Total = Estado.BaseImponible,
            .ServirPorGlovo = Estado.EnviarPorGlovo,
            .MandarCobroTarjeta = Estado.MandarCobroTarjeta,
            .CobroTarjetaCorreo = Estado.CobroTarjetaCorreo,
            .CobroTarjetaMovil = Estado.CobroTarjetaMovil,
            .RecogerProducto = RecogerProducto,
            .RecogeEnTienda = If(_recogeEnTiendaTocado, CType(_recogeEnTiendaMarcado, Boolean?), Nothing) ' Nesto#503
        }

        Return borrador
    End Function

#Region "Actualizar el borrador cargado - Nesto#654"
    ' Nesto#654 (sugerencia 1432, María José; Carlos 24/11/26): por parámetro de usuario, guardar un borrador CARGADO lo actualiza
    ' en vez de crear otro. Sin el parámetro (o sin poder leerlo), como siempre: se crea otro.
    Private _actualizarBorradorCargado As Boolean

    ''' <summary>El borrador cargado (el que se está restaurando). Friend para los tests.</summary>
    Friend Property BorradorCargado As BorradorPlantillaVenta
        Get
            Return _borradorEnRestauracion
        End Get
        Set(value As BorradorPlantillaVenta)
            _borradorEnRestauracion = value
        End Set
    End Property

    ''' <summary>LA REGLA (pura): solo «1» enciende; cualquier otro valor, vacío o sin fila = como siempre.</summary>
    Friend Shared Function ActualizaElBorradorCargado(valorParametro As String) As Boolean
        Return valorParametro?.Trim() = "1"
    End Function

    ''' <summary>Lee el parámetro (al cargar un borrador). Nunca lanza: si no se puede leer, como siempre.</summary>
    Friend Async Function CargarActualizarBorradorCargadoAsync() As Task
        Dim leido As Boolean
        Try
            Dim valor As String = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PlantillaBorradorActualizarCargado)
            leido = ActualizaElBorradorCargado(valor)
        Catch ex As Exception
            leido = False
        End Try
        ' Mientras se guarda un cambio de la casilla, manda lo que ha elegido el usuario
        If _guardandoPreferenciaBorrador Then
            Return
        End If
        If _actualizarBorradorCargado <> leido Then
            _actualizarBorradorCargado = leido
            OnPropertyChanged(NameOf(ActualizarBorradorCargado))
        End If
    End Function

    Private _guardandoPreferenciaBorrador As Boolean

    ''' <summary>
    ''' Nesto#654 (Carlos 25/11/26): la casilla del panel de borradores. Refleja el parámetro del usuario y, al cambiarla, lo guarda
    ''' (PUT api/ParametrosUsuario, «1» o «0»); vale desde ese momento. Si no se puede guardar, vuelve a su valor y se enseña el porqué.
    ''' </summary>
    Public Property ActualizarBorradorCargado As Boolean
        Get
            Return _actualizarBorradorCargado
        End Get
        Set(value As Boolean)
            If value = _actualizarBorradorCargado Then
                Return
            End If
            GuardadoPreferenciaBorrador = CambiarActualizarBorradorCargadoAsync(value)
        End Set
    End Property

    ''' <summary>El guardado en curso de la casilla (para los tests).</summary>
    Friend Property GuardadoPreferenciaBorrador As Task = Task.CompletedTask

    ''' <summary>Cambia la preferencia en el acto y la guarda como parámetro del usuario; si falla, la deja como estaba. Nunca lanza.</summary>
    Friend Async Function CambiarActualizarBorradorCargadoAsync(valor As Boolean) As Task
        Dim anterior As Boolean = _actualizarBorradorCargado
        _actualizarBorradorCargado = valor
        OnPropertyChanged(NameOf(ActualizarBorradorCargado))
        _guardandoPreferenciaBorrador = True
        Try
            Await configuracion.GuardarParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PlantillaBorradorActualizarCargado, If(valor, "1", "0"))
        Catch ex As Exception
            _actualizarBorradorCargado = anterior
            OnPropertyChanged(NameOf(ActualizarBorradorCargado))
            dialogService.ShowError("No se ha podido guardar su preferencia de los borradores: " & ex.Message)
        Finally
            _guardandoPreferenciaBorrador = False
        End Try
    End Function

    ''' <summary>
    ''' El borrador cargado que hay que actualizar al guardar, o Nothing (parámetro apagado, ningún borrador cargado, o uno que no
    ''' está en el disco: «modificar con plantilla», borrado mientras tanto…). Friend para los tests.
    ''' </summary>
    Friend Function BorradorCargadoParaActualizar() As BorradorPlantillaVenta
        If Not _actualizarBorradorCargado OrElse _borradorEnRestauracion Is Nothing OrElse String.IsNullOrEmpty(_borradorEnRestauracion.Id) Then
            Return Nothing
        End If
        Try
            Return servicioBorradores.ObtenerBorradores()?.FirstOrDefault(Function(b) b.Id = _borradorEnRestauracion.Id)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>Guarda el estado actual como borrador: encima del de <paramref name="idActualizar"/> o, sin él, uno nuevo.</summary>
    Private Function GuardarBorradorActual(mensaje As String, idActualizar As String) As BorradorPlantillaVenta
        Dim borrador = CrearBorradorDesdeEstadoActual(mensaje)
        If Not String.IsNullOrEmpty(idActualizar) Then
            borrador.Id = idActualizar ' mismo fichero: se sobrescribe
        End If
        borrador = servicioBorradores.GuardarBorrador(borrador)
        If _borradorEnRestauracion IsNot Nothing AndAlso Not String.IsNullOrEmpty(idActualizar) Then
            _borradorEnRestauracion.Id = idActualizar
        End If
        Return borrador
    End Function

    Friend Const TITULO_BORRADOR_CARGADO As String = "Guardar borrador"

    Friend Shared Function TextoPreguntaBorradorCargado(cargado As BorradorPlantillaVenta) As String
        Return $"Esta plantilla viene del borrador «{cargado?.Descripcion}».{vbCrLf}{vbCrLf}" &
               $"¿Desea guardar los cambios en ese mismo borrador?{vbCrLf}{vbCrLf}" &
               "Sí: se actualiza ese borrador." & vbCrLf &
               "No: se guarda como un borrador nuevo y el anterior se queda como estaba."
    End Function

    ''' <summary>
    ''' Al cerrar la plantilla, ya dicho que sí a guardar el borrador, con uno cargado: Sí = se actualiza, No = uno nuevo. Siempre
    ''' cierra (True). Friend para los tests.
    ''' </summary>
    Friend Function GuardarAlSalirConBorradorCargado(cargado As BorradorPlantillaVenta) As Boolean
        Dim actualizar As Boolean = dialogService.ShowConfirmationAnswer(TITULO_BORRADOR_CARGADO, TextoPreguntaBorradorCargado(cargado))
        Try
            Dim guardado = GuardarBorradorActual("Guardado manualmente al salir", If(actualizar, cargado.Id, Nothing))
            dialogService.ShowNotification("Borrador guardado",
                If(actualizar, "Borrador actualizado correctamente.", "Borrador nuevo guardado correctamente.") &
                " Podrá recuperarlo la próxima vez que abra la Plantilla de Ventas.")
        Catch ex As Exception
            dialogService.ShowError($"Error al guardar el borrador: {ex.Message}")
        End Try
        Return True
    End Function
#End Region

    Private Sub OnGuardarBorrador()
        Try
            ' Nesto#654: con el parámetro encendido, encima del borrador cargado
            Dim borrador = GuardarBorradorActual(Nothing, BorradorCargadoParaActualizar()?.Id)

            dialogService.ShowNotification($"Borrador guardado correctamente ({borrador.NumeroLineas} líneas)")

            ' Actualizar lista de borradores
            OnActualizarListaBorradores()
        Catch ex As Exception
            dialogService.ShowError($"Error al guardar borrador: {ex.Message}")
        End Try
    End Sub

    Private _cargarBorradorCommand As RelayCommand(Of BorradorPlantillaVenta)
    Public Property CargarBorradorCommand As RelayCommand(Of BorradorPlantillaVenta)
        Get
            Return _cargarBorradorCommand
        End Get
        Private Set(value As RelayCommand(Of BorradorPlantillaVenta))
            Dim unused = SetProperty(_cargarBorradorCommand, value)
        End Set
    End Property

    ''' <summary>
    ''' Nesto#397: carga un pedido existente en la plantilla para MODIFICARLO. Pide a NestoAPI el
    ''' pedido ya en forma de plantilla (ofertas colapsadas, Ganavisiones como regalos), lo
    ''' convierte en un borrador en memoria y reutiliza el pipeline de carga de borradores. La
    ''' plantilla queda en modo edición: el guardado hará PUT sobre este pedido.
    ''' </summary>
    Public Async Function CargarPedidoParaModificarAsync(empresa As String, numero As Integer) As Task
        Try
            estaOcupado = True
            Dim pedidoPlantilla = Await servicio.CargarPedidoParaPlantilla(empresa, numero)
            If pedidoPlantilla Is Nothing Then
                dialogService.ShowError($"No se encontró el pedido {numero}")
                Return
            End If
            ' Incidencia 1504: ParaPlantilla no trae el descuento de producto de las líneas (campañas, muestras al 100 %).
            ' Sin él la plantilla enseñaba un 0 % y, al guardar, el PUT dejaba sin descuento las líneas sin picking.
            If Not Await CompletarDescuentosProductoAsync(pedidoPlantilla, empresa, numero) Then
                Return
            End If
            Dim borrador = servicioBorradores.CrearBorradorDesdePedido(pedidoPlantilla)
            ' Caso 931892: si su fecha es posterior a la mínima de hoy, la plantilla lo avisa (con un botón para adelantar)
            PrepararAvisoAdelantarFecha(pedidoPlantilla)
            OnCargarBorrador(borrador)
            ' NestoAPI#303: las líneas ya albaranadas/facturadas no se cargan (el servidor las
            ' excluye y el PUT las conserva sin tocar); avisar para que nadie las eche en falta.
            If pedidoPlantilla.LineasEnAlbaranOFactura > 0 Then
                dialogService.ShowNotification($"El pedido {numero} tiene {pedidoPlantilla.LineasEnAlbaranOFactura} línea(s) ya albaranada(s) o facturada(s) que no se muestran y no se pueden modificar desde la plantilla.")
            End If
        Catch ex As Exception
            dialogService.ShowError($"No se pudo cargar el pedido {numero} en la plantilla: {ex.Message}")
        Finally
            estaOcupado = False
        End Try
    End Function

    ''' <summary>
    ''' Incidencia 1504: completa el descuento de producto de las líneas con el pedido entero (GET api/PedidosVenta). Si no
    ''' se puede leer, no se carga el pedido (False): guardarlo sin esos descuentos se los quitaría a las líneas sin picking.
    ''' </summary>
    Friend Async Function CompletarDescuentosProductoAsync(pedidoPlantilla As PedidoParaPlantillaModel, empresa As String, numero As Integer) As Task(Of Boolean)
        If Not DescuentosLineaPedido.FaltaAlguno(pedidoPlantilla) Then
            Return True
        End If
        Try
            Dim pedidoCompleto As PedidoVentaDTO = Await servicioPedidosVenta.cargarPedido(empresa, numero)
            Dim unused = DescuentosLineaPedido.Completar(pedidoPlantilla, pedidoCompleto)
            Return True
        Catch ex As Exception
            dialogService.ShowError($"No se han podido leer los descuentos de las líneas del pedido {numero}, así que no se abre en la plantilla " &
                $"(al guardarlo se perderían). Inténtelo de nuevo o modifíquelo desde el detalle del pedido.{vbCrLf}{ex.Message}")
            Return False
        End Try
    End Function

    Private Async Sub OnCargarBorrador(borradorResumen As BorradorPlantillaVenta)
        If borradorResumen Is Nothing Then
            Return
        End If

        Try
            estaOcupado = True

            ' Cargar el borrador completo (con las líneas). Nesto#397: los borradores construidos
            ' EN MEMORIA (Modificar con plantilla) ya traen las líneas y no están en disco; los de
            ' la lista son resúmenes (colecciones vaciadas) y hay que recargarlos por Id.
            Dim yaTraeLineas = (borradorResumen.LineasProducto IsNot Nothing AndAlso borradorResumen.LineasProducto.Any()) OrElse
                               (borradorResumen.LineasRegalo IsNot Nothing AndAlso borradorResumen.LineasRegalo.Any())
            Dim borrador = If(yaTraeLineas, borradorResumen, servicioBorradores.CargarBorrador(borradorResumen.Id))
            If borrador Is Nothing Then
                dialogService.ShowError("No se pudo cargar el borrador")
                Return
            End If

            ' Nesto#397: si el borrador procede de un pedido existente, la plantilla queda en modo
            ' edición (el guardado hará PUT sobre ese pedido). Un borrador normal lo deja a Nothing.
            NumeroPedidoEnEdicion = borrador.NumeroPedidoEnEdicion
            ' Nesto#613: el modo grabado del pedido manda mientras el usuario no lo cambie a propósito
            FijarModoDelPedidoBase(If(borrador.NumeroPedidoEnEdicion.HasValue,
                CType(ModosServicio.Efectivo(borrador.ModoServicio, borrador.ServirJunto), Byte?), Nothing))

            ' Issue #286: Establecer flags para indicar que estamos cargando desde borrador
            ' Esto evita que otros procesos sobrescriban los datos del borrador
            _cargandoDesdeBorrador = True
            _borradorEnRestauracion = borrador
            _borradorRestauradoEnFormasVenta = False ' Resetear para que se apliquen los nuevos valores
            ' Nesto#654: si este usuario actualiza el borrador cargado al guardarlo (sin esperar: solo hace falta al guardar)
            Dim leerParametroBorrador As Task = CargarActualizarBorradorCargadoAsync()

            ' Issue #288: Establecer FechaEntrega tempranamente para que la lógica de
            ' fechaMinimaEntrega (que se ejecuta async durante la carga del cliente)
            ' no la pise con Date.Today
            If borrador.FechaEntrega > Date.MinValue Then
                Estado.FechaEntrega = borrador.FechaEntrega
                ' Sugerencia 832 (Lidia, 28/10/26): avisar a la vista YA. Si no, el DateTimePicker sigue con la fecha de antes y,
                ' cuando fechaMinimaEntrega sube por encima de ella, Xceed revienta (CalendarBlackoutDatesCollection.InsertItem:
                ' no puede tachar el día seleccionado) y Nesto enseña «Specified argument was out of the range of valid values».
                OnPropertyChanged(NameOf(fechaEntrega))
            End If

            ' Verificar que tiene datos válidos
            Dim tieneLineasProducto = borrador.LineasProducto IsNot Nothing AndAlso borrador.LineasProducto.Any()
            Dim tieneLineasRegalo = borrador.LineasRegalo IsNot Nothing AndAlso borrador.LineasRegalo.Any()

            If Not tieneLineasProducto AndAlso Not tieneLineasRegalo Then
                dialogService.ShowError("El borrador no tiene líneas de productos")
                Return
            End If

            ' Buscar y seleccionar el cliente
            If String.IsNullOrEmpty(borrador.Cliente) Then
                dialogService.ShowError("El borrador no tiene cliente asociado")
                Return
            End If

            ' Nesto#544 (corte 2): buscar y elegir el cliente es común con la sugerencia que llega del rapport
            If Not Await BuscarYSeleccionarClienteAsync(borrador.Cliente, borrador.Contacto) Then
                Return
            End If

            ' Cargar líneas de productos del borrador
            ' Como guardamos LineaPlantillaVenta completas, tenemos todos los datos
            Dim lineasCargadas As Integer = 0
            Dim lineasActualizadas As Integer = 0

            Dim lineasConDescuentoCalculado As New List(Of LineaPlantillaVenta)
            If tieneLineasProducto Then
                For Each lineaBorrador In borrador.LineasProducto
                    ' Buscar si el producto ya está en la plantilla del cliente
                    Dim lineaExistente As LineaPlantillaVenta = Nothing
                    If ListaFiltrableProductos?.ListaOriginal IsNot Nothing Then
                        lineaExistente = ListaFiltrableProductos.ListaOriginal.
                            Cast(Of LineaPlantillaVenta)().
                            FirstOrDefault(Function(p) p.producto?.Trim() = lineaBorrador.producto?.Trim())
                    End If

                    If lineaExistente IsNot Nothing Then
                        ' El producto está en la plantilla - actualizar cantidades (mantiene stock actualizado)
                        lineaExistente.cantidad = lineaBorrador.cantidad
                        lineaExistente.cantidadOferta = lineaBorrador.cantidadOferta
                        lineaExistente.precio = lineaBorrador.precio
                        ' 02/09/26: se restaura también el calculado, que es lo que permite saber
                        ' después si el descuento era del servidor (y recalcularlo) o manual
                        lineaExistente.descuentoProducto = lineaBorrador.descuentoProducto
                        lineaExistente.descuento = lineaBorrador.descuento
                        lineaExistente.aplicarDescuento = lineaBorrador.aplicarDescuento
                        lineaExistente.descuentosPedido = lineaBorrador.descuentosPedido ' Incidencia 1504
                        ' Incidencia 1504: una línea del pedido en edición se queda con el descuento con el que está grabada
                        If lineaExistente.descuentoEsElCalculado AndAlso lineaBorrador.idLineaPedido = 0 Then
                            lineasConDescuentoCalculado.Add(lineaExistente)
                        End If
                        ' Nesto#371: restaurar la personalización de la 2ª unidad de oferta
                        lineaExistente.personalizarOferta = lineaBorrador.personalizarOferta
                        lineaExistente.precioOferta = lineaBorrador.precioOferta
                        lineaExistente.descuentoOferta = lineaBorrador.descuentoOferta
                        ' Novedad 750: y los ids de las líneas del pedido en edición. Sin ellos, un
                        ' producto que ya estaba en la plantilla del cliente viajaba en el PUT como
                        ' línea nueva (id 0): el servidor borraba la original y, si tenía picking,
                        ' la plantilla no dejaba guardar («ya tiene picking… no se puede quitar»).
                        lineaExistente.idLineaPedido = lineaBorrador.idLineaPedido
                        lineaExistente.idLineaPedidoOferta = lineaBorrador.idLineaPedidoOferta
                        If lineaBorrador.tienePicking Then
                            lineaExistente.BloquearPorPicking()
                            AddHandler lineaExistente.IntentoCambiarLineaConPicking, AddressOf OnIntentoCambiarLineaConPicking
                        End If
                        lineasActualizadas += 1
                    Else
                        ' El producto NO está en la plantilla - añadirlo directamente del borrador
                        ' El borrador tiene todos los datos (nombre, foto, subgrupo, etc.)
                        ' Solo el stock puede estar desactualizado
                        lineaBorrador.stockActualizado = False ' Marcar que el stock puede no estar actualizado
                        If lineaBorrador.tienePicking Then
                            AddHandler lineaBorrador.IntentoCambiarLineaConPicking, AddressOf OnIntentoCambiarLineaConPicking ' Novedad 750
                        End If
                        ListaFiltrableProductos?.ListaOriginal?.Add(lineaBorrador)
                        lineasCargadas += 1
                        If lineaBorrador.descuentoEsElCalculado AndAlso lineaBorrador.idLineaPedido = 0 Then ' Incidencia 1504
                            lineasConDescuentoCalculado.Add(lineaBorrador)
                        End If
                    End If
                Next
            End If

            ' 02/09/26: los descuentos que puso el servidor cuando se guardó el borrador pueden
            ' haber caducado (rebajas borradas): se vuelven a pedir. Los manuales no se tocan.
            For Each lineaARecalcular In lineasConDescuentoCalculado
                cmdActualizarPrecioProducto.Execute(lineaARecalcular)
            Next

            ' Issue #286: Los regalos (Ganavisiones) se restaurarán en CargarProductosBonificablesAsync
            ' cuando el usuario navegue a esa página. Solo guardamos el conteo para el mensaje.
            Dim regalosCargados As Integer = If(tieneLineasRegalo, borrador.LineasRegalo.Count, 0)

            ' Restaurar forma de venta (también se hará en OnCargarFormasVenta cuando listaFormasVenta esté cargada)
            If borrador.FormaVenta > 0 Then
                formaVentaSeleccionada = borrador.FormaVenta
            End If

            ' Restaurar comentarios y presupuesto
            If Not String.IsNullOrEmpty(borrador.ComentarioRuta) Then
                ComentarioRuta = borrador.ComentarioRuta
            End If
            If Not String.IsNullOrEmpty(borrador.ComentarioPicking) Then
                ComentarioPicking = borrador.ComentarioPicking
            End If
            If Not String.IsNullOrWhiteSpace(borrador.SuPedido) Then
                SuPedido = borrador.SuPedido ' Nesto#562: el P.O. del pedido que se modifica (o del borrador)
            End If
            EsPresupuesto = borrador.EsPresupuesto

            ' Restaurar almacén si está guardado y existe en la lista
            If Not String.IsNullOrEmpty(borrador.AlmacenCodigo) AndAlso listaAlmacenes IsNot Nothing Then
                Dim almacenBorrador = listaAlmacenes.FirstOrDefault(Function(a) a.Codigo = borrador.AlmacenCodigo)
                If almacenBorrador IsNot Nothing Then
                    almacenSeleccionado = almacenBorrador
                End If
            End If

            ' Dar tiempo a los selectores para cargar sus datos antes de restaurar
            ' Los controles SelectorDireccionEntrega, SelectorFormaPago y SelectorPlazosPago necesitan cargar primero
            ' También esperamos a que OnCargarFormasVenta termine de calcular fechaMinimaEntrega
            Await Task.Delay(800)

            ' Restaurar contacto/dirección de entrega
            If Not String.IsNullOrEmpty(borrador.Contacto) Then
                ContactoSeleccionado = borrador.Contacto
            End If

            ' Restaurar forma de pago y plazos después del delay
            If Not String.IsNullOrEmpty(borrador.FormaPago) Then
                FormaPagoCliente = borrador.FormaPago
            End If
            If Not String.IsNullOrEmpty(borrador.PlazosPago) Then
                PlazoPagoCliente = borrador.PlazosPago
            End If

            ' Restaurar fecha de entrega DESPUÉS del delay (para que no sea sobrescrita por fechaMinimaEntrega)
            If borrador.FechaEntrega > Date.MinValue Then
                Dim fechaRestaurar = borrador.FechaEntrega
                If fechaRestaurar < fechaMinimaEntrega Then
                    fechaRestaurar = fechaMinimaEntrega
                End If
                Estado.FechaEntrega = fechaRestaurar
                OnPropertyChanged(NameOf(fechaEntrega))
            End If

            ' Restaurar MantenerJunto y ServirJunto si la dirección está cargada
            If direccionEntregaSeleccionada IsNot Nothing Then
                RestaurarModoFacturacion(borrador.ModoFacturacion, borrador.MantenerJunto) ' Nesto#493
                If borrador.ServirJunto Then
                    direccionEntregaSeleccionada.servirJunto = True
                End If
                Estado.ServirJunto = direccionEntregaSeleccionada.servirJunto
                RestaurarModoServicio(borrador.ModoServicio) ' Nesto#476
                OnPropertyChanged(NameOf(direccionEntregaSeleccionada))
            End If

            ' Restaurar ComentarioPicking en el objeto clienteSeleccionado (el TextBox hace binding ahí)
            If Not String.IsNullOrEmpty(borrador.ComentarioPicking) AndAlso clienteSeleccionado IsNot Nothing Then
                clienteSeleccionado.comentarioPicking = borrador.ComentarioPicking
                OnPropertyChanged(NameOf(clienteSeleccionado))
            End If

            ' Issue #288: Restaurar envío por Glovo y cobro por tarjeta
            EnviarPorGlovo = borrador.ServirPorGlovo
            Estado.MandarCobroTarjeta = borrador.MandarCobroTarjeta
            OnPropertyChanged(NameOf(MandarCobroTarjeta))
            ' Nesto#505: el borrador no pasa por el setter, así que el aviso del saldo se carga aquí
            Dim cargaSaldoAFavor = CargarSaldoAFavorAsync()

            ' Nesto#380: restaurar la casilla "Recoger Producto"
            RecogerProducto = borrador.RecogerProducto
            ' Nesto#503: la casilla «Recoge en tienda», si se tocó
            _recogeEnTiendaTocado = borrador.RecogeEnTienda.HasValue
            _recogeEnTiendaMarcado = borrador.RecogeEnTienda.GetValueOrDefault()
            NotificarRecogeEnTienda()
            If Not String.IsNullOrEmpty(borrador.CobroTarjetaCorreo) Then
                CobroTarjetaCorreo = borrador.CobroTarjetaCorreo
            End If
            If Not String.IsNullOrEmpty(borrador.CobroTarjetaMovil) Then
                CobroTarjetaMovil = borrador.CobroTarjetaMovil
            End If

            ' Solo actualizar stocks de productos que NO estaban en la plantilla (añadidos desde el borrador)
            ' Los productos que ya estaban en la plantilla ya tienen stocks actualizados de CargarProductosPlantillaAsync
            Try
                Dim productosSinStock = ListaFiltrableProductos?.ListaOriginal?.
                    Cast(Of LineaPlantillaVenta)().
                    Where(Function(p) (p.cantidad > 0 OrElse p.cantidadOferta > 0) AndAlso Not p.stockActualizado).
                    ToList()

                If productosSinStock IsNot Nothing AndAlso productosSinStock.Any() Then
                    Dim listaPlantilla = New ObservableCollection(Of LineaPlantillaVenta)(productosSinStock)
                    Dim stocksActualizados = Await servicio.PonerStocks(listaPlantilla, almacenSeleccionado.Codigo, AlmacenesStockUsuario)

                    Dim productosActualizados As Integer = 0
                    ' Actualizar los productos originales con la info de stock
                    If stocksActualizados IsNot Nothing Then
                        For Each lineaConStock In stocksActualizados
                            Dim lineaOriginal = productosSinStock.FirstOrDefault(Function(l) l.producto?.Trim() = lineaConStock.producto?.Trim())
                            If lineaOriginal IsNot Nothing Then
                                lineaOriginal.stock = lineaConStock.stock
                                lineaOriginal.cantidadDisponible = lineaConStock.cantidadDisponible
                                lineaOriginal.cantidadPendienteRecibir = lineaConStock.cantidadPendienteRecibir
                                lineaOriginal.stocks = lineaConStock.stocks
                                ' Calcular StockDisponibleTodosLosAlmacenes si no viene del API
                                If lineaConStock.StockDisponibleTodosLosAlmacenes > 0 Then
                                    lineaOriginal.StockDisponibleTodosLosAlmacenes = lineaConStock.StockDisponibleTodosLosAlmacenes
                                ElseIf lineaConStock.stocks IsNot Nothing AndAlso lineaConStock.stocks.Count > 0 Then
                                    lineaOriginal.StockDisponibleTodosLosAlmacenes = lineaConStock.stocks.Sum(Function(s) s.cantidadDisponible)
                                End If
                                lineaOriginal.urlImagen = lineaConStock.urlImagen
                                lineaOriginal.stockActualizado = PonerDisponibleDelAlmacen(lineaOriginal, almacenSeleccionado.Codigo) ' Novedad 1215
                                productosActualizados += 1
                            End If
                        Next
                        Await CompletarStockDelAlmacenAsync(productosSinStock, almacenSeleccionado.Codigo)
                    End If

                    System.Diagnostics.Debug.WriteLine($"[Borrador] Stocks: {productosSinStock.Count} productos sin stock, {If(stocksActualizados?.Count, 0)} respuestas, {productosActualizados} actualizados")
                Else
                    System.Diagnostics.Debug.WriteLine("[Borrador] Todos los productos ya tienen stock actualizado de la plantilla")
                End If
            Catch ex As Exception
                dialogService.ShowNotification($"No se pudieron actualizar los stocks: {ex.Message}")
                System.Diagnostics.Debug.WriteLine($"[Borrador] Error actualizando stocks: {ex.Message}")
            End Try

            ' Issue #288: Restauración final de FechaEntrega y ServirJunto como red de seguridad.
            ' Las operaciones async de carga de cliente/dirección/formas de venta pueden
            ' sobreescribir estos valores por timing. Al final todo está cargado.
            If _borradorEnRestauracion IsNot Nothing Then
                If _borradorEnRestauracion.FechaEntrega > Date.MinValue Then
                    Dim fechaFinal = _borradorEnRestauracion.FechaEntrega
                    If fechaFinal < fechaMinimaEntrega Then
                        fechaFinal = fechaMinimaEntrega
                    End If
                    Estado.FechaEntrega = fechaFinal
                    OnPropertyChanged(NameOf(fechaEntrega))
                End If
                If direccionEntregaSeleccionada IsNot Nothing Then
                    direccionEntregaSeleccionada.servirJunto = _borradorEnRestauracion.ServirJunto
                    RestaurarModoFacturacion(_borradorEnRestauracion.ModoFacturacion, _borradorEnRestauracion.MantenerJunto) ' Nesto#493
                    Estado.ServirJunto = _borradorEnRestauracion.ServirJunto
                    RestaurarModoServicio(_borradorEnRestauracion.ModoServicio) ' Nesto#476
                    OnPropertyChanged(NameOf(direccionEntregaSeleccionada))
                End If
            End If

            ' Notificar cambios a la UI
            ActualizarTotales()
            OnPropertyChanged(NameOf(hayProductosEnElPedido))
            OnPropertyChanged(NameOf(ListaProductosBonificables))

            ' Construir mensaje de resultado
            Dim mensaje = $"Borrador cargado: {lineasActualizadas + lineasCargadas} productos"
            If lineasCargadas > 0 Then
                mensaje &= $" ({lineasCargadas} añadidos)"
            End If
            If regalosCargados > 0 Then
                mensaje &= $", {regalosCargados} regalos"
            End If
            dialogService.ShowNotification(mensaje)

        Catch ex As Exception
            dialogService.ShowError($"Error al cargar borrador: {ex.Message}")
            ' Solo resetear el borrador si hubo error
            _borradorEnRestauracion = Nothing
        Finally
            ' Issue #286: NO resetear _borradorEnRestauracion aquí
            ' Se mantiene para que OnCargarFormasVenta y CargarProductosBonificablesAsync
            ' puedan usarlo cuando el usuario navegue a esas páginas
            ' Se reseteará en OnCrearPedido cuando se cree el pedido exitosamente
            _cargandoDesdeBorrador = False
            estaOcupado = False
        End Try
    End Sub

    Private _copiarBorradorJsonCommand As RelayCommand(Of BorradorPlantillaVenta)
    Public Property CopiarBorradorJsonCommand As RelayCommand(Of BorradorPlantillaVenta)
        Get
            Return _copiarBorradorJsonCommand
        End Get
        Private Set(value As RelayCommand(Of BorradorPlantillaVenta))
            Dim unused = SetProperty(_copiarBorradorJsonCommand, value)
        End Set
    End Property

    Private Sub OnCopiarBorradorJson(borrador As BorradorPlantillaVenta)
        If borrador Is Nothing OrElse String.IsNullOrEmpty(borrador.Id) Then
            Return
        End If

        Try
            Dim rutaArchivo = IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nesto", "Borradores", $"{borrador.Id}.json")

            If IO.File.Exists(rutaArchivo) Then
                Dim json = IO.File.ReadAllText(rutaArchivo)
                Clipboard.SetText(json)
                dialogService.ShowNotification("JSON del borrador copiado al portapapeles")
            Else
                dialogService.ShowError("No se encontró el archivo del borrador")
            End If
        Catch ex As Exception
            dialogService.ShowError($"Error al copiar JSON: {ex.Message}")
        End Try
    End Sub

    Private _eliminarBorradorCommand As RelayCommand(Of BorradorPlantillaVenta)
    Public Property EliminarBorradorCommand As RelayCommand(Of BorradorPlantillaVenta)
        Get
            Return _eliminarBorradorCommand
        End Get
        Private Set(value As RelayCommand(Of BorradorPlantillaVenta))
            Dim unused = SetProperty(_eliminarBorradorCommand, value)
        End Set
    End Property

    ''' <summary>
    ''' Nesto#474: al crear bien un pedido que partía de un borrador CARGADO DEL DISCO, se ofrece
    ''' borrarlo para que no se acumulen. Solo si el borrador existe en disco: los borradores en
    ''' memoria de «modificar con plantilla» o de un JSON pegado (Nesto#397) no tienen fichero, y los
    ''' que se guardan solos al fallar la creación (#286) no pasan por aquí porque el pedido no se creó.
    ''' Devuelve True si se ha borrado.
    ''' </summary>
    Friend Function OfrecerBorrarBorradorDeOrigen(numPedido As String, borrador As BorradorPlantillaVenta) As Boolean
        If borrador Is Nothing OrElse String.IsNullOrEmpty(borrador.Id) Then
            Return False
        End If

        Try
            Dim enDisco = servicioBorradores.ObtenerBorradores()?.FirstOrDefault(Function(b) b.Id = borrador.Id)
            If enDisco Is Nothing Then
                Return False
            End If

            Dim mensaje = $"El pedido {numPedido} se ha creado a partir del borrador «{enDisco.Descripcion}».{vbCrLf}¿Quieres borrar el borrador?"
            If Not dialogService.ShowConfirmationAnswer("Borrador", mensaje) Then
                Return False
            End If

            If Not servicioBorradores.EliminarBorrador(borrador.Id) Then
                Return False
            End If
            Dim enLista = ListaBorradores?.FirstOrDefault(Function(b) b.Id = borrador.Id)
            If enLista IsNot Nothing Then
                ListaBorradores.Remove(enLista)
            End If
            OnPropertyChanged(NameOf(HayBorradores))
            OnPropertyChanged(NameOf(NumeroBorradores))
            Return True
        Catch ex As Exception
            ' El pedido ya está creado: un fallo al borrar el borrador no debe estorbar.
            dialogService.ShowError($"El pedido se creó, pero no se pudo borrar el borrador: {ex.Message}")
            Return False
        End Try
    End Function

    Private Sub OnEliminarBorrador(borrador As BorradorPlantillaVenta)
        If borrador Is Nothing Then
            Return
        End If

        Try
            If servicioBorradores.EliminarBorrador(borrador.Id) Then
                ListaBorradores?.Remove(borrador)
                OnPropertyChanged(NameOf(HayBorradores))
                OnPropertyChanged(NameOf(NumeroBorradores))
                dialogService.ShowNotification("Borrador eliminado")
            End If
        Catch ex As Exception
            dialogService.ShowError($"Error al eliminar borrador: {ex.Message}")
        End Try
    End Sub

    Private _actualizarListaBorradoresCommand As RelayCommand
    Public Property ActualizarListaBorradoresCommand As RelayCommand
        Get
            Return _actualizarListaBorradoresCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_actualizarListaBorradoresCommand, value)
        End Set
    End Property

    Private Sub OnActualizarListaBorradores()
        Try
            Dim borradores = servicioBorradores.ObtenerBorradores()
            ListaBorradores = New ObservableCollection(Of BorradorPlantillaVenta)(borradores)
            OnPropertyChanged(NameOf(HayBorradores))
            OnPropertyChanged(NameOf(NumeroBorradores))
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"Error al actualizar lista de borradores: {ex.Message}")
        End Try
    End Sub

    ' Issue #288: Crear borrador desde JSON del portapapeles
    Private _hayJsonEnPortapapeles As Boolean
    ''' <summary>
    ''' Indica si se ha detectado un JSON válido de borrador en el portapapeles.
    ''' </summary>
    Public Property HayJsonEnPortapapeles As Boolean
        Get
            Return _hayJsonEnPortapapeles
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_hayJsonEnPortapapeles, value)
        End Set
    End Property

    Private _textoJsonPortapapeles As String

    Private _crearBorradorDesdeJsonCommand As RelayCommand
    Public Property CrearBorradorDesdeJsonCommand As RelayCommand
        Get
            Return _crearBorradorDesdeJsonCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_crearBorradorDesdeJsonCommand, value)
        End Set
    End Property

    ''' <summary>
    ''' Comprueba si el portapapeles contiene un JSON válido de borrador.
    ''' Se llama al inicializar el módulo y al actualizar la lista de borradores.
    ''' </summary>
    Private Sub ComprobarPortapapeles()
        Try
            If Clipboard.ContainsText() Then
                Dim texto = Clipboard.GetText()
                ' Nesto#397 (Parte 1): además del formato borrador, se acepta el JSON de un
                ' PedidoVentaDTO (el dump que guarda ELMAH cuando un pedido falla al crearse).
                If servicioBorradores.EsJsonBorradorValido(texto) OrElse servicioBorradores.EsJsonPedidoVenta(texto) Then
                    _textoJsonPortapapeles = texto
                    HayJsonEnPortapapeles = True
                    Return
                End If
            End If
        Catch
            ' Clipboard puede lanzar excepciones si está en uso por otro proceso
        End Try
        _textoJsonPortapapeles = Nothing
        HayJsonEnPortapapeles = False
    End Sub

    Private Async Sub OnCrearBorradorDesdeJson()
        Try
            If String.IsNullOrEmpty(_textoJsonPortapapeles) Then
                dialogService.ShowError("No hay JSON válido en el portapapeles")
                Return
            End If

            Dim borrador As BorradorPlantillaVenta
            If servicioBorradores.EsJsonPedidoVenta(_textoJsonPortapapeles) Then
                ' Nesto#397 (Parte 1): el pedido pegado se convierte a plantilla en el SERVIDOR
                ' (misma inversión de ofertas que Modificar con plantilla) y se guarda como
                ' borrador normal. Si el dump no lleva nº de pedido, al guardar hará POST.
                Dim pedidoPlantilla = Await servicio.ConvertirPedidoAPlantilla(_textoJsonPortapapeles)
                borrador = servicioBorradores.GuardarBorrador(servicioBorradores.CrearBorradorDesdePedido(pedidoPlantilla))
            Else
                borrador = servicioBorradores.CrearBorradorDesdeJson(_textoJsonPortapapeles)
            End If
            OnActualizarListaBorradores()

            ' Limpiar estado del portapapeles
            _textoJsonPortapapeles = Nothing
            HayJsonEnPortapapeles = False

            dialogService.ShowNotification($"Borrador creado desde JSON: {borrador.Cliente} - {borrador.NombreCliente} ({borrador.NumeroLineas} líneas)")
        Catch ex As Exception
            dialogService.ShowError($"Error al crear borrador desde JSON: {ex.Message}")
        End Try
    End Sub

    ''' <summary>
    ''' Guarda automáticamente un borrador cuando falla la creación del pedido.
    ''' </summary>
    Private Sub GuardarBorradorAutomatico(mensajeError As String)
        Try
            Dim borrador = CrearBorradorDesdeEstadoActual(mensajeError)
            borrador = servicioBorradores.GuardarBorrador(borrador)
            dialogService.ShowNotification($"Se ha guardado un borrador automáticamente en caso de que quiera recuperarlo más tarde.")
            OnActualizarListaBorradores()
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"Error al guardar borrador automático: {ex.Message}")
        End Try
    End Sub
#End Region

    Public Class RespuestaAgencia
        Public Property DireccionFormateada As String ' no se usa para servir en 2h ¿vale para algo?
        Public Property Longitud As Double ' no se usa para servir en 2h ¿vale para algo?
        Public Property Latitud As Double ' no se usa para servir en 2h ¿vale para algo?
        Public Property Coste As Decimal
        Public Property Almacen As String
        Public Property CondicionesPagoValidas As Boolean
    End Class

    ''' <summary>
    ''' Issue #366: resultado de comprobar si las fechas de entrega de la ampliación coinciden
    ''' con las del pedido existente al unirlos.
    ''' </summary>
    Public Class ConflictoFechasUnionResultado
        Public Property HayConflicto As Boolean
        Public Property FechaDestino As Date
        Public Property Mensaje As String
    End Class
End Class


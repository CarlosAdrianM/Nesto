Imports System.Collections.ObjectModel
Imports System.ComponentModel.DataAnnotations
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Notificaciones
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging
Imports CommunityToolkit.Mvvm.ComponentModel

' Nesto#490 (4C.4, 7.º tramo): sin IRegionManager. Navega al detalle con la navegación del ámbito de su pestaña, que
' recibe por IConAmbitoNavegacion al entrar en ListaPedidosRegion (antes, el scopedRegionManager que le pasaba la vista),
' y abre la plantilla con IServicioNavegacion.
Public Class ListaPedidosVentaViewModel
    Inherits ObservableObject
    Implements IConAmbitoNavegacion


    Public Property configuracion As IConfiguracion
    Private ReadOnly servicio As IPedidoVentaService
    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly navegacion As IServicioNavegacion

    Private vendedor As String
    Private ReadOnly verTodosLosVendedores As Boolean = False

    Public Event PedidoCreadoConfirmado(numeroPedido As Integer)
    Public Event PedidoCreacionCancelada()

    Public Sub New(configuracion As IConfiguracion, servicio As IPedidoVentaService, messenger As IMessenger, dialogService As IServicioDialogos, navegacion As IServicioNavegacion,
                   Optional servicioAutorizacionesPendientes As IServicioAutorizacionesPendientes = Nothing,
                   Optional avisosEnTiempoReal As IAvisosEnTiempoReal = Nothing)
        Me.configuracion = configuracion
        Me.servicio = servicio
        Me.dialogService = dialogService
        Me.navegacion = navegacion
        ' Nesto#657 (sugerencia 1523): el aviso de los pedidos pendientes de autorización, encima de la lista (no dentro: no son pedidos)
        AvisoAutorizaciones = New AvisoAutorizacionesPendientesViewModel(servicioAutorizacionesPendientes, navegacion, configuracion, avisosEnTiempoReal)

        cmdCargarListaPedidos = New RelayCommand(AddressOf OnCargarListaPedidos)
        CrearPedidoCommand = New RelayCommand(AddressOf OnCrearPedido)
        CancelarCreacionCommand = New RelayCommand(AddressOf OnCancelarCreacion)
        RecalcularTotalesCommand = New RelayCommand(AddressOf RecalcularTotalesSeleccionados)
        ModificarConPlantillaCommand = New RelayCommand(Of ResumenPedido)(AddressOf OnModificarConPlantilla)

        ' Nesto#490 (4C.1): Messenger en vez de IEventAggregator (mismo hilo que quien envía, como antes).
        messenger.Register(Of SacarPickingMensaje)(Me, Sub(r, m)
                                                           Dim unused = DirectCast(r, ListaPedidosVentaViewModel).CargarResumenSeleccionado()
                                                       End Sub)
        messenger.Register(Of PedidoModificadoMensaje)(Me, Sub(r, m) DirectCast(r, ListaPedidosVentaViewModel).ActualizarResumen(m.Value, m.EsCarga))
        messenger.Register(Of PedidoCreadoMensaje)(Me, Sub(r, m) DirectCast(r, ListaPedidosVentaViewModel).OnPedidoCreado(m.Value))
        messenger.Register(Of PedidoBorradoMensaje)(Me, Sub(r, m) DirectCast(r, ListaPedidosVentaViewModel).OnPedidoBorrado(m)) ' Novedades 1283

        ListaPedidos = New ColeccionFiltrable With {
            .TieneDatosIniciales = True,
            .SeleccionarPrimerElemento = False
        }

        'AddHandler ListaPedidos.ElementoSeleccionadoChanged, Sub(sender, args) resumenSeleccionado = ListaPedidos.ElementoSeleccionado
        AddHandler ListaPedidos.ElementoSeleccionadoChanged, Sub(sender, args)
                                                                 RecordarResumenDeLaLista()
                                                                 Dim unused = CargarResumenSeleccionado()
                                                             End Sub

        AddHandler ListaPedidos.HayQueCargarDatos, Sub()
                                                       Dim numeroPedido As Integer
                                                       If Not IsNothing(ListaPedidos) AndAlso Not IsNothing(ListaPedidos.Lista) AndAlso Not ListaPedidos.Lista.Any AndAlso Integer.TryParse(ListaPedidos.Filtro, numeroPedido) Then
                                                           Dim nuevoResumen As New ResumenPedido With {
                                                                    .empresa = empresaSeleccionada,
                                                                    .numero = numeroPedido
                                                                 }
                                                           ListaPedidos.FiltrosPuestos.Clear()
                                                           ListaPedidos.ElementoSeleccionado = nuevoResumen
                                                       End If
                                                   End Sub
    End Sub

#Region "Propiedades"
    ''' <summary>
    ''' Nesto#657 (sugerencia 1523, Carlos 01/12/26): las solicitudes de autorización pendientes que ve el usuario. Van en un aviso
    ''' aparte, NO en ListaPedidos: no tienen número ni estado y no cuentan en ningún total ni recuento de la lista.
    ''' </summary>
    Public ReadOnly Property AvisoAutorizaciones As AvisoAutorizacionesPendientesViewModel

    Private _empresaSeleccionada As String = "1  "
    Public Property empresaSeleccionada As String
        Get
            Return _empresaSeleccionada
        End Get
        Set(value As String)
            Dim unused = SetProperty(_empresaSeleccionada, value)
        End Set
    End Property

    Private _estaCargandoListaPedidos As Boolean
    Public Property estaCargandoListaPedidos() As Boolean
        Get
            Return _estaCargandoListaPedidos
        End Get
        Set(ByVal value As Boolean)
            Dim unused = SetProperty(_estaCargandoListaPedidos, value)
            OnPropertyChanged(NameOf(EstaOcupada))
            OnPropertyChanged(NameOf(TextoOcupada))
        End Set
    End Property

    Public ReadOnly Property EstaCreandoPedido As Boolean
        Get
            Dim resultado As Boolean = Not IsNothing(ListaPedidos.ElementoSeleccionado) AndAlso
               TypeOf ListaPedidos.ElementoSeleccionado Is ResumenPedido AndAlso
               CType(ListaPedidos.ElementoSeleccionado, ResumenPedido).numero = 0
            Return resultado
        End Get
    End Property

    Public ReadOnly Property EstaCreandoPedidoInvertida As Boolean
        Get
            Return Not EstaCreandoPedido
        End Get
    End Property

    Private _listaPedidos As ColeccionFiltrable
    Public Property ListaPedidos() As ColeccionFiltrable
        Get
            Return _listaPedidos
        End Get
        Set(ByVal value As ColeccionFiltrable)
            Dim unused = SetProperty(_listaPedidos, value)
        End Set
    End Property

    Private _listaPedidosPendientes As ObservableCollection(Of ResumenPedido)
    Public Property ListaPedidosPendientes As ObservableCollection(Of ResumenPedido)
        Get
            Return _listaPedidosPendientes
        End Get
        Set(ByVal value As ObservableCollection(Of ResumenPedido))
            Dim unused = SetProperty(_listaPedidosPendientes, value)
        End Set
    End Property

    Private _mostrarPresupuestos As Boolean = False
    Public Property mostrarPresupuestos As Boolean
        Get
            Return _mostrarPresupuestos
        End Get
        Set(value As Boolean)
            If value <> _mostrarPresupuestos Then
                Dim unused = SetProperty(_mostrarPresupuestos, value)
                'listaPedidosOriginal = Nothing
                'ListaPedidos = Nothing
                ListaPedidos.ListaOriginal = Nothing
                mostrarSoloPendientes = False
                mostrarSoloPicking = False
                mostrarSoloRetenidos = False
                cmdCargarListaPedidos.Execute(Nothing)
            End If
        End Set
    End Property

    Private _mostrarSoloPendientes As Boolean = False
    Public Property mostrarSoloPendientes As Boolean
        Get
            Return _mostrarSoloPendientes
        End Get
        Set(value As Boolean)
            If value <> _mostrarSoloPendientes Then
                Dim unused = SetProperty(_mostrarSoloPendientes, value)
                ListaPedidos.Lista = If(value,
                    New ObservableCollection(Of IFiltrableItem)(ListaPedidos.Lista.Where(Function(l) CType(l, ResumenPedido).tienePendientes)),
                    ListaPedidos.ListaOriginal)

            End If
        End Set
    End Property

    Private _mostrarSoloPicking As Boolean = False
    Public Property mostrarSoloPicking As Boolean
        Get
            Return _mostrarSoloPicking
        End Get
        Set(value As Boolean)
            If value <> _mostrarSoloPicking Then
                Dim unused = SetProperty(_mostrarSoloPicking, value)
                ListaPedidos.Lista = If(value,
                    New ObservableCollection(Of IFiltrableItem)(ListaPedidos.Lista.Where(Function(l) CType(l, ResumenPedido).tienePicking)),
                    ListaPedidos.ListaOriginal)

            End If
        End Set
    End Property

    ' Sugerencia 1184 (Paloma): solo los pedidos con una retención viva (NestoAPI#698), igual que las otras casillas.
    Private _mostrarSoloRetenidos As Boolean = False
    Public Property mostrarSoloRetenidos As Boolean
        Get
            Return _mostrarSoloRetenidos
        End Get
        Set(value As Boolean)
            If value <> _mostrarSoloRetenidos Then
                Dim unused = SetProperty(_mostrarSoloRetenidos, value)
                ListaPedidos.Lista = If(value,
                    New ObservableCollection(Of IFiltrableItem)(ListaPedidos.Lista.Where(Function(l) CType(l, ResumenPedido).estaRetenido)),
                    ListaPedidos.ListaOriginal)

            End If
        End Set
    End Property

    ''' <summary>
    ''' Unir dos pedidos grandes tarda (18/11/26, pedidos 930591 y 930717): sin indicador parecía que no hacía nada y se
    ''' volvía a pulsar, y cada reintento llegaba con la copia vieja del pedido («X ha modificado el pedido»).
    ''' </summary>
    Private _estaUniendoPedidos As Boolean
    Public Property EstaUniendoPedidos As Boolean
        Get
            Return _estaUniendoPedidos
        End Get
        Private Set(value As Boolean)
            If SetProperty(_estaUniendoPedidos, value) Then
                OnPropertyChanged(NameOf(EstaOcupada))
                OnPropertyChanged(NameOf(TextoOcupada))
            End If
        End Set
    End Property

    ''' <summary>La lista está ocupada: cargando o uniendo pedidos (lo pinta el indicador de la vista).</summary>
    Public ReadOnly Property EstaOcupada As Boolean
        Get
            Return estaCargandoListaPedidos OrElse EstaUniendoPedidos
        End Get
    End Property

    Public ReadOnly Property TextoOcupada As String
        Get
            Return If(EstaUniendoPedidos, "Uniendo los pedidos; puede tardar si son grandes...", "Cargando Lista Pedidos...")
        End Get
    End Property

    Private _pedidoPendienteUnir As ResumenPedido
    Public Property PedidoPendienteUnir As ResumenPedido
        Get
            Return _pedidoPendienteUnir
        End Get
        Set(value As ResumenPedido)
            Dim unused2 = SetProperty(_pedidoPendienteUnir, value)
            If Not IsNothing(value) Then
                UnirPedidoSeleccionadoAsync(value)
            End If
        End Set
    End Property

    ''' <summary>
    ''' Nesto#416: antes esto vivía en el setter y llamaba al servicio SIN Await, así que el Catch
    ''' no podía saltar nunca y el mensaje "se han unido correctamente" salía SIEMPRE, aunque el
    ''' servidor hubiera rechazado la unión (los pedidos quedaban sin unir y nadie se enteraba).
    ''' Además, si el rechazo es por validación de precios/descuentos, ahora se ofrece unir de
    ''' todas formas a los usuarios autorizados, igual que al crear un pedido.
    ''' </summary>
    Friend Async Function UnirPedidoSeleccionadoAsync(pedidoAUnir As ResumenPedido) As Task
        If EstaUniendoPedidos Then
            Return ' ya hay una unión en marcha: no se lanza otra
        End If
        Dim pedidoDestino As ResumenPedido = TryCast(ListaPedidos.ElementoSeleccionado, ResumenPedido)
        If IsNothing(pedidoDestino) Then
            Return
        End If

        Dim mensajeConfirmacion As String = String.Format("Se van a unir los pedidos {0} y {1}, manteniendo los datos de cabecera del {0}", pedidoAUnir.numero, pedidoDestino.numero)
        Dim continuar As Boolean
        dialogService.ShowConfirmation("Unir pedidos", mensajeConfirmacion, Sub(r)
                                                                                continuar = r.Result = ResultadoBoton.OK
                                                                            End Sub)
        If Not continuar Then
            Return
        End If

        EstaUniendoPedidos = True
        Try
            ' VB no admite Await dentro de un Catch: se guarda la excepción y se decide fuera
            ' (mismo patrón que PlantillaVentaViewModel al crear el pedido).
            Dim errorValidacion As ValidationException = Nothing
            Try
                Await servicio.UnirPedidos(pedidoAUnir.empresa, pedidoAUnir.numero, pedidoDestino.numero)
            Catch ex As ValidationException
                errorValidacion = ex
            End Try

            If errorValidacion IsNot Nothing Then
                Dim confirmarSinValidar As Boolean
                EstaUniendoPedidos = False ' mientras se pregunta, sin indicador
                dialogService.ShowConfirmation("Pedido no válido", errorValidacion.Message & vbCrLf & "¿Desea unirlos de todos modos?", Sub(r)
                                                                                                                                          confirmarSinValidar = r.Result = ResultadoBoton.OK
                                                                                                                                      End Sub)
                If Not confirmarSinValidar Then
                    Throw errorValidacion
                End If
                ' NestoAPI#324: el flag viaja aparte porque aquí se unen dos pedidos EXISTENTES
                ' (no hay DTO de ampliación donde ponerlo)
                EstaUniendoPedidos = True
                Await servicio.UnirPedidos(pedidoAUnir.empresa, pedidoAUnir.numero, pedidoDestino.numero, sinPasarValidacion:=True)
            End If

            ' La unión YA está hecha en el servidor: un fallo al refrescar la vista no puede
            ' reportarse como si la unión hubiera fallado (sería mentir en la otra dirección).
            Try
                Await CargarResumenSeleccionado()
            Catch exRefresco As Exception
                ' Se ignora a propósito: el pedido está unido, solo no se ha podido refrescar
            End Try

            ' Antes usaba ShowDialog(mensaje), que en Prism interpreta el texto como NOMBRE de la
            ' vista de diálogo (no existe): el aviso de éxito no llegaba a mostrarse bien.
            EstaUniendoPedidos = False
            dialogService.ShowNotification("Pedidos unidos", String.Format("Se han unido los pedidos {0} y {1} correctamente", pedidoAUnir.numero, pedidoDestino.numero))
        Catch ex As Exception
            EstaUniendoPedidos = False ' antes del aviso: el diálogo no debe quedar detrás del indicador
            dialogService.ShowError(ex.Message)
        Finally
            EstaUniendoPedidos = False
        End Try
    End Function

    ''' <summary>
    ''' Novedades 1283: el pedido se ha borrado desde su detalle. Sale de la lista (y de la lista sin filtrar) sin recargarla.
    ''' Sugerencia 1558 (Carlos, 02/12/26): si era el elegido, se elige OTRO —el siguiente de la lista que se ve, con el filtro que
    ''' haya, o el anterior si era el último— y el detalle carga ese; antes se quedaba el esqueleto vacío del pedido borrado. Si la
    ''' lista se queda vacía, el detalle queda limpio, como cuando no hay ningún pedido elegido.
    ''' </summary>
    Friend Sub OnPedidoBorrado(mensaje As PedidoBorradoMensaje)
        If mensaje Is Nothing OrElse ListaPedidos Is Nothing Then
            Return
        End If
        Dim esEse As Func(Of IFiltrableItem, Boolean) =
            Function(item)
                Dim resumen = TryCast(item, ResumenPedido)
                Return resumen IsNot Nothing AndAlso resumen.numero = mensaje.Numero AndAlso
                    String.Equals(resumen.empresa?.Trim(), mensaje.Empresa?.Trim(), StringComparison.OrdinalIgnoreCase)
            End Function
        Dim eraElElegido As Boolean = ListaPedidos.ElementoSeleccionado IsNot Nothing AndAlso esEse(ListaPedidos.ElementoSeleccionado)
        ' Se elige el otro ANTES de quitar el borrado: si se quita primero, la rejilla deja la selección vacía y el detalle se
        ' recargaría con el pedido vacío.
        Dim otro As IFiltrableItem = If(eraElElegido, PedidoAElegirTrasBorrar(ListaPedidos.Lista, esEse), Nothing)
        If eraElElegido AndAlso otro IsNot Nothing Then
            ListaPedidos.ElementoSeleccionado = otro
        End If
        Dim colecciones = {ListaPedidos.ListaOriginal, ListaPedidos.ListaFijada, ListaPedidos.Lista}.
            Where(Function(c) c IsNot Nothing).Distinct().ToList()
        For Each coleccion In colecciones
            For Each item In coleccion.Where(esEse).ToList()
                Dim unused = coleccion.Remove(item)
            Next
        Next
        If eraElElegido AndAlso otro Is Nothing Then
            ListaPedidos.ElementoSeleccionado = Nothing
            NavegacionAmbito?.QuitarVistas("DetallePedidoRegion")
        End If
    End Sub

    ''' <summary>
    ''' PURA (sugerencia 1558). El pedido que se elige al borrar el elegido: el siguiente de la lista que se ve o, si era el último, el
    ''' anterior. Nothing si no queda ninguno (o el borrado no estaba en la lista que se ve: entonces no hay «siguiente»).
    ''' </summary>
    Friend Shared Function PedidoAElegirTrasBorrar(listaVisible As IList(Of IFiltrableItem), esElBorrado As Func(Of IFiltrableItem, Boolean)) As IFiltrableItem
        If listaVisible Is Nothing OrElse esElBorrado Is Nothing Then
            Return Nothing
        End If
        Dim posicion As Integer = -1
        For i = 0 To listaVisible.Count - 1
            If esElBorrado(listaVisible(i)) Then
                posicion = i
                Exit For
            End If
        Next
        If posicion < 0 Then
            Return Nothing
        End If
        For i = posicion + 1 To listaVisible.Count - 1
            If Not esElBorrado(listaVisible(i)) Then
                Return listaVisible(i)
            End If
        Next
        For i = posicion - 1 To 0 Step -1
            If Not esElBorrado(listaVisible(i)) Then
                Return listaVisible(i)
            End If
        Next
        Return Nothing
    End Function

    Private _navegacionAmbito As IServicioNavegacion
    Public Property NavegacionAmbito As IServicioNavegacion Implements IConAmbitoNavegacion.NavegacionAmbito
        Get
            Return _navegacionAmbito
        End Get
        Set(value As IServicioNavegacion)
            Dim unused = SetProperty(_navegacionAmbito, value)
        End Set
    End Property

    Public ReadOnly Property TextoUnirPedido As String
        Get
            Return If(IsNothing(ListaPedidosPendientes) OrElse ListaPedidosPendientes.Count = 0,
                String.Empty,
                String.Format("Unir ({0})", ListaPedidosPendientes.Count))
        End Get
    End Property


    ' Issue #324: Totales de pedidos seleccionados
    Public ReadOnly Property TotalBaseImponibleSeleccionados As Decimal
        Get
            Return PedidosSeleccionados.Sum(Function(p) p.baseImponible)
        End Get
    End Property

    Public ReadOnly Property TotalSeleccionados As Decimal
        Get
            Return PedidosSeleccionados.Sum(Function(p) p.total)
        End Get
    End Property

    Public ReadOnly Property TotalIvaSeleccionados As Decimal
        Get
            Return TotalSeleccionados - TotalBaseImponibleSeleccionados
        End Get
    End Property

    Public ReadOnly Property NumeroSeleccionados As Integer
        Get
            Return PedidosSeleccionados.Count
        End Get
    End Property

    Public ReadOnly Property HayPedidosSeleccionados As Boolean
        Get
            Return NumeroSeleccionados > 0
        End Get
    End Property

    Private ReadOnly Property PedidosSeleccionados As List(Of ResumenPedido)
        Get
            If IsNothing(ListaPedidos) OrElse IsNothing(ListaPedidos.Lista) Then
                Return New List(Of ResumenPedido)
            End If
            Return ListaPedidos.Lista.OfType(Of ResumenPedido).Where(Function(p) p.estaSeleccionado).ToList()
        End Get
    End Property

    Public Sub RecalcularTotalesSeleccionados()
        OnPropertyChanged(NameOf(TotalBaseImponibleSeleccionados))
        OnPropertyChanged(NameOf(TotalSeleccionados))
        OnPropertyChanged(NameOf(TotalIvaSeleccionados))
        OnPropertyChanged(NameOf(NumeroSeleccionados))
        OnPropertyChanged(NameOf(HayPedidosSeleccionados))
    End Sub

#End Region

#Region "Comandos"

    Public Property RecalcularTotalesCommand As RelayCommand

    ''' <summary>
    ''' Nesto#397: abre el pedido seleccionado en la PlantillaVenta en modo edición (al guardar
    ''' hará PUT sobre el pedido). Los pedidos facturados los rechaza el servidor con mensaje claro.
    ''' </summary>
    Public Property ModificarConPlantillaCommand As RelayCommand(Of ResumenPedido)

    Private Sub OnModificarConPlantilla(resumen As ResumenPedido)
        If resumen Is Nothing OrElse resumen.numero = 0 OrElse resumen.esNuevo Then
            Return
        End If
        Dim parameters As New ParametrosNavegacion From {
            {"pedidoAModificar", resumen.numero},
            {"empresaPedido", resumen.empresa}
        }
        navegacion.RequestNavigate("MainRegion", "PlantillaVentaView", parameters)
    End Sub

    Private _cancelarCreacionCommand As RelayCommand
    Public Property CancelarCreacionCommand As RelayCommand
        Get
            Return _cancelarCreacionCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cancelarCreacionCommand, value)
        End Set
    End Property

    Private Sub OnCancelarCreacion()
        CancelarCreacionPedido()
    End Sub

    Private _cmdCargarListaPedidos As RelayCommand
    Public Property cmdCargarListaPedidos As RelayCommand
        Get
            Return _cmdCargarListaPedidos
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCargarListaPedidos, value)
        End Set
    End Property
    Private Async Sub OnCargarListaPedidos()
        If Not IsNothing(ListaPedidos) AndAlso Not IsNothing(ListaPedidos.Lista) AndAlso ListaPedidos.Lista.Any Then
            Return
        End If
        Try
            estaCargandoListaPedidos = True
            vendedor = Await configuracion.leerParametro("1", "Vendedor")
            If Not String.IsNullOrWhiteSpace(vendedor) Then
                Dim verTodos As String = Await configuracion.leerParametro("1", "PermitirVerTodosLosPedidos")
                If verTodos = "1" Then
                    vendedor = String.Empty
                End If
            End If
            ListaPedidos.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(Await servicio.cargarListaPedidos(vendedor, verTodosLosVendedores, mostrarPresupuestos))
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        Finally
            estaCargandoListaPedidos = False
            ListaPedidos.RefrescarFiltro()
        End Try
    End Sub


    Private _crearPedidoCommand As RelayCommand
    Public Property CrearPedidoCommand As RelayCommand
        Get
            Return _crearPedidoCommand
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_crearPedidoCommand, value)
        End Set
    End Property
    Private Async Sub OnCrearPedido()
        Try
            ' Crear un nuevo ResumenPedido para el pedido en creación
            Dim nuevoResumen As ResumenPedido = Await CrearResumenPedidoNuevo()

            ' Añadirlo a la lista (temporalmente, sin guardarlo en BD aún)
            ListaPedidos.ListaOriginal.Insert(0, nuevoResumen)
            ListaPedidos.RefrescarFiltro()

            ' Seleccionarlo para que se navegue automáticamente al detalle
            ListaPedidos.ElementoSeleccionado = nuevoResumen

        Catch ex As Exception
            dialogService.ShowError("Error al crear nuevo pedido: " & ex.Message)
        End Try
    End Sub

#End Region

#Region "Funciones auxiliares"
    ''' <summary>
    ''' Nesto#588 (NestoAPI#764): ¿alguna línea viva (de -1 a 1) tiene fecha de entrega posterior a la fecha mínima del pedido?
    ''' </summary>
    Friend Shared Function TieneFechasFuturas(lineas As IEnumerable(Of LineaPedidoVentaDTO), fechaMinima As Date) As Boolean
        Return lineas IsNot Nothing AndAlso lineas.Any(Function(c) c IsNot Nothing AndAlso c.estado >= -1 AndAlso c.estado <= 1 AndAlso c.fechaEntrega > fechaMinima)
    End Function

    ''' <summary>
    ''' Nesto#588 (NestoAPI#764): la fecha de entrega mínima la calcula la API (con el código postal de entrega: los pedidos de
    ''' ruta interna con día de reparto van al próximo día de su ruta). Si la API falla, el cálculo de siempre.
    ''' </summary>
    Friend Async Function FechaEntregaMinima(ruta As String, codigoPostal As String) As Task(Of Date)
        Try
            Return Await servicio.CalcularFechaEntregaAjustada(Date.Now, ruta, String.Empty, codigoPostal)
        Catch ex As Exception
            Return FechaEntregaAjustada(Date.Today, ruta) ' Date.Today: con Date.Now devolvía la hora de ahora (Nesto#588)
        End Try
    End Function

    ''' <summary>El cálculo viejo (hoy o mañana según la hora): solo si la API no contesta (Nesto#588).</summary>
    Private Function FechaEntregaAjustada(fecha As Date, ruta As String) As Date
        Dim fechaMinima = If(ruta <> Constantes.Pedidos.RUTA_GLOVO AndAlso EsRutaConPortes(ruta),
            DirectCast(IIf(Date.Now.Hour < Constantes.Picking.HORA_MAXIMA_AMPLIAR_PEDIDOS, Date.Today, Date.Today.AddDays(1)), Date),
            Date.Today)
        Return IIf(fechaMinima < fecha, fecha, fechaMinima)
    End Function
    Private Function EsRutaConPortes(ruta As String) As Boolean
        Return IsNothing(ruta) OrElse ruta.Trim = "FW" OrElse ruta.Trim = "00" OrElse ruta.Trim = "16" OrElse ruta.Trim = "AT" OrElse ruta.Trim = "OT"
    End Function

    ''' <summary>
    ''' Nesto#588 (revisión 30/10): el resumen recién seleccionado que viene de la lista de la API, que ya trae «fechas futuras»
    ''' calculado en el servidor con la misma regla. Al cargarlo en el detalle no hace falta pedir la fecha mínima otra vez.
    ''' </summary>
    Private _resumenRecienSeleccionadoDeLaLista As ResumenPedido

    Private Sub RecordarResumenDeLaLista()
        Dim resumen = TryCast(ListaPedidos.ElementoSeleccionado, ResumenPedido)
        _resumenRecienSeleccionadoDeLaLista = If(resumen IsNot Nothing AndAlso Not resumen.esNuevo AndAlso resumen.numero > 0 AndAlso
            ListaPedidos.ListaOriginal IsNot Nothing AndAlso ListaPedidos.ListaOriginal.Contains(resumen), resumen, Nothing)
    End Sub

    Private Async Sub ActualizarResumen(pedido As PedidoVentaDTO, esCarga As Boolean)
        Await ActualizarResumenAsync(pedido, esCarga)
    End Sub

    Friend Async Function ActualizarResumenAsync(pedido As PedidoVentaDTO, Optional esCarga As Boolean = False) As Task
        If IsNothing(pedido) OrElse IsNothing(ListaPedidos.ElementoSeleccionado) OrElse pedido.numero <> CType(ListaPedidos.ElementoSeleccionado, ResumenPedido).numero Then
            Return
        End If
        Dim resumen = CType(ListaPedidos.ElementoSeleccionado, ResumenPedido)
        ' Nesto#588 (revisión 30/10): si solo se ha cargado el pedido que se acaba de elegir en la lista, «fechas futuras» ya lo
        ' mandó la API en la lista; se pide la fecha mínima solo si el pedido ha cambiado (o no viene de la lista).
        Dim usarElDatoDeLaLista As Boolean = esCarga AndAlso resumen Is _resumenRecienSeleccionadoDeLaLista
        _resumenRecienSeleccionadoDeLaLista = Nothing
        resumen.baseImponible = pedido.BaseImponible
        resumen.contacto = pedido.contacto
        resumen.vendedor = pedido.vendedor
        resumen.fecha = pedido.fecha
        resumen.cliente = pedido.cliente
        resumen.tienePicking = pedido.Lineas.Any(Function(p) p.picking <> 0 AndAlso p.estado < Constantes.LineasPedido.ESTADO_ALBARAN)
        resumen.tieneProductos = pedido.Lineas.Any(Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1)
        resumen.tienePendientes = pedido.Lineas.Any(Function(l) l.estado = Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE)
        resumen.estaRetenido = RetencionPedido.EstaRetenido(pedido) ' Sugerencia 1184
        ' Nesto#588: «fechas futuras» lo manda la API en el pedido (GET, crear y modificar) con la regla de la lista
        If pedido.tieneFechasFuturas.HasValue Then
            resumen.tieneFechasFuturas = pedido.tieneFechasFuturas.Value
            Return
        End If
        ' API vieja (o pedido que no viene de la API): como antes, con la fecha mínima de la API (NestoAPI#764)
        If usarElDatoDeLaLista Then
            Return
        End If
        resumen.tieneFechasFuturas = TieneFechasFuturas(pedido.Lineas, Await FechaEntregaMinima(pedido.ruta, resumen.codPostal))
    End Function

    Private Async Function CargarResumenSeleccionado() As Task
        ' Nesto#426-patrón: este método se invoca FIRE-AND-FORGET (al seleccionar un pedido en la
        ' lista y desde el evento SacarPicking, sin Await), así que un fallo interno —p.ej. el
        ' timeout de CargarPedidosPendientes cuando hay un bloqueo— escapaba como
        ' UnobservedTaskException (rethrow del finalizer). La navegación al detalle ya se hizo
        ' arriba; los pendientes son solo un enriquecimiento, así que se ignora con traza.
        Try
        Dim parameters As New ParametrosNavegacion From {
            {"resumenPedidoParameter", CType(ListaPedidos.ElementoSeleccionado, ResumenPedido)}
        }
        ' SingleActiveRegion + IsNavigationTarget=>False acumulaba la vista detalle anterior en
        ' region.Views al navegar a otro pedido (solo desactivada, no eliminada). Cada pedido
        ' abierto dejaba su DataGrid + bindings + handlers vivos. Quitamos las vistas previas
        ' antes de la navegación nueva.
        NavegacionAmbito.QuitarVistas("DetallePedidoRegion")
        ' Sugerencia 1558: sin pedido elegido no se abre el detalle (salía el esqueleto vacío, con sus bandas y botones sin pedido)
        If IsNothing(ListaPedidos.ElementoSeleccionado) Then
            ListaPedidosPendientes = New ObservableCollection(Of ResumenPedido)()
            OnPropertyChanged(NameOf(TextoUnirPedido))
            Return
        End If
        NavegacionAmbito.RequestNavigate("DetallePedidoRegion", "DetallePedidoView", parameters)
        If Not IsNothing(ListaPedidos.ElementoSeleccionado) Then
            Dim resumenSeleccionado = CType(ListaPedidos.ElementoSeleccionado, ResumenPedido)
            empresaSeleccionada = resumenSeleccionado.empresa

            If Not resumenSeleccionado.esNuevo AndAlso resumenSeleccionado.numero > 0 Then
                Dim pendientes As ObservableCollection(Of Integer) = Await servicio.CargarPedidosPendientes(resumenSeleccionado.empresa, resumenSeleccionado.cliente)
                ListaPedidosPendientes = New ObservableCollection(Of ResumenPedido)(pendientes.Where(Function(p) p <> resumenSeleccionado.numero).Select(Function(p) New ResumenPedido With {
                    .empresa = resumenSeleccionado.empresa,
                    .numero = p
                }))
            Else
                ListaPedidosPendientes = New ObservableCollection(Of ResumenPedido)()
            End If

            OnPropertyChanged(NameOf(TextoUnirPedido))
            OnPropertyChanged(NameOf(EstaCreandoPedido))
            OnPropertyChanged(NameOf(EstaCreandoPedidoInvertida))
        End If
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"[ListaPedidos] No se pudo cargar el resumen seleccionado: {ex.Message}")
        End Try
    End Function

    Public Async Function cargarPedidoPorDefecto() As Task(Of ResumenPedido)
        Dim empresaDefecto As String = Await configuracion.leerParametro("1", "EmpresaPorDefecto")
        Dim pedidoDefecto As String = Await configuracion.leerParametro(empresaDefecto, "UltNumPedidoVta")
        Dim nuevoResumen As New ResumenPedido With {
            .empresa = empresaDefecto,
            .numero = pedidoDefecto
        }
        Return nuevoResumen
    End Function

    Private Async Function CrearResumenPedidoNuevo() As Task(Of ResumenPedido)
        Dim empresaDefecto As String = Await configuracion.leerParametro("1", "EmpresaPorDefecto")
        Dim vendedorDefecto As String = Await configuracion.leerParametro("1", "Vendedor")

        ' Crear un ResumenPedido con valores por defecto para nuevo pedido
        Dim nuevoResumen As New ResumenPedido With {
            .empresa = empresaDefecto,
            .numero = 0, ' Número 0 indica que es un pedido nuevo sin guardar
            .fecha = Date.Today,
            .vendedor = vendedorDefecto,
            .baseImponible = 0,
            .contacto = String.Empty,
            .cliente = String.Empty,
            .nombre = "[NUEVO PEDIDO]", ' Texto que se mostrará en la lista
            .tienePicking = False,
            .tienePendientes = False,
            .tieneFechasFuturas = False,
            .tieneProductos = False,
            .esNuevo = True ' Propiedad adicional para identificar pedidos nuevos
        }

        Return nuevoResumen
    End Function

    ' Método para eliminar un pedido nuevo si el usuario cancela la creación
    Public Sub CancelarCreacionPedido()
        If Not IsNothing(ListaPedidos.ElementoSeleccionado) AndAlso
           TypeOf ListaPedidos.ElementoSeleccionado Is ResumenPedido AndAlso
           CType(ListaPedidos.ElementoSeleccionado, ResumenPedido).numero = 0 Then

            Dim unused = ListaPedidos.ListaOriginal.Remove(ListaPedidos.ElementoSeleccionado)
            ListaPedidos.RefrescarFiltro()

            ' Seleccionar el primer elemento válido si existe
            ListaPedidos.ElementoSeleccionado = If(ListaPedidos.ListaOriginal.Count > 0, ListaPedidos.ListaOriginal.First(), Nothing)
        End If
    End Sub

    ' Método para confirmar la creación y actualizar el resumen con el número real
    Public Sub ConfirmarCreacionPedido(numeroPedidoReal As Integer)
        If Not IsNothing(ListaPedidos.ElementoSeleccionado) AndAlso
           TypeOf ListaPedidos.ElementoSeleccionado Is ResumenPedido AndAlso
           CType(ListaPedidos.ElementoSeleccionado, ResumenPedido).numero = 0 Then

            Dim resumen = CType(ListaPedidos.ElementoSeleccionado, ResumenPedido)
            resumen.numero = numeroPedidoReal
            resumen.nombre = $"Pedido {numeroPedidoReal}" ' O el formato que uses
            resumen.esNuevo = False

            ' Notificar cambios en las propiedades
            OnPropertyChanged(NameOf(ListaPedidos))
        End If
    End Sub

    Public Sub NotificarPedidoGuardado(numeroPedidoReal As Integer)
        ConfirmarCreacionPedido(numeroPedidoReal)
        RaiseEvent PedidoCreadoConfirmado(numeroPedidoReal)
        OnPropertyChanged(NameOf(EstaCreandoPedido))
        OnPropertyChanged(NameOf(EstaCreandoPedidoInvertida))
    End Sub

    Public Sub NotificarCancelacionCreacion()
        CancelarCreacionPedido()
        RaiseEvent PedidoCreacionCancelada()
        OnPropertyChanged(NameOf(EstaCreandoPedido))
        OnPropertyChanged(NameOf(EstaCreandoPedidoInvertida))
    End Sub

    Private Async Sub OnPedidoCreado(eventArgs As PedidoCreadoEventArgs)
        ' Usar el ElementoSeleccionado si es un pedido nuevo (numero = 0)
        ' Esto maneja correctamente el caso de estar creando el pedido actual
        Dim resumenEnCreacion As ResumenPedido = Nothing

        If Not IsNothing(ListaPedidos.ElementoSeleccionado) AndAlso
           TypeOf ListaPedidos.ElementoSeleccionado Is ResumenPedido Then

            Dim resumenSeleccionado = CType(ListaPedidos.ElementoSeleccionado, ResumenPedido)
            If resumenSeleccionado.numero = 0 AndAlso resumenSeleccionado.empresa = eventArgs.Pedido.empresa Then
                resumenEnCreacion = resumenSeleccionado
            End If
        End If

        If IsNothing(resumenEnCreacion) Then
            Return
        End If

        ' Actualizar el ResumenPedido temporal con los datos reales del pedido guardado
        resumenEnCreacion.numero = eventArgs.Pedido.numero
        resumenEnCreacion.cliente = eventArgs.Pedido.cliente
        resumenEnCreacion.contacto = eventArgs.Pedido.contacto
        resumenEnCreacion.nombre = eventArgs.NombreCliente
        resumenEnCreacion.direccion = eventArgs.DireccionCliente
        resumenEnCreacion.direccionCompleta = eventArgs.DireccionCompletaCliente
        resumenEnCreacion.codPostal = eventArgs.CodigoPostal
        resumenEnCreacion.poblacion = eventArgs.Poblacion
        resumenEnCreacion.provincia = eventArgs.Provincia
        resumenEnCreacion.fecha = eventArgs.Pedido.fecha
        resumenEnCreacion.baseImponible = eventArgs.Pedido.BaseImponible
        resumenEnCreacion.vendedor = eventArgs.Pedido.vendedor
        resumenEnCreacion.esNuevo = False ' Ya no es nuevo, está persistido

        ' Actualizar propiedades calculadas
        ' Usar el valor calculado en el evento para tieneProductos
        resumenEnCreacion.tieneProductos = eventArgs.TieneProductos

        If Not IsNothing(eventArgs.Pedido.Lineas) AndAlso eventArgs.Pedido.Lineas.Any() Then
            resumenEnCreacion.tienePicking = eventArgs.Pedido.Lineas.Any(Function(p) p.picking <> 0 AndAlso p.estado < Constantes.LineasPedido.ESTADO_ALBARAN)
            resumenEnCreacion.tienePendientes = eventArgs.Pedido.Lineas.Any(Function(l) l.estado = Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE)
        Else
            resumenEnCreacion.tienePicking = False
            resumenEnCreacion.tieneFechasFuturas = False
            resumenEnCreacion.tienePendientes = False
        End If

        ' Notificar cambios en la UI
        OnPropertyChanged(NameOf(EstaCreandoPedido))
        OnPropertyChanged(NameOf(EstaCreandoPedidoInvertida))
        OnPropertyChanged(NameOf(ListaPedidos))

        ' Nesto#588: «fechas futuras» lo manda la API al crear el pedido, con la regla de la lista
        If eventArgs.Pedido.tieneFechasFuturas.HasValue Then
            resumenEnCreacion.tieneFechasFuturas = eventArgs.Pedido.tieneFechasFuturas.Value
            Return
        End If
        ' API vieja: como antes, con la fecha mínima de la API (NestoAPI#764). Al final, para no retrasar lo de arriba por la llamada.
        If Not IsNothing(eventArgs.Pedido.Lineas) AndAlso eventArgs.Pedido.Lineas.Any() Then
            resumenEnCreacion.tieneFechasFuturas = TieneFechasFuturas(eventArgs.Pedido.Lineas, Await FechaEntregaMinima(eventArgs.Pedido.ruta, eventArgs.CodigoPostal))
        End If
    End Sub

#End Region
End Class

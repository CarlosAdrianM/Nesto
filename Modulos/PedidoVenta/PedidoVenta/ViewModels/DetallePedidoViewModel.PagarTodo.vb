Imports System.Collections.ObjectModel
Imports CommunityToolkit.Mvvm.ComponentModel
Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>
''' Novedad 1564 (Carlos 10/12/26): «Pagar todo y servir lo que falta» en un pedido de tienda. La clienta paga todo, se lleva lo que hay
''' en la tienda y lo que falta se le sirve cuando haya: por ruta desde Algete o recogiéndolo en la tienda. La API calcula lo que se lleva y
''' lo que queda (el «recoger» de cada línea, que aquí sigue siendo de solo lectura); aquí solo se elige la entrega, se enseña el ensayo y se
''' confirma. Después, el albarán y la factura de siempre.
''' Novedad 1711 (Carlos 17/12/26): con la lista de líneas vivas y su casilla «No se lo lleva hoy» (sin marcar por defecto) se dice lo que
''' la clienta no se lleva aunque haya stock; viaja en el ensayo y en el de verdad. Al recargar o cambiar de pedido, se desmarca todo.
''' </summary>
Partial Public Class DetallePedidoViewModel

    Public Const TITULO_PAGAR_TODO As String = "Pagar todo y servir lo que falta"

    Public Property PagarTodoYServirLoQueFaltaCommand As AsyncRelayCommand

    Private _pagandoTodo As Boolean

    Private Sub InicializarPagarTodo()
        PagarTodoYServirLoQueFaltaCommand = New AsyncRelayCommand(AddressOf PagarTodoYServirLoQueFaltaAsync,
            Function() PuedePagarTodoYServirLoQueFalta AndAlso EntregaLoQueFalta IsNot Nothing AndAlso Not _pagandoTodo)
    End Sub

    ''' <summary>
    ''' Se ve en un pedido de tienda grabado (no nota de entrega) con alguna línea de producto viva, todas en Alcobendas o en Reina, y para los
    ''' grupos que facturan. Lo demás (stock, presupuesto…) lo mira la API y dice el motivo.
    ''' </summary>
    Public ReadOnly Property PuedePagarTodoYServirLoQueFalta As Boolean
        Get
            Return pedido IsNot Nothing AndAlso pedido.numero <> 0 AndAlso Not pedido.notaEntrega AndAlso EsGrupoQuePuedeFacturar AndAlso
                EsPedidoDeTiendaConLineasVivas(pedido.Model?.Lineas)
        End Get
    End Property

    ''' <summary>Líneas de producto vivas (−1 o 1, cantidad positiva, sin picking ni facturar) y TODAS de una tienda (ALC o REI).</summary>
    Friend Shared Function EsPedidoDeTiendaConLineasVivas(lineas As IEnumerable(Of LineaPedidoVentaDTO)) As Boolean
        Dim vivas As List(Of LineaPedidoVentaDTO) = LineasVivas(lineas)
        Return vivas.Any() AndAlso vivas.All(Function(l) RecogeEnTiendaReglas.AlmacenObligaARecoger(l.almacen))
    End Function

    ''' <summary>Las líneas de producto vivas: −1 o 1, cantidad positiva, sin picking ni facturar.</summary>
    Friend Shared Function LineasVivas(lineas As IEnumerable(Of LineaPedidoVentaDTO)) As List(Of LineaPedidoVentaDTO)
        If lineas Is Nothing Then
            Return New List(Of LineaPedidoVentaDTO)()
        End If
        Return lineas.Where(Function(l) l IsNot Nothing AndAlso If(l.tipoLinea, CByte(0)) = 1 AndAlso
            Not String.IsNullOrWhiteSpace(l.Producto) AndAlso l.Cantidad > 0 AndAlso
            l.estado >= Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE AndAlso l.estado <= Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO AndAlso
            l.picking = 0 AndAlso Not l.yaFacturado).ToList()
    End Function

    ''' <summary>
    ''' Novedad 1711: las líneas vivas del pedido con la casilla «No se lo lleva hoy» (sin marcar). Se rehace al cargar o cambiar de pedido.
    ''' </summary>
    Public ReadOnly Property LineasNoSeLlevaHoy As New ObservableCollection(Of LineaNoSeLlevaHoyViewModel)()

    ''' <summary>Novedad 1711: las marcadas, para la petición (vacía si no hay ninguna: la petición de antes).</summary>
    Friend Function LineasMarcadasNoSeLlevaHoy() As List(Of LineaNoSeLlevaHoyDTO)
        Return LineasNoSeLlevaHoy.Where(Function(l) l.NoSeLlevaHoy).
            Select(Function(l) New LineaNoSeLlevaHoyDTO With {.NumeroOrden = l.NumeroOrden, .Unidades = l.Unidades}).ToList()
    End Function

    Private Sub RehacerLineasNoSeLlevaHoy()
        LineasNoSeLlevaHoy.Clear()
        If Not PuedePagarTodoYServirLoQueFalta Then
            Return
        End If
        For Each linea In LineasVivas(pedido?.Model?.Lineas).OrderBy(Function(l) l.id)
            LineasNoSeLlevaHoy.Add(New LineaNoSeLlevaHoyViewModel(linea.id, linea.Producto?.Trim(), linea.texto?.Trim(), CInt(linea.Cantidad)))
        Next
    End Sub

    Private _entregaLoQueFalta As String
    ''' <summary>«Ruta» o «RecogeEnTienda»; Nothing hasta que se elige (el botón no se puede pulsar sin elegir).</summary>
    Public Property EntregaLoQueFalta As String
        Get
            Return _entregaLoQueFalta
        End Get
        Set(value As String)
            If SetProperty(_entregaLoQueFalta, value) Then
                OnPropertyChanged(NameOf(EntregaPorRuta))
                OnPropertyChanged(NameOf(EntregaRecogeEnTienda))
                PagarTodoYServirLoQueFaltaCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    ''' <summary>Para el botón de opción «Se le envía por ruta».</summary>
    Public Property EntregaPorRuta As Boolean
        Get
            Return _entregaLoQueFalta = EntregasLoQueFalta.RUTA
        End Get
        Set(value As Boolean)
            If value Then
                EntregaLoQueFalta = EntregasLoQueFalta.RUTA
            End If
        End Set
    End Property

    ''' <summary>Para el botón de opción «Lo recoge en la tienda».</summary>
    Public Property EntregaRecogeEnTienda As Boolean
        Get
            Return _entregaLoQueFalta = EntregasLoQueFalta.RECOGE_EN_TIENDA
        End Get
        Set(value As Boolean)
            If value Then
                EntregaLoQueFalta = EntregasLoQueFalta.RECOGE_EN_TIENDA
            End If
        End Set
    End Property

    ''' <summary>Otro pedido en pantalla: se vuelve a elegir la entrega.</summary>
    Friend Sub ReiniciarPagarTodo()
        _entregaLoQueFalta = Nothing
        OnPropertyChanged(NameOf(EntregaLoQueFalta))
        OnPropertyChanged(NameOf(EntregaPorRuta))
        OnPropertyChanged(NameOf(EntregaRecogeEnTienda))
        NotificarPagarTodo()
        RehacerLineasNoSeLlevaHoy() ' Novedad 1711: otro pedido (o el mismo recargado): todo desmarcado
    End Sub

    Friend Sub NotificarPagarTodo()
        OnPropertyChanged(NameOf(PuedePagarTodoYServirLoQueFalta))
        PagarTodoYServirLoQueFaltaCommand?.NotifyCanExecuteChanged()
        ' Novedad 1711: si el apartado deja de verse, sin líneas; si se ve y aún no las tiene (el permiso llega después), se ponen
        If Not PuedePagarTodoYServirLoQueFalta Then
            LineasNoSeLlevaHoy.Clear()
        ElseIf Not LineasNoSeLlevaHoy.Any() Then
            RehacerLineasNoSeLlevaHoy()
        End If
    End Sub

    ''' <summary>El texto de la confirmación: el Mensaje de la API y, si los hay, sus avisos.</summary>
    Friend Shared Function TextoConfirmacionPagarTodo(ensayo As ResultadoPagarTodoYServirLoQueFaltaDTO) As String
        Dim texto As String = If(ensayo?.Mensaje, String.Empty)
        Dim avisos As List(Of String) = If(ensayo?.Avisos, New List(Of String)).Where(Function(a) Not String.IsNullOrWhiteSpace(a)).ToList()
        If avisos.Any() Then
            texto &= vbCrLf & vbCrLf & "Avisos:" & vbCrLf & String.Join(vbCrLf, avisos.Select(Function(a) "  · " & a))
        End If
        Return texto
    End Function

    ''' <summary>
    ''' Guarda antes lo que haya sin guardar, pide el ensayo a la API, enseña qué se lleva hoy y qué queda (por línea) y, si se confirma, lo
    ''' escribe y recarga el pedido. Si la API no puede (por ejemplo, «Hay stock en la tienda para todo el pedido…»), dice el motivo.
    ''' </summary>
    Friend Async Function PagarTodoYServirLoQueFaltaAsync() As Task
        If _pagandoTodo OrElse Not PuedePagarTodoYServirLoQueFalta OrElse EntregaLoQueFalta Is Nothing Then
            Return
        End If
        _pagandoTodo = True
        NotificarPagarTodo()
        Try
            If Not Await VerificarYGuardarCambiosPendientes() Then
                Return
            End If
            Dim empresa As String = pedido.empresa?.Trim()
            Dim numero As Integer = pedido.numero
            Dim entrega As String = EntregaLoQueFalta
            ' Novedad 1711: la MISMA lista en el ensayo y en el de verdad
            Dim noSeLlevaHoy As List(Of LineaNoSeLlevaHoyDTO) = LineasMarcadasNoSeLlevaHoy()

            Dim ensayo As ResultadoPagarTodoYServirLoQueFaltaDTO
            Try
                ensayo = Await servicio.PagarTodoYServirLoQueFalta(empresa, numero, entrega, True, noSeLlevaHoy)
            Catch ex As Exception
                dialogService.ShowError(TextoErrorApi(ex, "No se ha podido calcular lo que falta."))
                Return
            End Try
            If ensayo Is Nothing Then
                dialogService.ShowError("No se ha podido calcular lo que falta.")
                Return
            End If
            If Not dialogService.ShowConfirmationAnswer(TITULO_PAGAR_TODO, TextoConfirmacionPagarTodo(ensayo)) Then
                Return
            End If

            Dim hecho As ResultadoPagarTodoYServirLoQueFaltaDTO
            Try
                hecho = Await servicio.PagarTodoYServirLoQueFalta(empresa, numero, entrega, False, noSeLlevaHoy)
            Catch ex As Exception
                dialogService.ShowError(TextoErrorApi(ex, "No se ha podido guardar lo que falta."))
                Return
            End Try
            Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresa, .numero = numero})
            dialogService.ShowNotification(TITULO_PAGAR_TODO, If(hecho?.Mensaje, "Hecho."))
        Finally
            _pagandoTodo = False
            NotificarPagarTodo()
        End Try
    End Function
End Class

''' <summary>
''' Novedad 1711: una línea viva en «Lo que falta en la tienda», con la casilla «No se lo lleva hoy» y las unidades (por defecto, toda la
''' línea; entre 1 y la cantidad).
''' </summary>
Public Class LineaNoSeLlevaHoyViewModel
    Inherits ObservableObject

    Public Sub New(numeroOrden As Integer, producto As String, texto As String, cantidad As Integer)
        Me.NumeroOrden = numeroOrden
        Me.Producto = producto
        Me.Texto = texto
        Me.Cantidad = cantidad
        _unidades = cantidad
    End Sub

    Public ReadOnly Property NumeroOrden As Integer
    Public ReadOnly Property Producto As String
    Public ReadOnly Property Texto As String
    Public ReadOnly Property Cantidad As Integer

    ''' <summary>«1 de 2» y similar, para la vista.</summary>
    Public ReadOnly Property TextoCantidad As String
        Get
            Return $"de {Cantidad}"
        End Get
    End Property

    Private _noSeLlevaHoy As Boolean
    Public Property NoSeLlevaHoy As Boolean
        Get
            Return _noSeLlevaHoy
        End Get
        Set(value As Boolean)
            SetProperty(_noSeLlevaHoy, value)
        End Set
    End Property

    Private _unidades As Integer
    ''' <summary>Las que no se lleva: siempre entre 1 y la cantidad (lo que se salga, se ajusta).</summary>
    Public Property Unidades As Integer
        Get
            Return _unidades
        End Get
        Set(value As Integer)
            If Not SetProperty(_unidades, Math.Max(1, Math.Min(Cantidad, value))) Then
                OnPropertyChanged(NameOf(Unidades)) ' lo escrito fuera de rango vuelve a lo que vale
            End If
        End Set
    End Property
End Class

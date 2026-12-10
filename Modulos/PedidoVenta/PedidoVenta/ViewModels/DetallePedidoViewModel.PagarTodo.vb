Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>
''' Novedad 1564 (Carlos 10/12/26): «Pagar todo y servir lo que falta» en un pedido de tienda. La clienta paga todo, se lleva lo que hay
''' en la tienda y lo que falta se le sirve cuando haya: por ruta desde Algete o recogiéndolo en la tienda. La API calcula lo que se lleva y
''' lo que queda (el «recoger» de cada línea, que aquí sigue siendo de solo lectura); aquí solo se elige la entrega, se enseña el ensayo y se
''' confirma. Después, el albarán y la factura de siempre.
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
        If lineas Is Nothing Then
            Return False
        End If
        Dim vivas As List(Of LineaPedidoVentaDTO) = lineas.Where(Function(l) l IsNot Nothing AndAlso If(l.tipoLinea, CByte(0)) = 1 AndAlso
            Not String.IsNullOrWhiteSpace(l.Producto) AndAlso l.Cantidad > 0 AndAlso
            l.estado >= Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE AndAlso l.estado <= Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO AndAlso
            l.picking = 0 AndAlso Not l.yaFacturado).ToList()
        Return vivas.Any() AndAlso vivas.All(Function(l) RecogeEnTiendaReglas.AlmacenObligaARecoger(l.almacen))
    End Function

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
    End Sub

    Friend Sub NotificarPagarTodo()
        OnPropertyChanged(NameOf(PuedePagarTodoYServirLoQueFalta))
        PagarTodoYServirLoQueFaltaCommand?.NotifyCanExecuteChanged()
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

            Dim ensayo As ResultadoPagarTodoYServirLoQueFaltaDTO
            Try
                ensayo = Await servicio.PagarTodoYServirLoQueFalta(empresa, numero, entrega, ensayo:=True)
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
                hecho = Await servicio.PagarTodoYServirLoQueFalta(empresa, numero, entrega, ensayo:=False)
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

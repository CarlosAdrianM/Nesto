Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services
Imports Nesto.Models

''' <summary>
''' NestoAPI#912 (Carlos 03/12/26): en el PRIMER pedido de cada cliente se propone una unidad del producto de bienvenida al 100 %.
''' En la ventana de pedidos, solo en un pedido NUEVO sin guardar («Iniciar Pedido Nuevo»): al ponerle cliente se pregunta UNA vez a
''' la API (GET api/PedidosVenta/RegaloPrimerPedido, el mismo servicio que la plantilla) y, si contesta, se añade la línea con 1
''' unidad, 100 % de descuento de producto y el motivo. Es una línea más: el vendedor la puede borrar (o «Quitar el regalo») y no
''' vuelve en ese pedido. Con otro cliente se quita la del anterior y se pregunta por el nuevo. Nada al abrir un pedido guardado;
''' 204, API anterior, error o tiempo agotado: nada, sin avisos.
''' </summary>
Partial Public Class DetallePedidoViewModel

    ''' <summary>Friend para los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioRegaloPrimerPedido As IServicioRegaloPrimerPedido

    Private ReadOnly _propuestaRegaloPrimerPedido As New PropuestaRegaloPrimerPedido()
    ''' <summary>El pedido en pantalla para el que vale lo preguntado (otro pedido, todo de nuevo).</summary>
    Private _pedidoRegaloPrimerPedido As PedidoVentaWrapper

    ''' <summary>La línea propuesta en este pedido (Nothing si ninguna).</summary>
    Friend Property LineaRegaloBienvenida As LineaPedidoVentaWrapper

    Private _quitarRegaloBienvenidaCommand As RelayCommand
    Public ReadOnly Property QuitarRegaloBienvenidaCommand As RelayCommand
        Get
            If _quitarRegaloBienvenidaCommand Is Nothing Then
                _quitarRegaloBienvenidaCommand = New RelayCommand(AddressOf QuitarRegaloBienvenidaDelPedido, Function() HayRegaloBienvenida)
            End If
            Return _quitarRegaloBienvenidaCommand
        End Get
    End Property

    ''' <summary>La frase sobre el pedido mientras el regalo esté en él; Nothing si no hay o si el vendedor lo ha quitado.</summary>
    Public ReadOnly Property TextoRegaloBienvenida As String
        Get
            If Not RegaloBienvenidaEnElPedido Then
                Return Nothing
            End If
            Return ReglasRegaloPrimerPedido.TextoPropuesta(_propuestaRegaloPrimerPedido.Regalo)
        End Get
    End Property

    Public ReadOnly Property HayRegaloBienvenida As Boolean
        Get
            Return TextoRegaloBienvenida IsNot Nothing
        End Get
    End Property

    ''' <summary>Sin stock del regalo: el aviso de la API, discreto, debajo de la frase.</summary>
    Public ReadOnly Property AvisoStockRegaloBienvenida As String
        Get
            If Not RegaloBienvenidaEnElPedido Then
                Return Nothing
            End If
            Return ReglasRegaloPrimerPedido.AvisoStock(_propuestaRegaloPrimerPedido.Regalo)
        End Get
    End Property

    Public ReadOnly Property HayAvisoStockRegaloBienvenida As Boolean
        Get
            Return AvisoStockRegaloBienvenida IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' El regalo sigue de verdad en el pedido: su línea está, con cantidad y con EL PRODUCTO DEL REGALO (10/12/26: si se hubiera
    ''' pisado con otro producto, la frase no debe seguir diciendo que el regalo está).
    ''' </summary>
    Private ReadOnly Property RegaloBienvenidaEnElPedido As Boolean
        Get
            Dim linea As LineaPedidoVentaWrapper = LineaRegaloBienvenida
            Dim regalo As RegaloPrimerPedidoDTO = _propuestaRegaloPrimerPedido.Regalo
            Return linea IsNot Nothing AndAlso linea.Cantidad > 0 AndAlso pedido IsNot Nothing AndAlso
                pedido.numero = 0 AndAlso pedido.Lineas IsNot Nothing AndAlso pedido.Lineas.Contains(linea) AndAlso
                regalo IsNot Nothing AndAlso Not ReglasRegaloPrimerPedido.EsOtroProducto(regalo.Producto, linea.Producto)
        End Get
    End Property

    ''' <summary>
    ''' NestoAPI#912 (10/12/26): dónde cargar <paramref name="numeroProducto"/>. Normalmente en <paramref name="linea"/>; pero si es la
    ''' del regalo de bienvenida y el producto es OTRO (leído con el lector o elegido en el buscador encima de ella), el regalo no se
    ''' pisa: se añade una línea nueva al final, como la de cualquier producto tecleado. No cambia la línea actual (puede venir de
    ''' en medio de la edición de una celda); quien quiera, la cambia.
    ''' </summary>
    Friend Function LineaDondeCargarProducto(linea As LineaPedidoVentaWrapper, numeroProducto As String) As LineaPedidoVentaWrapper
        If linea Is Nothing OrElse Not linea.ProductoFijo OrElse Not ReglasRegaloPrimerPedido.EsOtroProducto(linea.Producto, numeroProducto) OrElse
            pedido?.Lineas Is Nothing Then
            Return linea
        End If
        Dim nueva As New LineaPedidoVentaWrapper() ' tipo producto y 1 unidad, como la fila nueva de la rejilla
        nueva.estado = If(pedido.EsPresupuesto, -3S, 1S)
        CompletarDatosLineaNueva(nueva)
        pedido.Lineas.Add(nueva)
        Return nueva
    End Function

    Private Sub NotificarRegaloBienvenida()
        OnPropertyChanged(NameOf(TextoRegaloBienvenida))
        OnPropertyChanged(NameOf(HayRegaloBienvenida))
        OnPropertyChanged(NameOf(AvisoStockRegaloBienvenida))
        OnPropertyChanged(NameOf(HayAvisoStockRegaloBienvenida))
        _quitarRegaloBienvenidaCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Async Sub ProponerRegaloBienvenida()
        Try
            Await ProponerRegaloBienvenidaAsync()
        Catch ex As Exception
            ' La propuesta es una ayuda: si algo falla, el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>
    ''' Al poner el pedido en pantalla y al cambiarle el cliente. Solo en un pedido nuevo sin guardar, una vez por cliente: con otro
    ''' cliente quita la línea propuesta al anterior y pregunta por el nuevo; con el mismo no se vuelve a preguntar.
    ''' </summary>
    Friend Async Function ProponerRegaloBienvenidaAsync() As Task
        Dim pedidoActual As PedidoVentaWrapper = pedido
        If pedidoActual Is Nothing Then
            Return
        End If
        If Not ReferenceEquals(pedidoActual, _pedidoRegaloPrimerPedido) Then
            _pedidoRegaloPrimerPedido = pedidoActual ' otro pedido en pantalla: lo de antes no vale
            _propuestaRegaloPrimerPedido.Reiniciar()
            LineaRegaloBienvenida = Nothing
        End If
        If pedidoActual.numero <> 0 Then
            NotificarRegaloBienvenida()
            Return ' un pedido guardado: no se propone
        End If

        Dim clave As String = ReglasRegaloPrimerPedido.Clave(pedidoActual.empresa, pedidoActual.cliente)
        If clave Is Nothing OrElse String.Equals(clave, _propuestaRegaloPrimerPedido.ClavePreguntada, StringComparison.OrdinalIgnoreCase) Then
            NotificarRegaloBienvenida()
            Return
        End If

        QuitarRegaloBienvenidaDelPedido() ' el del cliente anterior
        Dim version As Integer
        If Not _propuestaRegaloPrimerPedido.EmpezarSiEsOtroCliente(clave, version) Then
            Return
        End If
        Dim servicioRegalo As IServicioRegaloPrimerPedido = ServicioRegaloPrimerPedido
        If servicioRegalo Is Nothing OrElse pedidoActual.EsPresupuesto Then
            Return
        End If

        Dim regalo As RegaloPrimerPedidoDTO = Nothing
        Try
            regalo = Await servicioRegalo.Leer(pedidoActual.empresa, pedidoActual.cliente, pedidoActual.contacto, AlmacenParaRegaloBienvenida())
        Catch ex As Exception
            regalo = Nothing
        End Try
        If Not _propuestaRegaloPrimerPedido.Aplicar(version, regalo) OrElse Not ReferenceEquals(pedido, pedidoActual) OrElse pedidoActual.numero <> 0 Then
            Return ' no aplica, o mientras se preguntaba ha cambiado el cliente o el pedido (o ya se ha guardado)
        End If
        AnadirLineaRegaloBienvenida(regalo)
    End Function

    ''' <summary>El almacén de las líneas del pedido (el del selector o, si no hay uno solo, el del usuario), para el stock.</summary>
    Private Function AlmacenParaRegaloBienvenida() As String
        Dim almacen As String = AlmacenSeleccionadoParaLineas
        If String.IsNullOrWhiteSpace(almacen) OrElse almacen = VALOR_VARIOS Then
            almacen = AlmacenUsuario
        End If
        Return If(String.IsNullOrWhiteSpace(almacen), Nothing, almacen.Trim())
    End Function

    ''' <summary>
    ''' La línea del regalo, como la de un producto tecleado (almacén, forma de venta y fecha de las del pedido o las del usuario), con
    ''' 1 unidad, el 100 % de descuento de producto y el motivo. Si el vendedor ya ha metido ese producto, no se añade otra.
    ''' </summary>
    Friend Sub AnadirLineaRegaloBienvenida(regalo As RegaloPrimerPedidoDTO)
        If pedido Is Nothing OrElse pedido.Lineas Is Nothing OrElse Not ReglasRegaloPrimerPedido.EsValido(regalo) Then
            Return
        End If
        Dim producto As String = regalo.Producto.Trim()
        If pedido.Lineas.Any(Function(l) String.Equals(l.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase) AndAlso l.Cantidad > 0) Then
            Return
        End If
        Dim modelo As LineaPedidoVentaWrapper = pedido.Lineas.FirstOrDefault(
            Function(l) l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1 AndAlso Not String.IsNullOrWhiteSpace(l.Producto) AndAlso l.estado <= 1)
        Dim formaVenta As String = If(modelo?.formaVenta,
            If(String.IsNullOrWhiteSpace(FormaVentaSeleccionadaParaLineas) OrElse FormaVentaSeleccionadaParaLineas = VALOR_VARIOS, FormaVentaUsuario, FormaVentaSeleccionadaParaLineas))
        Dim descuento As Decimal = ReglasRegaloPrimerPedido.Descuento(regalo)
        Dim nueva As New LineaPedidoVentaDTO With {
            .estado = If(pedido.EsPresupuesto, -3S, 1S),
            .tipoLinea = 1,
            .Producto = producto,
            .texto = regalo.Texto?.Trim(),
            .Cantidad = ReglasRegaloPrimerPedido.Cantidad(regalo),
            .PrecioUnitario = regalo.Precio,
            .DescuentoLinea = 0,
            .DescuentoProducto = descuento,
            .AplicarDescuento = True,
            .fechaEntrega = If(modelo IsNot Nothing, modelo.fechaEntrega, fechaEntrega),
            .almacen = If(modelo?.Almacen, AlmacenParaRegaloBienvenida()),
            .formaVenta = formaVenta,
            .iva = If(String.IsNullOrWhiteSpace(regalo.Iva), modelo?.iva, regalo.Iva.Trim()),
            .Usuario = configuracion?.usuario
        }
        Dim linea As New LineaPedidoVentaWrapper(nueva) With {
            .EsRegaloBienvenida = True
        }
        linea.MotivoDescuento = ReglasRegaloPrimerPedido.Motivo(regalo)
        linea.AvisoRegaloBienvenida = ReglasRegaloPrimerPedido.AvisoStock(regalo)
        ' 10/12/26: SIEMPRE la primera. La entrada con lector va hacia abajo (Intro pasa a la fila siguiente y, al final, a la fila
        ' nueva), así que arriba nunca está en el camino; al final se quedaba debajo de la línea que se estaba leyendo si la
        ' respuesta llegaba tarde, y el Intro siguiente caía en ella. En un pedido vacío es donde ya caía.
        pedido.Lineas.Insert(0, linea)
        LineaRegaloBienvenida = linea
        OnActualizarTotales()
        NotificarRegaloBienvenida()
    End Sub

    ''' <summary>«Quitar el regalo» (y al cambiar de cliente): fuera la línea propuesta si sigue en el pedido. No vuelve en este pedido.</summary>
    Friend Sub QuitarRegaloBienvenidaDelPedido()
        Dim linea As LineaPedidoVentaWrapper = LineaRegaloBienvenida
        If linea IsNot Nothing AndAlso pedido?.Lineas IsNot Nothing AndAlso pedido.Lineas.Contains(linea) AndAlso linea.estado <= 1 AndAlso
            (linea.Model Is Nothing OrElse linea.Model.picking = 0) Then
            Dim unused = pedido.Lineas.Remove(linea)
            OnActualizarTotales()
        End If
        NotificarRegaloBienvenida()
    End Sub

End Class

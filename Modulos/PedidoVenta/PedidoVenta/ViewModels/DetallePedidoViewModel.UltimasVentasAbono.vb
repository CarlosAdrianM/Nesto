Imports CommunityToolkit.Mvvm.Input

''' <summary>
''' Sugerencia 1660 (Paloma, tienda; aprobada por Carlos el 11/12/26): al abonar un producto desde la pestaña «Líneas», una línea
''' NUEVA en negativo copia el precio y el descuento de la ÚLTIMA venta de ese producto a ese cliente (la más reciente con albarán y
''' cantidad positiva) en vez de las condiciones de hoy, en cualquier orden (producto y luego cantidad, o al revés; tecleado, leído
''' con la pistola o elegido en el buscador). Debajo de la rejilla se enseñan las 5 últimas ventas y con «Usar» se copian las de
''' otra. Lo que el usuario cambie a mano después no se vuelve a pisar mientras no cambie de producto. Si el cliente nunca lo compró,
''' se dice y la línea se queda como hoy. Una sola llamada por producto y cliente (GET api/PlantillaVentas/UltimasVentasProductoCliente,
''' el de la plantilla, con soloVentas=true y maximo=5), guardada para el resto de la sesión del detalle. Con cantidades positivas
''' nada cambia. Cada cosa va a su sitio (precio, «Aplicar Dto.», descuento del producto y de línea) y, si con el descuento del
''' cliente y el pronto pago de hoy el neto no fuera el de la venta, se ajusta el descuento de línea (ReglasUltimasVentasAbono).
''' </summary>
Partial Public Class DetallePedidoViewModel

    Private ReadOnly _ultimasVentasAbono As New Dictionary(Of String, Task(Of List(Of UltimaVentaProductoCliente)))
    ''' <summary>Cada actualización del panel lleva su número: la respuesta de una anterior que llegue tarde no lo pisa.</summary>
    Private _versionPanelAbono As Integer
    Private _productoPanelAbono As String

    Private _filasUltimasVentasAbono As List(Of FilaUltimaVentaAbono) = New List(Of FilaUltimaVentaAbono)
    Public Property FilasUltimasVentasAbono As List(Of FilaUltimaVentaAbono)
        Get
            Return _filasUltimasVentasAbono
        End Get
        Private Set(value As List(Of FilaUltimaVentaAbono))
            If SetProperty(_filasUltimasVentasAbono, value) Then
                OnPropertyChanged(NameOf(HayFilasUltimasVentasAbono))
            End If
        End Set
    End Property

    Public ReadOnly Property HayFilasUltimasVentasAbono As Boolean
        Get
            Return _filasUltimasVentasAbono IsNot Nothing AndAlso _filasUltimasVentasAbono.Count > 0
        End Get
    End Property

    Private _mostrarUltimasVentasAbono As Boolean
    Public Property MostrarUltimasVentasAbono As Boolean
        Get
            Return _mostrarUltimasVentasAbono
        End Get
        Private Set(value As Boolean)
            SetProperty(_mostrarUltimasVentasAbono, value)
        End Set
    End Property

    Private _textoUltimasVentasAbono As String
    Public Property TextoUltimasVentasAbono As String
        Get
            Return _textoUltimasVentasAbono
        End Get
        Private Set(value As String)
            SetProperty(_textoUltimasVentasAbono, value)
        End Set
    End Property

    Private _usarVentaAbonoCommand As RelayCommand(Of FilaUltimaVentaAbono)
    Public ReadOnly Property UsarVentaAbonoCommand As RelayCommand(Of FilaUltimaVentaAbono)
        Get
            If _usarVentaAbonoCommand Is Nothing Then
                _usarVentaAbonoCommand = New RelayCommand(Of FilaUltimaVentaAbono)(AddressOf UsarVentaAbono, AddressOf PuedeUsarVentaAbono)
            End If
            Return _usarVentaAbonoCommand
        End Get
    End Property

    Private Function PuedeUsarVentaAbono(fila As FilaUltimaVentaAbono) As Boolean
        Dim linea As LineaPedidoVentaWrapper = lineaActual
        Return fila IsNot Nothing AndAlso linea IsNot Nothing AndAlso
            ReglasUltimasVentasAbono.EsLineaDeAbono(linea.tipoLinea, linea.Cantidad, linea.estaAlbaraneada, linea.estaFacturada) AndAlso
            ReglasUltimasVentasAbono.MismoProducto(_productoPanelAbono, linea.Producto)
    End Function

    ''' <summary>«Usar»: las condiciones de esa venta a la línea seleccionada (también a una ya guardada sin albarán).</summary>
    Friend Sub UsarVentaAbono(fila As FilaUltimaVentaAbono)
        If Not PuedeUsarVentaAbono(fila) Then
            Return
        End If
        Dim linea As LineaPedidoVentaWrapper = lineaActual
        AplicarVentaAbono(linea, fila.Venta)
        PintarFilasUltimasVentasAbono(linea, ObtenerVentasGuardadas(linea.Producto))
    End Sub

    ''' <summary>
    ''' Copia la venta a la línea con las condiciones de HOY del pedido (el descuento del cliente y el pronto pago, que no van en la
    ''' línea): si con ellas el neto no fuera el de la venta, la regla ajusta el descuento de línea.
    ''' </summary>
    Private Sub AplicarVentaAbono(linea As LineaPedidoVentaWrapper, venta As UltimaVentaProductoCliente)
        Dim descuentoCliente As Decimal = ReglasUltimasVentasAbono.DescuentoClienteDeHoy(linea, pedido?.Lineas)
        ReglasUltimasVentasAbono.AplicarVenta(linea, venta, descuentoCliente, If(pedido?.DescuentoPP, 0D))
    End Sub

    ''' <summary>
    ''' Tras cargar el producto en una línea (CargarDatosProductoEnLinea): si es una línea nueva de abono, las condiciones de la última
    ''' venta; si no, se olvida lo que tuviera de abono. <paramref name="cantidad"/> es la que se está escribiendo.
    ''' </summary>
    Friend Async Function AplicarCondicionesAbonoAsync(linea As LineaPedidoVentaWrapper, cantidad As Short) As Task
        If linea Is Nothing Then
            Return
        End If
        If Not ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(linea, cantidad) OrElse String.IsNullOrWhiteSpace(linea.Producto) Then
            linea.ProductoCondicionesAbono = Nothing
            linea.VentaAbonoAplicada = Nothing
            linea.CondicionesAbonoAplicadas = Nothing
            If ReferenceEquals(linea, lineaActual) Then
                Await ActualizarUltimasVentasAbonoAsync(linea, cantidad)
            End If
            Return
        End If

        Dim producto As String = linea.Producto.Trim()
        Threading.Interlocked.Increment(_versionPanelAbono) ' lo que estuviera pintando la selección (con la cantidad de antes) ya no vale
        If ReferenceEquals(linea, lineaActual) Then
            MostrarPanelAbono(producto, ReglasUltimasVentasAbono.TEXTO_LEYENDO, Nothing)
        End If
        Dim ventas As List(Of UltimaVentaProductoCliente) = Await LeerUltimasVentasAbonoAsync(producto)
        If Not ReglasUltimasVentasAbono.MismoProducto(linea.Producto, producto) Then
            Return ' mientras se preguntaba le han cambiado el producto a la línea: ya se ocupará esa carga
        End If
        If ventas IsNot Nothing Then
            linea.ProductoCondicionesAbono = producto
            linea.VentaAbonoAplicada = Nothing
            linea.CondicionesAbonoAplicadas = Nothing
            Dim ultima As UltimaVentaProductoCliente = ReglasUltimasVentasAbono.VentasParaAbonar(ventas).FirstOrDefault()
            If ultima IsNot Nothing Then
                AplicarVentaAbono(linea, ultima)
            End If
        End If
        If ReferenceEquals(linea, lineaActual) Then
            PintarPanelAbono(linea, producto, ventas)
        End If
    End Function

    ''' <summary>Al seleccionar otra línea: el panel de la línea de abono seleccionada (sin albarán), o nada.</summary>
    Private Async Sub ActualizarUltimasVentasAbonoLineaActual()
        Try
            Dim linea As LineaPedidoVentaWrapper = lineaActual
            Await ActualizarUltimasVentasAbonoAsync(linea, If(linea Is Nothing, CShort(0), linea.Cantidad))
        Catch
            ' el panel es solo una ayuda: nunca tira la ventana
        End Try
    End Sub

    Friend Async Function ActualizarUltimasVentasAbonoAsync(linea As LineaPedidoVentaWrapper, cantidad As Short) As Task
        Dim version As Integer = Threading.Interlocked.Increment(_versionPanelAbono)
        If linea Is Nothing OrElse pedido Is Nothing OrElse String.IsNullOrWhiteSpace(linea.Producto) OrElse
            Not ReglasUltimasVentasAbono.EsLineaDeAbono(linea.tipoLinea, cantidad, linea.estaAlbaraneada, linea.estaFacturada) Then
            OcultarPanelAbono()
            Return
        End If
        Dim producto As String = linea.Producto.Trim()
        Dim ventas As List(Of UltimaVentaProductoCliente) = ObtenerVentasGuardadas(producto)
        If ventas Is Nothing Then
            MostrarPanelAbono(producto, ReglasUltimasVentasAbono.TEXTO_LEYENDO, Nothing)
            ventas = Await LeerUltimasVentasAbonoAsync(producto)
        End If
        If version <> _versionPanelAbono OrElse Not ReferenceEquals(linea, lineaActual) Then
            Return
        End If
        PintarPanelAbono(linea, producto, ventas)
    End Function

    ''' <summary>
    ''' Una sola pregunta a la API por empresa, cliente y producto (también si la piden a la vez la selección de la línea y la carga
    ''' del producto: se comparte la misma). Nothing si falla, y entonces no se guarda: se volverá a intentar.
    ''' </summary>
    Private Function LeerUltimasVentasAbonoAsync(producto As String) As Task(Of List(Of UltimaVentaProductoCliente))
        If pedido Is Nothing Then
            Return Task.FromResult(Of List(Of UltimaVentaProductoCliente))(Nothing)
        End If
        Dim clave As String = ClaveUltimasVentasAbono(producto)
        Dim tarea As Task(Of List(Of UltimaVentaProductoCliente)) = Nothing
        If _ultimasVentasAbono.TryGetValue(clave, tarea) Then
            Return tarea
        End If
        tarea = LeerUltimasVentasAbonoDeLaApiAsync(clave, pedido.empresa, pedido.cliente, producto)
        If Not tarea.IsCompleted OrElse tarea.Result IsNot Nothing Then
            _ultimasVentasAbono(clave) = tarea
        End If
        Return tarea
    End Function

    Private Async Function LeerUltimasVentasAbonoDeLaApiAsync(clave As String, empresa As String, cliente As String, producto As String) As Task(Of List(Of UltimaVentaProductoCliente))
        Try
            Dim ventas As List(Of UltimaVentaProductoCliente) = Await servicio.LeerUltimasVentasProductoCliente(empresa, cliente, producto)
            Return If(ventas, New List(Of UltimaVentaProductoCliente))
        Catch ex As Exception
            _ultimasVentasAbono.Remove(clave)
            Return Nothing
        End Try
    End Function

    ''' <summary>Las ya leídas (Nothing si todavía no, si se están leyendo o si falló).</summary>
    Private Function ObtenerVentasGuardadas(producto As String) As List(Of UltimaVentaProductoCliente)
        If pedido Is Nothing Then
            Return Nothing
        End If
        Dim tarea As Task(Of List(Of UltimaVentaProductoCliente)) = Nothing
        If _ultimasVentasAbono.TryGetValue(ClaveUltimasVentasAbono(producto), tarea) AndAlso tarea.IsCompletedSuccessfully Then
            Return tarea.Result
        End If
        Return Nothing
    End Function

    Private Function ClaveUltimasVentasAbono(producto As String) As String
        Return $"{pedido?.empresa?.Trim()}|{pedido?.cliente?.Trim()}|{producto?.Trim()}".ToUpperInvariant()
    End Function

    Private Sub PintarPanelAbono(linea As LineaPedidoVentaWrapper, producto As String, ventas As List(Of UltimaVentaProductoCliente))
        If ventas Is Nothing Then
            MostrarPanelAbono(producto, ReglasUltimasVentasAbono.TEXTO_ERROR, Nothing)
            Return
        End If
        PintarFilasUltimasVentasAbono(linea, ventas)
    End Sub

    Private Sub PintarFilasUltimasVentasAbono(linea As LineaPedidoVentaWrapper, ventas As List(Of UltimaVentaProductoCliente))
        Dim producto As String = linea?.Producto?.Trim()
        Dim paraAbonar As List(Of UltimaVentaProductoCliente) = ReglasUltimasVentasAbono.VentasParaAbonar(ventas)
        If paraAbonar.Count = 0 Then
            MostrarPanelAbono(producto, ReglasUltimasVentasAbono.TEXTO_SIN_COMPRAS, Nothing)
            Return
        End If
        Dim filas As List(Of FilaUltimaVentaAbono) = paraAbonar.
            Select(Function(v) New FilaUltimaVentaAbono(v, ReferenceEquals(v, linea?.VentaAbonoAplicada), linea?.CondicionesAbonoAplicadas)).
            ToList()
        MostrarPanelAbono(producto, ReglasUltimasVentasAbono.Titulo(producto), filas)
    End Sub

    Private Sub MostrarPanelAbono(producto As String, texto As String, filas As List(Of FilaUltimaVentaAbono))
        _productoPanelAbono = producto
        TextoUltimasVentasAbono = texto
        FilasUltimasVentasAbono = If(filas, New List(Of FilaUltimaVentaAbono))
        MostrarUltimasVentasAbono = True
        _usarVentaAbonoCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Sub OcultarPanelAbono()
        _productoPanelAbono = Nothing
        MostrarUltimasVentasAbono = False
        TextoUltimasVentasAbono = Nothing
        FilasUltimasVentasAbono = New List(Of FilaUltimaVentaAbono)
        _usarVentaAbonoCommand?.NotifyCanExecuteChanged()
    End Sub
End Class

''' <summary>
''' Sugerencia 1660 (Paloma, tienda; Carlos 11/12/26): una venta de un producto a un cliente, tal como la devuelve
''' GET api/PlantillaVentas/UltimasVentasProductoCliente (el mismo endpoint y el mismo modelo que la plantilla de venta):
''' fecha del albarán, cantidad, precio (Bruto / Cantidad), descuentos (SumaDescuentos de la línea: cliente, producto,
''' línea y pronto pago juntos) y precio neto (Base imponible / Cantidad). Sin IVA. La API no da el pedido ni la factura.
''' </summary>
Public Class UltimaVentaProductoCliente
    Public Property fecha As Date
    Public Property cantidad As Short
    Public Property precioBruto As Decimal
    Public Property descuentos As Decimal
    Public Property precioNeto As Decimal
End Class

''' <summary>Sugerencia 1660: una fila del panel «Últimas ventas» de la línea de abono seleccionada.</summary>
Public Class FilaUltimaVentaAbono
    Public Sub New(venta As UltimaVentaProductoCliente, aplicada As Boolean)
        Me.Venta = venta
        Me.Aplicada = aplicada
    End Sub

    Public ReadOnly Property Venta As UltimaVentaProductoCliente
    Public ReadOnly Property Aplicada As Boolean

    Public ReadOnly Property Fecha As Date
        Get
            Return Venta.fecha
        End Get
    End Property
    Public ReadOnly Property Cantidad As Short
        Get
            Return Venta.cantidad
        End Get
    End Property
    Public ReadOnly Property Precio As Decimal
        Get
            Return Venta.precioBruto
        End Get
    End Property
    Public ReadOnly Property Descuentos As Decimal
        Get
            Return Venta.descuentos
        End Get
    End Property
    Public ReadOnly Property PrecioNeto As Decimal
        Get
            Return Venta.precioNeto
        End Get
    End Property
    Public ReadOnly Property TextoAplicada As String
        Get
            Return If(Aplicada, "En la línea", String.Empty)
        End Get
    End Property
End Class

''' <summary>
''' Sugerencia 1660: las reglas del abono con las condiciones de una venta anterior (puras, con tests en PedidoVentaTests).
''' </summary>
Public NotInheritable Class ReglasUltimasVentasAbono
    Private Sub New()
    End Sub

    Public Const MAXIMO_VENTAS As Integer = 5
    Public Const TEXTO_SIN_COMPRAS As String = "Este cliente no ha comprado este producto."
    Public Const TEXTO_ERROR As String = "No se han podido leer las últimas ventas de este producto. La línea se queda con las condiciones de hoy."
    Public Const TEXTO_LEYENDO As String = "Leyendo las últimas ventas de este producto a este cliente…"

    Public Shared Function Titulo(producto As String) As String
        Return $"Últimas ventas del producto {producto?.Trim()} a este cliente (sin IVA). Pulse «Usar» para copiar a la línea el precio y el descuento de otra venta:"
    End Function

    ''' <summary>Las ventas de verdad (cantidad positiva; la API también devuelve los abonos), de la más reciente a la más antigua, como mucho <see cref="MAXIMO_VENTAS"/>.</summary>
    Public Shared Function VentasParaAbonar(ventas As IEnumerable(Of UltimaVentaProductoCliente)) As List(Of UltimaVentaProductoCliente)
        If ventas Is Nothing Then
            Return New List(Of UltimaVentaProductoCliente)
        End If
        Return ventas.Where(Function(v) v IsNot Nothing AndAlso v.cantidad > 0).
            OrderByDescending(Function(v) v.fecha).
            Take(MAXIMO_VENTAS).
            ToList()
    End Function

    ''' <summary>Una línea de producto en negativo que todavía se puede cambiar (sin albarán ni factura).</summary>
    Public Shared Function EsLineaDeAbono(tipoLinea As Byte?, cantidad As Short, estaAlbaraneada As Boolean, estaFacturada As Boolean) As Boolean
        Return tipoLinea.HasValue AndAlso tipoLinea.Value = 1 AndAlso cantidad < 0 AndAlso Not estaAlbaraneada AndAlso Not estaFacturada
    End Function

    ''' <summary>
    ''' La que copia sola las condiciones de la última venta: una línea NUEVA (sin guardar) de abono. <paramref name="cantidad"/> es la
    ''' que se está escribiendo (al cambiar la celda, la línea todavía tiene la anterior).
    ''' </summary>
    Public Shared Function EsLineaNuevaDeAbono(linea As LineaPedidoVentaWrapper, cantidad As Short) As Boolean
        Return linea IsNot Nothing AndAlso linea.id = 0 AndAlso Not linea.EsRegaloBienvenida AndAlso
            EsLineaDeAbono(linea.tipoLinea, cantidad, linea.estaAlbaraneada, linea.estaFacturada)
    End Function

    Public Shared Function MismoProducto(a As String, b As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(a) AndAlso Not String.IsNullOrWhiteSpace(b) AndAlso
            String.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' El descuento de línea que, con el pronto pago del pedido de hoy, da el mismo descuento total que la venta (la línea va sin
    ''' «Aplicar Dto.», así que ni el descuento del cliente ni el del producto de hoy cuentan: SumaDescuentos = 1 - (1 - Dto) * (1 - PP)).
    ''' Cuatro decimales, como LinPedidoVta.Descuento. Nunca negativo.
    ''' </summary>
    Public Shared Function DescuentoLineaEquivalente(descuentoTotal As Decimal, descuentoPP As Decimal) As Decimal
        Dim descuento As Decimal = descuentoTotal
        If descuentoPP > 0D AndAlso descuentoPP < 1D Then
            descuento = 1D - (1D - descuentoTotal) / (1D - descuentoPP)
        End If
        If descuento < 0D Then
            descuento = 0D
        End If
        Return Math.Round(descuento, 4, MidpointRounding.AwayFromZero)
    End Function

    ''' <summary>Copia a la línea el precio y el descuento de la venta (y recuerda cuál, para el panel y para no pisarla al cambiar la cantidad).</summary>
    Public Shared Sub AplicarVenta(linea As LineaPedidoVentaWrapper, venta As UltimaVentaProductoCliente, descuentoPP As Decimal)
        If linea Is Nothing OrElse venta Is Nothing Then
            Return
        End If
        linea.AplicarDescuento = False
        linea.DescuentoProducto = 0D
        linea.MotivoDescuento = Nothing
        linea.DescuentoLinea = DescuentoLineaEquivalente(venta.descuentos, descuentoPP)
        linea.PrecioUnitario = Math.Round(venta.precioBruto, 4, MidpointRounding.AwayFromZero)
        linea.ProductoCondicionesAbono = linea.Producto?.Trim()
        linea.VentaAbonoAplicada = venta
    End Sub
End Class

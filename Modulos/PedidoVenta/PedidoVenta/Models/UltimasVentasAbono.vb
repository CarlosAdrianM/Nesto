''' <summary>
''' Sugerencia 1660 (Paloma, tienda; Carlos 11/12/26): una venta de un producto a un cliente, tal como la devuelve
''' GET api/PlantillaVentas/UltimasVentasProductoCliente (el mismo endpoint y el mismo modelo que la plantilla de venta):
''' fecha del albarán, cantidad, precio (Bruto / Cantidad), descuentos (SumaDescuentos de la línea: cliente, producto,
''' línea y pronto pago juntos) y precio neto (Base imponible / Cantidad). Sin IVA.
''' Desde NestoAPI 1cbaa938 (aditivo) también el pedido, el albarán, la factura, el precio de la línea, cada descuento por
''' separado y «Aplicar Dto.». Con una API anterior no vienen: <see cref="pedido"/> 0 y <see cref="precio"/> Nothing.
''' </summary>
Public Class UltimaVentaProductoCliente
    Public Property fecha As Date
    Public Property cantidad As Short
    Public Property precioBruto As Decimal
    Public Property descuentos As Decimal
    Public Property precioNeto As Decimal

    Public Property pedido As Integer
    Public Property albaran As Integer?
    Public Property factura As String
    ''' <summary>LinPedidoVta.Precio. Nothing con una API anterior a la ampliación.</summary>
    Public Property precio As Decimal?
    Public Property descuentoCliente As Decimal
    Public Property descuentoProducto As Decimal
    Public Property descuentoLinea As Decimal
    Public Property descuentoPP As Decimal
    Public Property aplicarDescuento As Boolean
End Class

''' <summary>
''' Sugerencia 1660: lo que se copia a la línea de abono desde una venta (precio, «Aplicar Dto.», descuento del producto y de
''' línea). El descuento del cliente y el pronto pago no se escriben en la línea: son de la ficha y de la cabecera de hoy.
''' </summary>
Public Class CondicionesAbono
    Public Property Precio As Decimal
    Public Property AplicarDescuento As Boolean
    Public Property DescuentoProducto As Decimal
    Public Property DescuentoLinea As Decimal
    ''' <summary>El descuento de línea (y, si hizo falta, «Aplicar Dto.») se ha cambiado para que el neto sea el de la venta.</summary>
    Public Property Ajustado As Boolean
    ''' <summary>Ni sin descuento se llega al neto de la venta (el pronto pago de hoy es mayor que todo lo que tuvo).</summary>
    Public Property NoIgualable As Boolean
End Class

''' <summary>Sugerencia 1660: una fila del panel «Últimas ventas» de la línea de abono seleccionada.</summary>
Public Class FilaUltimaVentaAbono
    Public Sub New(venta As UltimaVentaProductoCliente, aplicada As Boolean)
        Me.New(venta, aplicada, Nothing)
    End Sub

    Public Sub New(venta As UltimaVentaProductoCliente, aplicada As Boolean, condiciones As CondicionesAbono)
        Me.Venta = venta
        Me.Aplicada = aplicada
        Me.Condiciones = If(aplicada, condiciones, Nothing)
    End Sub

    Public ReadOnly Property Venta As UltimaVentaProductoCliente
    Public ReadOnly Property Aplicada As Boolean
    ''' <summary>Lo que se copió a la línea (solo en la aplicada).</summary>
    Public ReadOnly Property Condiciones As CondicionesAbono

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
            Return If(ReglasUltimasVentasAbono.TieneDetalle(Venta), Venta.precio.Value, Venta.precioBruto)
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
    Public ReadOnly Property TextoPedido As String
        Get
            Return If(Venta.pedido > 0, Venta.pedido.ToString(), String.Empty)
        End Get
    End Property
    Public ReadOnly Property TextoFactura As String
        Get
            Return If(Venta.factura?.Trim(), String.Empty)
        End Get
    End Property
    Public ReadOnly Property TextoAplicada As String
        Get
            Return ReglasUltimasVentasAbono.TextoAplicada(Aplicada, Condiciones)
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
    Public Const TEXTO_EN_LA_LINEA As String = "En la línea"
    Public Const TEXTO_AJUSTADO As String = "En la línea (descuento de línea ajustado para igualar el neto)"
    Public Const TEXTO_NO_IGUALABLE As String = "En la línea (no se ha podido igualar el neto: el pronto pago de hoy es mayor)"
    ''' <summary>Diferencia de neto unitario que se da por buena.</summary>
    Public Const TOLERANCIA_NETO As Decimal = 0.01D

    Public Shared Function Titulo(producto As String) As String
        Return $"Últimas ventas del producto {producto?.Trim()} a este cliente (sin IVA). Pulse «Usar» para copiar a la línea el precio y el descuento de otra venta:"
    End Function

    ''' <summary>La llamada del abono: solo ventas (sin abonos) y como mucho <see cref="MAXIMO_VENTAS"/>.</summary>
    Public Shared Function UrlUltimasVentas(empresa As String, cliente As String, producto As String) As String
        Return "PlantillaVentas/UltimasVentasProductoCliente" +
            "?empresa=" + Uri.EscapeDataString(If(empresa, String.Empty).Trim()) +
            "&clienteUltimasVentas=" + Uri.EscapeDataString(If(cliente, String.Empty).Trim()) +
            "&productoUltimasVentas=" + Uri.EscapeDataString(If(producto, String.Empty).Trim()) +
            "&soloVentas=true&maximo=" + MAXIMO_VENTAS.ToString()
    End Function

    ''' <summary>
    ''' Las ventas de verdad (cantidad positiva; se piden con soloVentas, pero una API anterior también devuelve los abonos), de la
    ''' más reciente a la más antigua, como mucho <see cref="MAXIMO_VENTAS"/>.
    ''' </summary>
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

    ''' <summary>La API trae el detalle de la venta (pedido y precio de la línea). Con una API anterior, no.</summary>
    Public Shared Function TieneDetalle(venta As UltimaVentaProductoCliente) As Boolean
        Return venta IsNot Nothing AndAlso venta.pedido <> 0 AndAlso venta.precio.HasValue
    End Function

    ''' <summary>
    ''' El neto unitario de una línea como lo calcula el detalle (LineaPedidoVentaDTO.SumaDescuentos): con «Aplicar Dto.», cliente,
    ''' producto, línea y pronto pago; sin él, solo línea y pronto pago.
    ''' </summary>
    Public Shared Function NetoUnitario(precio As Decimal, aplicarDescuento As Boolean, descuentoCliente As Decimal, descuentoProducto As Decimal,
                                        descuentoLinea As Decimal, descuentoPP As Decimal) As Decimal
        Return precio * FactorSinLinea(aplicarDescuento, descuentoCliente, descuentoProducto, descuentoPP) * (1D - descuentoLinea)
    End Function

    Private Shared Function FactorSinLinea(aplicarDescuento As Boolean, descuentoCliente As Decimal, descuentoProducto As Decimal, descuentoPP As Decimal) As Decimal
        Dim factor As Decimal = 1D - descuentoPP
        If aplicarDescuento Then
            factor *= (1D - descuentoCliente) * (1D - descuentoProducto)
        End If
        Return factor
    End Function

    ''' <summary>
    ''' El descuento de línea que, con el pronto pago del pedido de hoy, da el mismo descuento total que la venta (la línea va sin
    ''' «Aplicar Dto.», así que ni el descuento del cliente ni el del producto de hoy cuentan: SumaDescuentos = 1 - (1 - Dto) * (1 - PP)).
    ''' Cuatro decimales, como LinPedidoVta.Descuento. Nunca negativo. Solo para una API sin el detalle de la venta.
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

    ''' <summary>
    ''' Lo que lleva la línea de abono para devolver exactamente lo que se pagó en <paramref name="venta"/>:
    ''' - Con el detalle de la venta, cada cosa a su sitio (precio, «Aplicar Dto.», descuento del producto y de línea). Si con el
    '''   descuento del cliente y el pronto pago de HOY el neto unitario no es el de la venta (más de un céntimo), se ajusta el
    '''   descuento de línea; si para llegar haría falta un descuento negativo, se prueba sin «Aplicar Dto.»; y si ni así, se queda
    '''   sin descuentos y se avisa (<see cref="CondicionesAbono.NoIgualable"/>).
    ''' - Sin el detalle (API anterior), como antes: sin «Aplicar Dto.», el precio bruto y todo el descuento en la línea.
    ''' </summary>
    Public Shared Function CondicionesParaAbono(venta As UltimaVentaProductoCliente, descuentoClienteHoy As Decimal, descuentoPPHoy As Decimal) As CondicionesAbono
        If venta Is Nothing Then
            Return Nothing
        End If
        If Not TieneDetalle(venta) Then
            Return New CondicionesAbono With {
                .Precio = Math.Round(venta.precioBruto, 4, MidpointRounding.AwayFromZero),
                .AplicarDescuento = False,
                .DescuentoProducto = 0D,
                .DescuentoLinea = DescuentoLineaEquivalente(venta.descuentos, descuentoPPHoy)
            }
        End If

        Dim condiciones As New CondicionesAbono With {
            .Precio = Math.Round(venta.precio.Value, 4, MidpointRounding.AwayFromZero),
            .AplicarDescuento = venta.aplicarDescuento,
            .DescuentoProducto = venta.descuentoProducto,
            .DescuentoLinea = venta.descuentoLinea
        }
        Dim neto As Decimal = NetoUnitario(condiciones.Precio, condiciones.AplicarDescuento, descuentoClienteHoy, condiciones.DescuentoProducto,
                                           condiciones.DescuentoLinea, descuentoPPHoy)
        If Math.Abs(neto - venta.precioNeto) <= TOLERANCIA_NETO Then
            Return condiciones
        End If

        Dim descuento As Decimal? = DescuentoLineaParaNeto(venta.precioNeto, condiciones.Precio,
            FactorSinLinea(condiciones.AplicarDescuento, descuentoClienteHoy, condiciones.DescuentoProducto, descuentoPPHoy))
        If Not descuento.HasValue AndAlso condiciones.AplicarDescuento Then
            descuento = DescuentoLineaParaNeto(venta.precioNeto, condiciones.Precio, FactorSinLinea(False, 0D, 0D, descuentoPPHoy))
            If descuento.HasValue Then
                condiciones.AplicarDescuento = False
            End If
        End If
        If descuento.HasValue Then
            condiciones.DescuentoLinea = descuento.Value
            condiciones.Ajustado = True
        Else
            condiciones.AplicarDescuento = False
            condiciones.DescuentoLinea = 0D
            condiciones.NoIgualable = True
        End If
        Return condiciones
    End Function

    ''' <summary>El descuento de línea (4 decimales) que deja el neto en <paramref name="netoBuscado"/>; Nothing si tendría que ser negativo o no hay precio.</summary>
    Private Shared Function DescuentoLineaParaNeto(netoBuscado As Decimal, precio As Decimal, factorSinLinea As Decimal) As Decimal?
        Dim sinLinea As Decimal = precio * factorSinLinea
        If sinLinea <= 0D Then
            Return Nothing
        End If
        Dim descuento As Decimal = Math.Round(1D - netoBuscado / sinLinea, 4, MidpointRounding.AwayFromZero)
        If descuento < 0D OrElse descuento > 1D Then
            Return Nothing
        End If
        Return descuento
    End Function

    ''' <summary>
    ''' El descuento del cliente de hoy para la línea: el suyo si ya está guardada; si es nueva (la API se lo pone al guardar, desde la
    ''' ficha), el de la última línea de producto ya guardada del pedido. Sin ninguna, 0.
    ''' </summary>
    Public Shared Function DescuentoClienteDeHoy(linea As LineaPedidoVentaWrapper, lineas As IEnumerable(Of LineaPedidoVentaWrapper)) As Decimal
        If linea IsNot Nothing AndAlso linea.id <> 0 Then
            Return linea.DescuentoCliente
        End If
        If lineas Is Nothing Then
            Return 0D
        End If
        Dim guardada As LineaPedidoVentaWrapper = lineas.
            Where(Function(l) l IsNot Nothing AndAlso l.id <> 0 AndAlso l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 1).
            OrderByDescending(Function(l) l.id).
            FirstOrDefault()
        Return If(guardada Is Nothing, 0D, guardada.DescuentoCliente)
    End Function

    Public Shared Function TextoAplicada(aplicada As Boolean, condiciones As CondicionesAbono) As String
        If Not aplicada Then
            Return String.Empty
        End If
        If condiciones IsNot Nothing AndAlso condiciones.NoIgualable Then
            Return TEXTO_NO_IGUALABLE
        End If
        If condiciones IsNot Nothing AndAlso condiciones.Ajustado Then
            Return TEXTO_AJUSTADO
        End If
        Return TEXTO_EN_LA_LINEA
    End Function

    ''' <summary>
    ''' Copia a la línea lo de la venta (<see cref="CondicionesParaAbono"/>) y recuerda cuál y cómo, para el panel y para no pisarla al
    ''' cambiar la cantidad. Ni el descuento del cliente ni el pronto pago se escriben en la línea.
    ''' </summary>
    Public Shared Function AplicarVenta(linea As LineaPedidoVentaWrapper, venta As UltimaVentaProductoCliente,
                                        descuentoClienteHoy As Decimal, descuentoPPHoy As Decimal) As CondicionesAbono
        If linea Is Nothing OrElse venta Is Nothing Then
            Return Nothing
        End If
        Dim condiciones As CondicionesAbono = CondicionesParaAbono(venta, descuentoClienteHoy, descuentoPPHoy)
        linea.AplicarDescuento = condiciones.AplicarDescuento
        linea.DescuentoProducto = condiciones.DescuentoProducto
        linea.MotivoDescuento = Nothing
        linea.DescuentoLinea = condiciones.DescuentoLinea
        linea.PrecioUnitario = condiciones.Precio
        linea.ProductoCondicionesAbono = linea.Producto?.Trim()
        linea.VentaAbonoAplicada = venta
        linea.CondicionesAbonoAplicadas = condiciones
        Return condiciones
    End Function
End Class

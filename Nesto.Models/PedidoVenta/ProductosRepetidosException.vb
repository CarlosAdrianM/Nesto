Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Carlos 11/12/26 (gemela de NestoAPI ReglaProductosRepetidos): al modificar un pedido (PUT) con <see cref="PedidoVentaDTO.AvisaRepetidos"/>
''' = True, si se añade en una línea nueva un producto que el pedido ya tenía, la API no guarda nada y contesta 409 PRODUCTOS_REPETIDOS con
''' error.details = { repetidos: [{ producto, nombre, cantidadQueYaTenia, cantidadQueSeAnade }], puedeConfirmar }. Se pregunta con la lista:
''' Sí → se repite el PUT con <see cref="PedidoVentaDTO.ConfirmarRepetidos"/> = True; No → no se guarda y el pedido se queda en pantalla
''' como estaba (para que quite las líneas). Mismo patrón que <see cref="PedidoSinLineasException"/>. Compartida por el detalle y la plantilla.
''' </summary>
Public Class ProductosRepetidosException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "PRODUCTOS_REPETIDOS"
    Public Const TITULO As String = "Productos repetidos"

    Public Sub New(mensaje As String, puedeConfirmar As Boolean, repetidos As List(Of ProductoRepetido))
        MyBase.New(mensaje)
        Me.PuedeConfirmar = puedeConfirmar
        Me.Repetidos = If(repetidos, New List(Of ProductoRepetido)())
    End Sub

    Public ReadOnly Property PuedeConfirmar As Boolean
    Public ReadOnly Property Repetidos As List(Of ProductoRepetido)

    ''' <summary>Un producto que el PUT vuelve a añadir (error.details.repetidos).</summary>
    Public Class ProductoRepetido
        Public Property Producto As String
        Public Property Nombre As String
        Public Property CantidadQueYaTenia As Integer
        Public Property CantidadQueSeAnade As Integer
    End Class

    ''' <summary>Si el error de la API es PRODUCTOS_REPETIDOS, la excepción con la lista; si no, Nothing.</summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As ProductosRepetidosException
        Dim errorObj As JObject = TryCast(detallesError?("error"), JObject)
        If errorObj?("code")?.ToString() <> CODIGO_ERROR Then
            Return Nothing
        End If
        Dim mensaje As String = errorObj("message")?.ToString()
        If String.IsNullOrWhiteSpace(mensaje) Then
            mensaje = mensajeLegible
        End If
        Dim detalles As JObject = TryCast(errorObj.GetValue("details", StringComparison.OrdinalIgnoreCase), JObject)
        Dim puedeConfirmar As Boolean = False
        Dim repetidos As New List(Of ProductoRepetido)
        If detalles IsNot Nothing Then
            Dim token As JToken = detalles.GetValue("puedeConfirmar", StringComparison.OrdinalIgnoreCase)
            puedeConfirmar = token IsNot Nothing AndAlso token.Type = JTokenType.Boolean AndAlso token.Value(Of Boolean)()
            Dim lista As JArray = TryCast(detalles.GetValue("repetidos", StringComparison.OrdinalIgnoreCase), JArray)
            If lista IsNot Nothing Then
                For Each item As JObject In lista.OfType(Of JObject)()
                    repetidos.Add(New ProductoRepetido With {
                        .Producto = item.GetValue("producto", StringComparison.OrdinalIgnoreCase)?.ToString()?.Trim(),
                        .Nombre = item.GetValue("nombre", StringComparison.OrdinalIgnoreCase)?.ToString()?.Trim(),
                        .CantidadQueYaTenia = Entero(item.GetValue("cantidadQueYaTenia", StringComparison.OrdinalIgnoreCase)),
                        .CantidadQueSeAnade = Entero(item.GetValue("cantidadQueSeAnade", StringComparison.OrdinalIgnoreCase))
                    })
                Next
            End If
        End If
        Return New ProductosRepetidosException(mensaje, puedeConfirmar, repetidos)
    End Function

    Private Shared Function Entero(token As JToken) As Integer
        If token Is Nothing OrElse (token.Type <> JTokenType.Integer AndAlso token.Type <> JTokenType.Float) Then
            Return 0
        End If
        Return CInt(token.Value(Of Decimal)())
    End Function

    ''' <summary>
    ''' PURA. La pregunta con la lista: «El pedido 930001 ya tenía el producto 17404 (CHAMPÚ): tenía 2 y se añaden 1. ¿Lo añade
    ''' igualmente en otra línea?»; con varios, uno por renglón. Sin lista, el mensaje de la API (que ya trae la pregunta).
    ''' </summary>
    Public Function Pregunta(numeroPedido As Integer) As String
        If Not Repetidos.Any() Then
            Return Message
        End If
        Dim pedido As String = If(numeroPedido > 0, $"El pedido {numeroPedido}", "El pedido")
        If Repetidos.Count = 1 Then
            Return $"{pedido} ya tenía el producto {TextoProducto(Repetidos(0))}." & Environment.NewLine & Environment.NewLine &
                "¿Lo añade igualmente en otra línea?"
        End If
        Return $"{pedido} ya tenía estos productos:" & Environment.NewLine &
            String.Join(Environment.NewLine, Repetidos.Select(Function(r) "- " & TextoProducto(r))) & Environment.NewLine & Environment.NewLine &
            "¿Los añade igualmente en otra línea?"
    End Function

    Private Shared Function TextoProducto(r As ProductoRepetido) As String
        Dim nombre As String = If(String.IsNullOrWhiteSpace(r.Nombre), String.Empty, $" ({r.Nombre})")
        Return $"{r.Producto}{nombre}: tenía {r.CantidadQueYaTenia} y se añaden {r.CantidadQueSeAnade}"
    End Function

    ''' <summary>
    ''' Guarda avisando de los repetidos (AvisaRepetidos = True solo durante la llamada: así no viaja en ningún otro guardado); si la API
    ''' contesta PRODUCTOS_REPETIDOS confirmable, pregunta con la lista: Sí → ConfirmarRepetidos = True y se repite la misma llamada; No →
    ''' <see cref="GuardadoCanceladoPorProductosRepetidosException"/> (no se guarda, se sigue editando). No vacía ConfirmarRepetidos al
    ''' empezar: lo hace quien empieza un guardado nuevo (<see cref="GuardadoPedidoConAvisos"/>), para que el reintento de otro aviso tras
    ''' el Sí no vuelva a preguntar.
    ''' </summary>
    Public Shared Async Function GuardarPreguntando(Of T)(pedido As PedidoVentaDTO, guardar As Func(Of Task(Of T)),
                                                          preguntar As Func(Of String, String, Task(Of Boolean))) As Task(Of T)
        Dim aviso As ProductosRepetidosException = Nothing
        Try
            pedido.AvisaRepetidos = True
            Try
                Return Await guardar()
            Catch ex As ProductosRepetidosException When ex.PuedeConfirmar AndAlso Not pedido.ConfirmarRepetidos.GetValueOrDefault()
                aviso = ex ' en VB no se puede esperar el diálogo dentro del Catch
            End Try
            If Not Await preguntar(TITULO, aviso.Pregunta(pedido.numero)) Then
                Throw New GuardadoCanceladoPorProductosRepetidosException()
            End If
            pedido.ConfirmarRepetidos = True
            Return Await guardar()
        Finally
            pedido.AvisaRepetidos = Nothing
        End Try
    End Function
End Class

''' <summary>
''' Carlos 11/12/26: el usuario ha dicho que NO quiere añadir otra vez los productos que el pedido ya tenía; no se guarda y se sigue
''' editando (para que quite las líneas). Hereda de <see cref="GuardadoCanceladoPorFechaEntregaException"/> para que los guardados que
''' ya tratan esa cancelación (volver a editar sin más mensajes) traten igual esta.
''' </summary>
Public Class GuardadoCanceladoPorProductosRepetidosException
    Inherits GuardadoCanceladoPorFechaEntregaException

    Public Sub New()
        MyBase.New("No se ha guardado: quite las líneas de los productos que el pedido ya tenía.")
    End Sub
End Class

Imports System.Globalization
Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Carlos 22/12/26 (gemela de NestoAPI ReglaCobroSuperaTotal; pedido 933660: se quitaron líneas después de cobrarlo y el cliente se quedó
''' con 8,47 € pagados de más sin que nadie se enterara): al modificar un pedido (PUT) con <see cref="PedidoVentaDTO.AvisaCobroSuperaTotal"/>
''' = True, si el cambio baja el total y lo ya cobrado (prepagos sin facturar + enlaces de pago cobrados) pasa a superarlo, la API no guarda
''' nada y contesta 409 COBRO_SUPERA_TOTAL con error.details = { cobrado, totalAnterior, totalNuevo, sobra, sobraAntes, puedeConfirmar }.
''' Se pregunta con «No» por defecto: Sí → se repite el PUT con <see cref="PedidoVentaDTO.ConfirmarCobroSuperaTotal"/> = True (la API
''' avisa a Administración); No → no se guarda y el pedido se queda en pantalla como estaba. Mismo patrón que
''' <see cref="ProductosRepetidosException"/>. Compartida por el detalle y la plantilla.
''' </summary>
Public Class CobroSuperaTotalException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "COBRO_SUPERA_TOTAL"
    Public Const TITULO As String = "Cobrado de más"

    Public Sub New(mensaje As String, puedeConfirmar As Boolean, Optional sobra As Decimal? = Nothing, Optional cobrado As Decimal? = Nothing,
                   Optional totalNuevo As Decimal? = Nothing)
        MyBase.New(mensaje)
        Me.PuedeConfirmar = puedeConfirmar
        Me.Sobra = sobra
        Me.Cobrado = cobrado
        Me.TotalNuevo = totalNuevo
    End Sub

    Public ReadOnly Property PuedeConfirmar As Boolean
    ''' <summary>error.details.sobra: lo cobrado que sobra con el cambio.</summary>
    Public ReadOnly Property Sobra As Decimal?
    ''' <summary>error.details.cobrado: prepagos sin facturar + enlaces cobrados.</summary>
    Public ReadOnly Property Cobrado As Decimal?
    ''' <summary>error.details.totalNuevo: lo que queda sin facturar del pedido tras el cambio.</summary>
    Public ReadOnly Property TotalNuevo As Decimal?

    ''' <summary>Si el error de la API es COBRO_SUPERA_TOTAL, la excepción con sus importes; si no, Nothing.</summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As CobroSuperaTotalException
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
        Dim sobra As Decimal? = Nothing
        Dim cobrado As Decimal? = Nothing
        Dim totalNuevo As Decimal? = Nothing
        If detalles IsNot Nothing Then
            Dim token As JToken = detalles.GetValue("puedeConfirmar", StringComparison.OrdinalIgnoreCase)
            puedeConfirmar = token IsNot Nothing AndAlso token.Type = JTokenType.Boolean AndAlso token.Value(Of Boolean)()
            sobra = Importe(detalles.GetValue("sobra", StringComparison.OrdinalIgnoreCase))
            cobrado = Importe(detalles.GetValue("cobrado", StringComparison.OrdinalIgnoreCase))
            totalNuevo = Importe(detalles.GetValue("totalNuevo", StringComparison.OrdinalIgnoreCase))
        End If
        Return New CobroSuperaTotalException(mensaje, puedeConfirmar, sobra, cobrado, totalNuevo)
    End Function

    Private Shared Function Importe(token As JToken) As Decimal?
        If token Is Nothing OrElse (token.Type <> JTokenType.Integer AndAlso token.Type <> JTokenType.Float) Then
            Return Nothing
        End If
        Return token.Value(Of Decimal)()
    End Function

    ''' <summary>
    ''' PURA. «Con este cambio sobran 8,47 € de lo que el cliente ya ha pagado. ¿Quiere guardar igualmente? Se avisará a Administración.»
    ''' Sin el importe, el mensaje de la API (que ya trae la pregunta).
    ''' </summary>
    Public Function Pregunta() As String
        If Not Sobra.HasValue Then
            Return Message
        End If
        Return $"Con este cambio sobran {Sobra.Value.ToString("N2", New CultureInfo("es-ES"))} € de lo que el cliente ya ha pagado. ¿Quiere guardar igualmente? Se avisará a Administración."
    End Function

    ''' <summary>
    ''' Guarda avisando de lo cobrado de más (AvisaCobroSuperaTotal = True solo durante la llamada); si la API contesta COBRO_SUPERA_TOTAL
    ''' confirmable, pregunta (con «No» por defecto, <paramref name="preguntar"/>): Sí → ConfirmarCobroSuperaTotal = True y se repite la misma
    ''' llamada; No → <see cref="GuardadoCanceladoPorCobroSuperaTotalException"/> (no se guarda, se sigue editando). No vacía
    ''' ConfirmarCobroSuperaTotal: lo hace quien empieza un guardado nuevo (<see cref="GuardadoPedidoConAvisos"/>), para que el reintento de
    ''' otro aviso tras el Sí no vuelva a preguntar.
    ''' </summary>
    Public Shared Async Function GuardarPreguntando(Of T)(pedido As PedidoVentaDTO, guardar As Func(Of Task(Of T)),
                                                          preguntar As Func(Of String, String, Task(Of Boolean))) As Task(Of T)
        Dim aviso As CobroSuperaTotalException = Nothing
        Try
            pedido.AvisaCobroSuperaTotal = True
            Try
                Return Await guardar()
            Catch ex As CobroSuperaTotalException When ex.PuedeConfirmar AndAlso Not pedido.ConfirmarCobroSuperaTotal.GetValueOrDefault()
                aviso = ex ' en VB no se puede esperar el diálogo dentro del Catch
            End Try
            If Not Await preguntar(TITULO, aviso.Pregunta()) Then
                Throw New GuardadoCanceladoPorCobroSuperaTotalException()
            End If
            pedido.ConfirmarCobroSuperaTotal = True
            Return Await guardar()
        Finally
            pedido.AvisaCobroSuperaTotal = Nothing
        End Try
    End Function
End Class

''' <summary>
''' Carlos 22/12/26: el usuario NO guarda el cambio que deja cobrado de más; no se guarda y se sigue editando. Hereda de
''' <see cref="GuardadoCanceladoPorFechaEntregaException"/> para que los guardados que ya tratan esa cancelación (volver a editar sin más
''' mensajes) traten igual esta.
''' </summary>
Public Class GuardadoCanceladoPorCobroSuperaTotalException
    Inherits GuardadoCanceladoPorFechaEntregaException

    Public Sub New()
        MyBase.New("No se ha guardado: con el cambio sobraría parte de lo que el cliente ya ha pagado.")
    End Sub
End Class

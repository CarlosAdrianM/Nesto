Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' NestoAPI#538 (Carlos 11/12/26): al modificar un pedido (PUT), si se quedaría sin ninguna línea (sin contar los portes ni la
''' comisión de reembolso automáticos), la API no guarda nada y contesta 409 PEDIDO_SIN_LINEAS con
''' error.details = { puedeBorrarse, motivo }. Con puedeBorrarse se pregunta «¿Quiere borrarlo?»: Sí → se repite el PUT con
''' SiQuedaSinLineas = "Borrar" y la API lo borra por el camino del borrado normal (respuesta con PedidoBorrado = true); No → no se
''' guarda y el pedido se queda como estaba en pantalla. Sin puedeBorrarse, solo el mensaje de la API. Si al repetir la API no lo
''' puede borrar contesta 409 PEDIDO_NO_SE_PUEDE_BORRAR, que llega como esta misma excepción con PuedeBorrarse = False.
''' Mismo patrón que <see cref="InscripcionesEventoAnularException"/>. Compartida por el detalle y la plantilla.
''' </summary>
Public Class PedidoSinLineasException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "PEDIDO_SIN_LINEAS"
    Public Const CODIGO_NO_SE_PUEDE_BORRAR As String = "PEDIDO_NO_SE_PUEDE_BORRAR"
    ''' <summary>Valor de <see cref="PedidoVentaDTO.SiQuedaSinLineas"/> para que la API borre el pedido.</summary>
    Public Const BORRAR As String = "Borrar"
    Public Const TITULO As String = "Pedido sin líneas"
    Public Const PREGUNTA As String = "El pedido se queda sin líneas. ¿Quiere borrarlo?"

    Public Sub New(mensaje As String, puedeBorrarse As Boolean, Optional motivo As String = Nothing)
        MyBase.New(mensaje)
        Me.PuedeBorrarse = puedeBorrarse
        Me.Motivo = motivo
    End Sub

    Public ReadOnly Property PuedeBorrarse As Boolean
    Public ReadOnly Property Motivo As String

    ''' <summary>
    ''' Si el error de la API es PEDIDO_SIN_LINEAS o PEDIDO_NO_SE_PUEDE_BORRAR, la excepción; si no, Nothing. El mensaje es el de
    ''' la API; si el motivo no está ya dentro, se añade debajo.
    ''' </summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As PedidoSinLineasException
        Dim errorObj As JObject = TryCast(detallesError?("error"), JObject)
        Dim codigo As String = errorObj?("code")?.ToString()
        If codigo <> CODIGO_ERROR AndAlso codigo <> CODIGO_NO_SE_PUEDE_BORRAR Then
            Return Nothing
        End If
        Dim mensaje As String = errorObj("message")?.ToString()
        If String.IsNullOrWhiteSpace(mensaje) Then
            mensaje = mensajeLegible
        End If
        Dim detalles As JObject = TryCast(errorObj("details"), JObject)
        Dim puedeBorrarse As Boolean = False
        Dim motivo As String = Nothing
        If detalles IsNot Nothing Then
            Dim token As JToken = If(detalles("puedeBorrarse"), detalles("PuedeBorrarse"))
            If token IsNot Nothing AndAlso token.Type = JTokenType.Boolean Then
                puedeBorrarse = token.Value(Of Boolean)()
            End If
            motivo = If(detalles("motivo"), detalles("Motivo"))?.ToString()
        End If
        If codigo = CODIGO_NO_SE_PUEDE_BORRAR Then
            puedeBorrarse = False
        End If
        If Not puedeBorrarse AndAlso Not String.IsNullOrWhiteSpace(motivo) AndAlso
            (String.IsNullOrWhiteSpace(mensaje) OrElse Not mensaje.Contains(motivo.Trim())) Then
            mensaje = If(String.IsNullOrWhiteSpace(mensaje), motivo.Trim(), mensaje & Environment.NewLine & Environment.NewLine & motivo.Trim())
        End If
        Return New PedidoSinLineasException(mensaje, puedeBorrarse, motivo)
    End Function

    ''' <summary>
    ''' Guarda; si la API contesta PEDIDO_SIN_LINEAS y se puede borrar, pregunta (<see cref="PREGUNTA"/>): Sí → repite la misma
    ''' llamada con SiQuedaSinLineas = "Borrar"; No → <see cref="GuardadoCanceladoPorPedidoSinLineasException"/> (no se guarda, se
    ''' sigue editando). Si no se puede borrar, la excepción sigue hacia arriba con el mensaje de la API. No vacía
    ''' SiQuedaSinLineas al empezar: lo hace quien empieza un guardado nuevo (<see cref="GuardadoPedidoConAvisos"/>), para que un
    ''' reintento de otro aviso (inscripciones) tras el Sí no vuelva a preguntar.
    ''' </summary>
    Public Shared Async Function GuardarPreguntando(Of T)(pedido As PedidoVentaDTO, guardar As Func(Of Task(Of T)),
                                                          preguntar As Func(Of String, String, Task(Of Boolean))) As Task(Of T)
        Dim aviso As PedidoSinLineasException = Nothing
        Try
            Return Await guardar()
        Catch ex As PedidoSinLineasException When ex.PuedeBorrarse AndAlso pedido.SiQuedaSinLineas <> BORRAR
            aviso = ex ' en VB no se puede esperar el diálogo dentro del Catch
        End Try
        If Not Await preguntar(TITULO, PREGUNTA) Then
            Throw New GuardadoCanceladoPorPedidoSinLineasException()
        End If
        pedido.SiQuedaSinLineas = BORRAR
        Return Await guardar()
    End Function
End Class

''' <summary>
''' NestoAPI#538: el usuario ha dicho que NO quiere borrar el pedido que se queda sin líneas; no se guarda y se sigue editando.
''' Hereda de <see cref="GuardadoCanceladoPorFechaEntregaException"/> para que los guardados que ya tratan esa cancelación
''' (volver a editar sin más mensajes) traten igual esta.
''' </summary>
Public Class GuardadoCanceladoPorPedidoSinLineasException
    Inherits GuardadoCanceladoPorFechaEntregaException

    Public Sub New()
        MyBase.New("No se ha guardado: el pedido se quedaría sin líneas.")
    End Sub
End Class

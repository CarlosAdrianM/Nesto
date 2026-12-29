Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Incidencia 1790 (Carlos 29/12/26, gemela de NestoAPI ReglaCambioEntregaNota): una nota de entrega que se recogía en la tienda pasa a
''' enviarse y no llega al mínimo de portes. Con <see cref="PedidoVentaDTO.AvisaPortesNota"/> = True la API no guarda nada y contesta 409
''' NOTA_ENVIO_SIN_PORTES con error.details = { portes, base, minimo, falta, puedeConfirmar, opciones: [{ Codigo, Texto }] }. Se enseñan las
''' opciones que mande la API (hoy, una factura solo con los portes) y se repite el PUT con <see cref="PedidoVentaDTO.PortesNota"/> = el
''' código elegido; si se cancela no se guarda y la nota sigue en pantalla. El mismo código sin puedeConfirmar es un 400: solo el mensaje.
''' </summary>
Public Class PortesNotaEnvioException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "NOTA_ENVIO_SIN_PORTES"
    Public Const TITULO As String = "Portes de la nota de entrega"
    Public Const OPCION_FACTURA_SOLO_PORTES As String = "FacturaSoloPortes"

    Public Class Opcion
        Public Property Codigo As String
        Public Property Texto As String
    End Class

    Public Sub New(mensaje As String, puedeConfirmar As Boolean, opciones As IEnumerable(Of Opcion))
        MyBase.New(mensaje)
        Me.Opciones = If(opciones, Enumerable.Empty(Of Opcion)()).Where(Function(o) Not String.IsNullOrWhiteSpace(o?.Codigo)).ToList()
        Me.PuedeConfirmar = puedeConfirmar AndAlso Me.Opciones.Any()
    End Sub

    Public ReadOnly Property PuedeConfirmar As Boolean
    Public ReadOnly Property Opciones As List(Of Opcion)

    ''' <summary>Si el error de la API es NOTA_ENVIO_SIN_PORTES, la excepción con sus opciones; si no, Nothing.</summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As PortesNotaEnvioException
        Dim errorObj As JObject = TryCast(detallesError?("error"), JObject)
        If errorObj?("code")?.ToString() <> CODIGO_ERROR Then
            Return Nothing
        End If
        Dim mensaje As String = errorObj("message")?.ToString()
        Dim detalles As JObject = TryCast(errorObj.GetValue("details", StringComparison.OrdinalIgnoreCase), JObject)
        Dim confirmar As JToken = detalles?.GetValue("puedeConfirmar", StringComparison.OrdinalIgnoreCase)
        Dim lista As JArray = TryCast(detalles?.GetValue("opciones", StringComparison.OrdinalIgnoreCase), JArray)
        Dim opciones = If(lista, New JArray()).OfType(Of JObject)().Select(Function(o) New Opcion With {
            .Codigo = o.GetValue("Codigo", StringComparison.OrdinalIgnoreCase)?.ToString(),
            .Texto = o.GetValue("Texto", StringComparison.OrdinalIgnoreCase)?.ToString()})
        Return New PortesNotaEnvioException(If(String.IsNullOrWhiteSpace(mensaje), mensajeLegible, mensaje),
            confirmar IsNot Nothing AndAlso confirmar.Type = JTokenType.Boolean AndAlso confirmar.Value(Of Boolean)(), opciones)
    End Function

    ''' <summary>PURA. El mensaje de la API y, debajo, lo que hace cada opción, con su texto tal cual.</summary>
    Public Function Pregunta() As String
        Return Message & Environment.NewLine & Environment.NewLine &
            String.Join(Environment.NewLine, Opciones.Where(Function(o) Not String.IsNullOrWhiteSpace(o.Texto)).Select(Function(o) "• " & o.Texto))
    End Function

    ''' <summary>
    ''' Guarda avisando de los portes si es una nota de entrega (AvisaPortesNota = True solo durante la llamada; en los demás pedidos no viaja);
    ''' ante el 409 confirmable, <paramref name="elegir"/> devuelve el código de la opción (Nothing = cancelar) y se repite la misma llamada.
    ''' PortesNota no se vacía aquí: lo hace quien empieza un guardado nuevo, para que el reintento de otro aviso no vuelva a preguntar.
    ''' </summary>
    Public Shared Async Function GuardarPreguntando(Of T)(pedido As PedidoVentaDTO, guardar As Func(Of Task(Of T)),
                                                          elegir As Func(Of PortesNotaEnvioException, String)) As Task(Of T)
        If Not pedido.notaEntrega Then
            Return Await guardar()
        End If
        Dim aviso As PortesNotaEnvioException = Nothing
        Try
            pedido.AvisaPortesNota = True
            Try
                Return Await guardar()
            Catch ex As PortesNotaEnvioException When ex.PuedeConfirmar AndAlso String.IsNullOrWhiteSpace(pedido.PortesNota)
                aviso = ex ' en VB no se puede esperar dentro del Catch
            End Try
            Dim codigo As String = elegir(aviso)
            If String.IsNullOrWhiteSpace(codigo) Then
                Throw New GuardadoCanceladoPorPortesNotaException()
            End If
            pedido.PortesNota = codigo
            Return Await guardar()
        Finally
            pedido.AvisaPortesNota = Nothing
        End Try
    End Function
End Class

''' <summary>Incidencia 1790: ha cancelado la pregunta de los portes; no se ha guardado nada y se sigue editando la nota.</summary>
Public Class GuardadoCanceladoPorPortesNotaException
    Inherits GuardadoCanceladoPorFechaEntregaException

    Public Sub New()
        MyBase.New("No se ha guardado: falta decidir los portes de la nota de entrega.")
    End Sub
End Class

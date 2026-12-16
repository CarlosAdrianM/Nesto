Imports System.Threading.Tasks
Imports Newtonsoft.Json.Linq

''' <summary>
''' Carlos 15/12/26 (gemela de NestoAPI ReglaRestoAlContado): «El resto al contado, pero avisando antes al usuario y que lo acepte
''' explícitamente». Al crear (POST) o modificar (PUT) un pedido «Por entregas» con plazos partidos que la ficha del cliente solo admite
''' desde un importe, con <see cref="PedidoVentaDTO.AvisaRestoAlContado"/> = True la API no guarda nada y contesta 409
''' RESTO_AL_CONTADO_SIN_ACEPTAR con error.details = { plazosPago, importeMinimo, puedeConfirmar } y el mensaje ya redactado que acaba
''' en «¿Lo acepta?». Se pregunta con ese mensaje tal cual: Sí → se repite con <see cref="PedidoVentaDTO.AceptaRestoAlContado"/> = True;
''' No → no se guarda y el pedido se queda en pantalla con todo lo tecleado. Mismo patrón que <see cref="ProductosRepetidosException"/>.
''' Con el interruptor de la API apagado (o una API vieja) no llega nunca y todo se guarda como siempre.
''' </summary>
Public Class RestoAlContadoException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "RESTO_AL_CONTADO_SIN_ACEPTAR"
    Public Const TITULO As String = "Resto al contado"

    Public Sub New(mensaje As String, puedeConfirmar As Boolean, Optional plazosPago As String = Nothing, Optional importeMinimo As Decimal? = Nothing)
        MyBase.New(mensaje)
        Me.PuedeConfirmar = puedeConfirmar
        Me.PlazosPago = plazosPago
        Me.ImporteMinimo = importeMinimo
    End Sub

    Public ReadOnly Property PuedeConfirmar As Boolean
    ''' <summary>error.details.plazosPago: los plazos partidos del pedido (p. ej. «3/30»).</summary>
    Public ReadOnly Property PlazosPago As String
    ''' <summary>error.details.importeMinimo: desde qué importe admite la ficha esos plazos.</summary>
    Public ReadOnly Property ImporteMinimo As Decimal?

    ''' <summary>Si el error de la API es RESTO_AL_CONTADO_SIN_ACEPTAR, la excepción con su mensaje; si no, Nothing.</summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As RestoAlContadoException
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
        Dim plazos As String = Nothing
        Dim minimo As Decimal? = Nothing
        If detalles IsNot Nothing Then
            Dim token As JToken = detalles.GetValue("puedeConfirmar", StringComparison.OrdinalIgnoreCase)
            puedeConfirmar = token IsNot Nothing AndAlso token.Type = JTokenType.Boolean AndAlso token.Value(Of Boolean)()
            plazos = detalles.GetValue("plazosPago", StringComparison.OrdinalIgnoreCase)?.ToString()?.Trim()
            Dim tokenMinimo As JToken = detalles.GetValue("importeMinimo", StringComparison.OrdinalIgnoreCase)
            If tokenMinimo IsNot Nothing AndAlso (tokenMinimo.Type = JTokenType.Integer OrElse tokenMinimo.Type = JTokenType.Float) Then
                minimo = tokenMinimo.Value(Of Decimal)()
            End If
        End If
        Return New RestoAlContadoException(mensaje, puedeConfirmar, plazos, minimo)
    End Function

    ''' <summary>
    ''' Guarda avisando del resto al contado (AvisaRestoAlContado = True solo durante la llamada); si la API contesta
    ''' RESTO_AL_CONTADO_SIN_ACEPTAR confirmable, pregunta con su mensaje tal cual: Sí → AceptaRestoAlContado = True y se repite la misma
    ''' llamada; No → <see cref="GuardadoCanceladoPorRestoAlContadoException"/> (no se guarda, se sigue editando). Si ya estaba aceptado
    ''' en ESTE guardado (el reintento de otro aviso, o «de todos modos» tras la validación), no vuelve a preguntar. No vacía
    ''' AceptaRestoAlContado: lo hace quien empieza y termina el guardado (<see cref="OlvidarAceptacion"/>).
    ''' </summary>
    Public Shared Async Function GuardarPreguntando(Of T)(pedido As PedidoVentaDTO, guardar As Func(Of Task(Of T)),
                                                          preguntar As Func(Of String, String, Task(Of Boolean))) As Task(Of T)
        Dim aviso As RestoAlContadoException = Nothing
        Try
            pedido.AvisaRestoAlContado = True
            Try
                Return Await guardar()
            Catch ex As RestoAlContadoException When ex.PuedeConfirmar AndAlso Not pedido.AceptaRestoAlContado.GetValueOrDefault()
                aviso = ex ' en VB no se puede esperar el diálogo dentro del Catch
            End Try
            If Not Await preguntar(TITULO, aviso.Message) Then
                Throw New GuardadoCanceladoPorRestoAlContadoException()
            End If
            pedido.AceptaRestoAlContado = True
            Return Await guardar()
        Finally
            pedido.AvisaRestoAlContado = Nothing
        End Try
    End Function

    ''' <summary>
    ''' La aceptación vale solo para el guardado en el que se da: se llama al empezar y al terminar cada guardado (haya ido bien o no)
    ''' para que ninguno de los dos campos viaje en el siguiente.
    ''' </summary>
    Public Shared Sub OlvidarAceptacion(pedido As PedidoVentaDTO)
        If pedido Is Nothing Then
            Return
        End If
        pedido.AvisaRestoAlContado = Nothing
        pedido.AceptaRestoAlContado = Nothing
    End Sub
End Class

''' <summary>
''' Carlos 15/12/26: el usuario NO acepta que el resto del pedido «Por entregas» se facture al contado; no se guarda y se sigue editando
''' (puede cambiar los plazos o el modo de facturación). Hereda de <see cref="GuardadoCanceladoPorFechaEntregaException"/> para que los
''' guardados que ya tratan esa cancelación (volver a editar sin más mensajes) traten igual esta.
''' </summary>
Public Class GuardadoCanceladoPorRestoAlContadoException
    Inherits GuardadoCanceladoPorFechaEntregaException

    Public Sub New()
        MyBase.New("No se ha guardado: no ha aceptado facturar el resto al contado.")
    End Sub
End Class

Imports Newtonsoft.Json.Linq

''' <summary>
''' Sugerencia 1773 (envío 252439, pedido 933064): imprimir la etiqueta de Reparto propio ya deja el envío tramitado; si la ruta del
''' pedido no es nuestra, la API contesta 409 REPARTO_PROPIO_RUTA_AJENA sin haber tocado nada (solo si se le manda
''' <c>avisaRutaAjena=true</c>). Sí → se repite la MISMA llamada con <c>confirmarRutaAjena=true</c>. El Message es la pregunta de la
''' API para el usuario, tal cual.
''' </summary>
Public Class RepartoPropioRutaAjenaException
    Inherits Exception

    Public Const CODIGO As String = "REPARTO_PROPIO_RUTA_AJENA"

    Public Sub New(mensaje As String)
        MyBase.New(mensaje)
    End Sub

    ''' <summary>La excepción si la respuesta es ese 409 con su mensaje; Nothing en cualquier otro caso.</summary>
    Public Shared Function DesdeRespuesta(codigoEstado As Integer, cuerpo As String) As RepartoPropioRutaAjenaException
        If codigoEstado <> 409 OrElse String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Dim json As JObject
        Try
            json = JObject.Parse(cuerpo)
        Catch
            Return Nothing
        End Try
        If Not String.Equals(json.Value(Of String)("Codigo"), CODIGO, StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If
        Dim mensaje As String = json.Value(Of String)("Message")
        Return If(String.IsNullOrWhiteSpace(mensaje), Nothing, New RepartoPropioRutaAjenaException(mensaje.Trim()))
    End Function
End Class

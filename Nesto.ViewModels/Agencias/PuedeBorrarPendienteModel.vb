''' <summary>
''' Envío 251983 (17/12/26): respuesta de GET api/EnviosAgencias/{id}/PuedeBorrarPendiente. Mismos nombres que el servidor.
''' </summary>
Public Class PuedeBorrarPendienteModel
    Public Property Envio As Integer
    Public Property PuedeBorrar As Boolean
    Public Property Codigo As String
    Public Property Motivo As String
End Class

''' <summary>Qué hace «Borrar» en la pestaña Pendientes con un envío que ya tiene código de barras.</summary>
Public Enum AccionBorrarPendiente
    ''' <summary>Sin código: se borra sin más.</summary>
    Borrar
    ''' <summary>La agencia lo tiene registrado y sabe anularlo: primero en la agencia y luego en la BD (Nesto#411).</summary>
    AnularEnAgenciaYBorrar
    ''' <summary>No se borra: se enseña el motivo.</summary>
    NoSePuede
End Enum

Public NotInheritable Class ReglaBorrarPendiente
    Private Sub New()
    End Sub

    ''' <summary>
    ''' La decisión de «Borrar» un pendiente. Con código y una agencia sin anulación remota (GLS: el código es local), manda lo que
    ''' diga la API (<paramref name="respuestaApi"/>); sin respuesta (API vieja o fallo), como siempre: no se borra.
    ''' </summary>
    Public Shared Function Decidir(codigoBarras As String, tieneAnulacionRemota As Boolean, respuestaApi As PuedeBorrarPendienteModel,
                                   ByRef motivo As String) As AccionBorrarPendiente
        motivo = Nothing
        If String.IsNullOrWhiteSpace(codigoBarras) Then
            Return AccionBorrarPendiente.Borrar
        End If
        If tieneAnulacionRemota Then
            Return AccionBorrarPendiente.AnularEnAgenciaYBorrar
        End If
        If respuestaApi IsNot Nothing AndAlso respuestaApi.PuedeBorrar Then
            Return AccionBorrarPendiente.Borrar
        End If
        motivo = If(respuestaApi IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(respuestaApi.Motivo),
            respuestaApi.Motivo,
            $"No se puede borrar un envío ya registrado en la agencia (albarán {codigoBarras.Trim()}) porque la agencia no permite anularlo desde Nesto.")
        Return AccionBorrarPendiente.NoSePuede
    End Function
End Class

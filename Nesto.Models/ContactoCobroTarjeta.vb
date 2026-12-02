Imports System.Text.RegularExpressions

''' <summary>
''' Sugerencia 1554 (María José, aprobada por Carlos 02/12/26): el móvil y el correo que se proponen para mandar el enlace de
''' cobro con tarjeta, sacados de la ficha del cliente (su contacto). Un único núcleo para el detalle del pedido y la plantilla
''' de venta.
''' <list type="bullet">
''' <item>Móvil: el primer móvil español válido del campo teléfono de la ficha (empieza por 6 o 7 y tiene 9 cifras, sin
''' espacios, puntos, guiones ni paréntesis y sin el prefijo +34 / 0034). Si no hay ninguno, vacío.</item>
''' <item>Correo: el mismo criterio que ya usaba la plantilla para el cobro con tarjeta: el de factura electrónica (cargo 22)
''' y, si no hay, el de agencia (<see cref="CorreoCliente.CorreoAgencia"/>: cargo 26 o el primero que tenga correo).</item>
''' <item>Solo se rellena lo que está vacío o lo que se rellenó solo antes (de otro cliente o contacto): lo que ha escrito el
''' usuario no se pisa nunca.</item>
''' </list>
''' </summary>
Public NotInheritable Class ContactoCobroTarjeta
    Private Shared ReadOnly SeparadoresTelefonos As Char() = {"/"c, ","c, ";"c, "|"c}
    Private Shared ReadOnly PatronMovil As New Regex("^[67][0-9]{8}$")

    Private Sub New()
    End Sub

    ''' <summary>El primer móvil español válido de los teléfonos de la ficha (vacío si no hay ninguno).</summary>
    Public Shared Function Movil(telefonos As String) As String
        If String.IsNullOrWhiteSpace(telefonos) Then
            Return String.Empty
        End If
        For Each trozo In telefonos.Split(SeparadoresTelefonos, StringSplitOptions.RemoveEmptyEntries)
            Dim limpio = Limpiar(trozo)
            If PatronMovil.IsMatch(limpio) Then
                Return limpio
            End If
        Next
        Return String.Empty
    End Function

    Private Shared Function Limpiar(telefono As String) As String
        Dim limpio = Regex.Replace(If(telefono, String.Empty), "[\s\.\-\(\)]", String.Empty)
        If limpio.StartsWith("+34") Then
            limpio = limpio.Substring(3)
        ElseIf limpio.StartsWith("0034") Then
            limpio = limpio.Substring(4)
        End If
        Return limpio
    End Function

    ''' <summary>El correo de la ficha para el enlace de pago: factura electrónica y, si no hay, el de agencia (vacío si no hay ninguno).</summary>
    Public Shared Function Correo(personas As IEnumerable(Of PersonaContactoCorreo)) As String
        Dim lista = If(personas, Enumerable.Empty(Of PersonaContactoCorreo)()).Where(Function(p) p IsNot Nothing).ToList()
        Dim correoCliente As New CorreoCliente(lista)
        Dim elegido As String = correoCliente.CorreoUnicoFacturaElectronica()
        If String.IsNullOrWhiteSpace(elegido) Then
            elegido = correoCliente.CorreoAgencia()
        End If
        Return If(elegido?.Trim(), String.Empty)
    End Function

    ''' <summary>
    ''' Lo que debe quedar en el campo: <paramref name="propuesto"/> si el campo está vacío o tiene lo que se rellenó solo la vez
    ''' anterior (<paramref name="rellenadoAntes"/>); si no, lo que hay (lo ha escrito el usuario o venía así).
    ''' </summary>
    Public Shared Function Rellenar(actual As String, rellenadoAntes As String, propuesto As String) As String
        If String.IsNullOrWhiteSpace(actual) Then
            Return If(String.IsNullOrEmpty(propuesto), actual, propuesto)
        End If
        If Not String.IsNullOrEmpty(rellenadoAntes) AndAlso String.Equals(actual.Trim(), rellenadoAntes.Trim(), StringComparison.OrdinalIgnoreCase) Then
            Return If(propuesto, String.Empty)
        End If
        Return actual
    End Function

    ''' <summary>
    ''' <see cref="Rellenar"/> y además lleva la cuenta de lo rellenado solo: si el campo queda con lo propuesto, se apunta en
    ''' <paramref name="rellenado"/> (para poder cambiarlo con otra ficha); si queda vacío, se olvida.
    ''' </summary>
    Public Shared Function Aplicar(actual As String, ByRef rellenado As String, propuesto As String) As String
        Dim nuevo As String = Rellenar(actual, rellenado, propuesto)
        If Not String.IsNullOrEmpty(propuesto) AndAlso String.Equals(nuevo, propuesto) Then
            rellenado = propuesto
        ElseIf String.IsNullOrWhiteSpace(nuevo) Then
            rellenado = Nothing
        End If
        Return nuevo
    End Function

    ''' <summary>¿Hay algo que rellenar? (algún campo vacío o con lo rellenado antes). Para no preguntar a la API si no.</summary>
    Public Shared Function HayQueRellenar(correoActual As String, correoRellenadoAntes As String, movilActual As String, movilRellenadoAntes As String) As Boolean
        Return SePuedeTocar(correoActual, correoRellenadoAntes) OrElse SePuedeTocar(movilActual, movilRellenadoAntes)
    End Function

    Private Shared Function SePuedeTocar(actual As String, rellenadoAntes As String) As Boolean
        Return String.IsNullOrWhiteSpace(actual) OrElse
            (Not String.IsNullOrEmpty(rellenadoAntes) AndAlso String.Equals(actual.Trim(), rellenadoAntes.Trim(), StringComparison.OrdinalIgnoreCase))
    End Function
End Class

''' <summary>Sugerencia 1554: lo que hace falta de la ficha (cliente y contacto) para proponer el móvil y el correo del cobro con tarjeta.</summary>
Public Class DatosContactoCobroTarjeta
    Public Property Telefono As String
    Public Property Personas As New List(Of PersonaContactoCorreo)
End Class

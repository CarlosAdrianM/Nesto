''' <summary>
''' Sugerencia 752 (NestoAPI, Carlos 14/12/26): otro contacto del mismo cliente que también lleva el vendedor que marca «Quitar de mi
''' listado» (GET api/Clientes/DejarDeVisitar/OtrosContactos). Se le pregunta si quiere quitarlos también; nunca se quitan solos.
''' </summary>
Public Class OtroContactoDejarDeVisitar
    Public Property Contacto As String
    Public Property Nombre As String
    ''' <summary>«Dirección, Población».</summary>
    Public Property Direccion As String
    ''' <summary>
    ''' Aditivo (NestoAPI 9b74c407, 14/12/26): está en estado 7 (comisiona sin visita) y al confirmarlo solo se le cambia el vendedor.
    ''' Con la API anterior llega False.
    ''' </summary>
    Public Property SoloVendedor As Boolean
    ''' <summary>Aditivo: qué se hará con él, de usted y listo para enseñar.</summary>
    Public Property QueSeHara As String

    ''' <summary>
    ''' «Contacto 0 · Nombre (Dirección)», para la lista del diálogo; si solo se le cambia el vendedor, « — {QueSeHara}» al final, porque
    ''' la pregunta («¿Quiere quitarlos también de su listado?») no es exacta para ese.
    ''' </summary>
    Public ReadOnly Property Descripcion As String
        Get
            Dim texto As String = $"Contacto {Contacto?.Trim()}"
            If Not String.IsNullOrWhiteSpace(Nombre) Then
                texto &= $" · {Nombre.Trim()}"
            End If
            If Not String.IsNullOrWhiteSpace(Direccion) Then
                texto &= $" ({Direccion.Trim()})"
            End If
            If SoloVendedor AndAlso Not String.IsNullOrWhiteSpace(QueSeHara) Then
                texto &= $" — {QueSeHara.Trim()}"
            End If
            Return texto
        End Get
    End Property
End Class

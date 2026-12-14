''' <summary>
''' Sugerencia 752 (NestoAPI, Carlos 14/12/26): otro contacto del mismo cliente que también lleva el vendedor que marca «Quitar de mi
''' listado» (GET api/Clientes/DejarDeVisitar/OtrosContactos). Se le pregunta si quiere quitarlos también; nunca se quitan solos.
''' </summary>
Public Class OtroContactoDejarDeVisitar
    Public Property Contacto As String
    Public Property Nombre As String
    ''' <summary>«Dirección, Población».</summary>
    Public Property Direccion As String

    ''' <summary>«Contacto 0 · Nombre (Dirección)», para la lista del diálogo.</summary>
    Public ReadOnly Property Descripcion As String
        Get
            Dim texto As String = $"Contacto {Contacto?.Trim()}"
            If Not String.IsNullOrWhiteSpace(Nombre) Then
                texto &= $" · {Nombre.Trim()}"
            End If
            If Not String.IsNullOrWhiteSpace(Direccion) Then
                texto &= $" ({Direccion.Trim()})"
            End If
            Return texto
        End Get
    End Property
End Class

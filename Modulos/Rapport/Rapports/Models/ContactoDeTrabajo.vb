''' <summary>
''' Sugerencia 1610 (NestoAPI, decisión de Carlos 04/12/26): GET api/SeguimientosClientes/ContactoDeTrabajo. Antes de guardar un rapport
''' NUEVO, la API dice en qué contacto «de trabajo» se debería registrar (calle: estado 0; teléfono: estado 9; quien no es vendedor: Nada).
''' </summary>
Public Class ContactoDeTrabajoRespuesta
    Public Const NADA As String = "Nada"
    Public Const PROPONER As String = "Proponer"
    Public Const ELEGIR As String = "Elegir"
    Public Const AVISAR As String = "Avisar"

    ''' <summary>Nada, Proponer, Elegir o Avisar.</summary>
    Public Property Accion As String
    ''' <summary>Los contactos de trabajo (sin anulados), en orden de contacto. Vacía con Nada o Avisar.</summary>
    Public Property Contactos As List(Of ContactoDeTrabajo) = New List(Of ContactoDeTrabajo)
    ''' <summary>El contacto desde el que se registra.</summary>
    Public Property ContactoActual As ContactoDeTrabajo
    Public Property EstadoDeTrabajo As Short?
    ''' <summary>El texto de usted para enseñar. Nothing con Nada.</summary>
    Public Property Mensaje As String
End Class

Public Class ContactoDeTrabajo
    Public Property Contacto As String
    Public Property Nombre As String
    ''' <summary>«Dirección, Población».</summary>
    Public Property Direccion As String
    Public Property Estado As Short?
    ''' <summary>El vendedor de la ficha de ese contacto.</summary>
    Public Property Vendedor As String

    ''' <summary>«Contacto 0 · Nombre (Dirección)», como en «Quitar de mi listado».</summary>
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

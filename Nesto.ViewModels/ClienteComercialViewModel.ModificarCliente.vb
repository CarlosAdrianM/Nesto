Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Models.Nesto.Models

''' <summary>
''' Sugerencia 1687 (Laura, OK de Carlos 15/12/26): la lista de personas de contacto de la ficha comercial sigue de solo lectura;
''' «Modificar cliente…» abre la ventana de modificar que ya existe (CrearClienteView) con el cliente y el contacto que se están
''' viendo, que es donde se añaden personas, se cambian y se marca «Facturación Electrónica». Mismos parámetros que la plantilla
''' (NavegarAClienteCrear) y «Fichas equivalentes». Al volver, si se ha guardado ESTE cliente, la ficha se vuelve a leer.
''' </summary>
Partial Public Class ClienteComercialViewModel

    Public Const REGION_PRINCIPAL As String = "MainRegion"
    Public Const VISTA_MODIFICAR_CLIENTE As String = "CrearClienteView"

    ''' <summary>Para navegar a la ventana de modificar (Nothing = el botón no se puede usar).</summary>
    Public Property Navegacion As IServicioNavegacion
    ''' <summary>Para saber que se ha guardado el cliente (ClienteCreadoMensaje, el mismo de alta y modificación).</summary>
    Public Property Mensajero As IMessenger

    Private _modificarClienteCommand As RelayCommand
    Public ReadOnly Property ModificarClienteCommand As RelayCommand
        Get
            If _modificarClienteCommand Is Nothing Then
                _modificarClienteCommand = New RelayCommand(AddressOf OnModificarCliente, AddressOf CanModificarCliente)
            End If
            Return _modificarClienteCommand
        End Get
    End Property

    ''' <summary>Lo que se espera que se guarde (empresa|cliente|contacto); Nothing si no se ha abierto la ventana desde aquí.</summary>
    Private _claveModificandoCliente As String

    Friend Function CanModificarCliente() As Boolean
        Return Navegacion IsNot Nothing AndAlso clienteActivo IsNot Nothing AndAlso
            Not String.IsNullOrWhiteSpace(clienteActivo.empresa) AndAlso Not String.IsNullOrWhiteSpace(clienteActivo.cliente) AndAlso
            clienteActivo.contacto IsNot Nothing
    End Function

    Private Sub OnModificarCliente()
        If Not CanModificarCliente() Then
            Return
        End If
        Dim empresa As String = clienteActivo.empresa.Trim()
        Dim cliente As String = clienteActivo.cliente.Trim()
        Dim contacto As String = clienteActivo.contacto.Trim()
        _claveModificandoCliente = String.Join("|", empresa, cliente, contacto)
        If Mensajero IsNot Nothing AndAlso Not Mensajero.IsRegistered(Of ClienteCreadoMensaje)(Me) Then
            Mensajero.Register(Of ClienteCreadoMensaje)(Me, Sub(r, m) DirectCast(r, ClienteComercialViewModel).AlGuardarseCliente(m.Value))
        End If
        Navegacion.RequestNavigate(REGION_PRINCIPAL, VISTA_MODIFICAR_CLIENTE, New ParametrosNavegacion From {
            {"empresaParameter", empresa},
            {"clienteParameter", cliente},
            {"contactoParameter", contacto}
        })
    End Sub

    ''' <summary>
    ''' Se ha guardado un cliente en CrearClienteView. Si es el que se abrió desde aquí y la ficha sigue en él, se vuelve a leer
    ''' (las personas de contacto y lo demás que se haya cambiado); si no, nada. En los dos casos se deja de escuchar.
    ''' </summary>
    Friend Function AlGuardarseCliente(guardado As Clientes) As Task
        If guardado Is Nothing OrElse _claveModificandoCliente Is Nothing Then
            Return Task.CompletedTask
        End If
        Dim clave As String = String.Join("|", guardado.Empresa?.Trim(), guardado.Nº_Cliente?.Trim(), guardado.Contacto?.Trim())
        If clave <> _claveModificandoCliente Then
            Return Task.CompletedTask ' otro cliente (p. ej. un alta en otra pestaña): se sigue esperando al nuestro
        End If
        _claveModificandoCliente = Nothing
        Mensajero?.Unregister(Of ClienteCreadoMensaje)(Me)
        If ClaveCliente(clienteActivo) <> clave Then
            Return Task.CompletedTask ' la ficha ya enseña otro cliente: no se le cambia
        End If
        Return ActualizarClienteAsync(guardado.Empresa.Trim(), guardado.Nº_Cliente.Trim(), guardado.Contacto.Trim())
    End Function
End Class

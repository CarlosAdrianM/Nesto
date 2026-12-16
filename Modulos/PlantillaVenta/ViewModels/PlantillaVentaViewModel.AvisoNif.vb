Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services

''' <summary>
''' Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): al elegir el cliente se pregunta UNA vez a la API
''' (GET api/Clientes/{cliente}/EstadoNif) y, si su NIF no está en el censo de la AEAT, se avisa en la cabecera, sin bloquear nada: el
''' pedido se guarda, pero queda RETENIDO hasta que se corrija el NIF. API anterior (404), error o tiempo agotado: nada.
''' </summary>
Partial Public Class PlantillaVentaViewModel

    ''' <summary>Friend para los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioEstadoNifCliente As IServicioEstadoNifCliente

    Private _claveAvisoNif As String
    Private _versionAvisoNif As Integer

    Private _avisoNifCliente As String
    ''' <summary>El aviso del NIF del cliente elegido; Nothing si no hay nada que decir.</summary>
    Public Property AvisoNifCliente As String
        Get
            Return _avisoNifCliente
        End Get
        Private Set(value As String)
            If _avisoNifCliente <> value OrElse (_avisoNifCliente Is Nothing) <> (value Is Nothing) Then
                _avisoNifCliente = value
                OnPropertyChanged(NameOf(AvisoNifCliente))
                OnPropertyChanged(NameOf(HayAvisoNifCliente))
            End If
        End Set
    End Property

    Public ReadOnly Property HayAvisoNifCliente As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(AvisoNifCliente)
        End Get
    End Property

    ''' <summary>Sin esperar: lo llama el cambio de cliente. Nunca lanza.</summary>
    Private Async Sub CargarAvisoNifCliente()
        Try
            Await CargarAvisoNifClienteAsync()
        Catch ex As Exception
            ' Es un aviso: si algo falla, el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>Una vez por cliente; con otro cliente se quita el aviso del anterior antes de preguntar.</summary>
    Friend Async Function CargarAvisoNifClienteAsync() As Task
        Dim clave As String = ReglasAvisoNifCliente.Clave(clienteSeleccionado?.cliente)
        If String.Equals(clave, _claveAvisoNif, StringComparison.Ordinal) Then
            Return
        End If
        _claveAvisoNif = clave
        _versionAvisoNif += 1
        Dim version As Integer = _versionAvisoNif
        AvisoNifCliente = Nothing
        If clave Is Nothing OrElse ServicioEstadoNifCliente Is Nothing Then
            Return
        End If
        Dim estado As EstadoNifClienteDTO = Nothing
        Try
            estado = Await ServicioEstadoNifCliente.Leer(clienteSeleccionado.cliente)
        Catch ex As Exception
            estado = Nothing
        End Try
        If version <> _versionAvisoNif Then
            Return ' mientras se preguntaba se ha elegido otro cliente
        End If
        AvisoNifCliente = ReglasAvisoNifCliente.TextoAviso(estado)
    End Function

End Class

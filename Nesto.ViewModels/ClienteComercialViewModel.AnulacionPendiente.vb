Imports CommunityToolkit.Mvvm.Input
Imports Newtonsoft.Json.Linq

''' <summary>
''' Anular una ficha cuando deje de tener deuda (Carlos 28/12/26). Con deuda (o con productos sin servir) la API no deja anular; antes se
''' apuntaba en un papel. Ahora, si la API dice que se puede pedir (400 con Codigo CLIENTE_NO_ANULABLE y details.puedeAnularCuandoNoDeba),
''' se pregunta y se pide con POST Clientes/{empresa}/{cliente}/AnulacionPendiente: la anula sola el proceso de la noche. Mientras tanto la
''' ficha sigue activa y se ve «Se anulará cuando deje de tener deuda…» con «Cancelar». Con una API anterior, todo como siempre.
''' </summary>
Partial Public Class ClienteComercialViewModel

    Public Const TITULO_ANULACION_PENDIENTE As String = "Anular cuando no tenga deuda"
    Private Const CODIGO_NO_ANULABLE As String = "CLIENTE_NO_ANULABLE"

    Private _anulacionPendiente As AnulacionPendienteCliente
    ''' <summary>La petición viva de la ficha que está en pantalla; Nothing si no hay.</summary>
    Public Property AnulacionPendiente As AnulacionPendienteCliente
        Get
            Return _anulacionPendiente
        End Get
        Private Set(value As AnulacionPendienteCliente)
            If SetProperty(_anulacionPendiente, value) Then
                OnPropertyChanged(NameOf(TextoAnulacionPendiente))
                CancelarAnulacionPendienteCommand.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Public ReadOnly Property TextoAnulacionPendiente As String
        Get
            If AnulacionPendiente Is Nothing Then
                Return Nothing
            End If
            Dim usuario As String = If(AnulacionPendiente.Usuario, String.Empty).Trim()
            Return $"Se anulará cuando deje de tener deuda (pedido por {usuario.Substring(usuario.LastIndexOf("\"c) + 1)} el {AnulacionPendiente.FechaPeticion:dd\/MM})"
        End Get
    End Property

    Private _cancelarAnulacionPendienteCommand As AsyncRelayCommand
    Public ReadOnly Property CancelarAnulacionPendienteCommand As AsyncRelayCommand
        Get
            If _cancelarAnulacionPendienteCommand Is Nothing Then
                _cancelarAnulacionPendienteCommand = New AsyncRelayCommand(AddressOf CancelarAnulacionPendienteAsync, Function() AnulacionPendiente IsNot Nothing)
            End If
            Return _cancelarAnulacionPendienteCommand
        End Get
    End Property

    ''' <summary>Para los tests: la última lectura.</summary>
    Friend Property CargaAnulacionPendiente As Task = Task.CompletedTask

    ''' <summary>
    ''' Lee la petición de la ficha que está en pantalla. Si no se puede saber (API anterior, sin la tabla, sin red) no se pinta nada: es un
    ''' aviso, no un dato de la ficha. Lo que llega cuando ya se está en otro cliente se descarta.
    ''' </summary>
    Friend Async Function CargarAnulacionPendienteAsync() As Task
        Dim clave As String = ClaveCliente(clienteActivo)
        AnulacionPendiente = Nothing
        If clave Is Nothing OrElse servicio Is Nothing Then
            Return
        End If
        Dim leida As AnulacionPendienteCliente = Nothing
        Try
            leida = Await servicio.LeerAnulacionPendiente(clienteActivo.empresa, clienteActivo.cliente, clienteActivo.contacto)
        Catch ex As Exception
            Return
        End Try
        If ClaveCliente(clienteActivo) = clave AndAlso leida IsNot Nothing AndAlso leida.Id > 0 Then
            AnulacionPendiente = leida
        End If
    End Function

    ''' <summary>Si la respuesta de la API es que no se puede anular pero se puede pedir para cuando no deba.</summary>
    Friend Shared Function OfreceAnulacionPendiente(status As Net.HttpStatusCode, cuerpo As String) As Boolean
        If status <> Net.HttpStatusCode.BadRequest OrElse String.IsNullOrWhiteSpace(cuerpo) Then
            Return False
        End If
        Try
            Dim json As JObject = JObject.Parse(cuerpo)
            Return String.Equals(json("Codigo")?.ToString(), CODIGO_NO_ANULABLE, StringComparison.OrdinalIgnoreCase) AndAlso
                String.Equals(json("details")?("puedeAnularCuandoNoDeba")?.ToString(), Boolean.TrueString, StringComparison.OrdinalIgnoreCase)
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' No se ha podido anular: se pregunta si se anula sola cuando no deba. Si dice que sí, se pide y el estado de la pantalla vuelve al
    ''' guardado (la ficha sigue activa); lo demás que hubiera cambiado se queda en pantalla sin guardar, y se dice.
    ''' </summary>
    Private Async Function OfrecerAnulacionPendienteAsync(motivoApi As String) As Task
        Dim numero As String = clienteServidor.cliente?.Trim()
        Dim clave As String = ClaveCliente(clienteActivo)
        If Not dialogService.ShowConfirmationAnswer(TITULO_ANULACION_PENDIENTE,
            $"No se puede anular ahora: {motivoApi?.Trim()}{Environment.NewLine}{Environment.NewLine}¿Quiere que se anule sola cuando deje de tener deuda?") Then
            mensajeError = MensajeFichaComercialNoGuardada(numero, motivoApi)
            Return
        End If

        Dim respuesta As RespuestaAnulacionPendiente
        Try
            respuesta = Await servicio.PedirAnulacionPendiente(clienteServidor.empresa, clienteServidor.cliente, clienteServidor.contacto,
                clienteServidor.motivoCambioEstado, clienteServidor.comentarioCambioEstado)
        Catch ex As Exception
            mensajeError = $"No se ha podido pedir que el cliente {numero} se anule cuando deje de tener deuda: {MotivoExcepcion(ex)}"
            dialogService.ShowError(mensajeError)
            Return
        End Try

        Dim mensaje As String = If(respuesta?.Mensaje, "La ficha se anulará sola cuando deje de tener deuda. Mientras tanto sigue activa.")
        If ClaveCliente(clienteActivo) = clave Then
            clienteActivo.estado = _estadoCargado
            OnPropertyChanged(NameOf(clienteActivo))
            If clienteServidor IsNot Nothing Then
                clienteServidor.estado = _estadoCargado
                clienteServidor.motivoCambioEstado = Nothing
                clienteServidor.comentarioCambioEstado = Nothing
                If GuardadoFichaComercial.Preparar(clienteServidor, _comercialCargado, vendedorPorGrupo, estadoPeluqueria, configuracion.usuario).HayCambios Then
                    mensaje &= " Los demás cambios de la ficha no se han guardado: vuelva a pulsar Guardar."
                End If
            End If
            mensajeError = Nothing
            Await CargarAnulacionPendienteAsync()
        End If
        dialogService.ShowNotification(TITULO_ANULACION_PENDIENTE, mensaje)
    End Function

    Private Async Function CancelarAnulacionPendienteAsync() As Task
        Dim peticion As AnulacionPendienteCliente = AnulacionPendiente
        If peticion Is Nothing OrElse clienteActivo Is Nothing Then
            Return
        End If
        If Not dialogService.ShowConfirmationAnswer(TITULO_ANULACION_PENDIENTE,
            $"El cliente {clienteActivo.cliente?.Trim()} ya no se anulará cuando deje de tener deuda. ¿Quiere cancelarlo?") Then
            Return
        End If
        Try
            Await servicio.CancelarAnulacionPendiente(clienteActivo.empresa, clienteActivo.cliente, peticion.Id)
        Catch ex As Exception
            dialogService.ShowError($"No se ha podido cancelar: {MotivoExcepcion(ex)}")
        End Try
        Await CargarAnulacionPendienteAsync()
    End Function
End Class

''' <summary>GET Clientes/AnulacionesPendientes: una petición viva.</summary>
Public Class AnulacionPendienteCliente
    Public Property Id As Integer
    Public Property Usuario As String
    Public Property FechaPeticion As Date
    ''' <summary>Lo que hoy impide anularla («Debe 50,00 € (1 apunte sin liquidar).»).</summary>
    Public Property QueLoImpide As String
End Class

''' <summary>POST Clientes/{empresa}/{cliente}/AnulacionPendiente.</summary>
Public Class RespuestaAnulacionPendiente
    Public Property Id As Integer
    Public Property YaEstaba As Boolean
    Public Property Mensaje As String
End Class

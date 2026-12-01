Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Services
Imports Nesto.Infrastructure.Contracts

''' <summary>
''' Incidencia 1534 (Carlos 01/12/26): con «Albarán valorado» desmarcado en la ficha, el cliente no quiere que sus empleados vean
''' precios y el PDF del pedido sale sin ellos (y así sigue: aquí no hay ninguna forma de descargarlo con precios). «Enviar valorado
''' al correo de facturación» (menú de documentos del pedido) lo manda CON precios solo a las personas de contacto con cargo de
''' factura electrónica: ensayo, confirmación que dice a quién (y, si la ficha es «sin valorar», el aviso de la API) y envío.
''' </summary>
Partial Public Class DetallePedidoViewModel

    Public Const TITULO_VALORADO_FACTURACION As String = "Enviar valorado al correo de facturación"

    ''' <summary>Friend para los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioValoradoFacturacion As IServicioValoradoFacturacion

    Public Property EnviarValoradoAFacturacionCommand As AsyncRelayCommand

    Private _enviandoValorado As Boolean

    Private Sub InicializarValoradoFacturacion(servicioAutenticacion As IServicioAutenticacion)
        ServicioValoradoFacturacion = New ServicioEnvioCorreoDocumentos(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))
        EnviarValoradoAFacturacionCommand = New AsyncRelayCommand(AddressOf EnviarValoradoAFacturacionAsync,
            Function() CanDescargarPresupuesto() AndAlso Not _enviandoValorado)
    End Sub

    ''' <summary>
    ''' Ensayo; si no se puede, el motivo de la API. Si se puede, la confirmación (a quién y, con la ficha «sin valorar», el aviso),
    ''' «Cancelar» por defecto; con «Enviar», Ensayo = False y Confirmado = True. El resultado o el error, tal cual. Uno cada vez.
    ''' </summary>
    Friend Async Function EnviarValoradoAFacturacionAsync() As Task
        If _enviandoValorado OrElse pedido Is Nothing OrElse pedido.numero <= 0 OrElse ServicioValoradoFacturacion Is Nothing Then
            Return
        End If
        _enviandoValorado = True
        EnviarValoradoAFacturacionCommand?.NotifyCanExecuteChanged()
        Try
            Dim empresa As String = pedido.empresa?.Trim()
            Dim numero As Integer = pedido.numero
            Dim ensayo As ResultadoValoradoFacturacion = Nothing
            Dim fallo As Exception = Nothing
            Try
                ensayo = Await ServicioValoradoFacturacion.EnviarValoradoAFacturacion(empresa, numero, ensayo:=True, confirmado:=False)
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing Then
                dialogService.ShowError(fallo.Message)
                Return
            End If
            If ensayo Is Nothing OrElse Not ensayo.SePuede Then
                dialogService.ShowError(If(String.IsNullOrWhiteSpace(ensayo?.Motivo), "No se puede enviar el pedido valorado al correo de facturación.", ensayo.Motivo))
                Return
            End If
            If Not ConfirmacionConBotones.Preguntar(dialogService, TITULO_VALORADO_FACTURACION, TextoConfirmacionValorado(numero, ensayo),
                                                    "Enviar", "Cancelar", porDefectoNo:=True) Then
                Return
            End If

            Dim enviado As ResultadoValoradoFacturacion = Nothing
            Try
                enviado = Await ServicioValoradoFacturacion.EnviarValoradoAFacturacion(empresa, numero, ensayo:=False, confirmado:=True)
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing Then
                dialogService.ShowError(fallo.Message)
                Return
            End If
            dialogService.ShowNotification(TITULO_VALORADO_FACTURACION,
                If(String.IsNullOrWhiteSpace(enviado?.Mensaje), $"Pedido {numero} enviado con precios a {String.Join(", ", If(enviado?.Destinatarios, ensayo.Destinatarios))}.", enviado.Mensaje))
        Finally
            _enviandoValorado = False
            EnviarValoradoAFacturacionCommand?.NotifyCanExecuteChanged()
        End Try
    End Function

    ''' <summary>A quién se manda y, si la ficha es «sin valorar» (NecesitaConfirmacion), el aviso de la API bien a la vista.</summary>
    Friend Shared Function TextoConfirmacionValorado(numero As Integer, ensayo As ResultadoValoradoFacturacion) As String
        Dim destinatarios As List(Of String) = If(ensayo?.Destinatarios, New List(Of String)).Where(Function(d) Not String.IsNullOrWhiteSpace(d)).ToList()
        Dim quien As String = If(String.IsNullOrWhiteSpace(ensayo?.NombreContacto), String.Empty, $" ({ensayo.NombreContacto.Trim()})")
        Dim texto As String = $"Se enviará el pedido {numero} CON PRECIOS al correo de facturación{quien}:{vbCrLf}{String.Join(vbCrLf, destinatarios.Select(Function(d) "  • " & d.Trim()))}"
        If ensayo IsNot Nothing AndAlso ensayo.NecesitaConfirmacion Then
            texto &= vbCrLf & vbCrLf & "ATENCIÓN: " & If(String.IsNullOrWhiteSpace(ensayo.Aviso),
                "la ficha del cliente dice que los albaranes van sin valorar.", ensayo.Aviso.Trim())
        End If
        Return texto & vbCrLf & vbCrLf & "¿Desea enviarlo?"
    End Function
End Class

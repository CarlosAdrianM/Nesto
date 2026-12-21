Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Services
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models

''' <summary>
''' Carlos 21/12/26: «Pasar al extracto» un prepago sin facturar del pedido (pestaña Pago). La API contabiliza el cobro a cuenta del
''' cliente, reservado a este pedido («S/Pago pedido N»), y quita el prepago del pedido, todo o nada. Botón visible solo si la API dice
''' PuedePasarAlExtracto (sin factura, importe distinto de 0 y Administración, Dirección o Informática). Ensayo, confirmación con lo que
''' va a pasar («Cancelar» por defecto), real y recarga del pedido. Los errores de la API, tal cual.
''' </summary>
Partial Public Class DetallePedidoViewModel

    Public Const TITULO_PREPAGO_AL_EXTRACTO As String = "Pasar el prepago al extracto"
    Public Const MENSAJE_GUARDE_ANTES As String = "El pedido tiene cambios sin guardar. Guárdelo antes de pasar el prepago al extracto."

    ''' <summary>Friend para los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioPrepagoAlExtracto As IServicioPrepagoAlExtracto

    ''' <summary>Friend para los tests: lo que se hace tras pasarlo (en producción, recargar el pedido).</summary>
    Friend Property RecargarTrasPrepagoAlExtracto As Func(Of Task)

    ''' <summary>De Object: la fila de «nuevo» de la rejilla pasa NewItemPlaceholder (con (Of PrepagoDTO) el CanExecute lanzaría).</summary>
    Public Property PasarPrepagoAlExtractoCommand As AsyncRelayCommand(Of Object)

    Private _pasandoPrepagoAlExtracto As Boolean

    Private Sub InicializarPrepagoAlExtracto(servicioAutenticacion As IServicioAutenticacion)
        ServicioPrepagoAlExtracto = New ServicioPrepagoAlExtracto(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))
        RecargarTrasPrepagoAlExtracto = Function() RecargarPedidoAsync()
        PasarPrepagoAlExtractoCommand = New AsyncRelayCommand(Of Object)(Function(p) PasarPrepagoAlExtractoAsync(TryCast(p, PrepagoDTO)),
            Function(p) PuedePasarPrepago(p) AndAlso Not _pasandoPrepagoAlExtracto)
    End Sub

    Private Shared Function PuedePasarPrepago(parametro As Object) As Boolean
        Dim prepago As PrepagoDTO = TryCast(parametro, PrepagoDTO)
        Return prepago IsNot Nothing AndAlso prepago.PuedePasarAlExtracto
    End Function

    Friend Async Function PasarPrepagoAlExtractoAsync(prepago As PrepagoDTO) As Task
        If _pasandoPrepagoAlExtracto OrElse prepago Is Nothing OrElse Not prepago.PuedePasarAlExtracto OrElse Not prepago.Id.HasValue OrElse
                ServicioPrepagoAlExtracto Is Nothing Then
            Return
        End If
        If TieneCambiosSinGuardar Then
            dialogService.ShowError(MENSAJE_GUARDE_ANTES)
            Return
        End If
        _pasandoPrepagoAlExtracto = True
        PasarPrepagoAlExtractoCommand?.NotifyCanExecuteChanged()
        Try
            Dim fallo As Exception = Nothing
            Dim ensayo As ResultadoPrepagoAlExtracto = Nothing
            Try
                ensayo = Await ServicioPrepagoAlExtracto.PasarAlExtracto(prepago.Id.Value, ensayo:=True)
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing Then
                dialogService.ShowError(fallo.Message)
                Return
            End If
            If Not ConfirmacionConBotones.Preguntar(dialogService, TITULO_PREPAGO_AL_EXTRACTO, TextoConfirmacionPrepagoAlExtracto(ensayo),
                                                    "Pasar al extracto", "Cancelar", porDefectoNo:=True) Then
                Return
            End If

            Dim hecho As ResultadoPrepagoAlExtracto = Nothing
            Try
                hecho = Await ServicioPrepagoAlExtracto.PasarAlExtracto(prepago.Id.Value, ensayo:=False)
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing Then
                dialogService.ShowError(fallo.Message)
                Return
            End If
            dialogService.ShowNotification(TITULO_PREPAGO_AL_EXTRACTO,
                If(String.IsNullOrWhiteSpace(hecho?.Mensaje), "Prepago pasado al extracto del cliente.", hecho.Mensaje))
            If RecargarTrasPrepagoAlExtracto IsNot Nothing Then
                Await RecargarTrasPrepagoAlExtracto.Invoke()
            End If
        Finally
            _pasandoPrepagoAlExtracto = False
            PasarPrepagoAlExtractoCommand?.NotifyCanExecuteChanged()
        End Try
    End Function

    ''' <summary>La frase de la API y, debajo, sus avisos (fecha de cobro que falta, diario ocupado…).</summary>
    Friend Shared Function TextoConfirmacionPrepagoAlExtracto(ensayo As ResultadoPrepagoAlExtracto) As String
        Dim texto As String = If(String.IsNullOrWhiteSpace(ensayo?.Mensaje),
            $"Se contabilizará el cobro de {If(ensayo?.Importe, 0D):N2} € en el extracto del cliente y se quitará el prepago del pedido. El cobro queda reservado a este pedido.",
            ensayo.Mensaje.Trim())
        Dim avisos As List(Of String) = If(ensayo?.Avisos, New List(Of String)).Where(Function(a) Not String.IsNullOrWhiteSpace(a)).ToList()
        If avisos.Any() Then
            texto &= vbCrLf & vbCrLf & String.Join(vbCrLf, avisos.Select(Function(a) "ATENCIÓN: " & a.Trim()))
        End If
        Return texto & vbCrLf & vbCrLf & "¿Desea pasarlo al extracto?"
    End Function
End Class

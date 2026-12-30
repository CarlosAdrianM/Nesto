Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared

''' <summary>
''' «Sale hoy (urgente)» (Carlos 30/12/26): el pedido entra en la siguiente tanda del picking de hoy, aunque se haya metido después de las 11. Solo
''' Almacén, Dirección e Informática («si pueden los demás, todo será urgente»). El botón solo se ve si la API dice que se puede marcar (con el
''' picking por tandas apagado, a nadie).
''' </summary>
Partial Public Class DetallePedidoViewModel

    Public Const TITULO_SALE_HOY As String = "Sale hoy (urgente)"
    Public Const MENSAJE_GUARDE_ANTES_SALE_HOY As String = "El pedido tiene cambios sin guardar. Guárdelo antes de marcarlo para que salga hoy."

    Public Property SaleHoyCommand As AsyncRelayCommand

    ''' <summary>Friend para los tests: lo que se hace tras marcarlo (en producción, recargar el pedido: puede cambiar la fecha de entrega).</summary>
    Friend Property RecargarTrasSaleHoy As Func(Of Task)

    Private _puedeMarcarSaleHoy As Boolean
    Private _marcandoSaleHoy As Boolean

    Public ReadOnly Property MostrarSaleHoy As Boolean
        Get
            Return _puedeMarcarSaleHoy AndAlso pedido IsNot Nothing AndAlso pedido.numero > 0
        End Get
    End Property

    Private Sub InicializarSaleHoy()
        RecargarTrasSaleHoy = Function() RecargarPedidoAsync()
        SaleHoyCommand = New AsyncRelayCommand(AddressOf SaleHoyAsync, Function() MostrarSaleHoy AndAlso Not _marcandoSaleHoy)
    End Sub

    Private Sub NotificarSaleHoy()
        OnPropertyChanged(NameOf(MostrarSaleHoy))
        SaleHoyCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>Al abrir un pedido. Primero lo local, para no llamar a la API por quien no puede. Nunca lanza.</summary>
    Friend Async Function CargarPuedeMarcarSaleHoyAsync() As Task
        Dim puede As Boolean = False
        Try
            If configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) OrElse configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) OrElse
                    configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA) Then
                puede = Await servicio.PuedeMarcarSaleHoy()
            End If
        Catch
            puede = False
        End Try
        _puedeMarcarSaleHoy = puede
        NotificarSaleHoy()
    End Function

    Friend Async Function SaleHoyAsync() As Task
        If Not MostrarSaleHoy OrElse _marcandoSaleHoy Then
            Return
        End If
        If TieneCambiosSinGuardar Then
            dialogService.ShowError(MENSAJE_GUARDE_ANTES_SALE_HOY)
            Return
        End If
        Dim empresa As String = pedido.empresa
        Dim numero As Integer = pedido.numero
        Dim aviso As String = Nothing
        _marcandoSaleHoy = True ' mientras se lee el aviso, que no se pueda pulsar otra vez
        SaleHoyCommand?.NotifyCanExecuteChanged()
        Try
            aviso = Await servicio.LeerAvisoSaleHoy(empresa, numero)
        Catch ex As Exception
            aviso = Nothing ' solo informa: sin él se puede marcar igual
        Finally
            _marcandoSaleHoy = False
            SaleHoyCommand?.NotifyCanExecuteChanged()
        End Try
        If Not dialogService.ShowConfirmationAnswer(TITULO_SALE_HOY, $"¿Quiere que el pedido {numero} salga hoy?" & vbCrLf & vbCrLf &
                "Irá en la siguiente tanda del picking. Si tenía fecha de entrega posterior, se le pondrá la de hoy." &
                If(String.IsNullOrWhiteSpace(aviso), String.Empty, vbCrLf & vbCrLf & aviso.Trim())) Then
            Return
        End If
        _marcandoSaleHoy = True
        SaleHoyCommand?.NotifyCanExecuteChanged()
        Try
            Dim texto As String = Await servicio.MarcarSaleHoy(empresa, numero)
            dialogService.ShowNotification(TITULO_SALE_HOY, texto)
            If RecargarTrasSaleHoy IsNot Nothing AndAlso pedido IsNot Nothing AndAlso pedido.numero = numero Then
                Await RecargarTrasSaleHoy.Invoke()
            End If
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
        Finally
            _marcandoSaleHoy = False
            SaleHoyCommand?.NotifyCanExecuteChanged()
        End Try
    End Function
End Class

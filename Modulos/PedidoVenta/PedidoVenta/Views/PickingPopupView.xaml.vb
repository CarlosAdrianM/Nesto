Public Class PickingPopupView
    Private Sub txtNumeroPedido_GotFocus(sender As Object, e As RoutedEventArgs) Handles txtNumeroPedido.GotFocus
        txtNumeroPedido.SelectAll()
    End Sub

    Private Sub txtCliente_GotFocus(sender As Object, e As RoutedEventArgs) Handles txtCliente.GotFocus
        txtCliente.SelectAll()
    End Sub

    Private Sub txtNumeroPedido_PreviewMouseUp(sender As Object, e As MouseButtonEventArgs) Handles txtNumeroPedido.PreviewMouseUp
        txtNumeroPedido.SelectAll()
        TryCast(DataContext, PickingPopupViewModel)?.ElegirPedido()
    End Sub

    Private Sub txtCliente_PreviewMouseUp(sender As Object, e As MouseButtonEventArgs) Handles txtCliente.PreviewMouseUp
        txtCliente.SelectAll()
        TryCast(DataContext, PickingPopupViewModel)?.ElegirCliente()
    End Sub

    ' 30/12/26: al escribir o pegar (no al cargar la ventana) se elige lo que se está escribiendo
    Private Sub txtNumeroPedido_TextChanged(sender As Object, e As TextChangedEventArgs) Handles txtNumeroPedido.TextChanged
        If txtNumeroPedido.IsKeyboardFocused Then
            TryCast(DataContext, PickingPopupViewModel)?.ElegirPedido()
        End If
    End Sub

    Private Sub txtCliente_TextChanged(sender As Object, e As TextChangedEventArgs) Handles txtCliente.TextChanged
        If txtCliente.IsKeyboardFocused Then
            TryCast(DataContext, PickingPopupViewModel)?.ElegirCliente()
        End If
    End Sub

    Private Sub PickingPopupView_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        Keyboard.Focus(txtNumeroPedido)
    End Sub

    Private Sub txtNumeroPicking_GotFocus(sender As Object, e As RoutedEventArgs) Handles txtNumeroPicking.GotFocus
        txtCliente.SelectAll()
    End Sub

    Private Sub txtNumeroPicking_PreviewMouseUp(sender As Object, e As MouseButtonEventArgs) Handles txtNumeroPicking.PreviewMouseUp
        txtCliente.SelectAll()
    End Sub
End Class

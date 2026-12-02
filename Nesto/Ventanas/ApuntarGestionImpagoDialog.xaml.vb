' NestoAPI#896 (02/12/26): apuntar la gestión hecha con un recibo (ver Nesto.ViewModels.ApuntarGestionImpagoDialogViewModel).
Partial Public Class ApuntarGestionImpagoDialog

    Public Sub New()
        InitializeComponent()
        ' El canal enfocado al abrir: flechas para cambiarlo, Tab al resultado y a la nota, Intro para aceptar.
        AddHandler Loaded, Sub() ComboCanal?.Focus()
    End Sub

End Class

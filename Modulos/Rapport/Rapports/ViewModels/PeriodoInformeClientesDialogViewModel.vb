Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts

''' <summary>Sugerencia 1795: el periodo del informe completo de clientes. Devuelve los dos días (incluidos) al aceptar.</summary>
Public Class PeriodoInformeClientesDialogViewModel
    Inherits DialogoNestoBase

    Public Const DESDE As String = "desde"
    Public Const HASTA As String = "hasta"

    Public Sub New()
        Title = "Informe completo de clientes"
        PedirCommand = New RelayCommand(AddressOf OnPedir, Function() MensajeError Is Nothing)
        CancelarCommand = New RelayCommand(Sub() RaiseRequestClose(ResultadoBoton.Cancel))
        PonerPeriodo(Date.Today)
    End Sub

    ''' <summary>Por defecto, del 1 de enero del año en curso a hoy.</summary>
    Public Sub PonerPeriodo(hoy As Date)
        _hoy = hoy.Date
        FechaDesde = New Date(hoy.Year, 1, 1)
        FechaHasta = hoy.Date
    End Sub

    Private _hoy As Date

    Private _fechaDesde As Date?
    Public Property FechaDesde As Date?
        Get
            Return _fechaDesde
        End Get
        Set(value As Date?)
            If SetProperty(_fechaDesde, value) Then
                AlCambiar()
            End If
        End Set
    End Property

    Private _fechaHasta As Date?
    Public Property FechaHasta As Date?
        Get
            Return _fechaHasta
        End Get
        Set(value As Date?)
            If SetProperty(_fechaHasta, value) Then
                AlCambiar()
            End If
        End Set
    End Property

    ''' <summary>Por qué no se puede pedir con esas fechas; Nothing si se puede. El tope del periodo lo pone la API.</summary>
    Public ReadOnly Property MensajeError As String
        Get
            If Not FechaDesde.HasValue OrElse Not FechaHasta.HasValue Then
                Return "Indique las dos fechas."
            End If
            If FechaDesde.Value.Date > FechaHasta.Value.Date Then
                Return "La fecha inicial no puede ser posterior a la final."
            End If
            If FechaDesde.Value.Date > _hoy Then
                Return "La fecha inicial todavía no ha llegado."
            End If
            Return Nothing
        End Get
    End Property

    Public ReadOnly Property PedirCommand As RelayCommand
    Public ReadOnly Property CancelarCommand As RelayCommand

    Private Sub AlCambiar()
        OnPropertyChanged(NameOf(MensajeError))
        PedirCommand.NotifyCanExecuteChanged()
    End Sub

    Private Sub OnPedir()
        RaiseRequestClose(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
            {DESDE, FechaDesde.Value.Date},
            {HASTA, FechaHasta.Value.Date}
        }))
    End Sub
End Class

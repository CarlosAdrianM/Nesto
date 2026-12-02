Imports System.Globalization
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models

''' <summary>
''' NestoAPI#896 (Carlos, 02/12/26): apuntar la gestión hecha con un recibo candidato a remesa (y, si se quiere, con todos
''' los del mismo cliente): canal, resultado y nota. Los canales y resultados son los que manda la API (OpcionesGestion);
''' aquí no se copia ningún texto ni código. «Aceptar» devuelve OK con <see cref="PARAMETRO_CANAL"/>,
''' <see cref="PARAMETRO_RESULTADO"/>, <see cref="PARAMETRO_NOTA"/> y <see cref="PARAMETRO_TODOS"/>; «Cancelar» (o cerrar),
''' Cancel. El POST lo hace quien lo abre (RemesasViewModel).
''' </summary>
Public Class ApuntarGestionImpagoDialogViewModel
    Inherits DialogoNestoBase

    Public Const NOMBRE As String = "ApuntarGestionImpagoDialog"
    ' Ida
    Public Const PARAMETRO_OPCIONES As String = "opciones"
    Public Const PARAMETRO_CANDIDATO As String = "candidato"
    Public Const PARAMETRO_RECIBOS_CLIENTE As String = "recibosCliente"
    ' Vuelta
    Public Const PARAMETRO_CANAL As String = "canal"
    Public Const PARAMETRO_RESULTADO As String = "resultado"
    Public Const PARAMETRO_NOTA As String = "nota"
    Public Const PARAMETRO_TODOS As String = "todos"

    Private Shared ReadOnly Cultura As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Private _opciones As OpcionesGestionImpagoModel
    Private _candidato As EfectoCandidatoModel
    Private _recibosCliente As New List(Of EfectoCandidatoModel)

    Public Sub New()
        Title = "Apuntar gestión"
    End Sub

    Private _cabecera As String
    ''' <summary>«Cliente 1001 · Peluquería Ana»</summary>
    Public Property Cabecera As String
        Get
            Return _cabecera
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_cabecera, value)
        End Set
    End Property

    Private _canales As New List(Of OpcionCanalGestionImpagoModel)
    Public Property Canales As List(Of OpcionCanalGestionImpagoModel)
        Get
            Return _canales
        End Get
        Private Set(value As List(Of OpcionCanalGestionImpagoModel))
            Dim unused = SetProperty(_canales, value)
        End Set
    End Property

    Private _canalSeleccionado As String
    ''' <summary>El código del canal elegido.</summary>
    Public Property CanalSeleccionado As String
        Get
            Return _canalSeleccionado
        End Get
        Set(value As String)
            If SetProperty(_canalSeleccionado, value) Then
                RecalcularResultados()
            End If
        End Set
    End Property

    Private _resultados As New List(Of OpcionResultadoGestionImpagoModel)
    ''' <summary>Solo los resultados que admite el canal elegido.</summary>
    Public Property Resultados As List(Of OpcionResultadoGestionImpagoModel)
        Get
            Return _resultados
        End Get
        Private Set(value As List(Of OpcionResultadoGestionImpagoModel))
            Dim unused = SetProperty(_resultados, value)
        End Set
    End Property

    Private _resultadoSeleccionado As String
    ''' <summary>El código del resultado elegido (Nothing hasta que se elige).</summary>
    Public Property ResultadoSeleccionado As String
        Get
            Return _resultadoSeleccionado
        End Get
        Set(value As String)
            If SetProperty(_resultadoSeleccionado, value) Then
                OnPropertyChanged(NameOf(NotaObligatoria))
                OnPropertyChanged(NameOf(TextoEtiquetaNota))
                RecalcularAviso()
            End If
        End Set
    End Property

    Private _nota As String
    Public Property Nota As String
        Get
            Return _nota
        End Get
        Set(value As String)
            If SetProperty(_nota, value) Then
                RecalcularAviso()
            End If
        End Set
    End Property

    Public ReadOnly Property LongitudNota As Integer
        Get
            Return RiesgoImpagosRemesa.LONGITUD_NOTA
        End Get
    End Property

    Private ReadOnly Property Resultado As OpcionResultadoGestionImpagoModel
        Get
            Return Resultados.FirstOrDefault(Function(r) String.Equals(r.Codigo, ResultadoSeleccionado, StringComparison.OrdinalIgnoreCase))
        End Get
    End Property

    Public ReadOnly Property NotaObligatoria As Boolean
        Get
            Return If(Resultado?.NotaObligatoria, False)
        End Get
    End Property

    Public ReadOnly Property TextoEtiquetaNota As String
        Get
            Return If(NotaObligatoria,
                      $"Nota (obligatoria con este resultado, {LongitudNota} caracteres):",
                      $"Nota (opcional, {LongitudNota} caracteres):")
        End Get
    End Property

    ''' <summary>True si el cliente tiene más de un recibo candidato: se ofrece apuntarlo en todos.</summary>
    Public ReadOnly Property MostrarTodos As Boolean
        Get
            Return _recibosCliente.Count > 1
        End Get
    End Property

    Public ReadOnly Property TextoTodos As String
        Get
            Return $"Apuntar en todos los recibos de este cliente ({_recibosCliente.Count})"
        End Get
    End Property

    Private _todosLosRecibos As Boolean = True
    Public Property TodosLosRecibos As Boolean
        Get
            Return _todosLosRecibos
        End Get
        Set(value As Boolean)
            If SetProperty(_todosLosRecibos, value) Then
                OnPropertyChanged(NameOf(Recibos))
            End If
        End Set
    End Property

    ''' <summary>Los recibos en los que se va a apuntar (todos los del cliente o solo el de la fila), una línea cada uno.</summary>
    Public ReadOnly Property Recibos As List(Of String)
        Get
            Return RecibosAfectados().Select(AddressOf LineaRecibo).ToList()
        End Get
    End Property

    Public Function RecibosAfectados() As List(Of EfectoCandidatoModel)
        If _candidato Is Nothing Then
            Return New List(Of EfectoCandidatoModel)()
        End If
        Return If(TodosLosRecibos AndAlso MostrarTodos, _recibosCliente.ToList(), New List(Of EfectoCandidatoModel) From {_candidato})
    End Function

    Private Shared Function LineaRecibo(c As EfectoCandidatoModel) As String
        Dim partes As New List(Of String) From {$"{c.Documento?.Trim()} / {c.Efecto?.Trim()}", c.ImportePendiente.ToString("C", Cultura)}
        If c.Vencimiento.HasValue Then
            partes.Add("vence el " & c.Vencimiento.Value.ToString("dd/MM/yy", Cultura))
        End If
        If Not String.IsNullOrWhiteSpace(c.RiesgoTexto) Then
            partes.Add(c.RiesgoTexto)
        End If
        If Not String.IsNullOrWhiteSpace(c.TextoAccion) Then
            partes.Add(c.TextoAccion.Trim())
        End If
        If c.GrupoControl Then
            partes.Add("Control")
        End If
        Return String.Join(" · ", partes)
    End Function

    Private _aviso As String
    ''' <summary>Por qué no se puede aceptar todavía; Nothing si se puede.</summary>
    Public Property Aviso As String
        Get
            Return _aviso
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_aviso, value)
        End Set
    End Property

    Public ReadOnly Property PuedeAceptar As Boolean
        Get
            Return _candidato IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(CanalSeleccionado) AndAlso
                Resultado IsNot Nothing AndAlso RiesgoImpagosRemesa.NotaValida(Resultado, Nota, LongitudNota)
        End Get
    End Property

    Private Sub RecalcularResultados()
        Dim anterior = ResultadoSeleccionado
        Resultados = RiesgoImpagosRemesa.ResultadosDelCanal(_opciones, CanalSeleccionado)
        ' Si el resultado elegido no vale con el canal nuevo, se quita (hay que volver a elegirlo).
        If anterior IsNot Nothing AndAlso Not Resultados.Any(Function(r) String.Equals(r.Codigo, anterior, StringComparison.OrdinalIgnoreCase)) Then
            ResultadoSeleccionado = Nothing
        End If
        OnPropertyChanged(NameOf(NotaObligatoria))
        OnPropertyChanged(NameOf(TextoEtiquetaNota))
        RecalcularAviso()
    End Sub

    Private Sub RecalcularAviso()
        If String.IsNullOrWhiteSpace(CanalSeleccionado) Then
            Aviso = "Elija el canal."
        ElseIf Resultado Is Nothing Then
            Aviso = If(Resultados.Any(), "Elija el resultado.", "Este canal no tiene resultados para elegir.")
        ElseIf Not RiesgoImpagosRemesa.NotaValida(Resultado, Nota, LongitudNota) Then
            Aviso = If(If(Nota, String.Empty).Trim().Length > LongitudNota,
                       $"La nota no puede pasar de {LongitudNota} caracteres.",
                       "Con este resultado hace falta escribir una nota.")
        Else
            Aviso = Nothing
        End If
        OnPropertyChanged(NameOf(PuedeAceptar))
        AceptarCommand.NotifyCanExecuteChanged()
    End Sub

    Private _aceptarCommand As RelayCommand
    Public ReadOnly Property AceptarCommand As RelayCommand
        Get
            If _aceptarCommand Is Nothing Then
                _aceptarCommand = New RelayCommand(
                    Sub()
                        If Not PuedeAceptar Then
                            Return
                        End If
                        RaiseRequestClose(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                            {PARAMETRO_CANAL, CanalSeleccionado},
                            {PARAMETRO_RESULTADO, ResultadoSeleccionado},
                            {PARAMETRO_NOTA, If(String.IsNullOrWhiteSpace(Nota), Nothing, Nota.Trim())},
                            {PARAMETRO_TODOS, TodosLosRecibos AndAlso MostrarTodos}
                        }))
                    End Sub,
                    Function() PuedeAceptar)
            End If
            Return _aceptarCommand
        End Get
    End Property

    Private _cancelarCommand As RelayCommand
    Public ReadOnly Property CancelarCommand As RelayCommand
        Get
            If _cancelarCommand Is Nothing Then
                _cancelarCommand = New RelayCommand(Sub() RaiseRequestClose(ResultadoBoton.Cancel))
            End If
            Return _cancelarCommand
        End Get
    End Property

    Public Overrides Sub OnDialogOpened(parameters As ParametrosDialogo)
        If parameters Is Nothing Then
            Return
        End If
        Dim opcionesLeidas As OpcionesGestionImpagoModel = Nothing
        Dim candidatoLeido As EfectoCandidatoModel = Nothing
        Dim recibosLeidos As List(Of EfectoCandidatoModel) = Nothing
        Dim unused1 = parameters.TryGetValue(PARAMETRO_OPCIONES, opcionesLeidas)
        Dim unused2 = parameters.TryGetValue(PARAMETRO_CANDIDATO, candidatoLeido)
        Dim unused3 = parameters.TryGetValue(PARAMETRO_RECIBOS_CLIENTE, recibosLeidos)
        Cargar(opcionesLeidas, candidatoLeido, recibosLeidos)
    End Sub

    ''' <summary>Rellena el diálogo (lo llama <see cref="OnDialogOpened"/>; los tests, directamente).</summary>
    Public Sub Cargar(opciones As OpcionesGestionImpagoModel, candidato As EfectoCandidatoModel, recibosCliente As IEnumerable(Of EfectoCandidatoModel))
        _opciones = opciones
        _candidato = candidato
        _recibosCliente = If(recibosCliente, Enumerable.Empty(Of EfectoCandidatoModel)()).Where(Function(c) c IsNot Nothing).Distinct().ToList()
        If candidato IsNot Nothing AndAlso Not _recibosCliente.Contains(candidato) Then
            _recibosCliente.Insert(0, candidato)
        End If
        Dim nombreCliente = candidato?.NombreCliente?.Trim()
        Cabecera = If(String.IsNullOrEmpty(nombreCliente), $"Cliente {candidato?.Cliente?.Trim()}", $"Cliente {candidato?.Cliente?.Trim()} · {nombreCliente}")
        Canales = RiesgoImpagosRemesa.CanalesValidos(opciones)
        OnPropertyChanged(NameOf(MostrarTodos))
        OnPropertyChanged(NameOf(TextoTodos))
        OnPropertyChanged(NameOf(Recibos))
        _canalSeleccionado = Nothing
        CanalSeleccionado = RiesgoImpagosRemesa.CanalPorDefecto(opciones, candidato?.Accion)
        RecalcularResultados()
    End Sub
End Class

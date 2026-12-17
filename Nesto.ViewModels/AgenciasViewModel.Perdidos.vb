Imports System.Collections.ObjectModel
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Services
Imports Nesto.Models.Nesto.Models

' Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26). La agencia pierde un envío: al cliente se le vuelve a mandar en una nota
' de entrega sin facturar (su factura no se toca: no verá abonos ni cargos) o, si ya no lo quiere, se le abona; el coste va a GASTO, a la
' cuenta de la agencia, y no se le reclama (no pagan nunca). El coste solo se pinta si la API dice VeCoste (Dirección e Informática).
' Aquí: el botón «Perdido por la agencia…» de Incidentados y Retrasados y la pestaña «Perdidos», que es un registro. El paso con los diálogos es ControlesUsuario.Services.GestorEnviosPerdidos; las llamadas, IAgenciaService.EnviosPerdidos.
Partial Public Class AgenciasViewModel

    Public Const TITULO_PERDIDOS As String = "Perdidos"

    Private _registrarPerdidoCommand As RelayCommand
    ''' <summary>«Perdido por la agencia…» del envío seleccionado en Incidentados o Retrasados.</summary>
    Public ReadOnly Property RegistrarPerdidoCommand As RelayCommand
        Get
            If _registrarPerdidoCommand Is Nothing Then
                _registrarPerdidoCommand = New RelayCommand(AddressOf OnRegistrarPerdido, AddressOf CanRegistrarPerdido)
            End If
            Return _registrarPerdidoCommand
        End Get
    End Property

    ''' <summary>Las listas cambian el envío seleccionado: el botón se reevalúa (lo llama el setter de envioActual).</summary>
    Private Sub NotificarEnvioPerdido()
        _registrarPerdidoCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Function CanRegistrarPerdido() As Boolean
        Return envioActual IsNot Nothing AndAlso envioActual.Numero > 0 AndAlso
            (PestannaNombre = Pestannas.INCIDENTADOS OrElse PestannaNombre = Pestannas.RETRASADOS)
    End Function

    Private Async Sub OnRegistrarPerdido()
        Await RegistrarPerdidoEnvioSeleccionado()
    End Sub

    Private Function GestorPerdidos() As GestorEnviosPerdidos
        Return New GestorEnviosPerdidos(_servicio.EnviosPerdidos, _dialogService,
                                        Sub(ex) RegistrarErrorPerdidos(ex),
                                        Sub(ocupado) EstaOcupado = ocupado)
    End Function

    Private Shared Sub RegistrarErrorPerdidos(ex As Exception)
        Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.Perdidos")
    End Sub

    ''' <summary>
    ''' «Perdido por la agencia…»: GET …/Perdido, el diálogo, ensayo, confirmación de los avisos y el de verdad; luego el mensaje con la nota
    ''' de reposición y la lista de la pestaña al día (el envío deja de salir en Incidentados y Retrasados). Friend para los tests.
    ''' </summary>
    Friend Async Function RegistrarPerdidoEnvioSeleccionado() As Task(Of Boolean)
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse envio.Numero <= 0 Then
            Return False
        End If
        Dim registrado As Boolean = Await GestorPerdidos().RegistrarPerdido(envio.Numero)
        If registrado Then
            Await RefrescarEnvioTrasGestion(envio)
        End If
        Return registrado
    End Function

#Region "Pestaña Perdidos"
    Private _listaPerdidos As ObservableCollection(Of EnvioPerdidoModel) = New ObservableCollection(Of EnvioPerdidoModel)
    Public Property listaPerdidos As ObservableCollection(Of EnvioPerdidoModel)
        Get
            Return _listaPerdidos
        End Get
        Set(value As ObservableCollection(Of EnvioPerdidoModel))
            If SetProperty(_listaPerdidos, value) Then
                _exportarPerdidosExcelCommand?.NotifyCanExecuteChanged()
                OnPropertyChanged(NameOf(HayCostePerdidos))
            End If
        End Set
    End Property

    Private _perdidoSeleccionado As EnvioPerdidoModel
    Public Property PerdidoSeleccionado As EnvioPerdidoModel
        Get
            Return _perdidoSeleccionado
        End Get
        Set(value As EnvioPerdidoModel)
            If SetProperty(_perdidoSeleccionado, value) Then
                NotificarComandosPerdidos()
            End If
        End Set
    End Property

    ''' <summary>La columna «Coste» (rejilla y Excel) solo si la API deja verlo y algún envío lo trae.</summary>
    Public ReadOnly Property HayCostePerdidos As Boolean
        Get
            Return HayCoste(listaPerdidos)
        End Get
    End Property

    Public Shared Function HayCoste(lista As IEnumerable(Of EnvioPerdidoModel)) As Boolean
        Return lista IsNot Nothing AndAlso lista.Any(Function(p) p IsNot Nothing AndAlso p.CosteVisible.HasValue)
    End Function

    Private _verPerdidosCerrados As Boolean
    ''' <summary>«Ver también los ya entregados»: sin marcar, solo los que tienen la reposición sin entregar (?soloAbiertos=true).</summary>
    Public Property VerPerdidosCerrados As Boolean
        Get
            Return _verPerdidosCerrados
        End Get
        Set(value As Boolean)
            If SetProperty(_verPerdidosCerrados, value) Then
                Dim unused = CargarPerdidos()
            End If
        End Set
    End Property

    Private _mensajePerdidos As String
    ''' <summary>Lo que se dice en la pestaña si no se puede usar (servidor sin actualizar, sin el script) o no hay ninguno.</summary>
    Public Property MensajePerdidos As String
        Get
            Return _mensajePerdidos
        End Get
        Private Set(value As String)
            If SetProperty(_mensajePerdidos, value) Then
                OnPropertyChanged(NameOf(HayMensajePerdidos))
            End If
        End Set
    End Property

    Public ReadOnly Property HayMensajePerdidos As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(MensajePerdidos)
        End Get
    End Property

    Private _cargarPerdidosCommand As RelayCommand
    Public ReadOnly Property CargarPerdidosCommand As RelayCommand
        Get
            If _cargarPerdidosCommand Is Nothing Then
                _cargarPerdidosCommand = New RelayCommand(Async Sub() Await CargarPerdidos())
            End If
            Return _cargarPerdidosCommand
        End Get
    End Property

    Private _aparecidoPerdidoCommand As RelayCommand
    Public ReadOnly Property AparecidoPerdidoCommand As RelayCommand
        Get
            If _aparecidoPerdidoCommand Is Nothing Then
                _aparecidoPerdidoCommand = New RelayCommand(Async Sub() Await PasoPerdido(Function(g, p) g.Aparecido(p)),
                    Function() PerdidoSeleccionado IsNot Nothing AndAlso PerdidoSeleccionado.PuedeAparecer)
            End If
            Return _aparecidoPerdidoCommand
        End Get
    End Property

    Private _exportarPerdidosExcelCommand As RelayCommand
    Public ReadOnly Property ExportarPerdidosExcelCommand As RelayCommand
        Get
            If _exportarPerdidosExcelCommand Is Nothing Then
                _exportarPerdidosExcelCommand = New RelayCommand(Sub() ExportarPerdidosExcel(Date.Today),
                    Function() listaPerdidos IsNot Nothing AndAlso listaPerdidos.Count > 0)
            End If
            Return _exportarPerdidosExcelCommand
        End Get
    End Property

    Private Sub NotificarComandosPerdidos()
        _aparecidoPerdidoCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>
    ''' GET api/EnviosAgencias/Perdidos (solo los abiertos salvo «Ver también los cerrados»), dejando seleccionado el que lo estaba (o
    ''' <paramref name="numeroASeleccionar"/>). Sin el endpoint (servidor sin actualizar) o sin el script, la pestaña lo dice y el resto
    ''' de la ventana sigue igual. Friend para los tests.
    ''' </summary>
    Friend Async Function CargarPerdidos(Optional numeroASeleccionar As Integer? = Nothing) As Task
        Dim numero As Integer? = If(numeroASeleccionar, PerdidoSeleccionado?.Envio)
        Dim excepcion As Exception = Nothing
        Dim lista As List(Of EnvioPerdidoModel) = Nothing
        Try
            lista = Await _servicio.EnviosPerdidos.Cargar(Not VerPerdidosCerrados)
        Catch ex As Exception
            excepcion = ex
        End Try
        If excepcion IsNot Nothing Then
            listaPerdidos = New ObservableCollection(Of EnvioPerdidoModel)
            PerdidoSeleccionado = Nothing
            If GestorEnviosPerdidos.EsServidorSinPerdidos(excepcion) Then
                MensajePerdidos = GestorEnviosPerdidos.MensajeError(excepcion)
            Else
                MensajePerdidos = "No se han podido cargar los envíos perdidos: " & GestorEnviosPerdidos.MensajeError(excepcion)
                Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.CargarPerdidos")
            End If
            Return
        End If
        lista = If(lista, New List(Of EnvioPerdidoModel)).Where(Function(p) p IsNot Nothing).ToList()
        listaPerdidos = New ObservableCollection(Of EnvioPerdidoModel)(lista)
        MensajePerdidos = If(lista.Count = 0,
            If(VerPerdidosCerrados, "No hay envíos perdidos por las agencias.", "No hay envíos perdidos por las agencias con la reposición sin entregar."),
            Nothing)
        PerdidoSeleccionado = If(numero.HasValue, listaPerdidos.FirstOrDefault(Function(p) p.Envio = numero.Value), Nothing)
    End Function

    ''' <summary>Al entrar en la pestaña (lo llama el setter de PestannaNombre).</summary>
    Private Sub AlEntrarEnPerdidos()
        Dim unused = CargarPerdidos()
    End Sub

    Private Async Function PasoPerdido(paso As Func(Of GestorEnviosPerdidos, EnvioPerdidoModel, Task(Of Boolean))) As Task
        Dim perdido As EnvioPerdidoModel = PerdidoSeleccionado
        If perdido Is Nothing Then
            Return
        End If
        If Await paso(GestorPerdidos(), perdido) Then
            Await CargarPerdidos(perdido.Envio)
        End If
    End Function

    ''' <summary>«Ha aparecido…» del seleccionado. Friend para los tests.</summary>
    Friend Function AparecidoPerdidoSeleccionado() As Task
        Return PasoPerdido(Function(g, p) g.Aparecido(p))
    End Function

    ''' <summary>Las columnas del Excel, las mismas y en el mismo orden que la rejilla («Coste», al final y solo si se ve).</summary>
    Public Shared Function ColumnasExcelPerdidos(conCoste As Boolean) As List(Of ColumnaExcel)
        Dim columnas As New List(Of ColumnaExcel) From {
            New ColumnaExcel("Fecha", TipoColumnaExcel.Fecha),
            New ColumnaExcel("Agencia"),
            New ColumnaExcel("Pedido", TipoColumnaExcel.Numero),
            New ColumnaExcel("Nº Cliente"),
            New ColumnaExcel("Nombre"),
            New ColumnaExcel("Reposición"),
            New ColumnaExcel("Asiento", TipoColumnaExcel.Numero),
            New ColumnaExcel("Usuario"),
            New ColumnaExcel("Motivo"),
            New ColumnaExcel("Envío", TipoColumnaExcel.Numero)
        }
        If conCoste Then
            columnas.Add(New ColumnaExcel("Coste", TipoColumnaExcel.Numero))
        End If
        Return columnas
    End Function

    Public Shared Function FilaExcelPerdido(perdido As EnvioPerdidoModel, conCoste As Boolean) As Object()
        Dim fila As New List(Of Object) From {
            If(perdido.FechaPerdido.HasValue, CObj(perdido.FechaPerdido.Value.Date), Nothing),
            perdido.NombreAgencia?.Trim(),
            If(perdido.Pedido.HasValue, CObj(perdido.Pedido.Value), Nothing),
            perdido.Cliente?.Trim(),
            perdido.Nombre?.Trim(),
            perdido.EstadoReposicion?.Trim(),
            If(perdido.AsientoCoste.HasValue AndAlso perdido.AsientoCoste.Value > 0, CObj(perdido.AsientoCoste.Value), Nothing),
            perdido.Usuario?.Trim(),
            perdido.Motivo?.Trim(),
            perdido.Envio
        }
        If conCoste Then
            fila.Add(If(perdido.CosteVisible.HasValue, CObj(perdido.CosteVisible.Value), Nothing))
        End If
        Return fila.ToArray()
    End Function

    ''' <summary>Excel de lo que se ve (orden de la rejilla), con el mismo núcleo que Incidentados y Retrasados. Friend para los tests.</summary>
    Friend Function ExportarPerdidosExcel(dia As Date) As String
        Dim conCoste As Boolean = HayCostePerdidos
        Return ExportarEnviosExcel(FilasComoSeVen(listaPerdidos), TITULO_PERDIDOS, "los envíos perdidos", dia,
                                   ColumnasExcelPerdidos(conCoste), Function(p) FilaExcelPerdido(p, conCoste))
    End Function
#End Region

End Class

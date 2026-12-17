Imports System.Collections.ObjectModel
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Services
Imports Nesto.Models.Nesto.Models

' Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26). La agencia pierde un envío: al cliente se le vuelve a mandar en una nota
' de entrega sin facturar (su factura no se toca: no verá abonos ni cargos) o, si ya no lo quiere, se le abona; el coste va a la cuenta de
' gasto de la agencia y se le reclama. Aquí: el botón «Perdido por la agencia…» de Incidentados y Retrasados y la pestaña «Perdidos» con
' la reclamación. El paso con los diálogos es ControlesUsuario.Services.GestorEnviosPerdidos; las llamadas, IAgenciaService.EnviosPerdidos.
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

    Private _verPerdidosCerrados As Boolean
    ''' <summary>«Ver también los cerrados»: sin marcar, solo los abiertos (?soloAbiertos=true).</summary>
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

    Private _copiarTextoReclamacionCommand As RelayCommand
    Public ReadOnly Property CopiarTextoReclamacionCommand As RelayCommand
        Get
            If _copiarTextoReclamacionCommand Is Nothing Then
                _copiarTextoReclamacionCommand = New RelayCommand(AddressOf CopiarTextoReclamacion,
                    Function() PerdidoSeleccionado IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(PerdidoSeleccionado.TextoReclamacion))
            End If
            Return _copiarTextoReclamacionCommand
        End Get
    End Property

    Private _reclamadaPerdidoCommand As RelayCommand
    Public ReadOnly Property ReclamadaPerdidoCommand As RelayCommand
        Get
            If _reclamadaPerdidoCommand Is Nothing Then
                _reclamadaPerdidoCommand = New RelayCommand(Async Sub() Await PasoPerdido(Function(g, p) g.Reclamada(p)),
                    Function() PerdidoSeleccionado IsNot Nothing AndAlso PerdidoSeleccionado.PuedeReclamar)
            End If
            Return _reclamadaPerdidoCommand
        End Get
    End Property

    Private _aceptadaPerdidoCommand As RelayCommand
    Public ReadOnly Property AceptadaPerdidoCommand As RelayCommand
        Get
            If _aceptadaPerdidoCommand Is Nothing Then
                _aceptadaPerdidoCommand = New RelayCommand(Async Sub() Await PasoPerdido(Function(g, p) g.Aceptada(p)),
                    Function() PerdidoSeleccionado IsNot Nothing AndAlso PerdidoSeleccionado.PuedeResolver)
            End If
            Return _aceptadaPerdidoCommand
        End Get
    End Property

    Private _rechazadaPerdidoCommand As RelayCommand
    Public ReadOnly Property RechazadaPerdidoCommand As RelayCommand
        Get
            If _rechazadaPerdidoCommand Is Nothing Then
                _rechazadaPerdidoCommand = New RelayCommand(Async Sub() Await PasoPerdido(Function(g, p) g.Rechazada(p)),
                    Function() PerdidoSeleccionado IsNot Nothing AndAlso PerdidoSeleccionado.PuedeResolver)
            End If
            Return _rechazadaPerdidoCommand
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
        _copiarTextoReclamacionCommand?.NotifyCanExecuteChanged()
        _reclamadaPerdidoCommand?.NotifyCanExecuteChanged()
        _aceptadaPerdidoCommand?.NotifyCanExecuteChanged()
        _rechazadaPerdidoCommand?.NotifyCanExecuteChanged()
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
            If(VerPerdidosCerrados, "No hay envíos perdidos por las agencias.", "No hay envíos perdidos por las agencias pendientes de resolver."),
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

    ' Para los tests: los pasos de la pestaña sin pasar por el comando
    Friend Function ReclamadaPerdidoSeleccionado() As Task
        Return PasoPerdido(Function(g, p) g.Reclamada(p))
    End Function

    Friend Function AceptadaPerdidoSeleccionado() As Task
        Return PasoPerdido(Function(g, p) g.Aceptada(p))
    End Function

    Friend Function RechazadaPerdidoSeleccionado() As Task
        Return PasoPerdido(Function(g, p) g.Rechazada(p))
    End Function

    Friend Function AparecidoPerdidoSeleccionado() As Task
        Return PasoPerdido(Function(g, p) g.Aparecido(p))
    End Function

    ''' <summary>«Copiar texto para la agencia»: el TextoReclamacion de la API al portapapeles, listo para pegar en un correo.</summary>
    Friend Sub CopiarTextoReclamacion()
        Dim perdido As EnvioPerdidoModel = PerdidoSeleccionado
        If perdido Is Nothing OrElse String.IsNullOrWhiteSpace(perdido.TextoReclamacion) Then
            Return
        End If
        CopiarAlPortapapeles(perdido.TextoReclamacion.Trim(), $"Copiado el texto de la reclamación del {perdido.Descripcion}: péguelo en el correo a {perdido.NombreAgenciaOGenerico}.")
    End Sub

    ''' <summary>Las columnas del Excel, las mismas y en el mismo orden que la rejilla.</summary>
    Public Shared Function ColumnasExcelPerdidos() As List(Of ColumnaExcel)
        Return New List(Of ColumnaExcel) From {
            New ColumnaExcel("Fecha", TipoColumnaExcel.Fecha),
            New ColumnaExcel("Agencia"),
            New ColumnaExcel("Pedido", TipoColumnaExcel.Numero),
            New ColumnaExcel("Nº Cliente"),
            New ColumnaExcel("Nombre"),
            New ColumnaExcel("Coste", TipoColumnaExcel.Numero),
            New ColumnaExcel("Reposición"),
            New ColumnaExcel("Reclamación"),
            New ColumnaExcel("Máximo", TipoColumnaExcel.Numero),
            New ColumnaExcel("Aceptado", TipoColumnaExcel.Numero),
            New ColumnaExcel("Envío", TipoColumnaExcel.Numero)
        }
    End Function

    Public Shared Function FilaExcelPerdido(perdido As EnvioPerdidoModel) As Object()
        Return New Object() {
            If(perdido.FechaPerdido.HasValue, CObj(perdido.FechaPerdido.Value.Date), Nothing),
            perdido.NombreAgencia?.Trim(),
            If(perdido.Pedido.HasValue, CObj(perdido.Pedido.Value), Nothing),
            perdido.Cliente?.Trim(),
            perdido.Nombre?.Trim(),
            If(perdido.Coste.HasValue, CObj(perdido.Coste.Value), Nothing),
            perdido.EstadoReposicion?.Trim(),
            perdido.TextoEstadoReclamacion,
            If(perdido.Maximo.HasValue, CObj(perdido.Maximo.Value), Nothing),
            If(perdido.ImporteAceptado.HasValue, CObj(perdido.ImporteAceptado.Value), Nothing),
            perdido.Envio
        }
    End Function

    ''' <summary>Excel de lo que se ve (orden de la rejilla), con el mismo núcleo que Incidentados y Retrasados. Friend para los tests.</summary>
    Friend Function ExportarPerdidosExcel(dia As Date) As String
        Return ExportarEnviosExcel(FilasComoSeVen(listaPerdidos), TITULO_PERDIDOS, "los envíos perdidos", dia,
                                   ColumnasExcelPerdidos(), AddressOf FilaExcelPerdido)
    End Function
#End Region

End Class

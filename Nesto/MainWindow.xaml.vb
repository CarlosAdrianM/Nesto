Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports System.ComponentModel
Imports System.Windows.Threading
Imports Microsoft.Win32
Imports Nesto.Infrastructure.Menu
Imports System.Collections.Specialized
Imports Nesto.Modulos.Buscador.ViewModels
Imports Nesto.Modulos.Buscador.Views

Partial Class MainWindow
    Implements IMainWindow
    Implements INotifyPropertyChanged

    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly tituloVentana As String
    Private _configuracion As IConfiguracion
    Private ReadOnly _novedadesService As INovedadesService
    Private ReadOnly _dialogService As IServicioDialogos
    Private ReadOnly _versionActual As String
    Public Property Maquina As String
    Public Property Delegacion As String
    Public ReadOnly Property Usuario As String
    Public Property TextoAdvertencia As String

    ''' <summary>
    ''' Nesto#492: estado de la conexión con el servidor que pinta la raya bajo el nombre del usuario
    ''' (token válido + conexión en tiempo real). Se actualiza por eventos, sin sondeos.
    ''' </summary>
    Public ReadOnly Property IndicadorConexion As IndicadorConexionServidor

    ''' <summary>
    ''' Aviso vertical de bloqueos (13/11/26): la banda de abajo que dice que la base de datos está ocupada y quién la
    ''' bloquea, cuando la API lo dice en cualquier llamada de cualquier pantalla (cabecera X-Nesto-Bloqueo).
    ''' </summary>
    Public ReadOnly Property AvisoBloqueo As AvisoBloqueoViewModel

    Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    ''' <summary>
    ''' Buscador asesor (Carlos 18/12/26): la barra de búsqueda de la pantalla principal (pantallas, productos y el asesor). Solo
    ''' para quien puede usar el asesor; para los demás, la pantalla de siempre sin ningún cambio.
    ''' </summary>
    Private ReadOnly _inicioAsesor As InicioAsesorViewModel
    Private _vistaInicioAsesor As InicioAsesorView

    Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion,
                   novedadesService As INovedadesService, dialogService As IServicioDialogos,
                   campanaNotificaciones As ControlesUsuario.Notificaciones.CampanaNotificacionesViewModel,
                   avisosEnTiempoReal As IAvisosEnTiempoReal,
                   inicioAsesor As InicioAsesorViewModel)

        ' Llamada necesaria para el diseñador.
        InitializeComponent()

        ' Nesto#477: la campana arranca su refresco al cargarse y se refresca al recuperar el foco
        ' (ella misma limita esta vía a un refresco cada pocos minutos)
        Campana.DataContext = campanaNotificaciones
        AddHandler Me.Activated, Sub(s, e)
                                     Dim unusedRefresco = campanaNotificaciones.AlActivarseLaVentana()
                                 End Sub

        ' Agregue cualquier inicialización después de la llamada a InitializeComponent().
        Me._servicioAutenticacion = servicioAutenticacion
        Me._configuracion = configuracion
        Me._novedadesService = novedadesService
        Me._dialogService = dialogService

        Dim clickOnceVersion As String = Environment.GetEnvironmentVariable("ClickOnce_CurrentVersion")
        Dim version As String = If(String.IsNullOrEmpty(clickOnceVersion),
            GetType(MainWindow).Assembly.GetName().Version.ToString,
            clickOnceVersion)
        _versionActual = version
        tituloVentana = "Nesto (" + version + ")"
        Title = tituloVentana

        Usuario = Environment.UserName
        ActualizarMaquinaYDelegacion()

        AddHandler SystemEvents.SessionSwitch, AddressOf OnSessionSwitch

        ' Nesto#492: la raya de conexión con el servidor (antes, un temporizador cada 30 s)
        IndicadorConexion = New IndicadorConexionServidor(servicioAutenticacion, avisosEnTiempoReal,
                                                          Sub(accion) Dispatcher.BeginInvoke(accion))
        IndicadorConexion.Iniciar()
        AddHandler Me.Closed, Sub(s, e) IndicadorConexion.Dispose()

        ' Aviso vertical de bloqueos: los avisos llegan en hilos de fondo (el manejador HTTP) y se pintan en el de la interfaz
        AvisoBloqueo = New AvisoBloqueoViewModel(Sub(accion) Dispatcher.BeginInvoke(accion))
        BandaBloqueo.DataContext = AvisoBloqueo
        AvisoBloqueo.Iniciar()
        AddHandler Me.Closed, Sub(s, e) AvisoBloqueo.Dispose()
        ObtenerTokenAlArrancar()

        ' Nesto#372: mostrar las novedades la primera vez que se arranca tras actualizar
        AddHandler Me.Loaded, AddressOf OnMainWindowLoadedComprobarNovedades

        ' Buscador asesor (18/12/26): si puede usar el asesor, la pantalla principal pasa a ser la barra de búsqueda
        _inicioAsesor = inicioAsesor
        AddHandler Me.Loaded, AddressOf OnMainWindowLoadedComprobarAsesor
    End Sub

    ' Buscador asesor: GET api/Buscador/Asesor/Puede una vez. «No», error o sin conexión: la pantalla de siempre, tal cual.
    Private Async Sub OnMainWindowLoadedComprobarAsesor(sender As Object, e As RoutedEventArgs)
        RemoveHandler Me.Loaded, AddressOf OnMainWindowLoadedComprobarAsesor
        Try
            If _inicioAsesor Is Nothing Then
                Return
            End If
            Dim puede = Await _inicioAsesor.Estado.ComprobarAsync()
            If puede Then
                MontarPantallaAsesor()
            End If
        Catch ex As Exception
            ' Nunca rompe el arranque: se queda la pantalla de siempre
        End Try
    End Sub

    ''' <summary>
    ''' Buscador asesor: cambia la pantalla principal por la barra de búsqueda (la de siempre se esconde) y la enseña solo cuando
    ''' no hay pestañas abiertas; al quedarse sin pestañas, el foco vuelve a la barra y se refrescan el reto y los puntos.
    ''' </summary>
    Public Sub MontarPantallaAsesor()
        If _vistaInicioAsesor IsNot Nothing OrElse _inicioAsesor Is Nothing Then
            Return
        End If
        _vistaInicioAsesor = New InicioAsesorView(_inicioAsesor)
        ContenedorBuscador.Content = _vistaInicioAsesor
        PantallaClasica.Visibility = Visibility.Collapsed
        Dim cambios = TryCast(MainRegion.Items, INotifyCollectionChanged)
        If cambios IsNot Nothing Then
            AddHandler cambios.CollectionChanged, Sub(s, a) ActualizarPantallaAsesor()
        End If
        ActualizarPantallaAsesor()
    End Sub

    ''' <summary>Buscador asesor: si la barra de búsqueda está a la vista (para las pruebas).</summary>
    Public ReadOnly Property PantallaAsesorVisible As Boolean
        Get
            Return PantallaAsesor.Visibility = Visibility.Visible
        End Get
    End Property

    ''' <summary>Buscador asesor: si la pantalla de siempre está a la vista (para las pruebas).</summary>
    Public ReadOnly Property PantallaClasicaVisible As Boolean
        Get
            Return PantallaClasica.Visibility = Visibility.Visible
        End Get
    End Property

    Private Sub ActualizarPantallaAsesor()
        Try
            Dim visible = _vistaInicioAsesor IsNot Nothing AndAlso MainRegion.Items.Count = 0
            Dim antes = PantallaAsesor.Visibility = Visibility.Visible
            PantallaAsesor.Visibility = If(visible, Visibility.Visible, Visibility.Collapsed)
            If visible AndAlso Not antes Then
                _vistaInicioAsesor.EnfocarBarra()
                Dim unused = _inicioAsesor.CargarJuegoAsync()
            End If
        Catch ex As Exception
            ' Enseñar u ocultar la barra nunca rompe nada
        End Try
    End Sub

    ' Nesto#372 + NestoAPI#495: al arrancar se enseñan las novedades de la versión nueva (si se ha actualizado) y las que
    ' tienen Id mayor que la última vista (ámbitos Nesto y NestoAPI: las de la API salen sin publicar Nesto). La primera
    ' vez no se enseña el histórico. Las reglas, en ComprobadorNovedadesArranque. Nunca debe bloquear ni romper el arranque.
    Private Async Sub OnMainWindowLoadedComprobarNovedades(sender As Object, e As RoutedEventArgs)
        RemoveHandler Me.Loaded, AddressOf OnMainWindowLoadedComprobarNovedades
        Try
            Dim comprobador As New ComprobadorNovedadesArranque(_configuracion, _novedadesService, _versionActual)
            Dim novedades = Await comprobador.Comprobar()
            If novedades.Count > 0 Then
                Dim parametros As New ParametrosDialogo From {
                    {"novedades", novedades}
                }
                _dialogService.ShowDialog("NovedadesDialog", parametros, Sub(r)
                                                                         End Sub)
            End If
        Catch ex As Exception
            ' Las novedades nunca deben impedir arrancar Nesto
        End Try

        Await ComprobarAlmacenTitular()
    End Sub

    ' Caso real 20/08/26: quien se cambia el almacén de pedidos temporalmente (Tienda Online:
    ' AMZ para FBA ↔ ALG para cubrir rutas) puede olvidarse de volver. El servidor captura el
    ' almacén TITULAR al primer cambio, y aquí, al arrancar, si el activo difiere del titular
    ' se ofrece restaurarlo. Solo en máquinas SIN parámetros automáticos por nombre de sede
    ' (en las de sede ALG*/REI*... el arranque ya machaca el almacén y no hay nada que ofrecer).
    ' Best-effort: nunca debe impedir arrancar Nesto.
    Private Async Function ComprobarAlmacenTitular() As System.Threading.Tasks.Task
        Try
            Dim delegacionDeMaquina As String = Strings.Left(Maquina, 3)
            If Constantes.Sedes.ListaSedes.Select(Function(s) s.Codigo).Contains(delegacionDeMaquina) Then
                Return
            End If
            Dim servicio = Nesto.Infrastructure.Contracts.Contenedor.Actual.Resolver(Of ControlesUsuario.Services.IServicioParametrosEditables)()
            Dim editables = Await servicio.LeerEditables()
            Dim almacen = editables?.FirstOrDefault(Function(p) p.Clave = Parametros.Claves.AlmacenPedidoVta)
            If almacen Is Nothing OrElse String.IsNullOrWhiteSpace(almacen.ValorTitular) OrElse
                almacen.ValorTitular = almacen.ValorActual Then
                Return
            End If
            Dim respuesta = MessageBox.Show(
                $"Tu almacén de pedidos titular es {almacen.ValorTitular}, pero tienes activo {almacen.ValorActual}." &
                vbCrLf & vbCrLf & $"¿Quieres volver a {almacen.ValorTitular}?",
                "Almacén de pedidos", MessageBoxButton.YesNo, MessageBoxImage.Question)
            If respuesta = MessageBoxResult.Yes Then
                Dim unused = Await servicio.Cambiar(almacen.Clave, almacen.ValorTitular)
            End If
        Catch ex As Exception
            ' Best-effort: sin conexión o sin permisos, no se molesta ni se rompe el arranque
        End Try
    End Function

    Private Sub ActualizarMaquinaYDelegacion()
        Maquina = RdpClientInfo.GetCurrentClientName()
        Delegacion = _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto)
        Dim delegacionDeMaquina As String = Strings.Left(Maquina, 3)
        If Constantes.Sedes.ListaSedes.Select(Function(s) s.Codigo).Contains(delegacionDeMaquina) Then
            TextoAdvertencia = String.Empty
            If delegacionDeMaquina <> Delegacion Then
                Delegacion = delegacionDeMaquina
                _configuracion.GuardarParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto, delegacionDeMaquina)
                _configuracion.GuardarParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta, delegacionDeMaquina)
                _configuracion.GuardarParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenInventario, delegacionDeMaquina)
            End If
        Else
            TextoAdvertencia = "¡Nombre de equipo no válido para parámetros automáticos!"
        End If
        RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Maquina)))
        RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(Delegacion)))
        RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(NameOf(TextoAdvertencia)))
    End Sub

    Private Sub OnSessionSwitch(sender As Object, e As SessionSwitchEventArgs)
        If e.Reason = SessionSwitchReason.RemoteConnect Then
            ActualizarMaquinaYDelegacion()
        End If
    End Sub

    ''' <summary>
    ''' Obtiene el token proactivamente al iniciar; al llegar, el indicador se repinta solo (TokenCambiado).
    ''' </summary>
    Private Async Sub ObtenerTokenAlArrancar()
        Try
            If _servicioAutenticacion IsNot Nothing Then
                Await _servicioAutenticacion.ObtenerTokenValidoAsync()
            End If
        Catch ex As Exception
            ' Sin servidor la raya se queda en rojo; no debe romper el arranque
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#490 (panel lateral, tramo 1): con el piloto NavegacionLateral, esconde la cinta (que sigue existiendo: el
    ''' catálogo enlaza con sus botones) y pone el menú lateral en la columna 0 y, encima de MainRegion, una cabecera mínima
    ''' con la campana (con su DataContext de siempre). Se llama una vez, después de que los módulos hayan puesto su
    ''' menú y antes de Show. Devuelve el panel creado.
    ''' </summary>
    Public Function MontarNavegacionLateral(catalogo As CatalogoMenu, conmutador As ConmutadorNavegacionLateral) As PanelNavegacionLateral
        ' WPF-UI cambia para todo el proceso el tamaño por defecto de los TextBlock (12 → 14): se compensa (ver la clase)
        CompensacionTextoWpfUi.Aplicar(Me)
        Dim panel As New PanelNavegacionLateral(catalogo, conmutador)

        MainMenu.Visibility = Visibility.Collapsed
        ' La campana sale de la cinta (HelpPaneContent) y va a la cabecera; su DataContext es suyo (CampanaNotificacionesViewModel)
        MainMenu.HelpPaneContent = Nothing

        ' Nesto#560: solo la campana, en una línea mínima. El título con la versión ya está en la barra de la ventana; aquí
        ' (con letra 16 y márgenes) quitaba unos 40 px de alto a las pantallas.
        Dim cabecera As New DockPanel With {.LastChildFill = False, .Margin = New Thickness(0, 1, 8, 0)}
        DockPanel.SetDock(Campana, Dock.Right)
        cabecera.Children.Add(Campana)
        Grid.SetRow(cabecera, 0)
        Grid.SetColumn(cabecera, 1)
        Raiz.Children.Add(cabecera)

        Grid.SetRow(panel, 0)
        Grid.SetRowSpan(panel, 2)
        Grid.SetColumn(panel, 0)
        Raiz.Children.Add(panel)

        ' Tramo 2: Ctrl+K busca una pantalla desde cualquier sitio de la ventana (ninguna vista usa Ctrl+K) y, al terminar,
        ' el foco vuelve a la pestaña activa
        _AtajoBuscar = New KeyBinding(panel.Buscador.ActivarCommand, Key.K, ModifierKeys.Control)
        InputBindings.Add(_AtajoBuscar)
        panel.DevolverFocoAPestanaActiva = AddressOf EnfocarPestanaActiva
        Return panel
    End Function

    ''' <summary>Nesto#490 (panel lateral, tramo 2): el Ctrl+K de la búsqueda (solo con el menú lateral). Para las pruebas.</summary>
    Public ReadOnly Property AtajoBuscar As KeyBinding

    ' El foco a la pantalla de la pestaña activa (a su primer control, como el tabulador desde la pestaña) o, si no se
    ' deja, a la pestaña
    Private Sub EnfocarPestanaActiva()
        Try
            Dim pestana = TryCast(MainRegion.ItemContainerGenerator.ContainerFromItem(MainRegion.SelectedItem), TabItem)
            If pestana Is Nothing OrElse Not pestana.Focus() Then
                Return
            End If
            Dim vista = TryCast(MainRegion.SelectedContent, UIElement)
            If vista IsNot Nothing AndAlso pestana.MoveFocus(New TraversalRequest(FocusNavigationDirection.Next)) AndAlso
                Not vista.IsKeyboardFocusWithin Then
                pestana.Focus()
            End If
        Catch ex As Exception
            ' El foco nunca rompe nada: el panel lo deja en la ventana
        End Try
    End Sub

    ''' <summary>La campana, en la cinta o (con el menú lateral) en la cabecera. Para las pruebas.</summary>
    Public ReadOnly Property CampanaNotificaciones As ControlesUsuario.Notificaciones.CampanaNotificaciones
        Get
            Return Campana
        End Get
    End Property

    Public Property regionRibbon As Controls.Ribbon.Ribbon Implements IMainWindow.mainRibbon
        Get
            Return MainMenu
        End Get
        Set(value As Controls.Ribbon.Ribbon)
            MainMenu = value
        End Set
    End Property



End Class


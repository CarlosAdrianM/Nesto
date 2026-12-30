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

    ''' <summary>
    ''' Buscador asesor (18/12/26): con pestañas abiertas, la pantalla de la barra se puede llamar encima de ellas (Ctrl+K o la lupa
    ''' junto a la campana) y se esconde con Esc, al abrir algo o al cambiar de pestaña. Las reglas, en LlamadaPantallaAsesor.
    ''' </summary>
    Private ReadOnly _llamadaAsesor As LlamadaPantallaAsesor

    ''' <summary>
    ''' Carlos 30/12/26: los globos que apuntan a la campana (avisos sin leer de esta semana y dudas técnicas del asesor).
    ''' </summary>
    Private ReadOnly _globosCampana As ControlesUsuario.Notificaciones.GlobosCampana.GestorGlobosCampana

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
        _globosCampana = New ControlesUsuario.Notificaciones.GlobosCampana.GestorGlobosCampana(campanaNotificaciones,
            New ControlesUsuario.Notificaciones.GlobosCampana.PresentadorGloboCampanaWpf(), configuracion,
            Sub() _inicioAsesor?.AbrirDudaCommand.Execute(Nothing))
        If _inicioAsesor IsNot Nothing Then
            ' El asesor ya lee cuántas dudas tiene (solo a quien puede usarlo) y tras contestar cada una: aquí no se llama a nada
            AddHandler _inicioAsesor.DudasPendientesLeidas,
                Sub(s, cuantas) Dispatcher.BeginInvoke(Sub()
                                                           Dim unusedDudas = _globosCampana.PonerDudasPendientes(cuantas)
                                                       End Sub)
        End If
        AddHandler Me.Loaded, AddressOf OnMainWindowLoadedComprobarAsesor

        ' Ctrl+K desde cualquier sitio de la ventana (ninguna vista usa Ctrl+K). Decide al pulsarse: con el asesor, llama a su pantalla
        ' encima de las pestañas; sin él, la búsqueda del menú lateral de siempre o, con la cinta, nada (como antes)
        _llamadaAsesor = New LlamadaPantallaAsesor(AddressOf ContarPestanas)
        AddHandler _llamadaAsesor.AccionPedida, AddressOf AplicarAccionAsesor
        _AtajoBuscar = New KeyBinding(_llamadaAsesor.BuscarCommand, Key.K, ModifierKeys.Control)
        InputBindings.Add(_AtajoBuscar)
        AddHandler Lupa.Click, AddressOf Lupa_Click
        AddHandler PantallaAsesor.KeyDown, AddressOf PantallaAsesor_KeyDown
    End Sub

    Private Function ContarPestanas() As Integer
        If MainRegion Is Nothing Then
            Return 0
        End If
        Return MainRegion.Items.Count
    End Function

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
        _llamadaAsesor.Montar()
        Lupa.Visibility = Visibility.Visible
        Dim cambios = TryCast(MainRegion.Items, INotifyCollectionChanged)
        If cambios IsNot Nothing Then
            AddHandler cambios.CollectionChanged, Sub(s, a) PestanasCambiadas()
        End If
        AddHandler MainRegion.SelectionChanged, AddressOf MainRegion_SelectionChanged
        AddHandler _inicioAsesor.CerrarPedido, Sub(s, a) AplicarAccionAsesor(_llamadaAsesor.Cerrar())
        AddHandler _inicioAsesor.ResultadoAbierto, Sub(s, a) AplicarAccionAsesor(_llamadaAsesor.ResultadoAbierto())
        ActualizarPantallaAsesor()
    End Sub

    ''' <summary>Buscador asesor: cuándo se ve la pantalla de la barra y el Ctrl+K (para las pruebas).</summary>
    Public ReadOnly Property LlamadaAsesor As LlamadaPantallaAsesor
        Get
            Return _llamadaAsesor
        End Get
    End Property

    ''' <summary>Buscador asesor: el ViewModel de la barra (para las pruebas).</summary>
    Public ReadOnly Property InicioAsesor As InicioAsesorViewModel
        Get
            Return _inicioAsesor
        End Get
    End Property

    ''' <summary>Buscador asesor: si la lupa junto a la campana está a la vista (para las pruebas).</summary>
    Public ReadOnly Property LupaVisible As Boolean
        Get
            Return Lupa IsNot Nothing AndAlso Lupa.Visibility = Visibility.Visible
        End Get
    End Property

    ''' <summary>Buscador asesor: la lupa, lo mismo que Ctrl+K.</summary>
    Private Sub Lupa_Click(sender As Object, e As RoutedEventArgs)
        If _llamadaAsesor IsNot Nothing Then
            AplicarAccionAsesor(_llamadaAsesor.Conmutar())
        End If
    End Sub

    ' Esc fuera de la barra (en el reto, los puntos...): esconde la pantalla si está llamada encima de las pestañas. El Esc de la barra
    ' lo trata ella (limpia o pide cerrar) y llega aquí ya marcado.
    Private Sub PantallaAsesor_KeyDown(sender As Object, e As KeyEventArgs)
        Try
            If e.Key = Key.Escape AndAlso Not e.Handled AndAlso _llamadaAsesor IsNot Nothing AndAlso _llamadaAsesor.LlamadaAMano Then
                AplicarAccionAsesor(_llamadaAsesor.Cerrar())
                e.Handled = True
            End If
        Catch ex As Exception
            ' Esconder la pantalla nunca rompe nada
        End Try
    End Sub

    ' Cualquier cambio de pestañas (se añade, se quita o se elige otra) esconde la pantalla llamada a mano. Solo la selección del propio
    ' TabControl: SelectionChanged sube también desde las listas y desplegables de dentro de las pestañas.
    Private Sub MainRegion_SelectionChanged(sender As Object, e As SelectionChangedEventArgs)
        If e IsNot Nothing AndAlso ReferenceEquals(e.OriginalSource, MainRegion) Then
            PestanasCambiadas()
        End If
    End Sub

    Private Sub PestanasCambiadas()
        Try
            _llamadaAsesor?.PestanasCambiadas()
        Catch ex As Exception
            ' Nunca rompe nada
        End Try
        ActualizarPantallaAsesor()
    End Sub

    ''' <summary>Buscador asesor: hace lo que diga LlamadaPantallaAsesor tras Ctrl+K, la lupa, Esc o abrir un resultado.</summary>
    Private Sub AplicarAccionAsesor(accion As AccionPantallaAsesor)
        Try
            If _vistaInicioAsesor Is Nothing Then
                Return
            End If
            Select Case accion
                Case AccionPantallaAsesor.Ensenar
                    ActualizarPantallaAsesor()
                Case AccionPantallaAsesor.Enfocar
                    _vistaInicioAsesor.EnfocarBarra()
                Case AccionPantallaAsesor.Esconder
                    ActualizarPantallaAsesor()
                    EnfocarPestanaActiva()
            End Select
        Catch ex As Exception
            ' Enseñar u ocultar la barra nunca rompe nada
        End Try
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

    ' El título de la pestaña activa (DataContext.Titulo de su vista, como la cabecera de la pestaña); vacío si no se sabe
    Private Function TituloPestanaActiva() As String
        Try
            Dim vista = TryCast(MainRegion.SelectedItem, FrameworkElement)
            Dim contexto = vista?.DataContext
            Dim propiedad = contexto?.GetType().GetProperty("Titulo")
            Return TryCast(propiedad?.GetValue(contexto), String)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>Buscador asesor: el texto de «Volver a…» cuando la pantalla está encima de las pestañas (para las pruebas).</summary>
    Public ReadOnly Property TextoVolverAPestana As String
        Get
            If VolverAPestana Is Nothing OrElse VolverAPestana.Visibility <> Visibility.Visible Then
                Return Nothing
            End If
            Return TryCast(VolverAPestana.Content, String)
        End Get
    End Property

    Private Sub VolverAPestana_Click(sender As Object, e As RoutedEventArgs)
        If _llamadaAsesor IsNot Nothing Then
            AplicarAccionAsesor(_llamadaAsesor.Cerrar())
        End If
    End Sub

    Private Sub ActualizarPantallaAsesor()
        Try
            If PantallaAsesor Is Nothing OrElse MainRegion Is Nothing Then
                Return
            End If
            Dim visible = _vistaInicioAsesor IsNot Nothing AndAlso _llamadaAsesor IsNot Nothing AndAlso _llamadaAsesor.Visible
            Dim antes = PantallaAsesor.Visibility = Visibility.Visible
            PantallaAsesor.Visibility = If(visible, Visibility.Visible, Visibility.Collapsed)
            ' Encima de las pestañas tapa también sus títulos: se dice a qué pestaña se vuelve, para que no parezca cerrada
            Dim llamada = visible AndAlso _llamadaAsesor.LlamadaAMano
            VolverAPestana.Visibility = If(llamada, Visibility.Visible, Visibility.Collapsed)
            If llamada Then
                Dim titulo = TituloPestanaActiva()
                VolverAPestana.Content = If(String.IsNullOrWhiteSpace(titulo), "←  Volver (Esc)", $"←  Volver a «{titulo}» (Esc)")
            End If
            If visible AndAlso Not antes Then
                ' Al enseñarse (sin pestañas o llamada a mano): la barra limpia, el foco en ella y el reto y los puntos al día
                _inicioAsesor.Preparar()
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
        ' La campana (y la lupa del buscador asesor, a su izquierda) sale de la cinta (HelpPaneContent) y va a la cabecera; su
        ' DataContext es suyo (CampanaNotificacionesViewModel)
        MainMenu.HelpPaneContent = Nothing
        ZonaCampana.Children.Clear()

        ' Nesto#560: solo la campana, en una línea mínima. El título con la versión ya está en la barra de la ventana; aquí
        ' (con letra 16 y márgenes) quitaba unos 40 px de alto a las pantallas.
        Dim cabecera As New DockPanel With {.LastChildFill = False, .Margin = New Thickness(0, 1, 8, 0)}
        DockPanel.SetDock(Campana, Dock.Right)
        cabecera.Children.Add(Campana)
        DockPanel.SetDock(Lupa, Dock.Right)
        cabecera.Children.Add(Lupa)
        Grid.SetRow(cabecera, 0)
        Grid.SetColumn(cabecera, 1)
        Raiz.Children.Add(cabecera)

        Grid.SetRow(panel, 0)
        Grid.SetRowSpan(panel, 2)
        Grid.SetColumn(panel, 0)
        Raiz.Children.Add(panel)

        ' Tramo 2: Ctrl+K busca una pantalla desde cualquier sitio de la ventana (ninguna vista usa Ctrl+K) y, al terminar,
        ' el foco vuelve a la pestaña activa. Es el Ctrl+K de la ventana (AtajoBuscar): con el buscador asesor, su pantalla (que
        ' también busca pantallas); sin él, este
        _llamadaAsesor.AtajoDeSiempre = panel.Buscador.ActivarCommand
        panel.DevolverFocoAPestanaActiva = AddressOf EnfocarPestanaActiva
        Return panel
    End Function

    ''' <summary>
    ''' Nesto#490 (panel lateral, tramo 2): el Ctrl+K de la ventana. Desde el buscador asesor (18/12/26) decide al pulsarse
    ''' (LlamadaPantallaAsesor.BuscarCommand): la pantalla del asesor, la búsqueda del menú lateral o, con la cinta, nada. Para las pruebas.
    ''' </summary>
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


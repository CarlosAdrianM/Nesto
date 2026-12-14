Imports System.Net.Http
Imports System.Text
Imports CommunityToolkit.Mvvm.Input
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models

' Nesto#490 (4C.4, 7.º tramo): sin IRegionManager. Cada apertura (el módulo o CargarPedido) es una pestaña nueva con su
' propio ámbito de regiones (IServicioNavegacion.AbrirVistaConAmbito), que recibe la vista por IConAmbitoNavegacion. Fuera
' el scopedRegionManager que guardaba aquí y nadie leía.
Public Class PedidoVentaViewModel
    Inherits ObservableObject
    Implements IConAmbitoNavegacion, IConActivacion

    Private ReadOnly navegacion As IServicioNavegacion
    ' Nesto#490 (4C.5, tramo 3b): el resolutor propio, no el IUnityContainer, para crear la vista de cada pestaña nueva
    Private ReadOnly resolutor As IResolutorNesto
    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly servicio As IPedidoVentaService

    Public Sub New(navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicio As IPedidoVentaService, resolutor As IResolutorNesto)
        Me.navegacion = navegacion
        Me.configuracion = configuracion
        Me.resolutor = resolutor
        Me.servicio = servicio

        cmdAbrirModulo = New RelayCommand(Of Object)(AddressOf OnAbrirModulo, AddressOf CanAbrirModulo)
        cmdAbrirPendientesEntregar = New RelayCommand(AddressOf OnAbrirPendientesEntregar)
        cmdAbrirPromesaRiesgo = New RelayCommand(AddressOf OnAbrirPromesaRiesgo)
        cmdAbrirAutorizaciones = New RelayCommand(AddressOf OnAbrirAutorizaciones)

        Titulo = "Lista de Pedidos"
    End Sub

    Public Property empresaInicial As String
    Public Property pedidoInicial As Integer


    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            SetProperty(_titulo, value)
        End Set
    End Property

#Region "Comandos"
    Private _cmdAbrirModulo As RelayCommand(Of Object)
    Public Property cmdAbrirModulo As RelayCommand(Of Object)
        Get
            Return _cmdAbrirModulo
        End Get
        Private Set(value As RelayCommand(Of Object))
            SetProperty(_cmdAbrirModulo, value)
        End Set
    End Property
    Private Function CanAbrirModulo(arg As Object) As Boolean
        Return True
    End Function
    Private Sub OnAbrirModulo(arg As Object)
        Dim view = resolutor.Resolver(Of PedidoVentaView)()
        If Not IsNothing(view) Then
            Dim unused = navegacion.AbrirVistaConAmbito("MainRegion", view)
        End If
    End Sub

    ' Nesto#552: pestaña nueva con las líneas pendientes de entregar de todos los almacenes
    Public ReadOnly Property cmdAbrirPendientesEntregar As RelayCommand
    Private Sub OnAbrirPendientesEntregar()
        Dim view = resolutor.Resolver(Of PendientesEntregarView)()
        If Not IsNothing(view) Then
            navegacion.AbrirVistaNueva("MainRegion", view, "PendientesEntregarView")
        End If
    End Sub

    ' Nesto#546 (NestoAPI#693): «Pedidos con la fecha en riesgo». La vista está registrada por nombre en el módulo Cliente
    ' (NotificacionBuzon.VISTA_PEDIDOS_PROMESA_RIESGO): si ya está abierta se reutiliza la pestaña y se vuelve a leer, como
    ' hace la campana al pulsar el aviso.
    Public ReadOnly Property cmdAbrirPromesaRiesgo As RelayCommand
    Private Sub OnAbrirPromesaRiesgo()
        navegacion?.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_PEDIDOS_PROMESA_RIESGO)
    End Sub

    ' Novedades 1258: «Autorizaciones de pedidos» (vista del módulo Cliente, por nombre; la misma que abre la campana)
    Public ReadOnly Property cmdAbrirAutorizaciones As RelayCommand
    Private Sub OnAbrirAutorizaciones()
        navegacion?.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_AUTORIZACIONES_PEDIDO)
    End Sub

#End Region

    ' Nesto#490 (4C.5, tramo 3a): recibe el resolutor propio, no el IUnityContainer. Ya no lo llama nadie más que
    ' AbridorPedidos (IAbridorPedidos): las pantallas que abren un pedido reciben el abridor por el constructor.
    Public Shared Sub CargarPedido(empresa As String, pedido As Integer, resolutor As IResolutorNesto)
        Dim view = resolutor.Resolver(Of PedidoVentaView)()
        Dim navegacion = resolutor.Resolver(Of IServicioNavegacion)()
        If Not IsNothing(view) Then
            ' El pedido inicial lo lee la vista al cargarse (Loaded), que llega después de activarla: da igual ponerlo antes
            view.DataContext.empresaInicial = empresa
            view.DataContext.pedidoInicial = pedido
            Dim unused = navegacion.AbrirVistaConAmbito("MainRegion", view)
        End If
    End Sub

#Region "Sugerencia 1677: el pedido recién grabado en la pestaña «Pedidos» que ya estaba abierta"
    ' Sugerencia 1677 (OK de Carlos 14/12/26): al grabar un pedido NUEVO desde la plantilla se abría siempre otra pestaña «Pedidos»
    ' y la que ya había se quedaba con la lista vieja: al final del día, muchas pestañas repetidas. Ahora, SOLO en ese camino
    ' (IAbridorPedidos.AbrirRecienGrabado), se reutiliza una pestaña «Pedidos» abierta que no tenga nada sin guardar
    ' (ReglaPestanaPedidosReutilizable): se activa, su lista se relee y elige el pedido nuevo. Si todas tienen algo sin guardar, o no
    ' se puede saber, o no hay ninguna, una pestaña nueva como siempre. Abrir un pedido desde cualquier otro sitio no cambia.
    ' Segunda parte (Carlos 14/12/26): también al modificar o ampliar con la plantilla. La pestaña que enseñaba ESE pedido (lo
    ' habitual: «Modificar con plantilla» desde ella) no tiene nada sin guardar y se reutiliza: su detalle se vuelve a abrir y lee
    ' el pedido de la API (nunca se queda la copia vieja, así que ni banda de «el pedido ha cambiado» ni 409 al guardar).

    Public Const REGION_PRINCIPAL As String = "MainRegion"
    Private Const REGION_LISTA As String = "ListaPedidosRegion"
    Private Const REGION_DETALLE As String = "DetallePedidoRegion"

    Private Shared _contadorActivaciones As Long

    ''' <summary>La navegación de las regiones de su pestaña (lista y detalle); la recibe al abrirse la pestaña (IConAmbitoNavegacion).</summary>
    Public Property NavegacionAmbito As IServicioNavegacion Implements IConAmbitoNavegacion.NavegacionAmbito

    Private _isActive As Boolean
    ''' <summary>Su pestaña es la seleccionada (lo pone la región, IConActivacion). Al activarse se apunta el orden.</summary>
    Public Property IsActive As Boolean Implements IConActivacion.IsActive
        Get
            Return _isActive
        End Get
        Set(value As Boolean)
            _isActive = value
            If value Then
                OrdenActivacion = Threading.Interlocked.Increment(_contadorActivaciones)
            End If
        End Set
    End Property

    ''' <summary>Cuanto mayor, más reciente fue la última vez que se activó su pestaña; 0 = nunca.</summary>
    Public Property OrdenActivacion As Long

    ''' <summary>La lista de su pestaña; Nothing si aún no se ha cargado.</summary>
    Friend ReadOnly Property ListaDeLaPestana As ListaPedidosVentaViewModel
        Get
            Return NavegacionAmbito?.ViewModelsDeLaRegion(REGION_LISTA).OfType(Of ListaPedidosVentaViewModel)().FirstOrDefault()
        End Get
    End Property

    ''' <summary>Si se puede cargar otro pedido en esta pestaña sin perder nada. Nunca lanza.</summary>
    Public ReadOnly Property EstadoCambiosPestana As EstadoCambiosPestanaPedidos
        Get
            Try
                Dim lista As ListaPedidosVentaViewModel = ListaDeLaPestana
                Dim detalles As IReadOnlyList(Of Object) = If(NavegacionAmbito?.ViewModelsDeLaRegion(REGION_DETALLE), New List(Of Object)())
                Dim estados = detalles.Select(Function(d) If(TypeOf d Is DetallePedidoViewModel,
                                                             DirectCast(d, DetallePedidoViewModel).EstadoCambiosPestana,
                                                             EstadoCambiosPestanaPedidos.NoSeSabe)).ToList()
                Return ReglaPestanaPedidosReutilizable.EstadoDeLaPestana(lista IsNot Nothing, lista IsNot Nothing AndAlso lista.EstaOcupada,
                    lista?.ListaPedidos?.ElementoSeleccionado IsNot Nothing, estados)
            Catch ex As Exception
                Return EstadoCambiosPestanaPedidos.NoSeSabe
            End Try
        End Get
    End Property

    ''' <summary>
    ''' La pestaña «Pedidos» abierta en <paramref name="navegacion"/> (MainRegion) que se reutiliza para un pedido recién grabado;
    ''' Nothing si ninguna (ReglaPestanaPedidosReutilizable.Elegir). Nunca lanza.
    ''' </summary>
    Friend Shared Function PestanaReutilizable(navegacion As IServicioNavegacion) As PedidoVentaViewModel
        Try
            If navegacion Is Nothing Then
                Return Nothing
            End If
            Dim pestanas As List(Of PedidoVentaViewModel) = navegacion.ViewModelsDeLaRegion(REGION_PRINCIPAL).OfType(Of PedidoVentaViewModel)().ToList()
            Dim elegida As Integer = ReglaPestanaPedidosReutilizable.Elegir(
                pestanas.Select(Function(p) New PestanaPedidosCandidata(p.OrdenActivacion, p.EstadoCambiosPestana)).ToList())
            Return If(elegida < 0, Nothing, pestanas(elegida))
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"[PedidoVenta] Sugerencia 1677: no se ha podido elegir pestaña: {ex.Message}")
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Intenta enseñar el pedido en una pestaña «Pedidos» ya abierta: la activa y su lista se relee y lo elige. Devuelve la carga
    ''' (para esperarla en los tests) o Nothing si no hay pestaña que reutilizar: entonces hay que abrir una nueva.
    ''' </summary>
    Friend Shared Function MostrarEnPestanaAbierta(navegacion As IServicioNavegacion, empresa As String, pedido As Integer) As Task
        Dim pestana As PedidoVentaViewModel = PestanaReutilizable(navegacion)
        Dim lista As ListaPedidosVentaViewModel = pestana?.ListaDeLaPestana
        If lista Is Nothing OrElse Not navegacion.ActivarVista(REGION_PRINCIPAL, pestana) Then
            Return Nothing
        End If
        Return MostrarSinLanzarAsync(lista, empresa, pedido)
    End Function

    Private Shared Async Function MostrarSinLanzarAsync(lista As ListaPedidosVentaViewModel, empresa As String, pedido As Integer) As Task
        Try
            Await lista.MostrarPedidoRecienGrabadoAsync(empresa, pedido)
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"[PedidoVenta] Sugerencia 1677: no se ha podido enseñar el pedido {pedido}: {ex.Message}")
        End Try
    End Function

    ''' <summary>
    ''' Sugerencia 1677: lo que llama <c>AbridorPedidos.AbrirRecienGrabado</c> tras grabar un pedido en la plantilla (nuevo, modificado
    ''' o ampliado): la pestaña
    ''' «Pedidos» abierta sin nada sin guardar, o una nueva (<see cref="CargarPedido"/>) si no la hay.
    ''' </summary>
    Public Shared Sub CargarPedidoRecienGrabado(empresa As String, pedido As Integer, resolutor As IResolutorNesto)
        Dim navegacion As IServicioNavegacion = resolutor.Resolver(Of IServicioNavegacion)()
        If MostrarEnPestanaAbierta(navegacion, empresa, pedido) Is Nothing Then
            CargarPedido(empresa, pedido, resolutor)
        End If
    End Sub
#End Region

    ' Nesto#378: el método Shared CrearPedidoAsync se ha eliminado porque llamaba a la API sin
    ' token JWT (errores sin usuario en ELMAH y 401 cuando se proteja el endpoint). Usar
    ' IPedidoVentaService.CrearPedido, que autentica y parsea los errores del API.

End Class

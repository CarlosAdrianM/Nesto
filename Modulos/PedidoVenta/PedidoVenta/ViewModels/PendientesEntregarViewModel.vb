Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports CommunityToolkit.Mvvm.ComponentModel
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared

''' <summary>
''' Nesto#552 (sugerencia 717, Manuel): «Pendientes de entregar», todas las líneas de pedido pendientes de entregar de
''' todos los almacenes. Solo lectura: filtros de almacén, producto y vendedor (los aplica la API), la barra de filtro
''' de siempre sobre lo cargado, exportar a Excel y doble clic para abrir el pedido.
''' Nesto#628: también se llega desde la ficha de producto (NavegacionPendientesEntregar) con el producto y el almacén puestos.
''' Sugerencia 1627 (Paloma, 10/12/26): casilla «Una fila por pedido» (desmarcada por defecto, la vista de líneas no cambia): la API
''' agrupa las mismas líneas por pedido; la posición se guarda por usuario (PendientesEntregarUnaFilaPorPedido) y el Excel saca la vista
''' que esté en pantalla.
''' </summary>
Public Class PendientesEntregarViewModel
    Inherits ObservableObject
    Implements IReceptorNavegacion

    Public Const TODOS_LOS_ALMACENES As String = "(Todos)"

    Private ReadOnly servicio As IPedidoVentaService
    Private ReadOnly abridorPedidos As IAbridorPedidos
    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly configuracion As IConfiguracion

    Public Sub New(servicio As IPedidoVentaService, abridorPedidos As IAbridorPedidos, dialogService As IServicioDialogos, configuracion As IConfiguracion)
        Me.servicio = servicio
        Me.abridorPedidos = abridorPedidos
        Me.dialogService = dialogService
        Me.configuracion = configuracion

        Titulo = "Pendientes de entregar"
        Almacenes = New List(Of String) From {TODOS_LOS_ALMACENES}
        Almacenes.AddRange(Constantes.Almacenes.ALMACENES_STOCK)
        Almacen = TODOS_LOS_ALMACENES
        _listaLineas = New ColeccionFiltrable() With {.SeleccionarPrimerElemento = False}
        _listaPedidos = New ColeccionFiltrable() With {.SeleccionarPrimerElemento = False}

        CargarCommand = New AsyncRelayCommand(AddressOf CargarAsync)
        ExportarExcelCommand = New AsyncRelayCommand(AddressOf ExportarExcelAsync)
        AbrirPedidoCommand = New RelayCommand(Of Object)(AddressOf AbrirPedido)
    End Sub

#Region "Propiedades"
    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            SetProperty(_titulo, value)
        End Set
    End Property

    Public Property Empresa As String = Constantes.Empresas.EMPRESA_DEFECTO

    Public ReadOnly Property Almacenes As List(Of String)

    Private _almacen As String
    Public Property Almacen As String
        Get
            Return _almacen
        End Get
        Set(value As String)
            SetProperty(_almacen, value)
        End Set
    End Property

    Private _producto As String
    Public Property Producto As String
        Get
            Return _producto
        End Get
        Set(value As String)
            SetProperty(_producto, value)
        End Set
    End Property

    Private _vendedor As String
    Public Property Vendedor As String
        Get
            Return _vendedor
        End Get
        Set(value As String)
            SetProperty(_vendedor, value)
        End Set
    End Property

    Private WithEvents _listaLineas As ColeccionFiltrable
    Public ReadOnly Property ListaLineas As ColeccionFiltrable
        Get
            Return _listaLineas
        End Get
    End Property

    Private WithEvents _listaPedidos As ColeccionFiltrable
    ''' <summary>Sugerencia 1627: la rejilla de «Una fila por pedido».</summary>
    Public ReadOnly Property ListaPedidos As ColeccionFiltrable
        Get
            Return _listaPedidos
        End Get
    End Property

    Private _unaFilaPorPedido As Boolean
    ''' <summary>
    ''' Sugerencia 1627: «Una fila por pedido». Desmarcada (por defecto) = una fila por línea, como siempre. Al cambiarla se guarda por usuario
    ''' y se vuelve a cargar la vista que corresponde.
    ''' </summary>
    Public Property UnaFilaPorPedido As Boolean
        Get
            Return _unaFilaPorPedido
        End Get
        Set(value As Boolean)
            If Not SetProperty(_unaFilaPorPedido, value) Then
                Return
            End If
            OnPropertyChanged(NameOf(VerLineas))
            OnPropertyChanged(NameOf(NumeroPedidos))
            OnPropertyChanged(NameOf(NumeroLineas))
            OnPropertyChanged(NameOf(TotalBruto))
            If _leyendoPreferencia Then
                Return
            End If
            GuardarPreferencia(value)
            If _preferenciaLeida Then
                UltimaCarga = CargarCommand.ExecuteAsync(Nothing)
            Else
                ' La ha cambiado antes de la primera carga: manda lo que ha elegido, no lo guardado
                _preferenciaLeida = True
            End If
        End Set
    End Property

    ''' <summary>La rejilla de líneas (la de siempre) se ve cuando no está marcada «Una fila por pedido».</summary>
    Public ReadOnly Property VerLineas As Boolean
        Get
            Return Not UnaFilaPorPedido
        End Get
    End Property

    ''' <summary>Para las pruebas: la última carga lanzada al cambiar la casilla.</summary>
    Friend Property UltimaCarga As Task

    Private _estaOcupado As Boolean
    Public Property EstaOcupado As Boolean
        Get
            Return _estaOcupado
        End Get
        Set(value As Boolean)
            SetProperty(_estaOcupado, value)
        End Set
    End Property

    ''' <summary>Las líneas que se ven (con el filtro de texto aplicado).</summary>
    Public ReadOnly Property LineasVisibles As IEnumerable(Of LineaPendienteEntregar)
        Get
            If ListaLineas?.Lista Is Nothing Then
                Return Enumerable.Empty(Of LineaPendienteEntregar)()
            End If
            Return ListaLineas.Lista.OfType(Of LineaPendienteEntregar)()
        End Get
    End Property

    ''' <summary>Sugerencia 1627: los pedidos que se ven (con el filtro de texto aplicado).</summary>
    Public ReadOnly Property PedidosVisibles As IEnumerable(Of PedidoPendienteEntregar)
        Get
            If ListaPedidos?.Lista Is Nothing Then
                Return Enumerable.Empty(Of PedidoPendienteEntregar)()
            End If
            Return ListaPedidos.Lista.OfType(Of PedidoPendienteEntregar)()
        End Get
    End Property

    Public ReadOnly Property NumeroPedidos As Integer
        Get
            Return If(UnaFilaPorPedido, PedidosVisibles.Count(), LineasVisibles.Select(Function(l) l.Pedido).Distinct().Count())
        End Get
    End Property

    Public ReadOnly Property NumeroLineas As Integer
        Get
            Return If(UnaFilaPorPedido, PedidosVisibles.Sum(Function(p) p.NumeroLineas), LineasVisibles.Count())
        End Get
    End Property

    Public ReadOnly Property TotalBruto As Decimal
        Get
            Return If(UnaFilaPorPedido, PedidosVisibles.Sum(Function(p) p.Bruto), LineasVisibles.Sum(Function(l) l.Bruto))
        End Get
    End Property

    ''' <summary>Abre el Excel descargado. Se sustituye en las pruebas.</summary>
    Friend Property AbrirFichero As Action(Of String) = Sub(ruta) Process.Start(New ProcessStartInfo(ruta) With {.UseShellExecute = True})
#End Region

#Region "Comandos"
    Public ReadOnly Property CargarCommand As AsyncRelayCommand
    Public ReadOnly Property ExportarExcelCommand As AsyncRelayCommand
    Public ReadOnly Property AbrirPedidoCommand As RelayCommand(Of Object)

    Private ReadOnly Property AlmacenFiltro As String
        Get
            Return If(String.IsNullOrWhiteSpace(Almacen) OrElse Almacen = TODOS_LOS_ALMACENES, Nothing, Almacen.Trim())
        End Get
    End Property

    Private Shared Function Limpio(texto As String) As String
        Return If(String.IsNullOrWhiteSpace(texto), Nothing, texto.Trim())
    End Function

    Public Async Function CargarAsync() As Task
        Try
            EstaOcupado = True
            Await LeerPreferenciaAsync()
            If UnaFilaPorPedido Then
                Dim pedidos As List(Of PedidoPendienteEntregar) = Await servicio.LeerPendientesEntregarPorPedido(Empresa, AlmacenFiltro, Limpio(Producto), Limpio(Vendedor))
                Recargar(ListaPedidos, If(pedidos, New List(Of PedidoPendienteEntregar)).Cast(Of IFiltrableItem)())
            Else
                Dim lineas As List(Of LineaPendienteEntregar) = Await servicio.LeerPendientesEntregar(Empresa, AlmacenFiltro, Limpio(Producto), Limpio(Vendedor))
                Recargar(ListaLineas, If(lineas, New List(Of LineaPendienteEntregar)).Cast(Of IFiltrableItem)())
            End If
            AvisarTotales()
        Catch ex As Exception
            dialogService.ShowError("No se han podido cargar las líneas pendientes de entregar: " & ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Function

    Private Shared Sub Recargar(lista As ColeccionFiltrable, elementos As IEnumerable(Of IFiltrableItem))
        Dim filtro As String = lista.Filtro
        lista.ListaOriginal = New ObservableCollection(Of IFiltrableItem)(elementos)
        If Not String.IsNullOrEmpty(filtro) Then
            lista.Filtro = filtro
        End If
    End Sub

    Private Sub AvisarTotales()
        OnPropertyChanged(NameOf(NumeroPedidos))
        OnPropertyChanged(NameOf(NumeroLineas))
        OnPropertyChanged(NameOf(TotalBruto))
    End Sub

    Public Async Function ExportarExcelAsync() As Task
        Try
            EstaOcupado = True
            Dim excel As Byte() = Await servicio.DescargarPendientesEntregarExcel(Empresa, AlmacenFiltro, Limpio(Producto), Limpio(Vendedor), UnaFilaPorPedido)
            Dim ruta As String = Path.Combine(Path.GetTempPath(), $"PendientesEntregar{If(UnaFilaPorPedido, "PorPedido", "")}_{Date.Now:yyyyMMdd_HHmmss}.xlsx")
            File.WriteAllBytes(ruta, excel)
            AbrirFichero.Invoke(ruta)
        Catch ex As Exception
            dialogService.ShowError("No se ha podido exportar a Excel: " & ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Function

    Private Sub AbrirPedido(arg As Object)
        Dim pedido As Integer? = NumeroPedido(arg)
        If Not pedido.HasValue Then
            pedido = NumeroPedido(If(UnaFilaPorPedido, ListaPedidos?.ElementoSeleccionado, ListaLineas?.ElementoSeleccionado))
        End If
        If Not pedido.HasValue Then
            Return
        End If
        abridorPedidos.Abrir(Empresa, pedido.Value)
    End Sub

    Private Shared Function NumeroPedido(fila As Object) As Integer?
        Dim linea = TryCast(fila, LineaPendienteEntregar)
        If linea IsNot Nothing Then
            Return linea.Pedido
        End If
        Dim pedido = TryCast(fila, PedidoPendienteEntregar)
        If pedido IsNot Nothing Then
            Return pedido.Pedido
        End If
        Return Nothing
    End Function
#End Region

#Region "Preferencia"
    Private _preferenciaLeida As Boolean
    Private _leyendoPreferencia As Boolean

    ''' <summary>Sugerencia 1627: una vez por pantalla, la posición guardada de la casilla (sin fila o si falla, desmarcada). Nunca lanza.</summary>
    Friend Async Function LeerPreferenciaAsync() As Task
        If _preferenciaLeida Then
            Return
        End If
        _preferenciaLeida = True
        Try
            _leyendoPreferencia = True
            UnaFilaPorPedido = Parametros.EsSi(Await configuracion.leerParametro(Empresa, Parametros.Claves.PendientesEntregarUnaFilaPorPedido))
        Catch
            UnaFilaPorPedido = False
        Finally
            _leyendoPreferencia = False
        End Try
    End Function

    Private Async Sub GuardarPreferencia(valor As Boolean)
        Try
            Await configuracion.GuardarParametro(Empresa, Parametros.Claves.PendientesEntregarUnaFilaPorPedido, If(valor, "1", "0"))
        Catch
            ' Es una preferencia: si no se guarda, la próxima vez sale como estaba
        End Try
    End Sub
#End Region

    ''' <summary>
    ''' Nesto#628: la ficha de producto abre la pantalla con el producto y el almacén puestos (los filtros se pueden cambiar
    ''' después). Sin parámetros (el menú) no toca nada: carga el Loaded de la vista. Se carga por CargarCommand para que
    ''' el Loaded de una vista recién abierta no vuelva a pedirlo mientras tanto (el comando no admite dos a la vez).
    ''' </summary>
    Public Async Sub AlLlegar(parametros As ParametrosNavegacion) Implements IReceptorNavegacion.AlLlegar
        If parametros Is Nothing OrElse
            Not (parametros.ContainsKey(NavegacionPendientesEntregar.PARAMETRO_PRODUCTO) OrElse parametros.ContainsKey(NavegacionPendientesEntregar.PARAMETRO_ALMACEN)) Then
            Return
        End If
        Producto = Limpio(parametros.GetValue(Of String)(NavegacionPendientesEntregar.PARAMETRO_PRODUCTO))
        Dim almacenRecibido = Limpio(parametros.GetValue(Of String)(NavegacionPendientesEntregar.PARAMETRO_ALMACEN))
        Almacen = If(almacenRecibido Is Nothing, TODOS_LOS_ALMACENES,
                     If(Almacenes.FirstOrDefault(Function(a) String.Equals(a, almacenRecibido, StringComparison.OrdinalIgnoreCase)), almacenRecibido))
        ' Lo que hubiera de otra búsqueda (filtro de texto y vendedor) no debe esconder lo que se viene a ver
        Vendedor = Nothing
        ListaLineas.Reiniciar()
        ListaLineas.Filtro = Nothing
        ListaPedidos.Reiniciar()
        ListaPedidos.Filtro = Nothing
        Await CargarCommand.ExecuteAsync(Nothing)
    End Sub

    Private Sub ListaLineas_PropertyChanged(sender As Object, e As PropertyChangedEventArgs) Handles _listaLineas.PropertyChanged
        If e.PropertyName = NameOf(ColeccionFiltrable.Lista) Then
            AvisarTotales()
        End If
    End Sub

    Private Sub ListaPedidos_PropertyChanged(sender As Object, e As PropertyChangedEventArgs) Handles _listaPedidos.PropertyChanged
        If e.PropertyName = NameOf(ColeccionFiltrable.Lista) Then
            AvisarTotales()
        End If
    End Sub
End Class

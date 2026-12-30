Imports System.Collections.ObjectModel
Imports System.Collections.Specialized
Imports System.ComponentModel
Imports System.Windows
Imports System.Windows.Input
Imports System.Windows.Controls
Imports System.Windows.Data
Imports CommunityToolkit.Mvvm.ComponentModel
Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Models.Nesto.Models
Imports ControlesUsuario.Dialogs
Imports Nesto.Contratos
Imports System.IO
Imports System.Text
Imports Nesto.Infrastructure.Shared
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models.Alquileres

Public Class AlquileresViewModel
    Inherits ObservableObject

    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly configuracion As IConfiguracion
    ' Nesto#340 Fase 1C: la lectura de productos, detalle y el grid principal ya no usan EF, sino el API.
    Private ReadOnly _productosAlquilerService As IProductosAlquilerService
    ' Nesto#340 Fase 1C.3: dirty flag que sustituye a DbContext.ChangeTracker.HasChanges().
    Private _hayCambios As Boolean

    ' Nesto#490 (4C.5, tramo 3b): la autenticación llega por el constructor, en vez de pedírsela al IUnityContainer.
    Public Sub New(dialogService As IServicioDialogos, configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion)
        If DesignerProperties.GetIsInDesignMode(New DependencyObject()) Then
            Return
        End If
        Me.dialogService = dialogService
        Me.configuracion = configuracion
        _productosAlquilerService = New ProductosAlquilerService(configuracion, servicioAutenticacion)
        Inicializar()
    End Sub

    ' Constructor para tests: permite inyectar un IProductosAlquilerService fake. Es Friend (InternalsVisibleTo
    ' "ViewModels.Tests") para que el contenedor no tenga que elegir entre dos constructores públicos de 3 parámetros.
    Friend Sub New(dialogService As IServicioDialogos, configuracion As IConfiguracion, productosAlquilerService As IProductosAlquilerService)
        Me.dialogService = dialogService
        Me.configuracion = configuracion
        _productosAlquilerService = productosAlquilerService
        Inicializar()
    End Sub

    Private Sub Inicializar()
        bultos = 2

        ' Comandos Prism
        cmdIntercambiarNumeroSerie = New RelayCommand(Of Object)(AddressOf OnIntercambiarNumeroSerie, AddressOf CanIntercambiarNumeroSerie)
        cmdInicializarAlquiler = New RelayCommand(Of Object)(AddressOf OnInicializarAlquiler, AddressOf CanInicializarAlquiler)

        Titulo = "Alquileres"

        ' La lectura es asíncrona (API); se lanza fire-and-forget desde el constructor.
        CargarProductosAlquilerAsync(seleccionarUltimo:=False)
    End Sub

    ' Nesto#340 Fase 1C.1: sustituye la lectura EF DbContext.prdProductosAlquilerLista.
    ' Es Function As Task (no Sub) para que los tests puedan await; los call sites de
    ' fire-and-forget la invocan como sentencia y la excepción queda capturada aquí dentro.
    Public Async Function CargarProductosAlquilerAsync(seleccionarUltimo As Boolean) As Task
        Try
            Dim productos = Await _productosAlquilerService.LeerProductosAlquiler()
            colProductosAlquilerLista = New ObservableCollection(Of ProductoAlquilerModel)(productos)
            If seleccionarUltimo Then
                ProductoSeleccionado = colProductosAlquilerLista.LastOrDefault
            End If
        Catch ex As Exception
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    ' Nesto#340 Fase 1C.2: carga los movimientos del alquiler desde el API (pestaña Movimientos).
    ' Fire-and-forget desde el setter de PestañaSeleccionada; la excepción se captura aquí.
    Public Async Function CargarMovimientosAsync(empresa As String, pedido As Integer) As Task
        Try
            Dim movimientos = Await _productosAlquilerService.LeerMovimientosAlquiler(empresa, pedido)
            colMovimientos = New ObservableCollection(Of MovimientoAlquilerModel)(movimientos)
        Catch ex As Exception
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    ' Nesto#340 Fase 1C.2: carga las compras del alquiler desde el API (pestaña Compra).
    ' Fire-and-forget desde el setter de PestañaSeleccionada; la excepción se captura aquí.
    Public Async Function CargarCompraAsync(producto As String, numSerie As String) As Task
        Try
            Dim compras = Await _productosAlquilerService.LeerComprasAlquiler(producto, numSerie)
            colCompra = New ObservableCollection(Of CompraAlquilerModel)(compras)
        Catch ex As Exception
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    ' Nesto#340 Fase 1C.2: carga el extracto del inmovilizado desde el API (pestaña Inmovilizados).
    ' Fire-and-forget desde el setter de PestañaSeleccionada; la excepción se captura aquí.
    Public Async Function CargarInmovilizadosAsync(empresa As String, numero As String) As Task
        Try
            Dim inmovilizados = Await _productosAlquilerService.LeerInmovilizadosAlquiler(empresa, numero)
            colExtractoInmovilizado = New ObservableCollection(Of ExtractoInmovilizadoModel)(inmovilizados)
        Catch ex As Exception
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    ' Nesto#340 Fase 1C.3: carga el grid principal (cabeceras del producto) desde el API.
    ' Sustituye la lectura EF DbContext.CabAlquileres del setter ProductoSeleccionado.
    Public Async Function CargarCabecerasAsync(empresa As String, producto As String) As Task
        Try
            Dim cabeceras = Await _productosAlquilerService.LeerCabecerasAlquiler(empresa, producto)
            AlquileresCollection = New ObservableCollection(Of AlquilerModel)(cabeceras)
            SuscribirCambios(AlquileresCollection)
            _hayCambios = False
            mensajeError = ""
            ' NestoAPI#913: la rejilla ya está; los avisos llegan después, sin esperarlos.
            _cargaAvisos = CargarAvisosAsync(producto, Nothing)
        Catch ex As Exception
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    ' Novedad 1181: todos los alquileres del cliente, de cualquier producto. Es solo consulta:
    ' el guardado de la API reconcilia el producto entero (borra lo que no viene en la lista), así
    ' que con una lista de un cliente no se puede guardar, añadir, borrar ni intercambiar.
    Public Async Function BuscarAlquileresClienteAsync() As Task
        Dim cliente As String = ClienteBuscado?.Trim()
        If String.IsNullOrEmpty(cliente) Then
            Return
        End If

        ' Quitamos el equipo elegido (su setter vacía las pestañas) y entramos en modo consulta.
        ProductoSeleccionado = Nothing
        LineaSeleccionada = Nothing
        ModoPorCliente = True
        AlquileresCollection = New ObservableCollection(Of AlquilerModel)
        _hayCambios = False
        mensajeError = ""
        AvisoBusquedaCliente = $"Buscando los alquileres del cliente {cliente}…"

        Try
            Dim cabeceras = Await _productosAlquilerService.LeerCabecerasAlquilerPorCliente(EMPRESA_POR_DEFECTO, cliente)
            ' Si mientras tanto ha elegido un equipo, esta respuesta ya no vale.
            If Not ModoPorCliente Then
                Return
            End If
            AlquileresCollection = New ObservableCollection(Of AlquilerModel)(If(cabeceras, New List(Of AlquilerModel)))
            _hayCambios = False
            _cargaAvisos = CargarAvisosAsync(Nothing, cliente)
            If AlquileresCollection.Count = 0 Then
                AvisoBusquedaCliente = $"El cliente {cliente} no tiene ningún alquiler."
            Else
                AvisoBusquedaCliente = $"Alquileres del cliente {cliente} ({AlquileresCollection.Count}). Solo consulta: para modificarlos, elija el equipo en la tabla de la derecha."
            End If
        Catch ex As Exception
            AvisoBusquedaCliente = ""
            mensajeError = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
        End Try
    End Function

    Private Const EMPRESA_POR_DEFECTO As String = "1"

    Private Sub NotificarComandosEdicion()
        cmdIntercambiarNumeroSerie?.NotifyCanExecuteChanged()
        TryCast(_cmdGuardar, RelayCommand(Of Object))?.NotifyCanExecuteChanged()
        TryCast(_cmdAñadir, RelayCommand(Of Object))?.NotifyCanExecuteChanged()
        TryCast(_cmdBorrar, RelayCommand(Of Object))?.NotifyCanExecuteChanged()
    End Sub

    ' Nesto#340 Fase 1C.3: vigila ediciones (PropertyChanged) y altas/bajas (CollectionChanged) para
    ' marcar cambios pendientes, sustituyendo el seguimiento que hacía el ChangeTracker de EF.
    Private Sub SuscribirCambios(coleccion As ObservableCollection(Of AlquilerModel))
        AddHandler coleccion.CollectionChanged, AddressOf OnCabecerasCollectionChanged
        For Each item In coleccion
            AddHandler item.PropertyChanged, AddressOf OnCabeceraPropertyChanged
        Next
    End Sub

    Private Sub OnCabecerasCollectionChanged(sender As Object, e As NotifyCollectionChangedEventArgs)
        If e.NewItems IsNot Nothing Then
            For Each item As AlquilerModel In e.NewItems
                AddHandler item.PropertyChanged, AddressOf OnCabeceraPropertyChanged
            Next
        End If
        _hayCambios = True
    End Sub

    Private Sub OnCabeceraPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
        If AlquilerModel.EsCambioDelRegistro(e.PropertyName) Then
            _hayCambios = True
        End If
    End Sub

    ' NestoAPI#913 (30/12/26): los avisos de los registros de la rejilla (los tests esperan esta tarea).
    Friend _cargaAvisos As Task = Task.CompletedTask

    ''' <summary>
    ''' Lee los avisos y los pone en sus filas. Nunca lanza ni toca la rejilla si falla (una API anterior, sin permiso): se dice en
    ''' TextoAvisos. Si mientras tanto se ha cargado otra relación, no se usa.
    ''' </summary>
    Private Async Function CargarAvisosAsync(producto As String, cliente As String) As Task
        Dim coleccion = AlquileresCollection
        SoloConAviso = False
        RegistrosConAviso = 0
        TextoAvisos = ""
        If coleccion Is Nothing OrElse coleccion.Count = 0 Then
            Return
        End If
        Dim avisos As List(Of AvisosRegistroModel)
        Try
            avisos = Await _productosAlquilerService.LeerAvisosAparatos(producto, cliente)
        Catch ex As Exception
            If coleccion Is AlquileresCollection Then
                TextoAvisos = "No se han podido leer los avisos de los aparatos."
            End If
            Return
        End Try
        If coleccion IsNot AlquileresCollection OrElse avisos Is Nothing Then
            Return
        End If
        For Each fila In coleccion.Where(Function(a) a.Número <> 0)
            fila.PonerAvisos(avisos.FirstOrDefault(Function(a) a.Registro = fila.Número AndAlso a.Empresa?.Trim() = fila.Empresa?.Trim()))
        Next
        RegistrosConAviso = coleccion.Where(Function(a) a.TieneAviso).Count()
        TextoAvisos = If(RegistrosConAviso = 0, "", If(RegistrosConAviso = 1, "1 registro con aviso", $"{RegistrosConAviso} registros con aviso"))
    End Function

    ''' <summary>
    ''' NestoAPI#913 (30/12/26): «Pasar a inmovilizado» ha enlazado ese registro: se pone el número en la fila sin marcarla como cambio (ya
    ''' está guardado), para que un «Guardar Cambios» posterior no lo borre, y se vuelven a leer los avisos.
    ''' </summary>
    Public Sub PonerInmovilizadoEnRegistro(registro As Integer, inmovilizado As String)
        Dim fila = AlquileresCollection?.FirstOrDefault(Function(a) a.Número = registro)
        If fila Is Nothing Then
            Return
        End If
        Dim habiaCambios As Boolean = _hayCambios
        fila.Inmovilizado = inmovilizado
        _hayCambios = habiaCambios
        _cargaAvisos = CargarAvisosAsync(If(ModoPorCliente, Nothing, ProductoActual()), If(ModoPorCliente, ClienteBuscado, Nothing))
    End Sub

    Private _cargaCabeceras As Task = Task.CompletedTask

    ''' <summary>
    ''' NestoAPI#913 (corte 1): desde la pestaña «Descuadres», ir al registro de ese producto y nº de serie: se elige el producto en la
    ''' lista (si no lo estaba), se espera a que cargue la relación y se elige la fila. No se mueve si hay cambios sin guardar. Devuelve
    ''' si ha llegado; si no, lo dice en mensajeError.
    ''' </summary>
    Public Async Function IrAlRegistroAsync(producto As String, numeroSerie As String) As Task(Of Boolean)
        If _hayCambios Then
            mensajeError = "Hay cambios sin guardar en la relación: guárdelos antes de ir a otro aparato."
            Return False
        End If
        Dim referencia As String = producto?.Trim()
        Dim serie As String = numeroSerie?.Trim()
        Dim elegido As ProductoAlquilerModel = colProductosAlquilerLista?.FirstOrDefault(
            Function(p) String.Equals(p.Numero?.Trim(), referencia, StringComparison.OrdinalIgnoreCase))
        If elegido Is Nothing Then
            mensajeError = $"El {referencia} no está en la lista de productos de alquiler: su registro no se puede abrir aquí."
            Return False
        End If
        If ProductoSeleccionado IsNot elegido OrElse ModoPorCliente Then
            ProductoSeleccionado = elegido
        End If
        Await _cargaCabeceras
        SoloConAviso = False
        Dim fila As AlquilerModel = AlquileresCollection?.FirstOrDefault(
            Function(a) String.Equals(a.NumeroSerie?.Trim(), serie, StringComparison.OrdinalIgnoreCase))
        If fila Is Nothing Then
            mensajeError = $"El {referencia} con nº de serie {serie} no tiene registro en la relación."
            Return False
        End If
        LineaSeleccionada = fila
        mensajeError = ""
        Return True
    End Function

    ' Empresa/producto del grid actual (todas las filas comparten producto = el seleccionado).
    Private Function EmpresaActual() As String
        Return If(ProductoSeleccionado?.Empresa, If(LineaSeleccionada?.Empresa, "1"))
    End Function

    Private Function ProductoActual() As String
        Return If(ProductoSeleccionado?.Numero, LineaSeleccionada?.Producto)
    End Function


#Region "Datos Publicados"

    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            SetProperty(_titulo, value)
        End Set
    End Property

    Private _AlquileresCollection As ObservableCollection(Of AlquilerModel)
    Public Property AlquileresCollection() As ObservableCollection(Of AlquilerModel)
        Get
            Return _AlquileresCollection
        End Get
        Set(value As ObservableCollection(Of AlquilerModel))
            SetProperty(_AlquileresCollection, value)
        End Set
    End Property

    Private _LineaSeleccionada As AlquilerModel
    Public Property LineaSeleccionada As AlquilerModel
        Get
            Return _LineaSeleccionada
        End Get
        Set(value As AlquilerModel)
            SetProperty(_LineaSeleccionada, value)
            cmdIntercambiarNumeroSerie.NotifyCanExecuteChanged()
            cmdInicializarAlquiler.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _colExtractoInmovilizado As ObservableCollection(Of ExtractoInmovilizadoModel)
    Public Property colExtractoInmovilizado() As ObservableCollection(Of ExtractoInmovilizadoModel)
        Get
            Return _colExtractoInmovilizado
        End Get
        Set(value As ObservableCollection(Of ExtractoInmovilizadoModel))
            SetProperty(_colExtractoInmovilizado, value)
        End Set
    End Property

    Private _PestañaSeleccionada As TabItem
    Public Property PestañaSeleccionada As TabItem
        Get
            Return _PestañaSeleccionada
        End Get
        Set(value As TabItem)
            If LineaSeleccionada IsNot Nothing Then
                If value.Name = "tabInmovilizados" Then
                    ' Nesto#340 Fase 1C.2: la lectura EF se sustituye por el API (carga asíncrona).
                    If Not String.IsNullOrEmpty(LineaSeleccionada.Inmovilizado) Then
                        CargarInmovilizadosAsync(LineaSeleccionada.Empresa, LineaSeleccionada.Inmovilizado)
                    Else
                        colExtractoInmovilizado = New ObservableCollection(Of ExtractoInmovilizadoModel)
                    End If
                ElseIf value.Name = "tabMovimientos" Then
                    ' Nesto#340 Fase 1C.2: la lectura EF se sustituye por el API (carga asíncrona).
                    If LineaSeleccionada.CabPedidoVta.HasValue Then
                        CargarMovimientosAsync(LineaSeleccionada.Empresa, LineaSeleccionada.CabPedidoVta.Value)
                    Else
                        colMovimientos = New ObservableCollection(Of MovimientoAlquilerModel)
                    End If
                ElseIf value.Name = "tabCompra" Then
                    ' Nesto#340 Fase 1C.2: la lectura EF se sustituye por el API (carga asíncrona).
                    If Not String.IsNullOrEmpty(LineaSeleccionada.Producto) AndAlso Not String.IsNullOrEmpty(LineaSeleccionada.NumeroSerie) Then
                        CargarCompraAsync(LineaSeleccionada.Producto, LineaSeleccionada.NumeroSerie)
                    Else
                        colCompra = New ObservableCollection(Of CompraAlquilerModel)
                    End If
                End If
            End If
            SetProperty(_PestañaSeleccionada, value)
        End Set
    End Property

    ' Nesto#340 Fase 1C.2: los movimientos se leen del API (POCO), ya no de la entidad EF LinPedidoVta.
    Private _colMovimientos As ObservableCollection(Of MovimientoAlquilerModel)
    Public Property colMovimientos As ObservableCollection(Of MovimientoAlquilerModel)
        Get
            Return _colMovimientos
        End Get
        Set(value As ObservableCollection(Of MovimientoAlquilerModel))
            SetProperty(_colMovimientos, value)
        End Set
    End Property

    Private _colProductosAlquilerLista As ObservableCollection(Of ProductoAlquilerModel)
    Public Property colProductosAlquilerLista As ObservableCollection(Of ProductoAlquilerModel)
        Get
            Return _colProductosAlquilerLista
        End Get
        Set(value As ObservableCollection(Of ProductoAlquilerModel))
            SetProperty(_colProductosAlquilerLista, value)
        End Set
    End Property

    Private _ProductoSeleccionado As ProductoAlquilerModel
    Public Property ProductoSeleccionado As ProductoAlquilerModel
        Get
            Return _ProductoSeleccionado
        End Get
        Set(value As ProductoAlquilerModel)
            SetProperty(_ProductoSeleccionado, value)
            If Not IsNothing(ProductoSeleccionado) Then
                ' Novedad 1181: elegir un equipo vuelve al modo normal (editable).
                ModoPorCliente = False
                AvisoBusquedaCliente = ""
                ' Nesto#340 Fase 1C.3: el grid se carga del API (carga asíncrona) en vez de EF.
                ' NestoAPI#913: se guarda la carga para que «ir al registro» pueda esperarla.
                _cargaCabeceras = CargarCabecerasAsync(ProductoSeleccionado.Empresa, ProductoSeleccionado.Numero)
            End If

            colExtractoInmovilizado = Nothing
            colMovimientos = Nothing
        End Set
    End Property

    ' Nesto#340 Fase 1C.2: las compras se leen del API (POCO), ya no de la entidad EF LinPedidoCmp.
    Private _colCompra As ObservableCollection(Of CompraAlquilerModel)
    Public Property colCompra As ObservableCollection(Of CompraAlquilerModel)
        Get
            Return _colCompra
        End Get
        Set(value As ObservableCollection(Of CompraAlquilerModel))
            SetProperty(_colCompra, value)
        End Set
    End Property

    Private _mensajeError As String
    Public Property mensajeError As String
        Get
            Return _mensajeError
        End Get
        Set(value As String)
            SetProperty(_mensajeError, value)
        End Set
    End Property

    Private _bultos As Integer
    Public Property bultos As Integer
        Get
            Return _bultos
        End Get
        Set(value As Integer)
            SetProperty(_bultos, value)
        End Set
    End Property

    ' Novedad 1181: número de cliente del buscador «Buscar alquileres del cliente».
    Private _clienteBuscado As String
    Public Property ClienteBuscado As String
        Get
            Return _clienteBuscado
        End Get
        Set(value As String)
            SetProperty(_clienteBuscado, value)
            TryCast(_cmdBuscarAlquileresCliente, RelayCommand(Of Object))?.NotifyCanExecuteChanged()
        End Set
    End Property

    ' Novedad 1181: la rejilla muestra los alquileres de un cliente (de varios productos): solo consulta.
    Private _modoPorCliente As Boolean
    Public Property ModoPorCliente As Boolean
        Get
            Return _modoPorCliente
        End Get
        Private Set(value As Boolean)
            If SetProperty(_modoPorCliente, value) Then
                NotificarComandosEdicion()
            End If
        End Set
    End Property

    ' NestoAPI#913 (30/12/26): cuántos registros de la rejilla tienen algún aviso, y el filtro que se pone al pulsar el contador.
    Private _registrosConAviso As Integer
    Public Property RegistrosConAviso As Integer
        Get
            Return _registrosConAviso
        End Get
        Private Set(value As Integer)
            If SetProperty(_registrosConAviso, value) Then
                OnPropertyChanged(NameOf(HayAvisos))
            End If
        End Set
    End Property

    Public ReadOnly Property HayAvisos As Boolean
        Get
            Return RegistrosConAviso > 0
        End Get
    End Property

    Private _textoAvisos As String
    Public Property TextoAvisos As String
        Get
            Return _textoAvisos
        End Get
        Private Set(value As String)
            SetProperty(_textoAvisos, value)
        End Set
    End Property

    Private _soloConAviso As Boolean
    ''' <summary>Solo se esconden filas en la rejilla: AlquileresCollection sigue entera (es lo que se guarda).</summary>
    Public Property SoloConAviso As Boolean
        Get
            Return _soloConAviso
        End Get
        Set(value As Boolean)
            If SetProperty(_soloConAviso, value) AndAlso AlquileresCollection IsNot Nothing Then
                Dim vista As ICollectionView = CollectionViewSource.GetDefaultView(AlquileresCollection)
                If value Then
                    vista.Filter = Function(fila) DirectCast(fila, AlquilerModel).TieneAviso
                Else
                    vista.Filter = Nothing
                End If
            End If
        End Set
    End Property

    Private _avisoBusquedaCliente As String
    Public Property AvisoBusquedaCliente As String
        Get
            Return _avisoBusquedaCliente
        End Get
        Private Set(value As String)
            SetProperty(_avisoBusquedaCliente, value)
        End Set
    End Property

    Private _numeroSerieIntercambiar As String
    Public Property numeroSerieIntercambiar() As String
        Get
            Return _numeroSerieIntercambiar
        End Get
        Set(ByVal value As String)
            SetProperty(_numeroSerieIntercambiar, value)
            cmdIntercambiarNumeroSerie.NotifyCanExecuteChanged()
        End Set
    End Property


#End Region

#Region "Comandos"
    Private _cmdGuardar As ICommand
    Public ReadOnly Property cmdGuardar() As ICommand
        Get
            If _cmdGuardar Is Nothing Then
                _cmdGuardar = ComandosReevaluables.Crear(AddressOf Guardar, AddressOf CanGuardar)
            End If
            Return _cmdGuardar
        End Get
    End Property
    Private Function CanGuardar(ByVal param As Object) As Boolean
        Return _hayCambios AndAlso Not ModoPorCliente
    End Function
    Private Async Sub Guardar(ByVal param As Object)
        Try
            Dim producto As String = ProductoActual()
            If String.IsNullOrEmpty(producto) OrElse AlquileresCollection Is Nothing Then
                Return
            End If

            ' Nesto#340 Fase 1C.3: la API reconcilia altas/ediciones/bajas; sustituye SaveChanges.
            Await _productosAlquilerService.GuardarCabecerasAlquiler(EmpresaActual(), producto, AlquileresCollection.ToList())

            ' Recargamos la lista de productos (StockAlquileres cambia) manteniendo la selección,
            ' lo que recarga las cabeceras del producto con los Números asignados a las altas.
            Dim numeroActual As String = producto
            Await CargarProductosAlquilerAsync(seleccionarUltimo:=False)
            ProductoSeleccionado = colProductosAlquilerLista?.FirstOrDefault(Function(p) p.Numero = numeroActual)
            mensajeError = ""
        Catch ex As Exception
            If Not IsNothing(ex.InnerException) Then
                mensajeError = ex.InnerException.Message
            Else
                mensajeError = ex.ToString
            End If
        End Try
    End Sub

    Private _cmdAñadir As ICommand
    Public ReadOnly Property cmdAñadir() As ICommand
        Get
            If _cmdAñadir Is Nothing Then
                _cmdAñadir = ComandosReevaluables.Crear(AddressOf Añadir, AddressOf CanAñadir)
            End If
            Return _cmdAñadir
        End Get
    End Property
    Private Function CanAñadir(ByVal param As Object) As Boolean
        Return Not ModoPorCliente
    End Function
    Private Sub Añadir(ByVal param As Object)
        Dim alqui As New AlquilerModel
        alqui.Empresa = "1"
        If ProductoSeleccionado IsNot Nothing Then
            alqui.Producto = ProductoSeleccionado.Numero
        ElseIf LineaSeleccionada IsNot Nothing Then
            alqui.Producto = LineaSeleccionada.Producto
        End If
        If AlquileresCollection Is Nothing Then
            AlquileresCollection = New ObservableCollection(Of AlquilerModel)
            SuscribirCambios(AlquileresCollection)
        End If
        SoloConAviso = False ' si no, la fila nueva no se vería
        ' El alta es Número = 0; la BD le asigna el Número al guardar (identity).
        AlquileresCollection.Add(alqui)
    End Sub

    Private _cmdBuscarAlquileresCliente As ICommand
    Public ReadOnly Property cmdBuscarAlquileresCliente() As ICommand
        Get
            If _cmdBuscarAlquileresCliente Is Nothing Then
                _cmdBuscarAlquileresCliente = ComandosReevaluables.Crear(AddressOf BuscarAlquileresCliente, AddressOf CanBuscarAlquileresCliente)
            End If
            Return _cmdBuscarAlquileresCliente
        End Get
    End Property
    Private Function CanBuscarAlquileresCliente(ByVal param As Object) As Boolean
        Return Not String.IsNullOrWhiteSpace(ClienteBuscado)
    End Function
    Private Async Sub BuscarAlquileresCliente(ByVal param As Object)
        ' La excepción se captura dentro de BuscarAlquileresClienteAsync.
        Await BuscarAlquileresClienteAsync()
    End Sub

    Private _cmdBorrar As ICommand
    Public ReadOnly Property cmdBorrar() As ICommand
        Get
            If _cmdBorrar Is Nothing Then
                _cmdBorrar = ComandosReevaluables.Crear(AddressOf Borrar, AddressOf canBorrar)
            End If
            Return _cmdBorrar
        End Get
    End Property
    Private Function canBorrar(ByVal param As Object) As Boolean
        Return LineaSeleccionada IsNot Nothing AndAlso Not ModoPorCliente
    End Function
    Private Sub Borrar(ByVal param As Object)
        If LineaSeleccionada Is Nothing OrElse AlquileresCollection Is Nothing Then
            Return
        End If
        ' La baja se persiste al guardar (la API reconcilia lo que ya no viene en la lista).
        AlquileresCollection.Remove(LineaSeleccionada)
    End Sub

    Private _cmdUpdNumeroSerie As ICommand
    Public ReadOnly Property cmdUpdNumeroSerie() As ICommand
        Get
            If _cmdUpdNumeroSerie Is Nothing Then
                _cmdUpdNumeroSerie = ComandosReevaluables.Crear(AddressOf UpdNumeroSerie, AddressOf canUpdNumeroSerie)
            End If
            Return _cmdUpdNumeroSerie
        End Get
    End Property
    Private Function canUpdNumeroSerie(ByVal param As Object) As Boolean
        Return True
    End Function
    Private Sub UpdNumeroSerie(ByVal param As Object)
        MessageBox.Show("Pasa")
    End Sub

    Private _cmdImprimirEtiquetaMaquina As ICommand
    Public ReadOnly Property cmdImprimirEtiquetaMaquina() As ICommand
        Get
            If _cmdImprimirEtiquetaMaquina Is Nothing Then
                _cmdImprimirEtiquetaMaquina = ComandosReevaluables.Crear(AddressOf ImprimirEtiquetaMaquina, AddressOf canImprimirEtiquetaMaquina)
            End If
            Return _cmdImprimirEtiquetaMaquina
        End Get
    End Property
    Private Function canImprimirEtiquetaMaquina(ByVal param As Object) As Boolean
        Return LineaSeleccionada IsNot Nothing
    End Function
    Private Async Sub ImprimirEtiquetaMaquina(ByVal param As Object)

        Dim puerto As String = Await configuracion.leerParametro(LineaSeleccionada.Empresa, Parametros.Claves.ImpresoraCodBarras)

        'Dim objFSO
        'Dim objStream
        'objFSO = CreateObject("Scripting.FileSystemObject")
        'objStream = objFSO.CreateTextFile(puerto) 'Puerto al cual se envía la impresión  

        Try
            Dim builder As New StringBuilder
            builder.AppendLine("I8,A,034")
            builder.AppendLine("N")
            builder.AppendLine("A50,500,3,4,3,2,N,""  UnióN LáseR""")
            builder.AppendLine("A140,500,3,4,1,1,R,""     Aparatología Estética     """)
            builder.AppendLine("A190,10,0,5,1,1,N,""" + If(ProductoSeleccionado?.Nombre, If(LineaSeleccionada.NombreProducto, "")).Trim + """")
            builder.AppendLine("A190,190,0,3,1,1,N,""N/S: " + LineaSeleccionada.NumeroSerie + """")
            builder.AppendLine("B190,90,0,3,2,7,70,N,""" + LineaSeleccionada.NumeroSerie + """")
            builder.AppendLine("A190,250,0,3,1,1,N,""Fecha Etiquetado: " + Now.ToShortDateString + """")
            builder.AppendLine("A190,300,0,3,1,1,N,""Revisada por: """)
            builder.AppendLine("A190,400,0,3,1,1,N,""Observaciones: """)
            builder.AppendLine("P1")
            builder.AppendLine("")
            ' NestoAPI#847: con un reintento y, si no sale, aviso al usuario y a ELMAH.
            Dim unused = Await EnviadorEtiquetasImpresora.Predeterminado(dialogService).EnviarAsync(puerto, builder.ToString, "AlquileresViewModel.ImprimirEtiqueta")
        Catch ex As Exception
            mensajeError = ex.InnerException.Message
            dialogService.ShowError(mensajeError)
            'Finally
            '    objStream.Close()
            '    objFSO = Nothing
            '    objStream = Nothing
        End Try
    End Sub

    Private _cmdImprimirEtiquetaPedido As ICommand
    Public ReadOnly Property cmdImprimirEtiquetaPedido() As ICommand
        Get
            If _cmdImprimirEtiquetaPedido Is Nothing Then
                _cmdImprimirEtiquetaPedido = ComandosReevaluables.Crear(AddressOf ImprimirEtiquetaPedido, AddressOf canImprimirEtiquetaPedido)
            End If
            Return _cmdImprimirEtiquetaPedido
        End Get
    End Property
    Private Function canImprimirEtiquetaPedido(ByVal param As Object) As Boolean
        Return LineaSeleccionada IsNot Nothing AndAlso LineaSeleccionada.CabPedidoVta IsNot Nothing
    End Function
    Private Async Sub ImprimirEtiquetaPedido(ByVal param As Object)

        Dim puerto As String = Await configuracion.leerParametro(LineaSeleccionada.Empresa, Parametros.Claves.ImpresoraAgencia)

        'Dim objFSO
        'Dim objStream
        'objFSO = CreateObject("Scripting.FileSystemObject")
        'objStream = objFSO.CreateTextFile(puerto) 'Puerto al cual se envía la impresión  
        Dim i As Integer

        Try
            Dim builder As New StringBuilder
            ' NestoAPI#874: con Dirección 2 (piso, rótulo, nave) va en la segunda línea y la provincia sube con la población
            Dim lineasDireccion = AlquilerModel.LineasDireccionEtiqueta(LineaSeleccionada.DireccionCliente, LineaSeleccionada.Direccion2Cliente,
                                                                          LineaSeleccionada.CodPostalCliente, LineaSeleccionada.PoblacionCliente, LineaSeleccionada.ProvinciaCliente)
            For i = 1 To bultos
                builder.AppendLine("I8,A,034")
                builder.AppendLine("N")
                builder.AppendLine("A50,500,3,4,3,2,N,""  UnióN LáseR""")
                builder.AppendLine("A140,500,3,4,1,1,R,""     Aparatología Estética     """)
                builder.AppendLine("A190,10,0,4,1,1,N,""" + If(LineaSeleccionada.NombreCliente, "").Trim + """")
                builder.AppendLine("A190,60,0,4,1,1,N,""" + lineasDireccion(0) + """")
                builder.AppendLine("A190,110,0,4,1,1,N,""" + lineasDireccion(1) + """")
                builder.AppendLine("A190,160,0,4,1,1,N,""" + lineasDireccion(2) + "")
                builder.AppendLine("A190,210,0,4,1,1,N,""Bulto: " + i.ToString + "/" + bultos.ToString + "")
                builder.AppendLine("B190,260,0,3,2,7,70,N,""" + LineaSeleccionada.CabPedidoVta.ToString + """")
                builder.AppendLine("P1")
                builder.AppendLine("")
            Next
            ' NestoAPI#847: con un reintento y, si no sale, aviso al usuario y a ELMAH.
            Dim unused = Await EnviadorEtiquetasImpresora.Predeterminado(dialogService).EnviarAsync(puerto, builder.ToString, "AlquileresViewModel.ImprimirEtiqueta")
        Catch ex As Exception
            mensajeError = ex.InnerException.Message
            'Finally
            '    objStream.Close()
            '    objFSO = Nothing
            '    objStream = Nothing
        End Try
    End Sub

    Private _cmdIntercambiarNumeroSerie As RelayCommand(Of Object)
    Public Property cmdIntercambiarNumeroSerie As RelayCommand(Of Object)
        Get
            Return _cmdIntercambiarNumeroSerie
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdIntercambiarNumeroSerie = value
        End Set
    End Property
    Private Function CanIntercambiarNumeroSerie(arg As Object) As Boolean
        Return Not ModoPorCliente AndAlso Not IsNothing(LineaSeleccionada) AndAlso Not IsNothing(numeroSerieIntercambiar) AndAlso numeroSerieIntercambiar.Trim.Length > 0
    End Function
    Private Async Sub OnIntercambiarNumeroSerie(arg As Object)
        Dim alquiler As AlquilerModel = (From a In AlquileresCollection Where a.NumeroSerie = numeroSerieIntercambiar).SingleOrDefault

        ' Comprobamos que no sea el mismo alquiler el que tenga ese nº de serie
        If LineaSeleccionada.NumeroSerie.Trim = numeroSerieIntercambiar.Trim Then
            dialogService.ShowError("El número de serie origen es el mismo que el destino")
            Return
        End If

        ' Comprobamos que exista el alquiler
        If IsNothing(alquiler) Then
            dialogService.ShowError("No se encuentra el producto con número de serie " + numeroSerieIntercambiar)
            Return
        End If

        ' Procedemos al cambio: intercambiamos en memoria y persistimos vía API (Nesto#340 Fase 1C.3).
        Try
            Dim numeroSerieIntermedio As String = LineaSeleccionada.NumeroSerie
            LineaSeleccionada.NumeroSerie = numeroSerieIntercambiar.Trim
            alquiler.NumeroSerie = numeroSerieIntermedio.Trim
            Await _productosAlquilerService.GuardarCabecerasAlquiler(EmpresaActual(), ProductoActual(), AlquileresCollection.ToList())
            _hayCambios = False
            dialogService.ShowNotification("Números de serie actualizados correctamente")
        Catch ex As Exception
            dialogService.ShowError("No se pudo realizar el cambio de número de serie")
        End Try

    End Sub

    Private _cmdInicializarAlquiler As RelayCommand(Of Object)
    Public Property cmdInicializarAlquiler As RelayCommand(Of Object)
        Get
            Return _cmdInicializarAlquiler
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdInicializarAlquiler = value
        End Set
    End Property
    Private Function CanInicializarAlquiler(arg As Object) As Boolean
        Return Not IsNothing(LineaSeleccionada)
    End Function
    Private Sub OnInicializarAlquiler(arg As Object)
        Dim continuar As Boolean
        dialogService.ShowConfirmation("Inicializar", "¿Desea inicializar los campos de este alquiler?", Sub(r)
                                                                                                             continuar = (r.Result = ResultadoBoton.OK)
                                                                                                         End Sub)
        If Not continuar OrElse IsNothing(LineaSeleccionada) Then
            Return
        End If

        With LineaSeleccionada
            .Cliente = Nothing
            .Contacto = Nothing
            .FechaEntrega = Nothing
            .FechaSeñal = Nothing
            .ImporteSeñal = Nothing
            .Importe = Nothing
            .CabPedidoVta = Nothing
        End With

    End Sub

#End Region

#Region "Funciones de ayuda"

#End Region
End Class
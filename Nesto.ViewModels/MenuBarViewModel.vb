Imports System.IO
Imports System.Reflection
Imports System.Windows
Imports System.Windows.Input
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Services
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.ComponentModel
Imports ControlesUsuario.Dialogs

Public Class MenuBarViewModel
    Inherits ObservableObject

    Private ReadOnly _resolutor As IResolutorNesto
    Private ReadOnly _navegacion As IServicioNavegacion
    Private ReadOnly _configuracion As IConfiguracion
    Private ReadOnly _servicioComisiones As ComisionesService
    Private ReadOnly _servicioInformes As IInformesService
    Private ReadOnly _abridorNovedades As IAbridorNovedades
    Private ReadOnly _servicioDialogos As IServicioDialogos
    Private _listaVendedoresEquipo As List(Of VendedorDTO)
    Private ReadOnly _viewTypes As New Dictionary(Of String, Type)

    ' Nesto#490 (4C.4): navega y abre pestañas con IServicioNavegacion, ya no con el IRegionManager de Prism
    ' Nesto#490 (4C.5, tramo 3c): sin IUnityContainer. Las ventanas por su tipo se crean con el resolutor propio
    ' (IResolutorNesto), y Novedades y Parámetros llegan por sus interfaces (IAbridorNovedades, IServicioDialogos).
    Public Sub New(resolutor As IResolutorNesto, navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion,
                   abridorNovedades As IAbridorNovedades, servicioDialogos As IServicioDialogos, clienteApiFactory As IClienteApiFactory)
        Me.New(resolutor, navegacion, configuracion, servicioAutenticacion, abridorNovedades, servicioDialogos, New InformesService(configuracion, servicioAutenticacion, clienteApiFactory))
    End Sub

    ' Constructor para tests: permite inyectar un IInformesService mockeado.
    Public Sub New(resolutor As IResolutorNesto, navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion,
                   abridorNovedades As IAbridorNovedades, servicioDialogos As IServicioDialogos, servicioInformes As IInformesService)
        _resolutor = resolutor
        _abridorNovedades = abridorNovedades
        _servicioDialogos = servicioDialogos
        _navegacion = navegacion
        _configuracion = configuracion
        _servicioComisiones = New ComisionesService(configuracion, servicioAutenticacion)
        _servicioInformes = servicioInformes

        VentasEmpresasCommand = New RelayCommand(AddressOf OnVentasEmpresas)
        VentasEmpresasUnionLaserCommand = New AsyncRelayCommand(Function() GenerarInformeVentasGrupoAsync(separarUnionLaser:=True)) ' Sugerencia 1533
        RapportCommand = New RelayCommand(AddressOf OnRapport)
        ClientesFichaCommand = New RelayCommand(AddressOf OnClientesFicha)
        ControlPedidosCommand = New RelayCommand(AddressOf OnControlPedidos)
        ' Carlos 02/12/26: los tres informes de «Contabilidad», uno cada vez (no se pueden pulsar mientras se genera uno)
        BalancePymesCommand = New AsyncRelayCommand(Function() GenerarInformeBalanceAsync("BPY", "BalancePymes"), Function() Not GenerandoInformeContable)
        PerdidasGananciasCommand = New AsyncRelayCommand(Function() GenerarInformeBalanceAsync("PGP", "PerdidasGananciasPymes"), Function() Not GenerandoInformeContable)
        ExplotacionSedesCommand = New AsyncRelayCommand(AddressOf GenerarInformeExplotacionSedesAsync, Function() Not GenerandoInformeContable)
        InventarioCommand = New RelayCommand(AddressOf OnInventario)
        PickingCommand = New RelayCommand(AddressOf OnPicking)
        PackingCommand = New RelayCommand(AddressOf OnPacking)
        ClientesAlquileresCommand = New RelayCommand(AddressOf OnClientesAlquileres)
        ClientesRemesasCommand = New RelayCommand(AddressOf OnClientesRemesas)
        ClientesAgenciasCommand = New RelayCommand(AddressOf OnClientesAgencias)
        AgenciasMantenimientoCommand = New RelayCommand(AddressOf OnAgenciasMantenimiento)
        FamiliasMantenimientoCommand = New RelayCommand(AddressOf OnFamiliasMantenimiento)
        VideosCommand = New RelayCommand(AddressOf OnVideos)
        FestivosCommand = New RelayCommand(AddressOf OnFestivos, AddressOf PuedeMantenerFestivos)
        NovedadesCommand = New RelayCommand(AddressOf OnNovedades)
        VendedoresComisionesCommand = New RelayCommand(AddressOf OnVendedoresComisiones)
        VendedoresClientesCommand = New RelayCommand(AddressOf OnVendedoresClientes)
        VendedoresPlanVentajasCommand = New RelayCommand(AddressOf OnVendedoresPlanVentajas)
        ParametrosCommand = New RelayCommand(AddressOf OnParametros)

        InicializarVisibilidad()
        ComprobarSiEsJefeDeVentas()
        Dim unusedPermisoExplotacion = ComprobarPermisoExplotacionSedesAsync() ' Carlos 02/12/26: nunca lanza
    End Sub

    Public Sub RegistrarTipoVista(nombre As String, tipo As Type)
        _viewTypes(nombre) = tipo
    End Sub

#Region "Propiedades de visibilidad"

    Private _ventasEmpresasVisible As Visibility = Visibility.Hidden
    Public Property VentasEmpresasVisible As Visibility
        Get
            Return _ventasEmpresasVisible
        End Get
        Set(value As Visibility)
            If SetProperty(_ventasEmpresasVisible, value) Then
                OnPropertyChanged(NameOf(BalancesVisible))
                OnPropertyChanged(NameOf(GrupoContabilidadVisible))
            End If
        End Set
    End Property

    ''' <summary>
    ''' Carlos 02/12/26: el botón «Explotación por sedes» lo decide la API (GET api/Informes/CuentaExplotacionSedes/PuedeVer:
    ''' Dirección, Informática y quien tenga su permiso propio), no los grupos del cliente. Oculto hasta que la API diga que sí y
    ''' también si la llamada falla.
    ''' </summary>
    Private _explotacionSedesVisible As Visibility = Visibility.Collapsed
    Public Property ExplotacionSedesVisible As Visibility
        Get
            Return _explotacionSedesVisible
        End Get
        Set(value As Visibility)
            If SetProperty(_explotacionSedesVisible, value) Then
                OnPropertyChanged(NameOf(GrupoContabilidadVisible))
            End If
        End Set
    End Property

    ''' <summary>Los balances (y «Incluir Global») siguen con su criterio de siempre; plegados si no se ven, para no dejar hueco.</summary>
    Public ReadOnly Property BalancesVisible As Visibility
        Get
            Return If(VentasEmpresasVisible = Visibility.Visible, Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property

    ''' <summary>El grupo «Contabilidad» se ve si se ve alguno de sus informes (los balances o la explotación por sedes).</summary>
    Public ReadOnly Property GrupoContabilidadVisible As Visibility
        Get
            Return If(VentasEmpresasVisible = Visibility.Visible OrElse ExplotacionSedesVisible = Visibility.Visible,
                      Visibility.Visible, VentasEmpresasVisible)
        End Get
    End Property

    ''' <summary>Pregunta a la API si se enseña «Explotación por sedes». Nunca lanza: si falla, oculto.</summary>
    Friend Async Function ComprobarPermisoExplotacionSedesAsync() As Task
        Dim puede As Boolean = False
        Try
            puede = Await _servicioInformes.PuedeVerCuentaExplotacionSedes()
        Catch ex As Exception
            puede = False
        End Try
        ExplotacionSedesVisible = If(puede, Visibility.Visible, Visibility.Collapsed)
    End Function

    Private _rapportVisible As Visibility = Visibility.Hidden
    Public Property RapportVisible As Visibility
        Get
            Return _rapportVisible
        End Get
        Set(value As Visibility)
            SetProperty(_rapportVisible, value)
        End Set
    End Property

    Private _almacenVisible As Visibility = Visibility.Hidden
    Public Property AlmacenVisible As Visibility
        Get
            Return _almacenVisible
        End Get
        Set(value As Visibility)
            SetProperty(_almacenVisible, value)
        End Set
    End Property

    Private _videosVisible As Visibility = Visibility.Collapsed
    Public Property VideosVisible As Visibility
        Get
            Return _videosVisible
        End Get
        Set(value As Visibility)
            SetProperty(_videosVisible, value)
        End Set
    End Property

    ' Nesto#616 (NestoAPI#779): el mantenimiento de festivos, solo Administración, Dirección e Informática
    Private _festivosVisible As Visibility = Visibility.Collapsed
    Public Property FestivosVisible As Visibility
        Get
            Return _festivosVisible
        End Get
        Set(value As Visibility)
            SetProperty(_festivosVisible, value)
        End Set
    End Property

#End Region

#Region "Propiedades de fechas"

    Private _opcionesFechas As String = "Actual"
    Public Property OpcionesFechas As String
        Get
            Return _opcionesFechas
        End Get
        Set(value As String)
            SetProperty(_opcionesFechas, value)
            OnPropertyChanged(NameOf(MostrarFechas))
        End Set
    End Property

    Public ReadOnly Property MostrarFechas As Visibility
        Get
            If OpcionesFechas = "Personalizar" Then
                Return Visibility.Visible
            Else
                Return Visibility.Hidden
            End If
        End Get
    End Property

    Private _fechaInformeInicial As Date = Today
    Public Property FechaInformeInicial As Date
        Get
            Return _fechaInformeInicial
        End Get
        Set(value As Date)
            SetProperty(_fechaInformeInicial, value)
        End Set
    End Property

    Private _fechaInformeFinal As Date = Today
    Public Property FechaInformeFinal As Date
        Get
            Return _fechaInformeFinal
        End Get
        Set(value As Date)
            SetProperty(_fechaInformeFinal, value)
        End Set
    End Property

#End Region

#Region "Commands"

    Public Property VentasEmpresasCommand As ICommand
    ''' <summary>Sugerencia 1533 (Carlos 01/12/26): la flecha del botón «Ventas», el resumen con Unión Láser aparte.</summary>
    Public Property VentasEmpresasUnionLaserCommand As ICommand
    Public Property RapportCommand As ICommand
    Public Property ClientesFichaCommand As ICommand
    Public Property ControlPedidosCommand As ICommand
    Public Property InventarioCommand As ICommand
    Public Property PickingCommand As ICommand
    Public Property PackingCommand As ICommand
    Public Property ClientesAlquileresCommand As ICommand
    Public Property ClientesRemesasCommand As ICommand
    Public Property ClientesAgenciasCommand As ICommand
    Public Property AgenciasMantenimientoCommand As ICommand
    Public Property FamiliasMantenimientoCommand As ICommand
    Public Property VideosCommand As ICommand
    Public Property FestivosCommand As ICommand
    Public Property NovedadesCommand As ICommand
    Public Property VendedoresComisionesCommand As ICommand
    Public Property VendedoresClientesCommand As ICommand
    Public Property VendedoresPlanVentajasCommand As ICommand
    Public Property ParametrosCommand As ICommand
    ' NestoAPI#350: balances y cuentas de resultados calculados por el servidor
    Public Property BalancePymesCommand As ICommand
    Public Property PerdidasGananciasCommand As ICommand
    ' Carlos 02/12/26: la cuenta de explotación por sedes (Algete, Reina, Alcobendas) de NestoAPI, con las fechas de los balances
    Public Property ExplotacionSedesCommand As ICommand

    ''' <summary>
    ''' Mientras se genera uno de los informes de «Contabilidad» (tardan unos segundos): los tres botones se apagan y el
    ''' cursor es el de espera, para que no se pidan dos veces.
    ''' </summary>
    Private _generandoInformeContable As Boolean
    Public Property GenerandoInformeContable As Boolean
        Get
            Return _generandoInformeContable
        End Get
        Private Set(value As Boolean)
            If SetProperty(_generandoInformeContable, value) Then
                For Each comando In {BalancePymesCommand, PerdidasGananciasCommand, ExplotacionSedesCommand}
                    TryCast(comando, IRelayCommand)?.NotifyCanExecuteChanged()
                Next
                IndicarOcupado?.Invoke(value)
            End If
        End Set
    End Property

    ''' <summary>El cursor de espera de toda la aplicación. Friend para los tests (sin hilo de interfaz).</summary>
    Friend Property IndicarOcupado As Action(Of Boolean) =
        Sub(ocupado)
            Try
                Mouse.OverrideCursor = If(ocupado, Cursors.Wait, Nothing)
            Catch ex As InvalidOperationException
                ' Sin hilo de interfaz no hay cursor que cambiar
            End Try
        End Sub

    ' NestoAPI#350: sumar la empresa Global (3) a los balances. OJO: es un AGREGADO de los
    ' mayores de ambas empresas, no un consolidado (las operaciones cruzadas no se eliminan).
    Private _incluirGlobalEnBalances As Boolean
    Public Property IncluirGlobalEnBalances As Boolean
        Get
            Return _incluirGlobalEnBalances
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_incluirGlobalEnBalances, value)
        End Set
    End Property

#End Region

#Region "Inicialización"

    Private Sub InicializarVisibilidad()
        If (Environment.UserName.ToLower = "alfredo") OrElse _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) Then
            VentasEmpresasVisible = Visibility.Visible
            RapportVisible = Visibility.Visible
        End If

        If _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) Then
            AlmacenVisible = Visibility.Visible
        End If

        If _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE) Then
            VideosVisible = Visibility.Visible
        End If

        If PuedeMantenerFestivos() Then
            FestivosVisible = Visibility.Visible
        End If
    End Sub

    ''' <summary>
    ''' Nesto#616: los mismos grupos que dejan escribir en api/Festivos (la API lo vuelve a comprobar: 403). NestoAPI#841:
    ''' también Almacén, que solo pueden dar de alta y de baja los días sin reparto propio.
    ''' </summary>
    Private Function PuedeMantenerFestivos() As Boolean
        Return Global.Nesto.Infrastructure.Models.PermisosFestivos.PuedeEntrar(_configuracion)
    End Function

    Private Async Function ComprobarSiEsJefeDeVentas() As Task
        _listaVendedoresEquipo = Await _servicioComisiones.LeerVendedores()
        If _listaVendedoresEquipo.Any() Then
            RapportVisible = Visibility.Visible
        End If
    End Function

#End Region

#Region "Métodos de comando"

    Private Sub OnVentasEmpresas()
        Dim fechas = FechasInformeVentas(OpcionesFechas, Now(), FechaInformeInicial, FechaInformeFinal)
        GenerarInformeVentasGrupo(fechas.Desde, fechas.Hasta, fechas.SoloFacturas)
    End Sub

    ''' <summary>
    ''' Las fechas del informe de ventas del grupo según las opciones comunes de los informes: «Actual» = este mes con lo que no
    ''' está facturado; «Anterior» = el mes pasado, solo facturas; si no, las fechas elegidas, solo facturas (como siempre).
    ''' </summary>
    Friend Shared Function FechasInformeVentas(opcion As String, ahora As Date, inicial As Date, final As Date) As (Desde As Date, Hasta As Date, SoloFacturas As Boolean)
        Select Case opcion
            Case "Actual"
                Return (DateSerial(Year(ahora), Month(ahora) + 0, 1), DateSerial(Year(ahora), Month(ahora) + 1, 0), False)
            Case "Anterior"
                Return (DateSerial(Year(ahora), Month(ahora) - 1, 1), DateSerial(Year(ahora), Month(ahora), 0), True)
            Case Else
                Return (inicial, final, True)
        End Select
    End Function

    Private Sub OnRapport()
        Select Case OpcionesFechas
            Case "Actual"
                GenerarInformeRapports(Today, Today)
            Case "Anterior"
                GenerarInformeRapports(Today.AddDays(-1), Today.AddDays(-1))
            Case Else
                GenerarInformeRapports(FechaInformeInicial, FechaInformeFinal)
        End Select
    End Sub

    Private Sub OnClientesFicha()
        NavegarAVista("Clientes")
    End Sub

    Private Async Sub OnControlPedidos()
        ' El PDF lo genera NestoAPI con QuestPDF (api/Informes/ControlPedidos/Pdf); ya no se
        ' renderiza el RDLC en local (roadmap: mover el render de informes al backend).
        Dim pdf As Byte() = Await _servicioInformes.DescargarControlPedidosPdf()
        AbrirPdfTemporal("InformeControlPedidos", pdf)
    End Sub

    Private Async Sub OnInventario()
        ' El PDF lo genera NestoAPI con QuestPDF (api/Informes/UbicacionesInventario/Pdf); ya no se
        ' renderiza el RDLC en local (roadmap: mover el render de informes al backend).
        Dim pdf As Byte() = Await _servicioInformes.DescargarUbicacionesInventarioPdf()
        AbrirPdfTemporal("InformeUbicacionesInventario", pdf)
    End Sub

    ''' <summary>
    ''' Nesto#622 (Reina, 05/11/26): el informe se escribía siempre en el mismo fichero temporal y, con el visor de PDF
    ''' abierto, el segundo clic reventaba («being used by another process»). Cada informe va a un fichero con marca de
    ''' tiempo y, si aun así no se puede escribir, se avisa en vez de tirar Nesto.
    ''' </summary>
    Friend Shared Function RutaPdfTemporal(nombreBase As String, ahora As DateTime) As String
        Return Path.Combine(Path.GetTempPath, $"{nombreBase}_{ahora:yyyyMMdd_HHmmss}.pdf")
    End Function

    Private Sub AbrirPdfTemporal(nombreBase As String, pdf As Byte())
        Dim fileName As String = RutaPdfTemporal(nombreBase, DateTime.Now)
        Try
            File.WriteAllBytes(fileName, pdf)
        Catch ex As IOException
            _servicioDialogos.ShowError($"No se ha podido guardar el informe en {fileName}: {ex.Message}")
            Return
        End Try
        Process.Start(New ProcessStartInfo(fileName) With {
            .UseShellExecute = True
        })
    End Sub

    ' Nesto#340 (retirada de flags 20/08/26): MotorPdfPicking llevaba semanas al 100% en
    ' QuestPDF (defecto incluido) — el RDLC local era código muerto. El PDF lo genera SIEMPRE
    ' NestoAPI. Extraídos para testear la interacción con IInformesService sin el Process.Start.
    Public Async Function ObtenerPdfPickingAsync() As Task(Of Byte())
        Dim numero As Integer = Await _servicioInformes.LeerUltimoPicking()
        Return Await _servicioInformes.DescargarPickingPdf(numero)
    End Function

    Public Async Function ObtenerPdfPackingAsync() As Task(Of Byte())
        Dim numero As Integer = Await _servicioInformes.LeerUltimoPicking()
        Return Await _servicioInformes.DescargarPackingPdf(numero)
    End Function

    Private Async Sub OnPicking()
        Dim pdf As Byte() = Await ObtenerPdfPickingAsync()
        AbrirPdfTemporal("InformePicking", pdf)
    End Sub

    Private Async Sub OnPacking()
        Dim pdf As Byte() = Await ObtenerPdfPackingAsync()
        AbrirPdfTemporal("InformePacking", pdf)
    End Sub

    Private Sub OnClientesAlquileres()
        NavegarAVista("Alquileres")
    End Sub

    Private Sub OnClientesRemesas()
        NavegarAVista("Remesas")
    End Sub

    Private Sub OnClientesAgencias()
        NavegarAVista("Agencias")
    End Sub

    ' Nesto#340: mantenimiento de agencias (alta de Innovatrans, editar campos, fuel, cuarentena)
    Private Sub OnAgenciasMantenimiento()
        NavegarAVista("AgenciasMantenimiento")
    End Sub

    ' NestoAPI#406: mantenimiento de familias (marcar "público igual que profesional")
    Private Sub OnFamiliasMantenimiento()
        NavegarAVista("FamiliasMantenimiento")
    End Sub


    ' Nesto#616 (NestoAPI#779): festivos en la tabla, mantenidos desde aquí
    Private Sub OnFestivos()
        NavegarAVista("Festivos")
    End Sub

    Private Sub OnVideos()
        _navegacion.RequestNavigate("MainRegion", "VideosView")
    End Sub

    ' Nesto#372: consulta del changelog completo desde Herramientas → Ayuda → Novedades.
    ' Nesto#501: la misma apertura que el botón junto a la campana y el aviso de versión nueva.
    Private Async Sub OnNovedades()
        Try
            Await _abridorNovedades.Abrir()
        Catch ex As Exception
            ' Consultar las novedades nunca debe tirar la aplicación
        End Try
    End Sub

    Private Sub OnVendedoresComisiones()
        NavegarAVista("Comisiones")
    End Sub

    Private Sub OnVendedoresClientes()
        NavegarAVista("ClienteComercial")
    End Sub

    Private Sub OnVendedoresPlanVentajas()
        NavegarAVista("PlanesVentajas")
    End Sub

    Private Sub OnParametros()
        Dim maquina As String = Environment.GetEnvironmentVariable("CLIENTNAME")
        Dim usuario As String = Environment.GetEnvironmentVariable("USERNAME")
        Dim delegacion As String = _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.DelegacionDefecto)
        Dim almacenPedidoVta As String = _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenPedidoVta)
        Dim almacenRepo As String = _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenReposición)
        Dim almacenInventario As String = _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenInventario)
        Dim textoMensaje As String = $"{usuario} en {maquina}" + vbCr
        textoMensaje += $"Delegacion por defecto en {delegacion}" + vbCr
        textoMensaje += $"Almacen pedidos en {almacenPedidoVta}" + vbCr
        textoMensaje += $"Almacen reposicion en {almacenRepo}" + vbCr
        textoMensaje += $"Almacen inventario en {almacenInventario}" + vbCr
        ' Caso real 20/08/26: ya no es un MessageBox de solo lectura — la ventana muestra además
        ' los parámetros que el SERVIDOR declare editables para este usuario (p. ej. Tienda
        ' Online puede cambiarse el almacén de pedidos entre AMZ y ALG), con combo y validación.
        Dim parametrosDialogo As New ParametrosDialogo From {
            {"informacion", textoMensaje}
        }
        _servicioDialogos.ShowDialog("ParametrosUsuarioDialog", parametrosDialogo, Sub(r)
                                                                              End Sub)
    End Sub

#End Region

#Region "Métodos de informes"

    Private Async Sub GenerarInformeVentasGrupo(FechaDesde As Date, FechaHasta As Date, SoloFacturas As Boolean)
        ' El PDF lo genera NestoAPI con QuestPDF (api/Informes/ResumenVentas/Pdf) en vista comparativa
        ' Año Actual vs. Año Anterior; ya no se renderiza el RDLC en local.
        Dim pdf As Byte() = Await _servicioInformes.DescargarResumenVentasPdf(FechaDesde, FechaHasta, SoloFacturas)
        AbrirPdf.Invoke(NombreFicheroInformeVentas(separarUnionLaser:=False), pdf)
    End Sub

    Public Const FICHERO_INFORME_VENTAS As String = "InformeVentas.pdf"
    Public Const FICHERO_INFORME_VENTAS_UNION_LASER As String = "InformeVentasUnionLaserAparte.pdf"

    ''' <summary>Sugerencia 1533: otro fichero temporal para no pisar el oficial si están los dos abiertos.</summary>
    Friend Shared Function NombreFicheroInformeVentas(separarUnionLaser As Boolean) As String
        Return If(separarUnionLaser, FICHERO_INFORME_VENTAS_UNION_LASER, FICHERO_INFORME_VENTAS)
    End Function

    ''' <summary>Escribe el PDF en la carpeta temporal y lo abre. Friend para los tests (que no abren nada).</summary>
    Friend Property AbrirPdf As Action(Of String, Byte()) =
        Sub(nombre, pdf)
            Dim fileName As String = Path.GetTempPath + nombre
            File.WriteAllBytes(fileName, pdf)
            Process.Start(New ProcessStartInfo(fileName) With {
                .UseShellExecute = True
            })
        End Sub

    ''' <summary>
    ''' Sugerencia 1533 (Carlos 01/12/26): la entrada «Resumen de ventas con Unión Láser aparte» del botón «Ventas». Las mismas fechas
    ''' que el informe oficial (opciones comunes), con separarUnionLaser=true y otro fichero. Si la API dice que no (antes del
    ''' 01/01/2022, o tarda demasiado), su texto tal cual.
    ''' </summary>
    Friend Async Function GenerarInformeVentasGrupoAsync(separarUnionLaser As Boolean) As Task
        Dim fechas = FechasInformeVentas(OpcionesFechas, Now(), FechaInformeInicial, FechaInformeFinal)
        Dim pdf As Byte() = Nothing
        Dim fallo As Exception = Nothing
        Try
            If separarUnionLaser Then
                pdf = Await _servicioInformes.DescargarResumenVentasUnionLaserPdf(fechas.Desde, fechas.Hasta, fechas.SoloFacturas)
            Else
                pdf = Await _servicioInformes.DescargarResumenVentasPdf(fechas.Desde, fechas.Hasta, fechas.SoloFacturas)
            End If
        Catch ex As Exception
            fallo = ex
        End Try
        If fallo IsNot Nothing Then
            _servicioDialogos?.ShowError(fallo.Message)
            Return
        End If
        AbrirPdf.Invoke(NombreFicheroInformeVentas(separarUnionLaser), pdf)
    End Function

    ' NestoAPI#350: balances y cuentas de resultados (BPY, PGP...) calculados por el servidor
    ' desde las tablas Balances/LinBalance (sustituye a los informes del Nesto viejo). Fechas: las de
    ' FechasBalance. Empresa 1 (y la 3 con «Incluir Global»): los balances solo están definidos para ellas.
    Friend Function GenerarInformeBalanceAsync(numeroBalance As String, nombreFichero As String) As Task
        Dim fechas = FechasBalance(OpcionesFechas, Today, FechaInformeInicial, FechaInformeFinal)
        Dim empresas As String = If(IncluirGlobalEnBalances,
            Constantes.Empresas.EMPRESA_DEFECTO & "," & Constantes.Empresas.EMPRESA_ESPEJO.Trim(),
            Constantes.Empresas.EMPRESA_DEFECTO)
        Return GenerarInformeContableAsync(
            Function() _servicioInformes.DescargarBalancePdf(empresas, numeroBalance, fechas.Desde, fechas.Hasta), nombreFichero)
    End Function

    ''' <summary>
    ''' Carlos 02/12/26: «Explotación por sedes», como el balance: las mismas fechas (FechasBalance) y el PDF lo genera NestoAPI.
    ''' Sin empresa ni «Incluir Global» (el informe ya junta las empresas que tocan). Quién puede verlo lo decide la API (403).
    ''' </summary>
    Friend Function GenerarInformeExplotacionSedesAsync() As Task
        Dim fechas = FechasBalance(OpcionesFechas, Today, FechaInformeInicial, FechaInformeFinal)
        Return GenerarInformeContableAsync(
            Function() _servicioInformes.DescargarCuentaExplotacionSedesPdf(fechas.Desde, fechas.Hasta), "CuentaExplotacionSedes")
    End Function

    ''' <summary>
    ''' El camino común de los informes de «Contabilidad»: uno cada vez, y si la API dice que no (o no se puede guardar el fichero)
    ''' se avisa con su texto y no se abre nada. El fichero lleva la marca de tiempo (Nesto#622) para no chocar con el PDF abierto.
    ''' </summary>
    Private Async Function GenerarInformeContableAsync(descargar As Func(Of Task(Of Byte())), nombreFichero As String) As Task
        If GenerandoInformeContable Then
            Return
        End If
        GenerandoInformeContable = True
        Dim pdf As Byte() = Nothing
        Dim fallo As Exception = Nothing
        Try
            pdf = Await descargar()
        Catch ex As Exception
            fallo = ex
        Finally
            GenerandoInformeContable = False
        End Try
        If fallo IsNot Nothing Then
            _servicioDialogos?.ShowError(fallo.Message)
            Return
        End If
        Dim nombre As String = Path.GetFileName(RutaPdfTemporal(nombreFichero, DateTime.Now))
        Try
            AbrirPdf.Invoke(nombre, pdf)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Global.System.ComponentModel.Win32Exception
            _servicioDialogos?.ShowError($"No se ha podido abrir el informe {nombre}: {ex.Message}")
        End Try
    End Function

    ''' <summary>
    ''' Las fechas de los informes de «Contabilidad» con el combo de la cinta: «Personalizar» = las dos fechas elegidas; si no,
    ''' CalcularFechasBalance (a mes cerrado).
    ''' </summary>
    Friend Shared Function FechasBalance(opcion As String, hoy As Date, inicial As Date, final As Date) As (Desde As Date, Hasta As Date)
        If opcion = "Personalizar" Then
            Return (inicial, final)
        End If
        Return CalcularFechasBalance(opcion, hoy)
    End Function

    ' Petición Carlos 19/08/26: los balances se piden a mes CERRADO. "Actual" = del 1 de enero
    ' al último día del mes anterior; "Anterior" = del 1 de enero al último día de dos meses
    ' atrás (hoy 19/08/26: Actual 01/01/26-31/07/26, Anterior 01/01/26-30/06/26). Si el cierre
    ' cae en el año pasado (enero/febrero), el 1 de enero se toma del AÑO del propio cierre
    ' (en enero: Actual = año pasado completo; Anterior = hasta el 30/11 del año pasado).
    Public Shared Function CalcularFechasBalance(opcion As String, hoy As Date) As (Desde As Date, Hasta As Date)
        Dim mesesCerrados As Integer = If(opcion = "Anterior", 2, 1)
        Dim primeroDeEsteMes As New Date(hoy.Year, hoy.Month, 1)
        Dim hasta As Date = primeroDeEsteMes.AddMonths(1 - mesesCerrados).AddDays(-1)
        Return (New Date(hasta.Year, 1, 1), hasta)
    End Function

    Private Async Sub GenerarInformeRapports(FechaDesde As Date, FechaHasta As Date)
        Dim cadenaVendedores As String
        If _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) Then
            cadenaVendedores = String.Empty
        Else
            cadenaVendedores = String.Join(",", _listaVendedoresEquipo.Select(Function(v) v.Vendedor))
        End If

        ' El PDF lo genera NestoAPI con QuestPDF (api/Informes/DetalleRapports/Pdf);
        ' ya no se renderiza el RDLC en local (Nesto#340).
        Dim pdf As Byte() = Await _servicioInformes.DescargarDetalleRapportsPdf(FechaDesde, FechaHasta, cadenaVendedores)
        Dim fileName As String = Path.GetTempPath + "InformeRapports.pdf"
        File.WriteAllBytes(fileName, pdf)
        Process.Start(New ProcessStartInfo(fileName) With {
            .UseShellExecute = True
        })
    End Sub

#End Region

#Region "Navegación"

    Private Sub NavegarAVista(nombreVista As String)
        Dim viewType As Type = Nothing
        If Not _viewTypes.TryGetValue(nombreVista, viewType) Then
            Return
        End If

        ' Una pestaña nueva cada vez (Clientes, Clientes2…): el nombre único lo pone el servicio
        Dim vista = _resolutor.Resolver(viewType)
        _navegacion.AbrirVistaNueva("MainRegion", vista, vista.ToString())
    End Sub

#End Region

End Class

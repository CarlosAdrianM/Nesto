Imports FakeItEasy
Imports Nesto.Informes
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Services
Imports Nesto.Infrastructure.Shared
Imports Nesto.ViewModels
Imports System.Windows
Imports ControlesUsuario.Dialogs

<TestClass()>
Public Class MenuBarViewModelTests

    ' Nesto#490 (4C.5, tramo 3c): el resolutor propio, el abridor de novedades y los diálogos en lugar del IUnityContainer
    Private _resolutor As IResolutorNesto
    Private _abridorNovedades As IAbridorNovedades
    Private _servicioDialogos As IServicioDialogos
    Private _navegacion As IServicioNavegacion
    Private _configuracion As IConfiguracion
    Private _servicioAutenticacion As IServicioAutenticacion

    <TestInitialize()>
    Public Sub Initialize()
        _resolutor = A.Fake(Of IResolutorNesto)
        _abridorNovedades = A.Fake(Of IAbridorNovedades)
        _servicioDialogos = A.Fake(Of IServicioDialogos)
        _navegacion = A.Fake(Of IServicioNavegacion)
        _configuracion = A.Fake(Of IConfiguracion)
        _servicioAutenticacion = A.Fake(Of IServicioAutenticacion)
    End Sub

    Private Function CrearViewModel() As MenuBarViewModel
        Return New MenuBarViewModel(_resolutor, _navegacion, _configuracion, _servicioAutenticacion, _abridorNovedades, _servicioDialogos, A.Fake(Of IClienteApiFactory))
    End Function

#Region "Inicializacion de Commands"

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_VentasEmpresasCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.VentasEmpresasCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_RapportCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.RapportCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ClientesFichaCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ClientesFichaCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ControlPedidosCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ControlPedidosCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_InventarioCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.InventarioCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_PickingCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.PickingCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_PackingCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.PackingCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ClientesAlquileresCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ClientesAlquileresCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ClientesRemesasCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ClientesRemesasCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ClientesAgenciasCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ClientesAgenciasCommand)
    End Sub


    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_VideosCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.VideosCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_VendedoresComisionesCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.VendedoresComisionesCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_VendedoresClientesCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.VendedoresClientesCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_VendedoresPlanVentajasCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.VendedoresPlanVentajasCommand)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_ParametrosCommandNoEsNulo()
        Dim vm = CrearViewModel()
        Assert.IsNotNull(vm.ParametrosCommand)
    End Sub

#End Region

#Region "Valores por defecto"

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_OpcionesFechasEsActual()
        Dim vm = CrearViewModel()
        Assert.AreEqual("Actual", vm.OpcionesFechas)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_FechaInformeInicialEsHoy()
        Dim vm = CrearViewModel()
        Assert.AreEqual(Today, vm.FechaInformeInicial)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AlCrear_FechaInformeFinalEsHoy()
        Dim vm = CrearViewModel()
        Assert.AreEqual(Today, vm.FechaInformeFinal)
    End Sub

#End Region

#Region "Visibilidad por defecto"

    <TestMethod()>
    Public Sub MenuBarViewModel_SinGrupos_VentasEmpresasVisibleEsHidden()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Hidden, vm.VentasEmpresasVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_SinGrupos_RapportVisibleEsHidden()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Hidden, vm.RapportVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_SinGrupos_AlmacenVisibleEsHidden()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Hidden, vm.AlmacenVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_SinGrupos_VideosVisibleEsCollapsed()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Collapsed, vm.VideosVisible)
    End Sub

#End Region

#Region "Visibilidad con grupos"

    <TestMethod()>
    Public Sub MenuBarViewModel_EnGrupoDireccion_VentasEmpresasVisibleEsVisible()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(True)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Visible, vm.VentasEmpresasVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_EnGrupoDireccion_RapportVisibleEsVisible()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(True)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Visible, vm.RapportVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_EnGrupoAlmacen_AlmacenVisibleEsVisible()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)).Returns(True)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Visible, vm.AlmacenVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_EnGrupoTiendaOnLine_VideosVisibleEsVisible()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE)).Returns(True)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Visible, vm.VideosVisible)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_NoEnGrupoAlmacen_AlmacenVisibleEsHidden()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(True)
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Hidden, vm.AlmacenVisible)
    End Sub

#End Region

#Region "MostrarFechas"

    <TestMethod()>
    Public Sub MenuBarViewModel_OpcionesFechasActual_MostrarFechasEsHidden()
        Dim vm = CrearViewModel()
        vm.OpcionesFechas = "Actual"
        Assert.AreEqual(Visibility.Hidden, vm.MostrarFechas)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_OpcionesFechasAnterior_MostrarFechasEsHidden()
        Dim vm = CrearViewModel()
        vm.OpcionesFechas = "Anterior"
        Assert.AreEqual(Visibility.Hidden, vm.MostrarFechas)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_OpcionesFechasPersonalizar_MostrarFechasEsVisible()
        Dim vm = CrearViewModel()
        vm.OpcionesFechas = "Personalizar"
        Assert.AreEqual(Visibility.Visible, vm.MostrarFechas)
    End Sub

#End Region

#Region "ObtenerNombreVistaUnico"

    <TestMethod()>
    Public Sub MenuBarViewModel_NavegarAVistaNoRegistrada_NoLanzaExcepcion()
        ' Si la vista no esta registrada en _viewTypes, NavegarAVista simplemente retorna
        Dim vm = CrearViewModel()
        ' Ejecutar el command de Clientes sin registrar la vista no deberia lanzar excepcion
        vm.ClientesFichaCommand.Execute(Nothing)
    End Sub

#End Region

#Region "Navegacion"

    <TestMethod()>
    Public Sub MenuBarViewModel_VideosCommand_NavegarAVideosView()
        Dim vm = CrearViewModel()
        vm.VideosCommand.Execute(Nothing)
        A.CallTo(Sub() _navegacion.RequestNavigate("MainRegion", "VideosView")).MustHaveHappenedOnceExactly()
    End Sub

    ' Nesto#616 (NestoAPI#779): Festivos, solo Administración, Dirección e Informática
    <TestMethod()>
    Public Sub MenuBarViewModel_SinGrupos_FestivosNoSeVeNiSePuedeAbrir()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim vm = CrearViewModel()
        Assert.AreEqual(Visibility.Collapsed, vm.FestivosVisible)
        Assert.IsFalse(vm.FestivosCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_AdministracionDireccionEInformatica_VenFestivos()
        For Each grupo In {Constantes.GruposSeguridad.ADMINISTRACION, Constantes.GruposSeguridad.DIRECCION, Constantes.GruposSeguridad.INFORMATICA}
            Dim configuracion = A.Fake(Of IConfiguracion)
            A.CallTo(Function() configuracion.UsuarioEnGrupo(grupo)).Returns(True)
            Dim vm = New MenuBarViewModel(_resolutor, _navegacion, configuracion, _servicioAutenticacion, _abridorNovedades, _servicioDialogos, A.Fake(Of IClienteApiFactory))
            Assert.AreEqual(Visibility.Visible, vm.FestivosVisible, grupo)
            Assert.IsTrue(vm.FestivosCommand.CanExecute(Nothing), grupo)
        Next
    End Sub

    ' NestoAPI#841: Almacén también (solo los días sin reparto propio)
    <TestMethod()>
    Public Sub MenuBarViewModel_Almacen_VeFestivos()
        Dim configuracion = A.Fake(Of IConfiguracion)
        A.CallTo(Function() configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)).Returns(True)
        Dim vm = New MenuBarViewModel(_resolutor, _navegacion, configuracion, _servicioAutenticacion, _abridorNovedades, _servicioDialogos, A.Fake(Of IClienteApiFactory))
        Assert.AreEqual(Visibility.Visible, vm.FestivosVisible)
        Assert.IsTrue(vm.FestivosCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_FestivosCommand_AbreLaPestanaDeFestivos()
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(True)
        Dim vista As New Object()
        A.CallTo(Function() _resolutor.Resolver(GetType(String))).Returns(vista)
        Dim vm = CrearViewModel()
        vm.RegistrarTipoVista("Festivos", GetType(String))

        vm.FestivosCommand.Execute(Nothing)

        A.CallTo(Sub() _navegacion.AbrirVistaNueva("MainRegion", vista, vista.ToString())).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_NavegarAVistaRegistrada_ActivaVistaEnRegion()
        ' Nesto#490 (4C.4): la pestaña nueva se abre con IServicioNavegacion (nombre único y activarla)
        Dim vista As New Object()
        A.CallTo(Function() _resolutor.Resolver(GetType(Object))).Returns(vista)

        Dim vm = CrearViewModel()
        vm.RegistrarTipoVista("Clientes", GetType(Object))

        vm.ClientesFichaCommand.Execute(Nothing)

        A.CallTo(Sub() _navegacion.AbrirVistaNueva("MainRegion", vista, vista.ToString())).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_NovedadesCommand_AbreNovedadesConElAbridor()
        ' Nesto#490 (4C.5, tramo 3c): el abridor llega por el constructor, no se le pide al contenedor
        Dim vm = CrearViewModel()

        vm.NovedadesCommand.Execute(Nothing)

        A.CallTo(Function() _abridorNovedades.Abrir(A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_ParametrosCommand_AbreElDialogoDeParametrosConElServicioDeDialogos()
        ' Nesto#490 (4C.5, tramo 3c): el servicio de diálogos llega por el constructor, no se le pide al contenedor
        Dim vm = CrearViewModel()

        vm.ParametrosCommand.Execute(Nothing)

        A.CallTo(Sub() _servicioDialogos.ShowDialog("ParametrosUsuarioDialog", A(Of ParametrosDialogo).That.Matches(Function(p) p.ContainsKey("informacion")), A(Of Action(Of ResultadoDialogo)).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

#End Region

#Region "RegistrarTipoVista"

    <TestMethod()>
    Public Sub MenuBarViewModel_RegistrarTipoVista_PermiteNavegar()
        ' Si registramos un tipo de vista, NavegarAVista deberia intentar resolver y añadir
        Dim vm = CrearViewModel()
        vm.RegistrarTipoVista("Comisiones", GetType(Object))

        vm.VendedoresComisionesCommand.Execute(Nothing)

        A.CallTo(Sub() _navegacion.AbrirVistaNueva("MainRegion", A(Of Object).Ignored, A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

#End Region

#Region "Propiedades setter"

    <TestMethod()>
    Public Sub MenuBarViewModel_CambiarFechaInformeInicial_ActualizaValor()
        Dim vm = CrearViewModel()
        Dim nuevaFecha = New Date(2025, 1, 15)
        vm.FechaInformeInicial = nuevaFecha
        Assert.AreEqual(nuevaFecha, vm.FechaInformeInicial)
    End Sub

    <TestMethod()>
    Public Sub MenuBarViewModel_CambiarFechaInformeFinal_ActualizaValor()
        Dim vm = CrearViewModel()
        Dim nuevaFecha = New Date(2025, 6, 30)
        vm.FechaInformeFinal = nuevaFecha
        Assert.AreEqual(nuevaFecha, vm.FechaInformeFinal)
    End Sub

#End Region

#Region "Informes Picking / Packing (RDLC -> QuestPDF, Nesto#340)"

    Private Function CrearViewModelConInformes(servicioInformes As IInformesService) As MenuBarViewModel
        Return New MenuBarViewModel(_resolutor, _navegacion, _configuracion, _servicioAutenticacion, _abridorNovedades, _servicioDialogos, servicioInformes)
    End Function

    <TestMethod()>
    Public Async Function MenuBarViewModel_ObtenerPdfPicking_PideUltimoPickingYDescargaSuPdf() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.LeerUltimoPicking()).Returns(Task.FromResult(98765))
        A.CallTo(Function() servicioInformes.DescargarPickingPdf(A(Of Integer).Ignored, A(Of String).Ignored, A(Of Integer).Ignored)) _
            .Returns(Task.FromResult(New Byte() {1, 2, 3}))
        Dim vm = CrearViewModelConInformes(servicioInformes)

        Dim pdf = Await vm.ObtenerPdfPickingAsync()

        A.CallTo(Function() servicioInformes.LeerUltimoPicking()).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicioInformes.DescargarPickingPdf(98765, "1", 1)).MustHaveHappenedOnceExactly()
        Assert.AreEqual(3, pdf.Length)
    End Function

    <TestMethod()>
    Public Async Function MenuBarViewModel_ObtenerPdfPacking_PideUltimoPickingYDescargaSuPdf() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.LeerUltimoPicking()).Returns(Task.FromResult(22222))
        A.CallTo(Function() servicioInformes.DescargarPackingPdf(A(Of Integer).Ignored, A(Of Integer).Ignored)) _
            .Returns(Task.FromResult(New Byte() {1, 2, 3, 4}))
        Dim vm = CrearViewModelConInformes(servicioInformes)

        Dim pdf = Await vm.ObtenerPdfPackingAsync()

        A.CallTo(Function() servicioInformes.LeerUltimoPicking()).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicioInformes.DescargarPackingPdf(22222, 1)).MustHaveHappenedOnceExactly()
        Assert.AreEqual(4, pdf.Length)
    End Function

#End Region

#Region "CalcularFechasBalance (balances a mes cerrado, 19/08/26)"

    ' Petición Carlos 19/08/26: "Actual" = 1 de enero → último día del mes anterior;
    ' "Anterior" = 1 de enero → último día de dos meses atrás.

    <TestMethod()>
    Public Sub CalcularFechasBalance_Actual_LlegaHastaFinDelMesAnterior()
        Dim fechas = MenuBarViewModel.CalcularFechasBalance("Actual", New Date(2026, 8, 19))

        Assert.AreEqual(New Date(2026, 1, 1), fechas.Desde)
        Assert.AreEqual(New Date(2026, 7, 31), fechas.Hasta)
    End Sub

    <TestMethod()>
    Public Sub CalcularFechasBalance_Anterior_LlegaHastaFinDeDosMesesAtras()
        Dim fechas = MenuBarViewModel.CalcularFechasBalance("Anterior", New Date(2026, 8, 19))

        Assert.AreEqual(New Date(2026, 1, 1), fechas.Desde)
        Assert.AreEqual(New Date(2026, 6, 30), fechas.Hasta)
    End Sub

    <TestMethod()>
    Public Sub CalcularFechasBalance_ActualEnEnero_EsElAnoPasadoCompleto()
        ' El último mes cerrado es diciembre del año pasado: el 1 de enero se toma del año
        ' del cierre, no del año en curso (si no, el rango quedaría invertido).
        Dim fechas = MenuBarViewModel.CalcularFechasBalance("Actual", New Date(2027, 1, 15))

        Assert.AreEqual(New Date(2026, 1, 1), fechas.Desde)
        Assert.AreEqual(New Date(2026, 12, 31), fechas.Hasta)
    End Sub

    <TestMethod()>
    Public Sub CalcularFechasBalance_AnteriorEnEnero_LlegaHastaFinDeNoviembreDelAnoPasado()
        Dim fechas = MenuBarViewModel.CalcularFechasBalance("Anterior", New Date(2027, 1, 15))

        Assert.AreEqual(New Date(2026, 1, 1), fechas.Desde)
        Assert.AreEqual(New Date(2026, 11, 30), fechas.Hasta)
    End Sub

    <TestMethod()>
    Public Sub CalcularFechasBalance_FinDeMesConDistintasLongitudes_CalculaElUltimoDiaReal()
        ' Marzo tiene 31 y febrero 28 (2026 no es bisiesto): comprueba el AddDays(-1).
        Dim actual = MenuBarViewModel.CalcularFechasBalance("Actual", New Date(2026, 4, 10))
        Dim anterior = MenuBarViewModel.CalcularFechasBalance("Anterior", New Date(2026, 4, 10))

        Assert.AreEqual(New Date(2026, 3, 31), actual.Hasta)
        Assert.AreEqual(New Date(2026, 2, 28), anterior.Hasta)
    End Sub

#End Region

#Region "Nesto#622: informes PDF en fichero temporal único"

    <TestMethod()>
    Public Sub RutaPdfTemporal_LlevaMarcaDeTiempo_ParaNoChocarConElPdfAbierto()
        ' Reina (05/11/26): el informe de ubicaciones se escribía siempre en el mismo fichero y, con el visor abierto,
        ' el segundo clic reventaba con «being used by another process».
        Dim ruta = MenuBarViewModel.RutaPdfTemporal("InformeUbicacionesInventario", New Date(2026, 11, 5, 11, 22, 12))

        Assert.IsTrue(ruta.EndsWith("InformeUbicacionesInventario_20261105_112212.pdf"), ruta)
        Assert.IsTrue(ruta.StartsWith(IO.Path.GetTempPath), ruta)
    End Sub

    <TestMethod()>
    Public Sub RutaPdfTemporal_DosInformesEnSegundosDistintos_NoCoinciden()
        Dim primera = MenuBarViewModel.RutaPdfTemporal("InformePicking", New Date(2026, 11, 5, 11, 22, 12))
        Dim segunda = MenuBarViewModel.RutaPdfTemporal("InformePicking", New Date(2026, 11, 5, 11, 22, 13))

        Assert.AreNotEqual(primera, segunda)
    End Sub

#End Region

#Region "Sugerencia 1533: resumen de ventas con Unión Láser aparte (botón desplegable)"

    <TestMethod()>
    Public Async Function VentasUnionLaser_MismasFechasQueElOficial_YOtroFichero() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.DescargarResumenVentasUnionLaserPdf(A(Of Date).Ignored, A(Of Date).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New Byte() {1, 2}))
        Dim vm = CrearViewModelConInformes(servicioInformes)
        vm.OpcionesFechas = "Personalizar"
        vm.FechaInformeInicial = New Date(2026, 1, 1)
        vm.FechaInformeFinal = New Date(2026, 11, 30)
        Dim abierto As String = Nothing
        vm.AbrirPdf = Sub(nombre, pdf) abierto = nombre

        Await vm.GenerarInformeVentasGrupoAsync(separarUnionLaser:=True)

        A.CallTo(Function() servicioInformes.DescargarResumenVentasUnionLaserPdf(New Date(2026, 1, 1), New Date(2026, 11, 30), True)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicioInformes.DescargarResumenVentasPdf(A(Of Date).Ignored, A(Of Date).Ignored, A(Of Boolean).Ignored)).MustNotHaveHappened()
        Assert.AreEqual(MenuBarViewModel.FICHERO_INFORME_VENTAS_UNION_LASER, abierto)
        Assert.AreNotEqual(MenuBarViewModel.FICHERO_INFORME_VENTAS, abierto, "No pisa el oficial si están los dos abiertos")
        Assert.IsNotNull(vm.VentasEmpresasUnionLaserCommand)
    End Function

    <TestMethod()>
    Public Async Function VentasUnionLaser_LaApiDiceQueNo_SuTextoTalCual() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.DescargarResumenVentasUnionLaserPdf(A(Of Date).Ignored, A(Of Date).Ignored, A(Of Boolean).Ignored)) _
            .ThrowsAsync(New Exception("El resumen con Unión Láser aparte solo está disponible para periodos desde el 01/01/2022."))
        Dim vm = CrearViewModelConInformes(servicioInformes)
        Dim abierto As String = Nothing
        vm.AbrirPdf = Sub(nombre, pdf) abierto = nombre

        Await vm.GenerarInformeVentasGrupoAsync(separarUnionLaser:=True)

        A.CallTo(Sub() _servicioDialogos.ShowError("El resumen con Unión Láser aparte solo está disponible para periodos desde el 01/01/2022.")).MustHaveHappened()
        Assert.IsNull(abierto)
    End Function

    <TestMethod()>
    Public Sub FechasInformeVentas_LasDeSiempre()
        Dim ahora As New Date(2026, 12, 1, 10, 0, 0)
        Dim actual = MenuBarViewModel.FechasInformeVentas("Actual", ahora, Date.MinValue, Date.MinValue)
        Assert.AreEqual(New Date(2026, 12, 1), actual.Desde)
        Assert.AreEqual(New Date(2026, 12, 31), actual.Hasta)
        Assert.IsFalse(actual.SoloFacturas)
        Dim anterior = MenuBarViewModel.FechasInformeVentas("Anterior", ahora, Date.MinValue, Date.MinValue)
        Assert.AreEqual(New Date(2026, 11, 1), anterior.Desde)
        Assert.AreEqual(New Date(2026, 11, 30), anterior.Hasta)
        Assert.IsTrue(anterior.SoloFacturas)
        Dim otra = MenuBarViewModel.FechasInformeVentas("Personalizar", ahora, New Date(2025, 1, 1), New Date(2025, 6, 30))
        Assert.AreEqual(New Date(2025, 1, 1), otra.Desde)
        Assert.AreEqual(New Date(2025, 6, 30), otra.Hasta)
        Assert.IsTrue(otra.SoloFacturas)
    End Sub

    <TestMethod()>
    Public Sub UrlResumenVentasPdf_ConYSinUnionLaser()
        Dim oficial = InformesService.UrlResumenVentasPdf(New Date(2026, 11, 1), New Date(2026, 11, 30), True, False)
        Assert.AreEqual("Informes/ResumenVentas/Pdf?fechaDesde=2026-11-01&fechaHasta=2026-11-30&soloFacturas=true", oficial)
        Assert.AreEqual(oficial & "&separarUnionLaser=true", InformesService.UrlResumenVentasPdf(New Date(2026, 11, 1), New Date(2026, 11, 30), True, True))
    End Sub

#End Region

#Region "Carlos 02/12/26: Explotación por sedes (como el balance)"

    Private Function CrearViewModelExplotacion(servicioInformes As IInformesService, abiertos As List(Of String)) As MenuBarViewModel
        Dim vm = CrearViewModelConInformes(servicioInformes)
        vm.AbrirPdf = Sub(nombre, pdf) abiertos.Add(nombre)
        vm.IndicarOcupado = Sub(ocupado)
                            End Sub
        Return vm
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_FechasDelComboComoElBalance_SinEmpresa_YAbreElPdf() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(A(Of Date).Ignored, A(Of Date).Ignored)) _
            .Returns(Task.FromResult(New Byte() {1, 2, 3}))
        Dim abiertos As New List(Of String)
        Dim vm = CrearViewModelExplotacion(servicioInformes, abiertos)
        vm.OpcionesFechas = "Anterior"
        Dim esperadas = MenuBarViewModel.CalcularFechasBalance("Anterior", Today)

        Await vm.GenerarInformeExplotacionSedesAsync()

        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(esperadas.Desde, esperadas.Hasta)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicioInformes.DescargarBalancePdf(A(Of String).Ignored, A(Of String).Ignored, A(Of Date).Ignored, A(Of Date).Ignored)).MustNotHaveHappened()
        Assert.AreEqual(1, abiertos.Count)
        Assert.IsTrue(abiertos(0).StartsWith("CuentaExplotacionSedes_") AndAlso abiertos(0).EndsWith(".pdf"), abiertos(0))
        Assert.IsFalse(vm.GenerandoInformeContable)
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_Personalizar_LasDosFechasElegidas_YNoMiraIncluirGlobal() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(A(Of Date).Ignored, A(Of Date).Ignored)) _
            .Returns(Task.FromResult(New Byte() {1}))
        Dim abiertos As New List(Of String)
        Dim vm = CrearViewModelExplotacion(servicioInformes, abiertos)
        vm.OpcionesFechas = "Personalizar"
        vm.FechaInformeInicial = New Date(2026, 1, 1)
        vm.FechaInformeFinal = New Date(2026, 10, 31)
        vm.IncluirGlobalEnBalances = True

        Await vm.GenerarInformeExplotacionSedesAsync()

        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(New Date(2026, 1, 1), New Date(2026, 10, 31))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_LaApiDiceQueNo_SuTextoYNoAbreNada() As Task
        For Each texto In {"No tiene permiso para ver la cuenta de explotación por sedes.",
                           "La fecha desde no puede ser posterior a la fecha hasta.",
                           InformesService.MENSAJE_INFORME_NO_ESTA_EN_EL_SERVIDOR,
                           "El servidor no ha podido generar el informe (500 InternalServerError)."}
            Dim servicioInformes = A.Fake(Of IInformesService)()
            A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(A(Of Date).Ignored, A(Of Date).Ignored)) _
                .ThrowsAsync(New Exception(texto))
            Dim abiertos As New List(Of String)
            Dim vm = CrearViewModelExplotacion(servicioInformes, abiertos)

            Await vm.GenerarInformeExplotacionSedesAsync()

            A.CallTo(Sub() _servicioDialogos.ShowError(texto)).MustHaveHappenedOnceExactly()
            Assert.AreEqual(0, abiertos.Count, texto)
            Assert.IsFalse(vm.GenerandoInformeContable, texto)
            Assert.IsTrue(vm.ExplotacionSedesCommand.CanExecute(Nothing), "Tras el error se puede volver a pedir")
        Next
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_MientrasSeGenera_NoSeLanzaDosVeces_YLosTresBotonesSeApagan() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        Dim pendiente As New TaskCompletionSource(Of Byte())
        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(A(Of Date).Ignored, A(Of Date).Ignored)) _
            .Returns(pendiente.Task)
        Dim abiertos As New List(Of String)
        Dim vm = CrearViewModelExplotacion(servicioInformes, abiertos)
        Dim ocupado As New List(Of Boolean)
        vm.IndicarOcupado = Sub(o) ocupado.Add(o)

        Dim primera = vm.GenerarInformeExplotacionSedesAsync()
        Assert.IsTrue(vm.GenerandoInformeContable)
        Assert.IsFalse(vm.ExplotacionSedesCommand.CanExecute(Nothing))
        Assert.IsFalse(vm.BalancePymesCommand.CanExecute(Nothing))
        Assert.IsFalse(vm.PerdidasGananciasCommand.CanExecute(Nothing))
        Await vm.GenerarInformeExplotacionSedesAsync()
        Await vm.GenerarInformeBalanceAsync("BPY", "BalancePymes")
        pendiente.SetResult(New Byte() {1})
        Await primera

        A.CallTo(Function() servicioInformes.DescargarCuentaExplotacionSedesPdf(A(Of Date).Ignored, A(Of Date).Ignored)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicioInformes.DescargarBalancePdf(A(Of String).Ignored, A(Of String).Ignored, A(Of Date).Ignored, A(Of Date).Ignored)).MustNotHaveHappened()
        Assert.AreEqual(1, abiertos.Count)
        CollectionAssert.AreEqual(New List(Of Boolean) From {True, False}, ocupado, "Cursor de espera mientras se genera")
        Assert.IsTrue(vm.ExplotacionSedesCommand.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function Balance_SiLaApiFalla_SeAvisaYNoAbreNada_YConGlobalPideLasDosEmpresas() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.DescargarBalancePdf(A(Of String).Ignored, A(Of String).Ignored, A(Of Date).Ignored, A(Of Date).Ignored)) _
            .ThrowsAsync(New Exception("Error al obtener el PDF del balance: InternalServerError"))
        Dim abiertos As New List(Of String)
        Dim vm = CrearViewModelExplotacion(servicioInformes, abiertos)
        vm.IncluirGlobalEnBalances = True
        Dim esperadas = MenuBarViewModel.CalcularFechasBalance("Actual", Today)

        Await vm.GenerarInformeBalanceAsync("PGP", "PerdidasGananciasPymes")

        A.CallTo(Function() servicioInformes.DescargarBalancePdf("1,3", "PGP", esperadas.Desde, esperadas.Hasta)).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() _servicioDialogos.ShowError("Error al obtener el PDF del balance: InternalServerError")).MustHaveHappenedOnceExactly()
        Assert.AreEqual(0, abiertos.Count)
    End Function

    <TestMethod()>
    Public Sub FechasBalance_PersonalizarLasElegidas_SiNoAMesCerrado()
        Dim hoy As New Date(2026, 12, 2)
        Dim personalizadas = MenuBarViewModel.FechasBalance("Personalizar", hoy, New Date(2025, 3, 1), New Date(2025, 9, 30))
        Assert.AreEqual(New Date(2025, 3, 1), personalizadas.Desde)
        Assert.AreEqual(New Date(2025, 9, 30), personalizadas.Hasta)
        Dim actual = MenuBarViewModel.FechasBalance("Actual", hoy, Date.MinValue, Date.MinValue)
        Assert.AreEqual(New Date(2026, 1, 1), actual.Desde)
        Assert.AreEqual(New Date(2026, 11, 30), actual.Hasta)
    End Sub

    <TestMethod()>
    Public Sub UrlCuentaExplotacionSedesPdf_SoloLasFechas()
        Assert.AreEqual("Informes/CuentaExplotacionSedes/Pdf?desde=2026-01-01&hasta=2026-11-30",
                        InformesService.UrlCuentaExplotacionSedesPdf(New Date(2026, 1, 1), New Date(2026, 11, 30)))
    End Sub

#End Region

#Region "Carlos 02/12/26: «Explotación por sedes» visible según la API"

    <TestMethod()>
    Public Async Function ExplotacionSedes_LaApiDiceQueSi_SeVeElBotonYElGrupo_SinLosBalances() As Task
        A.CallTo(Function() _configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(False)
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.PuedeVerCuentaExplotacionSedes()).Returns(Task.FromResult(True))
        Dim vm = CrearViewModelConInformes(servicioInformes)

        Await vm.ComprobarPermisoExplotacionSedesAsync()

        Assert.AreEqual(Visibility.Visible, vm.ExplotacionSedesVisible)
        Assert.AreEqual(Visibility.Visible, vm.GrupoContabilidadVisible)
        If vm.VentasEmpresasVisible <> Visibility.Visible Then
            Assert.AreEqual(Visibility.Collapsed, vm.BalancesVisible, "Los balances siguen con su criterio")
        End If
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_LaApiDiceQueNo_Oculto() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.PuedeVerCuentaExplotacionSedes()).Returns(Task.FromResult(False))
        Dim vm = CrearViewModelConInformes(servicioInformes)

        Await vm.ComprobarPermisoExplotacionSedesAsync()

        Assert.AreEqual(Visibility.Collapsed, vm.ExplotacionSedesVisible)
    End Function

    <TestMethod()>
    Public Async Function ExplotacionSedes_LaLlamadaFalla_Oculto_SinLanzar() As Task
        Dim servicioInformes = A.Fake(Of IInformesService)()
        A.CallTo(Function() servicioInformes.PuedeVerCuentaExplotacionSedes()).ThrowsAsync(New Exception("Error al obtener: NotFound"))
        Dim vm = CrearViewModelConInformes(servicioInformes)
        vm.ExplotacionSedesVisible = Visibility.Visible

        Await vm.ComprobarPermisoExplotacionSedesAsync()

        Assert.AreEqual(Visibility.Collapsed, vm.ExplotacionSedesVisible)
    End Function

    <TestMethod()>
    Public Sub GrupoContabilidad_ConLosBalances_SeVeAunqueLaApiDigaQueNo()
        Dim vm = CrearViewModelConInformes(A.Fake(Of IInformesService)())
        vm.VentasEmpresasVisible = Visibility.Visible
        vm.ExplotacionSedesVisible = Visibility.Collapsed

        Assert.AreEqual(Visibility.Visible, vm.GrupoContabilidadVisible)
        Assert.AreEqual(Visibility.Visible, vm.BalancesVisible)
    End Sub

#End Region

End Class

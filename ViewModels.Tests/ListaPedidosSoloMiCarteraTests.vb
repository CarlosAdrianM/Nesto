Imports System.Collections.ObjectModel
Imports System.Threading.Tasks
Imports ControlesUsuario.Dialogs
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel
Imports Nesto.Modulos.PedidoVenta.ViewModels
Imports CommunityToolkit.Mvvm.Messaging

''' <summary>
''' Sugerencia 1606 (Paloma, Carlos 04/12/26): casilla «Solo mi cartera» en la lista de pedidos. Desde el 02/12/26 la lista trae también
''' los pedidos que CREÓ el usuario aunque el vendedor sea otro; marcada, la API no los añade (soloCartera=true). Desmarcada por defecto:
''' la URL de siempre.
''' </summary>
<TestClass()>
Public Class ListaPedidosSoloMiCarteraTests

    Private _servicio As IPedidoVentaService
    Private _configuracion As IConfiguracion

    <TestInitialize()>
    Public Sub Initialize()
        _servicio = A.Fake(Of IPedidoVentaService)()
        _configuracion = A.Fake(Of IConfiguracion)()
        A.CallTo(Function() _configuracion.leerParametro("1", "Vendedor")).Returns(Task.FromResult("PA"))
        A.CallTo(Function() _configuracion.leerParametro("1", "PermitirVerTodosLosPedidos")).Returns(Task.FromResult("0"))
        A.CallTo(Function() _servicio.cargarListaPedidos(A(Of String).Ignored, A(Of Boolean).Ignored, A(Of Boolean).Ignored, A(Of Boolean).Ignored)).
            Returns(Task.FromResult(New ObservableCollection(Of ResumenPedido) From {New ResumenPedido With {.empresa = "1", .numero = 931675}}))
    End Sub

    Private Function CrearViewModel() As ListaPedidosVentaViewModel
        Return New ListaPedidosVentaViewModel(_configuracion, _servicio, New WeakReferenceMessenger(), A.Fake(Of IServicioDialogos)(), A.Fake(Of IServicioNavegacion)())
    End Function

    <TestMethod()>
    Public Sub PorDefecto_Desmarcada_YLaListaComoSiempre()
        Dim vm = CrearViewModel()

        vm.cmdCargarListaPedidos.Execute(Nothing)

        Assert.IsFalse(vm.mostrarSoloMiCartera)
        A.CallTo(Function() _servicio.cargarListaPedidos("PA", A(Of Boolean).Ignored, False, False)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub AlMarcarla_VuelveAPedirLaListaSoloConSuCartera_YQuitaLasOtrasCasillas()
        Dim vm = CrearViewModel()
        vm.cmdCargarListaPedidos.Execute(Nothing)
        vm.mostrarSoloPendientes = True

        vm.mostrarSoloMiCartera = True

        A.CallTo(Function() _servicio.cargarListaPedidos("PA", A(Of Boolean).Ignored, False, True)).MustHaveHappenedOnceExactly()
        Assert.IsFalse(vm.mostrarSoloPendientes)
    End Sub

    <TestMethod()>
    Public Sub ConPresupuestos_TambienSoloSuCartera()
        Dim vm = CrearViewModel()
        vm.mostrarSoloMiCartera = True

        vm.mostrarPresupuestos = True

        A.CallTo(Function() _servicio.cargarListaPedidos("PA", A(Of Boolean).Ignored, True, True)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub Url_SinMarcar_LaDeSiempre()
        Assert.AreEqual("PedidosVenta?vendedor=PA", PedidoVentaService.UrlListaPedidos("PA", False, False))
        Assert.AreEqual("PedidosVenta?vendedor=PA&estado=-3", PedidoVentaService.UrlListaPedidos("PA", True, False))
        Assert.AreEqual("PedidosVenta?vendedor=", PedidoVentaService.UrlListaPedidos("", False, False))
    End Sub

    <TestMethod()>
    Public Sub Url_Marcada_ConSoloCartera()
        Assert.AreEqual("PedidosVenta?vendedor=PA&soloCartera=true", PedidoVentaService.UrlListaPedidos("PA", False, True))
        Assert.AreEqual("PedidosVenta?vendedor=PA&estado=-3&soloCartera=true", PedidoVentaService.UrlListaPedidos("PA", True, True))
    End Sub

End Class

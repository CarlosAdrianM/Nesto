Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports CommunityToolkit.Mvvm.Messaging
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks
Imports ControlesUsuario.Dialogs

''' <summary>
''' Novedad 1564 (Carlos 10/12/26): «Pagar todo y servir lo que falta» en un pedido de tienda. La clienta paga todo, se lleva lo que hay
''' y lo que falta se le sirve por ruta desde Algete o recogiéndolo en la tienda. La API calcula; Nesto elige la entrega, enseña el ensayo y
''' confirma. Datos inventados.
''' </summary>
<TestClass()>
Public Class DetallePedidoViewModelPagarTodoTests

    Private Const NUMERO_PEDIDO As Integer = 900001
    Private servicio As IPedidoVentaService
    Private dialogService As IServicioDialogos

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IPedidoVentaService)
        dialogService = A.Fake(Of IServicioDialogos)
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(True)
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, A(Of String).Ignored, True, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            Returns(Task.FromResult(New ResultadoPagarTodoYServirLoQueFaltaDTO With {
                .Ensayo = True, .Mensaje = "Se facturará y se cobrará todo el pedido 900001… ¿Continuar?", .UnidadesQuedan = 29}))
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, A(Of String).Ignored, False, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            Returns(Task.FromResult(New ResultadoPagarTodoYServirLoQueFaltaDTO With {.Mensaje = "Hecho: quedan 29."}))
    End Sub

    Private Function CrearVm(Optional puedeFacturar As Boolean = True) As DetallePedidoViewModel
        Dim vm = New DetallePedidoViewModel(A.Fake(Of IServicioNavegacion), A.Fake(Of IConfiguracion), servicio, New WeakReferenceMessenger(),
                                            dialogService, A.Fake(Of IAbridorPedidos), A.Fake(Of IServicioAutenticacion))
        vm.EsGrupoQuePuedeFacturar = puedeFacturar
        Return vm
    End Function

    Private Shared Function Linea(Optional almacen As String = "ALC", Optional estado As Short = 1, Optional picking As Integer = 0,
                                  Optional cantidad As Integer = 41, Optional yaFacturado As Boolean = False) As LineaPedidoVentaDTO
        Return New LineaPedidoVentaDTO With {.Producto = "P1", .tipoLinea = 1, .Cantidad = cantidad, .estado = estado, .picking = picking,
            .almacen = almacen, .yaFacturado = yaFacturado}
    End Function

    Private Shared Function Pedido(Optional numero As Integer = NUMERO_PEDIDO, Optional notaEntrega As Boolean = False,
                                   Optional lineas As IEnumerable(Of LineaPedidoVentaDTO) = Nothing) As PedidoVentaWrapper
        Return New PedidoVentaWrapper(New PedidoVentaDTO With {
            .empresa = "1", .numero = numero, .cliente = "99001", .contacto = "0", .notaEntrega = notaEntrega,
            .Lineas = New ObservableCollection(Of LineaPedidoVentaDTO)(If(lineas, {Linea()}))})
    End Function

#Region "Cuándo se ve"
    <TestMethod()>
    Public Sub Boton_PedidoDeTiendaConLineasVivas_SeVe_PeroSinElegirEntregaNoSePuedePulsar()
        Dim vm = CrearVm()
        vm.pedido = Pedido()

        Assert.IsTrue(vm.PuedePagarTodoYServirLoQueFalta)
        Assert.IsFalse(vm.PagarTodoYServirLoQueFaltaCommand.CanExecute(Nothing), "Hay que elegir antes cómo se sirve lo que falta")

        vm.EntregaRecogeEnTienda = True
        Assert.AreEqual(EntregasLoQueFalta.RECOGE_EN_TIENDA, vm.EntregaLoQueFalta)
        Assert.IsTrue(vm.PagarTodoYServirLoQueFaltaCommand.CanExecute(Nothing))

        vm.EntregaPorRuta = True
        Assert.AreEqual(EntregasLoQueFalta.RUTA, vm.EntregaLoQueFalta)
        Assert.IsFalse(vm.EntregaRecogeEnTienda)
    End Sub

    <TestMethod()>
    Public Sub Boton_NoSeVe_EnAlgete_NotaPresupuestoSinGrabarConPickingOSinPermiso()
        Dim vm = CrearVm()
        vm.pedido = Pedido(lineas:={Linea("ALG")})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Algete")

        vm.pedido = Pedido(lineas:={Linea("ALC"), Linea("ALG")})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Alguna línea de Algete")

        vm.pedido = Pedido(notaEntrega:=True)
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Nota de entrega")

        vm.pedido = Pedido(lineas:={Linea(estado:=-3)})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Presupuesto")

        vm.pedido = Pedido(numero:=0)
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Sin grabar")

        vm.pedido = Pedido(lineas:={Linea(picking:=123)})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Con picking")

        vm.pedido = Pedido(lineas:={Linea(estado:=2)})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Ya albaranado")

        vm.pedido = Pedido(lineas:={Linea(yaFacturado:=True)})
        Assert.IsFalse(vm.PuedePagarTodoYServirLoQueFalta, "Ya facturado")

        Dim sinPermiso = CrearVm(puedeFacturar:=False)
        sinPermiso.pedido = Pedido()
        Assert.IsFalse(sinPermiso.PuedePagarTodoYServirLoQueFalta, "Sin permiso de facturar")
    End Sub

    <TestMethod()>
    Public Sub OtroPedido_SeVuelveAElegirLaEntrega()
        Dim vm = CrearVm()
        vm.pedido = Pedido()
        vm.EntregaPorRuta = True

        vm.pedido = Pedido(numero:=900002)

        Assert.IsNull(vm.EntregaLoQueFalta)
        Assert.IsFalse(vm.EntregaPorRuta)
    End Sub
#End Region

#Region "Pagar todo"
    <TestMethod()>
    Public Async Function Pagar_Confirmado_EnsayoConfirmacionEscrituraYRecarga() As Task
        Dim vm = CrearVm()
        vm.pedido = Pedido()
        vm.EntregaRecogeEnTienda = True

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, "RecogeEnTienda", True, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustHaveHappenedOnceExactly().
            Then(A.CallTo(Function() dialogService.ShowConfirmationAnswer("Pagar todo y servir lo que falta",
                "Se facturará y se cobrará todo el pedido 900001… ¿Continuar?")).MustHaveHappened()).
            Then(A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, "RecogeEnTienda", False, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustHaveHappened()).
            Then(A.CallTo(Function() servicio.cargarPedido("1", NUMERO_PEDIDO)).MustHaveHappened())
        A.CallTo(Sub() dialogService.ShowNotification("Pagar todo y servir lo que falta", "Hecho: quedan 29.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Pagar_NoConfirmado_NoEscribe() As Task
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)
        Dim vm = CrearVm()
        vm.pedido = Pedido()
        vm.EntregaPorRuta = True

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, "Ruta", True, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored, False, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Pagar_LaApiDiceQueHayStockParaTodo_LoEnsenaYNoPregunta() As Task
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, "Ruta", True, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            ThrowsAsync(New Exception("Hay stock en la tienda para todo el pedido. Si hay que enviarlo por ruta, hágalo como un pedido del almacén de Algete."))
        Dim vm = CrearVm()
        vm.pedido = Pedido()
        vm.EntregaPorRuta = True

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("Hay stock en la tienda para todo el pedido."))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored, False, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Pagar_FallaAlEscribir_LoDiceYNoRecarga() As Task
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta("1", NUMERO_PEDIDO, "RecogeEnTienda", False, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            ThrowsAsync(New Exception("La línea 1 del pedido 900001 ha cambiado mientras tanto."))
        Dim vm = CrearVm()
        vm.pedido = Pedido()
        vm.EntregaRecogeEnTienda = True

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("ha cambiado mientras tanto"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.cargarPedido(A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Pagar_SinElegirEntrega_NoHaceNada() As Task
        Dim vm = CrearVm()
        vm.pedido = Pedido()

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored, A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Sub Confirmacion_LlevaLosAvisosDeLaApi()
        Dim texto = DetallePedidoViewModel.TextoConfirmacionPagarTodo(New ResultadoPagarTodoYServirLoQueFaltaDTO With {
            .Mensaje = "Mensaje", .Avisos = New List(Of String) From {"No se sabe cuándo es la próxima reposición."}})

        Assert.AreEqual("Mensaje" & vbCrLf & vbCrLf & "Avisos:" & vbCrLf & "  · No se sabe cuándo es la próxima reposición.", texto)
        Assert.AreEqual("Solo", DetallePedidoViewModel.TextoConfirmacionPagarTodo(New ResultadoPagarTodoYServirLoQueFaltaDTO With {.Mensaje = "Solo"}))
    End Sub
#End Region

#Region "No se lo lleva hoy (novedad 1711)"
    Private Shared Function LineaN(id As Integer, producto As String, cantidad As Integer, Optional almacen As String = "REI") As LineaPedidoVentaDTO
        Return New LineaPedidoVentaDTO With {.id = id, .Producto = producto, .texto = "Texto " & producto, .tipoLinea = 1, .Cantidad = cantidad,
            .estado = 1, .picking = 0, .almacen = almacen}
    End Function

    <TestMethod()>
    Public Sub Lista_LasLineasVivasSinMarcar_YAlRecargarSeDesmarcan()
        Dim vm = CrearVm()
        Dim texto = LineaN(3, "TXT", 1)
        texto.tipoLinea = 0
        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2), LineaN(2, "43951", 1), texto})

        Assert.AreEqual(2, vm.LineasNoSeLlevaHoy.Count)
        Assert.IsTrue(vm.LineasNoSeLlevaHoy.All(Function(l) Not l.NoSeLlevaHoy), "Sin marcar por defecto")
        Assert.AreEqual(2, vm.LineasNoSeLlevaHoy(0).Unidades, "Por defecto, la línea entera")

        vm.LineasNoSeLlevaHoy(0).NoSeLlevaHoy = True
        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2), LineaN(2, "43951", 1)})

        Assert.IsTrue(vm.LineasNoSeLlevaHoy.All(Function(l) Not l.NoSeLlevaHoy), "Recargado: desmarcado")
    End Sub

    <TestMethod()>
    Public Sub Lista_SinPermisoOAlgete_Vacia()
        Dim vm = CrearVm(puedeFacturar:=False)
        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2)})
        Assert.AreEqual(0, vm.LineasNoSeLlevaHoy.Count)

        vm.EsGrupoQuePuedeFacturar = True
        Assert.AreEqual(1, vm.LineasNoSeLlevaHoy.Count, "El permiso llega después: aparecen")

        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2, "ALG")})
        Assert.AreEqual(0, vm.LineasNoSeLlevaHoy.Count)
    End Sub

    <TestMethod()>
    Public Sub Unidades_SiempreEntreUnaYLaCantidad()
        Dim l = New LineaNoSeLlevaHoyViewModel(1, "33253", "Texto", 3)
        l.Unidades = 0
        Assert.AreEqual(1, l.Unidades)
        l.Unidades = 9
        Assert.AreEqual(3, l.Unidades)
        l.Unidades = 2
        Assert.AreEqual(2, l.Unidades)
    End Sub

    <TestMethod()>
    Public Async Function Pagar_LaMismaListaEnElEnsayoYEnElDeVerdad() As Task
        Dim enviadas As New List(Of List(Of LineaNoSeLlevaHoyDTO))
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored,
            A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            Invokes(Sub(e As String, p As Integer, en As String, ens As Boolean, l As IEnumerable(Of LineaNoSeLlevaHoyDTO)) enviadas.Add(l.ToList())).
            Returns(Task.FromResult(New ResultadoPagarTodoYServirLoQueFaltaDTO With {.Mensaje = "¿Continuar?"}))
        Dim vm = CrearVm()
        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2), LineaN(2, "43951", 1)})
        vm.EntregaRecogeEnTienda = True
        vm.LineasNoSeLlevaHoy(0).NoSeLlevaHoy = True
        vm.LineasNoSeLlevaHoy(0).Unidades = 1

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        Assert.AreEqual(2, enviadas.Count, "Ensayo y de verdad")
        For Each lista In enviadas
            Assert.AreEqual(1, lista.Single().NumeroOrden)
            Assert.AreEqual(1, lista.Single().Unidades)
        Next
    End Function

    <TestMethod()>
    Public Async Function Pagar_SinMarcarNada_ListaVacia() As Task
        Dim enviadas As New List(Of List(Of LineaNoSeLlevaHoyDTO))
        A.CallTo(Function() servicio.PagarTodoYServirLoQueFalta(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored,
            A(Of IEnumerable(Of LineaNoSeLlevaHoyDTO)).Ignored)).
            Invokes(Sub(e As String, p As Integer, en As String, ens As Boolean, l As IEnumerable(Of LineaNoSeLlevaHoyDTO)) enviadas.Add(l.ToList())).
            Returns(Task.FromResult(New ResultadoPagarTodoYServirLoQueFaltaDTO With {.Mensaje = "¿Continuar?"}))
        Dim vm = CrearVm()
        vm.pedido = Pedido(lineas:={LineaN(1, "33253", 2)})
        vm.EntregaPorRuta = True

        Await vm.PagarTodoYServirLoQueFaltaAsync()

        Assert.IsTrue(enviadas.All(Function(l) l.Count = 0))
    End Function

    <TestMethod()>
    Public Sub Cuerpo_SinLineas_ElDeAntes_ConLineas_LasLleva()
        Assert.AreEqual("{""Entrega"":""Ruta"",""Ensayo"":true}", PedidoVentaService.CuerpoPagarTodo("Ruta", True, Nothing))
        Assert.AreEqual("{""Entrega"":""Ruta"",""Ensayo"":true}", PedidoVentaService.CuerpoPagarTodo("Ruta", True, New List(Of LineaNoSeLlevaHoyDTO)))
        Assert.AreEqual("{""Entrega"":""RecogeEnTienda"",""Ensayo"":false,""NoSeLlevaHoy"":[{""NumeroOrden"":3,""Unidades"":2}]}",
            PedidoVentaService.CuerpoPagarTodo("RecogeEnTienda", False, {New LineaNoSeLlevaHoyDTO With {.NumeroOrden = 3, .Unidades = 2}}))
    End Sub
#End Region

End Class

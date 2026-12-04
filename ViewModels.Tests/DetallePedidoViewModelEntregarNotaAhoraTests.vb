Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports CommunityToolkit.Mvvm.Messaging
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks
Imports ControlesUsuario.Dialogs

''' <summary>
''' Sugerencia 1608 (incidencia 1607, Carlos 04/12/26: «Sí, con impresión»): «Entregar ahora» en el panel de una nota de entrega que
''' se da en mano en la tienda. Caso real: NE931675 (nota automática del 931633 con lo ya facturado, ALC, línea en curso sin picking).
''' </summary>
<TestClass()>
Public Class DetallePedidoViewModelEntregarNotaAhoraTests

    Private servicio As IPedidoVentaService
    Private dialogService As IServicioDialogos
    Private impresion As IServicioImpresionDocumentos

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IPedidoVentaService)
        dialogService = A.Fake(Of IServicioDialogos)
        impresion = A.Fake(Of IServicioImpresionDocumentos)
        A.CallTo(Function() impresion.ImprimirNotasEntrega(A(Of IEnumerable(Of NotaEntregaCreadaDTO)).Ignored)).
            Returns(Task.FromResult(New ResultadoImpresion With {.DocumentosImpresos = 1}))
        A.CallTo(Function() servicio.CargarDocumentoNotaEntrega("1", 931675)).Returns(Task.FromResult(New Byte() {1, 2, 3}))
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(True)
    End Sub

    Private Function CrearVm(Optional puedeFacturar As Boolean = True) As DetallePedidoViewModel
        Dim vm = New DetallePedidoViewModel(A.Fake(Of IServicioNavegacion), A.Fake(Of IConfiguracion), servicio, New WeakReferenceMessenger(),
                                            dialogService, A.Fake(Of IAbridorPedidos), A.Fake(Of IServicioAutenticacion))
        vm.ServicioImpresion = impresion
        vm.EsGrupoQuePuedeFacturar = puedeFacturar
        Return vm
    End Function

    Private Shared Function Linea(estado As Short, Optional picking As Integer = 0) As LineaPedidoVentaDTO
        Return New LineaPedidoVentaDTO With {.estado = estado, .picking = picking, .almacen = "ALC"}
    End Function

    Private Shared Function Nota(Optional tipo As String = Nothing, Optional numero As Integer = 931675, Optional notaEntrega As Boolean = True,
                                 Optional lineas As IEnumerable(Of LineaPedidoVentaDTO) = Nothing) As PedidoVentaWrapper
        Return New PedidoVentaWrapper(New PedidoVentaDTO With {
            .empresa = "1", .numero = numero, .cliente = "15191", .contacto = "0", .notaEntrega = notaEntrega,
            .tipoNotaEntrega = tipo,
            .Lineas = New ObservableCollection(Of LineaPedidoVentaDTO)(If(lineas, {Linea(1)}))})
    End Function

#Region "Cuándo se ve"
    <TestMethod()>
    Public Sub Boton_NotaDeEntregaEnCursoSinPicking_SeVe()
        Dim vm = CrearVm()
        vm.pedido = Nota("Entrega")

        Assert.IsTrue(vm.PuedeEntregarNotaAhora)
        Assert.IsTrue(vm.EntregarNotaAhoraCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Sub Boton_ConPicking_NoSeVe()
        Dim vm = CrearVm()
        vm.pedido = Nota(lineas:={Linea(1, picking:=48123)})

        Assert.IsFalse(vm.PuedeEntregarNotaAhora)
    End Sub

    <TestMethod()>
    Public Sub Boton_SinNadaEnCurso_NoSeVe()
        Dim vm = CrearVm()
        vm.pedido = Nota(lineas:={Linea(-2), Linea(-1)})

        Assert.IsFalse(vm.PuedeEntregarNotaAhora)
    End Sub

    <TestMethod()>
    Public Sub Boton_NotaDeRecogida_PedidoNormal_SinGrabar_OSinPermiso_NoSeVe()
        Dim vm = CrearVm()
        vm.pedido = Nota("Recogida")
        Assert.IsFalse(vm.PuedeEntregarNotaAhora, "Recogida")

        vm.pedido = Nota(numero:=931633, notaEntrega:=False)
        Assert.IsFalse(vm.PuedeEntregarNotaAhora, "Pedido normal")

        vm.pedido = Nota(numero:=0)
        Assert.IsFalse(vm.PuedeEntregarNotaAhora, "Sin grabar")

        Dim sinPermiso = CrearVm(puedeFacturar:=False)
        sinPermiso.pedido = Nota()
        Assert.IsFalse(sinPermiso.PuedeEntregarNotaAhora, "Sin permiso de facturar")
    End Sub
#End Region

#Region "Entregar ahora"
    <TestMethod()>
    Public Async Function EntregarAhora_Confirmada_LlamaALaApiImprimeYRecarga() As Task
        Dim vm = CrearVm()
        vm.pedido = Nota()

        Await vm.EntregarNotaAhoraAsync()

        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Entregar ahora",
            "Se va a dar por entregada la nota 931675: se da de baja del stock lo que ya estaba facturado. ¿Continuar?")).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.EntregarNotaAhora("1", 931675)).MustHaveHappenedOnceExactly().
            Then(A.CallTo(Function() impresion.ImprimirNotasEntrega(A(Of IEnumerable(Of NotaEntregaCreadaDTO)).That.Matches(
                Function(notas) notas.Single().NumeroPedido = 931675 AndAlso notas.Single().DatosImpresion.NumeroCopias = 2))).MustHaveHappened()).
            Then(A.CallTo(Function() servicio.cargarPedido("1", 931675)).MustHaveHappened())
        A.CallTo(Sub() dialogService.ShowNotification("Nota 931675 entregada y enviada a la impresora")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function EntregarAhora_NoConfirmada_NoHaceNada() As Task
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)
        Dim vm = CrearVm()
        vm.pedido = Nota()

        Await vm.EntregarNotaAhoraAsync()

        A.CallTo(Function() servicio.EntregarNotaAhora(A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened()
        A.CallTo(Function() impresion.ImprimirNotasEntrega(A(Of IEnumerable(Of NotaEntregaCreadaDTO)).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function EntregarAhora_LaApiNoPuede_DiceElMotivoYNoImprime() As Task
        A.CallTo(Function() servicio.EntregarNotaAhora("1", 931675)).
            ThrowsAsync(New Exception("La nota 931675 ya tiene un envío grabado: se entrega con ese envío."))
        Dim vm = CrearVm()
        vm.pedido = Nota()

        Await vm.EntregarNotaAhoraAsync()

        A.CallTo(Sub() dialogService.ShowError("No se ha podido dar por entregada la nota 931675: La nota 931675 ya tiene un envío grabado: se entrega con ese envío.")).
            MustHaveHappenedOnceExactly()
        A.CallTo(Function() impresion.ImprimirNotasEntrega(A(Of IEnumerable(Of NotaEntregaCreadaDTO)).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function EntregarAhora_FallaLaImpresion_LaNotaQuedaEntregadaYSeDice() As Task
        A.CallTo(Function() impresion.ImprimirNotasEntrega(A(Of IEnumerable(Of NotaEntregaCreadaDTO)).Ignored)).
            ThrowsAsync(New Exception("Impresora sin papel"))
        Dim vm = CrearVm()
        vm.pedido = Nota()

        Await vm.EntregarNotaAhoraAsync()

        A.CallTo(Function() servicio.EntregarNotaAhora("1", 931675)).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Matches(
            Function(m) m.StartsWith("La nota 931675 ha quedado entregada.") AndAlso m.Contains("Impresora sin papel") AndAlso m.Contains("«Imprimir nota»")))).
            MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.cargarPedido("1", 931675)).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function ImprimirNota_SigueIgual_ConElNucleoComun() As Task
        ' Regresión: «Imprimir nota» comparte ahora el núcleo con «Entregar ahora» y no cambia sus mensajes
        A.CallTo(Function() servicio.CargarDocumentoNotaEntrega("1", 931675)).Returns(Task.FromResult(CType(Nothing, Byte())))
        Dim vm = CrearVm()
        vm.pedido = Nota()

        Await vm.ImprimirNotaAsync()

        A.CallTo(Sub() dialogService.ShowError("No se ha podido obtener el documento de la nota 931675.")).MustHaveHappenedOnceExactly()
    End Function
#End Region

End Class

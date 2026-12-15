Imports System.Threading.Tasks
Imports CommunityToolkit.Mvvm.Messaging
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.Rapports
Imports Nesto.ViewModels

' Sugerencia 1687 (Laura, OK de Carlos 15/12/26): «Modificar cliente…» en la ficha comercial abre CrearClienteView con el cliente
' y el contacto que se ven (la lista de personas sigue de solo lectura) y, al guardarse ESE cliente, la ficha se vuelve a leer.
<TestClass()>
Public Class ClienteComercialModificarClienteTests

    Private _servicio As IClienteComercialService
    Private _navegacion As IServicioNavegacion
    Private _mensajero As IMessenger
    Private _parametros As ParametrosNavegacion
    Private _vista As String
    Private _region As String

    <TestInitialize()>
    Public Sub Initialize()
        _servicio = A.Fake(Of IClienteComercialService)()
        _navegacion = A.Fake(Of IServicioNavegacion)()
        _mensajero = New WeakReferenceMessenger()
        _parametros = Nothing
        A.CallTo(Sub() _navegacion.RequestNavigate(A(Of String).Ignored, A(Of String).Ignored, A(Of ParametrosNavegacion).Ignored)) _
            .Invokes(Sub(region As String, vista As String, p As ParametrosNavegacion)
                         _region = region
                         _vista = vista
                         _parametros = p
                     End Sub)
    End Sub

    Private Function Comercial() As ClienteComercialViewModel
        Dim vm As New ClienteComercialViewModel(A.Fake(Of IConfiguracion)(), A.Fake(Of IServicioDialogos)(), _servicio,
                                                A.Fake(Of IRapportService)(), A.Fake(Of IServicioAutenticacion)())
        vm.Navegacion = _navegacion
        vm.Mensajero = _mensajero
        Return vm
    End Function

    Private Shared Function UnCliente(numero As String, contacto As String) As ClienteJson
        Return New ClienteJson With {.empresa = "1  ", .cliente = numero & "   ", .contacto = contacto & "  ", .nombre = "Cliente " & numero}
    End Function

    <TestMethod()>
    Public Sub SinClienteCargado_ElBotonEstaDeshabilitado()
        Dim vm = Comercial()

        Assert.IsFalse(vm.ModificarClienteCommand.CanExecute(Nothing))

        vm.clienteActivo = UnCliente("15191", "2")
        Assert.IsTrue(vm.ModificarClienteCommand.CanExecute(Nothing))

        vm.Navegacion = Nothing
        Assert.IsFalse(vm.ModificarClienteCommand.CanExecute(Nothing), "Sin navegación no se puede abrir")
    End Sub

    <TestMethod()>
    Public Sub AlCargarElCliente_ElBotonSeEntera()
        Dim vm = Comercial()
        Dim avisos As Integer = 0
        AddHandler vm.ModificarClienteCommand.CanExecuteChanged, Sub(s, e) avisos += 1

        vm.clienteActivo = UnCliente("15191", "0")

        Assert.IsTrue(avisos > 0)
    End Sub

    <TestMethod()>
    Public Sub Abrir_NavegaACrearClienteViewConElClienteYElContactoQueSeVen()
        Dim vm = Comercial()
        vm.clienteActivo = UnCliente("15191", "2")

        vm.ModificarClienteCommand.Execute(Nothing)

        Assert.AreEqual("MainRegion", _region)
        Assert.AreEqual("CrearClienteView", _vista)
        Assert.AreEqual("1", CStr(_parametros.GetValue(Of Object)("empresaParameter")))
        Assert.AreEqual("15191", CStr(_parametros.GetValue(Of Object)("clienteParameter")))
        Assert.AreEqual("2", CStr(_parametros.GetValue(Of Object)("contactoParameter")), "El contacto que se ve, no el 0")
    End Sub

    <TestMethod()>
    Public Async Function AlGuardarseEseCliente_LaFichaSeVuelveALeer() As Task
        A.CallTo(Function() _servicio.LeerCliente("1", "15191", "2")).Returns(Task.FromResult(UnCliente("15191", "2")))
        Dim vm = Comercial()
        vm.clienteActivo = UnCliente("15191", "2")
        vm.ModificarClienteCommand.Execute(Nothing)

        _mensajero.Send(New ClienteCreadoMensaje(New Clientes With {.Empresa = "1  ", .Nº_Cliente = "15191     ", .Contacto = "2  "}))
        Await Task.Yield()

        A.CallTo(Function() _servicio.LeerCliente("1", "15191", "2")).MustHaveHappenedOnceExactly()
        Assert.IsFalse(_mensajero.IsRegistered(Of ClienteCreadoMensaje)(vm), "Se deja de escuchar")
    End Function

    <TestMethod()>
    Public Async Function OtroClienteGuardado_NoRecargaYSigueEsperando() As Task
        Dim vm = Comercial()
        vm.clienteActivo = UnCliente("15191", "2")
        vm.ModificarClienteCommand.Execute(Nothing)

        _mensajero.Send(New ClienteCreadoMensaje(New Clientes With {.Empresa = "1", .Nº_Cliente = "40000", .Contacto = "0"}))
        Await Task.Yield()

        A.CallTo(Function() _servicio.LeerCliente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        Assert.IsTrue(_mensajero.IsRegistered(Of ClienteCreadoMensaje)(vm))
    End Function

    <TestMethod()>
    Public Async Function LaFichaYaEnsenaOtroCliente_NoSeLeCambia() As Task
        Dim vm = Comercial()
        vm.clienteActivo = UnCliente("15191", "2")
        vm.ModificarClienteCommand.Execute(Nothing)
        vm.clienteActivo = UnCliente("30676", "0")

        Await vm.AlGuardarseCliente(New Clientes With {.Empresa = "1", .Nº_Cliente = "15191", .Contacto = "2"})

        A.CallTo(Function() _servicio.LeerCliente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        Assert.AreEqual("30676", vm.clienteActivo.cliente.Trim())
    End Function

    <TestMethod()>
    Public Async Function SinHaberloAbiertoDesdeAqui_NoRecarga() As Task
        Dim vm = Comercial()
        vm.clienteActivo = UnCliente("15191", "2")

        Await vm.AlGuardarseCliente(New Clientes With {.Empresa = "1", .Nº_Cliente = "15191", .Contacto = "2"})

        A.CallTo(Function() _servicio.LeerCliente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function
End Class

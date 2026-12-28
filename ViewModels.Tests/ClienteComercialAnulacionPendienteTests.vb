Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks
Imports ControlesUsuario.Dialogs
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.Rapports
Imports Nesto.ViewModels
Imports Newtonsoft.Json.Linq

' Carlos 28/12/26: al ir a anular un cliente con deuda se ofrece que se anule solo cuando deje de tenerla.
<TestClass()>
Public Class ClienteComercialAnulacionPendienteTests

    Private Const RECHAZO As String = "{""Message"":""El cliente 10001 tiene pendientes en el extracto."",""Codigo"":""CLIENTE_NO_ANULABLE"",""details"":{""puedeAnularCuandoNoDeba"":true}}"
    Private Const RECHAZO_API_ANTERIOR As String = "{""Message"":""El cliente 10001 tiene pendientes en el extracto.""}"

    Private Class ApiFalsa
        Inherits HttpMessageHandler
        Public ReadOnly Peticiones As New List(Of (Metodo As String, Url As String, Cuerpo As String))
        Public Property Estado As HttpStatusCode = HttpStatusCode.BadRequest
        Public Property Contenido As String = RECHAZO

        Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            Peticiones.Add((request.Method.Method, request.RequestUri.PathAndQuery, If(request.Content Is Nothing, Nothing, Await request.Content.ReadAsStringAsync())))
            Return New HttpResponseMessage(Estado) With {.Content = New StringContent(Contenido)}
        End Function
    End Class

    Private _servicio As IClienteComercialService
    Private _dialogos As IServicioDialogos
    Private _api As ApiFalsa
    Private _factoria As IClienteApiFactory

    <TestInitialize()>
    Public Sub Initialize()
        _servicio = A.Fake(Of IClienteComercialService)()
        _dialogos = A.Fake(Of IServicioDialogos)()
        _api = New ApiFalsa()
        _factoria = A.Fake(Of IClienteApiFactory)()
        A.CallTo(Function() _factoria.Crear()).ReturnsLazily(Function() New HttpClient(_api, False) With {.BaseAddress = New Uri("http://localhost/api/")})
        A.CallTo(Sub() _dialogos.ShowDialog("ConfirmationDialog", A(Of ParametrosDialogo).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
            .Invokes(Sub(nombre As String, parametros As ParametrosDialogo, callback As Action(Of ResultadoDialogo)) callback(New ResultadoDialogo(ResultadoBoton.OK)))
        SinPeticion()
    End Sub

    Private Sub SinPeticion()
        A.CallTo(Function() _servicio.LeerAnulacionPendiente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Returns(Task.FromResult(Of AnulacionPendienteCliente)(Nothing))
    End Sub

    Private Sub ConPeticion()
        A.CallTo(Function() _servicio.LeerAnulacionPendiente("1", "10001", "0")).Returns(Task.FromResult(New AnulacionPendienteCliente With {
            .Id = 7, .Usuario = "NUEVAVISION\Laura", .FechaPeticion = New Date(2026, 12, 28)}))
    End Sub

    Private Sub Contesta(si As Boolean)
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(si)
    End Sub

    Private Async Function ConFicha() As Task(Of ClienteComercialViewModel)
        Dim configuracion = A.Fake(Of IConfiguracion)()
        A.CallTo(Function() configuracion.usuario).Returns("NUEVAVISION\Laura")
        A.CallTo(Function() configuracion.leerParametro(A(Of String).Ignored, Nesto.Infrastructure.Shared.Parametros.Claves.PermitirVerClientesTodosLosVendedores)).Returns(Task.FromResult("1"))
        A.CallTo(Function() _servicio.LeerCliente("1", "10001", "0")).ReturnsLazily(Function() Task.FromResult(New ClienteJson With {
            .empresa = "1", .cliente = "10001", .contacto = "0", .nombre = "CENTRO DE PRUEBA", .estado = 0, .vendedor = "JE", .pais = "ES"}))
        Dim vm As New ClienteComercialViewModel(configuracion, _dialogos, _servicio, A.Fake(Of IRapportService)(), A.Fake(Of IServicioAutenticacion)()) With {
            .ClienteApiFactory = _factoria
        }
        Await vm.ActualizarClienteAsync("1", "10001", "0")
        vm.cargarVendedoresPorGrupo()
        Await vm.CargaAnulacionPendiente
        Return vm
    End Function

    <TestMethod()>
    Public Async Function AnularConDeuda_DiceQueSi_SePideYLaFichaSigueActiva() As Task
        Dim vm = Await ConFicha()
        Contesta(True)
        A.CallTo(Function() _servicio.PedirAnulacionPendiente("1", "10001", "0", A(Of String).Ignored, A(Of String).Ignored)) _
            .Invokes(Sub() ConPeticion()).Returns(Task.FromResult(New RespuestaAnulacionPendiente With {.Id = 7, .Mensaje = "Se anulará sola."}))
        vm.clienteActivo.estado = -1

        Await vm.GuardarFichaComercialAsync()

        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(ClienteComercialViewModel.TITULO_ANULACION_PENDIENTE,
            A(Of String).That.Matches(Function(t) t.StartsWith("No se puede anular ahora: El cliente 10001 tiene pendientes") AndAlso t.EndsWith("¿Quiere que se anule sola cuando deje de tener deuda?")))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() _servicio.PedirAnulacionPendiente("1", "10001", "0", A(Of String).Ignored, A(Of String).Ignored)).MustHaveHappenedOnceExactly()
        Assert.AreEqual(CShort(0), CShort(vm.clienteActivo.estado), "la pantalla vuelve al estado guardado")
        Assert.AreEqual("Se anulará cuando deje de tener deuda (pedido por Laura el 28/12)", vm.TextoAnulacionPendiente)
        Assert.IsTrue(String.IsNullOrEmpty(vm.mensajeError))
        A.CallTo(Sub() _dialogos.ShowNotification(ClienteComercialViewModel.TITULO_ANULACION_PENDIENTE, "Se anulará sola.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function AnularConDeuda_ConOtroCambio_DiceQueLoDemasNoSeHaGuardado() As Task
        Dim vm = Await ConFicha()
        Contesta(True)
        A.CallTo(Function() _servicio.PedirAnulacionPendiente("1", "10001", "0", A(Of String).Ignored, A(Of String).Ignored)) _
            .Returns(Task.FromResult(New RespuestaAnulacionPendiente With {.Id = 7, .Mensaje = "Se anulará sola."}))
        vm.clienteActivo.estado = -1
        vm.clienteServidor.pais = "PT"

        Await vm.GuardarFichaComercialAsync()

        A.CallTo(Sub() _dialogos.ShowNotification(A(Of String).Ignored, A(Of String).That.Contains("Los demás cambios de la ficha no se han guardado"))).MustHaveHappenedOnceExactly()
        Assert.AreEqual("PT", vm.clienteServidor.pais)
    End Function

    <TestMethod()>
    Public Async Function AnularConDeuda_DiceQueNo_NoSePideNada() As Task
        Dim vm = Await ConFicha()
        Contesta(False)
        vm.clienteActivo.estado = -1

        Await vm.GuardarFichaComercialAsync()

        A.CallTo(Function() _servicio.PedirAnulacionPendiente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        StringAssert.Contains(vm.mensajeError, "pendientes en el extracto")
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function AnularConDeuda_ApiAnterior_ElErrorDeSiempre() As Task
        Dim vm = Await ConFicha()
        _api.Contenido = RECHAZO_API_ANTERIOR
        vm.clienteActivo.estado = -1

        Await vm.GuardarFichaComercialAsync()

        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).That.Contains("pendientes en el extracto"))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function SiFallaLaPeticion_SeDiceYElEstadoNoSeToca() As Task
        Dim vm = Await ConFicha()
        Contesta(True)
        A.CallTo(Function() _servicio.PedirAnulacionPendiente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)) _
            .Throws(New Exception("No tiene permiso."))
        vm.clienteActivo.estado = -1

        Await vm.GuardarFichaComercialAsync()

        A.CallTo(Sub() _dialogos.ShowError(A(Of String).That.Contains("No tiene permiso."))).MustHaveHappenedOnceExactly()
        Assert.IsNull(vm.TextoAnulacionPendiente)
    End Function

    <TestMethod()>
    Public Async Function Cancelar_PreguntaYQuitaElTexto() As Task
        ConPeticion()
        Dim vm = Await ConFicha()
        Assert.IsTrue(vm.CancelarAnulacionPendienteCommand.CanExecute(Nothing))
        Contesta(False)
        Await vm.CancelarAnulacionPendienteCommand.ExecuteAsync(Nothing)
        A.CallTo(Function() _servicio.CancelarAnulacionPendiente(A(Of String).Ignored, A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened()

        Contesta(True)
        A.CallTo(Function() _servicio.CancelarAnulacionPendiente("1", "10001", 7)).Invokes(Sub() SinPeticion()).Returns(Task.CompletedTask)
        Await vm.CancelarAnulacionPendienteCommand.ExecuteAsync(Nothing)

        Assert.IsNull(vm.TextoAnulacionPendiente)
        Assert.IsFalse(vm.CancelarAnulacionPendienteCommand.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function SiNoSePuedeLeer_NoSePintaNadaNiSeAvisa() As Task
        A.CallTo(Function() _servicio.LeerAnulacionPendiente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Throws(New Exception("503"))
        Dim vm = Await ConFicha()

        Assert.IsNull(vm.TextoAnulacionPendiente)
        Assert.IsTrue(String.IsNullOrEmpty(vm.mensajeError))
    End Function

    <TestMethod()>
    Public Async Function LoQueLlegaDeOtroCliente_SeDescarta() As Task
        Dim espera As New TaskCompletionSource(Of AnulacionPendienteCliente)
        Dim vm = Await ConFicha()
        A.CallTo(Function() _servicio.LeerAnulacionPendiente("1", "10002", "0")).Returns(espera.Task)
        vm.clienteActivo = New ClienteJson With {.empresa = "1", .cliente = "10002", .contacto = "0", .estado = 0}
        Dim carga As Task = vm.CargaAnulacionPendiente
        vm.clienteActivo = New ClienteJson With {.empresa = "1", .cliente = "10003", .contacto = "0", .estado = 0}
        espera.SetResult(New AnulacionPendienteCliente With {.Id = 9, .Usuario = "x"})
        Await carga

        Assert.IsNull(vm.TextoAnulacionPendiente)
    End Function

    <TestMethod()>
    Public Async Function Servicio_LasTresLlamadas() As Task
        Dim servicio As New ClienteComercialService(_factoria)
        _api.Estado = HttpStatusCode.OK
        _api.Contenido = "[{""Id"":7,""Usuario"":""Laura"",""FechaPeticion"":""2026-12-28T10:00:00""}]"
        Assert.AreEqual(7, (Await servicio.LeerAnulacionPendiente("1  ", "10001 ", "0  ")).Id)
        _api.Contenido = "{""Id"":7,""YaEstaba"":true,""Mensaje"":""Ya estaba""}"
        Assert.IsTrue((Await servicio.PedirAnulacionPendiente("1", "10001", "0", "Duplicado", "otra ficha")).YaEstaba)
        Await servicio.CancelarAnulacionPendiente("1", "10001", 7)
        _api.Estado = HttpStatusCode.NotFound ' la API anterior no lo tiene
        Assert.IsNull(Await servicio.LeerAnulacionPendiente("1", "10001", "0"))

        Assert.AreEqual("GET /api/Clientes/AnulacionesPendientes?empresa=1&cliente=10001&contacto=0", _api.Peticiones(0).Metodo & " " & _api.Peticiones(0).Url)
        Assert.AreEqual("POST /api/Clientes/1/10001/AnulacionPendiente", _api.Peticiones(1).Metodo & " " & _api.Peticiones(1).Url)
        Dim cuerpo = JObject.Parse(_api.Peticiones(1).Cuerpo)
        Assert.AreEqual("0", cuerpo("Contacto").ToString())
        Assert.AreEqual("Duplicado", cuerpo("Motivo").ToString())
        Assert.AreEqual("otra ficha", cuerpo("Comentario").ToString())
        Assert.AreEqual("DELETE /api/Clientes/1/10001/AnulacionPendiente/7", _api.Peticiones(2).Metodo & " " & _api.Peticiones(2).Url)
    End Function
End Class

Imports System.Collections.ObjectModel
Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks
Imports ControlesUsuario.Services
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.Rapports
Imports Nesto.ViewModels
Imports Newtonsoft.Json.Linq

' «Pago de un efecto liquidado» en el enlace de pago de la ficha del cliente (Carlos 11/12/26, NestoAPI corte A6): la casilla de la
' pestaña «Deudas» cambia la lista a los efectos liquidados (GET api/Cobros/EfectosLiquidados), se elige UNO, el importe propuesto es
' Importe + GastosPrevistos y POST api/Pagos lleva «EfectoLiquidado» sin «Efectos» ni «ExtractoClienteId». Sin la casilla, como siempre.
<TestClass()>
Public Class ClienteComercialEnlaceEfectoLiquidadoTests

    Private Const LISTA As String = "[" &
        "{""Id"":7001,""Empresa"":""1"",""Contacto"":""2"",""Documento"":""NV2619417"",""Efecto"":""1"",""Importe"":121.41,""FormaPago"":""RCB""," &
        """Remesa"":2612,""FechaGiro"":""2026-12-05T00:00:00"",""Estrategia"":""ReciboGirado"",""YaDevuelto"":false,""ReservaViva"":false," &
        """GastosPrevistos"":3.00,""FechaLimiteDevolucion"":""2026-12-19T00:00:00""}," &
        "{""Id"":7002,""Empresa"":""3"",""Contacto"":""0"",""Documento"":""NV2619000"",""Efecto"":""2"",""Importe"":50,""FormaPago"":""TRN""," &
        """Estrategia"":""Defecto"",""YaDevuelto"":true,""ReservaViva"":false,""GastosPrevistos"":0}]"

    Private Class ManejadorFalso
        Inherits HttpMessageHandler

        Public ReadOnly Peticiones As New List(Of String)
        Public ReadOnly Cuerpos As New List(Of String)
        Public Property RespuestaLista As Func(Of HttpResponseMessage) =
            Function() New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StringContent(LISTA)}
        Public Property RespuestaPago As Func(Of HttpResponseMessage) =
            Function() New HttpResponseMessage(HttpStatusCode.OK) With {
                .Content = New StringContent("{""UrlPaginaPago"":""https://pago.nuevavision.es/efecto""}")
            }

        Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            Peticiones.Add(request.Method.Method & " " & request.RequestUri.PathAndQuery)
            If request.Method = HttpMethod.Get Then
                Return RespuestaLista.Invoke()
            End If
            Cuerpos.Add(If(request.Content Is Nothing, Nothing, Await request.Content.ReadAsStringAsync()))
            Return RespuestaPago.Invoke()
        End Function
    End Class

    Private _dialogos As IServicioDialogos
    Private _errores As IServicioRegistroErrores
    Private _manejador As ManejadorFalso
    Private _vm As ClienteComercialViewModel

    <TestInitialize()>
    Public Sub Initialize()
        _dialogos = A.Fake(Of IServicioDialogos)()
        _errores = A.Fake(Of IServicioRegistroErrores)()
        _manejador = New ManejadorFalso()
        Dim factoria = A.Fake(Of IClienteApiFactory)()
        A.CallTo(Function() factoria.Crear()).ReturnsLazily(Function() New HttpClient(_manejador, False) With {
            .BaseAddress = New Uri("http://localhost/api/")
        })
        Dim autenticacion = A.Fake(Of IServicioAutenticacion)()
        A.CallTo(Function() autenticacion.ConfigurarAutorizacion(A(Of HttpClient).Ignored)).Returns(Task.FromResult(True))
        _vm = New ClienteComercialViewModel(A.Fake(Of IConfiguracion)(), _dialogos, A.Fake(Of IClienteComercialService)(),
                                    A.Fake(Of IRapportService)(), autenticacion) With {
            .ClienteApiFactory = factoria,
            .RegistroErrores = _errores,
            .MotorPagosSeleccionado = "Paygold"
        }
        _vm.clienteActivo = New ClienteJson With {.empresa = "1", .cliente = "39346", .contacto = "0", .nombre = "Cliente 39346"}
        _vm.CorreoReclamarDeuda = "cliente@example.com"
        _vm.ListaDeudas = New ObservableCollection(Of ExtractoClienteDTO) From {
            New ExtractoClienteDTO With {.Id = 9, .Cliente = "39346", .ImportePendiente = 30D, .Documento = "NV26/1", .Seleccionada = True}
        }
    End Sub

    Private Async Function ConElRecibo() As Task
        _vm.PagoEfectoLiquidadoEnlace = True
        Await _vm.CargaEfectosLiquidadosEnlace
        _vm.EfectoLiquidadoEnlaceSeleccionado = _vm.ListaEfectosLiquidadosEnlace(0)
    End Function

    <TestMethod()>
    Public Async Function Encendida_LeeLosEfectosLiquidados_YProponeElImporteMasLosGastos() As Task
        _vm.PagoEfectoLiquidadoEnlace = True
        Await _vm.CargaEfectosLiquidadosEnlace

        Assert.AreEqual("GET /api/Cobros/EfectosLiquidados?cliente=39346&meses=3", _manejador.Peticiones.Single())
        Assert.IsFalse(_vm.MostrarListaDeudasEnlace)
        Assert.AreEqual(2, _vm.ListaEfectosLiquidadosEnlace.Count)
        Assert.AreEqual(0D, _vm.ImporteReclamarDeuda, "Hasta elegir el recibo, sin importe")
        Assert.IsFalse(_vm.ConfirmarReclamarDeudaCommand.CanExecute(Nothing), "Sin recibo elegido no se puede")

        _vm.EfectoLiquidadoEnlaceSeleccionado = _vm.ListaEfectosLiquidadosEnlace(0)

        Assert.AreEqual(124.41D, _vm.ImporteReclamarDeuda)
        StringAssert.Contains(_vm.TextoEfectoLiquidadoEnlace, "NV2619417/1")
        Assert.IsTrue(_vm.ConfirmarReclamarDeudaCommand.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function Reclamar_MandaEfectoLiquidado_SinEfectosNiExtractoClienteId_YPorNestoPago() As Task
        Await ConElRecibo()
        _vm.ImporteReclamarDeuda = 121.41D ' editable

        Await _vm.ReclamarDeudaAsync()

        Dim cuerpo = JObject.Parse(_manejador.Cuerpos.Single())
        Assert.AreEqual(7001, CInt(cuerpo("EfectoLiquidado")))
        Assert.AreEqual(121.41D, CDec(cuerpo("Importe")))
        Assert.AreEqual("1", cuerpo("Empresa").ToString())
        Assert.AreEqual("39346", cuerpo("Cliente").ToString())
        Assert.AreEqual("2", cuerpo("Contacto").ToString(), "El contacto del recibo")
        Assert.AreEqual("cliente@example.com", cuerpo("Correo").ToString(), "Siempre NestoPago: el correo lo manda la API")
        Assert.IsNull(cuerpo("Efectos"))
        Assert.IsNull(cuerpo("ExtractoClienteId"))
        Assert.IsTrue(_manejador.Peticiones.Last().StartsWith("POST /api/Pagos"))
        Assert.IsFalse(_manejador.Peticiones.Any(Function(p) p.Contains("ReclamacionDeuda")), "Nada de Paygold")
        Assert.AreEqual("https://pago.nuevavision.es/efecto", _vm.EnlaceReclamarDeuda)
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Reclamar_ReciboYaDevuelto_ElMensajeDiceQueElEnlaceEsDelImpagado() As Task
        Await ConElRecibo()
        _manejador.RespuestaPago = Function() New HttpResponseMessage(HttpStatusCode.Conflict) With {
            .Content = New StringContent("{""error"":{""code"":""EFECTO_YA_DEVUELTO"",""message"":""El NV2619417/1 ya se ha devuelto: cobre el impagado y sus gastos como un cobro normal, liquidándolos."",""details"":{""puedeConfirmar"":false}}}")
        }
        Dim mensaje As String = Nothing
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).Invokes(Sub(m As String) mensaje = m)

        Await _vm.ReclamarDeudaAsync()

        StringAssert.StartsWith(mensaje, "El NV2619417/1 ya se ha devuelto")
        StringAssert.Contains(mensaje, "marque el impagado")
        Assert.IsTrue(_vm.PagoEfectoLiquidadoEnlace, "Un 409 no apaga la casilla")
        Assert.IsNull(_vm.EnlaceReclamarDeuda)
        A.CallTo(Function() _errores.RegistrarErrorAsync(A(Of Exception).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    Private Const CONFLICTO_IMPORTE As String = "{""error"":{""code"":""COBRO_IMPORTE_NO_CUADRA"",""message"":""El importe supera al recibo más los gastos previstos."",""details"":{""puedeConfirmar"":true,""importeRecibo"":121.41,""gastosPrevistos"":3.00,""importe"":130.00,""maximo"":124.41}}}"

    <TestMethod()>
    Public Async Function Reclamar_ImporteDeMas_PreguntaConLasCifras_YSiAceptaRepiteConConfirmar() As Task
        Await ConElRecibo()
        _vm.ImporteReclamarDeuda = 130D
        Dim llamadas As Integer = 0
        _manejador.RespuestaPago = Function()
                                       llamadas += 1
                                       If llamadas = 1 Then
                                           Return New HttpResponseMessage(HttpStatusCode.Conflict) With {.Content = New StringContent(CONFLICTO_IMPORTE)}
                                       End If
                                       Return New HttpResponseMessage(HttpStatusCode.OK) With {
                                           .Content = New StringContent("{""UrlPaginaPago"":""https://pago.nuevavision.es/efecto""}")}
                                   End Function
        Dim pregunta As String = Nothing
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).
            ReturnsLazily(Function(titulo As String, texto As String)
                              pregunta = texto
                              Return True
                          End Function)

        Await _vm.ReclamarDeudaAsync()

        StringAssert.Contains(pregunta, "130,00")
        StringAssert.Contains(pregunta, "121,41")
        StringAssert.Contains(pregunta, "3,00")
        StringAssert.Contains(pregunta, "124,41")
        StringAssert.Contains(pregunta, "¿Crear el enlace igualmente?")
        Assert.AreEqual(2, _manejador.Cuerpos.Count)
        Assert.IsFalse(CBool(JObject.Parse(_manejador.Cuerpos(0))("Confirmar")), "La primera vez sin confirmar")
        Dim segundo = JObject.Parse(_manejador.Cuerpos(1))
        Assert.IsTrue(CBool(segundo("Confirmar")))
        Assert.AreEqual(130D, CDec(segundo("Importe")))
        Assert.AreEqual(7001, CInt(segundo("EfectoLiquidado")))
        Assert.AreEqual("https://pago.nuevavision.es/efecto", _vm.EnlaceReclamarDeuda)
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Reclamar_ImporteDeMas_SiNoAcepta_NoSeCreaNada() As Task
        Await ConElRecibo()
        _vm.ImporteReclamarDeuda = 130D
        _manejador.RespuestaPago = Function() New HttpResponseMessage(HttpStatusCode.Conflict) With {.Content = New StringContent(CONFLICTO_IMPORTE)}
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        Await _vm.ReclamarDeudaAsync()

        Assert.AreEqual(1, _manejador.Cuerpos.Count)
        Assert.IsNull(_vm.EnlaceReclamarDeuda)
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Reclamar_ImporteDeMenos_NoEsPregunta_SoloElMensaje() As Task
        Await ConElRecibo()
        _vm.ImporteReclamarDeuda = 100D
        _manejador.RespuestaPago = Function() New HttpResponseMessage(HttpStatusCode.Conflict) With {
            .Content = New StringContent("{""error"":{""code"":""COBRO_IMPORTE_NO_CUADRA"",""message"":""El importe es menor que el recibo NV2619417/1 (121,41 €)."",""details"":{""puedeConfirmar"":false}}}")
        }

        Await _vm.ReclamarDeudaAsync()

        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() _dialogos.ShowError("El importe es menor que el recibo NV2619417/1 (121,41 €).")).MustHaveHappenedOnceExactly()
        Assert.AreEqual(1, _manejador.Cuerpos.Count)
    End Function

    <TestMethod()>
    Public Async Function Reclamar_400_ElMensajeDeLaApiTalCual() As Task
        Await ConElRecibo()
        _manejador.RespuestaPago = Function() New HttpResponseMessage(HttpStatusCode.BadRequest) With {
            .Content = New StringContent("{""Message"":""Un cobro de la app no puede pagar un efecto ya liquidado.""}")
        }

        Await _vm.ReclamarDeudaAsync()

        A.CallTo(Sub() _dialogos.ShowError("Un cobro de la app no puede pagar un efecto ya liquidado.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Reclamar_503SinTabla_MensajeClaroYSeApaga() As Task
        Await ConElRecibo()
        _manejador.RespuestaPago = Function() New HttpResponseMessage(HttpStatusCode.ServiceUnavailable) With {
            .Content = New StringContent("{""error"":{""code"":""COBROS_RESERVADOS_SIN_TABLA"",""message"":""Falta lanzar Scripts/CobrosReservados_PagosTPV.sql.""}}")
        }
        Dim mensaje As String = Nothing
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).Invokes(Sub(m As String) mensaje = m)

        Await _vm.ReclamarDeudaAsync()

        StringAssert.Contains(mensaje, "no está disponible")
        StringAssert.Contains(mensaje, "CobrosReservados_PagosTPV")
        Assert.IsFalse(_vm.PagoEfectoLiquidadoEnlace)
        Assert.IsTrue(_vm.MostrarListaDeudasEnlace)
    End Function

    <TestMethod()>
    Public Async Function Leer_404_MensajeClaroYSeApaga() As Task
        _manejador.RespuestaLista = Function() New HttpResponseMessage(HttpStatusCode.NotFound) With {.Content = New StringContent("")}

        _vm.PagoEfectoLiquidadoEnlace = True
        Await _vm.CargaEfectosLiquidadosEnlace

        A.CallTo(Sub() _dialogos.ShowError(A(Of String).That.Contains("no está disponible"))).MustHaveHappenedOnceExactly()
        Assert.IsFalse(_vm.PagoEfectoLiquidadoEnlace)
    End Function

    <TestMethod()>
    Public Async Function Apagada_ComoSiempre_ConLosEfectosMarcados() As Task
        Await ConElRecibo()
        _vm.PagoEfectoLiquidadoEnlace = False
        Assert.AreEqual(30D, _vm.ImporteReclamarDeuda, "Vuelve el importe de las deudas marcadas")
        _vm.MotorPagosSeleccionado = "NestoPago"

        Await _vm.ReclamarDeudaAsync()

        Dim cuerpo = JObject.Parse(_manejador.Cuerpos.Single())
        Assert.IsNull(cuerpo("EfectoLiquidado"))
        Assert.AreEqual(1, CType(cuerpo("Efectos"), JArray).Count)
        Assert.AreEqual(9, CInt(cuerpo("Efectos")(0)("ExtractoClienteId")))
    End Function

    <TestMethod()>
    Public Async Function OtroCliente_SeApagaLaCasilla() As Task
        Await ConElRecibo()

        _vm.clienteActivo = New ClienteJson With {.empresa = "1", .cliente = "15191", .contacto = "0"}

        Assert.IsFalse(_vm.PagoEfectoLiquidadoEnlace)
        Assert.IsNull(_vm.EfectoLiquidadoEnlaceSeleccionado)
    End Function
End Class

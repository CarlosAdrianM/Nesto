Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks

''' <summary>
''' Sugerencia 1773 (envío 252439, pedido 933064): imprimir por Reparto propio la etiqueta de un pedido de otra ruta. La API contesta 409
''' REPARTO_PROPIO_RUTA_AJENA, se enseña su pregunta y, con Sí, se repite confirmando.
''' </summary>
<TestClass()>
Public Class AgenciasViewModelRutaAjenaTests
    Private Const ENVIO As Integer = 252439
    Private Const MENSAJE_API As String = "El pedido 933064 va por la ruta 00, que no es del reparto propio. Si lo tramita por Reparto propio lo tendrá que cargar el repartidor en la furgoneta. ¿Quiere seguir?"
    Private Const CUERPO_409 As String = "{""error"":{""code"":""REPARTO_PROPIO_RUTA_AJENA"",""message"":""" & MENSAJE_API & """,""details"":{""Envio"":252439,""Pedido"":933064,""Ruta"":""00"",""puedeConfirmar"":true}},""Message"":""" & MENSAJE_API & """,""Codigo"":""REPARTO_PROPIO_RUTA_AJENA""}"

    Private ReadOnly _servicio As IAgenciaService = A.Fake(Of IAgenciaService)
    Private ReadOnly _dialogos As IServicioDialogos = A.Fake(Of IServicioDialogos)
    Private ReadOnly _agencia As IAgenciaConGestionRemota = A.Fake(Of IAgenciaConGestionRemota)
    Private ReadOnly _envio As New EnviosAgencia With {.Numero = ENVIO, .Agencia = 14, .Empresa = "1  ", .Pedido = 933064, .Estado = 0}

    Private Function ViewModel() As AgenciasViewModel
        Return New AgenciasViewModel(_servicio, A.Fake(Of IConfiguracion), _dialogos, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
    End Function

    <TestMethod()>
    Public Sub Sugerencia1773_DesdeRespuesta_SoloEse409()
        Assert.AreEqual(MENSAJE_API, RepartoPropioRutaAjenaException.DesdeRespuesta(409, CUERPO_409).Message)
        Assert.IsNull(RepartoPropioRutaAjenaException.DesdeRespuesta(400, CUERPO_409))
        Assert.IsNull(RepartoPropioRutaAjenaException.DesdeRespuesta(409, "{""Message"":""otro"",""Codigo"":""ESPERANDO_CAJA""}"))
        Assert.IsNull(RepartoPropioRutaAjenaException.DesdeRespuesta(409, """Pedido retenido"""))
        Assert.IsNull(RepartoPropioRutaAjenaException.DesdeRespuesta(409, "<html>"))
    End Sub

    <TestMethod()>
    Public Sub Sugerencia1773_Ruta_LosAvisosEnLaQuery()
        Assert.AreEqual("EnviosAgencias/252439/Tramitar?avisaRutaAjena=true", AgenciaService.RutaTramitarRemoto(ENVIO, False, True))
        Assert.AreEqual("EnviosAgencias/252439/Tramitar?yaEstaAqui=true&avisaRutaAjena=true&confirmarRutaAjena=true", AgenciaService.RutaTramitarRemoto(ENVIO, True, True, True))
    End Sub

    <TestMethod()>
    Public Async Function Sugerencia1773_RepartoPropio_AvisaYLanzaParaQueSePregunte() As Task
        A.CallTo(Function() _servicio.TramitarEnvioRemoto(ENVIO, False, True, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))

        Await Assert.ThrowsExceptionAsync(Of RepartoPropioRutaAjenaException)(Function() New AgenciaRepartoPropio().InsertarYEtiquetar(_envio, _servicio))
    End Function

    <TestMethod()>
    Public Async Function Sugerencia1773_ConSi_RepiteConfirmando() As Task
        Dim hecha As New RespuestaAgencia With {.Exito = True}
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, False, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, False, True)).Returns(Task.FromResult(hecha))
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer("Reparto propio", MENSAJE_API, True)).Returns(True)

        Dim respuesta = Await ViewModel().RegistrarPreguntando(_agencia, _envio)

        Assert.AreSame(hecha, respuesta)
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer("Reparto propio", MENSAJE_API, True)).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Sugerencia1773_ConNo_NoSeRepite() As Task
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, False, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored)).Returns(False)

        Assert.IsNull(Await ViewModel().RegistrarPreguntando(_agencia, _envio))

        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, A(Of Boolean).Ignored, True)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Sugerencia1773_ReenvioSinCajaYRutaAjena_LasDosPreguntas() As Task
        Dim hecha As New RespuestaAgencia With {.Exito = True}
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, False, False)).Throws(New EsperandoCajaException("La caja no ha vuelto.", 1, ENVIO))
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, True, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
        A.CallTo(Function() _agencia.InsertarYEtiquetar(_envio, _servicio, True, True)).Returns(Task.FromResult(hecha))
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored)).Returns(True)

        Assert.AreSame(hecha, Await ViewModel().RegistrarPreguntando(_agencia, _envio))

        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored, True)).MustHaveHappenedTwiceExactly()
    End Function

    ' ---- el botón «Tramitar» (ConfirmarTramitacion) ----

    Private Function AgenciaClasica() As IAgencia
        Dim agencia = A.Fake(Of IAgencia)
        A.CallTo(Function() agencia.LlamadaWebService(A(Of EnviosAgencia).Ignored, A(Of IAgenciaService).Ignored)).
            ReturnsLazily(Function() Task.FromResult(New RespuestaAgencia With {.Exito = True}))
        A.CallTo(Function() _servicio.CargarListaEnvios(A(Of Integer).Ignored)).Returns(New ObservableCollection(Of EnviosAgencia))
        Return agencia
    End Function

    <TestMethod()>
    Public Sub Sugerencia1773_ConfirmarTramitacion_LosAvisosEnLaQuery()
        Assert.AreEqual("EnviosAgencias/252439/ConfirmarTramitacion?avisaRutaAjena=true", AgenciaService.RutaConfirmarTramitacion(ENVIO, False, True))
        Assert.AreEqual("EnviosAgencias/252439/ConfirmarTramitacion?yaEstaAqui=true&avisaRutaAjena=true&confirmarRutaAjena=true",
            AgenciaService.RutaConfirmarTramitacion(ENVIO, True, True, True))
    End Sub

    <TestMethod()>
    Public Async Function Sugerencia1773_BotonTramitar_ConSi_RepiteConfirmando_TambienEnElBucle() As Task
        For Each enBucle In {False, True}
            Fake.ClearRecordedCalls(_servicio)
            A.CallTo(Function() _servicio.TramitarEnvio(_envio, False, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
            A.CallTo(Function() _servicio.TramitarEnvio(_envio, False, True)).Returns("Envío del pedido 933064 tramitado correctamente.")
            A.CallTo(Function() _dialogos.ShowConfirmationAnswer("Reparto propio", MENSAJE_API, True)).Returns(True)
            Dim vm = ViewModel()

            Assert.IsNull(Await vm.TramitarUnEnvio(_envio, AgenciaClasica(), enBucle))

            A.CallTo(Function() _servicio.TramitarEnvio(_envio, False, True)).MustHaveHappenedOnceExactly()
            A.CallTo(Function() _servicio.CargarListaEnvios(A(Of Integer).Ignored)).MustHaveHappenedOnceExactly()
        Next
    End Function

    <TestMethod()>
    Public Async Function Sugerencia1773_BotonTramitar_ConNo_NoSeTramitaYLoDice() As Task
        A.CallTo(Function() _servicio.TramitarEnvio(_envio, False, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored)).Returns(False)
        Dim vm = ViewModel()

        Dim unused = Await vm.TramitarUnEnvio(_envio, AgenciaClasica(), enBucle:=False)

        A.CallTo(Function() _servicio.TramitarEnvio(_envio, A(Of Boolean).Ignored, True)).MustNotHaveHappened()
        Assert.AreEqual("No se ha tramitado el envío 252439: la ruta del pedido 933064 no es del reparto propio.", vm.mensajeError)
    End Function

    <TestMethod()>
    Public Async Function Sugerencia1773_BotonTramitar_ReenvioSinCajaYRutaAjena_LasDosPreguntas() As Task
        A.CallTo(Function() _servicio.TramitarEnvio(_envio, False, False)).Throws(New EsperandoCajaException("La caja no ha vuelto.", 1, ENVIO))
        A.CallTo(Function() _servicio.TramitarEnvio(_envio, True, False)).Throws(New RepartoPropioRutaAjenaException(MENSAJE_API))
        A.CallTo(Function() _servicio.TramitarEnvio(_envio, True, True)).Returns("Tramitado correctamente.")
        A.CallTo(Function() _dialogos.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored, A(Of Boolean).Ignored)).Returns(True)

        Dim unused = Await ViewModel().TramitarUnEnvio(_envio, AgenciaClasica(), enBucle:=False)

        A.CallTo(Function() _servicio.TramitarEnvio(_envio, True, True)).MustHaveHappenedOnceExactly()
    End Function
End Class

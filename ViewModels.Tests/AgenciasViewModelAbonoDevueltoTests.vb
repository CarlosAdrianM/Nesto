Imports ControlesUsuario.Services
Imports ControlesUsuario.Dialogs
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks

''' <summary>
''' Circuito de devoluciones (NestoAPI, Carlos 02/12/26), en Agencias › Devueltos: «Abonar lo que ha vuelto…» (y su oferta justo después
''' de «ha vuelto» si la caja es para abonar), «Abono hecho por fuera…» y «No procede abonar…».
''' </summary>
<TestClass()>
Public Class AgenciasViewModelAbonoDevueltoTests
    Private servicio As IAgenciaService
    Private dialogService As IServicioDialogos
    Private viewModel As AgenciasViewModel
    Private devuelto As EnvioDevueltoModel

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IAgenciaService)
        dialogService = A.Fake(Of IServicioDialogos)
        viewModel = New AgenciasViewModel(servicio, A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.empresaSeleccionada = New Empresas With {.Número = "1  "}
        devuelto = New EnvioDevueltoModel With {.Numero = 251300, .Pedido = 925137, .Decision = EnvioDevueltoModel.ABONAR, .HaVuelto = True}
        viewModel.listaDevueltos = New ObservableCollection(Of EnvioDevueltoModel) From {devuelto}
        viewModel.DevueltoSeleccionado = devuelto
        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).Returns(Task.FromResult(New List(Of EnvioDevueltoModel) From {devuelto}))
    End Sub

    Private Sub ElAbonoSeHace()
        A.CallTo(Function() dialogService.ShowDialogAsync(AbonarEnvioDevueltoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK)))
    End Sub

    <TestMethod()>
    Public Sub Comandos_SegunLaDecisionYElAbono()
        Assert.IsTrue(viewModel.AbonarEscaneandoDevueltoCommand.CanExecute(Nothing))
        Assert.IsTrue(viewModel.AbonoHechoDevueltoCommand.CanExecute(Nothing))
        Assert.IsTrue(viewModel.NoProcedeAbonarDevueltoCommand.CanExecute(Nothing))

        viewModel.DevueltoSeleccionado = New EnvioDevueltoModel With {.Numero = 2, .Decision = EnvioDevueltoModel.SIN_DECIDIR}
        Assert.IsTrue(viewModel.AbonarEscaneandoDevueltoCommand.CanExecute(Nothing), "sin decidir: la API apunta «Abonar» en el mismo paso")
        Assert.IsFalse(viewModel.NoProcedeAbonarDevueltoCommand.CanExecute(Nothing))

        viewModel.DevueltoSeleccionado = New EnvioDevueltoModel With {.Numero = 3, .Decision = EnvioDevueltoModel.REENVIAR, .EnvioNuevo = 300000}
        Assert.IsFalse(viewModel.AbonarEscaneandoDevueltoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.AbonoHechoDevueltoCommand.CanExecute(Nothing))

        viewModel.DevueltoSeleccionado = New EnvioDevueltoModel With {.Numero = 4, .Decision = EnvioDevueltoModel.ABONAR, .AbonoHecho = True}
        Assert.IsFalse(viewModel.AbonarEscaneandoDevueltoCommand.CanExecute(Nothing), "ya abonado")
        Assert.IsFalse(viewModel.NoProcedeAbonarDevueltoCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Async Function AbrirAbono_ConElEnvio_YSiSeAbonaRefresca() As Task
        ElAbonoSeHace()

        Await viewModel.AbrirAbonoEscaneando(251300)

        A.CallTo(Function() dialogService.ShowDialogAsync(AbonarEnvioDevueltoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).That.Matches(
            Function(p) p.GetValue(Of Integer)(AbonarEnvioDevueltoDialogViewModel.PARAMETRO_ENVIO) = 251300))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos("1  ")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function AbrirAbono_Cerrada_NoRefresca() As Task
        A.CallTo(Function() dialogService.ShowDialogAsync(AbonarEnvioDevueltoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.Cancel)))

        Await viewModel.AbrirAbonoEscaneando(251300)

        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function HaVuelto_ParaAbonar_PreguntaYAbreLaVentana() As Task
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(AgenciasViewModel.TITULO_ABONAR_ESCANEANDO, A(Of String).Ignored)).Returns(True)
        ElAbonoSeHace()

        Await viewModel.OfrecerAbonarTrasHaVuelto(New EnvioHaVueltoModel With {.Envio = 251300, .QueHacer = "Abonar"})

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(AgenciasViewModel.TITULO_ABONAR_ESCANEANDO,
            A(Of String).That.Contains("¿Abonar ahora escaneando lo que viene en la caja?"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() dialogService.ShowDialogAsync(AbonarEnvioDevueltoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function HaVuelto_ParaAbonar_DiceQueNo_NoAbreNada() As Task
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        Await viewModel.OfrecerAbonarTrasHaVuelto(New EnvioHaVueltoModel With {.Envio = 251300, .QueHacer = "Abonar"})

        A.CallTo(Function() dialogService.ShowDialogAsync(A(Of String).Ignored, A(Of ParametrosDialogo).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function HaVuelto_ParaReenviarOSinQueHacer_NoPreguntaNada() As Task
        Await viewModel.OfrecerAbonarTrasHaVuelto(New EnvioHaVueltoModel With {.Envio = 251300, .QueHacer = "Reenviar"})
        Await viewModel.OfrecerAbonarTrasHaVuelto(New EnvioHaVueltoModel With {.Envio = 251300}) ' API anterior
        Await viewModel.OfrecerAbonarTrasHaVuelto(Nothing)

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function HaVuelto_ParaAbonarPeroYaConstaElAbono_NoPregunta() As Task
        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).Returns(Task.FromResult(New List(Of EnvioDevueltoModel) From {
            New EnvioDevueltoModel With {.Numero = 251300, .Decision = EnvioDevueltoModel.ABONAR, .AbonoHecho = True}}))
        Await viewModel.CargarDevueltos()

        Await viewModel.OfrecerAbonarTrasHaVuelto(New EnvioHaVueltoModel With {.Envio = 251300, .QueHacer = "Abonar"})

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Lectura_CajaParaAbonar_OfreceAbonarTrasRefrescar() As Task
        A.CallTo(Function() servicio.MarcarHaVueltoPorLectura("251300")).Returns(Task.FromResult(New EnvioHaVueltoModel With {
            .Envio = 251300, .QueHacer = "Abonar", .Mensaje = "Ha vuelto."}))
        viewModel.LecturaDevuelto = "251300"

        Await viewModel.LeerDevuelto()

        A.CallTo(Function() servicio.CargarListaDevueltos("1  ")).MustHaveHappenedOnceExactly().
            Then(A.CallTo(Function() dialogService.ShowConfirmationAnswer(AgenciasViewModel.TITULO_ABONAR_ESCANEANDO, A(Of String).Ignored)).MustHaveHappenedOnceExactly())
    End Function

    <TestMethod()>
    Public Async Function AbonoHecho_PideLaRectificativaYSiFueParcial_YLoApunta() As Task
        A.CallTo(Function() dialogService.GetText(AgenciasViewModel.TITULO_ABONO_HECHO, A(Of String).Ignored)).Returns("  RC26/0099 ")
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(AgenciasViewModel.TITULO_ABONO_HECHO, A(Of String).Ignored, True)).Returns(True)
        A.CallTo(Function() servicio.ApuntarAbonoHechoDevuelto(251300, A(Of AbonoHechoEnvioPeticion).Ignored)).
            Returns(Task.FromResult(New EstadoAbonoEnvioModel With {.Envio = 251300, .AbonoHecho = True, .Mensaje = "Apuntado."}))

        Await viewModel.AbonoHechoDevueltoSeleccionado()

        A.CallTo(Function() servicio.ApuntarAbonoHechoDevuelto(251300, A(Of AbonoHechoEnvioPeticion).That.Matches(
            Function(p) p.Factura = "RC26/0099" AndAlso p.Parcial))).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification(AgenciasViewModel.TITULO_ABONO_HECHO, "Apuntado.")).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos("1  ")).MustHaveHappened()
        Assert.IsFalse(viewModel.EstaOcupado)
    End Function

    <TestMethod()>
    Public Async Function AbonoHecho_SinFactura_NoLlama() As Task
        A.CallTo(Function() dialogService.GetText(A(Of String).Ignored, A(Of String).Ignored)).Returns(Nothing)

        Await viewModel.AbonoHechoDevueltoSeleccionado()

        A.CallTo(Function() servicio.ApuntarAbonoHechoDevuelto(A(Of Integer).Ignored, A(Of AbonoHechoEnvioPeticion).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function AbonoHecho_FacturaQueNoExiste_ElMensajeDeLaApi() As Task
        A.CallTo(Function() dialogService.GetText(A(Of String).Ignored, A(Of String).Ignored)).Returns("RC26/9999")
        A.CallTo(Function() servicio.ApuntarAbonoHechoDevuelto(A(Of Integer).Ignored, A(Of AbonoHechoEnvioPeticion).Ignored)).
            Throws(New ApiRepartoException("No existe la factura RC26/9999.", 400, "FACTURA_NO_EXISTE", False))

        Await viewModel.AbonoHechoDevueltoSeleccionado()

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("No existe la factura RC26/9999."))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function NoProcede_ConMotivo_LoApunta() As Task
        A.CallTo(Function() dialogService.ShowDialogAsync(MotivoObligatorioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                {MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO, " El cliente se queda el pedido "}})))
        A.CallTo(Function() servicio.NoProcedeAbonarDevuelto(251300, A(Of String).Ignored)).
            Returns(Task.FromResult(New EstadoAbonoEnvioModel With {.Envio = 251300, .AbonoNoProcede = True}))

        Await viewModel.NoProcedeAbonarDevueltoSeleccionado()

        A.CallTo(Function() servicio.NoProcedeAbonarDevuelto(251300, "El cliente se queda el pedido")).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification(AgenciasViewModel.TITULO_NO_PROCEDE_ABONAR, A(Of String).Ignored)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos("1  ")).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Sub CambiarDecision_SoloSiLaApiLoDeja()
        Assert.IsFalse(viewModel.CambiarDecisionDevueltoCommand.CanExecute(Nothing))

        viewModel.DevueltoSeleccionado = New EnvioDevueltoModel With {.Numero = 5, .Decision = EnvioDevueltoModel.ABONAR, .PuedeCambiarDecision = True}

        Assert.IsTrue(viewModel.CambiarDecisionDevueltoCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Async Function CambiarDecision_LlamaALaApiYRefresca() As Task
        devuelto.PuedeCambiarDecision = True
        devuelto.HaVuelto = False
        A.CallTo(Function() dialogService.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                {CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION, EnvioDevueltoModel.SIN_DECIDIR},
                {CambiarDecisionEnvioDialogViewModel.PARAMETRO_MOTIVO, "Esperando al cliente"}})))
        A.CallTo(Function() servicio.CambiarDecisionDevuelto(251300, A(Of CambiarDecisionEnvioPeticion).Ignored)).
            Returns(Task.FromResult(New CambioDecisionEnvioModel With {.Envio = 251300, .Decision = EnvioDevueltoModel.SIN_DECIDIR, .Mensaje = "Sin decidir."}))

        Await viewModel.CambiarDecisionDevueltoSeleccionado()

        A.CallTo(Function() servicio.CambiarDecisionDevuelto(251300, A(Of CambiarDecisionEnvioPeticion).That.Matches(
            Function(p) p.Decision = "SinDecidir" AndAlso p.Motivo = "Esperando al cliente"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos("1  ")).MustHaveHappened()
        Assert.IsFalse(viewModel.EstaOcupado)
    End Function

    <TestMethod()>
    Public Async Function NoProcede_Cancelado_NoLlama() As Task
        A.CallTo(Function() dialogService.ShowDialogAsync(MotivoObligatorioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.Cancel)))

        Await viewModel.NoProcedeAbonarDevueltoSeleccionado()

        A.CallTo(Function() servicio.NoProcedeAbonarDevuelto(A(Of Integer).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function
End Class

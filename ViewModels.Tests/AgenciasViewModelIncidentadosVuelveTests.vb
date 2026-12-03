Imports ControlesUsuario.Services
Imports ControlesUsuario.Dialogs
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks

''' <summary>
''' Sugerencia 1552 (Aida, 02/12/26): en Agencias › Incidentados, la columna «Al llegar» (lo apuntado y si está marcado «vuelve»)
''' y los botones «Vuelve al almacén» / «Quitar “vuelve”», «volver a enviar…» y «abonar» (los mismos pasos que Devueltos). Con
''' una API que no tiene GET Incidentados/Decisiones, la pestaña queda como antes.
''' </summary>
<TestClass()>
Public Class AgenciasViewModelIncidentadosVuelveTests
    Private servicio As IAgenciaService
    Private dialogService As IServicioDialogos
    Private viewModel As AgenciasViewModel
    Private envio As EnviosAgencia
    Private decision As EnvioDevueltoModel

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IAgenciaService)
        dialogService = A.Fake(Of IServicioDialogos)
        viewModel = New AgenciasViewModel(servicio, A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.empresaSeleccionada = New Empresas With {.Número = "1  "}

        envio = New EnviosAgencia With {.Numero = 251300, .Pedido = 925137, .Estado = 3, .Nombre = "Peluquería Ejemplo"}
        decision = New EnvioDevueltoModel With {
            .Numero = 251300, .Pedido = 925137, .Estado = EnvioDevueltoModel.ESTADO_INCIDENTADO, .Nombre = "Peluquería Ejemplo",
            .Direccion = "Calle Vieja 1", .Decision = EnvioDevueltoModel.SIN_DECIDIR}
        A.CallTo(Function() servicio.CargarListaIncidentados(A(Of String).Ignored)).
            ReturnsLazily(Function() New ObservableCollection(Of EnviosAgencia) From {envio})
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).
            ReturnsLazily(Function() Task.FromResult(New List(Of EnvioDevueltoModel) From {decision}))
    End Sub

    Private Async Function CargarYSeleccionar() As Task
        Await viewModel.CargarIncidentados()
        viewModel.envioActual = viewModel.listaIncidentados.First()
    End Function

    <TestMethod()>
    Public Async Function CargarIncidentados_ConDecisiones_RellenaAlLlegarYEnsennaLosBotones() As Task
        decision.Vuelve = True
        decision.Decision = EnvioDevueltoModel.ABONAR

        Await CargarYSeleccionar()

        Assert.IsTrue(viewModel.HayDecisionesIncidentados)
        Assert.AreEqual("Devolución solicitada · Abonar", viewModel.listaIncidentados.First().TextoAlLlegar)
        Assert.IsTrue(viewModel.listaIncidentados.First().MarcadoVuelve)
        Assert.AreSame(decision, viewModel.IncidentadoSeleccionado)
        Assert.AreEqual(AgenciasViewModel.TEXTO_QUITAR_VUELVE, viewModel.TextoBotonVuelve)
        Assert.IsTrue(viewModel.VuelveIncidentadoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.AbonarIncidentadoCommand.CanExecute(Nothing), "ya decidido: no se decide dos veces")
    End Function

    <TestMethod()>
    Public Async Function CargarIncidentados_ApiSinDecisiones_ComoAntes() As Task
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).
            Returns(Task.FromResult(Of List(Of EnvioDevueltoModel))(Nothing))

        Await CargarYSeleccionar()

        Assert.IsFalse(viewModel.HayDecisionesIncidentados)
        Assert.AreEqual(1, viewModel.listaIncidentados.Count)
        Assert.IsNull(viewModel.listaIncidentados.First().TextoAlLlegar)
        Assert.IsNull(viewModel.IncidentadoSeleccionado)
        Assert.IsFalse(viewModel.VuelveIncidentadoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.ReenviarIncidentadoCommand.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function CargarIncidentados_FallaLaLecturaDeDecisiones_LaListaSaleIgual() As Task
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).
            ThrowsAsync(New InvalidOperationException("error de red"))

        Await viewModel.CargarIncidentados()

        Assert.IsFalse(viewModel.HayDecisionesIncidentados)
        Assert.AreEqual(1, viewModel.listaIncidentados.Count)
        A.CallTo(Sub() dialogService.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Vuelve_SinMarcar_MarcaEnsennaElMensajeYRecarga() As Task
        Await CargarYSeleccionar()
        Assert.AreEqual("Solicitada devolución a origen", viewModel.TextoBotonVuelve)
        A.CallTo(Function() servicio.MarcarVuelveEnvio(251300)).Returns(Task.FromResult(New EnvioVuelveModel With {
            .Envio = 251300, .Vuelve = True, .Mensaje = "Envío 251300 marcado: vuelve al almacén. Ya sale en Agencias › Devueltos."}))

        Await viewModel.MarcarOQuitarVuelveIncidentado()

        A.CallTo(Function() servicio.MarcarVuelveEnvio(251300)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.QuitarVuelveEnvio(A(Of Integer).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() dialogService.ShowNotification("Solicitada devolución a origen", "Envío 251300 marcado: vuelve al almacén. Ya sale en Agencias › Devueltos.")).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedTwiceExactly()
        Assert.AreEqual(251300, viewModel.envioActual.Numero, "sigue seleccionado el mismo envío")
    End Function

    ' Carlos y Aida (02/12/26): la marca se llama «Solicitada devolución a origen»; si la API no trae mensaje, el nuestro
    <TestMethod()>
    Public Async Function Vuelve_SinMensajeDeLaApi_ElTextoDeLaDevolucionSolicitada() As Task
        Await CargarYSeleccionar()
        A.CallTo(Function() servicio.MarcarVuelveEnvio(251300)).Returns(Task.FromResult(New EnvioVuelveModel With {.Envio = 251300, .Vuelve = True}))

        Await viewModel.MarcarOQuitarVuelveIncidentado()

        A.CallTo(Sub() dialogService.ShowNotification("Solicitada devolución a origen", "Envío 251300 marcado: solicitada la devolución a origen.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Vuelve_YaMarcado_QuitaLaMarca() As Task
        decision.Vuelve = True
        Await CargarYSeleccionar()
        A.CallTo(Function() servicio.QuitarVuelveEnvio(251300)).Returns(Task.FromResult(New EnvioVuelveModel With {.Envio = 251300, .Mensaje = "Quitada."}))

        Await viewModel.MarcarOQuitarVuelveIncidentado()

        A.CallTo(Function() servicio.QuitarVuelveEnvio(251300)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.MarcarVuelveEnvio(A(Of Integer).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() dialogService.ShowNotification(AgenciasViewModel.TEXTO_QUITAR_VUELVE, "Quitada.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Vuelve_LaApiDice409_SeEnsennaSuTextoYNoRecarga() As Task
        Await CargarYSeleccionar()
        A.CallTo(Function() servicio.MarcarVuelveEnvio(251300)).ThrowsAsync(
            ErroresApiReparto.Excepcion(409, "{""Message"":""El envío 251300 ya está devuelto por la agencia."",""Codigo"":""YA_DEVUELTO""}", "sin permiso"))

        Await viewModel.MarcarOQuitarVuelveIncidentado()

        A.CallTo(Sub() dialogService.ShowError("El envío 251300 ya está devuelto por la agencia.")).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Abonar_Incidentado_UsaElMismoPasoQueDevueltosYRecarga() As Task
        Await CargarYSeleccionar()
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(True)
        A.CallTo(Function() servicio.AbonarEnvioDevuelto(251300)).Returns(Task.FromResult(New DecisionReenvioModel With {.Mensaje = "Apuntado: al llegar se abonará."}))

        Await viewModel.AbonarIncidentadoSeleccionado()

        A.CallTo(Function() servicio.AbonarEnvioDevuelto(251300)).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification(DecisorEnviosDevueltos.TITULO_ABONAR, "Apuntado: al llegar se abonará.")).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedTwiceExactly()
    End Function

    <TestMethod()>
    Public Async Function Reenviar_Incidentado_AbreElDialogoDeDevueltos() As Task
        Await CargarYSeleccionar()
        A.CallTo(Function() dialogService.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.Cancel, New ParametrosDialogo())))

        Await viewModel.ReenviarIncidentadoSeleccionado()

        A.CallTo(Function() dialogService.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).That.Matches(
            Function(p) p.GetValue(Of Integer)(ReenviarEnvioDialogViewModel.PARAMETRO_ENVIO) = 251300 AndAlso
                        p.GetValue(Of String)(ReenviarEnvioDialogViewModel.PARAMETRO_DIRECCION) = "Calle Vieja 1"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.ReenviarEnvioDevuelto(A(Of Integer).Ignored, A(Of ReenvioEnvioPeticion).Ignored)).MustNotHaveHappened()
    End Function

    ' ===== Carlos 03/12/26: «Cambiar decisión…» también en Incidentados (David apuntó «Reenviar» en incidentados sin la devolución
    ' solicitada y Aida no podía deshacerlo) =====

    Private Sub ElDialogoDeCambioDevuelve(decisionNueva As String, motivo As String)
        A.CallTo(Function() dialogService.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                {CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION, decisionNueva},
                {CambiarDecisionEnvioDialogViewModel.PARAMETRO_MOTIVO, motivo}})))
    End Sub

    <TestMethod()>
    Public Async Function CambiarDecisionIncidentado_SoloConAlgoApuntadoQueLaApiDejaCambiar() As Task
        ' Sin decidir: no hay nada que cambiar (aunque la API dijera que sí)
        decision.PuedeCambiarDecision = True
        Await CargarYSeleccionar()
        Assert.IsFalse(viewModel.CambiarDecisionIncidentadoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.PuedeCambiarDecisionIncidentado)

        ' Apuntado pero la API no lo deja (la caja ha vuelto, el reenvío tiene etiqueta…)
        decision.Decision = EnvioDevueltoModel.REENVIAR
        decision.EnvioNuevo = 300000
        decision.PuedeCambiarDecision = False
        Await CargarYSeleccionar()
        Assert.IsFalse(viewModel.CambiarDecisionIncidentadoCommand.CanExecute(Nothing))

        ' Apuntado y la API lo deja
        decision.PuedeCambiarDecision = True
        Await CargarYSeleccionar()
        Assert.IsTrue(viewModel.CambiarDecisionIncidentadoCommand.CanExecute(Nothing))
        Assert.IsTrue(viewModel.PuedeCambiarDecisionIncidentado)
    End Function

    <TestMethod()>
    Public Async Function CambiarDecisionIncidentado_ApiAnteriorSinDecisiones_NoSeVe() As Task
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).
            Returns(Task.FromResult(Of List(Of EnvioDevueltoModel))(Nothing))

        Await CargarYSeleccionar()

        Assert.IsFalse(viewModel.CambiarDecisionIncidentadoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.PuedeCambiarDecisionIncidentado)
    End Function

    <TestMethod()>
    Public Async Function CambiarDecisionIncidentado_QuitarElReenviar_LlamaALaApiYRecargaEnElMismoEnvio() As Task
        decision.Decision = EnvioDevueltoModel.REENVIAR
        decision.EnvioNuevo = 300000
        decision.PuedeCambiarDecision = True
        Await CargarYSeleccionar()
        ElDialogoDeCambioDevuelve(EnvioDevueltoModel.SIN_DECIDIR, " No se ha solicitado la devolución ")
        A.CallTo(Function() servicio.CambiarDecisionDevuelto(251300, A(Of CambiarDecisionEnvioPeticion).Ignored)).
            Returns(Task.FromResult(New CambioDecisionEnvioModel With {
                .Envio = 251300, .Decision = EnvioDevueltoModel.SIN_DECIDIR, .EnvioAnulado = 300000,
                .Mensaje = "Envío 251300: de volver a enviar a sin decidir. Se ha anulado el reenvío 300000."}))

        Await viewModel.CambiarDecisionIncidentadoSeleccionado()

        A.CallTo(Function() dialogService.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).That.Matches(
            Function(p) p.GetValue(Of Integer)(CambiarDecisionEnvioDialogViewModel.PARAMETRO_ENVIO) = 251300 AndAlso
                        p.GetValue(Of String)(CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION_ACTUAL) = EnvioDevueltoModel.REENVIAR))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CambiarDecisionDevuelto(251300, A(Of CambiarDecisionEnvioPeticion).That.Matches(
            Function(p) p.Decision = EnvioDevueltoModel.SIN_DECIDIR AndAlso p.Motivo = "No se ha solicitado la devolución"))).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification(DecisorEnviosDevueltos.TITULO_CAMBIAR_DECISION,
            A(Of String).That.Contains("Se ha anulado el reenvío 300000."))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedTwiceExactly()
        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).MustNotHaveHappened()
        Assert.AreEqual(251300, viewModel.envioActual.Numero, "sigue seleccionado el mismo envío")
        Assert.IsFalse(viewModel.EstaOcupado)
    End Function

    <TestMethod()>
    Public Async Function CambiarDecisionIncidentado_LaApiDice409_SuTextoYNoRecarga() As Task
        decision.Decision = EnvioDevueltoModel.REENVIAR
        decision.EnvioNuevo = 300000
        decision.PuedeCambiarDecision = True
        Await CargarYSeleccionar()
        ElDialogoDeCambioDevuelve(EnvioDevueltoModel.ABONAR, "Lo quiere abonar")
        A.CallTo(Function() servicio.CambiarDecisionDevuelto(251300, A(Of CambiarDecisionEnvioPeticion).Ignored)).ThrowsAsync(
            ErroresApiReparto.Excepcion(409, "{""Message"":""El reenvío 300000 del envío 251300 ya tiene la etiqueta impresa o ha salido."",""Codigo"":""REENVIO_CON_ETIQUETA""}", "conflicto"))

        Await viewModel.CambiarDecisionIncidentadoSeleccionado()

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("El reenvío 300000 del envío 251300 ya tiene la etiqueta impresa o ha salido."))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedOnceExactly()
        Assert.IsFalse(viewModel.EstaOcupado)
    End Function

    <TestMethod()>
    Public Async Function CambiarDecisionIncidentado_Cancelado_NoLlama() As Task
        decision.Decision = EnvioDevueltoModel.ABONAR
        decision.PuedeCambiarDecision = True
        Await CargarYSeleccionar()
        A.CallTo(Function() dialogService.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.Cancel)))

        Await viewModel.CambiarDecisionIncidentadoSeleccionado()

        A.CallTo(Function() servicio.CambiarDecisionDevuelto(A(Of Integer).Ignored, A(Of CambiarDecisionEnvioPeticion).Ignored)).MustNotHaveHappened()
        A.CallTo(Function() servicio.CargarIncidentadosConDecision(A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Function
End Class

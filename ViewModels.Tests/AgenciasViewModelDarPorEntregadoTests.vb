Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Services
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
''' Sugerencia 1560 (Almacén, 02/12/26): «Dar por entregado…» en Agencias (Retrasados y Tramitados) un envío del reparto propio que se
''' entregó sin cerrarlo en la parada (POST api/RepartoPropio/Envios/{id}/DarPorEntregado).
''' </summary>
<TestClass()>
Public Class AgenciasViewModelDarPorEntregadoTests
    Private Const REPARTO_PROPIO As Integer = Constantes.Agencias.AGENCIA_REPARTO_PROPIO

    Private servicio As IAgenciaService
    Private configuracion As IConfiguracion
    Private dialogService As IServicioDialogos
    Private viewModel As AgenciasViewModel
    Private envio As EnviosAgencia

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IAgenciaService)
        ' Sin ningún grupo: el botón no depende del grupo (lo decide la API con su 403)
        configuracion = A.Fake(Of IConfiguracion)
        dialogService = A.Fake(Of IServicioDialogos)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.AhoraDarPorEntregado = Function() New Date(2026, 12, 2, 10, 15, 0)
        envio = New EnviosAgencia With {.Numero = 251511, .Agencia = REPARTO_PROPIO, .Pedido = 930999, .Cliente = "15191", .Contacto = "0",
            .Nombre = "SALÓN DE PRUEBA", .Estado = 1, .Fecha = New Date(2026, 11, 25)}
        viewModel.listaEnviosTramitados = New ObservableCollection(Of EnviosAgencia) From {envio}
        viewModel.envioActual = envio
        Fake.ClearRecordedCalls(dialogService)
    End Sub

    Private Sub ElUsuarioContesta(motivo As String, fecha As Date?)
        Dim resultado As ResultadoDialogo = If(motivo Is Nothing,
            New ResultadoDialogo(ResultadoBoton.Cancel),
            New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                {DarPorEntregadoDialogViewModel.PARAMETRO_MOTIVO, motivo},
                {DarPorEntregadoDialogViewModel.PARAMETRO_FECHA, fecha}}))
        A.CallTo(Function() dialogService.ShowDialogAsync(DarPorEntregadoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(resultado))
    End Sub

    <TestMethod()>
    Public Sub Boton_SoloEnviosDelRepartoPropioEnReparto_SinMirarGrupos()
        Assert.IsTrue(viewModel.MostrarDarPorEntregadoReparto)
        Assert.IsTrue(viewModel.DarPorEntregadoRepartoCommand.CanExecute(Nothing))

        viewModel.envioActual = New EnviosAgencia With {.Numero = 1, .Agencia = 1, .Pedido = 930999, .Estado = 1}
        Assert.IsFalse(viewModel.MostrarDarPorEntregadoReparto, "otra agencia")

        viewModel.envioActual = New EnviosAgencia With {.Numero = 2, .Agencia = REPARTO_PROPIO, .Pedido = 930999, .Estado = 3}
        Assert.IsTrue(viewModel.MostrarDarPorEntregadoReparto, "incidentado")

        viewModel.envioActual = New EnviosAgencia With {.Numero = 3, .Agencia = REPARTO_PROPIO, .Pedido = 930999, .Estado = 2}
        Assert.IsFalse(viewModel.MostrarDarPorEntregadoReparto, "ya entregado")
    End Sub

    <TestMethod()>
    Public Async Function DarPorEntregado_Retrasado_LlamaConClaveYRecargaRetrasados() As Task
        viewModel.PestannaNombre = Pestannas.RETRASADOS
        Dim retrasado As New EnvioRetrasadoModel With {.Numero = 251511, .Agencia = REPARTO_PROPIO, .Pedido = 930999, .Empresa = "1", .Fecha = New Date(2026, 11, 25)}
        viewModel.envioRetrasadoActual = retrasado
        ElUsuarioContesta("Lo entregó Miguel sin leer", New Date(2026, 11, 27))
        Dim pedida As PeticionDarPorEntregadoReparto = Nothing
        A.CallTo(Function() servicio.DarPorEntregadoReparto(251511, A(Of PeticionDarPorEntregadoReparto).Ignored)).
            ReturnsLazily(Function(id As Integer, p As PeticionDarPorEntregadoReparto)
                              pedida = p
                              Return Task.FromResult(New EstadoEnvioRepartoModel With {.EnvioId = id, .Estado = "Entregado"})
                          End Function)
        Fake.ClearRecordedCalls(servicio)

        Await viewModel.DarPorEntregadoRepartoSeleccionado()

        Assert.IsNotNull(pedida)
        Assert.AreEqual("Lo entregó Miguel sin leer", pedida.Motivo)
        Assert.AreEqual(New Date(2026, 11, 27), pedida.FechaEntrega)
        Assert.IsTrue(pedida.ClaveIdempotencia.HasValue)
        A.CallTo(Function() servicio.CargarListaRetrasados(A(Of Integer).Ignored, A(Of Integer?).Ignored, A(Of String).Ignored)).MustHaveHappened()
        A.CallTo(Sub() dialogService.ShowNotification(DadorPorEntregadoReparto.TITULO, A(Of String).That.Contains("dado por entregado"))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function DarPorEntregado_Cancelado_NoLlama() As Task
        ElUsuarioContesta(Nothing, Nothing)

        Await viewModel.DarPorEntregadoRepartoSeleccionado()

        A.CallTo(Function() servicio.DarPorEntregadoReparto(A(Of Integer).Ignored, A(Of PeticionDarPorEntregadoReparto).Ignored)).MustNotHaveHappened()
        Assert.AreEqual(CShort(1), envio.Estado)
    End Function

    <TestMethod()>
    Public Async Function DarPorEntregado_ConReembolso409_SuMensajeYNoCambiaNada() As Task
        ElUsuarioContesta("ya está", New Date(2026, 12, 2))
        A.CallTo(Function() servicio.DarPorEntregadoReparto(251511, A(Of PeticionDarPorEntregadoReparto).Ignored)).Throws(
            ErroresApiReparto.Excepcion(409, "{""Message"":""El envío 251511 lleva 45,00 € de reembolso: que lo entregue el repartidor en Ariadna con su cobro."",""Codigo"":""CON_REEMBOLSO""}", Nothing))

        Await viewModel.DarPorEntregadoRepartoSeleccionado()

        A.CallTo(Sub() dialogService.ShowError("El envío 251511 lleva 45,00 € de reembolso: que lo entregue el repartidor en Ariadna con su cobro.")).MustHaveHappenedOnceExactly()
        Assert.AreEqual(CShort(1), envio.Estado)
        Assert.IsTrue(viewModel.listaEnviosTramitados.Contains(envio))
    End Function

    <TestMethod()>
    Public Async Function DarPorEntregado_Sin403DeLaApi_SuMensajeDeUsted() As Task
        ElUsuarioContesta("ya está", New Date(2026, 12, 2))
        A.CallTo(Function() servicio.DarPorEntregadoReparto(251511, A(Of PeticionDarPorEntregadoReparto).Ignored)).Throws(
            ErroresApiReparto.Excepcion(403, "{""Message"":""Dar por entregado un envío del reparto propio es cosa de Almacén, Dirección e Informática.""}", Nothing))

        Await viewModel.DarPorEntregadoRepartoSeleccionado()

        A.CallTo(Sub() dialogService.ShowError("Dar por entregado un envío del reparto propio es cosa de Almacén, Dirección e Informática.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function DarPorEntregado_Tramitados_RecargaTramitados() As Task
        viewModel.PestannaNombre = Pestannas.TRAMITADOS
        ElUsuarioContesta("ya está", New Date(2026, 12, 2))
        A.CallTo(Function() servicio.DarPorEntregadoReparto(251511, A(Of PeticionDarPorEntregadoReparto).Ignored)).
            Returns(Task.FromResult(New EstadoEnvioRepartoModel With {.EnvioId = 251511, .Estado = "Entregado"}))

        Await viewModel.DarPorEntregadoRepartoSeleccionado()

        Assert.AreEqual(CShort(Constantes.Agencias.ESTADO_ENTREGADO_ENVIO), envio.Estado)
        A.CallTo(Function() servicio.DarPorEntregadoReparto(251511, A(Of PeticionDarPorEntregadoReparto).That.Matches(Function(p) p.FechaEntrega Is Nothing))).MustHaveHappenedOnceExactly()
    End Function
End Class

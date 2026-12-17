Imports System.Collections.ObjectModel
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Services
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels
Imports System.Threading.Tasks

''' <summary>
''' Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): el botón «Perdido por la agencia…» de Incidentados y Retrasados y la
''' pestaña «Perdidos» (lista, casilla de los cerrados, botones según la API, copiar el texto, Excel y el servidor sin actualizar).
''' </summary>
<TestClass()>
Public Class AgenciasViewModelPerdidosTests
    Private servicio As IAgenciaService
    Private perdidos As IServicioEnviosPerdidos
    Private dialogService As IServicioDialogos
    Private viewModel As AgenciasViewModel

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IAgenciaService)
        perdidos = A.Fake(Of IServicioEnviosPerdidos)
        A.CallTo(Function() servicio.EnviosPerdidos).Returns(perdidos)
        dialogService = A.Fake(Of IServicioDialogos)
        viewModel = New AgenciasViewModel(servicio, A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.empresaSeleccionada = New Empresas With {.Número = "1  "}
    End Sub

    Private Shared Function Perdido(envio As Integer, Optional reclamar As Boolean = True, Optional resolver As Boolean = False, Optional aparecer As Boolean = True) As EnvioPerdidoModel
        Return New EnvioPerdidoModel With {
            .Envio = envio, .Pedido = 925137, .NombreAgencia = "GLS", .Cliente = "10001", .Nombre = "Peluquería Ejemplo",
            .Estado = EnvioPerdidoModel.POR_RECLAMAR, .Coste = 11.5D, .MaximoLegal = 23.57D, .FechaRegistro = New Date(2026, 12, 17),
            .EstadoReposicion = "Pendiente de salir", .TextoReclamacion = "Estimados señores: el envío " & envio & " no ha llegado.",
            .PuedeReclamar = reclamar, .PuedeResolver = resolver, .PuedeAparecer = aparecer}
    End Function

    Private Sub ListaDePerdidos(ParamArray lista As EnvioPerdidoModel())
        A.CallTo(Function() perdidos.Cargar(A(Of Boolean).Ignored)).ReturnsLazily(Function() Task.FromResult(lista.ToList()))
    End Sub

    ' ------------------------------------------------------------------ el botón de Incidentados y Retrasados

    <TestMethod()>
    Public Sub RegistrarPerdido_SoloEnIncidentadosYRetrasadosConEnvio()
        viewModel.envioActual = New EnviosAgencia With {.Numero = 251300, .Pedido = 925137, .Estado = 3}
        viewModel.PestannaNombre = Pestannas.DEVUELTOS
        Assert.IsFalse(viewModel.RegistrarPerdidoCommand.CanExecute(Nothing))

        viewModel.PestannaNombre = Pestannas.RETRASADOS
        viewModel.envioActual = New EnviosAgencia With {.Numero = 251300, .Pedido = 925137, .Estado = 1}
        Assert.IsTrue(viewModel.RegistrarPerdidoCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Async Function RegistrarPerdido_NoPuede_EnsennaElMotivoDeLaApi() As Task
        viewModel.envioActual = New EnviosAgencia With {.Numero = 251300, .Pedido = 925137, .Estado = 3}
        A.CallTo(Function() perdidos.LeerPropuesta(251300)).Returns(New EnvioPerdidoPropuestaModel With {
            .Envio = 251300, .PuedeRegistrar = False, .MotivoNoPuede = "Los envíos del reparto propio se cierran como «Perdido» en su pantalla."})

        Dim hecho As Boolean = Await viewModel.RegistrarPerdidoEnvioSeleccionado()

        Assert.IsFalse(hecho)
        A.CallTo(Sub() dialogService.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, "Los envíos del reparto propio se cierran como «Perdido» en su pantalla.")).MustHaveHappenedOnceExactly()
        A.CallTo(Function() perdidos.Registrar(A(Of Integer).Ignored, A(Of RegistrarPerdidoPeticion).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function RegistrarPerdido_Hecho_DiceLaNotaYRecargaRetrasados() As Task
        viewModel.PestannaNombre = Pestannas.RETRASADOS
        viewModel.envioActual = New EnviosAgencia With {.Numero = 251300, .Pedido = 925137, .Estado = 1}
        A.CallTo(Function() perdidos.LeerPropuesta(251300)).Returns(New EnvioPerdidoPropuestaModel With {.Envio = 251300, .PuedeRegistrar = True})
        A.CallTo(Function() dialogService.ShowDialogAsync(PerdidoAgenciaDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)).
            Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                {PerdidoAgenciaDialogViewModel.PARAMETRO_PETICION, New RegistrarPerdidoPeticion With {.Motivo = "GLS no lo encuentra"}}})))
        A.CallTo(Function() perdidos.Registrar(251300, A(Of RegistrarPerdidoPeticion).That.Matches(Function(p) Not p.Ensayo))).
            Returns(New EnvioPerdidoResultadoModel With {.NotaReposicion = 933500})
        Fake.ClearRecordedCalls(servicio)

        Dim hecho As Boolean = Await viewModel.RegistrarPerdidoEnvioSeleccionado()

        Assert.IsTrue(hecho)
        A.CallTo(Sub() dialogService.ShowNotification(GestorEnviosPerdidos.TITULO_PERDIDO, A(Of String).That.Contains("933500"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.CargarListaRetrasados(A(Of Integer).Ignored, A(Of Integer?).Ignored, A(Of String).Ignored)).MustHaveHappened()
    End Function

    ' ------------------------------------------------------------------ la pestaña Perdidos

    <TestMethod()>
    Public Async Function AlEntrarEnLaPestanna_CargaSoloLosAbiertos() As Task
        ListaDePerdidos(Perdido(251300), Perdido(251301))

        viewModel.PestannaNombre = Pestannas.PERDIDOS
        Await viewModel.CargarPerdidos()

        Assert.AreEqual(2, viewModel.listaPerdidos.Count)
        Assert.IsFalse(viewModel.HayMensajePerdidos)
        A.CallTo(Function() perdidos.Cargar(True)).MustHaveHappened()
        A.CallTo(Function() perdidos.Cargar(False)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function VerTambienLosCerrados_PideTodos() As Task
        ListaDePerdidos(Perdido(251300))

        viewModel.VerPerdidosCerrados = True
        Await viewModel.CargarPerdidos()

        A.CallTo(Function() perdidos.Cargar(False)).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function ServidorSinActualizar_MensajeEnLaPestannaSinError() As Task
        A.CallTo(Function() perdidos.Cargar(A(Of Boolean).Ignored)).Throws(New ApiRepartoException(ErroresApiReparto.MENSAJE_SERVIDOR_SIN_ACTUALIZAR, 404, Nothing, True))

        Await viewModel.CargarPerdidos()

        Assert.AreEqual(0, viewModel.listaPerdidos.Count)
        Assert.AreEqual(GestorEnviosPerdidos.MENSAJE_SERVIDOR_SIN_ACTUALIZAR, viewModel.MensajePerdidos)
        A.CallTo(Sub() dialogService.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function SinScript_MensajeDeUsted() As Task
        A.CallTo(Function() perdidos.Cargar(A(Of Boolean).Ignored)).Throws(New ApiRepartoException("Falta el script", 503, "SIN_SCRIPT", True))

        Await viewModel.CargarPerdidos()

        Assert.AreEqual(GestorEnviosPerdidos.MENSAJE_SIN_SCRIPT, viewModel.MensajePerdidos)
    End Function

    <TestMethod()>
    Public Async Function Botones_SegunLoQueDiceLaApi() As Task
        ListaDePerdidos(Perdido(251300, reclamar:=True, resolver:=False, aparecer:=False))
        Await viewModel.CargarPerdidos()

        Assert.IsFalse(viewModel.ReclamadaPerdidoCommand.CanExecute(Nothing))
        viewModel.PerdidoSeleccionado = viewModel.listaPerdidos.First()

        Assert.IsTrue(viewModel.ReclamadaPerdidoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.AceptadaPerdidoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.RechazadaPerdidoCommand.CanExecute(Nothing))
        Assert.IsFalse(viewModel.AparecidoPerdidoCommand.CanExecute(Nothing))
        Assert.IsTrue(viewModel.CopiarTextoReclamacionCommand.CanExecute(Nothing))
        Assert.IsTrue(viewModel.ExportarPerdidosExcelCommand.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function Reclamada_RecargaYDejaSeleccionadoElMismo() As Task
        ListaDePerdidos(Perdido(251300), Perdido(251301))
        Await viewModel.CargarPerdidos()
        viewModel.PerdidoSeleccionado = viewModel.listaPerdidos.Last()
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(GestorEnviosPerdidos.TITULO_RECLAMADA, A(Of String).Ignored)).Returns(True)

        Await viewModel.ReclamadaPerdidoSeleccionado()

        A.CallTo(Function() perdidos.Reclamada(251301, Nothing)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() perdidos.Cargar(True)).MustHaveHappenedTwiceExactly()
        Assert.AreEqual(251301, viewModel.PerdidoSeleccionado.Envio)
    End Function

    <TestMethod()>
    Public Async Function CopiarTexto_AlPortapapeles() As Task
        ListaDePerdidos(Perdido(251300))
        Await viewModel.CargarPerdidos()
        viewModel.PerdidoSeleccionado = viewModel.listaPerdidos.First()
        Dim portapapeles = A.Fake(Of IServicioPortapapeles)
        A.CallTo(Function() portapapeles.Copiar(A(Of String).Ignored)).Returns(True)
        viewModel.Portapapeles = portapapeles

        viewModel.CopiarTextoReclamacion()

        A.CallTo(Function() portapapeles.Copiar("Estimados señores: el envío 251300 no ha llegado.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Sub Excel_ColumnasYFila()
        CollectionAssert.AreEqual({"Fecha", "Agencia", "Pedido", "Nº Cliente", "Nombre", "Coste", "Reposición", "Reclamación", "Máximo", "Aceptado", "Envío"},
                                  AgenciasViewModel.ColumnasExcelPerdidos().Select(Function(c) c.Cabecera).ToList())
        Dim fila As Object() = AgenciasViewModel.FilaExcelPerdido(Perdido(251300))

        Assert.AreEqual(New Date(2026, 12, 17), fila(0))
        Assert.AreEqual("GLS", fila(1))
        Assert.AreEqual(925137, fila(2))
        Assert.AreEqual(11.5D, fila(5))
        Assert.AreEqual("Pendiente de salir", fila(6))
        Assert.AreEqual("Por reclamar", fila(7))
        Assert.AreEqual(23.57D, fila(8))
        Assert.IsNull(fila(9))
        Assert.AreEqual(251300, fila(10))
    End Sub

    <TestMethod()>
    Public Async Function Excel_GuardaLoQueSeVe() As Task
        ListaDePerdidos(Perdido(251300))
        Await viewModel.CargarPerdidos()
        Dim guardador = A.Fake(Of IGuardadorFicherosDescarga)
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)) _
            .Returns("C:\Descargas\Perdidos 2026-12-17.xlsx")
        viewModel.GuardadorExcel = guardador

        Dim ruta As String = viewModel.ExportarPerdidosExcel(New Date(2026, 12, 17))

        Assert.AreEqual("C:\Descargas\Perdidos 2026-12-17.xlsx", ruta)
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, "Perdidos 2026-12-17.xlsx", A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() guardador.Guardar("C:\Descargas\Perdidos 2026-12-17.xlsx", A(Of Byte()).Ignored)).MustHaveHappenedOnceExactly()
    End Function
End Class

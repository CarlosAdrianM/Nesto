Imports ControlesUsuario.Services
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels
Imports Newtonsoft.Json.Linq
Imports System.Collections.ObjectModel
Imports System.Threading.Tasks

''' <summary>
''' Circuito de devoluciones (NestoAPI, Carlos 02/12/26), punto 6, en Agencias › Devueltos: «ha vuelto» pide la etiqueta del reenvío
''' (imprimirEtiqueta=true), destaca qué hacer con la caja, dice si la etiqueta ha salido (y dónde) o por qué no y, si se imprime en
''' Nesto, deja el reenvío seleccionado en Pendientes.
''' </summary>
<TestClass()>
Public Class AgenciasViewModelEtiquetaReenvioTests
    Private servicio As IAgenciaService
    Private dialogService As IServicioDialogos
    Private viewModel As AgenciasViewModel

    <TestInitialize()>
    Public Sub Initialize()
        servicio = A.Fake(Of IAgenciaService)
        dialogService = A.Fake(Of IServicioDialogos)
        viewModel = New AgenciasViewModel(servicio, A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.empresaSeleccionada = New Empresas With {.Número = "1  "}
        viewModel.listaDevueltos = New ObservableCollection(Of EnvioDevueltoModel)
        A.CallTo(Function() servicio.CargarListaDevueltos(A(Of String).Ignored)).Returns(Task.FromResult(New List(Of EnvioDevueltoModel)))
    End Sub

    <TestMethod()>
    Public Sub Contrato_HaVueltoPideLaEtiqueta()
        Assert.AreEqual("EnviosAgencias/250875/HaVuelto?imprimirEtiqueta=true", AgenciaService.RutaHaVueltoImprimiendoEtiqueta(250875))
        Dim cuerpo = JObject.Parse(AgenciaService.CuerpoHaVueltoPorLectura(" 8012345678901 "))
        Assert.AreEqual("8012345678901", CStr(cuerpo("Codigo")))
        Assert.IsTrue(CBool(cuerpo("ImprimirEtiqueta")), "LecturaHaVueltoDTO.ImprimirEtiqueta de NestoAPI")
    End Sub

    <TestMethod()>
    Public Sub TextoQueHacer_DestacaLoQueDiceLaApi()
        StringAssert.StartsWith(AgenciasViewModel.TextoQueHacer(New EnvioHaVueltoModel With {.Envio = 1, .QueHacer = "Abonar"}), "QUÉ HACER: ABONAR")
        Assert.AreEqual("QUÉ HACER: VOLVER A ENVIAR. Sale en el reenvío 300000.",
                        AgenciasViewModel.TextoQueHacer(New EnvioHaVueltoModel With {.QueHacer = "Reenviar", .EnvioNuevo = 300000}))
        StringAssert.StartsWith(AgenciasViewModel.TextoQueHacer(New EnvioHaVueltoModel With {.QueHacer = "SinDecidir"}), "QUÉ HACER: SIN DECIDIR")
        Assert.IsNull(AgenciasViewModel.TextoQueHacer(New EnvioHaVueltoModel), "API anterior: nada")
        Assert.IsNull(AgenciasViewModel.TextoQueHacer(Nothing))
    End Sub

    <TestMethod()>
    Public Sub TextoEtiqueta_ImpresaPorQueNoOEnNesto()
        Assert.AreEqual("La etiqueta del reenvío 300000 ya se ha impreso en ZEBRA-ALGETE.",
            AgenciasViewModel.TextoEtiquetaDelReenvio(New EnvioHaVueltoModel With {.EnvioNuevo = 300000, .EtiquetaImpresa = True, .Impresora = "ZEBRA-ALGETE "}))
        Assert.AreEqual("La etiqueta del reenvío 300000 no ha salido: No tiene impresora de etiquetas para CTT.",
            AgenciasViewModel.TextoEtiquetaDelReenvio(New EnvioHaVueltoModel With {.EnvioNuevo = 300000, .MotivoSinEtiqueta = "No tiene impresora de etiquetas para CTT."}))
        Dim enNesto As String = AgenciasViewModel.TextoEtiquetaDelReenvio(New EnvioHaVueltoModel With {
            .Pedido = 925137, .EnvioNuevo = 300000, .MotivoSinEtiqueta = "La etiqueta de GLS se imprime en Nesto.",
            .ReenvioPendienteDeEtiqueta = New ReenvioPendienteDeEtiquetaModel With {.Envio = 300000, .NombreAgencia = "GLS", .EtiquetaEnNesto = True}})
        StringAssert.Contains(enNesto, "reenvío 300000 (GLS) se imprime desde Nesto")
        StringAssert.Contains(enNesto, "pestaña Pendientes")
        StringAssert.Contains(enNesto, "pedido 925137")
        Assert.AreEqual(String.Empty, AgenciasViewModel.TextoEtiquetaDelReenvio(New EnvioHaVueltoModel With {.Envio = 1}), "sin reenvío esperando: nada")
    End Sub

    <TestMethod()>
    Public Async Function Lectura_EtiquetaImpresa_LoDiceYDestacaQueHacer() As Task
        A.CallTo(Function() servicio.MarcarHaVueltoPorLectura("251300")).Returns(Task.FromResult(New EnvioHaVueltoModel With {
            .Envio = 251300, .QueHacer = "Reenviar", .EnvioNuevo = 300000, .EtiquetaImpresa = True, .Impresora = "ZEBRA",
            .Mensaje = "La caja del envío 251300 ha vuelto."}))
        viewModel.LecturaDevuelto = "251300"

        Await viewModel.LeerDevuelto()

        Assert.AreEqual("QUÉ HACER: VOLVER A ENVIAR. Sale en el reenvío 300000.", viewModel.QueHacerLecturaDevuelto)
        Assert.AreEqual("La caja del envío 251300 ha vuelto. La etiqueta del reenvío 300000 ya se ha impreso en ZEBRA.", viewModel.MensajeLecturaDevuelto)
        Assert.IsNull(viewModel.PendienteASeleccionar, "ya impresa: nada que seleccionar")
        A.CallTo(Sub() dialogService.ShowNotification(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Lectura_EtiquetaEnNesto_QuedaSeleccionadoEnPendientes() As Task
        A.CallTo(Function() servicio.MarcarHaVueltoPorLectura("251300")).Returns(Task.FromResult(New EnvioHaVueltoModel With {
            .Envio = 251300, .Pedido = 925137, .QueHacer = "Reenviar", .EnvioNuevo = 300000,
            .ReenvioPendienteDeEtiqueta = New ReenvioPendienteDeEtiquetaModel With {.Envio = 300000, .Agencia = 1, .NombreAgencia = "GLS", .EtiquetaEnNesto = True}}))
        Dim otro As New EnvioAgenciaWrapper With {.Numero = 299000, .Empresa = "1  ", .Agencia = 1, .Estado = -1}
        Dim reenvio As New EnvioAgenciaWrapper With {.Numero = 300000, .Empresa = "1  ", .Agencia = 1, .Estado = -1}
        A.CallTo(Function() servicio.CargarListaPendientes()).ReturnsLazily(Function() New List(Of EnvioAgenciaWrapper) From {otro, reenvio})
        viewModel.LecturaDevuelto = "251300"

        Await viewModel.LeerDevuelto()

        Assert.AreEqual(300000, viewModel.PendienteASeleccionar)
        StringAssert.Contains(viewModel.MensajeLecturaDevuelto, "se imprime desde Nesto")

        viewModel.PestannaNombre = Pestannas.PENDIENTES ' el usuario pasa a Pendientes

        Assert.AreEqual(300000, viewModel.EnvioPendienteSeleccionado?.Numero)
        Assert.IsNull(viewModel.PendienteASeleccionar, "solo una vez")
    End Function

    <TestMethod()>
    Public Async Function YaEstaAqui_QueHacerDelanteYLaEtiquetaDetras() As Task
        Dim devuelto As New EnvioDevueltoModel With {.Numero = 251300, .Decision = EnvioDevueltoModel.REENVIAR, .EnvioNuevo = 300000}
        viewModel.listaDevueltos = New ObservableCollection(Of EnvioDevueltoModel) From {devuelto}
        viewModel.DevueltoSeleccionado = devuelto
        A.CallTo(Function() servicio.MarcarHaVuelto(251300)).Returns(Task.FromResult(New EnvioHaVueltoModel With {
            .Envio = 251300, .QueHacer = "Reenviar", .EnvioNuevo = 300000, .Mensaje = "Ha vuelto.",
            .MotivoSinEtiqueta = "No tiene impresora de etiquetas para CTT."}))

        Await viewModel.YaEstaAquiDevueltoSeleccionado()

        A.CallTo(Sub() dialogService.ShowNotification("Ya está aquí",
            "QUÉ HACER: VOLVER A ENVIAR. Sale en el reenvío 300000." & vbCr & vbCr & "Ha vuelto." & vbCr & vbCr &
            "La etiqueta del reenvío 300000 no ha salido: No tiene impresora de etiquetas para CTT.")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function Lectura_Error_QuitaElQueHacerAnterior() As Task
        A.CallTo(Function() servicio.MarcarHaVueltoPorLectura("1")).Returns(Task.FromResult(New EnvioHaVueltoModel With {.Envio = 1, .QueHacer = "Abonar"}))
        A.CallTo(Function() servicio.MarcarHaVueltoPorLectura("2")).Throws(New Exception("No hay ningún envío con ese código."))
        viewModel.LecturaDevuelto = "1"
        Await viewModel.LeerDevuelto()
        Assert.IsNotNull(viewModel.QueHacerLecturaDevuelto)
        viewModel.LecturaDevuelto = "2"

        Await viewModel.LeerDevuelto()

        Assert.IsNull(viewModel.QueHacerLecturaDevuelto)
    End Function
End Class

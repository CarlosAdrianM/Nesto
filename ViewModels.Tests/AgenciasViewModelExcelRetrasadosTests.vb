Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.IO
Imports System.IO.Compression
Imports System.Xml.Linq
Imports ControlesUsuario.Dialogs
Imports ControlesUsuario.Services
Imports FakeItEasy
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.ViewModels

''' <summary>
''' Sugerencia 1713 (Aida, 17/12/26): botón «Excel» en la pestaña Retrasados, como el de Incidentados (1694) y con su mismo núcleo.
''' Guarda en .xlsx los envíos que se ven, con las mismas columnas y en el mismo orden que la rejilla, respetando su orden y su filtro.
''' </summary>
<TestClass()>
Public Class AgenciasViewModelExcelRetrasadosTests
    Private Shared ReadOnly S As XNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
    Private Const ENVIO_LARGO As String = "0061771001234567890123" ' 22 cifras con ceros delante

    Private dialogService As IServicioDialogos
    Private guardador As IGuardadorFicherosDescarga
    Private guardado As Byte()
    Private viewModel As AgenciasViewModel

    <TestInitialize()>
    Public Sub Initialize()
        dialogService = A.Fake(Of IServicioDialogos)
        guardador = A.Fake(Of IGuardadorFicherosDescarga)
        guardado = Nothing
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)) _
            .Returns("C:\Descargas\Retrasados 2026-12-17.xlsx")
        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).Invokes(Sub(ruta As String, contenido As Byte()) guardado = contenido)
        viewModel = New AgenciasViewModel(A.Fake(Of IAgenciaService), A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.GuardadorExcel = guardador
    End Sub

    Private Shared Function Retrasado(numero As Integer, nombre As String, Optional dias As Integer = 7) As EnvioRetrasadoModel
        Return New EnvioRetrasadoModel With {
            .Numero = numero,
            .Empresa = "1  ",
            .Pedido = 931500,
            .Cliente = "01234     ",
            .Contacto = "0  ",
            .Nombre = nombre,
            .Agencia = 1,
            .NombreAgencia = "GLS       ",
            .CodigoBarras = ENVIO_LARGO & "  ",
            .Fecha = New Date(2026, 12, 10, 18, 45, 0),
            .DiasTranscurridos = dias,
            .DetalleEstado = "REPARTO ",
            .Poblacion = "ALBACETE",
            .CodPostal = "02800",
            .Telefono = "0034600123456",
            .Movil = "600123456",
            .Email = "ana@example.com ",
            .Vendedor = "ASH "
        }
    End Function

    ''' <summary>Las filas del Excel guardado (sin la cabecera), cada una con sus celdas por letra de columna.</summary>
    Private Function FilasGuardadas() As List(Of Dictionary(Of String, XElement))
        Using zip As New ZipArchive(New MemoryStream(guardado), ZipArchiveMode.Read)
            Using flujo = zip.GetEntry("xl/worksheets/sheet1.xml").Open()
                Dim hoja = XDocument.Load(flujo)
                Return hoja.Descendants(S + "row").Skip(1).
                    Select(Function(fila) fila.Elements(S + "c").ToDictionary(Function(c) New String(CStr(c.Attribute("r")).TakeWhile(Function(ch) Char.IsLetter(ch)).ToArray()), Function(c) c)).
                    ToList()
            End Using
        End Using
    End Function

    Private Shared Function Texto(celda As XElement) As String
        Return celda.Element(S + "is").Element(S + "t").Value
    End Function

    Private Shared Function Valor(celda As XElement) As Double
        Return Double.Parse(celda.Element(S + "v").Value, Globalization.CultureInfo.InvariantCulture)
    End Function

    <TestMethod()>
    Public Sub Columnas_LasDeLaRejillaEnSuOrdenYConSuTipo()
        Dim columnas = AgenciasViewModel.ColumnasExcelRetrasados()

        CollectionAssert.AreEqual({"Días", "Último evento", "Agencia", "Salida", "Pedido", "Nº Cliente", "Nombre", "Población", "Teléfono", "Móvil", "Correo", "Vendedor", "Nº Envío"},
                                  columnas.Select(Function(c) c.Cabecera).ToList())
        Assert.AreEqual(TipoColumnaExcel.Numero, columnas.Single(Function(c) c.Cabecera = "Días").Tipo)
        Assert.AreEqual(TipoColumnaExcel.Fecha, columnas.Single(Function(c) c.Cabecera = "Salida").Tipo)
        For Each cabecera In {"Nº Cliente", "Teléfono", "Móvil", "Nº Envío"}
            Assert.AreEqual(TipoColumnaExcel.Texto, columnas.Single(Function(c) c.Cabecera = cabecera).Tipo, cabecera)
        Next
    End Sub

    <TestMethod()>
    Public Sub Fila_ComoLaRejilla_SalidaSinHoraYTextosSinRelleno()
        Dim fila = AgenciasViewModel.FilaExcelRetrasado(Retrasado(1, "PELUQUERÍA ANA   ", 12))

        CollectionAssert.AreEqual(New Object() {12, "REPARTO", "GLS", New Date(2026, 12, 10), 931500, "01234", "PELUQUERÍA ANA", "ALBACETE", "0034600123456", "600123456", "ana@example.com", "ASH", ENVIO_LARGO}, fila)
    End Sub

    <TestMethod()>
    Public Sub Fila_SinFechaNiPedido_CeldasVacias()
        Dim envio = Retrasado(1, "ANA")
        envio.Fecha = Nothing
        envio.Pedido = Nothing

        Dim fila = AgenciasViewModel.FilaExcelRetrasado(envio)

        Assert.IsNull(fila(3))
        Assert.IsNull(fila(4))
    End Sub

    <TestMethod()>
    Public Sub NombreDelFichero()
        Assert.AreEqual("Retrasados 2026-12-17.xlsx", AgenciasViewModel.NombreExcel("Retrasados", New Date(2026, 12, 17)))
        Assert.AreEqual("Incidentados 2026-12-17.xlsx", AgenciasViewModel.NombreExcelIncidentados(New Date(2026, 12, 17)), "el de Incidentados no cambia")
    End Sub

    <TestMethod()>
    Public Sub SinEnvios_BotonDesactivado()
        Assert.IsFalse(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing))
        Dim lista As New ObservableCollection(Of EnvioRetrasadoModel)
        viewModel.listaRetrasados = lista
        Assert.IsFalse(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing))

        Dim cambios As Integer = 0
        AddHandler viewModel.ExportarRetrasadosExcelCommand.CanExecuteChanged, Sub() cambios += 1
        lista.Add(Retrasado(1, "A"))
        Assert.IsTrue(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing))
        lista.Clear()
        Assert.IsFalse(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing))
        Assert.IsTrue(cambios >= 2, "el botón se entera al añadir y al quitar envíos")

        viewModel.listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel) From {Retrasado(2, "B")}
        Assert.IsTrue(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing), "al recargar la lista con envíos")
        viewModel.listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel)
        Assert.IsFalse(viewModel.ExportarRetrasadosExcelCommand.CanExecute(Nothing))

        Assert.IsNull(viewModel.ExportarRetrasadosExcel(Date.Today))
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub Guardar_ConElNombreDelDia_YLosDatosComoTextoNumeroYFecha()
        viewModel.listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel) From {Retrasado(1, "ANA", 9)}

        Dim ruta = viewModel.ExportarRetrasadosExcel(New Date(2026, 12, 17))

        Assert.AreEqual("C:\Descargas\Retrasados 2026-12-17.xlsx", ruta)
        A.CallTo(Function() guardador.ElegirDondeGuardar("Guardar los retrasados en Excel", "Retrasados 2026-12-17.xlsx", A(Of String).That.EndsWith("Downloads"), AgenciasViewModel.FILTRO_EXCEL, ".xlsx")).MustHaveHappenedOnceExactly()
        Dim fila = FilasGuardadas().Single()
        Assert.AreEqual(9.0, Valor(fila("A")), "días como número")
        Assert.AreEqual(New Date(2026, 12, 10), Date.FromOADate(Valor(fila("D"))), "salida como fecha")
        Assert.AreEqual(931500.0, Valor(fila("E")), "pedido como número")
        Assert.AreEqual("01234", Texto(fila("F")), "nº de cliente como texto")
        Assert.AreEqual("0034600123456", Texto(fila("I")), "teléfono como texto")
        Assert.AreEqual("600123456", Texto(fila("J")), "móvil como texto")
        Assert.AreEqual(ENVIO_LARGO, Texto(fila("M")), "nº de envío de 22 cifras como texto, con sus ceros delante")
        A.CallTo(Sub() dialogService.ShowNotification("Excel", A(Of String).That.Contains("1 envío guardado"))).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub Guardar_RespetaElOrdenYElFiltroDeLaRejilla()
        Dim lista As New ObservableCollection(Of EnvioRetrasadoModel) From {Retrasado(1, "BEATRIZ", 5), Retrasado(2, "ANA", 20), Retrasado(3, "CARMEN", 8), Retrasado(4, "DOLORES", 11)}
        viewModel.listaRetrasados = lista
        Dim vista = System.Windows.Data.CollectionViewSource.GetDefaultView(lista)
        vista.SortDescriptions.Add(New SortDescription("DiasTranscurridos", ListSortDirection.Descending))
        vista.Filter = Function(o) DirectCast(o, EnvioRetrasadoModel).Nombre <> "CARMEN"

        viewModel.ExportarRetrasadosExcel(Date.Today)

        CollectionAssert.AreEqual({"ANA", "DOLORES", "BEATRIZ"}, FilasGuardadas().Select(Function(f) Texto(f("G"))).ToList())
        A.CallTo(Sub() dialogService.ShowNotification("Excel", A(Of String).That.Contains("3 envíos guardados"))).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub Cancelar_NoGuardaNada()
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Returns(Nothing)
        viewModel.listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel) From {Retrasado(1, "ANA")}

        Assert.IsNull(viewModel.ExportarRetrasadosExcel(Date.Today))

        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() dialogService.ShowNotification(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub SiNoSePuedeGuardar_SeDice()
        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).Throws(New IOException("El fichero está abierto en Excel"))
        viewModel.listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel) From {Retrasado(1, "ANA")}

        Assert.IsNull(viewModel.ExportarRetrasadosExcel(Date.Today))

        A.CallTo(Sub() dialogService.ShowError("No se ha podido guardar el Excel de los retrasados: El fichero está abierto en Excel")).MustHaveHappenedOnceExactly()
    End Sub
End Class

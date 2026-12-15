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
''' Sugerencia 1694 (Aida, 15/12/26): botón «Excel» en la pestaña Incidentados. Guarda en .xlsx los envíos que se ven, con las mismas
''' columnas y en el mismo orden que la rejilla, respetando el orden y el filtro de la lista; el fichero se hace en Nesto.
''' </summary>
<TestClass()>
Public Class AgenciasViewModelExcelIncidentadosTests
    Private Shared ReadOnly S As XNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"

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
            .Returns("C:\Descargas\Incidentados 2026-12-15.xlsx")
        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).Invokes(Sub(ruta As String, contenido As Byte()) guardado = contenido)
        viewModel = New AgenciasViewModel(A.Fake(Of IAgenciaService), A.Fake(Of IConfiguracion), dialogService, A.Fake(Of IPedidoVentaService), A.Fake(Of IServicioAutenticacion))
        viewModel.GuardadorExcel = guardador
    End Sub

    Private Shared Function Envio(numero As Integer, nombre As String, Optional cp As String = "02800") As EnviosAgencia
        Return New EnviosAgencia With {
            .Numero = numero,
            .AgenciasTransporte = New AgenciasTransporte With {.Nombre = "GLS       "},
            .Fecha = New Date(2026, 12, 14, 10, 30, 0),
            .DetalleEstado = "AUSENTE",
            .Cliente = "15191     ",
            .Contacto = "0  ",
            .Pedido = 931500,
            .Nombre = nombre,
            .Direccion = "CALLE MAYOR 1",
            .Poblacion = "ALBACETE",
            .CodPostal = cp,
            .Telefono = "0034600123456",
            .CodigoBarras = "61771001234567890123"
        }
    End Function

    ''' <summary>Las filas del Excel guardado (sin la cabecera), cada una con el texto o el valor de sus celdas por columna.</summary>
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

    <TestMethod()>
    Public Sub Columnas_LasDeLaRejillaEnSuOrden()
        CollectionAssert.AreEqual({"Agencia", "Fecha", "Incidencia", "Nº Cliente", "Contacto", "Pedido", "Nombre", "Dirección", "Población", "C.P.", "Teléfono", "Nº Envío"},
                                  AgenciasViewModel.ColumnasExcelIncidentados(False).Select(Function(c) c.Cabecera).ToList())
        CollectionAssert.AreEqual({"Agencia", "Fecha", "Incidencia", "Al llegar", "Nº Cliente", "Contacto", "Pedido", "Nombre", "Dirección", "Población", "C.P.", "Teléfono", "Nº Envío"},
                                  AgenciasViewModel.ColumnasExcelIncidentados(True).Select(Function(c) c.Cabecera).ToList())
        Dim columnas = AgenciasViewModel.ColumnasExcelIncidentados(True)
        Assert.AreEqual(TipoColumnaExcel.Fecha, columnas.Single(Function(c) c.Cabecera = "Fecha").Tipo)
        For Each cabecera In {"Nº Cliente", "C.P.", "Teléfono", "Nº Envío"}
            Assert.AreEqual(TipoColumnaExcel.Texto, columnas.Single(Function(c) c.Cabecera = cabecera).Tipo, cabecera)
        Next
    End Sub

    <TestMethod()>
    Public Sub Fila_ComoLaRejilla_FechaSinHoraYTextosSinRelleno()
        Dim incidentado = Envio(252192, "PELUQUERÍA ANA   ")
        incidentado.TextoAlLlegar = "Abonar "

        Dim fila = AgenciasViewModel.FilaExcelIncidentado(incidentado, True)

        CollectionAssert.AreEqual(New Object() {"GLS", New Date(2026, 12, 14), "AUSENTE", "Abonar", "15191", "0", 931500, "PELUQUERÍA ANA", "CALLE MAYOR 1", "ALBACETE", "02800", "0034600123456", "61771001234567890123"}, fila)
        Assert.AreEqual(12, AgenciasViewModel.FilaExcelIncidentado(incidentado, False).Length)
    End Sub

    <TestMethod()>
    Public Sub NombreDelFichero()
        Assert.AreEqual("Incidentados 2026-12-15.xlsx", AgenciasViewModel.NombreExcelIncidentados(New Date(2026, 12, 15)))
    End Sub

    <TestMethod()>
    Public Sub SinEnvios_BotonDesactivado()
        Assert.IsFalse(viewModel.ExportarIncidentadosExcelCommand.CanExecute(Nothing))
        Dim lista As New ObservableCollection(Of EnviosAgencia)
        viewModel.listaIncidentados = lista
        Assert.IsFalse(viewModel.ExportarIncidentadosExcelCommand.CanExecute(Nothing))

        Dim cambios As Integer = 0
        AddHandler viewModel.ExportarIncidentadosExcelCommand.CanExecuteChanged, Sub() cambios += 1
        lista.Add(Envio(1, "A"))
        Assert.IsTrue(viewModel.ExportarIncidentadosExcelCommand.CanExecute(Nothing))
        lista.Clear()
        Assert.IsFalse(viewModel.ExportarIncidentadosExcelCommand.CanExecute(Nothing))
        Assert.IsTrue(cambios >= 2, "el botón se entera al añadir y al quitar envíos")
        Assert.IsNull(viewModel.ExportarIncidentadosExcel(Date.Today))
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub Guardar_ConElNombreDelDia_YLosDatosComoTextoYFecha()
        viewModel.listaIncidentados = New ObservableCollection(Of EnviosAgencia) From {Envio(1, "ANA")}

        Dim ruta = viewModel.ExportarIncidentadosExcel(New Date(2026, 12, 15))

        Assert.AreEqual("C:\Descargas\Incidentados 2026-12-15.xlsx", ruta)
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, "Incidentados 2026-12-15.xlsx", A(Of String).That.EndsWith("Downloads"), AgenciasViewModel.FILTRO_EXCEL, ".xlsx")).MustHaveHappenedOnceExactly()
        Dim fila = FilasGuardadas().Single()
        Assert.AreEqual("02800", Texto(fila("J")), "C.P. como texto")
        Assert.AreEqual("0034600123456", Texto(fila("K")), "teléfono como texto")
        Assert.AreEqual("61771001234567890123", Texto(fila("L")), "nº de envío como texto")
        Assert.AreEqual("15191", Texto(fila("D")), "cliente como texto")
        Assert.AreEqual(New Date(2026, 12, 14), Date.FromOADate(Double.Parse(fila("B").Element(S + "v").Value, Globalization.CultureInfo.InvariantCulture)))
        A.CallTo(Sub() dialogService.ShowNotification("Excel", A(Of String).That.Contains("1 envío guardado"))).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub Guardar_RespetaElOrdenYElFiltroDeLaLista()
        Dim lista As New ObservableCollection(Of EnviosAgencia) From {Envio(1, "BEATRIZ"), Envio(2, "ANA"), Envio(3, "CARMEN"), Envio(4, "DOLORES")}
        viewModel.listaIncidentados = lista
        Dim vista = System.Windows.Data.CollectionViewSource.GetDefaultView(lista)
        vista.SortDescriptions.Add(New SortDescription("Nombre", ListSortDirection.Descending))
        vista.Filter = Function(o) DirectCast(o, EnviosAgencia).Nombre <> "CARMEN"

        viewModel.ExportarIncidentadosExcel(Date.Today)

        CollectionAssert.AreEqual({"DOLORES", "BEATRIZ", "ANA"}, FilasGuardadas().Select(Function(f) Texto(f("G"))).ToList())
        A.CallTo(Sub() dialogService.ShowNotification("Excel", A(Of String).That.Contains("3 envíos guardados"))).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub Cancelar_NoGuardaNada()
        A.CallTo(Function() guardador.ElegirDondeGuardar(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Returns(Nothing)
        viewModel.listaIncidentados = New ObservableCollection(Of EnviosAgencia) From {Envio(1, "ANA")}

        Assert.IsNull(viewModel.ExportarIncidentadosExcel(Date.Today))

        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).MustNotHaveHappened()
        A.CallTo(Sub() dialogService.ShowNotification(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub SiNoSePuedeGuardar_SeDice()
        A.CallTo(Sub() guardador.Guardar(A(Of String).Ignored, A(Of Byte()).Ignored)).Throws(New IOException("El fichero está abierto en Excel"))
        viewModel.listaIncidentados = New ObservableCollection(Of EnviosAgencia) From {Envio(1, "ANA")}

        Assert.IsNull(viewModel.ExportarIncidentadosExcel(Date.Today))

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("El fichero está abierto en Excel"))).MustHaveHappenedOnceExactly()
    End Sub
End Class

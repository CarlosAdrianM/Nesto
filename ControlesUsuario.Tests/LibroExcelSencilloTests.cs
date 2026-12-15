using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.IO.Packaging;
using System.Linq;
using System.Xml.Linq;
using ControlesUsuario.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Sugerencia 1694 (Aida): el .xlsx que genera Nesto sin paquetes nuevos. Se comprueba que es un paquete Office Open XML válido
    /// (lo abre System.IO.Packaging, cada parte es XML bien formado y con su tipo de contenido) y que cada celda va como debe: el texto
    /// como texto (sin perder ceros ni en notación científica) y las fechas como fechas.
    /// </summary>
    [TestClass]
    public class LibroExcelSencilloTests
    {
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        private static readonly ColumnaExcel[] Columnas =
        {
            new ColumnaExcel("Fecha", TipoColumnaExcel.Fecha),
            new ColumnaExcel("Pedido", TipoColumnaExcel.Numero),
            new ColumnaExcel("C.P."),
            new ColumnaExcel("Teléfono"),
            new ColumnaExcel("Nº Envío"),
            new ColumnaExcel("Nombre")
        };

        private static byte[] Libro(params object[][] filas) => LibroExcelSencillo.Generar("Incidentados", Columnas, filas);

        private static Dictionary<string, XDocument> Partes(byte[] libro)
        {
            using (var zip = new ZipArchive(new MemoryStream(libro), ZipArchiveMode.Read))
            {
                return zip.Entries.ToDictionary(e => e.FullName, e =>
                {
                    using (Stream flujo = e.Open())
                    {
                        return XDocument.Load(flujo);
                    }
                });
            }
        }

        private static XElement Celda(byte[] libro, string referencia)
            => Partes(libro)["xl/worksheets/sheet1.xml"].Descendants(S + "c").SingleOrDefault(c => (string)c.Attribute("r") == referencia);

        private static string TextoCelda(XElement celda) => celda.Element(S + "is").Element(S + "t").Value;

        [TestMethod]
        public void EsUnPaqueteOpenXmlValido_ConSusPartesYTipos()
        {
            byte[] libro = Libro(new object[] { new DateTime(2026, 12, 15), 931500, "02800", "600123456", "1234567890123456789", "Peluquería «Ana» & Co" });

            using (Package paquete = Package.Open(new MemoryStream(libro), FileMode.Open, FileAccess.Read))
            {
                PackageRelationship principal = paquete.GetRelationshipsByType("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument").Single();
                Uri uriLibro = PackUriHelper.ResolvePartUri(new Uri("/", UriKind.Relative), principal.TargetUri);
                PackagePart parteLibro = paquete.GetPart(uriLibro);
                Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", parteLibro.ContentType);
                var destinos = parteLibro.GetRelationships().Select(r => PackUriHelper.ResolvePartUri(uriLibro, r.TargetUri)).ToList();
                Assert.AreEqual(2, destinos.Count);
                Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml", paquete.GetPart(destinos.Single(d => d.OriginalString.Contains("sheet1"))).ContentType);
                Assert.AreEqual("application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml", paquete.GetPart(destinos.Single(d => d.OriginalString.Contains("styles"))).ContentType);
            }
            var partes = Partes(libro);
            CollectionAssert.AreEquivalent(new[] { "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/worksheets/sheet1.xml" }, partes.Keys.ToList());
            Assert.AreEqual("Incidentados", (string)partes["xl/workbook.xml"].Descendants(S + "sheet").Single().Attribute("name"));
            Assert.AreEqual("A1:F2", (string)partes["xl/worksheets/sheet1.xml"].Descendants(S + "autoFilter").Single().Attribute("ref"));
            Assert.AreEqual("'Incidentados'!$A$1:$F$2", partes["xl/workbook.xml"].Descendants(S + "definedName").Single().Value);
            // Los estilos que usan las celdas existen
            int estilos = partes["xl/styles.xml"].Descendants(S + "cellXfs").Single().Elements(S + "xf").Count();
            Assert.IsTrue(partes["xl/worksheets/sheet1.xml"].Descendants(S + "c").All(c => c.Attribute("s") == null || (int)c.Attribute("s") < estilos));
        }

        [TestMethod]
        public void LaCabecera_EnNegritaYEnSuOrden()
        {
            var hoja = Partes(Libro())["xl/worksheets/sheet1.xml"];

            var cabecera = hoja.Descendants(S + "row").First().Elements(S + "c").ToList();
            CollectionAssert.AreEqual(Columnas.Select(c => c.Cabecera).ToList(), cabecera.Select(TextoCelda).ToList());
            Assert.IsTrue(cabecera.All(c => (string)c.Attribute("s") == "1"));
            Assert.AreEqual(1, hoja.Descendants(S + "row").Count(), "sin filas, solo la cabecera");
        }

        [TestMethod]
        public void ElTexto_ComoTexto_SinPerderCerosNiNotacionCientifica()
        {
            byte[] libro = Libro(new object[] { null, null, "02800", "0034600123456", "1234567890123456789", "  con espacios " });

            foreach (var (referencia, esperado) in new[] { ("C2", "02800"), ("D2", "0034600123456"), ("E2", "1234567890123456789"), ("F2", "  con espacios ") })
            {
                XElement celda = Celda(libro, referencia);
                Assert.AreEqual("inlineStr", (string)celda.Attribute("t"), referencia);
                Assert.AreEqual("2", (string)celda.Attribute("s"), referencia + ": formato de texto «@»");
                Assert.AreEqual(esperado, TextoCelda(celda), referencia);
            }
            Assert.IsNull(Celda(libro, "A2"), "lo que no hay, celda vacía");
        }

        [TestMethod]
        public void LasFechas_ComoFechas_YLosNumerosComoNumeros()
        {
            byte[] libro = Libro(new object[] { new DateTime(2026, 12, 15), 931500, null, null, null, null });

            XElement fecha = Celda(libro, "A2");
            Assert.IsNull(fecha.Attribute("t"));
            Assert.AreEqual("3", (string)fecha.Attribute("s"));
            Assert.AreEqual(new DateTime(2026, 12, 15), DateTime.FromOADate(double.Parse(fecha.Element(S + "v").Value, CultureInfo.InvariantCulture)));
            var formato = Partes(libro)["xl/styles.xml"].Descendants(S + "numFmt").Single();
            Assert.AreEqual("dd/mm/yyyy", (string)formato.Attribute("formatCode"));

            XElement pedido = Celda(libro, "B2");
            Assert.IsNull(pedido.Attribute("t"));
            Assert.AreEqual("931500", pedido.Element(S + "v").Value);
        }

        [TestMethod]
        public void CaracteresQueXmlNoAdmite_SeQuitanYElRestoSeEscapa()
        {
            byte[] libro = Libro(new object[] { null, null, null, null, null, "Ana\u0001 <López> & «Hijos» 😀" });

            Assert.AreEqual("Ana <López> & «Hijos» 😀", TextoCelda(Celda(libro, "F2")));
        }

        [TestMethod]
        public void NombreDeHoja_YLetrasDeColumna()
        {
            Assert.AreEqual("Hoja1", LibroExcelSencillo.NombreHojaValido("  "));
            Assert.AreEqual("ab", LibroExcelSencillo.NombreHojaValido("a/b?"));
            Assert.AreEqual(31, LibroExcelSencillo.NombreHojaValido(new string('x', 40)).Length);
            Assert.AreEqual("A", LibroExcelSencillo.LetraColumna(0));
            Assert.AreEqual("M", LibroExcelSencillo.LetraColumna(12));
            Assert.AreEqual("Z", LibroExcelSencillo.LetraColumna(25));
            Assert.AreEqual("AA", LibroExcelSencillo.LetraColumna(26));
        }

        [TestMethod]
        public void SinColumnas_NoSeGenera()
        {
            Assert.ThrowsException<ArgumentException>(() => LibroExcelSencillo.Generar("x", Array.Empty<ColumnaExcel>(), null));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace ControlesUsuario.Services
{
    /// <summary>Cómo se escribe una columna en el Excel.</summary>
    public enum TipoColumnaExcel
    {
        /// <summary>Texto tal cual (con formato «@»): no pierde ceros a la izquierda ni sale en notación científica.</summary>
        Texto,
        /// <summary>Fecha de verdad (número de serie de Excel), que se ve como dd/mm/aaaa y se puede ordenar y filtrar.</summary>
        Fecha,
        /// <summary>Número.</summary>
        Numero
    }

    /// <summary>Una columna del Excel: su cabecera y su tipo.</summary>
    public sealed class ColumnaExcel
    {
        public ColumnaExcel(string cabecera, TipoColumnaExcel tipo = TipoColumnaExcel.Texto)
        {
            Cabecera = cabecera ?? string.Empty;
            Tipo = tipo;
        }

        public string Cabecera { get; }
        public TipoColumnaExcel Tipo { get; }
    }

    /// <summary>
    /// Sugerencia 1694 (Aida): un .xlsx de una sola hoja generado en Nesto, sin paquetes nuevos: el formato Office Open XML a mano
    /// (un zip con cinco XML) con System.IO.Compression. Primera fila con las cabeceras en negrita y el autofiltro puesto; el texto va
    /// como cadena en línea con formato de texto y las fechas como fechas. Para listados que ya están en pantalla; lo que viene de la API
    /// sigue viniendo hecho de la API.
    /// </summary>
    public static class LibroExcelSencillo
    {
        private const string NS_HOJA = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string NS_REL_DOC = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string NS_REL_PAQ = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string NS_TIPOS = "http://schemas.openxmlformats.org/package/2006/content-types";

        // Índices de los estilos de celda de styles.xml
        private const int ESTILO_CABECERA = 1;
        private const int ESTILO_TEXTO = 2;
        private const int ESTILO_FECHA = 3;

        private const int MAXIMO_CARACTERES_HOJA = 31;
        private const double ANCHO_MINIMO = 8;
        private const double ANCHO_MAXIMO = 60;

        /// <summary>
        /// El fichero .xlsx. Cada fila trae un valor por columna (null = celda vacía): para Fecha, DateTime o DateTime?; para Numero,
        /// cualquier número; para Texto, lo que sea (se escribe su ToString()).
        /// </summary>
        public static byte[] Generar(string nombreHoja, IReadOnlyList<ColumnaExcel> columnas, IEnumerable<IReadOnlyList<object>> filas)
        {
            if (columnas == null || columnas.Count == 0)
            {
                throw new ArgumentException("Hace falta al menos una columna.", nameof(columnas));
            }
            List<IReadOnlyList<object>> lista = (filas ?? Enumerable.Empty<IReadOnlyList<object>>()).ToList();

            using (var memoria = new MemoryStream())
            {
                using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
                {
                    Escribir(zip, "[Content_Types].xml", EscribirTiposContenido);
                    Escribir(zip, "_rels/.rels", EscribirRelacionesPaquete);
                    Escribir(zip, "xl/workbook.xml", x => EscribirLibro(x, NombreHojaValido(nombreHoja), RangoAbsoluto(columnas.Count, lista.Count)));
                    Escribir(zip, "xl/_rels/workbook.xml.rels", EscribirRelacionesLibro);
                    Escribir(zip, "xl/styles.xml", EscribirEstilos);
                    Escribir(zip, "xl/worksheets/sheet1.xml", x => EscribirHoja(x, columnas, lista));
                }
                return memoria.ToArray();
            }
        }

        /// <summary>El nombre de la hoja como lo admite Excel: sin : \ / ? * [ ] y de 31 caracteres como mucho.</summary>
        internal static string NombreHojaValido(string nombre)
        {
            string limpio = new string((nombre ?? string.Empty).Where(c => ":\\/?*[]".IndexOf(c) < 0).ToArray()).Trim();
            if (limpio.Length == 0)
            {
                limpio = "Hoja1";
            }
            return limpio.Length > MAXIMO_CARACTERES_HOJA ? limpio.Substring(0, MAXIMO_CARACTERES_HOJA) : limpio;
        }

        /// <summary>«A», «B», …, «Z», «AA»…: la letra de la columna (0 = A).</summary>
        internal static string LetraColumna(int indice)
        {
            var letras = new StringBuilder();
            int n = indice + 1;
            while (n > 0)
            {
                int resto = (n - 1) % 26;
                letras.Insert(0, (char)('A' + resto));
                n = (n - 1) / 26;
            }
            return letras.ToString();
        }

        /// <summary>Quita los caracteres que XML no admite (los de control salvo tabulador y saltos de línea).</summary>
        internal static string TextoXmlValido(string texto)
        {
            if (string.IsNullOrEmpty(texto))
            {
                return string.Empty;
            }
            var limpio = new StringBuilder(texto.Length);
            for (int i = 0; i < texto.Length; i++)
            {
                char c = texto[i];
                if (char.IsHighSurrogate(c) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
                {
                    limpio.Append(c).Append(texto[i + 1]);
                    i++;
                }
                else if (XmlConvert.IsXmlChar(c))
                {
                    limpio.Append(c);
                }
            }
            return limpio.ToString();
        }

        private static void Escribir(ZipArchive zip, string ruta, Action<XmlWriter> escribir)
        {
            ZipArchiveEntry entrada = zip.CreateEntry(ruta, CompressionLevel.Optimal);
            using (Stream flujo = entrada.Open())
            using (XmlWriter xml = XmlWriter.Create(flujo, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
            {
                xml.WriteStartDocument(true);
                escribir(xml);
                xml.WriteEndDocument();
            }
        }

        private static void EscribirTiposContenido(XmlWriter x)
        {
            x.WriteStartElement("Types", NS_TIPOS);
            Predeterminado(x, "rels", "application/vnd.openxmlformats-package.relationships+xml");
            Predeterminado(x, "xml", "application/xml");
            Sustituto(x, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
            Sustituto(x, "/xl/worksheets/sheet1.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
            Sustituto(x, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
            x.WriteEndElement();
        }

        private static void Predeterminado(XmlWriter x, string extension, string tipo)
        {
            x.WriteStartElement("Default", NS_TIPOS);
            x.WriteAttributeString("Extension", extension);
            x.WriteAttributeString("ContentType", tipo);
            x.WriteEndElement();
        }

        private static void Sustituto(XmlWriter x, string parte, string tipo)
        {
            x.WriteStartElement("Override", NS_TIPOS);
            x.WriteAttributeString("PartName", parte);
            x.WriteAttributeString("ContentType", tipo);
            x.WriteEndElement();
        }

        private static void EscribirRelacionesPaquete(XmlWriter x)
        {
            x.WriteStartElement("Relationships", NS_REL_PAQ);
            Relacion(x, "rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml");
            x.WriteEndElement();
        }

        private static void EscribirRelacionesLibro(XmlWriter x)
        {
            x.WriteStartElement("Relationships", NS_REL_PAQ);
            Relacion(x, "rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", "worksheets/sheet1.xml");
            Relacion(x, "rId2", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml");
            x.WriteEndElement();
        }

        private static void Relacion(XmlWriter x, string id, string tipo, string destino)
        {
            x.WriteStartElement("Relationship", NS_REL_PAQ);
            x.WriteAttributeString("Id", id);
            x.WriteAttributeString("Type", tipo);
            x.WriteAttributeString("Target", destino);
            x.WriteEndElement();
        }

        private static void EscribirLibro(XmlWriter x, string nombreHoja, string rangoFiltro)
        {
            x.WriteStartElement("workbook", NS_HOJA);
            x.WriteAttributeString("xmlns", "r", null, NS_REL_DOC);
            x.WriteStartElement("sheets", NS_HOJA);
            x.WriteStartElement("sheet", NS_HOJA);
            x.WriteAttributeString("name", nombreHoja);
            x.WriteAttributeString("sheetId", "1");
            x.WriteAttributeString("id", NS_REL_DOC, "rId1");
            x.WriteEndElement();
            x.WriteEndElement();
            // El rango del autofiltro de la primera fila, como lo guarda Excel
            x.WriteStartElement("definedNames", NS_HOJA);
            x.WriteStartElement("definedName", NS_HOJA);
            x.WriteAttributeString("name", "_xlnm._FilterDatabase");
            x.WriteAttributeString("localSheetId", "0");
            x.WriteAttributeString("hidden", "1");
            x.WriteString($"'{nombreHoja.Replace("'", "''")}'!{rangoFiltro}");
            x.WriteEndElement();
            x.WriteEndElement();
            x.WriteEndElement();
        }

        /// <summary>«$A$1:$M$8»: la cabecera y todas las filas.</summary>
        internal static string RangoAbsoluto(int columnas, int filas)
            => $"$A$1:${LetraColumna(columnas - 1)}${filas + 1}";

        private static void EscribirEstilos(XmlWriter x)
        {
            x.WriteStartElement("styleSheet", NS_HOJA);

            x.WriteStartElement("numFmts", NS_HOJA);
            x.WriteAttributeString("count", "1");
            x.WriteStartElement("numFmt", NS_HOJA);
            x.WriteAttributeString("numFmtId", "164");
            x.WriteAttributeString("formatCode", "dd/mm/yyyy");
            x.WriteEndElement();
            x.WriteEndElement();

            x.WriteStartElement("fonts", NS_HOJA);
            x.WriteAttributeString("count", "2");
            Fuente(x, negrita: false);
            Fuente(x, negrita: true);
            x.WriteEndElement();

            x.WriteStartElement("fills", NS_HOJA);
            x.WriteAttributeString("count", "2");
            Relleno(x, "none");
            Relleno(x, "gray125");
            x.WriteEndElement();

            x.WriteStartElement("borders", NS_HOJA);
            x.WriteAttributeString("count", "1");
            x.WriteStartElement("border", NS_HOJA);
            foreach (string lado in new[] { "left", "right", "top", "bottom", "diagonal" })
            {
                x.WriteElementString(lado, NS_HOJA, string.Empty);
            }
            x.WriteEndElement();
            x.WriteEndElement();

            x.WriteStartElement("cellStyleXfs", NS_HOJA);
            x.WriteAttributeString("count", "1");
            FormatoCelda(x, 0, 0, aplicar: false, esEstilo: true);
            x.WriteEndElement();

            x.WriteStartElement("cellXfs", NS_HOJA);
            x.WriteAttributeString("count", "4");
            FormatoCelda(x, 0, 0, aplicar: false);     // 0: normal
            FormatoCelda(x, 0, 1, aplicar: true);      // 1: cabecera (negrita)
            FormatoCelda(x, 49, 0, aplicar: true);     // 2: texto («@»)
            FormatoCelda(x, 164, 0, aplicar: true);    // 3: fecha dd/mm/aaaa
            x.WriteEndElement();

            x.WriteStartElement("cellStyles", NS_HOJA);
            x.WriteAttributeString("count", "1");
            x.WriteStartElement("cellStyle", NS_HOJA);
            x.WriteAttributeString("name", "Normal");
            x.WriteAttributeString("xfId", "0");
            x.WriteAttributeString("builtinId", "0");
            x.WriteEndElement();
            x.WriteEndElement();

            x.WriteEndElement();
        }

        private static void Fuente(XmlWriter x, bool negrita)
        {
            x.WriteStartElement("font", NS_HOJA);
            if (negrita)
            {
                x.WriteElementString("b", NS_HOJA, string.Empty);
            }
            x.WriteStartElement("sz", NS_HOJA);
            x.WriteAttributeString("val", "11");
            x.WriteEndElement();
            x.WriteStartElement("name", NS_HOJA);
            x.WriteAttributeString("val", "Calibri");
            x.WriteEndElement();
            x.WriteStartElement("family", NS_HOJA);
            x.WriteAttributeString("val", "2");
            x.WriteEndElement();
            x.WriteEndElement();
        }

        private static void Relleno(XmlWriter x, string patron)
        {
            x.WriteStartElement("fill", NS_HOJA);
            x.WriteStartElement("patternFill", NS_HOJA);
            x.WriteAttributeString("patternType", patron);
            x.WriteEndElement();
            x.WriteEndElement();
        }

        private static void FormatoCelda(XmlWriter x, int formatoNumero, int fuente, bool aplicar, bool esEstilo = false)
        {
            x.WriteStartElement("xf", NS_HOJA);
            x.WriteAttributeString("numFmtId", formatoNumero.ToString(CultureInfo.InvariantCulture));
            x.WriteAttributeString("fontId", fuente.ToString(CultureInfo.InvariantCulture));
            x.WriteAttributeString("fillId", "0");
            x.WriteAttributeString("borderId", "0");
            if (!esEstilo)
            {
                x.WriteAttributeString("xfId", "0");
            }
            if (aplicar)
            {
                if (formatoNumero != 0)
                {
                    x.WriteAttributeString("applyNumberFormat", "1");
                }
                if (fuente != 0)
                {
                    x.WriteAttributeString("applyFont", "1");
                }
            }
            x.WriteEndElement();
        }

        private static void EscribirHoja(XmlWriter x, IReadOnlyList<ColumnaExcel> columnas, List<IReadOnlyList<object>> filas)
        {
            string ultimaColumna = LetraColumna(columnas.Count - 1);
            int ultimaFila = filas.Count + 1;

            x.WriteStartElement("worksheet", NS_HOJA);

            x.WriteStartElement("dimension", NS_HOJA);
            x.WriteAttributeString("ref", $"A1:{ultimaColumna}{ultimaFila}");
            x.WriteEndElement();

            // La cabecera se queda fija al bajar
            x.WriteStartElement("sheetViews", NS_HOJA);
            x.WriteStartElement("sheetView", NS_HOJA);
            x.WriteAttributeString("workbookViewId", "0");
            x.WriteStartElement("pane", NS_HOJA);
            x.WriteAttributeString("ySplit", "1");
            x.WriteAttributeString("topLeftCell", "A2");
            x.WriteAttributeString("activePane", "bottomLeft");
            x.WriteAttributeString("state", "frozen");
            x.WriteEndElement();
            x.WriteEndElement();
            x.WriteEndElement();

            x.WriteStartElement("cols", NS_HOJA);
            for (int c = 0; c < columnas.Count; c++)
            {
                x.WriteStartElement("col", NS_HOJA);
                string numero = (c + 1).ToString(CultureInfo.InvariantCulture);
                x.WriteAttributeString("min", numero);
                x.WriteAttributeString("max", numero);
                x.WriteAttributeString("width", Ancho(columnas[c], filas, c).ToString("0.##", CultureInfo.InvariantCulture));
                x.WriteAttributeString("customWidth", "1");
                x.WriteEndElement();
            }
            x.WriteEndElement();

            x.WriteStartElement("sheetData", NS_HOJA);
            x.WriteStartElement("row", NS_HOJA);
            x.WriteAttributeString("r", "1");
            for (int c = 0; c < columnas.Count; c++)
            {
                CeldaTexto(x, $"{LetraColumna(c)}1", columnas[c].Cabecera, ESTILO_CABECERA);
            }
            x.WriteEndElement();

            for (int f = 0; f < filas.Count; f++)
            {
                string numeroFila = (f + 2).ToString(CultureInfo.InvariantCulture);
                IReadOnlyList<object> fila = filas[f] ?? Array.Empty<object>();
                x.WriteStartElement("row", NS_HOJA);
                x.WriteAttributeString("r", numeroFila);
                for (int c = 0; c < columnas.Count; c++)
                {
                    object valor = c < fila.Count ? fila[c] : null;
                    EscribirCelda(x, LetraColumna(c) + numeroFila, columnas[c].Tipo, valor);
                }
                x.WriteEndElement();
            }
            x.WriteEndElement();

            x.WriteStartElement("autoFilter", NS_HOJA);
            x.WriteAttributeString("ref", $"A1:{ultimaColumna}{ultimaFila}");
            x.WriteEndElement();

            x.WriteEndElement();
        }

        private static void EscribirCelda(XmlWriter x, string referencia, TipoColumnaExcel tipo, object valor)
        {
            if (valor == null || valor is DBNull)
            {
                return;
            }
            switch (tipo)
            {
                case TipoColumnaExcel.Fecha when valor is DateTime fecha:
                    CeldaNumero(x, referencia, fecha.ToOADate(), ESTILO_FECHA);
                    return;
                case TipoColumnaExcel.Fecha when valor is DateTimeOffset fechaOffset:
                    CeldaNumero(x, referencia, fechaOffset.DateTime.ToOADate(), ESTILO_FECHA);
                    return;
                case TipoColumnaExcel.Numero when EsNumero(valor):
                    CeldaNumero(x, referencia, Convert.ToDouble(valor, CultureInfo.InvariantCulture), 0);
                    return;
                default:
                    string texto = Convert.ToString(valor, CultureInfo.CurrentCulture);
                    if (!string.IsNullOrEmpty(texto))
                    {
                        CeldaTexto(x, referencia, texto, ESTILO_TEXTO);
                    }
                    return;
            }
        }

        private static bool EsNumero(object valor)
            => valor is byte || valor is sbyte || valor is short || valor is ushort || valor is int || valor is uint ||
               valor is long || valor is ulong || valor is float || valor is double || valor is decimal;

        private static void CeldaNumero(XmlWriter x, string referencia, double numero, int estilo)
        {
            x.WriteStartElement("c", NS_HOJA);
            x.WriteAttributeString("r", referencia);
            if (estilo != 0)
            {
                x.WriteAttributeString("s", estilo.ToString(CultureInfo.InvariantCulture));
            }
            x.WriteElementString("v", NS_HOJA, numero.ToString("R", CultureInfo.InvariantCulture));
            x.WriteEndElement();
        }

        private static void CeldaTexto(XmlWriter x, string referencia, string texto, int estilo)
        {
            x.WriteStartElement("c", NS_HOJA);
            x.WriteAttributeString("r", referencia);
            x.WriteAttributeString("s", estilo.ToString(CultureInfo.InvariantCulture));
            x.WriteAttributeString("t", "inlineStr");
            x.WriteStartElement("is", NS_HOJA);
            x.WriteStartElement("t", NS_HOJA);
            string limpio = TextoXmlValido(texto);
            if (limpio.Length > 0 && (char.IsWhiteSpace(limpio[0]) || char.IsWhiteSpace(limpio[limpio.Length - 1])))
            {
                x.WriteAttributeString("xml", "space", null, "preserve");
            }
            x.WriteString(limpio);
            x.WriteEndElement();
            x.WriteEndElement();
            x.WriteEndElement();
        }

        private static double Ancho(ColumnaExcel columna, List<IReadOnlyList<object>> filas, int indice)
        {
            int maximo = columna.Cabecera.Length;
            foreach (IReadOnlyList<object> fila in filas)
            {
                if (fila == null || indice >= fila.Count || fila[indice] == null)
                {
                    continue;
                }
                int largo = columna.Tipo == TipoColumnaExcel.Fecha ? 10 : (Convert.ToString(fila[indice], CultureInfo.CurrentCulture) ?? string.Empty).Length;
                if (largo > maximo)
                {
                    maximo = largo;
                }
            }
            return Math.Max(ANCHO_MINIMO, Math.Min(ANCHO_MAXIMO, maximo + 2));
        }
    }
}

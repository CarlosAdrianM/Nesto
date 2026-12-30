using ControlesUsuario.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nesto.Modulos.Cajas.Models
{
    public class FilaPegadaDiario
    {
        public int Fila { get; set; }
        public LineaDiarioItem Linea { get; set; } = new LineaDiarioItem();
        public List<string> Errores { get; } = new List<string>();
        public bool TieneErrores => Errores.Count > 0;
        public string TextoErrores => string.Join(" ", Errores);
    }

    public class ResultadoPegadoDiario
    {
        public bool ConCabeceras { get; set; }
        public List<FilaPegadaDiario> Filas { get; } = new List<FilaPegadaDiario>();
        /// <summary>No impiden pegar: columnas que no se reconocen…</summary>
        public List<string> Avisos { get; } = new List<string>();
        public bool SePuedePegar => Filas.Count > 0 && Filas.All(f => !f.TieneErrores);
    }

    /// <summary>
    /// Nesto#669: lo que se pega de Excel (o copiado del propio diario) convertido en líneas nuevas. Con cabeceras, cada columna por su nombre,
    /// en cualquier orden, y las que falten se heredan de la línea anterior; sin cabeceras, por posición desde la celda actual. No crea nada:
    /// el resultado se enseña antes.
    /// </summary>
    public static class PegadoDiario
    {
        /// <summary>Hay más de una celda: son filas, no el dato de una celda.</summary>
        public static bool SonFilas(string? texto) => (texto ?? string.Empty).TrimEnd('\r', '\n').IndexOfAny(new[] { '\t', '\n' }) >= 0;

        /// <param name="existentes">Las líneas que ya hay en el diario.</param>
        /// <param name="clavesDesdeLaCelda">Las columnas a la vista desde la celda actual, en orden (solo sin cabeceras).</param>
        /// <param name="codigos">Los códigos de los campos enlazados: lo pegado queda como en su tabla. Sin él, como venga.</param>
        public static ResultadoPegadoDiario Interpretar(string? texto, IReadOnlyCollection<LineaDiarioItem> existentes, IEnumerable<string> clavesDesdeLaCelda,
            CatalogoCodigosMaestros? codigos = null)
        {
            var resultado = new ResultadoPegadoDiario();
            List<(int Fila, List<string> Celdas)> filas = Separar(texto).Select((celdas, i) => (i + 1, celdas)).Where(f => f.celdas.Any(c => c.Trim().Length > 0)).ToList();
            if (filas.Count == 0)
            {
                resultado.Avisos.Add("No hay nada que pegar.");
                return resultado;
            }
            List<CampoDiario?> columnas;
            if (SonCabeceras(filas[0].Celdas))
            {
                resultado.ConCabeceras = true;
                columnas = new List<CampoDiario?>();
                foreach (string cabecera in filas[0].Celdas)
                {
                    CampoDiario? campo = CamposDiario.PorCabecera(cabecera);
                    if (campo != null && columnas.Contains(campo))
                    {
                        resultado.Avisos.Add($"La columna «{cabecera.Trim()}» está repetida: se usa la primera.");
                        campo = null;
                    }
                    else if (campo == null && cabecera.Trim().Length > 0 && !CamposDiario.EsSoloDeLectura(cabecera))
                    {
                        resultado.Avisos.Add($"La columna «{cabecera.Trim()}» no se reconoce y no se va a copiar.");
                    }
                    columnas.Add(campo);
                }
                filas.RemoveAt(0);
            }
            else
            {
                columnas = clavesDesdeLaCelda.Select(CamposDiario.PorClave).Where(c => c != null).ToList();
            }

            List<LineaDiarioItem> todas = existentes.Where(l => !l.EsBlanco).ToList();
            Dictionary<int, int> asientos = Renumerar(filas, columnas, todas);
            LineaDiarioItem? anterior = todas.LastOrDefault();
            foreach ((int numero, List<string> celdas) in filas)
            {
                var fila = new FilaPegadaDiario { Fila = numero };
                ReglasDiario.Heredar(fila.Linea, anterior, ReglasDiario.SiguienteAsiento(todas, anterior));
                Rellenar(fila, columnas, celdas, asientos, codigos, resultado.Avisos);
                resultado.Filas.Add(fila);
                todas.Add(fila.Linea);
                anterior = fila.Linea;
            }
            return resultado;
        }

        private static void Rellenar(FilaPegadaDiario fila, List<CampoDiario?> columnas, List<string> celdas, Dictionary<int, int> asientos,
            CatalogoCodigosMaestros? codigos, List<string> avisos)
        {
            string Celda(string clave)
            {
                int i = columnas.FindIndex(c => c?.Clave == clave);
                return i >= 0 && i < celdas.Count ? celdas[i].Trim() : string.Empty;
            }
            if (celdas.Skip(columnas.Count).Any(c => c.Trim().Length > 0))
            {
                fila.Errores.Add("Tiene más datos que columnas hay a partir de la celda en la que se pega.");
            }
            if (OperacionesImporte.TryCalcular(Celda("Debe"), out decimal debe) && OperacionesImporte.TryCalcular(Celda("Haber"), out decimal haber) && debe != 0 && haber != 0)
            {
                fila.Errores.Add("Tiene importe en el debe y en el haber a la vez.");
            }
            // En el orden de la rejilla y no en el de Excel: el tipo de cuenta va antes que la cuenta, y la cuenta antes que el contacto
            foreach (CampoDiario campo in CamposDiario.Todos.Where(c => columnas.Contains(c)))
            {
                string texto = Celda(campo.Clave);
                if (campo.Clave == "Asiento")
                {
                    if (texto.Length == 0)
                    {
                        continue; // sin número: el que le toca
                    }
                    if (int.TryParse(texto, out int escrito) && asientos.TryGetValue(escrito, out int suyo))
                    {
                        texto = suyo.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                if (campo.Clave == "TipoApunte" && texto.Length == 0)
                {
                    continue; // el 0
                }
                string? error = campo.Escribir(fila.Linea, texto);
                if (error != null)
                {
                    fila.Errores.Add(error);
                }
            }
            // Después de escribirlo todo: el centro de coste rellena su delegación y su departamento solo si no vienen en lo pegado
            foreach (string clave in CamposDiario.Enlazados.Where(c => Celda(c).Length > 0))
            {
                ResultadoCodigoMaestro? encontrado = CamposDiario.Resolver(codigos, fila.Linea, clave);
                fila.Linea.AplicarCodigoMaestro(encontrado, c => Celda(c).Length == 0);
                string? aviso = CodigosMaestrosDeLinea.Texto(encontrado);
                if (aviso != null && !avisos.Contains(aviso))
                {
                    avisos.Add(aviso);
                }
            }
            if (string.IsNullOrEmpty(fila.Linea.Cuenta))
            {
                fila.Errores.Add("Falta la cuenta.");
            }
            // Cuenta como escrita aunque lo pegado sea igual a lo heredado
            fila.Linea.Tocar();
        }

        /// <summary>Si algún número de asiento pegado ya está en el diario, se renumeran todos a partir del último para que no se mezclen.</summary>
        private static Dictionary<int, int> Renumerar(List<(int Fila, List<string> Celdas)> filas, List<CampoDiario?> columnas, List<LineaDiarioItem> existentes)
        {
            var nuevos = new Dictionary<int, int>();
            int columna = columnas.FindIndex(c => c?.Clave == "Asiento");
            if (columna < 0)
            {
                return nuevos;
            }
            List<int> pegados = filas.Where(f => columna < f.Celdas.Count).Select(f => int.TryParse(f.Celdas[columna].Trim(), out int n) ? n : 0).Where(n => n > 0).Distinct().ToList();
            if (pegados.Any(n => existentes.Any(l => l.Asiento == n)))
            {
                int siguiente = ReglasDiario.UltimoAsiento(existentes) + 1;
                foreach (int n in pegados)
                {
                    nuevos[n] = siguiente++;
                }
            }
            return nuevos;
        }

        /// <summary>La primera fila son cabeceras si reconoce al menos dos nombres (o todos los que haya).</summary>
        internal static bool SonCabeceras(List<string> celdas)
        {
            List<string> conTexto = celdas.Where(c => c.Trim().Length > 0).ToList();
            int reconocidas = conTexto.Count(c => CamposDiario.PorCabecera(c) != null);
            return reconocidas >= 2 || (reconocidas > 0 && reconocidas == conTexto.Count);
        }

        /// <summary>El texto tabulado de Excel: las celdas con saltos de línea o tabuladores vienen entre comillas.</summary>
        internal static List<List<string>> Separar(string? texto)
        {
            var filas = new List<List<string>>();
            var fila = new List<string>();
            var celda = new StringBuilder();
            bool entreComillas = false;
            string t = texto ?? string.Empty;
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (entreComillas)
                {
                    if (c == '"' && i + 1 < t.Length && t[i + 1] == '"')
                    {
                        _ = celda.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        entreComillas = false;
                    }
                    else
                    {
                        _ = celda.Append(c is '\r' or '\n' or '\t' ? ' ' : c);
                    }
                }
                else if (c == '"' && celda.Length == 0 && CierraLaComilla(t, i))
                {
                    entreComillas = true;
                }
                else if (c == '\t')
                {
                    fila.Add(celda.ToString());
                    _ = celda.Clear();
                }
                else if (c == '\n')
                {
                    fila.Add(celda.ToString());
                    _ = celda.Clear();
                    filas.Add(fila);
                    fila = new List<string>();
                }
                else if (c != '\r')
                {
                    _ = celda.Append(c);
                }
            }
            if (celda.Length > 0 || fila.Count > 0)
            {
                fila.Add(celda.ToString());
                filas.Add(fila);
            }
            return filas;
        }

        /// <summary>Una comilla suelta al principio («"La Perla" SL») no abre celda: tiene que cerrarse justo antes de un separador.</summary>
        private static bool CierraLaComilla(string t, int abre)
        {
            for (int i = abre + 1; i < t.Length; i++)
            {
                if (t[i] != '"')
                {
                    continue;
                }
                if (i + 1 < t.Length && t[i + 1] == '"')
                {
                    i++;
                    continue;
                }
                return i + 1 >= t.Length || t[i + 1] is '\t' or '\r' or '\n';
            }
            return false;
        }
    }
}

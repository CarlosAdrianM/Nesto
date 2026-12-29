using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Nesto#669: el importe que se escribe en el diario, con cuentas: «100+21», «1.234,56*2», «(100-15)/3». Los números, en español
    /// («1.234,56») o con el punto del teclado numérico («12.5»); «1.234» son mil doscientos treinta y cuatro.
    /// </summary>
    public static class OperacionesImporte
    {
        private static readonly Regex MilesConPunto = new Regex(@"^\d{1,3}(\.\d{3})+$", RegexOptions.CultureInvariant);

        /// <summary>False si no se entiende. Vacío = 0. Redondea a céntimos.</summary>
        public static bool TryCalcular(string? texto, out decimal importe)
        {
            importe = 0;
            string t = new string((texto ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '€').ToArray()).Replace('−', '-');
            if (t.StartsWith("=", StringComparison.Ordinal))
            {
                t = t.Substring(1);
            }
            if (t.Length == 0)
            {
                return true;
            }
            try
            {
                int posicion = 0;
                decimal resultado = Suma(t, ref posicion);
                if (posicion != t.Length)
                {
                    return false;
                }
                importe = Math.Round(resultado, 2, MidpointRounding.AwayFromZero);
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is DivideByZeroException || ex is OverflowException)
            {
                return false;
            }
        }

        private static decimal Suma(string t, ref int i)
        {
            decimal total = Producto(t, ref i);
            while (i < t.Length && (t[i] == '+' || t[i] == '-'))
            {
                bool resta = t[i++] == '-';
                decimal otro = Producto(t, ref i);
                total = resta ? total - otro : total + otro;
            }
            return total;
        }

        private static decimal Producto(string t, ref int i)
        {
            decimal total = Factor(t, ref i);
            while (i < t.Length && (t[i] == '*' || t[i] == '/'))
            {
                bool division = t[i++] == '/';
                decimal otro = Factor(t, ref i);
                total = division ? total / otro : total * otro;
            }
            return total;
        }

        private static decimal Factor(string t, ref int i)
        {
            bool negativo = false;
            while (i < t.Length && (t[i] == '-' || t[i] == '+'))
            {
                negativo ^= t[i++] == '-';
            }
            decimal valor;
            if (i < t.Length && t[i] == '(')
            {
                i++;
                valor = Suma(t, ref i);
                if (i >= t.Length || t[i++] != ')')
                {
                    throw new FormatException();
                }
            }
            else
            {
                int desde = i;
                while (i < t.Length && (char.IsDigit(t[i]) || t[i] == '.' || t[i] == ','))
                {
                    i++;
                }
                valor = Numero(t.Substring(desde, i - desde));
            }
            return negativo ? -valor : valor;
        }

        private static decimal Numero(string n)
        {
            int coma = n.LastIndexOf(','), punto = n.LastIndexOf('.');
            if (coma >= 0 && punto >= 0)
            {
                // El último separador es el decimal: «1.234,56» y «1,234.56»
                n = coma > punto ? n.Replace(".", string.Empty).Replace(',', '.') : n.Replace(",", string.Empty);
            }
            else if (coma >= 0)
            {
                n = n.Replace(',', '.');
            }
            else if (MilesConPunto.IsMatch(n))
            {
                n = n.Replace(".", string.Empty);
            }
            return decimal.Parse(n, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
    }
}

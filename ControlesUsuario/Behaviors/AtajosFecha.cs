using System;
using System.Globalization;
using System.Linq;

namespace ControlesUsuario.Behaviors
{
    /// <summary>
    /// Nesto#669: los atajos al escribir una fecha, para cualquier campo de la aplicación (los engancha
    /// <see cref="AtajosFechaBehavior"/>): «D» o «H» = hoy, «+3» y «-1» = días desde hoy, «15» = el 15 del mes en curso, «1503» = 15 de
    /// marzo del año en curso, «150326» y «15032026» = con año. Lo demás, una fecha normal en español («15/3», «15-03-26»…).
    /// </summary>
    public static class AtajosFecha
    {
        public const string FORMATO = "dd/MM/yyyy";
        public const string AYUDA = "D o H: hoy · +3, -1: días desde hoy · 15: día 15 de este mes · 1503: 15 de marzo de este año · 150326: con año";

        private static readonly CultureInfo Espanol = CrearCultura();
        private static readonly string[] Formatos = { "d/M/yyyy", "d/M/yy", "d-M-yyyy", "d-M-yy", "d.M.yyyy", "d.M.yy", "yyyy-M-d", "d/M/yyyy H:mm", "d/M/yyyy H:mm:ss" };

        private static CultureInfo CrearCultura()
        {
            // «26» es 2026 en cualquier equipo, y «75», 2075: aquí no hay fechas de 1975
            var cultura = (CultureInfo)CultureInfo.GetCultureInfo("es-ES").Clone();
            cultura.DateTimeFormat.Calendar.TwoDigitYearMax = 2099;
            return cultura;
        }

        /// <summary>False si no se entiende o el día no existe. Vacío: true y <paramref name="fecha"/> null (sin fecha).</summary>
        public static bool TryInterpretar(string texto, DateTime hoy, out DateTime? fecha)
        {
            fecha = null;
            string t = (texto ?? string.Empty).Trim();
            if (t.Length == 0)
            {
                return true;
            }
            hoy = hoy.Date;
            if (t.Equals("D", StringComparison.OrdinalIgnoreCase) || t.Equals("H", StringComparison.OrdinalIgnoreCase))
            {
                fecha = hoy;
                return true;
            }
            if (t[0] == '+' || t[0] == '-')
            {
                if (!int.TryParse(t.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int dias) || dias > 36500)
                {
                    return false;
                }
                fecha = hoy.AddDays(t[0] == '-' ? -dias : dias);
                return true;
            }
            if (t.All(c => c >= '0' && c <= '9'))
            {
                return SoloCifras(t, hoy, out fecha);
            }
            string[] partes = t.Split('/', '-');
            if (partes.Length == 2 && int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out int dia)
                && int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out int mes))
            {
                return Componer(hoy.Year, mes, dia, out fecha);
            }
            if (DateTime.TryParseExact(t, Formatos, Espanol, DateTimeStyles.None, out DateTime exacta))
            {
                fecha = exacta.Date;
                return true;
            }
            return false;
        }

        private static bool SoloCifras(string t, DateTime hoy, out DateTime? fecha)
        {
            fecha = null;
            int N(int desde, int cuantas) => int.Parse(t.Substring(desde, cuantas), CultureInfo.InvariantCulture);
            switch (t.Length)
            {
                case 1:
                case 2:
                    return Componer(hoy.Year, hoy.Month, N(0, t.Length), out fecha);
                case 4:
                    return Componer(hoy.Year, N(2, 2), N(0, 2), out fecha);
                case 6:
                    return Componer(2000 + N(4, 2), N(2, 2), N(0, 2), out fecha);
                case 8:
                    return Componer(N(4, 4), N(2, 2), N(0, 2), out fecha);
                default:
                    return false; // «503» puede ser el 5/03 o el 50/3: mejor no adivinar
            }
        }

        private static bool Componer(int ano, int mes, int dia, out DateTime? fecha)
        {
            fecha = null;
            if (ano < 1 || ano > 9999 || mes < 1 || mes > 12 || dia < 1 || dia > DateTime.DaysInMonth(ano, mes))
            {
                return false;
            }
            fecha = new DateTime(ano, mes, dia);
            return true;
        }

        public static string Texto(DateTime? fecha) => fecha?.ToString(FORMATO, CultureInfo.InvariantCulture) ?? string.Empty;
    }
}

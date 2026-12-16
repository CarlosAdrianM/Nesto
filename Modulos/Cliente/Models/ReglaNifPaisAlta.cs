using System;
using System.Linq;

namespace Nesto.Modulos.Cliente.Models
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): el país va ligado a la ficha desde el alta. Con el país en
    /// España, un NIF que ni siquiera tiene la forma de uno español (DNI, NIE o CIF; con «ES» delante también vale) es casi siempre un
    /// documento de otro país (pasaporte, documento de identidad, NIF-IVA): en vez de preguntarlo al censo de la AEAT (que lo daría por
    /// incorrecto y dejaría sus pedidos retenidos) se pide el país que lo expidió. Solo mira la FORMA; la letra o el dígito de control
    /// los comprueban la AEAT y la API (que con la retención encendida contesta 400 con el mismo mensaje). PURA.
    /// </summary>
    public static class ReglaNifPaisAlta
    {
        public const string PAIS_ESPANA = "ES";

        public static string Normalizar(string nif)
            => string.IsNullOrWhiteSpace(nif) ? null : new string(nif.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        /// <summary>¿Tiene la forma de un NIF español? 8 cifras + letra, X/Y/Z + 7 cifras + letra o letra + 7 cifras + cifra o letra.</summary>
        public static bool TieneFormaDeNifEspanol(string nif)
        {
            string valor = Normalizar(nif);
            if (valor == null)
            {
                return false;
            }
            if (valor.Length == 11 && valor.StartsWith(PAIS_ESPANA, StringComparison.Ordinal))
            {
                valor = valor.Substring(2);
            }
            if (valor.Length != 9 || !char.IsLetterOrDigit(valor[8]))
            {
                return false;
            }
            string centro = valor.Substring(1, 7);
            if (!centro.All(char.IsDigit))
            {
                return false;
            }
            if (char.IsDigit(valor[0]))
            {
                return char.IsLetter(valor[8]); // DNI
            }
            if ("XYZ".IndexOf(valor[0]) >= 0)
            {
                return char.IsLetter(valor[8]); // NIE
            }
            return "ABCDEFGHJKLMNPQRSUVW".IndexOf(valor[0]) >= 0; // CIF
        }

        /// <summary>El aviso que pide el país del documento, o null si se puede seguir.</summary>
        public static string Motivo(string nif, string pais)
        {
            bool espana = string.IsNullOrWhiteSpace(pais) || string.Equals(pais.Trim(), PAIS_ESPANA, StringComparison.OrdinalIgnoreCase);
            if (!espana || Normalizar(nif) == null || TieneFormaDeNifEspanol(nif))
            {
                return null;
            }
            return $"El NIF «{nif.Trim()}» no tiene la forma de un NIF español (DNI, NIE o CIF).\n\n" +
                "Si es un documento de otro país (pasaporte, documento de identidad o NIF-IVA extranjero), elija en «País» el país que lo " +
                "expidió y pulse siguiente de nuevo. Si es español, revíselo, porque tiene algún error.";
        }
    }
}

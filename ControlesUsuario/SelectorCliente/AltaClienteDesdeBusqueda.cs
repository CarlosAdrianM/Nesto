using Nesto.Infrastructure.Contracts;
using System.Linq;
using System.Text.RegularExpressions;

namespace ControlesUsuario
{
    /// <summary>
    /// Sugerencia 1538 (01/12/26): el selector de clientes no encuentra a nadie y se ofrece «Dar de alta un cliente nuevo». Lo que se
    /// había escrito va al campo que corresponda del alta («Crear Cliente»): nueve cifras → teléfono; con @ → correo; si no, nombre
    /// (un número que no es un teléfono no se usa: sería un número de cliente que no existe, no un nombre).
    /// </summary>
    public static class AltaClienteDesdeBusqueda
    {
        /// <summary>La vista del alta (la de la cinta «Crear Cliente»).</summary>
        public const string VISTA_ALTA = "CrearClienteView";
        /// <summary>Parámetros de navegación que entiende CrearClienteViewModel.AlLlegar (solo rellenan lo que esté vacío).</summary>
        public const string PARAMETRO_TELEFONO = "telefonoAltaParameter";
        public const string PARAMETRO_CORREO = "correoAltaParameter";
        public const string PARAMETRO_NOMBRE = "nombreAltaParameter";

        private static readonly Regex SEPARADORES_TELEFONO = new Regex(@"[\s\.\-\(\)]", RegexOptions.Compiled);

        /// <summary>PURA. Qué campo del alta lleva el texto buscado (todos null si no se reconoce nada útil).</summary>
        public static (string Telefono, string Correo, string Nombre) Clasificar(string texto)
        {
            string limpio = texto?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return (null, null, null);
            }
            if (limpio.Contains("@"))
            {
                return (null, limpio.Replace(" ", string.Empty), null);
            }
            string cifras = SEPARADORES_TELEFONO.Replace(limpio, string.Empty);
            if (cifras.StartsWith("+34"))
            {
                cifras = cifras.Substring(3);
            }
            else if (cifras.StartsWith("0034"))
            {
                cifras = cifras.Substring(4);
            }
            if (cifras.Length > 0 && cifras.All(char.IsDigit))
            {
                return cifras.Length == 9 ? (cifras, null, null) : (null, null, null);
            }
            return (null, null, limpio);
        }

        /// <summary>PURA. Los parámetros de navegación al alta con lo reconocido (vacíos si nada).</summary>
        public static ParametrosNavegacion Parametros(string texto)
        {
            var parametros = new ParametrosNavegacion();
            var (telefono, correo, nombre) = Clasificar(texto);
            if (telefono != null)
            {
                parametros.Add(PARAMETRO_TELEFONO, telefono);
            }
            if (correo != null)
            {
                parametros.Add(PARAMETRO_CORREO, correo);
            }
            if (nombre != null)
            {
                parametros.Add(PARAMETRO_NOMBRE, nombre);
            }
            return parametros;
        }
    }
}

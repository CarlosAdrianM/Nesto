using System;
using System.Globalization;

namespace Nesto.Infrastructure.Models
{
    /// <summary>
    /// NestoAPI 21/12/26 (dbc281c3): una excepción del día de reparto de nuestra ruta (GET api/Festivos/RutaInterna): la ruta
    /// que tocaría <see cref="FechaNominal"/> sale de verdad <see cref="FechaReparto"/>, antes o después (Navidad 2026: la del
    /// jueves sale el miércoles y la del viernes, el lunes). LA REGLA y la validación están en la API; aquí solo se enseña.
    /// </summary>
    public class ExcepcionRutaInterna
    {
        public DateTime FechaNominal { get; set; }
        public DateTime FechaReparto { get; set; }
        public string Motivo { get; set; }
        /// <summary>Solo lectura.</summary>
        public string Usuario { get; set; }
        /// <summary>Solo lectura.</summary>
        public DateTime? FechaModificacion { get; set; }

        /// <summary>«La ruta del jueves 24/12 sale el miércoles 23/12 — Nochebuena».</summary>
        [Newtonsoft.Json.JsonIgnore]
        public string Descripcion => TextosExcepcionRutaInterna.Descripcion(this);
    }

    /// <summary>El cuerpo de POST api/Festivos/RutaInterna (alta, o cambio si ya hay una para esa fecha nominal).</summary>
    public class PeticionExcepcionRutaInterna
    {
        public DateTime? FechaNominal { get; set; }
        public DateTime? FechaReparto { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>Los textos de la sección «Nuestra ruta: días que cambian» (puros, con tests).</summary>
    public static class TextosExcepcionRutaInterna
    {
        private static readonly CultureInfo Espanol = new CultureInfo("es-ES");

        /// <summary>La API corta el motivo a 200 caracteres.</summary>
        public const int LONGITUD_MOTIVO = 200;

        /// <summary>Con 503 (todavía no se ha lanzado el script de la tabla): un texto tranquilo, no un error.</summary>
        public const string NO_DISPONIBLE = "Los cambios de día de nuestra ruta todavía no están disponibles. La ruta sale los días de siempre.";

        public const string SIN_EXCEPCIONES = "No hay ningún día que cambie a partir de hoy: la ruta sale los días de siempre.";

        /// <summary>«jueves 24/12».</summary>
        public static string Dia(DateTime fecha) => fecha.ToString("dddd dd/MM", Espanol);

        /// <summary>«La ruta del jueves 24/12 sale el miércoles 23/12 — Nochebuena».</summary>
        public static string Descripcion(ExcepcionRutaInterna excepcion)
        {
            if (excepcion == null)
            {
                return null;
            }
            string texto = $"La ruta del {Dia(excepcion.FechaNominal)} sale el {Dia(excepcion.FechaReparto)}";
            return string.IsNullOrWhiteSpace(excepcion.Motivo) ? texto : $"{texto} — {excepcion.Motivo.Trim()}";
        }

        /// <summary>La pregunta antes de quitarla.</summary>
        public static string PreguntaQuitar(ExcepcionRutaInterna excepcion)
            => $"¿Quiere quitar este cambio? La ruta del {Dia(excepcion.FechaNominal)} volverá a salir ese mismo día.";
    }

    /// <summary>La API no ha leído o guardado las excepciones: el mensaje es el suyo (400, 403, 404…); 503 = sin tabla todavía.</summary>
    public class ExcepcionesRutaInternaException : Exception
    {
        public ExcepcionesRutaInternaException(string motivo, int codigo) : base(motivo)
        {
            Codigo = codigo;
        }

        /// <summary>El código HTTP con el que ha contestado la API.</summary>
        public int Codigo { get; }

        /// <summary>503: la tabla todavía no existe en la base de datos.</summary>
        public bool NoDisponible => Codigo == 503;
    }
}

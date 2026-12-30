using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nesto.Modulos.Buscador.Models
{
    // ------------------------------------------------------------------------------------------------------------------
    // Verificar jugando las respuestas a las dudas (Carlos 30/12/26): api/Buscador/Asesor/Verificaciones. Las reglas de verdad (cuántos
    // votos, quién decide, qué se juega) están en la API: NestoAPI docs/claude/buscador.md.
    // ------------------------------------------------------------------------------------------------------------------

    /// <summary>GET …/Siguiente. El campo «Sabe» no se lee a propósito: la carta no puede dar pistas.</summary>
    public class CartaVerificacionModel
    {
        public int Mensaje { get; set; }
        public string Titulo { get; set; }
        public string Pregunta { get; set; }
        public string Respuesta { get; set; }
        public List<ProductoAsesorModel> Nombrados { get; set; } = new List<ProductoAsesorModel>();
        public int MinimoMotivo { get; set; }
        public int PuntosPosibles { get; set; }
        /// <summary>La ve la directora técnica: su voto cierra la carta.</summary>
        public bool Decide { get; set; }
    }

    public static class VotosVerificacion
    {
        public const string SI = "Si";
        public const string NO = "No";
        public const string EN_PARTE = "EnParte";
        public const string NO_LO_SE = "NoLoSe";
    }

    public class VotoVerificacionModel
    {
        public string Voto { get; set; }
        public string Motivo { get; set; }
    }

    public class RespuestaVerificacionModel
    {
        public int Mensaje { get; set; }
        public string Estado { get; set; }
        public PuntosPreguntaModel Puntos { get; set; }
        /// <summary>Se enseña tal cual.</summary>
        public string Texto { get; set; }
    }

    /// <summary>GET …/Resumen (Dirección e Informática).</summary>
    public class ResumenVerificacionesModel
    {
        public bool Encendido { get; set; }
        public int Dudas { get; set; }
        public int SinVerificar { get; set; }
        public int SinVerificarSoloDirectora { get; set; }
        public int VerificadasPorCompaneros { get; set; }
        public int Confirmadas { get; set; }
        public int EnRevision { get; set; }
        public int Incorrectas { get; set; }
        /// <summary>Null si todavía no hay ninguna cerrada.</summary>
        public decimal? PorcentajeCorrectas { get; set; }
    }

    public class VotoVerificadoModel
    {
        public string Usuario { get; set; }
        public string Voto { get; set; }
        public string Motivo { get; set; }
        public DateTime? Fecha { get; set; }
    }

    /// <summary>GET …/EnRevision: una respuesta con lo que ha dicho cada uno (solo supervisión).</summary>
    public class VerificacionModel
    {
        public int Mensaje { get; set; }
        public string Pregunta { get; set; }
        public string Respuesta { get; set; }
        public DateTime? FechaPregunta { get; set; }
        public string Estado { get; set; }
        public bool Seguridad { get; set; }
        public string DecididaPor { get; set; }
        public DateTime? FechaEstado { get; set; }
        public List<VotoVerificadoModel> Votos { get; set; } = new List<VotoVerificadoModel>();
    }

    /// <summary>Lo que decide la pantalla con las verificaciones: pura y con pruebas.</summary>
    public static class ReglasVerificacion
    {
        public const string TITULO = "¿Es correcta esta respuesta?";
        public const string TEXTO_DECIDE = "Su respuesta decide.";
        public const string TEXTO_GRACIAS = "¡Gracias! Su respuesta queda guardada.";
        public const string TEXTO_NO_DISPONIBLE = "Verificar respuestas todavía no está disponible en el servidor.";
        public const string TEXTO_APAGADO = "Ahora mismo está apagado: no se le pregunta a nadie.";
        public const int MINIMO_MOTIVO = 15;
        public const int MAXIMO_MOTIVO = 500;

        private static readonly CultureInfo _es = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>Se puede pintar: con su mensaje, la pregunta y la respuesta (nunca una carta sin nada que juzgar).</summary>
        public static bool EsValida(CartaVerificacionModel carta)
            => carta != null && carta.Mensaje > 0 && !string.IsNullOrWhiteSpace(carta.Pregunta) && !string.IsNullOrWhiteSpace(carta.Respuesta);

        public static bool ExigeMotivo(string voto) => voto == VotosVerificacion.NO || voto == VotosVerificacion.EN_PARTE;

        /// <summary>El motivo como lo cuenta la API: en una línea y sin espacios de más.</summary>
        public static string Limpio(string motivo)
            => string.Join(" ", (motivo ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>«7 de 15 caracteres como mínimo» hasta llegar; después, «42 de 500».</summary>
        public static string TextoContador(string motivo, int minimo)
        {
            int largo = Limpio(motivo).Length;
            return largo < minimo ? $"{largo} de {minimo} caracteres como mínimo" : $"{largo} de {MAXIMO_MOTIVO}";
        }

        public static string TextoVoto(string voto)
        {
            switch (voto?.Trim())
            {
                case VotosVerificacion.SI: return "Sí";
                case VotosVerificacion.NO: return "No";
                case VotosVerificacion.EN_PARTE: return "En parte";
                case VotosVerificacion.NO_LO_SE: return "No lo sé";
                default: return voto?.Trim() ?? string.Empty;
            }
        }

        public static string TextoEstado(string estado)
        {
            switch (estado?.Trim())
            {
                case "SinVerificar": return "Sin verificar";
                case "VerificadaPorCompaneros": return "Verificada por compañeros";
                case "Confirmada": return "Confirmada";
                case "EnRevision": return "En revisión";
                case "Incorrecta": return "Incorrecta";
                default: return estado?.Trim() ?? string.Empty;
            }
        }

        /// <summary>«92,3 % de respuestas correctas…», o que todavía no se sabe.</summary>
        public static string TextoPorcentaje(ResumenVerificacionesModel r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            int cerradas = r.VerificadasPorCompaneros + r.Confirmadas + r.Incorrectas;
            return r.PorcentajeCorrectas.HasValue
                ? $"{r.PorcentajeCorrectas.Value.ToString("0.#", _es)} % correctas, de {cerradas} {(cerradas == 1 ? "respuesta decidida" : "respuestas decididas")}"
                : "Todavía no hay ninguna respuesta decidida";
        }

        public static string TextoResumen(ResumenVerificacionesModel r)
            => r == null ? string.Empty
                : $"{r.Dudas} dudas: {r.VerificadasPorCompaneros} verificadas por compañeros · {r.Confirmadas} confirmadas · {r.Incorrectas} incorrectas · "
                  + $"{r.EnRevision} en revisión · {r.SinVerificar} sin verificar"
                  + (r.SinVerificarSoloDirectora > 0 ? $" ({r.SinVerificarSoloDirectora} de seguridad, solo para la directora técnica)" : string.Empty);
    }
}

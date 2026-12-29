using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Buscador.Models
{
    /// <summary>GET …/Dudas/SoyFormadora: si se enseña la carta «Duda técnica» y cuántas tiene.</summary>
    public class SoyFormadoraModel
    {
        public bool EsFormadora { get; set; }
        public bool Decide { get; set; }
        public int Pendientes { get; set; }
    }

    /// <summary>Un criterio del asesor en claro, con de dónde sale.</summary>
    public class CriterioDudaModel
    {
        public string Clave { get; set; }
        /// <summary>recomendar, evitar o preguntar.</summary>
        public string Sentido { get; set; }
        public string Que { get; set; }
        public string Porque { get; set; }
        public string Condiciones { get; set; }
        public string Seguridad { get; set; }
        public List<string> Necesidades { get; set; } = new List<string>();
        public List<string> Zonas { get; set; } = new List<string>();
        public string Marca { get; set; }
        public string Referencia { get; set; }
        public string Cita { get; set; }
        public string Origen { get; set; }
        public string Fuente { get; set; }
        public List<string> Autores { get; set; } = new List<string>();
        public bool Activo { get; set; }
    }

    public class RespuestaDadaDudaModel
    {
        public string Usuario { get; set; }
        public string Respuesta { get; set; }
        public string Explicacion { get; set; }
        public DateTime Fecha { get; set; }
    }

    /// <summary>GET …/Dudas/Pendientes: dos criterios que se contradicen (o uno solo del que se duda).</summary>
    public class DudaTecnicaModel
    {
        public int Id { get; set; }
        public string Pregunta { get; set; }
        public CriterioDudaModel CriterioA { get; set; }
        public CriterioDudaModel CriterioB { get; set; }
        public string Estado { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>Su respuesta es la definitiva.</summary>
        public bool Decide { get; set; }
        /// <summary>Lo que han contestado las demás (solo a quien decide).</summary>
        public List<RespuestaDadaDudaModel> Respuestas { get; set; } = new List<RespuestaDadaDudaModel>();
        public int PuntosPosibles { get; set; }
    }

    public static class RespuestasDuda
    {
        public const string VALE_A = "ValeA";
        public const string VALE_B = "ValeB";
        public const string NINGUNA = "NingunaDeLasDos";
        public const string NO_ES_CONTRADICCION = "NoEsContradiccion";
    }

    /// <summary>POST …/Dudas/{id}/Respuesta.</summary>
    public class PeticionRespuestaDudaModel
    {
        public string Respuesta { get; set; }
        public string Explicacion { get; set; }
    }

    public class ResultadoRespuestaDudaModel
    {
        public int Duda { get; set; }
        public string Estado { get; set; }
        public bool Aplicada { get; set; }
        public string Texto { get; set; }
        public PuntosPreguntaModel Puntos { get; set; }
    }

    /// <summary>GET …/Puntos/Mios: un apunte del libro de puntos. Los negativos traen siempre su motivo.</summary>
    public class ApuntePuntosModel
    {
        public DateTime Fecha { get; set; }
        public string Concepto { get; set; }
        public string Texto { get; set; }
        public int Puntos { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>PURA. Los textos de la carta «Duda técnica» (Carlos 29/12/26), de usted.</summary>
    public static class ReglasDudaTecnica
    {
        public const string TITULO = "Duda técnica";
        public const string TEXTO_AVISO = "Su respuesta puede anular un criterio del asesor. Conteste solo si está segura; si tiene dudas, "
            + "consúltelo antes con la directora técnica.";
        public const string TEXTO_DECIDE = "Su respuesta será la decisión final.";
        public const string TEXTO_FALTA_EXPLICACION = "Escriba la explicación: con esta respuesta es obligatoria.";
        public const string TEXTO_SIN_DUDAS = "No tiene más dudas técnicas pendientes. Gracias.";
        public const string TEXTO_NO_DISPONIBLE = "Las dudas técnicas todavía no están disponibles.";

        public static bool ExigeExplicacion(string respuesta) => respuesta == RespuestasDuda.NINGUNA || respuesta == RespuestasDuda.NO_ES_CONTRADICCION;

        /// <summary>El texto de cada botón; con un solo criterio no hay «primera» ni «segunda».</summary>
        public static string TextoRespuesta(string respuesta, bool dosCriterios)
        {
            switch (respuesta)
            {
                case RespuestasDuda.VALE_A: return dosCriterios ? "Es correcta la primera" : "Es correcta";
                case RespuestasDuda.VALE_B: return "Es correcta la segunda";
                case RespuestasDuda.NINGUNA: return dosCriterios ? "Ninguna de las dos" : "No es correcta";
                case RespuestasDuda.NO_ES_CONTRADICCION: return dosCriterios ? "No es una contradicción" : "Depende del caso";
                default: return respuesta?.Trim() ?? string.Empty;
            }
        }

        public static string AyudaExplicacion(string respuesta) => respuesta == RespuestasDuda.NO_ES_CONTRADICCION
            ? "Explique cuándo vale cada una (el asesor usará su explicación tal como la escriba)"
            : respuesta == RespuestasDuda.NINGUNA ? "Explique por qué no es correcta y qué sería lo correcto"
            : "Si quiere, explique por qué";

        /// <summary>«Hay 2 dudas técnicas que necesitan su respuesta».</summary>
        public static string TextoPendientes(int cuantas) => cuantas <= 0 ? string.Empty
            : cuantas == 1 ? "Hay 1 duda técnica que necesita su respuesta" : $"Hay {cuantas} dudas técnicas que necesitan su respuesta";

        /// <summary>«Gracias… Ha ganado 20 puntos.»</summary>
        public static string TextoTrasContestar(ResultadoRespuestaDudaModel r)
        {
            string texto = string.IsNullOrWhiteSpace(r?.Texto) ? "Gracias. Su respuesta queda guardada." : r.Texto.Trim();
            return r?.Puntos?.Ganados > 0 ? $"{texto} Ha ganado {ReglasPantallaAsesor.TextoPuntos(r.Puntos.Ganados)}." : texto;
        }

        /// <summary>«Recomendar», «Evitar» o «Preguntar antes».</summary>
        public static string TextoSentido(string sentido)
        {
            switch (sentido?.Trim().ToLowerInvariant())
            {
                case "evitar": return "Evitar";
                case "preguntar": return "Preguntar antes";
                default: return "Recomendar";
            }
        }

        /// <summary>«+20» o «−2».</summary>
        public static string TextoApunte(int puntos) => puntos < 0 ? "−" + (-puntos) : "+" + puntos;

        public static string Lista(IEnumerable<string> textos) =>
            string.Join(", ", (textos ?? Enumerable.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()));
    }
}

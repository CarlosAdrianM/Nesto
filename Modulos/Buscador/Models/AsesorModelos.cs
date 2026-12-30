using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace Nesto.Modulos.Buscador.Models
{
    // ------------------------------------------------------------------------------------------------------------------
    // Buscador asesor y su juego (Carlos 18/12/26). Lo que manda y recibe la API (api/Buscador/Asesor). Contrato en NestoAPI
    // docs/claude/buscador.md y en el ENCARGO del front office. Todo lo nuevo de la API es ADITIVO: con una API anterior no llega
    // (null) y la pantalla se queda sin lo que dependa de ello (el juego se esconde).
    // ------------------------------------------------------------------------------------------------------------------

    /// <summary>GET …/Puede.</summary>
    public class PuedeAsesorModel
    {
        public bool Puede { get; set; }
        public string Motivo { get; set; }
        /// <summary>Aditivo (Asesor · Gestión): Dirección e Informática. Si no viene, no es gestor.</summary>
        public bool? EsGestor { get; set; }
    }

    /// <summary>POST …/Preguntar.</summary>
    public class PreguntaAsesorModel
    {
        public Guid? Charla { get; set; }
        public string Pregunta { get; set; }
        /// <summary>Para los pasos en vivo por SignalR (punto 7 del contrato); una API sin ellos lo ignora.</summary>
        public string IdPeticion { get; set; }
    }

    /// <summary>Un producto de la respuesta: opción, «según la respuesta» o nombrado en una duda (los tres comparten lo que se pinta).</summary>
    public class ProductoAsesorModel
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string Familia { get; set; }
        public string PorQue { get; set; }
        /// <summary>Unidades disponibles; null si no se han podido leer.</summary>
        public int? Disponible { get; set; }
        /// <summary>PVP de la ficha (aditivo).</summary>
        public decimal? Precio { get; set; }
        /// <summary>La foto (aditivo); null si no hay.</summary>
        public string UrlFoto { get; set; }
        public decimal? Tamano { get; set; }
        public string UnidadMedida { get; set; }
    }

    public class SegunRespuestaAsesorModel : ProductoAsesorModel
    {
        /// <summary>La respuesta posible a la pregunta clave («Si la piel es grasa»).</summary>
        public string Si { get; set; }
    }

    public class PasoDetalleAsesorModel
    {
        public string Paso { get; set; }
        public long Milisegundos { get; set; }
        public int TokensEntrada { get; set; }
        public int TokensSalida { get; set; }
        public decimal Coste { get; set; }
    }

    /// <summary>Solo Dirección e Informática.</summary>
    public class DetalleAsesorModel
    {
        public JToken Entendido { get; set; }
        public List<ProductoAsesorModel> Candidatos { get; set; } = new List<ProductoAsesorModel>();
        public List<string> CriteriosUsados { get; set; } = new List<string>();
        public string Corte { get; set; }
        public List<PasoDetalleAsesorModel> Pasos { get; set; } = new List<PasoDetalleAsesorModel>();
        public decimal Coste { get; set; }
        public string Modelo { get; set; }
        public string VersionesTextos { get; set; }
        public JToken Clase { get; set; }
        public string Cita { get; set; }
        public List<string> Sin { get; set; }
        public int Quitados { get; set; }
    }

    /// <summary>Lo que se gana al preguntar (aditivo; null sin las tablas del juego o para clientes).</summary>
    public class PuntosPreguntaModel
    {
        public int Ganados { get; set; }
        public int Total { get; set; }
        /// <summary>Por qué no ha sumado (null si ha sumado; aditivo, 30/12/26).</summary>
        public string Motivo { get; set; }
    }

    /// <summary>Con el tipo «noEsPregunta» (solo una referencia, 30/12/26): el producto que buscaba, si existe.</summary>
    public class ProductoBuscadoModel
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public bool Anulado { get; set; }
    }

    /// <summary>GET …/Ejemplos: preguntas de ejemplo para el texto de fondo de la barra (30/12/26).</summary>
    public class EjemplosAsesorModel
    {
        public List<string> Ejemplos { get; set; }
    }

    /// <summary>La respuesta de Preguntar (también la de cada mensaje de una charla guardada).</summary>
    public class RespuestaAsesorModel
    {
        /// <summary>Vacía si la respuesta no abre conversación (también si la API la manda a null: no debe romper la lectura).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Guid Charla { get; set; }
        public int? Mensaje { get; set; }
        public bool EsContinuacion { get; set; }
        public string PreguntaClave { get; set; }
        public List<SegunRespuestaAsesorModel> SegunRespuesta { get; set; } = new List<SegunRespuestaAsesorModel>();
        public List<ProductoAsesorModel> Opciones { get; set; } = new List<ProductoAsesorModel>();
        public string Aviso { get; set; }
        /// <summary>«recomendar» o «duda»; con cualquier otro se enseña el <see cref="Aviso"/>.</summary>
        public string Tipo { get; set; }
        public string Respuesta { get; set; }
        /// <summary>«si», «parte» o «no».</summary>
        public string Sabe { get; set; }
        public List<ProductoAsesorModel> Nombrados { get; set; } = new List<ProductoAsesorModel>();
        public int? PreguntasRestantes { get; set; }
        public int? TopeDia { get; set; }
        public long Milisegundos { get; set; }
        public DetalleAsesorModel Detalle { get; set; }
        public PuntosPreguntaModel Puntos { get; set; }
        /// <summary>Solo con «noEsPregunta»; null si no se ha reconocido ninguno.</summary>
        public ProductoBuscadoModel ProductoBuscado { get; set; }
    }

    /// <summary>Un juicio sobre una opción (aportación por mensaje, punto 2 del contrato).</summary>
    public class JuicioOpcionModel
    {
        public const string RECOMENDARIA = "Recomendaria";
        public const string NO_ENCAJA = "NoEncaja";

        public string Producto { get; set; }
        /// <summary>«Recomendaria» o «NoEncaja».</summary>
        public string Juicio { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>
    /// POST …/Mensajes/{id}/Valoracion: la valoración COMPLETA del mensaje (repetirla la sustituye). Lo que no se ha tocado no viaja.
    /// </summary>
    public class ValoracionAsesorModel
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Nota { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Comentario { get; set; }

        [JsonProperty("Daño")]
        public bool Dano { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string FaltaPreguntar { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> ProductosOrden { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<string> ProductosEchaEnFalta { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public Dictionary<string, string> MotivosEchaEnFalta { get; set; }

        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<JuicioOpcionModel> Opciones { get; set; }
    }

    public class DesglosePuntosModel
    {
        public string Concepto { get; set; }
        public string Texto { get; set; }
        public int Puntos { get; set; }
    }

    public class PuntosValoracionModel
    {
        /// <summary>Lo ganado con esta valoración respecto a lo que ya tenía por ese mensaje (nunca se anuncia negativo).</summary>
        public int Ganados { get; set; }
        public int Antes { get; set; }
        public int Total { get; set; }
        public List<DesglosePuntosModel> Desglose { get; set; } = new List<DesglosePuntosModel>();
    }

    public class RespuestaValoracionModel
    {
        public int Mensaje { get; set; }
        /// <summary>Null con una API sin el juego (o sin sus tablas).</summary>
        public PuntosValoracionModel Puntos { get; set; }
    }

    /// <summary>GET …/Reto: la pregunta de un compañero (sin decir de quién), con las opciones barajadas.</summary>
    public class RetoAsesorModel
    {
        public int Mensaje { get; set; }
        public string Pregunta { get; set; }
        public List<ProductoAsesorModel> Opciones { get; set; } = new List<ProductoAsesorModel>();
        public string Aviso { get; set; }
        public int ValoradoPor { get; set; }
        public int PuntosPosibles { get; set; }
    }

    public class PuestoMarcadorModel
    {
        public int Puesto { get; set; }
        public string Usuario { get; set; }
        public string Nombre { get; set; }
        public int Puntos { get; set; }
        /// <summary>Aditivo del contrato final: su fila. Si no viene, se compara el usuario.</summary>
        public bool? EsYo { get; set; }
    }

    public class YoMarcadorModel
    {
        public string Usuario { get; set; }
        public string Nombre { get; set; }
        public int Puntos { get; set; }
        public int PuntosSemana { get; set; }
        public int? Puesto { get; set; }
        public int? PuestoSemana { get; set; }
        public int PreguntasAportadas { get; set; }
        public int Hoy { get; set; }
    }

    public class ConceptoPuntosModel
    {
        public string Concepto { get; set; }
        public string Texto { get; set; }
        public int Puntos { get; set; }
    }

    /// <summary>GET …/Marcador.</summary>
    public class MarcadorAsesorModel
    {
        public YoMarcadorModel Yo { get; set; }
        public List<PuestoMarcadorModel> Semana { get; set; } = new List<PuestoMarcadorModel>();
        public List<PuestoMarcadorModel> Total { get; set; } = new List<PuestoMarcadorModel>();
        public List<ConceptoPuntosModel> Conceptos { get; set; } = new List<ConceptoPuntosModel>();
        /// <summary>El lunes de la semana del marcador.</summary>
        public DateTime? DesdeSemana { get; set; }
    }

    /// <summary>Una de «Mis conversaciones» (GET …/Charlas).</summary>
    public class CharlaResumenModel
    {
        public Guid Charla { get; set; }
        public string Titulo { get; set; }
        public DateTime Fecha { get; set; }
        public int Mensajes { get; set; }
    }

    /// <summary>La valoración que ya hizo el usuario de un mensaje (al cargar una charla).</summary>
    public class MiValoracionModel : ValoracionAsesorModel
    {
    }

    public class MensajeCharlaModel
    {
        public int Mensaje { get; set; }
        public DateTime Fecha { get; set; }
        public string Pregunta { get; set; }
        public bool EsContinuacion { get; set; }
        public RespuestaAsesorModel Respuesta { get; set; }
        public MiValoracionModel MiValoracion { get; set; }
    }

    /// <summary>GET …/Charlas/{charla}.</summary>
    public class CharlaAsesorModel
    {
        public Guid Charla { get; set; }
        public List<MensajeCharlaModel> Mensajes { get; set; } = new List<MensajeCharlaModel>();
    }

    /// <summary>Un paso en vivo (evento «asesorPaso» de SignalR, punto 7 del contrato).</summary>
    public class PasoAsesorEnVivo
    {
        public string IdPeticion { get; set; }
        public string Paso { get; set; }
        public string Texto { get; set; }
    }
}

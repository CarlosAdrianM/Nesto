using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace Nesto.Modulos.Buscador.Models
{
    // ------------------------------------------------------------------------------------------------------------------
    // Asesor · Gestión (Carlos 18/12/26): lo que manda y recibe la API de la gestión del asesor y su juego (aportaciones →
    // criterio por votos, carta «Validar una propuesta», criterios del juego, retos, puntos y resumen). Contrato en el
    // ENCARGO_GESTION del front office (con el CAMBIO DE CARLOS de las 13:20, que manda) y en CONTRATO_GESTION_FINAL.md. La
    // supervisión, solo Dirección e Informática (EsGestor en GET …/Puede); la carta, todos los que juegan. Sin las tablas de
    // gestión, 503 BUSCADOR_ASESOR_GESTION_SIN_TABLAS.
    // ------------------------------------------------------------------------------------------------------------------

    /// <summary>Los estados de una propuesta de criterio (CAMBIO DE CARLOS 18/12/26: se acepta sola, por votos).</summary>
    public static class EstadosPropuesta
    {
        public const string SIN_REDACTAR = "SinRedactar";
        public const string EN_VOTACION = "EnVotacion";
        public const string ACEPTADA = "Aceptada";
        public const string RECHAZADA = "Rechazada";
        /// <summary>Solo para el filtro.</summary>
        public const string TODAS = "Todas";
    }

    /// <summary>El voto de un jugador a una propuesta.</summary>
    public static class VotosValidacion
    {
        public const string SI = "Si";
        public const string NO = "No";
        public const string NO_SE = "NoSe";
    }

    public static class SentidosCriterio
    {
        public const string RECOMENDAR = "recomendar";
        public const string EVITAR = "evitar";
    }

    public class ProductoCriterioModel
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        /// <summary>«recomendar» o «evitar».</summary>
        public string Sentido { get; set; }
    }

    /// <summary>Un producto de un criterio (en la carta trae además precio, foto, medida y disponible).</summary>
    public class ProductoCriterioDetalleModel : ProductoCriterioModel
    {
        public decimal? Precio { get; set; }
        public string UrlFoto { get; set; }
        public decimal? Tamano { get; set; }
        public string UnidadMedida { get; set; }
        public int? Disponible { get; set; }
    }

    /// <summary>El criterio redactado (el de una propuesta o el corregido a mano).</summary>
    public class CriterioNuevoModel
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Pregunta { get; set; }
        public string Texto { get; set; }
        public List<ProductoCriterioModel> Productos { get; set; } = new List<ProductoCriterioModel>();
        public bool Seguridad { get; set; }
    }

    /// <summary>El criterio tal como lo devuelve la API (con el aviso que redacta el modelo).</summary>
    public class CriterioRedactadoModel : CriterioNuevoModel
    {
        public string Aviso { get; set; }
    }

    // ---------------------------------------------------------------- La carta «Validar una propuesta» (todos los que juegan)

    /// <summary>Lo que respondió el asesor al mensaje de la propuesta.</summary>
    public class RespuestaPropuestaModel
    {
        public string Tipo { get; set; }
        public string Aviso { get; set; }
        /// <summary>La respuesta a una duda.</summary>
        public string Respuesta { get; set; }
        public List<ProductoAsesorModel> Opciones { get; set; } = new List<ProductoAsesorModel>();
    }

    /// <summary>El criterio de la carta: con los datos de la tarjeta de cada producto.</summary>
    public class CriterioCartaModel
    {
        public string Texto { get; set; }
        public List<ProductoCriterioDetalleModel> Productos { get; set; } = new List<ProductoCriterioDetalleModel>();
        public bool Seguridad { get; set; }
        public string Aviso { get; set; }
    }

    /// <summary>GET …/Validaciones/Siguiente: una propuesta de un compañero para votar (nunca dice de quién).</summary>
    public class ValidacionAsesorModel
    {
        /// <summary>El id de la propuesta.</summary>
        public int Propuesta { get; set; }
        /// <summary>La pregunta original.</summary>
        public string Pregunta { get; set; }
        /// <summary>Lo anterior de la charla si era una continuación (null si no).</summary>
        public string Antes { get; set; }
        public RespuestaPropuestaModel Respuesta { get; set; }
        /// <summary>
        /// La frase que se vota. La API la manda en «Afirmacion» (CartaValidacionAsesorDTO): sin este nombre no se leía y el
        /// recuadro de la carta salía vacío, sin frase que votar (incidencia 1757, Carlos 22/12/26).
        /// </summary>
        [JsonProperty("Afirmacion")]
        public CriterioCartaModel Criterio { get; set; }
        /// <summary>De qué nació: EchaEnFalta, NoEncaja, Recomendaria, FaltaPreguntar o Dano.</summary>
        public string Tipo { get; set; }
        // Si/No NO se leen: a quien vota no se le enseña cuántos han votado ni qué (Carlos 13:45)
        /// <summary>2 por votar + 3 si acierta.</summary>
        public int PuntosPosibles { get; set; }
        /// <summary>El texto de la API; la carta NO lo usa (siempre «¿Está de acuerdo con esta afirmación?»).</summary>
        public string Texto { get; set; }
    }

    /// <summary>POST …/Validaciones/{id}/Voto.</summary>
    public class VotoValidacionModel
    {
        public const string ORIGEN_TRIVIAL = "Trivial";

        public string Voto { get; set; }
        public string Motivo { get; set; }
        /// <summary>«Trivial» si se vota desde el trivial de la espera; null desde la carta.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Origen { get; set; }
    }

    /// <summary>
    /// El trivial de la espera (Carlos 18/12/26, 14:00): una afirmación para votar mientras el asesor prepara la respuesta. Con
    /// <see cref="Obligatorio"/>, la respuesta no se enseña hasta votar («No lo sé» siempre vale). Nunca dice si es de control.
    /// </summary>
    public class TrivialAsesorModel
    {
        /// <summary>La propuesta (se vota con POST …/Validaciones/{Id}/Voto).</summary>
        public int Id { get; set; }
        public string Afirmacion { get; set; }
        public bool Obligatorio { get; set; }
        /// <summary>
        /// Los productos que nombra la afirmación, para abrir su ficha (Carlos 18/12/26). Aditivo: una API anterior no lo manda y se
        /// queda vacío.
        /// </summary>
        public List<ProductoCriterioModel> Productos { get; set; } = new List<ProductoCriterioModel>();
    }

    public class RespuestaVotoModel
    {
        public int Propuesta { get; set; }
        /// <summary>EnVotacion, Aceptada o Rechazada tras su voto.</summary>
        public string Estado { get; set; }
        public int Si { get; set; }
        public int No { get; set; }
        public int NoSe { get; set; }
        public string CriterioClave { get; set; }
        /// <summary>La frase de la API («¡Gracias! Con su voto…»).</summary>
        public string Texto { get; set; }
        /// <summary>Lo ganado con esta llamada y el total (null sin el juego).</summary>
        public PuntosPreguntaModel Puntos { get; set; }
    }

    /// <summary>GET …/Validaciones/Pendientes/Cuantas.</summary>
    public class ValidacionesPendientesModel
    {
        public int Cuantas { get; set; }
    }

    // ---------------------------------------------------------------- Supervisión (Dirección e Informática)

    /// <summary>Lo que aportó un jugador y acabó en la propuesta (autor o coautor).</summary>
    public class AportacionPropuestaModel
    {
        public string Clave { get; set; }
        public string Usuario { get; set; }
        /// <summary>EchaEnFalta, NoEncaja, Recomendaria, FaltaPreguntar o Dano.</summary>
        public string Tipo { get; set; }
        public string Producto { get; set; }
        public string NombreProducto { get; set; }
        public string Texto { get; set; }
        public DateTime? Fecha { get; set; }
    }

    public class VotoPropuestaModel
    {
        public string Usuario { get; set; }
        public string Voto { get; set; }
        public string Motivo { get; set; }
        public DateTime? Fecha { get; set; }
        /// <summary>Es de la directora técnica (decide en el acto).</summary>
        public bool EsDirectoraTecnica { get; set; }
        /// <summary>Fiabilidad de quien vota (afirmaciones de control); null con menos de 5 contestadas.</summary>
        public FiabilidadVotanteModel Fiabilidad { get; set; }
    }

    /// <summary>Lo que acierta un votante en las afirmaciones de control (solo supervisión).</summary>
    public class FiabilidadVotanteModel
    {
        public int Contestadas { get; set; }
        public int Aciertos { get; set; }
        /// <summary>Sus votos cuentan (false = por debajo del mínimo de aciertos: se guardan pero no deciden).</summary>
        public bool Cuenta { get; set; } = true;
    }

    /// <summary>GET api/Buscador/Asesor/Votantes: la fiabilidad de cada votante.</summary>
    public class VotanteAsesorModel
    {
        public string Usuario { get; set; }
        public int Votos { get; set; }
        public int Contestadas { get; set; }
        public int Aciertos { get; set; }
        public decimal? Porcentaje { get; set; }
        public bool Cuenta { get; set; } = true;
    }

    /// <summary>Una propuesta de criterio con su estado y sus votos.</summary>
    public class PropuestaCriterioModel
    {
        public int Propuesta { get; set; }
        public string Estado { get; set; }
        public string Tipo { get; set; }
        /// <summary>Nacida de un «puede hacer daño», marcada o que toca salud.</summary>
        public bool Seguridad { get; set; }
        public int Mensaje { get; set; }
        public Guid? Charla { get; set; }
        public DateTime? FechaMensaje { get; set; }
        public string PreguntadoPor { get; set; }
        public string Pregunta { get; set; }
        public string Antes { get; set; }
        public string RespuestaResumen { get; set; }
        public CriterioRedactadoModel Criterio { get; set; }
        public List<AportacionPropuestaModel> Aportaciones { get; set; } = new List<AportacionPropuestaModel>();
        public List<string> Autores { get; set; } = new List<string>();
        public List<VotoPropuestaModel> Votos { get; set; } = new List<VotoPropuestaModel>();
        public int Si { get; set; }
        public int No { get; set; }
        public int NoSe { get; set; }
        /// <summary>Votos Sí que faltan para aceptarse sola (null si solo la decide la directora técnica o ya está decidida).</summary>
        public int? FaltanParaDecidir { get; set; }
        public bool SoloDirectoraTecnica { get; set; }
        public string CriterioClave { get; set; }
        public bool? CriterioActivo { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? Decidida { get; set; }
        /// <summary>«Votos», «DirectoraTecnica:usuario» o «Gestion:usuario».</summary>
        public string DecididaPor { get; set; }
        public string MotivoDecision { get; set; }
        public int Intentos { get; set; }
        /// <summary>Por qué sigue sin redactar.</summary>
        public string UltimoError { get; set; }
    }

    /// <summary>GET …/Propuestas.</summary>
    public class BandejaPropuestasModel
    {
        public int Total { get; set; }
        public int EnVotacion { get; set; }
        public int SinRedactar { get; set; }
        public int Seguridad { get; set; }
        public int Pagina { get; set; }
        public int Tamano { get; set; }
        public List<PropuestaCriterioModel> Filas { get; set; } = new List<PropuestaCriterioModel>();
    }

    /// <summary>POST …/Propuestas/{id}/Forzar: aceptar o rechazar como excepción, con motivo (y el criterio corregido si se quiere).</summary>
    public class ForzarPropuestaModel
    {
        public const string ACEPTAR = "Aceptar";
        public const string RECHAZAR = "Rechazar";

        /// <summary>«Aceptar» o «Rechazar».</summary>
        public string Decision { get; set; }
        public string Motivo { get; set; }
        public bool Ensayo { get; set; } = true;
        /// <summary>Null = el redactado tal cual.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public CriterioNuevoModel Criterio { get; set; }
    }

    public class PuntosDadosModel
    {
        public string Usuario { get; set; }
        public int Puntos { get; set; }
    }

    public class RespuestaForzarModel
    {
        public bool Ensayo { get; set; }
        public int Propuesta { get; set; }
        public string Estado { get; set; }
        public string CriterioClave { get; set; }
        public List<PuntosDadosModel> PuntosDados { get; set; } = new List<PuntosDadosModel>();
        public bool VectorCalculado { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
    }

    /// <summary>POST …/Propuestas/{id}/Redactar.</summary>
    public class RedactarPropuestaModel
    {
        public bool Ensayo { get; set; } = true;
    }

    public class RespuestaRedactarModel
    {
        public bool Ensayo { get; set; }
        public int Propuesta { get; set; }
        public CriterioRedactadoModel Criterio { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
    }

    /// <summary>GET …/Criterios?origen=Juego.</summary>
    public class CriterioJuegoModel
    {
        public string Clave { get; set; }
        public string Pregunta { get; set; }
        public string Texto { get; set; }
        public List<ProductoCriterioModel> Productos { get; set; } = new List<ProductoCriterioModel>();
        public bool Seguridad { get; set; }
        public bool Activo { get; set; }
        public List<string> Autores { get; set; } = new List<string>();
        /// <summary>«Votos», «DirectoraTecnica:usuario» o «Gestion:usuario».</summary>
        public string AceptadoPor { get; set; }
        public DateTime? Fecha { get; set; }
        public int? Propuesta { get; set; }
        public int? Mensaje { get; set; }
        public bool? TieneVector { get; set; }
        /// <summary>En cuántas respuestas ha entrado; null (no se sabe sin coste).</summary>
        public int? Usos { get; set; }
    }

    /// <summary>POST …/Criterios/{clave}/Activo.</summary>
    public class CambiarActivoCriterioModel
    {
        public bool Activo { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>PUT …/Criterios/{clave}: corregir un criterio del juego ya aceptado.</summary>
    public class CorregirCriterioModel : CriterioNuevoModel
    {
        public string Motivo { get; set; }
    }

    public class RespuestaCorregirCriterioModel
    {
        public string Clave { get; set; }
        public bool VectorCalculado { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
    }

    /// <summary>POST …/Aportaciones/Probar (se mantiene con el cambio de Carlos).</summary>
    public class ProbarMensajeModel
    {
        public int Mensaje { get; set; }
    }

    public class RespuestaProbarModel
    {
        public int Mensaje { get; set; }
        public RespuestaAsesorModel Antes { get; set; }
        public RespuestaAsesorModel Ahora { get; set; }
        public bool Cambia { get; set; }
        public List<string> Diferencias { get; set; } = new List<string>();
    }

    /// <summary>Un mensaje en la lista de GET …/Retos.</summary>
    public class RetoGestionModel
    {
        public int Mensaje { get; set; }
        public DateTime? Fecha { get; set; }
        public string Usuario { get; set; }
        public string Pregunta { get; set; }
        /// <summary>Cuántas opciones dio el asesor.</summary>
        public int Opciones { get; set; }
        public bool AptoPorRegla { get; set; }
        public string MotivoRegla { get; set; }
        /// <summary>La decisión a mano: true forzado, false retirado, null lo que diga la regla.</summary>
        public bool? AMano { get; set; }
        /// <summary>Lo que vale de verdad.</summary>
        public bool Apto { get; set; }
        public int Valoraciones { get; set; }
    }

    public class ListaRetosModel
    {
        public int Total { get; set; }
        public List<RetoGestionModel> Filas { get; set; } = new List<RetoGestionModel>();
    }

    /// <summary>POST …/Mensajes/{id}/Reto.</summary>
    public class DecisionRetoModel
    {
        public bool? Apto { get; set; }
    }

    public class RespuestaDecisionRetoModel
    {
        public int Mensaje { get; set; }
        public bool? Apto { get; set; }
        public bool AptoPorRegla { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>GET/PUT …/Juego/FueraDelMarcador (funciona sin las tablas de gestión).</summary>
    public class FueraDelMarcadorModel
    {
        public List<string> Usuarios { get; set; } = new List<string>();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Motivo { get; set; }
    }

    /// <summary>POST …/Puntos (ya existía).</summary>
    public class PuntosAManoModel
    {
        public const string CONCEPTO_AJUSTE = "Ajuste";
        public const string CONCEPTO_CRITERIO = "Criterio";

        public string Usuario { get; set; }
        public string Concepto { get; set; } = CONCEPTO_AJUSTE;
        public int? Puntos { get; set; }
        public int? Mensaje { get; set; }
        public string Motivo { get; set; }
        public bool Ensayo { get; set; } = true;
    }

    public class RespuestaPuntosAManoModel
    {
        public bool Ensayo { get; set; }
        public string Usuario { get; set; }
        public string Nombre { get; set; }
        public string Concepto { get; set; }
        public int Puntos { get; set; }
        public int? Mensaje { get; set; }
        public int TotalAntes { get; set; }
        public int TotalDespues { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>GET …/Gestion/Resumen: la cabecera de la pantalla (la semana, desde el lunes).</summary>
    public class ResumenGestionModel
    {
        public int PreguntasHoy { get; set; }
        public int PreguntasSemana { get; set; }
        public int Valoraciones { get; set; }
        public int Participantes { get; set; }
        public int PropuestasEnVotacion { get; set; }
        public int SinRedactar { get; set; }
        public int Seguridad { get; set; }
        public int AceptadasSolasSemana { get; set; }
        public int RechazadasSemana { get; set; }
        public int CriteriosDelJuego { get; set; }
        public int VotosSemana { get; set; }
        public decimal GastoHoyUsd { get; set; }
        public decimal GastoMesUsd { get; set; }
        public DateTime? DesdeSemana { get; set; }
    }
}

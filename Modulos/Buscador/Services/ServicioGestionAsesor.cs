using Nesto.Modulos.Buscador.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>
    /// Asesor · Gestión (Carlos 18/12/26): la API de la SUPERVISIÓN del asesor (solo Dirección e Informática). Las propuestas se
    /// aceptan solas por votos; aquí solo se ven y se toca lo excepcional. Los errores llegan como <see cref="AsesorApiException"/>;
    /// sin las tablas de gestión, 503 <see cref="AsesorApiException.CODIGO_GESTION_SIN_TABLAS"/>.
    /// </summary>
    public interface IServicioGestionAsesor
    {
        Task<ResumenGestionModel> Resumen();

        /// <summary>Cuántas respuestas a dudas están verificadas y cómo (30/12/26, solo lectura).</summary>
        Task<ResumenVerificacionesModel> ResumenVerificaciones();

        /// <summary>Las respuestas de un estado (por defecto, en revisión) con sus votos y motivos.</summary>
        Task<List<VerificacionModel>> Verificaciones(string estado);

        /// <summary>Las propuestas; <paramref name="soloSeguridad"/> = solo las de seguridad.</summary>
        Task<BandejaPropuestasModel> Propuestas(string estado, bool soloSeguridad, int pagina, int tamano);

        /// <summary>Aceptar o rechazar como excepción (con ensayo).</summary>
        Task<RespuestaForzarModel> Forzar(int propuesta, ForzarPropuestaModel forzar);

        /// <summary>
        /// «Volver a redactar» con el modelo (con <paramref name="ensayo"/>, sin guardar); 409 BUSCADOR_ASESOR_SIN_TEXTO_CRITERIO si no
        /// hay texto de instrucciones. Guardada, sigue en votación y conserva los votos.
        /// </summary>
        Task<RespuestaRedactarModel> Redactar(int propuesta, bool ensayo);

        /// <summary>Corregir un criterio del juego ya aceptado (PUT …/Criterios/{clave}, motivo obligatorio).</summary>
        Task<RespuestaCorregirCriterioModel> CorregirCriterio(string clave, CorregirCriterioModel corregir);

        Task<RespuestaProbarModel> Probar(int mensaje);

        Task<List<CriterioJuegoModel>> CriteriosDelJuego();

        Task CambiarActivo(string clave, CambiarActivoCriterioModel cambio);

        Task<ListaRetosModel> Retos(string estado, int pagina, int tamano);

        Task<RespuestaDecisionRetoModel> DecidirReto(int mensaje, bool? apto);

        Task<MarcadorAsesorModel> Marcador();

        Task<RespuestaPuntosAManoModel> Puntos(PuntosAManoModel puntos);

        Task<List<string>> FueraDelMarcador();

        Task<List<string>> GuardarFueraDelMarcador(IEnumerable<string> usuarios, string motivo);

        /// <summary>La fiabilidad de cada votante (afirmaciones de control). 404 = la API aún no lo tiene.</summary>
        Task<List<VotanteAsesorModel>> Votantes();
    }

    public partial class ServicioAsesor
    {
        public const string ORIGEN_JUEGO = "Juego";

        public static string RutaPropuestas(string estado, bool soloSeguridad, int pagina, int tamano)
        {
            var partes = new List<string>();
            if (!string.IsNullOrWhiteSpace(estado))
            {
                partes.Add("estado=" + Uri.EscapeDataString(estado.Trim()));
            }
            if (soloSeguridad)
            {
                partes.Add("seguridad=true");
            }
            partes.Add("pagina=" + Math.Max(1, pagina));
            partes.Add("tamano=" + Math.Max(1, tamano));
            return $"{RUTA}/Propuestas?" + string.Join("&", partes);
        }

        public static string RutaPropuesta(int propuesta, string accion) => $"{RUTA}/Propuestas/{propuesta}/{accion}";
        public static string RutaCriterio(string clave) => $"{RUTA}/Criterios/{Uri.EscapeDataString(clave?.Trim() ?? string.Empty)}";
        public static string RutaActivo(string clave) => RutaCriterio(clave) + "/Activo";
        public static string RutaRetos(string estado, int pagina, int tamano)
            => $"{RUTA}/Retos?estado={Uri.EscapeDataString(string.IsNullOrWhiteSpace(estado) ? "Todos" : estado.Trim())}&pagina={Math.Max(1, pagina)}&tamano={Math.Max(1, tamano)}";
        public static string RutaDecidirReto(int mensaje) => $"{RUTA}/Mensajes/{mensaje}/Reto";

        Task<ResumenGestionModel> IServicioGestionAsesor.Resumen()
            => Enviar<ResumenGestionModel>(HttpMethod.Get, $"{RUTA}/Gestion/Resumen", null);

        async Task<BandejaPropuestasModel> IServicioGestionAsesor.Propuestas(string estado, bool soloSeguridad, int pagina, int tamano)
            => await Enviar<BandejaPropuestasModel>(HttpMethod.Get, RutaPropuestas(estado, soloSeguridad, pagina, tamano), null).ConfigureAwait(false)
               ?? new BandejaPropuestasModel();

        Task<RespuestaForzarModel> IServicioGestionAsesor.Forzar(int propuesta, ForzarPropuestaModel forzar)
            => Enviar<RespuestaForzarModel>(HttpMethod.Post, RutaPropuesta(propuesta, "Forzar"), JsonConvert.SerializeObject(forzar));

        Task<RespuestaRedactarModel> IServicioGestionAsesor.Redactar(int propuesta, bool ensayo)
            => Enviar<RespuestaRedactarModel>(HttpMethod.Post, RutaPropuesta(propuesta, "Redactar"),
                JsonConvert.SerializeObject(new RedactarPropuestaModel { Ensayo = ensayo }), default, TIEMPO_PREGUNTAR);

        Task<RespuestaCorregirCriterioModel> IServicioGestionAsesor.CorregirCriterio(string clave, CorregirCriterioModel corregir)
            => Enviar<RespuestaCorregirCriterioModel>(HttpMethod.Put, RutaCriterio(clave), JsonConvert.SerializeObject(corregir));

        Task<RespuestaProbarModel> IServicioGestionAsesor.Probar(int mensaje)
            => Enviar<RespuestaProbarModel>(HttpMethod.Post, $"{RUTA}/Aportaciones/Probar",
                JsonConvert.SerializeObject(new ProbarMensajeModel { Mensaje = mensaje }), default, TIEMPO_PREGUNTAR);

        async Task<List<CriterioJuegoModel>> IServicioGestionAsesor.CriteriosDelJuego()
            => await Enviar<List<CriterioJuegoModel>>(HttpMethod.Get, $"{RUTA}/Criterios?origen={ORIGEN_JUEGO}", null).ConfigureAwait(false)
               ?? new List<CriterioJuegoModel>();

        Task IServicioGestionAsesor.CambiarActivo(string clave, CambiarActivoCriterioModel cambio)
            => Enviar<object>(HttpMethod.Post, RutaActivo(clave), JsonConvert.SerializeObject(cambio));

        async Task<ListaRetosModel> IServicioGestionAsesor.Retos(string estado, int pagina, int tamano)
            => await Enviar<ListaRetosModel>(HttpMethod.Get, RutaRetos(estado, pagina, tamano), null).ConfigureAwait(false)
               ?? new ListaRetosModel();

        Task<RespuestaDecisionRetoModel> IServicioGestionAsesor.DecidirReto(int mensaje, bool? apto)
            => Enviar<RespuestaDecisionRetoModel>(HttpMethod.Post, RutaDecidirReto(mensaje),
                JsonConvert.SerializeObject(new DecisionRetoModel { Apto = apto }));

        Task<MarcadorAsesorModel> IServicioGestionAsesor.Marcador() => Marcador();

        public static string RutaVerificaciones(string estado) => $"{RUTA}/Verificaciones/EnRevision"
            + (string.IsNullOrWhiteSpace(estado) ? string.Empty : "?estado=" + Uri.EscapeDataString(estado.Trim()));

        Task<ResumenVerificacionesModel> IServicioGestionAsesor.ResumenVerificaciones()
            => Enviar<ResumenVerificacionesModel>(HttpMethod.Get, $"{RUTA}/Verificaciones/Resumen", null);

        async Task<List<VerificacionModel>> IServicioGestionAsesor.Verificaciones(string estado)
            => await Enviar<List<VerificacionModel>>(HttpMethod.Get, RutaVerificaciones(estado), null).ConfigureAwait(false)
               ?? new List<VerificacionModel>();

        Task<RespuestaPuntosAManoModel> IServicioGestionAsesor.Puntos(PuntosAManoModel puntos)
            => Enviar<RespuestaPuntosAManoModel>(HttpMethod.Post, $"{RUTA}/Puntos", JsonConvert.SerializeObject(puntos));

        async Task<List<string>> IServicioGestionAsesor.FueraDelMarcador()
            => (await Enviar<FueraDelMarcadorModel>(HttpMethod.Get, $"{RUTA}/Juego/FueraDelMarcador", null).ConfigureAwait(false))?.Usuarios
               ?? new List<string>();

        async Task<List<VotanteAsesorModel>> IServicioGestionAsesor.Votantes()
            => await Enviar<List<VotanteAsesorModel>>(HttpMethod.Get, $"{RUTA}/Votantes", null).ConfigureAwait(false)
               ?? new List<VotanteAsesorModel>();

        async Task<List<string>> IServicioGestionAsesor.GuardarFueraDelMarcador(IEnumerable<string> usuarios, string motivo)
        {
            var lista = new List<string>(usuarios ?? Array.Empty<string>());
            FueraDelMarcadorModel guardado = await Enviar<FueraDelMarcadorModel>(HttpMethod.Put, $"{RUTA}/Juego/FueraDelMarcador",
                JsonConvert.SerializeObject(new FueraDelMarcadorModel { Usuarios = lista, Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim() }))
                .ConfigureAwait(false);
            return guardado?.Usuarios ?? lista;
        }
    }
}

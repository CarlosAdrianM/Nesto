using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.Services
{
    /// <summary>
    /// Un error de la API del asesor, con su estado HTTP, su código (<c>error.code</c> si lo trae) y el mensaje para el usuario
    /// (<see cref="ReglasPantallaAsesor.MensajeError"/>).
    /// </summary>
    public class AsesorApiException : Exception
    {
        public const string CODIGO_JUEGO_SIN_TABLAS = "BUSCADOR_ASESOR_JUEGO_SIN_TABLAS";
        /// <summary>Asesor · Gestión: falta el script de las tablas de gestión (aportaciones y criterios del juego).</summary>
        public const string CODIGO_GESTION_SIN_TABLAS = "BUSCADOR_ASESOR_GESTION_SIN_TABLAS";
        /// <summary>Asesor · Gestión: no está cargado el texto de instrucciones CRITERIO (el criterio se escribe a mano).</summary>
        public const string CODIGO_SIN_TEXTO_CRITERIO = "BUSCADOR_ASESOR_SIN_TEXTO_CRITERIO";
        /// <summary>Votar una propuesta ya aceptada o rechazada (o redactar una decidida).</summary>
        public const string CODIGO_PROPUESTA_DECIDIDA = "PROPUESTA_DECIDIDA";
        /// <summary>La propuesta aún no tiene texto.</summary>
        public const string CODIGO_PROPUESTA_SIN_REDACTAR = "PROPUESTA_SIN_REDACTAR";
        /// <summary>Forzar lo que ya es.</summary>
        public const string CODIGO_PROPUESTA_YA_DECIDIDA_ASI = "PROPUESTA_YA_DECIDIDA_ASI";
        /// <summary>El modelo ha fallado al redactar.</summary>
        public const string CODIGO_IA_NO_DISPONIBLE = "BUSCADOR_ASESOR_IA_NO_DISPONIBLE";
        /// <summary>Falta el script de las dudas técnicas para formadoras.</summary>
        public const string CODIGO_DUDAS_SIN_TABLAS = "BUSCADOR_ASESOR_DUDAS_SIN_TABLAS";
        public const string CODIGO_DUDA_YA_CONTESTADA = "DUDA_YA_CONTESTADA";
        /// <summary>Falta el script de la verificación de las respuestas a las dudas (30/12/26).</summary>
        public const string CODIGO_VERIFICACIONES_SIN_TABLAS = "BUSCADOR_ASESOR_VERIFICACIONES_SIN_TABLAS";

        public AsesorApiException(int estado, string codigo, string mensajeApi, Exception interna = null)
            : base(Models.ReglasPantallaAsesor.MensajeError(estado, codigo, mensajeApi), interna)
        {
            Estado = estado;
            Codigo = codigo;
            MensajeApi = mensajeApi;
        }

        /// <summary>El estado HTTP (0 si no se ha podido llegar al servidor).</summary>
        public int Estado { get; }

        public string Codigo { get; }

        /// <summary>El texto de la API tal cual (puede ser null).</summary>
        public string MensajeApi { get; }

        /// <summary>Lo del juego no está (sin sus tablas, o una API anterior que no tiene la ruta): se esconde, sin avisar.</summary>
        public bool JuegoNoDisponible => Codigo == CODIGO_JUEGO_SIN_TABLAS || Estado == 404 || Estado == 501;

        /// <summary>La API no tiene las tablas de gestión.</summary>
        public bool GestionSinTablas => Codigo == CODIGO_GESTION_SIN_TABLAS;

        /// <summary>Verificar respuestas no está (sin sus tablas, o una API anterior que no tiene la ruta).</summary>
        public bool VerificacionesNoDisponibles => Codigo == CODIGO_VERIFICACIONES_SIN_TABLAS || Estado == 404 || Estado == 501;
    }

    /// <summary>La API del asesor (api/Buscador/Asesor). Los errores llegan como <see cref="AsesorApiException"/>.</summary>
    public interface IServicioAsesor
    {
        /// <summary>Si este usuario puede usar el asesor. Cualquier error = null (se trata como «no»).</summary>
        Task<bool?> Puede();

        /// <summary>Si además gestiona el asesor (<c>EsGestor</c> de GET …/Puede, aditivo). Cualquier error o si no viene = false.</summary>
        Task<bool> EsGestor();

        Task<RespuestaAsesorModel> Preguntar(PreguntaAsesorModel pregunta, CancellationToken cancelacion = default);

        Task<RespuestaValoracionModel> Valorar(int mensaje, ValoracionAsesorModel valoracion);

        /// <summary>El reto de hoy (o el siguiente con <paramref name="otro"/>); null si no hay ninguno (204).</summary>
        Task<RetoAsesorModel> Reto(bool otro = false);

        Task<MarcadorAsesorModel> Marcador();

        Task<List<CharlaResumenModel>> Charlas(int pagina = 1, int tamano = 30);

        Task<CharlaAsesorModel> Charla(Guid charla);

        /// <summary>
        /// La carta «Validar una propuesta» (CAMBIO DE CARLOS 18/12/26): la siguiente propuesta de un compañero que puede votar (o otra
        /// con <paramref name="otra"/>); null si no hay ninguna (204).
        /// </summary>
        Task<ValidacionAsesorModel> SiguienteValidacion(bool otra = false);

        Task<RespuestaVotoModel> Votar(int propuesta, VotoValidacionModel voto);

        /// <summary>Cuántas propuestas puede validar (para la pantalla principal). Cualquier error = null (no se enseña).</summary>
        Task<int?> ValidacionesPendientes();

        /// <summary>
        /// El trivial de la espera de esa pregunta (se pide a la vez que se pregunta). Null si no toca (204) o si falla: nunca lanza ni
        /// retrasa la respuesta.
        /// </summary>
        Task<TrivialAsesorModel> Trivial(string idPeticion);

        /// <summary>Llegó la respuesta y no votó el trivial. Nunca lanza.</summary>
        Task SaltarTrivial(int propuesta);

        /// <summary>Si es formadora y cuántas dudas técnicas tiene (29/12/26). Cualquier error = null (no se enseña la carta).</summary>
        Task<SoyFormadoraModel> SoyFormadora();

        /// <summary>Las dudas técnicas que esperan su respuesta (403 si no es formadora).</summary>
        Task<List<DudaTecnicaModel>> DudasPendientes();

        /// <summary>
        /// Cuántas dudas técnicas esperan su respuesta, cada vez que se leen (al arrancar, al entrar en el asesor y tras contestar una). 0 si no
        /// es formadora. No salta si la lectura falla. Puede llegar en un hilo de fondo.
        /// </summary>
        event EventHandler<int> DudasPendientesLeidas;

        Task<ResultadoRespuestaDudaModel> ContestarDuda(int duda, PeticionRespuestaDudaModel respuesta);

        /// <summary>Sus últimos apuntes del libro de puntos, con los negativos y su motivo. Cualquier error = null (no se enseñan).</summary>
        Task<List<ApuntePuntosModel>> MisApuntes();

        /// <summary>
        /// Preguntas de ejemplo para el texto de fondo de la barra (30/12/26). Cualquier error (API sin publicar, 403…) = lista vacía.
        /// </summary>
        Task<IReadOnlyList<string>> Ejemplos(int maximo);

        /// <summary>
        /// La siguiente respuesta a una duda por verificar (Carlos 30/12/26). Con <paramref name="mezcla"/>, null si ahora toca un reto. Con
        /// <paramref name="salvo"/>, otra distinta sin descartar esa. Null si no hay ninguna o CUALQUIER error: se sigue con los retos.
        /// </summary>
        Task<CartaVerificacionModel> SiguienteVerificacion(bool mezcla, int? salvo = null);

        Task<RespuestaVerificacionModel> VotarVerificacion(int mensaje, VotoVerificacionModel voto);

        /// <summary>
        /// Las respuestas en revisión, para las formadoras (también las ven en Gestión Dirección e Informática). Cualquier error (403, 404,
        /// 503…) = null: no se enseña la entrada.
        /// </summary>
        Task<List<VerificacionModel>> RespuestasEnRevision();
    }

    public partial class ServicioAsesor : IServicioAsesor, IServicioGestionAsesor
    {
        public const string RUTA = "Buscador/Asesor";
        /// <summary>Preguntar tarda 5-10 s; con margen, sin que se quede colgado para siempre.</summary>
        public static readonly TimeSpan TIEMPO_PREGUNTAR = TimeSpan.FromSeconds(90);

        private readonly IClienteApiFactory _fabrica;

        public ServicioAsesor(IClienteApiFactory fabrica)
        {
            _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        }

        public static string RutaValoracion(int mensaje) => $"{RUTA}/Mensajes/{mensaje}/Valoracion";
        public static string RutaReto(bool otro) => otro ? $"{RUTA}/Reto?otro=true" : $"{RUTA}/Reto";
        public static string RutaCharlas(int pagina, int tamano) => $"{RUTA}/Charlas?pagina={pagina}&tamano={tamano}";
        public static string RutaCharla(Guid charla) => $"{RUTA}/Charlas/{charla}";

        public async Task<bool?> Puede()
        {
            try
            {
                PuedeAsesorModel puede = await Enviar<PuedeAsesorModel>(HttpMethod.Get, $"{RUTA}/Puede", null).ConfigureAwait(false);
                return puede?.Puede;
            }
            catch (Exception)
            {
                return null; // ante la duda, la pantalla de siempre
            }
        }

        public async Task<bool> EsGestor()
        {
            try
            {
                PuedeAsesorModel puede = await Enviar<PuedeAsesorModel>(HttpMethod.Get, $"{RUTA}/Puede", null).ConfigureAwait(false);
                return puede?.Puede == true && puede.EsGestor == true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public Task<RespuestaAsesorModel> Preguntar(PreguntaAsesorModel pregunta, CancellationToken cancelacion = default)
            => Enviar<RespuestaAsesorModel>(HttpMethod.Post, $"{RUTA}/Preguntar", JsonConvert.SerializeObject(pregunta), cancelacion, TIEMPO_PREGUNTAR);

        public async Task<RespuestaValoracionModel> Valorar(int mensaje, ValoracionAsesorModel valoracion)
            => await Enviar<RespuestaValoracionModel>(HttpMethod.Post, RutaValoracion(mensaje), JsonConvert.SerializeObject(valoracion)).ConfigureAwait(false)
               ?? new RespuestaValoracionModel { Mensaje = mensaje };

        public Task<RetoAsesorModel> Reto(bool otro = false) => Enviar<RetoAsesorModel>(HttpMethod.Get, RutaReto(otro), null);

        public Task<MarcadorAsesorModel> Marcador() => Enviar<MarcadorAsesorModel>(HttpMethod.Get, $"{RUTA}/Marcador", null);

        public async Task<List<CharlaResumenModel>> Charlas(int pagina = 1, int tamano = 30)
            => await Enviar<List<CharlaResumenModel>>(HttpMethod.Get, RutaCharlas(pagina, tamano), null).ConfigureAwait(false)
               ?? new List<CharlaResumenModel>();

        public Task<CharlaAsesorModel> Charla(Guid charla) => Enviar<CharlaAsesorModel>(HttpMethod.Get, RutaCharla(charla), null);

        public static string RutaSiguienteValidacion(bool otra) => otra ? $"{RUTA}/Validaciones/Siguiente?otra=true" : $"{RUTA}/Validaciones/Siguiente";
        public static string RutaVoto(int propuesta) => $"{RUTA}/Validaciones/{propuesta}/Voto";

        public Task<ValidacionAsesorModel> SiguienteValidacion(bool otra = false)
            => Enviar<ValidacionAsesorModel>(HttpMethod.Get, RutaSiguienteValidacion(otra), null);

        public Task<RespuestaVotoModel> Votar(int propuesta, VotoValidacionModel voto)
            => Enviar<RespuestaVotoModel>(HttpMethod.Post, RutaVoto(propuesta), JsonConvert.SerializeObject(voto));

        public static string RutaTrivial(string idPeticion) => $"{RUTA}/Trivial?idPeticion={Uri.EscapeDataString(idPeticion ?? string.Empty)}";
        public static string RutaSaltar(int propuesta) => $"{RUTA}/Validaciones/{propuesta}/Saltar";

        public async Task<TrivialAsesorModel> Trivial(string idPeticion)
        {
            try
            {
                TrivialAsesorModel trivial = await Enviar<TrivialAsesorModel>(HttpMethod.Get, RutaTrivial(idPeticion), null,
                    tiempo: TimeSpan.FromSeconds(4)).ConfigureAwait(false);
                return trivial == null || trivial.Id <= 0 || string.IsNullOrWhiteSpace(trivial.Afirmacion) ? null : trivial;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task SaltarTrivial(int propuesta)
        {
            try
            {
                _ = await Enviar<object>(HttpMethod.Post, RutaSaltar(propuesta), "{}").ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Saltar es informativo: nunca molesta
            }
        }

        public async Task<int?> ValidacionesPendientes()
        {
            try
            {
                ValidacionesPendientesModel cuantas = await Enviar<ValidacionesPendientesModel>(HttpMethod.Get,
                    $"{RUTA}/Validaciones/Pendientes/Cuantas", null).ConfigureAwait(false);
                return cuantas?.Cuantas;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string RutaRespuestaDuda(int duda) => $"{RUTA}/Dudas/{duda}/Respuesta";

        public async Task<SoyFormadoraModel> SoyFormadora()
        {
            try
            {
                SoyFormadoraModel soy = await Enviar<SoyFormadoraModel>(HttpMethod.Get, $"{RUTA}/Dudas/SoyFormadora", null).ConfigureAwait(false);
                if (soy != null)
                {
                    AvisarDudasLeidas(soy.EsFormadora ? soy.Pendientes : 0);
                }
                return soy;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<List<DudaTecnicaModel>> DudasPendientes()
        {
            List<DudaTecnicaModel> dudas = await Enviar<List<DudaTecnicaModel>>(HttpMethod.Get, $"{RUTA}/Dudas/Pendientes", null).ConfigureAwait(false)
                ?? new List<DudaTecnicaModel>();
            AvisarDudasLeidas(dudas.Count);
            return dudas;
        }

        public event EventHandler<int> DudasPendientesLeidas;

        private void AvisarDudasLeidas(int cuantas)
        {
            try
            {
                DudasPendientesLeidas?.Invoke(this, cuantas);
            }
            catch (Exception)
            {
                // Quien escucha (el globo de la campana) nunca rompe el asesor
            }
        }

        public Task<ResultadoRespuestaDudaModel> ContestarDuda(int duda, PeticionRespuestaDudaModel respuesta)
            => Enviar<ResultadoRespuestaDudaModel>(HttpMethod.Post, RutaRespuestaDuda(duda), JsonConvert.SerializeObject(respuesta));

        public async Task<List<ApuntePuntosModel>> MisApuntes()
        {
            try
            {
                return await Enviar<List<ApuntePuntosModel>>(HttpMethod.Get, $"{RUTA}/Puntos/Mios", null).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string RutaEjemplos(int maximo) => $"{RUTA}/Ejemplos?maximo={maximo}";

        public async Task<IReadOnlyList<string>> Ejemplos(int maximo)
        {
            try
            {
                EjemplosAsesorModel respuesta = await Enviar<EjemplosAsesorModel>(HttpMethod.Get, RutaEjemplos(maximo), null).ConfigureAwait(false);
                return respuesta?.Ejemplos ?? new List<string>();
            }
            catch (Exception)
            {
                return new List<string>(); // sin ejemplos, el texto de fondo se queda fijo
            }
        }

        public static string RutaSiguienteVerificacion(bool mezcla, int? salvo)
        {
            var filtros = new List<string>();
            if (mezcla)
            {
                filtros.Add("mezcla=true");
            }
            if (salvo > 0)
            {
                filtros.Add($"salvo={salvo}");
            }
            return $"{RUTA}/Verificaciones/Siguiente" + (filtros.Count == 0 ? string.Empty : "?" + string.Join("&", filtros));
        }

        public static string RutaVotarVerificacion(int mensaje) => $"{RUTA}/Verificaciones/{mensaje}/Votar";

        public async Task<CartaVerificacionModel> SiguienteVerificacion(bool mezcla, int? salvo = null)
        {
            try
            {
                // Con el tiempo justo y sin reintentos: va delante de cada reto y no puede retrasarlo
                CartaVerificacionModel carta = await Enviar<CartaVerificacionModel>(HttpMethod.Get, RutaSiguienteVerificacion(mezcla, salvo), null,
                    tiempo: TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                return ReglasVerificacion.EsValida(carta) ? carta : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<List<VerificacionModel>> RespuestasEnRevision()
        {
            try
            {
                return await ((IServicioGestionAsesor)this).Verificaciones(null).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public Task<RespuestaVerificacionModel> VotarVerificacion(int mensaje, VotoVerificacionModel voto)
            => Enviar<RespuestaVerificacionModel>(HttpMethod.Post, RutaVotarVerificacion(mensaje), JsonConvert.SerializeObject(voto));

        /// <summary>
        /// PURA. El error de una respuesta: el <c>error.code</c>/<c>error.message</c> de la API, o su <c>Message</c>, o la cadena JSON
        /// del 403/404, o el cuerpo si es texto corto.
        /// </summary>
        public static AsesorApiException Error(int estado, string cuerpo)
        {
            string codigo = null;
            string mensaje = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(cuerpo))
                {
                    JToken token = JToken.Parse(cuerpo);
                    if (token is JObject objeto)
                    {
                        if (objeto.GetValue("error", StringComparison.OrdinalIgnoreCase) is JObject error)
                        {
                            codigo = (string)error.GetValue("code", StringComparison.OrdinalIgnoreCase);
                            mensaje = (string)error.GetValue("message", StringComparison.OrdinalIgnoreCase);
                        }
                        mensaje ??= (string)objeto.GetValue("Message", StringComparison.OrdinalIgnoreCase)
                                    ?? (string)objeto.GetValue("Mensaje", StringComparison.OrdinalIgnoreCase);
                        codigo ??= (string)objeto.GetValue("Codigo", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (token.Type == JTokenType.String)
                    {
                        mensaje = (string)token;
                    }
                }
            }
            catch (JsonException)
            {
                string texto = cuerpo?.Trim();
                if (!string.IsNullOrEmpty(texto) && texto.Length <= 300 && !texto.StartsWith("<", StringComparison.Ordinal))
                {
                    mensaje = texto;
                }
            }
            return new AsesorApiException(estado, codigo, string.IsNullOrWhiteSpace(mensaje) ? null : mensaje.Trim());
        }

        private async Task<T> Enviar<T>(HttpMethod metodo, string ruta, string cuerpoJson, CancellationToken cancelacion = default,
            TimeSpan? tiempo = null) where T : class
        {
            try
            {
                using (HttpClient client = tiempo.HasValue ? _fabrica.CrearSinReintentos(tiempo.Value) : _fabrica.Crear())
                using (var peticion = new HttpRequestMessage(metodo, ruta))
                {
                    if (cuerpoJson != null)
                    {
                        peticion.Content = new StringContent(cuerpoJson, Encoding.UTF8, "application/json");
                    }
                    using (HttpResponseMessage respuesta = await client.SendAsync(peticion, cancelacion).ConfigureAwait(false))
                    {
                        if (respuesta.StatusCode == HttpStatusCode.NoContent)
                        {
                            return null;
                        }
                        string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!respuesta.IsSuccessStatusCode)
                        {
                            throw Error((int)respuesta.StatusCode, cuerpo);
                        }
                        return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
                    }
                }
            }
            catch (AsesorApiException)
            {
                throw;
            }
            catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
            {
                throw new AsesorApiException(0, null, null, ex);
            }
        }
    }
}

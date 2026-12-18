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
    }

    /// <summary>La API del asesor (api/Buscador/Asesor). Los errores llegan como <see cref="AsesorApiException"/>.</summary>
    public interface IServicioAsesor
    {
        /// <summary>Si este usuario puede usar el asesor. Cualquier error = null (se trata como «no»).</summary>
        Task<bool?> Puede();

        Task<RespuestaAsesorModel> Preguntar(PreguntaAsesorModel pregunta, CancellationToken cancelacion = default);

        Task<RespuestaValoracionModel> Valorar(int mensaje, ValoracionAsesorModel valoracion);

        /// <summary>El reto de hoy (o el siguiente con <paramref name="otro"/>); null si no hay ninguno (204).</summary>
        Task<RetoAsesorModel> Reto(bool otro = false);

        Task<MarcadorAsesorModel> Marcador();

        Task<List<CharlaResumenModel>> Charlas(int pagina = 1, int tamano = 30);

        Task<CharlaAsesorModel> Charla(Guid charla);
    }

    public class ServicioAsesor : IServicioAsesor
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

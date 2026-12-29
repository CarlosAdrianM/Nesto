using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// El núcleo común de los adjuntos que se guardan en la API (Carlos 10/12/26): bajar, subir (multipart, un campo «fichero» por cada
    /// uno y, si hacen falta, campos de texto) y borrar, cada uno con la dirección relativa que diga quien lo usa (Novedades,
    /// documentos de proveedor…). Usa IClienteApiFactory para que el HttpClient lleve el JWT. Lanza con el mensaje de la API.
    /// Nesto nunca va al almacenamiento: siempre por la API.
    /// </summary>
    public class ServicioAdjuntosApi
    {
        /// <summary>Mismo tope que la API: se avisa antes de subir.</summary>
        public const long TAMANO_MAXIMO = 10 * 1024 * 1024;
        public const string CAMPO_FICHERO = "fichero";

        private static readonly Dictionary<string, string> TiposPorExtension = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".pdf", "application/pdf" },
            { ".png", "image/png" },
            { ".jpg", "image/jpeg" },
            { ".jpeg", "image/jpeg" },
            { ".gif", "image/gif" },
            { ".webp", "image/webp" }
        };

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioAdjuntosApi(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        /// <summary>El Content-Type de un fichero que se puede adjuntar, o null si su extensión no se admite.</summary>
        public static string TipoDeFichero(string ruta)
        {
            string extension = Path.GetExtension(ruta ?? string.Empty);
            return TiposPorExtension.TryGetValue(extension, out string tipo) ? tipo : null;
        }

        /// <summary>Lanza con un mensaje de usted si algún fichero no se admite o pasa del tope.</summary>
        public static void Validar(IEnumerable<string> rutas)
        {
            foreach (string ruta in rutas ?? Enumerable.Empty<string>())
            {
                if (TipoDeFichero(ruta) == null)
                {
                    throw new InvalidOperationException($"«{Path.GetFileName(ruta)}» no se puede adjuntar: solo PDF e imágenes (png, jpg, gif, webp).");
                }
                if (new FileInfo(ruta).Length > TAMANO_MAXIMO)
                {
                    throw new InvalidOperationException($"«{Path.GetFileName(ruta)}» pasa de 10 MB: no se puede adjuntar.");
                }
            }
        }

        /// <summary>GET de un JSON.</summary>
        public async Task<T> Leer<T>(string url, string accion)
        {
            using (var client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, accion).ConfigureAwait(false));
                }
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return string.IsNullOrWhiteSpace(json) ? default : JsonConvert.DeserializeObject<T>(json);
            }
        }

        public async Task<byte[]> Descargar(string url, string accion = "descargar el adjunto")
        {
            using (var client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, accion).ConfigureAwait(false));
                }
                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }

        /// <summary>POST multipart: un campo «fichero» por cada ruta y los <paramref name="campos"/> de texto que vengan (los vacíos no se mandan).</summary>
        public async Task<List<T>> Subir<T>(string url, IEnumerable<string> rutasFicheros, IDictionary<string, string> campos = null,
            string accion = "subir el adjunto")
        {
            List<string> rutas = (rutasFicheros ?? Enumerable.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
            if (rutas.Count == 0)
            {
                return new List<T>();
            }
            string json = await Enviar(url, rutas, campos, accion).ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<T>>(string.IsNullOrWhiteSpace(json) ? "[]" : json) ?? new List<T>();
        }

        /// <summary>POST multipart de UN fichero a una dirección que contesta con un objeto (no con la lista de los subidos).</summary>
        public async Task<T> SubirUno<T>(string url, string ruta, string accion = "subir el adjunto")
        {
            string json = await Enviar(url, new List<string> { ruta }, null, accion).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(json) ? default : JsonConvert.DeserializeObject<T>(json);
        }

        private async Task<string> Enviar(string url, List<string> rutas, IDictionary<string, string> campos, string accion)
        {
            Validar(rutas);
            using (var client = _clienteApiFactory.Crear())
            using (var contenido = new MultipartFormDataContent())
            {
                foreach (string ruta in rutas)
                {
                    var fichero = new ByteArrayContent(File.ReadAllBytes(ruta));
                    fichero.Headers.ContentType = new MediaTypeHeaderValue(TipoDeFichero(ruta));
                    contenido.Add(fichero, CAMPO_FICHERO, Path.GetFileName(ruta));
                }
                foreach (KeyValuePair<string, string> campo in campos ?? new Dictionary<string, string>())
                {
                    if (!string.IsNullOrWhiteSpace(campo.Key) && !string.IsNullOrWhiteSpace(campo.Value))
                    {
                        contenido.Add(new StringContent(campo.Value.Trim()), campo.Key);
                    }
                }
                HttpResponseMessage response = await client.PostAsync(url, contenido).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, accion).ConfigureAwait(false));
                }
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        public async Task Borrar(string url, string accion = "borrar el adjunto")
        {
            using (var client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.DeleteAsync(url).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, accion).ConfigureAwait(false));
                }
            }
        }

        /// <summary>
        /// «No se pudo {acción}: {motivo}». El motivo: el «Mensaje» de las respuestas { Codigo, Mensaje } de la API y, si no lo hay, lo que
        /// entiende HttpErrorHelper (como en Novedades).
        /// </summary>
        public static async Task<string> MensajeDeError(HttpResponseMessage response, string accion)
        {
            string contenido = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(contenido))
            {
                try
                {
                    JObject json = JObject.Parse(contenido);
                    string mensaje = json["Mensaje"]?.ToString() ?? json["mensaje"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(mensaje))
                    {
                        return $"No se pudo {accion}: {mensaje}";
                    }
                }
                catch (Exception)
                {
                    // no es un objeto JSON: lo trata NovedadesService
                }
            }
            return await NovedadesService.MensajeDeError(response, accion).ConfigureAwait(false);
        }
    }
}

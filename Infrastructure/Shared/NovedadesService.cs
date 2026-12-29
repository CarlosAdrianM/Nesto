using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// Nesto#372: lee el changelog de usuario de GET api/Novedades.
    /// Usa IClienteApiFactory (Nesto#369) para que el HttpClient adjunte el JWT.
    /// </summary>
    public class NovedadesService : INovedadesService
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public NovedadesService(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public Task<List<NovedadUsuario>> ObtenerNovedades(string desdeVersion = null)
            => LeerNovedades(string.IsNullOrEmpty(desdeVersion)
                ? "Novedades"
                : $"Novedades?desdeVersion={Uri.EscapeDataString(desdeVersion)}");

        public async Task<List<NovedadUsuario>> ObtenerNovedadesDesdeId(int desdeId)
        {
            string url = $"Novedades?ambitos={Uri.EscapeDataString(AmbitosNovedades.AVISO_ARRANQUE_NESTO)}&desdeId={Math.Max(desdeId, 0)}";
            try
            {
                using (var client = _clienteApiFactory.Crear())
                {
                    HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        Debug.WriteLine($"[NovedadesService] Error HTTP: {response.StatusCode}");
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return JsonConvert.DeserializeObject<List<NovedadUsuario>>(json) ?? new List<NovedadUsuario>();
                }
            }
            catch (Exception ex)
            {
                // Nunca rompe el arranque; null = no se sabe qué hay
                Debug.WriteLine($"[NovedadesService] Error: {ex.Message}");
                return null;
            }
        }

        // Sugerencia 551: sin ?todas=true la API solo manda las de los perfiles del usuario.
        public Task<List<NovedadUsuario>> ObtenerTodasLasNovedades() => LeerNovedades("Novedades?todas=true");

        public async Task<PerfilesUsuarioNovedades> LeerMisPerfiles()
        {
            string json = await Enviar(HttpMethod.Get, "Novedades/MisPerfiles", null, "saber tus perfiles de novedades").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<PerfilesUsuarioNovedades>(json ?? "null");
        }

        public async Task CambiarPerfiles(int novedadId, IEnumerable<string> perfiles)
        {
            var cuerpo = new { Perfiles = (perfiles ?? new string[0]).ToList() };
            await Enviar(HttpMethod.Put, $"Novedades/{novedadId}/Perfiles", cuerpo, "guardar a quién afecta la novedad").ConfigureAwait(false);
        }

        private async Task<List<NovedadUsuario>> LeerNovedades(string url)
        {
            try
            {
                using (var client = _clienteApiFactory.Crear())
                {
                    var response = await client.GetAsync(url);
                    if (!response.IsSuccessStatusCode)
                    {
                        Debug.WriteLine($"[NovedadesService] Error HTTP: {response.StatusCode}");
                        return new List<NovedadUsuario>();
                    }

                    var json = await response.Content.ReadAsStringAsync();
                    return JsonConvert.DeserializeObject<List<NovedadUsuario>>(json) ?? new List<NovedadUsuario>();
                }
            }
            catch (Exception ex)
            {
                // Las novedades nunca deben bloquear ni romper el arranque de Nesto
                Debug.WriteLine($"[NovedadesService] Error: {ex.Message}");
                return new List<NovedadUsuario>();
            }
        }

        // ---- NestoAPI#520: feedback (votos y comentarios) ----

        public async Task VotarNovedad(int novedadId, short voto)
        {
            await Enviar(HttpMethod.Put, $"Novedades/{novedadId}/Voto", new { Voto = voto }, "guardar el voto").ConfigureAwait(false);
        }

        public async Task<List<ComentarioNovedad>> LeerComentarios(int novedadId)
        {
            string json = await Enviar(HttpMethod.Get, $"Novedades/{novedadId}/Comentarios", null, "leer los comentarios").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<ComentarioNovedad>>(json ?? "[]") ?? new List<ComentarioNovedad>();
        }

        public async Task<ComentarioNovedad> Comentar(int novedadId, string texto, IReadOnlyList<byte[]> capturasPng)
        {
            string json = await Enviar(HttpMethod.Post, $"Novedades/{novedadId}/Comentarios", CuerpoConCapturas(texto, capturasPng), "publicar el comentario").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<ComentarioNovedad>(json);
        }

        public Task<byte[]> LeerImagenComentario(int comentarioId)
            => LeerImagen($"Novedades/Comentarios/{comentarioId}/Imagen");

        public Task<byte[]> LeerCaptura(int capturaId)
            => LeerImagen($"Novedades/Capturas/{capturaId}");

        public async Task BorrarComentario(int comentarioId)
        {
            await Enviar(HttpMethod.Delete, $"Novedades/Comentarios/{comentarioId}", null, "borrar el comentario").ConfigureAwait(false);
        }

        // ---- NestoAPI#526/#527: sugerencias y buscador. Sin ámbito: la API entiende que es el escritorio. ----

        public async Task<List<NovedadUsuario>> LeerSugerencias()
        {
            string json = await Enviar(HttpMethod.Get, "Novedades/Sugerencias", null, "leer las sugerencias").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<NovedadUsuario>>(json ?? "[]") ?? new List<NovedadUsuario>();
        }

        public async Task<NovedadUsuario> Sugerir(string texto, IReadOnlyList<byte[]> capturasPng)
        {
            string json = await Enviar(HttpMethod.Post, "Novedades/Sugerencias", CuerpoConCapturas(texto, capturasPng), "enviar la sugerencia").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<NovedadUsuario>(json);
        }

        public Task<NovedadUsuario> SugerirPrivada(string texto, IReadOnlyList<byte[]> capturasPng)
            => SugerirPrivadaConInvitados(texto, capturasPng, null);

        public async Task<NovedadUsuario> SugerirPrivadaConInvitados(string texto, IReadOnlyList<byte[]> capturasPng, IReadOnlyList<string> invitados)
        {
            // Nesto#532 (NestoAPI#650): el mismo POST con "Privada": true
            List<string> capturas = CapturasEnBase64(capturasPng);
            var cuerpo = new
            {
                Texto = texto,
                ImagenBase64 = capturas?[0],
                ImagenTipo = capturas == null ? null : "image/png",
                ImagenesBase64 = capturas,
                VersionCliente = VersionNesto(),
                Privada = true,
                Invitados = invitados // NestoAPI#936
            };
            string json = await Enviar(HttpMethod.Post, "Novedades/Sugerencias", cuerpo, "enviar la sugerencia").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<NovedadUsuario>(json);
        }

        public async Task<List<Mencionable>> LeerInvitables(string ambito)
        {
            string url = "Novedades/Invitables" + (string.IsNullOrWhiteSpace(ambito) ? string.Empty : $"?ambito={Uri.EscapeDataString(ambito.Trim())}");
            using (var client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // Una API anterior a NestoAPI#936: todavía no se puede invitar
                    return new List<Mencionable>();
                }
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, "leer a quién puede invitar").ConfigureAwait(false));
                }
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                return JsonConvert.DeserializeObject<List<Mencionable>>(json ?? "[]") ?? new List<Mencionable>();
            }
        }

        public async Task<List<Mencionable>> CambiarInvitados(int novedadId, IReadOnlyList<string> claves)
        {
            string json = await Enviar(HttpMethod.Put, $"Novedades/{novedadId}/Invitados", new { Invitados = claves ?? new List<string>() },
                "cambiar los invitados").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<Mencionable>>(json ?? "[]") ?? new List<Mencionable>();
        }

        public async Task<NovedadUsuario> AvisarAlgoNoFunciona(string texto, IReadOnlyList<byte[]> capturasPng, string pantalla)
        {
            // NestoAPI#558: el mismo POST que las sugerencias, marcado como incidencia y con la pantalla abierta
            List<string> capturas = CapturasEnBase64(capturasPng);
            var cuerpo = new
            {
                Texto = texto,
                ImagenBase64 = capturas?[0],
                ImagenTipo = capturas == null ? null : "image/png",
                ImagenesBase64 = capturas,
                VersionCliente = VersionNesto(),
                EsIncidencia = true,
                Pantalla = string.IsNullOrWhiteSpace(pantalla) ? null : pantalla.Trim()
            };
            string json = await Enviar(HttpMethod.Post, "Novedades/Sugerencias", cuerpo, "enviar el aviso").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<NovedadUsuario>(json);
        }

        public Task<byte[]> LeerImagenNovedad(int novedadId)
            => LeerImagen($"Novedades/{novedadId}/Imagen");

        public async Task<List<NovedadUsuario>> Buscar(string texto)
        {
            string url = $"Novedades/Buscar?texto={Uri.EscapeDataString(texto ?? string.Empty)}";
            string json = await Enviar(HttpMethod.Get, url, null, "buscar").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<NovedadUsuario>>(json ?? "[]") ?? new List<NovedadUsuario>();
        }

        // ---- Nesto#491 (NestoAPI#537): a quién se puede mencionar. Sin ámbito: los usuarios de Nesto. ----

        public async Task<List<Mencionable>> LeerMencionables()
        {
            string json = await Enviar(HttpMethod.Get, "Novedades/Mencionables", null, "leer a quién se puede mencionar").ConfigureAwait(false);
            return JsonConvert.DeserializeObject<List<Mencionable>>(json ?? "[]") ?? new List<Mencionable>();
        }

        public async Task<NovedadUsuario> LeerPorId(int novedadId)
        {
            try
            {
                using (var client = _clienteApiFactory.Crear())
                {
                    HttpResponseMessage response = await client.GetAsync($"Novedades/{novedadId}").ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        // 404 = no existe o no se puede ver; una API anterior a NestoAPI#822 también da 404
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    NovedadUsuario novedad = JsonConvert.DeserializeObject<NovedadUsuario>(json ?? "null");
                    return novedad != null && novedad.Id == novedadId ? novedad : null;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NovedadesService] Novedad {novedadId}: {ex.Message}");
                return null;
            }
        }

        // Nesto#623: lo de antes de GET api/Novedades/{id} (NestoAPI#822), para una API anterior: se piden las listas de cada otra aplicación (las novedades
        // con todas=true, de todos los perfiles; las sugerencias con incluirCerradas=true, también las cerradas) y se
        // busca el id aquí. Las privadas siguen filtradas por la API.
        public async Task<NovedadUsuario> LeerDeOtraAplicacion(int novedadId)
        {
            foreach (string ambito in AmbitosNovedades.OTRAS_APLICACIONES)
            {
                string conAmbito = Uri.EscapeDataString(ambito);
                NovedadUsuario encontrada = (await LeerNovedades($"Novedades?ambito={conAmbito}&todas=true").ConfigureAwait(false))
                    .FirstOrDefault(n => n != null && n.Id == novedadId);
                if (encontrada == null)
                {
                    try
                    {
                        string json = await Enviar(HttpMethod.Get, $"Novedades/Sugerencias?ambito={conAmbito}&incluirCerradas=true", null, "leer las sugerencias").ConfigureAwait(false);
                        encontrada = (JsonConvert.DeserializeObject<List<NovedadUsuario>>(json ?? "[]") ?? new List<NovedadUsuario>())
                            .FirstOrDefault(n => n != null && n.Id == novedadId);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[NovedadesService] Sugerencias de {ambito}: {ex.Message}");
                    }
                }
                if (encontrada != null)
                {
                    if (!AmbitosNovedades.EsDeOtraAplicacion(encontrada.Ambito))
                    {
                        encontrada.Ambito = ambito;
                    }
                    return encontrada;
                }
            }
            return null;
        }

        /// <summary>
        /// Mismo cuerpo para comentar y para sugerir (NuevoComentarioNovedadDTO en la API). Nesto#578 (NestoAPI#754): todas
        /// las capturas van en ImagenesBase64 y la primera, además, en ImagenBase64: una API que aún no conoce la lista
        /// guarda al menos esa (la nueva no la cuenta dos veces).
        /// </summary>
        private static object CuerpoConCapturas(string texto, IReadOnlyList<byte[]> capturasPng)
        {
            List<string> capturas = CapturasEnBase64(capturasPng);
            return new
            {
                Texto = texto,
                ImagenBase64 = capturas?[0],
                ImagenTipo = capturas == null ? null : "image/png",
                ImagenesBase64 = capturas,
                VersionCliente = VersionNesto()
            };
        }

        /// <summary>Las capturas no vacías en base64, en orden; null si no hay ninguna.</summary>
        internal static List<string> CapturasEnBase64(IReadOnlyList<byte[]> capturasPng)
        {
            List<string> capturas = (capturasPng ?? new List<byte[]>())
                .Where(c => c != null && c.Length > 0)
                .Select(Convert.ToBase64String)
                .ToList();
            return capturas.Count == 0 ? null : capturas;
        }

        private async Task<byte[]> LeerImagen(string url)
        {
            using (var client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, "leer la imagen").ConfigureAwait(false));
                }
                return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
        }

        private async Task<string> Enviar(HttpMethod metodo, string url, object cuerpo, string accion)
        {
            using (var client = _clienteApiFactory.Crear())
            using (var request = new HttpRequestMessage(metodo, url))
            {
                if (cuerpo != null)
                {
                    request.Content = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                }
                HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(await MensajeDeError(response, accion).ConfigureAwait(false));
                }
                return response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        /// <summary>El motivo que da la API (formato de GlobalExceptionFilter o {"Message":...}), o uno genérico.</summary>
        internal static async Task<string> MensajeDeError(HttpResponseMessage response, string accion)
        {
            string contenido = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            string motivo = null;
            if (!string.IsNullOrWhiteSpace(contenido))
            {
                try
                {
                    motivo = HttpErrorHelper.ParsearErrorHttp(JObject.Parse(contenido));
                }
                catch (Exception)
                {
                    motivo = contenido.Trim().Trim('"');
                }
            }
            return string.IsNullOrWhiteSpace(motivo)
                ? $"No se pudo {accion} (error {(int)response.StatusCode})."
                : $"No se pudo {accion}: {motivo}";
        }

        /// <summary>Versión de Nesto que comenta (la de ClickOnce; fuera de ClickOnce, la del ensamblado).</summary>
        internal static string VersionNesto()
        {
            string clickOnce = Environment.GetEnvironmentVariable("ClickOnce_CurrentVersion");
            if (!string.IsNullOrWhiteSpace(clickOnce))
            {
                return "Nesto " + clickOnce;
            }
            Version version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            return version == null ? "Nesto" : "Nesto " + version;
        }
    }
}

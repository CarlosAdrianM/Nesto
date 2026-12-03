using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Services
{
    /// <summary>Un error de api/Calidad/Tablero con el mensaje para el usuario y su estado HTTP.</summary>
    public class TableroKpiApiException : ErrorApiCajasException
    {
        public TableroKpiApiException(string mensaje, HttpStatusCode estado) : base(mensaje)
        {
            Estado = estado;
        }

        public HttpStatusCode Estado { get; }
    }

    /// <summary>Calidad: tablero de KPI (NestoAPI#914) por HTTP (patrón ProyectosService). Solo lee.</summary>
    public class TableroKpiService : ITableroKpiService
    {
        internal const string MENSAJE_SIN_PERMISO = "Solo Dirección e Informática pueden ver el tablero de KPI de todos.";
        internal const string MENSAJE_NO_DISPONIBLE = "El tablero de KPI no está disponible ahora en el servidor. Inténtelo más tarde.";
        internal const string MENSAJE_SERVIDOR_ANTIGUO = "Esta opción necesita la versión nueva del servidor.";

        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory? _clienteApiFactory;

        public TableroKpiService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory? clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        public Task<TableroSemanaModel> LeerTablero(DateTime? semana)
            => Get<TableroSemanaModel>(UrlTablero(semana), "No se ha podido leer el tablero de KPI.");

        public Task<EvolucionKpiModel> LeerEvolucion(string kpi, string? tipoDueno, string? dueno, int semanas)
            => Get<EvolucionKpiModel>(UrlEvolucion(kpi, tipoDueno, dueno, semanas), "No se ha podido leer la evolución del indicador.");

        internal static string UrlTablero(DateTime? semana)
            => semana.HasValue ? $"Calidad/Tablero?semana={semana.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" : "Calidad/Tablero";

        internal static string UrlEvolucion(string kpi, string? tipoDueno, string? dueno, int semanas)
        {
            var url = new StringBuilder($"Calidad/Tablero/{Uri.EscapeDataString(kpi ?? string.Empty)}/Semanas?semanas={semanas.ToString(CultureInfo.InvariantCulture)}");
            if (!string.IsNullOrWhiteSpace(tipoDueno))
            {
                url.Append("&tipoDueno=").Append(Uri.EscapeDataString(tipoDueno.Trim()));
            }
            if (!string.IsNullOrWhiteSpace(dueno))
            {
                url.Append("&dueno=").Append(Uri.EscapeDataString(dueno.Trim()));
            }
            return url.ToString();
        }

        /// <summary>
        /// El mensaje del error. La API lo manda como texto JSON suelto (403 y 503: <c>"Solo Dirección…"</c>) o como objeto
        /// (400: <c>{ "Message": … }</c>); si no trae nada legible, el de su estado o el de contexto.
        /// </summary>
        internal static TableroKpiApiException Error(HttpStatusCode estado, string? body, string contexto)
        {
            string? detalle = Detalle(body);
            if (estado == HttpStatusCode.NotFound && detalle != null && detalle.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new TableroKpiApiException(MENSAJE_SERVIDOR_ANTIGUO, estado);
            }
            if (!string.IsNullOrWhiteSpace(detalle))
            {
                return new TableroKpiApiException(detalle!, estado);
            }
            string porEstado = estado switch
            {
                HttpStatusCode.Forbidden => MENSAJE_SIN_PERMISO,
                HttpStatusCode.ServiceUnavailable => MENSAJE_NO_DISPONIBLE,
                _ => contexto
            };
            return new TableroKpiApiException(porEstado, estado);
        }

        private static string? Detalle(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }
            try
            {
                JToken? token = JsonConvert.DeserializeObject<JToken>(body!);
                if (token != null && token.Type == JTokenType.String)
                {
                    string texto = token.ToString();
                    return string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
                }
            }
            catch (Exception)
            {
                return null; // no es JSON (HTML de un 502…): no se enseña
            }
            return ErroresApiCajas.Detalle(body!);
        }

        private async Task<T> Get<T>(string url, string contexto) where T : new()
        {
            using (HttpClient client = await CrearCliente())
            {
                HttpResponseMessage response = await client.GetAsync(url);
                string body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw Error(response.StatusCode, body, contexto);
                }
                return JsonConvert.DeserializeObject<T>(body) ?? new T();
            }
        }

        private async Task<HttpClient> CrearCliente()
        {
            // Nesto#639: de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano como antes
            var client = _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                client.Dispose();
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }
            return client;
        }
    }
}

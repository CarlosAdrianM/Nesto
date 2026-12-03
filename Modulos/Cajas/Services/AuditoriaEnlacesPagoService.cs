using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Services
{
    /// <summary>Nesto#261: auditoría de enlaces de pago por API (patrón FacturasVerifactuService).</summary>
    public class AuditoriaEnlacesPagoService : IAuditoriaEnlacesPagoService
    {
        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory? _clienteApiFactory;

        public AuditoriaEnlacesPagoService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory? clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        public async Task<List<EnlacePagoAuditoriaModel>> Buscar(FiltroAuditoriaEnlacesPago filtro)
        {
            using (HttpClient client = await CrearCliente())
            {
                HttpResponseMessage response = await client.GetAsync(ConstruirUrl(filtro));
                string body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"No se pudieron consultar los enlaces de pago: {ExtraerMensaje(response, body)}");
                }
                return JsonConvert.DeserializeObject<List<EnlacePagoAuditoriaModel>>(body)
                    ?? new List<EnlacePagoAuditoriaModel>();
            }
        }

        public async Task<RespuestaAnularEnlacePagoModel> Anular(int id, string motivo)
        {
            using (HttpClient client = await CrearCliente())
            {
                string json = JsonConvert.SerializeObject(new { Motivo = motivo });
                using (var contenido = new StringContent(json, System.Text.Encoding.UTF8, "application/json"))
                {
                    HttpResponseMessage response = await client.PostAsync($"Pagos/{id}/Anular", contenido);
                    string body = await response.Content.ReadAsStringAsync();
                    if (!response.IsSuccessStatusCode)
                    {
                        string mensaje = response.StatusCode == HttpStatusCode.Forbidden
                            ? "Solo Administración, Dirección e Informática pueden anular enlaces de pago."
                            : ExtraerMensaje(response, body);
                        throw new Exception(mensaje);
                    }
                    return JsonConvert.DeserializeObject<RespuestaAnularEnlacePagoModel>(body)
                        ?? throw new Exception("La API no ha devuelto el resultado de la anulación.");
                }
            }
        }

        /// <summary>La URL relativa con los filtros que vengan informados.</summary>
        internal static string ConstruirUrl(FiltroAuditoriaEnlacesPago? filtro)
        {
            var parametros = new List<string>();
            if (filtro != null)
            {
                Anadir(parametros, "numeroOrden", filtro.NumeroOrden);
                if (filtro.FechaDesde.HasValue)
                {
                    Anadir(parametros, "fechaDesde", filtro.FechaDesde.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
                if (filtro.FechaHasta.HasValue)
                {
                    Anadir(parametros, "fechaHasta", filtro.FechaHasta.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }
                Anadir(parametros, "cliente", filtro.Cliente);
                Anadir(parametros, "usuario", filtro.Usuario);
                Anadir(parametros, "estado", filtro.Estado);
            }
            return parametros.Count == 0 ? "Pagos/Auditoria" : "Pagos/Auditoria?" + string.Join("&", parametros);
        }

        private static void Anadir(List<string> parametros, string nombre, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                parametros.Add($"{nombre}={Uri.EscapeDataString(valor.Trim())}");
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

        // Los errores de Web API llegan como {"Message":"..."}: extraer el texto legible.
        private static string ExtraerMensaje(HttpResponseMessage response, string body)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return "solo pueden consultarlos Administración y Dirección";
            }
            try
            {
                string? mensaje = JsonConvert.DeserializeObject<JObject>(body)?["Message"]?.ToString();
                if (!string.IsNullOrWhiteSpace(mensaje))
                {
                    return mensaje;
                }
            }
            catch
            {
                // No era JSON: se devuelve tal cual
            }
            return string.IsNullOrWhiteSpace(body) ? response.ReasonPhrase ?? response.StatusCode.ToString() : body;
        }
    }
}

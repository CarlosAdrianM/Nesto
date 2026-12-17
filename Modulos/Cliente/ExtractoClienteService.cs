using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Nesto#419: extracto de cliente por API (patrón ClienteService del mismo módulo).
    /// </summary>
    public class ExtractoClienteService : IExtractoClienteService
    {
        private readonly IConfiguracion configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public ExtractoClienteService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            this.configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#639: el HttpClient sale de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano
        // como antes. La dirección base y la autorización las sigue poniendo cada llamada.
        private HttpClient CrearHttpClient() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        public Task<List<ExtractoClienteModel>> LeerExtractoPendiente(string cliente) => LeerExtractoPendiente(cliente, false);

        internal static string UrlPendiente(string cliente, bool incluirEquivalentes)
            => $"ExtractosCliente?cliente={Uri.EscapeDataString(cliente?.Trim() ?? string.Empty)}" + (incluirEquivalentes ? "&incluirEquivalentes=true" : string.Empty);

        /// <summary>Sugerencia 1714: la URL de lo pendiente con los liquidados desde una fecha (yyyy-MM-dd).</summary>
        internal static string UrlConLiquidados(string cliente, bool incluirEquivalentes, DateTime liquidadosDesde)
            => UrlPendiente(cliente, incluirEquivalentes) + "&incluirLiquidados=true&liquidadosDesde=" + liquidadosDesde.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        public Task<List<ExtractoClienteModel>> LeerExtractoPendiente(string cliente, bool incluirEquivalentes)
            => LeerExtracto(cliente, UrlPendiente(cliente, incluirEquivalentes));

        public Task<List<ExtractoClienteModel>> LeerExtractoConLiquidados(string cliente, bool incluirEquivalentes, DateTime liquidadosDesde)
            => LeerExtracto(cliente, UrlConLiquidados(cliente, incluirEquivalentes, liquidadosDesde));

        private async Task<List<ExtractoClienteModel>> LeerExtracto(string cliente, string url)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response = await client.GetAsync(url);
                string body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"No se pudo cargar el extracto del cliente {cliente?.Trim()}: {ExtraerMensaje(body)}");
                }
                return JsonConvert.DeserializeObject<List<ExtractoClienteModel>>(body)
                    ?? new List<ExtractoClienteModel>();
            }
        }

        public async Task<byte[]> DescargarFacturaPdf(string empresa, string numeroFactura)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                // Misma llamada que la descarga de facturas de la ficha de cliente (ClientesViewModel).
                HttpResponseMessage response = await client.GetAsync(
                    $"Facturas?empresa={Uri.EscapeDataString(empresa?.Trim() ?? string.Empty)}" +
                    $"&numeroFactura={Uri.EscapeDataString(numeroFactura?.Trim() ?? string.Empty)}");
                if (!response.IsSuccessStatusCode)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    throw new Exception($"No se pudo obtener la factura {numeroFactura?.Trim()}: {ExtraerMensaje(body)}");
                }
                byte[] pdf = await response.Content.ReadAsByteArrayAsync();
                if (pdf == null || pdf.Length == 0)
                {
                    throw new Exception($"El servidor no ha devuelto el PDF de la factura {numeroFactura?.Trim()}.");
                }
                return pdf;
            }
        }

        public async Task<ResultadoLiquidacionModel> LiquidarEfectos(string empresa, int origen, int destino)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpContent contenido = new StringContent(
                    JsonConvert.SerializeObject(new { Empresa = empresa, Origen = origen, Destino = destino }),
                    Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync("ExtractosCliente/Liquidar", contenido);
                string body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    // Los BadRequest del endpoint traen el motivo de negocio legible
                    // (validaciones de prdLiquidar adelantadas en C#, NestoAPI#333).
                    throw new Exception(ExtraerMensaje(body));
                }
                return JsonConvert.DeserializeObject<ResultadoLiquidacionModel>(body);
            }
        }

        public async Task<ResultadoDesliquidarModel> Desliquidar(string empresa, int movimiento, int? con, bool ensayo)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpContent contenido = new StringContent(
                    JsonConvert.SerializeObject(new { Empresa = empresa, Movimiento = movimiento, Con = con, Ensayo = ensayo }),
                    Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync("ExtractosCliente/Desliquidar", contenido);
                string body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    // 404/409 traen {"Message": "...", "Codigo": "..."} con el motivo de usted.
                    throw new Exception(ExtraerMensaje(body));
                }
                return JsonConvert.DeserializeObject<ResultadoDesliquidarModel>(body);
            }
        }

        // Los errores de Web API llegan como {"Message":"..."}: extraer el texto legible.
        private static string ExtraerMensaje(string body)
        {
            try
            {
                JObject json = JsonConvert.DeserializeObject<JObject>(body);
                string mensaje = json?["Message"]?.ToString();
                if (!string.IsNullOrWhiteSpace(mensaje))
                {
                    return mensaje;
                }
            }
            catch
            {
            }
            return body;
        }
    }
}

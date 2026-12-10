using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>NestoAPI#879: la API todavía no tiene PUT api/Clientes/ContactoDefecto (404).</summary>
    public class ContactoDefectoNoDisponibleException : Exception
    {
        public ContactoDefectoNoDisponibleException()
            : base("El servidor todavía no permite cambiar la dirección de entrega por defecto. Inténtelo cuando se actualice.") { }
    }

    /// <summary>
    /// NestoAPI#879 (corte 3): las direcciones (contactos) del cliente con cuál es la de facturación y cuál la de entrega por defecto,
    /// y el cambio de la de entrega por defecto. Sugerencia 1518: y el de la de facturación (solo Administración, Dirección e Informática).
    /// </summary>
    public interface IDireccionesClienteService
    {
        Task<List<DireccionClienteModel>> Leer(string empresa, string cliente);
        /// <summary>Lanza con el texto de la API (400) o <see cref="ContactoDefectoNoDisponibleException"/> (404 de la API vieja).</summary>
        Task<ContactoDefectoClienteModel> CambiarEntregaPorDefecto(string empresa, string cliente, string contacto);

        /// <summary>Sugerencia 1518: si el usuario puede cambiar la dirección de facturación (lo dice la API). Con la API vieja, no y su porqué.</summary>
        Task<PermisoDireccionFacturacionModel> PuedeCambiarFacturacion();

        /// <summary>
        /// Sugerencia 1518: el contacto pasa a ser la dirección de facturación. Con <paramref name="ensayo"/> la API solo dice lo que cambiaría.
        /// Lanza con el texto de la API (400/403/404/409).
        /// </summary>
        Task<ResultadoDireccionFacturacionModel> CambiarFacturacion(string empresa, string cliente, string contacto, bool ensayo);
    }

    /// <summary>Por HTTP contra NestoAPI (patrón DiaRepartoClienteService del mismo módulo).</summary>
    public class DireccionesClienteService : IDireccionesClienteService
    {
        private readonly IConfiguracion configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public DireccionesClienteService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            this.configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#639: el HttpClient sale de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano
        // como antes. La dirección base y la autorización las sigue poniendo cada llamada.
        private HttpClient CrearHttpClient() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        private async Task<HttpClient> Cliente()
        {
            var client = CrearHttpClient();
            client.BaseAddress = new Uri(configuracion.servidorAPI);
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                client.Dispose();
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }
            return client;
        }

        internal static string UrlLeer(string empresa, string cliente)
            => $"PlantillaVentas/DireccionesEntrega?empresa={Uri.EscapeDataString(empresa?.Trim() ?? "1")}&clienteDirecciones={Uri.EscapeDataString(cliente?.Trim() ?? string.Empty)}";

        public async Task<List<DireccionClienteModel>> Leer(string empresa, string cliente)
        {
            using HttpClient client = await Cliente();
            HttpResponseMessage response = await client.GetAsync(UrlLeer(empresa, cliente));
            string body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"No se han podido leer las direcciones del cliente: {DiaRepartoClienteService.ExtraerMensaje(body)}");
            }
            return JsonConvert.DeserializeObject<List<DireccionClienteModel>>(body) ?? new List<DireccionClienteModel>();
        }

        public async Task<ContactoDefectoClienteModel> CambiarEntregaPorDefecto(string empresa, string cliente, string contacto)
        {
            using HttpClient client = await Cliente();
            var cuerpo = new CambiarContactoDefectoModel { Empresa = empresa?.Trim(), Cliente = cliente?.Trim(), Contacto = contacto?.Trim() };
            HttpResponseMessage response = await client.PutAsync("Clientes/ContactoDefecto",
                new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json"));
            string body = await response.Content.ReadAsStringAsync();
            // 404 sin texto = la API vieja (no conoce la ruta); con texto = «No existe el cliente …»
            if (response.StatusCode == HttpStatusCode.NotFound && !EsMensajeDeLaApi(body))
            {
                throw new ContactoDefectoNoDisponibleException();
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(DiaRepartoClienteService.ExtraerMensaje(body));
            }
            return JsonConvert.DeserializeObject<ContactoDefectoClienteModel>(body) ?? new ContactoDefectoClienteModel { ContactoDefecto = cuerpo.Contacto };
        }

        internal const string FACTURACION_NO_DISPONIBLE =
            "El servidor todavía no permite cambiar la dirección de facturación desde aquí. Inténtelo cuando se actualice.";

        internal static string UrlCambiarFacturacion(string empresa, string cliente, bool ensayo)
            => $"Clientes/{Uri.EscapeDataString(string.IsNullOrWhiteSpace(empresa) ? "1" : empresa.Trim())}/{Uri.EscapeDataString(cliente?.Trim() ?? string.Empty)}"
               + $"/DireccionFacturacion?ensayo={(ensayo ? "true" : "false")}";

        /// <summary>El 404 de una ruta que la API (vieja) no conoce: sin texto o con «No HTTP resource».</summary>
        internal static bool EsRutaDesconocida(HttpStatusCode estado, string body)
        {
            if (estado != HttpStatusCode.NotFound)
            {
                return false;
            }
            string mensaje = DiaRepartoClienteService.ExtraerMensaje(body);
            return string.IsNullOrWhiteSpace(mensaje) || mensaje.StartsWith("No HTTP resource", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<PermisoDireccionFacturacionModel> PuedeCambiarFacturacion()
        {
            using HttpClient client = await Cliente();
            HttpResponseMessage response = await client.GetAsync("Clientes/DireccionFacturacion/PuedeCambiar");
            string body = await response.Content.ReadAsStringAsync();
            if (EsRutaDesconocida(response.StatusCode, body))
            {
                return new PermisoDireccionFacturacionModel { PuedeCambiar = false, Motivo = FACTURACION_NO_DISPONIBLE };
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(DiaRepartoClienteService.ExtraerMensaje(body));
            }
            return JsonConvert.DeserializeObject<PermisoDireccionFacturacionModel>(body) ?? new PermisoDireccionFacturacionModel();
        }

        public async Task<ResultadoDireccionFacturacionModel> CambiarFacturacion(string empresa, string cliente, string contacto, bool ensayo)
        {
            using HttpClient client = await Cliente();
            var cuerpo = new CambiarDireccionFacturacionModel { Contacto = contacto?.Trim() };
            HttpResponseMessage response = await client.PostAsync(UrlCambiarFacturacion(empresa, cliente, ensayo),
                new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json"));
            string body = await response.Content.ReadAsStringAsync();
            if (EsRutaDesconocida(response.StatusCode, body))
            {
                throw new Exception(FACTURACION_NO_DISPONIBLE);
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(DiaRepartoClienteService.ExtraerMensaje(body));
            }
            return JsonConvert.DeserializeObject<ResultadoDireccionFacturacionModel>(body) ?? new ResultadoDireccionFacturacionModel();
        }

        /// <summary>El 404 del cliente que no existe trae el texto como cadena JSON; el de la ruta desconocida, un objeto con «No HTTP resource».</summary>
        internal static bool EsMensajeDeLaApi(string body)
        {
            string mensaje = DiaRepartoClienteService.ExtraerMensaje(body);
            return !string.IsNullOrWhiteSpace(mensaje) && mensaje.StartsWith("No existe el cliente", StringComparison.Ordinal);
        }
    }
}

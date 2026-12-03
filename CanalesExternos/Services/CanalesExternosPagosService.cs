using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Services
{
    // Nesto#340: el asiento del pago de Amazon se resuelve por GET
    // api/ExtractoProveedores/BuscarPago (antes consulta EF directa a ExtractoProveedor).
    // Era el último acceso EF del módulo CanalesExternos junto a PagosViewModel.
    // API caída o sin coincidencia → asiento 0, el mismo comportamiento de siempre.
    public class CanalesExternosPagosService : ICanalesExternosPagosService
    {
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        /// <param name="clienteApiFactory">Para los tests; sin él, la fábrica común con el servidor de la configuración.</param>
        public CanalesExternosPagosService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory ?? new ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion);
        }

        internal const string RUTA_PREPAGOS_CANAL_EXTERNO = "Prepagos/CanalExterno/Buscar";

        /// <summary>Lo más que admite la API por llamada (ReglaPrepagosCanalExterno.MAXIMO_IDS).</summary>
        internal const int MAXIMO_IDS_POR_LLAMADA = 500;

        /// <summary>
        /// Diferencia de cambio de Amazon (Carlos 03/12/26): POST api/Prepagos/CanalExterno/Buscar con {Empresa, AmazonOrderIds}, de 500 en
        /// 500 ids distintos (sin el «FBA » delante, como los devuelve la API). Si una llamada falla, no se da nada por leído: mejor no
        /// ajustar ningún pedido que ajustar solo una parte sin decirlo.
        /// </summary>
        public async Task<PrepagosAmazonLeidos> BuscarPrepagosAmazon(IEnumerable<string> amazonOrderIds)
        {
            List<string> ids = (amazonOrderIds ?? Enumerable.Empty<string>())
                .Select(LimpiarOrderId)
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var leidos = new PrepagosAmazonLeidos { Leidos = true };
            if (ids.Count == 0)
            {
                return leidos;
            }
            try
            {
                using HttpClient client = _clienteApiFactory.Crear();
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    return PrepagosAmazonLeidos.NoLeidos("no se ha podido identificar su usuario ante la API.");
                }
                for (int i = 0; i < ids.Count; i += MAXIMO_IDS_POR_LLAMADA)
                {
                    string cuerpo = JsonConvert.SerializeObject(new
                    {
                        Empresa = Constantes.Empresas.EMPRESA_DEFECTO,
                        AmazonOrderIds = ids.Skip(i).Take(MAXIMO_IDS_POR_LLAMADA).ToList()
                    });
                    using var contenido = new StringContent(cuerpo, Encoding.UTF8, "application/json");
                    HttpResponseMessage response = await client.PostAsync(RUTA_PREPAGOS_CANAL_EXTERNO, contenido);
                    string body = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                    if (!response.IsSuccessStatusCode)
                    {
                        return PrepagosAmazonLeidos.NoLeidos(MotivoError(response.StatusCode, body));
                    }
                    RespuestaPrepagosCanalExterno respuesta = JsonConvert.DeserializeObject<RespuestaPrepagosCanalExterno>(body ?? string.Empty);
                    if (respuesta == null)
                    {
                        return PrepagosAmazonLeidos.NoLeidos("la API no ha devuelto los prepagos.");
                    }
                    foreach (PrepagoCanalExternoModel prepago in (respuesta.Prepagos ?? new List<PrepagoCanalExternoModel>()).Where(p => !string.IsNullOrWhiteSpace(p?.AmazonOrderId)))
                    {
                        leidos.Prepagos[LimpiarOrderId(prepago.AmazonOrderId)] = prepago;
                    }
                    leidos.NoEncontrados.AddRange((respuesta.NoEncontrados ?? new List<string>()).Select(LimpiarOrderId).Where(id => !string.IsNullOrEmpty(id)));
                    leidos.ConVariosPrepagos.AddRange((respuesta.ConVariosPrepagos ?? new List<string>()).Select(LimpiarOrderId).Where(id => !string.IsNullOrEmpty(id)));
                }
                return leidos;
            }
            catch (Exception ex)
            {
                return PrepagosAmazonLeidos.NoLeidos($"no se han podido leer los prepagos: {ex.Message}");
            }
        }

        /// <summary>«FBA 406-1234567-1234567 » → «406-1234567-1234567».</summary>
        internal static string LimpiarOrderId(string id)
        {
            string limpio = id?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return null;
            }
            return limpio.StartsWith("FBA ", StringComparison.OrdinalIgnoreCase) ? limpio.Substring(4).Trim() : limpio;
        }

        internal static string MotivoError(HttpStatusCode estado, string body)
        {
            string mensajeApi = MensajeApi(body);
            switch (estado)
            {
                case HttpStatusCode.NotFound:
                    return "la API todavía no tiene la búsqueda de prepagos de los canales externos (POST api/Prepagos/CanalExterno/Buscar).";
                case HttpStatusCode.Forbidden:
                    return "su usuario no puede leer los prepagos (solo Administración, Dirección e Informática)" +
                        (string.IsNullOrWhiteSpace(mensajeApi) ? "." : $": {mensajeApi}");
                default:
                    return $"la API ha contestado {(int)estado} al leer los prepagos" + (string.IsNullOrWhiteSpace(mensajeApi) ? "." : $": {mensajeApi}");
            }
        }

        /// <summary>El «Message» (o «message», o error.message) de la respuesta de error; si no es JSON, el texto si es corto.</summary>
        private static string MensajeApi(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }
            try
            {
                JToken token = JToken.Parse(body);
                if (token is JObject objeto)
                {
                    string mensaje = (string)(objeto["Message"] ?? objeto["message"] ?? objeto["error"]?["message"]);
                    return string.IsNullOrWhiteSpace(mensaje) ? null : mensaje.Trim();
                }
                return token.Type == JTokenType.String ? ((string)token)?.Trim() : null;
            }
            catch (JsonException)
            {
                string texto = body.Trim();
                return texto.Length <= 300 && !texto.StartsWith("<") ? texto : null;
            }
        }

        public async Task<ObservableCollection<PagoCanalExterno>> BuscarAsientos(ObservableCollection<PagoCanalExterno> pagos)
        {
            using HttpClient client = _clienteApiFactory.Crear();
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                return pagos; // sin autorización: los asientos quedan a 0, como sin coincidencias
            }

            foreach (var pago in pagos.Where(p => p.Estado == "Closed"))
            {
                try
                {
                    string url = "ExtractoProveedores/BuscarPago" +
                        $"?proveedor={Uri.EscapeDataString(Constantes.Proveedores.Especiales.PROVEEDOR_AMAZON)}" +
                        $"&fecha={pago.FechaPago.Date:yyyy-MM-dd}" +
                        $"&importe={pago.Importe.ToString(CultureInfo.InvariantCulture)}";
                    HttpResponseMessage response = await client.GetAsync(url);
                    string body = await response.Content.ReadAsStringAsync();
                    pago.Asiento = response.IsSuccessStatusCode ? JsonConvert.DeserializeObject<int>(body) : 0;
                }
                catch (Exception)
                {
                    pago.Asiento = 0;
                }
            }
            return pagos;
        }
    }
}

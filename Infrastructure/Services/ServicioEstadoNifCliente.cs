using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Newtonsoft.Json;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): el estado del NIF de un cliente para avisar al elegirlo. UN
    /// solo cliente de la API para la plantilla de ventas y el detalle del pedido.
    /// </summary>
    public interface IServicioEstadoNifCliente
    {
        /// <summary>
        /// GET api/Clientes/{cliente}/EstadoNif. Null si la API es anterior (404), si falla o si tarda: es un aviso, nunca lanza ni
        /// enseña diálogos.
        /// </summary>
        Task<EstadoNifClienteDTO> Leer(string cliente);
    }

    public class ServicioEstadoNifCliente : IServicioEstadoNifCliente
    {
        /// <summary>Es un aviso al elegir el cliente: si no contesta en este tiempo, no se avisa (y sin reintentos).</summary>
        internal static readonly TimeSpan TIEMPO_ESPERA = TimeSpan.FromSeconds(8);

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioEstadoNifCliente(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory;
        }

        public async Task<EstadoNifClienteDTO> Leer(string cliente)
        {
            if (string.IsNullOrWhiteSpace(cliente) || _clienteApiFactory == null)
            {
                return null;
            }
            try
            {
                using (HttpClient client = _clienteApiFactory.CrearSinReintentos(TIEMPO_ESPERA))
                {
                    HttpResponseMessage response = await client.GetAsync($"Clientes/{Uri.EscapeDataString(cliente.Trim())}/EstadoNif").ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<EstadoNifClienteDTO>(json);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): el regalo de bienvenida del primer pedido de un cliente. UN solo cliente de la API para la
    /// plantilla de venta y el pedido nuevo de la ventana de pedidos.
    /// </summary>
    public interface IServicioRegaloPrimerPedido
    {
        /// <summary>
        /// GET api/PedidosVenta/RegaloPrimerPedido?empresa&amp;cliente&amp;contacto&amp;almacen&amp;pedido. Null si no aplica (204), si la
        /// API es anterior (404), si falla o si tarda: es una propuesta, nunca lanza ni enseña diálogos.
        /// </summary>
        Task<RegaloPrimerPedidoDTO> Leer(string empresa, string cliente, string contacto, string almacen, int pedido = 0);
    }

    public class ServicioRegaloPrimerPedido : IServicioRegaloPrimerPedido
    {
        /// <summary>Es una ayuda al meter el pedido: si en este tiempo no contesta, no se propone nada (y sin reintentos).</summary>
        internal static readonly TimeSpan TIEMPO_ESPERA = TimeSpan.FromSeconds(8);

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioRegaloPrimerPedido(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory;
        }

        public async Task<RegaloPrimerPedidoDTO> Leer(string empresa, string cliente, string contacto, string almacen, int pedido = 0)
        {
            if (string.IsNullOrWhiteSpace(cliente) || _clienteApiFactory == null)
            {
                return null;
            }
            try
            {
                string empresaConsulta = string.IsNullOrWhiteSpace(empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim();
                string url = $"PedidosVenta/RegaloPrimerPedido?empresa={Uri.EscapeDataString(empresaConsulta)}&cliente={Uri.EscapeDataString(cliente.Trim())}";
                if (!string.IsNullOrWhiteSpace(contacto))
                {
                    url += "&contacto=" + Uri.EscapeDataString(contacto.Trim());
                }
                if (!string.IsNullOrWhiteSpace(almacen))
                {
                    url += "&almacen=" + Uri.EscapeDataString(almacen.Trim());
                }
                if (pedido > 0)
                {
                    url += "&pedido=" + pedido.ToString(CultureInfo.InvariantCulture);
                }
                using (HttpClient client = _clienteApiFactory.CrearSinReintentos(TIEMPO_ESPERA))
                {
                    HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.NoContent || !response.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    RegaloPrimerPedidoDTO regalo = string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<RegaloPrimerPedidoDTO>(json);
                    return ReglasRegaloPrimerPedido.EsValido(regalo) ? regalo : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

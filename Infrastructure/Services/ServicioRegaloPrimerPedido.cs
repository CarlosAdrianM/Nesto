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
        private readonly IServicioRegistroErrores _registroErrores;

        /// <param name="registroErrores">
        /// Para dejar rastro en ELMAH (POST api/Errores) si la petición agota el tiempo de espera; sin él, el del contenedor (si lo hay).
        /// </param>
        public ServicioRegaloPrimerPedido(IClienteApiFactory clienteApiFactory, IServicioRegistroErrores registroErrores = null)
        {
            _clienteApiFactory = clienteApiFactory;
            _registroErrores = registroErrores;
        }

        /// <summary>El texto de ELMAH cuando la API no contesta a tiempo (10/12/26: para saber si el regalo no sale por eso).</summary>
        internal static string MensajeTiempoAgotado(string empresa, string cliente)
            => $"[Regalo primer pedido #912] La API no ha contestado en {TIEMPO_ESPERA.TotalSeconds:0} s (empresa {empresa?.Trim()}, " +
               $"cliente {cliente?.Trim()}): no se ha propuesto el regalo.";

        private void RegistrarTiempoAgotado(Exception ex, string empresa, string cliente)
        {
            try
            {
                IServicioRegistroErrores registro = _registroErrores ?? Contenedor.Actual?.Resolver<IServicioRegistroErrores>();
                _ = registro?.RegistrarErrorAsync(new TimeoutException(MensajeTiempoAgotado(empresa, cliente), ex), "Regalo de bienvenida del primer pedido");
            }
            catch
            {
                // El rastro nunca debe molestar al meter el pedido
            }
        }

        public async Task<RegaloPrimerPedidoDTO> Leer(string empresa, string cliente, string contacto, string almacen, int pedido = 0)
        {
            if (string.IsNullOrWhiteSpace(cliente) || _clienteApiFactory == null)
            {
                return null;
            }
            string empresaConsulta = string.IsNullOrWhiteSpace(empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim();
            try
            {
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
            catch (OperationCanceledException ex)
            {
                // HttpClient.Timeout agotado (TaskCanceledException): es una propuesta y no se avisa al usuario, pero queda rastro
                RegistrarTiempoAgotado(ex, empresaConsulta, cliente);
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

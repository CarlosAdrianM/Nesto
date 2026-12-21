using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Newtonsoft.Json;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// <summary>
    /// NestoAPI#918: el nivel del club Oro y Platino de UNA clienta, para la insignia de la ficha del cliente y de la plantilla de venta.
    /// GET api/Club/Clientes/{cliente}?empresa= (cualquier empleado identificado; la API lo saca de su caché del club, sin consultas
    /// por clienta).
    /// </summary>
    public interface IServicioNivelClubCliente
    {
        /// <summary>Null si la API es anterior, falla, tarda o se cancela: es una insignia, nunca lanza ni enseña diálogos.</summary>
        Task<NivelClubClienteDTO> Leer(string empresa, string cliente, CancellationToken cancelacion);
    }

    public class ServicioNivelClubCliente : IServicioNivelClubCliente
    {
        /// <summary>Si no contesta en este tiempo, no se pinta nada (y sin reintentos).</summary>
        internal static readonly TimeSpan TIEMPO_ESPERA = TimeSpan.FromSeconds(5);

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioNivelClubCliente(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory;
        }

        internal static string Ruta(string empresa, string cliente)
        {
            string emp = string.IsNullOrWhiteSpace(empresa) ? Shared.Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim();
            return $"Club/Clientes/{Uri.EscapeDataString(cliente.Trim())}?empresa={Uri.EscapeDataString(emp)}";
        }

        public async Task<NivelClubClienteDTO> Leer(string empresa, string cliente, CancellationToken cancelacion)
        {
            if (string.IsNullOrWhiteSpace(cliente) || _clienteApiFactory == null)
            {
                return null;
            }
            try
            {
                using (HttpClient client = _clienteApiFactory.CrearSinReintentos(TIEMPO_ESPERA))
                using (HttpResponseMessage response = await client.GetAsync(Ruta(empresa, cliente), cancelacion).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<NivelClubClienteDTO>(json);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

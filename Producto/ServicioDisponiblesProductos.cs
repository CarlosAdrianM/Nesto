using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto
{
    /// <summary>
    /// Sugerencia 1555 (Carlos, 02/12/26): las unidades disponibles por almacén de varios productos de una vez
    /// (GET api/Productos/Disponibles), para los componentes de la pestaña «Kit» de la ficha. El disponible lo calcula la API,
    /// con la misma fórmula que la «Cantidad Disponible» de la ficha.
    /// </summary>
    public interface IServicioDisponiblesProductos
    {
        /// <summary>Null si la API falla o es anterior al endpoint: la pestaña se ve igual, sin colores ni disponibles.</summary>
        Task<List<DisponibleProducto>> Leer(IEnumerable<string> productos);
    }

    /// <summary>Un producto de la respuesta de GET api/Productos/Disponibles.</summary>
    public class DisponibleProducto
    {
        public string Producto { get; set; }
        /// <summary>El disponible de la empresa (Σ stock − Σ pendiente de entregar de los almacenes, nunca negativo).</summary>
        public int CantidadDisponibleTotal { get; set; }
        /// <summary>ALG, REI y ALC, en ese orden.</summary>
        public List<DisponibleAlmacen> Almacenes { get; set; } = new List<DisponibleAlmacen>();
    }

    public class DisponibleAlmacen
    {
        public string Almacen { get; set; }
        public int Stock { get; set; }
        public int PendienteEntregar { get; set; }
        public int PendienteReposicion { get; set; }
        /// <summary>Stock − PendienteEntregar + PendienteReposicion, nunca negativo (la «Cantidad Disponible» de la ficha).</summary>
        public int CantidadDisponible { get; set; }
    }

    public class ServicioDisponiblesProductos : IServicioDisponiblesProductos
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioDisponiblesProductos(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        /// <summary>Null si no hay ningún producto que pedir.</summary>
        internal static string Url(IEnumerable<string> productos)
        {
            List<string> lista = (productos ?? Enumerable.Empty<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return lista.Count == 0 ? null : "Productos/Disponibles?productos=" + Uri.EscapeDataString(string.Join(",", lista));
        }

        public async Task<List<DisponibleProducto>> Leer(IEnumerable<string> productos)
        {
            string url = Url(productos);
            if (url == null)
            {
                return null;
            }
            try
            {
                using (HttpClient client = _clienteApiFactory.Crear())
                {
                    HttpResponseMessage response = await client.GetAsync(url).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        return null;
                    }
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return string.IsNullOrWhiteSpace(json) ? null : JsonConvert.DeserializeObject<List<DisponibleProducto>>(json);
                }
            }
            catch (Exception)
            {
                // Es una ayuda para montar kits: sin ella, la pestaña se ve como siempre
                return null;
            }
        }
    }
}

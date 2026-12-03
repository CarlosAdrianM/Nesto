using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Services
{
    public class CanalesExternosProductosService : ICanalesExternosProductosService
    {
        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public CanalesExternosProductosService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#639: el HttpClient sale de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano
        // como antes. La dirección base y la autorización las sigue poniendo cada llamada.
        private HttpClient CrearHttpClient() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        public async Task<ProductoCanalExterno> AddProductoAsync(string productoId)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(_configuracion.servidorAPI);
                await _servicioAutenticacion.ConfigurarAutorizacion(client);

                var dto = new { ProductoId = productoId, VistoBueno = _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDA_ON_LINE) };
                var json = JsonConvert.SerializeObject(dto);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PostAsync("PrestashopProductos", content);

                // Incidencia 1586: la API contesta 409 sin cuerpo cuando el producto ya está en la lista; antes salía
                // «Error al añadir producto N: » con el motivo en blanco.
                if (response.StatusCode == HttpStatusCode.Conflict)
                {
                    throw new ProductoYaEnListaTiendaException(productoId);
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception(await MensajeError($"Error al añadir producto {productoId}", response));
                }

                var respuesta = await response.Content.ReadAsStringAsync();
                var resultado = JsonConvert.DeserializeObject<ProductoCanalExterno>(respuesta);
                resultado.Aviso = LeerAviso(respuesta);
                resultado.IsDirty = false;
                return resultado;
            }
        }

        public async Task<ProductoCanalExterno> GetProductoAsync(string productoId)
        {
            // Sin producto no hay nada que pedir, y pedirlo igualmente rompe la ventana: la URL se
            // queda en "PrestashopProductos/", que en la API es la ruta del LISTADO, así que
            // contesta un array y el DeserializeObject<ProductoCanalExterno> revienta con
            // "Cannot deserialize the current JSON array into type ProductoCanalExterno". Como
            // OnBuscarProducto es async void, eso sale como excepción no controlada del Dispatcher
            // y se lleva la aplicación por delante (ELMAH 08/09/26, usuario Enrique, 1.10.25.5).
            if (string.IsNullOrWhiteSpace(productoId))
            {
                return null;
            }

            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(_configuracion.servidorAPI);
                await _servicioAutenticacion.ConfigurarAutorizacion(client);

                var response = await client.GetAsync($"PrestashopProductos/{productoId}");

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    throw new Exception($"Error al obtener producto {productoId}: {error}");
                }

                var respuesta = await response.Content.ReadAsStringAsync();
                var resultado = JsonConvert.DeserializeObject<ProductoCanalExterno>(respuesta);
                resultado.IsDirty = false;
                return resultado;
            }
        }

        public async Task<IEnumerable<ProductoCanalExterno>> GetProductosSinVistoBuenoNumeroAsync()
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(_configuracion.servidorAPI);
                await _servicioAutenticacion.ConfigurarAutorizacion(client);

                var response = await client.GetAsync("PrestashopProductos?sinVistoBueno=true");

                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync();
                    throw new Exception($"Error al obtener productos sin visto bueno: {error}");
                }

                var respuesta = await response.Content.ReadAsStringAsync();
                var resultado = JsonConvert.DeserializeObject<List<ProductoCanalExterno>>(respuesta);
                foreach (var producto in resultado)
                {
                    producto.IsDirty = false;
                }
                return resultado;
            }
        }

        /// <returns>
        /// Incidencia 1586: el <c>Aviso</c> de la respuesta (guardado, pero el producto no se publica en la tienda, o la tienda se
        /// actualizará más tarde); null si no viene, que es «publicado» como hasta ahora.
        /// </returns>
        public async Task<string> SaveProductoAsync(ProductoCanalExterno producto)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(_configuracion.servidorAPI);
                await _servicioAutenticacion.ConfigurarAutorizacion(client);

                var json = JsonConvert.SerializeObject(producto);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await client.PutAsync("PrestashopProductos", content);

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception(await MensajeError($"Error al guardar producto {producto.ProductoId}", response));
                }

                string aviso = LeerAviso(await response.Content.ReadAsStringAsync());
                producto.IsDirty = false;
                return aviso;
            }
        }

        /// <summary>
        /// Incidencia 1586: el campo <c>Aviso</c> de la respuesta del PUT/POST de api/PrestashopProductos. Null si no viene, si viene
        /// vacío o si la respuesta no es un objeto JSON (una API anterior no lo manda).
        /// </summary>
        internal static string LeerAviso(string cuerpo)
        {
            if (string.IsNullOrWhiteSpace(cuerpo))
            {
                return null;
            }
            try
            {
                if (JToken.Parse(cuerpo) is JObject objeto)
                {
                    JToken aviso = objeto.GetValue("Aviso", StringComparison.OrdinalIgnoreCase);
                    if (aviso != null && aviso.Type == JTokenType.String)
                    {
                        string texto = ((string)aviso)?.Trim();
                        return string.IsNullOrEmpty(texto) ? null : texto;
                    }
                }
            }
            catch (JsonException)
            {
            }
            return null;
        }

        /// <summary>El motivo de la API o, si no manda ninguno, al menos el código de estado.</summary>
        private static async Task<string> MensajeError(string prefijo, HttpResponseMessage response)
        {
            string error = response.Content == null ? null : await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(error))
            {
                return $"{prefijo}: la API ha contestado {(int)response.StatusCode} ({response.ReasonPhrase ?? response.StatusCode.ToString()}) sin más detalle.";
            }
            return $"{prefijo}: {error}";
        }
    }

    /// <summary>Incidencia 1586: la API contesta 409 al añadir porque el producto ya está en la lista de la tienda.</summary>
    public class ProductoYaEnListaTiendaException : Exception
    {
        public ProductoYaEnListaTiendaException(string productoId)
            : base($"El producto {productoId?.Trim()} ya está en la lista de la tienda. Escríbalo en «Buscar» y pulse Intro para abrir su ficha.")
        {
            ProductoId = productoId?.Trim();
        }

        public string ProductoId { get; }
    }
}

using Nesto.Infrastructure.Contracts;
using Nesto.Models.Nesto.Models;
using Nesto.Modulos.PedidoCompra.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using static Nesto.Infrastructure.Shared.Constantes;

namespace Nesto.Modulos.PedidoCompra
{
    public class PedidoCompraService : IPedidoCompraService
    {
        private readonly IConfiguracion configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public PedidoCompraService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            this.configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#639: el HttpClient sale de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano
        // como antes. La dirección base y la autorización las sigue poniendo cada llamada.
        private HttpClient CrearHttpClient() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        public async Task<List<ControlesUsuario.Models.ProductoCodigoBarrasDuplicado>> BuscarProductosPorCodigoBarras(string empresa, string codigo)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    return null;
                }
                return await ControlesUsuario.Services.ElectorProductoCodigoBarras.BuscarCandidatosAsync(client, codigo, empresa);
            }
        }

        public async Task<PedidoCompraDTO> AmpliarHastaStockMaximo(PedidoCompraDTO pedido)
        {
            PedidoCompraDTO pedidoAmpliado;
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;
                HttpContent content = new StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json");

                try
                {
                    response = await client.PostAsync("PedidosCompra/AmpliarPedidoAlStockMaximo", content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        pedidoAmpliado = JsonConvert.DeserializeObject<PedidoCompraDTO>(resultado);
                    }
                    else
                    {
                        throw new Exception($"El pedido {pedido.Id} no se ha podido ampliar correctamente");
                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return pedidoAmpliado;
        }

        public async Task<PedidoCompraDTO> CargarPedido(string empresa, int pedido)
        {
            PedidoCompraDTO pedidoActual;
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/PedidoCompra?empresa={empresa}&pedido={pedido}";

                    response = await client.GetAsync(urlConsulta);
                    string resultado = await response.Content.ReadAsStringAsync();

                    if (response.IsSuccessStatusCode)
                    {                        
                        pedidoActual = JsonConvert.DeserializeObject<PedidoCompraDTO>(resultado);
                    }
                    else
                    {
                        throw new Exception($"El pedido {pedido} no se ha podido cargar correctamente", new Exception(resultado));
                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return pedidoActual;
        }

        public async Task<ObservableCollection<PedidoCompraLookup>> CargarPedidos()
        {
            ObservableCollection<PedidoCompraLookup> pedidos;
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/PedidosCompra";

                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        pedidos = JsonConvert.DeserializeObject<ObservableCollection<PedidoCompraLookup>>(resultado);
                    }
                    else
                    {
                        throw new Exception("Los pedidos no se han podido cargar correctamente");
                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return pedidos;
        }

        public async Task<List<PedidoCompraDTO>> CargarPedidosAutomaticos(string empresa)
        {
            List<PedidoCompraDTO> pedidos;
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/PedidosCompraAutomaticos?empresa={empresa}";

                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        pedidos = JsonConvert.DeserializeObject<List<PedidoCompraDTO>>(resultado);
                    }
                    else
                    {
                        throw new Exception("Los pedidos no se han podido cargar correctamente");
                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return pedidos;
        }

        public async Task<CrearFacturaCmpResponse> CrearAlbaranYFactura(CrearFacturaCmpRequest request)
        {
            CrearFacturaCmpResponse respuesta;

            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/CrearAlbaranYFactura";
                    request.Pedido.Usuario = configuracion.usuario;

                    HttpContent content = new StringContent(JsonConvert.SerializeObject(request), Encoding.UTF8, "application/json");
                    response = await client.PostAsync(urlConsulta, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<CrearFacturaCmpResponse>(resultado);
                    }
                    else
                    {
                        string textoError = await response.Content.ReadAsStringAsync();
                        // NestoAPI#668: compras cerradas con fecha propuesta. No se ha creado nada y
                        // quien llama puede ofrecer reenviar con FechaFactura.
                        FechaCompraNoPermitidaException fechaNoPermitida = FechaCompraNoPermitidaException.DesdeRespuesta((int)response.StatusCode, textoError);
                        if (fechaNoPermitida != null)
                        {
                            throw fechaNoPermitida;
                        }
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);

                        string errorMostrar = $"No se ha podido crear la factura o el albarán\n";
                        if (requestException["exceptionMessage"] != null)
                        {
                            errorMostrar += requestException["exceptionMessage"] + "\n";
                        }
                        if (requestException["ModelState"] != null)
                        {
                            var firstError = requestException["ModelState"];
                            var nodoError = firstError.LastOrDefault();
                            errorMostrar += nodoError.FirstOrDefault()[0];
                        }
                        var innerException = requestException["InnerException"];
                        while (innerException != null)
                        {
                            errorMostrar += "\n" + innerException["ExceptionMessage"];
                            innerException = innerException["InnerException"];
                        }
                        throw new Exception(errorMostrar);

                    }
                }
                catch (Exception ex) when (ex is not FechaCompraNoPermitidaException)
                {
                    throw new Exception("No se han podido crear el albarán y la factura de compras", ex);
                }
            }

            return respuesta;
        }

        internal static string UrlAlbaran(string empresa, int pedido) =>
            $"PedidosCompra/{Uri.EscapeDataString((empresa ?? string.Empty).Trim())}/{pedido}/Albaran";

        public async Task<ResultadoAlbaranCompra> CrearAlbaran(string empresa, int pedido, PeticionAlbaranCompra peticion)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }
                HttpContent content = new StringContent(JsonConvert.SerializeObject(peticion ?? new PeticionAlbaranCompra()), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync(UrlAlbaran(empresa, pedido), content);
                string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw AlbaranCompraApiException.DesdeRespuesta(response.StatusCode, json);
                }
                return JsonConvert.DeserializeObject<ResultadoAlbaranCompra>(json);
            }
        }

        internal const string URL_PUEDE_CREAR_ALBARAN = "PedidosCompra/Albaran/PuedeCrear";

        /// <summary>
        /// La respuesta de GET api/PedidosCompra/Albaran/PuedeCrear, guardada para toda la sesión (el servicio es transitorio y cada
        /// pedido abre un detalle nuevo: así se pregunta una sola vez). Solo se guarda una respuesta de verdad (true o false).
        /// </summary>
        private static bool? _puedeCrearAlbaranLeido;

        /// <summary>Para los tests: olvida la respuesta guardada.</summary>
        internal static void OlvidarPuedeCrearAlbaran() => _puedeCrearAlbaranLeido = null;

        /// <summary>PURA. true/false si la API contesta bien con un booleano; null en cualquier otro caso (404 de una API anterior, error...).</summary>
        internal static bool? InterpretarPuedeCrearAlbaran(bool exito, string json)
        {
            if (!exito || string.IsNullOrWhiteSpace(json))
            {
                return null;
            }
            try
            {
                JToken token = JToken.Parse(json);
                return token.Type == JTokenType.Boolean ? token.Value<bool>() : (bool?)null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public async Task<bool?> PuedeCrearAlbaran()
        {
            bool? guardado = _puedeCrearAlbaranLeido;
            if (guardado.HasValue)
            {
                return guardado;
            }
            bool? leido;
            try
            {
                using (HttpClient client = CrearHttpClient())
                {
                    client.BaseAddress = new Uri(configuracion.servidorAPI);
                    if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                    {
                        return null;
                    }
                    HttpResponseMessage response = await client.GetAsync(URL_PUEDE_CREAR_ALBARAN);
                    string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                    leido = InterpretarPuedeCrearAlbaran(response.IsSuccessStatusCode, json);
                }
            }
            catch (Exception)
            {
                // Si no se puede saber, el botón se ve como antes: la API dirá 403 si no tiene permiso
                return null;
            }
            if (leido.HasValue)
            {
                _puedeCrearAlbaranLeido = leido;
            }
            return leido;
        }

        internal static string UrlFactura(string empresa, int pedido) =>
            $"PedidosCompra/{Uri.EscapeDataString((empresa ?? string.Empty).Trim())}/{pedido}/Factura";

        public async Task<PedidoCompraDTO> CargarPedidoNuevo(string empresa, string proveedor)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }
                HttpResponseMessage response = await client.GetAsync(TextosPedidoCompraNuevo.Url(empresa, proveedor));
                string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new PedidoCompraNuevoException(TextosPedidoCompraNuevo.MensajeError(response.StatusCode, json), response.StatusCode);
                }
                return JsonConvert.DeserializeObject<PedidoCompraDTO>(json);
            }
        }

        public async Task<ResultadoFacturaCompra> CrearFactura(string empresa, int pedido, PeticionFacturaCompra peticion)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }
                HttpContent content = new StringContent(JsonConvert.SerializeObject(peticion ?? new PeticionFacturaCompra()), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync(UrlFactura(empresa, pedido), content);
                string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw FacturaCompraApiException.DesdeRespuesta(response.StatusCode, json);
                }
                return JsonConvert.DeserializeObject<ResultadoFacturaCompra>(json);
            }
        }

        public async Task<ResultadoGuardarPedidoCompra> GuardarCambios(string empresa, int pedido, PeticionGuardarPedidoCompra peticion)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }
                HttpContent content = new StringContent(JsonConvert.SerializeObject(peticion ?? new PeticionGuardarPedidoCompra()), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PutAsync(TextosGuardarPedidoCompra.Url(empresa, pedido), content);
                string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw GuardarPedidoCompraApiException.DesdeRespuesta(response.StatusCode, json);
                }
                return JsonConvert.DeserializeObject<ResultadoGuardarPedidoCompra>(json);
            }
        }

        internal const string URL_PUEDE_CREAR_FACTURA = "PedidosCompra/Factura/PuedeCrear";

        /// <summary>Como <see cref="_puedeCrearAlbaranLeido"/>, para la factura.</summary>
        private static bool? _puedeCrearFacturaLeido;

        /// <summary>Para los tests: olvida la respuesta guardada.</summary>
        internal static void OlvidarPuedeCrearFactura() => _puedeCrearFacturaLeido = null;

        public async Task<bool?> PuedeCrearFactura()
        {
            bool? guardado = _puedeCrearFacturaLeido;
            if (guardado.HasValue)
            {
                return guardado;
            }
            bool? leido;
            try
            {
                using (HttpClient client = CrearHttpClient())
                {
                    client.BaseAddress = new Uri(configuracion.servidorAPI);
                    if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                    {
                        return null;
                    }
                    HttpResponseMessage response = await client.GetAsync(URL_PUEDE_CREAR_FACTURA);
                    string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                    leido = InterpretarPuedeCrearAlbaran(response.IsSuccessStatusCode, json);
                }
            }
            catch (Exception)
            {
                return null;
            }
            if (leido.HasValue)
            {
                _puedeCrearFacturaLeido = leido;
            }
            return leido;
        }

        // Nesto#663: los servicios comunes de ControlesUsuario, con la misma fábrica
        public Task<ControlesUsuario.Models.CuentaContableDTO> BuscarCuenta(string empresa, string cuenta) =>
            new ControlesUsuario.Services.ServicioCuentaContable(configuracion, _clienteApiFactory).BuscarCuenta(empresa?.Trim(), cuenta);

        public async Task<List<ControlesUsuario.Models.FormaVentaItem>> CargarFormasVenta(string empresa) =>
            _clienteApiFactory == null
                ? new List<ControlesUsuario.Models.FormaVentaItem>()
                : (await new ControlesUsuario.Services.ServicioFormaVenta(configuracion, _clienteApiFactory).ObtenerFormasVenta(empresa?.Trim())).ToList();

        public async Task<FacturasAnterioresCompra> LeerFacturasAnteriores(string empresa, string proveedor)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }
                HttpResponseMessage response = await client.GetAsync(TextosImputacionCompra.Url(empresa, proveedor));
                string json = response.Content == null ? null : await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new FacturasAnterioresCompraException(TextosImputacionCompra.MensajeError(response.StatusCode, json));
                }
                return JsonConvert.DeserializeObject<FacturasAnterioresCompra>(json);
            }
        }

        public async Task<int> CrearPedido(PedidoCompraDTO pedido)
        {
            int respuesta;

            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/PedidosCompra";

                    pedido.Usuario = configuracion.usuario;

                    HttpContent content = new StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json");
                    response = await client.PostAsync(urlConsulta, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<int>(resultado);
                    }
                    else
                    {
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);

                        string errorMostrar = $"No se ha podido crear el pedido\n";
                        if (requestException["exceptionMessage"] != null)
                        {
                            errorMostrar += requestException["exceptionMessage"] + "\n";
                        }
                        if (requestException["ModelState"] != null)
                        {
                            var firstError = requestException["ModelState"];
                            var nodoError = firstError.LastOrDefault();
                            errorMostrar += nodoError.FirstOrDefault()[0];
                        }
                        var innerException = requestException["InnerException"];
                        while (innerException != null)
                        {
                            errorMostrar += "\n" + innerException["ExceptionMessage"];
                            innerException = innerException["InnerException"];
                        }
                        throw new Exception(errorMostrar);

                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return respuesta;
        }

        public async Task<LineaPedidoCompraDTO> LeerProducto(string empresa, string producto, string proveedor, string ivaCabecera)
        {
            LineaPedidoCompraDTO lineaProducto;
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/ProductoCompra?empresa={empresa}&producto={producto}&proveedor={proveedor}&ivaCabecera={ivaCabecera}";

                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        lineaProducto = JsonConvert.DeserializeObject<LineaPedidoCompraDTO>(resultado);
                    }
                    else
                    {
                        throw new Exception($"El producto {producto} no se ha podido cargar correctamente");
                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }

            return lineaProducto;
        }
        public async Task ModificarPedido(PedidoCompraDTO pedido)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                // Carlos 21/11/24: Agregar autenticación
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpResponseMessage response;

                try
                {
                    string urlConsulta = $"PedidosCompra/PedidosCompra";

                    pedido.Usuario = configuracion.usuario;

                    HttpContent content = new StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json");
                    response = await client.PutAsync(urlConsulta, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                    }
                    else
                    {
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);

                        string errorMostrar = $"No se ha podido modificar el pedido\n";
                        if (requestException["exceptionMessage"] != null)
                        {
                            errorMostrar += requestException["exceptionMessage"] + "\n";
                        }
                        if (requestException["ModelState"] != null)
                        {
                            var firstError = requestException["ModelState"];
                            var nodoError = firstError.LastOrDefault();
                            errorMostrar += nodoError.FirstOrDefault()[0];
                        }
                        var innerException = requestException["InnerException"];
                        while (innerException != null)
                        {
                            errorMostrar += "\n" + innerException["ExceptionMessage"];
                            innerException = innerException["InnerException"];
                        }
                        throw new Exception(errorMostrar);

                    }
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            }
        }
    }
}

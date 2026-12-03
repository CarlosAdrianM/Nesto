using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models.Nesto.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    public class ClienteService : IClienteService
    {
        private readonly IConfiguracion configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public ClienteService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            this.configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#639: el HttpClient sale de la fábrica común (token, reintentos de los GET y aviso de bloqueos); sin ella (tests), a mano
        // como antes. La dirección base y la autorización las sigue poniendo cada llamada.
        private HttpClient CrearHttpClient() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        public async Task<Clientes> CrearCliente(ClienteCrear cliente)
        {
            Clientes respuesta;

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
                    string urlConsulta = "Clientes";

                    HttpContent content = new StringContent(JsonConvert.SerializeObject(cliente), Encoding.UTF8, "application/json");
                    response = await client.PostAsync(urlConsulta, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<Clientes>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        throw new Exception("No se ha podido crear el cliente " + cliente.Nombre + "\n" + mensajeError);
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        /// <summary>
        /// Nesto#460 / NestoAPI#438: lo que antes se pedía a administración por correo al crear un
        /// contacto. El endpoint es idempotente: repetir la llamada no duplica nada.
        /// </summary>
        public async Task<string> CopiarDatosDelPrincipal(string empresa, string cliente, string contacto)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);

                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    throw new UnauthorizedAccessException("No se pudo configurar la autorización");
                }

                HttpContent content = new StringContent(
                    JsonConvert.SerializeObject(new { Empresa = empresa, Cliente = cliente, Contacto = contacto }),
                    Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync("Clientes/CopiarDatosDelPrincipal", content);

                if (!response.IsSuccessStatusCode)
                {
                    string textoError = await response.Content.ReadAsStringAsync();
                    JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                    throw new Exception(HttpErrorHelper.ParsearErrorHttp(requestException));
                }

                string resultado = await response.Content.ReadAsStringAsync();
                JObject respuesta = JsonConvert.DeserializeObject<JObject>(resultado);
                int personas = respuesta.Value<int>("PersonasCopiadas");
                int cuentas = respuesta.Value<int>("CccsCopiados");
                return $"Se han copiado {personas} persona(s) de contacto y {cuentas} cuenta(s) bancaria(s) del contacto principal";
            }
        }

        public async Task<ClienteCrear> LeerClienteCrear(string empresa, string cliente, string contacto)
        {
            ClienteCrear respuesta;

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
                    string urlConsulta = "Clientes/GetClienteCrear?empresa=" + empresa +
                        "&cliente=" + cliente + "&contacto=" + contacto;

                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<ClienteCrear>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        throw new Exception(String.Format("No existe el cliente {0}/{1}/{2}\n{3}", empresa, cliente, contacto, mensajeError));
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        public async Task<Clientes> ModificarCliente(ClienteCrear cliente)
        {
            Clientes respuesta;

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
                    string urlConsulta = "Clientes";

                    HttpContent content = new StringContent(JsonConvert.SerializeObject(cliente), Encoding.UTF8, "application/json");
                    response = await client.PutAsync(urlConsulta, content);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<Clientes>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        // NestoAPI#541: la ficha no se guarda hasta que el usuario decida si avisar a almacén
                        DiasEnServirConPickingException conPicking = DiasEnServirConPickingException.DesdeRespuesta(requestException, mensajeError);
                        if (conPicking != null)
                        {
                            throw conPicking;
                        }
                        throw new Exception("No se ha podido modificar el cliente " + cliente.Nombre + "\n" + mensajeError);
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        public Task<RespuestaDatosGeneralesClientes> ValidarDatosGenerales(string direccion, string codigoPostal, string telefono, bool direccionVerificada = false, string pais = null)
            => ValidarDatosGenerales(direccion, codigoPostal, telefono, direccionVerificada, pais, null);

        public async Task<RespuestaDatosGeneralesClientes> ValidarDatosGenerales(string direccion, string codigoPostal, string telefono, bool direccionVerificada, string pais, string numero)
        {
            RespuestaDatosGeneralesClientes respuesta;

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
                    string urlConsulta = "Clientes/ComprobarDatosGenerales?direccion=" + direccion
                        + "&codigoPostal=" + codigoPostal
                        + "&telefono=" + telefono
                        + "&direccionVerificada=" + direccionVerificada.ToString().ToLower()
                        // Nesto#436: país de la dirección (ISO-2); sin él el servidor asume España
                        + (string.IsNullOrWhiteSpace(pais) ? string.Empty : "&pais=" + Uri.EscapeDataString(pais.Trim()))
                        // Nesto#643 (NestoAPI#874): el número propio, si Google dio la calle sin él
                        + (string.IsNullOrWhiteSpace(numero) ? string.Empty : "&numero=" + Uri.EscapeDataString(numero.Trim()));


                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<RespuestaDatosGeneralesClientes>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        throw new Exception("No se ha podido validar la dirección en el código postal " + codigoPostal + "\n" + mensajeError);
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        public async Task<RespuestaDatosBancoCliente> ValidarDatosPago(string formaPago, string plazosPago, string iban)
        {
            RespuestaDatosBancoCliente respuesta;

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
                    string urlConsulta = "Clientes/ComprobarDatosBanco?formaPago=" + formaPago +
                        "&plazosPago=" + plazosPago +
                        "&iban="+ iban;


                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<RespuestaDatosBancoCliente>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        throw new Exception("No se ha podido validar la forma de pago " + formaPago + "\n" + mensajeError);
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        public async Task<RespuestaNifNombreCliente> ValidarNif(string nif, string nombre)
        {
            RespuestaNifNombreCliente respuesta;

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
                    string urlConsulta = "Clientes/ComprobarNifNombre?nif="+nif+"&nombre="+nombre;


                    response = await client.GetAsync(urlConsulta);

                    if (response.IsSuccessStatusCode)
                    {
                        string resultado = await response.Content.ReadAsStringAsync();
                        respuesta = JsonConvert.DeserializeObject<RespuestaNifNombreCliente>(resultado);
                    }
                    else
                    {
                        // Carlos 24/11/24: Usar HttpErrorHelper para parsear errores correctamente
                        string textoError = await response.Content.ReadAsStringAsync();
                        JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                        string mensajeError = HttpErrorHelper.ParsearErrorHttp(requestException);
                        throw new Exception("No se ha podido validar el NIF " + nif + "\n" + mensajeError);
                    }
                }
                catch
                {
                    // Carlos 24/11/24: Solo 'throw' para preservar el stack trace completo
                    throw;
                }
            }

            return respuesta;
        }

        // NestoAPI#306 / Nesto#409: autocompletado de direcciones. Best-effort: si falla (Places
        // sin habilitar, red...) devuelve vacío/null y el usuario sigue tecleando a mano.
        public async Task<System.Collections.Generic.List<SugerenciaDireccionModel>> BuscarSugerenciasDireccion(string texto, string sessionToken, string pais = null)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    return new System.Collections.Generic.List<SugerenciaDireccionModel>();
                }
                string parametroPais = string.IsNullOrWhiteSpace(pais) ? string.Empty : $"&pais={Uri.EscapeDataString(pais.Trim())}";
                HttpResponseMessage response = await client.GetAsync(
                    $"Direcciones/Sugerencias?texto={Uri.EscapeDataString(texto ?? string.Empty)}&sessionToken={Uri.EscapeDataString(sessionToken ?? string.Empty)}{parametroPais}");
                if (!response.IsSuccessStatusCode)
                {
                    return new System.Collections.Generic.List<SugerenciaDireccionModel>();
                }
                string json = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<System.Collections.Generic.List<SugerenciaDireccionModel>>(json)
                    ?? new System.Collections.Generic.List<SugerenciaDireccionModel>();
            }
        }

        public async Task<DireccionDetalleModel> LeerDetalleDireccion(string placeId, string sessionToken)
        {
            using (HttpClient client = CrearHttpClient())
            {
                client.BaseAddress = new Uri(configuracion.servidorAPI);
                if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
                {
                    return null;
                }
                HttpResponseMessage response = await client.GetAsync(
                    $"Direcciones/Detalle?placeId={Uri.EscapeDataString(placeId ?? string.Empty)}&sessionToken={Uri.EscapeDataString(sessionToken ?? string.Empty)}");
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }
                string json = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<DireccionDetalleModel>(json);
            }
        }
    }
}

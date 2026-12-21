using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Services
{
    public class BancosService : IBancosService
    {
        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public BancosService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // 13/11/26: el HttpClient sale de la fábrica común (reintentos de GET, token y, sobre todo, el aviso vertical de
        // bloqueos de la base de datos, que se lee en la cadena de manejadores de la fábrica). Sin fábrica (tests
        // antiguos), el cliente a mano de siempre. La dirección base y la autorización las sigue poniendo cada método.
        private HttpClient CrearCliente() => _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();

        public async Task<ContenidoCuaderno43> CargarFicheroCuaderno43(string contenidoFichero)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            try
            {
                string urlConsulta = "Bancos/CargarFichero";

                // Crear el objeto anónimo con los datos del contenido y el usuario
                var contenidoUsuario = new
                {
                    Contenido = contenidoFichero,
                    Usuario = _configuracion.usuario
                };

                // Serializar el objeto anónimo a JSON
                string jsonContent = JsonConvert.SerializeObject(contenidoUsuario);

                // Crear el contenido de la solicitud
                HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

                if (response.IsSuccessStatusCode)
                {
                    string contenido = await response.Content.ReadAsStringAsync();
                    ContenidoCuaderno43? resultado = JsonConvert.DeserializeObject<ContenidoCuaderno43>(contenido);
                    return resultado;
                }
                else
                {
                    string textoError = await response.Content.ReadAsStringAsync();
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido contabilizar", textoError));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<List<MovimientoTPV>> CargarFicheroTarjetas(string contenidoFichero)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            try
            {
                string urlConsulta = "Bancos/CargarFicheroTarjetas";

                // Crear el objeto anónimo con los datos del contenido y el usuario
                var contenidoUsuario = new
                {
                    Contenido = contenidoFichero,
                    Usuario = _configuracion.usuario
                };

                // Serializar el objeto anónimo a JSON
                string jsonContent = JsonConvert.SerializeObject(contenidoUsuario);

                // Crear el contenido de la solicitud
                HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

                if (response.IsSuccessStatusCode)
                {
                    string contenido = await response.Content.ReadAsStringAsync();
                    List<MovimientoTPV>? resultado = JsonConvert.DeserializeObject<List<MovimientoTPV>>(contenido);
                    return resultado;
                }
                else
                {
                    string textoError = await response.Content.ReadAsStringAsync();
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido cargar los movimientos del TPV", textoError));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<int> CrearPunteo(int? apunteBancoId, int? apunteContabilidadId, decimal importePunteo, string simboloPunteo, int? grupoPunteo = null)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            try
            {
                string urlConsulta = "Bancos/PuntearApuntes";

                // Crear el objeto anónimo con los datos del contenido y el usuario
                var datosPunteo = new
                {
                    ApunteBancoId = apunteBancoId,
                    ApunteContabilidadId = apunteContabilidadId,
                    ImportePunteo = importePunteo,
                    SimboloPunteo = simboloPunteo,
                    GrupoPunteo = grupoPunteo,
                    Usuario = _configuracion.usuario
                };

                // Serializar el objeto anónimo a JSON
                string jsonContent = JsonConvert.SerializeObject(datosPunteo);

                // Crear el contenido de la solicitud
                HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

                HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

                if (response.IsSuccessStatusCode)
                {
                    string contenido = await response.Content.ReadAsStringAsync();
                    int punteoId = JsonConvert.DeserializeObject<int>(contenido);
                    return punteoId;
                }
                else
                {
                    string textoError = await response.Content.ReadAsStringAsync();
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido crear el punteo de la conciliación", textoError));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<List<ApunteBancarioDTO>> LeerApuntesBanco(string empresa, string codigo, DateTime fechaDesde, DateTime fechaHasta)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string fechaDesdeFormateada = fechaDesde.ToString("yyyy-MM-dd");
                string fechaHastaFormateada = fechaHasta.ToString("yyyy-MM-dd");
                string urlConsulta = $"Bancos?empresa={empresa}&codigoBanco={codigo}&fechaDesde={fechaDesdeFormateada}&fechaHasta={fechaHastaFormateada}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<ApunteBancarioDTO>? apuntes = JsonConvert.DeserializeObject<List<ApunteBancarioDTO>>(resultado);
                    return apuntes;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se han podido cargar los apuntes del banco", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<BancoDTO> LeerBanco(string entidad, string oficina, string numeroCuenta)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"Bancos?entidad={entidad}&oficina={oficina}&cuenta={numeroCuenta}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    BancoDTO? banco = JsonConvert.DeserializeObject<BancoDTO>(resultado);
                    banco.Codigo = banco.Codigo?.Trim();
                    banco.Nombre = banco.Nombre?.Trim();
                    return banco;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido cargar el banco", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<BancoDTO> LeerBanco(string empresa, string codigo)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"Bancos?empresa={empresa}&codigoBanco={codigo}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    BancoDTO? banco = JsonConvert.DeserializeObject<BancoDTO>(resultado);
                    banco.Codigo = banco.Codigo?.Trim();
                    banco.Nombre = banco.Nombre?.Trim();
                    return banco;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido cargar el banco", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<List<ExtractoProveedorDTO>> LeerExtractoProveedorAsiento(string empresa, int asiento)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"ExtractoProveedores?empresa={empresa}&asiento={asiento}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<ExtractoProveedorDTO>? movimientos = JsonConvert.DeserializeObject<List<ExtractoProveedorDTO>>(resultado);
                    return movimientos;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se han podido cargar los extractos del proveedor para el asiento", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception ex) when (ex is not ErrorApiCajasException)
            {
                throw new Exception("No se han podido cargar los extractos del proveedor para el asiento", ex);
            }
        }

        public async Task<List<ExtractoClienteDTO>> LeerExtractoClienteAsiento(string empresa, int asiento)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"ExtractosCliente?empresa={empresa}&asiento={asiento}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<ExtractoClienteDTO>? movimientos = JsonConvert.DeserializeObject<List<ExtractoClienteDTO>>(resultado);
                    return movimientos;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se han podido cargar los extractos del cliente para el asiento", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception ex) when (ex is not ErrorApiCajasException)
            {
                throw new Exception("No se han podido cargar los extractos del cliente para el asiento", ex);
            }
        }

        public async Task<List<MovimientoTPV>> LeerMovimientosTPV(DateTime fechaCaptura, string tipoDatafono)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string fechaFormateada = fechaCaptura.ToString("yyyy-MM-dd");
                string urlConsulta = $"Bancos/LeerMovimientosTPV?fechaCaptura={fechaFormateada}&tipoDatafono={tipoDatafono}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<MovimientoTPV>? movimientos = JsonConvert.DeserializeObject<List<MovimientoTPV>>(resultado);
                    return movimientos;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se han podido cargar los movimientos de la tarjeta", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception ex) when (ex is not ErrorApiCajasException)
            {
                throw new Exception("No se han podido cargar los movimientos relacioados de la tarjeta", ex);
            }
        }

        public async Task<ObservableCollection<PrepagoDTO>> LeerPrepagosPendientes(decimal importe)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                // Para mostrar punto en vez de coma decimal
                CultureInfo culture = new("en-US");
                string importeFormateado = importe.ToString(culture);
                string urlConsulta = $"Bancos/LeerPrepagoPendientePorImporte?importe={importeFormateado}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<PrepagoDTO>? movimientos = JsonConvert.DeserializeObject<List<PrepagoDTO>>(resultado);
                    return [.. movimientos];
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se han podido cargar los prepagos pendientes", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception ex) when (ex is not ErrorApiCajasException)
            {
                throw new Exception("No se han podido cargar los prepagos pendientes", ex);
            }
        }

        public async Task<string> LeerProveedorPorNif(string nifProveedor)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"Bancos/LeerProveedorPorNif?nifProveedor={nifProveedor}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    string? proveedor = JsonConvert.DeserializeObject<string>(resultado);
                    return proveedor;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido comprobar si existe un proveedor con ese nombre", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<string> LeerProveedorPorNombre(string nombreProveedor)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"Bancos/LeerProveedorPorNombre?nombreProveedor={Uri.EscapeDataString(nombreProveedor ?? string.Empty)}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    string? proveedor = JsonConvert.DeserializeObject<string>(resultado);
                    return proveedor;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido comprobar si existe un proveedor con ese nombre", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<int> NumeroRecibosRemesa(string remesa)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string urlConsulta = $"Bancos/NumeroRecibosRemesa?remesa={remesa}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    int saldo = JsonConvert.DeserializeObject<int>(resultado);
                    return saldo;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido calcular el número de recibos de la remesa", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<ExtractoProveedorDTO> PagoPendienteUnico(string proveedor, decimal importe)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                importe = -importe; // el pago en el banco es negativo
                                    // Establecer la cultura en-US para asegurar que el separador decimal sea un punto
                CultureInfo culture = new("en-US");
                // Formatear la cantidad utilizando la cultura específica
                string importeFormateado = importe.ToString(culture);

                string urlConsulta = $"Bancos/PagoPendienteUnico?proveedor={proveedor}&importe={importeFormateado}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    ExtractoProveedorDTO? pagoPendiente = JsonConvert.DeserializeObject<ExtractoProveedorDTO>(resultado);
                    return pagoPendiente;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido comprobar si existe un pago pendiente a ese proveedor de ese importe", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<SubvencionExpedienteDTO> LeerSubvencionExpediente(string empresa, string expediente, decimal importe)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            string importeFormateado = importe.ToString(CultureInfo.InvariantCulture);
            string urlConsulta = $"Bancos/SubvencionExpediente?empresa={Uri.EscapeDataString(empresa?.Trim() ?? string.Empty)}" +
                $"&expediente={Uri.EscapeDataString(expediente ?? string.Empty)}&importe={importeFormateado}";

            HttpResponseMessage response = await client.GetAsync(urlConsulta);
            string resultado = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new ErrorApiCajasException(ErroresApiCajas.Mensaje($"No se ha podido leer el expediente de subvención {expediente}", resultado));
            }
            return JsonConvert.DeserializeObject<SubvencionExpedienteDTO>(resultado);
        }

        public async Task<PagoMetaPendienteDTO> LeerPagoMetaPendiente(decimal importe, DateTime fecha, string empresa = null)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            string urlConsulta = $"Bancos/PagoMetaPendiente?importe={importe.ToString(CultureInfo.InvariantCulture)}" +
                $"&fecha={fecha:yyyy-MM-dd}" +
                (string.IsNullOrWhiteSpace(empresa) ? string.Empty : $"&empresa={Uri.EscapeDataString(empresa.Trim())}");

            HttpResponseMessage response = await client.GetAsync(urlConsulta);
            string resultado = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido buscar la factura de Meta pendiente de pago", resultado));
            }
            return JsonConvert.DeserializeObject<PagoMetaPendienteDTO>(resultado);
        }

        public async Task<EmbargoNominaPendienteDTO> LeerEmbargoNominaPendiente(decimal importe, DateTime fecha, string empresa = null)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            string urlConsulta = $"Bancos/EmbargoNominaPendiente?importe={importe.ToString(CultureInfo.InvariantCulture)}" +
                $"&fecha={fecha:yyyy-MM-dd}" +
                (string.IsNullOrWhiteSpace(empresa) ? string.Empty : $"&empresa={Uri.EscapeDataString(empresa.Trim())}");

            HttpResponseMessage response = await client.GetAsync(urlConsulta);
            string resultado = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido buscar el embargo de nómina pendiente", resultado));
            }
            return JsonConvert.DeserializeObject<EmbargoNominaPendienteDTO>(resultado);
        }

        public async Task<decimal> SaldoBancoFinal(string entidad, string oficina, string cuenta, DateTime fecha)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string fechaFormateada = fecha.ToString("yyyy-MM-dd");
                string urlConsulta = $"Bancos/SaldoFinal?entidad={entidad}&oficina={oficina}&cuenta={cuenta}&fecha={fechaFormateada}";

                response = await client.GetAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    decimal saldo = JsonConvert.DeserializeObject<decimal>(resultado);
                    return saldo;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido calcular el saldo final del banco", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<decimal> SaldoBancoInicial(string entidad, string oficina, string cuenta, DateTime fecha)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            // Carlos 21/11/24: Agregar autenticación
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            HttpResponseMessage response;

            try
            {
                string fechaFormateada = fecha.ToString("yyyy-MM-dd");
                string urlConsulta = $"Bancos/SaldoInicial?entidad={entidad}&oficina={oficina}&cuenta={cuenta}&fecha={fechaFormateada}";

                response = await client.GetAsync(urlConsulta).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    decimal saldo = JsonConvert.DeserializeObject<decimal>(resultado);
                    return saldo;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido calcular el saldo inicial del banco", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<ConciliacionEliminadaDTO> DeshacerUltimaConciliacion()
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            try
            {
                string urlConsulta = "Bancos/UltimaConciliacion";

                HttpResponseMessage response = await client.DeleteAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    ConciliacionEliminadaDTO? conciliacion = JsonConvert.DeserializeObject<ConciliacionEliminadaDTO>(resultado);
                    return conciliacion;
                }
                else if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return null;
                }
                else
                {
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido deshacer la última conciliación", await response.Content.ReadAsStringAsync()));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<List<ConciliacionEliminadaDTO>> DeshacerConciliacionPorApunte(int apunteContabilidadId)
        {
            using HttpClient client = CrearCliente();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);

            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }

            try
            {
                string urlConsulta = $"Bancos/ConciliacionPorApunte?apunteContabilidadId={apunteContabilidadId}&usuario={_configuracion.usuario}";

                HttpResponseMessage response = await client.DeleteAsync(urlConsulta);

                if (response.IsSuccessStatusCode)
                {
                    string resultado = await response.Content.ReadAsStringAsync();
                    List<ConciliacionEliminadaDTO>? conciliaciones = JsonConvert.DeserializeObject<List<ConciliacionEliminadaDTO>>(resultado);
                    return conciliaciones ?? new List<ConciliacionEliminadaDTO>();
                }
                else
                {
                    string textoError = await response.Content.ReadAsStringAsync();
                    throw new ErrorApiCajasException(ErroresApiCajas.Mensaje("No se ha podido deshacer la conciliación", textoError));
                }
            }
            catch (Exception)
            {
                throw;
            }
        }
    }
}

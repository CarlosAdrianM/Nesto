using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Services
{
    /// <summary>Nesto#669: la ventana «Diario contable» contra api/DiarioContable (patrón ProyectosService).</summary>
    public class DiarioContableService : IDiarioContableService
    {
        internal const string MENSAJE_SIN_PERMISO = "No tiene permiso para usar el Diario contable.";
        internal const string MENSAJE_SERVIDOR_ANTIGUO = "Esta opción necesita la versión nueva del servidor.";

        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory? _clienteApiFactory;

        public DiarioContableService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory? clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        public Task<bool> PuedeUsar()
            => Enviar<bool>(HttpMethod.Get, "DiarioContable/PuedeUsar", null, "No se ha podido comprobar el permiso del Diario contable.");

        public Task<List<DiarioContableModel>> LeerDiarios(string empresa)
            => Enviar<List<DiarioContableModel>>(HttpMethod.Get, $"DiarioContable/Diarios?empresa={Escapar(empresa)}", null, "No se han podido leer los diarios.");

        public Task<List<LineaDiarioModel>> LeerLineas(string empresa, string diario)
            => Enviar<List<LineaDiarioModel>>(HttpMethod.Get, $"DiarioContable/Lineas?empresa={Escapar(empresa)}&diario={Escapar(diario)}", null, "No se han podido leer las líneas del diario.");

        public Task<LineaDiarioModel> Guardar(LineaDiarioModel linea)
            => linea.NumeroOrden == 0
                ? Enviar<LineaDiarioModel>(HttpMethod.Post, "DiarioContable/Lineas", linea, "No se ha podido guardar la línea.")
                : Enviar<LineaDiarioModel>(HttpMethod.Put, $"DiarioContable/Lineas/{linea.NumeroOrden}", linea, "No se ha podido guardar la línea.");

        public Task Borrar(string empresa, int numeroOrden)
            => Enviar<bool>(HttpMethod.Delete, $"DiarioContable/Lineas/{numeroOrden}?empresa={Escapar(empresa)}", null, "No se ha podido borrar la línea.");

        public Task<List<CuentaDiarioModel>> LeerCuentas(string empresa, IReadOnlyCollection<CuentaDiarioConsultaModel> cuentas)
            => Enviar<List<CuentaDiarioModel>>(HttpMethod.Post, "DiarioContable/Cuentas", new { Empresa = empresa, Cuentas = cuentas }, "No se han podido comprobar las cuentas.");

        public Task<ResultadoContabilizarDiarioModel> Contabilizar(PeticionContabilizarDiarioModel peticion)
            => Enviar<ResultadoContabilizarDiarioModel>(HttpMethod.Post, "DiarioContable/Contabilizar", peticion, "No se ha podido contabilizar el diario.", conResultadoEnElError: true);

        private static string Escapar(string? texto) => Uri.EscapeDataString((texto ?? string.Empty).Trim());

        /// <param name="conResultadoEnElError">El 409 de «Contabilizar» trae el mismo cuerpo que cuando va bien, con lo que lo impide.</param>
        private async Task<T> Enviar<T>(HttpMethod metodo, string url, object? cuerpo, string contexto, bool conResultadoEnElError = false) where T : new()
        {
            using (HttpClient client = await CrearCliente())
            using (var peticion = new HttpRequestMessage(metodo, url))
            {
                if (cuerpo != null)
                {
                    peticion.Content = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                }
                using (HttpResponseMessage respuesta = await client.SendAsync(peticion))
                {
                    string body = await respuesta.Content.ReadAsStringAsync();
                    if (respuesta.IsSuccessStatusCode || (conResultadoEnElError && respuesta.StatusCode == HttpStatusCode.Conflict && TraeResultado(body)))
                    {
                        return JsonConvert.DeserializeObject<T>(body) ?? new T();
                    }
                    throw new ErrorApiCajasException(Mensaje(respuesta.StatusCode, body, contexto));
                }
            }
        }

        private static bool TraeResultado(string body)
        {
            try
            {
                return JObject.Parse(body)[nameof(ResultadoContabilizarDiarioModel.Codigo)] != null;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private static string Mensaje(HttpStatusCode estado, string body, string contexto)
        {
            string? detalle = ErroresApiCajas.Detalle(body);
            if (estado == HttpStatusCode.NotFound && (detalle == null || detalle.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return MENSAJE_SERVIDOR_ANTIGUO;
            }
            return !string.IsNullOrWhiteSpace(detalle) ? detalle! : estado == HttpStatusCode.Forbidden ? MENSAJE_SIN_PERMISO : contexto;
        }

        private async Task<HttpClient> CrearCliente()
        {
            HttpClient client = _clienteApiFactory != null ? _clienteApiFactory.Crear() : new HttpClient();
            client.BaseAddress = new Uri(_configuracion.servidorAPI);
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                client.Dispose();
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }
            return client;
        }
    }
}

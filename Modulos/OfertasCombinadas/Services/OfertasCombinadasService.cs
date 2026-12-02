using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.OfertasCombinadas.Interfaces;
using Nesto.Modulos.OfertasCombinadas.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.OfertasCombinadas.Services
{
    public class OfertasCombinadasService : IOfertasCombinadasService
    {
        private readonly IConfiguracion _configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public OfertasCombinadasService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory = null)
        {
            _configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        // Nesto#369: usa el HttpClient de la factory (base + JWT centralizados, usuario en ELMAH).
        // Si la factory no está disponible, conserva EXACTAMENTE la autenticación manual de antes.
        private async Task<HttpClient> CrearClienteAutenticado()
        {
            if (_clienteApiFactory != null)
            {
                return _clienteApiFactory.Crear();
            }

            var client = new HttpClient
            {
                BaseAddress = new Uri(_configuracion.servidorAPI)
            };
            await _servicioAutenticacion.ConfigurarAutorizacion(client);
            return client;
        }

        #region Ofertas Combinadas

        public async Task<List<OfertaCombinadaModel>> GetOfertasCombinadas(string empresa, bool soloActivas = false)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasCombinadas?empresa={empresa}";
            if (soloActivas)
            {
                urlConsulta += "&soloActivas=true";
            }

            HttpResponseMessage response = await client.GetAsync(urlConsulta);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<List<OfertaCombinadaModel>>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaCombinadaModel> CreateOfertaCombinada(OfertaCombinadaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasCombinadas?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaCombinadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaCombinadaModel> UpdateOfertaCombinada(int id, OfertaCombinadaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasCombinadas/{id}?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PutAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaCombinadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaCombinadaModel> DeleteOfertaCombinada(int id)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync($"OfertasCombinadas/{id}");

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaCombinadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        // NestoAPI#289: subgrupos para el combo del detalle (el endpoint ya los devuelve
        // ordenados por grupo + descripción).
        public async Task<List<SubgrupoComboModel>> GetSubgrupos()
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync("Productos/Subgrupos");

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<List<SubgrupoComboModel>>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        #endregion

        #region Ofertas Escalonadas

        public async Task<List<OfertaEscalonadaModel>> GetOfertasEscalonadas(string empresa, bool soloActivas = false)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasEscalonadas?empresa={empresa}";
            if (soloActivas)
            {
                urlConsulta += "&soloActivas=true";
            }

            HttpResponseMessage response = await client.GetAsync(urlConsulta);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<List<OfertaEscalonadaModel>>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaEscalonadaModel> CreateOfertaEscalonada(OfertaEscalonadaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasEscalonadas?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaEscalonadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaEscalonadaModel> UpdateOfertaEscalonada(int id, OfertaEscalonadaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasEscalonadas/{id}?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PutAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaEscalonadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaEscalonadaModel> DeleteOfertaEscalonada(int id)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync($"OfertasEscalonadas/{id}");

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaEscalonadaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        #endregion

        #region Ofertas Permitidas por Familia

        #region Campañas (NestoAPI#423)

        // El usuario NO viaja en la query: la API lo saca del JWT con UsuarioAuditoriaHelper, que
        // es lo correcto (nadie puede firmar una campaña con el nombre de otro).

        public async Task<List<CampanaModel>> GetCampanas(bool incluirCaducadas = false, bool soloCampanas = false)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync($"Campanas?incluirCaducadas={incluirCaducadas}&soloCampanas={soloCampanas}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<CampanaModel>>(contenido) ?? new List<CampanaModel>();
        }

        public async Task<CampanaModel> CreateCampana(CampanaModel campana)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpContent content = new StringContent(JsonConvert.SerializeObject(campana), Encoding.UTF8, "application/json");
            HttpResponseMessage response = await client.PostAsync("Campanas", content);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<CampanaModel>(contenido);
        }

        public async Task<CampanaModel> UpdateCampana(int id, CampanaModel campana)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpContent content = new StringContent(JsonConvert.SerializeObject(campana), Encoding.UTF8, "application/json");
            HttpResponseMessage response = await client.PutAsync($"Campanas/{id}", content);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<CampanaModel>(contenido);
        }

        public async Task DeleteCampana(int id)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync($"Campanas/{id}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }


        public async Task<List<ResumenCampanaModel>> GetNombresDeCampana()
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync("Campanas/Nombres");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<ResumenCampanaModel>>(contenido) ?? new List<ResumenCampanaModel>();
        }

        // Cerrar es preferible a borrar: deja traza de que hubo campana y es reversible.
        public async Task<ResultadoOperacionCampanaModel> CerrarCampana(string nombre, DateTime? fechaFin = null)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string url = $"Campanas/PorNombre/{Uri.EscapeDataString(nombre ?? string.Empty)}/Cerrar";
            if (fechaFin.HasValue)
            {
                url += $"?fechaFin={fechaFin.Value:yyyy-MM-dd}";
            }
            HttpContent content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
            HttpResponseMessage response = await client.PutAsync(url, content);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<ResultadoOperacionCampanaModel>(contenido);
        }

        public async Task<ResultadoOperacionCampanaModel> DeleteCampanaPorNombre(string nombre)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync(
                $"Campanas/PorNombre/{Uri.EscapeDataString(nombre ?? string.Empty)}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<ResultadoOperacionCampanaModel>(contenido);
        }

        #endregion


        #region Ofertas de producto ("6+2")

        public async Task<List<OfertaProductoModel>> GetOfertasProducto(bool incluirCaducadas = false)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync(
                $"OfertasPermitidasProducto?incluirCaducadas={incluirCaducadas}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<List<OfertaProductoModel>>(contenido) ?? new List<OfertaProductoModel>();
        }

        public async Task<OfertaProductoModel> CreateOfertaProducto(OfertaProductoModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpContent content = new StringContent(JsonConvert.SerializeObject(oferta), Encoding.UTF8, "application/json");
            HttpResponseMessage response = await client.PostAsync("OfertasPermitidasProducto", content);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessageOfertaProducto(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<OfertaProductoModel>(contenido);
        }

        public async Task<OfertaProductoModel> UpdateOfertaProducto(int nOrden, OfertaProductoModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpContent content = new StringContent(JsonConvert.SerializeObject(oferta), Encoding.UTF8, "application/json");
            HttpResponseMessage response = await client.PutAsync($"OfertasPermitidasProducto/{nOrden}", content);

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessageOfertaProducto(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<OfertaProductoModel>(contenido);
        }

        /// <summary>
        /// NestoAPI#589 (02/12/26): ¿puede este usuario cambiar la casilla «Acumulable con precio especial»?
        /// Solo Compras y Dirección. Lanza si la llamada falla (incluido el 404 de una API que aún no lo tiene):
        /// el ViewModel deja entonces la casilla habilitada, como antes.
        /// </summary>
        public async Task<bool> PuedeMarcarAcumulable()
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync("OfertasPermitidasProducto/PuedeMarcarAcumulable");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
            string contenido = await response.Content.ReadAsStringAsync();
            return JsonConvert.DeserializeObject<bool>(contenido);
        }

        /// <summary>
        /// El 403 de «solo Compras o Dirección» viene como texto plano: se enseña tal cual, sin el «Error: »
        /// ni las comillas si llegara serializado como cadena JSON.
        /// </summary>
        private static async Task<string> GetErrorMessageOfertaProducto(HttpResponseMessage response)
        {
            if (response.StatusCode != System.Net.HttpStatusCode.Forbidden)
            {
                return await GetErrorMessage(response);
            }
            string texto = (await response.Content.ReadAsStringAsync())?.Trim();
            return TextoPlanoDeError(texto);
        }

        internal static string TextoPlanoDeError(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            if (texto.StartsWith("\"") && texto.EndsWith("\""))
            {
                try { return JsonConvert.DeserializeObject<string>(texto); } catch { return texto; }
            }
            if (texto.StartsWith("{"))
            {
                try
                {
                    JObject json = JsonConvert.DeserializeObject<JObject>(texto);
                    string mensaje = (string)(json?["Message"] ?? json?["message"]);
                    if (!string.IsNullOrWhiteSpace(mensaje)) return mensaje;
                }
                catch { }
            }
            return texto;
        }

        public async Task DeleteOfertaProducto(int nOrden)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync($"OfertasPermitidasProducto/{nOrden}");

            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        #endregion

        public async Task<List<OfertaPermitidaFamiliaModel>> GetOfertasPermitidasFamilia(string empresa)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.GetAsync($"OfertasPermitidasFamilia?empresa={empresa}");

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<List<OfertaPermitidaFamiliaModel>>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaPermitidaFamiliaModel> CreateOfertaPermitidaFamilia(OfertaPermitidaFamiliaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasPermitidasFamilia?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PostAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaPermitidaFamiliaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaPermitidaFamiliaModel> UpdateOfertaPermitidaFamilia(int nOrden, OfertaPermitidaFamiliaCreateModel oferta)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasPermitidasFamilia/{nOrden}?usuario={_configuracion.usuario}";
            string jsonContent = JsonConvert.SerializeObject(oferta);
            HttpContent content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            HttpResponseMessage response = await client.PutAsync(urlConsulta, content);

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaPermitidaFamiliaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        public async Task<OfertaPermitidaFamiliaModel> DeleteOfertaPermitidaFamilia(int nOrden)
        {
            using HttpClient client = await CrearClienteAutenticado();

            HttpResponseMessage response = await client.DeleteAsync($"OfertasPermitidasFamilia/{nOrden}");

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<OfertaPermitidaFamiliaModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        #endregion

        // NestoAPI#233: POST api/OfertasAutorizadas/{tipo}/{id}/InformarVendedores
        public async Task<ResultadoInformarVendedoresModel> InformarVendedores(string tipo, int id, bool esNueva)
        {
            using HttpClient client = await CrearClienteAutenticado();

            string urlConsulta = $"OfertasAutorizadas/{tipo}/{id}/InformarVendedores?esNueva={(esNueva ? "true" : "false")}";
            HttpResponseMessage response = await client.PostAsync(urlConsulta, new StringContent(string.Empty, Encoding.UTF8, "application/json"));

            if (response.IsSuccessStatusCode)
            {
                string contenido = await response.Content.ReadAsStringAsync();
                return JsonConvert.DeserializeObject<ResultadoInformarVendedoresModel>(contenido);
            }
            else
            {
                throw new Exception(await GetErrorMessage(response));
            }
        }

        private static async Task<string> GetErrorMessage(HttpResponseMessage response)
        {
            string textoError = await response.Content.ReadAsStringAsync();
            try
            {
                JObject requestException = JsonConvert.DeserializeObject<JObject>(textoError);
                string errorMostrar = "Error: ";
                if (requestException?["Message"] != null)
                {
                    errorMostrar += requestException["Message"];
                }
                else if (requestException?["message"] != null)
                {
                    errorMostrar += requestException["message"];
                }
                else if (requestException?["exceptionMessage"] != null)
                {
                    errorMostrar += requestException["exceptionMessage"];
                }
                else
                {
                    errorMostrar += textoError;
                }
                return errorMostrar;
            }
            catch
            {
                return textoError;
            }
        }
    }
}

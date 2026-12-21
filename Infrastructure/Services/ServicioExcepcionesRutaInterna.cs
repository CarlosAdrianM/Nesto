using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Services
{
    /// <summary>
    /// NestoAPI 21/12/26 (dbc281c3): excepciones del día de reparto de nuestra ruta contra api/Festivos/RutaInterna. Nesto no
    /// valida nada de negocio: quién escribe (Dirección, Informática, Almacén y Administración) y qué fechas valen lo dice la API.
    /// </summary>
    public interface IServicioExcepcionesRutaInterna
    {
        /// <summary>GET api/Festivos/RutaInterna?desde=: las de esa fecha en adelante, por fecha nominal.</summary>
        /// <exception cref="ExcepcionesRutaInternaException">La API no las ha devuelto (503 = sin tabla todavía).</exception>
        Task<List<ExcepcionRutaInterna>> Leer(DateTime desde);
        /// <summary>POST api/Festivos/RutaInterna: alta (o cambio de la de esa fecha nominal).</summary>
        /// <exception cref="ExcepcionesRutaInternaException">400 con el motivo, 403 sin permiso, 503 sin tabla.</exception>
        Task<ExcepcionRutaInterna> Guardar(PeticionExcepcionRutaInterna peticion);
        /// <summary>DELETE api/Festivos/RutaInterna/{fechaNominal}.</summary>
        /// <exception cref="ExcepcionesRutaInternaException">400 si ya ha pasado, 403, 404, 503.</exception>
        Task Borrar(DateTime fechaNominal);
    }

    public class ServicioExcepcionesRutaInterna : IServicioExcepcionesRutaInterna
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioExcepcionesRutaInterna(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory;
        }

        public async Task<List<ExcepcionRutaInterna>> Leer(DateTime desde)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync("Festivos/RutaInterna?desde=" + Fecha(desde)).ConfigureAwait(false);
                string json = await LeerRespuesta(response).ConfigureAwait(false);
                return JsonConvert.DeserializeObject<List<ExcepcionRutaInterna>>(json) ?? new List<ExcepcionRutaInterna>();
            }
        }

        public async Task<ExcepcionRutaInterna> Guardar(PeticionExcepcionRutaInterna peticion)
        {
            if (peticion == null)
            {
                throw new ArgumentNullException(nameof(peticion));
            }
            var cuerpo = new PeticionExcepcionRutaInterna
            {
                FechaNominal = peticion.FechaNominal?.Date,
                FechaReparto = peticion.FechaReparto?.Date,
                Motivo = peticion.Motivo?.Trim()
            };
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                var contenido = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync("Festivos/RutaInterna", contenido).ConfigureAwait(false);
                string json = await LeerRespuesta(response).ConfigureAwait(false);
                return JsonConvert.DeserializeObject<ExcepcionRutaInterna>(json);
            }
        }

        public async Task Borrar(DateTime fechaNominal)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.DeleteAsync("Festivos/RutaInterna/" + Fecha(fechaNominal)).ConfigureAwait(false);
                _ = await LeerRespuesta(response).ConfigureAwait(false);
            }
        }

        internal static string Fecha(DateTime fecha) => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static async Task<string> LeerRespuesta(HttpResponseMessage response)
        {
            string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                int codigo = (int)response.StatusCode;
                string motivo = codigo == 503
                    ? TextosExcepcionRutaInterna.NO_DISPONIBLE
                    : codigo == 404 && string.IsNullOrWhiteSpace(json)
                        ? "Ese cambio ya no está: puede que otra persona lo haya quitado."
                        : ServicioEtiquetasHueco.Motivo(json, codigo);
                throw new ExcepcionesRutaInternaException(motivo, codigo);
            }
            return json;
        }
    }
}

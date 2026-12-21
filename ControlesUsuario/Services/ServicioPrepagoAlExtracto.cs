using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    /// <summary>
    /// Carlos 21/12/26: lo que contesta POST api/Prepagos/{id}/PasarAlExtracto (ResultadoPrepagoAlExtractoDTO de la API). En el ensayo,
    /// lo que haría y la frase para confirmar; en real, además el asiento.
    /// </summary>
    public class ResultadoPrepagoAlExtracto
    {
        public bool Ensayo { get; set; }
        public int PrepagoId { get; set; }
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public decimal Importe { get; set; }
        public string CuentaContable { get; set; }
        public string NombreCuenta { get; set; }
        public DateTime Fecha { get; set; }
        public string Concepto { get; set; }
        public int? Asiento { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>
    /// Carlos 21/12/26: «Pasar al extracto» un prepago sin facturar del pedido (contabiliza el cobro a cuenta del cliente, reservado al
    /// pedido, y lo quita del pedido). Solo Administración, Dirección e Informática (la API da 403 al resto).
    /// </summary>
    public interface IServicioPrepagoAlExtracto
    {
        /// <summary>Si la API dice que no (403/404/409/400), InvalidOperationException con su texto tal cual.</summary>
        Task<ResultadoPrepagoAlExtracto> PasarAlExtracto(int prepagoId, bool ensayo);
    }

    public class ServicioPrepagoAlExtracto : IServicioPrepagoAlExtracto
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioPrepagoAlExtracto(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public async Task<ResultadoPrepagoAlExtracto> PasarAlExtracto(int prepagoId, bool ensayo)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(JsonConvert.SerializeObject(new { Ensayo = ensayo }), Encoding.UTF8, "application/json"))
            using (HttpResponseMessage respuesta = await client.PostAsync($"Prepagos/{prepagoId}/PasarAlExtracto", contenido).ConfigureAwait(false))
            {
                string texto = await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(ServicioEnvioCorreoDocumentos.MensajeDeError(texto));
                }
                return JsonConvert.DeserializeObject<ResultadoPrepagoAlExtracto>(texto) ?? new ResultadoPrepagoAlExtracto();
            }
        }
    }
}

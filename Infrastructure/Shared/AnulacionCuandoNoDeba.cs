using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// Anular una ficha cuando deje de tener deuda (Carlos 28/12/26): lo común de los dos sitios que lo ofrecen, la ficha comercial y
    /// «Quitar de mi listado» de los rapports. Si la API contesta 400 con Codigo CLIENTE_NO_ANULABLE y details.puedeAnularCuandoNoDeba, se
    /// pregunta y, con «Sí», se pide con POST Clientes/{empresa}/{cliente}/AnulacionPendiente: la anula sola el proceso de la noche.
    /// </summary>
    public static class AnulacionCuandoNoDeba
    {
        public const string TITULO = "Anular cuando no tenga deuda";
        public const string MENSAJE_PEDIDA = "La ficha se anulará sola cuando deje de tener deuda. Mientras tanto sigue activa.";
        private const string CODIGO_NO_ANULABLE = "CLIENTE_NO_ANULABLE";

        /// <summary>Si la respuesta de la API es que no se puede anular pero se puede pedir para cuando no deba. Con una API anterior, no.</summary>
        public static bool SeOfrece(HttpStatusCode estado, string cuerpo)
        {
            JObject json = estado == HttpStatusCode.BadRequest ? Leer(cuerpo) : null;
            return string.Equals(json?["Codigo"]?.ToString(), CODIGO_NO_ANULABLE, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Detalle(json, "puedeAnularCuandoNoDeba"), bool.TrueString, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>El contacto que la API iba a anular, o null si no lo dice.</summary>
        public static string Contacto(string cuerpo)
        {
            string contacto = Detalle(Leer(cuerpo), "contacto")?.Trim();
            return string.IsNullOrEmpty(contacto) ? null : contacto;
        }

        public static string TextoPregunta(string motivoApi)
            => $"No se puede anular ahora: {motivoApi?.Trim()}{Environment.NewLine}{Environment.NewLine}¿Quiere que se anule sola cuando deje de tener deuda?";

        /// <summary>La pide. Lanza con el mensaje de la API si no deja o falla.</summary>
        public static async Task<RespuestaAnulacionPendiente> PedirAsync(IClienteApiFactory fabrica, string empresa, string cliente, string contacto,
            string motivo, string comentario)
        {
            using (HttpClient client = fabrica.Crear())
            {
                string cuerpo = JsonConvert.SerializeObject(new { Contacto = contacto?.Trim(), Motivo = motivo, Comentario = comentario });
                HttpResponseMessage respuesta = await client.PostAsync($"Clientes/{Escapar(empresa)}/{Escapar(cliente)}/AnulacionPendiente",
                    new StringContent(cuerpo, Encoding.UTF8, "application/json"));
                await LanzarSiFallaAsync(respuesta);
                return JsonConvert.DeserializeObject<RespuestaAnulacionPendiente>(await respuesta.Content.ReadAsStringAsync());
            }
        }

        public static async Task LanzarSiFallaAsync(HttpResponseMessage respuesta)
        {
            if (respuesta.IsSuccessStatusCode)
            {
                return;
            }
            string cuerpo = await respuesta.Content.ReadAsStringAsync();
            throw new Exception(string.IsNullOrWhiteSpace(cuerpo) ? $"El servidor ha contestado {(int)respuesta.StatusCode}." : HttpErrorHelper.ParsearErrorHttp(cuerpo));
        }

        private static string Escapar(string valor) => Uri.EscapeDataString(valor?.Trim() ?? string.Empty);

        private static string Detalle(JObject json, string nombre) => (json?["details"] as JObject)?[nombre]?.ToString();

        private static JObject Leer(string cuerpo)
        {
            if (string.IsNullOrWhiteSpace(cuerpo))
            {
                return null;
            }
            try
            {
                return JObject.Parse(cuerpo);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>POST Clientes/{empresa}/{cliente}/AnulacionPendiente.</summary>
    public class RespuestaAnulacionPendiente
    {
        public int Id { get; set; }
        public bool YaEstaba { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>La API no deja anular (deuda o productos sin servir), pero se puede pedir para cuando no deba. El mensaje es el de la API.</summary>
    public class ClienteNoAnulableException : Exception
    {
        public ClienteNoAnulableException(string mensaje, string contacto) : base(mensaje)
        {
            Contacto = contacto;
        }

        /// <summary>El contacto que se iba a anular, o null si la API no lo dice.</summary>
        public string Contacto { get; }
    }
}

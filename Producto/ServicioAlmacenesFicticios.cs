using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto
{
    /// <summary>
    /// Nesto#651 (gemela de NestoAPI#894): los almacenes ficticios (de los vendedores, PRV, AMZ, EXT…), lo que tiene cada uno y meter o sacar
    /// SIEMPRE contra el almacén propio. Quién ve y quién puede traspasar lo decide la API (PuedeTraspasar, AlmacenContra, MotivoNoPuedeTraspasar):
    /// Nesto no repite la regla. Contrato en NestoAPI docs/claude/inventario-stock.md («Almacenes ficticios de vendedores»).
    /// </summary>
    public interface IServicioAlmacenesFicticios
    {
        /// <exception cref="AlmacenesFicticiosApiException">La API no lo ha devuelto (403…).</exception>
        Task<List<AlmacenFicticio>> Listar();
        /// <exception cref="AlmacenesFicticiosApiException">403 si no lo puede ver; 404 si no es un ficticio activo.</exception>
        Task<ExistenciasAlmacenFicticio> Existencias(string codigo);
        /// <summary>POST api/AlmacenesFicticios/Traspasos?ensayo=: con ensayo no escribe nada (propone huecos y enseña los saldos que quedarán).</summary>
        /// <exception cref="AlmacenesFicticiosApiException">400, 403, 404 o 409 con el mensaje de la API.</exception>
        Task<ResultadoTraspasoFicticio> Traspasar(TraspasoAlmacenFicticio peticion, bool ensayo);
    }

    /// <summary>Un error de la API de almacenes ficticios: el texto (de usted) tal cual y su código de estado.</summary>
    public class AlmacenesFicticiosApiException : Exception
    {
        public AlmacenesFicticiosApiException(string mensaje, HttpStatusCode? estado = null) : base(mensaje)
        {
            Estado = estado;
        }

        public HttpStatusCode? Estado { get; }
        /// <summary>409: el stock o el hueco han cambiado mientras se guardaba (recargar y repetir).</summary>
        public bool HaCambiado => Estado == HttpStatusCode.Conflict;
    }

    /// <summary>NestoAPI#894: AlmacenFicticioDTO.</summary>
    public class AlmacenFicticio
    {
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        /// <summary>Vendedor, SoloAlmacen, Amazon u Otro.</summary>
        public string Tipo { get; set; }
        public bool EsDeVendedor { get; set; }
        public List<string> Vendedores { get; set; } = new List<string>();
        public bool EsSuyo { get; set; }
        public bool PuedeTraspasar { get; set; }
        /// <summary>ALG, REI, ALC o null: el almacén propio contra el que se mete y se saca.</summary>
        public string AlmacenContra { get; set; }
        public string MotivoNoPuedeTraspasar { get; set; }
        public bool PermiteNegativo { get; set; }

        [JsonIgnore]
        public string Texto
        {
            get
            {
                string texto = string.IsNullOrWhiteSpace(Descripcion) ? Codigo?.Trim() : $"{Codigo?.Trim()} - {Descripcion.Trim()}";
                string vendedores = Vendedores == null ? null : string.Join(", ", Vendedores.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()));
                return string.IsNullOrEmpty(vendedores) ? texto : $"{texto} ({vendedores})";
            }
        }

        public override string ToString() => Texto;
    }

    /// <summary>NestoAPI#894: ExistenciasAlmacenFicticioDTO (saldo ≠ 0, sin costes ni precios).</summary>
    public class ExistenciasAlmacenFicticio
    {
        public string Almacen { get; set; }
        public string Descripcion { get; set; }
        public List<ExistenciaAlmacenFicticio> Productos { get; set; } = new List<ExistenciaAlmacenFicticio>();
        public int NumeroProductos { get; set; }
        public int TotalUnidades { get; set; }
    }

    /// <summary>NestoAPI#894: ExistenciaAlmacenFicticioDTO.</summary>
    public class ExistenciaAlmacenFicticio
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string Familia { get; set; }
        public string NombreFamilia { get; set; }
        public int Unidades { get; set; }
    }

    /// <summary>NestoAPI#894: TraspasoAlmacenFicticioDTO.</summary>
    public class TraspasoAlmacenFicticio
    {
        public const string ENTREGAR = "Entregar";
        public const string RECOGER = "Recoger";
        public const int LONGITUD_COMENTARIO = 500;

        public string AlmacenFicticio { get; set; }
        /// <summary>«Entregar» (del almacén propio al ficticio) o «Recoger» (del ficticio al propio).</summary>
        public string Sentido { get; set; }
        public List<LineaTraspasoFicticio> Lineas { get; set; } = new List<LineaTraspasoFicticio>();
        public string Comentario { get; set; }
        /// <summary>La misma clave → la misma respuesta (un doble clic no repite el traspaso).</summary>
        public Guid? Clave { get; set; }
    }

    /// <summary>NestoAPI#894: LineaTraspasoFicticioDTO (el hueco solo al entregar desde Algete; sin él, la API lo propone).</summary>
    public class LineaTraspasoFicticio
    {
        public string Producto { get; set; }
        public int Cantidad { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Pasillo { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Fila { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Columna { get; set; }
    }

    /// <summary>NestoAPI#894: ResultadoTraspasoFicticioDTO.</summary>
    public class ResultadoTraspasoFicticio
    {
        public bool Ensayo { get; set; }
        public int? NumeroTraspaso { get; set; }
        public string AlmacenFicticio { get; set; }
        public string AlmacenPropio { get; set; }
        public string Sentido { get; set; }
        public List<LineaTraspasoFicticioHecha> Lineas { get; set; } = new List<LineaTraspasoFicticioHecha>();
        public List<SaldoAlmacenFicticio> Saldos { get; set; } = new List<SaldoAlmacenFicticio>();
        public int UnidadesPendientesDeUbicar { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>NestoAPI#894: LineaTraspasoFicticioHechaDTO.</summary>
    public class LineaTraspasoFicticioHecha
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public int Cantidad { get; set; }
        public string Pasillo { get; set; }
        public string Fila { get; set; }
        public string Columna { get; set; }
        public string Hueco { get; set; }
        public bool HuecoPropuesto { get; set; }
        public int PendienteDeUbicar { get; set; }
    }

    /// <summary>NestoAPI#894: SaldoAlmacenFicticioDTO (lo que queda en el ficticio de cada producto del traspaso).</summary>
    public class SaldoAlmacenFicticio
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public int Unidades { get; set; }
    }

    public class ServicioAlmacenesFicticios : IServicioAlmacenesFicticios
    {
        public const string RUTA = "AlmacenesFicticios";
        public const string MENSAJE_SIN_API = "El servidor todavía no tiene los almacenes ficticios.";
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioAlmacenesFicticios(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        internal static string UrlExistencias(string codigo) => $"{RUTA}/{Uri.EscapeDataString((codigo ?? string.Empty).Trim())}/Existencias";

        internal static string UrlTraspasos(bool ensayo) => $"{RUTA}/Traspasos?ensayo={(ensayo ? "true" : "false")}";

        public Task<List<AlmacenFicticio>> Listar() => Enviar<List<AlmacenFicticio>>(HttpMethod.Get, RUTA, null);

        public Task<ExistenciasAlmacenFicticio> Existencias(string codigo) => Enviar<ExistenciasAlmacenFicticio>(HttpMethod.Get, UrlExistencias(codigo), null);

        public Task<ResultadoTraspasoFicticio> Traspasar(TraspasoAlmacenFicticio peticion, bool ensayo)
            => Enviar<ResultadoTraspasoFicticio>(HttpMethod.Post, UrlTraspasos(ensayo), peticion);

        /// <summary>
        /// PURA. El texto del error de la API tal cual: el «message» de {error:{code, message}} (sin el código delante, que no es para el
        /// usuario), el «Message» de Web API o lo que sepa leer <see cref="HttpErrorHelper"/>.
        /// </summary>
        internal static string TextoError(string json, HttpStatusCode estado)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return estado == HttpStatusCode.NotFound ? MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).";
            }
            try
            {
                if (JToken.Parse(json) is JObject objeto)
                {
                    string mensaje = (objeto["error"] as JObject)?["message"]?.ToString() ?? objeto["Message"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(mensaje))
                    {
                        return mensaje.Trim();
                    }
                }
            }
            catch (JsonException)
            {
                // No es JSON: lo lee el helper común (devuelve el texto tal cual)
            }
            return HttpErrorHelper.ParsearErrorHttp(json);
        }

        private async Task<T> Enviar<T>(HttpMethod metodo, string url, object cuerpo)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                using (HttpRequestMessage peticion = new HttpRequestMessage(metodo, url))
                {
                    if (cuerpo != null)
                    {
                        peticion.Content = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                    }
                    HttpResponseMessage response = await client.SendAsync(peticion).ConfigureAwait(false);
                    string json = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new AlmacenesFicticiosApiException(TextoError(json, response.StatusCode), response.StatusCode);
                    }
                    return JsonConvert.DeserializeObject<T>(json);
                }
            }
        }
    }
}

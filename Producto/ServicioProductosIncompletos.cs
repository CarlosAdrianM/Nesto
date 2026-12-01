using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Nesto.Infrastructure.Contracts;

namespace Nesto.Modules.Producto
{
    /// <summary>
    /// Nesto#653 (gemela de NestoAPI#902): unidades incompletas («Sacar una pieza» de un producto sin que sea un inventario, completarla,
    /// darla de baja y reimprimir su etiqueta). Permisos y validaciones los decide la API (api/Almacen/ProductosIncompletos): Nesto no los
    /// repite y enseña sus mensajes tal cual. Contrato en NestoAPI docs/claude/inventario-stock.md («Productos incompletos»).
    /// </summary>
    public interface IServicioProductosIncompletos
    {
        /// <summary>GET api/Almacen/ProductosIncompletos?soloVivos=&amp;almacen=&amp;producto=.</summary>
        Task<ListadoProductosIncompletos> Listar(bool soloVivos, string almacen, string producto);
        /// <summary>GET api/Almacen/ProductosIncompletos/{id}.</summary>
        Task<ProductoIncompleto> Leer(int id);
        /// <summary>GET …/PiezasSacadas?producto=: lo que ya se ha sacado alguna vez de ese producto (para proponerlo).</summary>
        Task<List<PiezaSacada>> PiezasSacadas(string producto);
        /// <summary>POST …/SacarPieza?ensayo=.</summary>
        Task<ResultadoProductoIncompleto> SacarPieza(SacarPiezaPeticion peticion, bool ensayo);
        /// <summary>POST …/{id}/Completar?ensayo=.</summary>
        Task<ResultadoProductoIncompleto> Completar(int id, CompletarProductoIncompletoPeticion peticion, bool ensayo);
        /// <summary>POST …/{id}/Baja?ensayo=.</summary>
        Task<ResultadoProductoIncompleto> Baja(int id, string motivo, bool ensayo);
        /// <summary>POST …/{id}/Etiqueta: la vuelve a imprimir.</summary>
        Task<EtiquetaIncompleto> ReimprimirEtiqueta(int id);
    }

    /// <summary>Un error de la API de productos incompletos: el texto (de usted) tal cual y su código de estado.</summary>
    public class ProductosIncompletosApiException : Exception
    {
        public ProductosIncompletosApiException(string mensaje, HttpStatusCode? estado = null) : base(mensaje)
        {
            Estado = estado;
        }

        public HttpStatusCode? Estado { get; }
        /// <summary>409: la ficha ya está cerrada o algo ha cambiado al guardar (releer).</summary>
        public bool HaCambiado => Estado == HttpStatusCode.Conflict;
    }

    /// <summary>NestoAPI#902: ProductoIncompletoDTO.</summary>
    public class ProductoIncompleto
    {
        public const string ESTADO_INCOMPLETO = "Incompleto";

        public int Id { get; set; }
        public string Empresa { get; set; }
        public string Almacen { get; set; }
        public string AlmacenIncompletos { get; set; }
        public string ProductoDonante { get; set; }
        public string NombreDonante { get; set; }
        public string NumeroSerie { get; set; }
        public string Pieza { get; set; }
        public string NombrePieza { get; set; }
        public int Cantidad { get; set; }
        public int? Pedido { get; set; }
        public string Comentario { get; set; }
        public string HuecoOrigen { get; set; }
        public string HuecoDestino { get; set; }
        public string Estado { get; set; }
        public string Usuario { get; set; }
        public DateTime Fecha { get; set; }
        public int? Traspaso { get; set; }
        public DateTime? FechaCierre { get; set; }
        public string UsuarioCierre { get; set; }
        public string MotivoCierre { get; set; }
        public int? TraspasoCierre { get; set; }
        public decimal? PvpDonante { get; set; }
        public decimal? ValorPvp { get; set; }
        public int Dias { get; set; }
        public string Donde { get; set; }
        public string CodigoEtiqueta { get; set; }
        public bool EstaViva { get; set; }

        /// <summary>«43415 CABLE PORTAAGUJAS» y, si falta más de una, «(×2)».</summary>
        [JsonIgnore]
        public string TextoPieza
        {
            get
            {
                string texto = string.IsNullOrWhiteSpace(NombrePieza) ? Pieza?.Trim() : $"{Pieza?.Trim()} {NombrePieza.Trim()}";
                return Cantidad > 1 ? $"{texto} (×{Cantidad})" : texto;
            }
        }
    }

    /// <summary>NestoAPI#902: ListadoProductosIncompletosDTO.</summary>
    public class ListadoProductosIncompletos
    {
        public List<ProductoIncompleto> Fichas { get; set; } = new List<ProductoIncompleto>();
        public int Total { get; set; }
        public int UnidadesIncompletas { get; set; }
        public decimal ValorPvp { get; set; }
    }

    /// <summary>NestoAPI#902: PiezaSacadaDTO (para proponer, no es una composición).</summary>
    public class PiezaSacada
    {
        public string Pieza { get; set; }
        public string Nombre { get; set; }
        public int Veces { get; set; }
        public int Unidades { get; set; }
        public DateTime UltimaVez { get; set; }

        [JsonIgnore]
        public string Texto => $"{Pieza?.Trim()} {Nombre?.Trim()} — {Veces} {(Veces == 1 ? "vez" : "veces")}, la última el {UltimaVez.ToString("dd/MM/yy", CultureInfo.GetCultureInfo("es-ES"))}";

        public override string ToString() => Texto;
    }

    /// <summary>NestoAPI#902: SacarPiezaDTO.</summary>
    public class SacarPiezaPeticion
    {
        public const int LONGITUD_COMENTARIO = 500;

        public string Almacen { get; set; }
        public string ProductoDonante { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Pasillo { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Fila { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Columna { get; set; }
        public string NumeroSerie { get; set; }
        public string Pieza { get; set; }
        public int Cantidad { get; set; }
        public int? Pedido { get; set; }
        public string Comentario { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string HuecoDestino { get; set; }
        /// <summary>La misma clave → la misma ficha, sin repetir nada (doble clic o reintento).</summary>
        public Guid? Clave { get; set; }
    }

    /// <summary>NestoAPI#902: CompletarProductoIncompletoDTO (el hueco es el de la PIEZA que llega, en Algete).</summary>
    public class CompletarProductoIncompletoPeticion
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Pasillo { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Fila { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Columna { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Comentario { get; set; }
    }

    /// <summary>NestoAPI#902: ApunteProductoIncompletoDTO.</summary>
    public class ApunteProductoIncompleto
    {
        public string Diario { get; set; }
        public string Almacen { get; set; }
        public string Producto { get; set; }
        public int Cantidad { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>NestoAPI#902: EtiquetaIncompletoDTO.</summary>
    public class EtiquetaIncompleto
    {
        public List<string> Lineas { get; set; } = new List<string>();
        public string Codigo { get; set; }
        public string Impresora { get; set; }
        public bool Impresa { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>NestoAPI#902: ResultadoProductoIncompletoDTO (Sacar, Completar y Baja; también en ensayo).</summary>
    public class ResultadoProductoIncompleto
    {
        public bool Ensayo { get; set; }
        public string Operacion { get; set; }
        public ProductoIncompleto Ficha { get; set; }
        public List<int> FichasCerradas { get; set; } = new List<int>();
        public int? NumeroTraspaso { get; set; }
        public bool UnidadMovida { get; set; }
        public List<ApunteProductoIncompleto> Apuntes { get; set; } = new List<ApunteProductoIncompleto>();
        public string Hueco { get; set; }
        public bool HuecoPropuesto { get; set; }
        public int UnidadesPendientesDeUbicar { get; set; }
        public EtiquetaIncompleto Etiqueta { get; set; }
        public bool AvisoCompras { get; set; }
        public string Mensaje { get; set; }
    }

    public class ServicioProductosIncompletos : IServicioProductosIncompletos
    {
        public const string RUTA = "Almacen/ProductosIncompletos";
        public const string MENSAJE_SIN_API = "El servidor todavía no tiene las unidades incompletas.";
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioProductosIncompletos(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        private static string Ensayo(bool ensayo) => ensayo ? "true" : "false";

        internal static string UrlListado(bool soloVivos, string almacen, string producto)
        {
            string url = $"{RUTA}?soloVivos={Ensayo(soloVivos)}";
            if (!string.IsNullOrWhiteSpace(almacen))
            {
                url += "&almacen=" + Uri.EscapeDataString(almacen.Trim());
            }
            if (!string.IsNullOrWhiteSpace(producto))
            {
                url += "&producto=" + Uri.EscapeDataString(producto.Trim());
            }
            return url;
        }

        public Task<ListadoProductosIncompletos> Listar(bool soloVivos, string almacen, string producto)
            => Enviar<ListadoProductosIncompletos>(HttpMethod.Get, UrlListado(soloVivos, almacen, producto), null);

        public Task<ProductoIncompleto> Leer(int id)
            => Enviar<ProductoIncompleto>(HttpMethod.Get, $"{RUTA}/{id.ToString(CultureInfo.InvariantCulture)}", null);

        public Task<List<PiezaSacada>> PiezasSacadas(string producto)
            => Enviar<List<PiezaSacada>>(HttpMethod.Get, $"{RUTA}/PiezasSacadas?producto={Uri.EscapeDataString((producto ?? string.Empty).Trim())}", null);

        public Task<ResultadoProductoIncompleto> SacarPieza(SacarPiezaPeticion peticion, bool ensayo)
            => Enviar<ResultadoProductoIncompleto>(HttpMethod.Post, $"{RUTA}/SacarPieza?ensayo={Ensayo(ensayo)}", peticion);

        public Task<ResultadoProductoIncompleto> Completar(int id, CompletarProductoIncompletoPeticion peticion, bool ensayo)
            => Enviar<ResultadoProductoIncompleto>(HttpMethod.Post, $"{RUTA}/{id.ToString(CultureInfo.InvariantCulture)}/Completar?ensayo={Ensayo(ensayo)}",
                peticion ?? new CompletarProductoIncompletoPeticion());

        public Task<ResultadoProductoIncompleto> Baja(int id, string motivo, bool ensayo)
            => Enviar<ResultadoProductoIncompleto>(HttpMethod.Post, $"{RUTA}/{id.ToString(CultureInfo.InvariantCulture)}/Baja?ensayo={Ensayo(ensayo)}",
                new { Motivo = motivo });

        public Task<EtiquetaIncompleto> ReimprimirEtiqueta(int id)
            => Enviar<EtiquetaIncompleto>(HttpMethod.Post, $"{RUTA}/{id.ToString(CultureInfo.InvariantCulture)}/Etiqueta", new { });

        /// <summary>PURA. El texto del error de la API tal cual (sin el código delante, que no es para el usuario).</summary>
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
                        throw new ProductosIncompletosApiException(TextoError(json, response.StatusCode), response.StatusCode);
                    }
                    return JsonConvert.DeserializeObject<T>(json);
                }
            }
        }
    }
}

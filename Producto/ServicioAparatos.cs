using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto
{
    /// <summary>
    /// NestoAPI#913 (corte 1): la historia de un aparato por número de serie y los descuadres entre el registro (ventana de
    /// Alquileres) y lo que dicen los movimientos. SOLO LECTURA: la situación la calcula la API, Nesto solo la enseña.
    /// </summary>
    public interface IServicioAparatos
    {
        /// <summary>GET api/Aparatos/Historia. Lanza <see cref="AparatosApiException"/> con el mensaje de la API si falla (404, 403…).</summary>
        Task<HistoriaAparato> LeerHistoria(string producto, string numeroSerie);

        /// <summary>GET api/Aparatos/Descuadres. Lanza <see cref="AparatosApiException"/> si falla.</summary>
        Task<InformeDescuadresAparatos> LeerDescuadres(bool soloListaAlquileres);

        // NestoAPI#913 (30/12/26): pasar un producto a inmovilizado eligiendo la serie
        /// <summary>GET api/Aparatos/Inmovilizados/PuedeCrear.</summary>
        Task<bool> PuedeCrearInmovilizado();
        /// <summary>GET api/Aparatos/Inmovilizados/Candidatos: las series que se pueden elegir y el stock por almacén.</summary>
        Task<CandidatosInmovilizado> LeerCandidatosInmovilizado(string producto);
        /// <summary>GET api/Aparatos/Inmovilizados/Grupos: los grupos de amortización con el propuesto para esos meses.</summary>
        Task<GruposAltaInmovilizado> LeerGruposInmovilizado(int? meses);
        /// <summary>POST api/Aparatos/Inmovilizados/Crear. Con <paramref name="ensayo"/>, solo dice lo que haría.</summary>
        Task<ResultadoAltaInmovilizado> CrearInmovilizado(PeticionAltaInmovilizado peticion, bool ensayo);
    }

    public class AparatosApiException : Exception
    {
        public AparatosApiException(string mensaje, HttpStatusCode? estado = null, string codigo = null) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
        }

        /// <summary>El código de la API («SERIE_NO_CONOCIDA»…); null si no lo da.</summary>
        public string Codigo { get; }

        public HttpStatusCode? Estado { get; }
    }

    /// <summary>NestoAPI#913: HistoriaAparatoDTO (solo lo que se enseña).</summary>
    public class HistoriaAparato
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string NumeroSerie { get; set; }
        public string Situacion { get; set; }
        public string TextoSituacion { get; set; }
        public RegistroAparato Registro { get; set; }
        public List<int> OtrosRegistros { get; set; } = new List<int>();
        public bool EnTablaNumerosSerie { get; set; }
        public List<MovimientoAparato> Movimientos { get; set; } = new List<MovimientoAparato>();
    }

    public class RegistroAparato
    {
        public int Numero { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string NombreCliente { get; set; }
        public string Inmovilizado { get; set; }
        public string SituacionSegunRegistro { get; set; }
    }

    public class MovimientoAparato
    {
        public DateTime? Fecha { get; set; }
        public string Tipo { get; set; }
        public string Documento { get; set; }
        public string Tercero { get; set; }
        public string NombreTercero { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>NestoAPI#913: InformeDescuadresAparatosDTO.</summary>
    public class InformeDescuadresAparatos
    {
        public bool SoloListaAlquileres { get; set; }
        public int TotalDescuadres { get; set; }
        public string Aviso { get; set; }
        public List<DescuadreAparato> Descuadres { get; set; } = new List<DescuadreAparato>();
        public List<ResumenProductoAparatos> Productos { get; set; } = new List<ResumenProductoAparatos>();
    }

    public class DescuadreAparato
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string NumeroSerie { get; set; }
        public string Motivo { get; set; }
        public string TextoMotivo { get; set; }
        public List<string> Motivos { get; set; } = new List<string>();
        public string SituacionSegunRegistro { get; set; }
        public string SituacionCalculada { get; set; }
        public string TextoSituacion { get; set; }
        public List<int> Registros { get; set; } = new List<int>();
        public List<string> OtrasFormasDeLaSerie { get; set; } = new List<string>();
        public string GrupoSerie { get; set; }

        /// <summary>Si tiene alguna fila en el registro (CabAlquileres) a la que ir.</summary>
        public bool TieneRegistro => Registros != null && Registros.Count > 0;
    }

    public class ResumenProductoAparatos
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public int StockContableTotal { get; set; }
        public int EnStockSegunRegistro { get; set; }
        public int EnStockSegunMovimientos { get; set; }
        public int Diferencia { get; set; }
        public int DiferenciaStockContable { get; set; }
    }

    public class CodigoAltaInmovilizado
    {
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        public string Texto => string.IsNullOrWhiteSpace(Descripcion) ? Codigo : $"{Codigo} · {Descripcion.Trim()}";
    }

    public class GrupoInmovilizado
    {
        public string Numero { get; set; }
        public string Descripcion { get; set; }
        public int? Meses { get; set; }
        public string CuentaInmovilizado { get; set; }
        public string Texto => $"{Numero} {Descripcion?.Trim()}" + (Meses.HasValue ? $" · {Meses} meses" : string.Empty);
    }

    public class GruposAltaInmovilizado
    {
        public List<GrupoInmovilizado> Grupos { get; set; } = new List<GrupoInmovilizado>();
        public string GrupoPropuesto { get; set; }
        public string Motivo { get; set; }
        public string CentroCostePropuesto { get; set; }
        public List<CodigoAltaInmovilizado> CentrosCoste { get; set; } = new List<CodigoAltaInmovilizado>();
        public List<CodigoAltaInmovilizado> Delegaciones { get; set; } = new List<CodigoAltaInmovilizado>();
    }

    public class HuecoInmovilizado
    {
        public string Pasillo { get; set; }
        public string Fila { get; set; }
        public string Columna { get; set; }
        public int Cantidad { get; set; }
        public string Descripcion => $"{Pasillo}-{Fila}-{Columna} ({Cantidad})";
    }

    public class StockAltaInmovilizado
    {
        public string Almacen { get; set; }
        public int Cantidad { get; set; }
        public int CantidadEmpresa1 { get; set; }
        public bool ConUbicaciones { get; set; }
        public List<HuecoInmovilizado> Huecos { get; set; } = new List<HuecoInmovilizado>();
        public string Texto => $"{Almacen} · {Cantidad} en stock" + (CantidadEmpresa1 < Cantidad ? $" ({CantidadEmpresa1} en la empresa 1)" : string.Empty);
    }

    public class SerieCandidata
    {
        public string NumeroSerie { get; set; }
        public string Situacion { get; set; }
        public string AlmacenEntrada { get; set; }
        public DateTime? FechaEntrada { get; set; }
        public string Documento { get; set; }
        public int? Registro { get; set; }
        public string Cliente { get; set; }
        public string NombreCliente { get; set; }
        public string Aviso { get; set; }
        public string TextoCliente => $"{Cliente?.Trim()} {NombreCliente?.Trim()}".Trim();
    }

    public class CandidatosInmovilizado
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string AlmacenPropuesto { get; set; }
        public List<StockAltaInmovilizado> Stock { get; set; } = new List<StockAltaInmovilizado>();
        public List<SerieCandidata> Series { get; set; } = new List<SerieCandidata>();
        public List<string> Avisos { get; set; } = new List<string>();
    }

    public class PeticionAltaInmovilizado
    {
        public string Producto { get; set; }
        public string NumeroSerie { get; set; }
        public string Almacen { get; set; }
        public string Grupo { get; set; }
        public int? Meses { get; set; }
        public string Delegacion { get; set; }
        public string CentroCoste { get; set; }
        public string Pasillo { get; set; }
        public string Fila { get; set; }
        public string Columna { get; set; }
        public int? Registro { get; set; }
        public bool ConfirmarSerieNoConocida { get; set; }
    }

    public class ResultadoAltaInmovilizado
    {
        public bool Ensayo { get; set; }
        public bool SePuedeCrear { get; set; }
        public string Inmovilizado { get; set; }
        public string Codigo { get; set; }
        public string NumeroSerie { get; set; }
        public string Descripcion { get; set; }
        public int? Registro { get; set; }
        public List<string> Pasos { get; set; } = new List<string>();
        public List<string> Avisos { get; set; } = new List<string>();
    }

    public class ServicioAparatos : IServicioAparatos
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioAparatos(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        internal static string UrlHistoria(string producto, string numeroSerie) =>
            $"Aparatos/Historia?producto={Uri.EscapeDataString(producto?.Trim() ?? string.Empty)}" +
            $"&numeroSerie={Uri.EscapeDataString(numeroSerie?.Trim() ?? string.Empty)}";

        internal static string UrlDescuadres(bool soloListaAlquileres) =>
            $"Aparatos/Descuadres?soloListaAlquileres={(soloListaAlquileres ? "true" : "false")}";

        public Task<HistoriaAparato> LeerHistoria(string producto, string numeroSerie) => Leer<HistoriaAparato>(UrlHistoria(producto, numeroSerie));

        public Task<InformeDescuadresAparatos> LeerDescuadres(bool soloListaAlquileres) => Leer<InformeDescuadresAparatos>(UrlDescuadres(soloListaAlquileres));

        internal static string UrlCandidatos(string producto) =>
            $"Aparatos/Inmovilizados/Candidatos?producto={Uri.EscapeDataString(producto?.Trim() ?? string.Empty)}";

        internal static string UrlGrupos(int? meses) => "Aparatos/Inmovilizados/Grupos" + (meses.HasValue ? $"?meses={meses}" : string.Empty);

        internal static string UrlCrear(bool ensayo) => $"Aparatos/Inmovilizados/Crear?ensayo={(ensayo ? "true" : "false")}";

        public Task<bool> PuedeCrearInmovilizado() => Leer<bool>("Aparatos/Inmovilizados/PuedeCrear");

        public Task<CandidatosInmovilizado> LeerCandidatosInmovilizado(string producto) => Leer<CandidatosInmovilizado>(UrlCandidatos(producto));

        public Task<GruposAltaInmovilizado> LeerGruposInmovilizado(int? meses) => Leer<GruposAltaInmovilizado>(UrlGrupos(meses));

        public Task<ResultadoAltaInmovilizado> CrearInmovilizado(PeticionAltaInmovilizado peticion, bool ensayo) =>
            Pedir<ResultadoAltaInmovilizado>(c => c.PostAsync(UrlCrear(ensayo), new StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")));

        /// <summary>El mensaje y el código del error de la API ({"error":{"code","message"}}), sin el «[CÓDIGO]» delante.</summary>
        internal static (string Mensaje, string Codigo) LeerError(string json)
        {
            try
            {
                if (JObject.Parse(json)["error"] is JObject error && !string.IsNullOrWhiteSpace((string)error["message"]))
                {
                    return ((string)error["message"], (string)error["code"]);
                }
            }
            catch (JsonException)
            {
                // no es el JSON de error de la API: el de siempre
            }
            return (HttpErrorHelper.ParsearErrorHttp(json), null);
        }

        private Task<T> Leer<T>(string url) => Pedir<T>(c => c.GetAsync(url));

        private async Task<T> Pedir<T>(Func<HttpClient, Task<HttpResponseMessage>> llamada)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await llamada(client).ConfigureAwait(false);
                string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    (string motivo, string codigo) = response.StatusCode == HttpStatusCode.NotFound && string.IsNullOrWhiteSpace(json)
                        ? ("El servidor todavía no tiene la historia de los aparatos.", null)
                        : LeerError(json);
                    throw new AparatosApiException(motivo, response.StatusCode, codigo);
                }
                return JsonConvert.DeserializeObject<T>(json);
            }
        }
    }
}

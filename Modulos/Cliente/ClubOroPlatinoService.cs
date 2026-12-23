using ControlesUsuario.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    // ------------------------------------------------------------------------------------------------------------------
    // NestoAPI#918 corte 3 (Carlos 14/12/26): la pantalla «Club Oro y Platino» de Nesto. Contrato en NestoAPI
    // docs/claude/club-oro-platino.md y ClubController (api/Club). Nada del club es automático: la API PROPONE y quien
    // aprueba (Alberto, calle; Manuel, teléfono; también Dirección) da el visto bueno aquí.
    // ------------------------------------------------------------------------------------------------------------------

    /// <summary>NestoAPI#918: una propuesta del club (PropuestaClubDTO).</summary>
    public class PropuestaClubModel
    {
        public const string TIPO_ALTA = "Alta";
        public const string TIPO_SUBIDA = "Subida";
        public const string TIPO_BAJADA = "Bajada";
        public const string TIPO_SALIDA = "Salida";
        public const string CAUSA_IMPAGADOS = "Impagados";

        public int Id { get; set; }
        public string Cliente { get; set; }
        public string Nombre { get; set; }
        /// <summary>Alta, Subida, Bajada o Salida.</summary>
        public string Tipo { get; set; }
        /// <summary>Compras o Impagados.</summary>
        public string Causa { get; set; }
        public string NivelActual { get; set; }
        public string NivelPropuesto { get; set; }
        public string Revision { get; set; }
        public string Periodo { get; set; }
        public decimal Compras12Meses { get; set; }
        public decimal Minimo { get; set; }
        public decimal? Porcentaje { get; set; }
        public int Impagados { get; set; }
        public int ImpagadosSinLiquidar { get; set; }
        public string Vendedor { get; set; }
        /// <summary>Calle o Telefono: quién da el visto bueno.</summary>
        public string Aprobador { get; set; }
        public string Estado { get; set; }
        public DateTime? Creada { get; set; }
        /// <summary>El texto de usted de la API: «Entrar en Platino: 5.230,00 € en 12 meses (mínimo 5.000,00 €).».</summary>
        public string Texto { get; set; }
    }

    /// <summary>NestoAPI#918: GET api/Club/Propuestas (ListadoPropuestasClubDTO; las candidatas no se usan en esta pantalla).</summary>
    public class ListadoPropuestasClubModel
    {
        public string Empresa { get; set; }
        public DateTime? FotoFecha { get; set; }
        public List<PropuestaClubModel> Pendientes { get; set; } = new List<PropuestaClubModel>();
        /// <summary>Sin tablas o sin ningún cálculo del club, el texto de la API.</summary>
        public string Aviso { get; set; }
    }

    /// <summary>NestoAPI#918: un miembro del club con sus cifras de la última foto (MiembroClubDTO).</summary>
    public class MiembroClubModel
    {
        public string Cliente { get; set; }
        public List<string> Fichas { get; set; } = new List<string>();
        public string Nombre { get; set; }
        public string Vendedor { get; set; }
        public string NombreVendedor { get; set; }
        public string Aprobador { get; set; }
        public decimal Compras12Meses { get; set; }
        public int Impagados { get; set; }
        public int ImpagadosSinLiquidar { get; set; }
        public int? DiasImpagado { get; set; }
        public string Nivel { get; set; }
        public DateTime Desde { get; set; }
        public string AprobadoPor { get; set; }
        public bool Excepcion { get; set; }
        public string MotivoExcepcion { get; set; }
        public decimal Minimo { get; set; }
        public decimal? Porcentaje { get; set; }
        public decimal Falta { get; set; }
        public bool ZonaAviso { get; set; }
        public bool BajoUmbralSalida { get; set; }
        public bool Suspendido { get; set; }
        public bool SinFoto { get; set; }
    }

    /// <summary>NestoAPI#918: GET api/Club/Miembros (ListadoMiembrosClubDTO).</summary>
    public class ListadoMiembrosClubModel
    {
        public string Empresa { get; set; }
        public DateTime? FotoFecha { get; set; }
        /// <summary>Encendido (Club.Activo = 1) y desde la fecha de entrada en vigor.</summary>
        public bool Vigente { get; set; }
        public string MotivoNoVigente { get; set; }
        public decimal MinimoPlatino { get; set; }
        public decimal MinimoOro { get; set; }
        public List<MiembroClubModel> Miembros { get; set; } = new List<MiembroClubModel>();
        public string Aviso { get; set; }
    }

    /// <summary>NestoAPI#918: la respuesta de Aprobar, Rechazar y Excepciones (ResultadoCambioClubDTO).</summary>
    public class ResultadoCambioClubModel
    {
        public bool Ensayo { get; set; }
        public bool Hecho { get; set; }
        public string Codigo { get; set; }
        public string Mensaje { get; set; }
        public string Cliente { get; set; }
        public string NivelAnterior { get; set; }
        public string NivelNuevo { get; set; }
        public bool Excepcion { get; set; }
    }

    /// <summary>
    /// GET api/Club/PuedeAprobar. Sugerencia 1765 (Sancho, Carlos 22/12/26): <see cref="SeEnsenaLaPantalla"/> decide si la pantalla del
    /// club sale en el menú; hasta que el club entra en vigor, solo a quien aprueba y a Dirección e Informática.
    /// </summary>
    public class PermisoClubModel
    {
        public bool PuedeAprobar { get; set; }
        public bool EsDireccionOInformatica { get; set; }
        /// <summary>Lo decide la API (sabe la fecha de entrada en vigor); null con una API anterior a la 1765.</summary>
        public bool? PuedeVerPantalla { get; set; }

        /// <summary>PURA. Lo que diga la API; si todavía no lo dice, solo quien aprueba y Dirección e Informática.</summary>
        public bool SeEnsenaLaPantalla => PuedeVerPantalla ?? (PuedeAprobar || EsDireccionOInformatica);
    }

    /// <summary>
    /// NestoAPI#918: el club Oro y Platino en la API. Los errores (403 de quien no aprueba ese grupo, 404, 400 sin motivo, 409
    /// YA_RESUELTA / REGISTRO_CAMBIADO / TOPE_EXCEPCIONES / NO_ES_EXCEPCION / YA_ES / SIN_FOTO, 503 sin tablas) llegan como
    /// <see cref="ApiRepartoException"/> con el texto de la API tal cual («Mensaje» del ResultadoCambioClubDTO o la cadena del 403).
    /// </summary>
    public interface IServicioClubOroPlatino
    {
        Task<ListadoPropuestasClubModel> LeerPropuestas(string empresa);
        /// <summary>Sugerencia 1765: qué puede el usuario en el club y si se le enseña la pantalla en el menú.</summary>
        Task<PermisoClubModel> LeerPermiso(string empresa);
        Task<ListadoMiembrosClubModel> LeerMiembros(string empresa);
        Task<ResultadoCambioClubModel> Aprobar(int id);
        Task<ResultadoCambioClubModel> Rechazar(int id, string motivo);
        /// <summary>POST api/Club/Excepciones; con <paramref name="ensayo"/> la API comprueba todo (también el tope) y no guarda nada.</summary>
        Task<ResultadoCambioClubModel> Excepcion(string empresa, string cliente, string nivel, string motivo, bool ensayo);
    }

    public class ServicioClubOroPlatino : IServicioClubOroPlatino
    {
        public const string RUTA = "Club";
        public const string MENSAJE_SIN_PERMISO = "No tiene permiso para ver o aprobar el club Oro y Platino.";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioClubOroPlatino(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public static string RutaPropuestas(string empresa) => $"{RUTA}/Propuestas?empresa={Uri.EscapeDataString(Empresa(empresa))}";
        public static string RutaPermiso(string empresa) => $"{RUTA}/PuedeAprobar?empresa={Uri.EscapeDataString(Empresa(empresa))}";
        public static string RutaMiembros(string empresa) => $"{RUTA}/Miembros?empresa={Uri.EscapeDataString(Empresa(empresa))}";
        public static string RutaAprobar(int id) => $"{RUTA}/Propuestas/{id}/Aprobar?ensayo=false";
        public static string RutaRechazar(int id) => $"{RUTA}/Propuestas/{id}/Rechazar?ensayo=false";
        public static string RutaExcepcion(bool ensayo) => $"{RUTA}/Excepciones?ensayo={(ensayo ? "true" : "false")}";

        private static string Empresa(string empresa) => string.IsNullOrWhiteSpace(empresa) ? Nesto.Infrastructure.Shared.Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim();

        public async Task<ListadoPropuestasClubModel> LeerPropuestas(string empresa)
            => await Enviar<ListadoPropuestasClubModel>(HttpMethod.Get, RutaPropuestas(empresa), null).ConfigureAwait(false)
               ?? new ListadoPropuestasClubModel();

        public async Task<PermisoClubModel> LeerPermiso(string empresa)
            => await Enviar<PermisoClubModel>(HttpMethod.Get, RutaPermiso(empresa), null).ConfigureAwait(false)
               ?? new PermisoClubModel();

        public async Task<ListadoMiembrosClubModel> LeerMiembros(string empresa)
            => await Enviar<ListadoMiembrosClubModel>(HttpMethod.Get, RutaMiembros(empresa), null).ConfigureAwait(false)
               ?? new ListadoMiembrosClubModel();

        public Task<ResultadoCambioClubModel> Aprobar(int id)
            => Enviar<ResultadoCambioClubModel>(HttpMethod.Post, RutaAprobar(id), "{}");

        public Task<ResultadoCambioClubModel> Rechazar(int id, string motivo)
            => Enviar<ResultadoCambioClubModel>(HttpMethod.Post, RutaRechazar(id), JsonConvert.SerializeObject(new { Motivo = motivo?.Trim() }));

        public Task<ResultadoCambioClubModel> Excepcion(string empresa, string cliente, string nivel, string motivo, bool ensayo)
            => Enviar<ResultadoCambioClubModel>(HttpMethod.Post, RutaExcepcion(ensayo), JsonConvert.SerializeObject(new
            {
                Empresa = Empresa(empresa),
                Cliente = cliente?.Trim(),
                Nivel = nivel?.Trim(),
                Motivo = motivo?.Trim()
            }));

        /// <summary>
        /// PURA. La excepción de una respuesta de error del club: el «Mensaje» y el «Codigo» del ResultadoCambioClubDTO si los trae (sus
        /// 403, 404, 409 y 503); si no (el 403 del controlador es una cadena JSON, o un servidor sin el club), lo común de
        /// <see cref="ErroresApiReparto"/>.
        /// </summary>
        public static ApiRepartoException Error(int codigoHttp, string cuerpo)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(cuerpo) && JToken.Parse(cuerpo) is JObject objeto)
                {
                    string mensaje = (string)objeto.GetValue("Mensaje", StringComparison.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(mensaje))
                    {
                        return new ApiRepartoException(mensaje.Trim(), codigoHttp, (string)objeto.GetValue("Codigo", StringComparison.OrdinalIgnoreCase), false);
                    }
                }
            }
            catch (JsonException)
            {
                // No es JSON: lo trata lo común
            }
            return ErroresApiReparto.Excepcion(codigoHttp, cuerpo, MENSAJE_SIN_PERMISO);
        }

        private async Task<T> Enviar<T>(HttpMethod metodo, string ruta, string cuerpoJson) where T : class
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var peticion = new HttpRequestMessage(metodo, ruta))
            {
                if (cuerpoJson != null)
                {
                    peticion.Content = new StringContent(cuerpoJson, Encoding.UTF8, "application/json");
                }
                using (HttpResponseMessage respuesta = await client.SendAsync(peticion).ConfigureAwait(false))
                {
                    string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!respuesta.IsSuccessStatusCode)
                    {
                        throw Error((int)respuesta.StatusCode, cuerpo);
                    }
                    return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
                }
            }
        }
    }
}

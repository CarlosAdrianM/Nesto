using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modules.Producto
{
    /// <summary>
    /// Nesto#636 (API en NestoAPI#857, fase 3): los envíos de proveedor que la API no ha sabido asignar a un pedido de compra (ningún
    /// candidato o varios) y que Compras asigna a mano, descarta («no es una compra») o deja recordado por el remitente del paquete.
    /// Nesto no decide nada: la API pone la fecha de recepción y contesta con su Mensaje, que se enseña tal cual (400, 403, 404, 409;
    /// 503 si falta Scripts/Issue857d en el servidor).
    /// </summary>
    public interface IServicioEnviosProveedorPorAsignar
    {
        /// <summary>GET api/Compras/AgenciasEntrada/PorAsignar?dias=: los envíos por asignar y todos los pedidos de compra en el aire.</summary>
        /// <exception cref="EnvioProveedorPorAsignarException">403 (no es de Compras, Dirección ni Informática), 503…</exception>
        Task<EnviosProveedorPorAsignar> LeerPorAsignar(int dias);

        /// <summary>
        /// POST api/Compras/AgenciasEntrada/Correos/{correo}/Asignar?reasignar= { Empresa, Pedido, RecordarRemitente }. Basta con la Clave
        /// del envío: la API lo propaga a los demás correos del mismo envío. 409 si ya está aplicado a otro pedido (con reasignar = true se
        /// aplica al nuevo y la fecha del anterior no se deshace).
        /// </summary>
        Task<RespuestaAsignacionEnvioProveedor> Asignar(int correo, string empresa, int pedido, bool recordarRemitente, bool reasignar);

        /// <summary>
        /// POST api/Compras/AgenciasEntrada/Correos/{correo}/Descartar: no es de ninguna compra (409 si ya está aplicado). Con
        /// <paramref name="ignorarRemitente"/> (?ignorarRemitente=true), además el remitente de ese correo queda como «Ignorar»: sus correos
        /// ni se guardan, ni se reenvían, ni avisan (RemitenteIgnorado en la respuesta).
        /// </summary>
        Task<RespuestaDescarteEnvioProveedor> Descartar(int correo, bool ignorarRemitente);

        /// <summary>GET api/Compras/AgenciasEntrada/RemitentesPaquete: quién expide el paquete → de qué proveedor es.</summary>
        Task<List<RemitentePaqueteRecordado>> LeerRemitentesPaquete();

        /// <summary>DELETE api/Compras/AgenciasEntrada/RemitentesPaquete/{id} (404 si ya no está).</summary>
        Task BorrarRemitentePaquete(int id);

        /// <summary>
        /// 27/11/26: POST api/Compras/AgenciasEntrada/RemitentesPaquete { RemitentePaquete, Empresa, Proveedor }: enseña a mano de qué
        /// proveedor es quien expide el paquete. 400 si el proveedor no existe; si ya apuntaba a otro, lo cambia y lo dice en Mensaje.
        /// </summary>
        Task<RespuestaRemitentePaquete> EnsenarRemitentePaquete(string remitentePaquete, string empresa, string proveedor);

        /// <summary>
        /// NestoAPI#857j: GET api/Compras/AgenciasEntrada/Correos/SinReconocer?dias=: correos de agencia que la API no ha sabido leer (solo
        /// lectura, para pasarlos a Informática). Null con 403, 503 (falta el script) o cualquier error: la sección no se pinta.
        /// </summary>
        Task<List<CorreoAgenciaSinReconocer>> LeerCorreosSinReconocer(int dias);
    }

    /// <summary>NestoAPI#857j: un correo de una agencia que la API no ha reconocido.</summary>
    public class CorreoAgenciaSinReconocer
    {
        public int Id { get; set; }
        public string MensajeId { get; set; }
        public DateTime? Recibido { get; set; }
        public string Remitente { get; set; }
        public string Agencia { get; set; }
        public string Asunto { get; set; }
        public string Extracto { get; set; }
        public DateTime? FechaAlta { get; set; }
        public DateTime? ReconocidoEl { get; set; }
        public int? CorreoId { get; set; }

        public string FechaTexto => Recibido.HasValue ? Recibido.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("es-ES")) : null;

        /// <summary>Lo que se copia para Informática: asunto, remitente y extracto.</summary>
        public string TextoParaCopiar
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("Asunto: " + Asunto?.Trim());
                sb.AppendLine("Remitente: " + Remitente?.Trim());
                if (!string.IsNullOrWhiteSpace(Agencia))
                {
                    sb.AppendLine("Agencia: " + Agencia.Trim());
                }
                if (Recibido.HasValue)
                {
                    sb.AppendLine("Recibido: " + FechaTexto);
                }
                sb.AppendLine();
                sb.Append(Extracto?.Trim());
                return sb.ToString();
            }
        }
    }

    /// <summary>NestoAPI#857 (PorAsignarCorreosCompraDTO).</summary>
    public class EnviosProveedorPorAsignar
    {
        public List<EnvioProveedorPorAsignar> Envios { get; set; } = new List<EnvioProveedorPorAsignar>();
        public List<PedidoCompraPorAsignar> PedidosEnAire { get; set; } = new List<PedidoCompraPorAsignar>();
    }

    /// <summary>NestoAPI#857 (EnvioPorAsignarDTO): un envío (los correos que comparten código de seguimiento).</summary>
    public class EnvioProveedorPorAsignar
    {
        /// <summary>El Id del primer correo por asignar del envío: con él se asigna o se descarta todo el envío.</summary>
        public int Clave { get; set; }
        public DateTime PrimerCorreo { get; set; }
        public List<CorreoEnvioProveedor> Correos { get; set; } = new List<CorreoEnvioProveedor>();
        public List<string> Codigos { get; set; } = new List<string>();
        public string Agencia { get; set; }
        /// <summary>La entrega estimada más tardía de sus correos (null si ninguno la dice).</summary>
        public DateTime? EntregaEstimadaDia { get; set; }
        /// <summary>La fecha de recepción que se pondría al asignarlo hoy.</summary>
        public DateTime FechaRecepcionPropuesta { get; set; }
        /// <summary>Quién expide el paquete según el aviso (no siempre es el proveedor).</summary>
        public string RemitentePaquete { get; set; }
        public string ProveedorPropuesto { get; set; }
        /// <summary>27/11/26: el nombre del proveedor propuesto cuando se sabe (también sin candidatos, por la memoria de remitentes); null si no.</summary>
        public string NombreProveedorPropuesto { get; set; }
        /// <summary>NestoAPI#897/#857i y 27/11/26: por qué se proponen esos candidatos o por qué no hay ninguno; null si no hay explicación.</summary>
        public string Explicacion { get; set; }
        /// <summary>Los pedidos candidatos (Motivo, líneas y, como mucho uno, el Sugerido).</summary>
        public List<PedidoCompraPorAsignar> Candidatos { get; set; } = new List<PedidoCompraPorAsignar>();

        // ----------------------------------------------------------- para la pantalla

        [JsonIgnore]
        public string CodigosTexto => string.Join(", ", (Codigos ?? new List<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()));

        [JsonIgnore]
        public string AgenciaTexto => string.IsNullOrWhiteSpace(Agencia) ? "Agencia sin identificar" : Agencia.Trim();

        [JsonIgnore]
        public bool HayRemitentePaquete => !string.IsNullOrWhiteSpace(RemitentePaquete);

        /// <summary>27/11/26: «POSTQUAM COSMETIC, S.L. (451)», solo el código si no viene el nombre, o vacío.</summary>
        [JsonIgnore]
        public string ProveedorPropuestoTexto => string.IsNullOrWhiteSpace(ProveedorPropuesto)
            ? (string.IsNullOrWhiteSpace(NombreProveedorPropuesto) ? string.Empty : NombreProveedorPropuesto.Trim())
            : string.IsNullOrWhiteSpace(NombreProveedorPropuesto) ? ProveedorPropuesto.Trim() : $"{NombreProveedorPropuesto.Trim()} ({ProveedorPropuesto.Trim()})";

        [JsonIgnore]
        public bool HayExplicacion => !string.IsNullOrWhiteSpace(Explicacion);

        [JsonIgnore]
        public string EntregaEstimadaTexto => EntregaEstimadaDia.HasValue
            ? EntregaEstimadaDia.Value.ToString("dddd dd/MM/yy", CultureInfo.GetCultureInfo("es-ES"))
            : "El correo no la dice";

        /// <summary>
        /// NestoAPI#897: «8 bultos · 123 kg» del primer correo del envío que los trae (hoy solo los de DHL); null si ninguno. Solo se
        /// enseñan: no deciden nada.
        /// </summary>
        [JsonIgnore]
        public string BultosKilosTexto => (Correos ?? new List<CorreoEnvioProveedor>())
            .Select(c => c?.BultosKilosTexto).FirstOrDefault(t => !string.IsNullOrEmpty(t));

        /// <summary>Lo que va detrás de la agencia y el código en la cabecera del envío: «  ·  8 bultos · 123 kg» o nada.</summary>
        [JsonIgnore]
        public string BultosKilosSufijo => string.IsNullOrEmpty(BultosKilosTexto) ? string.Empty : "  ·  " + BultosKilosTexto;

        /// <summary>
        /// 30/11/26 (NestoAPI#857k): el estado que dice la agencia en el correo MÁS RECIENTE del envío que lo trae
        /// («Intento de entrega fallido  ·  Intento fallido el 27/11 (AUSENCIA)»); vacío si ninguno lo dice.
        /// </summary>
        [JsonIgnore]
        public string EstadoEnvioTexto => (Correos ?? new List<CorreoEnvioProveedor>())
            .Where(c => c != null && c.HayEstado)
            .OrderByDescending(c => c.Recibido)
            .Select(c => c.EstadoCompletoTexto)
            .FirstOrDefault() ?? string.Empty;

        [JsonIgnore]
        public bool HayEstadoEnvio => !string.IsNullOrEmpty(EstadoEnvioTexto);

        [JsonIgnore]
        public string FechaRecepcionPropuestaTexto => FechaRecepcionPropuesta.ToString("dddd dd/MM/yy", CultureInfo.GetCultureInfo("es-ES"));

        /// <summary>«1 candidato», «3 candidatos» o «Sin candidatos».</summary>
        [JsonIgnore]
        public string CandidatosTexto
        {
            get
            {
                int n = Candidatos?.Count ?? 0;
                return n == 0 ? "Sin candidatos" : n == 1 ? "1 candidato" : $"{n} candidatos";
            }
        }

        /// <summary>¿Es de este envío el correo (el de la campana)?</summary>
        public bool Contiene(int correo) => Clave == correo || (Correos?.Any(c => c.Id == correo) ?? false);
    }

    /// <summary>NestoAPI#857 (CorreoSeguimientoCompraDTO): lo que se enseña de cada correo del envío.</summary>
    public class CorreoEnvioProveedor
    {
        public int Id { get; set; }
        public DateTime Recibido { get; set; }
        public string RemitenteDireccion { get; set; }
        public string RemitenteDominio { get; set; }
        public string Asunto { get; set; }
        public string Agencia { get; set; }
        public string Codigo { get; set; }
        public string Url { get; set; }
        public string Extracto { get; set; }
        public string ProveedorPropuesto { get; set; }
        public DateTime? EntregaEstimadaDia { get; set; }
        public string RemitentePaquete { get; set; }
        /// <summary>NestoAPI#897: los bultos del aviso (hoy solo DHL); null si el correo no los dice o la API es de antes.</summary>
        public int? Bultos { get; set; }
        /// <summary>NestoAPI#897: los kilos del aviso (hoy solo DHL); null si el correo no los dice o la API es de antes.</summary>
        public decimal? Kilos { get; set; }

        /// <summary>«8 bultos · 123 kg», «1 bulto», «12,5 kg»; null si no hay ninguno de los dos.</summary>
        [JsonIgnore]
        public string BultosKilosTexto => TextoBultosKilos(Bultos, Kilos);

        public static string TextoBultosKilos(int? bultos, decimal? kilos)
        {
            var partes = new List<string>();
            if (bultos.HasValue && bultos.Value > 0)
            {
                partes.Add(bultos.Value == 1 ? "1 bulto" : $"{bultos.Value} bultos");
            }
            if (kilos.HasValue && kilos.Value > 0)
            {
                partes.Add($"{kilos.Value.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} kg");
            }
            return partes.Count == 0 ? null : string.Join(" · ", partes);
        }

        /// <summary>
        /// NestoAPI#857f/#857k: EnCamino, EnReparto, Reprogramada, Entregado o IntentoFallido según la propia agencia; null si no lo dice.
        /// Se lee como texto (no como enumerado) para que un estado nuevo de la API no rompa la carga.
        /// </summary>
        public string EstadoEnvio { get; set; }
        /// <summary>NestoAPI#857k (30/11/26): con EstadoEnvio «IntentoFallido», el día que la agencia intentó entregarlo; null si no.</summary>
        public DateTime? IntentoFallidoDia { get; set; }
        /// <summary>NestoAPI#857k: el motivo del intento fallido tal como lo dice la agencia («AUSENCIA»); null si no lo dice.</summary>
        public string MotivoIntentoFallido { get; set; }

        [JsonIgnore]
        public string Remitente => string.IsNullOrWhiteSpace(RemitenteDireccion) ? RemitenteDominio?.Trim() : RemitenteDireccion.Trim();

        /// <summary>«Intento de entrega fallido», «En reparto»…; un estado que Nesto no conoce, tal cual; vacío si no viene.</summary>
        [JsonIgnore]
        public string EstadoEnvioTexto => TextoEstadoEnvio(EstadoEnvio);

        /// <summary>«Intento fallido el 27/11 (AUSENCIA)», sin el paréntesis si no hay motivo; vacío si no viene el día.</summary>
        [JsonIgnore]
        public string IntentoFallidoTexto => TextoIntentoFallido(IntentoFallidoDia, MotivoIntentoFallido);

        /// <summary>Lo que se pinta del estado en la pantalla: «Intento de entrega fallido · Intento fallido el 27/11 (AUSENCIA)»; vacío si nada.</summary>
        [JsonIgnore]
        public string EstadoCompletoTexto => string.Join("  ·  ", new[] { EstadoEnvioTexto, IntentoFallidoTexto }.Where(t => !string.IsNullOrEmpty(t)));

        [JsonIgnore]
        public bool HayEstado => !string.IsNullOrEmpty(EstadoCompletoTexto);

        public static string TextoEstadoEnvio(string estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
            {
                return string.Empty;
            }
            switch (estado.Trim())
            {
                case "EnCamino": return "En camino";
                case "EnReparto": return "En reparto";
                case "Reprogramada": return "Entrega reprogramada";
                case "Entregado": return "Entregado";
                case "IntentoFallido": return "Intento de entrega fallido";
                default: return estado.Trim();
            }
        }

        public static string TextoIntentoFallido(DateTime? dia, string motivo)
        {
            if (!dia.HasValue)
            {
                return string.Empty;
            }
            string texto = "Intento fallido el " + dia.Value.ToString("dd/MM", CultureInfo.GetCultureInfo("es-ES"));
            return string.IsNullOrWhiteSpace(motivo) ? texto : $"{texto} ({motivo.Trim()})";
        }
    }

    /// <summary>
    /// NestoAPI#857: un pedido de compra en el aire. La API usa dos DTO con casi lo mismo (CandidatoPorAsignarDTO, con Motivo y Sugerido,
    /// y PedidoEnAireDTO, con EsCandidato y Envios); aquí van en una sola clase para elegirlos igual en la pantalla.
    /// </summary>
    public class PedidoCompraPorAsignar
    {
        public const string RESTO = "resto de un pedido ya recibido en parte";

        public string Empresa { get; set; }
        public int Pedido { get; set; }
        public string Proveedor { get; set; }
        public string NombreProveedor { get; set; }
        /// <summary>Solo en los candidatos: por qué lo propone la API.</summary>
        public string Motivo { get; set; }
        /// <summary>Cuando se envió al proveedor.</summary>
        public DateTime? FechaEnvio { get; set; }
        public int LineasPendientes { get; set; }
        /// <summary>Mayor que 0: lo pendiente es un resto.</summary>
        public int LineasYaRecibidas { get; set; }
        /// <summary>Solo en los candidatos: el que propone la API (como mucho uno por envío). No se elige solo en la API: aquí sale preseleccionado.</summary>
        public bool Sugerido { get; set; }
        /// <summary>
        /// NestoAPI#897, solo en los candidatos: es un pedido «de pendientes» de un proveedor con control de pendientes (alguna línea ya
        /// recibida o enviado hace más de 30 días): la API nunca le pone la fecha sola, pero se puede elegir.
        /// </summary>
        public bool DePendientes { get; set; }
        /// <summary>NestoAPI#897: por qué es de pendientes («se envió el 20/08/2026, hace más de 30 días»); null si no lo es.</summary>
        public string MotivoDePendientes { get; set; }
        /// <summary>Solo en los pedidos en el aire: es candidato de algún envío de la lista.</summary>
        public bool EsCandidato { get; set; }
        /// <summary>Solo en los pedidos en el aire: las claves de los envíos de los que es candidato.</summary>
        public List<int> Envios { get; set; } = new List<int>();

        // ----------------------------------------------------------- para la pantalla

        [JsonIgnore]
        public string EmpresaPedido => string.IsNullOrWhiteSpace(Empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : Empresa.Trim();

        /// <summary>«COSMÉTICOS EJEMPLO (1234)», o solo el código si no viene el nombre.</summary>
        [JsonIgnore]
        public string ProveedorTexto => string.IsNullOrWhiteSpace(NombreProveedor)
            ? Proveedor?.Trim()
            : $"{NombreProveedor.Trim()} ({Proveedor?.Trim()})";

        [JsonIgnore]
        public string FechaEnvioTexto => FechaEnvio.HasValue ? FechaEnvio.Value.ToString("dd/MM/yy HH:mm") : string.Empty;

        [JsonIgnore]
        public bool EsResto => LineasYaRecibidas > 0;

        /// <summary>«3 pendientes» o «3 pendientes y 2 ya recibidas: resto de un pedido ya recibido en parte».</summary>
        [JsonIgnore]
        public string LineasTexto => EsResto
            ? $"{LineasPendientes} pendientes y {LineasYaRecibidas} ya {(LineasYaRecibidas == 1 ? "recibida" : "recibidas")}: {RESTO}"
            : $"{LineasPendientes} pendientes";

        /// <summary>«de pendientes: se envió el 20/08/2026, hace más de 30 días» (en gris en la pantalla); vacío si no lo es.</summary>
        [JsonIgnore]
        public string DePendientesTexto => !DePendientes
            ? string.Empty
            : string.IsNullOrWhiteSpace(MotivoDePendientes) ? "de pendientes" : $"de pendientes: {MotivoDePendientes.Trim()}";

        [JsonIgnore]
        public bool HayDePendientesTexto => DePendientes;

        [JsonIgnore]
        public string SugeridoTexto => Sugerido ? "Sugerido" : string.Empty;

        /// <summary>El mismo pedido (empresa y número), venga de los candidatos o de los pedidos en el aire.</summary>
        public bool EsElMismo(PedidoCompraPorAsignar otro)
            => otro != null && otro.Pedido == Pedido && string.Equals(otro.EmpresaPedido, EmpresaPedido, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>NestoAPI#857 (RespuestaAsignacionCorreoCompraDTO).</summary>
    public class RespuestaAsignacionEnvioProveedor
    {
        public int CorreoId { get; set; }
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        public string Proveedor { get; set; }
        public int LineasPendientes { get; set; }
        public int LineasCambiadas { get; set; }
        public List<DateTime?> FechasAnteriores { get; set; } = new List<DateTime?>();
        public DateTime FechaNueva { get; set; }
        public bool YaEstabaAplicado { get; set; }
        public string EmpresaAnterior { get; set; }
        public int? PedidoAnterior { get; set; }
        public string RemitentePaquete { get; set; }
        public bool RemitenteRecordado { get; set; }
        public int CorreosDelMismoEnvio { get; set; }
        public bool? EligioSugerido { get; set; }
        /// <summary>
        /// 27/11/26: el pedido ya estaba recibido: no se ha cambiado ninguna fecha y el envío queda asignado a él como pedido real. Se
        /// enseña el Mensaje como aviso (no es un error).
        /// </summary>
        public bool YaRecibido { get; set; }
        /// <summary>27/11/26: con <see cref="YaRecibido"/>, el día del albarán que se toma por el de este envío.</summary>
        public DateTime? FechaAlbaran { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>NestoAPI#857 (RespuestaDescarteCorreoCompraDTO).</summary>
    public class RespuestaDescarteEnvioProveedor
    {
        public int CorreoId { get; set; }
        public int CorreosDelMismoEnvio { get; set; }
        public string Mensaje { get; set; }
        /// <summary>Con ?ignorarRemitente=true, la dirección que ha quedado como «Ignorar» (null si no se ha podido o no se pidió).</summary>
        public string RemitenteIgnorado { get; set; }
    }

    /// <summary>NestoAPI#857 (RemitentePaqueteRecordado): quién expide el paquete → de qué proveedor es.</summary>
    public class RemitentePaqueteRecordado
    {
        public int Id { get; set; }
        public string RemitentePaquete { get; set; }
        public string Empresa { get; set; }
        public string Proveedor { get; set; }
        public string Usuario { get; set; }
        public DateTime? FechaModificacion { get; set; }
        /// <summary>27/11/26: el nombre del proveedor (null si la API es de antes o no lo sabe).</summary>
        public string NombreProveedor { get; set; }

        /// <summary>«IBEROCELULOSA MADRILEÑA (846)», o solo el código.</summary>
        [JsonIgnore]
        public string ProveedorTexto => string.IsNullOrWhiteSpace(NombreProveedor) ? Proveedor?.Trim() : $"{NombreProveedor.Trim()} ({Proveedor?.Trim()})";

        [JsonIgnore]
        public string FechaModificacionTexto => FechaModificacion.HasValue ? FechaModificacion.Value.ToString("dd/MM/yy HH:mm") : string.Empty;
    }

    /// <summary>27/11/26 (RespuestaRemitentePaqueteDTO): la fila guardada y qué ha cambiado.</summary>
    public class RespuestaRemitentePaquete : RemitentePaqueteRecordado
    {
        public bool Nuevo { get; set; }
        public string EmpresaAnterior { get; set; }
        public string ProveedorAnterior { get; set; }
        public bool SinCambios { get; set; }
        public string Mensaje { get; set; }
    }

    public class EnvioProveedorPorAsignarException : Exception
    {
        public EnvioProveedorPorAsignarException(string mensaje, int codigo) : base(mensaje)
        {
            Codigo = codigo;
        }

        /// <summary>El código HTTP: 400, 403, 404, 409, 503…</summary>
        public int Codigo { get; }
    }

    public class ServicioEnviosProveedorPorAsignar : IServicioEnviosProveedorPorAsignar
    {
        internal const string URL = "Compras/AgenciasEntrada";
        internal const string MENSAJE_SIN_PERMISO = "Su usuario no puede ver ni asignar los envíos de proveedor: es cosa de Compras, " +
            "Dirección e Informática.";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioEnviosProveedorPorAsignar(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        internal static string UrlPorAsignar(int dias) => $"{URL}/PorAsignar?dias={dias.ToString(CultureInfo.InvariantCulture)}";

        internal static string UrlAsignar(int correo, bool reasignar)
            => $"{URL}/Correos/{correo.ToString(CultureInfo.InvariantCulture)}/Asignar?reasignar={(reasignar ? "true" : "false")}";

        internal static string UrlDescartar(int correo, bool ignorarRemitente = false)
            => $"{URL}/Correos/{correo.ToString(CultureInfo.InvariantCulture)}/Descartar" + (ignorarRemitente ? "?ignorarRemitente=true" : string.Empty);

        internal static string UrlRemitentesPaquete() => $"{URL}/RemitentesPaquete";

        internal static string UrlCorreosSinReconocer(int dias) => $"{URL}/Correos/SinReconocer?dias={dias.ToString(CultureInfo.InvariantCulture)}";

        public async Task<List<CorreoAgenciaSinReconocer>> LeerCorreosSinReconocer(int dias)
        {
            try
            {
                using (HttpClient client = _clienteApiFactory.Crear())
                {
                    HttpResponseMessage response = await client.GetAsync(UrlCorreosSinReconocer(dias)).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        return null; // 403, 503 sin el script: la sección no se pinta
                    }
                    string cuerpo = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<List<CorreoAgenciaSinReconocer>>(cuerpo);
                }
            }
            catch
            {
                return null;
            }
        }

        internal static string UrlBorrarRemitentePaquete(int id) => $"{URL}/RemitentesPaquete/{id.ToString(CultureInfo.InvariantCulture)}";

        public async Task<EnviosProveedorPorAsignar> LeerPorAsignar(int dias)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(UrlPorAsignar(dias)).ConfigureAwait(false);
                EnviosProveedorPorAsignar leido = await LeerRespuesta<EnviosProveedorPorAsignar>(response).ConfigureAwait(false)
                    ?? new EnviosProveedorPorAsignar();
                leido.Envios ??= new List<EnvioProveedorPorAsignar>();
                leido.PedidosEnAire ??= new List<PedidoCompraPorAsignar>();
                return leido;
            }
        }

        public async Task<RespuestaAsignacionEnvioProveedor> Asignar(int correo, string empresa, int pedido, bool recordarRemitente, bool reasignar)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                var cuerpo = new { Empresa = empresa?.Trim(), Pedido = pedido, RecordarRemitente = recordarRemitente };
                var contenido = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync(UrlAsignar(correo, reasignar), contenido).ConfigureAwait(false);
                return await LeerRespuesta<RespuestaAsignacionEnvioProveedor>(response).ConfigureAwait(false);
            }
        }

        public async Task<RespuestaDescarteEnvioProveedor> Descartar(int correo, bool ignorarRemitente)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                var contenido = new StringContent(string.Empty, Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync(UrlDescartar(correo, ignorarRemitente), contenido).ConfigureAwait(false);
                return await LeerRespuesta<RespuestaDescarteEnvioProveedor>(response).ConfigureAwait(false);
            }
        }

        public async Task<List<RemitentePaqueteRecordado>> LeerRemitentesPaquete()
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.GetAsync(UrlRemitentesPaquete()).ConfigureAwait(false);
                return await LeerRespuesta<List<RemitentePaqueteRecordado>>(response).ConfigureAwait(false) ?? new List<RemitentePaqueteRecordado>();
            }
        }

        public async Task<RespuestaRemitentePaquete> EnsenarRemitentePaquete(string remitentePaquete, string empresa, string proveedor)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                var cuerpo = new { RemitentePaquete = remitentePaquete?.Trim(), Empresa = empresa?.Trim(), Proveedor = proveedor?.Trim() };
                var contenido = new StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json");
                HttpResponseMessage response = await client.PostAsync(UrlRemitentesPaquete(), contenido).ConfigureAwait(false);
                return await LeerRespuesta<RespuestaRemitentePaquete>(response).ConfigureAwait(false);
            }
        }

        public async Task BorrarRemitentePaquete(int id)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            {
                HttpResponseMessage response = await client.DeleteAsync(UrlBorrarRemitentePaquete(id)).ConfigureAwait(false);
                _ = await LeerRespuesta<object>(response).ConfigureAwait(false);
            }
        }

        private static async Task<T> LeerRespuesta<T>(HttpResponseMessage response)
        {
            string cuerpo = response.Content == null ? null : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                int codigo = (int)response.StatusCode;
                string motivo = ProductoService.MotivoDelErrorDeTexto(cuerpo);
                if (string.IsNullOrWhiteSpace(motivo))
                {
                    motivo = codigo switch
                    {
                        403 => MENSAJE_SIN_PERMISO,
                        404 => "Ya no existe: lo habrá borrado o resuelto otra persona.",
                        _ => $"El servidor ha contestado con el error {codigo}."
                    };
                }
                throw new EnvioProveedorPorAsignarException(motivo, codigo);
            }
            return string.IsNullOrWhiteSpace(cuerpo) ? default : JsonConvert.DeserializeObject<T>(cuerpo);
        }
    }
}

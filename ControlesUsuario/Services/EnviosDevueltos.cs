using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    /// <summary>
    /// NestoAPI#699 (corte 2): una fila de GET api/EnviosAgencias/Devueltos: un envío DEVUELTO o INCIDENTADO de los últimos
    /// 60 días con la decisión sobre él (sin decidir, reenviar o abonar). Es el POCO que llega por la red; la pestaña Devueltos
    /// de Agencias lo enlaza directamente y, desde la sugerencia 1356, también la pestaña «Entrega» del detalle del pedido.
    /// (Era una clase de Nesto.ViewModels; vive aquí para que la usen los dos sitios.)
    /// </summary>
    public class EnvioDevueltoModel
    {
        public const string SIN_DECIDIR = "SinDecidir";
        public const string REENVIAR = "Reenviar";
        public const string ABONAR = "Abonar";
        public const string ENTREGADO_POR_LA_AGENCIA = "EntregadoPorLaAgencia";

        public const short ESTADO_INCIDENTADO = 3;
        public const short ESTADO_DEVUELTO = 4;

        public int Numero { get; set; }
        public string Empresa { get; set; }
        public int Agencia { get; set; }
        public string NombreAgencia { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public int? Pedido { get; set; }
        public short Estado { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>El texto de la agencia («DEVOLUCIÓN», «AUSENTE»…): el motivo.</summary>
        public string DetalleEstado { get; set; }
        public string Nombre { get; set; }
        public string Direccion { get; set; }
        public string CodPostal { get; set; }
        public string Poblacion { get; set; }
        public string Provincia { get; set; }
        public string Telefono { get; set; }
        public string Movil { get; set; }
        public string Observaciones { get; set; }
        public string CodigoBarras { get; set; }
        public decimal Reembolso { get; set; }

        public string Decision { get; set; }
        public int? EnvioNuevo { get; set; }
        public short? EstadoEnvioNuevo { get; set; }
        public bool EnvioNuevoConEtiqueta { get; set; }
        public bool PortesIncluidos { get; set; }
        public string UsuarioDecision { get; set; }
        public DateTime? FechaDecision { get; set; }

        // NestoAPI#870: si la caja ha vuelto físicamente a Algete (la lectura de Ariadna o «Ya está aquí») y si hay un reenvío
        // esperándola (decisión Reenviar, el reenvío sin tramitar y la caja sin volver: la API no lo deja salir).
        public bool HaVuelto { get; set; }
        public DateTime? FechaHaVuelto { get; set; }
        public string UsuarioHaVuelto { get; set; }
        /// <summary>«Lectura» (Ariadna), «YaEstaAqui» (botón de Nesto) o «AlImprimir» (forzado al imprimir el reenvío).</summary>
        public string ComoHaVuelto { get; set; }
        public bool ReenvioEsperandoCaja { get; set; }

        /// <summary>
        /// Sugerencia 1329: lo calcula la API (ReglaDevueltoResuelto): la caja ha vuelto, hay decisión y, si es Reenviar, el reenvío ya
        /// está tramitado. No queda nada por hacer. Con una API anterior no llega y vale False (se ve todo, como antes).
        /// </summary>
        public bool Resuelto { get; set; }

        /// <summary>
        /// Sugerencia 1552 (Aida, 02/12/26): Logística ha marcado que este INCIDENTADO vuelve al almacén (la agencia lo trae), y
        /// quién y cuándo. Con una API anterior no llega (False).
        /// </summary>
        public bool Vuelve { get; set; }
        public DateTime? FechaVuelve { get; set; }
        public string UsuarioVuelve { get; set; }

        // Circuito de devoluciones (NestoAPI, Carlos 02/12/26): el abono consta (rectificativa del circuito o apuntada a mano) o «no
        // procede». Con una API anterior (o sin el script Issue1552b) no llegan: False y vacías, como antes.
        public bool AbonoHecho { get; set; }
        public List<string> FacturasAbono { get; set; } = new List<string>();
        public List<int> PedidosAbono { get; set; } = new List<int>();
        public DateTime? FechaAbono { get; set; }
        public string UsuarioAbono { get; set; }
        public bool AbonoParcial { get; set; }
        public bool AbonoNoProcede { get; set; }
        public string MotivoAbono { get; set; }

        /// <summary>Consta el abono o que no procede: lo de «Abonar» está resuelto.</summary>
        public bool AbonoResuelto => AbonoHecho || AbonoNoProcede;

        /// <summary>
        /// Circuito de devoluciones: se puede abonar escaneando lo que ha vuelto (o apuntar el abono hecho por fuera): decisión «Abonar»
        /// o sin decidir, y sin abono ni «no procede». Los permisos y la caja los mira la API.
        /// </summary>
        public bool SePuedeAbonar => (SinDecidir || Decision == ABONAR) && !AbonoResuelto;

        /// <summary>Circuito de devoluciones: «No procede abonar…» solo con la decisión «Abonar» y sin abono ni «no procede».</summary>
        public bool SePuedeDecirQueNoProcede => Decision == ABONAR && !AbonoResuelto;

        /// <summary>
        /// Circuito de devoluciones: lo calcula la API (ReglasCambioDecision): Abonar o Reenviar (con el reenvío aún pendiente), la caja
        /// sin volver y sin abono. Con una API anterior (o sin el script) no llega: False, y «Cambiar decisión…» no se ve.
        /// </summary>
        public bool PuedeCambiarDecision { get; set; }

        private static readonly System.Globalization.CultureInfo ES = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

        /// <summary>
        /// Circuito de devoluciones: cómo está el abono, corto, para «Qué hacer al llegar»: «Abonado con RC26/0099 (parcial)», «Abonar: no
        /// procede» o, con la caja ya aquí y sin abono, «Pendiente de abonar». Null si no es para abonar o la caja aún no ha llegado (entonces
        /// se ve «Abonar», como antes).
        /// </summary>
        public string TextoAbono
        {
            get
            {
                if (AbonoHecho)
                {
                    List<string> facturas = (FacturasAbono ?? new List<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList();
                    string con = facturas.Count == 0 ? "Abonado" : $"Abonado con {string.Join(", ", facturas)}";
                    return AbonoParcial ? con + " (parcial)" : con;
                }
                if (AbonoNoProcede)
                {
                    return "Abonar: no procede";
                }
                if (Decision == ABONAR && HaVuelto)
                {
                    return "Pendiente de abonar";
                }
                return null;
            }
        }

        /// <summary>
        /// El tooltip de «Qué hacer al llegar»: quién apuntó la decisión y cuándo y, si lo hay, quién abonó (o dijo que no procede), cuándo,
        /// con qué y por qué.
        /// </summary>
        public string DetalleDecision
        {
            get
            {
                var partes = new List<string>();
                if (!SinDecidir)
                {
                    string quien = string.IsNullOrWhiteSpace(UsuarioDecision) ? string.Empty : $" por {UsuarioDecision.Trim()}";
                    string cuando = FechaDecision.HasValue ? $" el {FechaDecision.Value.ToString("dd/MM/yyyy HH:mm", ES)}" : string.Empty;
                    partes.Add($"Decisión apuntada{quien}{cuando}.");
                }
                if (AbonoHecho || AbonoNoProcede)
                {
                    string quien = string.IsNullOrWhiteSpace(UsuarioAbono) ? string.Empty : $" por {UsuarioAbono.Trim()}";
                    string cuando = FechaAbono.HasValue ? $" el {FechaAbono.Value.ToString("dd/MM/yyyy HH:mm", ES)}" : string.Empty;
                    partes.Add(AbonoHecho ? $"{TextoAbono}{quien}{cuando}." : $"No procede abonar (apuntado{quien}{cuando}).");
                    if (!string.IsNullOrWhiteSpace(MotivoAbono))
                    {
                        partes.Add($"Motivo: {MotivoAbono.Trim()}");
                    }
                }
                else if (Decision == ABONAR)
                {
                    partes.Add(HaVuelto ? "La caja ha vuelto y todavía no consta el abono." : "Se abonará cuando vuelva la caja.");
                }
                return partes.Count == 0 ? null : string.Join("\n", partes);
            }
        }

        /// <summary>Sugerencia 1552: «Devolución solicitada (por Aida el 02/12)»; vacío si no está marcado.</summary>
        public string TextoVuelve
        {
            get
            {
                if (!Vuelve)
                {
                    return string.Empty;
                }
                string quien = string.IsNullOrWhiteSpace(UsuarioVuelve) ? string.Empty : $" por {UsuarioVuelve.Trim()}";
                string cuando = FechaVuelve.HasValue ? $" el {FechaVuelve.Value:dd/MM}" : string.Empty;
                return string.IsNullOrEmpty(quien + cuando) ? "Devolución solicitada" : $"Devolución solicitada ({(quien + cuando).TrimStart()})";
            }
        }

        /// <summary>
        /// Sugerencia 1552: lo apuntado para cuando llegue la caja, corto: «Abonar», «Volver a enviar: envío 251400» o vacío si no
        /// se ha decidido.
        /// </summary>
        public string TextoAlLlegar
        {
            get
            {
                if (SinDecidir)
                {
                    return string.Empty;
                }
                switch (Decision)
                {
                    case ABONAR:
                        return "Abonar";
                    case REENVIAR:
                        return EnvioNuevo.HasValue ? $"Volver a enviar: envío {EnvioNuevo}" : "Volver a enviar";
                    case ENTREGADO_POR_LA_AGENCIA:
                        return "Nada: la agencia lo entregó";
                    default:
                        return Decision;
                }
            }
        }

        /// <summary>
        /// Sugerencia 1552: la columna «Al llegar» de la pestaña Incidentados: «Devolución solicitada · Abonar», «Devolución solicitada · sin
        /// decidir», «Abonar»…
        /// Vacía si no está marcado ni decidido.
        /// </summary>
        public string TextoIncidentadoAlLlegar
        {
            get
            {
                string alLlegar = TextoAlLlegar;
                if (!Vuelve)
                {
                    return alLlegar;
                }
                return string.IsNullOrEmpty(alLlegar) ? "Devolución solicitada · sin decidir" : $"Devolución solicitada · {alLlegar}";
            }
        }

        /// <summary>Sugerencia 1552: el tooltip de «Al llegar»: quién marcó «vuelve» y quién apuntó la decisión, y cuándo.</summary>
        public string DetalleAlLlegar
        {
            get
            {
                var partes = new List<string>();
                if (Vuelve)
                {
                    string quien = string.IsNullOrWhiteSpace(UsuarioVuelve) ? string.Empty : $" por {UsuarioVuelve.Trim()}";
                    string cuando = FechaVuelve.HasValue ? $" el {FechaVuelve.Value:dd/MM/yyyy HH:mm}" : string.Empty;
                    partes.Add($"Solicitada la devolución a origen: marcado{quien}{cuando}.");
                }
                if (!SinDecidir)
                {
                    string quien = string.IsNullOrWhiteSpace(UsuarioDecision) ? string.Empty : $" por {UsuarioDecision.Trim()}";
                    string cuando = FechaDecision.HasValue ? $" el {FechaDecision.Value:dd/MM/yyyy HH:mm}" : string.Empty;
                    partes.Add($"Al llegar: {TextoAlLlegar} (apuntado{quien}{cuando}).");
                }
                else if (Vuelve)
                {
                    partes.Add("Todavía no se ha apuntado qué hacer cuando llegue.");
                }
                return partes.Count == 0 ? null : string.Join("\n", partes);
            }
        }

        /// <summary>
        /// Sugerencia 1329: lo que enseña la pestaña Devueltos: por defecto solo lo que tiene algo por hacer; con
        /// <paramref name="verResueltos"/>, todo. Conserva el orden de la API.
        /// </summary>
        public static List<EnvioDevueltoModel> Visibles(IEnumerable<EnvioDevueltoModel> lista, bool verResueltos)
        {
            if (lista == null)
            {
                return new List<EnvioDevueltoModel>();
            }
            return lista.Where(d => d != null && (verResueltos || !d.Resuelto)).ToList();
        }

        /// <summary>
        /// Sugerencia 1356: los envíos de un pedido que esperan una decisión (devueltos o incidentados sin decidir). Lo que enseña
        /// la pestaña «Entrega» del detalle del pedido; conserva el orden de la API.
        /// </summary>
        public static List<EnvioDevueltoModel> PendientesDeDecidirDelPedido(IEnumerable<EnvioDevueltoModel> lista, string empresa, int pedido)
        {
            if (lista == null)
            {
                return new List<EnvioDevueltoModel>();
            }
            string empresaLimpia = (empresa ?? string.Empty).Trim();
            return lista.Where(d => d != null && d.Pedido == pedido && d.SinDecidir
                                    && (string.IsNullOrEmpty(empresaLimpia) || string.IsNullOrWhiteSpace(d.Empresa) || d.Empresa.Trim() == empresaLimpia))
                        .ToList();
        }

        /// <summary>NestoAPI#870: la columna «Caja»: esperando, ha vuelto (con día y hora) o nada.</summary>
        public string TextoCaja
        {
            get
            {
                if (HaVuelto)
                {
                    return FechaHaVuelto.HasValue ? $"Ha vuelto ({FechaHaVuelto.Value:dd/MM HH:mm})" : "Ha vuelto";
                }
                if (ReenvioEsperandoCaja)
                {
                    return "Esperando la caja";
                }
                return string.Empty;
            }
        }

        /// <summary>NestoAPI#870: el tooltip de la columna «Caja»: quién y cómo la dio por vuelta.</summary>
        public string DetalleCaja
        {
            get
            {
                if (HaVuelto)
                {
                    string como = TextoComoHaVuelto(ComoHaVuelto);
                    string quien = string.IsNullOrWhiteSpace(UsuarioHaVuelto) ? string.Empty : $" por {UsuarioHaVuelto.Trim()}";
                    string cuando = FechaHaVuelto.HasValue ? $" el {FechaHaVuelto.Value:dd/MM/yyyy HH:mm}" : string.Empty;
                    return $"Ha vuelto{cuando}{quien}{como}";
                }
                if (ReenvioEsperandoCaja)
                {
                    return $"El reenvío {EnvioNuevo} no puede salir hasta que vuelva esta caja. Cuando llegue, léala en Ariadna («Ha vuelto un paquete») o pulse «Ya está aquí».";
                }
                return null;
            }
        }

        public static string TextoComoHaVuelto(string como)
        {
            switch (como)
            {
                case "Lectura": return " (leída en Ariadna)";
                case "YaEstaAqui": return " (botón «Ya está aquí»)";
                case "AlImprimir": return " (al imprimir el reenvío)";
                default: return string.Empty;
            }
        }

        public bool SinDecidir => string.IsNullOrWhiteSpace(Decision) || Decision == SIN_DECIDIR;

        public string TextoEstado => Estado == ESTADO_DEVUELTO ? "Devuelto" : Estado == ESTADO_INCIDENTADO ? "Incidentado" : $"Estado {Estado}";

        /// <summary>Sugerencia 1356: la línea del bloque del detalle del pedido: «Envío 251300 (GLS) · Devuelto el 18/11/2026: AUSENTE».</summary>
        public string Resumen
        {
            get
            {
                string agencia = string.IsNullOrWhiteSpace(NombreAgencia) ? string.Empty : $" ({NombreAgencia.Trim()})";
                string fecha = Fecha == default(DateTime) ? string.Empty : $" el {Fecha:dd/MM/yyyy}";
                string motivo = string.IsNullOrWhiteSpace(DetalleEstado) ? string.Empty : $": {DetalleEstado.Trim()}";
                return $"Envío {Numero}{agencia} · {TextoEstado}{fecha}{motivo}";
            }
        }

        /// <summary>Sugerencia 1356: a quién y adónde iba («NOMBRE · Calle 1, 28001 Madrid»), lo que no esté se omite.</summary>
        public string Destino
        {
            get
            {
                string lugar = string.Join(" ", new[] { CodPostal, Poblacion }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()));
                string direccion = string.Join(", ", new[] { Direccion?.Trim(), lugar }.Where(t => !string.IsNullOrWhiteSpace(t)));
                return string.Join(" · ", new[] { Nombre?.Trim(), direccion }.Where(t => !string.IsNullOrWhiteSpace(t)));
            }
        }

        /// <summary>Lo que ve el almacén: qué hacer con la caja cuando llegue.</summary>
        public string TextoDecision
        {
            get
            {
                if (SinDecidir)
                {
                    return "Sin decidir";
                }
                if (Decision == ABONAR)
                {
                    return TextoAbono ?? "Abonar"; // circuito de devoluciones: el estado del abono
                }
                if (Decision == REENVIAR)
                {
                    string portes = PortesIncluidos ? " (con portes)" : string.Empty;
                    return EnvioNuevoConEtiqueta
                        ? $"Reenviado en el envío {EnvioNuevo}{portes}"
                        : $"REENVIAR: envío {EnvioNuevo} listo para imprimir la etiqueta{portes}";
                }
                return Decision;
            }
        }
    }

    /// <summary>NestoAPI#699: el cuerpo de POST api/EnviosAgencias/{id}/Reenviar (mismos nombres que ReenviarEnvioDTO).</summary>
    public class ReenvioEnvioPeticion
    {
        public string Direccion { get; set; }
        public string CodPostal { get; set; }
        public string Poblacion { get; set; }
        public string Provincia { get; set; }
        public string Telefono { get; set; }
        public string Movil { get; set; }
        public string Observaciones { get; set; }
        public bool IncluirPortes { get; set; }
    }

    /// <summary>NestoAPI#699: la respuesta de Reenviar y de Abonar (DecisionReenvioDTO).</summary>
    public class DecisionReenvioModel
    {
        public int EnvioOrigen { get; set; }
        public int? Pedido { get; set; }
        public string Decision { get; set; }
        public int? EnvioNuevo { get; set; }
        public string CodigoBarras { get; set; }
        public bool PortesIncluidos { get; set; }
        public decimal Reembolso { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>Sugerencia 1552: la respuesta de POST y DELETE api/EnviosAgencias/{id}/Vuelve (EnvioVuelveDTO).</summary>
    public class EnvioVuelveModel
    {
        public int Envio { get; set; }
        public int? Pedido { get; set; }
        public short Estado { get; set; }
        /// <summary>Cómo queda: true = marcado «vuelve».</summary>
        public bool Vuelve { get; set; }
        public DateTime? FechaVuelve { get; set; }
        public string UsuarioVuelve { get; set; }
        /// <summary>No ha cambiado nada (ya estaba marcado, o ya no lo estaba).</summary>
        public bool SinCambios { get; set; }
        public string Decision { get; set; }
        public int? EnvioNuevo { get; set; }
        /// <summary>Para el usuario, de usted, tal cual.</summary>
        public string Mensaje { get; set; }
    }

    /// <summary>NestoAPI#699: leer los devueltos y decidir sobre uno (volver a enviar o abonar).</summary>
    public interface IServicioEnviosDevueltos
    {
        /// <summary>GET api/EnviosAgencias/Devueltos?empresa=: devueltos e incidentados de 60 días con su decisión.</summary>
        Task<List<EnvioDevueltoModel>> Cargar(string empresa);
        /// <summary>
        /// Sugerencia 1356 (fleco, 19/11/26): GET api/EnviosAgencias/Devueltos?empresa=&amp;pedido=: solo los de ese pedido (antes el
        /// detalle del pedido bajaba los 60 días de toda la empresa). Una API anterior ignora «pedido» y devuelve todos: quien llama
        /// sigue filtrando por el pedido.
        /// </summary>
        Task<List<EnvioDevueltoModel>> CargarDelPedido(string empresa, int pedido);
        /// <summary>
        /// Sugerencia 1552: GET api/EnviosAgencias/Devueltos?empresa=&amp;soloVuelven=true: los devueltos y los incidentados marcados
        /// «vuelve» (o cuya caja ya ha vuelto). Una API anterior (o sin el script) ignora el parámetro y devuelve todos, como antes.
        /// </summary>
        Task<List<EnvioDevueltoModel>> CargarQueVuelven(string empresa);
        /// <summary>
        /// Sugerencia 1552: GET api/EnviosAgencias/Incidentados/Decisiones?empresa=: cada incidentado con su marca «vuelve» y lo
        /// apuntado para cuando llegue. <c>null</c> si la API todavía no lo tiene (404) o le falta el script (400): la pestaña
        /// Incidentados se queda como antes.
        /// </summary>
        Task<List<EnvioDevueltoModel>> CargarIncidentadosConDecision(string empresa);
        Task<DecisionReenvioModel> Reenviar(int numeroEnvio, ReenvioEnvioPeticion peticion);
        Task<DecisionReenvioModel> Abonar(int numeroEnvio);
        /// <summary>Sugerencia 1552: POST api/EnviosAgencias/{id}/Vuelve. Lanza <see cref="ApiRepartoException"/> con el Message de la API.</summary>
        Task<EnvioVuelveModel> MarcarVuelve(int numeroEnvio);
        /// <summary>Sugerencia 1552: DELETE api/EnviosAgencias/{id}/Vuelve. Lanza <see cref="ApiRepartoException"/> con el Message de la API.</summary>
        Task<EnvioVuelveModel> QuitarVuelve(int numeroEnvio);
        /// <summary>
        /// Circuito de devoluciones: GET api/EnviosAgencias/{id}/LineasParaAbonar: lo que salió en el envío y se puede abonar, por facturas.
        /// Lanza <see cref="ApiRepartoException"/> con el Message (y el Codigo) de la API.
        /// </summary>
        Task<LineasParaAbonarEnvioModel> LeerLineasParaAbonar(int numeroEnvio);
        /// <summary>
        /// Circuito de devoluciones: POST api/EnviosAgencias/{id}/Abono: la rectificativa solo de lo que ha vuelto (o, con Ensayo, lo que
        /// se abonaría). Lanza <see cref="ApiRepartoException"/> con el Message y el Codigo (CAJA_NO_HA_VUELTO, LINEAS_INVALIDAS…).
        /// </summary>
        Task<AbonoEnvioResultadoModel> AbonarLoQueHaVuelto(int numeroEnvio, AbonarEnvioPeticion peticion);
        /// <summary>Circuito de devoluciones: POST api/EnviosAgencias/{id}/AbonoHecho (se abonó por fuera, con su rectificativa).</summary>
        Task<EstadoAbonoEnvioModel> ApuntarAbonoHecho(int numeroEnvio, AbonoHechoEnvioPeticion peticion);
        /// <summary>Circuito de devoluciones: POST api/EnviosAgencias/{id}/NoProcedeAbonar { Motivo }.</summary>
        Task<EstadoAbonoEnvioModel> NoProcedeAbonar(int numeroEnvio, string motivo);
        /// <summary>
        /// Circuito de devoluciones: POST api/EnviosAgencias/{id}/CambiarDecision {Decision, Motivo y, con Reenviar, los datos del reenvío}.
        /// Lanza <see cref="ApiRepartoException"/> con el Message y el Codigo (CAJA_YA_HA_VUELTO, REENVIO_CON_ETIQUETA, ABONO_HECHO…).
        /// </summary>
        Task<CambioDecisionEnvioModel> CambiarDecision(int numeroEnvio, CambiarDecisionEnvioPeticion peticion);
    }

    /// <summary>
    /// Las llamadas a la API de los devueltos: las usan Agencias (por AgenciaService) y el detalle del pedido. Lanza
    /// <see cref="InvalidOperationException"/> con el motivo de la API (400/404/409) y <see cref="UnauthorizedAccessException"/>
    /// con un mensaje de usted si la API contesta 401/403.
    /// </summary>
    public class ServicioEnviosDevueltos : IServicioEnviosDevueltos
    {
        public const string MENSAJE_SIN_PERMISO = "No tiene permiso para decidir sobre los envíos devueltos: lo deciden quien hizo el pedido, su vendedor, Almacén, Administración o Dirección. Pídaselo a alguno de ellos.";
        public const string MENSAJE_SIN_PERMISO_VUELVE = "No tiene permiso para marcar la devolución a origen de un envío: lo hacen quien hizo el pedido, su vendedor, Almacén, Administración o Dirección.";

        /// <summary>Lo que dice Web API en un 401/403 genérico (sin motivo propio): entonces se enseña <see cref="MENSAJE_SIN_PERMISO"/>.</summary>
        private const string AUTORIZACION_DENEGADA = "Authorization has been denied";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioEnviosDevueltos(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public static string RutaDevueltos(string empresa) => $"EnviosAgencias/Devueltos?empresa={Uri.EscapeDataString((empresa ?? string.Empty).Trim())}";
        public static string RutaDevueltosDelPedido(string empresa, int pedido) => $"{RutaDevueltos(empresa)}&pedido={pedido}";
        public static string RutaDevueltosQueVuelven(string empresa) => $"{RutaDevueltos(empresa)}&soloVuelven=true";
        public static string RutaIncidentadosConDecision(string empresa) => $"EnviosAgencias/Incidentados/Decisiones?empresa={Uri.EscapeDataString((empresa ?? string.Empty).Trim())}";
        public static string RutaReenviar(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/Reenviar";
        public static string RutaAbonar(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/Abonar";
        public static string RutaVuelve(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/Vuelve";
        public static string CuerpoReenviar(ReenvioEnvioPeticion peticion) => JsonConvert.SerializeObject(peticion ?? new ReenvioEnvioPeticion());

        /// <summary>
        /// El texto de un error de la API para el usuario (el «Message» del JSON, la cadena JSON o el cuerpo tal cual). Un 403 con
        /// motivo propio de la API (quién puede decidir) se enseña tal cual; el genérico de Web API, con <see cref="MENSAJE_SIN_PERMISO"/>.
        /// </summary>
        public static Exception ExcepcionDeRespuesta(HttpStatusCode codigo, string cuerpo)
        {
            if (codigo == HttpStatusCode.Forbidden || codigo == HttpStatusCode.Unauthorized)
            {
                string motivo = codigo == HttpStatusCode.Forbidden ? ErroresApiReparto.MensajeDelCuerpo(cuerpo, out _) : null;
                bool motivoPropio = !string.IsNullOrWhiteSpace(motivo) && motivo.IndexOf(AUTORIZACION_DENEGADA, StringComparison.OrdinalIgnoreCase) < 0;
                return new UnauthorizedAccessException(motivoPropio ? motivo : MENSAJE_SIN_PERMISO);
            }
            return new InvalidOperationException(ServicioEnvioCorreoDocumentos.MensajeDeError(cuerpo));
        }

        public Task<List<EnvioDevueltoModel>> Cargar(string empresa) => Leer(RutaDevueltos(empresa));

        public Task<List<EnvioDevueltoModel>> CargarDelPedido(string empresa, int pedido) => Leer(RutaDevueltosDelPedido(empresa, pedido));

        public Task<List<EnvioDevueltoModel>> CargarQueVuelven(string empresa) => Leer(RutaDevueltosQueVuelven(empresa));

        public Task<List<EnvioDevueltoModel>> CargarIncidentadosConDecision(string empresa)
            => Leer(RutaIncidentadosConDecision(empresa), nuloSiNoEsta: true);

        /// <summary>Sugerencia 1552: sin el endpoint (404, API anterior) o sin el script (400), la pantalla sigue como antes.</summary>
        public static bool EsApiSinDecisionesDeIncidentados(HttpStatusCode codigo)
            => codigo == HttpStatusCode.NotFound || codigo == HttpStatusCode.BadRequest || codigo == HttpStatusCode.MethodNotAllowed;

        private async Task<List<EnvioDevueltoModel>> Leer(string ruta, bool nuloSiNoEsta = false)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync(ruta).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (nuloSiNoEsta && EsApiSinDecisionesDeIncidentados(respuesta.StatusCode))
                {
                    return null;
                }
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw ExcepcionDeRespuesta(respuesta.StatusCode, cuerpo);
                }
                return (string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<List<EnvioDevueltoModel>>(cuerpo))
                    ?? new List<EnvioDevueltoModel>();
            }
        }

        public Task<DecisionReenvioModel> Reenviar(int numeroEnvio, ReenvioEnvioPeticion peticion)
            => PostDecision(RutaReenviar(numeroEnvio), CuerpoReenviar(peticion));

        public Task<DecisionReenvioModel> Abonar(int numeroEnvio) => PostDecision(RutaAbonar(numeroEnvio), "{}");

        public Task<EnvioVuelveModel> MarcarVuelve(int numeroEnvio) => EnviarVuelve(HttpMethod.Post, numeroEnvio);

        public Task<EnvioVuelveModel> QuitarVuelve(int numeroEnvio) => EnviarVuelve(HttpMethod.Delete, numeroEnvio);

        private async Task<EnvioVuelveModel> EnviarVuelve(HttpMethod metodo, int numeroEnvio)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var peticion = new HttpRequestMessage(metodo, RutaVuelve(numeroEnvio)))
            using (HttpResponseMessage respuesta = await client.SendAsync(peticion).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    // 403/404/409/503: el Message de la API tal cual
                    throw ErroresApiReparto.Excepcion((int)respuesta.StatusCode, cuerpo, MENSAJE_SIN_PERMISO_VUELVE);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<EnvioVuelveModel>(cuerpo);
            }
        }

        // ===== Circuito de devoluciones (NestoAPI, Carlos 02/12/26) =====

        public const string MENSAJE_SIN_PERMISO_ABONAR = "Solo Almacén, Administración (Logística) o Dirección pueden abonar un envío devuelto o apuntar su abono.";

        public static string RutaLineasParaAbonar(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/LineasParaAbonar";
        public static string RutaAbono(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/Abono";
        public static string RutaAbonoHecho(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/AbonoHecho";
        public static string RutaNoProcedeAbonar(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/NoProcedeAbonar";

        public async Task<LineasParaAbonarEnvioModel> LeerLineasParaAbonar(int numeroEnvio)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync(RutaLineasParaAbonar(numeroEnvio)).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw ErroresApiReparto.Excepcion((int)respuesta.StatusCode, cuerpo, MENSAJE_SIN_PERMISO_ABONAR);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<LineasParaAbonarEnvioModel>(cuerpo);
            }
        }

        public Task<AbonoEnvioResultadoModel> AbonarLoQueHaVuelto(int numeroEnvio, AbonarEnvioPeticion peticion)
            => PostCircuito<AbonoEnvioResultadoModel>(RutaAbono(numeroEnvio), JsonConvert.SerializeObject(peticion ?? new AbonarEnvioPeticion()));

        public Task<EstadoAbonoEnvioModel> ApuntarAbonoHecho(int numeroEnvio, AbonoHechoEnvioPeticion peticion)
            => PostCircuito<EstadoAbonoEnvioModel>(RutaAbonoHecho(numeroEnvio), JsonConvert.SerializeObject(peticion ?? new AbonoHechoEnvioPeticion()));

        public Task<EstadoAbonoEnvioModel> NoProcedeAbonar(int numeroEnvio, string motivo)
            => PostCircuito<EstadoAbonoEnvioModel>(RutaNoProcedeAbonar(numeroEnvio), JsonConvert.SerializeObject(new { Motivo = motivo?.Trim() }));

        public static string RutaCambiarDecision(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/CambiarDecision";

        public Task<CambioDecisionEnvioModel> CambiarDecision(int numeroEnvio, CambiarDecisionEnvioPeticion peticion)
            => PostCircuito<CambioDecisionEnvioModel>(RutaCambiarDecision(numeroEnvio), JsonConvert.SerializeObject(peticion ?? new CambiarDecisionEnvioPeticion()));

        /// <summary>Los POST del circuito: 400/403/404/409/503 con el { Message, Codigo } de la API tal cual (<see cref="ApiRepartoException"/>).</summary>
        private async Task<T> PostCircuito<T>(string ruta, string cuerpoPeticion) where T : class
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(cuerpoPeticion, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage respuesta = await client.PostAsync(ruta, contenido).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw ErroresApiReparto.Excepcion((int)respuesta.StatusCode, cuerpo, MENSAJE_SIN_PERMISO_ABONAR);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
            }
        }

        private async Task<DecisionReenvioModel> PostDecision(string ruta, string cuerpoPeticion)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(cuerpoPeticion, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage respuesta = await client.PostAsync(ruta, contenido).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw ExcepcionDeRespuesta(respuesta.StatusCode, cuerpo);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<DecisionReenvioModel>(cuerpo);
            }
        }
    }

    public enum ResultadoDecisionDevuelto
    {
        /// <summary>No se ha hecho nada (sin envío, ya decidido o el usuario ha cancelado).</summary>
        SinCambios,
        /// <summary>La API ha apuntado la decisión: hay que recargar la lista.</summary>
        Decidido,
        /// <summary>La API ha fallado; el usuario ya ha visto el motivo.</summary>
        Error
    }

    /// <summary>
    /// NestoAPI#699 / sugerencia 1356: decidir sobre un envío devuelto o incidentado, el mismo paso en Agencias › Devueltos y en la
    /// pestaña «Entrega» del detalle del pedido. «Volver a enviar…» abre <see cref="ReenviarEnvioDialogViewModel"/> con la dirección
    /// y los teléfonos del envío para corregirlos; «Abonar» pide confirmación y solo apunta la decisión (el abono se hace con Copiar
    /// factura). Enseña el resultado o el error (de usted); quien lo llama solo recarga si devuelve <see cref="ResultadoDecisionDevuelto.Decidido"/>.
    /// </summary>
    public class DecisorEnviosDevueltos
    {
        public const string TITULO_REENVIAR = "Volver a enviar";
        public const string TITULO_ABONAR = "Abonar";

        private readonly Func<int, ReenvioEnvioPeticion, Task<DecisionReenvioModel>> _reenviar;
        private readonly Func<int, Task<DecisionReenvioModel>> _abonar;
        private readonly IServicioDialogos _dialogos;
        private readonly Action<Exception> _registrarError;
        private readonly Action<bool> _ocupado;
        private readonly Func<int, CambiarDecisionEnvioPeticion, Task<CambioDecisionEnvioModel>> _cambiarDecision;

        /// <param name="registrarError">Para ELMAH (opcional): el error no se calla, también se le enseña al usuario.</param>
        /// <param name="ocupado">La pantalla está ocupada mientras se llama a la API (no mientras se ve el diálogo).</param>
        /// <param name="cambiarDecision">Circuito de devoluciones: POST …/CambiarDecision (opcional: sin él, «Cambiar decisión…» no hace nada).</param>
        public DecisorEnviosDevueltos(Func<int, ReenvioEnvioPeticion, Task<DecisionReenvioModel>> reenviar, Func<int, Task<DecisionReenvioModel>> abonar,
            IServicioDialogos dialogos, Action<Exception> registrarError = null, Action<bool> ocupado = null,
            Func<int, CambiarDecisionEnvioPeticion, Task<CambioDecisionEnvioModel>> cambiarDecision = null)
        {
            _reenviar = reenviar ?? throw new ArgumentNullException(nameof(reenviar));
            _abonar = abonar ?? throw new ArgumentNullException(nameof(abonar));
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
            _registrarError = registrarError;
            _ocupado = ocupado;
            _cambiarDecision = cambiarDecision;
        }

        public DecisorEnviosDevueltos(IServicioEnviosDevueltos servicio, IServicioDialogos dialogos, Action<Exception> registrarError = null, Action<bool> ocupado = null)
            : this((servicio ?? throw new ArgumentNullException(nameof(servicio))).Reenviar, servicio.Abonar, dialogos, registrarError, ocupado, servicio.CambiarDecision)
        {
        }

        public const string TITULO_CAMBIAR_DECISION = "Cambiar decisión";

        /// <summary>
        /// Circuito de devoluciones (NestoAPI, 02/12/26): «Cambiar decisión…» mientras la caja no ha llegado (solo si la API dice
        /// <see cref="EnvioDevueltoModel.PuedeCambiarDecision"/>): pide la decisión nueva y el motivo (obligatorio) y, para «Volver a enviar»,
        /// los datos del reenvío con el diálogo de siempre. Enseña el Mensaje y los Avisos de la API o, si no deja (409 REENVIO_CON_ETIQUETA,
        /// CAJA_YA_HA_VUELTO…), su texto tal cual.
        /// </summary>
        public async Task<ResultadoDecisionDevuelto> CambiarDecision(EnvioDevueltoModel devuelto)
        {
            if (devuelto == null || !devuelto.PuedeCambiarDecision || _cambiarDecision == null)
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            ResultadoDialogo eleccion = await _dialogos.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_ENVIO, devuelto.Numero },
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION_ACTUAL, devuelto.Decision },
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_TEXTO_DECISION_ACTUAL, devuelto.TextoDecision }
            });
            if (eleccion == null || eleccion.Result != ResultadoBoton.OK)
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            string decision = eleccion.Parameters?.GetValue<string>(CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION);
            string motivo = eleccion.Parameters?.GetValue<string>(CambiarDecisionEnvioDialogViewModel.PARAMETRO_MOTIVO)?.Trim();
            if (string.IsNullOrWhiteSpace(decision) || string.IsNullOrWhiteSpace(motivo))
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            var peticion = new CambiarDecisionEnvioPeticion { Decision = decision, Motivo = motivo };
            if (decision == EnvioDevueltoModel.REENVIAR)
            {
                // Los datos del reenvío, con el diálogo de siempre («Volver a enviar»)
                ResultadoDialogo datos = await _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, ParametrosReenvio(devuelto));
                if (datos == null || datos.Result != ResultadoBoton.OK)
                {
                    return ResultadoDecisionDevuelto.SinCambios;
                }
                ReenvioEnvioPeticion reenvio = PeticionReenvio(datos.Parameters);
                peticion.Direccion = reenvio.Direccion;
                peticion.CodPostal = reenvio.CodPostal;
                peticion.Poblacion = reenvio.Poblacion;
                peticion.Provincia = reenvio.Provincia;
                peticion.Telefono = reenvio.Telefono;
                peticion.Movil = reenvio.Movil;
                peticion.Observaciones = reenvio.Observaciones;
                peticion.IncluirPortes = reenvio.IncluirPortes;
            }
            try
            {
                _ocupado?.Invoke(true);
                CambioDecisionEnvioModel cambio = await _cambiarDecision(devuelto.Numero, peticion);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_CAMBIAR_DECISION, TextoResultadoCambio(devuelto, cambio));
                return ResultadoDecisionDevuelto.Decidido;
            }
            catch (Exception ex)
            {
                _ocupado?.Invoke(false);
                Registrar(ex);
                _dialogos.ShowError($"No se ha podido cambiar lo decidido del envío {devuelto.Numero}:\r{ex.Message}");
                return ResultadoDecisionDevuelto.Error;
            }
        }

        /// <summary>El Mensaje de la API (o uno propio) y sus Avisos, uno por línea.</summary>
        public static string TextoResultadoCambio(EnvioDevueltoModel devuelto, CambioDecisionEnvioModel cambio)
        {
            string mensaje = cambio?.Mensaje;
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = cambio?.SinCambios == true
                    ? $"El envío {devuelto?.Numero} ya estaba así: no se ha cambiado nada."
                    : $"Cambiado lo decidido del envío {devuelto?.Numero}.";
            }
            if (cambio?.Avisos != null && cambio.Avisos.Any(a => !string.IsNullOrWhiteSpace(a)))
            {
                mensaje += "\r\r" + string.Join("\r", cambio.Avisos.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()));
            }
            return mensaje;
        }

        public static ParametrosDialogo ParametrosReenvio(EnvioDevueltoModel devuelto)
        {
            return new ParametrosDialogo
            {
                { ReenviarEnvioDialogViewModel.PARAMETRO_ENVIO, devuelto.Numero },
                { ReenviarEnvioDialogViewModel.PARAMETRO_PEDIDO, devuelto.Pedido.HasValue ? devuelto.Pedido.Value.ToString() : string.Empty },
                { ReenviarEnvioDialogViewModel.PARAMETRO_NOMBRE, devuelto.Nombre },
                { ReenviarEnvioDialogViewModel.PARAMETRO_DIRECCION, devuelto.Direccion },
                { ReenviarEnvioDialogViewModel.PARAMETRO_COD_POSTAL, devuelto.CodPostal },
                { ReenviarEnvioDialogViewModel.PARAMETRO_POBLACION, devuelto.Poblacion },
                { ReenviarEnvioDialogViewModel.PARAMETRO_PROVINCIA, devuelto.Provincia },
                { ReenviarEnvioDialogViewModel.PARAMETRO_TELEFONO, devuelto.Telefono },
                { ReenviarEnvioDialogViewModel.PARAMETRO_MOVIL, devuelto.Movil },
                { ReenviarEnvioDialogViewModel.PARAMETRO_OBSERVACIONES, devuelto.Observaciones }
            };
        }

        public static ReenvioEnvioPeticion PeticionReenvio(ParametrosDialogo parametros)
        {
            return new ReenvioEnvioPeticion
            {
                Direccion = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_DIRECCION),
                CodPostal = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_COD_POSTAL),
                Poblacion = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_POBLACION),
                Provincia = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_PROVINCIA),
                Telefono = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_TELEFONO),
                Movil = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_MOVIL),
                Observaciones = parametros.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_OBSERVACIONES),
                IncluirPortes = parametros.GetValue<bool>(ReenviarEnvioDialogViewModel.PARAMETRO_INCLUIR_PORTES)
            };
        }

        /// <summary>«Pedido 925137» o, sin pedido, «envío 251300»: cómo se nombra en las preguntas.</summary>
        public static string Descripcion(EnvioDevueltoModel devuelto)
            => devuelto.Pedido.HasValue ? $"el pedido {devuelto.Pedido}" : $"el envío {devuelto.Numero}";

        public static string TextoResultadoReenvio(DecisionReenvioModel decision)
        {
            string mensaje = decision?.Mensaje ?? $"Envío nuevo {decision?.EnvioNuevo} creado: imprima la etiqueta cuando llegue la caja.";
            if (decision?.Avisos != null && decision.Avisos.Any())
            {
                mensaje += "\r\r" + string.Join("\r", decision.Avisos);
            }
            return mensaje;
        }

        /// <summary>«El cliente lo sigue queriendo: volver a enviar…».</summary>
        public async Task<ResultadoDecisionDevuelto> Reenviar(EnvioDevueltoModel devuelto)
        {
            if (devuelto == null || !devuelto.SinDecidir)
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            ResultadoDialogo resultado = await _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, ParametrosReenvio(devuelto));
            if (resultado == null || resultado.Result != ResultadoBoton.OK)
            {
                return ResultadoDecisionDevuelto.SinCambios; // cancelado
            }
            ReenvioEnvioPeticion peticion = PeticionReenvio(resultado.Parameters);
            try
            {
                _ocupado?.Invoke(true);
                DecisionReenvioModel decision = await _reenviar(devuelto.Numero, peticion);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_REENVIAR, TextoResultadoReenvio(decision));
                return ResultadoDecisionDevuelto.Decidido;
            }
            catch (Exception ex)
            {
                _ocupado?.Invoke(false);
                Registrar(ex);
                _dialogos.ShowError($"No se ha podido volver a enviar el envío {devuelto.Numero}:\r{ex.Message}");
                return ResultadoDecisionDevuelto.Error;
            }
        }

        /// <summary>«No lo quiere: abonar». Solo lo apunta: el abono se hace con Copiar factura.</summary>
        public async Task<ResultadoDecisionDevuelto> Abonar(EnvioDevueltoModel devuelto)
        {
            if (devuelto == null || !devuelto.SinDecidir)
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            string descripcion = Descripcion(devuelto);
            if (!_dialogos.ShowConfirmationAnswer(TITULO_ABONAR, $"¿Confirma que el cliente no quiere {descripcion} y hay que abonarlo?"))
            {
                return ResultadoDecisionDevuelto.SinCambios;
            }
            try
            {
                _ocupado?.Invoke(true);
                DecisionReenvioModel decision = await _abonar(devuelto.Numero);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_ABONAR,
                    decision?.Mensaje ?? "Marcado para abonar: hágalo con Copiar factura (abono + rehacer si hiciera falta).");
                return ResultadoDecisionDevuelto.Decidido;
            }
            catch (Exception ex)
            {
                _ocupado?.Invoke(false);
                Registrar(ex);
                _dialogos.ShowError($"No se ha podido marcar para abonar {descripcion}:\r{ex.Message}");
                return ResultadoDecisionDevuelto.Error;
            }
        }

        private void Registrar(Exception ex)
        {
            if (ex is UnauthorizedAccessException || (ex is ApiRepartoException api && api.CodigoHttp > 0 && api.CodigoHttp < 500))
            {
                return; // sin permiso o la API dice que no (409…): no es un error del sistema
            }
            try
            {
                _registrarError?.Invoke(ex);
            }
            catch
            {
                // el registro nunca tapa el error al usuario
            }
        }
    }
}

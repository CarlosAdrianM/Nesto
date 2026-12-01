using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ControlesUsuario.Notificaciones
{
    /// <summary>
    /// Nesto#657 (sugerencia 1523): una solicitud de autorización de un pedido tal y como la devuelve
    /// GET api/PedidosVenta/Autorizaciones (AutorizacionPedidoDTO de NestoAPI, con PuedeAutorizar/PuedeAnular de NestoAPI#909).
    /// Solo lo que pinta el aviso de la lista de pedidos.
    /// </summary>
    public class AutorizacionPendientePedido
    {
        public const string ESTADO_PENDIENTE = "Pendiente";

        public int Id { get; set; }
        public string Estado { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string NombreCliente { get; set; }
        public string Solicitante { get; set; }
        public string NombreSolicitante { get; set; }
        public DateTime? FechaSolicitud { get; set; }
        /// <summary>Base imponible del borrador.</summary>
        public decimal? Importe { get; set; }
        /// <summary>NestoAPI#909: quien pregunta puede autorizarla (pendiente, no es suya y la regla le deja).</summary>
        public bool PuedeAutorizar { get; set; }
        /// <summary>NestoAPI#909: es suya y está pendiente.</summary>
        public bool PuedeAnular { get; set; }

        public bool EstaPendiente => string.Equals(Estado?.Trim(), ESTADO_PENDIENTE, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Nesto#657: las solicitudes de autorización pendientes que ve el usuario (las suyas y las que puede autorizar).</summary>
    public interface IServicioAutorizacionesPendientes
    {
        /// <summary>GET api/PedidosVenta/Autorizaciones?pendientes=true&amp;mias=false. Lanza si la API no contesta bien.</summary>
        Task<List<AutorizacionPendientePedido>> LeerPendientes();
    }

    public class ServicioAutorizacionesPendientes : IServicioAutorizacionesPendientes
    {
        /// <summary>La misma lista que la ventana «Autorizaciones de pedidos» con «Ver también las resueltas» sin marcar.</summary>
        public const string RUTA = "PedidosVenta/Autorizaciones?pendientes=true&mias=false";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioAutorizacionesPendientes(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public async Task<List<AutorizacionPendientePedido>> LeerPendientes()
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync(RUTA).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"La API ha contestado {(int)respuesta.StatusCode} al leer las autorizaciones pendientes.");
                }
                return string.IsNullOrWhiteSpace(cuerpo)
                    ? new List<AutorizacionPendientePedido>()
                    : JsonConvert.DeserializeObject<List<AutorizacionPendientePedido>>(cuerpo) ?? new List<AutorizacionPendientePedido>();
            }
        }
    }

    /// <summary>Nesto#657: una solicitud del aviso, con sus textos ya preparados.</summary>
    public class FilaAvisoAutorizacion
    {
        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        public FilaAvisoAutorizacion(AutorizacionPendientePedido solicitud, bool paraAutorizar, DateTime hoy)
        {
            Solicitud = solicitud ?? throw new ArgumentNullException(nameof(solicitud));
            ParaAutorizar = paraAutorizar;
            TextoDesde = TextoDesdeCuando(solicitud.FechaSolicitud, hoy);
        }

        public AutorizacionPendientePedido Solicitud { get; }
        public int Id => Solicitud.Id;
        /// <summary>True: la tiene que autorizar el usuario. False: la pidió él y espera a que se la autoricen.</summary>
        public bool ParaAutorizar { get; }
        public string NumeroCliente => Solicitud.Cliente?.Trim();
        public string NombreCliente => Solicitud.NombreCliente?.Trim();
        public string TextoImporte => Solicitud.Importe.HasValue ? Solicitud.Importe.Value.ToString("C2", ES) : null;
        public string Solicitante => string.IsNullOrWhiteSpace(Solicitud.NombreSolicitante) ? Solicitud.Solicitante?.Trim() : Solicitud.NombreSolicitante.Trim();
        /// <summary>«desde el viernes 27/11», «desde hoy», «desde ayer».</summary>
        public string TextoDesde { get; }
        public string TextoQuien => ParaAutorizar ? "Pendiente de que usted lo autorice" : "Pendiente de que se lo autoricen";

        /// <summary>«cliente 32690, 256,28 €, desde el viernes 27/11» (lo que haya).</summary>
        public string TextoCorto => string.Join(", ", new[] {
            string.IsNullOrEmpty(NumeroCliente) ? null : "cliente " + NumeroCliente,
            TextoImporte,
            TextoDesde }.Where(t => !string.IsNullOrEmpty(t)));

        /// <summary>La línea de la lista: «Cliente 32690 · NOMBRE · 256,28 € · la pidió Sancho · desde el viernes 27/11».</summary>
        public string TextoLinea => string.Join(" · ", new[] {
            string.IsNullOrEmpty(NumeroCliente) ? null : "Cliente " + NumeroCliente,
            NombreCliente,
            TextoImporte,
            string.IsNullOrEmpty(Solicitante) ? null : "la pidió " + Solicitante,
            TextoDesde }.Where(t => !string.IsNullOrEmpty(t)));

        /// <summary>PURA. «desde hoy», «desde ayer», «desde el viernes 27/11» (con el año si no es el de hoy); null sin fecha.</summary>
        public static string TextoDesdeCuando(DateTime? fecha, DateTime hoy)
        {
            if (!fecha.HasValue)
            {
                return null;
            }
            DateTime dia = fecha.Value.Date;
            if (dia >= hoy.Date)
            {
                return "desde hoy";
            }
            if (dia == hoy.Date.AddDays(-1))
            {
                return "desde ayer";
            }
            string formato = dia.Year == hoy.Year ? "dddd dd/MM" : "dddd dd/MM/yyyy";
            return "desde el " + dia.ToString(formato, ES);
        }
    }

    /// <summary>
    /// Nesto#657 (sugerencia 1523, decisión de Carlos 01/12/26): un pedido que se manda a autorizar no existe como pedido hasta que se
    /// autoriza, así que «desaparecía». No va como una fila más de la lista de pedidos (no es un pedido: no tiene número ni estado y se
    /// colaría en los recuentos): va en un AVISO encima de la lista, solo cuando hay solicitudes pendientes que el usuario ve (las
    /// suyas y las que puede autorizar, lo que ya decide la API en GET api/PedidosVenta/Autorizaciones). Cada una abre ESA solicitud en
    /// «Autorizaciones de pedidos», como la campana. Se refresca al aparecer la lista y con el aviso de SignalR de notificaciones nuevas
    /// (las solicitudes y sus respuestas llegan a la campana); sin temporizadores. Si la API falla, no se enseña nada.
    /// </summary>
    public class AvisoAutorizacionesPendientesViewModel : ObservableObject
    {
        internal const string REGION_PRINCIPAL = "MainRegion";

        private readonly IServicioAutorizacionesPendientes _servicio;
        private readonly IServicioNavegacion _navegacion;
        private readonly IConfiguracion _configuracion;
        private readonly IAvisosEnTiempoReal _avisos;
        private readonly Func<DateTime> _ahora;
        private readonly Dispatcher _dispatcher;
        private bool _cargando;
        private bool _otraVuelta;
        private bool _escuchando;

        public AvisoAutorizacionesPendientesViewModel(IServicioAutorizacionesPendientes servicio, IServicioNavegacion navegacion,
            IConfiguracion configuracion, IAvisosEnTiempoReal avisos = null, Func<DateTime> ahora = null)
        {
            _servicio = servicio;
            _navegacion = navegacion;
            _configuracion = configuracion;
            _avisos = avisos;
            _ahora = ahora ?? (() => DateTime.Now);
            // Null en los tests (sin Application): el aviso de SignalR se atiende en el hilo que llega.
            _dispatcher = System.Windows.Application.Current?.Dispatcher;
            AbrirCommand = new RelayCommand<FilaAvisoAutorizacion>(Abrir, f => f != null && _navegacion != null);
        }

        public ObservableCollection<FilaAvisoAutorizacion> Solicitudes { get; } = new ObservableCollection<FilaAvisoAutorizacion>();

        public bool HayPendientes => Solicitudes.Count > 0;
        public bool HayVarias => Solicitudes.Count > 1;
        /// <summary>Con una sola, la que se abre con el botón del titular.</summary>
        public FilaAvisoAutorizacion Unica => Solicitudes.Count == 1 ? Solicitudes[0] : null;

        private string _titular;
        /// <summary>«Tiene 1 pedido pendiente de que se lo autoricen: cliente 32690, 256,28 €, desde el viernes 27/11.» (null sin ninguna).</summary>
        public string Titular { get => _titular; private set => SetProperty(ref _titular, value); }

        private bool _desplegado;
        /// <summary>Con varias, la lista corta debajo del titular.</summary>
        public bool Desplegado { get => _desplegado; set => SetProperty(ref _desplegado, value); }

        public IRelayCommand<FilaAvisoAutorizacion> AbrirCommand { get; }

        /// <summary>La vista aparece: se lee y se escucha el aviso de SignalR. Se puede llamar varias veces.</summary>
        public Task Activar()
        {
            if (!_escuchando && _avisos != null)
            {
                _avisos.HayNotificacionesNuevas += OnHayNotificacionesNuevas;
                _escuchando = true;
            }
            return CargarAsync();
        }

        /// <summary>La vista desaparece: se deja de escuchar (null-safe, varias veces).</summary>
        public void Desactivar()
        {
            if (_escuchando && _avisos != null)
            {
                _avisos.HayNotificacionesNuevas -= OnHayNotificacionesNuevas;
            }
            _escuchando = false;
        }

        private void OnHayNotificacionesNuevas(object sender, EventArgs e)
        {
            if (_dispatcher != null && !_dispatcher.CheckAccess())
            {
                _ = _dispatcher.BeginInvoke(new Action(() => _ = CargarAsync()));
                return;
            }
            _ = CargarAsync();
        }

        /// <summary>Lee las pendientes. Si ya se está leyendo, se da otra vuelta al terminar (nunca dos a la vez). Nunca lanza.</summary>
        public async Task CargarAsync()
        {
            if (_servicio == null)
            {
                return;
            }
            if (_cargando)
            {
                _otraVuelta = true;
                return;
            }
            _cargando = true;
            try
            {
                do
                {
                    _otraVuelta = false;
                    List<AutorizacionPendientePedido> leidas;
                    try
                    {
                        leidas = await _servicio.LeerPendientes().ConfigureAwait(true);
                    }
                    catch (Exception)
                    {
                        // Sin API (o sin la tabla, 503): la lista de pedidos sigue como siempre, sin aviso
                        leidas = new List<AutorizacionPendientePedido>();
                    }
                    Poner(leidas);
                } while (_otraVuelta);
            }
            finally
            {
                _cargando = false;
            }
        }

        private void Poner(IEnumerable<AutorizacionPendientePedido> leidas)
        {
            DateTime hoy = _ahora();
            Solicitudes.Clear();
            foreach (AutorizacionPendientePedido solicitud in (leidas ?? Enumerable.Empty<AutorizacionPendientePedido>())
                .Where(s => s != null && s.EstaPendiente)
                .OrderBy(s => s.FechaSolicitud ?? DateTime.MaxValue))
            {
                Solicitudes.Add(new FilaAvisoAutorizacion(solicitud, EsParaAutorizar(solicitud), hoy));
            }
            if (Solicitudes.Count <= 1)
            {
                Desplegado = false;
            }
            Titular = TextoTitular(Solicitudes);
            OnPropertyChanged(nameof(HayPendientes));
            OnPropertyChanged(nameof(HayVarias));
            OnPropertyChanged(nameof(Unica));
        }

        /// <summary>
        /// Con NestoAPI#909, PuedeAutorizar manda. Con una API anterior (los dos a false): la API solo devuelve las suyas y las que puede
        /// autorizar, así que si no es suya es para autorizar.
        /// </summary>
        internal bool EsParaAutorizar(AutorizacionPendientePedido solicitud)
        {
            if (solicitud.PuedeAutorizar)
            {
                return true;
            }
            if (solicitud.PuedeAnular)
            {
                return false;
            }
            return !EsDelUsuario(solicitud.Solicitante);
        }

        private bool EsDelUsuario(string solicitante)
        {
            string suyo = SinDominio(solicitante);
            if (string.IsNullOrEmpty(suyo) || _configuracion == null)
            {
                return false;
            }
            return string.Equals(suyo, SinDominio(_configuracion.usuario), StringComparison.OrdinalIgnoreCase)
                || string.Equals(suyo, SinDominio(_configuracion.UsuarioSinDominio), StringComparison.OrdinalIgnoreCase);
        }

        private static string SinDominio(string usuario)
        {
            string limpio = usuario?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return null;
            }
            int barra = limpio.LastIndexOf('\\');
            return barra >= 0 ? limpio.Substring(barra + 1) : limpio;
        }

        /// <summary>PURA. El titular del aviso (null sin ninguna).</summary>
        public static string TextoTitular(IReadOnlyCollection<FilaAvisoAutorizacion> filas)
        {
            int total = filas?.Count ?? 0;
            if (total == 0)
            {
                return null;
            }
            if (total == 1)
            {
                FilaAvisoAutorizacion f = filas.First();
                string que = f.ParaAutorizar ? "pendiente de que usted lo autorice" : "pendiente de que se lo autoricen";
                string detalle = f.TextoCorto;
                if (f.ParaAutorizar && !string.IsNullOrEmpty(f.Solicitante))
                {
                    detalle = string.IsNullOrEmpty(detalle) ? "lo pidió " + f.Solicitante : detalle + ", lo pidió " + f.Solicitante;
                }
                return string.IsNullOrEmpty(detalle) ? $"Tiene 1 pedido {que}." : $"Tiene 1 pedido {que}: {detalle}.";
            }
            int paraAutorizar = filas.Count(f => f.ParaAutorizar);
            int suyas = total - paraAutorizar;
            if (suyas == 0)
            {
                return $"Tiene {total} pedidos pendientes de que usted los autorice.";
            }
            if (paraAutorizar == 0)
            {
                return $"Tiene {total} pedidos pendientes de que se los autoricen.";
            }
            return $"Tiene {total} pedidos pendientes de autorización: {paraAutorizar} de que usted {(paraAutorizar == 1 ? "lo autorice" : "los autorice")} " +
                $"y {suyas} de que se {(suyas == 1 ? "lo autoricen" : "los autoricen")}.";
        }

        /// <summary>Abre ESA solicitud en «Autorizaciones de pedidos» (la misma navegación que la campana). Síncrono: no hay doble ejecución.</summary>
        private void Abrir(FilaAvisoAutorizacion fila)
        {
            if (fila == null || _navegacion == null)
            {
                return;
            }
            var parametros = new ParametrosNavegacion
            {
                { NotificacionBuzon.PARAMETRO_AUTORIZACION_PEDIDO_ID, fila.Id }
            };
            _navegacion.RequestNavigate(REGION_PRINCIPAL, NotificacionBuzon.VISTA_AUTORIZACIONES_PEDIDO, parametros);
        }
    }
}

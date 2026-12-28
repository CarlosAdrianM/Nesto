using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>Novedades 1258: una fila de la lista con los textos ya preparados.</summary>
    public class FilaAutorizacionPedido
    {
        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        public FilaAutorizacionPedido(AutorizacionPedidoModel solicitud)
        {
            Solicitud = solicitud ?? throw new ArgumentNullException(nameof(solicitud));
        }

        public AutorizacionPedidoModel Solicitud { get; }
        public int Id => Solicitud.Id;
        public string Estado => Solicitud.Estado?.Trim();
        public bool EstaPendiente => Solicitud.EstaPendiente;
        public string Empresa => string.IsNullOrWhiteSpace(Solicitud.Empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : Solicitud.Empresa.Trim();
        /// <summary>«15191/0 · Peluquería Prueba».</summary>
        public string Cliente
        {
            get
            {
                string numero = Solicitud.Cliente?.Trim();
                string contacto = Solicitud.Contacto?.Trim();
                if (!string.IsNullOrEmpty(contacto))
                {
                    numero += "/" + contacto;
                }
                string nombre = Solicitud.NombreCliente?.Trim();
                return string.IsNullOrEmpty(nombre) ? numero : $"{numero} · {nombre}";
            }
        }
        /// <summary>El nombre de quien la pidió o, si no viene, su usuario.</summary>
        public string Vendedor => string.IsNullOrWhiteSpace(Solicitud.NombreSolicitante) ? Solicitud.Solicitante?.Trim() : Solicitud.NombreSolicitante.Trim();
        public string TextoImporte => Solicitud.Importe.HasValue ? Solicitud.Importe.Value.ToString("C2", ES) : string.Empty;
        public string TextoFecha => Solicitud.FechaSolicitud.HasValue ? Solicitud.FechaSolicitud.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : string.Empty;
        public string TextoMotivos => string.Join(" · ", (Solicitud.Motivos ?? new List<string>()).Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()));
        public bool HayResolucion => !EstaPendiente;

        /// <summary>17/12/26: cambios en un pedido que ya existe (no un pedido nuevo).</summary>
        public bool EsModificacion => Solicitud.EsModificacion;
        /// <summary>La columna «Qué»: «Pedido nuevo» o «Cambios en el pedido 931542».</summary>
        public string TextoQue => !EsModificacion ? "Pedido nuevo"
            : string.IsNullOrWhiteSpace(Solicitud.TextoPedidoExistente) ? $"Cambios en el pedido {Solicitud.PedidoExistente.Value}" : Solicitud.TextoPedidoExistente.Trim();
        /// <summary>17/12/26: otra petición de cambios pendiente en el mismo pedido (el aviso de la API).</summary>
        public string TextoOtraPendiente => EstaPendiente && !string.IsNullOrWhiteSpace(Solicitud.TextoOtraPendienteMismoPedido)
            ? Solicitud.TextoOtraPendienteMismoPedido.Trim() : null;
        public bool HayOtraPendiente => TextoOtraPendiente != null;

        /// <summary>
        /// Incidencia 1556: pendiente que parece la misma petición que otra ya autorizada (la API lo dice con PosibleDuplicadaDe).
        /// Con una API anterior no llega y es false: todo como antes.
        /// </summary>
        public bool EsPosibleDuplicada => EstaPendiente && Solicitud.PosibleDuplicadaDe != null;
        /// <summary>El pedido que ya se creó con la autorizada (null si no es posible duplicada o no se sabe).</summary>
        public int? PedidoDuplicado => EsPosibleDuplicada && Solicitud.PosibleDuplicadaDe.PedidoCreado > 0 ? Solicitud.PosibleDuplicadaDe.PedidoCreado : (int?)null;
        /// <summary>El aviso de la API tal cual (o uno equivalente si no lo trae).</summary>
        public string TextoPosibleDuplicada
        {
            get
            {
                if (!EsPosibleDuplicada)
                {
                    return null;
                }
                if (!string.IsNullOrWhiteSpace(Solicitud.TextoPosibleDuplicada))
                {
                    return Solicitud.TextoPosibleDuplicada.Trim();
                }
                return PedidoDuplicado.HasValue
                    ? $"Parece la misma petición que otra que ya se autorizó y es el pedido {PedidoDuplicado.Value}. Si la autoriza, saldrá el pedido dos veces."
                    : "Parece la misma petición que otra que ya se autorizó. Si la autoriza, saldrá el pedido dos veces.";
            }
        }
        /// <summary>La columna de la lista: «¿Duplicada? Pedido 931878».</summary>
        public string TextoColumnaDuplicada => !EsPosibleDuplicada ? null
            : PedidoDuplicado.HasValue ? $"¿Duplicada? Pedido {PedidoDuplicado.Value}" : "¿Duplicada?";
        public bool HayPedidoDuplicado => PedidoDuplicado.HasValue;
        public string TextoAbrirPedidoDuplicado => PedidoDuplicado.HasValue ? $"Abrir el pedido {PedidoDuplicado.Value}" : null;
        /// <summary>El motivo ya escrito para «Denegar»: «Duplicada: es el pedido 931878».</summary>
        public string MotivoDenegarDuplicada => !EsPosibleDuplicada ? null
            : PedidoDuplicado.HasValue ? $"Duplicada: es el pedido {PedidoDuplicado.Value}" : "Duplicada";
        /// <summary>«Denegada por Carlos el 19/11/2026 10:15: no es cliente de la promoción.» (null si sigue pendiente).</summary>
        public string TextoResolucion
        {
            get
            {
                if (EstaPendiente)
                {
                    return null;
                }
                string texto = Estado ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(Solicitud.UsuarioResolucion))
                {
                    texto += " por " + Solicitud.UsuarioResolucion.Trim();
                }
                if (Solicitud.FechaResolucion.HasValue)
                {
                    texto += " el " + Solicitud.FechaResolucion.Value.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
                }
                if (!string.IsNullOrWhiteSpace(Solicitud.MotivoResolucion))
                {
                    texto += ": " + Solicitud.MotivoResolucion.Trim();
                }
                if (Solicitud.PedidoCreado.HasValue && Solicitud.PedidoCreado.Value > 0 && !EsModificacion)
                {
                    texto += $" (pedido {Solicitud.PedidoCreado.Value})";
                }
                return texto.TrimEnd('.') + ".";
            }
        }
    }

    /// <summary>Novedades 1258: una línea del borrador, marcada si su producto aparece en los errores de la validación.</summary>
    public class LineaAutorizacionPedido
    {
        private static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        public string Producto { get; set; }
        public string Descripcion { get; set; }
        public int Cantidad { get; set; }
        public decimal Precio { get; set; }
        public decimal Descuento { get; set; }
        public int? Oferta { get; set; }
        public bool ConError => !string.IsNullOrWhiteSpace(MotivoError);
        public string MotivoError { get; set; }
        public string TextoPrecio => Precio.ToString("C2", ES);
        public string TextoDescuento => Descuento == 0 ? string.Empty : (Descuento * 100).ToString("0.##", ES) + " %";
        public string TextoOferta => Oferta.HasValue && Oferta.Value != 0 ? Oferta.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;

        /// <summary>PURA. Las líneas del borrador con el motivo de los errores de su producto (sin distinguir espacios ni mayúsculas).</summary>
        public static List<LineaAutorizacionPedido> DesdeBorrador(PedidoVentaDTO pedido, IEnumerable<ErrorAutorizacionPedido> errores)
        {
            var motivosPorProducto = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (ErrorAutorizacionPedido error in errores ?? Enumerable.Empty<ErrorAutorizacionPedido>())
            {
                string producto = error?.Producto?.Trim();
                if (string.IsNullOrEmpty(producto) || string.IsNullOrWhiteSpace(error.Motivo))
                {
                    continue;
                }
                if (!motivosPorProducto.TryGetValue(producto, out List<string> motivos))
                {
                    motivos = new List<string>();
                    motivosPorProducto[producto] = motivos;
                }
                if (!motivos.Contains(error.Motivo.Trim()))
                {
                    motivos.Add(error.Motivo.Trim());
                }
            }
            var lineas = new List<LineaAutorizacionPedido>();
            foreach (LineaPedidoVentaDTO linea in pedido?.Lineas ?? new List<LineaPedidoVentaDTO>())
            {
                if (linea == null)
                {
                    continue;
                }
                string producto = linea.Producto?.Trim();
                lineas.Add(new LineaAutorizacionPedido
                {
                    Producto = producto,
                    Descripcion = linea.texto?.Trim(),
                    Cantidad = linea.Cantidad,
                    Precio = linea.PrecioUnitario,
                    Descuento = linea.DescuentoLinea,
                    Oferta = linea.oferta,
                    MotivoError = !string.IsNullOrEmpty(producto) && motivosPorProducto.TryGetValue(producto, out List<string> m) ? string.Join(" · ", m) : null
                });
            }
            return lineas;
        }
    }

    /// <summary>
    /// Novedades 1258: «Autorizaciones de pedidos». Quien no puede crear un pedido sin pasar la validación de ofertas y descuentos lo
    /// pide desde la plantilla; aquí se ven las solicitudes (pendientes; con «Ver también las resueltas», todas). Quien puede autorizar
    /// (el mismo criterio que el «¿Desea crearlo de todos modos?», sin el de las tiendas) ve todas y puede «Autorizar y crear el pedido» o
    /// «Denegar»; los demás ven solo las suyas y pueden anularlas. Quién ve y hace qué lo decide al final la API (403).
    /// </summary>
    public class AutorizacionesPedidoViewModel : ObservableObject, IReceptorNavegacion
    {
        public const string TITULO_AUTORIZAR = "Autorizar y crear el pedido";
        /// <summary>17/12/26: con cambios en un pedido que ya existe.</summary>
        public const string TITULO_AUTORIZAR_CAMBIOS = "Autorizar y aplicar los cambios";
        public const string TITULO_DENEGAR = "Denegar la autorización";
        public const string TITULO_ANULAR = "Anular mi solicitud";
        public const string MENSAJE_MOTIVO_VACIO = "Escriba el motivo por el que deniega la autorización.";
        public const string TITULO_POSIBLE_DUPLICADA = "¿Es la misma petición?";
        public const string TEXTO_AUTORIZAR_DE_TODOS_MODOS = "Autorizar de todos modos";
        public const string TEXTO_NO_AUTORIZAR = "No autorizar";
        public const string MENSAJE_NO_AUTORIZADA_DUPLICADA = "No se ha autorizado. Si es la misma petición, puede denegarla: «Denegar» ya trae el motivo escrito.";
        public const int LONGITUD_MAXIMA_TEXTO = 500;
        public static readonly string MENSAJE_TEXTO_LARGO = $"El texto no puede pasar de {LONGITUD_MAXIMA_TEXTO} caracteres.";

        private readonly IServicioAutorizacionesPedido _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly IAbridorPedidos _abridorPedidos;
        private readonly IConfiguracion _configuracion;
        private int? _idAElegir;
        private bool _avisarResolucionAlElegir;
        private bool _permisosLeidos;
        private bool _cargandoFiltro;

        public AutorizacionesPedidoViewModel(IServicioAutorizacionesPedido servicio, IServicioDialogos dialogos, IAbridorPedidos abridorPedidos, IConfiguracion configuracion)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            _abridorPedidos = abridorPedidos;
            _configuracion = configuracion;
            CargarCommand = new AsyncRelayCommand(CargarAsync);
            AutorizarCommand = new AsyncRelayCommand(AutorizarAsync, () => !EstaOcupado && PuedeAutorizarSeleccionada);
            DenegarCommand = new AsyncRelayCommand(DenegarAsync, () => !EstaOcupado && PuedeAutorizarSeleccionada);
            AnularCommand = new AsyncRelayCommand(AnularAsync, () => !EstaOcupado && PuedeAnularSeleccionada);
            RecordarCommand = new AsyncRelayCommand(RecordarAsync, () => !EstaOcupado && PuedeRecordarSeleccionada); // sugerencia 1763
            AbrirPedidoCreadoCommand = new RelayCommand(AbrirPedidoCreado, () => Seleccionada?.Solicitud.PedidoCreado > 0);
            AbrirPedidoDuplicadoCommand = new RelayCommand(AbrirPedidoDuplicado, () => Seleccionada?.PedidoDuplicado.HasValue == true && _abridorPedidos != null);
        }

        public string Titulo => "Autorizaciones de pedidos";
        public string Ayuda => PuedeAutorizar
            ? "Pedidos que no pasan la validación de ofertas y descuentos y cuyo autor pide autorización. Elija una para ver las líneas: " +
              "las marcadas son las que no pasan. «Autorizar y crear el pedido» lo crea tal cual; «Denegar» pide el motivo, que le llega a quien lo pidió. " +
              "Si son cambios en un pedido que ya existe, se ve también qué cambia, y «Autorizar y aplicar los cambios» los guarda si lo que hayan cambiado otros en el pedido desde que se pidieron no choca con ellos."
            : "Sus solicitudes de autorización de pedidos que no pasan la validación de ofertas y descuentos. Cuando contesten le avisaremos por la campana. " +
              "Mientras siga pendiente, puede anularla.";

        public ObservableCollection<FilaAutorizacionPedido> Solicitudes { get; } = new ObservableCollection<FilaAutorizacionPedido>();
        public ObservableCollection<LineaAutorizacionPedido> Lineas { get; } = new ObservableCollection<LineaAutorizacionPedido>();
        /// <summary>17/12/26: con cambios en un pedido que ya existe, qué cambia respecto al pedido de ahora (añadidas, quitadas y cambiadas).</summary>
        public ObservableCollection<LineaCambioPedidoModel> Cambios { get; } = new ObservableCollection<LineaCambioPedidoModel>();

        private string _resumenCambios;
        /// <summary>«Cambios en el pedido 931542: 1 línea añadida, 1 quitada y 1 cambiada.» (null si es un pedido nuevo).</summary>
        public string ResumenCambios { get => _resumenCambios; private set => SetProperty(ref _resumenCambios, value); }

        private string _textoNoAplicable;
        /// <summary>17/12/26: por qué estos cambios ya no se pueden aplicar (el pedido ha cambiado…); null si se pueden.</summary>
        public string TextoNoAplicable
        {
            get => _textoNoAplicable;
            private set
            {
                if (SetProperty(ref _textoNoAplicable, value))
                {
                    OnPropertyChanged(nameof(HayTextoNoAplicable));
                }
            }
        }
        public bool HayTextoNoAplicable => !string.IsNullOrWhiteSpace(TextoNoAplicable);

        private string _textoFusion;
        /// <summary>Sugerencia 1775: el pedido ha cambiado desde que se pidió, pero no choca: se puede autorizar. Null si no ha cambiado.</summary>
        public string TextoFusion
        {
            get => _textoFusion;
            private set
            {
                if (SetProperty(ref _textoFusion, value))
                {
                    OnPropertyChanged(nameof(HayTextoFusion));
                }
            }
        }
        public bool HayTextoFusion => !string.IsNullOrWhiteSpace(TextoFusion);
        /// <summary>El texto del botón de autorizar según lo elegido.</summary>
        public string TextoBotonAutorizar => Seleccionada?.EsModificacion == true ? TITULO_AUTORIZAR_CAMBIOS : TITULO_AUTORIZAR;

        private bool _puedeAutorizar;
        /// <summary>Dirección, Almacén o el parámetro PermitirCrearPedidoConErroresValidacion (el criterio de «de todos modos»).</summary>
        public bool PuedeAutorizar
        {
            get => _puedeAutorizar;
            private set
            {
                if (SetProperty(ref _puedeAutorizar, value))
                {
                    OnPropertyChanged(nameof(Ayuda));
                    AvisarComandos();
                }
            }
        }

        private bool _verResueltas;
        /// <summary>«Ver también las resueltas». Al cambiarlo se vuelve a leer.</summary>
        public bool VerResueltas
        {
            get => _verResueltas;
            set
            {
                if (SetProperty(ref _verResueltas, value) && !_cargandoFiltro)
                {
                    _ = CargarAsync();
                }
            }
        }

        private FilaAutorizacionPedido _seleccionada;
        public FilaAutorizacionPedido Seleccionada
        {
            get => _seleccionada;
            set
            {
                if (SetProperty(ref _seleccionada, value))
                {
                    OnPropertyChanged(nameof(HaySeleccionada));
                    OnPropertyChanged(nameof(PuedeAutorizarSeleccionada));
                    OnPropertyChanged(nameof(PuedeAnularSeleccionada));
                    OnPropertyChanged(nameof(PuedeRecordarSeleccionada));
                    OnPropertyChanged(nameof(TextoBotonAutorizar));
                    Lineas.Clear();
                    Cambios.Clear();
                    ResumenCambios = value?.EsModificacion == true ? value.TextoQue + "." : null;
                    TextoNoAplicable = null;
                    TextoFusion = null;
                    Comentario = value?.Solicitud.Comentario?.Trim();
                    AvisarComandos();
                    if (value != null)
                    {
                        _ = CargarDetalleAsync(value);
                    }
                }
            }
        }

        public bool HaySeleccionada => Seleccionada != null;
        public bool PuedeAutorizarSeleccionada => PuedeAutorizar && Seleccionada?.EstaPendiente == true;
        /// <summary>El solicitante, mientras siga pendiente (quien no autoriza solo ve las suyas).</summary>
        public bool PuedeAnularSeleccionada => Seleccionada?.EstaPendiente == true && (!PuedeAutorizar || EsDelUsuario(Seleccionada.Solicitud));
        /// <summary>Sugerencia 1763: «Recordar» es de quien la pidió y mientras siga pendiente, como «Anular mi solicitud».</summary>
        public bool PuedeRecordarSeleccionada => PuedeAnularSeleccionada;

        private string _comentario;
        /// <summary>El comentario de quien la pidió.</summary>
        public string Comentario { get => _comentario; private set => SetProperty(ref _comentario, value); }

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    AvisarComandos();
                }
            }
        }

        private string _mensaje;
        public string Mensaje { get => _mensaje; set => SetProperty(ref _mensaje, value); }

        public string Resumen
        {
            get
            {
                int pendientes = Solicitudes.Count(s => s.EstaPendiente);
                int resueltas = Solicitudes.Count - pendientes;
                string textoPendientes = pendientes == 0 ? "Ninguna pendiente" : pendientes == 1 ? "1 pendiente" : $"{pendientes} pendientes";
                return VerResueltas ? $"{textoPendientes} y {(resueltas == 1 ? "1 resuelta" : $"{resueltas} resueltas")}" : textoPendientes;
            }
        }

        public IAsyncRelayCommand CargarCommand { get; }
        public IAsyncRelayCommand AutorizarCommand { get; }
        public IAsyncRelayCommand DenegarCommand { get; }
        public IAsyncRelayCommand AnularCommand { get; }
        public IAsyncRelayCommand RecordarCommand { get; }
        public IRelayCommand AbrirPedidoCreadoCommand { get; }
        /// <summary>Incidencia 1556: «Abrir el pedido N», el que ya se creó con la autorizada de la que esta parece duplicada.</summary>
        public IRelayCommand AbrirPedidoDuplicadoCommand { get; }

        /// <summary>Cada vez que se llega (el menú o la campana) se vuelve a leer; con Datos["id"] de la campana, se deja elegida.</summary>
        public void AlLlegar(ParametrosNavegacion parametros)
        {
            _idAElegir = LeerId(parametros);
            _avisarResolucionAlElegir = _idAElegir.HasValue;
            if (!EstaOcupado)
            {
                _ = CargarAsync();
            }
        }

        internal static int? LeerId(ParametrosNavegacion parametros)
        {
            if (parametros == null || !parametros.ContainsKey(NotificacionBuzon.PARAMETRO_AUTORIZACION_PEDIDO_ID))
            {
                return null;
            }
            object valor = parametros.GetValue<object>(NotificacionBuzon.PARAMETRO_AUTORIZACION_PEDIDO_ID);
            return valor != null && int.TryParse(valor.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : (int?)null;
        }

        public async Task CargarAsync()
        {
            if (_servicio == null)
            {
                return;
            }
            Mensaje = null;
            EstaOcupado = true;
            try
            {
                if (!_permisosLeidos)
                {
                    PuedeAutorizar = await PermisosValidacionPedido.PuedeOmitirValidacion(_configuracion, Constantes.Empresas.EMPRESA_DEFECTO, () => false).ConfigureAwait(true);
                    _permisosLeidos = true;
                }
                Poner(await _servicio.Leer(!VerResueltas, !PuedeAutorizar).ConfigureAwait(true));
                if (_idAElegir.HasValue && Seleccionada == null && !VerResueltas)
                {
                    // La de la campana ya no está pendiente (contestada o anulada): se enseña con las resueltas
                    _cargandoFiltro = true;
                    VerResueltas = true;
                    _cargandoFiltro = false;
                    Poner(await _servicio.Leer(false, !PuedeAutorizar).ConfigureAwait(true));
                }
                if (_idAElegir.HasValue && Seleccionada == null)
                {
                    Mensaje = $"La solicitud {_idAElegir.Value} ya no está en la lista.";
                }
                else if (_avisarResolucionAlElegir && Seleccionada != null && !Seleccionada.EstaPendiente && _dialogos != null
                    && string.Equals(Seleccionada.Estado, AutorizacionPedidoModel.ESTADO_DENEGADA, StringComparison.OrdinalIgnoreCase))
                {
                    _dialogos.ShowNotification("Autorización denegada", $"Su solicitud de autorización del pedido de {Seleccionada.Cliente}: {Seleccionada.TextoResolucion}");
                }
            }
            catch (ApiRepartoException ex)
            {
                Mensaje = ex.Message;
            }
            catch (Exception ex)
            {
                Mensaje = "No se ha podido hablar con el servidor: " + ex.Message;
            }
            finally
            {
                _idAElegir = null;
                _avisarResolucionAlElegir = false;
                EstaOcupado = false;
            }
        }

        private void Poner(IEnumerable<AutorizacionPedidoModel> leidas)
        {
            int? anterior = _idAElegir ?? Seleccionada?.Id;
            Seleccionada = null;
            Solicitudes.Clear();
            foreach (AutorizacionPedidoModel solicitud in (leidas ?? Enumerable.Empty<AutorizacionPedidoModel>()).Where(s => s != null))
            {
                if (!VerResueltas && !solicitud.EstaPendiente)
                {
                    continue;
                }
                Solicitudes.Add(new FilaAutorizacionPedido(solicitud));
            }
            if (anterior.HasValue)
            {
                Seleccionada = Solicitudes.FirstOrDefault(s => s.Id == anterior.Value);
            }
            OnPropertyChanged(nameof(Resumen));
        }

        /// <summary>El borrador (GET {id}) con las líneas marcadas. Si falla, se dice y la fila sigue elegida.</summary>
        internal async Task CargarDetalleAsync(FilaAutorizacionPedido fila)
        {
            try
            {
                AutorizacionPedidoModel detalle = await _servicio.LeerUna(fila.Id).ConfigureAwait(true);
                if (!ReferenceEquals(Seleccionada, fila) || detalle == null)
                {
                    return;
                }
                Lineas.Clear();
                foreach (LineaAutorizacionPedido linea in LineaAutorizacionPedido.DesdeBorrador(detalle.Pedido, detalle.Errores ?? fila.Solicitud.Errores))
                {
                    Lineas.Add(linea);
                }
                PonerCambios(fila, detalle);
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(Seleccionada, fila))
                {
                    Mensaje = ex is ApiRepartoException ? ex.Message : "No se han podido leer las líneas: " + ex.Message;
                }
            }
        }

        /// <summary>17/12/26: qué cambia (de la API, en el detalle de una pendiente de cambios) y si aún se puede aplicar.</summary>
        internal void PonerCambios(FilaAutorizacionPedido fila, AutorizacionPedidoModel detalle)
        {
            Cambios.Clear();
            if (fila == null || !fila.EsModificacion)
            {
                ResumenCambios = null;
                TextoNoAplicable = null;
                TextoFusion = null;
                return;
            }
            CambiosPedidoModel cambios = detalle?.Cambios;
            foreach (LineaCambioPedidoModel linea in (cambios?.Anadidas ?? new List<LineaCambioPedidoModel>())
                .Concat(cambios?.Quitadas ?? new List<LineaCambioPedidoModel>())
                .Concat(cambios?.Cambiadas ?? new List<LineaCambioPedidoModel>())
                .Where(l => l != null))
            {
                Cambios.Add(linea);
            }
            ResumenCambios = string.IsNullOrWhiteSpace(cambios?.Resumen) ? fila.TextoQue + "." : $"{fila.TextoQue}: {cambios.Resumen.Trim()}";
            TextoNoAplicable = string.IsNullOrWhiteSpace(detalle?.TextoNoAplicable) ? null : detalle.TextoNoAplicable.Trim();
            TextoFusion = string.IsNullOrWhiteSpace(detalle?.TextoFusion) ? null : detalle.TextoFusion.Trim();
        }

        private async Task AutorizarAsync()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila == null || _dialogos == null)
            {
                return;
            }
            if (fila.EsModificacion)
            {
                await AutorizarCambiosAsync(fila).ConfigureAwait(true);
                return;
            }
            // Incidencia 1556: si la lista ya dice que parece la misma petición que otra autorizada, se pregunta antes de nada
            bool confirmadaDuplicada = false;
            if (fila.EsPosibleDuplicada)
            {
                if (!ConfirmarPosibleDuplicada(fila.TextoPosibleDuplicada))
                {
                    Mensaje = MENSAJE_NO_AUTORIZADA_DUPLICADA;
                    return;
                }
                confirmadaDuplicada = true;
            }
            string comentario = PedirTexto(TITULO_AUTORIZAR,
                $"Se creará el pedido de {fila.Cliente} tal cual lo mandó {fila.Vendedor}. Si quiere, escriba un comentario (puede dejarlo en blanco).", false);
            if (comentario == null)
            {
                return;
            }
            EstaOcupado = true;
            ResultadoAutorizarPedido resultado = null;
            string mensajeTrasCargar = null;
            try
            {
                try
                {
                    resultado = confirmadaDuplicada
                        ? await _servicio.Autorizar(fila.Id, comentario, true).ConfigureAwait(true)
                        : await _servicio.Autorizar(fila.Id, comentario).ConfigureAwait(true);
                }
                catch (Exception ex) when (!confirmadaDuplicada && ServicioAutorizacionesPedido.EsPosibleDuplicada(ex))
                {
                    // La lista no lo decía (se pidió otra entretanto): lo dice la API con el 409; se pregunta con su texto
                    if (!ConfirmarPosibleDuplicada(ex.Message))
                    {
                        mensajeTrasCargar = MENSAJE_NO_AUTORIZADA_DUPLICADA;
                    }
                    else
                    {
                        resultado = await _servicio.Autorizar(fila.Id, comentario, true).ConfigureAwait(true);
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(TextoError(ex, "No se ha podido autorizar"));
            }
            finally
            {
                EstaOcupado = false;
            }
            if (resultado == null)
            {
                await CargarAsync().ConfigureAwait(true);
                if (mensajeTrasCargar != null)
                {
                    Mensaje = mensajeTrasCargar; // tras leer otra vez: la lista ya trae el aviso de la posible duplicada
                }
                return;
            }
            await CargarAsync().ConfigureAwait(true);
            if (resultado.Pedido.HasValue && resultado.Pedido.Value > 0)
            {
                if (_dialogos.ShowConfirmationAnswer(TITULO_AUTORIZAR, $"Autorizada: se ha creado el pedido {resultado.Pedido.Value}. ¿Desea abrirlo?"))
                {
                    _abridorPedidos?.Abrir(fila.Empresa, resultado.Pedido.Value);
                }
            }
            else
            {
                _dialogos.ShowNotification(TITULO_AUTORIZAR, "Autorizada: se ha creado el pedido.");
            }
        }

        /// <summary>
        /// 17/12/26: cambios en un pedido que ya existe. La API los aplica con el PUT de siempre si el pedido no ha cambiado desde
        /// que se pidieron o si lo que han cambiado otros no choca (sugerencia 1775: se dice qué era); si choca, lo dice (409) y la
        /// solicitud sigue pendiente (se puede denegar).
        /// </summary>
        private async Task AutorizarCambiosAsync(FilaAutorizacionPedido fila)
        {
            int numero = fila.Solicitud.PedidoExistente.Value;
            string comentario = PedirTexto(TITULO_AUTORIZAR_CAMBIOS,
                $"Se aplicarán al pedido {numero} de {fila.Cliente} los cambios que pidió {fila.Vendedor}, tal cual los ve abajo. Si otros han " +
                "cambiado el pedido desde entonces y choca con esto, no se aplicará nada. Si quiere, escriba un comentario (puede dejarlo en blanco).", false);
            if (comentario == null)
            {
                return;
            }
            EstaOcupado = true;
            ResultadoAutorizarPedido resultado = null;
            try
            {
                resultado = await _servicio.Autorizar(fila.Id, comentario, false, true).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(TextoError(ex, "No se han podido aplicar los cambios"));
            }
            finally
            {
                EstaOcupado = false;
            }
            await CargarAsync().ConfigureAwait(true);
            if (resultado == null)
            {
                return;
            }
            int pedido = resultado.Pedido.HasValue && resultado.Pedido.Value > 0 ? resultado.Pedido.Value : numero;
            string hecho = resultado.Fusionada ? TextoFusionada(resultado.CambiosDeOtros) : $"Autorizada: los cambios ya están en el pedido {pedido}.";
            if (_dialogos.ShowConfirmationAnswer(TITULO_AUTORIZAR_CAMBIOS, hecho + " ¿Desea abrirlo?"))
            {
                _abridorPedidos?.Abrir(fila.Empresa, pedido);
            }
        }

        /// <summary>Sugerencia 1775: lo que se dice al autorizar unos cambios en un pedido que otros habían cambiado mientras tanto.</summary>
        internal static string TextoFusionada(IReadOnlyCollection<string> cambiosDeOtros)
            => "Autorizado. El pedido había cambiado desde que se pidió" +
               (cambiosDeOtros == null || cambiosDeOtros.Count == 0 ? "" : $" ({string.Join("; ", cambiosDeOtros)})") +
               "; se han aplicado los cambios solicitados sobre el pedido actual.";

        private async Task DenegarAsync()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila == null || _dialogos == null)
            {
                return;
            }
            // Incidencia 1556: con una posible duplicada, el motivo ya viene escrito («Duplicada: es el pedido N»)
            string motivo = PedirTexto(TITULO_DENEGAR, $"¿Por qué deniega la autorización del pedido de {fila.Cliente}? Le llegará a {fila.Vendedor}.", true,
                fila.MotivoDenegarDuplicada);
            if (motivo == null)
            {
                return;
            }
            await Ejecutar(() => _servicio.Denegar(fila.Id, motivo), "Autorización denegada.", "No se ha podido denegar").ConfigureAwait(true);
        }

        private async Task AnularAsync()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila == null || _dialogos == null)
            {
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO_ANULAR, $"¿Desea anular su solicitud de autorización del pedido de {fila.Cliente}?", true))
            {
                return;
            }
            await Ejecutar(() => _servicio.Anular(fila.Id), "Solicitud anulada.", "No se ha podido anular").ConfigureAwait(true);
        }

        public const string MENSAJE_RECORDADA = "Se lo hemos recordado a quien puede autorizarla.";

        /// <summary>
        /// Sugerencia 1763 (María José, Carlos 22/12/26): quien pidió la autorización se la recuerda a quien puede autorizarla. Sin
        /// preguntar: no cambia nada de la solicitud. El límite (una hora entre avisos, tres como mucho) lo pone la API y su texto se
        /// enseña tal cual, tanto si va bien («Se lo hemos recordado a Manuel…») como si todavía no toca.
        /// </summary>
        private async Task RecordarAsync()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila == null || _dialogos == null)
            {
                return;
            }
            EstaOcupado = true;
            try
            {
                RecordatorioAutorizacionModel hecho = await _servicio.Recordar(fila.Id).ConfigureAwait(true);
                Mensaje = string.IsNullOrWhiteSpace(hecho?.Mensaje) ? MENSAJE_RECORDADA : hecho.Mensaje.Trim();
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(TextoError(ex, "No se ha podido recordar"));
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private async Task Ejecutar(Func<Task<AutorizacionPedidoModel>> accion, string hecho, string queFallo)
        {
            EstaOcupado = true;
            bool bien = false;
            try
            {
                await accion().ConfigureAwait(true);
                bien = true;
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(TextoError(ex, queFallo));
            }
            finally
            {
                EstaOcupado = false;
            }
            await CargarAsync().ConfigureAwait(true);
            if (bien)
            {
                Mensaje = hecho;
            }
        }

        /// <summary>Pide un texto (null si cancela). Obligatorio: vacío no vale. Más de 500, tampoco.</summary>
        private string PedirTexto(string titulo, string pregunta, bool obligatorio, string textoInicial = null)
        {
            while (true)
            {
                string texto = textoInicial == null ? _dialogos.GetText(titulo, pregunta) : _dialogos.GetText(titulo, pregunta, textoInicial);
                if (texto == null)
                {
                    return null;
                }
                texto = texto.Trim();
                if (obligatorio && texto.Length == 0)
                {
                    _dialogos.ShowError(MENSAJE_MOTIVO_VACIO);
                    continue;
                }
                if (texto.Length > LONGITUD_MAXIMA_TEXTO)
                {
                    _dialogos.ShowError(MENSAJE_TEXTO_LARGO);
                    continue;
                }
                return texto;
            }
        }

        /// <summary>
        /// Incidencia 1556: «¿Es la misma petición?» con el texto de la API y dos botones; por defecto «No autorizar». True solo con
        /// «Autorizar de todos modos».
        /// </summary>
        private bool ConfirmarPosibleDuplicada(string texto)
            => ConfirmacionConBotones.Preguntar(_dialogos, TITULO_POSIBLE_DUPLICADA, texto, TEXTO_AUTORIZAR_DE_TODOS_MODOS, TEXTO_NO_AUTORIZAR, porDefectoNo: true);

        private void AbrirPedidoDuplicado()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila?.PedidoDuplicado.HasValue == true)
            {
                _abridorPedidos?.Abrir(fila.Empresa, fila.PedidoDuplicado.Value);
            }
        }

        private static string TextoError(Exception ex, string queFallo) => ex is ApiRepartoException ? ex.Message : $"{queFallo}: {ex.Message}";

        private void AbrirPedidoCreado()
        {
            FilaAutorizacionPedido fila = Seleccionada;
            if (fila?.Solicitud.PedidoCreado > 0)
            {
                _abridorPedidos?.Abrir(fila.Empresa, fila.Solicitud.PedidoCreado.Value);
            }
        }

        /// <summary>Si la solicitud es del usuario de Nesto (con o sin dominio, sin distinguir mayúsculas).</summary>
        internal bool EsDelUsuario(AutorizacionPedidoModel solicitud)
        {
            string suyo = SinDominio(solicitud?.Solicitante);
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

        private void AvisarComandos()
        {
            OnPropertyChanged(nameof(PuedeAutorizarSeleccionada));
            OnPropertyChanged(nameof(PuedeAnularSeleccionada));
            OnPropertyChanged(nameof(PuedeRecordarSeleccionada));
            AutorizarCommand?.NotifyCanExecuteChanged();
            DenegarCommand?.NotifyCanExecuteChanged();
            AnularCommand?.NotifyCanExecuteChanged();
            RecordarCommand?.NotifyCanExecuteChanged();
            AbrirPedidoCreadoCommand?.NotifyCanExecuteChanged();
            AbrirPedidoDuplicadoCommand?.NotifyCanExecuteChanged();
        }
    }
}

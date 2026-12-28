using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>Novedades 1258: una línea del borrador que no pasa la validación, con su motivo.</summary>
    public class ErrorAutorizacionPedido
    {
        public string Producto { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>
    /// Novedades 1258: una solicitud de autorización de un pedido que no pasa la validación de ofertas y descuentos (lo que devuelven
    /// POST, GET y GET {id} de api/PedidosVenta/Autorizaciones). <see cref="Pedido"/> solo viene en el GET de una.
    /// </summary>
    public class AutorizacionPedidoModel
    {
        public const string ESTADO_PENDIENTE = "Pendiente";
        public const string ESTADO_AUTORIZADA = NotificacionBuzon.ESTADO_AUTORIZACION_PEDIDO_AUTORIZADA;
        public const string ESTADO_DENEGADA = NotificacionBuzon.ESTADO_AUTORIZACION_PEDIDO_DENEGADA;
        public const string ESTADO_ANULADA = "Anulada";

        public int Id { get; set; }
        public string Estado { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string NombreCliente { get; set; }
        public string Solicitante { get; set; }
        public string NombreSolicitante { get; set; }
        public DateTime? FechaSolicitud { get; set; }
        public decimal? Importe { get; set; }
        public int? NumeroLineas { get; set; }
        public List<string> Motivos { get; set; } = new List<string>();
        public List<ErrorAutorizacionPedido> Errores { get; set; } = new List<ErrorAutorizacionPedido>();
        public string Comentario { get; set; }
        public string UsuarioResolucion { get; set; }
        public DateTime? FechaResolucion { get; set; }
        public string MotivoResolucion { get; set; }
        public int? PedidoCreado { get; set; }
        /// <summary>Solo en la respuesta del POST: a quién se ha pedido.</summary>
        public List<string> Destinatarios { get; set; } = new List<string>();
        /// <summary>Solo en el GET de una: el borrador tal cual se mandó.</summary>
        public PedidoVentaDTO Pedido { get; set; }
        /// <summary>
        /// Incidencia 1556 (02/12/26): en una Pendiente, la ya autorizada de la que parece la misma petición (mismo cliente y
        /// mismas líneas, poco antes). Null si no lo parece o con una API anterior.
        /// </summary>
        public PosibleDuplicadaModel PosibleDuplicadaDe { get; set; }
        /// <summary>Incidencia 1556: el aviso tal cual lo da la API («Parece la misma petición que la de las 12:51…»).</summary>
        public string TextoPosibleDuplicada { get; set; }

        /// <summary>
        /// 17/12/26: cambios en un pedido que YA existe (su número); null = un pedido nuevo (todo lo de antes). Con una API anterior no
        /// llega: null.
        /// </summary>
        public int? PedidoExistente { get; set; }
        /// <summary>17/12/26: «Cambios en el pedido 931542» tal cual lo da la API.</summary>
        public string TextoPedidoExistente { get; set; }
        /// <summary>17/12/26: en la lista, otra petición de cambios pendiente en el mismo pedido (de otra persona).</summary>
        public string TextoOtraPendienteMismoPedido { get; set; }
        /// <summary>17/12/26: solo en el GET de una pendiente de cambios: qué cambia respecto al pedido de ahora.</summary>
        public CambiosPedidoModel Cambios { get; set; }
        /// <summary>17/12/26: solo en el GET de una pendiente de cambios que ya no se puede aplicar (el pedido ha cambiado, está en preparación…).</summary>
        public string TextoNoAplicable { get; set; }
        /// <summary>Sugerencia 1775: el pedido ha cambiado desde que se pidió, pero se puede autorizar igualmente: qué han cambiado otros. Null si no.</summary>
        public string TextoFusion { get; set; }

        public bool EstaPendiente => string.Equals(Estado?.Trim(), ESTADO_PENDIENTE, StringComparison.OrdinalIgnoreCase);
        public bool EsModificacion => PedidoExistente.HasValue && PedidoExistente.Value > 0;
    }

    /// <summary>17/12/26: qué cambia en el pedido (CambiosPedidoDTO de la API).</summary>
    public class CambiosPedidoModel
    {
        public List<LineaCambioPedidoModel> Anadidas { get; set; } = new List<LineaCambioPedidoModel>();
        public List<LineaCambioPedidoModel> Quitadas { get; set; } = new List<LineaCambioPedidoModel>();
        public List<LineaCambioPedidoModel> Cambiadas { get; set; } = new List<LineaCambioPedidoModel>();
        /// <summary>«1 línea añadida, 1 quitada y 1 cambiada.»</summary>
        public string Resumen { get; set; }
    }

    /// <summary>17/12/26: una línea añadida, quitada o cambiada (LineaCambioPedidoDTO de la API).</summary>
    public class LineaCambioPedidoModel
    {
        /// <summary>«Añadida», «Quitada» o «Cambiada».</summary>
        public string Tipo { get; set; }
        public int? NumeroOrden { get; set; }
        public string Producto { get; set; }
        public string Descripcion { get; set; }
        public int? CantidadAntes { get; set; }
        public int? CantidadDespues { get; set; }
        public decimal? PrecioAntes { get; set; }
        public decimal? PrecioDespues { get; set; }
        public decimal? DescuentoAntes { get; set; }
        public decimal? DescuentoDespues { get; set; }
        /// <summary>«Cantidad 1 → 3 · Descuento 10 % → 30 %».</summary>
        public string Texto { get; set; }
    }

    /// <summary>Incidencia 1556: la solicitud ya autorizada de la que otra parece la misma petición (PosibleDuplicadaDTO).</summary>
    public class PosibleDuplicadaModel
    {
        public int Id { get; set; }
        public DateTime FechaSolicitud { get; set; }
        /// <summary>El pedido que se creó al autorizarla.</summary>
        public int PedidoCreado { get; set; }
        public decimal Importe { get; set; }
    }

    /// <summary>Novedades 1258: la respuesta de POST …/{id}/Autorizar: el número del pedido creado.</summary>
    public class ResultadoAutorizarPedido
    {
        public int Id { get; set; }
        public string Estado { get; set; }
        public int? Pedido { get; set; }
        /// <summary>17/12/26: true si eran cambios en un pedido que ya existía (Pedido = ese número); null con una API anterior.</summary>
        public bool? EraModificacion { get; set; }
        /// <summary>Sugerencia 1775: el pedido había cambiado desde que se pidió y los cambios se han aplicado sobre el actual.</summary>
        public bool Fusionada { get; set; }
        /// <summary>Sugerencia 1775: con <see cref="Fusionada"/>, lo que habían cambiado otros.</summary>
        public List<string> CambiosDeOtros { get; set; }
    }

    /// <summary>
    /// Novedades 1258: pedir, ver, autorizar, denegar y anular autorizaciones de pedidos que no pasan la validación de ofertas y
    /// descuentos (api/PedidosVenta/Autorizaciones). Los errores llegan como <see cref="ApiRepartoException"/> con el «Message» de la
    /// API (o «Esto estará disponible cuando se actualice el servidor.» si el servidor aún no lo tiene).
    /// </summary>
    /// <summary>Sugerencia 1763: la respuesta de «Recordar» (el Mensaje se enseña tal cual).</summary>
    public class RecordatorioAutorizacionModel
    {
        public int Id { get; set; }
        public List<string> Avisados { get; set; } = new List<string>();
        public int Quedan { get; set; }
        public string Mensaje { get; set; }
    }

    public interface IServicioAutorizacionesPedido
    {
        /// <summary>POST: 201 con la solicitud; 400 si en realidad pasa la validación; 409 YA_SOLICITADA si ya la había pedido.</summary>
        Task<AutorizacionPedidoModel> Pedir(PedidoVentaDTO pedido, string comentario);
        /// <summary>
        /// 17/12/26: como <see cref="Pedir(PedidoVentaDTO, string)"/>; con <paramref name="ampliarPedido"/>, <paramref name="pedido"/> son las
        /// líneas que se añaden a ese pedido desde la plantilla. Un pedido con número son cambios en ese pedido.
        /// </summary>
        Task<AutorizacionPedidoModel> Pedir(PedidoVentaDTO pedido, string comentario, int? ampliarPedido);
        Task<List<AutorizacionPedidoModel>> Leer(bool pendientes, bool mias);
        /// <summary>GET {id}: la solicitud con el borrador (<see cref="AutorizacionPedidoModel.Pedido"/>).</summary>
        Task<AutorizacionPedidoModel> LeerUna(int id);
        Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario);
        /// <summary>
        /// Incidencia 1556: como <see cref="Autorizar(int, string)"/>; con <paramref name="confirmarDuplicada"/> autoriza aunque parezca
        /// la misma petición que otra ya autorizada (sin él, la API contesta 409 AUTORIZACION_POSIBLE_DUPLICADA).
        /// </summary>
        Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario, bool confirmarDuplicada);
        /// <summary>
        /// 17/12/26: con <paramref name="confirmarModificacion"/> autoriza unos cambios en un pedido que ya existe (sin él, la API contesta
        /// 409 AUTORIZACION_ES_MODIFICACION). Si el pedido ha cambiado desde que se pidió, 409 AUTORIZACION_PEDIDO_CAMBIADO.
        /// </summary>
        Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario, bool confirmarDuplicada, bool confirmarModificacion);
        Task<AutorizacionPedidoModel> Denegar(int id, string motivo);
        Task<AutorizacionPedidoModel> Anular(int id);
        /// <summary>
        /// Sugerencia 1763: quien la pidió se la recuerda a quien puede autorizarla (POST …/{id}/Recordar). La API pone el límite (una
        /// hora entre avisos, tres como mucho) y lo explica en el error.
        /// </summary>
        Task<RecordatorioAutorizacionModel> Recordar(int id);
    }

    public class ServicioAutorizacionesPedido : IServicioAutorizacionesPedido
    {
        public const string RUTA = "PedidosVenta/Autorizaciones";
        public const string CODIGO_YA_SOLICITADA = "YA_SOLICITADA";
        /// <summary>Incidencia 1556: 409 de Autorizar cuando parece la misma petición que otra ya autorizada.</summary>
        public const string CODIGO_POSIBLE_DUPLICADA = "AUTORIZACION_POSIBLE_DUPLICADA";
        public const string MENSAJE_SIN_PERMISO = "No tiene permiso para ver o contestar esta autorización.";
        /// <summary>17/12/26: 409 al pedir o autorizar cambios en un pedido que ha cambiado (o está en preparación, servido o borrado).</summary>
        public const string CODIGO_PEDIDO_CAMBIADO = "AUTORIZACION_PEDIDO_CAMBIADO";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioAutorizacionesPedido(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        /// <summary>PURA. El cuerpo del POST: el mismo PedidoVentaDTO que iba al POST de PedidosVenta y el comentario (null si no hay).</summary>
        public static string CuerpoPedir(PedidoVentaDTO pedido, string comentario)
            => CuerpoPedir(pedido, comentario, null);

        /// <summary>PURA. 17/12/26: con una ampliación, también AmpliarPedido (sin ella, el cuerpo de siempre).</summary>
        public static string CuerpoPedir(PedidoVentaDTO pedido, string comentario, int? ampliarPedido)
        {
            string limpio = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
            return ampliarPedido.HasValue && ampliarPedido.Value > 0
                ? JsonConvert.SerializeObject(new { Pedido = pedido, Comentario = limpio, AmpliarPedido = ampliarPedido.Value })
                : JsonConvert.SerializeObject(new { Pedido = pedido, Comentario = limpio });
        }

        public static string RutaLista(bool pendientes, bool mias)
            => $"{RUTA}?pendientes={(pendientes ? "true" : "false")}&mias={(mias ? "true" : "false")}";

        public Task<AutorizacionPedidoModel> Pedir(PedidoVentaDTO pedido, string comentario)
            => Pedir(pedido, comentario, null);

        public Task<AutorizacionPedidoModel> Pedir(PedidoVentaDTO pedido, string comentario, int? ampliarPedido)
            => Enviar<AutorizacionPedidoModel>(HttpMethod.Post, RUTA, CuerpoPedir(pedido, comentario, ampliarPedido));

        public async Task<List<AutorizacionPedidoModel>> Leer(bool pendientes, bool mias)
            => await Enviar<List<AutorizacionPedidoModel>>(HttpMethod.Get, RutaLista(pendientes, mias), null).ConfigureAwait(false)
               ?? new List<AutorizacionPedidoModel>();

        public Task<AutorizacionPedidoModel> LeerUna(int id)
            => Enviar<AutorizacionPedidoModel>(HttpMethod.Get, $"{RUTA}/{id}", null);

        public Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario)
            => Autorizar(id, comentario, false);

        public Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario, bool confirmarDuplicada)
            => Autorizar(id, comentario, confirmarDuplicada, false);

        public Task<ResultadoAutorizarPedido> Autorizar(int id, string comentario, bool confirmarDuplicada, bool confirmarModificacion)
            => Enviar<ResultadoAutorizarPedido>(HttpMethod.Post, $"{RUTA}/{id}/Autorizar", CuerpoAutorizar(comentario, confirmarDuplicada, confirmarModificacion));

        /// <summary>
        /// PURA. El cuerpo de Autorizar: { Comentario } como siempre y, solo al confirmar una posible duplicada (incidencia 1556),
        /// también ConfirmarDuplicada = true.
        /// </summary>
        public static string CuerpoAutorizar(string comentario, bool confirmarDuplicada)
            => CuerpoAutorizar(comentario, confirmarDuplicada, false);

        /// <summary>PURA. 17/12/26: y ConfirmarModificacion = true solo al autorizar cambios en un pedido que ya existe.</summary>
        public static string CuerpoAutorizar(string comentario, bool confirmarDuplicada, bool confirmarModificacion)
        {
            string limpio = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim();
            var cuerpo = new Dictionary<string, object> { ["Comentario"] = limpio };
            if (confirmarDuplicada)
            {
                cuerpo["ConfirmarDuplicada"] = true;
            }
            if (confirmarModificacion)
            {
                cuerpo["ConfirmarModificacion"] = true;
            }
            return JsonConvert.SerializeObject(cuerpo);
        }

        /// <summary>Incidencia 1556: el 409 de Autorizar que pide confirmar una posible duplicada.</summary>
        public static bool EsPosibleDuplicada(Exception ex)
            => ex is ApiRepartoException api && api.CodigoHttp == 409
               && string.Equals(api.CodigoApi, CODIGO_POSIBLE_DUPLICADA, StringComparison.OrdinalIgnoreCase);

        public Task<AutorizacionPedidoModel> Denegar(int id, string motivo)
            => Enviar<AutorizacionPedidoModel>(HttpMethod.Post, $"{RUTA}/{id}/Denegar", JsonConvert.SerializeObject(new { Motivo = motivo?.Trim() }));

        public Task<AutorizacionPedidoModel> Anular(int id)
            => Enviar<AutorizacionPedidoModel>(HttpMethod.Delete, $"{RUTA}/{id}", null);

        public static string RutaRecordar(int id) => $"{RUTA}/{id}/Recordar";

        public Task<RecordatorioAutorizacionModel> Recordar(int id)
            => Enviar<RecordatorioAutorizacionModel>(HttpMethod.Post, RutaRecordar(id), "{}");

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
                        throw ErroresApiReparto.Excepcion((int)respuesta.StatusCode, cuerpo, MENSAJE_SIN_PERMISO);
                    }
                    return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
                }
            }
        }
    }

    /// <summary>
    /// Novedades 1258: lo que ha pasado al ofrecer «Pedir autorización» en el aviso de validación.
    /// </summary>
    public enum ResultadoOfrecerAutorizacion
    {
        /// <summary>No se ha enseñado nada (sin servicio): quien llama enseña el error como siempre.</summary>
        NoOfrecida,
        /// <summary>Ha visto el aviso y ha cerrado (o ha cancelado el comentario): no se ha pedido nada.</summary>
        NoQuiso,
        Pedida,
        /// <summary>409 YA_SOLICITADA: ya la había pedido y sigue pendiente.</summary>
        YaPedida,
        /// <summary>La API no la ha aceptado (400, 503…): se ha enseñado su motivo.</summary>
        Error
    }

    /// <summary>
    /// Novedades 1258: el aviso de validación para quien NO puede guardar «de todos modos», con «Pedir autorización»: pide un comentario
    /// opcional, manda el borrador tal cual y dice a quién se ha pedido. No toca el borrador (la plantilla se queda como estaba).
    /// </summary>
    public class SolicitudAutorizacionPedido
    {
        public const string TITULO = "Pedido no válido";
        public const string TITULO_PEDIR = "Pedir autorización";
        public const string TEXTO_PEDIR = "Pedir autorización";
        public const string TEXTO_CERRAR = "Cerrar";
        public const int LONGITUD_MAXIMA_COMENTARIO = 500;
        public const string EXPLICACION = "Usted no puede crearlo sin pasar la validación. Puede pedir autorización a quien puede darla: " +
            "le llegará el pedido tal cual y, si lo autoriza, se creará.";
        public const string PREGUNTA_COMENTARIO = "Si quiere, escriba un comentario para quien autoriza (por qué lo necesita, lo hablado con el cliente…). Puede dejarlo en blanco.";
        public const string MENSAJE_YA_SOLICITADA = "Ya había pedido esta autorización; sigue pendiente.";

        /// <summary>
        /// PURA. 17/12/26: la explicación del aviso. Al crear, la de siempre; con cambios en un pedido que ya existe (o una ampliación),
        /// lo que pasará con ese pedido.
        /// </summary>
        public static string Explicacion(int? pedidoExistente)
            => pedidoExistente.HasValue && pedidoExistente.Value > 0
                ? $"Usted no puede guardar estos cambios sin pasar la validación. Puede pedir autorización a quien puede darla: le llegarán " +
                  $"los cambios tal cual y, si los autoriza, se aplicarán al pedido {pedidoExistente.Value}. Mientras tanto, el pedido sigue " +
                  "como estaba; si alguien lo modifica antes, habrá que volver a pedirla."
                : EXPLICACION;

        /// <summary>PURA. 17/12/26: el pedido que cambiaría: el de la ampliación o el número del pedido; null si es un pedido nuevo.</summary>
        public static int? PedidoQueCambia(PedidoVentaDTO pedido, int? ampliarPedido)
            => ampliarPedido.HasValue && ampliarPedido.Value > 0 ? ampliarPedido
               : pedido != null && pedido.numero > 0 ? pedido.numero : (int?)null;
        public static readonly string MENSAJE_COMENTARIO_LARGO = $"El comentario no puede pasar de {LONGITUD_MAXIMA_COMENTARIO} caracteres.";

        private readonly IServicioAutorizacionesPedido _servicio;
        private readonly IServicioDialogos _dialogos;

        public SolicitudAutorizacionPedido(IServicioAutorizacionesPedido servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
        }

        /// <summary>PURA. «Se ha pedido autorización a Ana y Luis. Le avisaremos por la campana cuando contesten.»</summary>
        public static string TextoPedida(IEnumerable<string> destinatarios)
        {
            var nombres = new List<string>();
            foreach (string d in destinatarios ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(d))
                {
                    nombres.Add(d.Trim());
                }
            }
            string aQuien;
            if (nombres.Count == 0)
            {
                aQuien = string.Empty;
            }
            else if (nombres.Count == 1)
            {
                aQuien = " a " + nombres[0];
            }
            else
            {
                aQuien = " a " + string.Join(", ", nombres.GetRange(0, nombres.Count - 1)) + " y " + nombres[nombres.Count - 1];
            }
            return $"Se ha pedido autorización{aQuien}. Le avisaremos por la campana cuando contesten.";
        }

        public Task<ResultadoOfrecerAutorizacion> OfrecerAsync(PedidoVentaDTO pedido, string mensajeValidacion)
            => OfrecerAsync(pedido, mensajeValidacion, null);

        /// <summary>
        /// 17/12/26: también al MODIFICAR (el pedido con su número) o al AMPLIAR desde la plantilla (<paramref name="ampliarPedido"/>, con
        /// las líneas que se añaden). No toca el pedido ni la pantalla.
        /// </summary>
        public async Task<ResultadoOfrecerAutorizacion> OfrecerAsync(PedidoVentaDTO pedido, string mensajeValidacion, int? ampliarPedido)
        {
            if (_servicio == null || _dialogos == null || pedido == null)
            {
                return ResultadoOfrecerAutorizacion.NoOfrecida;
            }
            int? pedidoQueCambia = PedidoQueCambia(pedido, ampliarPedido);
            string mensaje = (string.IsNullOrWhiteSpace(mensajeValidacion) ? string.Empty : mensajeValidacion.Trim() + "\r\n\r\n") + Explicacion(pedidoQueCambia);
            if (!ControlesUsuario.Dialogs.ConfirmacionConBotones.Preguntar(_dialogos, TITULO, mensaje, TEXTO_PEDIR, TEXTO_CERRAR))
            {
                return ResultadoOfrecerAutorizacion.NoQuiso;
            }
            string comentario;
            while (true)
            {
                comentario = _dialogos.GetText(TITULO_PEDIR, PREGUNTA_COMENTARIO);
                if (comentario == null)
                {
                    return ResultadoOfrecerAutorizacion.NoQuiso; // ha cancelado
                }
                if (comentario.Trim().Length <= LONGITUD_MAXIMA_COMENTARIO)
                {
                    break;
                }
                _dialogos.ShowError(MENSAJE_COMENTARIO_LARGO);
            }
            try
            {
                AutorizacionPedidoModel solicitud = ampliarPedido.HasValue && ampliarPedido.Value > 0
                    ? await _servicio.Pedir(pedido, comentario, ampliarPedido)
                    : await _servicio.Pedir(pedido, comentario);
                _dialogos.ShowNotification(TITULO_PEDIR, TextoPedida(solicitud?.Destinatarios));
                return ResultadoOfrecerAutorizacion.Pedida;
            }
            catch (ApiRepartoException ex) when (ex.CodigoHttp == 409 && string.Equals(ex.CodigoApi, ServicioAutorizacionesPedido.CODIGO_YA_SOLICITADA, StringComparison.OrdinalIgnoreCase))
            {
                _dialogos.ShowNotification(TITULO_PEDIR, MENSAJE_YA_SOLICITADA);
                return ResultadoOfrecerAutorizacion.YaPedida;
            }
            catch (ApiRepartoException ex)
            {
                _dialogos.ShowError(ex.Message);
                return ResultadoOfrecerAutorizacion.Error;
            }
            catch (Exception ex)
            {
                _dialogos.ShowError("No se ha podido pedir la autorización: " + ex.Message);
                return ResultadoOfrecerAutorizacion.Error;
            }
        }
    }
}

using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nesto.Infrastructure.Shared
{
    /// <summary>
    /// Las notificaciones del buzón que PREGUNTAN algo: en la campana hay que saber si ya se ha contestado. Cada tipo dice dónde se lee su estado en
    /// la API y cómo se entiende; un tipo que no está aquí no tiene dónde leerse (hoy, el aviso de dato mal en la ficha).
    /// </summary>
    public static class SolicitudesNotificacion
    {
        private sealed class Solicitud
        {
            /// <summary>La URL con el estado, o null si a la notificación le falta el dato con que se busca.</summary>
            public Func<NotificacionBuzon, string> Url { get; set; }
            /// <summary>Null si sigue pendiente.</summary>
            public Func<JObject, EstadoSolicitudNotificacion> Resuelta { get; set; }
            /// <summary>El tipo lo comparten la pregunta y su respuesta: solo la pregunta tiene esta Datos["accion"].</summary>
            public string Accion { get; set; }
        }

        private static readonly Dictionary<string, Solicitud> TIPOS = new Dictionary<string, Solicitud>(StringComparer.Ordinal)
        {
            [NotificacionBuzon.TIPO_AUTORIZACION_REEMBOLSO_REPARTO] = new Solicitud
            {
                Url = n => ConId("RepartoPropio/Autorizaciones/{0}", n.DatoEntero("autorizacionId")),
                Resuelta = j => SegunEstado(j, "Respondio", "FechaRespuesta")
            },
            [NotificacionBuzon.TIPO_AUTORIZACION_PEDIDO_PEDIDA] = new Solicitud
            {
                Url = n => ConId("PedidosVenta/Autorizaciones/{0}", n.DatoEntero("id")),
                Resuelta = j => SegunEstado(j, "UsuarioResolucion", "FechaResolucion")
            },
            [NotificacionBuzon.TIPO_AMPLIACION_PEDIDO] = new Solicitud
            {
                Accion = NotificacionBuzon.ACCION_AMPLIACION_PEDIDO_PREGUNTA,
                Url = n => ConId("PedidosVenta/AmpliacionesEnPreparacion/{0}", n.DatoEntero("id")),
                Resuelta = j => SegunEstado(j, "UsuarioRespuesta", "Respondida")
            },
            [NotificacionBuzon.TIPO_CONSULTA_REEMBOLSO] = new Solicitud
            {
                Accion = NotificacionBuzon.ACCION_CONSULTA_REEMBOLSO_CONSULTA,
                Url = n => n.DatoEntero("pedido") is int pedido && pedido > 0
                    ? $"PedidosVenta/{Uri.EscapeDataString(string.IsNullOrWhiteSpace(n.Dato("empresa")) ? "1" : n.Dato("empresa").Trim())}/{pedido}/ConsultaReembolso"
                    : null,
                Resuelta = j => j["Respondida"] == null || j["Respondida"].Type == JTokenType.Null
                    ? null
                    : Crear((bool?)j["ConReembolso"] == true ? "ConReembolso" : "SinReembolso", j, "UsuarioRespuesta", "Respondida")
            }
        };

        /// <summary>De dónde se lee si está contestada, o null si no se puede saber.</summary>
        public static string Url(NotificacionBuzon notificacion) => De(notificacion)?.Url(notificacion);

        /// <summary>Lo que ha contestado la API. Null si no se entiende o no hay nada: no se sabe.</summary>
        public static EstadoSolicitudNotificacion Leer(NotificacionBuzon notificacion, string json)
        {
            Solicitud solicitud = De(notificacion);
            if (solicitud == null || string.IsNullOrWhiteSpace(json))
            {
                return null;
            }
            try
            {
                return JsonConvert.DeserializeObject<JToken>(json) is JObject leida ? solicitud.Resuelta(leida) ?? new EstadoSolicitudNotificacion() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static Solicitud De(NotificacionBuzon notificacion)
            => notificacion?.Tipo != null && TIPOS.TryGetValue(notificacion.Tipo.Trim(), out Solicitud solicitud)
                && (solicitud.Accion == null || string.Equals(solicitud.Accion, notificacion.Dato("accion")?.Trim(), StringComparison.OrdinalIgnoreCase))
                ? solicitud
                : null;

        private static string ConId(string url, int? id) => id > 0 ? string.Format(CultureInfo.InvariantCulture, url, id.Value) : null;

        private static EstadoSolicitudNotificacion SegunEstado(JObject j, string quien, string cuando)
        {
            string estado = ((string)j["Estado"])?.Trim();
            return string.IsNullOrEmpty(estado) || estado == "Pendiente" ? null : Crear(estado, j, quien, cuando);
        }

        private static EstadoSolicitudNotificacion Crear(string resultado, JObject j, string quien, string cuando) => new EstadoSolicitudNotificacion
        {
            Resuelta = true,
            Resultado = resultado,
            Respondio = SinDominio((string)j[quien]),
            Fecha = (DateTime?)j[cuando]
        };

        private static string SinDominio(string usuario) => usuario?.Substring(usuario.LastIndexOf('\\') + 1).Trim();
    }
}

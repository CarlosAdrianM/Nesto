using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Net;

namespace Nesto.Modulos.PedidoCompra.Models
{
    /// <summary>
    /// Nesto#661 (épica Nesto#660, Carlos 17/12/26): un pedido de compra nuevo, en blanco. La API (GET api/PedidosCompra/{empresa}/Nuevo) da el
    /// pedido con la forma y los plazos de pago, el IVA y el primer vencimiento del proveedor; no se graba hasta «Guardar pedido» con alguna línea.
    /// </summary>
    public static class TextosPedidoCompraNuevo
    {
        public const string TITULO = "Nuevo pedido de compra";
        public const string PIDE_PROVEEDOR = "Número del proveedor:";
        public const string MENSAJE_SIN_API = "El servidor todavía no sabe preparar un pedido de compra nuevo.";
        public const string SIN_LINEAS = "Añada al menos una línea al pedido antes de guardarlo.";

        public static string Url(string empresa, string proveedor)
            => $"PedidosCompra/{Uri.EscapeDataString(empresa?.Trim() ?? string.Empty)}/Nuevo?proveedor={Uri.EscapeDataString(proveedor?.Trim() ?? string.Empty)}";

        /// <summary>Null si el pedido se puede guardar; si no, por qué (de usted).</summary>
        public static string MotivoNoGuardar(PedidoCompraDTO pedido)
            => pedido?.Lineas == null || !pedido.Lineas.Any(l => l != null) ? SIN_LINEAS : null;

        /// <summary>El mensaje de un error de la API ({ error: { code, message } } o el de Web API); 404 sin cuerpo de error = API anterior.</summary>
        public static string MensajeError(HttpStatusCode estado, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return estado == HttpStatusCode.NotFound ? MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).";
            }
            JObject objeto = null;
            try
            {
                objeto = JToken.Parse(json) as JObject;
            }
            catch (JsonException)
            {
                // No es JSON: lo lee el helper común
            }
            if (objeto == null)
            {
                return HttpErrorHelper.ParsearErrorHttp(json);
            }
            JObject error = objeto.GetValue("error", StringComparison.OrdinalIgnoreCase) as JObject;
            string mensaje = error?.GetValue("message", StringComparison.OrdinalIgnoreCase)?.ToString();
            if (!string.IsNullOrWhiteSpace(mensaje))
            {
                return mensaje;
            }
            if (estado == HttpStatusCode.NotFound)
            {
                return MENSAJE_SIN_API;
            }
            return objeto.GetValue("Message", StringComparison.OrdinalIgnoreCase)?.ToString() ?? $"El servidor ha contestado con un error ({(int)estado}).";
        }
    }

    /// <summary>Un error de la API al preparar el pedido nuevo, con el mensaje de usted que hay que enseñar.</summary>
    public class PedidoCompraNuevoException : Exception
    {
        public PedidoCompraNuevoException(string mensaje, HttpStatusCode estado) : base(mensaje)
        {
            Estado = estado;
        }

        public HttpStatusCode Estado { get; }
    }
}

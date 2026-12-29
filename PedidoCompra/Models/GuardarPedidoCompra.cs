using Nesto.Infrastructure.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;

namespace Nesto.Modulos.PedidoCompra.Models
{
    /// <summary>Nesto#662: el cuerpo de PUT api/PedidosCompra/{empresa}/{pedido}/Cambios (NestoAPI#932, PeticionGuardarPedidoCompraDTO).</summary>
    public class PeticionGuardarPedidoCompra
    {
        /// <summary>El pedido como lo enseña Nesto (el DTO del GET con lo que se ha cambiado).</summary>
        public PedidoCompraDTO Pedido { get; set; }
        /// <summary>La versión que dio el GET del pedido; si en el servidor ya no está igual, 409 PEDIDO_COMPRA_CAMBIADO.</summary>
        public string Version { get; set; }
    }

    /// <summary>Nesto#662: una línea que la API no ha tocado (LineaNoModificableDTO).</summary>
    public class LineaNoModificablePedidoCompra
    {
        public int Id { get; set; }
        public string Producto { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>Nesto#662: la respuesta del PUT …/Cambios (ResultadoGuardarPedidoCompraDTO).</summary>
    public class ResultadoGuardarPedidoCompra
    {
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        /// <summary>La versión nueva (la que daría ahora el GET).</summary>
        public string Version { get; set; }
        public bool CabeceraCambiada { get; set; }
        public int LineasNuevas { get; set; }
        public int LineasCambiadas { get; set; }
        public int LineasBorradas { get; set; }
        public List<LineaNoModificablePedidoCompra> LineasNoModificables { get; set; } = new List<LineaNoModificablePedidoCompra>();
        public string Mensaje { get; set; }
    }

    /// <summary>Nesto#662: un error del PUT …/Cambios con el mensaje y el código de la API.</summary>
    public class GuardarPedidoCompraApiException : Exception
    {
        public GuardarPedidoCompraApiException(string mensaje, HttpStatusCode? estado = null, string codigo = null) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
        }

        public HttpStatusCode? Estado { get; }
        public string Codigo { get; }
        /// <summary>409 PEDIDO_COMPRA_CAMBIADO: otra persona lo ha cambiado desde que se cargó.</summary>
        public bool HaCambiado => string.Equals(Codigo, TextosGuardarPedidoCompra.CODIGO_CAMBIADO, StringComparison.OrdinalIgnoreCase);

        /// <summary>PURA. La excepción de una respuesta que no es 2xx (cuerpo de la API tal cual: { error: { code, message } } o { Message }).</summary>
        public static GuardarPedidoCompraApiException DesdeRespuesta(HttpStatusCode estado, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new GuardarPedidoCompraApiException(estado == HttpStatusCode.NotFound ? TextosGuardarPedidoCompra.MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).", estado);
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
                return new GuardarPedidoCompraApiException(HttpErrorHelper.ParsearErrorHttp(json), estado);
            }
            JObject error = objeto.GetValue("error", StringComparison.OrdinalIgnoreCase) as JObject;
            string mensaje = error?.GetValue("message", StringComparison.OrdinalIgnoreCase)?.ToString()
                ?? objeto.GetValue("Message", StringComparison.OrdinalIgnoreCase)?.ToString();
            if (error == null && estado == HttpStatusCode.NotFound && mensaje?.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new GuardarPedidoCompraApiException(TextosGuardarPedidoCompra.MENSAJE_SIN_API, estado);
            }
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = HttpErrorHelper.ParsearErrorHttp(json);
            }
            string codigo = error?.GetValue("code", StringComparison.OrdinalIgnoreCase)?.ToString();
            return new GuardarPedidoCompraApiException(mensaje, estado, codigo);
        }
    }

    /// <summary>
    /// Nesto#662 (épica Nesto#660): lo que decide la pantalla al ver y guardar los cambios de un pedido de compra que ya existe. PURO. Las
    /// reglas de verdad (qué se guarda, qué líneas no se tocan) están en la API (ReglaGuardarPedidoCompra, NestoAPI#932).
    /// </summary>
    public static class TextosGuardarPedidoCompra
    {
        public const string CODIGO_CAMBIADO = "PEDIDO_COMPRA_CAMBIADO";
        public const string TITULO = "Guardar cambios";
        public const string MENSAJE_SIN_API = "El servidor todavía no sabe guardar los cambios de un pedido de compra.";
        public const string SIN_VERSION = "El servidor no ha dado la versión del pedido, así que no se pueden guardar los cambios. Vuelva a cargarlo y, si sigue igual, avise a Informática.";
        public const string SIN_CAMBIOS = "No hay cambios que guardar.";
        public const string ENVIAR_CON_CAMBIOS = "El pedido tiene cambios sin guardar y al proveedor se le envía lo que está guardado. Guarde antes los cambios (o vuelva a cargar el pedido).";
        public const string CABECERA_FACTURADA = "El pedido ya tiene líneas facturadas: el número de documento, la fecha y las condiciones de pago no se pueden cambiar.";

        /// <summary>Estado de línea desde el que la API ya no la toca (albarán).</summary>
        public const int ESTADO_ALBARAN = 2;
        public const int ESTADO_FACTURA = 4;
        public const int LONGITUD_DOCUMENTO = 20;

        public static string Url(string empresa, int pedido) =>
            $"PedidosCompra/{Uri.EscapeDataString((empresa ?? string.Empty).Trim())}/{pedido}/Cambios";

        /// <summary>El porqué de una línea que no se puede cambiar ni borrar (como MotivoNoModificable de la API); null si se puede.</summary>
        public static string MotivoLineaNoModificable(int estado) =>
            estado >= ESTADO_FACTURA ? "Ya está facturada: no se puede cambiar ni borrar."
            : estado >= ESTADO_ALBARAN ? "Ya tiene albarán: no se puede cambiar ni borrar."
            : null;

        /// <summary>¿Tiene alguna línea facturada? Entonces la cabecera (documento, fecha, forma y plazos, vencimiento) ya no se cambia.</summary>
        public static bool EstaFacturado(PedidoCompraDTO pedido) =>
            pedido?.Lineas != null && pedido.Lineas.Any(l => l != null && l.Estado >= ESTADO_FACTURA);

        /// <summary>Lo que se edita de la cabecera, para saber si ha cambiado desde que se cargó o se guardó.</summary>
        public static string HuellaCabecera(PedidoCompraDTO pedido)
        {
            if (pedido == null)
            {
                return string.Empty;
            }
            return string.Join("|",
                pedido.FacturaProveedor?.Trim() ?? string.Empty,
                pedido.Fecha.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                pedido.FormaPago?.Trim() ?? string.Empty,
                pedido.PlazosPago?.Trim() ?? string.Empty,
                pedido.PrimerVencimiento.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                pedido.Comentarios ?? string.Empty);
        }

        /// <summary>Una copia independiente del pedido (para recordar cómo estaba al cargarlo).</summary>
        public static PedidoCompraDTO Copia(PedidoCompraDTO pedido) =>
            pedido == null ? null : JsonConvert.DeserializeObject<PedidoCompraDTO>(JsonConvert.SerializeObject(pedido));

        /// <summary>
        /// Lo que se manda a guardar. La API no toca el departamento ni el centro de coste que NO vienen (null): el que tenía la línea y se ha
        /// borrado va como cadena vacía, que para ella es «quitarlo» (Nesto#663).
        /// </summary>
        public static PedidoCompraDTO ParaGuardar(PedidoCompraDTO cargado, PedidoCompraDTO actual)
        {
            PedidoCompraDTO peticion = Copia(actual);
            foreach (LineaPedidoCompraDTO linea in (peticion?.Lineas ?? new List<LineaPedidoCompraDTO>()).Where(l => l != null && l.Id > 0))
            {
                LineaPedidoCompraDTO antes = cargado?.Lineas?.FirstOrDefault(l => l != null && l.Id == linea.Id);
                if (string.IsNullOrWhiteSpace(linea.Departamento) && !string.IsNullOrWhiteSpace(antes?.Departamento))
                {
                    linea.Departamento = string.Empty;
                }
                if (string.IsNullOrWhiteSpace(linea.CentroCoste) && !string.IsNullOrWhiteSpace(antes?.CentroCoste))
                {
                    linea.CentroCoste = string.Empty;
                }
            }
            return peticion;
        }

        /// <summary>
        /// Lo que el usuario había cambiado respecto al pedido cargado, en frases (para no perderlo de vista al recargar tras el 409):
        /// cabecera, líneas nuevas, quitadas y cambiadas. Vacío si no hay nada.
        /// </summary>
        public static string ResumenCambios(PedidoCompraDTO original, PedidoCompraDTO editado)
        {
            if (editado == null)
            {
                return string.Empty;
            }
            var es = new CultureInfo("es-ES");
            var frases = new List<string>();
            original ??= new PedidoCompraDTO();
            void Cabecera(string que, string antes, string ahora)
            {
                if ((antes ?? string.Empty).Trim() != (ahora ?? string.Empty).Trim())
                {
                    frases.Add($"{que}: «{(ahora ?? string.Empty).Trim()}» (antes «{(antes ?? string.Empty).Trim()}»)");
                }
            }
            Cabecera("Nº documento del proveedor", original.FacturaProveedor, editado.FacturaProveedor);
            Cabecera("Fecha", Fecha(original.Fecha), Fecha(editado.Fecha));
            Cabecera("Forma de pago", original.FormaPago, editado.FormaPago);
            Cabecera("Plazos de pago", original.PlazosPago, editado.PlazosPago);
            Cabecera("Primer vencimiento", Fecha(original.PrimerVencimiento), Fecha(editado.PrimerVencimiento));
            Cabecera("Comentarios", original.Comentarios, editado.Comentarios);

            List<LineaPedidoCompraDTO> antes = (original.Lineas ?? new List<LineaPedidoCompraDTO>()).Where(l => l != null).ToList();
            List<LineaPedidoCompraDTO> ahora = (editado.Lineas ?? new List<LineaPedidoCompraDTO>()).Where(l => l != null).ToList();
            foreach (LineaPedidoCompraDTO l in ahora)
            {
                if (l.Id <= 0)
                {
                    if (!string.IsNullOrWhiteSpace(l.Producto) || !string.IsNullOrWhiteSpace(l.Texto))
                    {
                        frases.Add($"Línea nueva: {Linea(l, es)}");
                    }
                    continue;
                }
                LineaPedidoCompraDTO a = antes.FirstOrDefault(x => x.Id == l.Id);
                if (a == null)
                {
                    continue;
                }
                var cambios = new List<string>();
                void Codigo(string que, string de, string a2)
                {
                    if ((de ?? string.Empty).Trim() != (a2 ?? string.Empty).Trim())
                    {
                        cambios.Add($"{que} «{a2?.Trim()}»");
                    }
                }
                Codigo("tipo", NombreTipo(a.TipoLinea), NombreTipo(l.TipoLinea));
                if ((a.Producto ?? string.Empty).Trim() != (l.Producto ?? string.Empty).Trim()) cambios.Add($"producto {a.Producto?.Trim()} → {l.Producto?.Trim()}");
                if ((a.Texto ?? string.Empty).Trim() != (l.Texto ?? string.Empty).Trim()) cambios.Add($"texto «{l.Texto?.Trim()}»");
                if (a.Cantidad != l.Cantidad) cambios.Add($"cantidad {a.Cantidad} → {l.Cantidad}");
                if (a.CantidadRegalo != l.CantidadRegalo) cambios.Add($"regalo {a.CantidadRegalo?.ToString() ?? "—"} → {l.CantidadRegalo?.ToString() ?? "—"}");
                if (a.PrecioUnitario != l.PrecioUnitario) cambios.Add($"precio {a.PrecioUnitario.ToString("C", es)} → {l.PrecioUnitario.ToString("C", es)}");
                if (a.DescuentoLinea != l.DescuentoLinea) cambios.Add($"descuento {a.DescuentoLinea.ToString("P2", es)} → {l.DescuentoLinea.ToString("P2", es)}");
                if (a.FechaRecepcion.Date != l.FechaRecepcion.Date) cambios.Add($"recepción {Fecha(a.FechaRecepcion)} → {Fecha(l.FechaRecepcion)}");
                if ((a.CodigoIvaProducto ?? string.Empty).Trim() != (l.CodigoIvaProducto ?? string.Empty).Trim()) cambios.Add($"IVA {a.CodigoIvaProducto?.Trim()} → {l.CodigoIvaProducto?.Trim()}");
                if (a.AplicarDescuento != l.AplicarDescuento) cambios.Add(l.AplicarDescuento ? "aplicar descuentos" : "sin aplicar descuentos");
                Codigo("delegación", a.Delegacion, l.Delegacion);
                Codigo("forma de venta", a.FormaVenta, l.FormaVenta);
                Codigo("departamento", a.Departamento, l.Departamento);
                Codigo("centro de coste", a.CentroCoste, l.CentroCoste);
                if (cambios.Any())
                {
                    frases.Add($"Línea {l.Id} ({Nombre(l)}): {string.Join(", ", cambios)}");
                }
            }
            foreach (LineaPedidoCompraDTO a in antes.Where(a => a.Id > 0 && !ahora.Any(l => l.Id == a.Id)))
            {
                frases.Add($"Línea {a.Id} quitada ({Nombre(a)})");
            }
            return frases.Any() ? "· " + string.Join("\n· ", frases) : string.Empty;
        }

        /// <summary>La pregunta del 409: el mensaje de la API y qué pasa si recarga.</summary>
        public static string PreguntaRecargar(string mensajeApi) =>
            $"{mensajeApi?.Trim()}\n\n¿Desea volver a cargar el pedido ahora? Lo que usted había cambiado se queda escrito debajo de la cabecera para que pueda repetirlo.";

        /// <summary>Lo que se dice al guardar: el mensaje de la API (incluye las líneas que no ha tocado y por qué).</summary>
        public static string Guardado(int pedido, ResultadoGuardarPedidoCompra resultado)
        {
            string texto = !string.IsNullOrWhiteSpace(resultado?.Mensaje) ? resultado.Mensaje.Trim() : $"Guardado el pedido de compra {pedido}.";
            if (resultado?.LineasNoModificables != null && resultado.LineasNoModificables.Any() && string.IsNullOrWhiteSpace(resultado.Mensaje))
            {
                var sb = new StringBuilder(texto).Append("\n\nNo se han tocado estas líneas:");
                foreach (LineaNoModificablePedidoCompra l in resultado.LineasNoModificables)
                {
                    _ = sb.Append($"\n· {l.Id}{(string.IsNullOrWhiteSpace(l.Producto) ? string.Empty : $" ({l.Producto.Trim()})")}: {l.Motivo}");
                }
                texto = sb.ToString();
            }
            return texto;
        }

        private static string NombreTipo(string tipo) =>
            TiposLineaPedidoCompra.Lista.FirstOrDefault(t => t.Codigo == tipo?.Trim())?.Texto ?? tipo;
        /// <summary>Nesto#663: lo elegido en una línea de cuenta nueva, para poder repetirla tras el 409.</summary>
        private static string Imputacion(LineaPedidoCompraDTO l)
        {
            string codigos = string.Join(" / ", new[] { l.Delegacion, l.FormaVenta, l.Departamento, l.CentroCoste }.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()));
            return codigos == string.Empty ? string.Empty : $" ({codigos})";
        }
        private static string Fecha(DateTime fecha) => fecha == DateTime.MinValue ? string.Empty : fecha.ToString("dd/MM/yy", CultureInfo.InvariantCulture);
        private static string Nombre(LineaPedidoCompraDTO l) => !string.IsNullOrWhiteSpace(l.Producto) ? l.Producto.Trim() : (l.Texto?.Trim() ?? string.Empty);
        private static string Linea(LineaPedidoCompraDTO l, CultureInfo es) =>
            $"{Nombre(l)}{(string.IsNullOrWhiteSpace(l.Producto) || string.IsNullOrWhiteSpace(l.Texto) ? string.Empty : $" {l.Texto.Trim()}")}, {l.Cantidad} a {l.PrecioUnitario.ToString("C", es)}{Imputacion(l)}";
    }
}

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
    // Carlos 11/12/26 (pedido 221022 de Santiago): «Crear albarán» de un pedido de compra que ya existe, sin factura.
    // Contrato: NestoAPI POST api/PedidosCompra/{empresa}/{pedido}/Albaran (docs/claude/compras.md, «Crear solo el albarán…»).

    /// <summary>Cuerpo de POST api/PedidosCompra/{empresa}/{pedido}/Albaran (PeticionAlbaranCompraDTO).</summary>
    public class PeticionAlbaranCompra
    {
        /// <summary>True (por defecto): dice lo que haría sin escribir nada.</summary>
        public bool Ensayo { get; set; } = true;
        /// <summary>Nº de orden de las líneas; vacía = todas las pendientes.</summary>
        public List<int> Lineas { get; set; } = new List<int>();
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? Fecha { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string NumeroDocumentoProv { get; set; }
    }

    /// <summary>LineaAlbaranCompraDTO: una línea que entra en el albarán.</summary>
    public class LineaAlbaranCompra
    {
        public int Id { get; set; }
        public string Producto { get; set; }
        public string Texto { get; set; }
        public string Almacen { get; set; }
        public int Cantidad { get; set; }
        public DateTime? FechaRecepcion { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal Total { get; set; }
    }

    /// <summary>LineaAlbaranCompraNoEntraDTO: una línea que no entra (o que se pidió y no se puede) y por qué.</summary>
    public class LineaAlbaranCompraNoEntra
    {
        public int Id { get; set; }
        public string Producto { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>AvisoStockDevolucionDTO: una devolución al proveedor (cantidad negativa) y el stock que hay para sacarla.</summary>
    public class AvisoStockDevolucion
    {
        public int Linea { get; set; }
        public string Producto { get; set; }
        public string Texto { get; set; }
        public string Almacen { get; set; }
        public int Pedido { get; set; }
        public int Cantidad { get; set; }
        public int Stock { get; set; }
        public int NetoAlbaran { get; set; }
        public int StockDespues { get; set; }
        /// <summary>Unidades que faltan (0 si llega, si el almacén admite negativos o si el producto es ficticio).</summary>
        public int Falta { get; set; }
        public bool AdmiteNegativo { get; set; }
        public bool Ficticio { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>ResultadoAlbaranCompraDTO.</summary>
    public class ResultadoAlbaranCompra
    {
        public bool Ensayo { get; set; }
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        public string Proveedor { get; set; }
        /// <summary>El albarán creado (null en el ensayo).</summary>
        public int? Albaran { get; set; }
        public DateTime FechaCorte { get; set; }
        public string NumeroDocumentoProv { get; set; }
        public List<LineaAlbaranCompra> Lineas { get; set; } = new List<LineaAlbaranCompra>();
        public List<LineaAlbaranCompraNoEntra> LineasNoEntran { get; set; } = new List<LineaAlbaranCompraNoEntra>();
        public List<LineaAlbaranCompraNoEntra> LineasRechazadas { get; set; } = new List<LineaAlbaranCompraNoEntra>();
        public List<AvisoStockDevolucion> AvisosStock { get; set; } = new List<AvisoStockDevolucion>();
        public decimal BaseImponible { get; set; }
        public decimal Total { get; set; }
        public bool PuedeCrearse { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>
    /// Un error de la API al crear el albarán: el «message» de {error:{code, message, details}} tal cual, su código y, si viene,
    /// el detalle por línea de error.details.lineas (avisos de stock con el 409 STOCK_INSUFICIENTE_DEVOLUCION; líneas rechazadas con el
    /// 400 LINEAS_NO_ALBARANABLES).
    /// </summary>
    public class AlbaranCompraApiException : Exception
    {
        public const string CODIGO_PEDIDO_NO_EXISTE = "PEDIDO_COMPRA_NO_EXISTE";
        public const string CODIGO_SIN_LINEAS = "PEDIDO_SIN_LINEAS_PENDIENTES";
        public const string CODIGO_STOCK = "STOCK_INSUFICIENTE_DEVOLUCION";
        public const string CODIGO_LINEAS_RECHAZADAS = "LINEAS_NO_ALBARANABLES";
        public const string MENSAJE_SIN_API = "El servidor todavía no sabe crear solo el albarán de un pedido de compra.";

        public AlbaranCompraApiException(string mensaje, HttpStatusCode? estado = null, string codigo = null,
            List<AvisoStockDevolucion> avisosStock = null, List<LineaAlbaranCompraNoEntra> lineasRechazadas = null) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
            AvisosStock = avisosStock ?? new List<AvisoStockDevolucion>();
            LineasRechazadas = lineasRechazadas ?? new List<LineaAlbaranCompraNoEntra>();
        }

        public HttpStatusCode? Estado { get; }
        public string Codigo { get; }
        public List<AvisoStockDevolucion> AvisosStock { get; }
        public List<LineaAlbaranCompraNoEntra> LineasRechazadas { get; }

        /// <summary>PURA. La excepción de una respuesta que no es 2xx (cuerpo de la API tal cual).</summary>
        public static AlbaranCompraApiException DesdeRespuesta(HttpStatusCode estado, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AlbaranCompraApiException(estado == HttpStatusCode.NotFound ? MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).", estado);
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
                return new AlbaranCompraApiException(HttpErrorHelper.ParsearErrorHttp(json), estado);
            }
            JObject error = objeto.GetValue("error", StringComparison.OrdinalIgnoreCase) as JObject;
            string mensaje = error?.GetValue("message", StringComparison.OrdinalIgnoreCase)?.ToString()
                ?? objeto.GetValue("Message", StringComparison.OrdinalIgnoreCase)?.ToString();
            if (error == null && estado == HttpStatusCode.NotFound && mensaje?.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // API anterior a este endpoint
                return new AlbaranCompraApiException(MENSAJE_SIN_API, estado);
            }
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = HttpErrorHelper.ParsearErrorHttp(json);
            }
            string codigo = error?.GetValue("code", StringComparison.OrdinalIgnoreCase)?.ToString();
            JArray lineas = (error?.GetValue("details", StringComparison.OrdinalIgnoreCase) as JObject)?
                .GetValue("lineas", StringComparison.OrdinalIgnoreCase) as JArray;
            List<AvisoStockDevolucion> avisos = null;
            List<LineaAlbaranCompraNoEntra> rechazadas = null;
            if (lineas != null)
            {
                try
                {
                    if (codigo == CODIGO_STOCK)
                    {
                        avisos = lineas.ToObject<List<AvisoStockDevolucion>>();
                    }
                    else if (codigo == CODIGO_LINEAS_RECHAZADAS)
                    {
                        rechazadas = lineas.ToObject<List<LineaAlbaranCompraNoEntra>>();
                    }
                }
                catch (JsonException)
                {
                    // Sin detalle: queda el mensaje, que ya lo resume
                }
            }
            return new AlbaranCompraApiException(mensaje.Trim(), estado, codigo, avisos, rechazadas);
        }
    }

    /// <summary>Los textos de «Crear albarán» (PUROS, de usted).</summary>
    public static class TextosAlbaranCompra
    {
        public const string TITULO = "Crear albarán";
        public const string CAMBIOS_PENDIENTES = "El pedido tiene cambios sin guardar. El albarán se crea con lo que está guardado en el servidor: " +
            "guarde o vuelva a cargar el pedido antes de crear el albarán.";
        private static readonly CultureInfo es = new CultureInfo("es-ES");

        private static string Euros(decimal importe) => importe.ToString("C2", es);

        private static string Nombre(string producto, string texto)
        {
            string p = producto?.Trim();
            string t = texto?.Trim();
            if (string.IsNullOrEmpty(p))
            {
                return string.IsNullOrEmpty(t) ? "(sin producto)" : t;
            }
            return string.IsNullOrEmpty(t) ? p : $"{p} {t}";
        }

        /// <summary>Una línea por aviso de stock: producto, almacén, stock, lo que se devuelve y lo que falta.</summary>
        public static string DetalleStock(IEnumerable<AvisoStockDevolucion> avisos)
        {
            var sb = new StringBuilder();
            foreach (AvisoStockDevolucion a in avisos ?? Enumerable.Empty<AvisoStockDevolucion>())
            {
                string linea = $"  • {Nombre(a.Producto, a.Texto)} en {a.Almacen?.Trim()}: hay {a.Stock}, se devuelven {Math.Abs(a.Cantidad)}";
                if (a.Ficticio)
                {
                    linea += " (producto ficticio, no lleva stock)";
                }
                else if (a.AdmiteNegativo)
                {
                    linea += " (el almacén admite stock negativo)";
                }
                else if (a.Falta > 0)
                {
                    linea += $" → FALTAN {a.Falta}";
                }
                else
                {
                    linea += " → llega";
                }
                _ = sb.AppendLine(linea);
            }
            return sb.ToString();
        }

        /// <summary>El resumen del ensayo: lo que entra, lo que no y por qué, los avisos de stock y el total.</summary>
        public static string Resumen(ResultadoAlbaranCompra r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            var sb = new StringBuilder();
            List<LineaAlbaranCompra> entran = r.Lineas ?? new List<LineaAlbaranCompra>();
            _ = sb.AppendLine($"Líneas que entran en el albarán ({entran.Count}):");
            foreach (LineaAlbaranCompra l in entran)
            {
                _ = sb.AppendLine($"  • {l.Cantidad} × {Nombre(l.Producto, l.Texto)} ({l.Almacen?.Trim()}): {Euros(l.BaseImponible)} de base, {Euros(l.Total)} con IVA");
            }
            List<LineaAlbaranCompraNoEntra> rechazadas = r.LineasRechazadas ?? new List<LineaAlbaranCompraNoEntra>();
            if (rechazadas.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine("Líneas que no se pueden albaranar:");
                foreach (LineaAlbaranCompraNoEntra l in rechazadas)
                {
                    _ = sb.AppendLine($"  • {Nombre(l.Producto, null)} (línea {l.Id}): {l.Motivo}");
                }
            }
            List<LineaAlbaranCompraNoEntra> noEntran = r.LineasNoEntran ?? new List<LineaAlbaranCompraNoEntra>();
            if (noEntran.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine("Líneas que se quedan pendientes:");
                foreach (LineaAlbaranCompraNoEntra l in noEntran)
                {
                    _ = sb.AppendLine($"  • {Nombre(l.Producto, null)} (línea {l.Id}): {l.Motivo}");
                }
            }
            List<AvisoStockDevolucion> avisos = r.AvisosStock ?? new List<AvisoStockDevolucion>();
            if (avisos.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine(avisos.Any(a => a.Falta > 0)
                    ? "Devoluciones al proveedor SIN STOCK SUFICIENTE:"
                    : "Devoluciones al proveedor (stock):");
                _ = sb.Append(DetalleStock(avisos));
            }
            _ = sb.AppendLine();
            _ = sb.AppendLine($"Base imponible: {Euros(r.BaseImponible)}   Total: {Euros(r.Total)}");
            if (!string.IsNullOrWhiteSpace(r.NumeroDocumentoProv))
            {
                _ = sb.AppendLine($"Documento del proveedor: {r.NumeroDocumentoProv.Trim()}");
            }
            if (!string.IsNullOrWhiteSpace(r.Mensaje))
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine(r.Mensaje.Trim());
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>La pregunta antes de crear el albarán de verdad.</summary>
        public static string Confirmacion(int pedido, ResultadoAlbaranCompra r) =>
            $"{Resumen(r)}\n\n¿Desea crear el albarán del pedido {pedido}?";

        /// <summary>El texto de un error de la API: su mensaje y, con el de stock o el de líneas rechazadas, el detalle por línea.</summary>
        public static string Error(AlbaranCompraApiException ex)
        {
            if (ex == null)
            {
                return string.Empty;
            }
            var sb = new StringBuilder(ex.Message);
            if (ex.AvisosStock.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine();
                _ = sb.AppendLine("Detalle por línea:");
                _ = sb.Append(DetalleStock(ex.AvisosStock));
            }
            if (ex.LineasRechazadas.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine();
                _ = sb.AppendLine("Líneas que no se pueden albaranar:");
                foreach (LineaAlbaranCompraNoEntra l in ex.LineasRechazadas)
                {
                    _ = sb.AppendLine($"  • {Nombre(l.Producto, null)} (línea {l.Id}): {l.Motivo}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Huella de lo que se edita en las líneas: si cambia desde que se cargó el pedido, hay cambios sin guardar y el albarán (que
        /// sale de lo guardado en el servidor) no sería lo que se ve.
        /// </summary>
        public static string HuellaLineas(IEnumerable<LineaPedidoCompraDTO> lineas)
        {
            var sb = new StringBuilder();
            foreach (LineaPedidoCompraDTO l in lineas ?? Enumerable.Empty<LineaPedidoCompraDTO>())
            {
                if (l == null)
                {
                    continue;
                }
                _ = sb.Append(string.Join("|",
                    l.Id.ToString(CultureInfo.InvariantCulture),
                    l.TipoLinea?.Trim(),
                    l.Producto?.Trim(),
                    l.Texto?.Trim(),
                    l.FechaRecepcion.ToString("O", CultureInfo.InvariantCulture),
                    l.Cantidad.ToString(CultureInfo.InvariantCulture),
                    l.CantidadCobrada?.ToString(CultureInfo.InvariantCulture),
                    l.CantidadRegalo?.ToString(CultureInfo.InvariantCulture),
                    l.PrecioUnitario.ToString(CultureInfo.InvariantCulture),
                    l.DescuentoLinea.ToString(CultureInfo.InvariantCulture),
                    l.AplicarDescuento ? "1" : "0",
                    l.CodigoIvaProducto?.Trim(),
                    // Nesto#663: también lo que se elige en las líneas de cuenta (sin ello no se podría guardar un cambio de departamento)
                    l.Delegacion?.Trim(),
                    l.FormaVenta?.Trim(),
                    l.Departamento?.Trim(),
                    l.CentroCoste?.Trim()));
                _ = sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}

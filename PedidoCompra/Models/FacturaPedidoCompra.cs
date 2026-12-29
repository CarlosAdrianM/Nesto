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
    // Nesto#665 (épica Nesto#660, Carlos 17/12/26): «Crear factura» de un pedido de compra que ya tiene albarán.
    // Contrato: NestoAPI POST api/PedidosCompra/{empresa}/{pedido}/Factura y GET api/PedidosCompra/Factura/PuedeCrear (NestoAPI#929,
    // docs/claude/compras.md, «Factura de proveedor»).

    /// <summary>Cuerpo de POST api/PedidosCompra/{empresa}/{pedido}/Factura (PeticionFacturaCompraDTO).</summary>
    public class PeticionFacturaCompra
    {
        /// <summary>True (por defecto): dice cómo quedaría la factura sin escribir nada.</summary>
        public bool Ensayo { get; set; } = true;
        /// <summary>El número de la factura del proveedor (como mucho 20 caracteres).</summary>
        public string NumeroFactura { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public DateTime? Fecha { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public decimal? TotalEsperado { get; set; }
    }

    public class AvisoFacturaCompra
    {
        public string Codigo { get; set; }
        public string Mensaje { get; set; }
        public bool Bloquea { get; set; }
    }

    public class ImportePorTipoIvaCompra
    {
        /// <summary>0,21 = 21 %.</summary>
        public decimal PorcentajeIva { get; set; }
        public decimal PorcentajeRecargo { get; set; }
        public decimal BaseImponible { get; set; }
        public decimal ImporteIva { get; set; }
        public decimal ImporteRecargo { get; set; }
        public decimal Total { get; set; }
    }

    public class VencimientoFacturaCompra
    {
        public DateTime Fecha { get; set; }
        public decimal Importe { get; set; }
        public string FormaPago { get; set; }
    }

    /// <summary>Un apunte del asiento previsto (ApunteAsientoPrevisualizacionDTO).</summary>
    public class ApunteFacturaCompra
    {
        public string TipoCuenta { get; set; }
        public string Cuenta { get; set; }
        public string Concepto { get; set; }
        public decimal Debe { get; set; }
        public decimal Haber { get; set; }
    }

    /// <summary>El pago por banco o la liquidación de una factura de compra (PagoFacturaCompraDTO, NestoAPI#939).</summary>
    public class PagoFacturaCompra
    {
        public const string LIQUIDACION = "Liquidacion";
        /// <summary>«Banco» o «Liquidacion».</summary>
        public string Tipo { get; set; }
        public string NombreBanco { get; set; }
        public DateTime? FechaApunte { get; set; }
        public List<ApunteFacturaCompra> Asiento { get; set; } = new List<ApunteFacturaCompra>();
        public int? AsientoPago { get; set; }
        public string DocumentoMovimiento { get; set; }
        public decimal Importe { get; set; }
        /// <summary>Lo que se queda sin pagar de la factura (0 = pagada entera).</summary>
        public decimal PendienteFactura { get; set; }
        public string Mensaje { get; set; }
    }

    /// <summary>PrevisualizacionFacturaCompraDTO (lo que se usa de ella).</summary>
    public class PrevisualizacionFacturaCompra
    {
        public DateTime Fecha { get; set; }
        public List<ImportePorTipoIvaCompra> ImportesPorTipoIva { get; set; } = new List<ImportePorTipoIvaCompra>();
        public decimal BaseImponible { get; set; }
        /// <summary>Lo que se debe al proveedor (después del IRPF).</summary>
        public decimal Total { get; set; }
        /// <summary>Aditivos de la API (17/12/26): bases más IVA antes del IRPF y el IRPF retenido.</summary>
        public decimal TotalAntesIrpf { get; set; }
        public decimal ImporteIrpf { get; set; }
        public List<VencimientoFacturaCompra> Vencimientos { get; set; } = new List<VencimientoFacturaCompra>();
        public List<AvisoFacturaCompra> Avisos { get; set; } = new List<AvisoFacturaCompra>();
        /// <summary>Si las compras de esa fecha están cerradas: la primera que se puede usar.</summary>
        public DateTime? FechaPropuesta { get; set; }
        public bool PuedeContabilizarse { get; set; }
        /// <summary>Nesto#660: el asiento que se espera y el pago o la liquidación previstos (null si no se piden).</summary>
        public List<ApunteFacturaCompra> Asiento { get; set; } = new List<ApunteFacturaCompra>();
        public PagoFacturaCompra Pago { get; set; }
        /// <summary>La fecha que propone la API si las compras de la pedida están cerradas (null si no hace falta).</summary>
        [JsonIgnore]
        public DateTime? FechaPropuestaPorCierre => Avisos?.Any(a => a?.Codigo == FacturaCompraApiException.CODIGO_FECHA) == true ? FechaPropuesta : null;
    }

    /// <summary>ResultadoFacturaCompraDTO.</summary>
    public class ResultadoFacturaCompra
    {
        public bool Ensayo { get; set; }
        public string Empresa { get; set; }
        public int Pedido { get; set; }
        public string Proveedor { get; set; }
        public string NumeroFactura { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>La factura creada (null en el ensayo).</summary>
        public int? Factura { get; set; }
        public int? Asiento { get; set; }
        public decimal ImporteFactura { get; set; }
        public PrevisualizacionFacturaCompra Previsualizacion { get; set; }
        public int LineasSinAlbaran { get; set; }
        public bool PuedeCrearse { get; set; }
        public string Mensaje { get; set; }

        /// <summary>La fecha que propone la API si las compras de la pedida están cerradas (null si no hace falta).</summary>
        [JsonIgnore]
        public DateTime? FechaPropuestaPorCierre => Previsualizacion?.FechaPropuestaPorCierre;
    }

    /// <summary>Un error de la API al crear la factura: el «message» de {error:{code, message, details}} tal cual, su código y la fecha propuesta.</summary>
    public class FacturaCompraApiException : Exception
    {
        public const string CODIGO_FECHA = "FECHA_COMPRAS_CERRADA";
        public const string MENSAJE_SIN_API = "El servidor todavía no sabe crear la factura de un pedido de compra.";

        public FacturaCompraApiException(string mensaje, HttpStatusCode? estado = null, string codigo = null, DateTime? fechaPropuesta = null) : base(mensaje)
        {
            Estado = estado;
            Codigo = codigo;
            FechaPropuesta = fechaPropuesta;
        }

        public HttpStatusCode? Estado { get; }
        public string Codigo { get; }
        public DateTime? FechaPropuesta { get; }

        /// <summary>PURA. La excepción de una respuesta que no es 2xx (cuerpo de la API tal cual).</summary>
        public static FacturaCompraApiException DesdeRespuesta(HttpStatusCode estado, string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new FacturaCompraApiException(estado == HttpStatusCode.NotFound ? MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).", estado);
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
                return new FacturaCompraApiException(HttpErrorHelper.ParsearErrorHttp(json), estado);
            }
            JObject error = objeto.GetValue("error", StringComparison.OrdinalIgnoreCase) as JObject;
            string mensaje = error?.GetValue("message", StringComparison.OrdinalIgnoreCase)?.ToString()
                ?? objeto.GetValue("Message", StringComparison.OrdinalIgnoreCase)?.ToString();
            if (error == null && estado == HttpStatusCode.NotFound && mensaje?.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new FacturaCompraApiException(MENSAJE_SIN_API, estado);
            }
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                mensaje = HttpErrorHelper.ParsearErrorHttp(json);
            }
            string codigo = error?.GetValue("code", StringComparison.OrdinalIgnoreCase)?.ToString();
            DateTime? fechaPropuesta = null;
            JToken fecha = (error?.GetValue("details", StringComparison.OrdinalIgnoreCase) as JObject)?.GetValue("fechaPropuesta", StringComparison.OrdinalIgnoreCase);
            if (fecha != null && fecha.Type != JTokenType.Null)
            {
                try
                {
                    fechaPropuesta = fecha.ToObject<DateTime>();
                }
                catch (Exception)
                {
                    // Sin fecha: queda el mensaje
                }
            }
            return new FacturaCompraApiException(mensaje.Trim(), estado, codigo, fechaPropuesta);
        }
    }

    /// <summary>Los textos de «Crear factura» (PUROS, de usted).</summary>
    public static class TextosFacturaCompra
    {
        public const string TITULO = "Crear factura";
        public const string CAMBIOS_PENDIENTES = "El pedido tiene cambios sin guardar. La factura se crea con lo que está guardado en el servidor: " +
            "guarde o vuelva a cargar el pedido antes de crear la factura.";
        public const string PIDE_NUMERO = "Número de la factura del proveedor:";
        public const string PIDE_FECHA = "Fecha de la factura del proveedor:";
        private static readonly CultureInfo es = new CultureInfo("es-ES");

        private static string Euros(decimal importe) => importe.ToString("C2", es);
        private static string Porcentaje(decimal tanto) => (tanto * 100).ToString("0.##", es) + " %";

        /// <summary>El resumen del ensayo: bases e IVA por tipo, total, vencimientos y avisos.</summary>
        /// <summary>«IRPF −393,75 €; a pagar 2.231,25 €».</summary>
        public static string TextoIrpf(decimal importeIrpf, decimal aPagar) => $"IRPF {Euros(-importeIrpf)}; a pagar {Euros(aPagar)}";

        public static string Resumen(ResultadoFacturaCompra r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            var sb = new StringBuilder();
            PrevisualizacionFacturaCompra p = r.Previsualizacion ?? new PrevisualizacionFacturaCompra();
            _ = sb.AppendLine($"Factura {r.NumeroFactura?.Trim()} del proveedor {r.Proveedor?.Trim()}, con fecha {r.Fecha.ToString("dd/MM/yy", es)}.");
            _ = sb.AppendLine();
            foreach (ImportePorTipoIvaCompra t in p.ImportesPorTipoIva ?? new List<ImportePorTipoIvaCompra>())
            {
                string linea = $"  • Base al {Porcentaje(t.PorcentajeIva)}: {Euros(t.BaseImponible)}, IVA {Euros(t.ImporteIva)}";
                if (t.ImporteRecargo != 0)
                {
                    linea += $", recargo {Euros(t.ImporteRecargo)}";
                }
                _ = sb.AppendLine(linea);
            }
            if (p.ImporteIrpf != 0)
            {
                _ = sb.AppendLine($"Base imponible: {Euros(p.BaseImponible)}   Total: {Euros(p.TotalAntesIrpf)}");
                _ = sb.AppendLine(TextoIrpf(p.ImporteIrpf, p.Total));
            }
            else
            {
                _ = sb.AppendLine($"Base imponible: {Euros(p.BaseImponible)}   Total: {Euros(p.Total)}");
            }
            List<VencimientoFacturaCompra> vencimientos = p.Vencimientos ?? new List<VencimientoFacturaCompra>();
            if (vencimientos.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine("Vencimientos:");
                foreach (VencimientoFacturaCompra v in vencimientos)
                {
                    _ = sb.AppendLine($"  • {v.Fecha.ToString("dd/MM/yy", es)}: {Euros(v.Importe)}{(string.IsNullOrWhiteSpace(v.FormaPago) ? string.Empty : " (" + v.FormaPago.Trim() + ")")}");
                }
            }
            if (r.LineasSinAlbaran > 0)
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine(r.LineasSinAlbaran == 1
                    ? "Hay 1 línea sin albarán: no entra en la factura."
                    : $"Hay {r.LineasSinAlbaran} líneas sin albarán: no entran en la factura.");
            }
            List<AvisoFacturaCompra> avisos = (p.Avisos ?? new List<AvisoFacturaCompra>()).Where(a => a != null).ToList();
            if (avisos.Any())
            {
                _ = sb.AppendLine();
                _ = sb.AppendLine("Avisos:");
                foreach (AvisoFacturaCompra a in avisos)
                {
                    _ = sb.AppendLine($"  • {(a.Bloquea ? "NO SE PUEDE: " : string.Empty)}{a.Mensaje?.Trim()}");
                }
            }
            return sb.ToString().TrimEnd();
        }

        /// <summary>La pregunta antes de contabilizar.</summary>
        public static string Confirmacion(int pedido, ResultadoFacturaCompra r) =>
            $"{Resumen(r)}\n\n¿Desea crear y contabilizar la factura del pedido {pedido}?";

        /// <summary>La pregunta para usar la fecha que propone la API porque las compras de la pedida están cerradas.</summary>
        public static string PreguntaFechaPropuesta(DateTime pedida, DateTime propuesta) =>
            $"Las compras del {pedida.ToString("dd/MM/yy", es)} están cerradas. ¿Desea usar el {propuesta.ToString("dd/MM/yy", es)}, la primera fecha permitida?";

        /// <summary>Lo que se dice al terminar: la factura y el asiento.</summary>
        public static string Creada(int pedido, ResultadoFacturaCompra r)
        {
            if (r == null)
            {
                return string.Empty;
            }
            if (!string.IsNullOrWhiteSpace(r.Mensaje))
            {
                return r.Mensaje.Trim();
            }
            string asiento = r.Asiento.HasValue ? $" (asiento {r.Asiento})" : string.Empty;
            return $"Creada la factura {r.Factura}{asiento} del pedido de compra {pedido}.";
        }
    }
}

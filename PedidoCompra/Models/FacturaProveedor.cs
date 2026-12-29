using Nesto.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Nesto.Modulos.PedidoCompra.Models
{
    // Nesto#660 (Carlos 29/12/26): la ventana «Factura de proveedor», que sustituye a «Factura rápida» de Nesto viejo.

    /// <summary>Un dato leído del PDF con lo seguro que es (DatoLeidoDTO, NestoAPI#935).</summary>
    public class DatoLeido<T>
    {
        public const string SEGURO = "Seguro";
        public T Valor { get; set; }
        /// <summary>«Seguro», «Dudoso» o «NoLeido».</summary>
        public string Seguridad { get; set; }
        public string Motivo { get; set; }
    }

    /// <summary>POST api/FacturasProveedor/Leer (PropuestaFacturaPdfDTO). La API no guarda el PDF.</summary>
    public class LecturaFacturaPdf
    {
        public const string LEIDA = "Leida";
        /// <summary>«Leida», «NoEsFactura» o «SinLeer». Solo «Leida» trae datos.</summary>
        public string Estado { get; set; }
        /// <summary>Lo que hay que decir: si ya está registrada, si parece de un pedido y por qué es dudoso cada dato.</summary>
        public string Mensaje { get; set; }
        public DatoLeido<string> Proveedor { get; set; } = new DatoLeido<string>();
        public string NombreProveedor { get; set; }
        public DatoLeido<string> NumeroFactura { get; set; } = new DatoLeido<string>();
        public DatoLeido<DateTime?> Fecha { get; set; } = new DatoLeido<DateTime?>();
        public DatoLeido<decimal?> Total { get; set; } = new DatoLeido<decimal?>();
        /// <summary>Vacía si no está claro el reparto.</summary>
        public List<ImportePorTipoIvaCompra> ImportesPorTipoIva { get; set; } = new List<ImportePorTipoIvaCompra>();
    }

    /// <summary>Un PDF que no se ha podido unir a su factura, que YA está creada: se vuelve a intentar desde la ventana.</summary>
    public class PdfPendienteDeUnir
    {
        public string Ruta { get; set; }
        public int Factura { get; set; }
        public string Texto => $"La factura {Factura} está creada, pero falta unirle el PDF «{Path.GetFileName(Ruta)}».";
    }

    /// <summary>De lo que se escribe en cada línea a su base. PURA.</summary>
    public static class ReglaImportesFactura
    {
        private static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

        /// <summary>
        /// La base de cada línea, en el mismo orden. Con el IVA incluido se saca de lo escrito y lo que sobra o falta al redondear se pone en
        /// la línea mayor de cada tipo, para que varias líneas no acumulen céntimos. Aun así hay totales imposibles: 100,00 € al 21 % da
        /// 82,64 + 17,35 = 99,99 (y con 82,65, 100,01). Eso no se esconde: lo avisa la comprobación.
        /// </summary>
        public static List<decimal> Bases(IReadOnlyList<(decimal Importe, decimal PorcentajeIva)> lineas, bool ivaIncluido)
        {
            List<decimal> bases = lineas.Select(l => Redondear(ivaIncluido ? l.Importe / (1 + l.PorcentajeIva) : l.Importe)).ToList();
            if (!ivaIncluido)
            {
                return bases;
            }
            foreach (var tipo in lineas.Select((l, i) => (l.Importe, l.PorcentajeIva, Indice: i)).GroupBy(l => l.PorcentajeIva))
            {
                decimal diferencia = Redondear(tipo.Sum(l => l.Importe) / (1 + tipo.Key)) - tipo.Sum(l => bases[l.Indice]);
                if (diferencia != 0)
                {
                    bases[tipo.OrderByDescending(l => Math.Abs(l.Importe)).First().Indice] += diferencia;
                }
            }
            return bases;
        }

        /// <summary>El precio que deja esa base después del pronto pago del plazo (que la API resta siempre).</summary>
        public static decimal Precio(decimal baseImponible, decimal descuentoPP)
            => descuentoPP <= 0 || descuentoPP >= 1 ? baseImponible : Math.Round(baseImponible / (1 - descuentoPP), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Los datos de la ventana que hacen falta para saber si se puede comprobar la factura.</summary>
    public class DatosFacturaProveedor
    {
        public PedidoCompraWrapper Pedido { get; set; }
        public string NumeroFactura { get; set; }
        public DateTime? Fecha { get; set; }
        public decimal PorcentajeIrpf { get; set; }
        public bool PagarPorBanco { get; set; }
        public string Banco { get; set; }
        public DateTime? FechaApunte { get; set; }
    }

    /// <summary>Lo que decide la ventana antes de preguntar a la API. PURA.</summary>
    public static class ReglaFacturaProveedor
    {
        public const int LONGITUD_NUMERO = 20;

        /// <summary>Las líneas que entran en la factura: las que tienen importe (las propuestas que se dejan sin él no van).</summary>
        public static List<LineaPedidoCompraWrapper> LineasConImporte(PedidoCompraWrapper pedido)
            => (pedido?.Lineas ?? Enumerable.Empty<LineaPedidoCompraWrapper>()).Where(l => l != null && l.Importe.HasValue && l.Importe != 0).ToList();

        /// <summary>Lo que falta o está mal, todo de una vez (vacía = se puede comprobar).</summary>
        public static List<string> Errores(DatosFacturaProveedor d)
        {
            var errores = new List<string>();
            if (d.Pedido?.Model == null)
            {
                return new List<string> { "Elija el proveedor." };
            }
            string numero = d.NumeroFactura?.Trim();
            if (string.IsNullOrEmpty(numero))
            {
                errores.Add("Escriba el número de la factura del proveedor.");
            }
            else if (numero.Length > LONGITUD_NUMERO)
            {
                errores.Add($"El número de la factura tiene {numero.Length} caracteres y caben {LONGITUD_NUMERO}.");
            }
            if (d.Fecha == null)
            {
                errores.Add("Ponga la fecha de la factura.");
            }
            if (d.PorcentajeIrpf < 0 || d.PorcentajeIrpf >= 100)
            {
                errores.Add("El IRPF tiene que estar entre 0 y 100 (por ejemplo, 15).");
            }
            List<LineaPedidoCompraWrapper> lineas = LineasConImporte(d.Pedido);
            if (!lineas.Any())
            {
                errores.Add("Ponga el importe de al menos una línea.");
            }
            foreach (LineaPedidoCompraWrapper l in lineas)
            {
                string cual = $"Línea de {TextosFacturaProveedor.Euros(l.Importe.Value)}";
                if (string.IsNullOrWhiteSpace(l.Producto))
                {
                    errores.Add($"{cual}: elija la cuenta.");
                }
                else if (l.TieneAvisoCuenta)
                {
                    errores.Add($"{cual}, cuenta {l.Producto}: {l.AvisoCuenta}");
                }
                if (!TieneIvaDelProveedor(d.Pedido.Model.ParametrosIva, l.CodigoIvaProducto))
                {
                    errores.Add($"{cual}: elija el tipo de IVA.");
                }
                if (string.IsNullOrWhiteSpace(l.Texto))
                {
                    errores.Add($"{cual}: escriba el texto.");
                }
            }
            if (d.PagarPorBanco && string.IsNullOrWhiteSpace(d.Banco))
            {
                errores.Add("Elija el banco por el que se ha pagado.");
            }
            if (d.PagarPorBanco && d.FechaApunte == null)
            {
                errores.Add("Ponga la fecha del apunte del banco.");
            }
            return errores;
        }

        private static bool TieneIvaDelProveedor(IEnumerable<ParametrosIvaBase> parametros, string codigo)
            => !string.IsNullOrWhiteSpace(codigo) && (parametros ?? Enumerable.Empty<ParametrosIvaBase>())
                .Any(p => string.Equals(p?.CodigoIvaProducto?.Trim(), codigo.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>El código de IVA del proveedor con ese porcentaje; null si no hay o hay varios (no se elige uno al azar).</summary>
        public static string CodigoIva(IEnumerable<ParametrosIvaBase> parametros, decimal porcentaje)
        {
            List<string> codigos = (parametros ?? Enumerable.Empty<ParametrosIvaBase>()).Where(p => p != null && p.PorcentajeIvaProducto == porcentaje)
                .Select(p => p.CodigoIvaProducto?.Trim()).Where(c => !string.IsNullOrEmpty(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return codigos.Count == 1 ? codigos[0] : null;
        }
    }

    /// <summary>Los textos de la ventana (PUROS, de usted) y las direcciones de la API.</summary>
    public static class TextosFacturaProveedor
    {
        public const string TITULO = "Factura de proveedor";
        public const string HA_CAMBIADO = "Ha cambiado algo desde la comprobación: vuelva a pulsar «Comprobar» y revise el resultado.";
        public const string SOLO_PDF = "Solo se puede adjuntar la factura en PDF.";
        public const string UN_SOLO_PDF = "Arrastre una sola factura cada vez.";
        private static readonly CultureInfo es = CultureInfo.GetCultureInfo("es-ES");

        internal static string Euros(decimal importe) => importe.ToString("C2", es);

        public static string UrlCabecera(string empresa, string proveedor, DateTime fecha)
            => $"{TextosPedidoCompraNuevo.Url(empresa, proveedor)}&fecha={fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
        public static string UrlDocumentos(string empresa, int factura) => $"PedidosCompra/{Uri.EscapeDataString(empresa.Trim())}/Facturas/{factura}/Documentos";

        public static string PedidosSinFacturar(IEnumerable<PedidoSinFacturarCompra> pedidos)
        {
            List<PedidoSinFacturarCompra> lista = (pedidos ?? Enumerable.Empty<PedidoSinFacturarCompra>()).Where(p => p != null).ToList();
            return !lista.Any() ? null
                : "Este proveedor tiene pedidos de compra sin facturar: "
                    + string.Join(", ", lista.Take(5).Select(p => $"{p.Pedido} ({p.Fecha.ToString("dd/MM/yy", es)}, {Euros(p.Total)})"))
                    + (lista.Count > 5 ? $" y {lista.Count - 5} más" : string.Empty)
                    + ". Si la factura es de uno de ellos, hágala desde el pedido con «Crear factura»; aquí se crearía otro pedido.";
        }

        public static string MovimientoElegido(Infrastructure.Models.MovimientoExtractoProveedor m)
            => m == null ? null : $"{m.Fecha.ToString("dd/MM/yy", es)} · {(string.IsNullOrWhiteSpace(m.DocumentoProveedor) ? m.Documento : m.DocumentoProveedor)?.Trim()} · "
                + $"{m.Concepto?.Trim()} · pendiente {Euros(m.ImportePendiente)} (nº de orden {m.Id})";

        /// <summary>Lo que se va a pagar o liquidar, para el resultado de la comprobación.</summary>
        public static string Pago(PagoFacturaCompra p)
        {
            if (p == null)
            {
                return "La factura queda pendiente de pago.";
            }
            string texto = !string.IsNullOrWhiteSpace(p.Mensaje) ? p.Mensaje.Trim()
                : p.Tipo == PagoFacturaCompra.LIQUIDACION ? $"Se liquidan {Euros(p.Importe)} con el movimiento {p.DocumentoMovimiento?.Trim()}."
                : $"Se pagan {Euros(p.Importe)} por {p.NombreBanco?.Trim()}{(p.FechaApunte.HasValue ? " con fecha " + p.FechaApunte.Value.ToString("dd/MM/yy", es) : string.Empty)}.";
            return p.PendienteFactura == 0 || !string.IsNullOrWhiteSpace(p.Mensaje) ? texto : $"{texto} Quedan {Euros(p.PendienteFactura)} pendientes de la factura.";
        }

        public static string LineasSinImporte(int cuantas)
            => cuantas == 0 ? null : cuantas == 1 ? "Hay 1 línea sin importe: no entra en la factura." : $"Hay {cuantas} líneas sin importe: no entran en la factura.";

        public static string Confirmacion(string proveedor, string numero, PrevisualizacionFacturaCompra p, string pdf)
            => $"Se va a contabilizar la factura {numero} del proveedor {proveedor}, de {Euros(p.Total)}, con fecha {p.Fecha.ToString("dd/MM/yy", es)}.\n{Pago(p.Pago)}"
                + (pdf == null ? "\nVa SIN el PDF." : $"\nSe le unirá el PDF «{pdf}».")
                + string.Concat((p.Avisos ?? new List<AvisoFacturaCompra>()).Where(a => a != null).Select(a => $"\nAVISO: {a.Mensaje?.Trim()}"))
                + "\n\n¿Desea contabilizarla?";

        public static string Creada(CrearFacturaCmpResponse r, string numero, bool conPdf, string errorPdf)
            => $"Creada la factura {r.Factura} (la {numero} del proveedor), de {Euros(r.ImporteFactura)}: asiento {r.AsientoFactura}, pedido {r.Pedido}."
                + (r.AsientoPago > 0 ? $"\nPago contabilizado en el asiento {r.AsientoPago}." : r.Pago != null ? $"\n{Pago(r.Pago)}" : string.Empty)
                + (errorPdf != null ? $"\n\nLa factura ESTÁ CREADA, pero no se le ha unido el PDF: {errorPdf}\nNo la vuelva a contabilizar: use «Reintentar» en esta ventana."
                    : conPdf ? "\nEl PDF ha quedado unido a la factura y a su asiento." : string.Empty);

        public static string YaRegistrada(int factura) => $"Esta factura ya estaba registrada (factura {factura}): no se ha creado nada.";
        public static string PreguntaUnirPdf(int factura) => $"Esta factura ya está registrada (factura {factura}): no se puede volver a contabilizar.\n\n¿Desea unirle el PDF?";
        public static string SinRespuesta(string motivo) => $"No se sabe si la factura se ha creado, porque no ha llegado la respuesta del servidor ({motivo}).\n" +
            "Pulse «Comprobar» antes de repetir: si está creada, dirá que ya está registrada.";
        public static string Reparta(ImportePorTipoIvaCompra t, int lineas)
            => $"Reparta {Euros(t.BaseImponible)} de base al {ReglaImputacionCompra.TextoPorcentaje(t.PorcentajeIva)} entre sus {lineas} líneas.";
        public static string EsDeOtraLinea(ImportePorTipoIvaCompra t)
            => $"La base de {Euros(t.BaseImponible)} al {ReglaImputacionCompra.TextoPorcentaje(t.PorcentajeIva)} va en una línea nueva: complete su cuenta y compruebe el IVA.";
        public static string IvaSinElegir(ImportePorTipoIvaCompra t)
            => $"La factura lleva el IVA al {ReglaImputacionCompra.TextoPorcentaje(t.PorcentajeIva)} y la línea propuesta lleva otro: elija usted el tipo de IVA.";
        public static string IvaCambiado(ImportePorTipoIvaCompra t)
            => $"El IVA de la línea se ha cambiado al {ReglaImputacionCompra.TextoPorcentaje(t.PorcentajeIva)}, el de esta factura: compruebe la cuenta.";
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using ControlesUsuario.Behaviors;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

namespace Nesto.Modulos.PedidoCompra.Models
{
    /// <summary>Nesto#663: un código con el texto que se enseña (tipo de línea, IVA, delegación, forma de venta).</summary>
    public class OpcionCompra : ObservableObject
    {
        public OpcionCompra(string codigo, string texto)
        {
            Codigo = codigo;
            _texto = texto;
        }

        public string Codigo { get; }

        private string _texto;
        /// <summary>Se puede cambiar sin quitar la opción de la lista (quitarla borraría lo elegido en la línea).</summary>
        public string Texto
        {
            get => _texto;
            set => SetProperty(ref _texto, value);
        }

        public override string ToString() => Texto;
    }

    /// <summary>Nesto#663: los tipos de línea por su nombre, en vez de saberse que «2» es una cuenta contable.</summary>
    public static class TiposLineaPedidoCompra
    {
        public static IReadOnlyList<OpcionCompra> Lista { get; } = new List<OpcionCompra>
        {
            new OpcionCompra(Constantes.LineasPedido.TiposLinea.PRODUCTO, "Producto"),
            new OpcionCompra(Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE, "Cuenta contable"),
            new OpcionCompra(Constantes.LineasPedido.TiposLinea.LINEA_TEXTO, "Texto"),
            // No es de las que se eligen a diario, pero hay pedidos que la llevan: sin ella la celda saldría vacía
            new OpcionCompra(Constantes.LineasPedido.TiposLinea.INMOVILIZADO, "Inmovilizado")
        };
    }

    /// <summary>Nesto#663: una línea de la propuesta de la API (LineaPropuestaFacturaDTO, NestoAPI#931).</summary>
    public class LineaPropuestaCompra
    {
        public string TipoLinea { get; set; }
        public string Cuenta { get; set; }
        public string Texto { get; set; }
        public string CodigoIva { get; set; }
        public string Delegacion { get; set; }
        public string FormaVenta { get; set; }
        public string Departamento { get; set; }
        public string CentroCoste { get; set; }
        /// <summary>La base de esa línea en la factura de la que sale (orientativa).</summary>
        public decimal BaseImponibleAnterior { get; set; }
    }

    /// <summary>Nesto#663: la propuesta sacada de la última factura del proveedor (PropuestaFacturaProveedorDTO).</summary>
    public class PropuestaFacturaCompra
    {
        public string DeLaFactura { get; set; }
        public List<LineaPropuestaCompra> Lineas { get; set; } = new List<LineaPropuestaCompra>();
        public bool AnterioresCoinciden { get; set; }
        public List<string> Diferencias { get; set; } = new List<string>();
        public string Mensaje { get; set; }
    }

    /// <summary>Nesto#663: lo que se usa de cada factura anterior: los códigos de sus líneas, para ofrecerlos.</summary>
    public class FacturaAnteriorCompra
    {
        public List<LineaPropuestaCompra> Lineas { get; set; } = new List<LineaPropuestaCompra>();
    }

    /// <summary>Nesto#663: GET api/PedidosCompra/{empresa}/Proveedores/{proveedor}/FacturasAnteriores (NestoAPI#931).</summary>
    public class FacturasAnterioresCompra
    {
        public List<FacturaAnteriorCompra> Facturas { get; set; } = new List<FacturaAnteriorCompra>();
        public PropuestaFacturaCompra Propuesta { get; set; }
        /// <summary>Nesto#660: los pedidos del proveedor con líneas sin facturar (la factura puede ser de uno de ellos).</summary>
        public List<PedidoSinFacturarCompra> PedidosSinFacturar { get; set; } = new List<PedidoSinFacturarCompra>();
    }

    public class PedidoSinFacturarCompra
    {
        public int Pedido { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Total { get; set; }
    }

    /// <summary>Nesto#663: no se han podido leer las facturas anteriores, con el mensaje de usted que hay que enseñar.</summary>
    public class FacturasAnterioresCompraException : Exception
    {
        public FacturasAnterioresCompraException(string mensaje) : base(mensaje) { }
    }

    /// <summary>
    /// Nesto#663 (épica Nesto#660): lo que decide la pantalla sobre la cuenta, el IVA y la imputación (delegación, forma de venta,
    /// departamento y centro de coste) de una línea de cuenta. PURO.
    /// </summary>
    public static class ReglaImputacionCompra
    {
        public const int LONGITUD_CODIGO = 3;
        public const int LONGITUD_TEXTO = 50;

        /// <summary>Las líneas que llevan imputación: cuenta contable e inmovilizado.</summary>
        public static bool EsDeCuenta(string tipoLinea) =>
            tipoLinea?.Trim() is Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE or Constantes.LineasPedido.TiposLinea.INMOVILIZADO;

        /// <summary>Un código tal como se guarda: sin espacios y como mucho 3 caracteres; null si está vacío (nunca "", que la API guardaría tal cual).</summary>
        public static string Codigo(string codigo)
        {
            string limpio = codigo?.Trim();
            return string.IsNullOrEmpty(limpio) ? null : limpio.Length > LONGITUD_CODIGO ? limpio.Substring(0, LONGITUD_CODIGO) : limpio;
        }

        /// <summary>«629.1» → «62900001»; lo que no es una cuenta se queda como se ha escrito.</summary>
        public static string Cuenta(string escrita) =>
            CuentaContableHelper.TryExpandirCuenta(escrita, out string expandida) ? expandida : escrita?.Trim();

        /// <summary>
        /// Al pasar una línea a cuenta contable, ¿lo que había escrito era ya una cuenta? Solo si tiene las ocho cifras o el punto: una
        /// referencia de producto como «39322» también se podría rellenar con ceros y no lo es.
        /// </summary>
        public static bool PareceCuenta(string escrita) =>
            !string.IsNullOrWhiteSpace(escrita) && (CuentaContableHelper.EsCuentaValida(escrita)
                || (escrita.Contains('.') && CuentaContableHelper.EsCuentaValida(Cuenta(escrita))));

        /// <summary>
        /// La lista de IVA del proveedor con su porcentaje, más los códigos que ya llevan las líneas y no están en ella (sin ellos la celda
        /// saldría vacía, como si la línea no tuviera IVA).
        /// </summary>
        public static List<OpcionCompra> TiposIva(IEnumerable<ParametrosIvaBase> parametros, IEnumerable<string> codigosDeLasLineas)
        {
            List<OpcionCompra> lista = (parametros ?? Enumerable.Empty<ParametrosIvaBase>())
                .Where(p => !string.IsNullOrWhiteSpace(p?.CodigoIvaProducto))
                .GroupBy(p => p.CodigoIvaProducto.Trim(), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.First().PorcentajeIvaProducto).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new OpcionCompra(g.Key, $"{g.Key} ({TextoPorcentaje(g.First().PorcentajeIvaProducto)})"))
                .ToList();
            foreach (string codigo in (codigosDeLasLineas ?? Enumerable.Empty<string>()).Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!lista.Any(o => string.Equals(o.Codigo, codigo, StringComparison.OrdinalIgnoreCase)))
                {
                    lista.Add(new OpcionCompra(codigo, $"{codigo} (no es de este proveedor)"));
                }
            }
            return lista;
        }

        internal static string TextoPorcentaje(decimal tantoPorUno) => (tantoPorUno * 100).ToString("0.##", CultureInfo.GetCultureInfo("es-ES")) + " %";

        /// <summary>
        /// Lo que la última factura propone para una línea con esa cuenta. Si la factura lleva esa cuenta, sus datos; si no, solo la imputación.
        /// Cada dato se propone únicamente si todas las líneas que se miran llevan el mismo: con dos distintos no se elige uno al azar. Sin
        /// cuenta escrita, la de la factura si solo lleva una línea. Null si no hay nada que proponer.
        /// </summary>
        public static LineaPropuestaCompra Para(PropuestaFacturaCompra propuesta, string cuenta)
        {
            List<LineaPropuestaCompra> lineas = propuesta?.Lineas?.Where(l => l != null).ToList();
            if (lineas == null || !lineas.Any())
            {
                return null;
            }
            cuenta = cuenta?.Trim();
            if (string.IsNullOrEmpty(cuenta))
            {
                if (lineas.Count != 1)
                {
                    return null;
                }
                cuenta = lineas[0].Cuenta?.Trim();
            }
            List<LineaPropuestaCompra> deLaCuenta = lineas.Where(l => l.Cuenta?.Trim() == cuenta).ToList();
            bool mismaCuenta = deLaCuenta.Any();
            List<LineaPropuestaCompra> miradas = mismaCuenta ? deLaCuenta : lineas;
            var resultado = new LineaPropuestaCompra
            {
                Cuenta = cuenta,
                Texto = mismaCuenta ? Comun(miradas, l => l.Texto) : null,
                CodigoIva = mismaCuenta ? Comun(miradas, l => l.CodigoIva) : null,
                Delegacion = Comun(miradas, l => l.Delegacion),
                FormaVenta = Comun(miradas, l => l.FormaVenta),
                Departamento = Comun(miradas, l => l.Departamento),
                CentroCoste = Comun(miradas, l => l.CentroCoste),
                BaseImponibleAnterior = mismaCuenta ? miradas.Sum(l => l.BaseImponibleAnterior) : 0
            };
            return mismaCuenta || (resultado.Delegacion ?? resultado.FormaVenta ?? resultado.Departamento ?? resultado.CentroCoste) != null ? resultado : null;
        }

        private static string Comun(IEnumerable<LineaPropuestaCompra> lineas, Func<LineaPropuestaCompra, string> dato)
        {
            List<string> valores = lineas.Select(l => dato(l)?.Trim() ?? string.Empty).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return valores.Count == 1 && valores[0] != string.Empty ? valores[0] : null;
        }

        private static bool SinImputacion(LineaPedidoCompraDTO l) =>
            string.IsNullOrWhiteSpace(l.Delegacion) && string.IsNullOrWhiteSpace(l.FormaVenta)
            && string.IsNullOrWhiteSpace(l.Departamento) && string.IsNullOrWhiteSpace(l.CentroCoste);

        /// <summary>
        /// Las líneas de cuenta ya guardadas de las que no se sabe la delegación: el GET del pedido (29/12/26) no manda ninguno de los cuatro
        /// datos, y el PUT …/Cambios los escribe con lo que recibe (vacío = ALG y VAR, y sin departamento ni centro de coste).
        /// </summary>
        public static List<LineaPedidoCompraDTO> SinImputacionConocida(PedidoCompraDTO pedido) =>
            (pedido?.Lineas ?? new List<LineaPedidoCompraDTO>())
                .Where(l => l != null && l.Id > 0 && EsDeCuenta(l.TipoLinea) && string.IsNullOrWhiteSpace(l.Delegacion)
                    && TextosGuardarPedidoCompra.MotivoLineaNoModificable(l.Estado) == null)
                .ToList();

        /// <summary>
        /// Tras guardar y releer el pedido, pone en las líneas de cuenta que vienen sin imputación la que se acaba de guardar (si no, se vería
        /// vacía y el siguiente guardado la borraría). Por su número de línea; las recién creadas, por orden entre las iguales. Lo que mande
        /// la API gana siempre. Con <paramref name="acabaDeGuardarse"/>, las que iban vacías ya se sabe cómo han quedado: ALG y VAR.
        /// </summary>
        public static void ConservarGuardada(PedidoCompraDTO guardado, PedidoCompraDTO releido, bool acabaDeGuardarse)
        {
            List<LineaPedidoCompraDTO> origen = (guardado?.Lineas ?? new List<LineaPedidoCompraDTO>())
                .Where(l => l != null && EsDeCuenta(l.TipoLinea)).ToList();
            foreach (LineaPedidoCompraDTO destino in (releido?.Lineas ?? new List<LineaPedidoCompraDTO>()).Where(l => l != null && EsDeCuenta(l.TipoLinea)))
            {
                LineaPedidoCompraDTO igual = origen.FirstOrDefault(o => o.Id > 0 && o.Id == destino.Id)
                    ?? origen.FirstOrDefault(o => o.Id <= 0 && o.Producto?.Trim() == destino.Producto?.Trim() && TextoGuardado(o) == TextoGuardado(destino)
                        && o.Cantidad == destino.Cantidad && o.PrecioUnitario == destino.PrecioUnitario);
                if (igual == null)
                {
                    continue;
                }
                _ = origen.Remove(igual);
                bool seHaEscrito = acabaDeGuardarse && TextosGuardarPedidoCompra.MotivoLineaNoModificable(destino.Estado) == null;
                if (!SinImputacion(destino) || (SinImputacion(igual) && !seHaEscrito))
                {
                    continue;
                }
                // La API pone ALG y VAR si no se le dice otra cosa (ToCabPedidoCmp)
                destino.Delegacion = igual.Delegacion ?? Constantes.Empresas.DELEGACION_DEFECTO;
                destino.FormaVenta = igual.FormaVenta ?? Constantes.Empresas.FORMA_VENTA_DEFECTO;
                destino.Departamento = igual.Departamento;
                destino.CentroCoste = igual.CentroCoste;
            }
        }

        private static string TextoGuardado(LineaPedidoCompraDTO l) => Recortar(l.Texto) ?? string.Empty;

        /// <summary>El texto como cabe en la línea (50 caracteres).</summary>
        public static string Recortar(string texto)
        {
            string limpio = texto?.Trim();
            return string.IsNullOrEmpty(limpio) ? null : limpio.Length > LONGITUD_TEXTO ? limpio.Substring(0, LONGITUD_TEXTO).Trim() : limpio;
        }
    }

    /// <summary>Nesto#663: los textos (de usted) y la dirección de la API. PURO.</summary>
    public static class TextosImputacionCompra
    {
        public const string MENSAJE_SIN_API = "El servidor todavía no sabe buscar las facturas anteriores de un proveedor.";
        public const string SIN_PROPUESTA = "No hay nada que proponer de la última factura de este proveedor.";
        public const string CUENTA_SIN_COMPROBAR = "No se ha podido comprobar la cuenta en el plan de cuentas.";

        public static string Url(string empresa, string proveedor) =>
            $"PedidosCompra/{Uri.EscapeDataString((empresa ?? string.Empty).Trim())}/Proveedores/{Uri.EscapeDataString((proveedor ?? string.Empty).Trim())}/FacturasAnteriores";

        public static string CuentaMalEscrita(string cuenta) =>
            $"«{cuenta}» no es una cuenta contable: escriba sus ocho cifras o la forma corta (629.1).";

        /// <summary>El mensaje de un error al leer las facturas anteriores (el 403 viene como texto suelto).</summary>
        public static string MensajeError(HttpStatusCode estado, string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.IndexOf("No HTTP resource", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return estado == HttpStatusCode.NotFound ? MENSAJE_SIN_API : $"El servidor ha contestado con un error ({(int)estado}).";
            }
            try
            {
                if (JToken.Parse(json) is JValue { Type: JTokenType.String } texto)
                {
                    return texto.ToString();
                }
            }
            catch (JsonException)
            {
                // No es JSON: lo lee el helper común
            }
            return HttpErrorHelper.ParsearErrorHttp(json);
        }

        /// <summary>Lo que se dice de la propuesta: de qué factura sale y en qué no coinciden las anteriores.</summary>
        public static string Propuesta(PropuestaFacturaCompra propuesta)
        {
            if (propuesta == null)
            {
                return SIN_PROPUESTA;
            }
            string mensaje = string.IsNullOrWhiteSpace(propuesta.Mensaje) ? SIN_PROPUESTA : propuesta.Mensaje.Trim();
            return propuesta.Diferencias != null && propuesta.Diferencias.Any() ? $"{mensaje}\n· {string.Join("\n· ", propuesta.Diferencias)}" : mensaje;
        }

        /// <summary>Por qué no se puede usar la propuesta en esta línea: no hay, o la factura lleva varias cuentas y hay que decir cuál.</summary>
        public static string MotivoSinPropuesta(PropuestaFacturaCompra propuesta, string cuenta)
        {
            List<string> cuentas = propuesta?.Lineas?.Where(l => !string.IsNullOrWhiteSpace(l?.Cuenta)).Select(l => l.Cuenta.Trim()).Distinct().ToList() ?? new List<string>();
            return string.IsNullOrWhiteSpace(cuenta) && cuentas.Any()
                ? $"La última factura lleva varias líneas ({string.Join(", ", cuentas)}): escriba la cuenta de esta línea y vuelva a pulsar."
                : string.IsNullOrWhiteSpace(propuesta?.Mensaje) ? SIN_PROPUESTA : propuesta.Mensaje.Trim();
        }

        /// <summary>El aviso que se añade a la pregunta de guardar; vacío si se sabe la imputación de todas las líneas de cuenta.</summary>
        public static string AvisoAlGuardar(PedidoCompraDTO pedido)
        {
            List<LineaPedidoCompraDTO> lineas = ReglaImputacionCompra.SinImputacionConocida(pedido);
            if (!lineas.Any())
            {
                return string.Empty;
            }
            return "OJO: el servidor no dice la delegación, la forma de venta, el departamento ni el centro de coste que tenían estas líneas de cuenta. "
                + "Si guarda sin rellenarlos, quedarán así:\n"
                + string.Join("\n", lineas.Select(l => $"· {l.Producto?.Trim()} {l.Texto?.Trim()}: delegación {Constantes.Empresas.DELEGACION_DEFECTO}, "
                    + $"forma de venta {l.FormaVenta?.Trim() ?? Constantes.Empresas.FORMA_VENTA_DEFECTO}, departamento {l.Departamento?.Trim() ?? "vacío"}, "
                    + $"centro de coste {l.CentroCoste?.Trim() ?? "vacío"}."));
        }
    }
}

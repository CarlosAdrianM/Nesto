using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>Unidades de una línea que pasan a regalo de Ganavisiones (reglas GANA-{producto}-… de la tienda).</summary>
    public class RegaloGanavisionTienda
    {
        /// <summary>Posición de la línea en la lista que pasa el importador.</summary>
        public int Indice { get; set; }
        public string Producto { get; set; }
        /// <summary>Unidades de regalo (una por fila en la tienda de Nueva Visión).</summary>
        public int Unidades { get; set; }
        /// <summary>Filas de la regla con valor.</summary>
        public int Filas { get; set; }
        /// <summary>Lo que descontó la tienda por esas unidades (la suma de las filas): lo que valían en la tienda.</summary>
        public decimal ValorSinIva { get; set; }
        public decimal ValorConIva { get; set; }
    }

    /// <summary>
    /// Lo común de las reglas de carrito de la tienda (<see cref="ReglaOfertasYClubTienda"/> y <see cref="ReglaGanavisionesTienda"/>):
    /// redondeo, filas a 0 y cuántas unidades de una línea vale una fila.
    /// </summary>
    internal static class NucleoReglasCarritoTienda
    {
        /// <summary>Tolerancia por unidad al comparar los importes de PrestaShop (PHP) con los de las líneas.</summary>
        internal const decimal TOLERANCIA = 0.01M;

        internal static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

        internal static bool EsValorCero(ReglaCarritoPrestashop r)
            => Redondear(r.ValorConIva) == 0 && Redondear(r.ValorSinIva) == 0;

        internal static string Euros(decimal importe) => Redondear(importe).ToString("0.00", CultureInfo.GetCultureInfo("es-ES"));

        /// <summary>
        /// Cuántas unidades de la línea (a su unit_price, ya con el descuento de la clienta) vale UNA fila, sin IVA o con IVA y 1 céntimo
        /// por unidad (la tienda redondea la fila a céntimos: 2,58 / 3,12 frente a 2,57999 / 3,121788); 0 si no cuadra.
        /// </summary>
        internal static int UnidadesPorAplicacion(LineaProductoTienda linea, ReglaCarritoPrestashop fila)
        {
            if (fila.ValorSinIva > 0 && linea.PrecioSinIva > 0)
            {
                int m = (int)Math.Round(fila.ValorSinIva / linea.PrecioSinIva, 0, MidpointRounding.AwayFromZero);
                if (m >= 1 && Math.Abs(m * linea.PrecioSinIva - fila.ValorSinIva) <= TOLERANCIA * m)
                {
                    return m;
                }
            }
            decimal precioConIva = Redondear(linea.PrecioConIva);
            if (fila.ValorConIva > 0 && precioConIva > 0)
            {
                int m = (int)Math.Round(fila.ValorConIva / precioConIva, 0, MidpointRounding.AwayFromZero);
                if (m >= 1 && Math.Abs(m * precioConIva - fila.ValorConIva) <= TOLERANCIA * m)
                {
                    return m;
                }
            }
            return 0;
        }
    }

    /// <summary>
    /// Regalos de Ganavisiones elegidos en la tienda PrestaShop (módulo nestoganavisiones, Carlos 16/12/26): regla de carrito
    /// <c>GANA-{producto de Nesto exacto}-{10 letras o números}</c>, p. ej. <c>GANA-42932-KNEKHEWOWC</c>, UNA FILA POR UNIDAD REGALADA. La
    /// unidad regalada viene dentro de la cantidad de la línea del producto, a su precio, y la fila trae lo que vale una unidad.
    /// <para>Pura: no lee nada. El producto puede llevar guiones: se lee hasta el ÚLTIMO guion. Sin mirar mayúsculas. Las filas de valor 0
    /// no cuentan. Con un único producto que casa y filas que valen sus unidades (sin IVA o con IVA, 1 céntimo por unidad) y no más que
    /// las de la línea, esas unidades son regalo; si no, no se inventa: se queda en el descuento de la tienda, como antes, con un aviso
    /// «REVISAR GANAVISIÓN: …». Una regla que empieza por GANA- pero no tiene esa forma también deja el aviso (y no se toca).</para>
    /// <para>Nesto no mira los puntos: los valida la API al crear el pedido (ValidadorGanavisiones).</para>
    /// </summary>
    public static class ReglaGanavisionesTienda
    {
        public const string PREFIJO = "GANA-";
        internal const string AVISO = "REVISAR GANAVISIÓN: ";
        /// <summary>El de la plantilla de venta de Nesto (PlantillaVentaState): «NOMBRE (BONIFICADO)» recortado a la columna.</summary>
        public const string SUFIJO_TEXTO = " (BONIFICADO)";
        public const int LONGITUD_TEXTO = 50;

        private static readonly Regex Formato = new(@"^GANA-(.+)-([A-Z0-9]{10})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>El producto de un código GANA-{producto}-{10 letras o números}; null si el código no tiene esa forma.</summary>
        public static string Producto(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo))
            {
                return null;
            }
            Match m = Formato.Match(codigo.Trim());
            if (!m.Success)
            {
                return null;
            }
            string producto = m.Groups[1].Value.Trim();
            return producto.Length == 0 ? null : producto;
        }

        public static bool EsCodigoGanavision(string codigo) => Producto(codigo) != null;

        /// <summary>Empieza por GANA- pero no tiene la forma: no se toca, pero se avisa.</summary>
        public static bool PareceGanavision(string codigo)
            => codigo != null && codigo.Trim().StartsWith(PREFIJO, StringComparison.OrdinalIgnoreCase) && !EsCodigoGanavision(codigo);

        /// <summary>El texto de la línea de regalo, igual que la plantilla de venta: «NOMBRE (BONIFICADO)» y, si pasa de 50, recortado.</summary>
        public static string TextoRegalo(string nombre)
        {
            string texto = (nombre ?? string.Empty).Trim() + SUFIJO_TEXTO;
            return texto.Length > LONGITUD_TEXTO ? texto.Substring(0, LONGITUD_TEXTO) : texto;
        }

        /// <summary>
        /// Decide los regalos de Ganavisiones (los apunta en <paramref name="decision"/> con lo que hay que quitar del descuento) y devuelve
        /// las líneas con las unidades que les QUEDAN (sin las regaladas, y sin las que se quedan en 0) para que las ofertas N+M decidan
        /// sobre ellas: así, en la misma línea, pago + oferta + Ganavisión suman la cantidad original, siempre en ese orden.
        /// </summary>
        internal static List<LineaProductoTienda> Decidir(DecisionOfertasYClubTienda decision, List<LineaProductoTienda> productos, IEnumerable<ReglaCarritoPrestashop> reglas)
        {
            List<ReglaCarritoPrestashop> utiles = (reglas ?? Enumerable.Empty<ReglaCarritoPrestashop>())
                .Where(r => r != null && !NucleoReglasCarritoTienda.EsValorCero(r))
                .ToList();
            foreach (ReglaCarritoPrestashop rara in utiles.Where(r => PareceGanavision(r.Codigo)))
            {
                decision.Avisos.Add($"{AVISO}el pedido trae la regla {rara.Codigo.Trim()} ({NucleoReglasCarritoTienda.Euros(rara.ValorConIva)} € IVA incl.), " +
                    "pero no tiene la forma GANA-{producto}-{10 letras o números} y no se sabe de qué producto es. " +
                    "Se ha importado como antes: revise usted el regalo a mano.");
            }

            foreach (IGrouping<string, ReglaCarritoPrestashop> grupo in utiles
                .Where(r => EsCodigoGanavision(r.Codigo))
                .GroupBy(r => Producto(r.Codigo), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<ReglaCarritoPrestashop> filas = grupo.ToList();
                string motivo = BuscarLinea(productos, grupo.Key, filas, out LineaProductoTienda linea, out int unidades);
                if (motivo != null)
                {
                    decision.Avisos.Add(Aviso(grupo.Key, filas, motivo));
                    continue;
                }
                decision.Ganavisiones.Add(new RegaloGanavisionTienda
                {
                    Indice = linea.Indice,
                    Producto = linea.Producto,
                    Unidades = unidades,
                    Filas = filas.Count,
                    ValorSinIva = filas.Sum(f => f.ValorSinIva),
                    ValorConIva = filas.Sum(f => f.ValorConIva)
                });
                decision.DescuentoSinIva += filas.Sum(f => f.ValorSinIva);
                decision.DescuentoConIva += filas.Sum(f => f.ValorConIva);
            }
            decision.Ganavisiones.Sort((a, b) => a.Indice.CompareTo(b.Indice));

            var restantes = new List<LineaProductoTienda>();
            foreach (LineaProductoTienda l in productos)
            {
                int regaladas = decision.Ganavisiones.Where(g => g.Indice == l.Indice).Sum(g => g.Unidades);
                if (regaladas == 0)
                {
                    restantes.Add(l);
                }
                else if (l.Cantidad - regaladas > 0)
                {
                    restantes.Add(new LineaProductoTienda
                    {
                        Indice = l.Indice,
                        Producto = l.Producto,
                        Cantidad = l.Cantidad - regaladas,
                        PrecioSinIva = l.PrecioSinIva,
                        PrecioConIva = l.PrecioConIva
                    });
                }
            }
            return restantes;
        }

        /// <summary>Null si hay UNA línea del producto y las filas valen unidades enteras de ella sin pasarse; si no, el motivo.</summary>
        private static string BuscarLinea(List<LineaProductoTienda> productos, string producto, List<ReglaCarritoPrestashop> filas,
            out LineaProductoTienda linea, out int unidades)
        {
            linea = null;
            unidades = 0;
            List<LineaProductoTienda> delProducto = productos
                .Where(l => string.Equals(l.Producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (delProducto.Count == 0)
            {
                return $"el producto {producto} no está en el pedido";
            }
            if (delProducto.Count > 1)
            {
                return $"el producto {producto} está en {delProducto.Count} líneas del pedido y no se sabe en cuál va el regalo";
            }
            LineaProductoTienda candidata = delProducto[0];
            int total = 0;
            foreach (ReglaCarritoPrestashop fila in filas)
            {
                int m = NucleoReglasCarritoTienda.UnidadesPorAplicacion(candidata, fila);
                if (m < 1)
                {
                    return $"la tienda ha descontado {NucleoReglasCarritoTienda.Euros(fila.ValorConIva)} € IVA incl. por el regalo " +
                        $"y la unidad vale {NucleoReglasCarritoTienda.Euros(candidata.PrecioConIva)} € IVA incl.";
                }
                total += m;
            }
            if (total > candidata.Cantidad)
            {
                return $"trae {total} unidades de regalo y la línea solo tiene {candidata.Cantidad}";
            }
            linea = candidata;
            unidades = total;
            return null;
        }

        private static string Aviso(string producto, List<ReglaCarritoPrestashop> filas, string motivo)
        {
            string veces = filas.Count == 1 ? "1 vez" : $"{filas.Count} veces";
            return $"{AVISO}el pedido trae el regalo de Ganavisiones del producto {producto} ({veces}, " +
                $"{NucleoReglasCarritoTienda.Euros(filas.Sum(f => f.ValorConIva))} € IVA incl.), pero {motivo}. " +
                "Se ha importado como antes: revise usted el regalo a mano.";
        }
    }
}

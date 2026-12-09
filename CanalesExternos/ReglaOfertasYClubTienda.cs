using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.CanalesExternos
{
    /// <summary>Una línea de producto del pedido de la tienda, tal como la ve <see cref="ReglaOfertasYClubTienda"/>.</summary>
    public class LineaProductoTienda
    {
        /// <summary>Posición de la línea en la lista que pasa el importador (para devolverle qué partir).</summary>
        public int Indice { get; set; }
        public string Producto { get; set; }
        public int Cantidad { get; set; }
        /// <summary><c>unit_price_tax_excl</c> de la fila del pedido.</summary>
        public decimal PrecioSinIva { get; set; }
        /// <summary><c>unit_price_tax_incl</c> de la fila del pedido.</summary>
        public decimal PrecioConIva { get; set; }
    }

    /// <summary>Unidades de una línea que pasan a regalo por una oferta N+M de la tienda.</summary>
    public class RegaloOfertaTienda
    {
        public int Indice { get; set; }
        public string Producto { get; set; }
        /// <summary>Unidades de regalo en total (aplicaciones × M).</summary>
        public int Unidades { get; set; }
        /// <summary>El Id de la oferta en OfertasPermitidas (el de NM-{Id}-…).</summary>
        public int IdOferta { get; set; }
        /// <summary>Cuántas veces la ha aplicado la tienda (filas de la regla).</summary>
        public int Aplicaciones { get; set; }
    }

    /// <summary>La condonación de los portes por el club de clientas.</summary>
    public class CondonacionPortesClub
    {
        /// <summary>«PLATINO» u «ORO».</summary>
        public string Nivel { get; set; }
        /// <summary>1 (Platino, portes gratis) o 0,5 (Oro).</summary>
        public decimal Porcentaje { get; set; }
        public string Codigo { get; set; }
    }

    /// <summary>Lo que dice <see cref="ReglaOfertasYClubTienda"/>: qué partir, qué condonar y qué revisar a mano.</summary>
    public class DecisionOfertasYClubTienda
    {
        public static DecisionOfertasYClubTienda Ninguna => new();

        public List<RegaloOfertaTienda> Regalos { get; } = new();
        /// <summary>Null si no hay nada del club que aplicar.</summary>
        public CondonacionPortesClub Portes { get; set; }
        /// <summary>Lo que hay que quitar de total_discounts (las reglas aplicadas aquí) antes de repartir el resto como siempre.</summary>
        public decimal DescuentoSinIva { get; set; }
        public decimal DescuentoConIva { get; set; }
        /// <summary>Textos para los comentarios del pedido (lo dudoso, que se queda como se importaba antes).</summary>
        public List<string> Avisos { get; } = new();

        public bool HayAlgo => Regalos.Any() || Portes != null || Avisos.Any();
    }

    /// <summary>
    /// NestoAPI#877 y NestoAPI#918 (club Oro y Platino, en vigor el 01/01/2027): dos reglas de carrito nuevas de la tienda PrestaShop.
    /// <list type="bullet">
    /// <item><c>NM-{Id}-xxxxxxxxxxxx</c>: oferta N+M de OfertasPermitidas (Id). La unidad regalada viene dentro de la cantidad de la línea
    /// y el descuento como regla de carrito; una fila por cada aplicación de la oferta (M unidades cada una). Las unidades se pasan a
    /// regalo con la forma de la plantilla de venta (línea de pago y línea de oferta a precio 0 con el mismo número de oferta).</item>
    /// <item><c>CLUBP_xxxxxxxxxxxx</c> (Platino, 100 % de los portes) y <c>CLUBO_xxxxxxxxxxxx</c> (Oro, 50 %): condonación de los portes.</item>
    /// </list>
    /// Pura: no lee nada. Se reconoce por el PREFIJO, sin mirar mayúsculas; cualquier otro código no se toca (sigue el camino de
    /// siempre). Las filas de valor 0 no cuentan. Si no se sabe con seguridad qué hacer, no se inventa: esa regla se queda como se
    /// importaba antes (en el descuento de la tienda) y se devuelve un aviso para que lo revise una persona.
    /// </summary>
    public static class ReglaOfertasYClubTienda
    {
        public const string PREFIJO_CLUB_PLATINO = "CLUBP_";
        public const string PREFIJO_CLUB_ORO = "CLUBO_";
        internal const string AVISO_OFERTA = "REVISAR OFERTA N+M: ";
        internal const string AVISO_CLUB = "REVISAR CLUB: ";
        /// <summary>Tolerancia por unidad al comparar los importes de PrestaShop (PHP) con los de las líneas.</summary>
        internal const decimal TOLERANCIA = 0.01M;

        private static readonly Regex FormatoOferta = new(@"^NM-(\d+)-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>El Id de la oferta de un código NM-{Id}-…; null si el código no tiene esa forma.</summary>
        public static int? IdOferta(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo))
            {
                return null;
            }
            Match m = FormatoOferta.Match(codigo.Trim());
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
        }

        public static bool EsCodigoOferta(string codigo) => IdOferta(codigo).HasValue;

        public static bool EsCodigoClubPlatino(string codigo)
            => codigo != null && codigo.Trim().StartsWith(PREFIJO_CLUB_PLATINO, StringComparison.OrdinalIgnoreCase);

        public static bool EsCodigoClubOro(string codigo)
            => codigo != null && codigo.Trim().StartsWith(PREFIJO_CLUB_ORO, StringComparison.OrdinalIgnoreCase);

        public static bool EsCodigoClub(string codigo) => EsCodigoClubPlatino(codigo) || EsCodigoClubOro(codigo);

        private static bool EsValorCero(ReglaCarritoPrestashop r)
            => Redondear(r.ValorConIva) == 0 && Redondear(r.ValorSinIva) == 0;

        private static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

        public static DecisionOfertasYClubTienda Decidir(IEnumerable<LineaProductoTienda> lineas, IEnumerable<ReglaCarritoPrestashop> reglas,
            decimal portesSinIva, decimal portesConIva)
        {
            List<ReglaCarritoPrestashop> utiles = (reglas ?? Enumerable.Empty<ReglaCarritoPrestashop>())
                .Where(r => r != null && (EsCodigoOferta(r.Codigo) || EsCodigoClub(r.Codigo)) && !EsValorCero(r))
                .ToList();
            DecisionOfertasYClubTienda decision = new();
            if (!utiles.Any())
            {
                return decision;
            }
            List<LineaProductoTienda> productos = (lineas ?? Enumerable.Empty<LineaProductoTienda>()).Where(l => l != null).ToList();
            DecidirOfertas(decision, productos, utiles.Where(r => EsCodigoOferta(r.Codigo)).ToList());
            DecidirClub(decision, utiles.Where(r => EsCodigoClub(r.Codigo)).ToList(), portesSinIva, portesConIva);
            return decision;
        }

        private sealed class Propuesta
        {
            public int IdOferta;
            public List<ReglaCarritoPrestashop> Filas;
            public LineaProductoTienda Linea;
            public int Unidades;
        }

        private static void DecidirOfertas(DecisionOfertasYClubTienda decision, List<LineaProductoTienda> productos, List<ReglaCarritoPrestashop> reglasOferta)
        {
            List<Propuesta> propuestas = new();
            foreach (IGrouping<int, ReglaCarritoPrestashop> grupo in reglasOferta.GroupBy(r => IdOferta(r.Codigo).Value).OrderBy(g => g.Key))
            {
                List<ReglaCarritoPrestashop> filas = grupo.ToList();
                string motivo = BuscarLinea(productos, filas, out LineaProductoTienda linea, out int unidades);
                if (motivo != null)
                {
                    decision.Avisos.Add(AvisoOferta(grupo.Key, filas, motivo));
                    continue;
                }
                propuestas.Add(new Propuesta { IdOferta = grupo.Key, Filas = filas, Linea = linea, Unidades = unidades });
            }

            // Dos ofertas distintas sobre la misma línea: no se sabe repartir, ninguna se aplica.
            foreach (IGrouping<int, Propuesta> mismaLinea in propuestas.GroupBy(p => p.Linea.Indice))
            {
                if (mismaLinea.Count() > 1)
                {
                    string ofertas = string.Join(", ", mismaLinea.Select(p => p.IdOferta));
                    foreach (Propuesta p in mismaLinea)
                    {
                        decision.Avisos.Add(AvisoOferta(p.IdOferta, p.Filas,
                            $"las ofertas {ofertas} caen sobre la misma línea (producto {p.Linea.Producto?.Trim()}) y no se sabe cuántas unidades son de cada una"));
                    }
                    continue;
                }
                Propuesta unica = mismaLinea.Single();
                decision.Regalos.Add(new RegaloOfertaTienda
                {
                    Indice = unica.Linea.Indice,
                    Producto = unica.Linea.Producto,
                    Unidades = unica.Unidades,
                    IdOferta = unica.IdOferta,
                    Aplicaciones = unica.Filas.Count
                });
                decision.DescuentoSinIva += unica.Filas.Sum(f => f.ValorSinIva);
                decision.DescuentoConIva += unica.Filas.Sum(f => f.ValorConIva);
            }
            decision.Regalos.Sort((a, b) => a.Indice.CompareTo(b.Indice));
        }

        /// <summary>Null si hay UNA línea que casa (y sus unidades de regalo); si no, el motivo.</summary>
        private static string BuscarLinea(List<LineaProductoTienda> productos, List<ReglaCarritoPrestashop> filas, out LineaProductoTienda linea, out int unidades)
        {
            linea = null;
            unidades = 0;
            ReglaCarritoPrestashop primera = filas[0];
            if (filas.Any(f => Math.Abs(f.ValorSinIva - primera.ValorSinIva) > TOLERANCIA && Math.Abs(f.ValorConIva - primera.ValorConIva) > TOLERANCIA))
            {
                return "las aplicaciones de la oferta tienen importes distintos (¿se regalan productos distintos?)";
            }
            int aplicaciones = filas.Count;
            var candidatas = new List<(LineaProductoTienda Linea, int Unidades)>();
            foreach (LineaProductoTienda l in productos.Where(l => l.Cantidad >= 2 && l.PrecioSinIva > 0))
            {
                int m = UnidadesPorAplicacion(l, primera);
                if (m >= 1 && m * aplicaciones < l.Cantidad)
                {
                    candidatas.Add((l, m * aplicaciones));
                }
            }
            if (candidatas.Count == 0)
            {
                return "no hay ninguna línea del pedido con cantidad y precio que cuadren con el regalo";
            }
            if (candidatas.Count > 1)
            {
                return $"podría ser de varias líneas (productos {string.Join(", ", candidatas.Select(c => c.Linea.Producto?.Trim()))})";
            }
            linea = candidatas[0].Linea;
            unidades = candidatas[0].Unidades;
            return null;
        }

        /// <summary>M: cuántas unidades de la línea vale UNA aplicación (sin IVA o con IVA, con la tolerancia por unidad); 0 si no cuadra.</summary>
        private static int UnidadesPorAplicacion(LineaProductoTienda linea, ReglaCarritoPrestashop fila)
        {
            if (fila.ValorSinIva > 0)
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

        private static string AvisoOferta(int idOferta, List<ReglaCarritoPrestashop> filas, string motivo)
        {
            string veces = filas.Count == 1 ? "1 vez" : $"{filas.Count} veces";
            return $"{AVISO_OFERTA}el pedido trae la oferta {idOferta} de la tienda ({veces}, {filas.Sum(f => f.ValorConIva).ToString("0.00", CultureInfo.GetCultureInfo("es-ES"))} € IVA incl.), " +
                $"pero {motivo}. Se ha importado como antes: revise usted el regalo a mano.";
        }

        private static void DecidirClub(DecisionOfertasYClubTienda decision, List<ReglaCarritoPrestashop> reglasClub, decimal portesSinIva, decimal portesConIva)
        {
            if (!reglasClub.Any())
            {
                return;
            }
            CultureInfo es = CultureInfo.GetCultureInfo("es-ES");
            if (reglasClub.Count > 1)
            {
                decision.Avisos.Add($"{AVISO_CLUB}el pedido trae {reglasClub.Count} reglas del club ({string.Join(", ", reglasClub.Select(r => r.Codigo.Trim()))}) " +
                    "y solo puede llevar una. Se ha importado como antes: revise usted los portes a mano.");
                return;
            }
            ReglaCarritoPrestashop regla = reglasClub[0];
            bool platino = EsCodigoClubPlatino(regla.Codigo);
            string nivel = platino ? "PLATINO" : "ORO";
            decimal porcentaje = platino ? 1M : 0.5M;
            string motivo = null;
            if (portesSinIva == 0 && portesConIva == 0)
            {
                motivo = "el pedido no lleva portes";
            }
            else
            {
                bool cuadraSinIva = portesSinIva > 0 && Math.Abs(Redondear(regla.ValorSinIva) - Redondear(portesSinIva * porcentaje)) <= TOLERANCIA;
                bool cuadraConIva = portesConIva > 0 && Math.Abs(Redondear(regla.ValorConIva) - Redondear(portesConIva * porcentaje)) <= TOLERANCIA;
                if (!cuadraSinIva && !cuadraConIva)
                {
                    motivo = $"la tienda ha descontado {regla.ValorConIva.ToString("0.00", es)} € IVA incl. y el {porcentaje.ToString("P0", es)} de los portes " +
                        $"({portesConIva.ToString("0.00", es)} € IVA incl.) es {Redondear(portesConIva * porcentaje).ToString("0.00", es)} €";
                }
            }
            if (motivo != null)
            {
                decision.Avisos.Add($"{AVISO_CLUB}el pedido trae la regla del club {nivel} ({regla.Codigo.Trim()}), pero {motivo}. " +
                    "Se ha importado como antes: revise usted los portes a mano.");
                return;
            }
            decision.Portes = new CondonacionPortesClub { Nivel = nivel, Porcentaje = porcentaje, Codigo = regla.Codigo.Trim() };
            decision.DescuentoSinIva += regla.ValorSinIva;
            decision.DescuentoConIva += regla.ValorConIva;
        }

        /// <summary>El texto de la línea de portes con la condonación del club (cabe en los 50 caracteres del texto).</summary>
        public static string TextoPortes(CondonacionPortesClub portes)
            => portes.Porcentaje == 1M ? "GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)" : "GASTOS DE TRANSPORTE - CLUB ORO (50 %)";
    }
}

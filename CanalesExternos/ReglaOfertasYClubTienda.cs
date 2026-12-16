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
        /// <summary>Unidades de regalo en total (la suma de lo que vale cada fila en unidades de la línea).</summary>
        public int Unidades { get; set; }
        /// <summary>El Id de la oferta en OfertasPermitidas (el de OF-{Id}-…).</summary>
        public int IdOferta { get; set; }
        /// <summary>Filas de la regla con valor (una por unidad regalada en la tienda de Nueva Visión).</summary>
        public int Filas { get; set; }
    }

    /// <summary>La condonación de los portes por el club de clientas.</summary>
    public class CondonacionPortesClub
    {
        /// <summary>«PLATINO» u «ORO».</summary>
        public string Nivel { get; set; }
        /// <summary>1 (Platino, portes gratis) o 0,5 (Oro); en un Oro recortado por la tienda (<see cref="Parcial"/>), lo que de verdad descontó.</summary>
        public decimal Porcentaje { get; set; }
        /// <summary>
        /// Carlos 10/12/26: Oro «recortado». En pedidos muy pequeños PrestaShop no puede descontar el 50 % de los portes entero (lo recorta
        /// a lo que queda de productos tras los demás descuentos): se aplica el descuento que de verdad hizo la tienda.
        /// </summary>
        public bool Parcial { get; set; }
        /// <summary>
        /// Contra reembolso con comisión (módulo codfee, 10/12/26): la tienda suma su comisión a los portes DESPUÉS de las reglas de carrito,
        /// así que la línea de portes la lleva dentro y el club solo condona el porte del transportista. El porcentaje es entonces lo que de
        /// verdad se descuenta de la línea entera (porte + comisión).
        /// </summary>
        public bool ConComision { get; set; }
        public string Codigo { get; set; }
    }

    /// <summary>Lo que dice <see cref="ReglaOfertasYClubTienda"/>: qué partir, qué condonar y qué revisar a mano.</summary>
    public class DecisionOfertasYClubTienda
    {
        public static DecisionOfertasYClubTienda Ninguna => new();

        public List<RegaloOfertaTienda> Regalos { get; } = new();
        /// <summary>Regalos de Ganavisiones (GANA-{producto}-…, <see cref="ReglaGanavisionesTienda"/>).</summary>
        public List<RegaloGanavisionTienda> Ganavisiones { get; } = new();
        /// <summary>Null si no hay nada del club que aplicar.</summary>
        public CondonacionPortesClub Portes { get; set; }
        /// <summary>Lo que hay que quitar de total_discounts (las reglas aplicadas aquí) antes de repartir el resto como siempre.</summary>
        public decimal DescuentoSinIva { get; set; }
        public decimal DescuentoConIva { get; set; }
        /// <summary>Textos para los comentarios del pedido (lo dudoso, que se queda como se importaba antes).</summary>
        public List<string> Avisos { get; } = new();

        public bool HayAlgo => Regalos.Any() || Ganavisiones.Any() || Portes != null || Avisos.Any();
    }

    /// <summary>
    /// NestoAPI#877 y NestoAPI#918 (club Oro y Platino, en vigor el 01/01/2027): dos reglas de carrito nuevas de la tienda PrestaShop.
    /// <list type="bullet">
    /// <item><c>OF-{Id}-xxxxxxxxxxxx</c> (la tienda, desde el 14/12/26; antes <c>NM-{Id}-…</c>, que se sigue aceptando): oferta N+M de OfertasPermitidas (Id). La unidad regalada viene dentro de la cantidad de la línea
    /// y el descuento como regla de carrito, UNA FILA POR UNIDAD REGALADA (equipo de la tienda, 09/12/26). Las unidades se pasan a
    /// regalo con la forma de la plantilla de venta (línea de pago y línea de oferta a precio 0 con el mismo número de oferta).</item>
    /// <item><c>CLUBP_xxxxxxxxxxxx</c> (Platino, 100 % de los portes) y <c>CLUBO_xxxxxxxxxxxx</c> (Oro, 50 %): condonación de los portes.</item>
    /// <item><c>GANA-{producto}-xxxxxxxxxx</c> (16/12/26): regalo de Ganavisiones, en su propia regla (<see cref="ReglaGanavisionesTienda"/>). Se decide
    /// ANTES que las ofertas: las N+M deciden sobre las unidades que quedan de cada línea.</item>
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
        internal const decimal TOLERANCIA = NucleoReglasCarritoTienda.TOLERANCIA;

        private static readonly Regex FormatoOferta = new(@"^(?:OF|NM)-(\d+)-", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>El Id de la oferta de un código OF-{Id}-… (o el antiguo NM-{Id}-…); null si el código no tiene esa forma.</summary>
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

        private static bool EsValorCero(ReglaCarritoPrestashop r) => NucleoReglasCarritoTienda.EsValorCero(r);

        private static decimal Redondear(decimal importe) => NucleoReglasCarritoTienda.Redondear(importe);

        public static DecisionOfertasYClubTienda Decidir(IEnumerable<LineaProductoTienda> lineas, IEnumerable<ReglaCarritoPrestashop> reglas,
            decimal portesSinIva, decimal portesConIva, decimal comisionSinIva = 0, decimal comisionConIva = 0)
        {
            List<ReglaCarritoPrestashop> utiles = (reglas ?? Enumerable.Empty<ReglaCarritoPrestashop>())
                .Where(r => r != null && (EsCodigoOferta(r.Codigo) || EsCodigoClub(r.Codigo)
                    || ReglaGanavisionesTienda.EsCodigoGanavision(r.Codigo) || ReglaGanavisionesTienda.PareceGanavision(r.Codigo)) && !EsValorCero(r))
                .ToList();
            DecisionOfertasYClubTienda decision = new();
            if (!utiles.Any())
            {
                return decision;
            }
            List<LineaProductoTienda> productos = (lineas ?? Enumerable.Empty<LineaProductoTienda>()).Where(l => l != null).ToList();
            // Primero los Ganavisiones (el producto va en el código: no hay duda de la línea); las N+M, con las unidades que quedan
            List<LineaProductoTienda> restantes = ReglaGanavisionesTienda.Decidir(decision, productos,
                utiles.Where(r => ReglaGanavisionesTienda.EsCodigoGanavision(r.Codigo) || ReglaGanavisionesTienda.PareceGanavision(r.Codigo)));
            DecidirOfertas(decision, restantes, utiles.Where(r => EsCodigoOferta(r.Codigo)).ToList());
            DecidirClub(decision, utiles.Where(r => EsCodigoClub(r.Codigo)).ToList(), portesSinIva, portesConIva, comisionSinIva, comisionConIva);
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
                    Filas = unica.Filas.Count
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
            // La tienda manda una fila por unidad regalada (equipo de la tienda, 09/12/26), pero se admite una fila de varias: las unidades
            // son la suma, fila a fila, de lo que vale cada una en unidades enteras de la MISMA línea. Si alguna fila no cuadra con esa
            // línea (p. ej. un mezclado de familia, que regala de otra referencia), la línea no es candidata.
            var candidatas = new List<(LineaProductoTienda Linea, int Unidades)>();
            foreach (LineaProductoTienda l in productos.Where(l => l.Cantidad >= 2 && l.PrecioSinIva > 0))
            {
                int total = 0;
                foreach (ReglaCarritoPrestashop fila in filas)
                {
                    int m = UnidadesPorAplicacion(l, fila);
                    if (m < 1)
                    {
                        total = 0;
                        break;
                    }
                    total += m;
                }
                if (total >= 1 && total < l.Cantidad)
                {
                    candidatas.Add((l, total));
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

        private static int UnidadesPorAplicacion(LineaProductoTienda linea, ReglaCarritoPrestashop fila)
            => NucleoReglasCarritoTienda.UnidadesPorAplicacion(linea, fila);

        private static string AvisoOferta(int idOferta, List<ReglaCarritoPrestashop> filas, string motivo)
        {
            string veces = filas.Count == 1 ? "1 vez" : $"{filas.Count} veces";
            return $"{AVISO_OFERTA}el pedido trae la oferta {idOferta} de la tienda ({veces}, {filas.Sum(f => f.ValorConIva).ToString("0.00", CultureInfo.GetCultureInfo("es-ES"))} € IVA incl.), " +
                $"pero {motivo}. Se ha importado como antes: revise usted el regalo a mano.";
        }

        private static void DecidirClub(DecisionOfertasYClubTienda decision, List<ReglaCarritoPrestashop> reglasClub, decimal totalSinIva, decimal totalConIva,
            decimal comisionSinIva, decimal comisionConIva)
        {
            // Lo que el club condona es el porte del transportista: la comisión del contra reembolso, que va dentro de los portes, no cuenta
            bool conComision = (comisionSinIva > 0 || comisionConIva > 0) && totalSinIva > comisionSinIva && totalConIva > comisionConIva;
            decimal portesSinIva = conComision ? totalSinIva - comisionSinIva : totalSinIva;
            decimal portesConIva = conComision ? totalConIva - comisionConIva : totalConIva;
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
                // Carlos 10/12/26: Oro recortado por la tienda (menos del 50 %, nunca más): vale el descuento real
                bool recortado = !platino && !cuadraSinIva && !cuadraConIva
                    && ((portesSinIva > 0 && regla.ValorSinIva > 0 && Redondear(regla.ValorSinIva) < Redondear(portesSinIva * porcentaje))
                        || (portesSinIva <= 0 && portesConIva > 0 && regla.ValorConIva > 0 && Redondear(regla.ValorConIva) < Redondear(portesConIva * porcentaje)));
                if (recortado)
                {
                    decimal real = totalSinIva > 0 ? regla.ValorSinIva / totalSinIva : regla.ValorConIva / totalConIva;
                    decision.Portes = new CondonacionPortesClub { Nivel = nivel, Porcentaje = Math.Round(real, 6, MidpointRounding.AwayFromZero), Codigo = regla.Codigo.Trim(), Parcial = true, ConComision = conComision };
                    decision.DescuentoSinIva += regla.ValorSinIva;
                    decision.DescuentoConIva += regla.ValorConIva;
                    return;
                }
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
            if (conComision)
            {
                // La línea lleva porte + comisión: se descuenta de ella justo lo que descontó la tienda
                decimal real = totalSinIva > 0 ? regla.ValorSinIva / totalSinIva : regla.ValorConIva / totalConIva;
                decision.Portes.Porcentaje = Math.Round(real, 6, MidpointRounding.AwayFromZero);
                decision.Portes.ConComision = true;
            }
            decision.DescuentoSinIva += regla.ValorSinIva;
            decision.DescuentoConIva += regla.ValorConIva;
        }

        /// <summary>
        /// ¿Lo que queda del descuento de la tienda tras restar lo aplicado aquí es solo el redondeo de PHP (1 céntimo por fila aplicada
        /// como mucho, sin y con IVA)? Entonces no hay otro descuento que repartir. Sin nada aplicado, false: el camino de siempre.
        /// </summary>
        public static bool SoloQuedaRedondeo(DecisionOfertasYClubTienda decision, decimal restoSinIva, decimal restoConIva)
        {
            int filas = (decision?.Regalos.Sum(r => r.Filas) ?? 0) + (decision?.Ganavisiones.Sum(g => g.Filas) ?? 0) + (decision?.Portes != null ? 1 : 0);
            if (filas == 0)
            {
                return false;
            }
            decimal tolerancia = TOLERANCIA * filas;
            return Math.Abs(Redondear(restoSinIva)) <= tolerancia && Math.Abs(Redondear(restoConIva)) <= tolerancia;
        }

        /// <summary>El texto de la línea de portes con la condonación del club (cabe en los 50 caracteres del texto).</summary>
        public static string TextoPortes(CondonacionPortesClub portes)
            => portes.ConComision ? $"GASTOS DE TRANSPORTE - CLUB {portes.Nivel} + REEMBOLSO"
                : portes.Porcentaje == 1M ? "GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)"
                : portes.Parcial ? "GASTOS DE TRANSPORTE - CLUB ORO (PARCIAL)" : "GASTOS DE TRANSPORTE - CLUB ORO (50 %)";
    }
}

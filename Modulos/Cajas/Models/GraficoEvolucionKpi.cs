using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    // Calidad: tablero de KPI (NestoAPI#914). El gráfico de la evolución de la fila elegida (Carlos 03/12/26: «Son muy intuitivos y de un
    // solo vistazo se sabe cómo va la cosa»). Aquí solo el cálculo, puro y probado; el control GraficoEvolucionKpi solo pinta.

    /// <summary>Una semana de la serie que se dibuja.</summary>
    public class PuntoSerieKpi
    {
        /// <summary>El lunes de la semana.</summary>
        public DateTime Semana { get; set; }
        /// <summary>Null: la semana no tiene valor y se deja un hueco en la línea (nunca un cero inventado).</summary>
        public decimal? Valor { get; set; }
        /// <summary>POOR, FAIR, GOOD, FANTASTIC, «Provisional» o null (sin nota): la vista elige el color con esto.</summary>
        public string? ClaveColor { get; set; }
        /// <summary>Provisional o en curso: punto hueco y tramo discontinuo; todavía no cuenta.</summary>
        public bool EsProvisional { get; set; }
        /// <summary>El texto del ToolTip: semana, valor formateado y nota.</summary>
        public string? Descripcion { get; set; }
        /// <summary>La mediana del valor de los demás dueños esa semana (null: menos de 2 con valor, no aplica o API anterior).</summary>
        public decimal? MedianaResto { get; set; }
        /// <summary>Cuántos dueños entran en esa mediana.</summary>
        public int DuenosResto { get; set; }
        /// <summary>El ToolTip del punto de la mediana: «Mediana del resto (N): valor».</summary>
        public string? DescripcionMediana { get; set; }
    }

    /// <summary>Lo que se dibuja: las semanas (cerradas y provisionales), la unidad, el sentido y los umbrales vigentes.</summary>
    public class SerieEvolucionKpi
    {
        public List<PuntoSerieKpi> Puntos { get; set; } = new List<PuntoSerieKpi>();
        /// <summary>Porcentaje, Euros o Unidades.</summary>
        public string? Unidad { get; set; }
        /// <summary>MasEsMejor o MenosEsMejor.</summary>
        public string? Sentido { get; set; }
        public UmbralesKpiModel? Umbrales { get; set; }
    }

    /// <summary>Una marca del eje Y. Y va de 0 (abajo) a 1 (arriba).</summary>
    public class MarcaEjeGrafico
    {
        public decimal Valor { get; set; }
        public double Y { get; set; }
        public string Texto { get; set; } = string.Empty;
    }

    /// <summary>Un punto con valor, ya colocado. X e Y van de 0 a 1 (Y = 0 abajo).</summary>
    public class PuntoGraficoKpi
    {
        public int Indice { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public decimal Valor { get; set; }
        public string? ClaveColor { get; set; }
        public bool EsProvisional { get; set; }
        public string? Descripcion { get; set; }
    }

    /// <summary>Un tramo de línea entre dos semanas seguidas con valor. Discontinuo si toca una semana provisional.</summary>
    public class TramoGraficoKpi
    {
        public double X1 { get; set; }
        public double Y1 { get; set; }
        public double X2 { get; set; }
        public double Y2 { get; set; }
        public bool Discontinuo { get; set; }
    }

    /// <summary>Una banda de fondo con el color de una nota, de YDesde a YHasta (0 abajo, 1 arriba).</summary>
    public class BandaGraficoKpi
    {
        public double YDesde { get; set; }
        public double YHasta { get; set; }
        public string ClaveColor { get; set; } = string.Empty;
    }

    /// <summary>La etiqueta del eje X de una semana («24/11»). Visible: si se escribe (con muchas semanas, una de cada tantas).</summary>
    public class EtiquetaEjeXGrafico
    {
        public double X { get; set; }
        public string Texto { get; set; } = string.Empty;
        public bool Visible { get; set; }
    }

    /// <summary>El gráfico ya calculado, en coordenadas normalizadas: el control solo las multiplica por su tamaño.</summary>
    public class GraficoEvolucionCalculado
    {
        public bool HayDatos { get; set; }
        public string? Mensaje { get; set; }
        public decimal Minimo { get; set; }
        public decimal Maximo { get; set; }
        public List<MarcaEjeGrafico> Marcas { get; set; } = new List<MarcaEjeGrafico>();
        public List<PuntoGraficoKpi> Puntos { get; set; } = new List<PuntoGraficoKpi>();
        public List<TramoGraficoKpi> Tramos { get; set; } = new List<TramoGraficoKpi>();
        public List<BandaGraficoKpi> Bandas { get; set; } = new List<BandaGraficoKpi>();
        public List<EtiquetaEjeXGrafico> EtiquetasX { get; set; } = new List<EtiquetaEjeXGrafico>();
        /// <summary>La segunda línea: la mediana del resto de dueños, con sus propios huecos (en Descripcion, su ToolTip).</summary>
        public List<PuntoGraficoKpi> PuntosMediana { get; set; } = new List<PuntoGraficoKpi>();
        public List<TramoGraficoKpi> TramosMediana { get; set; } = new List<TramoGraficoKpi>();
        /// <summary>False si la mediana es null en todas las semanas (o la API no la manda): ni línea ni leyenda.</summary>
        public bool HayMediana => PuntosMediana.Count > 0;
    }

    /// <summary>
    /// La geometría del gráfico de la evolución: orden cronológico (la más antigua a la izquierda, las provisionales detrás), escala del
    /// eje Y «redonda» con aire que incluye los valores y los umbrales, marcas del eje con el formato de la unidad, huecos en las semanas
    /// sin valor, tramos discontinuos hacia lo provisional y bandas de fondo con el color de cada nota según el sentido del indicador.
    /// </summary>
    public static class GeometriaGraficoEvolucion
    {
        public const string MENSAJE_SIN_DATOS = "Todavía no hay semanas suficientes para dibujar la evolución.";
        public const string SENTIDO_MENOS_ES_MEJOR = "MenosEsMejor";
        /// <summary>Con más semanas que esto, las etiquetas del eje X se escriben una de cada tantas (la más nueva, siempre).</summary>
        public const int MAXIMO_ETIQUETAS_X = 7;

        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

        public static GraficoEvolucionCalculado Calcular(SerieEvolucionKpi? serie)
        {
            var resultado = new GraficoEvolucionCalculado();
            List<PuntoSerieKpi> semanas = (serie?.Puntos ?? new List<PuntoSerieKpi>())
                .Where(p => p != null)
                .OrderBy(p => p.Semana)
                .ThenBy(p => p.EsProvisional)
                .ToList();
            List<decimal> valores = semanas.Where(p => p.Valor.HasValue).Select(p => p.Valor!.Value).ToList();
            if (valores.Count == 0)
            {
                resultado.Mensaje = MENSAJE_SIN_DATOS;
                return resultado;
            }
            resultado.HayDatos = true;

            List<decimal> cortes = serie!.Umbrales == null
                ? new List<decimal>()
                : new List<decimal> { serie.Umbrales.CortePoorFair, serie.Umbrales.CorteFairGood, serie.Umbrales.CorteGoodFantastic };

            List<decimal> medianas = semanas.Where(p => p.MedianaResto.HasValue).Select(p => p.MedianaResto!.Value).ToList();
            (decimal minimo, decimal maximo, decimal paso) = Escala(valores.Concat(medianas).Concat(cortes).ToList(), serie.Unidad);
            resultado.Minimo = minimo;
            resultado.Maximo = maximo;
            for (decimal marca = minimo; marca <= maximo + paso / 1000M; marca += paso)
            {
                resultado.Marcas.Add(new MarcaEjeGrafico { Valor = marca, Y = Normalizar(marca, minimo, maximo), Texto = TextoMarca(marca, paso, serie.Unidad) });
            }

            int n = semanas.Count;
            int saltoEtiquetas = (int)Math.Ceiling(n / (double)MAXIMO_ETIQUETAS_X);
            PuntoGraficoKpi? anterior = null;
            PuntoGraficoKpi? anteriorMediana = null;
            for (int i = 0; i < n; i++)
            {
                PuntoSerieKpi semana = semanas[i];
                double x = n == 1 ? 0.5 : i / (double)(n - 1);
                resultado.EtiquetasX.Add(new EtiquetaEjeXGrafico
                {
                    X = x,
                    Texto = semana.Semana.ToString("dd/MM", Espanol),
                    Visible = (n - 1 - i) % saltoEtiquetas == 0
                });
                // La mediana del resto: su propia línea, con sus propios huecos
                if (semana.MedianaResto.HasValue)
                {
                    var puntoMediana = new PuntoGraficoKpi
                    {
                        Indice = i,
                        X = x,
                        Y = Normalizar(semana.MedianaResto.Value, minimo, maximo),
                        Valor = semana.MedianaResto.Value,
                        EsProvisional = semana.EsProvisional,
                        Descripcion = semana.DescripcionMediana
                    };
                    if (anteriorMediana != null)
                    {
                        resultado.TramosMediana.Add(new TramoGraficoKpi
                        {
                            X1 = anteriorMediana.X, Y1 = anteriorMediana.Y, X2 = puntoMediana.X, Y2 = puntoMediana.Y, Discontinuo = true
                        });
                    }
                    resultado.PuntosMediana.Add(puntoMediana);
                    anteriorMediana = puntoMediana;
                }
                else
                {
                    anteriorMediana = null;
                }
                if (!semana.Valor.HasValue)
                {
                    anterior = null; // hueco: la línea no cruza una semana sin valor
                    continue;
                }
                var punto = new PuntoGraficoKpi
                {
                    Indice = i,
                    X = x,
                    Y = Normalizar(semana.Valor.Value, minimo, maximo),
                    Valor = semana.Valor.Value,
                    ClaveColor = semana.ClaveColor,
                    EsProvisional = semana.EsProvisional,
                    Descripcion = semana.Descripcion
                };
                if (anterior != null)
                {
                    resultado.Tramos.Add(new TramoGraficoKpi
                    {
                        X1 = anterior.X, Y1 = anterior.Y, X2 = punto.X, Y2 = punto.Y,
                        Discontinuo = anterior.EsProvisional || punto.EsProvisional
                    });
                }
                resultado.Puntos.Add(punto);
                anterior = punto;
            }

            if (serie.Umbrales != null)
            {
                resultado.Bandas = Bandas(serie.Umbrales, serie.Sentido, minimo, maximo);
            }
            return resultado;
        }

        /// <summary>
        /// Las bandas de cada nota, recortadas al eje. Más es mejor: por debajo del corte POOR/FAIR, POOR; …; por encima del GOOD/FANTASTIC,
        /// FANTASTIC. Menos es mejor: al revés (lo bueno, abajo). Sin sentido, se deduce del orden de los cortes.
        /// </summary>
        internal static List<BandaGraficoKpi> Bandas(UmbralesKpiModel umbrales, string? sentido, decimal minimo, decimal maximo)
        {
            bool menosEsMejor = string.IsNullOrWhiteSpace(sentido)
                ? umbrales.CortePoorFair > umbrales.CorteGoodFantastic
                : string.Equals(sentido.Trim(), SENTIDO_MENOS_ES_MEJOR, StringComparison.OrdinalIgnoreCase);
            // De abajo arriba: los límites y la nota de cada tramo
            decimal[] limites;
            string[] notas;
            if (menosEsMejor)
            {
                limites = new[] { umbrales.CorteGoodFantastic, umbrales.CorteFairGood, umbrales.CortePoorFair };
                notas = new[] { ReglasTableroKpi.NOTA_FANTASTIC, ReglasTableroKpi.NOTA_GOOD, ReglasTableroKpi.NOTA_FAIR, ReglasTableroKpi.NOTA_POOR };
            }
            else
            {
                limites = new[] { umbrales.CortePoorFair, umbrales.CorteFairGood, umbrales.CorteGoodFantastic };
                notas = new[] { ReglasTableroKpi.NOTA_POOR, ReglasTableroKpi.NOTA_FAIR, ReglasTableroKpi.NOTA_GOOD, ReglasTableroKpi.NOTA_FANTASTIC };
            }
            var bandas = new List<BandaGraficoKpi>();
            decimal desde = minimo;
            for (int i = 0; i < notas.Length; i++)
            {
                decimal hasta = i < limites.Length ? Math.Min(Math.Max(limites[i], desde), maximo) : maximo;
                if (hasta > desde)
                {
                    bandas.Add(new BandaGraficoKpi { YDesde = Normalizar(desde, minimo, maximo), YHasta = Normalizar(hasta, minimo, maximo), ClaveColor = notas[i] });
                }
                desde = Math.Max(desde, hasta);
            }
            return bandas;
        }

        /// <summary>
        /// Mínimo, máximo y paso del eje Y: redondos, con algo de aire, incluyendo todo lo que se pinta. Con todos los valores iguales, un
        /// margen alrededor (nunca un rango cero). Si los valores no son negativos, el eje no baja de 0; en porcentaje, no pasa de 100.
        /// </summary>
        internal static (decimal Minimo, decimal Maximo, decimal Paso) Escala(IList<decimal> incluidos, string? unidad)
        {
            decimal bajo = incluidos.Min();
            decimal alto = incluidos.Max();
            decimal aire = alto == bajo
                ? (bajo == 0 ? 1M : Math.Abs(bajo) * 0.1M)
                : (alto - bajo) * 0.08M;
            decimal desde = bajo - aire;
            decimal hasta = alto + aire;
            decimal paso = PasoRedondo((hasta - desde) / 3M);
            decimal minimo = Math.Floor(desde / paso) * paso;
            decimal maximo = Math.Ceiling(hasta / paso) * paso;
            if (minimo < 0 && incluidos.All(v => v >= 0))
            {
                minimo = 0;
            }
            if (EsPorcentaje(unidad) && maximo > 100 && incluidos.All(v => v <= 100))
            {
                maximo = 100;
            }
            if (maximo <= minimo)
            {
                maximo = minimo + paso;
            }
            return (minimo, maximo, paso);
        }

        /// <summary>1, 2, 2,5 o 5 por una potencia de 10, el más pequeño que no baja del paso pedido.</summary>
        internal static decimal PasoRedondo(decimal aproximado)
        {
            if (aproximado <= 0)
            {
                return 1M;
            }
            double potencia = Math.Pow(10, Math.Floor(Math.Log10((double)aproximado)));
            decimal magnitud = (decimal)potencia;
            foreach (decimal factor in new[] { 1M, 2M, 2.5M, 5M, 10M })
            {
                if (factor * magnitud >= aproximado)
                {
                    return factor * magnitud;
                }
            }
            return 10M * magnitud;
        }

        /// <summary>La marca con la unidad de la tabla: «80 %», «1.250 €», «12 ud.»; con decimales solo si el paso los necesita.</summary>
        internal static string TextoMarca(decimal valor, decimal paso, string? unidad)
        {
            // Tantos decimales como el paso (2,5 → uno): con «#,##0» la marca de 92,5 se escribía «93 %» y la de 97,5, «98 %»
            int decimales = 0;
            for (decimal resto = Math.Abs(paso); resto != Math.Floor(resto) && decimales < 4; resto *= 10)
            {
                decimales++;
            }
            string numero = valor.ToString(decimales == 0 ? "#,##0" : "#,##0." + new string('0', decimales), Espanol);
            switch (unidad?.Trim())
            {
                case "Porcentaje": return numero + " %";
                case "Euros": return numero + " €";
                case "Unidades": return numero + " ud.";
                default: return numero;
            }
        }

        private static bool EsPorcentaje(string? unidad) => string.Equals(unidad?.Trim(), "Porcentaje", StringComparison.Ordinal);

        private static double Normalizar(decimal valor, decimal minimo, decimal maximo)
            => maximo == minimo ? 0.5 : (double)((valor - minimo) / (maximo - minimo));
    }
}

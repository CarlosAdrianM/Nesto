using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>Cómo repetir un asiento: N veces, cada tantos meses o días.</summary>
    public class PeticionRepetirAsiento
    {
        public int Veces { get; set; } = 1;
        public int Cada { get; set; } = 1;
        /// <summary>True, meses; false, días.</summary>
        public bool EnMeses { get; set; } = true;
        /// <summary>Copia las líneas con el debe y el haber a cero, para rellenarlos después.</summary>
        public bool ImportesVacios { get; set; }
    }

    /// <summary>
    /// Nesto#669: las reglas (puras) de la ventana «Diario contable»: cuándo cuadra un asiento, qué número lleva la línea siguiente, qué hereda de la
    /// anterior, cuánto falta para cuadrar (F9) y cómo se repite un asiento.
    /// </summary>
    public static class ReglasDiario
    {
        public const int MAXIMO_REPETICIONES = 60;
        private const int MAXIMO_MOTIVOS = 3;

        /// <summary>Lo que le falta al asiento: positivo, falta haber; negativo, falta debe; cero, cuadra. Con contrapartida no suman.</summary>
        public static decimal Descuadre(IEnumerable<LineaDiarioItem> lineas, int? asiento)
            => lineas.Where(l => !l.EsBlanco && l.Asiento == asiento).Sum(l => l.ImporteEnElAsiento);

        /// <summary>¿El asiento está terminado? Cuadra y tiene algún importe (uno recién empezado también suma cero).</summary>
        public static bool Terminado(IEnumerable<LineaDiarioItem> lineas, int? asiento)
        {
            List<LineaDiarioItem> suyas = lineas.Where(l => !l.EsBlanco && l.Asiento == asiento).ToList();
            return suyas.Any(l => l.Debe != 0 || l.Haber != 0) && suyas.Sum(l => l.ImporteEnElAsiento) == 0;
        }

        /// <summary>El asiento de la línea que va detrás de <paramref name="anterior"/>: el mismo, o uno nuevo si ese ya cuadra. La primera, el 1.</summary>
        public static int SiguienteAsiento(IReadOnlyCollection<LineaDiarioItem> lineas, LineaDiarioItem? anterior)
        {
            if (anterior?.Asiento == null)
            {
                return UltimoAsiento(lineas) + 1;
            }
            return Terminado(lineas, anterior.Asiento) ? UltimoAsiento(lineas) + 1 : anterior.Asiento.Value;
        }

        /// <summary>
        /// 30/12/26 (diario AplazoCnf): un diario predefinido puede traer líneas de Nesto viejo con el asiento a 0 o vacío, y así no se pueden guardar.
        /// Se numeran como las nuevas, pero además una con contrapartida va siempre sola y la que lleva otra fecha es otro asiento. Solo en
        /// pantalla: la línea no queda modificada (<see cref="LineaDiarioItem.NumeradaAlAbrir"/>).
        /// </summary>
        public static void NumerarLasSinAsiento(IReadOnlyList<LineaDiarioItem> lineas)
        {
            LineaDiarioItem? anterior = null;
            foreach (LineaDiarioItem linea in lineas.Where(l => !l.EsBlanco))
            {
                if (!(linea.Asiento > 0))
                {
                    bool aparte = anterior == null || anterior.Fecha != linea.Fecha || !string.IsNullOrEmpty(linea.Contrapartida) || !string.IsNullOrEmpty(anterior.Contrapartida);
                    linea.NumerarAlAbrir(aparte ? UltimoAsiento(lineas) + 1 : SiguienteAsiento(lineas, anterior));
                }
                anterior = linea;
            }
        }

        /// <summary>Qué le pasa a cada línea marcada con ✗ («Línea 1: …»), para que se vea sin estar en ella. Null si a ninguna.</summary>
        public static string? Motivos(IEnumerable<LineaDiarioItem> lineas)
        {
            List<IGrouping<string, int>> motivos = lineas.Select((l, i) => (Linea: l, Numero: i + 1)).Where(x => x.Linea.TieneErrores)
                .GroupBy(x => x.Linea.MensajeErrores!.Replace(Environment.NewLine, " "), x => x.Numero).ToList(); // lo de un asiento entero está en todas las suyas
            if (motivos.Count == 0)
            {
                return null;
            }
            List<string> textos = motivos.Take(MAXIMO_MOTIVOS).Select(g => $"{(g.Count() == 1 ? "Línea" : "Líneas")} {string.Join(", ", g)}: {g.Key}").ToList();
            int resto = motivos.Skip(MAXIMO_MOTIVOS).Sum(g => g.Count());
            if (resto > 0)
            {
                textos.Add($"… y {resto} más.");
            }
            return string.Join(Environment.NewLine, textos);
        }

        public static int UltimoAsiento(IEnumerable<LineaDiarioItem> lineas)
            => lineas.Where(l => !l.EsBlanco).Select(l => l.Asiento ?? 0).DefaultIfEmpty(0).Max();

        /// <summary>
        /// Prepara una línea nueva con lo de la anterior: fecha, concepto, documento, tipo de cuenta, delegación, departamento, centro de
        /// coste, forma de venta y de pago, vendedor, origen y caja liquidada. Ni la cuenta, ni la contrapartida, ni los importes, ni lo que liquida. La primera
        /// línea del diario lleva la fecha de hoy.
        /// </summary>
        public static void Heredar(LineaDiarioItem nueva, LineaDiarioItem? anterior, int asiento)
        {
            nueva.SinAvisar(() =>
            {
                nueva.Asiento = asiento;
                nueva.TipoApunte = "0";
                if (anterior == null)
                {
                    nueva.Fecha = LineaDiarioItem.Hoy();
                    return;
                }
                nueva.TipoCuenta = anterior.TipoCuenta;
                nueva.Fecha = anterior.Fecha;
                nueva.Concepto = anterior.Concepto;
                nueva.Documento = anterior.Documento;
                nueva.Delegacion = anterior.Delegacion;
                nueva.Departamento = anterior.Departamento;
                nueva.CentroCoste = anterior.CentroCoste;
                nueva.FormaVenta = anterior.FormaVenta;
                nueva.FormaPago = anterior.FormaPago;
                nueva.Vendedor = anterior.Vendedor;
                nueva.Origen = anterior.Origen;
                nueva.CajaLiquidada = anterior.CajaLiquidada;
            });
        }

        /// <summary>F9: pone en el debe o en el haber lo que le falta al asiento. Devuelve por qué no se puede, o null.</summary>
        public static string? Cuadrar(IReadOnlyCollection<LineaDiarioItem> lineas, LineaDiarioItem linea)
        {
            if (!string.IsNullOrEmpty(linea.Contrapartida))
            {
                return "La línea lleva contrapartida: ya cuadra sola.";
            }
            decimal lasDemas = lineas.Where(l => !ReferenceEquals(l, linea) && !l.EsBlanco && l.Asiento == linea.Asiento).Sum(l => l.ImporteEnElAsiento);
            if (lasDemas == 0)
            {
                return $"Al asiento {linea.Asiento} no le falta nada: las demás líneas ya cuadran.";
            }
            if (lasDemas > 0)
            {
                linea.Debe = 0;
                linea.Haber = lasDemas;
            }
            else
            {
                linea.Haber = 0;
                linea.Debe = -lasDemas;
            }
            return null;
        }

        /// <summary>Por qué no se puede repetir así, o null.</summary>
        public static string? MotivoNoRepetir(PeticionRepetirAsiento peticion)
            => peticion.Veces < 1 || peticion.Veces > MAXIMO_REPETICIONES ? $"El número de veces tiene que estar entre 1 y {MAXIMO_REPETICIONES}."
                : peticion.Cada < 1 || peticion.Cada > 366 ? "Indique cada cuántos meses o días (1 o más)."
                : null;

        /// <summary>
        /// Las copias de un asiento. Las fechas (y los vencimientos) se cuentan siempre desde la original: el 31 de enero, cada mes, es 28 de
        /// febrero, 31 de marzo… Una línea sin fecha se copia sin fecha. No se copia lo que liquida: ese movimiento ya lo liquida la original.
        /// </summary>
        public static List<LineaDiarioItem> Repetir(IReadOnlyCollection<LineaDiarioItem> asiento, PeticionRepetirAsiento peticion, int primerAsiento)
        {
            var copias = new List<LineaDiarioItem>();
            for (int vez = 1; vez <= peticion.Veces; vez++)
            {
                int salto = vez * peticion.Cada;
                DateTime? Mover(DateTime? fecha) => peticion.EnMeses ? fecha?.AddMonths(salto) : fecha?.AddDays(salto);
                foreach (LineaDiarioItem original in asiento)
                {
                    LineaDiarioModel copia = original.AModelo(null, null);
                    copia.NumeroOrden = 0;
                    copia.Version = null;
                    copia.Asiento = primerAsiento + vez - 1;
                    copia.Fecha = Mover(original.Fecha);
                    copia.FechaVencimiento = Mover(original.FechaVencimiento);
                    copia.Liquidado = null;
                    if (peticion.ImportesVacios)
                    {
                        copia.Debe = 0;
                        copia.Haber = 0;
                    }
                    var linea = new LineaDiarioItem(copia) { NombreCuenta = original.NombreCuenta, NombreContrapartida = original.NombreContrapartida };
                    linea.Tocar();
                    copias.Add(linea);
                }
            }
            return copias;
        }
    }
}

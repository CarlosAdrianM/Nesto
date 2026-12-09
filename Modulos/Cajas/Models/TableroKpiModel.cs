using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nesto.Modulos.Cajas.Models
{
    // Calidad: tablero de KPI (NestoAPI#914). Lo que devuelve la API (ServicioTablero.cs de NestoAPI), tal cual; solo lectura.

    /// <summary>GET api/Calidad/Tablero?semana=: todos los indicadores de una semana con sus valores por dueño.</summary>
    public class TableroSemanaModel
    {
        public DateTime Semana { get; set; }
        public List<KpiTableroModel> Kpis { get; set; } = new List<KpiTableroModel>();
    }

    public class KpiTableroModel
    {
        public string? Kpi { get; set; }
        public string? Nombre { get; set; }
        /// <summary>Porcentaje, Euros o Unidades.</summary>
        public string? Unidad { get; set; }
        /// <summary>MasEsMejor o MenosEsMejor.</summary>
        public string? Sentido { get; set; }
        /// <summary>False: el indicador todavía no tiene fuente.</summary>
        public bool Disponible { get; set; }
        public bool Cerrada { get; set; }
        public bool EnCurso { get; set; }
        /// <summary>Semana terminada y sin cerrar: los valores llevan NotaProvisional, nunca Nota.</summary>
        public bool Provisional { get; set; }
        public DateTime? DisponibleEl { get; set; }
        public List<ValorTableroModel> Valores { get; set; } = new List<ValorTableroModel>();
        public string? Aviso { get; set; }
    }

    public class ValorTableroModel
    {
        public string? TipoDueno { get; set; }
        public string? Dueno { get; set; }
        public decimal? Valor { get; set; }
        public decimal? Numerador { get; set; }
        public decimal? Denominador { get; set; }
        public string? Detalle { get; set; }
        public string? Nota { get; set; }
        public string? NotaProvisional { get; set; }
    }

    /// <summary>GET api/Calidad/Tablero/{kpi}/Semanas: la evolución de un indicador y un dueño.</summary>
    public class EvolucionKpiModel
    {
        public string? Kpi { get; set; }
        public string? Nombre { get; set; }
        public string? Unidad { get; set; }
        public string? Sentido { get; set; }
        public string? TipoDueno { get; set; }
        public string? Dueno { get; set; }
        public int DiasMaduracion { get; set; }
        public string? PorQueMadura { get; set; }
        public bool Disponible { get; set; }
        /// <summary>Solo las cerradas, de la más nueva a la más antigua.</summary>
        public List<SemanaKpiModel> Semanas { get; set; } = new List<SemanaKpiModel>();
        /// <summary>Las terminadas sin cerrar, de la más antigua a la más nueva.</summary>
        public List<SemanaProvisionalKpiModel> Provisionales { get; set; } = new List<SemanaProvisionalKpiModel>();
        public ValorEnCursoKpiModel? EnCurso { get; set; }
        public DateTime? SemanaActualDisponibleEl { get; set; }
        public UmbralesKpiModel? Umbrales { get; set; }
        public string? Aviso { get; set; }
    }

    public class SemanaKpiModel
    {
        public DateTime Semana { get; set; }
        public decimal? Valor { get; set; }
        public decimal? Numerador { get; set; }
        public decimal? Denominador { get; set; }
        public string? Detalle { get; set; }
        public string? Nota { get; set; }
        public DateTime CalculadoEl { get; set; }
        /// <summary>La mediana del valor de los demás dueños del indicador y tipo de dueño esa semana; null con menos de 2 o una API anterior.</summary>
        public decimal? MedianaResto { get; set; }
        /// <summary>Cuántos dueños entran en esa mediana (0 con una API anterior).</summary>
        public int DuenosResto { get; set; }
    }

    public class SemanaProvisionalKpiModel
    {
        public DateTime Semana { get; set; }
        public decimal? Valor { get; set; }
        public decimal? Numerador { get; set; }
        public decimal? Denominador { get; set; }
        public string? Detalle { get; set; }
        public string? NotaProvisional { get; set; }
        public DateTime CerradaEl { get; set; }
        public DateTime CalculadoEl { get; set; }
        /// <summary>La mediana del valor de los demás dueños del indicador y tipo de dueño esa semana; null con menos de 2 o una API anterior.</summary>
        public decimal? MedianaResto { get; set; }
        /// <summary>Cuántos dueños entran en esa mediana (0 con una API anterior).</summary>
        public int DuenosResto { get; set; }
    }

    public class ValorEnCursoKpiModel
    {
        public DateTime Semana { get; set; }
        public bool EnCurso { get; set; } = true;
        public DateTime HastaDia { get; set; }
        public decimal? Valor { get; set; }
        public decimal? Numerador { get; set; }
        public decimal? Denominador { get; set; }
        public string? Detalle { get; set; }
        public string? NotaProvisional { get; set; }
        public DateTime CalculadoEl { get; set; }
    }

    public class UmbralesKpiModel
    {
        public decimal CortePoorFair { get; set; }
        public decimal CorteFairGood { get; set; }
        public decimal CorteGoodFantastic { get; set; }
        public DateTime VigenteDesde { get; set; }
        public string? Usuario { get; set; }
    }

    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914). Lo que decide la pantalla, puro: quién la ve, cómo se escribe cada valor y cada nota y
    /// qué se dice de una semana. Las reglas de verdad (valores, notas, cuándo se cierra una semana) son de la API.
    /// </summary>
    public static class ReglasTableroKpi
    {
        public const string NOTA_POOR = "POOR";
        public const string NOTA_FAIR = "FAIR";
        public const string NOTA_GOOD = "GOOD";
        public const string NOTA_FANTASTIC = "FANTASTIC";
        /// <summary>La clave de color de lo que no es una nota definitiva (provisional, en curso): se pinta sin color de nota.</summary>
        public const string COLOR_PROVISIONAL = "Provisional";

        public const string SIN_UMBRAL = "sin umbral";
        public const string SIN_VALOR = "sin valor";
        public const string ROTULO_PROVISIONAL = "provisional";
        public const string ROTULO_EN_CURSO = "en curso";
        public const string TEXTO_NO_DISPONIBLE = "Todavía no disponible.";

        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>
        /// Decisión de Carlos (30/11/26): de momento el tablero solo lo ve quien tiene el parámetro Calidad.VerTableroKpi a «1»
        /// (Parametros.EsSi). Sin fila, vacío o cualquier otro valor: no.
        /// </summary>
        public static bool PuedeVerTablero(string? valorParametro) => Parametros.EsSi(valorParametro);

        /// <summary>El lunes de la semana del día.</summary>
        public static DateTime LunesDe(DateTime dia)
        {
            int desdeLunes = ((int)dia.DayOfWeek + 6) % 7;
            return dia.Date.AddDays(-desdeLunes);
        }

        /// <summary>La semana que se enseña al entrar: la pasada (como la API sin «semana»).</summary>
        public static DateTime SemanaPorDefecto(DateTime hoy) => LunesDe(hoy).AddDays(-7);

        /// <summary>Se puede ir a la semana siguiente mientras no se pase de la actual (la API da 400 con una que no ha empezado).</summary>
        public static bool HaySemanaSiguiente(DateTime semana, DateTime hoy) => LunesDe(semana).AddDays(7) <= LunesDe(hoy);

        /// <summary>«Semana del 23/11/2026 al 29/11/2026».</summary>
        public static string TextoSemana(DateTime lunes) => $"Semana del {Dia(lunes)} al {Dia(lunes.AddDays(6))}";

        public static string Dia(DateTime dia) => dia.ToString("dd/MM/yyyy", Espanol);

        /// <summary>«12,3 %», «1.234 €» o «12 ud.» según la unidad; sin valor, «sin valor».</summary>
        public static string Valor(decimal? valor, string? unidad)
        {
            if (!valor.HasValue)
            {
                return SIN_VALOR;
            }
            switch (unidad?.Trim())
            {
                case "Porcentaje": return valor.Value.ToString("#,##0.0", Espanol) + " %";
                case "Euros": return valor.Value.ToString("#,##0", Espanol) + " €";
                case "Unidades": return valor.Value.ToString("#,##0", Espanol) + " ud.";
                default: return valor.Value.ToString("#,##0.##", Espanol);
            }
        }

        /// <summary>
        /// La nota que se escribe, en español (Mal, Regular, Bien o Excelente); sin ella, «sin umbral». Lo provisional o en curso lleva
        /// su rótulo («Bien (provisional)», «sin umbral (en curso)») y nunca se confunde con una nota definitiva.
        /// </summary>
        public static string TextoNota(string? nota, string? notaProvisional, bool provisional, bool enCurso)
        {
            if (provisional || enCurso)
            {
                string rotulo = enCurso ? ROTULO_EN_CURSO : ROTULO_PROVISIONAL;
                string texto = string.IsNullOrWhiteSpace(notaProvisional) ? SIN_UMBRAL : TextoDeNota(notaProvisional);
                return $"{texto} ({rotulo})";
            }
            return string.IsNullOrWhiteSpace(nota) ? SIN_UMBRAL : TextoDeNota(nota);
        }

        /// <summary>
        /// Carlos 09/12/26: las notas se enseñan en español. La API manda la clave (POOR…FANTASTIC, con la que se elige el color) y
        /// aquí se traduce, así que no hace falta ninguna versión mínima de la API. Una clave que no se conoce sale tal cual.
        /// </summary>
        public static string TextoDeNota(string? clave)
        {
            string limpia = clave?.Trim().ToUpperInvariant() ?? string.Empty;
            return limpia switch
            {
                NOTA_POOR => "Mal",
                NOTA_FAIR => "Regular",
                NOTA_GOOD => "Bien",
                NOTA_FANTASTIC => "Excelente",
                _ => clave?.Trim() ?? string.Empty
            };
        }

        /// <summary>La clave con la que la vista elige el color: la nota definitiva, o «Provisional» (sin color de nota), o null.</summary>
        public static string? ColorNota(string? nota, bool provisional, bool enCurso)
        {
            if (provisional || enCurso)
            {
                return COLOR_PROVISIONAL;
            }
            string? limpia = nota?.Trim().ToUpperInvariant();
            return limpia == NOTA_POOR || limpia == NOTA_FAIR || limpia == NOTA_GOOD || limpia == NOTA_FANTASTIC ? limpia : null;
        }

        /// <summary>
        /// Qué se dice de un indicador esa semana, encima de su tabla: sin fuente, su aviso; en curso o provisional, el rótulo y el aviso de la
        /// API; sin cerrar ni valores, «disponible el dd/MM/yyyy» (o el aviso); cerrada, su aviso si lo trae.
        /// </summary>
        public static string? EstadoKpi(KpiTableroModel kpi)
        {
            if (kpi == null)
            {
                return null;
            }
            string? aviso = string.IsNullOrWhiteSpace(kpi.Aviso) ? null : kpi.Aviso!.Trim();
            if (!kpi.Disponible)
            {
                return aviso ?? TEXTO_NO_DISPONIBLE;
            }
            if (kpi.EnCurso)
            {
                return "En curso: lo que va de semana, sin nota definitiva." + (aviso == null ? string.Empty : " " + aviso);
            }
            if (kpi.Provisional)
            {
                return aviso ?? (kpi.DisponibleEl.HasValue
                    ? $"Provisional: puede cambiar hasta el {Dia(kpi.DisponibleEl.Value)}."
                    : "Provisional: puede cambiar.");
            }
            if (!kpi.Cerrada)
            {
                string disponible = kpi.DisponibleEl.HasValue ? $"Disponible el {Dia(kpi.DisponibleEl.Value)}." : "Esta semana aún no está cerrada.";
                return aviso == null ? disponible : disponible + " " + aviso;
            }
            return aviso;
        }

        /// <summary>«Cortes: Mal/Regular 5,0 % · Regular/Bien 3,0 % · Bien/Excelente 1,0 % (vigentes desde el 03/01/2000)».</summary>
        public static string TextoUmbrales(UmbralesKpiModel? umbrales, string? unidad)
        {
            if (umbrales == null)
            {
                return "Sin umbrales aprobados: las semanas salen sin nota.";
            }
            return $"Cortes: Mal/Regular {Valor(umbrales.CortePoorFair, unidad)} · Regular/Bien {Valor(umbrales.CorteFairGood, unidad)} · " +
                $"Bien/Excelente {Valor(umbrales.CorteGoodFantastic, unidad)} (vigentes desde el {Dia(umbrales.VigenteDesde)})";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Una ejecución de un curso subvencionado (Carlos 02/12/26): las horas impartidas en un periodo y la parte proporcional del
    /// presupuesto de ingresos que se reconoció por ellas (GET api/Proyectos/{id}/Ejecuciones).
    /// </summary>
    public class EjecucionProyectoModel
    {
        public int Id { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Horas { get; set; }
        public int? Sesiones { get; set; }
        public decimal Importe { get; set; }
        public string? Documento { get; set; }
        public string? Concepto { get; set; }
        public int? Asiento { get; set; }
        /// <summary>«Contabilizada» (la hizo la API) o «Adoptada» (un apunte hecho a mano que se registró como horas).</summary>
        public string? Origen { get; set; }
        public string? Usuario { get; set; }
        public DateTime? FechaAlta { get; set; }
    }

    /// <summary>GET api/Proyectos/{id}/Ejecuciones: la cabecera del curso con lo ejecutado y la lista de ejecuciones.</summary>
    public class EjecucionesProyectoModel
    {
        public int ProyectoId { get; set; }
        public string? Codigo { get; set; }
        public string? Nombre { get; set; }
        public decimal? PresupuestoIngresos { get; set; }
        public decimal? HorasTotales { get; set; }
        public int? SesionesTotales { get; set; }
        public decimal HorasEjecutadas { get; set; }
        public decimal ImporteReconocido { get; set; }
        public decimal? PorcentajeEjecutado { get; set; }
        public decimal? HorasPendientes { get; set; }
        public decimal? ImportePendiente { get; set; }
        public List<EjecucionProyectoModel> Ejecuciones { get; set; } = new List<EjecucionProyectoModel>();
    }

    /// <summary>Cuerpo de POST api/Proyectos/{id}/Ejecuciones. <see cref="Ensayo"/> va SIEMPRE explícito.</summary>
    public class PeticionEjecucionProyecto
    {
        public DateTime Fecha { get; set; }
        public decimal Horas { get; set; }
        public int? Sesiones { get; set; }
        /// <summary>Vacío: lo propone la API («IMPP0108 21/10/26 4 sesiones (20 horas)»).</summary>
        public string? Concepto { get; set; }
        /// <summary>Vacío: lo propone la API («SUBV_MMAA»).</summary>
        public string? Documento { get; set; }
        public bool Ensayo { get; set; }
        /// <summary>True para contabilizarla aunque la API diga que se parece a otra (409 EJECUCION_REPETIDA).</summary>
        public bool? Confirmar { get; set; }
    }

    /// <summary>Cuerpo de POST api/Proyectos/{id}/Ejecuciones/Adoptar: un apunte de ingreso ya contabilizado a mano pasa a ser horas ejecutadas.</summary>
    public class PeticionAdoptarEjecucion
    {
        public int NumeroOrdenApunte { get; set; }
        public decimal Horas { get; set; }
        public int? Sesiones { get; set; }
    }

    /// <summary>Respuesta de POST api/Proyectos/{id}/Ejecuciones (ensayo o de verdad) y de …/Adoptar.</summary>
    public class ResultadoEjecucionProyectoModel
    {
        public bool Ensayo { get; set; }
        public int ProyectoId { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Horas { get; set; }
        public int? Sesiones { get; set; }
        public decimal HorasAcumuladas { get; set; }
        public decimal? HorasTotales { get; set; }
        public decimal? PorcentajeEjecutado { get; set; }
        /// <summary>Lo que se reconoce en este periodo.</summary>
        public decimal Importe { get; set; }
        public decimal ImporteAcumulado { get; set; }
        public decimal? PresupuestoIngresos { get; set; }
        public decimal? ImportePendiente { get; set; }
        public string? Documento { get; set; }
        public string? Concepto { get; set; }
        public string? CuentaDebe { get; set; }
        public string? CuentaHaber { get; set; }
        public string? Delegacion { get; set; }
        /// <summary>Null en el ensayo.</summary>
        public int? Asiento { get; set; }
        public int? EjecucionId { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string? Mensaje { get; set; }
    }

    /// <summary>
    /// Cursos subvencionados (Carlos 02/12/26): lo que la pantalla decide sola de las horas ejecutadas (puro, con tests). La regla
    /// de tres, las cuentas y el asiento son de la API.
    /// </summary>
    public static class ReglasEjecucionesProyecto
    {
        /// <summary>Hasta este día del mes, la fecha propuesta es el último día del mes anterior (se contabiliza el mes cerrado).</summary>
        public const int ULTIMO_DIA_MES_ANTERIOR = 10;

        private static readonly CultureInfo Espanol = new CultureInfo("es-ES");

        /// <summary>
        /// La fecha que se propone: a primeros de mes (día ≤ 10) se contabiliza el mes que acaba de cerrar, así que el último día del
        /// mes anterior; después, el último día del mes en curso.
        /// </summary>
        public static DateTime FechaPorDefecto(DateTime hoy)
        {
            DateTime primeroDeMes = new DateTime(hoy.Year, hoy.Month, 1);
            return hoy.Day <= ULTIMO_DIA_MES_ANTERIOR ? primeroDeMes.AddDays(-1) : primeroDeMes.AddMonths(1).AddDays(-1);
        }

        /// <summary>«20», «20,5» o «7,25».</summary>
        public static string Horas(decimal horas) => horas.ToString("#,##0.##", Espanol);

        /// <summary>«5,6 %» (un decimal).</summary>
        public static string Porcentaje(decimal porcentaje) => porcentaje.ToString("N1", Espanol) + " %";

        /// <summary>«Ejecutado: 20 de 360 h (5,6 %) · reconocido 2.553,00 € de 45.954,00 €»; vacío sin horas totales.</summary>
        public static string TextoEjecutado(decimal? horasTotales, decimal horasEjecutadas, decimal? porcentaje, decimal importeReconocido,
            decimal? presupuestoIngresos)
        {
            if (!horasTotales.HasValue || horasTotales.Value <= 0)
            {
                return string.Empty;
            }
            decimal pct = porcentaje ?? Math.Round(horasEjecutadas * 100M / horasTotales.Value, 1, MidpointRounding.AwayFromZero);
            string texto = $"Ejecutado: {Horas(horasEjecutadas)} de {Horas(horasTotales.Value)} h ({Porcentaje(pct)}) · reconocido {ReglasPantallaProyectos.Euros(importeReconocido)}";
            return presupuestoIngresos.HasValue ? $"{texto} de {ReglasPantallaProyectos.Euros(presupuestoIngresos.Value)}" : texto;
        }

        /// <summary>Lo que seguro que la API rechaza al contabilizar horas (de usted). Vacío si se puede mandar.</summary>
        public static List<string> MotivosEjecucion(DateTime? fecha, decimal? horas, int? sesiones)
        {
            var motivos = new List<string>();
            if (!fecha.HasValue)
            {
                motivos.Add("Falta la fecha del asiento.");
            }
            motivos.AddRange(MotivosHoras(horas, sesiones));
            return motivos;
        }

        /// <summary>Lo que seguro que la API rechaza al adoptar un apunte (de usted).</summary>
        public static List<string> MotivosAdoptar(int? numeroOrden, decimal? horas, int? sesiones)
        {
            var motivos = new List<string>();
            if (!numeroOrden.HasValue || numeroOrden.Value <= 0)
            {
                motivos.Add("Falta el número de orden del apunte.");
            }
            motivos.AddRange(MotivosHoras(horas, sesiones));
            return motivos;
        }

        private static IEnumerable<string> MotivosHoras(decimal? horas, int? sesiones)
        {
            if (!horas.HasValue || horas.Value <= 0)
            {
                yield return "Las horas tienen que ser más de cero.";
            }
            else if (horas.Value != Math.Round(horas.Value, 2))
            {
                yield return "Las horas pueden tener como mucho dos decimales.";
            }
            if (sesiones.HasValue && sesiones.Value < 0)
            {
                yield return "Las sesiones no pueden ser negativas.";
            }
        }

        /// <summary>Lo que se edita del curso en el alta o la edición (horas y sesiones totales).</summary>
        public static List<string> MotivosHorasTotales(decimal? horasTotales, int? sesionesTotales)
        {
            var motivos = new List<string>();
            if (horasTotales.HasValue && horasTotales.Value <= 0)
            {
                motivos.Add("Las horas totales tienen que ser más de cero (o déjelas vacías).");
            }
            if (sesionesTotales.HasValue && sesionesTotales.Value <= 0)
            {
                motivos.Add("Las sesiones totales tienen que ser más de cero (o déjelas vacías).");
            }
            return motivos;
        }

        /// <summary>«Total: 20 h · 4 sesiones · 2.553,00 €» de la lista de ejecuciones; vacío si no hay ninguna.</summary>
        public static string TextoTotales(IEnumerable<EjecucionProyectoModel>? ejecuciones)
        {
            List<EjecucionProyectoModel> lista = ejecuciones?.Where(e => e != null).ToList() ?? new List<EjecucionProyectoModel>();
            if (lista.Count == 0)
            {
                return "Todavía no hay horas contabilizadas.";
            }
            int sesiones = lista.Sum(e => e.Sesiones ?? 0);
            string textoSesiones = sesiones == 0 ? string.Empty : sesiones == 1 ? " · 1 sesión" : $" · {sesiones} sesiones";
            string cuantas = lista.Count == 1 ? "1 ejecución" : $"{lista.Count} ejecuciones";
            return $"Total ({cuantas}): {Horas(lista.Sum(e => e.Horas))} h{textoSesiones} · {ReglasPantallaProyectos.Euros(lista.Sum(e => e.Importe))}";
        }

        /// <summary>«Pendiente: 340 h · 43.401,00 €»; vacío si la API no lo dice.</summary>
        public static string TextoPendiente(decimal? horasPendientes, decimal? importePendiente)
        {
            var partes = new List<string>();
            if (horasPendientes.HasValue)
            {
                partes.Add($"{Horas(horasPendientes.Value)} h");
            }
            if (importePendiente.HasValue)
            {
                partes.Add(ReglasPantallaProyectos.Euros(importePendiente.Value));
            }
            return partes.Count == 0 ? string.Empty : "Pendiente: " + string.Join(" · ", partes);
        }
    }
}

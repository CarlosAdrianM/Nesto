using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Coste de la profesora en nómina (gemela de NestoAPI#901 corte 2c, Carlos 09/12/26): un curso de la petición. HorasCurso null =
    /// las de las ejecuciones de ese mes.
    /// </summary>
    public class ProyectoCosteProfesoraPedido
    {
        public int ProyectoId { get; set; }
        public decimal? HorasCurso { get; set; }
    }

    /// <summary>
    /// Cuerpo de POST api/Proyectos/{id}/CostesProfesora. <see cref="Ensayo"/> va SIEMPRE explícito (la API, sin él, hace un ensayo).
    /// Las cifras, del «Resumen Nómina» del mes.
    /// </summary>
    public class PeticionCosteProfesora
    {
        public string Empresa { get; set; } = "1";
        /// <summary>Cualquier día del mes de la nómina.</summary>
        public DateTime? Mes { get; set; }
        /// <summary>Null: la de la ficha del proyecto.</summary>
        public string? Profesora { get; set; }
        /// <summary>Null: la de la ficha o la del proyecto.</summary>
        public string? DelegacionProfesora { get; set; }
        /// <summary>«Coste Cargo E».</summary>
        public decimal CosteCargoEmpresa { get; set; }
        /// <summary>«Coste SS Emp».</summary>
        public decimal CosteSSEmpresa { get; set; }
        /// <summary>«Prorrata Mes» (0 si no tiene).</summary>
        public decimal Prorrata { get; set; }
        /// <summary>«Hor. Trabajada».</summary>
        public decimal HorasTrabajadas { get; set; }
        public List<ProyectoCosteProfesoraPedido> Proyectos { get; set; } = new List<ProyectoCosteProfesoraPedido>();
        /// <summary>Elegidos a mano cuando la API no sabe cuál es (409 APUNTES_NOMINA_DUDOSOS); null = el que encuentre la API.</summary>
        public int? NumeroOrdenSueldo { get; set; }
        public int? NumeroOrdenProrrata { get; set; }
        public int? NumeroOrdenSS { get; set; }
        /// <summary>Reemplazar el coste de esa profesora y mes ya imputado al curso (si no, 409 COSTE_YA_IMPUTADO).</summary>
        public bool? Sustituir { get; set; }
        /// <summary>Imputar aunque el apunte ya tenga algo imputado al curso a mano (409 APUNTE_YA_IMPUTADO_AL_PROYECTO).</summary>
        public bool? Confirmar { get; set; }
        public bool Ensayo { get; set; }
    }

    /// <summary>Un apunte de nómina: el elegido, o un candidato del 409 APUNTES_NOMINA_DUDOSOS.</summary>
    public class ApunteNominaModel
    {
        /// <summary>«Sueldo», «Prorrata» o «SS».</summary>
        public string? Parte { get; set; }
        public int NumeroOrden { get; set; }
        public string? Cuenta { get; set; }
        public string? Concepto { get; set; }
        public DateTime Fecha { get; set; }
        public string? Documento { get; set; }
        public string? Delegacion { get; set; }
        public int? Asiento { get; set; }
        public decimal ImporteApunte { get; set; }
        public decimal ImputadoAntes { get; set; }
        /// <summary>Lo que va a los cursos desde este apunte.</summary>
        public decimal Importe { get; set; }
        public decimal PendienteDespues { get; set; }

        /// <summary>«Haberes del Personal (Alcobendas)» · 6.074,82 € · ALC · 26/10/2026.</summary>
        public string Descripcion => $"Nº {NumeroOrden} · {Cuenta?.Trim()} · {Concepto?.Trim()} · {ReglasPantallaProyectos.Euros(ImporteApunte)} · {Delegacion?.Trim()} · {Fecha:dd/MM/yyyy}";
    }

    /// <summary>Lo que va a un curso.</summary>
    public class RepartoCosteProfesoraModel
    {
        public int ProyectoId { get; set; }
        public string? Codigo { get; set; }
        public decimal HorasCurso { get; set; }
        public decimal HorasEjecuciones { get; set; }
        public decimal Importe { get; set; }
        public decimal ImporteSueldo { get; set; }
        public decimal ImporteProrrata { get; set; }
        public decimal ImporteSS { get; set; }
        public bool Sustituye { get; set; }
        public string? Comentario { get; set; }
    }

    /// <summary>Respuesta de POST api/Proyectos/{id}/CostesProfesora (ensayo o de verdad).</summary>
    public class ResultadoCosteProfesoraModel
    {
        public bool Ensayo { get; set; }
        public string? Empresa { get; set; }
        public DateTime Mes { get; set; }
        public string? Profesora { get; set; }
        public string? DelegacionProfesora { get; set; }
        public decimal CosteCargoEmpresa { get; set; }
        public decimal CosteSSEmpresa { get; set; }
        public decimal Prorrata { get; set; }
        public decimal HorasTrabajadas { get; set; }
        public decimal CosteMes { get; set; }
        public decimal Sueldo { get; set; }
        /// <summary>Con 4 decimales.</summary>
        public decimal CosteHora { get; set; }
        public List<ApunteNominaModel> Apuntes { get; set; } = new List<ApunteNominaModel>();
        public List<RepartoCosteProfesoraModel> Proyectos { get; set; } = new List<RepartoCosteProfesoraModel>();
        public decimal Total { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string? Mensaje { get; set; }
    }

    /// <summary>Un coste de profesora ya imputado (dbo.ProyectosCostesProfesora).</summary>
    public class CosteProfesoraModel
    {
        public int Id { get; set; }
        public int ProyectoId { get; set; }
        public DateTime Mes { get; set; }
        public string? Profesora { get; set; }
        public string? DelegacionProfesora { get; set; }
        public decimal CosteCargoEmpresa { get; set; }
        public decimal CosteSSEmpresa { get; set; }
        public decimal Prorrata { get; set; }
        public decimal HorasTrabajadas { get; set; }
        public decimal HorasCurso { get; set; }
        public decimal CosteHora { get; set; }
        public decimal Importe { get; set; }
        public decimal ImporteSueldo { get; set; }
        public decimal ImporteProrrata { get; set; }
        public decimal ImporteSS { get; set; }
        public int? NumeroOrdenSueldo { get; set; }
        public int? NumeroOrdenProrrata { get; set; }
        public int? NumeroOrdenSS { get; set; }
        public string? Usuario { get; set; }
        public DateTime? FechaAlta { get; set; }
    }

    public class HorasMesProyectoModel
    {
        public DateTime Mes { get; set; }
        public decimal Horas { get; set; }
    }

    /// <summary>GET api/Proyectos/{id}/CostesProfesora.</summary>
    public class CostesProfesoraProyectoModel
    {
        public int ProyectoId { get; set; }
        public string? Codigo { get; set; }
        public string? Profesora { get; set; }
        /// <summary>La que se usaría por defecto.</summary>
        public string? DelegacionProfesora { get; set; }
        public decimal? HorasTotales { get; set; }
        public List<CosteProfesoraModel> Costes { get; set; } = new List<CosteProfesoraModel>();
        public List<HorasMesProyectoModel> HorasPorMes { get; set; } = new List<HorasMesProyectoModel>();
        public decimal TotalImputado { get; set; }
    }

    /// <summary>Reglas puras de la pantalla del coste de la profesora (sin servicios ni diálogos).</summary>
    public static class ReglasCosteProfesora
    {
        public const string PARTE_SUELDO = "Sueldo";
        public const string PARTE_PRORRATA = "Prorrata";
        public const string PARTE_SS = "SS";
        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>El mes que se propone: el anterior al de hoy (la nómina se cierra a fin de mes).</summary>
        public static DateTime MesPropuesto(DateTime hoy) => new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-1);

        /// <summary>Las horas de las ejecuciones de ese mes; null si no hay ninguna.</summary>
        public static decimal? HorasDelMes(CostesProfesoraProyectoModel? costes, DateTime? mes)
        {
            if (costes?.HorasPorMes == null || !mes.HasValue)
            {
                return null;
            }
            List<HorasMesProyectoModel> delMes = costes.HorasPorMes
                .Where(h => h != null && h.Mes.Year == mes.Value.Year && h.Mes.Month == mes.Value.Month).ToList();
            return delMes.Count == 0 ? null : delMes.Sum(h => h.Horas);
        }

        /// <summary>El coste de ese mes ya imputado al curso (null si no hay).</summary>
        public static CosteProfesoraModel? CosteDelMes(CostesProfesoraProyectoModel? costes, DateTime? mes, string? profesora)
        {
            if (costes?.Costes == null || !mes.HasValue)
            {
                return null;
            }
            IEnumerable<CosteProfesoraModel> delMes = costes.Costes.Where(c => c != null && c.Mes.Year == mes.Value.Year && c.Mes.Month == mes.Value.Month);
            string? nombre = Limpio(profesora) ?? Limpio(costes.Profesora);
            return nombre == null
                ? delMes.FirstOrDefault()
                : delMes.FirstOrDefault(c => string.Equals(Limpio(c.Profesora), nombre, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Lo que falta o está mal antes de llamar a la API (lo demás lo comprueba ella).</summary>
        public static List<string> Motivos(DateTime? mes, string? profesora, string? profesoraFicha, decimal? costeCargoEmpresa, decimal? costeSS,
            decimal? prorrata, decimal? horasTrabajadas, decimal? horasCurso)
        {
            var motivos = new List<string>();
            if (!mes.HasValue)
            {
                motivos.Add("Falta el mes de la nómina.");
            }
            if (Limpio(profesora) == null && Limpio(profesoraFicha) == null)
            {
                motivos.Add("Falta la profesora (escríbala aquí o en la ficha del proyecto).");
            }
            else if ((Limpio(profesora)?.Length ?? 0) > 50)
            {
                motivos.Add("El nombre de la profesora no puede pasar de 50 caracteres.");
            }
            if (!costeCargoEmpresa.HasValue || costeCargoEmpresa.Value <= 0)
            {
                motivos.Add("Falta el «Coste Cargo E» (mayor que cero).");
            }
            if (!costeSS.HasValue || costeSS.Value < 0)
            {
                motivos.Add("Falta el «Coste SS Emp» (cero o más).");
            }
            else if (costeCargoEmpresa.HasValue && costeSS.Value > costeCargoEmpresa.Value)
            {
                motivos.Add("El «Coste SS Emp» no puede ser mayor que el «Coste Cargo E».");
            }
            if (prorrata.HasValue && prorrata.Value < 0)
            {
                motivos.Add("La prorrata no puede ser negativa (vacía o 0 si no tiene).");
            }
            if (!horasTrabajadas.HasValue || horasTrabajadas.Value <= 0)
            {
                motivos.Add("Faltan las horas trabajadas del mes («Hor. Trabajada», mayor que cero).");
            }
            if (horasCurso.HasValue && horasCurso.Value < 0)
            {
                motivos.Add("Las horas de curso no pueden ser negativas.");
            }
            else if (horasCurso.HasValue && horasTrabajadas.HasValue && horasTrabajadas.Value > 0 && horasCurso.Value > horasTrabajadas.Value)
            {
                motivos.Add("Las horas de curso no pueden ser más que las horas trabajadas del mes.");
            }
            foreach (decimal? cifra in new[] { costeCargoEmpresa, costeSS, prorrata })
            {
                if (cifra.HasValue && decimal.Round(cifra.Value, 2) != cifra.Value)
                {
                    motivos.Add("Las cifras de la nómina van con dos decimales como mucho.");
                    break;
                }
            }
            return motivos;
        }

        /// <summary>«16,8848 €/h · 2.414,53 € del mes / 143 h».</summary>
        public static string TextoCosteHora(ResultadoCosteProfesoraModel? r) => r == null ? string.Empty
            : $"Coste hora: {r.CosteHora.ToString("N4", Espanol)} € ({ReglasPantallaProyectos.Euros(r.CosteMes)} del mes / {r.HorasTrabajadas.ToString("0.##", Espanol)} h)";

        /// <summary>«octubre 2026».</summary>
        public static string TextoMes(DateTime mes) => mes.ToString("MMMM yyyy", Espanol);

        /// <summary>El nombre de la parte para la pantalla.</summary>
        public static string NombreParte(string? parte) => parte?.Trim() switch
        {
            PARTE_SUELDO => "Sueldo (64000000)",
            PARTE_PRORRATA => "Prorrata (64000000)",
            PARTE_SS => "Seguridad Social (64200000)",
            _ => parte?.Trim() ?? string.Empty
        };

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Concesión de un curso subvencionado (gemela de NestoAPI#901 corte 2b, Carlos 03/12/26): un cobro (o devolución, en negativo)
    /// del expediente en la 47080001.
    /// </summary>
    public class CobroConcesionModel
    {
        public DateTime Fecha { get; set; }
        public decimal Importe { get; set; }
        public string? Concepto { get; set; }
        public int? Asiento { get; set; }
    }

    /// <summary>GET api/Proyectos/{id}/Concesion: la concesión registrada (o <see cref="Registrada"/> = false) y cómo va.</summary>
    public class ConcesionProyectoModel
    {
        public int ProyectoId { get; set; }
        public string? Codigo { get; set; }
        public bool Registrada { get; set; }
        public int? Id { get; set; }
        public string? Expediente { get; set; }
        public string? Curso { get; set; }
        public DateTime? Fecha { get; set; }
        public decimal? Importe { get; set; }
        public string? Documento { get; set; }
        public string? Concepto { get; set; }
        public int? Asiento { get; set; }
        /// <summary>«Contabilizada» (la hizo la API) o «Adoptada» (hecha a mano y registrada después).</summary>
        public string? Origen { get; set; }
        public string? Usuario { get; set; }
        public DateTime? FechaAlta { get; set; }
        /// <summary>47080001.</summary>
        public string? CuentaDeuda { get; set; }
        /// <summary>52200000.</summary>
        public string? CuentaSubvencionPendiente { get; set; }
        public decimal? PresupuestoIngresos { get; set; }
        public decimal ImporteReconocido { get; set; }
        public decimal? PendienteEjecutar { get; set; }
        public decimal? Cobrado { get; set; }
        public decimal? PendienteCobrar { get; set; }
        public List<CobroConcesionModel> Cobros { get; set; } = new List<CobroConcesionModel>();
        public List<string> Avisos { get; set; } = new List<string>();
    }

    /// <summary>
    /// Cuerpo de POST api/Proyectos/{id}/Concesion. <see cref="Ensayo"/> va SIEMPRE explícito; lo opcional vacío (null) es «lo que
    /// ya tiene el proyecto» o «lo que propone la API».
    /// </summary>
    public class PeticionConcesionProyecto
    {
        public string? Expediente { get; set; }
        /// <summary>La de la resolución (la del asiento).</summary>
        public DateTime? Fecha { get; set; }
        /// <summary>Null: el presupuesto de ingresos del proyecto.</summary>
        public decimal? Importe { get; set; }
        public decimal? HorasTotales { get; set; }
        public int? SesionesTotales { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        /// <summary>Null: lo propone la API (el producto o el código sin la «I», MPE0210).</summary>
        public string? Curso { get; set; }
        /// <summary>Null: lo propone la API («Subvención MPE0210 2026»).</summary>
        public string? Concepto { get; set; }
        public bool Ensayo { get; set; }
        /// <summary>True para contabilizarla aunque la API diga que hay una hecha a mano (409 CONCESION_A_MANO).</summary>
        public bool? Confirmar { get; set; }
    }

    /// <summary>Cuerpo de POST api/Proyectos/{id}/Concesion/Adoptar: la concesión ya contabilizada a mano, sin contabilizar nada.</summary>
    public class PeticionAdoptarConcesion
    {
        public int NumeroOrdenApunte { get; set; }
        public string? Expediente { get; set; }
    }

    /// <summary>Una línea del asiento de la concesión (en el ensayo, la que se haría).</summary>
    public class LineaAsientoProyectoModel
    {
        public string? Cuenta { get; set; }
        public decimal Debe { get; set; }
        public decimal Haber { get; set; }
        public string? Concepto { get; set; }
        public string? Documento { get; set; }
        public DateTime Fecha { get; set; }
        public string? Delegacion { get; set; }
        public string? FormaVenta { get; set; }
        public string? Diario { get; set; }
    }

    /// <summary>Respuesta de POST api/Proyectos/{id}/Concesion (ensayo o de verdad) y de …/Concesion/Adoptar.</summary>
    public class ResultadoConcesionProyectoModel
    {
        public bool Ensayo { get; set; }
        /// <summary>Ya estaba registrada igual: no se ha escrito ni contabilizado nada.</summary>
        public bool YaRegistrada { get; set; }
        public int ProyectoId { get; set; }
        public string? Codigo { get; set; }
        public string? Expediente { get; set; }
        public string? Curso { get; set; }
        public DateTime Fecha { get; set; }
        public decimal Importe { get; set; }
        public string? Documento { get; set; }
        public string? Concepto { get; set; }
        public string? Delegacion { get; set; }
        public string? CuentaDebe { get; set; }
        public string? CuentaHaber { get; set; }
        public List<LineaAsientoProyectoModel> Lineas { get; set; } = new List<LineaAsientoProyectoModel>();
        /// <summary>El proyecto como queda.</summary>
        public decimal? PresupuestoIngresos { get; set; }
        public decimal? HorasTotales { get; set; }
        public int? SesionesTotales { get; set; }
        public DateTime FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool CambiaProyecto { get; set; }
        public string? Origen { get; set; }
        /// <summary>Null en el ensayo.</summary>
        public int? Asiento { get; set; }
        public int? ConcesionId { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string? Mensaje { get; set; }
    }

    /// <summary>
    /// Concesión de un curso subvencionado (Carlos 03/12/26): lo que la pantalla decide sola (puro, con tests). Las cuentas, el
    /// asiento y las reglas de verdad son de la API.
    /// </summary>
    public static class ReglasConcesionProyecto
    {
        public const string TIPO_CURSO_SUBVENCIONADO = "CursoSEPE";
        public const int LONGITUD_EXPEDIENTE = 10;
        public const int LONGITUD_CONCEPTO = 50;
        public const string CUENTA_DEUDA_POR_DEFECTO = "47080001";
        public const string CUENTA_SUBVENCION_POR_DEFECTO = "52200000";

        private static readonly Regex NumeroOrden = new Regex(@"n[º°o]\.?\s*de\s+orden\s+(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Solo los cursos del SEPE (subvencionados) tienen concesión.</summary>
        public static bool EsCursoSubvencionado(ProyectoModel? proyecto)
            => proyecto != null && string.Equals(proyecto.Tipo?.Trim(), TIPO_CURSO_SUBVENCIONADO, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// El nº de orden del apunte hecho a mano que da la API en el 409 CONCESION_A_MANO («… asiento 1200001 del 15/03/2026, nº de
        /// orden 7000001). …»); null si el mensaje no lo trae.
        /// </summary>
        public static int? NumeroOrdenDelMensaje(string? mensaje)
        {
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                return null;
            }
            Match encontrado = NumeroOrden.Match(mensaje);
            return encontrado.Success && int.TryParse(encontrado.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int numero) && numero > 0
                ? numero
                : null;
        }

        /// <summary>
        /// El nº de orden para «Adoptar la que ya está contabilizada»: el campo NumeroOrdenApunte del cuerpo del 409 si viene (API desde
        /// NestoAPI 078de663); si no, el que se saque del texto del mensaje (API anterior); null si no hay ninguno de los dos.
        /// </summary>
        public static int? NumeroOrdenConcesionAMano(int? delCuerpo, string? mensaje)
            => delCuerpo.HasValue && delCuerpo.Value > 0 ? delCuerpo : NumeroOrdenDelMensaje(mensaje);

        /// <summary>Lo que seguro que la API rechaza al registrar la concesión (de usted). Vacío si se puede mandar.</summary>
        public static List<string> MotivosConcesion(string? expediente, DateTime? fecha, decimal? importe, decimal? presupuestoIngresos,
            decimal? horasTotales, int? sesionesTotales, DateTime? fechaDesde, DateTime? fechaHasta, string? concepto)
        {
            var motivos = new List<string>();
            motivos.AddRange(MotivosExpediente(expediente));
            if (!fecha.HasValue)
            {
                motivos.Add("Falta la fecha de la resolución (la del asiento).");
            }
            decimal? importeFinal = importe ?? presupuestoIngresos;
            if (!importeFinal.HasValue)
            {
                motivos.Add("Falta el importe concedido.");
            }
            else if (importeFinal.Value <= 0 || importeFinal.Value != Math.Round(importeFinal.Value, 2))
            {
                motivos.Add("El importe concedido tiene que ser mayor que cero y con dos decimales como mucho.");
            }
            if (horasTotales.HasValue && (horasTotales.Value <= 0 || horasTotales.Value != Math.Round(horasTotales.Value, 2)))
            {
                motivos.Add("Las horas totales tienen que ser más de cero, con dos decimales como mucho (o déjelas vacías).");
            }
            if (sesionesTotales.HasValue && sesionesTotales.Value <= 0)
            {
                motivos.Add("Las sesiones totales tienen que ser más de cero (o déjelas vacías).");
            }
            if (fechaDesde.HasValue && fechaHasta.HasValue && fechaHasta.Value.Date < fechaDesde.Value.Date)
            {
                motivos.Add("La fecha de fin del curso no puede ser anterior a la de inicio.");
            }
            if (!string.IsNullOrWhiteSpace(concepto) && concepto.Trim().Length > LONGITUD_CONCEPTO)
            {
                motivos.Add($"El concepto tiene como mucho {LONGITUD_CONCEPTO} caracteres.");
            }
            return motivos;
        }

        /// <summary>Lo que seguro que la API rechaza al adoptar una concesión hecha a mano.</summary>
        public static List<string> MotivosAdoptar(int? numeroOrden, string? expediente)
        {
            var motivos = new List<string>();
            if (!numeroOrden.HasValue || numeroOrden.Value <= 0)
            {
                motivos.Add("Falta el número de orden del apunte de la 47080001.");
            }
            motivos.AddRange(MotivosExpediente(expediente));
            return motivos;
        }

        private static IEnumerable<string> MotivosExpediente(string? expediente)
        {
            if (string.IsNullOrWhiteSpace(expediente))
            {
                yield return "Falta el número de expediente (por ejemplo, 2026/9547).";
            }
            else if (expediente.Trim().Length > LONGITUD_EXPEDIENTE)
            {
                yield return $"El expediente tiene como mucho {LONGITUD_EXPEDIENTE} caracteres (por ejemplo, 2026/9547).";
            }
        }

        /// <summary>«Expediente 2026/9547 · curso MPE0210 · resolución del 03/12/2026 · 81.315,00 € · asiento nº 1210001 (Contabilizada)».</summary>
        public static string TextoConcesion(ConcesionProyectoModel? concesion)
        {
            if (concesion == null || !concesion.Registrada)
            {
                return string.Empty;
            }
            var partes = new List<string> { $"Expediente {concesion.Expediente?.Trim()}" };
            if (!string.IsNullOrWhiteSpace(concesion.Curso))
            {
                partes.Add($"curso {concesion.Curso!.Trim()}");
            }
            if (concesion.Fecha.HasValue)
            {
                partes.Add($"resolución del {concesion.Fecha.Value:dd/MM/yyyy}");
            }
            if (concesion.Importe.HasValue)
            {
                partes.Add(ReglasPantallaProyectos.Euros(concesion.Importe.Value));
            }
            string asiento = concesion.Asiento.HasValue ? $"asiento nº {concesion.Asiento.Value}" : "sin asiento";
            partes.Add(string.IsNullOrWhiteSpace(concesion.Origen) ? asiento : $"{asiento} ({concesion.Origen!.Trim().ToLowerInvariant()})");
            return string.Join(" · ", partes);
        }

        /// <summary>«Reconocido 2.553,00 € · pendiente de ejecutar 78.762,00 € (lo que queda en la 52200000)».</summary>
        public static string TextoEjecutar(ConcesionProyectoModel? concesion)
        {
            if (concesion == null || !concesion.Registrada)
            {
                return string.Empty;
            }
            string cuenta = string.IsNullOrWhiteSpace(concesion.CuentaSubvencionPendiente) ? CUENTA_SUBVENCION_POR_DEFECTO : concesion.CuentaSubvencionPendiente!.Trim();
            string texto = $"Reconocido {ReglasPantallaProyectos.Euros(concesion.ImporteReconocido)}";
            return concesion.PendienteEjecutar.HasValue
                ? $"{texto} · pendiente de ejecutar {ReglasPantallaProyectos.Euros(concesion.PendienteEjecutar.Value)} (lo que queda en la {cuenta})"
                : texto;
        }

        /// <summary>«Cobrado 20.328,75 € · pendiente de cobrar 60.986,25 € (lo que queda en la 47080001)».</summary>
        public static string TextoCobrar(ConcesionProyectoModel? concesion)
        {
            if (concesion == null || !concesion.Registrada)
            {
                return string.Empty;
            }
            string cuenta = string.IsNullOrWhiteSpace(concesion.CuentaDeuda) ? CUENTA_DEUDA_POR_DEFECTO : concesion.CuentaDeuda!.Trim();
            string texto = $"Cobrado {ReglasPantallaProyectos.Euros(concesion.Cobrado ?? 0M)}";
            return concesion.PendienteCobrar.HasValue
                ? $"{texto} · pendiente de cobrar {ReglasPantallaProyectos.Euros(concesion.PendienteCobrar.Value)} (lo que queda en la {cuenta})"
                : texto;
        }

        /// <summary>«Presupuesto de ingresos 81.315,00 € · 650 h · 130 sesiones · del 01/01/2027 al 30/06/2027 (cambian los datos del proyecto)».</summary>
        public static string TextoProyectoQueda(ResultadoConcesionProyectoModel? resultado)
        {
            if (resultado == null)
            {
                return string.Empty;
            }
            var partes = new List<string>();
            if (resultado.PresupuestoIngresos.HasValue)
            {
                partes.Add($"Presupuesto de ingresos {ReglasPantallaProyectos.Euros(resultado.PresupuestoIngresos.Value)}");
            }
            partes.Add(resultado.HorasTotales.HasValue ? $"{ReglasEjecucionesProyecto.Horas(resultado.HorasTotales.Value)} h" : "sin horas totales");
            if (resultado.SesionesTotales.HasValue)
            {
                partes.Add(resultado.SesionesTotales.Value == 1 ? "1 sesión" : $"{resultado.SesionesTotales.Value} sesiones");
            }
            if (resultado.FechaDesde != default)
            {
                partes.Add(resultado.FechaHasta.HasValue
                    ? $"del {resultado.FechaDesde:dd/MM/yyyy} al {resultado.FechaHasta.Value:dd/MM/yyyy}"
                    : $"desde el {resultado.FechaDesde:dd/MM/yyyy}");
            }
            string texto = string.Join(" · ", partes);
            return resultado.CambiaProyecto ? texto + " (cambian los datos del proyecto)" : texto + " (los datos del proyecto no cambian)";
        }

        /// <summary>«Total: 2 cobros por 20.328,75 €» o «Todavía no hay cobros de este expediente.».</summary>
        public static string TextoCobros(IEnumerable<CobroConcesionModel>? cobros)
        {
            List<CobroConcesionModel> lista = cobros?.Where(c => c != null).ToList() ?? new List<CobroConcesionModel>();
            if (lista.Count == 0)
            {
                return "Todavía no hay cobros de este expediente.";
            }
            string cuantos = lista.Count == 1 ? "1 cobro" : $"{lista.Count} cobros";
            return $"Total: {cuantos} por {ReglasPantallaProyectos.Euros(lista.Sum(c => c.Importe))}";
        }
    }
}

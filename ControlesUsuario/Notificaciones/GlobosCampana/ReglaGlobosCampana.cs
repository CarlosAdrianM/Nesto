using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ControlesUsuario.Notificaciones.GlobosCampana
{
    public enum TipoGloboCampana
    {
        /// <summary>«Tiene N avisos sin leer de esta semana…».</summary>
        AvisosSinLeer,
        /// <summary>«Hay N dudas técnicas del asesor que esperan su respuesta…» (solo formadoras).</summary>
        DudasAsesor
    }

    /// <summary>Un globo que apunta a la campana: lo que dice y sus dos botones.</summary>
    public sealed record GloboCampana(TipoGloboCampana Tipo, string Titulo, string Texto, string TextoAceptar, string TextoCerrar);

    /// <summary>
    /// Cuándo ha visto o cerrado por última vez el globo de los avisos sin leer (parámetro de usuario GloboAvisosSinLeerVisto,
    /// «2026-12-30|1234|1»): el día, la notificación más nueva que había y cuántas veces ha salido ese día.
    /// </summary>
    public sealed record AvisosVistos(DateTime Dia, int UltimoId, int Veces)
    {
        /// <summary>Lo guardado, o null (nunca visto) si está vacío o no se entiende.</summary>
        public static AvisosVistos Leer(string valor)
        {
            string[] partes = (valor ?? string.Empty).Trim().Split('|');
            return partes.Length == 3
                && DateTime.TryParseExact(partes[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dia)
                && int.TryParse(partes[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)
                && int.TryParse(partes[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int veces)
                ? new AvisosVistos(dia, id, veces)
                : null;
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd}|{1}|{2}", Dia, UltimoId, Veces);
    }

    /// <summary>
    /// PURA. Si sale cada globo de la campana, con qué texto y cuál primero (Carlos 30/12/26: hay compañeras que no abren nunca la
    /// campana y el número rojo ya no les dice nada).
    /// </summary>
    public static class ReglaGlobosCampana
    {
        /// <summary>«De esta semana»: lo creado en los últimos 7 días. Lo más antiguo no cuenta.</summary>
        public const int DIAS_RECIENTES = 7;
        /// <summary>El de los avisos: la primera vez del día y, si después llega uno nuevo, una más.</summary>
        public const int MAXIMO_POR_DIA = 2;

        public static List<NotificacionBuzon> Recientes(IEnumerable<NotificacionBuzon> sinLeer, DateTime ahora)
            => (sinLeer ?? Enumerable.Empty<NotificacionBuzon>())
                .Where(n => n != null && !n.Leida && n.FechaCreacion >= ahora.AddDays(-DIAS_RECIENTES))
                .ToList();

        /// <summary>
        /// El globo de los avisos sin leer, o null si no toca: ninguno de esta semana, o ya visto hoy y sin ninguno más nuevo (o ya
        /// ha salido <see cref="MAXIMO_POR_DIA"/> veces hoy).
        /// </summary>
        /// <param name="tope">Cuántas se leen como mucho del buzón: si todas son de esta semana, puede haber más («50 o más»).</param>
        public static GloboCampana Avisos(IEnumerable<NotificacionBuzon> sinLeer, DateTime ahora, AvisosVistos vistos, int tope = int.MaxValue)
        {
            List<NotificacionBuzon> recientes = Recientes(sinLeer, ahora);
            if (recientes.Count == 0)
            {
                return null;
            }
            if (vistos != null && vistos.Dia.Date == ahora.Date
                && (vistos.Veces >= MAXIMO_POR_DIA || !recientes.Any(n => n.Id > vistos.UltimoId)))
            {
                return null;
            }
            string texto = recientes.Count == 1
                ? "Tiene 1 aviso sin leer de esta semana. Puede ser importante."
                : $"Tiene {recientes.Count}{(recientes.Count >= tope ? " o más" : string.Empty)} avisos sin leer de esta semana. Alguno puede ser importante.";
            return new GloboCampana(TipoGloboCampana.AvisosSinLeer, "Avisos sin leer", texto, "Ver", "Cerrar");
        }

        /// <summary>Lo que se apunta al verlo o cerrarlo. Lo de un día anterior se olvida.</summary>
        public static AvisosVistos TrasVerlos(IEnumerable<NotificacionBuzon> sinLeer, DateTime ahora, AvisosVistos vistos)
        {
            bool deHoy = vistos != null && vistos.Dia.Date == ahora.Date;
            int ultimo = Recientes(sinLeer, ahora).Select(n => n.Id).DefaultIfEmpty(0).Max();
            return new AvisosVistos(ahora.Date, Math.Max(ultimo, deHoy ? vistos.UltimoId : 0), deHoy ? vistos.Veces + 1 : 1);
        }

        /// <summary>El de las dudas técnicas: en cada arranque mientras queden. Cerrarlo solo vale hasta el siguiente arranque.</summary>
        public static GloboCampana Dudas(int pendientes, bool cerradoEnEstaSesion)
        {
            if (pendientes <= 0 || cerradoEnEstaSesion)
            {
                return null;
            }
            string texto = (pendientes == 1
                ? "Hay 1 duda técnica del asesor que espera su respuesta."
                : $"Hay {pendientes} dudas técnicas del asesor que esperan su respuesta.")
                + " Lo que conteste decide qué recomienda el asesor.";
            return new GloboCampana(TipoGloboCampana.DudasAsesor, "Necesitamos su respuesta", texto, "Contestar", "Ahora no");
        }

        /// <summary>De uno en uno: las dudas primero. Con el panel de la campana abierto (se abre en el mismo sitio), ninguno.</summary>
        public static GloboCampana Elegir(GloboCampana dudas, GloboCampana avisos, bool panelAbierto)
            => panelAbierto ? null : dudas ?? avisos;
    }
}

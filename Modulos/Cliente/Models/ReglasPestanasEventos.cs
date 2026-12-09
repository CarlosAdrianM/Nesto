using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cliente.Models
{
    /// <summary>
    /// Sugerencia 1617 (09/12/26, aprobada por Carlos): la pantalla de Eventos separa los eventos «En curso» de los «Pasados».
    /// <para>Un evento es «pasado» desde el día siguiente a su fecha: el de hoy sigue «En curso» todo el día. El evento solo
    /// tiene una fecha (api/Eventos no da fecha de fin), así que un curso de varios días se clasifica por esa fecha.</para>
    /// <para>No tiene nada que ver con «Activo» (la casilla que marca quien mantiene el evento y que la API usa en
    /// soloActivos): un evento desactivado sale en la pestaña que le toque por fecha, en gris como siempre.</para>
    /// </summary>
    public static class ReglasPestanasEventos
    {
        public const int PESTANA_EN_CURSO = 0;
        public const int PESTANA_PASADOS = 1;

        /// <summary>Pasado = su fecha es anterior a hoy (sin mirar la hora).</summary>
        public static bool EsPasado(EventoModel evento, DateTime hoy) => evento != null && evento.Fecha.Date < hoy.Date;

        /// <summary>La pestaña en la que sale el evento.</summary>
        public static int Pestana(EventoModel evento, DateTime hoy) => EsPasado(evento, hoy) ? PESTANA_PASADOS : PESTANA_EN_CURSO;

        /// <summary>Los de hoy en adelante, el más cercano primero (a igual fecha, por título).</summary>
        public static List<EventoModel> EnCurso(IEnumerable<EventoModel> eventos, DateTime hoy) =>
            (eventos ?? Enumerable.Empty<EventoModel>())
                .Where(e => e != null && !EsPasado(e, hoy))
                .OrderBy(e => e.Fecha).ThenBy(e => e.Titulo, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

        /// <summary>Los ya pasados, del más reciente al más antiguo (a igual fecha, por título).</summary>
        public static List<EventoModel> Pasados(IEnumerable<EventoModel> eventos, DateTime hoy) =>
            (eventos ?? Enumerable.Empty<EventoModel>())
                .Where(e => EsPasado(e, hoy))
                .OrderByDescending(e => e.Fecha).ThenBy(e => e.Titulo, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

        /// <summary>Los de una pestaña (cualquier otro número = «En curso»).</summary>
        public static List<EventoModel> DePestana(IEnumerable<EventoModel> eventos, int pestana, DateTime hoy) =>
            pestana == PESTANA_PASADOS ? Pasados(eventos, hoy) : EnCurso(eventos, hoy);

        /// <summary>«En curso (3)».</summary>
        public static string TextoPestana(string nombre, int cuantos) => $"{nombre} ({cuantos})";
    }
}

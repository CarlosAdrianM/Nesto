using Nesto.Modulos.Buscador.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>Una fila de la clasificación, con su nombre y si es la del usuario (resaltada).</summary>
    public class FilaMarcadorViewModel
    {
        public FilaMarcadorViewModel(PuestoMarcadorModel puesto, string yo)
        {
            Puesto = ReglasPantallaAsesor.TextoPuesto(puesto?.Puesto);
            Nombre = string.IsNullOrWhiteSpace(puesto?.Nombre) ? puesto?.Usuario?.Trim() ?? string.Empty : puesto.Nombre.Trim();
            Puntos = (puesto?.Puntos ?? 0).ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
            EsYo = puesto?.EsYo ?? (!string.IsNullOrWhiteSpace(yo) && string.Equals(puesto?.Usuario?.Trim(), yo.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public string Puesto { get; }
        public string Nombre { get; }
        public string Puntos { get; }
        public bool EsYo { get; }
    }

    /// <summary>
    /// El marcador del juego (GET …/Marcador): dos listas con nombres (Esta semana / Total) con su fila resaltada, «Ha colaborado en
    /// N preguntas» y la tabla «Qué da puntos» (se sabe de antemano, como en Stack Overflow).
    /// </summary>
    public class MarcadorAsesorViewModel
    {
        public MarcadorAsesorViewModel(MarcadorAsesorModel marcador)
        {
            Modelo = marcador ?? new MarcadorAsesorModel();
            string yo = Modelo.Yo?.Usuario;
            Semana = (Modelo.Semana ?? new List<PuestoMarcadorModel>()).Select(p => new FilaMarcadorViewModel(p, yo)).ToList();
            Total = (Modelo.Total ?? new List<PuestoMarcadorModel>()).Select(p => new FilaMarcadorViewModel(p, yo)).ToList();
            Conceptos = (Modelo.Conceptos ?? new List<ConceptoPuntosModel>()).Where(c => c != null).ToList();
        }

        public MarcadorAsesorModel Modelo { get; }
        public IReadOnlyList<FilaMarcadorViewModel> Semana { get; }
        public IReadOnlyList<FilaMarcadorViewModel> Total { get; }
        public IReadOnlyList<ConceptoPuntosModel> Conceptos { get; }

        /// <summary>«46 puntos en total».</summary>
        public string Resumen => Modelo.Yo == null ? string.Empty : $"{ReglasPantallaAsesor.TextoPuntos(Modelo.Yo.Puntos)} en total";

        /// <summary>«12 puntos esta semana · 5 puntos hoy».</summary>
        public string ResumenSemana => Modelo.Yo == null ? string.Empty
            : $"{ReglasPantallaAsesor.TextoPuntos(Modelo.Yo.PuntosSemana)} esta semana"
              + (Modelo.Yo.Hoy > 0 ? $" · {ReglasPantallaAsesor.TextoPuntos(Modelo.Yo.Hoy)} hoy" : string.Empty);

        /// <summary>«3.º esta semana · 5.º en total» o «sin puesto todavía».</summary>
        public string Puestos
        {
            get
            {
                if (Modelo.Yo == null)
                {
                    return string.Empty;
                }
                string semana = ReglasPantallaAsesor.TextoPuesto(Modelo.Yo.PuestoSemana);
                string total = ReglasPantallaAsesor.TextoPuesto(Modelo.Yo.Puesto);
                if (semana.Length == 0 && total.Length == 0)
                {
                    return "Puesto: " + ReglasPantallaAsesor.TEXTO_SIN_PUESTO + ".";
                }
                return string.Join(" · ", new[] { semana.Length > 0 ? semana + " esta semana" : null, total.Length > 0 ? total + " en total" : null }
                    .Where(t => t != null));
            }
        }

        public string Colaboracion => Modelo.Yo == null ? string.Empty : ReglasPantallaAsesor.TextoColaboracion(Modelo.Yo.PreguntasAportadas);

        public bool SemanaVacia => Semana.Count == 0;
        public bool TotalVacio => Total.Count == 0;
    }
}

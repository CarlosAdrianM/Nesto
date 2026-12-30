using System;
using System.Collections.Generic;
using System.Linq;

namespace ControlesUsuario.Behaviors
{
    /// <summary>Lo que hay que saber de una columna para pasar por ella con Intro.</summary>
    public readonly struct ColumnaCelda
    {
        public ColumnaCelda(bool visible, bool soloLectura)
        {
            Visible = visible;
            SoloLectura = soloLectura;
        }

        public bool Visible { get; }
        public bool SoloLectura { get; }
        public bool SePuedeEscribir => Visible && !SoloLectura;
    }

    /// <summary>Nesto#669: a qué celda se va con Intro (o Mayús+Intro). Puro; quien mueve la rejilla es <see cref="TecladoRejilla"/>.</summary>
    public static class NavegacionCeldas
    {
        /// <param name="columnas">En el orden en que se ven (DisplayIndex), también las ocultas y las de solo lectura.</param>
        /// <param name="filas">Cuántas filas hay, contando la de «nueva línea» si la rejilla la tiene.</param>
        /// <returns>La siguiente celda en la que se puede escribir, en la misma fila o en la de al lado; null si no hay más.</returns>
        public static (int Fila, int Columna)? Siguiente(int fila, int columna, IReadOnlyList<ColumnaCelda> columnas, int filas, bool haciaAtras = false)
        {
            List<int> validas = Enumerable.Range(0, columnas.Count).Where(i => columnas[i].SePuedeEscribir).ToList();
            if (validas.Count == 0 || fila < 0 || fila >= filas)
            {
                return null;
            }
            List<int> enLaFila = validas.Where(i => haciaAtras ? i < columna : i > columna).ToList();
            if (enLaFila.Count > 0)
            {
                return (fila, haciaAtras ? enLaFila.Last() : enLaFila.First());
            }
            int otra = haciaAtras ? fila - 1 : fila + 1;
            return otra < 0 || otra >= filas ? ((int, int)?)null : (otra, haciaAtras ? validas.Last() : validas.First());
        }

        /// <summary>De qué fila se copia con Mayús+&gt;: la de justo encima de las que se ven. Null si es la primera o en esa columna no se escribe.</summary>
        public static int? FilaDeLaQueCopiar(int fila, ColumnaCelda columna, Func<int, bool> seVe)
        {
            if (!columna.SePuedeEscribir)
            {
                return null;
            }
            for (int otra = fila - 1; otra >= 0; otra--)
            {
                if (seVe(otra))
                {
                    return otra;
                }
            }
            return null;
        }
    }
}

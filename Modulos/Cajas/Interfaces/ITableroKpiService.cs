using Nesto.Modulos.Cajas.Models;
using System;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Interfaces
{
    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914), solo lectura. Si la API dice que no (403, 503…), lanza
    /// <see cref="Services.TableroKpiApiException"/> con su mensaje listo para enseñar.
    /// </summary>
    public interface ITableroKpiService
    {
        /// <summary>GET api/Calidad/Tablero?semana=: todos los indicadores de la semana (sin semana, la pasada).</summary>
        Task<TableroSemanaModel> LeerTablero(DateTime? semana);

        /// <summary>GET api/Calidad/Tablero/{kpi}/Semanas?semanas=&amp;tipoDueno=&amp;dueno=: la evolución de un indicador y un dueño.</summary>
        Task<EvolucionKpiModel> LeerEvolucion(string kpi, string? tipoDueno, string? dueno, int semanas);
    }
}

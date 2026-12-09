using Nesto.Modulos.Cajas.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Interfaces
{
    /// <summary>
    /// Proyectos (gemela de NestoAPI#901): api/Proyectos. Lanza <see cref="Services.ProyectosApiException"/> con el mensaje y el
    /// código de la API ({ Message, Codigo }) si no se puede.
    /// </summary>
    public interface IProyectosService
    {
        Task<List<ProyectoModel>> Listar(string empresa, bool soloAbiertos, string? tipo, string? filtro);
        Task<ProyectoModel> Crear(ProyectoModel proyecto);
        Task<ProyectoModel> Modificar(int id, ProyectoModel proyecto);
        Task<ProyectoModel> Cerrar(int id);
        /// <summary>Solo Dirección (403 con el mensaje de la API).</summary>
        Task<ProyectoModel> Reabrir(int id);
        /// <summary>Solo abierto y sin imputaciones (409 con el mensaje de la API).</summary>
        Task Borrar(int id);

        Task<ApuntesPorImputarModel> ApuntesPorImputar(FiltroApuntesProyectos filtro);
        Task<ImputacionesApunteModel> LeerImputaciones(string empresa, int numeroOrden);
        /// <summary>SUSTITUYE el reparto del apunte (lista vacía = quitarlo).</summary>
        Task<ImputacionesApunteModel> GuardarImputaciones(int numeroOrden, PeticionImputacionesApunte peticion);

        Task<CuentaExplotacionProyectoModel> CuentaExplotacion(int id);
        Task<FicheroProyecto> CuentaExplotacionExcel(int id);
        /// <summary>Por ids o, si no se dan, por producto (todos los proyectos de ese curso).</summary>
        Task<ComparativaProyectosModel> Comparativa(IEnumerable<int>? ids, string? producto, string empresa);

        // Cursos subvencionados (Carlos 02/12/26): horas ejecutadas y su ingreso proporcional
        Task<EjecucionesProyectoModel> LeerEjecuciones(int id);
        /// <summary>Con Ensayo = true no contabiliza nada; los 409 (PROYECTO_CERRADO, SIN_PRESUPUESTO_U_HORAS, HORAS_DE_MAS, EJECUCION_REPETIDA) llevan su código.</summary>
        Task<ResultadoEjecucionProyectoModel> ContabilizarEjecucion(int id, PeticionEjecucionProyecto peticion);
        /// <summary>Registra un apunte de ingreso ya contabilizado a mano como horas ejecutadas, sin contabilizar nada.</summary>
        Task<ResultadoEjecucionProyectoModel> AdoptarEjecucion(int id, PeticionAdoptarEjecucion peticion);

        // Concesión de un curso subvencionado (Carlos 03/12/26): datos iniciales y asiento 47080001/52200000
        /// <summary>La concesión del proyecto; NULL si el servidor todavía no tiene la concesión (API anterior: la pantalla no la enseña).</summary>
        Task<ConcesionProyectoModel?> LeerConcesion(int id);
        /// <summary>Con Ensayo = true no contabiliza nada. 409 CONCESION_A_MANO (hay una hecha a mano: adoptarla o mandar Confirmar) con su código. Nunca se reintenta.</summary>
        Task<ResultadoConcesionProyectoModel> RegistrarConcesion(int id, PeticionConcesionProyecto peticion);
        /// <summary>Registra una concesión ya contabilizada a mano (apunte de la 47080001 al debe), sin contabilizar nada.</summary>
        Task<ResultadoConcesionProyectoModel> AdoptarConcesion(int id, PeticionAdoptarConcesion peticion);

        // Coste de la profesora en nómina (NestoAPI#901 corte 2c, Carlos 09/12/26)
        /// <summary>Lo ya imputado y las horas de las ejecuciones por mes; NULL con una API anterior (la pantalla no ofrece la opción).</summary>
        Task<CostesProfesoraProyectoModel?> LeerCostesProfesora(int id);
        /// <summary>
        /// Con Ensayo = true no escribe nada. Los 409 llevan su código (COSTE_YA_IMPUTADO, APUNTES_NOMINA_DUDOSOS con los candidatos en
        /// <see cref="Services.ProyectosApiException.Candidatos"/>, APUNTE_YA_IMPUTADO_AL_PROYECTO, PASA_DEL_PENDIENTE, HORAS_DE_MAS…). Nunca se reintenta.
        /// </summary>
        Task<ResultadoCosteProfesoraModel> ImputarCosteProfesora(int id, PeticionCosteProfesora peticion);
    }
}

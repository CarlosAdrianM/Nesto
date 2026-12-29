using Nesto.Modulos.Cajas.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.Interfaces
{
    /// <summary>Nesto#669: api/DiarioContable. Los errores de la API llegan como <see cref="Services.ErrorApiCajasException"/>.</summary>
    public interface IDiarioContableService
    {
        Task<bool> PuedeUsar();
        Task<List<DiarioContableModel>> LeerDiarios(string empresa);
        Task<List<LineaDiarioModel>> LeerLineas(string empresa, string diario);
        /// <summary>Crea la línea (NumeroOrden 0) o la modifica, y la devuelve como ha quedado guardada.</summary>
        Task<LineaDiarioModel> Guardar(LineaDiarioModel linea);
        Task Borrar(string empresa, int numeroOrden);
        Task<List<CuentaDiarioModel>> LeerCuentas(string empresa, IReadOnlyCollection<CuentaDiarioConsultaModel> cuentas);
        /// <summary>Comprueba (Ensayo) o contabiliza. Si no se puede, lo dice en el resultado: no lanza.</summary>
        Task<ResultadoContabilizarDiarioModel> Contabilizar(PeticionContabilizarDiarioModel peticion);
    }
}

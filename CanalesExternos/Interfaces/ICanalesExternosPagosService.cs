using Nesto.Modulos.CanalesExternos.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Interfaces
{
    public interface ICanalesExternosPagosService
    {
        Task<ObservableCollection<PagoCanalExterno>> BuscarAsientos(ObservableCollection<PagoCanalExterno> pagos);

        /// <summary>
        /// El prepago en euros de cada AmazonOrderId (POST api/Prepagos/CanalExterno/Buscar, troceado de 500 en 500). No lanza: si la API
        /// no tiene el endpoint (404), no deja (403) o falla, devuelve <see cref="PrepagosAmazonLeidos.Leidos"/> = false con el motivo.
        /// </summary>
        Task<PrepagosAmazonLeidos> BuscarPrepagosAmazon(IEnumerable<string> amazonOrderIds);
    }
}

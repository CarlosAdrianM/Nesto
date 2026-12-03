using Nesto.Modulos.CanalesExternos.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Interfaces
{
    public interface ICanalesExternosProductosService
    {
        Task<ProductoCanalExterno> GetProductoAsync(string productoId);
        Task<IEnumerable<ProductoCanalExterno>> GetProductosSinVistoBuenoNumeroAsync();
        /// <returns>El aviso de la API (no se publica en la tienda, o se actualizará más tarde); null si no hay.</returns>
        Task<string> SaveProductoAsync(ProductoCanalExterno producto);
        Task<ProductoCanalExterno> AddProductoAsync(string productoId);
    }
}

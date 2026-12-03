using Nesto.Modulos.CanalesExternos.Models;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Interfaces
{
    public interface ICanalExternoProductos
    {        
        /// <returns>
        /// Incidencia 1586: el aviso del canal si lo guardado NO ha quedado publicado tal cual (por ejemplo, la puerta de publicación de
        /// la tienda lo rechaza); null si se ha actualizado.
        /// </returns>
        Task<string> ActualizarProducto(ProductoCanalExterno producto);
        string Nombre { get; }
    }
}

using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.Services
{
    public class CanalExternoProductosNuevaVision : ICanalExternoProductos
    {
        private readonly ICanalesExternosProductosService _servicio;

        public CanalExternoProductosNuevaVision(ICanalesExternosProductosService servicio)
        {
            _servicio = servicio;
        }

        public string Nombre => "Servidores Nueva Visión";

        public Task<string> ActualizarProducto(ProductoCanalExterno producto) => _servicio.SaveProductoAsync(producto);
    }
}

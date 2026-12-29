using ControlesUsuario.Models;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using static ControlesUsuario.Models.SelectorProveedorModel;

namespace ControlesUsuario.Services
{
    /// <summary>
    /// Nesto#669: sugerencias de clientes para <see cref="Behaviors.AutocompleteBehavior"/>, con la misma búsqueda que el selector de
    /// clientes. Solo por nombre: con un número no se sugiere nada, para que el Intro no lo cambie por otro cliente parecido.
    /// </summary>
    public class ServicioBusquedaClientes : IServicioBusquedaAutocomplete
    {
        private readonly ISelectorClienteService _servicio;

        public ServicioBusquedaClientes(ISelectorClienteService servicio) => _servicio = servicio;

        public async Task<IList<AutocompleteItem>> BuscarSugerenciasAsync(string texto, string empresa, int maxResultados, CancellationToken cancellationToken = default)
        {
            if (!BusquedaFichas.EsNombre(texto))
            {
                return new List<AutocompleteItem>();
            }
            IEnumerable<ClienteDTO> clientes = await _servicio.BuscarClientes(empresa, null, texto.Trim());
            return BusquedaFichas.UnoPorFicha(clientes?.Select(c => (c.cliente, c.nombre, c.poblacion)), maxResultados);
        }
    }

    /// <summary>Nesto#669: lo mismo con los proveedores.</summary>
    public class ServicioBusquedaProveedores : IServicioBusquedaAutocomplete
    {
        private readonly ISelectorProveedorService _servicio;

        public ServicioBusquedaProveedores(ISelectorProveedorService servicio) => _servicio = servicio;

        public async Task<IList<AutocompleteItem>> BuscarSugerenciasAsync(string texto, string empresa, int maxResultados, CancellationToken cancellationToken = default)
        {
            if (!BusquedaFichas.EsNombre(texto))
            {
                return new List<AutocompleteItem>();
            }
            IEnumerable<IFiltrableItem> proveedores = await _servicio.BuscarProveedores(empresa, texto.Trim());
            return BusquedaFichas.UnoPorFicha(proveedores?.OfType<ProveedorDTO>().Select(p => (p.Proveedor, p.Nombre, (string)null)), maxResultados);
        }
    }

    internal static class BusquedaFichas
    {
        public static bool EsNombre(string texto) => !string.IsNullOrWhiteSpace(texto) && !texto.Trim().All(char.IsDigit);

        /// <summary>La búsqueda trae un resultado por contacto: aquí, uno por cliente o proveedor.</summary>
        public static IList<AutocompleteItem> UnoPorFicha(IEnumerable<(string Numero, string Nombre, string Detalle)> encontrados, int maximo)
            => (encontrados ?? Enumerable.Empty<(string, string, string)>())
                .Where(e => !string.IsNullOrWhiteSpace(e.Numero))
                .GroupBy(e => e.Numero.Trim())
                .Take(maximo)
                .Select(g => new AutocompleteItem { Id = g.Key, Texto = g.First().Nombre?.Trim(), TextoSecundario = g.First().Detalle?.Trim() })
                .ToList();
    }
}

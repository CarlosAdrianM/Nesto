using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra
{
    /// <summary>Nesto#668: el extracto de un proveedor por la API. De momento, solo lectura.</summary>
    public interface IServicioExtractoProveedor
    {
        /// <summary>Los movimientos con importe pendiente distinto de 0 (de una empresa o, con null, de todas). Lanza con el motivo legible.</summary>
        Task<List<MovimientoExtractoProveedor>> LeerPendientes(string proveedor, string empresa);
    }

    public class ServicioExtractoProveedor : IServicioExtractoProveedor
    {
        private readonly IClienteApiFactory _clienteApiFactory;
        private readonly ServicioAdjuntosApi _nucleo;

        public ServicioExtractoProveedor(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
            _nucleo = new ServicioAdjuntosApi(_clienteApiFactory); // el GET de un JSON con el mensaje de error de la API
        }

        // OJO: con ruta propia. «ExtractoProveedores?proveedor=» caería, en una API sin este endpoint, en el GET sin parámetros, que
        // devuelve la tabla entera.
        internal static string UrlPendientes(string proveedor, string empresa)
            => $"ExtractoProveedores/Pendientes?proveedor={Uri.EscapeDataString((proveedor ?? string.Empty).Trim())}"
                + (string.IsNullOrWhiteSpace(empresa) ? string.Empty : $"&empresa={Uri.EscapeDataString(empresa.Trim())}");

        public async Task<List<MovimientoExtractoProveedor>> LeerPendientes(string proveedor, string empresa)
            => await _nucleo.Leer<List<MovimientoExtractoProveedor>>(UrlPendientes(proveedor, empresa), "cargar el extracto del proveedor").ConfigureAwait(false)
                ?? new List<MovimientoExtractoProveedor>();
    }
}

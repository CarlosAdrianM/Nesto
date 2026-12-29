using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using System;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra
{
    /// <summary>Nesto#668: <see cref="ISelectorMovimientoProveedor"/> con el diálogo «Elegir movimiento del proveedor».</summary>
    public class SelectorMovimientoProveedor : ISelectorMovimientoProveedor
    {
        public const string MENSAJE_SIN_PROVEEDOR = "Elija antes el proveedor.";

        private readonly IServicioDialogos _dialogos;

        public SelectorMovimientoProveedor(IServicioDialogos dialogos)
        {
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        }

        public async Task<MovimientoExtractoProveedor> Elegir(string proveedor, string empresa = null)
        {
            if (string.IsNullOrWhiteSpace(proveedor))
            {
                _dialogos.ShowNotification(MENSAJE_SIN_PROVEEDOR);
                return null;
            }
            ResultadoDialogo resultado = await _dialogos.ShowDialogAsync(ElegirMovimientoProveedorDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { ElegirMovimientoProveedorDialogViewModel.PARAMETRO_PROVEEDOR, proveedor.Trim() },
                { ElegirMovimientoProveedorDialogViewModel.PARAMETRO_EMPRESA, empresa?.Trim() }
            });
            return resultado?.Result == ResultadoBoton.OK
                ? resultado.Parameters?.GetValue<MovimientoExtractoProveedor>(ElegirMovimientoProveedorDialogViewModel.PARAMETRO_MOVIMIENTO)
                : null;
        }
    }
}

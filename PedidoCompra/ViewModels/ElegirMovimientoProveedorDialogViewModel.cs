using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Nesto#668: elegir un movimiento pendiente del proveedor. Se abre con <see cref="ISelectorMovimientoProveedor"/>, no por su nombre.
    /// </summary>
    public class ElegirMovimientoProveedorDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "ElegirMovimientoProveedorDialog";
        public const string PARAMETRO_PROVEEDOR = "proveedor";
        public const string PARAMETRO_EMPRESA = "empresa";
        public const string PARAMETRO_MOVIMIENTO = "movimiento";

        public ElegirMovimientoProveedorDialogViewModel(IServicioExtractoProveedor servicio)
        {
            Title = "Elegir movimiento del proveedor";
            Pendientes = new MovimientosProveedorViewModel(servicio, Devolver);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public MovimientosProveedorViewModel Pendientes { get; }

        public RelayCommand CancelarCommand { get; }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            string proveedor = parameters?.GetValue<string>(PARAMETRO_PROVEEDOR);
            Title = $"Movimientos pendientes del proveedor {proveedor}";
            _ = Pendientes.CargarAsync(proveedor, parameters?.GetValue<string>(PARAMETRO_EMPRESA));
        }

        private void Devolver(MovimientoExtractoProveedor movimiento)
            => RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { PARAMETRO_MOVIMIENTO, movimiento } }));
    }
}

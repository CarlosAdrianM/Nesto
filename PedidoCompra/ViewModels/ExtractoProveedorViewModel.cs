using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Nesto#668: la ventana «Extracto de proveedor» abierta sola: se elige el proveedor y se ven sus movimientos pendientes. Solo consulta.
    /// </summary>
    public class ExtractoProveedorViewModel : ObservableObject, IReceptorNavegacion
    {
        public const string VISTA = "ExtractoProveedorView";
        public const string PARAMETRO_PROVEEDOR = "proveedor";

        public ExtractoProveedorViewModel(IServicioExtractoProveedor servicio)
        {
            Pendientes = new MovimientosProveedorViewModel(servicio);
            ActualizarCommand = new AsyncRelayCommand(CargarAsync, () => !string.IsNullOrWhiteSpace(Proveedor));
        }

        public string Titulo => "Extracto de Proveedor";

        public MovimientosProveedorViewModel Pendientes { get; }

        private string _proveedor;
        /// <summary>El proveedor elegido en el selector: al cambiarlo se leen sus pendientes.</summary>
        public string Proveedor
        {
            get => _proveedor;
            set
            {
                if (SetProperty(ref _proveedor, value?.Trim()))
                {
                    ActualizarCommand.NotifyCanExecuteChanged();
                    _ = CargarAsync();
                }
            }
        }

        public AsyncRelayCommand ActualizarCommand { get; }

        public Task CargarAsync() => Pendientes.CargarAsync(Proveedor, null);

        /// <summary>Se puede abrir desde otra ventana con el proveedor ya puesto (se reutiliza la pestaña).</summary>
        public void AlLlegar(ParametrosNavegacion parametros)
        {
            string proveedor = parametros?.GetValue<string>(PARAMETRO_PROVEEDOR)?.Trim();
            if (string.IsNullOrEmpty(proveedor))
            {
                return;
            }
            if (proveedor == Proveedor)
            {
                _ = CargarAsync(); // la pestaña ya estaba con él: se ponen al día sus pendientes
            }
            Proveedor = proveedor;
        }
    }
}

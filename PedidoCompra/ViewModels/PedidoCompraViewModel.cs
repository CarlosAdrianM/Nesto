using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.Views;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    // Nesto#490 (4C.4, 6.º tramo): sin INavigationAware. Lo implementaba vacío (IsNavigationTarget = false) y nadie navega
    // a PedidoCompraView: es el DataContext de la cinta y de la vista que AbrirModulo añade a mano a MainRegion.
    // Nesto#490 (4C.4, 7.º tramo): sin IRegionManager. Cada apertura es una pestaña nueva con su propio ámbito de regiones
    // (IServicioNavegacion.AbrirVistaConAmbito), que recibe la vista por IConAmbitoNavegacion. Este ViewModel lo comparten la
    // cinta y todas las pestañas, así que no guarda el ámbito (antes lo guardaba en ScopedRegionManager y nadie lo leía).
    public class PedidoCompraViewModel : ObservableObject
    {
        private IServicioNavegacion Navegacion { get; }
        public IConfiguracion Configuracion { get; set; }
        // Nesto#490 (4C.5, tramo 3b): el resolutor propio, no el IContainerProvider, para crear la vista de cada pestaña nueva
        private IResolutorNesto Resolutor { get; }
        

        public PedidoCompraViewModel(IServicioNavegacion navegacion, IConfiguracion configuracion, IResolutorNesto resolutor, IServicioFacturaProveedor servicioFacturaProveedor = null)
        {
            Navegacion = navegacion;
            Configuracion = configuracion;
            Resolutor = resolutor;
            _servicioFacturaProveedor = servicioFacturaProveedor;

            AbrirModuloCommand = new RelayCommand(OnAbrirModulo);
            AbrirExtractoProveedorCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", ExtractoProveedorViewModel.VISTA)); // Nesto#668
            AbrirFacturaProveedorCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", FacturaProveedorViewModel.VISTA), () => PuedeUsarFacturaProveedor); // Nesto#660

            Titulo = "Pedido Compra";
        }

        public string Titulo { get; private set; }

        // Nesto#660: «Factura de proveedor». Lo decide la API (GET api/FacturasProveedor/PuedeUsar): de momento, solo Carlos. Lo pregunta la
        // cinta, no el constructor: este ViewModel lo tiene también cada pestaña de pedidos.
        private readonly IServicioFacturaProveedor _servicioFacturaProveedor;
        public RelayCommand AbrirFacturaProveedorCommand { get; }

        private bool _puedeUsarFacturaProveedor;
        public bool PuedeUsarFacturaProveedor
        {
            get => _puedeUsarFacturaProveedor;
            private set
            {
                if (SetProperty(ref _puedeUsarFacturaProveedor, value))
                {
                    OnPropertyChanged(nameof(FacturaProveedorVisible));
                    AbrirFacturaProveedorCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>El grupo «Facturas» de la cinta (y, con él, su entrada del menú lateral).</summary>
        public Visibility FacturaProveedorVisible => PuedeUsarFacturaProveedor ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>Sin red, con una API anterior o sin permiso: no sale, y sin avisos.</summary>
        public async Task CargarPermisoFacturaProveedorAsync()
        {
            try
            {
                PuedeUsarFacturaProveedor = _servicioFacturaProveedor != null && await _servicioFacturaProveedor.PuedeUsar();
            }
            catch
            {
                PuedeUsarFacturaProveedor = false;
            }
        }

        public ICommand AbrirExtractoProveedorCommand { get; }
        public ICommand AbrirModuloCommand { get; private set; }
        private void OnAbrirModulo()
        {
            var view = Resolutor.Resolver<PedidoCompraView>();
            if (view != null)
            {
                _ = Navegacion.AbrirVistaConAmbito("MainRegion", view);
            }
        }

    }
}

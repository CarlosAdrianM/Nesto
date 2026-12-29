using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Nesto#668: la lista de movimientos pendientes de un proveedor, común a la ventana de consulta (<see cref="ExtractoProveedorViewModel"/>)
    /// y al diálogo de elegir uno (<see cref="ElegirMovimientoProveedorDialogViewModel"/>). La pinta <c>MovimientosProveedorPanel</c>.
    /// </summary>
    public class MovimientosProveedorViewModel : ObservableObject
    {
        private readonly IServicioExtractoProveedor _servicio;
        private int _ultimaCarga;

        /// <param name="alElegir">Qué hacer con el movimiento elegido (doble clic, Intro o botón); null = solo consulta.</param>
        public MovimientosProveedorViewModel(IServicioExtractoProveedor servicio, Action<MovimientoExtractoProveedor> alElegir = null)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            ElegirCommand = new RelayCommand(() => alElegir(MovimientoSeleccionado), () => alElegir != null && MovimientoSeleccionado != null);
        }

        private IReadOnlyList<MovimientoExtractoProveedor> _movimientos = new List<MovimientoExtractoProveedor>();
        public IReadOnlyList<MovimientoExtractoProveedor> Movimientos
        {
            get => _movimientos;
            private set
            {
                if (SetProperty(ref _movimientos, value))
                {
                    MovimientoSeleccionado = null;
                    OnPropertyChanged(nameof(TotalPendiente));
                }
            }
        }

        private MovimientoExtractoProveedor _movimientoSeleccionado;
        public MovimientoExtractoProveedor MovimientoSeleccionado
        {
            get => _movimientoSeleccionado;
            set
            {
                if (SetProperty(ref _movimientoSeleccionado, value))
                {
                    ElegirCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public decimal TotalPendiente => Movimientos.Sum(m => m.ImportePendiente);

        private bool _estaOcupado;
        public bool EstaOcupado { get => _estaOcupado; private set => SetProperty(ref _estaOcupado, value); }

        private string _aviso;
        /// <summary>Que no hay movimientos o por qué no se han podido leer; null si se ve la lista.</summary>
        public string Aviso { get => _aviso; private set => SetProperty(ref _aviso, value); }

        private bool _hayError;
        public bool HayError { get => _hayError; private set => SetProperty(ref _hayError, value); }

        public RelayCommand ElegirCommand { get; }

        /// <summary>Lee los pendientes. Sin proveedor, vacía la lista. No lanza: el motivo queda en <see cref="Aviso"/>.</summary>
        public async Task CargarAsync(string proveedor, string empresa)
        {
            int carga = ++_ultimaCarga;
            Movimientos = new List<MovimientoExtractoProveedor>();
            Aviso = null;
            HayError = false;
            if (string.IsNullOrWhiteSpace(proveedor))
            {
                EstaOcupado = false;
                return;
            }
            EstaOcupado = true;
            List<MovimientoExtractoProveedor> leidos = null;
            string error = null;
            try
            {
                leidos = await _servicio.LeerPendientes(proveedor.Trim(), empresa) ?? new List<MovimientoExtractoProveedor>();
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            if (carga != _ultimaCarga)
            {
                return; // se ha pedido otro proveedor mientras tanto: manda el último
            }
            if (error != null)
            {
                HayError = true;
                Aviso = error;
            }
            else
            {
                Movimientos = leidos;
                Aviso = leidos.Count == 0 ? $"El proveedor {proveedor.Trim()} no tiene movimientos pendientes." : null;
            }
            EstaOcupado = false;
        }
    }
}

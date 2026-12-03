using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.Models;
using Nesto.Modulos.CanalesExternos.Services;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.CanalesExternos.ViewModels
{
    public class CanalesExternosProductosViewModel : ViewModelBase
    {
        private readonly ICanalesExternosProductosService _servicio;
        private readonly IProductoService _servicioProducto;
        private readonly IServicioDialogos _dialogService;
        public CanalesExternosProductosViewModel(ICanalesExternosProductosService servicio, IProductoService servicioProducto, IServicioDialogos dialogService) {
            _dialogService = dialogService;
            Titulo = "Canales externos productos";

            ActualizarProductoCommand = new RelayCommand<ProductoCanalExterno>(OnActualizarProducto, CanActualizarProducto);
            AnnadirProductoCommand = new RelayCommand(OnAnnadirProducto, CanAnnadirProducto);
            BuscarProductoCommand = new RelayCommand(OnBuscarProducto);
            GuardarCambiosCommand = new RelayCommand<ProductoCanalExterno>(OnGuardarCambios, CanGuardarCambios);
            PonerVistoBuenoCommand = new RelayCommand(OnPonerVistoBueno, CanPonerVistoBueno);
            _servicio = servicio;
            _servicioProducto = servicioProducto;
            var canalNuevaVision = new CanalExternoProductosNuevaVision(servicio);
            CanalesDisponibles =
            [
                canalNuevaVision,
                new CanalExternoProductosMiravia()
            ];
            _canalesSeleccionados = new() { canalNuevaVision };
            _canalesSeleccionados.CollectionChanged += (sender, args) =>
            {
                ActualizarProductoCommand.NotifyCanExecuteChanged();
            };
        }

        #region Propiedades
        public ObservableCollection<ICanalExternoProductos> CanalesDisponibles { get; }

        private ObservableCollection<ICanalExternoProductos> _canalesSeleccionados;
        public ObservableCollection<ICanalExternoProductos> CanalesSeleccionados
        {
            get => _canalesSeleccionados;
            set
            {
                if(SetProperty(ref _canalesSeleccionados, value))
                {
                    ActualizarProductoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private ProductoCanalExterno _productoSeleccionado;
        public ProductoCanalExterno ProductoSeleccionado
        {
            get => _productoSeleccionado;
            set
            {
                if (_productoSeleccionado == value) return; // Salimos si es el mismo objeto

                // Nos desuscribimos del producto anterior si existe
                if (_productoSeleccionado != null)
                {
                    _productoSeleccionado.PropertyChanged -= ProductoSeleccionado_PropertyChanged;
                }

                if (SetProperty(ref _productoSeleccionado, value))
                {
                    // Nos suscribimos al nuevo producto si no es null
                    if (_productoSeleccionado != null)
                    {
                        _productoSeleccionado.PropertyChanged += ProductoSeleccionado_PropertyChanged;
                    }

                    GuardarCambiosCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private ProductoCanalExterno _productoSinVistoBuenoSeleccionado;
        public ProductoCanalExterno ProductoSinVistoBuenoSeleccionado
        {
            get => _productoSinVistoBuenoSeleccionado;
            set
            {
                if (SetProperty(ref _productoSinVistoBuenoSeleccionado, value))
                {
                    PonerVistoBuenoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        private int _pestannaSeleccionada;
        public int PestannaSeleccionada
        {
            get => _pestannaSeleccionada;
            set 
            { 
                if (SetProperty(ref _pestannaSeleccionada, value))
                {
                    if (_pestannaSeleccionada == 1)
                    {
                        LoadProductosAsync();
                    }
                }
            }
        }

        private ObservableCollection<ProductoCanalExterno> _productosSinVistoBueno;
        public ObservableCollection<ProductoCanalExterno> ProductosSinVistoBueno
        {
            get => _productosSinVistoBueno;
            set => SetProperty(ref _productosSinVistoBueno, value);
        }

        private string _productoBuscar;
        public string ProductoBuscar
        {
            get => _productoBuscar;
            set
            {
                if (SetProperty(ref _productoBuscar, value))
                {
                    AnnadirProductoCommand.NotifyCanExecuteChanged();
                }
            }
        }

        #endregion Propiedades


        #region Comandos

        public RelayCommand<ProductoCanalExterno> ActualizarProductoCommand { get; private set; }
        public bool CanActualizarProducto(ProductoCanalExterno producto) => CanalesSeleccionados != null && CanalesSeleccionados.Any() && producto != null && !producto.IsDirty;
        private async void OnActualizarProducto(ProductoCanalExterno producto) => await OnActualizarProductoAsync(producto);

        /// <summary>Título de la ventana cuando lo guardado no ha quedado publicado tal cual (incidencia 1586).</summary>
        internal const string TITULO_AVISO_TIENDA = "Atención: revise la tienda";

        internal async Task OnActualizarProductoAsync(ProductoCanalExterno producto)
        {
            try
            {
                producto.ProductoCompleto ??= await _servicioProducto.LeerProducto(producto.ProductoId);
                // Incidencia 1586 (Laura, cursos 90079 y 90080): la API guardaba la ficha pero no publicaba el producto, lo decía en
                // «Aviso» y Nesto contestaba igualmente «actualizado». Ahora el canal con aviso no se da por actualizado.
                var actualizados = new System.Collections.Generic.List<string>();
                var avisos = new System.Collections.Generic.List<(string Canal, string Aviso)>();
                foreach (var canal in CanalesSeleccionados.ToList())
                {
                    string aviso = await canal.ActualizarProducto(producto);
                    if (string.IsNullOrWhiteSpace(aviso))
                    {
                        actualizados.Add(canal.Nombre);
                    }
                    else
                    {
                        avisos.Add((canal.Nombre, aviso.Trim()));
                    }
                }

                if (!avisos.Any())
                {
                    _dialogService.ShowNotification($"Producto {producto.ProductoId} actualizado en: {string.Join(", ", actualizados)}");
                    return;
                }

                string texto = avisos.Count == 1 && !actualizados.Any()
                    ? avisos[0].Aviso
                    : string.Join(Environment.NewLine + Environment.NewLine, avisos.Select(a => $"{a.Canal}: {a.Aviso}"));
                if (actualizados.Any())
                {
                    texto += $"{Environment.NewLine}{Environment.NewLine}Sí se ha actualizado en: {string.Join(", ", actualizados)}";
                }
                _dialogService.ShowNotification(TITULO_AVISO_TIENDA, texto);
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }



        public RelayCommand AnnadirProductoCommand { get; private set; }
        public bool CanAnnadirProducto() => !string.IsNullOrEmpty(ProductoBuscar);
        private async void OnAnnadirProducto() => await OnAnnadirProductoAsync();

        internal async Task OnAnnadirProductoAsync()
        {
            // Nesto#363: el handler del comando es `async void`, así que cualquier
            // excepción no capturada termina la aplicación WPF. Antes pasaba con
            // `.First(...)` cuando el ProductoId devuelto por la API no coincidía
            // exactamente con el input (por trim de la API). El producto devuelto
            // YA es el que acabamos de añadir; no hace falta volver a buscarlo.
            try
            {
                var productoNuevo = await _servicio.AddProductoAsync(ProductoBuscar);
                if (ProductosSinVistoBueno == null)
                {
                    ProductosSinVistoBueno = new ObservableCollection<ProductoCanalExterno>();
                }
                ProductosSinVistoBueno.Add(productoNuevo);
                ProductoSeleccionado = productoNuevo;
                ProductoBuscar = string.Empty;
                // Incidencia 1586: el alta también pasa por la puerta de publicación de la tienda.
                if (!string.IsNullOrWhiteSpace(productoNuevo?.Aviso))
                {
                    _dialogService.ShowNotification(TITULO_AVISO_TIENDA, productoNuevo.Aviso);
                }
            }
            catch (ProductoYaEnListaTiendaException ex)
            {
                // Incidencia 1586: ya estaba en la lista (409). En vez de dar error, se abre su ficha como con Intro en «Buscar»;
                // si no se puede leer, se le dice cómo abrirla.
                ProductoCanalExterno existente = null;
                try
                {
                    existente = await _servicio.GetProductoAsync(ex.ProductoId);
                }
                catch (Exception)
                {
                }
                if (existente == null)
                {
                    _dialogService.ShowError(ex.Message);
                    return;
                }
                ProductoSeleccionado = existente;
                _dialogService.ShowNotification($"El producto {ex.ProductoId} ya estaba en la lista de la tienda: se ha abierto su ficha.");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        public RelayCommand BuscarProductoCommand { get; private set; }
        private async void OnBuscarProducto()
        {
            try
            {
                await BuscarProductoAsync();
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        /// <summary>
        /// Intro en «Buscar»: por la referencia exacta y, si no es ninguna, como código de barras (Nesto#647): uno → ese;
        /// varios → se pregunta cuál es (el selector común); si se cancela, no se carga nada.
        /// </summary>
        public async Task BuscarProductoAsync()
        {
            string texto = ProductoBuscar?.Trim();
            ProductoCanalExterno producto = await _servicio.GetProductoAsync(ProductoBuscar);
            if (producto == null && !string.IsNullOrEmpty(texto) && _servicioProducto != null)
            {
                var candidatos = await _servicioProducto.BuscarProductosPorCodigoBarras(texto);
                string elegido = await ElectorProductoCodigoBarras.ElegirAsync(_dialogService, candidatos, texto);
                if (!string.IsNullOrEmpty(elegido) && !string.Equals(elegido, texto, StringComparison.OrdinalIgnoreCase))
                {
                    ProductoBuscar = elegido;
                    producto = await _servicio.GetProductoAsync(elegido);
                }
            }
            ProductoSeleccionado = producto;
        }

        public RelayCommand<ProductoCanalExterno> GuardarCambiosCommand { get; private set; }
        private bool CanGuardarCambios(ProductoCanalExterno producto) => producto?.IsDirty ?? false;
        private async void OnGuardarCambios(ProductoCanalExterno producto) => await OnGuardarCambiosAsync(producto);

        internal async Task OnGuardarCambiosAsync(ProductoCanalExterno producto)
        {
            try
            {
                // Incidencia 1586: guardar también publica en la tienda; si la API avisa de que no, se dice.
                string aviso = await _servicio.SaveProductoAsync(producto);
                if (!string.IsNullOrWhiteSpace(aviso))
                {
                    _dialogService.ShowNotification(TITULO_AVISO_TIENDA, aviso);
                    return;
                }
                _dialogService.ShowNotification($"Producto {producto.ProductoId} guardado correctamente");
            }
            catch (Exception ex)
            {
                _dialogService.ShowError(ex.Message);
            }
        }

        public RelayCommand PonerVistoBuenoCommand { get; private set; }
        public bool CanPonerVistoBueno()
        {
            if (ProductoSeleccionado == null)
            {
                return false;
            }

            return ProductoSeleccionado.VistoBueno == false;
        }
        private void OnPonerVistoBueno()
        {
            ProductoSeleccionado.VistoBueno = true;
        }


        #endregion Comandos


        private async Task LoadProductosAsync()
        {
            ProductosSinVistoBueno = new ObservableCollection<ProductoCanalExterno>(await _servicio.GetProductosSinVistoBuenoNumeroAsync());
        }

        private void ProductoSeleccionado_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            ActualizarProductoCommand.NotifyCanExecuteChanged();
            GuardarCambiosCommand.NotifyCanExecuteChanged();
        }
    }
}

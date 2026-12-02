using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace Nesto.Modules.Producto.Models
{
    public class KitContienePerteneceModel : ObservableObject
    {
        /// <summary>Lo que dice la API cuando la línea es un componente del kit (las otras, «Pertenece», son kits que lo llevan).</summary>
        public const string CONTIENE = "Contiene";

        public string ContienePertenece { get; set; }
        public string ProductoId { get; set; }
        public string Nombre { get; set; }
        public int Cantidad { get; set; }

        public bool EsComponente => ContienePertenece?.Trim() == CONTIENE;

        // Sugerencia 1555: lo que pinta la pestaña «Kit» con lo disponible de cada producto (null = no se ha podido leer)

        private int? _disponible;
        /// <summary>Unidades disponibles en el almacén con el que se monta el kit.</summary>
        public int? Disponible
        {
            get => _disponible;
            set => SetProperty(ref _disponible, value);
        }

        private int? _disponibleTodosLosAlmacenes;
        /// <summary>Unidades disponibles contando también los demás almacenes.</summary>
        public int? DisponibleTodosLosAlmacenes
        {
            get => _disponibleTodosLosAlmacenes;
            set => SetProperty(ref _disponibleTodosLosAlmacenes, value);
        }

        private int? _stockFisico;
        /// <summary>
        /// Stock físico (sin descontar lo comprometido en pedidos): el mayor entre el de mi almacén y el de todos los almacenes. Es lo
        /// que decide el naranja. La API de disponibles no trae lo pendiente de recibir del proveedor: en el kit no hay azul.
        /// </summary>
        public int? StockFisico
        {
            get => _stockFisico;
            set => SetProperty(ref _stockFisico, value);
        }

        private string _ayudaDisponible;
        /// <summary>El desglose por almacén, para el tooltip.</summary>
        public string AyudaDisponible
        {
            get => _ayudaDisponible;
            set
            {
                if (SetProperty(ref _ayudaDisponible, value))
                {
                    OnPropertyChanged(nameof(AyudaDisponibleConColor));
                }
            }
        }

        private Brush _colorStock = SystemColors.ControlTextBrush;
        /// <summary>El de la plantilla de venta (verde, rosa, naranja, rojo); el color normal del texto si no hay nada que comprobar.</summary>
        public Brush ColorStock
        {
            get => _colorStock;
            set => SetProperty(ref _colorStock, value ?? SystemColors.ControlTextBrush);
        }

        private string _textoColorStock;
        /// <summary>Qué significa el color de la línea (tooltip); null si no tiene color.</summary>
        public string TextoColorStock
        {
            get => _textoColorStock;
            set
            {
                if (SetProperty(ref _textoColorStock, value))
                {
                    OnPropertyChanged(nameof(AyudaDisponibleConColor));
                }
            }
        }

        /// <summary>El tooltip de la celda «Disponible»: qué significa el color y el desglose por almacén.</summary>
        public string AyudaDisponibleConColor =>
            string.IsNullOrEmpty(TextoColorStock) ? AyudaDisponible
            : string.IsNullOrEmpty(AyudaDisponible) ? TextoColorStock
            : TextoColorStock + System.Environment.NewLine + System.Environment.NewLine + AyudaDisponible;
    }
}

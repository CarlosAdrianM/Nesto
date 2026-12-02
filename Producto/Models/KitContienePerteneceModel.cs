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

        private string _ayudaDisponible;
        /// <summary>El desglose por almacén, para el tooltip.</summary>
        public string AyudaDisponible
        {
            get => _ayudaDisponible;
            set => SetProperty(ref _ayudaDisponible, value);
        }

        private Brush _colorStock = SystemColors.ControlTextBrush;
        /// <summary>El de la plantilla de venta (verde, rosa, rojo); el color normal del texto si no hay nada que comprobar.</summary>
        public Brush ColorStock
        {
            get => _colorStock;
            set => SetProperty(ref _colorStock, value ?? SystemColors.ControlTextBrush);
        }
    }
}

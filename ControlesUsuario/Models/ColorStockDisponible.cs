using System.Windows.Media;

namespace ControlesUsuario.Models
{
    /// <summary>
    /// Sugerencia 1555 (Carlos, 02/12/26): el color del stock de una línea, UNO para la plantilla de venta y para los componentes de la
    /// pestaña «Kit» de la ficha de producto (antes vivía solo en LineaPlantillaVenta.colorStock):
    /// - verde: lo hay disponible en mi almacén;
    /// - rosa (DeepPink): no en mi almacén, pero sí contando los demás;
    /// - rojo: ni sumando todos los almacenes.
    /// En la plantilla había además un azul («lo cubre lo pendiente de recibir del proveedor») y un naranja («hay stock físico pero está
    /// comprometido»), pero el rojo se comprobaba antes y nunca llegaban a salir (lo dicen los tests de LineaPlantillaVenta). No están aquí.
    /// </summary>
    public static class ColorStockDisponible
    {
        public static Brush Calcular(int necesario, int disponibleMiAlmacen, int disponibleTodosLosAlmacenes)
        {
            if (disponibleTodosLosAlmacenes < necesario)
            {
                return Brushes.Red;
            }
            if (disponibleMiAlmacen >= necesario)
            {
                return Brushes.Green;
            }
            return Brushes.DeepPink;
        }
    }
}

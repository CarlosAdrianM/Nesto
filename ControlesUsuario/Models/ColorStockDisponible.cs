using System.Windows.Media;

namespace ControlesUsuario.Models
{
    /// <summary>Lo que dice el color del stock de una línea (ver <see cref="ColorStockDisponible"/>).</summary>
    public enum NivelStockDisponible
    {
        /// <summary>Verde: lo hay disponible en mi almacén.</summary>
        MiAlmacen,
        /// <summary>Rosa: no en mi almacén, pero sí contando los demás.</summary>
        OtrosAlmacenes,
        /// <summary>Azul: no lo hay disponible, pero con lo pendiente de recibir del proveedor llega.</summary>
        PendienteRecibir,
        /// <summary>Naranja: no llega con lo disponible, pero hay stock físico suficiente que está comprometido en otros pedidos.</summary>
        Comprometido,
        /// <summary>Rojo: ni lo hay ni está pedido.</summary>
        NoHay
    }

    /// <summary>
    /// Sugerencia 1555 (Carlos, 02/12/26): el color del stock de una línea, UNO para la plantilla de venta y para los componentes de la
    /// pestaña «Kit» de la ficha de producto (antes vivía solo en LineaPlantillaVenta.colorStock). LA REGLA, pura, en este orden:
    /// - verde: lo hay disponible en mi almacén;
    /// - rosa (DeepPink): no en mi almacén, pero sí contando los demás;
    /// - azul: no lo hay disponible, pero con lo disponible más lo pendiente de recibir del proveedor llega;
    /// - naranja oscuro: no llega con lo disponible, pero hay stock físico suficiente (en mi almacén o entre todos) comprometido en otros
    ///   pedidos;
    /// - rojo: ni lo hay ni está pedido.
    /// Carlos (02/12/26) recuperó el azul y el naranja, que en la plantilla nunca salían porque el rojo se comprobaba antes. Cuando se
    /// cumplen los dos, gana el AZUL: al vendedor lo que le sirve es saber si se lo puede prometer al cliente, y lo pendiente de recibir
    /// llega para él; el stock comprometido es de otros pedidos y solo serviría si se liberase. El tooltip del azul lo menciona.
    /// El stock físico y lo pendiente de recibir son opcionales: sin ese dato (null) no se pinta ni naranja ni azul.
    /// </summary>
    public static class ColorStockDisponible
    {
        public static NivelStockDisponible CalcularNivel(int necesario, int disponibleMiAlmacen, int disponibleTodosLosAlmacenes,
            int? stockFisico = null, int? pendienteRecibir = null)
        {
            if (disponibleMiAlmacen >= necesario)
            {
                return NivelStockDisponible.MiAlmacen;
            }
            if (disponibleTodosLosAlmacenes >= necesario)
            {
                return NivelStockDisponible.OtrosAlmacenes;
            }
            if (LlegaConLoPendiente(necesario, disponibleTodosLosAlmacenes, pendienteRecibir))
            {
                return NivelStockDisponible.PendienteRecibir;
            }
            if (HayFisicoComprometido(necesario, stockFisico))
            {
                return NivelStockDisponible.Comprometido;
            }
            return NivelStockDisponible.NoHay;
        }

        public static Brush Calcular(int necesario, int disponibleMiAlmacen, int disponibleTodosLosAlmacenes,
            int? stockFisico = null, int? pendienteRecibir = null)
        {
            return ColorDe(CalcularNivel(necesario, disponibleMiAlmacen, disponibleTodosLosAlmacenes, stockFisico, pendienteRecibir));
        }

        public static Brush ColorDe(NivelStockDisponible nivel)
        {
            switch (nivel)
            {
                case NivelStockDisponible.MiAlmacen: return Brushes.Green;
                case NivelStockDisponible.OtrosAlmacenes: return Brushes.DeepPink;
                case NivelStockDisponible.PendienteRecibir: return Brushes.Blue;
                case NivelStockDisponible.Comprometido: return Brushes.DarkOrange;
                default: return Brushes.Red;
            }
        }

        /// <summary>Qué significa el color de esa línea, para el tooltip.</summary>
        public static string Explicacion(int necesario, int disponibleMiAlmacen, int disponibleTodosLosAlmacenes,
            int? stockFisico = null, int? pendienteRecibir = null)
        {
            NivelStockDisponible nivel = CalcularNivel(necesario, disponibleMiAlmacen, disponibleTodosLosAlmacenes, stockFisico, pendienteRecibir);
            switch (nivel)
            {
                case NivelStockDisponible.MiAlmacen:
                    return "Verde: hay disponible en su almacén.";
                case NivelStockDisponible.OtrosAlmacenes:
                    return "Rosa: no hay bastante disponible en su almacén, pero sí contando los demás almacenes.";
                case NivelStockDisponible.PendienteRecibir:
                    return "Azul: no hay bastante disponible, pero con lo pendiente de recibir del proveedor llega."
                        + (HayFisicoComprometido(necesario, stockFisico)
                            ? " Además hay stock físico, pero está comprometido en otros pedidos."
                            : string.Empty);
                case NivelStockDisponible.Comprometido:
                    return "Naranja: hay stock físico, pero está comprometido en otros pedidos; con lo disponible no llega.";
                default:
                    string texto = "Rojo: no hay bastante disponible, ni contando los demás almacenes";
                    if (pendienteRecibir.HasValue)
                    {
                        texto += ", ni con lo pendiente de recibir del proveedor";
                    }
                    if (stockFisico.HasValue)
                    {
                        texto += ", ni contando el stock comprometido en otros pedidos";
                    }
                    return texto + ".";
            }
        }

        private static bool LlegaConLoPendiente(int necesario, int disponibleTodosLosAlmacenes, int? pendienteRecibir)
        {
            // El disponible puede ser negativo (hay más pedido que stock): lo pendiente cubre primero eso
            return pendienteRecibir.HasValue && pendienteRecibir.Value > 0 && disponibleTodosLosAlmacenes + pendienteRecibir.Value >= necesario;
        }

        private static bool HayFisicoComprometido(int necesario, int? stockFisico)
        {
            return stockFisico.HasValue && stockFisico.Value > 0 && stockFisico.Value >= necesario;
        }
    }
}

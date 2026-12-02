using ControlesUsuario.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modules.Producto.Models
{
    /// <summary>
    /// Sugerencia 1555 (Carlos, 02/12/26): en la pestaña «Kit» de la ficha, cuántos kits se pueden montar con lo disponible y de qué
    /// color va cada componente (el de la plantilla de venta, <see cref="ColorStockDisponible"/>; sin el azul, porque la API de
    /// disponibles no trae lo pendiente de recibir del proveedor). LA REGLA, pura: Nesto no recalcula
    /// el disponible (lo da la API), solo lo reparte entre las líneas y cuenta.
    /// </summary>
    public static class ReglaDisponibleKit
    {
        /// <summary>Pone a cada línea su disponible en <paramref name="almacen"/>, el de todos los almacenes y el desglose. Sin datos, a null.</summary>
        public static void PonerDisponibles(IEnumerable<KitContienePerteneceModel> lineas, IEnumerable<DisponibleProducto> disponibles, string almacen)
        {
            Dictionary<string, DisponibleProducto> porProducto = (disponibles ?? Enumerable.Empty<DisponibleProducto>())
                .Where(d => !string.IsNullOrWhiteSpace(d?.Producto))
                .GroupBy(d => d.Producto.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (KitContienePerteneceModel linea in lineas ?? Enumerable.Empty<KitContienePerteneceModel>())
            {
                if (linea == null)
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(linea.ProductoId) || !porProducto.TryGetValue(linea.ProductoId.Trim(), out DisponibleProducto disponible))
                {
                    linea.Disponible = null;
                    linea.DisponibleTodosLosAlmacenes = null;
                    linea.StockFisico = null;
                    linea.AyudaDisponible = null;
                    continue;
                }
                List<DisponibleAlmacen> almacenes = disponible.Almacenes ?? new List<DisponibleAlmacen>();
                int enMiAlmacen = almacenes
                    .Where(a => string.Equals(a?.Almacen?.Trim(), almacen?.Trim(), StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.CantidadDisponible)
                    .FirstOrDefault();
                linea.Disponible = enMiAlmacen;
                // El de la empresa no suma lo que está viniendo por reposición; el de mi almacén sí: nunca menos que el mío
                linea.DisponibleTodosLosAlmacenes = Math.Max(disponible.CantidadDisponibleTotal, enMiAlmacen);
                // El naranja: stock físico (sin restar lo comprometido), el de mi almacén o el de todos, el mayor
                int fisicoMiAlmacen = almacenes
                    .Where(a => string.Equals(a?.Almacen?.Trim(), almacen?.Trim(), StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.Stock)
                    .FirstOrDefault();
                linea.StockFisico = Math.Max(fisicoMiAlmacen, almacenes.Where(a => a != null).Sum(a => a.Stock));
                linea.AyudaDisponible = "Disponible por almacén:" + Environment.NewLine
                    + string.Join(Environment.NewLine, almacenes.Where(a => a != null).Select(a => $"{a.Almacen?.Trim()}: {a.CantidadDisponible}"))
                    + Environment.NewLine + $"Entre todos: {linea.DisponibleTodosLosAlmacenes}";
            }
        }

        /// <summary>
        /// El color de cada componente para montar <paramref name="kitsAMontar"/> kits: necesita Cantidad por kit × kits. Desmontando
        /// (negativo) o sin cantidad no hay nada que comprobar; tampoco en las líneas «Pertenece» ni sin disponible leído.
        /// </summary>
        public static void PintarLineas(IEnumerable<KitContienePerteneceModel> lineas, int kitsAMontar)
        {
            foreach (KitContienePerteneceModel linea in lineas ?? Enumerable.Empty<KitContienePerteneceModel>())
            {
                if (linea == null)
                {
                    continue;
                }
                if (kitsAMontar <= 0 || !linea.EsComponente || linea.Disponible == null || linea.DisponibleTodosLosAlmacenes == null)
                {
                    linea.ColorStock = null;
                    linea.TextoColorStock = null;
                    continue;
                }
                int necesario = linea.Cantidad * kitsAMontar;
                // Sin lo pendiente de recibir del proveedor (GET api/Productos/Disponibles no lo trae): aquí no sale el azul
                linea.ColorStock = ColorStockDisponible.Calcular(necesario, linea.Disponible.Value, linea.DisponibleTodosLosAlmacenes.Value,
                    linea.StockFisico);
                linea.TextoColorStock = ColorStockDisponible.Explicacion(necesario, linea.Disponible.Value, linea.DisponibleTodosLosAlmacenes.Value,
                    linea.StockFisico);
            }
        }

        /// <summary>
        /// Kits que se pueden montar: el mínimo, entre los componentes, de disponible ÷ cantidad por kit, hacia abajo (la fórmula de
        /// NestoAPI#412). Una cantidad por kit de 0 o negativa no limita. Null si no hay componentes con el disponible leído.
        /// <paramref name="limitante"/> es el primero de la lista que marca ese mínimo.
        /// </summary>
        public static int? KitsMontables(IEnumerable<KitContienePerteneceModel> lineas, bool todosLosAlmacenes, out KitContienePerteneceModel limitante)
        {
            limitante = null;
            List<KitContienePerteneceModel> componentes = (lineas ?? Enumerable.Empty<KitContienePerteneceModel>())
                .Where(l => l != null && l.EsComponente && l.Cantidad > 0)
                .ToList();
            if (componentes.Count == 0 || componentes.Any(l => l.Disponible == null || l.DisponibleTodosLosAlmacenes == null))
            {
                return null;
            }
            int? minimo = null;
            foreach (KitContienePerteneceModel componente in componentes)
            {
                int disponible = todosLosAlmacenes ? componente.DisponibleTodosLosAlmacenes.Value : componente.Disponible.Value;
                int montables = Math.Max(disponible, 0) / componente.Cantidad;
                if (minimo == null || montables < minimo)
                {
                    minimo = montables;
                    limitante = componente;
                }
            }
            return minimo;
        }

        /// <summary>«Se pueden montar N kits con lo disponible en ALG (M contando los demás almacenes)»; con 0, qué falta. Null si no se sabe.</summary>
        public static string TextoKitsMontables(IEnumerable<KitContienePerteneceModel> lineas, string almacen)
        {
            List<KitContienePerteneceModel> lista = (lineas ?? Enumerable.Empty<KitContienePerteneceModel>()).ToList();
            int? enMiAlmacen = KitsMontables(lista, false, out KitContienePerteneceModel limitante);
            int? entreTodos = KitsMontables(lista, true, out _);
            if (enMiAlmacen == null || entreTodos == null)
            {
                return null;
            }
            string texto = $"Se pueden montar {enMiAlmacen} {(enMiAlmacen == 1 ? "kit" : "kits")} con lo disponible en {almacen?.Trim()}";
            if (entreTodos > enMiAlmacen)
            {
                texto += $" ({entreTodos} contando los demás almacenes)";
            }
            if (enMiAlmacen == 0 && limitante != null)
            {
                texto += $". Falta primero el {limitante.ProductoId?.Trim()} ({limitante.Nombre?.Trim()}): "
                    + $"hay {limitante.Disponible} y cada kit lleva {limitante.Cantidad}";
            }
            return texto;
        }
    }
}

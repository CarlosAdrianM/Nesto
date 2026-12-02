using ControlesUsuario.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Windows.Media;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Sugerencia 1555 y decisión de Carlos (02/12/26): verde → rosa → azul/naranja → rojo. Si se cumplen el azul y el naranja a la vez,
    /// gana el azul (lo pendiente de recibir llega para este pedido; el stock comprometido es de otros).
    /// </summary>
    [TestClass]
    public class ColorStockDisponibleTests
    {
        [TestMethod]
        public void Verde_SiLoHayEnMiAlmacen()
        {
            Assert.AreEqual(NivelStockDisponible.MiAlmacen, ColorStockDisponible.CalcularNivel(5, 5, 20, 30, 10));
            Assert.AreEqual(Brushes.Green, ColorStockDisponible.Calcular(5, 5, 20));
        }

        [TestMethod]
        public void Rosa_SiLoHayContandoLosDemasAlmacenes()
        {
            Assert.AreEqual(Brushes.DeepPink, ColorStockDisponible.Calcular(5, 2, 5, 30, 10));
        }

        [TestMethod]
        public void Azul_SiConLoPendienteDeRecibirLlega()
        {
            Assert.AreEqual(Brushes.Blue, ColorStockDisponible.Calcular(10, 2, 4, null, 6));
            StringAssert.StartsWith(ColorStockDisponible.Explicacion(10, 2, 4, null, 6), "Azul:");
        }

        [TestMethod]
        public void Azul_ElDisponibleNegativoSeCubrePrimero()
        {
            // Hay más pedido que stock (−5): lo pendiente (12) cubre primero eso y quedan 7, que no llegan a 10
            Assert.AreEqual(Brushes.Red, ColorStockDisponible.Calcular(10, -5, -5, null, 12));
            Assert.AreEqual(Brushes.Blue, ColorStockDisponible.Calcular(10, -5, -5, null, 15));
        }

        [TestMethod]
        public void Naranja_SiHayStockFisicoComprometido()
        {
            Assert.AreEqual(Brushes.DarkOrange, ColorStockDisponible.Calcular(10, 2, 4, 10, 0));
            StringAssert.StartsWith(ColorStockDisponible.Explicacion(10, 2, 4, 10, 0), "Naranja:");
        }

        [TestMethod]
        public void AzulYNaranjaALaVez_GanaElAzul_YElTooltipMencionaElComprometido()
        {
            Assert.AreEqual(NivelStockDisponible.PendienteRecibir, ColorStockDisponible.CalcularNivel(10, 2, 4, 15, 20));
            StringAssert.Contains(ColorStockDisponible.Explicacion(10, 2, 4, 15, 20), "comprometido en otros pedidos");
        }

        [TestMethod]
        public void Rojo_SiNiHayNiEstaPedido()
        {
            Assert.AreEqual(Brushes.Red, ColorStockDisponible.Calcular(10, 2, 4, 9, 5));
            string texto = ColorStockDisponible.Explicacion(10, 2, 4, 9, 5);
            StringAssert.StartsWith(texto, "Rojo:");
            StringAssert.Contains(texto, "pendiente de recibir");
        }

        [TestMethod]
        public void SinDatosDeFisicoNiPendiente_SoloVerdeRosaORojo()
        {
            // Como antes de recuperar los dos colores: el kit no tiene lo pendiente de recibir
            Assert.AreEqual(Brushes.Red, ColorStockDisponible.Calcular(10, 2, 4));
            string texto = ColorStockDisponible.Explicacion(10, 2, 4);
            Assert.IsFalse(texto.Contains("pendiente de recibir"), "Sin ese dato no se habla de él");
        }

        [TestMethod]
        public void SinStockFisicoNiPendiente_NoHayNaranjaNiAzulConCero()
        {
            // Con 0 de stock físico y 0 pendiente no hay nada comprometido ni pedido: rojo
            Assert.AreEqual(Brushes.Red, ColorStockDisponible.Calcular(1, -1, -1, 0, 0));
        }
    }
}

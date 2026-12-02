using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json;
using System.Collections.Generic;

namespace PedidoVentaTests
{
    /// <summary>
    /// 02/12/26 (caso del 01/12/26): la línea del detalle del pedido enseña de dónde sale el descuento del producto («Descuento por
    /// Outlet») cuando lo trae GET api/Productos. Solo de pantalla: no cambia el descuento ni se guarda.
    /// </summary>
    [TestClass]
    public class MotivoDescuentoLineaTests
    {
        private static LineaPedidoVentaWrapper Linea()
            => new LineaPedidoVentaWrapper(new LineaPedidoVentaDTO { tipoLinea = 1, Producto = "44709", Cantidad = 1, AplicarDescuento = true, DescuentoProducto = 0.2M });

        [TestMethod]
        public void MotivoDescuento_SeEnsennaConSuAyudaYAvisaALaPantalla()
        {
            var linea = Linea();
            var cambiadas = new List<string>();
            linea.PropertyChanged += (s, e) => cambiadas.Add(e.PropertyName);

            linea.MotivoDescuento = " Descuento por Outlet ";

            Assert.AreEqual("Descuento por Outlet", linea.MotivoDescuento);
            StringAssert.StartsWith(linea.AyudaMotivoDescuento, "Descuento por Outlet:");
            CollectionAssert.Contains(cambiadas, nameof(LineaPedidoVentaWrapper.MotivoDescuento));
            CollectionAssert.Contains(cambiadas, nameof(LineaPedidoVentaWrapper.AyudaMotivoDescuento));
            Assert.AreEqual(0.2M, linea.DescuentoProducto, "no toca el descuento");
        }

        [TestMethod]
        public void MotivoDescuento_VacioONull_NoSeEnsenna()
        {
            var linea = Linea();
            linea.MotivoDescuento = "Descuento por Outlet";

            linea.MotivoDescuento = null;

            Assert.IsNull(linea.MotivoDescuento);
            Assert.IsNull(linea.AyudaMotivoDescuento);
            linea.MotivoDescuento = "   ";
            Assert.IsNull(linea.MotivoDescuento);
        }

        [TestMethod]
        public void MotivoDescuento_NoViajaEnElModeloQueSeGuarda()
        {
            var linea = Linea();
            linea.MotivoDescuento = "Descuento por Outlet";

            string json = JsonConvert.SerializeObject(linea.Model);

            Assert.IsFalse(json.Contains("Descuento por Outlet"));
        }
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.PlantillaVenta;
using Newtonsoft.Json;
using System.Collections.Generic;

namespace PlantillaVentaTests
{
    /// <summary>
    /// 02/12/26 (caso del 01/12/26, un 20 % de Outlet «que yo no le he puesto»): GET PlantillaVentas/CargarPrecio trae de dónde sale
    /// el descuento (MotivoDescuento/OrigenDescuento, en PascalCase aunque el resto vaya en minúscula) y la línea de la plantilla lo
    /// enseña. Solo de pantalla.
    /// </summary>
    [TestClass]
    public class MotivoDescuentoPlantillaTests
    {
        [TestMethod]
        public void PrecioProductoDTO_LeeElMotivoEnPascalCase()
        {
            var dto = JsonConvert.DeserializeObject<PrecioProductoDTO>(
                "{\"precio\":10,\"descuento\":0.2,\"aplicarDescuento\":true,\"MotivoDescuento\":\"Descuento por Outlet\",\"OrigenDescuento\":\"Outlet\"}");

            Assert.AreEqual(0.2M, dto.descuento);
            Assert.AreEqual("Descuento por Outlet", dto.MotivoDescuento);
            Assert.AreEqual("Outlet", dto.OrigenDescuento);
        }

        [TestMethod]
        public void PrecioProductoDTO_ApiAnterior_SinMotivo()
        {
            var dto = JsonConvert.DeserializeObject<PrecioProductoDTO>("{\"precio\":10,\"descuento\":0.1,\"aplicarDescuento\":true}");

            Assert.IsNull(dto.MotivoDescuento);
        }

        [TestMethod]
        public void Linea_MotivoDescuento_ConAyudaYSinTocarElDescuento()
        {
            var linea = new LineaPlantillaVenta { producto = "44709", cantidad = 1, precio = 10M, aplicarDescuento = true, descuentoProducto = 0.2M, descuento = 0.2M };
            var cambiadas = new List<string>();
            linea.PropertyChanged += (s, e) => cambiadas.Add(e.PropertyName);

            linea.motivoDescuento = "Descuento de la campaña Black Friday";

            Assert.AreEqual("Descuento de la campaña Black Friday", linea.motivoDescuento);
            StringAssert.StartsWith(linea.ayudaMotivoDescuento, "Descuento de la campaña Black Friday:");
            CollectionAssert.Contains(cambiadas, nameof(LineaPlantillaVenta.ayudaMotivoDescuento));
            Assert.AreEqual(0.2M, linea.descuento);
            Assert.AreEqual(0.2M, linea.descuentoProducto);
        }

        [TestMethod]
        public void Linea_MotivoDescuento_NoSeGuardaEnElBorrador()
        {
            var linea = new LineaPlantillaVenta { producto = "44709", cantidad = 1, precio = 10M };
            linea.motivoDescuento = "Descuento por Outlet";

            string json = JsonConvert.SerializeObject(linea);

            Assert.IsFalse(json.Contains("Descuento por Outlet"));
            linea.motivoDescuento = null;
            Assert.IsNull(linea.ayudaMotivoDescuento);
        }
    }
}

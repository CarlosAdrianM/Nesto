using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FakeItEasy;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;

namespace PedidoCompraTests
{
    [TestClass]
    public class PedidoCompraWrapperTests
    {
        [TestMethod]
        public void PlazosPago_ConElRellenoDeLaColumna_SeLeeSinEspacios()
        {
            // Incidencia 1764 (Manuel, 22/12/26): «1/30      » no casaba con la lista del selector y salía «ya no está permitido».
            var sut = new PedidoCompraWrapper(new PedidoCompraDTO { Empresa = "1", Proveedor = "123", PlazosPago = "1/30      " }, A.Fake<IPedidoCompraService>());

            Assert.AreEqual("1/30", sut.PlazosPago);
        }
    }
}

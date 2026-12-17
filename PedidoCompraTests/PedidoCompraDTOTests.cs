using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.PedidoCompra.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    [TestClass]
    public class PedidoCompraDTOTests
    {
        [TestMethod]
        public void PedidoCompraDTO_SiAlCargarElPedidoHayUnaOfertaYaCreada_LaSegundaLineaVaAPrecioCero()
        {
            // Arrange
            var pedido = new PedidoCompraDTO();
            var lineaCobrada = new LineaPedidoCompraDTO
            {
                Cantidad = 3,
                PrecioUnitario = 10
            };
            var lineaRegalo = new LineaPedidoCompraDTO
            {
                Cantidad = 1,
                PrecioUnitario = 0
            };
            var descuentos = new List<DescuentoCantidadCompra> {
                new DescuentoCantidadCompra
                {
                    CantidadMinima = 0,
                    Descuento = .5M,
                    Precio = 5
                }
            };
            var ofertas = new List<OfertaCompra> {
                new OfertaCompra
                {
                    CantidadCobrada = 3,
                    CantidadRegalo = 1
                }
            };
            lineaCobrada.Descuentos = descuentos;
            lineaRegalo.Descuentos = descuentos;
            lineaCobrada.Ofertas = ofertas;
            lineaRegalo.Ofertas = ofertas;

            // Act
            lineaCobrada.Cantidad = 12;

            // Assert
            Assert.AreEqual(0, lineaRegalo.BaseImponible);
        }
    
        // ===== NestoAPI#933: el total como la factura (IVA redondeado por tipo) =====

        private static LineaPedidoCompraDTO Linea(decimal precio, decimal iva, decimal recargo = 0)
            => new LineaPedidoCompraDTO { Cantidad = 1, PrecioUnitario = precio, PorcentajeIva = iva, PorcentajeRecargoEquivalencia = recargo, AplicarDescuento = false };

        // Líneas reales de LinPedidoCmp (17/12/26): el Total de la BD ya resta el IRPF
        [TestMethod]
        public void Total_ProfesionalConIrpf_RestaElIrpfComoLaBD()
        {
            LineaPedidoCompraDTO linea = Linea(2625M, 0M);
            linea.PorcentajeIrpf = 0.15M;
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { linea } };

            Assert.AreEqual(2231.25M, linea.Total, "Como LinPedidoCmp.Total");
            Assert.AreEqual(393.75M, pedido.ImporteIrpf);
            Assert.AreEqual(2625M, pedido.TotalAntesIrpf);
            Assert.AreEqual(2231.25M, pedido.Total);
            string texto = TextosFacturaCompra.TextoIrpf(pedido.ImporteIrpf, pedido.Total);
            StringAssert.Contains(texto, "393,75");
            StringAssert.Contains(texto, "a pagar 2.231,25");
        }

        [TestMethod]
        public void Total_LineaConDescuentoDeProducto_ComoLaBD()
        {
            // Bruto 230,40 con 62,5 %: base 86,40, IVA 18,144 → línea 104,544 y pedido 104,54
            var linea = new LineaPedidoCompraDTO { Cantidad = 1, PrecioUnitario = 230.40M, DescuentoProducto = 0.625M, PorcentajeIva = 0.21M };
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { linea } };

            Assert.AreEqual(86.40M, linea.BaseImponible);
            Assert.AreEqual(104.544M, linea.Total);
            Assert.AreEqual(104.54M, pedido.Total);
            Assert.AreEqual(0M, pedido.ImporteIrpf);
        }

        [TestMethod]
        public void Total_VariosTiposDeIva_RedondeaElIvaPorTipoComoLaFactura()
        {
            // 21 %: 10,02 -> 2,1042 -> 2,10; 10 %: 5,04 -> 0,504 -> 0,50. Sumando el IVA sin redondear salía 17,67.
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { Linea(10.02M, 0.21M), Linea(5.04M, 0.10M) } };

            Assert.AreEqual(17.66M, pedido.Total);
            Assert.AreEqual(15.06M, pedido.BaseImponible);
        }

        [TestMethod]
        public void Total_UnSoloTipo_SumaLasBasesYRedondeaUnaVez()
        {
            // 0,35 + 0,35 = 0,70 -> IVA 0,147 -> 0,15: total 0,85
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { Linea(0.35M, 0.21M), Linea(0.35M, 0.21M) } };

            Assert.AreEqual(0.85M, pedido.Total);
        }

        [TestMethod]
        public void Total_ConRecargo_RedondeaElRecargoPorTipo()
        {
            // 10,02 al 21 % + 5,2 %: IVA 2,10 y recargo 0,52104 -> 0,52
            var pedido = new PedidoCompraDTO { Lineas = new List<LineaPedidoCompraDTO> { Linea(10.02M, 0.21M, 0.052M) } };

            Assert.AreEqual(12.64M, pedido.Total);
        }

        [TestMethod]
        public void Total_SinLineas_Cero()
        {
            Assert.AreEqual(0M, new PedidoCompraDTO().Total);
        }
    }
}

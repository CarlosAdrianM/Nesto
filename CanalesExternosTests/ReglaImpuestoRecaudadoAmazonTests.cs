using FakeItEasy;
using FikaAmazonAPI.AmazonSpApiSDK.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos;
using System.Collections.Generic;
using System.Linq;

namespace CanalesExternosTests
{
    /// <summary>
    /// Caso 932434, novedad 1545 (Carlos 03/12/26): cuando Amazon recauda y remite el impuesto del país de destino
    /// (TaxCollection.Model = MarketplaceFacilitator), el prepago es el OrderTotal menos ese impuesto y las líneas se calculan
    /// sobre el importe sin él. Los importes son los de pedidos reales leídos de la SP-API.
    /// </summary>
    [TestClass]
    public class ReglaImpuestoRecaudadoAmazonTests
    {
        private static OrderItem Linea(string sku, int cantidad, string precio, string impuesto = null, string portes = null,
            string impuestoPortes = null, bool facilitador = false, string divisa = "EUR",
            string descuentoPortes = null, string impuestoDescuentoPortes = null, string impuestoPromocion = null,
            TaxCollection.ModelEnum modelo = TaxCollection.ModelEnum.MarketplaceFacilitator)
        {
            Money M(string importe) => importe == null ? null : new Money { Amount = importe, CurrencyCode = divisa };
            var linea = new OrderItem(
                aSIN: "B0" + sku,
                sellerSKU: sku,
                orderItemId: "OI" + sku,
                title: "Producto " + sku,
                quantityOrdered: cantidad,
                itemPrice: M(precio),
                shippingPrice: M(portes),
                itemTax: M(impuesto),
                shippingTax: M(impuestoPortes),
                shippingDiscount: M(descuentoPortes),
                shippingDiscountTax: M(impuestoDescuentoPortes),
                promotionDiscountTax: M(impuestoPromocion));
            if (facilitador)
            {
                linea.TaxCollection = new TaxCollection(modelo, TaxCollection.ResponsiblePartyEnum.AmazonServicesInc);
            }
            return linea;
        }

        private static CanalExternoPedidosAmazon CrearCanal()
        {
            return new CanalExternoPedidosAmazon(A.Fake<IConfiguracion>(), A.Fake<Nesto.Modulos.CanalesExternos.Interfaces.IClientesPorTelefonoService>());
        }

        private static PedidoCanalExterno Pedido(decimal totalDivisa, decimal cambio)
        {
            var pedido = new PedidoCanalExterno
            {
                PedidoCanalId = "406-0834487-1200319",
                Pedido = new PedidoVentaDTO { comentarios = "406-0834487-1200319 \r\nTOTAL PEDIDO: 59,57 €" },
                TotalPedidoDivisa = totalDivisa,
                CambioDivisasPedido = cambio
            };
            pedido.Pedido.Prepagos.Add(new PrepagoDTO
            {
                Importe = totalDivisa * cambio,
                CuentaContable = "55500000",
                ConceptoAdicional = "Amazon.ch 406-0834487-1200319",
                Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO
            });
            return pedido;
        }

        // ---------- Casos reales: impuesto y prepago ----------

        [TestMethod]
        public void Regresion932434_SuizaFacilitador_PrepagoDe5957Pasa5511()
        {
            var lineas = new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", "0.72", "0.00", facilitador: true) };

            decimal impuesto = ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas);

            Assert.AreEqual(4.46M, impuesto);
            Assert.AreEqual(55.11M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(59.57M, impuesto, 1));
        }

        [TestMethod]
        public void Suiza_406_0404012_9939547_Pasa1065()
        {
            var lineas = new List<OrderItem> { Linea("12345", 1, "11.51", "0.86", facilitador: true) };

            decimal impuesto = ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas);

            Assert.AreEqual(0.86M, impuesto);
            Assert.AreEqual(10.65M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(11.51M, impuesto, 1));
        }

        [TestMethod]
        public void ReinoUnido_203_5194316_4233959_ConPortes_RestaImpuestoDeProductoYPortesYCambia()
        {
            var lineas = new List<OrderItem> { Linea("12345", 1, "15.31", "2.55", "4.49", "0.75", facilitador: true, divisa: "GBP") };

            decimal impuesto = ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas);

            Assert.AreEqual(3.30M, impuesto);
            Assert.AreEqual(16.50M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(19.80M, impuesto, 1));
            // 16,50 GBP × 1,1976 = 19,7604 → 19,76 €
            Assert.AreEqual(19.76M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(19.80M, impuesto, 1.1976M));
        }

        [TestMethod]
        public void ReinoUnido_202_7415887_8798760_Pasa3157PorCambio()
        {
            var lineas = new List<OrderItem> { Linea("12345", 1, "37.89", "6.32", facilitador: true, divisa: "GBP") };

            decimal impuesto = ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas);

            Assert.AreEqual(6.32M, impuesto);
            Assert.AreEqual(31.57M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(37.89M, impuesto, 1));
            // 31,57 × 1,15 = 36,3055 → 36,31 (AwayFromZero)
            Assert.AreEqual(36.31M, ReglaImpuestoRecaudadoAmazon.ImportePrepago(37.89M, impuesto, 1.15M));
        }

        [TestMethod]
        public void ReinoUnido_206_1745480_1617104_SinTaxCollection_NoSeRestaNada()
        {
            var lineas = new List<OrderItem> { Linea("12345", 1, "19.40", "0.00", divisa: "GBP") };

            Assert.AreEqual(0M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas));
        }

        [TestMethod]
        public void Francia_171_6791115_6660322_SinTaxCollection_NoSeRestaNada()
        {
            var lineas = new List<OrderItem> { Linea("12345", 1, "24.20", "0.00") };

            Assert.AreEqual(0M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas));
        }

        [TestMethod]
        public void SinFacilitador_ConItemTax_NoSeRestaNada()
        {
            // Un ItemTax distinto de 0 sin facilitador es IVA nuestro: no se toca
            var lineas = new List<OrderItem> { Linea("12345", 1, "12.10", "2.10") };

            Assert.AreEqual(0M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas));
        }

        [TestMethod]
        public void Facilitador_RestaLosImpuestosDeLosDescuentos()
        {
            var lineas = new List<OrderItem>
            {
                Linea("12345", 1, "20.00", "3.00", "5.00", "1.00", facilitador: true,
                    descuentoPortes: "5.00", impuestoDescuentoPortes: "1.00", impuestoPromocion: "0.50")
            };

            Assert.AreEqual(2.50M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas));
        }

        [TestMethod]
        public void PedidoMixto_SoloSumaLasLineasDeFacilitador()
        {
            var lineas = new List<OrderItem>
            {
                Linea("11111", 1, "59.57", "4.46", facilitador: true),
                Linea("22222", 1, "12.10", "2.10")
            };

            Assert.AreEqual(4.46M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(lineas));
        }

        // ---------- LowValueGoods igual que el facilitador (Carlos 03/12/26) ----------

        [TestMethod]
        public void LowValueGoods_SeTrataIgualQueElFacilitador()
        {
            var linea = Linea("12345", 1, "15.31", "2.55", "4.49", "0.75", facilitador: true, divisa: "GBP", modelo: TaxCollection.ModelEnum.LowValueGoods);

            Assert.IsTrue(ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon(linea));
            Assert.AreEqual(3.30M, ReglaImpuestoRecaudadoAmazon.ImpuestoRecaudado(new List<OrderItem> { linea }));
            Assert.AreEqual(12.76M, ReglaImpuestoRecaudadoAmazon.PrecioProducto(linea));
            Assert.AreEqual(3.74M, ReglaImpuestoRecaudadoAmazon.PrecioPortes(linea));
        }

        [TestMethod]
        public void LowValueGoods_TransformarLineas_BaseSinElImpuesto()
        {
            var lineas = CrearCanal().TransformarLineas(
                new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", facilitador: true, modelo: TaxCollection.ModelEnum.LowValueGoods) }, "ALG", "G21", "EUR");

            Assert.AreEqual(45.55M, lineas.Single().PrecioUnitario);
        }

        [TestMethod]
        public void TodosLosModelosDeLaLibreria_LosRecaudaAmazon()
        {
            // Si una versión nueva de FikaAmazonAPI trae otro modelo, que esta prueba obligue a decidir qué se hace con él
            foreach (TaxCollection.ModelEnum modelo in System.Enum.GetValues(typeof(TaxCollection.ModelEnum)))
            {
                Assert.IsTrue(ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon(Linea("1", 1, "1.00", facilitador: true, modelo: modelo)), modelo.ToString());
            }
            Assert.AreEqual(2, System.Enum.GetValues(typeof(TaxCollection.ModelEnum)).Length);
        }

        [TestMethod]
        public void SinTaxCollection_NoLoRecaudaAmazon()
        {
            Assert.IsFalse(ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon(Linea("1", 1, "1.00")));
            Assert.IsFalse(ReglaImpuestoRecaudadoAmazon.LoRecaudaAmazon(null));
        }

        // ---------- Prepago y comentario del pedido ----------

        [TestMethod]
        public void AplicarAlPedido_Regresion932434_PrepagoYComentario()
        {
            var pedido = Pedido(59.57M, 1);
            var lineas = new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", "0.72", "0.00", facilitador: true) };

            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "EUR");

            Assert.AreEqual(55.11M, pedido.Pedido.Prepagos.Single().Importe);
            StringAssert.Contains(pedido.Pedido.comentarios, "PREPAGO: 55,11 € (sin los 4,46 EUR de impuesto que recauda Amazon)");
        }

        [TestMethod]
        public void AplicarAlPedido_DosVeces_NoRestaDosVecesNiDuplicaElComentario()
        {
            var pedido = Pedido(59.57M, 1);
            var lineas = new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", facilitador: true) };

            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "EUR");
            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "EUR");

            Assert.AreEqual(55.11M, pedido.Pedido.Prepagos.Single().Importe);
            int veces = pedido.Pedido.comentarios.Split(ReglaImpuestoRecaudadoAmazon.PREFIJO_COMENTARIO).Length - 1;
            Assert.AreEqual(1, veces);
        }

        [TestMethod]
        public void AplicarAlPedido_ConCambio_UsaElCambioDelPrepago()
        {
            var pedido = Pedido(19.80M, 1.1976M);
            var lineas = new List<OrderItem> { Linea("12345", 1, "15.31", "2.55", "4.49", "0.75", facilitador: true, divisa: "GBP") };

            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "GBP");

            Assert.AreEqual(19.76M, pedido.Pedido.Prepagos.Single().Importe);
            StringAssert.Contains(pedido.Pedido.comentarios, "PREPAGO: 19,76 € (sin los 3,30 GBP de impuesto que recauda Amazon)");
        }

        [TestMethod]
        public void AplicarAlPedido_SinImpuesto_NoTocaPrepagoNiComentario()
        {
            var pedido = Pedido(19.40M, 1.1976M);
            decimal importeAntes = pedido.Pedido.Prepagos.Single().Importe;
            string comentariosAntes = pedido.Pedido.comentarios;
            var lineas = new List<OrderItem> { Linea("12345", 1, "19.40", "0.00", divisa: "GBP") };

            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "GBP");

            Assert.AreEqual(importeAntes, pedido.Pedido.Prepagos.Single().Importe, "Sin facilitador el prepago queda exactamente como hoy");
            Assert.AreEqual(comentariosAntes, pedido.Pedido.comentarios);
        }

        [TestMethod]
        public void AplicarAlPedido_NoCambiaElIvaDelPedido()
        {
            var pedido = Pedido(59.57M, 1);
            pedido.Pedido.iva = "G21";
            var lineas = new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", facilitador: true) };

            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "EUR");

            Assert.AreEqual("G21", pedido.Pedido.iva);
        }

        // ---------- Líneas ----------

        [TestMethod]
        public void TransformarLineas_Facilitador_SinPortes_BaseSobreItemPriceMenosItemTax()
        {
            var lineas = CrearCanal().TransformarLineas(
                new List<OrderItem> { Linea("17404", 1, "59.57", "4.46", facilitador: true) }, "ALG", "G21", "EUR");

            Assert.AreEqual(1, lineas.Count);
            // 55,11 / 1,21 = 45,545… → 45,55
            Assert.AreEqual(45.55M, lineas[0].PrecioUnitario);
            Assert.AreEqual("G21", lineas[0].iva);
        }

        [TestMethod]
        public void TransformarLineas_Facilitador_ConPortes_PortesSinShippingTax()
        {
            var lineas = CrearCanal().TransformarLineas(
                new List<OrderItem> { Linea("12345", 1, "15.31", "2.55", "4.49", "0.75", facilitador: true) }, "ALG", "IM", "EUR");

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual(12.76M, lineas.Single(l => l.tipoLinea == 1).PrecioUnitario);
            Assert.AreEqual(3.74M, lineas.Single(l => l.tipoLinea == 2).PrecioUnitario);
            Assert.IsTrue(lineas.All(l => l.iva == "EX"));
        }

        [TestMethod]
        public void TransformarLineas_Facilitador_CabeceraEX_ProductoYPortesG21AlCero()
        {
            // Novedad 1679: con cabecera «EX» (Suiza, Noruega…) todas las líneas, también los portes, van con «G21» al 0 % y base = importe
            var lineas = CrearCanal().TransformarLineas(
                new List<OrderItem> { Linea("12345", 1, "15.31", "2.55", "4.49", "0.75", facilitador: true) }, "ALG", "EX", "EUR", sinIva: true);

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual(12.76M, lineas.Single(l => l.tipoLinea == 1).PrecioUnitario);
            Assert.AreEqual(3.74M, lineas.Single(l => l.tipoLinea == 2).PrecioUnitario);
            Assert.IsTrue(lineas.All(l => l.iva == "G21"));
            Assert.IsTrue(lineas.All(l => l.PorcentajeIva == 0M));
        }

        [TestMethod]
        public void TransformarLineas_SinFacilitador_IgualQueHoy()
        {
            var lineas = CrearCanal().TransformarLineas(
                new List<OrderItem> { Linea("12345", 2, "24.20", "4.20", "3.63", "0.63") }, "ALG", "G21", "EUR");

            // Como siempre: ItemPrice / 1,21 sin restar ItemTax
            Assert.AreEqual(10.00M, lineas.Single(l => l.tipoLinea == 1).PrecioUnitario);
            Assert.AreEqual(3.00M, lineas.Single(l => l.tipoLinea == 2).PrecioUnitario);
        }

        [TestMethod]
        public void TransformarLineas_PedidoMixto_SoloQuitaElImpuestoEnLaDeFacilitador()
        {
            var lineas = CrearCanal().TransformarLineas(new List<OrderItem>
            {
                Linea("11111", 1, "59.57", "4.46", facilitador: true),
                Linea("22222", 1, "12.10", "2.10")
            }, "ALG", "G21", "EUR");

            Assert.AreEqual(45.55M, lineas.Single(l => l.Producto == "11111").PrecioUnitario);
            Assert.AreEqual(10.00M, lineas.Single(l => l.Producto == "22222").PrecioUnitario);
        }

        [TestMethod]
        public void TransformarLineas_Facilitador_DescuentoPortesSinSuImpuesto()
        {
            var lineas = CrearCanal().TransformarLineas(new List<OrderItem>
            {
                Linea("12345", 1, "12.10", "2.10", "6.05", "1.05", facilitador: true, descuentoPortes: "6.05", impuestoDescuentoPortes: "1.05")
            }, "ALG", "G21", "EUR");

            var portes = lineas.Where(l => l.tipoLinea == 2).ToList();
            Assert.AreEqual(2, portes.Count);
            // 5,00 / 1,21 = 4,13
            Assert.IsTrue(portes.All(l => l.PrecioUnitario == 4.13M));
        }
    }
}

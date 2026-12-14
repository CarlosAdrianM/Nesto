using FakeItEasy;
using FikaAmazonAPI.AmazonSpApiSDK.Models.Orders;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.ViewModels;
using System.Collections.Generic;
using System.Linq;

namespace CanalesExternosTests
{
    /// <summary>
    /// Carlos 03/12/26: los pedidos en que Amazon recauda el impuesto nacen con el IVA de cabecera y el texto fiscal que ponía
    /// Administración a mano (Reino Unido «IM» deliberado; el resto «EX»). Los que Amazon no recauda, ni se tocan.
    /// </summary>
    [TestClass]
    public class ReglaFiscalImpuestoRecaudadoAmazonTests
    {
        private const string TEXTO_GB = "El IVA ha sido recaudado y remitido a HMRC por Amazon EU S.à.r.l. conforme a la normativa de Reino Unido.";
        private const string TEXTO_CH = "El IVA ha sido recaudado y remitido a las autoridades suizas por Amazon EU S.à.r.l. conforme a las Consideraciones fiscales y reglamentarias de Suiza.";
        private const string TEXTO_NO = "El IVA ha sido recaudado y remitido a las autoridades noruegas por Amazon EU S.à.r.l. conforme a la legislación noruega.";
        private const string TEXTO_OTRO = "El IVA ha sido recaudado y remitido a las autoridades correspondientes por Amazon EU S.à.r.l. conforme a la normativa del país de destino.";

        private static OrderItem Linea(string sku, string precio, string impuesto, bool facilitador, string divisa = "EUR")
        {
            Money M(string importe) => importe == null ? null : new Money { Amount = importe, CurrencyCode = divisa };
            var linea = new OrderItem(aSIN: "B0" + sku, sellerSKU: sku, orderItemId: "OI" + sku, title: "Producto " + sku,
                quantityOrdered: 1, itemPrice: M(precio), itemTax: M(impuesto));
            if (facilitador)
            {
                linea.TaxCollection = new TaxCollection(TaxCollection.ModelEnum.MarketplaceFacilitator, TaxCollection.ResponsiblePartyEnum.AmazonServicesInc);
            }
            return linea;
        }

        private static PedidoCanalExterno Pedido(string pais, string iva = "G21", string comentarios = "FBA 406-0834487-1200319 \r\nNOMBRE\r\nTOTAL PEDIDO: 59,57 €")
        {
            var pedido = new PedidoCanalExterno
            {
                PedidoCanalId = "FBA 406-0834487-1200319",
                PaisISO = pais,
                Pedido = new PedidoVentaDTO { iva = iva, comentarios = comentarios },
                TotalPedidoDivisa = 59.57M,
                CambioDivisasPedido = 1
            };
            pedido.Pedido.Prepagos.Add(new PrepagoDTO { Importe = 59.57M, CuentaContable = "44000047", Origen = PrepagoDTO.ORIGEN_CANAL_EXTERNO });
            return pedido;
        }

        // ---------- La tabla ----------

        [TestMethod]
        public void ReinoUnido_IM_ComoLoPoneAdministracion()
        {
            var datos = ReglaFiscalImpuestoRecaudadoAmazon.Para("GB");
            Assert.AreEqual("IM", datos.Iva, "Deliberado (Carlos 03/12/26): se copia lo que hace Administración");
            Assert.AreEqual(TEXTO_GB, datos.Texto);
        }

        [TestMethod]
        public void Suiza_EX()
        {
            var datos = ReglaFiscalImpuestoRecaudadoAmazon.Para("CH");
            Assert.AreEqual("EX", datos.Iva);
            Assert.AreEqual(TEXTO_CH, datos.Texto);
        }

        [TestMethod]
        public void Noruega_EX()
        {
            var datos = ReglaFiscalImpuestoRecaudadoAmazon.Para("no");
            Assert.AreEqual("EX", datos.Iva);
            Assert.AreEqual(TEXTO_NO, datos.Texto);
        }

        [TestMethod]
        public void OtroPaisOSinPais_EXConElTextoGenerico()
        {
            foreach (string pais in new[] { "AU", "US", null, "" })
            {
                var datos = ReglaFiscalImpuestoRecaudadoAmazon.Para(pais);
                Assert.AreEqual("EX", datos.Iva, pais);
                Assert.AreEqual(TEXTO_OTRO, datos.Texto, pais);
            }
        }

        // ---------- El pedido ----------

        [TestMethod]
        public void Regresion932434_Suiza_CabeceraEXYTextoDelanteDelBloqueFba()
        {
            var pedido = Pedido("CH");

            bool sinIva = ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, new List<OrderItem> { Linea("17404", "59.57", "4.46", true) });

            Assert.IsTrue(sinIva);
            Assert.AreEqual("EX", pedido.Pedido.iva);
            Assert.IsTrue(pedido.Pedido.comentarios.StartsWith(TEXTO_CH + "\r\nFBA 406-0834487-1200319 \r\n"), pedido.Pedido.comentarios);
        }

        [TestMethod]
        public void ReinoUnido_Facilitador_CabeceraIMYTextoDeHmrc()
        {
            var pedido = Pedido("GB", iva: "IM");

            ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, new List<OrderItem> { Linea("12345", "37.89", "6.32", true, "GBP") });

            Assert.AreEqual("IM", pedido.Pedido.iva);
            Assert.IsTrue(pedido.Pedido.comentarios.StartsWith(TEXTO_GB + "\r\n"));
        }

        [TestMethod]
        public void DosVeces_NoDuplicaElTexto()
        {
            var pedido = Pedido("CH");
            var lineas = new List<OrderItem> { Linea("17404", "59.57", "4.46", true) };

            ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas);
            ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas);

            Assert.AreEqual(1, pedido.Pedido.comentarios.Split("El IVA ha sido recaudado").Length - 1);
        }

        [TestMethod]
        public void SinRecaudarAmazon_ReinoUnidoConElIvaDeImportacionDelComprador_NoSeToca()
        {
            const string comentarios = "El IVA de importación será liquidado en Reino Unido por el comprador.\r\n206-1745480-1617104 \r\n";
            var pedido = Pedido("GB", iva: "IM", comentarios: comentarios);

            bool sinIva = ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, new List<OrderItem> { Linea("12345", "19.40", "0.00", false, "GBP") });

            Assert.IsFalse(sinIva);
            Assert.AreEqual("IM", pedido.Pedido.iva);
            Assert.AreEqual(comentarios, pedido.Pedido.comentarios);
        }

        [TestMethod]
        public void SinRecaudarAmazon_Canarias_NoSeToca()
        {
            const string comentarios = "171-6791115-6660322 \r\nLAS PALMAS\r\n";
            var pedido = Pedido("ES", iva: "G21", comentarios: comentarios);

            bool sinIva = ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, new List<OrderItem> { Linea("12345", "24.20", "0.00", false) });

            Assert.IsFalse(sinIva);
            Assert.AreEqual("G21", pedido.Pedido.iva);
            Assert.AreEqual(comentarios, pedido.Pedido.comentarios);
        }

        [TestMethod]
        public void UnSoloTextoFiscal_YLaLineaDelPrepagoAlFinal()
        {
            var pedido = Pedido("CH");
            var lineas = new List<OrderItem> { Linea("17404", "59.57", "4.46", true) };

            ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas);
            ReglaImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, lineas, "EUR");

            string c = pedido.Pedido.comentarios;
            Assert.IsTrue(c.StartsWith(TEXTO_CH));
            Assert.AreEqual(1, c.Split("recaudado").Length - 1, "«recaudado» solo en el texto fiscal");
            Assert.IsTrue(c.TrimEnd().EndsWith("PREPAGO: 55,11 € (sin los 4,46 EUR de impuesto que recauda Amazon)"), c);
            Assert.AreEqual(55.11M, pedido.Pedido.Prepagos.Single().Importe);
        }

        // ---------- Las líneas ----------

        [TestMethod]
        public void Suiza_LineasSinIva_BaseEsLoQueNosPaganYTipoG21()
        {
            // Novedad 1679 (406-0486570-4824349): con cabecera «EX» las líneas van con «G21» (G21 + EX está en ParametrosIVA al 0 %;
            // EX + EX no existe y la API devolvía 400). La base sigue siendo el importe, sin dividir entre 1,21.
            var canal = new CanalExternoPedidosAmazon(A.Fake<IConfiguracion>(), A.Fake<Nesto.Modulos.CanalesExternos.Interfaces.IClientesPorTelefonoService>());

            var lineas = canal.TransformarLineas(new List<OrderItem> { Linea("17404", "59.57", "4.46", true) }, "AMZ", "EX", "EUR", sinIva: true);

            Assert.AreEqual(55.11M, lineas.Single().PrecioUnitario, "Base = lo que nos paga Amazon = el prepago");
            Assert.AreEqual("G21", lineas.Single().iva);
            Assert.AreEqual(0M, lineas.Single().PorcentajeIva);
        }

        [TestMethod]
        public void Suiza_ProductoDeIvaReducido_TambienG21()
        {
            // R10 + EX tampoco está en ParametrosIVA: con cabecera «EX» los de IVA reducido van también con «G21» y la base = importe
            var canal = new CanalExternoPedidosAmazon(A.Fake<IConfiguracion>(), A.Fake<Nesto.Modulos.CanalesExternos.Interfaces.IClientesPorTelefonoService>());

            var lineas = canal.TransformarLineas(new List<OrderItem> { Linea("42203", "22.00", "2.00", true) }, "AMZ", "EX", "EUR", sinIva: true);

            Assert.AreEqual(20.00M, lineas.Single().PrecioUnitario);
            Assert.AreEqual("G21", lineas.Single().iva);
            Assert.AreEqual(0M, lineas.Single().PorcentajeIva);
        }

        [TestMethod]
        public void ReinoUnido_CabeceraIM_LineasSiguenEX()
        {
            var canal = new CanalExternoPedidosAmazon(A.Fake<IConfiguracion>(), A.Fake<Nesto.Modulos.CanalesExternos.Interfaces.IClientesPorTelefonoService>());

            var lineas = canal.TransformarLineas(new List<OrderItem> { Linea("17404", "59.57", "4.46", true) }, "AMZ", "IM", "EUR", sinIva: true);

            Assert.AreEqual(55.11M, lineas.Single().PrecioUnitario);
            Assert.AreEqual("EX", lineas.Single().iva);
            Assert.AreEqual(0M, lineas.Single().PorcentajeIva);
        }

        [TestMethod]
        public void TipoIvaLineaSinIva_IMDaEX_YEXDaG21()
        {
            Assert.AreEqual("EX", CanalExternoPedidosAmazon.TipoIvaLineaSinIva("IM"));
            Assert.AreEqual("G21", CanalExternoPedidosAmazon.TipoIvaLineaSinIva("EX"));
        }

        [TestMethod]
        public void CabeceraEXSinRecaudarAmazon_LineasComoHoy()
        {
            // Un cliente con «EX» en su ficha (p. ej. Canarias) sin facilitador: no cambia nada respecto a antes
            var canal = new CanalExternoPedidosAmazon(A.Fake<IConfiguracion>(), A.Fake<Nesto.Modulos.CanalesExternos.Interfaces.IClientesPorTelefonoService>());

            var lineas = canal.TransformarLineas(new List<OrderItem> { Linea("12345", "24.20", "0.00", false) }, "ALG", "EX", "EUR");

            Assert.AreEqual(20.00M, lineas.Single().PrecioUnitario);
            Assert.AreEqual("G21", lineas.Single().iva);
        }

        // ---------- FBA con el texto delante ----------

        [TestMethod]
        public void EsFba_ConElTextoFiscalDelante_SigueSiendoFba()
        {
            var pedido = Pedido("CH");
            ReglaFiscalImpuestoRecaudadoAmazon.AplicarAlPedido(pedido, new List<OrderItem> { Linea("17404", "59.57", "4.46", true) });

            Assert.IsTrue(CanalesExternosPedidosViewModel.EsFba(pedido));
        }

        [TestMethod]
        public void EsFba_NoFba_False()
        {
            var pedido = Pedido("CH", comentarios: "406-0834487-1200319 \r\n");
            pedido.PedidoCanalId = "406-0834487-1200319";

            Assert.IsFalse(CanalesExternosPedidosViewModel.EsFba(pedido));
        }
    }
}

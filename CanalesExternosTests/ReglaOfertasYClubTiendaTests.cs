using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.ApisExternas;
using Nesto.Modulos.CanalesExternos.Interfaces;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace CanalesExternosTests
{
    /// <summary>
    /// NestoAPI#877 (ofertas N+M en el carrito de la tienda, reglas OF-{Id}-…) y NestoAPI#918 (portes del club Oro y Platino, reglas
    /// CLUBO_…/CLUBP_…): la regla pura y el importador. Un pedido sin esos códigos se importa exactamente como antes.
    /// </summary>
    [TestClass]
    public class ReglaOfertasYClubTiendaTests
    {
        private IConfiguracion configuracion;
        private IClientesPorTelefonoService clientesLookup;
        private CultureInfo culturaAnterior;

        [TestInitialize]
        public void Initialize()
        {
            configuracion = A.Fake<IConfiguracion>();
            clientesLookup = A.Fake<IClientesPorTelefonoService>();
            A.CallTo(() => clientesLookup.LeerIvaProductoAsync(A<string>._, A<string>._)).Returns(Task.FromResult("G21"));
            culturaAnterior = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");
        }

        [TestCleanup]
        public void Cleanup()
        {
            CultureInfo.CurrentCulture = culturaAnterior;
        }

        // ---------- La regla pura ----------

        private static LineaProductoTienda Linea(int indice, string producto, int cantidad, decimal sinIva)
            => new() { Indice = indice, Producto = producto, Cantidad = cantidad, PrecioSinIva = sinIva, PrecioConIva = Math.Round(sinIva * 1.21M, 6) };

        private static ReglaCarritoPrestashop Regla(string codigo, decimal sinIva)
            => new() { Codigo = codigo, Nombre = codigo, ValorSinIva = sinIva, ValorConIva = Math.Round(sinIva * 1.21M, 2, MidpointRounding.AwayFromZero) };

        [TestMethod]
        public void Oferta_UnaAplicacion_UnaUnidadDeRegaloDeLaLineaQueCasa()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M), Linea(1, "41000", 2, 25M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M) };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 0, 0);

            RegaloOfertaTienda regalo = d.Regalos.Single();
            Assert.AreEqual(0, regalo.Indice);
            Assert.AreEqual(1, regalo.Unidades);
            Assert.AreEqual(25, regalo.IdOferta);
            Assert.AreEqual(1, regalo.Filas);
            Assert.AreEqual(10M, d.DescuentoSinIva);
            Assert.AreEqual(12.10M, d.DescuentoConIva);
            Assert.IsFalse(d.Avisos.Any());
            Assert.IsNull(d.Portes);
        }

        [TestMethod]
        public void Oferta_VariasAplicaciones_SeCuentanLasFilas()
        {
            var lineas = new[] { Linea(0, "37800", 14, 10M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("OF-25-MNOPQRSTUVWX", 10M) };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 0, 0);

            RegaloOfertaTienda regalo = d.Regalos.Single();
            Assert.AreEqual(2, regalo.Unidades, "6+1 dos veces: 12 de pago y 2 de regalo");
            Assert.AreEqual(2, regalo.Filas);
            Assert.AreEqual(20M, d.DescuentoSinIva);
        }

        [TestMethod]
        public void Oferta_MDeVariasUnidades_SeSacaDelImporte()
        {
            // 8+2: una aplicación de 2 unidades de 10 €
            var lineas = new[] { Linea(0, "37800", 10, 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla("OF-7-ABCDEFGHIJKL", 20M) }, 0, 0);
            Assert.AreEqual(2, d.Regalos.Single().Unidades);
        }

        [TestMethod]
        public void Oferta_FilasDeValorCero_NoCuentan()
        {
            var lineas = new[] { Linea(0, "37800", 14, 10M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("OF-25-MNOPQRSTUVWX", 0M) };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 0, 0);

            Assert.AreEqual(1, d.Regalos.Single().Unidades);
            Assert.AreEqual(1, d.Regalos.Single().Filas);

            DecisionOfertasYClubTienda soloCero = ReglaOfertasYClubTienda.Decidir(lineas,
                new[] { Regla("OF-25-ABCDEFGHIJKL", 0M), Regla("CLUBP_ABCDEFGHIJKL", 0M) }, 5M, 6.05M);
            Assert.IsFalse(soloCero.HayAlgo, "Solo filas a 0: como si no estuvieran");
            Assert.AreEqual(0M, soloCero.DescuentoConIva);
        }

        [TestMethod]
        public void Oferta_SinLineaQueCase_DudosoConAviso_YNoSeQuitaDelDescuento()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla("OF-25-ABCDEFGHIJKL", 7.5M) }, 0, 0);

            Assert.IsFalse(d.Regalos.Any());
            Assert.AreEqual(0M, d.DescuentoSinIva, "Se queda en el descuento de la tienda, como antes");
            string aviso = d.Avisos.Single();
            StringAssert.StartsWith(aviso, "REVISAR OFERTA N+M: ");
            StringAssert.Contains(aviso, "oferta 25");
            StringAssert.Contains(aviso, "revise usted el regalo a mano");
        }

        [TestMethod]
        public void Oferta_TodasLasUnidadesDeLaLinea_Dudoso()
        {
            // Una sola unidad de 10 € y regalo de 10 €: no queda ninguna de pago (¿oferta de familia mezclada?)
            var lineas = new[] { Linea(0, "37800", 1, 10M), Linea(1, "41000", 6, 30M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla("OF-25-ABCDEFGHIJKL", 10M) }, 0, 0);
            Assert.IsFalse(d.Regalos.Any());
            Assert.AreEqual(1, d.Avisos.Count);
        }

        [TestMethod]
        public void Oferta_VariasLineasPosibles_Dudoso()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M), Linea(1, "41000", 7, 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla("OF-25-ABCDEFGHIJKL", 10M) }, 0, 0);
            Assert.IsFalse(d.Regalos.Any());
            StringAssert.Contains(d.Avisos.Single(), "37800, 41000");
        }

        [TestMethod]
        public void Oferta_DosOfertasEnLaMismaLinea_Dudosas()
        {
            var lineas = new[] { Linea(0, "37800", 20, 10M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("OF-26-ABCDEFGHIJKL", 20M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 0, 0);
            Assert.IsFalse(d.Regalos.Any());
            Assert.AreEqual(2, d.Avisos.Count);
            Assert.AreEqual(0M, d.DescuentoSinIva);
        }

        [TestMethod]
        public void Oferta_DosOfertasEnLineasDistintas_SeAplicanLasDos()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M), Linea(1, "41000", 4, 33M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("OF-30-ABCDEFGHIJKL", 33M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 0, 0);
            Assert.AreEqual(2, d.Regalos.Count);
            Assert.AreEqual(25, d.Regalos[0].IdOferta);
            Assert.AreEqual(30, d.Regalos[1].IdOferta);
            Assert.AreEqual(43M, d.DescuentoSinIva);
        }

        [TestMethod]
        public void Club_Platino_PortesAl100()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M) }, 5M, 6.05M);

            Assert.AreEqual(1M, d.Portes.Porcentaje);
            Assert.AreEqual("PLATINO", d.Portes.Nivel);
            Assert.AreEqual(5M, d.DescuentoSinIva);
            Assert.AreEqual(6.05M, d.DescuentoConIva);
            Assert.IsFalse(d.Avisos.Any());
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
        }

        [TestMethod]
        public void Club_Oro_PortesAl50()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("clubo_abcdefghijkl", 2.5M) }, 5M, 6.05M);

            Assert.AreEqual(0.5M, d.Portes.Porcentaje);
            Assert.AreEqual("ORO", d.Portes.Nivel);
            Assert.AreEqual(2.5M, d.DescuentoSinIva);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB ORO (50 %)", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
        }

        [TestMethod]
        public void Club_OroRecortadoPorLaTienda_SeAplicaElDescuentoReal()
        {
            // Carlos 10/12/26: en un pedido muy pequeño PrestaShop recorta el 50 % a lo que queda de productos (aquí 1,20 € de 2,50 €)
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 1.20M) },
                new[] { Regla("CLUBO_ABCDEFGHIJKL", 1.2M) }, 5M, 6.05M);

            Assert.IsNotNull(d.Portes);
            Assert.IsTrue(d.Portes.Parcial);
            Assert.AreEqual(0.24M, d.Portes.Porcentaje, "1,20 de 5,00 € de portes");
            Assert.AreEqual(1.2M, d.DescuentoSinIva);
            Assert.IsFalse(d.Avisos.Any(), "Ya no hay que revisarlo a mano");
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB ORO (PARCIAL)", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
            Assert.IsTrue(ReglaOfertasYClubTienda.TextoPortes(d.Portes).Length <= 50);
        }

        [TestMethod]
        public void Club_PlatinoConMenosDelTotal_SigueDudoso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 2M) }, 5M, 6.05M);
            Assert.IsNull(d.Portes, "El recorte solo se acepta en Oro");
            StringAssert.StartsWith(d.Avisos.Single(), "REVISAR CLUB: ");
        }

        [TestMethod]
        public void Club_PlatinoContraReembolso_LaComisionNoCuentaYSeDescuentaSoloElPorte()
        {
            // 10/12/26: codfee suma 3,00 € (3,63 con IVA) a los portes después de las reglas: 7 de porte + 3 de comisión, la regla vale 7
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 50M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 7M) }, 10M, 12.10M, 3M, 3.63M);

            Assert.IsNotNull(d.Portes);
            Assert.IsFalse(d.Avisos.Any());
            Assert.IsTrue(d.Portes.ConComision);
            Assert.AreEqual(0.7M, d.Portes.Porcentaje, "7 de los 10 € de la línea: quedan los 3 € de la comisión");
            Assert.AreEqual(7M, d.DescuentoSinIva);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB PLATINO + REEMBOLSO", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
            Assert.IsTrue(ReglaOfertasYClubTienda.TextoPortes(d.Portes).Length <= 50);
        }

        [TestMethod]
        public void Club_OroContraReembolso_LaMitadDelPorteNoDeLaComision()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 50M) },
                new[] { Regla("CLUBO_ABCDEFGHIJKL", 3.5M) }, 10M, 12.10M, 3M, 3.63M);

            Assert.IsNotNull(d.Portes);
            Assert.IsFalse(d.Portes.Parcial, "Es el 50 % entero del porte, no un recorte");
            Assert.IsTrue(d.Portes.ConComision);
            Assert.AreEqual(0.35M, d.Portes.Porcentaje);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB ORO + REEMBOLSO", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
        }

        [TestMethod]
        public void Club_PlatinoContraReembolsoQueNoCuadraNiQuitandoLaComision_SigueDudoso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 50M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M) }, 10M, 12.10M, 3M, 3.63M);
            Assert.IsNull(d.Portes);
            StringAssert.StartsWith(d.Avisos.Single(), "REVISAR CLUB: ");
        }

        [TestMethod]
        public void Club_SinComision_NoCambiaNada()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 50M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 7M) }, 7M, 8.47M);
            Assert.AreEqual(1M, d.Portes.Porcentaje);
            Assert.IsFalse(d.Portes.ConComision);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)", ReglaOfertasYClubTienda.TextoPortes(d.Portes));
        }

        [TestMethod]
        public void Club_ImporteQueNoCuadra_Dudoso()
        {
            // Más del 50 % en Oro nunca es un recorte de la tienda: sigue siendo dudoso
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("CLUBO_ABCDEFGHIJKL", 5M) }, 5M, 6.05M);
            Assert.IsNull(d.Portes);
            Assert.AreEqual(0M, d.DescuentoSinIva);
            StringAssert.StartsWith(d.Avisos.Single(), "REVISAR CLUB: ");
            StringAssert.Contains(d.Avisos.Single(), "ORO");
        }

        [TestMethod]
        public void Club_SinPortes_Dudoso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M) }, 0, 0);
            Assert.IsNull(d.Portes);
            StringAssert.Contains(d.Avisos.Single(), "no lleva portes");
        }

        [TestMethod]
        public void Club_DosReglas_Dudoso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M), Regla("CLUBO_ABCDEFGHIJKL", 2.5M) }, 5M, 6.05M);
            Assert.IsNull(d.Portes);
            Assert.AreEqual(1, d.Avisos.Count);
        }

        [TestMethod]
        public void ClubYOferta_ALaVez()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M) };
            var reglas = new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("CLUBP_ABCDEFGHIJKL", 5M), Regla("OTONO10", 6M) };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 5M, 6.05M);

            Assert.AreEqual(1, d.Regalos.Single().Unidades);
            Assert.AreEqual(1M, d.Portes.Porcentaje);
            Assert.AreEqual(15M, d.DescuentoSinIva, "Solo lo suyo; el OTONO10 sigue su camino");
        }

        [TestMethod]
        public void SinNadaNuevo_NoHaceNada()
        {
            var lineas = new[] { Linea(0, "37800", 7, 10M) };
            var reglas = new[]
            {
                Regla("VERANO10", 7M), Regla("EV-2610-7K3Q", 10M), Regla("MN-2610-AB2C", 10M), Regla("NVCHEQUE-CHEQUE50_OCT_2026-15191", 10M),
                Regla("NMX-25-ABCDEFGHIJKL", 10M), Regla("NM25-ABCDEFGHIJKL", 10M), Regla("NM-AB-CDEFGHIJKL", 10M), Regla("NM-25", 10M),
                Regla("CLUB_ABCDEFGHIJKL", 5M), Regla("CLUBPLATINO", 5M), Regla("XCLUBP_ABC", 5M), Regla(null, 5M)
            };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, reglas, 5M, 6.05M);

            Assert.IsFalse(d.HayAlgo);
            Assert.AreEqual(0M, d.DescuentoSinIva);
            Assert.AreEqual(0M, d.DescuentoConIva);
            Assert.IsFalse(ReglaOfertasYClubTienda.Decidir(lineas, null, 5M, 6.05M).HayAlgo);
        }

        [TestMethod]
        public void Prefijos_SinMirarMayusculas()
        {
            Assert.AreEqual(25, ReglaOfertasYClubTienda.IdOferta(" nm-25-abcdefghijkl "));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("NM--abc"));
            // El prefijo que manda la tienda desde el 14/12/26 (código real), y los que se le parecen
            Assert.AreEqual(9201, ReglaOfertasYClubTienda.IdOferta("OF-9201-PITXS3INVNB3"));
            Assert.AreEqual(9201, ReglaOfertasYClubTienda.IdOferta(" of-9201-pitxs3invnb3 "));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("OF--abc"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("OF-9201"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("OFX-25-ABC"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("OF25-ABC"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("MN-2610-7K3Q"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("EV-2610-7K3Q"));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta("XOF-25-ABC"));
            Assert.IsTrue(ReglaOfertasYClubTienda.EsCodigoClubPlatino("clubp_x"));
            Assert.IsTrue(ReglaOfertasYClubTienda.EsCodigoClubOro("ClubO_x"));
            Assert.IsFalse(ReglaOfertasYClubTienda.EsCodigoClub("CLUB_x"));
        }

        // ---------- El importador ----------

        private static string Importe(decimal d) => d.ToString("0.000000", CultureInfo.InvariantCulture);

        private static XElement Fila(string producto, int cantidad, decimal sinIva) => new("order_row",
            new XElement("product_reference", producto),
            new XElement("product_name", "Producto " + producto),
            new XElement("product_quantity", cantidad.ToString(CultureInfo.InvariantCulture)),
            new XElement("unit_price_tax_excl", Importe(sinIva)),
            new XElement("unit_price_tax_incl", Importe(Math.Round(sinIva * 1.21M, 6))));

        /// <summary>Una fila como las de los pedidos reales de la tienda: el unitario ya con el descuento de la clienta (reduction_percent).</summary>
        private static XElement FilaReal(string producto, int cantidad, decimal productPrice, decimal reduccion, decimal unitarioSinIva, decimal unitarioConIva) => new("order_row",
            new XElement("product_reference", producto),
            new XElement("product_name", "Producto " + producto),
            new XElement("product_quantity", cantidad.ToString(CultureInfo.InvariantCulture)),
            new XElement("product_price", Importe(productPrice)),
            new XElement("reduction_percent", reduccion.ToString("0.00", CultureInfo.InvariantCulture)),
            new XElement("unit_price_tax_excl", Importe(unitarioSinIva)),
            new XElement("unit_price_tax_incl", Importe(unitarioConIva)));

        private static PedidoPrestashop Pedido(decimal portesSinIva, decimal descuentoSinIva, decimal descuentoConIva, params XElement[] filas)
            => PedidoConPortes(portesSinIva, Math.Round(portesSinIva * 1.21M, 2, MidpointRounding.AwayFromZero), descuentoSinIva, descuentoConIva, filas);

        private static PedidoPrestashop PedidoConPortes(decimal portesSinIva, decimal portesConIva, decimal descuentoSinIva, decimal descuentoConIva, params XElement[] filas)
        {
            decimal productosSinIva = filas.Sum(f => decimal.Parse(f.Element("unit_price_tax_excl").Value, CultureInfo.InvariantCulture)
                * int.Parse(f.Element("product_quantity").Value, CultureInfo.InvariantCulture));
            var pedido = new XElement("order",
                new XElement("id", "4713"),
                new XElement("reference", "NMPRUEBA"),
                new XElement("total_paid", Importe(productosSinIva * 1.21M + portesConIva - descuentoConIva)),
                new XElement("total_products_wt", Importe(productosSinIva * 1.21M)),
                new XElement("total_products", Importe(productosSinIva)),
                new XElement("date_add", "2027-01-02 10:00:00"),
                new XElement("payment", "Pago con tarjeta Redsys"),
                new XElement("total_shipping_tax_incl", Importe(portesConIva)),
                new XElement("total_shipping_tax_excl", Importe(portesSinIva)),
                new XElement("total_wrapping_tax_incl", "0.000000"),
                new XElement("total_discounts_tax_incl", Importe(descuentoConIva)),
                new XElement("total_discounts_tax_excl", Importe(descuentoSinIva)),
                new XElement("associations", new XElement("order_rows", filas)));
            return new PedidoPrestashop
            {
                Pedido = pedido,
                Direccion = new XElement("address",
                    new XElement("firstname", "Ana"), new XElement("lastname", "Prueba"), new XElement("address1", "Calle Falsa 1"),
                    new XElement("address2", ""), new XElement("postcode", "28001"), new XElement("city", "Madrid"),
                    new XElement("phone", ""), new XElement("phone_mobile", "600000000"), new XElement("dni", "B12345678")),
                Cliente = new XElement("customer", new XElement("email", "ana@example.com")),
                Pais = new XElement("country", new XElement("iso_code", "ES")),
                Provincia = new XElement("state", new XElement("name", "Madrid"))
            };
        }

        private async Task<(List<LineaPedidoVentaDTO> Lineas, string Comentarios)> Importar(PedidoPrestashop entrada, params ReglaCarritoPrestashop[] reglas)
        {
            entrada.ReglasCarrito = reglas.ToList();
            var canal = new CanalExternoPedidosPrestashopNuevaVision(configuracion, clientesLookup);
            PedidoCanalExterno pedido = canal.TransformarPedido(entrada, new ClientePorTelefono
            {
                Cliente = "15191", Contacto = "0", ContactoDefecto = "0", ContactoCobro = "0", Vendedor = "NV", Iva = "G21"
            });
            pedido.PedidoCanalId = "NMPRUEBA";
            List<LineaPedidoVentaDTO> lineas = (await canal.AnadirLineasAsync(pedido, entrada)).ToList();
            return (lineas, pedido.Pedido.comentarios);
        }

        private static string Foto(IEnumerable<LineaPedidoVentaDTO> lineas) => string.Join(Environment.NewLine, lineas.Select(l =>
            $"{l.Producto}|{l.Cantidad}|{l.PrecioUnitario.ToString(CultureInfo.InvariantCulture)}|{l.DescuentoLinea.ToString(CultureInfo.InvariantCulture)}|" +
            $"{l.oferta}|{l.texto}|{l.tipoLinea}|{l.iva}|{l.PorcentajeIva.ToString(CultureInfo.InvariantCulture)}|{l.AplicarDescuento}|{l.CodigoCupon}"));

        private static decimal BaseTotal(IEnumerable<LineaPedidoVentaDTO> lineas)
            => lineas.Sum(l => Math.Round(l.PrecioUnitario * l.Cantidad * (1 - l.DescuentoLinea), 2, MidpointRounding.AwayFromZero));

        [TestMethod]
        public async Task Importar_6Mas1_LineaDePagoYLineaDeRegaloConLaMismaOferta()
        {
            PedidoPrestashop entrada = Pedido(0, 10M, 12.10M, Fila("37800", 7, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla("OF-25-ABCDEFGHIJKL", 10M));

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual("37800", lineas[0].Producto);
            Assert.AreEqual((short)6, lineas[0].Cantidad);
            Assert.AreEqual(10M, lineas[0].PrecioUnitario);
            Assert.AreEqual(1, lineas[0].oferta);
            Assert.AreEqual("37800", lineas[1].Producto);
            Assert.AreEqual((short)1, lineas[1].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
            Assert.AreEqual(1, lineas[1].oferta);
            Assert.AreEqual(0M, lineas[0].DescuentoLinea);
            Assert.AreEqual(0M, lineas[1].DescuentoLinea);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.AreEqual(60M, BaseTotal(lineas), "Lo mismo que ha cobrado la tienda sin IVA");
            Assert.IsFalse(comentarios.Contains("REVISAR"));
        }

        [TestMethod]
        public async Task Importar_ClubPlatino_PortesConDescuentoDel100()
        {
            PedidoPrestashop entrada = Pedido(5M, 5M, 6.05M, Fila("37800", 1, 100M));

            var (lineas, comentarios) = await Importar(entrada, Regla("CLUBP_ABCDEFGHIJKL", 5M));

            Assert.AreEqual(2, lineas.Count);
            LineaPedidoVentaDTO portes = lineas[1];
            Assert.AreEqual("62400003", portes.Producto);
            Assert.AreEqual((byte)2, portes.tipoLinea);
            Assert.AreEqual(5M, Math.Round(portes.PrecioUnitario, 4));
            Assert.AreEqual(1M, portes.DescuentoLinea);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB PLATINO (GRATIS)", portes.texto);
            Assert.AreEqual(0M, lineas[0].DescuentoLinea, "El producto no se toca");
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.AreEqual(100M, BaseTotal(lineas));
            Assert.IsFalse(comentarios.Contains("REVISAR"));
        }

        [TestMethod]
        public async Task Importar_ClubOroYOferta_PortesAl50YRegalo()
        {
            PedidoPrestashop entrada = Pedido(5M, 12.5M, 15.13M, Fila("37800", 7, 10M));

            var (lineas, _) = await Importar(entrada, Regla("OF-25-ABCDEFGHIJKL", 10M), Regla("CLUBO_ABCDEFGHIJKL", 2.5M));

            Assert.AreEqual(3, lineas.Count);
            Assert.AreEqual((short)6, lineas[0].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
            Assert.AreEqual(0.5M, lineas[2].DescuentoLinea);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB ORO (50 %)", lineas[2].texto);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.AreEqual(62.5M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Importar_OfertaDudosa_ComoAntesYConAviso()
        {
            // 7,50 € de regalo sobre una línea de 10 €: no cuadra con unidades enteras
            PedidoPrestashop entrada = Pedido(0, 7.5M, 9.08M, Fila("37800", 7, 10M));
            PedidoPrestashop igual = Pedido(0, 7.5M, 9.08M, Fila("37800", 7, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla("OF-25-ABCDEFGHIJKL", 7.5M));
            var (lineasAntes, comentariosAntes) = await Importar(igual, Regla("OTRO", 7.5M));

            Assert.AreEqual(Foto(lineasAntes), Foto(lineas), "Las líneas, como antes");
            Assert.AreEqual(comentariosAntes + Environment.NewLine + comentarios.Split(Environment.NewLine).Last(), comentarios);
            StringAssert.Contains(comentarios, "REVISAR OFERTA N+M: ");
        }

        /// <summary>
        /// Regresión: con códigos que se PARECEN a los nuevos pero no tienen su prefijo exacto, o con los nuevos a 0, el pedido sale
        /// exactamente igual que con un código cualquiera (el camino de siempre: porcentaje, regalo detectado por importe, línea entera
        /// o TiCKET).
        /// </summary>
        [TestMethod]
        public async Task Regresion_SinLosCodigosNuevos_ElPedidoSaleIgualQueAntes()
        {
            var casos = new List<(Func<PedidoPrestashop> Pedido, decimal Valor)>
            {
                (() => Pedido(0, 10M, 12.10M, Fila("37800", 7, 10M)), 10M),                       // N+M detectado por importe (feria 11/26)
                (() => Pedido(0, 7M, 8.47M, Fila("37800", 7, 10M)), 7M),                          // 10 %: porcentaje
                (() => Pedido(5M, 7.5M, 9.08M, Fila("37800", 7, 10M)), 7.5M),                     // TiCKET
                (() => Pedido(5M, 25M, 30.25M, Fila("37800", 2, 50M), Fila("41000", 1, 25M)), 25M), // línea entera de regalo (#350)
                (() => Pedido(5M, 5M, 6.05M, Fila("37800", 1, 100M)), 5M)                         // un descuento del importe de los portes
            };
            string[] parecidos = { "NMX-25-ABCDEFGHIJKL", "NM25-ABCDEFGHIJKL", "NM-AB-CDEFGHIJKL", "CLUB_ABCDEFGHIJKL", "CLUBPLATINO", "XCLUBO_ABC" };

            foreach (var caso in casos)
            {
                var (lineasAntes, comentariosAntes) = await Importar(caso.Pedido(), Regla("OTRO", caso.Valor));
                foreach (string codigo in parecidos)
                {
                    var (lineas, comentarios) = await Importar(caso.Pedido(), Regla(codigo, caso.Valor));
                    Assert.AreEqual(Foto(lineasAntes), Foto(lineas), codigo);
                    Assert.AreEqual(comentariosAntes, comentarios, codigo);
                }
                // Los nuevos con valor 0 junto al descuento de siempre: tampoco cambian nada
                var (lineasCero, comentariosCero) = await Importar(caso.Pedido(), Regla("OTRO", caso.Valor),
                    Regla("OF-25-ABCDEFGHIJKL", 0M), Regla("CLUBP_ABCDEFGHIJKL", 0M));
                Assert.AreEqual(Foto(lineasAntes), Foto(lineasCero));
                Assert.AreEqual(comentariosAntes, comentariosCero);
                // Y sin reglas leídas (la tienda no las lee o han fallado), lo mismo que con un código cualquiera
                PedidoPrestashop sinReglas = caso.Pedido();
                var canal = new CanalExternoPedidosPrestashopNuevaVision(configuracion, clientesLookup);
                PedidoCanalExterno pedido = canal.TransformarPedido(sinReglas, new ClientePorTelefono
                {
                    Cliente = "15191", Contacto = "0", ContactoDefecto = "0", ContactoCobro = "0", Vendedor = "NV", Iva = "G21"
                });
                List<LineaPedidoVentaDTO> lineasSinReglas = (await canal.AnadirLineasAsync(pedido, sinReglas)).ToList();
                Assert.AreEqual(Foto(lineasAntes), Foto(lineasSinReglas));
            }
        }

        // ---------- Pedidos reales que ha mandado el equipo de la tienda (09/12/26) ----------

        private static ReglaCarritoPrestashop FilaRegla(string codigo, decimal conIva, decimal sinIva)
            => new() { Codigo = codigo, Nombre = codigo, ValorConIva = conIva, ValorSinIva = sinIva };

        [TestMethod]
        public async Task Real_7Mas2_UnaFilaPorUnidadRegalada_7DePagoY2DeRegalo()
        {
            // product_price 6,50825, reduction_percent 9,37 → unit_price_tax_excl 5,898427; 9 unidades; 2 filas de 7,14 / 5,90
            PedidoPrestashop entrada = Pedido(0, 11.80M, 14.28M, FilaReal("37800", 9, 6.50825M, 9.37M, 5.898427M, 7.137097M));

            var (lineas, comentarios) = await Importar(entrada,
                FilaRegla("OF-25-ABCDEFGHIJKL", 7.14M, 5.90M), FilaRegla("OF-25-MNOPQRSTUVWX", 7.14M, 5.90M));

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual((short)7, lineas[0].Cantidad);
            Assert.AreEqual(5.8984M, lineas[0].PrecioUnitario, "El precio que el importador pone hoy a la línea (ya con el 9,37 %)");
            Assert.AreEqual(0M, lineas[0].DescuentoLinea, "Sin más descuento: el de la clienta ya va en el precio, como hoy");
            Assert.AreEqual((short)2, lineas[1].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
            Assert.AreEqual(lineas[0].oferta, lineas[1].oferta);
            Assert.IsNotNull(lineas[0].oferta);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.IsFalse(comentarios.Contains("REVISAR"));
            // 7 × 5,8984 = 41,29 (la tienda: 53,10 − 2 × 5,90 = 41,30). El céntimo no se reparte: como hoy con cualquier descuento
            Assert.AreEqual(41.29M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Real_2Mas1_UnaFila_2DePagoY1DeRegalo()
        {
            PedidoPrestashop entrada = Pedido(0, 42.85M, 51.85M, FilaReal("41000", 3, 42.85M, 0M, 42.85M, 51.8485M));

            var (lineas, _) = await Importar(entrada, FilaRegla("OF-30-ABCDEFGHIJKL", 51.85M, 42.85M));

            Assert.AreEqual((short)2, lineas[0].Cantidad);
            Assert.AreEqual((short)1, lineas[1].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
            Assert.AreEqual(85.70M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Real_7Mas2_Con10Unidades_8DePagoY2DeRegalo()
        {
            PedidoPrestashop entrada = Pedido(0, 11.80M, 14.28M, FilaReal("37800", 10, 6.50825M, 9.37M, 5.898427M, 7.137097M));

            var (lineas, _) = await Importar(entrada,
                FilaRegla("OF-25-ABCDEFGHIJKL", 7.14M, 5.90M), FilaRegla("OF-25-MNOPQRSTUVWX", 7.14M, 5.90M));

            Assert.AreEqual((short)8, lineas[0].Cantidad);
            Assert.AreEqual((short)2, lineas[1].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
        }

        [TestMethod]
        public async Task Real_ClubPlatino_FreeShippingConLosPortesEnteros_NoEsDudoso()
        {
            PedidoPrestashop entrada = PedidoConPortes(7M, 8.47M, 7M, 8.47M, Fila("37800", 1, 100M));

            var (lineas, comentarios) = await Importar(entrada, FilaRegla("CLUBP_ABCDEFGHIJKL", 8.47M, 7.00M));

            LineaPedidoVentaDTO portes = lineas.Single(l => l.Producto == "62400003");
            Assert.AreEqual(7M, Math.Round(portes.PrecioUnitario, 4));
            Assert.AreEqual(1M, portes.DescuentoLinea);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.IsFalse(comentarios.Contains("REVISAR"));
            Assert.AreEqual(100M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Real_ClubOro_TotalConIvaUnCentimoMenos_SinTicketDeUnCentimo()
        {
            // Fila 4,24 / 3,50 y total_discounts 4,23 / 3,50: cuadra por value_tax_excl
            PedidoPrestashop entrada = PedidoConPortes(7M, 8.47M, 3.50M, 4.23M, Fila("37800", 1, 100M));

            var (lineas, comentarios) = await Importar(entrada, FilaRegla("CLUBO_ABCDEFGHIJKL", 4.24M, 3.50M));

            Assert.AreEqual(2, lineas.Count, "El producto y los portes; nada de un TiCKET de 1 céntimo");
            Assert.AreEqual(0.5M, lineas[1].DescuentoLinea);
            Assert.AreEqual("GASTOS DE TRANSPORTE - CLUB ORO (50 %)", lineas[1].texto);
            Assert.AreEqual(0M, lineas[0].DescuentoLinea);
            Assert.IsFalse(comentarios.Contains("REVISAR"));
            Assert.AreEqual(103.50M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Real_ClubConValorCero_SinEfectoNiAviso()
        {
            // Portes ya gratis por importe: la fila del club llega a 0
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 1, 100M) },
                new[] { FilaRegla("CLUBP_ABCDEFGHIJKL", 0M, 0M) }, 0, 0);
            Assert.IsFalse(d.HayAlgo);

            // Con otro descuento en el pedido (se leen las reglas): el pedido sale como con ese descuento solo, sin aviso
            var (lineasAntes, comentariosAntes) = await Importar(Pedido(0, 10M, 12.10M, Fila("37800", 1, 100M)), Regla("OTRO", 10M));
            var (lineas, comentarios) = await Importar(Pedido(0, 10M, 12.10M, Fila("37800", 1, 100M)),
                Regla("OTRO", 10M), FilaRegla("CLUBO_ABCDEFGHIJKL", 0M, 0M));
            Assert.AreEqual(Foto(lineasAntes), Foto(lineas));
            Assert.AreEqual(comentariosAntes, comentarios);
            Assert.IsFalse(comentarios.Contains("REVISAR"));
        }

        [TestMethod]
        public async Task Real_MezcladoDeFamilia_SigueDudoso()
        {
            // 6 de A + 1 de B (la más barata, de regalo): la regla vale B, que no deja unidades de pago
            PedidoPrestashop entrada = Pedido(0, 8M, 9.68M, Fila("37800", 6, 10M), Fila("41000", 1, 8M));

            var (lineas, comentarios) = await Importar(entrada, FilaRegla("OF-40-ABCDEFGHIJKL", 9.68M, 8M));

            Assert.IsFalse(lineas.Any(l => l.PrecioUnitario == 0 && l.oferta != null && l.Producto == "37800"), "No se inventa el regalo");
            StringAssert.Contains(comentarios, "REVISAR OFERTA N+M: ");
        }
    }
}

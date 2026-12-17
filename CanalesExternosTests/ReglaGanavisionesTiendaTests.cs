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
    /// Regalos de Ganavisiones de la tienda (reglas GANA-{producto}-{10 letras o números}, Carlos 16/12/26): la regla pura y el importador.
    /// El regalo tiene que quedar IGUAL que si se hubiera hecho en la plantilla de venta de Nesto, NestoApp o TNV.
    /// </summary>
    [TestClass]
    public class ReglaGanavisionesTiendaTests
    {
        private IConfiguracion configuracion;
        private IClientesPorTelefonoService clientesLookup;
        private CultureInfo culturaAnterior;

        private const string CODIGO = "GANA-42932-KNEKHEWOWC";
        private const string NOMBRE_FICHA = "CHAMPÚ ANTICASPA 250 ML";

        [TestInitialize]
        public void Initialize()
        {
            configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Prueba");
            clientesLookup = A.Fake<IClientesPorTelefonoService>();
            A.CallTo(() => clientesLookup.LeerIvaProductoAsync(A<string>._, A<string>._)).Returns(Task.FromResult("G21"));
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, "42932")).Returns(Task.FromResult(new FichaProductoCanal
            {
                Producto = "42932", Nombre = NOMBRE_FICHA, Precio = 10M, Iva = "G21"
            }));
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, A<string>.That.Not.IsEqualTo("42932"))).Returns(Task.FromResult<FichaProductoCanal>(null));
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

        private static ReglaCarritoPrestashop FilaRegla(string codigo, decimal conIva, decimal sinIva)
            => new() { Codigo = codigo, Nombre = codigo, ValorConIva = conIva, ValorSinIva = sinIva };

        [TestMethod]
        public void Codigo_ProductoHastaElUltimoGuion_SinMirarMayusculas()
        {
            Assert.AreEqual("42932", ReglaGanavisionesTienda.Producto("GANA-42932-KNEKHEWOWC"));
            Assert.AreEqual("42932", ReglaGanavisionesTienda.Producto(" gana-42932-knekhewowc "));
            Assert.AreEqual("AB-12", ReglaGanavisionesTienda.Producto("GANA-AB-12-0123456789"), "La referencia puede llevar guiones");
            Assert.AreEqual("A-B-C", ReglaGanavisionesTienda.Producto("Gana-A-B-C-ABCDE12345"));
        }

        [TestMethod]
        public void Codigo_LosParecidosNoSonGanavision()
        {
            string[] parecidos =
            {
                null, "", "GANA-", "GANA-42932", "GANA-42932-", "GANA--KNEKHEWOWC", "GANA- -KNEKHEWOWC", "GANA-42932-KNEKHEWOW",
                "GANA-42932-KNEKHEWOWC1", "GANA-42932-KNEKH-WOWC", "GANAX-42932-KNEKHEWOWC", "GANA42932-KNEKHEWOWC", "XGANA-42932-KNEKHEWOWC",
                "MN-42932-KNEKHEWOWC", "EV-2610-7K3Q", "OF-25-ABCDEFGHIJKL", "NVCHEQUE-ABC", "CLUBP_ABCDEFGHIJKL"
            };
            foreach (string codigo in parecidos)
            {
                Assert.IsFalse(ReglaGanavisionesTienda.EsCodigoGanavision(codigo), codigo ?? "null");
            }
            Assert.IsTrue(ReglaGanavisionesTienda.PareceGanavision("GANA-"));
            Assert.IsTrue(ReglaGanavisionesTienda.PareceGanavision("gana-42932"));
            Assert.IsFalse(ReglaGanavisionesTienda.PareceGanavision("GANAX-42932-KNEKHEWOWC"));
            Assert.IsFalse(ReglaGanavisionesTienda.PareceGanavision("MN-42932-KNEKHEWOWC"));
            Assert.IsFalse(ReglaGanavisionesTienda.PareceGanavision(CODIGO));
            Assert.IsNull(ReglaOfertasYClubTienda.IdOferta(CODIGO), "Un GANA- no es una oferta");
        }

        [TestMethod]
        public void TextoRegalo_ComoLaPlantilla()
        {
            Assert.AreEqual("CHAMPÚ ANTICASPA 250 ML (BONIFICADO)", ReglaGanavisionesTienda.TextoRegalo(NOMBRE_FICHA));
            string largo = new('X', 45);
            Assert.AreEqual((largo + " (BONIFICADO)").Substring(0, 50), ReglaGanavisionesTienda.TextoRegalo(largo), "Recortado a 50, como PlantillaVentaState");
        }

        [TestMethod]
        public void DosDePagoYUnoDeRegalo_UnaFila()
        {
            var lineas = new[] { Linea(0, "37800", 7, 20M), Linea(1, "42932", 3, 10M) };

            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla(CODIGO, 10M) }, 0, 0);

            RegaloGanavisionTienda g = d.Ganavisiones.Single();
            Assert.AreEqual(1, g.Indice);
            Assert.AreEqual("42932", g.Producto);
            Assert.AreEqual(1, g.Unidades);
            Assert.AreEqual(1, g.Filas);
            Assert.AreEqual(10M, d.DescuentoSinIva);
            Assert.AreEqual(12.10M, d.DescuentoConIva);
            Assert.IsFalse(d.Regalos.Any());
            Assert.IsFalse(d.Avisos.Any());
            Assert.IsTrue(d.HayAlgo);
        }

        [TestMethod]
        public void SoloRegalado_LaLineaEntera()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 1, 10M) }, new[] { Regla(CODIGO, 10M) }, 0, 0);
            Assert.AreEqual(1, d.Ganavisiones.Single().Unidades);
            Assert.IsFalse(d.Avisos.Any());
        }

        [TestMethod]
        public void UnaFilaPorUnidad_SeSuman()
        {
            var reglas = new[] { Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 10M), Regla("gana-42932-0000000000", 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 5, 10M) }, reglas, 0, 0);
            Assert.AreEqual(3, d.Ganavisiones.Single().Unidades);
            Assert.AreEqual(3, d.Ganavisiones.Single().Filas);
            Assert.AreEqual(30M, d.DescuentoSinIva);
        }

        [TestMethod]
        public void ImporteRedondeadoACentimos_CuadraConUnCentimoPorUnidad()
        {
            // La fila trae 2,58 / 3,12 y la línea 2,57999 / 3,121788
            var linea = new LineaProductoTienda { Indice = 0, Producto = "42932", Cantidad = 2, PrecioSinIva = 2.57999M, PrecioConIva = 3.121788M };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { linea }, new[] { FilaRegla(CODIGO, 3.12M, 2.58M) }, 0, 0);
            Assert.AreEqual(1, d.Ganavisiones.Single().Unidades);
            Assert.AreEqual(2.58M, d.DescuentoSinIva);
            Assert.AreEqual(3.12M, d.DescuentoConIva);
        }

        [TestMethod]
        public void FilasDeValorCero_NoCuentan()
        {
            var lineas = new[] { Linea(0, "42932", 3, 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 0M) }, 0, 0);
            Assert.AreEqual(1, d.Ganavisiones.Single().Unidades);
            Assert.AreEqual(1, d.Ganavisiones.Single().Filas);

            DecisionOfertasYClubTienda soloCero = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla(CODIGO, 0M), Regla("GANA-", 0M) }, 0, 0);
            Assert.IsFalse(soloCero.HayAlgo);
        }

        [TestMethod]
        public void ProductoQueNoEstaEnElPedido_AvisoYNadaMas()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "37800", 3, 10M) }, new[] { Regla(CODIGO, 10M) }, 0, 0);
            Assert.IsFalse(d.Ganavisiones.Any());
            Assert.AreEqual(0M, d.DescuentoSinIva, "Se queda en el descuento de la tienda, como antes");
            string aviso = d.Avisos.Single();
            StringAssert.StartsWith(aviso, "REVISAR GANAVISIÓN: ");
            StringAssert.Contains(aviso, "el producto 42932 no está en el pedido");
            StringAssert.Contains(aviso, "revise usted el regalo a mano");
        }

        [TestMethod]
        public void MasFilasQueUnidades_Aviso()
        {
            var reglas = new[] { Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 1, 10M) }, reglas, 0, 0);
            Assert.IsFalse(d.Ganavisiones.Any());
            Assert.AreEqual(0M, d.DescuentoConIva);
            StringAssert.Contains(d.Avisos.Single(), "trae 2 unidades de regalo y la línea solo tiene 1");
        }

        [TestMethod]
        public void ImporteQueNoCuadra_Aviso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 3, 10M) }, new[] { Regla(CODIGO, 7.5M) }, 0, 0);
            Assert.IsFalse(d.Ganavisiones.Any());
            StringAssert.Contains(d.Avisos.Single(), "la tienda ha descontado 9,08 € IVA incl. por el regalo y la unidad vale 12,10 € IVA incl.");
        }

        [TestMethod]
        public void ProductoEnDosLineas_Aviso()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 3, 10M), Linea(1, "42932", 1, 10M) },
                new[] { Regla(CODIGO, 10M) }, 0, 0);
            Assert.IsFalse(d.Ganavisiones.Any());
            StringAssert.Contains(d.Avisos.Single(), "está en 2 líneas");
        }

        [TestMethod]
        public void GanaMalFormado_ConValor_AvisoSinTocarNada()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 3, 10M) }, new[] { Regla("GANA-42932", 10M) }, 0, 0);
            Assert.IsFalse(d.Ganavisiones.Any());
            Assert.AreEqual(0M, d.DescuentoSinIva);
            StringAssert.Contains(d.Avisos.Single(), "REVISAR GANAVISIÓN: el pedido trae la regla GANA-42932 (12,10 € IVA incl.)");
        }

        [TestMethod]
        public void OfertaYGanavisionEnLaMismaLinea_PagoMasOfertaMasRegaloSumanLaLinea()
        {
            // 8 unidades: 6 de pago + 1 de la 6+1 + 1 de Ganavisiones
            var lineas = new[] { Linea(0, "42932", 8, 10M) };
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(lineas, new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla(CODIGO, 10M) }, 0, 0);

            Assert.AreEqual(1, d.Ganavisiones.Single().Unidades);
            Assert.AreEqual(1, d.Regalos.Single().Unidades);
            Assert.AreEqual(20M, d.DescuentoSinIva);
            Assert.IsFalse(d.Avisos.Any());

            // 3 unidades: 1 + 1 de la oferta + 1 de regalo; siempre se decide igual, venga en el orden que venga
            DecisionOfertasYClubTienda d3 = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 3, 10M) },
                new[] { Regla(CODIGO, 10M), Regla("OF-25-ABCDEFGHIJKL", 10M) }, 0, 0);
            Assert.AreEqual(1, d3.Ganavisiones.Single().Unidades);
            Assert.AreEqual(1, d3.Regalos.Single().Unidades);

            // 2 unidades: el regalo se lleva una y a la oferta no le quedan unidades de pago: la oferta, dudosa (como si no hubiera pago)
            DecisionOfertasYClubTienda d2 = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 2, 10M) },
                new[] { Regla("OF-25-ABCDEFGHIJKL", 10M), Regla(CODIGO, 10M) }, 0, 0);
            Assert.AreEqual(1, d2.Ganavisiones.Single().Unidades);
            Assert.IsFalse(d2.Regalos.Any());
            StringAssert.StartsWith(d2.Avisos.Single(), "REVISAR OFERTA N+M: ");
        }

        [TestMethod]
        public void SoloQuedaRedondeo_CuentaLasFilasDeGanavisiones()
        {
            DecisionOfertasYClubTienda d = ReglaOfertasYClubTienda.Decidir(new[] { Linea(0, "42932", 5, 10M) },
                new[] { Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 10M) }, 0, 0);
            Assert.IsTrue(ReglaOfertasYClubTienda.SoloQuedaRedondeo(d, 0.02M, -0.01M));
            Assert.IsFalse(ReglaOfertasYClubTienda.SoloQuedaRedondeo(d, 0.03M, 0M));
        }

        // ---------- El importador ----------

        private static string Importe(decimal d) => d.ToString("0.000000", CultureInfo.InvariantCulture);

        private static XElement Fila(string producto, int cantidad, decimal sinIva)
            => FilaConIva(producto, cantidad, sinIva, Math.Round(sinIva * 1.21M, 6));

        private static XElement FilaConIva(string producto, int cantidad, decimal sinIva, decimal conIva) => new("order_row",
            new XElement("product_reference", producto),
            new XElement("product_name", "Producto " + producto),
            new XElement("product_quantity", cantidad.ToString(CultureInfo.InvariantCulture)),
            new XElement("unit_price_tax_excl", Importe(sinIva)),
            new XElement("unit_price_tax_incl", Importe(conIva)));

        private static PedidoPrestashop Pedido(decimal portesSinIva, decimal descuentoSinIva, decimal descuentoConIva, params XElement[] filas)
        {
            decimal portesConIva = Math.Round(portesSinIva * 1.21M, 2, MidpointRounding.AwayFromZero);
            decimal productosSinIva = filas.Sum(f => decimal.Parse(f.Element("unit_price_tax_excl").Value, CultureInfo.InvariantCulture)
                * int.Parse(f.Element("product_quantity").Value, CultureInfo.InvariantCulture));
            var pedido = new XElement("order",
                new XElement("id", "4713"),
                new XElement("reference", "GANAPRUEBA"),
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

        private Task<(List<LineaPedidoVentaDTO> Lineas, string Comentarios)> Importar(PedidoPrestashop entrada, params ReglaCarritoPrestashop[] reglas)
            => ImportarCon(new ClientePorTelefono
            {
                Cliente = "10458", Contacto = "0", ContactoDefecto = "0", ContactoCobro = "0", Vendedor = "NV", Iva = "G21"
            }, entrada, reglas);

        private async Task<(List<LineaPedidoVentaDTO> Lineas, string Comentarios)> ImportarCon(ClientePorTelefono cliente, PedidoPrestashop entrada,
            params ReglaCarritoPrestashop[] reglas)
        {
            entrada.ReglasCarrito = reglas.ToList();
            var canal = new CanalExternoPedidosPrestashopNuevaVision(configuracion, clientesLookup);
            PedidoCanalExterno pedido = canal.TransformarPedido(entrada, cliente);
            pedido.PedidoCanalId = "GANAPRUEBA";
            List<LineaPedidoVentaDTO> lineas = (await canal.AnadirLineasAsync(pedido, entrada)).ToList();
            return (lineas, pedido.Pedido.comentarios);
        }

        private static string Foto(IEnumerable<LineaPedidoVentaDTO> lineas) => string.Join(Environment.NewLine, lineas.Select(l =>
            $"{l.Producto}|{l.Cantidad}|{l.PrecioUnitario.ToString(CultureInfo.InvariantCulture)}|{l.DescuentoLinea.ToString(CultureInfo.InvariantCulture)}|" +
            $"{l.DescuentoProducto.ToString(CultureInfo.InvariantCulture)}|{l.oferta}|{l.texto}|{l.tipoLinea}|{l.iva}|{l.PorcentajeIva.ToString(CultureInfo.InvariantCulture)}|" +
            $"{l.AplicarDescuento}|{l.CodigoCupon}|{l.almacen}|{l.delegacion}|{l.formaVenta}|{l.estado}|{l.vistoBueno}|{l.Usuario}|{l.EsFicticio}"));

        private static decimal BaseTotal(IEnumerable<LineaPedidoVentaDTO> lineas) => lineas.Sum(l => l.BaseImponible);

        private static bool EsGanavisionParaLaApi(LineaPedidoVentaDTO l)
            => l.tipoLinea == 1 && l.BaseImponible == 0 && (l.oferta == null || l.oferta == 0);

        /// <summary>
        /// La línea de regalo que hace la plantilla de venta de Nesto (PlantillaVentaState, «Añadir líneas de regalos»), campo a campo, con
        /// lo que el importador pone igual a todas sus líneas (almacén, delegación, forma de venta, fecha, usuario, visto bueno).
        /// </summary>
        private static void ComprobarComoLaPlantilla(LineaPedidoVentaDTO regalo, LineaPedidoVentaDTO dePago, short cantidad, decimal precio, string nombre)
        {
            Assert.AreEqual((byte)1, regalo.tipoLinea, "tipoLinea 1 (producto)");
            Assert.AreEqual("42932", regalo.Producto);
            Assert.AreEqual(cantidad, regalo.Cantidad);
            Assert.AreEqual(precio, regalo.PrecioUnitario, "Al precio que el cliente vio en la tienda (novedad 1330)");
            Assert.AreEqual(1M, regalo.DescuentoLinea, "100 % de descuento de línea");
            Assert.AreEqual(0M, regalo.DescuentoProducto);
            Assert.IsFalse(regalo.AplicarDescuento);
            Assert.IsNull(regalo.oferta);
            Assert.AreEqual(nombre + " (BONIFICADO)", regalo.texto);
            Assert.AreEqual(0M, regalo.BaseImponible);
            Assert.AreEqual((short)1, regalo.estado);
            Assert.AreEqual(0, regalo.id);
            Assert.IsTrue(regalo.vistoBueno);
            Assert.IsFalse(regalo.EsFicticio);
            Assert.IsNull(regalo.CodigoCupon);
            Assert.IsTrue(EsGanavisionParaLaApi(regalo), "Lo que ValidadorGanavisiones reconoce como Ganavisión");
            Assert.AreEqual(dePago.almacen, regalo.almacen);
            Assert.AreEqual(dePago.delegacion, regalo.delegacion);
            Assert.AreEqual(dePago.formaVenta, regalo.formaVenta);
            Assert.AreEqual(dePago.fechaEntrega, regalo.fechaEntrega);
            Assert.AreEqual(dePago.Usuario, regalo.Usuario);
            Assert.AreEqual(dePago.iva, regalo.iva);
            Assert.AreEqual(dePago.PorcentajeIva, regalo.PorcentajeIva);
            Assert.AreSame(dePago.Pedido, regalo.Pedido);
        }

        [TestMethod]
        public async Task Importar_DosDePagoYUnoDeRegalo_LineaAparteComoLaPlantilla()
        {
            PedidoPrestashop entrada = Pedido(0, 10M, 12.10M, Fila("37800", 2, 20M), Fila("42932", 3, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla(CODIGO, 10M));

            Assert.AreEqual(3, lineas.Count);
            Assert.AreEqual("37800", lineas[0].Producto);
            Assert.AreEqual(0M, lineas[0].DescuentoLinea);
            LineaPedidoVentaDTO pago = lineas[1];
            Assert.AreEqual("42932", pago.Producto);
            Assert.AreEqual((short)2, pago.Cantidad);
            Assert.AreEqual(10M, pago.PrecioUnitario);
            Assert.AreEqual(0M, pago.DescuentoLinea);
            Assert.IsNull(pago.oferta);
            Assert.AreEqual("PRODUCTO 42932", pago.texto);
            ComprobarComoLaPlantilla(lineas[2], pago, 1, 10M, NOMBRE_FICHA);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
            Assert.AreEqual(60M, BaseTotal(lineas), "Lo que ha cobrado la tienda sin IVA");
        }

        [TestMethod]
        public async Task Importar_SoloRegalado_LaLineaEnteraPasaARegalo()
        {
            PedidoPrestashop entrada = Pedido(0, 10M, 12.10M, Fila("37800", 2, 20M), Fila("42932", 1, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla(CODIGO, 10M));

            Assert.AreEqual(2, lineas.Count);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, 10M, NOMBRE_FICHA);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
            Assert.AreEqual(40M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Importar_VariasUnidadesDelMismoRegalo_UnaSolaLinea()
        {
            PedidoPrestashop entrada = Pedido(0, 20M, 24.20M, Fila("37800", 2, 20M), Fila("42932", 2, 10M));

            var (lineas, _) = await Importar(entrada, Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 10M));

            Assert.AreEqual(2, lineas.Count);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 2, 10M, NOMBRE_FICHA);
        }

        // Novedad 1330 (Carlos 17/12/26): «si hay factura al cliente, el precio que tiene que salir es el que el cliente vio en la tienda»
        [TestMethod]
        public async Task Importar_LaTiendaVendeAOtroPrecio_ElRegaloAlPrecioDeLaTienda()
        {
            // La tienda vende a 8 € (la tarifa es 10 €): la línea de pago, como siempre; el regalo, a 8 € también
            PedidoPrestashop entrada = Pedido(0, 8M, 9.68M, Fila("42932", 3, 8M));

            var (lineas, _) = await Importar(entrada, Regla(CODIGO, 8M));

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual(8M, lineas[0].PrecioUnitario);
            Assert.AreEqual((short)2, lineas[0].Cantidad);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, 8M, NOMBRE_FICHA);
            Assert.AreEqual(16M, BaseTotal(lineas), "El total no cambia");
        }

        [TestMethod]
        public async Task Importar_Particular_ElRegaloAlPrecioPublicoQueVio()
        {
            // Particular (público final): 3,50 € con IVA en la tienda = 2,8926 sin IVA, como la línea de pago (la tarifa es 10 €)
            PedidoPrestashop entrada = Pedido(0, 2.892562M, 3.50M, FilaConIva("42932", 3, 2.892562M, 3.50M));

            var (lineas, comentarios) = await Importar(entrada, Regla(CODIGO, 2.892562M));

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual(2.8926M, lineas[0].PrecioUnitario);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, lineas[0].PrecioUnitario, NOMBRE_FICHA);
            Assert.AreEqual(5.79M, BaseTotal(lineas), "Solo las de pago, como antes");
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
        }

        [TestMethod]
        public async Task Importar_Profesional_ElRegaloAlPrecioProfesionalQueVio()
        {
            // Profesional: 6,40 € sin IVA en la tienda, el mismo producto que el particular ve a otro precio
            PedidoPrestashop entrada = Pedido(0, 6.40M, 7.74M, Fila("42932", 2, 6.40M));
            var profesional = new ClientePorTelefono
            {
                Cliente = "20000", Contacto = "0", ContactoDefecto = "0", ContactoCobro = "0", Vendedor = "NV", Iva = "G21"
            };

            var (lineas, _) = await ImportarCon(profesional, entrada, Regla(CODIGO, 6.40M));

            Assert.AreEqual(2, lineas.Count);
            Assert.AreEqual(6.40M, lineas[0].PrecioUnitario);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, 6.40M, NOMBRE_FICHA);
            Assert.AreEqual(6.40M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Importar_PedidoConLasLineasConIva_ElRegaloEnLaMismaBase()
        {
            // Sin IVA en el cliente las líneas van con IVA: el regalo también, no la tarifa sin IVA de la ficha
            PedidoPrestashop entrada = Pedido(0, 8M, 9.68M, Fila("42932", 3, 8M));
            var sinIva = new ClientePorTelefono
            {
                Cliente = "10458", Contacto = "0", ContactoDefecto = "0", ContactoCobro = "0", Vendedor = "NV", Iva = null
            };

            var (lineas, _) = await ImportarCon(sinIva, entrada, Regla(CODIGO, 8M));

            LineaPedidoVentaDTO pago = lineas.Single(l => l.Producto == "42932" && l.DescuentoLinea == 0);
            LineaPedidoVentaDTO regalo = lineas.Single(l => l.Producto == "42932" && l.DescuentoLinea == 1);
            Assert.AreEqual(9.68M, pago.PrecioUnitario);
            Assert.AreEqual(pago.PrecioUnitario, regalo.PrecioUnitario);
            Assert.AreEqual(0M, regalo.BaseImponible);
        }

        [TestMethod]
        public void RegaloDeUnaLineaSinPrecio_ElPvpDeLaFicha()
        {
            var linea = new LineaPedidoVentaDTO { Producto = "42932", Cantidad = 2, PrecioUnitario = 0, tipoLinea = 1, texto = "PRODUCTO 42932" };
            var lineas = new List<LineaPedidoVentaDTO> { linea };

            LineaPedidoVentaDTO regalo = CanalExternoPedidosPrestashop.PasarUnidadesARegaloGanavision(lineas, linea, 1,
                new FichaProductoCanal { Producto = "42932", Nombre = NOMBRE_FICHA, Precio = 10M });

            Assert.AreEqual(10M, regalo.PrecioUnitario);
            Assert.AreEqual(1M, regalo.DescuentoLinea);
            Assert.AreEqual(0M, regalo.BaseImponible);
            Assert.AreEqual(2, lineas.Count);
        }

        [TestMethod]
        public async Task Importar_SinFicha_ElPrecioYElNombreDeLaLinea()
        {
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, "42932")).Returns(Task.FromResult<FichaProductoCanal>(null));
            PedidoPrestashop entrada = Pedido(0, 8M, 9.68M, Fila("42932", 3, 8M));

            var (lineas, _) = await Importar(entrada, Regla(CODIGO, 8M));

            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, 8M, "PRODUCTO 42932");
        }

        [TestMethod]
        public async Task Importar_ImporteRedondeado_SinTicketDeUnCentimo()
        {
            // Unitario 2,57999 / 3,121788; la fila 2,58 / 3,12 y total_discounts 2,57 / 3,12 (el redondeo de PHP)
            PedidoPrestashop entrada = Pedido(0, 2.57M, 3.12M, FilaConIva("42932", 3, 2.57999M, 3.121788M));

            var (lineas, comentarios) = await Importar(entrada, FilaRegla(CODIGO, 3.12M, 2.58M));

            Assert.AreEqual(2, lineas.Count, "Pago y regalo; nada de un TiCKET de 1 céntimo");
            Assert.AreEqual((short)2, lineas[0].Cantidad);
            Assert.AreEqual(0M, lineas[0].DescuentoLinea);
            ComprobarComoLaPlantilla(lineas[1], lineas[0], 1, 2.58M, NOMBRE_FICHA);
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
        }

        [TestMethod]
        public async Task Importar_ConPorcentajeDeLaTiendaQueNoCuentaElRegalo_ElPorcentajeSoloEnLasDePago()
        {
            // Pago: 2 × 20 + 2 × 10 = 60; un 10 % = 6. Más el regalo (10): 16 / 19,36
            PedidoPrestashop entrada = Pedido(0, 16M, 19.36M, Fila("37800", 2, 20M), Fila("42932", 3, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla(CODIGO, 10M), Regla("BIENVENIDA10", 6M));

            Assert.AreEqual(3, lineas.Count);
            Assert.AreEqual(0.1M, lineas[0].DescuentoLinea);
            Assert.AreEqual(0.1M, lineas[1].DescuentoLinea);
            ComprobarComoLaPlantilla(lineas[2], lineas[1], 1, 10M, NOMBRE_FICHA);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
            Assert.AreEqual(54M, BaseTotal(lineas));
        }

        [TestMethod]
        public async Task Importar_ConPorcentajeDeLaTiendaQueSiCuentaElRegalo_SeReconoceYSoloEnLasDePago()
        {
            // Si la tienda saca el 10 % de los 70 (con la unidad regalada): 7 + 10 = 17 / 20,57
            PedidoPrestashop entrada = Pedido(0, 17M, 20.57M, Fila("37800", 2, 20M), Fila("42932", 3, 10M));

            var (lineas, _) = await Importar(entrada, Regla(CODIGO, 10M), Regla("BIENVENIDA10", 7M));

            Assert.AreEqual(3, lineas.Count);
            Assert.AreEqual(0.1M, lineas[0].DescuentoLinea);
            Assert.AreEqual(0.1M, lineas[1].DescuentoLinea);
            ComprobarComoLaPlantilla(lineas[2], lineas[1], 1, 10M, NOMBRE_FICHA);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"));
        }

        [TestMethod]
        public async Task Importar_OfertaYGanavisionEnLaMismaLinea()
        {
            // 8 unidades a 10 €: 6 de pago + 1 de la oferta 6+1 + 1 de Ganavisiones
            PedidoPrestashop entrada = Pedido(0, 20M, 24.20M, Fila("42932", 8, 10M));

            var (lineas, comentarios) = await Importar(entrada, Regla("OF-25-ABCDEFGHIJKL", 10M), Regla(CODIGO, 10M));

            Assert.AreEqual(3, lineas.Count);
            Assert.AreEqual((short)6, lineas[0].Cantidad);
            Assert.AreEqual(10M, lineas[0].PrecioUnitario);
            Assert.IsNotNull(lineas[0].oferta);
            Assert.AreEqual((short)1, lineas[1].Cantidad);
            Assert.AreEqual(0M, lineas[1].PrecioUnitario);
            Assert.AreEqual(lineas[0].oferta, lineas[1].oferta, "La línea de la oferta, como la plantilla");
            ComprobarComoLaPlantilla(lineas[2], lineas[0], 1, 10M, NOMBRE_FICHA);
            Assert.AreEqual(8, lineas.Sum(l => l.Cantidad), "Pago + oferta + Ganavisión = la línea de la tienda");
            Assert.IsFalse(lineas[1].oferta == null, "La de la oferta no es un Ganavisión para la API");
            Assert.AreEqual(1, lineas.Count(EsGanavisionParaLaApi));
            Assert.IsFalse((comentarios ?? "").Contains("REVISAR"));
            Assert.AreEqual(60M, BaseTotal(lineas));
        }

        /// <summary>
        /// Con lo demás de la tienda (club, cupón MN-, cheque, descuento cualquiera, porcentaje): el pedido sale como si ese regalo no
        /// hubiera existido (la misma línea con una unidad menos y sin su fila) más la línea de regalo.
        /// </summary>
        [TestMethod]
        public async Task Importar_ConviveConLoDemas_ElRestoSaleIgualQueSinElRegalo()
        {
            var otras = new List<(string Nombre, decimal PortesSinIva, ReglaCarritoPrestashop[] Reglas)>
            {
                ("club Platino", 5M, new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M) }),
                ("club Oro", 5M, new[] { Regla("CLUBO_ABCDEFGHIJKL", 2.5M) }),
                ("cupón MN-", 0M, new[] { Regla("MN-2610-7K3Q", 5M) }),
                ("cupón EV-", 0M, new[] { Regla("EV-2610-7K3Q", 5M) }),
                ("cheque", 0M, new[] { Regla("NVCHEQUE-ABCDEFGH", 50M) }),
                ("descuento fijo", 0M, new[] { Regla("OTRO", 7.5M) }),
                ("5 %", 0M, new[] { Regla("CINCO", 3M) }),
                ("oferta en otra línea", 0M, new[] { Regla("OF-25-ABCDEFGHIJKL", 20M) }),
                ("todo junto", 5M, new[] { Regla("CLUBP_ABCDEFGHIJKL", 5M), Regla("MN-2610-7K3Q", 5M), Regla("CINCO", 3M) })
            };
            foreach (var otra in otras)
            {
                decimal sinIva = otra.Reglas.Sum(r => r.ValorSinIva);
                decimal conIva = otra.Reglas.Sum(r => r.ValorConIva);
                var (antes, comentariosAntes) = await Importar(Pedido(otra.PortesSinIva, sinIva, conIva, Fila("37800", 2, 20M), Fila("42932", 2, 10M)), otra.Reglas);
                var (lineas, comentarios) = await Importar(Pedido(otra.PortesSinIva, sinIva + 10M, conIva + 12.10M, Fila("37800", 2, 20M), Fila("42932", 3, 10M)),
                    otra.Reglas.Append(Regla(CODIGO, 10M)).ToArray());

                LineaPedidoVentaDTO regalo = lineas.Single(EsGanavisionParaLaApi);
                ComprobarComoLaPlantilla(regalo, lineas.First(l => l.Producto == "42932"), 1, 10M, NOMBRE_FICHA);
                Assert.AreEqual(Foto(antes), Foto(lineas.Where(l => l != regalo)), otra.Nombre);
                Assert.AreEqual(comentariosAntes, comentarios, otra.Nombre);
            }
        }

        [TestMethod]
        public async Task Importar_QueNoCasa_ComoAntesYConAviso()
        {
            var casos = new List<(string Nombre, Func<PedidoPrestashop> Pedido, ReglaCarritoPrestashop Regla, string Motivo)>
            {
                ("producto que no está", () => Pedido(0, 10M, 12.10M, Fila("37800", 3, 10M)), Regla(CODIGO, 10M), "no está en el pedido"),
                ("más filas que unidades", () => Pedido(0, 20M, 24.20M, Fila("42932", 1, 10M), Fila("37800", 2, 5M)), null, "la línea solo tiene 1"),
                ("importe que no cuadra", () => Pedido(0, 7.5M, 9.08M, Fila("42932", 3, 10M)), Regla(CODIGO, 7.5M), "por el regalo y la unidad vale"),
                ("mal formado", () => Pedido(0, 10M, 12.10M, Fila("42932", 3, 10M)), Regla("GANA-42932", 10M), "no tiene la forma"),
                ("solo el prefijo", () => Pedido(0, 10M, 12.10M, Fila("42932", 3, 10M)), Regla("GANA-", 10M), "no tiene la forma")
            };
            foreach (var caso in casos)
            {
                ReglaCarritoPrestashop[] reglas = caso.Regla != null ? new[] { caso.Regla }
                    : new[] { Regla(CODIGO, 10M), Regla("GANA-42932-ZZZZZZZZZZ", 10M) };
                ReglaCarritoPrestashop[] otro = reglas.Select(r => new ReglaCarritoPrestashop
                {
                    Codigo = "OTRO" + r.Codigo.GetHashCode(), Nombre = "OTRO", ValorSinIva = r.ValorSinIva, ValorConIva = r.ValorConIva
                }).ToArray();
                var (lineasAntes, comentariosAntes) = await Importar(caso.Pedido(), otro);
                var (lineas, comentarios) = await Importar(caso.Pedido(), reglas);

                Assert.AreEqual(Foto(lineasAntes), Foto(lineas), caso.Nombre + ": las líneas, como antes");
                string aviso = comentarios.Split(Environment.NewLine).Last();
                StringAssert.StartsWith(aviso, "REVISAR GANAVISIÓN: ", caso.Nombre);
                StringAssert.Contains(aviso, caso.Motivo, caso.Nombre);
                StringAssert.Contains(aviso, "Se ha importado como antes: revise usted el regalo a mano.", caso.Nombre);
                Assert.AreEqual(comentariosAntes + Environment.NewLine + aviso, comentarios, caso.Nombre);
            }
        }

        /// <summary>Regresión: los códigos que se parecen (sin su forma exacta y sin empezar por GANA-) y los GANA- a 0 no cambian nada.</summary>
        [TestMethod]
        public async Task Regresion_SinGanavisiones_ElPedidoSaleIgualQueAntes()
        {
            var casos = new List<(Func<PedidoPrestashop> Pedido, decimal Valor)>
            {
                (() => Pedido(0, 10M, 12.10M, Fila("42932", 7, 10M)), 10M),                         // N+M detectado por importe (feria 11/26)
                (() => Pedido(0, 7M, 8.47M, Fila("42932", 7, 10M)), 7M),                            // 10 %
                (() => Pedido(5M, 7.5M, 9.08M, Fila("42932", 7, 10M)), 7.5M),                       // TiCKET
                (() => Pedido(5M, 10M, 12.10M, Fila("37800", 2, 50M), Fila("42932", 1, 10M)), 10M)  // línea entera de regalo (#350)
            };
            string[] parecidos = { "GANAX-42932-KNEKHEWOWC", "GANA42932-KNEKHEWOWC", "XGANA-42932-KNEKHEWOWC", "GAN-42932-KNEKHEWOWC" };
            foreach (var caso in casos)
            {
                var (lineasAntes, comentariosAntes) = await Importar(caso.Pedido(), Regla("OTRO", caso.Valor));
                foreach (string codigo in parecidos)
                {
                    var (lineas, comentarios) = await Importar(caso.Pedido(), Regla(codigo, caso.Valor));
                    Assert.AreEqual(Foto(lineasAntes), Foto(lineas), codigo);
                    Assert.AreEqual(comentariosAntes, comentarios, codigo);
                }
                var (lineasCero, comentariosCero) = await Importar(caso.Pedido(), Regla("OTRO", caso.Valor), Regla(CODIGO, 0M), Regla("GANA-", 0M));
                Assert.AreEqual(Foto(lineasAntes), Foto(lineasCero));
                Assert.AreEqual(comentariosAntes, comentariosCero);
            }
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, A<string>._)).MustNotHaveHappened();
        }
    }
}

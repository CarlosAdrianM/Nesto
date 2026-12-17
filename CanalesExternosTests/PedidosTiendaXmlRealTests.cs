using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services;
using Nesto.Models;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.ApisExternas;
using Nesto.Modulos.CanalesExternos.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace CanalesExternosTests
{
    /// <summary>
    /// Cuatro pedidos REALES de la tienda de pruebas (16/12/26, cliente y dirección inventados) con ofertas N+M (OF-{Id}-…),
    /// Ganavisiones (GANA-{producto}-…) y cheque regalo (NVCHEQUE-…), con el XML tal cual lo devuelve el webservice de PrestaShop (orders, order_cart_rules,
    /// cart_rules, customers y addresses). Se pasa por el camino entero del importador (GetAllPedidosAsync → GetLineas →
    /// PrestashopService → reglas → líneas) y lo ÚNICO simulado es la red: un servidor HTTP local sirve esos XML (cambiando el
    /// dominio de la tienda de pruebas por el suyo en los xlink:href) y la API de Nesto es un fake (cliente por NIF, IVA y ficha).
    /// <para>Inventados, porque el artefacto no los trae: la provincia (states/421), el país (countries/6), los listados de
    /// orders?filter[...] (forma estándar de PrestaShop) y la tarifa de la ficha del 42932 en Nesto.</para>
    /// </summary>
    [TestClass]
    public class PedidosTiendaXmlRealTests
    {
        private const string DOMINIO_TIENDA_PRUEBAS = "https://test.productosdeesteticaypeluqueriaprofesional.com/api";
        private const string CLAVE_FALSA = "CLAVEDEPRUEBA0123456789ABCDEFGHI";
        // Simulada: la tarifa de la ficha del 42932 en Nesto, distinta del precio de la tienda (2,57999): el regalo ya NO va a la tarifa (novedad 1330)
        private const decimal TARIFA_FICHA_42932 = 2.75M;
        // Novedad 1330: el regalo, al precio que el cliente vio en la tienda (3,121788 con IVA = 2,58 sin IVA), no a la tarifa
        private const decimal PRECIO_TIENDA_42932 = 2.58M;
        private const string NOMBRE_FICHA_42932 = "CARTUCHO NATURDEPIL MENTA 110GR";

        private IConfiguracion configuracion;
        private IClientesPorTelefonoService clientesLookup;
        private CultureInfo culturaAnterior;
        private TiendaSimulada tiendaSimulada;
        private List<ClientePorTelefono> clientesPorNif;

        [TestInitialize]
        public void Initialize()
        {
            configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Prueba");
            clientesLookup = A.Fake<IClientesPorTelefonoService>();
            A.CallTo(() => clientesLookup.LeerIvaProductoAsync(A<string>._, A<string>._)).Returns(Task.FromResult("G21"));
            // El NIF de la dirección (00000000T) no es de ningún cliente: entra con el genérico de la tienda online (31517, G21).
            // El caso d lo cambia por el cliente 99999 (inventado) para poder canjear el cheque.
            clientesPorNif = new List<ClientePorTelefono>();
            A.CallTo(() => clientesLookup.BuscarClientesPorNifAsync(A<string>._)).ReturnsLazily(() => Task.FromResult(clientesPorNif));
            A.CallTo(() => clientesLookup.BuscarPedidoPorReferenciaCanalAsync(A<string>._)).Returns(Task.FromResult(0));
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, A<string>._)).Returns(Task.FromResult<FichaProductoCanal>(null));
            A.CallTo(() => clientesLookup.LeerFichaProductoAsync(A<string>._, "42932")).Returns(Task.FromResult(new FichaProductoCanal
            {
                Producto = "42932",
                Nombre = NOMBRE_FICHA_42932,
                Precio = TARIFA_FICHA_42932,
                Iva = "G21"
            }));
            // Los importes de PrestaShop («2.950010») se leen como en Nesto, con la cultura española
            culturaAnterior = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");

            tiendaSimulada = new TiendaSimulada(DOMINIO_TIENDA_PRUEBAS);
            ServirXmlReales(tiendaSimulada);
        }

        [TestCleanup]
        public void Cleanup()
        {
            CultureInfo.CurrentCulture = culturaAnterior;
            tiendaSimulada?.Dispose();
        }

        #region Caso a: 20870, oferta N+M y Ganavisión de otro producto

        [TestMethod]
        public async Task CasoA_20870_OfertaYGanavision_RepartoUnidades()
        {
            PedidoCanalExterno pedido = await ImportarAsync("RHWHKPNYD");
            var lineas = pedido.Pedido.Lineas.ToList();

            Assert.AreEqual(3, Pagadas(lineas, "24391"), "24391 pagadas");
            Assert.AreEqual(1, DeOferta(lineas, "24391"), "24391 de oferta (OF-9204, 3+1)");
            Assert.AreEqual(0, DeGanavision(lineas, "24391"), "24391 de Ganavisión");
            Assert.AreEqual(6, Pagadas(lineas, "24883"), "24883 pagadas");
            Assert.AreEqual(0, DeOferta(lineas, "24883") + DeGanavision(lineas, "24883"), "24883 sin regalos");
            Assert.AreEqual(0, Pagadas(lineas, "42932"), "42932 pagadas");
            Assert.AreEqual(0, DeOferta(lineas, "42932"), "42932 de oferta");
            Assert.AreEqual(1, DeGanavision(lineas, "42932"), "42932 de Ganavisión");

            ComprobarOfertaComoPlantilla(lineas, "24391", 3, 1);
            ComprobarGanavisionComoPlantilla(lineas, "42932", 1);
            ComprobarSinAvisosNiTicket(pedido);
            ComprobarTotales(pedido.Pedido, totalPaidSinIva: 33.47M, totalPaid: 40.51M);
            ComprobarReglasLeidasDeCartRules("20870", 44425, 44426);
        }

        #endregion

        #region Caso b: 20871, el mismo producto comprado y regalado

        [TestMethod]
        public async Task CasoB_20871_MismoProductoCompradoYRegalado_RepartoUnidades()
        {
            PedidoCanalExterno pedido = await ImportarAsync("XRWJPSQTQ");
            var lineas = pedido.Pedido.Lineas.ToList();

            Assert.AreEqual(8, Pagadas(lineas, "24883"), "24883 pagadas");
            Assert.AreEqual(0, DeOferta(lineas, "24883") + DeGanavision(lineas, "24883"), "24883 sin regalos");
            Assert.AreEqual(2, Pagadas(lineas, "42932"), "42932 pagadas");
            Assert.AreEqual(0, DeOferta(lineas, "42932"), "42932 de oferta");
            Assert.AreEqual(1, DeGanavision(lineas, "42932"), "42932 de Ganavisión");
            Assert.IsFalse(lineas.Any(l => l.oferta.HasValue), "Sin ofertas en este pedido");

            ComprobarGanavisionComoPlantilla(lineas, "42932", 1);
            ComprobarSinAvisosNiTicket(pedido);
            ComprobarTotales(pedido.Pedido, totalPaidSinIva: 36.82M, totalPaid: 44.56M);
            ComprobarReglasLeidasDeCartRules("20871", 44427);
        }

        #endregion

        #region Caso c: 20873, N+M y Ganavisión en la MISMA línea, reglas del mismo importe

        [TestMethod]
        public async Task CasoC_20873_OfertaYGanavisionEnLaMismaLinea_RepartoUnidades()
        {
            PedidoCanalExterno pedido = await ImportarAsync("UOQQKEFNB");
            var lineas = pedido.Pedido.Lineas.ToList();

            Assert.AreEqual(8, Pagadas(lineas, "24883"), "24883 pagadas");
            Assert.AreEqual(0, DeOferta(lineas, "24883") + DeGanavision(lineas, "24883"), "24883 sin regalos");
            Assert.AreEqual(3, Pagadas(lineas, "42932"), "42932 pagadas");
            Assert.AreEqual(1, DeOferta(lineas, "42932"), "42932 de oferta (OF-9205, 3+1)");
            Assert.AreEqual(1, DeGanavision(lineas, "42932"), "42932 de Ganavisión");
            Assert.AreEqual(5, lineas.Where(l => l.Producto == "42932").Sum(l => l.Cantidad), "Pago + oferta + Ganavisión = las 5 de la tienda");

            ComprobarOfertaComoPlantilla(lineas, "42932", 3, 1);
            ComprobarGanavisionComoPlantilla(lineas, "42932", 1);
            ComprobarSinAvisosNiTicket(pedido);
            ComprobarTotales(pedido.Pedido, totalPaidSinIva: 39.40M, totalPaid: 47.68M);
            ComprobarReglasLeidasDeCartRules("20873", 44429, 44435);
        }

        #endregion

        #region Caso d: 20875, Ganavisión con cheque regalo (30 unidades, portes gratis)

        private const string CLIENTE_CHEQUE = "99999";
        private const string PRODUCTO_CHEQUE = "CHEQUE50_OCT26";

        /// <summary>
        /// La respuesta de GET api/ChequesRegalo/Cliente (simulada; campaña CHEQUE50_OCT_2026 del cliente inventado 99999), con la fecha
        /// del pedido de la tienda como la manda ServicioChequesRegalo (sugerencia 1130).
        /// </summary>
        private void ServirChequeDisponible()
        {
            tiendaSimulada.Servir($"ChequesRegalo/Cliente?empresa=1&cliente={CLIENTE_CHEQUE}&fecha=2026-12-16T16:38:35", """
{"Campana":"CHEQUE50_OCT_2026","Empresa":"1","Cliente":"99999","Producto":"CHEQUE50_OCT26","Importe":50.0,"MinimoCanje":100.0,
"CanjeHasta":"2026-12-31T23:59:59","PrefijosNombreExcluidosMinimo":[],"GruposExcluidosMinimo":[],"Estado":"Disponible","SePuedeUsar":true,
"Mensaje":"Tiene un cheque regalo de 50 € disponible.","TextoLinea":"Cheque regalo 50 € (campaña CHEQUE50_OCT_2026)","RestaDeLaBaseGanavisiones":50.0}
""");
        }

        /// <summary>El ServicioChequesRegalo de verdad contra la API simulada (la misma tienda simulada sirve /api/ChequesRegalo/…).</summary>
        private IServicioChequesRegalo ServicioChequesContraApiSimulada()
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new System.Net.Http.HttpClient { BaseAddress = new Uri(tiendaSimulada.UrlApi + "/") });
            return new Nesto.Infrastructure.Services.ServicioChequesRegalo(fabrica);
        }

        private void ClienteDelChequePorNif()
        {
            clientesPorNif.Add(new ClientePorTelefono
            {
                Empresa = "1",
                Cliente = CLIENTE_CHEQUE,
                Contacto = "0",
                ContactoDefecto = "0",
                ContactoCobro = "0",
                Vendedor = "NV",
                Iva = "G21"
            });
        }

        [TestMethod]
        public async Task CasoD_20875_GanavisionYChequeCanjeado_RepartoYCheque()
        {
            ClienteDelChequePorNif();
            ServirChequeDisponible();

            PedidoCanalExterno pedido = await ImportarAsync("FABOCYLPF", CLIENTE_CHEQUE, ServicioChequesContraApiSimulada());
            var lineas = pedido.Pedido.Lineas.ToList();

            Assert.AreEqual(30, Pagadas(lineas, "24883"), "24883 pagadas");
            Assert.AreEqual(4.40M, lineas.Single(l => l.Producto == "24883").PrecioUnitario, "4,40 sin IVA");
            Assert.AreEqual(0, Pagadas(lineas, "42932"), "42932 pagadas");
            Assert.AreEqual(1, DeGanavision(lineas, "42932"), "42932 de Ganavisión");
            ComprobarGanavisionComoPlantilla(lineas, "42932", 1);

            LineaPedidoVentaDTO cheque = lineas.Single(l => l.Producto == PRODUCTO_CHEQUE);
            Assert.AreEqual(-1, cheque.Cantidad);
            Assert.AreEqual(50M, cheque.PrecioUnitario);
            Assert.AreEqual(-50M, cheque.BaseImponible, "Cheque −50,00 sin IVA");
            Assert.AreEqual("Cheque regalo 50 € (campaña CHEQUE50_OCT_2026)", cheque.texto);
            Assert.IsFalse(lineas.Any(l => l.Producto == "TiCKET"), "Sin TiCKET: el cheque va como cheque");
            Assert.IsFalse(lineas.Any(l => l.Producto == "62400003"), "Portes gratis: sin línea de portes");
            string comentarios = pedido.Pedido.comentarios ?? string.Empty;
            Assert.IsFalse(comentarios.Contains("REVISAR", StringComparison.OrdinalIgnoreCase), comentarios);
            Assert.IsFalse(comentarios.Contains("ATENCIÓN", StringComparison.OrdinalIgnoreCase), comentarios);
            CollectionAssert.Contains(tiendaSimulada.Pedidas.ToList(), $"ChequesRegalo/Cliente?empresa=1&cliente={CLIENTE_CHEQUE}&fecha=2026-12-16T16:38:35");
            ComprobarReglasLeidasDeCartRules("20875", 44439, 44438);

            // Base: cuadra al céntimo con total_paid_tax_excl
            Assert.AreEqual(82.00M, pedido.Pedido.BaseImponible);
            // Total con IVA: DOCUMENTA lo que pasa hoy. Nesto 82,00 × 1,21 = 99,22; la tienda cobra 99,15 (redondea con IVA cada unidad:
            // 30 × 5,32 = 159,60 frente a 132,00 × 1,21 = 159,72, −0,12; y el cheque con IVA prorrateado, 60,45 frente a 60,50, +0,05).
            // El importador no deja ni aviso, ni línea de redondeo, ni lo toca: los 7 céntimos se quedan en el pedido.
            Assert.AreEqual(99.22M, pedido.Pedido.Total);
            Assert.AreEqual(0.07M, pedido.Pedido.Total - 99.15M);
            Assert.AreEqual(0, pedido.Pedido.Prepagos.Count, "Transferencia: sin prepago al entrar");
        }

        [TestMethod]
        public async Task CasoD_20875_SinPoderPreguntarPorElCheque_QuedaComoCuponConAviso()
        {
            // Sin servicio de cheques (el canal se crea sin él): no se puede preguntar a NestoAPI
            ClienteDelChequePorNif();

            PedidoCanalExterno pedido = await ImportarAsync("FABOCYLPF", CLIENTE_CHEQUE, chequesRegalo: null);

            ComprobarChequeNoAplicado(pedido);
        }

        [TestMethod]
        public async Task CasoD_20875_LaApiDeChequesNoContesta_QuedaComoCuponConAviso()
        {
            // Con el servicio de verdad, pero la API no tiene la ruta (404): ServicioChequesRegalo devuelve null, como si no contestara
            ClienteDelChequePorNif();

            PedidoCanalExterno pedido = await ImportarAsync("FABOCYLPF", CLIENTE_CHEQUE, ServicioChequesContraApiSimulada());

            Assert.IsTrue(tiendaSimulada.Pedidas.Any(p => p.StartsWith("ChequesRegalo/Cliente?", StringComparison.Ordinal)), "Se ha preguntado a la API");
            ComprobarChequeNoAplicado(pedido);
        }

        /// <summary>
        /// Lo que hace hoy el importador si no sabe del cheque: el descuento de la regla (60,454545 con IVA) como TiCKET «CHEQUE REGALO NO
        /// APLICADO: REVISAR» y el aviso «ATENCIÓN CHEQUE REGALO: …» en los comentarios; el Ganavisión se aplica igual.
        /// </summary>
        private static void ComprobarChequeNoAplicado(PedidoCanalExterno pedido)
        {
            var lineas = pedido.Pedido.Lineas.ToList();
            Assert.AreEqual(30, Pagadas(lineas, "24883"), "24883 pagadas");
            Assert.AreEqual(1, DeGanavision(lineas, "42932"), "42932 de Ganavisión, con o sin cheque");
            Assert.IsFalse(lineas.Any(l => l.Producto == PRODUCTO_CHEQUE), "Sin línea del cheque");
            LineaPedidoVentaDTO ticket = lineas.Single(l => l.Producto == "TiCKET");
            Assert.AreEqual(-1, ticket.Cantidad);
            Assert.AreEqual("CHEQUE REGALO NO APLICADO: REVISAR", ticket.texto);
            Assert.AreEqual(-49.96M, ticket.BaseImponible, "60,454545 / 1,21");
            string comentarios = pedido.Pedido.comentarios ?? string.Empty;
            StringAssert.Contains(comentarios, "ATENCIÓN CHEQUE REGALO: ");
            StringAssert.Contains(comentarios, $"NestoAPI no devuelve ningún cheque regalo del cliente {CLIENTE_CHEQUE}");
            Assert.IsFalse(comentarios.Contains("REVISAR GANAVISIÓN", StringComparison.OrdinalIgnoreCase), comentarios);
            Assert.AreEqual(82.04M, pedido.Pedido.BaseImponible, "132,00 − 49,96");
            Assert.AreEqual(99.27M, pedido.Pedido.Total);
        }

        #endregion

        #region Dónde está el código de la regla

        [TestMethod]
        public void XmlReal_OrderCartRulesNoTraeElCodigo_SoloCartRules()
        {
            foreach (string xml in new[] { ORDER_CART_RULES_20870, ORDER_CART_RULES_20871, ORDER_CART_RULES_20873, ORDER_CART_RULES_20875 })
            {
                Assert.IsFalse(XDocument.Parse(xml).Descendants("code").Any(), "order_cart_rules no trae <code>");
            }
            foreach (string xml in new[] { CART_RULE_44425, CART_RULE_44426, CART_RULE_44427, CART_RULE_44429, CART_RULE_44435 })
            {
                string codigo = XDocument.Parse(xml).Element("prestashop").Element("cart_rule").Element("code").Value;
                Assert.IsTrue(codigo.StartsWith("OF-") || codigo.StartsWith("GANA-"), codigo);
            }
        }

        [TestMethod]
        public async Task PrestashopService_LeeElCodigoDeCartRulesYLosImportesDeOrderCartRules()
        {
            PrestashopService servicio = new(Tienda(), _ => CLAVE_FALSA);

            List<ReglaCarritoPrestashop> reglas = await servicio.LeerReglasCarritoAsync("20873");

            Assert.AreEqual(2, reglas.Count);
            ReglaCarritoPrestashop gana = reglas.Single(r => r.Codigo == "GANA-42932-ZAAYFJLODO");
            ReglaCarritoPrestashop oferta = reglas.Single(r => r.Codigo == "OF-9205-CT9DGZELUTAB");
            // Las dos valen lo mismo: solo el código (de cart_rules) las distingue
            Assert.AreEqual(2.58M, gana.ValorSinIva);
            Assert.AreEqual(3.12M, gana.ValorConIva);
            Assert.AreEqual(2.58M, oferta.ValorSinIva);
            Assert.AreEqual(3.12M, oferta.ValorConIva);
            Assert.AreEqual("Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr", gana.Nombre);
            Assert.AreEqual("Oferta 3+1 CARTUCHO NATURDEPIL MENTA 110gr", oferta.Nombre);
            CollectionAssert.Contains(tiendaSimulada.Pedidas.ToList(), "order_cart_rules?filter[id_order]=20873&display=full");
            CollectionAssert.Contains(tiendaSimulada.Pedidas.ToList(), "cart_rules/44429");
            CollectionAssert.Contains(tiendaSimulada.Pedidas.ToList(), "cart_rules/44435");
        }

        #endregion

        #region Ayudantes

        private TiendaPrestashop Tienda()
        {
            TiendaPrestashop nv = TiendaPrestashop.NuevaVision;
            return new TiendaPrestashop
            {
                Nombre = nv.Nombre,
                UrlApi = tiendaSimulada.UrlApi,
                ClaveConfiguracion = nv.ClaveConfiguracion,
                Autenticacion = nv.Autenticacion,
                Serie = nv.Serie,
                ConceptoPrepago = nv.ConceptoPrepago,
                UsaTransportistaDeNestoAPI = nv.UsaTransportistaDeNestoAPI,
                CanjeaChequesRegalo = nv.CanjeaChequesRegalo,
                CanjeaCupones = nv.CanjeaCupones
            };
        }

        /// <summary>
        /// El importador de la tienda de Nueva Visión contra la tienda simulada. El canal crea su PrestashopService con la clave de
        /// clavesSecretas.config; aquí se cambia (por reflexión, sin tocar el código) por uno con la clave falsa y la URL local.
        /// </summary>
        private CanalExternoPedidosPrestashop CrearCanal(IServicioChequesRegalo chequesRegalo = null)
        {
            TiendaPrestashop tienda = Tienda();
            var canal = new CanalExternoPedidosPrestashop(configuracion, clientesLookup, tienda, chequesRegalo);
            FieldInfo campo = typeof(CanalExternoPedidosPrestashop).GetField("servicio", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(campo, "El canal ya no tiene el campo «servicio»: hay que adaptar el test");
            campo.SetValue(canal, new PrestashopService(tienda, _ => CLAVE_FALSA));
            return canal;
        }

        /// <summary>Lo que hace la ventana de pedidos de canales externos: la lista de pedidos y, al elegir uno, sus líneas.</summary>
        private async Task<PedidoCanalExterno> ImportarAsync(string referencia, string clienteEsperado = "31517", IServicioChequesRegalo chequesRegalo = null)
        {
            CanalExternoPedidosPrestashop canal = CrearCanal(chequesRegalo);
            var pedidos = await canal.GetAllPedidosAsync(DateTime.Today.AddDays(-30), 100);
            Assert.AreEqual(4, pedidos.Count, "La lista trae los cuatro pedidos de prueba");
            PedidoCanalExterno pedido = pedidos.Single(p => p.PedidoCanalId == referencia);
            Assert.AreEqual(clienteEsperado, pedido.Pedido.cliente, "31517 = genérico de la tienda online (el NIF inventado no es de nadie)");
            Assert.AreEqual("G21", pedido.Pedido.iva);
            pedido.Pedido.Lineas = await canal.GetLineas(pedido);
            return pedido;
        }

        private static bool EsGanavision(LineaPedidoVentaDTO l)
            => l.tipoLinea == 1 && l.DescuentoLinea == 1M && !l.oferta.HasValue && (l.texto ?? "").EndsWith("(BONIFICADO)");

        private static bool EsRegaloOferta(LineaPedidoVentaDTO l) => l.tipoLinea == 1 && l.oferta.HasValue && l.PrecioUnitario == 0;

        private static bool EsPagada(LineaPedidoVentaDTO l) => l.tipoLinea == 1 && !EsGanavision(l) && !EsRegaloOferta(l);

        private static int Pagadas(List<LineaPedidoVentaDTO> lineas, string producto)
            => lineas.Where(l => l.Producto == producto && EsPagada(l)).Sum(l => l.Cantidad);

        private static int DeOferta(List<LineaPedidoVentaDTO> lineas, string producto)
            => lineas.Where(l => l.Producto == producto && EsRegaloOferta(l)).Sum(l => l.Cantidad);

        private static int DeGanavision(List<LineaPedidoVentaDTO> lineas, string producto)
            => lineas.Where(l => l.Producto == producto && EsGanavision(l)).Sum(l => l.Cantidad);

        /// <summary>La forma de la plantilla: línea de pago con N y línea de oferta con M a precio 0, con el mismo número de oferta.</summary>
        private static void ComprobarOfertaComoPlantilla(List<LineaPedidoVentaDTO> lineas, string producto, int pagadas, int regaladas)
        {
            LineaPedidoVentaDTO pago = lineas.Single(l => l.Producto == producto && l.oferta.HasValue && l.PrecioUnitario > 0);
            LineaPedidoVentaDTO regalo = lineas.Single(l => l.Producto == producto && EsRegaloOferta(l));
            Assert.AreEqual(pagadas, pago.Cantidad);
            Assert.AreEqual(regaladas, regalo.Cantidad);
            Assert.AreEqual(pago.oferta, regalo.oferta, "Mismo número de oferta en la de pago y la de regalo");
            Assert.AreEqual(0M, pago.DescuentoLinea, "La de pago sin descuento");
            Assert.AreEqual(0M, regalo.BaseImponible);
            Assert.IsFalse(regalo.AplicarDescuento);
        }

        /// <summary>
        /// Condición de Carlos: IDÉNTICA a la de la plantilla de venta («Añadir líneas de regalos»): línea aparte de producto, al precio
        /// de la tienda (novedad 1330), 100 % de descuento de línea, DescuentoProducto 0, sin Aplicar Dto, sin oferta, «NOMBRE (BONIFICADO)».
        /// </summary>
        private static void ComprobarGanavisionComoPlantilla(List<LineaPedidoVentaDTO> lineas, string producto, int unidades)
        {
            LineaPedidoVentaDTO regalo = lineas.Single(l => l.Producto == producto && EsGanavision(l));
            Assert.AreEqual(unidades, regalo.Cantidad);
            Assert.AreEqual((byte)1, regalo.tipoLinea);
            Assert.AreEqual(PRECIO_TIENDA_42932, regalo.PrecioUnitario, "Al precio de la tienda, no a la tarifa (novedad 1330)");
            Assert.AreEqual(1M, regalo.DescuentoLinea);
            Assert.AreEqual(0M, regalo.DescuentoProducto);
            Assert.IsFalse(regalo.AplicarDescuento);
            Assert.IsNull(regalo.oferta);
            Assert.AreEqual(NOMBRE_FICHA_42932 + " (BONIFICADO)", regalo.texto);
            Assert.AreEqual(0M, regalo.BaseImponible, "ValidadorGanavisiones la reconoce por BaseImponible 0 y sin oferta");
            Assert.AreEqual("ALG", regalo.almacen);
            Assert.AreEqual("G21", regalo.iva);
            Assert.AreEqual(0.21M, regalo.PorcentajeIva);
            Assert.IsTrue(regalo.vistoBueno);
            Assert.AreEqual(0, regalo.id);
            // Una sola línea de Ganavisión por producto, aparte de las de pago
            Assert.AreEqual(1, lineas.Count(l => l.Producto == producto && EsGanavision(l)));
        }

        private static void ComprobarSinAvisosNiTicket(PedidoCanalExterno pedido)
        {
            string comentarios = pedido.Pedido.comentarios ?? string.Empty;
            Assert.IsFalse(comentarios.Contains("REVISAR", StringComparison.OrdinalIgnoreCase), "Sin avisos REVISAR…: " + comentarios);
            Assert.IsFalse(pedido.Pedido.Lineas.Any(l => l.Cantidad < 0), "Sin línea de cupón/TiCKET con el descuento de la tienda");
            Assert.AreEqual(1, pedido.Pedido.Lineas.Count(l => l.Producto == "62400003"), "Una línea de portes");
            Assert.AreEqual(3.50M, Math.Round(pedido.Pedido.Lineas.Single(l => l.Producto == "62400003").BaseImponible, 2), "Portes 3,50 sin IVA");
            Assert.AreEqual(0, pedido.Pedido.Prepagos.Count, "Transferencia: sin prepago al entrar");
        }

        /// <summary>
        /// La base de Nesto cuadra al céntimo con total_paid_tax_excl. El total con IVA se compara con total_paid con 1 céntimo de
        /// tolerancia: PrestaShop (round_type 1) redondea con IVA cada precio unitario y Nesto calcula el IVA sobre la base; ese céntimo
        /// no lo reparte el importador (CLAUDE.md de Nesto) y, con prepago, lo regulariza la API al facturar.
        /// </summary>
        private static void ComprobarTotales(PedidoVentaDTO pedido, decimal totalPaidSinIva, decimal totalPaid)
        {
            Assert.AreEqual(totalPaidSinIva, pedido.BaseImponible, "Base imponible de Nesto = total_paid_tax_excl");
            Assert.IsTrue(Math.Abs(pedido.Total - totalPaid) <= 0.01M,
                $"Total de Nesto {pedido.Total} frente a total_paid {totalPaid}: más de 1 céntimo de diferencia");
        }

        /// <summary>El código de cada regla se ha pedido a cart_rules/{id} (en order_cart_rules no está).</summary>
        private void ComprobarReglasLeidasDeCartRules(string idPedido, params int[] idsCartRule)
        {
            List<string> pedidas = tiendaSimulada.Pedidas.ToList();
            CollectionAssert.Contains(pedidas, $"order_cart_rules?filter[id_order]={idPedido}&display=full");
            foreach (int id in idsCartRule)
            {
                CollectionAssert.Contains(pedidas, $"cart_rules/{id}");
            }
        }

        private static void ServirXmlReales(TiendaSimulada tienda)
        {
            tienda.Servir("orders?filter[current_state]=[2|3|10|58]", ListadoPedidos(20870, 20871, 20873, 20875));
            tienda.Servir("orders?filter[reference]=FABOCYLPF", ListadoPedidos(20875));
            tienda.Servir("orders/20875", ORDER_20875);
            tienda.Servir("order_cart_rules?filter[id_order]=20875&display=full", ORDER_CART_RULES_20875);
            tienda.Servir("cart_rules/44438", CART_RULE_44438);
            tienda.Servir("cart_rules/44439", CART_RULE_44439);
            tienda.Servir("orders?filter[reference]=RHWHKPNYD", ListadoPedidos(20870));
            tienda.Servir("orders?filter[reference]=XRWJPSQTQ", ListadoPedidos(20871));
            tienda.Servir("orders?filter[reference]=UOQQKEFNB", ListadoPedidos(20873));
            tienda.Servir("orders/20870", ORDER_20870);
            tienda.Servir("orders/20871", ORDER_20871);
            tienda.Servir("orders/20873", ORDER_20873);
            tienda.Servir("order_cart_rules?filter[id_order]=20870&display=full", ORDER_CART_RULES_20870);
            tienda.Servir("order_cart_rules?filter[id_order]=20871&display=full", ORDER_CART_RULES_20871);
            tienda.Servir("order_cart_rules?filter[id_order]=20873&display=full", ORDER_CART_RULES_20873);
            tienda.Servir("cart_rules/44425", CART_RULE_44425);
            tienda.Servir("cart_rules/44426", CART_RULE_44426);
            tienda.Servir("cart_rules/44427", CART_RULE_44427);
            tienda.Servir("cart_rules/44429", CART_RULE_44429);
            tienda.Servir("cart_rules/44435", CART_RULE_44435);
            tienda.Servir("customers/20744", CUSTOMER_20744);
            tienda.Servir("addresses/62118", ADDRESS_62118);
            tienda.Servir("states/421", STATE_421_INVENTADO);
            tienda.Servir("countries/6", COUNTRY_6_INVENTADO);
        }

        // Forma estándar del listado de PrestaShop (inventado: el artefacto no lo trae)
        private static string ListadoPedidos(params int[] ids)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<prestashop xmlns:xlink=\"http://www.w3.org/1999/xlink\">\n<orders>\n");
            foreach (int id in ids)
            {
                sb.Append($"\t<order id=\"{id}\" xlink:href=\"{DOMINIO_TIENDA_PRUEBAS}/orders/{id}\"/>\n");
            }
            sb.Append("</orders>\n</prestashop>\n");
            return sb.ToString();
        }

        /// <summary>
        /// La red, y nada más: un servidor HTTP/1.1 mínimo en 127.0.0.1 que sirve los XML por recurso (ruta y consulta ya decodificadas,
        /// sin «/api/»), cambia el dominio de la tienda de pruebas de los xlink:href por el suyo y apunta lo que se le pide. Lo que no
        /// conoce, 404 (el servicio lanza y el test falla diciendo el recurso).
        /// </summary>
        private sealed class TiendaSimulada : IDisposable
        {
            private readonly string dominioReal;
            private readonly TcpListener escucha = new(IPAddress.Loopback, 0);
            private readonly Dictionary<string, string> recursos = new(StringComparer.Ordinal);
            private readonly CancellationTokenSource cancelar = new();

            public TiendaSimulada(string dominioReal)
            {
                this.dominioReal = dominioReal;
                escucha.Start();
                UrlApi = $"http://127.0.0.1:{((IPEndPoint)escucha.LocalEndpoint).Port}/api";
                _ = Task.Run(AtenderAsync);
            }

            public string UrlApi { get; }
            public ConcurrentQueue<string> Pedidas { get; } = new();

            public void Servir(string recurso, string xml) => recursos[recurso] = xml;

            private async Task AtenderAsync()
            {
                while (!cancelar.IsCancellationRequested)
                {
                    TcpClient cliente;
                    try
                    {
                        cliente = await escucha.AcceptTcpClientAsync(cancelar.Token);
                    }
                    catch (Exception)
                    {
                        return;
                    }
                    _ = Task.Run(() => ResponderAsync(cliente));
                }
            }

            private async Task ResponderAsync(TcpClient cliente)
            {
                using (cliente)
                {
                    NetworkStream flujo = cliente.GetStream();
                    using var lector = new StreamReader(flujo, Encoding.ASCII, false, 1024, leaveOpen: true);
                    string primeraLinea = await lector.ReadLineAsync();
                    string cabecera;
                    while (!string.IsNullOrEmpty(cabecera = await lector.ReadLineAsync()))
                    {
                    }
                    if (primeraLinea == null)
                    {
                        return;
                    }
                    string recurso = Uri.UnescapeDataString(primeraLinea.Split(' ')[1]);
                    if (recurso.StartsWith("/api/", StringComparison.Ordinal))
                    {
                        recurso = recurso[5..];
                    }
                    Pedidas.Enqueue(recurso);

                    string estado;
                    byte[] cuerpo;
                    if (recursos.TryGetValue(recurso, out string xml))
                    {
                        estado = "200 OK";
                        cuerpo = Encoding.UTF8.GetBytes(xml.Replace(dominioReal, UrlApi));
                    }
                    else
                    {
                        estado = "404 Not Found";
                        cuerpo = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><prestashop/>");
                    }
                    byte[] cabeceras = Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 {estado}\r\nContent-Type: text/xml; charset=utf-8\r\nContent-Length: {cuerpo.Length}\r\nConnection: close\r\n\r\n");
                    await flujo.WriteAsync(cabeceras);
                    await flujo.WriteAsync(cuerpo);
                    await flujo.FlushAsync();
                }
            }

            public void Dispose()
            {
                cancelar.Cancel();
                escucha.Stop();
            }
        }

        #endregion

        #region XML reales del webservice (tienda de pruebas, 16/12/26; claves del cliente sustituidas por «QUITADO»)

        private const string ORDER_20870 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order>
	<id><![CDATA[20870]]></id>
	<id_address_delivery xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_delivery>
	<id_address_invoice xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_invoice>
	<id_cart xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carts/223804"><![CDATA[223804]]></id_cart>
	<id_currency xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/currencies/1"><![CDATA[1]]></id_currency>
	<id_lang xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[3]]></id_lang>
	<id_customer xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customers/20744"><![CDATA[20744]]></id_customer>
	<id_carrier xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carriers/163"><![CDATA[163]]></id_carrier>
	<current_state xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/order_states/10"><![CDATA[10]]></current_state>
	<module><![CDATA[ps_wirepayment]]></module>
	<invoice_number><![CDATA[0]]></invoice_number>
	<invoice_date><![CDATA[0000-00-00 00:00:00]]></invoice_date>
	<delivery_number><![CDATA[0]]></delivery_number>
	<delivery_date><![CDATA[0000-00-00 00:00:00]]></delivery_date>
	<valid><![CDATA[0]]></valid>
	<date_add><![CDATA[2026-12-16 16:27:15]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:27:16]]></date_upd>
	<shipping_number notFilterable="true"><![CDATA[]]></shipping_number>
	<note><![CDATA[]]></note>
	<id_shop_group><![CDATA[1]]></id_shop_group>
	<id_shop><![CDATA[1]]></id_shop>
	<secure_key><![CDATA[QUITADO]]></secure_key>
	<payment><![CDATA[Pagos por transferencia bancaria]]></payment>
	<recyclable><![CDATA[0]]></recyclable>
	<gift><![CDATA[0]]></gift>
	<gift_message><![CDATA[]]></gift_message>
	<mobile_theme><![CDATA[0]]></mobile_theme>
	<total_discounts><![CDATA[6.690000]]></total_discounts>
	<total_discounts_tax_incl><![CDATA[6.690000]]></total_discounts_tax_incl>
	<total_discounts_tax_excl><![CDATA[5.530000]]></total_discounts_tax_excl>
	<total_paid><![CDATA[40.510000]]></total_paid>
	<total_paid_tax_incl><![CDATA[40.510000]]></total_paid_tax_incl>
	<total_paid_tax_excl><![CDATA[33.470000]]></total_paid_tax_excl>
	<total_paid_real><![CDATA[0.000000]]></total_paid_real>
	<total_products><![CDATA[35.500000]]></total_products>
	<total_products_wt><![CDATA[42.960000]]></total_products_wt>
	<total_shipping><![CDATA[4.240000]]></total_shipping>
	<total_shipping_tax_incl><![CDATA[4.240000]]></total_shipping_tax_incl>
	<total_shipping_tax_excl><![CDATA[3.500000]]></total_shipping_tax_excl>
	<carrier_tax_rate><![CDATA[21.000]]></carrier_tax_rate>
	<total_wrapping><![CDATA[0.000000]]></total_wrapping>
	<total_wrapping_tax_incl><![CDATA[0.000000]]></total_wrapping_tax_incl>
	<total_wrapping_tax_excl><![CDATA[0.000000]]></total_wrapping_tax_excl>
	<round_mode><![CDATA[2]]></round_mode>
	<round_type><![CDATA[1]]></round_type>
	<conversion_rate><![CDATA[1.000000]]></conversion_rate>
	<reference><![CDATA[RHWHKPNYD]]></reference>
<associations>
<order_rows nodeType="order_row" virtualEntity="true">
	<order_row>
	<id><![CDATA[61780]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/24391"><![CDATA[24391]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[4]]></product_quantity>
	<product_name><![CDATA[CEPILLO BROSSAGE]]></product_name>
	<product_reference><![CDATA[24391]]></product_reference>
	<product_ean13><![CDATA[]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[2.950010]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[3.569512]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[2.950010]]></unit_price_tax_excl>
	</order_row>
	<order_row>
	<id><![CDATA[61781]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/24883"><![CDATA[24883]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[6]]></product_quantity>
	<product_name><![CDATA[TOALLA MANICURA 30*40 cm SPUN LACE 100und]]></product_name>
	<product_reference><![CDATA[24883]]></product_reference>
	<product_ean13><![CDATA[1]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[3.519992]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[4.259190]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[3.519992]]></unit_price_tax_excl>
	</order_row>
	<order_row>
	<id><![CDATA[61782]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/64222"><![CDATA[64222]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[1]]></product_quantity>
	<product_name><![CDATA[CARTUCHO NATURDEPIL MENTA 110gr]]></product_name>
	<product_reference><![CDATA[42932]]></product_reference>
	<product_ean13><![CDATA[8421421108014]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[2.579990]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[3.121788]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[2.579990]]></unit_price_tax_excl>
	</order_row>
</order_rows>
</associations>
</order>
</prestashop>
""";

        private const string ORDER_CART_RULES_20870 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order_cart_rules>
<order_cart_rule>
	<id><![CDATA[2291]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20870"><![CDATA[20870]]></id_order>
	<id_cart_rule><![CDATA[44425]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></name>
	<value><![CDATA[3.120000]]></value>
	<value_tax_excl><![CDATA[2.580000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
<order_cart_rule>
	<id><![CDATA[2292]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20870"><![CDATA[20870]]></id_order>
	<id_cart_rule><![CDATA[44426]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Oferta 3+1 CEPILLO BROSSAGE]]></name>
	<value><![CDATA[3.570000]]></value>
	<value_tax_excl><![CDATA[2.950000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
</order_cart_rules>
</prestashop>
""";

        private const string CART_RULE_44425 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44425]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2026-12-16 15:27:14]]></date_from>
	<date_to><![CDATA[2027-01-15 16:27:14]]></date_to>
	<description><![CDATA[Regalo de Ganavisiones (módulo nestoganavisiones). No editar a mano.]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[GANA-42932-GREFVL0FCQ]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[1]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[64222]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:27:14]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:27:15]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string CART_RULE_44426 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44426]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2000-01-01 00:00:00]]></date_from>
	<date_to><![CDATA[2027-01-31 23:59:59]]></date_to>
	<description><![CDATA[Nesto NM 9204: 3+1 normal (la mantiene NestoSync: no editar a mano)]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[OF-9204-TNTNGK03KYDF]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[0]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[24391]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:27:15]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:27:15]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Oferta 3+1 CEPILLO BROSSAGE]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string ORDER_20871 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order>
	<id><![CDATA[20871]]></id>
	<id_address_delivery xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_delivery>
	<id_address_invoice xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_invoice>
	<id_cart xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carts/223805"><![CDATA[223805]]></id_cart>
	<id_currency xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/currencies/1"><![CDATA[1]]></id_currency>
	<id_lang xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[3]]></id_lang>
	<id_customer xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customers/20744"><![CDATA[20744]]></id_customer>
	<id_carrier xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carriers/163"><![CDATA[163]]></id_carrier>
	<current_state xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/order_states/10"><![CDATA[10]]></current_state>
	<module><![CDATA[ps_wirepayment]]></module>
	<invoice_number><![CDATA[0]]></invoice_number>
	<invoice_date><![CDATA[0000-00-00 00:00:00]]></invoice_date>
	<delivery_number><![CDATA[0]]></delivery_number>
	<delivery_date><![CDATA[0000-00-00 00:00:00]]></delivery_date>
	<valid><![CDATA[0]]></valid>
	<date_add><![CDATA[2026-12-16 16:27:19]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:27:20]]></date_upd>
	<shipping_number notFilterable="true"><![CDATA[]]></shipping_number>
	<note><![CDATA[]]></note>
	<id_shop_group><![CDATA[1]]></id_shop_group>
	<id_shop><![CDATA[1]]></id_shop>
	<secure_key><![CDATA[QUITADO]]></secure_key>
	<payment><![CDATA[Pagos por transferencia bancaria]]></payment>
	<recyclable><![CDATA[0]]></recyclable>
	<gift><![CDATA[0]]></gift>
	<gift_message><![CDATA[]]></gift_message>
	<mobile_theme><![CDATA[0]]></mobile_theme>
	<total_discounts><![CDATA[3.120000]]></total_discounts>
	<total_discounts_tax_incl><![CDATA[3.120000]]></total_discounts_tax_incl>
	<total_discounts_tax_excl><![CDATA[2.580000]]></total_discounts_tax_excl>
	<total_paid><![CDATA[44.560000]]></total_paid>
	<total_paid_tax_incl><![CDATA[44.560000]]></total_paid_tax_incl>
	<total_paid_tax_excl><![CDATA[36.820000]]></total_paid_tax_excl>
	<total_paid_real><![CDATA[0.000000]]></total_paid_real>
	<total_products><![CDATA[35.900000]]></total_products>
	<total_products_wt><![CDATA[43.440000]]></total_products_wt>
	<total_shipping><![CDATA[4.240000]]></total_shipping>
	<total_shipping_tax_incl><![CDATA[4.240000]]></total_shipping_tax_incl>
	<total_shipping_tax_excl><![CDATA[3.500000]]></total_shipping_tax_excl>
	<carrier_tax_rate><![CDATA[21.000]]></carrier_tax_rate>
	<total_wrapping><![CDATA[0.000000]]></total_wrapping>
	<total_wrapping_tax_incl><![CDATA[0.000000]]></total_wrapping_tax_incl>
	<total_wrapping_tax_excl><![CDATA[0.000000]]></total_wrapping_tax_excl>
	<round_mode><![CDATA[2]]></round_mode>
	<round_type><![CDATA[1]]></round_type>
	<conversion_rate><![CDATA[1.000000]]></conversion_rate>
	<reference><![CDATA[XRWJPSQTQ]]></reference>
<associations>
<order_rows nodeType="order_row" virtualEntity="true">
	<order_row>
	<id><![CDATA[61783]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/24883"><![CDATA[24883]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[8]]></product_quantity>
	<product_name><![CDATA[TOALLA MANICURA 30*40 cm SPUN LACE 100und]]></product_name>
	<product_reference><![CDATA[24883]]></product_reference>
	<product_ean13><![CDATA[1]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[3.519992]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[4.259190]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[3.519992]]></unit_price_tax_excl>
	</order_row>
	<order_row>
	<id><![CDATA[61784]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/64222"><![CDATA[64222]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[3]]></product_quantity>
	<product_name><![CDATA[CARTUCHO NATURDEPIL MENTA 110gr]]></product_name>
	<product_reference><![CDATA[42932]]></product_reference>
	<product_ean13><![CDATA[8421421108014]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[2.579990]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[3.121788]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[2.579990]]></unit_price_tax_excl>
	</order_row>
</order_rows>
</associations>
</order>
</prestashop>
""";

        private const string ORDER_CART_RULES_20871 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order_cart_rules>
<order_cart_rule>
	<id><![CDATA[2293]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20871"><![CDATA[20871]]></id_order>
	<id_cart_rule><![CDATA[44427]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></name>
	<value><![CDATA[3.120000]]></value>
	<value_tax_excl><![CDATA[2.580000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
</order_cart_rules>
</prestashop>
""";

        private const string CART_RULE_44427 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44427]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2026-12-16 15:27:18]]></date_from>
	<date_to><![CDATA[2027-01-15 16:27:18]]></date_to>
	<description><![CDATA[Regalo de Ganavisiones (módulo nestoganavisiones). No editar a mano.]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[GANA-42932-IP4YWD6MKV]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[1]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[64222]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:27:18]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:27:19]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string ORDER_20873 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order>
	<id><![CDATA[20873]]></id>
	<id_address_delivery xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_delivery>
	<id_address_invoice xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_invoice>
	<id_cart xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carts/223808"><![CDATA[223808]]></id_cart>
	<id_currency xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/currencies/1"><![CDATA[1]]></id_currency>
	<id_lang xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[3]]></id_lang>
	<id_customer xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customers/20744"><![CDATA[20744]]></id_customer>
	<id_carrier xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carriers/163"><![CDATA[163]]></id_carrier>
	<current_state xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/order_states/10"><![CDATA[10]]></current_state>
	<module><![CDATA[ps_wirepayment]]></module>
	<invoice_number><![CDATA[0]]></invoice_number>
	<invoice_date><![CDATA[0000-00-00 00:00:00]]></invoice_date>
	<delivery_number><![CDATA[0]]></delivery_number>
	<delivery_date><![CDATA[0000-00-00 00:00:00]]></delivery_date>
	<valid><![CDATA[0]]></valid>
	<date_add><![CDATA[2026-12-16 16:28:22]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:28:22]]></date_upd>
	<shipping_number notFilterable="true"><![CDATA[]]></shipping_number>
	<note><![CDATA[]]></note>
	<id_shop_group><![CDATA[1]]></id_shop_group>
	<id_shop><![CDATA[1]]></id_shop>
	<secure_key><![CDATA[QUITADO]]></secure_key>
	<payment><![CDATA[Pagos por transferencia bancaria]]></payment>
	<recyclable><![CDATA[0]]></recyclable>
	<gift><![CDATA[0]]></gift>
	<gift_message><![CDATA[]]></gift_message>
	<mobile_theme><![CDATA[0]]></mobile_theme>
	<total_discounts><![CDATA[6.240000]]></total_discounts>
	<total_discounts_tax_incl><![CDATA[6.240000]]></total_discounts_tax_incl>
	<total_discounts_tax_excl><![CDATA[5.160000]]></total_discounts_tax_excl>
	<total_paid><![CDATA[47.680000]]></total_paid>
	<total_paid_tax_incl><![CDATA[47.680000]]></total_paid_tax_incl>
	<total_paid_tax_excl><![CDATA[39.400000]]></total_paid_tax_excl>
	<total_paid_real><![CDATA[0.000000]]></total_paid_real>
	<total_products><![CDATA[41.060000]]></total_products>
	<total_products_wt><![CDATA[49.680000]]></total_products_wt>
	<total_shipping><![CDATA[4.240000]]></total_shipping>
	<total_shipping_tax_incl><![CDATA[4.240000]]></total_shipping_tax_incl>
	<total_shipping_tax_excl><![CDATA[3.500000]]></total_shipping_tax_excl>
	<carrier_tax_rate><![CDATA[21.000]]></carrier_tax_rate>
	<total_wrapping><![CDATA[0.000000]]></total_wrapping>
	<total_wrapping_tax_incl><![CDATA[0.000000]]></total_wrapping_tax_incl>
	<total_wrapping_tax_excl><![CDATA[0.000000]]></total_wrapping_tax_excl>
	<round_mode><![CDATA[2]]></round_mode>
	<round_type><![CDATA[1]]></round_type>
	<conversion_rate><![CDATA[1.000000]]></conversion_rate>
	<reference><![CDATA[UOQQKEFNB]]></reference>
<associations>
<order_rows nodeType="order_row" virtualEntity="true">
	<order_row>
	<id><![CDATA[61787]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/24883"><![CDATA[24883]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[8]]></product_quantity>
	<product_name><![CDATA[TOALLA MANICURA 30*40 cm SPUN LACE 100und]]></product_name>
	<product_reference><![CDATA[24883]]></product_reference>
	<product_ean13><![CDATA[1]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[3.519992]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[4.259190]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[3.519992]]></unit_price_tax_excl>
	</order_row>
	<order_row>
	<id><![CDATA[61788]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/64222"><![CDATA[64222]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[5]]></product_quantity>
	<product_name><![CDATA[CARTUCHO NATURDEPIL MENTA 110gr]]></product_name>
	<product_reference><![CDATA[42932]]></product_reference>
	<product_ean13><![CDATA[8421421108014]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[2.579990]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[3.121788]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[2.579990]]></unit_price_tax_excl>
	</order_row>
</order_rows>
</associations>
</order>
</prestashop>
""";

        private const string ORDER_CART_RULES_20873 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order_cart_rules>
<order_cart_rule>
	<id><![CDATA[2295]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20873"><![CDATA[20873]]></id_order>
	<id_cart_rule><![CDATA[44429]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></name>
	<value><![CDATA[3.120000]]></value>
	<value_tax_excl><![CDATA[2.580000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
<order_cart_rule>
	<id><![CDATA[2296]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20873"><![CDATA[20873]]></id_order>
	<id_cart_rule><![CDATA[44435]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Oferta 3+1 CARTUCHO NATURDEPIL MENTA 110gr]]></name>
	<value><![CDATA[3.120000]]></value>
	<value_tax_excl><![CDATA[2.580000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
</order_cart_rules>
</prestashop>
""";

        private const string CART_RULE_44429 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44429]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2026-12-16 15:28:02]]></date_from>
	<date_to><![CDATA[2027-01-15 16:28:02]]></date_to>
	<description><![CDATA[Regalo de Ganavisiones (módulo nestoganavisiones). No editar a mano.]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[GANA-42932-ZAAYFJLODO]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[1]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[64222]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:28:02]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:28:22]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string CART_RULE_44435 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44435]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2000-01-01 00:00:00]]></date_from>
	<date_to><![CDATA[2027-01-31 23:59:59]]></date_to>
	<description><![CDATA[Nesto NM 9205: 3+1 caso c (la mantiene NestoSync: no editar a mano)]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[OF-9205-CT9DGZELUTAB]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[0]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[64222]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:28:21]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:28:22]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Oferta 3+1 CARTUCHO NATURDEPIL MENTA 110gr]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string CUSTOMER_20744 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<customer>
	<id><![CDATA[20744]]></id>
	<id_default_group xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/groups/2"><![CDATA[2]]></id_default_group>
	<id_lang xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[3]]></id_lang>
	<newsletter_date_add><![CDATA[0000-00-00 00:00:00]]></newsletter_date_add>
	<ip_registration_newsletter><![CDATA[]]></ip_registration_newsletter>
	<last_passwd_gen><![CDATA[QUITADO]]></last_passwd_gen>
	<secure_key><![CDATA[QUITADO]]></secure_key>
	<deleted><![CDATA[0]]></deleted>
	<passwd><![CDATA[QUITADO]]></passwd>
	<lastname><![CDATA[Ofertas Pro]]></lastname>
	<firstname><![CDATA[Prueba]]></firstname>
	<email><![CDATA[prueba-nm-pro@example.com]]></email>
	<id_gender><![CDATA[0]]></id_gender>
	<birthday><![CDATA[0000-00-00]]></birthday>
	<newsletter><![CDATA[0]]></newsletter>
	<optin><![CDATA[0]]></optin>
	<website><![CDATA[]]></website>
	<company><![CDATA[]]></company>
	<siret><![CDATA[]]></siret>
	<ape><![CDATA[]]></ape>
	<outstanding_allow_amount><![CDATA[0.000000]]></outstanding_allow_amount>
	<show_public_prices><![CDATA[0]]></show_public_prices>
	<id_risk><![CDATA[0]]></id_risk>
	<max_payment_days><![CDATA[0]]></max_payment_days>
	<active><![CDATA[1]]></active>
	<note><![CDATA[]]></note>
	<is_guest><![CDATA[0]]></is_guest>
	<id_shop><![CDATA[1]]></id_shop>
	<id_shop_group><![CDATA[1]]></id_shop_group>
	<date_add><![CDATA[2026-12-14 16:15:10]]></date_add>
	<date_upd><![CDATA[2026-12-14 16:15:20]]></date_upd>
	<reset_password_token><![CDATA[QUITADO]]></reset_password_token>
	<reset_password_validity><![CDATA[0000-00-00 00:00:00]]></reset_password_validity>
<associations>
<groups nodeType="group" api="groups">
	<group xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/groups/2">
	<id><![CDATA[2]]></id>
	</group>
</groups>
</associations>
</customer>
</prestashop>
""";

        private const string ADDRESS_62118 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<address>
	<id><![CDATA[62118]]></id>
	<id_customer xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customers/20744"><![CDATA[20744]]></id_customer>
	<id_manufacturer><![CDATA[0]]></id_manufacturer>
	<id_supplier><![CDATA[0]]></id_supplier>
	<id_warehouse><![CDATA[0]]></id_warehouse>
	<id_country xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/countries/6"><![CDATA[6]]></id_country>
	<id_state xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/states/421"><![CDATA[421]]></id_state>
	<alias><![CDATA[Prueba]]></alias>
	<company><![CDATA[]]></company>
	<lastname><![CDATA[De Prueba]]></lastname>
	<firstname><![CDATA[Cliente]]></firstname>
	<vat_number><![CDATA[]]></vat_number>
	<address1><![CDATA[Calle Inventada 1]]></address1>
	<address2><![CDATA[]]></address2>
	<postcode><![CDATA[28001]]></postcode>
	<city><![CDATA[Madrid]]></city>
	<other><![CDATA[]]></other>
	<phone><![CDATA[600000000]]></phone>
	<phone_mobile><![CDATA[600000000]]></phone_mobile>
	<dni><![CDATA[00000000T]]></dni>
	<deleted><![CDATA[0]]></deleted>
	<date_add><![CDATA[2026-12-16 16:26:30]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:26:30]]></date_upd>
</address>
</prestashop>
""";

        private const string ORDER_20875 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order>
	<id><![CDATA[20875]]></id>
	<id_address_delivery xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_delivery>
	<id_address_invoice xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/addresses/62118"><![CDATA[62118]]></id_address_invoice>
	<id_cart xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carts/223810"><![CDATA[223810]]></id_cart>
	<id_currency xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/currencies/1"><![CDATA[1]]></id_currency>
	<id_lang xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[3]]></id_lang>
	<id_customer xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customers/20744"><![CDATA[20744]]></id_customer>
	<id_carrier xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/carriers/163"><![CDATA[163]]></id_carrier>
	<current_state xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/order_states/10"><![CDATA[10]]></current_state>
	<module><![CDATA[ps_wirepayment]]></module>
	<invoice_number><![CDATA[0]]></invoice_number>
	<invoice_date><![CDATA[0000-00-00 00:00:00]]></invoice_date>
	<delivery_number><![CDATA[0]]></delivery_number>
	<delivery_date><![CDATA[0000-00-00 00:00:00]]></delivery_date>
	<valid><![CDATA[0]]></valid>
	<date_add><![CDATA[2026-12-16 16:38:35]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:38:35]]></date_upd>
	<shipping_number notFilterable="true"><![CDATA[]]></shipping_number>
	<note><![CDATA[]]></note>
	<id_shop_group><![CDATA[1]]></id_shop_group>
	<id_shop><![CDATA[1]]></id_shop>
	<secure_key><![CDATA[QUITADO]]></secure_key>
	<payment><![CDATA[Pagos por transferencia bancaria]]></payment>
	<recyclable><![CDATA[0]]></recyclable>
	<gift><![CDATA[0]]></gift>
	<gift_message><![CDATA[]]></gift_message>
	<mobile_theme><![CDATA[0]]></mobile_theme>
	<total_discounts><![CDATA[63.570000]]></total_discounts>
	<total_discounts_tax_incl><![CDATA[63.570000]]></total_discounts_tax_incl>
	<total_discounts_tax_excl><![CDATA[52.580000]]></total_discounts_tax_excl>
	<total_paid><![CDATA[99.150000]]></total_paid>
	<total_paid_tax_incl><![CDATA[99.150000]]></total_paid_tax_incl>
	<total_paid_tax_excl><![CDATA[82.000000]]></total_paid_tax_excl>
	<total_paid_real><![CDATA[0.000000]]></total_paid_real>
	<total_products><![CDATA[134.580000]]></total_products>
	<total_products_wt><![CDATA[162.720000]]></total_products_wt>
	<total_shipping><![CDATA[0.000000]]></total_shipping>
	<total_shipping_tax_incl><![CDATA[0.000000]]></total_shipping_tax_incl>
	<total_shipping_tax_excl><![CDATA[0.000000]]></total_shipping_tax_excl>
	<carrier_tax_rate><![CDATA[21.000]]></carrier_tax_rate>
	<total_wrapping><![CDATA[0.000000]]></total_wrapping>
	<total_wrapping_tax_incl><![CDATA[0.000000]]></total_wrapping_tax_incl>
	<total_wrapping_tax_excl><![CDATA[0.000000]]></total_wrapping_tax_excl>
	<round_mode><![CDATA[2]]></round_mode>
	<round_type><![CDATA[1]]></round_type>
	<conversion_rate><![CDATA[1.000000]]></conversion_rate>
	<reference><![CDATA[FABOCYLPF]]></reference>
<associations>
<order_rows nodeType="order_row" virtualEntity="true">
	<order_row>
	<id><![CDATA[61791]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/24883"><![CDATA[24883]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[30]]></product_quantity>
	<product_name><![CDATA[TOALLA MANICURA 30*40 cm SPUN LACE 100und]]></product_name>
	<product_reference><![CDATA[24883]]></product_reference>
	<product_ean13><![CDATA[1]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[4.399990]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[5.323988]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[4.399990]]></unit_price_tax_excl>
	</order_row>
	<order_row>
	<id><![CDATA[61792]]></id>
	<product_id xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/products/64222"><![CDATA[64222]]></product_id>
	<product_attribute_id><![CDATA[0]]></product_attribute_id>
	<product_quantity><![CDATA[1]]></product_quantity>
	<product_name><![CDATA[CARTUCHO NATURDEPIL MENTA 110gr]]></product_name>
	<product_reference><![CDATA[42932]]></product_reference>
	<product_ean13><![CDATA[8421421108014]]></product_ean13>
	<product_isbn><![CDATA[]]></product_isbn>
	<product_upc><![CDATA[]]></product_upc>
	<product_price><![CDATA[2.579990]]></product_price>
	<id_customization xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/customizations/0"><![CDATA[0]]></id_customization>
	<unit_price_tax_incl><![CDATA[3.121788]]></unit_price_tax_incl>
	<unit_price_tax_excl><![CDATA[2.579990]]></unit_price_tax_excl>
	</order_row>
</order_rows>
</associations>
</order>
</prestashop>
""";

        private const string ORDER_CART_RULES_20875 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<order_cart_rules>
<order_cart_rule>
	<id><![CDATA[2299]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20875"><![CDATA[20875]]></id_order>
	<id_cart_rule><![CDATA[44439]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></name>
	<value><![CDATA[3.120000]]></value>
	<value_tax_excl><![CDATA[2.580000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
<order_cart_rule>
	<id><![CDATA[2300]]></id>
	<id_order xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/orders/20875"><![CDATA[20875]]></id_order>
	<id_cart_rule><![CDATA[44438]]></id_cart_rule>
	<id_order_invoice><![CDATA[0]]></id_order_invoice>
	<name><![CDATA[Cheque regalo 50 € (PRUEBA)]]></name>
	<value><![CDATA[60.454545]]></value>
	<value_tax_excl><![CDATA[50.000000]]></value_tax_excl>
	<free_shipping><![CDATA[0]]></free_shipping>
	<deleted><![CDATA[0]]></deleted>
</order_cart_rule>
</order_cart_rules>
</prestashop>
""";

        private const string CART_RULE_44438 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44438]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2026-12-16 15:38:30]]></date_from>
	<date_to><![CDATA[2026-12-23 16:38:30]]></date_to>
	<description><![CDATA[Cheque regalo de Nesto (módulo nestocheques). Campaña CHEQUE50_OCT_2026. No editar a mano.]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[NVCHEQUE-CHEQUE50_OCT_2026-99999]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[1]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[50.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[0]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:38:30]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:38:35]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Cheque regalo 50 € (PRUEBA)]]></language></name>
</cart_rule>
</prestashop>
""";

        private const string CART_RULE_44439 = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<cart_rule>
	<id><![CDATA[44439]]></id>
	<id_customer><![CDATA[20744]]></id_customer>
	<date_from><![CDATA[2026-12-16 15:38:34]]></date_from>
	<date_to><![CDATA[2027-01-15 16:38:34]]></date_to>
	<description><![CDATA[Regalo de Ganavisiones (módulo nestoganavisiones). No editar a mano.]]></description>
	<quantity><![CDATA[0]]></quantity>
	<quantity_per_user><![CDATA[1]]></quantity_per_user>
	<priority><![CDATA[1]]></priority>
	<partial_use><![CDATA[0]]></partial_use>
	<code><![CDATA[GANA-42932-1SSFOYDGCP]]></code>
	<minimum_amount><![CDATA[0.000000]]></minimum_amount>
	<minimum_amount_tax><![CDATA[0]]></minimum_amount_tax>
	<minimum_amount_currency><![CDATA[1]]></minimum_amount_currency>
	<minimum_amount_shipping><![CDATA[0]]></minimum_amount_shipping>
	<country_restriction><![CDATA[0]]></country_restriction>
	<carrier_restriction><![CDATA[0]]></carrier_restriction>
	<group_restriction><![CDATA[0]]></group_restriction>
	<cart_rule_restriction><![CDATA[0]]></cart_rule_restriction>
	<product_restriction><![CDATA[0]]></product_restriction>
	<shop_restriction><![CDATA[0]]></shop_restriction>
	<free_shipping><![CDATA[0]]></free_shipping>
	<reduction_percent><![CDATA[0.00]]></reduction_percent>
	<reduction_amount><![CDATA[0.000000]]></reduction_amount>
	<reduction_tax><![CDATA[0]]></reduction_tax>
	<reduction_currency><![CDATA[1]]></reduction_currency>
	<reduction_product><![CDATA[0]]></reduction_product>
	<reduction_exclude_special><![CDATA[0]]></reduction_exclude_special>
	<gift_product><![CDATA[64222]]></gift_product>
	<gift_product_attribute><![CDATA[0]]></gift_product_attribute>
	<highlight><![CDATA[0]]></highlight>
	<active><![CDATA[1]]></active>
	<date_add><![CDATA[2026-12-16 16:38:34]]></date_add>
	<date_upd><![CDATA[2026-12-16 16:38:35]]></date_upd>
	<name><language id="3" xlink:href="https://test.productosdeesteticaypeluqueriaprofesional.com/api/languages/3"><![CDATA[Regalo Ganavisiones: CARTUCHO NATURDEPIL MENTA 110gr]]></language></name>
</cart_rule>
</prestashop>
""";

        // Inventados (el artefacto no los trae): solo lo que lee el importador (name de la provincia, iso_code del país)
        private const string STATE_421_INVENTADO = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<state>
	<id><![CDATA[421]]></id>
	<iso_code><![CDATA[ES-M]]></iso_code>
	<name><![CDATA[Madrid]]></name>
</state>
</prestashop>
""";

        private const string COUNTRY_6_INVENTADO = """
<?xml version="1.0" encoding="UTF-8"?>
<prestashop xmlns:xlink="http://www.w3.org/1999/xlink">
<country>
	<id><![CDATA[6]]></id>
	<iso_code><![CDATA[ES]]></iso_code>
</country>
</prestashop>
""";

        #endregion
    }
}

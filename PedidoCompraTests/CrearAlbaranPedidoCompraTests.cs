using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    /// <summary>
    /// Carlos 11/12/26 (pedido 221022 de Santiago): «Crear albarán» de un pedido de compra ya guardado
    /// (POST api/PedidosCompra/{empresa}/{pedido}/Albaran): ensayo, resumen, confirmación, real y recarga.
    /// </summary>
    [TestClass]
    public class CrearAlbaranPedidoCompraTests
    {
        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
        }

        private DetallePedidoCompraViewModel CrearVm() =>
            new DetallePedidoCompraViewModel(_servicio, _dialogos, A.Fake<IServicioNavegacion>(), null,
                A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());

        private static PedidoCompraDTO Pedido(int id = 221022) => new PedidoCompraDTO
        {
            Empresa = "1",
            Id = id,
            Proveedor = "123",
            Lineas = new List<LineaPedidoCompraDTO>
            {
                new LineaPedidoCompraDTO { Id = 1, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "AAA", Cantidad = 5, PrecioUnitario = 10M },
                new LineaPedidoCompraDTO { Id = 2, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "BBB", Cantidad = -20, PrecioUnitario = 3M }
            }
        };

        private DetallePedidoCompraViewModel VmConPedido(int id = 221022)
        {
            var vm = CrearVm();
            vm.Pedido = new PedidoCompraWrapper(Pedido(id), _servicio);
            return vm;
        }

        private static ResultadoAlbaranCompra Ensayo(bool puedeCrearse = true) => new ResultadoAlbaranCompra
        {
            Ensayo = true,
            Empresa = "1",
            Pedido = 221022,
            Lineas = new List<LineaAlbaranCompra>
            {
                new LineaAlbaranCompra { Id = 1, Producto = "AAA", Texto = "Champú", Almacen = "ALG", Cantidad = 5, BaseImponible = 50M, Total = 60.5M }
            },
            LineasNoEntran = new List<LineaAlbaranCompraNoEntra>
            {
                new LineaAlbaranCompraNoEntra { Id = 3, Producto = "CCC", Motivo = "Su fecha de recepción es el 20/12/2026." }
            },
            AvisosStock = new List<AvisoStockDevolucion>
            {
                new AvisoStockDevolucion { Linea = 2, Producto = "BBB", Almacen = "ALG", Cantidad = -20, Stock = 16, StockDespues = -4, Falta = puedeCrearse ? 0 : 4 }
            },
            BaseImponible = 50M,
            Total = 60.5M,
            PuedeCrearse = puedeCrearse
        };

        // ---------- Habilitado ----------

        [TestMethod]
        public void CrearAlbaran_PedidoSinGuardar_NoSePuede()
        {
            var vm = VmConPedido(id: 0);

            Assert.IsFalse(vm.CrearAlbaranCommand.CanExecute(null));
        }

        [TestMethod]
        public void CrearAlbaran_PedidoGuardadoSinCambios_SePuede()
        {
            var vm = VmConPedido();

            Assert.IsFalse(vm.HayCambiosPendientes);
            Assert.IsTrue(vm.CrearAlbaranCommand.CanExecute(null));
        }

        [TestMethod]
        public void CrearAlbaran_CambiandoUnaCantidadEnLaRejilla_SeDeshabilitaYAvisaSiCambiaEnEseMomento()
        {
            var vm = VmConPedido();
            bool avisado = false;
            vm.CrearAlbaranCommand.CanExecuteChanged += (s, e) => avisado = true;

            vm.Pedido.Lineas[0].Cantidad = 7;

            Assert.IsTrue(vm.HayCambiosPendientes);
            Assert.IsFalse(vm.CrearAlbaranCommand.CanExecute(null));
            Assert.IsTrue(avisado, "El botón se entera del cambio");
        }

        [TestMethod]
        public async Task CrearAlbaran_ConCambiosPendientes_AvisaYNoLlamaALaApi()
        {
            var vm = VmConPedido();
            vm.Pedido.Lineas[0].Cantidad = 7;

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowError(TextosAlbaranCompra.CAMBIOS_PENDIENTES)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CrearAlbaran(A<string>._, A<int>._, A<PeticionAlbaranCompra>._)).MustNotHaveHappened();
        }

        // ---------- Flujo ----------

        [TestMethod]
        public async Task CrearAlbaran_EnsayoQueSePuedeYConfirma_CreaConElMismoCuerpoAvisaYRecarga()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>.That.Matches(p => p.Ensayo)))
                .Returns(Ensayo());
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>.That.Matches(p => !p.Ensayo)))
                .Returns(new ResultadoAlbaranCompra { Albaran = 98765, Mensaje = "Creado el albarán 98765 del pedido de compra 221022 con 1 línea(s)." });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosAlbaranCompra.TITULO, A<string>._)).Returns(true);
            A.CallTo(() => _servicio.CargarPedido("1", 221022)).Returns(Pedido());

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosAlbaranCompra.TITULO,
                A<string>.That.Matches(t => t.Contains("AAA") && t.Contains("CCC") && t.Contains("BBB") && t.Contains("221022"))))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>.That.Matches(p => !p.Ensayo && p.Lineas.Count == 0)))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification(TextosAlbaranCompra.TITULO, A<string>.That.Contains("98765"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CargarPedido("1", 221022)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task CrearAlbaran_NoConfirma_NoCreaNada()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>._)).Returns(Ensayo());
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _servicio.CrearAlbaran(A<string>._, A<int>._, A<PeticionAlbaranCompra>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
            A.CallTo(() => _servicio.CargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearAlbaran_EnsayoQueNoPuedeCrearse_EnsenaElResumenConLoQueFaltaYNoPregunta()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>._)).Returns(Ensayo(puedeCrearse: false));

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Matches(t => t.Contains("BBB") && t.Contains("FALTAN 4") && t.Contains("hay 16"))))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.CrearAlbaran(A<string>._, A<int>._, A<PeticionAlbaranCompra>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearAlbaran_ElRealDa409DeStock_EnsenaElMensajeYElDetalleYNoRecarga()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>.That.Matches(p => p.Ensayo))).Returns(Ensayo());
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>.That.Matches(p => !p.Ensayo)))
                .Throws(new AlbaranCompraApiException("No se puede crear el albarán del pedido 221022: no hay stock.", HttpStatusCode.Conflict,
                    AlbaranCompraApiException.CODIGO_STOCK,
                    new List<AvisoStockDevolucion> { new AvisoStockDevolucion { Producto = "BBB", Almacen = "ALG", Cantidad = -20, Stock = 16, Falta = 4 } }));

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Matches(t =>
                t.StartsWith("No se puede crear el albarán del pedido 221022") && t.Contains("BBB en ALG: hay 16, se devuelven 20 → FALTAN 4"))))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task CrearAlbaran_EnsayoSinLineasPendientes_EnsenaElMensajeDeLaApi()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearAlbaran("1", 221022, A<PeticionAlbaranCompra>._))
                .Throws(new AlbaranCompraApiException("El pedido de compra 221022 no tiene líneas pendientes de albaranar.", HttpStatusCode.Conflict,
                    AlbaranCompraApiException.CODIGO_SIN_LINEAS));

            await vm.CrearAlbaranAsync();

            A.CallTo(() => _dialogos.ShowError("El pedido de compra 221022 no tiene líneas pendientes de albaranar.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        // ---------- Lectura de la respuesta (PURA) ----------

        [TestMethod]
        public void DesdeRespuesta_409DeStock_LeeMensajeCodigoYLineas()
        {
            const string json = "{\"error\":{\"code\":\"STOCK_INSUFICIENTE_DEVOLUCION\",\"message\":\"No se puede crear el albarán del pedido 221022: no hay stock.\"," +
                "\"details\":{\"empresa\":\"1\",\"pedido\":221022,\"lineas\":[{\"Linea\":2,\"Producto\":\"BBB\",\"Texto\":\"Tinte\",\"Almacen\":\"ALG\",\"Pedido\":221022," +
                "\"Cantidad\":-20,\"Stock\":16,\"NetoAlbaran\":-20,\"StockDespues\":-4,\"Falta\":4,\"AdmiteNegativo\":false,\"Ficticio\":false,\"Mensaje\":\"Del BBB hay 16\"}]}}}";

            AlbaranCompraApiException ex = AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.Conflict, json);

            Assert.AreEqual("No se puede crear el albarán del pedido 221022: no hay stock.", ex.Message);
            Assert.AreEqual(AlbaranCompraApiException.CODIGO_STOCK, ex.Codigo);
            Assert.AreEqual(1, ex.AvisosStock.Count);
            Assert.AreEqual(4, ex.AvisosStock[0].Falta);
            StringAssert.Contains(TextosAlbaranCompra.Error(ex), "BBB Tinte en ALG: hay 16, se devuelven 20 → FALTAN 4");
        }

        [TestMethod]
        public void DesdeRespuesta_400DeLineasRechazadas_LeeLasLineasConSuMotivo()
        {
            const string json = "{\"error\":{\"code\":\"LINEAS_NO_ALBARANABLES\",\"message\":\"Hay líneas que no se pueden albaranar.\"," +
                "\"details\":{\"lineas\":[{\"Id\":7,\"Producto\":\"CCC\",\"Motivo\":\"No tiene el visto bueno.\"}]}}}";

            AlbaranCompraApiException ex = AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.BadRequest, json);

            Assert.AreEqual(1, ex.LineasRechazadas.Count);
            StringAssert.Contains(TextosAlbaranCompra.Error(ex), "CCC (línea 7): No tiene el visto bueno.");
        }

        [TestMethod]
        public void DesdeRespuesta_ApiAnteriorSinElEndpoint_LoDiceClaro()
        {
            AlbaranCompraApiException ex = AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.NotFound,
                "{\"Message\":\"No HTTP resource was found that matches the request URI.\"}");

            Assert.AreEqual(AlbaranCompraApiException.MENSAJE_SIN_API, ex.Message);
        }

        [TestMethod]
        public void DesdeRespuesta_404DelPedido_ElMensajeDeLaApi()
        {
            AlbaranCompraApiException ex = AlbaranCompraApiException.DesdeRespuesta(HttpStatusCode.NotFound,
                "{\"error\":{\"code\":\"PEDIDO_COMPRA_NO_EXISTE\",\"message\":\"No existe el pedido de compra 5 en la empresa 1.\"}}");

            Assert.AreEqual("No existe el pedido de compra 5 en la empresa 1.", ex.Message);
            Assert.AreEqual(AlbaranCompraApiException.CODIGO_PEDIDO_NO_EXISTE, ex.Codigo);
        }

        [TestMethod]
        public void Resumen_LineasQueEntranLasQueNoYElTotal()
        {
            string texto = TextosAlbaranCompra.Resumen(Ensayo());

            StringAssert.Contains(texto, "Líneas que entran en el albarán (1):");
            StringAssert.Contains(texto, "5 × AAA Champú (ALG)");
            StringAssert.Contains(texto, "CCC (línea 3): Su fecha de recepción es el 20/12/2026.");
            StringAssert.Contains(texto, "BBB en ALG: hay 16, se devuelven 20 → llega");
            StringAssert.Contains(texto, "Total:");
        }

        [TestMethod]
        public void UrlAlbaran_EmpresaYPedido()
        {
            Assert.AreEqual("PedidosCompra/1/221022/Albaran", PedidoCompraService.UrlAlbaran("1  ", 221022));
        }
    }
}

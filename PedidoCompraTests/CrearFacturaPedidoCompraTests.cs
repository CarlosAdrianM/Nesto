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
    /// Nesto#665: «Crear factura» de un pedido de compra con albarán (POST api/PedidosCompra/{empresa}/{pedido}/Factura): número y fecha,
    /// ensayo con su resumen, fecha propuesta si las compras están cerradas, confirmación, real con la factura y el asiento, y recarga.
    /// </summary>
    [TestClass]
    public class CrearFacturaPedidoCompraTests
    {
        private static readonly DateTime HOY = DateTime.Today;
        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _dialogos.GetText(TextosFacturaCompra.TITULO, A<string>._, A<string>._)).Returns("F-2026/77");
            A.CallTo(() => _dialogos.GetDate(TextosFacturaCompra.TITULO, A<string>._, A<DateTime?>._)).Returns(HOY);
        }

        private static PedidoCompraDTO Pedido(int id = 221022) => new PedidoCompraDTO
        {
            Empresa = "1",
            Id = id,
            Proveedor = "123",
            Lineas = new List<LineaPedidoCompraDTO>
            {
                new LineaPedidoCompraDTO { Id = 1, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "AAA", Cantidad = 5, PrecioUnitario = 10M }
            }
        };

        private DetallePedidoCompraViewModel VmConPedido(int id = 221022)
        {
            var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, A.Fake<IServicioNavegacion>(), null,
                A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
            vm.Pedido = new PedidoCompraWrapper(Pedido(id), _servicio);
            return vm;
        }

        private static ResultadoFacturaCompra Ensayo(bool puedeCrearse = true, DateTime? fechaPropuesta = null, DateTime? fecha = null) => new ResultadoFacturaCompra
        {
            Ensayo = true,
            Empresa = "1",
            Pedido = 221022,
            Proveedor = "123",
            NumeroFactura = "F-2026/77",
            Fecha = fecha ?? HOY,
            PuedeCrearse = puedeCrearse,
            Previsualizacion = new PrevisualizacionFacturaCompra
            {
                ImportesPorTipoIva = new List<ImportePorTipoIvaCompra>
                {
                    new ImportePorTipoIvaCompra { PorcentajeIva = 0.21M, BaseImponible = 50M, ImporteIva = 10.5M, Total = 60.5M }
                },
                BaseImponible = 50M,
                Total = 60.5M,
                Vencimientos = new List<VencimientoFacturaCompra> { new VencimientoFacturaCompra { Fecha = new DateTime(2027, 1, 16), Importe = 60.5M, FormaPago = "TRN" } },
                FechaPropuesta = fechaPropuesta,
                Avisos = fechaPropuesta.HasValue
                    ? new List<AvisoFacturaCompra> { new AvisoFacturaCompra { Codigo = FacturaCompraApiException.CODIGO_FECHA, Mensaje = "Las compras de esa fecha están cerradas.", Bloquea = true } }
                    : new List<AvisoFacturaCompra>(),
                PuedeContabilizarse = puedeCrearse
            }
        };

        [TestMethod]
        public void Resumen_ConIrpf_DiceElIrpfYLoQueSePaga()
        {
            var r = new ResultadoFacturaCompra
            {
                NumeroFactura = "F-1", Proveedor = "1", Fecha = new DateTime(2026, 12, 17),
                Previsualizacion = new PrevisualizacionFacturaCompra { BaseImponible = 2625M, TotalAntesIrpf = 2625M, ImporteIrpf = 393.75M, Total = 2231.25M }
            };

            string resumen = TextosFacturaCompra.Resumen(r);

            StringAssert.Contains(resumen, "IRPF -393,75");
            StringAssert.Contains(resumen, "a pagar 2.231,25");
        }

        [TestMethod]
        public void CrearFactura_PedidoSinGuardar_NoSePuede()
        {
            Assert.IsFalse(VmConPedido(id: 0).CrearFacturaCommand.CanExecute(null));
        }

        [TestMethod]
        public void CrearFactura_SinPermiso_ElBotonNoSeVe()
        {
            A.CallTo(() => _servicio.PuedeCrearFactura()).Returns(Task.FromResult<bool?>(false));

            var vm = VmConPedido();

            Assert.IsFalse(vm.PuedeCrearFactura);
            Assert.IsFalse(vm.CrearFacturaCommand.CanExecute(null));
        }

        [TestMethod]
        public void CrearFactura_PermisoQueNoSeSabe_ElBotonSeVe()
        {
            A.CallTo(() => _servicio.PuedeCrearFactura()).Returns(Task.FromResult<bool?>(null));

            var vm = VmConPedido();

            Assert.IsTrue(vm.PuedeCrearFactura);
            Assert.IsTrue(vm.CrearFacturaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task CrearFactura_ConCambiosPendientes_AvisaYNoLlamaALaApi()
        {
            var vm = VmConPedido();
            vm.Pedido.Lineas[0].Cantidad = 7;

            await vm.CrearFacturaAsync();

            A.CallTo(() => _dialogos.ShowError(TextosFacturaCompra.CAMBIOS_PENDIENTES)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CrearFactura(A<string>._, A<int>._, A<PeticionFacturaCompra>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearFactura_SinNumero_NoHaceNada()
        {
            A.CallTo(() => _dialogos.GetText(TextosFacturaCompra.TITULO, A<string>._, A<string>._)).Returns(null);
            var vm = VmConPedido();

            await vm.CrearFacturaAsync();

            A.CallTo(() => _servicio.CrearFactura(A<string>._, A<int>._, A<PeticionFacturaCompra>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearFactura_EnsayoYConfirma_ContabilizaConElMismoCuerpoDiceFacturaYAsientoYRecarga()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => p.Ensayo))).Returns(Ensayo());
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => !p.Ensayo)))
                .Returns(new ResultadoFacturaCompra { Factura = 5501, Asiento = 88001, Mensaje = "Creada la factura 5501 (asiento 88001) del pedido de compra 221022." });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.CargarPedido("1", 221022)).Returns(Pedido());

            await vm.CrearFacturaAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosFacturaCompra.TITULO,
                A<string>.That.Matches(t => t.Contains("21 %") && t.Contains("10,50") && t.Contains("60,50") && t.Contains("16/01/27") && t.Contains("221022")), true))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p =>
                !p.Ensayo && p.NumeroFactura == "F-2026/77" && p.Fecha == HOY))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification(TextosFacturaCompra.TITULO, A<string>.That.Matches(t => t.Contains("5501") && t.Contains("88001"))))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CargarPedido("1", 221022)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task CrearFactura_NoConfirma_NoContabiliza()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>._)).Returns(Ensayo());
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);

            await vm.CrearFacturaAsync();

            A.CallTo(() => _servicio.CrearFactura(A<string>._, A<int>._, A<PeticionFacturaCompra>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearFactura_ComprasCerradas_OfreceLaFechaPropuestaYEnsayaConElla()
        {
            DateTime propuesta = HOY.AddDays(3);
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => p.Ensayo && p.Fecha == HOY)))
                .Returns(Ensayo(puedeCrearse: false, fechaPropuesta: propuesta));
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => p.Ensayo && p.Fecha == propuesta)))
                .Returns(Ensayo(fecha: propuesta));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, A<string>._)).Returns(true);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => !p.Ensayo)))
                .Returns(new ResultadoFacturaCompra { Factura = 5502, Asiento = 88002 });

            await vm.CrearFacturaAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosFacturaCompra.TITULO, A<string>.That.Contains("cerradas"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>.That.Matches(p => !p.Ensayo && p.Fecha == propuesta)))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CrearFactura_ComprasCerradasYNoAceptaLaFecha_NoSigue()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>._)).Returns(Ensayo(puedeCrearse: false, fechaPropuesta: HOY.AddDays(3)));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            await vm.CrearFacturaAsync();

            A.CallTo(() => _servicio.CrearFactura(A<string>._, A<int>._, A<PeticionFacturaCompra>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CrearFactura_EnsayoQueNoPuede_EnsenaElResumenConElAvisoYNoPregunta()
        {
            var vm = VmConPedido();
            ResultadoFacturaCompra ensayo = Ensayo(puedeCrearse: false);
            ensayo.Previsualizacion.Avisos.Add(new AvisoFacturaCompra { Codigo = "CUENTA_ANULADA", Mensaje = "La cuenta 62900000 está anulada.", Bloquea = true });
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>._)).Returns(ensayo);

            await vm.CrearFacturaAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Matches(t => t.Contains("NO SE PUEDE: La cuenta 62900000 está anulada.")))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CrearFactura_LaApiDa409_EnsenaSuMensajeYNoRecarga()
        {
            var vm = VmConPedido();
            A.CallTo(() => _servicio.CrearFactura("1", 221022, A<PeticionFacturaCompra>._))
                .Throws(new FacturaCompraApiException("La factura F-2026/77 del proveedor 123 ya está registrada.", HttpStatusCode.Conflict, "FACTURA_YA_REGISTRADA"));

            await vm.CrearFacturaAsync();

            A.CallTo(() => _dialogos.ShowError("La factura F-2026/77 del proveedor 123 ya está registrada.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaOcupado);
        }

        // ---------- Respuesta de la API ----------

        [TestMethod]
        public void DesdeRespuesta_FechaCerrada_LeeElCodigoYLaFechaPropuesta()
        {
            string json = "{\"error\":{\"code\":\"FECHA_COMPRAS_CERRADA\",\"message\":\"Las compras están cerradas.\",\"details\":{\"fecha\":\"2026-11-30T00:00:00\",\"fechaPropuesta\":\"2026-12-01T00:00:00\"}}}";

            FacturaCompraApiException ex = FacturaCompraApiException.DesdeRespuesta(HttpStatusCode.Conflict, json);

            Assert.AreEqual("Las compras están cerradas.", ex.Message);
            Assert.AreEqual(FacturaCompraApiException.CODIGO_FECHA, ex.Codigo);
            Assert.AreEqual(new DateTime(2026, 12, 1), ex.FechaPropuesta);
        }

        [TestMethod]
        public void DesdeRespuesta_ApiAnteriorSinElEndpoint_DiceQueElServidorNoSabe()
        {
            FacturaCompraApiException ex = FacturaCompraApiException.DesdeRespuesta(HttpStatusCode.NotFound,
                "{\"Message\":\"No HTTP resource was found that matches the request URI\"}");

            Assert.AreEqual(FacturaCompraApiException.MENSAJE_SIN_API, ex.Message);
        }

        [TestMethod]
        public void UrlFactura_EmpresaConEspacios_SeRecorta()
        {
            Assert.AreEqual("PedidosCompra/1/221022/Factura", PedidoCompraService.UrlFactura("1  ", 221022));
        }
    }
}

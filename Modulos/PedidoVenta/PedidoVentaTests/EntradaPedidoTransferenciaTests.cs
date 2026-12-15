using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1686 (María José, pedido 933217, transferencia con «Entrada y 30 días», 450 €): «Copiar datos transferencia» también
    /// con TRN y plazos con entrada (más de un plazo y el primero a 0 días y 0 meses), y el importe propuesto del enlace de pago es solo
    /// la entrada que dice la API, con cualquier forma de pago, con «Entrada de 450,00 €» al lado. Con la API anterior o si falla, el
    /// total; lo escrito a mano no se pisa; con la forma o los plazos cambiados sin guardar, no se copian datos que no casan.
    /// </summary>
    [TestClass]
    public class EntradaPedidoTransferenciaTests
    {
        private static PlazosPago EntradaY30Dias(string codigo = "E30") => new PlazosPago
        {
            plazoPago = codigo, descripcion = "Entrada y 30 días", numeroPlazos = 2, diasPrimerPlazo = 0, mesesPrimerPlazo = 0, diasEntrePlazos = 30
        };

        private static PedidoVentaDTO Pedido(string formaPago = "TRN", string plazosPago = "E30", int numero = 933217)
        {
            var pedido = new PedidoVentaDTO
            {
                empresa = "1",
                numero = numero,
                cliente = "29606",
                contacto = "0",
                fecha = new DateTime(2026, 12, 15),
                formaPago = formaPago,
                plazosPago = plazosPago,
                Lineas = new List<LineaPedidoVentaDTO>()
            };
            pedido.Lineas.Add(new LineaPedidoVentaDTO { Cantidad = 1, PrecioUnitario = 450M, PorcentajeIva = 0M, estado = -1 });
            return pedido;
        }

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos, PedidoVentaDTO pedido)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(pedido);
            vm.MarcarComoGuardado();
            return vm;
        }

        private static IPedidoVentaService ServicioConEntrada(decimal? importe = 225M, bool? tieneEntrada = true, decimal? total = 450M)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.LeerDatosTransferencia("1", 933217)).Returns(new DatosTransferenciaPedidoModel
            {
                Pedido = 933217,
                Importe = importe ?? 450M,
                TieneEntrada = tieneEntrada,
                ImporteTotal = total,
                Texto = "IBAN: ES91 2100 0418 4502 0005 1332\r\nImporte: 225,00 € (entrada)"
            });
            return servicio;
        }

        #region La regla

        [TestMethod]
        public void TienePlazosConEntrada_MasDeUnPlazoYElPrimeroADiaCero()
        {
            Assert.IsTrue(DatosTransferenciaPedido.TienePlazosConEntrada(EntradaY30Dias(), "E30"));
            Assert.IsTrue(DatosTransferenciaPedido.TienePlazosConEntrada(EntradaY30Dias("e30 "), " E30 "), "Relleno y mayúsculas dan igual");
            Assert.IsTrue(DatosTransferenciaPedido.TienePlazosConEntrada(EntradaY30Dias("XYZ"), "XYZ"), "Por los datos, no por la «E» del código");
        }

        [TestMethod]
        public void TienePlazosConEntrada_UnPlazoOPrimeroAPlazoODatosDeOtrosPlazos_No()
        {
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(new PlazosPago { plazoPago = "1/30", numeroPlazos = 1, diasPrimerPlazo = 30 }, "1/30"));
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(new PlazosPago { plazoPago = "CONTADO", numeroPlazos = 1 }, "CONTADO"));
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(new PlazosPago { plazoPago = "2/30", numeroPlazos = 2, diasPrimerPlazo = 30 }, "2/30"));
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(new PlazosPago { plazoPago = "2M", numeroPlazos = 2, mesesPrimerPlazo = 1 }, "2M"));
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(EntradaY30Dias(), "1/30"), "Los datos son de otros plazos");
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(null, "E30"));
            Assert.IsFalse(DatosTransferenciaPedido.TienePlazosConEntrada(EntradaY30Dias(), null));
        }

        [TestMethod]
        public void EsPrepagoPorTransferencia_TrnConEntrada_Si_OtraFormaDePago_No()
        {
            Assert.IsTrue(DatosTransferenciaPedido.EsPrepagoPorTransferencia("TRN", "E30", EntradaY30Dias()));
            Assert.IsFalse(DatosTransferenciaPedido.EsPrepagoPorTransferencia("RCB", "E30", EntradaY30Dias()));
            Assert.IsFalse(DatosTransferenciaPedido.EsPrepagoPorTransferencia("TRN", "E30", null), "Sin los datos de los plazos, como antes");
            Assert.IsTrue(DatosTransferenciaPedido.EsPrepagoPorTransferencia("TRN", "PRE", null));
        }

        [TestMethod]
        public void TextoEntrada_ConElTotalEnEuros()
        {
            Assert.AreEqual("Entrada de 450,00 €", DatosTransferenciaPedido.TextoEntrada(450M));
            Assert.AreEqual("Entrada de 1.234,50 €", DatosTransferenciaPedido.TextoEntrada(1234.5M));
        }

        #endregion

        #region Copiar datos transferencia

        [TestMethod]
        public void Detalle_TrnConEntrada_SeOfreceCopiar()
        {
            var vm = Vm(ServicioConEntrada(), A.Fake<IServicioDialogos>(), Pedido());
            Assert.IsFalse(vm.EsPrepagoPorTransferencia, "Hasta tener los datos de los plazos, como antes");

            vm.PlazoPagoCompleto = EntradaY30Dias();

            Assert.IsTrue(vm.EsPrepagoPorTransferencia);
            Assert.IsTrue(vm.CopiarDatosTransferenciaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Copiar_ConLaFormaOLosPlazosCambiadosSinGuardar_PideGuardarYNoLlamaALaApi()
        {
            IPedidoVentaService servicio = ServicioConEntrada();
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            var vm = Vm(servicio, dialogos, Pedido(formaPago: "RCB"));
            vm.PlazoPagoCompleto = EntradaY30Dias();
            Fake.ClearRecordedCalls(servicio);
            vm.pedido.formaPago = "TRN"; // sin guardar

            Assert.IsNull(await vm.CopiarDatosTransferenciaAsync());

            A.CallTo(() => dialogos.ShowError(DatosTransferenciaPedido.GUARDE_ANTES_PLAZOS)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LeerDatosTransferencia(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Copiar_PedidoSinGuardar_DeshabilitadoYElToolTipPideGuardar()
        {
            var vm = Vm(ServicioConEntrada(), A.Fake<IServicioDialogos>(), Pedido(plazosPago: "PRE", numero: 0));

            Assert.IsFalse(vm.CopiarDatosTransferenciaCommand.CanExecute(null));
            Assert.AreEqual(DatosTransferenciaPedido.GUARDE_ANTES_NUEVO, vm.ToolTipCopiarDatosTransferencia);
        }

        #endregion

        #region El importe del enlace de pago

        [TestMethod]
        public async Task Enlace_ConEntrada_ProponeLaEntradaYLoDiceAlLado_ConCualquierFormaDePago()
        {
            var vm = Vm(ServicioConEntrada(), A.Fake<IServicioDialogos>(), Pedido(formaPago: "RCB"));
            vm.PlazoPagoCompleto = EntradaY30Dias();

            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(225M, vm.CobroTarjetaImporte);
            Assert.AreEqual("Entrada de 450,00 €", vm.TextoEntradaCobro);
            Assert.IsTrue(vm.HayEntradaCobro);
        }

        [TestMethod]
        public async Task Enlace_LaEntradaNoCambiaElTotalDeLosEfectos()
        {
            var vm = Vm(ServicioConEntrada(), A.Fake<IServicioDialogos>(), Pedido());
            await vm.ProponerImporteCobroAsync(forzar: true); // el total, por el camino de siempre
            decimal totalEfectos = vm.pedido.Model.Efectos.ImporteTotal;

            vm.PlazoPagoCompleto = EntradaY30Dias();
            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(225M, vm.CobroTarjetaImporte);
            Assert.AreEqual(totalEfectos, vm.pedido.Model.Efectos.ImporteTotal);
        }

        [TestMethod]
        public async Task Enlace_ApiAnteriorSinTieneEntrada_ElTotal()
        {
            var vm = Vm(ServicioConEntrada(importe: 450M, tieneEntrada: null, total: null), A.Fake<IServicioDialogos>(), Pedido());
            vm.PlazoPagoCompleto = EntradaY30Dias();

            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(vm.pedido.Total, vm.CobroTarjetaImporte);
            Assert.IsNull(vm.TextoEntradaCobro);
        }

        [TestMethod]
        public async Task Enlace_SiLaApiFalla_ElTotal()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.LeerDatosTransferencia(A<string>._, A<int>._)).ThrowsAsync(new Exception("500"));
            var vm = Vm(servicio, A.Fake<IServicioDialogos>(), Pedido());
            vm.PlazoPagoCompleto = EntradaY30Dias();

            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(vm.pedido.Total, vm.CobroTarjetaImporte);
            Assert.IsFalse(vm.HayEntradaCobro);
        }

        [TestMethod]
        public async Task Enlace_PlazosSinEntrada_ElTotalSinPreguntarALaApi()
        {
            IPedidoVentaService servicio = ServicioConEntrada();
            var vm = Vm(servicio, A.Fake<IServicioDialogos>(), Pedido(plazosPago: "1/30"));
            vm.PlazoPagoCompleto = new PlazosPago { plazoPago = "1/30", numeroPlazos = 1, diasPrimerPlazo = 30 };

            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(vm.pedido.Total, vm.CobroTarjetaImporte);
            A.CallTo(() => servicio.LeerDatosTransferencia(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Enlace_PlazosCambiadosSinGuardar_ElTotal()
        {
            IPedidoVentaService servicio = ServicioConEntrada();
            var vm = Vm(servicio, A.Fake<IServicioDialogos>(), Pedido(plazosPago: "1/30"));
            vm.pedido.plazosPago = "E30"; // sin guardar: la API leería los de antes
            vm.PlazoPagoCompleto = EntradaY30Dias();

            await vm.ProponerImporteCobroAsync(forzar: true);

            Assert.AreEqual(vm.pedido.Total, vm.CobroTarjetaImporte);
            A.CallTo(() => servicio.LeerDatosTransferencia(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Enlace_ElImporteEscritoAMano_NoSePisaAlRecalcular_PeroSiAlCargarOtroPedido()
        {
            var vm = Vm(ServicioConEntrada(), A.Fake<IServicioDialogos>(), Pedido());
            vm.PlazoPagoCompleto = EntradaY30Dias();
            await vm.ProponerImporteCobroAsync(forzar: true);
            Assert.AreEqual(225M, vm.CobroTarjetaImporte);

            vm.CobroTarjetaImporte = 100M; // a mano
            await vm.ProponerImporteCobroAsync();
            Assert.AreEqual(100M, vm.CobroTarjetaImporte);
            Assert.IsTrue(vm.ImporteCobroCambiadoAMano);

            await vm.ProponerImporteCobroAsync(forzar: true);
            Assert.AreEqual(225M, vm.CobroTarjetaImporte);
        }

        [TestMethod]
        public async Task Enlace_ElUsuarioLoCambiaMientrasContestaLaApi_NoSePisa()
        {
            var respuesta = new TaskCompletionSource<DatosTransferenciaPedidoModel>();
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.LeerDatosTransferencia("1", 933217)).Returns(respuesta.Task);
            var vm = Vm(servicio, A.Fake<IServicioDialogos>(), Pedido());
            vm.PlazoPagoCompleto = EntradaY30Dias();

            Task propuesta = vm.ProponerImporteCobroAsync(forzar: true);
            vm.CobroTarjetaImporte = 300M;
            respuesta.SetResult(new DatosTransferenciaPedidoModel { Importe = 225M, TieneEntrada = true, ImporteTotal = 450M, Texto = "x" });
            await propuesta;

            Assert.AreEqual(300M, vm.CobroTarjetaImporte);
            Assert.IsNull(vm.TextoEntradaCobro);
        }

        #endregion
    }
}

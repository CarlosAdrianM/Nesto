using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProductoPedido = Nesto.Modulos.PedidoVenta.PedidoVentaModel.Producto;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1660 (Paloma, tienda; Carlos 11/12/26): una línea nueva en negativo copia el precio y el descuento de la última venta
    /// de ese producto a ese cliente (GET api/PlantillaVentas/UltimasVentasProductoCliente), en cualquier orden; se enseñan las 5
    /// últimas y con «Usar» se copian las de otra; lo cambiado a mano no se pisa; sin compras, como hoy. Con cantidad positiva, nada cambia.
    /// </summary>
    [TestClass]
    public class UltimasVentasAbonoDetalleTests
    {
        private static readonly UltimaVentaProductoCliente Ultima = new UltimaVentaProductoCliente
        { fecha = new DateTime(2026, 11, 20), cantidad = 2, precioBruto = 8.5M, descuentos = 0.15M, precioNeto = 7.225M };
        private static readonly UltimaVentaProductoCliente Anterior = new UltimaVentaProductoCliente
        { fecha = new DateTime(2026, 6, 3), cantidad = 6, precioBruto = 9M, descuentos = 0.3M, precioNeto = 6.3M };
        private static readonly UltimaVentaProductoCliente AbonoAnterior = new UltimaVentaProductoCliente
        { fecha = new DateTime(2026, 12, 1), cantidad = -1, precioBruto = 1M, descuentos = 0M, precioNeto = 1M };

        private static (DetallePedidoViewModel vm, IPedidoVentaService servicio, IServicioDialogos dialogos) Vm(
            List<UltimaVentaProductoCliente> ventas, decimal descuentoPP = 0M)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarProducto("1", A<string>._, A<string>._, A<string>._, A<short>._))
                .Returns(Task.FromResult(new ProductoPedido
                { producto = "17404", nombre = "CERA TIBIA", precio = 10M, aplicarDescuento = true, descuento = 0.05M, iva = "G21" }));
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(ventas));
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioFechaEntregaAgencia = A.Fake<IServicioFechaEntregaAgencia>();
            IServicioSustitucionesProducto sustituciones = A.Fake<IServicioSustitucionesProducto>();
            A.CallTo(() => sustituciones.LeerVigente(A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult<SustitucionProductoDTO>(null));
            vm.ComprobadorSustitucion = new ComprobadorSustitucionProducto(sustituciones);
            vm.pedido = new PedidoVentaWrapper(new PedidoVentaDTO
            {
                empresa = "1",
                numero = 0,
                cliente = "34867",
                contacto = "0",
                DescuentoPP = descuentoPP,
                Lineas = new List<LineaPedidoVentaDTO>()
            });
            return (vm, servicio, dialogos);
        }

        private static List<UltimaVentaProductoCliente> Ventas() => new List<UltimaVentaProductoCliente> { AbonoAnterior, Anterior, Ultima };

        #region Reglas puras

        [TestMethod]
        public void VentasParaAbonar_SinAbonos_DeLaMasRecienteALaMasAntigua_YComoMucho5()
        {
            var muchas = Enumerable.Range(1, 8).Select(d => new UltimaVentaProductoCliente { fecha = new DateTime(2026, 1, d), cantidad = 1 }).ToList();
            muchas.Add(AbonoAnterior);

            List<UltimaVentaProductoCliente> resultado = ReglasUltimasVentasAbono.VentasParaAbonar(muchas);

            Assert.AreEqual(5, resultado.Count);
            Assert.AreEqual(new DateTime(2026, 1, 8), resultado[0].fecha);
            Assert.IsTrue(resultado.All(v => v.cantidad > 0));
            Assert.AreEqual(0, ReglasUltimasVentasAbono.VentasParaAbonar(null).Count);
        }

        [TestMethod]
        public void DescuentoLineaEquivalente_ConElProntoPagoDeHoyDaElMismoTotal()
        {
            Assert.AreEqual(0.15M, ReglasUltimasVentasAbono.DescuentoLineaEquivalente(0.15M, 0M));
            Assert.AreEqual(0.1M, ReglasUltimasVentasAbono.DescuentoLineaEquivalente(0.118M, 0.02M)); // 1 - 0,882 / 0,98
            Assert.AreEqual(0M, ReglasUltimasVentasAbono.DescuentoLineaEquivalente(0.01M, 0.02M), "Nunca negativo");
        }

        [TestMethod]
        public void LineaNuevaDeAbono_SoloProductoEnNegativoSinGuardarNiAlbaran()
        {
            Assert.IsTrue(ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(new LineaPedidoVentaWrapper { tipoLinea = 1 }, -1));
            Assert.IsFalse(ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(new LineaPedidoVentaWrapper { tipoLinea = 1 }, 1));
            Assert.IsFalse(ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(new LineaPedidoVentaWrapper { tipoLinea = 1, id = 5 }, -1), "Ya guardada");
            Assert.IsFalse(ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(new LineaPedidoVentaWrapper { tipoLinea = 2 }, -1), "Cuenta contable");
            Assert.IsFalse(ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(
                new LineaPedidoVentaWrapper(new LineaPedidoVentaDTO { tipoLinea = 1, estado = 2 }), -1), "Con albarán");
        }

        [TestMethod]
        public void CondicionesPropias_LaLineaNuevaEnNegativo_ParaQueProductoBehaviorNoPiseElPrecio()
        {
            Assert.IsTrue(new LineaPedidoVentaWrapper { tipoLinea = 1, Cantidad = -1 }.CondicionesPropias);
            Assert.IsFalse(new LineaPedidoVentaWrapper { tipoLinea = 1, Cantidad = 3 }.CondicionesPropias);
        }

        #endregion

        [TestMethod]
        public async Task ProductoYLuegoCantidadNegativa_CopiaPrecioYDescuentoDeLaUltimaVenta()
        {
            var (vm, servicio, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = 1 };

            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true); // la cantidad que se está escribiendo

            Assert.AreEqual(8.5M, linea.PrecioUnitario);
            Assert.IsFalse(linea.AplicarDescuento);
            Assert.AreEqual(0M, linea.DescuentoProducto);
            Assert.AreEqual(0.15M, linea.DescuentoLinea);
            Assert.AreSame(Ultima, linea.VentaAbonoAplicada);
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente("1", "34867", "17404")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CantidadNegativaYLuegoProducto_TambienCopiaLaUltimaVenta_YElTotalSaleComoEntonces()
        {
            var (vm, _, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Cantidad = -2 };
            linea.Producto = "17404";

            await vm.CargarDatosProductoEnLinea(linea, "17404", linea.Cantidad, true);

            Assert.AreEqual(8.5M, linea.PrecioUnitario);
            Assert.AreEqual(0.15M, linea.DescuentoLinea);
            Assert.AreEqual(-14.45M, linea.BaseImponible); // -2 x 7,225
        }

        [TestMethod]
        public async Task ConProntoPago_ElDescuentoDeLineaCompensaParaQueElTotalSeaElDeLaVenta()
        {
            var (vm, _, _) = Vm(new List<UltimaVentaProductoCliente>
            { new UltimaVentaProductoCliente { fecha = new DateTime(2026, 11, 1), cantidad = 1, precioBruto = 10M, descuentos = 0.118M, precioNeto = 8.82M } }, 0.02M);
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Cantidad = -1, Producto = "17404" };

            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            Assert.AreEqual(0.1M, linea.DescuentoLinea);
        }

        [TestMethod]
        public async Task CantidadPositiva_NadaCambia_NiSePreguntaPorLasVentas()
        {
            var (vm, servicio, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = 1 };

            await vm.CargarDatosProductoEnLinea(linea, "17404", 3, true);

            Assert.AreEqual(10M, linea.PrecioUnitario);
            Assert.IsTrue(linea.AplicarDescuento);
            Assert.AreEqual(0.05M, linea.DescuentoProducto);
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task LineaYaGuardada_NoSeCopianSolas()
        {
            var (vm, servicio, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1, id = 77 };

            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            Assert.AreEqual(10M, linea.PrecioUnitario);
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ClienteQueNuncaLoCompro_LaLineaComoHoy_YSeDice()
        {
            var (vm, _, _) = Vm(new List<UltimaVentaProductoCliente> { AbonoAnterior });
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1 };
            vm.lineaActual = linea;

            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            Assert.AreEqual(10M, linea.PrecioUnitario);
            Assert.AreEqual(0.05M, linea.DescuentoProducto);
            Assert.IsTrue(vm.MostrarUltimasVentasAbono);
            Assert.AreEqual(ReglasUltimasVentasAbono.TEXTO_SIN_COMPRAS, vm.TextoUltimasVentasAbono);
            Assert.IsFalse(vm.HayFilasUltimasVentasAbono);
        }

        [TestMethod]
        public async Task LoCambiadoAMano_NoSePisaAlCambiarLaCantidad_YUnaSolaLlamada()
        {
            var (vm, servicio, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1 };
            vm.lineaActual = linea;
            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            linea.PrecioUnitario = 5M; // caso excepcional: el usuario lo cambia
            await vm.CargarDatosProductoEnLinea(linea, "17404", -3, true);

            Assert.AreEqual(5M, linea.PrecioUnitario);
            A.CallTo(() => servicio.cargarProducto(A<string>._, A<string>._, A<string>._, A<string>._, A<short>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PasaAPositiva_VuelveAlFlujoNormal_YSeOcultaElPanel()
        {
            var (vm, _, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1 };
            vm.lineaActual = linea;
            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            await vm.CargarDatosProductoEnLinea(linea, "17404", 2, true);

            Assert.AreEqual(10M, linea.PrecioUnitario);
            Assert.IsTrue(linea.AplicarDescuento);
            Assert.IsNull(linea.ProductoCondicionesAbono);
            Assert.IsFalse(vm.MostrarUltimasVentasAbono);
        }

        [TestMethod]
        public async Task Panel_EnsenaLasVentasSinAbonos_YUsarCopiaLasDeOtra()
        {
            var (vm, _, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1 };
            vm.lineaActual = linea;
            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            Assert.IsTrue(vm.MostrarUltimasVentasAbono);
            Assert.AreEqual(2, vm.FilasUltimasVentasAbono.Count);
            Assert.IsTrue(vm.FilasUltimasVentasAbono[0].Aplicada);
            Assert.IsTrue(vm.TextoUltimasVentasAbono.Contains("17404"));

            FilaUltimaVentaAbono otra = vm.FilasUltimasVentasAbono[1];
            Assert.IsTrue(vm.UsarVentaAbonoCommand.CanExecute(otra));
            vm.UsarVentaAbonoCommand.Execute(otra);

            Assert.AreEqual(9M, linea.PrecioUnitario);
            Assert.AreEqual(0.3M, linea.DescuentoLinea);
            Assert.IsTrue(vm.FilasUltimasVentasAbono[1].Aplicada);
            Assert.IsFalse(vm.FilasUltimasVentasAbono[0].Aplicada);
        }

        [TestMethod]
        public async Task ErrorDeLaApi_LaLineaComoHoy_SeDice_YSeVuelveAIntentar()
        {
            var (vm, servicio, dialogos) = Vm(Ventas());
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._))
                .ThrowsAsync(new Exception("caída"));
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Producto = "17404", Cantidad = -1 };
            vm.lineaActual = linea;

            await vm.CargarDatosProductoEnLinea(linea, "17404", -1, true);

            Assert.AreEqual(10M, linea.PrecioUnitario);
            Assert.AreEqual(ReglasUltimasVentasAbono.TEXTO_ERROR, vm.TextoUltimasVentasAbono);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();

            await vm.CargarDatosProductoEnLinea(linea, "17404", -2, true);
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente(A<string>._, A<string>._, A<string>._)).MustHaveHappenedTwiceOrMore();
        }

        [TestMethod]
        public async Task LeidoConLaPistola_SePreguntaPorElProductoDeVerdad()
        {
            var (vm, servicio, _) = Vm(Ventas());
            var linea = new LineaPedidoVentaWrapper { tipoLinea = 1, Cantidad = -1 };

            await vm.CargarDatosProductoEnLinea(linea, "8437017506362", -1, true);

            Assert.AreEqual("17404", linea.Producto);
            Assert.AreEqual(8.5M, linea.PrecioUnitario);
            A.CallTo(() => servicio.LeerUltimasVentasProductoCliente("1", "34867", "17404")).MustHaveHappenedOnceExactly();
        }
    }
}

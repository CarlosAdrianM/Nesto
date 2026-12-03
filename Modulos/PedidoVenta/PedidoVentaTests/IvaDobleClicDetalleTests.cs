using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 03/12/26: el doble clic del IVA en el detalle del pedido quita el IVA y, otra vez, lo devuelve. En un pedido nuevo devolvía
    /// siempre «G21» aunque la ficha del contacto tuviera otro (R52…), y con el IVA "" o con espacios ya no se podía volver a poner. Ahora
    /// devuelve el primero no vacío de: el IVA del pedido al cargarlo, el de la dirección de entrega/contacto y el de por defecto.
    /// </summary>
    [TestClass]
    public class IvaDobleClicDetalleTests
    {
        private const int NUMERO = 931900;

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio = null)
            => new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio ?? A.Fake<IPedidoVentaService>(),
                new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());

        private static DireccionesEntregaCliente Direccion(string iva, string contacto = "0")
            => new DireccionesEntregaCliente { contacto = contacto, iva = iva, formaPago = "EFC", plazosPago = "CONTADO" };

        private static async Task<DetallePedidoViewModel> VmConPedido(string ivaPedido)
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).Returns(new PedidoVentaDTO
            {
                empresa = "1",
                numero = NUMERO,
                cliente = "15191",
                contacto = "0",
                iva = ivaPedido,
                Lineas = new List<LineaPedidoVentaDTO>()
            });
            DetallePedidoViewModel vm = Vm(servicio);
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = NUMERO });
            return vm;
        }

        private static void DobleClic(DetallePedidoViewModel vm) => vm.cmdCambiarIva.Execute(null);

        [TestMethod]
        public void CalcularIvaOriginal_ElPrimeroNoVacioYSinEspacios()
        {
            Assert.AreEqual("R52", DetallePedidoViewModel.CalcularIvaOriginal("R52 ", "G21"));
            Assert.AreEqual("R52", DetallePedidoViewModel.CalcularIvaOriginal("", " R52"));
            Assert.AreEqual("R52", DetallePedidoViewModel.CalcularIvaOriginal("   ", "R52"));
            Assert.AreEqual("G21", DetallePedidoViewModel.CalcularIvaOriginal(null, "  "));
            Assert.AreEqual("G21", DetallePedidoViewModel.CalcularIvaOriginal(null, null));
        }

        [TestMethod]
        public async Task PedidoNuevo_DevuelveElIvaDeLaFichaDelContacto()
        {
            DetallePedidoViewModel vm = Vm();
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = 0 });

            vm.DireccionEntregaSeleccionada = Direccion("R52");
            Assert.AreEqual("R52", vm.pedido.iva, "el pedido nuevo toma el IVA de la ficha, como siempre");

            DobleClic(vm);
            Assert.IsNull(vm.pedido.iva);
            DobleClic(vm);
            Assert.AreEqual("R52", vm.pedido.iva, "antes volvía a «G21»");
        }

        [TestMethod]
        public async Task PedidoNuevo_CambiaDeContacto_SigueAlNuevo()
        {
            DetallePedidoViewModel vm = Vm();
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = 0 });
            vm.DireccionEntregaSeleccionada = Direccion("R52");

            vm.DireccionEntregaSeleccionada = Direccion("G04", contacto: "1");

            Assert.AreEqual("G04", vm.IvaDelDobleClic);
        }

        [TestMethod]
        public async Task PedidoNuevo_SinContactoTodavia_G21ComoAntes()
        {
            DetallePedidoViewModel vm = Vm();
            await vm.CargarPedidoAsync(new PedidoVentaModel.ResumenPedido { empresa = "1", numero = 0 });

            Assert.AreEqual("G21", vm.IvaDelDobleClic);
            DobleClic(vm);
            Assert.IsNull(vm.pedido.iva);
            DobleClic(vm);
            Assert.AreEqual("G21", vm.pedido.iva);
        }

        [TestMethod]
        public async Task PedidoExistente_ConIva_MandaElDelPedidoAunqueLaFichaDigaOtro()
        {
            DetallePedidoViewModel vm = await VmConPedido("R52 ");

            vm.DireccionEntregaSeleccionada = Direccion("G21");

            Assert.AreEqual("R52 ", vm.pedido.iva, "el pedido existente no toma nada de la dirección");
            Assert.AreEqual("R52", vm.IvaDelDobleClic);
        }

        [TestMethod]
        public async Task PedidoExistente_ConElIvaVacioOConEspacios_ElDobleClicLoPone()
        {
            foreach (string vacio in new[] { "", "   " })
            {
                DetallePedidoViewModel vm = await VmConPedido(vacio);
                vm.DireccionEntregaSeleccionada = Direccion("R52");

                DobleClic(vm);

                Assert.AreEqual("R52", vm.pedido.iva, $"con «{vacio}» antes lo dejaba sin IVA para siempre");
            }
        }

        [TestMethod]
        public async Task PedidoExistente_SinIvaYSinDireccion_G21()
        {
            DetallePedidoViewModel vm = await VmConPedido(null);

            DobleClic(vm);

            Assert.AreEqual("G21", vm.pedido.iva);
        }

        [TestMethod]
        public async Task PedidoExistente_ConIva_DobleClicDosVeces_NoQuedaCambiadoPorLosEspacios()
        {
            DetallePedidoViewModel vm = await VmConPedido("G21   ");
            Assert.IsFalse(vm.TieneCambiosSinGuardar);

            DobleClic(vm);
            DobleClic(vm);

            Assert.AreEqual("G21", vm.pedido.iva);
            Assert.IsFalse(vm.TieneCambiosSinGuardar, "«G21   » y «G21» son el mismo IVA: sin falso cambio");
        }
    }
}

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

namespace PedidoVentaTests
{
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): «Iniciar Pedido Nuevo» en la ventana de pedidos. Al ponerle cliente a un pedido nuevo sin
    /// guardar se pregunta UNA vez por el regalo de bienvenida y, si lo hay, entra una línea con 1 unidad al 100 % y el motivo. Se puede
    /// quitar y no vuelve; con otro cliente se quita la del anterior y se pregunta por el nuevo; 204 o error = nada; en un pedido
    /// guardado, nada.
    /// </summary>
    [TestClass]
    public class RegaloPrimerPedidoDetalleTests
    {
        private const string PLANNING = "39322";
        private const string MOTIVO = "Regalo de bienvenida por su primer pedido";

        private static RegaloPrimerPedidoDTO Regalo(bool hayStock = true) => new RegaloPrimerPedidoDTO
        {
            Producto = PLANNING,
            Texto = "PLANNING NV",
            Cantidad = 1,
            Precio = 4M,
            Descuento = 1M,
            AplicarDescuento = true,
            Iva = "G21",
            Grupo = "COS",
            Subgrupo = "MMP",
            Motivo = MOTIVO,
            Almacen = "ALG",
            Disponible = hayStock ? 25 : 0,
            HayStock = hayStock,
            AvisoStock = hayStock ? null : "No hay stock del producto 39322: si no lo hay al guardar, el pedido no se podrá guardar con el regalo."
        };

        private static (DetallePedidoViewModel vm, IServicioRegaloPrimerPedido regalos, IServicioDialogos dialogos) Vm(RegaloPrimerPedidoDTO regalo)
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioFechaEntregaAgencia = A.Fake<IServicioFechaEntregaAgencia>();
            vm.ServicioChequesRegalo = A.Fake<IServicioChequesRegalo>();
            vm.AlmacenUsuario = "ALG";
            vm.FormaVentaUsuario = "DIR";
            IServicioRegaloPrimerPedido regalos = A.Fake<IServicioRegaloPrimerPedido>();
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult(regalo));
            vm.ServicioRegaloPrimerPedido = regalos;
            return (vm, regalos, dialogos);
        }

        private static PedidoVentaWrapper PedidoNuevo(string cliente = "") => new PedidoVentaWrapper(new PedidoVentaDTO
        {
            empresa = "1",
            numero = 0,
            cliente = cliente,
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>()
        });

        private static LineaPedidoVentaWrapper LineaRegalo(DetallePedidoViewModel vm) => vm.pedido.Lineas.SingleOrDefault(l => l.Producto == PLANNING);

        [TestMethod]
        public async Task PedidoNuevo_AlPonerleCliente_SeProponeUnaVez()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo(); // «Iniciar Pedido Nuevo»: todavía sin cliente, no se pregunta
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustNotHaveHappened();

            vm.pedido.cliente = "42197";
            await vm.ProponerRegaloBienvenidaAsync(); // otra vez (p. ej. al cambiar el contacto): no se vuelve a preguntar

            A.CallTo(() => regalos.Leer("1", "42197", A<string>._, "ALG", 0)).MustHaveHappenedOnceExactly();
            LineaPedidoVentaWrapper linea = LineaRegalo(vm);
            Assert.IsNotNull(linea);
            Assert.AreEqual((short)1, linea.Cantidad);
            Assert.AreEqual(1M, linea.DescuentoProducto);
            Assert.IsTrue(linea.AplicarDescuento);
            Assert.AreEqual(4M, linea.Model.PrecioUnitario);
            Assert.AreEqual("PLANNING NV", linea.Model.texto);
            Assert.AreEqual((byte?)1, linea.tipoLinea);
            Assert.AreEqual((short)1, linea.estado);
            Assert.AreEqual("ALG", linea.Almacen);
            Assert.AreEqual("DIR", linea.formaVenta);
            Assert.AreEqual(MOTIVO, linea.MotivoDescuento);
            Assert.IsTrue(linea.EsRegaloBienvenida);
            StringAssert.Contains(linea.AyudaMotivoDescuento, "quite la línea");
            Assert.AreEqual(0M, linea.BaseImponible, "Va de regalo");
            Assert.IsTrue(vm.pedido.Model.Lineas.Contains(linea.Model), "Va en el pedido que se manda");
            Assert.IsTrue(vm.HayRegaloBienvenida);
            StringAssert.StartsWith(vm.TextoRegaloBienvenida, MOTIVO);
            Assert.IsTrue(vm.QuitarRegaloBienvenidaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Quitada_NoVuelve()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");
            Assert.IsNotNull(LineaRegalo(vm));

            vm.QuitarRegaloBienvenidaCommand.Execute(null);
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm));
            Assert.IsFalse(vm.pedido.Model.Lineas.Any(l => l.Producto == PLANNING));
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public async Task BorradaEnLaRejilla_NoVuelveYSeVaLaFrase()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");

            vm.pedido.Lineas.Remove(LineaRegalo(vm));
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm));
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public void OtroCliente_SeQuitaLaDelAnterior_YSePreguntaPorElNuevo()
        {
            var (vm, regalos, _) = Vm(Regalo());
            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult<RegaloPrimerPedidoDTO>(null));
            vm.pedido = PedidoNuevo("42197");
            Assert.IsNotNull(LineaRegalo(vm));

            vm.pedido.cliente = "15191";

            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm), "La del cliente anterior se quita");
            Assert.IsFalse(vm.HayRegaloBienvenida);

            vm.pedido.cliente = "42198";
            A.CallTo(() => regalos.Leer("1", "42198", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(LineaRegalo(vm));
        }

        [TestMethod]
        public void SinRegalo_204_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = Vm(null);

            vm.pedido = PedidoNuevo("42197");

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.pedido.Lineas.Count);
            Assert.IsFalse(vm.HayRegaloBienvenida);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ErrorDelServicio_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = Vm(null);
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._))
                .Returns(Task.FromException<RegaloPrimerPedidoDTO>(new InvalidOperationException("caído")));

            vm.pedido = PedidoNuevo("42197");

            Assert.AreEqual(0, vm.pedido.Lineas.Count);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PedidoGuardado_NoSePropone()
        {
            var (vm, regalos, _) = Vm(Regalo());
            PedidoVentaWrapper guardado = PedidoNuevo("42197");
            guardado.numero = 932100;

            vm.pedido = guardado;
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.AreEqual(0, vm.pedido.Lineas.Count);
        }

        [TestMethod]
        public void OtroPedidoNuevoDelMismoCliente_SeVuelveAPreguntar()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");
            vm.pedido = PedidoNuevo("42197"); // cancelado y vuelto a empezar: es otro pedido

            A.CallTo(() => regalos.Leer("1", "42197", A<string>._, A<string>._, A<int>._)).MustHaveHappenedTwiceExactly();
            Assert.IsNotNull(LineaRegalo(vm));
        }

        [TestMethod]
        public void SinStock_SeProponeConElAvisoDeLaApi()
        {
            var (vm, _, _) = Vm(Regalo(hayStock: false));

            vm.pedido = PedidoNuevo("42197");

            LineaPedidoVentaWrapper linea = LineaRegalo(vm);
            StringAssert.StartsWith(linea.AvisoRegaloBienvenida, "No hay stock del producto 39322");
            Assert.IsTrue(vm.HayAvisoStockRegaloBienvenida);
        }
    }
}

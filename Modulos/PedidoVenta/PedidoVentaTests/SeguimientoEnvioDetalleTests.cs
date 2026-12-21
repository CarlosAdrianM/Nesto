using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Novedad 1743 (21/12/26): el enlace de la columna «Enlace» del detalle del pedido pide el seguimiento a la API con el envío entero (el
    /// mismo paso que Agencias, <see cref="IMostradorSeguimientoEnvio"/>), en vez de abrir el navegador del servidor.
    /// </summary>
    [TestClass]
    public class SeguimientoEnvioDetalleTests
    {
        private static (DetallePedidoViewModel vm, IMostradorSeguimientoEnvio mostrador) Vm()
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            var mostrador = A.Fake<IMostradorSeguimientoEnvio>();
            vm.MostradorSeguimientoEnvio = mostrador;
            vm.pedido = new PedidoVentaWrapper(new PedidoVentaDTO { empresa = "1", numero = 933000, cliente = "15191", contacto = "0" });
            return (vm, mostrador);
        }

        [TestMethod]
        public async Task ElEnlaceDeUnEnvio_PideSuSeguimientoConElEnlaceYElPedido()
        {
            var (vm, mostrador) = Vm();

            await vm.AbrirSeguimientoAsync(new PedidoVentaModel.EnvioAgenciaDTO { Numero = 252300, AgenciaId = 13, EnlaceSeguimiento = "https://ctt/sc=1" });

            A.CallTo(() => mostrador.Mostrar(252300, "https://ctt/sc=1", "933000")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task SinEnvio_NoHaceNada()
        {
            var (vm, mostrador) = Vm();

            await vm.AbrirSeguimientoAsync(null);

            A.CallTo(() => mostrador.Mostrar(A<int>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ElComandoRecibeElEnvio()
        {
            var (vm, _) = Vm();

            Assert.IsTrue(vm.AbrirEnlaceSeguimientoCommand.CanExecute(new PedidoVentaModel.EnvioAgenciaDTO { Numero = 1 }));
        }
    }
}

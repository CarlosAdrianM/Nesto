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
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): el detalle del pedido avisa, sin bloquear, de que el NIF del
    /// cliente no está en el censo y el pedido quedará retenido. Al poner el pedido en pantalla y al cambiarle el cliente.
    /// </summary>
    [TestClass]
    public class AvisoNifClienteDetalleTests
    {
        private const string TEXTO = "El NIF «12345678A» del cliente 42197 no está en el censo de la AEAT: sus pedidos quedarán RETENIDOS.";

        private static (DetallePedidoViewModel vm, IServicioEstadoNifCliente servicio) Vm(EstadoNifClienteDTO estado)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioFechaEntregaAgencia = A.Fake<IServicioFechaEntregaAgencia>();
            vm.ServicioChequesRegalo = A.Fake<IServicioChequesRegalo>();
            vm.ServicioRegaloPrimerPedido = A.Fake<IServicioRegaloPrimerPedido>();
            IServicioEstadoNifCliente servicio = A.Fake<IServicioEstadoNifCliente>();
            A.CallTo(() => servicio.Leer(A<string>._)).Returns(Task.FromResult(estado));
            vm.ServicioEstadoNifCliente = servicio;
            return (vm, servicio);
        }

        private static PedidoVentaWrapper Pedido(string cliente) => new PedidoVentaWrapper(new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = cliente,
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>()
        });

        [TestMethod]
        public async Task PedidoEnPantalla_ConElNifIncorrecto_SeAvisaUnaVez()
        {
            var (vm, servicio) = Vm(new EstadoNifClienteDTO { Estado = "Incorrecto", RetienePedidos = true, Texto = TEXTO });

            vm.pedido = Pedido("42197");
            await vm.CargarAvisoNifClienteAsync();

            Assert.IsTrue(vm.HayAvisoNifCliente);
            Assert.AreEqual(TEXTO, vm.AvisoNifCliente);
            A.CallTo(() => servicio.Leer("42197")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task NifCorrectoOApiAnterior_NoSeAvisa()
        {
            var (correcto, _) = Vm(new EstadoNifClienteDTO { Estado = "Correcto" });
            var (sinApi, servicioQueFalla) = Vm(null);
            A.CallTo(() => servicioQueFalla.Leer(A<string>._)).Throws(new InvalidOperationException("404"));

            correcto.pedido = Pedido("42197");
            sinApi.pedido = Pedido("42197");
            await correcto.CargarAvisoNifClienteAsync();
            await sinApi.CargarAvisoNifClienteAsync();

            Assert.IsFalse(correcto.HayAvisoNifCliente);
            Assert.IsFalse(sinApi.HayAvisoNifCliente);
        }

        [TestMethod]
        public async Task OtroPedidoDeOtroCliente_SeQuitaElAviso()
        {
            var (vm, servicio) = Vm(new EstadoNifClienteDTO { Estado = "Incorrecto", RetienePedidos = true, Texto = TEXTO });
            vm.pedido = Pedido("42197");
            await vm.CargarAvisoNifClienteAsync();
            A.CallTo(() => servicio.Leer("15000")).Returns(Task.FromResult<EstadoNifClienteDTO>(null));

            vm.pedido = Pedido("15000");
            await vm.CargarAvisoNifClienteAsync();

            Assert.IsFalse(vm.HayAvisoNifCliente);
        }
    }
}

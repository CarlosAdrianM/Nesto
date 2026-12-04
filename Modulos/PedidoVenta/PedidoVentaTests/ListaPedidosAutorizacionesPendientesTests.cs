using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Notificaciones;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Nesto#657 (sugerencia 1523, decisión de Carlos 01/12/26): las solicitudes de autorización pendientes van en un aviso encima de
    /// la lista de pedidos, NO como filas de la lista (no son pedidos y no deben contar en ningún total ni recuento).
    /// </summary>
    [TestClass]
    public class ListaPedidosAutorizacionesPendientesTests
    {
        private static (ListaPedidosVentaViewModel vm, IServicioNavegacion navegacion) Crear(IServicioAutorizacionesPendientes autorizaciones)
        {
            var servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._))
                .Returns(new ObservableCollection<ResumenPedido> { new ResumenPedido { empresa = "1", numero = 900001, baseImponible = 10M, total = 12.1M } });
            var navegacion = A.Fake<IServicioNavegacion>();
            var vm = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), navegacion,
                autorizaciones, A.Fake<IAvisosEnTiempoReal>());
            return (vm, navegacion);
        }

        private static IServicioAutorizacionesPendientes ConUnaPendiente()
        {
            var autorizaciones = A.Fake<IServicioAutorizacionesPendientes>();
            A.CallTo(() => autorizaciones.LeerPendientes()).Returns(Task.FromResult(new List<AutorizacionPendientePedido>
            {
                new AutorizacionPendientePedido { Id = 12, Estado = "Pendiente", Empresa = "1", Cliente = "32690", Importe = 256.28M,
                    FechaSolicitud = new DateTime(2026, 11, 27), Solicitante = "Sancho", PuedeAnular = true }
            }));
            return autorizaciones;
        }

        [TestMethod]
        public async Task LaPendienteSaleEnElAviso_YNoEnLaListaNiEnLosTotales()
        {
            var (vm, _) = Crear(ConUnaPendiente());

            vm.cmdCargarListaPedidos.Execute(null);
            await vm.AvisoAutorizaciones.Activar();

            Assert.IsTrue(vm.AvisoAutorizaciones.HayPendientes);
            Assert.AreEqual(1, vm.ListaPedidos.ListaOriginal.Count, "la lista solo tiene el pedido de verdad");
            Assert.AreEqual(1, vm.ListaPedidos.Lista.Count);
            foreach (var item in vm.ListaPedidos.Lista)
            {
                ((ResumenPedido)item).estaSeleccionado = true;
            }
            vm.RecalcularTotalesSeleccionados();
            Assert.AreEqual(1, vm.NumeroSeleccionados);
            Assert.AreEqual(10M, vm.TotalBaseImponibleSeleccionados, "el importe de la solicitud no suma");
        }

        [TestMethod]
        public async Task AbrirLaSolicitud_UsaLaNavegacionPrincipalDeLaLista()
        {
            var (vm, navegacion) = Crear(ConUnaPendiente());
            await vm.AvisoAutorizaciones.Activar();

            vm.AvisoAutorizaciones.AbrirCommand.Execute(vm.AvisoAutorizaciones.Unica);

            A.CallTo(() => navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_AUTORIZACIONES_PEDIDO, A<ParametrosNavegacion>._))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task SinServicio_ElAvisoNoSeVeYNoFalla()
        {
            var (vm, _) = Crear(null);
            await vm.AvisoAutorizaciones.Activar();
            Assert.IsFalse(vm.AvisoAutorizaciones.HayPendientes);
        }
    }
}

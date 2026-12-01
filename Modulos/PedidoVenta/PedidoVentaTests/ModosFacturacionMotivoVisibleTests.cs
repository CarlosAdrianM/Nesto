using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System.Collections.Generic;
using System.Linq;

namespace PedidoVentaTests
{
    /// <summary>
    /// Nesto#658 (pedido 931867): el motivo de los modos de facturación que no se pueden elegir, a la vista bajo el combo; y el aviso
    /// de la API cuando se elige «Todo ahora» con el albarán ya hecho (Carlos 01/12/26, pedidos 931412, 931784 y 931867).
    /// </summary>
    [TestClass]
    public class ModosFacturacionMotivoVisibleTests
    {
        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 931867,
            cliente = "8518",
            contacto = "2",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, estado = 2, Albaran = 734471 },
                new LineaPedidoVentaDTO { id = 2, Producto = "38094", Cantidad = 1, almacen = "ALG", tipoLinea = 1, estado = -1 }
            }
        };

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos, PedidoVentaDTO pedido = null)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(pedido ?? Pedido());
            return vm;
        }


        [TestMethod]
        public void PorEntregasNoPermitido_ElMotivoSeVeBajoElCombo()
        {
            var vm = Vm(A.Fake<IPedidoVentaService>(), A.Fake<IServicioDialogos>());
            const string motivo = "Los plazos de pago no son los de la ficha del cliente: el pedido se factura de una vez, al completarlo o todo ahora.";

            vm.AplicarModosFacturacionPermitidos(new ModoFacturacionSugeridoDTO
            {
                Modo = 2,
                ModosPermitidos = new List<byte> { 2, 3 },
                Modos = new List<ModoFacturacionPermitidoDTO>
                {
                    new ModoFacturacionPermitidoDTO { Modo = 1, Permitido = false, Motivo = motivo },
                    new ModoFacturacionPermitidoDTO { Modo = 2, Permitido = true },
                    new ModoFacturacionPermitidoDTO { Modo = 3, Permitido = true }
                }
            });

            Assert.IsTrue(vm.HayModosFacturacionNoPermitidos);
            StringAssert.Contains(vm.TextoModosFacturacionNoPermitidos, "no se puede elegir: " + motivo);
            StringAssert.StartsWith(vm.TextoModosFacturacionNoPermitidos, "«" + vm.OpcionesModoFacturacion.First(o => o.Codigo == 1).Nombre + "»");

            vm.AplicarModosFacturacionPermitidos(null);
            Assert.IsFalse(vm.HayModosFacturacionNoPermitidos);
        }

        [TestMethod]
        public void AvisoTodoAhora_SoloMientrasSigaElegidoTodoAhora()
        {
            const string aviso = "Lo que ya está en albarán se facturará ahora; lo pendiente se facturará cuando el pedido pase por el picking.";
            var pedido = Pedido();
            pedido.modoFacturacion = 3;
            var vm = Vm(A.Fake<IPedidoVentaService>(), A.Fake<IServicioDialogos>(), pedido);

            vm.AplicarOpcionesModos(new OpcionesModosDTO { Facturacion = new OpcionesFacturacionDTO { Modo = 3, Visible = true, AvisoTodoAhora = aviso } });

            Assert.IsTrue(vm.HayAvisoTodoAhora);
            Assert.AreEqual(aviso, vm.AvisoTodoAhora);

            vm.pedido.ModoFacturacion = 2;
            Assert.IsFalse(vm.HayAvisoTodoAhora, "Con otro modo elegido no se enseña");
        }
    }
}

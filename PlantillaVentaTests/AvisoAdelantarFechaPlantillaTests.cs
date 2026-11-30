using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Caso 931892 (Carlos 30/11/26): al MODIFICAR un pedido con la plantilla, si su fecha de entrega es posterior a la mínima de
    /// hoy, se avisa con un botón para adelantarla. Nunca se cambia sola; no se avisa en presupuestos, con retención (2099), en
    /// El Edén ni si alguna línea tiene picking.
    /// </summary>
    [TestClass]
    public class AvisoAdelantarFechaPlantillaTests
    {
        private const int PEDIDO = 931892;
        private static readonly DateTime LUNES = new DateTime(2026, 11, 30);
        private static readonly DateTime MARTES = new DateTime(2026, 12, 1);
        private static readonly DateTime JUEVES = new DateTime(2026, 12, 3);

        private BorradorPlantillaVenta _borrador;

        private PlantillaVentaViewModel CrearViewModel()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, A.Fake<IPlantillaVentaService>(),
                new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IPedidoVentaService>(), A.Fake<IBorradorPlantillaVentaService>(),
                A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            return vm;
        }

        private static PedidoParaPlantillaModel Pedido(DateTime fecha, bool presupuesto = false, string cliente = "9238", bool conPicking = false) =>
            new PedidoParaPlantillaModel
            {
                Empresa = "1",
                Cliente = cliente,
                Contacto = "0",
                NumeroPedido = PEDIDO,
                EsPresupuesto = presupuesto,
                FechaEntrega = fecha,
                Lineas = new List<LineaParaPlantillaModel> { new LineaParaPlantillaModel { Producto = "45383", Cantidad = 1, IdLineaPago = 1, PagoTienePicking = conPicking } }
            };

        /// <summary>Lo que deja la carga de «Modificar con la plantilla»: el pedido en edición y su fecha restaurada del borrador.</summary>
        private PlantillaVentaViewModel CargarModificando(PedidoParaPlantillaModel pedido)
        {
            var vm = CrearViewModel();
            _borrador = new BorradorPlantillaVenta { FechaEntrega = pedido.FechaEntrega.Value, NumeroPedidoEnEdicion = PEDIDO };
            typeof(PlantillaVentaViewModel).GetField("_borradorEnRestauracion", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(vm, _borrador);
            vm.PrepararAvisoAdelantarFecha(pedido);
            vm.NumeroPedidoEnEdicion = PEDIDO;
            vm.Estado.FechaEntrega = pedido.FechaEntrega.Value;
            return vm;
        }

        [TestMethod]
        public void Modificando_FechaPosteriorALaMinima_AvisaSinTocarLaFecha()
        {
            var vm = CargarModificando(Pedido(MARTES));

            vm.fechaMinimaEntrega = LUNES;

            Assert.AreEqual(MARTES, vm.fechaEntrega, "Nunca un cambio silencioso");
            Assert.IsTrue(vm.HayAvisoAdelantarFecha);
            Assert.AreEqual("Este pedido tiene fecha de entrega martes 01/12 y podría salir el lunes 30/11.", vm.TextoAvisoAdelantarFecha);
            Assert.AreEqual("Adelantar al lunes 30/11", vm.TextoBotonAdelantarFecha);
            Assert.IsTrue(vm.AdelantarFechaEntregaCommand.CanExecute(null));
        }

        [TestMethod]
        public void Adelantar_PoneLaMinimaYQuitaElAviso()
        {
            var vm = CargarModificando(Pedido(MARTES));
            vm.fechaMinimaEntrega = LUNES;

            vm.AdelantarFechaEntregaCommand.Execute(null);

            Assert.AreEqual(LUNES, vm.fechaEntrega);
            Assert.AreEqual(LUNES, _borrador.FechaEntrega, "La del pedido en restauración, que es la que manda mientras se modifica");
            Assert.IsFalse(vm.HayAvisoAdelantarFecha);
            Assert.AreEqual(string.Empty, vm.TextoAvisoAdelantarFecha);
        }

        [TestMethod]
        public void SiElUsuarioCambiaLaFecha_ElAvisoSeVa()
        {
            var vm = CargarModificando(Pedido(MARTES));
            vm.fechaMinimaEntrega = LUNES;

            vm.fechaEntrega = JUEVES;

            Assert.IsFalse(vm.HayAvisoAdelantarFecha);
        }

        [TestMethod]
        public void LaFechaEsLaMinima_NoAvisa()
        {
            var vm = CargarModificando(Pedido(LUNES));

            vm.fechaMinimaEntrega = LUNES;

            Assert.IsFalse(vm.HayAvisoAdelantarFecha);
        }

        [TestMethod]
        public void ConPicking_NoAvisa()
        {
            var vm = CargarModificando(Pedido(MARTES, conPicking: true));

            vm.fechaMinimaEntrega = LUNES;

            Assert.IsFalse(vm.HayAvisoAdelantarFecha, "Su fecha no se toca: adelantar partiría el pedido");
        }

        [TestMethod]
        public void PresupuestoElEdenYRetencion_NoAvisan()
        {
            Assert.IsFalse(AvisoAdelantarFechaPedido.HayQueAvisar(MARTES, LUNES, true, "9238", false), "Presupuesto");
            Assert.IsFalse(AvisoAdelantarFechaPedido.HayQueAvisar(MARTES, LUNES, false, Constantes.Clientes.Especiales.EL_EDEN, false), "El Edén");
            Assert.IsFalse(AvisoAdelantarFechaPedido.HayQueAvisar(new DateTime(2099, 12, 31), LUNES, false, "9238", false), "Retención");
            Assert.IsFalse(AvisoAdelantarFechaPedido.HayQueAvisar(MARTES, DateTime.MinValue, false, "9238", false), "Sin mínima conocida");
            Assert.IsFalse(AvisoAdelantarFechaPedido.HayQueAvisar(MARTES.AddHours(10), MARTES, false, "9238", false), "Solo cuenta el día");
            Assert.IsTrue(AvisoAdelantarFechaPedido.HayQueAvisar(MARTES, LUNES, false, "9238 ", false));
        }

        [TestMethod]
        public void PresupuestoCargado_NoAvisa()
        {
            var vm = CargarModificando(Pedido(MARTES, presupuesto: true));

            vm.fechaMinimaEntrega = LUNES;

            Assert.IsFalse(vm.HayAvisoAdelantarFecha);
        }

        [TestMethod]
        public void SinPedidoEnEdicion_NoAvisa()
        {
            // Un pedido nuevo (o ya guardado: NumeroPedidoEnEdicion vuelve a Nothing) no tiene «fecha del pedido» que adelantar
            var vm = CargarModificando(Pedido(MARTES));
            vm.NumeroPedidoEnEdicion = null;

            vm.fechaMinimaEntrega = LUNES;

            Assert.IsFalse(vm.HayAvisoAdelantarFecha);
            Assert.IsFalse(vm.AdelantarFechaEntregaCommand.CanExecute(null));
        }
    }
}

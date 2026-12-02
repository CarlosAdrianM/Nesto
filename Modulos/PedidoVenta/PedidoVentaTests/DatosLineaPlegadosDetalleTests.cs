using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1565: el cuadro de datos de la línea (pestaña Líneas del detalle) se puede plegar y se recuerda por usuario.
    /// </summary>
    [TestClass]
    public class DatosLineaPlegadosDetalleTests
    {
        private IConfiguracion configuracion;
        private DetallePedidoViewModel vm;

        [TestInitialize]
        public void Preparar()
        {
            configuracion = A.Fake<IConfiguracion>();
            vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion, A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
        }

        [TestMethod]
        public void PorDefecto_Desplegado()
        {
            Assert.IsFalse(vm.DatosLineaPlegados);
            Assert.AreEqual("Ocultar los datos de la línea", vm.TooltipPlegarDatosLinea);
        }

        [TestMethod]
        public void AlPlegar_SeGuardaLaPreferencia_YCambiaElTooltip()
        {
            vm.DatosLineaPlegados = true;

            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.PedidoVentaDatosLineaPlegados, "1")).MustHaveHappenedOnceExactly();
            Assert.AreEqual("Mostrar los datos de la línea", vm.TooltipPlegarDatosLinea);

            vm.DatosLineaPlegados = false;

            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.PedidoVentaDatosLineaPlegados, "0")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void AlCargar_ConUno_SalePlegado_SinVolverAGuardar()
        {
            A.CallTo(() => configuracion.leerParametro("1", Parametros.Claves.PedidoVentaDatosLineaPlegados)).Returns(Task.FromResult("1"));

            vm.CargarPreferenciaDatosLineaPlegados();

            Assert.IsTrue(vm.DatosLineaPlegados);
            A.CallTo(() => configuracion.GuardarParametro(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void AlCargar_SinFilaOConError_SaleDesplegado()
        {
            A.CallTo(() => configuracion.leerParametro("1", Parametros.Claves.PedidoVentaDatosLineaPlegados)).ThrowsAsync(new Exception("Sin fila"));

            vm.CargarPreferenciaDatosLineaPlegados();

            Assert.IsFalse(vm.DatosLineaPlegados);
        }
    }
}

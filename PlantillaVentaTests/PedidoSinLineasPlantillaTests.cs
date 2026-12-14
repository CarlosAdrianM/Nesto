using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// NestoAPI#538 (Carlos 11/12/26): al modificar un pedido con la plantilla, si se queda sin líneas la API contesta 409
    /// PEDIDO_SIN_LINEAS. Con puedeBorrarse: «¿Quiere borrarlo?»; Sí → se repite con SiQuedaSinLineas = "Borrar", se dice, se avisa
    /// a las listas y se cierra la plantilla sin abrir el pedido; No → la plantilla sigue como estaba. Sin puedeBorrarse, el mensaje.
    /// </summary>
    [TestClass]
    public class PedidoSinLineasPlantillaTests
    {
        private IPedidoVentaService _pedidosVenta;
        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;
        private IServicioNavegacion _navegacion;
        private IAbridorPedidos _abridorPedidos;
        private IConfiguracion _configuracion;
        private WeakReferenceMessenger _messenger;

        [TestInitialize]
        public void Setup()
        {
            _pedidosVenta = A.Fake<IPedidoVentaService>();
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _navegacion = A.Fake<IServicioNavegacion>();
            _abridorPedidos = A.Fake<IAbridorPedidos>();
            _configuracion = A.Fake<IConfiguracion>();
            _messenger = new WeakReferenceMessenger();
            A.CallTo(() => _configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => _configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            A.CallTo(() => _servicio.ConsultarAvisoCondicionesCampana(A<PedidoVentaDTO>._))
                .Returns(Task.FromResult(new AvisoCondicionesCampanaRespuesta { Avisar = false }));
            A.CallTo(() => _servicio.CargarPedidoParaPlantilla("1", 930001)).Returns(Task.FromResult(new PedidoParaPlantillaModel
            {
                ModoServicio = ModosServicio.POR_DEFECTO,
                ServirJunto = false,
                Lineas = new List<LineaParaPlantillaModel>()
            }));
        }

        private PlantillaVentaViewModel ModificandoElPedido()
        {
            var vm = new PlantillaVentaViewModel(_abridorPedidos, _navegacion, _configuracion, _servicio,
                _messenger, _dialogos, _pedidosVenta, A.Fake<IBorradorPlantillaVentaService>(), A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "9238", contacto = "0", iva = "G21", cifNif = "12345678A" };
            vm.FormaPagoSeleccionada = new FormaPago { formaPago = "RCB" };
            typeof(PlantillaVentaViewModel).GetField("_plazoPagoSeleccionado", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, new PlazosPago { plazoPago = "1/30" });
            vm.Estado.PlazosPago = "1/30";
            vm.formaVentaSeleccionada = 1;
            vm.almacenSeleccionado = new Sede { Codigo = "ALG", Nombre = "Algete" };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { producto = "45383", texto = "TRIPLE GLOW", cantidad = 1, precio = 219.5M, grupo = "COS", iva = "G21" });
            vm.NumeroPedidoEnEdicion = 930001;
            return vm;
        }

        private void LaApiDiceQueSeQuedaSinLineas(bool puedeBorrarse, List<string> enviados)
        {
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add(p.SiQuedaSinLineas);
                if (p.SiQuedaSinLineas != PedidoSinLineasException.BORRAR)
                {
                    throw new PedidoSinLineasException("El pedido 930001 se queda sin ninguna línea.", puedeBorrarse);
                }
                p.PedidoBorradoEnServidor = true;
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
        }

        [TestMethod]
        public async Task DiceQueSi_LoBorra_AvisaALasListas_YCierraSinAbrirElPedido()
        {
            var enviados = new List<string>();
            LaApiDiceQueSeQuedaSinLineas(true, enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, PedidoSinLineasException.PREGUNTA)).Returns(Task.FromResult(true));
            PedidoBorradoMensaje recibido = null;
            _messenger.Register<PedidoBorradoMensaje>(this, (r, m) => recibido = m);
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            CollectionAssert.AreEqual(new List<string> { null, "Borrar" }, enviados);
            Assert.IsNotNull(recibido);
            Assert.AreEqual(930001, recibido.Numero);
            Assert.IsFalse(vm.NumeroPedidoEnEdicion.HasValue);
            A.CallTo(() => _dialogos.ShowNotification(PedidoSinLineasException.TITULO, A<string>.That.Contains("930001"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _navegacion.CerrarVistaActiva("MainRegion")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task DiceQueNo_NoGraba_YLaPlantillaSigueAbierta()
        {
            var enviados = new List<string>();
            LaApiDiceQueSeQuedaSinLineas(true, enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, PedidoSinLineasException.PREGUNTA)).Returns(Task.FromResult(false));
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            CollectionAssert.AreEqual(new List<string> { null }, enviados);
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion);
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task NoPuedeBorrarse_SoloElMensaje_SinPreguntar()
        {
            var enviados = new List<string>();
            LaApiDiceQueSeQuedaSinLineas(false, enviados);
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError("El pedido 930001 se queda sin ninguna línea.")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion);
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
        }
    }
}

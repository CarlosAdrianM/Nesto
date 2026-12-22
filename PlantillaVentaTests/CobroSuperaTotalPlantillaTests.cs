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
    /// Carlos 22/12/26 (gemela de NestoAPI ReglaCobroSuperaTotal; pedido 933660): al modificar un pedido con la plantilla, Nesto manda
    /// siempre AvisaCobroSuperaTotal = true; ante el 409 COBRO_SUPERA_TOTAL pregunta con «No» por defecto: Sí → se repite con
    /// ConfirmarCobroSuperaTotal = true; No → no se guarda y la plantilla sigue como estaba.
    /// </summary>
    [TestClass]
    public class CobroSuperaTotalPlantillaTests
    {
        private const string MENSAJE_API = "Con este cambio sobran 8,47 € de lo que el cliente ya ha pagado. ¿Quiere guardar igualmente? Se avisará a Administración.";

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

        private void LaApiDiceQueSobra(List<(bool?, bool?)> enviados)
        {
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaCobroSuperaTotal, p.ConfirmarCobroSuperaTotal));
                if (p.AvisaCobroSuperaTotal == true && p.ConfirmarCobroSuperaTotal != true)
                {
                    throw new CobroSuperaTotalException(MENSAJE_API, true, 8.47M, 48.34M, 39.87M);
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
        }

        [TestMethod]
        public async Task DiceQueSi_RepiteConConfirmar_YAbreElPedido()
        {
            var enviados = new List<(bool?, bool?)>();
            LaApiDiceQueSobra(enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(CobroSuperaTotalException.TITULO, A<string>._, true)).Returns(true);
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(CobroSuperaTotalException.TITULO, A<string>.That.Contains("sobran 8,47 €"), true))
                .MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930001)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task DiceQueNo_NoGraba_YLaPlantillaSigueAbierta()
        {
            var enviados = new List<(bool?, bool?)>();
            LaApiDiceQueSobra(enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(CobroSuperaTotalException.TITULO, A<string>._, true)).Returns(false);
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }
    }
}

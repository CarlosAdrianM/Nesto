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
    /// Carlos 11/12/26 (gemela de NestoAPI ReglaProductosRepetidos): al modificar un pedido con la plantilla, Nesto manda siempre
    /// AvisaRepetidos = true; ante el 409 PRODUCTOS_REPETIDOS pregunta con la lista: Sí → se repite con ConfirmarRepetidos = true;
    /// No → no se guarda y la plantilla sigue como estaba. Tras «modificarlo de todos modos» no se vuelve a preguntar.
    /// </summary>
    [TestClass]
    public class ProductosRepetidosPlantillaTests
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

        private void LaApiDiceQueHayRepetidos(List<(bool?, bool?)> enviados)
        {
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRepetidos, p.ConfirmarRepetidos));
                if (p.AvisaRepetidos == true && p.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("El pedido 930001 ya tenía el producto 45383.", true, new List<ProductosRepetidosException.ProductoRepetido>
                    {
                        new ProductosRepetidosException.ProductoRepetido { Producto = "45383", Nombre = "TRIPLE GLOW", CantidadQueYaTenia = 2, CantidadQueSeAnade = 1 }
                    });
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
        }

        [TestMethod]
        public async Task DiceQueSi_RepiteConConfirmarRepetidos_YAbreElPedido()
        {
            var enviados = new List<(bool?, bool?)>();
            LaApiDiceQueHayRepetidos(enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO, A<string>._)).Returns(Task.FromResult(true));
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO,
                A<string>.That.Contains("45383 (TRIPLE GLOW): tenía 2 y se añaden 1"))).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930001)).MustHaveHappenedOnceExactly(); // sugerencia 1677, segunda parte
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task DiceQueNo_NoGraba_YLaPlantillaSigueAbierta()
        {
            var enviados = new List<(bool?, bool?)>();
            LaApiDiceQueHayRepetidos(enviados);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO, A<string>._)).Returns(Task.FromResult(false));
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion);
            A.CallTo(() => _abridorPedidos.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConfirmaRepetidos_YLuegoModificaDeTodosModos_NoVuelveAPreguntarPorLosRepetidos()
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRepetidos, p.ConfirmarRepetidos));
                if (p.AvisaRepetidos == true && p.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("El pedido 930001 ya tenía el producto 45383.", true, null);
                }
                if (!p.CreadoSinPasarValidacion)
                {
                    throw new System.ComponentModel.DataAnnotations.ValidationException("No se permite el descuento.");
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(true));
            var vm = ModificandoElPedido();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO, A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAsync("Pedido no válido", A<string>._)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930001)).MustHaveHappenedOnceExactly(); // sugerencia 1677, segunda parte
        }
    }
}

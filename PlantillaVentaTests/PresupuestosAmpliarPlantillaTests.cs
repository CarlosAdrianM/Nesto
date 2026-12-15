using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Sugerencia 1693 (Marta, 15/12/26): «Ampliar en el pedido» solo enseñaba pedidos. Decisión de Carlos: con «¿Crear como
    /// Presupuesto?» marcada, solo presupuestos (GET …/PedidosPendientesDetalle?…&amp;presupuestos=true); sin marcar, solo pedidos.
    /// Nunca se mezclan: ni por una API anterior que ignore el parámetro, ni cambiando la casilla, ni al grabar.
    /// </summary>
    [TestClass]
    public class PresupuestosAmpliarPlantillaTests
    {
        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;
        private IPedidoVentaService _pedidosVenta;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _pedidosVenta = A.Fake<IPedidoVentaService>();
            A.CallTo(() => _servicio.CargarPedidoParaPlantilla(A<string>._, A<int>._)).Returns(Task.FromResult<PedidoParaPlantillaModel>(null));
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", false)).ReturnsLazily(() => Task.FromResult(new List<PedidoPendientePlantilla> { Pedido(929105) }));
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).ReturnsLazily(() => Task.FromResult(new List<PedidoPendientePlantilla> { Presupuesto(931500), Presupuesto(930200) }));
        }

        private static PedidoPendientePlantilla Pedido(int numero) => new PedidoPendientePlantilla { Numero = numero, Fecha = new DateTime(2026, 12, 1), NumeroLineas = 1, BaseImponible = 10M };
        private static PedidoPendientePlantilla Presupuesto(int numero) => new PedidoPendientePlantilla { Numero = numero, Fecha = new DateTime(2026, 12, 10), NumeroLineas = 2, BaseImponible = 20M, EsPresupuesto = true };

        private PlantillaVentaViewModel CrearViewModel()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, _servicio,
                new WeakReferenceMessenger(), _dialogos, _pedidosVenta, A.Fake<IBorradorPlantillaVentaService>(), A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "15191", contacto = "0", iva = "G21", cifNif = "12345678A" };
            return vm;
        }

        private PlantillaVentaViewModel ListoParaGrabar()
        {
            var vm = CrearViewModel();
            vm.FormaPagoSeleccionada = new FormaPago { formaPago = "RCB" };
            typeof(PlantillaVentaViewModel).GetField("_plazoPagoSeleccionado", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, new PlazosPago { plazoPago = "1/30" });
            vm.Estado.PlazosPago = "1/30";
            vm.formaVentaSeleccionada = 1;
            vm.almacenSeleccionado = new Sede { Codigo = "ALG", Nombre = "Algete" };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { producto = "45383", texto = "TRIPLE GLOW", cantidad = 1, precio = 219.5M, grupo = "COS", iva = "G21" });
            return vm;
        }

        private static List<int> Numeros(PlantillaVentaViewModel vm) => vm.ListaPedidosPendientes.Select(p => p.Numero).ToList();

        #region Lista y URL

        [TestMethod]
        public void ParaAmpliar_Presupuestos_DescartaLosPedidosDeUnaApiAnterior()
        {
            var lista = PedidoPendientePlantilla.ParaAmpliar(new[] { Pedido(929105), Presupuesto(931500), Presupuesto(931500) }, true);

            CollectionAssert.AreEqual(new[] { 931500, 0 }, lista.Select(p => p.Numero).ToList());
            Assert.AreEqual("Presupuesto nuevo", lista.Last().Texto);
        }

        [TestMethod]
        public void ParaAmpliar_Pedidos_LoQueMandeLaApi_AunqueTraigaEsPresupuesto_YEnSuOrden()
        {
            // NestoAPI 26f9d8ed: en la lista de pedidos puede venir un presupuesto con líneas ya en curso con picking; no se oculta
            var lista = PedidoPendientePlantilla.ParaAmpliar(new[] { Pedido(929200), Presupuesto(931500), Pedido(929105) }, false);

            CollectionAssert.AreEqual(new[] { 929200, 931500, 929105, 0 }, lista.Select(p => p.Numero).ToList());
            Assert.AreEqual("Pedido nuevo", lista.Last().Texto);
        }

        [TestMethod]
        public void ParaAmpliar_SinNadaDeLaApi_SoloLaOpcionDeNoAmpliar()
        {
            Assert.AreEqual("Presupuesto nuevo", PedidoPendientePlantilla.ParaAmpliar(null, true).Single().Texto);
            Assert.AreEqual("Pedido nuevo", PedidoPendientePlantilla.ParaAmpliar(null, false).Single().Texto);
        }

        [TestMethod]
        public void UrlPendientes_SinPresupuestos_EsLaDeSiempre_YConEllosLlevaElParametro()
        {
            Assert.AreEqual("PlantillaVentas/PedidosPendientesDetalle?empresa=1&cliente=15191", PlantillaVentaService.UrlPendientes("1  ", "15191 ", false));
            Assert.AreEqual("PlantillaVentas/PedidosPendientesDetalle?empresa=1&cliente=15191&presupuestos=true", PlantillaVentaService.UrlPendientes("1", "15191", true));
        }

        #endregion

        #region La casilla

        [TestMethod]
        public async Task ComprobarPendientes_ConPresupuesto_PidePresupuestosYNoAbreElDialogoDePedidos()
        {
            var vm = CrearViewModel();
            vm.Estado.EsPresupuesto = true; // como si ya viniera marcada

            await vm.ComprobarPendientesAsync();

            CollectionAssert.AreEqual(new[] { 931500, 930200, 0 }, Numeros(vm));
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", false)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task MarcarLaCasilla_EnsenaSoloPresupuestos_QuitaElPedidoElegido_YCambiaLosTextos()
        {
            var vm = CrearViewModel();
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.Cancel)));
            await vm.ComprobarPendientesAsync();
            vm.PedidoPendienteSeleccionado = 929105;
            Assert.AreEqual("Ampliar en el pedido:", vm.TextoAmpliarEn);

            vm.EsPresupuesto = true;
            await vm.RecargarListaParaAmpliarAsync(); // ya pedida: no se repite

            Assert.AreEqual(0, vm.PedidoPendienteSeleccionado, "el pedido elegido no es un presupuesto");
            CollectionAssert.AreEqual(new[] { 931500, 930200, 0 }, Numeros(vm));
            Assert.AreEqual("Presupuesto nuevo", vm.ListaPedidosPendientes.Last().Texto);
            Assert.AreEqual("Ampliar en el presupuesto:", vm.TextoAmpliarEn);
            Assert.AreEqual("No ampliar ningún presupuesto", vm.TextoNoAmpliar);
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).MustHaveHappenedOnceExactly();

            vm.EsPresupuesto = false;

            CollectionAssert.AreEqual(new[] { 929105, 0 }, Numeros(vm));
            Assert.AreEqual("Ampliar en el pedido:", vm.TextoAmpliarEn);
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", false)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public void CambiarLaCasilla_MientrasLlegaLaLista_SoloSePuedeElegirNoAmpliar()
        {
            var pendiente = new TaskCompletionSource<List<PedidoPendientePlantilla>>();
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).Returns(pendiente.Task);
            var vm = CrearViewModel();

            vm.EsPresupuesto = true;

            CollectionAssert.AreEqual(new[] { 0 }, Numeros(vm));
            Assert.IsFalse(vm.TienePedidosPendientes);
            pendiente.SetResult(new List<PedidoPendientePlantilla> { Presupuesto(931500) });
            CollectionAssert.AreEqual(new[] { 931500, 0 }, Numeros(vm));
        }

        [TestMethod]
        public void MandaLaUltimaPeticion_AunqueLaAnteriorLlegueDespues()
        {
            var presupuestos = new TaskCompletionSource<List<PedidoPendientePlantilla>>();
            var pedidos = new TaskCompletionSource<List<PedidoPendientePlantilla>>();
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).Returns(presupuestos.Task);
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", false)).Returns(pedidos.Task);
            var vm = CrearViewModel();

            vm.EsPresupuesto = true;
            vm.EsPresupuesto = false;
            pedidos.SetResult(new List<PedidoPendientePlantilla> { Pedido(929105) });
            presupuestos.SetResult(new List<PedidoPendientePlantilla> { Presupuesto(931500) });

            CollectionAssert.AreEqual(new[] { 929105, 0 }, Numeros(vm));
            Assert.AreEqual("Pedido nuevo", vm.ListaPedidosPendientes.Last().Texto);
        }

        [TestMethod]
        public void LaApiFalla_SeDiceYNoQuedaNadaQueAmpliar()
        {
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).ThrowsAsync(new Exception("sin red"));
            var vm = CrearViewModel();

            vm.EsPresupuesto = true;

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("No se han podido leer los presupuestos"))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.TienePedidosPendientes);
        }

        [TestMethod]
        public async Task SiElElegidoYaNoEstaEnLaLista_SeQuedaEnNuevo()
        {
            var vm = CrearViewModel();
            vm.Estado.EsPresupuesto = true;
            await vm.CargarListaParaAmpliarAsync("1", "15191", true, forzar: true);
            vm.PedidoPendienteSeleccionado = 930200;
            A.CallTo(() => _servicio.CargarListaPendientes("1", "15191", true)).Returns(Task.FromResult(new List<PedidoPendientePlantilla> { Presupuesto(931500) }));

            await vm.CargarListaParaAmpliarAsync("1", "15191", true, forzar: true);

            Assert.AreEqual(0, vm.PedidoPendienteSeleccionado);
        }

        #endregion

        #region Grabar: nunca mezclados

        [TestMethod]
        public void MotivoNoSePuedeAmpliar_PorLaListaOPorLasLineas()
        {
            Assert.IsNull(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(0, true, Pedido(929105), false));
            Assert.IsNull(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(931500, true, Presupuesto(931500), true));
            Assert.IsNull(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(929105, false, null, null), "sin saber nada, como siempre");
            StringAssert.Contains(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(929105, true, Pedido(929105), null), "un presupuesto no se puede añadir a un pedido");
            StringAssert.Contains(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(931500, false, null, true), "un pedido no se puede añadir a un presupuesto");
            StringAssert.Contains(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(931500, false, Pedido(931500), true), "es un presupuesto");
            // El presupuesto con líneas en curso de la lista de pedidos: mandan las líneas (pendientes de pedido = pedido)
            Assert.IsNull(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(931600, false, Presupuesto(931600), null));
            Assert.IsNull(PedidoPendientePlantilla.MotivoNoSePuedeAmpliar(931600, false, Presupuesto(931600), false));
        }

        [TestMethod]
        public async Task Grabar_ErrorClaroDeLaApiAlUnir_SeEnsenaTalCual_SinPreguntarDeTodosModos()
        {
            const string mensaje = "El pedido 929105 no es un presupuesto y no se le pueden añadir líneas de un presupuesto.";
            A.CallTo(() => _pedidosVenta.cargarPedido("1", 929105)).Returns(Task.FromResult(new PedidoVentaDTO
            {
                empresa = "1", numero = 929105, cliente = "15191", Lineas = new List<LineaPedidoVentaDTO>()
            }));
            A.CallTo(() => _servicio.UnirPedidos("1", 929105, A<PedidoVentaDTO>._)).ThrowsAsync(new Exception(mensaje));
            var vm = ListoParaGrabar();
            vm.PedidoPendienteSeleccionado = 929105; // sin nada que diga qué es: decide la API

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains(mensaje))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>.That.Contains("de todos modos"))).MustNotHaveHappened();
            A.CallTo(() => _servicio.UnirPedidos(A<string>._, A<int>._, A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void EsPresupuestoPorLineas()
        {
            Assert.IsFalse(PedidoPendientePlantilla.EsPresupuestoPorLineas(new short[] { -3, 1 }).Value, "con algo pendiente de pedido es pedido");
            Assert.IsTrue(PedidoPendientePlantilla.EsPresupuestoPorLineas(new short[] { -3, -3 }).Value);
            Assert.IsNull(PedidoPendientePlantilla.EsPresupuestoPorLineas(new short[0]));
            Assert.IsNull(PedidoPendientePlantilla.EsPresupuestoPorLineas(null));
        }

        [TestMethod]
        public async Task Grabar_UnPresupuestoSobreUnPedidoElegido_NoSeUne()
        {
            var vm = ListoParaGrabar();
            vm.ListaPedidosPendientes = new List<PedidoPendientePlantilla> { Pedido(929105), PedidoPendientePlantilla.PedidoNuevo() };
            vm.PedidoPendienteSeleccionado = 929105;
            vm.Estado.EsPresupuesto = true; // cambiada sin pasar por la casilla (el caso que la casilla ya no deja)

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("un presupuesto no se puede añadir a un pedido"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.UnirPedidos(A<string>._, A<int>._, A<PedidoVentaDTO>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.CrearPedido(A<PedidoVentaDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Grabar_UnPedidoSobreLoQueEnLaApiEsUnPresupuesto_NoSeUne()
        {
            A.CallTo(() => _pedidosVenta.cargarPedido("1", 931500)).Returns(Task.FromResult(new PedidoVentaDTO
            {
                empresa = "1",
                numero = 931500,
                cliente = "15191",
                Lineas = new List<LineaPedidoVentaDTO> { new LineaPedidoVentaDTO { estado = -3, tipoLinea = 1, fechaEntrega = DateTime.Today } }
            }));
            var vm = ListoParaGrabar();
            vm.PedidoPendienteSeleccionado = 931500; // sin lista (como al restaurar): mandan las líneas leídas de la API

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("un pedido no se puede añadir a un presupuesto"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.UnirPedidos(A<string>._, A<int>._, A<PedidoVentaDTO>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Grabar_UnPresupuestoSobreUnPresupuesto_SeUneConLineasDePresupuesto()
        {
            A.CallTo(() => _pedidosVenta.cargarPedido("1", 931500)).Returns(Task.FromResult(new PedidoVentaDTO
            {
                empresa = "1",
                numero = 931500,
                cliente = "15191",
                Lineas = new List<LineaPedidoVentaDTO> { new LineaPedidoVentaDTO { estado = -3, tipoLinea = 1, fechaEntrega = DateTime.Today } }
            }));
            PedidoVentaDTO mandado = null;
            A.CallTo(() => _servicio.UnirPedidos("1", 931500, A<PedidoVentaDTO>._))
                .Invokes((string e, int n, PedidoVentaDTO p) => mandado = p)
                .Returns(Task.FromResult(new PedidoVentaDTO { empresa = "1", numero = 931500 }));
            var vm = ListoParaGrabar();
            vm.EsPresupuesto = true;
            await vm.RecargarListaParaAmpliarAsync();
            vm.PedidoPendienteSeleccionado = 931500;

            await vm.CrearPedidoAsync();

            A.CallTo(() => _servicio.UnirPedidos("1", 931500, A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(mandado.Lineas.All(l => l.estado == -3));
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void TextosDeLaAmpliacion_HablanDePresupuesto()
        {
            var conflicto = PlantillaVentaViewModel.DetectarConflictoFechasUnion(931500, new[] { new DateTime(2026, 12, 20) }, new[] { new DateTime(2026, 12, 22) }, true);
            StringAssert.Contains(conflicto.Mensaje, "Todas las líneas del presupuesto 931500");
            var deSiempre = PlantillaVentaViewModel.DetectarConflictoFechasUnion(929105, new[] { new DateTime(2026, 12, 20) }, new[] { new DateTime(2026, 12, 22) });
            StringAssert.Contains(deSiempre.Mensaje, "Todas las líneas del pedido 929105");
            Assert.AreEqual("Presupuesto no válido", PlantillaVentaViewModel.TituloNoValido(true));
            Assert.AreEqual("Pedido no válido", PlantillaVentaViewModel.TituloNoValido(false));
        }

        #endregion
    }
}

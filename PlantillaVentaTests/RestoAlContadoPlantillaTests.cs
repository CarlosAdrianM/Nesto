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
    /// Carlos 15/12/26 (gemela de NestoAPI ReglaRestoAlContado): la plantilla manda siempre AvisaRestoAlContado = true al crear el pedido
    /// y al modificar uno existente; ante el 409 RESTO_AL_CONTADO_SIN_ACEPTAR pregunta con el mensaje de la API: Sí → se repite con
    /// AceptaRestoAlContado = true; No → no se graba y la plantilla sigue como estaba (sin borrador automático ni error).
    /// Ampliar un pedido va por UnirPedidos, que la API no comprueba (la cabecera que queda es la del pedido ampliado).
    /// </summary>
    [TestClass]
    public class RestoAlContadoPlantillaTests
    {
        private const string MENSAJE_API = "El pedido va «Por entregas» con los plazos 3/30, que la ficha del cliente solo admite a partir de 301,00 €. ¿Lo acepta?";

        private IPedidoVentaService _pedidosVenta;
        private IPlantillaVentaService _servicio;
        private IServicioDialogos _dialogos;
        private IServicioNavegacion _navegacion;
        private IAbridorPedidos _abridorPedidos;
        private IConfiguracion _configuracion;
        private IBorradorPlantillaVentaService _borradores;

        [TestInitialize]
        public void Setup()
        {
            _pedidosVenta = A.Fake<IPedidoVentaService>();
            _servicio = A.Fake<IPlantillaVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _navegacion = A.Fake<IServicioNavegacion>();
            _abridorPedidos = A.Fake<IAbridorPedidos>();
            _configuracion = A.Fake<IConfiguracion>();
            _borradores = A.Fake<IBorradorPlantillaVentaService>();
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

        private PlantillaVentaViewModel ListoParaGrabar()
        {
            var vm = new PlantillaVentaViewModel(_abridorPedidos, _navegacion, _configuracion, _servicio,
                new WeakReferenceMessenger(), _dialogos, _pedidosVenta, _borradores, A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "2858", contacto = "0", iva = "G21", cifNif = "12345678A" };
            vm.FormaPagoSeleccionada = new FormaPago { formaPago = "RCB" };
            typeof(PlantillaVentaViewModel).GetField("_plazoPagoSeleccionado", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(vm, new PlazosPago { plazoPago = "3/30" });
            vm.Estado.PlazosPago = "3/30";
            vm.formaVentaSeleccionada = 1;
            vm.almacenSeleccionado = new Sede { Codigo = "ALG", Nombre = "Algete" };
            vm.ListaFiltrableProductos.ListaOriginal.Add(new LineaPlantillaVenta { producto = "45383", texto = "TRIPLE GLOW", cantidad = 1, precio = 219.5M, grupo = "COS", iva = "G21" });
            return vm;
        }

        /// <summary>Al crear: lo que viaja en cada POST (Avisa, Acepta) y la última petición para ver que no queda puesto.</summary>
        private List<(bool?, bool?)> LaApiPideAceptarAlCrear(List<PedidoVentaDTO> pedidos = null)
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => _servicio.CrearPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                pedidos?.Add(p);
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw new RestoAlContadoException(MENSAJE_API, true, "3/30", 301M);
                }
                return Task.FromResult(new RespuestaCrearPedidoPlantilla { Numero = "930002" });
            });
            return enviados;
        }

        private List<(bool?, bool?)> LaApiPideAceptarAlModificar()
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => _pedidosVenta.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw new RestoAlContadoException(MENSAJE_API, true, "3/30", 301M);
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            return enviados;
        }

        [TestMethod]
        public async Task Crear_DiceQueSi_RepiteAceptando_UnSoloPedido_YNoQuedaPuesto()
        {
            var pedidos = new List<PedidoVentaDTO>();
            var enviados = LaApiPideAceptarAlCrear(pedidos);
            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).Returns(Task.FromResult(true));
            var vm = ListoParaGrabar();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, MENSAJE_API)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930002)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsNull(pedidos[1].AvisaRestoAlContado);
            Assert.IsNull(pedidos[1].AceptaRestoAlContado);
        }

        [TestMethod]
        public async Task Crear_DiceQueNo_NoGraba_NiBorrador_YLaPlantillaSigueAbierta()
        {
            var enviados = LaApiPideAceptarAlCrear();
            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).Returns(Task.FromResult(false));
            var vm = ListoParaGrabar();

            await vm.CrearPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _borradores.GuardarBorrador(A<BorradorPlantillaVenta>._)).MustNotHaveHappened();
            Assert.AreEqual(1, vm.ListaFiltrableProductos.ListaOriginal.Count, "Lo tecleado sigue en la plantilla");
        }

        [TestMethod]
        public async Task Crear_AceptaYLuegoCreaDeTodosModos_NoVuelveAPreguntar_NiCreaDos()
        {
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => _servicio.CrearPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw new RestoAlContadoException(MENSAJE_API, true);
                }
                if (!p.CreadoSinPasarValidacion)
                {
                    throw new System.ComponentModel.DataAnnotations.ValidationException("No se permite el descuento.");
                }
                return Task.FromResult(new RespuestaCrearPedidoPlantilla { Numero = "930002" });
            });
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(true));
            var vm = ListoParaGrabar();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930002)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Crear_NoConfirmable_SuMensajeTalCual_SinBorrador()
        {
            A.CallTo(() => _servicio.CrearPedido(A<PedidoVentaDTO>._)).ThrowsAsync(new RestoAlContadoException(MENSAJE_API, false));
            var vm = ListoParaGrabar();

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(MENSAJE_API)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _borradores.GuardarBorrador(A<BorradorPlantillaVenta>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ModificarUnPedidoExistente_DiceQueSi_RepiteAceptando()
        {
            var enviados = LaApiPideAceptarAlModificar();
            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).Returns(Task.FromResult(true));
            var vm = ListoParaGrabar();
            vm.NumeroPedidoEnEdicion = 930001;

            await vm.CrearPedidoAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, MENSAJE_API)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => _abridorPedidos.AbrirRecienGrabado("1", 930001)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ModificarUnPedidoExistente_DiceQueNo_NoGraba_YSigueEditandolo()
        {
            var enviados = LaApiPideAceptarAlModificar();
            A.CallTo(() => _dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).Returns(Task.FromResult(false));
            var vm = ListoParaGrabar();
            vm.NumeroPedidoEnEdicion = 930001;

            await vm.CrearPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            Assert.AreEqual(930001, vm.NumeroPedidoEnEdicion);
            A.CallTo(() => _navegacion.CerrarVistaActiva(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }
    }
}

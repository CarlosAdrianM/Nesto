using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Novedad 1674: al entrar en «Pedidos» se abre el último pedido recordado (UltNumPedidoVta de la empresa por defecto). Si ese pedido
    /// se traspasó a la empresa espejo, salía «No se ha podido recuperar el pedido 933015… NotFound» cada vez. Ahora se busca en la otra
    /// empresa de la pareja 1 ↔ 3 y, si no está en ninguna, la pantalla se abre sin pedido y sin error. En el caso normal, una llamada.
    /// </summary>
    [TestClass]
    public class PedidoRecordadoOtraEmpresaTests
    {
        private const int NUMERO = 933015;

        private IPedidoVentaService _servicio;
        private IServicioDialogos _dialogos;
        private IMessenger _messenger;

        [TestInitialize]
        public void Preparar()
        {
            _servicio = A.Fake<IPedidoVentaService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _messenger = new WeakReferenceMessenger();
        }

        private DetallePedidoViewModel Detalle()
            => new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), _servicio, _messenger, _dialogos,
                A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());

        private static PedidoVentaDTO Pedido(string empresa)
            => new PedidoVentaDTO { empresa = empresa, numero = NUMERO, cliente = "15191", contacto = "0", Lineas = new List<LineaPedidoVentaDTO>() };

        private static ResumenPedido Recordado(string empresa = "1") => new ResumenPedido { empresa = empresa, numero = NUMERO, EsPedidoRecordado = true };

        private void NoEstaEn(string empresa)
            => A.CallTo(() => _servicio.cargarPedidoSiExiste(empresa, NUMERO)).Returns(Task.FromResult<PedidoVentaDTO>(null));

        [TestMethod]
        public void EmpresaDeLaPareja_1Y3_ConYSinRelleno()
        {
            Assert.AreEqual("3", Constantes.Empresas.EmpresaDeLaPareja("1"));
            Assert.AreEqual("3", Constantes.Empresas.EmpresaDeLaPareja("1  "));
            Assert.AreEqual("1", Constantes.Empresas.EmpresaDeLaPareja("3"));
            Assert.AreEqual("1", Constantes.Empresas.EmpresaDeLaPareja("3  "));
            Assert.IsNull(Constantes.Empresas.EmpresaDeLaPareja("2"));
            Assert.IsNull(Constantes.Empresas.EmpresaDeLaPareja(null));
        }

        [TestMethod]
        public async Task CargarPedidoPorDefecto_MarcaElResumenComoRecordado()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1");
            A.CallTo(() => configuracion.leerParametro("1", "UltNumPedidoVta")).Returns(NUMERO.ToString());
            var lista = new ListaPedidosVentaViewModel(configuracion, _servicio, _messenger, _dialogos, A.Fake<IServicioNavegacion>());

            ResumenPedido resumen = await lista.cargarPedidoPorDefecto();

            Assert.IsTrue(resumen.EsPedidoRecordado);
            Assert.AreEqual(NUMERO, resumen.numero);
        }

        [TestMethod]
        public async Task EstaEnSuEmpresa_UnaSolaLlamadaYSinMirarLaOtra()
        {
            A.CallTo(() => _servicio.cargarPedidoSiExiste("1", NUMERO)).Returns(Pedido("1"));
            DetallePedidoViewModel vm = Detalle();

            bool cargado = await vm.CargarPedidoAsync(Recordado(), null);

            Assert.IsTrue(cargado);
            Assert.AreEqual(NUMERO, vm.pedido.numero);
            A.CallTo(() => _servicio.cargarPedidoSiExiste(A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.cargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task TraspasadoALaEspejo_SeAbreEnLaEmpresa3SinError()
        {
            NoEstaEn("1");
            A.CallTo(() => _servicio.cargarPedidoSiExiste("3", NUMERO)).Returns(Pedido("3  "));
            DetallePedidoViewModel vm = Detalle();
            ResumenPedido resumen = Recordado();

            bool cargado = await vm.CargarPedidoAsync(resumen, null);

            Assert.IsTrue(cargado);
            Assert.AreEqual("3  ", vm.pedido.empresa);
            Assert.AreEqual("3  ", resumen.empresa, "la lista se queda con la empresa de verdad del pedido");
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task EmpresaPorDefecto3_YElPedidoEstaEnLa1_TambienLoEncuentra()
        {
            NoEstaEn("3");
            A.CallTo(() => _servicio.cargarPedidoSiExiste("1", NUMERO)).Returns(Pedido("1"));
            DetallePedidoViewModel vm = Detalle();

            Assert.IsTrue(await vm.CargarPedidoAsync(Recordado("3"), null));
            Assert.AreEqual("1", vm.pedido.empresa);
        }

        [TestMethod]
        public async Task NoEstaEnNinguna_SinErrorYLaListaQuitaLaSeleccion()
        {
            NoEstaEn("1");
            NoEstaEn("3");
            var lista = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), _servicio, _messenger, _dialogos, A.Fake<IServicioNavegacion>());
            ResumenPedido resumen = Recordado();
            lista.ListaPedidos.ElementoSeleccionado = resumen;
            DetallePedidoViewModel vm = Detalle();

            bool cargado = await vm.CargarPedidoAsync(resumen, null);

            Assert.IsFalse(cargado);
            Assert.IsNull(vm.pedido);
            Assert.IsNull(lista.ListaPedidos.ElementoSeleccionado, "como si no hubiera pedido recordado");
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void NoEncontrado_OtraListaConOtroPedidoElegido_NoSeToca()
        {
            var lista = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), _servicio, _messenger, _dialogos, A.Fake<IServicioNavegacion>());
            var otro = new ResumenPedido { empresa = "1", numero = NUMERO };
            lista.ListaPedidos.ElementoSeleccionado = otro;

            _messenger.Send(new PedidoRecordadoNoEncontradoMensaje(Recordado()));

            Assert.AreSame(otro, lista.ListaPedidos.ElementoSeleccionado);
        }

        [TestMethod]
        public async Task OtroError_SeSigueEnsenando()
        {
            A.CallTo(() => _servicio.cargarPedidoSiExiste("1", NUMERO)).Throws(new Exception("Error al cargar el pedido 933015: InternalServerError"));
            DetallePedidoViewModel vm = Detalle();

            bool cargado = await vm.CargarPedidoAsync(Recordado(), null);

            Assert.IsFalse(cargado);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("InternalServerError"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.cargarPedidoSiExiste("3", A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ElAvisoSoloValeParaLaPrimeraCarga()
        {
            A.CallTo(() => _servicio.cargarPedidoSiExiste("1", NUMERO)).Returns(Pedido("1"));
            A.CallTo(() => _servicio.cargarPedido("1", NUMERO)).Returns(Pedido("1"));
            DetallePedidoViewModel vm = Detalle();
            ResumenPedido resumen = Recordado();

            await vm.CargarPedidoAsync(resumen, null);
            await vm.CargarPedidoAsync(resumen, null);

            Assert.IsFalse(resumen.EsPedidoRecordado);
            A.CallTo(() => _servicio.cargarPedido("1", NUMERO)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task PedidoNoRecordado_ComoSiempre_El404SeEnsena()
        {
            A.CallTo(() => _servicio.cargarPedido("1", NUMERO)).Throws(new Exception("No se ha podido recuperar el pedido 933015. Código de estado: NotFound"));
            DetallePedidoViewModel vm = Detalle();

            await vm.CargarPedidoAsync(new ResumenPedido { empresa = "1", numero = NUMERO }, null);

            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.cargarPedidoSiExiste(A<string>._, A<int>._)).MustNotHaveHappened();
        }
    }
}

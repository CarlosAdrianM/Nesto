using ControlesUsuario.Models;
using ControlesUsuario.Services;
using ControlesUsuario.ViewModels;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Carlos 28/12/26: en Cajas se eligió una ficha anulada por teclear mal el número. Con PermitirClientesNulos = False el selector no
    /// deja elegirla y lo dice; por defecto (True), todo como siempre.
    /// </summary>
    [TestClass]
    public class SelectorClienteNulosTests
    {
        private const string ANULADO = "90001";
        private const string VIVO = "90002";
        private ISelectorClienteService servicio;

        [TestInitialize]
        public void Preparar()
        {
            servicio = A.Fake<ISelectorClienteService>();
            A.CallTo(() => servicio.CargarCliente("1", ANULADO, A<string>._)).ReturnsLazily(() => Task.FromResult(Cliente(ANULADO, -1)));
            A.CallTo(() => servicio.CargarCliente("1", VIVO, A<string>._)).ReturnsLazily(() => Task.FromResult(Cliente(VIVO, 0)));
        }

        private static ClienteDTO Cliente(string numero, int estado) =>
            new ClienteDTO { empresa = "1", cliente = numero, contacto = "0", nombre = "CENTRO", estado = estado };

        private SelectorClienteViewModel Crear(bool permitir) =>
            new SelectorClienteViewModel(A.Fake<IConfiguracion>(), servicio) { PermitirClientesNulos = permitir };

        private static string Elegido(SelectorClienteViewModel vm) => (vm.listaClientes.ElementoSeleccionado as ClienteDTO)?.cliente;

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            Assert.IsNull(error, error?.ToString());
        }

        [TestMethod]
        public void PorDefecto_ElAnuladoSeEligeComoSiempre()
        {
            Assert.AreEqual(true, SelectorCliente.PermitirClientesNulosProperty.DefaultMetadata.DefaultValue);
            var vm = new SelectorClienteViewModel(A.Fake<IConfiguracion>(), servicio);

            vm.cargarCliente("1", ANULADO, null);

            Assert.AreEqual(ANULADO, Elegido(vm));
            Assert.IsFalse(vm.HayClienteNuloRechazado);
        }

        [TestMethod]
        public void ConFalse_ElAnuladoNoSeElige_YSeDice()
        {
            var vm = Crear(false);

            vm.cargarCliente("1", ANULADO, null);

            Assert.IsNull(Elegido(vm));
            StringAssert.StartsWith(vm.TextoClienteNuloRechazado, "El cliente 90001, contacto 0 (CENTRO), está anulado");
            Assert.IsFalse(vm.cargando);
        }

        [TestMethod]
        public void ConFalse_ElAnuladoQuitaElQueHabia_YElSiguienteQuitaElMensaje()
        {
            var vm = Crear(false);
            vm.cargarCliente("1", VIVO, null);
            Assert.AreEqual(VIVO, Elegido(vm));

            vm.cargarCliente("1", ANULADO, null);
            Assert.IsNull(Elegido(vm), "no se puede quedar el anterior con el mensaje de otro");

            vm.cargarCliente("1", VIVO, null);
            Assert.AreEqual(VIVO, Elegido(vm));
            Assert.IsFalse(vm.HayClienteNuloRechazado);
        }

        [TestMethod]
        public void ConFalse_SiYaSeHaBuscadoOtro_ElAnuladoQueLlegaTardeNoLoQuita()
        {
            var tarda = new TaskCompletionSource<ClienteDTO>();
            A.CallTo(() => servicio.CargarCliente("1", ANULADO, A<string>._)).Returns(tarda.Task);
            var vm = Crear(false);

            vm.cargarCliente("1", ANULADO, null);
            vm.cargarCliente("1", VIVO, null);
            tarda.SetResult(Cliente(ANULADO, -1));

            Assert.AreEqual(VIVO, Elegido(vm));
            Assert.IsFalse(vm.HayClienteNuloRechazado);
        }

        [TestMethod]
        public void ConFalse_EnLaBusquedaPorTexto_LosAnuladosNoSalen()
        {
            A.CallTo(() => servicio.CargarCliente("1", "centro", A<string>._)).Returns(Task.FromResult((ClienteDTO)null));
            A.CallTo(() => servicio.BuscarClientes("1", A<string>._, "centro")).ReturnsLazily(() => Task.FromResult(
                new ObservableCollection<ClienteDTO> { Cliente(ANULADO, -1), Cliente(VIVO, 0), Cliente("90003", 9) }));
            var vm = Crear(false);

            vm.cargarCliente("1", "centro", null);

            CollectionAssert.AreEqual(new[] { VIVO, "90003" }, vm.listaClientes.Lista.Cast<ClienteDTO>().Select(c => c.cliente).ToArray());
        }

        [TestMethod]
        public void ConFalse_SiLaBusquedaSoloTraeUnAnulado_NoSeEligeSolo()
        {
            A.CallTo(() => servicio.CargarCliente("1", "centro", A<string>._)).Returns(Task.FromResult((ClienteDTO)null));
            A.CallTo(() => servicio.BuscarClientes("1", A<string>._, "centro")).ReturnsLazily(() => Task.FromResult(
                new ObservableCollection<ClienteDTO> { Cliente(ANULADO, -1) }));
            var vm = Crear(false);

            vm.cargarCliente("1", "centro", null);

            Assert.IsNull(Elegido(vm));
            Assert.IsTrue(vm.HayClienteNuloRechazado);
        }

        [TestMethod]
        public void ElControl_PasaLaPropiedadAlViewModel_YNoDejaPuestoElAnuladoQueTraiaLaPantalla()
        {
            EnSta(() =>
            {
                var vm = new SelectorClienteViewModel(A.Fake<IConfiguracion>(), servicio);
                var sut = new SelectorCliente(vm, A.Fake<IServicioNavegacion>());
                Assert.IsTrue(vm.PermitirClientesNulos);
                sut.PermitirClientesNulos = false;
                Assert.IsFalse(vm.PermitirClientesNulos);

                sut.Cliente = ANULADO;
                vm.cargarCliente("1", ANULADO, null);

                Assert.IsNull(sut.Cliente);
                Assert.IsNull(sut.ClienteCompleto);
                Assert.IsTrue(vm.HayClienteNuloRechazado);
            });
        }
    }
}

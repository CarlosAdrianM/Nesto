using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using ControlesUsuario.ViewModels;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Models.Nesto.Models;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Sugerencia 1538 (01/12/26): en el pedido nuevo se buscó un teléfono (631932693) de una clienta que aún no existía; la API contestó
    /// 404 y una lista vacía, y la pantalla se quedó con el número y una «píldora», sin decir nada. Ahora: mensaje, fuera la píldora,
    /// indicador mientras busca y, donde la pantalla lo ofrece, «Dar de alta un cliente nuevo» que deja elegido al cliente creado.
    /// </summary>
    [TestClass]
    public class SelectorClienteSinResultadosTests
    {
        private const string EMPRESA = "1";
        private const string TELEFONO = "631932693";

        private ISelectorClienteService servicio;
        private IServicioNavegacion navegacion;
        private IMessenger messenger;

        [TestInitialize]
        public void Preparar()
        {
            servicio = A.Fake<ISelectorClienteService>();
            A.CallTo(() => servicio.CargarCliente(EMPRESA, A<string>._, A<string>._)).Returns(Task.FromResult((ClienteDTO)null));
            navegacion = A.Fake<IServicioNavegacion>();
            messenger = new WeakReferenceMessenger();
        }

        private SelectorClienteViewModel Crear()
        {
            var vm = new SelectorClienteViewModel(A.Fake<IConfiguracion>(), servicio, navegacion, messenger);
            // Lo que hace SelectorCliente.xaml.cs: cuando la barra pide datos, se busca lo tecleado
            vm.listaClientes.HayQueCargarDatos += () => vm.cargarCliente(EMPRESA, vm.listaClientes.Filtro, null);
            return vm;
        }

        /// <summary>Lo que hace la BarraFiltro al pulsar Enter.</summary>
        private static void Enter(SelectorClienteViewModel vm, string texto)
        {
            if (vm.listaClientes.Filtro != texto)
            {
                vm.listaClientes.Filtro = texto;
            }
            vm.listaClientes.FijarFiltroCommand.Execute(texto);
        }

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
        public void SinResultados_LoDice_QuitaLaPildora_YMientrasBuscaLoIndica()
        {
            EnSta(() =>
            {
                // Como en producción: la búsqueda tarda (la píldora se pone mientras tanto)
                var busqueda = new TaskCompletionSource<ObservableCollection<ClienteDTO>>();
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, TELEFONO)).Returns(busqueda.Task);
                var vm = Crear();

                Enter(vm, TELEFONO);

                Assert.IsTrue(vm.cargando, "mientras busca, el indicador");
                Assert.AreEqual(1, vm.listaClientes.FiltrosPuestos.Count, "la barra pone la píldora al pulsar Enter");
                Assert.IsFalse(vm.HayNoEncontrado);

                busqueda.SetResult(new ObservableCollection<ClienteDTO>());

                Assert.IsFalse(vm.cargando);
                Assert.IsTrue(vm.HayNoEncontrado);
                Assert.AreEqual("No se ha encontrado ningún cliente con «631932693».", vm.TextoNoEncontrado);
                Assert.AreEqual(0, vm.listaClientes.FiltrosPuestos.Count, "sin cliente, la píldora no se queda como si hubiera elegido algo");
                Assert.IsNull(vm.listaClientes.ElementoSeleccionado);
            });
        }

        [TestMethod]
        public void ConResultados_NoHayMensaje()
        {
            EnSta(() =>
            {
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, "peluqueria"))
                    .Returns(new ObservableCollection<ClienteDTO>
                    {
                        new ClienteDTO { empresa = EMPRESA, cliente = "1", contacto = "0", nombre = "PELUQUERIA UNO" },
                        new ClienteDTO { empresa = EMPRESA, cliente = "2", contacto = "0", nombre = "PELUQUERIA DOS" }
                    });
                var vm = Crear();
                Enter(vm, "peluqueria");
                Assert.IsFalse(vm.HayNoEncontrado);
                Assert.AreEqual(2, vm.listaClientes.Lista.Count);
            });
        }

        [TestMethod]
        public void UnaBusquedaNueva_QuitaElMensajeAnterior()
        {
            EnSta(() =>
            {
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, TELEFONO)).Returns(new ObservableCollection<ClienteDTO>());
                A.CallTo(() => servicio.CargarCliente(EMPRESA, "15191", A<string>._))
                    .Returns(new ClienteDTO { empresa = EMPRESA, cliente = "15191", contacto = "0", nombre = "PELUQUERÍA" });
                var vm = Crear();
                Enter(vm, TELEFONO);
                Assert.IsTrue(vm.HayNoEncontrado);

                Enter(vm, "15191");

                Assert.IsFalse(vm.HayNoEncontrado);
                Assert.AreEqual("15191", (vm.listaClientes.ElementoSeleccionado as ClienteDTO)?.cliente);
            });
        }

        [TestMethod]
        public void ElAlta_SoloSeOfreceDondeLaPantallaLaOfrece()
        {
            EnSta(() =>
            {
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, TELEFONO)).Returns(new ObservableCollection<ClienteDTO>());
                var vm = Crear();
                Enter(vm, TELEFONO);
                Assert.IsTrue(vm.HayNoEncontrado);
                Assert.IsFalse(vm.PuedeDarDeAlta, "por defecto, solo el mensaje");
                Assert.IsFalse(vm.DarDeAltaClienteCommand.CanExecute(null));

                vm.OfrecerAltaCliente = true;
                Assert.IsTrue(vm.PuedeDarDeAlta);
                Assert.IsTrue(vm.DarDeAltaClienteCommand.CanExecute(null));
            });
        }

        [TestMethod]
        public void DarDeAlta_AbreCrearClienteConElTelefono_YAlCrearloQuedaElegido()
        {
            EnSta(() =>
            {
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, TELEFONO)).Returns(new ObservableCollection<ClienteDTO>());
                var vm = Crear();
                vm.OfrecerAltaCliente = true;
                (string empresa, string cliente, string contacto) elegido = default;
                int veces = 0;
                vm.ClienteDadoDeAlta += (e, c, ct) => { elegido = (e, c, ct); veces++; };
                ParametrosNavegacion parametros = null;
                A.CallTo(() => navegacion.RequestNavigate("MainRegion", "CrearClienteView", A<ParametrosNavegacion>._))
                    .Invokes((string r, string v, ParametrosNavegacion p) => parametros = p);
                Enter(vm, TELEFONO);

                vm.DarDeAltaClienteCommand.Execute(null);
                vm.DarDeAltaClienteCommand.Execute(null); // doble clic: misma pestaña, no se registra dos veces

                Assert.IsNotNull(parametros);
                Assert.AreEqual(TELEFONO, parametros.GetValue<object>(AltaClienteDesdeBusqueda.PARAMETRO_TELEFONO));
                Assert.IsTrue(vm.EsperandoAlta);

                messenger.Send(new ClienteCreadoMensaje(new Clientes { Empresa = "1  ", Nº_Cliente = "32690     ", Contacto = "0  " }));

                Assert.AreEqual(1, veces);
                Assert.AreEqual(("1", "32690", "0"), elegido);
                Assert.IsFalse(vm.EsperandoAlta);
                Assert.IsFalse(vm.HayNoEncontrado);

                messenger.Send(new ClienteCreadoMensaje(new Clientes { Empresa = "1", Nº_Cliente = "40000", Contacto = "0" }));
                Assert.AreEqual(1, veces, "después ya no escucha (una modificación de otro cliente no le afecta)");
            });
        }

        [TestMethod]
        public void SinPedirElAlta_UnClienteCreadoNoSeElige()
        {
            EnSta(() =>
            {
                var vm = Crear();
                int veces = 0;
                vm.ClienteDadoDeAlta += (e, c, ct) => veces++;
                vm.OnClienteCreado(new Clientes { Empresa = "1", Nº_Cliente = "32690", Contacto = "0" });
                messenger.Send(new ClienteCreadoMensaje(new Clientes { Empresa = "1", Nº_Cliente = "32690", Contacto = "0" }));
                Assert.AreEqual(0, veces);
            });
        }

        [TestMethod]
        public void SiSeEligeOtroClienteMientrasTanto_DejaDeEsperarElAlta()
        {
            EnSta(() =>
            {
                A.CallTo(() => servicio.BuscarClientes(EMPRESA, A<string>._, TELEFONO)).Returns(new ObservableCollection<ClienteDTO>());
                var vm = Crear();
                vm.OfrecerAltaCliente = true;
                Enter(vm, TELEFONO);
                vm.DarDeAltaClienteCommand.Execute(null);
                Assert.IsTrue(vm.EsperandoAlta);

                vm.listaClientes.ElementoSeleccionado = new ClienteDTO { empresa = EMPRESA, cliente = "15191", contacto = "0" };

                Assert.IsFalse(vm.EsperandoAlta);
            });
        }

        [DataTestMethod]
        [DataRow("631932693", "631932693", null, null)]
        [DataRow(" 631 93 26 93 ", "631932693", null, null)]
        [DataRow("+34 631-932-693", "631932693", null, null)]
        [DataRow("ana@peluqueria.es", null, "ana@peluqueria.es", null)]
        [DataRow("Peluquería Ana", null, null, "Peluquería Ana")]
        [DataRow("15191", null, null, null)]
        [DataRow("", null, null, null)]
        public void AltaDesdeBusqueda_ClasificaLoEscrito(string texto, string telefono, string correo, string nombre)
        {
            var (t, c, n) = AltaClienteDesdeBusqueda.Clasificar(texto);
            Assert.AreEqual(telefono, t);
            Assert.AreEqual(correo, c);
            Assert.AreEqual(nombre, n);
        }
    }
}

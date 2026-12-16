using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PlantillaVenta;
using System;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): al elegir el cliente, si su NIF no está en el censo de la
    /// AEAT, la plantilla avisa (sin bloquear) de que el pedido quedará retenido. Una vez por cliente; API anterior o error: nada.
    /// </summary>
    [TestClass]
    public class AvisoNifClientePlantillaTests
    {
        private const string TEXTO = "El NIF «12345678A» del cliente 42197 no está en el censo de la AEAT: sus pedidos se guardarán, pero quedarán RETENIDOS.";

        private static (PlantillaVentaViewModel vm, IServicioEstadoNifCliente servicio) CrearViewModel(EstadoNifClienteDTO estado, string cliente = "42197")
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, A.Fake<IPlantillaVentaService>(),
                new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IPedidoVentaService>(), A.Fake<IBorradorPlantillaVentaService>(),
                A.Fake<IServicioAutenticacion>());
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = cliente, contacto = "0", iva = "G21" };
            IServicioEstadoNifCliente servicio = A.Fake<IServicioEstadoNifCliente>();
            A.CallTo(() => servicio.Leer(A<string>._)).Returns(Task.FromResult(estado));
            vm.ServicioEstadoNifCliente = servicio;
            return (vm, servicio);
        }

        [TestMethod]
        public async Task NifIncorrecto_SeAvisa_YSePreguntaUnaVez()
        {
            var (vm, servicio) = CrearViewModel(new EstadoNifClienteDTO { Estado = "Incorrecto", RetienePedidos = true, Texto = TEXTO });

            await vm.CargarAvisoNifClienteAsync();
            await vm.CargarAvisoNifClienteAsync();

            Assert.IsTrue(vm.HayAvisoNifCliente);
            Assert.AreEqual(TEXTO, vm.AvisoNifCliente);
            A.CallTo(() => servicio.Leer("42197")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task NifCorrecto_ApiAnteriorOFallo_NoSeAvisa()
        {
            var (correcto, _) = CrearViewModel(new EstadoNifClienteDTO { Estado = "Correcto" });
            var (sinApi, _) = CrearViewModel(null);
            var (falla, servicioQueFalla) = CrearViewModel(null);
            A.CallTo(() => servicioQueFalla.Leer(A<string>._)).Throws(new InvalidOperationException("caída"));

            await correcto.CargarAvisoNifClienteAsync();
            await sinApi.CargarAvisoNifClienteAsync();
            await falla.CargarAvisoNifClienteAsync();

            Assert.IsFalse(correcto.HayAvisoNifCliente);
            Assert.IsFalse(sinApi.HayAvisoNifCliente);
            Assert.IsFalse(falla.HayAvisoNifCliente);
        }

        [TestMethod]
        public async Task OtroCliente_SeQuitaElAvisoDelAnterior()
        {
            var (vm, servicio) = CrearViewModel(new EstadoNifClienteDTO { Estado = "Incorrecto", RetienePedidos = true, Texto = TEXTO });
            await vm.CargarAvisoNifClienteAsync();
            A.CallTo(() => servicio.Leer("15000")).Returns(Task.FromResult(new EstadoNifClienteDTO { Estado = "Correcto" }));

            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "15000", contacto = "0" };
            await vm.CargarAvisoNifClienteAsync();

            Assert.IsFalse(vm.HayAvisoNifCliente);
        }

        [TestMethod]
        public void Regla_SoloConElNifIncorrectoYTexto()
        {
            Assert.IsNull(ReglasAvisoNifCliente.TextoAviso(null));
            Assert.IsNull(ReglasAvisoNifCliente.TextoAviso(new EstadoNifClienteDTO { Estado = "Correcto", Texto = "x" }));
            Assert.IsNull(ReglasAvisoNifCliente.TextoAviso(new EstadoNifClienteDTO { Estado = "Incorrecto" }));
            Assert.AreEqual("x", ReglasAvisoNifCliente.TextoAviso(new EstadoNifClienteDTO { Estado = "Incorrecto", Texto = " x " }));
            Assert.AreEqual("x", ReglasAvisoNifCliente.TextoAviso(new EstadoNifClienteDTO { Estado = "Incorrecto", RetienePedidos = false, Texto = "x" }), "apagado: avisa igual");
        }

        [TestMethod]
        public void AvisoDelGuardado_RetenidoPorElNif_SeEnsena()
        {
            string titulo = null, mensaje = null;
            AvisoPedidoModel.MostrarCursosVendidosAMano(new[] { new AvisoPedidoModel { Tipo = AvisoPedidoModel.TIPO_PEDIDO_RETENIDO_NIF, Mensaje = "Queda RETENIDO" } },
                (t, m) => { titulo = t; mensaje = m; });

            Assert.AreEqual(AvisoPedidoModel.TITULO_PEDIDO_RETENIDO_NIF, titulo);
            Assert.AreEqual("Queda RETENIDO", mensaje);
        }
    }
}

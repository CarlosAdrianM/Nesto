using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.CanalesExternos;
using Nesto.Modulos.CanalesExternos.Interfaces;
using Nesto.Modulos.CanalesExternos.ViewModels;
using Nesto.Modulos.PedidoVenta;

namespace CanalesExternosTests
{
    /// <summary>
    /// Nesto#374: al volver de un pedido abierto con doble clic, la vista se re-engancha a la
    /// región y el Loaded reasignaba el canal, lo que reseteaba a Miravia y relanzaba la descarga
    /// completa (lentísima en Amazon). El setter de CanalSeleccionado solo debe avisar cuando el
    /// canal cambia de verdad.
    /// </summary>
    [TestClass]
    public class CanalesExternosPedidosViewModelTests
    {
        private static CanalesExternosPedidosViewModel CrearViewModel(IAbridorPedidos abridorPedidos = null)
        {
            return new CanalesExternosPedidosViewModel(
                A.Fake<IConfiguracion>(),
                A.Fake<IServicioDialogos>(),
                A.Fake<IPedidoVentaService>(),
                abridorPedidos ?? A.Fake<IAbridorPedidos>(),
                A.Fake<IFacturasAmazonService>(),
                A.Fake<IClientesPorTelefonoService>());
        }

        [TestMethod]
        public void CanalSeleccionado_CambiaDeCanal_DisparaLaRecarga()
        {
            var vm = CrearViewModel();
            int avisos = 0;
            vm.CanalSeleccionadoHaCambiado += (s, e) => avisos++;
            var canal = A.Fake<ICanalExternoPedidos>();

            vm.CanalSeleccionado = canal;

            Assert.AreEqual(1, avisos);
            A.CallTo(() => canal.GetAllPedidosAsync(A<System.DateTime>._, A<int>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CanalSeleccionado_MismoCanal_NoRelanzaLaDescarga()
        {
            // Reasignar el mismo canal (Loaded al volver de un pedido, re-binding del combo...)
            // no debe volver a descargar los pedidos del canal.
            var vm = CrearViewModel();
            var canal = A.Fake<ICanalExternoPedidos>();
            vm.CanalSeleccionado = canal;
            int avisos = 0;
            vm.CanalSeleccionadoHaCambiado += (s, e) => avisos++;

            vm.CanalSeleccionado = canal;

            Assert.AreEqual(0, avisos, "Mismo canal: no debe avisar");
            A.CallTo(() => canal.GetAllPedidosAsync(A<System.DateTime>._, A<int>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Factory_ElPrimerCanalEsMiravia_QueEsElQueSeCargaAlAbrir()
        {
            // El Loaded de la vista inicializa con Factory.First(): documentamos que es Miravia
            // (canal rápido); si algún día se reordena, que sea a conciencia.
            var vm = CrearViewModel();

            Assert.AreEqual("Miravia", System.Linq.Enumerable.First(vm.Factory).Key);
        }

        [TestMethod]
        public void AbrirPedidoNesto_AbreElPedidoAsignadoConElAbridorDePedidos()
        {
            // Nesto#490 (4C.5, tramo 3a): antes, PedidoVentaViewModel.CargarPedido con el IUnityContainer
            var abridor = A.Fake<IAbridorPedidos>();
            var vm = CrearViewModel(abridor);
            var pedidoExterno = new PedidoCanalExterno
            {
                PedidoNestoId = 987654,
                Pedido = new Nesto.Models.PedidoVentaDTO { empresa = "3" }
            };

            Assert.IsTrue(vm.AbrirPedidoNestoCommand.CanExecute(pedidoExterno));
            vm.AbrirPedidoNestoCommand.Execute(pedidoExterno);

            A.CallTo(() => abridor.Abrir("3", 987654)).MustHaveHappenedOnceExactly();
        }

        // Novedad 1673 (Carlos 21/12/26): el pedido OLQKFLPZS de la tienda se importó dos veces (933080 y 933097) con el mismo cobro.

        private static PedidoCanalExterno PedidoDeLaLista(int pedidoNestoId)
        {
            var pedido = new Nesto.Models.PedidoVentaDTO { empresa = "1" };
            pedido.Lineas.Add(new Nesto.Models.LineaPedidoVentaDTO { Producto = "17404", Cantidad = 1 });
            return new PedidoCanalExterno
            {
                PedidoCanalId = "OLQKFLPZS",
                PedidoNestoId = pedidoNestoId,
                Nombre = "MARÍA LÓPEZ",
                Direccion = "CALLE MAYOR 1",
                TelefonoMovil = "600000000",
                Pedido = pedido
            };
        }

        [TestMethod]
        public void CrearPedido_YaEstaEnNesto_NoLlamaALaApiYLoDice()
        {
            var dialogos = A.Fake<IServicioDialogos>();
            var servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedidoSiExiste("1", 933080)).Returns(new Nesto.Models.PedidoVentaDTO { empresa = "1", numero = 933080 });
            var vm = new CanalesExternosPedidosViewModel(A.Fake<IConfiguracion>(), dialogos, servicio, A.Fake<IAbridorPedidos>(),
                A.Fake<IFacturasAmazonService>(), A.Fake<IClientesPorTelefonoService>());

            vm.CrearPedidoCommand.Execute(PedidoDeLaLista(933080));

            A.CallTo(() => servicio.CrearPedido(A<Nesto.Models.PedidoVentaDTO>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError("El pedido OLQKFLPZS ya está en Nesto: es el pedido 933080. No se crea otra vez. " +
                "Si aquel pedido está mal, corríjalo o bórrelo y vuelva a cargar la lista.")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void CrearPedido_ElDeNestoSeBorro_SeCrea()
        {
            // En Amazon el número viene del SellerOrderId, que no se entera de que el pedido de Nesto se borró
            var servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarPedidoSiExiste("1", 933080)).Returns((Nesto.Models.PedidoVentaDTO)null);
            var vm = new CanalesExternosPedidosViewModel(A.Fake<IConfiguracion>(), A.Fake<IServicioDialogos>(), servicio, A.Fake<IAbridorPedidos>(),
                A.Fake<IFacturasAmazonService>(), A.Fake<IClientesPorTelefonoService>());

            vm.CrearPedidoCommand.Execute(PedidoDeLaLista(933080));

            A.CallTo(() => servicio.CrearPedido(A<Nesto.Models.PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
        }

        // Carlos 30/12/26: el cliente ya tiene hoy un envío etiquetado; se dice con el resultado y no se pregunta nada
        [TestMethod]
        public void TextoEnvioTramitadoHoy_ElDeLosAvisosDelAlta_OVacio()
        {
            var pedido = new Nesto.Models.PedidoVentaDTO();
            Assert.AreEqual("", CanalesExternosPedidosViewModel.TextoEnvioTramitadoHoy(pedido));

            pedido.AvisosGrabacion = Newtonsoft.Json.Linq.JArray.Parse("[{\"Tipo\":\"Otro\",\"Mensaje\":\"x\"},{\"Tipo\":\"EnvioTramitadoHoy\",\"Mensaje\":\"Ya tiene un envío\"}]");
            Assert.AreEqual("\n\nYa tiene un envío", CanalesExternosPedidosViewModel.TextoEnvioTramitadoHoy(pedido));
        }

        [TestMethod]
        public void CrearPedido_NoEstaEnNesto_SeCreaSinPreguntarNada()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var vm = new CanalesExternosPedidosViewModel(A.Fake<IConfiguracion>(), A.Fake<IServicioDialogos>(), servicio, A.Fake<IAbridorPedidos>(),
                A.Fake<IFacturasAmazonService>(), A.Fake<IClientesPorTelefonoService>());

            vm.CrearPedidoCommand.Execute(PedidoDeLaLista(0));

            A.CallTo(() => servicio.cargarPedidoSiExiste(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.CrearPedido(A<Nesto.Models.PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void MotivoYaEstaEnNesto_ElUnoDeMiraviaEsUnMarcador()
        {
            // CanalExternoPedidosMiravia pone PedidoNestoId = 1 a fuego en todos sus pedidos: no es un pedido de Nesto
            Assert.IsNull(CanalesExternosPedidosViewModel.MotivoYaEstaEnNesto(PedidoDeLaLista(CanalesExternosPedidosViewModel.MARCADOR_MIRAVIA)));
            Assert.IsNull(CanalesExternosPedidosViewModel.MotivoYaEstaEnNesto(PedidoDeLaLista(0)));
            Assert.IsNull(CanalesExternosPedidosViewModel.MotivoYaEstaEnNesto(null));
            Assert.IsNotNull(CanalesExternosPedidosViewModel.MotivoYaEstaEnNesto(PedidoDeLaLista(933080)));
        }

        [TestMethod]
        public void Factory_TieneLaTiendaDeEvaVisnu()
        {
            // Nesto#520: el usuario la elige en el mismo desplegable que la de Nueva Visión
            var vm = CrearViewModel();

            Assert.IsInstanceOfType(vm.Factory["PrestashopEV"], typeof(CanalExternoPedidosPrestashopEvaVisnu));
            Assert.IsInstanceOfType(vm.Factory["PrestashopNV"], typeof(CanalExternoPedidosPrestashopNuevaVision));
        }
    }
}

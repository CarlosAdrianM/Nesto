using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>Carlos 30/12/26: picking «solo online», por tandas y «Sale hoy (urgente)».</summary>
    [TestClass]
    public class PickingTandasTests
    {
        private readonly IPedidoVentaService _servicio = A.Fake<IPedidoVentaService>();
        private readonly IServicioDialogos _dialogos = A.Fake<IServicioDialogos>();
        private readonly IConfiguracion _configuracion = A.Fake<IConfiguracion>();
        private readonly IInformesService _informes = A.Fake<IInformesService>();

        private PickingPopupViewModel Popup() => new PickingPopupViewModel(_servicio, new WeakReferenceMessenger(), _dialogos, _configuracion, _informes)
        {
            informeKitsSacado = true
        };

        private void Lista(string modo, params int[] pendientes)
            => A.CallTo(() => _servicio.LeerListaDiaPicking()).Returns(new ListaDiaPicking
            {
                Encendido = modo != "General", ModoPorDefecto = modo, PedidosPendientes = pendientes.Length, Pendientes = pendientes.ToList()
            });

        private static bool[] Marcados(PickingPopupViewModel vm)
            => new[] { vm.esPickingPedido, vm.esPickingCliente, vm.esPickingRutas, vm.esPickingRutasPropias, vm.esPickingSoloOnline, vm.esPickingSiguienteTanda };

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO { empresa = "1", numero = 934500, cliente = "15191", contacto = "0" };

        private static ParametrosDialogo Abrir() => new ParametrosDialogo { { "pedidoPicking", Pedido() } };

        [TestMethod]
        public void Abrir_ApagadoOSinPoderLeer_ComoSiempre()
        {
            foreach (bool falla in new[] { false, true })
            {
                Lista("General");
                if (falla)
                {
                    A.CallTo(() => _servicio.LeerListaDiaPicking()).ThrowsAsync(new Exception("404"));
                }
                var vm = Popup();
                vm.OnDialogOpened(Abrir());

                CollectionAssert.AreEqual(new[] { true, false, false, false, false, false }, Marcados(vm));
                Assert.IsTrue(vm.MostrarRutas);
                Assert.IsFalse(vm.TandasEnMarcha);
                Assert.IsFalse(vm.HayTandaPendiente);
            }
        }

        [TestMethod]
        public void Abrir_Encendido_MarcaSoloLoQueDiceLaApi()
        {
            Lista(ListaDiaPicking.MODO_SOLO_ONLINE);
            var vm = Popup();
            vm.OnDialogOpened(Abrir());
            CollectionAssert.AreEqual(new[] { false, false, false, false, true, false }, Marcados(vm));
            Assert.IsFalse(vm.MostrarRutas);

            Lista(ListaDiaPicking.MODO_SIGUIENTE_TANDA, 1, 2, 3);
            vm = Popup();
            vm.OnDialogOpened(Abrir());
            CollectionAssert.AreEqual(new[] { false, false, false, false, false, true }, Marcados(vm));
            Assert.AreEqual("Siguiente tanda (quedan 3 pedidos)", vm.TextoSiguienteTanda);

            vm.ElegirPedido();
            CollectionAssert.AreEqual(new[] { true, false, false, false, false, false }, Marcados(vm), "Al escribir un pedido, ese pedido");
        }

        [TestMethod]
        public async Task SoloOnline_LlamaASuPickingYDiceCuantos()
        {
            Lista(ListaDiaPicking.MODO_SOLO_ONLINE);
            A.CallTo(() => _servicio.SacarPickingSoloOnline()).Returns(4);
            var vm = Popup();
            vm.OnDialogOpened(Abrir());

            await vm.SacarPickingAsync(Pedido());

            A.CallTo(() => _servicio.sacarPickingPedido()).MustNotHaveHappened();
            A.CallTo(() => _servicio.sacarPickingPedido(A<string>._, A<int>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowNotification("Picking", "Se ha asignado el picking a 4 pedidos de tienda online y Amazon")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task SiguienteTanda_EnsenaElTexto_YAlAcabarVuelveASoloOnline()
        {
            Lista(ListaDiaPicking.MODO_SIGUIENTE_TANDA, 7);
            A.CallTo(() => _servicio.SacarSiguienteTanda()).Returns(new ResultadoSiguienteTanda { Tanda = 3, Texto = "Tanda 3 de la lista de hoy" });
            var vm = Popup();
            vm.OnDialogOpened(Abrir());
            Lista(ListaDiaPicking.MODO_SOLO_ONLINE);

            await vm.SacarPickingAsync(Pedido());

            A.CallTo(() => _dialogos.ShowNotification("Picking", "Tanda 3 de la lista de hoy")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _informes.LeerUltimoPicking()).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new[] { false, false, false, false, true, false }, Marcados(vm));
        }

        [TestMethod]
        public async Task SiguienteTanda_SiYaNoQuedaNada_LoDiceYNoBuscaPicking()
        {
            Lista(ListaDiaPicking.MODO_SIGUIENTE_TANDA, 7);
            A.CallTo(() => _servicio.SacarSiguienteTanda()).Returns(new ResultadoSiguienteTanda { Texto = "No queda nada del picking de hoy." });
            var vm = Popup();
            vm.OnDialogOpened(Abrir());

            await vm.SacarPickingAsync(Pedido());

            A.CallTo(() => _dialogos.ShowNotification("Picking", "No queda nada del picking de hoy.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _informes.LeerUltimoPicking()).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task SiguienteTanda_ElAvisoDeRuta_SoloConLosDeLaLista()
        {
            Lista(ListaDiaPicking.MODO_SIGUIENTE_TANDA, 7, 8);
            A.CallTo(() => _servicio.LeerSugerenciasRutaPicking(null, 0, null)).Returns(new List<SugerenciaRutaPicking>
            {
                new SugerenciaRutaPicking { Empresa = "1", Pedido = 8 }, new SugerenciaRutaPicking { Empresa = "1", Pedido = 99 }
            });
            var vm = Popup();
            vm.OnDialogOpened(Abrir());

            Assert.AreEqual(8, (await vm.SugerenciasRutaAsync()).Single().Pedido);
        }

        // ---------- «Sale hoy (urgente)» ----------

        private DetallePedidoViewModel Detalle(bool almacen, bool puede)
        {
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN)).Returns(almacen);
            A.CallTo(() => _servicio.PuedeMarcarSaleHoy()).Returns(puede);
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), _configuracion, _servicio, new WeakReferenceMessenger(), _dialogos,
                A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            return vm;
        }

        [TestMethod]
        public async Task SaleHoy_SoloSeVeSiLaApiLoPermite_YNoSePreguntaPorQuienNoPuede()
        {
            var vm = Detalle(almacen: false, puede: true);
            await vm.CargarPuedeMarcarSaleHoyAsync();
            Assert.IsFalse(vm.MostrarSaleHoy);
            A.CallTo(() => _servicio.PuedeMarcarSaleHoy()).MustNotHaveHappened();

            vm = Detalle(almacen: true, puede: false);
            await vm.CargarPuedeMarcarSaleHoyAsync();
            Assert.IsFalse(vm.MostrarSaleHoy, "Interruptor apagado");

            vm = Detalle(almacen: true, puede: true);
            await vm.CargarPuedeMarcarSaleHoyAsync();
            Assert.IsTrue(vm.MostrarSaleHoy);
            Assert.IsTrue(vm.SaleHoyCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task SaleHoy_Confirma_LoMarcaYRecarga_YSiNoConfirmaNada()
        {
            var vm = Detalle(almacen: true, puede: true);
            int recargas = 0;
            vm.RecargarTrasSaleHoy = () => { recargas++; return Task.CompletedTask; };
            await vm.CargarPuedeMarcarSaleHoyAsync();
            A.CallTo(() => _servicio.MarcarSaleHoy("1", 934500)).Returns("El pedido 934500 sale hoy: irá en la siguiente tanda.");
            bool respuesta = false;
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).ReturnsLazily(() => respuesta);

            await vm.SaleHoyAsync();
            A.CallTo(() => _servicio.MarcarSaleHoy(A<string>._, A<int>._)).MustNotHaveHappened();
            respuesta = true;
            await vm.SaleHoyAsync();

            A.CallTo(() => _servicio.MarcarSaleHoy("1", 934500)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowNotification(DetallePedidoViewModel.TITULO_SALE_HOY, "El pedido 934500 sale hoy: irá en la siguiente tanda.")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, recargas);
        }

        [TestMethod]
        public async Task SaleHoy_ConElAvisoDeLosPortes_LoEnsenaAlConfirmar_YSiNoSePuedeLeerPreguntaIgual()
        {
            var vm = Detalle(almacen: true, puede: true);
            await vm.CargarPuedeMarcarSaleHoyAsync();
            const string AVISO = "Si no cabe en el bulto del envío 252900, saldrá en un envío independiente y llevará portes.";
            A.CallTo(() => _servicio.LeerAvisoSaleHoy("1", 934500)).Returns(AVISO).Once().Then.ThrowsAsync(new Exception("404"));

            await vm.SaleHoyAsync();
            await vm.SaleHoyAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_SALE_HOY, A<string>.That.EndsWith(AVISO))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_SALE_HOY, A<string>.That.EndsWith("se le pondrá la de hoy."))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Abrir_SinLista_NoEsLoMismoQueListaTerminada()
        {
            A.CallTo(() => _servicio.LeerListaDiaPicking()).Returns(new ListaDiaPicking
            {
                Encendido = true, ModoPorDefecto = "SiguienteTanda", EstadoLista = "SinCrear", TextoLista = "La lista del picking de hoy no está hecha"
            });
            var vm = Popup();
            vm.OnDialogOpened(Abrir());
            Assert.IsTrue(vm.esPickingSiguienteTanda, "Pulsarlo es lo que vuelve a intentarlo");
            Assert.AreEqual("Siguiente tanda", vm.TextoSiguienteTanda);
            Assert.AreEqual("La lista del picking de hoy no está hecha", vm.AvisoListaDia);

            A.CallTo(() => _servicio.LeerListaDiaPicking()).Returns(new ListaDiaPicking
            {
                Encendido = true, ModoPorDefecto = "SoloOnline", EstadoLista = "Terminada", TextoLista = "No queda nada del picking de hoy."
            });
            vm = Popup();
            vm.OnDialogOpened(Abrir());
            Assert.IsTrue(vm.esPickingSoloOnline);
            Assert.IsFalse(vm.HayTandaPendiente);
            Assert.AreEqual("No queda nada del picking de hoy.", vm.AvisoListaDia);
        }

        // ---------- Avisos ----------

        [TestMethod]
        public void AvisoEnvioTramitadoHoy_SeEnsenaTalCual()
        {
            var mostrados = new List<string>();

            AvisoPedidoModel.MostrarCursosVendidosAMano(new[] { new AvisoPedidoModel { Tipo = "EnvioTramitadoHoy", Mensaje = "Este cliente ya tiene hoy un envío" } },
                (titulo, mensaje) => mostrados.Add(titulo + ": " + mensaje));

            CollectionAssert.AreEqual(new[] { "El cliente ya tiene un envío hoy: Este cliente ya tiene hoy un envío" }, mostrados);
        }

        // ---------- El servicio HTTP ----------

        private class Respuesta : HttpMessageHandler
        {
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Cuerpo;
            public List<string> Peticiones = new List<string>();
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticiones.Add(request.Method + " " + request.RequestUri.AbsolutePath);
                return Task.FromResult(new HttpResponseMessage(Codigo) { Content = new StringContent(Cuerpo, Encoding.UTF8, "application/json") });
            }
        }

        [TestMethod]
        public async Task Servicio_RutasRespuestasYErrores()
        {
            var http = new Respuesta();
            var fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(http, false) { BaseAddress = new Uri("http://api/api/") });
            var autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var servicio = new PedidoVentaService(_configuracion, autenticacion, fabrica);

            http.Cuerpo = "{\"Encendido\":true,\"ModoPorDefecto\":\"SiguienteTanda\",\"PedidosPendientes\":2,\"Pendientes\":[5,6]}";
            CollectionAssert.AreEqual(new[] { 5, 6 }, (await servicio.LeerListaDiaPicking()).Pendientes);
            http.Cuerpo = "[{\"Id\":1},{\"Id\":2}]";
            Assert.AreEqual(2, await servicio.SacarPickingSoloOnline());
            http.Cuerpo = "{\"Pedidos\":[],\"Texto\":\"No queda nada del picking de hoy.\",\"Tanda\":null}";
            Assert.IsNull((await servicio.SacarSiguienteTanda()).Tanda);
            http.Cuerpo = "true";
            Assert.IsTrue(await servicio.PuedeMarcarSaleHoy());
            http.Cuerpo = "{\"Texto\":\"Sale hoy\"}";
            Assert.AreEqual("Sale hoy", await servicio.MarcarSaleHoy("1  ", 9));
            http.Cuerpo = "{\"Envio\":252900,\"Aviso\":\"Si no cabe\"}";
            Assert.AreEqual("Si no cabe", await servicio.LeerAvisoSaleHoy("1  ", 9));
            CollectionAssert.AreEqual(new[] { "GET /api/Picking/ListaDia", "GET /api/Picking/SoloOnline", "GET /api/Picking/SiguienteTanda",
                "GET /api/Picking/SaleHoy/PuedeMarcar", "POST /api/Picking/1/9/SaleHoy", "GET /api/Picking/1/9/SaleHoy" }, http.Peticiones);

            http.Codigo = HttpStatusCode.Forbidden;
            http.Cuerpo = "{\"Message\":\"Solo Almacén puede\"}";
            StringAssert.Contains((await Assert.ThrowsExceptionAsync<Exception>(() => servicio.MarcarSaleHoy("1", 9))).Message, "Solo Almacén puede");
            http.Codigo = HttpStatusCode.BadRequest;
            http.Cuerpo = "{\"error\":{\"code\":\"PICKING_NADA_QUE_SACAR\",\"message\":\"Nada\"}}";
            await Assert.ThrowsExceptionAsync<PickingNadaQueSacarException>(() => servicio.SacarPickingSoloOnline());
        }
    }
}

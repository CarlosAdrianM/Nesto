using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoVenta;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using static Nesto.Modulos.PedidoVenta.PedidoVentaModel;

namespace PedidoVentaTests
{
    /// <summary>
    /// Sugerencia 1557 (Paloma, tiendas; decisión de Carlos 02/12/26): en la «Lista de Pedidos», si al pulsar Intro el filtro no deja
    /// ninguno de mis pedidos, se busca en la API (GET PedidosVenta/Buscar) por cliente, nombre o teléfono, y el resultado se enseña en
    /// la misma lista con un aviso y «Volver a mis pedidos». Un número se abre como pedido, como siempre; si no existe, se busca como cliente.
    /// </summary>
    [TestClass]
    public class ListaPedidosBusquedaTests
    {
        private IPedidoVentaService servicio;
        private IServicioDialogos dialogos;
        private ListaPedidosVentaViewModel vm;

        [TestInitialize]
        public void Preparar()
        {
            servicio = A.Fake<IPedidoVentaService>();
            dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.cargarListaPedidos(A<string>._, A<bool>._, A<bool>._, A<bool>._)).Returns(new ObservableCollection<ResumenPedido>
            {
                new ResumenPedido { empresa = "1", numero = 930001, cliente = "10001", nombre = "PELUQUERÍA LOLA" },
                new ResumenPedido { empresa = "1", numero = 930002, cliente = "10002", nombre = "ESTÉTICA ANA" }
            });
            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, A<int>._)).Returns(Task.FromResult<VersionPedidoModel>(null));
            vm = new ListaPedidosVentaViewModel(A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(), dialogos, A.Fake<IServicioNavegacion>())
            {
                NavegacionAmbito = A.Fake<IServicioNavegacion>()
            };
            vm.cmdCargarListaPedidos.Execute(null);
        }

        private static ResultadoBuscarPedidos Encontrados(params int[] numeros) => new ResultadoBuscarPedidos
        {
            Pedidos = numeros.Select(n => new ResumenPedido { empresa = "1", numero = n, cliente = "15191", nombre = "GARCÍA" }).ToList()
        };

        /// <summary>Lo que hace la barra del filtro al pulsar Intro: pone el texto y lo fija.</summary>
        private async Task Intro(string texto)
        {
            vm.ListaPedidos.Filtro = texto;
            vm.ListaPedidos.FijarFiltroCommand.Execute(texto);
            await vm.BusquedaEnCurso;
        }

        private int[] NumerosEnLaLista() => vm.ListaPedidos.Lista.Cast<ResumenPedido>().Select(p => p.numero).ToArray();

        [TestMethod]
        public async Task SiElFiltroDejaMisPedidos_NoSeBuscaEnLaApi()
        {
            await Intro("lola");

            CollectionAssert.AreEqual(new[] { 930001 }, NumerosEnLaLista());
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
        }

        [TestMethod]
        public async Task SiLaListaQuedaVacia_SeBuscaPorNombre_YSeEnsenaEnLaMismaLista()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500, 931400));

            await Intro("garcía");

            CollectionAssert.AreEqual(new[] { 931500, 931400 }, NumerosEnLaLista());
            Assert.IsTrue(vm.EstaMostrandoBusqueda);
            Assert.AreEqual("Resultado de buscar “garcía”: 2 pedidos", vm.TextoBusqueda);
            Assert.AreEqual(2, vm.ListaPedidos.ListaOriginal.Count, "Mis pedidos siguen ahí para volver");
            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConUnSoloResultado_SeElige()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500));

            await Intro("garcía");

            Assert.AreEqual(931500, ((ResumenPedido)vm.ListaPedidos.ElementoSeleccionado).numero);
            Assert.AreEqual("Resultado de buscar “garcía”: 1 pedido", vm.TextoBusqueda);
        }

        [TestMethod]
        public async Task SinResultados_ElAvisoLoDice()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "zapatería")).Returns(new ResultadoBuscarPedidos());

            await Intro("zapatería");

            Assert.IsTrue(vm.EstaMostrandoBusqueda);
            Assert.AreEqual(0, vm.ListaPedidos.Lista.Count);
            Assert.AreEqual("No hay pedidos de “zapatería” que usted pueda ver.", vm.TextoBusqueda);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task NumeroDePedidoQueExiste_SeAbreComoSiempre_SinBuscar()
        {
            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, 931999)).Returns(new VersionPedidoModel { Version = "x" });

            await Intro("931999");

            Assert.AreEqual(931999, ((ResumenPedido)vm.ListaPedidos.ElementoSeleccionado).numero);
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            CollectionAssert.AreEqual(new[] { "931999" }, vm.ListaPedidos.FiltrosPuestos.ToArray(), "Solo la etiqueta del número, como antes");
        }

        [TestMethod]
        public async Task NumeroQueNoEsUnPedido_SeBuscaComoCliente()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "15191")).Returns(Encontrados(931500, 931400));

            await Intro("15191");

            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, 15191)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new[] { 931500, 931400 }, NumerosEnLaLista());
            StringAssert.StartsWith(vm.TextoBusqueda, "Resultado de buscar “15191”: 2 pedidos");
            StringAssert.Contains(vm.TextoBusqueda, "se ha buscado como cliente");
        }

        [TestMethod]
        public async Task PrefijoCliente_BuscaSiempreComoCliente_SinMirarSiEsUnPedido()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "931999")).Returns(Encontrados(931500));

            await Intro("cliente:931999");

            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "931999")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Telefono_DeNueveCifras_NoSeAbreComoPedido()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "612345678")).Returns(Encontrados(931500));

            await Intro("612345678");

            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "612345678")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task BuscarEnTodos_ConUnNumero_EsUnCliente_AunqueHayaPedidosMios()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "10001")).Returns(Encontrados(931500, 930001));
            vm.ListaPedidos.Filtro = "10001";
            Assert.IsTrue(vm.PuedeBuscarEnTodos);

            await vm.BuscarEnTodosAsync();

            A.CallTo(() => servicio.LeerVersionPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            CollectionAssert.AreEqual(new[] { 931500, 930001 }, NumerosEnLaLista());
            Assert.IsFalse(vm.PuedeBuscarEnTodos, "Mientras se ve la búsqueda no se ofrece otra vez");
        }

        [TestMethod]
        public void BuscarEnTodos_NoSeOfreceConLaSintaxisDelFiltro()
        {
            vm.ListaPedidos.Filtro = "vendedor:pa";
            Assert.IsFalse(vm.PuedeBuscarEnTodos);
            vm.ListaPedidos.Filtro = "";
            Assert.IsFalse(vm.PuedeBuscarEnTodos);
        }

        [TestMethod]
        public async Task VolverAMisPedidos_ConElBoton()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500, 931400));
            await Intro("garcía");

            vm.VolverAMisPedidosCommand.Execute(null);

            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            CollectionAssert.AreEqual(new[] { 930001, 930002 }, NumerosEnLaLista());
            Assert.IsTrue(string.IsNullOrEmpty(vm.ListaPedidos.Filtro));
            Assert.AreEqual(0, vm.ListaPedidos.FiltrosPuestos.Count);
        }

        [TestMethod]
        public async Task VolverAMisPedidos_AlBorrarElFiltro()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500, 931400));
            await Intro("garcía");

            vm.ListaPedidos.Filtro = string.Empty;

            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            CollectionAssert.AreEqual(new[] { 930001, 930002 }, NumerosEnLaLista());
        }

        [TestMethod]
        public async Task VolverAMisPedidos_AlQuitarLaEtiqueta()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500, 931400));
            await Intro("garcía");

            vm.ListaPedidos.QuitarFiltroCommand.Execute("garcía");

            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            CollectionAssert.AreEqual(new[] { 930001, 930002 }, NumerosEnLaLista());
        }

        // 02/12/26 (regresión del commit 42253ac4): desmarcar una casilla de abajo con el resultado de la búsqueda en pantalla enseñaba mis
        // pedidos con el aviso «Resultado de buscar…» encima. Las casillas filtran sobre el resultado y al desmarcarlas vuelve el resultado.
        [DataTestMethod]
        [DataRow("pendientes")]
        [DataRow("picking")]
        [DataRow("retenidos")]
        public async Task CasillasDeAbajo_EnUnaBusqueda_FiltranSobreElResultado_YAlDesmarcarVuelveElResultado(string casilla)
        {
            ResultadoBuscarPedidos encontrados = Encontrados(931500, 931400);
            var marcado = (ResumenPedido)encontrados.Pedidos[0];
            marcado.tienePendientes = true;
            marcado.tienePicking = true;
            marcado.estaRetenido = true;
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(encontrados);
            await Intro("garcía");

            Marcar(casilla, true);
            CollectionAssert.AreEqual(new[] { 931500 }, NumerosEnLaLista(), "Filtra sobre el resultado de la búsqueda");
            Assert.IsTrue(vm.EstaMostrandoBusqueda);

            Marcar(casilla, false);

            CollectionAssert.AreEqual(new[] { 931500, 931400 }, NumerosEnLaLista(), "Vuelve el resultado, no mis pedidos");
            Assert.IsTrue(vm.EstaMostrandoBusqueda, "El aviso sigue siendo verdad");
            StringAssert.StartsWith(vm.TextoBusqueda, "Resultado de buscar “garcía”");
        }

        [TestMethod]
        public async Task CasillasDeAbajo_DespuesDeVolverAMisPedidos_VuelvenAMisPedidos()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).Returns(Encontrados(931500, 931400));
            await Intro("garcía");
            vm.VolverAMisPedidosCommand.Execute(null);

            vm.mostrarSoloPendientes = true;
            vm.mostrarSoloPendientes = false;

            CollectionAssert.AreEqual(new[] { 930001, 930002 }, NumerosEnLaLista());
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
        }

        private void Marcar(string casilla, bool valor)
        {
            switch (casilla)
            {
                case "pendientes": vm.mostrarSoloPendientes = valor; break;
                case "picking": vm.mostrarSoloPicking = valor; break;
                default: vm.mostrarSoloRetenidos = valor; break;
            }
        }

        [TestMethod]
        public async Task ApiVieja_ConTexto_ComoAntes_SinErrorNiBusqueda()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, A<string>._)).Returns(new ResultadoBuscarPedidos { ApiSinBusqueda = true });

            await Intro("garcía");

            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            Assert.AreEqual(0, vm.ListaPedidos.Lista.Count);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();

            // Y ya no se vuelve a preguntar ni se ofrece el botón
            Fake.ClearRecordedCalls(servicio);
            await Intro("lópez");
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.PuedeBuscarEnTodos);
        }

        [TestMethod]
        public async Task ApiVieja_ConUnNumero_LoAbreComoPedido_ComoAntes()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, A<string>._)).Returns(new ResultadoBuscarPedidos { ApiSinBusqueda = true });

            await Intro("931999");

            Assert.AreEqual(931999, ((ResumenPedido)vm.ListaPedidos.ElementoSeleccionado).numero);
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Error400_SeEnsenaSuMensajeTalCual()
        {
            const string MOTIVO = "Escriba al menos 3 letras del nombre, el número de cliente o el teléfono.";
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "ga")).Returns(new ResultadoBuscarPedidos { Motivo = MOTIVO });

            await Intro("ga");

            A.CallTo(() => dialogos.ShowNotification(ListaPedidosVentaViewModel.TITULO_BUSCAR_PEDIDOS, MOTIVO)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
        }

        [TestMethod]
        public async Task LaApiFalla_SeEnsenaElError()
        {
            A.CallTo(() => servicio.BuscarPedidos(A<string>._, "garcía")).ThrowsAsync(new System.Exception("El servidor no responde."));

            await Intro("garcía");

            A.CallTo(() => dialogos.ShowError("El servidor no responde.")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaMostrandoBusqueda);
        }

        // ---------- La regla (pura) ----------

        [TestMethod]
        public void Interpretar_LaRegla()
        {
            Assert.AreEqual(TipoBusquedaLista.SoloFiltro, BusquedaPedidosLista.Interpretar("  ", false).Tipo);
            Assert.AreEqual(TipoBusquedaLista.SoloFiltro, BusquedaPedidosLista.Interpretar("vendedor:pa", false).Tipo);
            Assert.AreEqual(TipoBusquedaLista.SoloFiltro, BusquedaPedidosLista.Interpretar("-lola", false).Tipo);
            Assert.AreEqual(TipoBusquedaLista.SoloFiltro, BusquedaPedidosLista.Interpretar("lola|ana", false).Tipo);
            Assert.AreEqual(TipoBusquedaLista.SoloFiltro, BusquedaPedidosLista.Interpretar("cliente:", false).Tipo);

            var pedido = BusquedaPedidosLista.Interpretar(" 931999 ", false);
            Assert.AreEqual(TipoBusquedaLista.NumeroPedido, pedido.Tipo);
            Assert.AreEqual(931999, pedido.NumeroPedido);

            Assert.AreEqual(TipoBusquedaLista.Buscar, BusquedaPedidosLista.Interpretar("931999", true).Tipo, "Con el botón, un número es un cliente");
            Assert.AreEqual("15191", BusquedaPedidosLista.Interpretar("Cliente: 15191", false).Texto);
            Assert.AreEqual(TipoBusquedaLista.Buscar, BusquedaPedidosLista.Interpretar("612345678", false).Tipo, "9 cifras: teléfono");
            Assert.AreEqual(TipoBusquedaLista.Buscar, BusquedaPedidosLista.Interpretar("612 34 56 78", false).Tipo);
            Assert.AreEqual(TipoBusquedaLista.Buscar, BusquedaPedidosLista.Interpretar("garcía", false).Tipo);
        }

        [TestMethod]
        public void TextoResultado_ConElMaximo_DiceQueSonLosMasRecientes()
        {
            Assert.AreEqual("Resultado de buscar “garcía”: 50 pedidos (los 50 más recientes)", BusquedaPedidosLista.TextoResultado("garcía", 50));
        }

        // ---------- El servicio ----------

        private class RespuestaFija : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public HttpRequestMessage Peticion { get; private set; }

            public RespuestaFija(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                return Task.FromResult(new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo) });
            }
        }

        private static PedidoVentaService Servicio(RespuestaFija handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new System.Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            return new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory);
        }

        [TestMethod]
        public async Task Servicio_BuscarPedidos_LlamaALaRutaYLeeLosResumenes()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, "[{\"empresa\":\"1\",\"numero\":931500,\"cliente\":\"15191\",\"nombre\":\"GARCÍA\"}]");

            ResultadoBuscarPedidos resultado = await Servicio(handler).BuscarPedidos("1  ", " 612 34 56 78 ");

            Assert.AreEqual("/api/PedidosVenta/Buscar", handler.Peticion.RequestUri.AbsolutePath);
            StringAssert.Contains(handler.Peticion.RequestUri.Query, "empresa=1&texto=612%2034%2056%2078");
            Assert.IsFalse(resultado.ApiSinBusqueda);
            Assert.AreEqual(931500, resultado.Pedidos.Single().numero);
        }

        [TestMethod]
        public async Task Servicio_BuscarPedidos_404_EsApiVieja()
        {
            var resultado = await Servicio(new RespuestaFija(HttpStatusCode.NotFound, "")).BuscarPedidos("1", "garcía");

            Assert.IsTrue(resultado.ApiSinBusqueda);
        }

        [TestMethod]
        public async Task Servicio_BuscarPedidos_MasDe50_EsLaListaDeLaApiVieja()
        {
            string lista = "[" + string.Join(",", Enumerable.Range(1, 51).Select(n => "{\"empresa\":\"1\",\"numero\":" + n + "}")) + "]";

            var resultado = await Servicio(new RespuestaFija(HttpStatusCode.OK, lista)).BuscarPedidos("1", "garcía");

            Assert.IsTrue(resultado.ApiSinBusqueda);
        }

        [TestMethod]
        public async Task Servicio_BuscarPedidos_400_ElMotivoLimpio()
        {
            var resultado = await Servicio(new RespuestaFija(HttpStatusCode.BadRequest, "{\"Message\":\"Escriba al menos 3 letras.\"}")).BuscarPedidos("1", "ga");

            Assert.AreEqual("Escriba al menos 3 letras.", resultado.Motivo);
            Assert.IsFalse(resultado.ApiSinBusqueda);
        }
    }
}

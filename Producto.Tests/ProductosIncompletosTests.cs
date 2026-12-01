using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;
using System.Text;

namespace Producto.Tests
{
    /// <summary>Nesto#653 (gemela de NestoAPI#902): el servicio de api/Almacen/ProductosIncompletos (URLs, cuerpo y errores tal cual).</summary>
    [TestClass]
    public class ServicioProductosIncompletosTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public List<string> Urls { get; } = new();
            public List<string> Metodos { get; } = new();
            public List<string> Cuerpos { get; } = new();

            public HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri!.PathAndQuery);
                Metodos.Add(request.Method.Method);
                Cuerpos.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
                return _responder(request);
            }
        }

        private static ServicioProductosIncompletos Crear(HandlerFalso handler)
        {
            var factoria = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factoria.Crear()).ReturnsLazily(() =>
                new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.local/api/") });
            return new ServicioProductosIncompletos(factoria);
        }

        private static HttpResponseMessage Json(HttpStatusCode codigo, string json)
            => new(codigo) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        [TestMethod]
        public async Task Listar_ConFiltros_LeeLasFichasYLosTotales()
        {
            const string json = @"{""Fichas"":[{""Id"":7,""Almacen"":""ALG"",""ProductoDonante"":""40252"",""NombreDonante"":""DEPIBLEND"",""NumeroSerie"":""101270"",
                ""Pieza"":""43415"",""NombrePieza"":""CABLE"",""Cantidad"":1,""Estado"":""Incompleto"",""Dias"":7,""Donde"":""En INC"",""ValorPvp"":900.5,
                ""CodigoEtiqueta"":""INC7"",""EstaViva"":true}],""Total"":1,""UnidadesIncompletas"":1,""ValorPvp"":900.5}";
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, json));

            ListadoProductosIncompletos listado = await Crear(handler).Listar(true, "ALG", " 40252 ");

            Assert.AreEqual("/api/Almacen/ProductosIncompletos?soloVivos=true&almacen=ALG&producto=40252", handler.Urls.Single());
            ProductoIncompleto ficha = listado.Fichas.Single();
            Assert.IsTrue(ficha.EstaViva);
            Assert.AreEqual("43415 CABLE", ficha.TextoPieza);
            Assert.AreEqual(900.5m, listado.ValorPvp);

            await Crear(handler).Listar(false, null, null);
            Assert.AreEqual("/api/Almacen/ProductosIncompletos?soloVivos=false", handler.Urls.Last());
        }

        [TestMethod]
        public async Task SacarPieza_MandaElCuerpoYElEnsayo_SinHuecoSiNoSeDice()
        {
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, @"{""Ensayo"":true,""Hueco"":""012/003/001"",""HuecoPropuesto"":true,""Mensaje"":""ok""}"));
            Guid clave = Guid.NewGuid();

            ResultadoProductoIncompleto r = await Crear(handler).SacarPieza(new SacarPiezaPeticion
            {
                Almacen = "ALG", ProductoDonante = "40252", NumeroSerie = "101270", Pieza = "43415", Cantidad = 1, Pedido = 931421, Clave = clave
            }, true);

            Assert.AreEqual("/api/Almacen/ProductosIncompletos/SacarPieza?ensayo=true", handler.Urls.Single());
            Assert.AreEqual("POST", handler.Metodos.Single());
            JObject cuerpo = JObject.Parse(handler.Cuerpos.Single());
            Assert.AreEqual("40252", (string?)cuerpo["ProductoDonante"]);
            Assert.AreEqual(931421, (int?)cuerpo["Pedido"]);
            Assert.AreEqual(clave.ToString(), (string?)cuerpo["Clave"]);
            Assert.IsNull(cuerpo["Pasillo"], "Sin hueco no se manda: lo propone la API");
            Assert.IsNull(cuerpo["HuecoDestino"]);
            Assert.IsTrue(r.HuecoPropuesto);
        }

        [TestMethod]
        public async Task CompletarBajaYEtiqueta_SusUrls()
        {
            var handler = new HandlerFalso(r => Json(HttpStatusCode.OK, r.RequestUri!.AbsolutePath.EndsWith("Etiqueta")
                ? @"{""Codigo"":""INC7"",""Impresa"":true,""Mensaje"":""Etiqueta impresa.""}" : @"{""Ensayo"":false}"));
            var servicio = Crear(handler);

            await servicio.Completar(7, new CompletarProductoIncompletoPeticion { Pasillo = "012", Fila = "003", Columna = "001" }, true);
            await servicio.Baja(7, "Roto", false);
            EtiquetaIncompleto etiqueta = await servicio.ReimprimirEtiqueta(7);

            CollectionAssert.AreEqual(new[]
            {
                "/api/Almacen/ProductosIncompletos/7/Completar?ensayo=true",
                "/api/Almacen/ProductosIncompletos/7/Baja?ensayo=false",
                "/api/Almacen/ProductosIncompletos/7/Etiqueta"
            }, handler.Urls);
            Assert.AreEqual("012", (string?)JObject.Parse(handler.Cuerpos[0])["Pasillo"]);
            Assert.AreEqual("Roto", (string?)JObject.Parse(handler.Cuerpos[1])["Motivo"]);
            Assert.AreEqual("INC7", etiqueta.Codigo);
        }

        [TestMethod]
        public async Task PiezasSacadas_PideElProducto()
        {
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, @"[{""Pieza"":""43415"",""Nombre"":""CABLE"",""Veces"":2,""Unidades"":2,""UltimaVez"":""2026-11-24T00:00:00""}]"));

            List<PiezaSacada> piezas = await Crear(handler).PiezasSacadas("40252");

            Assert.AreEqual("/api/Almacen/ProductosIncompletos/PiezasSacadas?producto=40252", handler.Urls.Single());
            Assert.AreEqual("43415 CABLE — 2 veces, la última el 24/11/26", piezas.Single().Texto);
        }

        [DataTestMethod]
        [DataRow(HttpStatusCode.BadRequest, "El producto 40252 necesita número de serie: léalo o tecléelo.")]
        [DataRow(HttpStatusCode.Forbidden, "No tiene permiso para sacar piezas en ALG.")]
        [DataRow(HttpStatusCode.NotFound, "No existe la ficha 99.")]
        [DataRow(HttpStatusCode.Conflict, "La ficha ya está cerrada.")]
        [DataRow(HttpStatusCode.ServiceUnavailable, "No está configurado el almacén de incompletos.")]
        public async Task Errores_ElMensajeDeLaApiTalCual(HttpStatusCode estado, string mensaje)
        {
            var handler = new HandlerFalso(_ => Json(estado, "{\"Message\":\"" + mensaje + "\"}"));

            var ex = await Assert.ThrowsExceptionAsync<ProductosIncompletosApiException>(() => Crear(handler).Baja(99, "x", true));

            Assert.AreEqual(mensaje, ex.Message);
            Assert.AreEqual(estado, ex.Estado);
            Assert.AreEqual(estado == HttpStatusCode.Conflict, ex.HaCambiado);
        }

        [TestMethod]
        public void TextoError_ErrorConCodigoY404SinCuerpo()
        {
            Assert.AreEqual("Texto.", ServicioProductosIncompletos.TextoError("{\"error\":{\"code\":\"X\",\"message\":\"Texto.\"}}", HttpStatusCode.BadRequest));
            Assert.AreEqual(ServicioProductosIncompletos.MENSAJE_SIN_API, ServicioProductosIncompletos.TextoError("", HttpStatusCode.NotFound));
        }
    }

    /// <summary>Nesto#653 (gemela de NestoAPI#902): la ventana «Unidades incompletas».</summary>
    [TestClass]
    public class ProductosIncompletosViewModelTests
    {
        private IServicioProductosIncompletos _servicio = null!;
        private IServicioProducto _productos = null!;
        private IServicioDialogos _dialogos = null!;
        private IConfiguracion _configuracion = null!;

        private static ProductoIncompleto Ficha(int id, bool viva = true, string almacen = "ALG") => new ProductoIncompleto
        {
            Id = id,
            Almacen = almacen,
            ProductoDonante = "40252",
            NombreDonante = "DEPIBLEND",
            NumeroSerie = "1012" + id,
            Pieza = "43415",
            NombrePieza = "CABLE",
            Cantidad = 1,
            Estado = viva ? "Incompleto" : "Completado",
            EstaViva = viva,
            CodigoEtiqueta = "INC" + id,
            ValorPvp = 900m
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IServicioProductosIncompletos>();
            _productos = A.Fake<IServicioProducto>();
            _dialogos = A.Fake<IServicioDialogos>();
            _configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _servicio.Listar(A<bool>._, A<string>._, A<string>._)).ReturnsLazily(() => Task.FromResult(new ListadoProductosIncompletos
            {
                Fichas = new List<ProductoIncompleto> { Ficha(1), Ficha(2) },
                UnidadesIncompletas = 2,
                ValorPvp = 1800m
            }));
            A.CallTo(() => _productos.BuscarProducto(A<string>._, A<string>._, A<string>._, A<string>._, A<short>._))
                .ReturnsLazily((string e, string p, string c, string ct, short q) => Task.FromResult<ProductoDTO>(new ProductoDTO
                {
                    Producto = p.Trim() == "8400000000001" ? "40252" : p.Trim(),
                    Nombre = "NOMBRE " + p.Trim()
                }));
            A.CallTo(() => _servicio.PiezasSacadas(A<string>._)).Returns(Task.FromResult(new List<PiezaSacada>
            {
                new PiezaSacada { Pieza = "43415", Nombre = "CABLE", Veces = 2, Unidades = 2, UltimaVez = new DateTime(2026, 11, 24) }
            }));
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, A<bool>._)).ReturnsLazily((SacarPiezaPeticion p, bool ensayo) =>
                Task.FromResult(new ResultadoProductoIncompleto
                {
                    Ensayo = ensayo,
                    Ficha = ensayo ? null : Ficha(9),
                    Hueco = "012/003/001",
                    HuecoPropuesto = p.Pasillo == null,
                    Apuntes = new List<ApunteProductoIncompleto> { new ApunteProductoIncompleto { Diario = "_SacaPieza", Almacen = "ALG", Producto = p.Pieza, Cantidad = p.Cantidad } },
                    Etiqueta = ensayo ? null : new EtiquetaIncompleto { Codigo = "INC9", Impresa = true, Mensaje = "Etiqueta impresa en ZEBRA." },
                    Mensaje = ensayo ? null : "La pieza queda pendiente de ubicar."
                }));
            A.CallTo(() => _servicio.Completar(A<int>._, A<CompletarProductoIncompletoPeticion>._, A<bool>._)).ReturnsLazily((int id, CompletarProductoIncompletoPeticion p, bool ensayo) =>
                Task.FromResult(new ResultadoProductoIncompleto { Ensayo = ensayo, Hueco = "050/001/002", Mensaje = ensayo ? null : "La unidad vuelve a ALG." }));
            A.CallTo(() => _servicio.Baja(A<int>._, A<string>._, A<bool>._)).ReturnsLazily((int id, string motivo, bool ensayo) =>
                Task.FromResult(new ResultadoProductoIncompleto { Ensayo = ensayo, FichasCerradas = new List<int> { 3 } }));
        }

        private ProductosIncompletosViewModel Ventana() => new ProductosIncompletosViewModel(_servicio, _productos, _dialogos, _configuracion);

        private async Task<ProductosIncompletosViewModel> VentanaSacandoAsync()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.EmpezarSacarCommand.Execute(null);
            vm.DonanteTexto = "8400000000001";
            await vm.BuscarDonanteAsync();
            vm.NumeroSerie = "101270";
            vm.PiezaPropuesta = vm.PiezasPropuestas.Single();
            vm.PedidoTexto = "931421";
            return vm;
        }

        [TestMethod]
        public async Task AlCargar_FichasYTotales()
        {
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.AreEqual(2, vm.Fichas.Count);
            Assert.AreEqual("2 unidades incompletas, 1.800,00 € inmovilizados a PVP (2 fichas).", vm.TextoTotales);
            A.CallTo(() => _servicio.Listar(true, null, null)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EmpezarCompletarCommand.CanExecute(null), "Sin ficha elegida no se completa");
        }

        [TestMethod]
        public async Task Filtros_SeMandanALaApi()
        {
            var vm = Ventana();
            vm.FiltroProducto = "40252";
            vm.FiltroAlmacen = "REI";
            await Task.Yield();
            vm.SoloVivas = false;
            await vm.CargarAsync();

            A.CallTo(() => _servicio.Listar(false, "REI", "40252")).MustHaveHappened();
        }

        [TestMethod]
        public async Task DesdeLaCampana_EligeLaFicha_YSiNoEstaLaLeeSola()
        {
            A.CallTo(() => _servicio.Leer(42)).Returns(Task.FromResult(Ficha(42, viva: false)));
            var vm = Ventana();
            var parametros = new ParametrosNavegacion { { NotificacionBuzon.PARAMETRO_PRODUCTO_INCOMPLETO_ID, 42 } };

            vm.AlLlegar(parametros);
            await vm.LlegadaEnCurso;

            Assert.AreEqual(42, vm.FichaSeleccionada!.Id);
            Assert.AreEqual(3, vm.Fichas.Count);
            Assert.IsFalse(vm.HayFichaViva, "Una cerrada no se completa ni se da de baja");

            var vm2 = Ventana();
            vm2.AlLlegar(new ParametrosNavegacion { { NotificacionBuzon.PARAMETRO_PRODUCTO_INCOMPLETO_ID, 2 } });
            await vm2.LlegadaEnCurso;
            Assert.AreEqual(2, vm2.FichaSeleccionada!.Id);
            A.CallTo(() => _servicio.Leer(2)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Tienda_SacaPorDefectoEnSuAlmacen()
        {
            A.CallTo(() => _configuracion.leerParametro(A<string>._, A<string>._)).Returns(Task.FromResult("REI "));
            var vm = Ventana();

            vm.AlLlegar(new ParametrosNavegacion());
            await vm.LlegadaEnCurso;

            Assert.AreEqual("REI", vm.AlmacenSacar);
            Assert.IsFalse(vm.ConHuecoDonante, "Solo en Algete se dice el hueco");
        }

        [TestMethod]
        public async Task Sacar_EnsayoYConfirmar_MismaClave_YEnsenaLosMensajes()
        {
            var vm = await VentanaSacandoAsync();
            Assert.AreEqual("40252", vm.DonanteTexto, "El código de barras se queda como referencia");
            Assert.AreEqual("43415", vm.PiezaTexto);
            Assert.IsFalse(vm.ConfirmarSacarCommand.CanExecute(null), "Sin ensayo no se confirma");

            await vm.ComprobarSacarAsync();
            Assert.IsTrue(vm.HayEnsayoSacar);
            StringAssert.Contains(vm.ResultadoSacar, "012/003/001 (propuesto)");
            Guid? clave = vm.ClaveSacar;
            Assert.IsNotNull(clave);

            await vm.ConfirmarSacarAsync();

            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>.That.Matches(p => p.Clave == null && p.Pedido == 931421 && p.NumeroSerie == "101270"), true))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>.That.Matches(p => p.Clave == clave && p.ProductoDonante == "40252" && p.Pieza == "43415"), false))
                .MustHaveHappenedOnceExactly();
            StringAssert.Contains(vm.Mensaje, "Hecha la ficha 9 (INC9).");
            StringAssert.Contains(vm.Mensaje, "La pieza queda pendiente de ubicar.");
            StringAssert.Contains(vm.Mensaje, "Etiqueta impresa en ZEBRA.");
            Assert.IsFalse(vm.EnSacar);
        }

        [TestMethod]
        public async Task Sacar_TocarAlgoTrasElEnsayo_ObligaAComprobarOtraVez()
        {
            var vm = await VentanaSacandoAsync();
            await vm.ComprobarSacarAsync();

            vm.CantidadTexto = "2";

            Assert.IsFalse(vm.HayEnsayoSacar);
            Assert.IsNull(vm.ClaveSacar);
            Assert.IsFalse(vm.ConfirmarSacarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Sacar_DobleClic_UnaSolaLlamadaDeVerdad()
        {
            var vm = await VentanaSacandoAsync();
            await vm.ComprobarSacarAsync();
            var pendiente = new TaskCompletionSource<ResultadoProductoIncompleto>();
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, false)).Returns(pendiente.Task);

            Task primero = vm.ConfirmarSacarAsync();
            Task segundo = vm.ConfirmarSacarAsync();
            Assert.IsFalse(vm.ConfirmarSacarCommand.CanExecute(null), "Mientras confirma, el botón va apagado");
            pendiente.SetResult(new ResultadoProductoIncompleto { Ficha = Ficha(9) });
            await Task.WhenAll(primero, segundo);

            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Sacar_FalloDeRed_ElReintentoLlevaLaMismaClave()
        {
            var vm = await VentanaSacandoAsync();
            await vm.ComprobarSacarAsync();
            Guid? clave = vm.ClaveSacar;
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, false)).Throws(new HttpRequestException("sin red")).Once();

            await vm.ConfirmarSacarAsync();
            Assert.IsTrue(vm.HayError);
            Assert.IsTrue(vm.HayEnsayoSacar, "El ensayo sigue valiendo para reintentar");
            await vm.ConfirmarSacarAsync();

            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>.That.Matches(p => p.Clave == clave), false)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task Sacar_SinPermiso_ElMensajeDeLaApiTalCual()
        {
            var vm = await VentanaSacandoAsync();
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, true))
                .ThrowsAsync(new ProductosIncompletosApiException("No tiene permiso para sacar piezas en ALG.", HttpStatusCode.Forbidden));

            await vm.ComprobarSacarAsync();

            Assert.AreEqual("No tiene permiso para sacar piezas en ALG.", vm.Mensaje);
            Assert.IsTrue(vm.HayError);
            Assert.IsFalse(vm.HayEnsayoSacar);
        }

        [TestMethod]
        public async Task Sacar_409_PideComprobarOtraVez()
        {
            var vm = await VentanaSacandoAsync();
            await vm.ComprobarSacarAsync();
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, false))
                .ThrowsAsync(new ProductosIncompletosApiException("El stock ha cambiado.", HttpStatusCode.Conflict));

            await vm.ConfirmarSacarAsync();

            Assert.AreEqual("El stock ha cambiado. " + ProductosIncompletosViewModel.MENSAJE_COMPROBAR_OTRA_VEZ, vm.Mensaje);
            Assert.IsFalse(vm.HayEnsayoSacar);
        }

        [DataTestMethod]
        [DataRow("", "43415", "1", "", ProductosIncompletosViewModel.MENSAJE_FALTA_DONANTE)]
        [DataRow("40252", "", "1", "", ProductosIncompletosViewModel.MENSAJE_FALTA_PIEZA)]
        [DataRow("40252", "43415", "0", "", ProductosIncompletosViewModel.MENSAJE_CANTIDAD)]
        [DataRow("40252", "43415", "1", "abc", ProductosIncompletosViewModel.MENSAJE_PEDIDO)]
        public async Task Sacar_LoQueFaltaPorEscribir_NoLlamaALaApi(string donante, string pieza, string cantidad, string pedido, string esperado)
        {
            var vm = Ventana();
            vm.EmpezarSacarCommand.Execute(null);
            vm.DonanteTexto = donante;
            vm.PiezaTexto = pieza;
            vm.CantidadTexto = cantidad;
            vm.PedidoTexto = pedido;

            await vm.ComprobarSacarAsync();

            Assert.AreEqual(esperado, vm.Mensaje);
            A.CallTo(() => _servicio.SacarPieza(A<SacarPiezaPeticion>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Completar_ConHuecoEnAlgete_EnsayoYConfirmar()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.FichaSeleccionada = vm.Fichas[0];
            vm.EmpezarCompletarCommand.Execute(null);
            Assert.IsTrue(vm.ConHuecoCompletar);
            vm.PasilloCompletar = "12";
            vm.FilaCompletar = "3";
            vm.ColumnaCompletar = "1";

            await vm.ComprobarFichaAsync();
            Assert.IsTrue(vm.HayEnsayoFicha);
            await vm.ConfirmarFichaAsync();

            A.CallTo(() => _servicio.Completar(1, A<CompletarProductoIncompletoPeticion>.That.Matches(p => p.Pasillo == "012" && p.Fila == "003" && p.Columna == "001"), true))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.Completar(1, A<CompletarProductoIncompletoPeticion>._, false)).MustHaveHappenedOnceExactly();
            Assert.AreEqual("Completada la ficha 1. La unidad vuelve a ALG.", vm.Mensaje);
            Assert.IsNull(vm.AccionFicha);
        }

        [TestMethod]
        public async Task Completar_DobleClic_UnaSolaLlamada()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.FichaSeleccionada = vm.Fichas[0];
            vm.EmpezarCompletarCommand.Execute(null);
            await vm.ComprobarFichaAsync();

            await Task.WhenAll(vm.ConfirmarFichaAsync(), vm.ConfirmarFichaAsync());

            A.CallTo(() => _servicio.Completar(A<int>._, A<CompletarProductoIncompletoPeticion>._, false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Baja_SinMotivo_NoLlama_YConMotivoEnsenaLasFichasQueSeCierran()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.FichaSeleccionada = vm.Fichas[1];
            vm.EmpezarBajaCommand.Execute(null);

            await vm.ComprobarFichaAsync();
            Assert.AreEqual(ProductosIncompletosViewModel.MENSAJE_FALTA_MOTIVO, vm.Mensaje);
            A.CallTo(() => _servicio.Baja(A<int>._, A<string>._, A<bool>._)).MustNotHaveHappened();

            vm.MotivoBaja = "Le falta también el mango";
            await vm.ComprobarFichaAsync();
            StringAssert.Contains(vm.ResultadoFicha, "Se cierran también las fichas 3.");
            await vm.ConfirmarFichaAsync();
            A.CallTo(() => _servicio.Baja(2, "Le falta también el mango", false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Baja_409_ReleeYEnsenaElMensaje()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.FichaSeleccionada = vm.Fichas[0];
            vm.EmpezarBajaCommand.Execute(null);
            vm.MotivoBaja = "Roto";
            await vm.ComprobarFichaAsync();
            A.CallTo(() => _servicio.Baja(A<int>._, A<string>._, false))
                .ThrowsAsync(new ProductosIncompletosApiException("La ficha 1 ya está cerrada.", HttpStatusCode.Conflict));

            await vm.ConfirmarFichaAsync();

            Assert.AreEqual("La ficha 1 ya está cerrada.", vm.Mensaje);
            Assert.IsTrue(vm.HayError);
            A.CallTo(() => _servicio.Listar(A<bool>._, A<string>._, A<string>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task Reimprimir_EnsenaElMensajeDeLaEtiqueta()
        {
            A.CallTo(() => _servicio.ReimprimirEtiqueta(1)).Returns(Task.FromResult(new EtiquetaIncompleto { Impresa = false, Mensaje = "No tiene impresora de etiquetas." }));
            var vm = Ventana();
            await vm.CargarAsync();
            vm.FichaSeleccionada = vm.Fichas[0];

            await vm.ReimprimirEtiquetaAsync();

            Assert.AreEqual("No tiene impresora de etiquetas.", vm.Mensaje);
            Assert.IsTrue(vm.HayError);
        }

        [TestMethod]
        public void QuienVeElBoton()
        {
            var config = A.Fake<IConfiguracion>();
            Assert.IsFalse(ProductosIncompletosViewModel.PuedeUsarProductosIncompletos(config));
            A.CallTo(() => config.UsuarioEnGrupo(Constantes.GruposSeguridad.COMPRAS)).Returns(true);
            Assert.IsTrue(ProductosIncompletosViewModel.PuedeUsarProductosIncompletos(config));
            Assert.IsFalse(ProductosIncompletosViewModel.PuedeUsarProductosIncompletos(null!));
        }
    }
}

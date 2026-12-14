using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;
using System.Text;

namespace Producto.Tests
{
    /// <summary>Nesto#651 (gemela de NestoAPI#894): el servicio de api/AlmacenesFicticios (URLs, cuerpo y errores tal cual).</summary>
    [TestClass]
    public class ServicioAlmacenesFicticiosTests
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

        private static ServicioAlmacenesFicticios Crear(HandlerFalso handler)
        {
            var factoria = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factoria.Crear()).ReturnsLazily(() =>
                new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.local/api/") });
            return new ServicioAlmacenesFicticios(factoria);
        }

        private static HttpResponseMessage Json(HttpStatusCode codigo, string json)
            => new(codigo) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        [TestMethod]
        public async Task Listar_LeeLaListaConLoQueDecideLaApi()
        {
            const string json = @"[{""Codigo"":""IF"",""Descripcion"":""Ficticio Isabel"",""Tipo"":""Vendedor"",""EsDeVendedor"":true,""Vendedores"":[""IF""],
                ""EsSuyo"":false,""PuedeTraspasar"":true,""AlmacenContra"":""ALG"",""MotivoNoPuedeTraspasar"":null,""PermiteNegativo"":false},
                {""Codigo"":""PRV"",""Descripcion"":""Proveedores"",""Tipo"":""SoloAlmacen"",""PuedeTraspasar"":false,""AlmacenContra"":null,
                ""MotivoNoPuedeTraspasar"":""En PRV solo mete y saca Almacén.""}]";
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, json));

            List<AlmacenFicticio> lista = await Crear(handler).Listar();

            Assert.AreEqual("/api/AlmacenesFicticios", handler.Urls.Single());
            Assert.AreEqual("GET", handler.Metodos.Single());
            Assert.AreEqual(2, lista.Count);
            Assert.AreEqual("IF - Ficticio Isabel (IF)", lista[0].Texto);
            Assert.AreEqual("ALG", lista[0].AlmacenContra);
            Assert.IsFalse(lista[1].PuedeTraspasar);
            Assert.AreEqual("En PRV solo mete y saca Almacén.", lista[1].MotivoNoPuedeTraspasar);
        }

        [TestMethod]
        public async Task Existencias_PideElAlmacenYLeeLosProductos()
        {
            const string json = @"{""Almacen"":""IF"",""Descripcion"":""Ficticio"",""Productos"":[{""Producto"":""45958"",""Nombre"":""CREMA"",""Familia"":""DV"",
                ""NombreFamilia"":""Deventer"",""Unidades"":3}],""NumeroProductos"":1,""TotalUnidades"":3}";
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, json));

            ExistenciasAlmacenFicticio existencias = await Crear(handler).Existencias(" IF ");

            Assert.AreEqual("/api/AlmacenesFicticios/IF/Existencias", handler.Urls.Single());
            Assert.AreEqual(3, existencias.Productos.Single().Unidades);
            Assert.AreEqual(3, existencias.TotalUnidades);
        }

        [TestMethod]
        public async Task Traspasar_ConEnsayo_MandaElCuerpoYElEnsayoEnLaUrl()
        {
            var handler = new HandlerFalso(_ => Json(HttpStatusCode.OK, @"{""Ensayo"":true,""Lineas"":[],""Saldos"":[],""Mensaje"":""ok""}"));
            Guid clave = Guid.NewGuid();

            ResultadoTraspasoFicticio r = await Crear(handler).Traspasar(new TraspasoAlmacenFicticio
            {
                AlmacenFicticio = "IF",
                Sentido = TraspasoAlmacenFicticio.ENTREGAR,
                Lineas = new List<LineaTraspasoFicticio> { new LineaTraspasoFicticio { Producto = "45958", Cantidad = 3 } },
                Clave = clave
            }, true);

            Assert.AreEqual("/api/AlmacenesFicticios/Traspasos?ensayo=true", handler.Urls.Single());
            Assert.AreEqual("POST", handler.Metodos.Single());
            JObject cuerpo = JObject.Parse(handler.Cuerpos.Single());
            Assert.AreEqual("Entregar", (string?)cuerpo["Sentido"]);
            Assert.AreEqual(clave.ToString(), (string?)cuerpo["Clave"]);
            Assert.AreEqual(3, (int?)cuerpo["Lineas"]![0]!["Cantidad"]);
            Assert.IsNull(cuerpo["Lineas"]![0]!["Pasillo"], "Sin hueco no se manda: lo propone la API");
            Assert.IsTrue(r.Ensayo);

            await Crear(handler).Traspasar(new TraspasoAlmacenFicticio { AlmacenFicticio = "IF", Sentido = "Recoger" }, false);
            Assert.AreEqual("/api/AlmacenesFicticios/Traspasos?ensayo=false", handler.Urls.Last());
        }

        [DataTestMethod]
        [DataRow(HttpStatusCode.BadRequest, "No hay bastante stock de 45958 en ALG.")]
        [DataRow(HttpStatusCode.Forbidden, "En PRV solo mete y saca Almacén.")]
        [DataRow(HttpStatusCode.NotFound, "XX no es un almacén ficticio activo.")]
        [DataRow(HttpStatusCode.Conflict, "El stock ha cambiado mientras se guardaba.")]
        public async Task Errores_ElMensajeDeLaApiTalCualSinElCodigo(HttpStatusCode estado, string mensaje)
        {
            string json = "{\"error\":{\"code\":\"BUSINESS_ERROR\",\"message\":\"" + mensaje + "\"}}";
            var handler = new HandlerFalso(_ => Json(estado, json));

            var ex = await Assert.ThrowsExceptionAsync<AlmacenesFicticiosApiException>(() =>
                Crear(handler).Traspasar(new TraspasoAlmacenFicticio { AlmacenFicticio = "IF", Sentido = "Entregar" }, true));

            Assert.AreEqual(mensaje, ex.Message);
            Assert.AreEqual(estado, ex.Estado);
            Assert.AreEqual(estado == HttpStatusCode.Conflict, ex.HaCambiado);
        }

        [TestMethod]
        public void TextoError_MessageDeWebApi_Y404SinCuerpo()
        {
            Assert.AreEqual("Hace falta iniciar sesión.", ServicioAlmacenesFicticios.TextoError("{\"Message\":\"Hace falta iniciar sesión.\"}", HttpStatusCode.Unauthorized));
            Assert.AreEqual(ServicioAlmacenesFicticios.MENSAJE_SIN_API, ServicioAlmacenesFicticios.TextoError("", HttpStatusCode.NotFound));
            Assert.AreEqual("texto suelto", ServicioAlmacenesFicticios.TextoError("\"texto suelto\"", HttpStatusCode.Forbidden));
        }
    }

    /// <summary>Nesto#651 (gemela de NestoAPI#894): la ventana «Almacenes ficticios».</summary>
    [TestClass]
    public class AlmacenesFicticiosViewModelTests
    {
        private IServicioAlmacenesFicticios _servicio = null!;
        private IServicioProducto _productos = null!;
        private IServicioDialogos _dialogos = null!;

        private static AlmacenFicticio Almacen(string codigo = "IF", bool puede = true, string contra = "ALG", string? motivo = null) => new AlmacenFicticio
        {
            Codigo = codigo,
            Descripcion = "Ficticio " + codigo,
            Tipo = "Vendedor",
            PuedeTraspasar = puede,
            AlmacenContra = puede ? contra : null,
            MotivoNoPuedeTraspasar = motivo
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IServicioAlmacenesFicticios>();
            _productos = A.Fake<IServicioProducto>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _servicio.Listar()).ReturnsLazily(() => Task.FromResult(new List<AlmacenFicticio> { Almacen() }));
            A.CallTo(() => _servicio.Existencias(A<string>._)).ReturnsLazily((string c) => Task.FromResult(new ExistenciasAlmacenFicticio
            {
                Almacen = c,
                Productos = new List<ExistenciaAlmacenFicticio>
                {
                    new ExistenciaAlmacenFicticio { Producto = "45958", Nombre = "CREMA MANOS", Familia = "DV", NombreFamilia = "Deventer", Unidades = 3 },
                    new ExistenciaAlmacenFicticio { Producto = "17404", Nombre = "ACEITE", Familia = "EV", NombreFamilia = "Eva Visnú", Unidades = 1 }
                },
                NumeroProductos = 2,
                TotalUnidades = 4
            }));
            A.CallTo(() => _productos.BuscarProducto(A<string>._, A<string>._, A<string>._, A<string>._, A<short>._))
                .ReturnsLazily((string e, string p, string c, string ct, short q) => Task.FromResult<ProductoDTO>(new ProductoDTO { Producto = p.Trim(), Nombre = "NOMBRE " + p.Trim() }));
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, A<bool>._)).ReturnsLazily((TraspasoAlmacenFicticio t, bool ensayo) =>
                Task.FromResult(new ResultadoTraspasoFicticio
                {
                    Ensayo = ensayo,
                    NumeroTraspaso = ensayo ? null : 1234,
                    AlmacenFicticio = t.AlmacenFicticio,
                    AlmacenPropio = "ALG",
                    Sentido = t.Sentido,
                    Lineas = t.Lineas.Select(l => new LineaTraspasoFicticioHecha
                    {
                        Producto = l.Producto,
                        Nombre = "NOMBRE " + l.Producto,
                        Cantidad = l.Cantidad,
                        Pasillo = l.Pasillo ?? "003",
                        Fila = l.Fila ?? "001",
                        Columna = l.Columna ?? "002",
                        Hueco = $"{l.Pasillo ?? "003"}-{l.Fila ?? "001"}-{l.Columna ?? "002"}",
                        HuecoPropuesto = l.Pasillo == null
                    }).ToList(),
                    Saldos = t.Lineas.Select(l => new SaldoAlmacenFicticio { Producto = l.Producto, Unidades = 3 + l.Cantidad }).ToList(),
                    Mensaje = ensayo ? null : "Traspaso hecho."
                }));
        }

        private AlmacenesFicticiosViewModel Ventana() => new AlmacenesFicticiosViewModel(_servicio, _productos, _dialogos);

        private async Task<AlmacenesFicticiosViewModel> VentanaEntregandoAsync(params string[] productos)
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.EntregarCommand.Execute(null);
            foreach (string p in productos)
            {
                vm.ProductoTexto = p;
                await vm.AnadirLineaAsync();
            }
            return vm;
        }

        [TestMethod]
        public async Task AlCargar_EnsenaLaListaYLasExistenciasDelUnico()
        {
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.AreEqual(1, vm.Almacenes.Count);
            Assert.AreEqual("IF", vm.AlmacenSeleccionado!.Codigo);
            Assert.AreEqual(2, vm.Existencias.Count);
            Assert.AreEqual("2 productos, 4 unidades.", vm.TextoTotales);
            Assert.IsTrue(vm.EntregarCommand.CanExecute(null));
            Assert.AreEqual("Entregar (ALG → IF)", vm.TextoEntregar);
            Assert.AreEqual("Recoger (IF → ALG)", vm.TextoRecoger);
        }

        [TestMethod]
        public async Task Buscador_FiltraPorReferenciaNombreOFamilia()
        {
            var vm = Ventana();
            await vm.CargarAsync();

            vm.FiltroExistencias = "deventer";
            Assert.AreEqual("45958", vm.ExistenciasFiltradas.Single().Producto);
            vm.FiltroExistencias = "aceite";
            Assert.AreEqual("17404", vm.ExistenciasFiltradas.Single().Producto);
            vm.FiltroExistencias = "";
            Assert.AreEqual(2, vm.ExistenciasFiltradas.Count);
        }

        [TestMethod]
        public async Task ListaVacia_LoDice()
        {
            A.CallTo(() => _servicio.Listar()).Returns(Task.FromResult(new List<AlmacenFicticio>()));
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.AreEqual(AlmacenesFicticiosViewModel.MENSAJE_SIN_ALMACENES, vm.Mensaje);
            Assert.IsFalse(vm.HayAlmacen);
        }

        [TestMethod]
        public async Task SinPermisoParaTraspasar_BotonesApagadosYElMotivoDeLaApi()
        {
            A.CallTo(() => _servicio.Listar()).Returns(Task.FromResult(new List<AlmacenFicticio>
            {
                Almacen("PRV", puede: false, motivo: "En PRV solo mete y saca Almacén.")
            }));
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.IsFalse(vm.EntregarCommand.CanExecute(null));
            Assert.IsFalse(vm.RecogerCommand.CanExecute(null));
            Assert.AreEqual("En PRV solo mete y saca Almacén.", vm.AyudaTraspaso);
            Assert.AreEqual(2, vm.Existencias.Count, "Consultar sí puede");
        }

        [TestMethod]
        public async Task ErrorAlListar_403_SeEnsenaTalCual()
        {
            A.CallTo(() => _servicio.Listar()).ThrowsAsync(new AlmacenesFicticiosApiException("Los clientes de la tienda no ven los almacenes ficticios.", HttpStatusCode.Forbidden));
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.AreEqual("Los clientes de la tienda no ven los almacenes ficticios.", vm.Mensaje);
            Assert.IsTrue(vm.HayError);
        }

        [TestMethod]
        public async Task ErrorEnExistencias_404_SeEnsenaTalCual()
        {
            A.CallTo(() => _servicio.Existencias(A<string>._)).ThrowsAsync(new AlmacenesFicticiosApiException("IF no es un almacén ficticio activo.", HttpStatusCode.NotFound));
            var vm = Ventana();

            await vm.CargarAsync();

            Assert.AreEqual("IF no es un almacén ficticio activo.", vm.Mensaje);
            Assert.AreEqual(0, vm.Existencias.Count);
        }

        [TestMethod]
        public async Task AnadirLinea_ElMismoProductoSuma_YSinProductoNoLlama()
        {
            var vm = await VentanaEntregandoAsync("45958", "45958");

            Assert.AreEqual(1, vm.Lineas.Count);
            Assert.AreEqual(2, vm.Lineas[0].Cantidad);
            Assert.AreEqual("NOMBRE 45958", vm.Lineas[0].Nombre);

            vm.ProductoTexto = "  ";
            await vm.AnadirLineaAsync();
            Assert.AreEqual(AlmacenesFicticiosViewModel.MENSAJE_FALTA_PRODUCTO, vm.Mensaje);

            vm.ProductoTexto = "17404";
            vm.CantidadTexto = "0";
            await vm.AnadirLineaAsync();
            Assert.AreEqual(AlmacenesFicticiosViewModel.MENSAJE_CANTIDAD, vm.Mensaje);
            Assert.AreEqual(1, vm.Lineas.Count);
        }

        /// <summary>
        /// Novedad 1675: con UNA línea el botón «Comprobar» seguía apagado (la usuaria tuvo que añadir otra referencia). CanExecute
        /// calcula al momento, pero el botón solo se entera con CanExecuteChanged: lo que cuenta es lo que valía en el ÚLTIMO aviso.
        /// </summary>
        [TestMethod]
        public async Task Comprobar_ConLaPrimeraLinea_AvisaAlBotonDeQueYaSePuede()
        {
            var vm = await VentanaEntregandoAsync();
            bool? alUltimoAviso = null;
            vm.ComprobarCommand.CanExecuteChanged += (_, _) => alUltimoAviso = vm.ComprobarCommand.CanExecute(null);

            vm.ProductoTexto = "45958";
            await vm.AnadirLineaAsync();

            Assert.AreEqual(1, vm.Lineas.Count);
            Assert.AreEqual(true, alUltimoAviso, "el botón se quedaba con el aviso de cuando aún no había líneas");
        }

        [TestMethod]
        public async Task Comprobar_AlQuitarLaUltimaLinea_AvisaAlBotonDeQueYaNoSePuede()
        {
            var vm = await VentanaEntregandoAsync("45958");
            bool? alUltimoAviso = null;
            vm.ComprobarCommand.CanExecuteChanged += (_, _) => alUltimoAviso = vm.ComprobarCommand.CanExecute(null);

            vm.QuitarLineaCommand.Execute(vm.Lineas[0]);

            Assert.AreEqual(false, alUltimoAviso);
        }

        [TestMethod]
        public async Task AnadirLinea_ProductoQueNoExiste_LoDice()
        {
            A.CallTo(() => _productos.BuscarProducto(A<string>._, "99999", A<string>._, A<string>._, A<short>._)).Returns(Task.FromResult<ProductoDTO>(null!));
            var vm = await VentanaEntregandoAsync("99999");

            Assert.AreEqual(0, vm.Lineas.Count);
            Assert.AreEqual("No se ha encontrado el producto «99999».", vm.Mensaje);
        }

        [TestMethod]
        public async Task AnadirLinea_CodigoDeBarrasDeVarios_PreguntaYAnadeElElegido()
        {
            var candidatos = new List<ProductoCodigoBarrasDuplicado>
            {
                new ProductoCodigoBarrasDuplicado { Producto = "41001", Nombre = "UNO" },
                new ProductoCodigoBarrasDuplicado { Producto = "41002", Nombre = "OTRO" }
            };
            A.CallTo(() => _productos.BuscarProducto(A<string>._, "8436538394380", A<string>._, A<string>._, A<short>._))
                .ThrowsAsync(new CodigoBarrasDuplicadoException(candidatos));
            var parametros = new ParametrosDialogo { { "producto", "41002" } };
            A.CallTo(() => _dialogos.ShowDialogAsync(ElectorProductoCodigoBarras.NOMBRE_DIALOGO, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, parametros)));

            var vm = await VentanaEntregandoAsync("8436538394380");

            Assert.AreEqual("41002", vm.Lineas.Single().Producto);
        }

        [TestMethod]
        public async Task Ensayo_PoneLosHuecosPropuestosYLosSaldosQueQuedaran_SinClaveNiGuardar()
        {
            var vm = await VentanaEntregandoAsync("45958");
            Assert.IsTrue(vm.ConHuecos);
            Assert.IsFalse(vm.ConfirmarCommand.CanExecute(null), "Sin ensayo no se confirma");

            await vm.ComprobarAsync();

            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>.That.Matches(t => t.Clave == null && t.Sentido == "Entregar"), true))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false)).MustNotHaveHappened();
            LineaTraspasoFicticioFila linea = vm.Lineas.Single();
            Assert.AreEqual("003", linea.Pasillo);
            Assert.AreEqual("003-001-002", linea.Hueco);
            Assert.IsTrue(linea.HuecoPropuesto);
            Assert.AreEqual(4, vm.Saldos.Single().Unidades);
            Assert.AreEqual("Lo que quedará en IF", vm.TituloSaldos);
            Assert.IsTrue(vm.ConfirmarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Confirmar_MandaLosHuecosComprobadosYLaClave_EnsenaNumeroMensajeYSaldos()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();
            Guid? clave = vm.Clave;

            await vm.ConfirmarAsync();

            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>.That.Matches(t =>
                t.Clave == clave && clave != null && t.Lineas.Single().Pasillo == "003" && t.Lineas.Single().Columna == "002"), false))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual("Hecho el traspaso 1234. Traspaso hecho.", vm.Mensaje);
            Assert.IsFalse(vm.EnOperacion);
            Assert.AreEqual(0, vm.Lineas.Count);
            Assert.AreEqual("Lo que queda en IF", vm.TituloSaldos);
            Assert.AreEqual(4, vm.Saldos.Single().Unidades);
            A.CallTo(() => _servicio.Existencias("IF")).MustHaveHappenedTwiceExactly(); // al elegir y tras confirmar
        }

        [TestMethod]
        public async Task Recoger_NoMandaHuecos()
        {
            var vm = Ventana();
            await vm.CargarAsync();
            vm.RecogerCommand.Execute(null);
            vm.ProductoTexto = "45958";
            await vm.AnadirLineaAsync();

            await vm.ComprobarAsync();

            Assert.IsFalse(vm.ConHuecos);
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>.That.Matches(t => t.Sentido == "Recoger" && t.Lineas.Single().Pasillo == null), true))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CambiarUnaLineaTrasElEnsayo_HayQueVolverAComprobar()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();

            vm.Lineas[0].Pasillo = "004";

            Assert.IsFalse(vm.HayEnsayoVigente);
            Assert.IsFalse(vm.ConfirmarCommand.CanExecute(null));
            Assert.IsNull(vm.Lineas[0].Hueco);
        }

        [TestMethod]
        public async Task DobleClic_UnFalloDeRedYReintento_MandanLaMismaClave()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();
            var claves = new List<Guid?>();
            int llamadas = 0;
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false)).ReturnsLazily((TraspasoAlmacenFicticio t, bool e) =>
            {
                claves.Add(t.Clave);
                if (++llamadas == 1)
                {
                    throw new HttpRequestException("Se ha agotado el tiempo de espera.");
                }
                return Task.FromResult(new ResultadoTraspasoFicticio { NumeroTraspaso = 77, Saldos = new List<SaldoAlmacenFicticio>() });
            });

            await vm.ConfirmarAsync();
            Assert.IsTrue(vm.HayError);
            Assert.IsTrue(vm.ConfirmarCommand.CanExecute(null), "Se puede reintentar");
            await vm.ConfirmarAsync();

            Assert.AreEqual(2, claves.Count);
            Assert.IsNotNull(claves[0]);
            Assert.AreEqual(claves[0], claves[1]);
            Assert.AreEqual("Hecho el traspaso 77.", vm.Mensaje);
        }

        [TestMethod]
        public async Task DobleClic_MientrasGuarda_NoSeHaceDosVeces()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();
            var pendiente = new TaskCompletionSource<ResultadoTraspasoFicticio>();
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false)).Returns(pendiente.Task);

            Task primero = vm.ConfirmarAsync();
            Assert.IsFalse(vm.ConfirmarCommand.CanExecute(null));
            await vm.ConfirmarAsync();
            pendiente.SetResult(new ResultadoTraspasoFicticio { NumeroTraspaso = 5 });
            await primero;

            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Confirmar_SiNoSeConfirmaElDialogo_NoLlama()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            await vm.ConfirmarAsync();

            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false)).MustNotHaveHappened();
            Assert.IsTrue(vm.HayEnsayoVigente);
        }

        [DataTestMethod]
        [DataRow(HttpStatusCode.BadRequest, "No hay bastante stock de 45958 en ALG: hay 1.")]
        [DataRow(HttpStatusCode.Forbidden, "Solo Almacén puede meter y sacar en PRV.")]
        [DataRow(HttpStatusCode.NotFound, "IF no es un almacén ficticio activo.")]
        public async Task ErrorEnElEnsayo_SeEnsenaTalCualYNoSePuedeConfirmar(HttpStatusCode estado, string mensaje)
        {
            var vm = await VentanaEntregandoAsync("45958");
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, true)).ThrowsAsync(new AlmacenesFicticiosApiException(mensaje, estado));

            await vm.ComprobarAsync();

            Assert.AreEqual(mensaje, vm.Mensaje);
            Assert.IsTrue(vm.HayError);
            Assert.IsFalse(vm.ConfirmarCommand.CanExecute(null));
            Assert.AreEqual(1, vm.Lineas.Count, "Las líneas se quedan para corregir");
        }

        [TestMethod]
        public async Task Conflicto409AlConfirmar_RecargaYPideComprobarOtraVez()
        {
            var vm = await VentanaEntregandoAsync("45958");
            await vm.ComprobarAsync();
            Guid? clave = vm.Clave;
            A.CallTo(() => _servicio.Traspasar(A<TraspasoAlmacenFicticio>._, false))
                .ThrowsAsync(new AlmacenesFicticiosApiException("El hueco 003-001-002 ha cambiado mientras se guardaba.", HttpStatusCode.Conflict));

            await vm.ConfirmarAsync();

            StringAssert.StartsWith(vm.Mensaje, "El hueco 003-001-002 ha cambiado mientras se guardaba.");
            StringAssert.Contains(vm.Mensaje, AlmacenesFicticiosViewModel.MENSAJE_HA_CAMBIADO);
            Assert.IsTrue(vm.HayError);
            Assert.IsFalse(vm.HayEnsayoVigente);
            Assert.AreEqual(1, vm.Lineas.Count);
            A.CallTo(() => _servicio.Existencias("IF")).MustHaveHappenedTwiceExactly();

            await vm.ComprobarAsync();
            Assert.AreNotEqual(clave, vm.Clave, "Otra comprobación, otra operación");
        }

        [TestMethod]
        public async Task ConLineas_NoSeCambiaDeAlmacenHastaCancelar()
        {
            var vm = await VentanaEntregandoAsync("45958");
            Assert.IsFalse(vm.PuedeCambiarAlmacen);

            vm.CancelarCommand.Execute(null);

            Assert.IsTrue(vm.PuedeCambiarAlmacen);
            Assert.IsFalse(vm.EnOperacion);
        }

        [TestMethod]
        public void NormalizarHueco_CompletaConCeros()
        {
            Assert.AreEqual("001", AlmacenesFicticiosViewModel.NormalizarHueco(" 1 "));
            Assert.AreEqual("A12", AlmacenesFicticiosViewModel.NormalizarHueco("a12"));
            Assert.IsNull(AlmacenesFicticiosViewModel.NormalizarHueco(" "));
        }
    }
}

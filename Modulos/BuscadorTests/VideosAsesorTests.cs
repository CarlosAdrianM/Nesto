using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using System.Net;
using System.Net.Http;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): los vídeo-protocolos en la barra de la pantalla principal, después de los productos, como
    /// mucho 3, con el mismo retardo y la misma cancelación; elegir uno abre la pestaña «Vídeos» o, si no se puede, el navegador.
    /// </summary>
    [TestClass]
    public class VideosAsesorTests
    {
        private static readonly DateTime _fecha = new DateTime(2026, 11, 12);

        private static VideoAsesorModel Video(int id, string titulo, int? segundos = null, string producto = null) => new VideoAsesorModel
        {
            Id = id,
            VideoId = "abc" + id,
            Titulo = titulo,
            FechaPublicacion = _fecha,
            EsUnProtocolo = true,
            UrlVideo = $"https://www.youtube.com/watch?v=abc{id}",
            TiempoAparicion = segundos,
            ProductoCoincidente = producto,
            UrlVideoEnMomento = segundos.HasValue ? $"https://www.youtube.com/watch?v=abc{id}&t={segundos}s" : null
        };

        private sealed class Barra
        {
            public InicioAsesorViewModel Vm;
            public IServicioNavegacion Navegacion;
            public IServicioBusquedaAutocomplete Productos;
            public IServicioVideosAsesor Videos;
            public IAbridorEnlaces Abridor;
            public TaskCompletionSource<IList<AutocompleteItem>> RespuestaProductos;
            public TaskCompletionSource<IReadOnlyList<VideoAsesorModel>> RespuestaVideos;
        }

        /// <summary>Con respuestas que se sueltan a mano (para decidir quién llega antes).</summary>
        private static Barra Montar(Func<int, CancellationToken, Task> esperar = null, bool productosAlMomento = false, bool videosAlMomento = false,
            IReadOnlyList<VideoAsesorModel> videos = null)
        {
            var b = new Barra
            {
                Navegacion = A.Fake<IServicioNavegacion>(),
                Productos = A.Fake<IServicioBusquedaAutocomplete>(),
                Videos = A.Fake<IServicioVideosAsesor>(),
                Abridor = A.Fake<IAbridorEnlaces>(),
                RespuestaProductos = new TaskCompletionSource<IList<AutocompleteItem>>(),
                RespuestaVideos = new TaskCompletionSource<IReadOnlyList<VideoAsesorModel>>()
            };
            IList<AutocompleteItem> productos = new List<AutocompleteItem>
            {
                new AutocompleteItem { Id = "90001", Texto = "Crema de prueba uno", TextoSecundario = "Marca inventada", Tamanno = 50, UnidadMedida = "ml" }
            };
            videos ??= new List<VideoAsesorModel> { Video(7, "Protocolo de prueba", 205, "Crema de prueba uno") };
            if (productosAlMomento)
            {
                b.RespuestaProductos.SetResult(productos);
            }
            if (videosAlMomento)
            {
                b.RespuestaVideos.SetResult(videos);
            }
            A.CallTo(() => b.Productos.BuscarSugerenciasAsync(A<string>._, A<string>._, A<int>._, A<CancellationToken>._))
                .ReturnsLazily(() => b.RespuestaProductos.Task);
            A.CallTo(() => b.Videos.Buscar(A<string>._, A<int>._, A<CancellationToken>._)).ReturnsLazily(() => b.RespuestaVideos.Task);

            var servicio = A.Fake<IServicioAsesor>();
            var comando = new AsesorViewModelsTests.Comando();
            var pedidos = new ElementoMenu(MapaMenuPorRol.Clave("Clientes", "Ventas", "Pedidos")) { Titulo = "Pedidos", Comando = comando };
            var crema = new ElementoMenu(MapaMenuPorRol.Clave("Productos", "Mantenimiento", "Ficha")) { Titulo = "Crear", Comando = comando };
            CatalogoMenu catalogo = CatalogoMenu.Construir(new ElementoMenuBase[] { pedidos, crema }, null);
            b.Vm = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), b.Navegacion, () => catalogo, b.Productos, null,
                esperar ?? ((ms, ct) => Task.CompletedTask), b.Videos, b.Abridor);
            return b;
        }

        private static List<string> Titulos(InicioAsesorViewModel vm) => vm.Sugerencias.Where(s => s.EsTitulo).Select(s => s.Texto).ToList();

        private static IList<AutocompleteItem> UnProducto() => new List<AutocompleteItem> { new AutocompleteItem { Id = "90001", Texto = "Crema de prueba uno" } };

        #region Orden de los grupos

        [TestMethod]
        public void Videos_DespuesDeLosProductos_LlegandoAntesLosProductos()
        {
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true);

            b.Vm.Texto = "pedi";

            CollectionAssert.AreEqual(new[] { "Pantallas", "Productos", "Vídeos" }, Titulos(b.Vm));
            SugerenciaInicio video = b.Vm.Sugerencias.Last();
            Assert.AreEqual(TipoSugerenciaInicio.Video, video.Tipo);
            Assert.AreEqual("Protocolo de prueba", video.Texto);
            Assert.AreEqual("Protocolo · 12/11/2026 · aparece Crema de prueba uno en el minuto 3:25", video.Detalle);
        }

        [TestMethod]
        public void Videos_LlegandoAntesQueLosProductos_ElOrdenFinalEsElMismo_YLaFilaElegidaNoCambia()
        {
            Barra b = Montar();
            b.Vm.Texto = "pedi";
            b.Vm.Mover(+1); // la pantalla «Pedidos de venta»
            SugerenciaInicio elegida = b.Vm.Seleccionada;

            b.RespuestaVideos.SetResult(new List<VideoAsesorModel> { Video(7, "Protocolo de prueba") });
            CollectionAssert.AreEqual(new[] { "Pantallas", "Vídeos" }, Titulos(b.Vm));
            b.RespuestaProductos.SetResult(UnProducto());

            CollectionAssert.AreEqual(new[] { "Pantallas", "Productos", "Vídeos" }, Titulos(b.Vm));
            CollectionAssert.AreEqual(new[] { TipoSugerenciaInicio.Preguntar, TipoSugerenciaInicio.Titulo, TipoSugerenciaInicio.Pantalla,
                TipoSugerenciaInicio.Titulo, TipoSugerenciaInicio.Producto, TipoSugerenciaInicio.Titulo, TipoSugerenciaInicio.Video },
                b.Vm.Sugerencias.Select(s => s.Tipo).ToArray());
            Assert.AreSame(elegida, b.Vm.Seleccionada);
            Assert.IsTrue(elegida.Seleccionada);
            Assert.AreEqual(1, b.Vm.Sugerencias.Count(s => s.Seleccionada), "Una sola fila marcada");
        }

        [TestMethod]
        public void Videos_LlegandoAntesQueLosProductos_ConLaPrimeraElegida()
        {
            Barra b = Montar();
            b.Vm.Texto = "crema";

            b.RespuestaVideos.SetResult(new List<VideoAsesorModel> { Video(7, "Protocolo de prueba") });
            b.RespuestaProductos.SetResult(UnProducto());

            CollectionAssert.AreEqual(new[] { "Productos", "Vídeos" }, Titulos(b.Vm).Where(t => t != "Pantallas").ToArray());
            Assert.AreEqual("Vídeos", Titulos(b.Vm).Last());
            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, b.Vm.Seleccionada.Tipo);
            Assert.AreSame(b.Vm.Sugerencias[0], b.Vm.Seleccionada);
        }

        [TestMethod]
        public void Videos_SinProductos_SoloElGrupoDeVideos_YSeLlegaConLasFlechas()
        {
            Barra b = Montar(videosAlMomento: true);
            b.Vm.Texto = "venta";
            b.RespuestaProductos.SetResult(new List<AutocompleteItem>());

            CollectionAssert.AreEqual(new[] { "Pantallas", "Vídeos" }, Titulos(b.Vm));
            b.Vm.Mover(-1);
            Assert.AreEqual(TipoSugerenciaInicio.Video, b.Vm.Seleccionada.Tipo, "Arriba desde la primera da la vuelta hasta el último vídeo");
        }

        [TestMethod]
        public void Videos_ComoMuchoTres()
        {
            var cinco = Enumerable.Range(1, 5).Select(i => Video(i, "Vídeo " + i)).ToList();
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true, videos: cinco);

            b.Vm.Texto = "crema";

            Assert.AreEqual(3, b.Vm.Sugerencias.Count(s => s.Tipo == TipoSugerenciaInicio.Video));
            Assert.AreEqual(3, ReglasPantallaAsesor.MAXIMO_VIDEOS);
            A.CallTo(() => b.Videos.Buscar("crema", 3, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Videos_ServicioSinVideosOQueFalla_SinGrupo()
        {
            Barra vacio = Montar(productosAlMomento: true, videosAlMomento: true, videos: new List<VideoAsesorModel>());
            vacio.Vm.Texto = "pedi";
            CollectionAssert.AreEqual(new[] { "Pantallas", "Productos" }, Titulos(vacio.Vm));

            Barra falla = Montar(productosAlMomento: true);
            falla.RespuestaVideos.SetException(new HttpRequestException("sin conexión"));
            falla.Vm.Texto = "pedi";
            CollectionAssert.AreEqual(new[] { "Pantallas", "Productos" }, Titulos(falla.Vm));
        }

        [TestMethod]
        public void Videos_SinServicioDeVideos_ComoAntes()
        {
            var servicio = A.Fake<IServicioAsesor>();
            var productos = A.Fake<IServicioBusquedaAutocomplete>();
            A.CallTo(() => productos.BuscarSugerenciasAsync(A<string>._, A<string>._, A<int>._, A<CancellationToken>._))
                .Returns(Task.FromResult(UnProducto()));
            var vm = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => CatalogoMenu.Vacio,
                productos, null, (ms, ct) => Task.CompletedTask);

            vm.Texto = "crema";

            CollectionAssert.AreEqual(new[] { "Productos" }, Titulos(vm));
        }

        #endregion

        #region Cancelación

        [TestMethod]
        public void Videos_SiSeSigueEscribiendo_NoSePidenLosViejos()
        {
            var esperas = new List<TaskCompletionSource<bool>>();
            Barra b = Montar((ms, ct) =>
            {
                var tcs = new TaskCompletionSource<bool>();
                ct.Register(() => tcs.TrySetCanceled());
                esperas.Add(tcs);
                return tcs.Task;
            }, productosAlMomento: true, videosAlMomento: true);

            b.Vm.Texto = "cr";
            b.Vm.Texto = "cre";
            foreach (TaskCompletionSource<bool> espera in esperas)
            {
                espera.TrySetResult(true);
            }

            A.CallTo(() => b.Videos.Buscar("cr", A<int>._, A<CancellationToken>._)).MustNotHaveHappened();
            A.CallTo(() => b.Videos.Buscar("cre", A<int>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, b.Vm.Sugerencias.Count(s => s.Texto == "Vídeos"), "Un solo grupo de vídeos");
        }

        [TestMethod]
        public void Videos_UnaRespuestaViejaNoPintaSobreUnTextoNuevo()
        {
            var respuestas = new Dictionary<string, TaskCompletionSource<IReadOnlyList<VideoAsesorModel>>>
            {
                ["crema"] = new(),
                ["pedi"] = new()
            };
            Barra b = Montar(productosAlMomento: true);
            A.CallTo(() => b.Videos.Buscar(A<string>._, A<int>._, A<CancellationToken>._))
                .ReturnsLazily((string texto, int _, CancellationToken _) => respuestas[texto].Task);

            b.Vm.Texto = "crema";
            b.Vm.Texto = "pedi";
            respuestas["crema"].SetResult(new List<VideoAsesorModel> { Video(1, "El viejo") });
            respuestas["pedi"].SetResult(new List<VideoAsesorModel> { Video(2, "El nuevo") });

            CollectionAssert.AreEqual(new[] { "El nuevo" },
                b.Vm.Sugerencias.Where(s => s.Tipo == TipoSugerenciaInicio.Video).Select(s => s.Texto).ToArray());
        }

        [TestMethod]
        public void Videos_AlBorrarLaBarra_LaRespuestaPendienteNoPinta()
        {
            Barra b = Montar(productosAlMomento: true);
            b.Vm.Texto = "crema";
            b.Vm.Cancelar();

            b.RespuestaVideos.SetResult(new List<VideoAsesorModel> { Video(1, "Tarde") });

            Assert.IsFalse(b.Vm.HaySugerencias);
        }

        #endregion

        #region Elegir un vídeo

        [TestMethod]
        public void ElegirVideo_AbreLaPestanaDeVideosConElVideoYLoBuscado()
        {
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true);
            b.Vm.Texto = "crema de prueba";
            SugerenciaInicio video = b.Vm.Sugerencias.Single(s => s.Tipo == TipoSugerenciaInicio.Video);

            Assert.IsTrue(b.Vm.Ejecutar(video));

            A.CallTo(() => b.Navegacion.RequestNavigate("MainRegion", "VideosView",
                A<ParametrosNavegacion>.That.Matches(p => p.GetValue<int>("idVideo") == 7 && p.GetValue<string>("busquedaVideo") == "crema de prueba")))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => b.Abridor.Abrir(A<string>._)).MustNotHaveHappened();
            Assert.AreEqual(string.Empty, b.Vm.Texto, "La barra se queda limpia");
            Assert.IsNull(b.Vm.Error);
        }

        [TestMethod]
        public void ElegirVideo_SinPestana_ElNavegadorEnElSegundoDelProducto()
        {
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true);
            A.CallTo(() => b.Navegacion.RequestNavigate(A<string>._, "VideosView", A<ParametrosNavegacion>._)).Throws(new InvalidOperationException("sin vista"));
            b.Vm.Texto = "crema";

            Assert.IsTrue(b.Vm.Ejecutar(b.Vm.Sugerencias.Single(s => s.Tipo == TipoSugerenciaInicio.Video)));

            A.CallTo(() => b.Abridor.Abrir("https://www.youtube.com/watch?v=abc7&t=205s")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ElegirVideo_SinPestanaNiMomento_ElNavegadorConElVideo()
        {
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true, videos: new List<VideoAsesorModel> { Video(8, "Sin momento") });
            A.CallTo(() => b.Navegacion.RequestNavigate(A<string>._, "VideosView", A<ParametrosNavegacion>._)).Throws(new InvalidOperationException("sin vista"));
            b.Vm.Texto = "crema";

            Assert.IsTrue(b.Vm.Ejecutar(b.Vm.Sugerencias.Single(s => s.Tipo == TipoSugerenciaInicio.Video)));

            A.CallTo(() => b.Abridor.Abrir("https://www.youtube.com/watch?v=abc8")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ElegirVideo_SinPestanaNiEnlace_AvisaDeUsted()
        {
            var sinEnlace = new VideoAsesorModel { Id = 9, Titulo = "Sin enlace", FechaPublicacion = _fecha };
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true, videos: new List<VideoAsesorModel> { sinEnlace });
            A.CallTo(() => b.Navegacion.RequestNavigate(A<string>._, "VideosView", A<ParametrosNavegacion>._)).Throws(new InvalidOperationException("sin vista"));
            b.Vm.Texto = "crema";

            Assert.IsFalse(b.Vm.Ejecutar(b.Vm.Sugerencias.Single(s => s.Tipo == TipoSugerenciaInicio.Video)));

            A.CallTo(() => b.Abridor.Abrir(A<string>._)).MustNotHaveHappened();
            Assert.AreEqual("No se ha podido abrir el vídeo «Sin enlace». Se ha registrado el error para revisarlo.", b.Vm.Error);
        }

        [TestMethod]
        public void ElegirVideoBloqueado_SeEnsenaYSeAbreIgual()
        {
            // A un empleado no le llega nunca (su token lleva HasRecentPurchases), pero si llegara no se esconde
            VideoAsesorModel bloqueado = Video(10, "Reciente");
            bloqueado.BloqueadoPorComprasRecientes = true;
            Barra b = Montar(productosAlMomento: true, videosAlMomento: true, videos: new List<VideoAsesorModel> { bloqueado });
            b.Vm.Texto = "crema";

            SugerenciaInicio fila = b.Vm.Sugerencias.Single(s => s.Tipo == TipoSugerenciaInicio.Video);
            Assert.IsTrue(b.Vm.Ejecutar(fila));
            A.CallTo(() => b.Navegacion.RequestNavigate("MainRegion", "VideosView", A<ParametrosNavegacion>._)).MustHaveHappenedOnceExactly();
        }

        #endregion

        #region Textos

        [TestMethod]
        public void TextoDetalleVideo_ProtocoloFechaYMomento()
        {
            Assert.AreEqual("Protocolo · 12/11/2026 · aparece Crema X en el minuto 3:25",
                ReglasPantallaAsesor.TextoDetalleVideo(Video(1, "t", 205, "Crema X")));
            VideoAsesorModel noProtocolo = Video(1, "t");
            noProtocolo.EsUnProtocolo = false;
            Assert.AreEqual("12/11/2026", ReglasPantallaAsesor.TextoDetalleVideo(noProtocolo));
            Assert.AreEqual("Protocolo · 12/11/2026 · en el minuto 0:05", ReglasPantallaAsesor.TextoDetalleVideo(Video(1, "t", 5)));
            Assert.AreEqual("Protocolo", ReglasPantallaAsesor.TextoDetalleVideo(new VideoAsesorModel { EsUnProtocolo = true }), "Sin fecha, no se pinta");
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoDetalleVideo(null));
        }

        [TestMethod]
        public void TextoMinuto_MinutosYSegundos_YHoras()
        {
            Assert.AreEqual("0:00", ReglasPantallaAsesor.TextoMinuto(0));
            Assert.AreEqual("3:25", ReglasPantallaAsesor.TextoMinuto(205));
            Assert.AreEqual("12:03", ReglasPantallaAsesor.TextoMinuto(723));
            Assert.AreEqual("1:02:05", ReglasPantallaAsesor.TextoMinuto(3725));
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoMinuto(null));
            Assert.AreEqual(string.Empty, ReglasPantallaAsesor.TextoMinuto(-1));
        }

        [TestMethod]
        public void EnlaceVideo_ElMomentoPrimero()
        {
            Assert.AreEqual("https://www.youtube.com/watch?v=abc1&t=30s", ReglasPantallaAsesor.EnlaceVideo(Video(1, "t", 30)));
            Assert.AreEqual("https://www.youtube.com/watch?v=abc1", ReglasPantallaAsesor.EnlaceVideo(Video(1, "t")));
            Assert.IsNull(ReglasPantallaAsesor.EnlaceVideo(new VideoAsesorModel { UrlVideo = " " }));
            Assert.IsNull(ReglasPantallaAsesor.EnlaceVideo(null));
        }

        [TestMethod]
        public void Textos_DeLaPantallaPrincipal_NombranLosVideos()
        {
            Barra b = Montar();
            Assert.AreEqual("Pantallas, productos, vídeos y el asesor, en una sola barra", b.Vm.Subtitulo);
            Assert.AreEqual("Busque una pantalla, un producto, un vídeo o haga una pregunta técnica", b.Vm.RotacionAyuda.Texto);
        }

        #endregion

        #region Servicio

        private static (ServicioVideosAsesor, ServicioAsesorTests.Grabador) Servicio(HttpStatusCode estado, string cuerpo)
        {
            var grabador = new ServicioAsesorTests.Grabador(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            return (new ServicioVideosAsesor(fabrica), grabador);
        }

        [TestMethod]
        public async Task Servicio_RutaYLectura()
        {
            (ServicioVideosAsesor servicio, ServicioAsesorTests.Grabador grabador) = Servicio(HttpStatusCode.OK,
                "[{\"Id\":7,\"VideoId\":\"abc7\",\"Titulo\":\"Protocolo de prueba\",\"FechaPublicacion\":\"2026-11-12T00:00:00\",\"EsUnProtocolo\":true," +
                "\"BloqueadoPorComprasRecientes\":false,\"UrlVideo\":\"https://www.youtube.com/watch?v=abc7\",\"TiempoAparicion\":205," +
                "\"ProductoCoincidente\":\"Crema de prueba\",\"UrlVideoEnMomento\":\"https://www.youtube.com/watch?v=abc7&t=205s\"," +
                "\"UrlImagen\":\"https://img.youtube.com/vi/abc7/0.jpg\"}]");

            IReadOnlyList<VideoAsesorModel> videos = await servicio.Buscar(" crema pies ", 3);

            Assert.AreEqual(HttpMethod.Get, grabador.Peticiones[0].Metodo);
            Assert.AreEqual("Videos/Buscar?q=crema%20pies&skip=0&take=3", ServicioVideosAsesor.Ruta(" crema pies ", 3));
            Assert.AreEqual("https://api/api/Videos/Buscar?q=crema pies&skip=0&take=3", grabador.Peticiones[0].Url, "Uri.ToString() lo enseña sin escapar");
            Assert.AreEqual(1, videos.Count);
            Assert.AreEqual(205, videos[0].TiempoAparicion);
            Assert.AreEqual("Crema de prueba", videos[0].ProductoCoincidente);
            Assert.AreEqual("https://www.youtube.com/watch?v=abc7&t=205s", videos[0].UrlVideoEnMomento);
            Assert.IsTrue(videos[0].EsUnProtocolo);
        }

        [TestMethod]
        public async Task Servicio_ErrorDeLaApi_ListaVacia()
        {
            (ServicioVideosAsesor servicio, _) = Servicio(HttpStatusCode.InternalServerError, "{\"Message\":\"x\"}");
            Assert.AreEqual(0, (await servicio.Buscar("crema", 3)).Count);

            (ServicioVideosAsesor raro, _) = Servicio(HttpStatusCode.OK, "esto no es JSON");
            Assert.AreEqual(0, (await raro.Buscar("crema", 3)).Count);
        }

        [TestMethod]
        public async Task Servicio_SinConexionOCancelada_ListaVacia_SinLanzar()
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).Throws(new HttpRequestException("sin conexión"));
            Assert.AreEqual(0, (await new ServicioVideosAsesor(fabrica).Buscar("crema", 3)).Count);

            (ServicioVideosAsesor servicio, ServicioAsesorTests.Grabador grabador) = Servicio(HttpStatusCode.OK, "[]");
            using var cancelacion = new CancellationTokenSource();
            cancelacion.Cancel();
            Assert.AreEqual(0, (await servicio.Buscar("crema", 3, cancelacion.Token)).Count);
        }

        [TestMethod]
        public async Task Servicio_SinTexto_NoPide()
        {
            (ServicioVideosAsesor servicio, ServicioAsesorTests.Grabador grabador) = Servicio(HttpStatusCode.OK, "[]");
            Assert.AreEqual(0, (await servicio.Buscar("  ", 3)).Count);
            Assert.AreEqual(0, grabador.Peticiones.Count);
        }

        [TestMethod]
        public async Task Servicio_ComoMuchoElMaximo()
        {
            string cinco = "[" + string.Join(",", Enumerable.Range(1, 5).Select(i => $"{{\"Id\":{i},\"Titulo\":\"V{i}\"}}")) + "]";
            (ServicioVideosAsesor servicio, _) = Servicio(HttpStatusCode.OK, cinco);
            Assert.AreEqual(3, (await servicio.Buscar("crema", 3)).Count);
        }

        #endregion
    }
}

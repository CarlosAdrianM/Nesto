using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.Models;
using Nesto.Modules.Producto.ViewModels;

namespace Producto.Tests
{
    /// <summary>
    /// Nesto#490 (4C.4): Vídeos y la ficha de producto reciben la navegación por <see cref="IReceptorNavegacionPestanaNueva"/>
    /// en vez de INavigationAware: cada navegación abre una pestaña nueva (antes IsNavigationTarget = false) y
    /// <c>AlLlegar</c> hace lo que hacía <c>OnNavigatedTo</c>, con las mismas claves de parámetros.
    /// </summary>
    [TestClass]
    public class ReceptoresNavegacionProductoTests
    {
        private IProductoService _servicio = null!;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProductoService>();
            A.CallTo(() => _servicio.CargarVideos(A<int>._, A<int>._)).Returns(Task.FromResult(new List<VideoLookupModel>()));
        }

        [TestMethod]
        public void Videos_NoDependeDeLaNavegacionDePrismYAbrePestanaNueva()
        {
            Assert.IsFalse(System.Linq.Enumerable.Any(typeof(VideosViewModel).GetInterfaces(), i => i.FullName == "Prism.Regions.INavigationAware"));
            Assert.IsTrue(typeof(IReceptorNavegacionPestanaNueva).IsAssignableFrom(typeof(VideosViewModel)));
        }

        [TestMethod]
        public void Videos_AlLlegar_CargaLaPrimeraPagina()
        {
            var vm = new VideosViewModel(_servicio, A.Fake<IServicioDialogos>(), A.Fake<IConfiguracion>(), A.Fake<IServicioNavegacion>());

            vm.AlLlegar(new ParametrosNavegacion());

            A.CallTo(() => _servicio.CargarVideos(0, A<int>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Videos_AlLlegarDesdeLaBarraDelAsesor_BuscaLoMismoYDejaElegidoElVideo()
        {
            // Buscador asesor (Carlos 18/12/26): la barra de la pantalla principal abre aquí el vídeo elegido
            A.CallTo(() => _servicio.BuscarVideos("crema de prueba", 0, A<int>._)).Returns(Task.FromResult(new List<VideoLookupModel>
            {
                new VideoLookupModel { Id = 6, Titulo = "Otro" },
                new VideoLookupModel { Id = 7, Titulo = "Protocolo de prueba", VideoId = "abc7", UrlVideo = "https://www.youtube.com/watch?v=abc7",
                    TiempoAparicion = 205, UrlVideoEnMomento = "https://www.youtube.com/watch?v=abc7&t=205s" }
            }));
            var vm = new VideosViewModel(_servicio, A.Fake<IServicioDialogos>(), A.Fake<IConfiguracion>(), A.Fake<IServicioNavegacion>());

            vm.AlLlegar(new ParametrosNavegacion { { VideosViewModel.PARAMETRO_ID_VIDEO, 7 }, { VideosViewModel.PARAMETRO_BUSQUEDA_VIDEO, "crema de prueba" } });

            Assert.AreEqual("crema de prueba", vm.TextoBusqueda);
            Assert.IsTrue(vm.EsBusqueda);
            Assert.AreEqual(7, vm.VideoSeleccionado?.Id);
            Assert.AreEqual("https://www.youtube.com/watch?v=abc7&t=205s", vm.VideoSeleccionado.UrlParaVer, "Ver el vídeo lo abre en el momento del producto");
            A.CallTo(() => _servicio.CargarVideos(A<int>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Videos_AlLlegarConUnVideoQueNoEstaEnLaLista_NoEligeNinguno()
        {
            A.CallTo(() => _servicio.BuscarVideos(A<string>._, A<int>._, A<int>._)).Returns(Task.FromResult(new List<VideoLookupModel>
            {
                new VideoLookupModel { Id = 6, Titulo = "Otro" }
            }));
            var vm = new VideosViewModel(_servicio, A.Fake<IServicioDialogos>(), A.Fake<IConfiguracion>(), A.Fake<IServicioNavegacion>());

            vm.AlLlegar(new ParametrosNavegacion { { VideosViewModel.PARAMETRO_ID_VIDEO, 7 }, { VideosViewModel.PARAMETRO_BUSQUEDA_VIDEO, "crema" } });

            Assert.IsNull(vm.VideoSeleccionado);
            Assert.AreEqual(1, vm.Videos.Count);
        }

        [TestMethod]
        public void Videos_UrlParaVer_SinMomentoElDelVideo()
        {
            Assert.AreEqual("https://www.youtube.com/watch?v=x", new VideoLookupModel { UrlVideo = "https://www.youtube.com/watch?v=x" }.UrlParaVer);
        }

        private ProductoViewModel NuevoProducto(IConfiguracion configuracion) => new ProductoViewModel(A.Fake<IServicioNavegacion>(),
            configuracion, _servicio, new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IServicioAutenticacion>());

        [TestMethod]
        public void Producto_NoDependeDeLaNavegacionDePrismYAbrePestanaNueva()
        {
            Assert.IsFalse(System.Linq.Enumerable.Any(typeof(ProductoViewModel).GetInterfaces(), i => i.FullName == "Prism.Regions.INavigationAware"));
            Assert.IsTrue(typeof(IReceptorNavegacionPestanaNueva).IsAssignableFrom(typeof(ProductoViewModel)));
        }

        [TestMethod]
        public void Producto_AlLlegarConNumeroDeProducto_LoBusca()
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.UltNumProducto)).Returns(Task.FromResult("99999"));
            var vm = NuevoProducto(configuracion);

            vm.AlLlegar(new ParametrosNavegacion { { "numeroProductoParameter", "17404" } });

            Assert.AreEqual("17404", vm.ReferenciaBuscar);
        }

        [TestMethod]
        public void Producto_AlLlegarSinParametros_BuscaElUltimoProductoDelUsuario()
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.UltNumProducto)).Returns(Task.FromResult("99999"));
            var vm = NuevoProducto(configuracion);

            vm.AlLlegar(new ParametrosNavegacion());

            Assert.AreEqual("99999", vm.ReferenciaBuscar);
        }

        [TestMethod]
        public void Producto_AlLlegarConBusquedaContextual_BuscaPorNombreYNoCargaProducto()
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.UltNumProducto)).Returns(Task.FromResult("99999"));
            var vm = NuevoProducto(configuracion);

            vm.AlLlegar(new ParametrosNavegacion { { "busquedaContextualParameter", "Alta Frecuencia" } });

            Assert.AreEqual("Alta Frecuencia", vm.FiltroNombre);
            Assert.IsNull(vm.ReferenciaBuscar);
        }
    }
}

using FakeItEasy;
using CommunityToolkit.Mvvm.Messaging;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.Models;
using Nesto.Modules.Producto.ViewModels;
using System.Windows;
using System.Windows.Media;

namespace Producto.Tests
{
    /// <summary>
    /// Sugerencia 1555 (Carlos, 02/12/26): la pestaña «Kit» dice lo disponible de cada componente, lo pinta con los colores de la
    /// plantilla de venta y cuenta cuántos kits se pueden montar.
    /// </summary>
    [TestClass]
    public class ProductoViewModelKitDisponibleTests
    {
        private static (ProductoViewModel vm, IServicioDisponiblesProductos disponibles) CrearViewModel(string almacenInventario = "ALG")
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenInventario))
                .Returns(Task.FromResult(almacenInventario));
            var vm = new ProductoViewModel(A.Fake<IServicioNavegacion>(), configuracion, A.Fake<IProductoService>(),
                new WeakReferenceMessenger(), A.Fake<IServicioDialogos>(), A.Fake<IServicioAutenticacion>());
            var disponibles = A.Fake<IServicioDisponiblesProductos>();
            vm.ServicioDisponibles = disponibles;
            return (vm, disponibles);
        }

        private static KitContienePerteneceModel Componente(string producto, int cantidad) =>
            new KitContienePerteneceModel { ContienePertenece = "Contiene", ProductoId = producto, Nombre = "NOMBRE " + producto, Cantidad = cantidad };

        private static DisponibleProducto Disponible(string producto, int alg, int rei, int alc, int? total = null) => new DisponibleProducto
        {
            Producto = producto,
            CantidadDisponibleTotal = total ?? alg + rei + alc,
            Almacenes = new List<DisponibleAlmacen>
            {
                new DisponibleAlmacen { Almacen = "ALG", CantidadDisponible = alg },
                new DisponibleAlmacen { Almacen = "REI", CantidadDisponible = rei },
                new DisponibleAlmacen { Almacen = "ALC", CantidadDisponible = alc }
            }
        };

        private static async Task<(ProductoViewModel vm, List<KitContienePerteneceModel> lineas)> KitCargado(params DisponibleProducto[] leidos)
        {
            var (vm, disponibles) = CrearViewModel();
            var lineas = new List<KitContienePerteneceModel> { Componente("A", 2), Componente("B", 1) };
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(leidos.ToList());
            vm.ProductosKit = lineas;
            await vm.CargarDisponiblesKitAsync();
            return (vm, lineas);
        }

        [TestMethod]
        public async Task AlCargar_PideTodosLosComponentesDeUnaVezYPoneElDisponibleDeMiAlmacen()
        {
            var (vm, disponibles) = CrearViewModel("REI");
            var lineas = new List<KitContienePerteneceModel> { Componente("A", 2), Componente("B", 1) };
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(new List<DisponibleProducto> { Disponible("A", 10, 3, 0), Disponible("B", 1, 5, 0) });
            vm.ProductosKit = lineas;

            await vm.CargarDisponiblesKitAsync();

            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>.That.Matches(p => p.SequenceEqual(new[] { "A", "B" })))).MustHaveHappenedOnceExactly();
            Assert.AreEqual("REI", vm.AlmacenKit, "el almacén con el que se monta el kit (AlmacenInventario)");
            Assert.AreEqual(3, lineas[0].Disponible);
            Assert.AreEqual(13, lineas[0].DisponibleTodosLosAlmacenes);
            StringAssert.Contains(lineas[0].AyudaDisponible, "ALG: 10");
            StringAssert.Contains(lineas[0].AyudaDisponible, "REI: 3");
        }

        [TestMethod]
        public async Task SinAlmacenDeInventario_EsElCentral()
        {
            var (vm, disponibles) = CrearViewModel("");
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(new List<DisponibleProducto> { Disponible("A", 4, 0, 0) });
            vm.ProductosKit = new List<KitContienePerteneceModel> { Componente("A", 1) };

            await vm.CargarDisponiblesKitAsync();

            Assert.AreEqual("ALG", vm.AlmacenKit);
            Assert.AreEqual(4, vm.ProductosKit[0].Disponible);
        }

        [TestMethod]
        public async Task KitsMontables_ElMinimoDeDisponibleEntreCantidadHaciaAbajo()
        {
            // A: 7 / 2 = 3; B: 5 / 1 = 5 → 3 en ALG. Con todos: A 13 / 2 = 6; B 9 / 1 = 9 → 6
            var (vm, _) = await KitCargado(Disponible("A", 7, 6, 0), Disponible("B", 5, 4, 0));

            Assert.AreEqual("Se pueden montar 3 kits con lo disponible en ALG (6 contando los demás almacenes)", vm.TextoKitsMontables);
            Assert.IsTrue(vm.HayTextoKitsMontables);
        }

        [TestMethod]
        public async Task KitsMontables_SiLosDemasNoDanMas_NoLoDice()
        {
            var (vm, _) = await KitCargado(Disponible("A", 2, 0, 0), Disponible("B", 5, 0, 0));

            Assert.AreEqual("Se pueden montar 1 kit con lo disponible en ALG", vm.TextoKitsMontables);
        }

        [TestMethod]
        public async Task KitsMontables_Cero_DiceQueComponenteFaltaPrimero()
        {
            var (vm, _) = await KitCargado(Disponible("A", 5, 0, 0), Disponible("B", 0, 3, 0));

            StringAssert.StartsWith(vm.TextoKitsMontables, "Se pueden montar 0 kits con lo disponible en ALG (2 contando los demás almacenes)");
            StringAssert.Contains(vm.TextoKitsMontables, "Falta primero el B (NOMBRE B): hay 0 y cada kit lleva 1");
        }

        [TestMethod]
        public async Task KitsMontables_ElTotalNuncaEsMenorQueElDeMiAlmacen()
        {
            // El total de la empresa no cuenta lo que está viniendo por reposición; el de mi almacén sí
            var (vm, lineas) = await KitCargado(Disponible("A", 4, 0, 0, total: 0), Disponible("B", 2, 0, 0, total: 2));

            Assert.AreEqual(4, lineas[0].DisponibleTodosLosAlmacenes);
            Assert.AreEqual("Se pueden montar 2 kits con lo disponible en ALG", vm.TextoKitsMontables);
        }

        [TestMethod]
        public async Task ColorPorLinea_VerdeEnMiAlmacen_RosaContandoLosDemas_RojoSiNoHay()
        {
            // Un kit: A necesita 2, B necesita 1
            var (vm, _) = CrearViewModel();
            var verde = Componente("A", 2);
            var rosa = Componente("B", 1);
            var rojo = Componente("C", 3);
            var disponibles = vm.ServicioDisponibles;
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(new List<DisponibleProducto>
            {
                Disponible("A", 2, 0, 0), Disponible("B", 0, 1, 0), Disponible("C", 1, 1, 0)
            });
            vm.ProductosKit = new List<KitContienePerteneceModel> { verde, rosa, rojo };

            await vm.CargarDisponiblesKitAsync();

            Assert.AreEqual(Brushes.Green, verde.ColorStock);
            Assert.AreEqual(Brushes.DeepPink, rosa.ColorStock);
            Assert.AreEqual(Brushes.Red, rojo.ColorStock);
        }

        [TestMethod]
        public async Task Naranja_SiHayStockFisicoComprometido_YNuncaAzulPorqueLaApiNoTraeLoPendiente()
        {
            // Carlos (02/12/26): el naranja vuelve. A necesita 2: disponible 0 en todos, pero en ALG hay 3 físicas comprometidas
            var (vm, disponibles) = CrearViewModel();
            var a = Componente("A", 2);
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(new List<DisponibleProducto>
            {
                new DisponibleProducto
                {
                    Producto = "A", CantidadDisponibleTotal = 0,
                    Almacenes = new List<DisponibleAlmacen>
                    {
                        new DisponibleAlmacen { Almacen = "ALG", Stock = 3, PendienteEntregar = 3, CantidadDisponible = 0 },
                        new DisponibleAlmacen { Almacen = "REI", Stock = 0, CantidadDisponible = 0 }
                    }
                }
            });
            vm.ProductosKit = new List<KitContienePerteneceModel> { a };

            await vm.CargarDisponiblesKitAsync();

            Assert.AreEqual(3, a.StockFisico);
            Assert.AreEqual(Brushes.DarkOrange, a.ColorStock);
            StringAssert.StartsWith(a.TextoColorStock, "Naranja:");
            StringAssert.Contains(a.AyudaDisponibleConColor, "Disponible por almacén:", "El tooltip lleva el significado del color y el desglose");

            vm.CantidadKitMontar = 2; // necesita 4 y solo hay 3 físicas: rojo, sin hablar de lo pendiente de recibir

            Assert.AreEqual(Brushes.Red, a.ColorStock);
            Assert.IsFalse(a.TextoColorStock.Contains("pendiente de recibir"));
        }

        [TestMethod]
        public async Task CambiarLosKitsAMontar_RecalculaLosColores()
        {
            var (vm, lineas) = await KitCargado(Disponible("A", 4, 2, 0), Disponible("B", 5, 0, 0));
            Assert.AreEqual(Brushes.Green, lineas[0].ColorStock, "1 kit: A necesita 2 y hay 4");

            vm.CantidadKitMontar = 3; // A necesita 6: en ALG hay 4, entre todos 6

            Assert.AreEqual(Brushes.DeepPink, lineas[0].ColorStock);
            Assert.AreEqual(Brushes.Green, lineas[1].ColorStock, "B necesita 3 y hay 5");

            vm.CantidadKitMontar = 4; // A necesita 8: no hay ni entre todos

            Assert.AreEqual(Brushes.Red, lineas[0].ColorStock);
            Assert.AreEqual(Brushes.Green, lineas[1].ColorStock, "B necesita 4 y hay 5");
            Assert.AreEqual("Se pueden montar 2 kits con lo disponible en ALG (3 contando los demás almacenes)", vm.TextoKitsMontables,
                "lo que se puede montar no depende de cuántos se quieran montar");
        }

        [TestMethod]
        public async Task Desmontando_NoHayColoresDeFalta()
        {
            var (vm, lineas) = await KitCargado(Disponible("A", 0, 0, 0), Disponible("B", 0, 0, 0));
            Assert.AreEqual(Brushes.Red, lineas[0].ColorStock);

            vm.CantidadKitMontar = -2;

            Assert.AreEqual(SystemColors.ControlTextBrush, lineas[0].ColorStock);
            Assert.AreEqual(SystemColors.ControlTextBrush, lineas[1].ColorStock);
        }

        [TestMethod]
        public async Task LasLineasPertenece_NoSePintanNiCuentan()
        {
            var (vm, disponibles) = CrearViewModel();
            var pertenece = new KitContienePerteneceModel { ContienePertenece = "Pertenece", ProductoId = "K", Nombre = "OTRO KIT", Cantidad = 1 };
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(new List<DisponibleProducto> { Disponible("A", 3, 0, 0), Disponible("K", 0, 0, 0) });
            vm.ProductosKit = new List<KitContienePerteneceModel> { Componente("A", 1), pertenece };

            await vm.CargarDisponiblesKitAsync();

            Assert.AreEqual(SystemColors.ControlTextBrush, pertenece.ColorStock);
            Assert.AreEqual(0, pertenece.Disponible, "el disponible sí se enseña");
            Assert.AreEqual("Se pueden montar 3 kits con lo disponible en ALG", vm.TextoKitsMontables);
        }

        [TestMethod]
        public async Task SiFallaLaApi_LaPestannaComoSiempre()
        {
            var (vm, disponibles) = CrearViewModel();
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(Task.FromResult<List<DisponibleProducto>>(null!));
            vm.ProductosKit = new List<KitContienePerteneceModel> { Componente("A", 1) };

            await vm.CargarDisponiblesKitAsync();

            Assert.IsNull(vm.ProductosKit[0].Disponible);
            Assert.AreEqual(SystemColors.ControlTextBrush, vm.ProductosKit[0].ColorStock);
            Assert.IsNull(vm.TextoKitsMontables);
            Assert.IsFalse(vm.HayTextoKitsMontables);
        }

        [TestMethod]
        public async Task OtroProductoEnPantalla_LaRespuestaViejaNoSePinta()
        {
            var (vm, disponibles) = CrearViewModel();
            var lenta = new TaskCompletionSource<List<DisponibleProducto>>();
            A.CallTo(() => disponibles.Leer(A<IEnumerable<string>>._)).Returns(lenta.Task);
            var viejas = new List<KitContienePerteneceModel> { Componente("A", 1) };
            vm.ProductosKit = viejas;
            Task carga = vm.CargarDisponiblesKitAsync();

            vm.ProductosKit = new List<KitContienePerteneceModel> { Componente("Z", 1) };
            lenta.SetResult(new List<DisponibleProducto> { Disponible("A", 5, 0, 0) });
            await carga;

            Assert.IsNull(viejas[0].Disponible);
            Assert.IsNull(vm.TextoKitsMontables);
        }

        [TestMethod]
        public void ServicioDisponibles_Url()
        {
            Assert.AreEqual("Productos/Disponibles?productos=A%2CB", ServicioDisponiblesProductos.Url(new[] { " A ", "B", "a", "" }));
            Assert.IsNull(ServicioDisponiblesProductos.Url(new string[0]));
        }
    }
}

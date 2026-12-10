using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Models;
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
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace PlantillaVentaTests
{
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): en el primer pedido de cada cliente la plantilla propone una unidad del producto de bienvenida
    /// (el planning 39322) al 100 %. Se pregunta UNA vez por cliente; si el vendedor la quita, no vuelve; con otro cliente se quita la
    /// del anterior y se pregunta por el nuevo; 204 o error = nada; al modificar un pedido con la plantilla, nada.
    /// </summary>
    [TestClass]
    public class RegaloPrimerPedidoPlantillaTests
    {
        private const string PLANNING = "39322";
        private const string MOTIVO = "Regalo de bienvenida por su primer pedido";

        /// <summary>El JSON que contesta HOY la API (desde el 03/12/26 sin «HayStock» ni «AvisoStock»: sin disponible, 204).</summary>
        private const string JSON_API = "{\"Producto\":\"39322\",\"Texto\":\"PLANNING NV\",\"Cantidad\":1,\"Precio\":4.0,\"Descuento\":1.0," +
            "\"AplicarDescuento\":true,\"Iva\":\"G21\",\"Familia\":\"NV\",\"Grupo\":\"COS\",\"Subgrupo\":\"MMP\"," +
            "\"Motivo\":\"Regalo de bienvenida por su primer pedido\",\"Almacen\":\"ALG\",\"Disponible\":7}";

        private static RegaloPrimerPedidoDTO Regalo(string avisoApi = null) => new RegaloPrimerPedidoDTO
        {
            Producto = PLANNING,
            Texto = "PLANNING NV",
            Cantidad = 1,
            Precio = 4M,
            Descuento = 1M,
            AplicarDescuento = true,
            Iva = "G21",
            Familia = "NV",
            Grupo = "COS",
            Subgrupo = "MMP",
            Motivo = MOTIVO,
            Almacen = "ALG",
            Disponible = 25,
            AvisoStock = avisoApi
        };

        private static (PlantillaVentaViewModel vm, IServicioRegaloPrimerPedido regalos, IServicioDialogos dialogos) CrearViewModel(RegaloPrimerPedidoDTO regalo)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            // Una dirección que no contesta: el precio y el stock que se piden al actualizar la línea fallan dentro de su Try
            A.CallTo(() => configuracion.servidorAPI).Returns("http://127.0.0.1:9/api/");
            A.CallTo(() => configuracion.LeerParametroSync(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AlmacenRuta)).Returns("ALG");
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            IPlantillaVentaService servicio = A.Fake<IPlantillaVentaService>();
            A.CallTo(() => servicio.BuscarLineaProducto(A<string>._, A<string>._)).Returns(Task.FromResult<LineaPlantillaVenta>(null));
            var vm = new PlantillaVentaViewModel(A.Fake<IAbridorPedidos>(), A.Fake<IServicioNavegacion>(), configuracion, servicio,
                new WeakReferenceMessenger(), dialogos, A.Fake<IPedidoVentaService>(), A.Fake<IBorradorPlantillaVentaService>(),
                A.Fake<IServicioAutenticacion>());
            vm.ListaFiltrableProductos.ListaOriginal = new ObservableCollection<IFiltrableItem>();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "42197", contacto = "0", iva = "G21", cifNif = "12345678A" };

            IServicioRegaloPrimerPedido regalos = A.Fake<IServicioRegaloPrimerPedido>();
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult(regalo));
            vm.ServicioRegaloPrimerPedido = regalos;
            return (vm, regalos, dialogos);
        }

        private static LineaPlantillaVenta LineaRegalo(PlantillaVentaViewModel vm)
            => vm.ListaFiltrableProductos.ListaOriginal.OfType<LineaPlantillaVenta>().SingleOrDefault(l => l.producto == PLANNING);

        [TestMethod]
        public async Task ClienteNuevo_SeProponeUnaVez_ConUnaUnidadAl100YElMotivo()
        {
            var (vm, regalos, _) = CrearViewModel(Regalo());

            await vm.ProponerRegaloBienvenidaAsync();
            await vm.ProponerRegaloBienvenidaAsync(); // otra vez el mismo cliente (cambiar de página, recalcular...): no se pregunta

            A.CallTo(() => regalos.Leer("1", "42197", "0", A<string>._, 0)).MustHaveHappenedOnceExactly();
            LineaPlantillaVenta linea = vm.listaProductosPedido.Single();
            Assert.AreEqual(PLANNING, linea.producto);
            Assert.AreEqual("PLANNING NV", linea.texto);
            Assert.AreEqual(1, linea.cantidad);
            Assert.AreEqual(4M, linea.precio);
            Assert.AreEqual(1M, linea.descuento);
            Assert.AreEqual(1M, linea.descuentoProducto);
            Assert.IsTrue(linea.aplicarDescuento);
            Assert.AreEqual(MOTIVO, linea.motivoDescuento);
            Assert.IsTrue(linea.esRegaloBienvenida);
            Assert.AreEqual(0M, linea.baseImponible, "Va de regalo");
            StringAssert.Contains(linea.ayudaMotivoDescuento, "quite la línea");
            Assert.IsNull(linea.avisoRegaloBienvenida, "Sin aviso de la API no hay aviso");
            Assert.IsTrue(vm.HayRegaloBienvenida);
            StringAssert.StartsWith(vm.TextoRegaloBienvenida, MOTIVO);
            Assert.IsFalse(vm.HayAvisoStockRegaloBienvenida);
        }

        [TestMethod]
        public async Task QuitadaPorElVendedor_NoVuelve()
        {
            var (vm, regalos, _) = CrearViewModel(Regalo());
            await vm.ProponerRegaloBienvenidaAsync();
            LineaPlantillaVenta linea = LineaRegalo(vm);

            linea.cantidad = 0;
            vm.cmdActualizarProductosPedido.Execute(linea);
            await vm.ProponerRegaloBienvenidaAsync(); // el mismo cliente vuelto a pedir

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, linea.cantidad);
            Assert.AreEqual(0, vm.listaProductosPedido.Count);
            Assert.IsFalse(vm.HayRegaloBienvenida, "Quitado, se va la frase");
        }

        [TestMethod]
        public void Recalcular_ConservaElMotivoYEl100DelRegalo_YLaLineaNormalTomaElDeLaApi()
        {
            var regalo = new LineaPlantillaVenta { producto = PLANNING, precio = 4M };
            PlantillaVentaViewModel.PrepararLineaRegaloBienvenida(regalo, Regalo());
            regalo.descuento = 0M; // lo que dejaría el recálculo si la API diera otro descuento

            PlantillaVentaViewModel.AplicarMotivoTrasRecalcular(regalo, null, 1M);

            Assert.AreEqual(MOTIVO, regalo.motivoDescuento);
            Assert.AreEqual(1M, regalo.descuento);

            var normal = new LineaPlantillaVenta { producto = "44709", precio = 10M, descuento = 0.2M };
            PlantillaVentaViewModel.AplicarMotivoTrasRecalcular(normal, "Descuento por Outlet", 0.2M);
            Assert.AreEqual("Descuento por Outlet", normal.motivoDescuento);
        }

        [TestMethod]
        public async Task OtroCliente_SeQuitaLaDelAnterior_YSePreguntaPorElNuevo()
        {
            var (vm, regalos, _) = CrearViewModel(Regalo());
            await vm.ProponerRegaloBienvenidaAsync();
            LineaPlantillaVenta anterior = LineaRegalo(vm);
            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult<RegaloPrimerPedidoDTO>(null));

            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "15191", contacto = "0", iva = "G21", cifNif = "B12345678" };
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, anterior.cantidad, "La del cliente anterior se quita");
            Assert.AreEqual(0, vm.listaProductosPedido.Count);
            Assert.IsFalse(vm.HayRegaloBienvenida);

            // Y otro cliente nuevo: vuelve a proponerse
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "42198", contacto = "0", iva = "G21", cifNif = "12345679B" };
            await vm.ProponerRegaloBienvenidaAsync();
            A.CallTo(() => regalos.Leer("1", "42198", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.listaProductosPedido.Single(l => l.producto == PLANNING).cantidad);
        }

        [TestMethod]
        public async Task RespuestaTardiaDelClienteAnterior_SeDescarta()
        {
            var (vm, regalos, _) = CrearViewModel(null);
            var pendiente = new TaskCompletionSource<RegaloPrimerPedidoDTO>();
            A.CallTo(() => regalos.Leer("1", "42197", A<string>._, A<string>._, A<int>._)).Returns(pendiente.Task);

            Task primera = vm.ProponerRegaloBienvenidaAsync();
            vm._clienteSeleccionado = new ClienteJson { empresa = "1", cliente = "15191", contacto = "0", iva = "G21", cifNif = "B12345678" };
            await vm.ProponerRegaloBienvenidaAsync(); // este no tiene regalo (null)
            pendiente.SetResult(Regalo());
            await primera;

            Assert.AreEqual(0, vm.ListaFiltrableProductos.ListaOriginal.Count, "El regalo del 42197 no entra en el pedido del 15191");
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public async Task SinRegalo_204_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = CrearViewModel(null);

            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.ListaFiltrableProductos.ListaOriginal.Count);
            Assert.IsFalse(vm.HayRegaloBienvenida);
            A.CallTo(dialogos).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ErrorDelServicio_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = CrearViewModel(null);
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).Returns(Task.FromException<RegaloPrimerPedidoDTO>(new InvalidOperationException("caído")));

            await vm.ProponerRegaloBienvenidaAsync();

            Assert.AreEqual(0, vm.ListaFiltrableProductos.ListaOriginal.Count);
            A.CallTo(dialogos).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ModificandoUnPedidoConLaPlantilla_NoSePropone()
        {
            var (vm, regalos, _) = CrearViewModel(Regalo());
            vm.NumeroPedidoEnEdicion = 932100;

            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.AreEqual(0, vm.ListaFiltrableProductos.ListaOriginal.Count);
        }

        [TestMethod]
        public async Task ElJsonDeHoyDeLaApi_SinAvisoDeStock()
        {
            // Regresión 10/12/26: la API ya no manda HayStock y salía siempre «Ahora no hay stock…» en naranja
            var (vm, _, _) = CrearViewModel(Newtonsoft.Json.JsonConvert.DeserializeObject<RegaloPrimerPedidoDTO>(JSON_API));

            await vm.ProponerRegaloBienvenidaAsync();

            LineaPlantillaVenta linea = LineaRegalo(vm);
            Assert.AreEqual(1, linea.cantidad);
            Assert.IsNull(linea.avisoRegaloBienvenida);
            Assert.IsFalse(vm.HayAvisoStockRegaloBienvenida);
            Assert.IsNull(vm.AvisoStockRegaloBienvenida);
            Assert.IsTrue(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public async Task ConAvisoDeLaApi_SeEnsenaTalCual()
        {
            var (vm, _, _) = CrearViewModel(Regalo(avisoApi: "Quedan pocas unidades."));

            await vm.ProponerRegaloBienvenidaAsync();

            LineaPlantillaVenta linea = LineaRegalo(vm);
            Assert.AreEqual("Quedan pocas unidades.", linea.avisoRegaloBienvenida);
            Assert.IsTrue(vm.HayAvisoStockRegaloBienvenida);
            Assert.AreEqual(linea.avisoRegaloBienvenida, vm.AvisoStockRegaloBienvenida);
        }

        [TestMethod]
        public async Task ElVendedorYaLoHabiaMetido_NoSeToca()
        {
            var (vm, _, _) = CrearViewModel(Regalo());
            var suya = new LineaPlantillaVenta { producto = PLANNING, texto = "PLANNING NV", cantidad = 3, precio = 4M, descuento = 0M };
            vm.ListaFiltrableProductos.ListaOriginal.Add(suya);

            await vm.ProponerRegaloBienvenidaAsync();

            Assert.AreEqual(3, suya.cantidad);
            Assert.AreEqual(0M, suya.descuento);
            Assert.IsFalse(suya.esRegaloBienvenida);
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public void LineaRegalo_NoSeGuardaLaMarcaEnElBorrador()
        {
            var linea = new LineaPlantillaVenta { producto = PLANNING, precio = 4M };
            PlantillaVentaViewModel.PrepararLineaRegaloBienvenida(linea, Regalo(avisoApi: "Quedan pocas unidades."));

            string json = Newtonsoft.Json.JsonConvert.SerializeObject(linea);

            Assert.IsFalse(json.Contains("esRegaloBienvenida"));
            Assert.IsFalse(json.Contains("Quedan pocas unidades"));
            Assert.IsFalse(json.Contains(MOTIVO));
        }
    }
}

using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProductoPedido = Nesto.Modulos.PedidoVenta.PedidoVentaModel.Producto;

namespace PedidoVentaTests
{
    /// <summary>
    /// NestoAPI#912 (Carlos 03/12/26): «Iniciar Pedido Nuevo» en la ventana de pedidos. Al ponerle cliente a un pedido nuevo sin
    /// guardar se pregunta UNA vez por el regalo de bienvenida y, si lo hay, entra una línea con 1 unidad al 100 % y el motivo. Se puede
    /// quitar y no vuelve; con otro cliente se quita la del anterior y se pregunta por el nuevo; 204 o error = nada; en un pedido
    /// guardado, nada.
    /// </summary>
    [TestClass]
    public class RegaloPrimerPedidoDetalleTests
    {
        private const string PLANNING = "39322";
        private const string MOTIVO = "Regalo de bienvenida por su primer pedido";

        /// <summary>El JSON que contesta HOY la API (desde el 03/12/26 sin «HayStock» ni «AvisoStock»: sin disponible, 204).</summary>
        private const string JSON_API = "{\"Producto\":\"39322\",\"Texto\":\"PLANNING NV\",\"Cantidad\":1,\"Precio\":4.0,\"Descuento\":1.0," +
            "\"AplicarDescuento\":true,\"Iva\":\"G21\",\"Familia\":\"NV\",\"Grupo\":\"COS\",\"Subgrupo\":\"MMP\"," +
            "\"Motivo\":\"Regalo de bienvenida por su primer pedido\",\"Almacen\":\"ALG\",\"Disponible\":7}";

        private const string OTRO = "17404";

        private static RegaloPrimerPedidoDTO Regalo(string avisoApi = null) => new RegaloPrimerPedidoDTO
        {
            Producto = PLANNING,
            Texto = "PLANNING NV",
            Cantidad = 1,
            Precio = 4M,
            Descuento = 1M,
            AplicarDescuento = true,
            Iva = "G21",
            Grupo = "COS",
            Subgrupo = "MMP",
            Motivo = MOTIVO,
            Almacen = "ALG",
            Disponible = 25,
            AvisoStock = avisoApi
        };

        private static (DetallePedidoViewModel vm, IServicioRegaloPrimerPedido regalos, IServicioDialogos dialogos) Vm(RegaloPrimerPedidoDTO regalo, IPedidoVentaService servicio = null)
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio ?? A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioFechaEntregaAgencia = A.Fake<IServicioFechaEntregaAgencia>();
            vm.ServicioChequesRegalo = A.Fake<IServicioChequesRegalo>();
            vm.AlmacenUsuario = "ALG";
            vm.FormaVentaUsuario = "DIR";
            IServicioRegaloPrimerPedido regalos = A.Fake<IServicioRegaloPrimerPedido>();
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult(regalo));
            vm.ServicioRegaloPrimerPedido = regalos;
            return (vm, regalos, dialogos);
        }

        private static PedidoVentaWrapper PedidoNuevo(string cliente = "") => new PedidoVentaWrapper(new PedidoVentaDTO
        {
            empresa = "1",
            numero = 0,
            cliente = cliente,
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>()
        });

        private static LineaPedidoVentaWrapper LineaRegalo(DetallePedidoViewModel vm) => vm.pedido.Lineas.SingleOrDefault(l => l.Producto == PLANNING);

        [TestMethod]
        public async Task PedidoNuevo_AlPonerleCliente_SeProponeUnaVez()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo(); // «Iniciar Pedido Nuevo»: todavía sin cliente, no se pregunta
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustNotHaveHappened();

            vm.pedido.cliente = "42197";
            await vm.ProponerRegaloBienvenidaAsync(); // otra vez (p. ej. al cambiar el contacto): no se vuelve a preguntar

            A.CallTo(() => regalos.Leer("1", "42197", A<string>._, "ALG", 0)).MustHaveHappenedOnceExactly();
            LineaPedidoVentaWrapper linea = LineaRegalo(vm);
            Assert.IsNotNull(linea);
            Assert.AreEqual((short)1, linea.Cantidad);
            Assert.AreEqual(1M, linea.DescuentoProducto);
            Assert.IsTrue(linea.AplicarDescuento);
            Assert.AreEqual(4M, linea.Model.PrecioUnitario);
            Assert.AreEqual("PLANNING NV", linea.Model.texto);
            Assert.AreEqual((byte?)1, linea.tipoLinea);
            Assert.AreEqual((short)1, linea.estado);
            Assert.AreEqual("ALG", linea.Almacen);
            Assert.AreEqual("DIR", linea.formaVenta);
            Assert.AreEqual(MOTIVO, linea.MotivoDescuento);
            Assert.IsTrue(linea.EsRegaloBienvenida);
            StringAssert.Contains(linea.AyudaMotivoDescuento, "quite la línea");
            Assert.AreEqual(0M, linea.BaseImponible, "Va de regalo");
            Assert.IsTrue(vm.pedido.Model.Lineas.Contains(linea.Model), "Va en el pedido que se manda");
            Assert.IsTrue(vm.HayRegaloBienvenida);
            StringAssert.StartsWith(vm.TextoRegaloBienvenida, MOTIVO);
            Assert.IsTrue(vm.QuitarRegaloBienvenidaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Quitada_NoVuelve()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");
            Assert.IsNotNull(LineaRegalo(vm));

            vm.QuitarRegaloBienvenidaCommand.Execute(null);
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm));
            Assert.IsFalse(vm.pedido.Model.Lineas.Any(l => l.Producto == PLANNING));
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public async Task BorradaEnLaRejilla_NoVuelveYSeVaLaFrase()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");

            vm.pedido.Lineas.Remove(LineaRegalo(vm));
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm));
            Assert.IsFalse(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public void OtroCliente_SeQuitaLaDelAnterior_YSePreguntaPorElNuevo()
        {
            var (vm, regalos, _) = Vm(Regalo());
            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).Returns(Task.FromResult<RegaloPrimerPedidoDTO>(null));
            vm.pedido = PedidoNuevo("42197");
            Assert.IsNotNull(LineaRegalo(vm));

            vm.pedido.cliente = "15191";

            A.CallTo(() => regalos.Leer("1", "15191", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(LineaRegalo(vm), "La del cliente anterior se quita");
            Assert.IsFalse(vm.HayRegaloBienvenida);

            vm.pedido.cliente = "42198";
            A.CallTo(() => regalos.Leer("1", "42198", A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(LineaRegalo(vm));
        }

        [TestMethod]
        public void SinRegalo_204_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = Vm(null);

            vm.pedido = PedidoNuevo("42197");

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, vm.pedido.Lineas.Count);
            Assert.IsFalse(vm.HayRegaloBienvenida);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ErrorDelServicio_NoSeAnadeNadaNiSeAvisa()
        {
            var (vm, regalos, dialogos) = Vm(null);
            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._))
                .Returns(Task.FromException<RegaloPrimerPedidoDTO>(new InvalidOperationException("caído")));

            vm.pedido = PedidoNuevo("42197");

            Assert.AreEqual(0, vm.pedido.Lineas.Count);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task PedidoGuardado_NoSePropone()
        {
            var (vm, regalos, _) = Vm(Regalo());
            PedidoVentaWrapper guardado = PedidoNuevo("42197");
            guardado.numero = 932100;

            vm.pedido = guardado;
            await vm.ProponerRegaloBienvenidaAsync();

            A.CallTo(() => regalos.Leer(A<string>._, A<string>._, A<string>._, A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.AreEqual(0, vm.pedido.Lineas.Count);
        }

        [TestMethod]
        public void OtroPedidoNuevoDelMismoCliente_SeVuelveAPreguntar()
        {
            var (vm, regalos, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("42197");
            vm.pedido = PedidoNuevo("42197"); // cancelado y vuelto a empezar: es otro pedido

            A.CallTo(() => regalos.Leer("1", "42197", A<string>._, A<string>._, A<int>._)).MustHaveHappenedTwiceExactly();
            Assert.IsNotNull(LineaRegalo(vm));
        }

        [TestMethod]
        public void ElJsonDeHoyDeLaApi_SinAvisoDeStock()
        {
            // Regresión 10/12/26: la API ya no manda HayStock y salía siempre «Ahora no hay stock…» en naranja, en la línea y encima
            var (vm, _, _) = Vm(Newtonsoft.Json.JsonConvert.DeserializeObject<RegaloPrimerPedidoDTO>(JSON_API));

            vm.pedido = PedidoNuevo("99001");

            LineaPedidoVentaWrapper linea = LineaRegalo(vm);
            Assert.IsNotNull(linea);
            Assert.IsNull(linea.AvisoRegaloBienvenida);
            Assert.IsNull(vm.AvisoStockRegaloBienvenida);
            Assert.IsFalse(vm.HayAvisoStockRegaloBienvenida);
            Assert.IsTrue(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public void ConAvisoDeLaApi_SeEnsenaTalCual()
        {
            var (vm, _, _) = Vm(Regalo(avisoApi: "Quedan pocas unidades."));

            vm.pedido = PedidoNuevo("99001");

            Assert.AreEqual("Quedan pocas unidades.", LineaRegalo(vm).AvisoRegaloBienvenida);
            Assert.IsTrue(vm.HayAvisoStockRegaloBienvenida);
        }

        private static IPedidoVentaService ServicioConProductos()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.cargarProducto("1", OTRO, A<string>._, A<string>._, A<short>._))
                .Returns(Task.FromResult(new ProductoPedido { producto = OTRO, nombre = "OTRO PRODUCTO", precio = 10M, aplicarDescuento = true, descuento = 0M, iva = "G21" }));
            A.CallTo(() => servicio.cargarProducto("1", PLANNING, A<string>._, A<string>._, A<short>._))
                .Returns(Task.FromResult(new ProductoPedido { producto = PLANNING, nombre = "PLANNING NV", precio = 4M, aplicarDescuento = true, descuento = 0M, iva = "G21" }));
            return servicio;
        }

        private static void ComprobarRegaloIntacto(DetallePedidoViewModel vm, LineaPedidoVentaWrapper regalo)
        {
            Assert.AreEqual(PLANNING, regalo.Producto);
            Assert.AreEqual("PLANNING NV", regalo.Model.texto);
            Assert.AreEqual(4M, regalo.Model.PrecioUnitario);
            Assert.AreEqual(1M, regalo.DescuentoProducto, "Sigue al 100 %");
            Assert.AreEqual(MOTIVO, regalo.MotivoDescuento);
            Assert.AreEqual(0M, regalo.BaseImponible);
            Assert.IsTrue(vm.HayRegaloBienvenida);
        }

        [TestMethod]
        public async Task LeerOtroProductoSobreElRegalo_VaAUnaLineaNueva_YElRegaloSeQueda()
        {
            // Regresión 10/12/26: leer un código de barras sobre la fila del regalo pisaba producto, precio y descuento
            var (vm, _, _) = Vm(Regalo(), ServicioConProductos());
            vm.pedido = PedidoNuevo("99001");
            LineaPedidoVentaWrapper regalo = LineaRegalo(vm);

            await vm.CargarDatosProductoEnLinea(regalo, OTRO, 1, false);

            Assert.AreEqual(2, vm.pedido.Lineas.Count);
            ComprobarRegaloIntacto(vm, regalo);
            LineaPedidoVentaWrapper nueva = vm.pedido.Lineas.Single(l => l.Producto == OTRO);
            Assert.IsFalse(nueva.EsRegaloBienvenida);
            Assert.AreEqual((short)1, nueva.Cantidad);
            Assert.AreEqual(10M, nueva.Model.PrecioUnitario);
            Assert.AreEqual("OTRO PRODUCTO", nueva.Model.texto);
            Assert.AreEqual("ALG", nueva.Almacen);
            Assert.AreEqual(2, vm.pedido.Model.Lineas.Count, "Las dos van en el pedido que se manda");
            Assert.IsTrue(vm.pedido.Model.Lineas.Contains(regalo.Model));
            Assert.IsTrue(vm.pedido.Model.Lineas.Contains(nueva.Model));
        }

        [TestMethod]
        public async Task ElegirOtroProductoEnElBuscadorSobreElRegalo_VaAUnaLineaNueva()
        {
            var (vm, _, _) = Vm(Regalo(), ServicioConProductos());
            vm.pedido = PedidoNuevo("99001");
            LineaPedidoVentaWrapper regalo = LineaRegalo(vm);
            vm.lineaActual = regalo;

            await vm.InsertarProductoAsync(OTRO);

            Assert.AreEqual(2, vm.pedido.Lineas.Count);
            ComprobarRegaloIntacto(vm, regalo);
            Assert.AreEqual(OTRO, vm.lineaActual.Producto, "La línea actual pasa a la nueva");
            Assert.AreEqual(2, vm.pedido.Model.Lineas.Count);
        }

        [TestMethod]
        public async Task ElMismoProductoDelRegalo_NoLoRecalcula()
        {
            var (vm, _, _) = Vm(Regalo(), ServicioConProductos());
            vm.pedido = PedidoNuevo("99001");
            LineaPedidoVentaWrapper regalo = LineaRegalo(vm);

            await vm.CargarDatosProductoEnLinea(regalo, PLANNING, 1, true);

            Assert.AreEqual(1, vm.pedido.Lineas.Count);
            ComprobarRegaloIntacto(vm, regalo);
        }

        [TestMethod]
        public async Task OtroProductoEnUnaLineaNormal_ComoSiempre()
        {
            var (vm, _, _) = Vm(Regalo(), ServicioConProductos());
            vm.pedido = PedidoNuevo("99001");
            var normal = new LineaPedidoVentaWrapper();
            vm.pedido.Lineas.Add(normal);

            await vm.CargarDatosProductoEnLinea(normal, OTRO, 1, false);

            Assert.AreEqual(2, vm.pedido.Lineas.Count);
            Assert.AreEqual(OTRO, normal.Producto);
        }

        [TestMethod]
        public void SiLaLineaDelRegaloYaNoTieneSuProducto_NoHayRegalo()
        {
            var (vm, _, _) = Vm(Regalo());
            vm.pedido = PedidoNuevo("99001");
            Assert.IsTrue(vm.HayRegaloBienvenida);

            LineaRegalo(vm).Producto = OTRO; // pisada por cualquier camino que no sea los protegidos

            Assert.IsFalse(vm.HayRegaloBienvenida, "La frase no puede seguir diciendo que el regalo está");
            Assert.IsNull(vm.TextoRegaloBienvenida);
        }

        [TestMethod]
        public void LaLineaDelRegalo_VaArriba_AunqueYaHubieraLineas()
        {
            // Lo que se lee con el lector va hacia abajo: el regalo, arriba, nunca está en ese camino
            var (vm, _, _) = Vm(Regalo());
            PedidoVentaWrapper pedido = PedidoNuevo();
            vm.pedido = pedido;
            var tecleada = new LineaPedidoVentaWrapper(new LineaPedidoVentaDTO { tipoLinea = 1, Producto = OTRO, Cantidad = 1, estado = 1 });
            pedido.Lineas.Add(tecleada);

            pedido.cliente = "99001";

            Assert.AreEqual(2, pedido.Lineas.Count);
            Assert.IsTrue(pedido.Lineas[0].EsRegaloBienvenida);
            Assert.AreSame(tecleada, pedido.Lineas[1]);
            Assert.AreSame(pedido.Lineas[0].Model, pedido.Model.Lineas.First(), "En el mismo orden en lo que se manda");
            Assert.IsTrue(pedido.Lineas[0].ProductoFijo);
            Assert.IsFalse(tecleada.ProductoFijo);
        }
    }
}

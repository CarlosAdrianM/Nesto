using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Nesto#552 (sugerencia 717, Manuel): pantalla «Pendientes de entregar», de solo lectura, servida por
    /// GET api/PedidosVenta/PendientesEntregar.
    /// </summary>
    [TestClass]
    public class PendientesEntregarViewModelTests
    {
        private IPedidoVentaService servicio;
        private IAbridorPedidos abridor;
        private IServicioDialogos dialogos;
        private IConfiguracion configuracion;
        private PendientesEntregarViewModel vm;

        [TestInitialize]
        public void Setup()
        {
            servicio = A.Fake<IPedidoVentaService>();
            abridor = A.Fake<IAbridorPedidos>();
            dialogos = A.Fake<IServicioDialogos>();
            configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, A<string>._)).Returns(Task.FromResult<string>(null));
            vm = new PendientesEntregarViewModel(servicio, abridor, dialogos, configuracion);
        }

        private static LineaPendienteEntregar Linea(int pedido, string producto, decimal bruto, string nombre = "PELUQUERÍA")
            => new LineaPendienteEntregar { Pedido = pedido, Producto = producto, Bruto = bruto, NombreCliente = nombre, Cliente = "1000", Almacen = "ALG" };

        private void Devuelve(params LineaPendienteEntregar[] lineas)
        {
            A.CallTo(() => servicio.LeerPendientesEntregar(A<string>._, A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new List<LineaPendienteEntregar>(lineas)));
        }

        [TestMethod]
        public void AlCrearse_TituloYTodosLosAlmacenes()
        {
            Assert.AreEqual("Pendientes de entregar", vm.Titulo);
            Assert.AreEqual(PendientesEntregarViewModel.TODOS_LOS_ALMACENES, vm.Almacen);
            CollectionAssert.Contains(vm.Almacenes, "REI");
        }

        [TestMethod]
        public async Task Cargar_SinFiltros_PideTodoALaApi()
        {
            Devuelve();

            await vm.CargarAsync();

            A.CallTo(() => servicio.LeerPendientesEntregar("1", null, null, null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Cargar_ConFiltros_LosMandaRecortados()
        {
            Devuelve();
            vm.Almacen = "REI";
            vm.Producto = " 45958 ";
            vm.Vendedor = "ASH ";

            await vm.CargarAsync();

            A.CallTo(() => servicio.LeerPendientesEntregar("1", "REI", "45958", "ASH")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Cargar_RellenaLaRejillaYLosTotales()
        {
            Devuelve(Linea(1, "45958", 10M), Linea(2, "17404", 5.5M));

            await vm.CargarAsync();

            Assert.AreEqual(2, vm.ListaLineas.Lista.Count);
            Assert.AreEqual(2, vm.NumeroLineas);
            Assert.AreEqual(15.5M, vm.TotalBruto);
            Assert.IsNull(vm.ListaLineas.ElementoSeleccionado, "No debe seleccionar la primera línea por su cuenta");
        }

        [TestMethod]
        public async Task FiltroDeTexto_ReduceLasLineasYLosTotales()
        {
            Devuelve(Linea(1, "45958", 10M, "PELUQUERÍA MANUELA"), Linea(2, "17404", 5.5M, "ESTÉTICA LUISA"));
            await vm.CargarAsync();

            vm.ListaLineas.Filtro = "luisa";

            Assert.AreEqual(1, vm.ListaLineas.Lista.Count);
            Assert.AreEqual(1, vm.NumeroLineas);
            Assert.AreEqual(5.5M, vm.TotalBruto);
        }

        [TestMethod]
        public async Task VolverACargar_MantieneElFiltroDeTexto()
        {
            Devuelve(Linea(1, "45958", 10M, "PELUQUERÍA MANUELA"), Linea(2, "17404", 5.5M, "ESTÉTICA LUISA"));
            await vm.CargarAsync();
            vm.ListaLineas.Filtro = "luisa";

            await vm.CargarAsync();

            Assert.AreEqual(1, vm.ListaLineas.Lista.Count);
        }

        [TestMethod]
        public async Task Cargar_SiFallaLaApi_AvisaDeUstedYNoSeQuedaOcupado()
        {
            A.CallTo(() => servicio.LeerPendientesEntregar(A<string>._, A<string>._, A<string>._, A<string>._))
                .ThrowsAsync(new Exception("sin conexión"));

            await vm.CargarAsync();

            A.CallTo(() => dialogos.ShowError(A<string>.That.Contains("sin conexión"))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public void AbrirPedido_AbreElPedidoDeLaLinea()
        {
            vm.AbrirPedidoCommand.Execute(Linea(928000, "45958", 1M));

            A.CallTo(() => abridor.Abrir("1", 928000)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void AbrirPedido_SinLinea_NoHaceNada()
        {
            vm.AbrirPedidoCommand.Execute(null);

            A.CallTo(() => abridor.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ExportarExcel_DescargaConLosFiltrosYAbreElFichero()
        {
            A.CallTo(() => servicio.DescargarPendientesEntregarExcel(A<string>._, A<string>._, A<string>._, A<string>._, A<bool>._))
                .Returns(Task.FromResult(new byte[] { 0x50, 0x4B }));
            string abierto = null;
            vm.AbrirFichero = ruta => abierto = ruta;
            vm.Almacen = "ALC";

            await vm.ExportarExcelAsync();

            A.CallTo(() => servicio.DescargarPendientesEntregarExcel("1", "ALC", null, null, false)).MustHaveHappenedOnceExactly();
            Assert.IsNotNull(abierto);
            StringAssert.EndsWith(abierto, ".xlsx");
            Assert.IsTrue(System.IO.File.Exists(abierto));
            System.IO.File.Delete(abierto);
        }

        // Nesto#628: desde la ficha de producto se llega con el producto y el almacén puestos

        [TestMethod]
        public void AlLlegar_ConProductoYAlmacen_PoneLosFiltrosYCarga()
        {
            Devuelve(Linea(929042, "40442", 10M));

            vm.AlLlegar(new ParametrosNavegacion
            {
                { NavegacionPendientesEntregar.PARAMETRO_PRODUCTO, "40442 " },
                { NavegacionPendientesEntregar.PARAMETRO_ALMACEN, "alg" }
            });

            Assert.AreEqual("40442", vm.Producto);
            Assert.AreEqual("ALG", vm.Almacen);
            A.CallTo(() => servicio.LeerPendientesEntregar("1", "ALG", "40442", null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.NumeroLineas);
        }

        [TestMethod]
        public void AlLlegar_QuitaElVendedorYElFiltroDeTextoDeAntes()
        {
            Devuelve(Linea(929042, "40442", 10M));
            vm.Vendedor = "ASH";
            vm.ListaLineas.Filtro = "NO EXISTE";

            vm.AlLlegar(new ParametrosNavegacion
            {
                { NavegacionPendientesEntregar.PARAMETRO_PRODUCTO, "40442" },
                { NavegacionPendientesEntregar.PARAMETRO_ALMACEN, "REI" }
            });

            A.CallTo(() => servicio.LeerPendientesEntregar("1", "REI", "40442", null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.NumeroLineas);
        }

        [TestMethod]
        public async Task AlLlegar_LosFiltrosSePuedenCambiarDespues()
        {
            Devuelve();
            vm.AlLlegar(new ParametrosNavegacion
            {
                { NavegacionPendientesEntregar.PARAMETRO_PRODUCTO, "40442" },
                { NavegacionPendientesEntregar.PARAMETRO_ALMACEN, "ALG" }
            });

            vm.Almacen = PendientesEntregarViewModel.TODOS_LOS_ALMACENES;
            await vm.CargarAsync();

            A.CallTo(() => servicio.LeerPendientesEntregar("1", null, "40442", null)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void AlLlegar_SinParametros_NoTocaNadaNiCarga()
        {
            vm.Producto = "17404";

            vm.AlLlegar(new ParametrosNavegacion());
            vm.AlLlegar(null);

            Assert.AreEqual("17404", vm.Producto);
            A.CallTo(() => servicio.LeerPendientesEntregar(A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void AbrirPedido_DobleClicEnLaFila_AbreEsePedido()
        {
            // Nesto#628 (añadido de Carlos): doble clic en la fila del 929042 abre el pedido 929042, no otro de la rejilla
            var otra = Linea(929000, "40442", 1M);
            var elegida = Linea(929042, "40442", 1M);
            vm.ListaLineas.ListaOriginal = new System.Collections.ObjectModel.ObservableCollection<IFiltrableItem>(new IFiltrableItem[] { otra, elegida });
            vm.ListaLineas.ElementoSeleccionado = otra;

            vm.AbrirPedidoCommand.Execute(elegida);

            A.CallTo(() => abridor.Abrir("1", 929042)).MustHaveHappenedOnceExactly();
            A.CallTo(() => abridor.Abrir(A<string>._, 929000)).MustNotHaveHappened();
        }

        // Sugerencia 1627 (Paloma, 10/12/26): «Una fila por pedido», recordada por usuario

        private static PedidoPendienteEntregar PedidoAgrupado(int pedido, decimal bruto, int lineas = 2, string nombre = "PELUQUERÍA")
            => new PedidoPendienteEntregar { Pedido = pedido, Bruto = bruto, NumeroLineas = lineas, NombreCliente = nombre, Cliente = "1000", Telefono = "600000000" };

        private void DevuelvePedidos(params PedidoPendienteEntregar[] pedidos)
        {
            A.CallTo(() => servicio.LeerPendientesEntregarPorPedido(A<string>._, A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new List<PedidoPendienteEntregar>(pedidos)));
        }

        private void Preferencia(string valor) => A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.PendientesEntregarUnaFilaPorPedido))
            .Returns(Task.FromResult(valor));

        [TestMethod]
        public async Task UnaFilaPorPedido_PorDefectoDesmarcada_CargaLasLineasComoSiempre()
        {
            Devuelve(Linea(1, "45958", 10M), Linea(1, "17404", 5M), Linea(2, "17404", 1M));

            await vm.CargarAsync();

            Assert.IsFalse(vm.UnaFilaPorPedido);
            Assert.IsTrue(vm.VerLineas);
            Assert.AreEqual(3, vm.NumeroLineas);
            Assert.AreEqual(2, vm.NumeroPedidos);
            A.CallTo(() => servicio.LeerPendientesEntregarPorPedido(A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => configuracion.GuardarParametro(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_Recordada_CargaAgrupadoSinVolverAGuardarla()
        {
            Preferencia("1");
            DevuelvePedidos(PedidoAgrupado(1, 15M, 2), PedidoAgrupado(2, 1M, 1));

            await vm.CargarAsync();

            Assert.IsTrue(vm.UnaFilaPorPedido);
            Assert.IsFalse(vm.VerLineas);
            Assert.AreEqual(2, vm.ListaPedidos.Lista.Count);
            Assert.AreEqual(2, vm.NumeroPedidos);
            Assert.AreEqual(3, vm.NumeroLineas);
            Assert.AreEqual(16M, vm.TotalBruto);
            A.CallTo(() => servicio.LeerPendientesEntregar(A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => configuracion.GuardarParametro(A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_SiNoSePuedeLeerLaPreferencia_Desmarcada()
        {
            A.CallTo(() => configuracion.leerParametro(A<string>._, A<string>._)).ThrowsAsync(new Exception("sin fila"));
            Devuelve(Linea(1, "45958", 10M));

            await vm.CargarAsync();

            Assert.IsFalse(vm.UnaFilaPorPedido);
            Assert.AreEqual(1, vm.NumeroLineas);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_LaPreferenciaSeLeeUnaSolaVez()
        {
            Devuelve();

            await vm.CargarAsync();
            await vm.CargarAsync();

            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.PendientesEntregarUnaFilaPorPedido)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_AlMarcarla_SeGuardaYCargaAgrupado()
        {
            Devuelve(Linea(1, "45958", 10M));
            DevuelvePedidos(PedidoAgrupado(1, 10M, 1));
            await vm.CargarAsync();

            vm.UnaFilaPorPedido = true;
            await vm.UltimaCarga;

            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.PendientesEntregarUnaFilaPorPedido, "1")).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LeerPendientesEntregarPorPedido("1", null, null, null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.ListaPedidos.Lista.Count);
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_AlDesmarcarla_SeGuardaYVuelveALasLineas()
        {
            Preferencia("1");
            DevuelvePedidos(PedidoAgrupado(1, 10M, 1));
            Devuelve(Linea(1, "45958", 10M));
            await vm.CargarAsync();

            vm.UnaFilaPorPedido = false;
            await vm.UltimaCarga;

            A.CallTo(() => configuracion.GuardarParametro("1", Parametros.Claves.PendientesEntregarUnaFilaPorPedido, "0")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.ListaLineas.Lista.Count);
            Assert.IsTrue(vm.VerLineas);
        }

        [TestMethod]
        public async Task UnaFilaPorPedido_FiltroDeTexto_ReduceLosPedidosYLosTotales()
        {
            Preferencia("1");
            DevuelvePedidos(PedidoAgrupado(1, 10M, 2, "PELUQUERÍA MANUELA"), PedidoAgrupado(2, 5.5M, 1, "ESTÉTICA LUISA"));
            await vm.CargarAsync();

            vm.ListaPedidos.Filtro = "luisa";

            Assert.AreEqual(1, vm.NumeroPedidos);
            Assert.AreEqual(1, vm.NumeroLineas);
            Assert.AreEqual(5.5M, vm.TotalBruto);
        }

        [TestMethod]
        public void AbrirPedido_DobleClicEnUnaFilaPorPedido_AbreEsePedido()
        {
            vm.AbrirPedidoCommand.Execute(PedidoAgrupado(929042, 1M));

            A.CallTo(() => abridor.Abrir("1", 929042)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ExportarExcel_ConUnaFilaPorPedido_SacaLaVistaAgrupada()
        {
            Preferencia("1");
            DevuelvePedidos();
            await vm.CargarAsync();
            A.CallTo(() => servicio.DescargarPendientesEntregarExcel(A<string>._, A<string>._, A<string>._, A<string>._, A<bool>._))
                .Returns(Task.FromResult(new byte[] { 0x50, 0x4B }));
            string abierto = null;
            vm.AbrirFichero = ruta => abierto = ruta;

            await vm.ExportarExcelAsync();

            A.CallTo(() => servicio.DescargarPendientesEntregarExcel("1", null, null, null, true)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(abierto, "PorPedido");
            System.IO.File.Delete(abierto);
        }

        [TestMethod]
        public void LineaYPedido_ElFiltroEncuentraElNumeroDeNotaYElTelefono()
        {
            var linea = new LineaPendienteEntregar { Pedido = 928000, NumeroNota = "NE928000", Telefono = "600 000 000" };
            var pedido = new PedidoPendienteEntregar { Pedido = 928000, NumeroNota = "NE928000", Telefono = "600 000 000" };

            Assert.IsTrue(linea.Contains("ne928000"));
            Assert.IsTrue(linea.Contains("600 000"));
            Assert.IsTrue(pedido.Contains("NE928000"));
            Assert.IsTrue(pedido.Contains("600 000"));
        }

        [TestMethod]
        public void Url_UnaFilaPorPedido()
        {
            Assert.AreEqual("PedidosVenta/PendientesEntregar/PorPedido?empresa=1&almacen=ALC",
                PedidoVentaService.UrlPendientesEntregar("1", "ALC", null, null, porPedido: true));
            Assert.AreEqual("PedidosVenta/PendientesEntregar/Excel?empresa=1&porPedido=true",
                PedidoVentaService.UrlPendientesEntregar("1", null, null, null, excel: true, porPedido: true));
        }

        [TestMethod]
        public void Url_SoloLlevaLosFiltrosQueHay()
        {
            Assert.AreEqual("PedidosVenta/PendientesEntregar?empresa=1", PedidoVentaService.UrlPendientesEntregar(null, null, " ", null));
            Assert.AreEqual("PedidosVenta/PendientesEntregar/Excel?empresa=1&almacen=REI&producto=45958&vendedor=ASH",
                PedidoVentaService.UrlPendientesEntregar("1", "REI", "45958", "ASH", excel: true));
        }
    }
}

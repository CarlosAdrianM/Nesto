using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using Nesto.Modulos.PedidoCompra.Views;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PedidoCompraTests
{
    /// <summary>
    /// Nesto#663 (épica Nesto#660): elegir el tipo de línea por su nombre, la cuenta, el IVA, la delegación, la forma de venta, el
    /// departamento y el centro de coste de cada línea, con la propuesta de la última factura del proveedor, y el total por tipo de IVA.
    /// </summary>
    [TestClass]
    public class ImputacionLineasCompraTests
    {
        private const string PRODUCTO = Constantes.LineasPedido.TiposLinea.PRODUCTO;
        private const string CUENTA = Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE;
        private const string TEXTO = Constantes.LineasPedido.TiposLinea.LINEA_TEXTO;
        private const int NUMERO = 221022;

        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;
        private IServicioNavegacion _navegacion;
        private readonly List<string> _errores = new();

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _navegacion = A.Fake<IServicioNavegacion>();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).Invokes((string m) => _errores.Add(m));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(true);
            A.CallTo(() => _servicio.BuscarCuenta(A<string>._, A<string>._)).Returns((CuentaContableDTO)null);
            A.CallTo(() => _servicio.BuscarCuenta("1", "62900001")).Returns(new CuentaContableDTO { Cuenta = "62900001", Nombre = "Otros servicios", Iva = "G21" });
            A.CallTo(() => _servicio.BuscarCuenta("1", "62500000")).Returns(new CuentaContableDTO { Cuenta = "62500000", Nombre = "Primas de seguros", Iva = "EX " });
            A.CallTo(() => _servicio.CargarFormasVenta("1")).Returns(new List<FormaVentaItem> { new() { Numero = "VAR", Descripcion = "Varios" }, new() { Numero = "TEL", Descripcion = "Teléfono" } });
            A.CallTo(() => _servicio.LeerFacturasAnteriores(A<string>._, A<string>._)).Returns(new FacturasAnterioresCompra());
        }

        private static List<ParametrosIvaBase> Ivas() => new()
        {
            new ParametrosIvaBase { CodigoIvaProducto = "EX", PorcentajeIvaProducto = 0M },
            new ParametrosIvaBase { CodigoIvaProducto = "G21", PorcentajeIvaProducto = 0.21M },
            new ParametrosIvaBase { CodigoIvaProducto = "R10", PorcentajeIvaProducto = 0.1M }
        };

        private static PedidoCompraDTO Pedido(int id = 0, params LineaPedidoCompraDTO[] lineas) => new()
        {
            Empresa = "1",
            Id = id,
            Proveedor = "123",
            Fecha = new DateTime(2026, 12, 29),
            FormaPago = "TRN",
            PlazosPago = "30D",
            PrimerVencimiento = new DateTime(2027, 1, 28),
            Version = id == 0 ? null : "v1",
            ParametrosIva = Ivas(),
            Lineas = lineas.ToList()
        };

        private static LineaPedidoCompraDTO Linea(int id = -1, string cuenta = null, string tipo = CUENTA, int estado = 1, string departamento = null, string delegacion = null, decimal precio = 0) =>
            new() { Id = id, Estado = estado, TipoLinea = tipo, Producto = cuenta, Cantidad = 1, PrecioUnitario = precio, Departamento = departamento, Delegacion = delegacion, FechaRecepcion = new DateTime(2026, 12, 29) };

        private DetallePedidoCompraViewModel Vm(PedidoCompraDTO pedido)
        {
            var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, _navegacion, null, A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
            vm.Pedido = new PedidoCompraWrapper(pedido, _servicio);
            return vm;
        }

        private static LineaPropuestaCompra Propuesta(string cuenta, string departamento = "MKT", string centro = "PU", string iva = "R10", string texto = "Cuota 2025", string delegacion = "REI") =>
            new() { TipoLinea = CUENTA, Cuenta = cuenta, Texto = texto, CodigoIva = iva, Delegacion = delegacion, FormaVenta = "TEL", Departamento = departamento, CentroCoste = centro };

        private void ConPropuesta(params LineaPropuestaCompra[] lineas) =>
            A.CallTo(() => _servicio.LeerFacturasAnteriores("1", "123")).Returns(new FacturasAnterioresCompra
            {
                Facturas = new List<FacturaAnteriorCompra> { new() { Lineas = lineas.ToList() } },
                Propuesta = new PropuestaFacturaCompra { DeLaFactura = "C1", Mensaje = "Propuesta sacada de la factura C1.", Lineas = lineas.ToList() }
            });

        // ---------- lo puro ----------

        [TestMethod]
        public void TiposDeLinea_PorSuNombre()
        {
            Assert.AreEqual("Producto|Cuenta contable|Texto|Inmovilizado", string.Join("|", TiposLineaPedidoCompra.Lista.Select(t => t.Texto)));
            Assert.AreEqual("1|2|0|3", string.Join("|", TiposLineaPedidoCompra.Lista.Select(t => t.Codigo)));
        }

        [TestMethod]
        public void TiposIva_ConSuPorcentaje_YElQueLaLineaLlevaAunqueNoSeaDelProveedor()
        {
            List<OpcionCompra> lista = ReglaImputacionCompra.TiposIva(Ivas(), new[] { "G21", "R52", "EX ", null });

            Assert.AreEqual("G21 (21 %)|R10 (10 %)|EX (0 %)|R52 (no es de este proveedor)", string.Join("|", lista.Select(o => o.Texto)));
        }

        [TestMethod]
        public void PareceCuenta_UnaReferenciaDeProductoNoLoEs()
        {
            Assert.IsTrue(ReglaImputacionCompra.PareceCuenta("62900001"));
            Assert.IsTrue(ReglaImputacionCompra.PareceCuenta("629.1"));
            Assert.IsFalse(ReglaImputacionCompra.PareceCuenta("39322"), "Rellenada con ceros sería 39322000, pero es un producto");
            Assert.IsFalse(ReglaImputacionCompra.PareceCuenta(null));
        }

        [TestMethod]
        public void Para_LaMismaCuenta_TodosSusDatos()
        {
            var propuesta = new PropuestaFacturaCompra { Lineas = { Propuesta("62900001"), Propuesta("62500000", departamento: "ADM") } };

            LineaPropuestaCompra datos = ReglaImputacionCompra.Para(propuesta, "62900001");

            Assert.AreEqual("MKT/PU/REI/TEL/R10/Cuota 2025", $"{datos.Departamento}/{datos.CentroCoste}/{datos.Delegacion}/{datos.FormaVenta}/{datos.CodigoIva}/{datos.Texto}");
        }

        [TestMethod]
        public void Para_OtraCuenta_SoloLaImputacionEnLaQueCoincidenTodas()
        {
            var propuesta = new PropuestaFacturaCompra { Lineas = { Propuesta("62900001"), Propuesta("62500000", departamento: "ADM") } };

            LineaPropuestaCompra datos = ReglaImputacionCompra.Para(propuesta, "62700000");

            Assert.IsNull(datos.Departamento, "Una dice MKT y la otra ADM: no se elige al azar");
            Assert.AreEqual("PU", datos.CentroCoste);
            Assert.IsNull(datos.CodigoIva);
            Assert.IsNull(datos.Texto);
        }

        [TestMethod]
        public void Para_SinCuenta_SoloSiLaFacturaLlevaUna()
        {
            Assert.AreEqual("62900001", ReglaImputacionCompra.Para(new PropuestaFacturaCompra { Lineas = { Propuesta("62900001") } }, " ").Cuenta);
            Assert.IsNull(ReglaImputacionCompra.Para(new PropuestaFacturaCompra { Lineas = { Propuesta("62900001"), Propuesta("62500000") } }, null));
            Assert.IsNull(ReglaImputacionCompra.Para(new PropuestaFacturaCompra(), "62900001"));
            Assert.IsNull(ReglaImputacionCompra.Para(null, "62900001"));
        }

        [TestMethod]
        public void MensajeError_El403EsUnTextoSuelto_YLaApiAnterior()
        {
            Assert.AreEqual("Las facturas anteriores solo las pueden ver Compras.",
                TextosImputacionCompra.MensajeError(HttpStatusCode.Forbidden, "\"Las facturas anteriores solo las pueden ver Compras.\""));
            Assert.AreEqual(TextosImputacionCompra.MENSAJE_SIN_API,
                TextosImputacionCompra.MensajeError(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found that matches the request URI\"}"));
        }

        [TestMethod]
        public void PorTipo_AgrupaYRedondeaComoElTotal()
        {
            var lineas = new List<LineaPedidoCompraDTO>
            {
                new() { Cantidad = 1, PrecioUnitario = 10.05M, PorcentajeIva = 0.1M }, new() { Cantidad = 1, PrecioUnitario = 100M, PorcentajeIva = 0.21M }, new() { Cantidad = 1, PrecioUnitario = 50M, PorcentajeIva = 0.21M }
            };

            List<ImporteTipoIvaCompra> tipos = ReglaIvaPorTipoCompra.PorTipo(lineas);

            Assert.AreEqual(2, tipos.Count);
            Assert.AreEqual(150M, tipos[0].BaseImponible);
            Assert.AreEqual(31.5M, tipos[0].ImporteIva);
            Assert.AreEqual(1.01M, tipos[1].ImporteIva);
            Assert.AreEqual(ReglaIvaPorTipoCompra.Total(lineas), tipos.Sum(t => t.Total));
            StringAssert.StartsWith(tipos[0].Texto, "IVA 21 %: base 150,00");
        }

        // ---------- la línea de cuenta ----------

        [TestMethod]
        public void EscribirLaCuentaEnCorto_LaCompletaConSuNombreYSuIva()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];

            linea.Producto = "629.1";

            Assert.AreEqual("62900001", linea.Model.Producto);
            Assert.AreEqual("Otros servicios", linea.Texto);
            Assert.AreEqual("Otros servicios", linea.NombreCuenta);
            Assert.AreEqual("G21", linea.CodigoIvaProducto);
            Assert.AreEqual(0.21M, linea.PorcentajeIva);
            Assert.IsNull(linea.AvisoCuenta);
            A.CallTo(() => _servicio.LeerProducto(A<string>._, A<string>._, A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void CambiarDeCuenta_ElTextoEscritoAManoYElIvaElegidoSeQuedan()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];
            linea.Producto = "62900001";
            linea.Producto = "62500000";
            Assert.AreEqual("Primas de seguros", linea.Texto, "Era el nombre de la cuenta anterior: se cambia por el de la nueva");

            linea.Texto = "Seguro de la nave";
            linea.CodigoIvaProducto = "R10";
            linea.Producto = "62900001";

            Assert.AreEqual("Seguro de la nave", linea.Texto);
            Assert.AreEqual("R10", linea.CodigoIvaProducto);
        }

        [TestMethod]
        public void CuentaAnuladaOQueNoExiste_Avisa_YMalEscritaTambien()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];

            linea.Producto = "62999999";
            Assert.AreEqual(CuentaContableBehavior.MENSAJE_CUENTA_NO_ENCONTRADA, linea.AvisoCuenta);
            Assert.IsTrue(linea.TieneAvisoCuenta);
            Assert.AreEqual("62999999", linea.Producto, "Lo escrito no se borra");

            linea.Producto = "seguros";
            StringAssert.Contains(linea.AvisoCuenta, "no es una cuenta contable");

            linea.Producto = "62900001";
            Assert.IsNull(linea.AvisoCuenta);
        }

        [TestMethod]
        public void AbrirUnPedido_CompruebaSusCuentas_SinCambiarNada()
        {
            LineaPedidoCompraDTO buena = Linea(1, "62900001"); buena.Texto = "Cuota";
            DetallePedidoCompraViewModel vm = Vm(Pedido(NUMERO, buena, Linea(2, "62999999"), Linea(3, "62999998", estado: 2)));

            Assert.AreEqual("Otros servicios", vm.Pedido.Lineas[0].NombreCuenta);
            Assert.AreEqual("Cuota", vm.Pedido.Lineas[0].Texto);
            Assert.IsTrue(vm.Pedido.Lineas[1].TieneAvisoCuenta);
            Assert.IsFalse(vm.Pedido.Lineas[2].TieneAvisoCuenta, "Ya tiene albarán: no se puede cambiar");
            Assert.IsFalse(vm.HayCambiosPendientes);
            A.CallTo(() => _servicio.LeerFacturasAnteriores(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void PasarDeProductoACuenta_QuitaLaReferencia_YSiYaEraUnaCuentaLaBusca()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea(cuenta: "39322", tipo: PRODUCTO), Linea(tipo: PRODUCTO)));
            vm.Pedido.Lineas[0].Texto = "CREMA";
            vm.Pedido.Lineas[0].TipoLinea = CUENTA;
            Assert.AreEqual(string.Empty, vm.Pedido.Lineas[0].Producto);
            Assert.IsNull(vm.Pedido.Lineas[0].Texto);

            vm.Pedido.Lineas[1].Model.Producto = "629.1";
            vm.Pedido.Lineas[1].TipoLinea = CUENTA;
            Assert.AreEqual("62900001", vm.Pedido.Lineas[1].Producto);
            Assert.AreEqual("Otros servicios", vm.Pedido.Lineas[1].NombreCuenta);
        }

        [TestMethod]
        public void PasarDeTextoACuenta_DejaDeEstarAcero()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];
            linea.TipoLinea = TEXTO;
            Assert.AreEqual(0, linea.Cantidad);
            linea.TipoLinea = CUENTA;
            Assert.AreEqual(1, linea.Cantidad, "Con 0 unidades la rejilla la escondería");
        }

        [TestMethod]
        public void ElDesplegableSinElegir_NoQuitaElTipoNiElIva()
        {
            LineaPedidoCompraWrapper linea = Vm(Pedido(0, Linea())).Pedido.Lineas[0];
            linea.CodigoIvaProducto = "g21";

            linea.TipoLinea = null;
            linea.CodigoIvaProducto = null;
            linea.CodigoIvaProducto = "ZZZ";

            Assert.AreEqual(CUENTA, linea.TipoLinea);
            Assert.AreEqual("G21", linea.CodigoIvaProducto);
        }

        [TestMethod]
        public void CodigoVacio_VaNulo_ParaQueLaApiPongaElSuyo()
        {
            LineaPedidoCompraWrapper linea = Vm(Pedido(0, Linea(delegacion: "REI"))).Pedido.Lineas[0];
            linea.Delegacion = "";
            Assert.IsNull(linea.Model.Delegacion);
            linea.Departamento = " MKTG ";
            Assert.AreEqual("MKT", linea.Model.Departamento, "La columna es de 3");
        }

        // ---------- la propuesta de la última factura ----------

        [TestMethod]
        public void AlElegirLaCuenta_SeRellenaLoVacioConLaUltimaFactura_UnaSolaLectura()
        {
            ConPropuesta(Propuesta("62900001"));
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea(), Linea(departamento: "DIR")));

            vm.Pedido.Lineas[0].Producto = "62900001";
            vm.Pedido.Lineas[1].Producto = "62900001";

            LineaPedidoCompraDTO linea = vm.Pedido.Lineas[0].Model;
            Assert.AreEqual("REI/TEL/MKT/PU", $"{linea.Delegacion}/{linea.FormaVenta}/{linea.Departamento}/{linea.CentroCoste}");
            Assert.AreEqual("R10", linea.CodigoIvaProducto, "El IVA lo había puesto la cuenta: manda el de la última factura");
            Assert.AreEqual("Otros servicios", linea.Texto);
            Assert.AreEqual("DIR", vm.Pedido.Lineas[1].Departamento, "Lo que ya estaba puesto no se cambia");
            Assert.AreEqual("Propuesta sacada de la factura C1.", vm.Imputacion.MensajePropuesta);
            CollectionAssert.Contains(vm.Imputacion.Departamentos, "MKT");
            A.CallTo(() => _servicio.LeerFacturasAnteriores("1", "123")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void SinPermisoParaLasFacturasAnteriores_LaCuentaSePoneIgual_SinVentanaDeError()
        {
            A.CallTo(() => _servicio.LeerFacturasAnteriores(A<string>._, A<string>._)).ThrowsAsync(new FacturasAnterioresCompraException("Solo las pueden ver Compras."));
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));

            vm.Pedido.Lineas[0].Producto = "62900001";

            Assert.AreEqual("G21", vm.Pedido.Lineas[0].CodigoIvaProducto);
            Assert.AreEqual("Solo las pueden ver Compras.", vm.Imputacion.MensajePropuesta);
            Assert.AreEqual(0, _errores.Count);
        }

        [TestMethod]
        public async Task Boton_CambiaTambienLoQueHabia_SinTocarElImporte()
        {
            ConPropuesta(Propuesta("62900001"));
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea(cuenta: "62900001", departamento: "DIR", precio: 75M)));
            vm.LineaSeleccionada = vm.Pedido.Lineas[0];

            await vm.Imputacion.UsarPropuestaAsync();

            Assert.AreEqual("MKT", vm.LineaSeleccionada.Departamento);
            Assert.AreEqual("Cuota 2025", vm.LineaSeleccionada.Texto);
            Assert.AreEqual(75M, vm.LineaSeleccionada.PrecioUnitario);
        }

        [TestMethod]
        public async Task Boton_SinCuenta_PoneLaDeLaFactura_YConVariasPreguntaCual()
        {
            ConPropuesta(Propuesta("62900001"));
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            vm.LineaSeleccionada = vm.Pedido.Lineas[0];
            await vm.Imputacion.UsarPropuestaAsync();
            Assert.AreEqual("62900001", vm.LineaSeleccionada.Producto);
            Assert.AreEqual("MKT", vm.LineaSeleccionada.Departamento);

            ConPropuesta(Propuesta("62900001"), Propuesta("62500000"));
            vm = Vm(Pedido(0, Linea()));
            vm.LineaSeleccionada = vm.Pedido.Lineas[0];
            await vm.Imputacion.UsarPropuestaAsync();
            StringAssert.Contains(_errores.Single(), "62900001, 62500000");
            Assert.IsNull(vm.LineaSeleccionada.Producto);
        }

        [TestMethod]
        public async Task LecturaFallida_SePuedeVolverAIntentar()
        {
            A.CallTo(() => _servicio.LeerFacturasAnteriores("1", "123")).ThrowsAsync(new HttpRequestException("sin red")).Once()
                .Then.Returns(new FacturasAnterioresCompra { Propuesta = new PropuestaFacturaCompra { Lineas = { Propuesta("62900001") } } });
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea(cuenta: "62900001")));
            vm.LineaSeleccionada = vm.Pedido.Lineas[0];

            await vm.Imputacion.UsarPropuestaAsync();
            Assert.AreEqual("sin red", _errores.Single());
            await vm.Imputacion.UsarPropuestaAsync();

            Assert.AreEqual("MKT", vm.LineaSeleccionada.Departamento);
        }

        [TestMethod]
        public async Task PropuestaQueLlegaTarde_NoTocaElPedidoDeOtroProveedor()
        {
            var espera = new TaskCompletionSource<FacturasAnterioresCompra>();
            A.CallTo(() => _servicio.LeerFacturasAnteriores("1", "123")).Returns(espera.Task);
            DetallePedidoCompraViewModel vm = Vm(Pedido(0, Linea()));
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];
            linea.Producto = "62900001";
            PedidoCompraDTO otro = Pedido(0, Linea());
            otro.Proveedor = "999";
            vm.Pedido = new PedidoCompraWrapper(otro, _servicio);

            espera.SetResult(new FacturasAnterioresCompra { Propuesta = new PropuestaFacturaCompra { Mensaje = "Del 123", Lineas = { Propuesta("62900001") } } });
            await linea.UltimaCarga;

            Assert.IsNull(linea.Departamento);
            Assert.IsNull(vm.Imputacion.MensajePropuesta);
        }

        [TestMethod]
        public void Recuadro_SoloConUnaLineaDeCuenta_YElBotonSoloSiSePuedeCambiar()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(NUMERO, Linea(1, "39322", PRODUCTO), Linea(2, "62900001"), Linea(3, "62900001", estado: 2)));

            vm.LineaSeleccionada = vm.Pedido.Lineas[0];
            Assert.IsFalse(vm.Imputacion.Visible);
            A.CallTo(() => _servicio.CargarFormasVenta(A<string>._)).MustNotHaveHappened();
            vm.LineaSeleccionada = vm.Pedido.Lineas[1];
            Assert.IsTrue(vm.Imputacion.Visible);
            Assert.IsTrue(vm.Imputacion.UsarPropuestaCommand.CanExecute(null));
            vm.LineaSeleccionada = vm.Pedido.Lineas[2];
            Assert.IsTrue(vm.Imputacion.Visible);
            Assert.IsFalse(vm.Imputacion.UsarPropuestaCommand.CanExecute(null));
            A.CallTo(() => _servicio.CargarFormasVenta("1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void DobleClic_EnUnaCuenta_NoAbreLaFichaDeProducto()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(NUMERO, Linea(1, "62900001"), Linea(2, "39322", PRODUCTO)));
            vm.CargarProductoCommand.Execute(vm.Pedido.Lineas[0]);
            A.CallTo(() => _navegacion.RequestNavigate(A<string>._, A<string>._, A<ParametrosNavegacion>._)).MustNotHaveHappened();
            vm.CargarProductoCommand.Execute(vm.Pedido.Lineas[1]);
            A.CallTo(() => _navegacion.RequestNavigate("MainRegion", "ProductoView", A<ParametrosNavegacion>._)).MustHaveHappenedOnceExactly();
        }

        // ---------- guardar ----------

        [TestMethod]
        public void CambiarElDepartamento_EsUnCambioQueGuardar_YSaleEnElResumenDel409()
        {
            PedidoCompraDTO original = Pedido(NUMERO, Linea(1, "62900001", departamento: "ADM", delegacion: "ALG"));
            PedidoCompraDTO copia = TextosGuardarPedidoCompra.Copia(original);
            DetallePedidoCompraViewModel vm = Vm(original);
            Assert.IsFalse(vm.GuardarPedidoCommand.CanExecute(null));

            vm.Pedido.Lineas[0].Departamento = "MKT";

            Assert.IsTrue(vm.GuardarPedidoCommand.CanExecute(null));
            StringAssert.Contains(TextosGuardarPedidoCompra.ResumenCambios(copia, original), "departamento «MKT»");
        }

        /// <summary>El GET ya da la imputación y el PUT no toca la que no va: guardar un comentario se pregunta como siempre, sin avisos.</summary>
        [TestMethod]
        public async Task Guardar_ConLineasDeCuenta_PreguntaComoSiempre()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(NUMERO, Linea(1, "62900001")));
            vm.Pedido.Comentarios = "Llamar antes";

            await vm.GuardarCambiosAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.GuardarCambios("1", NUMERO, A<PeticionGuardarPedidoCompra>._)).MustHaveHappenedOnceExactly();
        }

        /// <summary>Para la API, null es «no lo toques»: borrar el departamento tiene que ir como cadena vacía o volvería a salir.</summary>
        [TestMethod]
        public async Task Guardar_ElDepartamentoQueSeBorra_VaVacio_YElQueNoSeSabia_NoVa()
        {
            PeticionGuardarPedidoCompra enviada = null;
            A.CallTo(() => _servicio.GuardarCambios(A<string>._, A<int>._, A<PeticionGuardarPedidoCompra>._))
                .Invokes((string _, int _, PeticionGuardarPedidoCompra p) => enviada = p).Returns(new ResultadoGuardarPedidoCompra { Version = "v2" });
            LineaPedidoCompraDTO conCentro = Linea(1, "62900001", departamento: "MKT", delegacion: "REI");
            conCentro.CentroCoste = "PU";
            DetallePedidoCompraViewModel vm = Vm(Pedido(NUMERO, conCentro, Linea(2, "62500000")));
            vm.Pedido.Lineas[0].Departamento = "";
            vm.Pedido.Lineas[0].CentroCoste = "";

            await vm.GuardarCambiosAsync();

            LineaPedidoCompraDTO primera = enviada.Pedido.Lineas.First();
            Assert.AreEqual("", primera.Departamento);
            Assert.AreEqual("", primera.CentroCoste);
            Assert.AreEqual("REI", primera.Delegacion);
            Assert.IsNull(enviada.Pedido.Lineas.Last().Departamento);
            Assert.AreEqual("v1", enviada.Version);
        }

        // ---------- el servicio ----------

        private sealed class Respuesta : HttpMessageHandler
        {
            public HttpStatusCode Estado = HttpStatusCode.OK;
            public string Json = "{}";
            public Uri Url;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Url = request.RequestUri;
                return Task.FromResult(new HttpResponseMessage(Estado) { Content = new StringContent(Json, Encoding.UTF8, "application/json") });
            }
        }

        private static PedidoCompraService Servicio(Respuesta respuesta)
        {
            const string servidor = "https://api.ejemplo/api/";
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(servidor);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(respuesta, false) { BaseAddress = new Uri(servidor) });
            return new PedidoCompraService(configuracion, autenticacion, fabrica);
        }

        [TestMethod]
        public async Task LeerFacturasAnteriores_LaRutaYLosNombresDeLaApi()
        {
            var respuesta = new Respuesta
            {
                Json = JsonConvert.SerializeObject(new
                {
                    Empresa = "1",
                    Facturas = new[] { new { Factura = "C1", Lineas = new[] { new { Producto = "62900001", Departamento = "MKT", CentroCoste = "PU" } } } },
                    Propuesta = new { DeLaFactura = "C1", Mensaje = "De la C1", AnterioresCoinciden = false, Diferencias = new[] { "La C0 lleva otra cuenta." }, Lineas = new[] { new { Cuenta = "62900001", CodigoIva = "G21", Delegacion = "ALG", FormaVenta = "VAR", Departamento = "MKT", CentroCoste = "PU" } } }
                })
            };

            FacturasAnterioresCompra leidas = await Servicio(respuesta).LeerFacturasAnteriores("1  ", " 123 ");

            StringAssert.EndsWith(respuesta.Url.ToString(), "PedidosCompra/1/Proveedores/123/FacturasAnteriores");
            Assert.AreEqual("PU", leidas.Propuesta.Lineas.Single().CentroCoste);
            Assert.AreEqual("MKT", leidas.Facturas.Single().Lineas.Single().Departamento);
            Assert.AreEqual("De la C1\n· La C0 lleva otra cuenta.", TextosImputacionCompra.Propuesta(leidas.Propuesta));
        }

        [TestMethod]
        public async Task LeerFacturasAnteriores_403_ConElTextoDeLaApi()
        {
            var ex = await Assert.ThrowsExceptionAsync<FacturasAnterioresCompraException>(() =>
                Servicio(new Respuesta { Estado = HttpStatusCode.Forbidden, Json = "\"Solo Compras.\"" }).LeerFacturasAnteriores("1", "123"));
            Assert.AreEqual("Solo Compras.", ex.Message);
        }

        [TestMethod]
        public async Task BuscarCuenta_YFormasDeVenta_PorLosServiciosComunes()
        {
            var respuesta = new Respuesta { Json = "{\"Cuenta\":\"62900001\",\"Nombre\":\"Otros servicios\",\"Iva\":\"G21\"}" };
            Assert.AreEqual("Otros servicios", (await Servicio(respuesta).BuscarCuenta("1", "62900001")).Nombre);
            StringAssert.EndsWith(respuesta.Url.ToString(), "PlanCuentas/Buscar?empresa=1&cuenta=62900001");

            respuesta.Json = "[{\"Empresa\":\"1  \",\"Número\":\"VAR\",\"Descripción\":\"Varios\"}]";
            Assert.AreEqual("VAR - Varios", (await Servicio(respuesta).CargarFormasVenta("1")).Single().TextoFormateado);
        }

        // ---------- la vista ----------

        /// <summary>
        /// La vista de verdad: pasar de una línea a otra no arrastra los códigos de la anterior, elegir en los desplegables llega a la línea
        /// y las celdas de tipo, cuenta e IVA se enseñan y se editan.
        /// </summary>
        [TestMethod]
        public void Vista_CadaLineaConSusCodigos_YLasCeldasSeEditan()
        {
            EnSta(() =>
            {
                LineaPedidoCompraDTO primera = Linea(1, "62900001", departamento: "MKT", delegacion: "REI", precio: 100M);
                primera.FormaVenta = "TEL"; primera.CentroCoste = "ZZ"; primera.CodigoIvaProducto = "G21"; primera.PorcentajeIva = 0.21M; primera.Texto = "Cuota anual";
                LineaPedidoCompraDTO segunda = Linea(2, "62999999", precio: 50M);
                segunda.CodigoIvaProducto = "R10"; segunda.PorcentajeIva = 0.1M;
                LineaPedidoCompraDTO texto = Linea(3, null, TEXTO); texto.Cantidad = 0; texto.Texto = "Nota";
                var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, _navegacion, null, null, new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
                vm.Pedido = new PedidoCompraWrapper(Pedido(NUMERO, primera, segunda, texto), _servicio);
                var vista = new DetallePedidoCompraView(vm);
                Montar(vista);

                vm.LineaSeleccionada = vm.Pedido.Lineas[0];
                Montar(vista);
                var delegacion = (ComboBox)vista.FindName("ComboDelegacion");
                var formaVenta = (ComboBox)vista.FindName("ComboFormaVenta");
                var departamento = (ComboBox)vista.FindName("ComboDepartamento");
                var centro = (ComboBox)vista.FindName("ComboCentroCoste");
                Assert.AreEqual("REI|TEL|MKT|ZZ", $"{delegacion.SelectedValue}|{formaVenta.SelectedValue}|{departamento.Text}|{centro.Text}");
                Assert.AreEqual(2, ((ItemsControl)vista.FindName("TotalesPorIva")).Items.Count);
                GuardarCaptura(vista, "pedido_compra_imputacion.png");

                vm.LineaSeleccionada = vm.Pedido.Lineas[1];
                Montar(vista);
                Assert.IsNull(vm.Pedido.Lineas[1].Model.Delegacion);
                Assert.IsNull(vm.Pedido.Lineas[1].Model.FormaVenta);
                Assert.IsNull(vm.Pedido.Lineas[1].Model.Departamento);
                Assert.IsNull(vm.Pedido.Lineas[1].Model.CentroCoste);
                Assert.AreEqual(string.Empty, departamento.Text ?? string.Empty);
                GuardarCaptura(vista, "pedido_compra_imputacion_aviso.png");

                departamento.SelectedItem = "MKT";
                delegacion.SelectedValue = "ALC";
                Assert.AreEqual("MKT", vm.Pedido.Lineas[1].Model.Departamento);
                Assert.AreEqual("ALC", vm.Pedido.Lineas[1].Model.Delegacion);
                Assert.IsTrue(vm.HayCambiosPendientes);

                vm.LineaSeleccionada = vm.Pedido.Lineas[0];
                Montar(vista);
                Assert.AreEqual("REI|TEL|MKT|ZZ", $"{primera.Delegacion}|{primera.FormaVenta}|{primera.Departamento}|{primera.CentroCoste}");
                Assert.AreEqual("REI|TEL|MKT|ZZ", $"{delegacion.SelectedValue}|{formaVenta.SelectedValue}|{departamento.Text}|{centro.Text}");

                var rejilla = (DataGrid)vista.FindName("grdLineas");
                Assert.AreEqual("Cuenta contable", ((ComboBox)Contenido(rejilla, "Tipo de Línea", vm.Pedido.Lineas[0])).Text);
                Assert.AreEqual("G21 (21 %)", ((ComboBox)Contenido(rejilla, "IVA", vm.Pedido.Lineas[0])).Text);
                Assert.AreEqual(Visibility.Visible, ((DataGridRow)rejilla.ItemContainerGenerator.ContainerFromItem(vm.Pedido.Lineas[2])).Visibility, "La línea de texto se ve aunque vaya a 0");

                Editar(rejilla, vista, "IVA", vm.Pedido.Lineas[0], e => ((ComboBox)e).SelectedValue = "EX");
                Assert.AreEqual("EX", primera.CodigoIvaProducto);
                Assert.AreEqual(0M, primera.PorcentajeIva);
                Editar(rejilla, vista, "Producto o cuenta", vm.Pedido.Lineas[1], e =>
                {
                    TextBox caja = Hijo<TextBox>(e);
                    caja.Text = "629.1";
                    caja.GetBindingExpression(TextBox.TextProperty).UpdateSource();
                });
                Assert.AreEqual("62900001", segunda.Producto);
                Editar(rejilla, vista, "Tipo de Línea", vm.Pedido.Lineas[1], e => ((ComboBox)e).SelectedValue = TEXTO);
                Assert.AreEqual(TEXTO, segunda.TipoLinea);

                // El selector de plazos lee la lista con un temporizador: hay que dejarle terminar antes de cerrar el hilo
                Esperar(700);
            });
        }

        /// <summary>Nesto#669: el código que no está en los desplegables se ofrece antes de ponerlo; si no, el de delegación lo borraría.</summary>
        [TestMethod]
        public void Vista_ElCentroDeCosteRellenaDelegacionYDepartamento()
        {
            EnSta(() =>
            {
                LineaPedidoCompraDTO linea = Linea(1, "62900001", departamento: "MKT", delegacion: "REI", precio: 100M);
                var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, _navegacion, null, null, new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
                vm.Pedido = new PedidoCompraWrapper(Pedido(NUMERO, linea), _servicio);
                var vista = new DetallePedidoCompraView(vm);
                Montar(vista);
                vm.LineaSeleccionada = vm.Pedido.Lineas[0];
                Montar(vista);
                var centro = (ComboBox)vista.FindName("ComboCentroCoste");
                Assert.AreEqual("CentroCoste|1", $"{CampoMaestro.GetCampo(centro)}|{CampoMaestro.GetEmpresa(centro)?.Trim()}");
                centro.Text = "ca";
                CampoMaestro.GetComando(centro).Execute(new ResultadoCodigoMaestro
                {
                    Campo = "CentroCoste", Escrito = "ca", Encontrado = true, Codigo = "CA", Rellena = new Dictionary<string, string> { ["Delegacion"] = "NUE", ["Departamento"] = "ADM" }
                });
                Montar(vista);
                Assert.AreEqual("CA|NUE|ADM", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");
                Assert.AreEqual("NUE", ((ComboBox)vista.FindName("ComboDelegacion")).SelectedValue);
                Assert.IsTrue(vm.HayCambiosPendientes);

                LineaPedidoCompraWrapper suya = vm.Pedido.Lineas[0];
                suya.CodigoMaestroCommand.Execute(new ResultadoCodigoMaestro { Campo = "Departamento", Escrito = "ADM", DentroDe = "NUE" });
                Assert.AreEqual("No existe el código «ADM» de departamento en la delegación «NUE».", suya.AvisoCodigos);
                suya.Delegacion = "ALG";
                Assert.AreEqual(string.Empty, suya.AvisoCodigos);
                Esperar(700);
            });
        }

        private static void Intro()
        {
            var donde = (UIElement)System.Windows.Input.Keyboard.FocusedElement;
            foreach (RoutedEvent evento in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent })
            {
                donde.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(donde), 0, System.Windows.Input.Key.Enter) { RoutedEvent = evento });
            }
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static void Teclear(string texto)
        {
            foreach (char letra in texto)
            {
                var donde = (UIElement)System.Windows.Input.Keyboard.FocusedElement;
                donde.RaiseEvent(new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                    new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, donde, letra.ToString())) { RoutedEvent = System.Windows.Input.TextCompositionManager.PreviewTextInputEvent });
            }
        }

        /// <summary>Nesto#669: en una lista cerrada solo se puede teclear lo que tiene: se le añaden los códigos de la tabla, sin los anulados.</summary>
        [TestMethod]
        public void Listas_TienenLosCodigosDeLaTabla()
        {
            var codigos = A.Fake<ControlesUsuario.Services.IServicioCodigosMaestros>();
            A.CallTo(() => codigos.CargarAsync("1", A<IEnumerable<string>>._)).Returns(new CatalogoCodigosMaestros(new Dictionary<string, IReadOnlyList<CodigoMaestro>>
            {
                ["Delegacion"] = new[] { new CodigoMaestro { Codigo = "NUE", Descripcion = "Nueva" }, new CodigoMaestro { Codigo = "VIE", Anulado = true } },
                ["CentroCoste"] = new[] { new CodigoMaestro { Codigo = "SO " } }
            }));
            var imputacion = new ImputacionLineasCompraViewModel(_servicio, _dialogos, codigos);
            var pedido = new PedidoCompraWrapper(Pedido(NUMERO, Linea(1, "62900001")), _servicio);
            imputacion.EstablecerPedido(pedido);
            imputacion.Linea = pedido.Lineas[0];
            Assert.AreEqual("NUE - Nueva", imputacion.Delegaciones.Single(d => d.Codigo == "NUE").Texto);
            Assert.IsFalse(imputacion.Delegaciones.Any(d => d.Codigo == "VIE"));
            CollectionAssert.Contains(imputacion.CentrosCoste, "SO");
        }

        /// <summary>
        /// Nesto#669 (Carlos: «sin tocar el ratón»): en la vista de verdad, el tipo y el IVA tecleados en la rejilla, Intro sigue por el recuadro
        /// (el centro de coste el primero) y de él vuelve a la línea siguiente.
        /// </summary>
        [TestMethod]
        public void Vista_LaLineaEnteraConElTeclado()
        {
            EnSta(() =>
            {
                LineaPedidoCompraDTO linea = Linea(1, "62900001", precio: 100M), segunda = Linea(2, "62900001", precio: 50M);
                var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, _navegacion, null, null, new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
                vm.Pedido = new PedidoCompraWrapper(Pedido(NUMERO, linea, segunda), _servicio);
                var vista = new DetallePedidoCompraView(vm);
                // Los selectores de la cabecera leen de la API al cargarse en una ventana; aquí no hacen falta
                foreach (UserControl selector in Selectores(vista).ToList())
                {
                    ((Panel)selector.Parent).Children.Remove(selector);
                }
                var ventana = new Window { Content = vista, Width = 2600, Height = 800, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
                ventana.Show();
                try
                {
                    Esperar(50);
                    var rejilla = (DataGrid)vista.FindName("grdLineas");
                    DataGridCell Ir(string titulo)
                    {
                        FrameworkElement contenido = Contenido(rejilla, titulo, vm.Pedido.Lineas[0]);
                        rejilla.SelectedItem = vm.Pedido.Lineas[0];
                        rejilla.CurrentCell = new DataGridCellInfo(vm.Pedido.Lineas[0], Columna(rejilla, titulo));
                        DependencyObject nodo = contenido;
                        while (nodo is not DataGridCell) { nodo = VisualTreeHelper.GetParent(nodo); }
                        _ = ((DataGridCell)nodo).Focus();
                        return (DataGridCell)nodo;
                    }
                    DataGridCell tipo = Ir("Tipo de Línea");
                    Teclear("inm");
                    Assert.IsTrue(tipo.IsEditing, "Teclear empieza a editar");
                    Assert.AreEqual(Constantes.LineasPedido.TiposLinea.INMOVILIZADO, linea.TipoLinea);
                    ((ComboBox)System.Windows.Input.Keyboard.FocusedElement).SelectedValue = CUENTA;
                    Intro();
                    Assert.AreEqual("Producto o cuenta", rejilla.CurrentCell.Column.Header);

                    _ = Ir("IVA");
                    Teclear("g2");
                    Assert.AreEqual("G21", linea.CodigoIvaProducto);
                    Intro();
                    var centro = (ComboBox)vista.FindName("ComboCentroCoste");
                    Assert.IsTrue(centro.IsKeyboardFocusWithin, "El recuadro empieza por el centro de coste");
                    centro.Text = "ZZ";
                    Intro();
                    Assert.AreSame(vista.FindName("ComboDelegacion"), System.Windows.Input.Keyboard.FocusedElement);
                    Teclear("alg");
                    Intro();
                    var departamento = (ComboBox)vista.FindName("ComboDepartamento");
                    Assert.IsTrue(departamento.IsKeyboardFocusWithin);
                    departamento.Text = "MKT";
                    Intro();
                    var forma = (ComboBox)vista.FindName("ComboFormaVenta");
                    Assert.AreSame(forma, System.Windows.Input.Keyboard.FocusedElement);
                    forma.IsDropDownOpen = true;
                    Esperar(50);
                    Teclear("telef");
                    Esperar(50);
                    Intro();
                    Assert.AreEqual("ZZ|ALG|MKT|TEL", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}|{linea.FormaVenta}");
                    Assert.AreSame(vm.Pedido.Lineas[1], rejilla.CurrentCell.Item);
                    Assert.AreSame(vm.Pedido.Lineas[1], vm.LineaSeleccionada);
                    Assert.AreEqual("Tipo de Línea", rejilla.CurrentCell.Column.Header);
                    Assert.IsNull(segunda.FormaVenta);
                    Esperar(700);
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        private static IEnumerable<UserControl> Selectores(DependencyObject desde) => LogicalTreeHelper.GetChildren(desde).OfType<DependencyObject>()
            .SelectMany(h => h is UserControl u && u.GetType().Name.StartsWith("Selector") ? new[] { u } : Selectores(h));

        private static DataGridColumn Columna(DataGrid rejilla, string titulo) => rejilla.Columns.Single(c => (string)c.Header == titulo);

        private static FrameworkElement Contenido(DataGrid rejilla, string titulo, object fila)
        {
            rejilla.ScrollIntoView(fila, Columna(rejilla, titulo));
            rejilla.UpdateLayout();
            return Columna(rejilla, titulo).GetCellContent(fila);
        }

        private static void Editar(DataGrid rejilla, FrameworkElement vista, string titulo, object fila, Action<FrameworkElement> accion)
        {
            _ = Contenido(rejilla, titulo, fila);
            rejilla.CurrentCell = new DataGridCellInfo(fila, Columna(rejilla, titulo));
            Assert.IsTrue(rejilla.BeginEdit(), titulo);
            Montar(vista);
            accion(Columna(rejilla, titulo).GetCellContent(fila));
            Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Row, true));
            Montar(vista);
        }

        private static T Hijo<T>(DependencyObject raiz) where T : DependencyObject
        {
            if (raiz is T encontrado)
            {
                return encontrado;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                T hijo = Hijo<T>(VisualTreeHelper.GetChild(raiz, i));
                if (hijo != null)
                {
                    return hijo;
                }
            }
            return null;
        }

        private static void Montar(FrameworkElement vista)
        {
            for (int i = 0; i < 3; i++)
            {
                vista.Measure(new Size(1700, 600));
                vista.Arrange(new Rect(0, 0, 1700, 600));
                vista.UpdateLayout();
                var marco = new DispatcherFrame();
                _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => marco.Continue = false));
                Dispatcher.PushFrame(marco);
            }
        }

        private static void Esperar(int milisegundos)
        {
            var marco = new DispatcherFrame();
            var reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milisegundos) };
            reloj.Tick += (_, _) => { reloj.Stop(); marco.Continue = false; };
            reloj.Start();
            Dispatcher.PushFrame(marco);
        }

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                    accion();
                }
                catch (Exception ex) { error = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            if (!hilo.Join(TimeSpan.FromMinutes(1)))
            {
                throw new AssertFailedException("La vista no terminó en un minuto");
            }
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }

        private static void GuardarCaptura(FrameworkElement contenido, string nombre)
        {
            try
            {
                var mapa = new RenderTargetBitmap((int)contenido.ActualWidth, (int)contenido.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                mapa.Render(contenido);
                var codificador = new PngBitmapEncoder();
                codificador.Frames.Add(BitmapFrame.Create(mapa));
                using FileStream fichero = File.Create(Path.Combine(Path.GetTempPath(), nombre));
                codificador.Save(fichero);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Sin captura: " + ex.Message);
            }
        }
    }
}

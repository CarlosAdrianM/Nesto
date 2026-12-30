using ControlesUsuario;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using ControlesUsuario.ViewModels;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using Nesto.Modulos.PedidoCompra.Views;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PedidoCompraTests
{
    /// <summary>Nesto#660: la ventana «Factura de proveedor».</summary>
    [TestClass]
    public class FacturaProveedorTests
    {
        private static readonly DateTime FECHA = new(2026, 12, 3);

        private IServicioFacturaProveedor _servicio;
        private IPedidoCompraService _pedidos;
        private IServicioDialogos _dialogos;
        private ISelectorMovimientoProveedor _selector;
        private readonly List<CrearFacturaCmpRequest> _enviadas = new();
        private readonly List<string> _errores = new();
        private readonly List<string> _notas = new();
        private string _pregunta;
        private bool _responde = true;
        private Func<CrearFacturaCmpRequest, CrearFacturaCmpResponse> _api;
        private string _pdf;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IServicioFacturaProveedor>();
            _pedidos = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _selector = A.Fake<ISelectorMovimientoProveedor>();
            _api = p => p.Ensayo
                ? new CrearFacturaCmpResponse { Ensayo = true, Previsualizacion = new PrevisualizacionFacturaCompra { Total = 121M, Fecha = p.Pedido.Fecha, PuedeContabilizarse = true } }
                : new CrearFacturaCmpResponse { Exito = true, Factura = 5001, AsientoFactura = 77, Pedido = 221999, ImporteFactura = 121M };
            A.CallTo(() => _servicio.Contabilizar(A<CrearFacturaCmpRequest>._)).ReturnsLazily((CrearFacturaCmpRequest p) => { _enviadas.Add(p); return Task.FromResult(_api(p)); });
            A.CallTo(() => _servicio.Cabecera("1", A<string>._, A<DateTime>._)).ReturnsLazily((string _, string proveedor, DateTime f) => Task.FromResult(Cabecera(proveedor, f)));
            A.CallTo(() => _dialogos.ShowError(A<string>._)).Invokes((string m) => _errores.Add(m));
            A.CallTo(() => _dialogos.ShowNotification(A<string>._)).Invokes((string m) => _notas.Add(m));
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, A<string>._)).Invokes((string _, string m) => _notas.Add(m));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).ReturnsLazily((string _, string m) => { _pregunta = m; return _responde; });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).ReturnsLazily((string _, string m, bool _) => { _pregunta = m; return _responde; });
            A.CallTo(() => _pedidos.BuscarCuenta(A<string>._, A<string>._)).ReturnsLazily((string _, string c) =>
                Task.FromResult(c.StartsWith("6") ? new CuentaContableDTO { Cuenta = c, Nombre = "Cuenta " + c, Iva = "G21" } : null));
            Anteriores(Propuesta("62900001"));
            _pdf = Path.Combine(Path.GetTempPath(), $"factura_{Guid.NewGuid():N}.pdf");
            File.WriteAllText(_pdf, "%PDF");
        }

        [TestCleanup]
        public void Limpiar() => File.Delete(_pdf);

        private static PedidoCompraDTO Cabecera(string proveedor, DateTime fecha) => new()
        {
            Empresa = "1", Proveedor = proveedor, Contacto = "0", Nombre = "PROVEEDOR DE PRUEBA", Fecha = fecha, FormaPago = "TRN", PlazosPago = "30",
            PrimerVencimiento = fecha.AddDays(30), CodigoIvaProveedor = "G21", PeriodoFacturacion = "NRM",
            ParametrosIva = new List<ParametrosIvaBase>
            {
                new() { CodigoIvaProducto = "G21", PorcentajeIvaProducto = 0.21M },
                new() { CodigoIvaProducto = "R10", PorcentajeIvaProducto = 0.10M },
                new() { CodigoIvaProducto = "EX", PorcentajeIvaProducto = 0M }
            }
        };

        private static LineaPropuestaCompra Propuesta(string cuenta, string iva = "G21", string delegacion = "REI") => new()
        {
            TipoLinea = "2", Cuenta = cuenta, Texto = "Cuota mensual", CodigoIva = iva, Delegacion = delegacion, FormaVenta = "VAR", Departamento = "ADM", CentroCoste = "CC1", BaseImponibleAnterior = 80M
        };

        private void Anteriores(params LineaPropuestaCompra[] lineas) =>
            A.CallTo(() => _pedidos.LeerFacturasAnteriores("1", A<string>._)).Returns(new FacturasAnterioresCompra
            {
                Propuesta = new PropuestaFacturaCompra { DeLaFactura = "4999", Lineas = lineas.ToList(), Mensaje = "De la factura 4999." }
            });

        private FacturaProveedorViewModel Vm()
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Prueba");
            return new FacturaProveedorViewModel(_servicio, _pedidos, _dialogos, _selector, configuracion);
        }

        private async Task<FacturaProveedorViewModel> VmConProveedor()
        {
            FacturaProveedorViewModel vm = Vm();
            vm.Fecha = FECHA;
            vm.Proveedor = "999 ";
            await vm.UltimaCarga;
            return vm;
        }

        private async Task<FacturaProveedorViewModel> VmLista()
        {
            FacturaProveedorViewModel vm = await VmConProveedor();
            vm.NumeroFactura = "A-1";
            vm.Pedido.Lineas[0].Importe = 100M;
            return vm;
        }

        // ---------------- Los importes ----------------

        [TestMethod]
        public void Bases_IvaIncluido_NoAcumulaCentimosEntreLineas()
        {
            // 3 × 10,00 € al 21 %: sueltas darían 8,26 × 3 = 24,78; 30,00 / 1,21 = 24,79
            CollectionAssert.AreEqual(new[] { 8.27M, 8.26M, 8.26M }, ReglaImportesFactura.Bases(new[] { (10M, 0.21M), (10M, 0.21M), (10M, 0.21M) }, true));
            CollectionAssert.AreEqual(new[] { 100M, 10M, 5M }, ReglaImportesFactura.Bases(new[] { (121M, 0.21M), (11M, 0.10M), (5M, 0M) }, true));
            CollectionAssert.AreEqual(new[] { 121M }, ReglaImportesFactura.Bases(new[] { (121M, 0.21M) }, false));
            CollectionAssert.AreEqual(new[] { -100M }, ReglaImportesFactura.Bases(new[] { (-121M, 0.21M) }, true), "Un abono");
        }

        [TestMethod]
        public async Task IvaIncluido_SacaLaBase_YAlCambiarElIvaLaRecalcula()
        {
            FacturaProveedorViewModel vm = await VmLista();
            LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];
            Assert.AreEqual(100M, linea.BaseImponible);

            linea.Importe = 121M;
            vm.IvaIncluido = true;
            Assert.AreEqual(100M, linea.BaseImponible);
            Assert.AreEqual(121M, vm.Pedido.Total);
            Assert.AreEqual("Total con IVA", vm.CabeceraImporte);

            linea.CodigoIvaProducto = "R10";
            Assert.AreEqual(110M, linea.BaseImponible);
            Assert.AreEqual(121M, linea.Importe, "Lo escrito no cambia");
        }

        [TestMethod]
        public async Task IvaIncluido_MandaLoEscritoComoTotalEsperado_ParaQueLaApiAviseDelCentimo()
        {
            FacturaProveedorViewModel vm = await VmLista();
            vm.IvaIncluido = true;

            await vm.ComprobarAsync();

            Assert.AreEqual(99.99M, vm.Pedido.Total, "100,00 € al 21 % no se puede: 82,64 + 17,35");
            Assert.AreEqual(100M, _enviadas.Single().TotalEsperado);
        }

        [TestMethod]
        public async Task ProntoPagoDelPlazo_LaBaseEsLaEscrita()
        {
            A.CallTo(() => _servicio.Cabecera("1", "999", A<DateTime>._)).ReturnsLazily((string _, string p, DateTime f) =>
            {
                PedidoCompraDTO c = Cabecera(p, f);
                c.DescuentoPP = 0.05M;
                return Task.FromResult(c);
            });
            FacturaProveedorViewModel vm = await VmLista();

            Assert.AreEqual(100M, vm.Pedido.Lineas[0].BaseImponible, "La de la factura en papel, que ya lleva el descuento");
        }

        [TestMethod]
        public async Task Irpf_ATodasLasLineas_YRestaDelTotal()
        {
            FacturaProveedorViewModel vm = await VmLista();
            vm.PorcentajeIrpf = 15;
            vm.AnadirLineaCommand.Execute(null);

            Assert.IsTrue(vm.Pedido.Lineas.All(l => l.Model.PorcentajeIrpf == 0.15M), "También a la añadida después");
            Assert.AreEqual(106M, vm.Pedido.Total);
        }

        // ---------------- El proveedor ----------------

        [TestMethod]
        public async Task AlElegirProveedor_ProponeLasLineasDeSuUltimaFactura_SinImporte()
        {
            Anteriores(Propuesta("62900001"), Propuesta("62500000", "EX"), new LineaPropuestaCompra { TipoLinea = "3", Cuenta = "21700001" });

            FacturaProveedorViewModel vm = await VmConProveedor();

            Assert.AreEqual("62900001:G21:ADM:CC1:REI|62500000:EX:ADM:CC1:REI",
                string.Join("|", vm.Pedido.Lineas.Select(l => $"{l.Producto}:{l.CodigoIvaProducto}:{l.Departamento}:{l.CentroCoste}:{l.Delegacion}")), "El inmovilizado, no: segunda fase");
            Assert.IsTrue(vm.Pedido.Lineas.All(l => l.Importe == null && l.BaseImponible == 0));
            Assert.AreEqual("Cuota mensual", vm.Pedido.Lineas[0].Texto);
            Assert.AreEqual("Cuenta 62900001", vm.Pedido.Lineas[0].NombreCuenta);
            Assert.AreEqual("REI", vm.Delegacion, "Todas llevan la misma");
            Assert.AreEqual(2, vm.Pedido.Model.Lineas.Count);
            A.CallTo(() => _servicio.Cabecera("1", "999", FECHA)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Delegacion_DeLaCabecera_ATodasLasLineas()
        {
            FacturaProveedorViewModel vm = await VmConProveedor();
            vm.Delegacion = "ALC";
            vm.AnadirLineaCommand.Execute(null);
            Assert.AreEqual("ALC|ALC", string.Join("|", vm.Pedido.Lineas.Select(l => l.Delegacion)));
        }

        [TestMethod]
        public async Task ProveedorSinPropuesta_SePuedeRellenarAMano()
        {
            A.CallTo(() => _pedidos.LeerFacturasAnteriores("1", A<string>._)).ThrowsAsync(new FacturasAnterioresCompraException("Solo Compras."));
            FacturaProveedorViewModel vm = await VmConProveedor();

            Assert.AreEqual(0, vm.Pedido.Lineas.Count);
            Assert.AreEqual("ALG", vm.Delegacion);
            vm.AnadirLineaCommand.Execute(null);
            Assert.AreEqual("2", vm.Pedido.Lineas.Single().TipoLinea);
            Assert.AreEqual(0, _errores.Count);
        }

        [TestMethod]
        public async Task ProveedorConPedidosSinFacturar_LoAvisa()
        {
            A.CallTo(() => _pedidos.LeerFacturasAnteriores("1", A<string>._)).Returns(new FacturasAnterioresCompra
            {
                PedidosSinFacturar = { new PedidoSinFacturarCompra { Pedido = 221050, Fecha = FECHA, Total = 121M } }
            });
            StringAssert.Contains((await VmConProveedor()).AvisoPedidos, "221050 (03/12/26");
        }

        [TestMethod]
        public async Task ProveedorQueNoVale_DiceElMotivo_YNoDejaElAnterior()
        {
            FacturaProveedorViewModel vm = await VmLista();
            A.CallTo(() => _servicio.Cabecera("1", "111", A<DateTime>._)).ThrowsAsync(new PedidoCompraNuevoException("No tiene condiciones de pago.", HttpStatusCode.Conflict));

            vm.Proveedor = "111";
            await vm.UltimaCarga;

            Assert.IsNull(vm.Pedido);
            Assert.AreEqual("No tiene condiciones de pago.", _errores.Single());
            Assert.IsFalse(vm.ComprobarCommand.CanExecute(null));
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task CambiarDeProveedorMientrasSeLee_MandaElUltimo()
        {
            var lento = new TaskCompletionSource<PedidoCompraDTO>();
            A.CallTo(() => _servicio.Cabecera("1", "111", A<DateTime>._)).Returns(lento.Task);
            FacturaProveedorViewModel vm = Vm();
            vm.Proveedor = "111";
            Task primera = vm.UltimaCarga;
            vm.Proveedor = "999";
            await vm.UltimaCarga;
            lento.SetResult(Cabecera("111", FECHA));
            await primera;

            Assert.AreEqual("999", vm.Pedido.Model.Proveedor);
            Assert.AreEqual(1, vm.Pedido.Lineas.Count);
        }

        // ---------------- Comprobar ----------------

        [TestMethod]
        public async Task Comprobar_LoQueFalta_TodoDeUnaVez_SinLlamarALaApi()
        {
            FacturaProveedorViewModel vm = await VmConProveedor();
            vm.AnadirLineaCommand.Execute(null);
            vm.Pedido.Lineas[1].Importe = 10M;
            vm.Fecha = null;
            vm.PagarPorBanco = true;

            await vm.ComprobarAsync();

            foreach (string falta in new[] { "número", "fecha de la factura", "elija la cuenta", "tipo de IVA", "el texto", "el banco", "fecha del apunte" })
            {
                StringAssert.Contains(_errores.Single(), falta);
            }
            Assert.AreEqual(0, _enviadas.Count);
        }

        [TestMethod]
        public async Task Comprobar_MandaLaFacturaEntera_EnEnsayo_SinLasLineasSinImporte()
        {
            Anteriores(Propuesta("62900001"), Propuesta("62500000", "EX"));
            FacturaProveedorViewModel vm = await VmLista();
            vm.TotalFactura = 121M;

            await vm.ComprobarAsync();

            CrearFacturaCmpRequest p = _enviadas.Single();
            Assert.IsTrue(p.Ensayo);
            Assert.IsFalse(p.CrearPago);
            Assert.AreEqual("1|999|0|A-1|TRN|30|G21|NRM|NUEVAVISION\\Prueba", $"{p.Pedido.Empresa}|{p.Pedido.Proveedor}|{p.Pedido.Contacto}|{p.Pedido.FacturaProveedor}|{p.Pedido.FormaPago}|"
                + $"{p.Pedido.PlazosPago}|{p.Pedido.CodigoIvaProveedor}|{p.Pedido.PeriodoFacturacion}|{p.Pedido.Usuario}");
            Assert.AreEqual(FECHA, p.Pedido.Fecha);
            Assert.AreEqual(FECHA, p.FechaFactura);
            Assert.AreEqual(FECHA.AddDays(30), p.Pedido.PrimerVencimiento);
            Assert.AreEqual(121M, p.TotalEsperado);
            Assert.IsNull(p.Banco);
            Assert.IsNull(p.LiquidarConOrden);
            LineaPedidoCompraDTO linea = p.Pedido.Lineas.Single();
            Assert.AreEqual("2|62900001|1|100|G21|0.21", FormattableString.Invariant($"{linea.TipoLinea}|{linea.Producto}|{linea.Cantidad}|{linea.PrecioUnitario}|{linea.CodigoIvaProducto}|{linea.PorcentajeIva}"));
            Assert.IsTrue(linea.Enviado);
            Assert.IsTrue(vm.HayPrevisualizacion);
            Assert.AreEqual("Hay 1 línea sin importe: no entra en la factura.", vm.TextoLineasSinImporte);
            Assert.IsTrue(vm.ContabilizarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Comprobar_SiHaCambiadoLaFecha_ElVencimientoSeVuelveAContarDesdeElla()
        {
            FacturaProveedorViewModel vm = await VmLista();
            vm.Fecha = new DateTime(2026, 11, 2);

            await vm.ComprobarAsync();

            Assert.AreEqual(new DateTime(2026, 12, 2), _enviadas.Single().Pedido.PrimerVencimiento);
        }

        [TestMethod]
        public async Task Comprobar_ConLosAvisosQueBloquean_NoSePuedeContabilizar()
        {
            _api = _ => new CrearFacturaCmpResponse { Previsualizacion = new PrevisualizacionFacturaCompra { Avisos = { new AvisoFacturaCompra { Mensaje = "La cuenta está anulada.", Bloquea = true } } } };
            FacturaProveedorViewModel vm = await VmLista();

            await vm.ComprobarAsync();
            await vm.ContabilizarAsync();

            Assert.IsTrue(vm.HayPrevisualizacion);
            Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null));
            Assert.IsTrue(_enviadas.All(p => p.Ensayo));
        }

        [TestMethod]
        public async Task Comprobar_ConLasComprasCerradas_OfreceLaFecha_YElVencimientoNoSeMueve()
        {
            var propuesta = new DateTime(2026, 12, 20);
            _api = p => new CrearFacturaCmpResponse
            {
                Previsualizacion = p.Pedido.Fecha < propuesta
                    ? new PrevisualizacionFacturaCompra { FechaPropuesta = propuesta, Avisos = { new AvisoFacturaCompra { Codigo = FacturaCompraApiException.CODIGO_FECHA, Bloquea = true } } }
                    : new PrevisualizacionFacturaCompra { PuedeContabilizarse = true }
            };
            FacturaProveedorViewModel vm = await VmLista();

            await vm.ComprobarAsync();

            StringAssert.Contains(_pregunta, "20/12/26");
            Assert.AreEqual(propuesta, vm.Fecha);
            Assert.AreEqual(FECHA.AddDays(30), _enviadas.Last().Pedido.PrimerVencimiento);
            Assert.IsTrue(vm.ContabilizarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task CualquierCambio_DejaSinValorLaComprobacion()
        {
            FacturaProveedorViewModel vm = await VmLista();
            foreach (Action cambio in new Action[] { () => vm.NumeroFactura = "A-2", () => vm.Pedido.Lineas[0].Importe = 50M, () => vm.Pedido.Lineas[0].Departamento = "XXX",
                () => vm.PorcentajeIrpf = 15, () => vm.PagarPorBanco = true, () => vm.Fecha = FECHA.AddDays(1), () => vm.AnadirLineaCommand.Execute(null) })
            {
                vm.Banco = "5";
                await vm.ComprobarAsync();
                Assert.IsTrue(vm.ContabilizarCommand.CanExecute(null));
                cambio();
                Assert.IsFalse(vm.HayPrevisualizacion);
                Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null));
            }
        }

        // ---------------- El pago ----------------

        [TestMethod]
        public async Task BancoYLiquidar_SonExcluyentes()
        {
            A.CallTo(() => _selector.Elegir("999", "1")).Returns(new MovimientoExtractoProveedor { Id = 812345, Fecha = FECHA, Documento = "N/PAGO", ImportePendiente = -121M });
            FacturaProveedorViewModel vm = await VmLista();
            vm.PagarPorBanco = true;
            vm.Banco = "5";
            Assert.AreEqual(FECHA, vm.FechaApunte, "Se propone la de la factura");
            await vm.ComprobarAsync();
            Assert.AreEqual("5||" + FECHA.ToShortDateString(), $"{_enviadas.Last().Banco}|{_enviadas.Last().LiquidarConOrden}|{_enviadas.Last().FechaApunte:d}");

            await vm.LiquidarConCommand.ExecuteAsync(null);
            await vm.ComprobarAsync();
            Assert.IsFalse(vm.PagarPorBanco);
            StringAssert.Contains(vm.TextoMovimiento, "812345");
            Assert.AreEqual("|812345|", $"{_enviadas.Last().Banco}|{_enviadas.Last().LiquidarConOrden}|{_enviadas.Last().FechaApunte}");

            vm.PagarPorBanco = true;
            Assert.IsNull(vm.MovimientoLiquidar);
        }

        [TestMethod]
        public async Task CambiarDeProveedor_QuitaElMovimientoElegido()
        {
            A.CallTo(() => _selector.Elegir("999", "1")).Returns(new MovimientoExtractoProveedor { Id = 1 });
            FacturaProveedorViewModel vm = await VmLista();
            await vm.LiquidarConCommand.ExecuteAsync(null);

            vm.Proveedor = "111";

            Assert.IsNull(vm.MovimientoLiquidar);
        }

        // ---------------- Contabilizar ----------------

        [TestMethod]
        public async Task Contabilizar_MandaLoMismoQueSeComprobo_UneElPdf_YVaciaLaVentana()
        {
            FacturaProveedorViewModel vm = await VmLista();
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(new LecturaFacturaPdf { Estado = "SinLeer", Mensaje = "Escaneada." });
            await vm.CargarPdfAsync(_pdf);
            await vm.ComprobarAsync();

            await vm.ContabilizarAsync();

            StringAssert.Contains(_pregunta, "Se le unirá el PDF");
            Assert.AreEqual(2, _enviadas.Count);
            Assert.IsFalse(_enviadas[1].Ensayo);
            JObject ensayo = JObject.FromObject(_enviadas[0]);
            _ = ensayo.Remove("Ensayo");
            Assert.IsTrue(JToken.DeepEquals(ensayo, JObject.FromObject(_enviadas[1])));
            A.CallTo(() => _servicio.UnirPdf("1", 5001, _pdf)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(_notas.Single(), "asiento 77");
            Assert.IsNull(vm.Proveedor);
            Assert.IsNull(vm.Pedido);
            Assert.IsNull(vm.RutaPdf);
            Assert.IsNull(vm.NumeroFactura);
            Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Contabilizar_SiDiceQueNo_NoMandaNada()
        {
            FacturaProveedorViewModel vm = await VmLista();
            await vm.ComprobarAsync();
            _responde = false;
            await vm.ContabilizarAsync();
            Assert.IsTrue(_enviadas.Single().Ensayo);
            Assert.IsTrue(vm.HayPrevisualizacion);
        }

        [TestMethod]
        public async Task Contabilizar_SiFallaElPdf_DiceQueLaFacturaEstaCreada_YSeReintenta()
        {
            FacturaProveedorViewModel vm = await VmLista();
            await vm.CargarPdfAsync(_pdf);
            vm.NumeroFactura = "A-1"; vm.Fecha = FECHA;
            vm.Pedido.Lineas[0].Importe = 100M;
            A.CallTo(() => _servicio.UnirPdf("1", 5001, _pdf)).ThrowsAsync(new InvalidOperationException("Sin almacén.")).Once();
            await vm.ComprobarAsync();
            await vm.ContabilizarAsync();

            StringAssert.Contains(_notas.Single(), "ESTÁ CREADA");
            StringAssert.Contains(_notas.Single(), "Sin almacén.");
            Assert.AreEqual(5001, vm.PdfPendientes.Single().Factura);
            Assert.IsNull(vm.Pedido, "Lo contabilizado no se puede volver a mandar");

            await vm.ReintentarPdfCommand.ExecuteAsync(vm.PdfPendientes[0]);
            Assert.AreEqual(0, vm.PdfPendientes.Count);
            Assert.AreEqual(1, _enviadas.Count(p => !p.Ensayo));
        }

        [TestMethod]
        public async Task Contabilizar_SinRespuesta_NoDiceQueNoSeHaCreado()
        {
            foreach (Exception fallo in new Exception[] { new TaskCanceledException("tiempo"), new FacturaCompraApiException("pasarela", HttpStatusCode.GatewayTimeout) })
            {
                _errores.Clear();
                FacturaProveedorViewModel vm = await VmLista();
                await vm.ComprobarAsync();
                Func<CrearFacturaCmpRequest, CrearFacturaCmpResponse> buena = _api;
                _api = _ => throw fallo;
                await vm.ContabilizarAsync();
                _api = buena;

                StringAssert.Contains(_errores.Single(), "No se sabe si la factura se ha creado");
                Assert.IsFalse(vm.HayPrevisualizacion, "Hay que volver a comprobar");
                Assert.IsNotNull(vm.Pedido);
                Assert.IsFalse(vm.EstaOcupado);
            }
        }

        [TestMethod]
        public async Task Contabilizar_SiLaApiDiceQueNo_SuMensaje_YNoSePierdeNada()
        {
            FacturaProveedorViewModel vm = await VmLista();
            await vm.ComprobarAsync();
            _api = _ => throw new FacturaCompraApiException("El movimiento ya no está pendiente.", HttpStatusCode.Conflict);

            await vm.ContabilizarAsync();

            Assert.AreEqual("El movimiento ya no está pendiente.", _errores.Single());
            Assert.AreEqual(100M, vm.Pedido.Lineas[0].Importe);
            Assert.AreEqual(0, _notas.Count);
        }

        [TestMethod]
        public async Task Contabilizar_YaRegistrada_NoDiceQueLaHaCreado_NiUneElPdf()
        {
            FacturaProveedorViewModel vm = await VmLista();
            await vm.ComprobarAsync();
            _api = _ => new CrearFacturaCmpResponse { Exito = true, YaExistia = true, Factura = 4000 };

            await vm.ContabilizarAsync();

            StringAssert.Contains(_notas.Single(), "no se ha creado nada");
            A.CallTo(() => _servicio.UnirPdf(A<string>._, A<int>._, A<string>._)).MustNotHaveHappened();
        }

        // ---------------- El PDF ----------------

        private static LecturaFacturaPdf Lectura(params (decimal Porcentaje, decimal Base)[] tipos) => new()
        {
            Estado = "Leida", Mensaje = "Compruebe la fecha.", Proveedor = { Valor = "999" }, NumeroFactura = { Valor = "F-26/7" }, Fecha = { Valor = FECHA }, Total = { Valor = 121M },
            ImportesPorTipoIva = tipos.Select(t => new ImportePorTipoIvaCompra { PorcentajeIva = t.Porcentaje, BaseImponible = t.Base }).ToList()
        };

        [TestMethod]
        public async Task Pdf_RellenaLaCabeceraYLaBase_EnLaLineaDeSuUltimaFactura()
        {
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(Lectura((0.21M, 100M)));
            FacturaProveedorViewModel vm = Vm();

            await vm.SoltarAsync(new[] { _pdf });

            Assert.AreEqual("999|F-26/7|121", $"{vm.Proveedor}|{vm.NumeroFactura}|{vm.TotalFactura}");
            Assert.AreEqual(FECHA, vm.Fecha);
            Assert.AreEqual("62900001:100", string.Join("|", vm.Pedido.Lineas.Select(l => $"{l.Producto}:{l.Importe}")));
            Assert.AreEqual("Compruebe la fecha.", vm.MensajePdf);
            Assert.AreEqual(Path.GetFileName(_pdf), vm.NombrePdf);
        }

        [TestMethod]
        public async Task Pdf_SinProveedor_LasBasesEsperanAQueSeElija()
        {
            LecturaFacturaPdf lectura = Lectura((0.21M, 100M));
            lectura.Proveedor.Valor = null;
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(lectura);
            FacturaProveedorViewModel vm = Vm();
            await vm.CargarPdfAsync(_pdf);
            Assert.IsNull(vm.Pedido);

            vm.Proveedor = "999";
            await vm.UltimaCarga;

            Assert.AreEqual(100M, vm.Pedido.Lineas.Single().Importe);
        }

        [TestMethod]
        public async Task Pdf_ConDosLineasDelMismoIva_NoEligeUna_YConUnTipoNuevo_AnadeLinea()
        {
            Anteriores(Propuesta("62900001"), Propuesta("62500000"));
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(Lectura((0.21M, 100M), (0.10M, 50M)));
            FacturaProveedorViewModel vm = Vm();

            await vm.CargarPdfAsync(_pdf);

            Assert.AreEqual("62900001:|62500000:|:50", string.Join("|", vm.Pedido.Lineas.Select(l => $"{l.Producto}:{l.Importe}")));
            Assert.AreEqual("R10", vm.Pedido.Lineas[2].CodigoIvaProducto);
            StringAssert.Contains(vm.MensajePdf, "Reparta");
            StringAssert.Contains(vm.MensajePdf, "línea nueva");
        }

        [TestMethod]
        public async Task Pdf_LoQueNoSeLee_NoDejaElDatoDeLaFacturaAnterior()
        {
            FacturaProveedorViewModel vm = await VmLista();
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(new LecturaFacturaPdf { Estado = "Leida", Proveedor = { Valor = "999" } });
            await vm.CargarPdfAsync(_pdf);
            Assert.IsNull(vm.NumeroFactura);
            Assert.IsNull(vm.Fecha);
        }

        [TestMethod]
        public async Task Pdf_SiNoSePuedeLeer_SeQuedaParaUnirlo_YLoQueNoEsPdfNo()
        {
            A.CallTo(() => _servicio.LeerPdf(_pdf)).ThrowsAsync(new InvalidOperationException("Fallo."));
            FacturaProveedorViewModel vm = Vm();
            await vm.CargarPdfAsync(_pdf);
            Assert.AreEqual(_pdf, vm.RutaPdf);
            StringAssert.Contains(vm.MensajePdf, "Rellene usted los datos");

            vm.QuitarPdfCommand.Execute(null);
            await vm.CargarPdfAsync(@"C:\factura.docx");
            await vm.SoltarAsync(new[] { _pdf, _pdf });
            Assert.IsNull(vm.RutaPdf);
            Assert.AreEqual(2, _errores.Count);
        }

        [TestMethod]
        public async Task FacturaYaRegistrada_ConPdf_OfreceUnirselo()
        {
            _api = _ => new CrearFacturaCmpResponse { Ensayo = true, YaExistia = true, Factura = 4000, Previsualizacion = new PrevisualizacionFacturaCompra() };
            A.CallTo(() => _servicio.LeerPdf(_pdf)).Returns(Lectura((0.21M, 100M)));
            FacturaProveedorViewModel vm = Vm();
            await vm.CargarPdfAsync(_pdf);

            await vm.ComprobarAsync();

            StringAssert.Contains(_pregunta, "ya está registrada (factura 4000)");
            A.CallTo(() => _servicio.UnirPdf("1", 4000, _pdf)).MustHaveHappenedOnceExactly();
        }

        // ---------------- El menú ----------------

        [TestMethod]
        public async Task Menu_SoloSaleSiLaApiLoDice()
        {
            var navegacion = A.Fake<IServicioNavegacion>();
            var vm = new PedidoCompraViewModel(navegacion, A.Fake<IConfiguracion>(), A.Fake<IResolutorNesto>(), _servicio);
            Assert.AreEqual(Visibility.Collapsed, vm.FacturaProveedorVisible);

            A.CallTo(() => _servicio.PuedeUsar()).ThrowsAsync(new HttpRequestException()).Once();
            await vm.CargarPermisoFacturaProveedorAsync();
            Assert.IsFalse(vm.AbrirFacturaProveedorCommand.CanExecute(null));

            A.CallTo(() => _servicio.PuedeUsar()).Returns(true);
            await vm.CargarPermisoFacturaProveedorAsync();
            Assert.AreEqual(Visibility.Visible, vm.FacturaProveedorVisible);
            vm.AbrirFacturaProveedorCommand.Execute(null);
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "FacturaProveedorView")).MustHaveHappenedOnceExactly();
        }

        // ---------------- El contrato con la API ----------------

        private sealed class Api : HttpMessageHandler
        {
            public HttpStatusCode Estado { get; set; } = HttpStatusCode.OK;
            public string Cuerpo { get; set; } = "{}";
            public string Peticion { get; private set; }
            public string Enviado { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = $"{request.Method} {request.RequestUri.PathAndQuery}";
                Enviado = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(Estado) { Content = new StringContent(Cuerpo) };
            }
        }

        private static ServicioFacturaProveedor Servicio(Api api)
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api, false) { BaseAddress = new Uri("https://api/api/") });
            return new ServicioFacturaProveedor(fabrica);
        }

        [TestMethod]
        public async Task Servicio_LasDireccionesYLosContratos()
        {
            var api = new Api { Cuerpo = "true" };
            Assert.IsTrue(await Servicio(api).PuedeUsar());
            Assert.AreEqual("GET /api/FacturasProveedor/PuedeUsar", api.Peticion);

            api.Cuerpo = @"{""Empresa"":""1"",""Proveedor"":""999"",""PrimerVencimiento"":""2027-01-02T00:00:00"",""Lineas"":[]}";
            Assert.AreEqual(new DateTime(2027, 1, 2), (await Servicio(api).Cabecera("1", " 999", FECHA)).PrimerVencimiento);
            Assert.AreEqual("GET /api/PedidosCompra/1/Nuevo?proveedor=999&fecha=2026-12-03", api.Peticion);

            api.Cuerpo = @"{""Estado"":""Leida"",""Mensaje"":""M"",""Proveedor"":{""Valor"":""999"",""Seguridad"":""Seguro""},""Fecha"":{""Valor"":""2026-12-03T00:00:00"",""Seguridad"":""Dudoso"",""Motivo"":""X""},
                ""Total"":{""Valor"":121.0},""ImportesPorTipoIva"":[{""PorcentajeIva"":0.21,""BaseImponible"":100.0}]}";
            LecturaFacturaPdf lectura = await Servicio(api).LeerPdf(_pdf);
            Assert.AreEqual("POST /api/FacturasProveedor/Leer", api.Peticion);
            StringAssert.Contains(api.Enviado, "name=fichero");
            Assert.AreEqual("999", lectura.Proveedor.Valor);
            Assert.AreEqual(FECHA, lectura.Fecha.Valor);
            Assert.AreEqual(0.21M, lectura.ImportesPorTipoIva.Single().PorcentajeIva);

            api.Estado = HttpStatusCode.Created;
            api.Cuerpo = @"{""Id"":7,""FacturaCmp"":""5001""}";
            await Servicio(api).UnirPdf("1", 5001, _pdf);
            Assert.AreEqual("POST /api/PedidosCompra/1/Facturas/5001/Documentos", api.Peticion);
        }

        [TestMethod]
        public async Task Servicio_Contabilizar_LeeLaPrevision_YDistingueLosErrores()
        {
            var api = new Api
            {
                Cuerpo = @"{""Ensayo"":true,""Previsualizacion"":{""Total"":121.0,""PuedeContabilizarse"":true,""Asiento"":[{""TipoCuenta"":""Contable"",""Cuenta"":""62900001"",""Debe"":100.0}],
                    ""Pago"":{""Tipo"":""Banco"",""NombreBanco"":""B"",""Importe"":121.0,""PendienteFactura"":0.0}}}"
            };
            var peticion = new CrearFacturaCmpRequest { Ensayo = true, Banco = "5", FechaApunte = FECHA, Pedido = Cabecera("999", FECHA) };

            CrearFacturaCmpResponse r = await Servicio(api).Contabilizar(peticion);

            Assert.AreEqual("POST /api/PedidosCompra/CrearAlbaranYFactura", api.Peticion);
            Assert.AreEqual("True|5", $"{JObject.Parse(api.Enviado)["Ensayo"]}|{JObject.Parse(api.Enviado)["Banco"]}");
            Assert.AreEqual(100M, r.Previsualizacion.Asiento.Single().Debe);
            Assert.AreEqual("Banco", r.Previsualizacion.Pago.Tipo);

            api.Estado = HttpStatusCode.Conflict;
            api.Cuerpo = @"{""error"":{""code"":""PAGO_FACTURA_COMPRA_NO_POSIBLE"",""message"":""Ya no está pendiente.""}}";
            Assert.AreEqual("Ya no está pendiente.", (await Assert.ThrowsExceptionAsync<FacturaCompraApiException>(() => Servicio(api).Contabilizar(peticion))).Message);
            api.Cuerpo = @"{""Codigo"":""FechaCompraNoPermitida"",""Fecha"":""2026-12-03T00:00:00"",""FechaPropuesta"":""2026-12-20T00:00:00"",""Message"":""Cerradas""}";
            _ = await Assert.ThrowsExceptionAsync<FechaCompraNoPermitidaException>(() => Servicio(api).Contabilizar(peticion));
        }

        /// <summary>El cuadre de banco usa la misma petición: no le puede cambiar el JSON.</summary>
        [TestMethod]
        public void Peticion_SinLoNuevo_ViajaComoSiempre()
        {
            CollectionAssert.AreEquivalent(new[] { "Pedido", "CrearPago", "ContraPartidaPago", "Documento", "FechaFactura" },
                JObject.FromObject(new CrearFacturaCmpRequest { CrearPago = true }).Properties().Select(p => p.Name).ToArray());
        }

        // ---------------- La vista de verdad (fuera de la pantalla) ----------------

        [TestMethod]
        public void Vista_PintaLasLineasYElResultado_YSeDesmontaSinError()
        {
            EnSta(() =>
            {
                var resolutor = A.Fake<IResolutorNesto>();
                A.CallTo(() => resolutor.Resolver<SelectorProveedorViewModel>()).ReturnsLazily(() => new SelectorProveedorViewModel(A.Fake<ISelectorProveedorService>()));
                var fabrica = A.Fake<IClienteApiFactory>();
                A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(new Api { Cuerpo = @"[{""Numero"":""5"",""Nombre"":""BANCO DE PRUEBA""}]" }) { BaseAddress = new Uri("https://api/api/") });
                A.CallTo(() => resolutor.Resolver<IClienteApiFactory>()).Returns(fabrica);
                using (Contenedor.Sustituir(resolutor))
                {
                    Anteriores(Propuesta("62900001"), Propuesta("62500000", "EX"));
                    _api = p => new CrearFacturaCmpResponse
                    {
                        Previsualizacion = new PrevisualizacionFacturaCompra
                        {
                            Total = 121M, PuedeContabilizarse = false,
                            Avisos = { new AvisoFacturaCompra { Mensaje = "El total no coincide." }, new AvisoFacturaCompra { Mensaje = "La cuenta está anulada.", Bloquea = true } },
                            Vencimientos = { new VencimientoFacturaCompra { Fecha = FECHA, Importe = 121M, FormaPago = "TRN" } },
                            Asiento = { new ApunteFacturaCompra { Cuenta = "62900001", Concepto = "Gasto", Debe = 100M }, new ApunteFacturaCompra { Cuenta = "47200021", Concepto = "IVA", Debe = 21M }, new ApunteFacturaCompra { Cuenta = "999", Concepto = "Proveedor", Haber = 121M } },
                            Pago = new PagoFacturaCompra { Tipo = "Banco", NombreBanco = "BANCO DE PRUEBA", FechaApunte = FECHA, Importe = 121M, Asiento = { new ApunteFacturaCompra { Cuenta = "999", Debe = 121M }, new ApunteFacturaCompra { Cuenta = "57200005", Haber = 121M } } }
                        }
                    };
                    FacturaProveedorViewModel vm = Vm();
                    vm.Fecha = FECHA;
                    vm.Proveedor = "999";
                    vm.NumeroFactura = "A-1";
                    vm.Pedido.Lineas[0].Importe = 100M;
                    var vista = new FacturaProveedorView(vm);
                    var ventana = new Window { Content = vista, Width = 1300, Height = 850, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
                    try
                    {
                        ventana.Show();
                        Esperar();
                        vm.PagarPorBanco = true;
                        ((SelectorBanco)vista.FindName("SelectorBanco")).SetCurrentValue(SelectorBanco.SeleccionadoProperty, "5");
                        Assert.AreEqual("5", vm.Banco);
                        vm.ComprobarCommand.Execute(null);
                        vm.PdfPendientes.Add(new PdfPendienteDeUnir { Factura = 5001, Ruta = "factura.pdf" });
                        Esperar();
                        Assert.AreEqual(0, _errores.Count, string.Join("\n", _errores));

                        Assert.AreEqual(Colors.White, ((SolidColorBrush)vista.Background).Color);
                        var rejilla = (DataGrid)vista.FindName("grdLineas");
                        Assert.AreEqual(2, rejilla.Items.Count);
                        Assert.AreEqual("REI", ((ComboBox)vista.FindName("cmbDelegacion")).SelectedValue);
                        Assert.AreEqual(3, ((DataGrid)vista.FindName("grdAsiento")).Items.Count);
                        Assert.AreEqual(2, ((ItemsControl)vista.FindName("Avisos")).Items.Count);
                        Captura(vista);

                        // Elegir y editar una línea
                        rejilla.SelectedIndex = 1;
                        Esperar();
                        Assert.AreSame(vm.Pedido.Lineas[1], vm.Imputacion.Linea);
                        rejilla.CurrentCell = new DataGridCellInfo(vm.Pedido.Lineas[1], (DataGridColumn)vista.FindName("colImporte"));
                        Assert.IsTrue(rejilla.BeginEdit());
                        Esperar();
                        ((TextBox)((DataGridColumn)vista.FindName("colImporte")).GetCellContent(vm.Pedido.Lineas[1])).Text = "50";
                        Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Row, true));
                        Assert.AreEqual(50M, vm.Pedido.Lineas[1].Importe);
                        Assert.AreEqual(171M, vm.Pedido.Total);
                        Assert.IsFalse(vm.HayPrevisualizacion);
                        vm.QuitarLineaCommand.Execute(null);
                        Assert.AreEqual(1, rejilla.Items.Count);

                        vista.DataContext = null;
                        Esperar();
                    }
                    finally
                    {
                        ventana.Close();
                    }
                }
            });
        }

        /// <summary>Nesto#669: «ca» e Intro en la rejilla de verdad: queda «CA», rellena delegación y departamento y pasa al campo siguiente.</summary>
        [TestMethod]
        public void Vista_CentroDeCosteEIntro_RellenaYPasaAlSiguiente()
        {
            EnSta(() =>
            {
                var codigos = A.Fake<ControlesUsuario.Services.IServicioCodigosMaestros>();
                A.CallTo(() => codigos.Catalogo("1")).Returns(new ControlesUsuario.Models.CatalogoCodigosMaestros(new Dictionary<string, IReadOnlyList<ControlesUsuario.Models.CodigoMaestro>>
                {
                    ["CentroCoste"] = new[] { new ControlesUsuario.Models.CodigoMaestro { Codigo = "CA", Rellena = new Dictionary<string, string> { ["Delegacion"] = "NUE", ["Departamento"] = "ADM" } } }
                }));
                var resolutor = A.Fake<IResolutorNesto>();
                A.CallTo(() => resolutor.Resolver<SelectorProveedorViewModel>()).ReturnsLazily(() => new SelectorProveedorViewModel(A.Fake<ISelectorProveedorService>()));
                var fabrica = A.Fake<IClienteApiFactory>();
                A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(new Api { Cuerpo = "[]" }) { BaseAddress = new Uri("https://api/api/") });
                A.CallTo(() => resolutor.Resolver<IClienteApiFactory>()).Returns(fabrica); // sin ella, el selector de banco saca un mensaje y se queda esperando
                A.CallTo(() => resolutor.Resolver<ControlesUsuario.Services.IServicioCodigosMaestros>()).Returns(codigos);
                using (Contenedor.Sustituir(resolutor))
                {
                    Anteriores(Propuesta("62900001"), Propuesta("62500000", "EX"));
                    FacturaProveedorViewModel vm = Vm();
                    vm.Fecha = FECHA;
                    vm.Proveedor = "999";
                    var vista = new FacturaProveedorView(vm);
                    var ventana = new Window { Content = vista, Width = 1300, Height = 850, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
                    try
                    {
                        ventana.Show();
                        Esperar();
                        var rejilla = (DataGrid)vista.FindName("grdLineas");
                        LineaPedidoCompraWrapper linea = vm.Pedido.Lineas[0];
                        DataGridColumn centro = rejilla.Columns.Single(c => (string)c.Header == "Centro de coste");
                        rejilla.SelectedItem = linea;
                        rejilla.CurrentCell = new DataGridCellInfo(linea, centro);
                        Assert.IsTrue(rejilla.BeginEdit());
                        Esperar();
                        var casilla = (ComboBox)VisualTreeHelper.GetChild(centro.GetCellContent(linea), 0);
                        _ = casilla.Focus();
                        Esperar();
                        Assert.IsTrue(casilla.IsKeyboardFocusWithin, "Sin el foco esta prueba no vale");
                        casilla.Text = "ca";
                        Intro();
                        Esperar();
                        Assert.AreEqual("CA|NUE|ADM", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");
                        CollectionAssert.AreEqual(new[] { "Centro de coste", "Delegación", "Departamento" },
                            rejilla.Columns.Select(col => col.Header as string).Where(h => h is "Centro de coste" or "Delegación" or "Departamento").ToArray());

                        // La delegación y el departamento, tecleados después: el centro ya no los pisa
                        Assert.AreEqual("Delegación", rejilla.CurrentCell.Column.Header);
                        Teclear("alco");
                        Assert.AreEqual("ALC", linea.Delegacion);
                        Intro();
                        Assert.AreEqual("Departamento", rejilla.CurrentCell.Column.Header);
                        ((TextBox)System.Windows.Input.Keyboard.FocusedElement).Text = "TIE";
                        Intro();
                        Assert.AreEqual("CA|ALC|TIE", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");
                        Assert.AreSame(vm.Pedido.Lineas[1], rejilla.CurrentCell.Item, "De la última, a la línea siguiente");
                        Assert.AreSame(vm.Pedido.Lineas[1], vm.Imputacion.Linea);

                        // Al final de la última línea se añade otra; si está en blanco, no
                        Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Row, true));
                        void AlFinal()
                        {
                            LineaPedidoCompraWrapper ultima = vm.Pedido.Lineas.Last();
                            DataGridColumn departamento = rejilla.Columns.Single(col => col.Header as string == "Departamento");
                            rejilla.ScrollIntoView(ultima, departamento);
                            rejilla.CurrentCell = new DataGridCellInfo(ultima, departamento);
                            Assert.IsTrue(rejilla.BeginEdit());
                            Esperar();
                            _ = ((UIElement)VisualTreeHelper.GetChild(departamento.GetCellContent(ultima), 0)).Focus();
                            Intro();
                        }
                        AlFinal();
                        Assert.AreEqual(3, vm.Pedido.Lineas.Count);
                        Assert.AreEqual(("Cuenta", true), (rejilla.CurrentCell.Column.Header, ReferenceEquals(vm.Pedido.Lineas[2], rejilla.CurrentCell.Item)));
                        AlFinal();
                        Assert.AreEqual(3, vm.Pedido.Lineas.Count);
                        Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Row, true));
                        Assert.AreEqual("REI", vm.Pedido.Lineas[1].Delegacion);
                    }
                    finally
                    {
                        ventana.Close();
                    }
                }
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

        /// <summary>Solo si se pide: para mirar la ventana sin abrir Nesto (NESTO_CAPTURAS = carpeta).</summary>
        private static void Captura(FrameworkElement vista)
        {
            string carpeta = Environment.GetEnvironmentVariable("NESTO_CAPTURAS");
            if (string.IsNullOrEmpty(carpeta))
            {
                return;
            }
            var imagen = new RenderTargetBitmap((int)vista.ActualWidth, (int)vista.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            imagen.Render(vista);
            var codificador = new PngBitmapEncoder();
            codificador.Frames.Add(BitmapFrame.Create(imagen));
            using FileStream fichero = File.Create(Path.Combine(carpeta, "factura_proveedor.png"));
            codificador.Save(fichero);
        }

        private static void Esperar() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }
    }
}

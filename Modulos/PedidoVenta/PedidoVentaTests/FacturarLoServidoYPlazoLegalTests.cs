using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Nesto.Modulos.PedidoVenta.Models.Facturas;
using Nesto.Modulos.PedidoVenta.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 01/12/26 (fin de mes de noviembre): en el detalle del pedido, los 60 días (Ley 3/2004) al crear la factura, «Facturar lo
    /// servido» con el ensayo delante, qué entra antes de «Crear factura» (Nesto#658), el texto de «Al completar» tal cual (NestoAPI#915).
    /// </summary>
    [TestClass]
    public class FacturarLoServidoYPlazoLegalTests
    {
        private const int NUMERO = 931867;

        private const string CUERPO_409 = "{\"error\":{\"code\":\"PLAZO_LEGAL_SIN_ACEPTAR\",\"message\":\"El cliente 8518/2 pagaría a 78 días… No se ha facturado: para facturarlo igualmente, acéptelo y vuelva a facturar.\"," +
            "\"details\":{\"pedido\":931867,\"PlazoLegal\":{\"Calculable\":true,\"Supera\":true,\"Dias\":78,\"DiasDeExceso\":18,\"Texto\":\"El cliente 8518/2 pagaría a 78 días de la entrega más antigua.\"}}}}";

        #region Servicio (sin red)

        private class Respuesta : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public List<string> Cuerpos { get; } = new List<string>();
            public List<string> Urls { get; } = new List<string>();

            public Respuesta(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri.ToString());
                Cuerpos.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo ?? string.Empty) };
            }
        }

        private static PedidoVentaService Servicio(Respuesta handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            return new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory);
        }

        [TestMethod]
        public async Task CrearFactura_ConPlazoLegalFalse_LoMandaYEl409LlegaConSuCodigoYSuBloque()
        {
            var handler = new Respuesta(HttpStatusCode.Conflict, CUERPO_409);

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFacturacionException>(() => Servicio(handler).CrearFacturaVenta("1", NUMERO, false));

            Assert.AreEqual(false, JObject.Parse(handler.Cuerpos.Single()).Value<bool>("PlazoLegalAceptado"));
            StringAssert.EndsWith(handler.Urls.Single(), "Facturas/CrearFactura");
            Assert.IsTrue(ex.EsPlazoLegalSinAceptar);
            Assert.AreEqual(HttpStatusCode.Conflict, ex.StatusCode);
            Assert.AreEqual(78, ex.PlazoLegal.Dias);
            Assert.AreEqual("El cliente 8518/2 pagaría a 78 días de la entrega más antigua.", ex.PlazoLegal.Texto);
            StringAssert.StartsWith(ex.TextoApi, "El cliente 8518/2 pagaría a 78 días…");
        }

        [TestMethod]
        public async Task CrearFactura_SinPlazoLegal_ElCuerpoEsElDeSiempre()
        {
            var handler = new Respuesta(HttpStatusCode.OK, "{\"NumeroFactura\":\"NV26/1\",\"Empresa\":\"1\",\"NumeroPedido\":931867}");

            CrearFacturaResponseDTO resultado = await Servicio(handler).CrearFacturaVenta("1", NUMERO);

            Assert.AreEqual("NV26/1", resultado.NumeroFactura);
            Assert.IsNull(JObject.Parse(handler.Cuerpos.Single())["PlazoLegalAceptado"], "Sin plazo legal no se manda el campo (como antes)");
        }

        [TestMethod]
        public async Task CrearFactura_AlCompletarConPendientes_ElTextoDeLaApiSinNadaDelante()
        {
            var handler = new Respuesta(HttpStatusCode.BadRequest,
                "{\"error\":{\"code\":\"FACTURACION_AL_COMPLETAR_CON_PENDIENTES\",\"message\":\"No se puede facturar todavía: el pedido está en modo de facturación «Al completar el pedido» y le quedan 2 líneas sin albarán.\"}}");

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFacturacionException>(() => Servicio(handler).CrearFacturaVenta("1", NUMERO, false));

            Assert.AreEqual("No se puede facturar todavía: el pedido está en modo de facturación «Al completar el pedido» y le quedan 2 líneas sin albarán.",
                DetallePedidoViewModel.TextoErrorCrearFactura(ex));
            Assert.AreEqual(DetallePedidoViewModel.TextoErrorCrearFactura(ex), DetallePedidoViewModel.TextoErrorFacturaTrasAlbaran(ex));
        }

        [TestMethod]
        public async Task FacturarLoServido_403DeTexto_LlegaTalCual()
        {
            var handler = new Respuesta(HttpStatusCode.Forbidden, "\"No tiene permiso para facturar lo servido de un pedido sin completar: pídaselo a Facturación.\"");

            var ex = await Assert.ThrowsExceptionAsync<ErrorApiFacturacionException>(() => Servicio(handler).FacturarLoServido(
                new FacturarLoServidoRequestDTO { Empresa = "1", Pedido = NUMERO, Ensayo = true }));

            StringAssert.EndsWith(handler.Urls.Single(), "Facturas/FacturarLoServido");
            Assert.AreEqual(true, JObject.Parse(handler.Cuerpos.Single()).Value<bool>("Ensayo"));
            Assert.AreEqual("No tiene permiso para facturar lo servido de un pedido sin completar: pídaselo a Facturación.", ex.TextoApi);
            Assert.AreEqual(HttpStatusCode.Forbidden, ex.StatusCode);
        }

        #endregion

        #region Detalle del pedido

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = NUMERO,
            cliente = "8518",
            contacto = "2",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, estado = 2, Albaran = 734471 },
                new LineaPedidoVentaDTO { id = 2, Producto = "38094", Cantidad = 1, almacen = "ALG", tipoLinea = 1, estado = -1 }
            }
        };

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos, PedidoVentaDTO pedido = null)
        {
            A.CallTo(() => servicio.cargarPedido(A<string>._, A<int>._)).ReturnsLazily(() => Task.FromResult(Pedido()));
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(pedido ?? Pedido());
            return vm;
        }

        private static ErrorApiFacturacionException Error409() => ErrorApiFacturacionException.Desde(HttpStatusCode.Conflict, CUERPO_409);

        [TestMethod]
        public async Task CrearFactura_409DeLos60Dias_SiAcepta_RepiteConTrue()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.CrearFacturaVenta("1", NUMERO, false)).ThrowsAsync(Error409());
            A.CallTo(() => servicio.CrearFacturaVenta("1", NUMERO, true)).Returns(Task.FromResult(new CrearFacturaResponseDTO { NumeroFactura = "NV26/9" }));
            string pregunta = null;
            A.CallTo(() => dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_PLAZO_LEGAL, A<string>._, true))
                .Invokes((string t, string m, bool d) => pregunta = m).Returns(true);
            var vm = Vm(servicio, dialogos);

            CrearFacturaResponseDTO resultado = await vm.CrearFacturaConPlazoLegalAsync("1", NUMERO);

            Assert.AreEqual("NV26/9", resultado.NumeroFactura);
            StringAssert.StartsWith(pregunta, "El cliente 8518/2 pagaría a 78 días de la entrega más antigua.");
            StringAssert.EndsWith(pregunta, DetallePedidoViewModel.PREGUNTA_PLAZO_LEGAL);
        }

        [TestMethod]
        public async Task CrearFactura_409DeLos60Dias_SiNoAcepta_NoFactura()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.CrearFacturaVenta("1", NUMERO, false)).ThrowsAsync(Error409());
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(false);
            var vm = Vm(servicio, dialogos);

            CrearFacturaResponseDTO resultado = await vm.CrearFacturaConPlazoLegalAsync("1", NUMERO);

            Assert.IsNull(resultado);
            A.CallTo(() => servicio.CrearFacturaVenta(A<string>._, A<int>._, true)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ConfirmacionCrearFactura_DiceQueEntraYQueSeQueda()
        {
            var lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = 2, Albaran = 734471, Cantidad = 1, PrecioUnitario = 100, AplicarDescuento = false, iva = "G21" },
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = 2, Albaran = 734472, Cantidad = 1, PrecioUnitario = 10, AplicarDescuento = false, iva = "G21" },
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = -1, Cantidad = 1, PrecioUnitario = 5 },
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = 1, Cantidad = 1, PrecioUnitario = 5 },
                new LineaPedidoVentaDTO { tipoLinea = 0, estado = -1, texto = "Comentario" },
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = 4, Albaran = 700000, Cantidad = 1, PrecioUnitario = 50 }
            };
            decimal total = lineas.Where(l => l.estado == 2).Sum(l => l.Total);

            string texto = DetallePedidoViewModel.TextoConfirmacionCrearFactura(lineas);

            StringAssert.StartsWith(texto, $"Se facturarán 2 líneas de 2 albaranes ({total.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("es-ES"))}). " +
                "Quedan 2 líneas sin servir que no entran en esta factura.");
            StringAssert.EndsWith(texto, "¿Desea crear la factura del pedido?");
        }

        [TestMethod]
        public void ConfirmacionCrearFactura_SinPendientes_NoHablaDeLoQueQueda()
        {
            string texto = DetallePedidoViewModel.TextoConfirmacionCrearFactura(new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { tipoLinea = 1, estado = 2, Albaran = 734471, Cantidad = 1 }
            });

            StringAssert.StartsWith(texto, "Se facturarán 1 línea de 1 albarán (");
            Assert.IsFalse(texto.Contains("sin servir"));
        }

        [TestMethod]
        public void FacturarLoServido_SoloConElPermisoYAlgoEnAlbaran()
        {
            var vm = Vm(A.Fake<IPedidoVentaService>(), A.Fake<IServicioDialogos>());
            Assert.IsFalse(vm.PuedeFacturarLoServido, "Sin el permiso no se ve");

            vm.PermisoFacturarLoServido = true;
            Assert.IsTrue(vm.PuedeFacturarLoServido);
            Assert.IsTrue(vm.FacturarLoServidoCommand.CanExecute(null));

            var sinAlbaran = Pedido();
            foreach (var l in sinAlbaran.Lineas) { l.estado = -1; }
            vm.pedido = new PedidoVentaWrapper(sinAlbaran);
            Assert.IsFalse(vm.PuedeFacturarLoServido, "Sin nada en albarán no se ve");
        }

        [TestMethod]
        public async Task FacturarLoServido_PermisoDelParametro_SoloConUno()
        {
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.PermitirFacturarLoServido)).Returns(Task.FromResult("1"));
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion, A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                A.Fake<IServicioDialogos>(), A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());

            await vm.CargarPermisoFacturarLoServidoAsync();
            Assert.IsTrue(vm.PermisoFacturarLoServido);

            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.PermitirFacturarLoServido)).Returns(Task.FromResult("0"));
            await vm.CargarPermisoFacturarLoServidoAsync();
            Assert.IsFalse(vm.PermisoFacturarLoServido);
        }

        private static FacturarLoServidoDTO Ensayo(bool sePuede = true, bool supera = false) => new FacturarLoServidoDTO
        {
            Empresa = "1",
            Pedido = NUMERO,
            Ensayo = true,
            SePuedeFacturar = sePuede,
            Motivo = sePuede ? null : "Lo servido se factura en el fin de mes.",
            ModoFacturacion = "Al completar el pedido",
            Albaranes = new List<AlbaranFacturarLoServidoDTO>
            {
                new AlbaranFacturarLoServidoDTO { Albaran = 734471, Fecha = new DateTime(2026, 11, 25), BaseImponible = 100, Total = 121,
                    Lineas = new List<LineaFacturarLoServidoDTO> { new LineaFacturarLoServidoDTO { Linea = 1, Producto = "38093", Descripcion = "Crema", Cantidad = 2, Total = 121 } } }
            },
            BaseImponible = 100,
            Total = 121,
            LineasPendientes = new List<LineaFacturarLoServidoDTO> { new LineaFacturarLoServidoDTO { Linea = 2, Producto = "38094", Cantidad = 1, Total = 12.1m } },
            BaseImponiblePendiente = 10,
            TotalPendiente = 12.1m,
            FormaPago = "RCB",
            PlazosPago = "2/30",
            Vencimientos = new List<DateTime> { new DateTime(2026, 12, 31), new DateTime(2027, 1, 30) },
            PlazoLegal = new PlazoLegalFinDeMesDTO { Calculable = true, Supera = supera, Dias = supera ? 66 : 50, Texto = supera ? "Supera en 6 días el máximo legal." : "Dentro del máximo legal." }
        };

        [TestMethod]
        public async Task FacturarLoServido_EnsayoVentanaYFactura_ConPlazoLegalFalseYRecarga()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            var peticiones = new List<FacturarLoServidoRequestDTO>();
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>._))
                .ReturnsLazily((FacturarLoServidoRequestDTO p) =>
                {
                    peticiones.Add(p);
                    return Task.FromResult(p.Ensayo ? Ensayo() : new FacturarLoServidoDTO { NumeroFactura = "NV26/10", EmpresaFactura = "1", Pedido = NUMERO });
                });
            A.CallTo(() => dialogos.ShowDialogAsync(FacturarLoServidoDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { FacturarLoServidoDialogViewModel.PARAMETRO_PLAZO_LEGAL_ACEPTADO, false } })));
            var vm = Vm(servicio, dialogos);
            vm.PermisoFacturarLoServido = true;

            await vm.FacturarLoServidoAsync();

            Assert.AreEqual(2, peticiones.Count);
            Assert.IsTrue(peticiones[0].Ensayo);
            Assert.IsNull(peticiones[0].PlazoLegalAceptado);
            Assert.IsFalse(peticiones[1].Ensayo);
            Assert.AreEqual(false, peticiones[1].PlazoLegalAceptado, "Sin superar los 60 días se manda False: un cambio desde el ensayo daría el 409");
            A.CallTo(() => servicio.cargarPedido("1", NUMERO)).MustHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(DetallePedidoViewModel.TITULO_FACTURAR_LO_SERVIDO, A<string>.That.Contains("NV26/10"))).MustHaveHappened();
            Assert.IsTrue(vm.FacturarLoServidoCommand.CanExecute(null), "Al terminar se puede volver a usar");
        }

        [TestMethod]
        public async Task FacturarLoServido_CancelaLaVentana_NoFactura()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>._)).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.Cancel)));
            var vm = Vm(servicio, dialogos);
            vm.PermisoFacturarLoServido = true;

            await vm.FacturarLoServidoAsync();

            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task FacturarLoServido_ElEnsayoFalla_SeEnsenaElTextoDeLaApiYNoSeAbreLaVentana()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>._)).ThrowsAsync(
                ErrorApiFacturacionException.Desde(HttpStatusCode.Forbidden, "\"No tiene permiso para facturar lo servido de un pedido sin completar: pídaselo a Facturación.\""));
            var vm = Vm(servicio, dialogos);
            vm.PermisoFacturarLoServido = true;

            await vm.FacturarLoServidoAsync();

            A.CallTo(() => dialogos.ShowError("No tiene permiso para facturar lo servido de un pedido sin completar: pídaselo a Facturación.")).MustHaveHappened();
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task FacturarLoServido_DobleClic_UnaSolaVez()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            var ensayo = new TaskCompletionSource<FacturarLoServidoDTO>();
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>._)).Returns(ensayo.Task);
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.Cancel)));
            var vm = Vm(servicio, dialogos);
            vm.PermisoFacturarLoServido = true;

            Task primera = vm.FacturarLoServidoAsync();
            Assert.IsFalse(vm.FacturarLoServidoCommand.CanExecute(null));
            await vm.FacturarLoServidoAsync();
            ensayo.SetResult(Ensayo());
            await primera;

            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task FacturarLoServido_409EntreElEnsayoYLaFactura_PreguntaYRepiteConTrue()
        {
            var servicio = A.Fake<IPedidoVentaService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>.That.Matches(p => p.Ensayo))).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>.That.Matches(p => !p.Ensayo && p.PlazoLegalAceptado == false))).ThrowsAsync(Error409());
            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>.That.Matches(p => !p.Ensayo && p.PlazoLegalAceptado == true)))
                .Returns(Task.FromResult(new FacturarLoServidoDTO { NumeroFactura = "NV26/11", EmpresaFactura = "1" }));
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK)));
            A.CallTo(() => dialogos.ShowConfirmationAnswer(DetallePedidoViewModel.TITULO_PLAZO_LEGAL, A<string>._, true)).Returns(true);
            var vm = Vm(servicio, dialogos);
            vm.PermisoFacturarLoServido = true;

            await vm.FacturarLoServidoAsync();

            A.CallTo(() => servicio.FacturarLoServido(A<FacturarLoServidoRequestDTO>.That.Matches(p => !p.Ensayo && p.PlazoLegalAceptado == true))).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification(DetallePedidoViewModel.TITULO_FACTURAR_LO_SERVIDO, A<string>.That.Contains("NV26/11"))).MustHaveHappened();
        }

        #endregion

        #region La ventana

        [TestMethod]
        public void Ventana_EnsenaLoQueEntraYLoQueSeQueda()
        {
            var vm = new FacturarLoServidoDialogViewModel();
            vm.Cargar(Ensayo());

            Assert.AreEqual(1, vm.AlbaranesQueEntran.Count);
            StringAssert.StartsWith(vm.AlbaranesQueEntran[0].Titulo, "Albarán 734471 del 25/11/2026: 121,00");
            StringAssert.StartsWith(vm.AlbaranesQueEntran[0].Lineas[0], "2 × 38093 Crema: 121,00");
            StringAssert.Contains(vm.TextoSeQueda, "«Al completar el pedido»");
            StringAssert.Contains(vm.TextoSeQueda, "1 línea");
            StringAssert.Contains(vm.TextoPago, "2/30");
            StringAssert.Contains(vm.TextoPago, "31/12/2026, 30/01/2027");
            Assert.IsFalse(vm.SuperaPlazoLegal);
            Assert.IsTrue(vm.FacturarCommand.CanExecute(null));
        }

        [TestMethod]
        public void Ventana_SuperaLos60Dias_FacturarSoloConLaCasilla_YDevuelveAceptado()
        {
            var vm = new FacturarLoServidoDialogViewModel();
            vm.Cargar(Ensayo(supera: true));
            ResultadoDialogo cerrado = null;
            vm.RequestClose += r => cerrado = r;

            Assert.IsTrue(vm.SuperaPlazoLegal);
            Assert.IsFalse(vm.FacturarCommand.CanExecute(null));
            vm.PlazoLegalAceptado = true;
            Assert.IsTrue(vm.FacturarCommand.CanExecute(null));
            vm.FacturarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, cerrado.Result);
            Assert.IsTrue(FacturarLoServidoDialogViewModel.LeerPlazoLegalAceptado(cerrado));
        }

        [TestMethod]
        public void Ventana_NoSePuede_ElMotivoYSinFacturar()
        {
            var vm = new FacturarLoServidoDialogViewModel();
            vm.Cargar(Ensayo(sePuede: false));

            Assert.IsTrue(vm.NoSePuedeFacturar);
            Assert.AreEqual("Lo servido se factura en el fin de mes.", vm.Motivo);
            Assert.IsFalse(vm.FacturarCommand.CanExecute(null));
        }

        #endregion
    }
}

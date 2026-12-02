using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests.Dialogs
{
    /// <summary>
    /// Circuito de devoluciones (NestoAPI, Carlos 02/12/26): «Abonar lo que ha vuelto»: la lectura (suma, tope, código desconocido),
    /// varias facturas, el ensayo antes de abonar de verdad y los códigos de error de la API.
    /// </summary>
    [TestClass]
    public class AbonarEnvioDevueltoDialogViewModelTests
    {
        private IServicioEnviosDevueltos _servicio;
        private IServicioDialogos _dialogos;
        private int _pitidos;
        private bool _puedeForzar;
        private ResultadoDialogo _cerrado;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IServicioEnviosDevueltos>();
            _dialogos = A.Fake<IServicioDialogos>();
            _pitidos = 0;
            _puedeForzar = false;
            _cerrado = null;
        }

        private static LineaFacturaAbonarEnvioModel Linea(int orden, string producto, decimal cantidad, decimal quedan, params string[] codigos)
            => new LineaFacturaAbonarEnvioModel
            {
                Pedido = 925137,
                NumeroOrden = orden,
                Producto = producto + "   ",
                Texto = "TEXTO " + producto,
                Cantidad = cantidad,
                QuedanPorAbonar = quedan,
                YaAbonada = cantidad - quedan,
                BaseImponible = cantidad * 10m,
                CodigosBarras = codigos.ToList()
            };

        private static LineasParaAbonarEnvioModel UnaFactura() => new LineasParaAbonarEnvioModel
        {
            Envio = 251300,
            Pedido = 925137,
            Cliente = "15191",
            Contacto = "0",
            Nombre = "PELUQUERÍA LA RUBIA",
            Decision = EnvioDevueltoModel.ABONAR,
            HaVuelto = true,
            Abonable = true,
            Facturas = new List<FacturaAbonarEnvioModel>
            {
                new FacturaAbonarEnvioModel
                {
                    Factura = "NV26/001  ", FechaFactura = new DateTime(2026, 12, 1),
                    Lineas = new List<LineaFacturaAbonarEnvioModel>
                    {
                        Linea(1, "17404", 2, 2, "8411111111111", "8422222222222"),
                        Linea(2, "20001", 1, 1, "8433333333333"),
                        Linea(3, "62400001", 1, 1) // portes: sin código
                    }
                }
            }
        };

        private async Task<AbonarEnvioDevueltoDialogViewModel> Abierto(LineasParaAbonarEnvioModel datos)
        {
            A.CallTo(() => _servicio.LeerLineasParaAbonar(251300)).Returns(Task.FromResult(datos));
            var vm = new AbonarEnvioDevueltoDialogViewModel(_servicio, _dialogos, () => _puedeForzar, () => _pitidos++);
            vm.RequestClose += r => _cerrado = r;
            vm.OnDialogOpened(new ParametrosDialogo { { AbonarEnvioDevueltoDialogViewModel.PARAMETRO_ENVIO, 251300 } });
            await vm.CargarAsync(); // la de OnDialogOpened ya ha terminado con el fake; así se espera seguro
            return vm;
        }

        private static void Leer(AbonarEnvioDevueltoDialogViewModel vm, string codigo)
        {
            vm.Lectura = codigo;
            vm.LeerCommand.Execute(null);
        }

        // ------------------------------------------------------------------ la lectura

        [TestMethod]
        public async Task Leer_UnCodigoDeLaLinea_SumaUnaYVaciaElCuadro()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());

            Leer(vm, " 8422222222222 ");

            Assert.AreEqual(1, vm.Lineas[0].Vuelve);
            Assert.AreEqual(string.Empty, vm.Lectura);
            Assert.IsFalse(vm.LecturaConError);
            StringAssert.Contains(vm.MensajeLectura, "1 de 2");
            Assert.AreEqual("1 unidad de 1 línea", vm.Contador);
            Assert.AreEqual(0, _pitidos);
        }

        [TestMethod]
        public async Task Leer_LaReferenciaTecleada_TambienSuma()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());

            Leer(vm, "20001");

            Assert.AreEqual(1, vm.Lineas[1].Vuelve);
        }

        [TestMethod]
        public async Task Leer_MasQueElTope_NoSumaAvisaEnRojoYPita()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8411111111111");
            Leer(vm, "8411111111111");

            Leer(vm, "8411111111111");

            Assert.AreEqual(2, vm.Lineas[0].Vuelve, "tope: lo que queda por abonar");
            Assert.IsTrue(vm.LecturaConError);
            StringAssert.Contains(vm.MensajeLectura, "ya ha leído las 2 unidades");
            Assert.AreEqual(1, _pitidos);
            Assert.AreEqual("2 unidades de 1 línea", vm.Contador);
        }

        [TestMethod]
        public async Task Leer_UnCodigoQueNoEsDelEnvio_AvisaEnRojoPitaYNoTocaNada()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());

            Leer(vm, "9999999999999");

            Assert.IsTrue(vm.LecturaConError);
            StringAssert.Contains(vm.MensajeLectura, "no es de ninguna línea de este envío");
            Assert.AreEqual(1, _pitidos);
            Assert.IsTrue(vm.Lineas.All(l => l.Vuelve == 0));
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Leer_TrasUnErrorUnaBuena_QuitaElRojo()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "nada");

            Leer(vm, "8433333333333");

            Assert.IsFalse(vm.LecturaConError);
        }

        [TestMethod]
        public async Task Leer_YaAbonadaEntera_DiceQueNoSePuedeMas()
        {
            LineasParaAbonarEnvioModel datos = UnaFactura();
            datos.Facturas[0].Lineas[1].QuedanPorAbonar = 0;
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(datos);

            Leer(vm, "8433333333333");

            Assert.IsTrue(vm.LecturaConError);
            StringAssert.Contains(vm.MensajeLectura, "ya está abonado entero");
            Assert.IsFalse(vm.Lineas[1].SePuedeAbonar);
        }

        [TestMethod]
        public async Task CantidadAMano_NoPasaDelTope()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());

            vm.Lineas[0].Vuelve = 7;

            Assert.AreEqual(2, vm.Lineas[0].Vuelve);
            Assert.AreEqual("2 unidades de 1 línea", vm.Contador);
        }

        [TestMethod]
        public async Task SinNadaLeido_NoSePuedeAbonar()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());

            Assert.IsFalse(vm.AbonarCommand.CanExecute(null));
            Leer(vm, "8433333333333");
            Assert.IsTrue(vm.AbonarCommand.CanExecute(null));
        }

        // ------------------------------------------------------------------ varias facturas

        private static LineasParaAbonarEnvioModel DosFacturas()
        {
            LineasParaAbonarEnvioModel datos = UnaFactura();
            datos.Facturas.Add(new FacturaAbonarEnvioModel
            {
                Factura = "NV26/002",
                FechaFactura = new DateTime(2026, 12, 2),
                Lineas = new List<LineaFacturaAbonarEnvioModel> { Linea(1, "17404", 3, 3, "8411111111111") }
            });
            // fin de mes: la factura 1 agrupa dos pedidos con el mismo Nº Orden
            LineaFacturaAbonarEnvioModel otroPedido = Linea(2, "30003", 1, 1, "8444444444444");
            otroPedido.Pedido = 925999;
            datos.Facturas[0].Lineas.Add(otroPedido);
            return datos;
        }

        [TestMethod]
        public async Task VariasFacturas_LasLineasLlevanSuFacturaYElMismoCodigoSigueEnLaSiguiente()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(DosFacturas());

            Assert.IsTrue(vm.HayVariasFacturas);
            Assert.AreEqual("Factura NV26/001 del 01/12/2026", vm.Lineas[0].TextoFactura, "la cabecera del grupo");
            Leer(vm, "8411111111111");
            Leer(vm, "8411111111111");
            Leer(vm, "8411111111111"); // la de la primera factura está al tope: sigue en la segunda

            Assert.AreEqual(2, vm.Lineas.First(l => l.Factura == "NV26/001" && l.Producto == "17404").Vuelve);
            Assert.AreEqual(1, vm.Lineas.First(l => l.Factura == "NV26/002").Vuelve);
            Assert.IsFalse(vm.LecturaConError);
        }

        [TestMethod]
        public async Task VariasFacturas_LaPeticionLlevaLaFacturaYElPedidoSoloSiElOrdenSeRepite()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(DosFacturas());
            Leer(vm, "8433333333333"); // NV26/001, orden 2, pedido 925137
            Leer(vm, "8444444444444"); // NV26/001, orden 2, pedido 925999
            vm.Lineas.First(l => l.Factura == "NV26/002").Vuelve = 1;
            vm.Lineas.First(l => l.Factura == "NV26/002").NoVendible = true;

            AbonarEnvioPeticion peticion = ReglasAbonoEscaneando.Construir(vm.Lineas, true, "  caja rota ", false);

            Assert.AreEqual(3, peticion.Lineas.Count);
            Assert.IsTrue(peticion.Ensayo);
            Assert.AreEqual("caja rota", peticion.Motivo);
            LineaAbonarEnvioPeticion repetida = peticion.Lineas.First(l => l.Factura == "NV26/001" && l.Pedido == 925999);
            Assert.AreEqual(2, repetida.NumeroOrden);
            Assert.IsTrue(peticion.Lineas.Any(l => l.Factura == "NV26/001" && l.Pedido == 925137));
            LineaAbonarEnvioPeticion segunda = peticion.Lineas.Single(l => l.Factura == "NV26/002");
            Assert.IsNull(segunda.Pedido, "en la segunda factura el orden 1 no se repite");
            Assert.IsTrue(segunda.NoVendible);
            Assert.AreEqual((short)1, segunda.Cantidad);
        }

        // ------------------------------------------------------------------ ensayo → confirmar → de verdad

        private static AbonoEnvioResultadoModel Ensayo() => new AbonoEnvioResultadoModel
        {
            Envio = 251300,
            Ensayo = true,
            Lineas = new List<LineaAbonoEnvioModel> { new LineaAbonoEnvioModel { Producto = "17404", Texto = "CHAMPÚ", Cantidad = 1, Total = 12.10m } },
            BaseImponible = 10m,
            ImporteIVA = 2.10m,
            Total = 12.10m,
            Parcial = true,
            Avisos = new List<string> { "El pedido tiene otro envío." }
        };

        private static AbonoEnvioResultadoModel Hecho() => new AbonoEnvioResultadoModel
        {
            Envio = 251300,
            Total = 12.10m,
            Abonos = new List<AbonoFacturaEnvioModel>
            {
                new AbonoFacturaEnvioModel { FacturaOriginal = "NV26/001", Exitoso = true, FacturaAbono = "RC26/0099", PedidoAbono = 930001, Unidades = 1, BaseImponible = 10m }
            },
            Avisos = new List<string> { "Regularice el stock de lo no vendible." }
        };

        [TestMethod]
        public async Task Abonar_PrimeroElEnsayo_ConfirmaYLuegoDeVerdad()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(251300, A<AbonarEnvioPeticion>.That.Matches(p => p.Ensayo))).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(251300, A<AbonarEnvioPeticion>.That.Matches(p => !p.Ensayo))).Returns(Task.FromResult(Hecho()));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(AbonarEnvioDevueltoDialogViewModel.TITULO, A<string>._)).Returns(true);

            await vm.AbonarAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(AbonarEnvioDevueltoDialogViewModel.TITULO, A<string>.That.Matches(t =>
                t.Contains("Base imponible: 10,00 €") && t.Contains("IVA: 2,10 €") && t.Contains("TOTAL A ABONAR: 12,10 €")
                && t.Contains("PARCIAL") && t.Contains("El pedido tiene otro envío.")))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(251300, A<AbonarEnvioPeticion>.That.Matches(p => p.Ensayo && !p.Forzar
                && p.Lineas.Count == 1 && p.Lineas[0].NumeroOrden == 2 && p.Lineas[0].Cantidad == 1 && p.Lineas[0].Factura == "NV26/001")))
                .MustHaveHappenedOnceExactly()
                .Then(A.CallTo(() => _servicio.AbonarLoQueHaVuelto(251300, A<AbonarEnvioPeticion>.That.Matches(p => !p.Ensayo))).MustHaveHappenedOnceExactly());
            A.CallTo(() => _dialogos.ShowNotification(AbonarEnvioDevueltoDialogViewModel.TITULO, A<string>.That.Matches(t =>
                t.Contains("rectificativa RC26/0099") && t.Contains("Regularice el stock")))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(ResultadoBoton.OK, _cerrado?.Result, "cerrada con OK: quien la abrió refresca Devueltos");
        }

        [TestMethod]
        public async Task Abonar_NoConfirmaElEnsayo_NoAbonaNiCierra()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>._)).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            await vm.AbonarAsync();

            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => !p.Ensayo))).MustNotHaveHappened();
            Assert.IsNull(_cerrado);
        }

        // ------------------------------------------------------------------ los códigos de error

        private static ApiRepartoException Error(int http, string codigo, string mensaje) => new ApiRepartoException(mensaje, http, codigo, http == 503);

        [TestMethod]
        public async Task CajaNoHaVuelto_AlmacenOptaPorForzar_RepiteForzandoEnElEnsayoYDeVerdad()
        {
            _puedeForzar = true;
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => !p.Forzar)))
                .Throws(Error(409, CodigosCircuitoDevoluciones.CAJA_NO_HA_VUELTO, "No consta que la caja del envío 251300 haya vuelto."));
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => p.Forzar && p.Ensayo))).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => p.Forzar && !p.Ensayo))).Returns(Task.FromResult(Hecho()));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(AbonarEnvioDevueltoDialogViewModel.TITULO_FORZAR, A<string>._, true)).Returns(true);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(AbonarEnvioDevueltoDialogViewModel.TITULO, A<string>._)).Returns(true);

            await vm.AbonarAsync();

            A.CallTo(() => _dialogos.ShowConfirmationAnswer(AbonarEnvioDevueltoDialogViewModel.TITULO_FORZAR,
                A<string>.That.Contains("No consta que la caja del envío 251300 haya vuelto."), true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => p.Forzar && !p.Ensayo))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(ResultadoBoton.OK, _cerrado?.Result);
        }

        [TestMethod]
        public async Task CajaNoHaVuelto_SinSerDeAlmacen_SoloLoExplica()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>._))
                .Throws(Error(409, CodigosCircuitoDevoluciones.CAJA_NO_HA_VUELTO, "No consta que la caja haya vuelto."));

            await vm.AbonarAsync();

            StringAssert.StartsWith(vm.MensajeError, "No consta que la caja haya vuelto.");
            StringAssert.Contains(vm.MensajeError, "Solo Almacén o Dirección");
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(_cerrado);
        }

        [DataTestMethod]
        [DataRow(409, CodigosCircuitoDevoluciones.DECISION_REENVIAR, "El envío 251300 está para volver a enviar: no se abona.")]
        [DataRow(409, CodigosCircuitoDevoluciones.ABONO_HECHO, "Ya consta que no procede abonar el envío 251300.")]
        [DataRow(409, CodigosCircuitoDevoluciones.SIN_FACTURA, "Lo que salió en el envío 251300 no está facturado.")]
        [DataRow(400, CodigosCircuitoDevoluciones.LINEAS_INVALIDAS, "La línea 2 de NV26/001 solo admite 0 unidades.")]
        [DataRow(503, CodigosCircuitoDevoluciones.SIN_SCRIPT, "Falta lanzar el script Scripts/Issue1552b_CircuitoDevoluciones.sql")]
        public async Task ErroresDeLaApi_SuMensajeTalCualEnLaVentana(int http, string codigo, string mensaje)
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>._)).Throws(Error(http, codigo, mensaje));

            await vm.AbonarAsync();

            Assert.AreEqual(mensaje, vm.MensajeError);
            Assert.IsTrue(vm.HayError);
            Assert.IsFalse(vm.EstaProcesando);
            Assert.IsNull(_cerrado);
        }

        [TestMethod]
        public async Task SinScriptAlAbonarDeVerdad_TrasElEnsayo_SuMensajeYSinCerrar()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(UnaFactura());
            Leer(vm, "8433333333333");
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => p.Ensayo))).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => _servicio.AbonarLoQueHaVuelto(A<int>._, A<AbonarEnvioPeticion>.That.Matches(p => !p.Ensayo)))
                .Throws(Error(503, CodigosCircuitoDevoluciones.SIN_SCRIPT, "Falta lanzar el script."));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);

            await vm.AbonarAsync();

            Assert.AreEqual("Falta lanzar el script.", vm.MensajeError);
            Assert.IsNull(_cerrado);
        }

        [TestMethod]
        public async Task Cargar_SinFacturas_EnsenaElMensajeDeLaApi()
        {
            AbonarEnvioDevueltoDialogViewModel vm = await Abierto(new LineasParaAbonarEnvioModel
            {
                Envio = 251300,
                Mensaje = "Lo que salió en el envío 251300 aún no está facturado: no hay nada que abonar.",
                Avisos = new List<string> { "Albaranes sin facturar: 700001." }
            });

            Assert.AreEqual(0, vm.Lineas.Count);
            CollectionAssert.AreEqual(new[] { "Albaranes sin facturar: 700001.", "Lo que salió en el envío 251300 aún no está facturado: no hay nada que abonar." }, vm.Avisos);
            Assert.IsFalse(vm.AbonarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Cargar_FallaLaApi_LoDiceEnLaVentana()
        {
            A.CallTo(() => _servicio.LeerLineasParaAbonar(A<int>._)).Throws(Error(404, null, "No existe el envío 251300."));
            var vm = new AbonarEnvioDevueltoDialogViewModel(_servicio, _dialogos, () => false, () => { });
            vm.OnDialogOpened(new ParametrosDialogo { { AbonarEnvioDevueltoDialogViewModel.PARAMETRO_ENVIO, 251300 } });

            await vm.CargarAsync();

            StringAssert.Contains(vm.MensajeError, "No existe el envío 251300.");
        }

        // ------------------------------------------------------------------ el servicio (rutas y cuerpos como la API)

        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<string> Urls = new List<string>();
            public readonly List<string> Cuerpos = new List<string>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public string Respuesta = "{}";

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.Method + " " + request.RequestUri.PathAndQuery);
                Cuerpos.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                return new HttpResponseMessage(Codigo) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") };
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        [TestMethod]
        public async Task Servicio_LineasParaAbonar_LeeLasFacturasConSusCodigos()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "{\"Envio\":251300,\"Facturas\":[{\"Factura\":\"NV26/001\",\"Lineas\":[{\"NumeroOrden\":2,\"QuedanPorAbonar\":1,\"CodigosBarras\":[\"8433333333333\"]}]}]}"
            };

            LineasParaAbonarEnvioModel datos = await new ServicioEnviosDevueltos(new FactoriaFalsa(handler)).LeerLineasParaAbonar(251300);

            Assert.AreEqual("GET /api/EnviosAgencias/251300/LineasParaAbonar", handler.Urls[0]);
            Assert.AreEqual("8433333333333", datos.Facturas[0].Lineas[0].CodigosBarras[0]);
        }

        [TestMethod]
        public async Task Servicio_Abono_MandaLasLineasYElEnsayoComoLaApi()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Envio\":251300,\"Ensayo\":true,\"Total\":12.1}" };

            AbonoEnvioResultadoModel resultado = await new ServicioEnviosDevueltos(new FactoriaFalsa(handler)).AbonarLoQueHaVuelto(251300, new AbonarEnvioPeticion
            {
                Ensayo = true,
                Lineas = new List<LineaAbonarEnvioPeticion> { new LineaAbonarEnvioPeticion { Factura = "NV26/001", NumeroOrden = 2, Cantidad = 1, NoVendible = true } }
            });

            Assert.AreEqual("POST /api/EnviosAgencias/251300/Abono", handler.Urls[0]);
            JObject cuerpo = JObject.Parse(handler.Cuerpos[0]);
            Assert.IsTrue((bool)cuerpo["Ensayo"]);
            Assert.IsFalse((bool)cuerpo["Forzar"]);
            Assert.AreEqual("NV26/001", (string)cuerpo["Lineas"][0]["Factura"]);
            Assert.AreEqual(2, (int)cuerpo["Lineas"][0]["NumeroOrden"]);
            Assert.IsTrue((bool)cuerpo["Lineas"][0]["NoVendible"]);
            Assert.AreEqual(12.1m, resultado.Total);
        }

        [TestMethod]
        public async Task Servicio_409_LanzaConElMensajeYElCodigoDeLaApi()
        {
            var handler = new HandlerFalso
            {
                Codigo = HttpStatusCode.Conflict,
                Respuesta = "{\"Message\":\"No consta que la caja haya vuelto.\",\"Codigo\":\"CAJA_NO_HA_VUELTO\"}"
            };

            ApiRepartoException ex = await Assert.ThrowsExceptionAsync<ApiRepartoException>(
                () => new ServicioEnviosDevueltos(new FactoriaFalsa(handler)).AbonarLoQueHaVuelto(251300, new AbonarEnvioPeticion()));

            Assert.AreEqual("No consta que la caja haya vuelto.", ex.Message);
            Assert.AreEqual(CodigosCircuitoDevoluciones.CAJA_NO_HA_VUELTO, ex.CodigoApi);
        }

        [TestMethod]
        public async Task Servicio_AbonoHechoYNoProcede_RutasYCuerpos()
        {
            var handler = new HandlerFalso { Respuesta = "{\"Envio\":251300,\"AbonoHecho\":true}" };
            var servicio = new ServicioEnviosDevueltos(new FactoriaFalsa(handler));

            await servicio.ApuntarAbonoHecho(251300, new AbonoHechoEnvioPeticion { Factura = "RC26/0099", Parcial = true });
            await servicio.NoProcedeAbonar(251300, "  El cliente se lo queda  ");

            Assert.AreEqual("POST /api/EnviosAgencias/251300/AbonoHecho", handler.Urls[0]);
            Assert.AreEqual("RC26/0099", (string)JObject.Parse(handler.Cuerpos[0])["Factura"]);
            Assert.IsTrue((bool)JObject.Parse(handler.Cuerpos[0])["Parcial"]);
            Assert.AreEqual("POST /api/EnviosAgencias/251300/NoProcedeAbonar", handler.Urls[1]);
            Assert.AreEqual("El cliente se lo queda", (string)JObject.Parse(handler.Cuerpos[1])["Motivo"]);
        }

        // ------------------------------------------------------------------ lo que se puede hacer con una fila de Devueltos

        [TestMethod]
        public void Fila_SePuedeAbonar_ConAbonarOSinDecidirYSinAbonoResuelto()
        {
            Assert.IsTrue(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR }.SePuedeAbonar);
            Assert.IsTrue(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.SIN_DECIDIR }.SePuedeAbonar);
            Assert.IsFalse(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.REENVIAR }.SePuedeAbonar);
            Assert.IsFalse(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, AbonoHecho = true }.SePuedeAbonar);
            Assert.IsFalse(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, AbonoNoProcede = true }.SePuedeAbonar);
            Assert.IsTrue(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR }.SePuedeDecirQueNoProcede);
            Assert.IsFalse(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.SIN_DECIDIR }.SePuedeDecirQueNoProcede, "«no procede» solo con Abonar (409 NO_ES_ABONAR)");
        }
    }
}

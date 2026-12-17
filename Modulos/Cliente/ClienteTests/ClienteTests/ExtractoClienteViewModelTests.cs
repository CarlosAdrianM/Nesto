using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Cliente.Models;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// Nesto#419 v1: ventana de Extracto de Cliente — consultar pendientes y liquidar dos
    /// movimientos (NestoAPI#333). La lógica de negocio vive en la API; el VM pinta y pide.
    /// </summary>
    [TestClass]
    public class ExtractoClienteViewModelTests
    {
        private readonly IExtractoClienteService servicio;
        private readonly IServicioDialogos dialogService;
        // Messenger REAL (no fake), nuevo en cada test (Nesto#490 4C.1): los tests se registran
        // y capturan el mensaje enviado.
        private readonly IMessenger messenger = new WeakReferenceMessenger();
        private bool respuestaConfirmacion = true;
        private readonly List<string> mensajesDialogo = new List<string>();

        public ExtractoClienteViewModelTests()
        {
            servicio = A.Fake<IExtractoClienteService>();
            dialogService = A.Fake<IServicioDialogos>();
            // Se guarda el mensaje de todo lo que se enseña al usuario (errores, avisos y
            // confirmaciones); la confirmación contesta lo que diga respuestaConfirmacion.
            A.CallTo(() => dialogService.ShowError(A<string>.Ignored))
                .Invokes((string mensaje) => mensajesDialogo.Add(mensaje));
            A.CallTo(() => dialogService.ShowNotification(A<string>.Ignored))
                .Invokes((string mensaje) => mensajesDialogo.Add(mensaje));
            A.CallTo(() => dialogService.ShowNotification(A<string>.Ignored, A<string>.Ignored))
                .Invokes((string titulo, string mensaje) => mensajesDialogo.Add(mensaje));
            A.CallTo(() => dialogService.ShowConfirmationAnswer(A<string>.Ignored, A<string>.Ignored))
                .ReturnsLazily((string titulo, string mensaje) =>
                {
                    mensajesDialogo.Add(mensaje);
                    return respuestaConfirmacion;
                });
        }

        private ExtractoClienteViewModel CrearViewModel() => new ExtractoClienteViewModel(servicio, dialogService, messenger);

        private static ExtractoClienteModel Movimiento(int id, decimal pendiente, string empresa = "1",
            bool seleccionado = false)
        {
            return new ExtractoClienteModel
            {
                Id = id,
                Empresa = empresa,
                Cliente = "15191",
                ImportePendiente = pendiente,
                Seleccionado = seleccionado
            };
        }

        // Nesto#478 (NestoAPI#492): abrir la factura desde el movimiento.

        [TestMethod]
        public void AbrirFactura_SoloSePuedeSiElDocumentoEsUnaFactura()
        {
            var vm = CrearViewModel();
            var factura = Movimiento(1, 100m);
            factura.Documento = "NV26/001234";
            factura.TieneFactura = true;
            var recibo = Movimiento(2, 50m);
            recibo.Documento = "REMESA 17";

            Assert.IsTrue(vm.AbrirFacturaCommand.CanExecute(factura));
            Assert.IsFalse(vm.AbrirFacturaCommand.CanExecute(recibo), "Un recibo no tiene factura que abrir");
            Assert.IsFalse(vm.AbrirFacturaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task AbrirFactura_DescargaElPdfYLoAbre()
        {
            string abierto = null;
            A.CallTo(() => servicio.DescargarFacturaPdf("1", "NV26/001234")).Returns(new byte[] { 0x25, 0x50, 0x44, 0x46 });
            var vm = new ExtractoClienteViewModel(servicio, dialogService, messenger, ruta => abierto = ruta);
            var factura = Movimiento(1, 100m);
            factura.Documento = "NV26/001234";
            factura.TieneFactura = true;

            await vm.AbrirFacturaAsync(factura);

            Assert.IsNotNull(abierto, "Se abre el PDF descargado");
            StringAssert.EndsWith(abierto, "Factura_NV26_001234.pdf");
            Assert.IsTrue(System.IO.File.Exists(abierto));
            CollectionAssert.AreEqual(new byte[] { 0x25, 0x50, 0x44, 0x46 }, System.IO.File.ReadAllBytes(abierto));
            Assert.AreEqual(0, mensajesDialogo.Count);
            System.IO.File.Delete(abierto);
        }

        [TestMethod]
        public async Task AbrirFactura_SiLaApiNoLaSirve_AvisaYNoAbreNada()
        {
            string abierto = null;
            A.CallTo(() => servicio.DescargarFacturaPdf(A<string>.Ignored, A<string>.Ignored))
                .Throws(new Exception("No se pudo obtener la factura NV26/001234: serie sin descarga permitida"));
            var vm = new ExtractoClienteViewModel(servicio, dialogService, messenger, ruta => abierto = ruta);
            var factura = Movimiento(1, 100m);
            factura.Documento = "NV26/001234";
            factura.TieneFactura = true;

            await vm.AbrirFacturaAsync(factura);

            Assert.IsNull(abierto);
            Assert.IsTrue(mensajesDialogo.Any(m => m.Contains("serie sin descarga permitida")));
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public void NombreFicheroFactura_SustituyeLosCaracteresNoValidos()
        {
            Assert.AreEqual("Factura_NV26_001234.pdf", ExtractoClienteViewModel.NombreFicheroFactura(" NV26/001234 "));
        }

        [TestMethod]
        public async Task Cargar_PoblaLosMovimientosPendientesDelCliente()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(1, 500m),
                Movimiento(2, -200m)
            });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";

            await vm.CargarAsync();

            Assert.AreEqual(2, vm.Movimientos.Count);
            Assert.AreEqual(300m, vm.TotalPendiente);
        }

        [TestMethod]
        public async Task Cargar_SiElServicioFalla_GridVacioYAviso()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente(A<string>.Ignored)).Throws(new Exception("API caída"));
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";

            await vm.CargarAsync();

            Assert.AreEqual(0, vm.Movimientos.Count);
            Assert.IsTrue(mensajesDialogo.Any(m => m.Contains("API caída")));
        }

        [TestMethod]
        public async Task Liquidar_SoloSePuedeConExactamenteDosSeleccionados()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(1, 500m),
                Movimiento(2, -200m),
                Movimiento(3, 100m)
            });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            Assert.IsFalse(vm.LiquidarCommand.CanExecute(null));

            vm.Movimientos[0].Seleccionado = true;
            Assert.IsFalse(vm.LiquidarCommand.CanExecute(null), "Con uno solo no se puede liquidar");

            vm.Movimientos[1].Seleccionado = true;
            Assert.IsTrue(vm.LiquidarCommand.CanExecute(null), "Con dos sí (el CanExecute se refresca al marcar)");

            vm.Movimientos[2].Seleccionado = true;
            Assert.IsFalse(vm.LiquidarCommand.CanExecute(null), "Con tres no");
        }

        [TestMethod]
        public async Task Liquidar_ConfirmadoPorElUsuario_LlamaAlServicioYRecarga()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(111, 500m, seleccionado: true),
                Movimiento(222, -200m, seleccionado: true)
            });
            _ = A.CallTo(() => servicio.LiquidarEfectos("1", 111, 222))
                .Returns(new ResultadoLiquidacionModel { Exito = true, ImportePdteOrigen = 300m, ImportePdteDestino = 0m });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            await vm.LiquidarAsync();

            A.CallTo(() => servicio.LiquidarEfectos("1", 111, 222)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).MustHaveHappenedTwiceExactly(); // carga + recarga
        }

        [TestMethod]
        public async Task OnNavegar_ConParametroCliente_CargaEseClienteAutomaticamente()
        {
            // Nesto#419: al llegar desde el doble clic de Remesas, el cliente viene como parámetro
            // de navegación y se cargan sus movimientos sin que el usuario teclee nada.
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(1, 500m),
                Movimiento(2, -200m)
            });
            var vm = CrearViewModel();
            // Nesto#490 (4C.4): la navegación llega por IReceptorNavegacion, sin tipos de Prism
            IReceptorNavegacion receptor = vm;

            receptor.AlLlegar(new ParametrosNavegacion { { "cliente", "15191" } });
            await Task.Yield(); // dejar terminar el CargarAsync disparado por la navegación

            Assert.AreEqual("15191", vm.ClienteSeleccionado);
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Navegacion_SeRecibeSinPrism_YEl347Tambien()
        {
            // Nesto#490 (4C.4): sin INavigationAware, Prism reutiliza la pestaña abierta (lo que hacía IsNavigationTarget = true)
            Assert.IsFalse(System.Linq.Enumerable.Any(typeof(ExtractoClienteViewModel).GetInterfaces(), i => i.FullName == "Prism.Regions.INavigationAware"));
            Assert.IsTrue(typeof(IReceptorNavegacion).IsAssignableFrom(typeof(Modelo347ViewModel)));
            Assert.IsFalse(System.Linq.Enumerable.Any(typeof(Modelo347ViewModel).GetInterfaces(), i => i.FullName == "Prism.Regions.INavigationAware"));
        }

        [TestMethod]
        public async Task Liquidar_PublicaEfectosLiquidadosParaQueRemesasActualiceEnSitio()
        {
            // Nesto#419: al liquidar, se avisa a Remesas (pub/sub) con los nuevos importes
            // pendientes y si el cliente sigue con negativos, para que actualice en sitio SIN
            // recargar (y no perder las marcas del usuario).
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).ReturnsNextFromSequence(
                new List<ExtractoClienteModel>
                {
                    Movimiento(111, 500m, seleccionado: true),
                    Movimiento(222, -200m, seleccionado: true)
                },
                new List<ExtractoClienteModel> { Movimiento(111, 300m) }); // tras liquidar, sin negativos
            _ = A.CallTo(() => servicio.LiquidarEfectos("1", 111, 222))
                .Returns(new ResultadoLiquidacionModel { Exito = true, ImportePdteOrigen = 300m, ImportePdteDestino = 0m });
            EfectosLiquidadosPayload capturado = null;
            messenger.Register<EfectosLiquidadosMensaje>(this, (r, m) => capturado = m.Value);
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            await vm.LiquidarAsync();

            Assert.IsNotNull(capturado, "Debe enviarse EfectosLiquidadosMensaje");
            Assert.AreEqual("1", capturado.Empresa);
            Assert.AreEqual("15191", capturado.Cliente);
            Assert.AreEqual(300m, capturado.NuevosImportesPendientes[111]);
            Assert.AreEqual(0m, capturado.NuevosImportesPendientes[222]);
            Assert.IsFalse(capturado.ClienteSigueConNegativos, "Ya no quedan negativos tras liquidar");
        }

        [TestMethod]
        public async Task Liquidar_SiElUsuarioCancela_NoLlamaAlServicio()
        {
            respuestaConfirmacion = false;
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(111, 500m, seleccionado: true),
                Movimiento(222, -200m, seleccionado: true)
            });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            await vm.LiquidarAsync();

            A.CallTo(() => servicio.LiquidarEfectos(A<string>.Ignored, A<int>.Ignored, A<int>.Ignored))
                .MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Liquidar_MovimientosDeDistintaEmpresa_AvisaYNoLlama()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(111, 500m, empresa: "1", seleccionado: true),
                Movimiento(222, -200m, empresa: "3", seleccionado: true)
            });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            await vm.LiquidarAsync();

            Assert.IsTrue(mensajesDialogo.Any(m => m.Contains("misma empresa")));
            A.CallTo(() => servicio.LiquidarEfectos(A<string>.Ignored, A<int>.Ignored, A<int>.Ignored))
                .MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Liquidar_SiLaApiRechaza_MuestraElMotivoYNoRevienta()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(111, 500m, seleccionado: true),
                Movimiento(222, -200m, seleccionado: true)
            });
            A.CallTo(() => servicio.LiquidarEfectos(A<string>.Ignored, A<int>.Ignored, A<int>.Ignored))
                .Throws(new Exception("Ambos movimientos están ya remesados"));
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            await vm.LiquidarAsync();

            Assert.IsTrue(mensajesDialogo.Any(m => m.Contains("remesados")));
        }

        // ---------------- Sugerencia 1714: Desliquidar ----------------

        private static LiquidacionDeshacerModel Liq(int con, bool sePuede = true, string motivo = null) => new LiquidacionDeshacerModel
        {
            Movimiento = 111,
            Con = con,
            DocumentoCon = "NV" + con,
            Fecha = new DateTime(2026, 12, 14),
            Importe = 100m,
            PendienteMovimientoAntes = 0m,
            PendienteMovimientoDespues = 100m,
            PendienteConAntes = 0m,
            PendienteConDespues = -100m,
            SePuede = sePuede,
            Motivo = motivo,
            Resumen = "Se deshará la liquidación…"
        };

        private async Task<ExtractoClienteViewModel> VmConUnoMarcado(params ExtractoClienteModel[] movimientos)
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(movimientos.ToList());
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();
            return vm;
        }

        private void ElDialogoElige(int? con)
        {
            A.CallTo(() => dialogService.ShowDialogAsync(DesliquidarDialogViewModel.NOMBRE, A<ParametrosDialogo>.Ignored))
                .Returns(con.HasValue
                    ? new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { "con", con.Value } })
                    : new ResultadoDialogo(ResultadoBoton.Cancel));
        }

        [TestMethod]
        public async Task Desliquidar_SoloConUnMovimientoMarcadoOLaFilaSeleccionada_YNuncaDeOtraFicha()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m), Movimiento(222, -20m));
            Assert.IsFalse(vm.DesliquidarCommand.CanExecute(null), "Sin nada marcado ni seleccionado");

            vm.MovimientoSeleccionado = vm.Movimientos[1];
            Assert.AreEqual(222, vm.MovimientoParaDesliquidar.Id, "Sin marcas, la fila seleccionada");

            vm.Movimientos[0].Seleccionado = true;
            Assert.AreEqual(111, vm.MovimientoParaDesliquidar.Id, "Con uno marcado, el marcado");
            vm.Movimientos[1].Seleccionado = true;
            Assert.IsNull(vm.MovimientoParaDesliquidar, "Con dos marcados no se sabe cuál");
            Assert.IsFalse(vm.DesliquidarCommand.CanExecute(null));

            vm.Movimientos[0].Seleccionado = false;
            vm.Movimientos[1].Seleccionado = false;
            vm.Movimientos[1].EsDeOtraFicha = true;
            Assert.IsNull(vm.MovimientoParaDesliquidar, "Una fila de otra ficha no se toca");
        }

        [TestMethod]
        public async Task Desliquidar_SinLiquidaciones_LoDiceYNoAbreNada()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m, seleccionado: true));
            A.CallTo(() => servicio.Desliquidar("1", 111, null, true)).Returns(new ResultadoDesliquidarModel
            {
                Movimiento = 111,
                Mensaje = "El movimiento 111 no está liquidado con ningún otro: no hay nada que deshacer."
            });

            await vm.DesliquidarAsync();

            Assert.IsTrue(mensajesDialogo.Contains("El movimiento 111 no está liquidado con ningún otro: no hay nada que deshacer."));
            A.CallTo(() => dialogService.ShowDialogAsync(A<string>.Ignored, A<ParametrosDialogo>.Ignored)).MustNotHaveHappened();
            A.CallTo(() => servicio.Desliquidar(A<string>.Ignored, A<int>.Ignored, A<int?>.Ignored, false)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Desliquidar_NingunaSePuede_EnsenaLosMotivosYNoAbreNada()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m, seleccionado: true));
            A.CallTo(() => servicio.Desliquidar("1", 111, null, true)).Returns(new ResultadoDesliquidarModel
            {
                Movimiento = 111,
                Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222, false, "El movimiento 222 está en la remesa 4567: no se puede desliquidar un efecto remesado.") }
            });

            await vm.DesliquidarAsync();

            Assert.IsTrue(mensajesDialogo.Any(m => m.StartsWith("No se puede desliquidar el movimiento 111:") && m.Contains("· Con el 222: El movimiento 222 está en la remesa 4567")));
            A.CallTo(() => dialogService.ShowDialogAsync(A<string>.Ignored, A<ParametrosDialogo>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Desliquidar_EligeEnElDialogo_LoHaceConEsaYRecargaYAvisaARemesas()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m, seleccionado: true));
            var ensayo = new ResultadoDesliquidarModel { Movimiento = 111, HayQueElegir = true, Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222), Liq(333) } };
            A.CallTo(() => servicio.Desliquidar("1", 111, null, true)).Returns(ensayo);
            ElDialogoElige(333);
            A.CallTo(() => servicio.Desliquidar("1", 111, 333, false)).Returns(new ResultadoDesliquidarModel
            {
                Hecho = true,
                Mensaje = "Liquidación deshecha: el movimiento 111 queda con 150,00 € pendientes y el 333 con -100,00 €.",
                Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(333) }
            });
            EfectosLiquidadosPayload capturado = null;
            messenger.Register<EfectosLiquidadosMensaje>(this, (r, m) => capturado = m.Value);

            await vm.DesliquidarAsync();

            A.CallTo(() => dialogService.ShowDialogAsync(DesliquidarDialogViewModel.NOMBRE,
                A<ParametrosDialogo>.That.Matches(p => p.GetValue<ResultadoDesliquidarModel>("resultado") == ensayo))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Desliquidar("1", 111, 333, false)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(mensajesDialogo.Any(m => m.StartsWith("Liquidación deshecha")));
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).MustHaveHappenedTwiceExactly(); // carga + recarga
            Assert.IsNotNull(capturado);
            Assert.AreEqual(100m, capturado.NuevosImportesPendientes[111]);
            Assert.AreEqual(-100m, capturado.NuevosImportesPendientes[333]);
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Desliquidar_CancelaElDialogo_NoHaceNada()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m, seleccionado: true));
            A.CallTo(() => servicio.Desliquidar("1", 111, null, true)).Returns(new ResultadoDesliquidarModel
            {
                Movimiento = 111,
                Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222) }
            });
            ElDialogoElige(null);

            await vm.DesliquidarAsync();

            A.CallTo(() => servicio.Desliquidar(A<string>.Ignored, A<int>.Ignored, A<int?>.Ignored, false)).MustNotHaveHappened();
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Desliquidar_LaApiRechaza_MuestraElMotivoYNoRevienta()
        {
            var vm = await VmConUnoMarcado(Movimiento(111, 50m, seleccionado: true));
            A.CallTo(() => servicio.Desliquidar("1", 111, null, true)).Returns(new ResultadoDesliquidarModel
            {
                Movimiento = 111,
                Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222) }
            });
            ElDialogoElige(222);
            A.CallTo(() => servicio.Desliquidar("1", 111, 222, false))
                .Throws(new Exception("La liquidación del movimiento 111 con el 222 ha cambiado mientras tanto. Recargue el extracto y vuelva a intentarlo."));

            await vm.DesliquidarAsync();

            Assert.IsTrue(mensajesDialogo.Any(m => m.Contains("ha cambiado mientras tanto")));
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public void DialogoDesliquidar_ProponeLaUnicaQueSePuede_YSoloDevuelveUnaQueSePuede()
        {
            var dialogo = new DesliquidarDialogViewModel();
            dialogo.OnDialogOpened(new ParametrosDialogo
            {
                { "resultado", new ResultadoDesliquidarModel { Movimiento = 111, Documento = "NV2620046", ImportePendiente = 0m,
                    Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222, false, "No."), Liq(333) } } }
            });

            Assert.AreEqual(2, dialogo.Liquidaciones.Count);
            Assert.AreEqual(333, dialogo.Seleccionada.Con);
            Assert.AreEqual("Se deshará la liquidación…", dialogo.Detalle);
            StringAssert.StartsWith(dialogo.Cabecera, "El movimiento 111 (NV2620046), con ");
            Assert.IsTrue(dialogo.AceptarCommand.CanExecute(null));

            dialogo.Seleccionada = dialogo.Liquidaciones[0];
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null), "La que no se puede no se acepta");
            Assert.AreEqual("No se puede deshacer: No.", dialogo.Detalle);
        }

        [TestMethod]
        public void DialogoDesliquidar_ConVariasQueSePueden_NoProponeNingunaSalvoLaElegida()
        {
            var dialogo = new DesliquidarDialogViewModel();
            dialogo.OnDialogOpened(new ParametrosDialogo
            {
                { "resultado", new ResultadoDesliquidarModel { Movimiento = 111, Liquidaciones = new List<LiquidacionDeshacerModel> { Liq(222), Liq(333) } } }
            });
            Assert.IsNull(dialogo.Seleccionada);
            Assert.AreEqual("Elija la liquidación que quiere deshacer.", dialogo.Detalle);
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null));
        }

        [TestMethod]
        public void LiquidacionDeshacer_Texto()
        {
            StringAssert.StartsWith(Liq(222).Texto, "Con el 222 (NV222) del 14/12/2026: ");
        }

        // ---------------- Sugerencia 1714 (17/12/26): «Ver también los liquidados» ----------------

        [TestMethod]
        public async Task VerLiquidados_DesmarcadaPorDefecto_ComoSiempreYTresMeses()
        {
            A.CallTo(() => servicio.LeerExtractoPendiente("15191")).Returns(new List<ExtractoClienteModel> { Movimiento(1, 500m) });
            var vm = CrearViewModel();
            vm.ClienteSeleccionado = "15191";

            await vm.CargarAsync();

            Assert.IsFalse(vm.VerLiquidados);
            Assert.AreEqual(DateTime.Today.AddMonths(-3), vm.LiquidadosDesde);
            Assert.IsNull(vm.AvisoLiquidados);
            A.CallTo(() => servicio.LeerExtractoConLiquidados(A<string>.Ignored, A<bool>.Ignored, A<DateTime>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task VerLiquidados_PideConLaFecha_NoSumanEnElTotalYSeDiceCuantos()
        {
            var desde = new DateTime(2026, 9, 1);
            A.CallTo(() => servicio.LeerExtractoConLiquidados("15191", false, desde)).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(1, 500m),
                Movimiento(2, 0m)
            });
            var vm = CrearViewModel();
            vm.VerLiquidados = true;
            vm.LiquidadosDesde = desde;
            vm.ClienteSeleccionado = "15191";

            await vm.CargarAsync();

            Assert.AreEqual(2, vm.Movimientos.Count);
            Assert.AreEqual(500m, vm.TotalPendiente);
            Assert.IsTrue(vm.Movimientos[1].EsLiquidado);
            StringAssert.StartsWith(vm.AvisoLiquidados, "1 movimiento liquidado desde el 01/09/2026 (en gris).");
            StringAssert.Contains(vm.AvisoLiquidados, "500");
            A.CallTo(() => servicio.LeerExtractoPendiente(A<string>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Liquidado_NoSeMarcaNiSeLiquidaNiEsSenal()
        {
            var vm = CrearViewModel();
            var liquidado = Movimiento(2, 0m);
            liquidado.Seleccionado = true;

            Assert.IsFalse(liquidado.Seleccionado, "No se marca para liquidar");
            Assert.IsFalse(liquidado.SePuedeTocar);
            Assert.AreEqual(ExtractoClienteModel.MOTIVO_LIQUIDADO, liquidado.MotivoSoloLectura);
            Assert.IsFalse(Movimiento(3, 10m).EsLiquidado);
        }

        [TestMethod]
        public async Task Liquidado_SeleccionadoSePuedeDesliquidar()
        {
            A.CallTo(() => servicio.LeerExtractoConLiquidados("15191", false, A<DateTime>.Ignored)).Returns(new List<ExtractoClienteModel>
            {
                Movimiento(2, 0m)
            });
            var vm = CrearViewModel();
            vm.VerLiquidados = true;
            vm.ClienteSeleccionado = "15191";
            await vm.CargarAsync();

            vm.MovimientoSeleccionado = vm.Movimientos[0];

            Assert.IsTrue(vm.DesliquidarCommand.CanExecute(null));
            Assert.AreEqual(ExtractoClienteModel.MOTIVO_LIQUIDADO, vm.AvisoFilaSeleccionada);
        }

        [TestMethod]
        public void TextoAvisoLiquidados_SinCasillaNadaYEnElTopeLoDice()
        {
            var desde = new DateTime(2026, 9, 17);
            Assert.IsNull(ExtractoClienteViewModel.TextoAvisoLiquidados(false, 3, desde));
            StringAssert.StartsWith(ExtractoClienteViewModel.TextoAvisoLiquidados(true, 0, desde), "No hay movimientos liquidados desde el 17/09/2026.");
            StringAssert.StartsWith(ExtractoClienteViewModel.TextoAvisoLiquidados(true, 2, desde), "2 movimientos liquidados desde el 17/09/2026 (en gris).");
            Assert.AreEqual("Se ven los 500 liquidados más recientes desde el 17/09/2026; hay más. Acerque la fecha para ver los demás.",
                ExtractoClienteViewModel.TextoAvisoLiquidados(true, 500, desde));
        }

        [TestMethod]
        public void Servicio_UrlConLiquidados()
        {
            Assert.AreEqual("ExtractosCliente?cliente=15191&incluirLiquidados=true&liquidadosDesde=2026-09-17",
                ExtractoClienteService.UrlConLiquidados(" 15191", false, new DateTime(2026, 9, 17, 10, 0, 0)));
            Assert.AreEqual("ExtractosCliente?cliente=15191&incluirEquivalentes=true&incluirLiquidados=true&liquidadosDesde=2026-09-17",
                ExtractoClienteService.UrlConLiquidados("15191", true, new DateTime(2026, 9, 17)));
        }
    }
}

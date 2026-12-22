using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 22/12/26 (gemela de NestoAPI ReglaCobroSuperaTotal; pedido 933660): al modificar, Nesto manda SIEMPRE AvisaCobroSuperaTotal =
    /// true; si con el cambio sobra parte de lo que el cliente ya ha pagado, la API contesta 409 COBRO_SUPERA_TOTAL. Se pregunta con «No» por
    /// defecto: Sí → se repite con ConfirmarCobroSuperaTotal = true; No → no se guarda y el pedido sigue en pantalla.
    /// </summary>
    [TestClass]
    public class CobroSuperaTotalDetalleTests
    {
        private const string MENSAJE_API = "Con este cambio sobran 8,47 € de lo que el cliente ya ha pagado. ¿Quiere guardar igualmente? Se avisará a Administración.";

        private static string Respuesta409(bool puedeConfirmar = true, bool conImportes = true)
        {
            var detalles = new JObject { ["puedeConfirmar"] = puedeConfirmar };
            if (conImportes)
            {
                detalles["cobrado"] = 48.34M;
                detalles["totalAnterior"] = 48.34M;
                detalles["totalNuevo"] = 39.87M;
                detalles["sobra"] = 8.47M;
                detalles["sobraAntes"] = 0M;
            }
            return new JObject
            {
                ["error"] = new JObject { ["code"] = "COBRO_SUPERA_TOTAL", ["message"] = MENSAJE_API, ["details"] = detalles }
            }.ToString();
        }

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 933660,
            cliente = "41858",
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 1, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today }
            }
        };

        private static IServicioDialogos DialogoQueResponde(bool acepta)
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(acepta);
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(acepta));
            return dialogos;
        }

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            vm.MarcarComoGuardado();
            return vm;
        }

        /// <summary>Lo que viaja en cada PUT: (AvisaCobroSuperaTotal, ConfirmarCobroSuperaTotal).</summary>
        private static List<(bool? avisa, bool? confirma)> ModificarConCobroDeMas(IPedidoVentaService servicio)
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaCobroSuperaTotal, p.ConfirmarCobroSuperaTotal));
                if (p.AvisaCobroSuperaTotal == true && p.ConfirmarCobroSuperaTotal != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            return enviados;
        }

        // ---------- La excepción ----------

        [TestMethod]
        public void InterpretarRespuestaError_CobroSuperaTotal_ConLosImportes()
        {
            Exception ex = PedidoVentaService.InterpretarRespuestaError(Respuesta409());

            Assert.IsInstanceOfType(ex, typeof(CobroSuperaTotalException));
            var cobro = (CobroSuperaTotalException)ex;
            Assert.IsTrue(cobro.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, cobro.Message);
            Assert.AreEqual(8.47M, cobro.Sobra);
            Assert.AreEqual(48.34M, cobro.Cobrado);
            Assert.AreEqual(39.87M, cobro.TotalNuevo);
        }

        [TestMethod]
        public void Pregunta_LaFraseDeCarlos_ConElImporte()
        {
            var ex = (CobroSuperaTotalException)PedidoVentaService.InterpretarRespuestaError(Respuesta409());
            Assert.AreEqual("Con este cambio sobran 8,47 € de lo que el cliente ya ha pagado. ¿Quiere guardar igualmente? Se avisará a Administración.",
                ex.Pregunta());
        }

        [TestMethod]
        public void Pregunta_SinImporte_ElMensajeDeLaApi()
        {
            var ex = (CobroSuperaTotalException)PedidoVentaService.InterpretarRespuestaError(Respuesta409(conImportes: false));
            Assert.AreEqual(MENSAJE_API, ex.Pregunta());
            Assert.IsNull(ex.Sobra);
        }

        [TestMethod]
        public void DesdeRespuesta_OtroCodigo_Nothing()
        {
            Assert.IsNull(CobroSuperaTotalException.DesdeRespuesta(JObject.Parse("{\"error\":{\"code\":\"PRODUCTOS_REPETIDOS\",\"message\":\"x\"}}"), "x"));
        }

        // ---------- El detalle ----------

        [TestMethod]
        public async Task Detalle_SiempreAvisa_SiDiceQueSi_RepiteConConfirmar_YLaPreguntaEsConNoPorDefecto()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConCobroDeMas(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAnswer(CobroSuperaTotalException.TITULO, A<string>.That.Contains("sobran 8,47 €"), true))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowConfirmationAsync(CobroSuperaTotalException.TITULO, A<string>._)).MustNotHaveHappened();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsNull(vm.pedido.Model.AvisaCobroSuperaTotal, "Solo viaja durante el guardado");
        }

        [TestMethod]
        public async Task Detalle_SiDiceQueNo_NoGraba_YElPedidoSigueEnPantalla()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConCobroDeMas(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(false);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            Assert.AreEqual(1, enviados.Count, "Tras el No no se reenvía");
            Assert.AreEqual(933660, vm.pedido.numero);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_NoConfirmable_SoloElMensajeDeLaApi()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .ThrowsAsync(PedidoVentaService.InterpretarRespuestaError(Respuesta409(puedeConfirmar: false)));
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAnswer(CobroSuperaTotalException.TITULO, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(MENSAJE_API)).MustHaveHappenedOnceExactly();
        }

        // ---------- Convivencia con los demás avisos del mismo PUT ----------

        [TestMethod]
        public async Task GuardarConAvisos_CobroDeMasYRepetidos_UnaPreguntaCadaUna_ConSuPreguntador_YCadaGuardadoNuevoVuelveAPreguntar()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();
            var porDefectoNo = new List<string>();
            Func<Task<int>> guardar = () =>
            {
                Assert.AreEqual(true, pedido.AvisaCobroSuperaTotal, "Siempre avisa del cobro de más");
                if (pedido.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("repetidos", true, null);
                }
                if (pedido.ConfirmarCobroSuperaTotal != true)
                {
                    throw new CobroSuperaTotalException(MENSAJE_API, true, 8.47M);
                }
                return Task.FromResult(1);
            };

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, guardar,
                (t, m) => { preguntas.Add(t); return Task.FromResult(true); },
                preguntarPorDefectoNo: (t, m) => { porDefectoNo.Add(t); return Task.FromResult(true); });

            CollectionAssert.AreEqual(new List<string> { ProductosRepetidosException.TITULO }, preguntas);
            CollectionAssert.AreEqual(new List<string> { CobroSuperaTotalException.TITULO }, porDefectoNo);
            Assert.IsNull(pedido.AvisaCobroSuperaTotal);
            Assert.AreEqual(true, pedido.ConfirmarCobroSuperaTotal, "Se queda para los reintentos de este guardado");

            // un guardado nuevo vuelve a preguntar
            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, guardar,
                (t, m) => { preguntas.Add(t); return Task.FromResult(true); },
                preguntarPorDefectoNo: (t, m) => { porDefectoNo.Add(t); return Task.FromResult(true); });
            Assert.AreEqual(2, porDefectoNo.Count);
        }

        [TestMethod]
        public async Task GuardarConAvisos_SinPreguntadorPorDefectoNo_UsaElDeSiempre_YConElNo_NoGuarda()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();

            await Assert.ThrowsExactlyAsync<GuardadoCanceladoPorCobroSuperaTotalException>(() =>
                GuardadoPedidoConAvisos.GuardarPreguntando(pedido,
                    () => pedido.ConfirmarCobroSuperaTotal == true ? Task.FromResult(1) : throw new CobroSuperaTotalException(MENSAJE_API, true, 8.47M),
                    (t, m) => { preguntas.Add(t); return Task.FromResult(false); }));

            CollectionAssert.AreEqual(new List<string> { CobroSuperaTotalException.TITULO }, preguntas);
            Assert.IsNull(pedido.ConfirmarCobroSuperaTotal);
            Assert.IsInstanceOfType(new GuardadoCanceladoPorCobroSuperaTotalException(), typeof(GuardadoCanceladoPorFechaEntregaException));
        }
    }
}

using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Incidencia 1790 (29/12/26, gemela de NestoAPI ReglaCambioEntregaNota): lo pagado en la tienda que falta por entregar está en una nota de
    /// entrega «recoge en tienda» y la clienta pide que se le envíe. En el detalle de la nota se cambia el almacén, se desmarca «Recoge en
    /// tienda» y se guarda; si no llega al mínimo, la API contesta 409 NOTA_ENVIO_SIN_PORTES y se elige qué hacer con los portes.
    /// </summary>
    [TestClass]
    public class CambioEntregaNotaDetalleTests
    {
        private const int NOTA = 933900;
        private const string MENSAJE = "La nota de entrega 933900 pasa a enviarse y no llega al mínimo para no pagar portes. ¿Qué desea hacer?";
        private const string TEXTO_OPCION = "Enviarla y hacer una factura solo con los portes (7,00 € sin IVA).";

        private static LineaPedidoVentaDTO Linea(int id, short estado = 1, int picking = 0) => new LineaPedidoVentaDTO
        {
            id = id, Producto = "1740" + id, Cantidad = 1, almacen = "ALC", tipoLinea = 1, estado = estado, picking = picking
        };

        private static PedidoVentaDTO Nota(params LineaPedidoVentaDTO[] lineas) => new PedidoVentaDTO
        {
            empresa = "1", numero = NOTA, cliente = "15191", contacto = "0", serie = "NV", notaEntrega = true, tipoNotaEntrega = "Entrega",
            ruta = "ALC", RecogeEnTienda = true, Lineas = (lineas.Any() ? lineas : new[] { Linea(1) }).ToList()
        };

        private static string Respuesta(bool puedeConfirmar = true, params string[] codigos)
        {
            var detalles = new JObject { ["portes"] = 7.0, ["base"] = 40.0, ["minimo"] = 60.0, ["falta"] = 20.0 };
            if (puedeConfirmar)
            {
                detalles["puedeConfirmar"] = true;
                detalles["opciones"] = new JArray((codigos.Any() ? codigos : new[] { "FacturaSoloPortes" })
                    .Select(c => new JObject { ["Codigo"] = c, ["Texto"] = c == "FacturaSoloPortes" ? TEXTO_OPCION : "Otra opción" }));
            }
            return new JObject { ["error"] = new JObject { ["code"] = "NOTA_ENVIO_SIN_PORTES", ["message"] = MENSAJE, ["details"] = detalles } }.ToString();
        }

        private readonly IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly List<ParametrosDialogo> preguntas = new List<ParametrosDialogo>();
        private readonly List<(bool? avisa, string portes, bool? recoge, string almacen)> enviados = new List<(bool?, string, bool?, string)>();

        private DetallePedidoViewModel Vm(PedidoVentaDTO pedido)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(pedido);
            vm.MarcarComoGuardado();
            return vm;
        }

        private void Contesta(ResultadoBoton boton)
            => A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string n, ParametrosDialogo p, Action<ResultadoDialogo> callback) =>
                {
                    preguntas.Add(p);
                    callback?.Invoke(new ResultadoDialogo(boton));
                });

        /// <summary>La API: sin opción elegida, 409; con ella, guarda y avisa.</summary>
        private void ApiQuePideLosPortes()
        {
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                var viaja = JObject.Parse(JsonConvert.SerializeObject(p));
                enviados.Add(((bool?)viaja["AvisaPortesNota"], (string)viaja["PortesNota"], (bool?)viaja["RecogeEnTienda"], p.Lineas.First().almacen));
                if (string.IsNullOrEmpty(p.PortesNota))
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta());
                }
                return Task.FromResult(new List<AvisoPedidoModel> { new AvisoPedidoModel { Tipo = "CambioEntregaNota", Mensaje = "Se envía desde Algete." } });
            });
            A.CallTo(() => servicio.cargarPedido("1", NOTA)).ReturnsLazily(() => Task.FromResult(Nota()));
        }

        private async Task<DetallePedidoViewModel> NotaPasadaAEnvio()
        {
            DetallePedidoViewModel vm = Vm(Nota());
            vm.AlmacenSeleccionadoParaLineas = "ALG";
            await vm.CambioAlmacenEnCurso;
            vm.RecogeEnTienda = false;
            return vm;
        }

        // ---------- La pantalla ----------

        [TestMethod]
        public async Task Nota_SeCambiaElAlmacenYSeDesmarcaRecogeEnTienda()
        {
            DetallePedidoViewModel vm = Vm(Nota());
            Assert.IsTrue(vm.PuedeEditarSelectorAlmacen);
            Assert.IsTrue(vm.RecogeEnTiendaVisible);
            Assert.IsTrue(vm.RecogeEnTienda);
            Assert.IsFalse(vm.PuedeCambiarRecogeEnTienda, "en Alcobendas se recoge siempre");
            StringAssert.Contains(vm.AyudaRecogeEnTienda, "cambie antes el almacén");

            vm.AlmacenSeleccionadoParaLineas = "ALG";
            await vm.CambioAlmacenEnCurso;

            Assert.IsTrue(vm.RecogeEnTienda, "sin desmarcar, se recogería en Algete");
            Assert.IsTrue(vm.PuedeCambiarRecogeEnTienda);
            StringAssert.Contains(vm.AyudaRecogeEnTienda, "enviar al cliente");
            vm.RecogeEnTienda = false;
            Assert.IsFalse(vm.RecogeEnTienda);
            Assert.IsTrue(vm.pedido.Model.RecogeEnTiendaTocado);
        }

        [TestMethod]
        public async Task Nota_LoYaEntregadoNiImpideNiCambia()
        {
            DetallePedidoViewModel vm = Vm(Nota(Linea(1, estado: -2, picking: 100001), Linea(2)));
            Assert.IsTrue(vm.PuedeEditarSelectorAlmacen);
            vm.AlmacenSeleccionadoParaLineas = "ALG";
            await vm.CambioAlmacenEnCurso;
            CollectionAssert.AreEqual(new[] { "ALC", "ALG" }, vm.pedido.Model.Lineas.Select(l => l.almacen).ToArray());
            Assert.IsTrue(vm.PuedeCambiarRecogeEnTienda);
        }

        [TestMethod]
        public void Nota_ConPicking_Entregada_ODeRecogida_No()
        {
            Assert.IsFalse(Vm(Nota(Linea(1, picking: 100001))).PuedeEditarSelectorAlmacen);
            DetallePedidoViewModel entregada = Vm(Nota(Linea(1, estado: -2)));
            Assert.IsFalse(entregada.PuedeEditarSelectorAlmacen);
            Assert.IsFalse(entregada.RecogeEnTiendaVisible);
            PedidoVentaDTO recogida = Nota();
            recogida.tipoNotaEntrega = "Recogida";
            DetallePedidoViewModel vm = Vm(recogida);
            Assert.IsFalse(vm.PuedeEditarSelectorAlmacen);
            Assert.IsFalse(vm.RecogeEnTiendaVisible);
        }

        // ---------- Los portes ----------

        [TestMethod]
        public async Task Guardar_FacturaSoloPortes_RepiteConLaOpcion_AvisaYRecarga()
        {
            ApiQuePideLosPortes();
            Contesta(ResultadoBoton.OK);
            DetallePedidoViewModel vm = await NotaPasadaAEnvio();

            await vm.ModificarPedidoAsync();

            CollectionAssert.AreEqual(new List<(bool?, string, bool?, string)> { (true, null, false, "ALG"), (true, "FacturaSoloPortes", false, "ALG") }, enviados);
            ParametrosDialogo pregunta = preguntas.Single();
            string mensaje = pregunta.GetValue<string>("message");
            StringAssert.Contains(mensaje, MENSAJE);
            StringAssert.Contains(mensaje, TEXTO_OPCION);
            Assert.AreEqual("Factura solo de los portes", pregunta.GetValue<string>(ConfirmationDialogViewModel.PARAMETRO_TEXTO_SI));
            Assert.IsTrue(pregunta.GetValue<bool>(ConfirmationDialogViewModel.PARAMETRO_POR_DEFECTO_NO));
            A.CallTo(() => dialogos.ShowNotification("Entrega de la nota", "Se envía desde Algete.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.cargarPedido("1", NOTA)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Guardar_Cancelar_NoGuarda_YLaNotaSigueComoLaDejo()
        {
            ApiQuePideLosPortes();
            Contesta(ResultadoBoton.Cancel);
            DetallePedidoViewModel vm = await NotaPasadaAEnvio();

            await vm.ModificarPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            Assert.IsFalse(vm.RecogeEnTienda);
            Assert.AreEqual("ALG", vm.pedido.Model.Lineas.First().almacen);
            Assert.IsNull(vm.pedido.Model.AvisaPortesNota, "solo viaja durante el guardado");
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CadaGuardadoVuelveAPreguntar_YUnPedidoNormalNoMandaNada()
        {
            ApiQuePideLosPortes();
            Contesta(ResultadoBoton.OK);
            DetallePedidoViewModel vm = await NotaPasadaAEnvio();
            vm.pedido.Model.PortesNota = "FacturaSoloPortes"; // la elección de otro guardado
            await vm.ModificarPedidoAsync();
            Assert.AreEqual(1, preguntas.Count);

            PedidoVentaDTO normal = Nota();
            normal.notaEntrega = false;
            enviados.Clear();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                Assert.IsNull(p.AvisaPortesNota);
                Assert.IsFalse(JsonConvert.SerializeObject(p).Contains("PortesNota"));
                enviados.Add((null, null, null, null));
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            await Vm(normal).ModificarPedidoAsync();
            Assert.AreEqual(1, enviados.Count);
        }

        [TestMethod]
        public async Task SinOpciones_SoloElMensajeDeLaApi()
        {
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(PedidoVentaService.InterpretarRespuestaError(Respuesta(puedeConfirmar: false)));
            DetallePedidoViewModel vm = await NotaPasadaAEnvio();
            await vm.ModificarPedidoAsync();
            Assert.AreEqual(0, preguntas.Count);
            A.CallTo(() => dialogos.ShowError(MENSAJE)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ConDosOpcionesDeLaApi_TresBotones()
        {
            Contesta(ResultadoBoton.No);
            var aviso = (PortesNotaEnvioException)PedidoVentaService.InterpretarRespuestaError(Respuesta(true, "FacturaSoloPortes", "Otra"));
            Assert.AreEqual("Otra", Vm(Nota()).ElegirPortesNota(aviso));
            Assert.AreEqual("Otra opción", preguntas.Single().GetValue<string>(ConfirmationDialogViewModel.PARAMETRO_TEXTO_TERCERO));
        }

        [TestMethod]
        public async Task OtroRechazoQueNombraLaCasilla_NoLaVuelveAMarcar()
        {
            // Si volviera sola, el siguiente guardado dejaría la nota en «recoge en Algete» sin que nadie lo pidiera
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(new Exception("No se puede guardar… la ruta y «Recoge en tienda»."));
            DetallePedidoViewModel vm = await NotaPasadaAEnvio();
            await vm.ModificarPedidoAsync();
            Assert.IsFalse(vm.RecogeEnTienda);
            Assert.IsTrue(vm.pedido.Model.RecogeEnTiendaTocado);
        }
    }
}

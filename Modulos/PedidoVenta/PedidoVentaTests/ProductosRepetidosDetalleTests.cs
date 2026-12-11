using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Events;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 11/12/26 (gemela de NestoAPI ReglaProductosRepetidos): al modificar, Nesto manda SIEMPRE AvisaRepetidos = true; si se
    /// añade en otra línea un producto que el pedido ya tenía, la API contesta 409 PRODUCTOS_REPETIDOS con la lista. Se pregunta con
    /// ella: Sí → se repite con ConfirmarRepetidos = true; No → no se guarda y el pedido sigue en pantalla. Convive con los demás 409
    /// confirmables del mismo PUT sin perder las confirmaciones ya dadas.
    /// </summary>
    [TestClass]
    public class ProductosRepetidosDetalleTests
    {
        private const string MENSAJE_API = "El pedido 930001 ya tenía el producto 38093 (CHAMPÚ): tenía 2 unidades y se añaden 1 unidad. ¿Lo añade igualmente en otra línea?";

        private static string Respuesta409(bool puedeConfirmar = true, params (string producto, string nombre, int tenia, int anade)[] repetidos)
        {
            var lista = new JArray();
            foreach (var r in repetidos)
            {
                lista.Add(new JObject { ["producto"] = r.producto, ["nombre"] = r.nombre, ["cantidadQueYaTenia"] = r.tenia, ["cantidadQueSeAnade"] = r.anade });
            }
            return new JObject
            {
                ["error"] = new JObject
                {
                    ["code"] = "PRODUCTOS_REPETIDOS",
                    ["message"] = MENSAJE_API,
                    ["details"] = new JObject { ["repetidos"] = lista, ["puedeConfirmar"] = puedeConfirmar }
                }
            }.ToString();
        }

        private static string UnRepetido() => Respuesta409(true, ("38093", "CHAMPÚ", 2, 1));

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = "15191",
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today },
                new LineaPedidoVentaDTO { id = 0, Producto = "38093", Cantidad = 1, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today }
            }
        };

        private static IServicioDialogos DialogoQueResponde(bool acepta)
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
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

        /// <summary>Lo que viaja en cada PUT: (AvisaRepetidos, ConfirmarRepetidos).</summary>
        private static List<(bool? avisa, bool? confirma)> ModificarConRepetidos(IPedidoVentaService servicio)
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRepetidos, p.ConfirmarRepetidos));
                if (p.AvisaRepetidos == true && p.ConfirmarRepetidos != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(UnRepetido());
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            return enviados;
        }

        // ---------- La excepción ----------

        [TestMethod]
        public void InterpretarRespuestaError_ProductosRepetidos_ConLaLista()
        {
            Exception ex = PedidoVentaService.InterpretarRespuestaError(Respuesta409(true, ("38093", "CHAMPÚ", 2, 1), ("17404", "CREMA", 3, 2)));

            Assert.IsInstanceOfType(ex, typeof(ProductosRepetidosException));
            var repetidos = (ProductosRepetidosException)ex;
            Assert.IsTrue(repetidos.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, repetidos.Message);
            Assert.AreEqual(2, repetidos.Repetidos.Count);
            Assert.AreEqual("17404", repetidos.Repetidos[1].Producto);
            Assert.AreEqual("CREMA", repetidos.Repetidos[1].Nombre);
            Assert.AreEqual(3, repetidos.Repetidos[1].CantidadQueYaTenia);
            Assert.AreEqual(2, repetidos.Repetidos[1].CantidadQueSeAnade);
        }

        [TestMethod]
        public void Pregunta_UnProducto()
        {
            var ex = (ProductosRepetidosException)PedidoVentaService.InterpretarRespuestaError(UnRepetido());

            string pregunta = ex.Pregunta(930001);

            StringAssert.StartsWith(pregunta, "El pedido 930001 ya tenía el producto 38093 (CHAMPÚ): tenía 2 y se añaden 1.");
            StringAssert.EndsWith(pregunta, "¿Lo añade igualmente en otra línea?");
        }

        [TestMethod]
        public void Pregunta_VariosProductos_UnoPorRenglon()
        {
            var ex = (ProductosRepetidosException)PedidoVentaService.InterpretarRespuestaError(Respuesta409(true, ("38093", "CHAMPÚ", 2, 1), ("17404", null, 3, 2)));

            string pregunta = ex.Pregunta(930001);

            StringAssert.Contains(pregunta, "El pedido 930001 ya tenía estos productos:");
            StringAssert.Contains(pregunta, "- 38093 (CHAMPÚ): tenía 2 y se añaden 1");
            StringAssert.Contains(pregunta, "- 17404: tenía 3 y se añaden 2");
            StringAssert.EndsWith(pregunta, "¿Los añade igualmente en otra línea?");
        }

        [TestMethod]
        public void Pregunta_SinLista_ElMensajeDeLaApi()
        {
            var ex = new ProductosRepetidosException(MENSAJE_API, true, null);

            Assert.AreEqual(MENSAJE_API, ex.Pregunta(930001));
        }

        [TestMethod]
        public void DesdeRespuesta_OtroCodigo_Nothing()
        {
            Assert.IsNull(ProductosRepetidosException.DesdeRespuesta(JObject.Parse("{\"error\":{\"code\":\"PEDIDO_SIN_LINEAS\",\"message\":\"x\"}}"), "x"));
        }

        // ---------- El detalle ----------

        [TestMethod]
        public async Task Detalle_SiempreAvisaRepetidos_SiDiceQueSi_RepiteConConfirmar()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConRepetidos(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO, A<string>.That.Contains("tenía 2 y se añaden 1"))).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsNull(vm.pedido.Model.AvisaRepetidos, "Solo viaja durante el guardado");
        }

        [TestMethod]
        public async Task Detalle_SiDiceQueNo_NoGraba_YElPedidoSigueEnPantallaConSusLineas()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConRepetidos(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(false);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            Assert.AreEqual(1, enviados.Count, "Tras el No no se reenvía");
            Assert.AreEqual(930001, vm.pedido.numero);
            Assert.AreEqual(2, vm.pedido.Model.Lineas.Count, "Las líneas siguen como estaban para que quite las que sobran");
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_NoConfirmable_SoloElMensajeDeLaApi()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .ThrowsAsync(PedidoVentaService.InterpretarRespuestaError(Respuesta409(false, ("38093", "CHAMPÚ", 2, 1))));
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(ProductosRepetidosException.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(MENSAJE_API)).MustHaveHappenedOnceExactly();
        }

        // ---------- Convivencia con los demás avisos del mismo PUT ----------

        [TestMethod]
        public async Task GuardarConAvisos_RepetidosYLuegoFechaLejanaYSinLineas_UnaPreguntaCadaUna_SinPerderLasConfirmaciones()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();
            int llamadas = 0;

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                llamadas++;
                Assert.AreEqual(true, pedido.AvisaRepetidos, "Siempre avisa de los repetidos");
                if (pedido.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("repetidos", true, null);
                }
                if (pedido.ConfirmarFechaEntregaLejana != true)
                {
                    throw new FechaEntregaLejanaException("¿Fecha correcta?");
                }
                if (pedido.SiQuedaSinLineas != PedidoSinLineasException.BORRAR)
                {
                    throw new PedidoSinLineasException("sin líneas", true);
                }
                return Task.FromResult(1);
            }, (t, m) => { preguntas.Add(t); return Task.FromResult(true); });

            CollectionAssert.AreEqual(new List<string> { ProductosRepetidosException.TITULO, FechaEntregaLejanaException.TITULO, PedidoSinLineasException.TITULO }, preguntas);
            Assert.AreEqual(4, llamadas);
            Assert.IsNull(pedido.AvisaRepetidos);
        }

        [TestMethod]
        public async Task GuardarConAvisos_SinLineasYLuegoRepetidos_NoVuelveAPreguntarPorElBorrado()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                if (pedido.SiQuedaSinLineas != PedidoSinLineasException.BORRAR)
                {
                    throw new PedidoSinLineasException("sin líneas", true);
                }
                if (pedido.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("repetidos", true, null);
                }
                return Task.FromResult(1);
            }, (t, m) => { preguntas.Add(t); return Task.FromResult(true); });

            CollectionAssert.AreEqual(new List<string> { PedidoSinLineasException.TITULO, ProductosRepetidosException.TITULO }, preguntas);
        }

        [TestMethod]
        public async Task GuardarConAvisos_CadaGuardadoNuevoVuelveAPreguntar_YElReintentoConservaLasConfirmaciones()
        {
            PedidoVentaDTO pedido = Pedido();
            pedido.ConfirmarRepetidos = true; // de un guardado anterior
            bool? enviado = false;

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                enviado = pedido.ConfirmarRepetidos;
                return Task.FromResult(1);
            }, (t, m) => throw new AssertFailedException("No hay nada que preguntar"));
            Assert.IsNull(enviado, "Un guardado nuevo vuelve a preguntar");

            pedido.ConfirmarRepetidos = true; // confirmado en el primer intento de ESTE guardado
            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                enviado = pedido.ConfirmarRepetidos;
                return Task.FromResult(1);
            }, (t, m) => throw new AssertFailedException("No hay nada que preguntar"), conservarConfirmaciones: true);
            Assert.AreEqual(true, enviado, "El reintento del mismo guardado (modificarlo de todos modos) no vuelve a preguntar");
        }

        [TestMethod]
        public void LosCamposSoloViajanConValor()
        {
            PedidoVentaDTO pedido = Pedido();
            StringAssert.DoesNotMatch(Newtonsoft.Json.JsonConvert.SerializeObject(pedido), new System.Text.RegularExpressions.Regex("AvisaRepetidos|ConfirmarRepetidos"));
            pedido.AvisaRepetidos = true;
            pedido.ConfirmarRepetidos = true;
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(pedido);
            StringAssert.Contains(json, "\"AvisaRepetidos\":true");
            StringAssert.Contains(json, "\"ConfirmarRepetidos\":true");
        }

        // ---------- El servicio ----------

        private class RespuestaFija : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public string CuerpoPeticion { get; private set; }

            public RespuestaFija(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                CuerpoPeticion = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo) };
            }
        }

        [TestMethod]
        public async Task Servicio_409_LlegaComoProductosRepetidos()
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            var handler = new RespuestaFija(HttpStatusCode.Conflict, UnRepetido());
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            PedidoVentaDTO pedido = Pedido();
            pedido.AvisaRepetidos = true;

            var ex = await Assert.ThrowsExceptionAsync<ProductosRepetidosException>(() =>
                new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory).modificarPedido(pedido));

            Assert.IsTrue(ex.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, ex.Message);
            StringAssert.Contains(handler.CuerpoPeticion, "\"AvisaRepetidos\":true");
        }
    }
}

using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Events;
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
    /// NestoAPI#538 (Carlos 11/12/26): al modificar, si el pedido se queda sin ninguna línea la API contesta 409 PEDIDO_SIN_LINEAS
    /// sin guardar nada. Con puedeBorrarse se pregunta «¿Quiere borrarlo?»: Sí → se repite con SiQuedaSinLineas = "Borrar" y, con
    /// PedidoBorrado = true en la respuesta, se dice y se avisa a las listas como en el borrado normal; No → no se guarda y se sigue
    /// editando. Sin puedeBorrarse (o con 409 PEDIDO_NO_SE_PUEDE_BORRAR al repetir), solo el mensaje de la API.
    /// </summary>
    [TestClass]
    public class PedidoSinLineasDetalleTests
    {
        private const string MENSAJE = "El pedido 930001 se queda sin ninguna línea.";
        private const string MOTIVO_NO = "Tiene un prepago: no se puede borrar.";

        private static string Respuesta409(bool puedeBorrarse, string motivo = null, string codigo = "PEDIDO_SIN_LINEAS") =>
            new JObject
            {
                ["error"] = new JObject
                {
                    ["code"] = codigo,
                    ["message"] = MENSAJE,
                    ["details"] = new JObject { ["puedeBorrarse"] = puedeBorrarse, ["motivo"] = motivo }
                }
            }.ToString();

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = 930001,
            cliente = "15191",
            contacto = "0",
            Lineas = new List<LineaPedidoVentaDTO>
            {
                new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 2, almacen = "ALG", tipoLinea = 1, fechaEntrega = DateTime.Today }
            }
        };

        private static IServicioDialogos DialogoQueResponde(bool acepta)
        {
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(Task.FromResult(acepta));
            return dialogos;
        }

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos, IMessenger messenger = null)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, messenger ?? new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido());
            vm.MarcarComoGuardado();
            return vm;
        }

        /// <summary>Sin «Borrar», el 409 de la API; con «Borrar», lo borra (como hace el servicio al leer PedidoBorrado).</summary>
        private static List<string> ModificarQueSeQuedaSinLineas(IPedidoVentaService servicio)
        {
            var enviados = new List<string>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add(p.SiQuedaSinLineas);
                if (p.SiQuedaSinLineas != PedidoSinLineasException.BORRAR)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409(true));
                }
                p.PedidoBorradoEnServidor = true;
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            return enviados;
        }

        // ---------- La excepción ----------

        [TestMethod]
        public void InterpretarRespuestaError_PuedeBorrarse()
        {
            Exception ex = PedidoVentaService.InterpretarRespuestaError(Respuesta409(true, "Se puede borrar."));

            Assert.IsInstanceOfType(ex, typeof(PedidoSinLineasException));
            var sinLineas = (PedidoSinLineasException)ex;
            Assert.IsTrue(sinLineas.PuedeBorrarse);
            Assert.AreEqual("Se puede borrar.", sinLineas.Motivo);
            Assert.AreEqual(MENSAJE, sinLineas.Message);
        }

        [TestMethod]
        public void InterpretarRespuestaError_NoPuedeBorrarse_ElMensajeLlevaElMotivo()
        {
            var ex = (PedidoSinLineasException)PedidoVentaService.InterpretarRespuestaError(Respuesta409(false, MOTIVO_NO));

            Assert.IsFalse(ex.PuedeBorrarse);
            StringAssert.StartsWith(ex.Message, MENSAJE);
            StringAssert.Contains(ex.Message, MOTIVO_NO);
        }

        [TestMethod]
        public void InterpretarRespuestaError_NoSePuedeBorrar_NuncaPregunta()
        {
            var ex = (PedidoSinLineasException)PedidoVentaService.InterpretarRespuestaError(Respuesta409(true, null, "PEDIDO_NO_SE_PUEDE_BORRAR"));

            Assert.IsFalse(ex.PuedeBorrarse);
            Assert.AreEqual(MENSAJE, ex.Message);
        }

        [TestMethod]
        public void DesdeRespuesta_OtroCodigo_Nothing()
        {
            Assert.IsNull(PedidoSinLineasException.DesdeRespuesta(JObject.Parse("{\"error\":{\"code\":\"FECHA_ENTREGA_LEJANA\",\"message\":\"x\"}}"), "x"));
        }

        // ---------- El detalle ----------

        [TestMethod]
        public async Task Detalle_SiDiceQueSi_RepiteConBorrar_AvisaALasListas_YNoDiceModificado()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            List<string> enviados = ModificarQueSeQuedaSinLineas(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            var messenger = new WeakReferenceMessenger();
            PedidoBorradoMensaje recibido = null;
            messenger.Register<PedidoBorradoMensaje>(this, (r, m) => recibido = m);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, messenger);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, PedidoSinLineasException.PREGUNTA)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<string> { null, "Borrar" }, enviados);
            Assert.IsNotNull(recibido, "Las listas quitan el pedido y cierran o cambian el detalle, como en el borrado normal");
            Assert.AreEqual("1", recibido.Empresa);
            Assert.AreEqual(930001, recibido.Numero);
            A.CallTo(() => dialogos.ShowNotification(DetallePedidoViewModel.TITULO_BORRAR_PEDIDO, A<string>.That.Contains("930001"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_SiDiceQueNo_NoGraba_NiAvisa_NiEnsenaErrores()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            List<string> enviados = ModificarQueSeQuedaSinLineas(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(false);
            var messenger = new WeakReferenceMessenger();
            bool avisado = false;
            messenger.Register<PedidoBorradoMensaje>(this, (r, m) => avisado = true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, messenger);

            await vm.ModificarPedidoAsync();

            CollectionAssert.AreEqual(new List<string> { null }, enviados, "Tras el No no se reenvía");
            Assert.IsFalse(avisado);
            Assert.AreEqual(930001, vm.pedido.numero, "El pedido sigue en pantalla");
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Detalle_NoPuedeBorrarse_SoloElMensajeDeLaApi_SinPreguntar()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ThrowsAsync(PedidoVentaService.InterpretarRespuestaError(Respuesta409(false, MOTIVO_NO)));
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(A<string>.That.Contains(MOTIVO_NO))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Detalle_DiceQueSi_PeroLaApiNoPuedeBorrarlo_SuMensaje_YNoSeAvisa()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                throw PedidoVentaService.InterpretarRespuestaError(p.SiQuedaSinLineas == "Borrar"
                    ? Respuesta409(false, MOTIVO_NO, "PEDIDO_NO_SE_PUEDE_BORRAR")
                    : Respuesta409(true));
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            IServicioDialogos dialogos = DialogoQueResponde(true);
            var messenger = new WeakReferenceMessenger();
            bool avisado = false;
            messenger.Register<PedidoBorradoMensaje>(this, (r, m) => avisado = true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, messenger);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(PedidoSinLineasException.TITULO, A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>.That.Contains(MOTIVO_NO))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(avisado);
        }

        [TestMethod]
        public async Task GuardarConAvisos_CadaGuardadoVuelveAPreguntar()
        {
            PedidoVentaDTO pedido = Pedido();
            pedido.SiQuedaSinLineas = "Borrar"; // de un guardado anterior
            string enviado = "x";

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                enviado = pedido.SiQuedaSinLineas;
                return Task.FromResult(1);
            }, (t, m) => throw new AssertFailedException("No hay nada que preguntar"));

            Assert.IsNull(enviado);
        }

        [TestMethod]
        public async Task GuardarConAvisos_SinLineasEInscripciones_UnaPreguntaCadaUna()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();
            int llamadas = 0;

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                llamadas++;
                if (pedido.SiQuedaSinLineas != "Borrar")
                {
                    throw new PedidoSinLineasException(MENSAJE, true);
                }
                if (pedido.ConfirmarAnularInscripcionesEventos != true)
                {
                    throw new InscripcionesEventoAnularException("¿Quiere seguir?");
                }
                return Task.FromResult(1);
            }, (t, m) => { preguntas.Add(t); return Task.FromResult(true); });

            CollectionAssert.AreEqual(new List<string> { PedidoSinLineasException.TITULO, InscripcionesEventoAnularException.TITULO }, preguntas);
            Assert.AreEqual(3, llamadas);
        }

        [TestMethod]
        public void ElCampoSoloViajaConValor()
        {
            PedidoVentaDTO pedido = Pedido();
            StringAssert.DoesNotMatch(Newtonsoft.Json.JsonConvert.SerializeObject(pedido), new System.Text.RegularExpressions.Regex("SiQuedaSinLineas|PedidoBorradoEnServidor"));
            pedido.SiQuedaSinLineas = "Borrar";
            pedido.PedidoBorradoEnServidor = true;
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(pedido);
            StringAssert.Contains(json, "\"SiQuedaSinLineas\":\"Borrar\"");
            Assert.IsFalse(json.Contains("PedidoBorradoEnServidor"));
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

        private static PedidoVentaService Servicio(RespuestaFija handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(Task.FromResult(true));
            return new PedidoVentaService(A.Fake<IConfiguracion>(), autenticacion, factory);
        }

        [TestMethod]
        public async Task Servicio_LeePedidoBorrado_YMandaSiQuedaSinLineas()
        {
            var handler = new RespuestaFija(HttpStatusCode.OK, "{\"Avisos\":[],\"PedidoBorrado\":true}");
            PedidoVentaDTO pedido = Pedido();
            pedido.SiQuedaSinLineas = "Borrar";

            await Servicio(handler).modificarPedido(pedido);

            Assert.IsTrue(pedido.PedidoBorradoEnServidor);
            StringAssert.Contains(handler.CuerpoPeticion, "\"SiQuedaSinLineas\":\"Borrar\"");
        }

        [TestMethod]
        public async Task Servicio_SinPedidoBorrado_ComoSiempre()
        {
            PedidoVentaDTO pedido = Pedido();
            pedido.PedidoBorradoEnServidor = true; // de antes: no vale para este guardado

            await Servicio(new RespuestaFija(HttpStatusCode.NoContent, "")).modificarPedido(pedido);

            Assert.IsFalse(pedido.PedidoBorradoEnServidor);
        }

        [TestMethod]
        public async Task Servicio_409_LlegaComoPedidoSinLineas_SinPrefijo()
        {
            var ex = await Assert.ThrowsExceptionAsync<PedidoSinLineasException>(() =>
                Servicio(new RespuestaFija(HttpStatusCode.Conflict, Respuesta409(true))).modificarPedido(Pedido()));

            Assert.IsTrue(ex.PuedeBorrarse);
            Assert.AreEqual(MENSAJE, ex.Message);
        }
    }
}

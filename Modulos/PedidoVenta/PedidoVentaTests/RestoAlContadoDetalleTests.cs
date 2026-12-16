using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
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
    /// Carlos 15/12/26 (gemela de NestoAPI ReglaRestoAlContado): «El resto al contado, pero avisando antes al usuario y que lo acepte
    /// explícitamente». Al crear y al modificar, Nesto manda SIEMPRE AvisaRestoAlContado = true; si el pedido queda «Por entregas» con
    /// plazos partidos que la ficha solo admite desde un importe, la API contesta 409 RESTO_AL_CONTADO_SIN_ACEPTAR con el mensaje ya
    /// redactado. Se pregunta con él tal cual: Sí → se repite con AceptaRestoAlContado = true; No → no se guarda y el pedido sigue en
    /// pantalla. La aceptación vale solo para ese guardado y convive con las demás confirmaciones del mismo guardado.
    /// </summary>
    [TestClass]
    public class RestoAlContadoDetalleTests
    {
        private const string MENSAJE_API = "El pedido 930001 va «Por entregas» con los plazos 3/30, que la ficha del cliente solo admite a partir de 301,00 €. " +
            "Si, después de la primera factura, lo que le quede por facturar al pedido no llega a 301,00 €, ese resto se facturará al contado " +
            "(con la misma forma de pago) y no a 3/30. ¿Lo acepta?";

        private static string Respuesta409(bool puedeConfirmar = true) => new JObject
        {
            ["error"] = new JObject
            {
                ["code"] = "RESTO_AL_CONTADO_SIN_ACEPTAR",
                ["message"] = MENSAJE_API,
                ["details"] = new JObject { ["plazosPago"] = "3/30", ["importeMinimo"] = 301.0M, ["puedeConfirmar"] = puedeConfirmar }
            }
        }.ToString();

        private static PedidoVentaDTO Pedido(int numero = 930001) => new PedidoVentaDTO
        {
            empresa = "1",
            numero = numero,
            cliente = "2858",
            contacto = "0",
            plazosPago = "3/30",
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

        private static DetallePedidoViewModel Vm(IPedidoVentaService servicio, IServicioDialogos dialogos, int numero = 930001, IConfiguracion configuracion = null)
        {
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), configuracion ?? A.Fake<IConfiguracion>(), servicio, new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.pedido = new PedidoVentaWrapper(Pedido(numero));
            vm.MarcarComoGuardado();
            return vm;
        }

        /// <summary>La API: si avisa y no acepta, 409 (como NestoAPI con el interruptor encendido). Lo que viaja: (Avisa, Acepta).</summary>
        private static List<(bool? avisa, bool? acepta)> ModificarConResto(IPedidoVentaService servicio)
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            return enviados;
        }

        private static List<(bool? avisa, bool? acepta)> CrearConResto(IPedidoVentaService servicio, int numeroCreado = 930002)
        {
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.CrearPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                return Task.FromResult(numeroCreado);
            });
            return enviados;
        }

        // ---------- La excepción ----------

        [TestMethod]
        public void InterpretarRespuestaError_RestoAlContado_ConSusDatos()
        {
            Exception ex = PedidoVentaService.InterpretarRespuestaError(Respuesta409());

            Assert.IsInstanceOfType(ex, typeof(RestoAlContadoException));
            var resto = (RestoAlContadoException)ex;
            Assert.IsTrue(resto.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, resto.Message, "El mensaje de la API tal cual");
            Assert.AreEqual("3/30", resto.PlazosPago);
            Assert.AreEqual(301M, resto.ImporteMinimo);
        }

        [TestMethod]
        public void DesdeRespuesta_OtroCodigo_Nothing()
        {
            Assert.IsNull(RestoAlContadoException.DesdeRespuesta(JObject.Parse("{\"error\":{\"code\":\"PRODUCTOS_REPETIDOS\",\"message\":\"x\"}}"), "x"));
        }

        [TestMethod]
        public void LosCamposSoloViajanConValor()
        {
            PedidoVentaDTO pedido = Pedido();
            StringAssert.DoesNotMatch(Newtonsoft.Json.JsonConvert.SerializeObject(pedido), new System.Text.RegularExpressions.Regex("RestoAlContado"));
            pedido.AvisaRestoAlContado = true;
            pedido.AceptaRestoAlContado = true;
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(pedido);
            StringAssert.Contains(json, "\"AvisaRestoAlContado\":true");
            StringAssert.Contains(json, "\"AceptaRestoAlContado\":true");
        }

        [TestMethod]
        public void LosCamposNoCuentanComoCambio()
        {
            PedidoVentaDTO pedido = Pedido();
            PedidoVentaDTO otro = Pedido();
            otro.AvisaRestoAlContado = true;
            otro.AceptaRestoAlContado = true;
            Assert.IsTrue(pedido.Equals(otro));
        }

        // ---------- El detalle: modificar ----------

        [TestMethod]
        public async Task Modificar_SiempreAvisa_SiDiceQueSi_RepiteAceptando_YNoQuedanPuestos()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConResto(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, MENSAJE_API)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsNull(vm.pedido.Model.AvisaRestoAlContado, "Solo viaja durante el guardado");
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado, "La aceptación vale solo para ese guardado");
        }

        [TestMethod]
        public async Task Modificar_ElGuardadoSiguienteVuelveAPreguntar()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConResto(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();
            await vm.ModificarPedidoAsync();

            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true), (true, null), (true, true) }, enviados);
        }

        [TestMethod]
        public async Task Modificar_SiDiceQueNo_NoGraba_YElPedidoSigueEnPantalla()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = ModificarConResto(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(false);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);
            vm.pedido.Model.comentarios = "lo tecleado";

            await vm.ModificarPedidoAsync();

            Assert.AreEqual(1, enviados.Count, "Tras el No no se reenvía");
            Assert.AreEqual(930001, vm.pedido.numero);
            Assert.AreEqual("lo tecleado", vm.pedido.Model.comentarios);
            Assert.AreEqual(1, vm.pedido.Model.Lineas.Count);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowNotification(A<string>._, A<string>._)).MustNotHaveHappened();
            Assert.IsNull(vm.pedido.Model.AvisaRestoAlContado);
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado);
        }

        [TestMethod]
        public async Task Modificar_NoConfirmable_SeEnsenaComoUnErrorNormal()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._))
                .ThrowsAsync(PedidoVentaService.InterpretarRespuestaError(Respuesta409(false)));
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(MENSAJE_API)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Modificar_RepetidosYRestoALaVez_DosPreguntasYUnSoloGuardado()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            int guardados = 0;
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                if (p.AvisaRepetidos == true && p.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("repetidos", true, null);
                }
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                guardados++;
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            var preguntas = new List<string>();
            IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowConfirmationAsync(A<string>._, A<string>._))
                .ReturnsLazily((string titulo, string mensaje) => { preguntas.Add(titulo); return Task.FromResult(true); });
            DetallePedidoViewModel vm = Vm(servicio, dialogos);

            await vm.ModificarPedidoAsync();

            CollectionAssert.AreEqual(new List<string> { ProductosRepetidosException.TITULO, RestoAlContadoException.TITULO }, preguntas);
            Assert.AreEqual(1, guardados);
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).MustHaveHappened(3, Times.Exactly);
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado);
        }

        [TestMethod]
        public async Task GuardarConAvisos_RestoYLuegoRepetidosYFechaLejana_NoPierdeNingunaConfirmacion()
        {
            PedidoVentaDTO pedido = Pedido();
            var preguntas = new List<string>();
            int llamadas = 0;

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                llamadas++;
                Assert.AreEqual(true, pedido.AvisaRestoAlContado, "Siempre avisa del resto al contado");
                if (pedido.AceptaRestoAlContado != true)
                {
                    throw new RestoAlContadoException("resto", true);
                }
                if (pedido.ConfirmarRepetidos != true)
                {
                    throw new ProductosRepetidosException("repetidos", true, null);
                }
                if (pedido.ConfirmarFechaEntregaLejana != true)
                {
                    throw new FechaEntregaLejanaException("¿Fecha correcta?");
                }
                return Task.FromResult(1);
            }, (t, m) => { preguntas.Add(t); return Task.FromResult(true); });

            CollectionAssert.AreEqual(new List<string> { RestoAlContadoException.TITULO, ProductosRepetidosException.TITULO, FechaEntregaLejanaException.TITULO }, preguntas);
            Assert.AreEqual(4, llamadas);
            Assert.IsNull(pedido.AvisaRestoAlContado);
        }

        [TestMethod]
        public async Task GuardarConAvisos_UnGuardadoNuevoNoArrastraLaAceptacion_YElReintentoLaConserva()
        {
            PedidoVentaDTO pedido = Pedido();
            pedido.AceptaRestoAlContado = true; // de un guardado anterior
            bool? enviado = false;

            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                enviado = pedido.AceptaRestoAlContado;
                return Task.FromResult(1);
            }, (t, m) => throw new AssertFailedException("No hay nada que preguntar"));
            Assert.IsNull(enviado, "Un guardado nuevo vuelve a preguntar");

            pedido.AceptaRestoAlContado = true; // aceptado en el primer intento de ESTE guardado
            await GuardadoPedidoConAvisos.GuardarPreguntando(pedido, () =>
            {
                enviado = pedido.AceptaRestoAlContado;
                return Task.FromResult(1);
            }, (t, m) => throw new AssertFailedException("No hay nada que preguntar"), conservarConfirmaciones: true);
            Assert.AreEqual(true, enviado, "El reintento del mismo guardado (modificarlo de todos modos) no vuelve a preguntar");
        }

        [TestMethod]
        public async Task Modificar_AceptaYLuegoModificaDeTodosModos_NoVuelveAPreguntar()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.modificarPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                if (!p.CreadoSinPasarValidacion)
                {
                    throw new System.ComponentModel.DataAnnotations.ValidationException("No se permite el descuento.");
                }
                return Task.FromResult(new List<AvisoPedidoModel>());
            });
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, configuracion: configuracion);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowConfirmationAsync("Pedido no válido", A<string>._)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true), (true, true) }, enviados);
            A.CallTo(() => dialogos.ShowNotification("Pedido Modificado", A<string>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado);
        }

        // ---------- El detalle: crear ----------

        [TestMethod]
        public async Task Crear_SiempreAvisa_SiDiceQueSi_CreaUnaSolaVez()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = CrearConResto(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, 0);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, MENSAJE_API)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true) }, enviados);
            Assert.AreEqual(930002, vm.pedido.numero);
            Assert.IsNull(vm.pedido.Model.AvisaRestoAlContado);
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado);
        }

        [TestMethod]
        public async Task Crear_SiDiceQueNo_NoCrea_YSigueEnPantalla()
        {
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = CrearConResto(servicio);
            IServicioDialogos dialogos = DialogoQueResponde(false);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, 0);

            await vm.ModificarPedidoAsync();

            Assert.AreEqual(1, enviados.Count);
            Assert.AreEqual(0, vm.pedido.numero, "Sigue sin crear, con lo tecleado");
            Assert.AreEqual(1, vm.pedido.Model.Lineas.Count);
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.IsNull(vm.pedido.Model.AceptaRestoAlContado);
        }

        [TestMethod]
        public async Task Crear_AceptaYLuegoCreaDeTodosModos_NoVuelveAPreguntar()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            IPedidoVentaService servicio = A.Fake<IPedidoVentaService>();
            var enviados = new List<(bool?, bool?)>();
            A.CallTo(() => servicio.CrearPedido(A<PedidoVentaDTO>._)).ReturnsLazily((PedidoVentaDTO p) =>
            {
                enviados.Add((p.AvisaRestoAlContado, p.AceptaRestoAlContado));
                if (p.AvisaRestoAlContado == true && p.AceptaRestoAlContado != true)
                {
                    throw PedidoVentaService.InterpretarRespuestaError(Respuesta409());
                }
                if (!p.CreadoSinPasarValidacion)
                {
                    throw new System.ComponentModel.DataAnnotations.ValidationException("No se permite el descuento.");
                }
                return Task.FromResult(930002);
            });
            IServicioDialogos dialogos = DialogoQueResponde(true);
            DetallePedidoViewModel vm = Vm(servicio, dialogos, 0, configuracion);

            await vm.ModificarPedidoAsync();

            A.CallTo(() => dialogos.ShowConfirmationAsync(RestoAlContadoException.TITULO, A<string>._)).MustHaveHappenedOnceExactly();
            CollectionAssert.AreEqual(new List<(bool?, bool?)> { (true, null), (true, true), (true, true) }, enviados);
            Assert.AreEqual(930002, vm.pedido.numero);
        }

        // ---------- Facturar rutas: los avisos de cada factura (el texto del resto al contado viene en Avisos) ----------

        [TestMethod]
        public void FacturarRutas_TextoAvisosFacturas_UnoPorFacturaConSuPedido()
        {
            var response = new FacturarRutasResponseDTO();
            response.Facturas.Add(new FacturaCreadaDTO { NumeroFactura = "NV26/001234 ", NumeroPedido = 930001, Avisos = new List<string> { "Se ha facturado al contado el resto.", " " } });
            response.Facturas.Add(new FacturaCreadaDTO { NumeroFactura = "NV26/001235", NumeroPedido = 930002 });

            string texto = FacturarRutasPopupViewModel.TextoAvisosFacturas(response);

            Assert.AreEqual("Factura NV26/001234 (pedido 930001): Se ha facturado al contado el resto.", texto);
        }

        [TestMethod]
        public void FacturarRutas_TextoAvisosFacturas_SinAvisos_Nothing()
        {
            var response = new FacturarRutasResponseDTO();
            response.Facturas.Add(new FacturaCreadaDTO { NumeroFactura = "NV26/001235", NumeroPedido = 930002 });

            Assert.IsNull(FacturarRutasPopupViewModel.TextoAvisosFacturas(response));
            Assert.IsNull(FacturarRutasPopupViewModel.TextoAvisosFacturas(null));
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
        public async Task Servicio_Put409_LlegaComoRestoAlContado()
        {
            var handler = new RespuestaFija(HttpStatusCode.Conflict, Respuesta409());
            PedidoVentaDTO pedido = Pedido();
            pedido.AvisaRestoAlContado = true;

            var ex = await Assert.ThrowsExceptionAsync<RestoAlContadoException>(() => Servicio(handler).modificarPedido(pedido));

            Assert.IsTrue(ex.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, ex.Message);
            StringAssert.Contains(handler.CuerpoPeticion, "\"AvisaRestoAlContado\":true");
        }

        [TestMethod]
        public async Task Servicio_Post409_LlegaComoRestoAlContado()
        {
            var handler = new RespuestaFija(HttpStatusCode.Conflict, Respuesta409());
            PedidoVentaDTO pedido = Pedido(0);
            pedido.AvisaRestoAlContado = true;

            var ex = await Assert.ThrowsExceptionAsync<RestoAlContadoException>(() => Servicio(handler).CrearPedido(pedido));

            Assert.IsTrue(ex.PuedeConfirmar);
            Assert.AreEqual(MENSAJE_API, ex.Message);
            StringAssert.Contains(handler.CuerpoPeticion, "\"AvisaRestoAlContado\":true");
        }
    }
}

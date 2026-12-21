using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Carlos 21/12/26: «Pasar al extracto» un prepago sin facturar desde la pestaña Pago del detalle del pedido. Ensayo, confirmación con
    /// lo que va a pasar («Cancelar» por defecto), real y recarga del pedido; errores de la API tal cual.
    /// </summary>
    [TestClass]
    public class PrepagoAlExtractoDetalleTests
    {
        private const int NUMERO = 930634;

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = NUMERO,
            cliente = "15191",
            contacto = "0",
            iva = "G21",
            Lineas = new List<LineaPedidoVentaDTO> { new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 1, almacen = "ALG", tipoLinea = 1, estado = -1 } }
        };

        private static PrepagoDTO Prepago(bool puede = true) => new PrepagoDTO
        {
            Id = 118000, Importe = 120.50M, CuentaContable = "57200013", ConceptoAdicional = "Transferencia", Pedido = NUMERO, PuedePasarAlExtracto = puede
        };

        private static ResultadoPrepagoAlExtracto Ensayo() => new ResultadoPrepagoAlExtracto
        {
            Ensayo = true,
            Importe = 120.50M,
            Mensaje = "Se contabilizará un cobro de 120,50 € del cliente 15191/0 contra la cuenta 57200013 (Banco) con fecha 15/11/2026 y se quitará el prepago del pedido 930634. El cobro queda reservado a este pedido.",
            Avisos = new List<string> { "El prepago no tiene fecha de cobro: se contabiliza con la de hoy." }
        };

        private class Montaje
        {
            public DetallePedidoViewModel Vm;
            public IServicioPrepagoAlExtracto Servicio;
            public IServicioDialogos Dialogos;
            public List<ParametrosDialogo> Confirmaciones = new List<ParametrosDialogo>();
            public int Recargas;
        }

        private static Montaje Vm(bool respuestaConfirmacion)
        {
            var m = new Montaje();
            m.Servicio = A.Fake<IServicioPrepagoAlExtracto>();
            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, true)).Returns(Task.FromResult(Ensayo()));
            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, false))
                .Returns(Task.FromResult(new ResultadoPrepagoAlExtracto { Asiento = 1215099, Mensaje = "Cobro de 120,50 € contabilizado (asiento 1215099)." }));
            m.Dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => m.Dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo p, Action<ResultadoDialogo> cb) =>
                {
                    m.Confirmaciones.Add(p);
                    cb(new ResultadoDialogo(respuestaConfirmacion ? ResultadoBoton.OK : ResultadoBoton.Cancel));
                });
            m.Vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                m.Dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            m.Vm.ServicioPrepagoAlExtracto = m.Servicio;
            m.Vm.RecargarTrasPrepagoAlExtracto = () => { m.Recargas++; return Task.CompletedTask; };
            m.Vm.pedido = new PedidoVentaWrapper(Pedido());
            return m;
        }

        [TestMethod]
        public async Task Confirma_LoHaceDeVerdadYRecarga()
        {
            Montaje m = Vm(respuestaConfirmacion: true);

            await m.Vm.PasarPrepagoAlExtractoAsync(Prepago());

            Assert.AreEqual(1, m.Confirmaciones.Count);
            string mensaje = m.Confirmaciones[0].GetValue<string>("message");
            StringAssert.Contains(mensaje, "120,50 €");
            StringAssert.Contains(mensaje, "El cobro queda reservado a este pedido.");
            StringAssert.Contains(mensaje, "ATENCIÓN: El prepago no tiene fecha de cobro");
            Assert.AreEqual(true, m.Confirmaciones[0].GetValue<bool>(ConfirmationDialogViewModel.PARAMETRO_POR_DEFECTO_NO), "«Cancelar» por defecto");
            A.CallTo(() => m.Servicio.PasarAlExtracto(118000, false)).MustHaveHappenedOnceExactly();
            A.CallTo(() => m.Dialogos.ShowNotification(DetallePedidoViewModel.TITULO_PREPAGO_AL_EXTRACTO, "Cobro de 120,50 € contabilizado (asiento 1215099).")).MustHaveHappened();
            Assert.AreEqual(1, m.Recargas);
        }

        [TestMethod]
        public async Task Cancela_NoHaceNada()
        {
            Montaje m = Vm(respuestaConfirmacion: false);

            await m.Vm.PasarPrepagoAlExtractoAsync(Prepago());

            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, false)).MustNotHaveHappened();
            Assert.AreEqual(0, m.Recargas);
        }

        [TestMethod]
        public async Task SinPermiso_NiSiquieraElEnsayo()
        {
            Montaje m = Vm(respuestaConfirmacion: true);

            await m.Vm.PasarPrepagoAlExtractoAsync(Prepago(puede: false));

            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, A<bool>._)).MustNotHaveHappened();
            Assert.IsFalse(m.Vm.PasarPrepagoAlExtractoCommand.CanExecute(Prepago(puede: false)));
            Assert.IsTrue(m.Vm.PasarPrepagoAlExtractoCommand.CanExecute(Prepago()));
            Assert.IsFalse(m.Vm.PasarPrepagoAlExtractoCommand.CanExecute(new object()), "la fila de «nuevo» de la rejilla no rompe");
        }

        [TestMethod]
        public async Task ElEnsayoFalla_ElTextoDeLaApiTalCualYSinPreguntar()
        {
            Montaje m = Vm(respuestaConfirmacion: true);
            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, true))
                .ThrowsAsync(new InvalidOperationException("El prepago 118000 ya está facturado (factura NV2600001): su cobro ya está contabilizado."));

            await m.Vm.PasarPrepagoAlExtractoAsync(Prepago());

            A.CallTo(() => m.Dialogos.ShowError("El prepago 118000 ya está facturado (factura NV2600001): su cobro ya está contabilizado.")).MustHaveHappened();
            Assert.AreEqual(0, m.Confirmaciones.Count);
        }

        [TestMethod]
        public async Task ElRealFalla_ElTextoDeLaApiTalCualYSinRecargar()
        {
            Montaje m = Vm(respuestaConfirmacion: true);
            A.CallTo(() => m.Servicio.PasarAlExtracto(A<int>._, false)).ThrowsAsync(new InvalidOperationException("No se ha podido pasar el prepago al extracto."));

            await m.Vm.PasarPrepagoAlExtractoAsync(Prepago());

            A.CallTo(() => m.Dialogos.ShowError("No se ha podido pasar el prepago al extracto.")).MustHaveHappened();
            Assert.AreEqual(0, m.Recargas);
        }

        [TestMethod]
        public void PrepagoDTO_LeeIdYPuedePasarDeLaApi()
        {
            PrepagoDTO p = JsonConvert.DeserializeObject<PrepagoDTO>("{\"Id\":118000,\"Importe\":10.5,\"PuedePasarAlExtracto\":true}");
            Assert.AreEqual(118000, p.Id);
            Assert.IsTrue(p.PuedePasarAlExtracto);
            PrepagoDTO viejo = JsonConvert.DeserializeObject<PrepagoDTO>("{\"Importe\":10.5}");
            Assert.IsNull(viejo.Id);
            Assert.IsFalse(viejo.PuedePasarAlExtracto);
        }

        private class Respuesta : HttpMessageHandler
        {
            private readonly HttpStatusCode _codigo;
            private readonly string _cuerpo;
            public string Url { get; private set; }
            public string Cuerpo { get; private set; }

            public Respuesta(HttpStatusCode codigo, string cuerpo)
            {
                _codigo = codigo;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Url = request.RequestUri.ToString();
                Cuerpo = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(_codigo) { Content = new StringContent(_cuerpo) };
            }
        }

        private static ServicioPrepagoAlExtracto Servicio(Respuesta handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            return new ServicioPrepagoAlExtracto(factory);
        }

        [TestMethod]
        public async Task Servicio_LlamaAlEndpointConEnsayo_YLeeLaRespuesta()
        {
            var handler = new Respuesta(HttpStatusCode.OK, "{\"Ensayo\":true,\"Importe\":120.5,\"Mensaje\":\"Se contabilizará…\",\"Avisos\":[]}");

            ResultadoPrepagoAlExtracto r = await Servicio(handler).PasarAlExtracto(118000, true);

            StringAssert.EndsWith(handler.Url, "Prepagos/118000/PasarAlExtracto");
            Assert.AreEqual("{\"Ensayo\":true}", handler.Cuerpo);
            Assert.AreEqual(120.5M, r.Importe);
        }

        [TestMethod]
        public async Task Servicio_409_ElMensajeTalCual()
        {
            var handler = new Respuesta(HttpStatusCode.Conflict, "{\"codigo\":\"PREPAGO_FACTURADO\",\"mensaje\":\"Ya está facturado.\",\"Message\":\"Ya está facturado.\"}");

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Servicio(handler).PasarAlExtracto(118000, false));

            Assert.AreEqual("Ya está facturado.", ex.Message);
        }
    }
}

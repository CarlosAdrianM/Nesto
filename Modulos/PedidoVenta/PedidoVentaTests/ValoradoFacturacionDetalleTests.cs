using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Models;
using Nesto.Modulos.PedidoVenta;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoVentaTests
{
    /// <summary>
    /// Incidencia 1534 (Carlos 01/12/26): «Enviar valorado al correo de facturación» desde el detalle del pedido. Ensayo, confirmación
    /// que dice a quién (y el aviso si la ficha es «sin valorar»; «Cancelar» por defecto) y envío con Confirmado = true.
    /// </summary>
    [TestClass]
    public class ValoradoFacturacionDetalleTests
    {
        private const int NUMERO = 929498;

        private static PedidoVentaDTO Pedido() => new PedidoVentaDTO
        {
            empresa = "1",
            numero = NUMERO,
            cliente = "15191",
            contacto = "0",
            iva = "G21",
            Lineas = new List<LineaPedidoVentaDTO> { new LineaPedidoVentaDTO { id = 1, Producto = "38093", Cantidad = 1, almacen = "ALG", tipoLinea = 1, estado = -1 } }
        };

        private static ResultadoValoradoFacturacion Ensayo(bool sePuede = true, bool sinValorar = true) => new ResultadoValoradoFacturacion
        {
            SePuede = sePuede,
            Motivo = sePuede ? null : "El cliente no tiene ninguna persona de contacto con el cargo de factura por correo.",
            AlbaranValorado = !sinValorar,
            NecesitaConfirmacion = sinValorar,
            Destinatarios = new List<string> { "facturas@cliente.es" },
            NombreContacto = "Centro Belleza",
            Aviso = sinValorar ? "La ficha de este cliente dice «sin valorar»: sus empleados no deben ver precios." : null
        };

        private static (DetallePedidoViewModel vm, IServicioValoradoFacturacion servicio, IServicioDialogos dialogos, List<ParametrosDialogo> confirmaciones)
            Vm(ResultadoValoradoFacturacion ensayo, bool respuestaConfirmacion)
        {
            var servicio = A.Fake<IServicioValoradoFacturacion>();
            A.CallTo(() => servicio.EnviarValoradoAFacturacion(A<string>._, A<int>._, true, A<bool>._)).Returns(Task.FromResult(ensayo));
            A.CallTo(() => servicio.EnviarValoradoAFacturacion(A<string>._, A<int>._, false, A<bool>._))
                .Returns(Task.FromResult(new ResultadoValoradoFacturacion { Enviado = true, Mensaje = "Pedido enviado a facturas@cliente.es." }));
            var dialogos = A.Fake<IServicioDialogos>();
            var confirmaciones = new List<ParametrosDialogo>();
            A.CallTo(() => dialogos.ShowDialog(A<string>._, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string nombre, ParametrosDialogo p, Action<ResultadoDialogo> cb) =>
                {
                    confirmaciones.Add(p);
                    cb(new ResultadoDialogo(respuestaConfirmacion ? ResultadoBoton.OK : ResultadoBoton.Cancel));
                });
            var vm = new DetallePedidoViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), A.Fake<IPedidoVentaService>(), new WeakReferenceMessenger(),
                dialogos, A.Fake<IAbridorPedidos>(), A.Fake<IServicioAutenticacion>());
            vm.ServicioValoradoFacturacion = servicio;
            vm.pedido = new PedidoVentaWrapper(Pedido());
            return (vm, servicio, dialogos, confirmaciones);
        }

        [TestMethod]
        public async Task SinValorar_ConfirmaConElAvisoYAQuien_YEnviaConfirmado()
        {
            var (vm, servicio, dialogos, confirmaciones) = Vm(Ensayo(), respuestaConfirmacion: true);

            await vm.EnviarValoradoAFacturacionAsync();

            Assert.AreEqual(1, confirmaciones.Count);
            string mensaje = confirmaciones[0].GetValue<string>("message");
            StringAssert.Contains(mensaje, "facturas@cliente.es");
            StringAssert.Contains(mensaje, "Centro Belleza");
            StringAssert.Contains(mensaje, "ATENCIÓN: La ficha de este cliente dice «sin valorar»");
            Assert.AreEqual(true, confirmaciones[0].GetValue<bool>(ConfirmationDialogViewModel.PARAMETRO_POR_DEFECTO_NO), "«Cancelar» por defecto");
            Assert.AreEqual("Enviar", confirmaciones[0].GetValue<string>(ConfirmationDialogViewModel.PARAMETRO_TEXTO_SI));
            A.CallTo(() => servicio.EnviarValoradoAFacturacion("1", NUMERO, false, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowNotification(DetallePedidoViewModel.TITULO_VALORADO_FACTURACION, "Pedido enviado a facturas@cliente.es.")).MustHaveHappened();
        }

        [TestMethod]
        public async Task FichaValorada_SinAviso()
        {
            var (vm, _, _, confirmaciones) = Vm(Ensayo(sinValorar: false), respuestaConfirmacion: false);

            await vm.EnviarValoradoAFacturacionAsync();

            Assert.IsFalse(confirmaciones[0].GetValue<string>("message").Contains("ATENCIÓN"));
        }

        [TestMethod]
        public async Task Cancela_NoEnvia()
        {
            var (vm, servicio, _, _) = Vm(Ensayo(), respuestaConfirmacion: false);

            await vm.EnviarValoradoAFacturacionAsync();

            A.CallTo(() => servicio.EnviarValoradoAFacturacion(A<string>._, A<int>._, false, A<bool>._)).MustNotHaveHappened();
            Assert.IsTrue(vm.EnviarValoradoAFacturacionCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task NoSePuede_ElMotivoYSinPreguntar()
        {
            var (vm, servicio, dialogos, confirmaciones) = Vm(Ensayo(sePuede: false), respuestaConfirmacion: true);

            await vm.EnviarValoradoAFacturacionAsync();

            A.CallTo(() => dialogos.ShowError("El cliente no tiene ninguna persona de contacto con el cargo de factura por correo.")).MustHaveHappened();
            Assert.AreEqual(0, confirmaciones.Count);
            A.CallTo(() => servicio.EnviarValoradoAFacturacion(A<string>._, A<int>._, false, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ElEnvioFalla_ElTextoDeLaApiTalCual()
        {
            var (vm, servicio, dialogos, _) = Vm(Ensayo(), respuestaConfirmacion: true);
            A.CallTo(() => servicio.EnviarValoradoAFacturacion(A<string>._, A<int>._, false, A<bool>._))
                .ThrowsAsync(new InvalidOperationException("El servidor de correo no ha aceptado el envío."));

            await vm.EnviarValoradoAFacturacionAsync();

            A.CallTo(() => dialogos.ShowError("El servidor de correo no ha aceptado el envío.")).MustHaveHappened();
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

        private static ServicioEnvioCorreoDocumentos Servicio(Respuesta handler)
        {
            IClienteApiFactory factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("https://api.nuevavision.es/api/") });
            return new ServicioEnvioCorreoDocumentos(factory);
        }

        [TestMethod]
        public async Task Servicio_LlamaAlEndpointConEnsayoYConfirmado_YLeeLaRespuesta()
        {
            var handler = new Respuesta(HttpStatusCode.OK, "{\"SePuede\":true,\"NecesitaConfirmacion\":true,\"Destinatarios\":[\"facturas@cliente.es\"],\"Aviso\":\"Sin valorar.\"}");

            ResultadoValoradoFacturacion r = await Servicio(handler).EnviarValoradoAFacturacion("1", NUMERO, true, false);

            StringAssert.EndsWith(handler.Url, "PedidosVenta/1/929498/EnviarValoradoAFacturacion");
            Assert.AreEqual("{\"Ensayo\":true,\"Confirmado\":false}", handler.Cuerpo);
            Assert.IsTrue(r.NecesitaConfirmacion);
            Assert.AreEqual("Sin valorar.", r.Aviso);
        }

        [TestMethod]
        public async Task Servicio_409SinConfirmar_ElAvisoTalCual()
        {
            var handler = new Respuesta(HttpStatusCode.Conflict, "\"La ficha de este cliente dice «sin valorar».\"");

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Servicio(handler).EnviarValoradoAFacturacion("1", NUMERO, false, false));

            Assert.AreEqual("La ficha de este cliente dice «sin valorar».", ex.Message);
        }
    }
}

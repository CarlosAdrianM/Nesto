using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.Cliente;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>
    /// 17/12/26: «Pedir autorización» también de CAMBIOS en un pedido que ya existe (detalle, «Modificar con plantilla» y ampliar) y,
    /// en la ventana de Autorizaciones, qué cambia y «Autorizar y aplicar los cambios».
    /// </summary>
    [TestClass]
    public class AutorizacionesPedidoModificacionTests
    {
        private const int NUMERO = 931542;
        private readonly IServicioAutorizacionesPedido servicio = A.Fake<IServicioAutorizacionesPedido>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly IAbridorPedidos abridor = A.Fake<IAbridorPedidos>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly List<string> errores = new();
        private ParametrosDialogo aviso;

        [TestInitialize]
        public void Preparar()
        {
            A.CallTo(() => dialogos.ShowError(A<string>._)).Invokes((string m) => errores.Add(m));
            A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string _, ParametrosDialogo p, Action<ResultadoDialogo> cb) => { aviso = p; cb(new ResultadoDialogo(ResultadoBoton.OK)); });
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("Lo hablé con Carlos");
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Carlos");
            A.CallTo(() => configuracion.UsuarioSinDominio).Returns("Carlos");
        }

        private static PedidoVentaDTO Pedido(int numero = NUMERO)
        {
            var pedido = new PedidoVentaDTO { empresa = "1", numero = numero, cliente = "15191", contacto = "0", Version = "0123456789abcdef0123456789abcdef" };
            pedido.Lineas.Add(new LineaPedidoVentaDTO { id = 1, Producto = "45929", texto = "CREMA", Cantidad = 6, PrecioUnitario = 10m, DescuentoLinea = 0.3m });
            return pedido;
        }

        // ---------- pedirla ----------

        [TestMethod]
        public void Explicacion_ConPedido_DiceQueSeAplicaranLosCambios_YSinElLaDeSiempre()
        {
            StringAssert.Contains(SolicitudAutorizacionPedido.Explicacion(NUMERO), $"se aplicarán al pedido {NUMERO}");
            StringAssert.Contains(SolicitudAutorizacionPedido.Explicacion(NUMERO), "el pedido sigue como estaba");
            Assert.AreEqual(SolicitudAutorizacionPedido.EXPLICACION, SolicitudAutorizacionPedido.Explicacion(null));
            Assert.AreEqual(NUMERO, SolicitudAutorizacionPedido.PedidoQueCambia(Pedido(), null));
            Assert.AreEqual(77, SolicitudAutorizacionPedido.PedidoQueCambia(Pedido(0), 77));
            Assert.IsNull(SolicitudAutorizacionPedido.PedidoQueCambia(Pedido(0), null));
        }

        [TestMethod]
        public async Task Modificar_MandaElPedidoConSuNumeroYSuVersion_TalCual()
        {
            PedidoVentaDTO pedido = Pedido();
            A.CallTo(() => servicio.Pedir(pedido, A<string>._)).Returns(new AutorizacionPedidoModel { Id = 8, PedidoExistente = NUMERO, Destinatarios = new List<string> { "Alfredo" } });

            ResultadoOfrecerAutorizacion r = await new SolicitudAutorizacionPedido(servicio, dialogos).OfrecerAsync(pedido, "No se encuentra autorizado el descuento del 30 %");

            Assert.AreEqual(ResultadoOfrecerAutorizacion.Pedida, r);
            StringAssert.Contains(aviso.GetValue<string>("message"), $"se aplicarán al pedido {NUMERO}");
            A.CallTo(() => servicio.Pedir(pedido, "Lo hablé con Carlos")).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Pedir(A<PedidoVentaDTO>._, A<string>._, A<int?>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Ampliar_MandaLoAnadidoConAmpliarPedido()
        {
            PedidoVentaDTO ampliacion = Pedido(0);
            A.CallTo(() => servicio.Pedir(ampliacion, A<string>._, NUMERO)).Returns(new AutorizacionPedidoModel { Id = 9 });

            ResultadoOfrecerAutorizacion r = await new SolicitudAutorizacionPedido(servicio, dialogos).OfrecerAsync(ampliacion, "No pasa", NUMERO);

            Assert.AreEqual(ResultadoOfrecerAutorizacion.Pedida, r);
            StringAssert.Contains(aviso.GetValue<string>("message"), $"se aplicarán al pedido {NUMERO}");
            A.CallTo(() => servicio.Pedir(ampliacion, "Lo hablé con Carlos", NUMERO)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Pedir_ElPedidoHaCambiado_EnsenaElMensajeDeLaApi()
        {
            string mensaje = $"El pedido {NUMERO} ha cambiado desde que lo abrió: vuelva a cargarlo antes de pedir la autorización.";
            A.CallTo(() => servicio.Pedir(A<PedidoVentaDTO>._, A<string>._))
                .ThrowsAsync(ErroresApiReparto.Excepcion(409, "{\"Message\":\"" + mensaje + "\",\"Codigo\":\"AUTORIZACION_PEDIDO_CAMBIADO\"}", null));

            ResultadoOfrecerAutorizacion r = await new SolicitudAutorizacionPedido(servicio, dialogos).OfrecerAsync(Pedido(), "No pasa");

            Assert.AreEqual(ResultadoOfrecerAutorizacion.Error, r);
            Assert.AreEqual(mensaje, errores.Single());
        }

        [TestMethod]
        public void Cuerpos_AmpliarPedidoYConfirmarModificacion_SoloConValor()
        {
            JObject conAmpliar = JObject.Parse(ServicioAutorizacionesPedido.CuerpoPedir(Pedido(0), null, NUMERO));
            Assert.AreEqual(NUMERO, (int)conAmpliar["AmpliarPedido"]);
            Assert.IsNull(JObject.Parse(ServicioAutorizacionesPedido.CuerpoPedir(Pedido(), null))["AmpliarPedido"]);
            Assert.AreEqual("{\"Comentario\":\"Vale\",\"ConfirmarModificacion\":true}", ServicioAutorizacionesPedido.CuerpoAutorizar("Vale", false, true));
            Assert.AreEqual("{\"Comentario\":\"Vale\"}", ServicioAutorizacionesPedido.CuerpoAutorizar("Vale", false));
            Assert.AreEqual("{\"Comentario\":null,\"ConfirmarDuplicada\":true}", ServicioAutorizacionesPedido.CuerpoAutorizar(" ", true));
        }

        // ---------- la ventana ----------

        private static AutorizacionPedidoModel Solicitud(int id = 12) => new()
        {
            Id = id,
            Estado = "Pendiente",
            Empresa = "1",
            Cliente = "15191",
            Contacto = "0",
            NombreCliente = "EL EDÉN",
            Solicitante = "NUEVAVISION\\Laura",
            NombreSolicitante = "Laura Villacieros",
            FechaSolicitud = new DateTime(2026, 12, 17, 10, 5, 0),
            Importe = 50m,
            PedidoExistente = NUMERO,
            TextoPedidoExistente = $"Cambios en el pedido {NUMERO}",
            Motivos = new List<string> { "No se encuentra autorizado el descuento del 30 %" }
        };

        private AutorizacionesPedidoViewModel Crear()
        {
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            A.CallTo(() => servicio.Leer(true, false)).Returns(new List<AutorizacionPedidoModel> { Solicitud() });
            return new AutorizacionesPedidoViewModel(servicio, dialogos, abridor, configuracion);
        }

        [TestMethod]
        public async Task Lista_DiceQueSonCambiosEnElPedido_YElBotonLoDice()
        {
            var vm = Crear();
            await vm.CargarAsync();
            vm.Seleccionada = vm.Solicitudes.Single();

            Assert.AreEqual($"Cambios en el pedido {NUMERO}", vm.Seleccionada.TextoQue);
            Assert.AreEqual(AutorizacionesPedidoViewModel.TITULO_AUTORIZAR_CAMBIOS, vm.TextoBotonAutorizar);
            Assert.AreEqual("Pedido nuevo", new FilaAutorizacionPedido(new AutorizacionPedidoModel { Estado = "Pendiente" }).TextoQue);
        }

        [TestMethod]
        public async Task Detalle_QueCambiaYSiYaNoSePuedeAplicar()
        {
            AutorizacionPedidoModel detalle = Solicitud();
            detalle.Pedido = Pedido();
            detalle.Cambios = new CambiosPedidoModel
            {
                Resumen = "1 línea cambiada.",
                Cambiadas = new List<LineaCambioPedidoModel> { new() { Tipo = "Cambiada", NumeroOrden = 1, Producto = "45929", Texto = "Descuento 10 % → 30 %" } }
            };
            detalle.TextoNoAplicable = $"El pedido {NUMERO} ha cambiado desde que se pidió: pida que lo vuelva a solicitar.";
            A.CallTo(() => servicio.LeerUna(12)).Returns(detalle);
            var vm = Crear();
            await vm.CargarAsync();

            vm.Seleccionada = vm.Solicitudes.Single();
            await Task.Yield();

            Assert.AreEqual("Descuento 10 % → 30 %", vm.Cambios.Single().Texto);
            Assert.AreEqual($"Cambios en el pedido {NUMERO}: 1 línea cambiada.", vm.ResumenCambios);
            Assert.IsTrue(vm.HayTextoNoAplicable);
            Assert.AreEqual(1, vm.Lineas.Count, "y el pedido entero tal como quedaría");
        }

        [TestMethod]
        public async Task Autorizar_MandaConfirmarModificacion_YOfreceAbrirElPedido()
        {
            A.CallTo(() => servicio.Autorizar(12, "Vale", false, true)).Returns(new ResultadoAutorizarPedido { Id = 12, Estado = "Autorizada", Pedido = NUMERO, EraModificacion = true });
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("Vale");
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains($"los cambios ya están en el pedido {NUMERO}"))).Returns(true);
            var vm = Crear();
            await vm.CargarAsync();
            vm.Seleccionada = vm.Solicitudes.Single();

            await vm.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Autorizar(12, "Vale", false, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Autorizar(A<int>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => abridor.Abrir("1", NUMERO)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Sugerencia1775_Detalle_ElPedidoHaCambiadoPeroSePuedeAutorizar()
        {
            const string TEXTO = "El pedido ha cambiado desde que se pidió (Cabecera: modo de servicio), pero no afecta a lo solicitado: se puede autorizar.";
            AutorizacionPedidoModel detalle = Solicitud();
            detalle.Pedido = Pedido();
            detalle.TextoFusion = TEXTO;
            A.CallTo(() => servicio.LeerUna(12)).Returns(detalle);
            var vm = Crear();
            await vm.CargarAsync();

            vm.Seleccionada = vm.Solicitudes.Single();
            await Task.Yield();

            Assert.AreEqual(TEXTO, vm.TextoFusion);
            Assert.IsTrue(vm.HayTextoFusion);
            Assert.IsFalse(vm.HayTextoNoAplicable);

            vm.Seleccionada = null;
            Assert.IsFalse(vm.HayTextoFusion);
        }

        [TestMethod]
        public async Task Sugerencia1775_Autorizar_Fusionada_DiceQueHabianCambiadoOtros()
        {
            var resultado = JsonConvert.DeserializeObject<ResultadoAutorizarPedido>("{\"Id\":12,\"Estado\":\"Autorizada\",\"Pedido\":" + NUMERO +
                ",\"EraModificacion\":true,\"Fusionada\":true,\"CambiosDeOtros\":[\"Cabecera: ruta FW → AT\"]}");
            A.CallTo(() => servicio.Autorizar(12, "", false, true)).Returns(resultado);
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("");
            var vm = Crear();
            await vm.CargarAsync();
            vm.Seleccionada = vm.Solicitudes.Single();

            await vm.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => dialogos.ShowConfirmationAnswer(AutorizacionesPedidoViewModel.TITULO_AUTORIZAR_CAMBIOS,
                "Autorizado. El pedido había cambiado desde que se pidió (Cabecera: ruta FW → AT); se han aplicado los cambios solicitados sobre el pedido actual. ¿Desea abrirlo?"))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual("Autorizado. El pedido había cambiado desde que se pidió; se han aplicado los cambios solicitados sobre el pedido actual.",
                AutorizacionesPedidoViewModel.TextoFusionada(null));
        }

        [TestMethod]
        public async Task Autorizar_ElPedidoHaCambiado_EnsenaElMensajeYNoAbreNada()
        {
            string mensaje = $"El pedido {NUMERO} ha cambiado desde que se pidió: pida que lo vuelva a solicitar.";
            A.CallTo(() => servicio.Autorizar(12, A<string>._, false, true))
                .ThrowsAsync(ErroresApiReparto.Excepcion(409, "{\"Message\":\"" + mensaje + "\",\"Codigo\":\"AUTORIZACION_PEDIDO_CAMBIADO\"}", null));
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("");
            var vm = Crear();
            await vm.CargarAsync();
            vm.Seleccionada = vm.Solicitudes.Single();

            await vm.AutorizarCommand.ExecuteAsync(null);

            Assert.AreEqual(mensaje, errores.Single());
            A.CallTo(() => abridor.Abrir(A<string>._, A<int>._)).MustNotHaveHappened();
        }
    }
}

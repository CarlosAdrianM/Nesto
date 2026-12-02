using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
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
    /// Incidencia 1556 (02/12/26): una petición de autorización Pendiente que parece la misma que otra ya autorizada. La lista y el
    /// detalle enseñan el aviso de la API; «Autorizar y crear el pedido» pregunta «No autorizar» (por defecto) o «Autorizar de todos
    /// modos» (solo entonces ConfirmarDuplicada = true), también si el aviso llega con el 409 AUTORIZACION_POSIBLE_DUPLICADA; y
    /// «Denegar» trae ya escrito «Duplicada: es el pedido N».
    /// </summary>
    [TestClass]
    public class AutorizacionesPedidoDuplicadaTests
    {
        private const string TEXTO = "Parece la misma petición que la de las 12:51, que ya se autorizó y es el pedido 931878. Si la autoriza, saldrá el pedido dos veces.";

        private readonly IServicioAutorizacionesPedido servicio = A.Fake<IServicioAutorizacionesPedido>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly IAbridorPedidos abridor = A.Fake<IAbridorPedidos>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly List<ParametrosDialogo> preguntas = new();

        [TestInitialize]
        public void Preparar()
        {
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Carlos");
            A.CallTo(() => dialogos.GetText(A<string>._, A<string>._)).Returns("");
        }

        private void ElBotonPulsado(ResultadoBoton boton)
            => A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string _, ParametrosDialogo p, Action<ResultadoDialogo> cb) => { preguntas.Add(p); cb(new ResultadoDialogo(boton)); });

        private static AutorizacionPedidoModel Solicitud(int id, bool duplicada) => new()
        {
            Id = id,
            Estado = "Pendiente",
            Empresa = "1",
            Cliente = "15191",
            Contacto = "0",
            NombreCliente = "EL EDÉN",
            Solicitante = "NUEVAVISION\\Laura",
            FechaSolicitud = new DateTime(2026, 12, 2, 12, 58, 0),
            PosibleDuplicadaDe = duplicada ? new PosibleDuplicadaModel { Id = 7, FechaSolicitud = new DateTime(2026, 12, 2, 12, 51, 0), PedidoCreado = 931878, Importe = 120m } : null,
            TextoPosibleDuplicada = duplicada ? TEXTO : null
        };

        private async Task<AutorizacionesPedidoViewModel> ConLaSolicitud(AutorizacionPedidoModel solicitud)
        {
            A.CallTo(() => servicio.Leer(true, false)).Returns(new List<AutorizacionPedidoModel> { solicitud });
            var vm = new AutorizacionesPedidoViewModel(servicio, dialogos, abridor, configuracion);
            await vm.CargarAsync();
            vm.Seleccionada = vm.Solicitudes.Single();
            return vm;
        }

        [TestMethod]
        public void Modelo_LeeLosCamposNuevosDeLaApi()
        {
            var m = JsonConvert.DeserializeObject<AutorizacionPedidoModel>(
                "{\"Id\":8,\"Estado\":\"Pendiente\",\"PosibleDuplicadaDe\":{\"Id\":7,\"FechaSolicitud\":\"2026-12-02T12:51:00\",\"PedidoCreado\":931878,\"Importe\":120.5}," +
                "\"TextoPosibleDuplicada\":\"" + TEXTO + "\"}");

            Assert.AreEqual(931878, m.PosibleDuplicadaDe.PedidoCreado);
            Assert.AreEqual(TEXTO, m.TextoPosibleDuplicada);
        }

        [TestMethod]
        public void Fila_PosibleDuplicada_TextosDelAviso()
        {
            var fila = new FilaAutorizacionPedido(Solicitud(8, true));

            Assert.IsTrue(fila.EsPosibleDuplicada);
            Assert.AreEqual(TEXTO, fila.TextoPosibleDuplicada);
            Assert.AreEqual("¿Duplicada? Pedido 931878", fila.TextoColumnaDuplicada);
            Assert.AreEqual("Abrir el pedido 931878", fila.TextoAbrirPedidoDuplicado);
            Assert.AreEqual("Duplicada: es el pedido 931878", fila.MotivoDenegarDuplicada);
        }

        [TestMethod]
        public void Fila_SinLosCampos_ComoAntes()
        {
            var fila = new FilaAutorizacionPedido(Solicitud(8, false));

            Assert.IsFalse(fila.EsPosibleDuplicada);
            Assert.IsNull(fila.TextoPosibleDuplicada);
            Assert.IsNull(fila.TextoColumnaDuplicada);
            Assert.IsNull(fila.MotivoDenegarDuplicada);
        }

        [TestMethod]
        public void CuerpoAutorizar_ConfirmarDuplicadaSoloSiSeConfirma()
        {
            JObject normal = JObject.Parse(ServicioAutorizacionesPedido.CuerpoAutorizar(" Vale ", false));
            JObject confirmado = JObject.Parse(ServicioAutorizacionesPedido.CuerpoAutorizar(null, true));

            Assert.AreEqual("Vale", (string)normal["Comentario"]);
            Assert.IsNull(normal["ConfirmarDuplicada"]);
            Assert.AreEqual(true, (bool)confirmado["ConfirmarDuplicada"]);
        }

        [TestMethod]
        public async Task Autorizar_DuplicadaEnLaLista_NoAutorizar_NoLlamaALaApi()
        {
            ElBotonPulsado(ResultadoBoton.Cancel);
            var vm = await ConLaSolicitud(Solicitud(8, true));

            await vm.AutorizarCommand.ExecuteAsync(null);

            ParametrosDialogo pregunta = preguntas.Single();
            Assert.AreEqual(TEXTO, pregunta.GetValue<string>("message"));
            Assert.AreEqual(AutorizacionesPedidoViewModel.TEXTO_AUTORIZAR_DE_TODOS_MODOS, pregunta.GetValue<string>(ConfirmationDialogViewModel.PARAMETRO_TEXTO_SI));
            Assert.AreEqual(AutorizacionesPedidoViewModel.TEXTO_NO_AUTORIZAR, pregunta.GetValue<string>(ConfirmationDialogViewModel.PARAMETRO_TEXTO_NO));
            Assert.IsTrue(pregunta.GetValue<bool>(ConfirmationDialogViewModel.PARAMETRO_POR_DEFECTO_NO), "por defecto, «No autorizar»");
            A.CallTo(() => servicio.Autorizar(A<int>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.Autorizar(A<int>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            Assert.AreEqual(AutorizacionesPedidoViewModel.MENSAJE_NO_AUTORIZADA_DUPLICADA, vm.Mensaje);
        }

        [TestMethod]
        public async Task Autorizar_DuplicadaEnLaLista_DeTodosModos_MandaConfirmarDuplicada()
        {
            ElBotonPulsado(ResultadoBoton.OK);
            A.CallTo(() => servicio.Autorizar(8, A<string>._, true)).Returns(new ResultadoAutorizarPedido { Id = 8, Pedido = 931900 });
            var vm = await ConLaSolicitud(Solicitud(8, true));

            await vm.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Autorizar(8, A<string>._, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Autorizar(A<int>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Autorizar_409PosibleDuplicada_PreguntaConElTextoDeLaApiYReenviaSoloSiSeConfirma()
        {
            ElBotonPulsado(ResultadoBoton.OK);
            A.CallTo(() => servicio.Autorizar(8, A<string>._)).ThrowsAsync(ErroresApiReparto.Excepcion(409,
                "{\"Message\":\"" + TEXTO + "\",\"Codigo\":\"AUTORIZACION_POSIBLE_DUPLICADA\",\"PosibleDuplicadaDe\":{\"Id\":7,\"PedidoCreado\":931878}}", null));
            A.CallTo(() => servicio.Autorizar(8, A<string>._, true)).Returns(new ResultadoAutorizarPedido { Id = 8, Pedido = 931900 });
            var vm = await ConLaSolicitud(Solicitud(8, false));

            await vm.AutorizarCommand.ExecuteAsync(null);

            Assert.AreEqual(TEXTO, preguntas.Single().GetValue<string>("message"));
            A.CallTo(() => servicio.Autorizar(8, A<string>._, true)).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Autorizar_409PosibleDuplicada_NoAutorizar_NoReenviaYLoDice()
        {
            ElBotonPulsado(ResultadoBoton.Cancel);
            A.CallTo(() => servicio.Autorizar(8, A<string>._)).ThrowsAsync(ErroresApiReparto.Excepcion(409,
                "{\"Message\":\"" + TEXTO + "\",\"Codigo\":\"AUTORIZACION_POSIBLE_DUPLICADA\"}", null));
            var vm = await ConLaSolicitud(Solicitud(8, false));

            await vm.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Autorizar(A<int>._, A<string>._, A<bool>._)).MustNotHaveHappened();
            A.CallTo(() => dialogos.ShowError(A<string>._)).MustNotHaveHappened();
            Assert.AreEqual(AutorizacionesPedidoViewModel.MENSAJE_NO_AUTORIZADA_DUPLICADA, vm.Mensaje);
        }

        [TestMethod]
        public async Task Autorizar_SinDuplicada_ComoAntes_SinPregunta()
        {
            A.CallTo(() => servicio.Autorizar(8, A<string>._)).Returns(new ResultadoAutorizarPedido { Id = 8 });
            var vm = await ConLaSolicitud(Solicitud(8, false));

            await vm.AutorizarCommand.ExecuteAsync(null);

            A.CallTo(() => dialogos.ShowDialog(ServicioDialogosBase.ConfirmationDialog, A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.Autorizar(8, A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Denegar_Duplicada_ElMotivoYaVieneEscrito()
        {
            A.CallTo(() => dialogos.GetText(AutorizacionesPedidoViewModel.TITULO_DENEGAR, A<string>._, "Duplicada: es el pedido 931878"))
                .Returns("Duplicada: es el pedido 931878");
            var vm = await ConLaSolicitud(Solicitud(8, true));

            await vm.DenegarCommand.ExecuteAsync(null);

            A.CallTo(() => servicio.Denegar(8, "Duplicada: es el pedido 931878")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task AbrirPedidoDuplicado_AbreElPedidoYaCreado()
        {
            var vm = await ConLaSolicitud(Solicitud(8, true));

            Assert.IsTrue(vm.AbrirPedidoDuplicadoCommand.CanExecute(null));
            vm.AbrirPedidoDuplicadoCommand.Execute(null);

            A.CallTo(() => abridor.Abrir("1", 931878)).MustHaveHappenedOnceExactly();
        }
    }
}

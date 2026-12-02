using ControlesUsuario.Dialogs;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Circuito de devoluciones (NestoAPI, Carlos 02/12/26) en la pestaña Devueltos: el estado del abono en «Qué hacer al llegar» y su
    /// tooltip, lo resuelto según la API y «Cambiar decisión…» (diálogo, datos del reenvío, avisos y 409).
    /// </summary>
    [TestClass]
    public class CambioDecisionEnvioDevueltoTests
    {
        // ------------------------------------------------------------------ el estado del abono

        [TestMethod]
        public void TextoDecision_ConElEstadoDelAbono()
        {
            Assert.AreEqual("Abonar", new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR }.TextoDecision, "la caja aún no ha llegado: como antes");
            Assert.AreEqual("Pendiente de abonar", new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, HaVuelto = true }.TextoDecision);
            Assert.AreEqual("Abonado con RC26/0099, RC26/0100 (parcial)", new EnvioDevueltoModel
            {
                Decision = EnvioDevueltoModel.ABONAR,
                HaVuelto = true,
                AbonoHecho = true,
                AbonoParcial = true,
                FacturasAbono = new List<string> { "RC26/0099 ", "RC26/0100" }
            }.TextoDecision);
            Assert.AreEqual("Abonado", new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, AbonoHecho = true }.TextoDecision);
            Assert.AreEqual("Abonar: no procede", new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, AbonoNoProcede = true }.TextoDecision);
        }

        [TestMethod]
        public void DetalleDecision_QuienApuntoYQuienAbono()
        {
            var devuelto = new EnvioDevueltoModel
            {
                Decision = EnvioDevueltoModel.ABONAR,
                UsuarioDecision = "Aida",
                FechaDecision = new DateTime(2026, 12, 1, 9, 30, 0),
                AbonoHecho = true,
                FacturasAbono = new List<string> { "RC26/0099" },
                UsuarioAbono = "Alfredo",
                FechaAbono = new DateTime(2026, 12, 2, 11, 5, 0),
                MotivoAbono = "Caja aplastada"
            };

            Assert.AreEqual("Decisión apuntada por Aida el 01/12/2026 09:30.\nAbonado con RC26/0099 por Alfredo el 02/12/2026 11:05.\nMotivo: Caja aplastada",
                devuelto.DetalleDecision);
            StringAssert.Contains(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, HaVuelto = true }.DetalleDecision, "todavía no consta el abono");
            StringAssert.Contains(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.ABONAR, AbonoNoProcede = true, MotivoAbono = "Se lo queda" }.DetalleDecision,
                "No procede abonar");
            Assert.IsNull(new EnvioDevueltoModel { Decision = EnvioDevueltoModel.SIN_DECIDIR }.DetalleDecision);
        }

        [TestMethod]
        public void ParaAbonarConLaCajaAqui_SinAbono_SigueALaVistaPorqueLoDiceLaApi()
        {
            // La API (ReglaDevueltoResuelto) ya no lo da por resuelto: Nesto no tiene regla propia, usa Resuelto tal cual.
            EnvioDevueltoModel pendiente = JsonConvert.DeserializeObject<EnvioDevueltoModel>(
                "{\"Numero\":1,\"Decision\":\"Abonar\",\"HaVuelto\":true,\"AbonoHecho\":false,\"Resuelto\":false,\"PuedeCambiarDecision\":false}");
            EnvioDevueltoModel abonado = JsonConvert.DeserializeObject<EnvioDevueltoModel>(
                "{\"Numero\":2,\"Decision\":\"Abonar\",\"HaVuelto\":true,\"AbonoHecho\":true,\"FacturasAbono\":[\"RC26/1\"],\"Resuelto\":true}");

            List<EnvioDevueltoModel> visibles = EnvioDevueltoModel.Visibles(new[] { pendiente, abonado }, false);

            CollectionAssert.AreEqual(new[] { pendiente }, visibles);
            Assert.AreEqual("Pendiente de abonar", pendiente.TextoDecision);
        }

        [TestMethod]
        public void PuedeCambiarDecision_LlegaDeLaApiYSinElCampoEsFalse()
        {
            Assert.IsTrue(JsonConvert.DeserializeObject<EnvioDevueltoModel>("{\"Numero\":1,\"PuedeCambiarDecision\":true}").PuedeCambiarDecision);
            Assert.IsFalse(JsonConvert.DeserializeObject<EnvioDevueltoModel>("{\"Numero\":1}").PuedeCambiarDecision);
        }

        // ------------------------------------------------------------------ el diálogo

        private static CambiarDecisionEnvioDialogViewModel DialogoAbierto(string actual)
        {
            var vm = new CambiarDecisionEnvioDialogViewModel();
            vm.OnDialogOpened(new ParametrosDialogo
            {
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_ENVIO, 251300 },
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION_ACTUAL, actual },
                { CambiarDecisionEnvioDialogViewModel.PARAMETRO_TEXTO_DECISION_ACTUAL, "Abonar" }
            });
            return vm;
        }

        [TestMethod]
        public void Dialogo_LaDecisionQueTieneNoSePuedeElegir_YSinMotivoNoSeAcepta()
        {
            CambiarDecisionEnvioDialogViewModel vm = DialogoAbierto(EnvioDevueltoModel.ABONAR);

            Assert.IsFalse(vm.SePuedeAbonar);
            Assert.IsTrue(vm.SePuedeReenviar);
            Assert.IsTrue(vm.SePuedeDejarSinDecidir);
            Assert.AreEqual("Envío 251300. Ahora: Abonar", vm.Cabecera);
            Assert.IsFalse(vm.AceptarCommand.CanExecute(null));

            vm.EsReenviar = true;
            Assert.IsFalse(vm.AceptarCommand.CanExecute(null), "sin motivo");
            vm.Motivo = "   ";
            Assert.IsFalse(vm.AceptarCommand.CanExecute(null));
            vm.Motivo = "El cliente ha llamado: lo quiere";
            Assert.IsTrue(vm.AceptarCommand.CanExecute(null));
        }

        [TestMethod]
        public void Dialogo_Aceptar_DevuelveLaDecisionDelContratoYElMotivo()
        {
            CambiarDecisionEnvioDialogViewModel vm = DialogoAbierto(EnvioDevueltoModel.REENVIAR);
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;
            vm.EsSinDecidir = true;
            vm.Motivo = "  Pendiente de hablar con el cliente ";

            vm.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
            Assert.AreEqual(EnvioDevueltoModel.SIN_DECIDIR, resultado.Parameters.GetValue<string>(CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION));
            Assert.AreEqual("Pendiente de hablar con el cliente", resultado.Parameters.GetValue<string>(CambiarDecisionEnvioDialogViewModel.PARAMETRO_MOTIVO));
        }

        // ------------------------------------------------------------------ el paso (DecisorEnviosDevueltos.CambiarDecision)

        private IServicioDialogos _dialogos;
        private List<(int Envio, CambiarDecisionEnvioPeticion Peticion)> _llamadas;
        private Func<CambioDecisionEnvioModel> _respuesta;

        [TestInitialize]
        public void Inicializar()
        {
            _dialogos = A.Fake<IServicioDialogos>();
            _llamadas = new List<(int, CambiarDecisionEnvioPeticion)>();
            _respuesta = () => new CambioDecisionEnvioModel { Envio = 251300, Decision = EnvioDevueltoModel.ABONAR, Mensaje = "Cambiado a Abonar." };
        }

        private DecisorEnviosDevueltos Decisor() => new DecisorEnviosDevueltos(
            (n, p) => Task.FromResult<DecisionReenvioModel>(null), n => Task.FromResult<DecisionReenvioModel>(null), _dialogos,
            cambiarDecision: (n, p) => { _llamadas.Add((n, p)); return Task.FromResult(_respuesta()); });

        private static EnvioDevueltoModel Devuelto(string decision = EnvioDevueltoModel.REENVIAR, bool puede = true) => new EnvioDevueltoModel
        {
            Numero = 251300, Pedido = 925137, Decision = decision, EnvioNuevo = 300000, PuedeCambiarDecision = puede,
            Direccion = "Calle Vieja 1", CodPostal = "28001", Poblacion = "Madrid"
        };

        private void ElDialogoDevuelve(string decision, string motivo = "Lo ha dicho el cliente")
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(CambiarDecisionEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                {
                    { CambiarDecisionEnvioDialogViewModel.PARAMETRO_DECISION, decision },
                    { CambiarDecisionEnvioDialogViewModel.PARAMETRO_MOTIVO, motivo }
                })));
        }

        [TestMethod]
        public async Task Cambiar_SiLaApiNoLoDeja_NiSeAbre()
        {
            ResultadoDecisionDevuelto resultado = await Decisor().CambiarDecision(Devuelto(puede: false));

            Assert.AreEqual(ResultadoDecisionDevuelto.SinCambios, resultado);
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cambiar_DeReenviarAAbonar_MandaDecisionYMotivoYEnsenaLosAvisos()
        {
            ElDialogoDevuelve(EnvioDevueltoModel.ABONAR);
            _respuesta = () => new CambioDecisionEnvioModel
            {
                Envio = 251300, DecisionAnterior = "Reenviar", Decision = "Abonar", EnvioAnulado = 300000,
                Mensaje = "Ahora se abonará. El reenvío 300000 se ha anulado.",
                Avisos = new List<string> { "El reenvío añadió portes al pedido 925137: quítelos." }
            };

            ResultadoDecisionDevuelto resultado = await Decisor().CambiarDecision(Devuelto());

            Assert.AreEqual(ResultadoDecisionDevuelto.Decidido, resultado);
            Assert.AreEqual(1, _llamadas.Count);
            Assert.AreEqual(251300, _llamadas[0].Envio);
            Assert.AreEqual("Abonar", _llamadas[0].Peticion.Decision);
            Assert.AreEqual("Lo ha dicho el cliente", _llamadas[0].Peticion.Motivo);
            Assert.IsNull(_llamadas[0].Peticion.Direccion, "sin datos de reenvío");
            A.CallTo(() => _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowNotification(DecisorEnviosDevueltos.TITULO_CAMBIAR_DECISION, A<string>.That.Matches(t =>
                t.Contains("El reenvío 300000 se ha anulado.") && t.Contains("quítelos")))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Cambiar_AVolverAEnviar_PideLosDatosDelReenvioConElDialogoDeSiempre()
        {
            ElDialogoDevuelve(EnvioDevueltoModel.REENVIAR);
            A.CallTo(() => _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
                {
                    { ReenviarEnvioDialogViewModel.PARAMETRO_DIRECCION, "Calle Nueva 7" },
                    { ReenviarEnvioDialogViewModel.PARAMETRO_COD_POSTAL, "28100" },
                    { ReenviarEnvioDialogViewModel.PARAMETRO_INCLUIR_PORTES, true }
                })));

            await Decisor().CambiarDecision(Devuelto(EnvioDevueltoModel.ABONAR));

            A.CallTo(() => _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>.That.Matches(p =>
                p.GetValue<int>(ReenviarEnvioDialogViewModel.PARAMETRO_ENVIO) == 251300
                && p.GetValue<string>(ReenviarEnvioDialogViewModel.PARAMETRO_DIRECCION) == "Calle Vieja 1"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual("Reenviar", _llamadas[0].Peticion.Decision);
            Assert.AreEqual("Calle Nueva 7", _llamadas[0].Peticion.Direccion);
            Assert.AreEqual("28100", _llamadas[0].Peticion.CodPostal);
            Assert.IsTrue(_llamadas[0].Peticion.IncluirPortes);
        }

        [TestMethod]
        public async Task Cambiar_AVolverAEnviar_CanceladoElReenvio_NoLlama()
        {
            ElDialogoDevuelve(EnvioDevueltoModel.REENVIAR);
            A.CallTo(() => _dialogos.ShowDialogAsync(ReenviarEnvioDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .Returns(Task.FromResult(new ResultadoDialogo(ResultadoBoton.Cancel)));

            ResultadoDecisionDevuelto resultado = await Decisor().CambiarDecision(Devuelto(EnvioDevueltoModel.ABONAR));

            Assert.AreEqual(ResultadoDecisionDevuelto.SinCambios, resultado);
            Assert.AreEqual(0, _llamadas.Count);
        }

        [DataTestMethod]
        [DataRow(CodigosCircuitoDevoluciones.REENVIO_CON_ETIQUETA, "El reenvío 300000 ya tiene etiqueta: avise a Logística.")]
        [DataRow(CodigosCircuitoDevoluciones.CAJA_YA_HA_VUELTO, "La caja del envío 251300 ya ha vuelto: ya no se puede cambiar lo decidido.")]
        public async Task Cambiar_LaApiNoDeja_SuMensajeTalCual(string codigo, string mensaje)
        {
            ElDialogoDevuelve(EnvioDevueltoModel.SIN_DECIDIR);
            Exception rechazo = new ApiRepartoException(mensaje, 409, codigo, false);
            var registrados = new List<Exception>();
            var decisor = new DecisorEnviosDevueltos((n, p) => Task.FromResult<DecisionReenvioModel>(null), n => Task.FromResult<DecisionReenvioModel>(null),
                _dialogos, registrados.Add, cambiarDecision: (n, p) => Task.FromException<CambioDecisionEnvioModel>(rechazo));

            ResultadoDecisionDevuelto resultado = await decisor.CambiarDecision(Devuelto());

            Assert.AreEqual(ResultadoDecisionDevuelto.Error, resultado);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains(mensaje))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, registrados.Count, "un 409 no es un error del sistema: no va a ELMAH");
        }
    }
}

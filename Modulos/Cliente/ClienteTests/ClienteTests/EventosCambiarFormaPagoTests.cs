using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente;
using Nesto.Modulos.Cliente.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace ClienteTests
{
    /// <summary>Sugerencia 1777: cambiar la forma de pago de una inscripción sin pagar. La API es un doble (IEventosService).</summary>
    [TestClass]
    public class EventosCambiarFormaPagoTests
    {
        private readonly IEventosService eventos = A.Fake<IEventosService>();
        private readonly IConfiguracion configuracion = A.Fake<IConfiguracion>();
        private readonly IServicioDialogos dialogos = A.Fake<IServicioDialogos>();
        private readonly List<string> errores = new();
        private readonly List<string> notificaciones = new();
        private readonly List<string> preguntas = new();
        private bool contesta = true;

        public EventosCambiarFormaPagoTests()
        {
            A.CallTo(() => dialogos.ShowError(A<string>.Ignored)).Invokes((string m) => errores.Add(m));
            A.CallTo(() => dialogos.ShowNotification(A<string>.Ignored, A<string>.Ignored)).Invokes((string t, string m) => notificaciones.Add(m));
            A.CallTo(() => dialogos.ShowConfirmationAnswer(A<string>.Ignored, A<string>.Ignored))
                .ReturnsLazily((string t, string m) => { preguntas.Add(m); return contesta; });
            A.CallTo(() => configuracion.UsuarioEnGrupo(A<string>.Ignored)).Returns(true);
            A.CallTo(() => configuracion.leerParametro(A<string>.Ignored, Parametros.Claves.AlmacenPedidoVta)).Returns("REI");
        }

        private static InscripcionEventoModel Inscripcion(string estado = InscripcionEventoModel.RESERVADA, string forma = "Tarjeta", bool conEnlace = true) => new()
        {
            Id = 33, EventoId = 7, Evento = "Masterclass Cloasma", Empresa = "1", Cliente = "15191", Contacto = "0", Nombre = "LA CLIENTA",
            Estado = estado, EstadoTexto = estado, FormaPago = forma, Modalidad = "Reembolsable",
            UrlPago = conEnlace ? "https://api.nuevavision.es/pago/abc" : null, ImporteEnlacePago = conEnlace ? 120m : null
        };

        private async Task<MantenimientoEventosViewModel> Pantalla(InscripcionEventoModel inscripcion)
        {
            A.CallTo(() => eventos.LeerEventos(false)).Returns(new List<EventoModel>
            {
                new() { Id = 7, Empresa = "1", Titulo = "Masterclass Cloasma", Fecha = DateTime.Today.AddDays(20), ImporteSenal = 120, Activo = true, Almacen = "REI" }
            });
            A.CallTo(() => eventos.LeerInscripciones(7)).Returns(new List<InscripcionEventoModel> { inscripcion });
            var vm = new MantenimientoEventosViewModel(eventos, configuracion, dialogos);
            await vm.CargarAsync();
            vm.Seleccionado = vm.Eventos.Single();
            await vm.CargarInscripcionesAsync();
            vm.InscripcionSeleccionada = vm.Inscripciones.Single();
            Fake.ClearRecordedCalls(eventos);
            return vm;
        }

        private void Elige(CambiarFormaPagoModel cambio) =>
            A.CallTo(() => dialogos.ShowDialogAsync(CambiarFormaPagoDialogViewModel.NOMBRE, A<ParametrosDialogo>.Ignored)).Returns(cambio == null
                ? new ResultadoDialogo(ResultadoBoton.Cancel)
                : new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { CambiarFormaPagoDialogViewModel.PARAMETRO_CAMBIO, cambio } }));

        [TestMethod]
        public async Task Sugerencia1777_DeTarjetaConEnlaceATransferencia_PreguntaCambiaAvisaYRecarga()
        {
            MantenimientoEventosViewModel vm = await Pantalla(Inscripcion());
            Elige(new CambiarFormaPagoModel { FormaPago = "Transferencia" });
            InscripcionEventoModel respuesta = Inscripcion(forma: "Transferencia", conEnlace: false);
            respuesta.Avisos = new List<string> { "La inscripción ha pasado a transferencia y se ha anulado su enlace." };
            A.CallTo(() => eventos.CambiarFormaPago(33, A<CambiarFormaPagoModel>.Ignored)).Returns(respuesta);

            await vm.CambiarFormaPagoAsync();

            Assert.AreEqual("La inscripción de LA CLIENTA pasará a transferencia y se anulará su enlace de pago de 120,00 € sin pagar. ¿Seguir?", preguntas.Single());
            A.CallTo(() => eventos.CambiarFormaPago(33, A<CambiarFormaPagoModel>.That.Matches(c => c.FormaPago == "Transferencia" && !c.GenerarEnlacePago)))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual(respuesta.Avisos.Single(), notificaciones.Single());
            A.CallTo(() => eventos.LeerInscripciones(7)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CambiarFormaPago_CancelaElDialogoOContestaNo_NoLlamaALaApi()
        {
            MantenimientoEventosViewModel vm = await Pantalla(Inscripcion());
            Elige(null);
            await vm.CambiarFormaPagoAsync();
            Assert.IsFalse(preguntas.Any());

            Elige(new CambiarFormaPagoModel { FormaPago = "Efectivo" });
            contesta = false;
            await vm.CambiarFormaPagoAsync();

            Assert.AreEqual(1, preguntas.Count);
            A.CallTo(() => eventos.CambiarFormaPago(A<int>.Ignored, A<CambiarFormaPagoModel>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CambiarFormaPago_409_ElMensajeDeLaApiYNadaCambia()
        {
            MantenimientoEventosViewModel vm = await Pantalla(Inscripcion());
            Elige(new CambiarFormaPagoModel { FormaPago = "Transferencia" });
            A.CallTo(() => eventos.CambiarFormaPago(33, A<CambiarFormaPagoModel>.Ignored))
                .Throws(new Exception("La inscripción ya está pagada: su forma de pago no se puede cambiar."));

            await vm.CambiarFormaPagoAsync();

            Assert.AreEqual("La inscripción ya está pagada: su forma de pago no se puede cambiar.", errores.Single());
            Assert.AreEqual("Tarjeta", vm.Inscripciones.Single().FormaPago);
            Assert.IsFalse(notificaciones.Any());
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task CambiarFormaPago_EnlaceCompartido_SeExplicaSinAbrirElDialogo()
        {
            InscripcionEventoModel compartida = Inscripcion();
            compartida.EnlacePagoCompartidoCon = new List<int> { 34 };
            MantenimientoEventosViewModel vm = await Pantalla(compartida);

            await vm.CambiarFormaPagoAsync();

            StringAssert.Contains(errores.Single(), "enlace compartido con la inscripción 34");
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>.Ignored, A<ParametrosDialogo>.Ignored)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CambiarFormaPago_SoloReservadaDePago()
        {
            Assert.IsTrue((await Pantalla(Inscripcion())).CambiarFormaPagoCommand.CanExecute(null));
            foreach (string estado in new[] { InscripcionEventoModel.PAGADA, InscripcionEventoModel.CADUCADA, InscripcionEventoModel.ANULADA, InscripcionEventoModel.INSCRITA })
            {
                Assert.IsFalse((await Pantalla(Inscripcion(estado))).CambiarFormaPagoCommand.CanExecute(null), estado);
            }
            InscripcionEventoModel gratuita = Inscripcion();
            gratuita.Modalidad = InscribirEventoModel.MODALIDAD_GRATUITA;
            Assert.IsFalse((await Pantalla(gratuita)).SePuedeCambiarFormaPagoSeleccionada);
        }

        // ---------------- El diálogo ----------------

        private static CambiarFormaPagoDialogViewModel Dialogo(InscripcionEventoModel inscripcion)
        {
            var vm = new CambiarFormaPagoDialogViewModel();
            vm.OnDialogOpened(new ParametrosDialogo { { CambiarFormaPagoDialogViewModel.PARAMETRO_INSCRIPCION, inscripcion } });
            return vm;
        }

        [TestMethod]
        public void Dialogo_DeTarjetaProponeTransferencia_SinEnlace()
        {
            CambiarFormaPagoDialogViewModel vm = Dialogo(Inscripcion());
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;

            Assert.AreEqual("Transferencia", vm.FormaPago.Valor);
            Assert.IsFalse(vm.EsTarjeta);
            vm.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
            CambiarFormaPagoModel cambio = resultado.Parameters.GetValue<CambiarFormaPagoModel>(CambiarFormaPagoDialogViewModel.PARAMETRO_CAMBIO);
            Assert.AreEqual("Transferencia", cambio.FormaPago);
            Assert.IsFalse(cambio.GenerarEnlacePago);
        }

        [TestMethod]
        public void Dialogo_ATarjeta_LlevaElEnlaceYElCorreo_YUnCorreoMalEscritoNoDeja()
        {
            CambiarFormaPagoDialogViewModel vm = Dialogo(Inscripcion(forma: "Transferencia", conEnlace: false));
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;
            Assert.IsTrue(vm.EsTarjeta);

            vm.Correo = "luna@";
            Assert.IsFalse(vm.AceptarCommand.CanExecute(null));
            vm.Correo = "luna@example.com";
            vm.AceptarCommand.Execute(null);

            CambiarFormaPagoModel cambio = resultado.Parameters.GetValue<CambiarFormaPagoModel>(CambiarFormaPagoDialogViewModel.PARAMETRO_CAMBIO);
            Assert.IsTrue(cambio.GenerarEnlacePago);
            Assert.AreEqual("luna@example.com", cambio.Correo);
        }

        [TestMethod]
        public void Dialogo_LaMismaForma_SoloSiEsParaGenerarElEnlaceQueNoTiene()
        {
            CambiarFormaPagoDialogViewModel conEnlace = Dialogo(Inscripcion());
            conEnlace.FormaPago = conEnlace.FormasPago.Single(f => f.Valor == "Tarjeta");
            Assert.IsFalse(conEnlace.AceptarCommand.CanExecute(null));
            StringAssert.Contains(conEnlace.Aviso, "Ya tiene esa forma de pago");

            CambiarFormaPagoDialogViewModel sinEnlace = Dialogo(Inscripcion(conEnlace: false));
            sinEnlace.FormaPago = sinEnlace.FormasPago.Single(f => f.Valor == "Tarjeta");
            Assert.IsTrue(sinEnlace.AceptarCommand.CanExecute(null));
            sinEnlace.GenerarEnlacePago = false;
            Assert.IsFalse(sinEnlace.AceptarCommand.CanExecute(null));
        }
    }
}

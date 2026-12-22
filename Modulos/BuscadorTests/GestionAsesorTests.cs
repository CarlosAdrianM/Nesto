using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using System.Net;
using System.Net.Http;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// El juego del asesor sin gestor (Carlos 18/12/26): la carta «Validar» para todos (NEUTRA Y ANÓNIMA, 13:45), el trivial de la espera
    /// (14:00) y la supervisión «Asesor · Gestión» para Dirección e Informática. Datos inventados.
    /// </summary>
    [TestClass]
    public class GestionAsesorTests
    {
        private static ValidacionAsesorModel Validacion(int id = 41) => new ValidacionAsesorModel
        {
            Propuesta = id,
            Pregunta = "champú para cuero cabelludo graso",
            Antes = "Antes preguntó: «algo suave para lavar a diario»",
            Respuesta = new RespuestaPropuestaModel
            {
                Tipo = "recomendar",
                Opciones = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "10001", Nombre = "Champú A", PorQue = "Equilibra" } }
            },
            Criterio = new CriterioCartaModel
            {
                Texto = "Para cuero cabelludo graso, mejor un champú sin siliconas.",
                Productos = new List<ProductoCriterioDetalleModel> { new ProductoCriterioDetalleModel { Producto = "10002", Nombre = "Champú B", Sentido = "Recomendar" } }
            },
            Tipo = "EchaEnFalta",
            PuntosPosibles = 5,
            Texto = "Un compañero propone esto. ¿Está de acuerdo?"
        };

        private static AsesorApiException Error(int estado, string codigo = null, string mensaje = null) => new AsesorApiException(estado, codigo, mensaje);

        #region Reglas

        [TestMethod]
        public void Reglas_TextoValidacionesPendientes_HablaDeAfirmaciones()
        {
            Assert.AreEqual("Hay 1 afirmación por validar", ReglasGestionAsesor.TextoValidacionesPendientes(1));
            Assert.AreEqual("Hay 3 afirmaciones por validar", ReglasGestionAsesor.TextoValidacionesPendientes(3));
            Assert.AreEqual(string.Empty, ReglasGestionAsesor.TextoValidacionesPendientes(0));
            Assert.AreEqual(string.Empty, ReglasGestionAsesor.TextoValidacionesPendientes(null));
            StringAssert.DoesNotMatch(ReglasGestionAsesor.TextoValidacionesPendientes(3), new System.Text.RegularExpressions.Regex("compañero"));
        }

        [TestMethod]
        public void Reglas_TrasVotar_NuncaDiceCuantosNiQue()
        {
            var respuesta = new RespuestaVotoModel { Estado = EstadosPropuesta.EN_VOTACION, Si = 4, No = 1, Texto = "Llevan 4 sí y 1 no" };
            string texto = ReglasGestionAsesor.TextoTrasVotar(respuesta);
            Assert.AreEqual("¡Gracias! Su voto se ha guardado.", texto);
            Assert.IsFalse(texto.Contains('4'));
            StringAssert.Contains(ReglasGestionAsesor.TextoTrasVotar(new RespuestaVotoModel { Estado = EstadosPropuesta.ACEPTADA }), "forma parte del asesor");
            StringAssert.Contains(ReglasGestionAsesor.TextoTrasVotar(new RespuestaVotoModel { Estado = EstadosPropuesta.RECHAZADA }), "descartado");
            Assert.AreEqual("¡Gracias! Su voto se ha guardado.", ReglasGestionAsesor.TextoTrasVotar(null));
        }

        [TestMethod]
        public void Reglas_Errores_ConFraseClara()
        {
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_TABLAS, ReglasGestionAsesor.MensajeError(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS, null));
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_PERMISO, ReglasGestionAsesor.MensajeError(403, null, null));
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_YA_DECIDIDA, ReglasGestionAsesor.MensajeError(409, AsesorApiException.CODIGO_PROPUESTA_DECIDIDA, null));
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_TEXTO_CRITERIO, ReglasGestionAsesor.MensajeError(503, AsesorApiException.CODIGO_SIN_TEXTO_CRITERIO, "x"));
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_IA_NO_DISPONIBLE, ReglasGestionAsesor.MensajeError(503, AsesorApiException.CODIGO_IA_NO_DISPONIBLE, null));
        }

        [TestMethod]
        public void Reglas_EstadoDecisionYFaltan()
        {
            Assert.AreEqual("En votación", ReglasGestionAsesor.TextoEstado(EstadosPropuesta.EN_VOTACION));
            Assert.AreEqual("Sin redactar", ReglasGestionAsesor.TextoEstado(EstadosPropuesta.SIN_REDACTAR));
            Assert.AreEqual("por votos", ReglasGestionAsesor.TextoDecididaPor("Votos"));
            Assert.AreEqual("por la directora técnica (dt1)", ReglasGestionAsesor.TextoDecididaPor("DirectoraTecnica:dt1"));
            Assert.AreEqual("forzada por ana", ReglasGestionAsesor.TextoDecididaPor("Gestion:ana"));
            Assert.AreEqual("Le falta 1 sí para aceptarse sola", ReglasGestionAsesor.TextoFaltan(1, false, EstadosPropuesta.EN_VOTACION));
            Assert.AreEqual("Toca la seguridad: solo la decide la directora técnica", ReglasGestionAsesor.TextoFaltan(2, true, EstadosPropuesta.EN_VOTACION));
            Assert.AreEqual(string.Empty, ReglasGestionAsesor.TextoFaltan(1, false, EstadosPropuesta.ACEPTADA));
        }

        [TestMethod]
        public void Reglas_Fiabilidad()
        {
            Assert.AreEqual("Fiable: 6 de 7 de control", ReglasGestionAsesor.TextoFiabilidad(7, 6, true));
            Assert.AreEqual("NO CUENTA: 2 de 6 de control", ReglasGestionAsesor.TextoFiabilidad(6, 2, false));
            Assert.AreEqual(string.Empty, ReglasGestionAsesor.TextoFiabilidad(0, 0, true));
        }

        [TestMethod]
        public void Reglas_PuntosAMano_FaltaLoQueFalta()
        {
            Assert.AreEqual("Elija a quién.", ReglasGestionAsesor.FaltaEnPuntosAMano("", "5", "m", out _));
            Assert.IsNotNull(ReglasGestionAsesor.FaltaEnPuntosAMano("ana", "cero", "m", out _));
            Assert.IsNotNull(ReglasGestionAsesor.FaltaEnPuntosAMano("ana", "5000", "m", out _));
            Assert.AreEqual("Escriba el motivo.", ReglasGestionAsesor.FaltaEnPuntosAMano("ana", "-5", " ", out _));
            Assert.IsNull(ReglasGestionAsesor.FaltaEnPuntosAMano("ana", "-5", "Ajuste", out int valor));
            Assert.AreEqual(-5, valor);
        }

        [TestMethod]
        public void Reglas_ResultadoForzar_EnsayoYReal()
        {
            var r = new RespuestaForzarModel
            {
                CriterioClave = "J7",
                PuntosDados = new List<PuntosDadosModel> { new PuntosDadosModel { Usuario = "ana", Puntos = 50 } },
                Avisos = new List<string> { "Ensayo: no se ha guardado nada." }
            };
            string ensayo = ReglasGestionAsesor.TextoResultadoForzar(r, aceptar: true, ensayo: true);
            StringAssert.StartsWith(ensayo, "Ensayo: se aceptaría como J7");
            Assert.IsFalse(ensayo.Contains("no se ha guardado"), "El aviso de ensayo no se repite");
            StringAssert.StartsWith(ReglasGestionAsesor.TextoResultadoForzar(r, aceptar: false, ensayo: false), "Rechazada");
        }

        #endregion

        #region Carta «Validar» (neutra y anónima)

        [TestMethod]
        public void Validar_Carta_EsNeutraYAnonima()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio));

            Assert.AreEqual("LA FRASE QUE SE VOTA", vm.TextoCabecera, "Siempre la misma, aunque la API mande otra cosa");
            Assert.AreEqual("¿Está de acuerdo con esta afirmación?", vm.TextoPreguntaAcuerdo);
            Assert.AreEqual("Antes preguntó: «algo suave para lavar a diario»", vm.Antes);
            var publicas = typeof(ValidacionAsesorViewModel).GetProperties().Select(p => p.Name).ToList();
            CollectionAssert.DoesNotContain(publicas, "TextoVotos", "Quien vota no ve cuántos han votado");
            CollectionAssert.DoesNotContain(publicas, "TextoOrigen", "Ni de dónde salió");
            CollectionAssert.DoesNotContain(publicas, "MotivoCompanero");
            foreach (var p in typeof(ValidacionAsesorViewModel).GetProperties().Where(p => p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0))
            {
                string valor = p.GetValue(vm) as string ?? string.Empty;
                Assert.IsFalse(valor.Contains("compañero", StringComparison.OrdinalIgnoreCase), $"{p.Name} no puede hablar de un compañero: {valor}");
            }
        }

        // Incidencia 1757 (Carlos 22/12/26): la pregunta y la respuesta del asesor, plegadas detrás de «Ver de dónde sale»
        [TestMethod]
        public void Validar_DeDondeSale_EmpiezaPlegadoYDiceQueNoSeVota()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio));

            Assert.IsTrue(vm.HayContexto);
            Assert.IsFalse(vm.ContextoAbierto, "La carta nace con la pregunta y la respuesta plegadas");
            Assert.AreEqual("Ver de dónde sale", vm.TextoVerDeDondeSale);
            StringAssert.Contains(vm.TextoContextoNoSeVota, "NO se vota");
            vm.ContextoAbierto = true;
            Assert.IsTrue(vm.ContextoAbierto);
        }

        [TestMethod]
        public async Task Validar_DeDondeSale_SePliegaAlPasarALaSiguiente()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).ReturnsNextFromSequence(Validacion(41), Validacion(42));
            await vm.CargarValidacionAsync(otra: false);
            vm.Validacion.ContextoAbierto = true;

            await vm.CargarValidacionAsync(otra: true);

            Assert.AreEqual(42, vm.Validacion.Modelo.Propuesta);
            Assert.IsFalse(vm.Validacion.ContextoAbierto, "La carta siguiente vuelve a salir plegada");
        }

        [TestMethod]
        public void Validar_DeDondeSale_SinPreguntaNiRespuestaNoSeOfrece()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            ValidacionAsesorModel sinContexto = Validacion();
            sinContexto.Pregunta = null;
            sinContexto.Antes = "  ";
            sinContexto.Respuesta = null;
            var vm = new ValidacionAsesorViewModel(sinContexto, servicio, new EstadoAsesor(servicio));

            Assert.IsFalse(vm.HayContexto);
            vm.ContextoAbierto = true;
            Assert.IsFalse(vm.ContextoAbierto, "Sin nada que enseñar no se abre");
            Assert.AreEqual("Para cuero cabelludo graso, mejor un champú sin siliconas.", vm.TextoPropuesta, "La frase sigue ahí");

            ValidacionAsesorModel soloPregunta = Validacion();
            soloPregunta.Respuesta = null;
            Assert.IsTrue(new ValidacionAsesorViewModel(soloPregunta, servicio, new EstadoAsesor(servicio)).HayContexto);
        }

        [TestMethod]
        public async Task Validar_Votar_MandaElVotoYDaLasGracias()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>._)).Returns(new RespuestaVotoModel
            {
                Propuesta = 41, Estado = EstadosPropuesta.EN_VOTACION, Si = 3, No = 0, Texto = "Ya van 3 sí",
                Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 52 }
            });
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, estado) { Motivo = "  lo veo bien  " };

            await vm.VotarAsync(VotosValidacion.SI);

            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>.That.Matches(v => v.Voto == "Si" && v.Motivo == "lo veo bien" && v.Origen == null)))
                .MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.VotoSi);
            Assert.AreEqual("¡Gracias! Su voto se ha guardado.", vm.TextoResultado);
            Assert.IsFalse(vm.TextoResultado.Contains('3'), "Ni cuántos llevan");
            Assert.AreEqual(52, estado.Total);
        }

        [TestMethod]
        public async Task Validar_YaDecidida_SeDiceYNoSeVuelveAVotar()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Votar(A<int>._, A<VotoValidacionModel>._)).Throws(Error(409, AsesorApiException.CODIGO_PROPUESTA_DECIDIDA));
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio));

            await vm.VotarAsync(VotosValidacion.NO);

            Assert.IsTrue(vm.Decidida);
            Assert.IsFalse(vm.PuedeVotar);
            Assert.IsFalse(string.IsNullOrEmpty(vm.Error));
        }

        [TestMethod]
        public async Task Validar_ErrorDeRed_SePuedeReintentar()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Votar(A<int>._, A<VotoValidacionModel>._)).Throws(Error(0));
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio));

            await vm.VotarAsync(VotosValidacion.NO_SE);

            Assert.IsFalse(string.IsNullOrEmpty(vm.Error));
            Assert.IsTrue(vm.PuedeVotar);
        }

        private static (AsesorViewModel, IServicioAsesor, IServicioNavegacion, EstadoAsesor) Pestana()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var estado = new EstadoAsesor(servicio);
            var vm = new AsesorViewModel(servicio, estado, navegacion, new SinPasosAsesorEnVivo(), (Action<Exception, string>)null, accion => accion());
            return (vm, servicio, navegacion, estado);
        }

        [TestMethod]
        public async Task Validar_EnLaPestana_CargaLaCartaYCuenta()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.SiguienteValidacion(false)).Returns(Validacion());
            A.CallTo(() => servicio.ValidacionesPendientes()).Returns(4);

            await vm.CargarValidacionAsync(otra: false);

            Assert.IsTrue(vm.EnValidacion);
            Assert.IsTrue(vm.HayValidacion);
            Assert.AreEqual(41, vm.Validacion.Modelo.Propuesta);
            Assert.AreEqual("Validar (4)", vm.TextoBotonValidar);
        }

        [TestMethod]
        public async Task Validar_SinAfirmaciones_LoDice()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Returns(Task.FromResult<ValidacionAsesorModel>(null));
            A.CallTo(() => servicio.ValidacionesPendientes()).Returns(0);

            await vm.CargarValidacionAsync(otra: true);

            Assert.IsFalse(vm.HayValidacion);
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_VALIDACIONES, vm.TextoSinValidacion);
            Assert.AreEqual("Validar", vm.TextoBotonValidar);
        }

        [TestMethod]
        public async Task Validar_SinTablas_NoDisponibleSinRomperNada()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Throws(Error(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS));

            await vm.CargarValidacionAsync(otra: false);

            Assert.AreEqual("Validar afirmaciones todavía no está disponible.", vm.TextoSinValidacion);
        }

        [TestMethod]
        public async Task Validar_PreguntarSaleDeLaCarta()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Returns(Validacion());
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(AsesorViewModelsTests.RespuestaConTres());
            await vm.CargarValidacionAsync(otra: false);

            await vm.PreguntarAsync("otra cosa");

            Assert.IsFalse(vm.EnValidacion);
            Assert.AreEqual(1, vm.Turnos.Count);
        }

        [TestMethod]
        public async Task Inicio_CuentaLasAfirmacionesPorValidar()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Marcador()).Returns(new MarcadorAsesorModel { Yo = new YoMarcadorModel { Usuario = "yo", Puntos = 10 } });
            A.CallTo(() => servicio.ValidacionesPendientes()).Returns(2);
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var vm = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), navegacion, () => null,
                A.Fake<ControlesUsuario.Services.IServicioBusquedaAutocomplete>(), null, (ms, ct) => Task.CompletedTask);

            await vm.CargarJuegoAsync();

            Assert.IsTrue(vm.HayValidaciones);
            Assert.AreEqual("Hay 2 afirmaciones por validar", vm.TextoValidaciones);
            vm.AbrirValidarCommand.Execute(null);
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_ASESOR,
                A<ParametrosNavegacion>.That.Matches(p => p.Any(e => e.Key == InicioAsesorViewModel.PARAMETRO_MODO && (string)e.Value == InicioAsesorViewModel.MODO_VALIDAR))))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Inicio_SinJuego_NoPideLasValidaciones()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Marcador()).Throws(Error(503, AsesorApiException.CODIGO_JUEGO_SIN_TABLAS));
            var vm = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => null,
                A.Fake<ControlesUsuario.Services.IServicioBusquedaAutocomplete>(), null, (ms, ct) => Task.CompletedTask);

            await vm.CargarJuegoAsync();

            Assert.IsFalse(vm.HayValidaciones);
            A.CallTo(() => servicio.ValidacionesPendientes()).MustNotHaveHappened();
        }

        #endregion

        #region Trivial de la espera

        private static TrivialAsesorModel Trivial(bool obligatorio = false) => new TrivialAsesorModel
        {
            Id = 41,
            Afirmacion = "Sobre «champú para cuero cabelludo graso»: mejor un champú sin siliconas.",
            Obligatorio = obligatorio
        };

        private static (AsesorViewModel, IServicioAsesor, TaskCompletionSource<RespuestaAsesorModel>) PestanaConTrivial(TrivialAsesorModel trivial)
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, EstadoAsesor estado) = Pestana();
            estado.ActualizarTotal(30);
            var respuesta = new TaskCompletionSource<RespuestaAsesorModel>();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(respuesta.Task);
            A.CallTo(() => servicio.Trivial(A<string>._)).Returns(trivial);
            return (vm, servicio, respuesta);
        }

        [TestMethod]
        public async Task Trivial_SaleMientrasSeEspera_ConLaPeticion()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(Trivial());

            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();

            Assert.IsTrue(turno.HayTrivial);
            Assert.AreEqual(TrivialAsesorViewModel.TEXTO_TITULO, turno.Trivial.Titulo);
            Assert.AreEqual("Mientras preparo la respuesta, ¿jugamos al trivial?", turno.Trivial.Titulo);
            Assert.IsTrue(turno.Trivial.Preparando);
            A.CallTo(() => servicio.Trivial(turno.IdPeticion)).MustHaveHappenedOnceExactly();

            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;
        }

        [TestMethod]
        public async Task Trivial_VotaYAlLlegarLaRespuestaSePliegaConLosPuntos()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(Trivial());
            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>._)).Returns(new RespuestaVotoModel
            {
                Estado = null, Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 32 }
            });
            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();

            Assert.IsTrue(vm.AtajoTrivial("s"), "La tecla S vota «Sí»");
            await Task.Yield();
            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>.That.Matches(v => v.Voto == "Si" && v.Origen == "Trivial"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.SaltarTrivial(A<int>._)).MustNotHaveHappened();
            Assert.IsTrue(turno.HayRespuesta);
            Assert.IsTrue(turno.Trivial.Plegado);
            Assert.IsTrue(turno.Trivial.HayLineaPlegada);
            Assert.AreEqual("Trivial: ¡gracias! +2 puntos", turno.Trivial.TextoHecho);
        }

        [TestMethod]
        public async Task Trivial_SinVotar_SePliegaYSeAvisaDeQueSeSalto()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(Trivial());
            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();

            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            Assert.IsTrue(turno.HayRespuesta, "La respuesta se enseña en cuanto llega");
            Assert.IsTrue(turno.Trivial.Plegado);
            Assert.IsFalse(turno.Trivial.HayLineaPlegada, "Si no votó no queda nada");
            Assert.IsFalse(turno.Trivial.PuedeVotar);
            A.CallTo(() => servicio.SaltarTrivial(41)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Trivial_Obligatorio_RetieneLaRespuestaHastaVotar_NoLoSeVale()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(Trivial(obligatorio: true));
            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>._)).Returns(new RespuestaVotoModel { Puntos = new PuntosPreguntaModel { Ganados = 0, Total = 30 } });
            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();

            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            Assert.IsFalse(turno.HayRespuesta, "Obligatorio: no se enseña hasta votar");
            Assert.IsTrue(turno.RespuestaRetenida);
            Assert.AreEqual("Su respuesta está lista. Antes, una rápida:", turno.Trivial.Titulo);
            Assert.IsFalse(turno.Trivial.Preparando);
            A.CallTo(() => servicio.SaltarTrivial(A<int>._)).MustNotHaveHappened();

            await turno.Trivial.VotarAsync(VotosValidacion.NO_SE);

            Assert.IsTrue(turno.HayRespuesta);
            Assert.IsFalse(turno.RespuestaRetenida);
            Assert.IsTrue(turno.Trivial.Plegado);
            Assert.AreEqual(3, turno.Tarjetas.Count);
        }

        [TestMethod]
        public async Task Trivial_Obligatorio_SiFallaElVoto_SueltaLaRespuestaIgual()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(Trivial(obligatorio: true));
            A.CallTo(() => servicio.Votar(A<int>._, A<VotoValidacionModel>._)).Throws(Error(0));
            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();
            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            await turno.Trivial.VotarAsync(VotosValidacion.SI);

            Assert.IsTrue(turno.HayRespuesta, "Nadie se queda bloqueado");
        }

        [TestMethod]
        public async Task Trivial_QueNoToca_NiEsperaNiMolesta()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, TaskCompletionSource<RespuestaAsesorModel> respuesta) = PestanaConTrivial(null);
            Task pregunta = vm.PreguntarAsync("champú graso");
            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            Assert.IsFalse(vm.Turnos.Single().HayTrivial);
            Assert.IsTrue(vm.Turnos.Single().HayRespuesta);
        }

        [TestMethod]
        public async Task Trivial_QueLlegaTarde_NoSeEnsena()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            var trivial = new TaskCompletionSource<TrivialAsesorModel>();
            A.CallTo(() => servicio.Trivial(A<string>._)).Returns(trivial.Task);
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(AsesorViewModelsTests.RespuestaConTres());
            vm.Estado.ActualizarTotal(30);

            await vm.PreguntarAsync("champú graso");
            trivial.SetResult(Trivial());
            await Task.Yield();

            Assert.IsFalse(vm.Turnos.Single().HayTrivial);
        }

        [TestMethod]
        public async Task Trivial_SinJuego_NoSePide()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _, _) = Pestana();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(AsesorViewModelsTests.RespuestaConTres());

            await vm.PreguntarAsync("champú graso");

            A.CallTo(() => servicio.Trivial(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Trivial_Atajos_SoloSNYInterrogacion()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var vm = new TrivialAsesorViewModel(Trivial(), servicio, new EstadoAsesor(servicio));
            Assert.IsFalse(vm.Atajo("x"));
            Assert.IsFalse(vm.Atajo(""));
            Assert.IsTrue(vm.Atajo("?"));
            A.CallTo(() => servicio.Votar(41, A<VotoValidacionModel>.That.Matches(v => v.Voto == "NoSe"))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.Atajo("n"), "Ya ha votado");
        }

        [TestMethod]
        public void Trivial_NuncaDiceSiEsDeControlNiDeQuien()
        {
            var publicas = typeof(TrivialAsesorViewModel).GetProperties().Select(p => p.Name).ToList();
            Assert.IsFalse(publicas.Any(p => p.Contains("Control", StringComparison.OrdinalIgnoreCase)));
            CollectionAssert.DoesNotContain(publicas, "TextoVotos");
            CollectionAssert.DoesNotContain(publicas, "Si");
            CollectionAssert.DoesNotContain(publicas, "No");
            Assert.IsFalse(typeof(TrivialAsesorModel).GetProperties().Any(p => p.Name.Contains("Control", StringComparison.OrdinalIgnoreCase)));
        }

        private static TrivialAsesorModel TrivialConProductos(bool obligatorio = false)
        {
            TrivialAsesorModel t = Trivial(obligatorio);
            t.Productos = new List<ProductoCriterioModel>
            {
                new ProductoCriterioModel { Producto = "10001", Nombre = "CHAMPÚ DE PRUEBA", Sentido = SentidosCriterio.RECOMENDAR },
                new ProductoCriterioModel { Producto = "10002", Nombre = "ACONDICIONADOR DE PRUEBA", Sentido = SentidosCriterio.EVITAR }
            };
            return t;
        }

        [TestMethod]
        public void Trivial_ConProductos_CadaUnoAbreSuFicha()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var abiertos = new List<string>();
            var vm = new TrivialAsesorViewModel(TrivialConProductos(), servicio, new EstadoAsesor(servicio), abiertos.Add);

            Assert.IsTrue(vm.HayRecomendar);
            Assert.IsTrue(vm.HayEvitar);
            Assert.AreEqual("10001", vm.RecomendarEnlaces.Single().Producto);
            StringAssert.Contains(vm.RecomendarEnlaces.Single().Texto, "CHAMPÚ DE PRUEBA");
            Assert.AreEqual("10002", vm.EvitarEnlaces.Single().Producto);
            vm.RecomendarEnlaces.Single().VerFichaCommand.Execute(null);
            vm.EvitarEnlaces.Single().VerFichaCommand.Execute(null);
            CollectionAssert.AreEqual(new[] { "10001", "10002" }, abiertos);
            Assert.IsTrue(vm.PuedeVotar, "Abrir una ficha no vota ni salta");
            A.CallTo(() => servicio.SaltarTrivial(A<int>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.Votar(A<int>._, A<VotoValidacionModel>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Trivial_SinProductos_OConUnaApiAnterior_ComoHoy()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var sinProductos = new TrivialAsesorViewModel(Trivial(), servicio, new EstadoAsesor(servicio), _ => { });
            Assert.IsFalse(sinProductos.HayRecomendar);
            Assert.IsFalse(sinProductos.HayEvitar);
            TrivialAsesorModel nulos = Trivial();
            nulos.Productos = null;
            var conNulos = new TrivialAsesorViewModel(nulos, servicio, new EstadoAsesor(servicio));
            Assert.AreEqual(0, conNulos.RecomendarEnlaces.Count + conNulos.EvitarEnlaces.Count);
        }

        [TestMethod]
        public async Task Trivial_AbrirLaFichaMientrasSeEspera_LaRespuestaSeComportaComoSiempre()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, IServicioNavegacion navegacion, EstadoAsesor estado) = Pestana();
            estado.ActualizarTotal(30);
            var respuesta = new TaskCompletionSource<RespuestaAsesorModel>();
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(respuesta.Task);
            A.CallTo(() => servicio.Trivial(A<string>._)).Returns(TrivialConProductos(obligatorio: true));
            Task pregunta = vm.PreguntarAsync("champú graso");
            TurnoAsesorViewModel turno = vm.Turnos.Single();

            turno.Trivial.RecomendarEnlaces.Single().VerFichaCommand.Execute(null);
            respuesta.SetResult(AsesorViewModelsTests.RespuestaConTres());
            await pregunta;

            A.CallTo(navegacion).Where(c => c.Method.Name == "RequestNavigate").MustHaveHappenedOnceExactly();
            Assert.IsTrue(turno.RespuestaRetenida, "Obligatorio: sigue retenida hasta votar");
            Assert.IsTrue(turno.Trivial.PuedeVotar);
            A.CallTo(() => servicio.SaltarTrivial(A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Servicio_Trivial_LeeLosProductos()
        {
            (ServicioAsesor servicio, _) = Servicio(HttpStatusCode.OK,
                "{\"Id\":41,\"Afirmacion\":\"Una afirmación\",\"Obligatorio\":false,\"Productos\":[{\"Producto\":\"10001\",\"Nombre\":\"CHAMPÚ\",\"Sentido\":\"evitar\"}]}");
            TrivialAsesorModel t = await servicio.Trivial("abc");
            Assert.AreEqual("10001", t.Productos.Single().Producto);
            Assert.AreEqual("evitar", t.Productos.Single().Sentido);
        }

        // Incidencia 1757 (Carlos 22/12/26): la API manda la frase en «Afirmacion» y el modelo la esperaba en «Criterio»: el
        // recuadro «¿Es correcta esta frase?» salía vacío y nadie sabía qué se votaba. El JSON, con la forma real de la API.
        [TestMethod]
        public async Task Servicio_SiguienteValidacion_LeeLaFraseQueSeVota()
        {
            (ServicioAsesor servicio, _) = Servicio(HttpStatusCode.OK,
                "{\"Propuesta\":6,\"Pregunta\":\"¿Qué anticelulítico recomiendo?\",\"Antes\":null,"
                + "\"Respuesta\":{\"Tipo\":\"recomendar\",\"Opciones\":[{\"Producto\":\"22268\",\"Nombre\":\"CREMA REDUCTOR\"}]},"
                + "\"Afirmacion\":{\"Texto\":\"Para continuar el tratamiento en casa, productos que mantengan el efecto.\","
                + "\"Productos\":[{\"Producto\":\"22268\",\"Nombre\":\"CREMA REDUCTOR\",\"Sentido\":\"recomendar\"}],\"Seguridad\":false,\"Aviso\":null},"
                + "\"PuntosPosibles\":5,\"Texto\":\"¿Está de acuerdo con esta afirmación?\"}");
            ValidacionAsesorModel v = await servicio.SiguienteValidacion();
            var vm = new ValidacionAsesorViewModel(v, A.Fake<IServicioAsesor>(), null);
            Assert.AreEqual("Para continuar el tratamiento en casa, productos que mantengan el efecto.", vm.TextoPropuesta);
            Assert.IsTrue(vm.HayRecomendar, "Los productos de la frase también se leen");
        }

        #endregion

        #region Servicio: rutas

        private sealed class Grabador : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public List<(HttpMethod Metodo, string Url, string Cuerpo)> Peticiones { get; } = new();
            public Grabador(HttpStatusCode estado, string cuerpo) { _estado = estado; _cuerpo = cuerpo; }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                Peticiones.Add((request.Method, request.RequestUri.ToString(), cuerpo));
                var r = new HttpResponseMessage(_estado);
                if (_cuerpo != null) { r.Content = new StringContent(_cuerpo); }
                return r;
            }
        }

        private static (ServicioAsesor, Grabador) Servicio(HttpStatusCode estado, string cuerpo)
        {
            var grabador = new Grabador(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._)).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            return (new ServicioAsesor(fabrica), grabador);
        }

        [TestMethod]
        public async Task Servicio_Trivial_RutaY204()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.NoContent, null);
            Assert.IsNull(await servicio.Trivial("abc"));
            StringAssert.EndsWith(grabador.Peticiones.Single().Url, "Buscador/Asesor/Trivial?idPeticion=abc");
        }

        [TestMethod]
        public async Task Servicio_Trivial_LeeElBloqueYLosErroresSonNoToca()
        {
            (ServicioAsesor servicio, _) = Servicio(HttpStatusCode.OK,
                "{\"Id\":41,\"Afirmacion\":\"Una afirmación\",\"Obligatorio\":true,\"Texto\":\"x\",\"PuntosPosibles\":2}");
            TrivialAsesorModel t = await servicio.Trivial("abc");
            Assert.AreEqual(41, t.Id);
            Assert.IsTrue(t.Obligatorio);

            (ServicioAsesor conError, _) = Servicio(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"code\":\"BUSCADOR_ASESOR_JUEGO_SIN_TABLAS\"}}");
            Assert.IsNull(await conError.Trivial("abc"));
        }

        [TestMethod]
        public async Task Servicio_Saltar_YVotoDelTrivial()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.NoContent, null);
            await servicio.SaltarTrivial(41);
            await servicio.Votar(41, new VotoValidacionModel { Voto = "Si", Origen = VotoValidacionModel.ORIGEN_TRIVIAL });

            Assert.AreEqual(HttpMethod.Post, grabador.Peticiones[0].Metodo);
            StringAssert.EndsWith(grabador.Peticiones[0].Url, "Buscador/Asesor/Validaciones/41/Saltar");
            Assert.AreEqual("{}", grabador.Peticiones[0].Cuerpo);
            StringAssert.EndsWith(grabador.Peticiones[1].Url, "Buscador/Asesor/Validaciones/41/Voto");
            StringAssert.Contains(grabador.Peticiones[1].Cuerpo, "\"Origen\":\"Trivial\"");
        }

        [TestMethod]
        public async Task Servicio_VotoDeLaCarta_SinOrigen()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.OK, "{}");
            await servicio.Votar(41, new VotoValidacionModel { Voto = "No" });
            Assert.IsFalse(grabador.Peticiones.Single().Cuerpo.Contains("Origen"));
        }

        [TestMethod]
        public async Task Servicio_Validaciones_Rutas()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.OK, "{\"Cuantas\":3}");
            Assert.AreEqual(3, await servicio.ValidacionesPendientes());
            await servicio.SiguienteValidacion(otra: true);
            StringAssert.EndsWith(grabador.Peticiones[0].Url, "Buscador/Asesor/Validaciones/Pendientes/Cuantas");
            StringAssert.EndsWith(grabador.Peticiones[1].Url, "Buscador/Asesor/Validaciones/Siguiente?otra=true");
        }

        [TestMethod]
        public async Task Servicio_Gestion_Rutas()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.OK, "{}");
            IServicioGestionAsesor gestion = servicio;
            await gestion.Resumen();
            await gestion.Propuestas(EstadosPropuesta.EN_VOTACION, true, 2, 50);
            await gestion.Forzar(7, new ForzarPropuestaModel { Decision = ForzarPropuestaModel.ACEPTAR, Motivo = "m", Ensayo = true });
            await gestion.Redactar(7, ensayo: false);
            await gestion.CorregirCriterio("J3", new CorregirCriterioModel { Texto = "t", Motivo = "m" });
            await gestion.Probar(128);
            await gestion.CambiarActivo("J3", new CambiarActivoCriterioModel { Activo = false, Motivo = "m" });
            await gestion.DecidirReto(128, true);
            await gestion.Puntos(new PuntosAManoModel { Usuario = "ana", Puntos = 5, Motivo = "m", Ensayo = true });

            var urls = grabador.Peticiones.Select(p => p.Metodo.Method + " " + p.Url.Replace("https://api/api/", string.Empty)).ToList();
            CollectionAssert.AreEqual(new[]
            {
                "GET Buscador/Asesor/Gestion/Resumen",
                "GET Buscador/Asesor/Propuestas?estado=EnVotacion&seguridad=true&pagina=2&tamano=50",
                "POST Buscador/Asesor/Propuestas/7/Forzar",
                "POST Buscador/Asesor/Propuestas/7/Redactar",
                "PUT Buscador/Asesor/Criterios/J3",
                "POST Buscador/Asesor/Aportaciones/Probar",
                "POST Buscador/Asesor/Criterios/J3/Activo",
                "POST Buscador/Asesor/Mensajes/128/Reto",
                "POST Buscador/Asesor/Puntos"
            }, urls);
        }

        [TestMethod]
        public async Task Servicio_Votantes_LeeLaFiabilidad()
        {
            (ServicioAsesor servicio, Grabador grabador) = Servicio(HttpStatusCode.OK,
                "[{\"Usuario\":\"ana\",\"Votos\":40,\"Contestadas\":7,\"Aciertos\":6,\"Porcentaje\":85.7,\"Cuenta\":true}]");
            List<VotanteAsesorModel> votantes = await ((IServicioGestionAsesor)servicio).Votantes();
            Assert.AreEqual(6, votantes.Single().Aciertos);
            StringAssert.EndsWith(grabador.Peticiones.Single().Url, "Buscador/Asesor/Votantes");
        }

        #endregion

        #region Supervisión

        private static PropuestaCriterioModel Propuesta(int id, string estado, string clave = null) => new PropuestaCriterioModel
        {
            Propuesta = id,
            Estado = estado,
            Tipo = "EchaEnFalta",
            Mensaje = 128,
            PreguntadoPor = "ana",
            Pregunta = "champú para cuero cabelludo graso",
            RespuestaResumen = "Champú A · Champú C",
            Criterio = new CriterioRedactadoModel
            {
                Pregunta = "cuero cabelludo graso",
                Texto = "Mejor un champú sin siliconas.",
                Productos = new List<ProductoCriterioModel> { new ProductoCriterioModel { Producto = "10002", Nombre = "Champú B", Sentido = "Recomendar" } }
            },
            Aportaciones = new List<AportacionPropuestaModel> { new AportacionPropuestaModel { Usuario = "ana", Tipo = "EchaEnFalta", Texto = "Falta el B" } },
            Autores = new List<string> { "ana", "luis" },
            Votos = new List<VotoPropuestaModel>
            {
                new VotoPropuestaModel { Usuario = "eva", Voto = "Si", Fiabilidad = new FiabilidadVotanteModel { Contestadas = 7, Aciertos = 6, Cuenta = true } },
                new VotoPropuestaModel { Usuario = "dt1", Voto = "No", EsDirectoraTecnica = true },
                new VotoPropuestaModel { Usuario = "raul", Voto = "Si", Fiabilidad = new FiabilidadVotanteModel { Contestadas = 6, Aciertos = 2, Cuenta = false } }
            },
            Si = 2, No = 1,
            FaltanParaDecidir = 1,
            CriterioClave = clave
        };

        private static (GestionAsesorViewModel, IServicioGestionAsesor) Gestion(params PropuestaCriterioModel[] propuestas)
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.Resumen()).Returns(new ResumenGestionModel { PreguntasHoy = 12, PropuestasEnVotacion = 3 });
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._))
                .Returns(new BandejaPropuestasModel { Total = propuestas.Length, EnVotacion = 1, Filas = propuestas.ToList() });
            IServicioAsesor asesor = A.Fake<IServicioAsesor>();
            return (new GestionAsesorViewModel(servicio, new EstadoAsesor(asesor)), servicio);
        }

        [TestMethod]
        public async Task Supervision_CargaResumenYAfirmacionesConAutoresYVotos()
        {
            (GestionAsesorViewModel vm, _) = Gestion(Propuesta(7, EstadosPropuesta.EN_VOTACION), Propuesta(8, EstadosPropuesta.ACEPTADA, "J3"));

            await vm.RecargarAsync();

            Assert.IsTrue(vm.HayResumen);
            StringAssert.StartsWith(vm.TextoActividad, "Hoy 12 preguntas");
            PropuestasGestionViewModel p = vm.Propuestas;
            Assert.AreEqual(2, p.Filas.Count);
            Assert.AreEqual(7, p.Seleccionada.Id);
            Assert.AreEqual("ana y luis", p.Filas[0].TextoAutores);
            Assert.AreEqual("Le falta 1 sí para aceptarse sola", p.TextoFaltan);
            Assert.AreEqual(3, p.Votos.Count);
            Assert.IsTrue(p.Votos[1].DirectoraTecnica);
            Assert.AreEqual("Fiable: 6 de 7 de control", p.Votos[0].TextoFiabilidad);
            Assert.IsTrue(p.Votos[2].NoCuenta);
            Assert.AreEqual("Mejor un champú sin siliconas.", p.EditorTexto);
            Assert.IsTrue(p.PuedeRedactar);
            Assert.IsFalse(p.PuedeCorregirCriterio, "En votación no se corrige (solo forzando)");
        }

        [TestMethod]
        public async Task Supervision_Antes_LoQueMandaLaApi_SeVeEnLaAfirmacion()
        {
            (ServicioAsesor api, _) = Servicio(HttpStatusCode.OK,
                "{\"Total\":1,\"Filas\":[{\"Propuesta\":7,\"Estado\":\"EnVotacion\",\"EsContinuacion\":true,\"Pregunta\":\"¿Y para el pelo?\",\"Antes\":\"Persona: ¿Qué champú?\"}]}");
            BandejaPropuestasModel bandeja = await ((IServicioGestionAsesor)api).Propuestas(null, false, 1, 50);
            Assert.AreEqual("Persona: ¿Qué champú?", bandeja.Filas.Single().Antes);

            PropuestaCriterioModel conAntes = Propuesta(7, EstadosPropuesta.EN_VOTACION);
            conAntes.Antes = "Persona: ¿Qué champú?";
            (GestionAsesorViewModel vm, _) = Gestion(conAntes, Propuesta(8, EstadosPropuesta.EN_VOTACION));
            await vm.RecargarAsync();
            Assert.AreEqual("Persona: ¿Qué champú?", vm.Propuestas.AntesCharla);
            vm.Propuestas.Seleccionada = vm.Propuestas.Filas[1];
            Assert.AreEqual(string.Empty, vm.Propuestas.AntesCharla, "Sin continuación, nada");
        }

        [TestMethod]
        public async Task Supervision_Filtros_PidenEstadoYSeguridad()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(7, EstadosPropuesta.EN_VOTACION));
            await vm.RecargarAsync();

            vm.Propuestas.Filtro = vm.Propuestas.Filtros.Single(f => f.Valor == EstadosPropuesta.RECHAZADA);
            vm.Propuestas.SoloSeguridad = true;
            await Task.Yield();

            A.CallTo(() => servicio.Propuestas(EstadosPropuesta.RECHAZADA, false, 1, A<int>._)).MustHaveHappened();
            A.CallTo(() => servicio.Propuestas(EstadosPropuesta.RECHAZADA, true, 1, A<int>._)).MustHaveHappened();
        }

        [TestMethod]
        public async Task Supervision_Forzar_EnsayoNoRecargaYRealSi_ConElTextoCorregido()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(7, EstadosPropuesta.EN_VOTACION));
            A.CallTo(() => servicio.Forzar(7, A<ForzarPropuestaModel>._)).Returns(new RespuestaForzarModel { CriterioClave = "J9", VectorCalculado = true });
            await vm.RecargarAsync();
            PropuestasGestionViewModel p = vm.Propuestas;
            Assert.IsFalse(p.EnsayoAceptarCommand.CanExecute(null), "Sin motivo, nada");
            p.Motivo = "Lo dice la ficha";
            p.EditorTexto = "Texto corregido.";

            await p.ForzarAsync(aceptar: true, ensayo: true);
            StringAssert.StartsWith(p.ResultadoAccion, "Ensayo: se aceptaría como J9");
            await p.ForzarAsync(aceptar: true, ensayo: false);

            A.CallTo(() => servicio.Forzar(7, A<ForzarPropuestaModel>.That.Matches(f => f.Ensayo && f.Decision == "Aceptar" && f.Criterio.Texto == "Texto corregido.")))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Forzar(7, A<ForzarPropuestaModel>.That.Matches(f => !f.Ensayo && f.Motivo == "Lo dice la ficha"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._)).MustHaveHappenedTwiceExactly();
            StringAssert.StartsWith(p.ResultadoAccion, "Aceptada como J9");
        }

        [TestMethod]
        public async Task Supervision_YaDecidida_LoDiceYRecarga()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(7, EstadosPropuesta.EN_VOTACION));
            A.CallTo(() => servicio.Forzar(A<int>._, A<ForzarPropuestaModel>._)).Throws(Error(409, AsesorApiException.CODIGO_PROPUESTA_DECIDIDA));
            await vm.RecargarAsync();
            vm.Propuestas.Motivo = "m";

            await vm.Propuestas.ForzarAsync(aceptar: false, ensayo: false);

            Assert.AreEqual(ReglasGestionAsesor.TEXTO_YA_DECIDIDA, vm.Propuestas.ErrorDetalle);
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task Supervision_Redactar_SinTextoCriterio_FraseClara()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(7, EstadosPropuesta.SIN_REDACTAR));
            A.CallTo(() => servicio.Redactar(7, false)).Throws(Error(409, AsesorApiException.CODIGO_SIN_TEXTO_CRITERIO));
            await vm.RecargarAsync();

            await vm.Propuestas.RedactarAsync();

            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_TEXTO_CRITERIO, vm.Propuestas.ErrorDetalle);
            Assert.IsFalse(vm.SinTablas, "No es la gestión entera la que falla");
        }

        [TestMethod]
        public async Task Supervision_CorregirCriterioAceptado_PorSuClave()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(8, EstadosPropuesta.ACEPTADA, "J3"));
            A.CallTo(() => servicio.CorregirCriterio("J3", A<CorregirCriterioModel>._)).Returns(new RespuestaCorregirCriterioModel { Clave = "J3", VectorCalculado = false });
            await vm.RecargarAsync();
            PropuestasGestionViewModel p = vm.Propuestas;
            Assert.IsTrue(p.PuedeCorregirCriterio);
            p.Motivo = "Errata";
            p.EditorTexto = "Mejor un champú sin siliconas ni sulfatos.";

            await p.GuardarTextoAsync();

            A.CallTo(() => servicio.CorregirCriterio("J3", A<CorregirCriterioModel>.That.Matches(c => c.Motivo == "Errata" && c.Texto.EndsWith("sulfatos."))))
                .MustHaveHappenedOnceExactly();
            StringAssert.Contains(p.ResultadoAccion, "vector");
        }

        [TestMethod]
        public async Task Supervision_Probar_AntesYDespues()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion(Propuesta(7, EstadosPropuesta.EN_VOTACION));
            A.CallTo(() => servicio.Probar(128)).Returns(new RespuestaProbarModel
            {
                Mensaje = 128, Cambia = true,
                Antes = new RespuestaAsesorModel { Tipo = "recomendar", Opciones = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "10001", Nombre = "Champú A" } } },
                Ahora = new RespuestaAsesorModel { Tipo = "recomendar", Opciones = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "10002", Nombre = "Champú B" } } },
                Diferencias = new List<string> { "Entra 10002" }
            });
            await vm.RecargarAsync();

            await vm.Propuestas.ProbarAsync();

            Assert.IsTrue(vm.Propuestas.HayAntesYDespues);
            Assert.IsTrue(vm.Propuestas.Ahora.Any(l => l.Contains("Champú B")));
            StringAssert.Contains(vm.Propuestas.TextoCambia, "Entra 10002");
        }

        [TestMethod]
        public async Task Supervision_SinTablas_LoDiceYEscondeLasPestanas()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion();
            A.CallTo(() => servicio.Resumen()).Throws(Error(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS));
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._)).Throws(Error(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS));

            await vm.RecargarAsync();

            Assert.IsTrue(vm.SinTablas);
            Assert.IsFalse(vm.ConTablas);
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_TABLAS, vm.TextoSinTablas);
            Assert.IsNull(vm.ErrorResumen, "La frase sale una vez, arriba");
        }

        [TestMethod]
        public async Task Supervision_NoGestor_403ConFrase()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion();
            A.CallTo(() => servicio.Resumen()).Throws(Error(403));
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._)).Throws(Error(403));

            await vm.RecargarAsync();

            Assert.IsFalse(vm.HayPermiso);
            Assert.AreEqual(ReglasGestionAsesor.TEXTO_SIN_PERMISO, vm.SinPermiso);
        }

        [TestMethod]
        public async Task Supervision_Criterios_DesactivarConMotivo()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.CriteriosDelJuego()).Returns(new List<CriterioJuegoModel>
            {
                new CriterioJuegoModel { Clave = "J3", Texto = "t", Activo = true, Autores = new List<string> { "ana" } }
            });
            var vm = new CriteriosJuegoGestionViewModel(servicio, null);
            await vm.CargarAsync();
            vm.Seleccionado = vm.Filas.Single();
            Assert.IsFalse(vm.CambiarActivoCommand.CanExecute(null), "Motivo obligatorio");
            vm.Motivo = "Ya no se vende";

            await vm.CambiarActivoAsync();

            A.CallTo(() => servicio.CambiarActivo("J3", A<CambiarActivoCriterioModel>.That.Matches(c => !c.Activo && c.Motivo == "Ya no se vende")))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Supervision_Retos_ListaPaginadaYDecisionAMano()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.Retos(A<string>._, 1, A<int>._)).Returns(new ListaRetosModel
            {
                Total = 140,
                Filas = new List<RetoGestionModel> { new RetoGestionModel { Mensaje = 128, Pregunta = "p", Usuario = "ana", Opciones = 3, AptoPorRegla = true, Apto = true } }
            });
            A.CallTo(() => servicio.DecidirReto(128, false)).Returns(new RespuestaDecisionRetoModel { Mensaje = 128, Apto = false, AptoPorRegla = true });
            var vm = new RetosGestionViewModel(servicio, null);
            await vm.CargarAsync();
            RetoFilaViewModel fila = vm.Filas.Single();
            Assert.AreEqual("Apto según la regla", fila.TextoDecision);
            Assert.AreEqual("Se ven los 1 más recientes de 140.", vm.TextoTotal);

            await vm.DecidirAsync(fila, false);

            Assert.AreEqual("No apto (a mano)", vm.Filas.Single().TextoDecision);
            Assert.IsFalse(vm.Filas.Single().EsApto);
        }

        [TestMethod]
        public async Task Supervision_Puntos_EnsayoAntesDeApuntar()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.Puntos(A<PuntosAManoModel>._)).ReturnsLazily((PuntosAManoModel p) => new RespuestaPuntosAManoModel
            {
                Ensayo = p.Ensayo, Usuario = p.Usuario, TotalAntes = 46, TotalDespues = 46 + (p.Puntos ?? 0)
            });
            var vm = new PuntosGestionViewModel(servicio, null) { Usuario = "ana", Puntos = "50", MotivoPuntos = "Formación" };
            Assert.IsFalse(vm.PuedeApuntar, "Primero el ensayo");

            await vm.PuntosAsync(ensayo: true);
            Assert.IsTrue(vm.PuedeApuntar);
            StringAssert.StartsWith(vm.ResultadoPuntos, "Ensayo: ana pasaría de 46 a 96");
            vm.Puntos = "60";
            Assert.IsFalse(vm.PuedeApuntar, "Si cambia algo, otro ensayo");
        }

        [TestMethod]
        public async Task Supervision_FueraDelMarcador_GuardaConMotivoYVotantesConFiabilidad()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.FueraDelMarcador()).Returns(new List<string> { "prueba1" });
            A.CallTo(() => servicio.Votantes()).Returns(new List<VotanteAsesorModel>
            {
                new VotanteAsesorModel { Usuario = "eva", Votos = 40, Contestadas = 7, Aciertos = 6, Porcentaje = 85.7m, Cuenta = true },
                new VotanteAsesorModel { Usuario = "raul", Votos = 12, Contestadas = 6, Aciertos = 2, Porcentaje = 33.3m, Cuenta = false }
            });
            A.CallTo(() => servicio.GuardarFueraDelMarcador(A<IEnumerable<string>>._, A<string>._))
                .ReturnsLazily((IEnumerable<string> u, string m) => u.ToList());
            var vm = new PuntosGestionViewModel(servicio, null);
            await vm.CargarAsync();

            Assert.AreEqual("raul", vm.Votantes[0].Usuario, "Primero los que no cuentan");
            StringAssert.StartsWith(vm.Votantes[0].TextoFiabilidad, "NO CUENTA: 2 de 6 de control");
            vm.NuevoFuera = "prueba2";
            vm.AnadirFueraCommand.Execute(null);
            Assert.IsFalse(vm.GuardarFueraCommand.CanExecute(null), "Motivo obligatorio");
            vm.MotivoFuera = "Cuentas de prueba";
            await vm.GuardarFueraAsync();

            A.CallTo(() => servicio.GuardarFueraDelMarcador(A<IEnumerable<string>>.That.Matches(u => u.Count() == 2), "Cuentas de prueba"))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Supervision_SinListaDeVotantes_NoSePinta()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.Votantes()).Throws(Error(404));
            var vm = new PuntosGestionViewModel(servicio, null);
            await vm.CargarAsync();
            Assert.IsFalse(vm.HayVotantes);
            Assert.IsNull(vm.Error);
        }

        #endregion

        #region Quién ve el botón «Gestión»

        [TestMethod]
        public async Task Gestor_SoloSiLaApiDiceEsGestor()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Puede()).Returns(true);
            A.CallTo(() => servicio.EsGestor()).Returns(true);
            var estado = new EstadoAsesor(servicio);
            var menu = new BuscadorMenuBarViewModel(A.Fake<IServicioNavegacion>(), estado);
            Assert.IsFalse(menu.EsGestorAsesor);

            await estado.ComprobarAsync();

            Assert.IsTrue(estado.EsGestor);
            Assert.IsTrue(menu.EsGestorAsesor);
            Assert.IsTrue(menu.AbrirGestionCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Gestor_SiFallaONoViene_NoEsGestor()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Puede()).Returns(true);
            A.CallTo(() => servicio.EsGestor()).Throws(new InvalidOperationException());
            var estado = new EstadoAsesor(servicio);
            var menu = new BuscadorMenuBarViewModel(A.Fake<IServicioNavegacion>(), estado);

            await estado.ComprobarAsync();

            Assert.IsTrue(estado.PuedeUsar);
            Assert.IsFalse(menu.EsGestorAsesor);
        }

        [TestMethod]
        public async Task Gestor_PuedeConEsGestorFalseOAusente()
        {
            (ServicioAsesor servicio, _) = Servicio(HttpStatusCode.OK, "{\"Puede\":true}");
            Assert.IsFalse(await servicio.EsGestor());
            (ServicioAsesor gestor, _) = Servicio(HttpStatusCode.OK, "{\"Puede\":true,\"EsGestor\":true}");
            Assert.IsTrue(await gestor.EsGestor());
        }

        #endregion
    
        [TestMethod]
        public void Validar_CadaProductoDeLaCartaAbreSuFicha()
        {
            // Carlos 18/12/26: por el nombre solo no se sabe qué producto es; la ficha se abre en otra pestaña.
            var servicio = A.Fake<IServicioAsesor>();
            var abiertos = new List<string>();
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio), abiertos.Add);

            var enlaces = vm.RecomendarEnlaces.Concat(vm.EvitarEnlaces).Concat(vm.RespuestaEnlaces).ToList();
            Assert.IsTrue(enlaces.Count > 0);
            Assert.AreEqual(vm.Recomendar.Count, vm.RecomendarEnlaces.Count);
            Assert.AreEqual(vm.Evitar.Count, vm.EvitarEnlaces.Count);
            Assert.AreEqual(vm.RespuestaAsesor.Count, vm.RespuestaEnlaces.Count);
            foreach (var e in enlaces)
            {
                Assert.IsTrue(e.VerFichaCommand.CanExecute(null));
                e.VerFichaCommand.Execute(null);
            }
            CollectionAssert.AreEqual(enlaces.Select(e => e.Producto).ToList(), abiertos);
        }

        [TestMethod]
        public void Validar_SinQuienAbraLaFicha_ElEnlaceNoHaceNada()
        {
            var servicio = A.Fake<IServicioAsesor>();
            var vm = new ValidacionAsesorViewModel(Validacion(), servicio, new EstadoAsesor(servicio));
            Assert.IsTrue(vm.RecomendarEnlaces.Concat(vm.EvitarEnlaces).Concat(vm.RespuestaEnlaces).All(e => !e.VerFichaCommand.CanExecute(null)));
        }
    }

}

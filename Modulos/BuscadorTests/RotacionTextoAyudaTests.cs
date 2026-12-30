using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using System.Net;
using System.Net.Http;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>El texto de fondo de la barra que rota con ejemplos y las respuestas de un tipo desconocido (Carlos 30/12/26).</summary>
    [TestClass]
    public class RotacionTextoAyudaTests
    {
        private const string INICIAL = "Busque una pantalla, un producto, un vídeo o haga una pregunta técnica";

        /// <summary>El reloj simulado: cada <see cref="Pasa"/> es un intervalo entero, y solo cuenta si está en marcha.</summary>
        private sealed class Reloj : ITemporizadorRotacion
        {
            public event EventHandler Tic;
            public bool EnMarcha { get; private set; }
            public int Inicios { get; private set; }
            public TimeSpan Intervalo { get; private set; }
            public bool AlguienEscucha => Tic != null;

            public void Iniciar(TimeSpan intervalo)
            {
                EnMarcha = true;
                Inicios++;
                Intervalo = intervalo;
            }

            public void Parar() => EnMarcha = false;

            public void Pasa()
            {
                if (EnMarcha)
                {
                    TicSuelto();
                }
            }

            /// <summary>Un tic que ya estaba en la cola cuando se paró.</summary>
            public void TicSuelto() => Tic?.Invoke(this, EventArgs.Empty);
        }

        private static (RotacionTextoAyuda, Reloj) Montar(params string[] ejemplos)
        {
            var rotacion = new RotacionTextoAyuda(INICIAL, n => 0);
            var reloj = new Reloj();
            rotacion.Enganchar(reloj);
            rotacion.SeVe = true;
            rotacion.PonerEjemplos(ejemplos);
            return (rotacion, reloj);
        }

        private static InicioAsesorViewModel Inicio(IServicioAsesor servicio)
            => new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => CatalogoMenu.Vacio, null, null,
                (ms, ct) => Task.CompletedTask);

        [TestMethod]
        public void Secuencia_InicialEjemploInicialOtroEjemplo_CadaDosSegundos()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar("¿Uno?", "¿Dos?");
            var vistos = new List<string> { r.Texto };
            for (int i = 0; i < 4; i++)
            {
                reloj.Pasa();
                vistos.Add(r.Texto);
            }

            CollectionAssert.AreEqual(new[] { INICIAL, "Ejemplo: ¿Uno?", INICIAL, "Ejemplo: ¿Dos?", INICIAL }, vistos);
            Assert.AreEqual(TimeSpan.FromSeconds(2), reloj.Intervalo);
        }

        [TestMethod]
        public void CambioDeTexto_AvisaALaVista()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar("¿Uno?");
            var avisos = new List<string>();
            r.PropertyChanged += (s, e) => avisos.Add(e.PropertyName);
            reloj.Pasa();
            CollectionAssert.Contains(avisos, nameof(RotacionTextoAyuda.Texto));
        }

        [TestMethod]
        public void ListaAgotada_SeBarajaSinRepetirSeguido_YSalenTodos()
        {
            foreach (Func<int, int> azar in new Func<int, int>[] { n => 0, n => n - 1, new Random(7).Next })
            {
                var r = new RotacionTextoAyuda(INICIAL, azar);
                var reloj = new Reloj();
                r.Enganchar(reloj);
                r.SeVe = true;
                r.PonerEjemplos(new[] { "a", "b", "c" });
                var ejemplos = new List<string>();
                while (ejemplos.Count < 60)
                {
                    reloj.Pasa();
                    if (r.Ejemplo != null)
                    {
                        ejemplos.Add(r.Ejemplo);
                    }
                }
                for (int i = 1; i < ejemplos.Count; i++)
                {
                    Assert.AreNotEqual(ejemplos[i - 1], ejemplos[i], $"Repetido en la vuelta {i}");
                }
                for (int i = 0; i < ejemplos.Count; i += 3)
                {
                    CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, ejemplos.GetRange(i, 3));
                }
            }
        }

        [TestMethod]
        public void ConTexto_SePara_YAlVaciarSigueDesdeElInicial()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar("¿Uno?", "¿Dos?");
            reloj.Pasa();

            r.CajaVacia = false;
            Assert.IsFalse(reloj.EnMarcha);
            reloj.TicSuelto();
            Assert.AreEqual(INICIAL, r.Texto);

            r.CajaVacia = true;
            Assert.IsTrue(reloj.EnMarcha);
            Assert.AreEqual(INICIAL, r.Texto);
            reloj.Pasa();
            Assert.AreEqual("Ejemplo: ¿Dos?", r.Texto);
        }

        [TestMethod]
        public void VentanaInactiva_SePara_YAlVolverSigue()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar("¿Uno?");
            r.SeVe = false;
            Assert.IsFalse(reloj.EnMarcha);
            r.CajaVacia = false;
            r.CajaVacia = true;
            Assert.IsFalse(reloj.EnMarcha, "Vaciar la caja no la pone en marcha si no se ve");
            r.SeVe = true;
            Assert.IsTrue(reloj.EnMarcha);
        }

        [TestMethod]
        public void SinEjemplos_FijoEnElInicial_YSinReloj()
        {
            foreach (string[] ejemplos in new[] { Array.Empty<string>(), new[] { "", "  ", null } })
            {
                (RotacionTextoAyuda r, Reloj reloj) = Montar(ejemplos);
                reloj.TicSuelto();
                Assert.AreEqual(INICIAL, r.Texto);
                Assert.AreEqual(0, reloj.Inicios);
            }
        }

        [TestMethod]
        public void Soltar_ParaYSuelta_YSePuedeRepetir()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar("¿Uno?");
            r.Soltar();
            r.Soltar();
            Assert.IsFalse(reloj.EnMarcha);
            Assert.IsFalse(reloj.AlguienEscucha);
            r.CajaVacia = false; // el ViewModel sigue vivo sin vista
            r.CajaVacia = true;

            var otro = new Reloj();
            r.Enganchar(otro);
            Assert.IsTrue(otro.EnMarcha, "Al volver a cargarse la vista, sigue");
        }

        [TestMethod]
        public void Ejemplos_EnUnaLineaYSinRepetidos()
        {
            (RotacionTextoAyuda r, Reloj reloj) = Montar(" ¿Qué crema\r\n  le doy? ", "¿QUÉ CREMA LE DOY?");
            reloj.Pasa();
            Assert.AreEqual("Ejemplo: ¿Qué crema le doy?", r.Texto);
        }

        [TestMethod]
        public async Task Barra_PideLosEjemplosUnaVez_YLosEnsena()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Ejemplos(20)).Returns(Task.FromResult<IReadOnlyList<string>>(new[] { "¿Uno?" }));
            InicioAsesorViewModel vm = Inicio(servicio);
            var reloj = new Reloj();
            vm.RotacionAyuda.Enganchar(reloj);
            vm.RotacionAyuda.SeVe = true;

            await vm.CargarEjemplosAsync();
            await vm.CargarEjemplosAsync();
            A.CallTo(() => servicio.Ejemplos(A<int>._)).MustHaveHappenedOnceExactly();

            reloj.Pasa();
            Assert.AreEqual("Ejemplo: ¿Uno?", vm.RotacionAyuda.Texto);
            vm.Texto = "crema";
            Assert.IsFalse(reloj.EnMarcha);
            vm.Cancelar();
            Assert.IsTrue(reloj.EnMarcha);
        }

        [TestMethod]
        public async Task Barra_SiLaLlamadaFalla_TextoFijo()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Ejemplos(A<int>._)).ThrowsAsync(new InvalidOperationException("x"));
            InicioAsesorViewModel vm = Inicio(servicio);
            var reloj = new Reloj();
            vm.RotacionAyuda.Enganchar(reloj);
            vm.RotacionAyuda.SeVe = true;

            await vm.CargarEjemplosAsync();

            Assert.AreEqual(INICIAL, vm.RotacionAyuda.Texto);
            Assert.IsFalse(reloj.EnMarcha);
            Assert.IsNull(vm.Error);
        }

        [TestMethod]
        public async Task AceptarEjemplo_LoEscribeSinPreguntarlo_SoloSiSeVe()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Ejemplos(A<int>._)).Returns(Task.FromResult<IReadOnlyList<string>>(new[] { "¿Qué crema le doy?" }));
            InicioAsesorViewModel vm = Inicio(servicio);
            var reloj = new Reloj();
            vm.RotacionAyuda.Enganchar(reloj);
            vm.RotacionAyuda.SeVe = true;
            await vm.CargarEjemplosAsync();

            Assert.IsFalse(vm.AceptarEjemplo(), "Con el texto inicial no hay nada que aceptar");
            reloj.Pasa();
            Assert.IsTrue(vm.AceptarEjemplo());

            Assert.AreEqual("¿Qué crema le doy?", vm.Texto);
            Assert.AreEqual(TipoSugerenciaInicio.Preguntar, vm.Seleccionada.Tipo, "Intro lo pregunta");
            Assert.IsFalse(vm.AceptarEjemplo(), "Con texto, la flecha es la de siempre");
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).MustNotHaveHappened();
        }

        #region Servicio

        private static (ServicioAsesor, ServicioAsesorTests.Grabador) Servicio(HttpStatusCode estado, string cuerpo)
        {
            var grabador = new ServicioAsesorTests.Grabador(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._)).ReturnsLazily(() => new HttpClient(grabador) { BaseAddress = new Uri("https://api/api/") });
            return (new ServicioAsesor(fabrica), grabador);
        }

        [TestMethod]
        public async Task Servicio_RutaYLectura()
        {
            (ServicioAsesor servicio, ServicioAsesorTests.Grabador grabador) = Servicio(HttpStatusCode.OK, "{\"Ejemplos\":[\"¿Uno?\",\"¿Dos?\"]}");
            CollectionAssert.AreEqual(new[] { "¿Uno?", "¿Dos?" }, (await servicio.Ejemplos(20)).ToArray());
            Assert.AreEqual("https://api/api/Buscador/Asesor/Ejemplos?maximo=20", grabador.Peticiones[0].Url);
        }

        [TestMethod]
        public async Task Servicio_404_403_VacioOIlegible_ListaVacia()
        {
            foreach ((HttpStatusCode estado, string cuerpo) in new[]
            {
                (HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found\"}"), (HttpStatusCode.Forbidden, "\"No\""),
                (HttpStatusCode.InternalServerError, "x"), (HttpStatusCode.NoContent, null), (HttpStatusCode.OK, "{}"),
                (HttpStatusCode.OK, "{\"Ejemplos\":null}"), (HttpStatusCode.OK, "<html>")
            })
            {
                (ServicioAsesor servicio, _) = Servicio(estado, cuerpo);
                Assert.AreEqual(0, (await servicio.Ejemplos(20)).Count, $"{estado} {cuerpo}");
            }
        }

        #endregion

        #region Respuesta de un tipo desconocido

        private static TurnoAsesorViewModel Turno(RespuestaAsesorModel respuesta)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            estado.ActualizarTotal(1);
            var turno = new TurnoAsesorViewModel("24344", servicio, estado, _ => { }, _ => Task.CompletedTask);
            turno.PonerRespuesta(respuesta);
            return turno;
        }

        [TestMethod]
        public async Task TipoDesconocido_EnsenaElAviso_AunqueLoDemasVengaANull()
        {
            (ServicioAsesor servicio, _) = Servicio(HttpStatusCode.OK, "{\"Charla\":null,\"Mensaje\":null,\"Tipo\":\"loQueSea\",\"Opciones\":null," +
                "\"SegunRespuesta\":null,\"Nombrados\":null,\"Respuesta\":null,\"Puntos\":null,\"Aviso\":\"El producto 24344 (ESMALTE) está anulado.\"}");

            TurnoAsesorViewModel turno = Turno(await servicio.Preguntar(new PreguntaAsesorModel { Pregunta = "24344" }));

            Assert.IsTrue(turno.HayRespuesta);
            Assert.IsTrue(turno.HayAviso);
            Assert.AreEqual("El producto 24344 (ESMALTE) está anulado.", turno.Aviso);
            Assert.IsFalse(turno.HayError || turno.HayTarjetas || turno.HayTextoRespuesta || turno.HayPreguntaClave || turno.JuegoVisible || turno.EsRecomendar);
        }

        [TestMethod]
        public void TipoDesconocido_SinNada_NoQuedaEnBlanco_YConRespuestaLaEnsena()
        {
            Assert.AreEqual(ReglasPantallaAsesor.TEXTO_SIN_RESPUESTA, Turno(new RespuestaAsesorModel { Tipo = "loQueSea" }).Aviso);
            TurnoAsesorViewModel conRespuesta = Turno(new RespuestaAsesorModel { Tipo = "loQueSea", Respuesta = "Está anulado." });
            Assert.IsTrue(conRespuesta.HayTextoRespuesta);
            Assert.IsFalse(conRespuesta.HayAviso);
            Assert.IsFalse(Turno(new RespuestaAsesorModel { Tipo = "recomendar" }).HayAviso, "Los de siempre no cambian");
            Assert.IsTrue(Turno(new RespuestaAsesorModel()).EsRecomendar, "Sin tipo (respuestas antiguas) es recomendar");
        }

        #endregion
    }
}

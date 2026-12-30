using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// La carta «¿Es correcta esta respuesta?» mezclada entre los retos, su pestaña de supervisión y lo nuevo de Preguntar («noEsPregunta» con
    /// su producto y por qué no suma punto). Carlos 30/12/26.
    /// </summary>
    [TestClass]
    public class VerificacionesAsesorTests
    {
        private const string MOTIVO = "Ese producto no lleva ácido";

        internal static CartaVerificacionModel Carta(int mensaje = 128, bool decide = false) => new CartaVerificacionModel
        {
            Mensaje = mensaje,
            Titulo = "¿Es correcta esta respuesta?",
            Pregunta = "¿Se puede usar el peeling en una piel con rosácea?",
            Respuesta = "No es recomendable. Con rosácea conviene evitar los ácidos y elegir una limpieza calmante.",
            Nombrados = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "40123", Nombre = "Limpiadora calmante" } },
            MinimoMotivo = 15,
            PuntosPosibles = 5,
            Decide = decide
        };

        private static RetoAsesorModel UnReto(int mensaje = 97) => new RetoAsesorModel
        {
            Mensaje = mensaje,
            Pregunta = "¿Qué recomendaría?",
            Opciones = new List<ProductoAsesorModel> { new ProductoAsesorModel { Producto = "1", Nombre = "Uno" } }
        };

        private static (AsesorViewModel, IServicioAsesor, IServicioNavegacion) Pestana()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            A.CallTo(() => servicio.SiguienteVerificacion(A<bool>._, A<int?>._)).Returns(Task.FromResult<CartaVerificacionModel>(null));
            A.CallTo(() => servicio.Reto(A<bool>._)).Returns(UnReto());
            var estado = new EstadoAsesor(servicio);
            estado.Actualizar(new MarcadorAsesorModel { Yo = new YoMarcadorModel { Usuario = "u", Puntos = 10 } });
            return (new AsesorViewModel(servicio, estado, navegacion, null, (e, c) => { }, a => a()), servicio, navegacion);
        }

        private static (VerificacionAsesorViewModel, IServicioAsesor, EstadoAsesor) UnaCarta(bool decide = false)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            return (new VerificacionAsesorViewModel(Carta(decide: decide), servicio, estado, p => { }), servicio, estado);
        }

        #region Servicio

        private static (ServicioAsesor, List<(string Metodo, string Url, string Cuerpo)>) Servicio(HttpStatusCode estado, string cuerpo)
        {
            var peticiones = new List<(string, string, string)>();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            HttpClient Cliente() => new HttpClient(new Respondedor(peticiones, estado, cuerpo)) { BaseAddress = new Uri("https://api/api/") };
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(Cliente);
            A.CallTo(() => fabrica.CrearSinReintentos(A<TimeSpan>._)).ReturnsLazily(Cliente);
            return (new ServicioAsesor(fabrica), peticiones);
        }

        private sealed class Respondedor : HttpMessageHandler
        {
            private readonly List<(string, string, string)> _peticiones;
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;

            public Respondedor(List<(string, string, string)> peticiones, HttpStatusCode estado, string cuerpo)
            {
                _peticiones = peticiones;
                _estado = estado;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage p, CancellationToken c)
            {
                _peticiones.Add((p.Method.Method, p.RequestUri.ToString(), p.Content == null ? null : await p.Content.ReadAsStringAsync(c)));
                return new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo ?? string.Empty) };
            }
        }

        [TestMethod]
        public async Task Servicio_Siguiente_200_YLasRutas()
        {
            (ServicioAsesor servicio, var peticiones) = Servicio(HttpStatusCode.OK,
                "{\"Mensaje\":128,\"Titulo\":\"¿Es correcta esta respuesta?\",\"Pregunta\":\"p\",\"Respuesta\":\"r\",\"Sabe\":\"parte\"," +
                "\"Nombrados\":[{\"Producto\":\"40123\",\"Nombre\":\"Crema\",\"Disponible\":2,\"Precio\":9.5}],\"MinimoMotivo\":15,\"PuntosPosibles\":5,\"Decide\":true}");

            CartaVerificacionModel carta = await servicio.SiguienteVerificacion(mezcla: true);
            _ = await servicio.SiguienteVerificacion(mezcla: false, salvo: 128);
            _ = await servicio.SiguienteVerificacion(mezcla: true, salvo: 128);

            Assert.AreEqual(128, carta.Mensaje);
            Assert.IsTrue(carta.Decide);
            Assert.AreEqual("40123", carta.Nombrados.Single().Producto);
            const string BASE = "https://api/api/Buscador/Asesor/Verificaciones/Siguiente";
            CollectionAssert.AreEqual(new[] { BASE + "?mezcla=true", BASE + "?salvo=128", BASE + "?mezcla=true&salvo=128" },
                peticiones.Select(p => p.Url).ToArray());
        }

        [DataTestMethod]
        [DataRow(204, null)]
        [DataRow(404, "\"No existe.\"")]
        [DataRow(503, "{\"error\":{\"code\":\"BUSCADOR_ASESOR_VERIFICACIONES_SIN_TABLAS\",\"message\":\"Falta el script.\"}}")]
        [DataRow(500, "<html>")]
        [DataRow(200, "{\"Mensaje\":128,\"Pregunta\":\"p\",\"Respuesta\":\"\"}")]
        public async Task Servicio_Siguiente_SiNoHayONoSePuedeLeer_EsNull(int estado, string cuerpo)
        {
            (ServicioAsesor servicio, _) = Servicio((HttpStatusCode)estado, cuerpo);
            Assert.IsNull(await servicio.SiguienteVerificacion(mezcla: true));
        }

        [TestMethod]
        public async Task Servicio_Votar_200_Y409()
        {
            (ServicioAsesor servicio, var peticiones) = Servicio(HttpStatusCode.OK,
                "{\"Mensaje\":128,\"Estado\":\"SinVerificar\",\"Puntos\":{\"Ganados\":2,\"Total\":57,\"Motivo\":null},\"Texto\":\"Gracias.\"}");
            RespuestaVerificacionModel r = await servicio.VotarVerificacion(128, new VotoVerificacionModel { Voto = VotosVerificacion.EN_PARTE, Motivo = MOTIVO });
            Assert.AreEqual(57, r.Puntos.Total);
            Assert.AreEqual("Gracias.", r.Texto);
            Assert.AreEqual(("POST", "https://api/api/Buscador/Asesor/Verificaciones/128/Votar"), (peticiones[0].Metodo, peticiones[0].Url));
            JObject cuerpo = JObject.Parse(peticiones[0].Cuerpo);
            Assert.AreEqual("EnParte", (string)cuerpo["Voto"]);
            Assert.AreEqual(MOTIVO, (string)cuerpo["Motivo"]);

            (ServicioAsesor repetido, _) = Servicio(HttpStatusCode.Conflict, "{\"error\":{\"code\":\"VERIFICACION_YA_VOTADA\",\"message\":\"Ya la contestó.\"}}");
            AsesorApiException ex = await Assert.ThrowsExactlyAsync<AsesorApiException>(() => repetido.VotarVerificacion(128, new VotoVerificacionModel { Voto = "Si" }));
            Assert.AreEqual((409, "VERIFICACION_YA_VOTADA", "Ya la contestó."), (ex.Estado, ex.Codigo, ex.Message));
        }

        [TestMethod]
        public async Task Servicio_Supervision_LasRutas_YElPorcentajeNull()
        {
            (ServicioAsesor servicio, var peticiones) = Servicio(HttpStatusCode.OK, "{\"Encendido\":true,\"Dudas\":4,\"PorcentajeCorrectas\":null}");
            ResumenVerificacionesModel resumen = await ((IServicioGestionAsesor)servicio).ResumenVerificaciones();
            Assert.IsNull(resumen.PorcentajeCorrectas);
            Assert.AreEqual("https://api/api/Buscador/Asesor/Verificaciones/Resumen", peticiones[0].Url);
            Assert.AreEqual("Buscador/Asesor/Verificaciones/EnRevision?estado=Incorrecta", ServicioAsesor.RutaVerificaciones("Incorrecta"));
            Assert.AreEqual("Buscador/Asesor/Verificaciones/EnRevision", ServicioAsesor.RutaVerificaciones(null));
        }

        #endregion

        #region La carta

        [DataTestMethod]
        [DataRow(VotosVerificacion.SI)]
        [DataRow(VotosVerificacion.NO_LO_SE)]
        public async Task Carta_SiYNoLoSe_SeEnvianAlMomento(string voto)
        {
            (VerificacionAsesorViewModel vm, IServicioAsesor servicio, EstadoAsesor estado) = UnaCarta();
            A.CallTo(() => servicio.VotarVerificacion(128, A<VotoVerificacionModel>._)).Returns(new RespuestaVerificacionModel
            {
                Texto = "Gracias: la respuesta queda verificada.",
                Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 57 }
            });

            await vm.ElegirAsync(voto);

            A.CallTo(() => servicio.VotarVerificacion(128, A<VotoVerificacionModel>.That.Matches(v => v.Voto == voto && v.Motivo == null))).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Cerrada);
            Assert.AreEqual("Gracias: la respuesta queda verificada.", vm.TextoResultado);
            Assert.AreEqual("+2", vm.PuntosAnimados);
            Assert.AreEqual(57, estado.Total);
            Assert.IsFalse(vm.SiCommand.CanExecute(null));
        }

        [DataTestMethod]
        [DataRow(VotosVerificacion.NO)]
        [DataRow(VotosVerificacion.EN_PARTE)]
        public async Task Carta_NoYEnParte_PidenElMotivoAntesDeEnviar(string voto)
        {
            (VerificacionAsesorViewModel vm, IServicioAsesor servicio, _) = UnaCarta();
            Assert.IsFalse(vm.PideMotivo);

            await vm.ElegirAsync(voto);
            Assert.IsTrue(vm.PideMotivo);
            Assert.IsFalse(vm.EnviarCommand.CanExecute(null));
            vm.Motivo = "   corto     ";
            Assert.AreEqual("5 de 15 caracteres como mínimo", vm.TextoContador, "Los espacios de más no cuentan");
            await vm.EnviarAsync(voto);
            A.CallTo(() => servicio.VotarVerificacion(A<int>._, A<VotoVerificacionModel>._)).MustNotHaveHappened();

            vm.Motivo = "  " + MOTIVO + " ";
            Assert.AreEqual($"{MOTIVO.Length} de 500", vm.TextoContador);
            Assert.IsTrue(vm.EnviarCommand.CanExecute(null));
            await vm.EnviarCommand.ExecuteAsync(null);
            A.CallTo(() => servicio.VotarVerificacion(128, A<VotoVerificacionModel>.That.Matches(v => v.Voto == voto && v.Motivo == MOTIVO))).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.PideMotivo);
        }

        [TestMethod]
        public async Task Carta_CambiaDeNoASi_NoMandaElMotivoDelNo()
        {
            (VerificacionAsesorViewModel vm, IServicioAsesor servicio, _) = UnaCarta();
            await vm.ElegirAsync(VotosVerificacion.NO);
            vm.Motivo = MOTIVO;
            await vm.ElegirAsync(VotosVerificacion.SI);
            A.CallTo(() => servicio.VotarVerificacion(128, A<VotoVerificacionModel>.That.Matches(v => v.Voto == "Si" && v.Motivo == null))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Carta_400_SeDiceEnLaCartaYSePuedeCorregir()
        {
            (VerificacionAsesorViewModel vm, IServicioAsesor servicio, _) = UnaCarta();
            A.CallTo(() => servicio.VotarVerificacion(A<int>._, A<VotoVerificacionModel>._)).ThrowsAsync(new AsesorApiException(400, null, "Explique en una línea qué no es correcto."));
            await vm.ElegirAsync(VotosVerificacion.NO);
            vm.Motivo = MOTIVO;
            await vm.EnviarAsync(VotosVerificacion.NO);
            Assert.AreEqual("Explique en una línea qué no es correcto.", vm.Error);
            Assert.IsFalse(vm.Cerrada);
            Assert.IsTrue(vm.PuedeEnviar);
            Assert.AreEqual(MOTIVO, vm.Motivo);

            await vm.ElegirAsync(VotosVerificacion.SI);
            Assert.IsNull(vm.Elegido, "No ha llegado: el botón no se queda marcado");
            Assert.IsTrue(vm.PuedeVotar);
        }

        [TestMethod]
        public void Carta_DecideYEnlaces()
        {
            Assert.AreEqual("Su respuesta decide.", UnaCarta(decide: true).Item1.TextoDecide);
            Assert.AreEqual(string.Empty, UnaCarta().Item1.TextoDecide);
            string abierta = null;
            var vm = new VerificacionAsesorViewModel(Carta(), A.Fake<IServicioAsesor>(), null, p => abierta = p);
            Assert.AreEqual("Limpiadora calmante (Ref. 40123)", vm.Productos.Single().Texto);
            vm.Productos.Single().VerFichaCommand.Execute(null);
            Assert.AreEqual("40123", abierta);
        }

        #endregion

        #region Mezclada con los retos

        [TestMethod]
        public async Task Mezcla_ConCarta_SaleLaCarta_YDespuesElRetoQueTocaba()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SiguienteVerificacion(true, null)).Returns(Carta());

            await vm.CargarRetoAsync(otro: true);

            Assert.IsTrue(vm.EnVerificacion);
            Assert.IsFalse(vm.EnReto);
            Assert.IsFalse(vm.SinTurnos);
            Assert.AreEqual(128, vm.Verificacion.Mensaje);
            A.CallTo(() => servicio.Reto(A<bool>._)).MustNotHaveHappened();

            vm.SeguirTrasVerificarCommand.Execute(null);
            Assert.IsTrue(vm.EnReto);
            Assert.IsFalse(vm.EnVerificacion);
            Assert.IsNull(vm.Verificacion);
            A.CallTo(() => servicio.SiguienteVerificacion(true, 128)).MustHaveHappenedOnceExactly();
            A.CallTo(() => servicio.Reto(true)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Mezcla_SinCarta_OSiFalla_ElRetoComoSiempre()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            await vm.CargarRetoAsync(otro: false);
            Assert.IsTrue(vm.EnReto);
            Assert.AreEqual(97, vm.Turnos.Single().Mensaje);

            A.CallTo(() => servicio.SiguienteVerificacion(A<bool>._, A<int?>._)).ThrowsAsync(new InvalidOperationException());
            await vm.CargarRetoAsync(otro: true);
            Assert.IsTrue(vm.EnReto);
            Assert.AreEqual(1, vm.Turnos.Count);
        }

        [TestMethod]
        public async Task Otra_PideOtraSalvoEsa_YSiNoHayLaDeja()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SiguienteVerificacion(true, null)).Returns(Carta());
            A.CallTo(() => servicio.SiguienteVerificacion(false, 128)).Returns(Carta(129));
            await vm.CargarRetoAsync(otro: false);

            vm.OtraVerificacionCommand.Execute(null);
            Assert.AreEqual(129, vm.Verificacion.Mensaje);

            vm.OtraVerificacionCommand.Execute(null);
            Assert.AreEqual(129, vm.Verificacion.Mensaje);
            StringAssert.StartsWith(vm.AvisoVerificacion, "Ahora mismo no hay ninguna otra");
        }

        [DataTestMethod]
        [DataRow("VERIFICACION_YA_VOTADA")]
        [DataRow("VERIFICACION_CERRADA")]
        [DataRow("VERIFICACIONES_APAGADAS")]
        public async Task Un409_DiceElMensajeYPideLaSiguiente(string codigo)
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SiguienteVerificacion(true, null)).Returns(Carta());
            A.CallTo(() => servicio.VotarVerificacion(128, A<VotoVerificacionModel>._)).ThrowsAsync(new AsesorApiException(409, codigo, "Ya está decidida."));
            await vm.CargarRetoAsync(otro: false);

            await vm.Verificacion.ElegirAsync(VotosVerificacion.SI);

            Assert.IsTrue(vm.EnReto, "No quedaba otra carta: el reto");
            Assert.AreEqual("Ya está decidida.", vm.AvisoVerificacion);
            await vm.CargarRetoAsync(otro: true);
            Assert.IsNull(vm.AvisoVerificacion);
        }

        [TestMethod]
        public async Task PreguntarOPasarAValidar_SaleDeLaCarta()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SiguienteVerificacion(true, null)).Returns(Carta());
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Returns(Task.FromResult<ValidacionAsesorModel>(null));
            A.CallTo(() => servicio.Trivial(A<string>._)).Returns(Task.FromResult<TrivialAsesorModel>(null));
            await vm.CargarRetoAsync(otro: false);
            await vm.CargarValidacionAsync(otra: false);
            Assert.IsFalse(vm.EnVerificacion);
            Assert.IsTrue(vm.EnValidacion);

            await vm.CargarRetoAsync(otro: false);
            Assert.IsTrue(vm.EnVerificacion);
            Assert.IsFalse(vm.EnValidacion);
            await vm.PreguntarAsync("una pregunta de verdad");
            Assert.IsFalse(vm.EnVerificacion);
            Assert.AreEqual(1, vm.Turnos.Count);
        }

        #endregion

        [TestMethod]
        public void DesdeLaPortada_SaleElRetoQueEnsena_YSeMezclaDesdeElSiguiente()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SiguienteVerificacion(true, null)).Returns(Carta());

            vm.AlLlegar(new ParametrosNavegacion { { InicioAsesorViewModel.PARAMETRO_MODO, InicioAsesorViewModel.MODO_RETO } });

            Assert.IsTrue(vm.EnReto);
            Assert.AreEqual(97, vm.Turnos.Single().Mensaje);
            A.CallTo(() => servicio.SiguienteVerificacion(A<bool>._, A<int?>._)).MustNotHaveHappened();
            A.CallTo(() => servicio.Reto(false)).MustHaveHappenedOnceExactly();

            vm.OtroRetoCommand.Execute(null);
            Assert.IsTrue(vm.EnVerificacion);
        }

        #region Respuestas en revisión para las formadoras

        private static async Task<(AsesorViewModel, IServicioAsesor)> Llegada(bool esFormadora, List<VerificacionModel> enRevision)
        {
            (AsesorViewModel vm, IServicioAsesor servicio, _) = Pestana();
            A.CallTo(() => servicio.SoyFormadora()).Returns(new SoyFormadoraModel { EsFormadora = esFormadora });
            A.CallTo(() => servicio.RespuestasEnRevision()).Returns(Task.FromResult(enRevision));
            await vm.ContarDudasAsync();
            await vm.LeerRevisionAsync();
            return (vm, servicio);
        }

        [TestMethod]
        public async Task Formadora_VeLasRespuestasEnRevision_YSaleAlPreguntar()
        {
            (AsesorViewModel vm, _) = await Llegada(esFormadora: true, EnRevisionEjemplo());
            Assert.IsTrue(vm.PuedeVerRevision);
            Assert.AreEqual("Respuestas en revisión (1)", vm.TextoBotonRevision);

            vm.VerRevisionCommand.Execute(null);
            Assert.IsTrue(vm.ViendoRevision);
            Assert.IsFalse(vm.SinTurnos);
            Assert.AreEqual(2, vm.EnRevision.Single().Votos.Count);

            await vm.CargarRetoAsync(otro: true);
            Assert.IsFalse(vm.ViendoRevision);
            vm.VerRevisionCommand.Execute(null);
            Assert.IsFalse(vm.EnReto);
            vm.NuevaPregunta();
            Assert.IsFalse(vm.ViendoRevision);
        }

        [TestMethod]
        public async Task SinSerFormadora_OSiLaApiNoLaDeja_NoSeEnsenaLaEntrada()
        {
            (AsesorViewModel otro, IServicioAsesor servicio) = await Llegada(esFormadora: false, EnRevisionEjemplo());
            Assert.IsFalse(otro.PuedeVerRevision);
            A.CallTo(() => servicio.RespuestasEnRevision()).MustNotHaveHappened();

            (AsesorViewModel sinPermiso, _) = await Llegada(esFormadora: true, null);
            Assert.IsFalse(sinPermiso.PuedeVerRevision);
            sinPermiso.VerRevisionCommand.Execute(null);
            Assert.IsFalse(sinPermiso.ViendoRevision);

            (AsesorViewModel vacia, _) = await Llegada(esFormadora: true, new List<VerificacionModel>());
            Assert.IsTrue(vacia.PuedeVerRevision && vacia.SinRevision);
        }

        [TestMethod]
        public async Task Servicio_EnRevision_ConSuRuta_YCualquierErrorEsNull()
        {
            (ServicioAsesor servicio, var peticiones) = Servicio(HttpStatusCode.OK, "[{\"Mensaje\":128,\"Estado\":\"EnRevision\"}]");
            Assert.AreEqual(128, (await servicio.RespuestasEnRevision()).Single().Mensaje);
            Assert.AreEqual("https://api/api/Buscador/Asesor/Verificaciones/EnRevision", peticiones.Single().Url);
            foreach (int estado in new[] { 403, 404, 503 })
            {
                Assert.IsNull(await Servicio((HttpStatusCode)estado, "\"No.\"").Item1.RespuestasEnRevision());
            }
        }

        #endregion

        #region «noEsPregunta» y por qué no suma punto

        internal static RespuestaAsesorModel NoEsPregunta(ProductoBuscadoModel producto) => new RespuestaAsesorModel
        {
            Tipo = "noEsPregunta",
            Aviso = "Ha escrito solo una referencia. Escriba una pregunta para el asesor.",
            ProductoBuscado = producto,
            Puntos = new PuntosPreguntaModel { Ganados = 0, Total = 10, Motivo = "No suma punto: escriba una pregunta con al menos 15 caracteres y dos palabras." }
        };

        [TestMethod]
        public async Task NoEsPregunta_ConProducto_AbreSuFicha()
        {
            (AsesorViewModel vm, IServicioAsesor servicio, IServicioNavegacion navegacion) = Pestana();
            A.CallTo(() => servicio.Trivial(A<string>._)).Returns(Task.FromResult<TrivialAsesorModel>(null));
            A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._))
                .Returns(NoEsPregunta(new ProductoBuscadoModel { Producto = "24344 ", Nombre = "Crema" }));
            await vm.PreguntarAsync("24344");

            TurnoAsesorViewModel turno = vm.Turnos.Single();
            Assert.IsTrue(turno.HayAviso);
            Assert.IsFalse(turno.JuegoVisible);
            Assert.AreEqual("Abrir la ficha de Crema (Ref. 24344)", turno.ProductoBuscado.Texto);
            StringAssert.StartsWith(turno.TextoMotivoPuntos, "No suma punto");
            turno.ProductoBuscado.VerFichaCommand.Execute(null);
            Assert.AreEqual(1, Fake.GetCalls(navegacion).Count());
        }

        [TestMethod]
        public void NoEsPregunta_AnuladoOSinProducto_SoloElAviso()
        {
            foreach (ProductoBuscadoModel producto in new[] { null, new ProductoBuscadoModel { Producto = "24344", Nombre = "Crema", Anulado = true } })
            {
                var turno = new TurnoAsesorViewModel("24344", A.Fake<IServicioAsesor>(), new EstadoAsesor(A.Fake<IServicioAsesor>()), p => { }, null);
                turno.PonerRespuesta(NoEsPregunta(producto));
                Assert.IsFalse(turno.HayProductoBuscado);
                Assert.IsTrue(turno.HayAviso);
            }
        }

        [TestMethod]
        public void NoEsPregunta_UnTrivialObligatorioNoRetieneElAviso()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            var estado = new EstadoAsesor(servicio);
            var turno = new TurnoAsesorViewModel("24344", servicio, estado, p => { }, null) { Esperando = true };
            Assert.IsTrue(turno.PonerTrivial(new TrivialAsesorViewModel(new TrivialAsesorModel { Id = 7, Afirmacion = "x", Obligatorio = true }, servicio, estado)));

            Assert.IsTrue(turno.RecibirRespuesta(NoEsPregunta(null)));

            Assert.IsFalse(turno.RespuestaRetenida);
            Assert.IsTrue(turno.HayAviso);
            Assert.IsFalse(turno.HayTrivial);
        }

        #endregion

        #region Supervisión

        internal static ResumenVerificacionesModel ResumenEjemplo() => new ResumenVerificacionesModel
        {
            Encendido = true, Dudas = 40, SinVerificar = 20, SinVerificarSoloDirectora = 3, VerificadasPorCompaneros = 9, Confirmadas = 3, EnRevision = 7,
            Incorrectas = 1, PorcentajeCorrectas = 92.3m
        };

        internal static List<VerificacionModel> EnRevisionEjemplo() => new List<VerificacionModel>
        {
            new VerificacionModel
            {
                Mensaje = 128, Estado = "EnRevision", DecididaPor = "Votos", Seguridad = true, Pregunta = Carta().Pregunta, Respuesta = Carta().Respuesta,
                FechaPregunta = new DateTime(2026, 12, 28), FechaEstado = new DateTime(2026, 12, 30),
                Votos = new List<VotoVerificadoModel>
                {
                    new VotoVerificadoModel { Usuario = "usuario4", Voto = "EnParte", Motivo = "Falta decir que consulte al médico", Fecha = new DateTime(2026, 12, 29) },
                    new VotoVerificadoModel { Usuario = "usuario5", Voto = "NoLoSe" }
                }
            }
        };

        private static (GestionAsesorViewModel, IServicioGestionAsesor) Gestion()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.ResumenVerificaciones()).Returns(ResumenEjemplo());
            A.CallTo(() => servicio.Verificaciones(A<string>._)).Returns(EnRevisionEjemplo());
            return (new GestionAsesorViewModel(servicio, new EstadoAsesor(A.Fake<IServicioAsesor>())), servicio);
        }

        [TestMethod]
        public void Supervision_ResumenYVotosConSuMotivo()
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion();
            vm.PestanaSeleccionada = GestionAsesorViewModel.PESTANA_VERIFICACIONES;

            Assert.AreEqual("92,3 % correctas, de 13 respuestas decididas", vm.Verificaciones.TextoPorcentaje);
            StringAssert.Contains(vm.Verificaciones.TextoResumen, "7 en revisión · 20 sin verificar (3 de seguridad");
            VerificacionFilaViewModel fila = vm.Verificaciones.Filas.Single();
            Assert.AreEqual("En revisión por votos · 30/12/2026 · preguntada el 28/12/2026", fila.TextoEstado);
            CollectionAssert.AreEqual(new[] { "usuario4: En parte. «Falta decir que consulte al médico» (29/12/2026)", "usuario5: No lo sé" }, fila.Votos.ToArray());

            vm.Verificaciones.Filtro = vm.Verificaciones.Filtros[1];
            A.CallTo(() => servicio.Verificaciones("Incorrecta")).MustHaveHappenedOnceExactly();
        }

        [DataTestMethod]
        [DataRow(404, null)]
        [DataRow(503, AsesorApiException.CODIGO_VERIFICACIONES_SIN_TABLAS)]
        public void Supervision_SinLaApiOSinTablas_LoDiceSoloEnSuPestana(int estado, string codigo)
        {
            (GestionAsesorViewModel vm, IServicioGestionAsesor servicio) = Gestion();
            A.CallTo(() => servicio.ResumenVerificaciones()).ThrowsAsync(new AsesorApiException(estado, codigo, null));
            vm.PestanaSeleccionada = GestionAsesorViewModel.PESTANA_VERIFICACIONES;
            Assert.AreEqual(ReglasVerificacion.TEXTO_NO_DISPONIBLE, vm.Verificaciones.TextoAviso);
            Assert.IsTrue(vm.ConTablas);
            Assert.IsTrue(vm.HayPermiso);
            Assert.IsTrue(string.IsNullOrEmpty(vm.Verificaciones.Error));
        }

        [TestMethod]
        public void Supervision_SinNingunaDecidida_NoInventaUnPorcentaje()
            => Assert.AreEqual("Todavía no hay ninguna respuesta decidida", ReglasVerificacion.TextoPorcentaje(new ResumenVerificacionesModel { Encendido = true, Dudas = 4 }));

        #endregion
    }
}

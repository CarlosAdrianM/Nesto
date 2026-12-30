using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>La carta «Duda técnica» de las formadoras y los apuntes negativos (Carlos 29/12/26). Datos inventados.</summary>
    [TestClass]
    public class DudaTecnicaTests
    {
        internal static DudaTecnicaModel Ejemplo(int id = 7, bool dos = true, bool decide = false) => new DudaTecnicaModel
        {
            Id = id,
            Pregunta = "¿Se puede exfoliar el mismo día?",
            Decide = decide,
            PuntosPosibles = 20,
            CriterioA = new CriterioDudaModel
            {
                Clave = "J1", Sentido = "recomendar", Que = "exfoliar suavemente antes del tratamiento", Porque = "Prepara la piel", Origen = "Juego",
                Fuente = "Afirmación de un compañero, validada por los compañeros", Necesidades = new List<string> { "limpieza" }, Zonas = new List<string> { "rostro" }
            },
            CriterioB = dos ? new CriterioDudaModel
            {
                Clave = "V-1", Sentido = "evitar", Que = "exfoliar el mismo día del tratamiento", Seguridad = "Puede irritar la piel sensible", Cita = "ese día no exfoliamos",
                Origen = "Protocolo", Fuente = "Vídeo 1, minuto 2"
            } : null
        };

        private static (DudaTecnicaViewModel, IServicioAsesor, EstadoAsesor) Carta(DudaTecnicaModel modelo = null)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.ContestarDuda(A<int>._, A<PeticionRespuestaDudaModel>._)).Returns(new ResultadoRespuestaDudaModel
            {
                Estado = "Decidida", Aplicada = true, Texto = "Gracias. Su respuesta ya se ha aplicado en el asesor.", Puntos = new PuntosPreguntaModel { Ganados = 20, Total = 65 }
            });
            var estado = new EstadoAsesor(servicio);
            return (new DudaTecnicaViewModel(modelo ?? Ejemplo(), servicio, estado), servicio, estado);
        }

        private static (AsesorViewModel, IServicioAsesor) Pestana(params DudaTecnicaModel[] dudas)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.SoyFormadora()).Returns(new SoyFormadoraModel { EsFormadora = true, Pendientes = dudas.Length });
            A.CallTo(() => servicio.DudasPendientes()).ReturnsLazily(() => Task.FromResult(dudas.ToList()));
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Returns(new ValidacionAsesorModel { Propuesta = 1, Criterio = new CriterioCartaModel { Texto = "x" } });
            return (new AsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), new SinPasosAsesorEnVivo(), (Action<Exception, string>)null, a => a()), servicio);
        }

        [TestMethod]
        public async Task EsCorrectaLaPrimera_SeEnviaAlMomento_YDaLasGraciasConLosPuntos()
        {
            (DudaTecnicaViewModel vm, IServicioAsesor servicio, EstadoAsesor estado) = Carta();
            await vm.ValePrimeraCommand.ExecuteAsync(null);
            A.CallTo(() => servicio.ContestarDuda(7, A<PeticionRespuestaDudaModel>.That.Matches(p => p.Respuesta == "ValeA" && p.Explicacion == null))).MustHaveHappenedOnceExactly();
            Assert.AreEqual("Gracias. Su respuesta ya se ha aplicado en el asesor. Ha ganado 20 puntos.", vm.TextoResultado);
            Assert.AreEqual("+20", vm.PuntosAnimados);
            Assert.AreEqual(65, estado.Total);
            Assert.IsTrue(vm.Contestada);
            Assert.IsFalse(vm.ValeSegundaCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task NingunaYNoEsContradiccion_PidenLaExplicacionAntesDeEnviar()
        {
            foreach (string respuesta in new[] { RespuestasDuda.NINGUNA, RespuestasDuda.NO_ES_CONTRADICCION })
            {
                (DudaTecnicaViewModel vm, IServicioAsesor servicio, _) = Carta();
                await vm.ElegirAsync(respuesta);
                Assert.IsTrue(vm.PideExplicacion);
                Assert.IsFalse(vm.EnviarCommand.CanExecute(null));
                await vm.EnviarAsync(respuesta);
                Assert.AreEqual(ReglasDudaTecnica.TEXTO_FALTA_EXPLICACION, vm.Error);
                A.CallTo(() => servicio.ContestarDuda(A<int>._, A<PeticionRespuestaDudaModel>._)).MustNotHaveHappened();

                vm.Explicacion = "  Depende de la piel ";
                Assert.IsTrue(vm.EnviarCommand.CanExecute(null));
                await vm.EnviarCommand.ExecuteAsync(null);
                A.CallTo(() => servicio.ContestarDuda(7, A<PeticionRespuestaDudaModel>.That.Matches(p => p.Respuesta == respuesta && p.Explicacion == "Depende de la piel")))
                    .MustHaveHappenedOnceExactly();
                Assert.IsFalse(vm.PideExplicacion);
            }
        }

        [TestMethod]
        public void UnSoloCriterio_SinSegunda_YConOtrosTextos()
        {
            (DudaTecnicaViewModel vm, _, _) = Carta(Ejemplo(dos: false));
            Assert.IsNull(vm.Segunda);
            Assert.IsFalse(vm.ValeSegundaCommand.CanExecute(null));
            Assert.AreEqual("Es correcta", vm.TextoValePrimera);
            Assert.AreEqual("No es correcta", vm.TextoNinguna);
            Assert.AreEqual("Depende del caso", vm.TextoNoEsContradiccion);
        }

        [TestMethod]
        public void Carta_TextosDeLosBotonesYDeDondeSale()
        {
            (DudaTecnicaViewModel vm, _, _) = Carta();
            CollectionAssert.AreEqual(new[] { "Es correcta la primera", "Es correcta la segunda", "Ninguna de las dos", "No es una contradicción" },
                new[] { vm.TextoValePrimera, vm.TextoValeSegunda, vm.TextoNinguna, vm.TextoNoEsContradiccion });
            Assert.AreEqual("Vídeo 1, minuto 2", vm.Segunda.Fuente);
            Assert.IsTrue(vm.Segunda.EsEvitar);
            Assert.AreEqual("limpieza · rostro", vm.Primera.Para);
            StringAssert.Contains(vm.TextoAviso, "Conteste solo si está segura");
        }

        [TestMethod]
        public async Task Errores_SinConexionSeReintenta_YaContestadaNo()
        {
            (DudaTecnicaViewModel vm, IServicioAsesor servicio, _) = Carta();
            A.CallTo(() => servicio.ContestarDuda(A<int>._, A<PeticionRespuestaDudaModel>._)).ThrowsAsync(new AsesorApiException(0, null, null));
            await vm.ElegirAsync(RespuestasDuda.VALE_A);
            Assert.IsFalse(vm.Contestada);
            Assert.IsTrue(vm.PuedeContestar);
            Assert.IsFalse(string.IsNullOrEmpty(vm.Error));
            A.CallTo(() => servicio.ContestarDuda(A<int>._, A<PeticionRespuestaDudaModel>._))
                .ThrowsAsync(new AsesorApiException(409, AsesorApiException.CODIGO_DUDA_YA_CONTESTADA, "Usted ya ha contestado esta duda."));
            await vm.ElegirAsync(RespuestasDuda.VALE_A);
            Assert.IsTrue(vm.Contestada);
            Assert.AreEqual("Usted ya ha contestado esta duda.", vm.Error);
        }

        [TestMethod]
        public async Task Validar_ConDudas_SaleAntesLaDuda_YAhoraNoPasaALoSiguiente()
        {
            (AsesorViewModel vm, IServicioAsesor servicio) = Pestana(Ejemplo(7), Ejemplo(8));
            await vm.ValidarAsync();
            Assert.IsTrue(vm.EnDuda && !vm.EnValidacion);
            Assert.AreEqual(7, vm.Duda.Modelo.Id);
            Assert.AreEqual("Duda técnica (2)", vm.TextoBotonDuda);
            A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).MustNotHaveHappened();

            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.AplazarDudaCommand).ExecuteAsync(null);
            Assert.AreEqual(8, vm.Duda.Modelo.Id);
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)vm.AplazarDudaCommand).ExecuteAsync(null);
            Assert.IsTrue(vm.EnValidacion && !vm.EnDuda && vm.Duda == null);
        }

        [TestMethod]
        public async Task Validar_SinSerFormadora_ComoSiempre_SinPedirLasDudas()
        {
            (AsesorViewModel vm, IServicioAsesor servicio) = Pestana();
            A.CallTo(() => servicio.SoyFormadora()).Returns(Task.FromResult<SoyFormadoraModel>(null));
            await vm.ValidarAsync();
            Assert.IsTrue(vm.EnValidacion && !vm.HayDudasPendientes);
            A.CallTo(() => servicio.DudasPendientes()).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Duda_AlHacerOtraPregunta_SeQuita()
        {
            (AsesorViewModel vm, _) = Pestana(Ejemplo());
            _ = await vm.CargarDudaAsync();
            Assert.IsFalse(vm.SinTurnos);
            vm.NuevaPregunta();
            Assert.IsTrue(!vm.EnDuda && vm.Duda == null && vm.SinTurnos);
        }

        [TestMethod]
        public void Apuntes_LosNegativosEnRojoConSuMotivo()
        {
            var vm = new MarcadorAsesorViewModel(new MarcadorAsesorModel { Conceptos = new List<ConceptoPuntosModel> { new ConceptoPuntosModel { Texto = "Resta", Puntos = -2 } } }, new[]
            {
                new ApuntePuntosModel { Fecha = new DateTime(2026, 12, 29), Texto = "Una formadora…", Puntos = -2, Motivo = "Una formadora (X) ha revisado su criterio" },
                new ApuntePuntosModel { Fecha = new DateTime(2026, 12, 28), Texto = "Reto", Puntos = 3 }
            });
            Assert.IsTrue(vm.HayApuntes);
            Assert.AreEqual("−2", vm.Apuntes[0].Puntos);
            Assert.IsTrue(vm.Apuntes[0].EsNegativo);
            StringAssert.StartsWith(vm.Apuntes[0].Motivo, "Una formadora (X)");
            Assert.AreEqual("+3", vm.Apuntes[1].Puntos);
            Assert.IsFalse(vm.Apuntes[1].EsNegativo);
            Assert.AreEqual("−2", vm.QueDaPuntos[0].Puntos);
        }

        [TestMethod]
        public async Task Servicio_RutasYErrores()
        {
            var grabador = new ServicioAsesorTests.Grabador(HttpStatusCode.OK, "{\"Duda\":7,\"Texto\":\"Gracias.\",\"Puntos\":{\"Ganados\":20,\"Total\":65}}");
            ServicioAsesor servicio = Servicio(grabador);
            ResultadoRespuestaDudaModel r = await servicio.ContestarDuda(7, new PeticionRespuestaDudaModel { Respuesta = "NingunaDeLasDos", Explicacion = "x" });
            Assert.AreEqual("https://api/api/Buscador/Asesor/Dudas/7/Respuesta", grabador.Peticiones[0].Url);
            Assert.AreEqual("NingunaDeLasDos", (string)JObject.Parse(grabador.Peticiones[0].Cuerpo)["Respuesta"]);
            Assert.AreEqual(65, r.Puntos.Total);
            _ = await servicio.SoyFormadora();
            Assert.AreEqual("https://api/api/Buscador/Asesor/Dudas/SoyFormadora", grabador.Peticiones[1].Url);

            servicio = Servicio(new ServicioAsesorTests.Grabador(HttpStatusCode.ServiceUnavailable, "{\"error\":{\"code\":\"BUSCADOR_ASESOR_DUDAS_SIN_TABLAS\"}}"));
            Assert.IsNull(await servicio.SoyFormadora());
            Assert.IsNull(await servicio.MisApuntes());
            AsesorApiException ex = await Assert.ThrowsExceptionAsync<AsesorApiException>(() => servicio.DudasPendientes());
            Assert.AreEqual(AsesorApiException.CODIGO_DUDAS_SIN_TABLAS, ex.Codigo);
        }

        [TestMethod]
        public async Task Servicio_AvisaDeCuantasDudasHay_AlLeerlas_YSiFallaNo()
        {
            var leidas = new List<int>();
            ServicioAsesor servicio = Servicio(new ServicioAsesorTests.Grabador(HttpStatusCode.OK, "{\"EsFormadora\":true,\"Pendientes\":4}"));
            servicio.DudasPendientesLeidas += (s, n) => leidas.Add(n);
            _ = await servicio.SoyFormadora();

            servicio = Servicio(new ServicioAsesorTests.Grabador(HttpStatusCode.OK, "{\"EsFormadora\":false}"));
            servicio.DudasPendientesLeidas += (s, n) => leidas.Add(n);
            _ = await servicio.SoyFormadora();

            servicio = Servicio(new ServicioAsesorTests.Grabador(HttpStatusCode.OK, "[{\"Id\":7},{\"Id\":8}]"));
            servicio.DudasPendientesLeidas += (s, n) => { leidas.Add(n); throw new InvalidOperationException("quien escucha no rompe la lectura"); };
            Assert.AreEqual(2, (await servicio.DudasPendientes()).Count);
            CollectionAssert.AreEqual(new[] { 4, 0, 2 }, leidas);

            servicio = Servicio(new ServicioAsesorTests.Grabador(HttpStatusCode.ServiceUnavailable, "{}"));
            servicio.DudasPendientesLeidas += (s, n) => leidas.Add(n);
            Assert.IsNull(await servicio.SoyFormadora());
            Assert.AreEqual(3, leidas.Count, "sin conexión o sin tablas, silencio");
        }

        private static ServicioAsesor Servicio(HttpMessageHandler manejador)
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(manejador) { BaseAddress = new Uri("https://api/api/") });
            return new ServicioAsesor(fabrica);
        }
    }
}

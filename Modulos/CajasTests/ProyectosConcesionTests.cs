using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;
using System.Text;

namespace CajasTests
{
    /// <summary>Concesión de un curso subvencionado (Carlos 03/12/26): las reglas puras de la pantalla.</summary>
    [TestClass]
    public class ReglasConcesionProyectoTests
    {
        /// <summary>El texto tal como lo arma ReglaConcesionProyecto de la API en el 409 CONCESION_A_MANO.</summary>
        internal const string MENSAJE_A_MANO = "En la 47080001 ya hay una concesión del curso MPE0210 por 81.315,00 € que no está en ningún proyecto " +
            "(asiento 1200001 del 15/03/2026, nº de orden 7000001). Si es la de este proyecto, adóptela en vez de contabilizarla otra vez; " +
            "si es la de otra convocatoria, vuelva a mandarlo confirmándolo.";

        [TestMethod]
        public void NumeroOrdenDelMensaje_SacaElDelApunte_NoElDelAsientoNiLaCuenta()
        {
            Assert.AreEqual(7000001, ReglasConcesionProyecto.NumeroOrdenDelMensaje(MENSAJE_A_MANO));
            Assert.IsNull(ReglasConcesionProyecto.NumeroOrdenDelMensaje("Ya hay una concesión a mano (asiento 1200001)."));
            Assert.IsNull(ReglasConcesionProyecto.NumeroOrdenDelMensaje(null));
        }

        [TestMethod]
        public void NumeroOrdenConcesionAMano_ManDaElDelCuerpo_ElTextoSoloDeRespaldo()
        {
            Assert.AreEqual(7000002, ReglasConcesionProyecto.NumeroOrdenConcesionAMano(7000002, MENSAJE_A_MANO), "El campo manda sobre el texto");
            Assert.AreEqual(7000002, ReglasConcesionProyecto.NumeroOrdenConcesionAMano(7000002, "Ya hay una concesión a mano."));
            Assert.AreEqual(7000001, ReglasConcesionProyecto.NumeroOrdenConcesionAMano(null, MENSAJE_A_MANO), "API anterior: el del texto");
            Assert.AreEqual(7000001, ReglasConcesionProyecto.NumeroOrdenConcesionAMano(0, MENSAJE_A_MANO));
            Assert.IsNull(ReglasConcesionProyecto.NumeroOrdenConcesionAMano(null, "Ya hay una concesión a mano (asiento 1200001)."));
        }

        [TestMethod]
        public void EsCursoSubvencionado_SoloLosCursosDelSepe()
        {
            Assert.IsTrue(ReglasConcesionProyecto.EsCursoSubvencionado(new ProyectoModel { Tipo = "CursoSEPE " }));
            Assert.IsFalse(ReglasConcesionProyecto.EsCursoSubvencionado(new ProyectoModel { Tipo = "Feria" }));
            Assert.IsFalse(ReglasConcesionProyecto.EsCursoSubvencionado(null));
        }

        [TestMethod]
        public void Motivos_FaltanExpedienteYFecha_ImporteYHorasMal_FechasAlReves()
        {
            Assert.AreEqual(0, ReglasConcesionProyecto.MotivosConcesion("2026/9547", new DateTime(2026, 12, 3), null, 81315M, 650M, 130,
                new DateTime(2027, 1, 1), new DateTime(2027, 6, 30), null).Count, "Sin importe vale el presupuesto de ingresos");

            List<string> motivos = ReglasConcesionProyecto.MotivosConcesion(" ", null, null, null, 0M, 0, new DateTime(2027, 6, 30),
                new DateTime(2027, 1, 1), new string('x', 51));
            Assert.IsTrue(motivos.Any(m => m.Contains("expediente")));
            Assert.IsTrue(motivos.Any(m => m.Contains("fecha de la resolución")));
            Assert.IsTrue(motivos.Any(m => m.Contains("Falta el importe")));
            Assert.IsTrue(motivos.Any(m => m.Contains("horas totales")));
            Assert.IsTrue(motivos.Any(m => m.Contains("sesiones totales")));
            Assert.IsTrue(motivos.Any(m => m.Contains("no puede ser anterior")));
            Assert.IsTrue(motivos.Any(m => m.Contains("50 caracteres")));
            Assert.IsTrue(ReglasConcesionProyecto.MotivosConcesion("2026/9547", DateTime.Today, 100.005M, null, null, null, null, null, null)
                .Any(m => m.Contains("dos decimales")));
            Assert.IsTrue(ReglasConcesionProyecto.MotivosConcesion("FCCC/2026/9543", DateTime.Today, 1M, null, null, null, null, null, null)
                .Any(m => m.Contains("10 caracteres")));
        }

        [TestMethod]
        public void MotivosAdoptar_NumeroDeOrdenYExpediente()
        {
            Assert.AreEqual(0, ReglasConcesionProyecto.MotivosAdoptar(7000001, "2026/9543").Count);
            Assert.AreEqual(2, ReglasConcesionProyecto.MotivosAdoptar(null, null).Count);
        }

        [TestMethod]
        public void Textos_DeUnaConcesionRegistrada()
        {
            var concesion = new ConcesionProyectoModel
            {
                Registrada = true, Expediente = "2026/9547", Curso = "MPE0210", Fecha = new DateTime(2026, 12, 3), Importe = 81315M, Asiento = 1210001,
                Origen = "Contabilizada", ImporteReconocido = 2553M, PendienteEjecutar = 78762M, Cobrado = 20328.75M, PendienteCobrar = 60986.25M,
                CuentaDeuda = "47080001", CuentaSubvencionPendiente = "52200000"
            };
            Assert.AreEqual("Expediente 2026/9547 · curso MPE0210 · resolución del 03/12/2026 · 81.315,00 € · asiento nº 1210001 (contabilizada)",
                ReglasConcesionProyecto.TextoConcesion(concesion));
            Assert.AreEqual("Reconocido 2.553,00 € · pendiente de ejecutar 78.762,00 € (lo que queda en la 52200000)", ReglasConcesionProyecto.TextoEjecutar(concesion));
            Assert.AreEqual("Cobrado 20.328,75 € · pendiente de cobrar 60.986,25 € (lo que queda en la 47080001)", ReglasConcesionProyecto.TextoCobrar(concesion));
            Assert.AreEqual(string.Empty, ReglasConcesionProyecto.TextoConcesion(new ConcesionProyectoModel { Registrada = false }));
            Assert.AreEqual("Todavía no hay cobros de este expediente.", ReglasConcesionProyecto.TextoCobros(null));
            Assert.AreEqual("Total: 2 cobros por 20.328,75 €", ReglasConcesionProyecto.TextoCobros(new[]
            {
                new CobroConcesionModel { Importe = 20328.75M }, new CobroConcesionModel { Importe = 0M }
            }));
        }

        [TestMethod]
        public void TextoProyectoQueda_ConFechasYSiCambia()
        {
            Assert.AreEqual("Presupuesto de ingresos 81.315,00 € · 650 h · 130 sesiones · del 01/01/2027 al 30/06/2027 (cambian los datos del proyecto)",
                ReglasConcesionProyecto.TextoProyectoQueda(new ResultadoConcesionProyectoModel
                {
                    PresupuestoIngresos = 81315M, HorasTotales = 650M, SesionesTotales = 130, FechaDesde = new DateTime(2027, 1, 1),
                    FechaHasta = new DateTime(2027, 6, 30), CambiaProyecto = true
                }));
            Assert.AreEqual("Presupuesto de ingresos 1.000,00 € · sin horas totales · desde el 01/01/2027 (los datos del proyecto no cambian)",
                ReglasConcesionProyecto.TextoProyectoQueda(new ResultadoConcesionProyectoModel { PresupuestoIngresos = 1000M, FechaDesde = new DateTime(2027, 1, 1) }));
        }

        [TestMethod]
        public void Peticion_EnsayoVaSiempreExplicito_YConfirmarSoloSiSeDice()
        {
            string json = JsonConvert.SerializeObject(new PeticionConcesionProyecto { Expediente = "2026/9547", Ensayo = false });
            StringAssert.Contains(json, "\"Ensayo\":false");
            StringAssert.Contains(json, "\"Confirmar\":null");
        }
    }

    /// <summary>Concesión: el servicio contra un servidor de mentira (rutas, cuerpo, una sola llamada y la API anterior).</summary>
    [TestClass]
    public class ProyectosServiceConcesionTests
    {
        private const string SERVIDOR = "https://api.nuevavision.es/api/";

        private sealed class ServidorFalso : HttpMessageHandler
        {
            private readonly HttpStatusCode _estado;
            private readonly string _cuerpo;
            public List<(HttpMethod Metodo, string Url, string? Cuerpo)> Peticiones { get; } = new();

            public ServidorFalso(HttpStatusCode estado, string cuerpo)
            {
                _estado = estado;
                _cuerpo = cuerpo;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string? cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                Peticiones.Add((request.Method, request.RequestUri!.ToString(), cuerpo));
                return new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo, Encoding.UTF8, "application/json") };
            }
        }

        private static (ProyectosService, ServidorFalso) Crear(HttpStatusCode estado, string cuerpo)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns(SERVIDOR);
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var servidor = new ServidorFalso(estado, cuerpo);
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(servidor));
            return (new ProyectosService(configuracion, autenticacion, fabrica), servidor);
        }

        [TestMethod]
        public async Task LeerConcesion_ApiAnterior_DevuelveNull_SinError()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.NotFound,
                "{\"Message\":\"No HTTP resource was found that matches the request URI 'https://api/api/Proyectos/7/Concesion'.\"}");

            ConcesionProyectoModel? concesion = await servicio.LeerConcesion(7);

            Assert.IsNull(concesion);
            Assert.AreEqual(SERVIDOR + "Proyectos/7/Concesion", servidor.Peticiones.Single().Url);
        }

        [TestMethod]
        public async Task LeerConcesion_ProyectoQueNoExiste_EsUnError()
        {
            var (servicio, _) = Crear(HttpStatusCode.NotFound, "{\"Message\":\"No existe el proyecto 7.\",\"Codigo\":\"NO_EXISTE\"}");

            var ex = await Assert.ThrowsExceptionAsync<ProyectosApiException>(() => servicio.LeerConcesion(7));
            Assert.AreEqual("No existe el proyecto 7.", ex.Message);
            Assert.IsFalse(ex.ServidorAntiguo);
        }

        [TestMethod]
        public async Task LeerConcesion_Registrada_LeeSusDatosYCobros()
        {
            var (servicio, _) = Crear(HttpStatusCode.OK,
                "{\"Registrada\":true,\"Expediente\":\"2026/9547\",\"Importe\":81315,\"PendienteCobrar\":60986.25,\"Cobros\":[{\"Fecha\":\"2026-12-10T00:00:00\",\"Importe\":20328.75,\"Asiento\":5}]}");

            ConcesionProyectoModel? concesion = await servicio.LeerConcesion(7);

            Assert.IsTrue(concesion!.Registrada);
            Assert.AreEqual(60986.25M, concesion.PendienteCobrar);
            Assert.AreEqual(1, concesion.Cobros.Count);
        }

        [TestMethod]
        public async Task RegistrarConcesion_UnSoloPost_ConEnsayoExplicito()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.OK, "{\"Ensayo\":false,\"Asiento\":1210001,\"Lineas\":[{\"Cuenta\":\"47080001\",\"Debe\":81315}]}");

            ResultadoConcesionProyectoModel resultado = await servicio.RegistrarConcesion(7, new PeticionConcesionProyecto
            {
                Expediente = "2026/9547", Fecha = new DateTime(2026, 12, 3), Ensayo = false
            });

            Assert.AreEqual(1210001, resultado.Asiento);
            Assert.AreEqual(1, servidor.Peticiones.Count);
            Assert.AreEqual(HttpMethod.Post, servidor.Peticiones[0].Metodo);
            Assert.AreEqual(SERVIDOR + "Proyectos/7/Concesion", servidor.Peticiones[0].Url);
            JObject cuerpo = JObject.Parse(servidor.Peticiones[0].Cuerpo!);
            Assert.AreEqual(false, cuerpo["Ensayo"]!.Value<bool>());
            Assert.AreEqual("2026/9547", cuerpo["Expediente"]!.Value<string>());
        }

        [TestMethod]
        public async Task RegistrarConcesion_ConcesionAMano_LlegaConSuCodigoYElMensaje()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.Conflict,
                JsonConvert.SerializeObject(new { Message = ReglasConcesionProyectoTests.MENSAJE_A_MANO, Codigo = "CONCESION_A_MANO" }));

            var ex = await Assert.ThrowsExceptionAsync<ProyectosApiException>(() =>
                servicio.RegistrarConcesion(7, new PeticionConcesionProyecto { Expediente = "2026/9547", Ensayo = true }));

            Assert.AreEqual(ProyectosService.CODIGO_CONCESION_A_MANO, ex.Codigo);
            Assert.AreEqual(ReglasConcesionProyectoTests.MENSAJE_A_MANO, ex.Message);
            Assert.IsNull(ex.NumeroOrdenApunte, "API anterior: el campo no viene");
            Assert.AreEqual(1, servidor.Peticiones.Count);
        }

        [TestMethod]
        public async Task RegistrarConcesion_ConcesionAMano_TraeElNumeroDeOrdenDelCuerpo()
        {
            var (servicio, _) = Crear(HttpStatusCode.Conflict,
                JsonConvert.SerializeObject(new { Message = ReglasConcesionProyectoTests.MENSAJE_A_MANO, Codigo = "CONCESION_A_MANO", NumeroOrdenApunte = 7000002 }));

            var ex = await Assert.ThrowsExceptionAsync<ProyectosApiException>(() =>
                servicio.RegistrarConcesion(7, new PeticionConcesionProyecto { Expediente = "2026/9547", Ensayo = true }));

            Assert.AreEqual(ProyectosService.CODIGO_CONCESION_A_MANO, ex.Codigo);
            Assert.AreEqual(7000002, ex.NumeroOrdenApunte);
        }

        [TestMethod]
        public void LeerNumeroOrdenApunte_SoloUnNumeroPositivo()
        {
            Assert.AreEqual(7000002, ProyectosService.LeerNumeroOrdenApunte("{\"Message\":\"x\",\"NumeroOrdenApunte\":7000002}"));
            Assert.IsNull(ProyectosService.LeerNumeroOrdenApunte("{\"Message\":\"x\",\"NumeroOrdenApunte\":null}"));
            Assert.IsNull(ProyectosService.LeerNumeroOrdenApunte("{\"Message\":\"x\"}"));
            Assert.IsNull(ProyectosService.LeerNumeroOrdenApunte("no es json"));
            Assert.IsNull(ProyectosService.LeerNumeroOrdenApunte(""));
        }

        [TestMethod]
        public async Task AdoptarConcesion_ManDaElApunteYElExpediente()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.OK, "{\"Origen\":\"Adoptada\"}");

            await servicio.AdoptarConcesion(7, new PeticionAdoptarConcesion { NumeroOrdenApunte = 7000001, Expediente = "2026/9543" });

            Assert.AreEqual(SERVIDOR + "Proyectos/7/Concesion/Adoptar", servidor.Peticiones.Single().Url);
            JObject cuerpo = JObject.Parse(servidor.Peticiones[0].Cuerpo!);
            Assert.AreEqual(7000001, cuerpo["NumeroOrdenApunte"]!.Value<int>());
            Assert.AreEqual("2026/9543", cuerpo["Expediente"]!.Value<string>());
        }
    }

    /// <summary>Concesión: el bloque de la pestaña «Proyectos» (servicio falso).</summary>
    [TestClass]
    public class ConcesionProyectoViewModelTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;

        private static readonly ProyectoModel Curso = new ProyectoModel { Id = 7, Codigo = "IMPE0210-2026-9547", Nombre = "Depilación", Tipo = "CursoSEPE", Estado = "Abierto", PresupuestoIngresos = 81315M };
        private static readonly ProyectoModel Feria = new ProyectoModel { Id = 8, Codigo = "FERIA-2026", Tipo = "Feria", Estado = "Abierto" };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _servicio.LeerConcesion(7)).Returns(Task.FromResult<ConcesionProyectoModel?>(new ConcesionProyectoModel { ProyectoId = 7, Registrada = false }));
        }

        [TestMethod]
        public async Task Cargar_CursoSinConcesion_OfreceRegistrarYAdoptar()
        {
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);

            Assert.IsTrue(vm.HayProyecto);
            Assert.IsTrue(vm.SinRegistrar);
            Assert.IsFalse(vm.Registrada);
            Assert.IsTrue(vm.RegistrarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Cargar_CursoConConcesion_EnsenaSusDatosYCobros()
        {
            A.CallTo(() => _servicio.LeerConcesion(7)).Returns(Task.FromResult<ConcesionProyectoModel?>(new ConcesionProyectoModel
            {
                ProyectoId = 7, Registrada = true, Expediente = "2026/9547", Importe = 81315M, Asiento = 1210001, PendienteEjecutar = 81315M,
                Cobrado = 20328.75M, PendienteCobrar = 60986.25M,
                Cobros = new List<CobroConcesionModel> { new CobroConcesionModel { Fecha = new DateTime(2026, 12, 10), Importe = 20328.75M } }
            }));
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);

            Assert.IsTrue(vm.Registrada);
            Assert.IsFalse(vm.SinRegistrar);
            Assert.AreEqual(1, vm.Cobros.Count);
            StringAssert.Contains(vm.TextoCobrar, "pendiente de cobrar 60.986,25 €");
            Assert.IsFalse(vm.RegistrarCommand.CanExecute(null), "Ya registrada: no se ofrece otra");
        }

        [TestMethod]
        public async Task Cargar_NoEsCurso_NoPideNada_YSeOculta()
        {
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Feria);

            Assert.IsFalse(vm.HayProyecto);
            A.CallTo(() => _servicio.LeerConcesion(A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cargar_ApiAnterior_SeOcultaYNoVuelveAPreguntar()
        {
            A.CallTo(() => _servicio.LeerConcesion(7)).Returns(Task.FromResult<ConcesionProyectoModel?>(null));
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);

            await vm.CargarAsync(Curso);
            Assert.IsFalse(vm.HayProyecto);
            Assert.IsFalse(vm.HayError);

            await vm.CargarAsync(Curso);
            A.CallTo(() => _servicio.LeerConcesion(A<int>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Cargar_SinTabla_ElErrorEnElBloque()
        {
            A.CallTo(() => _servicio.LeerConcesion(7)).ThrowsAsync(new ProyectosApiException("Los proyectos todavía no están activados en el servidor.", "SIN_TABLA", HttpStatusCode.ServiceUnavailable));
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);

            Assert.IsTrue(vm.HayProyecto);
            Assert.IsTrue(vm.HayError);
        }

        [TestMethod]
        public async Task Cargar_CursoCerrado_NoSePuedeRegistrar()
        {
            var cerrado = new ProyectoModel { Id = 7, Codigo = "IMPE0210-2026-9547", Tipo = "CursoSEPE", Estado = "Cerrado" };
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(cerrado);

            Assert.IsFalse(vm.RegistrarCommand.CanExecute(null));
            Assert.IsFalse(vm.AdoptarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Adoptar_ConConfirmacion_MandaApunteYExpediente_RecargaYAvisa()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>._))
                .Returns(Task.FromResult(new ResultadoConcesionProyectoModel { Origen = "Adoptada", Mensaje = "Adoptado el apunte 7000001 (asiento 1200001).", Avisos = new List<string> { "Revise la fecha." } }));
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            bool cambiado = false;
            vm.Cambiado += (s, e) => cambiado = true;
            await vm.CargarAsync(Curso);
            vm.NumeroOrdenAdoptar = 7000001;
            vm.ExpedienteAdoptar = " 2026/9543 ";

            await vm.AdoptarAsync();

            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>.That.Matches(p => p.NumeroOrdenApunte == 7000001 && p.Expediente == "2026/9543")))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.LeerConcesion(7)).MustHaveHappenedTwiceExactly();
            Assert.IsTrue(cambiado);
            Assert.AreEqual("Adoptado el apunte 7000001 (asiento 1200001)." + Environment.NewLine + "Revise la fecha.", vm.ResultadoAdoptar);
            Assert.IsNull(vm.NumeroOrdenAdoptar);
        }

        [TestMethod]
        public async Task Adoptar_SinExpediente_LoDice_SinLlamar()
        {
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            vm.NumeroOrdenAdoptar = 7000001;

            await vm.AdoptarAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("expediente"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.AdoptarConcesion(A<int>._, A<PeticionAdoptarConcesion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Registrar_AbreElDialogoConElProyecto_YAvisaParaRefrescar()
        {
            var vm = new ConcesionProyectoViewModel(_servicio, _dialogos);
            bool cambiado = false;
            vm.Cambiado += (s, e) => cambiado = true;
            await vm.CargarAsync(Curso);

            await vm.RegistrarAsync();

            A.CallTo(() => _dialogos.ShowDialogAsync(ConcesionProyectoDialogViewModel.NOMBRE,
                A<ParametrosDialogo>.That.Matches(p => p.GetValue<ProyectoModel>(ConcesionProyectoDialogViewModel.PARAMETRO_PROYECTO).Id == 7)))
                .MustHaveHappenedOnceExactly();
            Assert.IsTrue(cambiado);
        }
    }

    /// <summary>Concesión: el diálogo «Registrar la concesión» con el ensayo y la concesión hecha a mano (servicio falso).</summary>
    [TestClass]
    public class ConcesionProyectoDialogViewModelTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private List<PeticionConcesionProyecto> _peticiones = null!;

        private static readonly ProyectoModel Curso = new ProyectoModel
        {
            Id = 7, Codigo = "IMPE0210-2026-9547", Nombre = "Depilación", Tipo = "CursoSEPE", Estado = "Abierto",
            PresupuestoIngresos = 81315M, HorasTotales = 650M, SesionesTotales = 130, FechaDesde = new DateTime(2027, 1, 1)
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _peticiones = new List<PeticionConcesionProyecto>();
            A.CallTo(() => _servicio.RegistrarConcesion(A<int>._, A<PeticionConcesionProyecto>._))
                .ReturnsLazily((int id, PeticionConcesionProyecto p) =>
                {
                    _peticiones.Add(p);
                    return Task.FromResult(Respuesta(p));
                });
        }

        private static ResultadoConcesionProyectoModel Respuesta(PeticionConcesionProyecto p) => new ResultadoConcesionProyectoModel
        {
            Ensayo = p.Ensayo,
            ProyectoId = 7,
            Expediente = p.Expediente,
            Curso = "MPE0210",
            Fecha = p.Fecha ?? default,
            Importe = p.Importe ?? 81315M,
            Documento = "MPE0210",
            Concepto = "Subvención MPE0210 2026",
            Delegacion = "ALC",
            CuentaDebe = "47080001",
            CuentaHaber = "52200000",
            Lineas = new List<LineaAsientoProyectoModel>
            {
                new LineaAsientoProyectoModel { Cuenta = "47080001", Debe = 81315M, Documento = "MPE0210" },
                new LineaAsientoProyectoModel { Cuenta = "52200000", Haber = 81315M, Documento = "MPE0210" }
            },
            PresupuestoIngresos = 81315M,
            HorasTotales = 650M,
            FechaDesde = new DateTime(2027, 1, 1),
            Asiento = p.Ensayo ? null : 1210001,
            Origen = p.Ensayo ? null : "Contabilizada",
            Avisos = new List<string> { "La fecha es de otro año que el expediente." },
            Mensaje = p.Ensayo ? "Ensayo: se contabilizaría la concesión." : "Contabilizado el asiento 1210001."
        };

        private ConcesionProyectoDialogViewModel Crear()
        {
            var vm = new ConcesionProyectoDialogViewModel(_servicio, _dialogos);
            vm.OnDialogOpened(new ParametrosDialogo { { ConcesionProyectoDialogViewModel.PARAMETRO_PROYECTO, Curso } });
            vm.Expediente = "2026/9547";
            vm.Fecha = new DateTime(2026, 12, 3);
            return vm;
        }

        private void ConcesionAManoEnLaPrimera(string? mensaje = null, int? numeroOrdenApunte = null)
        {
            int llamadas = 0;
            A.CallTo(() => _servicio.RegistrarConcesion(A<int>._, A<PeticionConcesionProyecto>._))
                .ReturnsLazily((int id, PeticionConcesionProyecto p) =>
                {
                    _peticiones.Add(p);
                    if (llamadas++ == 0 && p.Confirmar != true)
                    {
                        throw new ProyectosApiException(mensaje ?? ReglasConcesionProyectoTests.MENSAJE_A_MANO, "CONCESION_A_MANO", HttpStatusCode.Conflict)
                        {
                            NumeroOrdenApunte = numeroOrdenApunte
                        };
                    }
                    return Task.FromResult(Respuesta(p));
                });
        }

        [TestMethod]
        public void AlAbrir_ProponeElPresupuestoYLosDatosDelProyecto_SinContabilizar()
        {
            var vm = new ConcesionProyectoDialogViewModel(_servicio, _dialogos);
            vm.OnDialogOpened(new ParametrosDialogo { { ConcesionProyectoDialogViewModel.PARAMETRO_PROYECTO, Curso } });

            Assert.AreEqual(81315M, vm.Importe);
            Assert.AreEqual(650M, vm.HorasTotales);
            Assert.AreEqual(130, vm.SesionesTotales);
            Assert.AreEqual(new DateTime(2027, 1, 1), vm.FechaDesde);
            Assert.IsNull(vm.Fecha, "La fecha de la resolución la escribe quien la registra");
            Assert.IsFalse(vm.PuedeContabilizar);
            Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task VerAsiento_EsUnEnsayo_EnsenaLasDosLineas_YDejaContabilizar()
        {
            var vm = Crear();

            await vm.VerAsientoAsync();

            Assert.AreEqual(1, _peticiones.Count);
            Assert.IsTrue(_peticiones[0].Ensayo);
            Assert.IsNull(_peticiones[0].Confirmar);
            Assert.AreEqual("2026/9547", _peticiones[0].Expediente);
            Assert.AreEqual(2, vm.Lineas.Count);
            Assert.IsTrue(vm.HayAvisos);
            StringAssert.Contains(vm.TextoProyecto, "81.315,00 €");
            StringAssert.StartsWith(vm.TituloResultado, "Ensayo");
            Assert.IsTrue(vm.PuedeContabilizar);
        }

        [TestMethod]
        public async Task CambiarUnDato_InvalidaElEnsayo()
        {
            var vm = Crear();
            await vm.VerAsientoAsync();

            vm.Importe = 80000M;

            Assert.IsFalse(vm.PuedeContabilizar);
            Assert.IsFalse(vm.HayResultado);
            StringAssert.Contains(vm.Estado, "Ver el asiento");
        }

        [TestMethod]
        public async Task Contabilizar_DeVerdad_ConLosMismosDatos_UnaSolaVez()
        {
            var vm = Crear();
            await vm.VerAsientoAsync();

            await vm.ContabilizarAsync();

            Assert.AreEqual(2, _peticiones.Count);
            Assert.IsFalse(_peticiones[1].Ensayo);
            Assert.AreEqual(_peticiones[0].Expediente, _peticiones[1].Expediente);
            Assert.IsTrue(vm.Hecho);
            Assert.AreEqual("Contabilizada", vm.TituloResultado);
            Assert.AreEqual("Contabilizado el asiento 1210001.", vm.Estado);
            Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null), "No se puede contabilizar dos veces");
            Assert.IsFalse(vm.VerAsientoCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Contabilizar_SinEnsayo_NoLlama()
        {
            var vm = Crear();

            await vm.ContabilizarAsync();

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("Ver el asiento"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task VerAsiento_FaltaLaFecha_LoDice_SinLlamar()
        {
            var vm = Crear();
            vm.Fecha = null;

            await vm.VerAsientoAsync();

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("fecha de la resolución"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task OtroError_ElTextoDeLaApi()
        {
            A.CallTo(() => _servicio.RegistrarConcesion(A<int>._, A<PeticionConcesionProyecto>._))
                .ThrowsAsync(new ProyectosApiException("El expediente 2026/9547 ya es del proyecto IMPE0210-2026-1.", "EXPEDIENTE_REPETIDO", HttpStatusCode.Conflict));
            var vm = Crear();

            await vm.VerAsientoAsync();

            A.CallTo(() => _dialogos.ShowError("El expediente 2026/9547 ya es del proyecto IMPE0210-2026-1.")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.HayConcesionAMano);
            Assert.IsFalse(vm.PuedeContabilizar);
        }

        [TestMethod]
        public async Task ConcesionAMano_SeEnsenaConSusDosSalidas_SinVentanaDeError()
        {
            ConcesionAManoEnLaPrimera();
            var vm = Crear();

            await vm.VerAsientoAsync();

            Assert.IsTrue(vm.HayConcesionAMano);
            Assert.AreEqual(ReglasConcesionProyectoTests.MENSAJE_A_MANO, vm.ConcesionAMano);
            Assert.AreEqual(7000001, vm.NumeroOrdenAMano);
            Assert.IsTrue(vm.AdoptarAManoCommand.CanExecute(null));
            Assert.IsTrue(vm.ContabilizarDeTodosModosCommand.CanExecute(null));
            Assert.IsFalse(vm.PuedeContabilizar);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConcesionAMano_Adoptarla_LlamaAAdoptarConSuNumeroDeOrden_SinContabilizar()
        {
            ConcesionAManoEnLaPrimera();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>._))
                .Returns(Task.FromResult(new ResultadoConcesionProyectoModel { Origen = "Adoptada", Mensaje = "Adoptado el apunte 7000001 (asiento 1200001)." }));
            var vm = Crear();
            await vm.VerAsientoAsync();

            await vm.AdoptarAManoAsync();

            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>.That.Matches(p => p.NumeroOrdenApunte == 7000001 && p.Expediente == "2026/9547")))
                .MustHaveHappenedOnceExactly();
            Assert.IsTrue(_peticiones.All(p => p.Ensayo), "No se contabiliza nada");
            Assert.IsTrue(vm.Hecho);
            Assert.IsFalse(vm.HayConcesionAMano);
            Assert.AreEqual("Adoptada (no se ha contabilizado nada)", vm.TituloResultado);
            Assert.AreEqual("Adoptado el apunte 7000001 (asiento 1200001).", vm.Estado);
        }

        /// <summary>El texto del 409 sin «nº de orden» (por si la API lo cambia algún día).</summary>
        private const string MENSAJE_A_MANO_SIN_NUMERO = "En la 47080001 ya hay una concesión del curso MPE0210 que no está en ningún proyecto.";

        [TestMethod]
        public async Task ConcesionAMano_ConElCampo_AdoptaConElNumeroDelCuerpo_AunqueElTextoNoLoTraiga()
        {
            ConcesionAManoEnLaPrimera(MENSAJE_A_MANO_SIN_NUMERO, 7000002);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>._))
                .Returns(Task.FromResult(new ResultadoConcesionProyectoModel { Origen = "Adoptada" }));
            var vm = Crear();
            await vm.VerAsientoAsync();

            Assert.AreEqual(7000002, vm.NumeroOrdenAMano);
            Assert.IsTrue(vm.AdoptarAManoCommand.CanExecute(null));
            await vm.AdoptarAManoAsync();

            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>.That.Matches(p => p.NumeroOrdenApunte == 7000002)))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ConcesionAMano_ElCampoMandaSobreElTexto()
        {
            ConcesionAManoEnLaPrimera(ReglasConcesionProyectoTests.MENSAJE_A_MANO, 7000002);
            var vm = Crear();

            await vm.VerAsientoAsync();

            Assert.AreEqual(7000002, vm.NumeroOrdenAMano, "El texto dice 7000001, pero manda el dato");
        }

        [TestMethod]
        public async Task ConcesionAMano_SinCampoNiNumeroEnElTexto_NoDejaAdoptarDesdeAqui_YDiceDondeHacerlo()
        {
            ConcesionAManoEnLaPrimera(MENSAJE_A_MANO_SIN_NUMERO, null);
            var vm = Crear();

            await vm.VerAsientoAsync();

            Assert.IsTrue(vm.HayConcesionAMano);
            Assert.IsNull(vm.NumeroOrdenAMano);
            Assert.IsFalse(vm.PuedeAdoptarAMano);
            Assert.IsFalse(vm.AdoptarAManoCommand.CanExecute(null));
            Assert.IsTrue(vm.ContabilizarDeTodosModosCommand.CanExecute(null));
            StringAssert.Contains(vm.Estado, "Adoptar una concesión hecha a mano");
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ConcesionAMano_AdoptarlaConOtrasHoras_AvisaDeQueElProyectoNoCambia()
        {
            ConcesionAManoEnLaPrimera();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarConcesion(7, A<PeticionAdoptarConcesion>._))
                .Returns(Task.FromResult(new ResultadoConcesionProyectoModel { Origen = "Adoptada", Mensaje = "Adoptado." }));
            var vm = Crear();
            vm.HorasTotales = 600M;
            await vm.VerAsientoAsync();

            await vm.AdoptarAManoAsync();

            StringAssert.Contains(vm.Estado, "Los datos del proyecto no se han cambiado");
        }

        [TestMethod]
        public async Task ConcesionAMano_ContabilizarDeTodosModos_EnsayoYDespuesContabilizaConConfirmar()
        {
            ConcesionAManoEnLaPrimera();
            var vm = Crear();
            await vm.VerAsientoAsync();

            await vm.ContabilizarDeTodosModosAsync();

            Assert.AreEqual(2, _peticiones.Count);
            Assert.IsTrue(_peticiones[1].Ensayo, "Primero se vuelve a enseñar el asiento");
            Assert.AreEqual(true, _peticiones[1].Confirmar);
            Assert.IsFalse(vm.HayConcesionAMano);
            Assert.IsFalse(vm.Hecho);
            Assert.IsTrue(vm.PuedeContabilizar);

            await vm.ContabilizarAsync();

            Assert.AreEqual(3, _peticiones.Count);
            Assert.IsFalse(_peticiones[2].Ensayo);
            Assert.AreEqual(true, _peticiones[2].Confirmar);
            Assert.IsTrue(vm.Hecho);
            A.CallTo(() => _servicio.AdoptarConcesion(A<int>._, A<PeticionAdoptarConcesion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task YaRegistrada_EnElEnsayo_NoDejaContabilizar()
        {
            A.CallTo(() => _servicio.RegistrarConcesion(A<int>._, A<PeticionConcesionProyecto>._))
                .Returns(Task.FromResult(new ResultadoConcesionProyectoModel { Ensayo = true, YaRegistrada = true, Mensaje = "La concesión del expediente 2026/9547 ya está registrada." }));
            var vm = Crear();

            await vm.VerAsientoAsync();

            Assert.IsFalse(vm.PuedeContabilizar);
            Assert.AreEqual("La concesión del expediente 2026/9547 ya está registrada.", vm.Estado);
            StringAssert.StartsWith(vm.TituloResultado, "Ya estaba registrada");
        }

        [TestMethod]
        public void Cerrar_DiceSiSeHaHecho()
        {
            var vm = Crear();
            ResultadoDialogo? cierre = null;
            vm.RequestClose += r => cierre = r;

            vm.CerrarCommand.Execute(null);

            Assert.IsFalse(cierre!.Parameters.GetValue<bool>(ConcesionProyectoDialogViewModel.PARAMETRO_HECHO));
        }
    }
}

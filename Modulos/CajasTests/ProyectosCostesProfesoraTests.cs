using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;
using Newtonsoft.Json.Linq;
using System.Net;
using System.Net.Http;
using System.Text;

namespace CajasTests
{
    /// <summary>Coste de la profesora en nómina (NestoAPI#901 corte 2c, Carlos 09/12/26): las reglas puras de la pantalla.</summary>
    [TestClass]
    public class ReglasCosteProfesoraTests
    {
        private static CostesProfesoraProyectoModel Costes() => new CostesProfesoraProyectoModel
        {
            ProyectoId = 7,
            Profesora = "Eva",
            DelegacionProfesora = "ALC",
            HorasPorMes = new List<HorasMesProyectoModel>
            {
                new HorasMesProyectoModel { Mes = new DateTime(2026, 10, 1), Horas = 20 },
                new HorasMesProyectoModel { Mes = new DateTime(2026, 11, 1), Horas = 60 }
            },
            Costes = new List<CosteProfesoraModel>
            {
                new CosteProfesoraModel { Mes = new DateTime(2026, 10, 1), Profesora = "Eva", Importe = 337.70M, HorasCurso = 20, HorasTrabajadas = 143 }
            }
        };

        [TestMethod]
        public void MesPropuesto_ElAnterior_TambienEnEnero()
        {
            Assert.AreEqual(new DateTime(2026, 11, 1), ReglasCosteProfesora.MesPropuesto(new DateTime(2026, 12, 9)));
            Assert.AreEqual(new DateTime(2026, 12, 1), ReglasCosteProfesora.MesPropuesto(new DateTime(2027, 1, 15)));
        }

        [TestMethod]
        public void HorasDelMes_LasDeLasEjecuciones_ONullSiNoHay()
        {
            Assert.AreEqual(20M, ReglasCosteProfesora.HorasDelMes(Costes(), new DateTime(2026, 10, 26)));
            Assert.AreEqual(60M, ReglasCosteProfesora.HorasDelMes(Costes(), new DateTime(2026, 11, 1)));
            Assert.IsNull(ReglasCosteProfesora.HorasDelMes(Costes(), new DateTime(2026, 12, 1)));
            Assert.IsNull(ReglasCosteProfesora.HorasDelMes(null, new DateTime(2026, 10, 1)));
        }

        [TestMethod]
        public void CosteDelMes_DeEsaProfesoraYMes()
        {
            Assert.AreEqual(337.70M, ReglasCosteProfesora.CosteDelMes(Costes(), new DateTime(2026, 10, 5), "eva ")!.Importe);
            Assert.AreEqual(337.70M, ReglasCosteProfesora.CosteDelMes(Costes(), new DateTime(2026, 10, 5), null)!.Importe, "Sin escribirla, la de la ficha");
            Assert.IsNull(ReglasCosteProfesora.CosteDelMes(Costes(), new DateTime(2026, 10, 5), "Lucía"));
            Assert.IsNull(ReglasCosteProfesora.CosteDelMes(Costes(), new DateTime(2026, 11, 5), "Eva"));
        }

        [TestMethod]
        public void Motivos_LoQueFaltaOEstaMal()
        {
            Assert.AreEqual(0, ReglasCosteProfesora.Motivos(new DateTime(2026, 10, 1), null, "Eva", 2153.51M, 587.41M, null, 143, 20).Count,
                "Profesora de la ficha y sin prorrata vale");
            List<string> motivos = ReglasCosteProfesora.Motivos(null, " ", null, 0, -1, -1, 0, -2);
            Assert.IsTrue(motivos.Any(m => m.Contains("mes")));
            Assert.IsTrue(motivos.Any(m => m.Contains("profesora")));
            Assert.IsTrue(motivos.Any(m => m.Contains("Coste Cargo E")));
            Assert.IsTrue(motivos.Any(m => m.Contains("Coste SS Emp")));
            Assert.IsTrue(motivos.Any(m => m.Contains("prorrata")));
            Assert.IsTrue(motivos.Any(m => m.Contains("horas trabajadas")));
            Assert.IsTrue(motivos.Any(m => m.Contains("negativas")));
            Assert.IsTrue(ReglasCosteProfesora.Motivos(DateTime.Today, "Eva", null, 100, 10, 0, 10, 11).Any(m => m.Contains("no pueden ser más")));
            Assert.IsTrue(ReglasCosteProfesora.Motivos(DateTime.Today, "Eva", null, 100, 200, 0, 10, 1).Any(m => m.Contains("no puede ser mayor")));
            Assert.IsTrue(ReglasCosteProfesora.Motivos(DateTime.Today, "Eva", null, 100.005M, 10, 0, 10, 1).Any(m => m.Contains("dos decimales")));
        }

        [TestMethod]
        public void TextoCosteHora_ConCuatroDecimales()
        {
            var r = new ResultadoCosteProfesoraModel { CosteHora = 16.8848M, CosteMes = 2414.53M, HorasTrabajadas = 143 };
            Assert.AreEqual("Coste hora: 16,8848 € (2.414,53 € del mes / 143 h)", ReglasCosteProfesora.TextoCosteHora(r));
        }
    }

    /// <summary>El servicio: la URL, el ensayo explícito y los candidatos del 409.</summary>
    [TestClass]
    public class ProyectosServiceCostesProfesoraTests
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
        public async Task LeerCostesProfesora_ApiAnterior_Null()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found that matches the request URI.\"}");

            Assert.IsNull(await servicio.LeerCostesProfesora(7));
            Assert.AreEqual(SERVIDOR + "Proyectos/7/CostesProfesora", servidor.Peticiones.Single().Url);
        }

        [TestMethod]
        public async Task LeerCostesProfesora_LasHorasPorMes()
        {
            var (servicio, _) = Crear(HttpStatusCode.OK, "{\"Profesora\":\"Eva\",\"HorasPorMes\":[{\"Mes\":\"2026-10-01T00:00:00\",\"Horas\":20}],\"TotalImputado\":337.7}");

            CostesProfesoraProyectoModel? costes = await servicio.LeerCostesProfesora(7);

            Assert.AreEqual("Eva", costes!.Profesora);
            Assert.AreEqual(20M, costes.HorasPorMes.Single().Horas);
        }

        [TestMethod]
        public async Task Imputar_UnSoloPost_ConEnsayoExplicito()
        {
            var (servicio, servidor) = Crear(HttpStatusCode.OK, "{\"Ensayo\":false,\"Total\":337.70,\"CosteHora\":16.8848}");

            ResultadoCosteProfesoraModel r = await servicio.ImputarCosteProfesora(7, new PeticionCosteProfesora { Ensayo = false, CosteCargoEmpresa = 2153.51M });

            Assert.AreEqual(337.70M, r.Total);
            var peticion = servidor.Peticiones.Single();
            Assert.AreEqual(HttpMethod.Post, peticion.Metodo);
            Assert.AreEqual(SERVIDOR + "Proyectos/7/CostesProfesora", peticion.Url);
            JObject cuerpo = JObject.Parse(peticion.Cuerpo!);
            Assert.AreEqual(false, (bool)cuerpo["Ensayo"]!, "Ensayo va siempre: la API, sin él, hace un ensayo");
            Assert.AreEqual(2153.51M, (decimal)cuerpo["CosteCargoEmpresa"]!);
        }

        [TestMethod]
        public async Task Imputar_409Dudosos_TraeLosCandidatos_YLosDemasErroresNo()
        {
            var (servicio, _) = Crear(HttpStatusCode.Conflict,
                "{\"Message\":\"Hay 2 apuntes de sueldo de ALC en la nómina de octubre 2026.\",\"Codigo\":\"APUNTES_NOMINA_DUDOSOS\",\"Candidatos\":[" +
                "{\"Parte\":\"Sueldo\",\"NumeroOrden\":7154634,\"Cuenta\":\"64000000\",\"ImporteApunte\":6074.82}," +
                "{\"Parte\":\"Sueldo\",\"NumeroOrden\":7154650,\"Cuenta\":\"64000000\",\"ImporteApunte\":300}]}");

            var ex = await Assert.ThrowsExceptionAsync<ProyectosApiException>(() => servicio.ImputarCosteProfesora(7, new PeticionCosteProfesora { Ensayo = true }));

            Assert.AreEqual("APUNTES_NOMINA_DUDOSOS", ex.Codigo);
            StringAssert.Contains(ex.Message, "Hay 2 apuntes");
            CollectionAssert.AreEqual(new[] { 7154634, 7154650 }, ex.Candidatos.Select(c => c.NumeroOrden).ToList());
            Assert.AreEqual(0, ProyectosService.LeerCandidatos("{\"Message\":\"x\",\"Codigo\":\"COSTE_YA_IMPUTADO\"}").Count);
            Assert.AreEqual(0, ProyectosService.LeerCandidatos("no es json").Count);
        }
    }

    /// <summary>El diálogo: propone, ensaya, imputa y reacciona a los 409.</summary>
    [TestClass]
    public class CosteProfesoraProyectoDialogViewModelTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private List<PeticionCosteProfesora> _peticiones = null!;
        private CostesProfesoraProyectoModel _costes = null!;

        private static readonly ProyectoModel Curso = new ProyectoModel
        {
            Id = 7, Empresa = "1", Codigo = "IMPP0108-9545", Nombre = "Peluquería", Tipo = "CursoSEPE", Estado = "Abierto", Profesora = "Eva"
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _peticiones = new List<PeticionCosteProfesora>();
            _costes = new CostesProfesoraProyectoModel
            {
                ProyectoId = 7,
                Profesora = "Eva",
                DelegacionProfesora = "ALC",
                HorasPorMes = new List<HorasMesProyectoModel>
                {
                    new HorasMesProyectoModel { Mes = new DateTime(2026, 10, 1), Horas = 20 },
                    new HorasMesProyectoModel { Mes = new DateTime(2026, 11, 1), Horas = 60 }
                }
            };
            A.CallTo(() => _servicio.LeerCostesProfesora(7)).ReturnsLazily(() => Task.FromResult<CostesProfesoraProyectoModel?>(_costes));
            A.CallTo(() => _servicio.ImputarCosteProfesora(A<int>._, A<PeticionCosteProfesora>._))
                .ReturnsLazily((int id, PeticionCosteProfesora p) =>
                {
                    _peticiones.Add(p);
                    return Task.FromResult(Respuesta(p));
                });
        }

        private static ResultadoCosteProfesoraModel Respuesta(PeticionCosteProfesora p) => new ResultadoCosteProfesoraModel
        {
            Ensayo = p.Ensayo,
            Mes = p.Mes ?? default,
            Profesora = "Eva",
            CosteMes = 2414.53M,
            HorasTrabajadas = 143,
            CosteHora = 16.8848M,
            Total = 337.70M,
            Apuntes = new List<ApunteNominaModel>
            {
                new ApunteNominaModel { Parte = "Sueldo", NumeroOrden = 7154634, Cuenta = "64000000", ImporteApunte = 6074.82M, Importe = 219.03M },
                new ApunteNominaModel { Parte = "Prorrata", NumeroOrden = 7154646, Cuenta = "64000000", ImporteApunte = 1082.01M, Importe = 36.51M },
                new ApunteNominaModel { Parte = "SS", NumeroOrden = 7154636, Cuenta = "64200000", ImporteApunte = 761.30M, Importe = 82.16M }
            },
            Proyectos = new List<RepartoCosteProfesoraModel> { new RepartoCosteProfesoraModel { ProyectoId = 7, HorasCurso = 20, Importe = 337.70M } },
            Avisos = new List<string>(),
            Mensaje = p.Ensayo ? "Ensayo: se imputarían 337,70 €. No se ha escrito nada." : "Imputados 337,70 €."
        };

        private async Task<CosteProfesoraProyectoDialogViewModel> Crear()
        {
            var vm = new CosteProfesoraProyectoDialogViewModel(_servicio, _dialogos, () => new DateTime(2026, 11, 9));
            vm.Preparar(Curso);
            await vm.CargarAsync();
            vm.CosteCargoEmpresa = 2153.51M;
            vm.CosteSSEmpresa = 587.41M;
            vm.Prorrata = 261.02M;
            vm.HorasTrabajadas = 143;
            return vm;
        }

        [TestMethod]
        public async Task AlAbrir_ProponeElMesAnterior_LaProfesora_YLasHorasDeLasEjecuciones()
        {
            var vm = await Crear();

            Assert.AreEqual(new DateTime(2026, 10, 1), vm.Mes);
            Assert.AreEqual("Eva", vm.Profesora);
            Assert.AreEqual(20M, vm.HorasCurso);
            StringAssert.Contains(vm.TextoHorasPropuestas, "suman 20 h");
            Assert.IsFalse(vm.PuedeImputar);

            vm.Mes = new DateTime(2026, 11, 15);
            Assert.AreEqual(60M, vm.HorasCurso, "Al cambiar el mes se proponen las suyas");
            vm.HorasCurso = 50;
            vm.Mes = new DateTime(2026, 12, 1);
            Assert.AreEqual(50M, vm.HorasCurso, "Las escritas a mano no se tocan");
            StringAssert.Contains(vm.TextoHorasPropuestas, "No hay horas ejecutadas");
        }

        [TestMethod]
        public async Task VerReparto_EsUnEnsayo_YDejaImputar_YCambiarUnDatoLoInvalida()
        {
            var vm = await Crear();

            await vm.VerRepartoAsync();

            var p = _peticiones.Single();
            Assert.IsTrue(p.Ensayo);
            Assert.AreEqual(new DateTime(2026, 10, 1), p.Mes);
            Assert.AreEqual(7, p.Proyectos.Single().ProyectoId);
            Assert.AreEqual(20M, p.Proyectos.Single().HorasCurso);
            Assert.IsNull(p.Sustituir);
            Assert.AreEqual(3, vm.Apuntes.Count);
            StringAssert.Contains(vm.TextoCosteHora, "16,8848");
            StringAssert.Contains(vm.TextoTotal, "337,70 €");
            Assert.IsTrue(vm.PuedeImputar);
            Assert.IsTrue(vm.ImputarCommand.CanExecute(null));

            vm.HorasTrabajadas = 132;
            Assert.IsFalse(vm.PuedeImputar);
            Assert.IsFalse(vm.HayResultado);
        }

        [TestMethod]
        public async Task Imputar_DeVerdad_UnaVez_YQuedaHecho()
        {
            var vm = await Crear();
            await vm.VerRepartoAsync();

            await vm.ImputarAsync();

            Assert.AreEqual(2, _peticiones.Count);
            Assert.IsFalse(_peticiones[1].Ensayo);
            Assert.IsTrue(vm.Hecho);
            Assert.AreEqual("Imputado", vm.TituloResultado);
            Assert.IsFalse(vm.VerRepartoCommand.CanExecute(null));
            Assert.IsFalse(vm.PuedeImputar);
        }

        [TestMethod]
        public async Task Imputar_SinEnsayo_NoLlama()
        {
            var vm = await Crear();

            await vm.ImputarAsync();

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("Ver el reparto"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task DatosMal_NoLlama_YLoDice()
        {
            var vm = await Crear();
            vm.HorasTrabajadas = null;

            await vm.VerRepartoAsync();

            Assert.AreEqual(0, _peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("horas trabajadas"))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task YaImputado_LoAvisa_Y409OfreceSustituir_QueSeManda()
        {
            _costes.Costes.Add(new CosteProfesoraModel { Mes = new DateTime(2026, 10, 1), Profesora = "Eva", Importe = 337.70M, HorasCurso = 20, HorasTrabajadas = 143 });
            A.CallTo(() => _servicio.ImputarCosteProfesora(A<int>._, A<PeticionCosteProfesora>._))
                .ReturnsLazily((int id, PeticionCosteProfesora p) =>
                {
                    _peticiones.Add(p);
                    if (p.Sustituir != true)
                    {
                        throw new ProyectosApiException("IMPP0108-9545 ya tiene el coste de Eva de octubre 2026 (337,70 €).", "COSTE_YA_IMPUTADO", HttpStatusCode.Conflict);
                    }
                    return Task.FromResult(Respuesta(p));
                });
            var vm = await Crear();
            Assert.IsTrue(vm.HayYaImputado);
            Assert.IsTrue(vm.OfrecerSustituir);

            await vm.VerRepartoAsync();

            Assert.IsTrue(vm.HayProblema);
            StringAssert.Contains(vm.Problema, "ya tiene el coste de Eva");
            Assert.IsFalse(vm.HayResultado);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();

            vm.Sustituir = true;
            await vm.VerRepartoAsync();
            Assert.IsTrue(_peticiones.Last().Sustituir);
            Assert.IsFalse(vm.HayProblema);
            Assert.IsTrue(vm.PuedeImputar);
        }

        [TestMethod]
        public async Task ApunteConImputacionAMano_409OfreceConfirmar()
        {
            A.CallTo(() => _servicio.ImputarCosteProfesora(A<int>._, A<PeticionCosteProfesora>._))
                .ReturnsLazily((int id, PeticionCosteProfesora p) =>
                {
                    _peticiones.Add(p);
                    if (p.Confirmar != true)
                    {
                        throw new ProyectosApiException("El apunte 7154634 ya tiene 100,32 € imputados a IMPP0108-9545 que no vienen del coste de la profesora.",
                            "APUNTE_YA_IMPUTADO_AL_PROYECTO", HttpStatusCode.Conflict);
                    }
                    return Task.FromResult(Respuesta(p));
                });
            var vm = await Crear();

            await vm.VerRepartoAsync();
            Assert.IsTrue(vm.OfrecerConfirmar);
            vm.Confirmar = true;
            await vm.VerRepartoAsync();

            Assert.IsTrue(_peticiones.Last().Confirmar);
            Assert.IsTrue(vm.PuedeImputar);
        }

        [TestMethod]
        public async Task Dudosos_EnsenaLosCandidatos_YUsarEstePoneSuNumero()
        {
            A.CallTo(() => _servicio.ImputarCosteProfesora(A<int>._, A<PeticionCosteProfesora>._))
                .ReturnsLazily((int id, PeticionCosteProfesora p) =>
                {
                    _peticiones.Add(p);
                    if (p.NumeroOrdenSueldo == null)
                    {
                        throw new ProyectosApiException("Hay 2 apuntes de sueldo.", "APUNTES_NOMINA_DUDOSOS", HttpStatusCode.Conflict)
                        {
                            Candidatos = new List<ApunteNominaModel>
                            {
                                new ApunteNominaModel { Parte = "Sueldo", NumeroOrden = 7154634, Cuenta = "64000000" },
                                new ApunteNominaModel { Parte = "Sueldo", NumeroOrden = 7154650, Cuenta = "64000000" }
                            }
                        };
                    }
                    return Task.FromResult(Respuesta(p));
                });
            var vm = await Crear();

            await vm.VerRepartoAsync();
            Assert.AreEqual(2, vm.Candidatos.Count);
            Assert.IsTrue(vm.ApuntesAManoAbierto);

            vm.UsarCandidatoCommand.Execute(vm.Candidatos[0]);
            Assert.AreEqual(7154634, vm.NumeroOrdenSueldo);
            vm.UsarCandidato(new ApunteNominaModel { NumeroOrden = 7154636, Cuenta = "64200000" });
            Assert.AreEqual(7154636, vm.NumeroOrdenSS, "Sin parte, por la cuenta");
            vm.UsarCandidato(new ApunteNominaModel { NumeroOrden = 7154646, Cuenta = "64000000", Concepto = "Prorrata Mes s (Alcobendas)" });
            Assert.AreEqual(7154646, vm.NumeroOrdenProrrata, "Sin parte, por el concepto");

            await vm.VerRepartoAsync();
            Assert.AreEqual(7154634, _peticiones.Last().NumeroOrdenSueldo);
            Assert.IsFalse(vm.HayCandidatos);
            Assert.IsTrue(vm.PuedeImputar);
        }

        [TestMethod]
        public async Task OtroError_SeEnsenaEnUnaVentana()
        {
            A.CallTo(() => _servicio.ImputarCosteProfesora(A<int>._, A<PeticionCosteProfesora>._))
                .Throws(new ProyectosApiException("Solo Administración, Dirección o Informática.", null, HttpStatusCode.Forbidden));
            var vm = await Crear();

            await vm.VerRepartoAsync();

            A.CallTo(() => _dialogos.ShowError("Solo Administración, Dirección o Informática.")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.HayProblema);
        }

        [TestMethod]
        public async Task ApiAnterior_LoDice_YSeEscribenLasHorasAMano()
        {
            A.CallTo(() => _servicio.LeerCostesProfesora(7)).Returns(Task.FromResult<CostesProfesoraProyectoModel?>(null));

            var vm = await Crear();

            Assert.IsNull(vm.HorasCurso);
            StringAssert.Contains(vm.Estado, "versión nueva del servidor");
        }
    }

    /// <summary>La pantalla de proyectos: el botón y la ficha.</summary>
    [TestClass]
    public class ProyectosCostesProfesoraPantallaTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            var proyectos = new List<ProyectoModel>
            {
                new ProyectoModel { Id = 7, Codigo = "IMPP0108-9545", Tipo = "CursoSEPE", Estado = "Abierto", Profesora = "Eva" },
                new ProyectoModel { Id = 8, Codigo = "FERIA-2026", Tipo = "Feria", Estado = "Abierto" },
                new ProyectoModel { Id = 9, Codigo = "IMPP0108-2025", Tipo = "CursoSEPE", Estado = "Cerrado" }
            };
            A.CallTo(() => _servicio.Listar(A<string>._, A<bool>._, A<string?>._, A<string?>._)).ReturnsLazily(() => Task.FromResult(proyectos.ToList()));
        }

        private async Task<ProyectosViewModel> Crear()
        {
            var vm = new ProyectosViewModel(_servicio, _dialogos, null, () => new DateTime(2026, 12, 9), _ => { });
            await vm.BuscarAsync();
            return vm;
        }

        [TestMethod]
        public async Task Boton_SoloCursosSubvencionadosAbiertos()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 7);
            Assert.IsTrue(vm.ImputarCosteProfesoraCommand.CanExecute(null));
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 8);
            Assert.IsFalse(vm.ImputarCosteProfesoraCommand.CanExecute(null));
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 9);
            Assert.IsFalse(vm.ImputarCosteProfesoraCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Boton_AbreElDialogoConElCurso_YSoloRefrescaSiSeImputo()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 7);
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(new ResultadoDialogo(ResultadoBoton.Cancel));

            await vm.ImputarCosteProfesoraAsync();
            A.CallTo(() => _servicio.Listar(A<string>._, A<bool>._, A<string?>._, A<string?>._)).MustHaveHappened(2, Times.Exactly);

            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).Returns(new ResultadoDialogo(ResultadoBoton.OK));
            await vm.ImputarCosteProfesoraAsync();

            A.CallTo(() => _dialogos.ShowDialogAsync(CosteProfesoraProyectoDialogViewModel.NOMBRE,
                A<ParametrosDialogo>.That.Matches(p => p.GetValue<ProyectoModel>(CosteProfesoraProyectoDialogViewModel.PARAMETRO_PROYECTO).Id == 7)))
                .MustHaveHappenedTwiceExactly();
            A.CallTo(() => _servicio.Listar(A<string>._, A<bool>._, A<string?>._, A<string?>._)).MustHaveHappened(4, Times.Exactly);
        }

        [TestMethod]
        public void Ficha_ProfesoraVaciaAlEditarLaQuita_EnUnAltaEsNull()
        {
            var edicion = new ProyectoEdicion(new ProyectoModel { Id = 7, Codigo = "X", Tipo = "CursoSEPE", Profesora = "Eva", DelegacionProfesora = "ALC" });
            Assert.AreEqual("Eva", edicion.Profesora);
            Assert.AreEqual("ALC", edicion.DelegacionProfesora);
            Assert.AreEqual("Eva", edicion.ParaEnviar("1").Profesora);

            edicion.Profesora = " ";
            edicion.DelegacionProfesora = "alg";
            ProyectoModel enviado = edicion.ParaEnviar("1");
            Assert.AreEqual(string.Empty, enviado.Profesora, "\"\" = quitarla");
            Assert.AreEqual("ALG", enviado.DelegacionProfesora);

            var alta = new ProyectoEdicion(null);
            Assert.IsNull(alta.ParaEnviar("1").Profesora);
            Assert.IsNull(alta.ParaEnviar("1").DelegacionProfesora);
            alta.Profesora = new string('x', 51);
            Assert.IsTrue(alta.Motivos().Any(m => m.Contains("50 caracteres")));
        }
    }
}

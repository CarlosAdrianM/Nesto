using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;
using Newtonsoft.Json;
using System.Net;

namespace CajasTests
{
    /// <summary>Cursos subvencionados (Carlos 02/12/26): las reglas puras de las horas ejecutadas.</summary>
    [TestClass]
    public class ReglasEjecucionesProyectoTests
    {
        [TestMethod]
        public void FechaPorDefecto_HastaElDia10_UltimoDiaDelMesAnterior_DespuesElDelMesEnCurso()
        {
            Assert.AreEqual(new DateTime(2026, 11, 30), ReglasEjecucionesProyecto.FechaPorDefecto(new DateTime(2026, 12, 2)));
            Assert.AreEqual(new DateTime(2026, 11, 30), ReglasEjecucionesProyecto.FechaPorDefecto(new DateTime(2026, 12, 10)));
            Assert.AreEqual(new DateTime(2026, 12, 31), ReglasEjecucionesProyecto.FechaPorDefecto(new DateTime(2026, 12, 11)));
            Assert.AreEqual(new DateTime(2026, 12, 31), ReglasEjecucionesProyecto.FechaPorDefecto(new DateTime(2027, 1, 5)), "Enero: diciembre del año anterior");
            Assert.AreEqual(new DateTime(2027, 2, 28), ReglasEjecucionesProyecto.FechaPorDefecto(new DateTime(2027, 2, 20)));
        }

        [TestMethod]
        public void TextoEjecutado_ConHorasTotales_ComoLoPideCarlos()
        {
            Assert.AreEqual("Ejecutado: 20 de 360 h (5,6 %) · reconocido 2.553,00 € de 45.954,00 €",
                ReglasEjecucionesProyecto.TextoEjecutado(360M, 20M, 5.5556M, 2553M, 45954M));
            Assert.AreEqual("Ejecutado: 20 de 360 h (5,6 %) · reconocido 2.553,00 € de 45.954,00 €",
                ReglasEjecucionesProyecto.TextoEjecutado(360M, 20M, null, 2553M, 45954M), "Sin porcentaje de la API, se calcula");
        }

        [TestMethod]
        public void TextoEjecutado_SinHorasTotales_Vacio()
        {
            Assert.AreEqual(string.Empty, ReglasEjecucionesProyecto.TextoEjecutado(null, 0M, null, 0M, 1000M));
            Assert.AreEqual(string.Empty, new ProyectoModel { PresupuestoIngresos = 1000M }.TextoEjecutado);
            Assert.AreEqual("Ejecutado: 7,5 de 30 h (25,0 %) · reconocido 250,00 €",
                new ProyectoModel { HorasTotales = 30M, HorasEjecutadas = 7.5M, PorcentajeEjecutado = 25M, ImporteReconocido = 250M }.TextoEjecutado);
        }

        [TestMethod]
        public void Motivos_HorasCeroODecimalesDeMas_SesionesNegativas_SinFecha()
        {
            Assert.AreEqual(0, ReglasEjecucionesProyecto.MotivosEjecucion(new DateTime(2026, 11, 30), 20M, null).Count);
            List<string> motivos = ReglasEjecucionesProyecto.MotivosEjecucion(null, 0M, -1);
            Assert.IsTrue(motivos.Any(m => m.Contains("Falta la fecha")));
            Assert.IsTrue(motivos.Any(m => m.Contains("más de cero")));
            Assert.IsTrue(motivos.Any(m => m.Contains("negativas")));
            Assert.IsTrue(ReglasEjecucionesProyecto.MotivosEjecucion(DateTime.Today, 1.005M, null).Any(m => m.Contains("dos decimales")));
            Assert.IsTrue(ReglasEjecucionesProyecto.MotivosAdoptar(null, 20M, null).Any(m => m.Contains("número de orden")));
        }

        [TestMethod]
        public void TextoTotales_SumaHorasSesionesEImporte()
        {
            var lista = new[]
            {
                new EjecucionProyectoModel { Horas = 20M, Sesiones = 4, Importe = 2553M },
                new EjecucionProyectoModel { Horas = 12.5M, Sesiones = null, Importe = 1595.63M }
            };
            Assert.AreEqual("Total (2 ejecuciones): 32,5 h · 4 sesiones · 4.148,63 €", ReglasEjecucionesProyecto.TextoTotales(lista));
            Assert.AreEqual("Todavía no hay horas contabilizadas.", ReglasEjecucionesProyecto.TextoTotales(null));
        }

        [TestMethod]
        public void Peticion_EnsayoVaSiempreExplicito()
        {
            string json = JsonConvert.SerializeObject(new PeticionEjecucionProyecto { Fecha = new DateTime(2026, 11, 30), Horas = 20M, Ensayo = false });
            StringAssert.Contains(json, "\"Ensayo\":false");
        }

        [TestMethod]
        public void Edicion_LlevaHorasSesionesYDelegacion_YNoAdmiteHorasCero()
        {
            var edicion = new ProyectoEdicion(new ProyectoModel { Id = 4, Codigo = "IMPP0108-2026-1", Nombre = "Curso", Tipo = "CursoSEPE",
                HorasTotales = 360M, SesionesTotales = 72, Delegacion = "alg " });
            ProyectoModel enviar = edicion.ParaEnviar("1");
            Assert.AreEqual(360M, enviar.HorasTotales);
            Assert.AreEqual(72, enviar.SesionesTotales);
            Assert.AreEqual("ALG", enviar.Delegacion);
            Assert.AreEqual(0, edicion.Motivos().Count);

            edicion.HorasTotales = 0M;
            edicion.Delegacion = "  ";
            Assert.IsTrue(edicion.Motivos().Any(m => m.Contains("horas totales")));
            Assert.IsNull(edicion.ParaEnviar("1").Delegacion);
        }
    }

    /// <summary>Cursos subvencionados: el diálogo «Contabilizar horas…» (servicio falso).</summary>
    [TestClass]
    public class ContabilizarHorasProyectoDialogViewModelTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 2);

        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private List<PeticionEjecucionProyecto> _peticiones = null!;

        private static readonly ProyectoModel Curso = new ProyectoModel
        {
            Id = 7, Codigo = "IMPP0108-2026-1", Nombre = "Curso de peluquería", Tipo = "CursoSEPE", Estado = "Abierto",
            PresupuestoIngresos = 45954M, HorasTotales = 360M, HorasEjecutadas = 20M, ImporteReconocido = 2553M, PorcentajeEjecutado = 5.56M
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _peticiones = new List<PeticionEjecucionProyecto>();
            A.CallTo(() => _servicio.ContabilizarEjecucion(A<int>._, A<PeticionEjecucionProyecto>._))
                .ReturnsLazily((int id, PeticionEjecucionProyecto p) =>
                {
                    _peticiones.Add(p);
                    return Task.FromResult(Respuesta(p));
                });
        }

        private static ResultadoEjecucionProyectoModel Respuesta(PeticionEjecucionProyecto p) => new ResultadoEjecucionProyectoModel
        {
            Ensayo = p.Ensayo,
            ProyectoId = 7,
            Fecha = p.Fecha,
            Horas = p.Horas,
            Sesiones = p.Sesiones,
            HorasAcumuladas = 20M + p.Horas,
            HorasTotales = 360M,
            PorcentajeEjecutado = 11.11M,
            Importe = 2553M,
            ImporteAcumulado = 5106M,
            PresupuestoIngresos = 45954M,
            ImportePendiente = 40848M,
            Documento = "SUBV_1126",
            Concepto = "IMPP0108 30/11/26 4 sesiones (20 horas)",
            CuentaDebe = "52200000",
            CuentaHaber = "74000005",
            Delegacion = "ALG",
            Asiento = p.Ensayo ? null : 123456,
            EjecucionId = p.Ensayo ? null : 9,
            Avisos = new List<string> { "Quedan 320 horas." },
            Mensaje = p.Ensayo ? "Ensayo: no se ha contabilizado nada." : "Contabilizado."
        };

        private ContabilizarHorasProyectoDialogViewModel Crear()
        {
            var vm = new ContabilizarHorasProyectoDialogViewModel(_servicio, _dialogos, () => Hoy);
            vm.OnDialogOpened(new ParametrosDialogo { { ContabilizarHorasProyectoDialogViewModel.PARAMETRO_PROYECTO, Curso } });
            return vm;
        }

        [TestMethod]
        public void AlAbrir_FechaDelMesCerrado_YLaCabeceraDelCurso()
        {
            var vm = Crear();
            Assert.AreEqual(new DateTime(2026, 11, 30), vm.Fecha);
            StringAssert.Contains(vm.TextoPresupuesto, "45.954,00 €");
            Assert.AreEqual("20 de 360 h ejecutadas (5,6 %)", vm.TextoHoras);
            Assert.AreEqual("Pendiente: 340 h · 43.401,00 €", vm.TextoPendienteCabecera);
            Assert.IsFalse(vm.PuedeContabilizar, "Sin ensayo no se contabiliza");
        }

        [TestMethod]
        public async Task Calcular_Ensayo_DespuesContabilizar_DeVerdad_ConElAsiento()
        {
            var vm = Crear();
            vm.Horas = 20M;
            vm.Sesiones = 4;

            await vm.CalcularAsync();

            Assert.AreEqual(1, _peticiones.Count);
            Assert.IsTrue(_peticiones[0].Ensayo);
            Assert.IsNull(_peticiones[0].Confirmar);
            Assert.IsNull(_peticiones[0].Concepto, "Vacío: lo propone la API");
            Assert.AreEqual(new DateTime(2026, 11, 30), _peticiones[0].Fecha);
            Assert.IsTrue(vm.PuedeContabilizar);
            StringAssert.Contains(vm.TextoAsiento, "52200000 al debe / 74000005 al haber");
            StringAssert.Contains(vm.TextoAsiento, "SUBV_1126");
            StringAssert.Contains(vm.TextoAsiento, "delegación ALG");
            Assert.IsTrue(vm.HayAvisos);
            StringAssert.Contains(vm.TituloResultado, "Ensayo");

            await vm.ContabilizarAsync();

            Assert.AreEqual(2, _peticiones.Count);
            Assert.IsFalse(_peticiones[1].Ensayo);
            Assert.AreEqual(20M, _peticiones[1].Horas);
            Assert.AreEqual(4, _peticiones[1].Sesiones);
            Assert.IsTrue(vm.Contabilizado);
            Assert.IsFalse(vm.PuedeContabilizar, "No se contabiliza dos veces");
            StringAssert.Contains(vm.Estado, "asiento nº 123456");
            StringAssert.Contains(vm.TextoAsiento, "Asiento nº 123456");
            Assert.AreEqual("40 de 360 h ejecutadas (11,1 %)", vm.TextoHoras, "La cabecera se refresca");
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CambiarDatosTrasElEnsayo_LoInvalida_YNoSeContabiliza()
        {
            var vm = Crear();
            vm.Horas = 20M;
            await vm.CalcularAsync();
            Assert.IsTrue(vm.PuedeContabilizar);

            vm.Horas = 25M;

            Assert.IsFalse(vm.PuedeContabilizar);
            Assert.IsFalse(vm.ContabilizarCommand.CanExecute(null));
            Assert.IsNull(vm.Resultado);
            StringAssert.Contains(vm.Estado, "Calcular");

            await vm.ContabilizarAsync();
            Assert.AreEqual(1, _peticiones.Count, "Solo el ensayo: no se ha contabilizado nada");

            vm.Horas = 20M;
            Assert.IsFalse(vm.PuedeContabilizar, "Volver al dato del ensayo no lo resucita: hay que calcular otra vez");
        }

        [TestMethod]
        public async Task CambiarConceptoOFecha_TambienInvalida()
        {
            var vm = Crear();
            vm.Horas = 20M;
            await vm.CalcularAsync();
            vm.Concepto = "Otro concepto";
            Assert.IsFalse(vm.PuedeContabilizar);

            await vm.CalcularAsync();
            Assert.IsTrue(vm.PuedeContabilizar);
            Assert.AreEqual("Otro concepto", _peticiones.Last().Concepto);
            vm.Fecha = new DateTime(2026, 10, 31);
            Assert.IsFalse(vm.PuedeContabilizar);
        }

        [TestMethod]
        public async Task ErrorDeLaApi_SeEnsenaSuMensaje_YNoHayEnsayo()
        {
            A.CallTo(() => _servicio.ContabilizarEjecucion(A<int>._, A<PeticionEjecucionProyecto>._))
                .ThrowsAsync(new ProyectosApiException("Con 400 horas se pasa de las 360 del curso.", ProyectosService.CODIGO_HORAS_DE_MAS, HttpStatusCode.Conflict));
            var vm = Crear();
            vm.Horas = 400M;

            await vm.CalcularAsync();

            A.CallTo(() => _dialogos.ShowError("Con 400 horas se pasa de las 360 del curso.")).MustHaveHappenedOnceExactly();
            Assert.IsNull(vm.Resultado);
            Assert.IsFalse(vm.PuedeContabilizar);
            Assert.AreEqual("Con 400 horas se pasa de las 360 del curso.", vm.Estado);
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task SinHoras_NoLlamaALaApi()
        {
            var vm = Crear();
            await vm.CalcularAsync();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("más de cero"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, _peticiones.Count);
        }

        [TestMethod]
        public async Task Repetida_SePregunta_YConSiSeRepiteConConfirmar_SinVolverAPreguntarAlContabilizar()
        {
            int llamadas = 0;
            A.CallTo(() => _servicio.ContabilizarEjecucion(A<int>._, A<PeticionEjecucionProyecto>._))
                .ReturnsLazily((int id, PeticionEjecucionProyecto p) =>
                {
                    _peticiones.Add(p);
                    llamadas++;
                    if (p.Confirmar != true)
                    {
                        throw new ProyectosApiException("Ya hay 20 horas contabilizadas el 30/11/26.", ProyectosService.CODIGO_EJECUCION_REPETIDA, HttpStatusCode.Conflict);
                    }
                    return Task.FromResult(Respuesta(p));
                });
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            var vm = Crear();
            vm.Horas = 20M;

            await vm.CalcularAsync();

            Assert.AreEqual(2, llamadas);
            Assert.IsNull(_peticiones[0].Confirmar);
            Assert.AreEqual(true, _peticiones[1].Confirmar);
            Assert.IsTrue(_peticiones[1].Ensayo);
            Assert.IsTrue(vm.PuedeContabilizar);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>.That.Contains("Ya hay 20 horas"), true)).MustHaveHappenedOnceExactly();

            await vm.ContabilizarAsync();

            Assert.AreEqual(3, llamadas);
            Assert.IsFalse(_peticiones[2].Ensayo);
            Assert.AreEqual(true, _peticiones[2].Confirmar);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Contabilizado);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Repetida_ConNo_NoSeRepite_NiHayEnsayo()
        {
            A.CallTo(() => _servicio.ContabilizarEjecucion(A<int>._, A<PeticionEjecucionProyecto>._))
                .ThrowsAsync(new ProyectosApiException("Ya hay horas ese día.", ProyectosService.CODIGO_EJECUCION_REPETIDA, HttpStatusCode.Conflict));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(false);
            var vm = Crear();
            vm.Horas = 20M;

            await vm.CalcularAsync();

            A.CallTo(() => _servicio.ContabilizarEjecucion(A<int>._, A<PeticionEjecucionProyecto>._)).MustHaveHappenedOnceExactly();
            Assert.IsNull(vm.Resultado);
            Assert.IsFalse(vm.PuedeContabilizar);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cerrar_TrasContabilizar_DevuelveOK()
        {
            var vm = Crear();
            ResultadoDialogo? cierre = null;
            vm.RequestClose += r => cierre = r;
            vm.Horas = 20M;
            await vm.CalcularAsync();
            await vm.ContabilizarAsync();

            vm.CerrarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, cierre?.Result);
            Assert.IsTrue(cierre!.Parameters.GetValue<bool>(ContabilizarHorasProyectoDialogViewModel.PARAMETRO_CONTABILIZADO));
        }
    }

    /// <summary>Cursos subvencionados: la lista de ejecuciones y «Adoptar un apunte ya contabilizado…».</summary>
    [TestClass]
    public class EjecucionesProyectoViewModelTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;

        private static readonly ProyectoModel Curso = new ProyectoModel
        {
            Id = 7, Codigo = "IMPP0108-2026-1", Nombre = "Curso", Estado = "Abierto", PresupuestoIngresos = 45954M, HorasTotales = 360M
        };

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _servicio.LeerEjecuciones(7)).Returns(Task.FromResult(new EjecucionesProyectoModel
            {
                ProyectoId = 7,
                PresupuestoIngresos = 45954M,
                HorasTotales = 360M,
                HorasEjecutadas = 20M,
                ImporteReconocido = 2553M,
                PorcentajeEjecutado = 5.56M,
                HorasPendientes = 340M,
                ImportePendiente = 43401M,
                Ejecuciones = new List<EjecucionProyectoModel>
                {
                    new EjecucionProyectoModel { Id = 1, Fecha = new DateTime(2026, 10, 21), Horas = 20M, Sesiones = 4, Importe = 2553M, Origen = "Adoptada" }
                }
            }));
        }

        [TestMethod]
        public async Task Cargar_ProyectoConHoras_EnsenaLasEjecucionesYSusTotales()
        {
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);

            Assert.IsTrue(vm.HayProyecto);
            Assert.AreEqual(1, vm.Ejecuciones.Count);
            Assert.AreEqual("Ejecutado: 20 de 360 h (5,6 %) · reconocido 2.553,00 € de 45.954,00 €", vm.TextoEjecutado);
            Assert.AreEqual("Pendiente: 340 h · 43.401,00 €", vm.TextoPendiente);
            Assert.AreEqual("Total (1 ejecución): 20 h · 4 sesiones · 2.553,00 €", vm.TextoTotales);
        }

        [TestMethod]
        public async Task Cargar_ProyectoSinHoras_NoPideNada_YSeOculta()
        {
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            await vm.CargarAsync(new ProyectoModel { Id = 8, Codigo = "FERIA", Estado = "Abierto" });

            Assert.IsFalse(vm.HayProyecto);
            Assert.AreEqual(0, vm.Ejecuciones.Count);
            A.CallTo(() => _servicio.LeerEjecuciones(8)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cargar_Error_SeEnsenaEnElPanel()
        {
            A.CallTo(() => _servicio.LeerEjecuciones(7)).ThrowsAsync(new ProyectosApiException("Los proyectos todavía no están activados en el servidor.", "SIN_TABLA", HttpStatusCode.ServiceUnavailable));
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            Assert.IsTrue(vm.HayError);
            Assert.AreEqual("Los proyectos todavía no están activados en el servidor.", vm.Error);
        }

        [TestMethod]
        public async Task Adoptar_ConConfirmacion_MandaElApunteYLasHoras_YRecarga()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarEjecucion(7, A<PeticionAdoptarEjecucion>._))
                .Returns(Task.FromResult(new ResultadoEjecucionProyectoModel { Mensaje = "Apunte 98765 adoptado: 20 horas.", Avisos = new List<string> { "Revise el documento." } }));
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            bool cambiado = false;
            vm.Cambiado += (s, e) => cambiado = true;
            await vm.CargarAsync(Curso);
            vm.PrepararAdoptar(98765);
            vm.HorasAdoptar = 20M;
            vm.SesionesAdoptar = 4;

            await vm.AdoptarAsync();

            A.CallTo(() => _servicio.AdoptarEjecucion(7, A<PeticionAdoptarEjecucion>.That.Matches(p =>
                p.NumeroOrdenApunte == 98765 && p.Horas == 20M && p.Sesiones == 4))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.LeerEjecuciones(7)).MustHaveHappenedTwiceExactly();
            StringAssert.Contains(vm.ResultadoAdoptar, "Apunte 98765 adoptado");
            StringAssert.Contains(vm.ResultadoAdoptar, "Revise el documento.");
            Assert.IsNull(vm.NumeroOrdenAdoptar);
            Assert.IsTrue(cambiado);
        }

        [TestMethod]
        public async Task Adoptar_SinNumeroDeOrden_NoLlama()
        {
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            vm.HorasAdoptar = 20M;

            await vm.AdoptarAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("número de orden"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.AdoptarEjecucion(A<int>._, A<PeticionAdoptarEjecucion>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Adoptar_ErrorDeLaApi_SeEnsenaSuMensaje()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(true);
            A.CallTo(() => _servicio.AdoptarEjecucion(7, A<PeticionAdoptarEjecucion>._))
                .ThrowsAsync(new ProyectosApiException("El apunte 98765 no es de la cuenta 74000005.", null, HttpStatusCode.BadRequest));
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            vm.PrepararAdoptar(98765);
            vm.HorasAdoptar = 20M;

            await vm.AdoptarAsync();

            A.CallTo(() => _dialogos.ShowError("El apunte 98765 no es de la cuenta 74000005.")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(98765, vm.NumeroOrdenAdoptar, "Se queda para corregirlo");
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Adoptar_DiceNo_NoLlama()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, true)).Returns(false);
            var vm = new EjecucionesProyectoViewModel(_servicio, _dialogos);
            await vm.CargarAsync(Curso);
            vm.PrepararAdoptar(98765);
            vm.HorasAdoptar = 20M;

            await vm.AdoptarAsync();

            A.CallTo(() => _servicio.AdoptarEjecucion(A<int>._, A<PeticionAdoptarEjecucion>._)).MustNotHaveHappened();
        }
    }

    /// <summary>Cursos subvencionados en la ventana de Proyectos: el botón y adoptar desde «Apuntes por imputar».</summary>
    [TestClass]
    public class ProyectosViewModelHorasTests
    {
        private IProyectosService _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private List<ProyectoModel> _proyectos = null!;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IProyectosService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _proyectos = new List<ProyectoModel>
            {
                new ProyectoModel { Id = 7, Codigo = "IMPP0108-2026-1", Nombre = "Curso", Tipo = "CursoSEPE", Estado = "Abierto", PresupuestoIngresos = 45954M, HorasTotales = 360M },
                new ProyectoModel { Id = 8, Codigo = "FERIA-2026", Nombre = "Feria", Tipo = "Feria", Estado = "Abierto" },
                new ProyectoModel { Id = 9, Codigo = "IMPP0108-2025-1", Nombre = "Curso viejo", Tipo = "CursoSEPE", Estado = "Cerrado", PresupuestoIngresos = 1000M, HorasTotales = 10M }
            };
            A.CallTo(() => _servicio.Listar(A<string>._, A<bool>._, A<string?>._, A<string?>._))
                .ReturnsLazily(() => Task.FromResult(_proyectos.ToList()));
        }

        private async Task<ProyectosViewModel> Crear()
        {
            var vm = new ProyectosViewModel(_servicio, _dialogos, null, () => new DateTime(2026, 12, 2), _ => { });
            await vm.BuscarAsync();
            return vm;
        }

        [TestMethod]
        public async Task ContabilizarHoras_AbreElDialogoConElProyecto_YRefresca()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 7);
            Assert.IsTrue(vm.ContabilizarHorasCommand.CanExecute(null));

            await vm.ContabilizarHorasAsync();

            A.CallTo(() => _dialogos.ShowDialogAsync(ContabilizarHorasProyectoDialogViewModel.NOMBRE,
                A<ParametrosDialogo>.That.Matches(p => p.GetValue<ProyectoModel>(ContabilizarHorasProyectoDialogViewModel.PARAMETRO_PROYECTO).Id == 7)))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.Listar(A<string>._, A<bool>._, A<string?>._, A<string?>._)).MustHaveHappened(4, Times.Exactly);
        }

        [TestMethod]
        public async Task ContabilizarHoras_SinHorasTotales_LoDice_SinAbrirElDialogo()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 8);

            await vm.ContabilizarHorasAsync();

            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("presupuesto de ingresos y horas totales"))).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ContabilizarHoras_ProyectoCerrado_NoSePuede()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 9);
            Assert.IsFalse(vm.ContabilizarHorasCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task ElegirProyectoConHoras_CargaSusEjecuciones()
        {
            var vm = await Crear();
            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 7);
            A.CallTo(() => _servicio.LeerEjecuciones(7)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(vm.Ejecuciones.HayProyecto);

            vm.ProyectoSeleccionado = vm.Proyectos.First(p => p.Id == 8);
            Assert.IsFalse(vm.Ejecuciones.HayProyecto);
        }

        [TestMethod]
        public async Task AdoptarDesdeApuntes_EligeSuProyecto_YPreparaElFormulario()
        {
            var vm = await Crear();
            vm.PestanaSeleccionada = ProyectosViewModel.PESTANA_CUENTA;
            var apunte = new ApunteProyectoModel
            {
                NumeroOrden = 98765,
                Naturaleza = "Ingreso",
                Imputaciones = new List<ImputacionApunteModel> { new ImputacionApunteModel { ProyectoId = 7, Importe = 2553M } }
            };

            vm.AdoptarApunteCommand.Execute(apunte);

            Assert.AreEqual(7, vm.ProyectoSeleccionado?.Id);
            Assert.AreEqual(ProyectosViewModel.PESTANA_PROYECTOS, vm.PestanaSeleccionada);
            Assert.AreEqual(98765, vm.Ejecuciones.NumeroOrdenAdoptar);
            Assert.IsTrue(vm.Ejecuciones.AdoptarAbierto);
            StringAssert.Contains(vm.Resumen, "98765");
        }
    }
}

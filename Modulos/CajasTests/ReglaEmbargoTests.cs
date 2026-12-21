using FakeItEasy;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;

namespace CajasTests
{
    /// <summary>
    /// Carlos 21/12/26: el embargo de nómina con el formato nuevo del banco (17/016, «01600054DIS / TRIBUTOS», sin nombre ni
    /// expediente) lo reconoce la API por el apunte de nómina pendiente de la 46500004 (GET api/Bancos/EmbargoNominaPendiente).
    /// Caso real: 11,69 € el 26/11/2026, «Embargo Miguel (Ayto. Torrejón)». El formato antiguo (04/002 y 99/067 con expediente), igual.
    /// </summary>
    [TestClass]
    public class ReglaEmbargoTests
    {
        private const string MIGUEL = "Embargo Miguel (Ayto. Torrejón)";
        private static readonly DateTime CARGO = new(2026, 11, 26);
        private IBancosService _bancosService = null!;
        private ReglaEmbargo _regla = null!;
        private readonly BancoDTO _banco = new() { Empresa = "1", Codigo = "5", CuentaContable = "57200013" };

        [TestInitialize]
        public void Setup()
        {
            _bancosService = A.Fake<IBancosService>();
            _regla = new ReglaEmbargo(_bancosService);
        }

        private static ApunteBancarioDTO Tributos(decimal importe = -11.69m, string registro05 = "01600054DIS / TRIBUTOS", string comun = "17", string propio = "016") => new()
        {
            Id = 4242,
            ConceptoComun = comun,
            ConceptoPropio = propio,
            ClaveDebeOHaberMovimiento = importe < 0 ? "1" : "2",
            ImporteMovimiento = importe,
            FechaOperacion = CARGO,
            Referencia1 = string.Empty,
            Referencia2 = string.Empty,
            RegistrosConcepto =
            [
                new RegistroComplementarioConcepto { CodigoDato = "01", Concepto = "TRIBUTOS" },
                new RegistroComplementarioConcepto { CodigoDato = "05", Concepto = registro05 }
            ]
        };

        private void ApiDevuelve(EmbargoNominaPendienteDTO? respuesta)
        {
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).Returns(respuesta!);
        }

        private static EmbargoNominaPendienteDTO Pendiente() => new()
        {
            Empresa = "1", Cuenta = "46500004", Importe = 11.69m, Fecha = CARGO, Encontrado = true, Pendientes = 1,
            Concepto = MIGUEL, Documento = "NOMINA", FechaNomina = CARGO, Mensaje = "sin saldar"
        };

        [TestMethod]
        public void FormatoNuevo_ConEmbargoPendiente_EsContabilizableConElAsientoEsperado()
        {
            ApiDevuelve(Pendiente());
            ApunteBancarioDTO cargo = Tributos();

            Assert.IsTrue(_regla.EsContabilizable([cargo], []));
            ReglaContabilizacionResponse respuesta = _regla.ApuntesContabilizar([cargo], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            PreContabilidadDTO linea = respuesta.Lineas[0];
            Assert.AreEqual("_ConcBanco", linea.Diario);
            Assert.AreEqual("46500004", linea.Cuenta);
            Assert.AreEqual(11.69m, linea.Debe);
            Assert.AreEqual("57200013", linea.Contrapartida);
            Assert.AreEqual(MIGUEL, linea.Concepto);
            Assert.AreEqual("NOMINA", linea.Documento);
            Assert.AreEqual("ALG", linea.Delegacion);
            Assert.AreEqual(new DateOnly(2026, 11, 26), linea.Fecha);
            // Una sola llamada: ApuntesContabilizar reutiliza la de EsContabilizable
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(-11.69m, CARGO, "1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void FormatoNuevo_ConApuntesDeContabilidadSeleccionados_TambienEsContabilizable()
        {
            ApiDevuelve(Pendiente());

            Assert.IsTrue(_regla.EsContabilizable([Tributos()], [new ContabilidadDTO { Id = 1 }]));
        }

        [TestMethod]
        public void FormatoNuevo_SinDocumentoEnLaApi_DocumentoNomina()
        {
            EmbargoNominaPendienteDTO datos = Pendiente();
            datos.Documento = null!;
            ApiDevuelve(datos);

            Assert.AreEqual("NOMINA", _regla.ApuntesContabilizar([Tributos()], [], _banco).Lineas[0].Documento);
        }

        [TestMethod]
        public void FormatoNuevo_SinApuntePendiente_NoEsContabilizable()
        {
            ApiDevuelve(new EmbargoNominaPendienteDTO { Encontrado = false, Mensaje = "No hay ningún embargo de nómina de 11,69 €" });

            Assert.IsFalse(_regla.EsContabilizable([Tributos()], []));
            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([Tributos()], [], _banco));
            StringAssert.Contains(ex.Message, "No hay ningún embargo");
        }

        [TestMethod]
        public void FormatoNuevo_YaSaldado_NoEsContabilizable()
        {
            ApiDevuelve(new EmbargoNominaPendienteDTO { Encontrado = false, Pendientes = 0, Mensaje = "ya están saldados" });

            Assert.IsFalse(_regla.EsContabilizable([Tributos()], []));
        }

        [TestMethod]
        public void FormatoNuevo_ImporteDistinto_NoEsContabilizable()
        {
            // La API busca por el importe del cargo: con 11,70 € no encuentra la nómina de 11,69
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(-11.69m, A<DateTime>._, A<string>._)).Returns(Pendiente());
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(-11.70m, A<DateTime>._, A<string>._))
                .Returns(new EmbargoNominaPendienteDTO { Encontrado = false });

            Assert.IsFalse(_regla.EsContabilizable([Tributos(-11.70m)], []));
        }

        [TestMethod]
        public void FormatoNuevo_DosCandidatosDistintos_NoEsContabilizable()
        {
            ApiDevuelve(new EmbargoNominaPendienteDTO { Encontrado = false, Dudoso = true, Pendientes = 2, Mensaje = "empleados distintos" });

            Assert.IsFalse(_regla.EsContabilizable([Tributos()], []));
            // Aunque la API dijera «encontrado» a la vez que «dudoso», no
            Assert.IsFalse(ReglaEmbargo.EsEmbargoPendiente(new EmbargoNominaPendienteDTO { Encontrado = true, Dudoso = true, Concepto = MIGUEL }));
        }

        [TestMethod]
        public void OtroTributo17016SinLaMarca_NoEsContabilizableNiLlamaALaApi()
        {
            ApiDevuelve(Pendiente());

            Assert.IsFalse(_regla.EsContabilizable([Tributos(registro05: "COREAYUNTAMIENTO DE ALGETE")], []));
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Abono_NoEsContabilizableNiLlamaALaApi()
        {
            ApiDevuelve(Pendiente());

            Assert.IsFalse(_regla.EsContabilizable([Tributos(11.69m)], []));
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void OtrosCodigos_NoSonElFormatoNuevo()
        {
            Assert.IsFalse(ReglaEmbargo.EsCargoTributos(Tributos(comun: "04", propio: "002")));
            Assert.IsTrue(ReglaEmbargo.EsCargoTributos(Tributos(registro05: "0160 0054DIS / TRIBUTOS")), "con espacios en medio");
        }

        [TestMethod]
        public void FormatoNuevo_LaApiNoResponde_NoEsContabilizableAlEvaluarYErrorClaroAlContabilizar()
        {
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(A<decimal>._, A<DateTime>._, A<string>._))
                .Throws(new Exception("sin conexión"));

            // El ViewModel se traga las excepciones al evaluar: botón gris
            Assert.ThrowsException<Exception>(() => _regla.EsContabilizable([Tributos()], []));
            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([Tributos()], [], _banco));
            StringAssert.Contains(ex.Message, "No se ha contabilizado nada");
        }

        [TestMethod]
        public void FormatoNuevo_SinServicio_NoEsContabilizable()
        {
            Assert.IsFalse(new ReglaEmbargo().EsContabilizable([Tributos()], []));
        }

        #region Formato antiguo: igual que antes

        private static ApunteBancarioDTO Juzgado(string comun, string propio, string expediente) => new()
        {
            Id = 3131,
            ConceptoComun = comun,
            ConceptoPropio = propio,
            ImporteMovimiento = -11.69m,
            FechaOperacion = new DateTime(2026, 10, 28),
            Referencia1 = "0000000000",
            Referencia2 = "00000000000000123456789012",
            RegistrosConcepto =
            [
                new RegistroComplementarioConcepto { Concepto = "TRANSFERENCIA" },
                new RegistroComplementarioConcepto { Concepto = "JUZGADO 1 TORREJON" },
                new RegistroComplementarioConcepto { Concepto = expediente }
            ]
        };

        [TestMethod]
        public void FormatoAntiguo_04002ConExpediente_ComoAntes()
        {
            ApunteBancarioDTO cargo = Juzgado("04", "002", "3202-0000-05-0233-20");
            ContabilidadDTO[] conta = [new ContabilidadDTO { Id = 1 }];

            Assert.IsTrue(_regla.EsContabilizable([cargo], conta));
            PreContabilidadDTO linea = _regla.ApuntesContabilizar([cargo], conta, _banco).Lineas.Single();

            Assert.AreEqual("_ConcBanco", linea.Diario);
            Assert.AreEqual("46500004", linea.Cuenta);
            Assert.AreEqual("Embargo Juzgado 1 Torrejon", linea.Concepto);
            Assert.AreEqual("3456789012", linea.Documento);
            Assert.AreEqual("ALG", linea.Delegacion);
            Assert.AreEqual(11.69m, linea.Debe);
            Assert.AreEqual("57200013", linea.Contrapartida);
            Assert.AreEqual(new DateOnly(2026, 10, 28), linea.Fecha);
            A.CallTo(() => _bancosService.LeerEmbargoNominaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void FormatoAntiguo_99067ConExp_ComoAntes()
        {
            Assert.IsTrue(_regla.EsContabilizable([Juzgado("99", "067", "PAGO EXP.2300000533 NOMINA")], [new ContabilidadDTO { Id = 1 }]));
            Assert.IsTrue(new ReglaEmbargo().EsContabilizable([Juzgado("99", "067", "exp.2300000533")], [new ContabilidadDTO { Id = 1 }]));
        }

        [TestMethod]
        public void FormatoAntiguo_SinApunteDeContabilidadOConOtroExpediente_ComoAntesNo()
        {
            Assert.IsFalse(_regla.EsContabilizable([Juzgado("04", "002", "3202-0000-05-0233-20")], []));
            Assert.IsFalse(_regla.EsContabilizable([Juzgado("04", "002", "OTRO EXPEDIENTE")], [new ContabilidadDTO { Id = 1 }]));
            Assert.AreEqual(0, _regla.ApuntesContabilizar([Juzgado("04", "002", "3202-0000-05-0233-20")], [], _banco).Lineas?.Count ?? 0);
        }

        #endregion
    }
}

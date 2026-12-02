using FakeItEasy;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;

namespace CajasTests
{
    [TestClass]
    public class ReglaSubvencionComunidadMadridTests
    {
        private IBancosService _bancosService = null!;
        private ReglaSubvencionComunidadMadrid _regla = null!;
        private BancoDTO _banco = null!;

        [TestInitialize]
        public void Setup()
        {
            _bancosService = A.Fake<IBancosService>();
            _regla = new ReglaSubvencionComunidadMadrid(_bancosService);
            _banco = new BancoDTO { Empresa = "1", CuentaContable = "57200013" };
        }

        private static ApunteBancarioDTO Movimiento(decimal importe, params (string concepto, string concepto2)[] registros)
        {
            return new ApunteBancarioDTO
            {
                Id = 77,
                ConceptoComun = "02",
                ConceptoPropio = "001",
                ImporteMovimiento = importe,
                FechaOperacion = new DateTime(2026, 12, 2),
                Referencia1 = "0000000000",
                Referencia2 = "1234567890",
                RegistrosConcepto = registros
                    .Select(r => new RegistroComplementarioConcepto { Concepto = r.concepto, Concepto2 = r.concepto2 })
                    .ToList()
            };
        }

        private static ApunteBancarioDTO MovimientoReal(decimal importe = 28460.25m) => Movimiento(importe,
            ("ADMÓN.COMUNIDAD DE MADRID              ", "                                      "),
            ("EST FCCC/2026/9543 - L2 - NUEVA VISION,", " S.A. PAGO ANTICIPO                    "));

        private static SubvencionExpedienteDTO Contabilizable() => new()
        {
            Expediente = "2026/9543",
            Encontrado = true,
            Curso = "MPE0210",
            CuentaSubvencion = "47080001",
            Delegacion = "ALG",
            NumeroPago = 2,
            Porcentaje = 0.35m,
            ConceptoPropuesto = "Pago 35% inicio curso MPE0210 2026",
            Contabilizable = true
        };

        #region Reconocer el texto y sacar el expediente

        [TestMethod]
        public void ExtraerExpediente_MovimientoReal_DevuelveElExpediente()
        {
            Assert.AreEqual("2026/9543", ReglaSubvencionComunidadMadrid.ExtraerExpediente(MovimientoReal()));
        }

        [TestMethod]
        public void ExtraerExpediente_ConMinusculasYEspacios_DevuelveElExpediente()
        {
            ApunteBancarioDTO apunte = Movimiento(1000m,
                ("admón. comunidad  de   madrid", ""),
                ("est fccc / 2026 / 9546 - l2 - nueva vision", ""));

            Assert.AreEqual("2026/9546", ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        [TestMethod]
        public void ExtraerExpediente_TextoEnLasReferencias_DevuelveElExpediente()
        {
            ApunteBancarioDTO apunte = Movimiento(1000m, ("TRANSFERENCIA", ""));
            apunte.Referencia1 = "COMUNIDAD DE MADRID";
            apunte.Referencia2 = "FCCC/2026/9544";

            Assert.AreEqual("2026/9544", ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        [TestMethod]
        public void ExtraerExpediente_ExpedienteEntreLasDosMitadesDelRegistro_DevuelveElExpediente()
        {
            ApunteBancarioDTO apunte = Movimiento(1000m,
                ("ADMÓN.COMUNIDAD DE MADRID EST FCCC/2026/", "9545 - L2 - NUEVA VISION, S.A."));

            Assert.AreEqual("2026/9545", ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        [TestMethod]
        public void ExtraerExpediente_PagoNoIngreso_DevuelveNull()
        {
            Assert.IsNull(ReglaSubvencionComunidadMadrid.ExtraerExpediente(MovimientoReal(-28460.25m)));
        }

        [TestMethod]
        public void ExtraerExpediente_ComunidadDeMadridSinExpediente_DevuelveNull()
        {
            ApunteBancarioDTO apunte = Movimiento(500m, ("ADMÓN.COMUNIDAD DE MADRID", ""), ("DEVOLUCION TASAS 2026", ""));

            Assert.IsNull(ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        [TestMethod]
        public void ExtraerExpediente_ExpedienteSinComunidadDeMadrid_DevuelveNull()
        {
            ApunteBancarioDTO apunte = Movimiento(500m, ("TRANSFERENCIA DE UN CLIENTE", ""), ("REF FCCC/2026/9543", ""));

            Assert.IsNull(ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        [TestMethod]
        public void ExtraerExpediente_AyuntamientoDeMadrid_DevuelveNull()
        {
            ApunteBancarioDTO apunte = Movimiento(500m, ("COREAYUNTAMIENTO DE MADRID", " IBI"));

            Assert.IsNull(ReglaSubvencionComunidadMadrid.ExtraerExpediente(apunte));
        }

        #endregion

        #region EsContabilizable

        [TestMethod]
        public void EsContabilizable_OtroIngreso_DevuelveFalseSinLlamarALaApi()
        {
            ApunteBancarioDTO apunte = Movimiento(120m, ("TRANSFERENCIA PELUQUERIA PEPA", ""), ("FACTURA NV26/1234", ""));

            bool resultado = _regla.EsContabilizable([apunte], []);

            Assert.IsFalse(resultado);
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void EsContabilizable_VariosMovimientos_DevuelveFalse()
        {
            bool resultado = _regla.EsContabilizable([MovimientoReal(), MovimientoReal()], []);

            Assert.IsFalse(resultado);
        }

        [TestMethod]
        public void EsContabilizable_LaApiDiceQueSi_PreguntaPorElExpedienteYElImporte()
        {
            A.CallTo(() => _bancosService.LeerSubvencionExpediente("1", "2026/9543", 28460.25m)).Returns(Contabilizable());

            bool resultado = _regla.EsContabilizable([MovimientoReal()], []);

            Assert.IsTrue(resultado);
        }

        [TestMethod]
        public void EsContabilizable_LaApiDiceQueNo_DevuelveFalse()
        {
            SubvencionExpedienteDTO datos = Contabilizable();
            datos.Contabilizable = false;
            datos.ConceptoPropuesto = null;
            datos.MotivoNoContabilizable = "El tercer pago se contabiliza a mano.";
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).Returns(datos);

            bool resultado = _regla.EsContabilizable([MovimientoReal()], []);

            Assert.IsFalse(resultado);
        }

        #endregion

        #region ApuntesContabilizar

        [TestMethod]
        public void ApuntesContabilizar_Contabilizable_BancoAlDebeYSubvencionAlHaber()
        {
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).Returns(Contabilizable());
            ApunteBancarioDTO apunte = MovimientoReal();
            Assert.IsTrue(_regla.EsContabilizable([apunte], []));

            ReglaContabilizacionResponse respuesta = _regla.ApuntesContabilizar([apunte], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            PreContabilidadDTO linea = respuesta.Lineas[0];
            Assert.AreEqual("47080001", linea.Cuenta);
            Assert.AreEqual(28460.25m, linea.Haber);
            Assert.AreEqual(0m, linea.Debe);
            Assert.AreEqual("57200013", linea.Contrapartida);
            Assert.AreEqual("_ConcBanco", linea.Diario);
            Assert.AreEqual("2026/9543", linea.Documento);
            Assert.AreEqual("ALG", linea.Delegacion);
            Assert.AreEqual("Pago 35% inicio curso MPE0210 2026", linea.Concepto);
            Assert.AreEqual(new DateOnly(2026, 12, 2), linea.Fecha);
            // Se reutiliza la respuesta de EsContabilizable: una sola llamada a la API
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ApuntesContabilizar_SinEvaluarAntes_PreguntaALaApi()
        {
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).Returns(Contabilizable());

            ReglaContabilizacionResponse respuesta = _regla.ApuntesContabilizar([MovimientoReal()], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            A.CallTo(() => _bancosService.LeerSubvencionExpediente("1", "2026/9543", 28460.25m)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void ApuntesContabilizar_NoContabilizable_SinLineas()
        {
            SubvencionExpedienteDTO datos = Contabilizable();
            datos.Contabilizable = false;
            A.CallTo(() => _bancosService.LeerSubvencionExpediente(A<string>._, A<string>._, A<decimal>._)).Returns(datos);

            ReglaContabilizacionResponse respuesta = _regla.ApuntesContabilizar([MovimientoReal()], [], _banco);

            Assert.IsTrue(respuesta.Lineas is null || respuesta.Lineas.Count == 0);
        }

        #endregion
    }
}

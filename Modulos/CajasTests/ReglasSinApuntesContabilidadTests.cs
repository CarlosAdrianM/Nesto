using Nesto.Infrastructure.Contracts;
using FakeItEasy;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;

namespace CajasTests
{
    /// <summary>
    /// Nesto#502: las reglas que salen solo del movimiento bancario (Adelantos nómina, Asociación de
    /// Esteticistas, Ayuntamiento de Madrid, Comisión de remesa de recibos) exigían algún apunte de
    /// contabilidad seleccionado sin usarlo. Si no había ninguno (movimiento 15398, 28/09/26), no generaban
    /// nada: «La regla no ha generado ningún apunte con lo seleccionado».
    /// </summary>
    [TestClass]
    public class ReglasSinApuntesContabilidadTests
    {
        private readonly BancoDTO _banco = new() { Empresa = "1", Codigo = "5", CuentaContable = "57200013" };

        [TestMethod]
        public void AdelantosNomina_SinApuntesDeContabilidad_GeneraLaLineaDel460()
        {
            var adelanto = new ApunteBancarioDTO
            {
                Id = 15398,
                ConceptoComun = "04",
                ConceptoPropio = "002",
                ImporteMovimiento = -275M,
                FechaOperacion = new DateTime(2026, 9, 21),
                Referencia2 = "0000000000123456789",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "TRANSFERENCIA" },
                    new RegistroComplementarioConcepto { Concepto = "ADELANTO NOMINA NUEVA VISION" },
                    new RegistroComplementarioConcepto { Concepto = "SEPTIEMBRE" }
                ]
            };
            var regla = new ReglaAdelantosNomina();

            Assert.IsTrue(regla.EsContabilizable([adelanto], []));
            ReglaContabilizacionResponse respuesta = regla.ApuntesContabilizar([adelanto], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.AreEqual("46000000", respuesta.Lineas[0].Cuenta);
            Assert.AreEqual(275M, respuesta.Lineas[0].Debe);
            Assert.AreEqual("57200013", respuesta.Lineas[0].Contrapartida);
            Assert.AreEqual(1, regla.ApuntesContabilizar([adelanto], null!, _banco).Lineas.Count, "Tampoco con null");
        }

        [TestMethod]
        public void AyuntamientoMadrid_SinApuntesDeContabilidad_GeneraLaLinea()
        {
            var ibi = new ApunteBancarioDTO
            {
                ConceptoComun = "17",
                ConceptoPropio = "016",
                ImporteMovimiento = -120M,
                FechaOperacion = new DateTime(2026, 9, 21),
                Referencia2 = "0000000000123456789",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "COREAYUNTAMIENTO DE MADRID", Concepto2 = " IBI 2026" }
                ]
            };

            ReglaContabilizacionResponse respuesta = new ReglaAyuntamientoMadrid(A.Fake<IServicioDialogos>()).ApuntesContabilizar([ibi], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.AreEqual("63100000", respuesta.Lineas[0].Cuenta);
        }

        [TestMethod]
        public void AsociacionEsteticistas_SinApuntesDeContabilidad_GeneraLaLinea()
        {
            var curso = new ApunteBancarioDTO
            {
                ConceptoComun = "03",
                ConceptoPropio = "049",
                ImporteMovimiento = -80M,
                FechaOperacion = new DateTime(2026, 9, 21),
                Referencia2 = "0000000000123456789",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "COREASOCIACION DE ESTETICISTAS DE LA C" },
                    new RegistroComplementarioConcepto { Concepto = "" },
                    new RegistroComplementarioConcepto { Concepto = "CUOTA" },
                    new RegistroComplementarioConcepto { Concepto = "0123456789012345678901234PROFESORA NOELIA", Concepto2 = "NOELIA" }
                ]
            };

            ReglaContabilizacionResponse respuesta = new ReglaAsociacionEsteticistas().ApuntesContabilizar([curso], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.AreEqual("62920000", respuesta.Lineas[0].Cuenta);
            Assert.AreEqual(80M, respuesta.Lineas[0].Debe);
        }

        [TestMethod]
        public void ComisionRemesaRecibos_SinApuntesDeContabilidad_GeneraLasFacturas()
        {
            IBancosService servicio = A.Fake<IBancosService>();
            var comision = new ApunteBancarioDTO
            {
                Id = 14547,
                ConceptoComun = "17",
                ConceptoPropio = "036",
                ImporteMovimiento = -5.98M,
                FechaOperacion = new DateTime(2026, 7, 27),
                Referencia2 = "A7836825510903RC",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto2 = "PR.FA189642364" },
                    new RegistroComplementarioConcepto { Concepto2 = "PREC.FATUR.DOMICIL" }
                ]
            };
            A.CallTo(() => servicio.LeerApuntesBanco("1", "5", new DateTime(2026, 7, 27), new DateTime(2026, 7, 27)))
                .Returns(Task.FromResult(new List<ApunteBancarioDTO> { comision }));
            A.CallTo(() => servicio.NumeroRecibosRemesa("10903")).Returns(Task.FromResult(38));

            ReglaContabilizacionResponse respuesta = new ReglaComisionRemesaRecibos(servicio).ApuntesContabilizar([comision], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.IsTrue(respuesta.CrearFacturas);
        }

        /// <summary>Carlos 16/12/26, movimiento 16378 (DECORA OFICINA): el botón se encendía y no salía ninguna línea.</summary>
        [TestMethod]
        public void PagoProveedor_SinApuntesDeContabilidad_GeneraLaLineaDelPago()
        {
            IBancosService servicio = A.Fake<IBancosService>();
            var pago = new ApunteBancarioDTO
            {
                Id = 16378,
                ConceptoComun = "99",
                ConceptoPropio = "067",
                ImporteMovimiento = -3589.34M,
                FechaOperacion = new DateTime(2026, 12, 15),
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "Referencia" },
                    new RegistroComplementarioConcepto { Concepto = "Orden de pago" },
                    new RegistroComplementarioConcepto { Concepto = "DECORA OFICINA" }
                ]
            };
            A.CallTo(() => servicio.LeerProveedorPorNombre("DECORA OFICINA")).Returns(Task.FromResult("1258"));
            A.CallTo(() => servicio.PagoPendienteUnico("1258", -3589.34M)).Returns(Task.FromResult(new ExtractoProveedorDTO
            {
                Id = 77, Proveedor = "1258", Contacto = "0", Documento = "89200", DocumentoProveedor = "F-1"
            }));
            var regla = new ReglaPagoProveedor(servicio);

            Assert.IsTrue(regla.EsContabilizable([pago], []));
            ReglaContabilizacionResponse respuesta = regla.ApuntesContabilizar([pago], [], _banco);

            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.AreEqual("1258", respuesta.Lineas[0].Cuenta);
            Assert.AreEqual(3589.34M, respuesta.Lineas[0].Debe);
            Assert.AreEqual(77, respuesta.Lineas[0].Liquidado);
            Assert.AreEqual("57200013", respuesta.Lineas[0].Contrapartida);
            Assert.AreEqual(1, regla.ApuntesContabilizar([pago], null!, _banco).Lineas.Count, "Tampoco con null");
        }

        // Carlos 22/12/26: los dos cargos del 01/12/26 que no reconocía ninguna regla, con el texto real del banco
        [TestMethod]
        public void IbiDeMadrid_ConElTextoEnMinusculasDelBanco_VaALaCuentaDelIbiYAReina()
        {
            var ibi = new ApunteBancarioDTO
            {
                ConceptoComun = "17", ConceptoPropio = "016", ImporteMovimiento = -1052.78M, FechaOperacion = new DateTime(2026, 12, 1),
                Referencia2 = "IB1393201322    ",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "COREAyuntamiento de Madrid", Concepto2 = "" },
                    new RegistroComplementarioConcepto { Concepto = "ES92462P2807900B                   ", Concepto2 = "IB1393201322" },
                    new RegistroComplementarioConcepto { Concepto = "TAXSIBI 26AN CIF/A78368255 Cuota: 1.05", Concepto2 = "2,78 0749016VK4704H0002KX CALLE RE" },
                    new RegistroComplementarioConcepto { Concepto = "IN      A, 5 1 00 DR", Concepto2 = "" }
                ]
            };
            var regla = new ReglaAyuntamientoMadrid(A.Fake<IServicioDialogos>());

            Assert.IsTrue(regla.EsContabilizable([ibi], []));
            PreContabilidadDTO linea = regla.ApuntesContabilizar([ibi], [], _banco).Lineas.Single();

            Assert.AreEqual("63100000", linea.Cuenta);
            Assert.AreEqual("REI", linea.Delegacion);
            Assert.AreEqual(1052.78M, linea.Debe);
            Assert.AreEqual("1393201322", linea.Documento);
        }

        [TestMethod]
        public void SeguroDeAccidentesDeMapfre_VaALa625ComoOtrosAnos_ConElReciboDeDocumento()
        {
            var mapfre = new ApunteBancarioDTO
            {
                ConceptoComun = "03", ConceptoPropio = "035", ImporteMovimiento = -325.73M, FechaOperacion = new DateTime(2026, 12, 1),
                Referencia2 = "030020542806    ",
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "COREMAPFRE VIDA S.A", Concepto2 = "" },
                    new RegistroComplementarioConcepto { Concepto = "ES92001A28229599                   ", Concepto2 = "030020542806" },
                    new RegistroComplementarioConcepto { Concepto = "RECIBO:8827994670 POLIZA:0551880235124", Concepto2 = "  DEL 01122026 AL 01122027 NIF" },
                    new RegistroComplementarioConcepto { Concepto = ":A      78368255     ACCIDENTES COLECT", Concepto2 = "IVOSAC3-CONVENIOS          Tef:900" }
                ]
            };
            var regla = new ReglaSeguroAccidentesMapfre();

            Assert.IsTrue(regla.EsContabilizable([mapfre], []));
            PreContabilidadDTO linea = regla.ApuntesContabilizar([mapfre], [], _banco).Lineas.Single();

            Assert.AreEqual("62500000", linea.Cuenta);
            Assert.AreEqual("ALG", linea.Delegacion);
            Assert.AreEqual("ADM", linea.Departamento);
            Assert.AreEqual("CA", linea.CentroCoste);
            Assert.AreEqual(325.73M, linea.Debe);
            Assert.AreEqual("8827994670", linea.Documento);
            Assert.AreEqual("Mapfre convenio colectivo accidentes anual", linea.Concepto);

            // Otro recibo de Mapfre Vida (otra póliza, otro ramo) no es este seguro
            mapfre.RegistrosConcepto[2].Concepto = "RECIBO:8548615060 POLIZA:0961470017427";
            mapfre.RegistrosConcepto[3] = new RegistroComplementarioConcepto { Concepto = "SEGURO DE VIDA", Concepto2 = "" };
            Assert.IsFalse(regla.EsContabilizable([mapfre], []));
        }

        private static IEnumerable<object[]> ReglasSoloDelBanco()
        {
            yield return [new ReglaAyuntamientoAlcobendas(), "17", "016", "COREAYTO DE ALCOBENDAS", "63100003"];
            yield return [new ReglaAyuntamientoAlgete(), "17", "016", "COREAYUNTAMIENTO DE ALGETE", "63100003"];
            yield return [new ReglaComunidadPropietariosAlcobendas(), "03", "029", "CORECOM. PROP. LA GRANJA, 1", "62100006"];
            yield return [new ReglaComunidadPropietariosAlgete(), "03", "029", "COREC.P. POLIGONO INDUSTRIAL RIO TIETAR", "62100005"];
            yield return [new ReglaComunidadPropietariosReina(), "03", "029", "CORECOMUNIDAD PROP. REINA, 5", "62100002"];
            yield return [new ReglaSegurosSaludPrivados(), "03", "035", "COREDKV SEGUROS Y REASEGUROS, S.A.", "64900005"];
            IContabilidadService contabilidad = A.Fake<IContabilidadService>();
            A.CallTo(() => contabilidad.LeerCuentasPorConcepto(A<string>._, A<string>._, A<DateTime>._, A<DateTime>._))
                .Returns(Task.FromResult(new List<ContabilidadDTO> { new() { Cuenta = "62800000", Delegacion = "ALG", Departamento = "ADM", CentroCoste = "CA" } }));
            yield return [new ReglaGastoPeriodico(contabilidad), "03", "035", "CORECOMPANIA DE LA LUZ", "62800000"];
        }

        /// <summary>Si el botón se enciende sin apuntes de contabilidad, la regla tiene que dar su línea sin ellos.</summary>
        [TestMethod]
        public void ReglasQueSalenSoloDelBanco_SinApuntesDeContabilidad_GeneranSuLinea()
        {
            foreach (object[] caso in ReglasSoloDelBanco())
            {
                var regla = (IReglaContabilizacion)caso[0];
                var apunte = new ApunteBancarioDTO
                {
                    ConceptoComun = (string)caso[1],
                    ConceptoPropio = (string)caso[2],
                    ImporteMovimiento = -100M,
                    FechaOperacion = new DateTime(2026, 12, 15),
                    Referencia2 = "0000000000123456789",
                    RegistrosConcepto =
                    [
                        new RegistroComplementarioConcepto { Concepto = (string)caso[3], Concepto2 = "" },
                        new RegistroComplementarioConcepto { Concepto = "0123456789012", Concepto2 = "" },
                        new RegistroComplementarioConcepto { Concepto = "CUOTA DICIEMBRE", Concepto2 = "" },
                        new RegistroComplementarioConcepto { Concepto = "2026", Concepto2 = "" }
                    ]
                };

                Assert.IsTrue(regla.EsContabilizable([apunte], []), regla.Nombre);
                ReglaContabilizacionResponse respuesta = regla.ApuntesContabilizar([apunte], [], _banco);

                Assert.AreEqual(1, respuesta.Lineas.Count, regla.Nombre);
                Assert.AreEqual(caso[4], respuesta.Lineas[0].Cuenta, regla.Nombre);
                Assert.AreEqual(100M, respuesta.Lineas[0].Debe, regla.Nombre);
            }
        }
    }
}

using ControlesUsuario.Dialogs;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Bancos;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Models.ReglasContabilizacion;
using Nesto.Modulos.Cajas.ViewModels;
using Nesto.Modulos.PedidoCompra;

namespace CajasTests
{
    /// <summary>
    /// Carlos 09/12/26: el cargo de Meta Ads en PayPal paga la factura de Meta (1252) registrada desde su PDF, con la
    /// misma línea que ReglaPagoProveedor y la factura que dice GET api/Bancos/PagoMetaPendiente.
    /// </summary>
    [TestClass]
    public class ReglaPagoMetaTests
    {
        private const string DESCRIPCION_BILLPAY = "Pago con Pago de usuario de BillPay preaprobado";
        private IBancosService _bancosService = null!;
        private ReglaPagoMeta _regla = null!;
        private readonly BancoDTO _bancoPaypal = new() { Empresa = "1", Codigo = "7", Nombre = "Paypal", CuentaContable = "57200020" };

        [TestInitialize]
        public void Setup()
        {
            _bancosService = A.Fake<IBancosService>();
            _regla = new ReglaPagoMeta(_bancosService);
        }

        /// <summary>El movimiento tal como lo deja el convertidor del CSV de PayPal y con el signo que le pone el ViewModel al cargarlo.</summary>
        private static ApunteBancarioDTO DesdeCsvPaypal(string bruto, string email, string nombre, string descripcion = DESCRIPCION_BILLPAY, string comision = "0,00")
        {
            string cabecera = "\"Fecha\",\"Hora\",\"Zona horaria\",\"Descripción\",\"Divisa\",\"Bruto \",\"Comisión \",\"Neto\",\"Saldo\",\"Id. de transacción\",\"Correo electrónico del remitente\",\"Nombre\",\"Nombre del banco\",\"Cuenta bancaria\",\"Importe de envío y manipulación\",\"Impuesto de ventas\",\"Id. de factura\",\"Id. de referencia de trans.\"";
            string linea = $"\"27/11/2026\",\"08:35:20\",\"Europe/Berlin\",\"{descripcion}\",\"EUR\",\"{bruto}\",\"{comision}\",\"{bruto}\",\"{bruto}\",\"5AB12345CD6789012\",\"{email}\",\"{nombre}\",\"\",\"\",\"0,00\",\"0,00\",\"\",\"B-1\"";
            ApunteBancarioDTO apunte = new ConvertidorPaypalNuevo().Convertir($"{cabecera}\n{linea}").Apuntes[0];
            if (apunte.ClaveDebeOHaberMovimiento == "1")
            {
                apunte.ImporteMovimiento = -apunte.ImporteMovimiento; // como BancosViewModel.ApuntesBanco
            }
            apunte.Id = 4711;
            return apunte;
        }

        private static ApunteBancarioDTO CargoMetaReal(string bruto = "-50,27")
            => DesdeCsvPaypal(bruto, "paypal-ads-ireland1@fb.com", "Meta Platforms, Inc.");

        private static PagoMetaPendienteDTO RespuestaEjemplo() => new()
        {
            Empresa = "1",
            Proveedor = "1252",
            Importe = -50.27m,
            Fecha = new DateTime(2026, 11, 27),
            Encontrada = true,
            Dudoso = false,
            Factura = new FacturaMetaPendienteDTO
            {
                NumeroOrden = 383324,
                Contacto = "0",
                Fecha = new DateTime(2026, 11, 26),
                Documento = "89115",
                DocumentoProveedor = "FBADS-588-106997973",
                ImportePendiente = 50.27m,
                Delegacion = "ALG",
                FormaVenta = "VAR",
                Dias = 1
            },
            Mensaje = "Factura FBADS-588-106997973 del 26/11/2026, nº orden 383324."
        };

        #region Reconocer el movimiento

        [TestMethod]
        public void EsContabilizable_ConceptoRealDelCsvDePaypal_DevuelveTrue()
        {
            ApunteBancarioDTO cargo = CargoMetaReal();

            Assert.AreEqual("1", cargo.ClaveDebeOHaberMovimiento, "Control: es un cargo");
            Assert.AreEqual("PPA", cargo.ConceptoPropio, "Control: es de PayPal");
            Assert.IsTrue(_regla.EsContabilizable([cargo], []));
            Assert.IsTrue(_regla.EsContabilizable([cargo], null!), "Sin contabilidad seleccionada, también con null");
            A.CallTo(_bancosService).MustNotHaveHappened(); // EsContabilizable no llama a la API
        }

        [TestMethod]
        public void EsContabilizable_SoloMetaPlatformsEnMayusculasYPartido_DevuelveTrue()
        {
            var cargo = new ApunteBancarioDTO
            {
                ConceptoComun = "03",
                ConceptoPropio = "PPA",
                ClaveDebeOHaberMovimiento = "1",
                ImporteMovimiento = -12.10m,
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "PAGO CON PAGO DE USUARIO DE BILLPAY    ", Concepto2 = "PREAPROBADO META PLAT                 " },
                    new RegistroComplementarioConcepto { Concepto = "FORMS, INC.                           ", Concepto2 = "" }
                ]
            };

            Assert.IsTrue(_regla.EsContabilizable([cargo], []));
        }

        [TestMethod]
        public void EsContabilizable_ComisionDePaypalConElMismoTexto_DevuelveFalse()
        {
            ApunteBancarioDTO cargo = CargoMetaReal();
            cargo.ConceptoComun = "17"; // la fila de comisión que el convertidor saca aparte

            Assert.IsFalse(_regla.EsContabilizable([cargo], []));
        }

        [TestMethod]
        public void EsContabilizable_ComisionDeUnaVentaDePaypal_DevuelveFalse()
        {
            ApunteBancarioDTO venta = DesdeCsvPaypal("100,00", "clienta@ejemplo.es", "Clienta", "Pago con Pago exprés", "-3,25");
            ApunteBancarioDTO filaComision = new ConvertidorPaypalNuevo().Convertir(
                "\"Fecha\",\"Hora\",\"Zona horaria\",\"Descripción\",\"Divisa\",\"Bruto \",\"Comisión \",\"Neto\",\"Saldo\",\"Id. de transacción\",\"Correo electrónico del remitente\",\"Nombre\"\n" +
                "\"27/11/2026\",\"08:35:20\",\"Europe/Berlin\",\"Pago con Pago exprés\",\"EUR\",\"100,00\",\"-3,25\",\"96,75\",\"96,75\",\"X1\",\"clienta@ejemplo.es\",\"Clienta\"").Apuntes[1];
            filaComision.ImporteMovimiento = -filaComision.ImporteMovimiento;

            Assert.IsFalse(_regla.EsContabilizable([venta], []));
            Assert.IsFalse(_regla.EsContabilizable([filaComision], []));
        }

        [TestMethod]
        public void EsContabilizable_OtroCargoDePaypal_DevuelveFalse()
        {
            ApunteBancarioDTO mailchimp = DesdeCsvPaypal("-276,00", "paypal@mailchimp.com", "MailChimp");

            Assert.IsFalse(_regla.EsContabilizable([mailchimp], []));
        }

        [TestMethod]
        public void EsContabilizable_AbonoDeMeta_DevuelveFalse()
        {
            ApunteBancarioDTO abono = DesdeCsvPaypal("50,27", "paypal-ads-ireland1@fb.com", "Meta Platforms, Inc.");

            Assert.AreEqual("2", abono.ClaveDebeOHaberMovimiento, "Control: es un abono");
            Assert.IsFalse(_regla.EsContabilizable([abono], []));
        }

        [TestMethod]
        public void EsContabilizable_MetaFueraDePaypal_DevuelveFalse()
        {
            ApunteBancarioDTO cargo = CargoMetaReal();
            cargo.ConceptoPropio = "002"; // un movimiento de Caixabank que hablara de Meta

            Assert.IsFalse(_regla.EsContabilizable([cargo], []));
        }

        [TestMethod]
        public void EsContabilizable_ConContabilidadSeleccionadaOVariosMovimientos_DevuelveFalse()
        {
            Assert.IsFalse(_regla.EsContabilizable([CargoMetaReal()], [new ContabilidadDTO { Debe = 50.27m }]));
            Assert.IsFalse(_regla.EsContabilizable([CargoMetaReal(), CargoMetaReal("-10,00")], []));
            Assert.IsFalse(_regla.EsContabilizable(null!, []));
            Assert.IsFalse(_regla.EsContabilizable([], []));
        }

        #endregion

        #region Contabilizar

        [TestMethod]
        public void ApuntesContabilizar_ConLaRespuestaDeEjemplo_GeneraLaLineaDelPagoAProveedor()
        {
            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).Returns(RespuestaEjemplo());

            ReglaContabilizacionResponse respuesta = _regla.ApuntesContabilizar([CargoMetaReal()], [], _bancoPaypal);

            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(-50.27m, new DateTime(2026, 11, 27), A<string>._)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(respuesta.CrearFacturas);
            Assert.AreEqual(1, respuesta.Lineas.Count);
            PreContabilidadDTO linea = respuesta.Lineas[0];
            Assert.AreEqual("_ConcBanco", linea.Diario);
            Assert.AreEqual(Constantes.TiposApunte.PAGO, linea.TipoApunte);
            Assert.AreEqual(Constantes.TiposCuenta.PROVEEDOR, linea.TipoCuenta);
            Assert.AreEqual("1252", linea.Cuenta);
            Assert.AreEqual("0", linea.Contacto);
            Assert.AreEqual("N/Pago S/Fra.FBADS-588-106997973 - 89115", linea.Concepto);
            Assert.AreEqual("89115", linea.Documento);
            Assert.AreEqual("FBADS-588-106997973", linea.FacturaProveedor);
            Assert.AreEqual(new DateOnly(2026, 11, 27), linea.Fecha);
            Assert.AreEqual(new DateOnly(2026, 11, 27), linea.FechaVto);
            Assert.AreEqual("ALG", linea.Delegacion);
            Assert.AreEqual("VAR", linea.FormaVenta);
            Assert.AreEqual(Constantes.FormasPago.TRANSFERENCIA, linea.FormaPago);
            Assert.AreEqual(50.27m, linea.Debe);
            Assert.AreEqual(0m, linea.Haber);
            Assert.AreEqual(383324, linea.Liquidado);
            Assert.AreEqual("57200020", linea.Contrapartida);
        }

        [TestMethod]
        public void ApuntesContabilizar_SinFactura_LanzaElMensajeYNoGeneraLineas()
        {
            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).Returns(new PagoMetaPendienteDTO
            {
                Empresa = "1",
                Proveedor = "1252",
                Importe = -50.27m,
                Fecha = new DateTime(2026, 11, 27),
                Encontrada = false,
                Mensaje = "No hay ninguna factura del proveedor 1252 pendiente de 50.27 €…"
            });

            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([CargoMetaReal()], [], _bancoPaypal));

            Assert.AreEqual("No hay ninguna factura de Meta pendiente de 50,27 € cerca del 27/11/2026. Registre primero la factura (subiendo su PDF) y vuelva a intentarlo.", ex.Message);
        }

        [TestMethod]
        public void ApuntesContabilizar_Dudoso_LanzaElMensajeConLasCandidatas()
        {
            PagoMetaPendienteDTO dudoso = RespuestaEjemplo();
            dudoso.Encontrada = false;
            dudoso.Dudoso = true;
            dudoso.Factura = null!;
            dudoso.Candidatas =
            [
                new FacturaMetaPendienteDTO { NumeroOrden = 1, DocumentoProveedor = "FBADS-1", Fecha = new DateTime(2026, 11, 26), Dias = 1 },
                new FacturaMetaPendienteDTO { NumeroOrden = 2, DocumentoProveedor = "FBADS-2", Fecha = new DateTime(2026, 11, 28), Dias = 1 },
                new FacturaMetaPendienteDTO { NumeroOrden = 3, DocumentoProveedor = "FBADS-3", Fecha = new DateTime(2026, 11, 30), Dias = 3 }
            ];
            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).Returns(dudoso);

            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([CargoMetaReal()], [], _bancoPaypal));

            Assert.AreEqual("Hay varias facturas de Meta pendientes de ese importe (FBADS-1 del 26/11/2026, nº orden 1, FBADS-2 del 28/11/2026, nº orden 2). " +
                "Puntee a mano la que corresponda.", ex.Message);
        }

        [TestMethod]
        public void ApuntesContabilizar_ErrorDeLaApi_LanzaUnMensajeClaro()
        {
            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(A<decimal>._, A<DateTime>._, A<string>._))
                .ThrowsAsync(new HttpRequestException("No se puede conectar con el servidor"));

            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([CargoMetaReal()], [], _bancoPaypal));

            StringAssert.StartsWith(ex.Message, "No se ha podido buscar la factura de Meta pendiente de pago: No se puede conectar con el servidor");
            StringAssert.Contains(ex.Message, "No se ha contabilizado nada.");
        }

        [TestMethod]
        public void ApuntesContabilizar_SinRespuesta_LanzaUnMensajeClaro()
        {
            A.CallTo(() => _bancosService.LeerPagoMetaPendiente(A<decimal>._, A<DateTime>._, A<string>._)).Returns((PagoMetaPendienteDTO)null!);

            Exception ex = Assert.ThrowsException<Exception>(() => _regla.ApuntesContabilizar([CargoMetaReal()], [], _bancoPaypal));

            StringAssert.Contains(ex.Message, "No se ha contabilizado nada.");
        }

        #endregion

        #region Orden de las reglas y las que podrían pisarla

        private static BancosViewModel CrearViewModel(IBancosService bancosService) => new(bancosService, A.Fake<IContabilidadService>(),
            A.Fake<IConfiguracion>(), A.Fake<IServicioDialogos>(), A.Fake<IPedidoCompraService>(), A.Fake<IAbridorPedidos>(), A.Fake<IRecursosHumanosService>(),
            A.Fake<Nesto.Modulos.PedidoCompra.IServicioExtractoProveedor>(), A.Fake<ControlesUsuario.Services.ISelectorProveedorService>());

        [TestMethod]
        public void BancosViewModel_LaReglaDeMetaVaLaPrimera()
        {
            BancosViewModel sut = CrearViewModel(_bancosService);

            Assert.IsInstanceOfType(sut.ReglasContabilizacion[0], typeof(ReglaPagoMeta));
            int meta = sut.ReglasContabilizacion.ToList().FindIndex(r => r is ReglaPagoMeta);
            foreach (Type tipo in new[] { typeof(ReglaPaypal), typeof(ReglaPagoProveedor), typeof(ReglaGastoPeriodico), typeof(ReglaComisionesBanco) })
            {
                Assert.IsTrue(meta < sut.ReglasContabilizacion.ToList().FindIndex(r => r.GetType() == tipo), $"Meta tiene que ir antes que {tipo.Name}");
            }
        }

        [TestMethod]
        public void BancosViewModel_SeleccionarElCargoDeMeta_EnciendeElBotonConLaReglaDeMeta()
        {
            BancosViewModel sut = CrearViewModel(_bancosService);

            sut.ApuntesBancoSeleccionados = [new ApunteBancarioWrapper(CargoMetaReal())];
            Assert.IsTrue(sut.EvaluacionReglasContabilizacion.Wait(10000));

            Assert.IsTrue(sut.CanContabilizarApunte());
            Assert.AreEqual("Pago de publicidad de Meta", sut.TextoBotonContabilizar);
        }

        [TestMethod]
        public void ReglaPaypal_ConElCargoDeMetaComoSiFueraLaComision_NoLoCoge()
        {
            // Una venta de PayPal y el cargo de Meta seleccionados juntos con la venta en contabilidad: antes podía tomar
            // el cargo de Meta por la comisión de la venta.
            var venta = new ApunteBancarioDTO
            {
                ConceptoComun = "02",
                ConceptoPropio = "PPA",
                ClaveDebeOHaberMovimiento = "2",
                ImporteMovimiento = 100m,
                RegistrosConcepto = [new RegistroComplementarioConcepto { Concepto = "Pago con Pago exprés clienta@ejemplo.es" }]
            };
            ApunteBancarioDTO cargoMeta = CargoMetaReal("-3,25");

            Assert.IsFalse(new ReglaPaypal().EsContabilizable([venta, cargoMeta], [new ContabilidadDTO { Debe = 100m }]));
        }

        [TestMethod]
        public void ReglaPaypal_SuComisionDeSiempre_SigueIgual()
        {
            var venta = new ApunteBancarioDTO
            {
                ConceptoComun = "02",
                ConceptoPropio = "PPA",
                ClaveDebeOHaberMovimiento = "2",
                ImporteMovimiento = 100m,
                NumeroDocumento = "5AB12345CD",
                FechaOperacion = new DateTime(2026, 11, 27),
                RegistrosConcepto = [new RegistroComplementarioConcepto { Concepto = "Pago con Pago exprés clienta@ejemplo.es" }]
            };
            var comision = new ApunteBancarioDTO
            {
                ConceptoComun = "17",
                ConceptoPropio = "PPA",
                ClaveDebeOHaberMovimiento = "1",
                ImporteMovimiento = -3.25m,
                NumeroDocumento = "5AB12345CD",
                FechaOperacion = new DateTime(2026, 11, 27),
                RegistrosConcepto = venta.RegistrosConcepto
            };
            var traspaso = new ApunteBancarioDTO
            {
                ConceptoComun = "02",
                ConceptoPropio = "032",
                ClaveDebeOHaberMovimiento = "2",
                ImporteMovimiento = 96.75m,
                RegistrosConcepto = [new RegistroComplementarioConcepto { Concepto = "PAYPAL EUROPE S.A.R.L." }]
            };
            var regla = new ReglaPaypal();
            List<ContabilidadDTO> contabilidad = [new ContabilidadDTO { Debe = 100m }];

            Assert.IsTrue(regla.EsContabilizable([venta, comision], contabilidad), "Venta + comisión");
            Assert.IsTrue(regla.EsContabilizable([traspaso], contabilidad), "Traspaso con la comisión descontada");
            ReglaContabilizacionResponse respuesta = regla.ApuntesContabilizar([venta, comision], contabilidad, _bancoPaypal);
            Assert.AreEqual(1, respuesta.Lineas.Count);
            Assert.AreEqual("62600020", respuesta.Lineas[0].Cuenta);
            Assert.AreEqual(3.25m, respuesta.Lineas[0].Debe);
        }

        [TestMethod]
        public void ReglaPagoProveedor_LineaDelPago_SigueIgualTrasCompartirla()
        {
            var bancos = A.Fake<IBancosService>();
            A.CallTo(() => bancos.LeerProveedorPorNombre(A<string>._)).Returns("999");
            A.CallTo(() => bancos.PagoPendienteUnico("999", -100m)).Returns(new ExtractoProveedorDTO
            {
                Id = 12345,
                Proveedor = "999",
                Contacto = "1",
                Documento = "F-77",
                DocumentoProveedor = "PROV-2026-1",
                Delegacion = "REI",
                FormaVenta = "DIR"
            });
            var pago = new ApunteBancarioDTO
            {
                ConceptoComun = "99",
                ConceptoPropio = "067",
                ImporteMovimiento = -100m,
                FechaOperacion = new DateTime(2026, 12, 3),
                RegistrosConcepto =
                [
                    new RegistroComplementarioConcepto { Concepto = "Referencia" },
                    new RegistroComplementarioConcepto { Concepto = "Ordenante Pago" },
                    new RegistroComplementarioConcepto { Concepto = "Proveedor SL" }
                ]
            };
            var regla = new ReglaPagoProveedor(bancos);

            Assert.IsTrue(regla.EsContabilizable([pago], []));
            PreContabilidadDTO linea = regla.ApuntesContabilizar([pago], [new ContabilidadDTO { Haber = 100m }], new BancoDTO { CuentaContable = "57200013" }).Lineas.Single();

            Assert.AreEqual("_ConcBanco", linea.Diario);
            Assert.AreEqual(Constantes.TiposApunte.PAGO, linea.TipoApunte);
            Assert.AreEqual(Constantes.TiposCuenta.PROVEEDOR, linea.TipoCuenta);
            Assert.AreEqual("999", linea.Cuenta);
            Assert.AreEqual("1", linea.Contacto);
            Assert.AreEqual("N/Pago S/Fra.PROV-2026-1 - F-77", linea.Concepto);
            Assert.AreEqual("F-77", linea.Documento);
            Assert.AreEqual("PROV-2026-1", linea.FacturaProveedor);
            Assert.AreEqual(new DateOnly(2026, 12, 3), linea.Fecha);
            Assert.AreEqual(new DateOnly(2026, 12, 3), linea.FechaVto);
            Assert.AreEqual("REI", linea.Delegacion);
            Assert.AreEqual("DIR", linea.FormaVenta);
            Assert.AreEqual(Constantes.FormasPago.TRANSFERENCIA, linea.FormaPago);
            Assert.AreEqual(100m, linea.Debe);
            Assert.AreEqual(0m, linea.Haber);
            Assert.AreEqual(12345, linea.Liquidado);
            Assert.AreEqual("57200013", linea.Contrapartida);
        }

        [TestMethod]
        public void ReglaPagoProveedor_NoSeLlevaElCargoDeMeta()
        {
            Assert.IsFalse(new ReglaPagoProveedor(_bancosService).EsContabilizable([CargoMetaReal()], []));
        }

        #endregion
    }
}

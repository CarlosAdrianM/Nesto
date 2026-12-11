using ControlesUsuario.Models;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;

namespace CajasTests
{
    /// <summary>
    /// «Pago de un efecto liquidado» (Carlos 11/12/26): un cliente paga por transferencia un recibo ya girado en una remesa (que vendrá
    /// devuelto) u otro efecto que ya figura cobrado. Interruptor solo con Transferencia y para Administración, Dirección e Informática;
    /// encendido, la lista son los efectos liquidados (selección única) y «Contabilizar» va por la API: ensayo → confirmación → real con
    /// la misma clave; los 409 que preguntan se repiten con Confirmar. Apagado, como siempre. Y los cobros reservados con «Liberar».
    /// </summary>
    [TestClass]
    public class CajasEfectoLiquidadoTests
    {
        private const string CAJA = "57000000";
        private const string BANCO = "57200013";
        private IConfiguracion _configuracion = null!;
        private IClientesService _clientes = null!;
        private IContabilidadService _contabilidad = null!;
        private IServicioDialogos _dialogos = null!;
        private List<string> _errores = null!;
        private List<string> _avisos = null!;
        private List<string> _preguntas = null!;
        private List<CobroEfectoLiquidadoPeticion> _enviadas = null!;

        private static EfectoLiquidado Recibo() => new()
        {
            Id = 7001, Empresa = "1", Contacto = "0", Documento = "NV2619417", Efecto = "1", Importe = 121.41M, FormaPago = "RCB",
            Vencimiento = new DateTime(2026, 12, 5), Remesa = "R-2612", FechaGiro = new DateTime(2026, 12, 5),
            Estrategia = EfectoLiquidado.ESTRATEGIA_RECIBO_GIRADO, GastosPrevistos = 3M, FechaLimiteDevolucion = new DateTime(2027, 2, 5)
        };

        private static EfectoLiquidado Otro() => new()
        {
            Id = 7002, Empresa = "1", Contacto = "0", Documento = "NV2619000", Efecto = "2", Importe = 50M, FormaPago = "TRN",
            Estrategia = EfectoLiquidado.ESTRATEGIA_DEFECTO, YaDevuelto = true
        };

        [TestInitialize]
        public void Inicializar()
        {
            _configuracion = A.Fake<IConfiguracion>();
            _clientes = A.Fake<IClientesService>();
            _contabilidad = A.Fake<IContabilidadService>();
            _dialogos = A.Fake<IServicioDialogos>();
            _errores = [];
            _avisos = [];
            _preguntas = [];
            _enviadas = [];
            A.CallTo(() => _dialogos.ShowError(A<string>._)).Invokes((string m) => _errores.Add(m));
            A.CallTo(() => _dialogos.ShowNotification(A<string>._, A<string>._)).Invokes((string t, string m) => _avisos.Add(m));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._))
                .Invokes((string t, string m, bool n) => _preguntas.Add(m)).Returns(true);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(true);
            A.CallTo(() => _configuracion.usuario).Returns("NUEVAVISION\\Alfredo");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.CajaDefecto)).Returns(CAJA);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.CuentaBancoTarjeta)).Returns(BANCO);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.DelegacionDefecto)).Returns("ALG");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.FormaVentaDefecto)).Returns("VAR");
            A.CallTo(() => _contabilidad.LeerCuentas(A<string>._, A<string>._)).Returns(Task.FromResult(new List<CuentaContableDTO>
            {
                new() { Cuenta = CAJA },
                new() { Cuenta = BANCO },
                new() { Cuenta = Constantes.Cuentas.CAJA_PENDIENTE_RECIBIR_TIENDAS }
            }));
            A.CallTo(() => _clientes.LeerDeudas("39346")).Returns(Task.FromResult(new List<ExtractoClienteDTO>
            {
                new() { Id = 1, Empresa = "1", Cliente = "39346", Contacto = "0", Documento = "NV26/000100", Efecto = "1", Tipo = "1",
                    Importe = 30M, ImportePendiente = 30M, Vencimiento = new DateTime(2026, 12, 19) },
                new() { Id = 2, Empresa = "1", Cliente = "39346", Contacto = "0", Documento = "A CUENTA", Tipo = "3",
                    Importe = -124.41M, ImportePendiente = -124.41M, Vencimiento = new DateTime(2026, 12, 10), ReservadoA = "NV2619417/1" }
            }));
            A.CallTo(() => _clientes.LeerReservasEventoSinPagar(A<string>._)).Returns(Task.FromResult(new List<ReservaEventoCaja>()));
            A.CallTo(() => _clientes.LeerEfectosLiquidados("39346", 3)).Returns(Task.FromResult(new List<EfectoLiquidado> { Recibo(), Otro() }));
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ReturnsLazily((CobroEfectoLiquidadoPeticion p) =>
            {
                _enviadas.Add(Copia(p));
                return Task.FromResult(Respuesta(p.Ensayo));
            });
        }

        private static CobroEfectoLiquidadoPeticion Copia(CobroEfectoLiquidadoPeticion p) => new()
        {
            Empresa = p.Empresa, Cliente = p.Cliente, Contacto = p.Contacto, NumOrdenEfecto = p.NumOrdenEfecto, Importe = p.Importe,
            FechaCobro = p.FechaCobro, FormaPago = p.FormaPago, CuentaCobro = p.CuentaCobro, ConceptoAdicional = p.ConceptoAdicional,
            Clave = p.Clave, Confirmar = p.Confirmar, Ensayo = p.Ensayo
        };

        private static CobroEfectoLiquidadoRespuesta Respuesta(bool ensayo) => new()
        {
            Ensayo = ensayo, Estrategia = EfectoLiquidado.ESTRATEGIA_RECIBO_GIRADO, Concepto = "S/Pago recibo girado NV2619417/1",
            Documento = "NV2619417", Efecto = "1", ImporteEfecto = 121.41M, ImporteGastos = 3M,
            Lineas =
            [
                new() { Empresa = "1", Cuenta = "39346", Contacto = "0", Concepto = "S/Pago recibo girado NV2619417/1", Haber = 124.41M },
                new() { Empresa = "1", Cuenta = BANCO, Concepto = "Pago c/39346/0 NV2619417/1", Debe = 124.41M }
            ],
            Asiento = ensayo ? null : 98765, ReservaId = ensayo ? null : 12, FechaLimiteAviso = new DateTime(2027, 2, 5)
        };

        private async Task<CajasViewModel> Caja()
        {
            var caja = new CajasViewModel(_contabilidad, _configuracion, _dialogos, _clientes, A.Fake<IServicioAutenticacion>());
            await caja.PrepararCobroAsync("1", "39346", "0", null);
            return caja;
        }

        private async Task<CajasViewModel> CajaConElRecibo()
        {
            CajasViewModel caja = await Caja();
            caja.PagoEfectoLiquidado = true;
            await caja.CargarEfectosLiquidados();
            caja.EfectoLiquidadoSeleccionado = caja.ListaEfectosLiquidados[0];
            return caja;
        }

        // ---------- El interruptor ----------

        [TestMethod]
        public async Task Interruptor_SoloConTransferenciaYParaQuienPuede()
        {
            CajasViewModel caja = await Caja();
            Assert.IsTrue(caja.FormaPagoTransferenciaSeleccionada, "Administración empieza en transferencia");
            Assert.IsTrue(caja.MostrarInterruptorEfectoLiquidado);

            caja.FormaPagoEfectivoSeleccionada = true;
            Assert.IsFalse(caja.MostrarInterruptorEfectoLiquidado);
            caja.PagoEfectoLiquidado = true;
            Assert.IsFalse(caja.PagoEfectoLiquidado, "Sin transferencia no se enciende");
        }

        [TestMethod]
        public async Task Interruptor_DireccionEInformaticaTambien_LaTiendaNo()
        {
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            var caja = new CajasViewModel(_contabilidad, _configuracion, _dialogos, _clientes, A.Fake<IServicioAutenticacion>());
            Assert.IsTrue(caja.PuedePagarEfectoLiquidado);

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA)).Returns(true);
            Assert.IsTrue(caja.PuedePagarEfectoLiquidado);

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)).Returns(true);
            Assert.IsFalse(caja.PuedePagarEfectoLiquidado);
            Assert.IsFalse(caja.MostrarCobrosReservados);
        }

        [TestMethod]
        public async Task Encendido_LaListaSonLosEfectosLiquidados_YAlPasarAEfectivoSeApaga()
        {
            CajasViewModel caja = await Caja();

            caja.PagoEfectoLiquidado = true;
            await caja.CargarEfectosLiquidados();

            Assert.IsFalse(caja.MostrarListaDeudas);
            Assert.AreEqual(2, caja.ListaEfectosLiquidados.Count);
            Assert.AreEqual("Recibo girado", caja.ListaEfectosLiquidados[0].TextoEstrategia);
            Assert.AreEqual("Otro efecto ya liquidado", caja.ListaEfectosLiquidados[1].TextoEstrategia);
            Assert.AreEqual("Ya ha venido devuelto", caja.ListaEfectosLiquidados[1].TextoSituacion);

            caja.FormaPagoEfectivoSeleccionada = true;
            Assert.IsFalse(caja.PagoEfectoLiquidado);
            Assert.IsTrue(caja.MostrarListaDeudas);
            Assert.AreEqual(0, caja.ListaEfectosLiquidados.Count);
        }

        [TestMethod]
        public async Task ElegirUno_ProponeElImporteMasLosGastos_YSePuedeCambiar()
        {
            CajasViewModel caja = await CajaConElRecibo();

            Assert.AreEqual(124.41M, caja.TotalCobrado);
            StringAssert.Contains(caja.TextoEfectoLiquidado, "05/02/2027");
            Assert.IsFalse(caja.EstaVisibleImporteACuenta, "Con un efecto liquidado no hay «a cuenta»");
            Assert.IsTrue(caja.ContabilizarCobroCommand.CanExecute(null));

            caja.TotalCobrado = 121.41M;
            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(121.41M, _enviadas[0].Importe);
        }

        [TestMethod]
        public async Task SinElegir_NoSePuedeContabilizar()
        {
            CajasViewModel caja = await Caja();
            caja.PagoEfectoLiquidado = true;
            await caja.CargarEfectosLiquidados();

            Assert.IsFalse(caja.ContabilizarCobroCommand.CanExecute(null));
        }

        // ---------- Contabilizar ----------

        [TestMethod]
        public async Task Contabilizar_EnsayoConfirmacionYReal_ConLaMismaClave_YSinApuntesAMano()
        {
            CajasViewModel caja = await CajaConElRecibo();
            caja.ConceptoAdicionalCobros = "transferencia 10/12";
            bool cerrado = false;
            caja.CobroContabilizado += (s, e) => cerrado = true;

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(2, _enviadas.Count);
            Assert.IsTrue(_enviadas[0].Ensayo);
            Assert.IsFalse(_enviadas[1].Ensayo);
            Assert.AreNotEqual(Guid.Empty, _enviadas[0].Clave);
            Assert.AreEqual(_enviadas[0].Clave, _enviadas[1].Clave, "La misma clave en el ensayo y en el real");
            Assert.AreEqual(7001, _enviadas[0].NumOrdenEfecto);
            Assert.AreEqual("39346", _enviadas[0].Cliente);
            Assert.AreEqual("1", _enviadas[0].Empresa);
            Assert.AreEqual(124.41M, _enviadas[0].Importe);
            Assert.AreEqual(BANCO, _enviadas[0].CuentaCobro);
            Assert.AreEqual(Constantes.FormasPago.TRANSFERENCIA, _enviadas[0].FormaPago);
            Assert.AreEqual("transferencia 10/12", _enviadas[0].ConceptoAdicional);
            Assert.IsFalse(_enviadas[0].Confirmar);

            StringAssert.Contains(_preguntas.Single(), "S/Pago recibo girado NV2619417/1");
            StringAssert.Contains(_preguntas.Single(), "Recibo girado");
            StringAssert.Contains(_preguntas.Single(), "Debe 124,41");
            StringAssert.Contains(_avisos.Single(), "98765");
            StringAssert.Contains(_avisos.Single(), "05/02/2027");
            A.CallTo(() => _contabilidad.Contabilizar(A<List<PreContabilidadDTO>>._)).MustNotHaveHappened();
            Assert.IsTrue(cerrado);
            Assert.AreEqual(0M, caja.TotalCobrado);
            Assert.IsNull(caja.EfectoLiquidadoSeleccionado);
            A.CallTo(() => _clientes.LeerEfectosLiquidados("39346", 3)).MustHaveHappenedTwiceOrMore();
            Assert.AreEqual(0, _errores.Count);
            Assert.IsFalse(caja.EstaOcupado);
        }

        [TestMethod]
        public async Task Contabilizar_NoConfirmaElEnsayo_NoSeHaceElReal()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(1, _enviadas.Count);
            Assert.IsTrue(_enviadas[0].Ensayo);
            Assert.AreEqual(0, _avisos.Count);
        }

        [TestMethod]
        public async Task Contabilizar_409QuePregunta_SeEnsenaYSeRepiteConConfirmar()
        {
            CajasViewModel caja = await CajaConElRecibo();
            const string PREGUNTA = "El recibo NV2619417/1 ya tiene un cobro reservado de 124,41 €. ¿Quiere apuntar otro?";
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ReturnsLazily((CobroEfectoLiquidadoPeticion p) =>
            {
                _enviadas.Add(Copia(p));
                if (!p.Confirmar)
                {
                    throw new CobrosApiException(409, CobrosApiException.COBRO_YA_RESERVADO, PREGUNTA);
                }
                return Task.FromResult(Respuesta(p.Ensayo));
            });

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(PREGUNTA, _preguntas[0]);
            CollectionAssert.AreEqual(new[] { false, true, true }, _enviadas.Select(e => e.Confirmar).ToArray());
            CollectionAssert.AreEqual(new[] { true, true, false }, _enviadas.Select(e => e.Ensayo).ToArray());
            Assert.AreEqual(1, _enviadas.Select(e => e.Clave).Distinct().Count());
            StringAssert.Contains(_avisos.Single(), "98765");
        }

        [TestMethod]
        public async Task Contabilizar_409QuePregunta_DiceQueNo_NoSeSigue()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._))
                .ThrowsAsync(new CobrosApiException(409, CobrosApiException.COBRO_IMPORTE_NO_CUADRA, "No cuadra. ¿Seguir?"));

            caja.ContabilizarCobroCommand.Execute(null);

            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(0, _errores.Count);
            Assert.AreEqual(0, _avisos.Count);
        }

        [TestMethod]
        public async Task Contabilizar_YaDevuelto_SoloElMensaje()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._))
                .ThrowsAsync(new CobrosApiException(409, CobrosApiException.EFECTO_YA_DEVUELTO, "El recibo NV2619417/1 ya ha venido devuelto: cóbrelo como un impagado."));

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual("El recibo NV2619417/1 ya ha venido devuelto: cóbrelo como un impagado.", _errores.Single());
            Assert.AreEqual(0, _preguntas.Count);
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).MustHaveHappenedOnceExactly();
            Assert.IsTrue(caja.PagoEfectoLiquidado, "Sigue encendido para elegir otro");
        }

        [TestMethod]
        public async Task SinPublicar_503AlLeer_MensajeClaroYSeApaga()
        {
            A.CallTo(() => _clientes.LeerEfectosLiquidados(A<string>._, A<int>._))
                .ThrowsAsync(CobrosApiException.DesdeRespuesta(503, "{\"error\":{\"code\":\"SIN_TABLA\",\"message\":\"Falta la tabla de cobros reservados.\"}}", "x"));
            CajasViewModel caja = await Caja();

            caja.PagoEfectoLiquidado = true;
            await Task.Yield();

            Assert.IsFalse(caja.PagoEfectoLiquidado);
            Assert.IsTrue(caja.MostrarListaDeudas);
            StringAssert.Contains(_errores.Last(), "todavía no está disponible");
            StringAssert.Contains(_errores.Last(), "Falta la tabla");
        }

        [TestMethod]
        public async Task SinPublicar_404AlContabilizar_SeApaga()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._))
                .ThrowsAsync(CobrosApiException.DesdeRespuesta(404, "", "No se ha contabilizado el pago del efecto"));

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.IsFalse(caja.PagoEfectoLiquidado);
            StringAssert.Contains(_errores.Single(), "todavía no está disponible");
        }

        // ---------- Apagado, todo como siempre ----------

        [TestMethod]
        public async Task Apagado_ElCobroDeSiempre_SinLlamarALosEfectosLiquidados()
        {
            CajasViewModel caja = await Caja();
            A.CallTo(() => _contabilidad.Contabilizar(A<List<PreContabilidadDTO>>._)).Returns(Task.FromResult(4712));

            caja.SeleccionarDeudasCommand.Execute(new System.Collections.ArrayList { caja.ListaDeudas[0] });
            caja.ContabilizarCobroCommand.Execute(null);

            A.CallTo(() => _contabilidad.Contabilizar(A<List<PreContabilidadDTO>>._)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _clientes.LeerEfectosLiquidados(A<string>._, A<int>._)).MustNotHaveHappened();
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).MustNotHaveHappened();
        }

        // ---------- N2: el apunte reservado en la lista de deudas ----------

        [TestMethod]
        public async Task ApunteReservado_SeVeMarcado_YNoSeLiquida()
        {
            CajasViewModel caja = await Caja();
            ExtractoClienteDTO reservado = caja.ListaDeudas.Single(d => d.Id == 2);
            Assert.IsTrue(reservado.EstaReservado);
            Assert.AreEqual("Reservado al recibo NV2619417/1", reservado.TextoReservado);
            Assert.IsFalse(caja.ListaDeudas.Single(d => d.Id == 1).EstaReservado);

            caja.SeleccionarDeudasCommand.Execute(new System.Collections.ArrayList { caja.ListaDeudas[0], reservado });

            Assert.AreEqual(1, caja.DeudasSeleccionadas.Count());
            Assert.AreEqual(30M, caja.ImporteDeudasSeleccionadas);
        }

        [TestMethod]
        public void ReservadoA_LlegaDelJson()
        {
            var deudas = Newtonsoft.Json.JsonConvert.DeserializeObject<List<ExtractoClienteDTO>>("[{\"Id\":5,\"reservadoA\":\"NV2619417/1\"},{\"Id\":6}]")!;
            Assert.IsTrue(deudas[0].EstaReservado);
            Assert.IsFalse(deudas[1].EstaReservado);
        }

        // ---------- Cobros reservados ----------

        [TestMethod]
        public async Task CobrosReservados_SeLeenAlAbrirLaPestana_YLiberarEsEnsayoConfirmacionYReal()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado>
            {
                new() { Id = 12, Cliente = "39346", Documento = "NV2619417", Efecto = "1", ImporteCobro = 124.41M, Estado = "Reservado" }
            }));
            A.CallTo(() => _clientes.LiberarCobroReservado(12, true)).Returns(Task.FromResult(new ResultadoLiberarCobroReservado
            {
                Ensayo = true, Mensaje = "Se pasará a «A CUENTA» del cliente.",
                Lineas = [new() { Cuenta = "39346", Concepto = "Liberado", Debe = 124.41M }]
            }));
            A.CallTo(() => _clientes.LiberarCobroReservado(12, false)).Returns(Task.FromResult(new ResultadoLiberarCobroReservado { Asiento = 98800 }));
            CajasViewModel caja = await Caja();

            caja.MostrandoCobrosReservados = true;
            await Task.Yield();
            Assert.AreEqual(1, caja.ListaCobrosReservados.Count);

            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];
            await caja.LiberarCobroReservado();

            StringAssert.Contains(_preguntas.Single(), "A CUENTA");
            StringAssert.Contains(_preguntas.Single(), "NV2619417/1");
            A.CallTo(() => _clientes.LiberarCobroReservado(12, false)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(_avisos.Single(), "98800");
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task CobrosReservados_NoConfirma_NoSeLibera()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { new() { Id = 12 } }));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];

            await caja.LiberarCobroReservado();

            A.CallTo(() => _clientes.LiberarCobroReservado(12, false)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CobrosReservados_SinPublicar_TextoClaro()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).ThrowsAsync(new CobrosApiException(503, null, "x"));
            CajasViewModel caja = await Caja();

            await caja.CargarCobrosReservados();

            StringAssert.Contains(caja.TextoCobrosReservados, "todavía no están disponibles");
            Assert.AreEqual(0, _errores.Count);
        }

        // ---------- Servicio y errores ----------

        [TestMethod]
        public void Urls()
        {
            Assert.AreEqual("Cobros/EfectosLiquidados?cliente=39346&meses=3", ClientesService.UrlEfectosLiquidados(" 39346 ", 3));
            Assert.AreEqual("Cobros/Reservados", ClientesService.UrlCobrosReservados(""));
            Assert.AreEqual("Cobros/Reservados?estado=Reservado", ClientesService.UrlCobrosReservados("Reservado"));
            Assert.AreEqual("Cobros/Reservados/12/Liberar?ensayo=true", ClientesService.UrlLiberarCobroReservado(12, true));
            Assert.AreEqual("Cobros/Reservados/12/Liberar?ensayo=false", ClientesService.UrlLiberarCobroReservado(12, false));
        }

        [TestMethod]
        public void Errores_CodigoMensajeYPreguntas()
        {
            CobrosApiException repetido = CobrosApiException.DesdeRespuesta(409, "{\"error\":{\"code\":\"COBRO_REPETIDO\",\"message\":\"Ya hay un cobro igual hoy. ¿Seguir?\"}}", "x");
            Assert.AreEqual("COBRO_REPETIDO", repetido.Codigo);
            Assert.AreEqual("Ya hay un cobro igual hoy. ¿Seguir?", repetido.Message);
            Assert.IsTrue(repetido.EsPregunta);

            Assert.IsFalse(CobrosApiException.DesdeRespuesta(409, "{\"error\":{\"code\":\"EFECTO_NO_LIQUIDADO\",\"message\":\"m\"}}", "x").EsPregunta);
            CobrosApiException prohibido = CobrosApiException.DesdeRespuesta(403, "{\"Message\":\"Solo Administración, Dirección e Informática.\"}", "x");
            StringAssert.Contains(prohibido.Message, "Solo Administración");
            Assert.IsFalse(prohibido.NoDisponible);
            Assert.IsTrue(CobrosApiException.DesdeRespuesta(503, "<html>", "Contexto").NoDisponible);
            Assert.AreEqual("Contexto (error 503).", CobrosApiException.DesdeRespuesta(503, "<html>", "Contexto").Message);
        }
    }
}

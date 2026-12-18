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
    /// «Pago de un efecto liquidado» (Carlos 11/12/26): un cliente paga (en efectivo, con tarjeta o por transferencia, también en una
    /// tienda) un recibo ya girado en una remesa (que vendrá devuelto) u otro efecto que ya figura cobrado. Interruptor para cualquiera
    /// que cobre en Cajas y con cualquier forma de cobro; encendido, la lista son los efectos liquidados (selección única) y
    /// «Contabilizar» va por la API con la forma de cobro del botón: ensayo → confirmación → real con la misma clave; solo los 409 con
    /// puedeConfirmar se repiten con Confirmar. Apagado, como siempre. Y los cobros reservados (Administración, Dirección e
    /// Informática) con «Liberar».
    /// </summary>
    [TestClass]
    public class CajasEfectoLiquidadoTests
    {
        private const string CAJA = "57000000";
        private const string BANCO = "57200013";
        private const string MOTIVO = "Lo pagó dos veces: se le devuelve";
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
            Vencimiento = new DateTime(2026, 12, 5), Remesa = 2612, FechaGiro = new DateTime(2026, 12, 5),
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
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns(MOTIVO);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(true);
            A.CallTo(() => _configuracion.usuario).Returns("NUEVAVISION\\Alfredo");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.CajaDefecto)).Returns(CAJA);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.CuentaBancoTarjeta)).Returns(BANCO);
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.DelegacionDefecto)).Returns("ALG");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.FormaVentaDefecto)).Returns("VAR");
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.DiarioCaja)).Returns("_CajaReina");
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
            FechaCobro = p.FechaCobro, FormaPago = p.FormaPago, CuentaCobro = p.CuentaCobro, Diario = p.Diario, Delegacion = p.Delegacion,
            FormaVenta = p.FormaVenta, ConceptoAdicional = p.ConceptoAdicional,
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

        private void ComoTienda()
        {
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS)).Returns(true);
        }

        [TestMethod]
        public async Task Interruptor_ConCualquierFormaDeCobro()
        {
            CajasViewModel caja = await Caja();
            Assert.IsTrue(caja.FormaPagoTransferenciaSeleccionada, "Administración empieza en transferencia");
            Assert.IsTrue(caja.MostrarInterruptorEfectoLiquidado);

            caja.FormaPagoEfectivoSeleccionada = true;
            Assert.IsTrue(caja.MostrarInterruptorEfectoLiquidado);
            caja.PagoEfectoLiquidado = true;
            Assert.IsTrue(caja.PagoEfectoLiquidado, "También en efectivo");

            caja.FormaPagoTarjetaSeleccionada = true;
            Assert.IsTrue(caja.PagoEfectoLiquidado, "Cambiar de forma de cobro ya no lo apaga");
            caja.FormaPagoTransferenciaSeleccionada = true;
            Assert.IsTrue(caja.PagoEfectoLiquidado);
        }

        [TestMethod]
        public async Task Interruptor_LaTiendaTambien_PeroLosCobrosReservadosSoloAdministracionDireccionEInformatica()
        {
            ComoTienda();
            CajasViewModel caja = await Caja();
            Assert.IsTrue(caja.MostrarInterruptorEfectoLiquidado);
            caja.PagoEfectoLiquidado = true;
            Assert.IsTrue(caja.PagoEfectoLiquidado);
            Assert.IsFalse(caja.PuedeGestionarCobrosReservados);
            Assert.IsFalse(caja.MostrarCobrosReservados);

            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            Assert.IsTrue(caja.MostrarCobrosReservados);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA)).Returns(true);
            Assert.IsTrue(caja.MostrarCobrosReservados);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA)).Returns(false);
            A.CallTo(() => _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION)).Returns(true);
            Assert.IsTrue(caja.MostrarCobrosReservados);
        }

        [TestMethod]
        public async Task Encendido_LaListaSonLosEfectosLiquidados_YAlPasarAEfectivoSigue()
        {
            CajasViewModel caja = await Caja();

            caja.PagoEfectoLiquidado = true;
            await caja.CargarEfectosLiquidados();

            Assert.IsFalse(caja.MostrarListaDeudas);
            Assert.AreEqual(2, caja.ListaEfectosLiquidados.Count);
            Assert.AreEqual("Recibo girado", caja.ListaEfectosLiquidados[0].TextoEstrategia);
            Assert.AreEqual("Otro efecto ya liquidado", caja.ListaEfectosLiquidados[1].TextoEstrategia);
            Assert.AreEqual("Ya ha venido devuelto", caja.ListaEfectosLiquidados[1].TextoSituacion);

            caja.EfectoLiquidadoSeleccionado = caja.ListaEfectosLiquidados[0];
            caja.FormaPagoEfectivoSeleccionada = true;
            Assert.IsTrue(caja.PagoEfectoLiquidado);
            Assert.IsFalse(caja.MostrarListaDeudas);
            Assert.AreEqual(2, caja.ListaEfectosLiquidados.Count);
            Assert.AreEqual(7001, caja.EfectoLiquidadoSeleccionado?.Id, "La selección no se pierde");
        }

        [TestMethod]
        public async Task Efectivo_MandaEFC_ConLaCuentaDeCajaYElDiarioDeAdministracion()
        {
            CajasViewModel caja = await CajaConElRecibo();
            caja.FormaPagoEfectivoSeleccionada = true;

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(Constantes.FormasPago.EFECTIVO, _enviadas[0].FormaPago);
            Assert.AreEqual(CAJA, _enviadas[0].CuentaCobro);
            Assert.AreEqual(Constantes.DiariosContables.DIARIO_CAJA, _enviadas[0].Diario);
            Assert.AreEqual("ALG", _enviadas[0].Delegacion);
            Assert.AreEqual("VAR", _enviadas[0].FormaVenta);
        }

        [TestMethod]
        public async Task Tarjeta_MandaTAR_ConLaCuentaDelBanco()
        {
            CajasViewModel caja = await CajaConElRecibo();
            caja.FormaPagoTarjetaSeleccionada = true;

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(Constantes.FormasPago.TARJETA, _enviadas[0].FormaPago);
            Assert.AreEqual(BANCO, _enviadas[0].CuentaCobro);
        }

        [TestMethod]
        public async Task Tienda_EnEfectivo_ConSuDiarioDeCaja()
        {
            ComoTienda();
            CajasViewModel caja = await CajaConElRecibo();
            Assert.IsTrue(caja.FormaPagoEfectivoSeleccionada, "La tienda empieza en efectivo");

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(2, _enviadas.Count);
            Assert.AreEqual(Constantes.FormasPago.EFECTIVO, _enviadas[0].FormaPago);
            Assert.AreEqual(CAJA, _enviadas[0].CuentaCobro);
            Assert.AreEqual("_CajaReina", _enviadas[0].Diario);
        }

        [TestMethod]
        public async Task Tienda_SinDelegacionConfigurada_VaVacia_YEl400DeLaApiSeEnsena()
        {
            // Sin diario de caja Cajas ni arranca («No se ha podido determinar el diario de caja a usar»); lo que Nesto no conoce va vacío
            ComoTienda();
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.DelegacionDefecto)).Returns((string)null!);
            const string MENSAJE = "La cuenta 57000000 no es de tesorería.";
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._))
                .Invokes((CobroEfectoLiquidadoPeticion p) => _enviadas.Add(Copia(p)))
                .ThrowsAsync(CobrosApiException.DesdeRespuesta(400, "{\"Message\":\"" + MENSAJE + "\"}", "x"));
            CajasViewModel caja = await CajaConElRecibo();

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.IsNull(_enviadas[0].Delegacion, "La resuelve la API con los parámetros del usuario o la del efecto");
            Assert.AreEqual("_CajaReina", _enviadas[0].Diario);
            Assert.AreEqual(MENSAJE, _errores.Single());
            Assert.IsTrue(caja.PagoEfectoLiquidado, "Un 400 no apaga el interruptor");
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
            const string PREGUNTA = "Ya se han cobrado 124,41 € a este cliente a las 10:15 (NV2619417/1). Si es otro cobro distinto, confírmelo.";
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ReturnsLazily((CobroEfectoLiquidadoPeticion p) =>
            {
                _enviadas.Add(Copia(p));
                if (!p.Confirmar)
                {
                    throw new CobrosApiException(409, CobrosApiException.COBRO_REPETIDO, PREGUNTA, puedeConfirmar: true);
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
                .ThrowsAsync(new CobrosApiException(409, CobrosApiException.COBRO_IMPORTE_NO_CUADRA, "No cuadra. ¿Seguir?", puedeConfirmar: true));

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
        public async Task Contabilizar_YaReservado_NoSePregunta_SoloElMensaje()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ThrowsAsync(CobrosApiException.DesdeRespuesta(409,
                "{\"error\":{\"code\":\"COBRO_YA_RESERVADO\",\"message\":\"El NV2619417/1 ya tiene un cobro reservado.\",\"details\":{\"puedeConfirmar\":false}}}", "x"));

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual("El NV2619417/1 ya tiene un cobro reservado.", _errores.Single());
            Assert.AreEqual(0, _preguntas.Count);
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Contabilizar_ImportePorDebajoDelEfecto_SinPuedeConfirmar_NoSePregunta()
        {
            CajasViewModel caja = await CajaConElRecibo();
            caja.TotalCobrado = 100M;
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ThrowsAsync(CobrosApiException.DesdeRespuesta(409,
                "{\"error\":{\"code\":\"COBRO_IMPORTE_NO_CUADRA\",\"message\":\"Un cobro tiene que pagar el efecto entero.\",\"details\":{\"puedeConfirmar\":false}}}", "x"));

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual("Un cobro tiene que pagar el efecto entero.", _errores.Single());
            Assert.AreEqual(0, _preguntas.Count);
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Contabilizar_LaClaveYaEstaba_SeEnsenaElMensajeDeLaApi()
        {
            CajasViewModel caja = await CajaConElRecibo();
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ReturnsLazily((CobroEfectoLiquidadoPeticion p) =>
            {
                CobroEfectoLiquidadoRespuesta r = Respuesta(p.Ensayo);
                if (!p.Ensayo)
                {
                    r.YaEstaba = true;
                    r.Mensaje = "Este cobro ya estaba hecho (asiento 98765): no se ha vuelto a contabilizar.";
                }
                return Task.FromResult(r);
            });

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual("Este cobro ya estaba hecho (asiento 98765): no se ha vuelto a contabilizar.", _avisos.Single());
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
            CobroReservado Reserva(string estado) => new()
            {
                Id = 12, Cliente = "39346", Documento = "NV2619417", Efecto = "1", ImporteCobro = 124.41M, Asiento = 98765, Estado = estado
            };
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { Reserva("Reservado") }));
            A.CallTo(() => _clientes.LiberarCobroReservado(12, true, A<string>._)).Returns(Task.FromResult(Reserva("Reservado")));
            A.CallTo(() => _clientes.LiberarCobroReservado(12, false, A<string>._)).Returns(Task.FromResult(Reserva("Liberado")));
            CajasViewModel caja = await Caja();

            caja.MostrandoCobrosReservados = true;
            await Task.Yield();
            Assert.AreEqual(1, caja.ListaCobrosReservados.Count);

            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];
            await caja.LiberarCobroReservado();

            StringAssert.Contains(_preguntas.Single(), "saldo libre");
            StringAssert.Contains(_preguntas.Single(), "NV2619417/1");
            StringAssert.Contains(_preguntas.Single(), "asiento 98765");
            StringAssert.Contains(_preguntas.Single(), "pasa a ser saldo libre del cliente");
            StringAssert.Contains(_preguntas.Single(), "Motivo: " + MOTIVO);
            A.CallTo(() => _clientes.LiberarCobroReservado(12, true, MOTIVO)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _clientes.LiberarCobroReservado(12, false, MOTIVO)).MustHaveHappenedOnceExactly();
            StringAssert.Contains(_avisos.Single(), "Liberado");
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task CobrosReservados_NoConfirma_NoSeLibera()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { new() { Id = 12, Estado = "Avisado" } }));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(false);
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];

            await caja.LiberarCobroReservado();

            A.CallTo(() => _clientes.LiberarCobroReservado(12, false, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CobrosReservados_CancelaElMotivo_NoLlamaALaApi()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { new() { Id = 12, Estado = "Reservado" } }));
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns((string)null);
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];

            await caja.LiberarCobroReservado();

            A.CallTo(() => _clientes.LiberarCobroReservado(A<int>._, A<bool>._, A<string>._)).MustNotHaveHappened();
            Assert.AreEqual(0, _errores.Count);
            Assert.AreEqual(0, _preguntas.Count);
        }

        [DataTestMethod]
        [DataRow("")]
        [DataRow("   ")]
        public async Task CobrosReservados_MotivoVacio_NoLlamaALaApi(string motivo)
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { new() { Id = 12, Estado = "Reservado" } }));
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns(motivo);
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];

            await caja.LiberarCobroReservado();

            A.CallTo(() => _clientes.LiberarCobroReservado(A<int>._, A<bool>._, A<string>._)).MustNotHaveHappened();
            StringAssert.Contains(_errores.Single(), "motivo");
            Assert.AreEqual(0, _preguntas.Count);
        }

        [TestMethod]
        public async Task CobrosReservados_ElMotivoSeMandaSinBlancosEnElEnsayoYEnElReal()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado> { new() { Id = 12, Estado = "Avisado" } }));
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns("  " + MOTIVO + "  ");
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];

            await caja.LiberarCobroReservado();

            A.CallTo(() => _clientes.LiberarCobroReservado(12, true, MOTIVO)).MustHaveHappenedOnceExactly()
                .Then(A.CallTo(() => _clientes.LiberarCobroReservado(12, false, MOTIVO)).MustHaveHappenedOnceExactly());
        }

        [TestMethod]
        public async Task CobrosReservados_SoloSeLiberanLasVivas()
        {
            A.CallTo(() => _clientes.LeerCobrosReservados(A<string>._)).Returns(Task.FromResult(new List<CobroReservado>
            {
                new() { Id = 12, Estado = "Liquidado" }, new() { Id = 13, Estado = "Avisado" }
            }));
            CajasViewModel caja = await Caja();
            await caja.CargarCobrosReservados();

            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[0];
            Assert.IsFalse(caja.LiberarCobroReservadoCommand.CanExecute(null));
            caja.CobroReservadoSeleccionado = caja.ListaCobrosReservados[1];
            Assert.IsTrue(caja.LiberarCobroReservadoCommand.CanExecute(null));
            CollectionAssert.AreEqual(new[] { "", "Reservado", "Avisado", "Liquidado", "LiquidadoEnParte", "Liberado" }, caja.EstadosCobrosReservados.ToArray());
        }

        // ---------- NestoAPI#937 (18/12/26): reservado o saldo libre, lo dice la API ----------

        private const string TEXTO_LIBRE = "El NV2619000/2 no es un recibo domiciliado que pueda venir devuelto: el cobro queda como saldo a favor del cliente, " +
            "libre para descontar de otros efectos o pedidos.";

        /// <summary>El caso del 18/12/26: una factura ya pagada en efectivo que se cobra otra vez con tarjeta: quien cobra ve que queda libre, no reservado.</summary>
        [TestMethod]
        public async Task Contabilizar_EfectoQueNoSeReserva_LaPreguntaYElAvisoDicenSaldoLibre()
        {
            A.CallTo(() => _clientes.CobrarEfectoLiquidado(A<CobroEfectoLiquidadoPeticion>._)).ReturnsLazily((CobroEfectoLiquidadoPeticion p) =>
            {
                _enviadas.Add(Copia(p));
                CobroEfectoLiquidadoRespuesta r = Respuesta(p.Ensayo);
                r.Estrategia = EfectoLiquidado.ESTRATEGIA_DEFECTO;
                r.Concepto = "Pago NV2619000/2 ya liquidado";
                r.ImporteGastos = 0;
                r.Reservado = false;
                r.TextoReserva = TEXTO_LIBRE;
                return Task.FromResult(r);
            });
            CajasViewModel caja = await Caja();
            caja.PagoEfectoLiquidado = true;
            await caja.CargarEfectosLiquidados();
            caja.EfectoLiquidadoSeleccionado = caja.ListaEfectosLiquidados[1];

            caja.ContabilizarCobroCommand.Execute(null);

            Assert.AreEqual(2, _enviadas.Count);
            StringAssert.StartsWith(_preguntas.Single(), TEXTO_LIBRE);
            Assert.IsFalse(_preguntas.Single().Contains("se reserva"), _preguntas.Single());
            Assert.AreEqual("Creado el asiento 98765. " + TEXTO_LIBRE, _avisos.Single());
            Assert.AreEqual(0, _errores.Count);
        }

        [TestMethod]
        public void TextoDelCobro_ConLaApiNueva_ElSuyo_ReservadoOLibre()
        {
            CobroEfectoLiquidadoRespuesta girado = Respuesta(true);
            girado.Reservado = true;
            girado.TextoReserva = "El NV2619417/1 es un recibo domiciliado ya girado al banco que puede venir devuelto: el cobro queda reservado a ese recibo hasta que llegue su devolución, y entonces se liquidan uno con otro.";
            Assert.AreEqual(girado.TextoReserva, TextosEfectoLiquidado.QueQuedaDelCobro(girado));
            StringAssert.StartsWith(TextosEfectoLiquidado.ConfirmacionEnsayo(girado), girado.TextoReserva);

            CobroEfectoLiquidadoRespuesta libre = Respuesta(false);
            libre.Estrategia = EfectoLiquidado.ESTRATEGIA_DEFECTO;
            libre.Reservado = false;
            Assert.AreEqual("El cobro queda como saldo a favor del cliente, libre para descontar de otros efectos o pedidos.",
                TextosEfectoLiquidado.QueQuedaDelCobro(libre), "sin texto de la API, el de Nesto");
            Assert.IsFalse(TextosEfectoLiquidado.Hecho(libre).Contains("devolución"));
        }

        [TestMethod]
        public void TextoDelCobro_ConUnaApiAnterior_ComoAntes()
        {
            CobroEfectoLiquidadoRespuesta girado = Respuesta(false);
            Assert.IsNull(girado.Reservado);
            Assert.IsTrue(girado.QuedaReservado);
            Assert.AreEqual("Recibo girado: el cobro se reserva hasta que llegue la devolución del banco.", TextosEfectoLiquidado.QueQuedaDelCobro(girado));
            Assert.AreEqual("Creado el asiento 98765. Se espera la devolución del recibo hasta el 05/02/2027; si no llega, se avisará.", TextosEfectoLiquidado.Hecho(girado));

            CobroEfectoLiquidadoRespuesta otro = Respuesta(true);
            otro.Estrategia = EfectoLiquidado.ESTRATEGIA_DEFECTO;
            Assert.AreEqual("Otro efecto ya liquidado: el cobro se apunta contra él.", TextosEfectoLiquidado.QueQuedaDelCobro(otro));
        }

        [TestMethod]
        public void ContratoReal_ReservadoYTextoReservaLleganDelJson()
        {
            var respuesta = Newtonsoft.Json.JsonConvert.DeserializeObject<CobroEfectoLiquidadoRespuesta>(
                "{\"Ensayo\":false,\"Estrategia\":\"Defecto\",\"Reservado\":false,\"TextoReserva\":\"libre\",\"Asiento\":5}")!;
            Assert.AreEqual(false, respuesta.Reservado);
            Assert.IsFalse(respuesta.QuedaReservado);
            Assert.AreEqual("libre", respuesta.TextoReserva);
        }

        [TestMethod]
        public void ContratoReal_LaListaYLaReservaSeLeenDelJsonDeLaApi()
        {
            var efectos = Newtonsoft.Json.JsonConvert.DeserializeObject<List<EfectoLiquidado>>(
                "[{\"Id\":7001,\"Empresa\":\"1\",\"Contacto\":\"0\",\"Documento\":\"NV2619417\",\"Efecto\":\"1\",\"Importe\":121.41," +
                "\"Fecha\":\"2026-11-05T00:00:00\",\"Vencimiento\":\"2026-12-05T00:00:00\",\"FormaPago\":\"RCB\",\"Remesa\":2612," +
                "\"FechaGiro\":\"2026-12-05T00:00:00\",\"Estrategia\":\"ReciboGirado\",\"YaDevuelto\":false,\"ReservaViva\":false," +
                "\"GastosPrevistos\":3.00,\"FechaLimiteDevolucion\":\"2026-12-19T00:00:00\"}]")!;
            Assert.AreEqual(2612, efectos[0].Remesa);
            Assert.AreEqual(124.41M, efectos[0].ImportePropuesto);
            Assert.IsTrue(efectos[0].EsReciboGirado);

            var reserva = Newtonsoft.Json.JsonConvert.DeserializeObject<CobroReservado>(
                "{\"Id\":12,\"Empresa\":\"1\",\"Cliente\":\"39346\",\"Contacto\":\"0\",\"NumOrdenCobro\":555,\"Asiento\":98765," +
                "\"NumOrdenEfecto\":7001,\"Documento\":\"NV2619417\",\"Efecto\":\"1\",\"Remesa\":2612,\"Estrategia\":\"ReciboGirado\"," +
                "\"ImporteCobro\":124.41,\"ImporteEfecto\":121.41,\"ImporteGastos\":3.00,\"FechaCobro\":\"2026-12-11T00:00:00\"," +
                "\"Estado\":\"Liberado\",\"NumOrdenImpagado\":null,\"Detalle\":\"x\",\"Usuario\":\"NUEVAVISION\\\\Alfredo\"," +
                "\"Fecha\":\"2026-12-11T10:00:00\",\"Clave\":\"9f1c2d3e-0000-0000-0000-000000000000\"}")!;
            Assert.AreEqual(98765, reserva.Asiento);
            Assert.AreEqual("NV2619417/1", reserva.DocumentoEfecto);
            Assert.IsFalse(reserva.EsViva);

            var respuesta = Newtonsoft.Json.JsonConvert.DeserializeObject<CobroEfectoLiquidadoRespuesta>(
                "{\"Ensayo\":true,\"Lineas\":[{\"Empresa\":\"1\",\"TipoCuenta\":\"2\",\"Cuenta\":\"39346\",\"Concepto\":\"c\"," +
                "\"Debe\":0,\"Haber\":124.41,\"Diario\":\"_Caja\",\"FormaPago\":\"EFC\"}],\"YaEstaba\":false,\"Mensaje\":\"Ensayo\"}")!;
            Assert.AreEqual("_Caja", respuesta.Lineas[0].Diario);
            Assert.AreEqual("EFC", respuesta.Lineas[0].FormaPago);
            Assert.AreEqual("Ensayo", respuesta.Mensaje);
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
            Assert.AreEqual("Cobros/Reservados/12/Liberar?ensayo=true", ClientesService.UrlLiberarCobroReservado(12, true, "  "));
            Assert.AreEqual("Cobros/Reservados/12/Liberar?ensayo=true&motivo=Pag%C3%B3%20dos%20veces%20%26%20se%20devuelve%3F",
                ClientesService.UrlLiberarCobroReservado(12, true, " Pagó dos veces & se devuelve? "));
            Assert.AreEqual("Cobros/Reservados/12/Liberar?ensayo=false&motivo=a%2Bb%3Dc",
                ClientesService.UrlLiberarCobroReservado(12, false, "a+b=c"));
        }

        [TestMethod]
        public void Errores_CodigoMensajeYPreguntas()
        {
            CobrosApiException repetido = CobrosApiException.DesdeRespuesta(409,
                "{\"error\":{\"code\":\"COBRO_REPETIDO\",\"message\":\"Ya hay un cobro igual hoy. ¿Seguir?\",\"details\":{\"puedeConfirmar\":true}}}", "x");
            Assert.AreEqual("COBRO_REPETIDO", repetido.Codigo);
            Assert.AreEqual("Ya hay un cobro igual hoy. ¿Seguir?", repetido.Message);
            Assert.IsTrue(repetido.PuedeConfirmar);
            Assert.IsTrue(repetido.EsPregunta);
            Assert.IsFalse(CobrosApiException.DesdeRespuesta(409, "{\"error\":{\"code\":\"COBRO_REPETIDO\",\"message\":\"m\"}}", "x").EsPregunta,
                "Sin puedeConfirmar no se pregunta");
            Assert.IsFalse(CobrosApiException.DesdeRespuesta(409,
                "{\"error\":{\"code\":\"COBRO_YA_RESERVADO\",\"message\":\"m\",\"details\":{\"puedeConfirmar\":true}}}", "x").EsPregunta,
                "COBRO_YA_RESERVADO nunca se confirma");
            Assert.IsFalse(CobrosApiException.DesdeRespuesta(409,
                "{\"error\":{\"code\":\"EFECTO_YA_DEVUELTO\",\"message\":\"m\",\"details\":{\"puedeConfirmar\":true}}}", "x").EsPregunta);
            Assert.IsTrue(CobrosApiException.DesdeRespuesta(503,
                "{\"error\":{\"code\":\"COBROS_RESERVADOS_SIN_TABLA\",\"message\":\"Falta la tabla\"}}", "x").NoDisponible);
            Assert.AreEqual("La solicitud no vale.", CobrosApiException.DesdeRespuesta(400, "{\"Message\":\"La solicitud no vale.\"}", "x").Message);

            Assert.IsFalse(CobrosApiException.DesdeRespuesta(409, "{\"error\":{\"code\":\"EFECTO_NO_LIQUIDADO\",\"message\":\"m\"}}", "x").EsPregunta);
            CobrosApiException prohibido = CobrosApiException.DesdeRespuesta(403, "{\"Message\":\"Solo Administración, Dirección e Informática.\"}", "x");
            StringAssert.Contains(prohibido.Message, "Solo Administración");
            Assert.IsFalse(prohibido.NoDisponible);
            Assert.IsTrue(CobrosApiException.DesdeRespuesta(503, "<html>", "Contexto").NoDisponible);
            Assert.AreEqual("Contexto (error 503).", CobrosApiException.DesdeRespuesta(503, "<html>", "Contexto").Message);
        }
    }
}

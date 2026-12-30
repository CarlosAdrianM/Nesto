using ControlesUsuario.Behaviors;
using ControlesUsuario.Services;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using Nesto.Modulos.Cajas.ViewModels;
using Nesto.Modulos.Cajas.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CajasTests
{
    /// <summary>Nesto#669: la ventana «Diario contable» (ViewModel, servicio, menú y vista).</summary>
    [TestClass]
    public class DiarioContableViewModelTests
    {
        /// <summary>La API, en memoria.</summary>
        private sealed class ServicioFalso : IDiarioContableService
        {
            public Dictionary<int, LineaDiarioModel> Guardadas { get; } = new Dictionary<int, LineaDiarioModel>();
            public List<LineaDiarioModel> Enviadas { get; } = new List<LineaDiarioModel>();
            public List<int> Borradas { get; } = new List<int>();
            public List<PeticionContabilizarDiarioModel> Peticiones { get; } = new List<PeticionContabilizarDiarioModel>();
            public Func<LineaDiarioModel, Task>? AntesDeGuardar { get; set; }
            public Func<PeticionContabilizarDiarioModel, ResultadoContabilizarDiarioModel> AlContabilizar { get; set; } =
                p => new ResultadoContabilizarDiarioModel { Ensayo = p.Ensayo, Correcto = true, Contabilizado = !p.Ensayo, Mensaje = p.Ensayo ? "Correcto" : "Asiento 77" };
            private int _ultimo;

            public Task<bool> PuedeUsar() => Task.FromResult(true);
            public Task<List<DiarioContableModel>> LeerDiarios(string empresa) => Task.FromResult(new List<DiarioContableModel>
            {
                new DiarioContableModel { Numero = "_BANCO" }, new DiarioContableModel { Numero = "CAR", Descripcion = "Diario de Carlos" }
            });
            public Task<List<LineaDiarioModel>> LeerLineas(string empresa, string diario)
                => Task.FromResult(Guardadas.Values.Where(l => l.Diario == diario).OrderBy(l => l.NumeroOrden).ToList());
            public async Task<LineaDiarioModel> Guardar(LineaDiarioModel linea)
            {
                Enviadas.Add(linea);
                if (AntesDeGuardar != null)
                {
                    await AntesDeGuardar(linea);
                }
                linea.NumeroOrden = linea.NumeroOrden == 0 ? ++_ultimo : linea.NumeroOrden;
                linea.Version = Guid.NewGuid().ToString();
                Guardadas[linea.NumeroOrden] = linea;
                return linea;
            }
            public Task Borrar(string empresa, int numeroOrden)
            {
                Borradas.Add(numeroOrden);
                _ = Guardadas.Remove(numeroOrden);
                return Task.CompletedTask;
            }
            public Task<List<CuentaDiarioModel>> LeerCuentas(string empresa, IReadOnlyCollection<CuentaDiarioConsultaModel> cuentas)
                => Task.FromResult(cuentas.Select(c => new CuentaDiarioModel
                {
                    TipoCuenta = c.TipoCuenta, Cuenta = c.Cuenta, Contacto = c.TipoCuenta == "1" ? null : c.Contacto ?? "0", Nombre = "Nombre de " + c.Cuenta,
                    Existe = c.Cuenta != "999", Mensaje = c.Cuenta == "999" ? "La cuenta 999 no existe." : null
                }).ToList());
            public Task<ResultadoContabilizarDiarioModel> Contabilizar(PeticionContabilizarDiarioModel peticion)
            {
                Peticiones.Add(peticion);
                ResultadoContabilizarDiarioModel resultado = AlContabilizar(peticion);
                if (resultado.Contabilizado)
                {
                    Guardadas.Clear();
                }
                return Task.FromResult(resultado);
            }
        }

        private ServicioFalso _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private IServicioPortapapeles _portapapeles = null!;
        private DiarioContableViewModel _vm = null!;

        [TestInitialize]
        public async Task Inicializar()
        {
            _servicio = new ServicioFalso();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).Returns(true);
            _portapapeles = A.Fake<IServicioPortapapeles>();
            _vm = CrearVm();
            await _vm.CargarAsync();
        }

        private DiarioContableViewModel CrearVm()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.EmpresaPorDefecto)).Returns("1  ");
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.DiarioPorDefecto)).Returns("CAR       ");
            return new DiarioContableViewModel(_servicio, _dialogos, configuracion, _portapapeles);
        }

        /// <summary>Escribe una línea en la que está en blanco, como el usuario, y se va a la siguiente.</summary>
        private LineaDiarioItem Escribir(string cuenta, string debe, string haber)
        {
            LineaDiarioItem linea = _vm.Lineas.Last();
            _vm.LineaActual = linea;
            linea.Cuenta = cuenta;
            linea.DebeTexto = debe;
            linea.HaberTexto = haber;
            _vm.LineaActual = _vm.Lineas.Last();
            return linea;
        }

        [TestMethod]
        public void Cargar_AbreElDiarioDelUsuario_ConUnaLineaEnBlanco()
        {
            Assert.AreEqual("CAR", _vm.Diario!.Numero);
            Assert.AreEqual("CAR · Diario de Carlos", _vm.Diario.Texto);
            Assert.AreEqual(1, _vm.Lineas.Count);
            Assert.IsTrue(_vm.Lineas[0].EsBlanco);
            Assert.AreEqual(1, _vm.Lineas[0].Asiento);
            Assert.IsTrue(_vm.ContabilizarCommand.CanExecute(null));
        }

        [TestMethod]
        public void Escribir_SeGuardaAlSalirDeLaLinea_YLaSiguienteHereda()
        {
            LineaDiarioItem primera = _vm.Lineas[0];
            _vm.LineaActual = primera;
            primera.Concepto = "Anuncio";
            primera.Cuenta = "62700000";
            primera.DebeTexto = "100+21";
            Assert.AreEqual(0, _servicio.Enviadas.Count, "Hasta que no se sale no se guarda");
            Assert.AreEqual(2, _vm.Lineas.Count, "Ya hay otra en blanco");
            Assert.AreEqual("Nombre de 62700000", primera.NombreCuenta);

            _vm.LineaActual = _vm.Lineas[1];

            Assert.AreEqual(1, _servicio.Enviadas.Count);
            Assert.AreEqual(("1", "CAR", 121m), (_servicio.Enviadas[0].Empresa, _servicio.Enviadas[0].Diario, _servicio.Enviadas[0].Debe));
            Assert.AreEqual(1, primera.NumeroOrden);
            Assert.IsFalse(primera.Modificada);
            Assert.AreEqual(("Anuncio", 1), (_vm.Lineas[1].Concepto, _vm.Lineas[1].Asiento!.Value));
            Assert.IsTrue(_vm.AsientoDescuadrado);
            Assert.AreEqual("Asiento 1", _vm.TituloAsiento);

            _vm.Lineas[1].Cuenta = "57200013";
            _vm.CuadrarCommand.Execute(null);
            Assert.AreEqual(121, _vm.Lineas[1].Haber);
            Assert.IsFalse(_vm.DiarioDescuadrado);
            _vm.LineaActual = _vm.Lineas[2];
            Assert.AreEqual(2, _vm.Lineas[2].Asiento, "El 1 ya cuadra");
        }

        [TestMethod]
        public void Guardar_SinCuenta_SeQuedaPendienteConSuMotivo()
        {
            LineaDiarioItem linea = Escribir("", "100", "");
            Assert.AreEqual(0, _servicio.Enviadas.Count);
            Assert.AreEqual(DiarioContableViewModel.FALTA_LA_CUENTA, linea.Mensaje);
            linea.Cuenta = "62700000"; // sin ser la actual: se guarda en el momento
            Assert.AreEqual(1, _servicio.Enviadas.Count);
            Assert.IsNull(linea.Mensaje);
        }

        [TestMethod]
        public async Task Guardar_SiSeEscribeMientrasSeGuarda_SeVuelveAGuardar_YNoDosALaVez()
        {
            var espera = new TaskCompletionSource<bool>();
            _servicio.AntesDeGuardar = l => espera.Task;
            LineaDiarioItem linea = Escribir("62700000", "100", "");
            linea.DebeTexto = "200";
            Assert.AreEqual(1, _servicio.Enviadas.Count);
            _servicio.AntesDeGuardar = null;
            espera.SetResult(true);
            Assert.IsTrue(await _vm.GuardarTodoAsync());
            CollectionAssert.AreEqual(new[] { 100m, 200m }, _servicio.Enviadas.Select(e => e.Debe).ToList());
            Assert.AreEqual(1, _servicio.Guardadas.Count, "La segunda modifica la primera, no crea otra");
            Assert.AreEqual(200, linea.Debe);
        }

        [TestMethod]
        public void Guardar_SiFalla_SigueSinGuardarYLoDice()
        {
            _servicio.AntesDeGuardar = l => throw new ErrorApiCajasException("La delegación «XXX» no existe.");
            LineaDiarioItem linea = Escribir("62700000", "100", "");
            Assert.IsTrue(linea.Modificada);
            StringAssert.Contains(linea.Mensaje, "XXX");
        }

        [TestMethod]
        public void Cliente_SePoneElContactoPrincipal_YSalenSusColumnas()
        {
            LineaDiarioItem linea = _vm.Lineas[0];
            _vm.LineaActual = linea;
            Assert.IsFalse(_vm.Columnas.Single(c => c.Clave == "TipoApunte").Visible);
            linea.TipoCuentaTexto = "2";
            linea.Cuenta = "15191";
            Assert.AreEqual("0", linea.Contacto);
            Assert.IsTrue(_vm.Columnas.Single(c => c.Clave == "TipoApunte").Visible);
            linea.Cuenta = "999";
            StringAssert.Contains(linea.Mensaje, "no existe");
        }

        [TestMethod]
        public async Task Borrar_LaGuardadaEnElServidor_YLaQueNoSoloDeLaPantalla()
        {
            LineaDiarioItem guardada = Escribir("62700000", "100", "");
            LineaDiarioItem sinGuardar = Escribir("", "5", "");
            await _vm.BorrarAsync(new[] { guardada, sinGuardar, _vm.Lineas.Last() });
            CollectionAssert.AreEqual(new[] { 1 }, _servicio.Borradas);
            Assert.AreEqual(1, _vm.Lineas.Count);
            Assert.IsTrue(_vm.Lineas[0].EsBlanco);
        }

        [TestMethod]
        public async Task FechaParaTodas_ConUnAtajo_LasGuardaTodas()
        {
            _ = Escribir("62700000", "100", "");
            _ = Escribir("57200013", "", "100");
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._, A<string>._)).Returns("150326");
            await _vm.FechaParaTodasAsync();
            Assert.IsTrue(_servicio.Guardadas.Values.All(l => l.Fecha == new DateTime(2026, 3, 15)));
            Assert.AreEqual(4, _servicio.Enviadas.Count);
        }

        [TestMethod]
        public async Task Repetir_CreaLosAsientos()
        {
            _ = Escribir("62700000", "100", "");
            LineaDiarioItem segunda = Escribir("57200013", "", "100");
            _vm.LineaActual = segunda;
            A.CallTo(() => _dialogos.ShowDialogAsync(RepetirAsientoDialogViewModel.NOMBRE, A<ParametrosDialogo>._)).ReturnsLazily((string n, ParametrosDialogo p) =>
            {
                var dialogo = new RepetirAsientoDialogViewModel();
                ResultadoDialogo? resultado = null;
                dialogo.RequestClose += r => resultado = r;
                dialogo.OnDialogOpened(p);
                dialogo.Veces = 2;
                StringAssert.Contains(dialogo.Resumen, "2 asientos, del");
                dialogo.AceptarCommand.Execute(null);
                return Task.FromResult(resultado!);
            });
            await _vm.RepetirAsync();
            CollectionAssert.AreEqual(new int?[] { 1, 1, 2, 2, 3, 3, 4 }, _vm.Lineas.Select(l => l.Asiento).ToList());
            Assert.AreEqual(6, _servicio.Guardadas.Count);
        }

        private void AlPegar(string texto, ResultadoBoton boton = ResultadoBoton.OK, Action<PegarLineasDiarioDialogViewModel>? mirar = null)
        {
            A.CallTo(() => _portapapeles.Leer()).Returns(texto);
            A.CallTo(() => _dialogos.ShowDialogAsync(PegarLineasDiarioDialogViewModel.NOMBRE, A<ParametrosDialogo>._)).ReturnsLazily((string n, ParametrosDialogo p) =>
            {
                var dialogo = new PegarLineasDiarioDialogViewModel();
                dialogo.OnDialogOpened(p);
                mirar?.Invoke(dialogo);
                return Task.FromResult(new ResultadoDialogo(boton));
            });
        }

        [TestMethod]
        public async Task Pegar_ConVistaPrevia_CreaLasLineas()
        {
            AlPegar("Cuenta\tDebe\tHaber\r\n62700000\t10\t\r\n57200013\t\t10\r\n", mirar: d =>
            {
                Assert.IsTrue(d.PegarCommand.CanExecute(null));
                StringAssert.Contains(d.Resumen, "2 líneas");
                Assert.AreEqual("Nombre de 62700000", d.Filas[0].Linea.NombreCuenta);
            });
            await _vm.PegarAsync();
            Assert.AreEqual(2, _servicio.Guardadas.Count);
            Assert.AreEqual(3, _vm.Lineas.Count);
            Assert.AreEqual(2, _vm.Lineas[2].Asiento);
            Assert.IsFalse(_vm.DiarioDescuadrado);
        }

        [TestMethod]
        public async Task Pegar_ConUnaCuentaQueNoExiste_NoCreaNada()
        {
            AlPegar("Cuenta\tDebe\r\n62700000\t10\r\n999\t10\r\n", mirar: d =>
            {
                Assert.IsFalse(d.PegarCommand.CanExecute(null));
                StringAssert.Contains(d.Filas[1].TextoErrores, "999");
            });
            await _vm.PegarAsync();
            Assert.AreEqual(0, _servicio.Enviadas.Count);
            Assert.AreEqual(1, _vm.Lineas.Count);
        }

        [TestMethod]
        public async Task Pegar_SiUnaFallaAlCrearse_SeBorranLasAnteriores()
        {
            AlPegar("Cuenta\tDebe\r\n62700000\t10\r\n62800000\t10\r\n");
            _servicio.AntesDeGuardar = l => l.Cuenta == "62800000" ? throw new ErrorApiCajasException("no") : Task.CompletedTask;
            await _vm.PegarAsync();
            Assert.AreEqual(0, _servicio.Guardadas.Count);
            Assert.AreEqual(1, _vm.Lineas.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("No se ha creado ninguna"))).MustHaveHappened();
        }

        [TestMethod]
        public async Task Pegar_UnaCelda_EnLaCeldaActual()
        {
            LineaDiarioItem linea = Escribir("62700000", "100", "");
            _vm.LineaActual = linea;
            _vm.ColumnaActual = "Debe";
            AlPegar("1.500,25\r\n");
            await _vm.PegarAsync();
            Assert.AreEqual(1500.25m, linea.Debe);
            AlPegar("nada");
            await _vm.PegarAsync();
            Assert.IsTrue(linea.TieneErrores);
            Assert.AreEqual(1500.25m, linea.Debe);
        }

        [TestMethod]
        public void Copiar_FilasEnterasConCabeceras_SinLaEnBlanco()
        {
            _ = Escribir("62700000", "100", "");
            string? copiado = null;
            A.CallTo(() => _portapapeles.Copiar(A<string>._)).Invokes((string t) => copiado = t).Returns(true);
            Assert.IsTrue(_vm.CopiarLineas(_vm.Lineas.ToList(), new[] { "Cuenta", "Debe" }));
            StringAssert.StartsWith(copiado, "Cuenta\tDebe");
            Assert.AreEqual(2, copiado!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        }

        [TestMethod]
        public async Task Comprobar_PintaCadaErrorEnSuLinea_YNoContabiliza()
        {
            LineaDiarioItem primera = Escribir("62700000", "100", "");
            LineaDiarioItem segunda = Escribir("62800000", "50", "");
            _servicio.AlContabilizar = p => new ResultadoContabilizarDiarioModel
            {
                Ensayo = p.Ensayo, Mensaje = "Hay errores.",
                Errores = { new AvisoLineaDiarioModel { NumeroOrden = segunda.NumeroOrden, Mensaje = "Falta el centro de coste." }, new AvisoLineaDiarioModel { Asiento = 1, Mensaje = "El asiento 1 no cuadra." } }
            };
            await _vm.ContabilizarAsync();
            Assert.AreEqual(1, _servicio.Peticiones.Count);
            Assert.IsTrue(_servicio.Peticiones[0].Ensayo);
            Assert.AreEqual("El asiento 1 no cuadra.", primera.Errores);
            StringAssert.Contains(segunda.Errores, "centro de coste");
            A.CallTo(() => _dialogos.ShowError("Hay errores.")).MustHaveHappened();
            segunda.CentroCoste = "CA";
            Assert.IsNull(segunda.Errores, "Al corregirla se quita lo de la comprobación anterior");
        }

        [TestMethod]
        public async Task Contabilizar_MandaLoQueHayEnPantalla_YRecarga()
        {
            _ = Escribir("62700000", "100", "");
            _ = Escribir("57200013", "", "100");
            await _vm.ContabilizarAsync();
            Assert.AreEqual(2, _servicio.Peticiones.Count);
            PeticionContabilizarDiarioModel deVerdad = _servicio.Peticiones[1];
            Assert.IsFalse(deVerdad.Ensayo);
            CollectionAssert.AreEqual(new[] { 1, 2 }, deVerdad.Lineas.Select(l => l.NumeroOrden).ToList());
            Assert.IsTrue(deVerdad.Lineas.All(l => l.Version != null));
            Assert.AreEqual(1, _vm.Lineas.Count);
            Assert.AreEqual("Asiento 77", _vm.Resultado);
        }

        [TestMethod]
        public async Task Contabilizar_SiDiceQueNo_NoSeContabiliza()
        {
            _ = Escribir("62700000", "100", "");
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Contabilizar", A<string>._, true)).Returns(false);
            await _vm.ContabilizarAsync();
            Assert.IsTrue(_servicio.Peticiones.All(p => p.Ensayo));
        }

        [TestMethod]
        public async Task Contabilizar_SiElDiarioHaCambiado_NoSePuedeConfirmar()
        {
            _ = Escribir("62700000", "100", "");
            _servicio.AlContabilizar = p => p.Ensayo ? new ResultadoContabilizarDiarioModel { Ensayo = true, Correcto = true }
                : new ResultadoContabilizarDiarioModel { Codigo = ResultadoContabilizarDiarioModel.DIARIO_CAMBIADO, Mensaje = "El diario ha cambiado." };
            await _vm.ContabilizarAsync();
            Assert.AreEqual(2, _servicio.Peticiones.Count);
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("Actualizar"))).MustHaveHappened();
            Assert.AreEqual(2, _vm.Lineas.Count, "Lo de la pantalla sigue ahí");
        }

        [TestMethod]
        public async Task Contabilizar_ConAlgoSinGuardarOSinEntender_NiLoIntenta()
        {
            LineaDiarioItem linea = Escribir("", "100", "");
            await _vm.ContabilizarAsync();
            linea.Cuenta = "62700000";
            linea.DebeTexto = "cien";
            await _vm.ContabilizarAsync();
            Assert.AreEqual(0, _servicio.Peticiones.Count);
        }

        [TestMethod]
        public async Task CambiarDeDiario_ConLineasSinGuardar_Pregunta()
        {
            _ = Escribir("", "100", "");
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, true)).Returns(false);
            _vm.Diario = _vm.Diarios[0];
            await _vm.CambioDiario;
            Assert.AreEqual("CAR", _vm.Diario!.Numero);
            Assert.AreEqual(2, _vm.Lineas.Count);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, true)).Returns(true);
            _vm.Diario = _vm.Diarios[0];
            await _vm.CambioDiario;
            Assert.AreEqual("_BANCO", _vm.Diario!.Numero);
            Assert.AreEqual(1, _vm.Lineas.Count);
        }

        // ---- el servicio

        private sealed class Respuesta : HttpMessageHandler
        {
            public HttpStatusCode Estado = HttpStatusCode.OK;
            public string Cuerpo = "{}";
            public HttpRequestMessage? Peticion;
            public string? Enviado;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                Enviado = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(Estado) { Content = new StringContent(Cuerpo) };
            }
        }

        private static (DiarioContableService, Respuesta, IClienteApiFactory) Servicio()
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.servidorAPI).Returns("https://api.nuevavision.es/api/");
            IServicioAutenticacion autenticacion = A.Fake<IServicioAutenticacion>();
            A.CallTo(() => autenticacion.ConfigurarAutorizacion(A<HttpClient>._)).Returns(true);
            var respuesta = new Respuesta();
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(respuesta, false));
            return (new DiarioContableService(configuracion, autenticacion, fabrica), respuesta, fabrica);
        }

        [TestMethod]
        public async Task Servicio_RutasYVerbos_PorLaFabrica()
        {
            var (servicio, respuesta, fabrica) = Servicio();
            respuesta.Cuerpo = "true";
            Assert.IsTrue(await servicio.PuedeUsar());
            respuesta.Cuerpo = "[]";
            _ = await servicio.LeerLineas("1  ", "_A B");
            Assert.AreEqual("/api/DiarioContable/Lineas?empresa=1&diario=_A%20B", respuesta.Peticion!.RequestUri!.PathAndQuery);
            respuesta.Cuerpo = "{\"NumeroOrden\":5}";
            Assert.AreEqual(5, (await servicio.Guardar(new LineaDiarioModel())).NumeroOrden);
            Assert.AreEqual(HttpMethod.Post, respuesta.Peticion.Method);
            _ = await servicio.Guardar(new LineaDiarioModel { NumeroOrden = 5 });
            Assert.AreEqual((HttpMethod.Put, "/api/DiarioContable/Lineas/5"), (respuesta.Peticion.Method, respuesta.Peticion.RequestUri.PathAndQuery));
            respuesta.Cuerpo = "true";
            await servicio.Borrar("1", 5);
            Assert.AreEqual((HttpMethod.Delete, "/api/DiarioContable/Lineas/5?empresa=1"), (respuesta.Peticion.Method, respuesta.Peticion.RequestUri.PathAndQuery));
            A.CallTo(() => fabrica.Crear()).MustHaveHappened(5, Times.Exactly);
        }

        [TestMethod]
        public async Task Servicio_El409DeContabilizar_TraeElResultado_YLosDemasSuMensaje()
        {
            var (servicio, respuesta, _) = Servicio();
            respuesta.Estado = HttpStatusCode.Conflict;
            respuesta.Cuerpo = "{\"Codigo\":\"DIARIO_CON_ERRORES\",\"Mensaje\":\"No cuadra\",\"Errores\":[{\"NumeroOrden\":3,\"Mensaje\":\"x\"}]}";
            ResultadoContabilizarDiarioModel resultado = await servicio.Contabilizar(new PeticionContabilizarDiarioModel { Ensayo = false });
            Assert.AreEqual(("DIARIO_CON_ERRORES", 3, false), (resultado.Codigo, resultado.Errores[0].NumeroOrden, resultado.Contabilizado));
            StringAssert.Contains(respuesta.Enviado, "\"Ensayo\":false");

            respuesta.Cuerpo = "{\"error\":{\"code\":\"DIARIO_OCUPADO\",\"message\":\"Lo está contabilizando otra persona.\"}}";
            var error = await Assert.ThrowsExceptionAsync<ErrorApiCajasException>(() => servicio.Contabilizar(new PeticionContabilizarDiarioModel()));
            StringAssert.Contains(error.Message, "otra persona");

            respuesta.Estado = HttpStatusCode.NotFound;
            respuesta.Cuerpo = "{\"Message\":\"No HTTP resource was found that matches the request URI\"}";
            error = await Assert.ThrowsExceptionAsync<ErrorApiCajasException>(() => servicio.LeerDiarios("1"));
            Assert.AreEqual(DiarioContableService.MENSAJE_SERVIDOR_ANTIGUO, error.Message);
        }

        // ---- el menú

        [TestMethod]
        public async Task Menu_SoloSaleSiLaApiDiceQueSi()
        {
            IServicioNavegacion navegacion = A.Fake<IServicioNavegacion>();
            var sinServicio = new CajasMenuBarViewModel(navegacion, A.Fake<IConfiguracion>());
            await sinServicio.CargaPermisoDiario;
            Assert.AreEqual(Visibility.Collapsed, sinServicio.DiarioVisible);

            IDiarioContableService falla = A.Fake<IDiarioContableService>();
            A.CallTo(() => falla.PuedeUsar()).ThrowsAsync(new ErrorApiCajasException("404"));
            var conError = new CajasMenuBarViewModel(navegacion, A.Fake<IConfiguracion>(), falla);
            await conError.CargaPermisoDiario;
            Assert.IsFalse(conError.AbrirDiarioCommand.CanExecute(null));

            var menu = new CajasMenuBarViewModel(navegacion, A.Fake<IConfiguracion>(), _servicio);
            await menu.CargaPermisoDiario;
            Assert.AreEqual(Visibility.Visible, menu.DiarioVisible);
            menu.AbrirDiarioCommand.Execute(null);
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", Cajas.DIARIO_CONTABLE_VIEW)).MustHaveHappenedOnceExactly();
        }

        // ---- la vista

        private static void EnSTA(Action accion)
        {
            Exception? error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }

        [TestMethod]
        public void Vista_LosDialogosCargan() => EnSTA(() =>
        {
            _ = new PegarLineasDiarioDialog { DataContext = new PegarLineasDiarioDialogViewModel() };
            _ = new RepetirAsientoDialog { DataContext = new RepetirAsientoDialogViewModel() };
        });

        [TestMethod]
        public void Vista_CadaColumnaTieneSuCampo_EnElMismoOrden() => EnSTA(() =>
        {
            DataGrid rejilla = Rejilla(new DiarioContableView(CrearVm()));
            List<string> claves = rejilla.Columns.Select(c => c.SortMemberPath).Where(c => c != "Nombre").ToList();
            CollectionAssert.AreEqual(CamposDiario.Todos.Select(c => c.Clave).ToList(), claves);
            foreach (DataGridColumn columna in rejilla.Columns.Where(c => c.SortMemberPath != "Nombre"))
            {
                CampoDiario campo = CamposDiario.PorClave(columna.SortMemberPath)!;
                Assert.AreEqual(campo.Cabecera, columna.Header, "La misma cabecera que al copiar");
                Assert.AreEqual(campo.ALaVista, columna.Visibility == Visibility.Visible, campo.Clave);
            }
        });

        private static DataGrid Rejilla(DiarioContableView vista) => (DataGrid)vista.FindName("grdLineas");

        /// <summary>Con la ventana de verdad (fuera de la pantalla): lo escrito llega a la línea al salir de la CELDA y se guarda al salir de la fila.</summary>
        [TestMethod]
        public void Vista_AlTerminarLaCelda_LoEscritoLlegaALaLinea() => EnSTA(() =>
        {
            DiarioContableViewModel vm = CrearVm();
            vm.CargarAsync().GetAwaiter().GetResult();
            var vista = new DiarioContableView(vm);
            var ventana = new Window { Content = vista, Left = -5000, Top = -5000, Width = 1600, Height = 500, ShowActivated = false, ShowInTaskbar = false };
            ventana.Show();
            try
            {
                DataGrid rejilla = Rejilla(vista);
                LineaDiarioItem linea = vm.Lineas[0];
                void Editar(string clave, string texto)
                {
                    DataGridColumn columna = rejilla.Columns.Single(c => c.SortMemberPath == clave);
                    rejilla.CurrentCell = new DataGridCellInfo(linea, columna);
                    Assert.AreSame(linea, vm.LineaActual);
                    Assert.AreEqual(clave, vm.ColumnaActual);
                    Assert.IsTrue(rejilla.BeginEdit(), clave);
                    vista.UpdateLayout();
                    TextBox caja = Buscar(columna.GetCellContent(linea));
                    caja.Text = texto;
                    Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Cell, true), clave);
                }
                Editar("Fecha", "150326");
                Assert.AreEqual(new DateTime(2026, 3, 15), linea.Fecha);
                Editar("Cuenta", "627.3");
                Assert.AreEqual("62700003", linea.Cuenta);
                Editar("Debe", "100+21");
                Assert.AreEqual(121, linea.Debe);
                Assert.AreEqual(0, _servicio.Enviadas.Count);

                rejilla.CurrentCell = new DataGridCellInfo(vm.Lineas[1], rejilla.Columns[0]);
                Assert.AreEqual(1, _servicio.Enviadas.Count);
                Assert.AreEqual(121, _servicio.Enviadas[0].Debe);

                vm.Columnas.Single(c => c.Clave == "Vendedor").Visible = true;
                Assert.AreEqual(Visibility.Visible, rejilla.Columns.Single(c => c.SortMemberPath == "Vendedor").Visibility);
            }
            finally
            {
                ventana.Close();
            }
        });

        /// <summary>Nesto#669: «ca» e Intro en la rejilla de verdad: queda «CA», se rellenan delegación y departamento y se pasa a la delegación.</summary>
        [TestMethod]
        public void Vista_CentroDeCosteEIntro_RellenaYPasaAlSiguiente() => EnSTA(() =>
        {
            IServicioCodigosMaestros codigos = A.Fake<IServicioCodigosMaestros>();
            A.CallTo(() => codigos.Catalogo(A<string>._)).Returns(ReglasDiarioTests.CODIGOS);
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IServicioCodigosMaestros>()).Returns(codigos);
            using IDisposable contenedor = Contenedor.Sustituir(resolutor);
            DiarioContableViewModel vm = CrearVm();
            vm.CargarAsync().GetAwaiter().GetResult();
            var vista = new DiarioContableView(vm);
            var ventana = new Window { Content = vista, Left = -5000, Top = -5000, Width = 2200, Height = 500, ShowActivated = false, ShowInTaskbar = false };
            ventana.Show();
            try
            {
                DataGrid rejilla = Rejilla(vista);
                LineaDiarioItem linea = vm.Lineas[0];
                linea.Delegacion = "REI";
                TextBox Entrar(string clave)
                {
                    DataGridColumn columna = rejilla.Columns.Single(c => c.SortMemberPath == clave);
                    rejilla.ScrollIntoView(linea, columna);
                    rejilla.CurrentCell = new DataGridCellInfo(linea, columna);
                    Assert.IsTrue(rejilla.BeginEdit(), clave);
                    vista.UpdateLayout();
                    return Buscar(columna.GetCellContent(linea));
                }
                TextBox caja = Entrar("CentroCoste");
                Assert.IsTrue(caja.IsKeyboardFocusWithin, "Sin el foco esta prueba no vale");
                caja.Text = "ca";
                Pulsar(caja, System.Windows.Input.Key.Enter);
                Assert.AreEqual("CA|ALG|ADM", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");
                Assert.AreEqual("Delegacion", vm.ColumnaActual);

                // F9 y las demás teclas terminan la celda sin que la casilla pierda antes el foco
                caja = Entrar("Delegacion");
                caja.Text = "rei";
                Assert.IsTrue(rejilla.CommitEdit(DataGridEditingUnit.Cell, true));
                Assert.AreEqual("CA|REI|ADM", $"{linea.CentroCoste}|{linea.Delegacion}|{linea.Departamento}");

                caja = Entrar("CentroCoste");
                Pulsar(caja, System.Windows.Input.Key.Enter);
                Assert.AreEqual("REI", linea.Delegacion, "Pasar por el centro sin cambiarlo no pisa lo que se puso a mano");
            }
            finally
            {
                ventana.Close();
            }
        });

        /// <summary>Nesto#669: Intro sobre una cuenta de la lista de sugerencias la elige Y avanza, una sola casilla.</summary>
        [TestMethod]
        public void Vista_ElegirLaCuentaDeLaListaConIntro_AvanzaUnaSolaCasilla() => EnSTA(() =>
        {
            DiarioContableViewModel vm = CrearVm();
            vm.CargarAsync().GetAwaiter().GetResult();
            var vista = new DiarioContableView(vm);
            var ventana = new Window { Content = vista, Left = -5000, Top = -5000, Width = 2200, Height = 500, ShowActivated = false, ShowInTaskbar = false };
            ventana.Show();
            try
            {
                DataGrid rejilla = Rejilla(vista);
                LineaDiarioItem linea = vm.Lineas[0];
                DataGridColumn columna = rejilla.Columns.Single(c => c.SortMemberPath == "Cuenta");
                rejilla.CurrentCell = new DataGridCellInfo(linea, columna);
                Assert.IsTrue(rejilla.BeginEdit());
                vista.UpdateLayout();
                TextBox caja = Buscar(columna.GetCellContent(linea));
                _ = caja.Focus();
                caja.Text = "publi";
                // Lo que enseña la lista cuando contesta la API, sin la API
                AutocompleteBehavior sugerencias = Microsoft.Xaml.Behaviors.Interaction.GetBehaviors(caja).OfType<AutocompleteBehavior>().First();
                T Privado<T>(string campo) => (T)typeof(AutocompleteBehavior).GetField(campo, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(sugerencias)!;
                Privado<ListBox>("_listBox").ItemsSource = new[] { new ControlesUsuario.Models.AutocompleteItem { Id = "62700003", Texto = "Publicidad" } };
                Privado<ListBox>("_listBox").SelectedIndex = 0;
                Privado<System.Windows.Controls.Primitives.Popup>("_popup").IsOpen = true;
                Pulsar(caja, System.Windows.Input.Key.Enter);
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

                Assert.AreEqual("62700003", linea.Cuenta);
                List<string> visibles = rejilla.Columns.Where(c => c.Visibility == Visibility.Visible && !c.IsReadOnly).Select(c => c.SortMemberPath).ToList();
                Assert.AreEqual(visibles[visibles.IndexOf("Cuenta") + 1], vm.ColumnaActual);
                Assert.AreSame(linea, vm.LineaActual);
            }
            finally
            {
                ventana.Close();
            }
        });

        private static void Pulsar(UIElement donde, System.Windows.Input.Key tecla)
        {
            foreach (RoutedEvent evento in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent })
            {
                donde.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(donde), 0, tecla) { RoutedEvent = evento });
            }
        }

        private static TextBox Buscar(DependencyObject desde)
        {
            if (desde is TextBox caja)
            {
                return caja;
            }
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                if (Buscar(System.Windows.Media.VisualTreeHelper.GetChild(desde, i)) is TextBox encontrada)
                {
                    return encontrada;
                }
            }
            return null!;
        }
    }
}

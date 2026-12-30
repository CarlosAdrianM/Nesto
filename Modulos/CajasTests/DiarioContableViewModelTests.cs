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
            /// <summary>Los diarios de las empresas que no tienen los mismos que la 1.</summary>
            public Dictionary<string, List<DiarioContableModel>> DiariosDe { get; } = new Dictionary<string, List<DiarioContableModel>>();
            public Exception? FalloAlLeerDiarios { get; set; }
            public List<string> Contra { get; } = new List<string>();
            public Task<List<DiarioContableModel>> LeerDiarios(string empresa)
            {
                Contra.Add("diarios " + empresa);
                return FalloAlLeerDiarios != null
                    ? Task.FromException<List<DiarioContableModel>>(FalloAlLeerDiarios)
                    : Task.FromResult(DiariosDe.TryGetValue(empresa, out List<DiarioContableModel>? suyos) ? suyos : new List<DiarioContableModel>
                    {
                        new DiarioContableModel { Numero = "_BANCO" }, new DiarioContableModel { Numero = "CAR", Descripcion = "Diario de Carlos" }
                    });
            }
            public Task<List<LineaDiarioModel>> LeerLineas(string empresa, string diario)
            {
                Contra.Add($"líneas {empresa} {diario}");
                return Task.FromResult(Guardadas.Values.Where(l => l.Empresa == empresa && l.Diario == diario).OrderBy(l => l.NumeroOrden).ToList());
            }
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
            {
                Contra.Add("cuentas " + empresa);
                return Task.FromResult(cuentas.Select(c => new CuentaDiarioModel
                {
                    TipoCuenta = c.TipoCuenta, Cuenta = c.Cuenta, Contacto = c.TipoCuenta == "1" ? null : c.Contacto ?? "0", Nombre = "Nombre de " + c.Cuenta,
                    Existe = c.Cuenta != "999", Mensaje = c.Cuenta == "999" ? "La cuenta 999 no existe." : null
                }).ToList());
            }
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

        private DiarioContableViewModel CrearVm(IServicioCodigosMaestros? codigos = null)
        {
            IConfiguracion configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.EmpresaPorDefecto)).Returns("1  ");
            A.CallTo(() => configuracion.leerParametro(A<string>._, Parametros.Claves.DiarioPorDefecto)).Returns("CAR       ");
            return new DiarioContableViewModel(_servicio, _dialogos, configuracion, _portapapeles, codigos);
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
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Matches(m => m.StartsWith("Hay errores.") && m.Contains("Línea 1: El asiento 1 no cuadra.")))).MustHaveHappened();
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

        // ---- 30/12/26, diario AplazoCnf: la línea guardada con asiento 0 se quedaba en rojo sin decir por qué

        private void YaGuardada(int orden, int? asiento, string? contrapartida = null, DateTime? fecha = null, decimal debe = 0)
            => _servicio.Guardadas[orden] = new LineaDiarioModel
            {
                NumeroOrden = orden, Version = "v", Empresa = "1", Diario = "CAR", TipoCuenta = "1", Cuenta = "52000013", Asiento = asiento, Contrapartida = contrapartida, Fecha = fecha, Debe = debe
            };

        /// <summary>Lo que contesta la API de verdad.</summary>
        private static Task RechazarAsientoCero(LineaDiarioModel linea) => linea.Asiento <= 0
            ? Task.FromException(new InvalidOperationException("El número de asiento tiene que ser mayor que cero.")) : Task.CompletedTask;

        [TestMethod]
        public async Task LineaGuardadaConAsientoCero_SeNumeraAlAbrirSinGuardarNada_YAlEditarlaSeGuardaBien()
        {
            YaGuardada(901, 0, "57200013");
            YaGuardada(902, 0, "57200013");
            _servicio.AntesDeGuardar = RechazarAsientoCero;
            await _vm.ActualizarAsync();
            Assert.AreEqual("1,2", string.Join(",", _vm.Lineas.Take(2).Select(l => l.Asiento)), "Con contrapartida, cada una es un asiento");

            _vm.LineaActual = _vm.Lineas[0];
            _vm.LineaActual = _vm.Lineas[1];
            await _vm.ActualizarAsync();
            Assert.AreEqual(0, _servicio.Enviadas.Count, "Ni al abrir, ni al pasar por ellas, ni al volver a leer");

            _vm.LineaActual = _vm.Lineas[0];
            _vm.Lineas[0].DebeTexto = "134672,48";
            _vm.LineaActual = _vm.Lineas[1];
            Assert.AreEqual("901|1", $"{_servicio.Enviadas.Single().NumeroOrden}|{_servicio.Enviadas.Single().Asiento}");
            Assert.IsNull(_vm.MotivosLineas);

            Assert.IsTrue(await _vm.ComprobarAsync());
            Assert.AreEqual("902|2", $"{_servicio.Enviadas.Last().NumeroOrden}|{_servicio.Enviadas.Last().Asiento}", "Para contabilizar tiene que estar guardado");
        }

        [TestMethod]
        public async Task LineasConAsientoCero_DelMismoAsientoSeGuardanJuntas()
        {
            YaGuardada(901, 0, null, new DateTime(2026, 12, 30));
            YaGuardada(902, null, null, new DateTime(2026, 12, 30));
            YaGuardada(903, 0, null, new DateTime(2026, 12, 31));
            YaGuardada(904, 5, null, new DateTime(2026, 12, 31));
            await _vm.ActualizarAsync();
            Assert.AreEqual("6,6,7,5", string.Join(",", _vm.Lineas.Take(4).Select(l => l.Asiento)), "Otra fecha, otro asiento; y nunca uno que ya está");

            _vm.Lineas[0].Concepto = "x";
            Assert.IsTrue(_vm.Lineas[1].Modificada);
            Assert.IsFalse(_vm.Lineas[2].Modificada);
        }

        [TestMethod]
        public void ErrorAlGuardar_SeDiceAunqueSeEsteEnOtraLinea()
        {
            _servicio.AntesDeGuardar = l => Task.FromException(new InvalidOperationException("El ejercicio está cerrado."));
            var avisadas = new List<string?>();
            _vm.PropertyChanged += (s, e) => avisadas.Add(e.PropertyName);
            LineaDiarioItem linea = Escribir("62700000", "10", "");
            _vm.LineaActual = _vm.Lineas.Last();

            Assert.AreEqual("Línea 1: No se ha guardado: El ejercicio está cerrado.", _vm.MotivosLineas);
            CollectionAssert.Contains(avisadas, nameof(_vm.MotivosLineas));
            StringAssert.Contains(linea.Mensaje, "El ejercicio está cerrado.", "El tooltip de la fila");
            _vm.ContabilizarAsync().GetAwaiter().GetResult();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("Línea 1: No se ha guardado: El ejercicio está cerrado."))).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Motivos_AgrupaLosIguales_YComoMuchoTres()
        {
            string?[] errores = { "A", null, "A", "B", "C", "D", "E" };
            List<LineaDiarioItem> lineas = errores.Select(e => new LineaDiarioItem { Errores = e, Avisos = "un aviso" }).ToList();
            Assert.AreEqual(string.Join(Environment.NewLine, "Líneas 1, 3: A", "Línea 4: B", "Línea 5: C", "… y 2 más."), ReglasDiario.Motivos(lineas));
            Assert.IsNull(ReglasDiario.Motivos(lineas.Skip(1).Take(1)));
        }

        [TestMethod]
        public void AsientoCeroOVacio_SeAvisaAlMomento_YSeQuedaElQueHabia()
        {
            LineaDiarioItem linea = Escribir("62700000", "10", "");
            foreach (string texto in new[] { "0", "", " " })
            {
                linea.AsientoTexto = "1";
                Assert.IsNull(_vm.MotivosLineas);
                linea.AsientoTexto = texto;
                Assert.AreEqual(1, linea.Asiento);
                StringAssert.Contains(_vm.MotivosLineas, "mayor que cero");
            }
            linea.AsientoTexto = "1";
            _vm.LineaActual = linea;
            _vm.ColumnaActual = "Asiento";
            _vm.VaciarCelda(); // Supr
            Assert.AreEqual(1, linea.Asiento);
            StringAssert.Contains(_vm.MotivosLineas, "no puede quedar vacío");
        }

        // ---- la empresa

        private static readonly List<ControlesUsuario.Models.Empresa> EMPRESAS = new List<ControlesUsuario.Models.Empresa>
        {
            new ControlesUsuario.Models.Empresa { empresa = "1", nombre = "NUEVA VISIÓN" }, new ControlesUsuario.Models.Empresa { empresa = "3", nombre = "OTRA SOCIEDAD " }
        };

        private Task ElegirEmpresa(string empresa)
        {
            _vm.EmpresaElegida = empresa;
            return _vm.CambioEmpresa;
        }

        [TestMethod]
        public async Task CambiarDeEmpresa_VuelveALeerTodo_YSeTrabajaContraLaNueva()
        {
            IServicioCodigosMaestros codigos = A.Fake<IServicioCodigosMaestros>();
            _vm = CrearVm(codigos);
            await _vm.CargarAsync();
            _vm.Empresas = EMPRESAS;
            _ = Escribir("62700000", "10", "");
            Assert.AreEqual("empresa 1 (NUEVA VISIÓN)", _vm.TextoEmpresa);
            Assert.IsFalse(_vm.EsOtraEmpresa);
            _servicio.Contra.Clear();
            var avisadas = new List<string?>();
            _vm.PropertyChanged += (s, e) => avisadas.Add(e.PropertyName);

            await ElegirEmpresa("3");

            CollectionAssert.AreEqual(new[] { "diarios 3", "líneas 3 CAR" }, _servicio.Contra);
            A.CallTo(() => codigos.CargarAsync("3", A<IEnumerable<string>>._)).MustHaveHappenedOnceExactly();
            CollectionAssert.Contains(avisadas, nameof(_vm.Empresa), "De ella cuelgan las búsquedas de cada casilla");
            Assert.AreEqual("3", _vm.Empresa);
            Assert.AreEqual("empresa 3 (OTRA SOCIEDAD)", _vm.TextoEmpresa);
            Assert.IsTrue(_vm.EsOtraEmpresa);
            Assert.AreEqual("CAR", _vm.Diario!.Numero, "El mismo diario, si también lo tiene");
            Assert.AreEqual(1, _vm.Lineas.Count, "Las de la empresa 1 no están");

            _ = Escribir("57000000", "5", "");
            _ = Escribir("62900000", "", "5");
            Assert.IsTrue(_servicio.Contra.Contains("cuentas 3") && !_servicio.Contra.Contains("cuentas 1"));
            Assert.IsTrue(_servicio.Enviadas.Skip(1).All(l => l.Empresa == "3") && _servicio.Enviadas.Count == 3);
            await _vm.ContabilizarAsync();
            Assert.AreEqual(2, _servicio.Peticiones.Count(p => p.Empresa == "3"), "El ensayo y la de verdad");
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Contabilizar", A<string>.That.Contains("en la empresa 3 (OTRA SOCIEDAD)"), A<bool>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task CambiarDeEmpresa_ConLineasQueNoSePuedenGuardar_PreguntaYRespetaElNo()
        {
            _vm.Empresas = EMPRESAS;
            LineaDiarioItem linea = Escribir("", "10", ""); // sin cuenta no se puede guardar
            _servicio.Contra.Clear();
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, A<bool>._)).Returns(false);

            await ElegirEmpresa("3");

            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar",
                "Tiene líneas sin guardar en la empresa 1 (NUEVA VISIÓN) (marcadas con ✗). ¿Quiere cambiar de empresa y perderlas?", A<bool>._)).MustHaveHappenedOnceExactly();
            Assert.AreEqual("1", _vm.Empresa);
            Assert.AreEqual("1", _vm.EmpresaElegida, "El selector vuelve a la de antes");
            Assert.IsTrue(_vm.Lineas.Contains(linea));
            Assert.AreEqual(0, _servicio.Contra.Count);

            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, A<bool>._)).Returns(true);
            await ElegirEmpresa("3");
            Assert.AreEqual("3", _vm.Empresa);
            Assert.AreEqual(0, _servicio.Enviadas.Count);
        }

        [TestMethod]
        public async Task CambiarDeEmpresa_ConUnGuardadoEnMarcha_EsperaAQueTermineEnLaSuya()
        {
            var guardando = new TaskCompletionSource<bool>();
            _servicio.AntesDeGuardar = l => guardando.Task;
            _ = Escribir("62700000", "10", "");

            Task cambio = ElegirEmpresa("3");
            await Task.Delay(50);
            Assert.AreEqual("1", _vm.Empresa, "Aún se está guardando");
            guardando.SetResult(true);
            await cambio;

            Assert.AreEqual("3", _vm.Empresa);
            Assert.AreEqual("1", _servicio.Enviadas.Single().Empresa);
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._, A<bool>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task CambiarDeEmpresa_SiFallaSeQuedaComoEstaba_YSinEseDiarioHayQueElegirUno()
        {
            _ = Escribir("62700000", "10", "");
            _servicio.FalloAlLeerDiarios = new InvalidOperationException("No hay red");
            await ElegirEmpresa("3");
            Assert.AreEqual("1|1|CAR|2", $"{_vm.Empresa}|{_vm.EmpresaElegida}|{_vm.Diario!.Numero}|{_vm.Lineas.Count}");
            A.CallTo(() => _dialogos.ShowError("No hay red")).MustHaveHappenedOnceExactly();

            _servicio.FalloAlLeerDiarios = null;
            _servicio.DiariosDe["3"] = new List<DiarioContableModel> { new DiarioContableModel { Numero = "OTRO" } };
            await ElegirEmpresa("3");
            Assert.AreEqual("3", _vm.Empresa);
            Assert.IsNull(_vm.Diario);
            Assert.AreEqual(0, _vm.Lineas.Count);
            Assert.IsFalse(_vm.ContabilizarCommand.CanExecute(null));

            _vm.Diario = _vm.Diarios.Single();
            await _vm.CambioDiario;
            _ = Escribir("62700000", "10", "");
            Assert.AreEqual("3|OTRO", $"{_servicio.Enviadas.Last().Empresa}|{_servicio.Enviadas.Last().Diario}");
        }

        // ---- la vista

        /// <summary>El selector lee las empresas de la API.</summary>
        private sealed class ApiDeEmpresas : HttpMessageHandler, IClienteApiFactory
        {
            public HttpClient Crear() => new HttpClient(this, false) { BaseAddress = new Uri("http://api.test/api/") };
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(request.RequestUri!.PathAndQuery == "/api/Empresas"
                        ? "[{\"Número\":\"1  \",\"Nombre\":\"NUEVA VISIÓN\"},{\"Número\":\"3  \",\"Nombre\":\"OTRA SOCIEDAD\"}]" : "[]")
                });
        }

        private static IResolutorNesto Resolutor()
        {
            IResolutorNesto resolutor = A.Fake<IResolutorNesto>();
            A.CallTo(() => resolutor.Resolver<IClienteApiFactory>()).Returns(new ApiDeEmpresas());
            return resolutor;
        }

        private static void Esperar(Func<bool> condicion)
        {
            var limite = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            } while (!condicion() && limite.ElapsedMilliseconds < 5000);
        }

        /// <summary>Con la ventana y el selector de verdad: el «no» lo devuelve a la empresa de antes, y con el teclado se va de la empresa al diario.</summary>
        [TestMethod]
        public void Vista_SelectorDeEmpresa() => EnSTA(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            using IDisposable contenedor = Contenedor.Sustituir(Resolutor());
            _vm = CrearVm();
            _vm.CargarAsync().GetAwaiter().GetResult();
            var vista = new DiarioContableView(_vm);
            var ventana = new Window { Content = vista, Left = -5000, Top = -5000, Width = 1600, Height = 500, ShowActivated = false, ShowInTaskbar = false };
            ventana.Show();
            try
            {
                Esperar(() => _vm.Empresas != null);
                Assert.AreEqual("empresa 1 (NUEVA VISIÓN)", _vm.TextoEmpresa);
                ComboBox lista = Hijo<ComboBox>((DependencyObject)vista.FindName("selEmpresa"));
                Assert.AreEqual("1", ((ControlesUsuario.Models.Empresa)lista.SelectedItem).empresa);

                LineaDiarioItem linea = Escribir("", "10", "");
                A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, A<bool>._)).Returns(false);
                _ = lista.Focus();
                lista.SelectedIndex = 1;
                Esperar(() => _vm.CambioEmpresa.IsCompleted && lista.SelectedIndex == 0);
                Assert.AreEqual(0, lista.SelectedIndex, "Ha dicho que no");
                Assert.AreEqual("1", _vm.Empresa);
                Assert.IsTrue(_vm.Lineas.Contains(linea));

                A.CallTo(() => _dialogos.ShowConfirmationAnswer("Líneas sin guardar", A<string>._, A<bool>._)).Returns(true);
                lista.SelectedIndex = 1;
                Esperar(() => _vm.Empresa == "3" && lista.IsKeyboardFocusWithin);
                Assert.AreEqual("3", _vm.Empresa);
                Assert.AreEqual(1, lista.SelectedIndex);
                Assert.IsTrue(lista.IsKeyboardFocusWithin, "Después de leer, el foco sigue en la empresa");
                Assert.IsTrue(lista.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next)));
                Assert.AreSame(vista.FindName("cmbDiario"), System.Windows.Input.Keyboard.FocusedElement, "Tab: al diario");
            }
            finally
            {
                ventana.Close();
            }
        });

        /// <summary>Carlos, 30/12/26: el concepto se abría cortado.</summary>
        [TestMethod]
        public void Vista_EnElConceptoCabenSus50Caracteres() => EnSTA(() =>
        {
            using IDisposable contenedor = Contenedor.Sustituir(Resolutor());
            var vista = new DiarioContableView(CrearVm());
            DataGrid rejilla = Rejilla(vista);
            string concepto = "N/PAGO FACTURA NV2620252 DE LA CLIENTA MARIA LOPEZ".PadRight(50, 'X');
            Assert.AreEqual(50, concepto.Length);
            var texto = new System.Windows.Media.FormattedText(concepto, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new System.Windows.Media.Typeface("Segoe UI"), 12, System.Windows.Media.Brushes.Black, 1);
            Assert.IsTrue(rejilla.Columns.Single(c => c.SortMemberPath == "Concepto").Width.Value >= texto.Width + 8, $"El texto mide {texto.Width:0}");
        });

        private static T Hijo<T>(DependencyObject desde) where T : DependencyObject
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(desde); i++)
            {
                DependencyObject hijo = System.Windows.Media.VisualTreeHelper.GetChild(desde, i);
                if ((hijo as T ?? Hijo<T>(hijo)) is T encontrado)
                {
                    return encontrado;
                }
            }
            return null!;
        }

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
            using IDisposable contenedor = Contenedor.Sustituir(Resolutor());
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
            using IDisposable contenedor = Contenedor.Sustituir(Resolutor());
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
            IResolutorNesto resolutor = Resolutor();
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
            using IDisposable contenedor = Contenedor.Sustituir(Resolutor());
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

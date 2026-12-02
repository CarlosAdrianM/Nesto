using ControlesUsuario.Dialogs;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;

namespace Producto.Tests
{
    /// <summary>
    /// 02/12/26 (Carlos): «Descartar esta reposición…» en «Enviar reposición» (DELETE api/Reposiciones/EnPreparacion). Caso: una
    /// reposición especial de Alcobendas a Algete que la tienda dejó para otro día y no dejaba hacer la puntual. Motivo obligatorio y,
    /// si está a medias, una segunda confirmación con casilla.
    /// </summary>
    [TestClass]
    public class EnviarReposicionDescartarTests
    {
        private IServicioEnvioReposiciones _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private IConfiguracion _configuracion = null!;
        private EnviarReposicionViewModel _vm = null!;
        private ParametrosDialogo? _parametrosMotivo;
        private ParametrosDialogo? _parametrosCasilla;

        private static ReposicionEnPreparacion Reposicion(bool? puedeDescartar = true, bool aMedias = false, string? resumen = null) => new()
        {
            Empresa = "1",
            Origen = "ALC",
            Destino = "ALG",
            PuedeDescartar = puedeDescartar,
            AMedias = aMedias,
            ResumenAMedias = resumen,
            Lineas = new List<LineaReposicionEnPreparacion>
            {
                new() { NumeroOrden = 101, Producto = "17404", Nombre = "Cera", CodigoBarras = "8411", Cantidad = 3, StockOrigen = 7 },
                new() { NumeroOrden = 102, Producto = "40057", Nombre = "Banda", CodigoBarras = "8422", Cantidad = 2, StockOrigen = 4 }
            }
        };

        [TestInitialize]
        public void Preparar()
        {
            _servicio = A.Fake<IServicioEnvioReposiciones>();
            _dialogos = A.Fake<IServicioDialogos>();
            _configuracion = A.Fake<IConfiguracion>();
            _parametrosMotivo = null;
            _parametrosCasilla = null;
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.AlmacenPedidoVta)).Returns("ALC");
            A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, "ALC")).Returns(Reposicion());
            A.CallTo(() => _servicio.PuedeRellenarManual()).Returns(true);
            A.CallTo(() => _servicio.LeerEstadoPuntual(A<string>._, A<string>._))
                .Returns(new EstadoReposicionPuntual { Situacion = EstadoReposicionPuntual.ABIERTA, SePuede = true });
            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._))
                .Returns(new ResultadoDescartarReposicion { Origen = "ALC", Destino = "ALG", Mensaje = "Reposición de Alcobendas a Algete descartada: 2 líneas, 5 unidades." });
            ElMotivoEs("La tienda la deja para otro día");
            LaCasilla(marcada: true);
            _vm = new EnviarReposicionViewModel(_servicio, _dialogos, _configuracion, A.Fake<ISonidosLector>(), A.Fake<IServicioNavegacion>(), _ => { });
        }

        private void ElMotivoEs(string? motivo)
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(MotivoObligatorioDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .ReturnsLazily((string _, ParametrosDialogo p) =>
                {
                    _parametrosMotivo = p;
                    return Task.FromResult(motivo == null
                        ? new ResultadoDialogo(ResultadoBoton.Cancel)
                        : new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO, motivo } }));
                });
        }

        private void LaCasilla(bool marcada)
        {
            A.CallTo(() => _dialogos.ShowDialogAsync(ConfirmacionCasillaDialogViewModel.NOMBRE, A<ParametrosDialogo>._))
                .ReturnsLazily((string _, ParametrosDialogo p) =>
                {
                    _parametrosCasilla = p;
                    return Task.FromResult(new ResultadoDialogo(marcada ? ResultadoBoton.OK : ResultadoBoton.Cancel));
                });
        }

        private void LaReposicionYaNoEsta()
            => A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, "ALC")).Returns(Task.FromResult<ReposicionEnPreparacion>(null!));

        // ------------------------------------------------------------------ visible o no

        [TestMethod]
        public async Task ConPuedeDescartar_SeVeElBoton()
        {
            await _vm.CargarAsync();

            Assert.IsTrue(_vm.MostrarDescartar);
            Assert.IsTrue(_vm.DescartarCommand.CanExecute(null));
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(null, DisplayName = "API anterior: sin PuedeDescartar")]
        public async Task SinPuedeDescartar_SinBoton(bool? puede)
        {
            A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, "ALC")).Returns(Reposicion(puedeDescartar: puede));

            await _vm.CargarAsync();

            Assert.IsFalse(_vm.MostrarDescartar);
            Assert.IsFalse(_vm.DescartarCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task SinReposicionEnPreparacion_SinBoton()
        {
            LaReposicionYaNoEsta();

            await _vm.CargarAsync();

            Assert.IsFalse(_vm.MostrarDescartar);
        }

        [TestMethod]
        public void ApiVieja_ElJsonSinPuedeDescartar_EsNull()
        {
            var leida = Newtonsoft.Json.JsonConvert.DeserializeObject<ReposicionEnPreparacion>("{\"Origen\":\"ALC\",\"Lineas\":[]}");

            Assert.IsNull(leida!.PuedeDescartar);
        }

        // ------------------------------------------------------------------ motivo obligatorio

        [TestMethod]
        public async Task SinMotivo_Cancelado_NoLlama()
        {
            ElMotivoEs(null);
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._)).MustNotHaveHappened();
            Assert.IsTrue(_vm.HayReposicion);
        }

        [TestMethod]
        public async Task MotivoEnBlanco_NoLlama()
        {
            ElMotivoEs("   ");
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task ElDialogo_DiceQueSeDescartaYPideElMotivoConCancelarPorDefecto()
        {
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            Assert.IsNotNull(_parametrosMotivo);
            string mensaje = _parametrosMotivo!.GetValue<string>(MotivoObligatorioDialogViewModel.PARAMETRO_MENSAJE);
            StringAssert.Contains(mensaje, "de ALC a ALG");
            StringAssert.Contains(mensaje, "2 productos, 5 unidades");
            Assert.AreEqual("Descartar", _parametrosMotivo.GetValue<string>(MotivoObligatorioDialogViewModel.PARAMETRO_TEXTO_ACEPTAR));
            Assert.AreEqual(500, _parametrosMotivo.GetValue<int>(MotivoObligatorioDialogViewModel.PARAMETRO_LONGITUD_MAXIMA));
        }

        [TestMethod]
        public void DialogoMotivo_SoloSeAceptaConMotivo()
        {
            var dialogo = new MotivoObligatorioDialogViewModel();
            ResultadoDialogo? cerrado = null;
            dialogo.RequestClose += r => cerrado = r;
            dialogo.OnDialogOpened(new ParametrosDialogo { { MotivoObligatorioDialogViewModel.PARAMETRO_LONGITUD_MAXIMA, 10 } });

            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null));
            dialogo.Motivo = "   ";
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null));
            dialogo.Motivo = "12345678901";
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null), "pasa del máximo");
            dialogo.Motivo = "  otro día ";
            Assert.IsTrue(dialogo.AceptarCommand.CanExecute(null));

            dialogo.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, cerrado!.Result);
            Assert.AreEqual("otro día", cerrado.Parameters.GetValue<string>(MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO));
        }

        [TestMethod]
        public void DialogoCasilla_SoloSeAceptaMarcandoLa_YEmpiezaSinMarcar()
        {
            var dialogo = new ConfirmacionCasillaDialogViewModel { Confirmado = true };
            ResultadoDialogo? cerrado = null;
            dialogo.RequestClose += r => cerrado = r;
            dialogo.OnDialogOpened(new ParametrosDialogo
            {
                { ConfirmacionCasillaDialogViewModel.PARAMETRO_TEXTO_CASILLA, EnviarReposicionViewModel.TEXTO_CASILLA_A_MEDIAS },
                { ConfirmacionCasillaDialogViewModel.PARAMETRO_TEXTO_ACEPTAR, "Descartar de todos modos" }
            });

            Assert.IsFalse(dialogo.Confirmado);
            Assert.IsFalse(dialogo.AceptarCommand.CanExecute(null));
            dialogo.Confirmado = true;
            Assert.IsTrue(dialogo.AceptarCommand.CanExecute(null));
            dialogo.AceptarCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, cerrado!.Result);
            Assert.AreEqual("Descartar de todos modos", dialogo.TextoAceptar);
        }

        // ------------------------------------------------------------------ sin nada leído: una sola confirmación

        [TestMethod]
        public async Task SinNadaLeido_UnaSolaConfirmacion_MandaCeroLeidoYSinConfirmarAMedias()
        {
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            A.CallTo(() => _servicio.Descartar("1", "ALC", "La tienda la deja para otro día", false, 0, 0)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowDialogAsync(ConfirmacionCasillaDialogViewModel.NOMBRE, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        // ------------------------------------------------------------------ manda lo leído y doble confirmación con casilla

        [TestMethod]
        public async Task ConAlgoLeido_PideLaCasilla_YMandaLoLeidoConConfirmarAMedias()
        {
            await _vm.CargarAsync();
            _vm.LeerCommand.Execute("8411");
            _vm.LeerCommand.Execute("8411");
            _vm.LeerCommand.Execute("8422");

            await _vm.DescartarAsync();

            Assert.IsNotNull(_parametrosCasilla, "Segunda confirmación");
            StringAssert.Contains(_parametrosCasilla!.GetValue<string>(ConfirmacionCasillaDialogViewModel.PARAMETRO_MENSAJE), "leídos 2 productos (3 unidades)");
            Assert.AreEqual(EnviarReposicionViewModel.TEXTO_CASILLA_A_MEDIAS, _parametrosCasilla.GetValue<string>(ConfirmacionCasillaDialogViewModel.PARAMETRO_TEXTO_CASILLA));
            Assert.AreEqual("Descartar de todos modos", _parametrosCasilla.GetValue<string>(ConfirmacionCasillaDialogViewModel.PARAMETRO_TEXTO_ACEPTAR));
            A.CallTo(() => _servicio.Descartar("1", "ALC", "La tienda la deja para otro día", true, 2, 3)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ConAlgoLeido_SinMarcarLaCasilla_NoLlama()
        {
            LaCasilla(marcada: false);
            await _vm.CargarAsync();
            _vm.LeerCommand.Execute("8411");

            await _vm.DescartarAsync();

            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._)).MustNotHaveHappened();
            Assert.IsTrue(_vm.HayReposicion);
            Assert.AreEqual(1, _vm.Lineas[0].Leidas, "Lo leído sigue ahí");
        }

        [TestMethod]
        public async Task ElGetDiceAMedias_PideLaCasillaConSuResumen()
        {
            A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, "ALC")).Returns(Reposicion(aMedias: true, resumen: "1 de 2 líneas ya está bajada a 0."));
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            StringAssert.Contains(_parametrosCasilla!.GetValue<string>(ConfirmacionCasillaDialogViewModel.PARAMETRO_MENSAJE), "1 de 2 líneas ya está bajada a 0");
            A.CallTo(() => _servicio.Descartar("1", "ALC", A<string>._, true, 0, 0)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task La409AMediasDeLaApi_EnsenaSuTextoConLaCasilla_YReenviaConfirmando()
        {
            A.CallTo(() => _servicio.Descartar("1", "ALC", A<string>._, false, 0, 0)).Throws(new ReposicionAMediasException(new ConflictoReposicionAMedias
            {
                Codigo = ConflictoReposicionAMedias.CODIGO,
                Message = "Esta reposición está a medio preparar: 1 de 2 líneas ya está bajada a 0. Si la descarta, se pierde lo ya preparado. Confírmelo expresamente."
            }));
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            StringAssert.StartsWith(_parametrosCasilla!.GetValue<string>(ConfirmacionCasillaDialogViewModel.PARAMETRO_MENSAJE), "Esta reposición está a medio preparar: 1 de 2 líneas");
            A.CallTo(() => _servicio.Descartar("1", "ALC", "La tienda la deja para otro día", true, 0, 0)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task La409AMediasDeLaApi_SinMarcarLaCasilla_NoReenvia()
        {
            LaCasilla(marcada: false);
            A.CallTo(() => _servicio.Descartar("1", "ALC", A<string>._, false, 0, 0)).Throws(new ReposicionAMediasException(new ConflictoReposicionAMedias
            {
                Codigo = ConflictoReposicionAMedias.CODIGO,
                Message = "Esta reposición está a medio preparar."
            }));
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, true, A<int>._, A<int>._)).MustNotHaveHappened();
            Assert.IsTrue(_vm.HayReposicion);
        }

        // ------------------------------------------------------------------ errores

        [TestMethod]
        public async Task El409DeHaCambiado_EnsenaSuTextoYNoTocaLaPantalla()
        {
            const string cambio = "La reposición de Alcobendas ha cambiado mientras tanto: vuelva a cargarla.";
            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._))
                .Throws(new EnvioReposicionException(cambio, 409));
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            A.CallTo(() => _dialogos.ShowError(cambio)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(cambio, _vm.Mensaje);
            Assert.IsTrue(_vm.HayReposicion);
            A.CallTo(() => _dialogos.ShowDialogAsync(ConfirmacionCasillaDialogViewModel.NOMBRE, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task El403_SeDiceDeUsted()
        {
            const string prohibido = "Solo la tienda que la prepara, Almacén y Dirección pueden descartar esta reposición.";
            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._))
                .Throws(new EnvioReposicionException(prohibido, 403));
            await _vm.CargarAsync();

            await _vm.DescartarAsync();

            Assert.AreEqual(prohibido, _vm.Mensaje);
            Assert.IsTrue(_vm.HayReposicion);
        }

        // ------------------------------------------------------------------ después de descartar

        [TestMethod]
        public async Task TrasDescartar_EnsenaElMensaje_VaciaLaPantallaYLoLeido_YRefrescaLaPuntual()
        {
            await _vm.CargarAsync();
            _vm.LeerCommand.Execute("8411");
            Assert.IsFalse(_vm.PuedeEmpezarPuntual, "Con la reposición en preparación no se puede hacer la puntual");
            A.CallTo(() => _servicio.Descartar(A<string>._, A<string>._, A<string>._, A<bool>._, A<int>._, A<int>._))
                .Invokes(() => LaReposicionYaNoEsta())
                .Returns(new ResultadoDescartarReposicion { Mensaje = "Reposición de Alcobendas a Algete descartada: 2 líneas, 5 unidades." });
            Fake.ClearRecordedCalls(_servicio);

            await _vm.DescartarAsync();

            Assert.AreEqual("Reposición de Alcobendas a Algete descartada: 2 líneas, 5 unidades.", _vm.Mensaje);
            A.CallTo(() => _dialogos.ShowNotification(EnviarReposicionViewModel.TITULO_DESCARTAR, "Reposición de Alcobendas a Algete descartada: 2 líneas, 5 unidades."))
                .MustHaveHappenedOnceExactly();
            Assert.IsFalse(_vm.HayReposicion);
            Assert.AreEqual(0, _vm.Lineas.Count);
            Assert.IsFalse(_vm.MostrarDescartar);
            A.CallTo(() => _servicio.LeerEstadoPuntual(A<string>._, "ALC")).MustHaveHappened();
            Assert.IsTrue(_vm.PuedeEmpezarPuntual, "La puntual queda disponible sin salir de la pantalla");

            // Si vuelve una reposición con las mismas líneas, lo leído antes no reaparece
            A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, "ALC")).Returns(Reposicion());
            await _vm.CargarAsync();
            Assert.AreEqual(0, _vm.Lineas[0].Leidas);
        }

        // ------------------------------------------------------------------ el servicio

        [TestMethod]
        public void Servicio_UrlDescartar_LlevaTodoEnLaConsulta()
        {
            string url = ServicioEnvioReposiciones.UrlDescartar("1", "ALC", " La tienda la deja para otro día ", false, 12, 37);

            Assert.AreEqual("Reposiciones/EnPreparacion?origen=ALC&empresa=1&motivo=La%20tienda%20la%20deja%20para%20otro%20d%C3%ADa" +
                "&confirmarAMedias=false&productosLeidos=12&unidadesLeidas=37", url);
        }
    }
}

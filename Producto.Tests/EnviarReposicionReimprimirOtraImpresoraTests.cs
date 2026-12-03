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
    /// Novedades 1535, 1581 y 1583 (NestoAPI 03/12/26): «no sale la etiqueta de bulto». La API la manda y Windows la da por impresa,
    /// pero la impresora no saca nada. Al reimprimir se puede elegir otra impresora (por defecto la del usuario) y solo un bulto (por
    /// defecto todos), en los tres «Reimprimir» de la pantalla. Con una API anterior (GET Bultos/Impresoras da 404) todo va como antes.
    /// </summary>
    [TestClass]
    public class EnviarReposicionReimprimirOtraImpresoraTests
    {
        private const string ALCOBENDAS = @"\\RDS2016\etiquetasalc";
        private const string ALGETE = @"\\RDS2016\etiquetas";
        private const string MENSAJE = @"1 etiqueta mandada a \\RDS2016\etiquetas. Si no sale, revise la impresora (papel, cinta, luz roja) o elija otra y vuelva a reimprimir.";

        private IServicioEnvioReposiciones _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private IConfiguracion _configuracion = null!;
        private EnviarReposicionViewModel _vm = null!;

        private static List<ImpresoraEtiquetasBultos> Lista() => new()
        {
            new() { Almacen = "ALG", Nombre = "Algete", Impresora = ALGETE },
            new() { Almacen = "REI", Nombre = "Reina", Impresora = @"\\RDS2016\etiquetasrei" },
            new() { Almacen = "ALC", Nombre = "Alcobendas", Impresora = ALCOBENDAS, EsLaDelUsuario = true }
        };

        private static BultosReposicion Reimpresos(string traspaso, int bultos, string impresora, string? mensaje = null) => new()
        {
            Traspaso = traspaso,
            Impresora = impresora,
            Mensaje = mensaje,
            Bultos = Enumerable.Range(1, bultos).Select(b => new BultoReposicion { Codigo = $"R{traspaso}-{b}", Bulto = b, Total = bultos }).ToList()
        };

        [TestInitialize]
        public void Preparar()
        {
            _servicio = A.Fake<IServicioEnvioReposiciones>();
            _dialogos = A.Fake<IServicioDialogos>();
            _configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.AlmacenPedidoVta)).Returns("ALC");
            A.CallTo(() => _servicio.LeerEnPreparacion(A<string>._, A<string>._)).Returns(Task.FromResult<ReposicionEnPreparacion>(null!));
            A.CallTo(() => _servicio.PuedeRellenarManual()).Returns(false);
            A.CallTo(() => _servicio.LeerEnviadas(A<string>._, "ALC")).Returns(new List<ReposicionEnviada>
            {
                new() { Traspaso = 81093, Origen = "ALC", Destino = "ALG", NombreDestino = "Algete", Lineas = 3, Unidades = 7, Bultos = 3 }
            });
            A.CallTo(() => _servicio.LeerImpresorasBultos(A<string>._)).Returns(Lista());
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(true);
            _vm = new EnviarReposicionViewModel(_servicio, _dialogos, _configuracion, A.Fake<ISonidosLector>(), A.Fake<IServicioNavegacion>(), _ => { });
        }

        // ---------------------------------------------------------------- La lista

        [TestMethod]
        public void Opciones_MarcaLaSuya_YNoAnadeOtra()
        {
            List<OpcionImpresoraBultos> opciones = EnviarReposicionViewModel.OpcionesImpresorasBultos(Lista());

            Assert.AreEqual(3, opciones.Count);
            Assert.AreEqual(@"Alcobendas (\\RDS2016\etiquetasalc) · la suya", opciones[2].Texto);
            Assert.IsTrue(opciones[2].EsLaDelUsuario);
            Assert.AreEqual(@"Algete (\\RDS2016\etiquetas)", opciones[0].Texto);
        }

        [TestMethod]
        public void Opciones_SinLaDelUsuario_EmpiezaPorLaDeSuUsuario()
        {
            List<ImpresoraEtiquetasBultos> lista = Lista();
            lista[2].EsLaDelUsuario = false;

            List<OpcionImpresoraBultos> opciones = EnviarReposicionViewModel.OpcionesImpresorasBultos(lista);

            Assert.AreEqual(4, opciones.Count);
            Assert.AreEqual(EnviarReposicionViewModel.TEXTO_LA_DE_SU_USUARIO, opciones[0].Texto);
            Assert.IsNull(opciones[0].Impresora);
            Assert.IsTrue(opciones[0].EsLaDelUsuario);
        }

        [TestMethod]
        public void Opciones_SinRuta_ORepetidas_NoSalen()
        {
            var lista = new List<ImpresoraEtiquetasBultos>
            {
                null!,
                new() { Nombre = "Sin ruta", Impresora = "  " },
                new() { Nombre = "Algete", Impresora = ALGETE, EsLaDelUsuario = true },
                new() { Nombre = "Algete otra vez", Impresora = @" \\rds2016\ETIQUETAS " }
            };

            List<OpcionImpresoraBultos> opciones = EnviarReposicionViewModel.OpcionesImpresorasBultos(lista);

            Assert.AreEqual(1, opciones.Count);
            Assert.AreEqual(ALGETE, opciones[0].Impresora);
        }

        [TestMethod]
        public void Opciones_ApiAnteriorOVacia_NoSeOfreceElegir()
        {
            Assert.AreEqual(0, EnviarReposicionViewModel.OpcionesImpresorasBultos(null!).Count);
            Assert.AreEqual(0, EnviarReposicionViewModel.OpcionesImpresorasBultos(new List<ImpresoraEtiquetasBultos>()).Count);
        }

        [TestMethod]
        public async Task Cargar_ConLista_SeOfreceElegirYEstaLaSuya()
        {
            await _vm.CargarAsync();

            Assert.IsTrue(_vm.PuedeElegirImpresoraBultos);
            Assert.AreEqual(ALCOBENDAS, _vm.ImpresoraBultos.Impresora);
            Assert.IsTrue(string.IsNullOrEmpty(_vm.BultoReimprimir));
        }

        [TestMethod]
        public async Task Cargar_DesdeAlgete_TambienSeOfreceElegir()
        {
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.AlmacenPedidoVta)).Returns("ALG");

            await _vm.CargarAsync();

            Assert.IsTrue(_vm.PuedeElegirImpresoraBultos);
        }

        [TestMethod]
        public async Task Cargar_OtraVez_ConservaLaElegida()
        {
            await _vm.CargarAsync();
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);

            await _vm.CargarAsync();

            Assert.AreEqual(ALGETE, _vm.ImpresoraBultos.Impresora);
        }

        // ---------------------------------------------------------------- API anterior: como siempre

        [TestMethod]
        public async Task ApiAnterior_NoSeOfreceElegir_YReimprimeComoSiempre()
        {
            A.CallTo(() => _servicio.LeerImpresorasBultos(A<string>._)).Returns(Task.FromResult<List<ImpresoraEtiquetasBultos>>(null!));
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198")).Returns(Reimpresos("81198", 2, "Zebra tienda"));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.BultoReimprimir = "2"; // no se ve: no cuenta

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            Assert.IsFalse(_vm.PuedeElegirImpresoraBultos);
            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, A<string>._, A<int?>._, A<string>._)).MustNotHaveHappened();
            Assert.AreEqual("Etiquetas de la reposición 81198 reimpresas (2 bultos) en Zebra tienda.", _vm.Mensaje);
        }

        [TestMethod]
        public async Task LaSuyaYTodos_LaLlamadaDeSiempre()
        {
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198")).Returns(Reimpresos("81198", 2, ALCOBENDAS, MENSAJE));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198")).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, A<string>._, A<int?>._, A<string>._)).MustNotHaveHappened();
            Assert.AreEqual(MENSAJE, _vm.Mensaje, "El Mensaje de la API, tal cual");
        }

        // ---------------------------------------------------------------- Otra impresora y un bulto

        [TestMethod]
        public async Task PorNumero_OtraImpresoraYUnBulto_LosManda()
        {
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._)).Returns(Reimpresos("81198", 1, ALGETE, MENSAJE));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);
            _vm.BultoReimprimir = " 2 ";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198", 2, ALGETE)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(MENSAJE, _vm.Mensaje);
            Assert.AreEqual("2", _vm.BultoReimprimir.Trim(), "Se queda el bulto por si hay que probar en otra impresora");
        }

        [TestMethod]
        public async Task PorNumero_ConLaEtiquetaDelBulto_NoPierdeElBulto()
        {
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._)).Returns(Reimpresos("81198", 1, ALCOBENDAS, MENSAJE));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "R81198";
            _vm.BultoReimprimir = "3";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198", 3, null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual("81198", _vm.NumeroReimprimirBultos);
        }

        [TestMethod]
        public async Task Enviadas_OtraImpresora_TodosLosBultos()
        {
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81093", A<int?>._, A<string>._)).Returns(Reimpresos("81093", 3, ALGETE, MENSAJE));
            await _vm.CargarAsync();
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);

            await _vm.ReimprimirBultosEnviadaCommand.ExecuteAsync(_vm.Enviadas[0]);

            A.CallTo(() => _servicio.ReimprimirBultos("1", "81093", null, ALGETE)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(MENSAJE, _vm.Mensaje);
        }

        [TestMethod]
        public async Task CambiarDeReposicion_VuelveATodos()
        {
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.BultoReimprimir = "2";

            _vm.NumeroReimprimirBultos = "81200";

            Assert.IsNull(_vm.BultoReimprimir);
        }

        [TestMethod]
        [DataRow("abc")]
        [DataRow("0")]
        [DataRow("51")]
        [DataRow("-1")]
        [DataRow("R81198-2")]
        public async Task BultoQueNoVale_NoLlamaYLoDice(string texto)
        {
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.BultoReimprimir = texto;

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, A<string>._, A<int?>._, A<string>._)).MustNotHaveHappened();
            Assert.AreEqual(EnviarReposicionViewModel.TextoBultoNoValido(texto), _vm.Mensaje);
            StringAssert.Contains(_vm.Mensaje, "déjelo vacío para reimprimir todos");
        }

        // ---------------------------------------------------------------- Errores con su texto

        [TestMethod]
        public async Task BultoQueNoTiene_ElTextoDeLaApi_NoElGenerico()
        {
            const string texto = "La reposición 81198 no tiene el bulto 4: tiene 3 bultos.";
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._)).ThrowsAsync(new EnvioReposicionException(texto, 404));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.BultoReimprimir = "4";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            Assert.AreEqual(texto, _vm.Mensaje);
            A.CallTo(() => _dialogos.ShowError(texto)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task ImpresoraQueNoVale_ElTextoDeLaApi()
        {
            const string texto = @"La impresora \\RDS2016\etiquetas no es válida. Elíjala de la lista.";
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._)).ThrowsAsync(new EnvioReposicionException(texto, 400));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            Assert.AreEqual(texto, _vm.Mensaje);
            A.CallTo(() => _dialogos.ShowError(texto)).MustHaveHappenedOnceExactly();
            Assert.IsFalse(_vm.PuedeReimprimirEtiquetas, "Un 400 no es un fallo de la impresora");
        }

        [TestMethod]
        public async Task FallaLaImpresora_ElReintentoVaALaElegida()
        {
            const string fallo = @"No se han podido reimprimir las etiquetas de la reposición 81198 en \\RDS2016\etiquetas: no responde. Pruebe otra vez o elija otra impresora.";
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._))
                .Throws(new EnvioReposicionException(fallo, 502)).Once()
                .Then.Returns(Reimpresos("81198", 1, ALGETE, MENSAJE));
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);
            _vm.BultoReimprimir = "1";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            A.CallTo(() => _dialogos.ShowConfirmationAsync(EnviarReposicionViewModel.TITULO_ETIQUETAS, A<string>.That.Contains("no responde")))
                .MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198", 1, ALGETE)).MustHaveHappenedTwiceExactly();
            Assert.AreEqual(MENSAJE, _vm.Mensaje);
        }

        [TestMethod]
        public async Task FallaLaImpresoraYNoReintenta_DiceQuePuedeElegirOtra()
        {
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198"))
                .ThrowsAsync(new EnvioReposicionException("No se han podido reimprimir las etiquetas de la reposición 81198.", 502));
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(false);
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";

            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);

            StringAssert.EndsWith(_vm.Mensaje, "o elija otra impresora abajo.");
            Assert.IsTrue(_vm.PuedeReimprimirEtiquetas);
        }

        [TestMethod]
        public async Task ReimprimirEtiquetas_TrasElFallo_VaALaElegida()
        {
            // El fallo al crear los bultos de la recién enviada deja «Reimprimir etiquetas» arriba: también usa la elegida
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198"))
                .ThrowsAsync(new EnvioReposicionException("La impresora no responde.", 502));
            A.CallTo(() => _servicio.ReimprimirBultos(A<string>._, "81198", A<int?>._, A<string>._)).Returns(Reimpresos("81198", 2, ALGETE, MENSAJE));
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(false);
            await _vm.CargarAsync();
            _vm.NumeroReimprimirBultos = "81198";
            await _vm.ReimprimirBultosPorNumeroCommand.ExecuteAsync(null);
            Assert.IsTrue(_vm.PuedeReimprimirEtiquetas);
            _vm.ImpresoraBultos = _vm.ImpresorasBultos.First(o => o.Impresora == ALGETE);

            await _vm.ReimprimirEtiquetasCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.ReimprimirBultos("1", "81198", null, ALGETE)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(MENSAJE, _vm.Mensaje);
            Assert.IsFalse(_vm.PuedeReimprimirEtiquetas);
        }

        // ---------------------------------------------------------------- Textos

        [TestMethod]
        public void TextoMensajeApi_SinMensaje_Null_YConAvisos_LosAnade()
        {
            Assert.IsNull(EnviarReposicionViewModel.TextoMensajeApi(Reimpresos("81198", 1, ALGETE)));
            Assert.IsNull(EnviarReposicionViewModel.TextoMensajeApi(null!));
            BultosReposicion conAvisos = Reimpresos("81198", 1, ALGETE, " " + MENSAJE + " ");
            conAvisos.Avisos = new List<string> { " Aviso. ", "" };
            Assert.AreEqual(MENSAJE + " Aviso.", EnviarReposicionViewModel.TextoMensajeApi(conAvisos));
        }

        [TestMethod]
        [DataRow(null, true, null)]
        [DataRow("  ", true, null)]
        [DataRow("2", true, 2)]
        [DataRow(" 50 ", true, 50)]
        [DataRow("51", false, null)]
        [DataRow("dos", false, null)]
        public void LeerBulto(string texto, bool vale, int? esperado)
        {
            Assert.AreEqual(vale, EnviarReposicionViewModel.LeerBulto(texto, out int? bulto));
            Assert.AreEqual(esperado, bulto);
        }
    }
}

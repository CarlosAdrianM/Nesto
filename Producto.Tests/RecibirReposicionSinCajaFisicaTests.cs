using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Services;
using Nesto.Infrastructure.Shared;
using Nesto.Modules.Producto;
using Nesto.Modules.Producto.ViewModels;
using Newtonsoft.Json;

namespace Producto.Tests
{
    /// <summary>
    /// NestoAPI#645 (decisión de Carlos, 02/12/26): la reposición que se quedó sin caja física (todo su contenido llegó en la caja
    /// de otra y se movió a esta con «Contarlo en la …») se termina sin leer su etiqueta. Lo dice el GET de la reposición
    /// (SinCajaFisica y TextoSinCajaFisica); sin el campo (API anterior), todo como siempre.
    /// </summary>
    [TestClass]
    public class RecibirReposicionSinCajaFisicaTests
    {
        private const string TEXTO_SERVIDOR = "Esta reposición no tiene caja propia: todo su contenido llegó en la caja de la reposición 81011. " +
                                              "Se puede terminar sin leer su etiqueta.";
        private const string AVISO_TERMINADA = "Terminada sin leer su etiqueta: todo su contenido llegó en la caja de la reposición 81011.";

        private IServicioRecepcionReposiciones _servicio = null!;
        private IServicioDialogos _dialogos = null!;
        private IConfiguracion _configuracion = null!;
        private ISonidosLector _sonidos = null!;
        private RecibirReposicionViewModel _vm = null!;
        private TerminarRecepcionReposicion? _terminada;

        private static RecepcionReposicion Reposicion(bool sinCajaFisica, string? texto = TEXTO_SERVIDOR) => new()
        {
            Tipo = "REPO",
            Documento = "81010",
            Titulo = "Reposición 81010",
            PuedeTerminar = true,
            SeTerminaDesdeAqui = true,
            ExigeEtiqueta = true,
            Bultos = 1,
            SinCajaFisica = sinCajaFisica,
            TextoSinCajaFisica = sinCajaFisica ? texto : null,
            ContenidoEnReposiciones = sinCajaFisica ? new List<string> { "81011" } : null,
            Lineas = new List<LineaRecepcionReposicion>
            {
                new() { Producto = "17404", Descripcion = "Cera", CodigoBarras = "8411", Cantidad = 2 }
            }
        };

        [TestInitialize]
        public void Preparar()
        {
            _servicio = A.Fake<IServicioRecepcionReposiciones>();
            _dialogos = A.Fake<IServicioDialogos>();
            _configuracion = A.Fake<IConfiguracion>();
            _sonidos = A.Fake<ISonidosLector>();
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.AlmacenPedidoVta)).Returns("ALC");
            A.CallTo(() => _servicio.LeerPendientes(A<string>._, "ALC")).Returns(new List<RecepcionPendiente>
            {
                new() { Tipo = "REPO", Documento = "81010", Titulo = "Reposición 81010", Lineas = 1, Unidades = 2 },
                new() { Tipo = "REPO", Documento = "81011", Titulo = "Reposición 81011", Lineas = 1, Unidades = 2 }
            });
            A.CallTo(() => _servicio.Terminar(A<string>._, "ALC", A<string>._, A<TerminarRecepcionReposicion>._))
                .ReturnsLazily((string _, string _, string documento, TerminarRecepcionReposicion t) =>
                {
                    _terminada = t;
                    return Task.FromResult(new ResultadoRecepcionReposicion
                    {
                        Documento = documento,
                        SinCajaFisica = true,
                        Avisos = new List<string> { AVISO_TERMINADA }
                    });
                });
            A.CallTo(() => _dialogos.ShowConfirmationAsync(A<string>._, A<string>._)).Returns(true);
            _terminada = null;
            _vm = new RecibirReposicionViewModel(_servicio, _dialogos, _configuracion, _sonidos, A.Fake<IServicioNavegacion>(), _ => { });
        }

        private void ConLaReposicion(RecepcionReposicion recepcion)
            => A.CallTo(() => _servicio.LeerRecepcion(A<string>._, "ALC", "81010")).Returns(recepcion);

        private async Task AbrirAsync()
        {
            await _vm.CargarAsync();
            await _vm.ElegirCommand.ExecuteAsync(_vm.Pendientes[0]);
        }

        [TestMethod]
        public async Task Abrir_SinCajaFisica_NoPideLaEtiquetaYEnsenaLaBanda()
        {
            ConLaReposicion(Reposicion(sinCajaFisica: true));

            await AbrirAsync();

            Assert.IsTrue(_vm.SinCajaFisica);
            Assert.AreEqual(TEXTO_SERVIDOR, _vm.TextoSinCajaFisica);
            Assert.IsFalse(_vm.EsperandoEtiqueta);
            Assert.IsTrue(_vm.PuedeLeerProductos);
            Assert.IsFalse((_vm.Mensaje ?? string.Empty).Contains("Lea la etiqueta"), "No se pide la etiqueta del bulto");
        }

        [TestMethod]
        public async Task Terminar_SinCajaFisica_VaSinCodigosDeBultoYEnsenaElAvisoDeLaRespuesta()
        {
            ConLaReposicion(Reposicion(sinCajaFisica: true));
            await AbrirAsync();

            await _vm.TerminarCommand.ExecuteAsync(null);

            Assert.IsNotNull(_terminada, "Se llama a la API sin leer la etiqueta");
            Assert.AreEqual(0, _terminada!.CodigosBulto.Count);
            StringAssert.Contains(_vm.Mensaje, AVISO_TERMINADA);
            Assert.IsNull(_vm.Seleccionada);
            Assert.IsFalse(_vm.SinCajaFisica, "Terminada, la banda se va");
            Assert.IsNull(_vm.TextoSinCajaFisica);
        }

        [TestMethod]
        public async Task Abrir_SinCajaFisicaSinTexto_EnsenaUnTextoPorDefecto()
        {
            ConLaReposicion(Reposicion(sinCajaFisica: true, texto: null));

            await AbrirAsync();

            Assert.AreEqual(RecibirReposicionViewModel.TEXTO_SIN_CAJA_FISICA_POR_DEFECTO, _vm.TextoSinCajaFisica);
            Assert.IsFalse(_vm.EsperandoEtiqueta);
        }

        // API anterior (o una reposición con su caja): sin el campo, todo como hoy.
        [TestMethod]
        public async Task Abrir_SinElCampo_PideLaEtiquetaComoSiempreYNoDejaTerminar()
        {
            ConLaReposicion(JsonConvert.DeserializeObject<RecepcionReposicion>(
                "{\"Tipo\":\"REPO\",\"Documento\":\"81010\",\"Titulo\":\"Reposición 81010\",\"PuedeTerminar\":true,\"SeTerminaDesdeAqui\":true," +
                "\"ExigeEtiqueta\":true,\"Bultos\":1,\"Lineas\":[{\"Producto\":\"17404\",\"CodigoBarras\":\"8411\",\"Cantidad\":2}]}")!);

            await AbrirAsync();

            Assert.IsFalse(_vm.SinCajaFisica);
            Assert.IsNull(_vm.TextoSinCajaFisica);
            Assert.IsTrue(_vm.EsperandoEtiqueta);

            await _vm.TerminarCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.Terminar(A<string>._, A<string>._, A<string>._, A<TerminarRecepcionReposicion>._)).MustNotHaveHappened();
            Assert.AreEqual("Lea la etiqueta del bulto (R81010-n) antes de leer los productos.", _vm.Mensaje);
        }

        // El estado cambia durante la recepción (pasa a «sin caja» después de mover lecturas): vale lo del último GET.
        [TestMethod]
        public async Task VolverAAbrir_TrasQuedarseSinCaja_UsaElUltimoGet()
        {
            A.CallTo(() => _servicio.LeerRecepcion(A<string>._, "ALC", "81010"))
                .ReturnsNextFromSequence(Reposicion(sinCajaFisica: false), Reposicion(sinCajaFisica: true));
            await AbrirAsync();
            Assert.IsTrue(_vm.EsperandoEtiqueta);
            Assert.IsFalse(_vm.SinCajaFisica);

            await _vm.ElegirCommand.ExecuteAsync(_vm.Pendientes[0]);

            Assert.IsTrue(_vm.SinCajaFisica);
            Assert.IsFalse(_vm.EsperandoEtiqueta);
            Assert.AreEqual(TEXTO_SERVIDOR, _vm.TextoSinCajaFisica);
        }

        [TestMethod]
        public void Modelos_LeenLosCamposNuevosDelJson()
        {
            RecepcionReposicion recepcion = JsonConvert.DeserializeObject<RecepcionReposicion>(
                "{\"ExigeEtiqueta\":true,\"SinCajaFisica\":true,\"TextoSinCajaFisica\":\"Sin caja\",\"ContenidoEnReposiciones\":[\"81011\"]}")!;
            ResultadoRecepcionReposicion resultado = JsonConvert.DeserializeObject<ResultadoRecepcionReposicion>(
                "{\"Documento\":\"81010\",\"SinCajaFisica\":true,\"Avisos\":[\"Terminada sin leer su etiqueta: x.\"]}")!;

            Assert.IsTrue(recepcion.SinCajaFisica);
            Assert.AreEqual("Sin caja", recepcion.TextoSinCajaFisica);
            CollectionAssert.AreEqual(new[] { "81011" }, recepcion.ContenidoEnReposiciones);
            Assert.IsTrue(resultado.SinCajaFisica);
        }
    }
}

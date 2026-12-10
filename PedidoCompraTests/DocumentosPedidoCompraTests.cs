using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PedidoCompraTests
{
    /// <summary>Carlos 10/12/26: sección «Adjuntos» del detalle del pedido de compra (documentos de proveedor en el blob, corte 1).</summary>
    [TestClass]
    public class DocumentosPedidoCompraViewModelTests
    {
        private IServicioDocumentosProveedor _servicio;
        private IServicioDialogos _dialogos;
        private string _carpeta;

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IServicioDocumentosProveedor>();
            _dialogos = A.Fake<IServicioDialogos>();
            _carpeta = Path.Combine(Path.GetTempPath(), "NestoTestsDocumentosProveedor", Guid.NewGuid().ToString("N"));
            A.CallTo(() => _servicio.LeerPermisos()).Returns(Permisos("Compras"));
            A.CallTo(() => _servicio.Listar("1", 7)).Returns(new List<DocumentoProveedor> { Doc(1, "factura.pdf", true), Doc(2, "otra.pdf", false) });
        }

        [TestCleanup]
        public void Limpiar()
        {
            try { Directory.Delete(_carpeta, true); } catch (Exception) { }
        }

        private static PermisosDocumentosProveedor Permisos(params string[] ambitos) => new PermisosDocumentosProveedor
        {
            PuedeVer = ambitos.Length > 0,
            Ambitos = ambitos.ToList(),
            AmbitoPorDefecto = ambitos.FirstOrDefault(),
            PuedeSubir = ambitos.Length > 0,
            PuedeQuitar = true
        };

        private static DocumentoProveedor Doc(int id, string nombre, bool puedeQuitar) =>
            new DocumentoProveedor { Id = id, Empresa = "1", Pedido = 7, Nombre = nombre, Ambito = "Compras", PuedeQuitar = puedeQuitar };

        private DocumentosPedidoCompraViewModel CrearVm(IList<string> elegidos = null, List<string> abiertos = null)
        {
            return new DocumentosPedidoCompraViewModel(_servicio, _dialogos)
            {
                ElegirFicheros = () => elegidos ?? new List<string>(),
                AbrirFichero = r => abiertos?.Add(r),
                CarpetaTemporal = _carpeta
            };
        }

        [TestMethod]
        public async Task Cargar_ConPermiso_EsVisibleYListaLosDocumentos()
        {
            var vm = CrearVm();

            await vm.Cargar("1  ", 7);

            Assert.IsTrue(vm.Visible);
            Assert.AreEqual(2, vm.Documentos.Count);
            Assert.IsTrue(vm.HayDocumentos);
            Assert.AreEqual("Compras", vm.AmbitoElegido);
            Assert.IsFalse(vm.PuedeElegirAmbito, "Con un solo ámbito no se enseña el desplegable");
        }

        [TestMethod]
        public async Task Cargar_SinNingunAmbito_NoSeEnsenaNiSePideLaLista()
        {
            A.CallTo(() => _servicio.LeerPermisos()).Returns(Permisos());
            var vm = CrearVm();

            await vm.Cargar("1", 7);

            Assert.IsFalse(vm.Visible);
            A.CallTo(() => _servicio.Listar(A<string>._, A<int>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cargar_LaApiNoContestaLosPermisos_NoSeEnsena()
        {
            A.CallTo(() => _servicio.LeerPermisos()).Returns(Task.FromResult<PermisosDocumentosProveedor>(null));
            var vm = CrearVm();

            await vm.Cargar("1", 7);

            Assert.IsFalse(vm.Visible);
        }

        [TestMethod]
        public async Task Cargar_PedidoNuevoSinGuardar_NoSeEnsenaNiPregunta()
        {
            var vm = CrearVm();

            await vm.Cargar("1", 0);

            Assert.IsFalse(vm.Visible);
            A.CallTo(() => _servicio.LeerPermisos()).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Cargar_ElMismoPedidoDosVeces_SoloPreguntaUnaVez()
        {
            var vm = CrearVm();

            await vm.Cargar("1", 7);
            await vm.Cargar("1", 7);

            A.CallTo(() => _servicio.Listar("1", 7)).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.LeerPermisos()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Cargar_VariosAmbitos_SeEligeConElPorDefectoDeLaApi()
        {
            var permisos = Permisos("Administracion", "Compras", "Profesores");
            permisos.AmbitoPorDefecto = "Compras";
            A.CallTo(() => _servicio.LeerPermisos()).Returns(permisos);
            var vm = CrearVm();

            await vm.Cargar("1", 7);

            Assert.IsTrue(vm.PuedeElegirAmbito);
            Assert.AreEqual(3, vm.Ambitos.Count);
            Assert.AreEqual("Compras", vm.AmbitoElegido);
        }

        [TestMethod]
        public async Task Anadir_SubeConElAmbitoElegidoYLoAnadeALaLista()
        {
            A.CallTo(() => _servicio.LeerPermisos()).Returns(Permisos("Administracion", "Compras"));
            A.CallTo(() => _servicio.Subir("1", 7, A<IEnumerable<string>>._, "Compras"))
                .Returns(new List<DocumentoProveedor> { Doc(3, "nuevo.pdf", true) });
            var vm = CrearVm(new List<string> { @"C:\x\nuevo.pdf" });
            await vm.Cargar("1", 7);
            vm.AmbitoElegido = "Compras";

            await vm.AnadirCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.Subir("1", 7, A<IEnumerable<string>>.That.Matches(r => r.Single() == @"C:\x\nuevo.pdf"), "Compras"))
                .MustHaveHappenedOnceExactly();
            Assert.AreEqual(3, vm.Documentos.Count);
        }

        [TestMethod]
        public async Task Anadir_SiCancelaLaEleccion_NoSubeNada()
        {
            var vm = CrearVm(new List<string>());
            await vm.Cargar("1", 7);

            await vm.AnadirCommand.ExecuteAsync(null);

            A.CallTo(() => _servicio.Subir(A<string>._, A<int>._, A<IEnumerable<string>>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Anadir_SinPermisoDeSubir_NoSePuede()
        {
            var permisos = Permisos("Compras");
            permisos.PuedeSubir = false;
            A.CallTo(() => _servicio.LeerPermisos()).Returns(permisos);
            var vm = CrearVm(new List<string> { @"C:\x\a.pdf" });

            await vm.Cargar("1", 7);

            Assert.IsFalse(vm.AnadirCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Anadir_LaApiFalla_ElMensajeLlegaAlUsuario()
        {
            A.CallTo(() => _servicio.Subir(A<string>._, A<int>._, A<IEnumerable<string>>._, A<string>._))
                .Throws(new InvalidOperationException("No se pudo subir el documento: sin almacenamiento"));
            var vm = CrearVm(new List<string> { @"C:\x\a.pdf" });
            await vm.Cargar("1", 7);

            await vm.AnadirCommand.ExecuteAsync(null);

            A.CallTo(() => _dialogos.ShowError("No se pudo subir el documento: sin almacenamiento")).MustHaveHappenedOnceExactly();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Quitar_ConfirmaYConMotivo_LoQuitaDeLaLista()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns("  repetido ");
            var vm = CrearVm();
            await vm.Cargar("1", 7);
            var documento = vm.Documentos.First(d => d.Id == 1);

            await vm.QuitarCommand.ExecuteAsync(documento);

            A.CallTo(() => _servicio.Quitar("1", 7, 1, "repetido")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.Documentos.Count);
        }

        [TestMethod]
        public async Task Quitar_SinMotivo_NoLlamaALaApi()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(true);
            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).Returns("  ");
            var vm = CrearVm();
            await vm.Cargar("1", 7);

            await vm.QuitarCommand.ExecuteAsync(vm.Documentos.First(d => d.Id == 1));

            A.CallTo(() => _servicio.Quitar(A<string>._, A<int>._, A<int>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _dialogos.ShowError(A<string>.That.Contains("motivo"))).MustHaveHappenedOnceExactly();
            Assert.AreEqual(2, vm.Documentos.Count);
        }

        [TestMethod]
        public async Task Quitar_SiNoConfirma_NoPideMotivoNiLlama()
        {
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);
            var vm = CrearVm();
            await vm.Cargar("1", 7);

            await vm.QuitarCommand.ExecuteAsync(vm.Documentos.First(d => d.Id == 1));

            A.CallTo(() => _dialogos.GetText(A<string>._, A<string>._)).MustNotHaveHappened();
            A.CallTo(() => _servicio.Quitar(A<string>._, A<int>._, A<int>._, A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Quitar_DocumentoQueLaApiNoDejaQuitar_NoSePuede()
        {
            var vm = CrearVm();
            await vm.Cargar("1", 7);

            Assert.IsFalse(vm.QuitarCommand.CanExecute(vm.Documentos.First(d => d.Id == 2)));
        }

        [TestMethod]
        public async Task Abrir_DescargaPorLaApiYLoAbreConElVisor()
        {
            A.CallTo(() => _servicio.Descargar("1", 7, 1)).Returns(new byte[] { 1, 2, 3 });
            var abiertos = new List<string>();
            var vm = CrearVm(abiertos: abiertos);
            await vm.Cargar("1", 7);

            await vm.AbrirCommand.ExecuteAsync(vm.Documentos.First(d => d.Id == 1));

            Assert.AreEqual(1, abiertos.Count);
            Assert.AreEqual("1 - factura.pdf", Path.GetFileName(abiertos[0]));
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(abiertos[0]));
        }

        [TestMethod]
        public void GuardarTemporal_NombreConRutaOCaracteresRaros_SeQuedaEnLaCarpeta()
        {
            string ruta = DocumentosPedidoCompraViewModel.GuardarTemporal(_carpeta, 5, @"..\..\fac:tura?.pdf", new byte[] { 1 });

            Assert.AreEqual(_carpeta, Path.GetDirectoryName(ruta));
            Assert.AreEqual("5 - fac_tura_.pdf", Path.GetFileName(ruta));
        }

        [TestMethod]
        public async Task Detalle_AlCargarUnPedidoGuardado_CargaSusAdjuntos()
        {
            var vm = new DetallePedidoCompraViewModel(A.Fake<IPedidoCompraService>(), _dialogos, A.Fake<IServicioNavegacion>(), null,
                A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>(), null, _servicio);

            vm.Pedido = new PedidoCompraWrapper(new PedidoCompraDTO { Empresa = "1", Id = 7 }, A.Fake<IPedidoCompraService>());
            await vm.CargarDocumentos();

            Assert.IsTrue(vm.Documentos.Visible);
            Assert.AreEqual(2, vm.Documentos.Documentos.Count);
        }

        [TestMethod]
        public void Detalle_SinServicioDeDocumentos_LaSeccionNoSeEnsena()
        {
            var vm = new DetallePedidoCompraViewModel(A.Fake<IPedidoCompraService>(), _dialogos, A.Fake<IServicioNavegacion>(), null,
                A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());

            vm.Pedido = new PedidoCompraWrapper(new PedidoCompraDTO { Empresa = "1", Id = 7 }, A.Fake<IPedidoCompraService>());

            Assert.IsFalse(vm.Documentos.Visible);
        }
    }

    /// <summary>Carlos 10/12/26: el servicio habla con el contrato de la API de documentos de proveedor.</summary>
    [TestClass]
    public class ServicioDocumentosProveedorTests
    {
        private sealed class HandlerFalso : HttpMessageHandler
        {
            public readonly List<(HttpMethod Metodo, string Url, string Cuerpo)> Peticiones = new List<(HttpMethod, string, string)>();
            public HttpStatusCode Codigo = HttpStatusCode.OK;
            public Func<HttpContent> Respuesta = () => new StringContent("[]", Encoding.UTF8, "application/json");

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                string cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                Peticiones.Add((request.Method, Uri.UnescapeDataString(request.RequestUri.PathAndQuery), cuerpo));
                return new HttpResponseMessage(Codigo) { Content = Respuesta() };
            }
        }

        private sealed class FactoriaFalsa : IClienteApiFactory
        {
            private readonly HttpMessageHandler _handler;
            public FactoriaFalsa(HttpMessageHandler handler) { _handler = handler; }
            public HttpClient Crear() => new HttpClient(_handler, false) { BaseAddress = new Uri("http://api.test/api/") };
        }

        private HandlerFalso _handler;
        private ServicioDocumentosProveedor _servicio;

        [TestInitialize]
        public void Setup()
        {
            _handler = new HandlerFalso();
            _servicio = new ServicioDocumentosProveedor(new FactoriaFalsa(_handler));
        }

        [TestMethod]
        public async Task LeerPermisos_PideElEndpointDeLaApi()
        {
            _handler.Respuesta = () => new StringContent("{\"PuedeVer\":true,\"Ambitos\":[\"Compras\"],\"AmbitoPorDefecto\":\"Compras\",\"PuedeSubir\":true}");

            var permisos = await _servicio.LeerPermisos();

            Assert.AreEqual("/api/PedidosCompra/Adjuntos/PuedeGestionar", _handler.Peticiones[0].Url);
            Assert.IsTrue(permisos.PuedeVer);
            Assert.AreEqual("Compras", permisos.AmbitoPorDefecto);
        }

        [TestMethod]
        public async Task LeerPermisos_ApiViejaQueNoLoTiene_DevuelveNull()
        {
            _handler.Codigo = HttpStatusCode.NotFound;

            Assert.IsNull(await _servicio.LeerPermisos());
        }

        [TestMethod]
        public async Task Listar_UsaLaDireccionDelPedido()
        {
            _handler.Respuesta = () => new StringContent("[{\"Id\":4,\"Nombre\":\"f.pdf\",\"Ambito\":\"Compras\",\"PuedeQuitar\":true}]");

            var documentos = await _servicio.Listar("1 ", 7);

            Assert.AreEqual("/api/PedidosCompra/1/7/Adjuntos", _handler.Peticiones[0].Url);
            Assert.AreEqual(4, documentos.Single().Id);
            Assert.IsTrue(documentos.Single().PuedeQuitar);
        }

        [TestMethod]
        public async Task Quitar_MandaElMotivoEnLaDireccion()
        {
            await _servicio.Quitar("1", 7, 4, " está repetido ");

            Assert.AreEqual(HttpMethod.Delete, _handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/PedidosCompra/1/7/Adjuntos/4?motivo=está repetido", _handler.Peticiones[0].Url);
        }

        [TestMethod]
        public async Task Subir_MandaElFicheroYElAmbito()
        {
            string ruta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            File.WriteAllBytes(ruta, new byte[] { 1, 2 });
            try
            {
                await _servicio.Subir("1", 7, new[] { ruta }, "Compras");
            }
            finally
            {
                File.Delete(ruta);
            }

            Assert.AreEqual(HttpMethod.Post, _handler.Peticiones[0].Metodo);
            Assert.AreEqual("/api/PedidosCompra/1/7/Adjuntos", _handler.Peticiones[0].Url);
            StringAssert.Contains(_handler.Peticiones[0].Cuerpo, "name=fichero");
            StringAssert.Contains(_handler.Peticiones[0].Cuerpo, "name=ambito");
            StringAssert.Contains(_handler.Peticiones[0].Cuerpo, "Compras");
        }

        [TestMethod]
        public async Task Error_DeLaApiConMensaje_LlegaDeUsted()
        {
            _handler.Codigo = HttpStatusCode.ServiceUnavailable;
            _handler.Respuesta = () => new StringContent("{\"Codigo\":\"SIN_BLOB\",\"Mensaje\":\"El almacenamiento de documentos no está configurado.\"}");

            var ex = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => _servicio.Descargar("1", 7, 4));

            Assert.AreEqual("No se pudo descargar el documento: El almacenamiento de documentos no está configurado.", ex.Message);
        }
    }
}

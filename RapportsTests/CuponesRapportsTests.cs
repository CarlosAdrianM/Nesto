using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Rapports;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using idDescripcion = Nesto.Modulos.Rapports.RapportsModel.SeguimientoClienteDTO.idDescripcion;

namespace RapportsTests
{
    /// <summary>
    /// Sugerencia 1539 (Paloma, 01/12/26): pestaña «Cupones» junto a «Cheques regalo»: resumen por vendedor y los cupones de
    /// evento sin gastar del vendedor del desplegable, cargados al abrir la pestaña. Con 403/404/error, vacía con un aviso.
    /// </summary>
    [TestClass]
    public class CuponesRapportsTests
    {
        private IRapportService _servicio;
        private IConfiguracion _configuracion;
        private IServicioDialogos _dialogos;
        private List<string> _abiertos;

        [TestInitialize]
        public void Inicializar()
        {
            _servicio = A.Fake<IRapportService>();
            _configuracion = A.Fake<IConfiguracion>();
            _dialogos = A.Fake<IServicioDialogos>();
            _abiertos = new List<string>();
            A.CallTo(() => _servicio.CargarListaTipos()).Returns(new List<idDescripcion>
            {
                new idDescripcion("V", "Visita"),
                new idDescripcion("T", "Teléfono"),
                new idDescripcion("W", "WhatsApp")
            });
            A.CallTo(() => _servicio.CargarSugerenciasContacto(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new SugerenciasContactoRespuesta { Sugerencias = new List<ClienteProbabilidadVenta>() }));
            A.CallTo(() => _servicio.CargarVendedoresSugerencias()).Returns(Task.FromResult(new List<VendedorSugerencias>
            {
                new VendedorSugerencias { Vendedor = "ASH", Nombre = "Alberto" },
                new VendedorSugerencias { Vendedor = "JGP", Nombre = "Javier" }
            }));
            A.CallTo(() => _servicio.CargarResumenChequesRegalo()).Returns(Task.FromResult<ResumenChequesRegalo>(null));
            A.CallTo(() => _servicio.CargarResumenCupones()).Returns(Task.FromResult(Resumen()));
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._))
                .ReturnsLazily((string vendedor) => Task.FromResult(new List<CuponPendiente> { Pendiente("cliente de " + vendedor) }));
            A.CallTo(() => _servicio.cargarListaRapports(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new ObservableCollection<SeguimientoClienteDTO>()));
            A.CallTo(() => _servicio.CargarResumenVentasCliente(A<string>._, A<string>._, A<string>._))
                .Returns(Task.FromResult(new ResumenVentasClienteResponse { Datos = new List<VentaClienteResumenDTO>() }));
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.Vendedor)).Returns(Task.FromResult("ASH"));
            A.CallTo(() => _configuracion.leerParametro(A<string>._, Parametros.Claves.UltTipoSeguimientoCliente)).Returns(Task.FromResult("V"));
        }

        private static ResumenCupones Resumen() => new ResumenCupones
        {
            Vendedores = new List<ResumenCuponesVendedor>
            {
                new ResumenCuponesVendedor { Vendedor = "ASH", Nombre = "Alberto", Emitidos = 4, Pendientes = 3, Usados = 1, ImportePendiente = 60m },
                new ResumenCuponesVendedor { Vendedor = "JGP", Nombre = "Javier", Emitidos = 2, Pendientes = 1, Caducados = 1, ImportePendiente = 20m }
            },
            Total = new ResumenCuponesVendedor { Nombre = "Total", Emitidos = 6, Pendientes = 4, Usados = 1, Caducados = 1, ImportePendiente = 80m }
        };

        private static CuponPendiente Pendiente(string cliente, string telefono = "914770142/686730444") => new CuponPendiente
        {
            Codigo = "EVT-ABC",
            Cliente = cliente,
            Contacto = "0",
            Nombre = "Centro",
            Telefono = telefono,
            Estado = "Pendiente",
            SePuedeUsar = true,
            Importe = 20m,
            PedidoMinimo = 100m,
            Origen = "Evento",
            Evento = "Masterclass de color",
            FechaEvento = new DateTime(2026, 11, 20),
            ValidoDesde = new DateTime(2026, 11, 20),
            Caducidad = new DateTime(2026, 12, 20),
            DiasParaCaducar = 19
        };

        private ListaRapportsViewModel Abrir()
        {
            var vm = new ListaRapportsViewModel(A.Fake<IServicioNavegacion>(), _configuracion, _servicio,
                _dialogos, new WeakReferenceMessenger(), A.Fake<Nesto.Infrastructure.Services.IServicioSugerenciasProductos>())
            {
                AbrirConElSistema = ruta => _abiertos.Add(ruta)
            };
            vm.AlLlegar(new ParametrosNavegacion());
            vm.GrupoSubgrupoSeleccionado = string.Empty;
            return vm;
        }

        [TestMethod]
        public void Abrir_NoPideNadaDeCuponesHastaQueSeAbreLaPestana()
        {
            var vm = Abrir();

            A.CallTo(() => _servicio.CargarResumenCupones()).MustNotHaveHappened();
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.HayAvisoCupones);
        }

        [TestMethod]
        public void MostrarLaPestana_CargaElResumenYLosPendientesDelVendedorDelDesplegable_UnaSolaVez()
        {
            var vm = Abrir();

            vm.MostrandoCupones = true;

            A.CallTo(() => _servicio.CargarResumenCupones()).MustHaveHappenedOnceExactly();
            A.CallTo(() => _servicio.CargarCuponesPendientes("ASH")).MustHaveHappenedOnceExactly();
            Assert.AreEqual(3, vm.ResumenCupones.FilasConTotal.Count);
            Assert.IsTrue(vm.ResumenCupones.FilasConTotal.Last().EsTotal);
            Assert.AreEqual("cliente de ASH", vm.ListaCuponesPendientes.Single().Cliente);
            Assert.AreEqual("1 cupón sin gastar de ASH", vm.TextoCuponesPendientes);
            Assert.IsFalse(vm.IsLoadingCupones);
            Assert.IsFalse(vm.HayAvisoCupones);

            vm.MostrandoCupones = false;
            vm.MostrandoCupones = true;
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void MostrarLaPestana_SinCupones_ListaVaciaSinAviso()
        {
            A.CallTo(() => _servicio.CargarResumenCupones()).Returns(Task.FromResult(new ResumenCupones { Vendedores = new List<ResumenCuponesVendedor>() }));
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).Returns(Task.FromResult(new List<CuponPendiente>()));
            var vm = Abrir();

            vm.MostrandoCupones = true;

            Assert.AreEqual(0, vm.ListaCuponesPendientes.Count);
            Assert.AreEqual(0, vm.ResumenCupones.FilasConTotal.Count);
            Assert.AreEqual("Ningún cupón sin gastar de ASH", vm.TextoCuponesPendientes);
            Assert.IsFalse(vm.HayAvisoCupones);
        }

        [TestMethod]
        public void MostrarLaPestana_ApiSinElEndpointOSinPermiso_VaciaConElAvisoYSinVentanaDeError()
        {
            A.CallTo(() => _servicio.CargarResumenCupones()).Returns(Task.FromResult<ResumenCupones>(null));
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).Returns(Task.FromResult<List<CuponPendiente>>(null));
            var vm = Abrir();

            vm.MostrandoCupones = true;

            Assert.AreEqual(0, vm.ListaCuponesPendientes.Count);
            Assert.IsTrue(vm.HayAvisoCupones);
            Assert.AreEqual(ListaRapportsViewModel.TEXTO_CUPONES_NO_DISPONIBLES, vm.TextoAvisoCupones);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void MostrarLaPestana_SiElServicioLanza_TampocoRompe()
        {
            A.CallTo(() => _servicio.CargarResumenCupones()).ThrowsAsync(new Exception("caída"));
            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).ThrowsAsync(new Exception("caída"));
            var vm = Abrir();

            vm.MostrandoCupones = true;

            Assert.IsTrue(vm.HayAvisoCupones);
            Assert.IsFalse(vm.IsLoadingCupones);
            A.CallTo(() => _dialogos.ShowError(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void ElegirUnaFilaDelResumen_PasaAEseVendedor_ElTotalNo()
        {
            var vm = Abrir();
            vm.MostrandoCupones = true;

            vm.ResumenCuponesVendedorSeleccionado = vm.ResumenCupones.FilasConTotal.Single(f => f.Vendedor == "JGP");
            Assert.AreEqual("JGP", vm.VendedorSugerencias);
            Assert.AreEqual("cliente de JGP", vm.ListaCuponesPendientes.Single().Cliente);

            vm.ResumenCuponesVendedorSeleccionado = vm.ResumenCupones.FilasConTotal.Last();
            Assert.AreEqual("JGP", vm.VendedorSugerencias);
        }

        [TestMethod]
        public void CambiarDeVendedor_SinHaberMiradoLosCupones_NoLosPide()
        {
            var vm = Abrir();

            vm.VendedorSugerencias = "JGP";

            A.CallTo(() => _servicio.CargarCuponesPendientes(A<string>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task Llamar_CreaUnRapportDeTelefonoDeEseClienteConElVendedorDelUsuario()
        {
            var vm = Abrir();
            vm.VendedorSugerencias = "JGP";

            await vm.LlamarCuponAsync(Pendiente("37633"));

            SeguimientoClienteDTO nuevo = vm.listaRapports.Single(r => r.Id == 0);
            Assert.AreEqual("37633", nuevo.Cliente);
            Assert.AreEqual("0", nuevo.Contacto);
            Assert.AreEqual("T", nuevo.Tipo);
            Assert.AreEqual("ASH", nuevo.Vendedor);
            Assert.AreEqual(0, _abiertos.Count);
        }

        [TestMethod]
        public async Task WhatsApp_AbreElChatConElMovilYCreaUnRapportDeWhatsApp()
        {
            var vm = Abrir();

            await vm.WhatsAppCuponAsync(Pendiente("23854"));

            CollectionAssert.AreEqual(new[] { "https://wa.me/34686730444" }, _abiertos);
            Assert.AreEqual("W", vm.listaRapports.Single(r => r.Id == 0).Tipo);
        }

        [TestMethod]
        public void Textos_VigenciaImporteEventoYContacto()
        {
            var cupon = Pendiente("1");
            Assert.AreEqual("Vale hasta el 20/12 (quedan 19 días)", cupon.TextoVigencia);
            Assert.IsFalse(cupon.CaducaPronto);
            cupon.DiasParaCaducar = 7;
            Assert.IsTrue(cupon.CaducaPronto);
            cupon.DiasParaCaducar = 1;
            Assert.AreEqual("Vale hasta el 20/12 (queda 1 día)", cupon.TextoVigencia);
            cupon.DiasParaCaducar = 0;
            Assert.AreEqual("Vale hasta el 20/12 (último día)", cupon.TextoVigencia);

            cupon.AunNoVale = true;
            cupon.ValidoDesde = new DateTime(2026, 12, 5);
            Assert.AreEqual("Vale desde el 05/12", cupon.TextoVigencia);
            Assert.IsFalse(cupon.CaducaPronto, "El que aún no vale no se resalta");

            Assert.AreEqual("Cupón de 20,00 € · pedido mínimo 100,00 €", cupon.TextoImporte);
            Assert.AreEqual("Masterclass de color (20/11)", cupon.TextoEvento);
            Assert.AreEqual("Sin contacto reciente", cupon.TextoUltimoContacto);
            cupon.DiasDesdeUltimoContacto = 1;
            Assert.AreEqual("Hablasteis ayer", cupon.TextoUltimoContacto);
            Assert.AreEqual("686730444", cupon.Movil);
        }

        // ---- Servicio: 200, vacío, 403 y 404 ----

        private static RapportService Servicio(HttpStatusCode estado, string cuerpo)
        {
            var handler = new RespuestaFalsaHandler(() => new HttpResponseMessage(estado) { Content = new StringContent(cuerpo) });
            var factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") });
            return new RapportService(A.Fake<IConfiguracion>(), null, A.Fake<IServicioAutenticacion>(), factory);
        }

        [TestMethod]
        public async Task Servicio_RespuestaNormal_LeeElResumenYLosPendientes()
        {
            var resumen = await Servicio(HttpStatusCode.OK,
                "{\"Desde\":null,\"Origen\":null,\"Vendedores\":[{\"Vendedor\":\"ASH\",\"Nombre\":\"Alberto\",\"Emitidos\":3,\"Usados\":1,\"Pendientes\":2,\"ImportePendiente\":40.5}],\"Total\":{\"Nombre\":\"Total\",\"Emitidos\":3}}")
                .CargarResumenCupones();
            Assert.AreEqual(40.5m, resumen.Vendedores.Single().ImportePendiente);
            Assert.AreEqual(1, resumen.FilasConTotal.Count);

            var pendientes = await Servicio(HttpStatusCode.OK,
                "[{\"Id\":7,\"Codigo\":\"EVT-1\",\"Cliente\":\"15191\",\"Contacto\":\"0\",\"Estado\":\"AunNoVale\",\"AunNoVale\":true,\"Importe\":20,\"PedidoMinimo\":100,\"ValidoDesde\":\"2026-12-05T00:00:00\",\"Caducidad\":\"2027-01-05T00:00:00\",\"DiasParaCaducar\":35,\"FechaEmision\":\"2026-11-20T00:00:00\"}]")
                .CargarCuponesPendientes("ASH");
            Assert.AreEqual("15191", pendientes.Single().Cliente);
            Assert.AreEqual("Vale desde el 05/12", pendientes.Single().TextoVigencia);
        }

        [TestMethod]
        public async Task Servicio_RespuestaVacia_ListaVaciaYResumenNothing()
        {
            var pendientes = await Servicio(HttpStatusCode.OK, "").CargarCuponesPendientes("ASH");
            Assert.IsNotNull(pendientes);
            Assert.AreEqual(0, pendientes.Count);
            Assert.IsNull(await Servicio(HttpStatusCode.OK, "").CargarResumenCupones());
        }

        [TestMethod]
        public async Task Servicio_403Y404_Nothing()
        {
            foreach (var estado in new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.InternalServerError })
            {
                Assert.IsNull(await Servicio(estado, "{\"Message\":\"Solo puedes ver los cupones de tu vendedor\"}").CargarResumenCupones(), estado.ToString());
                Assert.IsNull(await Servicio(estado, "{\"Message\":\"x\"}").CargarCuponesPendientes("JGP"), estado.ToString());
            }
        }

        private sealed class RespuestaFalsaHandler : HttpMessageHandler
        {
            private readonly Func<HttpResponseMessage> _respuesta;

            public RespuestaFalsaHandler(Func<HttpResponseMessage> respuesta) => _respuesta = respuesta;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(_respuesta());
        }
    }
}

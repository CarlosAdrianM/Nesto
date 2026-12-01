using ControlesUsuario.Notificaciones;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ControlesUsuario.Tests
{
    /// <summary>
    /// Nesto#657 (sugerencia 1523, Carlos 01/12/26): el aviso de pedidos pendientes de autorización encima de la lista de pedidos.
    /// </summary>
    [TestClass]
    public class AvisoAutorizacionesPendientesTests
    {
        private static readonly DateTime HOY = new DateTime(2026, 12, 1, 9, 0, 0); // martes

        private IServicioAutorizacionesPendientes servicio;
        private IServicioNavegacion navegacion;
        private IConfiguracion configuracion;
        private IAvisosEnTiempoReal avisos;

        [TestInitialize]
        public void Preparar()
        {
            servicio = A.Fake<IServicioAutorizacionesPendientes>();
            navegacion = A.Fake<IServicioNavegacion>();
            configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.usuario).Returns(@"NUEVAVISION\Sancho");
            A.CallTo(() => configuracion.UsuarioSinDominio).Returns("Sancho");
            avisos = A.Fake<IAvisosEnTiempoReal>();
        }

        private AvisoAutorizacionesPendientesViewModel Crear()
            => new AvisoAutorizacionesPendientesViewModel(servicio, navegacion, configuracion, avisos, () => HOY);

        private static AutorizacionPendientePedido Solicitud(int id, string cliente, decimal importe, DateTime fecha, string solicitante = @"NUEVAVISION\Sancho",
            bool puedeAutorizar = false, bool puedeAnular = true, string estado = "Pendiente")
            => new AutorizacionPendientePedido
            {
                Id = id, Estado = estado, Empresa = "1", Cliente = cliente, Contacto = "0", NombreCliente = "PELUQUERÍA " + cliente,
                Solicitante = solicitante, NombreSolicitante = solicitante.Split('\\').Last(), FechaSolicitud = fecha, Importe = importe,
                PuedeAutorizar = puedeAutorizar, PuedeAnular = puedeAnular
            };

        /// <summary>«C2» de es-ES separa el «€» con un espacio duro.</summary>
        private static string N(string texto) => texto?.Replace(' ', ' ');

        private void Devuelve(params AutorizacionPendientePedido[] solicitudes)
            => A.CallTo(() => servicio.LeerPendientes()).Returns(Task.FromResult(solicitudes.ToList()));

        [TestMethod]
        public async Task SinPendientes_NoSeVe()
        {
            Devuelve();
            var vm = Crear();
            await vm.Activar();
            Assert.IsFalse(vm.HayPendientes);
            Assert.IsNull(vm.Titular);
        }

        [TestMethod]
        public async Task UnaMia_DiceQueEsperaAQueSeLaAutoricen_ConClienteImporteYDesdeCuando()
        {
            Devuelve(Solicitud(7, "32690", 256.28M, new DateTime(2026, 11, 27, 10, 15, 0)));
            var vm = Crear();
            await vm.Activar();
            Assert.IsTrue(vm.HayPendientes);
            Assert.IsFalse(vm.HayVarias);
            Assert.AreEqual("Tiene 1 pedido pendiente de que se lo autoricen: cliente 32690, 256,28 €, desde el viernes 27/11.", N(vm.Titular));
            Assert.AreEqual(7, vm.Unica.Id);
        }

        [TestMethod]
        public async Task UnaParaAutorizar_DiceQueLaTieneQueAutorizarYQuienLaPidio()
        {
            Devuelve(Solicitud(8, "15191", 100M, HOY.AddHours(-1), @"NUEVAVISION\Paloma", puedeAutorizar: true, puedeAnular: false));
            var vm = Crear();
            await vm.Activar();
            Assert.AreEqual("Tiene 1 pedido pendiente de que usted lo autorice: cliente 15191, 100,00 €, desde hoy, lo pidió Paloma.", N(vm.Titular));
            Assert.IsTrue(vm.Unica.ParaAutorizar);
        }

        [TestMethod]
        public async Task Varias_CuentaLasDeCadaTipo_YLaListaLlevaQuienYDesdeCuando()
        {
            Devuelve(
                Solicitud(1, "32690", 256.28M, new DateTime(2026, 11, 27)),
                Solicitud(2, "15191", 10M, HOY.AddDays(-1), @"NUEVAVISION\Paloma", puedeAutorizar: true, puedeAnular: false),
                Solicitud(3, "20000", 20M, HOY, @"NUEVAVISION\Laura", puedeAutorizar: true, puedeAnular: false));
            var vm = Crear();
            await vm.Activar();
            Assert.IsTrue(vm.HayVarias);
            Assert.IsNull(vm.Unica);
            Assert.AreEqual("Tiene 3 pedidos pendientes de autorización: 2 de que usted los autorice y 1 de que se lo autoricen.", N(vm.Titular));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, vm.Solicitudes.Select(f => f.Id).ToArray(), "de la más antigua a la más nueva");
            FilaAvisoAutorizacion segunda = vm.Solicitudes[1];
            Assert.AreEqual("Cliente 15191 · PELUQUERÍA 15191 · 10,00 € · la pidió Paloma · desde ayer", N(segunda.TextoLinea));
            Assert.AreEqual("Pendiente de que usted lo autorice", segunda.TextoQuien);
            Assert.AreEqual("Pendiente de que se lo autoricen", vm.Solicitudes[0].TextoQuien);
        }

        [TestMethod]
        public async Task VariasTodasMias_OTodasParaAutorizar()
        {
            Devuelve(Solicitud(1, "1", 1M, HOY), Solicitud(2, "2", 2M, HOY));
            var vm = Crear();
            await vm.Activar();
            Assert.AreEqual("Tiene 2 pedidos pendientes de que se los autoricen.", N(vm.Titular));

            Devuelve(Solicitud(1, "1", 1M, HOY, @"X\Otro", true, false), Solicitud(2, "2", 2M, HOY, @"X\Otro", true, false));
            await vm.CargarAsync();
            Assert.AreEqual("Tiene 2 pedidos pendientes de que usted los autorice.", N(vm.Titular));
        }

        [TestMethod]
        public async Task LasQueNoEstanPendientes_NoSalen()
        {
            Devuelve(Solicitud(1, "1", 1M, HOY, estado: "Denegada"), Solicitud(2, "2", 2M, HOY, estado: "Autorizada"));
            var vm = Crear();
            await vm.Activar();
            Assert.IsFalse(vm.HayPendientes);
        }

        [TestMethod]
        public async Task ApiSinPuedeAutorizar_SeDecidePorElSolicitante()
        {
            // API anterior a NestoAPI#909: los dos a false. La API solo devuelve las suyas y las que puede autorizar.
            Devuelve(Solicitud(1, "1", 1M, HOY, @"NUEVAVISION\sancho", false, false), Solicitud(2, "2", 2M, HOY, @"NUEVAVISION\Paloma", false, false));
            var vm = Crear();
            await vm.Activar();
            Assert.IsFalse(vm.Solicitudes.Single(f => f.Id == 1).ParaAutorizar, "la suya (sin distinguir mayúsculas ni dominio)");
            Assert.IsTrue(vm.Solicitudes.Single(f => f.Id == 2).ParaAutorizar);
        }

        [TestMethod]
        public async Task SiLaApiFalla_NoSeVeNadaYNoLanza()
        {
            A.CallTo(() => servicio.LeerPendientes()).Throws(new HttpRequestException("503"));
            var vm = Crear();
            await vm.Activar();
            Assert.IsFalse(vm.HayPendientes);
        }

        [TestMethod]
        public async Task Abrir_NavegaALaVentanaDeAutorizacionesEnEsaSolicitud()
        {
            Devuelve(Solicitud(42, "32690", 1M, HOY));
            var vm = Crear();
            await vm.Activar();
            ParametrosNavegacion parametros = null;
            A.CallTo(() => navegacion.RequestNavigate("MainRegion", NotificacionBuzon.VISTA_AUTORIZACIONES_PEDIDO, A<ParametrosNavegacion>._))
                .Invokes((string r, string v, ParametrosNavegacion p) => parametros = p);

            vm.AbrirCommand.Execute(vm.Unica);

            Assert.IsNotNull(parametros);
            Assert.AreEqual(42, parametros.GetValue<object>(NotificacionBuzon.PARAMETRO_AUTORIZACION_PEDIDO_ID));
        }

        [TestMethod]
        public async Task ElAvisoDeSignalR_VuelveALeer_YAlDesactivarYaNo()
        {
            Devuelve();
            var vm = Crear();
            await vm.Activar();
            Devuelve(Solicitud(1, "1", 1M, HOY));

            avisos.HayNotificacionesNuevas += Raise.WithEmpty();
            Assert.IsTrue(vm.HayPendientes, "con la notificación nueva se vuelve a leer");

            vm.Desactivar();
            vm.Desactivar(); // null-safe y repetible
            Devuelve();
            avisos.HayNotificacionesNuevas += Raise.WithEmpty();
            Assert.IsTrue(vm.HayPendientes, "desactivado ya no escucha");
            A.CallTo(() => servicio.LeerPendientes()).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public async Task SiLaResuelveOtro_ElAvisoAutorizacionPedidoCerradaLaQuitaDeLaLista()
        {
            // Nesto#657 (01/12/26): la API guarda «AutorizacionPedidoCerrada» en la campana de los demás que podían autorizarla y eso
            // manda «hayNotificacionesNuevas»: con esa señal se vuelve a leer y la que ya no está pendiente desaparece del aviso
            Devuelve(Solicitud(8, "15191", 100M, HOY, @"NUEVAVISION\Paloma", puedeAutorizar: true, puedeAnular: false));
            var vm = Crear();
            await vm.Activar();
            Assert.IsTrue(vm.HayPendientes);

            Devuelve(Solicitud(8, "15191", 100M, HOY, @"NUEVAVISION\Paloma", puedeAutorizar: false, puedeAnular: false, estado: "Autorizada"));
            avisos.HayNotificacionesNuevas += Raise.WithEmpty();

            Assert.IsFalse(vm.HayPendientes);
            Assert.AreEqual(0, vm.Solicitudes.Count);
        }

        [TestMethod]
        public async Task ActivarDosVeces_NoSeSuscribeDosVeces()
        {
            Devuelve();
            var vm = Crear();
            await vm.Activar();
            await vm.Activar();
            Fake.ClearRecordedCalls(servicio);
            avisos.HayNotificacionesNuevas += Raise.WithEmpty();
            A.CallTo(() => servicio.LeerPendientes()).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task SiLlegaOtroAvisoMientrasLee_DaOtraVuelta_SinLeerDosALaVez()
        {
            var primera = new TaskCompletionSource<List<AutorizacionPendientePedido>>();
            int llamadas = 0;
            A.CallTo(() => servicio.LeerPendientes()).ReturnsLazily(() =>
            {
                llamadas++;
                return llamadas == 1 ? primera.Task : Task.FromResult(new List<AutorizacionPendientePedido> { Solicitud(5, "5", 5M, HOY) });
            });
            var vm = Crear();
            Task carga = vm.Activar();
            Task otra = vm.CargarAsync(); // mientras lee: no lanza otra lectura, la apunta
            Assert.AreEqual(1, llamadas);
            primera.SetResult(new List<AutorizacionPendientePedido>());
            await carga;
            await otra;
            Assert.AreEqual(2, llamadas);
            Assert.IsTrue(vm.HayPendientes, "la segunda vuelta trae lo nuevo");
        }

        [TestMethod]
        public void TextoDesdeCuando_HoyAyerYConAnio()
        {
            Assert.AreEqual("desde hoy", FilaAvisoAutorizacion.TextoDesdeCuando(HOY.AddHours(-3), HOY));
            Assert.AreEqual("desde ayer", FilaAvisoAutorizacion.TextoDesdeCuando(HOY.AddDays(-1), HOY));
            Assert.AreEqual("desde el viernes 27/11", FilaAvisoAutorizacion.TextoDesdeCuando(new DateTime(2026, 11, 27), HOY));
            Assert.AreEqual("desde el lunes 29/12/2025", FilaAvisoAutorizacion.TextoDesdeCuando(new DateTime(2025, 12, 29), HOY));
            Assert.IsNull(FilaAvisoAutorizacion.TextoDesdeCuando(null, HOY));
        }

        [TestMethod]
        public async Task Servicio_PideLasPendientesQueVeElUsuario_YLeeLosPermisos()
        {
            var handler = new HandlerFalso
            {
                Respuesta = "[{\"Id\":3,\"Estado\":\"Pendiente\",\"Empresa\":\"1  \",\"Cliente\":\"32690\",\"Contacto\":\"0\",\"NombreCliente\":\"X\"," +
                            "\"Solicitante\":\"NV\\\\Sancho\",\"NombreSolicitante\":\"Sancho\",\"FechaSolicitud\":\"2026-11-27T10:15:00\",\"Importe\":256.28," +
                            "\"NumeroLineas\":2,\"PuedeAutorizar\":true,\"PuedeAnular\":false}]"
            };
            var factoria = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factoria.Crear()).ReturnsLazily(() => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.local/api/") });

            List<AutorizacionPendientePedido> leidas = await new ServicioAutorizacionesPendientes(factoria).LeerPendientes();

            Assert.AreEqual(HttpMethod.Get, handler.Peticion.Method);
            Assert.AreEqual("http://api.local/api/PedidosVenta/Autorizaciones?pendientes=true&mias=false", handler.Peticion.RequestUri.ToString());
            Assert.AreEqual(1, leidas.Count);
            Assert.AreEqual(256.28M, leidas[0].Importe);
            Assert.IsTrue(leidas[0].PuedeAutorizar);
            Assert.IsTrue(leidas[0].EstaPendiente);
        }

        [TestMethod]
        public async Task Servicio_ConError_Lanza()
        {
            var handler = new HandlerFalso { Estado = HttpStatusCode.ServiceUnavailable, Respuesta = "{\"Message\":\"sin tabla\"}" };
            var factoria = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factoria.Crear()).ReturnsLazily(() => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.local/api/") });
            await Assert.ThrowsExceptionAsync<HttpRequestException>(() => new ServicioAutorizacionesPendientes(factoria).LeerPendientes());
        }

        private sealed class HandlerFalso : HttpMessageHandler
        {
            public HttpRequestMessage Peticion;
            public HttpStatusCode Estado = HttpStatusCode.OK;
            public string Respuesta = "[]";

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                return Task.FromResult(new HttpResponseMessage(Estado) { Content = new StringContent(Respuesta, Encoding.UTF8, "application/json") });
            }
        }
    }
}

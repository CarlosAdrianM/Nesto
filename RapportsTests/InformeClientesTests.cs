using CommunityToolkit.Mvvm.Messaging;
using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Services;
using Nesto.Modulos.Rapports;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RapportsTests
{
    /// <summary>Sugerencia 1795: el informe completo de clientes (el periodo, la petición y lo que se le dice al usuario).</summary>
    [TestClass]
    public class InformeClientesTests
    {
        private static readonly DateTime DESDE = new DateTime(2026, 1, 1);
        private static readonly DateTime HOY = new DateTime(2026, 12, 29);

        private static PeriodoInformeClientesDialogViewModel Dialogo()
        {
            var vm = new PeriodoInformeClientesDialogViewModel();
            vm.PonerPeriodo(HOY);
            return vm;
        }

        [TestMethod]
        public void Dialogo_NaceDelUnoDeEneroAHoy_YDevuelveLasDosFechas()
        {
            PeriodoInformeClientesDialogViewModel vm = Dialogo();
            ResultadoDialogo resultado = null;
            vm.RequestClose += r => resultado = r;

            Assert.AreEqual(DESDE, vm.FechaDesde);
            Assert.AreEqual(HOY, vm.FechaHasta);
            Assert.IsNull(vm.MensajeError);
            vm.PedirCommand.Execute(null);

            Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
            Assert.AreEqual(DESDE, resultado.Parameters.GetValue<DateTime>(PeriodoInformeClientesDialogViewModel.DESDE));
            Assert.AreEqual(HOY, resultado.Parameters.GetValue<DateTime>(PeriodoInformeClientesDialogViewModel.HASTA));
        }

        [TestMethod]
        public void Dialogo_ConFechasQueNoValen_LoDiceYNoDejaPedir()
        {
            PeriodoInformeClientesDialogViewModel vm = Dialogo();

            vm.FechaDesde = HOY.AddDays(1);
            Assert.AreEqual("La fecha inicial no puede ser posterior a la final.", vm.MensajeError);
            Assert.IsFalse(vm.PedirCommand.CanExecute(null));
            vm.FechaHasta = HOY.AddDays(2);
            Assert.AreEqual("La fecha inicial todavía no ha llegado.", vm.MensajeError);
            vm.FechaDesde = null;
            Assert.AreEqual("Indique las dos fechas.", vm.MensajeError);
            vm.FechaDesde = HOY;
            Assert.IsTrue(vm.PedirCommand.CanExecute(null));
        }

        private static ListaRapportsViewModel Lista(IRapportService servicio, IServicioDialogos dialogos)
            => new ListaRapportsViewModel(A.Fake<IServicioNavegacion>(), A.Fake<IConfiguracion>(), servicio, dialogos, new WeakReferenceMessenger(),
                A.Fake<IServicioSugerenciasProductos>());

        [TestMethod]
        public void Boton_PreguntaElPeriodo_LoPideYEnseñaElMensajeDeLaApi()
        {
            var servicio = A.Fake<IRapportService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.PedirInformeClientesPorCorreo(DESDE, HOY)).Returns(Task.FromResult("Le llegará por correo a yo@nuevavision.es en unos minutos."));
            A.CallTo(() => dialogos.ShowDialog("PeriodoInformeClientesDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string n, ParametrosDialogo p, Action<ResultadoDialogo> alCerrar) => alCerrar(new ResultadoDialogo(ResultadoBoton.OK,
                    new ParametrosDialogo { { PeriodoInformeClientesDialogViewModel.DESDE, DESDE }, { PeriodoInformeClientesDialogViewModel.HASTA, HOY } })));

            Lista(servicio, dialogos).InformeClientesCommand.Execute(null);

            A.CallTo(() => servicio.PedirInformeClientesPorCorreo(DESDE, HOY)).MustHaveHappenedOnceExactly();
            A.CallTo(dialogos).Where(c => c.Method.Name == "ShowNotification" && c.Arguments.Any(a => Equals(a, "Le llegará por correo a yo@nuevavision.es en unos minutos.")))
                .MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public void Boton_SiCancela_NoPideNada()
        {
            var servicio = A.Fake<IRapportService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowDialog("PeriodoInformeClientesDialog", A<ParametrosDialogo>._, A<Action<ResultadoDialogo>>._))
                .Invokes((string n, ParametrosDialogo p, Action<ResultadoDialogo> alCerrar) => alCerrar(new ResultadoDialogo(ResultadoBoton.Cancel)));

            Lista(servicio, dialogos).InformeClientesCommand.Execute(null);

            A.CallTo(() => servicio.PedirInformeClientesPorCorreo(A<DateTime>._, A<DateTime>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public async Task SiLaApiNoDeja_EnseñaSuMotivo()
        {
            var servicio = A.Fake<IRapportService>();
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => servicio.PedirInformeClientesPorCorreo(DESDE, HOY)).Throws(new Exception("Su usuario no tiene vendedor ni equipo."));

            await Lista(servicio, dialogos).PedirInformeClientesAsync(DESDE, HOY);

            A.CallTo(dialogos).Where(c => c.Method.Name == "ShowError" && ((string)c.Arguments[0]).Contains("Su usuario no tiene vendedor ni equipo."))
                .MustHaveHappenedOnceExactly();
        }

        private sealed class RespuestaFija : HttpMessageHandler
        {
            public HttpStatusCode Codigo;
            public string Cuerpo;
            public HttpRequestMessage Peticion;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticion = request;
                return Task.FromResult(new HttpResponseMessage(Codigo) { Content = new StringContent(Cuerpo) });
            }
        }

        private static RapportService Servicio(RespuestaFija handler)
        {
            var factory = A.Fake<IClienteApiFactory>();
            A.CallTo(() => factory.Crear()).ReturnsLazily(() => new HttpClient(handler, false) { BaseAddress = new Uri("http://localhost/api/") });
            return new RapportService(A.Fake<IConfiguracion>(), null, A.Fake<IServicioAutenticacion>(), factory);
        }

        [TestMethod]
        public async Task Servicio_202_PideElPeriodoYDevuelveElMensaje()
        {
            var handler = new RespuestaFija { Codigo = HttpStatusCode.Accepted, Cuerpo = "{\"JobId\":\"7\",\"Mensaje\":\"Le llegará por correo.\"}" };

            string mensaje = await Servicio(handler).PedirInformeClientesPorCorreo(DESDE, HOY);

            Assert.AreEqual("Le llegará por correo.", mensaje);
            Assert.AreEqual(HttpMethod.Post, handler.Peticion.Method);
            Assert.AreEqual("/api/SeguimientosClientes/InformeClientes/Correo?desde=2026-01-01&hasta=2026-12-29", handler.Peticion.RequestUri.PathAndQuery);
        }

        [TestMethod]
        public async Task Servicio_403_LanzaConElMensajeDeLaApi()
        {
            var handler = new RespuestaFija { Codigo = HttpStatusCode.Forbidden, Cuerpo = "{\"Message\":\"No tiene permiso.\"}" };

            Exception ex = await Assert.ThrowsExceptionAsync<Exception>(() => Servicio(handler).PedirInformeClientesPorCorreo(DESDE, HOY));

            Assert.AreEqual("No tiene permiso.", ex.Message);
        }
    }
}

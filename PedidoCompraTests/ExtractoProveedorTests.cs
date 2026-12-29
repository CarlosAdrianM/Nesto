using ControlesUsuario;
using ControlesUsuario.Services;
using ControlesUsuario.ViewModels;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.ViewModels;
using Nesto.Modulos.PedidoCompra.Views;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PedidoCompraTests
{
    /// <summary>Nesto#668: extracto de proveedor (movimientos pendientes), como ventana de consulta y para elegir uno desde otra.</summary>
    [TestClass]
    public class ExtractoProveedorTests
    {
        private static MovimientoExtractoProveedor Pago(int id = 1234, decimal pendiente = -121M) => new()
        {
            Id = id, Empresa = "1", Proveedor = "999", Fecha = new DateTime(2026, 12, 15), Documento = "N1", ImportePendiente = pendiente, Importe = pendiente
        };

        private static IServicioExtractoProveedor Servicio(params MovimientoExtractoProveedor[] movimientos)
        {
            var servicio = A.Fake<IServicioExtractoProveedor>();
            A.CallTo(() => servicio.LeerPendientes(A<string>._, A<string>._)).Returns(movimientos.ToList());
            return servicio;
        }

        // ---------------- El contrato con la API ----------------

        private sealed class Api : HttpMessageHandler
        {
            public HttpStatusCode Estado { get; set; } = HttpStatusCode.OK;
            public string Cuerpo { get; set; } = "[]";
            public List<HttpRequestMessage> Peticiones { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Peticiones.Add(request);
                return Task.FromResult(new HttpResponseMessage(Estado) { Content = new StringContent(Cuerpo) });
            }
        }

        private static ServicioExtractoProveedor Servicio(Api api)
        {
            IClienteApiFactory fabrica = A.Fake<IClienteApiFactory>();
            A.CallTo(() => fabrica.Crear()).ReturnsLazily(() => new HttpClient(api, false) { BaseAddress = new Uri("https://api/api/") });
            return new ServicioExtractoProveedor(fabrica);
        }

        [TestMethod]
        public async Task Servicio_PideLosPendientesYLeeElContrato()
        {
            var api = new Api
            {
                Cuerpo = @"[{""Id"":812345,""Empresa"":""1"",""Asiento"":77,""Proveedor"":""999"",""Contacto"":""0"",""Fecha"":""2026-12-15T00:00:00"",
                    ""TipoApunte"":""3"",""Documento"":""N/PAGO"",""DocumentoProveedor"":""FRA-1"",""Efecto"":""1"",""Concepto"":""N/Pago S/Fra. FRA-1"",
                    ""Importe"":-200.5,""ImportePendiente"":-121.0,""Vencimiento"":""2026-12-20T00:00:00"",""Estado"":null,""FormaPago"":""TRN"",
                    ""Delegacion"":""ALG"",""FormaVenta"":""VAR""}]"
            };

            List<MovimientoExtractoProveedor> leidos = await Servicio(api).LeerPendientes(" 999 ", "1  ");

            Assert.AreEqual(HttpMethod.Get, api.Peticiones.Single().Method);
            Assert.AreEqual("https://api/api/ExtractoProveedores/Pendientes?proveedor=999&empresa=1", api.Peticiones.Single().RequestUri.ToString());
            MovimientoExtractoProveedor m = leidos.Single();
            Assert.AreEqual(812345, m.Id);
            Assert.AreEqual("1", m.Empresa);
            Assert.AreEqual(77, m.Asiento);
            Assert.AreEqual("999", m.Proveedor);
            Assert.AreEqual("0", m.Contacto);
            Assert.AreEqual(new DateTime(2026, 12, 15), m.Fecha);
            Assert.AreEqual("3", m.TipoApunte);
            Assert.AreEqual("N/PAGO", m.Documento);
            Assert.AreEqual("FRA-1", m.DocumentoProveedor);
            Assert.AreEqual("1", m.Efecto);
            Assert.AreEqual("N/Pago S/Fra. FRA-1", m.Concepto);
            Assert.AreEqual(-200.5M, m.Importe);
            Assert.AreEqual(-121M, m.ImportePendiente);
            Assert.AreEqual(new DateTime(2026, 12, 20), m.Vencimiento);
            Assert.IsNull(m.Estado);
            Assert.AreEqual("TRN", m.FormaPago);
            Assert.AreEqual("ALG", m.Delegacion);
            Assert.AreEqual("VAR", m.FormaVenta);
        }

        [TestMethod]
        public async Task Servicio_SinEmpresa_NoLaManda()
        {
            var api = new Api();

            Assert.AreEqual(0, (await Servicio(api).LeerPendientes("999", null)).Count);

            Assert.AreEqual("https://api/api/ExtractoProveedores/Pendientes?proveedor=999", api.Peticiones.Single().RequestUri.ToString());
        }

        [TestMethod]
        public async Task Servicio_ErrorDeLaApi_LanzaConSuMensaje()
        {
            var api = new Api { Estado = HttpStatusCode.BadRequest, Cuerpo = @"{""Message"":""Falta el proveedor.""}" };

            var error = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Servicio(api).LeerPendientes("999", "1"));

            Assert.AreEqual("No se pudo cargar el extracto del proveedor: Falta el proveedor.", error.Message);
        }

        // ---------------- La lista común ----------------

        [TestMethod]
        public async Task Lista_CargaYSumaLoPendiente()
        {
            var vm = new MovimientosProveedorViewModel(Servicio(Pago(1, -121M), Pago(2, 300M)));

            await vm.CargarAsync("999", "1");

            Assert.AreEqual(2, vm.Movimientos.Count);
            Assert.AreEqual(179M, vm.TotalPendiente);
            Assert.IsNull(vm.Aviso);
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Lista_SinMovimientos_LoDice()
        {
            var vm = new MovimientosProveedorViewModel(Servicio());

            await vm.CargarAsync("999", null);

            Assert.AreEqual("El proveedor 999 no tiene movimientos pendientes.", vm.Aviso);
            Assert.IsFalse(vm.HayError);
        }

        [TestMethod]
        public async Task Lista_SiFalla_DiceElMotivoYNoDejaLosDelAnterior()
        {
            var servicio = Servicio(Pago());
            var vm = new MovimientosProveedorViewModel(servicio);
            await vm.CargarAsync("999", null);
            A.CallTo(() => servicio.LeerPendientes("111", null)).ThrowsAsync(new InvalidOperationException("No se pudo"));

            await vm.CargarAsync("111", null);

            Assert.AreEqual(0, vm.Movimientos.Count);
            Assert.AreEqual("No se pudo", vm.Aviso);
            Assert.IsTrue(vm.HayError);
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Lista_SiSeCambiaDeProveedorMientrasCarga_MandaElUltimo()
        {
            var servicio = A.Fake<IServicioExtractoProveedor>();
            var lento = new TaskCompletionSource<List<MovimientoExtractoProveedor>>();
            A.CallTo(() => servicio.LeerPendientes("111", null)).Returns(lento.Task);
            A.CallTo(() => servicio.LeerPendientes("999", null)).Returns(new List<MovimientoExtractoProveedor> { Pago(2) });
            var vm = new MovimientosProveedorViewModel(servicio);

            Task primera = vm.CargarAsync("111", null);
            await vm.CargarAsync("999", null);
            lento.SetResult(new List<MovimientoExtractoProveedor> { Pago(1) });
            await primera;

            Assert.AreEqual(2, vm.Movimientos.Single().Id);
        }

        [TestMethod]
        public async Task Lista_SoloConsulta_NoSePuedeElegir()
        {
            var vm = new MovimientosProveedorViewModel(Servicio(Pago()));
            await vm.CargarAsync("999", null);

            vm.MovimientoSeleccionado = vm.Movimientos[0];

            Assert.IsFalse(vm.ElegirCommand.CanExecute(null));
        }

        // ---------------- La ventana ----------------

        [TestMethod]
        public void Ventana_AlElegirProveedor_CargaLosDeTodasLasEmpresas()
        {
            var servicio = Servicio(Pago());
            var vm = new ExtractoProveedorViewModel(servicio);
            Assert.IsFalse(vm.ActualizarCommand.CanExecute(null));

            vm.Proveedor = "999";

            A.CallTo(() => servicio.LeerPendientes("999", null)).MustHaveHappenedOnceExactly();
            Assert.AreEqual(1, vm.Pendientes.Movimientos.Count);
            Assert.IsTrue(vm.ActualizarCommand.CanExecute(null));

            vm.Proveedor = null;

            Assert.AreEqual(0, vm.Pendientes.Movimientos.Count);
        }

        [TestMethod]
        public void Ventana_AlLlegarConProveedor_LoPone_YSiYaEstaba_LoPoneAlDia()
        {
            var servicio = Servicio(Pago());
            var vm = new ExtractoProveedorViewModel(servicio);

            vm.AlLlegar(new ParametrosNavegacion());
            Assert.IsNull(vm.Proveedor);
            vm.AlLlegar(new ParametrosNavegacion { { "proveedor", "999 " } });
            Assert.AreEqual("999", vm.Proveedor);
            vm.AlLlegar(new ParametrosNavegacion { { "proveedor", "999" } });

            A.CallTo(() => servicio.LeerPendientes("999", null)).MustHaveHappenedTwiceExactly();
        }

        [TestMethod]
        public void Menu_AbreLaVentana()
        {
            var navegacion = A.Fake<IServicioNavegacion>();
            var vm = new PedidoCompraViewModel(navegacion, A.Fake<IConfiguracion>(), A.Fake<IResolutorNesto>());

            vm.AbrirExtractoProveedorCommand.Execute(null);

            A.CallTo(() => navegacion.RequestNavigate("MainRegion", "ExtractoProveedorView")).MustHaveHappenedOnceExactly();
        }

        // ---------------- Elegir uno desde otra ventana ----------------

        /// <summary>El servicio de diálogos con el ViewModel de verdad: se abre con los parámetros y «el usuario» hace lo que diga la prueba.</summary>
        private static ISelectorMovimientoProveedor Selector(IServicioExtractoProveedor servicio, Action<ElegirMovimientoProveedorDialogViewModel> usuario)
        {
            var dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => dialogos.ShowDialogAsync("ElegirMovimientoProveedorDialog", A<ParametrosDialogo>._)).ReturnsLazily((string _, ParametrosDialogo p) =>
            {
                var vm = new ElegirMovimientoProveedorDialogViewModel(servicio);
                ResultadoDialogo resultado = new(ResultadoBoton.None);
                vm.RequestClose += r => resultado = r;
                vm.OnDialogOpened(p);
                usuario(vm);
                return Task.FromResult(resultado);
            });
            return new SelectorMovimientoProveedor(dialogos);
        }

        [TestMethod]
        public async Task Elegir_DevuelveLaLineaElegida()
        {
            var servicio = Servicio(Pago(1), Pago(1234));
            ISelectorMovimientoProveedor selector = Selector(servicio, vm =>
            {
                Assert.AreEqual("Movimientos pendientes del proveedor 999", vm.Title);
                Assert.IsFalse(vm.Pendientes.ElegirCommand.CanExecute(null), "Sin fila elegida no hay nada que devolver");
                vm.Pendientes.MovimientoSeleccionado = vm.Pendientes.Movimientos[1];
                vm.Pendientes.ElegirCommand.Execute(null);
            });

            MovimientoExtractoProveedor elegido = await selector.Elegir("999 ", "1");

            Assert.AreEqual(1234, elegido.Id);
            A.CallTo(() => servicio.LeerPendientes("999", "1")).MustHaveHappenedOnceExactly();
        }

        [TestMethod]
        public async Task Elegir_CancelarOCerrar_DevuelveNull()
        {
            Assert.IsNull(await Selector(Servicio(Pago()), vm => vm.CancelarCommand.Execute(null)).Elegir("999"));
            Assert.IsNull(await Selector(Servicio(Pago()), vm => { }).Elegir("999"));
        }

        [TestMethod]
        public async Task Elegir_SinProveedor_LoDiceYNoAbreNada()
        {
            var dialogos = A.Fake<IServicioDialogos>();

            Assert.IsNull(await new SelectorMovimientoProveedor(dialogos).Elegir(" "));

            A.CallTo(() => dialogos.ShowNotification("Elija antes el proveedor.")).MustHaveHappenedOnceExactly();
            A.CallTo(() => dialogos.ShowDialogAsync(A<string>._, A<ParametrosDialogo>._)).MustNotHaveHappened();
        }

        // ---------------- Las vistas de verdad (fuera de la pantalla) ----------------

        [TestMethod]
        public void Dialogo_PintaLasFilas_YElDobleClicEnUnaLaDevuelve()
        {
            EnSta(() =>
            {
                var vm = new ElegirMovimientoProveedorDialogViewModel(Servicio(Pago(1), Pago(1234)));
                ResultadoDialogo resultado = null;
                vm.RequestClose += r => resultado = r;
                vm.OnDialogOpened(new ParametrosDialogo { { "proveedor", "999" } });
                EnVentana(new ElegirMovimientoProveedorDialog { DataContext = vm }, vista =>
                {
                    DataGrid rejilla = Hijos<DataGrid>(vista).Single();
                    Assert.AreEqual(2, rejilla.Items.Count);
                    rejilla.SelectedIndex = 1;
                    Esperar();
                    Assert.AreEqual(1234, vm.Pendientes.MovimientoSeleccionado.Id);
                    var fila = (DataGridRow)rejilla.ItemContainerGenerator.ContainerFromIndex(1);

                    fila.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });

                    Assert.AreEqual(ResultadoBoton.OK, resultado.Result);
                    Assert.AreEqual(1234, resultado.Parameters.GetValue<MovimientoExtractoProveedor>("movimiento").Id);

                    // Al desmontar, sin ViewModel: ni la rejilla ni el doble clic fallan
                    LimpiezaVistas.Liberar(vista);
                    Esperar();
                    fila.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
                });
            });
        }

        [TestMethod]
        public void Ventana_ElProveedorDelSelectorLlegaAlViewModel_YSeDesmontaSinError()
        {
            EnSta(() =>
            {
                var resolutor = A.Fake<IResolutorNesto>();
                A.CallTo(() => resolutor.Resolver<SelectorProveedorViewModel>())
                    .ReturnsLazily(() => new SelectorProveedorViewModel(A.Fake<ISelectorProveedorService>()));
                using (Contenedor.Sustituir(resolutor))
                {
                    var vm = new ExtractoProveedorViewModel(Servicio(Pago()));
                    EnVentana(new ExtractoProveedorView(vm), vista =>
                    {
                        Assert.AreEqual(Colors.White, ((SolidColorBrush)vista.Background).Color);
                        SelectorProveedor selector = Hijos<SelectorProveedor>(vista).Single();

                        selector.SetCurrentValue(SelectorProveedor.ProveedorProperty, "999");
                        Esperar();

                        Assert.AreEqual("999", vm.Proveedor);
                        Assert.AreEqual(1, Hijos<DataGrid>(vista).Single().Items.Count);

                        LimpiezaVistas.Liberar(vista);
                        Esperar();
                    });
                }
            });
        }

        private static void EnVentana<T>(T vista, Action<T> accion) where T : FrameworkElement
        {
            var ventana = new Window { Content = vista, Width = 1100, Height = 560, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None, Left = -10000, Top = -10000 };
            try
            {
                ventana.Show();
                Esperar();
                accion(vista);
            }
            finally
            {
                ventana.Close();
            }
        }

        private static void Esperar() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static IEnumerable<T> Hijos<T>(DependencyObject padre) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(padre); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(padre, i);
                if (hijo is T buscado)
                {
                    yield return buscado;
                }
                foreach (T nieto in Hijos<T>(hijo))
                {
                    yield return nieto;
                }
            }
        }

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try { accion(); }
                catch (Exception ex) { error = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }
    }
}

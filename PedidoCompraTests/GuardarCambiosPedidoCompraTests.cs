using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra;
using Nesto.Modulos.PedidoCompra.Models;
using Nesto.Modulos.PedidoCompra.ViewModels;
using Nesto.Modulos.PedidoCompra.Views;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PedidoCompraTests
{
    /// <summary>
    /// Nesto#662 (épica Nesto#660, NestoAPI#932): ver y cambiar la cabecera de un pedido de compra (nº de documento del proveedor, fecha,
    /// forma y plazos de pago, primer vencimiento) mientras no esté facturado, y guardar de verdad los cambios de cabecera y líneas con
    /// PUT api/PedidosCompra/{empresa}/{pedido}/Cambios y la versión del GET. 409 «ha cambiado»: recargar sin perder de vista lo escrito.
    /// </summary>
    [TestClass]
    public class GuardarCambiosPedidoCompraTests
    {
        private const int NUMERO = 221022;
        private IPedidoCompraService _servicio;
        private IServicioDialogos _dialogos;
        private readonly List<string> _errores = new();
        private readonly List<string> _preguntas = new();

        [TestInitialize]
        public void Setup()
        {
            _servicio = A.Fake<IPedidoCompraService>();
            _dialogos = A.Fake<IServicioDialogos>();
            A.CallTo(() => _dialogos.ShowError(A<string>._)).Invokes((string m) => _errores.Add(m));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).ReturnsLazily((string _, string m) => { _preguntas.Add(m); return true; });
        }

        private static PedidoCompraDTO Pedido(string version = "v1", int estadoSegunda = 1) => new PedidoCompraDTO
        {
            Empresa = "1",
            Id = NUMERO,
            Proveedor = "123",
            Fecha = new DateTime(2026, 12, 15),
            FormaPago = "TRN",
            PlazosPago = "30D",
            PrimerVencimiento = new DateTime(2027, 1, 14),
            FacturaProveedor = "ALB-1",
            Version = version,
            Lineas = new List<LineaPedidoCompraDTO>
            {
                new LineaPedidoCompraDTO { Id = 1, Estado = 1, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "AAA", Cantidad = 5, PrecioUnitario = 10M },
                new LineaPedidoCompraDTO { Id = 2, Estado = estadoSegunda, TipoLinea = Constantes.LineasPedido.TiposLinea.PRODUCTO, Producto = "BBB", Cantidad = 2, PrecioUnitario = 3M }
            }
        };

        private DetallePedidoCompraViewModel Vm(PedidoCompraDTO pedido = null, IConfiguracion configuracion = null)
        {
            var vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, A.Fake<IServicioNavegacion>(), null,
                configuracion ?? A.Fake<IConfiguracion>(), new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
            vm.Pedido = new PedidoCompraWrapper(pedido ?? Pedido(), _servicio);
            return vm;
        }

        // ---------- lo puro ----------

        [TestMethod]
        public void Url_LaDeLaApi()
        {
            Assert.AreEqual("PedidosCompra/1/221022/Cambios", TextosGuardarPedidoCompra.Url(" 1 ", NUMERO));
        }

        [TestMethod]
        public void Peticion_ConLosNombresDeLaApi()
        {
            JObject cuerpo = JObject.Parse(JsonConvert.SerializeObject(new PeticionGuardarPedidoCompra { Pedido = Pedido(), Version = "v1" }));
            Assert.AreEqual("v1", (string)cuerpo["Version"]);
            Assert.AreEqual("ALB-1", (string)cuerpo["Pedido"]["FacturaProveedor"]);
            Assert.AreEqual("v1", (string)cuerpo["Pedido"]["Version"]);
        }

        [TestMethod]
        public void DesdeRespuesta_409HaCambiado_ConSuMensaje()
        {
            const string mensaje = "El pedido de compra 221022 ha cambiado desde que lo abrió: vuelva a cargarlo y repita los cambios. No se ha guardado nada.";
            string json = JsonConvert.SerializeObject(new { error = new { code = "PEDIDO_COMPRA_CAMBIADO", message = mensaje } });

            GuardarPedidoCompraApiException ex = GuardarPedidoCompraApiException.DesdeRespuesta(HttpStatusCode.Conflict, json);

            Assert.IsTrue(ex.HaCambiado);
            Assert.AreEqual(mensaje, ex.Message);
        }

        [TestMethod]
        public void DesdeRespuesta_ApiAnterior_YOtroError()
        {
            Assert.AreEqual(TextosGuardarPedidoCompra.MENSAJE_SIN_API,
                GuardarPedidoCompraApiException.DesdeRespuesta(HttpStatusCode.NotFound, "{\"Message\":\"No HTTP resource was found that matches the request URI\"}").Message);
            GuardarPedidoCompraApiException otro = GuardarPedidoCompraApiException.DesdeRespuesta(HttpStatusCode.BadRequest,
                JsonConvert.SerializeObject(new { error = new { code = "PETICION_GUARDAR_PEDIDO_COMPRA_INVALIDA", message = "El número de documento del proveedor es demasiado largo: como mucho 20 caracteres." } }));
            Assert.IsFalse(otro.HaCambiado);
            StringAssert.StartsWith(otro.Message, "El número de documento del proveedor es demasiado largo");
        }

        [TestMethod]
        public void LineasConAlbaranOFactura_NoSeTocan_YConFacturaLaCabeceraTampoco()
        {
            Assert.IsNull(TextosGuardarPedidoCompra.MotivoLineaNoModificable(1));
            StringAssert.Contains(TextosGuardarPedidoCompra.MotivoLineaNoModificable(2), "albarán");
            StringAssert.Contains(TextosGuardarPedidoCompra.MotivoLineaNoModificable(4), "facturada");

            var conAlbaran = new PedidoCompraWrapper(Pedido(estadoSegunda: 2), _servicio);
            Assert.IsTrue(conAlbaran.CabeceraEditable, "Con albarán la cabecera todavía se cambia");
            Assert.IsTrue(conAlbaran.HayLineasNoModificables);
            Assert.IsTrue(conAlbaran.Lineas[0].EsModificable);
            Assert.IsFalse(conAlbaran.Lineas[1].EsModificable);

            var facturado = new PedidoCompraWrapper(Pedido(estadoSegunda: 4), _servicio);
            Assert.IsFalse(facturado.CabeceraEditable);
            Assert.AreEqual(TextosGuardarPedidoCompra.CABECERA_FACTURADA, facturado.MotivoCabeceraNoEditable);
        }

        [TestMethod]
        public void ResumenCambios_CabeceraLineasNuevasCambiadasYQuitadas()
        {
            PedidoCompraDTO original = Pedido();
            PedidoCompraDTO editado = TextosGuardarPedidoCompra.Copia(original);
            editado.FacturaProveedor = "F-77";
            editado.Lineas.First(l => l.Id == 1).Cantidad = 8;
            editado.Lineas.Remove(editado.Lineas.First(l => l.Id == 2));
            editado.Lineas.Add(new LineaPedidoCompraDTO { Id = -1, Producto = "CCC", Cantidad = 1, PrecioUnitario = 4M });

            string resumen = TextosGuardarPedidoCompra.ResumenCambios(original, editado);

            StringAssert.Contains(resumen, "Nº documento del proveedor: «F-77» (antes «ALB-1»)");
            StringAssert.Contains(resumen, "Línea 1 (AAA): cantidad 5 → 8");
            StringAssert.Contains(resumen, "Línea 2 quitada (BBB)");
            StringAssert.Contains(resumen, "Línea nueva: CCC");
            Assert.AreEqual(string.Empty, TextosGuardarPedidoCompra.ResumenCambios(original, TextosGuardarPedidoCompra.Copia(original)));
        }

        // ---------- la pantalla ----------

        [TestMethod]
        public void SinCambios_NoSeGuarda_YAlCambiarLaCabeceraSi()
        {
            DetallePedidoCompraViewModel vm = Vm();
            Assert.IsFalse(vm.HayCambiosPendientes);
            Assert.IsFalse(vm.GuardarPedidoCommand.CanExecute(null), "Un pedido que ya existe y sin cambios no se guarda");

            bool avisado = false;
            vm.GuardarPedidoCommand.CanExecuteChanged += (_, _) => avisado = true;
            vm.Pedido.FacturaProveedor = "F-77";

            Assert.IsTrue(avisado, "Al cambiar la cabecera se refresca el botón");
            Assert.IsTrue(vm.HayCambiosPendientes);
            Assert.IsTrue(vm.GuardarPedidoCommand.CanExecute(null));
            Assert.AreEqual("F-77", vm.Pedido.Model.FacturaProveedor);
        }

        [TestMethod]
        public void CambiarUnaLinea_HayCambios()
        {
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.Lineas[0].Cantidad = 7;
            Assert.IsTrue(vm.HayCambiosPendientes);
            Assert.IsTrue(vm.GuardarPedidoCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task Guardar_MandaElPedidoConSuVersion_DiceElMensajeYRecarga()
        {
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.Fecha = new DateTime(2026, 12, 16);
            vm.Pedido.PlazosPago = "60D";
            PeticionGuardarPedidoCompra enviada = null;
            A.CallTo(() => _servicio.GuardarCambios("1", NUMERO, A<PeticionGuardarPedidoCompra>._))
                .ReturnsLazily((string _, int _, PeticionGuardarPedidoCompra p) => { enviada = p; return new ResultadoGuardarPedidoCompra { Pedido = NUMERO, Version = "v2", CabeceraCambiada = true, Mensaje = "Guardado el pedido de compra 221022." }; });
            PedidoCompraDTO recargado = Pedido("v2");
            recargado.PlazosPago = "60D";
            A.CallTo(() => _servicio.CargarPedido("1", NUMERO)).Returns(recargado);

            await vm.GuardarCambiosAsync();

            Assert.IsNotNull(enviada);
            Assert.AreEqual("v1", enviada.Version, "La versión del GET");
            Assert.AreEqual("60D", enviada.Pedido.PlazosPago);
            Assert.AreEqual(new DateTime(2026, 12, 16), enviada.Pedido.Fecha);
            A.CallTo(() => _dialogos.ShowNotification(TextosGuardarPedidoCompra.TITULO, "Guardado el pedido de compra 221022.")).MustHaveHappenedOnceExactly();
            Assert.AreSame(recargado, vm.Pedido.Model, "Se recarga el pedido");
            Assert.AreEqual("v2", vm.Pedido.Model.Version);
            Assert.IsFalse(vm.HayCambiosPendientes);
            Assert.AreEqual(0, _errores.Count);
        }

        [TestMethod]
        public void Guardar_ConLineasQueNoSeTocan_DiceCualesYPorQue()
        {
            var resultado = new ResultadoGuardarPedidoCompra
            {
                Pedido = NUMERO,
                Version = "v2",
                LineasNoModificables = new List<LineaNoModificablePedidoCompra> { new LineaNoModificablePedidoCompra { Id = 2, Producto = "BBB", Motivo = "Ya tiene albarán (900): no se puede cambiar ni borrar." } }
            };
            Assert.AreEqual("Guardado el pedido de compra 221022.\n\nNo se han tocado estas líneas:\n· 2 (BBB): Ya tiene albarán (900): no se puede cambiar ni borrar.",
                TextosGuardarPedidoCompra.Guardado(NUMERO, resultado));
            resultado.Mensaje = "Guardado el pedido de compra 221022. No se han tocado 1 línea(s): 2: Ya tiene albarán (900): no se puede cambiar ni borrar.";
            Assert.AreEqual(resultado.Mensaje, TextosGuardarPedidoCompra.Guardado(NUMERO, resultado), "Si la API lo dice, su mensaje tal cual");
        }

        [TestMethod]
        public async Task Guardar_HaCambiado_OfreceRecargar_YDejaEscritoLoQueHabiaCambiado()
        {
            const string mensaje = "El pedido de compra 221022 ha cambiado desde que lo abrió: vuelva a cargarlo y repita los cambios. No se ha guardado nada.";
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.FacturaProveedor = "F-77";
            vm.Pedido.Lineas[0].Cantidad = 9;
            A.CallTo(() => _servicio.GuardarCambios(A<string>._, A<int>._, A<PeticionGuardarPedidoCompra>._))
                .ThrowsAsync(new GuardarPedidoCompraApiException(mensaje, HttpStatusCode.Conflict, TextosGuardarPedidoCompra.CODIGO_CAMBIADO));
            PedidoCompraDTO deOtro = Pedido("v9");
            A.CallTo(() => _servicio.CargarPedido("1", NUMERO)).Returns(deOtro);

            await vm.GuardarCambiosAsync();

            Assert.AreEqual(TextosGuardarPedidoCompra.PreguntaRecargar(mensaje), _preguntas.Last());
            Assert.AreSame(deOtro, vm.Pedido.Model, "Recargado con la versión nueva");
            Assert.IsTrue(vm.HayCambiosNoGuardados);
            StringAssert.Contains(vm.CambiosNoGuardados, "«F-77»");
            StringAssert.Contains(vm.CambiosNoGuardados, "cantidad 5 → 9");
            Assert.AreEqual(0, _errores.Count, "No es un error: se pregunta");

            vm.OcultarCambiosNoGuardadosCommand.Execute(null);
            Assert.IsFalse(vm.HayCambiosNoGuardados);
        }

        [TestMethod]
        public async Task Guardar_HaCambiado_SiNoQuiereRecargar_SeQuedaComoLoTenia()
        {
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.FacturaProveedor = "F-77";
            A.CallTo(() => _servicio.GuardarCambios(A<string>._, A<int>._, A<PeticionGuardarPedidoCompra>._))
                .ThrowsAsync(new GuardarPedidoCompraApiException("Ha cambiado.", HttpStatusCode.Conflict, TextosGuardarPedidoCompra.CODIGO_CAMBIADO));
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(TextosGuardarPedidoCompra.TITULO, TextosGuardarPedidoCompra.PreguntaRecargar("Ha cambiado."))).Returns(false);
            PedidoCompraDTO antes = vm.Pedido.Model;

            await vm.GuardarCambiosAsync();

            A.CallTo(() => _servicio.CargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.AreSame(antes, vm.Pedido.Model);
            Assert.AreEqual("F-77", vm.Pedido.FacturaProveedor);
            Assert.IsTrue(vm.HayCambiosPendientes);
        }

        [TestMethod]
        public async Task Guardar_OtroError_ElMensajeDeLaApi_YNoRecarga()
        {
            const string mensaje = "El número de documento del proveedor es demasiado largo: como mucho 20 caracteres.";
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.FacturaProveedor = "F-77";
            A.CallTo(() => _servicio.GuardarCambios(A<string>._, A<int>._, A<PeticionGuardarPedidoCompra>._))
                .ThrowsAsync(new GuardarPedidoCompraApiException(mensaje, HttpStatusCode.BadRequest, "PETICION_GUARDAR_PEDIDO_COMPRA_INVALIDA"));

            await vm.GuardarCambiosAsync();

            Assert.AreEqual(mensaje, _errores.Single());
            A.CallTo(() => _servicio.CargarPedido(A<string>._, A<int>._)).MustNotHaveHappened();
            Assert.IsFalse(vm.EstaOcupado);
        }

        [TestMethod]
        public async Task Guardar_SinVersion_NoLlamaALaApi()
        {
            DetallePedidoCompraViewModel vm = Vm(Pedido(version: null));
            vm.Pedido.FacturaProveedor = "F-77";

            await vm.GuardarCambiosAsync();

            Assert.AreEqual(TextosGuardarPedidoCompra.SIN_VERSION, _errores.Single());
            A.CallTo(() => _servicio.GuardarCambios(A<string>._, A<int>._, A<PeticionGuardarPedidoCompra>._)).MustNotHaveHappened();
        }

        [TestMethod]
        public void Enviar_ConCambiosSinGuardar_NoEnvia()
        {
            DetallePedidoCompraViewModel vm = Vm();
            vm.Pedido.Lineas[0].Cantidad = 7;
            A.CallTo(() => _dialogos.ShowConfirmationAnswer(A<string>._, A<string>._)).Returns(false);

            vm.EnviarPedidoCommand.Execute(vm.Pedido);

            Assert.AreEqual(TextosGuardarPedidoCompra.ENVIAR_CON_CAMBIOS, _errores.Single());
            A.CallTo(() => _dialogos.ShowConfirmationAnswer("Enviar pedido", A<string>._)).MustNotHaveHappened();
        }

        /// <summary>
        /// Regresión: tras crear un pedido sus líneas seguían con Id ≤ 0 y sin versión; con «Guardar» ya activo en un pedido creado, se habrían
        /// mandado otra vez como nuevas. Ahora se relee el pedido recién creado (números de línea y versión de verdad).
        /// </summary>
        [TestMethod]
        public void CrearPedido_LoReleeConSusLineasYSuVersion()
        {
            var nuevo = new PedidoCompraDTO { Empresa = "1", Proveedor = "123", Lineas = new List<LineaPedidoCompraDTO> { new LineaPedidoCompraDTO { Id = -1, TipoLinea = "1", Producto = "AAA", Cantidad = 5, PrecioUnitario = 10M } } };
            DetallePedidoCompraViewModel vm = Vm(nuevo);
            A.CallTo(() => _servicio.CrearPedido(A<PedidoCompraDTO>._)).Returns(NUMERO);
            PedidoCompraDTO creado = Pedido("v1");
            A.CallTo(() => _servicio.CargarPedido("1", NUMERO)).Returns(creado);

            vm.GuardarPedidoCommand.Execute(null);

            Assert.AreSame(creado, vm.Pedido.Model);
            Assert.IsTrue(vm.Pedido.Lineas.All(l => l.Id > 0));
            Assert.AreEqual("v1", vm.Pedido.Model.Version);
            Assert.IsFalse(vm.HayCambiosPendientes);
        }

        // ---------- la vista ----------

        /// <summary>La vista carga (estilos de celda con BasedOn, selectores) y la cabecera de un pedido facturado no se edita.</summary>
        [TestMethod]
        public void Vista_EnsenaLaCabecera_YDeshabilitaLoQueNoSeCambia()
        {
            EnSta(() =>
            {
                DetallePedidoCompraViewModel vm = new DetallePedidoCompraViewModel(_servicio, _dialogos, A.Fake<IServicioNavegacion>(), null,
                    null, new WeakReferenceMessenger(), A.Fake<IServicioAutenticacion>());
                vm.Pedido = new PedidoCompraWrapper(Pedido(estadoSegunda: 2), _servicio);
                var vista = new DetallePedidoCompraView(vm);
                Montar(vista, 1300, 600);

                var documento = (TextBox)vista.FindName("TextoDocumentoProveedor");
                Assert.AreEqual("ALB-1", documento.Text);
                Assert.IsTrue(documento.IsEnabled, "Con albarán (sin factura) la cabecera se cambia");
                GuardarCaptura(vista, "pedido_compra_cabecera.png");

                vm.Pedido = new PedidoCompraWrapper(Pedido(estadoSegunda: 4), _servicio);
                Montar(vista, 1300, 600);
                Assert.IsFalse(documento.IsEnabled, "Con líneas facturadas, no");

                // El selector de plazos lee la lista con un temporizador de 300 ms que vuelve al hilo de la vista: hay que dejarle terminar
                // antes de cerrar el hilo (si no, su Dispatcher.Invoke lanza TaskCanceledException en el hilo del temporizador y tumba las pruebas)
                Esperar(700);
            });
        }

        private static void Montar(FrameworkElement vista, double ancho, double alto)
        {
            for (int i = 0; i < 3; i++)
            {
                vista.Measure(new Size(ancho, alto));
                vista.Arrange(new Rect(0, 0, ancho, alto));
                vista.UpdateLayout();
                var marco = new DispatcherFrame();
                _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => marco.Continue = false));
                Dispatcher.PushFrame(marco);
            }
        }

        private static void Esperar(int milisegundos)
        {
            var marco = new DispatcherFrame();
            var reloj = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milisegundos) };
            reloj.Tick += (_, _) => { reloj.Stop(); marco.Continue = false; };
            reloj.Start();
            Dispatcher.PushFrame(marco);
        }

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                    accion();
                }
                catch (Exception ex) { error = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            if (!hilo.Join(TimeSpan.FromMinutes(1)))
            {
                throw new AssertFailedException("La vista no terminó en un minuto");
            }
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }

        private static void GuardarCaptura(FrameworkElement contenido, string nombre)
        {
            try
            {
                var mapa = new RenderTargetBitmap((int)Math.Max(1, contenido.ActualWidth), (int)Math.Max(1, contenido.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                mapa.Render(contenido);
                var codificador = new PngBitmapEncoder();
                codificador.Frames.Add(BitmapFrame.Create(mapa));
                using FileStream fichero = File.Create(Path.Combine(Path.GetTempPath(), nombre));
                codificador.Save(fichero);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Sin captura: " + ex.Message);
            }
        }
    }
}

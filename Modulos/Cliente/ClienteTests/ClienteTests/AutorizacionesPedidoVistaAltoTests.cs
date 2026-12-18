using ControlesUsuario.Dialogs;
using FakeItEasy;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Models;
using Nesto.Modulos.Cliente;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClienteTests
{
    /// <summary>
    /// 18/12/26: la ventana de Autorizaciones no cabía de alto a 1366×768: la solicitud elegida (fila Auto) crecía con sus avisos y sus dos
    /// rejillas y se comía la lista y los botones. Se monta la vista de verdad con una solicitud de cambios (la más alta) y se comprueba, en
    /// el hueco de Nesto a 1366×768 y a 1920×1080, que los botones se ven enteros, que la lista conserva alto y que las rejillas lo aprovechan.
    /// Deja las capturas en la carpeta temporal (autorizaciones_1366.png y autorizaciones_1920.png).
    /// </summary>
    [TestClass]
    public class AutorizacionesPedidoVistaAltoTests
    {
        // El hueco de la pestaña en Nesto maximizado: menos barra de tareas, título, cinta, cabecera de pestaña y menú lateral
        private const double ANCHO_1366 = 1110, ALTO_1366 = 520;
        private const double ANCHO_1920 = 1660, ALTO_1920 = 830;

        [TestMethod]
        public void A1366x768_LosBotonesSeVen_YLaListaConservaAlto() => Comprobar(ANCHO_1366, ALTO_1366, "autorizaciones_1366.png", altoMinimoLineas: 60);

        [TestMethod]
        public void A1920x1080_LosBotonesSeVen_YLasRejillasAprovechanElAlto() => Comprobar(ANCHO_1920, ALTO_1920, "autorizaciones_1920.png", altoMinimoLineas: 150);

        [TestMethod]
        public void SinElegida_LaListaOcupaTodoElAlto()
        {
            EnSta(() =>
            {
                AutorizacionesPedidoViewModel vm = Crear(elegir: false);
                (Window ventana, AutorizacionesPedidoView vista) = Montar(vm, ANCHO_1366, ALTO_1366);
                try
                {
                    var lista = (DataGrid)vista.FindName("RejillaSolicitudes");
                    Assert.IsTrue(lista.ActualHeight > ALTO_1366 * 0.6, $"Sin solicitud elegida la lista se queda con el alto ({lista.ActualHeight})");
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        [TestMethod]
        public void ProporcionAlto_ParteDelAltoConMinimo()
        {
            var conversor = new ProporcionAltoConverter { Minimo = 72 };
            Assert.AreEqual(150d, conversor.Convert(500d, typeof(double), "0.3", null));
            Assert.AreEqual(72d, conversor.Convert(100d, typeof(double), "0.3", null), "nunca menos del mínimo");
            Assert.AreEqual(72d, conversor.Convert(double.NaN, typeof(double), "0.3", null));
            Assert.AreEqual(72d, conversor.Convert(null, typeof(double), "0.3", null));
        }

        private static void Comprobar(double ancho, double alto, string captura, double altoMinimoLineas)
        {
            EnSta(() =>
            {
                AutorizacionesPedidoViewModel vm = Crear(elegir: true);
                (Window ventana, AutorizacionesPedidoView vista) = Montar(vm, ancho, alto);
                try
                {
                    GuardarCaptura(vista, captura);
                    Assert.AreEqual(3, vm.Lineas.Count, "Se han cargado las líneas de la elegida");
                    var botones = (FrameworkElement)vista.FindName("BotonesSolicitud");
                    Assert.IsTrue(((Panel)botones).Children.OfType<Button>().Count(b => b.Visibility == Visibility.Visible) >= 3, "Autorizar, Denegar y Abrir, a la vista");
                    foreach (Button boton in ((Panel)botones).Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible))
                    {
                        // Dentro del recuadro de la solicitud (que recorta lo que no le cabe) y de la vista
                        var panel = (FrameworkElement)vista.FindName("PanelSolicitud");
                        Rect caja = boton.TransformToAncestor(panel).TransformBounds(new Rect(0, 0, boton.ActualWidth, boton.ActualHeight));
                        Assert.IsTrue(caja.Bottom <= panel.ActualHeight + 0.5 && caja.Top >= 0,
                            $"«{boton.Content}» se ve entero (de {caja.Top:0} a {caja.Bottom:0} en un recuadro de {panel.ActualHeight:0})");
                        Rect enVista = panel.TransformToAncestor(vista).TransformBounds(new Rect(0, 0, panel.ActualWidth, panel.ActualHeight));
                        Assert.IsTrue(enVista.Bottom <= vista.ActualHeight + 0.5, $"El recuadro cabe en la vista ({enVista.Bottom:0} en {vista.ActualHeight:0})");
                    }

                    var lista = (DataGrid)vista.FindName("RejillaSolicitudes");
                    Assert.IsTrue(lista.ActualHeight >= 90, $"La lista conserva alto ({lista.ActualHeight})");
                    var lineas = (DataGrid)vista.FindName("RejillaLineas");
                    Assert.IsTrue(lineas.ActualHeight >= altoMinimoLineas, $"Las líneas tienen alto ({lineas.ActualHeight})");
                    var cambios = (DataGrid)vista.FindName("RejillaCambios");
                    Assert.IsTrue(cambios.ActualHeight >= 40, $"Los cambios tienen alto ({cambios.ActualHeight})");
                }
                finally
                {
                    ventana.Close();
                }
            });
        }

        private static AutorizacionesPedidoViewModel Crear(bool elegir)
        {
            var servicio = A.Fake<IServicioAutorizacionesPedido>();
            var dialogos = A.Fake<IServicioDialogos>();
            var configuracion = A.Fake<IConfiguracion>();
            A.CallTo(() => configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION)).Returns(true);
            A.CallTo(() => configuracion.usuario).Returns("NUEVAVISION\\Carlos");
            A.CallTo(() => configuracion.UsuarioSinDominio).Returns("Carlos");

            var solicitudes = new List<AutorizacionPedidoModel>();
            for (int i = 0; i < 9; i++)
            {
                solicitudes.Add(new AutorizacionPedidoModel
                {
                    Id = 20 + i,
                    Estado = "Pendiente",
                    Empresa = "1",
                    Cliente = (15191 + i).ToString(),
                    Contacto = "0",
                    NombreCliente = "CENTRO DE ESTÉTICA NÚMERO " + (i + 1),
                    NombreSolicitante = "Laura Villacieros",
                    FechaSolicitud = new DateTime(2026, 12, 17, 10, 5 + i, 0),
                    Importe = 150m + i,
                    PedidoExistente = i == 0 ? 931542 : null,
                    TextoPedidoExistente = i == 0 ? "Cambios en el pedido 931542" : null,
                    Motivos = new List<string> { "No se encuentra autorizado el descuento del 30 % del producto 45929 (CREMA HIDRATANTE 50 ML)" }
                });
            }
            AutorizacionPedidoModel detalle = solicitudes[0];
            detalle.Comentario = "La clienta lo habló con Alberto en la feria: le mantenemos el descuento del año pasado en toda la línea de cremas.";
            detalle.TextoOtraPendienteMismoPedido = "Hay otra petición pendiente en el mismo pedido (la 18, de Laura Villacieros).";
            detalle.TextoNoAplicable = "El pedido 931542 ha cambiado desde que se pidió: pida que lo vuelva a solicitar.";
            var pedido = new PedidoVentaDTO { empresa = "1", numero = 931542, cliente = "15191", contacto = "0" };
            pedido.Lineas.Add(new LineaPedidoVentaDTO { id = 1, Producto = "45929", texto = "CREMA HIDRATANTE 50 ML", Cantidad = 6, PrecioUnitario = 10m, DescuentoLinea = 0.3m });
            pedido.Lineas.Add(new LineaPedidoVentaDTO { id = 2, Producto = "39322", texto = "SÉRUM VITAMINA C", Cantidad = 2, PrecioUnitario = 24.5m });
            pedido.Lineas.Add(new LineaPedidoVentaDTO { id = 3, Producto = "40144", texto = "MASCARILLA ALGINATO 500 G", Cantidad = 1, PrecioUnitario = 31m });
            detalle.Pedido = pedido;
            detalle.Errores = new List<ErrorAutorizacionPedido> { new() { Producto = "45929", Motivo = "No se encuentra autorizado el descuento del 30 %" } };
            detalle.Cambios = new CambiosPedidoModel
            {
                Resumen = "1 línea añadida y 1 cambiada.",
                Anadidas = new List<LineaCambioPedidoModel> { new() { Tipo = "Añadida", NumeroOrden = 3, Producto = "40144", Descripcion = "MASCARILLA ALGINATO 500 G", Texto = "1 unidad a 31,00 €" } },
                Cambiadas = new List<LineaCambioPedidoModel> { new() { Tipo = "Cambiada", NumeroOrden = 1, Producto = "45929", Descripcion = "CREMA HIDRATANTE 50 ML", Texto = "Descuento 10 % → 30 %" } }
            };
            A.CallTo(() => servicio.Leer(A<bool>._, A<bool>._)).Returns(solicitudes);
            A.CallTo(() => servicio.LeerUna(20)).Returns(detalle);

            var vm = new AutorizacionesPedidoViewModel(servicio, dialogos, A.Fake<IAbridorPedidos>(), configuracion);
            vm.CargarAsync().GetAwaiter().GetResult();
            if (elegir)
            {
                vm.Seleccionada = vm.Solicitudes.First();
            }
            return vm;
        }

        // Sin ventana: la sesión de pruebas puede tener una pantalla más pequeña que la que se simula y la ventana se recortaría
        private static (Window, AutorizacionesPedidoView) Montar(AutorizacionesPedidoViewModel vm, double ancho, double alto)
        {
            var vista = new AutorizacionesPedidoView(vm);
            for (int i = 0; i < 4; i++)
            {
                vista.Measure(new Size(ancho, alto));
                vista.Arrange(new Rect(0, 0, ancho, alto));
                vista.UpdateLayout();
                Bombear();
            }
            return (new Window(), vista);
        }

        private static void EnSta(Action accion)
        {
            Exception error = null;
            var hilo = new Thread(() =>
            {
                try
                {
                    _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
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

        private static void Bombear()
        {
            var marco = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => marco.Continue = false));
            Dispatcher.PushFrame(marco);
        }

        private static void GuardarCaptura(FrameworkElement contenido, string nombre)
        {
            try
            {
                var mapa = new RenderTargetBitmap((int)Math.Max(1, contenido.ActualWidth), (int)Math.Max(1, contenido.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                var fondo = new DrawingVisual();
                using (DrawingContext dc = fondo.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, contenido.ActualWidth, contenido.ActualHeight));
                }
                mapa.Render(fondo);
                mapa.Render(contenido);
                var codificador = new PngBitmapEncoder();
                codificador.Frames.Add(BitmapFrame.Create(mapa));
                string ruta = Path.Combine(Path.GetTempPath(), nombre);
                using (FileStream fichero = File.Create(ruta))
                {
                    codificador.Save(fichero);
                }
                Console.WriteLine("Captura: " + ruta);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Sin captura: " + ex.Message);
            }
        }
    }
}

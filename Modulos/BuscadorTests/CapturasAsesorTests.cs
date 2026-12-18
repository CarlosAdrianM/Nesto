using ControlesUsuario.Models;
using ControlesUsuario.Services;
using FakeItEasy;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Menu;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using Nesto.Modulos.Buscador.ViewModels;
using Nesto.Modulos.Buscador.Views;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Nesto.Modulos.Buscador.Tests
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): las vistas se construyen (un XAML roto rompe aquí y no al abrir la pestaña) y se pintan
    /// con datos de ejemplo a 1366×768 y 1920×1080 (el hueco que queda bajo la cinta). Las capturas van a la carpeta de la
    /// variable NESTO_CAPTURAS_ASESOR si existe; si no, a la carpeta temporal.
    /// </summary>
    [TestClass]
    public class CapturasAsesorTests
    {
        // El hueco bajo la cinta y el título (maximizada, con la barra de tareas) y, en la pestaña, también bajo su cabecera
        private static readonly (string Nombre, int Ancho, int AltoInicio, int AltoPestana)[] TAMANOS =
        {
            ("1366", 1366, 560, 535),
            ("1920", 1920, 872, 847)
        };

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
            hilo.Join();
            if (error != null)
            {
                throw new AssertFailedException(error.ToString(), error);
            }
        }

        private static void Bombear()
        {
            for (int i = 0; i < 3; i++)
            {
                var marco = new DispatcherFrame();
                _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => marco.Continue = false));
                Dispatcher.PushFrame(marco);
            }
        }

        private static string Carpeta()
        {
            string carpeta = Environment.GetEnvironmentVariable("NESTO_CAPTURAS_ASESOR");
            if (string.IsNullOrWhiteSpace(carpeta))
            {
                carpeta = Path.Combine(Path.GetTempPath(), "capturas-asesor");
            }
            _ = Directory.CreateDirectory(carpeta);
            return carpeta;
        }

        private static void Capturar(FrameworkElement contenido, int ancho, int alto, string nombre, Action antes = null)
        {
            // El tamaño, en el contenido: la ventana puede no caber en la pantalla de la sesión (la recortaría)
            contenido.Width = ancho;
            contenido.Height = alto;
            var ventana = new Window
            {
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Left = -32000,
                Top = -32000,
                Content = contenido,
                FontFamily = new FontFamily("Segoe UI")
            };
            try
            {
                ventana.Show();
                Bombear();
                antes?.Invoke();
                Bombear();
                var mapa = new RenderTargetBitmap((int)contenido.ActualWidth, (int)contenido.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                mapa.Render(contenido);
                var codificador = new PngBitmapEncoder();
                codificador.Frames.Add(BitmapFrame.Create(mapa));
                using FileStream fichero = File.Create(Path.Combine(Carpeta(), nombre));
                codificador.Save(fichero);
            }
            finally
            {
                ventana.Close();
            }
        }

        #region Datos de ejemplo

        private static ProductoAsesorModel Producto(string referencia, string nombre, string porQue, int? disponible, decimal? precio, decimal tamano = 50, string familia = "Marca")
            => new ProductoAsesorModel
            {
                Producto = referencia, Nombre = nombre, PorQue = porQue, Disponible = disponible, Precio = precio, Tamano = tamano,
                UnidadMedida = "ml", Familia = familia
            };

        private static RespuestaAsesorModel RespuestaRecomendar() => new RespuestaAsesorModel
        {
            Charla = Guid.NewGuid(),
            Mensaje = 128,
            Tipo = "recomendar",
            PreguntaClave = "¿La clienta la quiere para el día o para la noche?",
            SegunRespuesta = new List<SegunRespuestaAsesorModel>
            {
                new SegunRespuestaAsesorModel { Si = "Para el día", Producto = "40123" },
                new SegunRespuestaAsesorModel { Si = "Para la noche", Producto = "40124" }
            },
            Opciones = new List<ProductoAsesorModel>
            {
                Producto("40123", "Crema hidratante intensiva con karité", "Repara la barrera de la piel muy seca y deja una película protectora que no engrasa.", 12, 24.9m),
                Producto("40124", "Bálsamo nutritivo de noche", "Más denso: trabaja durante la noche y la piel amanece sin tirantez.", 3, 31.5m),
                Producto("40125", "Leche corporal sin perfume", "Sin perfume ni alcohol, buena para pieles sensibles que además están secas.", 0, 14.2m, 250)
            },
            Puntos = new PuntosPreguntaModel { Ganados = 1, Total = 37 }
        };

        private static RespuestaAsesorModel RespuestaDuda() => new RespuestaAsesorModel
        {
            Charla = Guid.NewGuid(),
            Mensaje = 129,
            Tipo = "duda",
            Respuesta = "Sí, se pueden usar juntos: primero el sérum, que penetra mejor sobre la piel limpia, y después la crema para sellar la hidratación. Conviene esperar un minuto entre uno y otro.",
            Sabe = "parte",
            Nombrados = new List<ProductoAsesorModel>
            {
                Producto("38110", "Sérum de ácido hialurónico", null, 25, 29.9m, 30),
                Producto("40123", "Crema hidratante intensiva con karité", null, 12, 24.9m)
            }
        };

        private static RespuestaAsesorModel RespuestaConAviso() => new RespuestaAsesorModel
        {
            Charla = Guid.NewGuid(),
            Mensaje = 130,
            Tipo = "recomendar",
            Aviso = "Durante el embarazo, consulte siempre con su médico antes de usar productos con retinol o ácidos.",
            Opciones = new List<ProductoAsesorModel>
            {
                Producto("41001", "Aceite corporal antiestrías", "Sin retinol ni ácidos; pensado para la piel que se estira durante el embarazo.", 8, 19.95m, 100),
                Producto("41002", "Crema elasticidad de manteca de cacao", "Muy nutritiva y con ingredientes sencillos.", 5, 16.5m, 200)
            }
        };

        private static MarcadorAsesorModel Marcador() => new MarcadorAsesorModel
        {
            Yo = new YoMarcadorModel { Usuario = "carlos", Nombre = "carlos", Puntos = 46, PuntosSemana = 12, Puesto = 3, PuestoSemana = 1, PreguntasAportadas = 9, Hoy = 5 },
            Semana = new List<PuestoMarcadorModel>
            {
                new PuestoMarcadorModel { Puesto = 1, Usuario = "carlos", Nombre = "carlos", Puntos = 12, EsYo = true },
                new PuestoMarcadorModel { Puesto = 1, Usuario = "laura", Nombre = "laura", Puntos = 12 },
                new PuestoMarcadorModel { Puesto = 3, Usuario = "alfredo", Nombre = "alfredo", Puntos = 7 },
                new PuestoMarcadorModel { Puesto = 4, Usuario = "aida", Nombre = "aida", Puntos = 2 }
            },
            Total = new List<PuestoMarcadorModel>
            {
                new PuestoMarcadorModel { Puesto = 1, Usuario = "alfredo", Nombre = "alfredo", Puntos = 80 },
                new PuestoMarcadorModel { Puesto = 2, Usuario = "laura", Nombre = "laura", Puntos = 61 },
                new PuestoMarcadorModel { Puesto = 3, Usuario = "carlos", Nombre = "carlos", Puntos = 46, EsYo = true }
            },
            Conceptos = new List<ConceptoPuntosModel>
            {
                new ConceptoPuntosModel { Concepto = "Preguntar", Texto = "Hacer una pregunta nueva (hasta 10 al día)", Puntos = 1 },
                new ConceptoPuntosModel { Concepto = "Juzgar", Texto = "Juzgar una opción", Puntos = 2 },
                new ConceptoPuntosModel { Concepto = "Motivo", Texto = "Explicar por qué no encaja", Puntos = 3 },
                new ConceptoPuntosModel { Concepto = "Orden", Texto = "Cambiar el orden", Puntos = 2 },
                new ConceptoPuntosModel { Concepto = "EchaEnFalta", Texto = "Proponer un producto que falta", Puntos = 5 },
                new ConceptoPuntosModel { Concepto = "FaltaPreguntar", Texto = "Decir qué habría preguntado antes", Puntos = 4 },
                new ConceptoPuntosModel { Concepto = "Dano", Texto = "Avisar de una respuesta que puede hacer daño", Puntos = 5 },
                new ConceptoPuntosModel { Concepto = "Reto", Texto = "Responder el reto de un compañero", Puntos = 3 },
                new ConceptoPuntosModel { Concepto = "Confirmado", Texto = "Coincidir con otro compañero", Puntos = 5 },
                new ConceptoPuntosModel { Concepto = "Criterio", Texto = "Que su aportación acabe en un criterio", Puntos = 50 }
            }
        };

        private static (AsesorViewModel, IServicioAsesor) Pestana(params RespuestaAsesorModel[] respuestas)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Marcador()).Returns(Marcador());
            A.CallTo(() => servicio.Valorar(A<int>._, A<ValoracionAsesorModel>._)).Returns(new RespuestaValoracionModel
            {
                Puntos = new PuntosValoracionModel { Ganados = 2, Total = 48, Desglose = new List<DesglosePuntosModel> { new DesglosePuntosModel { Concepto = "Juzgar", Texto = "Juzgar una opción", Puntos = 4 } } }
            });
            if (respuestas.Length > 0)
            {
                A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).ReturnsNextFromSequence(respuestas);
            }
            var estado = new EstadoAsesor(servicio);
            estado.Actualizar(Marcador());
            var vm = new AsesorViewModel(servicio, estado, A.Fake<IServicioNavegacion>(), new SinPasosAsesorEnVivo(), (Action<Exception, string>)null, a => a());
            return (vm, servicio);
        }

        private static InicioAsesorViewModel Inicio()
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Marcador()).Returns(Marcador());
            A.CallTo(() => servicio.Reto(false)).Returns(new RetoAsesorModel
            {
                Mensaje = 97, Pregunta = "¿Qué crema recomendaría a una mujer de 35 años con la piel muy seca y algo sensible?", ValoradoPor = 2, PuntosPosibles = 9
            });
            var elementos = new List<ElementoMenuBase>
            {
                new ElementoMenu(MapaMenuPorRol.Clave("Productos", "Mantenimiento", "Ficha")) { Titulo = "Ficha", Comando = new AsesorViewModelsTests.Comando() },
                new ElementoMenu(MapaMenuPorRol.Clave("Productos", "Mantenimiento", "Extracto")) { Titulo = "Extracto", Comando = new AsesorViewModelsTests.Comando() }
            };
            CatalogoMenu catalogo = CatalogoMenu.Construir(elementos, null);
            IServicioBusquedaAutocomplete productos = A.Fake<IServicioBusquedaAutocomplete>();
            A.CallTo(() => productos.BuscarSugerenciasAsync(A<string>._, A<string>._, A<int>._, A<CancellationToken>._))
                .Returns(Task.FromResult<IList<AutocompleteItem>>(new List<AutocompleteItem>
                {
                    new AutocompleteItem { Id = "40123", Texto = "Crema hidratante intensiva con karité", TextoSecundario = "Marca", Tamanno = 50, UnidadMedida = "ml" },
                    new AutocompleteItem { Id = "40124", Texto = "Bálsamo nutritivo de noche", TextoSecundario = "Marca", Tamanno = 50, UnidadMedida = "ml" },
                    new AutocompleteItem { Id = "40125", Texto = "Leche corporal sin perfume", TextoSecundario = "Otra marca", Tamanno = 250, UnidadMedida = "ml" }
                }));
            return new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => catalogo, productos, null,
                (ms, ct) => Task.CompletedTask);
        }

        /// <summary>Como la pantalla principal de MainWindow: el usuario arriba a la derecha, la barra en medio y el equipo abajo.</summary>
        private static FrameworkElement PantallaPrincipal(InicioAsesorView vista)
        {
            var raiz = new Grid { Background = Brushes.White };
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raiz.RowDefinitions.Add(new RowDefinition());
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var usuario = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 24, 0) };
            usuario.Children.Add(new TextBlock { Text = "Carlos", FontSize = 15, Foreground = Brushes.DarkSlateGray, HorizontalAlignment = HorizontalAlignment.Center });
            usuario.Children.Add(new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2, 0, 0), Width = 48,
                Background = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)) });
            raiz.Children.Add(usuario);
            Grid.SetRow(vista, 1);
            raiz.Children.Add(vista);
            var pie = new TextBlock { Text = "RDS2016  ·  Delegación ALG", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x94, 0xA3)),
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
            Grid.SetRow(pie, 2);
            raiz.Children.Add(pie);
            return raiz;
        }

        #endregion

        [TestMethod]
        public void Vistas_SeConstruyenSinErrores()
        {
            EnSta(() =>
            {
                (AsesorViewModel vm, _) = Pestana();
                Assert.IsNotNull(new AsesorView(vm).Content);
                Assert.IsNotNull(new InicioAsesorView(Inicio()).Content);
                Assert.IsNotNull(new BuscadorMenuBar().Content);
            });
        }

        [TestMethod]
        public void Captura_PantallaPrincipal_ConSugerencias()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, int alto, _) in TAMANOS)
                {
                    InicioAsesorViewModel inicio = Inicio();
                    inicio.CargarJuegoAsync().GetAwaiter().GetResult();
                    Capturar(PantallaPrincipal(new InicioAsesorView(inicio)), ancho, alto, $"principal_{nombre}.png");

                    InicioAsesorViewModel conTexto = Inicio();
                    conTexto.CargarJuegoAsync().GetAwaiter().GetResult();
                    conTexto.Texto = "crema";
                    Assert.IsTrue(conTexto.Sugerencias.Count > 3);
                    Capturar(PantallaPrincipal(new InicioAsesorView(conTexto)), ancho, alto, $"principal_sugerencias_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Pestana_TresOpcionesYPreguntaClave_DudaYAviso()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    (AsesorViewModel recomendar, _) = Pestana(RespuestaRecomendar());
                    recomendar.PreguntarAsync("¿Qué crema le doy a una clienta con la piel muy seca?").GetAwaiter().GetResult();
                    var vista = new AsesorView(recomendar);
                    Capturar(vista, ancho, alto, $"turno_recomendar_{nombre}.png", () =>
                    {
                        TurnoAsesorViewModel turno = recomendar.Turnos[0];
                        turno.Tarjetas[1].NoEncajaCommand.Execute(null);
                        turno.Tarjetas[0].RecomendariaCommand.Execute(null);
                    });
                    Capturar(new AsesorView(recomendar), ancho, alto + 900, $"turno_recomendar_juego_{nombre}.png", () =>
                    {
                        recomendar.Turnos[0].AnadirEnFalta("39001", "Crema reparadora para pieles atópicas");
                    });

                    (AsesorViewModel duda, _) = Pestana(RespuestaDuda());
                    duda.PreguntarAsync("¿Se puede usar el sérum de hialurónico con la crema de karité?").GetAwaiter().GetResult();
                    Capturar(new AsesorView(duda), ancho, alto, $"turno_duda_{nombre}.png");

                    (AsesorViewModel aviso, _) = Pestana(RespuestaConAviso());
                    aviso.PreguntarAsync("Algo para las estrías en el embarazo").GetAwaiter().GetResult();
                    Capturar(new AsesorView(aviso), ancho, alto, $"turno_aviso_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Pestana_ClasificacionYEspera()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    (AsesorViewModel vm, _) = Pestana(RespuestaRecomendar());
                    vm.PreguntarAsync("¿Qué crema le doy a una clienta con la piel muy seca?").GetAwaiter().GetResult();
                    vm.AbrirMarcadorAsync().GetAwaiter().GetResult();
                    Assert.IsTrue(vm.MostrarMarcador);
                    Capturar(new AsesorView(vm), ancho, alto, $"clasificacion_{nombre}.png");

                    (AsesorViewModel espera, IServicioAsesor servicio) = Pestana();
                    A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(new TaskCompletionSource<RespuestaAsesorModel>().Task);
                    _ = espera.PreguntarAsync("Champú para cabello graso con caspa");
                    Capturar(new AsesorView(espera), ancho, alto, $"esperando_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Reto()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    (AsesorViewModel vm, IServicioAsesor servicio) = Pestana();
                    A.CallTo(() => servicio.Reto(A<bool>._)).Returns(new RetoAsesorModel
                    {
                        Mensaje = 97,
                        Pregunta = "¿Qué crema recomendaría a una mujer de 35 años con la piel muy seca?",
                        Opciones = RespuestaRecomendar().Opciones,
                        ValoradoPor = 2,
                        PuntosPosibles = 9
                    });
                    vm.CargarRetoAsync(otro: false).GetAwaiter().GetResult();
                    Capturar(new AsesorView(vm), ancho, alto + 700, $"reto_{nombre}.png");
                }
            });
        }
    }
}

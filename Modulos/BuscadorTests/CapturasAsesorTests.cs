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
using System.Windows.Input;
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

        private static InicioAsesorViewModel Inicio(int? validaciones = null, bool conVideos = false)
        {
            IServicioAsesor servicio = A.Fake<IServicioAsesor>();
            A.CallTo(() => servicio.Marcador()).Returns(Marcador());
            A.CallTo(() => servicio.ValidacionesPendientes()).Returns(validaciones);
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
            IServicioVideosAsesor videos = null;
            if (conVideos)
            {
                // Datos inventados
                videos = A.Fake<IServicioVideosAsesor>();
                A.CallTo(() => videos.Buscar(A<string>._, A<int>._, A<CancellationToken>._)).Returns(Task.FromResult<IReadOnlyList<VideoAsesorModel>>(
                    new List<VideoAsesorModel>
                    {
                        new VideoAsesorModel { Id = 1, Titulo = "Protocolo de hidratación profunda para pieles secas", EsUnProtocolo = true,
                            FechaPublicacion = new DateTime(2026, 11, 12), TiempoAparicion = 205, ProductoCoincidente = "Crema hidratante intensiva" },
                        new VideoAsesorModel { Id = 2, Titulo = "Rutina de noche en cabina: paso a paso", EsUnProtocolo = true,
                            FechaPublicacion = new DateTime(2026, 10, 3) },
                        new VideoAsesorModel { Id = 3, Titulo = "Novedades de temporada en cremas corporales", EsUnProtocolo = false,
                            FechaPublicacion = new DateTime(2026, 9, 21), TiempoAparicion = 3725, ProductoCoincidente = "Leche corporal sin perfume" }
                    }));
            }
            return new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => catalogo, productos, null,
                (ms, ct) => Task.CompletedTask, videos, A.Fake<IAbridorEnlaces>());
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
                Assert.IsNotNull(new GestionAsesorView(Gestion().Item1).Content);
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

        /// <summary>
        /// 30/12/26: la vista de verdad engancha su temporizador al cargarse y lo suelta al cerrarse; un ejemplo largo no mueve la barra.
        /// </summary>
        [TestMethod]
        public void Captura_PantallaPrincipal_ConUnEjemploDeFondo()
        {
            EnSta(() =>
            {
                InicioAsesorViewModel inicio = Inicio();
                string largo = "¿" + string.Concat(Enumerable.Repeat("Qué crema le doy a una clienta con rosácea ", 5)).Trim() + "?";
                inicio.RotacionAyuda.PonerEjemplos(new[] { largo });
                var vista = new InicioAsesorView(inicio);
                var barra = (FrameworkElement)vista.FindName("Barra");
                var ayuda = (TextBlock)vista.FindName("AyudaBarra");
                Capturar(PantallaPrincipal(vista), 1366, 560, "principal_ejemplo_1366.png", () =>
                {
                    Size antes = barra.RenderSize;
                    double altoTexto = ayuda.ActualHeight;
                    var reloj = new RelojManual();
                    inicio.RotacionAyuda.PonerEjemplos(new[] { largo });
                    inicio.RotacionAyuda.Enganchar(reloj);
                    inicio.RotacionAyuda.SeVe = true;
                    reloj.Pasa();
                    vista.UpdateLayout();
                    Assert.AreEqual("Ejemplo: " + largo, ayuda.Text);
                    Assert.AreEqual(antes, barra.RenderSize);
                    Assert.AreEqual(altoTexto, ayuda.ActualHeight);
                });
                vista.DataContext = null; // el desmontaje no puede romper
                Bombear();
                Assert.IsFalse(inicio.RotacionAyuda.Corriendo, "Al descargarse la vista se para y se suelta");
            });
        }

        /// <summary>30/12/26: al volver a Nesto la barra coge el foco sola, sin seleccionar lo escrito, y no se lo quita a otra caja.</summary>
        [TestMethod]
        public void Foco_AlVolverANesto_ConLaVentanaDeVerdad()
        {
            EnSta(() =>
            {
                InicioAsesorViewModel inicio = Inicio();
                var vista = new InicioAsesorView(inicio);
                var barra = (TextBox)vista.FindName("CajaBarra");
                var otraCaja = new TextBox();
                var boton = new Button { Content = "x" };
                var raiz = new DockPanel();
                raiz.Children.Add(otraCaja);
                raiz.Children.Add(boton);
                raiz.Children.Add(vista);
                bool activa = false;
                vista.EstaActiva = _ => activa;
                Capturar(raiz, 1366, 560, "principal_foco_1366.png", () =>
                {
                    void Vuelve() { vista.RecuperarFoco(); Bombear(); }

                    _ = Keyboard.Focus(boton);
                    Vuelve();
                    Assert.IsFalse(barra.IsKeyboardFocused, "Con otra ventana delante, no");

                    activa = true;
                    inicio.Texto = "crema";
                    Vuelve();
                    Assert.IsTrue(barra.IsKeyboardFocused);
                    Assert.AreEqual((5, 0), (barra.CaretIndex, barra.SelectionLength));

                    barra.CaretIndex = 2;
                    Vuelve();
                    Assert.AreEqual(2, barra.CaretIndex, "Si ya lo tenía, el cursor se queda donde estaba");

                    _ = Keyboard.Focus(otraCaja);
                    Vuelve();
                    Assert.IsTrue(otraCaja.IsKeyboardFocused, "Estaba escribiendo en otra caja");

                    vista.Visibility = Visibility.Collapsed;
                    _ = Keyboard.Focus(boton);
                    Vuelve();
                    Assert.IsTrue(boton.IsKeyboardFocused, "Con la pantalla tapada, no");
                });
                vista.RecuperarFoco(); // ya descargada: nada
                Bombear();
            });
        }

        private sealed class RelojManual : ITemporizadorRotacion
        {
            public event EventHandler Tic;
            public void Iniciar(TimeSpan intervalo) { }
            public void Parar() { }
            public void Pasa() => Tic?.Invoke(this, EventArgs.Empty);
        }

        [TestMethod]
        public void Captura_PantallaPrincipal_ConVideos()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, int alto, _) in TAMANOS)
                {
                    InicioAsesorViewModel conVideos = Inicio(conVideos: true);
                    conVideos.CargarJuegoAsync().GetAwaiter().GetResult();
                    conVideos.Texto = "¿Qué crema le doy a una clienta con la piel muy seca?";
                    Assert.AreEqual(3, conVideos.Sugerencias.Count(s => s.Tipo == TipoSugerenciaInicio.Video));
                    Assert.AreEqual("Vídeos", conVideos.Sugerencias.Last(s => s.EsTitulo).Texto);
                    Capturar(PantallaPrincipal(new InicioAsesorView(conVideos)), ancho, alto, $"principal_videos_{nombre}.png");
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

        #region Validar, trivial y supervisión (Carlos 18/12/26: datos inventados y neutros)

        private static ValidacionAsesorModel ValidacionEjemplo() => new ValidacionAsesorModel
        {
            Propuesta = 41,
            Pregunta = "¿Qué champú le doy a un cliente con el cuero cabelludo graso que se lava el pelo a diario?",
            Antes = "Antes preguntó: «algo suave para lavar a diario»",
            Respuesta = new RespuestaPropuestaModel
            {
                Tipo = "recomendar",
                Opciones = new List<ProductoAsesorModel>
                {
                    Producto("20101", "Champú equilibrante de uso frecuente", "Suave y pensado para lavar a diario.", 9, 12.5m, 250),
                    Producto("20102", "Champú purificante de arcilla", "Limpia en profundidad; mejor dos veces por semana.", 4, 14.9m, 250)
                }
            },
            Criterio = new CriterioCartaModel
            {
                Texto = "Para un cuero cabelludo graso que se lava a diario, recomendar primero un champú suave sin siliconas y dejar el purificante para una o dos veces por semana.",
                Productos = new List<ProductoCriterioDetalleModel>
                {
                    new ProductoCriterioDetalleModel { Producto = "20101", Nombre = "Champú equilibrante de uso frecuente", Sentido = "Recomendar", Disponible = 9 },
                    new ProductoCriterioDetalleModel { Producto = "20103", Nombre = "Champú con siliconas extra brillo", Sentido = "Evitar", Disponible = 0 }
                }
            },
            Tipo = "EchaEnFalta",
            PuntosPosibles = 5,
            Texto = "Texto de la API que la carta no enseña"
        };

        private static TrivialAsesorModel TrivialEjemplo(bool obligatorio) => new TrivialAsesorModel
        {
            Id = 41,
            Afirmacion = "Sobre «champú para cuero cabelludo graso»: para lavar a diario, mejor un champú suave sin siliconas que uno purificante.",
            Obligatorio = obligatorio,
            Productos = new List<ProductoCriterioModel>
            {
                new ProductoCriterioModel { Producto = "20101", Nombre = "Champú equilibrante de uso frecuente", Sentido = "recomendar" },
                new ProductoCriterioModel { Producto = "20104", Nombre = "Champú purificante intensivo", Sentido = "evitar" }
            }
        };

        [TestMethod]
        public void Captura_DudaTecnica_PantallaPrincipalCartaYPuntosNegativos()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, int altoInicio, int alto) in TAMANOS)
                {
                    (AsesorViewModel vm, IServicioAsesor servicio) = Pestana();
                    A.CallTo(() => servicio.SoyFormadora()).Returns(new SoyFormadoraModel { EsFormadora = true, Pendientes = 1 });
                    A.CallTo(() => servicio.DudasPendientes()).Returns(new List<DudaTecnicaModel> { DudaTecnicaTests.Ejemplo(decide: true) });
                    A.CallTo(() => servicio.MisApuntes()).Returns(new List<ApuntePuntosModel>
                    {
                        new ApuntePuntosModel { Fecha = new DateTime(2026, 12, 29), Texto = "Una formadora decide que un criterio que usted aportó no es correcto", Puntos = -2,
                            Motivo = "Una formadora (X) ha revisado su criterio «uno» y ha decidido que lo correcto es «dos». Se le restan 2 puntos." },
                        new ApuntePuntosModel { Fecha = new DateTime(2026, 12, 28), Texto = "Valorar el reto (la pregunta de un compañero)", Puntos = 3 }
                    });
                    var inicio = new InicioAsesorViewModel(servicio, new EstadoAsesor(servicio), A.Fake<IServicioNavegacion>(), () => CatalogoMenu.Construir(new List<ElementoMenuBase>(), null),
                        A.Fake<IServicioBusquedaAutocomplete>(), null, (ms, ct) => Task.CompletedTask);
                    inicio.CargarJuegoAsync().GetAwaiter().GetResult();
                    Assert.IsTrue(inicio.HayDudas);
                    Capturar(PantallaPrincipal(new InicioAsesorView(inicio)), ancho, altoInicio, $"duda_principal_{nombre}.png");

                    vm.ValidarAsync().GetAwaiter().GetResult();
                    vm.Duda.ElegirAsync(RespuestasDuda.NO_ES_CONTRADICCION).GetAwaiter().GetResult();
                    vm.AbrirMarcadorAsync().GetAwaiter().GetResult();
                    Capturar(new AsesorView(vm), ancho, alto + 350, $"duda_carta_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Validar_PantallaPrincipalYCarta()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, int altoInicio, int alto) in TAMANOS)
                {
                    InicioAsesorViewModel inicio = Inicio(validaciones: 3);
                    inicio.CargarJuegoAsync().GetAwaiter().GetResult();
                    Assert.AreEqual("Hay 3 afirmaciones por validar", inicio.TextoValidaciones);
                    Capturar(PantallaPrincipal(new InicioAsesorView(inicio)), ancho, altoInicio, $"validar_principal_{nombre}.png");

                    (AsesorViewModel vm, IServicioAsesor servicio) = Pestana();
                    A.CallTo(() => servicio.SiguienteValidacion(A<bool>._)).Returns(ValidacionEjemplo());
                    A.CallTo(() => servicio.ValidacionesPendientes()).Returns(3);
                    A.CallTo(() => servicio.Votar(A<int>._, A<VotoValidacionModel>._)).Returns(new RespuestaVotoModel
                    {
                        Estado = EstadosPropuesta.EN_VOTACION, Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 48 }
                    });
                    vm.CargarValidacionAsync(otra: false).GetAwaiter().GetResult();
                    Capturar(new AsesorView(vm), ancho, alto + 250, $"validar_carta_{nombre}.png");
                    Assert.IsFalse(vm.Validacion.ContextoAbierto);
                    Capturar(new AsesorView(vm), ancho, alto + 450, $"validar_de_donde_sale_{nombre}.png", () => vm.Validacion.ContextoAbierto = true);
                    vm.Validacion.ContextoAbierto = false;
                    Capturar(new AsesorView(vm), ancho, alto + 250, $"validar_votado_{nombre}.png", () =>
                    {
                        vm.Validacion.Motivo = "El purificante a diario reseca";
                        vm.Validacion.VotarAsync(VotosValidacion.SI).GetAwaiter().GetResult();
                    });

                    (AsesorViewModel sin, IServicioAsesor servicioSin) = Pestana();
                    A.CallTo(() => servicioSin.SiguienteValidacion(A<bool>._)).Returns(Task.FromResult<ValidacionAsesorModel>(null));
                    sin.CargarValidacionAsync(otra: false).GetAwaiter().GetResult();
                    Capturar(new AsesorView(sin), ancho, alto, $"validar_sin_afirmaciones_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Trivial_EsperaPlegadoYObligatorio()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    // Mientras se prepara la respuesta
                    (AsesorViewModel espera, IServicioAsesor servicio) = Pestana();
                    A.CallTo(() => servicio.Trivial(A<string>._)).Returns(TrivialEjemplo(obligatorio: false));
                    A.CallTo(() => servicio.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(new TaskCompletionSource<RespuestaAsesorModel>().Task);
                    _ = espera.PreguntarAsync("Champú para cabello graso con caspa");
                    Assert.IsTrue(espera.Turnos[0].HayTrivial);
                    Capturar(new AsesorView(espera), ancho, alto, $"trivial_espera_{nombre}.png");

                    // Votó y llegó la respuesta: plegado con «+2 puntos»
                    (AsesorViewModel plegado, IServicioAsesor servicio2) = Pestana();
                    var respuesta = new TaskCompletionSource<RespuestaAsesorModel>();
                    A.CallTo(() => servicio2.Trivial(A<string>._)).Returns(TrivialEjemplo(obligatorio: false));
                    A.CallTo(() => servicio2.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(respuesta.Task);
                    A.CallTo(() => servicio2.Votar(A<int>._, A<VotoValidacionModel>._)).Returns(new RespuestaVotoModel { Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 48 } });
                    Task pregunta = plegado.PreguntarAsync("Champú para cabello graso con caspa");
                    plegado.Turnos[0].Trivial.VotarAsync(VotosValidacion.SI).GetAwaiter().GetResult();
                    respuesta.SetResult(RespuestaRecomendar());
                    pregunta.GetAwaiter().GetResult();
                    Capturar(new AsesorView(plegado), ancho, alto, $"trivial_plegado_{nombre}.png");

                    // Obligatorio: la respuesta está lista pero espera al voto
                    (AsesorViewModel obligatorio, IServicioAsesor servicio3) = Pestana();
                    A.CallTo(() => servicio3.Trivial(A<string>._)).Returns(TrivialEjemplo(obligatorio: true));
                    A.CallTo(() => servicio3.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._)).Returns(RespuestaRecomendar());
                    obligatorio.PreguntarAsync("Champú para cabello graso con caspa").GetAwaiter().GetResult();
                    Assert.IsTrue(obligatorio.Turnos[0].RespuestaRetenida);
                    Capturar(new AsesorView(obligatorio), ancho, alto, $"trivial_obligatorio_{nombre}.png");
                }
            });
        }

        [TestMethod]
        public void Captura_Verificacion_YNoEsPregunta()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    AsesorViewModel ConCarta(bool decide)
                    {
                        (AsesorViewModel vm, IServicioAsesor servicio) = Pestana();
                        A.CallTo(() => servicio.SiguienteVerificacion(A<bool>._, A<int?>._)).Returns(VerificacionesAsesorTests.Carta(decide: decide));
                        A.CallTo(() => servicio.VotarVerificacion(A<int>._, A<VotoVerificacionModel>._)).Returns(new RespuestaVerificacionModel
                        {
                            Texto = "¡Gracias! Con su respuesta queda verificada.",
                            Puntos = new PuntosPreguntaModel { Ganados = 2, Total = 57 }
                        });
                        vm.CargarRetoAsync(otro: false).GetAwaiter().GetResult();
                        Assert.IsTrue(vm.EnVerificacion);
                        return vm;
                    }

                    Capturar(new AsesorView(ConCarta(decide: true)), ancho, alto, $"verificacion_{nombre}.png");
                    AsesorViewModel motivo = ConCarta(decide: false);
                    motivo.Verificacion.ElegirAsync(VotosVerificacion.EN_PARTE).GetAwaiter().GetResult();
                    motivo.Verificacion.Motivo = "Le falta";
                    Capturar(new AsesorView(motivo), ancho, alto, $"verificacion_motivo_{nombre}.png");
                    AsesorViewModel votada = ConCarta(decide: false);
                    votada.Verificacion.ElegirAsync(VotosVerificacion.SI).GetAwaiter().GetResult();
                    Capturar(new AsesorView(votada), ancho, alto, $"verificacion_votada_{nombre}.png");

                    (AsesorViewModel referencia, IServicioAsesor servicio2) = Pestana();
                    A.CallTo(() => servicio2.Trivial(A<string>._)).Returns(TrivialEjemplo(obligatorio: true));
                    A.CallTo(() => servicio2.Preguntar(A<PreguntaAsesorModel>._, A<CancellationToken>._))
                        .Returns(VerificacionesAsesorTests.NoEsPregunta(new ProductoBuscadoModel { Producto = "24344", Nombre = "Crema hidratante" }));
                    referencia.PreguntarAsync("24344").GetAwaiter().GetResult();
                    Capturar(new AsesorView(referencia), ancho, alto, $"no_es_pregunta_{nombre}.png");

                    (GestionAsesorViewModel gestion, IServicioGestionAsesor servicio3) = Gestion();
                    A.CallTo(() => servicio3.ResumenVerificaciones()).Returns(VerificacionesAsesorTests.ResumenEjemplo());
                    A.CallTo(() => servicio3.Verificaciones(A<string>._)).Returns(VerificacionesAsesorTests.EnRevisionEjemplo());
                    gestion.RecargarAsync().GetAwaiter().GetResult();
                    gestion.PestanaSeleccionada = GestionAsesorViewModel.PESTANA_VERIFICACIONES;
                    Capturar(new GestionAsesorView(gestion), ancho, alto, $"gestion_verificaciones_{nombre}.png");

                    (AsesorViewModel formadora, IServicioAsesor servicio4) = Pestana();
                    A.CallTo(() => servicio4.SoyFormadora()).Returns(new SoyFormadoraModel { EsFormadora = true, Pendientes = 2 });
                    A.CallTo(() => servicio4.RespuestasEnRevision()).Returns(VerificacionesAsesorTests.EnRevisionEjemplo());
                    formadora.ContarDudasAsync().GetAwaiter().GetResult();
                    formadora.VerRevisionCommand.Execute(null);
                    Assert.IsTrue(formadora.ViendoRevision);
                    Capturar(new AsesorView(formadora), ancho, alto, $"en_revision_formadora_{nombre}.png");
                }
            });
        }

        private static PropuestaCriterioModel PropuestaEjemplo(int id, string estado, string pregunta, bool seguridad = false, string clave = null) => new PropuestaCriterioModel
        {
            Propuesta = id,
            Estado = estado,
            Tipo = seguridad ? "Dano" : "EchaEnFalta",
            Seguridad = seguridad,
            Mensaje = 100 + id,
            FechaMensaje = new DateTime(2026, 12, 18, 10, 31, 0),
            PreguntadoPor = "usuario1",
            Pregunta = pregunta,
            Antes = id == 7 ? "Antes preguntó: «algo suave para lavar a diario»" : null,
            RespuestaResumen = "Champú equilibrante de uso frecuente · Champú purificante de arcilla",
            Criterio = new CriterioRedactadoModel
            {
                Pregunta = "cuero cabelludo graso, lavado diario",
                Texto = "Recomendar primero un champú suave sin siliconas y dejar el purificante para una o dos veces por semana.",
                Productos = new List<ProductoCriterioModel>
                {
                    new ProductoCriterioModel { Producto = "20101", Nombre = "Champú equilibrante de uso frecuente", Sentido = "Recomendar" },
                    new ProductoCriterioModel { Producto = "20103", Nombre = "Champú con siliconas extra brillo", Sentido = "Evitar" }
                }
            },
            Aportaciones = new List<AportacionPropuestaModel>
            {
                new AportacionPropuestaModel { Usuario = "usuario2", Tipo = "EchaEnFalta", Producto = "20101", NombreProducto = "Champú equilibrante", Texto = "El purificante a diario reseca" },
                new AportacionPropuestaModel { Usuario = "usuario3", Tipo = "Motivo", Texto = "Las siliconas apelmazan el pelo graso" }
            },
            Autores = new List<string> { "usuario2", "usuario3" },
            Votos = new List<VotoPropuestaModel>
            {
                new VotoPropuestaModel { Usuario = "usuario4", Voto = "Si", Motivo = "Es lo que hacemos en cabina", Fiabilidad = new FiabilidadVotanteModel { Contestadas = 7, Aciertos = 6, Cuenta = true } },
                new VotoPropuestaModel { Usuario = "usuario5", Voto = "NoSe" },
                new VotoPropuestaModel { Usuario = "usuario7", Voto = "Si", EsDirectoraTecnica = true },
                new VotoPropuestaModel { Usuario = "usuario6", Voto = "No", Fiabilidad = new FiabilidadVotanteModel { Contestadas = 6, Aciertos = 2, Cuenta = false } }
            },
            Si = 3, No = 1, NoSe = 1,
            FaltanParaDecidir = estado == EstadosPropuesta.EN_VOTACION ? 1 : (int?)null,
            SoloDirectoraTecnica = seguridad,
            CriterioClave = clave,
            CriterioActivo = clave == null ? (bool?)null : true,
            DecididaPor = estado == EstadosPropuesta.ACEPTADA ? "Votos" : estado == EstadosPropuesta.RECHAZADA ? "DirectoraTecnica:usuario7" : null,
            Decidida = estado == EstadosPropuesta.ACEPTADA || estado == EstadosPropuesta.RECHAZADA ? new DateTime(2026, 12, 18, 12, 5, 0) : (DateTime?)null,
            Fecha = new DateTime(2026, 12, 18, 10, 40, 0),
            Intentos = estado == EstadosPropuesta.SIN_REDACTAR ? 2 : 0,
            UltimoError = estado == EstadosPropuesta.SIN_REDACTAR ? "El modelo no estaba disponible." : null
        };

        private static (GestionAsesorViewModel, IServicioGestionAsesor) Gestion()
        {
            IServicioGestionAsesor servicio = A.Fake<IServicioGestionAsesor>();
            A.CallTo(() => servicio.Resumen()).Returns(new ResumenGestionModel
            {
                PreguntasHoy = 12, PreguntasSemana = 85, Valoraciones = 140, Participantes = 9, VotosSemana = 37, PropuestasEnVotacion = 6, Seguridad = 2,
                SinRedactar = 1, AceptadasSolasSemana = 3, RechazadasSemana = 1, CriteriosDelJuego = 14, GastoHoyUsd = 0.42m, GastoMesUsd = 8.1m
            });
            var filas = new List<PropuestaCriterioModel>
            {
                PropuestaEjemplo(7, EstadosPropuesta.EN_VOTACION, "¿Qué champú le doy a un cliente con el cuero cabelludo graso que se lava el pelo a diario?"),
                PropuestaEjemplo(8, EstadosPropuesta.EN_VOTACION, "Mascarilla para pelo teñido muy castigado", seguridad: false),
                PropuestaEjemplo(9, EstadosPropuesta.EN_VOTACION, "Crema de manos para una clienta embarazada", seguridad: true),
                PropuestaEjemplo(10, EstadosPropuesta.SIN_REDACTAR, "Esmalte que dure más de una semana"),
                PropuestaEjemplo(11, EstadosPropuesta.ACEPTADA, "Protector solar para piel mixta", clave: "J14"),
                PropuestaEjemplo(12, EstadosPropuesta.RECHAZADA, "Aceite para barba seca")
            };
            A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._)).Returns(new BandejaPropuestasModel
            {
                Total = 23, EnVotacion = 9, SinRedactar = 1, Seguridad = 2, Filas = filas
            });
            A.CallTo(() => servicio.Probar(A<int>._)).Returns(new RespuestaProbarModel
            {
                Cambia = true,
                Antes = new RespuestaAsesorModel { Tipo = "recomendar", Opciones = new List<ProductoAsesorModel>
                {
                    Producto("20102", "Champú purificante de arcilla", "Limpia en profundidad.", 4, 14.9m, 250),
                    Producto("20103", "Champú con siliconas extra brillo", "Da brillo.", 0, 11m, 250)
                } },
                Ahora = new RespuestaAsesorModel { Tipo = "recomendar", Opciones = new List<ProductoAsesorModel>
                {
                    Producto("20101", "Champú equilibrante de uso frecuente", "Suave para lavar a diario.", 9, 12.5m, 250),
                    Producto("20102", "Champú purificante de arcilla", "Una o dos veces por semana.", 4, 14.9m, 250)
                } },
                Diferencias = new List<string> { "Entra 20101 en primer lugar", "Sale 20103" }
            });
            A.CallTo(() => servicio.CriteriosDelJuego()).Returns(new List<CriterioJuegoModel>
            {
                new CriterioJuegoModel { Clave = "J14", Pregunta = "Protector solar para piel mixta", Texto = "Recomendar textura fluida y sin aceites.", Activo = true,
                    Autores = new List<string> { "usuario2" }, AceptadoPor = "Votos", Fecha = new DateTime(2026, 12, 18), Usos = 4, TieneVector = true },
                new CriterioJuegoModel { Clave = "J13", Pregunta = "Lima para uñas frágiles", Texto = "Mejor lima de grano fino.", Activo = false,
                    Autores = new List<string> { "usuario3", "usuario4" }, AceptadoPor = "Gestion:usuario8", Fecha = new DateTime(2026, 12, 17), Usos = 0 }
            });
            A.CallTo(() => servicio.Retos(A<string>._, A<int>._, A<int>._)).Returns(new ListaRetosModel
            {
                Total = 3,
                Filas = new List<RetoGestionModel>
                {
                    new RetoGestionModel { Mensaje = 97, Fecha = new DateTime(2026, 12, 18), Usuario = "usuario2", Pregunta = "¿Qué crema recomendaría para la piel muy seca y algo sensible?", Opciones = 3, AptoPorRegla = true, Apto = true, Valoraciones = 2 },
                    new RetoGestionModel { Mensaje = 98, Fecha = new DateTime(2026, 12, 17), Usuario = "usuario3", Pregunta = "Algo para las durezas de los pies", Opciones = 1, AptoPorRegla = false, MotivoRegla = "(solo 1 opción)", Apto = false },
                    new RetoGestionModel { Mensaje = 99, Fecha = new DateTime(2026, 12, 17), Usuario = "usuario4", Pregunta = "Champú para caspa grasa", Opciones = 3, AptoPorRegla = true, AMano = false, Apto = false, Valoraciones = 1 }
                }
            });
            A.CallTo(() => servicio.Marcador()).Returns(Marcador());
            A.CallTo(() => servicio.Votantes()).Returns(new List<VotanteAsesorModel>
            {
                new VotanteAsesorModel { Usuario = "usuario4", Votos = 40, Contestadas = 7, Aciertos = 6, Porcentaje = 85.7m, Cuenta = true },
                new VotanteAsesorModel { Usuario = "usuario6", Votos = 12, Contestadas = 6, Aciertos = 2, Porcentaje = 33.3m, Cuenta = false },
                new VotanteAsesorModel { Usuario = "usuario5", Votos = 3 }
            });
            A.CallTo(() => servicio.FueraDelMarcador()).Returns(new List<string> { "prueba1" });
            IServicioAsesor asesor = A.Fake<IServicioAsesor>();
            return (new GestionAsesorViewModel(servicio, new EstadoAsesor(asesor)), servicio);
        }

        [TestMethod]
        public void Captura_Gestion_Supervision()
        {
            EnSta(() =>
            {
                foreach ((string nombre, int ancho, _, int alto) in TAMANOS)
                {
                    (GestionAsesorViewModel vm, _) = Gestion();
                    vm.RecargarAsync().GetAwaiter().GetResult();
                    Capturar(new GestionAsesorView(vm), ancho, alto, $"gestion_afirmaciones_{nombre}.png");
                    Capturar(new GestionAsesorView(vm), ancho, alto + 350, $"gestion_afirmaciones_alta_{nombre}.png");

                    (GestionAsesorViewModel probar, _) = Gestion();
                    probar.RecargarAsync().GetAwaiter().GetResult();
                    probar.Propuestas.Motivo = "Lo confirma la ficha del producto";
                    probar.Propuestas.ProbarAsync().GetAwaiter().GetResult();
                    probar.Propuestas.ForzarAsync(aceptar: true, ensayo: true).GetAwaiter().GetResult();
                    Capturar(new GestionAsesorView(probar), ancho, alto + 350, $"gestion_probar_{nombre}.png");

                    (GestionAsesorViewModel criterios, _) = Gestion();
                    criterios.RecargarAsync().GetAwaiter().GetResult();
                    criterios.PestanaSeleccionada = 1;
                    criterios.Criterios.Seleccionado = criterios.Criterios.Filas.FirstOrDefault();
                    Capturar(new GestionAsesorView(criterios), ancho, alto, $"gestion_criterios_{nombre}.png");

                    (GestionAsesorViewModel retos, _) = Gestion();
                    retos.RecargarAsync().GetAwaiter().GetResult();
                    retos.PestanaSeleccionada = 2;
                    Capturar(new GestionAsesorView(retos), ancho, alto, $"gestion_retos_{nombre}.png");

                    (GestionAsesorViewModel puntos, _) = Gestion();
                    puntos.RecargarAsync().GetAwaiter().GetResult();
                    puntos.PestanaSeleccionada = 3;
                    Capturar(new GestionAsesorView(puntos), ancho, alto, $"gestion_puntos_{nombre}.png");

                    (GestionAsesorViewModel sinTablas, IServicioGestionAsesor servicio) = Gestion();
                    A.CallTo(() => servicio.Resumen()).Throws(new AsesorApiException(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS, null));
                    A.CallTo(() => servicio.Propuestas(A<string>._, A<bool>._, A<int>._, A<int>._))
                        .Throws(new AsesorApiException(503, AsesorApiException.CODIGO_GESTION_SIN_TABLAS, null));
                    sinTablas.RecargarAsync().GetAwaiter().GetResult();
                    Capturar(new GestionAsesorView(sinTablas), ancho, alto, $"gestion_sin_tablas_{nombre}.png");
                }
            });
        }

        #endregion
    }
}

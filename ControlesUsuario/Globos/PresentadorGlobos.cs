using Nesto.Infrastructure.Globos;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ControlesUsuario.Globos
{
    /// <summary>
    /// Nesto#592 (NestoAPI#774): pinta los globos. UNA sola pieza para toda la aplicación (no se toca cada vista): escucha la carga
    /// de todas las vistas (UserControl cuyo tipo acaba en «View», y la ventana principal) y, al cargarse una, le pregunta a
    /// <see cref="ServicioGlobos"/> qué toca en esa pantalla. Cada globo es un Popup con flecha que apunta a su control (el de
    /// <see cref="Globo.AnclaProperty"/>) o, si no está a la vista, una tarjeta centrada en la ventana. De uno en uno:
    /// «Siguiente» / «Entendido» (los marca vistos) y Esc (lo deja para la próxima vez, sin marcar).
    ///
    /// <para>Tres casos del ancla al cargarse la vista: (a) se ve → globo junto al control; (b) está en la vista pero no se ve
    /// (otro paso de un asistente, otra pestaña, colapsado) → el globo ESPERA (<see cref="EsperaVista"/>): no sale, tampoco
    /// centrado, hasta que el control se vea, y entonces sale junto a él; (c) no está en la vista (o el globo no tiene ancla) →
    /// tarjeta centrada. Si el control de un globo que se está enseñando deja de verse (se vuelve a otro paso), el globo se
    /// retira sin marcarse y vuelve a esperar.</para>
    /// </summary>
    public static class PresentadorGlobos
    {
        private static ServicioGlobos _servicio;
        private static Tanda _actual;

        // Carlos 30/12/26: el globo que apunta a la campana (PresentadorGloboCampanaWpf) no es un consejo de la tabla Globos, pero sale
        // por turnos con ellos: mientras está, los consejos esperan (las vistas que los pedían se miran al quitarse) y al revés
        private static bool _hayGloboFijo;
        private static readonly List<WeakReference<FrameworkElement>> _trasElFijo = new List<WeakReference<FrameworkElement>>();

        /// <summary>Se ha terminado una tanda de consejos y no hay otra en pantalla.</summary>
        internal static event EventHandler ConsejosTerminados;

        /// <summary>Reserva la pantalla para el globo de la campana. False si hay consejos en pantalla (o ya hay uno).</summary>
        internal static bool OcuparConGloboFijo()
        {
            if (_actual != null || _hayGloboFijo)
            {
                return false;
            }
            _hayGloboFijo = true;
            return true;
        }

        /// <summary>El globo de la campana se ha quitado: les toca a las vistas que tenían consejos esperando.</summary>
        internal static void SoltarGloboFijo()
        {
            _hayGloboFijo = false;
            List<WeakReference<FrameworkElement>> porMirar = _trasElFijo.ToList();
            _trasElFijo.Clear();
            foreach (WeakReference<FrameworkElement> debil in porMirar)
            {
                if (debil.TryGetTarget(out FrameworkElement vista) && vista.IsLoaded)
                {
                    Mirar(vista);
                }
            }
        }

        private static void EsperarAlFijo(FrameworkElement vista)
        {
            _ = _trasElFijo.RemoveAll(w => !w.TryGetTarget(out FrameworkElement viva) || ReferenceEquals(viva, vista));
            _trasElFijo.Add(new WeakReference<FrameworkElement>(vista));
        }

        /// <summary>Una vez, al arrancar, con el shell ya creado.</summary>
        public static void Iniciar(ServicioGlobos servicio)
        {
            if (_servicio != null || servicio == null)
            {
                return;
            }
            _servicio = servicio;
            EventManager.RegisterClassHandler(typeof(UserControl), FrameworkElement.LoadedEvent, new RoutedEventHandler(AlCargarVista));
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(AlCargarVista));
            // La ventana principal ya estaba cargada (o se carga ahora): se mira una vez
            if (Application.Current?.MainWindow is Window principal && principal.IsLoaded)
            {
                Mirar(principal);
            }
        }

        private static void AlCargarVista(object sender, RoutedEventArgs e)
        {
            // Solo el propio elemento (Loaded se propaga a los hijos con su sender)
            if (ReferenceEquals(sender, e.OriginalSource) && sender is FrameworkElement vista)
            {
                Mirar(vista);
            }
        }

        // La espera de cada vista cuelga de la propia vista (no hay lista estática que la retenga)
        private static readonly DependencyProperty EsperaProperty = DependencyProperty.RegisterAttached(
            "Espera", typeof(EsperaVista), typeof(PresentadorGlobos), new PropertyMetadata(null));

        // Las vistas con globos esperando a su control, para volver a mirarlas al terminar una tanda (referencias débiles)
        private static readonly List<WeakReference<EsperaVista>> _esperas = new List<WeakReference<EsperaVista>>();

        private static async void Mirar(FrameworkElement vista)
        {
            try
            {
                string pantalla = PantallasNesto.Clave(vista.GetType().Name, Globo.GetPantalla(vista));
                if (pantalla == null || _servicio == null || _actual != null)
                {
                    return;
                }
                if (_hayGloboFijo)
                {
                    EsperarAlFijo(vista);
                    return;
                }
                // Que la vista termine de pintarse antes de mirar sus anclas
                await vista.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                if (!vista.IsLoaded)
                {
                    return;
                }
                IReadOnlyList<GloboAEnsenar> tanda = await _servicio.QueEnsenarAsync(pantalla,
                    a => RegistroAnclas.Visible(a) != null,
                    // El control está en esta vista pero aún no se ve (otro paso del asistente, otra pestaña…): su globo espera
                    a => RegistroAnclas.EnEspera(a, vista).Count > 0 && EsperaDe(vista).Esperar(a));
                EsperaVista espera = vista.GetValue(EsperaProperty) as EsperaVista;
                if (tanda.Count == 0)
                {
                    // Si no ha salido nada porque ya había otra tanda, se queda apuntada para cuando termine
                    if (espera != null && _actual == null && !_servicio.HayEnPantalla)
                    {
                        espera.PorReintentar = false;
                    }
                    return;
                }
                if (_actual != null || _hayGloboFijo || !vista.IsLoaded)
                {
                    if (_hayGloboFijo)
                    {
                        EsperarAlFijo(vista);
                    }
                    foreach (GloboAEnsenar g in tanda)
                    {
                        _servicio.Soltar(g.Globo);
                    }
                    return;
                }
                if (espera != null)
                {
                    espera.PorReintentar = false;
                }
                _actual = new Tanda(_servicio, tanda, vista, volverAMirar => AlTerminarTanda(vista, volverAMirar));
                _actual.Enseñar();
            }
            catch (Exception ex)
            {
                // Un globo nunca rompe una pantalla
                Debug.WriteLine($"[PresentadorGlobos] {ex.Message}");
            }
        }

        private static EsperaVista EsperaDe(FrameworkElement vista)
        {
            if (!(vista.GetValue(EsperaProperty) is EsperaVista espera))
            {
                espera = new EsperaVista(vista, AlVerseAncla);
                vista.SetValue(EsperaProperty, espera);
                _ = _esperas.RemoveAll(w => !w.TryGetTarget(out _));
                _esperas.Add(new WeakReference<EsperaVista>(espera));
            }
            return espera;
        }

        // El control que esperaba un globo ya se ve: se vuelve a preguntar qué toca en su pantalla
        private static void AlVerseAncla(EsperaVista espera)
        {
            espera.PorReintentar = true;
            Mirar(espera.Vista);
        }

        private static void AlTerminarTanda(FrameworkElement vista, bool volverAMirar)
        {
            _actual = null;
            try
            {
                // El control del globo dejó de verse (se volvió a otro paso): el globo vuelve a esperar a su control
                if (volverAMirar && vista.IsLoaded)
                {
                    Mirar(vista);
                }
                // Los controles que empezaron a verse mientras había otra tanda en pantalla
                foreach (WeakReference<EsperaVista> debil in _esperas.ToArray())
                {
                    if (debil.TryGetTarget(out EsperaVista espera) && espera.PorReintentar && espera.Vista.IsLoaded
                        && !(volverAMirar && ReferenceEquals(espera.Vista, vista)))
                    {
                        Mirar(espera.Vista);
                    }
                }
                if (_actual == null)
                {
                    ConsejosTerminados?.Invoke(null, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PresentadorGlobos] {ex.Message}");
            }
        }

        /// <summary>Los globos seguidos de una pantalla, de uno en uno.</summary>
        private sealed class Tanda
        {
            private readonly ServicioGlobos _servicio;
            private readonly IReadOnlyList<GloboAEnsenar> _globos;
            private readonly FrameworkElement _vista;
            private readonly Action<bool> _alTerminar;
            private readonly Window _ventana;
            private readonly PopupGlobo _popup;
            private int _indice;
            private bool _terminada;

            /// <param name="alTerminar">Con true si se cortó porque el control del globo dejó de verse (hay que volver a mirar).</param>
            public Tanda(ServicioGlobos servicio, IReadOnlyList<GloboAEnsenar> globos, FrameworkElement vista, Action<bool> alTerminar)
            {
                _servicio = servicio;
                _globos = globos;
                _vista = vista;
                _alTerminar = alTerminar;
                _ventana = Window.GetWindow(vista) ?? Application.Current?.MainWindow;
                _popup = new PopupGlobo(_ventana);
                _popup.AnclaOculta += AlOcultarseAncla;
            }

            public void Enseñar()
            {
                _vista.Unloaded += AlDescargarVista;
                if (_ventana != null)
                {
                    _ventana.PreviewKeyDown += AlPulsarEnVentana;
                }
                EnseñarActual();
            }

            private void EnseñarActual()
            {
                GloboAEnsenar actual = _globos[_indice];
                FrameworkElement ancla = actual.Centrado ? null : RegistroAnclas.Visible(actual.Globo.Ancla);
                bool ultimo = _indice == _globos.Count - 1;
                _popup.Mostrar(ancla, (flecha, derecha) =>
                {
                    var contenido = new VistaGlobo(actual.Globo, flecha, _globos.Count > 1 ? $"{_indice + 1} de {_globos.Count}" : null,
                        ultimo ? "Entendido" : "Siguiente", flechaDerecha: derecha);
                    contenido.Aceptado += (_, __) => Avanzar();
                    contenido.KeyDown += (_, e) =>
                    {
                        if (e.Key == Key.Escape)
                        {
                            e.Handled = true;
                            Aplazar();
                        }
                    };
                    return contenido;
                });
            }

            private void AlOcultarseAncla(object sender, EventArgs e)
            {
                // El control deja de verse sin que se vaya la vista (se vuelve a otro paso del asistente): el globo no se queda
                // flotando; sigue pendiente y vuelve a salir cuando el control se vea otra vez
                if (!_terminada)
                {
                    Terminar(soltarRestantes: true, volverAMirar: true);
                }
            }

            private void Avanzar()
            {
                if (_terminada)
                {
                    return;
                }
                _ = _servicio.EntendidoAsync(_globos[_indice].Globo);
                _indice++;
                if (_indice >= _globos.Count)
                {
                    Terminar(soltarRestantes: false);
                    return;
                }
                EnseñarActual();
            }

            private void Aplazar()
            {
                if (_terminada)
                {
                    return;
                }
                // Esc: el actual y los que faltaban de la tanda, para la próxima vez (sin marcar vistos)
                for (int i = _indice; i < _globos.Count; i++)
                {
                    _servicio.Aplazar(_globos[i].Globo);
                }
                Terminar(soltarRestantes: false);
            }

            private void AlPulsarEnVentana(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    // La vista no recibe este Esc (no cierra la pestaña ni cancela lo que estuviera haciendo)
                    e.Handled = true;
                    Aplazar();
                }
            }

            private void AlDescargarVista(object sender, RoutedEventArgs e)
            {
                // Se cerró (o se cambió de pestaña) sin contestar: siguen pendientes en esta sesión
                Terminar(soltarRestantes: true);
            }

            private void Terminar(bool soltarRestantes, bool volverAMirar = false)
            {
                if (_terminada)
                {
                    return;
                }
                _terminada = true;
                if (soltarRestantes)
                {
                    for (int i = _indice; i < _globos.Count; i++)
                    {
                        _servicio.Soltar(_globos[i].Globo);
                    }
                }
                _popup.Terminar();
                _vista.Unloaded -= AlDescargarVista;
                if (_ventana != null)
                {
                    _ventana.PreviewKeyDown -= AlPulsarEnVentana;
                }
                _alTerminar(volverAMirar);
            }
        }
    }

    /// <summary>
    /// El Popup de un globo junto a su control (o centrado en la ventana, sin él). Lo comparten los consejos y el globo de la campana. No
    /// se queda encima de otra aplicación, sigue a la ventana y avisa si el control deja de verse.
    /// </summary>
    internal sealed class PopupGlobo
    {
        private readonly Window _ventana;
        private Popup _popup;
        private FrameworkElement _ancla;

        public PopupGlobo(Window ventana)
        {
            _ventana = ventana;
            if (_ventana != null)
            {
                _ventana.Deactivated += AlDesactivarVentana;
                _ventana.Activated += AlActivarVentana;
                _ventana.LocationChanged += AlMoverVentana;
                _ventana.SizeChanged += AlMoverVentana;
            }
        }

        /// <summary>El control al que apunta ha dejado de verse.</summary>
        public event EventHandler AnclaOculta;

        /// <param name="ancla">Null = centrado en la ventana, sin flecha.</param>
        /// <param name="crear">Crea el contenido según hacia dónde va la flecha y si va en su lado derecho.</param>
        public void Mostrar(FrameworkElement ancla, Func<FlechaGlobo, bool, VistaGlobo> crear)
        {
            CerrarPopup();
            bool arriba = ancla != null && VaArriba(ancla);
            // La punta de la flecha, hacia el centro del control (en uno muy ancho, no más allá de 120 px)
            double punta = ancla == null ? 0 : Math.Min(ancla.ActualWidth, 240) / 2;
            // Pegado al borde derecho de la ventana (la campana) no cabe hacia la derecha: WPF correría el globo y la flecha no
            // apuntaría al control. Va hacia la izquierda, con la flecha en su lado derecho
            bool derecha = ancla != null && NoCabeALaDerecha(ancla, punta);
            VistaGlobo contenido = crear(ancla == null ? FlechaGlobo.Ninguna : arriba ? FlechaGlobo.Abajo : FlechaGlobo.Arriba, derecha);
            if (derecha)
            {
                contenido.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
            _popup = new Popup
            {
                Child = contenido,
                AllowsTransparency = true,
                StaysOpen = true,
                PopupAnimation = PopupAnimation.Fade,
                PlacementTarget = (UIElement)ancla ?? _ventana,
                Placement = ancla == null ? PlacementMode.Center : arriba ? PlacementMode.Top : PlacementMode.Bottom,
                HorizontalOffset = ancla == null ? 0
                    : derecha ? punta - (contenido.DesiredSize.Width - VistaGlobo.POSICION_FLECHA)
                    : punta - VistaGlobo.POSICION_FLECHA,
            };
            _popup.IsOpen = _ventana == null || _ventana.IsActive;
            if (ancla != null)
            {
                _ancla = ancla;
                _ancla.IsVisibleChanged += AlCambiarVisibilidadAncla;
            }
        }

        /// <summary>Lo quita y deja de escuchar a la ventana. No se puede volver a usar.</summary>
        public void Terminar()
        {
            CerrarPopup();
            if (_ventana != null)
            {
                _ventana.Deactivated -= AlDesactivarVentana;
                _ventana.Activated -= AlActivarVentana;
                _ventana.LocationChanged -= AlMoverVentana;
                _ventana.SizeChanged -= AlMoverVentana;
            }
        }

        private void AlCambiarVisibilidadAncla(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is FrameworkElement ancla && !ancla.IsVisible)
            {
                AnclaOculta?.Invoke(this, EventArgs.Empty);
            }
        }

        // Si el control está en la mitad de abajo de la ventana, el globo va encima (flecha hacia abajo)
        private bool VaArriba(FrameworkElement ancla)
            => PosicionEnVentana(ancla) is Point posicion && posicion.Y + (ancla.ActualHeight / 2) > _ventana.ActualHeight / 2;

        private bool NoCabeALaDerecha(FrameworkElement ancla, double punta)
            => PosicionEnVentana(ancla) is Point posicion
                && NoCabeALaDerecha(posicion.X + punta, _ventana.ActualWidth);

        /// <summary>PURA. Con la punta de la flecha en esa posición de la ventana, un globo de ancho máximo se saldría por la derecha.</summary>
        internal static bool NoCabeALaDerecha(double punta, double anchoVentana)
            => punta - VistaGlobo.POSICION_FLECHA + VistaGlobo.ANCHO_MAXIMO > anchoVentana && punta > anchoVentana / 2;

        private Point? PosicionEnVentana(FrameworkElement ancla)
        {
            try
            {
                return _ventana == null ? null : ancla.TransformToAncestor(_ventana).Transform(new Point(0, 0));
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        private void AlDesactivarVentana(object sender, EventArgs e)
        {
            // El Popup está por encima de todo: no se queda encima de otra aplicación
            if (_popup != null)
            {
                _popup.IsOpen = false;
            }
        }

        private void AlActivarVentana(object sender, EventArgs e)
        {
            if (_popup != null)
            {
                _popup.IsOpen = true;
            }
        }

        private void AlMoverVentana(object sender, EventArgs e)
        {
            // Recolocar el Popup (WPF no lo mueve solo con la ventana)
            if (_popup != null && _popup.IsOpen)
            {
                _popup.HorizontalOffset += 0.01;
                _popup.HorizontalOffset -= 0.01;
            }
        }

        private void CerrarPopup()
        {
            if (_ancla != null)
            {
                _ancla.IsVisibleChanged -= AlCambiarVisibilidadAncla;
                _ancla = null;
            }
            if (_popup != null)
            {
                _popup.IsOpen = false;
                _popup.Child = null;
                _popup = null;
            }
        }
    }

    /// <summary>
    /// Los globos de una vista que esperan a que su control se vea (está en la vista, pero en un paso de un asistente o en una
    /// pestaña que aún no se enseña). Escucha a cada control por evento (sin sondeo) y avisa la primera vez que está a la vista.
    /// Al descargarse la vista suelta todos los manejadores; si la vista vuelve, el presentador la mira otra vez y se reenganchan.
    /// No hay nada estático que la retenga: cuelga de su vista y de los controles a los que escucha.
    /// </summary>
    internal sealed class EsperaVista
    {
        private readonly Action<EsperaVista> _alVerse;
        private readonly List<FrameworkElement> _anclas = new List<FrameworkElement>();
        // Los que tienen pedida la segunda mirada (para no pedirla dos veces)
        private readonly HashSet<FrameworkElement> _recomprobando = new HashSet<FrameworkElement>();

        public EsperaVista(FrameworkElement vista, Action<EsperaVista> alVerse)
        {
            Vista = vista ?? throw new ArgumentNullException(nameof(vista));
            _alVerse = alVerse ?? throw new ArgumentNullException(nameof(alVerse));
            Vista.Unloaded += AlDescargarVista;
        }

        public FrameworkElement Vista { get; }

        /// <summary>Un control ya se ve y su globo todavía no ha podido salir (había otra tanda en pantalla).</summary>
        public bool PorReintentar { get; set; }

        /// <summary>A cuántos controles se está escuchando.</summary>
        internal int Escuchando => _anclas.Count;

        /// <summary>
        /// Se queda escuchando a los controles de esa clave que están en la vista sin verse. False si no hay ninguno (o si la
        /// vista ya no está cargada: no se deja nada enganchado a una vista que se ha ido).
        /// </summary>
        public bool Esperar(string clave)
        {
            IReadOnlyList<FrameworkElement> ocultas = RegistroAnclas.EnEspera(clave, Vista);
            if (ocultas.Count == 0 || !Vista.IsLoaded)
            {
                return ocultas.Count > 0;
            }
            foreach (FrameworkElement ancla in ocultas)
            {
                if (!_anclas.Contains(ancla))
                {
                    _anclas.Add(ancla);
                    // Al entrar en su paso cambia IsVisible, pero el tamaño llega con el primer pintado (SizeChanged / Loaded)
                    ancla.IsVisibleChanged += AlCambiarVisible;
                    ancla.SizeChanged += AlCambiarTamano;
                    ancla.Loaded += AlCargarAncla;
                }
            }
            return true;
        }

        private void AlCambiarVisible(object sender, DependencyPropertyChangedEventArgs e) => Comprobar(sender as FrameworkElement);
        private void AlCambiarTamano(object sender, SizeChangedEventArgs e) => Comprobar(sender as FrameworkElement);
        private void AlCargarAncla(object sender, RoutedEventArgs e) => Comprobar(sender as FrameworkElement);

        private void Comprobar(FrameworkElement ancla, bool trasPintar = false)
        {
            try
            {
                if (ancla == null || !_anclas.Contains(ancla))
                {
                    return;
                }
                if (!RegistroAnclas.EstaALaVista(ancla))
                {
                    // Ya es visible pero aún no está cargado o medido (acaba de entrar en el árbol): se mira otra vez, una sola,
                    // cuando WPF haya terminado de cargarlo y pintarlo. Al volver a un paso ya visitado no hay SizeChanged (el
                    // tamaño no cambia) y Loaded no siempre llega a un control al que se empezó a escuchar fuera del árbol
                    if (!trasPintar && ancla.IsVisible && _recomprobando.Add(ancla))
                    {
                        _ = ancla.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                        {
                            _ = _recomprobando.Remove(ancla);
                            Comprobar(ancla, trasPintar: true);
                        }));
                    }
                    return;
                }
                // Una sola vez: si al preguntar resultara que sigue sin verse, se vuelve a enganchar
                Dejar(ancla);
                _alVerse(this);
            }
            catch (Exception ex)
            {
                // Un globo nunca rompe una pantalla
                Debug.WriteLine($"[EsperaVista] {ex.Message}");
            }
        }

        private void Dejar(FrameworkElement ancla)
        {
            if (_anclas.Remove(ancla))
            {
                ancla.IsVisibleChanged -= AlCambiarVisible;
                ancla.SizeChanged -= AlCambiarTamano;
                ancla.Loaded -= AlCargarAncla;
            }
        }

        private void AlDescargarVista(object sender, RoutedEventArgs e)
        {
            // Solo la propia vista (Unloaded no se propaga, pero por si acaso)
            if (ReferenceEquals(sender, Vista))
            {
                Soltar();
            }
        }

        /// <summary>Deja de escuchar a todos los controles.</summary>
        internal void Soltar()
        {
            foreach (FrameworkElement ancla in _anclas.ToArray())
            {
                Dejar(ancla);
            }
            _recomprobando.Clear();
            PorReintentar = false;
        }
    }

    internal enum FlechaGlobo
    {
        Ninguna,
        Arriba,
        Abajo
    }

    /// <summary>Nesto#592: el globo en sí (fondo claro, flecha, título, texto y el botón).</summary>
    internal sealed class VistaGlobo : Border
    {
        /// <summary>Dónde queda la punta de la flecha desde el borde izquierdo del globo.</summary>
        internal const double POSICION_FLECHA = 24;
        private const double ANCHO_MAXIMO_TARJETA = 360;
        private const double MARGEN = 8;
        internal const double ANCHO_MAXIMO = ANCHO_MAXIMO_TARJETA + (2 * MARGEN);

        private static readonly Brush FONDO = Congelado(new SolidColorBrush(Color.FromRgb(0xFF, 0xFB, 0xEB)));
        private static readonly Brush BORDE = Congelado(new SolidColorBrush(Color.FromRgb(0xE0, 0xA8, 0x00)));
        private static readonly Brush TEXTO = Congelado(new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33)));
        private static readonly Brush TENUE = Congelado(new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)));

        public event EventHandler Aceptado;
        /// <summary>El segundo botón (solo con <c>textoCerrar</c>).</summary>
        public event EventHandler Cerrado;

        /// <param name="textoCerrar">
        /// Con él, un segundo botón en lugar de «Esc: más tarde», y ninguno de los dos coge el foco ni el Intro: el globo puede quedarse a
        /// la vista mientras se trabaja.
        /// </param>
        /// <param name="flechaDerecha">La flecha, en el lado derecho del globo.</param>
        public VistaGlobo(DatosGlobo globo, FlechaGlobo flecha, string contador, string textoBoton, string textoCerrar = null, bool flechaDerecha = false)
        {
            bool fijo = textoCerrar != null;
            Background = Brushes.Transparent;
            Padding = new Thickness(MARGEN);
            Focusable = !fijo;

            var tarjeta = new Border
            {
                Background = FONDO,
                BorderBrush = BORDE,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                MaxWidth = ANCHO_MAXIMO_TARJETA,
                MinWidth = 220,
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.3 }
            };
            var pila = new StackPanel();
            if (!string.IsNullOrWhiteSpace(globo.Titulo))
            {
                pila.Children.Add(new TextBlock
                {
                    Text = "💡 " + globo.Titulo.Trim(),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 14,
                    Foreground = TEXTO,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
            pila.Children.Add(new TextBlock { Text = globo.Texto?.Trim(), FontSize = 13, Foreground = TEXTO, TextWrapping = TextWrapping.Wrap });

            var pie = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
            var boton = new Button { Content = textoBoton, Padding = new Thickness(14, 3, 14, 3), IsDefault = !fijo, Focusable = !fijo, MinWidth = 90 };
            boton.Click += (_, __) => Aceptado?.Invoke(this, EventArgs.Empty);
            DockPanel.SetDock(boton, Dock.Right);
            _ = pie.Children.Add(boton);
            if (fijo)
            {
                var cerrar = new Button { Content = textoCerrar, Padding = new Thickness(14, 3, 14, 3), Focusable = false, MinWidth = 90 };
                cerrar.Click += (_, __) => Cerrado?.Invoke(this, EventArgs.Empty);
                DockPanel.SetDock(cerrar, Dock.Left);
                _ = pie.Children.Add(cerrar);
            }
            else
            {
                string ayuda = string.IsNullOrEmpty(contador) ? "Esc: más tarde" : contador + " · Esc: más tarde";
                var textoAyuda = new TextBlock { Text = ayuda, FontSize = 11, Foreground = TENUE, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(textoAyuda, Dock.Left);
                _ = pie.Children.Add(textoAyuda);
            }
            _ = pila.Children.Add(pie);
            tarjeta.Child = pila;

            var raiz = new Grid();
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(tarjeta, 1);
            _ = raiz.Children.Add(tarjeta);
            if (flecha != FlechaGlobo.Ninguna)
            {
                Path punta = Flecha(flecha, flechaDerecha);
                Grid.SetRow(punta, flecha == FlechaGlobo.Arriba ? 0 : 2);
                _ = raiz.Children.Add(punta);
            }
            Child = raiz;
        }

        // Un triángulo que solapa el borde de la tarjeta para que parezcan una sola pieza
        private static Path Flecha(FlechaGlobo flecha, bool derecha)
        {
            const double ANCHO = 18, ALTO = 9;
            Geometry forma = flecha == FlechaGlobo.Arriba
                ? Geometry.Parse($"M0,{ALTO} L{ANCHO / 2},0 L{ANCHO},{ALTO}")
                : Geometry.Parse($"M0,0 L{ANCHO / 2},{ALTO} L{ANCHO},0");
            double alBorde = POSICION_FLECHA - MARGEN - (ANCHO / 2);
            return new Path
            {
                Data = forma,
                Fill = FONDO,
                Stroke = BORDE,
                StrokeThickness = 1.5,
                HorizontalAlignment = derecha ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = new Thickness(derecha ? 0 : alBorde, flecha == FlechaGlobo.Arriba ? 0 : -1.5,
                    derecha ? alBorde : 0, flecha == FlechaGlobo.Arriba ? -1.5 : 0)
            };
        }

        private static Brush Congelado(SolidColorBrush pincel)
        {
            pincel.Freeze();
            return pincel;
        }
    }
}

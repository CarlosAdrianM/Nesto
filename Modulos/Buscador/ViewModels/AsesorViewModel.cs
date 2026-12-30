using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>
    /// Buscador asesor (Carlos 18/12/26): la pestaña «Asesor». Una sola pestaña (se reutiliza): la conversación en turnos, la caja de
    /// abajo para seguir la charla, «Nueva pregunta», «Mis conversaciones», el modo reto y el marcador. El juego va dentro de cada
    /// turno (<see cref="TurnoAsesorViewModel"/>) y se esconde si la API no lo tiene.
    /// </summary>
    public class AsesorViewModel : ViewModelBasico, IReceptorNavegacion
    {
        public const string TITULO = "Asesor";

        private readonly IServicioAsesor _servicio;
        private readonly IServicioNavegacion _navegacion;
        private readonly IPasosAsesorEnVivo _pasos;
        private readonly Action<Exception, string> _registrarError;
        private readonly Action<Action> _enInterfaz;
        private Guid? _charla;
        private string _textoPregunta;
        private bool _esperando;
        private TurnoAsesorViewModel _turnoEnEspera;
        private bool _mostrarConversaciones;
        private bool _mostrarMarcador;
        private bool _cargandoCharlas;
        private string _errorCharlas;
        private MarcadorAsesorViewModel _marcador;
        private string _errorMarcador;
        private bool _enReto;
        private string _textoSinReto;
        private bool _cargandoReto;
        private bool _enValidacion;
        private ValidacionAsesorViewModel _validacion;
        private string _textoSinValidacion;
        private bool _cargandoValidacion;
        private int? _validacionesPendientes;
        private bool _enDuda;
        private DudaTecnicaViewModel _duda;
        private string _textoSinDuda;
        private bool _cargandoDuda;
        private int _dudasPendientes;
        private bool _enVerificacion;
        private VerificacionAsesorViewModel _verificacion;
        private string _avisoVerificacion;
        /// <summary>La carta ha salido delante de un reto: si el que tocaba detrás era «otro» o el de hoy.</summary>
        private bool _otroRetoTrasVerificar;
        private bool _esFormadora;
        private bool _puedeVerRevision;
        private bool _viendoRevision;
        /// <summary>«Ahora no»: las que ha dejado para luego mientras tenga la pestaña abierta.</summary>
        private readonly System.Collections.Generic.HashSet<int> _dudasAplazadas = new System.Collections.Generic.HashSet<int>();

        /// <summary>El que usa el contenedor.</summary>
        public AsesorViewModel(IServicioAsesor servicio, EstadoAsesor estado, IServicioNavegacion navegacion,
            IPasosAsesorEnVivo pasos, IServicioRegistroErrores registroErrores)
            : this(servicio, estado, navegacion, pasos,
                  (ex, contexto) => _ = registroErrores?.RegistrarErrorAsync(ex, contexto), null)
        {
        }

        internal AsesorViewModel(IServicioAsesor servicio, EstadoAsesor estado, IServicioNavegacion navegacion,
            IPasosAsesorEnVivo pasos, Action<Exception, string> registrarError, Action<Action> enInterfaz)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Estado = estado ?? throw new ArgumentNullException(nameof(estado));
            _navegacion = navegacion ?? throw new ArgumentNullException(nameof(navegacion));
            _pasos = pasos ?? new SinPasosAsesorEnVivo();
            _registrarError = registrarError;
            _enInterfaz = enInterfaz ?? EnInterfazPorDefecto;
            Titulo = TITULO;

            PreguntarCommand = new AsyncRelayCommand(() => PreguntarAsync(TextoPregunta), () => PuedePreguntar);
            NuevaPreguntaCommand = new RelayCommand(NuevaPregunta);
            AlternarConversacionesCommand = new AsyncRelayCommand(AlternarConversacionesAsync);
            AbrirCharlaCommand = new AsyncRelayCommand<CharlaResumenModel>(CargarCharlaAsync);
            AlternarMarcadorCommand = new AsyncRelayCommand(AlternarMarcadorAsync);
            CerrarMarcadorCommand = new RelayCommand(() => MostrarMarcador = false);
            OtroRetoCommand = new AsyncRelayCommand(() => CargarRetoAsync(otro: true));
            HacerMiPreguntaCommand = new RelayCommand(NuevaPregunta);
            ValidarCommand = new AsyncRelayCommand(ValidarAsync);
            DudaCommand = new AsyncRelayCommand(AbrirDudaAsync);
            AplazarDudaCommand = new AsyncRelayCommand(AplazarDudaAsync);
            SiguienteDudaCommand = new AsyncRelayCommand(SeguirTrasLaDudaAsync);
            VerRevisionCommand = new AsyncRelayCommand(VerRevisionAsync);
            OtraVerificacionCommand = new AsyncRelayCommand(OtraVerificacionAsync);
            SeguirTrasVerificarCommand = new AsyncRelayCommand(() => CargarRetoAsync(_otroRetoTrasVerificar));
            OtraValidacionCommand = new AsyncRelayCommand(() => CargarValidacionAsync(otra: true));
            AbrirGestionCommand = new RelayCommand(AbrirGestion, () => Estado.EsGestor);

            // Débil: la pestaña se puede cerrar y el estado vive lo que Nesto
            PropertyChangedEventManager.AddHandler(Estado, OnEstadoCambiado, string.Empty);
            _pasos.PasoRecibido += OnPasoRecibido;
        }

        public EstadoAsesor Estado { get; }

        public string TextoEnPruebas => ReglasPantallaAsesor.TEXTO_EN_PRUEBAS;

        public ObservableCollection<TurnoAsesorViewModel> Turnos { get; } = new ObservableCollection<TurnoAsesorViewModel>();

        public bool SinTurnos => Turnos.Count == 0 && !EnReto && !EnValidacion && !EnDuda && !EnVerificacion && !ViendoRevision;

        public Guid? Charla => _charla;

        public string TextoPregunta
        {
            get => _textoPregunta;
            set
            {
                if (SetProperty(ref _textoPregunta, value))
                {
                    ((AsyncRelayCommand)PreguntarCommand).NotifyCanExecuteChanged();
                }
            }
        }

        public bool Esperando
        {
            get => _esperando;
            private set
            {
                if (SetProperty(ref _esperando, value))
                {
                    OnPropertyChanged(nameof(PuedeEscribir));
                    ((AsyncRelayCommand)PreguntarCommand).NotifyCanExecuteChanged();
                }
            }
        }

        public bool PuedeEscribir => !_esperando;

        public bool PuedePreguntar => !_esperando && !string.IsNullOrWhiteSpace(_textoPregunta);

        /// <summary>El texto de ayuda de la caja de abajo: seguir la charla o empezar una.</summary>
        public string AyudaCaja => _charla.HasValue && !EnReto && !EnValidacion && !EnDuda && !EnVerificacion && !ViendoRevision ? "Responda o siga preguntando…" : ReglasPantallaAsesor.TEXTO_AYUDA_CAJA;

        public ICommand PreguntarCommand { get; }
        public ICommand NuevaPreguntaCommand { get; }

        /// <summary>Se ha añadido un turno o ha llegado su respuesta: la vista baja hasta él.</summary>
        public event EventHandler<TurnoAsesorViewModel> TurnoActualizado;

        /// <summary>La vista pone el foco en la caja de abajo.</summary>
        public event EventHandler FocoEnCajaPedido;

        #region Navegación

        /// <summary>
        /// Desde la pantalla principal: «preguntaAsesor» empieza una charla nueva con esa pregunta; «modoAsesor» = «reto» o
        /// «marcador». Sin parámetros (el menú), se queda como estaba y pone el foco en la caja.
        /// </summary>
        public void AlLlegar(ParametrosNavegacion parametros)
        {
            string pregunta = Leer(parametros, InicioAsesorViewModel.PARAMETRO_PREGUNTA);
            string modo = Leer(parametros, InicioAsesorViewModel.PARAMETRO_MODO);
            _ = CargarMarcadorSinMostrarAsync();
            if (!string.IsNullOrWhiteSpace(pregunta))
            {
                NuevaPregunta();
                _ = PreguntarAsync(pregunta);
            }
            else if (modo == InicioAsesorViewModel.MODO_RETO)
            {
                // La portada enseña ESE reto: sale él. Las respuestas por verificar se mezclan desde el siguiente (30/12/26)
                _ = CargarRetoAsync(otro: false, mezclar: false);
            }
            else if (modo == InicioAsesorViewModel.MODO_VALIDAR)
            {
                _ = ValidarAsync();
            }
            else if (modo == InicioAsesorViewModel.MODO_DUDA)
            {
                _ = AbrirDudaAsync();
            }
            else if (modo == InicioAsesorViewModel.MODO_MARCADOR)
            {
                _ = AbrirMarcadorAsync();
            }
            else
            {
                PedirFoco();
            }
        }

        private static string Leer(ParametrosNavegacion parametros, string clave)
        {
            try
            {
                return parametros != null && parametros.ContainsKey(clave) ? parametros.GetValue<string>(clave) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void VerFicha(string producto)
        {
            if (string.IsNullOrWhiteSpace(producto))
            {
                return;
            }
            try
            {
                _navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_PRODUCTO,
                    new ParametrosNavegacion { { InicioAsesorViewModel.PARAMETRO_PRODUCTO, producto.Trim() } });
            }
            catch (Exception ex)
            {
                Registrar(ex, "abrir la ficha del producto " + producto);
            }
        }

        #endregion

        #region Preguntar

        /// <summary>Empieza otra charla (también «Hacer mi propia pregunta» desde un reto).</summary>
        public void NuevaPregunta()
        {
            _charla = null;
            Turnos.Clear();
            EnReto = false;
            TextoSinReto = null;
            SalirDeValidacion();
            TextoPregunta = string.Empty;
            OnPropertyChanged(nameof(Charla));
            OnPropertyChanged(nameof(SinTurnos));
            OnPropertyChanged(nameof(AyudaCaja));
            PedirFoco();
        }

        /// <summary>
        /// Manda la pregunta (nueva o continuación de la charla abierta). Añade el turno al momento con el indicador de espera; si
        /// falla, el turno enseña el error de la API (429 y 409 con su texto, 503 «no está disponible»). Nunca lanza.
        /// </summary>
        public async Task PreguntarAsync(string pregunta)
        {
            string texto = pregunta?.Trim();
            if (string.IsNullOrEmpty(texto) || _esperando)
            {
                return;
            }
            if (EnReto || EnValidacion || EnDuda || EnVerificacion || ViendoRevision)
            {
                // Escribir con un reto (o una propuesta por validar) en pantalla es hacer su propia pregunta
                NuevaPregunta();
            }
            var turno = new TurnoAsesorViewModel(texto, _servicio, Estado, VerFicha, ResponderAsync) { Esperando = true };
            Turnos.Add(turno);
            OnPropertyChanged(nameof(SinTurnos));
            TextoPregunta = string.Empty;
            _turnoEnEspera = turno;
            Esperando = true;
            TurnoActualizado?.Invoke(this, turno);
            _ = CargarTrivialAsync(turno);
            try
            {
                RespuestaAsesorModel respuesta = await _servicio.Preguntar(new PreguntaAsesorModel
                {
                    Charla = _charla,
                    Pregunta = texto,
                    IdPeticion = turno.IdPeticion
                });
                if (respuesta == null)
                {
                    turno.PonerError(ReglasPantallaAsesor.TEXTO_NO_DISPONIBLE);
                }
                else
                {
                    if (respuesta.Charla != Guid.Empty)
                    {
                        _charla = respuesta.Charla;
                    }
                    turno.RecibirRespuesta(respuesta);
                    Estado.ActualizarTotal(respuesta.Puntos?.Total);
                    if (respuesta.Puntos != null)
                    {
                        turno.PuntosAnimados = ReglasPantallaAsesor.TextoGanados(respuesta.Puntos.Ganados);
                    }
                }
            }
            catch (AsesorApiException ex)
            {
                turno.PonerError(ex.Message);
                if (ex.Estado == 409)
                {
                    _charla = null; // la conversación ha caducado: lo siguiente empieza otra
                }
            }
            catch (Exception ex)
            {
                Registrar(ex, "preguntar");
                turno.PonerError(ReglasPantallaAsesor.TEXTO_NO_DISPONIBLE);
            }
            finally
            {
                _turnoEnEspera = null;
                turno.Esperando = false;
                Esperando = false;
                OnPropertyChanged(nameof(Charla));
                OnPropertyChanged(nameof(AyudaCaja));
                TurnoActualizado?.Invoke(this, turno);
                PedirFoco();
            }
        }

        /// <summary>
        /// El trivial de la espera (Carlos 18/12/26, 14:00): se pide a la vez que la pregunta, sin esperarla. Si llega mientras se
        /// espera, sale en el sitio del texto de espera. Nunca lanza.
        /// </summary>
        private async Task CargarTrivialAsync(TurnoAsesorViewModel turno)
        {
            if (!Estado.JuegoDisponible)
            {
                return;
            }
            try
            {
                TrivialAsesorModel trivial = await _servicio.Trivial(turno.IdPeticion);
                if (trivial != null && trivial.Id > 0 && !string.IsNullOrWhiteSpace(trivial.Afirmacion))
                {
                    var vm = new TrivialAsesorViewModel(trivial, _servicio, Estado, VerFicha);
                    if (turno.PonerTrivial(vm))
                    {
                        turno.RespuestaSoltada += (s, e) =>
                        {
                            TurnoActualizado?.Invoke(this, turno);
                            FocoEnCajaPedido?.Invoke(this, EventArgs.Empty);
                        };
                        TurnoActualizado?.Invoke(this, turno);
                        TrivialMostrado?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
            catch (Exception ex)
            {
                Registrar(ex, "leer el trivial");
            }
        }

        /// <summary>Ha salido un trivial: la vista deja el foco donde lleguen los atajos (la caja está desactivada mientras se espera).</summary>
        public event EventHandler TrivialMostrado;

        /// <summary>Atajos del trivial (S / N / ?) cuando no se está escribiendo: el del último turno que se pueda votar.</summary>
        public bool AtajoTrivial(string tecla)
        {
            TrivialAsesorViewModel trivial = Turnos.Reverse().Select(t => t.Trivial).FirstOrDefault(t => t != null && t.PuedeVotar);
            return trivial != null && trivial.Atajo(tecla);
        }

        /// <summary>Un botón de la pregunta clave: su texto, como continuación de la charla.</summary>
        private Task ResponderAsync(string respuesta) => PreguntarAsync(respuesta);

        private void OnPasoRecibido(object sender, PasoAsesorEnVivo paso)
        {
            TurnoAsesorViewModel turno = _turnoEnEspera;
            if (turno == null || paso == null || !string.Equals(paso.IdPeticion, turno.IdPeticion, StringComparison.Ordinal))
            {
                return;
            }
            _enInterfaz(() => turno.TextoEspera = paso.Texto);
        }

        #endregion

        #region Mis conversaciones

        public ObservableCollection<CharlaResumenModel> Charlas { get; } = new ObservableCollection<CharlaResumenModel>();

        public bool MostrarConversaciones
        {
            get => _mostrarConversaciones;
            set => SetProperty(ref _mostrarConversaciones, value);
        }

        public bool CargandoCharlas
        {
            get => _cargandoCharlas;
            private set => SetProperty(ref _cargandoCharlas, value);
        }

        public string ErrorCharlas
        {
            get => _errorCharlas;
            private set => SetProperty(ref _errorCharlas, value);
        }

        public ICommand AlternarConversacionesCommand { get; }
        public ICommand AbrirCharlaCommand { get; }

        private async Task AlternarConversacionesAsync()
        {
            MostrarConversaciones = !MostrarConversaciones;
            if (MostrarConversaciones)
            {
                await CargarCharlasAsync();
            }
        }

        public async Task CargarCharlasAsync()
        {
            CargandoCharlas = true;
            ErrorCharlas = null;
            try
            {
                var charlas = await _servicio.Charlas();
                Charlas.Clear();
                foreach (CharlaResumenModel charla in charlas)
                {
                    Charlas.Add(charla);
                }
                if (Charlas.Count == 0)
                {
                    ErrorCharlas = "Todavía no tiene conversaciones.";
                }
            }
            catch (AsesorApiException ex)
            {
                ErrorCharlas = ex.Estado == 404 || ex.Estado == 501
                    ? "Las conversaciones guardadas todavía no están disponibles en el servidor."
                    : ex.Message;
            }
            finally
            {
                CargandoCharlas = false;
            }
        }

        /// <summary>Carga una charla guardada (con lo que ya había valorado) y se puede seguir.</summary>
        public async Task CargarCharlaAsync(CharlaResumenModel resumen)
        {
            if (resumen == null || _esperando)
            {
                return;
            }
            try
            {
                CharlaAsesorModel charla = await _servicio.Charla(resumen.Charla);
                if (charla == null)
                {
                    return;
                }
                NuevaPregunta();
                _charla = charla.Charla != Guid.Empty ? charla.Charla : resumen.Charla;
                foreach (MensajeCharlaModel mensaje in charla.Mensajes ?? new System.Collections.Generic.List<MensajeCharlaModel>())
                {
                    var turno = new TurnoAsesorViewModel(mensaje.Pregunta, _servicio, Estado, VerFicha, ResponderAsync);
                    RespuestaAsesorModel respuesta = mensaje.Respuesta ?? new RespuestaAsesorModel();
                    respuesta.Mensaje ??= mensaje.Mensaje;
                    turno.PonerRespuesta(respuesta);
                    turno.Restaurar(mensaje.MiValoracion);
                    Turnos.Add(turno);
                }
                OnPropertyChanged(nameof(Charla));
                OnPropertyChanged(nameof(SinTurnos));
                OnPropertyChanged(nameof(AyudaCaja));
                if (Turnos.Count > 0)
                {
                    TurnoActualizado?.Invoke(this, Turnos.Last());
                }
            }
            catch (AsesorApiException ex)
            {
                ErrorCharlas = ex.Message;
            }
        }

        #endregion

        #region Reto

        public bool EnReto
        {
            get => _enReto;
            private set
            {
                if (SetProperty(ref _enReto, value))
                {
                    OnPropertyChanged(nameof(SinTurnos));
                    OnPropertyChanged(nameof(AyudaCaja));
                }
            }
        }

        public bool CargandoReto
        {
            get => _cargandoReto;
            private set => SetProperty(ref _cargandoReto, value);
        }

        /// <summary>«No le queda ningún reto por hoy…» (en lugar del reto).</summary>
        public string TextoSinReto
        {
            get => _textoSinReto;
            private set => SetProperty(ref _textoSinReto, value);
        }

        public ICommand OtroRetoCommand { get; }
        public ICommand HacerMiPreguntaCommand { get; }

        /// <summary>
        /// El reto de hoy (o el siguiente): un turno con la pregunta de un compañero y sus opciones barajadas. Antes se pregunta a la API si
        /// ahora toca verificar una respuesta (30/12/26, mezcladas entre los retos): si toca, sale esa carta y el reto queda para después.
        /// Sin <paramref name="mezclar"/>, el reto directamente.
        /// </summary>
        public async Task CargarRetoAsync(bool otro, bool mezclar = true)
        {
            if (_esperando || _cargandoReto)
            {
                return;
            }
            CargandoReto = true;
            try
            {
                if (mezclar && await PonerVerificacionAsync(mezcla: true, salvo: Verificacion?.Mensaje))
                {
                    _otroRetoTrasVerificar = otro;
                    return;
                }
                if (_esperando)
                {
                    return; // ha hecho su propia pregunta mientras tanto: no se le quita
                }
                RetoAsesorModel reto = await _servicio.Reto(otro);
                _charla = null;
                Turnos.Clear();
                SalirDeValidacion();
                EnReto = true;
                if (reto == null || reto.Opciones == null || reto.Opciones.Count == 0)
                {
                    TextoSinReto = "Ahora mismo no hay más retos. Vuelva mañana o haga su propia pregunta.";
                }
                else
                {
                    TextoSinReto = null;
                    var turno = TurnoAsesorViewModel.DeReto(reto, _servicio, Estado, VerFicha);
                    Turnos.Add(turno);
                    TurnoActualizado?.Invoke(this, turno);
                }
            }
            catch (AsesorApiException ex)
            {
                _charla = null;
                Turnos.Clear();
                SalirDeValidacion();
                EnReto = true;
                TextoSinReto = ex.JuegoNoDisponible ? "Los retos todavía no están disponibles." : ex.Message;
                if (ex.Codigo == AsesorApiException.CODIGO_JUEGO_SIN_TABLAS)
                {
                    Estado.JuegoNoDisponible();
                }
            }
            finally
            {
                CargandoReto = false;
                OnPropertyChanged(nameof(Charla));
                OnPropertyChanged(nameof(SinTurnos));
            }
        }

        #endregion

        #region ¿Es correcta esta respuesta? (Carlos 30/12/26)

        /// <summary>En pantalla, la carta «¿Es correcta esta respuesta?» (en lugar del reto).</summary>
        public bool EnVerificacion
        {
            get => _enVerificacion;
            private set
            {
                if (SetProperty(ref _enVerificacion, value))
                {
                    OnPropertyChanged(nameof(SinTurnos));
                    OnPropertyChanged(nameof(AyudaCaja));
                }
            }
        }

        public VerificacionAsesorViewModel Verificacion
        {
            get => _verificacion;
            private set => SetProperty(ref _verificacion, value);
        }

        /// <summary>Por qué no se ha podido guardar la anterior (409: ya estaba contestada o decidida), encima de lo siguiente.</summary>
        public string AvisoVerificacion
        {
            get => _avisoVerificacion;
            private set => SetProperty(ref _avisoVerificacion, value);
        }

        /// <summary>«Otra»: la deja sin contestar (volverá a salir).</summary>
        public ICommand OtraVerificacionCommand { get; }
        /// <summary>«Siguiente», ya contestada: el reto que tocaba (o la carta que diga la API).</summary>
        public ICommand SeguirTrasVerificarCommand { get; }

        /// <summary>Ha salido la carta: la vista le pone el foco.</summary>
        public event EventHandler VerificacionMostrada;

        /// <summary>Pide la siguiente y la pinta. False si no hay (o no se puede leer): la pantalla se queda como estaba. Nunca lanza.</summary>
        private async Task<bool> PonerVerificacionAsync(bool mezcla, int? salvo)
        {
            CartaVerificacionModel carta = null;
            try
            {
                carta = await _servicio.SiguienteVerificacion(mezcla, salvo);
            }
            catch (Exception ex)
            {
                Registrar(ex, "leer la siguiente respuesta por verificar");
            }
            if (!ReglasVerificacion.EsValida(carta) || _esperando)
            {
                return false;
            }
            _charla = null;
            Turnos.Clear();
            EnReto = false;
            TextoSinReto = null;
            SalirDeValidacion();
            var vm = new VerificacionAsesorViewModel(carta, _servicio, Estado, VerFicha);
            vm.YaNoSePuede += OnYaNoSePuedeVerificar;
            Verificacion = vm;
            EnVerificacion = true;
            VerificacionMostrada?.Invoke(this, EventArgs.Empty);
            return true;
        }

        private async Task OtraVerificacionAsync()
        {
            if (_esperando || _cargandoReto)
            {
                return;
            }
            bool hay;
            CargandoReto = true;
            try
            {
                hay = await PonerVerificacionAsync(mezcla: false, salvo: Verificacion?.Mensaje);
            }
            finally
            {
                CargandoReto = false;
            }
            if (!hay && Verificacion != null)
            {
                AvisoVerificacion = "Ahora mismo no hay ninguna otra respuesta por verificar. Si no lo sabe, pulse «No lo sé».";
            }
        }

        private async void OnYaNoSePuedeVerificar(object sender, string texto)
        {
            try
            {
                if (!ReferenceEquals(sender, Verificacion))
                {
                    return; // ya está en otra cosa
                }
                await CargarRetoAsync(_otroRetoTrasVerificar);
                if (EnReto || EnVerificacion)
                {
                    AvisoVerificacion = texto;
                }
            }
            catch (Exception ex)
            {
                Registrar(ex, "pasar a la siguiente respuesta por verificar");
            }
        }

        private void SalirDeVerificacion()
        {
            EnVerificacion = false;
            Verificacion = null;
            AvisoVerificacion = null;
        }

        #endregion

        #region Respuestas en revisión (formadoras, Carlos 30/12/26)

        /// <summary>Las respuestas en las que no hay acuerdo, con sus votos y motivos (solo lectura).</summary>
        public ObservableCollection<VerificacionFilaViewModel> EnRevision { get; } = new ObservableCollection<VerificacionFilaViewModel>();

        /// <summary>Es formadora y la API se las deja ver (con 403, 404 o 503 no se enseña la entrada).</summary>
        public bool PuedeVerRevision
        {
            get => _puedeVerRevision;
            private set => SetProperty(ref _puedeVerRevision, value);
        }

        public string TextoBotonRevision => EnRevision.Count > 0 ? $"Respuestas en revisión ({EnRevision.Count})" : "Respuestas en revisión";
        public bool SinRevision => EnRevision.Count == 0;

        /// <summary>En pantalla, la lista (en lugar de la conversación).</summary>
        public bool ViendoRevision
        {
            get => _viendoRevision;
            private set
            {
                if (SetProperty(ref _viendoRevision, value))
                {
                    OnPropertyChanged(nameof(SinTurnos));
                    OnPropertyChanged(nameof(AyudaCaja));
                }
            }
        }

        public ICommand VerRevisionCommand { get; }

        /// <summary>Lee la lista si es formadora. Nunca lanza: si no se puede, la entrada se esconde.</summary>
        public async Task LeerRevisionAsync()
        {
            System.Collections.Generic.List<VerificacionModel> filas = null;
            try
            {
                filas = _esFormadora ? await _servicio.RespuestasEnRevision() : null;
            }
            catch (Exception ex)
            {
                Registrar(ex, "leer las respuestas en revisión");
            }
            EnRevision.Clear();
            foreach (VerificacionModel fila in (filas ?? new System.Collections.Generic.List<VerificacionModel>()).Where(f => f != null))
            {
                EnRevision.Add(new VerificacionFilaViewModel(fila));
            }
            PuedeVerRevision = filas != null;
            OnPropertyChanged(nameof(TextoBotonRevision));
            OnPropertyChanged(nameof(SinRevision));
        }

        private async Task VerRevisionAsync()
        {
            await LeerRevisionAsync();
            if (!PuedeVerRevision || _esperando)
            {
                return;
            }
            _charla = null;
            Turnos.Clear();
            EnReto = false;
            TextoSinReto = null;
            SalirDeValidacion();
            ViendoRevision = true;
            OnPropertyChanged(nameof(Charla));
        }

        #endregion

        #region Validar una propuesta

        /// <summary>En pantalla, la carta «Validar una propuesta» (en lugar de la conversación).</summary>
        public bool EnValidacion
        {
            get => _enValidacion;
            private set
            {
                if (SetProperty(ref _enValidacion, value))
                {
                    OnPropertyChanged(nameof(SinTurnos));
                    OnPropertyChanged(nameof(AyudaCaja));
                }
            }
        }

        public ValidacionAsesorViewModel Validacion
        {
            get => _validacion;
            private set
            {
                if (SetProperty(ref _validacion, value))
                {
                    OnPropertyChanged(nameof(HayValidacion));
                }
            }
        }

        public bool HayValidacion => _validacion != null;

        public bool CargandoValidacion
        {
            get => _cargandoValidacion;
            private set => SetProperty(ref _cargandoValidacion, value);
        }

        /// <summary>«Ahora mismo no hay propuestas…» (en lugar de la carta).</summary>
        public string TextoSinValidacion
        {
            get => _textoSinValidacion;
            private set => SetProperty(ref _textoSinValidacion, value);
        }

        /// <summary>Cuántas puede validar (null = no se sabe).</summary>
        public int? ValidacionesPendientes
        {
            get => _validacionesPendientes;
            private set
            {
                if (SetProperty(ref _validacionesPendientes, value))
                {
                    OnPropertyChanged(nameof(TextoBotonValidar));
                }
            }
        }

        /// <summary>«Validar (3)» o «Validar».</summary>
        public string TextoBotonValidar => _validacionesPendientes > 0 ? $"Validar ({_validacionesPendientes})" : "Validar";

        public ICommand ValidarCommand { get; }
        public ICommand OtraValidacionCommand { get; }

        /// <summary>La siguiente propuesta por validar (u otra). Nunca lanza.</summary>
        public async Task CargarValidacionAsync(bool otra)
        {
            if (_esperando || _cargandoValidacion)
            {
                return;
            }
            CargandoValidacion = true;
            try
            {
                ValidacionAsesorModel validacion = await _servicio.SiguienteValidacion(otra);
                _charla = null;
                Turnos.Clear();
                EnReto = false;
                TextoSinReto = null;
                SalirDeDuda();
                EnValidacion = true;
                if (validacion == null)
                {
                    Validacion = null;
                    TextoSinValidacion = ReglasGestionAsesor.TEXTO_SIN_VALIDACIONES;
                    ValidacionesPendientes = 0;
                }
                else
                {
                    TextoSinValidacion = null;
                    Validacion = new ValidacionAsesorViewModel(validacion, _servicio, Estado, VerFicha);
                }
            }
            catch (AsesorApiException ex)
            {
                _charla = null;
                Turnos.Clear();
                EnReto = false;
                SalirDeDuda();
                EnValidacion = true;
                Validacion = null;
                TextoSinValidacion = ex.GestionSinTablas || ex.Estado == 404 || ex.Estado == 501
                    ? "Validar afirmaciones todavía no está disponible."
                    : ReglasGestionAsesor.MensajeError(ex);
            }
            finally
            {
                CargandoValidacion = false;
                OnPropertyChanged(nameof(Charla));
                OnPropertyChanged(nameof(SinTurnos));
            }
            _ = ContarValidacionesAsync();
        }

        private void SalirDeValidacion()
        {
            SalirDeDuda();
            EnValidacion = false;
            Validacion = null;
            TextoSinValidacion = null;
        }

        /// <summary>El contador del botón «Validar». Nunca lanza.</summary>
        public async Task ContarValidacionesAsync()
        {
            try
            {
                ValidacionesPendientes = await _servicio.ValidacionesPendientes();
            }
            catch (Exception)
            {
                ValidacionesPendientes = null;
            }
        }

        #endregion

        #region Duda técnica (formadoras, Carlos 29/12/26)

        /// <summary>En pantalla, la carta «Duda técnica» (en lugar de la conversación).</summary>
        public bool EnDuda
        {
            get => _enDuda;
            private set
            {
                if (SetProperty(ref _enDuda, value))
                {
                    OnPropertyChanged(nameof(SinTurnos));
                    OnPropertyChanged(nameof(AyudaCaja));
                }
            }
        }

        public DudaTecnicaViewModel Duda
        {
            get => _duda;
            private set
            {
                if (SetProperty(ref _duda, value))
                {
                    OnPropertyChanged(nameof(HayDuda));
                }
            }
        }

        public bool HayDuda => _duda != null;

        public string TextoSinDuda
        {
            get => _textoSinDuda;
            private set => SetProperty(ref _textoSinDuda, value);
        }

        public bool CargandoDuda
        {
            get => _cargandoDuda;
            private set => SetProperty(ref _cargandoDuda, value);
        }

        /// <summary>0 si no es formadora o no tiene ninguna.</summary>
        public int DudasPendientes
        {
            get => _dudasPendientes;
            private set
            {
                if (SetProperty(ref _dudasPendientes, value))
                {
                    OnPropertyChanged(nameof(HayDudasPendientes));
                    OnPropertyChanged(nameof(TextoBotonDuda));
                }
            }
        }

        public bool HayDudasPendientes => _dudasPendientes > 0;
        public string TextoBotonDuda => $"{ReglasDudaTecnica.TITULO} ({_dudasPendientes})";

        public ICommand DudaCommand { get; }
        /// <summary>«Ahora no»: no está segura; la duda sigue pendiente y pasa a lo siguiente.</summary>
        public ICommand AplazarDudaCommand { get; }
        public ICommand SiguienteDudaCommand { get; }

        /// <summary>El botón «Validar»: las dudas técnicas de una formadora salen antes que las demás cartas.</summary>
        public async Task ValidarAsync()
        {
            await ContarDudasAsync();
            if (!HayDudasPendientes || !await CargarDudaAsync())
            {
                await CargarValidacionAsync(otra: false);
            }
        }

        /// <summary>Pedida expresamente: también las que había dejado para luego.</summary>
        private async Task AbrirDudaAsync()
        {
            _dudasAplazadas.Clear();
            if (!await CargarDudaAsync())
            {
                MostrarSinDudas(ReglasDudaTecnica.TEXTO_SIN_DUDAS);
            }
        }

        private async Task AplazarDudaAsync()
        {
            if (Duda != null)
            {
                _ = _dudasAplazadas.Add(Duda.Modelo.Id);
            }
            await SeguirTrasLaDudaAsync();
        }

        /// <summary>La siguiente duda y, si no quedan, las afirmaciones por validar.</summary>
        private async Task SeguirTrasLaDudaAsync()
        {
            if (!await CargarDudaAsync())
            {
                await CargarValidacionAsync(otra: false);
            }
        }

        /// <summary>
        /// Pone en pantalla la primera duda que no haya dejado para luego. False si no hay ninguna (o no se pueden leer): la pantalla se
        /// queda como estaba. Nunca lanza.
        /// </summary>
        public async Task<bool> CargarDudaAsync()
        {
            if (_esperando || _cargandoDuda)
            {
                return true;
            }
            CargandoDuda = true;
            try
            {
                var dudas = await _servicio.DudasPendientes() ?? new System.Collections.Generic.List<DudaTecnicaModel>();
                DudasPendientes = dudas.Count;
                DudaTecnicaModel siguiente = dudas.FirstOrDefault(d => d != null && !_dudasAplazadas.Contains(d.Id));
                if (siguiente == null)
                {
                    return false;
                }
                EntrarEnDuda();
                Duda = new DudaTecnicaViewModel(siguiente, _servicio, Estado);
                return true;
            }
            catch (AsesorApiException)
            {
                DudasPendientes = 0; // sin las tablas, sin permiso o sin conexión: lo de siempre
                return false;
            }
            finally
            {
                CargandoDuda = false;
            }
        }

        private void EntrarEnDuda()
        {
            _charla = null;
            Turnos.Clear();
            EnReto = false;
            TextoSinReto = null;
            SalirDeValidacion();
            EnDuda = true;
            OnPropertyChanged(nameof(Charla));
            OnPropertyChanged(nameof(SinTurnos));
        }

        private void MostrarSinDudas(string texto)
        {
            EntrarEnDuda();
            TextoSinDuda = texto;
        }

        /// <summary>Por aquí salen todas las cartas al cambiar de modo.</summary>
        private void SalirDeDuda()
        {
            SalirDeVerificacion();
            ViendoRevision = false;
            EnDuda = false;
            Duda = null;
            TextoSinDuda = null;
        }

        /// <summary>El contador del botón «Duda técnica». Nunca lanza; quien no es formadora, 0.</summary>
        public async Task ContarDudasAsync()
        {
            try
            {
                SoyFormadoraModel soy = await _servicio.SoyFormadora();
                _esFormadora = soy?.EsFormadora == true;
                DudasPendientes = soy?.EsFormadora == true ? soy.Pendientes : 0;
            }
            catch (Exception)
            {
                DudasPendientes = 0;
            }
        }

        #endregion

        #region Gestión

        /// <summary>«Gestión» (solo Dirección e Informática): la pantalla de supervisión del asesor.</summary>
        public bool EsGestor => Estado.EsGestor;

        public IRelayCommand AbrirGestionCommand { get; }

        private void AbrirGestion()
        {
            try
            {
                _navegacion.RequestNavigate("MainRegion", InicioAsesorViewModel.VISTA_GESTION);
            }
            catch (Exception ex)
            {
                Registrar(ex, "abrir la gestión del asesor");
            }
        }

        #endregion

        #region Marcador

        public bool MostrarMarcador
        {
            get => _mostrarMarcador;
            set => SetProperty(ref _mostrarMarcador, value);
        }

        public MarcadorAsesorViewModel Marcador
        {
            get => _marcador;
            private set => SetProperty(ref _marcador, value);
        }

        public string ErrorMarcador
        {
            get => _errorMarcador;
            private set => SetProperty(ref _errorMarcador, value);
        }

        public ICommand AlternarMarcadorCommand { get; }
        public ICommand CerrarMarcadorCommand { get; }

        private async Task AlternarMarcadorAsync()
        {
            if (MostrarMarcador)
            {
                MostrarMarcador = false;
                return;
            }
            await AbrirMarcadorAsync();
        }

        public async Task AbrirMarcadorAsync()
        {
            MostrarMarcador = true;
            await CargarMarcadorAsync();
        }

        private async Task CargarMarcadorSinMostrarAsync()
        {
            try
            {
                await CargarMarcadorAsync();
                if (Estado.JuegoDisponible)
                {
                    await ContarValidacionesAsync();
                    await ContarDudasAsync();
                    await LeerRevisionAsync();
                }
            }
            catch (Exception)
            {
                // Nunca rompe la pestaña
            }
        }

        public async Task CargarMarcadorAsync()
        {
            ErrorMarcador = null;
            try
            {
                MarcadorAsesorModel marcador = await _servicio.Marcador();
                Estado.Actualizar(marcador);
                Marcador = new MarcadorAsesorViewModel(marcador, await _servicio.MisApuntes());
            }
            catch (AsesorApiException ex)
            {
                if (ex.JuegoNoDisponible)
                {
                    Estado.JuegoNoDisponible();
                    MostrarMarcador = false;
                }
                ErrorMarcador = ex.Message;
            }
        }

        private void OnEstadoCambiado(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(EstadoAsesor.EsGestor))
            {
                OnPropertyChanged(nameof(EsGestor));
                AbrirGestionCommand.NotifyCanExecuteChanged();
            }
            if (e.PropertyName == nameof(EstadoAsesor.JuegoDisponible))
            {
                foreach (TurnoAsesorViewModel turno in Turnos)
                {
                    turno.ActualizarJuego();
                }
            }
        }

        #endregion

        private void PedirFoco() => FocoEnCajaPedido?.Invoke(this, EventArgs.Empty);

        private static void EnInterfazPorDefecto(Action accion)
        {
            System.Windows.Threading.Dispatcher dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                accion();
            }
            else
            {
                _ = dispatcher.BeginInvoke(accion);
            }
        }

        private void Registrar(Exception error, string queHacia)
        {
            try
            {
                _registrarError?.Invoke(error, "Buscador asesor: " + queHacia);
            }
            catch
            {
                // El registro nunca rompe la pestaña
            }
        }
    }
}

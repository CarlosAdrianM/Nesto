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

            // Débil: la pestaña se puede cerrar y el estado vive lo que Nesto
            PropertyChangedEventManager.AddHandler(Estado, OnEstadoCambiado, string.Empty);
            _pasos.PasoRecibido += OnPasoRecibido;
        }

        public EstadoAsesor Estado { get; }

        public string TextoEnPruebas => ReglasPantallaAsesor.TEXTO_EN_PRUEBAS;

        public ObservableCollection<TurnoAsesorViewModel> Turnos { get; } = new ObservableCollection<TurnoAsesorViewModel>();

        public bool SinTurnos => Turnos.Count == 0 && !EnReto;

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
        public string AyudaCaja => _charla.HasValue && !EnReto ? "Responda o siga preguntando…" : "Pregunte lo que quiera…";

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
                _ = CargarRetoAsync(otro: false);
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
            if (EnReto)
            {
                // Escribir con un reto en pantalla es hacer su propia pregunta
                NuevaPregunta();
            }
            var turno = new TurnoAsesorViewModel(texto, _servicio, Estado, VerFicha, ResponderAsync) { Esperando = true };
            Turnos.Add(turno);
            OnPropertyChanged(nameof(SinTurnos));
            TextoPregunta = string.Empty;
            _turnoEnEspera = turno;
            Esperando = true;
            TurnoActualizado?.Invoke(this, turno);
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
                    turno.PonerRespuesta(respuesta);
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

        /// <summary>El reto de hoy (o el siguiente): un turno con la pregunta de un compañero y sus opciones barajadas.</summary>
        public async Task CargarRetoAsync(bool otro)
        {
            if (_esperando || _cargandoReto)
            {
                return;
            }
            CargandoReto = true;
            try
            {
                RetoAsesorModel reto = await _servicio.Reto(otro);
                _charla = null;
                Turnos.Clear();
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
                Marcador = new MarcadorAsesorViewModel(marcador);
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

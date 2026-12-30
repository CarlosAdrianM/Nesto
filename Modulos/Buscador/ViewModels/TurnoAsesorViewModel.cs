using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>
    /// Un turno de la conversación con el asesor: la pregunta (burbuja) y su respuesta (tarjetas, pregunta clave, respuesta a una duda,
    /// aviso). Debajo de una respuesta de recomendar, el juego: cada gesto guarda SOLO la valoración completa del mensaje (sin botón
    /// «Enviar»), anima los puntos ganados junto al gesto y, si el envío falla, se queda «sin guardar» y se reintenta con el siguiente
    /// gesto (nunca un diálogo). También es el turno del modo reto (la pregunta de un compañero, sin decir de quién).
    /// </summary>
    public class TurnoAsesorViewModel : ObservableObject, IConPuntosAnimados
    {
        private readonly IServicioAsesor _servicio;
        private readonly EstadoAsesor _estado;
        private readonly Action<string> _verFicha;
        private readonly Func<string, Task> _responder;
        private List<string> _ordenPropuesto = new List<string>();
        private RespuestaAsesorModel _respuesta;
        private bool _esperando;
        private string _error;
        private string _faltaPreguntar;
        private bool _dano;
        private string _motivoDano;
        private string _textoNuevoEnFalta;
        private bool _sinGuardar;
        private string _estadoGuardado;
        private string _puntosAnimados;
        private string _textoPuntos;
        private string _desglosePuntos;
        private string _textoEspera = ReglasPantallaAsesor.TEXTO_PENSANDO;
        private bool _guardando;
        private bool _hayPendiente;
        private IConPuntosAnimados _origenPendiente;

        public TurnoAsesorViewModel(string pregunta, IServicioAsesor servicio, EstadoAsesor estado, Action<string> verFicha,
            Func<string, Task> responder, bool esReto = false)
        {
            Pregunta = pregunta?.Trim() ?? string.Empty;
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _estado = estado ?? throw new ArgumentNullException(nameof(estado));
            _verFicha = verFicha;
            _responder = responder;
            EsReto = esReto;
            AnadirEnFaltaCommand = new RelayCommand(() => AnadirEnFalta(TextoNuevoEnFalta, null));
            IdPeticion = Guid.NewGuid().ToString("N");
        }

        /// <summary>Un turno de reto: la pregunta de otro compañero con sus opciones barajadas.</summary>
        public static TurnoAsesorViewModel DeReto(RetoAsesorModel reto, IServicioAsesor servicio, EstadoAsesor estado, Action<string> verFicha)
        {
            var turno = new TurnoAsesorViewModel(reto?.Pregunta, servicio, estado, verFicha, null, esReto: true);
            turno.PonerRespuesta(new RespuestaAsesorModel
            {
                Mensaje = reto?.Mensaje,
                Tipo = ReglasPantallaAsesor.TIPO_RECOMENDAR,
                Opciones = reto?.Opciones ?? new List<ProductoAsesorModel>(),
                Aviso = reto?.Aviso
            });
            turno.PuntosPosibles = reto?.PuntosPosibles ?? 0;
            turno.ValoradoPor = reto?.ValoradoPor ?? 0;
            return turno;
        }

        public string Pregunta { get; }
        public bool EsReto { get; }
        public int PuntosPosibles { get; private set; }
        public int ValoradoPor { get; private set; }
        public string TextoReto => EsReto
            ? (PuntosPosibles > 0 ? $"Hasta {ReglasPantallaAsesor.TextoPuntos(PuntosPosibles)} · " : string.Empty) + ReglasPantallaAsesor.TextoValoradoPor(ValoradoPor)
            : string.Empty;

        /// <summary>Lo que se manda como IdPeticion para los pasos en vivo.</summary>
        public string IdPeticion { get; }

        public RespuestaAsesorModel Respuesta => _respuesta;

        public int? Mensaje => _respuesta?.Mensaje;

        public bool Esperando
        {
            get => _esperando;
            set => SetProperty(ref _esperando, value);
        }

        /// <summary>«Pensando la respuesta…» o el paso en vivo que llegue por SignalR.</summary>
        public string TextoEspera
        {
            get => _textoEspera;
            set => SetProperty(ref _textoEspera, string.IsNullOrWhiteSpace(value) ? ReglasPantallaAsesor.TEXTO_PENSANDO : value.Trim());
        }

        public string Error
        {
            get => _error;
            private set
            {
                if (SetProperty(ref _error, value))
                {
                    OnPropertyChanged(nameof(HayError));
                }
            }
        }

        public bool HayError => !string.IsNullOrWhiteSpace(_error);

        public bool HayRespuesta => _respuesta != null;

        public bool EsDuda => _respuesta != null && ReglasPantallaAsesor.EsDuda(_respuesta.Tipo);

        public bool EsRecomendar => _respuesta != null && !EsDuda && !EsOtroTipo;

        /// <summary>Un tipo que esta versión no conoce: se enseña su aviso (y lo que traiga), sin juego.</summary>
        public bool EsOtroTipo => _respuesta != null && ReglasPantallaAsesor.EsTipoDesconocido(_respuesta.Tipo);

        public string Aviso
        {
            get
            {
                string aviso = _respuesta?.Aviso?.Trim();
                // De un tipo desconocido y sin nada que pintar, al menos se dice: nunca un turno en blanco
                bool enBlanco = EsOtroTipo && string.IsNullOrEmpty(aviso) && !HayTextoRespuesta && !HayPreguntaClave && !HayTarjetas && !HayNombrados;
                return enBlanco ? ReglasPantallaAsesor.TEXTO_SIN_RESPUESTA : aviso;
            }
        }

        public bool HayAviso => !string.IsNullOrWhiteSpace(Aviso);

        /// <summary>«noEsPregunta» de una referencia que existe: el enlace a su ficha (null si no hay o está anulado: basta el aviso).</summary>
        public ProductoEnlaceViewModel ProductoBuscado
        {
            get
            {
                ProductoBuscadoModel buscado = _respuesta?.ProductoBuscado;
                return !EsOtroTipo || buscado == null || buscado.Anulado || string.IsNullOrWhiteSpace(buscado.Producto) ? null
                    : new ProductoEnlaceViewModel("Abrir la ficha de "
                        + ReglasGestionAsesor.TextoProducto(new ProductoCriterioModel { Producto = buscado.Producto, Nombre = buscado.Nombre }), buscado.Producto, _verFicha);
            }
        }

        public bool HayProductoBuscado => ProductoBuscado != null;

        /// <summary>Por qué esta pregunta no ha sumado puntos (vacío si ha sumado o la API no lo dice).</summary>
        public string TextoMotivoPuntos => _respuesta?.Puntos?.Motivo?.Trim() ?? string.Empty;

        public string PreguntaClave => _respuesta?.PreguntaClave?.Trim();

        public bool HayPreguntaClave => !string.IsNullOrWhiteSpace(PreguntaClave);

        public string TextoRespuesta => _respuesta?.Respuesta?.Trim();

        public bool HayTextoRespuesta => (EsDuda || EsOtroTipo) && !string.IsNullOrWhiteSpace(TextoRespuesta);

        public bool NoLoSabemos => EsDuda && ReglasPantallaAsesor.NoLoSabemos(_respuesta.Sabe);

        public string TextoNoLoSabemos => ReglasPantallaAsesor.TEXTO_NO_SABEMOS;

        public ObservableCollection<TarjetaOpcionViewModel> Tarjetas { get; } = new ObservableCollection<TarjetaOpcionViewModel>();

        public bool HayTarjetas => Tarjetas.Count > 0;

        public ObservableCollection<ProductoTarjetaViewModel> Nombrados { get; } = new ObservableCollection<ProductoTarjetaViewModel>();

        public bool HayNombrados => Nombrados.Count > 0;

        public ObservableCollection<RespuestaPosibleViewModel> RespuestasPosibles { get; } = new ObservableCollection<RespuestaPosibleViewModel>();

        public bool HayRespuestasPosibles => RespuestasPosibles.Count > 0;

        /// <summary>Solo Dirección e Informática (la API manda el Detalle solo a ellos).</summary>
        public bool HayDetalle => _respuesta?.Detalle != null;

        public string TextoDetalle => ReglasPantallaAsesor.TextoDetalle(_respuesta?.Detalle, _respuesta?.Milisegundos ?? 0);

        /// <summary>La respuesta ha llegado.</summary>
        public void PonerRespuesta(RespuestaAsesorModel respuesta)
        {
            _respuesta = respuesta;
            Esperando = false;
            Error = null;
            Tarjetas.Clear();
            Nombrados.Clear();
            RespuestasPosibles.Clear();
            if (respuesta != null)
            {
                foreach (ProductoAsesorModel opcion in (respuesta.Opciones ?? new List<ProductoAsesorModel>()).Where(o => o != null))
                {
                    Tarjetas.Add(new TarjetaOpcionViewModel(opcion, this, _verFicha));
                }
                foreach (ProductoAsesorModel nombrado in (respuesta.Nombrados ?? new List<ProductoAsesorModel>()).Where(o => o != null))
                {
                    Nombrados.Add(new ProductoTarjetaViewModel(nombrado, _verFicha));
                }
                if (_responder != null)
                {
                    foreach (SegunRespuestaAsesorModel segun in (respuesta.SegunRespuesta ?? new List<SegunRespuestaAsesorModel>())
                        .Where(s => !string.IsNullOrWhiteSpace(s?.Si)))
                    {
                        string si = segun.Si.Trim();
                        RespuestasPosibles.Add(new RespuestaPosibleViewModel(si, new AsyncRelayCommand(() => _responder(si))));
                    }
                }
            }
            _ordenPropuesto = Tarjetas.Select(t => t.Producto).ToList();
            OnPropertyChanged(string.Empty);
        }

        #region Trivial de la espera

        private TrivialAsesorViewModel _trivial;
        private RespuestaAsesorModel _retenida;

        /// <summary>El trivial de la espera de este turno (null si no toca).</summary>
        public TrivialAsesorViewModel Trivial
        {
            get => _trivial;
            private set
            {
                if (SetProperty(ref _trivial, value))
                {
                    OnPropertyChanged(nameof(HayTrivial));
                }
            }
        }

        public bool HayTrivial => _trivial != null;

        /// <summary>La respuesta está lista pero retenida hasta que vote el trivial obligatorio.</summary>
        public bool RespuestaRetenida => _retenida != null;

        /// <summary>Llega el trivial: solo si aún se espera la respuesta (si llega tarde, no se enseña).</summary>
        public bool PonerTrivial(TrivialAsesorViewModel trivial)
        {
            if (trivial == null || _trivial != null || !Esperando || _respuesta != null || HayError)
            {
                return false;
            }
            Trivial = trivial;
            trivial.Contestado += OnTrivialContestado;
            return true;
        }

        /// <summary>
        /// Llega la respuesta. Con un trivial obligatorio sin votar, se RETIENE (no se enseña hasta votar); si no, se pone y el trivial se
        /// pliega (si no votó, cuenta como saltado). Devuelve si se ha enseñado.
        /// </summary>
        public bool RecibirRespuesta(RespuestaAsesorModel respuesta)
        {
            if (ReglasPantallaAsesor.EsTipoDesconocido(respuesta?.Tipo))
            {
                // Lo escrito no era una pregunta (30/12/26): su aviso sale ya, sin retenerlo ni ofrecer el trivial con él
                PonerRespuesta(respuesta);
                _trivial?.AlLlegarRespuesta();
                if (_trivial != null && !_trivial.HaVotado && !_trivial.Votando)
                {
                    Trivial = null;
                }
                return true;
            }
            if (_trivial != null && _trivial.Obligatorio && !_trivial.HaVotado)
            {
                _retenida = respuesta;
                Esperando = false;
                _trivial.RespuestaLista = true;
                OnPropertyChanged(nameof(RespuestaRetenida));
                return false;
            }
            PonerRespuesta(respuesta);
            _trivial?.AlLlegarRespuesta();
            return true;
        }

        /// <summary>Se enseña la respuesta retenida (lo llama el trivial al votar).</summary>
        public event EventHandler RespuestaSoltada;

        private void OnTrivialContestado(object sender, EventArgs e)
        {
            if (_retenida == null)
            {
                return;
            }
            RespuestaAsesorModel respuesta = _retenida;
            _retenida = null;
            PonerRespuesta(respuesta);
            OnPropertyChanged(nameof(RespuestaRetenida));
            RespuestaSoltada?.Invoke(this, EventArgs.Empty);
        }

        #endregion

        public void PonerError(string error)
        {
            Esperando = false;
            Error = string.IsNullOrWhiteSpace(error) ? ReglasPantallaAsesor.TEXTO_NO_DISPONIBLE : error.Trim();
        }

        #region Juego

        /// <summary>El juego se enseña con una respuesta de recomendar guardada (con Id) y la API con el juego.</summary>
        public bool JuegoVisible => _estado.JuegoDisponible && Mensaje.HasValue && EsRecomendar && Tarjetas.Count > 0;

        /// <summary>Lo llama la pestaña cuando cambia si el juego está disponible.</summary>
        public void ActualizarJuego() => OnPropertyChanged(nameof(JuegoVisible));

        public string TextoOrden => ReglasPantallaAsesor.TEXTO_ORDEN;

        public ObservableCollection<ProductoEnFaltaViewModel> EchadosEnFalta { get; } = new ObservableCollection<ProductoEnFaltaViewModel>();

        /// <summary>Lo escrito en «¿Echa en falta algún producto?» (el autocompletar pone la referencia).</summary>
        public string TextoNuevoEnFalta
        {
            get => _textoNuevoEnFalta;
            set => SetProperty(ref _textoNuevoEnFalta, value);
        }

        public ICommand AnadirEnFaltaCommand { get; }

        public string FaltaPreguntar
        {
            get => _faltaPreguntar;
            set
            {
                if (SetProperty(ref _faltaPreguntar, value))
                {
                    Guardar(this);
                }
            }
        }

        /// <summary>«Esta respuesta puede hacer daño»: pide el motivo.</summary>
        public bool Dano
        {
            get => _dano;
            set
            {
                if (SetProperty(ref _dano, value))
                {
                    Guardar(this);
                }
            }
        }

        public string MotivoDano
        {
            get => _motivoDano;
            set
            {
                if (SetProperty(ref _motivoDano, value) && _dano)
                {
                    Guardar(this);
                }
            }
        }

        public bool SinGuardar
        {
            get => _sinGuardar;
            private set => SetProperty(ref _sinGuardar, value);
        }

        /// <summary>«Sin guardar: …» o el motivo de la API (p. ej., una referencia que no existe).</summary>
        public string EstadoGuardado
        {
            get => _estadoGuardado;
            private set => SetProperty(ref _estadoGuardado, value);
        }

        public string PuntosAnimados
        {
            get => _puntosAnimados;
            set => SetProperty(ref _puntosAnimados, value);
        }

        /// <summary>«12 puntos por esta respuesta»; vacío hasta la primera valoración con puntos.</summary>
        public string TextoPuntos
        {
            get => _textoPuntos;
            private set => SetProperty(ref _textoPuntos, value);
        }

        /// <summary>El desglose de la API, una línea por concepto (para la ayuda del contador).</summary>
        public string DesglosePuntos
        {
            get => _desglosePuntos;
            private set => SetProperty(ref _desglosePuntos, value);
        }

        public void AnadirEnFalta(string producto, string nombre)
        {
            string referencia = producto?.Trim();
            TextoNuevoEnFalta = string.Empty;
            if (string.IsNullOrEmpty(referencia)
                || EchadosEnFalta.Any(e => string.Equals(e.Producto, referencia, StringComparison.OrdinalIgnoreCase))
                || Tarjetas.Any(t => string.Equals(t.Producto, referencia, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            var nuevo = new ProductoEnFaltaViewModel(referencia, nombre, this);
            EchadosEnFalta.Add(nuevo);
            Guardar(nuevo);
        }

        public void QuitarEnFalta(ProductoEnFaltaViewModel producto)
        {
            if (producto != null && EchadosEnFalta.Remove(producto))
            {
                Guardar(this);
            }
        }

        /// <summary>← (-1) o → (+1).</summary>
        public void MoverTarjeta(TarjetaOpcionViewModel tarjeta, int desplazamiento)
        {
            int desde = Tarjetas.IndexOf(tarjeta);
            MoverTarjetaA(tarjeta, desde + desplazamiento);
        }

        /// <summary>Arrastrar y soltar: la tarjeta pasa a la posición <paramref name="hasta"/>.</summary>
        public void MoverTarjetaA(TarjetaOpcionViewModel tarjeta, int hasta)
        {
            int desde = Tarjetas.IndexOf(tarjeta);
            if (ReglasPantallaAsesor.Mover(Tarjetas, desde, hasta))
            {
                Guardar(tarjeta);
            }
        }

        public ValoracionAsesorModel ConstruirValoracion()
            => ReglasPantallaAsesor.ConstruirValoracion(
                _ordenPropuesto,
                Tarjetas.Select(t => t.Producto),
                Tarjetas.Select(t => t.ComoJuicio()),
                EchadosEnFalta.Select(e => new KeyValuePair<string, string>(e.Producto, e.Motivo)),
                _faltaPreguntar,
                _dano,
                _motivoDano);

        /// <summary>Un gesto: se guarda la valoración completa (sin esperar). Lo usan las tarjetas y los productos echados en falta.</summary>
        public void Guardar(IConPuntosAnimados origen) => _ = GuardarAsync(origen);

        /// <summary>
        /// Guarda la valoración completa del mensaje. Si ya se está guardando, se apunta y se manda otra vez al terminar (la última
        /// manda: repetirla la sustituye en la API). Nunca lanza.
        /// </summary>
        public async Task GuardarAsync(IConPuntosAnimados origen)
        {
            if (!Mensaje.HasValue || !JuegoVisible)
            {
                return;
            }
            _origenPendiente = origen ?? this;
            if (_guardando)
            {
                _hayPendiente = true;
                return;
            }
            _guardando = true;
            try
            {
                do
                {
                    _hayPendiente = false;
                    IConPuntosAnimados origenActual = _origenPendiente;
                    try
                    {
                        RespuestaValoracionModel respuesta = await _servicio.Valorar(Mensaje.Value, ConstruirValoracion());
                        SinGuardar = false;
                        EstadoGuardado = null;
                        PuntosValoracionModel puntos = respuesta?.Puntos;
                        if (puntos != null)
                        {
                            _estado.ActualizarTotal(puntos.Total);
                            Animar(origenActual, puntos.Ganados);
                            int delMensaje = puntos.Desglose?.Sum(d => d.Puntos) ?? (puntos.Antes + Math.Max(0, puntos.Ganados));
                            TextoPuntos = delMensaje > 0 ? $"{ReglasPantallaAsesor.TextoPuntos(delMensaje)} por esta respuesta" : null;
                            DesglosePuntos = puntos.Desglose == null || puntos.Desglose.Count == 0 ? null
                                : string.Join(Environment.NewLine, puntos.Desglose.Select(d => $"{d.Texto ?? d.Concepto}: {d.Puntos:+#;-#;0}"));
                        }
                    }
                    catch (AsesorApiException ex)
                    {
                        if (ex.Codigo == AsesorApiException.CODIGO_JUEGO_SIN_TABLAS)
                        {
                            _estado.JuegoNoDisponible();
                        }
                        SinGuardar = true;
                        EstadoGuardado = ex.Estado == 400 && !string.IsNullOrWhiteSpace(ex.MensajeApi)
                            ? $"Sin guardar: {ex.MensajeApi.Trim()}"
                            : ReglasPantallaAsesor.TEXTO_SIN_GUARDAR;
                    }
                    catch (Exception)
                    {
                        SinGuardar = true;
                        EstadoGuardado = ReglasPantallaAsesor.TEXTO_SIN_GUARDAR;
                    }
                }
                while (_hayPendiente);
            }
            finally
            {
                _guardando = false;
            }
        }

        private static void Animar(IConPuntosAnimados origen, int ganados)
        {
            string texto = ReglasPantallaAsesor.TextoGanados(ganados);
            if (origen == null || texto.Length == 0)
            {
                return;
            }
            origen.PuntosAnimados = string.Empty; // el mismo «+2» otra vez también se anima
            origen.PuntosAnimados = texto;
        }

        /// <summary>Al cargar una charla guardada: lo que el usuario ya había hecho en ese mensaje (sin volver a guardarlo).</summary>
        public void Restaurar(ValoracionAsesorModel valoracion)
        {
            if (valoracion == null)
            {
                return;
            }
            if (valoracion.ProductosOrden != null && valoracion.ProductosOrden.Count > 0)
            {
                int posicion = 0;
                foreach (string producto in valoracion.ProductosOrden)
                {
                    TarjetaOpcionViewModel tarjeta = Tarjetas.FirstOrDefault(t => string.Equals(t.Producto, producto?.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (tarjeta != null)
                    {
                        int desde = Tarjetas.IndexOf(tarjeta);
                        if (desde != posicion && posicion < Tarjetas.Count)
                        {
                            Tarjetas.Move(desde, posicion);
                        }
                        posicion++;
                    }
                }
            }
            foreach (JuicioOpcionModel juicio in valoracion.Opciones ?? new List<JuicioOpcionModel>())
            {
                Tarjetas.FirstOrDefault(t => string.Equals(t.Producto, juicio?.Producto?.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?.Restaurar(juicio.Juicio, juicio.Motivo);
            }
            foreach (string producto in valoracion.ProductosEchaEnFalta ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(producto) || EchadosEnFalta.Any(e => e.Producto == producto.Trim()))
                {
                    continue;
                }
                var enFalta = new ProductoEnFaltaViewModel(producto, null, this);
                string motivo = null;
                _ = valoracion.MotivosEchaEnFalta?.TryGetValue(producto, out motivo);
                enFalta.Restaurar(motivo);
                EchadosEnFalta.Add(enFalta);
            }
            _faltaPreguntar = valoracion.FaltaPreguntar;
            _dano = valoracion.Dano;
            _motivoDano = valoracion.Dano ? valoracion.Comentario : null;
            OnPropertyChanged(nameof(FaltaPreguntar));
            OnPropertyChanged(nameof(Dano));
            OnPropertyChanged(nameof(MotivoDano));
        }

        #endregion
    }
}

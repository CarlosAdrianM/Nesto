using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>
    /// La carta «¿Es correcta esta respuesta?» (Carlos 30/12/26): una duda que alguien le hizo al asesor y lo que contestó. Sale mezclada
    /// entre los retos. «Sí» y «No lo sé» se mandan al momento; «No» y «En parte» piden antes el motivo, en la propia carta. NEUTRA Y
    /// ANÓNIMA: no dice quién preguntó, ni qué han votado los demás, ni si el asesor decía saberlo.
    /// </summary>
    public class VerificacionAsesorViewModel : ObservableObject
    {
        private readonly IServicioAsesor _servicio;
        private readonly EstadoAsesor _estado;
        private string _motivo;
        private string _elegido;
        private bool _enviando;
        private bool _cerrada;
        private string _textoResultado;
        private string _error;
        private string _puntosAnimados;

        public VerificacionAsesorViewModel(CartaVerificacionModel modelo, IServicioAsesor servicio, EstadoAsesor estado, Action<string> verFicha = null)
        {
            Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _estado = estado;
            MinimoMotivo = modelo.MinimoMotivo > 0 ? modelo.MinimoMotivo : ReglasVerificacion.MINIMO_MOTIVO;
            Productos = (modelo.Nombrados ?? new List<ProductoAsesorModel>()).Where(p => !string.IsNullOrWhiteSpace(p?.Producto))
                .Select(p => new ProductoEnlaceViewModel(ReglasGestionAsesor.TextoProducto(new ProductoCriterioModel { Producto = p.Producto, Nombre = p.Nombre }), p.Producto, verFicha)).ToList();

            SiCommand = new AsyncRelayCommand(() => ElegirAsync(VotosVerificacion.SI), () => PuedeVotar);
            NoCommand = new AsyncRelayCommand(() => ElegirAsync(VotosVerificacion.NO), () => PuedeVotar);
            EnParteCommand = new AsyncRelayCommand(() => ElegirAsync(VotosVerificacion.EN_PARTE), () => PuedeVotar);
            NoLoSeCommand = new AsyncRelayCommand(() => ElegirAsync(VotosVerificacion.NO_LO_SE), () => PuedeVotar);
            EnviarCommand = new AsyncRelayCommand(() => EnviarAsync(Elegido), () => PuedeEnviar);
        }

        public CartaVerificacionModel Modelo { get; }
        public int Mensaje => Modelo.Mensaje;
        public string Titulo => string.IsNullOrWhiteSpace(Modelo.Titulo) ? ReglasVerificacion.TITULO : Modelo.Titulo.Trim();
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string Respuesta => Modelo.Respuesta?.Trim() ?? string.Empty;
        public string TextoDecide => Modelo.Decide ? ReglasVerificacion.TEXTO_DECIDE : string.Empty;
        public string TextoPuntosPosibles => Modelo.PuntosPosibles > 0 ? $"Hasta {ReglasPantallaAsesor.TextoPuntos(Modelo.PuntosPosibles)}" : string.Empty;
        public int MinimoMotivo { get; }
        public int MaximoMotivo => ReglasVerificacion.MAXIMO_MOTIVO;

        /// <summary>Los productos que nombra la respuesta, con el enlace a su ficha.</summary>
        public IReadOnlyList<ProductoEnlaceViewModel> Productos { get; }
        public bool HayProductos => Productos.Count > 0;

        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    OnPropertyChanged(nameof(TextoContador));
                    Notificar();
                }
            }
        }

        public string TextoContador => ReglasVerificacion.TextoContador(_motivo, MinimoMotivo);

        /// <summary>Lo que ha pulsado: enviado, o esperando su motivo.</summary>
        public string Elegido
        {
            get => _elegido;
            private set
            {
                if (SetProperty(ref _elegido, value))
                {
                    OnPropertyChanged(nameof(EligioSi));
                    OnPropertyChanged(nameof(EligioNo));
                    OnPropertyChanged(nameof(EligioEnParte));
                    OnPropertyChanged(nameof(EligioNoLoSe));
                    OnPropertyChanged(nameof(AyudaMotivo));
                    OnPropertyChanged(nameof(TextoEnviar));
                    Notificar();
                }
            }
        }

        public bool EligioSi => Elegido == VotosVerificacion.SI;
        public bool EligioNo => Elegido == VotosVerificacion.NO;
        public bool EligioEnParte => Elegido == VotosVerificacion.EN_PARTE;
        public bool EligioNoLoSe => Elegido == VotosVerificacion.NO_LO_SE;

        public string AyudaMotivo => EligioEnParte ? "Diga en una línea qué le falta o qué no es correcto:" : "Diga en una línea qué no es correcto:";
        public string TextoEnviar => "Enviar: " + ReglasVerificacion.TextoVoto(Elegido);

        /// <summary>Ha pulsado «No» o «En parte» y falta enviar el motivo.</summary>
        public bool PideMotivo => ReglasVerificacion.ExigeMotivo(Elegido) && !_cerrada;

        public bool PuedeVotar => !_enviando && !_cerrada;

        public bool PuedeEnviar => PuedeVotar && PideMotivo && MotivoValido;

        private bool MotivoValido
        {
            get
            {
                int largo = ReglasVerificacion.Limpio(_motivo).Length;
                return largo >= MinimoMotivo && largo <= MaximoMotivo;
            }
        }

        /// <summary>Votada, o ya no se puede votar: se pasa a la siguiente.</summary>
        public bool Cerrada
        {
            get => _cerrada;
            private set
            {
                if (SetProperty(ref _cerrada, value))
                {
                    Notificar();
                }
            }
        }

        public string TextoResultado
        {
            get => _textoResultado;
            private set => SetProperty(ref _textoResultado, value);
        }

        public string Error
        {
            get => _error;
            private set => SetProperty(ref _error, value);
        }

        public string PuntosAnimados
        {
            get => _puntosAnimados;
            private set => SetProperty(ref _puntosAnimados, value);
        }

        public IAsyncRelayCommand SiCommand { get; }
        public IAsyncRelayCommand NoCommand { get; }
        public IAsyncRelayCommand EnParteCommand { get; }
        public IAsyncRelayCommand NoLoSeCommand { get; }
        public IAsyncRelayCommand EnviarCommand { get; }

        /// <summary>409: ya la votó, ya está decidida o se ha apagado. Con el texto de la API; la pestaña lo enseña y pide la siguiente.</summary>
        public event EventHandler<string> YaNoSePuede;

        public Task ElegirAsync(string voto)
        {
            if (!PuedeVotar)
            {
                return Task.CompletedTask;
            }
            Error = null;
            Elegido = voto;
            return ReglasVerificacion.ExigeMotivo(voto) ? Task.CompletedTask : EnviarAsync(voto);
        }

        /// <summary>Vota. Nunca lanza: un error se queda en la carta, con lo escrito, y se puede volver a intentar.</summary>
        public async Task EnviarAsync(string voto)
        {
            bool conMotivo = ReglasVerificacion.ExigeMotivo(voto);
            if (string.IsNullOrEmpty(voto) || !PuedeVotar || (conMotivo && !MotivoValido))
            {
                return;
            }
            Enviando(true);
            Error = null;
            try
            {
                RespuestaVerificacionModel r = await _servicio.VotarVerificacion(Mensaje, new VotoVerificacionModel
                {
                    Voto = voto,
                    // Lo escrito para un «No» que luego ha cambiado a «Sí» no se manda: no es el motivo de ese voto
                    Motivo = conMotivo ? ReglasVerificacion.Limpio(_motivo) : null
                });
                TextoResultado = string.IsNullOrWhiteSpace(r?.Texto) ? ReglasVerificacion.TEXTO_GRACIAS : r.Texto.Trim();
                Cerrada = true;
                if (r?.Puntos != null)
                {
                    _estado?.ActualizarTotal(r.Puntos.Total);
                    PuntosAnimados = ReglasPantallaAsesor.TextoGanados(r.Puntos.Ganados);
                }
            }
            catch (AsesorApiException ex) when (ex.Estado == 409)
            {
                Cerrada = true;
                Error = ex.Message;
                YaNoSePuede?.Invoke(this, ex.Message);
            }
            catch (AsesorApiException ex)
            {
                Error = ex.Message;
                Cerrada = ex.Estado == 404; // no se puede verificar: a la siguiente
                if (!conMotivo && !Cerrada)
                {
                    Elegido = null; // no ha llegado: ningún botón se queda marcado como si hubiera contestado
                }
            }
            finally
            {
                Enviando(false);
            }
        }

        private void Enviando(bool enviando)
        {
            _enviando = enviando;
            Notificar();
        }

        private void Notificar()
        {
            OnPropertyChanged(nameof(PideMotivo));
            OnPropertyChanged(nameof(PuedeVotar));
            OnPropertyChanged(nameof(PuedeEnviar));
            SiCommand.NotifyCanExecuteChanged();
            NoCommand.NotifyCanExecuteChanged();
            EnParteCommand.NotifyCanExecuteChanged();
            NoLoSeCommand.NotifyCanExecuteChanged();
            EnviarCommand.NotifyCanExecuteChanged();
        }
    }
}

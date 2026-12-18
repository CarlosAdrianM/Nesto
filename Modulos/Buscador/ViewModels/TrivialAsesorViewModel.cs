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
    /// El trivial de la espera (Carlos 18/12/26, 14:00; «como el dinosaurio de Google sin conexión»): mientras el asesor prepara la
    /// respuesta, UNA afirmación con Sí / No / No lo sé (atajos S / N / ?). Si no es obligatorio, al llegar la respuesta se pliega solo
    /// (sin robar el foco ni taparla) y deja «+2 puntos» si votó; si no votó, se avisa a la API de que se saltó. Si es obligatorio, la
    /// respuesta ya está pero el turno no la enseña hasta votar («No lo sé» siempre vale; un error al votar también la suelta: nadie se
    /// queda bloqueado). Neutro: nunca dice de quién es la afirmación, cuántos han votado ni si es de control.
    /// </summary>
    public class TrivialAsesorViewModel : ObservableObject
    {
        public const string TEXTO_TITULO = "Mientras preparo la respuesta, ¿jugamos al trivial?";
        public const string TEXTO_OBLIGATORIO = "Su respuesta está lista. Antes, una rápida:";

        private readonly IServicioAsesor _servicio;
        private readonly EstadoAsesor _estado;
        private bool _votando;
        private string _miVoto;
        private bool _plegado;
        private bool _saltado;
        private bool _respuestaLista;
        private string _textoHecho;
        private string _puntosAnimados;

        public TrivialAsesorViewModel(TrivialAsesorModel modelo, IServicioAsesor servicio, EstadoAsesor estado, Action<string> verFicha = null)
        {
            Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _estado = estado;

            // Carlos 18/12/26: como en la carta «Validar», cada producto que nombra la afirmación abre su ficha en otra pestaña. Abrirla
            // no cuenta como saltar ni cambia nada del trivial: si entretanto llega la respuesta, se comporta como siempre.
            List<ProductoCriterioModel> productos = (modelo.Productos ?? new List<ProductoCriterioModel>()).Where(p => p != null).ToList();
            RecomendarEnlaces = productos.Where(p => !ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(p => new ProductoEnlaceViewModel(ReglasGestionAsesor.TextoProducto(p), p.Producto, verFicha)).Where(e => e.Texto.Length > 0).ToList();
            EvitarEnlaces = productos.Where(p => ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(p => new ProductoEnlaceViewModel(ReglasGestionAsesor.TextoProducto(p), p.Producto, verFicha)).Where(e => e.Texto.Length > 0).ToList();

            VotarSiCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.SI), () => PuedeVotar);
            VotarNoCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.NO), () => PuedeVotar);
            VotarNoSeCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.NO_SE), () => PuedeVotar);
        }

        public TrivialAsesorModel Modelo { get; }

        public string Afirmacion => Modelo.Afirmacion?.Trim() ?? string.Empty;

        public bool Obligatorio => Modelo.Obligatorio;

        /// <summary>Los productos que la afirmación recomienda / evita, con el enlace a su ficha (vacío sin productos).</summary>
        public IReadOnlyList<ProductoEnlaceViewModel> RecomendarEnlaces { get; }
        public IReadOnlyList<ProductoEnlaceViewModel> EvitarEnlaces { get; }
        public bool HayRecomendar => RecomendarEnlaces.Count > 0;
        public bool HayEvitar => EvitarEnlaces.Count > 0;

        /// <summary>«Mientras preparo la respuesta…» o, si es obligatorio y la respuesta ya está, «Su respuesta está lista…».</summary>
        public string Titulo => Obligatorio && _respuestaLista ? TEXTO_OBLIGATORIO : TEXTO_TITULO;

        public string TextoPregunta => ReglasGestionAsesor.TEXTO_PREGUNTA_VALIDAR;

        /// <summary>La animación de «preparando» solo mientras no ha llegado la respuesta.</summary>
        public bool Preparando => !_respuestaLista;

        /// <summary>La respuesta ha llegado (y está retenida si es obligatorio).</summary>
        public bool RespuestaLista
        {
            get => _respuestaLista;
            set
            {
                if (SetProperty(ref _respuestaLista, value))
                {
                    OnPropertyChanged(nameof(Titulo));
                    OnPropertyChanged(nameof(Preparando));
                }
            }
        }

        public bool Votando
        {
            get => _votando;
            private set
            {
                if (SetProperty(ref _votando, value))
                {
                    Notificar();
                }
            }
        }

        public string MiVoto
        {
            get => _miVoto;
            private set
            {
                if (SetProperty(ref _miVoto, value))
                {
                    OnPropertyChanged(nameof(HaVotado));
                    OnPropertyChanged(nameof(VotoSi));
                    OnPropertyChanged(nameof(VotoNo));
                    OnPropertyChanged(nameof(VotoNoSe));
                    Notificar();
                }
            }
        }

        public bool HaVotado => _miVoto != null;
        public bool VotoSi => _miVoto == VotosValidacion.SI;
        public bool VotoNo => _miVoto == VotosValidacion.NO;
        public bool VotoNoSe => _miVoto == VotosValidacion.NO_SE;

        /// <summary>Plegado: ya solo queda (si votó) la línea de los puntos.</summary>
        public bool Plegado
        {
            get => _plegado;
            private set
            {
                if (SetProperty(ref _plegado, value))
                {
                    OnPropertyChanged(nameof(Abierto));
                    OnPropertyChanged(nameof(HayLineaPlegada));
                    Notificar();
                }
            }
        }

        public bool Abierto => !_plegado;

        /// <summary>«¡Gracias! +2 puntos» tras votar.</summary>
        public string TextoHecho
        {
            get => _textoHecho;
            private set
            {
                if (SetProperty(ref _textoHecho, value))
                {
                    OnPropertyChanged(nameof(HayLineaPlegada));
                }
            }
        }

        /// <summary>Plegado y con algo que decir (votó).</summary>
        public bool HayLineaPlegada => _plegado && !string.IsNullOrWhiteSpace(_textoHecho);

        public string PuntosAnimados
        {
            get => _puntosAnimados;
            private set => SetProperty(ref _puntosAnimados, value);
        }

        public bool PuedeVotar => !_votando && !HaVotado && !_plegado;

        public IAsyncRelayCommand VotarSiCommand { get; }
        public IAsyncRelayCommand VotarNoCommand { get; }
        public IAsyncRelayCommand VotarNoSeCommand { get; }

        /// <summary>Ha votado (o ha fallado el voto): el turno suelta la respuesta retenida.</summary>
        public event EventHandler Contestado;

        /// <summary>Atajos de teclado: «s», «n» o «?». Devuelve si lo ha usado.</summary>
        public bool Atajo(string tecla)
        {
            if (!PuedeVotar || string.IsNullOrEmpty(tecla))
            {
                return false;
            }
            string voto = tecla.Trim().ToLowerInvariant() switch
            {
                "s" => VotosValidacion.SI,
                "n" => VotosValidacion.NO,
                "?" => VotosValidacion.NO_SE,
                _ => null
            };
            if (voto == null)
            {
                return false;
            }
            _ = VotarAsync(voto);
            return true;
        }

        /// <summary>Vota. Nunca lanza; un error no bloquea (suelta la respuesta igual).</summary>
        public async Task VotarAsync(string voto)
        {
            if (!PuedeVotar)
            {
                return;
            }
            Votando = true;
            try
            {
                RespuestaVotoModel respuesta = await _servicio.Votar(Modelo.Id,
                    new VotoValidacionModel { Voto = voto, Origen = VotoValidacionModel.ORIGEN_TRIVIAL });
                MiVoto = voto;
                int ganados = respuesta?.Puntos?.Ganados ?? 0;
                if (respuesta?.Puntos != null)
                {
                    _estado?.ActualizarTotal(respuesta.Puntos.Total);
                }
                PuntosAnimados = ReglasPantallaAsesor.TextoGanados(ganados);
                TextoHecho = ganados > 0 ? $"Trivial: ¡gracias! +{ReglasPantallaAsesor.TextoPuntos(ganados)}" : "Trivial: ¡gracias!";
            }
            catch (Exception)
            {
                // Si no se ha podido guardar, no se insiste: la respuesta se enseña igual
                MiVoto = voto;
                TextoHecho = "Trivial: no se ha podido guardar su voto.";
            }
            finally
            {
                Votando = false;
            }
            if (_respuestaLista)
            {
                Plegar();
            }
            Contestado?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Llega la respuesta (no obligatorio): se pliega; si no votó, cuenta como saltado.</summary>
        public void AlLlegarRespuesta()
        {
            RespuestaLista = true;
            if (!HaVotado && !_votando && !_saltado)
            {
                _saltado = true;
                _ = _servicio.SaltarTrivial(Modelo.Id);
            }
            if (!_votando)
            {
                Plegar();
            }
        }

        private void Plegar() => Plegado = true;

        private void Notificar()
        {
            OnPropertyChanged(nameof(PuedeVotar));
            VotarSiCommand.NotifyCanExecuteChanged();
            VotarNoCommand.NotifyCanExecuteChanged();
            VotarNoSeCommand.NotifyCanExecuteChanged();
        }
    }
}

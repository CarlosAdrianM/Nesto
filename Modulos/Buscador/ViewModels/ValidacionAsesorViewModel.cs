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
    /// La carta «Validar una propuesta» (CAMBIO DE CARLOS 18/12/26): una mejora a una respuesta del asesor que los jugadores votan (Sí /
    /// No / No lo sé, motivo opcional). Con votos suficientes se acepta o se rechaza SOLA (la regla está en la API). Enseña la afirmación
    /// en claro; la pregunta original y lo que respondió el asesor, solo plegados en «Ver de dónde sale» (incidencia 1757). NEUTRA Y ANÓNIMA (Carlos 13:45): «¿Está de acuerdo con esta
    /// afirmación?», sin decir de quién es, ni cuántos han votado, ni qué.
    /// </summary>
    public class ValidacionAsesorViewModel : ObservableObject
    {
        private readonly IServicioAsesor _servicio;
        private readonly EstadoAsesor _estado;
        private string _motivo;
        private bool _votando;
        private string _miVoto;
        private string _textoResultado;
        private string _error;
        private string _puntosAnimados;
        private bool _decidida;
        private bool _contextoAbierto;

        public ValidacionAsesorViewModel(ValidacionAsesorModel modelo, IServicioAsesor servicio, EstadoAsesor estado, Action<string> verFicha = null)
        {
            Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _estado = estado;
            CriterioCartaModel propuesta = modelo.Criterio ?? new CriterioCartaModel();
            List<ProductoCriterioDetalleModel> productos = propuesta.Productos ?? new List<ProductoCriterioDetalleModel>();
            Recomendar = productos.Where(p => p != null && !ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(ReglasGestionAsesor.TextoProducto).Where(t => t.Length > 0).ToList();
            Evitar = productos.Where(p => p != null && ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(ReglasGestionAsesor.TextoProducto).Where(t => t.Length > 0).ToList();
            RespuestaAsesor = (modelo.Respuesta?.Opciones ?? new List<ProductoAsesorModel>()).Where(o => o != null)
                .Select(o => string.IsNullOrWhiteSpace(o.Nombre) ? "Ref. " + o.Producto?.Trim() : $"{o.Nombre.Trim()} (Ref. {o.Producto?.Trim()})")
                .ToList();

            // Carlos 18/12/26: por el nombre solo muchas veces no se sabe qué producto es. Cada producto de la carta abre su ficha
            // (foto, familia, tamaño, precio) en otra pestaña; al cerrarla se vuelve a la carta tal como estaba.
            RecomendarEnlaces = productos.Where(p => p != null && !ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(p => new ProductoEnlaceViewModel(ReglasGestionAsesor.TextoProducto(p), p.Producto, verFicha)).Where(e => e.Texto.Length > 0).ToList();
            EvitarEnlaces = productos.Where(p => p != null && ReglasGestionAsesor.EsEvitar(p.Sentido))
                .Select(p => new ProductoEnlaceViewModel(ReglasGestionAsesor.TextoProducto(p), p.Producto, verFicha)).Where(e => e.Texto.Length > 0).ToList();
            RespuestaEnlaces = (modelo.Respuesta?.Opciones ?? new List<ProductoAsesorModel>()).Where(o => o != null)
                .Select(o => new ProductoEnlaceViewModel(
                    string.IsNullOrWhiteSpace(o.Nombre) ? "Ref. " + o.Producto?.Trim() : $"{o.Nombre.Trim()} (Ref. {o.Producto?.Trim()})", o.Producto, verFicha))
                .ToList();

            VotarSiCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.SI), () => PuedeVotar);
            VotarNoCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.NO), () => PuedeVotar);
            VotarNoSeCommand = new AsyncRelayCommand(() => VotarAsync(VotosValidacion.NO_SE), () => PuedeVotar);
        }

        public ValidacionAsesorModel Modelo { get; }

        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;

        /// <summary>Lo anterior de la charla si la pregunta era una continuación.</summary>
        public string Antes => Modelo.Antes?.Trim() ?? string.Empty;

        /// <summary>La cabecera del recuadro de la frase: siempre la misma, neutra (no se usa el texto de la API).</summary>
        public string TextoCabecera => ReglasGestionAsesor.TEXTO_CABECERA_FRASE_VALIDAR;

        /// <summary>Bajo la frase: para qué sirve aprobarla.</summary>
        public string TextoNorma => ReglasGestionAsesor.TEXTO_NORMA_VALIDAR;

        /// <summary>«¿Está de acuerdo con esta afirmación?», encima de los botones.</summary>
        public string TextoPreguntaAcuerdo => ReglasGestionAsesor.TEXTO_ACUERDO_VALIDAR;

        // Carlos 22/12/26 (incidencia 1757): la pregunta original y la respuesta del asesor, plegadas detrás de «Ver de dónde sale».
        public string TextoVerDeDondeSale => ReglasGestionAsesor.TEXTO_VER_DE_DONDE_SALE;
        public string TextoContextoNoSeVota => ReglasGestionAsesor.TEXTO_CONTEXTO_NO_SE_VOTA;

        /// <summary>Hay algo que enseñar en «Ver de dónde sale» (si no, el desplegable no sale).</summary>
        public bool HayContexto => Pregunta.Length > 0 || Antes.Length > 0 || HayRespuestaPorProductos
            || !string.IsNullOrWhiteSpace(Modelo.Respuesta?.Respuesta) || AvisoAsesor.Length > 0;

        /// <summary>El desplegable «Ver de dónde sale», abierto o no. Cada carta nace plegada (una carta nueva es un view model nuevo).</summary>
        public bool ContextoAbierto
        {
            get => _contextoAbierto;
            set => SetProperty(ref _contextoAbierto, value && HayContexto);
        }

        /// <summary>Lo que respondió el asesor, producto a producto.</summary>
        public IReadOnlyList<string> RespuestaAsesor { get; }

        public bool HayRespuestaPorProductos => RespuestaAsesor.Count > 0;

        /// <summary>Sin productos: el resumen o la respuesta a la duda.</summary>
        public string RespuestaTexto => !string.IsNullOrWhiteSpace(Modelo.Respuesta?.Respuesta) ? Modelo.Respuesta.Respuesta.Trim()
            : HayRespuestaPorProductos ? string.Empty : "(El asesor no dio ningún producto.)";

        /// <summary>El aviso que dio el asesor, si lo dio.</summary>
        public string AvisoAsesor => Modelo.Respuesta?.Aviso?.Trim() ?? string.Empty;

        /// <summary>La propuesta en claro.</summary>
        public string TextoPropuesta => Modelo.Criterio?.Texto?.Trim() ?? string.Empty;

        /// <summary>El aviso que redactó el modelo con la propuesta, si lo hay.</summary>
        public string AvisoPropuesta => Modelo.Criterio?.Aviso?.Trim() ?? string.Empty;

        public IReadOnlyList<string> Recomendar { get; }
        public IReadOnlyList<string> Evitar { get; }
        /// <summary>Los mismos productos, con el enlace a su ficha (lo que pinta la vista).</summary>
        public IReadOnlyList<ProductoEnlaceViewModel> RecomendarEnlaces { get; }
        public IReadOnlyList<ProductoEnlaceViewModel> EvitarEnlaces { get; }
        public IReadOnlyList<ProductoEnlaceViewModel> RespuestaEnlaces { get; }
        public bool HayRecomendar => Recomendar.Count > 0;
        public bool HayEvitar => Evitar.Count > 0;


        public string TextoPuntosPosibles => Modelo.PuntosPosibles > 0 ? $"Hasta {ReglasPantallaAsesor.TextoPuntos(Modelo.PuntosPosibles)} si vota Sí o No" : string.Empty;

        /// <summary>Por qué vota así (opcional).</summary>
        public string Motivo
        {
            get => _motivo;
            set => SetProperty(ref _motivo, value);
        }

        public bool Votando
        {
            get => _votando;
            private set
            {
                if (SetProperty(ref _votando, value))
                {
                    NotificarComandos();
                }
            }
        }

        /// <summary>Su voto («Si», «No», «NoSe»); se puede cambiar mientras siga en votación (la carta solo trae las que no ha votado).</summary>
        public string MiVoto
        {
            get => _miVoto;
            private set
            {
                if (SetProperty(ref _miVoto, value))
                {
                    OnPropertyChanged(nameof(VotoSi));
                    OnPropertyChanged(nameof(VotoNo));
                    OnPropertyChanged(nameof(VotoNoSe));
                    OnPropertyChanged(nameof(HaVotado));
                }
            }
        }

        public bool VotoSi => MiVoto == VotosValidacion.SI;
        public bool VotoNo => MiVoto == VotosValidacion.NO;
        public bool VotoNoSe => MiVoto == VotosValidacion.NO_SE;
        public bool HaVotado => MiVoto != null;

        /// <summary>Ya se ha decidido (con su voto o el de otro): no se puede votar más.</summary>
        public bool Decidida
        {
            get => _decidida;
            private set
            {
                if (SetProperty(ref _decidida, value))
                {
                    NotificarComandos();
                }
            }
        }

        public bool PuedeVotar => !_votando && !_decidida;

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

        /// <summary>«+2» junto a los botones.</summary>
        public string PuntosAnimados
        {
            get => _puntosAnimados;
            private set => SetProperty(ref _puntosAnimados, value);
        }

        public IAsyncRelayCommand VotarSiCommand { get; }
        public IAsyncRelayCommand VotarNoCommand { get; }
        public IAsyncRelayCommand VotarNoSeCommand { get; }

        /// <summary>Vota. Nunca lanza: un error se queda en la carta y se puede volver a votar.</summary>
        public async Task VotarAsync(string voto)
        {
            if (!PuedeVotar)
            {
                return;
            }
            Votando = true;
            Error = null;
            try
            {
                RespuestaVotoModel respuesta = await _servicio.Votar(Modelo.Propuesta, ReglasGestionAsesor.ConstruirVoto(voto, Motivo));
                MiVoto = voto;
                TextoResultado = ReglasGestionAsesor.TextoTrasVotar(respuesta);
                if (respuesta != null)
                {
                    Decidida = respuesta.Estado == EstadosPropuesta.ACEPTADA || respuesta.Estado == EstadosPropuesta.RECHAZADA;
                    if (respuesta.Puntos != null)
                    {
                        _estado?.ActualizarTotal(respuesta.Puntos.Total);
                        PuntosAnimados = ReglasPantallaAsesor.TextoGanados(respuesta.Puntos.Ganados);
                    }
                }
            }
            catch (AsesorApiException ex)
            {
                Error = ReglasGestionAsesor.MensajeError(ex);
                if (ex.Codigo == AsesorApiException.CODIGO_PROPUESTA_DECIDIDA || ex.Codigo == AsesorApiException.CODIGO_PROPUESTA_SIN_REDACTAR
                    || ex.Estado == 404)
                {
                    Decidida = true; // ya decidida o retirada: se pasa a otra
                }
            }
            finally
            {
                Votando = false;
            }
        }

        private void NotificarComandos()
        {
            OnPropertyChanged(nameof(PuedeVotar));
            VotarSiCommand.NotifyCanExecuteChanged();
            VotarNoCommand.NotifyCanExecuteChanged();
            VotarNoSeCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Carlos 18/12/26: un producto nombrado en una carta, que abre su ficha al pulsarlo.</summary>
    public class ProductoEnlaceViewModel
    {
        public ProductoEnlaceViewModel(string texto, string producto, Action<string> verFicha)
        {
            Texto = texto?.Trim() ?? string.Empty;
            Producto = producto?.Trim() ?? string.Empty;
            VerFichaCommand = new RelayCommand(() => verFicha?.Invoke(Producto), () => verFicha != null && Producto.Length > 0);
        }

        public string Texto { get; }
        public string Producto { get; }
        public System.Windows.Input.ICommand VerFichaCommand { get; }
        public override string ToString() => Texto;
    }
}

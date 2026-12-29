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
    /// <summary>Una de las dos versiones de la duda, lista para pintar.</summary>
    public class VersionDudaViewModel
    {
        public VersionDudaViewModel(CriterioDudaModel criterio, string cabecera)
        {
            CriterioDudaModel c = criterio ?? new CriterioDudaModel();
            Cabecera = cabecera;
            EsEvitar = ReglasGestionAsesor.EsEvitar(c.Sentido);
            Sentido = ReglasDudaTecnica.TextoSentido(c.Sentido);
            Que = Limpio(c.Que);
            Porque = Limpio(c.Porque);
            Condiciones = Limpio(c.Condiciones);
            Seguridad = Limpio(c.Seguridad);
            Cita = Limpio(c.Cita);
            Fuente = Limpio(c.Fuente);
            Para = string.Join(" · ", new[] { ReglasDudaTecnica.Lista(c.Necesidades), ReglasDudaTecnica.Lista(c.Zonas) }.Where(t => t.Length > 0));
            Producto = string.Join(" · ", new[] { Limpio(c.Marca), Limpio(c.Referencia).Length > 0 ? "Ref. " + Limpio(c.Referencia) : string.Empty }.Where(t => t.Length > 0));
        }

        private static string Limpio(string texto) => texto?.Trim() ?? string.Empty;

        /// <summary>«PRIMERA», «SEGUNDA» o «CRITERIO».</summary>
        public string Cabecera { get; }
        public bool EsEvitar { get; }
        public string Sentido { get; }
        public string Que { get; }
        public string Porque { get; }
        public string Condiciones { get; }
        public string Seguridad { get; }
        public string Cita { get; }
        public string Fuente { get; }
        /// <summary>Para qué necesidades y zonas.</summary>
        public string Para { get; }
        public string Producto { get; }
    }

    /// <summary>
    /// La carta «Duda técnica» (Carlos 29/12/26): dos criterios del asesor que se contradicen y solo ven las formadoras. No se parece a la
    /// de validar a propósito: lo que conteste puede anular un criterio. «Ninguna de las dos» y «No es una contradicción» piden antes la
    /// explicación, en la propia carta.
    /// </summary>
    public class DudaTecnicaViewModel : ObservableObject
    {
        private readonly IServicioAsesor _servicio;
        private readonly EstadoAsesor _estado;
        private string _explicacion;
        private string _elegida;
        private bool _enviando;
        private bool _contestada;
        private string _textoResultado;
        private string _error;
        private string _puntosAnimados;

        public DudaTecnicaViewModel(DudaTecnicaModel modelo, IServicioAsesor servicio, EstadoAsesor estado)
        {
            Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _estado = estado;
            DosCriterios = modelo.CriterioB != null;
            Primera = new VersionDudaViewModel(modelo.CriterioA, DosCriterios ? "PRIMERA" : "CRITERIO");
            Segunda = DosCriterios ? new VersionDudaViewModel(modelo.CriterioB, "SEGUNDA") : null;
            RespuestasAnteriores = (modelo.Respuestas ?? new List<RespuestaDadaDudaModel>()).Where(r => r != null)
                .Select(r => $"{r.Usuario?.Trim()}: {ReglasDudaTecnica.TextoRespuesta(r.Respuesta, DosCriterios)}"
                    + (string.IsNullOrWhiteSpace(r.Explicacion) ? "." : $". «{r.Explicacion.Trim()}»")).ToList();

            ValePrimeraCommand = new AsyncRelayCommand(() => ElegirAsync(RespuestasDuda.VALE_A), () => PuedeContestar);
            ValeSegundaCommand = new AsyncRelayCommand(() => ElegirAsync(RespuestasDuda.VALE_B), () => PuedeContestar && DosCriterios);
            NingunaCommand = new AsyncRelayCommand(() => ElegirAsync(RespuestasDuda.NINGUNA), () => PuedeContestar);
            NoEsContradiccionCommand = new AsyncRelayCommand(() => ElegirAsync(RespuestasDuda.NO_ES_CONTRADICCION), () => PuedeContestar);
            EnviarCommand = new AsyncRelayCommand(() => EnviarAsync(Elegida), () => PuedeEnviar);
        }

        public DudaTecnicaModel Modelo { get; }
        public bool DosCriterios { get; }
        public VersionDudaViewModel Primera { get; }
        /// <summary>Null si la duda es sobre un solo criterio.</summary>
        public VersionDudaViewModel Segunda { get; }
        /// <summary>Lo que han contestado las demás: solo le llega a quien decide.</summary>
        public IReadOnlyList<string> RespuestasAnteriores { get; }
        public bool HayRespuestasAnteriores => RespuestasAnteriores.Count > 0;

        public string TextoAviso => ReglasDudaTecnica.TEXTO_AVISO;
        public string TextoDecide => Modelo.Decide ? ReglasDudaTecnica.TEXTO_DECIDE : string.Empty;
        public string Pregunta => Modelo.Pregunta?.Trim() ?? string.Empty;
        public string TextoPuntosPosibles => Modelo.PuntosPosibles > 0 ? $"Hasta {ReglasPantallaAsesor.TextoPuntos(Modelo.PuntosPosibles)} por resolverla" : string.Empty;

        public string TextoValePrimera => ReglasDudaTecnica.TextoRespuesta(RespuestasDuda.VALE_A, DosCriterios);
        public string TextoValeSegunda => ReglasDudaTecnica.TextoRespuesta(RespuestasDuda.VALE_B, DosCriterios);
        public string TextoNinguna => ReglasDudaTecnica.TextoRespuesta(RespuestasDuda.NINGUNA, DosCriterios);
        public string TextoNoEsContradiccion => ReglasDudaTecnica.TextoRespuesta(RespuestasDuda.NO_ES_CONTRADICCION, DosCriterios);

        public string Explicacion
        {
            get => _explicacion;
            set
            {
                if (SetProperty(ref _explicacion, value))
                {
                    NotificarComandos();
                }
            }
        }

        /// <summary>La respuesta elegida que espera su explicación (o la ya enviada).</summary>
        public string Elegida
        {
            get => _elegida;
            private set
            {
                if (SetProperty(ref _elegida, value))
                {
                    OnPropertyChanged(nameof(PideExplicacion));
                    OnPropertyChanged(nameof(AyudaExplicacion));
                    OnPropertyChanged(nameof(TextoEnviar));
                    OnPropertyChanged(nameof(EligioNinguna));
                    OnPropertyChanged(nameof(EligioNoEsContradiccion));
                    NotificarComandos();
                }
            }
        }

        public bool EligioNinguna => Elegida == RespuestasDuda.NINGUNA;
        public bool EligioNoEsContradiccion => Elegida == RespuestasDuda.NO_ES_CONTRADICCION;

        /// <summary>Ha elegido una de las dos respuestas que exigen explicación y falta enviarla.</summary>
        public bool PideExplicacion => ReglasDudaTecnica.ExigeExplicacion(Elegida) && !Contestada;

        public string AyudaExplicacion => ReglasDudaTecnica.AyudaExplicacion(Elegida);
        public string TextoEnviar => "Enviar: " + ReglasDudaTecnica.TextoRespuesta(Elegida, DosCriterios);

        public bool Enviando
        {
            get => _enviando;
            private set
            {
                if (SetProperty(ref _enviando, value))
                {
                    NotificarComandos();
                }
            }
        }

        /// <summary>Ya no se puede contestar: la ha contestado o ya no está.</summary>
        public bool Contestada
        {
            get => _contestada;
            private set
            {
                if (SetProperty(ref _contestada, value))
                {
                    OnPropertyChanged(nameof(PideExplicacion));
                    NotificarComandos();
                }
            }
        }

        public bool PuedeContestar => !_enviando && !_contestada;
        public bool PuedeEnviar => PideExplicacion && !_enviando && !string.IsNullOrWhiteSpace(_explicacion);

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

        public IAsyncRelayCommand ValePrimeraCommand { get; }
        public IAsyncRelayCommand ValeSegundaCommand { get; }
        public IAsyncRelayCommand NingunaCommand { get; }
        public IAsyncRelayCommand NoEsContradiccionCommand { get; }
        /// <summary>Envía «Ninguna de las dos» o «No es una contradicción» con su explicación.</summary>
        public IAsyncRelayCommand EnviarCommand { get; }

        /// <summary>Pulsa una respuesta: las que exigen explicación abren la caja y esperan a «Enviar»; las otras se mandan.</summary>
        public Task ElegirAsync(string respuesta)
        {
            if (!PuedeContestar)
            {
                return Task.CompletedTask;
            }
            Error = null;
            Elegida = respuesta;
            return ReglasDudaTecnica.ExigeExplicacion(respuesta) ? Task.CompletedTask : EnviarAsync(respuesta);
        }

        /// <summary>Contesta. Nunca lanza: un error se queda en la carta y se puede volver a intentar.</summary>
        public async Task EnviarAsync(string respuesta)
        {
            if (!PuedeContestar || string.IsNullOrEmpty(respuesta))
            {
                return;
            }
            string explicacion = string.IsNullOrWhiteSpace(Explicacion) ? null : Explicacion.Trim();
            if (explicacion == null && ReglasDudaTecnica.ExigeExplicacion(respuesta))
            {
                Error = ReglasDudaTecnica.TEXTO_FALTA_EXPLICACION;
                return;
            }
            Enviando = true;
            Error = null;
            try
            {
                ResultadoRespuestaDudaModel r = await _servicio.ContestarDuda(Modelo.Id, new PeticionRespuestaDudaModel { Respuesta = respuesta, Explicacion = explicacion });
                TextoResultado = ReglasDudaTecnica.TextoTrasContestar(r);
                Contestada = true;
                if (r?.Puntos != null)
                {
                    _estado?.ActualizarTotal(r.Puntos.Total);
                    PuntosAnimados = ReglasPantallaAsesor.TextoGanados(r.Puntos.Ganados);
                }
            }
            catch (AsesorApiException ex)
            {
                Error = ex.Codigo == AsesorApiException.CODIGO_DUDAS_SIN_TABLAS ? ReglasDudaTecnica.TEXTO_NO_DISPONIBLE : ex.Message;
                if (ex.Codigo == AsesorApiException.CODIGO_DUDA_YA_CONTESTADA || ex.Estado == 404)
                {
                    Contestada = true; // se pasa a otra
                }
            }
            finally
            {
                Enviando = false;
            }
        }

        private void NotificarComandos()
        {
            OnPropertyChanged(nameof(PuedeContestar));
            OnPropertyChanged(nameof(PuedeEnviar));
            ValePrimeraCommand.NotifyCanExecuteChanged();
            ValeSegundaCommand.NotifyCanExecuteChanged();
            NingunaCommand.NotifyCanExecuteChanged();
            NoEsContradiccionCommand.NotifyCanExecuteChanged();
            EnviarCommand.NotifyCanExecuteChanged();
        }
    }
}

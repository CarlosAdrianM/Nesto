using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Buscador.Models;
using Nesto.Modulos.Buscador.Services;
using System;
using System.Threading.Tasks;

namespace Nesto.Modulos.Buscador.ViewModels
{
    /// <summary>
    /// Asesor · Gestión (Carlos 18/12/26, con el CAMBIO DE LAS 13:20): la SUPERVISIÓN del asesor y su juego, solo para Dirección e
    /// Informática. Las propuestas de criterio se redactan y se aceptan solas por votos de los jugadores; aquí se ve cómo va cada una y
    /// se hace lo excepcional (forzar, corregir el texto, volver a redactar, probar la pregunta otra vez). Además: criterios del juego,
    /// retos y clasificación y puntos. Cabecera con el resumen.
    /// <para>Sin las tablas de gestión (503 BUSCADOR_ASESOR_GESTION_SIN_TABLAS) las pestañas que dependen de ellas lo dicen y no enseñan
    /// botones; los retos y los puntos siguen. Los errores se dicen en la propia pantalla, sin diálogos.</para>
    /// </summary>
    public class GestionAsesorViewModel : ViewModelBasico, IReceptorNavegacion
    {
        public const string TITULO = "Asesor · Gestión";

        public const int PESTANA_PROPUESTAS = 0;
        public const int PESTANA_CRITERIOS = 1;
        public const int PESTANA_RETOS = 2;
        public const int PESTANA_PUNTOS = 3;
        public const int PESTANA_VERIFICACIONES = 4;

        private readonly IServicioGestionAsesor _servicio;
        private ResumenGestionModel _resumen;
        private string _errorResumen;
        private bool _sinTablas;
        private string _sinPermiso;
        private int _pestana;

        public GestionAsesorViewModel(IServicioGestionAsesor servicio, EstadoAsesor estado)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            Estado = estado;
            Titulo = TITULO;
            Propuestas = new PropuestasGestionViewModel(servicio, AnotarError);
            Criterios = new CriteriosJuegoGestionViewModel(servicio, AnotarError);
            Retos = new RetosGestionViewModel(servicio, AnotarError);
            Puntos = new PuntosGestionViewModel(servicio, AnotarError);
            Verificaciones = new VerificacionesGestionViewModel(servicio, AnotarError);
            RecargarCommand = new AsyncRelayCommand(RecargarAsync);
        }

        public EstadoAsesor Estado { get; }

        public PropuestasGestionViewModel Propuestas { get; }
        public CriteriosJuegoGestionViewModel Criterios { get; }
        public RetosGestionViewModel Retos { get; }
        public PuntosGestionViewModel Puntos { get; }
        public VerificacionesGestionViewModel Verificaciones { get; }

        public IAsyncRelayCommand RecargarCommand { get; }

        /// <summary>La pestaña elegida: se carga la primera vez que se abre.</summary>
        public int PestanaSeleccionada
        {
            get => _pestana;
            set
            {
                if (SetProperty(ref _pestana, value))
                {
                    _ = CargarPestanaAsync(value, forzar: false);
                }
            }
        }

        #region Cabecera

        public string TextoActividad => ReglasGestionAsesor.TextoActividad(_resumen);
        public string TextoPropuestas => ReglasGestionAsesor.TextoPropuestas(_resumen);
        public string TextoGasto => ReglasGestionAsesor.TextoGasto(_resumen);
        public bool HayResumen => _resumen != null;

        public string ErrorResumen
        {
            get => _errorResumen;
            private set => SetProperty(ref _errorResumen, value);
        }

        /// <summary>La API no tiene las tablas de gestión: lo que depende de ellas lo dice y no enseña botones.</summary>
        public bool SinTablas
        {
            get => _sinTablas;
            private set
            {
                if (SetProperty(ref _sinTablas, value))
                {
                    OnPropertyChanged(nameof(ConTablas));
                }
            }
        }

        public bool ConTablas => !_sinTablas;

        public string TextoSinTablas => ReglasGestionAsesor.TEXTO_SIN_TABLAS;

        /// <summary>403: quien no es Dirección ni Informática (no debería llegar aquí: no ve el botón).</summary>
        public string SinPermiso
        {
            get => _sinPermiso;
            private set
            {
                if (SetProperty(ref _sinPermiso, value))
                {
                    OnPropertyChanged(nameof(HayPermiso));
                }
            }
        }

        public bool HayPermiso => string.IsNullOrEmpty(_sinPermiso);

        #endregion

        public void AlLlegar(ParametrosNavegacion parametros) => _ = RecargarAsync();

        /// <summary>El resumen y la pestaña abierta (las demás, al abrirlas). Nunca lanza.</summary>
        public async Task RecargarAsync()
        {
            await CargarResumenAsync();
            await CargarPestanaAsync(_pestana, forzar: true);
        }

        public async Task CargarResumenAsync()
        {
            ErrorResumen = null;
            try
            {
                _resumen = await _servicio.Resumen();
            }
            catch (AsesorApiException ex)
            {
                _resumen = null;
                AnotarError(ex);
                ErrorResumen = ex.GestionSinTablas ? null : ReglasGestionAsesor.MensajeError(ex);
            }
            OnPropertyChanged(nameof(TextoActividad));
            OnPropertyChanged(nameof(TextoPropuestas));
            OnPropertyChanged(nameof(TextoGasto));
            OnPropertyChanged(nameof(HayResumen));
        }

        private Task CargarPestanaAsync(int pestana, bool forzar)
        {
            switch (pestana)
            {
                case PESTANA_PROPUESTAS:
                    return forzar || !Propuestas.Cargada ? Propuestas.CargarAsync() : Task.CompletedTask;
                case PESTANA_CRITERIOS:
                    return forzar || !Criterios.Cargada ? Criterios.CargarAsync() : Task.CompletedTask;
                case PESTANA_RETOS:
                    return forzar || !Retos.Cargada ? Retos.CargarAsync() : Task.CompletedTask;
                case PESTANA_PUNTOS:
                    return forzar || !Puntos.Cargada ? Puntos.CargarAsync() : Task.CompletedTask;
                case PESTANA_VERIFICACIONES:
                    return forzar || !Verificaciones.Cargada ? Verificaciones.CargarAsync() : Task.CompletedTask;
                default:
                    return Task.CompletedTask;
            }
        }

        /// <summary>Lo que cualquier pestaña sabe de un error que afecta a toda la pantalla (sin tablas, sin permiso).</summary>
        private void AnotarError(AsesorApiException ex)
        {
            if (ex == null)
            {
                return;
            }
            if (ex.GestionSinTablas)
            {
                SinTablas = true;
            }
            else if (ex.Estado == 403)
            {
                SinPermiso = ReglasGestionAsesor.MensajeError(ex);
            }
        }
    }

    /// <summary>Lo común de las pestañas: cargada, cargando y su error en la propia pestaña.</summary>
    public abstract class PestanaGestionViewModel : ObservableObject
    {
        private readonly Action<AsesorApiException> _anotar;
        private bool _cargando;
        private bool _cargada;
        private string _error;
        private string _resultado;

        protected PestanaGestionViewModel(Action<AsesorApiException> anotar)
        {
            _anotar = anotar;
        }

        public bool Cargando
        {
            get => _cargando;
            protected set => SetProperty(ref _cargando, value);
        }

        public bool Cargada
        {
            get => _cargada;
            protected set => SetProperty(ref _cargada, value);
        }

        /// <summary>El error, en la propia pestaña.</summary>
        public string Error
        {
            get => _error;
            protected set => SetProperty(ref _error, value);
        }

        /// <summary>Lo que ha pasado con la última acción («Hecho: …»).</summary>
        public string Resultado
        {
            get => _resultado;
            protected set => SetProperty(ref _resultado, value);
        }

        public abstract Task CargarAsync();

        /// <summary>Pone el error y avisa a la pantalla. Sin tablas, el texto de la pantalla (no el de la pestaña).</summary>
        protected void Fallo(AsesorApiException ex)
        {
            _anotar?.Invoke(ex);
            Error = ex.GestionSinTablas ? null : ReglasGestionAsesor.MensajeError(ex);
        }
    }
}

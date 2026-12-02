using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Circuito de devoluciones (NestoAPI, Carlos 02/12/26): «Cambiar decisión…» de un envío devuelto o incidentado mientras la caja no ha
    /// llegado. Se elige la decisión nueva (Abonar, Volver a enviar o Sin decidir; la que ya tiene no se puede elegir) y el motivo,
    /// obligatorio (queda en la historia del envío). Devuelve OK con <see cref="PARAMETRO_DECISION"/> (el valor del contrato: «Abonar»,
    /// «Reenviar», «SinDecidir») y <see cref="PARAMETRO_MOTIVO"/>; cualquier otra cosa, Cancel. Los datos del reenvío los pide después
    /// el diálogo de siempre.
    /// </summary>
    public class CambiarDecisionEnvioDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "CambiarDecisionEnvioDialog";
        public const string PARAMETRO_ENVIO = "envio";
        public const string PARAMETRO_DECISION_ACTUAL = "decisionActual";
        public const string PARAMETRO_TEXTO_DECISION_ACTUAL = "textoDecisionActual";
        public const string PARAMETRO_DECISION = "decision";
        public const string PARAMETRO_MOTIVO = "motivo";
        /// <summary>Lo que guarda la API del motivo.</summary>
        public const int LONGITUD_MAXIMA_MOTIVO = 255;

        private string _cabecera;
        private string _decisionActual;
        private string _decisionNueva;
        private string _motivo;

        public CambiarDecisionEnvioDialogViewModel()
        {
            Title = "Cambiar decisión";
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public string Cabecera { get => _cabecera; set => SetProperty(ref _cabecera, value); }

        /// <summary>La que tiene ahora (valor del contrato).</summary>
        public string DecisionActual
        {
            get => _decisionActual;
            private set
            {
                if (SetProperty(ref _decisionActual, value))
                {
                    OnPropertyChanged(nameof(SePuedeAbonar));
                    OnPropertyChanged(nameof(SePuedeReenviar));
                    OnPropertyChanged(nameof(SePuedeDejarSinDecidir));
                }
            }
        }

        public bool SePuedeAbonar => DecisionActual != EnvioDevueltoModel.ABONAR;
        public bool SePuedeReenviar => DecisionActual != EnvioDevueltoModel.REENVIAR;
        public bool SePuedeDejarSinDecidir => !string.IsNullOrWhiteSpace(DecisionActual) && DecisionActual != EnvioDevueltoModel.SIN_DECIDIR;

        /// <summary>La elegida (valor del contrato) o null.</summary>
        public string DecisionNueva
        {
            get => _decisionNueva;
            set
            {
                if (SetProperty(ref _decisionNueva, value))
                {
                    OnPropertyChanged(nameof(EsAbonar));
                    OnPropertyChanged(nameof(EsReenviar));
                    OnPropertyChanged(nameof(EsSinDecidir));
                    Refrescar();
                }
            }
        }

        // Los tres botones de opción
        public bool EsAbonar { get => DecisionNueva == EnvioDevueltoModel.ABONAR; set { if (value) DecisionNueva = EnvioDevueltoModel.ABONAR; } }
        public bool EsReenviar { get => DecisionNueva == EnvioDevueltoModel.REENVIAR; set { if (value) DecisionNueva = EnvioDevueltoModel.REENVIAR; } }
        public bool EsSinDecidir { get => DecisionNueva == EnvioDevueltoModel.SIN_DECIDIR; set { if (value) DecisionNueva = EnvioDevueltoModel.SIN_DECIDIR; } }

        public string Motivo
        {
            get => _motivo;
            set
            {
                if (SetProperty(ref _motivo, value))
                {
                    Refrescar();
                }
            }
        }

        /// <summary>Una decisión distinta de la que tiene y un motivo de 1 a <see cref="LONGITUD_MAXIMA_MOTIVO"/> caracteres.</summary>
        public bool PuedeAceptar => !string.IsNullOrEmpty(DecisionNueva) && DecisionNueva != DecisionActual
            && MotivoObligatorioDialogViewModel.MotivoValido(Motivo, LONGITUD_MAXIMA_MOTIVO);

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Refrescar()
        {
            OnPropertyChanged(nameof(PuedeAceptar));
            AceptarCommand?.NotifyCanExecuteChanged();
        }

        private void Aceptar()
        {
            if (!PuedeAceptar)
            {
                return;
            }
            RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo
            {
                { PARAMETRO_DECISION, DecisionNueva },
                { PARAMETRO_MOTIVO, Motivo.Trim() }
            }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            int envio = parameters.ContainsKey(PARAMETRO_ENVIO) ? parameters.GetValue<int>(PARAMETRO_ENVIO) : 0;
            DecisionActual = parameters.ContainsKey(PARAMETRO_DECISION_ACTUAL) ? parameters.GetValue<string>(PARAMETRO_DECISION_ACTUAL)?.Trim() : null;
            string texto = parameters.ContainsKey(PARAMETRO_TEXTO_DECISION_ACTUAL) ? parameters.GetValue<string>(PARAMETRO_TEXTO_DECISION_ACTUAL) : null;
            Title = $"Cambiar decisión del envío {envio}";
            Cabecera = string.IsNullOrWhiteSpace(texto) ? $"Envío {envio}" : $"Envío {envio}. Ahora: {texto.Trim()}";
            DecisionNueva = null;
            Refrescar();
        }
    }
}

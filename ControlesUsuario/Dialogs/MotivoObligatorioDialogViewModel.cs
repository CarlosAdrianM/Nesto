using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// 02/12/26 (descartar una reposición en preparación): pide el MOTIVO, obligatorio, de algo que no se hace por inercia. Dice qué se
    /// va a hacer (<see cref="Message"/>), el botón de hacerlo (<see cref="TextoAceptar"/>) solo se activa con un motivo de 1 a
    /// <see cref="LongitudMaxima"/> caracteres, y «Cancelar» es el botón por defecto (Esc cancela). Devuelve OK con el motivo (sin
    /// espacios alrededor) en <see cref="PARAMETRO_MOTIVO"/>; cualquier otra cosa, Cancel.
    /// </summary>
    public class MotivoObligatorioDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "MotivoObligatorioDialog";
        public const string PARAMETRO_TITULO = "title";
        public const string PARAMETRO_MENSAJE = "message";
        public const string PARAMETRO_TEXTO_ACEPTAR = "textoAceptar";
        public const string PARAMETRO_LONGITUD_MAXIMA = "longitudMaxima";
        public const string PARAMETRO_MOTIVO = "motivo";
        public const int LONGITUD_MAXIMA_POR_DEFECTO = 500;

        public MotivoObligatorioDialogViewModel()
        {
            Title = "Motivo";
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        private string _message;
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }

        private string _textoAceptar = "Aceptar";
        public string TextoAceptar
        {
            get => _textoAceptar;
            set => SetProperty(ref _textoAceptar, value);
        }

        private int _longitudMaxima = LONGITUD_MAXIMA_POR_DEFECTO;
        public int LongitudMaxima
        {
            get => _longitudMaxima;
            set
            {
                if (SetProperty(ref _longitudMaxima, value))
                {
                    Refrescar();
                }
            }
        }

        public string TextoMotivo => $"Motivo (obligatorio, hasta {LongitudMaxima} caracteres):";

        private string _motivo;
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

        /// <summary>PURA. Hay motivo (sin contar los espacios) y no pasa del máximo.</summary>
        public static bool MotivoValido(string motivo, int longitudMaxima)
        {
            string limpio = motivo?.Trim();
            return !string.IsNullOrEmpty(limpio) && limpio.Length <= longitudMaxima;
        }

        public bool PuedeAceptar => MotivoValido(Motivo, LongitudMaxima);

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Refrescar()
        {
            OnPropertyChanged(nameof(PuedeAceptar));
            OnPropertyChanged(nameof(TextoMotivo));
            AceptarCommand?.NotifyCanExecuteChanged();
        }

        private void Aceptar()
        {
            if (!PuedeAceptar)
            {
                return;
            }
            RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { PARAMETRO_MOTIVO, Motivo.Trim() } }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            if (parameters.TryGetValue(PARAMETRO_TITULO, out string titulo) && !string.IsNullOrWhiteSpace(titulo))
            {
                Title = titulo;
            }
            if (parameters.TryGetValue(PARAMETRO_MENSAJE, out string mensaje))
            {
                Message = mensaje;
            }
            if (parameters.TryGetValue(PARAMETRO_TEXTO_ACEPTAR, out string textoAceptar) && !string.IsNullOrWhiteSpace(textoAceptar))
            {
                TextoAceptar = textoAceptar;
            }
            if (parameters.TryGetValue(PARAMETRO_LONGITUD_MAXIMA, out int longitud) && longitud > 0)
            {
                LongitudMaxima = longitud;
            }
            Refrescar();
        }
    }
}

using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// 02/12/26 (Carlos, descartar una reposición a medio preparar: «que lo confirmen bien, que no se borre sin querer»): una confirmación
    /// difícil de aceptar por inercia. Para activar el botón de hacerlo (<see cref="TextoAceptar"/>) hay que MARCAR la casilla
    /// (<see cref="TextoCasilla"/>). «Cancelar» es el botón por defecto: Intro y Esc cancelan. Devuelve OK solo con la casilla marcada.
    /// </summary>
    public class ConfirmacionCasillaDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "ConfirmacionCasillaDialog";
        public const string PARAMETRO_TITULO = "title";
        public const string PARAMETRO_MENSAJE = "message";
        public const string PARAMETRO_TEXTO_CASILLA = "textoCasilla";
        public const string PARAMETRO_TEXTO_ACEPTAR = "textoAceptar";

        public ConfirmacionCasillaDialogViewModel()
        {
            Title = "Confirmar";
            AceptarCommand = new RelayCommand(Aceptar, () => Confirmado);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        private string _message;
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }

        private string _textoCasilla = "Sí, lo confirmo";
        public string TextoCasilla
        {
            get => _textoCasilla;
            set => SetProperty(ref _textoCasilla, value);
        }

        private string _textoAceptar = "Aceptar";
        public string TextoAceptar
        {
            get => _textoAceptar;
            set => SetProperty(ref _textoAceptar, value);
        }

        private bool _confirmado;
        /// <summary>La casilla. Empieza siempre sin marcar.</summary>
        public bool Confirmado
        {
            get => _confirmado;
            set
            {
                if (SetProperty(ref _confirmado, value))
                {
                    AceptarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Aceptar()
        {
            if (!Confirmado)
            {
                return;
            }
            RaiseRequestClose(ResultadoBoton.OK);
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
            if (parameters.TryGetValue(PARAMETRO_TEXTO_CASILLA, out string casilla) && !string.IsNullOrWhiteSpace(casilla))
            {
                TextoCasilla = casilla;
            }
            if (parameters.TryGetValue(PARAMETRO_TEXTO_ACEPTAR, out string textoAceptar) && !string.IsNullOrWhiteSpace(textoAceptar))
            {
                TextoAceptar = textoAceptar;
            }
            Confirmado = false;
        }
    }
}

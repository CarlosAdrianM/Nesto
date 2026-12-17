using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): «Ha aparecido…». Tres opciones en lenguaje claro y el motivo
    /// (obligatorio). Devuelve OK con <see cref="PARAMETRO_QUE"/> (el valor del contrato: <see cref="QueHaAparecido"/>) y
    /// <see cref="PARAMETRO_MOTIVO"/>; cualquier otra cosa, Cancel.
    /// </summary>
    public class AparecidoEnvioPerdidoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "AparecidoEnvioPerdidoDialog";
        public const string PARAMETRO_DESCRIPCION = "descripcion";
        public const string PARAMETRO_NOTA_REPOSICION = "notaReposicion";
        public const string PARAMETRO_QUE = "que";
        public const string PARAMETRO_MOTIVO = "motivo";
        public const int LONGITUD_MAXIMA_MOTIVO = 255;

        public const string TEXTO_ANTES_DE_REPONER = "Aún no se había mandado la reposición";
        public const string TEXTO_HA_VUELTO = "La caja ha vuelto al almacén";
        public const string TEXTO_ENTREGADO = "El cliente tiene las dos";

        private string _cabecera;
        private string _que;
        private string _motivo;

        public AparecidoEnvioPerdidoDialogViewModel()
        {
            Title = GestorEnviosPerdidos.TITULO_APARECIDO;
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public string Cabecera { get => _cabecera; set => SetProperty(ref _cabecera, value); }

        public string TextoAntesDeReponer => TEXTO_ANTES_DE_REPONER;
        public string TextoHaVuelto => TEXTO_HA_VUELTO;
        public string TextoEntregado => TEXTO_ENTREGADO;

        public string AyudaAntesDeReponer => QueSeHara(QueHaAparecido.ANTES_DE_REPONER);
        public string AyudaHaVuelto => QueSeHara(QueHaAparecido.HA_VUELTO);
        public string AyudaEntregado => QueSeHara(QueHaAparecido.ENTREGADO);

        /// <summary>PURA. Lo que se hará con cada opción, en claro (si la API no lo dice en el ensayo).</summary>
        public static string QueSeHara(string que)
        {
            switch (que)
            {
                case QueHaAparecido.ANTES_DE_REPONER:
                    return "Se anula la nota de reposición, se libera el recibo del cliente y se deshace el coste.";
                case QueHaAparecido.HA_VUELTO:
                    return "Entra en el stock lo que ha vuelto y se deshace su coste. Al cliente no se le toca nada.";
                case QueHaAparecido.ENTREGADO:
                    return "Solo se apunta y se avisa al vendedor y a Administración de que el cliente tiene las dos.";
                default:
                    return string.Empty;
            }
        }

        public string Que
        {
            get => _que;
            set
            {
                if (SetProperty(ref _que, value))
                {
                    OnPropertyChanged(nameof(EsAntesDeReponer));
                    OnPropertyChanged(nameof(EsHaVuelto));
                    OnPropertyChanged(nameof(EsEntregado));
                    OnPropertyChanged(nameof(TextoQueSeHara));
                    Refrescar();
                }
            }
        }

        public bool EsAntesDeReponer { get => Que == QueHaAparecido.ANTES_DE_REPONER; set { if (value) Que = QueHaAparecido.ANTES_DE_REPONER; } }
        public bool EsHaVuelto { get => Que == QueHaAparecido.HA_VUELTO; set { if (value) Que = QueHaAparecido.HA_VUELTO; } }
        public bool EsEntregado { get => Que == QueHaAparecido.ENTREGADO; set { if (value) Que = QueHaAparecido.ENTREGADO; } }

        public string TextoQueSeHara => QueSeHara(Que);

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

        public bool PuedeAceptar => !string.IsNullOrEmpty(Que) && MotivoObligatorioDialogViewModel.MotivoValido(Motivo, LONGITUD_MAXIMA_MOTIVO);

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
                { PARAMETRO_QUE, Que },
                { PARAMETRO_MOTIVO, Motivo.Trim() }
            }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            string descripcion = parameters.ContainsKey(PARAMETRO_DESCRIPCION) ? parameters.GetValue<string>(PARAMETRO_DESCRIPCION) : null;
            int? nota = parameters.ContainsKey(PARAMETRO_NOTA_REPOSICION) ? parameters.GetValue<int?>(PARAMETRO_NOTA_REPOSICION) : null;
            string elEnvio = string.IsNullOrWhiteSpace(descripcion) ? "El envío perdido" : $"El {descripcion.Trim()}";
            Cabecera = nota.HasValue && nota.Value > 0
                ? $"{elEnvio} ha aparecido. Se le estaba reponiendo al cliente en la nota {nota}. ¿Qué ha pasado?"
                : $"{elEnvio} ha aparecido. ¿Qué ha pasado?";
            Que = null;
            Motivo = null;
            Refrescar();
        }
    }
}

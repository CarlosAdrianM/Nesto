using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): «Ha aparecido…». Tres opciones en lenguaje claro y el motivo
    /// (obligatorio). Con «La caja ha vuelto al almacén», las líneas y cantidades que han vuelto (por defecto, todas). Devuelve OK con
    /// <see cref="PARAMETRO_QUE"/> (el valor del contrato: <see cref="QueHaAparecido"/>), <see cref="PARAMETRO_MOTIVO"/> y
    /// <see cref="PARAMETRO_LINEAS_ELEGIDAS"/> (null = todas); cualquier otra cosa, Cancel.
    /// </summary>
    public class AparecidoEnvioPerdidoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "AparecidoEnvioPerdidoDialog";
        public const string PARAMETRO_DESCRIPCION = "descripcion";
        public const string PARAMETRO_NOTA_REPOSICION = "notaReposicion";
        public const string PARAMETRO_QUE = "que";
        public const string PARAMETRO_MOTIVO = "motivo";
        /// <summary>Entrada: las líneas perdidas (List de <see cref="LineaEnvioPerdidoModel"/>).</summary>
        public const string PARAMETRO_LINEAS = "lineas";
        /// <summary>Salida: List de <see cref="LineaPerdidoPeticion"/> con lo que ha vuelto, o null si es todo (o no es «ha vuelto»).</summary>
        public const string PARAMETRO_LINEAS_ELEGIDAS = "lineasElegidas";
        /// <summary>Entrada: null si «La caja ha vuelto» se puede; si no, por qué (<see cref="FormatoPerdidos.MotivoNoPuede"/>). Sin el parámetro, no se puede.</summary>
        public const string PARAMETRO_MOTIVO_NO_HA_VUELTO = "motivoNoHaVuelto";
        public const int LONGITUD_MAXIMA_MOTIVO = 255;

        public const string TEXTO_ANTES_DE_REPONER = "Aún no se había mandado la reposición";
        public const string TEXTO_HA_VUELTO = "La caja ha vuelto al almacén";
        public const string TEXTO_ENTREGADO = "El cliente tiene las dos";

        private string _cabecera;
        private string _que;
        private string _motivo;
        private string _motivoNoHaVuelto = FormatoPerdidos.TEXTO_TODAVIA_NO_SE_PUEDE;

        public AparecidoEnvioPerdidoDialogViewModel()
        {
            Title = GestorEnviosPerdidos.TITULO_APARECIDO;
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
            Lineas = new ObservableCollection<LineaPerdidoEditable>();
        }

        /// <summary>Lo que se perdió; con «La caja ha vuelto», la cantidad de cada línea que ha vuelto (por defecto, toda).</summary>
        public ObservableCollection<LineaPerdidoEditable> Lineas { get; }

        /// <summary>Se ve la rejilla de líneas: «La caja ha vuelto» y hay líneas.</summary>
        public bool VerLineas => EsHaVuelto && Lineas.Count > 0;

        public bool CambiadasLasCantidades => Lineas.Any(l => l.Cantidad != l.CantidadOriginal);

        /// <summary>PURA. Null si no es «ha vuelto» o vuelve todo; si no, solo las líneas con cantidad.</summary>
        public List<LineaPerdidoPeticion> LineasElegidas()
            => !EsHaVuelto || !CambiadasLasCantidades ? null
                : Lineas.Where(l => l.Cantidad > 0).Select(l => new LineaPerdidoPeticion { NumeroOrden = l.NumeroOrden, Cantidad = l.Cantidad }).ToList();

        private void AlCambiarLinea(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LineaPerdidoEditable.Cantidad))
            {
                Refrescar();
            }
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
                    return "Entra en el stock la caja entera (pendiente de ubicar) y se deshace su coste. La reposición sigue su curso y al cliente no se le toca nada.";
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
                    OnPropertyChanged(nameof(VerLineas));
                    Refrescar();
                }
            }
        }

        public bool EsAntesDeReponer { get => Que == QueHaAparecido.ANTES_DE_REPONER; set { if (value) Que = QueHaAparecido.ANTES_DE_REPONER; } }
        public bool EsHaVuelto { get => Que == QueHaAparecido.HA_VUELTO; set { if (value && PuedeHaVuelto) Que = QueHaAparecido.HA_VUELTO; } }

        /// <summary>Null si «La caja ha vuelto» se puede; si no, por qué, de usted.</summary>
        public string MotivoNoHaVuelto { get => _motivoNoHaVuelto; private set { if (SetProperty(ref _motivoNoHaVuelto, value)) { OnPropertyChanged(nameof(PuedeHaVuelto)); OnPropertyChanged(nameof(HayMotivoNoHaVuelto)); } } }
        public bool PuedeHaVuelto => MotivoNoHaVuelto == null;
        public bool HayMotivoNoHaVuelto => !PuedeHaVuelto;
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

        /// <summary>
        /// Una opción y el motivo. «La caja ha vuelto», solo ENTERA (la API, 17/12/26: una caja a medias cambia el coste y el KPI de la agencia,
        /// 400 si no): las cantidades no se pueden cambiar en la rejilla y, si cambiaran, no se acepta.
        /// </summary>
        public bool PuedeAceptar => !string.IsNullOrEmpty(Que) && MotivoObligatorioDialogViewModel.MotivoValido(Motivo, LONGITUD_MAXIMA_MOTIVO)
            && (!EsHaVuelto || (PuedeHaVuelto && !CambiadasLasCantidades));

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
                { PARAMETRO_MOTIVO, Motivo.Trim() },
                { PARAMETRO_LINEAS_ELEGIDAS, LineasElegidas() }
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
            foreach (LineaPerdidoEditable vieja in Lineas)
            {
                vieja.PropertyChanged -= AlCambiarLinea;
            }
            Lineas.Clear();
            List<LineaEnvioPerdidoModel> lineas = parameters.ContainsKey(PARAMETRO_LINEAS) ? parameters.GetValue<List<LineaEnvioPerdidoModel>>(PARAMETRO_LINEAS) : null;
            foreach (LineaEnvioPerdidoModel linea in (lineas ?? new List<LineaEnvioPerdidoModel>()).Where(l => l != null && l.Cantidad > 0))
            {
                var editable = new LineaPerdidoEditable(linea);
                editable.PropertyChanged += AlCambiarLinea;
                Lineas.Add(editable);
            }
            MotivoNoHaVuelto = parameters.ContainsKey(PARAMETRO_MOTIVO_NO_HA_VUELTO)
                ? parameters.GetValue<string>(PARAMETRO_MOTIVO_NO_HA_VUELTO)
                : FormatoPerdidos.TEXTO_TODAVIA_NO_SE_PUEDE;
            Que = null;
            Motivo = null;
            OnPropertyChanged(nameof(VerLineas));
            Refrescar();
        }
    }
}

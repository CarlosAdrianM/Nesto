using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.Models;
using System.Collections.ObjectModel;
using System.Linq;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Sugerencia 1714: el ensayo de «Desliquidar». Recibe «resultado» (ResultadoDesliquidarModel con las liquidaciones del movimiento),
    /// enseña cada una con lo que se desharía o por qué no se puede, deja elegir una de las que se pueden y devuelve «con».
    /// </summary>
    public class DesliquidarDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "DesliquidarDialog";

        public DesliquidarDialogViewModel()
        {
            AceptarCommand = new RelayCommand(Aceptar, () => Seleccionada?.SePuede == true);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
            Title = "Desliquidar";
        }

        private string _cabecera;
        /// <summary>«Movimiento 123 (NV2620046), con 0,00 € pendientes, está liquidado con:».</summary>
        public string Cabecera { get => _cabecera; private set => SetProperty(ref _cabecera, value); }

        public ObservableCollection<LiquidacionDeshacerModel> Liquidaciones { get; } = new();

        private LiquidacionDeshacerModel _seleccionada;
        public LiquidacionDeshacerModel Seleccionada
        {
            get => _seleccionada;
            set
            {
                if (SetProperty(ref _seleccionada, value))
                {
                    OnPropertyChanged(nameof(Detalle));
                    AceptarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Qué se desharía (o por qué no se puede) con la liquidación elegida.</summary>
        public string Detalle => Seleccionada == null
            ? "Elija la liquidación que quiere deshacer."
            : Seleccionada.SePuede ? Seleccionada.Resumen : $"No se puede deshacer: {Seleccionada.Motivo}";

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Aceptar()
        {
            if (Seleccionada?.SePuede != true)
            {
                return;
            }
            RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { "con", Seleccionada.Con } }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            ResultadoDesliquidarModel resultado = parameters != null && parameters.ContainsKey("resultado")
                ? parameters.GetValue<ResultadoDesliquidarModel>("resultado")
                : null;
            Liquidaciones.Clear();
            foreach (LiquidacionDeshacerModel l in resultado?.Liquidaciones ?? Enumerable.Empty<LiquidacionDeshacerModel>())
            {
                Liquidaciones.Add(l);
            }
            Cabecera = resultado == null ? null
                : $"El movimiento {resultado.Movimiento}{(string.IsNullOrWhiteSpace(resultado.Documento) ? string.Empty : $" ({resultado.Documento.Trim()})")}, " +
                  $"con {resultado.ImportePendiente:C} pendientes, está liquidado con:";
            // Se propone la que diga la API o, si solo hay una que se pueda deshacer, esa.
            Seleccionada = Liquidaciones.FirstOrDefault(l => l.Con == resultado?.Elegida && l.SePuede)
                ?? (Liquidaciones.Count(l => l.SePuede) == 1 ? Liquidaciones.First(l => l.SePuede) : null);
        }
    }
}

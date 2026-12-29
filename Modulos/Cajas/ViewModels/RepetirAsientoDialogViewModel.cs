using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Models;
using System;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>Nesto#669: «Repetir asiento»: cuántas veces y cada cuánto.</summary>
    public class RepetirAsientoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "RepetirAsientoDialog";
        public const string PARAMETRO_ASIENTO = "asiento";
        public const string PARAMETRO_FECHA = "fecha";
        public const string PARAMETRO_PETICION = "peticion";

        private readonly PeticionRepetirAsiento _peticion = new PeticionRepetirAsiento { Veces = 11 };
        private DateTime? _fecha;

        public RepetirAsientoDialogViewModel()
        {
            Title = "Repetir asiento";
            AceptarCommand = new RelayCommand(
                () => RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { PARAMETRO_PETICION, _peticion } })),
                () => ReglasDiario.MotivoNoRepetir(_peticion) == null);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public IRelayCommand AceptarCommand { get; }
        public IRelayCommand CancelarCommand { get; }

        public int Veces { get => _peticion.Veces; set { _peticion.Veces = value; Avisar(); } }
        public int Cada { get => _peticion.Cada; set { _peticion.Cada = value; Avisar(); } }
        public bool EnMeses { get => _peticion.EnMeses; set { _peticion.EnMeses = value; Avisar(); } }
        public bool EnDias { get => !_peticion.EnMeses; set => EnMeses = !value; }
        public bool ImportesVacios { get => _peticion.ImportesVacios; set { _peticion.ImportesVacios = value; Avisar(); } }

        /// <summary>Qué va a pasar, o por qué no se puede.</summary>
        public string Resumen
        {
            get
            {
                string? motivo = ReglasDiario.MotivoNoRepetir(_peticion);
                if (motivo != null)
                {
                    return motivo;
                }
                string veces = Veces == 1 ? "Se creará 1 asiento" : $"Se crearán {Veces} asientos";
                if (_fecha == null)
                {
                    return veces + ".";
                }
                DateTime Mover(int salto) => EnMeses ? _fecha.Value.AddMonths(salto) : _fecha.Value.AddDays(salto);
                return Veces == 1 ? $"{veces}, el {Mover(Cada):dd/MM/yyyy}." : $"{veces}, del {Mover(Cada):dd/MM/yyyy} al {Mover(Cada * Veces):dd/MM/yyyy}.";
            }
        }

        private void Avisar()
        {
            OnPropertyChanged(string.Empty);
            AceptarCommand.NotifyCanExecuteChanged();
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            _fecha = parameters.GetValue<DateTime?>(PARAMETRO_FECHA);
            Title = $"Repetir el asiento {parameters.GetValue<int?>(PARAMETRO_ASIENTO)}";
            Avisar();
        }
    }
}

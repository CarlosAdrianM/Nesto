using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>Nesto#669: vista previa de lo que se va a pegar en el diario. Con un solo error no se pega nada.</summary>
    public class PegarLineasDiarioDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "PegarLineasDiarioDialog";
        public const string PARAMETRO_PEGADO = "pegado";

        private ResultadoPegadoDiario _pegado = new ResultadoPegadoDiario();

        public PegarLineasDiarioDialogViewModel()
        {
            Title = "Pegar líneas en el Diario contable";
            PegarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.OK), () => _pegado.SePuedePegar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public IRelayCommand PegarCommand { get; }
        public IRelayCommand CancelarCommand { get; }

        public List<FilaPegadaDiario> Filas => _pegado.Filas;
        public string Avisos => string.Join(Environment.NewLine, _pegado.Avisos);
        public bool HayErrores => _pegado.Filas.Any(f => f.TieneErrores);

        public string Resumen
        {
            get
            {
                int conErrores = _pegado.Filas.Count(f => f.TieneErrores);
                string lineas = _pegado.Filas.Count == 1 ? "1 línea" : $"{_pegado.Filas.Count} líneas";
                return conErrores > 0
                    ? $"Hay {lineas} y {(conErrores == 1 ? "1 tiene errores" : conErrores + " tienen errores")}: corríjalas en Excel y vuelva a copiar. No se ha creado ninguna."
                    : $"Se van a crear {lineas}, " + (_pegado.ConCabeceras ? "con las columnas por su cabecera." : "con las columnas por su posición desde la celda en la que estaba.");
            }
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            _pegado = parameters.GetValue<ResultadoPegadoDiario>(PARAMETRO_PEGADO) ?? new ResultadoPegadoDiario();
            OnPropertyChanged(string.Empty);
            PegarCommand.NotifyCanExecuteChanged();
        }
    }
}

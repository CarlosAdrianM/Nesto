using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.Models;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Carlos 02/12/26 (NestoAPI, «Pasar el curso a cupón con IVA»): enseña el ensayo (POST …/PasarCursoACupon?ensayo=true) antes de
    /// hacer nada: la factura del curso que se rectifica, la factura nueva del cupón con IVA, cómo queda el extracto, el estado del cupón
    /// y, bien visibles, los avisos (el IVA que pasa a ingresar Nueva Visión y lo que añada la API). «Cancelar» es el botón por defecto;
    /// solo «Hacer las dos facturas» devuelve OK, y entonces quien lo abre llama de verdad.
    /// </summary>
    public class CursoACuponDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "CursoACuponDialog";
        public const string PARAMETRO_ENSAYO = "ensayo";
        public const string TEXTO_BOTON_HACER = "Hacer las dos facturas";

        public CursoACuponDialogViewModel()
        {
            Title = "Pasar el curso a cupón con IVA";
            HacerCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.OK), () => Ensayo != null);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        private ResultadoCursoACuponModel _ensayo;
        public ResultadoCursoACuponModel Ensayo
        {
            get => _ensayo;
            private set
            {
                if (SetProperty(ref _ensayo, value))
                {
                    OnPropertyChanged(nameof(Cabecera));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    HacerCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>«Curso «Formación de otoño» de 15191/0».</summary>
        public string Cabecera
        {
            get
            {
                if (Ensayo == null)
                {
                    return null;
                }
                string cliente = Ensayo.Cliente?.Trim();
                if (!string.IsNullOrWhiteSpace(Ensayo.Contacto))
                {
                    cliente += "/" + Ensayo.Contacto.Trim();
                }
                string evento = string.IsNullOrWhiteSpace(Ensayo.Evento) ? "Curso" : $"Curso «{Ensayo.Evento.Trim()}»";
                return string.IsNullOrWhiteSpace(cliente) ? evento : $"{evento} de {cliente}";
            }
        }

        public List<string> Avisos => Ensayo?.Avisos ?? new List<string>();
        public bool HayAvisos => Avisos.Any();

        public RelayCommand HacerCommand { get; }
        public RelayCommand CancelarCommand { get; }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            Ensayo = parameters != null && parameters.ContainsKey(PARAMETRO_ENSAYO)
                ? parameters.GetValue<ResultadoCursoACuponModel>(PARAMETRO_ENSAYO)
                : null;
        }
    }
}

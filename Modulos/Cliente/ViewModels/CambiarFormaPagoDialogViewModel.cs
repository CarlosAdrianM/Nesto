using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using ControlesUsuario;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.Models;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cliente
{
    /// <summary>
    /// Sugerencia 1777: con qué va a pagar ahora una inscripción sin pagar (las mismas opciones que al inscribir). Solo elige: la
    /// confirmación y la llamada a la API las hace quien lo abre.
    /// </summary>
    public class CambiarFormaPagoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "CambiarFormaPagoDialog";
        public const string PARAMETRO_INSCRIPCION = "inscripcion";
        public const string PARAMETRO_CAMBIO = "cambio";

        public CambiarFormaPagoDialogViewModel()
        {
            Title = TextosCambiarFormaPago.TITULO;
            FormasPago = MarcarPagoInscripcionModel.OpcionesVaAPagarCon();
            AceptarCommand = new RelayCommand(Aceptar, PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        public List<OpcionEvento> FormasPago { get; }

        private InscripcionEventoModel _inscripcion;
        public InscripcionEventoModel Inscripcion
        {
            get => _inscripcion;
            private set
            {
                if (SetProperty(ref _inscripcion, value))
                {
                    OnPropertyChanged(nameof(Cabecera));
                    OnPropertyChanged(nameof(Correos));
                    Avisar();
                }
            }
        }

        /// <summary>«LA CLIENTA (15191/0), en «Masterclass». Ahora: Tarjeta».</summary>
        public string Cabecera => Inscripcion == null
            ? null
            : $"{Inscripcion.Nombre?.Trim()} ({Inscripcion.ClienteContacto}), en «{Inscripcion.Evento?.Trim()}». Ahora: " +
                (string.IsNullOrWhiteSpace(Inscripcion.FormaPago) ? "sin indicar" : Inscripcion.FormaPago.Trim());

        /// <summary>El correo de la ficha, para el SelectorCorreo.</summary>
        public List<string> Correos => string.IsNullOrWhiteSpace(Inscripcion?.Correo) ? new List<string>() : new List<string> { Inscripcion.Correo.Trim() };

        private OpcionEvento _formaPago;
        public OpcionEvento FormaPago
        {
            get => _formaPago;
            set
            {
                if (SetProperty(ref _formaPago, value))
                {
                    OnPropertyChanged(nameof(EsTarjeta));
                    Avisar();
                }
            }
        }

        public bool EsTarjeta => FormaPago?.Valor == MarcarPagoInscripcionModel.TARJETA;

        private bool _generarEnlacePago = true;
        public bool GenerarEnlacePago
        {
            get => _generarEnlacePago;
            set
            {
                if (SetProperty(ref _generarEnlacePago, value))
                {
                    Avisar();
                }
            }
        }

        private string _correo;
        /// <summary>Opcional: si se pone, la API manda el enlace nuevo a ese correo.</summary>
        public string Correo
        {
            get => _correo;
            set
            {
                if (SetProperty(ref _correo, value))
                {
                    Avisar();
                }
            }
        }

        private bool GeneraEnlace => EsTarjeta && GenerarEnlacePago;

        /// <summary>Por qué no hay nada que cambiar (vacío si se puede).</summary>
        public string Aviso => HayAlgoQueCambiar || FormaPago == null || Inscripcion == null
            ? null
            : Inscripcion.TieneEnlacePendiente ? "Ya tiene esa forma de pago, con su enlace pendiente de pagar." : "Ya tiene esa forma de pago.";

        /// <summary>Otra forma de pago, o la misma (tarjeta) para generar el enlace que no tiene.</summary>
        private bool HayAlgoQueCambiar => Inscripcion != null && FormaPago != null
            && (!TextosCambiarFormaPago.EsLaMisma(Inscripcion, FormaPago.Valor) || (GeneraEnlace && !Inscripcion.TieneEnlacePendiente));

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private bool PuedeAceptar() => HayAlgoQueCambiar && (!GeneraEnlace || CorreosElegibles.EsValido(Correo));

        private void Avisar()
        {
            OnPropertyChanged(nameof(Aviso));
            AceptarCommand.NotifyCanExecuteChanged();
        }

        private void Aceptar()
        {
            if (!PuedeAceptar())
            {
                return;
            }
            var cambio = new CambiarFormaPagoModel
            {
                FormaPago = FormaPago.Valor,
                GenerarEnlacePago = GeneraEnlace,
                Correo = GeneraEnlace && !string.IsNullOrWhiteSpace(Correo) ? Correo.Trim() : null
            };
            RaiseRequestClose(new ResultadoDialogo(ResultadoBoton.OK, new ParametrosDialogo { { PARAMETRO_CAMBIO, cambio } }));
        }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            Inscripcion = parameters != null && parameters.ContainsKey(PARAMETRO_INSCRIPCION)
                ? parameters.GetValue<InscripcionEventoModel>(PARAMETRO_INSCRIPCION)
                : null;
            // De tarjeta, lo normal es pasar a transferencia (el caso de Lidia); de lo demás, a tarjeta
            string propuesta = TextosCambiarFormaPago.EsLaMisma(Inscripcion, MarcarPagoInscripcionModel.TARJETA)
                ? MarcarPagoInscripcionModel.TRANSFERENCIA
                : MarcarPagoInscripcionModel.TARJETA;
            FormaPago = FormasPago.First(f => f.Valor == propuesta);
        }
    }
}

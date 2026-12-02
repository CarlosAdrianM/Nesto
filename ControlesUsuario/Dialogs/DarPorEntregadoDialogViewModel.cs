using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using System;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Sugerencia 1560 (02/12/26): «Dar por entregado…» un envío del reparto propio que nadie cerró en la parada. Dice qué envío es
    /// (<see cref="Message"/>), pide la fecha de entrega (por defecto hoy; solo hacia atrás, y no antes del envío) y el motivo (obligatorio,
    /// hasta 500). «Cancelar» es el botón por defecto (Esc cancela); «Dar por entregado» solo se activa con todo bien. Devuelve OK con
    /// <see cref="PARAMETRO_MOTIVO"/> y <see cref="PARAMETRO_FECHA"/>.
    /// </summary>
    public class DarPorEntregadoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "DarPorEntregadoDialog";
        public const string PARAMETRO_TITULO = "title";
        public const string PARAMETRO_MENSAJE = "message";
        /// <summary>El día de hoy (los tests lo fijan). Sin él, DateTime.Today.</summary>
        public const string PARAMETRO_HOY = "hoy";
        /// <summary>La fecha del envío: no se puede entregar antes. Opcional.</summary>
        public const string PARAMETRO_FECHA_MINIMA = "fechaMinima";
        public const string PARAMETRO_MOTIVO = "motivo";
        public const string PARAMETRO_FECHA = "fecha";
        public const int LONGITUD_MAXIMA = 500;

        public const string MENSAJE_FALTA_MOTIVO = "Diga por qué lo da por entregado: el motivo es obligatorio. No se ha cambiado nada.";
        public static readonly string MENSAJE_MOTIVO_LARGO = $"El motivo no puede pasar de {LONGITUD_MAXIMA} caracteres. No se ha cambiado nada.";
        public const string MENSAJE_FALTA_FECHA = "Elija la fecha de entrega. No se ha cambiado nada.";
        public const string MENSAJE_FECHA_FUTURA = "La fecha de entrega no puede ser futura. No se ha cambiado nada.";

        public DarPorEntregadoDialogViewModel()
        {
            Title = "Dar por entregado";
            Hoy = DateTime.Today;
            Fecha = Hoy;
            AceptarCommand = new RelayCommand(Aceptar, () => PuedeAceptar);
            CancelarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.Cancel));
        }

        private string _message;
        public string Message
        {
            get => _message;
            set => SetProperty(ref _message, value);
        }

        private DateTime _hoy;
        /// <summary>El último día que se puede elegir.</summary>
        public DateTime Hoy
        {
            get => _hoy;
            private set => SetProperty(ref _hoy, value);
        }

        private DateTime? _fechaMinima;
        /// <summary>El primer día que se puede elegir (el del envío), o null.</summary>
        public DateTime? FechaMinima
        {
            get => _fechaMinima;
            private set => SetProperty(ref _fechaMinima, value);
        }

        private DateTime? _fecha;
        public DateTime? Fecha
        {
            get => _fecha;
            set
            {
                if (SetProperty(ref _fecha, value))
                {
                    Refrescar();
                }
            }
        }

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

        public int LongitudMaxima => LONGITUD_MAXIMA;

        /// <summary>PURA. Por qué no vale lo puesto (de usted), o null si vale.</summary>
        public static string MotivoNoValido(string motivo, DateTime? fecha, DateTime hoy, DateTime? fechaMinima)
        {
            string limpio = motivo?.Trim();
            if (string.IsNullOrEmpty(limpio))
            {
                return MENSAJE_FALTA_MOTIVO;
            }
            if (limpio.Length > LONGITUD_MAXIMA)
            {
                return MENSAJE_MOTIVO_LARGO;
            }
            if (!fecha.HasValue)
            {
                return MENSAJE_FALTA_FECHA;
            }
            if (fecha.Value.Date > hoy.Date)
            {
                return MENSAJE_FECHA_FUTURA;
            }
            if (fechaMinima.HasValue && fecha.Value.Date < fechaMinima.Value.Date)
            {
                return $"La fecha de entrega no puede ser anterior al envío ({fechaMinima.Value:dd/MM/yyyy}). No se ha cambiado nada.";
            }
            return null;
        }

        /// <summary>Lo que falta (debajo del motivo), o null.</summary>
        public string Aviso => Motivo == null ? null : MotivoNoValido(Motivo, Fecha, Hoy, FechaMinima)?.Replace(" No se ha cambiado nada.", string.Empty);

        public bool PuedeAceptar => MotivoNoValido(Motivo, Fecha, Hoy, FechaMinima) == null;

        public RelayCommand AceptarCommand { get; }
        public RelayCommand CancelarCommand { get; }

        private void Refrescar()
        {
            OnPropertyChanged(nameof(PuedeAceptar));
            OnPropertyChanged(nameof(Aviso));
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
                { PARAMETRO_MOTIVO, Motivo.Trim() },
                { PARAMETRO_FECHA, Fecha.Value.Date }
            }));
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
            if (parameters.TryGetValue(PARAMETRO_HOY, out DateTime hoy) && hoy > DateTime.MinValue)
            {
                Hoy = hoy.Date;
            }
            FechaMinima = parameters.TryGetValue(PARAMETRO_FECHA_MINIMA, out DateTime? minima) && minima.HasValue && minima.Value.Date <= Hoy
                ? minima.Value.Date
                : (DateTime?)null;
            Fecha = Hoy;
            Refrescar();
        }
    }
}

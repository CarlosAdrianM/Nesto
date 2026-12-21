using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace ControlesUsuario.Dialogs
{
    /// <summary>
    /// Novedad 1743 (21/12/26): «Seguimiento del envío», de CUALQUIER agencia, leído por la API (GET api/EnviosAgencias/{id}/Seguimiento):
    /// cabecera con agencia, código y estado y los pasos del más reciente al más antiguo. Si la agencia no ha dado pasos, el motivo
    /// (<see cref="Mensaje"/>). Solo lectura; sin temporizadores. «Abrir en el navegador» hace lo de antes; el portapapeles y el navegador
    /// son sustituibles en los tests (el ViewModel no conoce la vista).
    /// </summary>
    public class SeguimientoEnvioDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "SeguimientoEnvioDialog";
        public const string TITULO = "Seguimiento del envío";
        public const string PARAMETRO_SEGUIMIENTO = "seguimiento";
        public const string PARAMETRO_ENLACE = "enlace";
        public const string PARAMETRO_PEDIDO = "pedido";
        public const string MENSAJE_COPIADO = "Enlace copiado al portapapeles.";

        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

        private string _cabecera;
        private string _agencia;
        private string _codigoSeguimiento;
        private string _estado;
        private string _mensaje;
        private string _aviso;
        private string _enlace;
        private IReadOnlyList<PasoSeguimientoEnvio> _pasos = new List<PasoSeguimientoEnvio>();

        public SeguimientoEnvioDialogViewModel()
        {
            Title = TITULO;
            CerrarCommand = new RelayCommand(() => RaiseRequestClose(ResultadoBoton.OK));
            CopiarEnlaceCommand = new RelayCommand(CopiarEnlace, () => HayEnlace);
            AbrirEnNavegadorCommand = new RelayCommand(AbrirEnlace, () => HayEnlace);
        }

        public string Cabecera { get => _cabecera; set => SetProperty(ref _cabecera, value); }
        public string Agencia { get => _agencia; set => SetProperty(ref _agencia, value); }
        public string CodigoSeguimiento { get => _codigoSeguimiento; set => SetProperty(ref _codigoSeguimiento, value); }
        public string Estado { get => _estado; set => SetProperty(ref _estado, value); }

        /// <summary>Por qué no hay pasos (null si los hay).</summary>
        public string Mensaje
        {
            get => _mensaje;
            set
            {
                if (SetProperty(ref _mensaje, value))
                {
                    OnPropertyChanged(nameof(HayMensaje));
                }
            }
        }
        public bool HayMensaje => !string.IsNullOrWhiteSpace(Mensaje);

        /// <summary>Lo que ha pasado al copiar o abrir el enlace (null si nada).</summary>
        public string Aviso { get => _aviso; set => SetProperty(ref _aviso, value); }

        public IReadOnlyList<PasoSeguimientoEnvio> Pasos
        {
            get => _pasos;
            private set
            {
                if (SetProperty(ref _pasos, value ?? new List<PasoSeguimientoEnvio>()))
                {
                    OnPropertyChanged(nameof(HayPasos));
                }
            }
        }
        public bool HayPasos => Pasos.Count > 0;

        public string Enlace => _enlace;
        public bool HayEnlace => !string.IsNullOrWhiteSpace(_enlace);

        public RelayCommand CerrarCommand { get; }
        public RelayCommand CopiarEnlaceCommand { get; }
        public RelayCommand AbrirEnNavegadorCommand { get; }

        /// <summary>Sustituibles en los tests.</summary>
        public Action<string> CopiarAlPortapapeles { get; set; } = texto => System.Windows.Clipboard.SetText(texto);
        public Action<string> AbrirEnNavegador { get; set; } = url => _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            SeguimientoEnvio seguimiento = parameters?.GetValue<SeguimientoEnvio>(PARAMETRO_SEGUIMIENTO) ?? new SeguimientoEnvio();
            string pedido = parameters?.GetValue<string>(PARAMETRO_PEDIDO);
            _enlace = (parameters?.GetValue<string>(PARAMETRO_ENLACE) ?? seguimiento.Url)?.Trim();
            OnPropertyChanged(nameof(Enlace));
            OnPropertyChanged(nameof(HayEnlace));
            CopiarEnlaceCommand.NotifyCanExecuteChanged();
            AbrirEnNavegadorCommand.NotifyCanExecuteChanged();

            Cabecera = string.IsNullOrWhiteSpace(pedido) ? $"Envío {seguimiento.Numero}" : $"Envío {seguimiento.Numero} (pedido {pedido.Trim()})";
            Title = $"Seguimiento del envío {seguimiento.Numero}";
            Agencia = TextoOGuion(seguimiento.NombreAgencia);
            CodigoSeguimiento = TextoOGuion(seguimiento.CodigoSeguimiento);
            Estado = TextoEstado(seguimiento.Estado);
            Pasos = (seguimiento.Eventos ?? new List<EventoSeguimientoEnvio>())
                .Where(e => e != null)
                .Select(e => new PasoSeguimientoEnvio
                {
                    Fecha = e.Fecha.HasValue ? e.Fecha.Value.ToString("dd/MM/yyyy HH:mm", Espanol) : "-",
                    Descripcion = string.IsNullOrWhiteSpace(e.Descripcion) ? "-" : e.Descripcion.Trim(),
                    Detalle = string.Join(" · ", new[] { e.Detalle, e.Lugar }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()))
                })
                .ToList();
            Mensaje = HayPasos ? null
                : string.IsNullOrWhiteSpace(seguimiento.Mensaje) ? "La agencia no ha dado ningún paso de este envío." : seguimiento.Mensaje.Trim();
        }

        private void CopiarEnlace()
        {
            if (!HayEnlace)
            {
                return;
            }
            try
            {
                CopiarAlPortapapeles(_enlace);
                Aviso = MENSAJE_COPIADO;
            }
            catch (Exception ex)
            {
                Aviso = $"No se ha podido copiar el enlace: {ex.Message}";
            }
        }

        private void AbrirEnlace()
        {
            if (!HayEnlace)
            {
                return;
            }
            try
            {
                AbrirEnNavegador(_enlace);
            }
            catch (Exception ex)
            {
                Aviso = $"No se ha podido abrir el enlace: {ex.Message}";
            }
        }

        /// <summary>El estado de EnviosAgencia (los mismos textos que la lista de envíos del pedido).</summary>
        public static string TextoEstado(short estado)
        {
            switch (estado)
            {
                case -1: return "Pendiente";
                case 0: return "En curso";
                case 1: return "Tramitado";
                case 2: return "Entregado";
                case 3: return "Incidentado";
                case 4: return "Devuelto";
                case 5: return "Cerrado a mano";
                default: return estado.ToString(Espanol);
            }
        }

        private static string TextoOGuion(string texto) => string.IsNullOrWhiteSpace(texto) ? "-" : texto.Trim();
    }

    /// <summary>Una fila de la lista de pasos, ya en texto.</summary>
    public class PasoSeguimientoEnvio
    {
        public string Fecha { get; set; }
        public string Descripcion { get; set; }
        /// <summary>La incidencia y el lugar, si los hay; vacío si no.</summary>
        public string Detalle { get; set; }
    }
}

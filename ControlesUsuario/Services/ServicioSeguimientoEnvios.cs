using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    /// <summary>
    /// Novedad 1743 (NestoAPI, 21/12/26): respuesta de GET api/EnviosAgencias/{id}/Seguimiento, la misma para todas las agencias. Mismos
    /// nombres que el servidor (PascalCase): si uno deja de casar, Newtonsoft lo deja por defecto sin avisar.
    /// </summary>
    public class SeguimientoEnvio
    {
        public int Numero { get; set; }
        public int Agencia { get; set; }
        public string NombreAgencia { get; set; }
        public string CodigoSeguimiento { get; set; }
        public short Estado { get; set; }
        public string Url { get; set; }
        /// <summary>La agencia da los pasos y ha devuelto alguno.</summary>
        public bool TieneEventos { get; set; }
        /// <summary>Se le preguntó a la agencia: sin pasos, <see cref="Mensaje"/> dice qué ha pasado (no lo encuentra, cupo, error).</summary>
        public bool AgenciaConsultada { get; set; }
        public List<EventoSeguimientoEnvio> Eventos { get; set; } = new List<EventoSeguimientoEnvio>();
        public string Mensaje { get; set; }
    }

    /// <summary>Un paso del seguimiento (del más reciente al más antiguo).</summary>
    public class EventoSeguimientoEnvio
    {
        public DateTime? Fecha { get; set; }
        public string Descripcion { get; set; }
        public string Detalle { get; set; }
        public string Lugar { get; set; }
        public short? Estado { get; set; }
    }

    /// <summary>El seguimiento de un envío de cualquier agencia (la API lo pide a la agencia en el momento).</summary>
    public interface IServicioSeguimientoEnvios
    {
        /// <summary>
        /// Null si la API no lo tiene (versión anterior: 404 de la ruta) o el envío no existe: quien llama hace lo de siempre (abrir
        /// el enlace). Lanza con el motivo de la API si contesta otro error.
        /// </summary>
        Task<SeguimientoEnvio> Leer(int numeroEnvio);
    }

    public class ServicioSeguimientoEnvios : IServicioSeguimientoEnvios
    {
        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioSeguimientoEnvios(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public static string Ruta(int numeroEnvio) => $"EnviosAgencias/{numeroEnvio}/Seguimiento";

        public static SeguimientoEnvio DeRespuesta(string cuerpo)
            => string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<SeguimientoEnvio>(cuerpo);

        public async Task<SeguimientoEnvio> Leer(int numeroEnvio)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync(Ruta(numeroEnvio)).ConfigureAwait(false))
            {
                if (respuesta.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(ServicioEnvioCorreoDocumentos.MensajeDeError(cuerpo));
                }
                return DeRespuesta(cuerpo);
            }
        }
    }

    /// <summary>
    /// «Abrir seguimiento» de un envío, el mismo paso en el detalle del pedido y en Agencias. Pide el seguimiento a la API: con pasos, la
    /// ventana «Seguimiento del envío» (<see cref="SeguimientoEnvioDialogViewModel"/>); si se preguntó a la agencia y no los da (no lo
    /// encuentra, cupo, error), la misma ventana con el motivo y los botones del enlace, en vez de abrir el navegador a ciegas; si no
    /// (agencia sin historial, API anterior o caída), el navegador con el enlace, como siempre. Aquí no hay nada propio de ninguna agencia.
    /// </summary>
    public interface IMostradorSeguimientoEnvio
    {
        Task Mostrar(int numeroEnvio, string enlace, string pedido);
    }

    public class MostradorSeguimientoEnvio : IMostradorSeguimientoEnvio
    {
        private readonly Func<int, Task<SeguimientoEnvio>> _leer;
        private readonly IServicioDialogos _dialogos;
        private readonly Action<Exception> _registrarError;
        private readonly Action<bool> _ocupado;

        /// <param name="registrarError">Para ELMAH (opcional). Si la API falla se abre el enlace como siempre.</param>
        /// <param name="ocupado">La pantalla está ocupada mientras se pide a la API (no mientras se ve el diálogo).</param>
        public MostradorSeguimientoEnvio(Func<int, Task<SeguimientoEnvio>> leer, IServicioDialogos dialogos, Action<Exception> registrarError = null,
            Action<bool> ocupado = null)
        {
            _leer = leer ?? throw new ArgumentNullException(nameof(leer));
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
            _registrarError = registrarError;
            _ocupado = ocupado;
        }

        public MostradorSeguimientoEnvio(IServicioSeguimientoEnvios servicio, IServicioDialogos dialogos, Action<Exception> registrarError = null,
            Action<bool> ocupado = null)
            : this(numero => (servicio ?? throw new ArgumentNullException(nameof(servicio))).Leer(numero), dialogos, registrarError, ocupado)
        {
        }

        /// <summary>Abre el enlace en el navegador (lo de siempre). Sustituible en los tests.</summary>
        public Action<string> AbrirEnNavegador { get; set; } = url => _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        public async Task Mostrar(int numeroEnvio, string enlace, string pedido)
        {
            if (numeroEnvio <= 0)
            {
                Abrir(enlace);
                return;
            }
            SeguimientoEnvio seguimiento;
            try
            {
                _ocupado?.Invoke(true);
                seguimiento = await _leer(numeroEnvio);
            }
            catch (Exception ex)
            {
                try
                {
                    _registrarError?.Invoke(ex);
                }
                catch
                {
                    // el registro nunca impide abrir el enlace
                }
                seguimiento = null;
            }
            finally
            {
                _ocupado?.Invoke(false);
            }

            if (seguimiento == null || (!seguimiento.TieneEventos && !seguimiento.AgenciaConsultada))
            {
                Abrir(string.IsNullOrWhiteSpace(enlace) ? seguimiento?.Url : enlace);
                return;
            }
            _dialogos.ShowDialog(SeguimientoEnvioDialogViewModel.NOMBRE, Parametros(seguimiento, enlace, pedido), r => { });
        }

        public static ParametrosDialogo Parametros(SeguimientoEnvio seguimiento, string enlace, string pedido)
            => new ParametrosDialogo
            {
                { SeguimientoEnvioDialogViewModel.PARAMETRO_SEGUIMIENTO, seguimiento },
                { SeguimientoEnvioDialogViewModel.PARAMETRO_ENLACE, string.IsNullOrWhiteSpace(seguimiento?.Url) ? enlace : seguimiento.Url },
                { SeguimientoEnvioDialogViewModel.PARAMETRO_PEDIDO, pedido ?? string.Empty }
            };

        private void Abrir(string enlace)
        {
            if (string.IsNullOrWhiteSpace(enlace))
            {
                _dialogos.ShowNotification(SeguimientoEnvioDialogViewModel.TITULO, "Este envío no tiene enlace de seguimiento.");
                return;
            }
            try
            {
                AbrirEnNavegador(enlace.Trim());
            }
            catch (Exception ex)
            {
                _dialogos.ShowError($"No se ha podido abrir el enlace de seguimiento:\r{ex.Message}");
            }
        }
    }
}

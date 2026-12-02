using Nesto.Infrastructure.Contracts;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    /// <summary>Sugerencia 1560 (02/12/26): el cuerpo de POST api/RepartoPropio/Envios/{id}/DarPorEntregado.</summary>
    public class PeticionDarPorEntregadoReparto
    {
        /// <summary>Obligatorio (1..500): por qué se da por entregado desde la oficina.</summary>
        public string Motivo { get; set; }
        /// <summary>Cuándo se entregó (ni futura ni anterior al envío). Null: ahora.</summary>
        public DateTime? FechaEntrega { get; set; }
        /// <summary>Una nueva por intento: con la misma, la API contesta lo mismo sin repetirlo.</summary>
        public Guid? ClaveIdempotencia { get; set; }
    }

    /// <summary>Sugerencia 1560: la respuesta 200 (EstadoEnvioRepartoDTO de NestoAPI, lo que se usa aquí).</summary>
    public class EstadoEnvioRepartoModel
    {
        public int EnvioId { get; set; }
        public string Estado { get; set; }
        public int? BultosEntregados { get; set; }
        public List<string> BultosSinEntregar { get; set; }
        /// <summary>«Entregado con 4 de 5 bultos. Falta RP251099-5: no se cargó.» Null si no falta ninguno.</summary>
        public string ResumenEntregaIncompleta { get; set; }
    }

    /// <summary>
    /// Sugerencia 1560 (Almacén, 02/12/26): da por ENTREGADO un envío del reparto propio que se entregó (o se recogió) sin cerrarlo en la
    /// parada y sigue saliendo en Retrasados y en el manifiesto. Lanza <see cref="ApiRepartoException"/> con el mensaje para el usuario
    /// (400, 403, 404, 409 CON_REEMBOLSO / EN_FURGONETA…; ruta que no existe: servidor sin actualizar).
    /// </summary>
    public interface IServicioEntregaOficinaReparto
    {
        Task<EstadoEnvioRepartoModel> DarPorEntregado(int envioId, PeticionDarPorEntregadoReparto peticion);
    }

    public class ServicioEntregaOficinaReparto : IServicioEntregaOficinaReparto
    {
        public const string MENSAJE_SIN_PERMISO = "Dar por entregado un envío del reparto propio desde la oficina es cosa de Almacén, Dirección e Informática.";

        private static readonly JsonSerializerSettings _ajustes = new JsonSerializerSettings
        {
            NullValueHandling = NullValueHandling.Ignore,
            DateFormatString = "yyyy-MM-ddTHH:mm:ss"
        };

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioEntregaOficinaReparto(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public static string RutaDarPorEntregado(int envioId) => $"RepartoPropio/Envios/{envioId}/DarPorEntregado";

        /// <summary>{"Motivo":"…","FechaEntrega":"2026-11-27T00:00:00","ClaveIdempotencia":"…"} (sin fecha, no va).</summary>
        public static string Cuerpo(PeticionDarPorEntregadoReparto peticion) => JsonConvert.SerializeObject(peticion, _ajustes);

        public async Task<EstadoEnvioRepartoModel> DarPorEntregado(int envioId, PeticionDarPorEntregadoReparto peticion)
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(Cuerpo(peticion), Encoding.UTF8, "application/json"))
            using (HttpResponseMessage respuesta = await client.PostAsync(RutaDarPorEntregado(envioId), contenido).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw ErroresApiReparto.Excepcion((int)respuesta.StatusCode, cuerpo, MENSAJE_SIN_PERMISO);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<EstadoEnvioRepartoModel>(cuerpo);
            }
        }
    }

    /// <summary>
    /// Sugerencia 1560 (02/12/26): «Dar por entregado…» de un envío del reparto propio desde Agencias (Retrasados y Tramitados). Abre el
    /// diálogo (envío, fecha de entrega y motivo obligatorio; «Cancelar» por defecto), manda una clave de idempotencia NUEVA por intento y
    /// enseña el resultado o el error de la API de usted. No mira grupos: la garantía es del servidor (403). Devuelve la respuesta o null
    /// (cancelado o error).
    /// </summary>
    public class DadorPorEntregadoReparto
    {
        public const string TITULO = "Dar por entregado";
        public const string MENSAJE_SERVIDOR_SIN_ACTUALIZAR =
            "«Dar por entregado» todavía no está en el servidor: hay que actualizar NestoAPI. No se ha cambiado nada.";

        private readonly Func<int, PeticionDarPorEntregadoReparto, Task<EstadoEnvioRepartoModel>> _darPorEntregado;
        private readonly IServicioDialogos _dialogos;
        private readonly Action<Exception> _registrarError;
        private readonly Func<DateTime> _ahora;

        public DadorPorEntregadoReparto(Func<int, PeticionDarPorEntregadoReparto, Task<EstadoEnvioRepartoModel>> darPorEntregado, IServicioDialogos dialogos,
            Action<Exception> registrarError = null, Func<DateTime> ahora = null)
        {
            _darPorEntregado = darPorEntregado ?? throw new ArgumentNullException(nameof(darPorEntregado));
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
            _registrarError = registrarError;
            _ahora = ahora ?? (() => DateTime.Now);
        }

        /// <summary>PURA. «Envío 251511 · pedido 930999 · cliente 15191/0 SALÓN EJEMPLO».</summary>
        public static string DescripcionEnvio(int envio, int? pedido, string cliente, string contacto, string nombre)
        {
            var partes = new List<string> { $"Envío {envio}" };
            if (pedido.HasValue && pedido.Value > 0)
            {
                partes.Add($"pedido {pedido.Value}");
            }
            string quien = string.Join(" ", new[]
            {
                string.IsNullOrWhiteSpace(cliente) ? null : cliente.Trim() + (string.IsNullOrWhiteSpace(contacto) ? string.Empty : "/" + contacto.Trim()),
                string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim()
            }.Where(t => !string.IsNullOrEmpty(t)));
            if (!string.IsNullOrEmpty(quien))
            {
                partes.Add($"cliente {quien}");
            }
            return string.Join(" · ", partes);
        }

        /// <summary>PURA. Lo que dice el diálogo.</summary>
        public static string TextoDialogo(string descripcion)
            => $"{descripcion}{Environment.NewLine}{Environment.NewLine}" +
               "Se va a dar por ENTREGADO desde la oficina, como si lo hubiera cerrado el repartidor en la parada, y dejará de salir en " +
               "Retrasados y en el manifiesto. Hágalo solo si sabe que se entregó (o se recogió). El motivo queda en la historia del envío.";

        /// <summary>PURA. La fecha que se manda: null si es hoy (la API pone la hora de ahora); si es otro día, ese día.</summary>
        public static DateTime? FechaParaMandar(DateTime? elegida, DateTime ahora)
            => !elegida.HasValue || elegida.Value.Date >= ahora.Date ? (DateTime?)null : elegida.Value.Date;

        public async Task<EstadoEnvioRepartoModel> DarPorEntregado(int envio, int? pedido, string cliente, string contacto, string nombre, DateTime? fechaEnvio)
        {
            if (envio <= 0)
            {
                return null;
            }
            string descripcion = DescripcionEnvio(envio, pedido, cliente, contacto, nombre);
            DateTime ahora = _ahora();
            ResultadoDialogo resultado = await _dialogos.ShowDialogAsync(ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_TITULO, TITULO },
                { ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_MENSAJE, TextoDialogo(descripcion) },
                { ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_HOY, ahora.Date },
                { ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_FECHA_MINIMA, fechaEnvio?.Date }
            });
            if (resultado?.Result != ResultadoBoton.OK)
            {
                return null;
            }
            string motivo = resultado.Parameters?.GetValue<string>(ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_MOTIVO)?.Trim();
            DateTime? fecha = resultado.Parameters?.GetValue<DateTime?>(ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.PARAMETRO_FECHA);
            string noValido = ControlesUsuario.Dialogs.DarPorEntregadoDialogViewModel.MotivoNoValido(motivo, fecha, ahora.Date, fechaEnvio?.Date);
            if (noValido != null)
            {
                _dialogos.ShowError(noValido);
                return null;
            }
            var peticion = new PeticionDarPorEntregadoReparto
            {
                Motivo = motivo,
                FechaEntrega = FechaParaMandar(fecha, ahora),
                ClaveIdempotencia = Guid.NewGuid()
            };
            try
            {
                EstadoEnvioRepartoModel entregado = await _darPorEntregado(envio, peticion);
                string texto = $"{descripcion}: dado por entregado.";
                if (!string.IsNullOrWhiteSpace(entregado?.ResumenEntregaIncompleta))
                {
                    texto += Environment.NewLine + entregado.ResumenEntregaIncompleta.Trim();
                }
                _dialogos.ShowNotification(TITULO, texto);
                return entregado ?? new EstadoEnvioRepartoModel { EnvioId = envio, Estado = "Entregado" };
            }
            catch (Exception ex)
            {
                var api = ex as ApiRepartoException;
                if (api == null || (api.CodigoHttp >= 500 && !api.ServidorSinActualizar))
                {
                    try
                    {
                        _registrarError?.Invoke(ex);
                    }
                    catch
                    {
                        // el registro nunca tapa el error al usuario
                    }
                }
                _dialogos.ShowError(api == null
                    ? $"No se ha podido dar por entregado el envío {envio}:\r{ex.Message}"
                    : api.ServidorSinActualizar && api.CodigoHttp != 503 ? MENSAJE_SERVIDOR_SIN_ACTUALIZAR : ex.Message);
                return null;
            }
        }
    }
}

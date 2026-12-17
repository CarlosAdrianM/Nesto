using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ControlesUsuario.Services
{
    // Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26). La agencia pierde un envío: al cliente se le repone SIN facturar
    // (su factura no se toca) y el coste va a una cuenta de gasto de la agencia; luego se le reclama a la agencia y, si acepta, se le
    // carga lo que acepte. Aquí, lo que llega de la API (api/EnviosAgencias/{id}/Perdido y api/EnviosAgencias/Perdidos), las
    // llamadas y el paso común con los diálogos. Todos los campos son opcionales: lo que falte en el JSON no rompe nada.

    /// <summary>Una línea del envío perdido (GET …/{id}/Perdido).</summary>
    public class LineaEnvioPerdidoModel
    {
        public int NumeroOrden { get; set; }
        public string Producto { get; set; }
        public string Texto { get; set; }
        public int Cantidad { get; set; }
        public decimal? Coste { get; set; }
        public decimal? Disponible { get; set; }
    }

    /// <summary>Un recibo que se retendría hasta que el cliente reciba la reposición.</summary>
    public class EfectoARetenerModel
    {
        public string Documento { get; set; }
        public string Efecto { get; set; }
        public decimal Importe { get; set; }
        public DateTime? Vencimiento { get; set; }

        /// <summary>«Recibo 2 de la factura NV26/001234 (120,50 €, vence el 15/01/27)».</summary>
        public string Texto
        {
            get
            {
                string recibo = string.IsNullOrWhiteSpace(Efecto) ? "Recibo" : $"Recibo {Efecto.Trim()}";
                string documento = string.IsNullOrWhiteSpace(Documento) ? string.Empty : $" de la factura {Documento.Trim()}";
                string vence = Vencimiento.HasValue ? $", vence el {FormatoPerdidos.Fecha(Vencimiento)}" : string.Empty;
                return $"{recibo}{documento} ({FormatoPerdidos.Importe(Importe)}{vence})";
            }
        }
    }

    /// <summary>Lo que dice la API antes de registrar un envío como perdido: GET api/EnviosAgencias/{id}/Perdido.</summary>
    public class EnvioPerdidoPropuestaModel
    {
        public int Envio { get; set; }
        public int? Pedido { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Nombre { get; set; }
        public int Agencia { get; set; }
        public string NombreAgencia { get; set; }
        public bool Registrado { get; set; }
        public bool PuedeRegistrar { get; set; }
        public string MotivoNoPuede { get; set; }
        public List<LineaEnvioPerdidoModel> Lineas { get; set; } = new List<LineaEnvioPerdidoModel>();
        public decimal? Coste { get; set; }
        public decimal? Kilos { get; set; }
        public decimal? PortesEnvio { get; set; }
        public decimal? MaximoReclamable { get; set; }
        /// <summary>Textos o un objeto por factura: se lee lo que venga (<see cref="TextosFacturas"/>).</summary>
        public JToken Facturas { get; set; }
        public List<EfectoARetenerModel> EfectosARetener { get; set; } = new List<EfectoARetenerModel>();
        public string CuentaCoste { get; set; }
        public string NombreCuentaCoste { get; set; }
        public string AgenciaPerdio { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public EnvioPerdidoModel Registro { get; set; }

        /// <summary>Las facturas del envío como texto, vengan como cadenas o como objetos con «Numero», «Factura» o «Documento».</summary>
        public List<string> TextosFacturas
        {
            get
            {
                var textos = new List<string>();
                if (Facturas is JArray lista)
                {
                    foreach (JToken factura in lista)
                    {
                        string texto = factura is JObject objeto
                            ? (string)(objeto.GetValue("Numero", StringComparison.OrdinalIgnoreCase)
                                ?? objeto.GetValue("Factura", StringComparison.OrdinalIgnoreCase)
                                ?? objeto.GetValue("Documento", StringComparison.OrdinalIgnoreCase))
                            : factura.Type == JTokenType.Null ? null : factura.ToString();
                        if (!string.IsNullOrWhiteSpace(texto))
                        {
                            textos.Add(texto.Trim());
                        }
                    }
                }
                else if (Facturas != null && Facturas.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)Facturas))
                {
                    textos.Add(((string)Facturas).Trim());
                }
                return textos;
            }
        }
    }

    /// <summary>Un envío perdido registrado: una fila de GET api/EnviosAgencias/Perdidos.</summary>
    public class EnvioPerdidoModel
    {
        public const string POR_RECLAMAR = "PorReclamar";
        public const string RECLAMADA = "Reclamada";
        public const string ACEPTADA = "Aceptada";
        public const string RECHAZADA = "Rechazada";
        public const string ANULADA = "Anulada";

        public int Envio { get; set; }
        public string Empresa { get; set; }
        public int? Pedido { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Nombre { get; set; }
        public int Agencia { get; set; }
        public string NombreAgencia { get; set; }
        /// <summary>«Reponer» o «Abonar».</summary>
        public string Solucion { get; set; }
        /// <summary>El estado de la reclamación (PorReclamar, Reclamada, Aceptada, Rechazada, Anulada).</summary>
        public string Estado { get; set; }
        /// <summary>Lo mismo que <see cref="Estado"/>, por si la API lo llama así.</summary>
        public string EstadoReclamacion { get; set; }
        public decimal? Coste { get; set; }
        public decimal? Kilos { get; set; }
        public decimal? MaximoLegal { get; set; }
        public decimal? MaximoReclamable { get; set; }
        public decimal? Portes { get; set; }
        public decimal? ImporteAceptado { get; set; }
        public int? NotaReposicion { get; set; }
        public int? AsientoCoste { get; set; }
        public int? AsientoCargo { get; set; }
        public string Rectificativa { get; set; }
        public string Aparecido { get; set; }
        public string Motivo { get; set; }
        public string Usuario { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? FechaRegistro { get; set; }
        public string EstadoReposicion { get; set; }
        public int? EnvioReposicion { get; set; }
        public int? DiasDesdeReclamada { get; set; }
        public decimal? DeduccionPendiente { get; set; }
        public string TextoReclamacion { get; set; }
        public bool PuedeReclamar { get; set; }
        public bool PuedeResolver { get; set; }
        public bool PuedeAparecer { get; set; }

        /// <summary>La fecha del registro, la llame la API «Fecha» o «FechaRegistro».</summary>
        public DateTime? FechaPerdido => Fecha ?? FechaRegistro;
        public string TextoFecha => FormatoPerdidos.Fecha(FechaPerdido);

        /// <summary>El máximo que se puede reclamar (art. 57 y 58 de la Ley 15/2009).</summary>
        public decimal? Maximo => MaximoLegal ?? MaximoReclamable;

        public string TextoCoste => FormatoPerdidos.Importe(Coste);
        public string TextoMaximo => FormatoPerdidos.Importe(Maximo);
        public string TextoAceptado => FormatoPerdidos.Importe(ImporteAceptado);

        public string EstadoDeLaReclamacion => string.IsNullOrWhiteSpace(EstadoReclamacion) ? Estado?.Trim() : EstadoReclamacion.Trim();

        /// <summary>La columna «Reclamación», en claro: «Por reclamar», «Reclamada hace 5 días», «Aceptada», «Rechazada», «Anulada».</summary>
        public string TextoEstadoReclamacion
        {
            get
            {
                switch (EstadoDeLaReclamacion)
                {
                    case POR_RECLAMAR:
                        return "Por reclamar";
                    case RECLAMADA:
                        return !DiasDesdeReclamada.HasValue ? "Reclamada"
                            : DiasDesdeReclamada.Value <= 0 ? "Reclamada hoy"
                            : DiasDesdeReclamada.Value == 1 ? "Reclamada hace 1 día"
                            : $"Reclamada hace {DiasDesdeReclamada.Value} días";
                    case ACEPTADA:
                        return "Aceptada";
                    case RECHAZADA:
                        return "Rechazada";
                    case ANULADA:
                        return "Anulada";
                    default:
                        return EstadoDeLaReclamacion ?? string.Empty;
                }
            }
        }

        /// <summary>«Envío 251300 (pedido 925137)».</summary>
        public string Descripcion => Pedido.HasValue ? $"envío {Envio} (pedido {Pedido})" : $"envío {Envio}";

        public string NombreAgenciaOGenerico => string.IsNullOrWhiteSpace(NombreAgencia) ? "la agencia" : NombreAgencia.Trim();
    }

    /// <summary>Una línea con la cantidad que se repone (o se abona): sin la lista, todas.</summary>
    public class LineaPerdidoPeticion
    {
        public int NumeroOrden { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>POST api/EnviosAgencias/{id}/Perdido.</summary>
    public class RegistrarPerdidoPeticion
    {
        public const string REPONER = "Reponer";
        public const string ABONAR = "Abonar";

        public string Solucion { get; set; } = REPONER;
        /// <summary>Null: todas las líneas del envío, enteras.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public List<LineaPerdidoPeticion> Lineas { get; set; }
        public string Motivo { get; set; }
        public bool RetenerRecibo { get; set; } = true;
        public bool Ensayo { get; set; } = true;
    }

    /// <summary>La respuesta de POST api/EnviosAgencias/{id}/Perdido.</summary>
    public class EnvioPerdidoResultadoModel
    {
        public bool Ensayo { get; set; }
        public int Envio { get; set; }
        public string Solucion { get; set; }
        public int? NotaReposicion { get; set; }
        public int? AsientoCoste { get; set; }
        public decimal? Coste { get; set; }
        public string Rectificativa { get; set; }
        public JToken EfectosRetenidos { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
        public EnvioPerdidoModel Registro { get; set; }
    }

    /// <summary>La respuesta de los pasos de la reclamación (Reclamada, Aceptada, Rechazada, Aparecido): lo que venga.</summary>
    public class PasoPerdidoResultadoModel
    {
        public bool Ensayo { get; set; }
        public string Mensaje { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public EnvioPerdidoModel Registro { get; set; }
    }

    /// <summary>Qué ha pasado con un envío perdido que aparece (POST …/Perdido/Aparecido).</summary>
    public static class QueHaAparecido
    {
        /// <summary>«Aún no se había mandado la reposición»: se anula la nota y se deshace el coste.</summary>
        public const string ANTES_DE_REPONER = "AntesDeReponer";
        /// <summary>«La caja ha vuelto al almacén»: entra el stock y se deshace su coste.</summary>
        public const string HA_VUELTO = "HaVuelto";
        /// <summary>«El cliente tiene las dos»: solo se apunta y se avisa.</summary>
        public const string ENTREGADO = "Entregado";
    }

    /// <summary>Formatos de la pantalla: importes en español con «€» y fechas dd/MM/yy.</summary>
    public static class FormatoPerdidos
    {
        public static readonly CultureInfo ES = CultureInfo.GetCultureInfo("es-ES");

        public static string Importe(decimal? importe) => importe.HasValue ? importe.Value.ToString("N2", ES) + " €" : string.Empty;

        public static string Fecha(DateTime? fecha) => fecha.HasValue ? fecha.Value.ToString("dd/MM/yy", ES) : string.Empty;
    }

    public interface IServicioEnviosPerdidos
    {
        /// <summary>GET api/EnviosAgencias/{id}/Perdido. Lanza <see cref="ApiRepartoException"/> con el Message y el Codigo de la API.</summary>
        Task<EnvioPerdidoPropuestaModel> LeerPropuesta(int envio);
        /// <summary>POST api/EnviosAgencias/{id}/Perdido (con <see cref="RegistrarPerdidoPeticion.Ensayo"/>, solo dice lo que haría).</summary>
        Task<EnvioPerdidoResultadoModel> Registrar(int envio, RegistrarPerdidoPeticion peticion);
        /// <summary>GET api/EnviosAgencias/Perdidos?soloAbiertos=: sin la tabla, la API devuelve una lista vacía.</summary>
        Task<List<EnvioPerdidoModel>> Cargar(bool soloAbiertos);
        Task<PasoPerdidoResultadoModel> Reclamada(int envio, string motivo);
        Task<PasoPerdidoResultadoModel> Aceptada(int envio, decimal importe, bool ensayo);
        Task<PasoPerdidoResultadoModel> Rechazada(int envio, string motivo);
        Task<PasoPerdidoResultadoModel> Aparecido(int envio, string que, string motivo, bool ensayo);
    }

    public class ServicioEnviosPerdidos : IServicioEnviosPerdidos
    {
        public const string MENSAJE_SIN_PERMISO = "Solo Administración, Almacén y Dirección pueden registrar un envío perdido por la agencia y llevar su reclamación.";
        public const string CODIGO_SIN_SCRIPT = "SIN_SCRIPT";

        private readonly IClienteApiFactory _clienteApiFactory;

        public ServicioEnviosPerdidos(IClienteApiFactory clienteApiFactory)
        {
            _clienteApiFactory = clienteApiFactory ?? throw new ArgumentNullException(nameof(clienteApiFactory));
        }

        public static string RutaPerdido(int envio) => $"EnviosAgencias/{envio}/Perdido";
        public static string RutaPerdidos(bool soloAbiertos) => $"EnviosAgencias/Perdidos?soloAbiertos={(soloAbiertos ? "true" : "false")}";
        public static string RutaPaso(int envio, string paso) => $"{RutaPerdido(envio)}/{paso}";

        public Task<EnvioPerdidoPropuestaModel> LeerPropuesta(int envio) => Get<EnvioPerdidoPropuestaModel>(RutaPerdido(envio));

        public Task<EnvioPerdidoResultadoModel> Registrar(int envio, RegistrarPerdidoPeticion peticion)
            => Post<EnvioPerdidoResultadoModel>(RutaPerdido(envio), JsonConvert.SerializeObject(peticion ?? new RegistrarPerdidoPeticion()));

        public async Task<List<EnvioPerdidoModel>> Cargar(bool soloAbiertos)
            => await Get<List<EnvioPerdidoModel>>(RutaPerdidos(soloAbiertos)).ConfigureAwait(false) ?? new List<EnvioPerdidoModel>();

        public Task<PasoPerdidoResultadoModel> Reclamada(int envio, string motivo)
            => Post<PasoPerdidoResultadoModel>(RutaPaso(envio, "Reclamada"), JsonConvert.SerializeObject(new { Motivo = Limpio(motivo) }));

        public Task<PasoPerdidoResultadoModel> Aceptada(int envio, decimal importe, bool ensayo)
            => Post<PasoPerdidoResultadoModel>(RutaPaso(envio, "Aceptada"), JsonConvert.SerializeObject(new { Importe = importe, Ensayo = ensayo }));

        public Task<PasoPerdidoResultadoModel> Rechazada(int envio, string motivo)
            => Post<PasoPerdidoResultadoModel>(RutaPaso(envio, "Rechazada"), JsonConvert.SerializeObject(new { Motivo = Limpio(motivo) }));

        public Task<PasoPerdidoResultadoModel> Aparecido(int envio, string que, string motivo, bool ensayo)
            => Post<PasoPerdidoResultadoModel>(RutaPaso(envio, "Aparecido"), JsonConvert.SerializeObject(new { Que = que, Motivo = Limpio(motivo), Ensayo = ensayo }));

        private static string Limpio(string texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        private async Task<T> Get<T>(string ruta) where T : class
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (HttpResponseMessage respuesta = await client.GetAsync(ruta).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw Excepcion((int)respuesta.StatusCode, cuerpo);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
            }
        }

        private async Task<T> Post<T>(string ruta, string cuerpoPeticion) where T : class
        {
            using (HttpClient client = _clienteApiFactory.Crear())
            using (var contenido = new StringContent(cuerpoPeticion, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage respuesta = await client.PostAsync(ruta, contenido).ConfigureAwait(false))
            {
                string cuerpo = respuesta.Content == null ? string.Empty : await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!respuesta.IsSuccessStatusCode)
                {
                    throw Excepcion((int)respuesta.StatusCode, cuerpo);
                }
                return string.IsNullOrWhiteSpace(cuerpo) ? null : JsonConvert.DeserializeObject<T>(cuerpo);
            }
        }

        /// <summary>PURA. El error de la API (403, 404, 409, 503…) con su Message y su Codigo; ruta que no existe = servidor sin actualizar.</summary>
        public static ApiRepartoException Excepcion(int codigoHttp, string cuerpo)
            => ErroresApiReparto.Excepcion(codigoHttp, cuerpo, MENSAJE_SIN_PERMISO);
    }

    /// <summary>
    /// El paso común de «Perdido por la agencia…» y de la pestaña «Perdidos»: los diálogos, el ensayo y, si trae avisos, la confirmación
    /// antes de hacerlo de verdad. Enseña el resultado o el error (de usted); devuelve True si algo ha cambiado (hay que recargar).
    /// </summary>
    public class GestorEnviosPerdidos
    {
        public const string TITULO_PERDIDO = "Perdido por la agencia";
        public const string TITULO_RECLAMADA = "Ya está reclamado";
        public const string TITULO_ACEPTADA = "La agencia acepta";
        public const string TITULO_RECHAZADA = "La agencia no paga";
        public const string TITULO_APARECIDO = "Ha aparecido";
        public const int LONGITUD_MAXIMA_MOTIVO = 255;

        public const string MENSAJE_SERVIDOR_SIN_ACTUALIZAR = "Los envíos perdidos por la agencia estarán disponibles cuando se actualice el servidor.";
        public const string MENSAJE_SIN_SCRIPT = "Los envíos perdidos por la agencia todavía no están preparados en la base de datos. Avise a Informática.";

        private readonly IServicioEnviosPerdidos _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly Action<Exception> _registrarError;
        private readonly Action<bool> _ocupado;

        public GestorEnviosPerdidos(IServicioEnviosPerdidos servicio, IServicioDialogos dialogos, Action<Exception> registrarError = null, Action<bool> ocupado = null)
        {
            _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
            _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
            _registrarError = registrarError;
            _ocupado = ocupado;
        }

        /// <summary>PURA. El texto para el usuario de un error: el servidor sin el endpoint o sin el script, en claro; si no, el de la API.</summary>
        public static string MensajeError(Exception ex)
        {
            if (ex is ApiRepartoException api)
            {
                if (api.CodigoApi == ServicioEnviosPerdidos.CODIGO_SIN_SCRIPT)
                {
                    return MENSAJE_SIN_SCRIPT;
                }
                if (api.ServidorSinActualizar && (api.CodigoHttp == 404 || api.CodigoHttp == 405 || api.CodigoHttp == 501
                    || api.Message == ErroresApiReparto.MENSAJE_SERVIDOR_SIN_ACTUALIZAR))
                {
                    return MENSAJE_SERVIDOR_SIN_ACTUALIZAR;
                }
            }
            return ex?.Message;
        }

        /// <summary>True si el error es que el servidor todavía no tiene esto (sin el endpoint o sin el script): no es un fallo del sistema.</summary>
        public static bool EsServidorSinPerdidos(Exception ex)
            => ex is ApiRepartoException api && (api.CodigoApi == ServicioEnviosPerdidos.CODIGO_SIN_SCRIPT || api.ServidorSinActualizar);

        /// <summary>PURA. El mensaje y los avisos, uno por línea.</summary>
        public static string ConAvisos(string mensaje, IEnumerable<string> avisos)
        {
            List<string> lista = (avisos ?? Enumerable.Empty<string>()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).ToList();
            if (lista.Count == 0)
            {
                return mensaje ?? string.Empty;
            }
            string avisosTexto = string.Join("\r", lista.Select(a => "• " + a));
            return string.IsNullOrWhiteSpace(mensaje) ? avisosTexto : mensaje.Trim() + "\r\r" + avisosTexto;
        }

        /// <summary>PURA. Lo que se dice al terminar de registrar el envío perdido (con el número de la nota de reposición).</summary>
        public static string TextoRegistrado(int envio, EnvioPerdidoResultadoModel resultado)
        {
            string mensaje = resultado?.Mensaje;
            if (string.IsNullOrWhiteSpace(mensaje))
            {
                if (resultado?.NotaReposicion is int nota && nota > 0)
                {
                    mensaje = $"Registrado el envío {envio} como perdido por la agencia. Se le vuelve a mandar al cliente en la nota de entrega {nota}.";
                }
                else if (!string.IsNullOrWhiteSpace(resultado?.Rectificativa))
                {
                    mensaje = $"Registrado el envío {envio} como perdido por la agencia. Se le ha abonado al cliente con la rectificativa {resultado.Rectificativa.Trim()}.";
                }
                else
                {
                    mensaje = $"Registrado el envío {envio} como perdido por la agencia.";
                }
            }
            else if (resultado?.NotaReposicion is int notaDada && notaDada > 0 && mensaje.IndexOf(notaDada.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) < 0)
            {
                mensaje = mensaje.Trim() + $" Nota de reposición: {notaDada}.";
            }
            return ConAvisos(mensaje, resultado?.Avisos);
        }

        /// <summary>«Perdido por la agencia…»: lee la propuesta, abre el diálogo, ensaya, confirma los avisos y lo registra.</summary>
        public async Task<bool> RegistrarPerdido(int envio)
        {
            if (envio <= 0)
            {
                return false;
            }
            EnvioPerdidoPropuestaModel propuesta;
            try
            {
                _ocupado?.Invoke(true);
                propuesta = await _servicio.LeerPropuesta(envio);
            }
            catch (Exception ex)
            {
                return Fallo(ex, $"No se ha podido leer el envío {envio}:");
            }
            finally
            {
                _ocupado?.Invoke(false);
            }
            if (propuesta == null)
            {
                _dialogos.ShowError($"No se ha encontrado el envío {envio}.");
                return false;
            }
            if (!propuesta.PuedeRegistrar)
            {
                string motivo = string.IsNullOrWhiteSpace(propuesta.MotivoNoPuede)
                    ? (propuesta.Registrado ? $"El envío {envio} ya está registrado como perdido: búsquelo en la pestaña «Perdidos»." : $"El envío {envio} no se puede registrar como perdido.")
                    : propuesta.MotivoNoPuede.Trim();
                _dialogos.ShowNotification(TITULO_PERDIDO, motivo);
                return false;
            }

            ResultadoDialogo eleccion = await _dialogos.ShowDialogAsync(Dialogs.PerdidoAgenciaDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { Dialogs.PerdidoAgenciaDialogViewModel.PARAMETRO_PROPUESTA, propuesta }
            });
            if (eleccion == null || eleccion.Result != ResultadoBoton.OK)
            {
                return false;
            }
            RegistrarPerdidoPeticion peticion = eleccion.Parameters?.ContainsKey(Dialogs.PerdidoAgenciaDialogViewModel.PARAMETRO_PETICION) == true
                ? eleccion.Parameters.GetValue<RegistrarPerdidoPeticion>(Dialogs.PerdidoAgenciaDialogViewModel.PARAMETRO_PETICION)
                : null;
            if (peticion == null)
            {
                return false;
            }

            try
            {
                _ocupado?.Invoke(true);
                peticion.Ensayo = true;
                EnvioPerdidoResultadoModel ensayo = await _servicio.Registrar(envio, peticion);
                if (ensayo?.Avisos != null && ensayo.Avisos.Any(a => !string.IsNullOrWhiteSpace(a)))
                {
                    _ocupado?.Invoke(false);
                    string pregunta = ConAvisos(string.IsNullOrWhiteSpace(ensayo.Mensaje) ? "Antes de registrarlo, tenga en cuenta:" : ensayo.Mensaje, ensayo.Avisos)
                        + "\r\r¿Lo registra como perdido?";
                    if (!_dialogos.ShowConfirmationAnswer(TITULO_PERDIDO, pregunta, true))
                    {
                        return false;
                    }
                    _ocupado?.Invoke(true);
                }
                peticion.Ensayo = false;
                EnvioPerdidoResultadoModel resultado = await _servicio.Registrar(envio, peticion);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_PERDIDO, TextoRegistrado(envio, resultado));
                return true;
            }
            catch (Exception ex)
            {
                return Fallo(ex, $"No se ha podido registrar el envío {envio} como perdido:");
            }
            finally
            {
                _ocupado?.Invoke(false);
            }
        }

        /// <summary>«Ya está reclamado»: confirma y lo apunta.</summary>
        public async Task<bool> Reclamada(EnvioPerdidoModel perdido)
        {
            if (perdido == null || !perdido.PuedeReclamar)
            {
                return false;
            }
            if (!_dialogos.ShowConfirmationAnswer(TITULO_RECLAMADA, $"¿Confirma que ya le ha reclamado a {perdido.NombreAgenciaOGenerico} el {perdido.Descripcion}?"))
            {
                return false;
            }
            return await Paso(TITULO_RECLAMADA, $"No se ha podido apuntar la reclamación del {perdido.Descripcion}:",
                () => _servicio.Reclamada(perdido.Envio, null), $"Queda apuntado que el {perdido.Descripcion} está reclamado a {perdido.NombreAgenciaOGenerico}.");
        }

        /// <summary>«La agencia acepta…»: pide el importe, ensaya, confirma y lo apunta.</summary>
        public async Task<bool> Aceptada(EnvioPerdidoModel perdido)
        {
            if (perdido == null || !perdido.PuedeResolver)
            {
                return false;
            }
            string maximo = perdido.Maximo.HasValue ? $" Como mucho se le puede reclamar {FormatoPerdidos.Importe(perdido.Maximo)}." : string.Empty;
            decimal? importe = _dialogos.GetAmount(TITULO_ACEPTADA,
                $"¿Cuánto paga {perdido.NombreAgenciaOGenerico} por el {perdido.Descripcion}?{maximo} Se le cargará a la agencia como indemnización, sin IVA.");
            if (!importe.HasValue)
            {
                return false;
            }
            if (importe.Value <= 0)
            {
                _dialogos.ShowError("El importe que paga la agencia tiene que ser mayor que cero.");
                return false;
            }
            try
            {
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel ensayo = await _servicio.Aceptada(perdido.Envio, importe.Value, true);
                _ocupado?.Invoke(false);
                string queHara = string.IsNullOrWhiteSpace(ensayo?.Mensaje)
                    ? $"Se apuntará que {perdido.NombreAgenciaOGenerico} paga {FormatoPerdidos.Importe(importe)} por el {perdido.Descripcion}."
                    : ensayo.Mensaje;
                if (!_dialogos.ShowConfirmationAnswer(TITULO_ACEPTADA, ConAvisos(queHara, ensayo?.Avisos) + "\r\r¿Lo apunta?", true))
                {
                    return false;
                }
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel resultado = await _servicio.Aceptada(perdido.Envio, importe.Value, false);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_ACEPTADA, ConAvisos(string.IsNullOrWhiteSpace(resultado?.Mensaje)
                    ? $"Apuntado: {perdido.NombreAgenciaOGenerico} paga {FormatoPerdidos.Importe(importe)} por el {perdido.Descripcion}." : resultado.Mensaje, resultado?.Avisos));
                return true;
            }
            catch (Exception ex)
            {
                return Fallo(ex, $"No se ha podido apuntar lo que paga la agencia por el {perdido.Descripcion}:");
            }
            finally
            {
                _ocupado?.Invoke(false);
            }
        }

        /// <summary>«La agencia no paga…»: pide el motivo y lo apunta.</summary>
        public async Task<bool> Rechazada(EnvioPerdidoModel perdido)
        {
            if (perdido == null || !perdido.PuedeResolver)
            {
                return false;
            }
            ResultadoDialogo pedido = await _dialogos.ShowDialogAsync(Dialogs.MotivoObligatorioDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { Dialogs.MotivoObligatorioDialogViewModel.PARAMETRO_TITULO, TITULO_RECHAZADA },
                { Dialogs.MotivoObligatorioDialogViewModel.PARAMETRO_MENSAJE, $"{perdido.NombreAgenciaOGenerico} no paga el {perdido.Descripcion}. Diga por qué (queda en la reclamación):" },
                { Dialogs.MotivoObligatorioDialogViewModel.PARAMETRO_TEXTO_ACEPTAR, "No paga" },
                { Dialogs.MotivoObligatorioDialogViewModel.PARAMETRO_LONGITUD_MAXIMA, LONGITUD_MAXIMA_MOTIVO }
            });
            if (pedido == null || pedido.Result != ResultadoBoton.OK)
            {
                return false;
            }
            string motivo = pedido.Parameters?.GetValue<string>(Dialogs.MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO)?.Trim();
            if (!Dialogs.MotivoObligatorioDialogViewModel.MotivoValido(motivo, LONGITUD_MAXIMA_MOTIVO))
            {
                return false;
            }
            return await Paso(TITULO_RECHAZADA, $"No se ha podido apuntar que la agencia no paga el {perdido.Descripcion}:",
                () => _servicio.Rechazada(perdido.Envio, motivo), $"Queda apuntado que {perdido.NombreAgenciaOGenerico} no paga el {perdido.Descripcion}.");
        }

        /// <summary>«Ha aparecido…»: qué ha pasado (tres opciones en claro) y el motivo; ensaya, confirma y lo apunta.</summary>
        public async Task<bool> Aparecido(EnvioPerdidoModel perdido)
        {
            if (perdido == null || !perdido.PuedeAparecer)
            {
                return false;
            }
            ResultadoDialogo eleccion = await _dialogos.ShowDialogAsync(Dialogs.AparecidoEnvioPerdidoDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_DESCRIPCION, perdido.Descripcion },
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_NOTA_REPOSICION, perdido.NotaReposicion }
            });
            if (eleccion == null || eleccion.Result != ResultadoBoton.OK)
            {
                return false;
            }
            string que = eleccion.Parameters?.GetValue<string>(Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_QUE);
            string motivo = eleccion.Parameters?.GetValue<string>(Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO)?.Trim();
            if (string.IsNullOrWhiteSpace(que) || string.IsNullOrWhiteSpace(motivo))
            {
                return false;
            }
            try
            {
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel ensayo = await _servicio.Aparecido(perdido.Envio, que, motivo, true);
                _ocupado?.Invoke(false);
                string queHara = string.IsNullOrWhiteSpace(ensayo?.Mensaje) ? Dialogs.AparecidoEnvioPerdidoDialogViewModel.QueSeHara(que) : ensayo.Mensaje;
                if (!_dialogos.ShowConfirmationAnswer(TITULO_APARECIDO, ConAvisos(queHara, ensayo?.Avisos) + "\r\r¿Lo apunta?", true))
                {
                    return false;
                }
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel resultado = await _servicio.Aparecido(perdido.Envio, que, motivo, false);
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(TITULO_APARECIDO, ConAvisos(string.IsNullOrWhiteSpace(resultado?.Mensaje)
                    ? $"Queda apuntado que el {perdido.Descripcion} ha aparecido." : resultado.Mensaje, resultado?.Avisos));
                return true;
            }
            catch (Exception ex)
            {
                return Fallo(ex, $"No se ha podido apuntar que el {perdido.Descripcion} ha aparecido:");
            }
            finally
            {
                _ocupado?.Invoke(false);
            }
        }

        private async Task<bool> Paso(string titulo, string textoError, Func<Task<PasoPerdidoResultadoModel>> llamada, string mensajePorDefecto)
        {
            try
            {
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel resultado = await llamada();
                _ocupado?.Invoke(false);
                _dialogos.ShowNotification(titulo, ConAvisos(string.IsNullOrWhiteSpace(resultado?.Mensaje) ? mensajePorDefecto : resultado.Mensaje, resultado?.Avisos));
                return true;
            }
            catch (Exception ex)
            {
                return Fallo(ex, textoError);
            }
            finally
            {
                _ocupado?.Invoke(false);
            }
        }

        private bool Fallo(Exception ex, string textoError)
        {
            _ocupado?.Invoke(false);
            if (EsServidorSinPerdidos(ex))
            {
                _dialogos.ShowNotification(TITULO_PERDIDO, MensajeError(ex));
                return false;
            }
            Registrar(ex);
            _dialogos.ShowError($"{textoError}\r{MensajeError(ex)}");
            return false;
        }

        private void Registrar(Exception ex)
        {
            if (ex is ApiRepartoException api && api.CodigoHttp > 0 && api.CodigoHttp < 500)
            {
                return; // la API dice que no (403, 409…): no es un error del sistema
            }
            try
            {
                _registrarError?.Invoke(ex);
            }
            catch
            {
                // el registro nunca tapa el error al usuario
            }
        }
    }
}

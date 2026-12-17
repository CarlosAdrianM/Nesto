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
    // (su factura no se toca) y el coste va a GASTO, a la cuenta de la agencia. A la agencia no se le reclama (Carlos, 17/12/26 14:00:
    // no pagan nunca). El coste solo lo ve quien la API diga (VeCoste: Dirección e Informática); a los demás ni se les pinta.
    // Aquí, lo que llega de la API (api/EnviosAgencias/{id}/Perdido y api/EnviosAgencias/Perdidos), las llamadas y el paso común con
    // los diálogos. Todos los campos son opcionales: lo que falte en el JSON no rompe nada.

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
        /// <summary>«El cliente ya no lo quiere: abonárselo». Sin el campo (null), no se puede: primer corte de la API.</summary>
        public bool? PuedeAbonar { get; set; }
        public string MotivoNoPuedeAbonar { get; set; }
        public List<LineaEnvioPerdidoModel> Lineas { get; set; } = new List<LineaEnvioPerdidoModel>();
        /// <summary>Solo con <see cref="VeCoste"/>: a los demás la API no lo manda.</summary>
        public decimal? Coste { get; set; }
        /// <summary>La API dice si quien pregunta puede ver el coste (Dirección e Informática). Sin el campo, no.</summary>
        public bool VeCoste { get; set; }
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
        /// <summary>Solo con <see cref="VeCoste"/>: a los demás la API no lo manda.</summary>
        public decimal? Coste { get; set; }
        public bool VeCoste { get; set; }
        public int? NotaReposicion { get; set; }
        public int? AsientoCoste { get; set; }
        public string Rectificativa { get; set; }
        public string Aparecido { get; set; }
        public string Motivo { get; set; }
        public string Usuario { get; set; }
        public DateTime? Fecha { get; set; }
        public DateTime? FechaRegistro { get; set; }
        /// <summary>La reposición y cómo va, en claro (lo escribe la API).</summary>
        public string EstadoReposicion { get; set; }
        public int? EnvioReposicion { get; set; }
        public bool PuedeAparecer { get; set; }
        /// <summary>«La caja ha vuelto al almacén». Sin el campo (null), no se puede: primer corte de la API.</summary>
        public bool? PuedeHaVuelto { get; set; }
        public string MotivoNoPuedeHaVuelto { get; set; }
        /// <summary>Las líneas perdidas: una lista de objetos o el JSON en una cadena (<see cref="LineasPerdidas"/>).</summary>
        public JToken Lineas { get; set; }

        /// <summary>La fecha del registro, la llame la API «Fecha» o «FechaRegistro».</summary>
        public DateTime? FechaPerdido => Fecha ?? FechaRegistro;
        public string TextoFecha => FormatoPerdidos.Fecha(FechaPerdido);

        /// <summary>El coste solo si la API dice que se puede ver y lo trae; si no, vacío (ni «0,00 €»).</summary>
        public decimal? CosteVisible => VeCoste ? Coste : null;
        public string TextoCoste => FormatoPerdidos.Importe(CosteVisible);

        public string TextoAsiento => AsientoCoste.HasValue && AsientoCoste.Value > 0 ? AsientoCoste.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;

        /// <summary>«envío 251300 (pedido 925137)».</summary>
        public string Descripcion => Pedido.HasValue ? $"envío {Envio} (pedido {Pedido})" : $"envío {Envio}";

        public string NombreAgenciaOGenerico => string.IsNullOrWhiteSpace(NombreAgencia) ? "la agencia" : NombreAgencia.Trim();

        /// <summary>Las líneas que se perdieron, vengan como lista o como JSON en una cadena; vacía si no vienen o no se entienden.</summary>
        public List<LineaEnvioPerdidoModel> LineasPerdidas
        {
            get
            {
                try
                {
                    JToken token = Lineas;
                    if (token != null && token.Type == JTokenType.String)
                    {
                        string texto = (string)token;
                        token = string.IsNullOrWhiteSpace(texto) ? null : JToken.Parse(texto);
                    }
                    return token is JArray lista
                        ? lista.OfType<JObject>().Select(o => o.ToObject<LineaEnvioPerdidoModel>()).Where(l => l != null).ToList()
                        : new List<LineaEnvioPerdidoModel>();
                }
                catch (Exception ex) when (ex is JsonException || ex is ArgumentException || ex is FormatException || ex is InvalidCastException)
                {
                    return new List<LineaEnvioPerdidoModel>();
                }
            }
        }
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
        public bool VeCoste { get; set; }
        public string Rectificativa { get; set; }
        public JToken EfectosRetenidos { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        public string Mensaje { get; set; }
        public EnvioPerdidoModel Registro { get; set; }
    }

    /// <summary>La respuesta de «Ha aparecido» (POST …/Perdido/Aparecido): lo que venga.</summary>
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

        /// <summary>Lo que se dice bajo una opción que la API aún no admite (o no dice si admite).</summary>
        public const string TEXTO_TODAVIA_NO_SE_PUEDE = "Todavía no se puede hacer desde aquí: hágalo como hasta ahora.";

        /// <summary>PURA. Null si la opción se puede; si no (false o sin el campo), el motivo de la API o el texto por defecto.</summary>
        public static string MotivoNoPuede(bool? puede, string motivo)
            => puede == true ? null : string.IsNullOrWhiteSpace(motivo) ? TEXTO_TODAVIA_NO_SE_PUEDE : motivo.Trim();
    }

    public interface IServicioEnviosPerdidos
    {
        /// <summary>GET api/EnviosAgencias/{id}/Perdido. Lanza <see cref="ApiRepartoException"/> con el Message y el Codigo de la API.</summary>
        Task<EnvioPerdidoPropuestaModel> LeerPropuesta(int envio);
        /// <summary>POST api/EnviosAgencias/{id}/Perdido (con <see cref="RegistrarPerdidoPeticion.Ensayo"/>, solo dice lo que haría).</summary>
        Task<EnvioPerdidoResultadoModel> Registrar(int envio, RegistrarPerdidoPeticion peticion);
        /// <summary>GET api/EnviosAgencias/Perdidos?soloAbiertos=: sin la tabla, la API devuelve una lista vacía.</summary>
        Task<List<EnvioPerdidoModel>> Cargar(bool soloAbiertos);
        /// <summary>POST api/EnviosAgencias/{id}/Perdido/Aparecido { Que, Lineas (null = todas), Motivo, Ensayo }.</summary>
        Task<PasoPerdidoResultadoModel> Aparecido(int envio, string que, List<LineaPerdidoPeticion> lineas, string motivo, bool ensayo);
    }

    public class ServicioEnviosPerdidos : IServicioEnviosPerdidos
    {
        public const string MENSAJE_SIN_PERMISO = "Solo Administración, Almacén y Dirección pueden registrar un envío perdido por la agencia.";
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

        public Task<PasoPerdidoResultadoModel> Aparecido(int envio, string que, List<LineaPerdidoPeticion> lineas, string motivo, bool ensayo)
            => Post<PasoPerdidoResultadoModel>(RutaPaso(envio, "Aparecido"), CuerpoAparecido(que, lineas, motivo, ensayo));

        /// <summary>PURA. Sin líneas (null), no se mandan: todas.</summary>
        public static string CuerpoAparecido(string que, List<LineaPerdidoPeticion> lineas, string motivo, bool ensayo)
        {
            var cuerpo = new JObject { ["Que"] = que };
            if (lineas != null)
            {
                cuerpo["Lineas"] = JArray.FromObject(lineas);
            }
            cuerpo["Motivo"] = Limpio(motivo);
            cuerpo["Ensayo"] = ensayo;
            return cuerpo.ToString(Formatting.None);
        }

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
    /// El paso común de «Perdido por la agencia…» y de «Ha aparecido…» de la pestaña «Perdidos»: los diálogos, el ensayo y, si trae avisos
    /// (o siempre, en «Ha aparecido»), la confirmación antes de hacerlo de verdad. Enseña el resultado o el error (de usted); devuelve True si algo ha cambiado (hay que recargar).
    /// </summary>
    public class GestorEnviosPerdidos
    {
        public const string TITULO_PERDIDO = "Perdido por la agencia";
        public const string TITULO_APARECIDO = "Ha aparecido";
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

        /// <summary>
        /// «Ha aparecido…»: qué ha pasado (tres opciones en claro), con «La caja ha vuelto al almacén» las líneas y cantidades que han vuelto
        /// (por defecto, todas) y el motivo; ensaya, confirma y lo apunta. Las líneas salen de la fila o, si no las trae, de GET …/Perdido.
        /// </summary>
        public async Task<bool> Aparecido(EnvioPerdidoModel perdido)
        {
            if (perdido == null || !perdido.PuedeAparecer)
            {
                return false;
            }
            List<LineaEnvioPerdidoModel> lineas = perdido.LineasPerdidas;
            if (lineas.Count == 0)
            {
                try
                {
                    lineas = (await _servicio.LeerPropuesta(perdido.Envio))?.Lineas?.Where(l => l != null).ToList() ?? new List<LineaEnvioPerdidoModel>();
                }
                catch (Exception ex)
                {
                    // Sin líneas se puede seguir: «ha vuelto» irá con todas
                    Registrar(ex);
                    lineas = new List<LineaEnvioPerdidoModel>();
                }
            }
            ResultadoDialogo eleccion = await _dialogos.ShowDialogAsync(Dialogs.AparecidoEnvioPerdidoDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_DESCRIPCION, perdido.Descripcion },
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_NOTA_REPOSICION, perdido.NotaReposicion },
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_LINEAS, lineas },
                { Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO_NO_HA_VUELTO, FormatoPerdidos.MotivoNoPuede(perdido.PuedeHaVuelto, perdido.MotivoNoPuedeHaVuelto) }
            });
            if (eleccion == null || eleccion.Result != ResultadoBoton.OK)
            {
                return false;
            }
            string que = eleccion.Parameters?.GetValue<string>(Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_QUE);
            string motivo = eleccion.Parameters?.GetValue<string>(Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_MOTIVO)?.Trim();
            List<LineaPerdidoPeticion> elegidas = eleccion.Parameters?.GetValue<List<LineaPerdidoPeticion>>(Dialogs.AparecidoEnvioPerdidoDialogViewModel.PARAMETRO_LINEAS_ELEGIDAS);
            if (string.IsNullOrWhiteSpace(que) || string.IsNullOrWhiteSpace(motivo))
            {
                return false;
            }
            if (que != QueHaAparecido.HA_VUELTO)
            {
                elegidas = null;
            }
            try
            {
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel ensayo = await _servicio.Aparecido(perdido.Envio, que, elegidas, motivo, true);
                _ocupado?.Invoke(false);
                string queHara = string.IsNullOrWhiteSpace(ensayo?.Mensaje) ? Dialogs.AparecidoEnvioPerdidoDialogViewModel.QueSeHara(que) : ensayo.Mensaje;
                if (!_dialogos.ShowConfirmationAnswer(TITULO_APARECIDO, ConAvisos(queHara, ensayo?.Avisos) + "\r\r¿Lo apunta?", true))
                {
                    return false;
                }
                _ocupado?.Invoke(true);
                PasoPerdidoResultadoModel resultado = await _servicio.Aparecido(perdido.Envio, que, elegidas, motivo, false);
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

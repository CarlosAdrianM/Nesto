using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cliente.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>NestoAPI#591: eventos y señales por API (patrón CodigosPostalesService del mismo módulo).</summary>
    public class EventosService : IEventosService
    {
        private readonly IConfiguracion configuracion;
        private readonly IServicioAutenticacion _servicioAutenticacion;
        private readonly IClienteApiFactory _clienteApiFactory;

        public EventosService(IConfiguracion configuracion, IServicioAutenticacion servicioAutenticacion, IClienteApiFactory clienteApiFactory)
        {
            this.configuracion = configuracion;
            _servicioAutenticacion = servicioAutenticacion;
            _clienteApiFactory = clienteApiFactory;
        }

        public async Task<List<EventoModel>> LeerEventos(bool soloActivos)
        {
            string body = await Enviar(c => c.GetAsync($"Eventos?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&soloActivos={soloActivos.ToString().ToLowerInvariant()}"),
                "No se pudieron cargar los eventos");
            return JsonConvert.DeserializeObject<List<EventoModel>>(body) ?? new List<EventoModel>();
        }

        public async Task<EventoModel> GuardarEvento(EventoModel evento)
        {
            evento.Empresa ??= Constantes.Empresas.EMPRESA_DEFECTO;
            string body = await Enviar(c => evento.Id > 0
                    ? c.PutAsync($"Eventos/{evento.Id}", Json(evento))
                    : c.PostAsync("Eventos", Json(evento)),
                "No se pudo guardar el evento");
            return JsonConvert.DeserializeObject<EventoModel>(body);
        }

        public async Task<List<SenalEventoModel>> LeerSenales(string estado, int? eventoId)
        {
            string url = $"Eventos/Senales?empresa={Constantes.Empresas.EMPRESA_DEFECTO}";
            if (!string.IsNullOrWhiteSpace(estado))
            {
                url += $"&estado={Uri.EscapeDataString(estado)}";
            }
            if (eventoId.HasValue)
            {
                url += $"&eventoId={eventoId.Value}";
            }
            string body = await Enviar(c => c.GetAsync(url), "No se pudieron cargar las señales de los eventos");
            return JsonConvert.DeserializeObject<List<SenalEventoModel>>(body) ?? new List<SenalEventoModel>();
        }

        public async Task<List<SenalEventoModel>> LeerSenalesCliente(string cliente)
        {
            string body = await Enviar(c => c.GetAsync(
                    $"Eventos/Senales/Cliente?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&cliente={Uri.EscapeDataString(cliente?.Trim() ?? string.Empty)}"),
                "No se pudieron cargar las señales del cliente");
            return JsonConvert.DeserializeObject<List<SenalEventoModel>>(body) ?? new List<SenalEventoModel>();
        }

        public async Task<SenalEventoModel> MarcarSenal(int eventoId, MarcarSenalEventoModel peticion)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/{eventoId}/Senales", Json(peticion)), "No se pudo marcar la señal");
            return JsonConvert.DeserializeObject<SenalEventoModel>(body);
        }

        public async Task QuitarSenal(int id)
        {
            _ = await Enviar(c => c.DeleteAsync($"Eventos/Senales/{id}"), "No se pudo quitar la señal");
        }

        // ---------------- Nesto#517: inscripciones ----------------

        public async Task<List<InscripcionEventoModel>> LeerInscripciones(int eventoId)
        {
            string body = await Enviar(c => c.GetAsync($"Eventos/{eventoId}/Inscripciones"),
                "No se pudieron cargar los inscritos del evento", vacioSiApiVieja: true);
            return Lista<InscripcionEventoModel>(body);
        }

        public async Task<List<InscripcionEventoModel>> LeerInscripcionesCliente(string empresa, string cliente)
        {
            string body = await Enviar(c => c.GetAsync(UrlInscripcionesCliente(empresa, cliente)),
                "No se pudieron cargar las inscripciones del cliente", vacioSiApiVieja: true);
            return Lista<InscripcionEventoModel>(body);
        }

        /// <summary>«Clientes/1/15191/Inscripciones» (sin empresa, la de por defecto).</summary>
        public static string UrlInscripcionesCliente(string empresa, string cliente)
        {
            string empresaUrl = Uri.EscapeDataString(string.IsNullOrWhiteSpace(empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim());
            string clienteUrl = Uri.EscapeDataString(cliente?.Trim() ?? string.Empty);
            return $"Clientes/{empresaUrl}/{clienteUrl}/Inscripciones";
        }

        public async Task<InscripcionEventoModel> Inscribir(int eventoId, InscribirEventoModel peticion)
        {
            peticion.Empresa ??= Constantes.Empresas.EMPRESA_DEFECTO;
            string body = await Enviar(c => c.PostAsync($"Eventos/{eventoId}/Inscripciones", Json(peticion)), "No se pudo inscribir al cliente");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> AnularInscripcion(int id)
        {
            string body = await Enviar(c => c.DeleteAsync($"Eventos/Inscripciones/{id}"), "No se pudo anular la inscripción");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> AnularInscripcion(int id, bool anularEnlace)
        {
            if (!anularEnlace)
            {
                return await AnularInscripcion(id);
            }
            // Carlos 16/12/26: el 409 (lo acaban de pagar) llega con el mensaje de la API tal cual. Una API anterior ignora el parámetro.
            string body = await Enviar(c => c.DeleteAsync($"Eventos/Inscripciones/{id}?anularEnlace=true"), "No se pudo anular la inscripción",
                mensajeTalCual: true);
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> MarcarPagada(int id, MarcarPagoInscripcionModel peticion)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/Inscripciones/{id}/Pago", Json(peticion)),
                "No se pudo marcar la inscripción como pagada");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> CambiarFormaPago(int id, CambiarFormaPagoModel peticion)
        {
            string body = await Enviar(c => c.PutAsync($"Eventos/Inscripciones/{id}/FormaPago", Json(peticion)),
                "No se pudo cambiar la forma de pago", mensajeTalCual: true);
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public Task<List<InscripcionEventoModel>> PasarLista(int eventoId, IEnumerable<int> asistentes)
            => PasarLista(eventoId, asistentes, confirmar: false);

        public async Task<List<InscripcionEventoModel>> PasarLista(int eventoId, IEnumerable<int> asistentes, bool confirmar)
        {
            var peticion = new AsistenciaEventoModel { Asistentes = new List<int>(asistentes ?? Array.Empty<int>()), Confirmar = confirmar };
            // NestoAPI#908: el 409 LISTA_SIN_ASISTENTES es una pregunta (la hace el ViewModel); el 400 LISTA_EVENTO_ONLINE y lo
            // demás, con el mensaje de la API tal cual (ya dice de usted qué pasa).
            string body = await Enviar(c => c.PostAsync($"Eventos/{eventoId}/Asistencia", Json(peticion)), "No se pudo guardar la lista de asistencia",
                mensajeTalCual: true, alFallar: (estado, cuerpo) => estado == 409 ? ListaSinAsistentesException.DesdeRespuesta(cuerpo) : null);
            return Lista<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> FacturarCurso(int id)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/Inscripciones/{id}/Facturar", Json(new { })), "No se pudo facturar el curso");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<ResultadoCursoACuponModel> PasarCursoACupon(int id, bool ensayo)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/Inscripciones/{id}/PasarCursoACupon?ensayo={(ensayo ? "true" : "false")}", Json(new { })),
                ensayo ? "No se pudo preparar el paso del curso a cupón con IVA" : "No se pudo pasar el curso a cupón con IVA",
                alFallar: ErrorCursoACupon);
            return string.IsNullOrWhiteSpace(body) ? null : JsonConvert.DeserializeObject<ResultadoCursoACuponModel>(body);
        }

        /// <summary>
        /// Carlos 02/12/26: los errores de «Pasar el curso a cupón» (403 sin permiso, 404, 409 no procede, 503 sin el script, 400 fallo
        /// de un paso) traen un mensaje de usted que se enseña tal cual. Null (y el tratamiento de siempre) sin mensaje o si es la API
        /// de antes, que no tiene la ruta.
        /// </summary>
        internal static Exception ErrorCursoACupon(int estado, string body)
        {
            if (EsApiSinLaRuta(estado, body))
            {
                return new Exception("La API todavía no permite pasar el curso a cupón con IVA. Avise a Informática.");
            }
            string mensaje = string.IsNullOrWhiteSpace(body) ? null : ExtraerMensaje(body)?.Trim();
            if (string.IsNullOrEmpty(mensaje) || mensaje.IndexOf("Authorization has been denied", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return null;
            }
            return new Exception(mensaje);
        }

        public async Task<ProductoCursoModel> LeerProductoCurso(string producto)
        {
            if (string.IsNullOrWhiteSpace(producto))
            {
                return null;
            }
            string body = await Enviar(c => c.GetAsync(
                    $"Productos?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&id={Uri.EscapeDataString(producto.Trim())}"),
                "No se pudo leer la referencia del curso", vacioSiNoExiste: true);
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }
            ProductoCursoModel leido = JsonConvert.DeserializeObject<ProductoCursoModel>(body);
            // El grupo no viene en el DTO de la plantilla: se lee de la ficha (sin la parte cara de fichaCompleta).
            string ficha = await Enviar(c => c.GetAsync(
                    $"Productos?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&id={Uri.EscapeDataString(producto.Trim())}&fichaCompleta=false"),
                "No se pudo leer el grupo de la referencia del curso", vacioSiNoExiste: true);
            if (!string.IsNullOrWhiteSpace(ficha))
            {
                leido.Grupo = Newtonsoft.Json.Linq.JObject.Parse(ficha)["Grupo"]?.ToString()?.Trim();
            }
            return leido;
        }

        public async Task<List<ProductoCursoModel>> BuscarProductoRequerido(string texto)
        {
            List<ProductoCursoModel> encontrados = new();
            if (string.IsNullOrWhiteSpace(texto))
            {
                return encontrados;
            }
            string limpio = texto.Trim();
            ProductoCursoModel porReferencia = await LeerProductoCurso(limpio);
            if (porReferencia != null)
            {
                encontrados.Add(porReferencia);
                return encontrados;
            }
            // Como ServicioProducto (NestoAPI#605): mira TODOS los códigos de barras; un 404 (API sin el endpoint) = ninguno.
            // Nesto#647: la ruta y la lectura son las del núcleo común; el tratamiento de errores, el de esta pantalla.
            string body = await Enviar(c => c.GetAsync(
                    ControlesUsuario.Services.ElectorProductoCodigoBarras.RutaPorCodigoBarras(limpio, Constantes.Empresas.EMPRESA_DEFECTO)),
                "No se pudo buscar el código de barras", vacioSiNoExiste: true);
            foreach (ControlesUsuario.Models.ProductoCodigoBarrasDuplicado fila in
                     ControlesUsuario.Services.ElectorProductoCodigoBarras.LeerCandidatosPorCodigoBarras(body))
            {
                encontrados.Add(new ProductoCursoModel { Producto = fila.Producto, Nombre = fila.Nombre });
            }
            return encontrados;
        }

        public async Task<ProductoCursoCreadoModel> CrearProductoCurso(int eventoId, string modalidad)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/{eventoId}/ProductoCurso",
                Json(new CrearProductoCursoModel { Modalidad = modalidad })), "No se pudo crear la referencia del curso");
            return JsonConvert.DeserializeObject<ProductoCursoCreadoModel>(body);
        }

        // ---------------- NestoAPI#690 ----------------

        public async Task<InscripcionEventoModel> ConfirmarAsistencia(int id, string respuesta)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/Inscripciones/{id}/ConfirmarAsistencia",
                Json(new ConfirmarAsistenciaModel { Respuesta = respuesta })), "No se pudo apuntar la respuesta del cliente");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<EventoModel> SubirImagen(int eventoId, string ruta)
        {
            byte[] bytes = await File.ReadAllBytesAsync(ruta);
            string body = await Enviar(c =>
            {
                var contenido = new MultipartFormDataContent();
                var fichero = new ByteArrayContent(bytes);
                fichero.Headers.ContentType = new MediaTypeHeaderValue(TipoImagen(ruta));
                contenido.Add(fichero, "fichero", Path.GetFileName(ruta));
                return c.PostAsync($"Eventos/{eventoId}/Imagen", contenido);
            }, "No se pudo subir la imagen del evento");
            return JsonConvert.DeserializeObject<EventoModel>(body);
        }

        public async Task BorrarImagen(int eventoId)
        {
            _ = await Enviar(c => c.DeleteAsync($"Eventos/{eventoId}/Imagen"), "No se pudo quitar la imagen del evento");
        }

        // ---------------- Sugerencia 1332: dosier del evento ----------------

        public async Task<DosierEventoModel> SubirDosier(int eventoId, string ruta, bool reenviar = false)
        {
            byte[] bytes = await File.ReadAllBytesAsync(ruta);
            string body = await Enviar(c =>
            {
                var contenido = new MultipartFormDataContent();
                var fichero = new ByteArrayContent(bytes);
                fichero.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
                contenido.Add(fichero, "fichero", Path.GetFileName(ruta));
                return c.PostAsync($"Eventos/{eventoId}/Dosier" + (reenviar ? "?reenviar=true" : string.Empty), contenido);
            }, "No se pudo subir el dosier del evento", mensajeTalCual: true);
            return JsonConvert.DeserializeObject<DosierEventoModel>(body);
        }

        public async Task<byte[]> DescargarDosier(int eventoId)
        {
            using HttpClient client = _clienteApiFactory.Crear();
            client.BaseAddress = new Uri(configuracion.servidorAPI);
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }
            HttpResponseMessage response = await client.GetAsync($"Eventos/{eventoId}/Dosier");
            if ((int)response.StatusCode == 404)
            {
                return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception(MensajeError((int)response.StatusCode, await response.Content.ReadAsStringAsync(), "No se pudo abrir el dosier del evento", talCual: true));
            }
            return await response.Content.ReadAsByteArrayAsync();
        }

        public async Task BorrarDosier(int eventoId)
        {
            _ = await Enviar(c => c.DeleteAsync($"Eventos/{eventoId}/Dosier"), "No se pudo quitar el dosier del evento",
                vacioSiNoExiste: true, mensajeTalCual: true);
        }

        /// <summary>El tipo MIME por la extensión (la API acepta PNG, JPEG, GIF y WebP).</summary>
        public static string TipoImagen(string ruta)
        {
            switch (Path.GetExtension(ruta ?? string.Empty).ToLowerInvariant())
            {
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                default: return "application/octet-stream";
            }
        }

        // ---------------- Nesto#545 (NestoAPI#692) ----------------

        public async Task<List<string>> LeerReclamos(int eventoId)
        {
            string body = await Enviar(c => c.GetAsync($"Eventos/{eventoId}/Reclamos"),
                "No se pudieron cargar los reclamos para anunciar el evento", vacioSiApiVieja: true);
            return Lista<string>(body);
        }

        public async Task<AnuncioEventoModel> Anunciar(int eventoId, bool otraVez, string reclamo)
        {
            string body = await Enviar(c => c.PostAsync(UrlAnunciar(eventoId, otraVez),
                    Json(new AnunciarEventoModel { Reclamo = string.IsNullOrWhiteSpace(reclamo) ? null : reclamo.Trim() })),
                "No se pudo anunciar el evento");
            return JsonConvert.DeserializeObject<AnuncioEventoModel>(body);
        }

        /// <summary>«Eventos/12/Anunciar» o «Eventos/12/Anunciar?otraVez=true».</summary>
        public static string UrlAnunciar(int eventoId, bool otraVez) =>
            $"Eventos/{eventoId}/Anunciar" + (otraVez ? "?otraVez=true" : string.Empty);

        // ---------------- NestoAPI#615 ----------------

        public async Task<List<PropuestaSenalModel>> LeerPropuestas()
        {
            string body = await Enviar(c => c.GetAsync($"Eventos/Senales/Propuestas?empresa={Constantes.Empresas.EMPRESA_DEFECTO}"),
                "No se pudieron cargar las señales propuestas", vacioSiApiVieja: true);
            return body.Length == 0 ? null : Lista<PropuestaSenalModel>(body);
        }

        public async Task<List<PropuestaSenalModel>> BuscarPropuestas(int? dias)
        {
            string body = await Enviar(c => c.PostAsync("Eventos/Senales/Propuestas/Buscar",
                    Json(new { Empresa = Constantes.Empresas.EMPRESA_DEFECTO, Dias = dias })),
                "No se pudieron buscar las señales", vacioSiApiVieja: true);
            return body.Length == 0 ? null : Lista<PropuestaSenalModel>(body);
        }

        public async Task<SenalEventoModel> ConfirmarPropuesta(int id)
        {
            string body = await Enviar(c => c.PostAsync($"Eventos/Senales/Propuestas/{id}/Confirmar", Json(new { })), "No se pudo confirmar la señal");
            return JsonConvert.DeserializeObject<SenalEventoModel>(body);
        }

        public async Task DescartarPropuesta(int id)
        {
            _ = await Enviar(c => c.PostAsync($"Eventos/Senales/Propuestas/{id}/Descartar", Json(new { })), "No se pudo descartar la propuesta");
        }

        // ---------------- Nesto#566 (NestoAPI#731) ----------------

        public async Task<List<PersonaContactoEventoModel>> LeerPersonasContacto(string empresa, string cliente, string contacto)
        {
            string body = await Enviar(c => c.GetAsync(UrlPersonasContacto(empresa, cliente, contacto)),
                "No se pudieron cargar las personas de contacto del cliente", vacioSiApiVieja: true);
            return Lista<PersonaContactoEventoModel>(body);
        }

        /// <summary>«Eventos/PersonasContacto?empresa=1&amp;cliente=15191&amp;contacto=0» (sin contacto, las de todas las direcciones).</summary>
        public static string UrlPersonasContacto(string empresa, string cliente, string contacto)
        {
            string empresaUrl = Uri.EscapeDataString(string.IsNullOrWhiteSpace(empresa) ? Constantes.Empresas.EMPRESA_DEFECTO : empresa.Trim());
            string url = $"Eventos/PersonasContacto?empresa={empresaUrl}&cliente={Uri.EscapeDataString(cliente?.Trim() ?? string.Empty)}";
            if (!string.IsNullOrWhiteSpace(contacto))
            {
                url += $"&contacto={Uri.EscapeDataString(contacto.Trim())}";
            }
            return url;
        }

        public async Task<InscripcionEventoModel> CambiarPersonaContacto(int id, string numeroPersona)
        {
            string body = await Enviar(c => c.PutAsync($"Eventos/Inscripciones/{id}/PersonaContacto",
                    Json(new CambiarPersonaContactoModel { PersonaContacto = string.IsNullOrWhiteSpace(numeroPersona) ? null : numeroPersona.Trim() })),
                "No se pudo cambiar la persona que asiste");
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> CambiarAsistentes(int id, int asistentes)
        {
            // Nesto#614: el mensaje de la API («solo quedan 1 plaza libre…», «ha comprado 1 unidad…») ya dice qué pasa; tal cual.
            string body = await Enviar(c => c.PutAsync($"Eventos/Inscripciones/{id}/Asistentes",
                    Json(new CambiarAsistentesInscripcionModel { Asistentes = asistentes })),
                "No se pudo cambiar el número de asistentes", mensajeTalCual: true);
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<InscripcionEventoModel> CambiarFormaAsistencia(int id, string formaAsistencia)
        {
            // Nesto#626: el mensaje de la API («no es un evento mixto», «falta lanzar el script…») ya dice qué pasa; tal cual.
            string body = await Enviar(c => c.PutAsync($"Eventos/Inscripciones/{id}/FormaAsistencia",
                    Json(new CambiarFormaAsistenciaInscripcionModel
                    {
                        FormaAsistencia = string.IsNullOrWhiteSpace(formaAsistencia) ? null : formaAsistencia.Trim()
                    })),
                "No se pudo apuntar si viene presencial u online", mensajeTalCual: true);
            return JsonConvert.DeserializeObject<InscripcionEventoModel>(body);
        }

        public async Task<DatosTransferenciaInscripcionModel> LeerDatosTransferencia(int id)
        {
            // Nesto#649: con una API sin la ruta (aún sin NestoAPI#887), null; los demás errores, con el mensaje de la API tal cual
            string body = await Enviar(c => c.GetAsync($"Eventos/Inscripciones/{id}/DatosTransferencia"),
                "No se pudieron leer los datos de transferencia", vacioSiApiVieja: true, mensajeTalCual: true);
            return string.IsNullOrWhiteSpace(body) ? null : JsonConvert.DeserializeObject<DatosTransferenciaInscripcionModel>(body);
        }

        private static List<T> Lista<T>(string body) =>
            string.IsNullOrWhiteSpace(body) ? new List<T>() : JsonConvert.DeserializeObject<List<T>>(body) ?? new List<T>();

        /// <param name="vacioSiApiVieja">Nesto#517: con una API sin la ruta (el 404 de Web API) devuelve "" en vez de fallar.</param>
        /// <param name="vacioSiNoExiste">Cualquier 404 devuelve "" (lo que se busca no existe).</param>
        private async Task<string> Enviar(Func<HttpClient, Task<HttpResponseMessage>> llamada, string mensajeError,
            bool vacioSiApiVieja = false, bool vacioSiNoExiste = false, bool mensajeTalCual = false,
            Func<int, string, Exception> alFallar = null)
        {
            using HttpClient client = _clienteApiFactory.Crear();
            client.BaseAddress = new Uri(configuracion.servidorAPI);
            if (!await _servicioAutenticacion.ConfigurarAutorizacion(client))
            {
                throw new UnauthorizedAccessException("No se pudo configurar la autorización");
            }
            HttpResponseMessage response = await llamada(client);
            string body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                int estado = (int)response.StatusCode;
                // NestoAPI#908: una respuesta con código propio (p. ej. la pregunta de la lista sin nadie marcado)
                Exception propia = alFallar?.Invoke(estado, body);
                if (propia != null)
                {
                    throw propia;
                }
                bool apiVieja = EsApiSinLaRuta(estado, body);
                if (estado == 404 && (vacioSiNoExiste || (vacioSiApiVieja && apiVieja)))
                {
                    return string.Empty;
                }
                if (apiVieja)
                {
                    throw new Exception($"{mensajeError}: la API todavía no tiene las inscripciones a eventos. Avise a Informática.");
                }
                throw new Exception(MensajeError(estado, body, mensajeError, mensajeTalCual));
            }
            return body;
        }

        /// <summary>
        /// El texto del error de la API. NestoAPI#741: un 403 (p. ej. «Solo puede inscribir a sus clientes…») se enseña tal
        /// cual, que ya dice de usted qué pasa y qué hacer; el resto, con delante qué no se pudo hacer.
        /// </summary>
        /// <param name="talCual">Nesto#614: el mensaje de la API sin nada delante (si lo hay), también en un 400.</param>
        internal static string MensajeError(int estado, string body, string mensajeError, bool talCual = false)
        {
            string mensaje = string.IsNullOrWhiteSpace(body) ? null : ExtraerMensaje(body)?.Trim();
            if (talCual && !string.IsNullOrEmpty(mensaje) && estado >= 400 && estado < 500)
            {
                return mensaje;
            }
            if (estado == 403 || estado == 401)
            {
                // Nesto#619: la pantalla de eventos es para todos; lo que no puede hacer cada uno lo dice la API (de usted).
                // Sin su mensaje (o con el genérico en inglés de Web API), «No tiene permiso para guardar el evento.».
                bool sinMensajeUtil = string.IsNullOrEmpty(mensaje)
                    || mensaje.IndexOf("Authorization has been denied", StringComparison.OrdinalIgnoreCase) >= 0;
                return sinMensajeUtil ? SinPermisoPara(mensajeError) : mensaje;
            }
            return $"{mensajeError}: {mensaje}";
        }

        /// <summary>
        /// Nesto#619: «No se pudo guardar el evento» → «No tiene permiso para guardar el evento.»; «No se pudieron cargar los
        /// eventos» → «No tiene permiso para cargar los eventos.». Otro texto: «No tiene permiso para hacerlo (texto).».
        /// </summary>
        internal static string SinPermisoPara(string mensajeError)
        {
            string texto = mensajeError?.Trim().TrimEnd('.') ?? string.Empty;
            foreach (string prefijo in new[] { "No se pudieron ", "No se pudo " })
            {
                if (texto.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
                {
                    return $"No tiene permiso para {texto.Substring(prefijo.Length)}.";
                }
            }
            return string.IsNullOrEmpty(texto) ? "No tiene permiso para hacerlo." : $"No tiene permiso para hacerlo ({texto}).";
        }

        /// <summary>
        /// Nesto#517: ¿es el 404 de Web API de una ruta que no existe (una API anterior a NestoAPI#611)? Un 404 de negocio
        /// («No existe el evento 5») trae su mensaje y no cuenta.
        /// </summary>
        public static bool EsApiSinLaRuta(int estado, string body)
        {
            if (estado != 404)
            {
                return false;
            }
            if (string.IsNullOrWhiteSpace(body))
            {
                return true;
            }
            return body.IndexOf("No HTTP resource was found", StringComparison.OrdinalIgnoreCase) >= 0
                || body.IndexOf("No se encontró ningún recurso HTTP", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static StringContent Json(object objeto)
            => new(JsonConvert.SerializeObject(objeto), Encoding.UTF8, "application/json");

        // Errores de negocio: {"error":{"message":"..."}}; 403 y BadRequest de Web API: {"Message":"..."}.
        internal static string ExtraerMensaje(string body)
        {
            try
            {
                JObject json = JsonConvert.DeserializeObject<JObject>(body);
                string mensaje = (json?["error"] as JObject)?["message"]?.ToString() ?? json?["Message"]?.ToString();
                if (!string.IsNullOrWhiteSpace(mensaje))
                {
                    return mensaje;
                }
            }
            catch
            {
            }
            return body;
        }
    }
}

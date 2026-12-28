using CommunityToolkit.Mvvm.ComponentModel;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Modulos.Cliente.Models
{
    /// <summary>
    /// Nesto#517 (NestoAPI#611): una inscripción a un evento (InscripcionEventoDTO de api/Eventos/{id}/Inscripciones).
    /// No es un pedido: Reservada → Pagada → Facturada → Asistio / NoAsistio, o Caducada / Anulada. Los estados y las reglas
    /// viven en la API; aquí solo se pintan y se decide qué botones tienen sentido.
    /// </summary>
    public class InscripcionEventoModel : ObservableObject
    {
        public const string RESERVADA = "Reservada";
        public const string PAGADA = "Pagada";
        public const string FACTURADA = "Facturada";
        public const string ASISTIO = "Asistio";
        public const string NO_ASISTIO = "NoAsistio";
        public const string CADUCADA = "Caducada";
        public const string ANULADA = "Anulada";
        /// <summary>NestoAPI#690: la gratuita nace así; no caduca, no paga y entra directamente en la lista.</summary>
        public const string INSCRITA = "Inscrita";

        /// <summary>Las que entran en la lista de asistencia (las pagadas y las que ya tienen lista, para corregirla).</summary>
        public static readonly IReadOnlyCollection<string> EN_LISTA_ASISTENCIA = new[] { PAGADA, FACTURADA, INSCRITA, ASISTIO, NO_ASISTIO };

        public int Id { get; set; }
        public int EventoId { get; set; }
        public string Evento { get; set; }
        public DateTime FechaEvento { get; set; }
        public string Almacen { get; set; }
        public string Empresa { get; set; }
        public string Cliente { get; set; }
        public string Contacto { get; set; }
        public string Nombre { get; set; }
        /// <summary>Nesto, NestoApp, TNV, PrestaShop, Telefono o Transferencia.</summary>
        public string Origen { get; set; }
        /// <summary>Reservada, Pagada, Facturada, Asistio, NoAsistio, Caducada o Anulada.</summary>
        public string Estado { get; set; }
        /// <summary>«Asistió», «No asistió»… (con tildes, para pintar).</summary>
        public string EstadoTexto { get; set; }
        /// <summary>Hasta ese día (incluido) se puede pagar.</summary>
        public DateTime? FechaLimitePago { get; set; }
        /// <summary>Tarjeta, Transferencia o Efectivo (mientras está Reservada, la prevista).</summary>
        public string FormaPago { get; set; }
        public decimal? ImportePagado { get; set; }
        public DateTime? FechaPago { get; set; }
        public string UsuarioPago { get; set; }
        public int? PagoTPVId { get; set; }
        /// <summary>La página del enlace de pago, solo mientras se puede pagar (Reservada o Caducada).</summary>
        public string UrlPago { get; set; }
        /// <summary>Carlos 16/12/26: el importe del enlace mientras se puede pagar (con <see cref="UrlPago"/>). Null con una API anterior.</summary>
        public decimal? ImporteEnlacePago { get; set; }
        /// <summary>
        /// Carlos 16/12/26 (NestoAPI#691): las otras inscripciones sin anular que usan el mismo enlace (pedido de cursos): al anular esta, el
        /// enlace no se anula. Null si no lo comparte (o con una API anterior).
        /// </summary>
        public List<int> EnlacePagoCompartidoCon { get; set; }
        /// <summary>Carlos 16/12/26: en la respuesta de anular con el enlace: Anulado, Compartido, NoPendiente o SinEnlace. Null con una API anterior.</summary>
        public string ResultadoEnlacePago { get; set; }
        public int? EventoSenalId { get; set; }
        public string UsuarioCreacion { get; set; }
        public DateTime FechaCreacion { get; set; }
        /// <summary>NestoAPI#612: la facturación del curso. Null si no ha empezado.</summary>
        public FacturacionCursoModel Facturacion { get; set; }

        // NestoAPI#690 (contrato del 22/10/26): modalidad, confirmación de asistencia y base imponible del día.

        /// <summary>Reembolsable, NoReembolsable o Gratuita. Las de antes salen como Reembolsable (null con la API de antes).</summary>
        public string Modalidad { get; set; }
        /// <summary>Lo que se cobra por esta inscripción según su modalidad (0 si es gratuita).</summary>
        public decimal? ImporteSenal { get; set; }
        /// <summary>Solo la Reembolsable emite cupón.</summary>
        public bool ConCupon { get; set; }
        /// <summary>La respuesta al recordatorio (o la que apunta la tienda). Null = todavía no ha contestado.</summary>
        public AsistenciaConfirmadaModel AsistenciaConfirmada { get; set; }
        /// <summary>Pendiente, Confirmada, NoPodraIr, Asistio o NoAsistio.</summary>
        public string EstadoAsistencia { get; set; }
        /// <summary>«Pendiente», «Confirmada», «No podrá ir», «Asistió», «No asistió».</summary>
        public string EstadoAsistenciaTexto { get; set; }
        public DateTime? RecordatorioEnviado { get; set; }
        /// <summary>
        /// Base imponible de los pedidos del cliente del día del evento en Reina o Alcobendas (sin presupuestos ni el curso).
        /// Solo en los inscritos del evento y en la respuesta de la lista; null en los demás.
        /// </summary>
        public decimal? BaseImponibleDia { get; set; }
        /// <summary>
        /// Sugerencia 776: avisos (no errores) de la API al inscribir, p. ej. que a la ficha le falta el teléfono o el correo.
        /// Solo en la respuesta de inscribir; null en el resto y con la API de antes.
        /// </summary>
        public List<string> Avisos { get; set; }

        // Nesto#566 (NestoAPI#731): la persona que asiste, y el correo y la dirección de la ficha (solo lectura).

        /// <summary>La persona de contacto que asiste; null si no se ha indicado. Si se borró de la ficha, solo Contacto y Numero.</summary>
        public PersonaContactoEventoModel PersonaContacto { get; set; }
        /// <summary>Solo lectura: el correo de la persona que asiste o, si no tiene, el de otra persona del cliente.</summary>
        public string Correo { get; set; }
        /// <summary>Solo lectura: «Calle, CP Población (Provincia)» de la ficha del contacto.</summary>
        public string Direccion { get; set; }
        /// <summary>
        /// Sugerencia 1362 (fleco, 19/11/26): solo lectura, el teléfono de la ficha del cliente/contacto de la inscripción (la API lo
        /// manda desde entonces; con una anterior, null).
        /// </summary>
        public string Telefono { get; set; }

        /// <summary>Nesto#567 (NestoAPI#732): el pedido que justifica la inscripción gratuita por compra; null en el resto.</summary>
        public int? PedidoJustificante { get; set; }

        // Nesto#614 (NestoAPI#811): una inscripción es de un centro y puede traer varias personas (ocupa tantas plazas).

        /// <summary>Cuántas personas vienen con esta inscripción. Null con la API de antes de NestoAPI#811 (= 1).</summary>
        public int? Asistentes { get; set; }

        /// <summary>Los asistentes que cuentan: los de la API si son 1 o más; si no, 1.</summary>
        [JsonIgnore]
        public int NumeroAsistentes => Asistentes.HasValue && Asistentes.Value >= 1 ? Asistentes.Value : 1;

        /// <summary>«1 asistente», «2 asistentes».</summary>
        [JsonIgnore]
        public string TextoAsistentes => TextoPersonas(NumeroAsistentes);

        public static string TextoPersonas(int n) => n == 1 ? "1 asistente" : $"{n} asistentes";

        // Nesto#619 (sugerencia 1021 de Sancho): de quién es el cliente, para que cada comercial vea a los suyos.

        /// <summary>Los vendedores del cliente (estética y peluquería). Solo en los inscritos del evento; null con la API de antes.</summary>
        public List<string> Vendedores { get; set; }

        /// <summary>
        /// Es de los clientes del usuario (su vendedor o, si es jefe de equipo, de su equipo; lo calcula la API). Null con la API
        /// de antes o fuera de la lista de inscritos del evento.
        /// </summary>
        public bool? EsDeMisClientes { get; set; }

        /// <summary>« · Vendedor: JE» o « · Vendedores: JE, PA» (en la cabecera de la tarjeta); vacío si no se sabe.</summary>
        [JsonIgnore]
        public string TextoVendedores
        {
            get
            {
                List<string> vendedores = Vendedores?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
                if (vendedores == null || !vendedores.Any())
                {
                    return string.Empty;
                }
                return $" · {(vendedores.Count == 1 ? "Vendedor" : "Vendedores")}: {string.Join(", ", vendedores)}";
            }
        }

        /// <summary>«8897/0 · 2 asistentes» (la cabecera de la tarjeta de los inscritos).</summary>
        [JsonIgnore]
        public string ClienteContactoAsistentes => $"{ClienteContacto} · {TextoAsistentes}";

        private int? _asistentesEdicion;
        /// <summary>El número que se está escribiendo en la ficha (empieza con los que tiene); se guarda con «Cambiar».</summary>
        [JsonIgnore]
        public int? AsistentesEdicion
        {
            get => _asistentesEdicion ?? NumeroAsistentes;
            set => SetProperty(ref _asistentesEdicion, value);
        }

        /// <summary>Solo se cambian en las que ocupan plaza (no en las caducadas ni en las anuladas); la API lo vuelve a mirar.</summary>
        [JsonIgnore]
        public bool SePuedenCambiarAsistentes => Estado != null && Estado != CADUCADA && Estado != ANULADA;

        // Nesto#626 (NestoAPI#829, sugerencia 1064 de Reina): en un evento mixto, si viene presencial u online.

        public const string FORMA_PRESENCIAL = EventoModel.FORMATO_PRESENCIAL;
        public const string FORMA_ONLINE = EventoModel.FORMATO_ONLINE;

        /// <summary>Lo que se puede elegir en el combo de la tarjeta: «(sin indicar)», Presencial u Online.</summary>
        public static readonly IReadOnlyList<OpcionEvento> OPCIONES_FORMA_ASISTENCIA = new[]
        {
            new OpcionEvento(string.Empty, "(sin indicar)"),
            new OpcionEvento(FORMA_PRESENCIAL, "Presencial"),
            new OpcionEvento(FORMA_ONLINE, "Online")
        };

        /// <summary>«Presencial», «Online» o null (sin indicar; siempre en los eventos que no son mixtos o con la API de antes).</summary>
        public string FormaAsistencia { get; set; }

        /// <summary>Lo guardado, normalizado: «Presencial», «Online» o «» (sin indicar).</summary>
        [JsonIgnore]
        public string FormaAsistenciaGuardada =>
            string.Equals(FormaAsistencia?.Trim(), FORMA_PRESENCIAL, StringComparison.OrdinalIgnoreCase) ? FORMA_PRESENCIAL
            : string.Equals(FormaAsistencia?.Trim(), FORMA_ONLINE, StringComparison.OrdinalIgnoreCase) ? FORMA_ONLINE
            : string.Empty;

        private string _formaAsistenciaEdicion;
        /// <summary>Lo elegido en el combo («» = sin indicar). Al cambiarlo, la pantalla lo guarda en la API.</summary>
        [JsonIgnore]
        public string FormaAsistenciaEdicion
        {
            get => _formaAsistenciaEdicion ?? FormaAsistenciaGuardada;
            set
            {
                // Null no es una elección («(sin indicar)» es «»): es el combo soltando su valor al quitarse la vista (teardown).
                if (value != null)
                {
                    _ = SetProperty(ref _formaAsistenciaEdicion, value);
                }
            }
        }

        /// <summary>Tras guardar (o si la API no lo acepta), el combo vuelve a enseñar lo guardado.</summary>
        public void PonerFormaAsistencia(string guardada)
        {
            FormaAsistencia = string.IsNullOrWhiteSpace(guardada) ? null : guardada.Trim();
            _formaAsistenciaEdicion = null;
            OnPropertyChanged(nameof(FormaAsistencia));
            OnPropertyChanged(nameof(FormaAsistenciaGuardada));
            OnPropertyChanged(nameof(FormaAsistenciaEdicion));
        }

        /// <summary>Opción «nadie indicado» del combo «Asiste».</summary>
        public static readonly PersonaContactoEventoModel SIN_PERSONA = new() { Numero = string.Empty, Nombre = "(sin indicar)" };

        private List<PersonaContactoEventoModel> _personasDisponibles;
        /// <summary>
        /// Lo que se puede elegir en el combo «Asiste»: «(sin indicar)», la persona actual y, cuando se han cargado, las
        /// personas de contacto del cliente y contacto de la inscripción.
        /// </summary>
        [JsonIgnore]
        public List<PersonaContactoEventoModel> PersonasDisponibles
        {
            get => _personasDisponibles ??= OpcionesPersona(null);
            set => SetProperty(ref _personasDisponibles, value);
        }

        /// <summary>«(sin indicar)», las personas cargadas y, si no está entre ellas, la persona actual (para que se vea).</summary>
        public List<PersonaContactoEventoModel> OpcionesPersona(IEnumerable<PersonaContactoEventoModel> personas)
        {
            var lista = new List<PersonaContactoEventoModel> { SIN_PERSONA };
            if (personas != null)
            {
                lista.AddRange(personas.Where(p => p != null && !string.IsNullOrWhiteSpace(p.Numero)));
            }
            string actual = PersonaContacto?.Numero?.Trim();
            if (!string.IsNullOrEmpty(actual) && !lista.Any(p => p.Numero?.Trim() == actual))
            {
                lista.Add(PersonaContacto);
            }
            return lista;
        }

        private string _numeroPersonaAsiste;
        /// <summary>El Número de la persona elegida en el combo «Asiste» («» = sin indicar).</summary>
        [JsonIgnore]
        public string NumeroPersonaAsiste
        {
            get => _numeroPersonaAsiste ?? PersonaContacto?.Numero?.Trim() ?? string.Empty;
            set => SetProperty(ref _numeroPersonaAsiste, value ?? string.Empty);
        }

        /// <summary>
        /// Copia de la inscripción que devuelve la API (el PUT de la persona) la persona, el correo y la dirección, sin
        /// sustituir la fila (la lista puede estar en edición).
        /// </summary>
        public void ActualizarPersona(InscripcionEventoModel guardada)
        {
            if (guardada == null)
            {
                return;
            }
            PersonaContacto = guardada.PersonaContacto;
            Correo = guardada.Correo;
            Direccion = guardada.Direccion;
            _numeroPersonaAsiste = null;
            if (PersonasDisponibles.All(p => p.Numero?.Trim() != NumeroPersonaAsiste))
            {
                PersonasDisponibles = OpcionesPersona(PersonasDisponibles.Where(p => p != SIN_PERSONA));
            }
            OnPropertyChanged(nameof(PersonaContacto));
            OnPropertyChanged(nameof(Correo));
            OnPropertyChanged(nameof(Direccion));
            OnPropertyChanged(nameof(NumeroPersonaAsiste));
            OnPropertyChanged(nameof(TextoAsiste));
            OnPropertyChanged(nameof(TelefonoPersona));
            OnPropertyChanged(nameof(TextoResumen));
        }

        /// <summary>Lo que se ve en la columna «Asiste» fuera de edición.</summary>
        [JsonIgnore]
        public string TextoAsiste => PersonaContacto == null
            ? string.Empty
            : string.IsNullOrWhiteSpace(PersonaContacto.Nombre) ? $"Persona {PersonaContacto.Numero?.Trim()} (ya no está en la ficha)" : PersonaContacto.Nombre.Trim();

        [JsonIgnore]
        public bool EsGratuita => Modalidad == InscribirEventoModel.MODALIDAD_GRATUITA || Estado == INSCRITA;

        [JsonIgnore]
        public string TextoModalidad => Modalidad switch
        {
            InscribirEventoModel.MODALIDAD_NO_REEMBOLSABLE => "No reembolsable",
            InscribirEventoModel.MODALIDAD_GRATUITA => "Gratuita",
            _ => "Reembolsable"
        };

        /// <summary>Lo que se ve en la columna «Asistencia»: el texto de la API o, con la de antes, Pendiente / Asistió / No asistió.</summary>
        [JsonIgnore]
        public string TextoAsistencia
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(EstadoAsistenciaTexto))
                {
                    return EstadoAsistenciaTexto;
                }
                switch (Estado)
                {
                    case ASISTIO: return "Asistió";
                    case NO_ASISTIO: return "No asistió";
                }
                switch (AsistenciaConfirmada?.Respuesta)
                {
                    case AsistenciaConfirmadaModel.CONFIRMA: return "Confirmada";
                    case AsistenciaConfirmadaModel.NO_PODRA_IR: return "No podrá ir";
                    default: return "Pendiente";
                }
            }
        }

        /// <summary>
        /// La tienda puede apuntar la respuesta (Reservada, Pagada, Facturada o Inscrita) hasta el día del evento incluido.
        /// </summary>
        [JsonIgnore]
        public bool SePuedeConfirmarAsistencia => (Estado == RESERVADA || Estado == PAGADA || Estado == FACTURADA || Estado == INSCRITA)
            && FechaEvento.Date >= DateTime.Today;

        [JsonIgnore]
        public string ClienteContacto => $"{Cliente?.Trim()}/{Contacto?.Trim()}";

        /// <summary>«Teléfono» con tilde; «Cobro» (llegó el cobro sin inscripción previa) y los demás, tal cual.</summary>
        [JsonIgnore]
        public string TextoOrigen => Origen switch
        {
            ORIGEN_TELEFONO => "Teléfono",
            ORIGEN_COBRO => "Cobro",
            _ => Origen
        };

        public const string ORIGEN_TELEFONO = "Telefono";
        /// <summary>NestoAPI (29/10/26): la inscripción la creó la API al llegar el cobro sin inscripción previa.</summary>
        public const string ORIGEN_COBRO = "Cobro";

        // Carlos 29/10/26: copiar el enlace de pago desde la lista para reenviarlo.

        /// <summary>Tiene enlace de pago pendiente (la API solo lo manda mientras se puede pagar).</summary>
        [JsonIgnore]
        public bool TieneEnlacePago => !string.IsNullOrWhiteSpace(UrlPago);

        /// <summary>El aviso tras copiar el enlace desde una lista.</summary>
        [JsonIgnore]
        public string TextoEnlaceCopiado => string.IsNullOrWhiteSpace(Nombre)
            ? "Enlace copiado: péguelo en WhatsApp o donde quiera."
            : $"Enlace de {Nombre.Trim()} copiado: péguelo en WhatsApp o donde quiera.";

        public const string ERROR_COPIAR_ENLACE = "Windows no ha dejado copiar el enlace (puede que otro programa esté usando el portapapeles). Vuelva a intentarlo.";

        [JsonIgnore]
        public bool EstaReservada => Estado == RESERVADA;

        /// <summary>Nesto#649 (NestoAPI#887): «Copiar datos de transferencia», solo en las reservadas de pago (no las gratuitas).</summary>
        [JsonIgnore]
        public bool SePuedenCopiarDatosTransferencia => Id > 0 && EstaReservada && !EsGratuita;

        /// <summary>Sugerencia 1777: solo una reservada (sin pagar) de un evento de pago. La API lo vuelve a comprobar.</summary>
        [JsonIgnore]
        public bool SePuedeCambiarFormaPago => Id > 0 && EstaReservada && !EsGratuita;

        /// <summary>Se anula como una Reservada; NestoAPI#690: también la Inscrita (gratuita).</summary>
        [JsonIgnore]
        public bool SePuedeAnular => Estado == RESERVADA || Estado == INSCRITA;

        /// <summary>Carlos 16/12/26: tiene un enlace de pago que el cliente todavía puede pagar (la API solo manda UrlPago entonces).</summary>
        [JsonIgnore]
        public bool TieneEnlacePendiente => !string.IsNullOrWhiteSpace(UrlPago);

        /// <summary>Carlos 16/12/26: su enlace lo usan otras inscripciones (pedido de cursos): al anular esta, no se ofrece anularlo.</summary>
        [JsonIgnore]
        public bool EnlaceCompartido => EnlacePagoCompartidoCon != null && EnlacePagoCompartidoCon.Any();

        /// <summary>Se puede marcar como pagada a mano: Reservada o Caducada (paga tarde).</summary>
        [JsonIgnore]
        public bool SePuedeMarcarPagada => !EsGratuita && (Estado == RESERVADA || Estado == CADUCADA);

        [JsonIgnore]
        public bool EntraEnListaAsistencia => Estado != null && (((ICollection<string>)EN_LISTA_ASISTENCIA).Contains(Estado)
            // NestoAPI#690: la gratuita no paga y pasa directamente a la lista.
            || (EsGratuita && Estado != CADUCADA && Estado != ANULADA));

        /// <summary>Con la facturación en Error o NoAutomatizable (o pagada sin empezar) tiene sentido relanzarla.</summary>
        [JsonIgnore]
        public bool SePuedeFacturar =>
            !EsGratuita && (Estado == PAGADA || Estado == ASISTIO || Estado == NO_ASISTIO)
            && (Facturacion == null || Facturacion.Estado == FacturacionCursoModel.ERROR || Facturacion.Estado == FacturacionCursoModel.NO_AUTOMATIZABLE);

        // Carlos 02/12/26 (NestoAPI, «Pasar el curso a cupón con IVA»): con la API de antes no vienen (false/null) y nada cambia.

        /// <summary>El curso ya se pasó a cupón con IVA (rectificativa del curso y factura del cupón).</summary>
        public bool CursoPasadoACupon { get; set; }
        /// <summary>El número de la rectificativa de la factura del curso, una vez pasado a cupón.</summary>
        public string FacturaRectificativaCursoACupon { get; set; }
        /// <summary>El número de la factura (serie NV) del cupón con IVA, una vez pasado.</summary>
        public string FacturaCuponCursoACupon { get; set; }
        /// <summary>Lo decide la API: permiso, curso facturado, con cupón, factura sin corregir y sin hacer.</summary>
        public bool PuedePasarCursoACupon { get; set; }

        /// <summary>«Pasado a cupón con IVA: rectificativa RC2600010 y factura NV2600123.»; vacío si no se ha pasado.</summary>
        [JsonIgnore]
        public string TextoCursoACupon
        {
            get
            {
                if (!CursoPasadoACupon)
                {
                    return string.Empty;
                }
                string rectificativa = string.IsNullOrWhiteSpace(FacturaRectificativaCursoACupon) ? "(sin número)" : FacturaRectificativaCursoACupon.Trim();
                string cupon = string.IsNullOrWhiteSpace(FacturaCuponCursoACupon) ? "(sin número)" : FacturaCuponCursoACupon.Trim();
                return $"Pasado a cupón con IVA: rectificativa {rectificativa} y factura {cupon}.";
            }
        }

        /// <summary>«CV2600700 (Facturada)», «Error», o vacío (columna de la lista).</summary>
        [JsonIgnore]
        public string TextoFacturacion => Facturacion == null
            ? string.Empty
            : string.IsNullOrWhiteSpace(Facturacion.Factura)
                ? Facturacion.TextoEstado
                : $"{Facturacion.Factura.Trim()} ({Facturacion.TextoEstado})";

        // Nesto#572 (sugerencias 902 y 862): los inscritos en tarjetas que se despliegan.

        private bool _desplegada;
        /// <summary>La tarjeta enseña el detalle completo (la seleccionada se despliega; se puede plegar con «Ocultar detalle»).</summary>
        [JsonIgnore]
        public bool Desplegada
        {
            get => _desplegada;
            set => SetProperty(ref _desplegada, value);
        }

        /// <summary>El teléfono de la persona que asiste (vacío si no se ha indicado o la API no lo manda).</summary>
        [JsonIgnore]
        public string TelefonoPersona => PersonaContacto?.Telefono?.Trim() ?? string.Empty;

        /// <summary>
        /// La segunda línea de la tarjeta: «Tarjeta · pagado 20,00 € el 12/10/2026 · asistencia: Confirmada · asiste: ANA LUNA».
        /// Solo lo que tiene valor.
        /// </summary>
        [JsonIgnore]
        public string TextoResumen
        {
            get
            {
                var partes = new List<string>();
                if (!string.IsNullOrWhiteSpace(FormaPago) && !EsGratuita)
                {
                    partes.Add(FormaPago.Trim());
                }
                if (ImportePagado.HasValue && ImportePagado.Value != 0)
                {
                    partes.Add(FechaPago.HasValue
                        ? $"pagado {ImportePagado.Value:C} el {FechaPago.Value:dd/MM/yyyy}"
                        : $"pagado {ImportePagado.Value:C}");
                }
                else if (EsGratuita)
                {
                    partes.Add("gratuita");
                }
                else if (Estado == RESERVADA && FechaLimitePago.HasValue)
                {
                    partes.Add($"pagar hasta {FechaLimitePago.Value:dd/MM/yyyy}");
                }
                partes.Add($"asistencia: {TextoAsistencia}");
                if (!string.IsNullOrWhiteSpace(TextoAsiste))
                {
                    partes.Add($"asiste: {TextoAsiste}");
                }
                return string.Join(" · ", partes);
            }
        }

        /// <summary>«Nesto (MARIA) el 12/10/2026 10:30»: quién y cuándo la inscribió.</summary>
        [JsonIgnore]
        public string TextoInscritoPor
        {
            get
            {
                string quien = UsuarioCreacion?.Trim();
                string cuando = FechaCreacion == default ? null : FechaCreacion.ToString("dd/MM/yyyy HH:mm");
                return string.Join(" el ", new[] { quien, cuando }.Where(t => !string.IsNullOrEmpty(t)));
            }
        }

        private bool _asistio;
        /// <summary>La casilla de la lista de asistencia (empieza marcada si ya consta que vino).</summary>
        [JsonIgnore]
        public bool Asistio
        {
            get => _asistio;
            set => SetProperty(ref _asistio, value);
        }
    }

    /// <summary>NestoAPI#612: InscripcionEventoDTO.Facturacion (pedido, factura exenta y liquidación del curso).</summary>
    public class FacturacionCursoModel
    {
        public const string EN_CURSO = "EnCurso";
        public const string FACTURADA = "Facturada";
        public const string ERROR = "Error";
        public const string NO_AUTOMATIZABLE = "NoAutomatizable";

        /// <summary>EnCurso, Facturada, Error o NoAutomatizable.</summary>
        public string Estado { get; set; }
        public string EmpresaPedido { get; set; }
        public int? Pedido { get; set; }
        public string EmpresaFactura { get; set; }
        public string Factura { get; set; }
        /// <summary>Pendiente, Liquidada o SinCobro.</summary>
        public string EstadoLiquidacion { get; set; }
        /// <summary>El motivo del error, de que no se automatice o de que no haya nada que liquidar.</summary>
        public string Mensaje { get; set; }
        public int Intentos { get; set; }
        public DateTime FechaModificacion { get; set; }

        [JsonIgnore]
        public string TextoEstado
        {
            get
            {
                switch (Estado)
                {
                    case EN_CURSO: return "En curso";
                    case NO_AUTOMATIZABLE: return "No automatizable";
                    default: return Estado;
                }
            }
        }
    }

    /// <summary>Nesto#517: cuerpo de POST api/Eventos/{id}/Inscripciones.</summary>
    public class InscribirEventoModel
    {
        public const string ORIGEN_NESTO = "Nesto";
        public const string ORIGEN_TELEFONO = "Telefono";
        public const string MODALIDAD_REEMBOLSABLE = "Reembolsable";
        public const string MODALIDAD_NO_REEMBOLSABLE = "NoReembolsable";
        public const string MODALIDAD_GRATUITA = "Gratuita";

        public string Empresa { get; set; }
        public string Cliente { get; set; }
        /// <summary>Si no viene, el contacto principal del cliente.</summary>
        public string Contacto { get; set; }
        /// <summary>Obligatorio: Nesto o Telefono.</summary>
        public string Origen { get; set; }
        /// <summary>Tarjeta, Transferencia o Efectivo. Opcional.</summary>
        public string FormaPago { get; set; }
        /// <summary>Solo con Tarjeta (o sin forma de pago) se genera el enlace.</summary>
        public bool GenerarEnlacePago { get; set; } = true;
        /// <summary>Si viene, la API manda el enlace por correo al cliente.</summary>
        public string Correo { get; set; }
        /// <summary>NestoAPI#690 (provisional): Reembolsable, NoReembolsable o Gratuita. Null = no se manda (API de antes).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Modalidad { get; set; }
        /// <summary>Nesto#566 (NestoAPI#731): el Número de la persona de contacto que asiste. Opcional (null = no se manda).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string PersonaContacto { get; set; }
        /// <summary>
        /// Nesto#614 (NestoAPI#811): cuántas personas vienen (mínimo 1; ocupan tantas plazas y, en un evento «gratuito por
        /// compra», hace falta una unidad comprada por asistente). Null = no se manda (la API pone 1).
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? Asistentes { get; set; }
    }

    /// <summary>Nesto#614 (NestoAPI#811): cuerpo de PUT api/Eventos/Inscripciones/{id}/Asistentes.</summary>
    public class CambiarAsistentesInscripcionModel
    {
        public int? Asistentes { get; set; }
    }

    /// <summary>Nesto#626 (NestoAPI#829): el cuerpo del PUT de la forma de asistencia (null = sin indicar).</summary>
    public class CambiarFormaAsistenciaInscripcionModel
    {
        public string FormaAsistencia { get; set; }
    }

    /// <summary>Nesto#566 (NestoAPI#731): una persona de contacto del cliente (PersonaContactoEventoDTO).</summary>
    public class PersonaContactoEventoModel
    {
        /// <summary>El contacto (dirección) del cliente al que pertenece.</summary>
        public string Contacto { get; set; }
        /// <summary>Lo que se manda al inscribir y en el PUT.</summary>
        public string Numero { get; set; }
        public string Nombre { get; set; }
        public string Correo { get; set; }
        public string Telefono { get; set; }

        /// <summary>«ANA LUNA (ana@luna.es)», «ANA LUNA» o «(sin indicar)».</summary>
        [JsonIgnore]
        public string Texto => string.IsNullOrWhiteSpace(Correo) ? Nombre?.Trim() ?? Numero?.Trim() : $"{Nombre?.Trim()} ({Correo.Trim()})";

        public override string ToString() => Texto;
    }

    /// <summary>Nesto#566 (NestoAPI#731): cuerpo de PUT api/Eventos/Inscripciones/{id}/PersonaContacto.</summary>
    public class CambiarPersonaContactoModel
    {
        public string PersonaContacto { get; set; }
    }

    /// <summary>Nesto#517: cuerpo de POST api/Eventos/Inscripciones/{id}/Pago (marcar pagada a mano).</summary>
    public class MarcarPagoInscripcionModel
    {
        public const string TARJETA = "Tarjeta";
        public const string TRANSFERENCIA = "Transferencia";
        public const string EFECTIVO = "Efectivo";

        public static readonly IReadOnlyList<string> FORMAS_PAGO = new[] { TARJETA, TRANSFERENCIA, EFECTIVO };

        /// <summary>Con qué va a pagar la señal: las opciones al inscribir y al cambiar la forma de pago (sugerencia 1777).</summary>
        public static List<OpcionEvento> OpcionesVaAPagarCon() => new()
        {
            new(TARJETA, "Tarjeta (enlace de pago)"),
            new(TRANSFERENCIA, "Transferencia"),
            new(EFECTIVO, "Efectivo en la tienda")
        };

        /// <summary>Tarjeta, Transferencia o Efectivo.</summary>
        public string FormaPago { get; set; }
        /// <summary>Si no viene, el importe de la señal del evento.</summary>
        public decimal? Importe { get; set; }
        /// <summary>Si no viene, ahora. No puede ser futura.</summary>
        public DateTime? Fecha { get; set; }
    }

    /// <summary>Nesto#517: cuerpo de POST api/Eventos/{id}/Asistencia (los Id de las inscripciones que vinieron).</summary>
    public class AsistenciaEventoModel
    {
        public List<int> Asistentes { get; set; } = new List<int>();
        /// <summary>
        /// NestoAPI#908: guardar una lista sin nadie marcado (con inscritas pagadas) da 409 LISTA_SIN_ASISTENTES salvo con
        /// esto a true. Solo se manda cuando es true (la API de antes no lo conoce).
        /// </summary>
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool Confirmar { get; set; }
    }

    /// <summary>Nesto#517: lo que se enseña de la referencia del curso (ProductoPlantillaDTO de GET api/Productos).</summary>
    public class ProductoCursoModel
    {
        [JsonProperty("producto")]
        public string Producto { get; set; }
        [JsonProperty("nombre")]
        public string Nombre { get; set; }
        [JsonProperty("precio")]
        public decimal Precio { get; set; }
        /// <summary>El IVA de la ficha: los cursos son EX.</summary>
        [JsonProperty("iva")]
        public string Iva { get; set; }
        /// <summary>El grupo de la ficha (GET api/Productos con fichaCompleta=false): los cursos son CUR. Null si no se sabe.</summary>
        [JsonProperty("Grupo")]
        public string Grupo { get; set; }

        public const string GRUPO_CURSOS = "CUR";
    }

    /// <summary>Nesto#517: cuerpo de POST api/Eventos/{id}/ProductoCurso.</summary>
    public class CrearProductoCursoModel
    {
        /// <summary>Reembolsable o NoReembolsable.</summary>
        public string Modalidad { get; set; }
    }

    /// <summary>Nesto#517: respuesta de POST api/Eventos/{id}/ProductoCurso.</summary>
    public class ProductoCursoCreadoModel
    {
        /// <summary>«EVENTO00123» (reembolsable) o «EVENTO00123NR» (no reembolsable).</summary>
        public string Producto { get; set; }
        public string Nombre { get; set; }
        /// <summary>False si ya existía (no se ha tocado).</summary>
        public bool Creado { get; set; }
    }

    /// <summary>Nesto#517: una opción de un combo (lo que se ve y lo que se manda a la API).</summary>
    public class OpcionEvento
    {
        public OpcionEvento(string valor, string texto)
        {
            Valor = valor;
            Texto = texto;
        }

        public string Valor { get; }
        public string Texto { get; }

        public override string ToString() => Texto;
    }

    /// <summary>NestoAPI#690: InscripcionEventoDTO.AsistenciaConfirmada.</summary>
    public class AsistenciaConfirmadaModel
    {
        public const string CONFIRMA = "Confirma";
        public const string NO_PODRA_IR = "NoPodraIr";

        /// <summary>Confirma o NoPodraIr.</summary>
        public string Respuesta { get; set; }
        public DateTime? Fecha { get; set; }
        public string Usuario { get; set; }
        /// <summary>Cliente o Tienda.</summary>
        public string Origen { get; set; }
    }

    /// <summary>NestoAPI#690: cuerpo de POST api/Eventos/Inscripciones/{id}/ConfirmarAsistencia.</summary>
    public class ConfirmarAsistenciaModel
    {
        public string Respuesta { get; set; }
    }

    /// <summary>
    /// Carlos 16/12/26 («que se anule, pero preguntando primero al usuario»): los textos de «Anular inscripción» cuando tiene un enlace de
    /// pago sin pagar. Puros, para los tests. Lo que se anula de verdad lo decide la API (DELETE …?anularEnlace=true).
    /// </summary>
    public static class TextosAnularInscripcion
    {
        public const string TITULO = "Anular inscripción";
        public const string TITULO_ENLACE = "Anular el enlace de pago";
        public const string RESULTADO_ANULADO = "Anulado";

        private static readonly System.Globalization.CultureInfo es = new("es-ES");

        /// <summary>«de 120,00 €» (el importe del enlace; con una API anterior, el de la señal).</summary>
        public static string Importe(InscripcionEventoModel inscripcion)
        {
            decimal? importe = inscripcion?.ImporteEnlacePago ?? inscripcion?.ImporteSenal;
            return importe.HasValue ? string.Format(es, "de {0:N2} € ", importe.Value) : string.Empty;
        }

        public static string PreguntaAnular(InscripcionEventoModel inscripcion)
        {
            string pregunta = $"¿Anula la inscripción de {inscripcion.Nombre?.Trim()} ({inscripcion.ClienteContacto}) en «{inscripcion.Evento}»? Libera la plaza.";
            return inscripcion.TieneEnlacePendiente && inscripcion.EnlaceCompartido
                ? pregunta + "\n\n" + Compartido(inscripcion)
                : pregunta;
        }

        public static string PreguntaEnlace(InscripcionEventoModel inscripcion) =>
            $"Esta inscripción tiene un enlace de pago {Importe(inscripcion)}sin pagar. ¿Anula también el enlace? " +
            "Si no lo anula, el cliente podría seguir pagándolo.";

        public static string Compartido(InscripcionEventoModel inscripcion)
        {
            List<int> otras = inscripcion.EnlacePagoCompartidoCon ?? new List<int>();
            return $"Su enlace de pago {Importe(inscripcion)}lo comparte con {(otras.Count == 1 ? "la inscripción" : "las inscripciones")} " +
                $"{string.Join(", ", otras)} (pedido de cursos): no se anulará y el cliente podrá seguir pagándolo. Si hay que anularlo, pídaselo a Administración.";
        }

        /// <summary>Lo que se dice al terminar (solo si tenía un enlace sin pagar).</summary>
        /// <param name="antes">La inscripción como estaba en pantalla.</param>
        /// <param name="respuesta">Lo que ha devuelto la API.</param>
        /// <param name="anularEnlace">Si se pidió anular también el enlace.</param>
        public static string Resultado(InscripcionEventoModel antes, InscripcionEventoModel respuesta, bool anularEnlace)
        {
            if (anularEnlace)
            {
                if (respuesta?.Avisos != null && respuesta.Avisos.Any())
                {
                    return string.Join("\n", respuesta.Avisos);
                }
                if (string.IsNullOrWhiteSpace(respuesta?.ResultadoEnlacePago))
                {
                    // Una API anterior no conoce el parámetro: solo ha anulado la inscripción.
                    return $"Se ha anulado la inscripción, pero NO el enlace de pago {Importe(antes)}(esta versión de la API todavía no lo hace): " +
                        "el cliente podría seguir pagándolo. Pida a Administración que lo anule.";
                }
                return "Se ha anulado la inscripción.";
            }
            return antes.EnlaceCompartido
                ? "Se ha anulado la inscripción. " + Compartido(antes)
                : $"Se ha anulado la inscripción. Su enlace de pago {Importe(antes)}sigue pendiente: el cliente podría pagarlo.";
        }
    }

    /// <summary>Sugerencia 1777: cuerpo de PUT api/Eventos/Inscripciones/{id}/FormaPago.</summary>
    public class CambiarFormaPagoModel
    {
        /// <summary>Tarjeta, Transferencia o Efectivo.</summary>
        public string FormaPago { get; set; }
        /// <summary>Solo con Tarjeta: que la API genere el enlace de pago nuevo.</summary>
        public bool GenerarEnlacePago { get; set; }
        /// <summary>Opcional: a quién manda la API el enlace nuevo.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Correo { get; set; }
    }

    /// <summary>Sugerencia 1777: los textos de «Cambiar forma de pago». Puros, para los tests. Lo que se hace lo decide la API.</summary>
    public static class TextosCambiarFormaPago
    {
        public const string TITULO = "Cambiar forma de pago";

        /// <summary>«La inscripción pasará a transferencia y se anulará su enlace de pago de 120,00 € sin pagar. ¿Seguir?».</summary>
        public static string Pregunta(InscripcionEventoModel inscripcion, CambiarFormaPagoModel cambio)
        {
            bool misma = EsLaMisma(inscripcion, cambio.FormaPago);
            string pregunta = misma
                ? $"La inscripción de {inscripcion.Nombre?.Trim()} seguirá en {cambio.FormaPago.ToLowerInvariant()}"
                : $"La inscripción de {inscripcion.Nombre?.Trim()} pasará a {cambio.FormaPago.ToLowerInvariant()}";
            if (!misma && inscripcion.TieneEnlacePendiente)
            {
                pregunta += $" y se anulará su enlace de pago {TextosAnularInscripcion.Importe(inscripcion)}sin pagar";
            }
            pregunta += ".";
            if (cambio.GenerarEnlacePago)
            {
                pregunta += string.IsNullOrWhiteSpace(cambio.Correo)
                    ? " Se generará un enlace de pago nuevo."
                    : $" Se generará un enlace de pago nuevo y se mandará a {cambio.Correo.Trim()}.";
            }
            return pregunta + " ¿Seguir?";
        }

        public static string Compartido(InscripcionEventoModel inscripcion)
        {
            List<int> otras = inscripcion.EnlacePagoCompartidoCon ?? new List<int>();
            return $"Esta inscripción se paga con un enlace compartido con {(otras.Count == 1 ? "la inscripción" : "las inscripciones")} " +
                $"{string.Join(", ", otras)}: no se puede cambiar su forma de pago por separado.";
        }

        public static string Resultado(InscripcionEventoModel respuesta) =>
            respuesta?.Avisos != null && respuesta.Avisos.Any() ? string.Join("\n", respuesta.Avisos) : "Se ha cambiado la forma de pago.";

        public static bool EsLaMisma(InscripcionEventoModel inscripcion, string formaPago) =>
            string.Equals(inscripcion?.FormaPago?.Trim(), formaPago?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

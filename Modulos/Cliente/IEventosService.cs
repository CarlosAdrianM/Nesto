using Nesto.Modulos.Cliente.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cliente
{
    /// <summary>NestoAPI#591: eventos con señal reembolsable y sus señales, por API (api/Eventos).</summary>
    public interface IEventosService
    {
        Task<List<EventoModel>> LeerEventos(bool soloActivos);
        Task<EventoModel> GuardarEvento(EventoModel evento);
        /// <param name="estado">Pendiente, Liberada, SinCompra, Consumida; null = todas.</param>
        Task<List<SenalEventoModel>> LeerSenales(string estado, int? eventoId);
        Task<List<SenalEventoModel>> LeerSenalesCliente(string cliente);
        Task<SenalEventoModel> MarcarSenal(int eventoId, MarcarSenalEventoModel peticion);
        Task QuitarSenal(int id);

        // Nesto#517 (NestoAPI#611/#612): inscripciones sin pedido, pago a mano, lista de asistencia y facturación del curso.

        /// <summary>Los inscritos del evento (todas, también caducadas y anuladas). Lista vacía con una API sin inscripciones.</summary>
        Task<List<InscripcionEventoModel>> LeerInscripciones(int eventoId);
        /// <summary>Las inscripciones del cliente (de todos sus contactos). Lista vacía con una API sin inscripciones.</summary>
        Task<List<InscripcionEventoModel>> LeerInscripcionesCliente(string empresa, string cliente);
        Task<InscripcionEventoModel> Inscribir(int eventoId, InscribirEventoModel peticion);
        /// <summary>Anula una inscripción sin pagar (Reservada).</summary>
        Task<InscripcionEventoModel> AnularInscripcion(int id);
        /// <summary>
        /// Carlos 16/12/26: con <paramref name="anularEnlace"/>, también su enlace de pago pendiente (DELETE …?anularEnlace=true, todo o nada;
        /// si lo acaban de pagar, la API contesta 409 y no se anula nada). La respuesta trae ResultadoEnlacePago y la frase en Avisos.
        /// </summary>
        Task<InscripcionEventoModel> AnularInscripcion(int id, bool anularEnlace);
        Task<InscripcionEventoModel> MarcarPagada(int id, MarcarPagoInscripcionModel peticion);
        /// <summary>
        /// Sugerencia 1777: PUT api/Eventos/Inscripciones/{id}/FormaPago. Cambia cómo va a pagar una inscripción sin pagar y anula su enlace
        /// pendiente. Los 400 y 409 (ya pagada, enlace pagado o compartido) llegan con el mensaje de la API tal cual y nada cambia.
        /// </summary>
        Task<InscripcionEventoModel> CambiarFormaPago(int id, CambiarFormaPagoModel peticion);
        /// <summary>Las pagadas que vienen en <paramref name="asistentes"/> pasan a Asistió y el resto a No asistió.</summary>
        Task<List<InscripcionEventoModel>> PasarLista(int eventoId, IEnumerable<int> asistentes);
        /// <summary>
        /// NestoAPI#908: como <see cref="PasarLista(int, IEnumerable{int})"/>, con <paramref name="confirmar"/> para guardar una
        /// lista sin nadie marcado. Sin confirmar, ese caso lanza <see cref="ListaSinAsistentesException"/> (409).
        /// </summary>
        Task<List<InscripcionEventoModel>> PasarLista(int eventoId, IEnumerable<int> asistentes, bool confirmar);
        /// <summary>NestoAPI#612: relanza la facturación del curso desde donde se quedó.</summary>
        Task<InscripcionEventoModel> FacturarCurso(int id);
        /// <summary>
        /// Carlos 02/12/26: POST api/Eventos/Inscripciones/{id}/PasarCursoACupon. Con <paramref name="ensayo"/> no escribe nada y dice
        /// lo que haría; sin él, hace la rectificativa del curso y la factura del cupón con IVA. Los errores de la API (403, 404, 409,
        /// 503, 400) llegan con su mensaje tal cual.
        /// </summary>
        Task<ResultadoCursoACuponModel> PasarCursoACupon(int id, bool ensayo);
        /// <summary>La referencia del curso (nombre e IVA de la ficha); null si no existe.</summary>
        Task<ProductoCursoModel> LeerProductoCurso(string producto);
        /// <summary>
        /// Nesto#604 (Reina, novedad 975): el producto de «Hay que comprar» por su referencia o, si no es una referencia, por
        /// cualquiera de sus códigos de barras (GET api/Productos/PorCodigoBarras). Vacía si no es de ninguno; más de uno si el
        /// código está en varios productos.
        /// </summary>
        Task<List<ProductoCursoModel>> BuscarProductoRequerido(string texto);
        /// <summary>
        /// Nesto#517: crea (o devuelve, si ya existe) la referencia del curso del evento para esa modalidad
        /// (POST api/Eventos/{id}/ProductoCurso): «EVENTO» + Id a 5 cifras la reembolsable; con «NR», la no reembolsable.
        /// </summary>
        /// <param name="modalidad">Reembolsable o NoReembolsable.</param>
        Task<ProductoCursoCreadoModel> CrearProductoCurso(int eventoId, string modalidad);

        // NestoAPI#690: confirmación de asistencia (la apunta la tienda) e imagen del evento.

        /// <param name="respuesta">Confirma o NoPodraIr.</param>
        Task<InscripcionEventoModel> ConfirmarAsistencia(int id, string respuesta);
        /// <summary>Sube (o sustituye) la imagen del evento: PNG, JPEG, GIF o WebP hasta 10 MB. Devuelve el evento con su ImagenUrl.</summary>
        Task<EventoModel> SubirImagen(int eventoId, string ruta);
        Task BorrarImagen(int eventoId);

        // Sugerencia 1332 (Reina): el dosier (PDF) del evento, que sale dos días antes con el recordatorio (NestoAPI#895)
        /// <summary>
        /// Sube (o sustituye) el PDF. Devuelve cómo queda. Con <paramref name="reenviar"/> (Carlos 18/11/26), si ya había salido, la
        /// API se lo vuelve a mandar, como versión actualizada, a las que ya tenían el anterior.
        /// </summary>
        Task<DosierEventoModel> SubirDosier(int eventoId, string ruta, bool reenviar = false);
        /// <summary>El PDF (para abrirlo), o null si no tiene.</summary>
        Task<byte[]> DescargarDosier(int eventoId);
        Task BorrarDosier(int eventoId);

        // Nesto#545 (NestoAPI#692): anunciar el evento en las apps (push a NestoApp y a la tienda online).

        /// <summary>Los reclamos que propone la API para volver a anunciar («¡Últimas plazas disponibles!»…).</summary>
        Task<List<string>> LeerReclamos(int eventoId);
        /// <summary>
        /// POST api/Eventos/{id}/Anunciar; con <paramref name="otraVez"/>, «?otraVez=true» y el <paramref name="reclamo"/>
        /// (obligatorio, hasta 60). Sin otraVez, la API devuelve 409 si ya se anunció.
        /// </summary>
        Task<AnuncioEventoModel> Anunciar(int eventoId, bool otraVez, string reclamo);

        // NestoAPI#615: señales propuestas (las confirma o descarta Administración).

        /// <summary>Los cobros a cuenta con sus eventos candidatos. Null con una API que no tiene las propuestas (404).</summary>
        Task<List<PropuestaSenalModel>> LeerPropuestas();
        /// <summary>Busca ahora en los cobros a cuenta de los últimos días (1 a 90). Null con una API que no las tiene.</summary>
        Task<List<PropuestaSenalModel>> BuscarPropuestas(int? dias);
        /// <summary>Marca la señal como a mano; las demás propuestas del cobro quedan descartadas.</summary>
        Task<SenalEventoModel> ConfirmarPropuesta(int id);
        Task DescartarPropuesta(int id);

        // Nesto#566 (NestoAPI#731): la persona que asiste (una persona de contacto del cliente).

        /// <summary>
        /// GET api/Eventos/PersonasContacto: las personas de contacto del cliente (con <paramref name="contacto"/>, solo las de
        /// esa dirección). Lista vacía con una API que todavía no tiene la ruta.
        /// </summary>
        Task<List<PersonaContactoEventoModel>> LeerPersonasContacto(string empresa, string cliente, string contacto);
        /// <summary>PUT api/Eventos/Inscripciones/{id}/PersonaContacto; null o vacío = quitarla. Devuelve la inscripción.</summary>
        Task<InscripcionEventoModel> CambiarPersonaContacto(int id, string numeroPersona);

        // Nesto#614 (NestoAPI#811): cuántas personas vienen con la inscripción.

        /// <summary>
        /// PUT api/Eventos/Inscripciones/{id}/Asistentes. Devuelve la inscripción completa (con Avisos). Si no caben o no ha
        /// comprado tantas unidades, la excepción lleva el mensaje de la API tal cual.
        /// </summary>
        Task<InscripcionEventoModel> CambiarAsistentes(int id, int asistentes);

        /// <summary>
        /// Nesto#626 (NestoAPI#829): PUT api/Eventos/Inscripciones/{id}/FormaAsistencia, en un evento mixto: «Presencial»,
        /// «Online» o null/«» (sin indicar). Devuelve la inscripción; si no lo acepta, la excepción lleva el mensaje de la API.
        /// </summary>
        Task<InscripcionEventoModel> CambiarFormaAsistencia(int id, string formaAsistencia);

        /// <summary>
        /// Nesto#649 (NestoAPI#887): GET api/Eventos/Inscripciones/{id}/DatosTransferencia, los datos para que el cliente pague la
        /// señal por transferencia. Null si la API todavía no tiene la ruta.
        /// </summary>
        Task<DatosTransferenciaInscripcionModel> LeerDatosTransferencia(int id);
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Nesto#372: entrada del changelog en lenguaje de usuario (GET api/Novedades).
    /// </summary>
    public class NovedadUsuario
    {
        public int Id { get; set; }
        public string Version { get; set; }
        public DateTime Fecha { get; set; }
        /// <summary>Nuevo / Mejorado / Corregido</summary>
        public string Categoria { get; set; }
        public string Titulo { get; set; }
        public string Descripcion { get; set; }
        public string Ambito { get; set; }

        // NestoAPI#520: feedback de los usuarios. Vienen a null si la API aún no tiene las tablas de
        // feedback (o fallan): entonces la ventana se comporta como siempre, sin votos ni comentarios.
        public int? VotosPositivos { get; set; }
        public int? VotosNegativos { get; set; }
        /// <summary>1, -1 o null si el usuario no ha votado.</summary>
        public short? MiVoto { get; set; }
        public int? NumeroComentarios { get; set; }

        // NestoAPI#526/#527: solo vienen en las sugerencias (novedades sin versión) y en el buscador.
        /// <summary>Lo que escribió el usuario, tal cual. La <see cref="Descripcion"/> es la versión ampliada, si la hay.</summary>
        public string TextoOriginal { get; set; }
        public string SugeridaNombre { get; set; }
        public DateTime? SugeridaFecha { get; set; }
        /// <summary>Pendiente, Aceptada, Implementada o Descartada.</summary>
        public string Estado { get; set; }
        /// <summary>La sugerencia lleva captura (se pide aparte con <see cref="INovedadesService.LeerImagenNovedad"/>).</summary>
        public bool TieneImagen { get; set; }
        /// <summary>
        /// Nesto#578 (NestoAPI#754): todas sus capturas (cada una con <see cref="INovedadesService.LeerCaptura"/>). null o
        /// vacía con <see cref="TieneImagen"/> = la imagen única de antes (<see cref="INovedadesService.LeerImagenNovedad"/>).
        /// </summary>
        public List<CapturaNovedad> Capturas { get; set; }

        /// <summary>NestoAPI#558: «Algo no funciona» (categoría Incidencia), no una idea nueva.</summary>
        public bool EsIncidencia { get; set; }
        /// <summary>
        /// NestoAPI#558: en las incidencias, versión, pantalla y errores de ELMAH de la última hora. La API
        /// solo lo manda a Dirección / Informática.
        /// </summary>
        public string Contexto { get; set; }

        /// <summary>
        /// Nesto#519 (NestoAPI#616): los ficheros adjuntos (PDF e imágenes). null = la API todavía no los
        /// conoce (no trae la propiedad): no se enseñan ni los chips ni el botón de adjuntar.
        /// </summary>
        public List<AdjuntoNovedad> Adjuntos { get; set; }

        /// <summary>
        /// Sugerencia 551: a quién afecta (Vendedores, Almacén, Tiendas, Administración). null o vacía = a todos
        /// (también si la API todavía no lo conoce).
        /// </summary>
        public List<string> Perfiles { get; set; }

        /// <summary>
        /// Nesto#532 (NestoAPI#650): solo la ven quien la envió y Dirección / Informática; no admite «Me gusta».
        /// false si la API todavía no lo conoce.
        /// </summary>
        public bool Privada { get; set; }

        /// <summary>
        /// NestoAPI#936: a quién se ha invitado a una privada (la ven y la comentan). null si no es privada o si la API
        /// todavía no lo conoce.
        /// </summary>
        public List<Mencionable> Invitados { get; set; }
        /// <summary>NestoAPI#936: el usuario puede cambiar los invitados (su autor y Dirección / Informática). Lo decide la API.</summary>
        public bool PuedeCambiarInvitados { get; set; }

        /// <summary>
        /// NestoAPI#711: la novedad tiene un vídeo corto (como mucho uno por versión). Se descarga solo al pulsar «Ver vídeo».
        /// false si no tiene o si la API todavía no lo conoce.
        /// </summary>
        public bool TieneVideo { get; set; }
        /// <summary>NestoAPI#711: bytes del vídeo (null si no tiene o la API no lo manda).</summary>
        public long? VideoTamano { get; set; }

        /// <summary>Sin versión = sugerencia de un usuario, todavía sin implementar.</summary>
        public bool EsSugerencia => string.IsNullOrWhiteSpace(Version);
    }

    /// <summary>
    /// Sugerencia 551 (GET api/Novedades/MisPerfiles): con qué perfiles filtra la API las novedades de quien
    /// pregunta. Los deduce la API de los grupos de dominio (Almacén, Tiendas, Administración/Compras/TiendaOnline,
    /// Comerciales = Vendedores); Dirección e Informática las ven todas.
    /// </summary>
    public class PerfilesUsuarioNovedades
    {
        public List<string> Perfiles { get; set; } = new List<string>();
        /// <summary>No se le filtra nada (Dirección, Informática o sin perfil conocido).</summary>
        public bool VeTodas { get; set; }
        /// <summary>Dirección o Informática: puede cambiar a quién afecta cada novedad.</summary>
        public bool PuedeEditar { get; set; }
        /// <summary>Los perfiles que se pueden poner a una novedad.</summary>
        public List<string> Disponibles { get; set; }
    }

    /// <summary>Nesto#519 (NestoAPI#616): un fichero adjunto a una novedad o sugerencia.</summary>
    /// <summary>
    /// Nesto#578 (NestoAPI#754, sugerencia 900): una de las capturas de una sugerencia o de un comentario (sin el
    /// contenido; se pide con <see cref="INovedadesService.LeerCaptura"/>).
    /// </summary>
    public class CapturaNovedad
    {
        public int Id { get; set; }
        /// <summary>image/png o image/jpeg.</summary>
        public string Tipo { get; set; }
        public int Bytes { get; set; }
        public int Orden { get; set; }
    }

    public class AdjuntoNovedad
    {
        public int Id { get; set; }
        /// <summary>Nombre original del fichero (p. ej. «Normas cupones.pdf»).</summary>
        public string Nombre { get; set; }
        /// <summary>Content-Type (application/pdf, image/png, image/jpeg, image/gif, image/webp).</summary>
        public string Tipo { get; set; }
        /// <summary>Tamaño en bytes.</summary>
        public long Tamano { get; set; }
    }

    /// <summary>
    /// NestoAPI#711: el vídeo de una novedad. Descargar lanza con el mensaje de la API; registrar la reproducción
    /// nunca lanza (contar no debe estorbar al que lo está viendo).
    /// </summary>
    public interface IServicioVideosNovedades
    {
        /// <summary>GET api/Novedades/{id}/Video: el MP4 entero.</summary>
        Task<byte[]> Descargar(int novedadId);
        /// <summary>POST api/Novedades/{id}/Video/Reproduccion: quién lo ve y cuándo. No lanza.</summary>
        Task RegistrarReproduccion(int novedadId);
    }

    /// <summary>
    /// Nesto#519 (NestoAPI#616): los adjuntos de las novedades. La lista viene en el DTO de cada novedad;
    /// aquí, descargar, subir y borrar. Todos lanzan con el mensaje de la API.
    /// </summary>
    public interface IServicioAdjuntosNovedades
    {
        /// <summary>GET api/Novedades/Adjuntos/{id}: el contenido del fichero.</summary>
        Task<byte[]> Descargar(int adjuntoId);
        /// <summary>POST api/Novedades/{id}/Adjuntos (multipart, campo «fichero» por cada uno): los adjuntos creados.</summary>
        Task<List<AdjuntoNovedad>> Subir(int novedadId, IEnumerable<string> rutasFicheros);
        /// <summary>DELETE api/Novedades/Adjuntos/{id}.</summary>
        Task Borrar(int adjuntoId);
    }

    /// <summary>NestoAPI#520: comentario de un usuario en una novedad (la imagen se pide aparte).</summary>
    public class ComentarioNovedad
    {
        public int Id { get; set; }
        public int NovedadId { get; set; }
        public string NombreVisible { get; set; }
        public string Cliente { get; set; }
        public string VersionCliente { get; set; }
        public string Texto { get; set; }
        public DateTime Fecha { get; set; }
        public bool TieneImagen { get; set; }
        /// <summary>Lo escribió quien pregunta: puede borrarlo.</summary>
        public bool EsMio { get; set; }
        /// <summary>Nesto#578 (NestoAPI#754): sus capturas. null o vacía con <see cref="TieneImagen"/> = la imagen única de antes.</summary>
        public List<CapturaNovedad> Capturas { get; set; }
    }

    /// <summary>
    /// Nesto#491 (NestoAPI#537): alguien a quien se puede mencionar con @Nombre en un comentario de Novedades.
    /// </summary>
    public class Mencionable
    {
        /// <summary>Lo que se escribe tras la @ (p. ej. «Alfredo»).</summary>
        public string Nombre { get; set; }
        /// <summary>A quién le llega el aviso (p. ej. «NUEVAVISION\Alfredo»).</summary>
        public string Clave { get; set; }
        public string Aplicacion { get; set; }
    }

    /// <summary>
    /// Nesto#623: los ámbitos de las otras aplicaciones. Las novedades y sugerencias de Nesto vienen sin ámbito (o
    /// «Nesto»); las de Ariadna y NestoApp solo llegan pidiéndolas con su ámbito.
    /// </summary>
    public static class AmbitosNovedades
    {
        public const string ARIADNA = "Ariadna";
        public const string NESTOAPP = "NestoApp";
        /// <summary>NestoAPI#495: las de este programa.</summary>
        public const string NESTO = "Nesto";
        /// <summary>NestoAPI#495: los cambios de la API, que se anuncian en Nesto y en NestoApp sin publicar ninguno.</summary>
        public const string NESTOAPI = "NestoAPI";
        /// <summary>NestoAPI#495: lo que se avisa al arrancar Nesto (GET api/Novedades?ambitos=...).</summary>
        public const string AVISO_ARRANQUE_NESTO = NESTO + "," + NESTOAPI;
        public static readonly IReadOnlyList<string> OTRAS_APLICACIONES = new[] { ARIADNA, NESTOAPP };

        /// <summary>El ámbito es el de otra aplicación (Ariadna o NestoApp), no el de Nesto.</summary>
        public static bool EsDeOtraAplicacion(string ambito)
        {
            string texto = ambito?.Trim();
            foreach (string otra in OTRAS_APLICACIONES)
            {
                if (string.Equals(texto, otra, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public interface INovedadesService
    {
        /// <summary>
        /// Devuelve las novedades publicadas; con <paramref name="desdeVersion"/> solo las de
        /// versiones posteriores. Nunca lanza: ante cualquier error devuelve lista vacía
        /// (las novedades no deben bloquear el arranque de Nesto).
        /// </summary>
        Task<List<NovedadUsuario>> ObtenerNovedades(string desdeVersion = null);

        /// <summary>
        /// NestoAPI#495: las novedades de Nesto y de NestoAPI con Id mayor que <paramref name="desdeId"/>
        /// (GET api/Novedades?ambitos=Nesto,NestoAPI&amp;desdeId=n), de los perfiles del usuario. No lanza, pero si falla
        /// devuelve null (no una lista vacía): así quien la usa no da por vista ninguna novedad sin haberla leído.
        /// </summary>
        Task<List<NovedadUsuario>> ObtenerNovedadesDesdeId(int desdeId);

        /// <summary>
        /// Sugerencia 551: todas las publicadas, también las que no son de los perfiles del usuario
        /// (GET api/Novedades?todas=true). Como <see cref="ObtenerNovedades"/>, nunca lanza.
        /// </summary>
        Task<List<NovedadUsuario>> ObtenerTodasLasNovedades();

        /// <summary>Sugerencia 551: los perfiles con los que la API filtra las novedades. Lanza si la API falla.</summary>
        Task<PerfilesUsuarioNovedades> LeerMisPerfiles();

        /// <summary>
        /// Sugerencia 551 (Dirección / Informática): a quién afecta la novedad. Vacía = a todos. Lanza con el
        /// mensaje de la API.
        /// </summary>
        Task CambiarPerfiles(int novedadId, IEnumerable<string> perfiles);

        // NestoAPI#520: feedback. A diferencia de ObtenerNovedades, estos SÍ lanzan (con el mensaje de la
        // API) para que la ventana se lo cuente al usuario en vez de callarlo.

        /// <summary>1 me gusta, -1 no me gusta, 0 quitar el voto.</summary>
        Task VotarNovedad(int novedadId, short voto);
        Task<List<ComentarioNovedad>> LeerComentarios(int novedadId);
        /// <summary>
        /// Publica un comentario. <paramref name="capturasPng"/> es opcional (Nesto#578: una o varias capturas en PNG, en
        /// orden; null o vacía = sin capturas).
        /// </summary>
        Task<ComentarioNovedad> Comentar(int novedadId, string texto, IReadOnlyList<byte[]> capturasPng);
        /// <summary>La imagen única de antes de un comentario (o, si ya está en el blob, su primera captura).</summary>
        Task<byte[]> LeerImagenComentario(int comentarioId);
        /// <summary>Nesto#578 (NestoAPI#754): una captura (GET api/Novedades/Capturas/{id}).</summary>
        Task<byte[]> LeerCaptura(int capturaId);
        Task BorrarComentario(int comentarioId);

        // NestoAPI#526/#527: sugerencias de los usuarios y buscador. También lanzan con el mensaje de la API.

        /// <summary>Sugerencias abiertas (sin versión), las más votadas primero.</summary>
        Task<List<NovedadUsuario>> LeerSugerencias();
        /// <summary>Crea una sugerencia; <paramref name="capturasPng"/> es opcional (una o varias capturas en PNG).</summary>
        Task<NovedadUsuario> Sugerir(string texto, IReadOnlyList<byte[]> capturasPng);
        /// <summary>
        /// Nesto#532 (NestoAPI#650): como <see cref="Sugerir"/>, pero privada (solo la ven quien la envía y
        /// Dirección / Informática). Lanza con el mensaje de la API (p. ej. si aún no admite privadas).
        /// </summary>
        Task<NovedadUsuario> SugerirPrivada(string texto, IReadOnlyList<byte[]> capturasPng);
        /// <summary>
        /// NestoAPI#936: como <see cref="SugerirPrivada"/>, invitando a otros usuarios (sus <see cref="Mencionable.Clave"/> de
        /// <see cref="LeerInvitables"/>): también la ven, la comentan y les llegan sus avisos.
        /// </summary>
        Task<NovedadUsuario> SugerirPrivadaConInvitados(string texto, IReadOnlyList<byte[]> capturasPng, IReadOnlyList<string> invitados);
        /// <summary>
        /// NestoAPI#936: a quién puede invitar el usuario a una privada de ese ámbito (null = el de Nesto). Vacía si la API
        /// todavía no admite invitados. Lanza si falla.
        /// </summary>
        Task<List<Mencionable>> LeerInvitables(string ambito);
        /// <summary>NestoAPI#936: deja como invitados exactamente a <paramref name="claves"/> y devuelve los que quedan. Lanza si falla.</summary>
        Task<List<Mencionable>> CambiarInvitados(int novedadId, IReadOnlyList<string> claves);
        /// <summary>
        /// NestoAPI#558: «Algo no funciona». Mismo formulario que <see cref="Sugerir"/>, pero la API lo guarda
        /// como incidencia y le añade el contexto (versión, <paramref name="pantalla"/> y errores de ELMAH).
        /// </summary>
        Task<NovedadUsuario> AvisarAlgoNoFunciona(string texto, IReadOnlyList<byte[]> capturasPng, string pantalla);
        /// <summary>La captura de una sugerencia.</summary>
        Task<byte[]> LeerImagenNovedad(int novedadId);
        /// <summary>Novedades (con versión) y sugerencias (sin versión) que tienen todas las palabras.</summary>
        Task<List<NovedadUsuario>> Buscar(string texto);

        // Nesto#491 (NestoAPI#537): @menciones. Lanza si la API falla (la ventana se queda sin desplegable).

        /// <summary>Los usuarios de Nesto a los que se puede mencionar con @Nombre.</summary>
        Task<List<Mencionable>> LeerMencionables();

        /// <summary>
        /// Nesto#623: la novedad o sugerencia <paramref name="novedadId"/> de otra aplicación (Ariadna o NestoApp), con su
        /// <see cref="NovedadUsuario.Ambito"/> relleno; null si no está en ninguna. Para la campana: el aviso solo trae el id
        /// y lo que pide Nesto viene sin ámbito (solo el escritorio). Nunca lanza.
        /// </summary>
        Task<NovedadUsuario> LeerDeOtraAplicacion(int novedadId);

        /// <summary>
        /// La novedad o sugerencia <paramref name="novedadId"/>, sea de la aplicación que sea (GET api/Novedades/{id},
        /// NestoAPI#822): dice si es sugerencia (sin versión) o novedad con versión y su ámbito. Para saltar a ella desde la
        /// campana sin descargar listas enteras. null si no existe, no se puede ver, la API es anterior o falla: nunca lanza.
        /// </summary>
        Task<NovedadUsuario> LeerPorId(int novedadId);
    }
}

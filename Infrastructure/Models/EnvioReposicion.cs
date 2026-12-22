using System;
using System.Collections.Generic;
using System.Linq;

namespace Nesto.Infrastructure.Models
{
    // NestoAPI#553: la tienda prepara la reposición que manda a Algete y la termina (api/Reposiciones).
    // Espejo de los DTO de NestoAPI/Infraestructure/Reposiciones/PreparacionReposicion.cs.

    public class LineaReposicionEnPreparacion
    {
        /// <summary>La línea en el diario de salida: es la que se cambia con PUT …/EnPreparacion/Lineas/{NumeroOrden}.</summary>
        public int NumeroOrden { get; set; }
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string CodigoBarras { get; set; }
        /// <summary>
        /// NestoAPI#762: todos los códigos activos del producto (el principal el primero; también el interno 290…). Vacía si el
        /// producto no tiene ninguno: el origen tiene que etiquetarlo. Null con una API anterior: solo se sabe el principal.
        /// </summary>
        public List<string> CodigosBarras { get; set; }
        /// <summary>
        /// Nesto#605 (NestoAPI#797): producto sin código de barras del subgrupo MMP (muestras): se manda sin etiqueta (en el
        /// destino se cuenta tecleando). False con una API anterior: como siempre.
        /// </summary>
        public bool SinCodigoAdmitido { get; set; }
        public int Cantidad { get; set; }
        /// <summary>Stock en la tienda (el almacén de origen).</summary>
        public int StockOrigen { get; set; }
    }

    /// <summary>GET api/Reposiciones/EnPreparacion (y lo que contestan POST y PUT).</summary>
    public class ReposicionEnPreparacion
    {
        public string Empresa { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public string Diario { get; set; }
        public DateTime Fecha { get; set; }
        public string Usuario { get; set; }
        public List<LineaReposicionEnPreparacion> Lineas { get; set; } = new List<LineaReposicionEnPreparacion>();
        public int Unidades => (Lineas ?? new List<LineaReposicionEnPreparacion>()).Sum(l => l.Cantidad);
        /// <summary>
        /// 02/12/26 (Carlos): si quien la mira la puede descartar (la tienda que la prepara, Almacén, Dirección, Informática). Null con
        /// una API anterior: no se ofrece descartarla.
        /// </summary>
        public bool? PuedeDescartar { get; set; }
        /// <summary>02/12/26: lo que la API ve a medio preparar (líneas ya bajadas a 0). Lo leído en la pantalla no lo sabe la API.</summary>
        public bool AMedias { get; set; }
        /// <summary>02/12/26: «1 de 169 líneas ya está bajada a 0.» Null si no está a medias.</summary>
        public string ResumenAMedias { get; set; }
    }

    /// <summary>
    /// 02/12/26 (Carlos): la respuesta 200 de DELETE api/Reposiciones/EnPreparacion (descartar la reposición en preparación).
    /// Espejo de ResultadoDescartarReposicionDTO de NestoAPI.
    /// </summary>
    public class ResultadoDescartarReposicion
    {
        public string Empresa { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public int LineasBorradas { get; set; }
        public int Unidades { get; set; }
        public bool AMedias { get; set; }
        public string ResumenAMedias { get; set; }
        public int CabecerasCerradas { get; set; }
        /// <summary>«Reposición de Alcobendas a Algete descartada: 169 líneas, 412 unidades.»</summary>
        public string Mensaje { get; set; }
    }

    /// <summary>
    /// 02/12/26: el cuerpo del 409 REPOSICION_A_MEDIAS de DELETE api/Reposiciones/EnPreparacion (no se ha borrado nada). Espejo de
    /// ConflictoReposicionAMediasDTO de NestoAPI.
    /// </summary>
    public class ConflictoReposicionAMedias
    {
        public const string CODIGO = "REPOSICION_A_MEDIAS";

        public string Codigo { get; set; }
        public string Message { get; set; }
        public string Mensaje { get; set; }
        public string Resumen { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public int Lineas { get; set; }
        public int Unidades { get; set; }
        public int LineasBajadas { get; set; }
        public int ProductosLeidos { get; set; }
        public int UnidadesLeidas { get; set; }
    }

    public class LineaCrearReposicion
    {
        public string Producto { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>POST api/Reposiciones. Sin líneas, el servidor calcula la propuesta (el «Rellenar» de Nesto viejo).</summary>
    public class CrearReposicion
    {
        public string Empresa { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public DateTime? Fecha { get; set; }
        public List<LineaCrearReposicion> Lineas { get; set; }
        /// <summary>NestoAPI#577: quién la crea ('Nesto' | 'Ariadna' | 'Automatico'). Nesto manda siempre «Nesto».</summary>
        public string Herramienta { get; set; }
        /// <summary>
        /// NestoAPI#814, solo en la puntual: el compañero que la lleva a Algete (texto libre, «Manuel»). Null: el repartidor. Con
        /// compañero queda recogida en el acto, sin leer bultos.
        /// </summary>
        public string LaLleva { get; set; }
    }

    /// <summary>
    /// GET api/Reposiciones/AvisosAutomatica (NestoAPI#622): lo que ha hecho hoy el job con una reposición de la tienda que hay
    /// que decirle arriba: que no se ha rellenado (y por qué) o que se ha sumado a una que tenía sin enviar.
    /// Espejo de AvisoReposicionAutomaticaDTO de NestoAPI.
    /// </summary>
    public class AvisoReposicionAutomatica
    {
        public const string OMITIDA = "Omitida";
        public const string COMPLETADA = "Completada";

        public string Origen { get; set; }
        public string Destino { get; set; }
        public DateTime? Corte { get; set; }
        /// <summary><see cref="OMITIDA"/> o <see cref="COMPLETADA"/>.</summary>
        public string Tipo { get; set; }
        public string Texto { get; set; }
    }

    /// <summary>
    /// GET api/Reposiciones/ProximaLlegada (NestoAPI#577): la próxima reposición de una ruta según el calendario.
    /// Espejo de ProximaReposicionDTO de NestoAPI.
    /// </summary>
    public class ProximaReposicion
    {
        public string Origen { get; set; }
        public string Destino { get; set; }
        /// <summary>Día y hora de cierre: a esa hora la API rellena sola la reposición.</summary>
        public DateTime CierraEl { get; set; }
        public DateTime LlegaEl { get; set; }
        public DateTime PedidoSaleEl { get; set; }
        public int DiasHastaSalida { get; set; }
    }

    public class LineaTraspasoTerminado
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>POST api/Reposiciones/EnPreparacion/Terminar.</summary>
    public class ResultadoTerminarReposicion
    {
        public int NumTraspaso { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public string DiarioSalida { get; set; }
        public string DiarioEntrada { get; set; }
        public List<LineaTraspasoTerminado> Lineas { get; set; } = new List<LineaTraspasoTerminado>();
        public int Unidades => (Lineas ?? new List<LineaTraspasoTerminado>()).Sum(l => l.Cantidad);
        /// <summary>NestoAPI#814: en la puntual, el compañero que la lleva (null: el repartidor).</summary>
        public string LaLleva { get; set; }
        /// <summary>NestoAPI#814: cuándo se le entregó al compañero.</summary>
        public DateTime? FechaRecogida { get; set; }
    }

    /// <summary>
    /// Sugerencia 581: GET api/Reposiciones/Puntual/Producto, lo leído (o tecleado) en la reposición puntual. Espejo de
    /// ProductoReposicionPuntualDTO de NestoAPI.
    /// </summary>
    public class ProductoReposicionPuntual
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string CodigoBarras { get; set; }
        /// <summary>Las unidades que vale una lectura de ese código (la caja de 6 vale 6); 1 por la referencia.</summary>
        public int UnidadesPorLectura { get; set; } = 1;
        /// <summary>Stock en la tienda.</summary>
        public int StockOrigen { get; set; }
        /// <summary>
        /// Sugerencia 581 (Carlos, 13/10/26): lo que necesitan los pedidos pendientes de la tienda (y lo ya salido sin
        /// contabilizar): eso no se manda.
        /// </summary>
        public int Comprometido { get; set; }
        /// <summary>Sugerencia 581: lo que se puede mandar (stock − comprometido). Null con una API anterior: el stock.</summary>
        public int? Disponible { get; set; }
    }

    /// <summary>
    /// Sugerencia 581 (Carlos, 13/10/26): GET api/Reposiciones/Puntual/Estado: si hoy se puede hacer la reposición puntual y,
    /// si no, por qué; y si el repartidor ya se ha llevado la de hoy. Espejo de EstadoReposicionPuntualDTO de NestoAPI.
    /// </summary>
    public class EstadoReposicionPuntual
    {
        public const string SIN_VIAJE = "SinViaje";
        public const string SIN_RELLENAR = "SinRellenar";
        public const string SIN_ENVIAR = "SinEnviar";
        public const string RECOGIDA = "Recogida";
        public const string ABIERTA = "Abierta";
        /// <summary>Sugerencia 1760: día sin viaje del calendario y el repartidor ya ha hecho hoy su parada en la tienda.</summary>
        public const string REPARTIDOR_YA_PASO = "RepartidorYaPaso";

        public string Origen { get; set; }
        public string Destino { get; set; }
        /// <summary>SinViaje, SinRellenar, SinEnviar, Recogida o Abierta.</summary>
        public string Situacion { get; set; }
        public bool SePuede { get; set; }
        /// <summary>
        /// Por qué no se puede, tal cual («Hoy no hay viaje de Alcobendas a Algete.», «Todavía no se ha rellenado la de hoy (se
        /// rellena sola a las 9:00).», «Primero envía la de hoy.», «El repartidor ya se ha llevado…»). Null si se puede.
        /// </summary>
        public string Motivo { get; set; }
        /// <summary>Cuándo se rellena (o se rellenó) sola la de hoy. Null sin viaje hoy.</summary>
        public DateTime? CierreHoy { get; set; }
        /// <summary>Cuándo se marcó que el repartidor se la ha llevado. Null si no.</summary>
        public DateTime? FechaRecogida { get; set; }
        /// <summary>Quién lo marcó («NUEVAVISION\Paloma»).</summary>
        public string UsuarioRecogida { get; set; }
        /// <summary>Se puede pulsar «El repartidor ya se la ha llevado» (la de hoy enviada y sin marcar).</summary>
        public bool PuedeMarcarRecogida { get; set; }
        /// <summary>
        /// NestoAPI#772 (Nesto#590): los bultos de las reposiciones del viaje de hoy que el repartidor ya ha leído al recogerlos.
        /// Null con una API anterior.
        /// </summary>
        public int? BultosRecogidos { get; set; }
        /// <summary>NestoAPI#772: los bultos de las reposiciones del viaje de hoy de la ruta. Null con una API anterior.</summary>
        public int? BultosTotal { get; set; }
        /// <summary>NestoAPI#772: el repartidor que los está recogiendo (sin dominio).</summary>
        public string RepartidorRecogida { get; set; }
        /// <summary>NestoAPI#772: cuándo leyó el último bulto.</summary>
        public DateTime? FechaUltimoBultoRecogido { get; set; }
        /// <summary>NestoAPI#814: la puntual se puede mandar con un compañero (está el script de la columna LaLleva).</summary>
        public bool PuedeLlevarlaCompanero { get; set; }
        /// <summary>NestoAPI#814: el repartidor ya ha pasado: la puntual solo puede ir con un compañero.</summary>
        public bool SoloConCompanero { get; set; }
        /// <summary>Sugerencia 1760 (Carlos 22/12/26): hoy no hay viaje de la tienda a Algete en el calendario (la puntual va con el
        /// repartidor si tiene parada hoy en la tienda o, si no, con un compañero). False con una API anterior.</summary>
        public bool SinViajeCalendario { get; set; }
        /// <summary>Sugerencia 1760: algo que decir aunque se pueda («…el repartidor tiene parada hoy en Reina: se la llevará al pasar.»).</summary>
        public string Aviso { get; set; }
    }

    /// <summary>NestoAPI#772 (Nesto#590): un momento de la historia de una reposición o de uno de sus bultos.</summary>
    public class EventoSeguimiento
    {
        public DateTime? FechaHora { get; set; }
        /// <summary>Creada, Preparada, Recogida, Recibida (del traspaso); Etiquetado, Cargado, Entregado, Recogido, Descargado, Recibido (de un bulto).</summary>
        public string Tipo { get; set; }
        public string Usuario { get; set; }
        /// <summary>Repartidor o Almacen.</summary>
        public string Origen { get; set; }
        public string Detalle { get; set; }
    }

    /// <summary>NestoAPI#772: un bulto de la reposición, con su estado y su historia.</summary>
    public class BultoSeguimiento
    {
        public string Codigo { get; set; }
        public int Bulto { get; set; }
        public int Total { get; set; }
        public string Estado { get; set; }
        public List<EventoSeguimiento> Eventos { get; set; } = new List<EventoSeguimiento>();
        /// <summary>NestoAPI#906: se le hizo una foto al enviarlo (GET …/Bultos/{bulto}/Foto).</summary>
        public bool TieneFoto { get; set; }
    }

    /// <summary>NestoAPI#772: GET api/Reposiciones/{traspaso}/Seguimiento, la historia de una reposición por traspaso y por bulto.</summary>
    public class SeguimientoReposicion
    {
        public string Empresa { get; set; }
        public int Traspaso { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public string Herramienta { get; set; }
        /// <summary>NestoAPI#814: el compañero que lleva la puntual (null: el repartidor).</summary>
        public string LaLleva { get; set; }
        public List<EventoSeguimiento> Eventos { get; set; } = new List<EventoSeguimiento>();
        public List<BultoSeguimiento> Bultos { get; set; } = new List<BultoSeguimiento>();
    }

    /// <summary>Sugerencia 581: POST api/Reposiciones/Recogida, el repartidor ya se ha llevado la de hoy.</summary>
    public class MarcarRecogidaReposicion
    {
        public string Empresa { get; set; }
        public string Origen { get; set; }
        /// <summary>Null: Algete.</summary>
        public string Destino { get; set; }
    }

    /// <summary>Nesto#530 (NestoAPI#645): una etiqueta de bulto de la reposición enviada.</summary>
    public class BultoReposicion
    {
        /// <summary>«R81010-2».</summary>
        public string Codigo { get; set; }
        public int Bulto { get; set; }
        public int Total { get; set; }
        /// <summary>«81010 · bulto 2/3 · ALC→ALG».</summary>
        public string Texto { get; set; }
    }

    /// <summary>Nesto#530 (NestoAPI#645): POST api/Reposiciones/{traspaso}/Bultos (y Bultos/Reimprimir).</summary>
    public class BultosReposicion
    {
        public string Traspaso { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        /// <summary>La impresora de etiquetas del usuario (parámetro ImpresoraCodBarras) en la que se han impreso.</summary>
        public string Impresora { get; set; }
        public List<BultoReposicion> Bultos { get; set; } = new List<BultoReposicion>();
        public List<string> Avisos { get; set; } = new List<string>();
        /// <summary>
        /// Solo al reimprimir (NestoAPI 03/12/26): «2 etiquetas mandadas a \\RDS2016\etiquetas2. Si no sale ninguna, revise la
        /// impresora (papel, cinta, luz roja) o elija otra y vuelva a reimprimir.». Se enseña tal cual. Null al crear o con una API anterior.
        /// </summary>
        public string Mensaje { get; set; }
    }

    /// <summary>
    /// Cuerpo OPCIONAL de POST api/Reposiciones/{traspaso}/Bultos/Reimprimir (NestoAPI 03/12/26). Sin cuerpo: todas las etiquetas en
    /// la impresora de etiquetas del usuario, como siempre.
    /// </summary>
    public class PeticionReimprimirBultos
    {
        /// <summary>Solo este bulto (el 2 de «R81797-2»). Null: todos.</summary>
        public int? Bulto { get; set; }
        /// <summary>Otra impresora de GET api/Reposiciones/Bultos/Impresoras. Null: la del usuario.</summary>
        public string Impresora { get; set; }
    }

    /// <summary>GET api/Reposiciones/Bultos/Impresoras (NestoAPI 03/12/26): las impresoras de etiquetas en las que se puede reimprimir.</summary>
    public class ImpresoraEtiquetasBultos
    {
        /// <summary>ALG, REI o ALC; null en la del usuario cuando no es la de ningún almacén.</summary>
        public string Almacen { get; set; }
        /// <summary>«Algete», «Reina», «Alcobendas» o «La suya».</summary>
        public string Nombre { get; set; }
        /// <summary>«\\RDS2016\etiquetas2».</summary>
        public string Impresora { get; set; }
        /// <summary>Es la ImpresoraCodBarras de quien pregunta.</summary>
        public bool EsLaDelUsuario { get; set; }
    }

    /// <summary>
    /// NestoAPI#685: una reposición que ha salido de la tienda y aún no se ha recibido en el destino (GET
    /// api/Reposiciones/Enviadas). Con ella se reimprimen los bultos y el impreso cuando haga falta.
    /// </summary>
    public class ReposicionEnviada
    {
        public int Traspaso { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        /// <summary>«Algete».</summary>
        public string NombreDestino { get; set; }
        public DateTime? Fecha { get; set; }
        public string Usuario { get; set; }
        public int Lineas { get; set; }
        public int Unidades { get; set; }
        /// <summary>Cuántas etiquetas de bulto tiene; 0 si se mandó sin bultos.</summary>
        public int Bultos { get; set; }
        /// <summary>NestoAPI#814: la puntual la lleva un compañero («Manuel»). Null: el repartidor.</summary>
        public string LaLleva { get; set; }
        /// <summary>NestoAPI#814: cuándo se le entregó.</summary>
        public DateTime? FechaEntregada { get; set; }

        /// <summary>NestoAPI#814: «Entregada a Manuel a las 13:10». Null si la lleva el repartidor.</summary>
        public string Entrega => TextoEntregadaA(LaLleva, FechaEntregada);

        /// <summary>NestoAPI#814: «Entregada a Manuel a las 13:10» (el mismo texto que la API). Null sin compañero.</summary>
        public static string TextoEntregadaA(string laLleva, DateTime? fecha)
            => string.IsNullOrWhiteSpace(laLleva)
                ? null
                : $"Entregada a {laLleva.Trim()}" + (fecha.HasValue ? $" a las {fecha.Value:H:mm}" : string.Empty);
    }

    /// <summary>
    /// Sugerencia 1429: POST api/Reposiciones/Exceso (lo que una tienda tiene de más de una familia, grupo o subgrupo, para
    /// devolverlo a Algete). Espejo de PeticionExcesoReposicionDTO de NestoAPI.
    /// </summary>
    public class PeticionExcesoReposicion
    {
        public string Empresa { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public string Familia { get; set; }
        public string Grupo { get; set; }
        public string Subgrupo { get; set; }
        public List<string> Productos { get; set; }
        /// <summary>Sugerencia 1429 (Manuel): el nombre contiene (varias palabras = todas). También vale como filtro de selección.</summary>
        public string TextoNombre { get; set; }
        /// <summary>El nombre NO contiene (varias palabras = fuera si tiene cualquiera).</summary>
        public string TextoNombreExcluir { get; set; }
        /// <summary>Solo los de stock MAYOR que este número.</summary>
        public int? StockMinimo { get; set; }
        /// <summary>1..60: solo los que no se han vendido en la tienda en esos meses.</summary>
        public int? SinVentasEnMeses { get; set; }
        /// <summary>Cuántas dejar de cada uno en vez del máximo de la ficha (null = el máximo de la ficha).</summary>
        public int? DejarEnTienda { get; set; }
    }

    public class LineaExcesoReposicion
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
        public string Familia { get; set; }
        public string NombreFamilia { get; set; }
        public int Stock { get; set; }
        public int EnOtraReposicion { get; set; }
        public int Pendiente { get; set; }
        public int StockMaximo { get; set; }
        /// <summary>Sin máximo puesto en la tienda: se devuelve entero.</summary>
        public bool SinMaximo { get; set; }
        public int Exceso { get; set; }
        /// <summary>Sugerencia 1429: la última venta en la tienda de origen (null si no se ha vendido nunca o la API no la trae).</summary>
        public DateTime? UltimaVenta { get; set; }
    }

    public class ResultadoExcesoReposicion
    {
        public bool Ensayo { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public List<LineaExcesoReposicion> Lineas { get; set; } = new List<LineaExcesoReposicion>();
        public int NumeroLineas { get; set; }
        public int TotalUnidades { get; set; }
        public int LineasSinMaximo { get; set; }
        /// <summary>De verdad: la reposición creada (en preparación en la tienda). Null en el ensayo o sin exceso.</summary>
        public ReposicionEnPreparacion Reposicion { get; set; }
        public string Mensaje { get; set; }
        /// <summary>Sugerencia 1429: los filtros aplicados en una línea («Filtros: familia FABY; el nombre lleva «ESMALTE»; …»).</summary>
        public string Filtros { get; set; }
    }

    /// <summary>La API no ha aceptado la petición: el motivo que da (inventario en curso, stock negativo, sin permiso…).</summary>
    public class EnvioReposicionException : Exception
    {
        public EnvioReposicionException(string motivo) : base(motivo) { }

        public EnvioReposicionException(string motivo, int codigo) : base(motivo)
        {
            Codigo = codigo;
        }

        /// <summary>El código HTTP con el que ha contestado la API (null si no se sabe).</summary>
        public int? Codigo { get; }

        /// <summary>NestoAPI#577: 403, el usuario no puede hacer eso (p. ej. rellenar la reposición a mano).</summary>
        public bool EsSinPermiso => Codigo == 403;
    }

    /// <summary>
    /// 02/12/26: el 409 REPOSICION_A_MEDIAS al descartar: la reposición está a medio preparar y hay que confirmarlo expresamente
    /// (repetir con confirmarAMedias=true). No se ha borrado nada.
    /// </summary>
    public class ReposicionAMediasException : EnvioReposicionException
    {
        public ReposicionAMediasException(ConflictoReposicionAMedias conflicto)
            : base(TextoDe(conflicto), 409)
        {
            Conflicto = conflicto ?? new ConflictoReposicionAMedias { Codigo = ConflictoReposicionAMedias.CODIGO };
        }

        public ConflictoReposicionAMedias Conflicto { get; }

        private static string TextoDe(ConflictoReposicionAMedias conflicto)
        {
            string texto = !string.IsNullOrWhiteSpace(conflicto?.Message) ? conflicto.Message : conflicto?.Mensaje;
            return string.IsNullOrWhiteSpace(texto) ? "Esta reposición está a medio preparar. Confírmelo expresamente." : texto.Trim();
        }
    }
}

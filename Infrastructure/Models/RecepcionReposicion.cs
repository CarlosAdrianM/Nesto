using System;
using System.Collections.Generic;

namespace Nesto.Infrastructure.Models
{
    // NestoAPI#553: recibir una reposición en la tienda con el mismo contrato que Ariadna
    // (api/Almacen/Recepciones, tipo REPO). Espejo de RecepcionesDTO.cs de NestoAPI.

    /// <summary>Una reposición por recibir en el almacén (GET api/Almacen/Recepciones, solo las de tipo REPO).</summary>
    public class RecepcionPendiente
    {
        public string Tipo { get; set; }
        /// <summary>El número de traspaso.</summary>
        public string Documento { get; set; }
        /// <summary>«Reposición 80878».</summary>
        public string Titulo { get; set; }
        /// <summary>
        /// Sugerencia 581: la ha mandado la tienda aparte, con solo unos productos (no es la del calendario). El título ya lo
        /// dice («Reposición puntual 80951 desde Alcobendas»). False con una API anterior.
        /// </summary>
        public bool EsPuntual { get; set; }
        public DateTime? Fecha { get; set; }
        /// <summary>Lo que queda por recibir (en una recibida en parte, solo lo pendiente).</summary>
        public int Lineas { get; set; }
        public int Unidades { get; set; }

        // NestoAPI#673: recibida por partes. False / null con una API anterior.

        /// <summary>Ya se ha dado de alta una parte (lo leído) y el resto sigue pendiente.</summary>
        public bool RecibidaEnParte { get; set; }
        /// <summary>«Recibido en parte: 1 línea, 2 ud.». Null si no se ha recibido nada en parte.</summary>
        public string TextoRecibidaEnParte { get; set; }
        /// <summary>Lleva más de 2 días recibida en parte y sin terminar: hay que señalarla.</summary>
        public bool AvisarRecibidaEnParte { get; set; }
        /// <summary>El aviso tal cual («La reposición 80862 lleva más de 2 días recibida solo en parte…»). Null si no hay que avisar.</summary>
        public string AvisoRecibidaEnParte { get; set; }
    }

    public class LineaRecepcionReposicion
    {
        public string Producto { get; set; }
        public string Descripcion { get; set; }
        /// <summary>El código de barras principal (el de la ficha). Null si no tiene: <see cref="SinCodigo"/>.</summary>
        public string CodigoBarras { get; set; }
        /// <summary>
        /// NestoAPI#605: todos los códigos activos del producto (el principal, el primero). Vacía si no tiene o si la API es
        /// anterior a NestoAPI#605: entonces se casa solo por el principal.
        /// </summary>
        public List<string> CodigosBarras { get; set; } = new List<string>();
        public bool SinCodigo { get; set; }
        /// <summary>
        /// Nesto#605 (NestoAPI#797): producto sin código de barras del subgrupo MMP (muestras): no se etiqueta y, aunque la
        /// reposición se reciba solo escaneando, cuenta tecleando su referencia o la cantidad. False con una API anterior.
        /// </summary>
        public bool SinCodigoAdmitido { get; set; }
        public bool CodigoDuplicado { get; set; }
        /// <summary>Unidades enviadas.</summary>
        public int Cantidad { get; set; }
    }

    /// <summary>GET api/Almacen/Recepciones/REPO/{traspaso}.</summary>
    public class RecepcionReposicion
    {
        public string Tipo { get; set; }
        public string Documento { get; set; }
        public string Titulo { get; set; }
        /// <summary>
        /// Sugerencia 581: la ha mandado la tienda aparte, con solo unos productos (no es la del calendario). El título ya lo
        /// dice («Reposición puntual 80951 desde Alcobendas»). False con una API anterior.
        /// </summary>
        public bool EsPuntual { get; set; }
        public string Almacen { get; set; }
        /// <summary>Quien pregunta la puede terminar (su AlmacénPedidoVta es el de destino).</summary>
        public bool PuedeTerminar { get; set; }
        public bool SeTerminaDesdeAqui { get; set; }
        public List<LineaRecepcionReposicion> Lineas { get; set; } = new List<LineaRecepcionReposicion>();

        // Nesto#515 (NestoAPI#600): los textos de la confirmación, del tipo. Null con una API anterior: se usan los de antes.

        /// <summary>«¿Terminar la reposición 80905 con esto?».</summary>
        public string TituloConfirmacion { get; set; }
        /// <summary>Lo leído coincide con lo enviado.</summary>
        public string AvisoCoincide { get; set; }
        /// <summary>Lo leído no coincide (faltas, sobras o productos que no venían).</summary>
        public string AvisoNoCoincide { get; set; }
        /// <summary>Además, si falta algo. Null: nada que añadir.</summary>
        public string AvisoConFaltas { get; set; }
        /// <summary>Además, si sobra algo. Null: nada que añadir.</summary>
        public string AvisoConSobras { get; set; }
        /// <summary>Además, si algo de lo que sobra es lo dado por no servido (no aplica a reposiciones). Null: nada que añadir.</summary>
        public string AvisoConRecuperadas { get; set; }
        /// <summary>Además, si se ha leído algo que no venía. Null: nada que añadir.</summary>
        public string AvisoConAjenos { get; set; }

        // Nesto#530 (NestoAPI#645): etiquetas por bulto.

        /// <summary>
        /// Hay que leer la etiqueta de un bulto (R81010-2) antes de recibirla. False con una API anterior o en las reposiciones
        /// enviadas sin bultos (las de antes): se reciben como siempre.
        /// </summary>
        public bool ExigeEtiqueta { get; set; }
        /// <summary>Cuántos bultos lleva (0 si se envió sin bultos o con una API anterior).</summary>
        public int Bultos { get; set; }

        /// <summary>
        /// NestoAPI#645 (02/12/26): la reposición se quedó sin caja física (todo su contenido llegó en la caja de otra y se movió
        /// a esta con «Contarlo en la …»): se puede terminar sin leer su etiqueta. <see cref="ExigeEtiqueta"/> sigue a true.
        /// False con una API anterior.
        /// </summary>
        public bool SinCajaFisica { get; set; }
        /// <summary>
        /// NestoAPI#645: «Esta reposición no tiene caja propia: todo su contenido llegó en la caja de la reposición 81011. Se puede
        /// terminar sin leer su etiqueta.». Null si no es el caso.
        /// </summary>
        public string TextoSinCajaFisica { get; set; }
        /// <summary>NestoAPI#645: con <see cref="SinCajaFisica"/>, las reposiciones en cuya caja llegó («81011»). Null si no.</summary>
        public List<string> ContenidoEnReposiciones { get; set; }

        /// <summary>
        /// NestoAPI#673: se puede dar de alta solo lo leído y dejar el resto pendiente. False con una API anterior: entonces no se
        /// ofrece (una API anterior no conoce <see cref="TerminarRecepcionReposicion.Parcial"/> y la terminaría entera).
        /// </summary>
        public bool AdmiteRecibirEnParte { get; set; }
        /// <summary>NestoAPI#673: «Recibido en parte: 1 línea, 2 ud.» si ya se ha dado de alta una parte; null si no.</summary>
        public string TextoRecibidaEnParte { get; set; }
        /// <summary>
        /// NestoAPI#695: lo que hay que saber antes de leer, para enseñar tal cual («El 42267 se regularizó por inventario el 26/10
        /// a las 14:19 (+1, Paloma), después de enviar la reposición: compruebe que no se cuenta dos veces.»). Vacía con una API anterior.
        /// </summary>
        public List<string> Avisos { get; set; } = new List<string>();

        /// <summary>
        /// NestoAPI#762: se recibe solo escaneando (true en las reposiciones): nada de teclear cantidades; lo que llegue sin
        /// etiqueta se apunta unidad a unidad con «Sin etiqueta» y su motivo. False en las compras y con una API anterior.
        /// </summary>
        public bool SoloEscaneando { get; set; }
    }

    /// <summary>
    /// NestoAPI#762: POST api/Almacen/Recepciones/{tipo}/{documento}/SinEtiqueta. Ha llegado una unidad sin etiqueta (o con
    /// una que no se lee): se cuenta y la API avisa al origen y a Compras.
    /// </summary>
    public class PeticionSinEtiquetaRecepcion
    {
        public const string MOTIVO_NO_LLEVA = "NoLleva";
        public const string MOTIVO_NO_SE_LEE = "NoSeLee";
        public const string MOTIVO_OTRO = "Otro";

        public string Producto { get; set; }
        /// <summary><see cref="MOTIVO_NO_LLEVA"/>, <see cref="MOTIVO_NO_SE_LEE"/> u <see cref="MOTIVO_OTRO"/> (con comentario).</summary>
        public string Motivo { get; set; }
        /// <summary>Obligatorio con <see cref="MOTIVO_OTRO"/>; null en los demás.</summary>
        public string Comentario { get; set; }
        public int Unidades { get; set; } = 1;
        public string Dispositivo { get; set; }
    }

    /// <summary>NestoAPI#762: lo que contesta POST …/SinEtiqueta (200).</summary>
    public class ResultadoSinEtiquetaRecepcion
    {
        /// <summary>«Apuntada 1 unidad sin etiqueta de 17404: se ha avisado a Algete y a Compras.»</summary>
        public string Mensaje { get; set; }
        public List<string> Avisados { get; set; } = new List<string>();
    }

    public class LecturaRecepcionReposicion
    {
        public string Producto { get; set; }
        public int Cantidad { get; set; }
    }

    /// <summary>POST api/Almacen/Recepciones/REPO/{traspaso}/Terminar.</summary>
    public class TerminarRecepcionReposicion
    {
        /// <summary>Una vez por recepción: si la respuesta se pierde y se reenvía, no se recibe dos veces.</summary>
        public Guid IdRecepcion { get; set; }
        public List<LecturaRecepcionReposicion> Lecturas { get; set; } = new List<LecturaRecepcionReposicion>();
        public string Dispositivo { get; set; }
        /// <summary>Nesto#530 (NestoAPI#645): las etiquetas de los bultos leídas al recibirla (R81010-1, R81010-2…).</summary>
        public List<string> CodigosBulto { get; set; } = new List<string>();
        /// <summary>
        /// NestoAPI#673: dar de alta solo lo leído (nada que no viniera ni más de lo enviado) y dejar el resto pendiente, sin
        /// diferencias: se comparan al terminarla. IdRecepcion nuevo en cada parcial.
        /// </summary>
        public bool Parcial { get; set; }
    }

    public class DiferenciaRecepcionReposicion
    {
        public string Producto { get; set; }
        public string Descripcion { get; set; }
        public int Esperado { get; set; }
        public int Leido { get; set; }
        public int Diferencia => Leido - Esperado;
        /// <summary>No venía en la reposición.</summary>
        public bool Ajeno { get; set; }
    }

    public class ResultadoRecepcionReposicion
    {
        public string Documento { get; set; }
        public bool YaEstabaTerminada { get; set; }
        /// <summary>NestoAPI#673: se ha dado de alta solo lo leído y la reposición sigue pendiente con el resto.</summary>
        public bool Parcial { get; set; }
        /// <summary>NestoAPI#673: tras una parcial, los productos que siguen pendientes.</summary>
        public int LineasPendientes { get; set; }
        /// <summary>NestoAPI#673: tras una parcial, las unidades que siguen pendientes.</summary>
        public int UnidadesPendientes { get; set; }
        /// <summary>Lo que no coincide con lo enviado: ha entrado lo leído.</summary>
        public List<DiferenciaRecepcionReposicion> Diferencias { get; set; } = new List<DiferenciaRecepcionReposicion>();
        /// <summary>A quién se ha informado de las diferencias (quien creó el traspaso).</summary>
        public string AvisadoA { get; set; }
        public List<string> Avisos { get; set; } = new List<string>();
        /// <summary>
        /// NestoAPI#645 (02/12/26): se ha terminado sin leer su etiqueta porque no tenía caja física («Terminada sin leer su
        /// etiqueta: …» va en <see cref="Avisos"/>). False con una API anterior.
        /// </summary>
        public bool SinCajaFisica { get; set; }
        /// <summary>Nesto#515 (NestoAPI#600): «Lo recibido ya aparece en Ubicar». Ya va dentro de <see cref="Mensaje"/>.</summary>
        public string AvisoUbicar { get; set; }
        /// <summary>
        /// Nesto#515 (NestoAPI#600): todo lo que hay que enseñar al terminar, ya montado por el servidor (diferencias, a quién
        /// se ha avisado, Ubicar…). Null con una API anterior: se monta aquí.
        /// </summary>
        public string Mensaje { get; set; }
    }

    // Ariadna#51 (corte 2): lo leído de una recepción en curso vive en el servidor, compartido por Nesto y Ariadna
    // (GET/POST api/Almacen/Recepciones/{tipo}/{documento}/Lecturas). Si se corta la API al terminar, no se pierde nada.

    /// <summary>
    /// Ariadna#51: lo leído hasta ahora de la recepción en curso, ya sumado (de todos los equipos). Es la respuesta del GET y
    /// del POST de …/Lecturas.
    /// </summary>
    public class LecturasRecepcionReposicion
    {
        /// <summary>El de la recepción en curso, compartido por todos los equipos: es el que va al terminar.</summary>
        public Guid IdRecepcion { get; set; }
        /// <summary>Lo leído de cada producto (la suma de todos los apuntes).</summary>
        public List<LecturaRecepcionReposicion> Lecturas { get; set; } = new List<LecturaRecepcionReposicion>();
        /// <summary>Las etiquetas de los bultos leídas (R81010-1…).</summary>
        public List<string> CodigosBulto { get; set; } = new List<string>();
        /// <summary>Quién está recibiendo (o ha recibido) esta recepción en curso.</summary>
        public List<EquipoRecepcionReposicion> Equipos { get; set; } = new List<EquipoRecepcionReposicion>();
        /// <summary>
        /// NestoAPI#645 corte 2: solo en la respuesta del POST. Lo leído no es de esta reposición pero sí está pendiente en otra
        /// del mismo origen: «Este producto es de la reposición puntual 81011; ¿lo cuento en esa?». Null si no hay (o con una
        /// API anterior, que no lo manda: todo queda como siempre).
        /// </summary>
        public OtraReposicionRecepcion OtraReposicion { get; set; }
    }

    /// <summary>NestoAPI#645 corte 2: el aviso de que lo leído es de otra reposición pendiente del mismo origen.</summary>
    public class OtraReposicionRecepcion
    {
        /// <summary>El traspaso de la otra reposición («81011»): el que se manda a …/Lecturas/Mover.</summary>
        public string Documento { get; set; }
        /// <summary>«Puntual», «Automatica»… o null.</summary>
        public string Tipo { get; set; }
        public bool EsPuntual { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public string Producto { get; set; }
        public int CantidadPendiente { get; set; }
        /// <summary>El IdCliente de la lectura que ha hecho saltar el aviso (el que se manda a …/Lecturas/Mover).</summary>
        public Guid IdCliente { get; set; }
        /// <summary>«Este producto es de la reposición puntual 81011; ¿lo cuento en esa?».</summary>
        public string Texto { get; set; }
    }

    /// <summary>NestoAPI#645 corte 2: POST …/REPO/{traspaso}/Lecturas/Mover, «contarlo en la otra».</summary>
    public class MoverLecturaRecepcion
    {
        public Guid IdCliente { get; set; }
        public string Documento { get; set; }
        public string Dispositivo { get; set; }
    }

    /// <summary>NestoAPI#645 corte 2: la respuesta de …/Lecturas/Mover.</summary>
    public class ResultadoMoverLecturaRecepcion
    {
        /// <summary>False si ya estaba movida (un reintento): no se ha vuelto a mover nada.</summary>
        public bool Movida { get; set; }
        public string Producto { get; set; }
        public int Cantidad { get; set; }
        public string Documento { get; set; }
        /// <summary>«Contado en la reposición puntual 81011.» o «Ya estaba contado en…».</summary>
        public string Texto { get; set; }
        /// <summary>Lo leído en curso de ESTA reposición, después de mover (como el GET).</summary>
        public LecturasRecepcionReposicion Lecturas { get; set; }
        /// <summary>Lo leído en curso de la OTRA reposición.</summary>
        public LecturasRecepcionReposicion LecturasOtra { get; set; }
    }

    /// <summary>Ariadna#51: un usuario en un equipo que está recibiendo la misma recepción.</summary>
    public class EquipoRecepcionReposicion
    {
        public string Usuario { get; set; }
        /// <summary>«Ariadna», o el nombre del equipo en Nesto.</summary>
        public string Dispositivo { get; set; }
        /// <summary>Su última lectura.</summary>
        public DateTime? Ultima { get; set; }
    }

    /// <summary>
    /// Ariadna#51: un apunte de lo leído (POST …/Lecturas). Cantidad positiva al leer y negativa al quitar. Un
    /// <see cref="IdCliente"/> nuevo por apunte: si la respuesta se pierde y se reenvía, no se suma dos veces.
    /// </summary>
    public class LecturaEnCursoRecepcion
    {
        public Guid IdCliente { get; set; }
        /// <summary>El producto leído (null si es la etiqueta de un bulto).</summary>
        public string Producto { get; set; }
        /// <summary>La etiqueta del bulto leída (null si es un producto).</summary>
        public string CodigoBulto { get; set; }
        public int Cantidad { get; set; }
        public string Dispositivo { get; set; }
        public DateTime Fecha { get; set; }
    }

    /// <summary>Nesto#530 (NestoAPI#645): GET api/Reposiciones/Bultos/{codigo}, la etiqueta de un bulto leída al recibir.</summary>
    public class EtiquetaBultoReposicion
    {
        /// <summary>«R81010-2».</summary>
        public string Codigo { get; set; }
        public string Traspaso { get; set; }
        public int Bulto { get; set; }
        public int Total { get; set; }
        public string Origen { get; set; }
        public string Destino { get; set; }
        public bool Leido { get; set; }
        public DateTime? FechaLectura { get; set; }
    }

    /// <summary>
    /// Nesto#538: un producto que tiene el código leído al recibir (su referencia, o GET api/Productos/PorCodigoBarras, que
    /// mira el principal y los alternativos).
    /// </summary>
    public class ProductoCodigoRecepcion
    {
        public string Producto { get; set; }
        public string Nombre { get; set; }
    }

    /// <summary>La API no ha aceptado la petición: el motivo que da (sin permiso, ya terminada…).</summary>
    public class RecepcionReposicionException : Exception
    {
        public RecepcionReposicionException(string motivo) : base(motivo) { }
    }
}

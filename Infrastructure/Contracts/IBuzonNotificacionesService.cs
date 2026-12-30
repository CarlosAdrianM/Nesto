using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nesto.Infrastructure.Contracts
{
    /// <summary>
    /// Nesto#477: una notificación del buzón tal y como la devuelve la API (NotificacionBuzonDTO de
    /// NestoAPI#387). <see cref="Datos"/> dice a dónde lleva al pulsarla.
    /// </summary>
    public class NotificacionBuzon
    {
        /// <summary>Tipo que deja la API cuando el asistente contesta un comentario de Novedades.</summary>
        public const string TIPO_NOVEDAD_COMENTARIO = "NovedadComentario";

        /// <summary>
        /// Nesto#501: tipo del aviso de versión nueva (NestoAPI, POST api/Notificaciones/NuevaVersionNesto,
        /// ritual del deploy). Trae la versión en Datos["version"].
        /// </summary>
        public const string TIPO_NUEVA_VERSION_NESTO = "NuevaVersionNesto";

        /// <summary>NestoAPI#522: recordatorio diario a administración de las facturas pendientes de Verifactu.</summary>
        public const string TIPO_FACTURAS_PENDIENTES_VERIFACTU = "FacturasPendientesVerifactu";

        /// <summary>NestoAPI#522: la ventana (módulo Cajas) que abre ese recordatorio al pulsarlo.</summary>
        public const string VISTA_FACTURAS_PENDIENTES_VERIFACTU = "FacturasPendientesVerifactuView";

        /// <summary>
        /// NestoAPI#631 / Nesto#529: aviso a Compras de que el job mensual ha dejado propuestas de stock pendientes de decidir.
        /// </summary>
        public const string TIPO_PROPUESTAS_STOCK = "PropuestasStock";

        /// <summary>Nesto#529: la ventana (módulo Producto) que abre ese aviso al pulsarlo.</summary>
        public const string VISTA_PROPUESTAS_STOCK = "PropuestasStockView";

        /// <summary>
        /// Nesto#526 (NestoAPI#634): el aviso de que lo recibido en una reposición no coincide con lo enviado. Trae
        /// Datos["vista"] = <see cref="DATO_VISTA_DIFERENCIAS_REPOSICION"/> y abre <see cref="VISTA_DIFERENCIAS_REPOSICION"/>.
        /// </summary>
        public const string TIPO_RECEPCION_REPOSICION = "RecepcionReposicion";
        public const string DATO_VISTA_DIFERENCIAS_REPOSICION = "DiferenciasReposicion";
        /// <summary>Nesto#526: la ventana (módulo Producto) de las diferencias de reposición.</summary>
        public const string VISTA_DIFERENCIAS_REPOSICION = "DiferenciasReposicionView";

        /// <summary>
        /// NestoAPI#918 (club Oro y Platino): los avisos del club (ReglaAvisosClub de la API: zona de aviso, impagado, propuestas
        /// nuevas, cerca de Oro) traen Datos["vista"] = <see cref="DATO_VISTA_CLUB_ORO_PLATINO"/> y abren <see cref="VISTA_CLUB_ORO_PLATINO"/>.
        /// </summary>
        public const string DATO_VISTA_CLUB_ORO_PLATINO = "ClubOroPlatino";
        /// <summary>NestoAPI#918: la ventana (módulo Cliente) «Club Oro y Platino».</summary>
        public const string VISTA_CLUB_ORO_PLATINO = "ClubOroPlatinoView";

        /// <summary>
        /// Nesto#546 (NestoAPI#693): la fecha de entrega a la agencia prometida de un pedido se retrasa o se queda sin fecha
        /// (TextosPromesaRiesgo.TIPO_NOTIFICACION). Trae Datos["pedido"] y Datos["empresa"] y abre
        /// <see cref="VISTA_PEDIDOS_PROMESA_RIESGO"/> con ese pedido elegido, no el pedido suelto.
        /// </summary>
        public const string TIPO_PROMESA_EN_RIESGO = "PromesaEnRiesgo";
        /// <summary>Nesto#546: la ventana (módulo Cliente) «Pedidos con la fecha en riesgo».</summary>
        public const string VISTA_PEDIDOS_PROMESA_RIESGO = "PedidosPromesaRiesgoView";
        /// <summary>Nesto#546: parámetros de navegación con que la campana abre esa ventana en un pedido.</summary>
        public const string PARAMETRO_PROMESA_PEDIDO = "pedido";
        public const string PARAMETRO_PROMESA_EMPRESA = "empresa";

        /// <summary>
        /// Nesto#568 (NestoAPI#734): el almacén pregunta a Administración si un pedido con enlaces de pago pendientes sale con o
        /// sin reembolso (Datos["accion"] = <see cref="ACCION_CONSULTA_REEMBOLSO_CONSULTA"/>: abre <see cref="DIALOGO_CONSULTA_REEMBOLSO"/>
        /// con Datos["empresa"] y Datos["pedido"]), o Administración contesta («respuesta»: abre el pedido, como cualquier aviso de un pedido).
        /// </summary>
        public const string TIPO_CONSULTA_REEMBOLSO = "ConsultaReembolso";
        public const string ACCION_CONSULTA_REEMBOLSO_CONSULTA = "consulta";
        /// <summary>Nesto#568: el diálogo (módulo PedidoVenta) con el que Administración contesta.</summary>
        public const string DIALOGO_CONSULTA_REEMBOLSO = "ConsultaReembolsoDialog";

        /// <summary>
        /// Nesto#509 (Ariadna#8): un mozo dice que un dato de la ficha de un producto está mal. Trae Datos["avisoId"] y
        /// Datos["producto"]; se cierra con <see cref="RESULTADO_AVISO_CAMBIADO"/> o <see cref="RESULTADO_AVISO_ESTABA_BIEN"/>.
        /// </summary>
        public const string TIPO_AVISO_FICHA_PRODUCTO = "AvisoFichaProducto";
        public const string RESULTADO_AVISO_CAMBIADO = "Cambiado";
        public const string RESULTADO_AVISO_ESTABA_BIEN = "EstabaBien";

        /// <summary>
        /// Nesto#591 (NestoAPI#773): el repartidor pide entregar un reembolso sin cobrarlo. Trae Datos["autorizacionId"],
        /// Datos["envio"] y Datos["importe"]; Administración o Dirección lo autoriza o lo deniega desde la campana.
        /// </summary>
        public const string TIPO_AUTORIZACION_REEMBOLSO_REPARTO = "AutorizacionReembolsoReparto";
        /// <summary>Nesto#591: lo autorizó alguien por teléfono (solo aviso, para revisarlo).</summary>
        public const string TIPO_AUTORIZACION_REEMBOLSO_TELEFONICA = "AutorizacionReembolsoTelefonica";

        /// <summary>
        /// Caso 931007 (NestoAPI): alguien ha añadido productos a un pedido en preparación y pregunta a Almacén si entran en el envío de hoy
        /// (Datos["accion"] = <see cref="ACCION_AMPLIACION_PEDIDO_PREGUNTA"/>: urgente, se contesta «Sí, lo metemos» / «No llega»; Datos["id"],
        /// Datos["pedido"], Datos["productos"]). La respuesta a quien lo pidió comparte tipo («respuesta», normal: abre el pedido).
        /// </summary>
        public const string TIPO_AMPLIACION_PEDIDO = "AmpliacionPedidoEnPreparacion";
        public const string ACCION_AMPLIACION_PEDIDO_PREGUNTA = "pregunta";

        /// <summary>
        /// Nesto#634 (NestoAPI#623): ha entrado un lead de campaña. Trae Datos["empresa"], Datos["cliente"], Datos["contacto"] y
        /// Datos["origen"]; al pulsarlo se abre la ficha del cliente (<see cref="VISTA_FICHA_CLIENTE"/>).
        /// </summary>
        public const string TIPO_LEAD_NUEVO = "LeadNuevo";
        /// <summary>Nesto#634: el lead sigue sin llamar pasado el plazo. Mismos Datos que <see cref="TIPO_LEAD_NUEVO"/>.</summary>
        public const string TIPO_LEAD_SIN_LLAMAR = "LeadSinLlamar";
        /// <summary>Nesto#634: la ficha del cliente (la misma que abre «Editar» en el selector de clientes).</summary>
        public const string VISTA_FICHA_CLIENTE = "CrearClienteView";

        /// <summary>
        /// Nesto#635 (NestoAPI#855): un vendedor ha pedido una recogida (a Almacén). Trae Datos["id"], Datos["empresa"],
        /// Datos["cliente"] y Datos["contacto"]; al pulsarlo se abre <see cref="VISTA_RECOGIDAS_SOLICITADAS"/> con esa solicitud.
        /// </summary>
        public const string TIPO_RECOGIDA_SOLICITADA = "RecogidaSolicitada";
        /// <summary>Nesto#635: la solicitud lleva un día laborable sin contestar (a Almacén y a quien la pidió). Mismos Datos.</summary>
        public const string TIPO_RECOGIDA_SOLICITADA_SIN_RESPUESTA = "RecogidaSolicitadaSinRespuesta";
        /// <summary>Nesto#635: se ha anulado una recogida ya en marcha (lo que haya que hacer a mano lo dice la pantalla). Mismos Datos.</summary>
        public const string TIPO_RECOGIDA_SOLICITADA_ANULADA = "RecogidaSolicitadaAnulada";
        /// <summary>Nesto#635: la ventana (módulo Producto) «Recogidas solicitadas».</summary>
        public const string VISTA_RECOGIDAS_SOLICITADAS = "RecogidasSolicitadasView";
        /// <summary>Nesto#635: parámetros de navegación con que la campana abre esa ventana en una solicitud.</summary>
        public const string PARAMETRO_RECOGIDA_ID = "id";
        public const string PARAMETRO_RECOGIDA_EMPRESA = "empresa";
        public const string PARAMETRO_RECOGIDA_CLIENTE = "cliente";
        public const string PARAMETRO_RECOGIDA_CONTACTO = "contacto";
        /// <summary>Nesto#635: true si el aviso es de una anulada (ya no está entre las pendientes: se abre la pestaña del cliente).</summary>
        public const string PARAMETRO_RECOGIDA_ANULADA = "anulada";
        /// <summary>Carlos 20/11/26: la pestaña con que se abre la ventana (hoy solo <see cref="PESTANA_RECOGIDAS_NO_RECOGIDAS"/>).</summary>
        public const string PARAMETRO_RECOGIDAS_PESTANA = "pestana";
        /// <summary>Carlos 20/11/26: las recogidas que el repartidor marcó «No se ha recogido» y decide Almacén.</summary>
        public const string PESTANA_RECOGIDAS_NO_RECOGIDAS = "NoRecogidas";
        /// <summary>Carlos 20/11/26 (sugerencia 1277): la ventana (módulo Producto) «Envíos internos» entre sedes.</summary>
        public const string VISTA_ENVIOS_INTERNOS = "EnviosInternosView";

        /// <summary>
        /// NestoAPI#688/#858: el picking se ha terminado con faltas. Trae Datos["empresa"] y Datos["pedido"] (abre el pedido, como
        /// cualquier aviso de un pedido) y, si el pedido «todo junto» queda retenido, Datos["retenido"] = "true" y Datos["plazo"]
        /// (yyyy-MM-ddTHH:mm:ss): en el pedido sale la banda para decidir.
        /// </summary>
        public const string TIPO_PICKING_CON_FALTAS = "PickingConFaltas";
        /// <summary>NestoAPI#858: nadie decidió a tiempo y el pedido retenido espera a tenerlo completo. Datos["empresa"] y Datos["pedido"]: abre el pedido.</summary>
        public const string TIPO_PEDIDO_RETENIDO_POR_FALTA_ESPERAR = "PedidoRetenidoPorFaltaEsperar";

        /// <summary>
        /// Novedades 1258: alguien que no puede crear un pedido sin pasar la validación de ofertas y descuentos pide autorización (a quien
        /// puede darla). Trae Datos["id"]; al pulsarlo se abre <see cref="VISTA_AUTORIZACIONES_PEDIDO"/> en esa solicitud.
        /// </summary>
        public const string TIPO_AUTORIZACION_PEDIDO_PEDIDA = "AutorizacionPedidoPedida";
        /// <summary>
        /// Novedades 1258: la solicitud se ha contestado (al solicitante). Datos["id"], Datos["estado"] («Autorizada», «Denegada»…) y,
        /// si se autorizó, Datos["pedido"] con el pedido creado.
        /// </summary>
        public const string TIPO_AUTORIZACION_PEDIDO_RESUELTA = "AutorizacionPedidoResuelta";
        /// <summary>
        /// Nesto#657 (AutorizacionesPedido.TIPO_CERRADA de la API, 01/12/26): a los DEMÁS que podían autorizar una solicitud, cuando otro la
        /// autoriza o la deniega o quien la pidió la anula («… ya lo ha autorizado Carlos: es el pedido 931200.»). Trae Datos["id"],
        /// Datos["estado"], Datos["empresa"] y, si se creó el pedido, Datos["pedido"]: con pedido se abre el pedido; sin él, la ventana
        /// <see cref="VISTA_AUTORIZACIONES_PEDIDO"/> en esa solicitud.
        /// </summary>
        public const string TIPO_AUTORIZACION_PEDIDO_CERRADA = "AutorizacionPedidoCerrada";
        public const string ESTADO_AUTORIZACION_PEDIDO_AUTORIZADA = "Autorizada";
        public const string ESTADO_AUTORIZACION_PEDIDO_DENEGADA = "Denegada";
        /// <summary>Novedades 1258: la ventana (módulo Cliente) «Autorizaciones de pedidos».</summary>
        public const string VISTA_AUTORIZACIONES_PEDIDO = "AutorizacionesPedidoView";
        /// <summary>Novedades 1258: parámetro de navegación con que la campana abre esa ventana en una solicitud.</summary>
        public const string PARAMETRO_AUTORIZACION_PEDIDO_ID = "id";

        /// <summary>Nesto#635: si el tipo es uno de los avisos de recogidas solicitadas que abren la pantalla.</summary>
        public static bool EsAvisoRecogidaSolicitada(string tipo)
            => tipo == TIPO_RECOGIDA_SOLICITADA || tipo == TIPO_RECOGIDA_SOLICITADA_SIN_RESPUESTA || tipo == TIPO_RECOGIDA_SOLICITADA_ANULADA;

        /// <summary>
        /// Nesto#636 (NestoAPI#857, fase 3): un correo de seguimiento de una agencia que la API no ha sabido asignar a un pedido de compra
        /// (a Compras). Trae Datos["correo"] (Id del correo), Datos["agencia"] y Datos["codigo"]; al pulsarlo se abre
        /// <see cref="VISTA_ENVIOS_PROVEEDOR_POR_ASIGNAR"/> con el envío que contiene ese correo.
        /// </summary>
        public const string TIPO_COMPRA_SEGUIMIENTO_POR_ASIGNAR = "CompraSeguimientoPorAsignar";
        /// <summary>Nesto#636: la ventana (módulo Producto) «Envíos de proveedor por asignar».</summary>
        public const string VISTA_ENVIOS_PROVEEDOR_POR_ASIGNAR = "EnviosProveedorPorAsignarView";
        /// <summary>Nesto#636: el parámetro de navegación con el Id del correo del aviso (int).</summary>
        public const string PARAMETRO_CORREO_COMPRA = "correo";

        /// <summary>NestoAPI#880 (corte 2): aviso diario a Almacén de los bultos que faltaron en entregas incompletas y siguen pendientes.</summary>
        public const string TIPO_BULTOS_PENDIENTES_REPARTO = "BultosPendientesReparto";
        /// <summary>NestoAPI#880: la ventana «Bultos pendientes del reparto» (la registra el módulo Producto).</summary>
        public const string VISTA_BULTOS_PENDIENTES_REPARTO = "BultosPendientesView";

        /// <summary>
        /// Nesto#653 (NestoAPI#902): se ha sacado una pieza de un producto y la unidad queda incompleta (a Compras). Trae Datos["id"] (la
        /// ficha); al pulsarlo se abre <see cref="VISTA_PRODUCTOS_INCOMPLETOS"/> con esa ficha elegida.
        /// </summary>
        public const string TIPO_PRODUCTO_INCOMPLETO = "ProductoIncompleto";
        /// <summary>Nesto#653: la ventana (módulo Producto) «Unidades incompletas».</summary>
        public const string VISTA_PRODUCTOS_INCOMPLETOS = "ProductosIncompletosView";
        /// <summary>Nesto#653: el parámetro de navegación con el Id de la ficha (int).</summary>
        public const string PARAMETRO_PRODUCTO_INCOMPLETO_ID = "id";

        public int Id { get; set; }
        public string Titulo { get; set; }
        public string Cuerpo { get; set; }
        public Dictionary<string, string> Datos { get; set; }
        public DateTime FechaCreacion { get; set; }
        public bool Leida { get; set; }

        public string Tipo => Dato("tipo");

        /// <summary>
        /// Sugerencia 1183: la API pone Datos["mencion"] = "1" en el aviso al @mencionado en Novedades. Las de antes, sin el
        /// dato, no son menciones (se ven como siempre).
        /// </summary>
        public const string DATO_MENCION = "mencion";

        /// <summary>Sugerencia 1183: si es el aviso de que alguien le ha mencionado (@Usuario) en Novedades.</summary>
        public bool EsMencion => string.Equals(Dato(DATO_MENCION)?.Trim(), "1", StringComparison.Ordinal);

        /// <summary>El valor de <see cref="Datos"/> con esa clave (sin distinguir mayúsculas) o null.</summary>
        public string Dato(string clave)
        {
            if (Datos == null || clave == null)
            {
                return null;
            }
            foreach (KeyValuePair<string, string> par in Datos)
            {
                if (string.Equals(par.Key, clave, StringComparison.OrdinalIgnoreCase))
                {
                    return par.Value;
                }
            }
            return null;
        }

        /// <summary>El dato como número, o null si no está o no es un número.</summary>
        public int? DatoEntero(string clave)
            => int.TryParse(Dato(clave), out int valor) ? valor : (int?)null;
    }

    /// <summary>Si lo que pregunta una notificación del buzón ya se ha contestado, quién, cuándo y qué.</summary>
    public class EstadoSolicitudNotificacion
    {
        public bool Resuelta { get; set; }
        /// <summary>«Autorizada», «Denegada», «Telefonica», «ConReembolso»… (los mismos que <see cref="NotificacionResuelta.Resultado"/>).</summary>
        public string Resultado { get; set; }
        /// <summary>Sin dominio (en una telefónica, lo que escribió el repartidor).</summary>
        public string Respondio { get; set; }
        public DateTime? Fecha { get; set; }
    }

    /// <summary>
    /// Nesto#477: el buzón de notificaciones del usuario de Nesto (api/Notificaciones/Buzon). Manda
    /// SIEMPRE aplicacion=Nesto (sin ella la API entiende NestoApp). El usuario es el del token.
    /// Todos lanzan con el mensaje de la API; es quien llama el que decide si lo calla.
    /// </summary>
    public interface IBuzonNotificacionesService
    {
        /// <summary>Las notificaciones, de la más reciente a la más antigua.</summary>
        Task<List<NotificacionBuzon>> LeerBuzon(bool soloNoLeidas = false, int pagina = 1, int tamanoPagina = 20);
        Task<int> ContarNoLeidas();
        Task MarcarLeida(int id);
        /// <summary>Devuelve cuántas se han marcado.</summary>
        Task<int> MarcarTodasLeidas();
        Task Eliminar(int id);

        /// <summary>
        /// Nesto#509: cierra un aviso de dato mal en la ficha (POST api/Almacen/AvisosFicha/{avisoId}/Cerrar) con
        /// <see cref="NotificacionBuzon.RESULTADO_AVISO_CAMBIADO"/> o <see cref="NotificacionBuzon.RESULTADO_AVISO_ESTABA_BIEN"/>.
        /// Devuelve el texto de la API (lo que ha pasado). Lanza con su motivo (no es del equipo, ya cerrado…).
        /// </summary>
        Task<string> CerrarAvisoFicha(int avisoId, string resultado);

        /// <summary>
        /// Nesto#591 (NestoAPI#773): autoriza o deniega que el repartidor deje un reembolso sin cobrar
        /// (POST api/RepartoPropio/Autorizaciones/{id}/Responder). Devuelve el estado que queda («Autorizada» / «Denegada»). Lanza con
        /// el motivo de la API (sin permiso, ya contestada por otro o autorizada por teléfono…).
        /// </summary>
        Task<string> ResponderAutorizacionReembolso(int autorizacionId, bool autorizar, string comentario);

        /// <summary>
        /// Caso 931007 (NestoAPI): Almacén contesta si lo añadido a un pedido en preparación entra en el envío de hoy
        /// (POST api/PedidosVenta/AmpliacionesEnPreparacion/{id}/Respuesta). Devuelve el texto de la API (qué ha pasado: picking o pedido
        /// nuevo). Lanza con el motivo de la API (sin permiso, ya contestada…).
        /// </summary>
        Task<string> ResponderAmpliacionPedido(int solicitudId, bool entra, string motivo);

        /// <summary>
        /// Si lo que pregunta esa notificación (la autorización del repartidor, la de un pedido, una ampliación o una consulta de reembolso) ya está
        /// contestado. Null si su tipo no tiene dónde leerse. Lanza con el motivo de la API (sin red, sin permiso…).
        /// </summary>
        Task<EstadoSolicitudNotificacion> LeerEstadoSolicitud(NotificacionBuzon notificacion);

        /// <summary>
        /// Nesto#593 (NestoAPI#775): las notificaciones urgentes del usuario que siguen pendientes (GET api/Notificaciones/Urgentes). Lanza con
        /// el motivo de la API (quien llama lo calla).
        /// </summary>
        Task<List<NotificacionUrgente>> LeerUrgentes();
    }
}

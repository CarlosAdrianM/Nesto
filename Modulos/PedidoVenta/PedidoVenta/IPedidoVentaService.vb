Imports System.Collections.ObjectModel
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Models.Rectificativas
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

Public Interface IPedidoVentaService
    ''' <summary>La lista de pedidos. Sugerencia 1606: con <paramref name="soloMiCartera"/>, sin los que solo salen por haberlos creado el usuario.</summary>
    Function cargarListaPedidos(vendedor As String, verTodosLosVendedores As Boolean, mostrarPresupuestos As Boolean, Optional soloMiCartera As Boolean = False) As Task(Of ObservableCollection(Of ResumenPedido))
    Function cargarPedido(empresa As String, numero As Integer) As Task(Of PedidoVentaDTO)
    ''' <summary>
    ''' Novedad 1674: como <see cref="cargarPedido"/>, pero si la API contesta 404 (no existe en esa empresa) devuelve Nothing en vez de
    ''' lanzar. Cualquier otro fallo (red, 500…) lanza igual que <see cref="cargarPedido"/>.
    ''' </summary>
    Function cargarPedidoSiExiste(empresa As String, numero As Integer) As Task(Of PedidoVentaDTO)
    ''' <summary>
    ''' Sugerencia 1557: GET PedidosVenta/Buscar?empresa=&amp;texto= (número de cliente, trozo del nombre o teléfono; el alcance lo decide
    ''' la API por el usuario). API vieja → ApiSinBusqueda; 400 → Motivo con su mensaje. Cualquier otro fallo lanza.
    ''' </summary>
    Function BuscarPedidos(empresa As String, texto As String) As Task(Of ResultadoBuscarPedidos)
    Function cargarProducto(empresa As String, id As String, cliente As String, contacto As String, cantidad As Short) As Task(Of Producto)
    ''' <summary>
    ''' Sugerencia 1660: las últimas ventas (con albarán) de un producto a un cliente: GET PlantillaVentas/UltimasVentasProductoCliente,
    ''' el mismo que la plantilla de venta (hasta 10, incluidos los abonos). Un error lanza.
    ''' </summary>
    Function LeerUltimasVentasProductoCliente(empresa As String, cliente As String, producto As String) As Task(Of List(Of UltimaVentaProductoCliente))
    ' Nesto#420: devuelve los avisos operativos del servidor (RespuestaModificacionPedidoDTO);
    ' lista vacía si el PUT responde 204 sin cuerpo. Los llamantes que no los procesan pueden
    ' seguir haciendo Await sin capturar el resultado.
    Function modificarPedido(pedido As PedidoVentaDTO) As Task(Of List(Of AvisoPedidoModel))
    Function sacarPickingPedido(empresa As String, numero As Integer, Optional ignorarCierreCliente As Boolean = False) As Task
    Function sacarPickingPedido(cliente As String) As Task
    Function sacarPickingPedido() As Task
    ''' <summary>Sugerencia 854: picking de primera hora «Solo nuestra ruta» (AT y 16, entrega hasta hoy). GET api/Picking/RutasPropias.</summary>
    Function sacarPickingRutasPropias() As Task
    ''' <summary>30/12/26: GET api/Picking/ListaDia (cómo va la lista de hoy y qué picking se ofrece por defecto). Con error, lanza.</summary>
    Function LeerListaDiaPicking() As Task(Of ListaDiaPicking)
    ''' <summary>30/12/26: GET api/Picking/SoloOnline (tienda online y Amazon). Devuelve cuántos pedidos han salido.</summary>
    Function SacarPickingSoloOnline() As Task(Of Integer)
    ''' <summary>30/12/26: GET api/Picking/SiguienteTanda. Sin nada pendiente no es un error: Tanda = Nothing y su texto.</summary>
    Function SacarSiguienteTanda() As Task(Of ResultadoSiguienteTanda)
    ''' <summary>30/12/26: GET api/Picking/SaleHoy/PuedeMarcar.</summary>
    Function PuedeMarcarSaleHoy() As Task(Of Boolean)
    ''' <summary>30/12/26: POST api/Picking/{empresa}/{pedido}/SaleHoy. Devuelve el texto de la API; con error, lanza su mensaje.</summary>
    Function MarcarSaleHoy(empresa As String, pedido As Integer) As Task(Of String)
    ''' <summary>30/12/26: GET api/Picking/{empresa}/{pedido}/SaleHoy: el aviso de que puede llevar portes (el cliente ya tiene hoy un envío), o vacío.</summary>
    Function LeerAvisoSaleHoy(empresa As String, pedido As Integer) As Task(Of String)
    ''' <summary>NestoAPI#590: quita el picking de un pedido (POST api/Picking/{empresa}/{pedido}/QuitarPicking). Si el mozo ya ha
    ''' leído productos del pedido y no viene confirmado, devuelve las lecturas con NecesitaConfirmar (no se toca nada).</summary>
    Function QuitarPicking(empresa As String, pedido As Integer, confirmado As Boolean) As Task(Of ResultadoQuitarPicking)
    ''' <summary>Novedad 1146: lo mismo, pero solo de esas líneas (Nº Orden de LinPedidoVta).</summary>
    Function QuitarPickingLineas(empresa As String, pedido As Integer, confirmado As Boolean, lineas As List(Of Integer)) As Task(Of ResultadoQuitarPicking)
    ''' <summary>Novedad 1146: GET api/Picking/{empresa}/{pedido}/LineasConPicking (las líneas con picking y si se puede quitar).</summary>
    Function LeerLineasConPicking(empresa As String, pedido As Integer) As Task(Of List(Of LineaConPicking))
    ''' <summary>Sugerencia 575: pedidos que van por OnTime y seguramente saldrán por nuestra ruta (AT/16), con el alcance del
    ''' picking (un pedido, un cliente o, sin nada, el de rutas). Solo para almacén, antes de sacar el picking.</summary>
    Function LeerSugerenciasRutaPicking(empresa As String, numeroPedido As Integer, cliente As String) As Task(Of List(Of SugerenciaRutaPicking))
    ''' <summary>Sugerencia 575: pasa a nuestra ruta los pedidos marcados (solo si siguen con la ruta que se vio).</summary>
    Function CambiarRutaPedidos(cambios As IEnumerable(Of SugerenciaRutaPicking)) As Task(Of List(Of ResultadoCambioRutaPicking))
    Function CargarEnlacesSeguimiento(empresa As String, numero As Integer) As Task(Of List(Of EnvioAgenciaDTO))
    Function EnviarCobroTarjeta(cobroTarjetaCorreo As String, cobroTarjetaMovil As String, totalPedido As Decimal, pedido As String, empresa As String, cliente As String) As Task(Of ControlesUsuario.Models.RespuestaEnlacePago)
    Function CargarPedidosPendientes(empresa As String, cliente As String) As Task(Of ObservableCollection(Of Integer))
    ' Nesto#416/NestoAPI#324: sinPasarValidacion = el usuario confirmó "unir de todas formas"
    Function UnirPedidos(empresa As String, numeroPedidoOriginal As Integer, numeroPedidoAmpliacion As Integer, Optional sinPasarValidacion As Boolean = False) As Task(Of PedidoVentaDTO)
    Function CrearAlbaranVenta(empresa As String, numeroPedido As Integer) As Task(Of Integer)
    Function CrearFacturaVenta(empresa As String, numeroPedido As Integer) As Task(Of CrearFacturaResponseDTO)
    ''' <summary>
    ''' Carlos 01/12/26 (Ley 3/2004): lo mismo diciendo si el usuario acepta facturar por encima de los 60 días desde la entrega
    ''' (False: si supera, 409 PLAZO_LEGAL_SIN_ACEPTAR sin facturar; Nothing: como antes). Los errores llegan como
    ''' <see cref="ErrorApiFacturacionException"/>.
    ''' </summary>
    Function CrearFacturaVenta(empresa As String, numeroPedido As Integer, plazoLegalAceptado As Boolean?) As Task(Of CrearFacturaResponseDTO)
    ''' <summary>Carlos 01/12/26: POST api/Facturas/FacturarLoServido (ensayo o de verdad). Errores como <see cref="ErrorApiFacturacionException"/>.</summary>
    Function FacturarLoServido(peticion As FacturarLoServidoRequestDTO) As Task(Of FacturarLoServidoDTO)
    ''' <summary>NestoAPI#582: las notas de entrega de ese pedido que siguen sin fecha de entrega.</summary>
    Function LeerNotasEntregaSinFecha(empresa As String, numeroPedido As Integer) As Task(Of List(Of NotaEntregaSinFecha))
    ''' <summary>
    ''' Nesto#645: lo que queda pendiente de cobro de un documento (la factura recién creada) en el extracto del cliente
    ''' (GET api/ExtractosCliente?cliente=, lo pendiente de todas las empresas), sumando sus efectos de esa empresa. 0 si no
    ''' queda nada; si la API falla, lanza.
    ''' </summary>
    Function LeerPendienteDocumento(empresa As String, cliente As String, documento As String) As Task(Of Decimal)
    ''' <summary>NestoAPI#582: pone la fecha de entrega a una nota de entrega (y le quita el aviso de «sin fecha»).</summary>
    Function PonerFechaEntregaNota(empresa As String, nota As Integer, fechaEntrega As Date) As Task
    ''' <summary>
    ''' Sugerencia 1608: POST api/PedidosVenta/{empresa}/{nota}/EntregarAhora. Da por entregada hoy una nota de entrega sin picking (se
    ''' entrega en mano): fecha de hoy y proceso de la nota en un paso. Si la API no puede, lanza con su motivo.
    ''' </summary>
    Function EntregarNotaAhora(empresa As String, nota As Integer) As Task
    ''' <summary>
    ''' Novedad 1564: POST api/PedidosVenta/{empresa}/{pedido}/PagarTodoYServirLoQueFalta {Entrega, Ensayo}. Con ensayo solo calcula
    ''' qué se lleva hoy la clienta y qué queda; sin él lo escribe. Si la API no puede, lanza con su motivo.
    ''' Novedad 1711: <paramref name="noSeLlevaHoy"/>, las líneas que no se lleva hoy aunque haya stock (vacía o Nothing: no se manda).
    ''' </summary>
    Function PagarTodoYServirLoQueFalta(empresa As String, pedido As Integer, entrega As String, ensayo As Boolean,
                                        noSeLlevaHoy As IEnumerable(Of LineaNoSeLlevaHoyDTO)) As Task(Of ResultadoPagarTodoYServirLoQueFaltaDTO)
    ''' <summary>Nesto#552: las líneas pendientes de entregar de todos los almacenes (filtros opcionales).</summary>
    Function LeerPendientesEntregar(empresa As String, almacen As String, producto As String, vendedor As String) As Task(Of List(Of LineaPendienteEntregar))
    ''' <summary>Sugerencia 1627: las mismas líneas agrupadas por la API, una fila por pedido.</summary>
    Function LeerPendientesEntregarPorPedido(empresa As String, almacen As String, producto As String, vendedor As String) As Task(Of List(Of PedidoPendienteEntregar))
    ''' <summary>Nesto#552: las mismas líneas en Excel (.xlsx), generado por la API. Sugerencia 1627: con <paramref name="porPedido"/>, una fila por pedido.</summary>
    Function DescargarPendientesEntregarExcel(empresa As String, almacen As String, producto As String, vendedor As String, porPedido As Boolean) As Task(Of Byte())
    Function CargarFactura(empresa As String, numeroFactura As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of Byte())
    Function DescargarFactura(empresa As String, numeroFactura As String, cliente As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of String)
    Function CargarAlbaran(empresa As String, numeroAlbaran As Integer, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of Byte())
    Function DescargarAlbaran(empresa As String, numeroAlbaran As Integer, cliente As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of String)
    Function CrearPedido(pedido As PedidoVentaDTO) As Task(Of Integer)
    ''' <summary>Feria online 11/26: ¿hay que proponer pago al contado? (POST api/PedidosVenta/AvisoCondicionesCampana). Nothing si falla.</summary>
    Function ConsultarAvisoCondicionesCampana(pedido As PedidoVentaDTO) As Task(Of AvisoCondicionesCampanaRespuesta)
    ''' <summary>NestoAPI#889 (Black Friday 2026): ¿hay algo de una campaña «solo en stock» sin stock? (POST api/PedidosVenta/AvisoCampanaSoloEnStock). Nothing si falla.</summary>
    Function ConsultarAvisoCampanaSoloEnStock(pedido As PedidoVentaDTO) As Task(Of AvisoCampanaSoloEnStockRespuesta)
    ''' <summary>Nesto#484 / NestoAPI#518: modo sugerido y modos permitidos para el pedido tal cual está en pantalla.
    ''' Nothing si la API falla (el combo se queda con todas las opciones, como antes).</summary>
    Function ModoServicioSugerido(pedido As PedidoVentaDTO) As Task(Of ModoServicioSugeridoDTO)
    ''' <summary>Nesto#493 / NestoAPI#542: modo de facturación que rige y modos permitidos para el pedido tal cual está
    ''' en pantalla (solo depende de cliente, plazos y periodo, no del stock). Nothing si la API falla.</summary>
    Function ModoFacturacionSugerido(pedido As PedidoVentaDTO) As Task(Of ModoFacturacionSugeridoDTO)
    ''' <summary>NestoAPI#688: la regla única de combinaciones (POST api/PedidosVenta/OpcionesModos). Con una API anterior
    ''' (404) se monta con los dos endpoints viejos (EsApiAnterior). Nothing si la API falla.</summary>
    Function OpcionesModos(pedido As PedidoVentaDTO) As Task(Of OpcionesModosDTO)
    ''' <summary>NestoAPI#688: marca o desmarca «Servir lo pendiente en cuanto haya stock» en una nota de entrega
    ''' (POST api/PedidosVenta/{empresa}/{nota}/ServirPendienteAlHaberStock). Si la API lo rechaza (con picking, sin
    ''' preparar la BD...), lanza una excepción con su mensaje tal cual.</summary>
    Function CambiarServirPendienteNota(empresa As String, nota As Integer, valor As Boolean, usuario As String) As Task
    ''' <summary>Nesto#579 / NestoAPI#757: cambia tipo, bultos y factura original de una nota de entrega
    ''' (PUT api/NotasEntrega/{empresa}/{pedido}/Cabecera). Devuelve la cabecera como queda; si la API lo rechaza
    ''' (no es nota, recogida sin bultos, factura de otro cliente, parada ya entregada...), lanza una excepción con su mensaje tal cual.</summary>
    Function CambiarCabeceraNotaEntrega(empresa As String, pedido As Integer, tipo As String, bultos As Integer, facturaOriginal As String) As Task(Of NotaEntregaCabeceraDTO)
    ''' <summary>NestoAPI#881: los tipos de servicio técnico (GET api/RepartoPropio/TiposServicioTecnico). Sin el script de la API, vacía.</summary>
    Function LeerTiposServicioTecnico() As Task(Of List(Of TipoServicioTecnicoDTO))
    ''' <summary>NestoAPI#881: el servicio técnico de una nota (GET api/NotasEntrega/{empresa}/{pedido}/ServicioTecnico).</summary>
    Function LeerServicioTecnicoNota(empresa As String, pedido As Integer) As Task(Of ServicioTecnicoNotaDTO)
    ''' <summary>
    ''' NestoAPI#881: pone, cambia o (con el tipo vacío) quita el servicio técnico de una nota (PUT api/NotasEntrega/{empresa}/{pedido}/ServicioTecnico).
    ''' Por nombre: si el tipo no existe, la API lo crea. Si la API lo rechaza, lanza una excepción con su mensaje tal cual.
    ''' </summary>
    Function CambiarServicioTecnicoNota(empresa As String, pedido As Integer, tipo As String, minutos As Integer?) As Task(Of ServicioTecnicoNotaDTO)
    ''' <summary>Nesto#580 / NestoAPI#758: el PDF de la nota de entrega o de recogida con su código de barras NE/NR
    ''' (GET api/NotasEntrega/{empresa}/{pedido}/Documento). Vale también para las notas de Nesto viejo; no crea la parada.</summary>
    Function CargarDocumentoNotaEntrega(empresa As String, pedido As Integer) As Task(Of Byte())
    ''' <summary>Nesto#580: el mismo PDF guardado en Descargas, para abrirlo en pantalla. Devuelve la ruta del fichero.</summary>
    Function DescargarDocumentoNotaEntrega(empresa As String, pedido As Integer, cliente As String) As Task(Of String)
    ''' <summary>Nesto#580 / NestoAPI#758: la API imprime por la Zebra las etiquetas de recogida NR{Pedido}-{N}
    ''' (POST api/NotasEntrega/{empresa}/{pedido}/EtiquetasRecogida). Solo notas de recogida; si la API lo rechaza,
    ''' lanza una excepción con su mensaje tal cual.</summary>
    Function ImprimirEtiquetasRecogida(empresa As String, pedido As Integer, impresora As String) As Task(Of EtiquetasRecogidaRespuestaDTO)
    ''' <summary>Nesto#581 / NestoAPI#760: la nota de recogida de una etiqueta NR{Pedido}-{N} o NR{Pedido}
    ''' (GET api/NotasEntrega/Recogidas/{codigo}). Si no es una recogida (404) o la API lo rechaza, lanza con su mensaje.</summary>
    Function LeerRecogida(codigo As String) As Task(Of RecogidaDTO)
    ''' <summary>Nesto#581 / NestoAPI#760: crea (o devuelve, si ya estaba) el pedido de abono de la recogida
    ''' (POST api/NotasEntrega/Recogidas/Abono). Si el repartidor no la ha marcado como recogida y no se fuerza, lanza
    ''' <see cref="RecogidaNoRecogidaException"/>; cualquier otro rechazo, una excepción con el mensaje de la API.</summary>
    Function CrearAbonoRecogida(codigo As String, forzar As Boolean) As Task(Of AbonoRecogidaDTO)
    ''' <summary>Nesto#489 / NestoAPI#533: pide a almacén el cambio de modo de un pedido con picking. Devuelve el texto
    ''' de la API para enseñarlo; si la API lo rechaza, lanza una excepción con su mensaje.</summary>
    Function SolicitarCambioModo(empresa As String, pedido As Integer, modoDeseado As Byte, comentario As String) As Task(Of String)
    ''' <summary>Nesto#629 (NestoAPI#722): manda el correo a logística para aplazar un envío que ya tiene la agencia. Devuelve
    ''' el Mensaje de la API; si la API lo rechaza, lanza una excepción con su mensaje.</summary>
    Function AvisarLogisticaAplazamiento(empresa As String, numero As Integer, fecha As Date, envio As Integer?, comentario As String) As Task(Of String)
    Function CargarParametrosIva(empresa As String, ivaCabecera As String) As Task(Of List(Of ParametrosIvaBase))

    ''' <summary>
    ''' Obtiene los documentos de impresión para un pedido ya facturado.
    ''' Genera PDFs con las copias y bandeja apropiadas según el tipo de ruta.
    ''' </summary>
    ''' <param name="empresa">Empresa del pedido</param>
    ''' <param name="numeroPedido">Número del pedido</param>
    ''' <param name="numeroFactura">Número de factura (opcional, Nothing o "FDM" si es fin de mes)</param>
    ''' <param name="numeroAlbaran">Número de albarán (opcional)</param>
    ''' <returns>Documentos listos para imprimir</returns>
    Function ObtenerDocumentosImpresion(empresa As String, numeroPedido As Integer, Optional numeroFactura As String = Nothing, Optional numeroAlbaran As Integer? = Nothing) As Task(Of DocumentosImpresionPedidoDTO)

    ''' <summary>
    ''' Verifica si un pedido debe imprimir documento físico según sus comentarios.
    ''' Detecta frases como "factura física", "factura en papel", "albarán físico".
    ''' </summary>
    ''' <param name="comentarios">Comentarios del pedido</param>
    ''' <returns>True si debe imprimir documento físico</returns>
    Function DebeImprimirDocumento(comentarios As String) As Task(Of Boolean)

    ''' <summary>
    ''' Copia las líneas de una factura a un pedido nuevo o existente.
    ''' Útil para crear rectificativas rápidas o traspasar facturas entre clientes.
    ''' Issue #85
    ''' </summary>
    ''' <param name="request">Parámetros de la copia</param>
    ''' <returns>Resultado con los números de documentos creados</returns>
    Function CopiarFactura(request As CopiarFacturaRequestDTO) As Task(Of CopiarFacturaResponseDTO)
    ''' <summary>NestoAPI#899/#863 (Nesto#638): las líneas de una factura con lo ya abonado, para elegir qué se copia.</summary>
    Function LeerLineasCopiarFactura(empresa As String, factura As String) As Task(Of Models.Rectificativas.LineasFacturaParaCopiarDTO)

    ''' <summary>
    ''' Obtiene el cliente y empresa asociados a una factura.
    ''' Busca primero en la empresa especificada, si no encuentra busca en todas.
    ''' Issue #85
    ''' </summary>
    ''' <param name="empresa">Empresa preferida para buscar la factura</param>
    ''' <param name="numeroFactura">Numero de factura</param>
    ''' <returns>ClienteFacturaDTO con empresa y cliente, o Nothing si no se encuentra</returns>
    Function ObtenerClientePorFactura(empresa As String, numeroFactura As String) As Task(Of Models.Rectificativas.ClienteFacturaDTO)
    Function CalcularPortes(empresa As String, pedido As Integer) As Task(Of ResultadoPortesDTO)
    Function CalcularPortesPost(input As PedidoPortesInputDTO) As Task(Of ResultadoPortesDTO)
    Function CrearEtiquetaPendiente(empresa As String, pedido As Integer, agencia As Integer, retorno As Short) As Task
    ' NestoAPI#352: grupos de producto (tabla GruposProducto vía API) para el diálogo que
    ' pregunta por cuál comisiona una línea de inmovilizado.
    Function LeerGruposProducto() As Task(Of List(Of GrupoProductoDTO))
    Function EliminarEtiquetaPendiente(numeroEnvio As Integer) As Task
    ' Nesto#420: resta un importe (la comisión quitada) del reembolso de un envío aún no
    ' tramitado. Devuelve el reembolso resultante. La regla RESTAR (no recalcular) y las
    ' validaciones (envío tramitado = intocable) viven en el servidor.
    Function RestarReembolsoEnvio(numeroEnvio As Integer, importe As Decimal) As Task(Of Decimal)
    ' Nesto#496 / NestoAPI#519: pasa el pedido a otro cliente y lo recalcula en la API. Lanza ValidationException
    ' si con el cliente nuevo no pasa la validación (se puede forzar con creadoSinPasarValidacion).
    Function CambiarCliente(empresa As String, numero As Integer, cliente As String, contacto As String, creadoSinPasarValidacion As Boolean) As Task(Of CambiarClientePedidoRespuestaModel)
    ' NestoAPI#698: retiene el pedido hasta nuevo aviso (hastaFecha Nothing) o hasta una fecha. Devuelve la retención creada;
    ' lanza una excepción con el motivo de la API si no se puede (ya retenido, sin motivo, nada pendiente...).
    Function RetenerPedido(empresa As String, numero As Integer, motivo As String, hastaFecha As Date?) As Task(Of RetencionPedidoDTO)
    ' NestoAPI#698: libera el pedido retenido (vuelve a su modo anterior). Devuelve la retención cerrada (con Liberado).
    Function LiberarPedido(empresa As String, numero As Integer) As Task(Of RetencionPedidoDTO)
    ' NestoAPI#698: la retención activa del pedido, o Nothing si no está retenido (204).
    Function LeerRetencion(empresa As String, numero As Integer) As Task(Of RetencionPedidoDTO)
    ' Sugerencia 396 de Novedades: IBAN, beneficiario, concepto, importe y el texto para copiar de un pedido
    ' prepago por transferencia. Lanza una excepción con el motivo si la API no los da (404, sin cuenta...).
    Function LeerDatosTransferencia(empresa As String, numero As Integer) As Task(Of DatosTransferenciaPedidoModel)
    ''' <summary>Nesto#510: lo que viaja hacia ese almacén en una reposición (pendiente de recibir o en preparación),
    ''' de esos productos. Lista vacía si no hay nada; lanza una excepción si la API falla.</summary>
    Function LeerEnTransito(empresa As String, almacen As String, productos As IEnumerable(Of String)) As Task(Of List(Of ProductoEnTransito))
    ''' <summary>Nesto#562 (NestoAPI#723): si el cliente exige el P.O. («Su pedido») en todos sus pedidos (lo lee de la ficha,
    ''' GET Clientes). Es una ayuda para resaltar el campo: si algo falla, devuelve False y el servidor sigue mandando.</summary>
    Function LeerSuPedidoObligatorio(empresa As String, cliente As String) As Task(Of Boolean)
    ''' <summary>Sugerencia 1554: el teléfono y los correos (con su cargo) de la ficha del cliente y contacto, para proponer el móvil y
    ''' el correo del cobro con tarjeta (GET Clientes/GetClienteCrear, la misma que usa la plantilla). Nothing si algo falla; nunca lanza.</summary>
    Function LeerContactoCobroTarjeta(empresa As String, cliente As String, contacto As String) As Task(Of DatosContactoCobroTarjeta)
    ''' <summary>Nesto#588 (NestoAPI#764): la fecha de entrega mínima de la API (GET PedidosVenta/FechaAjustada) con el código postal
    ''' de entrega: los pedidos de ruta interna con día de reparto dan el próximo día de su ruta. Lanza si la API falla.</summary>
    Function CalcularFechaEntregaAjustada(fecha As Date, ruta As String, almacen As String, codigoPostal As String) As Task(Of Date)
    ''' <summary>Nesto#562 (NestoAPI#723): pone el P.O. en una factura ya emitida, y en su pedido (PUT Facturas/{empresa}/{numero}/SuPedido).
    ''' Devuelve el P.O. puesto y el que tenía; lanza una excepción con el motivo de la API (403, 404, 400...).</summary>
    Function PonerSuPedidoFactura(empresa As String, numeroFactura As String, suPedido As String) As Task(Of SuPedidoFacturaModel)
    ''' <summary>NestoAPI#858 (punto 4): los pedidos «todo junto» retenidos por una falta que puede ver el usuario
    ''' (GET PedidosVenta/RetenidosPorFalta). Lanza si la API falla (también el 503 sin script).</summary>
    Function LeerRetenidosPorFalta() As Task(Of List(Of RetencionPorFaltaModel))
    ''' <summary>NestoAPI#858 (punto 4): «ServirLoQueHay» o «Esperar» (POST PedidosVenta/{empresa}/{pedido}/RetencionPorFalta/Decidir).
    ''' Lanza una excepción con el mensaje de la API tal cual (400, 403, 409, 503).</summary>
    Function DecidirRetencionPorFalta(empresa As String, numero As Integer, decision As String) As Task(Of RetencionPorFaltaModel)
    ''' <summary>Nesto#642 (NestoAPI#873): la versión del pedido ahora y quién lo tocó el último (GET PedidosVenta/{empresa}/{numero}/Version).
    ''' Nothing si la API no contesta; nunca lanza.</summary>
    Function LeerVersionPedido(empresa As String, numero As Integer) As Task(Of VersionPedidoModel)
    ''' <summary>Novedades 1283: borra el pedido entero (DELETE PedidosVenta?empresa=&amp;numero=[&amp;anularInscripcionesEventos=true]).
    ''' Lanza <see cref="InscripcionesEventoAnularException"/> si justifica inscripciones gratuitas a eventos (se pregunta y se repite
    ''' con anularInscripcionesEventos) y una excepción con el mensaje de la API tal cual si no lo deja borrar.</summary>
    Function BorrarPedido(empresa As String, numero As Integer, anularInscripcionesEventos As Boolean) As Task
End Interface

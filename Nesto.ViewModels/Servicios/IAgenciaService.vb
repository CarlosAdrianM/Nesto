Imports System.Collections.ObjectModel
Imports ControlesUsuario.Services
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models

Public Interface IAgenciaService
    Function CargarListaPendientes() As IEnumerable(Of EnvioAgenciaWrapper)
    ' Nesto#340 (A2): GetEnvioById eliminado — no lo llamaba nadie.
    Function Insertar(envio As EnviosAgencia) As EnviosAgencia
    ''' <summary>PUT api/EnviosAgencias/{id}. Refresca en <paramref name="envio"/> la RowVersion y el Reembolso con los que ha quedado
    ''' y devuelve los avisos de la API para el usuario (Nesto#603 / NestoAPI#785: p. ej. el reembolso recalculado al registrar una
    ''' etiqueta pendiente); vacío si no hay o si la API es anterior (204 sin cuerpo). Al registrar una etiqueta pendiente contra
    ''' reembolso a 0 € con la factura pendiente de cobro lanza <see cref="ReembolsoCeroContraReembolsoException"/> (no se guarda nada).</summary>
    Function Modificar(envio As EnviosAgencia) As IReadOnlyList(Of String)
    ''' <summary>NestoAPI#725 / Nesto#564: el PUT de un envío ya registrado en la agencia, guardado solo en Nesto con la confirmación de la agencia por teléfono.</summary>
    Sub ModificarConfirmadoConLaAgencia(envio As EnviosAgencia, confirmacionAgencia As String)
    ''' <summary>Sugerencia 906: el PUT de un envío PENDIENTE al que el usuario le quita a mano el retorno (?quitarRetorno=true). Sin
    ''' ese parámetro la API conserva el retorno del pendiente.</summary>
    Function ModificarQuitandoRetorno(envio As EnviosAgencia) As IReadOnlyList(Of String)
    ''' <summary>NestoAPI#870: el mismo PUT (o el de quitar el retorno) con ?yaEstaAqui=true, tras un 409 ESPERANDO_CAJA
    ''' (<see cref="EsperandoCajaException"/>): la caja del envío original ya está aquí y la API lo marca «ha vuelto».</summary>
    Function ModificarYaEstaAqui(envio As EnviosAgencia, quitarRetorno As Boolean) As IReadOnlyList(Of String)
    Sub Borrar(Id As Integer)
    ' Nesto#340 (A3): el pedido de Agencias ya no es la entidad EF CabPedidoVta, sino un POCO
    ' que viene de GET api/PedidosVenta/ParaAgencia. Los cuatro modos cubren los cuatro caminos
    ' que antes iban por EF (por empresa+numero, por numero, por factura y por texto de cliente).
    Function LeerPedidoParaAgencia(empresa As String, numeroPedido As Integer?) As PedidoAgenciaModel
    Function CargarListaReembolsos(empresa As String, agencia As Integer) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaRetornos(empresa As String, agencia As Integer, tipoDeRetorno As Integer) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaEnviosTramitados(empresa As String, agencia As Integer, fechaFiltro As Date) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaEnvios(agencia As Integer) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaEnviosTramitadosPorFecha(empresa As String, fechaFiltro As Date) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaIncidentados(empresa As String) As ObservableCollection(Of EnviosAgencia)
    ''' <summary>Nesto#468: envíos tramitados que la agencia no ha dado por entregados tras
    ''' diasUmbral días (GET api/EnviosAgencias/Retrasados, NestoAPI#173). Agencia y vendedor
    ''' son filtros opcionales.</summary>
    Function CargarListaRetrasados(diasUmbral As Integer, agencia As Integer?, vendedor As String) As List(Of EnvioRetrasadoModel)
    Function CargarListaEnviosTramitadosPorCliente(empresa As String, clienteFiltro As String) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaEnviosTramitadosPorNombre(empresa As String, nombreFiltro As String) As ObservableCollection(Of EnviosAgencia)
    Function CargarListaAgencias(empresa As String) As ObservableCollection(Of AgenciasTransporte)
    Function CargarListaEnviosPedido(empresa As String, pedido As Integer) As ObservableCollection(Of EnviosAgencia)
    Function CargarAgencia(agencia As Integer) As AgenciasTransporte
    Function CargarListaHistoriaEnvio(envio As Integer) As ObservableCollection(Of EnviosHistoria)
    Function LeerPedidoParaAgenciaPorNumero(numeroPedido As Integer, incluirEspejo As Boolean) As PedidoAgenciaModel
    Function LeerPedidoParaAgenciaPorFactura(numeroFactura As String) As PedidoAgenciaModel
    ' Sustituye a CargarClientePorUnDato + navegar cliente.CabPedidoVta (que reventaba con
    ' ObjectDisposedException porque el contexto ya estaba cerrado). Ahora es una sola llamada.
    Function LeerPedidoParaAgenciaPorTextoCliente(empresa As String, texto As String) As PedidoAgenciaModel
    Function CalcularSumaContabilidad(empresa As String, cuentaReembolsos As String) As Double?
    Function CargarListaEmpresas() As ObservableCollection(Of Empresas)

    ''' <summary>
    ''' La empresa de un envío, buscada como la buscaría SQL Server: ignorando el relleno de los
    ''' char y sin distinguir mayúsculas.
    '''
    ''' <para>Existe para que la búsqueda esté en UN sitio. Antes cada llamante hacía
    ''' <c>CargarListaEmpresas().Single(Function(e) e.Número = envio.Empresa)</c> con un "=" pelado,
    ''' y eso es una bomba de relojería para Nesto#340: en cuanto CargarListaEmpresas venga de la
    ''' API, que devuelve los campos RECORTADOS, ese "=" deja de encontrar la empresa contra un
    ''' char(3) con padding y salta "Sequence contains no elements". O sea, la etiqueta de ASM o de
    ''' Correos Express deja de imprimirse. Es el mismo tropiezo de Nesto#254.</para>
    ''' </summary>
    Function CargarEmpresa(numeroEmpresa As String) As Empresas
    ''' <summary>Nesto#340 (slice A3): Agencias solo comprueba que el cliente EXISTE y esta de
    ''' alta, asi que se pregunta eso y no se trae la ficha entera.</summary>
    Function ExisteClientePrincipalActivo(empresa As String, cliente As String) As Boolean
    Function HayAlgunaLineaConPicking(empresa As String, pedido As Integer) As Boolean
    Function CargarAgenciaPorNombreYCuentaReembolsos(empresa As String, cuentaReembolsos As String, nombreAgencia As String) As AgenciasTransporte
    Function CargarEnvio(empresa As String, pedido As Integer) As EnviosAgencia
    Function CargarAgenciaPorRuta(empresa As String, ruta As String) As AgenciasTransporte
    Function CargarEnvioPorClienteYDireccion(cliente As String, contacto As String, direccion As String) As EnviosAgencia
    ' NestoAPI#870: con un reenvío cuya caja no ha vuelto lanza EsperandoCajaException (no lo convierte en texto); yaEstaAqui =
    ' repetir forzando (?yaEstaAqui=true). TramitarEnvioRemoto y LeerEtiquetaGls, igual.
    ' Sugerencia 1773: con un envío del reparto propio de un pedido de otra ruta lanza RepartoPropioRutaAjenaException (no se ha
    ' tramitado nada); confirmarRutaAjena = repetir tras el Sí del usuario.
    Function TramitarEnvio(envio As EnviosAgencia, Optional yaEstaAqui As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As String
    ' Innovatrans (registrar al imprimir): tramita el envío contra la agencia en el servidor
    ' (POST api/EnviosAgencias/{id}/Tramitar) y devuelve el albarán + bultos + etiqueta ZPL.
    ' Sugerencia 1773: con avisaRutaAjena, un envío del reparto propio de un pedido de otra ruta lanza
    ' RepartoPropioRutaAjenaException (no se ha tramitado nada); confirmarRutaAjena = repetir tras el Sí del usuario.
    Function TramitarEnvioRemoto(numeroEnvio As Integer, Optional yaEstaAqui As Boolean = False, Optional avisaRutaAjena As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As Task(Of TramitarEnvioResultadoDto)
    ' Nesto#411 (NestoAPI#316): anula en la agencia un envío YA registrado; el servidor lo devuelve
    ' a etiqueta pendiente (Estado -1, sin albarán). Lanza con el motivo de la agencia si rechaza
    ' (p. ej. la ventana de edición del día ya cerró).
    Function AnularEnvioRemoto(numeroEnvio As Integer) As Task
    ' Nesto#411 (NestoAPI#317): modifica en la agencia un envío YA registrado (dirección/CP...) y
    ' devuelve la etiqueta ZPL reimpresa (la etiqueta lleva CP/población impresos).
    Function ModificarEnvioRemoto(numeroEnvio As Integer, datos As ModificarEnvioAgenciaDto) As Task(Of TramitarEnvioResultadoDto)
    ' Actualiza el estado de un envío a demanda (sin esperar al job de Hangfire de cada 2h).
    Function ActualizarSeguimientoEnvio(numeroEnvio As Integer) As Task(Of SeguimientoActualizadoDto)
    ' Nesto#340 (Agencias, slice A4.2): el almacén confirma que ha recibido el retorno de un envío.
    ' La fecha la estampa el servidor (POST api/EnviosAgencias/{id}/RecibirRetorno) y se devuelve
    ' para reflejarla sin recargar. Lanza con el motivo del servidor si lo rechaza.
    Function RecibirRetorno(numeroEnvio As Integer) As Task(Of Date)
    ' NestoAPI#676: da por cerrado un envío incidentado que la agencia nunca cerró (POST api/EnviosAgencias/{id}/DarPorCerrado,
    ' motivo obligatorio). Lanza con el motivo del servidor si lo rechaza (ya no está incidentado, falta el motivo).
    Function DarPorCerradoEnvio(numeroEnvio As Integer, motivo As String) As Task
    ' Carlos 20/11/26: una nota libre en la historia del envío (POST api/EnviosAgencias/{id}/Nota { Texto }). Lanza
    ' ControlesUsuario.Services.ApiRepartoException con el mensaje para el usuario (403, 404, 503: servidor sin actualizar…).
    Function AnadirNotaEnvio(numeroEnvio As Integer, texto As String) As Task(Of ControlesUsuario.Services.NotaEnvioModel)
    ' Carlos 20/11/26 (NR930553): anula la recogida de una nota que ya está en reparto (POST api/RepartoPropio/Recogidas/{pedido}/Anular
    ' { Motivo }). Lanza ControlesUsuario.Services.ApiRepartoException con el mensaje de la API (404 no es una recogida, 409 ya recogida…).
    Function AnularRecogida(pedido As Integer, motivo As String) As Task(Of ControlesUsuario.Services.AnulacionRecogidaModel)
    ' Sugerencia 1560 (02/12/26): da por entregado desde la oficina un envío del reparto propio que nadie cerró en la parada (POST
    ' api/RepartoPropio/Envios/{id}/DarPorEntregado { Motivo, FechaEntrega?, ClaveIdempotencia? }). Lanza ApiRepartoException con el
    ' mensaje de la API (403, 404, 409 CON_REEMBOLSO / EN_FURGONETA…; ruta que no existe: servidor sin actualizar).
    Function DarPorEntregadoReparto(envioId As Integer, peticion As ControlesUsuario.Services.PeticionDarPorEntregadoReparto) As Task(Of ControlesUsuario.Services.EstadoEnvioRepartoModel)
    ' NestoAPI#699 (corte 2): los envíos devueltos e incidentados de los últimos 60 días con su decisión (GET api/EnviosAgencias/
    ' Devueltos). Lanza con el motivo del servidor (p. ej. falta el script de la tabla). Sugerencia 1552: solo los que vuelven
    ' (soloVuelven=true: devueltos e incidentados marcados «vuelve»); una API anterior lo ignora y devuelve todos.
    Function CargarListaDevueltos(empresa As String) As Task(Of List(Of EnvioDevueltoModel))
    ' Sugerencia 1552: cada incidentado con su marca «vuelve» y lo apuntado para cuando llegue (GET api/EnviosAgencias/
    ' Incidentados/Decisiones). Nothing si la API todavía no lo tiene (404) o le falta el script (400).
    Function CargarIncidentadosConDecision(empresa As String) As Task(Of List(Of EnvioDevueltoModel))
    ' Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): las llamadas de api/EnviosAgencias/{id}/Perdido y
    ' api/EnviosAgencias/Perdidos (ControlesUsuario.Services.ServicioEnviosPerdidos). Lanzan ApiRepartoException con el Message y
    ' el Codigo de la API (403/404/409/503 SIN_SCRIPT).
    ReadOnly Property EnviosPerdidos As IServicioEnviosPerdidos
    ' Sugerencia 1552: «Vuelve al almacén» (POST api/EnviosAgencias/{id}/Vuelve) y «Quitar “vuelve”» (DELETE). Lanzan
    ' ApiRepartoException con el Message de la API tal cual (403/404/409/503).
    Function MarcarVuelveEnvio(numeroEnvio As Integer) As Task(Of EnvioVuelveModel)
    Function QuitarVuelveEnvio(numeroEnvio As Integer) As Task(Of EnvioVuelveModel)
    ' NestoAPI#699: el cliente lo sigue queriendo: envío nuevo del mismo pedido (POST api/EnviosAgencias/{id}/Reenviar).
    Function ReenviarEnvioDevuelto(numeroEnvio As Integer, peticion As ReenvioEnvioPeticion) As Task(Of DecisionReenvioModel)
    ' NestoAPI#699: el cliente no lo quiere: solo se apunta; el abono, con Copiar factura (POST api/EnviosAgencias/{id}/Abonar).
    Function AbonarEnvioDevuelto(numeroEnvio As Integer) As Task(Of DecisionReenvioModel)
    ' NestoAPI#870: «Ya está aquí»: la caja del envío devuelto/incidentado ha vuelto (POST api/EnviosAgencias/{id}/HaVuelto).
    ' Idempotente. Lanza con el Message de la API tal cual (404/409/503). Circuito de devoluciones (02/12/26): las dos (por id y por
    ' lectura) piden imprimirEtiqueta=true: si la caja es de un reenvío que espera su etiqueta, la API la imprime ya o dice por qué no.
    ' Incidencia 1680: imprimirEtiqueta = False cuando el reenvío es de GLS (su etiqueta sale al tramitarlo, no al volver la caja).
    Function MarcarHaVuelto(numeroEnvio As Integer, Optional imprimirEtiqueta As Boolean = True) As Task(Of EnvioHaVueltoModel)
    ' Sugerencia 1329: lo mismo desde la caja de lectura de Devueltos: el código de barras de la etiqueta (con o sin el número de
    ' bulto) o el número de envío (POST api/EnviosAgencias/HaVuelto {Codigo}, el de Ariadna). Lanza con el Message de la API tal
    ' cual (400 sin código, 404 no casa, 409 NO_HA_SALIDO / VARIOS_ENVIOS, 503 sin el script).
    Function MarcarHaVueltoPorLectura(codigo As String, Optional imprimirEtiqueta As Boolean = True) As Task(Of EnvioHaVueltoModel)
    ' Circuito de devoluciones (NestoAPI, 02/12/26): el envío se abonó por fuera del circuito (POST api/EnviosAgencias/{id}/AbonoHecho
    ' {Factura, Parcial, Motivo}) y «no procede abonar» (POST …/NoProcedeAbonar {Motivo}). Lanzan ApiRepartoException con el Message
    ' y el Codigo de la API (400 FACTURA_NO_EXISTE, 409 DECISION_REENVIAR / NO_ES_ABONAR / ABONO_HECHO, 503 SIN_SCRIPT…).
    Function ApuntarAbonoHechoDevuelto(numeroEnvio As Integer, peticion As AbonoHechoEnvioPeticion) As Task(Of EstadoAbonoEnvioModel)
    Function NoProcedeAbonarDevuelto(numeroEnvio As Integer, motivo As String) As Task(Of EstadoAbonoEnvioModel)
    ' Circuito de devoluciones: cambiar lo decidido mientras la caja no ha llegado (POST api/EnviosAgencias/{id}/CambiarDecision
    ' {Decision, Motivo, datos del reenvío}). Lanza ApiRepartoException (409 CAJA_YA_HA_VUELTO / REENVIO_CON_ETIQUETA / ABONO_HECHO…).
    Function CambiarDecisionDevuelto(numeroEnvio As Integer, peticion As CambiarDecisionEnvioPeticion) As Task(Of CambioDecisionEnvioModel)
    ' Nesto#571 (NestoAPI#739), desde el 10/11/26 de cualquier agencia: la prueba de entrega del envío (GET api/EnviosAgencias/
    ' {id}/PruebaEntrega), con el documento (firma, albarán firmado o PDF) dentro. Disponible = False con el motivo si no la hay.
    ' Lanza con el motivo del servidor si falla (403 sin permiso, 404 si no existe).
    Function LeerPruebaEntrega(numeroEnvio As Integer) As Task(Of ControlesUsuario.Services.PruebaEntregaEnvio)
    ' Nesto#573 (NestoAPI#748): el enlace de seguimiento del envío que calcula la API (GET api/EnviosAgencias/{id}/
    ' EnlaceSeguimiento). El del reparto propio va firmado con una clave que solo tiene la API. Nothing si no hay enlace
    ' (o el envío no existe); lanza si la API falla.
    Function LeerEnlaceSeguimiento(numeroEnvio As Integer) As Task(Of String)
    ' Novedad 1743: el seguimiento del envío de cualquier agencia (GET api/EnviosAgencias/{id}/Seguimiento), el mismo servicio que
    ' el detalle del pedido. Nothing si la API no lo tiene (versión anterior) o el envío no existe; lanza si la API falla.
    Function LeerSeguimiento(numeroEnvio As Integer) As Task(Of ControlesUsuario.Services.SeguimientoEnvio)
    ' Envío 251983 (17/12/26): si un PENDIENTE con código de barras se puede borrar (GET api/EnviosAgencias/{id}/PuedeBorrarPendiente).
    ' En GLS el código lo calcula Nesto en local: la API pregunta a GLS. Nothing si la API no lo tiene (versión vieja) o falla: entonces
    ' Nesto hace lo de siempre (no deja borrar).
    Function PuedeBorrarPendiente(numeroEnvio As Integer) As Task(Of PuedeBorrarPendienteModel)
    ' Nesto#625 (NestoAPI#726): gestión en tránsito de un envío que ya tiene la agencia (hoy solo CTT).
    ' Qué se puede pedir (GET api/EnviosAgencias/{id}/Gestiones). Lanza si la API falla.
    Function LeerGestionesEnvio(numeroEnvio As Integer) As Task(Of GestionesEnvioDto)
    ' Parar en vuelo (POST …/PararEnVuelo, sin cuerpo): la agencia deja de intentar la entrega y lo devuelve a origen.
    Function PararEnVueloEnvio(numeroEnvio As Integer) As Task(Of MensajeGestionEnvioDto)
    ' Retorno (logística inversa, POST …/Retorno, sin cuerpo): la agencia crea un envío nuevo de vuelta.
    Function CrearRetornoEnvio(numeroEnvio As Integer) As Task(Of RetornoEnvioDto)
    ' Cambiar la fecha de entrega (POST …/FechaEntrega { Fecha }).
    Function CambiarFechaEntregaEnvio(numeroEnvio As Integer, fecha As Date) As Task(Of MensajeGestionEnvioDto)
    ' Cambiar la dirección de entrega (POST …/DireccionEntrega). Todas lanzan con el mensaje de la API tal cual si rechaza.
    Function CambiarDireccionEntregaEnvio(numeroEnvio As Integer, direccion As DireccionEntregaEnvioPeticion) As Task(Of MensajeGestionEnvioDto)
    ' Nesto#415 / Nesto#340 (Agencias, slice A4.3): la agencia paga los reembolsos que cobró. El
    ' servidor contabiliza (_PagoReemb + prdContabilizar) y marca FechaPagoReembolso en la misma
    ' transacción. Lanza con el motivo del servidor si lo rechaza (envío ya pagado, cliente...).
    Function PagarReembolsos(datos As PagoReembolsosDto) As Task(Of ResultadoPagoReembolsosDto)
    ' NestoAPI#595 (slice 2): el servidor crea el envío del pedido con los valores de la pantalla (POST
    ' api/EnviosAgencias/DesdePedido). Con un 409 devuelve lo que hay que preguntar; con un 400/404, el motivo. Solo
    ' detrás del parámetro de usuario InsertarEnvioPorApi = "API".
    Function CrearEnvioDesdePedido(peticion As CrearEnvioDesdePedidoDto) As Task(Of ResultadoEnvioDesdePedidoModel)
    ' NestoAPI#552 (fase 4): «Tramitar todos» de GLS por la API (POST api/EnviosAgencias/TramitarTodos): por cada envío, grabarlo
    ' en GLS y darlo por tramitado. Devuelve el resultado de cada uno (un error en uno no para los demás). Solo detrás del
    ' parámetro de usuario GlsPorApi = "API". Lanza con el motivo del servidor si rechaza la petición entera.
    ' Fase 5: agencia 1 (GLS) o 5 (GLS de la empresa espejo); todos los envíos de la lista son de esa agencia.
    Function TramitarEnviosGls(numeros As List(Of Integer), agencia As Integer) As Task(Of ResultadoTramitarEnviosGlsDto)
    ' NestoAPI#552 (fase 4): la etiqueta ZPL de un envío de GLS montada en la API, sin grabarlo en GLS (GET
    ' api/EnviosAgencias/{id}/EtiquetaZpl). Lanza con el motivo del servidor si no la da.
    Function LeerEtiquetaGls(numeroEnvio As Integer, Optional yaEstaAqui As Boolean = False) As Task(Of EtiquetaEnvioGlsDto)
    ' Nesto#340 (Agencias, slice A4.4): reembolso/retorno/estado/fecha de un envío tramitado (y rehusar),
    ' con historia y contabilización en el servidor. Lanza con el motivo del servidor si lo rechaza.
    Function ModificarDatosEnvio(numeroEnvio As Integer, datos As ModificarDatosEnvioDto) As Task(Of ResultadoModificacionEnvioDto)
    Function EnviarCorreoEntregaAgencia(envioActual As EnvioAgenciaWrapper) As Task
    Function EsTodoElPedidoOnline(empresa As String, pedido As Integer) As Boolean
    Function GuardarLlamadaAgencia(respuesta As RespuestaAgencia) As Task
    Function ImporteReembolso(empresa As String, pedido As Integer) As Task(Of Decimal)
    ' NestoAPI#569: lo que el cliente ya ha pagado por adelantado en el pedido (prepagos sin facturar).
    ' El reembolso NO lo descuenta: Agencias avisa y decide quien hace la etiqueta.
    Function ImportePrepagosPendientes(empresa As String, pedido As Integer) As Task(Of Decimal)
    ' NestoAPI#679: el aviso de la propuesta del servidor (GET api/EnviosAgencias/Propuesta) cuando el pedido tiene
    ' enlaces de pago sin pagar y sale contra reembolso. Nothing si no hay aviso. Lo cobrado con enlaces ya va dentro de
    ' ImportePrepagosPendientes.
    Function AvisoEnlacePagoPendiente(empresa As String, pedido As Integer) As Task(Of String)
    ' Nesto#576 (NestoAPI#750): la propuesta de envío del servidor (GET api/EnviosAgencias/Propuesta) con el peso de la
    ' pantalla: Agencias lee de ella la agencia, el servicio y el horario del envío del pedido. Nothing si el pedido no existe
    ' (404); lanza si el servidor no contesta bien (quien llama hace lo de antes).
    Function LeerPropuestaEnvio(empresa As String, pedido As Integer, peso As Decimal) As Task(Of PropuestaEnvioDto)
    ' Nesto#568 (NestoAPI#734): el aviso entero de la propuesta (con su Accion): «ConsultaReembolsoAbierta» (Bloqueante) si hay
    ' una consulta abierta a Administración; si no, «EnlacePagoPendiente». Nothing si no hay ninguno.
    Function AvisoEnlacePagoPendienteDetalle(empresa As String, pedido As Integer) As Task(Of AvisoEnvioDesdePedidoDto)
    ' Nesto#568 (NestoAPI#734): retiene el pedido y pregunta a Administración si sale con o sin reembolso (idempotente).
    Function ConsultarReembolsoAdministracion(empresa As String, pedido As Integer, comentario As String) As Task(Of Nesto.Modulos.PedidoVenta.RespuestaConsultaReembolsoModel)
    ' NestoAPI#686: el aviso de la propuesta cuando el pedido es al contado con «Mantener junto» y le quedan líneas
    ' pendientes (el envío sale sin reembolso). Nothing si no hay aviso.
    Function AvisoContadoMantenerJunto(empresa As String, pedido As Integer) As Task(Of String)

    ' Nesto#359: envía un correo (vía /api/Correos/Enviar) con el PDF de la factura del
    ' pedido adjunto. Lo usa AgenciaCanteras.LlamadaWebService para notificar recogidas a
    ' Canteras (que necesitan la factura para el DUA), pero es genérico: cualquier flujo
    ' puede llamarlo. Si el pedido aún no tiene factura, devuelve Exito=False.
    Function EnviarCorreoConFacturaDelPedido(empresa As String, numeroPedido As Integer, destinatario As String, asunto As String, cuerpo As String) As Task(Of (Exito As Boolean, Mensaje As String))
End Interface

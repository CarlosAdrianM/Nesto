Imports Newtonsoft.Json.Linq

''' <summary>
''' Nesto#420: respuesta del PUT PedidosVenta cuando el servidor tiene avisos operativos
''' (RespuestaModificacionPedidoDTO de NestoAPI). Sin avisos el PUT devuelve 204 sin cuerpo.
''' </summary>
Public Class RespuestaModificacionPedidoModel
    Public Property Avisos As List(Of AvisoPedidoModel) = New List(Of AvisoPedidoModel)
    ''' <summary>Nesto#588: «fechas futuras» del pedido tal como ha quedado (Nothing = la API no lo manda).</summary>
    Public Property tieneFechasFuturas As Boolean?
    ''' <summary>Nesto#642 (NestoAPI#873): la versión del pedido tal como ha quedado (Nothing = la API no la manda).</summary>
    Public Property Version As String
    ''' <summary>Nesto#642 (NestoAPI#873, ampliación): con «?devolverPedido=true», el pedido tal como ha quedado (Nothing si no).</summary>
    Public Property Pedido As Nesto.Models.PedidoVentaDTO
    ''' <summary>Carlos 04/12/26: el último cambio con nombre del pedido tal como ha quedado (Nothing = la API no lo manda).</summary>
    Public Property UltimaModificacion As Date?
    ''' <summary>NestoAPI#538: con SiQuedaSinLineas = "Borrar", la API ha borrado el pedido (Nothing = la API no lo manda).</summary>
    Public Property PedidoBorrado As Boolean?
End Class

''' <summary>Nesto#642 (NestoAPI#873): GET api/PedidosVenta/{empresa}/{numero}/Version: la versión de ahora y quién lo tocó el último.</summary>
Public Class VersionPedidoModel
    Public Property Version As String
    Public Property Usuario As String
    Public Property Fecha As Date?
    ''' <summary>Carlos 26/11/26: los pickings de las líneas (Nothing con la API antigua).</summary>
    Public Property Pickings As List(Of Integer)
    ''' <summary>Carlos 26/11/26: la huella del contenido, sin el picking ni quién/cuándo (Nothing con la API antigua).</summary>
    Public Property HuellaContenido As String
End Class

''' <summary>
''' Un aviso del guardado. Datos es un JObject porque cada Tipo lleva su propia estructura
''' (p. ej. ReembolsoEnvioSinAjustar: Envio, Reembolso, ComisionQuitada, Ajustable).
''' Tipos desconocidos se ignoran sin romper (forward-compatible).
''' </summary>
Public Class AvisoPedidoModel
    ''' <summary>Nesto#567 (NestoAPI#732): se han anulado inscripciones a eventos que justificaba el pedido (Datos.Inscripciones).</summary>
    Public Const TIPO_INSCRIPCIONES_EVENTO_ANULADAS As String = "INSCRIPCIONES_EVENTO_ANULADAS"
    ''' <summary>Nesto#581 (NestoAPI#760): en el abono de una recogida, productos que no están en su factura original.</summary>
    Public Const TIPO_ABONO_PRODUCTO_FUERA_DE_FACTURA As String = "ABONO_PRODUCTO_FUERA_DE_FACTURA"
    ''' <summary>Nesto#629 (NestoAPI#722): al aplazar, la fecha se ha cambiado también en la agencia (Datos.Envio, Agencia, FechaNueva).</summary>
    Public Const TIPO_FECHA_CAMBIADA_EN_AGENCIA As String = "FechaCambiadaEnAgencia"
    ''' <summary>Incidencia 1790: ha cambiado cómo se entrega una nota de entrega (almacén, ruta, fecha y, si lo hay, el pedido de sus portes).</summary>
    Public Const TIPO_CAMBIO_ENTREGA_NOTA As String = "CambioEntregaNota"
    ''' <summary>
    ''' 19/11/26 (caso 33895): una línea es el curso de un evento vendido a mano en un pedido normal (no bloquea). El mensaje dice
    ''' que se inscriba a la clienta y se cobre la señal en Cajas.
    ''' </summary>
    Public Const TIPO_CURSO_VENDIDO_A_MANO As String = "CursoVendidoAMano"
    Public Const TITULO_CURSO_VENDIDO_A_MANO As String = "Curso de un evento"
    ''' <summary>
    ''' NestoAPI#889 (Black Friday 2026): una línea lleva el descuento de una campaña «solo en stock» y no hay bastante (no bloquea
    ''' ni quita el descuento: decide quien pasa el pedido). El mensaje dice cuántas hay.
    ''' </summary>
    Public Const TIPO_CAMPANA_SOLO_EN_STOCK As String = "CampanaSoloEnStock"
    Public Const TITULO_CAMPANA_SOLO_EN_STOCK As String = "Oferta solo para lo que hay en stock"
    ''' <summary>NestoAPI#889: se guardó con «QuitarDescuento» y la API ha partido o ajustado las líneas; el mensaje dice lo hecho.</summary>
    Public Const TIPO_CAMPANA_SOLO_EN_STOCK_APLICADO As String = "CampanaSoloEnStockAplicado"
    ''' <summary>
    ''' NestoAPI#926 (incidencia 1685, 15/12/26): la API ha pasado el pedido a «Al completar el pedido» porque los plazos de pago no
    ''' son los de la ficha. Se enseña como notificación: el usuario tiene que enterarse siempre de que ha cambiado el modo.
    ''' </summary>
    Public Const TIPO_MODO_FACTURACION_POR_PLAZOS As String = "ModoFacturacionPorPlazos"
    ''' <summary>NestoAPI#926: tras guardar, el modo de facturación que ha quedado no es el que se pidió. Se enseña como error.</summary>
    Public Const TIPO_MODO_FACTURACION_NO_GUARDADO As String = "ModoFacturacionNoGuardado"
    Public Const TITULO_MODO_FACTURACION As String = "Facturación del pedido"
    ''' <summary>
    ''' Retención por NIF incorrecto (NestoAPI, 16/12/26): el pedido se ha guardado, pero queda RETENIDO porque el NIF del cliente no está
    ''' en el censo de la AEAT (se libera solo al corregirlo). Y, en un pedido ya retenido por el NIF, que el modo de servicio no se ha cambiado.
    ''' </summary>
    Public Const TIPO_PEDIDO_RETENIDO_NIF As String = "PedidoRetenidoNifIncorrecto"
    Public Const TIPO_MODO_SERVICIO_RETENIDO_NIF As String = "ModoServicioRetenidoNif"
    Public Const TITULO_PEDIDO_RETENIDO_NIF As String = "Pedido retenido por el NIF"
    ''' <summary>Carlos 30/12/26: al crear un pedido, el cliente ya tiene hoy un envío etiquetado (este puede ir en otro, con coste extra). Solo informa.</summary>
    Public Const TIPO_ENVIO_TRAMITADO_HOY As String = "EnvioTramitadoHoy"
    Public Const TITULO_ENVIO_TRAMITADO_HOY As String = "El cliente ya tiene un envío hoy"

    ''' <summary>
    ''' NestoAPI#926: enseña los dos avisos del modo de facturación del PUT, con el Mensaje de la API tal cual. El que la API ha
    ''' corregido por los plazos va a <paramref name="notificar"/>; el que no ha quedado guardado, a <paramref name="avisarError"/>.
    ''' Los demás tipos no se tocan.
    ''' </summary>
    Public Shared Sub MostrarModoFacturacion(avisos As IEnumerable(Of AvisoPedidoModel), notificar As Action(Of String, String),
                                             avisarError As Action(Of String, String))
        If avisos Is Nothing Then
            Return
        End If
        For Each aviso In avisos.Where(Function(a) a IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(a.Mensaje))
            If aviso.Tipo = TIPO_MODO_FACTURACION_POR_PLAZOS Then
                notificar?.Invoke(TITULO_MODO_FACTURACION, aviso.Mensaje)
            ElseIf aviso.Tipo = TIPO_MODO_FACTURACION_NO_GUARDADO Then
                avisarError?.Invoke(TITULO_MODO_FACTURACION, aviso.Mensaje)
            End If
        Next
    End Sub

    ''' <summary>19/11/26: enseña los avisos del curso vendido a mano (los demás tipos los trata cada pantalla).</summary>
    Public Shared Sub MostrarCursosVendidosAMano(avisos As IEnumerable(Of AvisoPedidoModel), mostrar As Action(Of String, String))
        If avisos Is Nothing OrElse mostrar Is Nothing Then
            Return
        End If
        For Each aviso In avisos.Where(Function(a) a?.Tipo = TIPO_CURSO_VENDIDO_A_MANO AndAlso Not String.IsNullOrWhiteSpace(a.Mensaje))
            mostrar(TITULO_CURSO_VENDIDO_A_MANO, aviso.Mensaje)
        Next
        ' Retención por NIF incorrecto (16/12/26): también aquí, que está en los tres guardados
        For Each aviso In avisos.Where(Function(a) (a?.Tipo = TIPO_PEDIDO_RETENIDO_NIF OrElse a?.Tipo = TIPO_MODO_SERVICIO_RETENIDO_NIF) AndAlso
                                           Not String.IsNullOrWhiteSpace(a.Mensaje))
            mostrar(TITULO_PEDIDO_RETENIDO_NIF, aviso.Mensaje)
        Next
        ' NestoAPI#889: va aquí porque esta llamada ya está en los tres guardados (detalle, plantilla al crear y al modificar)
        For Each aviso In avisos.Where(Function(x) (x?.Tipo = TIPO_CAMPANA_SOLO_EN_STOCK OrElse x?.Tipo = TIPO_CAMPANA_SOLO_EN_STOCK_APLICADO) AndAlso
                                           Not String.IsNullOrWhiteSpace(x.Mensaje))
            mostrar(TITULO_CAMPANA_SOLO_EN_STOCK, aviso.Mensaje)
        Next
        For Each aviso In avisos.Where(Function(x) x?.Tipo = TIPO_ENVIO_TRAMITADO_HOY AndAlso Not String.IsNullOrWhiteSpace(x.Mensaje))
            mostrar(TITULO_ENVIO_TRAMITADO_HOY, aviso.Mensaje)
        Next
    End Sub

    ''' <summary>
    ''' NestoAPI#926: lo mismo con los diálogos de Nesto (la llamada de detalle y plantilla). ShowError no lleva título (sale
    ''' «¡Error!»), así que «Facturación del pedido» va delante del mensaje.
    ''' </summary>
    Public Shared Sub MostrarModoFacturacion(avisos As IEnumerable(Of AvisoPedidoModel), dialogos As Nesto.Infrastructure.Contracts.IServicioDialogos)
        If dialogos Is Nothing Then
            Return
        End If
        MostrarModoFacturacion(avisos, Sub(titulo, mensaje) dialogos.ShowNotification(titulo, mensaje),
                               Sub(titulo, mensaje) dialogos.ShowError(titulo & ":" & vbCrLf & mensaje))
    End Sub

    ''' <summary>NestoAPI#889: los «AvisosGrabacion» del alta que el servicio deja en el pedido (vacía si no hay o no se entienden).</summary>
    Public Shared Function DelAlta(pedido As Nesto.Models.PedidoVentaDTO) As List(Of AvisoPedidoModel)
        Try
            Return If(pedido?.AvisosGrabacion?.ToObject(Of List(Of AvisoPedidoModel))(), New List(Of AvisoPedidoModel))
        Catch
            Return New List(Of AvisoPedidoModel)
        End Try
    End Function

    Public Property Tipo As String
    Public Property Mensaje As String
    Public Property Datos As JObject
End Class

Imports System.Collections.ObjectModel
Imports System.Runtime.Serialization


''' <summary>
''' DTO para pedidos de venta. Implementa IEquatable para detectar cambios sin guardar.
''' </summary>
Public Class PedidoVentaDTO
    Inherits PedidoBase(Of LineaPedidoVentaDTO)
    Implements IEquatable(Of PedidoVentaDTO)

    Public Sub New()
        Lineas = New List(Of LineaPedidoVentaDTO)()
        Prepagos = New ObservableCollection(Of PrepagoDTO)
        Efectos = New ListaEfectos()
    End Sub

    Public Property empresa() As String
    Public Property numero() As Integer
    Public Property cliente() As String
    Public Property contacto() As String
    Public Property fecha() As Nullable(Of System.DateTime)
    Private _formaPago As String
    ''' <summary>
    ''' 15/10/26 (Magan, pedido 928499): como ccc, se copia a los efectos manuales; si no, el primer efecto nacía sin forma de
    ''' pago (ListaEfectos.FormaPagoCliente vacía) y la API rechazaba el pedido («El campo FormaPago es obligatorio»).
    ''' </summary>
    Public Property formaPago() As String
        Get
            Return _formaPago
        End Get
        Set(value As String)
            If _formaPago <> value Then
                _formaPago = value
                If Efectos IsNot Nothing Then
                    Efectos.FormaPagoCliente = value
                End If
            End If
        End Set
    End Property
    Public Property plazosPago() As String
    Public Property primerVencimiento() As Nullable(Of System.DateTime)
    Public Property iva() As String
    Public Property vendedor As String
    Public Property comentarios() As String
    Public Property comentarioPicking() As String
    ' NestoAPI#253 / Nesto#389: casilla "Avisar con importe cuando coja picking"
    Public Property avisarConImporteAlCogerPicking As Boolean
    Public Property CrearEfectosManualmente As Boolean
    Public Property periodoFacturacion() As String
    Public Property ruta() As String
    Private _serie As String
    ''' <summary>
    ''' Serie del pedido (NV, CV, etc.). Se normaliza con Trim() para evitar problemas con valores de BD.
    ''' Carlos 09/12/25: Fix para evitar que "CV " no coincida con "CV" en selectores.
    ''' </summary>
    Public Property serie() As String
        Get
            Return _serie
        End Get
        Set(value As String)
            _serie = value?.Trim()
        End Set
    End Property
    Private _ccc As String
    Public Property ccc() As String
        Get
            Return _ccc
        End Get
        Set(value As String)
            If _ccc <> value Then
                _ccc = value
                Efectos.CccCliente = value
            End If
        End Set
    End Property
    Public Property origen() As String
    Public Property contactoCobro() As String
    Public Property noComisiona() As Decimal
    Public Property vistoBuenoPlazosPago() As Boolean
    Public Property mantenerJunto() As Boolean
    Public Property servirJunto() As Boolean
    ''' <summary>Nesto#476 / NestoAPI#482: modo de servicio (ver ModosServicio). Nothing en pedidos
    ''' anteriores al modo: entonces manda servirJunto (True = 1, False = 2).</summary>
    Public Property modoServicio() As Byte?
    ''' <summary>Nesto#493 / NestoAPI#542: modo de facturación (ver ModosFacturacion). Nothing = no se manda
    ''' y el servidor lo deriva de mantenerJunto sobre el guardado. Al leer siempre viene con valor.</summary>
    Public Property modoFacturacion() As Byte?
    ''' <summary>NestoAPI#688: «Servir lo pendiente en cuanto haya stock» (solo con facturación «Todo ahora»).
    ''' Nothing = no se manda (como hasta ahora); Nesto solo lo informa si el usuario tocó la casilla o cambió el modo.</summary>
    Public Property servirPendienteAlHaberStock() As Boolean?
    ''' <summary>NestoAPI#542 (solo lectura): en una nota de entrega creada por la API con lo pendiente de un
    ''' pedido facturado entero, el número de ese pedido.</summary>
    Public Property pedidoOrigen() As Integer?
    ''' <summary>NestoAPI#542 (solo lectura): el albarán de ese pedido del que sale lo pendiente.</summary>
    Public Property albaranOrigen() As Integer?
    ''' <summary>NestoAPI#698 (solo lectura): la retención activa del pedido (modoServicio = 5). Nothing si no está retenido.
    ''' Se pone y se quita solo con «Retener…» y «Liberar», nunca con el PUT del pedido.</summary>
    Public Property retencion() As RetencionPedidoDTO
    Public Property suPedido() As String
    Public Property EsPresupuesto() As Boolean = False
    Public Property notaEntrega As Boolean
    ''' <summary>Nesto#579 / NestoAPI#757: tipo de la nota de entrega («Entrega» o «Recogida»). Al leer es de solo lectura (el PUT
    ''' del pedido lo ignora; se cambia por PUT api/NotasEntrega/{empresa}/{pedido}/Cabecera). Al crear la nota (POST) sí cuenta.
    ''' Nothing en notas de Nesto viejo = Entrega.</summary>
    Public Property tipoNotaEntrega As String
    ''' <summary>Nesto#579 / NestoAPI#757: bultos de la nota (solo se usan en las de recogida). Mismo régimen que tipoNotaEntrega.</summary>
    Public Property bultosNota As Integer?
    ''' <summary>Nesto#579 / NestoAPI#757 (solo lectura): la factura original que se devuelve en una recogida, si se vinculó.</summary>
    Public Property facturaOriginalNota As String
    ''' <summary>NestoAPI#881: SOLO al crear la nota (POST). El servicio técnico se lee y se cambia luego con api/NotasEntrega/{empresa}/{pedido}/ServicioTecnico.</summary>
    Public Property tipoServicioTecnicoId As Integer?
    ''' <summary>NestoAPI#881: el tipo por nombre (si no existe, la API lo crea). Solo al crear.</summary>
    Public Property tipoServicioTecnicoNombre As String
    ''' <summary>NestoAPI#881: los minutos tecleados (opcional, 1..600). Solo al crear.</summary>
    Public Property minutosServicio As Integer?
    Public Property Agrupada As Boolean
    Public Property CreadoSinPasarValidacion As Boolean
    ''' <summary>
    ''' NestoAPI#712: aviso de fecha de entrega a más de 60 días. Nothing = no se pregunta (la API graba como siempre);
    ''' False = la API comprueba y, si hace falta, rechaza con FECHA_ENTREGA_LEJANA; True = el usuario ya ha dicho que sí.
    ''' Lo ponen el detalle de pedido y la plantilla al guardar.
    ''' </summary>
    Public Property ConfirmarFechaEntregaLejana As Boolean?
    ''' <summary>
    ''' Nesto#567 (NestoAPI#732): el PUT quita los productos que justifican una inscripción gratuita por compra. Nothing o False =
    ''' la API pregunta (409 PEDIDO_JUSTIFICA_INSCRIPCIONES_EVENTO); True = el usuario ya ha dicho que sí y se anulan.
    ''' </summary>
    Public Property ConfirmarAnularInscripcionesEventos As Boolean?
    ''' <summary>
    ''' NestoAPI#538: qué hacer si el PUT deja el pedido sin ninguna línea. Nothing = la API contesta 409 PEDIDO_SIN_LINEAS sin guardar
    ''' nada; «Borrar» (<see cref="PedidoSinLineasException.BORRAR"/>) = el usuario ha dicho que sí y la API lo borra. Lo pone
    ''' <see cref="PedidoSinLineasException.GuardarPreguntando"/>; solo viaja si tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property SiQuedaSinLineas As String
    ''' <summary>
    ''' Carlos 11/12/26 (NestoAPI ReglaProductosRepetidos): True = la API avisa con 409 PRODUCTOS_REPETIDOS si el PUT añade en una línea
    ''' nueva un producto que el pedido ya tenía. Lo pone <see cref="ProductosRepetidosException.GuardarPreguntando"/> solo durante la
    ''' llamada; solo viaja si tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AvisaRepetidos As Boolean?
    ''' <summary>
    ''' Carlos 11/12/26: True = el usuario ya ha dicho que añade igualmente los productos repetidos. Lo pone
    ''' <see cref="ProductosRepetidosException.GuardarPreguntando"/> y lo vacía cada guardado nuevo; solo viaja si tiene valor.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property ConfirmarRepetidos As Boolean?
    ''' <summary>
    ''' Carlos 15/12/26 (NestoAPI ReglaRestoAlContado): True = la API avisa con 409 RESTO_AL_CONTADO_SIN_ACEPTAR si el pedido queda «Por
    ''' entregas» con plazos partidos que la ficha solo admite desde un importe (PUT y POST). Lo pone
    ''' <see cref="RestoAlContadoException.GuardarPreguntando"/> solo durante la llamada; solo viaja si tiene valor; no cuenta como
    ''' cambio sin guardar (no está en Equals).
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AvisaRestoAlContado As Boolean?
    ''' <summary>
    ''' Carlos 15/12/26: True = el usuario acepta que el resto que no llegue al mínimo de la ficha se facture al contado. Lo pone
    ''' <see cref="RestoAlContadoException.GuardarPreguntando"/> y vale solo para ese guardado (<see cref="RestoAlContadoException.OlvidarAceptacion"/>);
    ''' solo viaja si tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AceptaRestoAlContado As Boolean?
    ''' <summary>
    ''' Carlos 22/12/26 (NestoAPI ReglaCobroSuperaTotal): True = la API avisa con 409 COBRO_SUPERA_TOTAL si el PUT baja el total y lo ya
    ''' cobrado pasa a superarlo. Lo pone <see cref="CobroSuperaTotalException.GuardarPreguntando"/> solo durante la llamada; solo viaja si
    ''' tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AvisaCobroSuperaTotal As Boolean?
    ''' <summary>
    ''' Carlos 22/12/26: True = el usuario guarda aunque sobre parte de lo cobrado (la API avisa a Administración). Lo pone
    ''' <see cref="CobroSuperaTotalException.GuardarPreguntando"/> y lo vacía cada guardado nuevo; solo viaja si tiene valor.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property ConfirmarCobroSuperaTotal As Boolean?
    ''' <summary>
    ''' Incidencia 1790 (Carlos 29/12/26, NestoAPI ReglaCambioEntregaNota): True = la API pregunta con 409 NOTA_ENVIO_SIN_PORTES si una nota
    ''' de entrega pasa a enviarse sin llegar al mínimo de portes. Lo pone <see cref="PortesNotaEnvioException.GuardarPreguntando"/> solo
    ''' durante la llamada; solo viaja si tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AvisaPortesNota As Boolean?
    ''' <summary>
    ''' Incidencia 1790: el código de la opción elegida en esa pregunta («FacturaSoloPortes»). Vale solo para ese guardado; solo viaja si
    ''' tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property PortesNota As String
    ''' <summary>NestoAPI#538: el último PUT ha borrado el pedido (PedidoBorrado = true en la respuesta). Lo pone el servicio; no viaja.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property PedidoBorradoEnServidor As Boolean
    ''' <summary>
    ''' Caso 931007: qué hacer con lo que se añade a un pedido EN PREPARACIÓN que sale hoy («PedidoNuevo» o «PedirAlmacen»). Nothing =
    ''' la API, si hace falta elegir, contesta 409 PEDIDO_EN_PREPARACION sin guardar nada y se pregunta (<see cref="AmpliacionEnPreparacionPreguntando"/>).
    ''' Solo viaja si tiene valor; no cuenta como cambio sin guardar (no está en Equals).
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AmpliacionEnPreparacion As String
    ''' <summary>
    ''' Carlos 30/12/26 (picking por tandas): True = la API avisa con 409 PICKING_DEL_DIA_CERRADO si se añade producto, pasadas las 11, a un pedido
    ''' de la lista de hoy que aún no tiene picking. Lo pone <see cref="AmpliacionEnPreparacionPreguntando"/> solo durante la llamada; solo viaja si
    ''' tiene valor; no cuenta como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property AvisaPickingCerrado As Boolean?
    ''' <summary>
    ''' NestoAPI#889 (Black Friday 2026): qué hacer al guardar con lo que no hay en stock de una campaña «solo en stock»
    ''' («QuitarDescuento»: la API parte las líneas; «MantenerDescuento»: tal cual). Nothing = como hasta ahora. Lo pone la pregunta
    ''' de <see cref="AvisoCampanaSoloEnStock"/> antes de guardar y se vacía al terminar el guardado. Solo viaja si tiene valor;
    ''' no cuenta como cambio sin guardar (no está en Equals).
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property CampanaSoloEnStock As String
    ''' <summary>NestoAPI#889: los avisos que no bloquean del último alta («AvisosGrabacion» del POST). Lo pone el servicio; no viaja.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property AvisosGrabacion As Newtonsoft.Json.Linq.JArray
    ''' <summary>Caso 931007: solo de salida (UnirPedidos): el pedido nuevo que ha creado la API con lo añadido. No viaja.</summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property PedidoNuevoAmpliacion As Integer?
    Public Function ShouldSerializePedidoNuevoAmpliacion() As Boolean
        Return False
    End Function
    ' Issue #159: el vendedor puede marcar que no se cobre la comisión por contra reembolso.
    ' El backend ignora este flag a partir de 2026-09-01.
    Public Property NoCobrarComisionReembolso As Boolean
    ''' <summary>Nesto#537 / NestoAPI#670: la sesión de «Puede ofrecer» de la plantilla. Al crear o modificar el pedido, la API
    ''' la enlaza con él y apunta qué sugerencias entraron. Nothing fuera de la plantilla.</summary>
    Public Property IdSesionSugerencias As Guid?
    ''' <summary>Sugerencia 899 (NestoAPI#753): con cursos, si la API manda al cliente el correo de sus cursos (enlace de tarjeta,
    ''' datos de la transferencia o «páguela en su tienda», según la forma de pago). La plantilla lo pregunta al grabar.
    ''' Nothing = sí, como hasta ahora; False = no se manda nada.</summary>
    Public Property EnviarCorreoCursos As Boolean?
    ''' <summary>NestoAPI#704: de dónde salió el modo de servicio al grabar (OrigenesModoServicio: Usuario, Sugerido, PorDefecto,
    ''' Corregido). Solo se registra en el servidor, no cambia el pedido. Nothing fuera de la plantilla.</summary>
    Public Property OrigenModoServicio As String
    ''' <summary>NestoAPI#704: el modo que sugirió el servidor (ModoServicioSugerido) y estaba en pantalla al grabar, si lo hubo.</summary>
    Public Property ModoServicioSugerido As Byte?
    ''' <summary>Nesto#588: «fechas futuras» del pedido, calculado por la API con la regla de la lista de pedidos (ruta interna con su
    ''' día de reparto, NestoAPI#764). Lo traen el GET del pedido y las respuestas de crearlo y modificarlo; Nothing = la API no lo
    ''' manda (versión vieja) y Nesto lo calcula como antes. Solo de salida: no se envía si es Nothing.</summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property tieneFechasFuturas As Boolean?
    ''' <summary>Nesto#642 (NestoAPI#873): la versión del pedido guardado (opaca). La traen el GET y las respuestas de crearlo y
    ''' modificarlo; va en el PUT y, si el pedido ha cambiado desde entonces, la API contesta 409 PEDIDO_CAMBIADO sin guardar nada.
    ''' No cuenta como cambio sin guardar (no está en Equals).</summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property Version As String
    ''' <summary>
    ''' Carlos 04/12/26 (NestoAPI, aditivo): la fecha del último cambio CON NOMBRE que ya incluye <see cref="Version"/>, en la hora del
    ''' servidor. La traen el GET y las respuestas de crear y modificar; va en el PUT para que el 409 no atribuya a nadie un cambio sin
    ''' autor (picking, procedimientos, jobs). La banda de «pedido cambiado» la usa igual. Nothing = API antigua (como antes). No cuenta
    ''' como cambio sin guardar.
    ''' </summary>
    <Newtonsoft.Json.JsonProperty(NullValueHandling:=Newtonsoft.Json.NullValueHandling.Ignore)>
    Public Property UltimaModificacion As Date?
    ''' <summary>Nesto#642 (NestoAPI#873, ampliación): el pedido tal como ha quedado en el servidor tras el último PUT o POST
    ''' («?devolverPedido=true»: con los Nº de orden de las líneas nuevas y su versión). Lo pone el servicio; no viaja.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property GuardadoEnServidor As PedidoVentaDTO
    ''' <summary>Nesto#503 / NestoAPI#571: «Recoge en tienda». Al leer, la API lo calcula de la ruta (AM, ALC o REI). Al escribir,
    ''' solo viaja si el usuario ha tocado la casilla (<see cref="RecogeEnTiendaTocado"/>): sin él la API no toca nada; con él lo
    ''' traduce a ruta y recalcula portes y comisión. Ver RecogeEnTiendaReglas (módulo PedidoVenta).</summary>
    Public Property RecogeEnTienda As Boolean?
    ''' <summary>Nesto#503: el usuario ha tocado la casilla y hay que mandar <see cref="RecogeEnTienda"/>. No viaja.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property RecogeEnTiendaTocado As Boolean
    ''' <summary>Newtonsoft: RecogeEnTienda solo se manda si se ha tocado (si no, la API comparaba con lo leído y no cambiaba
    ''' nada, pero así ni se arriesga).</summary>
    Public Function ShouldSerializeRecogeEnTienda() As Boolean
        Return RecogeEnTiendaTocado
    End Function

    Public ReadOnly Property Bruto As Decimal
        Get
            Return Lineas.Sum(Function(l) l.Bruto)
        End Get
    End Property
    Public ReadOnly Property baseImponiblePicking As Decimal
        Get
            Dim baseImponibleParcial As Decimal
            For Each linea In Lineas.Where(Function(l) l.picking > 0)
                baseImponibleParcial += linea.BaseImponible
            Next
            Return baseImponibleParcial
        End Get
    End Property

    Public ReadOnly Property brutoPicking As Decimal
        Get
            Return Lineas.Where(Function(l) l.picking > 0).Sum(Function(l) l.Bruto)
        End Get
    End Property

    Public ReadOnly Property sumaDescuentos(linea As LineaPedidoVentaDTO) As Decimal
        Get
            ' Si no está marcado el aplicar descuento, solo aplica el de la propia línea
            If Not linea.aplicarDescuento Then
                Return linea.DescuentoLinea
            End If

            ' falta añadir el descuento del cliente y el descuento PP
            Return 1 - ((1 - linea.DescuentoLinea) * (1 - linea.DescuentoProducto))
        End Get
    End Property

    Public ReadOnly Property totalPicking As Decimal
        Get
            Dim totalParcial As Decimal
            For Each linea In Lineas.Where(Function(l) l.picking > 0)
                totalParcial += linea.Total
            Next
            Return totalParcial
        End Get
    End Property

    Public Overridable Property Efectos As ListaEfectos
    Public Overridable Property Prepagos() As ObservableCollection(Of PrepagoDTO)
    Public Overridable Property VendedoresGrupoProducto As ObservableCollection(Of VendedorGrupoProductoDTO)

    <OnDeserialized>
    Private Sub OnDeserializedMethod(context As StreamingContext)
        ' Establecer la referencia Pedido en cada línea después de la deserialización
        For Each linea As LineaPedidoVentaDTO In Lineas
            linea.Pedido = Me
        Next
    End Sub

#Region "IEquatable - Comparación para detectar cambios sin guardar (Issue #254)"

    ''' <summary>
    ''' Compara los campos editables del pedido que afectan a la facturación.
    ''' No compara las líneas (solo cabecera) ni campos de solo lectura.
    ''' </summary>
    Public Overloads Function Equals(other As PedidoVentaDTO) As Boolean Implements IEquatable(Of PedidoVentaDTO).Equals
        If other Is Nothing Then Return False
        If ReferenceEquals(Me, other) Then Return True

        ' Comparamos solo los campos que el usuario puede modificar y afectan a facturación.
        ' (Issue #254) Se eliminó el log temporal de diagnóstico: volcaba los comentarios
        ' completos de cada pedido a la ventana de salida en cada llamada a Equals, lo que
        ' saturaba el Output y dejaba la UI aparentemente colgada al filtrar listas grandes.
        Return StringsIguales(formaPago, other.formaPago) AndAlso
               StringsIguales(plazosPago, other.plazosPago) AndAlso
               StringsIguales(ccc, other.ccc) AndAlso
               StringsIguales(iva, other.iva) AndAlso
               StringsIguales(vendedor, other.vendedor) AndAlso
               StringsIguales(periodoFacturacion, other.periodoFacturacion) AndAlso
               StringsIguales(ruta, other.ruta) AndAlso
               StringsIguales(serie, other.serie) AndAlso
               StringsIguales(contacto, other.contacto) AndAlso
               StringsIguales(contactoCobro, other.contactoCobro) AndAlso
               StringsIguales(comentarios, other.comentarios) AndAlso
               StringsIguales(comentarioPicking, other.comentarioPicking) AndAlso
               StringsIguales(suPedido, other.suPedido) AndAlso
               Nullable.Equals(primerVencimiento, other.primerVencimiento) AndAlso
               noComisiona = other.noComisiona AndAlso
               mantenerJunto = other.mantenerJunto AndAlso
               servirJunto = other.servirJunto AndAlso
               Nullable.Equals(modoServicio, other.modoServicio) AndAlso
               Nullable.Equals(modoFacturacion, other.modoFacturacion) AndAlso
               avisarConImporteAlCogerPicking = other.avisarConImporteAlCogerPicking AndAlso
               notaEntrega = other.notaEntrega AndAlso
               Nullable.Equals(RecogeEnTienda, other.RecogeEnTienda) ' Nesto#503
    End Function

    ''' <summary>
    ''' Diagnóstico (Issue #254): devuelve los campos que difieren respecto a
    ''' 'other' (el snapshot), con formato "campo: 'snapshot' -> 'actual'".
    ''' DEBE mantenerse en sync con Equals. Pensado para llamarse UNA sola vez
    ''' al detectar cambios (no en el hot path de Equals).
    ''' </summary>
    Public Function ObtenerCamposDiferentes(other As PedidoVentaDTO) As List(Of String)
        Dim difs As New List(Of String)
        If other Is Nothing Then
            difs.Add("(el snapshot es Nothing)")
            Return difs
        End If
        If ReferenceEquals(Me, other) Then Return difs

        AnadirSiTextoDistinto(difs, "formaPago", formaPago, other.formaPago)
        AnadirSiTextoDistinto(difs, "plazosPago", plazosPago, other.plazosPago)
        AnadirSiTextoDistinto(difs, "ccc", ccc, other.ccc)
        AnadirSiTextoDistinto(difs, "iva", iva, other.iva)
        AnadirSiTextoDistinto(difs, "vendedor", vendedor, other.vendedor)
        AnadirSiTextoDistinto(difs, "periodoFacturacion", periodoFacturacion, other.periodoFacturacion)
        AnadirSiTextoDistinto(difs, "ruta", ruta, other.ruta)
        AnadirSiTextoDistinto(difs, "serie", serie, other.serie)
        AnadirSiTextoDistinto(difs, "contacto", contacto, other.contacto)
        AnadirSiTextoDistinto(difs, "contactoCobro", contactoCobro, other.contactoCobro)
        AnadirSiTextoDistinto(difs, "comentarios", comentarios, other.comentarios)
        AnadirSiTextoDistinto(difs, "comentarioPicking", comentarioPicking, other.comentarioPicking)
        AnadirSiTextoDistinto(difs, "suPedido", suPedido, other.suPedido)
        If Not Nullable.Equals(primerVencimiento, other.primerVencimiento) Then
            difs.Add($"primerVencimiento: '{other.primerVencimiento}' -> '{primerVencimiento}'")
        End If
        If noComisiona <> other.noComisiona Then
            difs.Add($"noComisiona: '{other.noComisiona}' -> '{noComisiona}'")
        End If
        If mantenerJunto <> other.mantenerJunto Then
            difs.Add($"mantenerJunto: '{other.mantenerJunto}' -> '{mantenerJunto}'")
        End If
        If servirJunto <> other.servirJunto Then
            difs.Add($"servirJunto: '{other.servirJunto}' -> '{servirJunto}'")
        End If
        If Not Nullable.Equals(modoServicio, other.modoServicio) Then
            difs.Add($"modoServicio: '{other.modoServicio}' -> '{modoServicio}'")
        End If
        If Not Nullable.Equals(modoFacturacion, other.modoFacturacion) Then
            difs.Add($"modoFacturacion: '{other.modoFacturacion}' -> '{modoFacturacion}'")
        End If
        If avisarConImporteAlCogerPicking <> other.avisarConImporteAlCogerPicking Then
            difs.Add($"avisarConImporteAlCogerPicking: '{other.avisarConImporteAlCogerPicking}' -> '{avisarConImporteAlCogerPicking}'")
        End If
        If notaEntrega <> other.notaEntrega Then
            difs.Add($"notaEntrega: '{other.notaEntrega}' -> '{notaEntrega}'")
        End If
        If Not Nullable.Equals(RecogeEnTienda, other.RecogeEnTienda) Then
            difs.Add($"RecogeEnTienda: '{other.RecogeEnTienda}' -> '{RecogeEnTienda}'")
        End If
        Return difs
    End Function

    Private Shared Sub AnadirSiTextoDistinto(difs As List(Of String), campo As String, valorActual As String, valorSnapshot As String)
        If Not StringsIguales(valorActual, valorSnapshot) Then
            difs.Add($"{campo}: '{TruncarDiagnostico(valorSnapshot)}' -> '{TruncarDiagnostico(valorActual)}'")
        End If
    End Sub

    Private Shared Function TruncarDiagnostico(valor As String) As String
        If valor Is Nothing Then Return "<Nothing>"
        Dim v = valor.Replace(vbCr, "\r").Replace(vbLf, "\n")
        Const maxLong As Integer = 200
        If v.Length > maxLong Then Return v.Substring(0, maxLong) & "…(+" & (v.Length - maxLong) & ")"
        Return v
    End Function

    ''' <summary>
    ''' Compara dos strings tratando Nothing y "" como iguales, y aplicando Trim().
    ''' Esto es necesario porque:
    ''' - La API puede devolver Nothing y el DTO puede tener ""
    ''' - La BD tiene campos de longitud fija que vienen con espacios al final
    ''' </summary>
    Private Shared Function StringsIguales(s1 As String, s2 As String) As Boolean
        ' Normalizar: tratar Nothing como "" y quitar espacios
        Dim str1 = If(s1, String.Empty).Trim()
        Dim str2 = If(s2, String.Empty).Trim()
        Return String.Equals(str1, str2, StringComparison.Ordinal)
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(TryCast(obj, PedidoVentaDTO))
    End Function

    Public Overrides Function GetHashCode() As Integer
        ' Usamos XOR para evitar overflow en las operaciones
        Dim hash As Integer = 17
        hash = hash Xor If(formaPago IsNot Nothing, formaPago.GetHashCode(), 0)
        hash = hash Xor If(ccc IsNot Nothing, ccc.GetHashCode(), 0)
        hash = hash Xor If(plazosPago IsNot Nothing, plazosPago.GetHashCode(), 0)
        hash = hash Xor If(iva IsNot Nothing, iva.GetHashCode(), 0)
        Return hash
    End Function

    ''' <summary>
    ''' Crea una copia superficial del pedido para guardar como snapshot.
    ''' Solo copia los campos comparados en Equals.
    ''' </summary>
    Public Function CrearSnapshot() As PedidoVentaDTO
        Return New PedidoVentaDTO() With {
            .empresa = Me.empresa,
            .numero = Me.numero,
            .cliente = Me.cliente,
            .contacto = Me.contacto,
            .formaPago = Me.formaPago,
            .plazosPago = Me.plazosPago,
            .primerVencimiento = Me.primerVencimiento,
            .ccc = Me.ccc,
            .iva = Me.iva,
            .vendedor = Me.vendedor,
            .periodoFacturacion = Me.periodoFacturacion,
            .ruta = Me.ruta,
            .serie = Me.serie,
            .contactoCobro = Me.contactoCobro,
            .comentarios = Me.comentarios,
            .comentarioPicking = Me.comentarioPicking,
            .avisarConImporteAlCogerPicking = Me.avisarConImporteAlCogerPicking,
            .suPedido = Me.suPedido,
            .noComisiona = Me.noComisiona,
            .mantenerJunto = Me.mantenerJunto,
            .servirJunto = Me.servirJunto,
            .modoServicio = Me.modoServicio,
            .modoFacturacion = Me.modoFacturacion,
            .notaEntrega = Me.notaEntrega,
            .RecogeEnTienda = Me.RecogeEnTienda
        }
    End Function

#End Region

#Region "Helpers para lógica de negocio"

    ''' <summary>
    ''' Determina si se deben sobrescribir los datos del cliente (origen, contactoCobro)
    ''' al asignar ClienteCompleto en el ViewModel.
    ''' Solo se sobrescriben en pedidos NUEVOS, no en existentes.
    ''' </summary>
    ''' <param name="esPedidoNuevo">True si el pedido es nuevo (numero = 0)</param>
    ''' <returns>True si se deben sobrescribir los datos del cliente</returns>
    Public Shared Function DebeSobrescribirDatosCliente(esPedidoNuevo As Boolean) As Boolean
        Return esPedidoNuevo
    End Function

    Private Const FORMA_PAGO_RECIBO As String = "RCB"

    ''' <summary>
    ''' Caso real pedido 918386 (Issue #254): un pedido con forma de pago Recibo
    ''' (RCB) y CCC a NULL en BD es un estado incompleto, porque el Recibo exige una
    ''' cuenta de cobro. Al abrir el detalle, el SelectorCCC le asigna automáticamente
    ''' el CCC del cliente, lo que dispara el falso "el pedido tiene cambios sin
    ''' guardar" aunque el usuario no toque nada.
    '''
    ''' Detecta exactamente ese escenario comparando con el snapshot: forma de pago
    ''' Recibo, el snapshot SIN CCC y el estado actual CON CCC. En ese caso queremos
    ''' mostrar un mensaje explicativo en vez del genérico.
    ''' </summary>
    Public Function EsCccAsignadoAutomaticamentePorRecibo(snapshot As PedidoVentaDTO) As Boolean
        If snapshot Is Nothing Then Return False
        ' La forma de pago actual debe ser Recibo (el campo viene de un char de BD
        ' que puede traer espacios de padding).
        If Not String.Equals(If(formaPago, String.Empty).Trim(), FORMA_PAGO_RECIBO, StringComparison.OrdinalIgnoreCase) Then Return False
        ' El snapshot (lo que vino del API) no tenía CCC...
        If Not String.IsNullOrWhiteSpace(snapshot.ccc) Then Return False
        ' ...y ahora sí lo tiene (lo asignó el SelectorCCC).
        If String.IsNullOrWhiteSpace(ccc) Then Return False
        Return True
    End Function

    ''' <summary>
    ''' Devuelve un mensaje explicativo cuando el cambio sin guardar se debe a que el
    ''' SelectorCCC asignó automáticamente el CCC por tener forma de pago Recibo (RCB)
    ''' sin CCC previo. Devuelve Nothing si no es ese escenario (entonces el llamante
    ''' usa el mensaje genérico de "cambios sin guardar").
    ''' </summary>
    Public Function ObtenerMensajeCccAsignadoPorRecibo(snapshot As PedidoVentaDTO) As String
        If Not EsCccAsignadoAutomaticamentePorRecibo(snapshot) Then Return Nothing
        Return "Este pedido tiene forma de pago Recibo (RCB) pero no tenía asignada ninguna cuenta de cobro (CCC)." & vbCrLf &
               $"Se le ha asignado automáticamente el CCC «{ccc.Trim()}» del cliente." & vbCrLf & vbCrLf &
               "• Pulse «Sí» para GUARDAR ese CCC en el pedido (recomendado: si no, el recibo de la factura podría salir sin cuenta de cobro)." & vbCrLf &
               "• Pulse «No» para continuar SIN guardar."
    End Function

#End Region

End Class


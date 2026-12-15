Imports System.Threading
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>
''' Nesto#642 (NestoAPI#873, pedido 929555): que nadie guarde un pedido con una copia vieja.
''' - La API manda la versión del pedido al leerlo, crearlo y modificarlo (va en el modelo, <see cref="PedidoVentaDTO.Version"/>) y,
'''   si al guardar ya no es la del pedido guardado, contesta 409 PEDIDO_CAMBIADO sin guardar nada: se enseña su mensaje (quién y
'''   cuándo) y se ofrece recargar.
''' - En tiempo real: mientras el detalle está a la vista se está en el grupo «Pedido:{empresa}:{numero}» del hub del almacén (el
'''   mismo patrón que «Reposiciones:{tienda}»). Si llega «pedidoCambiado» con otra versión (otra persona u otra ventana; el aviso
'''   del propio guardado trae la versión que acaba de devolver el PUT), banda «Aida ha modificado este pedido a las 15:14.
'''   Recárguelo antes de guardar», y Guardar deshabilitado hasta recargar.
''' - Ampliación (OK de Carlos 17/11/26): el botón principal de la banda y del 409 es «Recargar conservando mis cambios» (relee y pone
'''   encima lo del usuario con <see cref="FusionCambiosPedido"/>, preguntando solo lo que han tocado los dos); «Recargar sin mis
'''   cambios» queda como opción aparte y con confirmación.
''' - Sin temporizadores: al volver a enseñar el detalle (otra pestaña) o al recuperar la conexión se pregunta la versión una vez
'''   (GET …/Version), por si se perdió algún aviso. Lo que no llegue lo para el 409.
''' </summary>
Partial Public Class DetallePedidoViewModel

    ''' <summary>Los grupos de SignalR (Nothing = sin tiempo real: solo el 409). Friend para los tests.</summary>
    Friend Property GruposTiempoReal As IGruposAlmacenTiempoReal

    ''' <summary>Nesto#642 (ampliación): el botón principal de la banda, «Recargar conservando mis cambios».</summary>
    Public Property RecargarPedidoCambiadoCommand As AsyncRelayCommand
    ''' <summary>Nesto#642 (ampliación): «Recargar sin mis cambios», con confirmación.</summary>
    Public Property RecargarSinMisCambiosCommand As AsyncRelayCommand

    Public Const TEXTO_RECARGAR_CONSERVANDO As String = "Recargar conservando mis cambios"
    Public Const TEXTO_RECARGAR_SIN_CAMBIOS As String = "Recargar sin mis cambios"

    ''' <summary>
    ''' Nesto#642 (ampliación): el pedido tal como estaba guardado al cargarlo (o tras el último guardado sin líneas nuevas), para
    ''' separar los cambios del usuario de los del otro. Nothing si no se sabe (recién creado o guardado con líneas nuevas: sus
    ''' Nº de orden solo los sabe el servidor).
    ''' </summary>
    Private _fotoAlCargar As PedidoVentaDTO
    ''' <summary>Quién ha cambiado el pedido (el de la banda o el del 409), para las preguntas.</summary>
    Private _usuarioQueLoCambio As String

    Private _contextoUIVersion As SynchronizationContext
    Private _grupoPedidoActual As String
    Private _avisosPedidoActivos As Boolean
    Private _avisosPedidoYaActivados As Boolean
    Private _guardandoPedido As Boolean
    Private _avisoDuranteGuardado As PedidoCambiadoAviso

    Private Sub InicializarVersionPedido(avisos As IAvisosEnTiempoReal)
        GruposTiempoReal = TryCast(avisos, IGruposAlmacenTiempoReal)
        _contextoUIVersion = SynchronizationContext.Current
        RecargarPedidoCambiadoCommand = New AsyncRelayCommand(AddressOf RecargarConservandoCambiosAsync, Function() PedidoCambiadoPorOtro)
        RecargarSinMisCambiosCommand = New AsyncRelayCommand(AddressOf RecargarPedidoCambiadoAsync, Function() PedidoCambiadoPorOtro)
    End Sub

    ''' <summary>La foto tras guardar: lo que hay en pantalla, salvo que lleve líneas nuevas (sin Nº de orden): entonces no se sabe.</summary>
    Private Function FotoTrasGuardar() As PedidoVentaDTO
        If pedido?.Model Is Nothing OrElse pedido.numero <= 0 OrElse pedido.Model.Lineas Is Nothing OrElse
            pedido.Model.Lineas.Any(Function(l) l IsNot Nothing AndAlso l.id <= 0) Then
            Return Nothing
        End If
        Return FusionCambiosPedido.ClonarPedido(pedido.Model)
    End Function

    ''' <summary>
    ''' Nesto#642 (NestoAPI#873, ampliación): tras un PUT o POST bueno, si la API ha devuelto el pedido tal como ha quedado
    ''' (<see cref="PedidoVentaDTO.GuardadoEnServidor"/>: con los Nº de orden de las líneas nuevas y su versión, leídos de forma
    ''' coherente), se enseña ese y pasa a ser la foto, como si se hubiera recargado pero sin otra lectura: la línea seleccionada se
    ''' conserva. Así «Recargar conservando mis cambios» funciona también después de guardar líneas nuevas. Sin él (API vieja), lo
    ''' de antes.
    ''' </summary>
    Friend Function AdoptarPedidoGuardadoSiLoHay() As Boolean
        Dim guardado As PedidoVentaDTO = pedido?.Model?.GuardadoEnServidor
        If guardado Is Nothing Then
            Return False
        End If
        pedido.Model.GuardadoEnServidor = Nothing
        If guardado.numero <> pedido.numero Then
            Return False
        End If
        Dim idSeleccionada As Integer = If(lineaActual?.id, 0)
        Dim posicionSeleccionada As Integer = If(lineaActual Is Nothing, -1, pedido.Lineas.IndexOf(lineaActual))
        _fotoAlCargar = FusionCambiosPedido.ClonarPedido(guardado)
        pedido = New PedidoVentaWrapper(guardado)
        _snapshotPedidoGuardado = guardado.CrearSnapshot()
        ' Solo el IVA del doble clic: pedido.iva no se toca (ni se le quitan los espacios), así que no hay falso «el pedido ha cambiado»
        RecordarIvaOriginal(pedido.iva, IvaDireccionDelPedido())
        Dim unusedImporte = ProponerImporteCobroAsync() ' Sugerencia 1686
        If idSeleccionada > 0 Then
            lineaActual = pedido.Lineas.FirstOrDefault(Function(l) l.id = idSeleccionada)
        ElseIf posicionSeleccionada >= 0 AndAlso posicionSeleccionada < pedido.Lineas.Count Then
            lineaActual = pedido.Lineas(posicionSeleccionada) ' una línea nueva: la de la misma posición
        End If
        Return True
    End Function

    ''' <summary>
    ''' Sugerencia 1677: si se puede cargar otro pedido en este detalle sin perder nada (al reutilizar su pestaña para el pedido que
    ''' se acaba de grabar en la plantilla). La regla: <see cref="ReglaPestanaPedidosReutilizable.EstadoDelDetalle"/>.
    ''' </summary>
    Public ReadOnly Property EstadoCambiosPestana As EstadoCambiosPestanaPedidos
        Get
            Return ReglaPestanaPedidosReutilizable.EstadoDelDetalle(pedido?.Model, _guardandoPedido, TieneCambiosSinGuardar, _fotoAlCargar)
        End Get
    End Property

    ''' <summary>Para los tests: hay foto con la que conservar los cambios.</summary>
    Friend ReadOnly Property TieneFotoAlCargar As Boolean
        Get
            Return _fotoAlCargar IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' Nesto#642 (ampliación): lee el pedido del servidor y pone encima los cambios del usuario (<see cref="FusionCambiosPedido"/>).
    ''' Solo pregunta lo que han tocado los dos; «Cancelar» en una pregunta deja la pantalla como estaba. Al terminar el pedido
    ''' queda con la versión nueva y los cambios sin guardar, para que los revise y guarde.
    ''' </summary>
    Friend Async Function RecargarConservandoCambiosAsync() As Task
        If pedido?.Model Is Nothing OrElse pedido.numero <= 0 Then
            Return
        End If
        If _fotoAlCargar Is Nothing Then
            ' Recién creado o guardado con líneas nuevas: no se pueden separar sus cambios de los del otro
            Dim seguir As Boolean = Await dialogService.ShowConfirmationAsync("Recargar el pedido",
                "Desde que guardó el pedido no se ha vuelto a leer, así que no se pueden separar sus cambios de los de la otra persona. " &
                "¿Desea recargarlo sin sus cambios?")
            If seguir Then
                Await RecargarPedidoAsync()
            End If
            Return
        End If
        Dim foto As PedidoVentaDTO = _fotoAlCargar
        Dim mio As PedidoVentaDTO = pedido.Model
        Dim otro As String = _usuarioQueLoCambio
        Dim resultado As ResultadoFusionPedido = Nothing
        Dim cargado As Boolean = Await CargarPedidoAsync(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero},
            Function(servidor)
                resultado = FusionCambiosPedido.Fusionar(foto, mio, servidor)
                For Each conflicto In resultado.Conflictos
                    Dim respuesta As ResultadoBoton = ConfirmacionConBotones.PreguntarTres(dialogService, "Los dos han cambiado lo mismo",
                        conflicto.Pregunta(otro), conflicto.TextoOpcionUsted, conflicto.TextoOpcionOtro, "Cancelar")
                    If respuesta = ResultadoBoton.Cancel Then
                        Return Task.FromResult(Of PedidoVentaDTO)(Nothing)
                    End If
                    resultado.Resolver(conflicto, respuesta = ResultadoBoton.OK)
                Next
                Return Task.FromResult(resultado.Pedido)
            End Function)
        If Not cargado Then
            If resultado IsNot Nothing Then
                dialogService.ShowNotification("Recargar el pedido", "No se ha recargado nada: el pedido sigue como lo tenía.")
            End If
            Return
        End If
        Dim texto As String = If(resultado.CambiosAplicados + resultado.Conflictos.Count = 0,
            "Se ha recargado el pedido. No tenía cambios sin guardar.",
            "Se ha recargado el pedido con sus cambios encima. Revíselo y guárdelo.")
        If resultado.Avisos.Any() Then
            texto &= vbCrLf & vbCrLf & String.Join(vbCrLf, resultado.Avisos)
        End If
        dialogService.ShowNotification("Recargar el pedido", texto)
    End Function

    Private _pedidoCambiadoPorOtro As Boolean
    ''' <summary>Alguien ha guardado el pedido desde que se cargó: banda visible y Guardar deshabilitado hasta recargar.</summary>
    Public Property PedidoCambiadoPorOtro As Boolean
        Get
            Return _pedidoCambiadoPorOtro
        End Get
        Private Set(value As Boolean)
            If SetProperty(_pedidoCambiadoPorOtro, value) Then
                cmdModificarPedido?.NotifyCanExecuteChanged()
                RecargarPedidoCambiadoCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _textoPedidoCambiadoPorOtro As String
    ''' <summary>«Aida ha modificado este pedido a las 15:14. Recárguelo antes de guardar.»</summary>
    Public Property TextoPedidoCambiadoPorOtro As String
        Get
            Return _textoPedidoCambiadoPorOtro
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_textoPedidoCambiadoPorOtro, value)
        End Set
    End Property

    ''' <summary>El texto de la banda. Sin quién o sin cuándo, sin ellos; si no fue hoy, con el día.</summary>
    Friend Shared Function TextoBandaPedidoCambiado(usuario As String, fecha As Date?, hoy As Date) As String
        Dim quien As String = If(String.IsNullOrWhiteSpace(usuario), "Otra persona", usuario.Trim())
        Dim cuando As String = String.Empty
        If fecha.HasValue AndAlso fecha.Value > Date.MinValue Then
            cuando = If(fecha.Value.Date = hoy.Date,
                        $" a las {fecha.Value:HH\:mm}",
                        $" el {fecha.Value:dd\/MM\/yyyy} a las {fecha.Value:HH\:mm}")
        End If
        Return $"{quien} ha modificado este pedido{cuando}. Recárguelo antes de guardar."
    End Function

    ''' <summary>
    ''' Si el aviso es de un cambio que este detalle no ha hecho: del pedido en pantalla y con otra versión que la suya (el aviso del
    ''' propio guardado trae la versión que devolvió el PUT). Sin versión en el aviso, se avisa (no se sabe).
    ''' </summary>
    Friend Shared Function EsCambioDeOtro(aviso As PedidoCambiadoAviso, empresa As String, numero As Integer, versionPropia As String) As Boolean
        If aviso Is Nothing OrElse numero <= 0 OrElse aviso.Pedido <> numero OrElse
            Not String.Equals(If(aviso.Empresa, String.Empty).Trim(), If(empresa, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase) Then
            Return False
        End If
        If String.IsNullOrWhiteSpace(aviso.Version) Then
            Return True
        End If
        Return Not String.Equals(aviso.Version.Trim(), If(versionPropia, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>El grupo del pedido en pantalla, o Nothing si no hay (o es nuevo).</summary>
    Private Function GrupoDelPedidoEnPantalla() As String
        If pedido Is Nothing OrElse pedido.numero <= 0 OrElse String.IsNullOrWhiteSpace(pedido.empresa) Then
            Return Nothing
        End If
        Return GruposAlmacen.Pedido(pedido.empresa, pedido.numero)
    End Function

    ''' <summary>La vista se enseña (Loaded): se entra en el grupo del pedido; si vuelve a verse, se mira la versión una vez.</summary>
    Public Sub ActivarAvisosPedido()
        If _avisosPedidoActivos Then
            Return
        End If
        _avisosPedidoActivos = True
        If GruposTiempoReal IsNot Nothing Then
            RemoveHandler GruposTiempoReal.PedidoCambiado, AddressOf AlLlegarPedidoCambiado
            AddHandler GruposTiempoReal.PedidoCambiado, AddressOf AlLlegarPedidoCambiado
            RemoveHandler GruposTiempoReal.GrupoHaCambiado, AddressOf AlCambiarGrupoPedido
            AddHandler GruposTiempoReal.GrupoHaCambiado, AddressOf AlCambiarGrupoPedido
        End If
        EntrarEnGrupoDelPedido()
        If _avisosPedidoYaActivados Then
            ComprobacionVersionEnCurso = ComprobarVersionPedidoAsync() ' estuvo oculta: pudo perderse algún aviso
        End If
        _avisosPedidoYaActivados = True
    End Sub

    ''' <summary>La vista se oculta o se cierra (Unloaded, o se le quita el DataContext): se sale del grupo. Nunca lanza.</summary>
    Public Sub DesactivarAvisosPedido()
        If Not _avisosPedidoActivos Then
            Return
        End If
        _avisosPedidoActivos = False
        SalirDelGrupoDelPedido()
        If GruposTiempoReal IsNot Nothing Then
            RemoveHandler GruposTiempoReal.PedidoCambiado, AddressOf AlLlegarPedidoCambiado
            RemoveHandler GruposTiempoReal.GrupoHaCambiado, AddressOf AlCambiarGrupoPedido
        End If
    End Sub

    Private Sub EntrarEnGrupoDelPedido()
        Dim grupo As String = If(_avisosPedidoActivos, GrupoDelPedidoEnPantalla(), Nothing)
        If String.Equals(grupo, _grupoPedidoActual, StringComparison.OrdinalIgnoreCase) Then
            Return
        End If
        SalirDelGrupoDelPedido()
        If grupo Is Nothing OrElse GruposTiempoReal Is Nothing Then
            Return
        End If
        _grupoPedidoActual = grupo
        GruposTiempoReal.EntrarEnGrupo(grupo)
    End Sub

    Private Sub SalirDelGrupoDelPedido()
        If _grupoPedidoActual Is Nothing Then
            Return
        End If
        Dim grupo As String = _grupoPedidoActual
        _grupoPedidoActual = Nothing
        GruposTiempoReal?.SalirDeGrupo(grupo)
    End Sub

    ''' <summary>Para los tests: el grupo en el que está el detalle (Nothing si en ninguno).</summary>
    Friend ReadOnly Property GrupoPedidoActual As String
        Get
            Return _grupoPedidoActual
        End Get
    End Property

    ''' <summary>Se ha cargado (o creado) otro pedido en pantalla: fuera la banda y al grupo del pedido nuevo.</summary>
    Friend Sub AlCambiarElPedidoEnPantalla()
        PedidoCambiadoPorOtro = False
        TextoPedidoCambiadoPorOtro = Nothing
        _avisoDuranteGuardado = Nothing
        _usuarioQueLoCambio = Nothing
        OlvidarHuella() ' Carlos 26/11/26: la huella es la de la versión que se acaba de poner
        EntrarEnGrupoDelPedido()
        RecordarHuellaEnCurso = RecordarHuellaContenidoAsync()
    End Sub

    Private Sub EnLaUI(accion As Action)
        If _contextoUIVersion IsNot Nothing AndAlso SynchronizationContext.Current IsNot _contextoUIVersion Then
            _contextoUIVersion.Post(Sub(estado) accion(), Nothing)
        Else
            accion()
        End If
    End Sub

    ''' <summary>«pedidoCambiado» (llega en otro hilo).</summary>
    Private Sub AlLlegarPedidoCambiado(sender As Object, aviso As PedidoCambiadoAviso)
        EnLaUI(Sub() ProcesarPedidoCambiado(aviso))
    End Sub

    ''' <summary>Tras recuperar la conexión llega «haCambiado» de cada grupo: se pregunta la versión una vez.</summary>
    Private Sub AlCambiarGrupoPedido(sender As Object, grupo As String)
        If _grupoPedidoActual Is Nothing OrElse Not String.Equals(grupo?.Trim(), _grupoPedidoActual, StringComparison.OrdinalIgnoreCase) Then
            Return
        End If
        EnLaUI(Sub() ComprobacionVersionEnCurso = ComprobarVersionPedidoAsync())
    End Sub

    ''' <summary>Friend para los tests: lo que se hace con un «pedidoCambiado», ya en el hilo de la UI.</summary>
    Friend Sub ProcesarPedidoCambiado(aviso As PedidoCambiadoAviso)
        If pedido?.Model Is Nothing OrElse aviso Is Nothing Then
            Return
        End If
        If _guardandoPedido Then
            ' Puede ser el aviso del propio guardado, que llega antes que la respuesta del PUT: se mira al terminar
            _avisoDuranteGuardado = aviso
            Return
        End If
        If EsCambioDeOtro(aviso, pedido.empresa, pedido.numero, pedido.Model.Version) Then
            MostrarPedidoCambiadoPorOtro(aviso.Usuario, aviso.Fecha, aviso.HuellaContenido, aviso.Pickings, aviso.Motivo)
        ElseIf Not String.IsNullOrWhiteSpace(aviso.Version) AndAlso MismaVersion(aviso.Version, pedido.Model.Version) AndAlso
            Not PedidoCambiadoPorOtro Then
            RecordarHuella(aviso.HuellaContenido, aviso.Pickings) ' el aviso del propio guardado trae la huella de la versión nueva
        End If
    End Sub

    Private Sub MostrarPedidoCambiadoPorOtro(usuario As String, fecha As Date?, Optional huellaNueva As String = Nothing,
                                             Optional pickingsNuevos As IEnumerable(Of Integer) = Nothing, Optional motivo As String = Nothing)
        Dim yaIncluida As Boolean = AutoriaYaIncluida(usuario, fecha) ' Nesto#658
        TextoPedidoCambiadoPorOtro = TextoBandaConAutoria(_huellaContenido, PickingsConocidos(), usuario, fecha, huellaNueva, pickingsNuevos, motivo,
                                                          Ahora.Invoke().Date, yaIncluida)
        Dim deUstedMismo As Boolean = Not yaIncluida AndAlso EsUsuarioPropio(usuario, configuracion?.usuario) AndAlso
            Not EsCambioSoloDePicking(_huellaContenido, huellaNueva)
        If deUstedMismo Then
            TextoPedidoCambiadoPorOtro = TextoBandaUstedMismo(fecha, Ahora.Invoke().Date) ' Carlos 04/12/26
        End If
        If yaIncluida Then
            _usuarioQueLoCambio = Nothing ' Nesto#658: quien sale no es quien lo ha cambiado
        ElseIf deUstedMismo Then
            _usuarioQueLoCambio = "Usted mismo (desde otra ventana)"
        ElseIf Not String.IsNullOrWhiteSpace(usuario) Then
            _usuarioQueLoCambio = usuario.Trim()
        ElseIf EsCambioSoloDePicking(_huellaContenido, huellaNueva) Then
            _usuarioQueLoCambio = QUIEN_SACA_EL_PICKING_POR_DEFECTO
        End If
        PedidoCambiadoPorOtro = True
    End Sub

#Region "Lo que ha cambiado es el picking (Carlos 26/11/26)"
    ' Sacar o quitar el picking cambia la versión del pedido, pero no lo que edita un usuario: la banda decía «Carlos ha modificado
    ' este pedido a las 10:58» cuando había sido Almacén. La API manda, en GET …/Version, en el 409 y en «pedidoCambiado», la huella
    ' del contenido (sin el picking ni quién/cuándo) y los pickings: con la misma huella, la banda dice lo que de verdad ha pasado.
    ' Con la API antigua (sin huella), todo como antes.

    Public Const MOTIVO_PICKING_SACADO As String = "PickingSacado"
    Public Const MOTIVO_PICKING_QUITADO As String = "PickingQuitado"
    Public Const QUIEN_SACA_EL_PICKING_POR_DEFECTO As String = "Almacén"

    ''' <summary>La huella del contenido del pedido en pantalla (la de su versión); Nothing si no se sabe.</summary>
    Private _huellaContenido As String
    ''' <summary>Los pickings del pedido en pantalla según la API (Nothing: se sacan de las líneas).</summary>
    Private _pickingsConocidos As List(Of Integer)
    ''' <summary>La versión para la que ya se ha pedido la huella (para no pedirla dos veces).</summary>
    Private _versionHuellaPedida As String

    ''' <summary>Para los tests: la huella que se tiene.</summary>
    Friend ReadOnly Property HuellaContenidoConocida As String
        Get
            Return _huellaContenido
        End Get
    End Property

    ''' <summary>Para los tests: la última lectura de la huella lanzada.</summary>
    Friend Property RecordarHuellaEnCurso As Task = Task.CompletedTask

    Private Function PickingsConocidos() As IEnumerable(Of Integer)
        If _pickingsConocidos IsNot Nothing Then
            Return _pickingsConocidos
        End If
        Return PickingsDeLineas(pedido?.Model?.Lineas)
    End Function

    ''' <summary>Los pickings ≠ 0 de las líneas, ordenados y sin repetir (lo mismo que calcula la API).</summary>
    Friend Shared Function PickingsDeLineas(lineas As IEnumerable(Of LineaPedidoVentaDTO)) As List(Of Integer)
        If lineas Is Nothing Then
            Return New List(Of Integer)
        End If
        Return lineas.Where(Function(l) l IsNot Nothing AndAlso l.picking <> 0).
            Select(Function(l) l.picking).Distinct().OrderBy(Function(p) p).ToList()
    End Function

    ''' <summary>Con las dos huellas y la misma, lo que ha cambiado no es el contenido. Sin alguna (API antigua), no se sabe: False.</summary>
    Friend Shared Function EsCambioSoloDePicking(huellaPropia As String, huellaNueva As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(huellaPropia) AndAlso Not String.IsNullOrWhiteSpace(huellaNueva) AndAlso
            String.Equals(huellaPropia.Trim(), huellaNueva.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' El texto de la banda. Con la misma huella: «Almacén ha sacado el picking 100123 de este pedido. Recárguelo antes de guardar.»
    ''' («… ha quitado el picking …»). El motivo lo dice la API; sin él, se deduce de los pickings. Si no se puede decir qué ha
    ''' pasado con el picking, o la huella es otra (o no se sabe), el texto de siempre.
    ''' </summary>
    Friend Shared Function TextoBandaSegunCambio(huellaPropia As String, pickingsPropios As IEnumerable(Of Integer), usuario As String, fecha As Date?,
                                                  huellaNueva As String, pickingsNuevos As IEnumerable(Of Integer), motivo As String, hoy As Date) As String
        If Not EsCambioSoloDePicking(huellaPropia, huellaNueva) Then
            Return TextoBandaPedidoCambiado(usuario, fecha, hoy)
        End If
        Dim propios As List(Of Integer) = If(pickingsPropios, Enumerable.Empty(Of Integer)()).Where(Function(p) p <> 0).Distinct().ToList()
        Dim nuevos As List(Of Integer) = If(pickingsNuevos, Enumerable.Empty(Of Integer)()).Where(Function(p) p <> 0).Distinct().ToList()
        Dim sacados As List(Of Integer) = nuevos.Except(propios).OrderBy(Function(p) p).ToList()
        Dim quitados As List(Of Integer) = propios.Except(nuevos).OrderBy(Function(p) p).ToList()
        Dim accion As String
        Dim numeros As List(Of Integer)
        If String.Equals(motivo, MOTIVO_PICKING_SACADO, StringComparison.OrdinalIgnoreCase) Then
            accion = "ha sacado"
            numeros = If(sacados.Any(), sacados, nuevos)
        ElseIf String.Equals(motivo, MOTIVO_PICKING_QUITADO, StringComparison.OrdinalIgnoreCase) Then
            accion = "ha quitado"
            numeros = quitados
        ElseIf sacados.Any() Then
            accion = "ha sacado"
            numeros = sacados
        ElseIf quitados.Any() Then
            accion = "ha quitado"
            numeros = quitados
        Else
            Return TextoBandaPedidoCambiado(usuario, fecha, hoy)
        End If
        Dim quien As String = If(String.IsNullOrWhiteSpace(usuario), QUIEN_SACA_EL_PICKING_POR_DEFECTO, usuario.Trim())
        Return $"{quien} {accion} {TextoPickings(numeros)} de este pedido. Recárguelo antes de guardar."
    End Function

    ''' <summary>Si lo que ha cambiado se puede contar como «ha sacado / ha quitado el picking» (lo que decide <see cref="TextoBandaSegunCambio"/>).</summary>
    Private Shared Function HayCambioDePicking(pickingsPropios As IEnumerable(Of Integer), pickingsNuevos As IEnumerable(Of Integer), motivo As String) As Boolean
        If String.Equals(motivo, MOTIVO_PICKING_SACADO, StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(motivo, MOTIVO_PICKING_QUITADO, StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        Dim propios As List(Of Integer) = If(pickingsPropios, Enumerable.Empty(Of Integer)()).Where(Function(p) p <> 0).Distinct().ToList()
        Dim nuevos As List(Of Integer) = If(pickingsNuevos, Enumerable.Empty(Of Integer)()).Where(Function(p) p <> 0).Distinct().ToList()
        Return nuevos.Except(propios).Any() OrElse propios.Except(nuevos).Any()
    End Function

    Private Shared Function TextoPickings(numeros As List(Of Integer)) As String
        If numeros Is Nothing OrElse numeros.Count = 0 Then
            Return "el picking"
        End If
        If numeros.Count = 1 Then
            Return $"el picking {numeros(0)}"
        End If
        Return $"los pickings {String.Join(", ", numeros.Take(numeros.Count - 1))} y {numeros.Last()}"
    End Function

    ''' <summary>La huella y los pickings de la versión que tiene la pantalla.</summary>
    Private Sub RecordarHuella(huella As String, pickings As List(Of Integer))
        If String.IsNullOrWhiteSpace(huella) Then
            Return ' API antigua: se queda como estaba
        End If
        _huellaContenido = huella.Trim()
        _pickingsConocidos = If(pickings Is Nothing, Nothing, New List(Of Integer)(pickings))
        _versionHuellaPedida = pedido?.Model?.Version
    End Sub

    ''' <summary>Tras un guardado propio: si la versión ya no es la de la huella (y el aviso del propio guardado no la ha traído), se pide.</summary>
    Friend Sub ActualizarHuellaTrasGuardar()
        If pedido?.Model Is Nothing OrElse MismaVersion(_versionHuellaPedida, pedido.Model.Version) Then
            Return
        End If
        OlvidarHuella()
        RecordarHuellaEnCurso = RecordarHuellaContenidoAsync()
    End Sub

    ''' <summary>El pedido en pantalla es otro (o tiene otra versión): la huella que había ya no vale.</summary>
    Private Sub OlvidarHuella()
        _huellaContenido = Nothing
        _pickingsConocidos = Nothing
        _versionHuellaPedida = Nothing
    End Sub

    ''' <summary>
    ''' Pide una vez la huella de la versión que tiene la pantalla (GET …/Version; el GET del pedido no la trae). Si la versión ya no es
    ''' la de la pantalla, lo ha cambiado alguien: la banda. Nunca lanza; sin temporizadores (al cargar y al guardar).
    ''' </summary>
    Friend Async Function RecordarHuellaContenidoAsync() As Task
        Try
            Dim version As String = pedido?.Model?.Version
            If pedido Is Nothing OrElse pedido.numero <= 0 OrElse String.IsNullOrWhiteSpace(version) OrElse
                MismaVersion(_versionHuellaPedida, version) Then
                Return
            End If
            _versionHuellaPedida = version
            Dim empresa As String = pedido.empresa
            Dim numero As Integer = pedido.numero
            Dim actual As VersionPedidoModel = Await servicio.LeerVersionPedido(empresa, numero)
            If actual Is Nothing OrElse String.IsNullOrWhiteSpace(actual.Version) OrElse pedido?.Model Is Nothing OrElse pedido.numero <> numero Then
                Return
            End If
            If MismaVersion(actual.Version, pedido.Model.Version) Then
                RecordarHuella(actual.HuellaContenido, actual.Pickings)
            ElseIf Not _guardandoPedido AndAlso Not PedidoCambiadoPorOtro Then
                MostrarPedidoCambiadoPorOtro(actual.Usuario, actual.Fecha, actual.HuellaContenido, actual.Pickings)
            End If
        Catch
            ' Es una ayuda: sin huella, la banda de siempre
        End Try
    End Function
#End Region

    ''' <summary>Para los tests: la última comprobación de la versión lanzada.</summary>
    Friend Property ComprobacionVersionEnCurso As Task = Task.CompletedTask

    ''' <summary>Pregunta a la API la versión de ahora y, si no es la del pedido en pantalla, enseña la banda. Nunca lanza.</summary>
    Friend Async Function ComprobarVersionPedidoAsync() As Task
        Try
            If pedido?.Model Is Nothing OrElse pedido.numero <= 0 OrElse String.IsNullOrWhiteSpace(pedido.Model.Version) OrElse PedidoCambiadoPorOtro Then
                Return
            End If
            Dim empresa As String = pedido.empresa
            Dim numero As Integer = pedido.numero
            Dim actual As VersionPedidoModel = Await servicio.LeerVersionPedido(empresa, numero)
            If actual Is Nothing OrElse String.IsNullOrWhiteSpace(actual.Version) OrElse _guardandoPedido OrElse
                pedido?.Model Is Nothing OrElse pedido.numero <> numero Then
                Return
            End If
            If Not String.Equals(actual.Version.Trim(), If(pedido.Model.Version, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase) Then
                MostrarPedidoCambiadoPorOtro(actual.Usuario, actual.Fecha, actual.HuellaContenido, actual.Pickings)
            End If
        Catch
            ' Es una ayuda: si falla, el 409 del servidor lo para al guardar
        End Try
    End Function

    ''' <summary>Antes de guardar: marca que se está guardando (los avisos que lleguen se miran al terminar).</summary>
    Private Sub EmpezarGuardadoPedido()
        ' Puede anidarse (la etiqueta pendiente va dentro del guardado): solo el primero empieza de cero
        If _guardadosEnCurso = 0 Then
            _avisoDuranteGuardado = Nothing
        End If
        _guardadosEnCurso += 1
        _guardandoPedido = True
    End Sub

    Private _guardadosEnCurso As Integer

    ''' <summary>Al terminar de guardar (bien o mal): el aviso que llegó entre medias, ya con la versión que devolvió el PUT.</summary>
    Friend Sub TerminarGuardadoPedido()
        _guardadosEnCurso = Math.Max(0, _guardadosEnCurso - 1)
        If _guardadosEnCurso > 0 Then
            Return ' termina el de fuera
        End If
        _guardandoPedido = False
        Dim pendiente As PedidoCambiadoAviso = _avisoDuranteGuardado
        _avisoDuranteGuardado = Nothing
        If pendiente IsNot Nothing Then
            ProcesarPedidoCambiado(pendiente)
        End If
    End Sub

    ''' <summary>
    ''' El 409 PEDIDO_CAMBIADO (o Guardar con la banda puesta): el mensaje de la API y «¿Desea recargarlo ahora?». No se ha guardado nada.
    ''' </summary>
    Friend Async Function ResolverPedidoCambiadoAsync(ex As PedidoCambiadoException) As Task
        Dim mensaje As String = TextoPedidoCambiadoPorOtro
        If ex IsNot Nothing Then
            MostrarPedidoCambiadoPorOtro(ex.Usuario, ex.Fecha, ex.HuellaContenido, ex.Pickings)
            ' Carlos 26/11/26: si solo ha cambiado el picking, el texto de la banda dice la verdad («ha sacado el picking…»)
            ' Nesto#658: y si quien dice la API ya estaba en la versión de la pantalla, tampoco se le atribuye el cambio
            mensaje = If(EsCambioSoloDePicking(_huellaContenido, ex.HuellaContenido) OrElse AutoriaYaIncluida(ex.Usuario, ex.Fecha),
                         TextoPedidoCambiadoPorOtro, ex.Message)
        End If
        ' Nesto#642 (ampliación): lo normal es conservar lo suyo; descartarlo es una opción aparte (y se vuelve a confirmar)
        Dim respuesta As ResultadoBoton = ConfirmacionConBotones.PreguntarTres(dialogService, "Pedido modificado",
            mensaje & vbCrLf & vbCrLf & "No se ha guardado nada. Puede recargarlo conservando sus cambios: solo se le preguntará por " &
            "lo que hayan cambiado los dos.", TEXTO_RECARGAR_CONSERVANDO, TEXTO_RECARGAR_SIN_CAMBIOS, "Ahora no")
        If respuesta = ResultadoBoton.OK Then
            Await RecargarConservandoCambiosAsync()
        ElseIf respuesta = ResultadoBoton.No Then
            Await RecargarPedidoCambiadoAsync()
        End If
    End Function

    ''' <summary>«Recargar sin mis cambios»: siempre con confirmación (se pierde todo lo que no ha guardado).</summary>
    Friend Async Function RecargarPedidoCambiadoAsync() As Task
        If pedido Is Nothing OrElse pedido.numero <= 0 Then
            Return
        End If
        Dim seguir As Boolean = Await dialogService.ShowConfirmationAsync("Recargar sin sus cambios",
            "Al recargar el pedido sin sus cambios se pierde todo lo que no ha guardado (líneas nuevas incluidas). ¿Desea recargarlo así?")
        If Not seguir Then
            Return
        End If
        Await RecargarPedidoAsync()
    End Function

    Private Async Function RecargarPedidoAsync() As Task
        If pedido Is Nothing OrElse pedido.numero <= 0 Then
            Return
        End If
        Await CargarPedidoAsync(New ResumenPedido With {.empresa = pedido.empresa, .numero = pedido.numero})
    End Function

    ''' <summary>
    ''' Nesto#642 (Carlos 17/11/26): las acciones del detalle que cambian el pedido sin recargarlo (retener, liberar, decidir la
    ''' retención por falta, la cabecera de la nota, la etiqueta pendiente, servir lo pendiente, el P.O. de la factura) pasan por
    ''' aquí para que el siguiente Guardar no dé el 409 «usted mismo»:
    ''' 1. Antes, se pregunta la versión: si ya no es la de la pantalla, lo ha cambiado otro (banda) y después NO se adopta la nueva
    '''    (se taparía lo del otro).
    ''' 2. La acción; mientras, los «pedidoCambiado» que lleguen se miran al terminar (el de la propia acción no saca la banda).
    ''' 3. Si ha ido bien y la pantalla estaba al día, se adopta la versión de después (GET …/Version).
    ''' Si la acción lanza, se propaga y no se toca la versión. Si la API no contesta la versión, se queda como estaba.
    ''' </summary>
    Friend Async Function ConVersionAlDiaAsync(Of T)(accion As Func(Of Task(Of T))) As Task(Of T)
        Dim empresa As String = pedido?.empresa
        Dim numero As Integer = If(pedido?.numero, 0)
        Dim versionPantalla As String = pedido?.Model?.Version
        Dim alDia As Boolean = False
        If numero > 0 AndAlso Not String.IsNullOrWhiteSpace(versionPantalla) Then
            Dim antes As VersionPedidoModel = Await LeerVersionSinFallarAsync(empresa, numero)
            If antes IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(antes.Version) Then
                alDia = MismaVersion(antes.Version, versionPantalla)
                If Not alDia Then
                    MostrarPedidoCambiadoPorOtro(antes.Usuario, antes.Fecha, antes.HuellaContenido, antes.Pickings)
                End If
            End If
        End If
        EmpezarGuardadoPedido()
        Try
            Dim resultado As T = Await accion()
            If alDia AndAlso pedido?.Model IsNot Nothing AndAlso pedido.numero = numero AndAlso
                MismaVersion(pedido.Model.Version, versionPantalla) Then
                Dim momento As Date = Ahora.Invoke()
                Dim despues As VersionPedidoModel = Await LeerVersionSinFallarAsync(empresa, numero)
                If despues IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(despues.Version) Then
                    pedido.Model.Version = despues.Version
                    pedido.Model.UltimaModificacion = despues.Fecha ' Carlos 04/12/26: el último con nombre de esa versión
                    _versionConocidaDesde = momento ' Nesto#658
                    RecordarHuella(despues.HuellaContenido, despues.Pickings) ' Carlos 26/11/26
                End If
            End If
            Return resultado
        Finally
            TerminarGuardadoPedido()
        End Try
    End Function

    ''' <summary>Lo mismo para las acciones que no devuelven nada.</summary>
    Friend Async Function ConVersionAlDiaAsync(accion As Func(Of Task)) As Task
        Dim unused = Await ConVersionAlDiaAsync(Of Boolean)(
            Async Function()
                Await accion()
                Return True
            End Function)
    End Function

    Private Async Function LeerVersionSinFallarAsync(empresa As String, numero As Integer) As Task(Of VersionPedidoModel)
        Try
            Return Await servicio.LeerVersionPedido(empresa, numero)
        Catch
            Return Nothing
        End Try
    End Function

#Region "Nesto#658: «modificado por» sin sentido (pedido 931867, Carlos 30/11/26)"
    ' Un «Crear factura» que la API rechaza (p. ej. «Al completar el pedido» con líneas sin albarán) ya ha escrito en el pedido
    ' antes de que el procedimiento diga que no: visto bueno de las líneas y recálculo de importes (ServicioFacturas de la API).
    ' Eso cambia la versión sin cambiar quién ni cuándo, así que el siguiente Guardar daba el 409 atribuyéndoselo al último que
    ' tocó el pedido con nombre: Javier, tres días antes; después de un guardado propio, «usted mismo».
    ' - Tras un intento de facturar o albaranear que falla, se mira la versión: si solo ha cambiado lo que el usuario no edita
    '   (misma huella del contenido) y no hay nada sin guardar, se vuelve a leer el pedido sin decir nada.
    ' - Si aun así llega el 409 (o la banda) y quien sale ya estaba en la versión que tenía la pantalla, no se le atribuye.

    ''' <summary>El reloj de la pantalla (los tests lo fijan).</summary>
    Friend Property Ahora As Func(Of Date) = Function() Date.Now

    ''' <summary>Margen por la diferencia de hora entre este PC y el servidor y lo que tarda la respuesta.</summary>
    Friend Const SEGUNDOS_MARGEN_RELOJ As Integer = 30

    Private _versionConocidaDesde As Date?
    ''' <summary>
    ''' Desde cuándo la versión de la pantalla incluye todo lo guardado: la hora de ANTES de pedirla (al cargar, al guardar y al
    ''' refrescarla tras una acción). Nothing si no se sabe. Friend para los tests.
    ''' </summary>
    Friend Property VersionConocidaDesde As Date?
        Get
            Return _versionConocidaDesde
        End Get
        Set(value As Date?)
            _versionConocidaDesde = value
        End Set
    End Property

    ''' <summary>
    ''' El último guardado de esta pantalla que devolvió versión (de antes a después del PUT o el POST): lo que escribió ese
    ''' guardado, con su nombre y su hora, ya va en la versión que devolvió (la API la lee al final).
    ''' </summary>
    Private _guardadoPropioDesde As Date?
    Private _guardadoPropioHasta As Date?

    ''' <summary>Tras guardar: si la API ha devuelto otra versión, desde cuándo vale y el intervalo del guardado propio.</summary>
    Private Sub AnotarVersionTrasGuardar(versionAntes As String, inicioGuardado As Date)
        If pedido?.Model IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(pedido.Model.Version) AndAlso
            Not MismaVersion(versionAntes, pedido.Model.Version) Then
            _versionConocidaDesde = inicioGuardado
            _guardadoPropioDesde = inicioGuardado
            _guardadoPropioHasta = Ahora.Invoke()
        End If
    End Sub

    ''' <summary>Al poner en pantalla otro pedido, o el mismo releído: el guardado propio de antes ya no hace falta.</summary>
    Private Sub OlvidarGuardadoPropio()
        _guardadoPropioDesde = Nothing
        _guardadoPropioHasta = Nothing
    End Sub

    ''' <summary>
    ''' Si el último cambio con nombre que da la API ya estaba en la versión de la pantalla (es anterior, con margen, a cuando se
    ''' supo esa versión): entonces lo que ha cambiado después no lleva nombre y no se puede atribuir a nadie.
    ''' </summary>
    Friend Shared Function AutoriaAnteriorALaVersion(fecha As Date?, conocidaDesde As Date?) As Boolean
        Return fecha.HasValue AndAlso fecha.Value > Date.MinValue AndAlso conocidaDesde.HasValue AndAlso
            fecha.Value < conocidaDesde.Value.AddSeconds(-SEGUNDOS_MARGEN_RELOJ)
    End Function

    ''' <summary>
    ''' Si el último cambio con nombre es el propio guardado de esta pantalla (el mismo usuario, sin dominio, y su hora dentro del
    ''' guardado, con margen): ese cambio ya lo tiene, no es «usted mismo desde otra ventana».
    ''' </summary>
    Friend Shared Function EsElGuardadoPropio(usuario As String, fecha As Date?, usuarioPropio As String, desde As Date?, hasta As Date?) As Boolean
        If Not fecha.HasValue OrElse Not desde.HasValue OrElse Not hasta.HasValue OrElse
            String.IsNullOrWhiteSpace(usuario) OrElse String.IsNullOrWhiteSpace(usuarioPropio) Then
            Return False
        End If
        If Not String.Equals(SinDominio(usuario), SinDominio(usuarioPropio), StringComparison.OrdinalIgnoreCase) Then
            Return False
        End If
        Return fecha.Value >= desde.Value.AddSeconds(-SEGUNDOS_MARGEN_RELOJ) AndAlso fecha.Value <= hasta.Value.AddSeconds(SEGUNDOS_MARGEN_RELOJ)
    End Function

    ''' <summary>«NUEVAVISION\Carlos» → «Carlos» (como la API).</summary>
    Private Shared Function SinDominio(usuario As String) As String
        Dim limpio As String = If(usuario, String.Empty).Trim()
        Dim barra As Integer = limpio.LastIndexOf("\"c)
        Return If(barra >= 0, limpio.Substring(barra + 1).Trim(), limpio)
    End Function

    ''' <summary>Si quien da la API (usuario y hora) ya estaba en la versión que tiene la pantalla: entonces no se le atribuye.</summary>
    Friend Function AutoriaYaIncluida(usuario As String, fecha As Date?) As Boolean
        Return AutoriaYaEnLaVersion(fecha, pedido?.Model?.UltimaModificacion) OrElse
            AutoriaAnteriorALaVersion(fecha, _versionConocidaDesde) OrElse
            EsElGuardadoPropio(usuario, fecha, configuracion?.usuario, _guardadoPropioDesde, _guardadoPropioHasta)
    End Function

    ''' <summary>Margen al comparar dos horas del servidor (redondeos al viajar en JSON).</summary>
    Friend Const SEGUNDOS_MARGEN_AUTORIA As Integer = 1

    ''' <summary>
    ''' Carlos 04/12/26 («Carlos ha modificado este pedido» al volver de una reunión sin haber tocado nada): la versión cambia con
    ''' cualquier escritura (picking, procedimientos, jobs…), pero quién y cuándo solo con las que los ponen. La API da, con la versión,
    ''' el último cambio con nombre que ya incluye (<see cref="PedidoVentaDTO.UltimaModificacion"/>, hora del SERVIDOR: sin depender del
    ''' reloj de este PC). Si el que da ahora no es posterior, es el mismo que ya se tenía: no se atribuye a nadie.
    ''' </summary>
    Friend Shared Function AutoriaYaEnLaVersion(fecha As Date?, ultimaModificacionConocida As Date?) As Boolean
        Return fecha.HasValue AndAlso ultimaModificacionConocida.HasValue AndAlso
            fecha.Value <= ultimaModificacionConocida.Value.AddSeconds(SEGUNDOS_MARGEN_AUTORIA)
    End Function

    ''' <summary>Si es el usuario de esta sesión (sin dominio).</summary>
    Friend Shared Function EsUsuarioPropio(usuario As String, usuarioPropio As String) As Boolean
        Return Not String.IsNullOrWhiteSpace(usuario) AndAlso Not String.IsNullOrWhiteSpace(usuarioPropio) AndAlso
            String.Equals(SinDominio(usuario), SinDominio(usuarioPropio), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Carlos 04/12/26: al propio usuario nunca «Carlos ha modificado este pedido»: si el cambio con nombre es suyo y posterior a lo
    ''' que tiene la pantalla, es de otra ventana u otra acción suya.
    ''' </summary>
    Friend Shared Function TextoBandaUstedMismo(fecha As Date?, hoy As Date) As String
        Dim cuando As String = String.Empty
        If fecha.HasValue AndAlso fecha.Value > Date.MinValue Then
            cuando = If(fecha.Value.Date = hoy.Date,
                        $" a las {fecha.Value:HH\:mm}",
                        $" el {fecha.Value:dd\/MM\/yyyy} a las {fecha.Value:HH\:mm}")
        End If
        Return $"Usted mismo ha modificado este pedido{cuando} desde otra ventana o con otra acción. Recárguelo antes de guardar."
    End Function

    ''' <summary>
    ''' La banda sin atribuir el cambio: «Este pedido ha cambiado en el servidor, pero no consta quién: el último cambio con nombre ya
    ''' lo tenía usted. …». Con la misma huella, que no ha cambiado nada de lo que edita. Carlos 04/12/26: SIN el nombre del último
    ''' cambio con nombre (antes «(Javier, el 27/11/2026 a las 12:56)»): un nombre en la banda se lee como «ha sido él».
    ''' </summary>
    Friend Shared Function TextoBandaSinAutor(usuario As String, fecha As Date?, hoy As Date, contenidoIgual As Boolean) As String
        Dim texto As String = "Este pedido ha cambiado en el servidor, pero no consta quién"
        If Not String.IsNullOrWhiteSpace(usuario) AndAlso fecha.HasValue Then
            texto &= ": el último cambio con nombre ya lo tenía usted"
        End If
        texto &= ". Puede ser un proceso automático, como un intento de facturar que no ha salido."
        If contenidoIgual Then
            texto &= " No ha cambiado nada de lo que usted edita (cabecera, líneas, prepagos ni efectos)."
        End If
        Return texto & " Recárguelo antes de guardar."
    End Function

    ''' <summary>
    ''' El texto de la banda: si quien da la API ya estaba en la versión de la pantalla, sin atribuírselo (salvo que lo que haya
    ''' cambiado sea el picking, que se cuenta como siempre pero sin nombre: «Almacén ha sacado…»); si no, el de siempre.
    ''' </summary>
    Friend Shared Function TextoBandaConAutoria(huellaPropia As String, pickingsPropios As IEnumerable(Of Integer), usuario As String, fecha As Date?,
                                                huellaNueva As String, pickingsNuevos As IEnumerable(Of Integer), motivo As String, hoy As Date,
                                                autoriaYaIncluida As Boolean) As String
        If Not autoriaYaIncluida Then
            Return TextoBandaSegunCambio(huellaPropia, pickingsPropios, usuario, fecha, huellaNueva, pickingsNuevos, motivo, hoy)
        End If
        Dim contenidoIgual As Boolean = EsCambioSoloDePicking(huellaPropia, huellaNueva)
        If contenidoIgual AndAlso HayCambioDePicking(pickingsPropios, pickingsNuevos, motivo) Then
            Return TextoBandaSegunCambio(huellaPropia, pickingsPropios, Nothing, Nothing, huellaNueva, pickingsNuevos, motivo, hoy)
        End If
        Return TextoBandaSinAutor(usuario, fecha, hoy, contenidoIgual)
    End Function

    ''' <summary>
    ''' Tras un «Crear albarán», «Crear factura» o «Crear albarán y factura» que no ha salido: la API puede haber escrito en el
    ''' pedido igualmente. Si la versión ya no es la de la pantalla y lo que edita el usuario sigue igual (misma huella) y no hay
    ''' nada sin guardar, se vuelve a leer el pedido sin más; si no, la banda. Nunca lanza.
    ''' </summary>
    Friend Async Function PonerseAlDiaTrasFalloAlFacturarAsync() As Task
        Try
            If pedido?.Model Is Nothing OrElse pedido.numero <= 0 OrElse String.IsNullOrWhiteSpace(pedido.Model.Version) OrElse PedidoCambiadoPorOtro Then
                Return
            End If
            Dim empresa As String = pedido.empresa
            Dim numero As Integer = pedido.numero
            Dim actual As VersionPedidoModel = Await LeerVersionSinFallarAsync(empresa, numero)
            If actual Is Nothing OrElse String.IsNullOrWhiteSpace(actual.Version) OrElse pedido?.Model Is Nothing OrElse
                pedido.numero <> numero OrElse MismaVersion(actual.Version, pedido.Model.Version) Then
                Return
            End If
            If EsCambioSoloDePicking(_huellaContenido, actual.HuellaContenido) AndAlso Not TieneCambiosSinGuardar Then
                Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresa, .numero = numero})
            Else
                MostrarPedidoCambiadoPorOtro(actual.Usuario, actual.Fecha, actual.HuellaContenido, actual.Pickings)
            End If
        Catch
            ' Es una ayuda: si falla, el 409 del servidor lo para al guardar
        End Try
    End Function
#End Region

    Private Shared Function MismaVersion(a As String, b As String) As Boolean
        Return String.Equals(If(a, String.Empty).Trim(), If(b, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
    End Function
End Class

Imports CommunityToolkit.Mvvm.Input
Imports Nesto.Modulos.Rapports.RapportsModel.SeguimientoClienteDTO
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports CommunityToolkit.Mvvm.Messaging
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Models
Imports ControlesUsuario.Dialogs

Public Class RapportViewModel
    Inherits ObservableObject
    Implements IReceptorNavegacionPestanaNueva

    Public Property configuracion As IConfiguracion
    Private Const empresaPorDefecto As String = "1"
    Private ReadOnly servicio As IRapportService
    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly _messenger As IMessenger

    ' Nesto#557 (Sancho, comentario 325 de la 761): la cinta «Puede ofrecer» (Nesto#544) ya no está en la ficha del rapport:
    ' cuando se crea el rapport la conversación con el cliente ya ha terminado. Vive en ListaRapportsViewModel, al cargar los
    ' rapports del cliente, que es lo que se mira antes o durante la conversación.
    Public Sub New(configuracion As IConfiguracion, servicio As IRapportService, dialogService As IServicioDialogos, messenger As IMessenger)
        Me.configuracion = configuracion
        Me.servicio = servicio
        Me.dialogService = dialogService
        _messenger = messenger

        listaTiposRapports = servicio.CargarListaTipos()

        listaTiposCentros = New List(Of idDescripcionTipoCentro)
        listaTiposCentros.Add(New idDescripcionTipoCentro With {
                              .id = TiposCentro.NoSeSabe,
                              .descripcion = "No se sabe"})
        listaTiposCentros.Add(New idDescripcionTipoCentro With {
                              .id = TiposCentro.SoloEstetica,
                              .descripcion = "Sólo Estética"})
        listaTiposCentros.Add(New idDescripcionTipoCentro With {
                              .id = TiposCentro.SoloPeluqueria,
                              .descripcion = "Sólo Peluquería"})
        listaTiposCentros.Add(New idDescripcionTipoCentro With {
                              .id = TiposCentro.EsteticaYPeluqueria,
                              .descripcion = "Estética y Peluquería"})

        listaEstadosRapport = servicio.CargarListaEstados()

        ' Nesto#469: las opciones de la combo de empleados (el valor es el que guarda la API).
        listaEmpleados = New List(Of idByteDescripcion) From {
            New idByteDescripcion(0, "Sin empleados"),
            New idByteDescripcion(1, "1"),
            New idByteDescripcion(2, "2"),
            New idByteDescripcion(3, "3"),
            New idByteDescripcion(4, "4"),
            New idByteDescripcion(5, "5 o más")
        }

        cmdCrearCita = New RelayCommand(AddressOf OnCrearCita, AddressOf CanCrearCita)
        cmdGuardarCambios = New RelayCommand(Of Object)(AddressOf OnGuardarCambios, AddressOf CanGuardarCambios)
        QuitarResultadoCommand = New RelayCommand(Sub()
                                                      If rapport IsNot Nothing Then
                                                          rapport.Resultado = Nothing
                                                      End If
                                                  End Sub)

    End Sub

#Region "Nesto#558: resultado del rapport y próximo contacto"

    ''' <summary>
    ''' Nesto#558 (NestoAPI#716): los chips de resultado, en el orden del catálogo de la API (un solo sitio:
    ''' Nesto.Infrastructure.Shared.ResultadoRapport). El elegido va en rapport.Resultado; sin marcar, Nothing.
    ''' </summary>
    Public ReadOnly Property ResultadosRapport As IReadOnlyList(Of OpcionCatalogo)
        Get
            Return ResultadoRapport.Opciones
        End Get
    End Property

    ''' <summary>Desmarca el chip de resultado (Supr/Retroceso sobre los chips, o el botón «×»).</summary>
    Public ReadOnly Property QuitarResultadoCommand As RelayCommand

    ' Evita el ping-pong entre el chip «Pedido» y el check «Pedido» mientras uno actualiza al otro.
    Private _sincronizandoPedido As Boolean

    ''' <summary>
    ''' El chip «Pedido» y el check «Pedido» de siempre dicen lo mismo: marcar el chip marca el check; marcar el check sin
    ''' resultado elegido pone el chip; desmarcar el check quita el chip si era «Pedido». Cambiar el chip a otro resultado
    ''' no toca el check (el vendedor puede haber hecho pedido y aun así apuntar otra cosa).
    ''' </summary>
    Private Sub SincronizarPedidoConResultado(propiedad As String)
        If _sincronizandoPedido OrElse rapport Is Nothing Then
            Return
        End If
        _sincronizandoPedido = True
        Try
            If propiedad = NameOf(SeguimientoClienteDTO.Resultado) Then
                If rapport.Resultado = ResultadoRapport.PEDIDO AndAlso Not rapport.Pedido Then
                    rapport.Pedido = True
                End If
            ElseIf propiedad = NameOf(SeguimientoClienteDTO.Pedido) Then
                If rapport.Pedido AndAlso String.IsNullOrEmpty(rapport.Resultado) Then
                    rapport.Resultado = ResultadoRapport.PEDIDO
                ElseIf Not rapport.Pedido AndAlso rapport.Resultado = ResultadoRapport.PEDIDO Then
                    rapport.Resultado = Nothing
                End If
            End If
        Finally
            _sincronizandoPedido = False
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#558 (NestoAPI#716, 2.2): con «Quitar de mi listado» marcado, antes de guardar se pregunta por qué se deja de
    ''' visitar (motivo del catálogo y comentario, los dos opcionales). Nothing = no se manda nada y la API anota
    ''' «DejarDeVisitar» ella sola. Nunca impide guardar.
    ''' </summary>
    Public Function PedirMotivoDejarDeVisitar() As MotivoCambioEstado
        If Not QuitarDeMiListado OrElse rapport Is Nothing Then
            Return Nothing
        End If
        Return PeticionMotivoCambioEstado.Pedir(dialogService, "Dejar de visitar",
            $"Va a quitar al cliente {rapport.Cliente?.Trim()} de su listado. Si lo sabe, indique el motivo; puede dejarlo en blanco.")
    End Function

    Public Const TITULO_OTROS_CONTACTOS As String = "Quitar de mi listado"

    ''' <summary>
    ''' Sugerencia 752 (Alberto Sancho; caso del 39617, Carlos 14/12/26): con «Quitar de mi listado» marcado, si el vendedor lleva más
    ''' contactos del mismo cliente, se le enseñan y se le pregunta si quiere quitarlos también («No» por defecto). Nunca se quitan solos.
    ''' Devuelve los contactos a quitar además del del rapport; Nothing si no hay más, dice que no o la consulta falla (se quita solo el
    ''' del rapport, como siempre). Nunca impide guardar.
    ''' </summary>
    Public Async Function PreguntarOtrosContactosAsync() As Task(Of List(Of String))
        If Not QuitarDeMiListado OrElse rapport Is Nothing Then
            Return Nothing
        End If
        Dim otros As List(Of OtroContactoDejarDeVisitar)
        Try
            otros = Await servicio.LeerOtrosContactosDejarDeVisitar(rapport)
        Catch ex As Exception
            Return Nothing
        End Try
        If otros Is Nothing OrElse otros.Count = 0 Then
            Return Nothing
        End If
        If Not dialogService.ShowConfirmationAnswer(TITULO_OTROS_CONTACTOS, TextoPreguntaOtrosContactos(rapport, otros), porDefectoNo:=True) Then
            Return Nothing
        End If
        Return otros.Select(Function(o) o.Contacto?.Trim()).Where(Function(c) Not String.IsNullOrEmpty(c)).ToList()
    End Function

    Public Shared Function TextoPreguntaOtrosContactos(rapport As SeguimientoClienteDTO, otros As IEnumerable(Of OtroContactoDejarDeVisitar)) As String
        Dim lista As String = String.Join(vbCrLf, otros.Select(Function(o) "  • " & o.Descripcion))
        Dim varios As Boolean = otros.Count() > 1
        Return $"Usted lleva también {If(varios, "estos contactos", "este contacto")} del cliente {rapport.Cliente?.Trim()}:" & vbCrLf & vbCrLf &
            lista & vbCrLf & vbCrLf &
            $"¿Quiere quitar{If(varios, "los", "lo")} también de su listado?" & vbCrLf &
            $"Si responde «No», solo se quita el contacto {rapport.Contacto?.Trim()} del rapport."
    End Function

    ''' <summary>
    ''' Carlos 28/12/26: el rapport dice «pasar a nulo» y la ficha tiene deuda (o productos sin servir). La misma pregunta que en la ficha
    ''' comercial (<see cref="AnulacionCuandoNoDeba"/>): con «Sí» se pide que se anule sola cuando no la tenga y se desmarca «Quitar de mi
    ''' listado»; con «No» sigue marcado, por si cambia el rapport. Devuelve lo que se dice al terminar. Si pedirla falla, lanza.
    ''' La petición es de UN contacto (el que la API iba a anular) y con otros contactos la API no ha quitado ninguno: se dice.
    ''' </summary>
    Private Async Function OfrecerAnulacionCuandoNoDebaAsync(noAnulable As ClienteNoAnulableException, motivo As MotivoCambioEstado, otrosContactos As List(Of String)) As Task(Of String)
        If Not dialogService.ShowConfirmationAnswer(AnulacionCuandoNoDeba.TITULO, AnulacionCuandoNoDeba.TextoPregunta(noAnulable.Message)) Then
            Return $"El cliente {rapport.Cliente?.Trim()} no se ha quitado de su listado: {noAnulable.Message}"
        End If
        Dim contacto As String = If(noAnulable.Contacto, rapport.Contacto?.Trim())
        Dim respuesta As RespuestaAnulacionPendiente
        Try
            respuesta = Await servicio.PedirAnulacionCuandoNoDeba(rapport, contacto, motivo?.Motivo, motivo?.Comentario)
        Catch ex As Exception
            Throw New Exception($"El rapport se ha guardado, pero no se ha podido pedir que el cliente {rapport.Cliente?.Trim()} se anule cuando deje de tener deuda: {ex.Message}", ex)
        End Try
        QuitarDeMiListado = False
        Dim texto As String = If(respuesta?.Mensaje, AnulacionCuandoNoDeba.MENSAJE_PEDIDA)
        If otrosContactos IsNot Nothing AndAlso otrosContactos.Count > 0 Then
            texto &= $" Solo se ha pedido para el contacto {contacto}: los demás siguen en su listado."
        End If
        Return texto
    End Function

#End Region

#Region "Sugerencia 1610: el contacto de trabajo"

    Public Const TITULO_CONTACTO_DE_TRABAJO As String = "Contacto del rapport"

    ' True si en este guardado ya se ha preguntado por el contacto (no se vuelve a preguntar por el estado 7)
    Private _contactoDeTrabajoPreguntado As Boolean

    ''' <summary>
    ''' Sugerencia 1610 (jefe de ventas; decisión de Carlos 04/12/26): solo en un rapport NUEVO, antes de guardar, la API dice si el
    ''' contacto desde el que se ha empezado es el «de trabajo» del vendedor (calle: estado 0; teléfono: estado 9). Un solo contacto de
    ''' trabajo → se propone, pudiendo quedarse en el actual; varios → se elige; ninguno → se avisa y se pregunta si se guarda en el actual;
    ''' ya lo es, o el usuario no es vendedor → nada. Devuelve False si no se debe guardar (canceló: no se pierde lo escrito). Si la API
    ''' falla o tarda, True y se guarda como siempre.
    ''' </summary>
    Public Async Function ElegirContactoDeTrabajoAsync() As Task(Of Boolean)
        _contactoDeTrabajoPreguntado = False
        If rapport Is Nothing OrElse rapport.Id <> 0 Then
            Return True
        End If
        Dim respuesta As ContactoDeTrabajoRespuesta
        Try
            respuesta = Await servicio.LeerContactoDeTrabajo(rapport)
        Catch ex As Exception
            Return True
        End Try
        If respuesta Is Nothing OrElse String.IsNullOrWhiteSpace(respuesta.Accion) OrElse respuesta.Accion = ContactoDeTrabajoRespuesta.NADA Then
            Return True
        End If
        Dim actual As String = rapport.Contacto?.Trim()
        Dim contactos As List(Of ContactoDeTrabajo) = If(respuesta.Contactos, New List(Of ContactoDeTrabajo))

        Select Case respuesta.Accion
            Case ContactoDeTrabajoRespuesta.PROPONER
                Dim propuesto As ContactoDeTrabajo = contactos.FirstOrDefault()
                If propuesto Is Nothing Then
                    Return True
                End If
                _contactoDeTrabajoPreguntado = True
                If dialogService.ShowConfirmationAnswer(TITULO_CONTACTO_DE_TRABAJO, TextoProponerContactoDeTrabajo(respuesta, actual)) Then
                    CambiarAlContactoDeTrabajo(propuesto)
                    Return True
                End If
                Return dialogService.ShowConfirmationAnswer(TITULO_CONTACTO_DE_TRABAJO, TextoQuedarseEnElActual(actual), porDefectoNo:=True)

            Case ContactoDeTrabajoRespuesta.ELEGIR
                If contactos.Count = 0 Then
                    Return True
                End If
                _contactoDeTrabajoPreguntado = True
                Dim elegido As String = dialogService.GetText(TITULO_CONTACTO_DE_TRABAJO, TextoElegirContactoDeTrabajo(respuesta, actual), contactos(0).Contacto?.Trim())?.Trim()
                If String.IsNullOrEmpty(elegido) Then
                    Return False ' canceló: no se guarda
                End If
                If String.Equals(elegido, actual, StringComparison.OrdinalIgnoreCase) Then
                    Return True
                End If
                Dim contacto As ContactoDeTrabajo = contactos.FirstOrDefault(Function(c) String.Equals(c.Contacto?.Trim(), elegido, StringComparison.OrdinalIgnoreCase))
                If contacto Is Nothing Then
                    dialogService.ShowError($"El contacto {elegido} no es ninguno de los propuestos. No se ha guardado el rapport: vuelva a pulsar «Guardar» y elija uno de la lista.")
                    Return False
                End If
                CambiarAlContactoDeTrabajo(contacto)
                Return True

            Case ContactoDeTrabajoRespuesta.AVISAR
                _contactoDeTrabajoPreguntado = True
                Return dialogService.ShowConfirmationAnswer(TITULO_CONTACTO_DE_TRABAJO,
                    respuesta.Mensaje & vbCrLf & "Si responde «No», no se guarda el rapport y puede seguir editándolo.")

            Case Else
                Return True ' una acción que este Nesto no conoce: como siempre
        End Select
    End Function

    ''' <summary>
    ''' El rapport pasa al contacto elegido. El vendedor de estética es el de ese contacto (para «Quitar de mi listado»); el de peluquería
    ''' se vacía: no se sabe hasta que el selector relea la ficha, y vacío no toca peluquería.
    ''' </summary>
    Private Sub CambiarAlContactoDeTrabajo(contacto As ContactoDeTrabajo)
        rapport.Contacto = contacto.Contacto?.Trim()
        VendedorEstetica = contacto.Vendedor?.Trim()
        VendedorPeluqueria = String.Empty
    End Sub

    Public Shared Function TextoProponerContactoDeTrabajo(respuesta As ContactoDeTrabajoRespuesta, actual As String) As String
        Return respuesta.Mensaje & vbCrLf & vbCrLf &
            $"Si responde «No», podrá dejarlo en el contacto {actual}, desde el que ha empezado."
    End Function

    Public Shared Function TextoQuedarseEnElActual(actual As String) As String
        Return $"¿Quiere registrar el rapport en el contacto {actual}, desde el que ha empezado?" & vbCrLf &
            "Si responde «No», no se guarda el rapport y puede seguir editándolo."
    End Function

    Public Shared Function TextoElegirContactoDeTrabajo(respuesta As ContactoDeTrabajoRespuesta, actual As String) As String
        Dim lista As String = String.Join(vbCrLf, If(respuesta.Contactos, New List(Of ContactoDeTrabajo)).Select(Function(c) "  • " & c.Descripcion))
        Return respuesta.Mensaje & vbCrLf & vbCrLf & lista & vbCrLf & vbCrLf &
            $"Escriba el número del contacto (o {actual} para dejarlo donde está). Si cancela, no se guarda el rapport y puede seguir editándolo."
    End Function

#End Region

#Region "Propiedades de Nesto"
    Private _clienteCompleto As Object
    Public Property ClienteCompleto As Object
        Get
            Return _clienteCompleto
        End Get
        Set(value As Object)
            SetProperty(_clienteCompleto, value)
            VendedorEstetica = _clienteCompleto?.vendedor?.Trim()
            If _clienteCompleto?.VendedoresGrupoProducto IsNot Nothing AndAlso _clienteCompleto?.VendedoresGrupoProducto?.Count > 0 Then
                VendedorPeluqueria = _clienteCompleto?.VendedoresGrupoProducto(0)?.Vendedor?.Trim()
            Else
                VendedorPeluqueria = String.Empty
            End If
            OnPropertyChanged(NameOf(EstaVisibleTipoCentro))
            PrerrellenarEmpleados()
            OnPropertyChanged(NameOf(EstaVisibleEmpleados))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#469: la combo de empleados solo se enseña cuando la API lo pide (hoy, clientes de la
    ''' Comunidad de Madrid). La regla no está aquí: está en NestoAPI (PoliticaEmpleadosCliente).
    ''' </summary>
    Public ReadOnly Property EstaVisibleEmpleados As Boolean
        Get
            Try
                Return _clienteCompleto IsNot Nothing AndAlso CBool(_clienteCompleto.preguntarEmpleados)
            Catch ex As Exception
                ' Un cliente que venga de un modelo sin la propiedad (código viejo): no se pregunta.
                Return False
            End Try
        End Get
    End Property

    Private _listaEmpleados As List(Of idByteDescripcion)
    Public Property listaEmpleados As List(Of idByteDescripcion)
        Get
            Return _listaEmpleados
        End Get
        Set(value As List(Of idByteDescripcion))
            SetProperty(_listaEmpleados, value)
        End Set
    End Property

    ''' <summary>
    ''' Si la ficha ya tiene el dato, la combo sale rellena y el vendedor solo la cambia si algo ha
    ''' cambiado. Solo se rellena si el rapport no trae ya un valor (un rapport que se está editando
    ''' conserva lo que puso el vendedor).
    ''' </summary>
    Private Sub PrerrellenarEmpleados()
        If rapport Is Nothing OrElse rapport.Empleados.HasValue OrElse _clienteCompleto Is Nothing Then
            Return
        End If
        Try
            Dim deLaFicha As Object = _clienteCompleto.empleados
            If deLaFicha IsNot Nothing Then
                rapport.Empleados = CByte(deLaFicha)
            End If
        Catch ex As Exception
            ' Modelo sin la propiedad: se deja vacía.
        End Try
    End Sub

    Public ReadOnly Property EstaVisibleTipoCentro As Boolean
        Get
            Return rapport IsNot Nothing AndAlso rapport.Id = 0 AndAlso VendedorEstetica = VendedorPeluqueria AndAlso VendedorEstetica = VendedorUsuario
        End Get
    End Property

    Private _fechaAviso As DateTime = DateTime.Now.AddDays(1)
    Public Property fechaAviso As DateTime
        Get
            Return _fechaAviso
        End Get
        Set(value As DateTime)
            SetProperty(_fechaAviso, value)
        End Set
    End Property

    Private _listaEstadosRapport As List(Of idShortDescripcion)
    Public Property listaEstadosRapport As List(Of idShortDescripcion)
        Get
            Return _listaEstadosRapport
        End Get
        Set(value As List(Of idShortDescripcion))
            SetProperty(_listaEstadosRapport, value)
        End Set
    End Property

    Private _listaTiposCentros As List(Of idDescripcionTipoCentro)
    Public Property listaTiposCentros As List(Of idDescripcionTipoCentro)
        Get
            Return _listaTiposCentros
        End Get
        Set(value As List(Of idDescripcionTipoCentro))
            SetProperty(_listaTiposCentros, value)
        End Set
    End Property

    Private _listaTiposRapports As List(Of idDescripcion)
    Public Property listaTiposRapports As List(Of idDescripcion)
        Get
            Return _listaTiposRapports
        End Get
        Set(value As List(Of idDescripcion))
            SetProperty(_listaTiposRapports, value)
        End Set
    End Property

    Private _quitarDeMiListado As Boolean
    Public Property QuitarDeMiListado As Boolean
        Get
            Return _quitarDeMiListado
        End Get
        Set(value As Boolean)
            SetProperty(_quitarDeMiListado, value)
        End Set
    End Property

    Private _rapport As SeguimientoClienteDTO
    Public Property rapport As SeguimientoClienteDTO
        Get
            Return _rapport
        End Get
        Set(value As SeguimientoClienteDTO)
            Dim anterior As SeguimientoClienteDTO = _rapport
            If SetProperty(_rapport, value) Then
                _clienteContactoGuardado = ClaveClienteContacto(value)
                ' Nesto#558: el chip «Pedido» y el check «Pedido» van a la par (Rapport_PropertyChanged). Evento débil: el
                ' rapport sigue en la lista cuando se elige otro y no debe retener esta vista.
                If anterior IsNot Nothing Then
                    System.ComponentModel.PropertyChangedEventManager.RemoveHandler(anterior, AddressOf Rapport_PropertyChanged, String.Empty)
                End If
                If value IsNot Nothing Then
                    System.ComponentModel.PropertyChangedEventManager.AddHandler(value, AddressOf Rapport_PropertyChanged, String.Empty)
                End If
            End If
            cmdCrearCita.NotifyCanExecuteChanged()
            cmdGuardarCambios.NotifyCanExecuteChanged()
            PrerrellenarEmpleados()
            OnPropertyChanged(NameOf(EstaVisibleEmpleados))
        End Set
    End Property

    Private _sePuedeCrearRapport As Boolean = True
    Public Property SePuedeCrearRapport As Boolean
        Get
            Return _sePuedeCrearRapport
        End Get
        Set(value As Boolean)
            SetProperty(_sePuedeCrearRapport, value)
        End Set
    End Property

    Private _vendedorEstetica As String
    Public Property VendedorEstetica As String
        Get
            Return _vendedorEstetica
        End Get
        Set(value As String)
            SetProperty(_vendedorEstetica, value)
        End Set
    End Property

    Private _vendedorPeluqueria As String
    Public Property VendedorPeluqueria As String
        Get
            Return _vendedorPeluqueria
        End Get
        Set(value As String)
            SetProperty(_vendedorPeluqueria, value)
        End Set
    End Property


    Private _vendedorUsuario As String
    Public Property VendedorUsuario As String
        Get
            Return _vendedorUsuario
        End Get
        Set(value As String)
            SetProperty(_vendedorUsuario, value)
        End Set
    End Property

#End Region


#Region "Comandos"
    Private _cmdCrearCita As RelayCommand
    Public Property cmdCrearCita As RelayCommand
        Get
            Return _cmdCrearCita
        End Get
        Private Set(value As RelayCommand)
            SetProperty(_cmdCrearCita, value)
        End Set
    End Property
    Private Function CanCrearCita() As Boolean
        Return Not IsNothing(rapport)
    End Function
    Private Async Sub OnCrearCita()
        Dim p As New ParametrosDialogo
        Dim continuar As Boolean = False
        p.Add("message", "Se va a crear la tarea. ¿Desea continuar?")
        dialogService.ShowDialog("ConfirmationDialog", p, Sub(r)
                                                              If r.Result = ResultadoBoton.OK Then
                                                                  continuar = True
                                                              End If
                                                          End Sub)
        If Not continuar Then
            Return
        End If

        SePuedeCrearRapport = False
        Try
            Await servicio.CrearCita(rapport, fechaAviso)
            SePuedeCrearRapport = True
            dialogService.ShowNotification("Cita", "Se ha creado la cita correctamente")
        Catch ex As Exception
            dialogService.ShowError(ex.Message)
            SePuedeCrearRapport = True
        End Try
    End Sub


    Private _cmdGuardarCambios As RelayCommand(Of Object)
    Public Property cmdGuardarCambios As RelayCommand(Of Object)
        Get
            Return _cmdGuardarCambios
        End Get
        Private Set(value As RelayCommand(Of Object))
            SetProperty(_cmdGuardarCambios, value)
        End Set
    End Property
    ' NestoAPI#294: guard de reentrada. Con el guardado en vuelo (servidor lento) el botón seguía
    ' activo y cada clic extra disparaba otro POST: dos peticiones concurrentes pasaban ambas el
    ' check del servidor y se creaban rapports duplicados. Mismo patrón que SePuedeCrearRapport.
    Private _guardandoRapport As Boolean = False
    Private Function CanGuardarCambios(arg As Object) As Boolean
        Return Not _guardandoRapport AndAlso String.IsNullOrEmpty(MotivoSoloLectura) AndAlso Not IsNothing(rapport) AndAlso (rapport.Usuario.ToLower = configuracion.usuario.ToLower OrElse configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION))
    End Function
    ''' <summary>
    ''' Nesto#469 (NestoAPI#464, Carlos 16/09/26): desde el deploy nadie rellenaba los empleados (368
    ''' rapports de Madrid, ninguno con el dato): la combo está, pero el vendedor no se fija. Si se le
    ''' pregunta (EstaVisibleEmpleados) y la deja vacía, se le dice y tiene que confirmar que no lo
    ''' rellena porque no lo sabe; si no confirma, no se guarda y vuelve al formulario. Con valor
    ''' (incluido «Sin empleados» = 0) o sin combo, no se pregunta. Devuelve True si se puede guardar.
    ''' </summary>
    Public Function ConfirmarEmpleadosSinRellenar() As Boolean
        If rapport Is Nothing OrElse Not EstaVisibleEmpleados OrElse rapport.Empleados.HasValue Then
            Return True
        End If
        Dim continuar As Boolean = False
        Dim p As New ParametrosDialogo From {
            {"message", "No has indicado los empleados del centro." & vbCrLf & "¿Confirmas que no lo rellenas porque no lo sabes?"}
        }
        dialogService.ShowDialog("ConfirmationDialog", p, Sub(r)
                                                              If r.Result = ResultadoBoton.OK Then
                                                                  continuar = True
                                                              End If
                                                          End Sub)
        Return continuar
    End Function

    ' Nesto#548 (sugerencia 736): cliente|contacto con que llegó el rapport ya guardado (Id <> 0). Nothing en uno nuevo.
    Private _clienteContactoGuardado As String

    Private Shared Function ClaveClienteContacto(r As SeguimientoClienteDTO) As String
        If r Is Nothing OrElse r.Id = 0 Then
            Return Nothing
        End If
        Return $"{r.Cliente?.Trim()}|{r.Contacto?.Trim()}"
    End Function

    ''' <summary>
    ''' Nesto#548 (sugerencia 736): muchos vendedores registran el seguimiento en un contacto equivocado del cliente. Si el
    ''' contacto elegido está en estado 7 (Constantes.Clientes.ESTADO_NO_VISITABLE), se pregunta antes de guardar, con «No»
    ''' por defecto. Solo en un rapport nuevo o cuando se le cambia el cliente o el contacto; los ya guardados no se
    ''' preguntan otra vez. El estado sale de ClienteCompleto (el contacto que tiene el selector), siempre que sea el del
    ''' rapport. Devuelve True si se puede guardar.
    ''' </summary>
    Public Function ConfirmarContactoNoVisitable() As Boolean
        If rapport Is Nothing Then
            Return True
        End If
        If rapport.Id <> 0 AndAlso ClaveClienteContacto(rapport) = _clienteContactoGuardado Then
            Return True
        End If
        If EstadoContactoDelRapport() <> Constantes.Clientes.ESTADO_NO_VISITABLE Then
            Return True
        End If
        Return dialogService.ShowConfirmationAnswer("Contacto en estado 7",
            "Este contacto está en estado 7. ¿Seguro que quiere registrar aquí el seguimiento?", porDefectoNo:=True)
    End Function

    ''' <summary>El estado del contacto del rapport según ClienteCompleto; Nothing si no es ese contacto o no se sabe.</summary>
    Private Function EstadoContactoDelRapport() As Integer?
        If _clienteCompleto Is Nothing Then
            Return Nothing
        End If
        Try
            Dim cliente As String = CStr(_clienteCompleto.cliente)?.Trim()
            Dim contacto As String = CStr(_clienteCompleto.contacto)?.Trim()
            If Not String.Equals(cliente, rapport.Cliente?.Trim(), StringComparison.OrdinalIgnoreCase) OrElse
                Not String.Equals(contacto, rapport.Contacto?.Trim(), StringComparison.OrdinalIgnoreCase) Then
                Return Nothing
            End If
            Return CInt(_clienteCompleto.estado)
        Catch ex As Exception
            Return Nothing ' un cliente de un modelo sin esas propiedades: no se pregunta
        End Try
    End Function

    Private Async Sub OnGuardarCambios(arg As Object)
        If _guardandoRapport Then
            Return
        End If
        ' Sugerencia 1610: en un rapport nuevo, el contacto de trabajo (consulta a la API: mientras, el botón se queda apagado)
        _guardandoRapport = True
        cmdGuardarCambios.NotifyCanExecuteChanged()
        Dim sigue As Boolean
        Try
            sigue = Await ElegirContactoDeTrabajoAsync()
        Finally
            _guardandoRapport = False
            cmdGuardarCambios.NotifyCanExecuteChanged()
        End Try
        If Not sigue Then
            Return
        End If
        ' Si ya se le ha preguntado por el contacto, no se le vuelve a preguntar por el estado 7 (Nesto#548)
        If Not _contactoDeTrabajoPreguntado AndAlso Not ConfirmarContactoNoVisitable() Then
            Return
        End If
        If Not ConfirmarEmpleadosSinRellenar() Then
            Return
        End If
        If Not EstaVisibleTipoCentro Then
            rapport.TipoCentro = TiposCentro.NoSeSabe
        End If
        _guardandoRapport = True
        cmdGuardarCambios.NotifyCanExecuteChanged()
        Dim texto As String
        Try
            texto = Await servicio.crearRapport(rapport)
            If rapport.Estado = Constantes.Rapports.Estados.GESTION_ADMINISTRATIVA Then
                texto += vbCrLf + Await servicio.CrearTareaPlanner(rapport)
            End If
            If QuitarDeMiListado Then
                ' Nesto#558: el motivo se pregunta después de guardar el rapport (si falla el rapport, no se molesta)
                Dim motivo As MotivoCambioEstado = PedirMotivoDejarDeVisitar()
                ' Sugerencia 752: si lleva más contactos de la ficha, se le pregunta; sin más contactos (o si falla), como siempre.
                Dim otrosContactos As List(Of String) = Await PreguntarOtrosContactosAsync()
                Dim noAnulable As ClienteNoAnulableException = Nothing
                Try
                    If otrosContactos Is Nothing OrElse otrosContactos.Count = 0 Then
                        Await servicio.QuitarDeMiListado(rapport, VendedorEstetica, VendedorPeluqueria, motivo?.Motivo, motivo?.Comentario)
                    Else
                        Await servicio.QuitarDeMiListadoConOtrosContactos(rapport, VendedorEstetica, VendedorPeluqueria, motivo?.Motivo, motivo?.Comentario, otrosContactos)
                    End If
                Catch ex As ClienteNoAnulableException
                    noAnulable = ex
                End Try
                If noAnulable Is Nothing Then
                    QuitarDeMiListado = False
                Else
                    ' Carlos 28/12/26: «pasar a nulo» con deuda: el rapport ya está guardado y la ficha, sin tocar
                    texto += vbCrLf + Await OfrecerAnulacionCuandoNoDebaAsync(noAnulable, motivo, otrosContactos)
                End If
            End If
            _clienteContactoGuardado = ClaveClienteContacto(rapport)
            _messenger.Send(New RapportGuardadoMensaje(0))
            dialogService.ShowNotification("Rapport", texto)
        Catch ex As Exception
            ' Nesto#206: la lista ya lo tenía como fila; que sepa que no se ha guardado.
            _messenger.Send(New RapportNoGuardadoMensaje(rapport))
            dialogService.ShowError(ex.Message)
        Finally
            _guardandoRapport = False
            cmdGuardarCambios.NotifyCanExecuteChanged()
        End Try
    End Sub
#End Region


    ' Nesto#490 (4C.4): cada navegación abre una vista de rapport nueva (antes IsNavigationTarget = False). Misma
    ' clave que con Prism; GetValue(Of Object) devuelve Nothing si no viene, como su indexador.
    ''' <summary>NestoAPI#876 (27/11/26): con este parámetro (el motivo), el rapport es de otra ficha equivalente y no se guarda desde aquí.</summary>
    Public Const PARAMETRO_SOLO_LECTURA As String = "soloLecturaParameter"

    Private _motivoSoloLectura As String
    ''' <summary>NestoAPI#876: por qué este rapport no se puede guardar desde aquí (es de otra ficha equivalente); Nothing si se puede.</summary>
    Public Property MotivoSoloLectura As String
        Get
            Return _motivoSoloLectura
        End Get
        Private Set(value As String)
            SetProperty(_motivoSoloLectura, value)
            OnPropertyChanged(NameOf(EsSoloLectura))
            cmdGuardarCambios?.NotifyCanExecuteChanged()
        End Set
    End Property

    Public ReadOnly Property EsSoloLectura As Boolean
        Get
            Return Not String.IsNullOrEmpty(_motivoSoloLectura)
        End Get
    End Property

    Public Async Sub AlLlegar(parametros As ParametrosNavegacion) Implements IReceptorNavegacion.AlLlegar
        MotivoSoloLectura = If(parametros IsNot Nothing AndAlso parametros.ContainsKey(PARAMETRO_SOLO_LECTURA),
            parametros.GetValue(Of String)(PARAMETRO_SOLO_LECTURA), Nothing)
        rapport = parametros?.GetValue(Of Object)("rapportParameter")
        If VendedorUsuario Is Nothing Then
            VendedorUsuario = Await configuracion.leerParametro("1", "Vendedor")
        End If
    End Sub


    Private Sub Rapport_PropertyChanged(sender As Object, e As System.ComponentModel.PropertyChangedEventArgs)
        If e Is Nothing OrElse sender IsNot _rapport Then
            Return ' un rapport que ya no es el de la vista (o la vista se está cerrando)
        End If
        If e.PropertyName = NameOf(SeguimientoClienteDTO.Resultado) OrElse e.PropertyName = NameOf(SeguimientoClienteDTO.Pedido) Then
            SincronizarPedidoConResultado(e.PropertyName) ' Nesto#558
        End If
    End Sub

    Public Structure idByteDescripcion
        Public Sub New(_id As Byte, _descripcion As String)
            id = _id
            descripcion = _descripcion
        End Sub
        Property id As Byte
        Property descripcion As String
    End Structure

    Public Structure idDescripcionTipoCentro
        Public Sub New(
       ByVal _id As TiposCentro,
       ByVal _descripcion As String
       )
            id = _id
            descripcion = _descripcion
        End Sub
        Property id As TiposCentro
        Property descripcion As String
    End Structure

End Class

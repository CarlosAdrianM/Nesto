Imports System.Collections.ObjectModel
Imports ControlesUsuario.Services
Imports System.ComponentModel
Imports System.Data
Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports ControlesUsuario.Dialogs
Imports Microsoft.Win32
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.Cajas.Interfaces
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Services
Imports Newtonsoft.Json
Imports PdfiumViewer
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.ComponentModel

Partial Public Class AgenciasViewModel
    Inherits ObservableObject
    '    Implements IActiveAware

    ' El modo cuadre sirve para cuadrar los saldos iniciales de cada agencia con la contabilidad
    ' En este modo al contabilizar los reembolsos no se toca la contabilidad, pero sí se pone la 
    ' fecha de cobro a 01/01/15
    Private Const MODO_CUADRE = False

    Private Const LONGITUD_TELEFONO = 15

    Private ReadOnly _servicio As IAgenciaService
    Private ReadOnly _configuracion As IConfiguracion
    Private _comparadorAgencias As IServicioComparadorAgencias

    ''' <summary>Solo para tests (InternalsVisibleTo "ViewModels.Tests"): el constructor crea el
    ''' comparador contra el servidor y sin esto no hay forma de simular su respuesta.</summary>
    Friend WriteOnly Property ComparadorAgencias As IServicioComparadorAgencias
        Set(value As IServicioComparadorAgencias)
            _comparadorAgencias = value
        End Set
    End Property
    Private _servicioBultosAriadna As IServicioBultosAriadna

    ''' <summary>Solo para tests: el constructor crea el servicio contra el servidor (Nesto#507).</summary>
    Friend WriteOnly Property ServicioBultosAriadna As IServicioBultosAriadna
        Set(value As IServicioBultosAriadna)
            _servicioBultosAriadna = value
        End Set
    End Property
    Private _servicioFestivos As IServicioFestivos

    ''' <summary>Solo para tests: el constructor crea el servicio contra el servidor (NestoAPI#841).</summary>
    Friend WriteOnly Property ServicioFestivos As IServicioFestivos
        Set(value As IServicioFestivos)
            _servicioFestivos = value
        End Set
    End Property
    Public ReadOnly _dialogService As IServicioDialogos
    Private ReadOnly _servicioPedidos As IPedidoVentaService
    Private ReadOnly _facturadorEtiqueta As FacturadorPedido
    Private ReadOnly _contabilidadService As IContabilidadService

    Private empresaDefecto As String

    Private ReadOnly factory As New Dictionary(Of String, Func(Of IAgencia))

    Private imprimirEtiqueta As Boolean
    Private EstaInsertandoEnvio As Boolean
    Private _estaCambiandoDePedido As Boolean

    Private ReadOnly _servicioInformes As InformesService

    ''' <param name="clienteApiFactory">Nesto#639: la fábrica común del contenedor para los informes. Sin ella (tests), su
    ''' HttpClient a mano de antes.</param>
    Public Sub New(servicio As IAgenciaService, configuracion As IConfiguracion, dialogService As IServicioDialogos, servicioPedidos As IPedidoVentaService, servicioAutenticacion As IServicioAutenticacion, Optional clienteApiFactory As IClienteApiFactory = Nothing)
        If DesignerProperties.GetIsInDesignMode(New DependencyObject()) Then
            Return
        End If

        _servicio = servicio
        _configuracion = configuracion
        _dialogService = dialogService
        _servicioPedidos = servicioPedidos
        _facturadorEtiqueta = New FacturadorPedido(New ServicioFacturacionRutas(configuracion, servicioAutenticacion), New ServicioImpresionDocumentos(), dialogService,
                                                   New ResolutorReembolsosDesfasados(New ServicioReembolsoEnvios(configuracion, servicioAutenticacion), dialogService))
        _servicioInformes = New InformesService(configuracion, servicioAutenticacion, clienteApiFactory)
        ' Nesto#340: comparador de agencias server-side (de momento en "shadow": se compara con el
        ' cálculo local sin afectar a la selección real, para validar el endpoint con datos reales).
        _comparadorAgencias = New ComparadorAgenciasService(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))
        ' Nesto#507: los bultos (y sus fotos) del packing de Ariadna
        _servicioBultosAriadna = New ServicioBultosAriadna(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))
        ' NestoAPI#841: si hoy no sale la furgoneta, aviso con el reparto propio elegido (se lee una vez al abrir)
        _servicioFestivos = New Global.Nesto.Infrastructure.Services.ServicioFestivos(New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion))
        Dim unusedFestivos = ComprobarRepartoPropioAsync()

        Titulo = "Agencias"

        AgenciasEnCuarentena = New List(Of String)

        InicializarAsync()
        ' NestoAPI#828: «Facturar al imprimir etiqueta» sale marcada según el parámetro, como F8 en Ariadna
        Dim unusedFacturar = LeerFacturarAlImprimirEtiquetaAsync()

        ' Prism
        cmdCargarDatos = New RelayCommand(AddressOf OnCargarDatos)
        cmdCargarEstado = New RelayCommand(Of Object)(AddressOf OnCargarEstado, AddressOf CanCargarEstado)
        cmdAgregarReembolsoContabilizar = New RelayCommand(Of Object)(AddressOf OnAgregarReembolsoContabilizar, AddressOf CanAgregarReembolsoContabilizar)
        cmdRecibirRetorno = New RelayCommand(Of Object)(AddressOf OnRecibirRetorno, AddressOf CanRecibirRetorno)
        cmdQuitarReembolsoContabilizar = New RelayCommand(Of Object)(AddressOf OnQuitarReembolsoContabilizar, AddressOf CanQuitarReembolsoContabilizar)
        cmdContabilizarReembolso = New RelayCommand(Of Object)(AddressOf OnContabilizarReembolso, AddressOf CanContabilizarReembolso)
        cmdDescargarImagen = New RelayCommand(Of Object)(AddressOf OnDescargarImagen, AddressOf CanDescargarImagen)
        cmdModificar = New RelayCommand(Of Object)(AddressOf OnModificar, AddressOf CanModificar)
        cmdModificarEnvio = New RelayCommand(Of Object)(AddressOf OnModificarEnvio, AddressOf CanModificarEnvio)
        cmdImprimirManifiesto = New RelayCommand(Of Object)(AddressOf OnImprimirManifiesto, AddressOf CanImprimirManifiesto)
        cmdRehusarEnvio = New RelayCommand(Of Object)(AddressOf OnRehusarEnvio, AddressOf CanRehusarEnvio)
        cmdInsertar = New RelayCommand(Of Object)(AddressOf OnInsertar, AddressOf CanInsertar)
        DescontarPrepagosCommand = New RelayCommand(AddressOf OnDescontarPrepagos, Function() HayAvisoPrepagos)
        InsertarEnvioPendienteCommand = New RelayCommand(AddressOf OnInsertarEnvioPendiente, AddressOf CanInsertarEnvioPendiente)
        BorrarEnvioPendienteCommand = New RelayCommand(AddressOf OnBorrarEnvioPendiente, AddressOf CanBorrarEnvioPendiente)
        GuardarEnvioPendienteCommand = New RelayCommand(AddressOf OnGuardarEnvioPendiente, AddressOf CanGuardarEnvioPendiente)
        AbrirEnlaceSeguimientoCommand = New RelayCommand(AddressOf OnAbrirEnlaceSeguimientoCommand, AddressOf CanAbrirEnlaceSeguimientoCommand)
        cmdActualizarSeguimiento = New RelayCommand(AddressOf OnActualizarSeguimiento, AddressOf CanActualizarSeguimiento)
        ExportarIncidentadosExcelCommand = New RelayCommand(AddressOf OnExportarIncidentadosExcel, AddressOf CanExportarIncidentadosExcel) ' Sugerencia 1694
        DarPorCerradoCommand = New RelayCommand(AddressOf OnDarPorCerrado, AddressOf CanDarPorCerrado)
        AnadirNotaEnvioCommand = New RelayCommand(AddressOf OnAnadirNotaEnvio, AddressOf CanAnadirNotaEnvio) ' Carlos 20/11/26
        AnularRecogidaCommand = New RelayCommand(AddressOf OnAnularRecogida, AddressOf CanAnularRecogida) ' Carlos 20/11/26 (NR930553)
        AbrirRecogidasNoRecogidasCommand = New RelayCommand(AddressOf OnAbrirRecogidasNoRecogidas, Function() PuedeAnularRecogidas)
        AbrirEnviosInternosCommand = New RelayCommand(AddressOf OnAbrirEnviosInternos, Function() PuedeUsarEnviosInternos) ' Sugerencia 1277
        ' Nesto#625 (NestoAPI#726): gestión en tránsito (CTT)
        PararEnVueloCommand = New RelayCommand(AddressOf OnPararEnVuelo, Function() PuedeGestionar(Function(g) g.PararEnVuelo))
        CrearRetornoCommand = New RelayCommand(AddressOf OnCrearRetorno, Function() PuedeGestionar(Function(g) g.Retorno))
        CambiarFechaEntregaCommand = New RelayCommand(AddressOf OnCambiarFechaEntrega, Function() PuedeGestionar(Function(g) g.CambiarFecha))
        CambiarDireccionEntregaCommand = New RelayCommand(AddressOf OnCambiarDireccionEntrega, Function() PuedeGestionar(Function(g) g.CambiarDireccion))
        ' NestoAPI#699 (corte 2): pestaña Devueltos
        ReenviarDevueltoCommand = New RelayCommand(AddressOf OnReenviarDevuelto, AddressOf CanDecidirDevuelto)
        AbonarDevueltoCommand = New RelayCommand(AddressOf OnAbonarDevuelto, AddressOf CanDecidirDevuelto)
        CargarDevueltosCommand = New RelayCommand(AddressOf OnCargarDevueltos)
        ' NestoAPI#870: «Ya está aquí» (la caja del devuelto ha vuelto a Algete)
        YaEstaAquiDevueltoCommand = New RelayCommand(AddressOf OnYaEstaAquiDevuelto, AddressOf CanYaEstaAquiDevuelto)
        ' Circuito de devoluciones (NestoAPI, 02/12/26): abonar escaneando lo que ha vuelto, abono hecho por fuera y «no procede»
        AbonarEscaneandoDevueltoCommand = New RelayCommand(AddressOf OnAbonarEscaneandoDevuelto, AddressOf CanAbonarEscaneandoDevuelto)
        AbonoHechoDevueltoCommand = New RelayCommand(AddressOf OnAbonoHechoDevuelto, AddressOf CanAbonarEscaneandoDevuelto)
        NoProcedeAbonarDevueltoCommand = New RelayCommand(AddressOf OnNoProcedeAbonarDevuelto, AddressOf CanNoProcedeAbonarDevuelto)
        CambiarDecisionDevueltoCommand = New RelayCommand(AddressOf OnCambiarDecisionDevuelto, AddressOf CanCambiarDecisionDevuelto)
        ' Sugerencia 1552: en Incidentados, «vuelve» y lo que se hará al llegar (los mismos Reenviar/Abonar que Devueltos)
        VuelveIncidentadoCommand = New RelayCommand(AddressOf OnVuelveIncidentado, Function() IncidentadoSeleccionado IsNot Nothing)
        ReenviarIncidentadoCommand = New RelayCommand(AddressOf OnReenviarIncidentado, AddressOf CanDecidirIncidentado)
        AbonarIncidentadoCommand = New RelayCommand(AddressOf OnAbonarIncidentado, AddressOf CanDecidirIncidentado)
        CambiarDecisionIncidentadoCommand = New RelayCommand(AddressOf OnCambiarDecisionIncidentado, AddressOf CanCambiarDecisionIncidentado)
        cmdCargarRetrasados = New RelayCommand(AddressOf CargarRetrasados)
        ExportarRetrasadosExcelCommand = New RelayCommand(AddressOf OnExportarRetrasadosExcel, AddressOf CanExportarRetrasadosExcel) ' Sugerencia 1713
        cmdPegarCodigoBarras = New RelayCommand(AddressOf OnPegarCodigoBarras, AddressOf CanPegarCodigoBarras)
        CopiarNumeroPedidoCommand = New RelayCommand(AddressOf OnCopiarNumeroPedido, AddressOf CanCopiarNumeroPedido)
        VerFotosBultosAriadnaCommand = New RelayCommand(AddressOf OnVerFotosBultosAriadna, AddressOf CanVerFotosBultosAriadna)
        VerPruebaEntregaCommand = New RelayCommand(AddressOf OnVerPruebaEntrega, AddressOf CanVerPruebaEntrega) ' Nesto#571
        AnularEnvioRepartoPropioCommand = New RelayCommand(AddressOf OnAnularEnvioRepartoPropio, AddressOf CanAnularEnvioRepartoPropio) ' Novedades 1162
        DarPorEntregadoRepartoCommand = New RelayCommand(AddressOf OnDarPorEntregadoReparto, AddressOf CanDarPorEntregadoReparto) ' Sugerencia 1560
        ' Nesto#422: copiar nº de envío, campo bajo el cursor y envío completo (HTML)
        CopiarNumeroEnvioCommand = New RelayCommand(AddressOf OnCopiarNumeroEnvio, AddressOf CanCopiarNumeroEnvio)
        CopiarCampoCommand = New RelayCommand(AddressOf OnCopiarCampo, AddressOf CanCopiarCampo)
        CopiarEnvioCompletoCommand = New RelayCommand(AddressOf OnCopiarEnvioCompleto, AddressOf CanCopiarEnvioCompleto)

        ' NestoAPI#258 slice (b.2): ninguna agencia recibe ya el ViewModel.
        factory.Add("ASM", Function() New AgenciaASM())
        'factory.Add("OnTime", Function() New AgenciaOnTime())
        'factory.Add("Glovo", Function() New AgenciaGlovo())
        ' NestoAPI#595 (20/10/26): Correos Express eliminada por desuso (agencia 8; sus envíos históricos
        ' siguen viéndose, con su enlace de seguimiento, pero ya no se crean, tramitan ni etiquetan).
        ' Nesto#443: Sending eliminada por desuso (agencia 10; sus envíos históricos siguen viéndose)
        factory.Add("Canteras", Function() New AgenciaCanteras()) ' Nesto#359: envíos manuales a Canarias
        factory.Add("Innovatrans", Function() New AgenciaInnovatrans()) ' registrar al imprimir (DataTrans, server-side)
        factory.Add("CTT", Function() New AgenciaCTT()) ' NestoAPI#493: registrar al imprimir (API REST, server-side); oculta mientras sea sombra
        ' Nesto#571 (NestoAPI#739): nuestras furgonetas como agencia; registrar al imprimir, la etiqueta la monta la API
        factory.Add(Constantes.Agencias.NOMBRE_AGENCIA_REPARTO_PROPIO, Function() New AgenciaRepartoPropio())


    End Sub


    Public Event SolicitarFocoNumeroPedido As EventHandler

#Region "Propiedades"
    ' Carlos 03/09/14
    ' Las propiedades que terminan en "envio" son las que se usan de manera temporal para que el usuario
    ' pueda modificar los datos. Por ejemplo, nombreEnvio se actualiza con el nombre del cliente cada vez que
    ' cambiamos de pedido, pero el usuario puede modificarlas. En el momento de hacer la inserción en la tabla
    ' EnviosAgencia coge el valor que tenga esta propiedad. Así permitimos hacer excepciones y no hay que 
    ' mandarlo siempre con el valor que tiene el campo en la tabla.
    ' Carlos 26/10/17 -> estas propiedades "envio" habría que quitarlas y crear EnvioAgenciaWrapper donde
    ' tengamos todas esas propiedades con un PropertyChanged y change tracking

    ' Fallo 20/08/26 (etiquetas desde CanalesExternos): esto devolvía Sub y el llamador mostraba
    ' "Etiqueta creada" SIEMPRE — el guardado traga la excepción (muestra su diálogo) y el falso
    ' éxito hacía perder tiempo a los compañeros buscando una etiqueta que no existía. Ahora
    ' devuelve si se guardó DE VERDAD: el Insertar estampa en el envío el Numero generado por la
    ' BD (identity), así que Numero > 0 = insertado.
    Public Shared Function CrearEtiquetaPendiente(etiqueta As EnvioAgenciaWrapper, configuracion As IConfiguracion, dialogService As IServicioDialogos) As Boolean
        Dim servicioAutenticacion = Nesto.Infrastructure.Contracts.Contenedor.Actual.Resolver(Of IServicioAutenticacion)()
        Dim clienteApiFactory = Nesto.Infrastructure.Contracts.Contenedor.Actual.Resolver(Of IClienteApiFactory)()
        Dim agenciasVM = New AgenciasViewModel(New AgenciaService(configuracion, dialogService, servicioAutenticacion), configuracion, dialogService, New PedidoVentaService(configuracion, servicioAutenticacion), servicioAutenticacion, clienteApiFactory)
        'Dim agenciasVM = container.Resolve(Of AgenciasViewModel)()
        agenciasVM.InsertarEnvioPendienteCommand.Execute(Nothing)
        If etiqueta.Agencia = 0 Then
            agenciasVM.agenciaSeleccionada = agenciasVM.listaAgencias.Single(Function(a) a.Numero = 1) ' ASM/GLS
        Else
            agenciasVM.agenciaSeleccionada = agenciasVM.listaAgencias.Single(Function(a) a.Numero = etiqueta.Agencia)
        End If
        agenciasVM.EnvioPendienteSeleccionado.Pedido = etiqueta.Pedido
        agenciasVM.EnvioPendienteSeleccionado.Agencia = agenciasVM.agenciaSeleccionada.Numero
        agenciasVM.EnvioPendienteSeleccionado.Nombre = etiqueta.Nombre
        agenciasVM.EnvioPendienteSeleccionado.Direccion = etiqueta.Direccion
        agenciasVM.EnvioPendienteSeleccionado.CodPostal = etiqueta.CodPostal
        agenciasVM.EnvioPendienteSeleccionado.Poblacion = etiqueta.Poblacion
        agenciasVM.EnvioPendienteSeleccionado.Provincia = etiqueta.Provincia
        agenciasVM.EnvioPendienteSeleccionado.Telefono = Left(etiqueta.Telefono, LONGITUD_TELEFONO)
        agenciasVM.EnvioPendienteSeleccionado.Movil = Left(etiqueta.Movil, LONGITUD_TELEFONO)
        agenciasVM.EnvioPendienteSeleccionado.Email = etiqueta.Email
        agenciasVM.EnvioPendienteSeleccionado.Atencion = etiqueta.Nombre
        agenciasVM.EnvioPendienteSeleccionado.Observaciones = Left(etiqueta.Observaciones, 80)
        agenciasVM.EnvioPendienteSeleccionado.Reembolso = etiqueta.Reembolso

        ' Esto hay que refactorizarlo para llevar la lógica a cada agencia
        ' NestoAPI#595 (20/10/26): la rama de Correos Express (agencia 8) se fue con la agencia.
        If agenciasVM.EnvioPendienteSeleccionado.Agencia = 1 Then ' GLS
            agenciasVM.EnvioPendienteSeleccionado.Servicio = 96 'BusinessParcel
            agenciasVM.EnvioPendienteSeleccionado.Horario = 18
        Else
            Throw New Exception("Agencia no contemplada")
        End If

        ' Novedades 1162: desde fuera (CanalesExternos) el reembolso lo trae el canal; el aviso es para quien la edita a mano.
        agenciasVM._sinAvisoReembolsoCero = True
        agenciasVM.GuardarEnvioPendienteCommand.Execute(Nothing)
        Return agenciasVM.EnvioPendienteSeleccionado IsNot Nothing AndAlso agenciasVM.EnvioPendienteSeleccionado.Numero > 0
    End Function

    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            Dim unused = SetProperty(_titulo, value)
        End Set
    End Property

    '*** Propiedades de Nesto
    Private _resultadoWebservice As String
    Public Property resultadoWebservice As String
        Get
            Return _resultadoWebservice
        End Get
        Set(value As String)
            Dim unused = SetProperty(_resultadoWebservice, value)
        End Set
    End Property

    ' Tramitación/impresión en curso. La vista la enlaza a un BusyIndicator (overlay que bloquea el
    ' input) para que el operario no vuelva a pulsar "Imprimir" mientras el servidor inserta el envío
    ' y devuelve la etiqueta: un segundo click reinsertaría (el albarán aún no está guardado) = envío
    ' doble. También da feedback visible ("Tramitando…") durante los segundos de las llamadas remotas.
    Private _estaOcupado As Boolean
    Public Property EstaOcupado As Boolean
        Get
            Return _estaOcupado
        End Get
        Private Set(value As Boolean)
            If SetProperty(_estaOcupado, value) Then
                ' Refresca el CanExecute de los comandos (ComandosReevaluables los reevalúa con CommandManager.RequerySuggested).
                CommandManager.InvalidateRequerySuggested()
            End If
        End Set
    End Property

    ' Nesto#467: solo se ofrecen las agencias que el factory sabe construir. La tabla
    ' AgenciasTransporte tiene filas que ya no tienen clase -Sending (retirada por desuso en
    ' Nesto#443), OnTime y Glovo (comentadas) y CTT (todavia sin integrar)-, y seguian saliendo en
    ' el desplegable: al elegir una, el setter de agenciaSeleccionada reventaba con
    ' KeyNotFoundException y se llevaba la ventana por delante (07/09/26, Enrique con Sending).
    ' Una agencia sin clase no puede calcular plaza, codigo de barras ni etiqueta, asi que
    ' ofrecerla es ofrecer un callejon sin salida. Comprobado en la base de datos antes de
    ' esconderlas: Sending no se usa desde el 25/02/2026 y las otras tres no aparecen en los
    ' ultimos 20.000 envios. Sus envios historicos se siguen viendo: esto solo filtra el
    ' desplegable de alta, no los listados.
    Private Function AgenciasIntegradas(agencias As ObservableCollection(Of AgenciasTransporte)) As ObservableCollection(Of AgenciasTransporte)
        If agencias Is Nothing Then
            Return agencias
        End If
        ' NestoAPI#493: las agencias SOMBRA (EsSombra en el servidor) tienen clase pero todavia no se
        ' ofrecen: compiten en el comparador para medir, y el dia que salgan basta quitarles la sombra
        ' en la tabla (sin publicar Nesto). CTT hasta su fecha de arranque.
        Dim integradas = agencias.Where(Function(a) a IsNot Nothing AndAlso Not a.EsSombra AndAlso factory.ContainsKey(If(a.Nombre, "").Trim())).ToList()

        ' Si el filtro se lo lleva todo por delante (una agencia renombrada en la tabla, el factory
        ' vacio en un test), es mejor ensenarlas todas que dejar la ventana SIN agencias: sin
        ' ninguna seleccionada, crear una etiqueta revienta con NullReference y habriamos cambiado
        ' un fallo por otro peor.
        If integradas.Count = 0 Then
            Return agencias
        End If

        Return New ObservableCollection(Of AgenciasTransporte)(integradas)
    End Function

    Private _listaAgencias As ObservableCollection(Of AgenciasTransporte)
    Public Property listaAgencias As ObservableCollection(Of AgenciasTransporte)
        Get
            Return _listaAgencias
        End Get
        Set(value As ObservableCollection(Of AgenciasTransporte))
            Dim unused = SetProperty(_listaAgencias, value)
            Dim agenciaConfigurar = ConfigurarAgenciaPedido()
            ' Lo hacemos así porque si no sale en blanco
            If Not IsNothing(agenciaConfigurar) Then
                agenciaSeleccionada = listaAgencias.Single(Function(a) a.Numero = agenciaConfigurar.Numero)
            End If
        End Set
    End Property

    Private agenciaEspecifica As IAgencia
    ' Recoger producto (16/10/26): pedido para el que están puestos en pantalla el retorno, el servicio y el
    ' horario, y la etiqueta pendiente de ese pedido (si la hay). Ver el setter de agenciaSeleccionada.
    Private _pedidoDeLosDatosDeEnvio As Integer?
    Private _envioPendienteDelPedido As EnviosAgencia

    Private _agenciaSeleccionada As AgenciasTransporte
    Public Property agenciaSeleccionada As AgenciasTransporte
        Get
            Return _agenciaSeleccionada
        End Get
        Set(value As AgenciasTransporte)
            Try
                Dim numeroAgenciaAnterior As Integer? = _agenciaSeleccionada?.Numero
                If numeroAgenciaAnterior <> value?.Numero OrElse numeroAgenciaAnterior.HasValue <> (value IsNot Nothing) Then
                    AnotarTrazaRetorno($"agencia {If(numeroAgenciaAnterior?.ToString(), "-")}->{If(value?.Numero.ToString(), "-")}")
                End If
                Dim unused = SetProperty(_agenciaSeleccionada, value)
                NotificarAvisoRepartoPropio() ' NestoAPI#841
                If Not IsNothing(value) Then
                    ' Nesto#467: TryGetValue, no el indexador. Aunque el desplegable ya solo
                    ' ofrezca agencias integradas, aqui llegan tambien las de envios ANTIGUOS al
                    ' abrirlos en Tramitados, y un KeyNotFoundException aqui sube hasta el
                    ' manejador global y tumba la ventana.
                    Dim construirAgencia As Func(Of IAgencia) = Nothing
                    If factory.TryGetValue(If(value.Nombre, "").Trim(), construirAgencia) Then
                        agenciaEspecifica = construirAgencia.Invoke
                        numClienteContabilizar = agenciaEspecifica.NumeroCliente
                    Else
                        ' Agencia sin clase (historicos de Sending, OnTime, Glovo...): se puede
                        ' consultar el envio, pero no tramitar nada con ella.
                        agenciaEspecifica = Nothing
                        numClienteContabilizar = Nothing
                    End If
                    ' Las listas de la agencia (tipos de retorno, países, servicios, horarios) se
                    ' pueblan SIEMPRE al seleccionarla, no solo en algunas pestañas. Antes en
                    ' TRAMITADOS no se llamaba a ActualizarListas: listaTiposRetorno quedaba a
                    ' Nothing y "Rehusado" fallaba con un aviso FALSO ("seleccione una agencia y un
                    ' envío") aunque estuvieran seleccionados (y el combo de retorno salía vacío).
                    ActualizarListas()
                    cmdPegarCodigoBarras?.NotifyCanExecuteChanged()
                    If String.IsNullOrEmpty(PestannaNombre) Then
                        Return
                    End If
                    ' ELMAH 12/11/26 (1.10.60.1, pestaña En curso): con una agencia sin clase (ver arriba)
                    ' se ponían igualmente sus defectos (país, retorno, servicio, horario) y agenciaEspecifica
                    ' era Nothing: NullReferenceException y la pantalla a medias. Sin clase no hay defectos
                    ' que poner: se deja lo que hay y se siguen cargando las listas de envíos para consultar.
                    If agenciaEspecifica IsNot Nothing AndAlso
                       (PestannaNombre = Pestannas.PEDIDOS OrElse PestannaNombre = Pestannas.EN_CURSO OrElse PestannaNombre = Pestannas.ETIQUETAS) Then
                        ActualizarListas()
                        Dim nombrePais As String = paisActual?.Nombre
                        paisActual = If(Not IsNothing(nombrePais) AndAlso value.Nombre = Constantes.Agencias.AGENCIA_INTERNACIONAL,
                            listaPaises.Single(Function(p) p.Nombre = nombrePais),
                            listaPaises.Single(Function(p) p.Id = agenciaEspecifica.paisDefecto))
                        ' Recoger producto (16/10/26, envíos 249764 y 249772): al teclear el peso, el setter
                        ' de Peso vuelve a poner la MISMA agencia y aquí se ponían siempre los defectos: el
                        ' retorno 1 de la pendiente de CTT pasaba a «sin retorno» y así se imprimía. Si la
                        ' agencia y el pedido no cambian, se conserva lo que hay en pantalla (lo cargado de
                        ' la pendiente o lo elegido a mano); si cambian, los defectos y, si la agencia es la
                        ' de la pendiente del pedido, lo de la pendiente.
                        Dim conservarDatosEnvio As Boolean = PestannaNombre = Pestannas.PEDIDOS AndAlso
                            numeroAgenciaAnterior.HasValue AndAlso numeroAgenciaAnterior.Value = value.Numero AndAlso
                            pedidoSeleccionado IsNot Nothing AndAlso _pedidoDeLosDatosDeEnvio.HasValue AndAlso
                            _pedidoDeLosDatosDeEnvio.Value = pedidoSeleccionado.Número
                        Dim retornoAnterior As Byte = retornoActual.id
                        Dim servicioAnterior As Byte? = servicioActual?.ServicioId
                        Dim horarioAnterior As Byte = horarioActual.id
                        PonerRetornoActual(listaTiposRetorno.Single(Function(r) r.id = agenciaEspecifica.retornoSinRetorno), "defecto de la agencia")
                        servicioActual = listaServicios.Single(Function(s) s.ServicioId = agenciaEspecifica.ServicioDefecto)
                        horarioActual = listaHorarios.Single(Function(h) h.id = agenciaEspecifica.HorarioDefecto)
                        If conservarDatosEnvio Then
                            ' Las listas se acaban de rehacer: se vuelve a buscar cada valor en ellas por su id.
                            If listaTiposRetorno.Any(Function(r) r.id = retornoAnterior) Then PonerRetornoActual(listaTiposRetorno.First(Function(r) r.id = retornoAnterior), "se conserva")
                            Dim servicioConservado = listaServicios.FirstOrDefault(Function(s) servicioAnterior.HasValue AndAlso s.ServicioId = servicioAnterior.Value)
                            If servicioConservado IsNot Nothing Then servicioActual = servicioConservado
                            If listaHorarios.Any(Function(h) h.id = horarioAnterior) Then horarioActual = listaHorarios.First(Function(h) h.id = horarioAnterior)
                        ElseIf PestannaNombre = Pestannas.PEDIDOS AndAlso _envioPendienteDelPedido IsNot Nothing AndAlso pedidoSeleccionado IsNot Nothing AndAlso
                               _envioPendienteDelPedido.Pedido.HasValue AndAlso _envioPendienteDelPedido.Pedido.Value = pedidoSeleccionado.Número Then
                            CargarServicioYRetornoDelPendiente(_envioPendienteDelPedido)
                        End If
                        _pedidoDeLosDatosDeEnvio = pedidoSeleccionado?.Número
                    End If
                    If PestannaNombre = Pestannas.PENDIENTES Then
                        ActualizarListas()
                        If Not IsNothing(EnvioPendienteSeleccionado) AndAlso Not _estaCambiandoDePedido Then
                            ' 28/09/26: el usuario cambia la agencia del pendiente. Antes se le ponían
                            ' SIEMPRE los defectos de la nueva agencia pero NO la agencia, y así quedaron
                            ' envíos de GLS con el servicio 48 y el horario 0 de CTT. Ahora el envío pasa a
                            ' la agencia elegida y solo se cambia a su defecto lo que no existe en ella: el
                            ' retorno «con retorno» (1), por ejemplo, existe en GLS y en CTT y se conserva.
                            EnvioPendienteSeleccionado.Agencia = value.Numero
                            If Not MismaEmpresa(EnvioPendienteSeleccionado.Empresa, value.Empresa) Then
                                EnvioPendienteSeleccionado.Empresa = value.Empresa
                            End If
                            Dim unused2 = AjustarPendienteALasListasDeLaAgencia(EnvioPendienteSeleccionado, incluirPais:=True)
                        End If
                        Dim envioCreandose = listaPendientes.SingleOrDefault(Function(e) e.Numero = 0)
                        If Not IsNothing(envioCreandose) Then
                            envioCreandose.Empresa = empresaSeleccionada.Número
                            envioCreandose.Agencia = agenciaSeleccionada.Numero
                        End If
                    End If
                    If PestannaNombre = Pestannas.PEDIDOS AndAlso Not IsNothing(empresaSeleccionada) AndAlso Not IsNothing(pedidoSeleccionado) Then
                        listaEnviosPedido = _servicio.CargarListaEnviosPedido(empresaSeleccionada.Número, pedidoSeleccionado.Número)
                    End If
                    If PestannaNombre = Pestannas.EN_CURSO Then
                        listaEnvios = _servicio.CargarListaEnvios(value.Numero)
                        If Not IsNothing(envioActual) AndAlso envioActual.Agencia <> value.Numero Then
                            envioActual = listaEnvios.FirstOrDefault
                        End If
                    End If
                    If PestannaNombre = Pestannas.REEMBOLSOS Then
                        listaReembolsos = _servicio.CargarListaReembolsos(empresaSeleccionada.Número, value.Numero)
                    End If
                    If PestannaNombre = Pestannas.RETORNOS Then
                        listaRetornos = _servicio.CargarListaRetornos(empresaSeleccionada.Número, value.Numero, agenciaEspecifica.retornoSinRetorno)
                    End If
                    If PestannaNombre = Pestannas.TRAMITADOS AndAlso String.IsNullOrEmpty(nombreFiltro) Then
                        listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, value.Numero, fechaFiltro)
                    End If

                    OnPropertyChanged("") ' para que actualice todos los enlaces
                End If
            Catch ex As Exception
                ' Incluimos ex.Message porque el catch tapa cualquier fallo del setter, no solo
                ' los de factory desconocida. Sin él, bugs como una .Single sobre lista vacía
                ' se confunden con "agencia no implementada" (publicación 1.10.5.1 con Canteras).
                ' Nesto#448: este Catch tapa el error para el gestor global, así que si no se
                ' registra aquí NO aparece en ELMAH. Pasó el 28/08/2026 con el relleno de Empresa.
                Dim unused9 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.agenciaSeleccionada")
                _dialogService.ShowError("Error al seleccionar la agencia " + value.Nombre + ": " + ex.Message)
                OnPropertyChanged(NameOf(agenciaSeleccionada))
            End Try

        End Set
    End Property

    Private _agenciasEnCuarentena As List(Of String)
    Public Property AgenciasEnCuarentena As List(Of String)
        Get
            Return _agenciasEnCuarentena
        End Get
        Set(value As List(Of String))
            Dim unused = SetProperty(_agenciasEnCuarentena, value)
        End Set
    End Property

    Private Sub ActualizarListas()
        If IsNothing(agenciaEspecifica) Then
            Return
        End If
        listaPaises = agenciaEspecifica.ListaPaises()
        listaTiposRetorno = agenciaEspecifica.ListaTiposRetorno
        listaServicios = agenciaEspecifica.ListaServicios
        listaHorarios = agenciaEspecifica.ListaHorarios
    End Sub

    Public ReadOnly Property HayUnEnvioPendienteSeleccionado() As Boolean
        Get
            Return Not IsNothing(EnvioPendienteSeleccionado)
        End Get
    End Property

    Private _empresaSeleccionada As Empresas
    Public Property empresaSeleccionada As Empresas
        Get
            Return _empresaSeleccionada
        End Get
        Set(value As Empresas)
            Dim unused = SetProperty(_empresaSeleccionada, value)
            Try
                listaAgencias = AgenciasIntegradas(_servicio.CargarListaAgencias(empresaSeleccionada.Número))
                If numeroPedido = "" Then
                    agenciaSeleccionada = listaAgencias.FirstOrDefault
                End If
                If Not IsNothing(agenciaSeleccionada) Then
                    If PestannaNombre = Pestannas.EN_CURSO Then
                        listaEnvios = _servicio.CargarListaEnvios(agenciaSeleccionada.Numero)
                    End If
                    If PestannaNombre = Pestannas.REEMBOLSOS Then
                        listaReembolsos = _servicio.CargarListaReembolsos(empresaSeleccionada.Número, agenciaSeleccionada.Numero)
                    End If
                    If PestannaNombre = Pestannas.RETORNOS Then
                        listaRetornos = _servicio.CargarListaRetornos(empresaSeleccionada.Número, agenciaSeleccionada.Numero, agenciaEspecifica.retornoSinRetorno)
                    End If
                    If PestannaNombre = Pestannas.TRAMITADOS Then
                        listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
                    End If
                Else
                    listaEnvios = New ObservableCollection(Of EnviosAgencia)
                    listaEnviosTramitados = New ObservableCollection(Of EnviosAgencia)
                    listaReembolsos = New ObservableCollection(Of EnviosAgencia)
                    listaRetornos = New ObservableCollection(Of EnviosAgencia)
                End If
                listaReembolsosSeleccionados = New ObservableCollection(Of EnviosAgencia)

                OnPropertyChanged(NameOf(sumaContabilidad))
                OnPropertyChanged(NameOf(descuadreContabilidad))
                OnPropertyChanged(NameOf(etiquetaBultosTramitados))
                'actualizar lista de pedidos o de envíos, dependiendo de la pestaña que esté seleccionada
                'una vez actualizadas, seleccionar el pedido o el envío actual también
            Catch ex As Exception
                Return
            End Try

        End Set
    End Property

    ' Nesto#340 (A3): ya no es la entidad EF CabPedidoVta sino el POCO que sirve la API. Los
    ' nombres de las propiedades del modelo son los mismos que los de la entidad a proposito,
    ' asi que ni el XAML ni el resto del ViewModel cambian.
    Private _pedidoSeleccionado As PedidoAgenciaModel
    Public Property pedidoSeleccionado As PedidoAgenciaModel
        Get
            Return _pedidoSeleccionado
        End Get
        Set(value As PedidoAgenciaModel)
            Dim unused1 = SetProperty(_pedidoSeleccionado, value)

            If Not IsNothing(cmdInsertar) Then
                cmdInsertar.NotifyCanExecuteChanged()
            End If

            Dim unused = ActualizarPedidoSeleccionado()
        End Set
    End Property

    ' NestoAPI#569: best-effort; si no se pueden leer, no hay aviso (como hasta ahora) y queda en ELMAH.
    Private Async Function LeerPrepagosPendientesAsync(empresa As String, pedido As Integer) As Task(Of Decimal)
        Try
            Return Await _servicio.ImportePrepagosPendientes(empresa, pedido)
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.LeerPrepagosPendientes")
            Return 0D
        End Try
    End Function

    Private Async Function ActualizarPedidoSeleccionado() As Task
        If Not IsNothing(pedidoSeleccionado) Then
            ' Nesto#576: la propuesta del servidor se vuelve a pedir para el pedido que se acaba de elegir.
            _propuestaEnvioTarea = Nothing
            Try
                Dim cliente = _servicio.LeerPedidoParaAgencia(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número).Clientes
                reembolso = Await _servicio.ImporteReembolso(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
                ' NestoAPI#569: solo se avisa; el reembolso se queda como lo propone el servidor
                _prepagosDecididos = False
                prepagosPendientes = Await LeerPrepagosPendientesAsync(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
                bultos = 1
                nombreEnvio = If(cliente.Nombre IsNot Nothing, cliente.Nombre.Trim, "")
                direccionEnvio = If(cliente.Dirección IsNot Nothing, cliente.Dirección.Trim, "")
                poblacionEnvio = If(cliente.Población IsNot Nothing, cliente.Población.Trim, "")
                provinciaEnvio = If(cliente.Provincia IsNot Nothing, cliente.Provincia.Trim, "")
                codPostalEnvio = If(cliente.CodPostal IsNot Nothing, cliente.CodPostal.Trim, "")
                Dim telefono As New Telefono(cliente.Teléfono)
                telefonoEnvio = telefono.FijoUnico
                movilEnvio = telefono.MovilUnico
                correoEnvio = correoUnico()
                observacionesEnvio = pedidoSeleccionado.Comentarios

                ' Auto-marcar checkbox de impresión si los comentarios contienen palabras clave
                ' Issue #284: Verificar tanto Comentarios como ComentarioPicking
                ImprimirDocumentoAlFacturar = Await _servicioPedidos.DebeImprimirDocumento(
                    $"{pedidoSeleccionado.Comentarios} {pedidoSeleccionado.ComentarioPicking}")

                attEnvio = nombreEnvio
                fechaEnvio = If(empresaSeleccionada?.FechaPicking, Today)
                listaEnviosPedido = _servicio.CargarListaEnviosPedido(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
                envioActual = listaEnviosPedido.LastOrDefault

                Dim envioPendiente As EnviosAgencia = buscarEnvioPendiente(pedidoSeleccionado)
                Dim estabaPendiente As Boolean = Not IsNothing(envioPendiente)
                _envioPendienteDelPedido = envioPendiente
                ' Sugerencia 906: lo que eligiera el usuario para otro pedido (o antes de recargar este) ya no vale.
                _pedidoConRetornoElegidoPorElUsuario = Nothing

                ' Nesto#395: si hay un envío PENDIENTE (etiqueta creada por la tienda online), el destino
                ' real es el de ESE envío, no el de la ficha del cliente del pedido (que suele ser el
                ' almacén, p.ej. "VENTAS TIENDA ONLINE" en Algete). Sin esto, codPostalEnvio se quedaba en
                ' el CP del cliente (28110 → zona Provincial) y el ImporteGasto/zona/plaza se calculaban mal
                ' para un destino que puede ser cualquier punto de la península. Es el mismo criterio que ya
                ' aplica ConfigurarAgenciaPedido al elegir la agencia contra el CP del destino real.
                If estabaPendiente Then
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Nombre) Then nombreEnvio = envioPendiente.Nombre.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Direccion) Then direccionEnvio = envioPendiente.Direccion.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Poblacion) Then poblacionEnvio = envioPendiente.Poblacion.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Provincia) Then provinciaEnvio = envioPendiente.Provincia.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.CodPostal) Then codPostalEnvio = envioPendiente.CodPostal.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Telefono) Then telefonoEnvio = envioPendiente.Telefono.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Movil) Then movilEnvio = envioPendiente.Movil.Trim
                    If Not String.IsNullOrWhiteSpace(envioPendiente.Email) Then correoEnvio = envioPendiente.Email.Trim
                    attEnvio = If(Not String.IsNullOrWhiteSpace(envioPendiente.Atencion), envioPendiente.Atencion.Trim, nombreEnvio)
                End If

                Dim agenciaConfigurar = If(estabaPendiente, envioPendiente.AgenciasTransporte, DirectCast(ConfigurarAgenciaPedido(), Object))

                If Not IsNothing(agenciaConfigurar) AndAlso (IsNothing(empresaSeleccionada) OrElse agenciaConfigurar.Empresa <> empresaSeleccionada.Número) AndAlso Not IsNothing(listaEmpresas) Then
                    empresaSeleccionada = listaEmpresas.Single(Function(e) e.Número = agenciaConfigurar.Empresa)
                End If
                If Not IsNothing(listaAgencias) AndAlso Not IsNothing(agenciaConfigurar) Then
                    agenciaSeleccionada = listaAgencias.Single(Function(a) a.Numero = agenciaConfigurar.Numero)
                End If
                If estabaPendiente Then
                    CargarServicioYRetornoDelPendiente(envioPendiente)
                End If
            Catch ex As Exception
                ' Este Catch no enseña nada: deja los campos del envío en blanco y el usuario ni
                ' se entera de que ha fallado algo. Como mínimo, que quede en ELMAH (Nesto#448).
                Dim unused9 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.pedidoSeleccionado")
                reembolso = 0
                bultos = 1
                nombreEnvio = String.Empty
                direccionEnvio = String.Empty
                poblacionEnvio = String.Empty
                provinciaEnvio = String.Empty
                codPostalEnvio = String.Empty
                telefonoEnvio = String.Empty
                movilEnvio = String.Empty
                correoEnvio = String.Empty
                observacionesEnvio = String.Empty
                attEnvio = String.Empty
                fechaEnvio = Today
                ImprimirDocumentoAlFacturar = False
                _dialogService.ShowError(ex.Message)
            End Try

            ' Nesto#507: fuera del Try de arriba, para que un fallo al montar el envío no impida proponer los
            ' bultos del packing de Ariadna (y al revés: ProponerBultosAriadnaAsync no lanza nunca).
            BultosAriadna = Nothing
            Await ProponerBultosAriadnaAsync(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
        Else
            numeroPedido = 36
        End If
    End Function

    ' NestoAPI#505/#494 (Nesto#495): en las agencias gestionadas por la API (CTT) el servicio (48 h / 24 h)
    ' y el tipo de retorno viajan a la agencia. Al abrir un pedido con etiqueta PENDIENTE (tienda online,
    ' NestoApp) se enseñan los del envío pendiente, no los por defecto de la agencia, para que al
    ' imprimir no se pisen con el defecto. Si el valor no está en la lista, se queda el defecto.
    Friend Sub CargarServicioYRetornoDelPendiente(envioPendiente As EnviosAgencia)
        If envioPendiente Is Nothing OrElse Not TypeOf agenciaEspecifica Is AgenciaGestionadaPorApi Then Return
        If agenciaSeleccionada Is Nothing OrElse envioPendiente.Agencia <> agenciaSeleccionada.Numero Then Return
        Dim servicio = listaServicios?.FirstOrDefault(Function(s) s.ServicioId = envioPendiente.Servicio)
        If servicio IsNot Nothing Then servicioActual = servicio
        If listaTiposRetorno IsNot Nothing AndAlso listaTiposRetorno.Any(Function(r) r.id = envioPendiente.Retorno) Then
            PonerRetornoActual(listaTiposRetorno.First(Function(r) r.id = envioPendiente.Retorno), "del pendiente")
        End If
    End Sub

    ' NestoAPI#505/#494 (Nesto#495): al imprimir una etiqueta pendiente de una agencia gestionada por la
    ' API se guardan el servicio y el retorno elegidos en pantalla (antes la rama pendiente los ignoraba
    ' y el 24 h forzado no llegaba a CTT). Solo si la agencia de la pantalla es la del envío: las listas
    ' son de esa agencia.
    Friend Sub AplicarServicioYRetornoAlPendiente(envio As EnviosAgencia, agenciaInsercion As IAgencia, numeroAgenciaInsercion As Integer)
        If envio Is Nothing OrElse Not TypeOf agenciaInsercion Is AgenciaGestionadaPorApi Then Return
        If agenciaSeleccionada Is Nothing OrElse agenciaSeleccionada.Numero <> numeroAgenciaInsercion Then Return
        If servicioActual IsNot Nothing Then envio.Servicio = servicioActual.ServicioId
        If listaTiposRetorno IsNot Nothing AndAlso listaTiposRetorno.Any(Function(r) r.id = retornoActual.id) Then
            If PierdeElRetornoSinQueLoPidaElUsuario(envio) Then
                ' Sugerencia 906 (envíos 250390, 250391, 250271, 250177, 250162, 250161 y 250074): el retorno de un
                ' pendiente («Recoger producto») SOLO lo quita el usuario eligiéndolo en el combo. Si la pantalla dice
                ' otra cosa sin que el usuario lo haya tocado, algún setter lo ha pisado por el camino: se conserva el
                ' del pendiente y queda en ELMAH con la traza para ver qué camino ha sido.
                RegistrarIncidenciaAgencia($"[Retorno pendiente 906] Envío {envio.Numero} (pedido {envio.Pedido}): la pantalla tenía el retorno " &
                    $"{retornoActual.id} y el pendiente {envio.Retorno}, sin que el usuario lo cambiara. Se conserva el {envio.Retorno}." &
                    Environment.NewLine & TrazaRetorno, "AgenciasViewModel.AplicarServicioYRetornoAlPendiente")
            Else
                envio.Retorno = retornoActual.id
            End If
        End If
    End Sub

    ''' <summary>Sugerencia 906: el pendiente tiene retorno y la pantalla otro distinto que el usuario NO ha elegido.</summary>
    Friend Function PierdeElRetornoSinQueLoPidaElUsuario(envio As EnviosAgencia) As Boolean
        Return envio IsNot Nothing AndAlso envio.Retorno > 0 AndAlso retornoActual.id <> envio.Retorno AndAlso
            Not RetornoElegidoPorElUsuario(envio.Pedido)
    End Function

    ' NestoAPI#505: servicio a pedir al calcular el ImporteGasto. Solo cuando el usuario ha forzado en una
    ' agencia gestionada por la API un servicio distinto del defecto (CTT 24h): sin servicio, el servidor
    ' devuelve el más barato de la agencia, que es el que propone el comparador.
    Friend Function ServicioForzadoParaCoste() As Byte?
        If Not TypeOf agenciaEspecifica Is AgenciaGestionadaPorApi OrElse servicioActual Is Nothing Then Return Nothing
        If servicioActual.ServicioId = agenciaEspecifica.ServicioDefecto Then Return Nothing
        Return servicioActual.ServicioId
    End Function

    Private _listaTiposRetorno As ObservableCollection(Of tipoIdDescripcion)
    Public Property listaTiposRetorno As ObservableCollection(Of tipoIdDescripcion)
        Get
            Return _listaTiposRetorno
        End Get
        Set(value As ObservableCollection(Of tipoIdDescripcion))
            Dim unused = SetProperty(_listaTiposRetorno, value)
            OnPropertyChanged(NameOf(retornoModificar))
        End Set
    End Property

    ' Nesto#583 (sugerencia 906, 30/10/26): el setter PÚBLICO es el del combo de la vista, o sea, el usuario. El
    ' ViewModel pone el retorno SIEMPRE con PonerRetornoActual, para distinguir «lo ha elegido el usuario» de «lo
    ' ha puesto un setter por el camino» (defectos de la agencia al pasar por otra, comparador, peso...). Solo si lo
    ' elige el usuario se puede quitar al imprimir el retorno de una etiqueta pendiente (AplicarServicioYRetornoAlPendiente).
    Private _retornoActual As tipoIdDescripcion
    Public Property retornoActual As tipoIdDescripcion
        Get
            Return _retornoActual
        End Get
        Set(value As tipoIdDescripcion)
            Dim anterior As Byte = _retornoActual.id
            PonerRetornoActual(value, "combo")
            If value.id <> anterior AndAlso listaTiposRetorno IsNot Nothing AndAlso listaTiposRetorno.Any(Function(r) r.id = value.id) Then
                _pedidoConRetornoElegidoPorElUsuario = pedidoSeleccionado?.Número
            End If
        End Set
    End Property

    ' Pedido para el que el usuario ha elegido a mano el retorno en el combo (Nothing si no lo ha tocado).
    Private _pedidoConRetornoElegidoPorElUsuario As Integer?
    ' Las últimas vueltas del retorno y de la agencia en pantalla, para ELMAH si alguna vez hay que conservar el
    ' retorno de un pendiente (así se ve en producción por qué camino se había perdido).
    Private ReadOnly _trazaRetorno As New Queue(Of String)
    Private Const MAXIMO_TRAZA_RETORNO As Integer = 15

    Private Sub PonerRetornoActual(valor As tipoIdDescripcion, origen As String)
        If valor.id <> _retornoActual.id Then
            AnotarTrazaRetorno($"retorno {_retornoActual.id}->{valor.id} ({origen})")
        End If
        Dim unused = SetProperty(_retornoActual, valor, NameOf(retornoActual))
    End Sub

    Private Sub AnotarTrazaRetorno(texto As String)
        Try
            Dim llamadores As String = String.Join("<", New StackTrace(2, False).GetFrames().
                Select(Function(f) f.GetMethod()).
                Where(Function(m) m IsNot Nothing AndAlso m.DeclaringType IsNot Nothing AndAlso m.DeclaringType.FullName.Contains("AgenciasViewModel")).
                Select(Function(m) m.Name).Take(4))
            _trazaRetorno.Enqueue($"{Date.Now:HH:mm:ss.fff} {texto} [agencia {If(_agenciaSeleccionada?.Numero.ToString(), "-")}, pestaña {PestannaNombre}, pedido {If(_pedidoSeleccionado?.Número.ToString(), "-")}] {llamadores}")
            While _trazaRetorno.Count > MAXIMO_TRAZA_RETORNO
                Dim unused = _trazaRetorno.Dequeue()
            End While
        Catch
            ' La traza es diagnóstico: nunca rompe nada.
        End Try
    End Sub

    Friend ReadOnly Property TrazaRetorno As String
        Get
            Return String.Join(Environment.NewLine, _trazaRetorno)
        End Get
    End Property

    Friend Function RetornoElegidoPorElUsuario(pedido As Integer?) As Boolean
        Return pedido.HasValue AndAlso _pedidoConRetornoElegidoPorElUsuario.HasValue AndAlso _pedidoConRetornoElegidoPorElUsuario.Value = pedido.Value
    End Function

    Private _reembolso As Decimal
    Public Property reembolso As Decimal
        Get
            Return _reembolso
        End Get
        Set(value As Decimal)
            If SetProperty(_reembolso, value) Then
                NotificarAvisoPrepagos()
            End If
        End Set
    End Property

    ' NestoAPI#569 (Carlos 05/10/26): el reembolso propuesto NO descuenta los prepagos del pedido (lo que el
    ' cliente ya ha pagado por adelantado). Se avisa junto al reembolso y, al insertar, se pregunta una vez:
    ' quien hace la etiqueta decide si los descuenta (igual no quiere).
    Private _prepagosPendientes As Decimal
    Public Property prepagosPendientes As Decimal
        Get
            Return _prepagosPendientes
        End Get
        Set(value As Decimal)
            If SetProperty(_prepagosPendientes, value) Then
                NotificarAvisoPrepagos()
            End If
        End Set
    End Property

    ''' <summary>Ya ha decidido (descontado o no) en este pedido: no se vuelve a avisar ni a preguntar.</summary>
    Private _prepagosDecididos As Boolean

    Public ReadOnly Property HayAvisoPrepagos As Boolean
        Get
            Return Not _prepagosDecididos AndAlso prepagosPendientes > 0D AndAlso reembolso > 0D
        End Get
    End Property

    Public ReadOnly Property AvisoPrepagos As String
        Get
            If Not HayAvisoPrepagos Then Return String.Empty
            Return $"El pedido tiene {prepagosPendientes:C} pagados por adelantado. El reembolso propuesto ({reembolso:C}) no los descuenta."
        End Get
    End Property

    ''' <summary>El botón junto al reembolso dice cuánto hay prepagado («Descontar 50,00 € prepagados»).</summary>
    Public ReadOnly Property TextoBotonPrepagos As String
        Get
            Return If(HayAvisoPrepagos, $"Descontar {prepagosPendientes:C} prepagados", String.Empty)
        End Get
    End Property

    Public ReadOnly Property VisibilidadAvisoPrepagos As Visibility
        Get
            Return If(HayAvisoPrepagos, Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property

    Public Property DescontarPrepagosCommand As RelayCommand

    Public Shared Function ReembolsoDescontandoPrepagos(reembolsoPropuesto As Decimal, prepagos As Decimal) As Decimal
        Return Math.Max(0D, reembolsoPropuesto - Math.Max(0D, prepagos))
    End Function

    Private Sub OnDescontarPrepagos()
        _prepagosDecididos = True
        reembolso = ReembolsoDescontandoPrepagos(reembolso, prepagosPendientes)
        NotificarAvisoPrepagos()
    End Sub

    ''' <summary>
    ''' NestoAPI#569: antes de crear la etiqueta, si sigue habiendo prepagos sin decidir, se pregunta una vez si se
    ''' descuentan del reembolso. Friend para probarlo sin pasar por toda la inserción.
    ''' </summary>
    Friend Sub DecidirPrepagosAntesDeInsertar()
        If Not HayAvisoPrepagos Then Return
        Dim quedaria As Decimal = ReembolsoDescontandoPrepagos(reembolso, prepagosPendientes)
        Dim descontar As Boolean = PreguntarDescontarPrepagos()
        _prepagosDecididos = True
        If descontar Then
            reembolso = quedaria
        End If
        NotificarAvisoPrepagos()
    End Sub

    ''' <summary>
    ''' NestoAPI#679: en el camino de siempre (sin InsertarEnvioPorApi), el mismo aviso que pide confirmar DesdePedido: si el
    ''' envío lleva reembolso y el pedido tiene enlaces de pago sin pagar, se pregunta. Lo dice la propuesta del servidor
    ''' (GET EnviosAgencias/Propuesta). Best-effort: si no se puede leer, se sigue como hasta ahora y queda en ELMAH.
    ''' False = el usuario no quiere seguir.
    ''' </summary>
    Friend Async Function ConfirmarEnlacesPagoPendientesAsync() As Task(Of Boolean)
        If pedidoSeleccionado Is Nothing OrElse reembolso <= 0D Then
            Return True
        End If
        Dim aviso As AvisoEnvioDesdePedidoDto
        Try
            aviso = Await _servicio.AvisoEnlacePagoPendienteDetalle(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.ConfirmarEnlacesPagoPendientes")
            Return True
        End Try
        If aviso Is Nothing OrElse String.IsNullOrWhiteSpace(aviso.Texto) Then
            Return True
        End If
        Return Await ResolverEnlacePagoPendienteAsync(aviso)
    End Function

    ''' <summary>Nesto#568: el aviso del enlace de pago pide consultar a Administración, o ya hay una consulta abierta.</summary>
    Friend Shared Function EsAvisoConsultaReembolso(aviso As AvisoEnvioDesdePedidoDto) As Boolean
        Return aviso IsNot Nothing AndAlso
            (aviso.Codigo = ConsultaReembolso.AVISO_CONSULTA_ABIERTA OrElse
             (aviso.Codigo = ContratoEnvioDesdePedido.AVISO_ENLACE_PAGO_PENDIENTE AndAlso
              String.Equals(aviso.Accion?.Trim(), ConsultaReembolso.ACCION_CONSULTAR_ADMINISTRACION, StringComparison.OrdinalIgnoreCase)))
    End Function

    ''' <summary>
    ''' Nesto#568 (NestoAPI#734): el almacén no sabe si cobrar un pedido contra reembolso que tiene enlaces de pago pendientes.
    ''' <list type="bullet">
    ''' <item>Con una consulta abierta (Bloqueante): se dice y no se tramita.</item>
    ''' <item>Con la acción «ConsultarAdministracion»: en vez de sí/no, «Retener y consultar a Administración» (POST
    ''' …/ConsultaReembolso, que retiene el pedido y avisa a Administración) o «No tramitar ahora». En los dos casos no se
    ''' sigue con este pedido.</item>
    ''' <item>Sin acción (API de antes): el sí/no de siempre (True = seguir).</item>
    ''' </list>
    ''' Cuando no se sigue y ya se ha dicho por qué, lanza <see cref="EnvioNoTramitadoException"/> (sin más mensajes).
    ''' </summary>
    Friend Async Function ResolverEnlacePagoPendienteAsync(aviso As AvisoEnvioDesdePedidoDto) As Task(Of Boolean)
        If aviso Is Nothing Then
            Return True
        End If
        If aviso.Codigo = ConsultaReembolso.AVISO_CONSULTA_ABIERTA OrElse aviso.Tipo = ConsultaReembolso.TIPO_BLOQUEANTE Then
            _dialogService.ShowNotification(ConsultaReembolso.TITULO, aviso.Texto)
            Throw New EnvioNoTramitadoException(aviso.Texto)
        End If
        If Not EsAvisoConsultaReembolso(aviso) Then
            Return _dialogService.ShowConfirmationAnswer(TituloPendienteEnvio(ContratoEnvioDesdePedido.AVISO_ENLACE_PAGO_PENDIENTE),
                $"{aviso.Texto}{vbCrLf}{vbCrLf}¿Desea continuar?")
        End If
        Dim pregunta As String = $"{aviso.Texto}{vbCrLf}{vbCrLf}Si no sabe si cobrarlo, retenga el pedido y pregunte a Administración si sale con o sin reembolso: " &
            "el pedido no saldrá hasta que contesten y la respuesta le llegará a la campana."
        If Not ConfirmacionConBotones.Preguntar(_dialogService, ConsultaReembolso.TITULO, pregunta,
                                                ConsultaReembolso.TEXTO_BOTON_CONSULTAR, ConsultaReembolso.TEXTO_BOTON_CANCELAR) Then
            Throw New EnvioNoTramitadoException("No se ha tramitado el envío.")
        End If
        Dim numero As Integer = pedidoSeleccionado.Número
        Try
            Dim respuesta As RespuestaConsultaReembolsoModel = Await _servicio.ConsultarReembolsoAdministracion(pedidoSeleccionado.Empresa, numero, Nothing)
            _dialogService.ShowNotification(ConsultaReembolso.TITULO, ConsultaReembolso.TextoConsultaEnviada(respuesta, numero))
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        End Try
        Throw New EnvioNoTramitadoException("Pedido retenido a la espera de Administración.")
    End Function

    Friend Const PREGUNTA_REEMBOLSO_NOTA As String = "Nota de entrega: reembolso 0. ¿Hay que cobrar algo?"
    Friend Const TEXTO_PONER_REEMBOLSO_NOTA As String = "Ponga en el reembolso lo que hay que cobrar y vuelva a insertar el envío."

    ''' <summary>
    ''' Nesto#586 / NestoAPI#765 (decisión 7 de #755): una nota de entrega no lleva importes y su envío sale con reembolso 0. Antes
    ''' de montarlo se pregunta si hay que cobrar algo: «Sí» para el envío (se pone el reembolso a mano), «No» sigue con 0.
    ''' True = seguir.
    ''' </summary>
    Friend Function ConfirmarReembolsoNotaEntrega() As Boolean
        If pedidoSeleccionado Is Nothing OrElse Not pedidoSeleccionado.NotaEntrega OrElse reembolso <> 0D Then
            Return True
        End If
        Return Not _dialogService.ShowConfirmationAnswer("Nota de entrega", PREGUNTA_REEMBOLSO_NOTA)
    End Function

    ''' <summary>
    ''' NestoAPI#686 (pedido 928220): en el camino de siempre, si el envío sale SIN reembolso porque el pedido es al contado con
    ''' «Mantener junto» y aún le quedan líneas pendientes, se pregunta (antes salía en silencio y lo de ese envío se quedaba
    ''' sin cobrar). Lo dice GET PedidosVenta/AvisoReembolso, que además lo deja en ELMAH. Best-effort: si no se puede leer,
    ''' se sigue como hasta ahora y queda en ELMAH. False = el usuario no quiere seguir.
    ''' </summary>
    Friend Async Function ConfirmarContadoMantenerJuntoAsync() As Task(Of Boolean)
        If pedidoSeleccionado Is Nothing OrElse reembolso > 0D Then
            Return True
        End If
        Dim texto As String
        Try
            texto = Await _servicio.AvisoContadoMantenerJunto(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.ConfirmarContadoMantenerJunto")
            Return True
        End Try
        If String.IsNullOrWhiteSpace(texto) Then
            Return True
        End If
        Return _dialogService.ShowConfirmationAnswer(TituloPendienteEnvio(ContratoEnvioDesdePedido.AVISO_CONTADO_MANTENER_JUNTO),
            $"{texto}{vbCrLf}{vbCrLf}¿Desea continuar?")
    End Function

    ''' <summary>NestoAPI#569 (y NestoAPI#595, cuando lo pide el servidor): ¿se descuentan los prepagos del reembolso?</summary>
    Private Function PreguntarDescontarPrepagos() As Boolean
        Dim quedaria As Decimal = ReembolsoDescontandoPrepagos(reembolso, prepagosPendientes)
        Return _dialogService.ShowConfirmationAnswer("Prepago del pedido",
            $"El pedido tiene {prepagosPendientes:C} ya pagados por adelantado y la etiqueta lleva {reembolso:C} de reembolso.{Environment.NewLine}{Environment.NewLine}" &
            $"¿Descontar los {prepagosPendientes:C} del reembolso? Quedaría en {quedaria:C}.")
    End Function

    Private Sub NotificarAvisoPrepagos()
        OnPropertyChanged(NameOf(HayAvisoPrepagos))
        OnPropertyChanged(NameOf(AvisoPrepagos))
        OnPropertyChanged(NameOf(VisibilidadAvisoPrepagos))
        OnPropertyChanged(NameOf(TextoBotonPrepagos))
        DescontarPrepagosCommand?.NotifyCanExecuteChanged()
    End Sub

    Private _importeAsegurado As Decimal
    Public Property importeAsegurado As Decimal
        Get
            Return _importeAsegurado
        End Get
        Set(value As Decimal)
            Dim unused = SetProperty(_importeAsegurado, value)
        End Set
    End Property

    Private _bultos As Integer
    Public Property bultos As Integer
        Get
            Return _bultos
        End Get
        Set(value As Integer)
            Dim unused = SetProperty(_bultos, value)
        End Set
    End Property

    ' Nesto#507: los bultos que el mozo hizo en el packing de Ariadna para el pedido seleccionado.
    Private _bultosAriadna As New List(Of BultoAriadna)
    Public Property BultosAriadna As List(Of BultoAriadna)
        Get
            Return _bultosAriadna
        End Get
        Set(value As List(Of BultoAriadna))
            Dim unused = SetProperty(_bultosAriadna, If(value, New List(Of BultoAriadna)))
            OnPropertyChanged(NameOf(TextoBultosAriadna))
            OnPropertyChanged(NameOf(VisibilidadBultosAriadna))
            VerFotosBultosAriadnaCommand?.NotifyCanExecuteChanged()
        End Set
    End Property

    Public ReadOnly Property TextoBultosAriadna As String
        Get
            Return PropuestaBultosAriadna.Texto(BultosAriadna)
        End Get
    End Property

    Public ReadOnly Property VisibilidadBultosAriadna As Visibility
        Get
            Return If(BultosAriadna.Any(), Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property

    Private _peso As Decimal
    Public Property Peso As Decimal
        Get
            Return _peso
        End Get
        Set(value As Decimal)
            If SetProperty(_peso, value) Then
                ' ELMAH 09/11/26 (envío 250600 y otros cinco, sugerencia 906): si el pedido tiene un envío pendiente, la agencia
                ' es la de ese envío (como al abrir el pedido). Teclear el peso no vuelve a proponer otra: si no, la pantalla
                ' saltaba a la más barata, el retorno pasaba al defecto de esa agencia y se perdía el del pendiente.
                If TieneEnvioPendienteElPedidoActual() Then Return
                Dim agenciaConfigurar = ConfigurarAgenciaPedido()
                If Not IsNothing(agenciaConfigurar) Then
                    agenciaSeleccionada = listaAgencias.Single(Function(a) a.Numero = agenciaConfigurar.Numero)
                End If
            End If
        End Set
    End Property

    ''' <summary>El pedido de la pantalla tiene un envío pendiente (etiqueta creada por la tienda online, NestoApp o al grabar el pedido).</summary>
    Friend Function TieneEnvioPendienteElPedidoActual() As Boolean
        Return _envioPendienteDelPedido IsNot Nothing AndAlso pedidoSeleccionado IsNot Nothing AndAlso
            _envioPendienteDelPedido.Pedido.HasValue AndAlso _envioPendienteDelPedido.Pedido.Value = pedidoSeleccionado.Número
    End Function

    Private _costeEnvio As Decimal
    Public Property CosteEnvio As Decimal
        Get
            Return _costeEnvio
        End Get
        Set(value As Decimal)
            Dim unused = SetProperty(_costeEnvio, value)
        End Set
    End Property

    Private _mensajeError As String
    Public Property mensajeError As String
        Get
            Return _mensajeError
        End Get
        Set(value As String)
            Dim unused = SetProperty(_mensajeError, value)
        End Set
    End Property

    Private _listaServicios As ObservableCollection(Of ITarifaAgencia)
    Public Property listaServicios As ObservableCollection(Of ITarifaAgencia)
        Get
            Return _listaServicios
        End Get
        Set(value As ObservableCollection(Of ITarifaAgencia))
            Dim unused = SetProperty(_listaServicios, value)
        End Set
    End Property

    Private _servicioActual As ITarifaAgencia
    Public Property servicioActual As ITarifaAgencia
        Get
            Return _servicioActual
        End Get
        Set(value As ITarifaAgencia)
            Dim unused = SetProperty(_servicioActual, value)
        End Set
    End Property

    Private _listaPaises As ObservableCollection(Of Pais)
    Public Property listaPaises() As ObservableCollection(Of Pais)
        Get
            Return _listaPaises
        End Get
        Set(ByVal value As ObservableCollection(Of Pais))
            Dim unused = SetProperty(_listaPaises, value)
        End Set
    End Property

    Private _paisActual As Pais
    Public Property paisActual() As Pais
        Get
            Return _paisActual
        End Get
        Set(ByVal value As Pais)
            If IsNothing(value) Then
                Return
            End If
            Dim unused = SetProperty(_paisActual, value)
            If _paisActual.Id <> agenciaEspecifica.paisDefecto AndAlso agenciaSeleccionada.Nombre <> Constantes.Agencias.AGENCIA_INTERNACIONAL Then
                agenciaSeleccionada = listaAgencias.Single(Function(a) a.Nombre = Constantes.Agencias.AGENCIA_INTERNACIONAL)
            End If
        End Set
    End Property

    Private _listaHorarios As ObservableCollection(Of tipoIdDescripcion)
    Public Property listaHorarios As ObservableCollection(Of tipoIdDescripcion)
        Get
            Return _listaHorarios
        End Get
        Set(value As ObservableCollection(Of tipoIdDescripcion))
            Dim unused = SetProperty(_listaHorarios, value)
        End Set
    End Property

    Private _horarioActual As tipoIdDescripcion
    Public Property horarioActual As tipoIdDescripcion
        Get
            Return _horarioActual
        End Get
        Set(value As tipoIdDescripcion)
            Dim unused = SetProperty(_horarioActual, value)
        End Set
    End Property

    Private _nombreEnvio As String
    Public Property nombreEnvio As String
        Get
            Return _nombreEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_nombreEnvio, value)
        End Set
    End Property

    Private _direccionEnvio As String
    Public Property direccionEnvio As String
        Get
            Return _direccionEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_direccionEnvio, value)
        End Set
    End Property

    Private _poblacionEnvio As String
    Public Property poblacionEnvio As String
        Get
            Return _poblacionEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_poblacionEnvio, value)
        End Set
    End Property

    Private _provinciaEnvio As String
    Public Property provinciaEnvio As String
        Get
            Return _provinciaEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_provinciaEnvio, value)
        End Set
    End Property

    Private _codPostalEnvio As String
    Public Property codPostalEnvio As String
        Get
            Return _codPostalEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_codPostalEnvio, value)
        End Set
    End Property

    Private _telefonoEnvio As String
    Public Property telefonoEnvio As String
        Get
            Return _telefonoEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_telefonoEnvio, value)
        End Set
    End Property

    Private _movilEnvio As String
    Public Property movilEnvio As String
        Get
            Return _movilEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_movilEnvio, value)
        End Set
    End Property

    Private _correoEnvio As String
    Public Property correoEnvio As String
        Get
            Return _correoEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_correoEnvio, value)
        End Set
    End Property

    Private _observacionesEnvio As String
    Public Property observacionesEnvio As String
        Get
            Return _observacionesEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_observacionesEnvio, value)
        End Set
    End Property

    Private _attEnvio As String
    Public Property attEnvio As String
        Get
            Return _attEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_attEnvio, value)
        End Set
    End Property

    Private _fechaEnvio As Date
    Public Property fechaEnvio As Date
        Get
            Return _fechaEnvio
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaEnvio, value)
        End Set
    End Property

    Private _enlaceSeguimientoEnvio As String
    Public Property EnlaceSeguimientoEnvio As String
        Get
            Return _enlaceSeguimientoEnvio
        End Get
        Set(value As String)
            Dim unused = SetProperty(_enlaceSeguimientoEnvio, value)
            AbrirEnlaceSeguimientoCommand.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _envioActual As EnviosAgencia
    Public Property envioActual As EnviosAgencia
        Get
            Return _envioActual
        End Get
        Set(value As EnviosAgencia)
            Dim unused = SetProperty(_envioActual, value)

            Try
                estadoEnvioCargado = Nothing
                mensajeError = ""
                Dim agenciaEnvio As AgenciasTransporte = Nothing
                If Not IsNothing(envioActual) AndAlso Not IsNothing(envioActual.Agencia) Then
                    agenciaEnvio = _servicio.CargarAgencia(envioActual.Agencia)
                End If

                If IsNothing(clienteFiltro) AndAlso Not IsNothing(envioActual) AndAlso Not IsNothing(agenciaEnvio) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso agenciaSeleccionada.Numero <> agenciaEnvio.Numero Then
                    agenciaSeleccionada = agenciaEnvio
                End If

                If Not IsNothing(cmdCargarEstado) Then
                    cmdCargarEstado.NotifyCanExecuteChanged()
                End If

                If Not IsNothing(cmdActualizarSeguimiento) Then
                    cmdActualizarSeguimiento.NotifyCanExecuteChanged()
                End If
                DarPorCerradoCommand?.NotifyCanExecuteChanged()
                OnPropertyChanged(NameOf(MotivoNoDarPorCerrado)) ' Carlos 20/11/26
                AnadirNotaEnvioCommand?.NotifyCanExecuteChanged() ' Carlos 20/11/26
                AnularRecogidaCommand?.NotifyCanExecuteChanged() ' Carlos 20/11/26
                VerPruebaEntregaCommand?.NotifyCanExecuteChanged() ' Nesto#571
                AnularEnvioRepartoPropioCommand?.NotifyCanExecuteChanged() ' Novedades 1162
                OnPropertyChanged(NameOf(MostrarDarPorEntregadoReparto)) ' Sugerencia 1560
                DarPorEntregadoRepartoCommand?.NotifyCanExecuteChanged()
                NotificarIncidentadoSeleccionado() ' Sugerencia 1552
                NotificarEnvioPerdido() ' Envío perdido por la agencia (17/12/26)

                ' Nesto#418/#422: el menú contextual de copiar depende del envío seleccionado.
                If Not IsNothing(CopiarNumeroPedidoCommand) Then
                    CopiarNumeroPedidoCommand.NotifyCanExecuteChanged()
                End If
                CopiarNumeroEnvioCommand?.NotifyCanExecuteChanged()
                CopiarEnvioCompletoCommand?.NotifyCanExecuteChanged()

                ' Nesto#407: el enlace de seguimiento se calcula SIEMPRE (también en Incidentados,
                ' donde listaTiposRetorno no está cargada porque ActualizarListas solo corre en las
                ' otras pestañas) y con la agencia DEL ENVÍO, no la seleccionada (las listas mixtas
                ' de #387 pueden no coincidir). No depende de listaTiposRetorno: son cosas
                ' independientes.
                EnlaceSeguimientoEnvio = CalcularEnlaceSeguimiento(envioActual, ResolverAgenciaDelEnvio(agenciaEnvio))
                ' Nesto#573: el enlace del reparto propio va firmado con una clave que solo tiene la API (NestoAPI#744):
                ' se le pide sin bloquear y, si no contesta, el botón se queda desactivado como antes.
                If String.IsNullOrEmpty(EnlaceSeguimientoEnvio) AndAlso EsRepartoPropio(envioActual) AndAlso envioActual.Numero > 0 Then
                    CargaEnlaceSeguimiento = CargarEnlaceSeguimientoDesdeApiAsync(envioActual.Numero)
                End If
                ' Nesto#625 (NestoAPI#726): qué se le puede pedir a la agencia sobre el envío (parar, retorno, fecha, dirección)
                CargaGestiones = CargarGestionesAsync(envioActual)

                If Not IsNothing(envioActual) AndAlso Not IsNothing(listaTiposRetorno) Then
                    reembolsoModificar = envioActual.Reembolso
                    retornoModificar = (From l In listaTiposRetorno Where l.id = envioActual.Retorno).FirstOrDefault
                    estadoModificar = envioActual.Estado
                    fechaEntregaModificar = envioActual.FechaEntrega
                    listaHistoriaEnvio = _servicio.CargarListaHistoriaEnvio(envioActual.Numero)
                Else
                    listaHistoriaEnvio = Nothing
                End If

                If Not IsNothing(cmdModificarEnvio) Then
                    cmdModificarEnvio.NotifyCanExecuteChanged()
                End If

                If Not IsNothing(cmdRehusarEnvio) Then
                    cmdRehusarEnvio.NotifyCanExecuteChanged()
                End If

                OnPropertyChanged(NameOf(sePuedeModificarReembolso))
                OnPropertyChanged(NameOf(sePuedeModificarEstado))
                OnPropertyChanged(NameOf(agenciaSeleccionada))
            Catch ex As Exception
                Return
            End Try
            cmdModificar.NotifyCanExecuteChanged()
            cmdPegarCodigoBarras?.NotifyCanExecuteChanged()
        End Set
    End Property

    ''' <summary>
    ''' Nesto#407: enlace de seguimiento de un envío calculado con SU agencia, con guardas
    ''' defensivas: cualquier fallo devuelve cadena vacía (botón desactivado) sin romper el setter.
    ''' </summary>
    Public Shared Function CalcularEnlaceSeguimiento(envio As EnviosAgencia, agencia As IAgencia) As String
        If envio Is Nothing Then
            Return String.Empty
        End If
        If agencia Is Nothing Then
            Return EnlaceSeguimientoAgenciaRetirada(envio)
        End If
        Try
            Return If(agencia.EnlaceSeguimiento(envio), String.Empty)
        Catch
            Return String.Empty
        End Try
    End Function

    ''' <summary>Nesto#573: la última petición del enlace de seguimiento a la API (para esperarla en los tests).</summary>
    Friend Property CargaEnlaceSeguimiento As Task = Task.CompletedTask

    ''' <summary>
    ''' Nesto#573 (NestoAPI#748): pide a la API el enlace de seguimiento del envío y lo pone en EnlaceSeguimientoEnvio si
    ''' el usuario sigue en ese envío (si ya ha cambiado de fila, la respuesta tardía no pisa el enlace del otro). Si la API
    ''' falla, no está publicada o no hay enlace, no cambia nada: el botón sigue desactivado y no salta ningún error.
    ''' </summary>
    Friend Async Function CargarEnlaceSeguimientoDesdeApiAsync(numeroEnvio As Integer) As Task
        Dim url As String
        Try
            url = Await _servicio.LeerEnlaceSeguimiento(numeroEnvio)
        Catch
            Return
        End Try
        If String.IsNullOrWhiteSpace(url) OrElse envioActual Is Nothing OrElse envioActual.Numero <> numeroEnvio Then
            Return
        End If
        EnlaceSeguimientoEnvio = url
    End Function

    ''' <summary>NestoAPI#595 (20/10/26): Correos Express (agencia 8) ya no tiene clase en Nesto.</summary>
    Public Const AGENCIA_CORREOS_EXPRESS_RETIRADA As Integer = 8

    ''' <summary>
    ''' NestoAPI#595 (20/10/26): el enlace de seguimiento de los envíos antiguos de una agencia que ya no
    ''' tiene clase en Nesto. Solo Correos Express (el mismo enlace que daba AgenciaCorreosExpress); el
    ''' resto, vacío, como hasta ahora.
    ''' </summary>
    Public Shared Function EnlaceSeguimientoAgenciaRetirada(envio As EnviosAgencia) As String
        If envio Is Nothing OrElse envio.Agencia <> AGENCIA_CORREOS_EXPRESS_RETIRADA OrElse String.IsNullOrWhiteSpace(envio.CodigoBarras) Then
            Return String.Empty
        End If
        Return "https://s.correosexpress.com/c?n=" + envio.CodigoBarras.Trim()
    End Function

    ' Nesto#407: resuelve la IAgencia del ENVÍO (no la seleccionada) a partir de su fila de
    ' AgenciasTransporte. Nothing si no se puede resolver (agencia sin integración, etc.).
    Private Function ResolverAgenciaDelEnvio(agenciaEnvio As AgenciasTransporte) As IAgencia
        If agenciaEnvio Is Nothing OrElse String.IsNullOrWhiteSpace(agenciaEnvio.Nombre) Then
            Return Nothing
        End If
        Dim creadorAgencia As Func(Of IAgencia) = Nothing
        If Not factory.TryGetValue(agenciaEnvio.Nombre.Trim(), creadorAgencia) Then
            Return Nothing
        End If
        Try
            Return creadorAgencia.Invoke()
        Catch
            Return Nothing
        End Try
    End Function

    Private Function CalcularZonaEnvio(codigoPostal As String) As ZonasEnvioAgencia
        codigoPostal = codigoPostal.Trim()
        ' Comprobar si es código postal de Portugal (NNNN-NNN; separador opcional: guion, espacio o junto)
        Dim regex As New Regex("^\d{4}[ -]?\d{3}$")
        If regex.IsMatch(codigoPostal) Then
            Return ZonasEnvioAgencia.Portugal
        End If

        If codigoPostal.Length <> 5 OrElse codigoPostal = "EXTER" Then
            Return ZonasEnvioAgencia.Extranjero
        End If

        Dim codigosMallorcaMayores() As String = {
            "07001", "07002", "07003", "07004", "07005", "07006", "07007", "07008", "07009", "07010",
            "07011", "07012", "07013", "07014", "07015", "07070", "07071", "07080", "07120", "07121",
            "07122", "07198", "07199", "07600", "07610", "07611", "07710"
        }
        Dim codigosCanariasMayores() As String = {
            "38001", "38002", "38003", "38004", "38005", "38006", "38007", "38008", "38009", "38010",
            "38070", "38071", "38080", "38111", "38150", "38170",
            "35001", "35002", "35003", "35004", "35005", "35006", "35007", "35008", "35009", "35010",
            "35011", "35012", "35013", "35014", "35015", "35016", "35017", "35018", "35019", "35070",
            "35071", "35080", "35220", "35229"
        }
        If codigoPostal.StartsWith("28") Then
            Return ZonasEnvioAgencia.Provincial
        ElseIf codigoPostal.StartsWith("07") And Not codigosMallorcaMayores.Contains(codigoPostal) Then
            Return ZonasEnvioAgencia.BalearesMenores
        ElseIf codigosMallorcaMayores.Contains(codigoPostal) Then
            Return ZonasEnvioAgencia.BalearesMayores
        ElseIf (codigoPostal.StartsWith("35") OrElse codigoPostal.StartsWith("38")) And Not codigosCanariasMayores.Contains(codigoPostal) Then
            Return ZonasEnvioAgencia.CanariasMenores
        ElseIf codigosCanariasMayores.Contains(codigoPostal) Then
            Return ZonasEnvioAgencia.CanariasMayores
        Else
            Return ZonasEnvioAgencia.Peninsular
        End If
    End Function

    Private _envioPendienteSeleccionado As EnvioAgenciaWrapper
    Public Property EnvioPendienteSeleccionado() As EnvioAgenciaWrapper
        Get
            Return _envioPendienteSeleccionado
        End Get
        Set(ByVal value As EnvioAgenciaWrapper)
            ' 28/09/26 (envío 249165): primero se pone la pantalla en la agencia del pendiente y
            ' DESPUÉS se avisa a la vista del cambio de envío, para que los desplegables de servicio,
            ' horario y retorno reciban el envío con las listas de SU agencia y no con las de la
            ' agencia anterior.
            _envioPendienteSeleccionado = value
            _estaCambiandoDePedido = True
            Try
                If Not IsNothing(value) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso value.Agencia <> agenciaSeleccionada.Numero Then
                    ' Solo se cambia la empresa si es OTRA: reasignarla recarga las agencias y lanza el
                    ' comparador del pedido de la pestaña Pedidos. Y se compara sin el relleno del
                    ' char(3) ("1" = "1  "): con el "=" pelado el Single lanzaba aquí dentro.
                    If IsNothing(empresaSeleccionada) OrElse Not MismaEmpresa(empresaSeleccionada.Número, value.Empresa) Then
                        Dim empresaEnvio = listaEmpresas?.FirstOrDefault(Function(e) MismaEmpresa(e.Número, value.Empresa))
                        If Not IsNothing(empresaEnvio) Then
                            empresaSeleccionada = empresaEnvio
                        End If
                    End If
                    Dim agenciaEnvio = listaAgencias?.FirstOrDefault(Function(a) a.Numero = value.Agencia)
                    If Not IsNothing(agenciaEnvio) Then
                        agenciaSeleccionada = agenciaEnvio
                    End If
                End If
                AvisarSiElPendienteNoEncajaEnSuAgencia(value)
            Finally
                _estaCambiandoDePedido = False
            End Try
            OnPropertyChanged(NameOf(EnvioPendienteSeleccionado))
            OnPropertyChanged(NameOf(HayUnEnvioPendienteSeleccionado))
            ActualizarEstadoComandos()
        End Set
    End Property

    ' Empresa es char(3): la misma empresa puede llegar como "1" o como "1  " según de dónde venga.
    Private Shared Function MismaEmpresa(una As String, otra As String) As Boolean
        Return String.Equals(If(una, String.Empty).Trim(), If(otra, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    Private _avisoPendienteCorregido As String

    ' 28/09/26: al PINCHAR un pendiente no se pisan sus valores guardados. La única excepción es un
    ' pendiente cuyo SERVICIO no existe en su agencia (el 249165: GLS con el servicio 48 y el
    ' horario 0 de CTT), que arrastra los valores de otra agencia. Dejarlo tal cual son desplegables
    ' en blanco que nadie ve, así que lo que no existe en la agencia pasa a su defecto, el envío
    ' queda pendiente de guardar y se avisa arriba en rojo, para que quien lo mire decida y guarde.
    ' El servicio 0 NO cuenta: es «sin elegir», lo dejan así la tienda online y NestoApp en CTT e
    ' Innovatrans (unos 200 envíos desde agosto) y al imprimir se resuelve al de la pantalla.
    Private Sub AvisarSiElPendienteNoEncajaEnSuAgencia(envio As EnvioAgenciaWrapper)
        Dim aviso As String = Nothing
        If Not IsNothing(envio) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso envio.Agencia = agenciaSeleccionada.Numero AndAlso
                envio.Servicio <> 0 AndAlso Not IsNothing(listaServicios) AndAlso listaServicios.Any() AndAlso
                Not listaServicios.Any(Function(s) s.ServicioId = envio.Servicio) Then
            Dim corregidos = AjustarPendienteALasListasDeLaAgencia(envio, incluirPais:=False)
            If corregidos.Any() Then
                envio.TieneCambios = True
                Dim varios As Boolean = corregidos.Count > 1
                aviso = $"El envío {envio.Numero} tenía {String.Join(" y ", corregidos)}, que no {If(varios, "existen", "existe")} en {agenciaSeleccionada.Nombre?.Trim()}: " &
                    $"se {If(varios, "han puesto los", "ha puesto el")} de por defecto. Revíselo y guarde."
            End If
        End If
        If Not IsNothing(aviso) Then
            mensajeError = aviso
        ElseIf Not String.IsNullOrEmpty(_avisoPendienteCorregido) AndAlso mensajeError = _avisoPendienteCorregido Then
            mensajeError = String.Empty
        End If
        _avisoPendienteCorregido = aviso
    End Sub

    ' Deja el servicio, el horario y el retorno (y el país, si se pide) del pendiente dentro de las
    ' listas de la agencia de la pantalla: lo que no existe en ellas pasa al defecto de la agencia y
    ' lo que existe se respeta. Devuelve lo que ha corregido, para el aviso.
    Private Function AjustarPendienteALasListasDeLaAgencia(envio As EnvioAgenciaWrapper, incluirPais As Boolean) As List(Of String)
        Dim corregidos As New List(Of String)
        If IsNothing(envio) OrElse IsNothing(agenciaEspecifica) Then
            Return corregidos
        End If
        If Not IsNothing(listaServicios) AndAlso listaServicios.Any() AndAlso Not listaServicios.Any(Function(s) s.ServicioId = envio.Servicio) Then
            corregidos.Add($"el servicio {envio.Servicio}")
            envio.Servicio = agenciaEspecifica.ServicioDefecto
        End If
        If Not IsNothing(listaHorarios) AndAlso listaHorarios.Any() AndAlso Not listaHorarios.Any(Function(h) h.id = envio.Horario) Then
            corregidos.Add($"el horario {envio.Horario}")
            envio.Horario = agenciaEspecifica.HorarioDefecto
        End If
        If Not IsNothing(listaTiposRetorno) AndAlso listaTiposRetorno.Any() AndAlso Not listaTiposRetorno.Any(Function(r) r.id = envio.Retorno) Then
            corregidos.Add($"el retorno {envio.Retorno}")
            envio.Retorno = agenciaEspecifica.retornoSinRetorno
        End If
        If incluirPais AndAlso Not IsNothing(listaPaises) AndAlso listaPaises.Any() AndAlso Not listaPaises.Any(Function(p) p.Id = envio.Pais) Then
            corregidos.Add($"el país {envio.Pais}")
            envio.Pais = agenciaEspecifica.paisDefecto
        End If
        Return corregidos
    End Function

    Private _listaEnvios As ObservableCollection(Of EnviosAgencia)
    Public Property listaEnvios As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaEnvios
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaEnvios, value)
        End Set
    End Property

    Private _fechaFiltro As Date
    Public Property fechaFiltro As Date
        Get
            Return _fechaFiltro
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaFiltro, value)
            listaEnviosTramitados = _servicio.CargarListaEnviosTramitadosPorFecha(empresaSeleccionada.Número, fechaFiltro)
            If PestannaNombre = Pestannas.TRAMITADOS Then
                envioActual = listaEnviosTramitados.FirstOrDefault(Function(e) e.Agencia = agenciaSeleccionada.Numero)
                If IsNothing(envioActual) Then
                    envioActual = listaEnviosTramitados.FirstOrDefault()
                End If
            End If
        End Set
    End Property

    Private _clienteFiltro As String
    Public Property clienteFiltro As String
        Get
            Return _clienteFiltro
        End Get
        Set(value As String)
            Dim unused = SetProperty(_clienteFiltro, value)
            listaEnviosTramitados = _servicio.CargarListaEnviosTramitadosPorCliente(empresaSeleccionada.Número, clienteFiltro)
            If PestannaNombre = Pestannas.TRAMITADOS Then
                envioActual = listaEnviosTramitados.FirstOrDefault
            End If
        End Set
    End Property

    Private _nombreFiltro As String
    Public Property nombreFiltro As String
        Get
            Return _nombreFiltro
        End Get
        Set(value As String)
            Dim unused = SetProperty(_nombreFiltro, value)
            listaEnviosTramitados = If(String.IsNullOrEmpty(nombreFiltro),
                _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro),
                _servicio.CargarListaEnviosTramitadosPorNombre(empresaSeleccionada.Número, nombreFiltro))
            envioActual = listaEnviosTramitados.FirstOrDefault
        End Set
    End Property

    Private _numeroPedido As String
    Public Property numeroPedido As String
        Get
            Return _numeroPedido
        End Get
        Set(value As String)
            Dim unused3 = SetProperty(_numeroPedido, value)
            Dim pedidoAnterior As PedidoAgenciaModel
            pedidoAnterior = pedidoSeleccionado
            Dim pedidoNumerico As Integer
            If Integer.TryParse(numeroPedido, pedidoNumerico) Then ' si el pedido es numérico
                Dim pedidoBuscado As PedidoAgenciaModel = _servicio.LeerPedidoParaAgenciaPorNumero(pedidoNumerico, False)
                pedidoSeleccionado = If(IsNothing(pedidoBuscado) OrElse IsNothing(pedidoBuscado.Empresa),
                    _servicio.LeerPedidoParaAgenciaPorNumero(pedidoNumerico, True),
                    pedidoBuscado)
            Else ' si no es numérico (es una factura, lo tratamos como un cobro)
                pedidoSeleccionado = CalcularPedidoTexto(numeroPedido)
                ' Carlos 22/09/15: para que permita meter los que solo llevan contra reembolso
                'If IsNothing(agenciaEspecifica) AndAlso IsNothing(empresaSeleccionada) Then
                '    agenciaSeleccionada = DbContext.AgenciasTransporte.OrderByDescending(Function(o) o.Numero).FirstOrDefault(Function(a) a.Empresa = pedidoSeleccionado.Empresa)
                'End If
                If Not IsNothing(pedidoSeleccionado) AndAlso Not IsNothing(agenciaEspecifica) Then
                    PonerRetornoActual((From s In listaTiposRetorno Where s.id = agenciaEspecifica.retornoSoloCobros).FirstOrDefault, "solo cobros")
                    servicioActual = (From s In listaServicios Where s.ServicioId = agenciaEspecifica.servicioSoloCobros).FirstOrDefault
                    horarioActual = (From s In listaHorarios Where s.id = agenciaEspecifica.horarioSoloCobros).FirstOrDefault
                    paisActual = (From s In listaPaises Where s.Id = agenciaEspecifica.paisDefecto).SingleOrDefault
                    bultos = 0
                    Dim unused2 = SetProperty(_numeroPedido, pedidoSeleccionado.Número.ToString)
                End If
            End If
            If IsNothing(pedidoSeleccionado) OrElse IsNothing(pedidoSeleccionado.Clientes) Then
                If IsNothing(pedidoAnterior) Then
                    Dim unused1 = SetProperty(_numeroPedido, "36") 'ñapa a arreglar cuando esté inspirado
                Else
                    pedidoSeleccionado = pedidoAnterior
                    Dim unused = SetProperty(_numeroPedido, pedidoAnterior.Número.ToString)
                End If
            End If

            If Not IsNothing(pedidoAnterior) AndAlso Not IsNothing(pedidoSeleccionado) AndAlso pedidoSeleccionado.Empresa <> pedidoAnterior.Empresa Then
                empresaSeleccionada = listaEmpresas.Single(Function(e) e.Número = pedidoSeleccionado.Empresa)
            End If

            'Dim agenciaNueva As AgenciasTransporte = (From a In DbContext.AgenciasTransporte Where a.Ruta = pedidoSeleccionado.Ruta).FirstOrDefault
            OnPropertyChanged(NameOf(empresaSeleccionada))
            OnPropertyChanged(NameOf(agenciaSeleccionada))
        End Set
    End Property

    ' Nesto#340 (A3): los dos caminos van ya por la API. El segundo sustituye a
    ' CargarClientePorUnDato + navegar cliente.CabPedidoVta, que hacia lazy loading sobre un
    ' DbContext ya cerrado y lanzaba ObjectDisposedException justo cuando SI encontraba cliente.
    Private Function CalcularPedidoTexto(numeroPedido As String) As PedidoAgenciaModel
        Dim pedidoEncontrado As PedidoAgenciaModel = _servicio.LeerPedidoParaAgenciaPorFactura(numeroPedido)

        If Not IsNothing(pedidoEncontrado) Then
            Return pedidoEncontrado
        End If

        Return _servicio.LeerPedidoParaAgenciaPorTextoCliente(empresaSeleccionada.Número, numeroPedido)
    End Function


    Private Sub RecargarPendientes()
        Dim listaNueva As IEnumerable(Of EnvioAgenciaWrapper) = _servicio.CargarListaPendientes()
        If Not IsNothing(listaPendientes) Then
            listaPendientes.Clear()
        Else
            listaPendientes = New ObservableCollection(Of EnvioAgenciaWrapper)
        End If

        For Each envio In If(listaNueva, Enumerable.Empty(Of EnvioAgenciaWrapper)())
            AddHandler envio.PropertyChanged, New PropertyChangedEventHandler(AddressOf EnvioPendienteSeleccionadoPropertyChangedEventHandler)
            listaPendientes.Add(envio)
        Next
        ' Circuito de devoluciones: el reenvío cuya caja acaba de volver y cuya etiqueta se imprime en Nesto
        Dim pendienteBuscado As EnvioAgenciaWrapper = If(PendienteASeleccionar.HasValue,
            listaPendientes.FirstOrDefault(Function(e) e IsNot Nothing AndAlso e.Numero = PendienteASeleccionar.Value), Nothing)
        If pendienteBuscado IsNot Nothing Then
            PendienteASeleccionar = Nothing
            EnvioPendienteSeleccionado = pendienteBuscado
        ElseIf listaPendientes.Count > 0 And IsNothing(EnvioPendienteSeleccionado) Then
            EnvioPendienteSeleccionado = listaPendientes.FirstOrDefault
        Else
            ActualizarEstadoComandos()
        End If
    End Sub

    Private _pestannaNombre As String
    Public Property PestannaNombre As String
        Get
            Return _pestannaNombre
        End Get
        Set(value As String)
            Dim unused = SetProperty(_pestannaNombre, value)
            If String.IsNullOrEmpty(value) Then
                Return
            End If
            If PestannaNombre = Pestannas.PEDIDOS Then
                numeroPedido = numeroPedido 'para que ejecute el código
            End If
            If PestannaNombre = Pestannas.PENDIENTES Then
                RecargarPendientes()
            End If
            If PestannaNombre = Pestannas.EN_CURSO AndAlso Not IsNothing(agenciaSeleccionada) Then
                ActualizarListas()
                listaEnvios = _servicio.CargarListaEnvios(agenciaSeleccionada.Numero)
            End If

            If PestannaNombre = Pestannas.REEMBOLSOS AndAlso Not IsNothing(empresaSeleccionada) Then
                listaReembolsos = _servicio.CargarListaReembolsos(empresaSeleccionada.Número, agenciaSeleccionada.Numero)
            End If

            If PestannaNombre = Pestannas.RETORNOS AndAlso Not IsNothing(empresaSeleccionada) Then
                listaRetornos = _servicio.CargarListaRetornos(empresaSeleccionada.Número, agenciaSeleccionada.Numero, agenciaEspecifica.retornoSinRetorno)
            End If
            If PestannaNombre = Pestannas.TRAMITADOS AndAlso Not IsNothing(empresaSeleccionada) Then
                listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
            End If
            ' #387: Incidentados = todos los Estado=3 de la empresa, sin filtro de fecha ni agencia.
            If PestannaNombre = Pestannas.INCIDENTADOS AndAlso Not IsNothing(empresaSeleccionada) Then
                Dim unusedIncidentados = CargarIncidentados() ' Sugerencia 1552: con lo apuntado para cuando llegue
            End If
            ' NestoAPI#699: Devueltos = devueltos e incidentados de 60 días con su decisión.
            If PestannaNombre = Pestannas.DEVUELTOS AndAlso Not IsNothing(empresaSeleccionada) Then
                Dim unusedDevueltos = CargarDevueltos()
            End If
            ' Nesto#468: Retrasados = tramitados sin estado terminal, de todas las empresas.
            If PestannaNombre = Pestannas.RETRASADOS Then
                CargarRetrasados()
            End If
            ' Envío perdido por la agencia (17/12/26): la reclamación de los perdidos
            If PestannaNombre = Pestannas.PERDIDOS Then
                AlEntrarEnPerdidos()
            End If
            NotificarEnvioPerdido()
        End Set
    End Property

    Private _PestañaSeleccionada As TabItem
    Public Property PestañaSeleccionada As TabItem
        Get
            Return _PestañaSeleccionada
        End Get
        Set(value As TabItem)
            Dim unused = SetProperty(_PestañaSeleccionada, value)
            PestannaNombre = If(IsNothing(value), String.Empty, value.Name)
        End Set
    End Property

    Private _listaEmpresas As ObservableCollection(Of Empresas)
    Public Property listaEmpresas As ObservableCollection(Of Empresas)
        Get
            Return _listaEmpresas
        End Get
        Set(value As ObservableCollection(Of Empresas))
            Dim unused = SetProperty(_listaEmpresas, value)
        End Set
    End Property

    Private _listaEnviosPedido As ObservableCollection(Of EnviosAgencia)
    Public Property listaEnviosPedido As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaEnviosPedido
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaEnviosPedido, value)
            If Not IsNothing(cmdCargarEstado) Then
                cmdCargarEstado.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _listaEnviosTramitados As ObservableCollection(Of EnviosAgencia)
    Public Property listaEnviosTramitados As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaEnviosTramitados
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaEnviosTramitados, value)
            OnPropertyChanged(NameOf(sePuedeModificarReembolso))
            OnPropertyChanged(NameOf(sePuedeModificarEstado))
            OnPropertyChanged(NameOf(etiquetaBultosTramitados))
            OnPropertyChanged(NameOf(CabeceraTramitados))
            cmdImprimirManifiesto.NotifyCanExecuteChanged()
        End Set
    End Property

    ''' <summary>
    ''' NestoAPI#516: cabecera de la pestaña Tramitados con cuántos están ya en reparto
    ''' («Tramitados (3 en reparto)»); sin ninguno, «Tramitados» a secas.
    ''' </summary>
    Public ReadOnly Property CabeceraTramitados As String
        Get
            Return TextoCabeceraTramitados(listaEnviosTramitados)
        End Get
    End Property

    Public Shared Function TextoCabeceraTramitados(envios As IEnumerable(Of EnviosAgencia)) As String
        Dim enReparto As Integer = If(envios Is Nothing, 0, envios.Count(Function(e) e IsNot Nothing AndAlso e.EnReparto))
        ' NestoAPI#880: los entregados con algún bulto de menos, para que se vean sin buscarlos
        Dim incompletos As Integer = If(envios Is Nothing, 0, envios.Count(Function(e) e IsNot Nothing AndAlso e.EntregaIncompleta))
        Dim partes As New List(Of String)
        If enReparto > 0 Then
            partes.Add($"{enReparto} en reparto")
        End If
        If incompletos > 0 Then
            partes.Add($"{incompletos} {If(incompletos = 1, "incompleto", "incompletos")}")
        End If
        Return If(partes.Count = 0, "Tramitados", $"Tramitados ({String.Join(", ", partes)})")
    End Function

    ' #387: todos los envíos que siguen incidentados (Estado=3), sin filtro de fecha ni de agencia.
    Private _listaIncidentados As ObservableCollection(Of EnviosAgencia)
    Public Property listaIncidentados As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaIncidentados
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            If _listaIncidentados IsNot Nothing Then
                RemoveHandler _listaIncidentados.CollectionChanged, AddressOf AlCambiarIncidentados
            End If
            Dim unused = SetProperty(_listaIncidentados, value)
            If _listaIncidentados IsNot Nothing Then
                AddHandler _listaIncidentados.CollectionChanged, AddressOf AlCambiarIncidentados
            End If
            ExportarIncidentadosExcelCommand?.NotifyCanExecuteChanged() ' Sugerencia 1694
        End Set
    End Property

    Private Sub AlCambiarIncidentados(sender As Object, e As Specialized.NotifyCollectionChangedEventArgs)
        ExportarIncidentadosExcelCommand?.NotifyCanExecuteChanged()
    End Sub

#Region "Sugerencia 1694: los incidentados en Excel"
    ' Aida (15/12/26): el botón «Excel» de la pestaña Incidentados guarda en .xlsx lo que se ve, con las mismas columnas y en el mismo
    ' orden que la rejilla, respetando su orden y su filtro. El fichero se hace en Nesto (LibroExcelSencillo), sin pedir nada a la API.

    Public Const FILTRO_EXCEL As String = "Libro de Excel (*.xlsx)|*.xlsx"

    ''' <summary>El diálogo de guardar (el mismo servicio que Facturae y Proyectos). Se sustituye en las pruebas.</summary>
    Friend Property GuardadorExcel As IGuardadorFicherosDescarga = New GuardadorFicherosDescarga()

    Public Property ExportarIncidentadosExcelCommand As RelayCommand

    Private Function CanExportarIncidentadosExcel() As Boolean
        Return listaIncidentados IsNot Nothing AndAlso listaIncidentados.Any()
    End Function

    Private Sub OnExportarIncidentadosExcel()
        Dim unused = ExportarIncidentadosExcel(Date.Today)
    End Sub

    ''' <summary>«Incidentados 2026-12-15.xlsx».</summary>
    Public Shared Function NombreExcelIncidentados(dia As Date) As String
        Return NombreExcel("Incidentados", dia)
    End Function

    ''' <summary>Las columnas de la rejilla, en su orden. «Al llegar» solo cuando la rejilla la enseña (la API da lo apuntado).</summary>
    Public Shared Function ColumnasExcelIncidentados(conAlLlegar As Boolean) As List(Of ColumnaExcel)
        Dim columnas As New List(Of ColumnaExcel) From {
            New ColumnaExcel("Agencia"),
            New ColumnaExcel("Fecha", TipoColumnaExcel.Fecha),
            New ColumnaExcel("Incidencia")
        }
        If conAlLlegar Then
            columnas.Add(New ColumnaExcel("Al llegar"))
        End If
        columnas.AddRange({
            New ColumnaExcel("Nº Cliente"),
            New ColumnaExcel("Contacto"),
            New ColumnaExcel("Pedido", TipoColumnaExcel.Numero),
            New ColumnaExcel("Nombre"),
            New ColumnaExcel("Dirección"),
            New ColumnaExcel("Población"),
            New ColumnaExcel("C.P."),
            New ColumnaExcel("Teléfono"),
            New ColumnaExcel("Nº Envío")
        })
        Return columnas
    End Function

    ''' <summary>Una fila del Excel con lo mismo que pinta la rejilla (la fecha sin hora, como allí; los textos sin los espacios de relleno).</summary>
    Public Shared Function FilaExcelIncidentado(envio As EnviosAgencia, conAlLlegar As Boolean) As Object()
        Dim fila As New List(Of Object) From {
            envio.AgenciasTransporte?.Nombre?.Trim(),
            envio.Fecha.Date,
            envio.DetalleEstado?.Trim()
        }
        If conAlLlegar Then
            fila.Add(envio.TextoAlLlegar?.Trim())
        End If
        fila.AddRange({
            envio.Cliente?.Trim(),
            envio.Contacto?.Trim(),
            If(envio.Pedido.HasValue, CObj(envio.Pedido.Value), Nothing),
            envio.Nombre?.Trim(),
            envio.Direccion?.Trim(),
            envio.Poblacion?.Trim(),
            envio.CodPostal?.Trim(),
            envio.Telefono?.Trim(),
            envio.CodigoBarras?.Trim()
        })
        Return fila.ToArray()
    End Function

    ''' <summary>
    ''' Los incidentados tal como se ven: la vista por defecto de la colección es la que usa la rejilla, con el orden que haya puesto
    ''' el usuario al pinchar en una cabecera y el filtro, si lo hubiera. Friend para los tests.
    ''' </summary>
    Friend Function IncidentadosComoSeVen() As List(Of EnviosAgencia)
        Return FilasComoSeVen(listaIncidentados)
    End Function

    ''' <summary>
    ''' Pregunta dónde guardar «Incidentados aaaa-MM-dd.xlsx» (en Descargas) y lo guarda. Devuelve la ruta, o Nothing si no hay nada
    ''' que guardar, se cancela o falla (se dice). Friend para los tests.
    ''' </summary>
    Friend Function ExportarIncidentadosExcel(dia As Date) As String
        Dim conAlLlegar As Boolean = HayDecisionesIncidentados
        Return ExportarEnviosExcel(IncidentadosComoSeVen(), "Incidentados", "los incidentados", dia,
                                   ColumnasExcelIncidentados(conAlLlegar), Function(envio) FilaExcelIncidentado(envio, conAlLlegar))
    End Function

    ''' <summary>
    ''' Núcleo común de los botones «Excel» de las pestañas (Incidentados, sugerencia 1694; Retrasados, sugerencia 1713): las filas de
    ''' una lista tal como se ven en su rejilla. La vista por defecto de la colección es la que usa la rejilla, con el orden que haya
    ''' puesto el usuario al pinchar en una cabecera y el filtro, si lo hubiera.
    ''' </summary>
    Friend Shared Function FilasComoSeVen(Of T)(lista As IEnumerable(Of T)) As List(Of T)
        If lista Is Nothing Then
            Return New List(Of T)
        End If
        Dim vista As ICollectionView = System.Windows.Data.CollectionViewSource.GetDefaultView(lista)
        If vista Is Nothing Then
            Return lista.ToList()
        End If
        Return vista.Cast(Of Object)().OfType(Of T)().ToList()
    End Function

    ''' <summary>
    ''' Núcleo común: pregunta dónde guardar «{prefijo} aaaa-MM-dd.xlsx» (en Descargas), lo guarda con LibroExcelSencillo y dice cuántos
    ''' envíos y dónde. Devuelve la ruta, o Nothing si no hay nada que guardar, se cancela o falla (se dice). <paramref name="queSeGuarda"/>
    ''' va en el título del diálogo y en el error («los incidentados», «los retrasados»).
    ''' </summary>
    Private Function ExportarEnviosExcel(Of T)(envios As List(Of T), prefijo As String, queSeGuarda As String, dia As Date,
                                               columnas As List(Of ColumnaExcel), fila As Func(Of T, Object())) As String
        If envios Is Nothing OrElse envios.Count = 0 Then
            Return Nothing
        End If
        Try
            Dim carpeta As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            Dim ruta As String = GuardadorExcel.ElegirDondeGuardar($"Guardar {queSeGuarda} en Excel", NombreExcel(prefijo, dia), carpeta, FILTRO_EXCEL, ".xlsx")
            If String.IsNullOrWhiteSpace(ruta) Then
                Return Nothing
            End If
            Dim filas = envios.Select(Function(envio) CType(fila(envio), IReadOnlyList(Of Object))).ToList()
            Dim contenido As Byte() = LibroExcelSencillo.Generar(prefijo, columnas, filas)
            GuardadorExcel.Guardar(ruta, contenido)
            Dim cuantos As String = If(envios.Count = 1, "1 envío guardado", $"{envios.Count} envíos guardados")
            _dialogService.ShowNotification("Excel", $"{cuantos} en {ruta}.")
            Return ruta
        Catch ex As Exception
            _dialogService.ShowError($"No se ha podido guardar el Excel de {queSeGuarda}: " & ex.Message)
            Return Nothing
        End Try
    End Function

    ''' <summary>«{prefijo} 2026-12-15.xlsx».</summary>
    Public Shared Function NombreExcel(prefijo As String, dia As Date) As String
        Return $"{prefijo} {dia.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)}.xlsx"
    End Function
#End Region

#Region "Nesto#468: pestaña Retrasados"
    ' Envíos que salieron hace días y que la agencia no ha dado por entregados (NestoAPI#173).
    ' Los estados de tránsito no caducan solos: el 247926 estuvo 19 días en REPARTO sin que
    ' saltara nada. El servidor decide qué es "retrasado"; aquí van los filtros y la rejilla.
    Private _listaRetrasados As ObservableCollection(Of EnvioRetrasadoModel)
    Public Property listaRetrasados As ObservableCollection(Of EnvioRetrasadoModel)
        Get
            Return _listaRetrasados
        End Get
        Set(value As ObservableCollection(Of EnvioRetrasadoModel))
            If _listaRetrasados IsNot Nothing Then
                RemoveHandler _listaRetrasados.CollectionChanged, AddressOf AlCambiarRetrasados
            End If
            Dim unused = SetProperty(_listaRetrasados, value)
            If _listaRetrasados IsNot Nothing Then
                AddHandler _listaRetrasados.CollectionChanged, AddressOf AlCambiarRetrasados
            End If
            ExportarRetrasadosExcelCommand?.NotifyCanExecuteChanged() ' Sugerencia 1713
        End Set
    End Property

    Private Sub AlCambiarRetrasados(sender As Object, e As Specialized.NotifyCollectionChangedEventArgs)
        ExportarRetrasadosExcelCommand?.NotifyCanExecuteChanged()
    End Sub

    ' Sugerencia 1713 (Aida, 17/12/26): el botón «Excel» de la pestaña Retrasados, como el de Incidentados (1694) y con su mismo núcleo.
    ' Guarda lo que se ve: la lista ya viene filtrada por días, vendedor y «Solo la agencia seleccionada», y se respeta el orden de la rejilla.
    Public Property ExportarRetrasadosExcelCommand As RelayCommand

    Private Function CanExportarRetrasadosExcel() As Boolean
        Return listaRetrasados IsNot Nothing AndAlso listaRetrasados.Any()
    End Function

    Private Sub OnExportarRetrasadosExcel()
        Dim unused = ExportarRetrasadosExcel(Date.Today)
    End Sub

    ''' <summary>Las columnas de la rejilla de Retrasados, en su orden. Días y Pedido como número, Salida como fecha y el resto como texto
    ''' (nº de cliente, teléfonos y el nº de envío, que tiene hasta 22 cifras con ceros delante, sin que Excel los redondee).</summary>
    Public Shared Function ColumnasExcelRetrasados() As List(Of ColumnaExcel)
        Return New List(Of ColumnaExcel) From {
            New ColumnaExcel("Días", TipoColumnaExcel.Numero),
            New ColumnaExcel("Último evento"),
            New ColumnaExcel("Agencia"),
            New ColumnaExcel("Salida", TipoColumnaExcel.Fecha),
            New ColumnaExcel("Pedido", TipoColumnaExcel.Numero),
            New ColumnaExcel("Nº Cliente"),
            New ColumnaExcel("Nombre"),
            New ColumnaExcel("Población"),
            New ColumnaExcel("Teléfono"),
            New ColumnaExcel("Móvil"),
            New ColumnaExcel("Correo"),
            New ColumnaExcel("Vendedor"),
            New ColumnaExcel("Nº Envío")
        }
    End Function

    ''' <summary>Una fila del Excel con lo mismo que pinta la rejilla (la salida sin hora; los textos sin los espacios de relleno).</summary>
    Public Shared Function FilaExcelRetrasado(envio As EnvioRetrasadoModel) As Object()
        Return New Object() {
            envio.DiasTranscurridos,
            envio.DetalleEstado?.Trim(),
            envio.NombreAgencia?.Trim(),
            If(envio.Fecha.HasValue, CObj(envio.Fecha.Value.Date), Nothing),
            If(envio.Pedido.HasValue, CObj(envio.Pedido.Value), Nothing),
            envio.Cliente?.Trim(),
            envio.Nombre?.Trim(),
            envio.Poblacion?.Trim(),
            envio.Telefono?.Trim(),
            envio.Movil?.Trim(),
            envio.Email?.Trim(),
            envio.Vendedor?.Trim(),
            envio.CodigoBarras?.Trim()
        }
    End Function

    ''' <summary>
    ''' Pregunta dónde guardar «Retrasados aaaa-MM-dd.xlsx» (en Descargas) y lo guarda. Devuelve la ruta, o Nothing si no hay nada
    ''' que guardar, se cancela o falla (se dice). Friend para los tests.
    ''' </summary>
    Friend Function ExportarRetrasadosExcel(dia As Date) As String
        Return ExportarEnviosExcel(FilasComoSeVen(listaRetrasados), "Retrasados", "los retrasados", dia,
                                   ColumnasExcelRetrasados(), AddressOf FilaExcelRetrasado)
    End Function

    ''' <summary>Umbral por defecto 4: con 3 entran los que salieron el viernes (3 días naturales,
    ''' 1 hábil), que no son un retraso. Calibrado con producción el 07/09/26.</summary>
    Public Const DIAS_UMBRAL_RETRASADOS_POR_DEFECTO As Integer = 4

    Private _diasUmbralRetrasados As Integer = DIAS_UMBRAL_RETRASADOS_POR_DEFECTO
    Public Property diasUmbralRetrasados As Integer
        Get
            Return _diasUmbralRetrasados
        End Get
        Set(value As Integer)
            Dim unused = SetProperty(_diasUmbralRetrasados, value)
        End Set
    End Property

    Private _vendedorFiltroRetrasados As String
    Public Property vendedorFiltroRetrasados As String
        Get
            Return _vendedorFiltroRetrasados
        End Get
        Set(value As String)
            Dim unused = SetProperty(_vendedorFiltroRetrasados, value)
        End Set
    End Property

    ''' <summary>Marcado: solo la agencia seleccionada arriba. Desmarcado (por defecto): todas.</summary>
    Private _soloAgenciaSeleccionadaRetrasados As Boolean
    Public Property soloAgenciaSeleccionadaRetrasados As Boolean
        Get
            Return _soloAgenciaSeleccionadaRetrasados
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_soloAgenciaSeleccionadaRetrasados, value)
        End Set
    End Property

    ''' <summary>
    ''' Al seleccionar una fila se materializa un EnviosAgencia en envioActual para que las
    ''' acciones que ya existen en la ventana (abrir seguimiento, actualizar estado, copiar nº de
    ''' pedido / envío) funcionen sin duplicarlas. Solo lleva lo que esas acciones consumen.
    ''' </summary>
    Private _envioRetrasadoActual As EnvioRetrasadoModel
    Public Property envioRetrasadoActual As EnvioRetrasadoModel
        Get
            Return _envioRetrasadoActual
        End Get
        Set(value As EnvioRetrasadoModel)
            Dim unused = SetProperty(_envioRetrasadoActual, value)
            If value Is Nothing Then
                Return
            End If
            envioActual = ComoEnvioAgencia(value, _servicio.CargarAgencia(value.Agencia))
        End Set
    End Property

    Public Shared Function ComoEnvioAgencia(retrasado As EnvioRetrasadoModel, agencia As AgenciasTransporte) As EnviosAgencia
        Return New EnviosAgencia With {
            .Numero = retrasado.Numero,
            .Empresa = retrasado.Empresa,
            .Pedido = retrasado.Pedido,
            .Cliente = retrasado.Cliente,
            .Contacto = retrasado.Contacto,
            .Nombre = retrasado.Nombre,
            .Agencia = retrasado.Agencia,
            .CodigoBarras = retrasado.CodigoBarras,
            .Fecha = If(retrasado.Fecha, Date.Today),
            .Estado = CShort(Constantes.Agencias.ESTADO_TRAMITADO_ENVIO),
            .DetalleEstado = retrasado.DetalleEstado,
            .Poblacion = retrasado.Poblacion,
            .CodPostal = retrasado.CodPostal,
            .Telefono = retrasado.Telefono,
            .Movil = retrasado.Movil,
            .Email = retrasado.Email,
            .Observaciones = retrasado.Observaciones,
            .Vendedor = retrasado.Vendedor,
            .AgenciasTransporte = If(agencia, New AgenciasTransporte With {
                .Empresa = retrasado.Empresa, .Numero = retrasado.Agencia, .Nombre = retrasado.NombreAgencia})
        }
    End Function

    Public Property cmdCargarRetrasados As RelayCommand

    Private Sub CargarRetrasados()
        Dim agencia As Integer? = Nothing
        If soloAgenciaSeleccionadaRetrasados AndAlso Not IsNothing(agenciaSeleccionada) Then
            agencia = agenciaSeleccionada.Numero
        End If
        Try
            listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel)(
                _servicio.CargarListaRetrasados(diasUmbralRetrasados, agencia, vendedorFiltroRetrasados))
        Catch ex As Exception
            listaRetrasados = New ObservableCollection(Of EnvioRetrasadoModel)
            _dialogService.ShowError("No se pudieron cargar los envíos retrasados: " & ex.Message)
        End Try
    End Sub
#End Region

    Private _XMLdeEstado As XDocument
    Public Property XMLdeEstado As XDocument
        Get
            Return _XMLdeEstado
        End Get
        Set(value As XDocument)
            Dim unused = SetProperty(_XMLdeEstado, value)
        End Set
    End Property

    Private Property _barraProgresoFinal As Integer
    Public Property barraProgresoFinal As Integer
        Get
            Return _barraProgresoFinal
        End Get
        Set(value As Integer)
            Dim unused = SetProperty(_barraProgresoFinal, value)
        End Set
    End Property

    Private Property _barraProgresoActual As Integer
    Public Property barraProgresoActual As Integer
        Get
            Return _barraProgresoActual
        End Get
        Set(value As Integer)
            Dim unused = SetProperty(_barraProgresoActual, value)
        End Set
    End Property

    Private _estadoEnvioCargado As estadoEnvio
    Public Property estadoEnvioCargado As estadoEnvio
        Get
            Return _estadoEnvioCargado
        End Get
        Set(value As estadoEnvio)
            Dim unused = SetProperty(_estadoEnvioCargado, value)
        End Set
    End Property

    Private _listaPendientes As ObservableCollection(Of EnvioAgenciaWrapper)
    Public Property listaPendientes() As ObservableCollection(Of EnvioAgenciaWrapper)
        Get
            Return _listaPendientes
        End Get
        Set(ByVal value As ObservableCollection(Of EnvioAgenciaWrapper))
            Dim unused = SetProperty(_listaPendientes, value)
        End Set
    End Property

    Private _listaReembolsos As ObservableCollection(Of EnviosAgencia)
    Public Property listaReembolsos As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaReembolsos
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaReembolsos, value)
            OnPropertyChanged(NameOf(sumaReembolsos))
            OnPropertyChanged(NameOf(descuadreContabilidad))
        End Set
    End Property

    Private _listaReembolsosSeleccionados As ObservableCollection(Of EnviosAgencia)
    Public Property listaReembolsosSeleccionados As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaReembolsosSeleccionados
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaReembolsosSeleccionados, value)
            OnPropertyChanged(NameOf(sumaSeleccionadas))
            cmdContabilizarReembolso.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _lineaReembolsoSeleccionado As EnviosAgencia
    Public Property lineaReembolsoSeleccionado As EnviosAgencia
        Get
            Return _lineaReembolsoSeleccionado
        End Get
        Set(value As EnviosAgencia)
            Dim unused = SetProperty(_lineaReembolsoSeleccionado, value)
        End Set
    End Property

    Private _lineaReembolsoContabilizar As EnviosAgencia
    Public Property lineaReembolsoContabilizar As EnviosAgencia
        Get
            Return _lineaReembolsoContabilizar
        End Get
        Set(value As EnviosAgencia)
            Dim unused = SetProperty(_lineaReembolsoContabilizar, value)
        End Set
    End Property

    Private _numClienteContabilizar As String
    Public Property numClienteContabilizar As String
        Get
            Return _numClienteContabilizar
        End Get
        Set(value As String)
            If MODO_CUADRE Then ' No permitimos poner cliente en modo cuadre
                Return
            End If
            Dim unused = SetProperty(_numClienteContabilizar, value)
            cmdContabilizarReembolso.NotifyCanExecuteChanged()
        End Set
    End Property

    Public ReadOnly Property sumaSeleccionadas As Double
        Get
            Return If(listaReembolsosSeleccionados IsNot Nothing,
                      listaReembolsosSeleccionados.Sum(Function(r) r.Reembolso),
                      0.0)
        End Get
    End Property

    Public ReadOnly Property sumaReembolsos As Double
        Get
            Return If(listaReembolsos IsNot Nothing,
                      listaReembolsos.Sum(Function(r) r.Reembolso),
                      0.0)
        End Get
    End Property

    Public ReadOnly Property sumaContabilidad As Double
        Get
            Try
                If Not IsNothing(agenciaSeleccionada) AndAlso agenciaSeleccionada.Empresa = empresaSeleccionada.Número Then
                    Dim suma As Nullable(Of Double) = _servicio.CalcularSumaContabilidad(empresaSeleccionada.Número, agenciaSeleccionada.CuentaReembolsos)

                    Return If(IsNothing(suma), 0, CType(suma, Double))
                Else
                    Return 0
                End If
            Catch ex As Exception
                Return 0
            End Try
        End Get
    End Property

    Public ReadOnly Property descuadreContabilidad As Double
        Get
            Return sumaContabilidad - sumaReembolsos
        End Get
    End Property

    Private _digitalizacionActual As digitalizacion
    Public Property digitalizacionActual As digitalizacion
        Get
            Return _digitalizacionActual
        End Get
        Set(value As digitalizacion)
            Dim unused = SetProperty(_digitalizacionActual, value)
            OnPropertyChanged(NameOf(cmdDescargarImagen))
            If Not IsNothing(cmdDescargarImagen) Then
                cmdDescargarImagen.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _reembolsoModificar As Double
    Public Property reembolsoModificar As Double
        Get
            Return _reembolsoModificar
        End Get
        Set(value As Double)
            Dim unused = SetProperty(_reembolsoModificar, value)
            OnPropertyChanged(NameOf(envioActual))
        End Set
    End Property

    Private _retornoModificar As tipoIdDescripcion
    Public Property retornoModificar As tipoIdDescripcion
        Get
            Return _retornoModificar
        End Get
        Set(value As tipoIdDescripcion)
            Dim unused = SetProperty(_retornoModificar, value)
            OnPropertyChanged(NameOf(envioActual))
        End Set
    End Property

    Private _estadoModificar As Integer
    Public Property estadoModificar As Integer
        Get
            Return _estadoModificar
        End Get
        Set(value As Integer)
            Dim unused = SetProperty(_estadoModificar, value)
            OnPropertyChanged(NameOf(envioActual))
        End Set
    End Property

    Private _observacionesModificacion As String
    Public Property observacionesModificacion As String
        Get
            Return _observacionesModificacion
        End Get
        Set(value As String)
            Dim unused = SetProperty(_observacionesModificacion, value)
        End Set
    End Property

    Private _fechaEntregaModificar As Date?
    Public Property fechaEntregaModificar() As Date?
        Get
            Return _fechaEntregaModificar
        End Get
        Set(ByVal value As Date?)
            Dim unused = SetProperty(_fechaEntregaModificar, value)
        End Set
    End Property

    Public ReadOnly Property sePuedeModificarReembolso As Boolean
        Get
            Return Not IsNothing(envioActual) AndAlso Not IsNothing(listaEnviosTramitados) AndAlso listaEnviosTramitados.Count > 0
        End Get
    End Property

    Public ReadOnly Property sePuedeModificarEstado As Boolean
        Get
            Return sePuedeModificarReembolso AndAlso envioActual.Reembolso = 0
        End Get
    End Property

    Private _listaHistoriaEnvio As ObservableCollection(Of EnviosHistoria)
    Public Property listaHistoriaEnvio As ObservableCollection(Of EnviosHistoria)
        Get
            Return _listaHistoriaEnvio
        End Get
        Set(value As ObservableCollection(Of EnviosHistoria))
            Dim unused = SetProperty(_listaHistoriaEnvio, value)
            OnPropertyChanged(NameOf(mostrarHistoria))
        End Set
    End Property

    Private ReadOnly _mostrarHistoria As Visibility
    Public ReadOnly Property mostrarHistoria As Visibility
        Get
            Return If((Not IsNothing(listaHistoriaEnvio)) AndAlso listaHistoriaEnvio.Count > 0, Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property

    Public ReadOnly Property visibilidadSoloImprimir
        Get
            Return If(Not IsNothing(agenciaEspecifica), agenciaEspecifica.visibilidadSoloImprimir, Visibility.Hidden)
        End Get
    End Property

    'Private _IsActive As Boolean
    'Public Property IsActive As Boolean Implements IActiveAware.IsActive
    '    Get
    '        Return _IsActive
    '    End Get
    '    Set(value As Boolean)
    '        SetProperty(_IsActive, value)
    '    End Set
    'End Property
    'Public Event IsActiveChanged(sender As Object, e As System.EventArgs) Implements IActiveAware.IsActiveChanged

    Private _listaRetornos As ObservableCollection(Of EnviosAgencia)
    Public Property listaRetornos As ObservableCollection(Of EnviosAgencia)
        Get
            Return _listaRetornos
        End Get
        Set(value As ObservableCollection(Of EnviosAgencia))
            Dim unused = SetProperty(_listaRetornos, value)
        End Set
    End Property

    Private _lineaRetornoSeleccionado As EnviosAgencia
    Public Property lineaRetornoSeleccionado As EnviosAgencia
        Get
            Return _lineaRetornoSeleccionado
        End Get
        Set(value As EnviosAgencia)
            Dim unused = SetProperty(_lineaRetornoSeleccionado, value)
        End Set
    End Property

    Public ReadOnly Property etiquetaBultosTramitados As String
        Get
            If Not IsNothing(listaEnviosTramitados) AndAlso listaEnviosTramitados.Count > 0 Then
                Dim totalBultos As Integer = Aggregate e In listaEnviosTramitados Into Sum(e.Bultos)
                Dim totalEnvios As Integer = Aggregate e In listaEnviosTramitados Into Count()
                Return "Hay " + totalEnvios.ToString + " envíos tramitados, que suman un total de " + totalBultos.ToString + " bultos."
            Else
                Return "No hay ningún envío tramitado"
            End If
        End Get
    End Property
    Public ReadOnly Property NoEstaInsertandoPendiente As Boolean
        Get
            Return Not HayCambiosSinGuardarEnPendientes()
        End Get
    End Property

    Private _facturarAlImprimirEtiqueta As Boolean
    Public Property FacturarAlImprimirEtiqueta As Boolean
        Get
            Return _facturarAlImprimirEtiqueta
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_facturarAlImprimirEtiqueta, value)
        End Set
    End Property

    Private _imprimirDocumentoAlFacturar As Boolean
    ''' <summary>
    ''' Indica si se debe imprimir el documento correspondiente al facturar.
    ''' Puede ser factura, albarán o nota de entrega según el periodo de facturación.
    ''' </summary>
    Public Property ImprimirDocumentoAlFacturar As Boolean
        Get
            Return _imprimirDocumentoAlFacturar
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_imprimirDocumentoAlFacturar, value)
        End Set
    End Property

#End Region

#Region "Comandos"
    Private _cmdTramitar As ICommand
    Public ReadOnly Property cmdTramitar() As ICommand
        Get
            If _cmdTramitar Is Nothing Then
                _cmdTramitar = ComandosReevaluables.Crear(AddressOf Tramitar, AddressOf CanTramitar)
            End If
            Return _cmdTramitar
        End Get
    End Property
    Private Function CanTramitar(ByVal param As Object) As Boolean
        Return Not IsNothing(envioActual) AndAlso Not IsNothing(listaEnvios) AndAlso listaEnvios.Count > 0 AndAlso envioActual.Estado <= 0
    End Function
    Private Async Sub Tramitar(ByVal param As Object)
        If envioActual.Estado >= Constantes.Agencias.ESTADO_TRAMITADO_ENVIO Then
            Throw New Exception("No se puede tramitar un pedido ya tramitado")
        End If
        Dim unused = Await TramitarUnEnvio(envioActual, agenciaEspecifica, enBucle:=False)
    End Sub

    ''' <summary>
    ''' Tramita UN envío (el botón Tramitar y cada vuelta de «Tramitar todos» de las agencias clásicas). NestoAPI#870: si la API lo
    ''' para porque es un reenvío cuya caja no ha vuelto (409 ESPERANDO_CAJA en ConfirmarTramitacion): suelto, se enseña su texto
    ''' y se ofrece «Ya está aquí, tramitar» (repite forzando); en el bucle (<paramref name="enBucle"/>) se salta sin preguntar y se
    ''' devuelve la excepción para el resumen. Nothing si no se ha saltado. Sugerencia 1773: por Reparto propio, un pedido de otra ruta
    ''' se pregunta siempre (también en el bucle); con No, el envío se queda En curso, sin tramitar.
    ''' </summary>
    Friend Async Function TramitarUnEnvio(envioATramitar As EnviosAgencia, agencia As IAgencia, enBucle As Boolean) As Task(Of EsperandoCajaException)
        If envioATramitar Is Nothing OrElse envioATramitar.Estado >= Constantes.Agencias.ESTADO_TRAMITADO_ENVIO Then
            Return Nothing
        End If
        If Not ConfirmarDireccionPropia(envioATramitar) Then
            Return Nothing
        End If

        Dim excepcionTramitacion As Exception = Nothing
        Dim cerrarEnvio As Boolean = False

        ' Issue #135: Convertir sentinel de reembolso antes de enviar a la agencia
        If envioATramitar.Reembolso < 0 Then
            envioATramitar.Reembolso = 0
        End If

        ' NestoAPI#552 (fase 4): con el parámetro GlsPorApi = "API", GLS lo graba y lo cierra la API (lo mismo que abajo).
        If Await DebeTramitarGlsPorApi(envioATramitar.Agencia) Then
            Dim unused = Await TramitarGlsPorApi(New List(Of EnviosAgencia) From {envioATramitar})
            Return Nothing
        End If

        Try
            ' Nesto viejo (NestoAPI#870): las agencias clásicas hablan con la agencia DESDE NESTO antes de ConfirmarTramitacion; la
            ' guarda de la caja llega después (la agencia ya puede tener el envío). Ver el informe de la issue.
            Dim respuesta = Await agencia.LlamadaWebService(envioATramitar, _servicio)
            Await _servicio.GuardarLlamadaAgencia(respuesta)

            If respuesta.Exito OrElse agencia.RespuestaYaTramitada(respuesta.TextoRespuestaError) Then
                cerrarEnvio = True
            Else
                mensajeError = respuesta.TextoRespuestaError
            End If
        Catch ex As Exception
            ' Nesto#448: este Catch se tragaba las excepciones de la tramitación (caso
            ' "Sequence contains no matching elements" de ASM). Se registra en ELMAH fuera
            ' del Try (VB no permite Await dentro de un Catch, patrón AjustarAgenciaConServidor).
            mensajeError = ex.Message
            excepcionTramitacion = ex
        End Try

        ' Cerrarlo en la API, preguntando lo que ella para sin haber tocado nada (como RegistrarPreguntando al imprimir)
        Dim yaEstaAqui As Boolean = False
        Dim confirmarRutaAjena As Boolean = False
        Do While cerrarEnvio
            Dim esperandoCaja As EsperandoCajaException = Nothing
            Dim rutaAjena As RepartoPropioRutaAjenaException = Nothing
            Try
                AplicarResultadoTramitacion(envioATramitar, _servicio.TramitarEnvio(envioATramitar, yaEstaAqui, confirmarRutaAjena))
            Catch ex As EsperandoCajaException When Not yaEstaAqui
                esperandoCaja = ex
            Catch ex As RepartoPropioRutaAjenaException When Not confirmarRutaAjena
                rutaAjena = ex
            Catch ex As Exception
                mensajeError = ex.Message
                excepcionTramitacion = ex
            End Try

            If esperandoCaja IsNot Nothing Then
                If enBucle Then
                    mensajeError = esperandoCaja.Message
                    Return esperandoCaja
                End If
                yaEstaAqui = ConfirmarYaEstaAqui(esperandoCaja, "tramitar", "tramitará el envío")
                cerrarEnvio = yaEstaAqui
                If Not yaEstaAqui Then
                    mensajeError = esperandoCaja.Message
                End If
            ElseIf rutaAjena IsNot Nothing Then
                confirmarRutaAjena = _dialogService.ShowConfirmationAnswer(Constantes.Agencias.NOMBRE_AGENCIA_REPARTO_PROPIO, rutaAjena.Message, True)
                cerrarEnvio = confirmarRutaAjena
                If Not confirmarRutaAjena Then
                    mensajeError = $"No se ha tramitado el envío {envioATramitar.Numero}: la ruta del pedido {envioATramitar.Pedido} no es del reparto propio."
                End If
            Else
                cerrarEnvio = False
            End If
        Loop

        If excepcionTramitacion IsNot Nothing Then
            Await RegistrarErrorAgenciaEnElmah(excepcionTramitacion, "AgenciasViewModel.Tramitar")
        End If

        OnPropertyChanged(NameOf(listaReembolsos))
        OnPropertyChanged(NameOf(mensajeError))
        Return Nothing
    End Function

    ''' <summary>Lo que se hace con la respuesta de ConfirmarTramitacion (el texto; si lleva «Error», no se recarga la lista).</summary>
    Private Sub AplicarResultadoTramitacion(envioATramitar As EnviosAgencia, resultado As String)
        ' ⭐ VERIFICAR que realmente se tramitó
        If resultado.Contains("Error") Then
            mensajeError = resultado
            ' ⚠️ NO recargar lista si hubo error
            Return
        End If
        mensajeError = resultado
        listaEnvios = _servicio.CargarListaEnvios(If(agenciaSeleccionada?.Numero, envioATramitar.Agencia))

        ' ⭐ Verificar en BD que el estado cambió
        Dim envioVerificacion = listaEnvios?.FirstOrDefault(Function(e) e.Numero = envioATramitar.Numero)
        If envioVerificacion IsNot Nothing AndAlso envioVerificacion.Estado <> Constantes.Agencias.ESTADO_TRAMITADO_ENVIO Then
            mensajeError = "ADVERTENCIA: El envío no se marcó como tramitado en BD"
        Else
            envioActual = listaEnvios?.LastOrDefault
        End If
    End Sub

    ''' <summary>
    ''' NestoAPI#870: la API para un reenvío cuya caja del envío original no ha vuelto. Se enseña su texto y se pregunta (por
    ''' defecto No) si la caja ya está aquí: Sí = repetir la MISMA llamada con yaEstaAqui=true. <paramref name="verbo"/> va en el
    ''' título («Ya está aquí, imprimir»); <paramref name="accion"/>, en la pregunta («imprimirá la etiqueta»).
    ''' </summary>
    Friend Function ConfirmarYaEstaAqui(ex As EsperandoCajaException, verbo As String, accion As String) As Boolean
        Return _dialogService.ShowConfirmationAnswer($"Ya está aquí, {verbo}", EsperandoCajaException.PreguntaYaEstaAqui(ex, accion), True)
    End Function

    ''' <summary>
    ''' NestoAPI#870: el resumen de los reenvíos que «Tramitar todos» se ha saltado porque su caja no ha vuelto. Nothing si no hay.
    ''' </summary>
    Friend Shared Function TextoEnviosEsperandoCaja(envios As IEnumerable(Of (Numero As Integer, Pedido As Integer?))) As String
        Dim lista = If(envios, Enumerable.Empty(Of (Numero As Integer, Pedido As Integer?))()).ToList()
        If lista.Count = 0 Then
            Return Nothing
        End If
        Dim numeros As String = String.Join(", ", lista.Select(Function(e) If(e.Pedido.HasValue AndAlso e.Pedido.Value <> 0, $"{e.Numero} (pedido {e.Pedido})", e.Numero.ToString())))
        Dim cabecera As String = If(lista.Count = 1, $"1 envío esperando que vuelva su caja: {numeros}.", $"{lista.Count} envíos esperando que vuelva su caja: {numeros}.")
        Return cabecera & If(lista.Count = 1, " Se ha saltado: es un reenvío y no puede salir", " Se han saltado: son reenvíos y no pueden salir") &
            " hasta que la caja del envío original esté aquí. Cuando llegue, léala en Ariadna («Ha vuelto un paquete») o pulse «Ya está aquí» en Agencias › Devueltos."
    End Function

    ' Carlos 29/09/26 (pedido 927075): un pedido de la tienda online (cliente 31517) salió por CTT a
    ' nuestra propia dirección, la de la ficha genérica, en vez de a la de la clienta (que va en los
    ' comentarios del pedido). Antes de registrar un envío que va a Río Tiétar, 11 (Algete), el
    ' usuario lo tiene que confirmar. Se pregunta una vez por envío (imprimir y tramitar no repiten).
    Private ReadOnly _enviosADireccionPropiaConfirmados As New HashSet(Of Integer)

    Friend Function ConfirmarDireccionPropia(envio As EnviosAgencia) As Boolean
        If envio Is Nothing OrElse Not EsDireccionDeNuevaVision(envio.Direccion, envio.CodPostal) Then
            Return True
        End If
        If _enviosADireccionPropiaConfirmados.Contains(envio.Numero) Then
            Return True
        End If
        Dim mensaje As String = $"El envío {envio.Numero} (pedido {envio.Pedido}) va a la dirección de Nueva Visión: " &
            $"{envio.Direccion?.Trim()}, {envio.CodPostal?.Trim()} {envio.Poblacion?.Trim()}." & vbCrLf & vbCrLf &
            "Si es un pedido de la tienda online, la dirección del cliente está en los comentarios del pedido: " &
            "corrígela antes de seguir." & vbCrLf & vbCrLf &
            "¿Seguro que quieres mandar el envío a nuestra dirección?"
        If Not _dialogService.ShowConfirmationAnswer("Envío a Nueva Visión", mensaje) Then
            Return False
        End If
        Dim unused = _enviosADireccionPropiaConfirmados.Add(envio.Numero)
        Return True
    End Function

    ''' <summary>Río Tiétar, 11 - Algete, con o sin tildes, «C/», «Calle»... El CP de siempre es el 28110,
    ''' pero Google da el 28119 para la nave: los dos somos nosotros.</summary>
    Public Shared Function EsDireccionDeNuevaVision(direccion As String, codPostal As String) As Boolean
        If String.IsNullOrWhiteSpace(direccion) OrElse String.IsNullOrWhiteSpace(codPostal) Then
            Return False
        End If
        If codPostal.Trim() <> "28110" AndAlso codPostal.Trim() <> "28119" Then
            Return False
        End If
        Dim sinTildes As String = New String(direccion.Normalize(Text.NormalizationForm.FormD) _
            .Where(Function(c) Globalization.CharUnicodeInfo.GetUnicodeCategory(c) <> Globalization.UnicodeCategory.NonSpacingMark) _
            .ToArray()).ToUpperInvariant()
        Return sinTildes.Contains("TIETAR")
    End Function

    ' Nesto#367: añade las dimensiones a las observaciones existentes sin pisarlas.
    Public Shared Function CombinarObservaciones(observacionesActuales As String, dimensiones As String) As String
        If String.IsNullOrWhiteSpace(observacionesActuales) Then
            Return dimensiones
        End If
        Return $"{observacionesActuales.Trim()} - {dimensiones}"
    End Function

    ' Nesto#367: exige que el texto contenga unas dimensiones reales con formato número x número x
    ' número (ej. 30x20x15, admite decimales, espacios y unidad detrás). Así no se cuela un "3",
    ' un punto o una letra sueltos.
    Public Shared Function EsFormatoDimensionesValido(texto As String) As Boolean
        If String.IsNullOrWhiteSpace(texto) Then
            Return False
        End If
        Return Regex.IsMatch(texto, "\d+([.,]\d+)?\s*[xX×]\s*\d+([.,]\d+)?\s*[xX×]\s*\d+([.,]\d+)?")
    End Function

    Private _cmdTramitarTodos As ICommand
    Public ReadOnly Property cmdTramitarTodos() As ICommand
        Get
            If _cmdTramitarTodos Is Nothing Then
                _cmdTramitarTodos = ComandosReevaluables.Crear(AddressOf TramitarTodos, AddressOf CanTramitarTodos)
            End If
            Return _cmdTramitarTodos
        End Get
    End Property
    Private Function CanTramitarTodos(ByVal param As Object) As Boolean
        Return Not IsNothing(listaEnvios) AndAlso listaEnvios.Count > 0
    End Function
    Private Async Sub TramitarTodos(ByVal param As Object)
        ' NestoAPI#552 (fase 4): con el parámetro GlsPorApi = "API", «Tramitar todos» de GLS es UNA petición a la API con los
        ' envíos de la pestaña (en lotes), en vez de un Tramitar por envío desde Nesto. Se sigue trabajando igual: primero
        ' imprimir y tramitar al cerrar el día.
        Try
            If agenciaSeleccionada IsNot Nothing AndAlso Await DebeTramitarGlsPorApi(agenciaSeleccionada.Numero) Then
                Dim unused = Await TramitarGlsPorApi(listaEnvios.ToList())
                Return
            End If
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
            Return
        End Try

        Dim unused1 = Await TramitarEnviosClasicos(listaEnvios.ToList(), agenciaEspecifica)
    End Sub

    ''' <summary>
    ''' «Tramitar todos» de las agencias clásicas: uno detrás de otro (antes, cmdTramitar.Execute sin esperar). NestoAPI#870: los
    ''' reenvíos cuya caja no ha vuelto se SALTAN sin preguntar por cada uno y al final se dice cuáles y por qué (un solo aviso).
    ''' Devuelve los saltados.
    ''' </summary>
    Friend Async Function TramitarEnviosClasicos(envios As IList(Of EnviosAgencia), agencia As IAgencia) As Task(Of List(Of EnviosAgencia))
        Dim saltados As New List(Of EnviosAgencia)
        If envios Is Nothing OrElse agencia Is Nothing Then
            Return saltados
        End If
        barraProgresoActual = 0
        barraProgresoFinal = envios.Count
        For Each envio In envios
            barraProgresoActual += 1
            envioActual = envio
            mensajeError = "Tramitando pedido " + envio.Pedido.ToString
            Debug.Print("Tramitando pedido " + envio.Pedido.ToString)
            If Await TramitarUnEnvio(envio, agencia, enBucle:=True) IsNot Nothing Then
                saltados.Add(envio)
            End If
        Next
        Dim resumen As String = TextoEnviosEsperandoCaja(saltados.Select(Function(e) (e.Numero, CType(e.Pedido, Integer?))))
        If resumen IsNot Nothing Then
            mensajeError = resumen
            _dialogService.ShowNotification("Esperando la caja", resumen)
        End If
        Return saltados
    End Function

    ' ===== NestoAPI#552 (fase 4): GLS por la API (decisión de Carlos del 21/10/26) =====
    ' La etiqueta de GLS la monta NestoAPI sin grabar en GLS, y Tramitar / Tramitar todos graban y cierran en el servidor. Así
    ' la etiqueta también sale desde el packing de Ariadna. Fase 5 (Carlos, 27/10/26): también la agencia 5 (GLS de la empresa
    ' espejo, con su cuenta), y si GLS ya tenía un envío grabado (-33) con otros datos, el resumen lo avisa para revisarlo con GLS.

    ''' <summary>Número de GLS en AgenciasTransporte.</summary>
    Friend Const AGENCIA_GLS As Integer = 1

    ''' <summary>NestoAPI#552 (fase 5): GLS de la empresa espejo, con su propia cuenta; va por la API igual que la 1.</summary>
    Friend Const AGENCIA_GLS_EMPRESA_ESPEJO As Integer = 5

    ''' <summary>Envíos por petición: cada uno es una llamada a GLS y la respuesta tiene que llegar antes del tiempo de espera.</summary>
    Friend Const TAMANO_LOTE_TRAMITAR_GLS As Integer = 5

    ''' <summary>Solo "API" (sin distinguir mayúsculas) enciende el camino nuevo; sin fila o si no se puede leer, el de siempre.</summary>
    Friend Async Function GlsPorApiActivo() As Task(Of Boolean)
        Try
            Dim valor As String = Await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.GlsPorApi)
            Return String.Equals(valor?.Trim(), "API", StringComparison.OrdinalIgnoreCase)
        Catch
            Return False
        End Try
    End Function

    Friend Async Function DebeTramitarGlsPorApi(agencia As Integer) As Task(Of Boolean)
        Return (agencia = AGENCIA_GLS OrElse agencia = AGENCIA_GLS_EMPRESA_ESPEJO) AndAlso Await GlsPorApiActivo()
    End Function

    ''' <summary>
    ''' NestoAPI#552 (fase 4): graba en GLS y da por tramitados los envíos en la API (POST api/EnviosAgencias/TramitarTodos), en
    ''' lotes. Antes pregunta, como siempre, por los que van a la dirección de Nueva Visión (los que no se confirman no se mandan).
    ''' Deja el resumen en mensajeError y, si alguno falla, lo enseña en un diálogo. Repetirlo es seguro: los ya tramitados se
    ''' saltan y GLS da por bueno un envío que ya tenía. Fase 5: los envíos van a la API con su agencia (1 o 5), y si alguno
    ''' trae aviso (GLS ya lo tenía con otros datos) se enseña para que se revise con GLS.
    ''' </summary>
    Friend Async Function TramitarGlsPorApi(envios As IEnumerable(Of EnviosAgencia)) As Task(Of ResultadoTramitarEnviosGlsDto)
        Dim total As New ResultadoTramitarEnviosGlsDto()
        Dim confirmados As New List(Of EnviosAgencia)
        For Each envio In If(envios, Enumerable.Empty(Of EnviosAgencia)()).Where(Function(e) e IsNot Nothing)
            If ConfirmarDireccionPropia(envio) Then
                confirmados.Add(envio)
            End If
        Next
        If confirmados.Count = 0 Then
            Return total
        End If

        barraProgresoActual = 0
        barraProgresoFinal = confirmados.Count
        Dim excepcion As Exception = Nothing
        Try
            For Each deUnaAgencia In confirmados.GroupBy(Function(e) e.Agencia)
                For Each lote In deUnaAgencia.Select(Function(e) e.Numero).Chunk(TAMANO_LOTE_TRAMITAR_GLS)
                    mensajeError = $"Tramitando en GLS {barraProgresoActual + 1}-{barraProgresoActual + lote.Length} de {confirmados.Count}..."
                    Dim resultado As ResultadoTramitarEnviosGlsDto = Await _servicio.TramitarEnviosGls(lote.ToList(), deUnaAgencia.Key)
                    If resultado?.Envios IsNot Nothing Then
                        total.Envios.AddRange(resultado.Envios)
                    End If
                    barraProgresoActual += lote.Length
                Next
            Next
        Catch ex As Exception
            excepcion = ex
        End Try
        If excepcion IsNot Nothing Then
            Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.TramitarGlsPorApi")
        End If

        Try
            listaEnvios = _servicio.CargarListaEnvios(If(agenciaSeleccionada?.Numero, AGENCIA_GLS))
            envioActual = listaEnvios?.LastOrDefault()
        Catch ex As Exception
            Debug.WriteLine($"No se ha podido recargar la lista de envíos tras tramitar GLS: {ex.Message}")
        End Try

        ' Después de recargar: cambiar de envío actual limpia el mensaje.
        mensajeError = MensajeTramitarGls(total, excepcion)
        If excepcion IsNot Nothing OrElse total.EnviosFallidos.Any() Then
            _dialogService.ShowError(mensajeError)
        ElseIf total.EnviosConAviso.Any() Then
            ' NestoAPI#552 (fase 5): tramitados, pero GLS tiene otros datos: que no pase desapercibido.
            _dialogService.ShowNotification("Revise con GLS", mensajeError)
        ElseIf total.EnviosEsperandoCaja.Any() Then
            ' NestoAPI#870: un solo aviso al final con los que se han saltado (no uno por envío).
            _dialogService.ShowNotification("Esperando la caja", mensajeError)
        End If
        OnPropertyChanged(NameOf(listaReembolsos))
        OnPropertyChanged(NameOf(mensajeError))
        Return total
    End Function

    ''' <summary>NestoAPI#552 (fase 4): el resumen de Tramitar todos de GLS para el usuario (de usted).</summary>
    Friend Shared Function MensajeTramitarGls(resultado As ResultadoTramitarEnviosGlsDto, excepcion As Exception) As String
        Dim texto As New Text.StringBuilder()
        Dim conAviso = resultado.EnviosConAviso.ToList()
        If resultado.Envios.Count = 1 AndAlso resultado.Tramitados = 1 AndAlso excepcion Is Nothing AndAlso conAviso.Count = 0 Then
            Return resultado.Envios(0).Mensaje
        End If
        Dim esperandoCaja = resultado.EnviosEsperandoCaja.ToList()
        ' NestoAPI#870: el botón Tramitar con un solo envío, que es un reenvío cuya caja no ha vuelto: el texto de la API tal cual.
        If resultado.Envios.Count = 1 AndAlso esperandoCaja.Count = 1 AndAlso excepcion Is Nothing AndAlso
           Not String.IsNullOrWhiteSpace(esperandoCaja(0).Mensaje) Then
            Return esperandoCaja(0).Mensaje
        End If
        Dim unused = texto.Append(If(resultado.Tramitados = 1, "Se ha tramitado 1 envío de GLS.", $"Se han tramitado {resultado.Tramitados} envíos de GLS."))
        If resultado.YaTramitados > 0 Then
            unused = texto.Append(If(resultado.YaTramitados = 1, " 1 ya estaba tramitado.", $" {resultado.YaTramitados} ya estaban tramitados."))
        End If
        Dim fallidos = resultado.EnviosFallidos.ToList()
        If fallidos.Count > 0 Then
            unused = texto.AppendLine().AppendLine().Append(If(fallidos.Count = 1, "No se ha podido tramitar 1 envío:", $"No se han podido tramitar {fallidos.Count} envíos:"))
            For Each fallido In fallidos
                unused = texto.AppendLine().Append($"- Pedido {fallido.Pedido} (envío {fallido.Numero}): {fallido.Mensaje}")
            Next
        End If
        ' NestoAPI#552 (fase 5, Carlos 27/10/26): -33 con datos cambiados. Están tramitados, pero hay que revisarlos con GLS.
        If conAviso.Count > 0 Then
            unused = texto.AppendLine().AppendLine().Append(If(conAviso.Count = 1, "Revise con GLS 1 envío:", $"Revise con GLS {conAviso.Count} envíos:"))
            For Each conCambios In conAviso
                unused = texto.AppendLine().Append($"- Pedido {conCambios.Pedido} (envío {conCambios.Numero}): {conCambios.Aviso}")
            Next
        End If
        ' NestoAPI#870: los reenvíos cuya caja no ha vuelto: no se han tocado (ni GLS ni el envío); se dice cuáles y por qué.
        If esperandoCaja.Count > 0 Then
            unused = texto.AppendLine().AppendLine().Append(TextoEnviosEsperandoCaja(esperandoCaja.Select(Function(e) (e.Numero, e.Pedido))))
        End If
        If excepcion IsNot Nothing Then
            unused = texto.AppendLine().AppendLine().Append($"Se ha cortado la tramitación: {excepcion.Message}").AppendLine() _
                .Append("Vuelva a pulsar «Tramitar todos»: los envíos ya tramitados se saltan y GLS no duplica los que ya tiene.")
        End If
        Return texto.ToString()
    End Function

    ''' <summary>
    ''' NestoAPI#552 (fase 4): la etiqueta de una agencia clásica (TramitarAlCerrar). GLS (agencias 1 y 5) con el parámetro GlsPorApi =
    ''' "API": la monta la API y se manda a la Zebra de GLS; si no, la agencia la monta e imprime como siempre.
    ''' </summary>
    Friend Async Function ImprimirEtiquetaClasica(agencia As IAgencia, envio As EnviosAgencia, Optional yaEstaAqui As Boolean = False) As Task
        If Await DebeTramitarGlsPorApi(envio.Agencia) Then
            ' NestoAPI#870: con un reenvío cuya caja no ha vuelto lanza EsperandoCajaException (yaEstaAqui = forzar)
            Dim etiqueta As EtiquetaEnvioGlsDto = Await _servicio.LeerEtiquetaGls(envio.Numero, yaEstaAqui)
            Await MandarZplAImpresoraGls(envio, ZplDeLaEtiqueta(etiqueta))
            Return
        End If
        agencia.imprimirEtiqueta(envio)
    End Function

    ''' <summary>
    ''' NestoAPI#552 (fase 4): la ZPL en texto. La API la manda en base64 con los bytes en ANSI 1252 (^CI27); se pasa a texto con
    ''' la misma página de códigos para que RawPrinterHelper (que vuelve a ANSI) mande a la Zebra los mismos bytes que AgenciaASM.
    ''' </summary>
    Friend Shared Function ZplDeLaEtiqueta(etiqueta As EtiquetaEnvioGlsDto) As String
        If etiqueta Is Nothing OrElse String.IsNullOrEmpty(etiqueta.EtiquetaContenido) Then
            Throw New Exception("NestoAPI no ha devuelto la etiqueta de GLS.")
        End If
        If Not String.Equals(etiqueta.EtiquetaCodificacion, "base64", StringComparison.OrdinalIgnoreCase) Then
            Return etiqueta.EtiquetaContenido
        End If
        Text.Encoding.RegisterProvider(Text.CodePagesEncodingProvider.Instance)
        Return Text.Encoding.GetEncoding(1252).GetString(Convert.FromBase64String(etiqueta.EtiquetaContenido))
    End Function

    ''' <summary>NestoAPI#552 (fase 4): a la Zebra de GLS (ImpresoraAgenciaGLS de la empresa del envío), como AgenciaASM. Sustituible en los tests.</summary>
    Friend Property MandarZplAImpresoraGls As Func(Of EnviosAgencia, String, Task) =
        Async Function(envio, zpl)
            Dim puerto As String = Await _configuracion.leerParametro(envio.Empresa, Parametros.Claves.ImpresoraAgenciaGLS)
            ' NestoAPI#847: con un reintento y, si no sale, aviso al usuario y a ELMAH (el envío ya está tramitado).
            Dim unused = Await EnviadorEtiquetasImpresora.Predeterminado(_dialogService).EnviarAsync(puerto, zpl, "AgenciasViewModel.MandarZplAImpresoraGls")
        End Function

    Private _cmdImprimirEtiquetaPedido As ICommand
    Public ReadOnly Property cmdImprimirEtiquetaPedido() As ICommand
        Get
            If _cmdImprimirEtiquetaPedido Is Nothing Then
                _cmdImprimirEtiquetaPedido = ComandosReevaluables.Crear(AddressOf ImprimirEtiquetaPedido, AddressOf canImprimirEtiquetaPedido)
            End If
            Return _cmdImprimirEtiquetaPedido
        End Get
    End Property
    Private Function canImprimirEtiquetaPedido(ByVal param As Object) As Boolean
        Return Not EstaOcupado AndAlso Not IsNothing(envioActual) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso envioActual.Agencia = agenciaSeleccionada.Numero
    End Function
    Private Async Sub ImprimirEtiquetaPedido(ByVal param As Object)
        ' Guard de re-entrada: si ya hay un tramitado/impresión en curso, ignorar el nuevo click.
        ' Evita que un doble click reinserte el envío (envío fantasma + cobro doble) mientras la
        ' primera llamada aún no ha guardado el albarán.
        If EstaOcupado Then
            Return
        End If
        EstaOcupado = True
        Try
            If Not ConfirmarDireccionPropia(envioActual) Then
                Return
            End If

            ' 05/10/26 (Alfredo): se imprime con la agencia DEL ENVÍO, la misma con la que se grabó
            Dim agenciaDelEnvio As IAgencia = AgenciaEfectivaDelEnvio(envioActual).Agencia
            If agenciaDelEnvio Is Nothing Then
                _dialogService.ShowError("No se puede imprimir: la agencia del envío no está disponible en Nesto.")
                Return
            End If

            ' Nesto#367: las agencias que lo exigen (Canteras) necesitan las dimensiones de los
            ' bultos en el aviso de recogida. Las pide aquí, al imprimir la etiqueta, el operario que
            ' ha preparado el pedido (es quien mejor las conoce) y se guardan en el envío, de donde
            ' las leerá el correo de tramitación (que puede tramitar otra persona que no vio los bultos).
            ' NestoAPI#595: si el envío lo creó el servidor, las dimensiones ya se pidieron y van en las observaciones.
            If agenciaDelEnvio.DimensionesBultosObligatorias AndAlso Not _enviosConDimensionesDelServidor.Contains(envioActual.Numero) Then
                Dim dimensiones As String = _dialogService.GetText(
                    "Dimensiones de los bultos",
                    "Indica las dimensiones de los bultos en formato AnchoxAltoxLargo (ej. 30x20x15):")
                If Not EsFormatoDimensionesValido(dimensiones) Then
                    _dialogService.ShowError("Las dimensiones deben tener el formato número x número x número (ej. 30x20x15). No se ha guardado nada.")
                    Return
                End If
                envioActual.Observaciones = Left(CombinarObservaciones(envioActual.Observaciones, dimensiones.Trim()), 80)
                _servicio.Modificar(envioActual)
            End If

            ' Innovatrans y demás agencias de plataforma (RegistrarAlImprimir): "imprimir la etiqueta"
            ' ES registrar el envío en la agencia. NestoAPI lo inserta, devuelve el albarán y la etiqueta
            ' ZPL, y la agencia la manda a la Zebra. El polimorfismo decide; el usuario no ve diferencia.
            ' Las clásicas (TramitarAlCerrar) montan e imprimen la etiqueta en local como hasta ahora.
            If agenciaDelEnvio.FlujoTramitacion = TipoFlujoTramitacion.RegistrarAlImprimir Then
                Dim agenciaRemota = TryCast(agenciaDelEnvio, IAgenciaConGestionRemota)
                If agenciaRemota Is Nothing Then
                    _dialogService.ShowError("La agencia está marcada como 'registrar al imprimir' pero no implementa la gestión remota.")
                    Return
                End If
                ' Si todavía no tiene código, es el alta (registro) inicial; si ya lo tiene, es una
                ' reimpresión (no hay que volver a avisar al cliente).
                Dim eraNuevoRegistro As Boolean = String.IsNullOrWhiteSpace(envioActual.CodigoBarras)
                ' El servidor ya audita la llamada (con el SOAP crudo), así que no se guarda aquí.
                Dim respuestaRemota As RespuestaAgencia = Await RegistrarPreguntando(agenciaRemota, envioActual)
                If respuestaRemota Is Nothing Then
                    Return ' El usuario ha dicho que no: no se ha registrado nada
                End If
                If Not respuestaRemota.Exito Then
                    _dialogService.ShowError($"No se pudo tramitar el envío con la agencia: {respuestaRemota.TextoRespuestaError}")
                    Return
                End If
                ' Solo en el alta inicial (no en reimpresiones) avisamos al cliente con el seguimiento.
                If eraNuevoRegistro Then
                    NotificarEntregaAgencia(envioActual)
                End If
            Else
                ' NestoAPI#552 (fase 4): la de GLS, con GlsPorApi = "API", la monta la API (sin grabar en GLS).
                Dim esperandoCaja As EsperandoCajaException = Nothing
                Try
                    Await ImprimirEtiquetaClasica(agenciaDelEnvio, envioActual)
                Catch ex As EsperandoCajaException
                    esperandoCaja = ex
                End Try
                If esperandoCaja IsNot Nothing Then
                    ' NestoAPI#870: GET …/EtiquetaZpl de un reenvío cuya caja no ha vuelto
                    If Not ConfirmarYaEstaAqui(esperandoCaja, "imprimir", "imprimirá la etiqueta") Then
                        Return
                    End If
                    Await ImprimirEtiquetaClasica(agenciaDelEnvio, envioActual, yaEstaAqui:=True)
                End If
            End If

            If Not _facturarAlImprimirEtiqueta Then
                ' Issue #282: Mostrar notificación y poner foco en número de pedido
                _dialogService.ShowNotification("Envío", "Envío insertado correctamente e impresa la etiqueta")
                RaiseEvent SolicitarFocoNumeroPedido(Me, EventArgs.Empty)
                Return
            End If

            ' NestoAPI#592: el mismo camino que la facturación de rutas (albarán, factura, nota de entrega,
            ' traspaso, avisos e impresión). Antes se llamaba aquí a CrearAlbaran + CrearFactura por separado.
            ' NestoAPI#828: con el núcleo del papel del packing (el de F8 en Ariadna): la factura física sale aquí, para meterla en
            ' la caja, y queda apuntada. Desde NestoAPI 6698e846 (10/11/26) la ruta propia también se factura e imprime aquí
            ' (salvo el reparto propio de otro día o aplazado, las notas y los retenidos, que siguen yendo por Facturar rutas).
            Await _facturadorEtiqueta.FacturarEtiquetaAsync(envioActual.Empresa, envioActual.Pedido, envioActual.Numero, _imprimirDocumentoAlFacturar)

            RaiseEvent SolicitarFocoNumeroPedido(Me, EventArgs.Empty)
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"❌ Error en ImprimirEtiquetaPedido: {ex.Message}")
            _dialogService.ShowError(ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Sub

    ''' <summary>
    ''' Registra el envío en su agencia e imprime la etiqueta, preguntando (Sí/No, por defecto No) lo que la API para sin haber
    ''' tocado nada: NestoAPI#870, un reenvío cuya caja no ha vuelto; sugerencia 1773, Reparto propio con un pedido de otra ruta. Con
    ''' Sí se repite la misma llamada confirmando; con No, Nothing.
    ''' </summary>
    Friend Async Function RegistrarPreguntando(agenciaRemota As IAgenciaConGestionRemota, envio As EnviosAgencia) As Task(Of RespuestaAgencia)
        Dim yaEstaAqui As Boolean = False
        Dim confirmarRutaAjena As Boolean = False
        Do
            Dim esperandoCaja As EsperandoCajaException = Nothing
            Dim rutaAjena As RepartoPropioRutaAjenaException = Nothing
            Try
                Return Await agenciaRemota.InsertarYEtiquetar(envio, _servicio, yaEstaAqui, confirmarRutaAjena)
            Catch ex As EsperandoCajaException When Not yaEstaAqui
                esperandoCaja = ex
            Catch ex As RepartoPropioRutaAjenaException When Not confirmarRutaAjena
                rutaAjena = ex
            End Try
            If esperandoCaja IsNot Nothing Then
                If Not ConfirmarYaEstaAqui(esperandoCaja, "imprimir", "imprimirá la etiqueta") Then
                    Return Nothing
                End If
                yaEstaAqui = True
            Else
                If Not _dialogService.ShowConfirmationAnswer(Constantes.Agencias.NOMBRE_AGENCIA_REPARTO_PROPIO, rutaAjena.Message, True) Then
                    Return Nothing
                End If
                confirmarRutaAjena = True
            End If
        Loop
    End Function

    Private _cmdBorrar As ICommand
    Public ReadOnly Property cmdBorrar() As ICommand
        Get
            If _cmdBorrar Is Nothing Then
                _cmdBorrar = ComandosReevaluables.Crear(AddressOf Borrar, AddressOf canBorrar)
            End If
            Return _cmdBorrar
        End Get
    End Property
    Private Function canBorrar(ByVal param As Object) As Boolean
        Return envioActual IsNot Nothing AndAlso Not IsNothing(listaEnvios) AndAlso listaEnvios.Count > 0 AndAlso
        PuedeBorrarEnvio(envioActual.Estado, envioActual.CodigoBarras, AgenciaEfectivaDelEnvio(envioActual).Agencia?.FlujoTramitacion) AndAlso
        (_configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) OrElse _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.FACTURACION))
    End Function

    ''' <summary>
    ''' Nesto#405/Nesto#411: decide si un envío se puede borrar. Un envío EN CURSO con albarán de
    ''' una agencia RegistrarAlImprimir (Innovatrans) YA está registrado en la agencia: desde
    ''' Nesto#411 se PERMITE borrarlo, pero el flujo lo anula primero en la agencia
    ''' (<see cref="RequiereAnulacionRemota"/>) y solo si la agencia confirma se borra de la BD
    ''' (regla API primero, BD después de IAgenciaConGestionRemota). En las TramitarAlCerrar (ASM
    ''' y clásicas) el código se genera en LOCAL y borrar es directo: basta Estado &lt;= 0.
    ''' </summary>
    Public Shared Function PuedeBorrarEnvio(estado As Integer, codigoBarras As String, flujo As TipoFlujoTramitacion?) As Boolean
        Return estado <= 0
    End Function

    ''' <summary>
    ''' Nesto#411: ¿el borrado de este envío exige anularlo ANTES en la agencia? Solo en agencias
    ''' RegistrarAlImprimir con albarán asignado (el envío vive en la plataforma de la agencia;
    ''' borrar solo nuestra BD lo dejaría vivo y facturable allí — caso real 245943, Nesto#405).
    ''' </summary>
    Public Shared Function RequiereAnulacionRemota(estado As Integer, codigoBarras As String, flujo As TipoFlujoTramitacion?) As Boolean
        Return estado <= 0 AndAlso
            flujo.HasValue AndAlso flujo.Value = TipoFlujoTramitacion.RegistrarAlImprimir AndAlso
            Not String.IsNullOrWhiteSpace(codigoBarras)
    End Function

    Private Async Sub Borrar(ByVal param As Object)
        ' Guard defensivo por si el comando se dispara con el botón desactualizado (Nesto#405).
        If Not PuedeBorrarEnvio(envioActual.Estado, envioActual.CodigoBarras, AgenciaEfectivaDelEnvio(envioActual).Agencia?.FlujoTramitacion) Then
            Throw New Exception($"No se puede borrar un envío en estado {envioActual.Estado}.")
        End If

        ' Nesto#411: si el envío ya está registrado en la agencia, hay que anularlo allí PRIMERO;
        ' solo si la agencia confirma se borra de nuestra BD (API primero, BD después).
        Dim anulacionRemota As Boolean = RequiereAnulacionRemota(envioActual.Estado, envioActual.CodigoBarras, AgenciaEfectivaDelEnvio(envioActual).Agencia?.FlujoTramitacion)
        Dim agenciaRemota As IAgenciaConGestionRemota = Nothing
        If anulacionRemota Then
            agenciaRemota = TryCast(AgenciaEfectivaDelEnvio(envioActual).Agencia, IAgenciaConGestionRemota)
            If agenciaRemota Is Nothing Then
                _dialogService.ShowError("El envío ya está registrado en la agencia y esta no permite anularlo desde Nesto.")
                Return
            End If
        End If

        Dim mensajeMostrar = String.Format("¿Confirma que desea borrar el envío del cliente {1}?{0}{0}{2}", Environment.NewLine, envioActual.Cliente?.Trim, envioActual.Direccion)
        If anulacionRemota Then
            mensajeMostrar &= String.Format("{0}{0}El envío se anulará también en la agencia (albarán {1}).", Environment.NewLine, envioActual.CodigoBarras?.Trim)
        End If
        Dim continuar As Boolean
        continuar = _dialogService.ShowConfirmationAnswer("Borrar Envío", mensajeMostrar)
        If Not continuar Then
            Return
        End If

        If anulacionRemota Then
            Dim respuesta As RespuestaAgencia = Await agenciaRemota.AnularEnAgencia(envioActual, _servicio)
            If Not respuesta.Exito Then
                ' La agencia rechazó (p. ej. la ventana de edición del día ya cerró): NO se toca la
                ' BD y el usuario ve el motivo real para saber que toca incidencia con la agencia.
                _dialogService.ShowError($"No se pudo anular el envío en la agencia: {respuesta.TextoRespuestaError}")
                Return
            End If
        End If

        ' Consolidación A2 (20/08/26): si el DELETE falla en el servidor, NO se toca el grid
        ' (antes el envío desaparecía de la lista aunque siguiera vivo en la BD).
        Try
            _servicio.Borrar(envioActual.Numero)
        Catch ex As Exception
            ' Incidencia 1191: la causa de verdad (p. ej. que nació de «Volver a enviar» un devuelto), no el genérico de EF.
            _dialogService.ShowError(ErroresBorradoEnvio.MensajeParaUsuario(ex))
            Return
        End Try
        Dim copiaEnvio = envioActual
        Dim unused1 = listaEnviosPedido.Remove(copiaEnvio)
        Dim unused = listaEnvios.Remove(copiaEnvio)
        envioActual = listaEnvios.LastOrDefault
        OnPropertyChanged(NameOf(listaEnvios))
    End Sub

    ' NestoAPI#259: registra en ELMAH (vía POST /api/Errores) una incidencia/error de agencia desde
    ' Nesto, para detectarlo desde el primer momento. Fire-and-forget y todo en Try: el registro NUNCA
    ' debe romper la operación ni lanzar (mismo patrón que el log del comparador shadow).
    Private Sub RegistrarIncidenciaAgencia(mensaje As String, contexto As String)
        Try
            Dim servicioErrores = Nesto.Infrastructure.Contracts.Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)()
            Dim unused = servicioErrores?.RegistrarErrorAsync(New Exception(mensaje), contexto)
        Catch
            ' nunca lanzar
        End Try
    End Sub

    ' Nesto#359: para agencias sin integración (Canteras) el usuario pega manualmente el
    ' nº de envío que la agencia devuelve por correo. Solo se permite si la agencia lo
    ' declara con IAgencia.PermiteEditarCodigoBarras y el CodigoBarras está vacío (para
    ' no pisar números ya asignados, propios o de tramitados previos).
    Private _cmdPegarCodigoBarras As RelayCommand
    Public Property cmdPegarCodigoBarras As RelayCommand
        Get
            Return _cmdPegarCodigoBarras
        End Get
        Private Set(value As RelayCommand)
            _cmdPegarCodigoBarras = value
        End Set
    End Property
    Private Function CanPegarCodigoBarras() As Boolean
        Return envioActual IsNot Nothing AndAlso
               agenciaEspecifica IsNot Nothing AndAlso
               agenciaEspecifica.PermiteEditarCodigoBarras AndAlso
               String.IsNullOrEmpty(envioActual.CodigoBarras)
    End Function
    Friend Sub OnPegarCodigoBarras()
        Dim mensaje = $"Introduce el nº de envío para el pedido {envioActual.Pedido}:"
        Dim numeroEnvio = _dialogService.GetText("Pegar nº envío", mensaje)
        If String.IsNullOrWhiteSpace(numeroEnvio) Then
            Return
        End If
        Dim codigoPrevio As String = envioActual.CodigoBarras
        envioActual.CodigoBarras = numeroEnvio.Trim()
        ' Consolidación A2 (20/08/26): si el PUT falla, revertir el código en memoria — si no,
        ' el grid enseña un nº de envío que la BD no tiene y CanExecute se queda bloqueado.
        Try
            _servicio.Modificar(envioActual)
        Catch ex As Exception
            envioActual.CodigoBarras = codigoPrevio
            _dialogService.ShowError($"No se pudo guardar el nº de envío: {ex.Message}")
        End Try
        cmdPegarCodigoBarras.NotifyCanExecuteChanged()
        OnPropertyChanged(NameOf(envioActual))
    End Sub

    Private _cmdInsertar As RelayCommand(Of Object)
    Public Property cmdInsertar As RelayCommand(Of Object)
        Get
            Return _cmdInsertar
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdInsertar = value
        End Set
    End Property
    Private Function CanInsertar(arg As Object) As Boolean
        Return Not IsNothing(pedidoSeleccionado) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso Not EstaInsertandoEnvio 'AndAlso pedidoSeleccionado.Empresa <> EMPRESA_ESPEJO
    End Function
    Private Async Sub OnInsertar(arg As Object)
        Try
            Await InsertarEnvioAsync()
        Catch e As EnvioNoTramitadoException
            imprimirEtiqueta = False ' Nesto#568: ya se ha dicho por qué no se tramita
        Catch e As Exception
            imprimirEtiqueta = False
            _dialogService.ShowError(e.Message)
        End Try
    End Sub

    ' Núcleo AWAITABLE de la inserción, compartido por el botón "Insertar" (OnInsertar) y por
    ' "Imprimir e insertar" (ImprimirEInsertar). Tiene que ser awaitable: como precalcula el coste de
    ' la agencia contra el servidor (NestoAPI#238) hay un Await ANTES de InsertarRegistro, y es
    ' InsertarRegistro quien genera el código de barras (agenciaEspecifica.calcularCodigoBarras). Si el
    ' llamante no espera a que termine, imprimiría un envío todavía sin código de barras: regresión por
    ' la que GLS lanzaba "El envío debe tener un código de barras..." al imprimir e insertar.
    Private Async Function InsertarEnvioAsync() As Task
        If EstaInsertandoEnvio Then
            Return
        End If
        Try
            EstaInsertandoEnvio = True
            cmdInsertar.NotifyCanExecuteChanged()
            ' #252: el peso es OBLIGATORIO para tramitar. Sin él, el comparador no puede saber qué
            ' agencia es la más barata (la tarifa depende del peso) y la agencia puede rechazar el envío.
            If Peso <= 0D Then
                Throw New Exception("Indica el peso del envío antes de imprimir: es necesario para elegir la agencia más barata y para tramitar con la agencia.")
            End If
            ' Nesto#586 / NestoAPI#765: una nota de entrega no lleva importes y sale con reembolso 0: ¿hay que cobrar algo?
            If Not ConfirmarReembolsoNotaEntrega() Then
                Throw New Exception(TEXTO_PONER_REEMBOLSO_NOTA)
            End If
            ' NestoAPI#595 (slice 2): con el parámetro InsertarEnvioPorApi = "API" el envío lo crea el servidor (propuesta,
            ' confirmaciones, prepagos, coste, plaza, código de barras y aviso al cliente). La red de cobertura se queda
            ' aquí porque cambia la agencia de la pantalla avisando, como siempre. Si el servidor no lo hace (etiqueta de
            ' recogida, agencia que no soporta), se sigue por el camino de siempre.
            If Await InsertarEnvioPorApiActivo() Then
                Await AsegurarCoberturaDestinoAsync()
                If Await InsertarRegistroPorApi(PeticionEnvioDesdePedido()) Then
                    Return
                End If
            End If
            ' NestoAPI#569: antes del coste (depende del reembolso) y de crear la etiqueta
            DecidirPrepagosAntesDeInsertar()
            ' NestoAPI#679 (pedido 928521): con un enlace de pago sin pagar, ¿seguro que sale contra reembolso?
            If Not Await ConfirmarEnlacesPagoPendientesAsync() Then
                Throw New Exception("Cancelado por el usuario")
            End If
            ' NestoAPI#686 (pedido 928220): al contado con «Mantener junto» y líneas pendientes sale sin reembolso: se pregunta
            If Not Await ConfirmarContadoMantenerJuntoAsync() Then
                Throw New Exception("Cancelado por el usuario")
            End If
            ' Red de seguridad de cobertura: no se puede tramitar por una agencia que no tenga tarifa
            ' para la zona del destino REAL. Puede corregir agenciaSeleccionada (a la más barata que sí
            ' cubra) o lanzar si NINGUNA agencia cubre la zona (lo captura el llamante y avisa).
            Await AsegurarCoberturaDestinoAsync()
            ' NestoAPI#238: el coste de la agencia realmente usada se calcula contra el servidor
            ' (async), así que se obtiene ANTES de abrir el TransactionScope síncrono de InsertarRegistro.
            Dim importeGasto As Decimal = Await ObtenerImporteGastoAgenciaUsadaAsync()
            InsertarRegistro(servicioActual.ServicioId = agenciaEspecifica.ServicioCreaEtiquetaRetorno, importeGasto)
        Finally
            EstaInsertandoEnvio = False
            cmdInsertar.NotifyCanExecuteChanged()
        End Try
    End Function

    ' ===== NestoAPI#595 (slice 2): el envío lo crea el servidor (POST api/EnviosAgencias/DesdePedido) =====

    ''' <summary>Envíos cuyas dimensiones (Canteras) ya se pidieron al crearlos en el servidor: al imprimir no se repiten.</summary>
    Private ReadOnly _enviosConDimensionesDelServidor As New HashSet(Of Integer)

    ''' <summary>NestoAPI#595: lo que InsertarRegistro deja en imprimirEtiqueta (False en una ampliación con los mismos bultos).</summary>
    Friend ReadOnly Property HayQueImprimirEtiqueta As Boolean
        Get
            Return imprimirEtiqueta
        End Get
    End Property

    Friend Async Function InsertarEnvioPorApiActivo() As Task(Of Boolean)
        Try
            Dim valor As String = Await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.InsertarEnvioPorApi)
            Return String.Equals(valor?.Trim(), "API", StringComparison.OrdinalIgnoreCase)
        Catch
            ' Si no se puede leer el parámetro, el camino seguro es el de siempre.
            Return False
        End Try
    End Function

    ''' <summary>
    ''' NestoAPI#595: TODOS los valores de la pantalla (decisión de Carlos, 20/10/26). Si los prepagos ya se decidieron en
    ''' la pantalla (botón «Descontar»), el reembolso ya lo refleja: se manda «no descontar» para que no se pregunte otra vez.
    ''' </summary>
    Friend Function PeticionEnvioDesdePedido() As CrearEnvioDesdePedidoDto
        Return New CrearEnvioDesdePedidoDto With {
            .Empresa = pedidoSeleccionado?.Empresa?.Trim(),
            .Pedido = If(pedidoSeleccionado?.Número, 0),
            .Bultos = CShort(Math.Max(0, Math.Min(bultos, Short.MaxValue))),
            .Peso = Peso,
            .DescontarPrepagos = If(_prepagosDecididos, CType(False, Boolean?), Nothing),
            .EtiquetaRecogida = servicioActual IsNot Nothing AndAlso agenciaEspecifica IsNot Nothing AndAlso
                                servicioActual.ServicioId = agenciaEspecifica.ServicioCreaEtiquetaRetorno,
            .Cambios = New CambiosEnvioDesdePedidoDto With {
                .Agencia = agenciaSeleccionada?.Numero,
                .Servicio = If(servicioActual Is Nothing, CType(Nothing, Short?), CShort(servicioActual.ServicioId)),
                .Horario = CShort(horarioActual.id),
                .Retorno = CShort(retornoActual.id),
                .Reembolso = reembolso,
                .Nombre = nombreEnvio,
                .Direccion = direccionEnvio,
                .CodPostal = codPostalEnvio,
                .Poblacion = poblacionEnvio,
                .Provincia = provinciaEnvio,
                .Pais = paisActual?.Id,
                .Telefono = telefonoEnvio,
                .Movil = movilEnvio,
                .Email = correoEnvio,
                .Atencion = attEnvio,
                .Observaciones = observacionesEnvio
            }
        }
    End Function

    Private Const MAXIMO_RONDAS_ENVIO_DESDE_PEDIDO As Integer = 6

    ''' <summary>
    ''' NestoAPI#595: pide al servidor que cree el envío. Con un 409 pregunta cada pendiente con el diálogo de siempre
    ''' (confirmar, sí/no de los prepagos, las dimensiones de Canteras) y repite con las respuestas. Con el 200 deja el
    ''' envío en las listas y en imprimirEtiqueta lo que diga el servidor. Devuelve False si hay que seguir por el camino
    ''' de siempre (etiqueta de recogida o agencia que el servidor no soporta). Lanza si el usuario cancela o el servidor
    ''' rechaza, como InsertarRegistro.
    ''' </summary>
    Friend Async Function InsertarRegistroPorApi(peticion As CrearEnvioDesdePedidoDto) As Task(Of Boolean)
        Dim direccionPropiaConfirmada As Boolean = False
        For ronda As Integer = 1 To MAXIMO_RONDAS_ENVIO_DESDE_PEDIDO
            Dim resultado As ResultadoEnvioDesdePedidoModel = Await _servicio.CrearEnvioDesdePedido(peticion)
            Select Case resultado.Estado
                Case EstadoEnvioDesdePedido.Creado
                    AplicarEnvioCreadoPorApi(resultado.Creado, direccionPropiaConfirmada, Not String.IsNullOrWhiteSpace(peticion.Dimensiones))
                    Return True
                Case EstadoEnvioDesdePedido.Rechazado
                    If resultado.CodigoError = ContratoEnvioDesdePedido.ERROR_ETIQUETA_RECOGIDA OrElse
                       resultado.CodigoError = ContratoEnvioDesdePedido.ERROR_AGENCIA_NO_SOPORTADA Then
                        Return False
                    End If
                    Throw New Exception(resultado.MensajeError)
                Case Else
                    For Each pendiente As AvisoEnvioDesdePedidoDto In resultado.Pendientes
                        ' Nesto#568: retener y consultar a Administración (o ya consultado): no se sigue con este pedido.
                        If EsAvisoConsultaReembolso(pendiente) OrElse pendiente.Tipo = ConsultaReembolso.TIPO_BLOQUEANTE Then
                            Await ResolverEnlacePagoPendienteAsync(pendiente)
                        End If
                        If Not ResolverPendienteEnvio(pendiente, peticion) Then
                            Throw New Exception("Cancelado por el usuario")
                        End If
                        If pendiente.Codigo = ContratoEnvioDesdePedido.AVISO_DIRECCION_PROPIA Then
                            direccionPropiaConfirmada = True
                        End If
                    Next
            End Select
        Next
        Throw New Exception("El servidor sigue pidiendo confirmaciones para este envío. No se ha grabado nada.")
    End Function

    ''' <summary>NestoAPI#595: pregunta un pendiente del 409 y apunta la respuesta en la petición. False = el usuario cancela.</summary>
    Private Function ResolverPendienteEnvio(pendiente As AvisoEnvioDesdePedidoDto, peticion As CrearEnvioDesdePedidoDto) As Boolean
        Select Case pendiente.Tipo
            Case ContratoEnvioDesdePedido.TIPO_CONFIRMAR
                If Not _dialogService.ShowConfirmationAnswer(TituloPendienteEnvio(pendiente.Codigo), $"{pendiente.Texto}{vbCrLf}{vbCrLf}¿Desea continuar?") Then
                    Return False
                End If
                peticion.Confirmaciones.Add(pendiente.Codigo)
                Return True
            Case ContratoEnvioDesdePedido.TIPO_ELEGIR
                ' NestoAPI#569: la misma pregunta que DecidirPrepagosAntesDeInsertar.
                peticion.DescontarPrepagos = PreguntarDescontarPrepagos()
                _prepagosDecididos = True
                NotificarAvisoPrepagos()
                Return True
            Case ContratoEnvioDesdePedido.TIPO_DATO
                Dim dimensiones As String = _dialogService.GetText("Dimensiones de los bultos",
                    "Indique las dimensiones de los bultos en formato AnchoxAltoxLargo (por ejemplo, 30x20x15):")
                If Not EsFormatoDimensionesValido(dimensiones) Then
                    _dialogService.ShowError("Las dimensiones deben tener el formato número x número x número (por ejemplo, 30x20x15). No se ha guardado nada.")
                    Return False
                End If
                peticion.Dimensiones = dimensiones.Trim()
                Return True
            Case Else
                _dialogService.ShowError(pendiente.Texto)
                Return False
        End Select
    End Function

    Private Shared Function TituloPendienteEnvio(codigo As String) As String
        Select Case codigo
            Case ContratoEnvioDesdePedido.AVISO_SIN_PICKING
                Return "Pedido Sin Picking"
            Case ContratoEnvioDesdePedido.AVISO_AMPLIACION
                Return "Ampliación"
            Case ContratoEnvioDesdePedido.AVISO_DIRECCION_PROPIA
                Return "Envío a Nueva Visión"
            Case ContratoEnvioDesdePedido.AVISO_ENLACE_PAGO_PENDIENTE
                Return "Enlace de pago pendiente"
            Case ContratoEnvioDesdePedido.AVISO_CONTADO_MANTENER_JUNTO
                Return "Contado con «Mantener junto»"
            Case Else
                Return "Envío"
        End Select
    End Function

    ''' <summary>
    ''' NestoAPI#595: el envío que ha grabado el servidor, en la pantalla como lo dejaba InsertarRegistro: envioActual, las
    ''' listas (sustituyendo el que ya estuviera con ese número) e imprimirEtiqueta. La dirección propia y las dimensiones
    ''' ya resueltas no se vuelven a preguntar al imprimir.
    ''' </summary>
    Private Sub AplicarEnvioCreadoPorApi(creado As EnvioDesdePedidoDto, direccionPropiaConfirmada As Boolean, conDimensiones As Boolean)
        Dim envio As EnviosAgencia = creado.Envio
        If direccionPropiaConfirmada Then
            Dim unused = _enviosADireccionPropiaConfirmados.Add(envio.Numero)
        End If
        If conDimensiones Then
            Dim unused = _enviosConDimensionesDelServidor.Add(envio.Numero)
        End If
        If creado.Origen = ContratoEnvioDesdePedido.ORIGEN_PENDIENTE_REUTILIZADO Then
            ' Ya no es pendiente: lo que manda a partir de ahora es lo de la pantalla (como InsertarRegistro).
            _envioPendienteDelPedido = Nothing
        End If
        If listaEnvios Is Nothing Then
            listaEnvios = New ObservableCollection(Of EnviosAgencia)
        End If
        If listaEnviosPedido Is Nothing Then
            listaEnviosPedido = New ObservableCollection(Of EnviosAgencia)
        End If
        SustituirOAnadir(listaEnvios, envio)
        SustituirOAnadir(listaEnviosPedido, envio)
        envioActual = envio
        imprimirEtiqueta = creado.HayQueImprimir
        If creado.Avisos IsNot Nothing AndAlso creado.Avisos.Count > 0 Then
            _dialogService.ShowNotification("Envío", String.Join(Environment.NewLine, creado.Avisos))
        End If
    End Sub

    Private Shared Sub SustituirOAnadir(lista As ObservableCollection(Of EnviosAgencia), envio As EnviosAgencia)
        Dim anterior As EnviosAgencia = lista.FirstOrDefault(Function(e) e IsNot Nothing AndAlso e.Numero = envio.Numero)
        If anterior Is Nothing Then
            lista.Add(envio)
        Else
            lista(lista.IndexOf(anterior)) = envio
        End If
    End Sub

    ' NestoAPI#238: coste de la agencia REALMENTE usada (no la más barata) para guardarlo en
    ' EnviosAgencia.ImporteGasto al imprimir. Best-effort: si el servidor falla o no hay tarifa portada
    ' devuelve 0 y NO rompe el flujo de impresión (el llamante mantiene el comportamiento anterior).
    ' No se pasa servicioId: para una zona dada solo el servicio que la cubre tiene coste finito.
    Private Async Function ObtenerImporteGastoAgenciaUsadaAsync() As Task(Of Decimal)
        Try
            If IsNothing(agenciaSeleccionada) OrElse IsNothing(pedidoSeleccionado) Then Return 0D
            Dim opcion As OpcionEnvioAgencia = Await _comparadorAgencias.CosteAgencia(
                pedidoSeleccionado.Empresa, agenciaSeleccionada.Numero, codPostalEnvio, Peso, reembolso,
                servicioId:=ServicioForzadoParaCoste(), pais:=PaisIsoActual())
            Return If(opcion?.Coste, 0D)
        Catch ex As Exception
            Return 0D
        End Try
    End Function

    ' Red de seguridad de cobertura (requisito Innovatrans): antes de crear la etiqueta, garantiza que
    ' la agencia con la que se va a tramitar TIENE tarifa para la zona del destino real (codPostalEnvio):
    '   - Si la agencia seleccionada no cubre la zona -> cambia a la más barata que sí (p.ej. GLS no
    '     tiene tarifa de Portugal -> Innovatrans).
    '   - Si NINGUNA agencia cubre la zona -> lanza, y el envío NO se tramita (el llamante muestra el error).
    ' Solo se aplica a las agencias del comparador (ASM/Innovatrans). Las manuales (Canteras, o CEX/
    ' Sending en cuarentena) tienen su propia lógica y no pasan por aquí.
    Private Async Function AsegurarCoberturaDestinoAsync() As Task
        If IsNothing(agenciaSeleccionada) OrElse IsNothing(pedidoSeleccionado) Then Return
        If Not EsAgenciaDelComparador(agenciaSeleccionada) Then Return

        Dim empresa As String = pedidoSeleccionado.Empresa
        ' Caso normal primero (1 sola llamada): ¿la agencia seleccionada cubre el destino?
        ' CosteAgencia null = esa agencia no tiene tarifa para esa zona.
        Dim costeSeleccionada As OpcionEnvioAgencia = Await _comparadorAgencias.CosteAgencia(empresa, agenciaSeleccionada.Numero, codPostalEnvio, Peso, reembolso, pais:=PaisIsoActual())
        If costeSeleccionada IsNot Nothing Then
            Return ' la agencia elegida sí cubre la zona: se respeta, sin llamadas extra
        End If

        ' No cubre: buscar la más barata que SÍ cubra (típicamente Innovatrans para Portugal/UE).
        Dim mejor As OpcionEnvioAgencia = Await _comparadorAgencias.MasEconomica(empresa, codPostalEnvio, Peso, reembolso, PaisIsoActual())
        If mejor Is Nothing Then
            Throw New Exception($"Ninguna agencia tiene tarifa para la zona del destino (CP {codPostalEnvio?.Trim()}). No se puede tramitar el envío.")
        End If
        Dim agenciaCubre = listaAgencias?.FirstOrDefault(Function(a) a.Empresa = empresa AndAlso a.Numero = mejor.AgenciaId)
        If agenciaCubre Is Nothing Then
            Throw New Exception($"La agencia seleccionada no tiene tarifa para la zona del destino (CP {codPostalEnvio?.Trim()}) y la recomendada no está disponible. No se puede tramitar.")
        End If
        Dim nombreAnterior As String = agenciaSeleccionada.Nombre?.Trim()
        agenciaSeleccionada = agenciaCubre
        _dialogService.ShowNotification("Agencia cambiada",
            $"{nombreAnterior} no tiene tarifa para el destino (CP {codPostalEnvio?.Trim()}). Se tramitará por {agenciaCubre.Nombre?.Trim()}.")
    End Function

    ' País del destino en ISO 3166-1 alpha-2 (ES, PT, FR...) para el comparador del servidor. El destino
    ' canónico es (codPostalEnvio + país); cada tarifa resuelve su zona puertas adentro. Si no hay país
    ' seleccionado, "ES" (retrocompatible: antes el comparador asumía España).
    Private Function PaisIsoActual() As String
        Return If(paisActual?.CodigoAlfa?.Trim(), "ES")
    End Function

    ' Agencias gestionadas por el comparador del servidor (auto-tarificadas). Las demás (Canteras
    ' manual, CEX/Sending en cuarentena, OnTime) se seleccionan a mano y no pasan por la red de cobertura.
    Private Shared Function EsAgenciaDelComparador(agencia As AgenciasTransporte) As Boolean
        Dim nombre As String = agencia?.Nombre?.Trim()
        Return nombre = "ASM" OrElse nombre = "Innovatrans" OrElse nombre = "CTT"
    End Function

    ''' <summary>
    ''' NestoAPI#847 (sugerencia 1103, Alfredo): «Insertar e Imprimir» otra vez porque la etiqueta no salió ya no crea otro envío
    ''' del reparto propio (la API contesta 409 con el que tiene el pedido). Se ofrece reimprimir la etiqueta de ese envío, sin
    ''' volver a facturar ni avisar al cliente.
    ''' </summary>
    Friend Async Function ReimprimirEnvioRepetidoAsync(repetido As EnvioRepartoPropioRepetidoException) As Task
        Dim continuar As Boolean
        _dialogService.ShowConfirmation("Envío ya creado",
            repetido.Message + vbCrLf + vbCrLf + $"¿Quiere volver a imprimir la etiqueta del envío {repetido.NumeroEnvio}?",
            Sub(r)
                continuar = r.Result = ResultadoBoton.OK
            End Sub)
        If Not continuar Then
            Return
        End If
        Try
            Dim envio As EnviosAgencia = _servicio.CargarListaEnviosPedido(pedidoSeleccionado?.Empresa, If(pedidoSeleccionado?.Número, 0)) _
                ?.FirstOrDefault(Function(e) e.Numero = repetido.NumeroEnvio)
            If envio Is Nothing Then
                _dialogService.ShowError($"No se encuentra el envío {repetido.NumeroEnvio} para reimprimir su etiqueta. Búsquelo en la pestaña de envíos.")
                Return
            End If
            Dim respuesta As RespuestaAgencia = Await ReimprimirEtiquetaEnvio(envio)
            If respuesta Is Nothing OrElse Not respuesta.Exito Then
                _dialogService.ShowError($"No se ha podido reimprimir la etiqueta del envío {envio.Numero}: {respuesta?.TextoRespuestaError}")
                Return
            End If
            envioActual = envio
            _dialogService.ShowNotification("Envío", $"Se ha vuelto a imprimir la etiqueta del envío {envio.Numero} (no se ha creado otro)")
            RaiseEvent SolicitarFocoNumeroPedido(Me, EventArgs.Empty)
        Catch ex As Exception
            _dialogService.ShowError($"No se ha podido reimprimir la etiqueta del envío {repetido.NumeroEnvio}: {ex.Message}")
        End Try
    End Function

    ''' <summary>NestoAPI#847: la reimpresión de la etiqueta de un envío ya registrado (Tramitar es idempotente). Sustituible en los tests.</summary>
    Friend Property ReimprimirEtiquetaEnvio As Func(Of EnviosAgencia, Task(Of RespuestaAgencia)) =
        Function(envio)
            Dim agencia = TryCast(AgenciaEfectivaDelEnvio(envio).Agencia, IAgenciaConGestionRemota)
            If agencia Is Nothing Then
                Throw New Exception("la agencia del envío no está disponible en Nesto para reimprimir")
            End If
            Return agencia.Reimprimir(envio, _servicio, 1, envio.Bultos)
        End Function

    Private _cmdImprimirEInsertar As ICommand
    Public ReadOnly Property cmdImprimirEInsertar() As ICommand
        Get
            If _cmdImprimirEInsertar Is Nothing Then
                _cmdImprimirEInsertar = ComandosReevaluables.Crear(AddressOf ImprimirEInsertar, AddressOf CanImprimirEInsertar)
            End If
            Return _cmdImprimirEInsertar
        End Get
    End Property
    Private Function CanImprimirEInsertar(ByVal param As Object) As Boolean
        Return Not EstaOcupado AndAlso CanInsertar(Nothing)
    End Function
    Private Async Sub ImprimirEInsertar(ByVal param As Object)
        Dim repetido As EnvioRepartoPropioRepetidoException = Nothing
        Try
            ' Esperar a que la inserción TERMINE (es la que genera el código de barras) antes de imprimir.
            ' Antes era cmdInsertar.Execute (fire-and-forget); al volverse async la inserción (NestoAPI#238
            ' precalcula el coste con un Await previo a InsertarRegistro), la impresión se adelantaba al
            ' código de barras y GLS lanzaba "El envío debe tener un código de barras...".
            Await InsertarEnvioAsync()
            If imprimirEtiqueta Then
                ' Issue #282: ImprimirEtiquetaPedido es Async y maneja su propia notificación y foco
                ' No debemos levantar el evento aquí porque causaría condición de carrera
                cmdImprimirEtiquetaPedido.Execute(Nothing)
                Return
            End If
        Catch ex As EnvioNoTramitadoException
            imprimirEtiqueta = False ' Nesto#568: ya se ha dicho por qué no se tramita
            Return
        Catch ex As EnvioRepartoPropioRepetidoException
            repetido = ex ' NestoAPI#847: VB no deja Await en un Catch
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
            Return
        End Try
        If repetido IsNot Nothing Then
            Await ReimprimirEnvioRepetidoAsync(repetido)
            Return
        End If
        ' Solo llegamos aquí si NO se imprime etiqueta (envío ampliado)
        _dialogService.ShowNotification("Envío", "Envío ampliado correctamente")
        RaiseEvent SolicitarFocoNumeroPedido(Me, EventArgs.Empty)
    End Sub

    Private _cmdCargarEstado As RelayCommand(Of Object)
    Public Property cmdCargarEstado As RelayCommand(Of Object)
        Get
            Return _cmdCargarEstado
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdCargarEstado = value
        End Set
    End Property
    Private Function CanCargarEstado(arg As Object) As Boolean
        Return Not IsNothing(envioActual) AndAlso Not IsNothing(listaEnviosPedido) AndAlso listaEnviosPedido.Count > 0 'AndAlso Not IsNothing(agenciaEspecifica)
        'Return True
    End Function
    Private Sub OnCargarEstado(arg As Object)
        If IsNothing(envioActual) Then
            mensajeError = "No se puede cargar el estado porque no hay ningún envío seleccionado"
            Return
        End If
        Try
            XMLdeEstado = agenciaEspecifica.cargarEstado(envioActual)
            estadoEnvioCargado = agenciaEspecifica.transformarXMLdeEstado(XMLdeEstado)
            ' NestoAPI#258 slice (b.2): la selección de la última digitalización la hace el VM
            ' (antes la seteaba AgenciaASM por dentro, tocando estado del VM). Uniforme para
            ' todas las agencias: sin digitalizaciones queda Nothing (además evita arrastrar
            ' la de un envío anterior).
            digitalizacionActual = estadoEnvioCargado?.listaDigitalizaciones?.LastOrDefault
            cmdDescargarImagen.NotifyCanExecuteChanged()
            mensajeError = "Estado del envío " + envioActual.Numero.ToString + " cargado correctamente"
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        End Try
    End Sub

    Private _cmdCargarDatos As RelayCommand
    Public Property cmdCargarDatos As RelayCommand
        Get
            Return _cmdCargarDatos
        End Get
        Private Set(value As RelayCommand)
            _cmdCargarDatos = value
        End Set
    End Property
    Private Async Function OnCargarDatos() As Task
        Try
            empresaDefecto = String.Format("{0,-3}", Await _configuracion.leerParametro("1", "EmpresaPorDefecto")).Trim()
            If IsNothing(listaEmpresas) Then
                listaEmpresas = _servicio.CargarListaEmpresas()
            End If

            numeroPedido = Await _configuracion.leerParametro(empresaDefecto, "UltNumPedidoVta")

            If IsNothing(empresaSeleccionada) Then
                empresaSeleccionada = (From e In listaEmpresas Where e.Número.Trim() = empresaDefecto).SingleOrDefault
            End If

            If IsNothing(listaEnvios) Then
                listaEnvios = New ObservableCollection(Of EnviosAgencia)
            End If
            listaPendientes = New ObservableCollection(Of EnvioAgenciaWrapper)

            If IsNothing(agenciaSeleccionada) Then
                agenciaSeleccionada = listaAgencias.FirstOrDefault
            End If

            bultos = 1
            fechaFiltro = Today

            'If Not IsNothing(agenciaSeleccionada) Then
            '    listaEnvios = servicio.CargarListaEnvios(agenciaSeleccionada.Numero)
            'End If
            If IsNothing(envioActual) Then
                envioActual = listaEnvios.LastOrDefault
            End If

            'listaEnviosTramitados = servicio.CargarListaEnviosTramitadosPorFecha(empresaSeleccionada.Número, fechaFiltro)
            'listaReembolsosSeleccionados = New ObservableCollection(Of EnviosAgencia)
        Catch ex As Exception
            Throw ex
        End Try

    End Function

    Private _cmdAgregarReembolsoContabilizar As RelayCommand(Of Object)
    Public Property cmdAgregarReembolsoContabilizar As RelayCommand(Of Object)
        Get
            Return _cmdAgregarReembolsoContabilizar
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdAgregarReembolsoContabilizar = value
        End Set
    End Property
    Private Function CanAgregarReembolsoContabilizar(arg As Object) As Boolean
        Return Not IsNothing(lineaReembolsoSeleccionado)
    End Function
    Private Sub OnAgregarReembolsoContabilizar(arg As Object)
        If Not IsNothing(lineaReembolsoSeleccionado) Then
            listaReembolsosSeleccionados.Add(lineaReembolsoSeleccionado)
            Dim unused = listaReembolsos.Remove(lineaReembolsoSeleccionado)
            OnPropertyChanged(NameOf(sumaSeleccionadas))
            OnPropertyChanged(NameOf(sumaReembolsos))
            cmdContabilizarReembolso.NotifyCanExecuteChanged()
        Else
            mensajeError = "No hay ninguna línea seleccionada"
        End If
    End Sub

    Private _cmdQuitarReembolsoContabilizar As RelayCommand(Of Object)
    Public Property cmdQuitarReembolsoContabilizar As RelayCommand(Of Object)
        Get
            Return _cmdQuitarReembolsoContabilizar
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdQuitarReembolsoContabilizar = value
        End Set
    End Property
    Private Function CanQuitarReembolsoContabilizar(arg As Object) As Boolean
        Return Not IsNothing(lineaReembolsoContabilizar)
    End Function
    Private Sub OnQuitarReembolsoContabilizar(arg As Object)
        If Not IsNothing(lineaReembolsoContabilizar) Then
            listaReembolsos.Add(lineaReembolsoContabilizar)
            Dim unused = listaReembolsosSeleccionados.Remove(lineaReembolsoContabilizar)
            OnPropertyChanged(NameOf(sumaSeleccionadas))
            OnPropertyChanged(NameOf(sumaReembolsos))
            cmdContabilizarReembolso.NotifyCanExecuteChanged()
        Else
            mensajeError = "No hay ninguna línea seleccionada"
        End If
    End Sub

    Private _cmdContabilizarReembolso As RelayCommand(Of Object)
    Public Property cmdContabilizarReembolso As RelayCommand(Of Object)
        Get
            Return _cmdContabilizarReembolso
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdContabilizarReembolso = value
        End Set
    End Property
    Private Function CanContabilizarReembolso(arg As Object) As Boolean
        Return (Not IsNothing(numClienteContabilizar) AndAlso numClienteContabilizar.Length > 0 AndAlso Not IsNothing(listaReembolsosSeleccionados) AndAlso listaReembolsosSeleccionados.Count > 0) Or MODO_CUADRE
    End Function
    Private Async Sub OnContabilizarReembolso(arg As Object)
        Dim continuar As Boolean
        _dialogService.ShowConfirmation("Contabilizar", "¿Desea contabilizar?", Sub(r)
                                                                                    continuar = r.Result = ResultadoBoton.OK
                                                                                End Sub)
        If Not continuar OrElse IsNothing(listaReembolsosSeleccionados) Then
            Return
        End If

        ' Comprobamos si existe el cliente
        If Not _servicio.ExisteClientePrincipalActivo(empresaSeleccionada.Número, numClienteContabilizar) Then
            _dialogService.ShowError("El cliente " + numClienteContabilizar + " no existe en " + empresaSeleccionada.Nombre)
            Return
        End If

        ' Nesto#415 / Nesto#340 (A4.3): el pago lo contabiliza el servidor en una transacción. El camino
        ' de Entity Framework se borró el 23/09/26 tras validarlo en vivo (asiento 1201979 del 21/09).
        Await PagarReembolsosSeleccionadosPorApi(empresaSeleccionada.Número, numClienteContabilizar,
                                                agenciaSeleccionada.Numero, listaReembolsosSeleccionados.ToList())
    End Sub

    ''' <summary>
    ''' Nesto#415 / Nesto#340 (A4.3): el pago lo contabiliza el servidor en una transacción (apuntes
    ''' + prdContabilizar + FechaPagoReembolso). Aquí solo se refleja: los envíos pagados salen de la
    ''' lista de reembolsos (antes se quedaban en pantalla hasta recargar y se podían volver a
    ''' seleccionar) y se vacía la selección. Friend, con los datos por parámetro, para probarlo sin UI.
    ''' </summary>
    Friend Async Function PagarReembolsosSeleccionadosPorApi(empresa As String, cliente As String, agencia As Integer,
                                                             seleccionados As List(Of EnviosAgencia)) As Task
        Try
            Dim resultado As ResultadoPagoReembolsosDto = Await _servicio.PagarReembolsos(New PagoReembolsosDto With {
                .Empresa = empresa?.Trim(),
                .Cliente = cliente?.Trim(),
                .Agencia = agencia,
                .NumerosEnvio = seleccionados.Select(Function(e) e.Numero).ToList()
            })

            For Each envio As EnviosAgencia In seleccionados
                envio.FechaPagoReembolso = Today
                Dim unused1 = listaReembolsos?.Remove(envio)
            Next
            listaReembolsosSeleccionados = New ObservableCollection(Of EnviosAgencia)
            OnPropertyChanged(NameOf(sumaContabilidad))
            OnPropertyChanged(NameOf(descuadreContabilidad))
            OnPropertyChanged(NameOf(sumaReembolsos))
            _dialogService.ShowNotification("Contabilizado Correctamente", "Nº Asiento: " + resultado.Asiento.ToString)
        Catch ex As Exception
            ' Nesto#448: detalle al usuario + ELMAH.
            Dim unused9 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.PagarReembolsosSeleccionadosPorApi")
            _dialogService.ShowError("Se ha producido un error y no se han grabado los datos:" + vbCr + ex.Message)
        End Try
    End Function

    Private _cmdDescargarImagen As RelayCommand(Of Object)
    Public Property cmdDescargarImagen As RelayCommand(Of Object)
        Get
            Return _cmdDescargarImagen
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdDescargarImagen = value
        End Set
    End Property
    Private Function CanDescargarImagen(arg As Object) As Boolean
        Return Not IsNothing(digitalizacionActual)
    End Function
    Private Sub OnDescargarImagen(arg As Object)
        Dim saveDialog As New SaveFileDialog With {
            .Title = "Guardar justificante de entrega",
            .Filter = "Imagen (*.jpg)|*.jpg"
        }
        Dim unused = saveDialog.ShowDialog()

        'exit if no file selected
        If saveDialog.FileName = "" Then
            Exit Sub
        End If

        Dim cln As New System.Net.WebClient
        cln.DownloadFile(digitalizacionActual.urlDigitalizacion, saveDialog.FileName)

        mensajeError = "Guardada en " + saveDialog.FileName
    End Sub



    Private _cmdModificar As RelayCommand(Of Object)
    Public Property cmdModificar As RelayCommand(Of Object)
        Get
            Return _cmdModificar
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdModificar = value
        End Set
    End Property
    Private Function CanModificar(arg As Object) As Boolean
        Return Not IsNothing(envioActual)
    End Function
    Private Sub OnModificar(arg As Object)
        Dim mensajeMostrar = String.Format("¿Confirma que desea modificar el envío del cliente {1}?{0}{0}{2}", Environment.NewLine, envioActual.Cliente?.Trim, envioActual.Direccion)
        Dim continuar As Boolean
        _dialogService.ShowConfirmation("Modificar Envío", mensajeMostrar, Sub(r)
                                                                               continuar = r.Result = ResultadoBoton.OK
                                                                           End Sub)
        If Not continuar Then
            Return
        End If

        ' Consolidación A2 (20/08/26): sin este Try, el PUT fallido escapaba al handler global.
        Try
            If Not GuardarConfirmandoConLaAgencia(envioActual) Then
                ' Nesto#564: no se ha guardado nada; la fila vuelve a lo que hay en la base de datos.
                RecargarEnvioActual()
            End If
        Catch ex As EnvioRepartoPropioBloqueadoException
            ' Carlos 20/11/26: la API no ha tocado nada (lo lleva un repartidor…): su texto tal cual y la fila como está en la BD
            _dialogService.ShowError(ex.Message)
            Try
                RecargarEnvioActual()
            Catch
                ' si no se puede recargar, al menos el usuario ya sabe que no se ha guardado
            End Try
        Catch ex As Exception
            _dialogService.ShowError($"No se pudo modificar el envío: {ex.Message}")
        End Try
    End Sub

    ''' <summary>
    ''' NestoAPI#725 / Nesto#564 (Carlos, 28/10/26, envío 249990): guarda el envío con el PUT genérico. Si está registrado en
    ''' CTT/Innovatrans y cambia algún dato que viajó a la agencia, la API contesta 409 (<see cref="CambioSinAgenciaException"/>)
    ''' y se pide confirmación en rojo dos veces, la segunda con quién se habló en la agencia y cuándo; con ella se repite el PUT
    ''' marcado como confirmado por la agencia. Devuelve False si la persona no lo confirma (no se ha guardado nada). Los demás
    ''' errores se lanzan, como antes.
    ''' </summary>
    Friend Function GuardarConfirmandoConLaAgencia(envio As EnviosAgencia, Optional quitarRetorno As Boolean = False) As Boolean
        Try
            ' Sugerencia 906: en Pendientes el retorno lo cambia el usuario en el combo del propio pendiente.
            If quitarRetorno AndAlso envio.Estado < Constantes.Agencias.ESTADO_INICIAL_ENVIO AndAlso envio.Retorno = 0 Then
                _servicio.ModificarQuitandoRetorno(envio)
            Else
                _servicio.Modificar(envio)
            End If
            Return True
        Catch ex As EsperandoCajaException
            ' NestoAPI#870: pasar a en curso (o tramitar) a mano un reenvío cuya caja no ha vuelto. Sí = repetir forzando.
            If Not ConfirmarYaEstaAqui(ex, "guardar", "guardará el envío") Then
                Return False
            End If
            _servicio.ModificarYaEstaAqui(envio, quitarRetorno AndAlso envio.Estado < Constantes.Agencias.ESTADO_INICIAL_ENVIO AndAlso envio.Retorno = 0)
            Return True
        Catch ex As CambioSinAgenciaException
            Dim confirmacion As String = PeticionCambioSinAgencia.Pedir(_dialogService, ex.Campos)
            If String.IsNullOrWhiteSpace(confirmacion) Then
                _dialogService.ShowNotification("Modificar Envío", $"No se ha guardado ningún cambio del envío {envio.Numero}.")
                Return False
            End If
            _servicio.ModificarConfirmadoConLaAgencia(envio, confirmacion)
            _dialogService.ShowNotification("Modificar Envío",
                $"Cambio del envío {envio.Numero} guardado SOLO en nuestro sistema ({String.Join(", ", ex.Campos)}). " &
                $"Queda registrado en el historial del envío como confirmado por la agencia: «{confirmacion}».")
            Return True
        End Try
    End Function

    ''' <summary>Nesto#564: deshace lo editado en la fila de En curso volviendo a leer los envíos de la agencia.</summary>
    Private Sub RecargarEnvioActual()
        If agenciaSeleccionada Is Nothing Then
            Return
        End If
        Dim numero As Integer = If(envioActual?.Numero, 0)
        listaEnvios = _servicio.CargarListaEnvios(agenciaSeleccionada.Numero)
        If listaEnvios IsNot Nothing Then
            envioActual = listaEnvios.FirstOrDefault(Function(e) e.Numero = numero)
        End If
    End Sub


    Private _cmdModificarEnvio As RelayCommand(Of Object)
    Public Property cmdModificarEnvio As RelayCommand(Of Object)
        Get
            Return _cmdModificarEnvio
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdModificarEnvio = value
        End Set
    End Property
    Private Function CanModificarEnvio(arg As Object) As Boolean
        Return sePuedeModificarReembolso
    End Function
    Private Async Sub OnModificarEnvio(arg As Object)
        Dim mensajeMostrar = MensajeConfirmarModificarEnvio(envioActual.Cliente, envioActual.Direccion, envioActual.Reembolso, CDec(reembolsoModificar),
                                                            envioActual.Retorno, CShort(retornoModificar.id))
        Dim continuar As Boolean
        _dialogService.ShowConfirmation("Modificar Envío", mensajeMostrar, Sub(r)
                                                                               continuar = r.Result = ResultadoBoton.OK
                                                                           End Sub)
        If Not continuar Then
            Return
        End If

        ' Nesto#340 (A4.4): lo hace el servidor (el camino de Entity Framework se borró el 23/09/26).
        Await ModificarEnvioPorApi(envioActual, reembolsoModificar, retornoModificar, estadoModificar, False, fechaEntregaModificar)
    End Sub

    ''' <summary>
    ''' NestoAPI#597 (sustituye al aviso de #512): qué pasa con la agencia lo decide el servidor al guardar
    ''' (Innovatrans/CTT con la etiqueta viva: se reenvía; GLS sin cerrar: viaja en el cierre; ya cerrado: hay
    ''' que pedírselo; entregado: no se deja). Antes de guardar no se puede saber, así que el aviso es neutro y
    ''' lo que ha pasado se enseña después con el Aviso de la respuesta.
    ''' </summary>
    Friend Const AVISO_PREVIO_CAMBIO_AGENCIA As String =
        "Según la agencia, el cambio se reenviará, viajará en el cierre o habrá que pedírselo: al guardar te diremos qué ha pasado."

    Friend Shared Function MensajeConfirmarModificarEnvio(cliente As String, direccion As String, reembolsoActual As Decimal, reembolsoNuevo As Decimal,
                                                          Optional retornoActual As Short = 0, Optional retornoNuevo As Short = 0) As String
        Dim mensaje = String.Format("¿Confirma que desea modificar el envío del cliente {1}?{0}{0}{2}", Environment.NewLine, cliente?.Trim, direccion)
        If reembolsoNuevo <> reembolsoActual OrElse retornoNuevo <> retornoActual Then
            mensaje &= Environment.NewLine & Environment.NewLine & AVISO_PREVIO_CAMBIO_AGENCIA
        End If
        Return mensaje
    End Function

    ''' <summary>
    ''' NestoAPI#597: imprime la etiqueta nueva que devuelve ModificarDatos cuando el servidor ha reenviado el envío a la
    ''' agencia. Por defecto, con la Zebra de la agencia del envío (AgenciaGestionadaPorApi.ImprimirEtiquetaZpl, lo mismo
    ''' que al tramitar o modificar la dirección). Se puede cambiar en los tests.
    ''' </summary>
    Friend Property ImprimirEtiquetaNueva As Func(Of EnviosAgencia, ResultadoModificacionEnvioDto, Task) =
        Function(envio, resultado)
            Dim agencia = TryCast(AgenciaEfectivaDelEnvio(envio).Agencia, AgenciaGestionadaPorApi)
            If agencia Is Nothing Then
                Throw New Exception("la agencia del envío no está disponible en Nesto para imprimir")
            End If
            Return agencia.ImprimirEtiquetaZpl(envio, resultado.EtiquetaCodificacion, resultado.EtiquetaContenido)
        End Function

    Private _cmdImprimirManifiesto As RelayCommand(Of Object)
    Public Property cmdImprimirManifiesto As RelayCommand(Of Object)
        Get
            Return _cmdImprimirManifiesto
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdImprimirManifiesto = value
        End Set
    End Property
    Private Function CanImprimirManifiesto(arg As Object) As Boolean
        Return Not IsNothing(listaEnviosTramitados) AndAlso listaEnviosTramitados.Any
    End Function
    Private Async Sub OnImprimirManifiesto(arg As Object)
        ' Nesto#340 (RDLC→QuestPDF): el manifiesto lo renderiza el backend (era el último
        ' informe RDLC pendiente); aquí solo se descarga el PDF y se abre.
        Dim pdf As Byte() = Await _servicioInformes.DescargarManifiestoAgenciaPdf(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
        Dim fileName As String = Path.GetTempPath + "InformeManifiestoAgencia.pdf"
        File.WriteAllBytes(fileName, pdf)
        Dim unused = Process.Start(New ProcessStartInfo(fileName) With {
            .UseShellExecute = True
        })
    End Sub

    Private _cmdRecibirRetorno As RelayCommand(Of Object)
    Public Property cmdRecibirRetorno As RelayCommand(Of Object)
        Get
            Return _cmdRecibirRetorno
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdRecibirRetorno = value
        End Set
    End Property
    Private Function CanRecibirRetorno(arg As Object) As Boolean
        Return Not IsNothing(lineaRetornoSeleccionado)
    End Function
    Private Async Sub OnRecibirRetorno(arg As Object)
        Await RecibirRetornoSeleccionado()
    End Sub

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A4.2): la fecha de recepción del retorno la estampa el servidor
    ''' (POST EnviosAgencias/{n}/RecibirRetorno); antes era un UPDATE por Entity Framework aquí
    ''' mismo. Friend para poder probar el flujo (confirmación, quitar de la lista, error) sin UI.
    ''' </summary>
    Friend Async Function RecibirRetornoSeleccionado() As Task
        Dim retorno As EnviosAgencia = lineaRetornoSeleccionado
        If IsNothing(retorno) Then
            mensajeError = "No hay ninguna línea seleccionada"
            Return
        End If

        Dim mensajeMostrar As String = String.Format("¿Confirma que ha recibido el retorno del pedido {0}?", retorno.Pedido.ToString)
        Dim continuar As Boolean
        _dialogService.ShowConfirmation("Retorno", mensajeMostrar, Sub(r)
                                                                       continuar = r.Result = ResultadoBoton.OK
                                                                   End Sub)
        If Not continuar Then
            Return
        End If

        Try
            retorno.FechaRetornoRecibido = Await _servicio.RecibirRetorno(retorno.Numero)
            mensajeError = "Fecha retorno del cliente " + retorno.Cliente?.Trim + " actualizada correctamente"
            Dim unused = listaRetornos?.Remove(retorno)
        Catch ex As Exception
            ' Nesto#448: detalle al usuario + ELMAH, que el mensaje genérico de antes no dejaba rastro.
            mensajeError = "Se ha producido un error al actualizar la fecha del retorno"
            Dim unused9 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.RecibirRetornoSeleccionado")
            _dialogService.ShowError("No se ha podido actualizar la fecha del retorno:" + vbCr + ex.Message)
        End Try
    End Function

    Private _cmdRehusarEnvio As RelayCommand(Of Object)
    Public Property cmdRehusarEnvio As RelayCommand(Of Object)
        Get
            Return _cmdRehusarEnvio
        End Get
        Private Set(value As RelayCommand(Of Object))
            _cmdRehusarEnvio = value
        End Set
    End Property
    Private Function CanRehusarEnvio(arg As Object) As Boolean
        Return Not IsNothing(envioActual) AndAlso IsNothing(envioActual.FechaPagoReembolso)
    End Function
    Private Async Sub OnRehusarEnvio(arg As Object)
        ' Nesto#393: listaTiposRetorno se puebla al seleccionar agencia (ActualizarListas); si aún no
        ' está cargada (o falta la agencia / el envío actual), el LINQ sobre Nothing lanzaba
        ' ArgumentNullException ("source"). Guarda defensiva con aviso al usuario.
        If IsNothing(agenciaEspecifica) OrElse IsNothing(listaTiposRetorno) OrElse IsNothing(envioActual) Then
            _dialogService.ShowError("No se puede rehusar el envío: seleccione una agencia y un envío primero.")
            Return
        End If
        Dim tipoRetorno As tipoIdDescripcion = (From l In listaTiposRetorno Where l.id = agenciaEspecifica.retornoObligatorio).FirstOrDefault
        Await ModificarEnvioPorApi(envioActual, 0, tipoRetorno, envioActual.Estado, True, envioActual.FechaEntrega)
    End Sub

    ''' <summary>
    ''' Nesto#340 (A4.4): la modificación de un envío tramitado la hace el servidor en una transacción
    ''' (historia, desliquidar, deshago/rehago en _Reembolso, RHS al rehusar). Aquí quedan las dos
    ''' comprobaciones de siempre (ya cobrado, importe desproporcionado) y reflejar el resultado.
    ''' Friend para probarlo sin UI.
    ''' </summary>
    Friend Async Function ModificarEnvioPorApi(envio As EnviosAgencia, reembolso As Double, retorno As tipoIdDescripcion,
                                              estado As Integer, rehusar As Boolean, fechaEntrega As Date?) As Task
        ' Carlos 14/12/16: no se pueden modificar los envíos que estén cobrados
        If Not IsNothing(envio.FechaPagoReembolso) Then
            _dialogService.ShowError(MensajeNoSePuedeModificar(envio))
            Return
        End If
        If Math.Abs(reembolso) > Math.Abs(envio.Reembolso * 10) Then 'es demasiado grande
            Dim continuar As Boolean
            _dialogService.ShowConfirmation("¡Atención!", String.Format("¿Es correcto el importe de {0}?", reembolso.ToString("C")), Sub(r)
                                                                                                                                  continuar = r.Result = ResultadoBoton.OK
                                                                                                                              End Sub)
            If Not continuar Then
                Return
            End If
        End If

        Dim retornoAnterior As Byte = envio.Retorno
        Dim descripcionAnterior As String = listaTiposRetorno?.FirstOrDefault(Function(l) l.id = retornoAnterior).descripcion
        Try
            Dim resultado As ResultadoModificacionEnvioDto = Await _servicio.ModificarDatosEnvio(envio.Numero, New ModificarDatosEnvioDto With {
                .Reembolso = CDec(reembolso),
                .Retorno = retorno.id,
                .RetornoAnteriorDescripcion = descripcionAnterior,
                .Estado = CShort(estado),
                .FechaEntrega = fechaEntrega,
                .Rehusar = rehusar,
                .Observaciones = observacionesModificacion
            })

            ' El servidor ya lo ha guardado: se refleja en la entidad de la pantalla sin recargar.
            envio.Reembolso = CDec(reembolso)
            envio.Retorno = retorno.id
            envio.Estado = CShort(estado)
            envio.FechaEntrega = fechaEntrega
            ' NestoAPI#597: CTT anula y registra otro albarán; el envío de la pantalla se queda con el nuevo.
            If Not String.IsNullOrWhiteSpace(resultado.Albaran) Then
                envio.CodigoBarras = resultado.Albaran
            End If
            OnPropertyChanged(NameOf(listaEnviosTramitados))
            mensajeError = resultado.Mensaje
            Await MostrarLoQuePasoConLaAgencia(envio, resultado)
        Catch ex As Exception
            ' Nesto#448: detalle al usuario + ELMAH.
            If Not TypeOf ex Is EnvioRepartoPropioBloqueadoException Then
                Dim unused9 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.ModificarEnvioPorApi")
            End If
            _dialogService.ShowError(MensajeErrorEnvio("Se ha producido un error y no se han grabado los datos:" + vbCr, ex))
        End Try
    End Function

    Friend Const MENSAJE_MODIFICAR_COBRADO As String = "No se puede modificar este envío, porque ya está cobrado"
    Friend Const MENSAJE_MODIFICAR_REPARTO_PROPIO_TRAMITADO As String =
        "Para cambiar un envío del reparto propio ya tramitado, anúlelo (vuelve a Pendientes), corríjalo y vuelva a imprimir la etiqueta."

    ''' <summary>
    ''' Novedades 1162: en el reparto propio la FechaPagoReembolso nace puesta con el reembolso (NestoAPI#778), así que «ya está
    ''' cobrado» no era verdad: se dice qué hacer.
    ''' </summary>
    Friend Shared Function MensajeNoSePuedeModificar(envio As EnviosAgencia) As String
        Return If(EsRepartoPropio(envio), MENSAJE_MODIFICAR_REPARTO_PROPIO_TRAMITADO, MENSAJE_MODIFICAR_COBRADO)
    End Function

    ''' <summary>
    ''' NestoAPI#597: tras guardar, el Aviso del servidor (reenviado / viaja en el cierre / pídeselo a la agencia) y, si
    ''' la agencia ha dado etiqueta nueva, a la Zebra. Los datos ya están guardados: un fallo al imprimir no es
    ''' «no se han grabado», es «reimprímela».
    ''' </summary>
    Private Async Function MostrarLoQuePasoConLaAgencia(envio As EnviosAgencia, resultado As ResultadoModificacionEnvioDto) As Task
        Dim errorImpresion As Exception = Nothing
        If Not String.IsNullOrEmpty(resultado.EtiquetaContenido) Then
            Try
                Await ImprimirEtiquetaNueva(envio, resultado)
            Catch ex As Exception
                errorImpresion = ex
            End Try
        End If

        If errorImpresion IsNot Nothing Then
            Await RegistrarErrorAgenciaEnElmah(errorImpresion, "AgenciasViewModel.MostrarLoQuePasoConLaAgencia")
            _dialogService.ShowError($"{resultado.Aviso}{Environment.NewLine}{Environment.NewLine}" &
                $"No se ha podido imprimir la etiqueta nueva ({errorImpresion.Message}): reimprímela desde Agencias.")
        ElseIf Not String.IsNullOrWhiteSpace(resultado.Aviso) Then
            _dialogService.ShowNotification("Modificar Envío", resultado.Aviso)
        End If
        If Not String.IsNullOrWhiteSpace(resultado.Aviso) Then
            mensajeError = $"{resultado.Mensaje} {resultado.Aviso}"
        End If
    End Function

    Public Property BorrarEnvioPendienteCommand() As RelayCommand
    Private Function CanBorrarEnvioPendiente() As Boolean
        Return Not IsNothing(EnvioPendienteSeleccionado) AndAlso
            (_configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) OrElse _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.FACTURACION))
    End Function
    Private Async Sub OnBorrarEnvioPendiente()
        ' Nesto#411: aunque esté en la pestaña de Pendientes, si tiene albarán ya está registrado en
        ' la agencia (p.ej. tramitado pero aún sin "cerrar el día"): se anula PRIMERO en la agencia
        ' y solo si esta confirma se borra de la BD (API primero, BD después). Antes se bloqueaba.
        Dim agenciaRemota As IAgenciaConGestionRemota = Nothing
        If Not String.IsNullOrWhiteSpace(EnvioPendienteSeleccionado?.CodigoBarras) Then
            agenciaRemota = TryCast(AgenciaEfectiva(EnvioPendienteSeleccionado.Agencia).Agencia, IAgenciaConGestionRemota)
        End If
        ' Envío 251983 (17/12/26): en GLS el código lo calcula Nesto en local; que GLS lo tenga lo decide la API preguntando a GLS
        Dim respuestaApi As PuedeBorrarPendienteModel = Nothing
        If agenciaRemota Is Nothing AndAlso Not String.IsNullOrWhiteSpace(EnvioPendienteSeleccionado?.CodigoBarras) Then
            respuestaApi = Await _servicio.PuedeBorrarPendiente(EnvioPendienteSeleccionado.Numero)
        End If
        Dim motivoNoSePuede As String = Nothing
        Dim accion = ReglaBorrarPendiente.Decidir(EnvioPendienteSeleccionado?.CodigoBarras, agenciaRemota IsNot Nothing, respuestaApi, motivoNoSePuede)
        If accion = AccionBorrarPendiente.NoSePuede Then
            _dialogService.ShowError(motivoNoSePuede)
            Return
        End If
        Dim anulacionRemota As Boolean = accion = AccionBorrarPendiente.AnularEnAgenciaYBorrar
        Dim mensajeMostrar = String.Format("¿Confirma que desea borrar el envío pendiente del cliente {1}?{0}{0}{2}", Environment.NewLine, EnvioPendienteSeleccionado.Cliente?.Trim, EnvioPendienteSeleccionado.Direccion)
        If anulacionRemota Then
            mensajeMostrar &= String.Format("{0}{0}El envío se anulará también en la agencia (albarán {1}).", Environment.NewLine, EnvioPendienteSeleccionado.CodigoBarras?.Trim)
        End If
        Dim continuar As Boolean
        continuar = _dialogService.ShowConfirmationAnswer("Borrar Envío", mensajeMostrar)
        If Not continuar Then
            Return
        End If

        If anulacionRemota Then
            ' La estrategia trabaja con la entidad; el wrapper de pendientes no la envuelve, así que
            ' se construye una ligera con lo que AnularEnAgencia necesita (el número identifica el
            ' envío en el servidor, que es quien anula y actualiza su BD).
            Dim envioAnular As New EnviosAgencia With {
                .Numero = EnvioPendienteSeleccionado.Numero,
                .CodigoBarras = EnvioPendienteSeleccionado.CodigoBarras,
                .Estado = EnvioPendienteSeleccionado.Estado
            }
            Dim respuesta As RespuestaAgencia = Await agenciaRemota.AnularEnAgencia(envioAnular, _servicio)
            If Not respuesta.Exito Then
                _dialogService.ShowError($"No se pudo anular el envío en la agencia: {respuesta.TextoRespuestaError}")
                Return
            End If
        End If

        Dim envioBorrar As EnvioAgenciaWrapper = EnvioPendienteSeleccionado

        'If listaPendientes?.Count > 1 Then
        '    EnvioPendienteSeleccionado = listaPendientes.FirstOrDefault
        'Else
        '    EnvioPendienteSeleccionado = Nothing
        'End If

        ' Consolidación A2 (20/08/26): si el DELETE falla, la etiqueta pendiente sigue en la BD
        ' y debe seguir viéndose en la lista.
        Try
            _servicio.Borrar(envioBorrar.Numero)
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
            Return
        End Try
        Dim unused = listaPendientes.Remove(envioBorrar)
        If Not listaPendientes.Any Then
            EnvioPendienteSeleccionado = Nothing
        Else
            ActualizarEstadoComandos()
        End If

    End Sub

    Public Property InsertarEnvioPendienteCommand() As RelayCommand
    Private Function CanInsertarEnvioPendiente() As Boolean
        Return Not IsNothing(empresaSeleccionada) AndAlso Not IsNothing(agenciaSeleccionada) AndAlso Not HayCambiosSinGuardarEnPendientes()
    End Function
    Private Sub OnInsertarEnvioPendiente()
        ' Preparamos si se llama desde fuera
        If IsNothing(listaEmpresas) Then
            listaEmpresas = _servicio.CargarListaEmpresas
        End If
        If IsNothing(listaPendientes) Then
            listaPendientes = New ObservableCollection(Of EnvioAgenciaWrapper)
        End If
        If String.IsNullOrEmpty(PestannaNombre) Then
            PestannaNombre = Pestannas.PENDIENTES
        End If
        If IsNothing(empresaSeleccionada) AndAlso Not IsNothing(listaEmpresas) Then
            empresaSeleccionada = listaEmpresas.FirstOrDefault
        End If
        If IsNothing(agenciaSeleccionada) AndAlso Not IsNothing(listaAgencias) Then
            agenciaSeleccionada = listaAgencias.LastOrDefault
        End If

        ' Comenzamos a ejecutar
        ' Nesto#398: listaHorarios se puebla al seleccionar agencia (ActualizarListas); si aún no está
        ' cargada (p. ej. al crear la etiqueta desde fuera antes de elegir agencia), FirstOrDefault sobre
        ' Nothing lanzaba ArgumentNullException ("source"). Horario por defecto null-safe (0 si no hay
        ' lista todavía; el usuario lo ajusta luego).
        Dim horarioDefecto As Byte = If(listaHorarios IsNot Nothing AndAlso listaHorarios.Any(), listaHorarios.First().id, CByte(0))
        Dim envioNuevo As New EnvioAgenciaWrapper With {
            .Agencia = agenciaSeleccionada.Numero,
            .Empresa = empresaSeleccionada.Número,
            .Estado = Constantes.Agencias.ESTADO_PENDIENTE_ENVIO,
            .TieneCambios = True,
            .Horario = horarioDefecto,
            .Servicio = horarioDefecto
        }
        listaPendientes.Add(envioNuevo)
        EnvioPendienteSeleccionado = envioNuevo
        AddHandler EnvioPendienteSeleccionado.PropertyChanged, New PropertyChangedEventHandler(AddressOf EnvioPendienteSeleccionadoPropertyChangedEventHandler)
    End Sub

    Public Property GuardarEnvioPendienteCommand As RelayCommand
    Private _sinAvisoReembolsoCero As Boolean
    Private Function CanGuardarEnvioPendiente() As Boolean
        Return HayCambiosSinGuardarEnPendientes()
    End Function
    Private Sub OnGuardarEnvioPendiente()
        Try
            Dim avisoReembolso As String = If(_sinAvisoReembolsoCero, Nothing, AvisoReembolsoCeroConCobrar(EnvioPendienteSeleccionado))
            Dim envio = EnvioPendienteSeleccionado.ToEnvioAgencia
            If EnvioPendienteSeleccionado.Numero = 0 Then
                Dim unused1 = _servicio.Insertar(envio)
            ElseIf Not GuardarConfirmandoConLaAgencia(envio, quitarRetorno:=True) Then
                ' Nesto#564: ya registrado en la agencia y sin su confirmación: no se ha guardado nada (sigue con cambios sin guardar).
                Return
            End If
            Dim unused = listaPendientes.Remove(EnvioPendienteSeleccionado)
            Dim envioGuardado = EnvioAgenciaWrapper.EnvioAgenciaAWrapper(envio)
            envioGuardado.TieneCambios = False
            ' 28/09/26: el envío que sustituye al guardado también tiene que avisar de sus cambios,
            ' como los que se cargan en la lista. Sin esto, un segundo cambio sin cambiar de fila
            ' no encendía el botón Guardar («doy a Guardar y no se guarda»).
            AddHandler envioGuardado.PropertyChanged, New PropertyChangedEventHandler(AddressOf EnvioPendienteSeleccionadoPropertyChangedEventHandler)
            listaPendientes.Add(envioGuardado)
            EnvioPendienteSeleccionado = envioGuardado
            If avisoReembolso IsNot Nothing Then
                _dialogService.ShowNotification("Reembolso de la etiqueta", avisoReembolso)
            End If
        Catch ex As EnvioRepartoPropioBloqueadoException
            _dialogService.ShowError(ex.Message) ' Carlos 20/11/26: no se ha guardado nada; sigue con sus cambios sin guardar
        Catch ex As Exception
            _dialogService.ShowError("Error al modificar envío:" + vbCr + If(ex.InnerException?.Message, ex.Message))
        End Try
    End Sub

    ''' <summary>
    ''' Novedades 1162 (Alfredo): un pendiente con reembolso 0 y «Cobrar» marcado NO es «no cobrar»: para la API es «se
    ''' recalculará al imprimir si el pedido es contra reembolso» (NestoAPI#785); desmarcado se guarda −1 = no cobrar. Lo creyó
    ''' a 0 y al imprimir se le puso a 53 €. Aviso que no bloquea, solo si la etiqueta es de un pedido.
    ''' </summary>
    Friend Shared Function AvisoReembolsoCeroConCobrar(envio As EnvioAgenciaWrapper) As String
        If envio Is Nothing OrElse envio.Pedido <= 0 OrElse Not envio.CobrarReembolso OrElse envio.Reembolso <> 0 Then
            Return Nothing
        End If
        Return "Esta etiqueta pendiente queda con reembolso 0,00 € y «Cobrar» marcado: al imprimirla se calculará el reembolso " +
            "del pedido. Si no quiere cobrar nada, desmarque «Cobrar»."
    End Function

    Public Property AbrirEnlaceSeguimientoCommand As RelayCommand
    Private Function CanAbrirEnlaceSeguimientoCommand() As Boolean
        Return EnlaceSeguimientoEnvio <> ""
    End Function
    Private Async Sub OnAbrirEnlaceSeguimientoCommand()
        Await AbrirSeguimientoEnvioActualAsync()
    End Sub

    Private _mostradorSeguimientoEnvio As ControlesUsuario.Services.IMostradorSeguimientoEnvio
    ''' <summary>Novedad 1743: el mismo paso que el detalle del pedido (perezoso; sustituible en los tests).</summary>
    Friend Property MostradorSeguimientoEnvio As ControlesUsuario.Services.IMostradorSeguimientoEnvio
        Get
            If _mostradorSeguimientoEnvio Is Nothing Then
                _mostradorSeguimientoEnvio = New ControlesUsuario.Services.MostradorSeguimientoEnvio(
                    Function(numero) _servicio.LeerSeguimiento(numero), _dialogService,
                    Sub(ex)
                        Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.AbrirSeguimiento")
                    End Sub,
                    Sub(ocupado) EstaOcupado = ocupado)
            End If
            Return _mostradorSeguimientoEnvio
        End Get
        Set(value As ControlesUsuario.Services.IMostradorSeguimientoEnvio)
            _mostradorSeguimientoEnvio = value
        End Set
    End Property

    ''' <summary>
    ''' Novedad 1743 (21/12/26): «Abrir seguimiento» ya no abre el navegador directamente (Nesto va por escritorio remoto y la web de
    ''' CTT no enseña nada al servidor): pide el seguimiento a la API y enseña sus pasos en la ventana común «Seguimiento del envío».
    ''' Si la agencia no los da, o la API es anterior o falla, abre el enlace como antes. Friend para probarlo sin UI.
    ''' </summary>
    Friend Async Function AbrirSeguimientoEnvioActualAsync() As Task
        Dim envio As EnviosAgencia = envioActual
        Dim numero As Integer = If(envio Is Nothing, 0, envio.Numero)
        Dim pedidoEnvio As String = If(envio IsNot Nothing AndAlso envio.Pedido.HasValue, envio.Pedido.Value.ToString(), String.Empty)
        Await MostradorSeguimientoEnvio.Mostrar(numero, EnlaceSeguimientoEnvio, pedidoEnvio)
    End Function

    ' Nesto#418: en Incidentados el usuario necesita a menudo el nº de pedido para buscarlo en otro
    ' sitio, y Ctrl+C sobre el grid copia la fila entera (SelectionUnit por defecto = FullRow). Este
    ' comando deja en el portapapeles SOLO el número. El envío es el seleccionado: la vista fuerza la
    ' selección en el clic derecho para que el menú actúe sobre la fila pulsada, no sobre la anterior.
    ' Nesto#507: abre en el navegador la foto de cada bulto de Ariadna (enlaces temporales de la API).
    Public Property VerFotosBultosAriadnaCommand As RelayCommand
    Private Function CanVerFotosBultosAriadna() As Boolean
        Return BultosAriadna.Any(Function(b) b.TieneFoto)
    End Function
    Private Async Sub OnVerFotosBultosAriadna()
        Try
            For Each bulto In BultosAriadna.Where(Function(b) b.TieneFoto).GroupBy(Function(b) b.Id).Select(Function(g) g.First()).OrderBy(Function(b) b.Bulto)
                Dim enlace As String = Await _servicioBultosAriadna.EnlaceFoto(bulto.Id)
                If Not String.IsNullOrWhiteSpace(enlace) Then
                    Dim unused = Process.Start(New ProcessStartInfo(enlace) With {.UseShellExecute = True})
                End If
            Next
        Catch ex As Exception
            _dialogService.ShowError($"No se han podido abrir las fotos de los bultos: {ex.Message}")
        End Try
    End Sub

    ''' <summary>
    ''' Nesto#507: pone los bultos del packing de Ariadna (si el pedido se preparó con Ariadna). Si el usuario ya
    ''' había tecleado otro número no se pisa: se le avisa. Si la API falla, todo sigue como antes (queda en ELMAH).
    ''' </summary>
    Private Async Function ProponerBultosAriadnaAsync(empresa As String, pedido As Integer) As Task
        Try
            Dim lista As List(Of BultoAriadna) = Await _servicioBultosAriadna.LeerBultosDelPedido(empresa, pedido)
            If IsNothing(pedidoSeleccionado) OrElse pedidoSeleccionado.Número <> pedido Then
                Return ' el usuario ya está en otro pedido
            End If
            BultosAriadna = lista
            Dim propuesta = PropuestaBultosAriadna.Proponer(bultos, lista)
            bultos = propuesta.Bultos
            If Not String.IsNullOrEmpty(propuesta.Aviso) Then
                _dialogService.ShowNotification("Bultos", propuesta.Aviso)
            End If
        Catch ex As Exception
            BultosAriadna = New List(Of BultoAriadna)
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.ProponerBultosAriadna")
        End Try
        Await AvisarSiLoEstanEmpaquetandoAsync(empresa, pedido)
    End Function

    ''' <summary>
    ''' NestoAPI#646: si alguien lo está empaquetando ahora mismo en Ariadna (varias PDA en el mismo packing), se avisa sin
    ''' bloquear: puede que todavía falten cajas. Si la API falla o no lo dice, no se avisa de nada (queda en ELMAH).
    ''' </summary>
    Private Async Function AvisarSiLoEstanEmpaquetandoAsync(empresa As String, pedido As Integer) As Task
        Try
            Dim aviso As String = Await _servicioBultosAriadna.LeerAvisoEmpaquetando(empresa, pedido)
            If String.IsNullOrWhiteSpace(aviso) OrElse IsNothing(pedidoSeleccionado) OrElse pedidoSeleccionado.Número <> pedido Then
                Return
            End If
            _dialogService.ShowNotification("Packing en curso", TextoAvisoEmpaquetando(aviso))
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.AvisarSiLoEstanEmpaquetando")
        End Try
    End Function

    ''' <summary>NestoAPI#646: el aviso de la API y qué hacer con él.</summary>
    Friend Shared Function TextoAvisoEmpaquetando(aviso As String) As String
        Return $"{aviso.Trim()} Puede que aún no estén todas las cajas: revise los bultos antes de hacer la etiqueta."
    End Function

    ''' <summary>
    ''' Nesto#609: el portapapeles detrás de una interfaz para poder probar lo que copian los comandos (Clipboard exige
    ''' STA). Los tests ponen uno falso; en la aplicación, el de Windows (que reintenta si otro programa lo tiene abierto).
    ''' </summary>
    Public Property Portapapeles As ControlesUsuario.Services.IServicioPortapapeles = New ControlesUsuario.Services.ServicioPortapapeles()

    ''' <summary>Nesto#609: copia el texto y lo dice (el portapapeles no da señal visible), o avisa si Windows no deja.</summary>
    Private Sub CopiarAlPortapapeles(texto As String, notificacion As String)
        If String.IsNullOrEmpty(texto) Then
            Return
        End If
        If Portapapeles.Copiar(texto) Then
            _dialogService.ShowNotification(notificacion)
        Else
            _dialogService.ShowError("No se ha podido copiar al portapapeles: otro programa lo está usando. Inténtelo de nuevo.")
        End If
    End Sub

    Public Property CopiarNumeroPedidoCommand As RelayCommand

    ''' <summary>
    ''' Texto que se copiaría al portapapeles: el nº de pedido del envío seleccionado, o cadena
    ''' vacía si no hay envío o no tiene pedido (envíos manuales sin pedido asociado).
    ''' </summary>
    Public ReadOnly Property TextoNumeroPedidoParaCopiar As String
        Get
            If IsNothing(envioActual) OrElse Not envioActual.Pedido.HasValue Then
                Return String.Empty
            End If
            Return envioActual.Pedido.Value.ToString()
        End Get
    End Property

    Private Function CanCopiarNumeroPedido() As Boolean
        Return TextoNumeroPedidoParaCopiar <> String.Empty
    End Function

    Private Sub OnCopiarNumeroPedido()
        Dim texto As String = TextoNumeroPedidoParaCopiar
        CopiarAlPortapapeles(texto, $"Copiado el nº de pedido {texto}")
    End Sub

    ' Nesto#422 (ampliación de Nesto#418): copiar el nº de envío, el campo bajo el cursor o el
    ' envío completo en HTML con borde de color (mismo formato que el copiado de cabecera de
    ' DetallePedidoVenta).

    Public Property CopiarNumeroEnvioCommand As RelayCommand

    Public ReadOnly Property TextoNumeroEnvioParaCopiar As String
        Get
            Return If(envioActual?.CodigoBarras?.Trim(), String.Empty)
        End Get
    End Property

    Private Function CanCopiarNumeroEnvio() As Boolean
        Return TextoNumeroEnvioParaCopiar <> String.Empty
    End Function

    Private Sub OnCopiarNumeroEnvio()
        Dim texto As String = TextoNumeroEnvioParaCopiar
        CopiarAlPortapapeles(texto, $"Copiado el nº de envío {texto}")
    End Sub

    ' Campo bajo el cursor: la vista lo fija en el clic derecho (necesita el hit-test de la
    ' celda, que es asunto de View); el VM solo guarda nombre y valor y los copia.
    Private _nombreCampoBajoCursor As String
    Private _valorCampoBajoCursor As String

    Public Sub EstablecerCampoBajoCursor(nombre As String, valor As String)
        _nombreCampoBajoCursor = nombre
        _valorCampoBajoCursor = valor
        OnPropertyChanged(NameOf(TextoCopiarCampoBajoCursor))
        CopiarCampoCommand?.NotifyCanExecuteChanged()
    End Sub

    Public ReadOnly Property TextoCopiarCampoBajoCursor As String
        Get
            Return If(String.IsNullOrWhiteSpace(_nombreCampoBajoCursor),
                "Copiar campo", $"Copiar {_nombreCampoBajoCursor}")
        End Get
    End Property

    Public Property CopiarCampoCommand As RelayCommand

    Private Function CanCopiarCampo() As Boolean
        Return Not String.IsNullOrEmpty(_valorCampoBajoCursor)
    End Function

    Private Sub OnCopiarCampo()
        CopiarAlPortapapeles(_valorCampoBajoCursor, $"Copiado {_nombreCampoBajoCursor}: {_valorCampoBajoCursor}")
    End Sub

    Public Property CopiarEnvioCompletoCommand As RelayCommand

    Private Function CanCopiarEnvioCompleto() As Boolean
        Return envioActual IsNot Nothing
    End Function

    ''' <summary>
    ''' Todos los campos visibles del grid de Incidentados, en texto plano (una línea por
    ''' campo). Separado del portapapeles para poder testearlo (Clipboard exige STA).
    ''' </summary>
    Public ReadOnly Property TextoEnvioCompletoParaCopiar As String
        Get
            If envioActual Is Nothing Then
                Return String.Empty
            End If
            Dim lineas As New List(Of String) From {
                $"Agencia: {envioActual.AgenciasTransporte?.Nombre?.Trim()}",
                $"Fecha: {envioActual.Fecha:d}",
                $"Incidencia: {envioActual.DetalleEstado?.Trim()}",
                $"Nº Cliente: {envioActual.Cliente?.Trim()}",
                $"Contacto: {envioActual.Contacto?.Trim()}",
                $"Pedido: {envioActual.Pedido}",
                $"Nombre: {envioActual.Nombre?.Trim()}",
                $"Dirección: {envioActual.Direccion?.Trim()}",
                $"Población: {envioActual.Poblacion?.Trim()}",
                $"C.P.: {envioActual.CodPostal?.Trim()}",
                $"Teléfono: {envioActual.Telefono?.Trim()}",
                $"Nº Envío: {envioActual.CodigoBarras?.Trim()}"
            }
            Return String.Join(vbCrLf, lineas)
        End Get
    End Property

    Private Sub OnCopiarEnvioCompleto()
        Dim texto As String = TextoEnvioCompletoParaCopiar
        If texto = String.Empty Then
            Return
        End If
        Try
            ' Mismo formato que el copiado de cabecera de DetallePedidoVenta: HTML con borde
            ' de color + fallback en texto plano.
            Dim html As New Text.StringBuilder()
            Dim unused2 = html.Append(Constantes.Formatos.HTML_CLIENTE_P_TAG)
            Dim unused1 = html.Append(texto.Replace(vbCrLf, "<br/>"))
            Dim unused = html.Append("</p>")
            ClipboardHelper.CopyToClipboard(html.ToString(), texto)
            _dialogService.ShowNotification("Datos del envío copiados al portapapeles")
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido copiar al portapapeles: " + ex.Message)
        End Try
    End Sub

    ' Actualiza el estado del envío seleccionado a demanda (NestoAPI consulta el seguimiento de la
    ' agencia y persiste), sin esperar al job de Hangfire de cada 2h. Útil sobre todo en Incidentados.
    Public Property cmdActualizarSeguimiento As RelayCommand
    Private Function CanActualizarSeguimiento() As Boolean
        ' Nesto#571: el reparto propio no tiene agencia a la que preguntar: su estado lo pone Ariadna al entregar o al
        ' registrar la incidencia.
        Return envioActual IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(envioActual.CodigoBarras) AndAlso
            Not EsRepartoPropio(envioActual)
    End Function
    Private Async Sub OnActualizarSeguimiento()
        If envioActual Is Nothing Then
            Return
        End If
        Dim numero As Integer = envioActual.Numero
        Try
            EstaOcupado = True
            Dim resultado = Await _servicio.ActualizarSeguimientoEnvio(numero)
            ' Recargamos la lista activa para que el envío refleje (o salga de) su nuevo estado.
            If PestannaNombre = Pestannas.INCIDENTADOS AndAlso Not IsNothing(empresaSeleccionada) Then
                Await CargarIncidentados()
            ElseIf PestannaNombre = Pestannas.TRAMITADOS AndAlso Not IsNothing(empresaSeleccionada) AndAlso Not IsNothing(agenciaSeleccionada) Then
                listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
            ElseIf PestannaNombre = Pestannas.RETRASADOS Then
                CargarRetrasados() ' Nesto#468: si ya está entregado, sale de la lista
            End If
            _dialogService.ShowNotification("Seguimiento", $"Estado del envío {numero}: {NombreEstado(resultado.Estado)}" & If(String.IsNullOrWhiteSpace(resultado.Detalle), "", $" — {resultado.Detalle}"))
        Catch ex As Exception
            _dialogService.ShowError($"No se pudo actualizar el seguimiento: {ex.Message}")
        Finally
            EstaOcupado = False
        End Try
    End Sub
    Friend Shared Function NombreEstado(estado As Short) As String
        Select Case estado
            Case 0 : Return "En curso"
            Case 1 : Return "Tramitado"
            Case 2 : Return "Entregado"
            Case 3 : Return "Incidentado"
            Case 4 : Return "Devuelto"
            Case Constantes.Agencias.ESTADO_CERRADO_A_MANO_ENVIO : Return "Cerrado a mano" ' NestoAPI#676
            Case Else : Return $"Estado {estado}"
        End Select
    End Function

    ' NestoAPI#676 (Sugerencia 673, Aida): «Dar por cerrado» un envío incidentado que la agencia nunca cerró. Pide
    ' el motivo, la API lo pasa a su estado propio «Cerrado a mano» (5), lo apunta en la historia del envío con el
    ' usuario y el seguimiento automático ya no lo reabre. Aquí solo se quita de la lista de Incidentados.
    Public Const ESTADO_INCIDENTADO As Short = Constantes.Agencias.ESTADO_INCIDENTADO_ENVIO
    Public Property DarPorCerradoCommand As RelayCommand
    Private Function CanDarPorCerrado() As Boolean
        ' Sugerencia 1701 (Carlos 16/12/26): también la 14; si no se puede (bultos sin localizar, en una furgoneta…), lo dice la API
        Return envioActual IsNot Nothing AndAlso envioActual.Estado = ESTADO_INCIDENTADO
    End Function

    ''' <summary>
    ''' Sugerencia 1701 (Carlos 16/12/26): en el reparto propio (14) «Dar por cerrado» se ofrece, pero la API solo lo cierra con TODOS sus
    ''' bultos de vuelta en el almacén (leídos en Ariadna); si no, su 409 dice qué bultos faltan y qué hacer. Esto es solo el aviso a la vista.
    ''' (Antes decía «o se anula con sus bultos de vuelta», pero Anular no admite incidentados.)
    ''' </summary>
    Friend Const MOTIVO_NO_CERRAR_REPARTO_PROPIO As String =
        "Reparto propio: solo se da por cerrado con todos sus bultos de vuelta en el almacén (leídos en Ariadna)."

    Public ReadOnly Property MotivoNoDarPorCerrado As String
        Get
            Return If(EsRepartoPropio(envioActual), MOTIVO_NO_CERRAR_REPARTO_PROPIO, String.Empty)
        End Get
    End Property

    ''' <summary>
    ''' Carlos 20/11/26: el texto de un error de una acción sobre un envío. El 409 del reparto propio (EN_FURGONETA,
    ''' CIERRE_NO_PERMITIDO) ya es un mensaje para el usuario y va tal cual; los demás, con su prefijo de siempre.
    ''' </summary>
    Friend Shared Function MensajeErrorEnvio(prefijo As String, ex As Exception) As String
        If TypeOf ex Is EnvioRepartoPropioBloqueadoException Then
            Return ex.Message
        End If
        Return prefijo & ex.Message
    End Function
    Private Async Sub OnDarPorCerrado()
        Await DarPorCerradoSeleccionado()
    End Sub

    ''' <summary>
    ''' NestoAPI#676: Friend para probar el flujo (motivo, cancelación, llamada, quitar de la lista) sin UI.
    ''' </summary>
    Friend Async Function DarPorCerradoSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse envio.Estado <> ESTADO_INCIDENTADO Then
            Return
        End If
        Dim descripcion As String = If(envio.Pedido.HasValue, $"el envío del pedido {envio.Pedido}", $"el envío {envio.Numero}")
        Dim motivo As String = _dialogService.GetText("Dar por cerrado",
            $"¿Por qué da por cerrado {descripcion}?" & vbCr &
            "Saldrá de Incidentados y el seguimiento automático no lo volverá a abrir. El motivo queda en la historia del envío.")
        If motivo Is Nothing Then
            Return ' cancelado
        End If
        If String.IsNullOrWhiteSpace(motivo) Then
            _dialogService.ShowError("Indique el motivo por el que da por cerrado el envío.")
            Return
        End If

        Try
            EstaOcupado = True
            Await _servicio.DarPorCerradoEnvio(envio.Numero, motivo.Trim())
            Dim unused = listaIncidentados?.Remove(envio)
            If envioActual Is envio Then
                envioActual = listaIncidentados?.FirstOrDefault()
            End If
            _dialogService.ShowNotification("Dar por cerrado", $"Se ha dado por cerrado {descripcion}.")
        Catch ex As Exception
            Dim unused2 = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.DarPorCerradoSeleccionado")
            _dialogService.ShowError(MensajeErrorEnvio($"No se ha podido dar por cerrado {descripcion}:" & vbCr, ex))
        Finally
            EstaOcupado = False
        End Try
    End Function

    ' ===== Carlos 20/11/26: «Añadir nota» a la historia de un envío (POST api/EnviosAgencias/{id}/Nota) =====

    Public Property AnadirNotaEnvioCommand As RelayCommand
    Private Function CanAnadirNotaEnvio() As Boolean
        Return Not EstaOcupado AndAlso envioActual IsNot Nothing AndAlso envioActual.Numero > 0
    End Function
    Private Async Sub OnAnadirNotaEnvio()
        Await AnadirNotaEnvioSeleccionado()
    End Sub

    ''' <summary>Pide el texto, lo guarda y, si el envío sigue a la vista, recarga su historia (donde aparece la nota).</summary>
    Friend Async Function AnadirNotaEnvioSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse envio.Numero <= 0 Then
            Return
        End If
        Dim anotador As New ControlesUsuario.Services.AnotadorEnvios(
            Function(numero, texto) _servicio.AnadirNotaEnvio(numero, texto), _dialogService,
            Sub(ex) RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.AnadirNotaEnvio"))
        Dim nota As ControlesUsuario.Services.NotaEnvioModel = Await anotador.AnadirNota(envio.Numero, envio.Pedido)
        If nota Is Nothing OrElse envioActual Is Nothing OrElse envioActual.Numero <> envio.Numero Then
            Return
        End If
        Try
            listaHistoriaEnvio = _servicio.CargarListaHistoriaEnvio(envio.Numero)
        Catch ex As Exception
            ' La nota ya está guardada: la historia se verá al volver a seleccionar el envío
        End Try
    End Function

    ' ===== Carlos 20/11/26 (NR930553, parada 251104): «Anular recogida» de una nota de recogida ya en reparto =====
    ' Se ofrece en un envío del reparto propio Tramitado o Incidentado con pedido; si ese pedido no es una nota de recogida, la API
    ' lo dice (404) y no se toca nada. Solo Almacén, Administración, Dirección e Informática (la API también lo comprueba).

    Public ReadOnly Property PuedeAnularRecogidas As Boolean
        Get
            Return ControlesUsuario.Services.AnuladorRecogidas.PuedeAnular(_configuracion)
        End Get
    End Property

    ' Caso 930553 (Carlos 26/11/26): también una parada ya Entregada (la recogida que el repartidor marcó «Recogido» por error). La
    ' pregunta dice que figura como recogida; la API solo lo deja a Almacén y Dirección (403) y sin abono (409 RECOGIDA_ABONADA).
    Friend Shared Function EsParadaQueSePuedeAnular(envio As EnviosAgencia) As Boolean
        Return EsRepartoPropio(envio) AndAlso envio.Pedido.HasValue AndAlso envio.Pedido.Value > 0 AndAlso
            (envio.Estado = Constantes.Agencias.ESTADO_TRAMITADO_ENVIO OrElse envio.Estado = ESTADO_INCIDENTADO OrElse
             FiguraRecogida(envio))
    End Function

    Friend Shared Function FiguraRecogida(envio As EnviosAgencia) As Boolean
        Return envio IsNot Nothing AndAlso envio.Estado = Constantes.Agencias.ESTADO_ENTREGADO_ENVIO
    End Function

    Public Property AnularRecogidaCommand As RelayCommand
    Private Function CanAnularRecogida() As Boolean
        Return Not EstaOcupado AndAlso PuedeAnularRecogidas AndAlso EsParadaQueSePuedeAnular(envioActual)
    End Function
    Private Async Sub OnAnularRecogida()
        Await AnularRecogidaSeleccionada()
    End Sub

    ''' <summary>Pide motivo y confirmación, anula y, si sale bien, quita la parada de Tramitados (ya no está en el reparto).</summary>
    Friend Async Function AnularRecogidaSeleccionada() As Task
        Dim envio As EnviosAgencia = envioActual
        If Not EsParadaQueSePuedeAnular(envio) Then
            Return
        End If
        Dim anulador As New ControlesUsuario.Services.AnuladorRecogidas(
            Function(pedido, motivo) _servicio.AnularRecogida(pedido, motivo), _dialogService,
            Sub(ex) RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.AnularRecogida"))
        Dim anulada As ControlesUsuario.Services.AnulacionRecogidaModel = Await anulador.Anular(envio.Pedido.Value, envio.Numero, envio.Nombre, FiguraRecogida(envio))
        If anulada Is Nothing Then
            Return
        End If
        Dim unused = listaEnviosTramitados?.Remove(envio)
        Dim unused2 = listaEnviosPedido?.Remove(envio)
        If envioActual Is envio Then
            envioActual = listaEnviosTramitados?.FirstOrDefault()
        End If
    End Function

    ' ===== Sugerencia 1560 (Almacén, 02/12/26): «Dar por entregado…» un envío del reparto propio que nadie cerró en la parada =====
    ' Salían todos los días en Retrasados (y en el manifiesto) envíos ya entregados o recogidos que el repartidor no cerró. «Dar por cerrado»
    ' sigue prohibido en la 14: esto lo deja ENTREGADO como lo haría el repartidor (POST api/RepartoPropio/Envios/{id}/DarPorEntregado).
    ' El botón se ve solo en los envíos del reparto propio en reparto (Tramitado o Incidentado); NO se filtra por grupo aquí: lo decide la
    ' API (403 de usted a quien no sea Almacén, Dirección o Informática), igual que los 409 (reembolso, furgoneta, nota de cobro…).

    Public ReadOnly Property MostrarDarPorEntregadoReparto As Boolean
        Get
            Return EsEnvioRepartoEnReparto(envioActual)
        End Get
    End Property

    Friend Shared Function EsEnvioRepartoEnReparto(envio As EnviosAgencia) As Boolean
        Return EsRepartoPropio(envio) AndAlso envio.Numero > 0 AndAlso
            (envio.Estado = Constantes.Agencias.ESTADO_TRAMITADO_ENVIO OrElse envio.Estado = ESTADO_INCIDENTADO)
    End Function

    Public Property DarPorEntregadoRepartoCommand As RelayCommand
    Private Function CanDarPorEntregadoReparto() As Boolean
        Return Not EstaOcupado AndAlso MostrarDarPorEntregadoReparto
    End Function
    Private Async Sub OnDarPorEntregadoReparto()
        Await DarPorEntregadoRepartoSeleccionado()
    End Sub

    ''' <summary>Reloj para la fecha por defecto del diálogo (los tests lo fijan).</summary>
    Friend Property AhoraDarPorEntregado As Func(Of Date) = Function() Date.Now

    ''' <summary>Diálogo (fecha y motivo), llamada con una clave nueva y, si sale bien, la lista de la pestaña al día. Friend para probarlo sin UI.</summary>
    Friend Async Function DarPorEntregadoRepartoSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If Not EsEnvioRepartoEnReparto(envio) Then
            Return
        End If
        Dim dador As New ControlesUsuario.Services.DadorPorEntregadoReparto(
            Function(id, peticion) _servicio.DarPorEntregadoReparto(id, peticion), _dialogService,
            Sub(ex) RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.DarPorEntregadoReparto"), AhoraDarPorEntregado)
        Dim entregado As ControlesUsuario.Services.EstadoEnvioRepartoModel
        Try
            EstaOcupado = True
            entregado = Await dador.DarPorEntregado(envio.Numero, envio.Pedido, envio.Cliente, envio.Contacto, envio.Nombre, envio.Fecha)
        Finally
            EstaOcupado = False
        End Try
        If entregado Is Nothing Then
            Return
        End If
        RefrescarTrasDarPorEntregado(envio)
    End Function

    ''' <summary>Lo entregado deja de estar en reparto: se recarga la lista de la pestaña (Retrasados o Tramitados).</summary>
    Private Sub RefrescarTrasDarPorEntregado(envio As EnviosAgencia)
        envio.Estado = CShort(Constantes.Agencias.ESTADO_ENTREGADO_ENVIO)
        Try
            If PestannaNombre = Pestannas.RETRASADOS Then
                CargarRetrasados()
            ElseIf PestannaNombre = Pestannas.TRAMITADOS AndAlso empresaSeleccionada IsNot Nothing AndAlso agenciaSeleccionada IsNot Nothing Then
                listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
            End If
        Catch ex As Exception
            ' Ya está entregado: la lista se pone al día al volver a la pestaña
        End Try
        OnPropertyChanged(NameOf(MostrarDarPorEntregadoReparto))
        DarPorEntregadoRepartoCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>Carlos 20/11/26: abre la ventana de recogidas solicitadas en la pestaña de las no recogidas (las decide Almacén).</summary>
    Public Property AbrirRecogidasNoRecogidasCommand As RelayCommand
    Private Sub OnAbrirRecogidasNoRecogidas()
        Dim parametros As New ParametrosNavegacion From {{NotificacionBuzon.PARAMETRO_RECOGIDAS_PESTANA, NotificacionBuzon.PESTANA_RECOGIDAS_NO_RECOGIDAS}}
        Navegar(NotificacionBuzon.VISTA_RECOGIDAS_SOLICITADAS, parametros)
    End Sub

    ''' <summary>Sugerencia 1277 (Carlos 20/11/26): los envíos internos entre sedes. Solo Almacén, Dirección e Informática.</summary>
    Public ReadOnly Property PuedeUsarEnviosInternos As Boolean
        Get
            Return _configuracion IsNot Nothing AndAlso
                (_configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) OrElse
                 _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) OrElse
                 _configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA))
        End Get
    End Property

    Public Property AbrirEnviosInternosCommand As RelayCommand
    Private Sub OnAbrirEnviosInternos()
        Navegar(NotificacionBuzon.VISTA_ENVIOS_INTERNOS, Nothing)
    End Sub

    ''' <summary>Abre una vista de otro módulo en la región principal (la ventana de Agencias no tiene navegación propia).</summary>
    Private Sub Navegar(vista As String, parametros As ParametrosNavegacion)
        Try
            Dim navegacion = Nesto.Infrastructure.Contracts.Contenedor.Actual?.Resolver(Of IServicioNavegacion)()
            If navegacion Is Nothing Then
                Return
            End If
            If parametros Is Nothing Then
                navegacion.RequestNavigate("MainRegion", vista)
            Else
                navegacion.RequestNavigate("MainRegion", vista, parametros)
            End If
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido abrir la ventana: " & ex.Message)
        End Try
    End Sub

    ' ===== Nesto#625 (NestoAPI#726): gestión en tránsito de los envíos (hoy solo CTT) =====
    ' Parar en vuelo, crear el retorno (logística inversa), cambiar la fecha y cambiar la dirección de entrega de un envío que
    ' ya tiene la agencia. Qué se puede en cada momento lo dice la API (GET …/Gestiones) y la API escribe la historia.

    Private _gestionesEnvio As GestionesEnvioDto = GestionesEnvioDto.Ninguna
    ''' <summary>Lo que se le puede pedir a la agencia sobre el envío seleccionado (todo a False mientras no conteste).</summary>
    Public Property GestionesEnvio As GestionesEnvioDto
        Get
            Return _gestionesEnvio
        End Get
        Private Set(value As GestionesEnvioDto)
            Dim unused = SetProperty(_gestionesEnvio, If(value, GestionesEnvioDto.Ninguna))
            OnPropertyChanged(NameOf(MotivoSinGestiones))
            NotificarComandosGestion()
        End Set
    End Property

    ''' <summary>Por qué no se puede pedir nada a la agencia (solo si no se puede ninguna gestión y la API dice el motivo).</summary>
    Public ReadOnly Property MotivoSinGestiones As String
        Get
            If GestionesEnvio Is Nothing OrElse GestionesEnvio.AlgunaPosible Then
                Return String.Empty
            End If
            Return If(GestionesEnvio.Motivo, String.Empty).Trim()
        End Get
    End Property

    Private _gestionEnCurso As Boolean
    ''' <summary>Hay una gestión en marcha: los cuatro botones se desactivan hasta que termine.</summary>
    Public Property GestionEnCurso As Boolean
        Get
            Return _gestionEnCurso
        End Get
        Private Set(value As Boolean)
            If SetProperty(_gestionEnCurso, value) Then
                NotificarComandosGestion()
            End If
        End Set
    End Property

    ''' <summary>La última petición de las gestiones a la API (para esperarla en los tests).</summary>
    Friend Property CargaGestiones As Task = Task.CompletedTask

    Public Property PararEnVueloCommand As RelayCommand
    Public Property CrearRetornoCommand As RelayCommand
    Public Property CambiarFechaEntregaCommand As RelayCommand
    Public Property CambiarDireccionEntregaCommand As RelayCommand

    Private Function PuedeGestionar(permitida As Func(Of GestionesEnvioDto, Boolean)) As Boolean
        Return Not GestionEnCurso AndAlso envioActual IsNot Nothing AndAlso GestionesEnvio IsNot Nothing AndAlso permitida(GestionesEnvio)
    End Function

    Private Sub NotificarComandosGestion()
        PararEnVueloCommand?.NotifyCanExecuteChanged()
        CrearRetornoCommand?.NotifyCanExecuteChanged()
        CambiarFechaEntregaCommand?.NotifyCanExecuteChanged()
        CambiarDireccionEntregaCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>
    ''' Pide a la API las gestiones del envío y las pone si el usuario sigue en ese envío (una respuesta tardía no pisa las del
    ''' siguiente). Sin envío, sin número o sin nº de envío de la agencia, o si la API falla: ninguna, sin avisar.
    ''' </summary>
    Friend Async Function CargarGestionesAsync(envio As EnviosAgencia) As Task
        GestionesEnvio = GestionesEnvioDto.Ninguna
        If _servicio Is Nothing OrElse envio Is Nothing OrElse envio.Numero <= 0 OrElse String.IsNullOrWhiteSpace(envio.CodigoBarras) Then
            Return
        End If
        Dim gestiones As GestionesEnvioDto
        Try
            gestiones = Await _servicio.LeerGestionesEnvio(envio.Numero)
        Catch
            Return
        End Try
        If envioActual Is Nothing OrElse envioActual.Numero <> envio.Numero Then
            Return
        End If
        GestionesEnvio = gestiones
    End Function

    Friend Shared Function DescripcionEnvioGestion(envio As EnviosAgencia) As String
        Return If(envio.Pedido.HasValue, $"el envío {envio.Numero} (pedido {envio.Pedido})", $"el envío {envio.Numero}")
    End Function

    ''' <summary>El siguiente día de lunes a viernes después de <paramref name="hoy"/> (propuesta para la nueva fecha de entrega).</summary>
    Friend Shared Function SiguienteDiaLaborable(hoy As Date) As Date
        Dim dia As Date = hoy.Date.AddDays(1)
        While dia.DayOfWeek = DayOfWeek.Saturday OrElse dia.DayOfWeek = DayOfWeek.Sunday
            dia = dia.AddDays(1)
        End While
        Return dia
    End Function

    Friend Shared Function TextoConfirmacionPararEnVuelo(envio As EnviosAgencia) As String
        Return $"¿Seguro que quiere parar en vuelo {DescripcionEnvioGestion(envio)}? La agencia dejará de intentar la entrega." & vbCr & vbCr &
            "El envío vuelve a nuestro almacén y la agencia cobra la ida y la vuelta."
    End Function

    Friend Shared Function TextoConfirmacionRetorno(envio As EnviosAgencia) As String
        Return $"¿Seguro que quiere crear el retorno de {DescripcionEnvioGestion(envio)}?" & vbCr & vbCr &
            "La agencia creará un envío nuevo para recoger la mercancía en casa del cliente y traerla a nuestro almacén. " &
            "No hace falta etiqueta: la lleva el conductor."
    End Function

    Private Async Sub OnPararEnVuelo()
        Await PararEnVueloSeleccionado()
    End Sub
    Private Async Sub OnCrearRetorno()
        Await CrearRetornoSeleccionado()
    End Sub
    Private Async Sub OnCambiarFechaEntrega()
        Await CambiarFechaEntregaSeleccionado()
    End Sub
    Private Async Sub OnCambiarDireccionEntrega()
        Await CambiarDireccionEntregaSeleccionado()
    End Sub

    Friend Async Function PararEnVueloSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse GestionEnCurso Then
            Return
        End If
        If Not _dialogService.ShowConfirmationAnswer("Parar en vuelo", TextoConfirmacionPararEnVuelo(envio), True) Then
            Return
        End If
        Await EjecutarGestion(envio, "Parar en vuelo", "parar en vuelo",
            Async Function()
                Dim respuesta As MensajeGestionEnvioDto = Await _servicio.PararEnVueloEnvio(envio.Numero)
                Return If(respuesta?.Mensaje, $"Se ha pedido a la agencia que pare {DescripcionEnvioGestion(envio)}.")
            End Function)
    End Function

    Friend Async Function CrearRetornoSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse GestionEnCurso Then
            Return
        End If
        If Not _dialogService.ShowConfirmationAnswer("Crear retorno", TextoConfirmacionRetorno(envio), True) Then
            Return
        End If
        Await EjecutarGestion(envio, "Crear retorno", "crear el retorno de",
            Async Function()
                Dim respuesta As RetornoEnvioDto = Await _servicio.CrearRetornoEnvio(envio.Numero)
                Return MensajeRetornoCreado(respuesta)
            End Function)
    End Function

    Friend Shared Function MensajeRetornoCreado(respuesta As RetornoEnvioDto) As String
        Dim mensaje As String = If(String.IsNullOrWhiteSpace(respuesta?.CodigoRetorno),
            "Retorno creado.",
            $"Retorno creado con el nº de envío {respuesta.CodigoRetorno.Trim()}.")
        If respuesta IsNot Nothing AndAlso respuesta.EnvioRetornoId.HasValue Then
            mensaje &= $" En Nesto es el envío {respuesta.EnvioRetornoId.Value}."
        End If
        Return mensaje & vbCr & "El conductor pasará a recogerlo y lleva él la etiqueta: basta con avisar al cliente."
    End Function

    Friend Async Function CambiarFechaEntregaSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse GestionEnCurso Then
            Return
        End If
        Dim fecha As Date? = _dialogService.GetDate("Cambiar fecha de entrega",
            $"¿Qué día quiere que la agencia entregue {DescripcionEnvioGestion(envio)}?", SiguienteDiaLaborable(Date.Today))
        If Not fecha.HasValue Then
            Return ' cancelado
        End If
        If fecha.Value.Date < Date.Today Then
            _dialogService.ShowError("La nueva fecha de entrega no puede ser anterior a hoy.")
            Return
        End If
        Dim nuevaFecha As Date = fecha.Value.Date
        Await EjecutarGestion(envio, "Cambiar fecha de entrega", "cambiar la fecha de entrega de",
            Async Function()
                Dim respuesta As MensajeGestionEnvioDto = Await _servicio.CambiarFechaEntregaEnvio(envio.Numero, nuevaFecha)
                Return If(respuesta?.Mensaje, $"Fecha de entrega cambiada al {nuevaFecha:dd/MM/yyyy}.")
            End Function)
    End Function

    Friend Shared Function ParametrosDireccionEntrega(envio As EnviosAgencia) As ParametrosDialogo
        ' CTT avisa por SMS: mejor el móvil que el fijo
        Dim telefono As String = If(String.IsNullOrWhiteSpace(envio.Movil), envio.Telefono, envio.Movil)
        Return New ParametrosDialogo From {
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_ENVIO, envio.Numero},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_PEDIDO, If(envio.Pedido.HasValue, envio.Pedido.Value.ToString(), String.Empty)},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_NOMBRE, envio.Nombre},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_DIRECCION, envio.Direccion},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_COD_POSTAL, envio.CodPostal},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_POBLACION, envio.Poblacion},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_PAIS, DireccionEntregaEnvioDialogViewModel.PAIS_POR_DEFECTO},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_TELEFONO, telefono},
            {DireccionEntregaEnvioDialogViewModel.PARAMETRO_CORREO, envio.Email}
        }
    End Function

    Friend Shared Function PeticionDireccionEntrega(parametros As ParametrosDialogo) As DireccionEntregaEnvioPeticion
        Return New DireccionEntregaEnvioPeticion With {
            .Nombre = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_NOMBRE),
            .Direccion = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_DIRECCION),
            .CodigoPostal = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_COD_POSTAL),
            .Poblacion = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_POBLACION),
            .Pais = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_PAIS),
            .Telefono = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_TELEFONO),
            .Correo = parametros.GetValue(Of String)(DireccionEntregaEnvioDialogViewModel.PARAMETRO_CORREO)
        }
    End Function

    Friend Async Function CambiarDireccionEntregaSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing OrElse GestionEnCurso Then
            Return
        End If
        Dim resultado As ResultadoDialogo = Await _dialogService.ShowDialogAsync(DireccionEntregaEnvioDialogViewModel.NOMBRE, ParametrosDireccionEntrega(envio))
        If resultado Is Nothing OrElse resultado.Result <> ResultadoBoton.OK Then
            Return ' cancelado
        End If
        Dim peticion As DireccionEntregaEnvioPeticion = PeticionDireccionEntrega(resultado.Parameters)
        ' El diálogo ya no deja aceptar sin ellos, pero la agencia los exige: no se manda nada sin teléfono y correo válidos.
        If Not DireccionEntregaEnvioDialogViewModel.TelefonoValido(peticion.Telefono) Then
            _dialogService.ShowError("Indique un teléfono de contacto: la agencia lo exige para cambiar la dirección.")
            Return
        End If
        If Not DireccionEntregaEnvioDialogViewModel.CorreoValido(peticion.Correo) Then
            _dialogService.ShowError("Indique un correo electrónico válido: la agencia lo exige para cambiar la dirección.")
            Return
        End If
        Await EjecutarGestion(envio, "Cambiar dirección de entrega", "cambiar la dirección de entrega de",
            Async Function()
                Dim respuesta As MensajeGestionEnvioDto = Await _servicio.CambiarDireccionEntregaEnvio(envio.Numero, peticion)
                Return If(respuesta?.Mensaje, "Dirección de entrega cambiada.")
            End Function)
    End Function

    ''' <summary>
    ''' Lo común a las cuatro: botones desactivados mientras dura, el mensaje de la API al terminar y el envío, su historia y
    ''' sus gestiones refrescados (la API escribe una línea en la historia). Si la API rechaza, su mensaje tal cual.
    ''' </summary>
    Private Async Function EjecutarGestion(envio As EnviosAgencia, titulo As String, accion As String, llamada As Func(Of Task(Of String))) As Task
        Dim mensaje As String
        Try
            GestionEnCurso = True
            EstaOcupado = True
            mensaje = Await llamada()
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, $"AgenciasViewModel.{titulo}")
            _dialogService.ShowError($"No se ha podido {accion} {DescripcionEnvioGestion(envio)}:" & vbCr & ex.Message)
            Return
        Finally
            EstaOcupado = False
            GestionEnCurso = False
        End Try
        _dialogService.ShowNotification(titulo, mensaje)
        Await RefrescarEnvioTrasGestion(envio)
    End Function

    ''' <summary>Recarga la lista de la pestaña, vuelve a seleccionar el envío y recarga su historia y sus gestiones.</summary>
    Friend Async Function RefrescarEnvioTrasGestion(envio As EnviosAgencia) As Task
        Dim recargado As EnviosAgencia = Nothing
        Try
            If PestannaNombre = Pestannas.INCIDENTADOS AndAlso Not IsNothing(empresaSeleccionada) Then
                Await CargarIncidentados()
                recargado = listaIncidentados?.FirstOrDefault(Function(e) e.Numero = envio.Numero)
            ElseIf PestannaNombre = Pestannas.TRAMITADOS AndAlso Not IsNothing(empresaSeleccionada) AndAlso Not IsNothing(agenciaSeleccionada) Then
                listaEnviosTramitados = _servicio.CargarListaEnviosTramitados(empresaSeleccionada.Número, agenciaSeleccionada.Numero, fechaFiltro)
                recargado = listaEnviosTramitados?.FirstOrDefault(Function(e) e.Numero = envio.Numero)
            ElseIf PestannaNombre = Pestannas.RETRASADOS Then
                CargarRetrasados()
            End If
            If recargado IsNot Nothing Then
                envioActual = recargado
            End If
            listaHistoriaEnvio = _servicio.CargarListaHistoriaEnvio(envio.Numero)
        Catch ex As Exception
            Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.RefrescarEnvioTrasGestion")
        End Try
        ' Si se ha vuelto a seleccionar, el setter de envioActual ya las ha pedido; si no, se piden para el que sigue seleccionado.
        If recargado Is Nothing AndAlso envioActual IsNot Nothing AndAlso envioActual.Numero = envio.Numero Then
            CargaGestiones = CargarGestionesAsync(envioActual)
        End If
        Await CargaGestiones
    End Function

    ' ===== NestoAPI#699 (corte 2): pestaña Devueltos, «volver a enviar» y «abonar» =====
    ' La agencia devuelve un envío (o lo deja incidentado) y el almacén o el vendedor dicen si el cliente lo sigue queriendo.
    ' «Volver a enviar» crea en la API un envío NUEVO del mismo pedido (NestoAPI#870: nace en Pendientes y la API no deja
    ' imprimirlo, pasarlo a en curso ni tramitarlo hasta que vuelva la caja); «Abonar» solo lo apunta (el abono se hace con Copiar factura).

    Private _listaDevueltos As ObservableCollection(Of EnvioDevueltoModel)
    Public Property listaDevueltos As ObservableCollection(Of EnvioDevueltoModel)
        Get
            Return _listaDevueltos
        End Get
        Set(value As ObservableCollection(Of EnvioDevueltoModel))
            Dim unused = SetProperty(_listaDevueltos, value)
        End Set
    End Property

    Private _devueltoSeleccionado As EnvioDevueltoModel
    Public Property DevueltoSeleccionado As EnvioDevueltoModel
        Get
            Return _devueltoSeleccionado
        End Get
        Set(value As EnvioDevueltoModel)
            If SetProperty(_devueltoSeleccionado, value) Then
                ReenviarDevueltoCommand?.NotifyCanExecuteChanged()
                AbonarDevueltoCommand?.NotifyCanExecuteChanged()
                YaEstaAquiDevueltoCommand?.NotifyCanExecuteChanged()
                AbonarEscaneandoDevueltoCommand?.NotifyCanExecuteChanged()
                AbonoHechoDevueltoCommand?.NotifyCanExecuteChanged()
                NoProcedeAbonarDevueltoCommand?.NotifyCanExecuteChanged()
                CambiarDecisionDevueltoCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Public Property ReenviarDevueltoCommand As RelayCommand
    Public Property AbonarDevueltoCommand As RelayCommand
    Public Property CargarDevueltosCommand As RelayCommand

    ''' <summary>Solo se decide una vez: con la fila sin decidir.</summary>
    Private Function CanDecidirDevuelto() As Boolean
        Return DevueltoSeleccionado IsNot Nothing AndAlso DevueltoSeleccionado.SinDecidir
    End Function

    Private Async Sub OnCargarDevueltos()
        Await CargarDevueltos()
    End Sub

    Private Async Sub OnReenviarDevuelto()
        Await ReenviarDevueltoSeleccionado()
    End Sub

    Private Async Sub OnAbonarDevuelto()
        Await AbonarDevueltoSeleccionado()
    End Sub

    ' ===== NestoAPI#870: «Ya está aquí» =====
    ' El reenvío nace en Pendientes y la API no lo deja salir hasta que la caja del envío original haya vuelto. La marca la pone
    ' Ariadna leyendo la etiqueta o, de respaldo, este botón (POST api/EnviosAgencias/{id}/HaVuelto, idempotente).

    Public Property YaEstaAquiDevueltoCommand As RelayCommand

    ''' <summary>Con una fila cuya caja no conste todavía como vuelta.</summary>
    Private Function CanYaEstaAquiDevuelto() As Boolean
        Return DevueltoSeleccionado IsNot Nothing AndAlso Not DevueltoSeleccionado.HaVuelto
    End Function

    Private Async Sub OnYaEstaAquiDevuelto()
        Await YaEstaAquiDevueltoSeleccionado()
    End Sub

    ''' <summary>«Ya está aquí»: marca que la caja del envío seleccionado ha vuelto, enseña el Mensaje de la API y refresca la lista.</summary>
    Friend Async Function YaEstaAquiDevueltoSeleccionado() As Task
        Dim devuelto As EnvioDevueltoModel = DevueltoSeleccionado
        If devuelto Is Nothing OrElse devuelto.HaVuelto Then
            Return
        End If
        Dim excepcion As Exception = Nothing
        Dim respuesta As EnvioHaVueltoModel = Nothing
        Try
            EstaOcupado = True
            ' Incidencia 1680: con un reenvío de GLS no se pide la etiqueta (el reenvío va con la agencia del original)
            respuesta = Await _servicio.MarcarHaVuelto(devuelto.Numero, PedirEtiquetaAlVolver(devuelto.Agencia))
            AtenderEtiquetaDelReenvio(respuesta)
            ' Circuito de devoluciones: qué hacer con la caja, delante, y lo de la etiqueta del reenvío detrás
            Dim queHacer As String = TextoQueHacer(respuesta)
            Dim mensaje As String = TextoMensajeHaVuelto(respuesta, $"Queda marcado que la caja del envío {devuelto.Numero} ha vuelto.")
            _dialogService.ShowNotification("Ya está aquí",
                String.Join(vbCr & vbCr, {queHacer, mensaje, TextoEtiquetaDelReenvio(respuesta)}.Where(Function(t) Not String.IsNullOrWhiteSpace(t))))
        Catch ex As Exception
            excepcion = ex
            ' 404/409/503: el Message de la API tal cual
            _dialogService.ShowError(ex.Message)
        Finally
            EstaOcupado = False
        End Try
        If excepcion Is Nothing Then
            Await CargarDevueltos()
            Await OfrecerAbonarTrasHaVuelto(respuesta)
        Else
            Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.YaEstaAquiDevueltoSeleccionado")
        End If
    End Function

    ''' <param name="numeroASeleccionar">El envío que se quiere dejar seleccionado (si se ve); sin él, el que ya lo estaba.</param>
    ''' <param name="errorEnDialogo">False desde la caja de lectura: el fallo va al mensaje de la caja, sin diálogo que obligue a soltar el lector.</param>
    Friend Async Function CargarDevueltos(Optional numeroASeleccionar As Integer? = Nothing, Optional errorEnDialogo As Boolean = True) As Task
        If empresaSeleccionada Is Nothing Then
            Return
        End If
        Dim numeroSeleccionado As Integer? = If(numeroASeleccionar, DevueltoSeleccionado?.Numero)
        Try
            Dim lista As List(Of EnvioDevueltoModel) = Await _servicio.CargarListaDevueltos(empresaSeleccionada.Número)
            _todosDevueltos = If(lista, New List(Of EnvioDevueltoModel))
            AplicarFiltroDevueltos(numeroSeleccionado)
        Catch ex As Exception
            _todosDevueltos = New List(Of EnvioDevueltoModel)
            AplicarFiltroDevueltos(Nothing)
            Dim texto As String = "No se pudieron cargar los envíos devueltos: " & ex.Message
            If errorEnDialogo Then
                _dialogService.ShowError(texto)
            Else
                LecturaDevueltoConError = True
                MensajeLecturaDevuelto = texto
            End If
        End Try
    End Function

    ' ===== Sugerencia 1329: por defecto solo lo que tiene algo por hacer =====
    ' La API trae todos los devueltos con «Resuelto» (caja aquí + decisión + reenvío ya tramitado). La pestaña oculta los resueltos
    ' salvo con la casilla «Ver también los resueltos».

    Private _todosDevueltos As List(Of EnvioDevueltoModel) = New List(Of EnvioDevueltoModel)

    Private _verDevueltosResueltos As Boolean
    Public Property VerDevueltosResueltos As Boolean
        Get
            Return _verDevueltosResueltos
        End Get
        Set(value As Boolean)
            If SetProperty(_verDevueltosResueltos, value) Then
                AplicarFiltroDevueltos(DevueltoSeleccionado?.Numero)
            End If
        End Set
    End Property

    Private _textoDevueltosResueltosOcultos As String
    ''' <summary>«3 resueltos ocultos» al lado de la casilla; vacío si no se oculta ninguno.</summary>
    Public Property TextoDevueltosResueltosOcultos As String
        Get
            Return _textoDevueltosResueltosOcultos
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_textoDevueltosResueltosOcultos, value)
        End Set
    End Property

    Friend Shared Function TextoResueltosOcultos(ocultos As Integer) As String
        If ocultos <= 0 Then
            Return String.Empty
        End If
        Return If(ocultos = 1, "1 resuelto oculto", $"{ocultos} resueltos ocultos")
    End Function

    Private Sub AplicarFiltroDevueltos(numeroSeleccionado As Integer?)
        Dim visibles As List(Of EnvioDevueltoModel) = EnvioDevueltoModel.Visibles(_todosDevueltos, VerDevueltosResueltos)
        listaDevueltos = New ObservableCollection(Of EnvioDevueltoModel)(visibles)
        TextoDevueltosResueltosOcultos = TextoResueltosOcultos(_todosDevueltos.Count - visibles.Count)
        DevueltoSeleccionado = If(listaDevueltos.FirstOrDefault(Function(d) numeroSeleccionado.HasValue AndAlso d.Numero = numeroSeleccionado.Value),
                                  listaDevueltos.FirstOrDefault())
    End Sub

    ' ===== Sugerencia 1329: caja de lectura en Devueltos =====
    ' Se lee (o teclea) el código de barras de la etiqueta o el número del envío y, con Intro, POST api/EnviosAgencias/HaVuelto
    ' {Codigo} (el mismo de Ariadna). Sin diálogos: el resultado va en un mensaje debajo, la caja se vacía y sigue con el foco
    ' (no se toca EstaOcupado, cuyo indicador taparía la ventana y se llevaría el foco) para leer el siguiente.

    Private ReadOnly _semaforoLecturaDevuelto As New System.Threading.SemaphoreSlim(1, 1)

    Private _lecturaDevuelto As String
    Public Property LecturaDevuelto As String
        Get
            Return _lecturaDevuelto
        End Get
        Set(value As String)
            Dim unused = SetProperty(_lecturaDevuelto, value)
        End Set
    End Property

    Private _mensajeLecturaDevuelto As String
    Public Property MensajeLecturaDevuelto As String
        Get
            Return _mensajeLecturaDevuelto
        End Get
        Set(value As String)
            Dim unused = SetProperty(_mensajeLecturaDevuelto, value)
        End Set
    End Property

    Private _lecturaDevueltoConError As Boolean
    Public Property LecturaDevueltoConError As Boolean
        Get
            Return _lecturaDevueltoConError
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_lecturaDevueltoConError, value)
        End Set
    End Property

    Private _leerDevueltoCommand As RelayCommand
    Public ReadOnly Property LeerDevueltoCommand As RelayCommand
        Get
            If _leerDevueltoCommand Is Nothing Then
                _leerDevueltoCommand = New RelayCommand(AddressOf OnLeerDevuelto)
            End If
            Return _leerDevueltoCommand
        End Get
    End Property

    Private Async Sub OnLeerDevuelto()
        Await LeerDevuelto()
    End Sub

    ''' <summary>El mensaje corto tras una lectura correcta: el de la API (envío, cliente, si ya estaba, si tenía reenvío esperando).</summary>
    Friend Shared Function TextoLecturaCorrecta(codigo As String, respuesta As EnvioHaVueltoModel) As String
        If respuesta Is Nothing Then
            Return $"{codigo}: queda marcado que la caja ha vuelto."
        End If
        If ReenvioQuedaEnPendientes(respuesta) Then
            Return CabezaReenvioEnPendientes(respuesta)
        End If
        If Not String.IsNullOrWhiteSpace(respuesta.Mensaje) Then
            Return respuesta.Mensaje.Trim()
        End If
        Return If(respuesta.YaEstabaMarcado,
                  $"Ya estaba marcado: la caja del envío {respuesta.Envio} ya había vuelto.",
                  $"La caja del envío {respuesta.Envio} ha vuelto al almacén.")
    End Function

    ' ===== Circuito de devoluciones (NestoAPI, 02/12/26), punto 6: qué hacer con la caja y la etiqueta del reenvío =====
    ' «Ha vuelto» (botón y lectura) pide imprimirEtiqueta=true. La respuesta trae QueHacer (se destaca), si la etiqueta del reenvío ha
    ' salido (y en qué impresora) o por qué no y, si la agencia es de las que se imprimen en Nesto (EtiquetaEnNesto), el reenvío que la
    ' espera: ese no se puede imprimir desde aquí sin rehacer el «Insertar e Imprimir» de la pestaña Pedidos (peso, bultos, servicio,
    ' facturar al imprimir…), así que se deja seleccionado en Pendientes y se dice cómo imprimirlo.

    Private _queHacerLecturaDevuelto As String
    ''' <summary>Lo que hay que hacer con la última caja leída («ABONAR…», «VOLVER A ENVIAR…», «SIN DECIDIR…»), destacado; vacío si no hay.</summary>
    Public Property QueHacerLecturaDevuelto As String
        Get
            Return _queHacerLecturaDevuelto
        End Get
        Set(value As String)
            Dim unused = SetProperty(_queHacerLecturaDevuelto, value)
        End Set
    End Property

    ''' <summary>«QUÉ HACER: ABONAR…» según QueHacer de la API; Nothing si no lo trae (API anterior).</summary>
    Friend Shared Function TextoQueHacer(respuesta As EnvioHaVueltoModel) As String
        Dim queHacer As String = respuesta?.QueHacer?.Trim()
        If String.IsNullOrEmpty(queHacer) Then
            Return Nothing
        End If
        Select Case queHacer
            Case EnvioDevueltoModel.ABONAR
                Return $"QUÉ HACER: ABONAR. Abone lo que viene en la caja del envío {respuesta.Envio} («Abonar lo que ha vuelto…»)."
            Case EnvioDevueltoModel.REENVIAR
                Return If(respuesta.EnvioNuevo.HasValue,
                    $"QUÉ HACER: VOLVER A ENVIAR. Sale en el reenvío {respuesta.EnvioNuevo}.",
                    "QUÉ HACER: VOLVER A ENVIAR.")
            Case Else
                Return "QUÉ HACER: SIN DECIDIR. Pregunte qué se hace con esta caja (volver a enviar o abonar)."
        End Select
    End Function

    ''' <summary>Lo de la etiqueta del reenvío: impresa (y dónde), por qué no, o cómo imprimirla en Nesto. Vacío si no hay reenvío esperando.</summary>
    Friend Shared Function TextoEtiquetaDelReenvio(respuesta As EnvioHaVueltoModel) As String
        If respuesta Is Nothing Then
            Return String.Empty
        End If
        Dim reenvio As ReenvioPendienteDeEtiquetaModel = respuesta.ReenvioPendienteDeEtiqueta
        Dim numero As String = If(reenvio IsNot Nothing, reenvio.Envio.ToString(), respuesta.EnvioNuevo?.ToString())
        Dim partes As New List(Of String)
        If respuesta.EtiquetaImpresa Then
            partes.Add(If(String.IsNullOrWhiteSpace(respuesta.Impresora),
                $"La etiqueta del reenvío {numero} ya se ha impreso.",
                $"La etiqueta del reenvío {numero} ya se ha impreso en {respuesta.Impresora.Trim()}."))
        ElseIf ReenvioQuedaEnPendientes(respuesta) Then
            ' Incidencia 1680: no se imprime nada al volver la caja; la etiqueta sale al tramitar el reenvío
            Dim datos As New List(Of String)
            If Not String.IsNullOrWhiteSpace(reenvio.NombreAgencia) Then
                datos.Add(reenvio.NombreAgencia.Trim())
            End If
            If reenvio.Bultos > 0 Then
                datos.Add(If(reenvio.Bultos = 1, "1 bulto", $"{reenvio.Bultos} bultos"))
            End If
            Dim entreParentesis As String = If(datos.Count = 0, String.Empty, $" ({String.Join(", ", datos)})")
            partes.Add($"El reenvío {reenvio.Envio}{entreParentesis} queda en Pendientes: su etiqueta saldrá al tramitarlo.")
        ElseIf Not String.IsNullOrWhiteSpace(respuesta.MotivoSinEtiqueta) Then
            partes.Add($"La etiqueta del reenvío {numero} no ha salido: {respuesta.MotivoSinEtiqueta.Trim()}")
        End If
        Return String.Join(" ", partes)
    End Function

    ''' <summary>El reenvío que se deja seleccionado la próxima vez que se carguen los pendientes (Nothing si no hay).</summary>
    Friend Property PendienteASeleccionar As Integer?

    ''' <summary>Con una etiqueta que se imprime en Nesto, deja ese reenvío para seleccionarlo en Pendientes. Friend para los tests.</summary>
    Friend Sub AtenderEtiquetaDelReenvio(respuesta As EnvioHaVueltoModel)
        Dim reenvio As ReenvioPendienteDeEtiquetaModel = respuesta?.ReenvioPendienteDeEtiqueta
        If Not ReenvioQuedaEnPendientes(respuesta) OrElse reenvio.Envio <= 0 Then
            Return
        End If
        PendienteASeleccionar = reenvio.Envio
    End Sub

    ' ===== Incidencia 1680 (jefe de almacén, 14/12/26): el reenvío de GLS no saca etiqueta al volver la caja =====
    ' Con GLS la tramitación se hace después, al cerrar la ruta («Tramitar todos»), y entonces sale su etiqueta. Si al volver la caja
    ' se pedía imprimirEtiqueta=true, la API (con Agencias:GlsTramitarPorApi) imprimía una pegatina del reenvío que no servía: el
    ' reenvío seguía en Pendientes y mañana salía otra. Ahora, con un reenvío de GLS (agencias 1 y 5) no se pide la etiqueta, y con
    ' él o con cualquiera cuya etiqueta sea de Nesto (EtiquetaEnNesto) solo se avisa de que queda en Pendientes. CTT, Innovatrans y
    ' reparto propio, como antes: la API la tramita e imprime en el acto.

    ''' <summary>Agencias de GLS (la 1 y la de la empresa espejo, la 5).</summary>
    Friend Shared Function EsAgenciaGls(agencia As Integer) As Boolean
        Return agencia = AGENCIA_GLS OrElse agencia = AGENCIA_GLS_EMPRESA_ESPEJO
    End Function

    ''' <summary>Si «ha vuelto» pide la etiqueta del reenvío: no con GLS (el reenvío va con la agencia del envío original). Sin agencia conocida, sí (como antes).</summary>
    Friend Shared Function PedirEtiquetaAlVolver(agenciaDelEnvio As Integer?) As Boolean
        Return Not (agenciaDelEnvio.HasValue AndAlso EsAgenciaGls(agenciaDelEnvio.Value))
    End Function

    ''' <summary>El reenvío que esperaba la caja se queda en Pendientes hasta tramitarlo: sin etiqueta impresa y de GLS o con la etiqueta en Nesto.</summary>
    Friend Shared Function ReenvioQuedaEnPendientes(respuesta As EnvioHaVueltoModel) As Boolean
        Dim reenvio As ReenvioPendienteDeEtiquetaModel = respuesta?.ReenvioPendienteDeEtiqueta
        Return reenvio IsNot Nothing AndAlso Not respuesta.EtiquetaImpresa AndAlso (reenvio.EtiquetaEnNesto OrElse EsAgenciaGls(reenvio.Agencia))
    End Function

    ''' <summary>La primera frase cuando el reenvío queda en Pendientes (el Mensaje de la API diría «ya se puede imprimir»).</summary>
    Friend Shared Function CabezaReenvioEnPendientes(respuesta As EnvioHaVueltoModel) As String
        Dim cabeza As String = If(respuesta.YaEstabaMarcado,
            $"Ya estaba marcado: la caja del envío {respuesta.Envio} ya había vuelto.",
            $"La caja del envío {respuesta.Envio} ha vuelto.")
        Return If(String.IsNullOrWhiteSpace(respuesta.AvisoEnviadoA), cabeza, $"{cabeza} Se ha avisado a {respuesta.AvisoEnviadoA.Trim()}.")
    End Function

    ''' <summary>El texto principal de «ha vuelto»: el Mensaje de la API o, si el reenvío queda en Pendientes, el de la incidencia 1680.</summary>
    Friend Shared Function TextoMensajeHaVuelto(respuesta As EnvioHaVueltoModel, porDefecto As String) As String
        If ReenvioQuedaEnPendientes(respuesta) Then
            Return CabezaReenvioEnPendientes(respuesta)
        End If
        Return If(String.IsNullOrWhiteSpace(respuesta?.Mensaje), porDefecto, respuesta.Mensaje.Trim())
    End Function

    ''' <summary>La agencia del envío leído en la caja de lectura, si casa con una fila de Devueltos (número o código de barras); si no, Nothing.</summary>
    Friend Function AgenciaDelDevueltoLeido(codigo As String) As Integer?
        If String.IsNullOrWhiteSpace(codigo) OrElse _todosDevueltos Is Nothing Then
            Return Nothing
        End If
        Dim leido As String = codigo.Trim()
        Dim fila As EnvioDevueltoModel = _todosDevueltos.FirstOrDefault(Function(d) d IsNot Nothing AndAlso
            (d.Numero.ToString() = leido OrElse
             (Not String.IsNullOrWhiteSpace(d.CodigoBarras) AndAlso leido.StartsWith(d.CodigoBarras.Trim(), StringComparison.OrdinalIgnoreCase))))
        Return If(fila Is Nothing, CType(Nothing, Integer?), fila.Agencia)
    End Function

    ''' <summary>Una lectura de la caja: marca, enseña el resultado, vacía la caja y actualiza la lista. Friend para los tests.</summary>
    Friend Async Function LeerDevuelto() As Task
        Dim codigo As String = If(LecturaDevuelto, String.Empty).Trim()
        LecturaDevuelto = String.Empty
        If codigo = String.Empty Then
            Return
        End If
        ' Una lectura detrás de otra: el lector puede disparar la siguiente antes de que termine la anterior.
        Dim respuesta As EnvioHaVueltoModel = Nothing
        Await _semaforoLecturaDevuelto.WaitAsync()
        Try
            Try
                respuesta = Await _servicio.MarcarHaVueltoPorLectura(codigo, PedirEtiquetaAlVolver(AgenciaDelDevueltoLeido(codigo)))
            Catch ex As Exception
                LecturaDevueltoConError = True
                QueHacerLecturaDevuelto = Nothing
                MensajeLecturaDevuelto = $"{codigo}: {ex.Message}"
                ' 400/404/409/503 de la API llegan como Exception con su Message (lectura equivocada: no es un error del sistema);
                ' lo demás (red, autorización), a ELMAH.
                If ex.GetType() IsNot GetType(Exception) Then
                    Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.LeerDevuelto")
                End If
                respuesta = Nothing
                Return
            End Try
            LecturaDevueltoConError = False
            AtenderEtiquetaDelReenvio(respuesta)
            QueHacerLecturaDevuelto = TextoQueHacer(respuesta)
            Dim etiqueta As String = TextoEtiquetaDelReenvio(respuesta)
            MensajeLecturaDevuelto = If(String.IsNullOrEmpty(etiqueta), TextoLecturaCorrecta(codigo, respuesta), $"{TextoLecturaCorrecta(codigo, respuesta)} {etiqueta}")
            Await CargarDevueltos(If(respuesta IsNot Nothing AndAlso respuesta.Envio > 0, CType(respuesta.Envio, Integer?), Nothing), errorEnDialogo:=False)
        Finally
            Dim unused = _semaforoLecturaDevuelto.Release()
        End Try
        ' Circuito de devoluciones: fuera del semáforo (la ventana de abonar es modal y la caja de lectura no debe quedarse bloqueada)
        Await OfrecerAbonarTrasHaVuelto(respuesta)
    End Function

    ' ===== Circuito de devoluciones (NestoAPI, Carlos 02/12/26): abonar escaneando lo que ha vuelto =====
    ' «Abonar lo que ha vuelto…» abre AbonarEnvioDevueltoDialog (ControlesUsuario): se lee lo que viene en la caja y se hace la
    ' rectificativa solo de eso (ensayo y confirmación). También se ofrece justo después de «ha vuelto» si la caja es para abonar.
    ' «Abono hecho por fuera…» apunta la rectificativa hecha con Copiar factura; «No procede abonar…», con su motivo. Los permisos
    ' y la caja los comprueba la API (403/409 con su texto).

    Public Property AbonarEscaneandoDevueltoCommand As RelayCommand
    Public Property AbonoHechoDevueltoCommand As RelayCommand
    Public Property NoProcedeAbonarDevueltoCommand As RelayCommand

    Friend Const TITULO_ABONAR_ESCANEANDO As String = "Abonar lo que ha vuelto"
    Friend Const TITULO_ABONO_HECHO As String = "Abono hecho por fuera"
    Friend Const TITULO_NO_PROCEDE_ABONAR As String = "No procede abonar"
    Friend Const LARGO_MOTIVO_ABONO As Integer = 255

    ''' <summary>Con decisión «Abonar» (o sin decidir) y sin abono ni «no procede».</summary>
    Private Function CanAbonarEscaneandoDevuelto() As Boolean
        Return DevueltoSeleccionado IsNot Nothing AndAlso DevueltoSeleccionado.SePuedeAbonar
    End Function

    Private Function CanNoProcedeAbonarDevuelto() As Boolean
        Return DevueltoSeleccionado IsNot Nothing AndAlso DevueltoSeleccionado.SePuedeDecirQueNoProcede
    End Function

    Private Async Sub OnAbonarEscaneandoDevuelto()
        Dim devuelto As EnvioDevueltoModel = DevueltoSeleccionado
        If devuelto IsNot Nothing Then
            Await AbrirAbonoEscaneando(devuelto.Numero)
        End If
    End Sub

    Private Async Sub OnAbonoHechoDevuelto()
        Await AbonoHechoDevueltoSeleccionado()
    End Sub

    Private Async Sub OnNoProcedeAbonarDevuelto()
        Await NoProcedeAbonarDevueltoSeleccionado()
    End Sub

    ''' <summary>Abre «Abonar lo que ha vuelto» del envío; si se ha abonado (OK), refresca Devueltos dejándolo seleccionado.</summary>
    Friend Async Function AbrirAbonoEscaneando(numeroEnvio As Integer) As Task
        Dim resultado As ResultadoDialogo = Await _dialogService.ShowDialogAsync(AbonarEnvioDevueltoDialogViewModel.NOMBRE,
            New ParametrosDialogo From {{AbonarEnvioDevueltoDialogViewModel.PARAMETRO_ENVIO, numeroEnvio}})
        If resultado IsNot Nothing AndAlso resultado.Result = ResultadoBoton.OK Then
            Await CargarDevueltos(numeroEnvio)
        End If
    End Function

    ''' <summary>
    ''' Tras «ha vuelto» (botón o lectura): si la API dice que la caja es para ABONAR y aún no consta el abono, pregunta si abonar ya
    ''' escaneando lo que viene en ella. Friend para los tests.
    ''' </summary>
    Friend Async Function OfrecerAbonarTrasHaVuelto(respuesta As EnvioHaVueltoModel) As Task
        If respuesta Is Nothing OrElse respuesta.Envio <= 0 OrElse
                Not String.Equals(respuesta.QueHacer?.Trim(), EnvioDevueltoModel.ABONAR, StringComparison.OrdinalIgnoreCase) Then
            Return
        End If
        Dim fila As EnvioDevueltoModel = _todosDevueltos?.FirstOrDefault(Function(d) d IsNot Nothing AndAlso d.Numero = respuesta.Envio)
        If fila IsNot Nothing AndAlso fila.AbonoResuelto Then
            Return ' ya consta el abono (o que no procede)
        End If
        If Not _dialogService.ShowConfirmationAnswer(TITULO_ABONAR_ESCANEANDO,
                $"La caja del envío {respuesta.Envio} es para ABONAR.{vbCr}{vbCr}¿Abonar ahora escaneando lo que viene en la caja?") Then
            Return
        End If
        Await AbrirAbonoEscaneando(respuesta.Envio)
    End Function

    ''' <summary>
    ''' «Abono hecho por fuera…»: el envío ya se abonó con Copiar factura (o en Nesto viejo): pide la rectificativa y si fue parcial, y lo
    ''' apunta (POST …/AbonoHecho). Sin decidir, la API apunta «Abonar» en el mismo paso. Friend para los tests.
    ''' </summary>
    Friend Async Function AbonoHechoDevueltoSeleccionado() As Task
        Dim devuelto As EnvioDevueltoModel = DevueltoSeleccionado
        If devuelto Is Nothing OrElse Not devuelto.SePuedeAbonar Then
            Return
        End If
        Dim factura As String = _dialogService.GetText(TITULO_ABONO_HECHO,
            $"El envío {devuelto.Numero} ya se abonó por fuera (Copiar factura…). Escriba la factura rectificativa con la que se abonó:")
        If String.IsNullOrWhiteSpace(factura) Then
            Return
        End If
        factura = factura.Trim()
        Dim parcial As Boolean = _dialogService.ShowConfirmationAnswer(TITULO_ABONO_HECHO,
            $"¿Con la rectificativa {factura} se abonó solo una PARTE de lo que salió en el envío {devuelto.Numero}?{vbCr}{vbCr}Sí = abono parcial; No = se abonó todo.", True)
        Dim excepcion As Exception = Nothing
        Try
            EstaOcupado = True
            Dim estado As EstadoAbonoEnvioModel = Await _servicio.ApuntarAbonoHechoDevuelto(devuelto.Numero,
                New AbonoHechoEnvioPeticion With {.Factura = factura, .Parcial = parcial})
            EstaOcupado = False
            _dialogService.ShowNotification(TITULO_ABONO_HECHO,
                If(String.IsNullOrWhiteSpace(estado?.Mensaje), $"Queda apuntado que el envío {devuelto.Numero} se abonó con la rectificativa {factura}.", estado.Mensaje))
        Catch ex As Exception
            excepcion = ex
            EstaOcupado = False
            ' 400 FACTURA_NO_EXISTE, 409 DECISION_REENVIAR / ABONO_HECHO, 503 SIN_SCRIPT…: el Message de la API tal cual
            _dialogService.ShowError($"No se ha podido apuntar el abono del envío {devuelto.Numero}:{vbCr}{ex.Message}")
        Finally
            EstaOcupado = False
        End Try
        If excepcion Is Nothing Then
            Await CargarDevueltos(devuelto.Numero)
        ElseIf TypeOf excepcion IsNot ApiRepartoException Then
            Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.AbonoHechoDevueltoSeleccionado")
        End If
    End Function

    ''' <summary>«No procede abonar…»: con su motivo (obligatorio), el envío para abonar deja de estar pendiente sin rectificativa. Friend para los tests.</summary>
    Friend Async Function NoProcedeAbonarDevueltoSeleccionado() As Task
        Dim devuelto As EnvioDevueltoModel = DevueltoSeleccionado
        If devuelto Is Nothing OrElse Not devuelto.SePuedeDecirQueNoProcede Then
            Return
        End If
        Dim pedido As ResultadoDialogo = Await _dialogService.ShowDialogAsync(MotivoObligatorioDialogViewModel.NOMBRE, New ParametrosDialogo From {
            {MotivoObligatorioDialogViewModel.PARAMETRO_TITULO, TITULO_NO_PROCEDE_ABONAR},
            {MotivoObligatorioDialogViewModel.PARAMETRO_MENSAJE, $"El envío {devuelto.Numero} estaba para abonar. Si no procede abonarlo, diga por qué: deja de estar pendiente en Devueltos sin hacer rectificativa."},
            {MotivoObligatorioDialogViewModel.PARAMETRO_TEXTO_ACEPTAR, "No procede abonar"},
            {MotivoObligatorioDialogViewModel.PARAMETRO_LONGITUD_MAXIMA, LARGO_MOTIVO_ABONO}
        })
        If pedido Is Nothing OrElse pedido.Result <> ResultadoBoton.OK Then
            Return
        End If
        Dim motivo As String = pedido.Parameters?.GetValue(Of String)(MotivoObligatorioDialogViewModel.PARAMETRO_MOTIVO)?.Trim()
        If Not MotivoObligatorioDialogViewModel.MotivoValido(motivo, LARGO_MOTIVO_ABONO) Then
            Return
        End If
        Dim excepcion As Exception = Nothing
        Try
            EstaOcupado = True
            Dim estado As EstadoAbonoEnvioModel = Await _servicio.NoProcedeAbonarDevuelto(devuelto.Numero, motivo)
            EstaOcupado = False
            _dialogService.ShowNotification(TITULO_NO_PROCEDE_ABONAR,
                If(String.IsNullOrWhiteSpace(estado?.Mensaje), $"Queda apuntado que no procede abonar el envío {devuelto.Numero}.", estado.Mensaje))
        Catch ex As Exception
            excepcion = ex
            EstaOcupado = False
            _dialogService.ShowError($"No se ha podido apuntar que no procede abonar el envío {devuelto.Numero}:{vbCr}{ex.Message}")
        Finally
            EstaOcupado = False
        End Try
        If excepcion Is Nothing Then
            Await CargarDevueltos(devuelto.Numero)
        ElseIf TypeOf excepcion IsNot ApiRepartoException Then
            Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.NoProcedeAbonarDevueltoSeleccionado")
        End If
    End Function

    ' Sugerencia 1356: el paso de decidir (diálogo, llamada, mensajes) es ControlesUsuario.Services.DecisorEnviosDevueltos, el
    ' mismo que usa la pestaña «Entrega» del detalle del pedido. Aquí solo se le dan las llamadas de IAgenciaService, ELMAH y el
    ' «ocupado» de la ventana.
    Friend Shared Function ParametrosReenvio(devuelto As EnvioDevueltoModel) As ParametrosDialogo
        Return DecisorEnviosDevueltos.ParametrosReenvio(devuelto)
    End Function

    Friend Shared Function PeticionReenvio(parametros As ParametrosDialogo) As ReenvioEnvioPeticion
        Return DecisorEnviosDevueltos.PeticionReenvio(parametros)
    End Function

    Private Function DecisorDevueltos(origen As String) As DecisorEnviosDevueltos
        Return New DecisorEnviosDevueltos(Function(numero, peticion) _servicio.ReenviarEnvioDevuelto(numero, peticion),
                                          Function(numero) _servicio.AbonarEnvioDevuelto(numero),
                                          _dialogService,
                                          Sub(ex) RegistrarErrorAgenciaEnElmah(ex, origen),
                                          Sub(ocupado) EstaOcupado = ocupado,
                                          Function(numero, peticion) _servicio.CambiarDecisionDevuelto(numero, peticion))
    End Function

    ' Circuito de devoluciones (NestoAPI, 02/12/26): «Cambiar decisión…» mientras la caja no ha llegado; solo si la API lo dice
    ' (PuedeCambiarDecision). El paso (diálogos, llamada, mensajes) es DecisorEnviosDevueltos.CambiarDecision.
    Public Property CambiarDecisionDevueltoCommand As RelayCommand

    Private Function CanCambiarDecisionDevuelto() As Boolean
        Return DevueltoSeleccionado IsNot Nothing AndAlso DevueltoSeleccionado.PuedeCambiarDecision
    End Function

    Private Async Sub OnCambiarDecisionDevuelto()
        Await CambiarDecisionDevueltoSeleccionado()
    End Sub

    ''' <summary>«Cambiar decisión…» del devuelto seleccionado; si cambia, refresca la lista. Friend para los tests.</summary>
    Friend Function CambiarDecisionDevueltoSeleccionado() As Task
        Return CambiarDecisionEnvio(DevueltoSeleccionado, "AgenciasViewModel.CambiarDecisionDevueltoSeleccionado",
                                    Function(numero) CargarDevueltos(numero))
    End Function

    ''' <summary>
    ''' El paso común de «Cambiar decisión…» en Devueltos y en Incidentados: DecisorEnviosDevueltos.CambiarDecision (diálogo, llamada y
    ''' mensajes, también el 403/409 de la API con su texto) y, si se ha cambiado, recargar la lista de esa pestaña en el mismo envío.
    ''' </summary>
    Private Async Function CambiarDecisionEnvio(envio As EnvioDevueltoModel, origen As String, recargar As Func(Of Integer?, Task)) As Task
        Dim resultado As ResultadoDecisionDevuelto = Await DecisorDevueltos(origen).CambiarDecision(envio)
        If resultado = ResultadoDecisionDevuelto.Decidido Then
            Await recargar(envio?.Numero)
        End If
    End Function

    ''' <summary>«El cliente lo sigue queriendo: volver a enviar…». Friend para probar el flujo sin UI.</summary>
    Friend Async Function ReenviarDevueltoSeleccionado() As Task
        Dim resultado As ResultadoDecisionDevuelto = Await DecisorDevueltos("AgenciasViewModel.ReenviarDevueltoSeleccionado").Reenviar(DevueltoSeleccionado)
        If resultado = ResultadoDecisionDevuelto.Decidido Then
            Await CargarDevueltos()
        End If
    End Function

    ''' <summary>«No lo quiere: abonar». Solo lo apunta: el abono se hace con Copiar factura.</summary>
    Friend Async Function AbonarDevueltoSeleccionado() As Task
        Dim resultado As ResultadoDecisionDevuelto = Await DecisorDevueltos("AgenciasViewModel.AbonarDevueltoSeleccionado").Abonar(DevueltoSeleccionado)
        If resultado = ResultadoDecisionDevuelto.Decidido Then
            Await CargarDevueltos()
        End If
    End Function

    ' ===== Sugerencia 1552 (Aida, 02/12/26): Incidentados con «vuelve» y lo que se hará al llegar =====
    ' Logística marca que un incidentado vuelve (sale entonces en Devueltos) y apunta ya qué hacer cuando llegue, con los mismos
    ' Reenviar/Abonar de Devueltos (DecisorEnviosDevueltos). Los datos vienen de GET api/EnviosAgencias/Incidentados/Decisiones;
    ' con una API que no lo tiene (404) o sin el script (400) la pestaña queda como antes: sin columna ni botones. Los permisos los
    ' garantiza la API (403 con su texto): aquí no se deshabilita nada por grupo.

    Private _decisionesIncidentados As Dictionary(Of Integer, EnvioDevueltoModel)

    Private _hayDecisionesIncidentados As Boolean
    ''' <summary>La API da lo apuntado de los incidentados: se ven la columna «Al llegar» y los botones.</summary>
    Public Property HayDecisionesIncidentados As Boolean
        Get
            Return _hayDecisionesIncidentados
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayDecisionesIncidentados, value)
        End Set
    End Property

    ''' <summary>La fila de Incidentados/Decisiones del envío seleccionado en Incidentados (Nothing sin datos de la API).</summary>
    Public ReadOnly Property IncidentadoSeleccionado As EnvioDevueltoModel
        Get
            Dim decision As EnvioDevueltoModel = Nothing
            If envioActual Is Nothing OrElse _decisionesIncidentados Is Nothing OrElse
                    Not _decisionesIncidentados.TryGetValue(envioActual.Numero, decision) Then
                Return Nothing
            End If
            Return decision
        End Get
    End Property

    ' Carlos y Aida (Logística), 02/12/26: la marca se llama «Solicitada devolución a origen» (en el contrato sigue siendo «Vuelve»).
    Friend Const TEXTO_MARCAR_VUELVE As String = "Solicitada devolución a origen"
    Friend Const TEXTO_QUITAR_VUELVE As String = "Quitar la devolución solicitada"

    ''' <summary>«Solicitada devolución a origen» o, si ya está marcado, «Quitar la devolución solicitada».</summary>
    Public ReadOnly Property TextoBotonVuelve As String
        Get
            Return If(IncidentadoSeleccionado IsNot Nothing AndAlso IncidentadoSeleccionado.Vuelve, TEXTO_QUITAR_VUELVE, TEXTO_MARCAR_VUELVE)
        End Get
    End Property

    Public ReadOnly Property AyudaBotonVuelve As String
        Get
            Return If(IncidentadoSeleccionado IsNot Nothing AndAlso IncidentadoSeleccionado.Vuelve,
                      "Quita la devolución solicitada: deja de salir en Devueltos mientras la agencia no lo devuelva. Lo apuntado para cuando llegue se mantiene.",
                      "Se ha solicitado a la agencia la devolución a origen de este envío: pasa a salir en Devueltos, donde Almacén verá qué hacer cuando llegue.")
        End Get
    End Property

    Public Property VuelveIncidentadoCommand As RelayCommand
    Public Property ReenviarIncidentadoCommand As RelayCommand
    Public Property AbonarIncidentadoCommand As RelayCommand

    Private Function CanDecidirIncidentado() As Boolean
        Return IncidentadoSeleccionado IsNot Nothing AndAlso IncidentadoSeleccionado.SinDecidir
    End Function

    Private Sub NotificarIncidentadoSeleccionado()
        OnPropertyChanged(NameOf(IncidentadoSeleccionado))
        OnPropertyChanged(NameOf(TextoBotonVuelve))
        OnPropertyChanged(NameOf(AyudaBotonVuelve))
        VuelveIncidentadoCommand?.NotifyCanExecuteChanged()
        ReenviarIncidentadoCommand?.NotifyCanExecuteChanged()
        AbonarIncidentadoCommand?.NotifyCanExecuteChanged()
        CambiarDecisionIncidentadoCommand?.NotifyCanExecuteChanged()
        OnPropertyChanged(NameOf(PuedeCambiarDecisionIncidentado))
    End Sub

    ' Carlos 03/12/26 (David apuntó «Reenviar» en cinco incidentados sin la devolución solicitada y Aida no podía deshacerlo): el
    ' mismo «Cambiar decisión…» de Devueltos en Incidentados. Solo con algo apuntado y si la API lo deja (PuedeCambiarDecision viene en
    ' GET …/Incidentados/Decisiones con la misma regla que en Devueltos); si al final no deja (403/409), su texto tal cual.
    Public Property CambiarDecisionIncidentadoCommand As RelayCommand

    ''' <summary>El incidentado seleccionado tiene una decisión apuntada que la API deja cambiar: se ve «Cambiar decisión…».</summary>
    Public ReadOnly Property PuedeCambiarDecisionIncidentado As Boolean
        Get
            Return CanCambiarDecisionIncidentado()
        End Get
    End Property

    Private Function CanCambiarDecisionIncidentado() As Boolean
        Dim incidentado As EnvioDevueltoModel = IncidentadoSeleccionado
        Return incidentado IsNot Nothing AndAlso Not incidentado.SinDecidir AndAlso incidentado.PuedeCambiarDecision
    End Function

    Private Async Sub OnCambiarDecisionIncidentado()
        Await CambiarDecisionIncidentadoSeleccionado()
    End Sub

    ''' <summary>«Cambiar decisión…» del incidentado seleccionado (el mismo paso que en Devueltos); si cambia, refresca la lista. Friend para los tests.</summary>
    Friend Function CambiarDecisionIncidentadoSeleccionado() As Task
        If Not CanCambiarDecisionIncidentado() Then
            Return Task.CompletedTask
        End If
        Return CambiarDecisionEnvio(IncidentadoSeleccionado, "AgenciasViewModel.CambiarDecisionIncidentadoSeleccionado",
                                    Function(numero) CargarIncidentados(numero))
    End Function

    ''' <summary>
    ''' Carga los incidentados y lo apuntado de cada uno (si la API lo tiene) antes de enseñarlos, para que la rejilla pinte ya la
    ''' columna «Al llegar». <paramref name="numeroASeleccionar"/>: el envío que se deja seleccionado si sigue en la lista.
    ''' </summary>
    Friend Async Function CargarIncidentados(Optional numeroASeleccionar As Integer? = Nothing) As Task
        If empresaSeleccionada Is Nothing Then
            Return
        End If
        Dim lista As ObservableCollection(Of EnviosAgencia) = _servicio.CargarListaIncidentados(empresaSeleccionada.Número)
        Dim decisiones As List(Of EnvioDevueltoModel) = Nothing
        Dim excepcion As Exception = Nothing
        Try
            decisiones = Await _servicio.CargarIncidentadosConDecision(empresaSeleccionada.Número)
        Catch ex As Exception
            excepcion = ex ' la pestaña sigue como antes, sin la columna
        End Try
        AplicarDecisionesIncidentados(lista, decisiones)
        listaIncidentados = lista
        If numeroASeleccionar.HasValue Then
            Dim fila As EnviosAgencia = lista?.FirstOrDefault(Function(e) e IsNot Nothing AndAlso e.Numero = numeroASeleccionar.Value)
            If fila IsNot Nothing Then
                envioActual = fila
            End If
        End If
        NotificarIncidentadoSeleccionado()
        If excepcion IsNot Nothing Then
            Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.CargarIncidentados")
        End If
    End Function

    ''' <summary>Rellena «Al llegar» de cada fila con lo que dice la API (Nothing: la API no lo tiene y no se enseña nada).</summary>
    Friend Sub AplicarDecisionesIncidentados(lista As IEnumerable(Of EnviosAgencia), decisiones As List(Of EnvioDevueltoModel))
        If decisiones Is Nothing Then
            _decisionesIncidentados = Nothing
            HayDecisionesIncidentados = False
        Else
            _decisionesIncidentados = New Dictionary(Of Integer, EnvioDevueltoModel)
            For Each d As EnvioDevueltoModel In decisiones.Where(Function(x) x IsNot Nothing)
                _decisionesIncidentados(d.Numero) = d
            Next
            HayDecisionesIncidentados = True
        End If
        If lista Is Nothing Then
            Return
        End If
        For Each envio As EnviosAgencia In lista.Where(Function(e) e IsNot Nothing)
            Dim decision As EnvioDevueltoModel = Nothing
            If _decisionesIncidentados IsNot Nothing Then
                Dim unused = _decisionesIncidentados.TryGetValue(envio.Numero, decision)
            End If
            envio.TextoAlLlegar = decision?.TextoIncidentadoAlLlegar
            envio.DetalleAlLlegar = decision?.DetalleAlLlegar
            envio.MarcadoVuelve = decision IsNot Nothing AndAlso decision.Vuelve
        Next
    End Sub

    Private Async Sub OnVuelveIncidentado()
        Await MarcarOQuitarVuelveIncidentado()
    End Sub

    Private Async Sub OnReenviarIncidentado()
        Await ReenviarIncidentadoSeleccionado()
    End Sub

    Private Async Sub OnAbonarIncidentado()
        Await AbonarIncidentadoSeleccionado()
    End Sub

    ''' <summary>«Solicitada devolución a origen» (POST …/Vuelve) o «Quitar la devolución solicitada» (DELETE): enseña el Mensaje de la API y refresca la lista.</summary>
    Friend Async Function MarcarOQuitarVuelveIncidentado() As Task
        Dim incidentado As EnvioDevueltoModel = IncidentadoSeleccionado
        If incidentado Is Nothing Then
            Return
        End If
        Dim numero As Integer = incidentado.Numero
        Dim quitar As Boolean = incidentado.Vuelve
        Dim titulo As String = If(quitar, TEXTO_QUITAR_VUELVE, TEXTO_MARCAR_VUELVE)
        Dim respuesta As EnvioVuelveModel = Nothing
        Dim excepcion As Exception = Nothing
        Try
            EstaOcupado = True
            respuesta = If(quitar, Await _servicio.QuitarVuelveEnvio(numero), Await _servicio.MarcarVuelveEnvio(numero))
        Catch ex As Exception
            excepcion = ex
        Finally
            EstaOcupado = False
        End Try
        If excepcion IsNot Nothing Then
            ' 403/404/409/503: el Message de la API tal cual
            _dialogService.ShowError(excepcion.Message)
            If TypeOf excepcion IsNot ApiRepartoException Then
                Await RegistrarErrorAgenciaEnElmah(excepcion, "AgenciasViewModel.MarcarOQuitarVuelveIncidentado")
            End If
            Return
        End If
        _dialogService.ShowNotification(titulo, If(String.IsNullOrWhiteSpace(respuesta?.Mensaje),
            If(quitar, $"Quitada la devolución solicitada del envío {numero}.", $"Envío {numero} marcado: solicitada la devolución a origen."), respuesta.Mensaje))
        Await CargarIncidentados(numero)
    End Function

    ''' <summary>«El cliente lo sigue queriendo: volver a enviar…» sobre un incidentado (el mismo paso que en Devueltos).</summary>
    Friend Async Function ReenviarIncidentadoSeleccionado() As Task
        Dim incidentado As EnvioDevueltoModel = IncidentadoSeleccionado
        Dim resultado As ResultadoDecisionDevuelto = Await DecisorDevueltos("AgenciasViewModel.ReenviarIncidentadoSeleccionado").Reenviar(incidentado)
        If resultado = ResultadoDecisionDevuelto.Decidido Then
            Await CargarIncidentados(incidentado.Numero)
        End If
    End Function

    ''' <summary>«No lo quiere: abonar» sobre un incidentado (el mismo paso que en Devueltos).</summary>
    Friend Async Function AbonarIncidentadoSeleccionado() As Task
        Dim incidentado As EnvioDevueltoModel = IncidentadoSeleccionado
        Dim resultado As ResultadoDecisionDevuelto = Await DecisorDevueltos("AgenciasViewModel.AbonarIncidentadoSeleccionado").Abonar(incidentado)
        If resultado = ResultadoDecisionDevuelto.Decidido Then
            Await CargarIncidentados(incidentado.Numero)
        End If
    End Function

    ' ===== NestoAPI#841: día sin reparto propio (la furgoneta no sale) =====

    Private _hoySinRepartoPropio As Boolean

    ''' <summary>
    ''' NestoAPI#841: lee una vez (al abrir la ventana, sin temporizadores) si hoy es un día «Sin reparto propio (furgoneta)»
    ''' de Festivos. Si no se puede leer, no se avisa (no debe estorbar a la agencia).
    ''' </summary>
    Friend Async Function ComprobarRepartoPropioAsync() As Task
        If _servicioFestivos Is Nothing Then
            Return
        End If
        Try
            _hoySinRepartoPropio = Await _servicioFestivos.EsDiaSinRepartoPropio(Date.Today)
        Catch ex As Exception
            _hoySinRepartoPropio = False
        End Try
        NotificarAvisoRepartoPropio()
    End Function

    Private Sub NotificarAvisoRepartoPropio()
        OnPropertyChanged(NameOf(AvisoRepartoPropio))
        OnPropertyChanged(NameOf(HayAvisoRepartoPropio))
    End Sub

    ''' <summary>NestoAPI#841: el aviso amarillo, solo con la agencia «Reparto propio» elegida y si hoy no sale la furgoneta.</summary>
    Public ReadOnly Property AvisoRepartoPropio As String
        Get
            If _hoySinRepartoPropio AndAlso agenciaSeleccionada IsNot Nothing AndAlso
                agenciaSeleccionada.Numero = Constantes.Agencias.AGENCIA_REPARTO_PROPIO Then
                Return TiposFestivo.AVISO_HOY_SIN_REPARTO_PROPIO
            End If
            Return Nothing
        End Get
    End Property

    Public ReadOnly Property HayAvisoRepartoPropio As Boolean
        Get
            Return Not String.IsNullOrEmpty(AvisoRepartoPropio)
        End Get
    End Property

    ' ===== Nesto#571 (NestoAPI#739): prueba de entrega del reparto propio =====

    Friend Shared Function EsRepartoPropio(envio As EnviosAgencia) As Boolean
        Return envio IsNot Nothing AndAlso envio.Agencia = Constantes.Agencias.AGENCIA_REPARTO_PROPIO
    End Function

    ' ===== Novedades 1162 (Alfredo, 10/11/26, pedido 930294): anular un envío del reparto propio ya tramitado =====
    ' En el reparto propio imprimir la etiqueta ya la tramita: si sale mal (p. ej. con un reembolso que no tocaba) no había forma
    ' de corregirla. La API (POST …/Anular) lo devuelve a etiqueta pendiente si aún no ha empezado a repartirse; si no, dice por qué.

    Friend Const TITULO_ANULAR_REPARTO_PROPIO As String = "Anular envío"

    ''' <summary>Solo un envío del reparto propio Tramitado y con su etiqueta (RP{envío}). Lo demás lo decide la API.</summary>
    Friend Shared Function PuedeAnularEnvioRepartoPropio(envio As EnviosAgencia) As Boolean
        Return EsRepartoPropio(envio) AndAlso envio.Estado = Constantes.Agencias.ESTADO_TRAMITADO_ENVIO AndAlso
            Not String.IsNullOrWhiteSpace(envio.CodigoBarras)
    End Function

    Public Property AnularEnvioRepartoPropioCommand As RelayCommand
    Private Function CanAnularEnvioRepartoPropio() As Boolean
        Return Not EstaOcupado AndAlso PuedeAnularEnvioRepartoPropio(envioActual)
    End Function
    Private Async Sub OnAnularEnvioRepartoPropio()
        Await AnularEnvioRepartoPropioSeleccionado()
    End Sub

    ''' <summary>Novedades 1162: Friend para probar el flujo (confirmación, llamada, quitar de Tramitados) sin UI.</summary>
    Friend Async Function AnularEnvioRepartoPropioSeleccionado() As Task
        Dim envio As EnviosAgencia = envioActual
        If Not PuedeAnularEnvioRepartoPropio(envio) Then
            Return
        End If
        Dim mensaje As String = $"¿Anular el envío {envio.Numero}" & If(envio.Pedido.HasValue, $" del pedido {envio.Pedido}", String.Empty) & "?" &
            vbCrLf & vbCrLf & "El envío volverá a etiqueta pendiente; corríjalo en Pendientes y vuelva a imprimirlo."
        If Not _dialogService.ShowConfirmationAnswer(TITULO_ANULAR_REPARTO_PROPIO, mensaje) Then
            Return
        End If

        Try
            EstaOcupado = True
            Await _servicio.AnularEnvioRemoto(envio.Numero)
        Catch ex As Exception
            ' El motivo de la API tal cual (409: ya cargado en la furgoneta, entregado…)
            _dialogService.ShowError(ex.Message)
            Return
        Finally
            EstaOcupado = False
        End Try

        Dim unused = listaEnviosTramitados?.Remove(envio)
        Dim unused2 = listaEnviosPedido?.Remove(envio)
        If envioActual Is envio Then
            envioActual = listaEnviosTramitados?.FirstOrDefault()
        End If
        OnPropertyChanged(NameOf(sePuedeModificarReembolso))
        ' Si ya se han cargado los pendientes, que aparezca allí sin cambiar de pestaña
        If listaPendientes IsNot Nothing Then
            Try
                RecargarPendientes()
            Catch ex As Exception
                ' Ya está anulado: la lista se recarga al volver a la pestaña
            End Try
        End If
        _dialogService.ShowNotification(TITULO_ANULAR_REPARTO_PROPIO,
            $"El envío {envio.Numero} ha vuelto a Pendientes: corríjalo allí y vuelva a imprimir la etiqueta.")
    End Function

    Public Property VerPruebaEntregaCommand As RelayCommand
    ''' <summary>
    ''' Desde el 10/11/26, cualquier envío entregado: la API sabe qué agencias dan prueba de entrega y, si no la da, lo dice
    ''' (Nesto no sabe de agencias).
    ''' </summary>
    Private Function CanVerPruebaEntrega() As Boolean
        Return envioActual IsNot Nothing AndAlso envioActual.Estado = Constantes.Agencias.ESTADO_ENTREGADO_ENVIO
    End Function
    Private Async Sub OnVerPruebaEntrega()
        Await VerPruebaEntregaSeleccionada()
    End Sub

    ''' <summary>
    ''' Nesto#571: quién recibió, DNI, cuándo y el documento (firma, albarán firmado o justificante en PDF) de cualquier agencia
    ''' que la dé; en el reparto propio, además, cómo se cobró el reembolso y quién lo registró. El mismo paso que el detalle del
    ''' pedido (<see cref="ControlesUsuario.Services.MostradorPruebaEntrega"/>). Friend para probarlo sin UI.
    ''' </summary>
    Friend Async Function VerPruebaEntregaSeleccionada() As Task
        Dim envio As EnviosAgencia = envioActual
        If envio Is Nothing Then
            Return
        End If
        Dim mostrador As New ControlesUsuario.Services.MostradorPruebaEntrega(
            Function(numero) _servicio.LeerPruebaEntrega(numero), _dialogService,
            Sub(ex)
                Dim unused = RegistrarErrorAgenciaEnElmah(ex, "AgenciasViewModel.VerPruebaEntrega")
            End Sub,
            Sub(ocupado) EstaOcupado = ocupado)
        Await mostrador.Mostrar(envio.Numero, If(envio.Pedido.HasValue, envio.Pedido.Value.ToString(), String.Empty))
    End Function
#End Region

#Region "Funciones de Ayuda"

    Private Async Sub InicializarAsync()
        Try
            Await CargarAgenciasEnCuarentenaAsync().ConfigureAwait(True)
        Catch ex As Exception
            ' Manejo de errores: registra o muestra un mensaje si procede
            Console.WriteLine($"Error al cargar agencias en cuarentena: {ex.Message}")
        End Try
    End Sub

    ''' <summary>
    ''' NestoAPI#828: la casilla «Facturar al imprimir etiqueta» se marca sola según ParametrosUsuario FacturarAlImprimirEtiqueta
    ''' (del usuario o de «(defecto)»), con la misma regla que F8 en Ariadna. Se puede desmarcar. Si no se puede leer, se queda como está.
    ''' </summary>
    Private Async Function LeerFacturarAlImprimirEtiquetaAsync() As Task
        Try
            Dim valor As String = Await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.FacturarAlImprimirEtiqueta)
            FacturarAlImprimirEtiqueta = EsFacturarAlImprimirEtiqueta(valor)
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"NestoAPI#828: no se ha podido leer {Parametros.Claves.FacturarAlImprimirEtiqueta}: {ex.Message}")
        End Try
    End Function

    ''' <summary>NestoAPI#828: «1», «true», «sí» o «si» (como ServicioEtiquetaPacking.FacturarAlImprimir de la API). Sin valor, no.</summary>
    Friend Shared Function EsFacturarAlImprimirEtiqueta(valor As String) As Boolean
        Dim limpio As String = If(valor, String.Empty).Trim()
        Return limpio = "1" OrElse String.Equals(limpio, "true", StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(limpio, "sí", StringComparison.OrdinalIgnoreCase) OrElse String.Equals(limpio, "si", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Async Function CargarAgenciasEnCuarentenaAsync() As Task
        Dim valorParametro As String = Await _configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.AgenciasEnCuarentena)

        If Not String.IsNullOrWhiteSpace(valorParametro) Then
            AgenciasEnCuarentena = valorParametro _
                .Split(","c) _
                .Select(Function(a) a.Trim()) _
                .Where(Function(a) Not String.IsNullOrEmpty(a)) _
                .ToList()
        Else
            ' Valor por defecto si no hay configuración
            AgenciasEnCuarentena = New List(Of String)
        End If
    End Function

    Public Function correoUnico() As String
        Return If(Not pedidoSeleccionado.Clientes.PersonasContactoCliente.Any,
            String.Empty,
            correoUnico(pedidoSeleccionado.Clientes.PersonasContactoCliente.ToList))
    End Function

    Public Function correoUnico(listaPersonas As List(Of PersonasContactoCliente)) As String
        Dim correo As New CorreoCliente(listaPersonas)
        Return correo.CorreoAgencia
    End Function

    ' Nesto#340 (A3): misma eleccion de correo para las personas de contacto que ya no vienen de
    ' EF. El criterio sigue viviendo solo en CorreoCliente.
    Public Function correoUnico(listaPersonas As List(Of PersonaContactoAgenciaModel)) As String
        Dim correo As New CorreoCliente(
            listaPersonas.Select(Function(p) New PersonaContactoCorreo(p.Cargo, p.CorreoElectrónico)))
        Return correo.CorreoAgencia
    End Function
    'Public Function importeReembolso(pedidoSeleccionado As CabPedidoVta) As Decimal

    '    ' Miramos la deuda que tenga en su extracto. 
    '    ' Esa deuda la tiene que pagar independientemente de la forma de pago
    '    Dim importeDeuda As Double = 0 'calcularDeuda()

    '    ' Miramos los casos en los que no hay contra reembolso
    '    If IsNothing(pedidoSeleccionado) Then
    '        Return importeDeuda
    '    End If
    '    If pedidoSeleccionado.CCC IsNot Nothing Then
    '        Return importeDeuda
    '    End If
    '    If pedidoSeleccionado.Periodo_Facturacion = "FDM" Then
    '        Return importeDeuda
    '    End If
    '    If (pedidoSeleccionado.Forma_Pago = "CNF" Or
    '        pedidoSeleccionado.Forma_Pago = "TRN" Or
    '        pedidoSeleccionado.Forma_Pago = "CHC" Or
    '        pedidoSeleccionado.Forma_Pago = "TAR") Then
    '        Return importeDeuda
    '    End If
    '    If pedidoSeleccionado.NotaEntrega Then
    '        Return importeDeuda
    '    End If
    '    If Not IsNothing(pedidoSeleccionado.PlazosPago) AndAlso pedidoSeleccionado.PlazosPago.Trim = "PRE" Then
    '        Return importeDeuda
    '    End If

    '    If pedidoSeleccionado.MantenerJunto Then
    '        Dim lineasSinFacturar As List(Of LinPedidoVta)
    '        lineasSinFacturar = _servicio.CargarLineasPedidoPendientes(pedidoSeleccionado.Número)
    '        If lineasSinFacturar.Any Then
    '            Return importeDeuda
    '        End If
    '    End If

    '    ' Para el resto de los casos ponemos el importe correcto
    '    Dim lineas As List(Of LinPedidoVta)
    '    lineas = _servicio.CargarLineasPedidoSinPicking(pedidoSeleccionado.Número)
    '    If IsNothing(lineas) OrElse Not lineas.Any Then
    '        Return importeDeuda
    '    End If

    '    Dim importeFinal As Double = Math.Round(
    '        (Aggregate l In lineas
    '        Select l.Total Into Sum()) _
    '        + importeDeuda, 2, MidpointRounding.AwayFromZero)

    '    ' Evitamos los reembolsos negativos
    '    If importeFinal < 0 Then
    '        importeFinal = 0
    '    End If


    '    Return importeFinal

    'End Function

    ''' <summary>
    ''' Nesto#412 (y 05/10/26, Alfredo): la agencia con la que se opera un envío es la DEL ENVÍO, no la de la
    ''' ventana. La de la ventana puede ser otra: el comparador la corrige de forma asíncrona (y mientras un
    ''' diálogo modal bombea el dispatcher) y una etiqueta pendiente de la tienda online o de Amazon nace con
    ''' ASM. Mezclarlas mandaba a la API a tramitar como CTT un envío de ASM («La agencia 1 no tiene gestión
    ''' remota en el servidor»). Único punto donde se decide: grabar, imprimir y anular lo usan.
    ''' Sin agencia en el envío (o si no tiene clase en Nesto), la de la ventana.
    ''' </summary>
    Friend Function AgenciaEfectivaDelEnvio(envio As EnviosAgencia) As (Transporte As AgenciasTransporte, Agencia As IAgencia)
        Return AgenciaEfectiva(If(envio Is Nothing, 0, CInt(envio.Agencia)))
    End Function

    Friend Function AgenciaEfectiva(numeroAgencia As Integer) As (Transporte As AgenciasTransporte, Agencia As IAgencia)
        If numeroAgencia > 0 AndAlso
           (agenciaSeleccionada Is Nothing OrElse numeroAgencia <> agenciaSeleccionada.Numero) Then
            Dim agenciaDelEnvio As AgenciasTransporte = listaAgencias?.FirstOrDefault(Function(a) a.Numero = numeroAgencia)
            Dim construir As Func(Of IAgencia) = Nothing
            If agenciaDelEnvio IsNot Nothing AndAlso factory.TryGetValue(If(agenciaDelEnvio.Nombre, "").Trim(), construir) Then
                Return (agenciaDelEnvio, construir.Invoke())
            End If
        End If
        Return (agenciaSeleccionada, agenciaEspecifica)
    End Function

    ''' <summary>
    ''' Nesto#539: si <paramref name="envio"/> es una ampliación (envío ya grabado) de una agencia gestionada por
    ''' la API (CTT, Innovatrans) que ya está registrada en la agencia (tiene albarán), devuelve el aviso para el
    ''' usuario; si la ampliación se permite, Nothing. Mismo criterio que la API en
    ''' POST api/EnviosAgencias/DesdePedido (AmpliacionRegistrada). El resto de agencias, como siempre.
    ''' </summary>
    Public Shared Function MensajeAmpliacionRegistrada(envio As EnviosAgencia, agencia As IAgencia) As String
        Dim agenciaApi = TryCast(agencia, AgenciaGestionadaPorApi)
        If envio Is Nothing OrElse IsNothing(envio.Pedido) OrElse agenciaApi Is Nothing OrElse
           String.IsNullOrWhiteSpace(envio.CodigoBarras) Then
            Return Nothing
        End If
        Return $"El envío {envio.Numero} ya está registrado en {agenciaApi.NombreAgencia} (albarán {envio.CodigoBarras.Trim()}): " +
            "para cambiar los bultos, anúlelo y vuelva a insertarlo."
    End Function

    Public Sub InsertarRegistro(Optional ByVal conEtiquetaRecogida As Boolean = False, Optional ByVal importeGasto As Decimal = -1D)
        Dim envioPendiente As EnviosAgencia = buscarEnvioPendiente(pedidoSeleccionado)
        Dim estabaPendiente As Boolean = Not IsNothing(envioPendiente)
        If Not estabaPendiente Then
            envioActual = buscarPedidoAmpliacion(pedidoSeleccionado)
        Else
            envioActual = envioPendiente
        End If

        ' Nesto#412 (caso real: envío 246998, 17/07/26): la agencia EFECTIVA de la inserción se
        ' resuelve UNA sola vez aquí y se usa para TODO el método. Antes se mezclaban dos fuentes:
        ' la Agencia del envío heredado (pendiente/ampliación) y la agencia de la VENTANA
        ' (agenciaSeleccionada/agenciaEspecifica), que puede ser otra (el default local del
        ' comparador es ASM hasta que el servidor corrige, y los correctores async pueden cambiar
        ' la selección mientras un diálogo modal bombea el dispatcher). Resultado real: envío
        ' Innovatrans con código de barras y plaza de ASM -> al imprimir, el servidor intentaba
        ' "reimprimir" un albarán que DataTrans no conoce y la etiqueta no salía.
        Dim efectiva = AgenciaEfectivaDelEnvio(envioActual)
        Dim agenciaTransporteInsercion As AgenciasTransporte = efectiva.Transporte
        Dim agenciaInsercion As IAgencia = efectiva.Agencia

        ' Nesto#539: ampliar un envío de CTT o Innovatrans que YA está registrado en la agencia no se
        ' permite (mismo criterio que la API, AmpliacionRegistrada): la agencia se quedaba con los bultos
        ' de antes, se borraba el albarán y al imprimir se registraba otra expedición. Antes de tocar nada.
        If Not estabaPendiente Then
            Dim motivo As String = MensajeAmpliacionRegistrada(envioActual, agenciaInsercion)
            If motivo IsNot Nothing Then
                Throw New Exception(motivo)
            End If
        End If

        If estabaPendiente OrElse String.IsNullOrEmpty(envioActual?.Nemonico) Then
            ' NestoAPI#258 slice (b.2): el país se pasa como parámetro (antes ASM leía
            ' paisActual del VM por dentro; mismo valor, ahora explícito en el call site).
            agenciaInsercion.calcularPlaza(codPostalEnvio, If(paisActual?.Id, 0), envioActual.Nemonico, envioActual.NombrePlaza, envioActual.TelefonoPlaza, envioActual.EmailPlaza)
        End If

        Dim textoConfirmar As String
        Dim esAmpliacion As Boolean = Not IsNothing(envioActual.Pedido) 'AndAlso envioActual.Pedido <> pedidoSeleccionado.Número
        If esAmpliacion And Not estabaPendiente Then
            If envioActual.Bultos = bultos Then
                textoConfirmar = "Si el nº total de bultos sigue siendo " + envioActual.Bultos.ToString
                imprimirEtiqueta = False
            Else
                textoConfirmar = "Si el nº total de bultos pasa de " + envioActual.Bultos.ToString + " a " + bultos.ToString
                imprimirEtiqueta = True
            End If

            Dim mensajeMostrar As String = String.Format("Este pedido es una ampliación del pedido {0}. " +
                    "{1} puede actualizar los datos." + vbCrLf +
                    "En caso contrario, pulse Cancelar, modifique el nº de bultos y vuelva a intentarlo." + vbCrLf + vbCrLf +
                    "¿Desea actualizar los datos?", envioActual.Pedido.ToString, textoConfirmar)
            Dim continuar As Boolean
            _dialogService.ShowConfirmation("Ampliación", mensajeMostrar, Sub(r)
                                                                              continuar = r.Result = ResultadoBoton.OK
                                                                          End Sub)
            If Not continuar Then
                Throw New Exception("Cancelado por el usuario")
                Return
            End If


        Else
            imprimirEtiqueta = True
        End If

        Dim hayAlgunaLineaConPicking As Boolean = _servicio.HayAlgunaLineaConPicking(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
        If Not hayAlgunaLineaConPicking Then
            Dim continuar As Boolean
            _dialogService.ShowConfirmation("Pedido Sin Picking", "Este pedido no tiene ninguna línea con picking. ¿Desea insertar el pedido de todos modos?", Sub(r)
                                                                                                                                                                   continuar = r.Result = ResultadoBoton.OK
                                                                                                                                                               End Sub)
            If Not continuar Then
                Throw New Exception("Cancelado por el usuario")
                Return
            End If
        End If

        ' Carlos 16/09/15: hacemos que se pueda cobrar en efectivo por la agencia
        'If reembolso > 0 AndAlso IsNothing(pedidoSeleccionado.IVA) AndAlso agenciaSeleccionada.Empresa <> Constantes.Empresas.EMPRESA_ESPEJO Then
        '    agenciaSeleccionada = servicio.CargarAgenciaPorNombreYCuentaReembolsos(Constantes.Empresas.EMPRESA_ESPEJO, agenciaSeleccionada.CuentaReembolsos, agenciaSeleccionada.Nombre)
        'End If

        ' Carlos 08/02/20: la transacción valía para hacer el dispose si no cogía código de barras.
        ' Nesto#340 (Agencias, slice A2): Insertar/Modificar/Borrar van por la API y ya no hay
        ' transacción local que revertir. Se sustituye por COMPENSACIÓN explícita: si algo falla,
        ' el envío recién insertado se borra, y el preexistente (pendiente/ampliación) se restaura
        ' con la foto tomada aquí (los campos de plaza recalculados antes de este punto se
        ' incluyen en la foto; son metadatos recalculables e inocuos).
        Dim success As Boolean = False
        Dim retornoDelPendiente As Byte = 0
        Dim fotoEnvioPreexistente As String = If(esAmpliacion,
            JsonConvert.SerializeObject(envioActual, _jsonFotoEnvio), Nothing)
        Try
                If estabaPendiente Then
                    envioActual.Estado = Constantes.Agencias.ESTADO_INICIAL_ENVIO
                    envioActual.Bultos = bultos
                    retornoDelPendiente = envioActual.Retorno
                    AplicarServicioYRetornoAlPendiente(envioActual, agenciaInsercion, If(agenciaTransporteInsercion?.Numero, 0))
                    ' Ya no es pendiente: lo que manda a partir de ahora es lo de la pantalla.
                    _envioPendienteDelPedido = Nothing
                    ' #252: la etiqueta pendiente se creó con Peso=0; al imprimir el operario indica el
                    ' peso real, que hay que persistir (antes se quedaba a 0 en la rama pendiente). El
                    ' peso es necesario para el coste/comparador y para la tramitación con la agencia.
                    envioActual.Peso = Peso
                    ' NestoAPI#238: la rama pendiente (tienda online, etiqueta pendiente) no rellenaba
                    ' ImporteGasto. Lo ponemos con el coste real si lo tenemos; si no, se deja como estaba.
                    If importeGasto > 0D Then
                        envioActual.ImporteGasto = importeGasto
                    End If
                Else
                    With envioActual
                        .Empresa = agenciaTransporteInsercion.Empresa
                        .Agencia = agenciaTransporteInsercion.Numero
                        .Cliente = pedidoSeleccionado.Nº_Cliente
                        .Contacto = pedidoSeleccionado.Contacto
                        .Pedido = pedidoSeleccionado.Número
                        .Fecha = fechaEnvio
                        .FechaEntrega = fechaEnvio.AddDays(1) 'Se entrega al día siguiente
                        .Servicio = servicioActual.ServicioId
                        .Horario = horarioActual.id
                        .Bultos = bultos
                        .Retorno = retornoActual.id
                        .Nombre = nombreEnvio?.Replace("""", String.Empty)
                        .Direccion = direccionEnvio?.Replace("""", String.Empty)
                        .CodPostal = codPostalEnvio
                        .Poblacion = poblacionEnvio
                        .Provincia = provinciaEnvio
                        .Pais = paisActual.Id
                        .Telefono = telefonoEnvio
                        .Movil = movilEnvio
                        .Email = correoEnvio
                        .Observaciones = Left(observacionesEnvio?.Replace("""", String.Empty), 80)
                        .Atencion = attEnvio
                        .Reembolso = IIf(pedidoSeleccionado.Número = envioActual.Pedido, reembolso, envioActual.Reembolso + reembolso) ' por si es ampliación
                        '.CodigoBarras = calcularCodigoBarras()
                        .Vendedor = If(pedidoSeleccionado.Vendedor.Trim <> "", pedidoSeleccionado.Vendedor, "NV")
                        .Peso = Peso
                        ' NestoAPI#238: coste de la agencia REALMENTE usada (importeGasto). Si no se pudo
                        ' calcular (servidor caído / sin tarifa portada), se mantiene el comportamiento
                        ' anterior (CosteEnvio, el coste de la más barata del comparador).
                        .ImporteGasto = If(importeGasto >= 0D, importeGasto, CosteEnvio)
                    End With
                End If
                agenciaInsercion.calcularPlaza(codPostalEnvio, If(paisActual?.Id, 0), envioActual.Nemonico, envioActual.NombrePlaza, envioActual.TelefonoPlaza, envioActual.EmailPlaza)
                If Not String.IsNullOrEmpty(envioActual.TelefonoPlaza) AndAlso envioActual.TelefonoPlaza.Length > 27 Then
                    envioActual.TelefonoPlaza = Left(envioActual.TelefonoPlaza, 27)
                End If



                If Not esAmpliacion Then
                    Dim unused2 = _servicio.Insertar(envioActual)
                    listaEnvios.Add(envioActual)
                    listaEnviosPedido.Add(envioActual)
                End If

                ' Nesto#539: las agencias de plataforma devuelven "" (el albarán lo asigna la agencia al
                ' registrar); con eso nunca se pisa un albarán que ya tenga el envío.
                Dim codigoBarrasCalculado As String = agenciaInsercion.calcularCodigoBarras(envioActual, agenciaTransporteInsercion)
                If Not String.IsNullOrEmpty(codigoBarrasCalculado) OrElse String.IsNullOrWhiteSpace(envioActual.CodigoBarras) Then
                    envioActual.CodigoBarras = codigoBarrasCalculado
                End If
                Dim avisosModificar As IReadOnlyList(Of String)
                ' Sugerencia 906: solo se quita el retorno si el usuario lo ha quitado a mano (AplicarServicioYRetornoAlPendiente).
                Dim quitarRetorno As Boolean = estabaPendiente AndAlso retornoDelPendiente > 0 AndAlso envioActual.Retorno = 0
                Try
                    avisosModificar = If(quitarRetorno, _servicio.ModificarQuitandoRetorno(envioActual), _servicio.Modificar(envioActual))
                Catch ex As EsperandoCajaException
                    ' NestoAPI#870: el pendiente es un reenvío cuya caja no ha vuelto (la API no ha guardado nada). Sí = repetir forzando.
                    If Not ConfirmarYaEstaAqui(ex, "imprimir", "imprimirá la etiqueta") Then
                        Throw
                    End If
                    avisosModificar = _servicio.ModificarYaEstaAqui(envioActual, quitarRetorno)
                End Try
                ' Nesto#603 / NestoAPI#785: el servicio ya ha dejado en envioActual el Reembolso con el que ha quedado (la etiqueta
                ' GLS local lo lee de ahí); los avisos (p. ej. «se ha recalculado a 134,16 €») se enseñan sin parar la impresión.
                MostrarAvisosModificar(avisosModificar)

                If conEtiquetaRecogida Then
                    ' Realmente no hacemos nada más que aumentar en 1 el contador de Id
                    Dim envioEtiquetaRetorno As New EnviosAgencia With {
                        .Empresa = envioActual.Empresa,
                        .Agencia = envioActual.Agencia,
                        .Cliente = envioActual.Cliente,
                        .Contacto = envioActual.Contacto,
                        .Pedido = envioActual.Pedido,
                        .Fecha = envioActual.Fecha,
                        .FechaEntrega = envioActual.FechaEntrega,
                        .Servicio = agenciaInsercion.ServicioAuxiliar,
                        .Horario = envioActual.Horario,
                        .Bultos = 1,
                        .Retorno = envioActual.Retorno,
                        .Nombre = envioActual.Nombre?.Replace("""", String.Empty),
                        .Direccion = envioActual.Direccion?.Replace("""", String.Empty),
                        .CodPostal = envioActual.CodPostal,
                        .Poblacion = envioActual.Poblacion,
                        .Provincia = envioActual.Provincia,
                        .Pais = envioActual.Pais,
                        .Telefono = envioActual.Telefono,
                        .Movil = envioActual.Movil,
                        .Email = envioActual.Email,
                        .Observaciones = envioActual.Observaciones?.Replace("""", String.Empty),
                        .Atencion = envioActual.Atencion,
                        .Reembolso = 0,
                        .Vendedor = envioActual.Vendedor
                    }
                    Dim unused1 = _servicio.Insertar(envioEtiquetaRetorno)
                    ' El insert+delete solo consume un número del contador: si el DELETE falla, la
                    ' tramitación del envío principal NO se aborta (llegaría al Catch general, que
                    ' COMPENSARÍA el envío bueno); se registra para limpiar la fila a mano.
                    Try
                        _servicio.Borrar(envioEtiquetaRetorno.Numero)
                    Catch ex As Exception
                        RegistrarIncidenciaAgencia(
                            $"No se pudo borrar la etiqueta de retorno {envioEtiquetaRetorno.Numero} (solo consume contador): {ex.Message}",
                            "InsertarRegistro/etiquetaRetorno")
                    End Try
                End If

                If Not IsNothing(envioActual.CodigoBarras) Then
                    success = True
                Else
                    CompensarInsercionFallida(esAmpliacion, fotoEnvioPreexistente)
                    success = False
                End If

            Catch ex As ReembolsoCeroContraReembolsoException
                ' Nesto#603 / NestoAPI#785: contra reembolso, a 0 € y con la factura pendiente de cobro la API no la registra (no ha
                ' guardado nada). Se deja como estaba (pendiente, también en la pantalla) para que le pongan el reembolso, se enseña
                ' solo el texto de la API y no se imprime: EnvioNoTramitadoException = «ya se ha dicho por qué».
                CompensarInsercionFallida(esAmpliacion, fotoEnvioPreexistente)
                imprimirEtiqueta = False
                _dialogService.ShowError(ex.Message)
                Throw New EnvioNoTramitadoException(ex.Message)
            Catch ex As EsperandoCajaException
                ' NestoAPI#870: la caja no está aquí (se ha contestado que no): sigue en Pendientes, no se imprime y no se repite el
                ' mensaje (ya se ha enseñado en la pregunta).
                CompensarInsercionFallida(esAmpliacion, fotoEnvioPreexistente)
                imprimirEtiqueta = False
                Throw New EnvioNoTramitadoException(ex.Message)
            Catch ex As EnvioRepartoPropioRepetidoException
                ' NestoAPI#847: la API no ha creado nada (el pedido ya tiene su envío del reparto propio). Quien imprime ofrece
                ' reimprimir ese (ImprimirEInsertar); «Insertar» enseña el mensaje.
                CompensarInsercionFallida(esAmpliacion, fotoEnvioPreexistente)
                imprimirEtiqueta = False
                Throw
            Catch ex As Exception
                CompensarInsercionFallida(esAmpliacion, fotoEnvioPreexistente)
                _dialogService.ShowError("Se ha producido un error y no se han grabado los datos: " + vbCr + If(ex.InnerException?.Message, ex.Message))
            End Try

            If Not success Then
                _dialogService.ShowError("Se ha producido un error y no se ha creado la etiqueta correctamente")
            End If

        ' Tramitar primero (agencias clásicas): el CodigoBarras ya está, así que notificamos al cliente
        ' aquí (este punto cubre tanto "Insertar Envío" como "Insertar e Imprimir"). En las de "imprimir
        ' primero" (Innovatrans) el código lo asigna la agencia al tramitar, así que el correo se manda
        ' desde ImprimirEtiquetaPedido (tras InsertarYEtiquetar), no aquí.
        If success AndAlso Not esAmpliacion AndAlso
           agenciaInsercion.FlujoTramitacion <> TipoFlujoTramitacion.RegistrarAlImprimir Then
            NotificarEntregaAgencia(envioActual)
        End If
    End Sub

    ''' <summary>Nesto#603 / NestoAPI#785: los avisos del PUT (reembolso recalculado o respetado), como notificación que no bloquea.</summary>
    Private Sub MostrarAvisosModificar(avisos As IReadOnlyList(Of String))
        If avisos Is Nothing OrElse avisos.Count = 0 Then
            Return
        End If
        _dialogService.ShowNotification("Reembolso de la etiqueta", String.Join(vbCrLf, avisos))
    End Sub

    ' Nesto#340 (Agencias, slice A2): compensación del antiguo rollback de InsertarRegistro.
    ' Best-effort: si la propia compensación fallara, el error original ya se ha mostrado y el
    ' envío queda a la vista en las listas para arreglarlo a mano.
    Private Shared ReadOnly _jsonFotoEnvio As New JsonSerializerSettings With {
        .ContractResolver = New ContractResolverSinNavegaciones()
    }

    Private Sub CompensarInsercionFallida(esAmpliacion As Boolean, fotoEnvioPreexistente As String)
        Try
            If Not esAmpliacion Then
                ' Envío NUEVO: si llegó a insertarse, se borra y se quita de las listas (antes el
                ' rollback dejaba además un fantasma en las listas; esto lo mejora).
                If envioActual IsNot Nothing AndAlso envioActual.Numero <> 0 Then
                    _servicio.Borrar(envioActual.Numero)
                    Dim unused1 = listaEnvios.Remove(envioActual)
                    Dim unused = listaEnviosPedido.Remove(envioActual)
                End If
            ElseIf Not String.IsNullOrEmpty(fotoEnvioPreexistente) Then
                ' Pendiente/ampliación: se restaura la foto previa en la BD.
                Dim restaurado = JsonConvert.DeserializeObject(Of EnviosAgencia)(fotoEnvioPreexistente)
                _servicio.Modificar(restaurado)
                envioActual.RowVersion = restaurado.RowVersion
                ' Sugerencia 906: si era un pendiente, vuelve a serlo también en la pantalla. Si no, al reintentar
                ' (tras pasar la pantalla por otra agencia) ya no se recuperaba su retorno y se imprimía sin él.
                If restaurado.Estado < Constantes.Agencias.ESTADO_INICIAL_ENVIO Then
                    _envioPendienteDelPedido = restaurado
                End If
            End If
        Catch
        End Try
    End Sub

    ' Manda al cliente el correo "Pedido entregado a la agencia" (su cuerpo incluye el enlace de
    ' seguimiento, que el servidor monta con el CodigoBarras). Único sitio con las guardas comunes:
    ' solo si el envío ya tiene código y el pedido no es todo de tienda online. Fire-and-forget.
    ' Lo invocan los dos flujos: las clásicas desde InsertarRegistro, Innovatrans desde
    ' ImprimirEtiquetaPedido (tras tramitar), cada uno cuando el código ya está disponible.
    Private Sub NotificarEntregaAgencia(envio As EnviosAgencia)
        If String.IsNullOrWhiteSpace(envio.CodigoBarras) Then
            Return
        End If
        If _servicio.EsTodoElPedidoOnline(envio.Empresa, envio.Pedido) Then
            Return
        End If
        Dim unused = _servicio.EnviarCorreoEntregaAgencia(EnvioAgenciaWrapper.EnvioAgenciaAWrapper(envio))
    End Sub

    Private Function buscarEnvioPendiente(pedidoSeleccionado As PedidoAgenciaModel) As EnviosAgencia
        Dim envio As EnviosAgencia = _servicio.CargarEnvio(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número)
        Return envio
    End Function

    Private Function ConfigurarAgenciaPedido() As AgenciasTransporte
        ' agenciaConfigurar es agenciaSeleccionada. Lo pongo por si se busca agenciaSeleccionada.
        If IsNothing(pedidoSeleccionado) OrElse IsNothing(pedidoSeleccionado.Empresa) OrElse IsNothing(listaAgencias) Then
            Return agenciaSeleccionada
        End If

        ' La agencia/tarifa se calcula contra el CP del DESTINO REAL (codPostalEnvio, que el operario
        ' puede cambiar a mano), NO contra el del contacto del pedido. Si el destino aún no está cargado,
        ' se cae al del contacto. Bug corregido: un pedido a Portugal con el contacto en Algete elegía
        ' GLS-provincial (3,43 €) porque se comparaba con el CP del contacto, no con el de entrega.
        ' Nesto#340 (A3, 02/09/26): el CP del contacto ya viene en el pedido de la API
        ' (PedidoAgenciaModel.Clientes, el mismo que usa el resto de la pantalla); antes se releía la
        ' ficha entera por Entity Framework solo para este campo.
        Dim codPostalDestino As String = If(String.IsNullOrWhiteSpace(codPostalEnvio), pedidoSeleccionado.Clientes?.CodPostal, codPostalEnvio)

        ' Selección LOCAL inmediata (default instantáneo, no bloquea la UI).
        Dim parMasEconomico = TarifaMasEconomica(codPostalDestino, Peso, reembolso)
        CosteEnvio = parMasEconomico.Value
        Dim tarifaEconomica As ITarifaAgencia = parMasEconomico.Key

        ' Nesto#340: el comparador del SERVIDOR es la fuente autoritativa (conoce los precios reales de
        ' Innovatrans + fuel por agencia; el local no, porque sus tarifas se movieron a NestoAPI). Como
        ' este método es síncrono (lo llaman setters), corregimos la selección de forma asíncrona cuando
        ' el servidor responde. Sin esto, Innovatrans NUNCA se elegiría (tarifa placeholder en el cliente).
        ' NestoAPI#546: en Pendientes la agencia es la del envío pendiente y la respuesta del servidor no
        ' se aplica (ver AjustarAgenciaConServidor): ni se pregunta, para que no quede ninguna respuesta
        ' en vuelo que pueda llegar tarde. No se bloquea el formulario mientras tanto: no hay nada que esperar.
        If PestannaNombre <> Pestannas.PENDIENTES Then
            AjustarAgenciaConServidor(pedidoSeleccionado.Empresa, pedidoSeleccionado.Número, codPostalDestino, Peso, reembolso, PaisIsoActual())
        End If

        ' Nesto#475: las tarifas locales llevan el numero de agencia de la empresa 1 (ASM=1, CEX=8,
        ' Canteras=11, Innovatrans=12). Al teclear un pedido de otra empresa (el espejo, empresa 3:
        ' Aida tecleo el 924696 el 10/09/26) la ventana cambia a esa empresa y su lista de agencias
        ' tiene otros numeros (ASM=5), asi que el Single por empresa+numero tiraba la seleccion.
        ' Se busca por numero; si no esta, por NOMBRE (la misma agencia en la otra empresa); y si
        ' aun asi no hay ninguna (agencia oculta por no tener clase) se deja la que hubiera.
        Dim agenciaPedido = listaAgencias.FirstOrDefault(Function(a) a.Numero = tarifaEconomica.AgenciaId)
        If agenciaPedido Is Nothing Then
            Dim nombreAgencia = _servicio.CargarAgencia(tarifaEconomica.AgenciaId)?.Nombre?.Trim()
            If Not String.IsNullOrEmpty(nombreAgencia) Then
                agenciaPedido = listaAgencias.FirstOrDefault(Function(a) String.Equals(If(a.Nombre, String.Empty).Trim(), nombreAgencia, StringComparison.OrdinalIgnoreCase))
            End If
        End If
        If agenciaPedido Is Nothing Then
            ' Ni por numero ni por nombre: la primera de la empresa del pedido (la lista ya es la de
            ' esa empresa cuando llegamos aqui tras el await), y si tampoco, la que hubiera.
            Dim empresaPedido = If(pedidoSeleccionado.Empresa, String.Empty).Trim()
            agenciaPedido = listaAgencias.FirstOrDefault(Function(a) String.Equals(If(a.Empresa, String.Empty).Trim(), empresaPedido, StringComparison.OrdinalIgnoreCase))
        End If
        Return If(agenciaPedido, If(agenciaSeleccionada, listaAgencias.FirstOrDefault()))

    End Function

    ' Consulta el comparador de NestoAPI (autoritativo) y, si elige una agencia distinta a la del cálculo
    ' local (típicamente Innovatrans, que en el cliente es placeholder), corrige la selección. Best-effort:
    ' si el servidor falla o tarda, se queda la selección local. No pisa la selección si entretanto cambió
    ' el pedido (evita carreras al cambiar de pedido rápido).
    Private Async Sub AjustarAgenciaConServidor(empresa As String, pedidoNumero As Integer, codigoPostal As String, peso As Decimal, reembolso As Decimal, pais As String)
        ' Nesto#576 (NestoAPI#750): la agencia la propone NestoAPI (GET EnviosAgencias/Propuesta), que sabe más que el
        ' comparador (p. ej. que las rutas AT y 16 van por el reparto propio). Si no vale o no se puede leer, lo de antes.
        If Await AplicarPropuestaDelServidorAsync(empresa, pedidoNumero, codigoPostal, peso, pais) Then
            Return
        End If
        Dim mensajeError As String = Nothing
        Try
            Dim opcion As OpcionEnvioAgencia = Await _comparadorAgencias.MasEconomica(empresa, codigoPostal, peso, reembolso, pais)
            ' Si cambió el pedido mientras respondía el servidor, no tocamos la selección actual.
            If IsNothing(pedidoSeleccionado) OrElse pedidoSeleccionado.Número <> pedidoNumero Then Return
            ' 28/09/26 (envío 249165): en Pendientes la agencia de la pantalla es la del envío
            ' pendiente, no la del pedido que se quedó abierto en la pestaña Pedidos. Al pinchar un
            ' pendiente de otra agencia se recargan las agencias, eso llama a ConfigurarAgenciaPedido
            ' y la respuesta del servidor llegaba DESPUÉS y devolvía la pantalla a su agencia (CTT en
            ' Madrid), pisando el retorno, el servicio y el horario del pendiente con los de CTT.
            If PestannaNombre = Pestannas.PENDIENTES Then Return
            If opcion Is Nothing OrElse IsNothing(listaAgencias) Then Return
            Dim agenciaServidor = listaAgencias.FirstOrDefault(Function(a) a.Empresa = empresa AndAlso a.Numero = opcion.AgenciaId)
            If agenciaServidor Is Nothing Then Return
            CosteEnvio = opcion.Coste
            If IsNothing(agenciaSeleccionada) OrElse agenciaSeleccionada.Numero <> opcion.AgenciaId Then
                agenciaSeleccionada = agenciaServidor
            End If
        Catch ex As Exception
            ' VB no permite Await dentro de un Catch: se registra fuera del Try.
            mensajeError = $"Error en el comparador del servidor (se mantiene la selección local): {ex.Message}"
        End Try

        If mensajeError IsNot Nothing Then
            Await RegistrarShadowEnElmah(mensajeError)
        End If
    End Sub

    ' ===== Nesto#576 (NestoAPI#750): la agencia del envío la propone NestoAPI =====

    ''' <summary>Lo que se enseña en la barra de mensajes si no se puede leer la propuesta del servidor.</summary>
    Friend Const AVISO_SIN_PROPUESTA_SERVIDOR As String = "No se ha podido leer la agencia que propone NestoAPI: se ha elegido la más económica, como antes. Revise la agencia."

    ' Una sola petición por pedido y peso: ConfigurarAgenciaPedido se llama varias veces seguidas al elegir un pedido.
    Private _propuestaEnvioClave As String
    Private _propuestaEnvioTarea As Task(Of PropuestaEnvioDto)

    Private Function LeerPropuestaEnvioAsync(empresa As String, pedido As Integer, peso As Decimal) As Task(Of PropuestaEnvioDto)
        Dim clave As String = $"{If(empresa, String.Empty).Trim}|{pedido}|{peso.ToString(Globalization.CultureInfo.InvariantCulture)}"
        If _propuestaEnvioTarea Is Nothing OrElse _propuestaEnvioTarea.IsFaulted OrElse _propuestaEnvioTarea.IsCanceled OrElse clave <> _propuestaEnvioClave Then
            _propuestaEnvioClave = clave
            _propuestaEnvioTarea = _servicio.LeerPropuestaEnvio(empresa, pedido, peso)
        End If
        Return _propuestaEnvioTarea
    End Function

    ''' <summary>
    ''' Nesto#576: la propuesta vale para la pantalla si es un envío NUEVO (los pendientes y las ampliaciones siguen como
    ''' siempre), con agencia, y calculada para el mismo destino que hay en la pantalla (CP y país: si el usuario ha
    ''' cambiado el CP, la API no lo sabe).
    ''' </summary>
    Friend Shared Function PropuestaValeParaLaPantalla(propuesta As PropuestaEnvioDto, codigoPostal As String, pais As String) As Boolean
        If propuesta Is Nothing OrElse propuesta.Agencia <= 0 OrElse propuesta.Origen <> ContratoEnvioDesdePedido.ORIGEN_NUEVO Then
            Return False
        End If
        If Not String.Equals(If(propuesta.CodPostal, String.Empty).Trim, If(codigoPostal, String.Empty).Trim, StringComparison.OrdinalIgnoreCase) Then
            Return False
        End If
        Return String.IsNullOrWhiteSpace(propuesta.PaisIso) OrElse
            String.Equals(propuesta.PaisIso.Trim, If(pais, String.Empty).Trim, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Nesto#576: pide la propuesta de envío a NestoAPI y, si vale para la pantalla, pone su agencia, su coste y, si la
    ''' agencia cambia, su servicio y su horario. El usuario puede cambiarlos a mano después. True = ya está resuelto (o el
    ''' pedido ha cambiado mientras contestaba); False = hay que elegir como antes (comparador). Si la API falla, se avisa en
    ''' la barra de mensajes, queda en ELMAH y False.
    ''' </summary>
    Friend Async Function AplicarPropuestaDelServidorAsync(empresa As String, pedidoNumero As Integer, codigoPostal As String, peso As Decimal, pais As String) As Task(Of Boolean)
        Dim propuesta As PropuestaEnvioDto = Nothing
        Dim fallo As Exception = Nothing
        Try
            propuesta = Await LeerPropuestaEnvioAsync(empresa, pedidoNumero, peso)
        Catch ex As Exception
            fallo = ex
        End Try
        If fallo IsNot Nothing Then
            mensajeError = AVISO_SIN_PROPUESTA_SERVIDOR
            Await RegistrarErrorAgenciaEnElmah(fallo, "AgenciasViewModel.PropuestaEnvio")
            Return False
        End If
        If mensajeError = AVISO_SIN_PROPUESTA_SERVIDOR Then
            mensajeError = String.Empty
        End If

        ' Como con el comparador: si cambió el pedido o estamos en Pendientes, no se toca la pantalla.
        If IsNothing(pedidoSeleccionado) OrElse pedidoSeleccionado.Número <> pedidoNumero OrElse PestannaNombre = Pestannas.PENDIENTES Then
            Return True
        End If
        If Not PropuestaValeParaLaPantalla(propuesta, codigoPostal, pais) OrElse IsNothing(listaAgencias) Then
            Return False
        End If
        Dim empresaAgencia As String = If(String.IsNullOrWhiteSpace(propuesta.Empresa), empresa, propuesta.Empresa)
        Dim agencia = listaAgencias.FirstOrDefault(Function(a) a.Numero = propuesta.Agencia AndAlso MismaEmpresa(a.Empresa, empresaAgencia))
        If agencia Is Nothing Then
            Return False
        End If
        CosteEnvio = propuesta.ImporteGasto
        If IsNothing(agenciaSeleccionada) OrElse agenciaSeleccionada.Numero <> agencia.Numero Then
            agenciaSeleccionada = agencia
            ' Si la agencia no cambia, se quedan el servicio y el horario que hay (los defectos o lo elegido a mano).
            Dim servicio = listaServicios?.FirstOrDefault(Function(s) s.ServicioId = propuesta.Servicio)
            If servicio IsNot Nothing Then servicioActual = servicio
            Dim horario = listaHorarios?.FirstOrDefault(Function(h) h.id = propuesta.Horario)
            If horario IsNot Nothing Then horarioActual = horario
        End If
        Return True
    End Function

    ' Nesto#448: registro en ELMAH de excepciones de Agencias que los Catch locales capturan
    ' (el gestor global no las ve porque nunca llegan a escapar). Best-effort: nunca lanza.
    Private Shared Async Function RegistrarErrorAgenciaEnElmah(ex As Exception, contexto As String) As Task
        Try
            Dim servicioErrores = Nesto.Infrastructure.Contracts.Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)()
            If servicioErrores IsNot Nothing Then
                Await servicioErrores.RegistrarErrorAsync(ex, contexto)
            End If
        Catch
            ' Si falla el registro, se ignora.
        End Try
    End Function

    ' Registra una entrada informativa del shadow en ELMAH (server-side, visible en producción).
    ' Nunca lanza: el registro de diagnóstico no debe afectar al flujo real.
    Private Shared Async Function RegistrarShadowEnElmah(mensaje As String) As Task
        Try
            Dim servicioErrores = Nesto.Infrastructure.Contracts.Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)()
            If servicioErrores IsNot Nothing Then
                Await servicioErrores.RegistrarErrorAsync(New Exception("[ComparadorShadow] " & mensaje), "AgenciasViewModel.ComparacionShadow")
            End If
        Catch
            ' Si falla el registro, se ignora.
        End Try
    End Function
    Private Function buscarPedidoAmpliacion(pedido As PedidoAgenciaModel) As EnviosAgencia
        Dim direccion = If(Not String.IsNullOrWhiteSpace(direccionEnvio), direccionEnvio, pedido.Clientes.Dirección)
        Dim pedidoEncontrado As EnviosAgencia = _servicio.CargarEnvioPorClienteYDireccion(pedido.Nº_Cliente, pedido.Contacto, direccion)
        If IsNothing(pedidoEncontrado) Then
            ' Si no es ampliación devolvemos un envío nuevo
            Return New EnviosAgencia
        Else
            'si sí es ampliación devolvemos el registro que está metido
            Return pedidoEncontrado
        End If
    End Function
    'Private Function EstamosEditandoEnvioPendiente() As Boolean
    '    ' Hay que cambiar el nombre a la función, porqeu ya no existe contextPendientes
    '    ' TODO: tiene que devolver true solo si estamos editando o añadiendo un envío
    '    Return Not IsNothing(EnvioPendienteSeleccionado) AndAlso EnvioPendienteSeleccionado.Numero = 0
    'End Function
    Private Function HayCambiosSinGuardarEnPendientes() As Boolean
        If IsNothing(listaPendientes) Then
            Return False
        End If
        Dim changes = listaPendientes.Where(Function(l) l.TieneCambios = True)
        Return changes.Any
    End Function
    Private Sub ActualizarEstadoComandos()
        InsertarEnvioPendienteCommand.NotifyCanExecuteChanged()
        BorrarEnvioPendienteCommand.NotifyCanExecuteChanged()
        GuardarEnvioPendienteCommand.NotifyCanExecuteChanged()
        OnPropertyChanged(NameOf(NoEstaInsertandoPendiente))
    End Sub
    Public Sub EnvioPendienteSeleccionadoPropertyChangedEventHandler(sender As Object, e As PropertyChangedEventArgs)
        Dim envio = CType(sender, EnvioAgenciaWrapper)
        If e.PropertyName = "Pedido" Then
            Dim unused = CopiarDatosPedidoOriginal(envio.Pedido)
        End If
        If e.PropertyName <> "TieneCambios" Then
            envio.TieneCambios = True
            ActualizarEstadoComandos()
        End If
    End Sub

    Private Async Function CopiarDatosPedidoOriginal(numeroPedido As Integer?) As Task
        If IsNothing(numeroPedido) Then
            Return
        End If

        Dim pedidoExistente = listaPendientes.SingleOrDefault(Function(p) p.Pedido = numeroPedido AndAlso Not p.Equals(EnvioPendienteSeleccionado))
        If Not IsNothing(pedidoExistente) Then
            Dim unused = listaPendientes.Remove(EnvioPendienteSeleccionado)
            EnvioPendienteSeleccionado = pedidoExistente
            Return
        End If

        Dim pedido As PedidoAgenciaModel = _servicio.LeerPedidoParaAgencia(empresaSeleccionada.Número, numeroPedido)

        If IsNothing(pedido) Then
            _dialogService.ShowError("No se encuentra el pedido " + numeroPedido.ToString)
            Return
        End If

        Dim telefono As New Telefono(pedido.Clientes.Teléfono)
        With EnvioPendienteSeleccionado
            .Cliente = pedido.Nº_Cliente
            .Contacto = pedido.Contacto
            .Direccion = If(pedido.Clientes.Dirección IsNot Nothing, pedido.Clientes.Dirección.Trim, "")
            .CodPostal = If(pedido.Clientes.CodPostal IsNot Nothing, pedido.Clientes.CodPostal.Trim, "")
            .Email = correoUnico(pedido.Clientes.PersonasContactoCliente.ToList)
            .Fecha = pedido.Fecha
            .FechaEntrega = pedido.Fecha
            .Nombre = If(pedido.Clientes.Nombre IsNot Nothing, pedido.Clientes.Nombre.Trim, "")
            .Atencion = If(pedido.Clientes.Nombre IsNot Nothing, pedido.Clientes.Nombre.Trim, "")
            .Observaciones = pedido.Comentarios
            .Poblacion = If(pedido.Clientes.Población IsNot Nothing, pedido.Clientes.Población.Trim, "")
            .Provincia = If(pedido.Clientes.Provincia IsNot Nothing, pedido.Clientes.Provincia.Trim, "")
            .Telefono = telefono.FijoUnico
            .Movil = telefono.MovilUnico
            .Reembolso = Await _servicio.ImporteReembolso(pedido.Empresa, pedido.Número)
            .Pais = agenciaEspecifica.paisDefecto
            .Retorno = agenciaEspecifica.retornoSinRetorno
            .Servicio = agenciaEspecifica.ServicioDefecto
            .Horario = agenciaEspecifica.HorarioDefecto
        End With
        Return
    End Function

    Private Function CalcularCostoEnvio(tarifa As ITarifaAgencia, zona As ZonasEnvioAgencia, peso As Decimal, reembolso As Decimal) As Decimal
        ' Filtra los costos de envío para la zona especificada
        Dim costosFiltrados = tarifa.CosteEnvio.Where(Function(c) c.Item2 = zona).OrderBy(Function(c) c.Item1)

        ' Si no hay costos de envío para la zona especificada, devuelve 0
        If Not costosFiltrados.Any() Then
            Return Decimal.MaxValue
        End If

        ' Encuentra el primer costo de envío cuyo peso sea mayor o igual al peso proporcionado
        Dim costoSiguiente = costosFiltrados.FirstOrDefault(Function(c) c.Item1 >= peso)

        ' Si no se encuentra ningún costo de envío para el peso dado, devuelve el último costo de envío
        If costoSiguiente.Equals(Nothing) Then
            Return costosFiltrados.Last().Item3 + ((peso - costosFiltrados.Last().Item1) * tarifa.CosteKiloAdicional(zona))
        End If

        Dim costoReembolso = If(reembolso <> 0, tarifa.CosteReembolso(reembolso), 0)
        ' Devuelve el costo de envío correspondiente
        Return costoSiguiente.Item3 + costoReembolso
    End Function

    Private Function TarifaMasEconomica(codigoPostal As String, peso As Decimal, reembolso As Decimal) As KeyValuePair(Of ITarifaAgencia, Decimal)
        Dim zona As ZonasEnvioAgencia = CalcularZonaEnvio(codigoPostal)
        Dim costosTotales As New Dictionary(Of ITarifaAgencia, Decimal)

        ' Recorre todas las agencias en el factory (menos las que tengamos en cuarentena)
        For Each agenciaFactory In factory.Where(Function(f) Not AgenciasEnCuarentena.Contains(f.Key))
            Dim agenciaFunc As Func(Of IAgencia) = agenciaFactory.Value
            Dim agencia As IAgencia = agenciaFunc()
            ' Recorre todos los servicios de la agencia actual
            For Each servicio In agencia.ListaServicios
                ' Calcula el costo total del envío para el servicio actual
                Dim costoTotal = CalcularCostoEnvio(servicio, zona, peso, reembolso)
                ' Guarda el costo total del envío junto con el nombre del servicio de la agencia
                costosTotales.Add(servicio, costoTotal)
            Next
        Next

        ' Encuentra el servicio con el costo total mínimo
        Dim servicioMasEconomico = costosTotales.OrderBy(Function(x) x.Value).First()

        ' Devuelve el nombre del servicio más económico
        Return servicioMasEconomico
    End Function

#End Region

End Class

Public Structure tipoIdDescripcion
    Public Sub New(
   ByVal _id As Byte,
   ByVal _descripcion As String
   )
        id = _id
        descripcion = _descripcion
    End Sub

    Public Property id As Byte
    Public Property descripcion As String
End Structure

Public Structure tipoIdIntDescripcion
    Public Sub New(
   ByVal _id As Integer,
   ByVal _descripcion As String
   )
        id = _id
        descripcion = _descripcion
    End Sub

    Public Property id As Integer
    Public Property descripcion As String
End Structure


#Region "ClasesAuxiliares"

Public Class estadoEnvio
    Inherits ObservableObject

    Private _listaExpediciones As New ObservableCollection(Of expedicion)
    Public Property listaExpediciones As ObservableCollection(Of expedicion)
        Get
            Return _listaExpediciones
        End Get
        Set(value As ObservableCollection(Of expedicion))
            Dim unused = SetProperty(_listaExpediciones, value)
        End Set
    End Property

    Private _listaDigitalizaciones As New ObservableCollection(Of digitalizacion)
    Public Property listaDigitalizaciones As ObservableCollection(Of digitalizacion)
        Get
            Return _listaDigitalizaciones
        End Get
        Set(value As ObservableCollection(Of digitalizacion))
            Dim unused = SetProperty(_listaDigitalizaciones, value)
        End Set
    End Property

End Class

Public Class tracking
    Inherits ObservableObject
    Private _estadoTracking As String
    Public Property estadoTracking As String
        Get
            Return _estadoTracking
        End Get
        Set(value As String)
            Dim unused = SetProperty(_estadoTracking, value)
        End Set
    End Property

    Private _fechaTracking As Date
    Public Property fechaTracking As Date
        Get
            Return _fechaTracking
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaTracking, value)
        End Set
    End Property


End Class

Public Class digitalizacion
    Inherits ObservableObject

    Private _tipo As String
    Public Property tipo As String
        Get
            Return _tipo
        End Get
        Set(value As String)
            Dim unused = SetProperty(_tipo, value)
        End Set
    End Property

    Private _urlDigitalizacion As Uri
    Public Property urlDigitalizacion As Uri
        Get
            Return _urlDigitalizacion
        End Get
        Set(value As Uri)
            Dim unused = SetProperty(_urlDigitalizacion, value)
        End Set
    End Property
End Class

Public Class expedicion
    Inherits ObservableObject
    Private _numeroExpedicion As String
    Public Property numeroExpedicion As String
        Get
            Return _numeroExpedicion
        End Get
        Set(value As String)
            Dim unused = SetProperty(_numeroExpedicion, value)
        End Set
    End Property

    Private _fecha As Date
    Public Property fecha As Date
        Get
            Return _fecha
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fecha, value)
        End Set
    End Property

    Private _fechaEstimada As Date
    Public Property fechaEstimada As Date
        Get
            Return _fechaEstimada
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaEstimada, value)
        End Set
    End Property

    Private _listaTracking As New ObservableCollection(Of tracking)
    Public Property listaTracking As ObservableCollection(Of tracking)
        Get
            Return _listaTracking
        End Get
        Set(value As ObservableCollection(Of tracking))
            Dim unused = SetProperty(_listaTracking, value)
        End Set
    End Property


End Class

Public Class Pais
    Public Sub New(id As Integer, nombre As String)
        Me.Id = id
        Me.Nombre = nombre
    End Sub

    Public Sub New(id As Integer, nombre As String, codigoAlfa As String)
        Me.Id = id
        Me.Nombre = nombre
        Me.CodigoAlfa = codigoAlfa
    End Sub

    Public ReadOnly Property Id As Integer
    Public ReadOnly Property Nombre As String
    Public ReadOnly Property CodigoAlfa As String
End Class
#End Region

Public Class Pestannas
    Public Const PEDIDOS As String = "tabPedidos"
    Public Const PENDIENTES As String = "tabPendientes"
    Public Const EN_CURSO As String = "tabCurso"
    Public Const TRAMITADOS As String = "tabTramitados"
    Public Const INCIDENTADOS As String = "tabIncidentados"
    Public Const DEVUELTOS As String = "tabDevueltos" ' NestoAPI#699
    Public Const RETRASADOS As String = "tabRetrasados"
    Public Const PERDIDOS As String = "tabPerdidos" ' Envío perdido por la agencia (17/12/26)
    Public Const REEMBOLSOS As String = "tabReembolsos"
    Public Const RETORNOS As String = "tabRetornos"
    Public Const ETIQUETAS As String = "tabEtiquetas"
End Class
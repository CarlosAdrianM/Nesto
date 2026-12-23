Imports System.Windows.Input
Imports System.ComponentModel
Imports System.Collections.ObjectModel
Imports System.Windows
Imports Microsoft.Win32
Imports System.Windows.Controls
Imports Nesto.Contratos
Imports CommunityToolkit.Mvvm.ComponentModel
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging
Imports Microsoft.Graph
Imports Azure.Identity
Imports Nesto.Infrastructure.Shared
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Models
Imports System.Collections.Specialized
Imports ControlesUsuario.Dialogs

Public Class RemesasViewModel
    Inherits ObservableObject

    Const numRemesas = 100

    ' Nesto#340 Fase 1C.14 slices 6-8: este VM ya NO usa EF. Todos los accesos a datos
    ' (lecturas, los 2 SP de remesas/impagados y los datos de las tareas de Planner) van
    ' por IRemesasService contra NestoAPI.
    Dim empresaDefecto As String = "1" 'mainModel.leerParametro("1", "EmpresaPorDefecto")
    Dim blnPuedeVerTodasLasRemesas As Boolean = True

    Private ReadOnly dialogService As IServicioDialogos
    ' Nesto#340 Fase 1C.14: servicio API que va sustituyendo los accesos EF de este VM.
    Private ReadOnly _remesasService As IRemesasService
    ' Nesto#419: para abrir la ventana de Extracto de Cliente (misma MainRegion, como pestaña).
    Private ReadOnly _navegacion As IServicioNavegacion

    Public Structure tipoRemesa
        Public Sub New(
       ByVal _id As String,
       ByVal _descripcion As String
       )
            id = _id
            descripcion = _descripcion
        End Sub
        Property id As String
        Property descripcion As String
    End Structure

    ' Nesto#490 (4C.5, tramo 3b): la autenticación, la navegación y el messenger llegan por el constructor, en vez de
    ' pedírselos al IUnityContainer.
    Public Sub New(interactiveBrowserCredential As InteractiveBrowserCredential, configuracion As IConfiguracion, dialogService As IServicioDialogos,
                   servicioAutenticacion As IServicioAutenticacion, navegacion As IServicioNavegacion, messenger As IMessenger)
        If DesignerProperties.GetIsInDesignMode(New DependencyObject()) Then
            Return
        End If
        Titulo = "Remesas"
        Me.InteractiveBrowserCredential = interactiveBrowserCredential
        Me.configuracion = configuracion
        Me.dialogService = dialogService
        _remesasService = New RemesasService(configuracion, servicioAutenticacion)
        _navegacion = navegacion
        ' Nesto#419: escuchar las liquidaciones del Extracto de Cliente para actualizar en sitio
        ' los efectos afectados (suscripción débil por defecto; se limpia sola al cerrar la vista).
        ' Nesto#490 (4C.1): Messenger en vez de IEventAggregator. Antes era ThreadOption.UIThread:
        ' el Messenger entrega en el hilo de quien envía, así que se encola en el de la UI.
        SuscribirEfectosLiquidados(messenger)
        listaEmpresas = New ObservableCollection(Of EmpresaModel)
        CargarEmpresasAsync()
        ' Nesto#340 Fase 1C.14 slices 2 y 4: el setter de empresaActual ya carga remesas e
        ' impagados por API (async, con selección inicial dentro), así que aquí no hace falta
        ' repetir las consultas ni seleccionar el primer impagado.
        empresaActual = String.Format("{0,-3}", empresaDefecto) 'para que rellene con espacios en blanco por la derecha
        listaTiposRemesa = New ObservableCollection(Of tipoRemesa)
        tipoRemesaActual = New tipoRemesa("B2B", "Profesionales (B2B)")
        listaTiposRemesa.Add(tipoRemesaActual)
        listaTiposRemesa.Add(New tipoRemesa("CORE", "Particulares (CORE)"))
        tipoRemesaActual = listaTiposRemesa.LastOrDefault ' Por defecto es CORE -> FirstOrDefault para B2B
        fechaCobro = Today

        CrearTareasPlannerCommand = New RelayCommand(AddressOf OnCrearTareasPlanner, AddressOf CanCrearTareasPlanner)
        ' NestoAPI#332: pestaña Crear Remesa
        ' NestoAPI#345: pedir ya la fecha "hasta" propuesta, que el DatePicker no muestre hoy
        Dim unusedFecha = InicializarFechaSeleccionAsync()
        CargarCandidatosCommand = New RelayCommand(AddressOf OnCargarCandidatos)
        CrearRemesaCommand = New RelayCommand(AddressOf OnCrearRemesa, AddressOf CanCrearRemesa)
        MarcarTodosCommand = New RelayCommand(AddressOf OnMarcarTodos)
        DesmarcarTodosCommand = New RelayCommand(AddressOf OnDesmarcarTodos)
        ImprimirRemesaCommand = New RelayCommand(AddressOf OnImprimirRemesa, AddressOf CanImprimirRemesa)
    End Sub

    ' Constructor para tests: inyecta el servicio API y NO toca EF (Nesto#340 Fase 1C.14).
    Public Sub New(configuracion As IConfiguracion, dialogService As IServicioDialogos, remesasService As IRemesasService,
                   Optional navegacion As IServicioNavegacion = Nothing)
        Titulo = "Remesas"
        _navegacion = navegacion
        Me.configuracion = configuracion
        Me.dialogService = dialogService
        _remesasService = remesasService
        listaEmpresas = New ObservableCollection(Of EmpresaModel)
        CargarCandidatosCommand = New RelayCommand(AddressOf OnCargarCandidatos)
        CrearRemesaCommand = New RelayCommand(AddressOf OnCrearRemesa, AddressOf CanCrearRemesa)
        MarcarTodosCommand = New RelayCommand(AddressOf OnMarcarTodos)
        DesmarcarTodosCommand = New RelayCommand(AddressOf OnDesmarcarTodos)
        ImprimirRemesaCommand = New RelayCommand(AddressOf OnImprimirRemesa, AddressOf CanImprimirRemesa)
    End Sub

    ' Nesto#340 Fase 1C.14 slice 1: sustituye la lectura EF de DbContext.Empresas.
    ' Es Function As Task (no Sub) para que los tests puedan await; los call sites de
    ' fire-and-forget la invocan como sentencia y la excepción queda capturada aquí dentro.
    Public Async Function CargarEmpresasAsync() As Task
        Try
            Dim empresas = Await _remesasService.LeerEmpresas()
            listaEmpresas = New ObservableCollection(Of EmpresaModel)(empresas)
        Catch ex As Exception
            mensajeError = $"No se han podido cargar las empresas: {ex.Message}"
        End Try
    End Function

    ' Nesto#340 Fase 1C.14 slice 3: sustituye la lectura EF de DbContext.ExtractoCliente
    ' (efectos de la remesa, TipoApunte = 3).
    Public Async Function CargarMovimientosAsync(remesa As Integer) As Task
        Try
            Dim movimientos = Await _remesasService.LeerMovimientos(empresaActual, remesa)
            listaMovimientos = New ObservableCollection(Of MovimientoRemesaModel)(movimientos)
        Catch ex As Exception
            listaMovimientos = New ObservableCollection(Of MovimientoRemesaModel)
            mensajeError = $"No se han podido cargar los movimientos de la remesa: {ex.Message}"
        End Try
    End Function

    ' Nesto#340 Fase 1C.14 slice 4: sustituye el GROUP BY EF de impagados (TipoApunte = 4).
    ' Selecciona el primer asiento al terminar (antes lo hacía el constructor en síncrono).
    Public Async Function CargarImpagadosAsync(top As Integer?) As Task
        Try
            Dim impagados = Await _remesasService.LeerImpagados(empresaActual, top)
            listaImpagados = New ObservableCollection(Of impagado)(impagados)
            impagadoActual = listaImpagados.FirstOrDefault
        Catch ex As Exception
            listaImpagados = New ObservableCollection(Of impagado)
            impagadoActual = Nothing
            mensajeError = $"No se han podido cargar los impagados: {ex.Message}"
        End Try
    End Function

    ' Nesto#340 Fase 1C.14 slice 5: sustituye la lectura EF del detalle del asiento de impagados.
    Public Async Function CargarMovimientosImpagadoAsync(asiento As Integer) As Task
        Try
            Dim movimientos = Await _remesasService.LeerMovimientosImpagado(empresaActual, asiento)
            listaImpagadosDetalle = New ObservableCollection(Of MovimientoRemesaModel)(movimientos)
        Catch ex As Exception
            ' No puede quedarse pintado el detalle del asiento anterior (mismo criterio que
            ' los movimientos de la remesa).
            listaImpagadosDetalle = New ObservableCollection(Of MovimientoRemesaModel)
            mensajeError = $"No se han podido cargar los movimientos del impagado: {ex.Message}"
        End Try
    End Function

    ' NestoAPI#332: candidatos a remesa (modo simulación del servidor). Los preseleccionados
    ' vienen marcados; los retenidos (gating #172) llegan con motivo y sin marcar.
    ' NestoAPI#345: la primera vez se propone la fecha "hasta" del servidor (hoy +
    ' DiasAntelacionRemesa del usuario, saltando fines de semana y festivos).
    Public Async Function CargarCandidatosAsync() As Task
        ' NestoAPI#896: cada carga invalida el riesgo que estuviera en camino de una carga anterior.
        _versionRiesgo += 1
        Dim version = _versionRiesgo
        _respuestaRiesgo = Nothing
        ResumenRiesgo = Nothing
        ResumenAcciones = Nothing
        PuedeApuntarGestion = False
        HayColumnaGestion = False
        Try
            estaOcupado = True
            Await InicializarFechaSeleccionAsync()
            Dim empresa = empresaActual
            Dim hasta As Date? = FechaSeleccionHasta
            Dim candidatos = Await _remesasService.LeerEfectosCandidatos(empresa, hasta)
            For Each candidato In candidatos
                candidato.Seleccionado = candidato.Preseleccionado
                AddHandler candidato.PropertyChanged, AddressOf CandidatoCambiado
            Next
            Dim lista = New ObservableCollection(Of EfectoCandidatoModel)(candidatos)
            ListaCandidatos = lista
            ' NestoAPI#896: el riesgo va DESPUÉS y sin esperarlo: si tarda o falla, la ventana
            ' funciona igual que sin él.
            UltimaCargaRiesgo = CargarRiesgoAsync(version, empresa, hasta, lista)
        Catch ex As Exception
            ListaCandidatos = New ObservableCollection(Of EfectoCandidatoModel)
            mensajeError = $"No se han podido cargar los efectos candidatos: {ex.Message}"
        Finally
            estaOcupado = False
        End Try
    End Function

    ' NestoAPI#896 (Carlos, 27/11/26, «Enseñarlo ya a Dirección»): probabilidad de devolución de
    ' cada candidato ANTES de crear la remesa. Quién lo ve lo decide la API: con 403, 503 o
    ' cualquier error el servicio devuelve Nothing (o lanza) y aquí no se enseña nada ni se avisa.
    ' Solo informa: no cambia la selección ni la preselección, y crear la remesa va igual.
    Private _versionRiesgo As Integer

    ' Para los tests: la última carga del riesgo lanzada (sin esperar) por CargarCandidatosAsync.
    Friend Property UltimaCargaRiesgo As Task = Task.CompletedTask

    Private Async Function CargarRiesgoAsync(version As Integer, empresa As String, hasta As Date?,
                                             lista As ObservableCollection(Of EfectoCandidatoModel)) As Task
        Dim respuesta As CandidatosRiesgoImpagosModel = Nothing
        Try
            respuesta = Await _remesasService.LeerRiesgoCandidatos(empresa, hasta)
        Catch
            respuesta = Nothing
        End Try
        ' Una respuesta vieja no pisa a una nueva: si mientras tanto se han recargado los
        ' candidatos, esta se descarta.
        If version <> _versionRiesgo OrElse lista IsNot ListaCandidatos Then
            Return
        End If
        Try
            RiesgoImpagosRemesa.Casar(lista, respuesta, empresa)
            HayRiesgo = respuesta IsNot Nothing
            ' 01/12/26: «Qué hacer» y «En riesgo» solo si la API los manda (con una API anterior, como antes).
            HayAcciones = RiesgoImpagosRemesa.HayAcciones(respuesta)
            HayImporteEnRiesgo = RiesgoImpagosRemesa.HayImporteEnRiesgo(respuesta)
            AyudaAcciones = If(HayAcciones, RiesgoImpagosRemesa.ComponerAyudaAcciones(respuesta), Nothing)
            ' 02/12/26: apuntar la gestión solo si la API manda con qué (con una API anterior, como antes).
            PuedeApuntarGestion = RiesgoImpagosRemesa.HayOpcionesGestion(respuesta?.OpcionesGestion)
            HayColumnaGestion = PuedeApuntarGestion OrElse lista.Any(Function(c) c.Gestion IsNot Nothing)
            _respuestaRiesgo = respuesta
            RecalcularResumenRiesgo()
        Catch
            ' Best-effort: el riesgo nunca puede estropear la ventana.
        End Try
    End Function

    ' La última respuesta 200 (Nothing = no se enseña). El resumen se calcula sobre lo SELECCIONADO
    ' en la rejilla y se recalcula al marcar/desmarcar o al cambiar un importe (CandidatoCambiado y
    ' AplicarEfectosLiquidados), igual que el total seleccionado.
    Private _respuestaRiesgo As CandidatosRiesgoImpagosModel

    Private Sub RecalcularResumenRiesgo()
        Try
            ResumenRiesgo = RiesgoImpagosRemesa.ComponerResumen(_respuestaRiesgo, ListaCandidatos)
        Catch
            ' Best-effort: el riesgo nunca puede estropear la ventana.
            ResumenRiesgo = Nothing
        End Try
        Try
            ResumenAcciones = RiesgoImpagosRemesa.ComponerResumenAcciones(_respuestaRiesgo, ListaCandidatos)
        Catch
            ResumenAcciones = Nothing
        End Try
    End Sub

    ' NestoAPI#896 (Carlos, 01/12/26): Administración también ve el riesgo (lo decide la API) y la pantalla
    ' le dice qué hacer con cada recibo: llamar, WhatsApp o solo el correo de siempre.
    Private _resumenAcciones As String
    ''' <summary>«Esta remesa: N llamadas (X € en riesgo), M WhatsApp. Devoluciones esperadas: D.»; Nothing = no se enseña.</summary>
    Public Property ResumenAcciones As String
        Get
            Return _resumenAcciones
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_resumenAcciones, value)
        End Set
    End Property

    Private _ayudaAcciones As String
    ''' <summary>Ayuda de «Qué hacer» con los límites que manda la API (Umbrales).</summary>
    Public Property AyudaAcciones As String
        Get
            Return _ayudaAcciones
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_ayudaAcciones, value)
        End Set
    End Property

    Private _hayAcciones As Boolean
    ''' <summary>True si la API manda qué hacer con cada recibo: se enseña la columna «Qué hacer».</summary>
    Public Property HayAcciones As Boolean
        Get
            Return _hayAcciones
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayAcciones, value)
        End Set
    End Property

    Private _hayImporteEnRiesgo As Boolean
    ''' <summary>True si la API manda el importe en riesgo: se enseña la columna «En riesgo».</summary>
    Public Property HayImporteEnRiesgo As Boolean
        Get
            Return _hayImporteEnRiesgo
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayImporteEnRiesgo, value)
        End Set
    End Property

    Private _resumenRiesgo As String
    ''' <summary>Línea de resumen del riesgo de devolución; Nothing = no se enseña.</summary>
    Public Property ResumenRiesgo As String
        Get
            Return _resumenRiesgo
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_resumenRiesgo, value)
        End Set
    End Property

    Private _hayRiesgo As Boolean
    ''' <summary>True cuando la API ha respondido 200: se enseña la columna «Riesgo».</summary>
    Public Property HayRiesgo As Boolean
        Get
            Return _hayRiesgo
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayRiesgo, value)
        End Set
    End Property

    ' NestoAPI#896 (Carlos, 02/12/26): apuntar la gestión realmente hecha con cada recibo y su resultado, para que el
    ' modelo no aprenda mal cuando una llamada evita la devolución. Se apunta también en los de control (si alguien llamó
    ' igualmente, se quiere saber).
    Private _puedeApuntarGestion As Boolean
    ''' <summary>True si la API manda con qué apuntar (OpcionesGestion): se ofrece «Apuntar gestión».</summary>
    Public Property PuedeApuntarGestion As Boolean
        Get
            Return _puedeApuntarGestion
        End Get
        Private Set(value As Boolean)
            If SetProperty(_puedeApuntarGestion, value) Then
                ApuntarGestionCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _hayColumnaGestion As Boolean
    ''' <summary>True si se enseña la columna «Gestión» (se puede apuntar o algún recibo ya tiene gestiones).</summary>
    Public Property HayColumnaGestion As Boolean
        Get
            Return _hayColumnaGestion
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayColumnaGestion, value)
        End Set
    End Property

    Private _apuntarGestionCommand As RelayCommand(Of Object)
    ''' <summary>Parámetro: la fila (EfectoCandidatoModel), la del botón de la fila o la seleccionada en la rejilla.</summary>
    Public ReadOnly Property ApuntarGestionCommand As RelayCommand(Of Object)
        Get
            If _apuntarGestionCommand Is Nothing Then
                _apuntarGestionCommand = New RelayCommand(Of Object)(
                    Async Sub(fila) Await ApuntarGestionAsync(TryCast(fila, EfectoCandidatoModel)),
                    Function(fila) PuedeApuntarGestion AndAlso TypeOf fila Is EfectoCandidatoModel)
            End If
            Return _apuntarGestionCommand
        End Get
    End Property

    Public Async Function ApuntarGestionAsync(candidato As EfectoCandidatoModel) As Task
        Dim respuesta = _respuestaRiesgo
        If candidato Is Nothing OrElse Not PuedeApuntarGestion OrElse respuesta Is Nothing Then
            Return
        End If
        Dim opciones = respuesta.OpcionesGestion
        Dim recibosCliente = RiesgoImpagosRemesa.RecibosDelCliente(ListaCandidatos, candidato)
        Dim parametros As New ParametrosDialogo From {
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_OPCIONES, opciones},
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_CANDIDATO, candidato},
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_RECIBOS_CLIENTE, recibosCliente}
        }
        Dim resultado As ResultadoDialogo
        Try
            resultado = Await dialogService.ShowDialogAsync(ApuntarGestionImpagoDialogViewModel.NOMBRE, parametros)
        Catch ex As Exception
            mensajeError = $"No se ha podido abrir el diálogo para apuntar la gestión: {ex.Message}"
            Return
        End Try
        If resultado Is Nothing OrElse resultado.Result <> ResultadoBoton.OK Then
            Return
        End If

        Dim canal As String = Nothing
        Dim codigoResultado As String = Nothing
        Dim nota As String = Nothing
        Dim todos As Boolean = False
        Dim unused1 = resultado.Parameters.TryGetValue(ApuntarGestionImpagoDialogViewModel.PARAMETRO_CANAL, canal)
        Dim unused2 = resultado.Parameters.TryGetValue(ApuntarGestionImpagoDialogViewModel.PARAMETRO_RESULTADO, codigoResultado)
        Dim unused3 = resultado.Parameters.TryGetValue(ApuntarGestionImpagoDialogViewModel.PARAMETRO_NOTA, nota)
        Dim unused4 = resultado.Parameters.TryGetValue(ApuntarGestionImpagoDialogViewModel.PARAMETRO_TODOS, todos)
        Dim recibos = If(todos, recibosCliente, New List(Of EfectoCandidatoModel) From {candidato})
        Dim peticion = RiesgoImpagosRemesa.ConstruirPeticion(empresaActual, respuesta.VersionModelo, canal, codigoResultado, nota, recibos)

        Try
            estaOcupado = True
            Dim creadas = Await _remesasService.ApuntarGestionImpago(peticion)
            ' Solo las filas afectadas, sin recargar la lista (no se pierden las marcas).
            Dim actualizados = RiesgoImpagosRemesa.AplicarGestionesCreadas(ListaCandidatos, creadas, opciones)
            HayColumnaGestion = True
            mensajeError = If(actualizados = 1, "Gestión apuntada en 1 recibo.", $"Gestión apuntada en {actualizados} recibos.")
        Catch ex As Exception
            ' 400/403/503: el texto de la API, de usted, tal cual.
            dialogService.ShowError(ex.Message)
        Finally
            estaOcupado = False
        End Try
    End Function

    Private Sub CandidatoCambiado(sender As Object, e As ComponentModel.PropertyChangedEventArgs)
        If e.PropertyName = NameOf(EfectoCandidatoModel.Seleccionado) Then
            OnPropertyChanged(NameOf(ImporteSeleccionado))
            OnPropertyChanged(NameOf(NumeroEfectosSeleccionados))
            OnPropertyChanged(NameOf(ResumenSeleccionado))
            CrearRemesaCommand.NotifyCanExecuteChanged()
            ' NestoAPI#896: el riesgo de lo que va a girar sigue a la selección.
            RecalcularResumenRiesgo()
        End If
    End Sub

    ' Nesto#419: el usuario liquidó efectos en el Extracto de Cliente. Actualizamos EN SITIO solo
    ' los efectos afectados (importe pendiente y el naranja de negativos), SIN recargar candidatos,
    ' para no perder las marcas que el usuario tuviera hechas. Un efecto saldado a 0 deja de ser
    ' candidato y se quita; el resto de la selección se conserva intacto.
    Public Sub SuscribirEfectosLiquidados(messenger As IMessenger)
        messenger.Register(Of EfectosLiquidadosMensaje)(Me,
            Sub(r, m) DespachadorUi.EnHiloUi(Sub() DirectCast(r, RemesasViewModel).AplicarEfectosLiquidados(m.Value)))
    End Sub

    Public Sub AplicarEfectosLiquidados(payload As EfectosLiquidadosPayload)
        If payload Is Nothing OrElse ListaCandidatos Is Nothing OrElse payload.NuevosImportesPendientes Is Nothing Then
            Return
        End If
        Dim huboCambios = False
        For Each par In payload.NuevosImportesPendientes
            Dim candidato = ListaCandidatos.FirstOrDefault(Function(c) c.Id = par.Key)
            If candidato Is Nothing Then
                Continue For
            End If
            If par.Value = 0D Then
                RemoveHandler candidato.PropertyChanged, AddressOf CandidatoCambiado
                ListaCandidatos.Remove(candidato)
            Else
                candidato.ImportePendiente = par.Value
            End If
            huboCambios = True
        Next
        ' El resaltado naranja depende de si el cliente sigue teniendo negativos; puede cambiar.
        For Each candidato In ListaCandidatos.Where(Function(c) String.Equals(If(c.Cliente?.Trim(), ""), payload.Cliente, StringComparison.Ordinal)).ToList()
            candidato.ClienteConNegativos = payload.ClienteSigueConNegativos
        Next
        If huboCambios Then
            OnPropertyChanged(NameOf(ImporteSeleccionado))
            OnPropertyChanged(NameOf(NumeroEfectosSeleccionados))
            OnPropertyChanged(NameOf(ResumenSeleccionado))
            CrearRemesaCommand?.NotifyCanExecuteChanged()
            RecalcularResumenRiesgo()
        End If
    End Sub

    ' Nesto#419: doble clic en un efecto (típicamente uno naranja, con negativos que liquidar) abre
    ' el Extracto de Cliente cargado con ese cliente, como pestaña en la misma región. Al liquidar
    ' allí, EfectosLiquidadosEvent actualiza este efecto en sitio (AplicarEfectosLiquidados).
    Public Sub AbrirExtractoCliente(candidatoSeleccionado As Object)
        Dim candidato = TryCast(candidatoSeleccionado, EfectoCandidatoModel)
        If candidato Is Nothing OrElse String.IsNullOrWhiteSpace(candidato.Cliente) OrElse _navegacion Is Nothing Then
            Return
        End If
        Dim parametros As New ParametrosNavegacion()
        parametros.Add("cliente", candidato.Cliente.Trim())
        _navegacion.RequestNavigate("MainRegion", "ExtractoClienteView", parametros)
    End Sub

    ' Detalle de los negativos por cliente para el aviso previo a crear la remesa (ajuste
    ' 17/08/26). Si el API falla o no hay detalle, el aviso sale igual con el código del
    ' cliente: cargar el detalle NUNCA puede impedir crear la remesa.
    Private Async Function ComponerDetalleNegativos(clientes As List(Of String)) As Task(Of String)
        Dim lineas As New List(Of String)
        For Each codigoCliente In clientes
            Dim detalleCliente As String = Nothing
            Try
                Dim negativos = Await _remesasService.LeerNegativosPendientes(codigoCliente)
                If negativos IsNot Nothing AndAlso negativos.Any() Then
                    detalleCliente = String.Join(vbCrLf, negativos.Select(
                        Function(n) $"    {codigoCliente}  {n.ImportePendiente:C}  {n.Concepto?.Trim()} ({n.Fecha:dd/MM/yyyy})"))
                End If
            Catch
                ' Best-effort: sin detalle se avisa igual.
            End Try
            lineas.Add(If(detalleCliente, $"    {codigoCliente} (sin detalle disponible)"))
        Next
        Return String.Join(vbCrLf, lineas)
    End Function

    ' NestoAPI#332: crear la remesa con los efectos marcados. El servidor revalida TODO
    ' (candidatos frescos, gating, neteo) y contabiliza; aquí solo confirmación y refresco.
    Public Async Function CrearRemesaAsync() As Task
        Dim seleccionados = ListaCandidatos.Where(Function(c) c.Seleccionado).ToList()
        If Not seleccionados.Any() Then
            Return
        End If

        ' Fallo 20/08/26 (caso real 3028653): un efecto retenido por el gating de entrega se
        ' puede FORZAR — el usuario marca la fila gris y confirma aquí; el servidor solo acepta
        ' los que su selector marca Forzable. Los no forzables (IBAN roto, estado bloqueado,
        ' envío DEVUELTO) se avisan ANTES de molestar con más diálogos.
        Dim noForzables = seleccionados.Where(Function(c) Not c.Preseleccionado AndAlso Not c.Forzable).ToList()
        If noForzables.Any() Then
            mensajeError = "Estos efectos están retenidos y NO se pueden forzar: " &
                String.Join("; ", noForzables.Select(Function(c) $"{c.Documento} ({c.Motivo})")) &
                ". Desmárquelos para crear la remesa."
            Return
        End If
        Dim forzables = seleccionados.Where(Function(c) Not c.Preseleccionado AndAlso c.Forzable).ToList()
        If forzables.Any() Then
            Dim detalleForzados = String.Join(vbCrLf,
                forzables.Select(Function(c) $"  • {c.Documento} de {c.Cliente}, {c.ImportePendiente:C}: {c.Motivo}"))
            Dim confirmarForzados As Boolean = False
            dialogService.ShowConfirmation("Forzar efectos retenidos",
                "Estos efectos están retenidos porque su envío no consta entregado:" & vbCrLf &
                detalleForzados & vbCrLf & vbCrLf &
                "¿Remesarlos al banco IGUALMENTE?",
                Sub(r) confirmarForzados = r.Result = ResultadoBoton.OK)
            If Not confirmarForzados Then
                mensajeError = "Remesa no creada. Desmarque los efectos retenidos o acepte el aviso para forzarlos."
                Return
            End If
        End If
        Dim efectosForzados As List(Of Integer) =
            If(forzables.Any(), forzables.Select(Function(c) c.Id).ToList(), Nothing)

        ' NestoAPI#380: la puerta de neteo INFORMA pero no obliga. Ajuste 17/08/26 (caso real
        ' 38429: señal de -162 € de un curso que se factura en septiembre + recibo de 119,79 €
        ' que SÍ debe ir al banco): el aviso muestra QUÉ es cada negativo para decidir con
        ' criterio, y decida lo que decida el usuario sobre liquidar, los recibos seleccionados
        ' tienen que poder remesarse — cancelar aquí significa "voy a liquidar primero", nunca
        ' "dejo recibos sin ir al banco".
        Dim aceptarClientesConNegativos As Boolean = False
        Dim clientesConNegativos = seleccionados.Where(Function(c) c.ClienteConNegativos) _
            .Select(Function(c) c.Cliente).Distinct().ToList()
        If clientesConNegativos.Any() Then
            Dim detalleNegativos As String = Await ComponerDetalleNegativos(clientesConNegativos)
            Dim continuarSinLiquidar As Boolean = False
            dialogService.ShowConfirmation("Clientes con movimientos negativos",
                "Estos clientes tienen movimientos negativos pendientes:" & vbCrLf &
                detalleNegativos & vbCrLf & vbCrLf &
                "Si continúa, los recibos seleccionados se remesarán al banco IGUALMENTE y los " &
                "negativos quedarán pendientes para liquidarlos cuando corresponda (doble clic " &
                "en el efecto naranja abre el Extracto de Cliente)." & vbCrLf & vbCrLf &
                "¿Crear la remesa SIN liquidar esos movimientos?",
                Sub(r) continuarSinLiquidar = r.Result = ResultadoBoton.OK)
            If Not continuarSinLiquidar Then
                mensajeError = "Remesa no creada. Liquide los negativos en el Extracto de Cliente " &
                    "(doble clic en el efecto naranja) y vuelva a pulsar Crear remesa; si no quiere " &
                    "liquidarlos, pulse Crear remesa y acepte el aviso: los recibos irán al banco igualmente."
                Return
            End If
            aceptarClientesConNegativos = True
        End If

        Dim importe = seleccionados.Sum(Function(c) c.ImportePendiente)
        ' NestoAPI#345: el modo de vencimientos forma parte de la confirmación, que el usuario
        ' vea exactamente qué va a pasar con las fechas de cargo.
        Dim textoVencimientos = If(RespetarVencimientos,
            "respetando el vencimiento original de cada efecto (un cargo al banco por fecha)",
            $"con fecha de cargo {FechaCargo:dd/MM/yyyy} para todos los efectos")
        Dim confirmado As Boolean = False
        dialogService.ShowConfirmation("Crear remesa",
            $"¿Crear la remesa con {seleccionados.Count} efectos por un total de {importe:C} al banco {BancoRemesa}, {textoVencimientos}?",
            Sub(r) confirmado = r.Result = ResultadoBoton.OK)
        If Not confirmado Then
            Return
        End If

        Dim numeroCreado As Integer = 0
        Try
            estaOcupado = True
            Dim resultado = Await _remesasService.CrearRemesa(empresaActual, BancoRemesa,
                seleccionados.Select(Function(c) c.Id).ToList(),
                RespetarVencimientos, FechaCargo, FechaSeleccionHasta, aceptarClientesConNegativos,
                efectosForzados)
            numeroCreado = resultado.NumeroRemesa
            mensajeError = $"Remesa {resultado.NumeroRemesa} creada: {resultado.NumeroEfectos} efectos, {resultado.Importe:C}"
            ' Refrescar: la remesa nueva aparece en la lista y los efectos salen de candidatos
            Await CargarRemesasAsync(numRemesas)
            Await CargarCandidatosAsync()
        Catch ex As Exception
            mensajeError = ex.Message
        Finally
            estaOcupado = False
        End Try

        ' NestoAPI#353: ofrecer imprimir el informe nada más crear la remesa.
        If numeroCreado > 0 Then
            Dim imprimir As Boolean = False
            dialogService.ShowConfirmation("Imprimir remesa",
                $"¿Desea imprimir la remesa {numeroCreado}?",
                Sub(r) imprimir = r.Result = ResultadoBoton.OK)
            If imprimir Then
                Await ImprimirRemesaAsync(numeroCreado)
            End If
        End If
    End Function

    ' NestoAPI#353: descarga el informe de la remesa (QuestPDF en el backend) y lo abre.
    ' La acción de abrir es sustituible para que los tests no lancen un visor de PDF real.
    Public Async Function ImprimirRemesaAsync(remesa As Integer) As Task
        Try
            estaOcupado = True
            Dim pdf As Byte() = Await _remesasService.DescargarInformeRemesaPdf(empresaActual, remesa)
            Dim fichero As String = IO.Path.Combine(IO.Path.GetTempPath(), $"Remesa_{remesa}.pdf")
            IO.File.WriteAllBytes(fichero, pdf)
            AbrirFicheroAccion.Invoke(fichero)
        Catch ex As Exception
            mensajeError = $"No se ha podido imprimir la remesa {remesa}: {ex.Message}"
        Finally
            estaOcupado = False
        End Try
    End Function

    Public Property AbrirFicheroAccion As Action(Of String) = AddressOf AbrirConShell
    Private Shared Sub AbrirConShell(ruta As String)
        Dim unused = System.Diagnostics.Process.Start(New System.Diagnostics.ProcessStartInfo(ruta) With {
            .UseShellExecute = True
        })
    End Sub

    ' Nesto#340 Fase 1C.14 slice 2: sustituye la lectura EF de DbContext.Remesas.
    ' top = numRemesas en la carga normal; Nothing = todas (botón "Ver Todas").
    Public Async Function CargarRemesasAsync(top As Integer?) As Task
        Try
            Dim remesas = Await _remesasService.LeerRemesas(empresaActual, top)
            listaRemesas = New ObservableCollection(Of RemesaModel)(remesas)
            remesaActual = listaRemesas.FirstOrDefault
            ' NestoAPI#332: banco por defecto para crear remesa = el de la última remesa
            If String.IsNullOrWhiteSpace(BancoRemesa) Then
                BancoRemesa = listaRemesas.FirstOrDefault()?.Banco
            End If
        Catch ex As Exception
            mensajeError = $"No se han podido cargar las remesas: {ex.Message}"
        End Try
    End Function


#Region "Propiedades"

    Private _titulo As String
    Public Property Titulo As String
        Get
            Return _titulo
        End Get
        Set(value As String)
            SetProperty(_titulo, value)
        End Set
    End Property

    'Private Property app As IPublicClientApplication
    Private Property InteractiveBrowserCredential As InteractiveBrowserCredential
    Private Property configuracion As IConfiguracion

    Private Property _listaEmpresas As ObservableCollection(Of EmpresaModel)
    Public Property listaEmpresas As ObservableCollection(Of EmpresaModel)
        Get
            Return _listaEmpresas
        End Get
        Set(value As ObservableCollection(Of EmpresaModel))
            _listaEmpresas = value
            OnPropertyChanged("listaEmpresas")
        End Set
    End Property

    Private Property _empresaActual As String
    Public Property empresaActual As String
        Get
            Return _empresaActual
        End Get
        Set(value As String)
            _empresaActual = value
            ' Nesto#340 Fase 1C.14 slices 2 y 4: remesas e impagados por API (fire-and-forget;
            ' el error queda en mensajeError).
            CargarRemesasAsync(numRemesas)
            blnPuedeVerTodasLasRemesas = True
            CargarImpagadosAsync(numRemesas)
            OnPropertyChanged("empresaActual")
        End Set
    End Property

    ' Nesto#340 Fase 1C.14 slice 2: POCO del API en vez de la entidad EF Remesas.
    Private Property _remesaActual As RemesaModel
    Public Property remesaActual As RemesaModel
        Get
            Return _remesaActual
        End Get
        Set(value As RemesaModel)
            _remesaActual = value
            If IsNothing(remesaActual) Then
                listaMovimientos = Nothing
            Else
                ' Nesto#340 Fase 1C.14 slice 3: los movimientos se leen del API (fire-and-forget;
                ' el error queda en mensajeError).
                CargarMovimientosAsync(remesaActual.Numero)
            End If
            ImprimirRemesaCommand?.NotifyCanExecuteChanged()
            OnPropertyChanged("remesaActual")
        End Set
    End Property

    Private Property _contenidoFichero As Xml.Linq.XDocument
    Public Property contenidoFichero As Xml.Linq.XDocument
        Get
            Return _contenidoFichero
        End Get
        Set(value As Xml.Linq.XDocument)
            _contenidoFichero = value
            OnPropertyChanged("contenidoFichero")
        End Set
    End Property

    Private Property _mensajeError As String
    Public Property mensajeError As String
        Get
            Return _mensajeError
        End Get
        Set(value As String)
            _mensajeError = value
            OnPropertyChanged("mensajeError")
        End Set
    End Property

    Private Property _listaRemesas As ObservableCollection(Of RemesaModel)
    Public Property listaRemesas As ObservableCollection(Of RemesaModel)
        Get
            Return _listaRemesas
        End Get
        Set(value As ObservableCollection(Of RemesaModel))
            _listaRemesas = value
            OnPropertyChanged("listaRemesas")
        End Set
    End Property

    Private Property _listaMovimientos As ObservableCollection(Of MovimientoRemesaModel)
    Public Property listaMovimientos As ObservableCollection(Of MovimientoRemesaModel)
        Get
            Return _listaMovimientos
        End Get
        Set(value As ObservableCollection(Of MovimientoRemesaModel))
            _listaMovimientos = value
            OnPropertyChanged("listaMovimientos")
        End Set
    End Property

    Private Property _pestañaSeleccionada As TabItem
    Public Property PestañaSeleccionada As TabItem
        Get
            Return _pestañaSeleccionada
        End Get
        Set(value As TabItem)
            SetProperty(_pestañaSeleccionada, value)
            If _pestañaSeleccionada.Header = "Impagados" AndAlso String.IsNullOrEmpty(usuarioTareas) Then
                usuarioTareas = configuracion.LeerParametroSync(empresaActual, "UsuarioAvisoImpagadoDefecto")
                OnPropertyChanged(NameOf(usuarioTareas))
            End If
            ' Nesto#424: Cartera viva es ahora la primera pestaña; al entrar (incluida la
            ' apertura de la ventana) se cargan los candidatos solos si aún no hay lista.
            If _pestañaSeleccionada.Header = "Cartera viva" AndAlso
                (ListaCandidatos Is Nothing OrElse Not ListaCandidatos.Any) Then
                Dim unused = CargarCandidatosAsync()
            End If
        End Set
    End Property

    Private Property _listaImpagados As ObservableCollection(Of impagado)
    Public Property listaImpagados As ObservableCollection(Of impagado)
        Get
            Return _listaImpagados
        End Get
        Set(value As ObservableCollection(Of impagado))
            _listaImpagados = value
            OnPropertyChanged("listaImpagados")
        End Set
    End Property

    ' Nesto#340 Fase 1C.14 slice 5: POCO del API en vez de la entidad EF ExtractoCliente.
    Private Property _listaImpagadosDetalle As ObservableCollection(Of MovimientoRemesaModel)
    Public Property listaImpagadosDetalle As ObservableCollection(Of MovimientoRemesaModel)
        Get
            Return _listaImpagadosDetalle
        End Get
        Set(value As ObservableCollection(Of MovimientoRemesaModel))
            _listaImpagadosDetalle = value
            OnPropertyChanged("listaImpagadosDetalle")
        End Set
    End Property

    ' NestoAPI#332: pestaña Crear Remesa
    Private _listaCandidatos As ObservableCollection(Of EfectoCandidatoModel) = New ObservableCollection(Of EfectoCandidatoModel)
    Public Property ListaCandidatos As ObservableCollection(Of EfectoCandidatoModel)
        Get
            Return _listaCandidatos
        End Get
        Set(value As ObservableCollection(Of EfectoCandidatoModel))
            _listaCandidatos = value
            OnPropertyChanged(NameOf(ListaCandidatos))
            OnPropertyChanged(NameOf(ImporteSeleccionado))
            OnPropertyChanged(NameOf(NumeroEfectosSeleccionados))
            OnPropertyChanged(NameOf(ResumenSeleccionado))
            CrearRemesaCommand?.NotifyCanExecuteChanged()
        End Set
    End Property

    Public ReadOnly Property ImporteSeleccionado As Decimal
        Get
            Return If(ListaCandidatos?.Where(Function(c) c.Seleccionado).Sum(Function(c) c.ImportePendiente), 0D)
        End Get
    End Property

    Public ReadOnly Property NumeroEfectosSeleccionados As Integer
        Get
            Return If(ListaCandidatos Is Nothing, 0, ListaCandidatos.Where(Function(c) c.Seleccionado).Count())
        End Get
    End Property

    ' Resumen de la selección como texto plano copiable (Ctrl+C / botón derecho): el XAML lo
    ' bindea a un TextBox de solo lectura para poder seleccionar y copiar el importe total.
    Public ReadOnly Property ResumenSeleccionado As String
        Get
            Return $"{NumeroEfectosSeleccionados} efectos, {ImporteSeleccionado:c}"
        End Get
    End Property

    Private _bancoRemesa As String
    Public Property BancoRemesa As String
        Get
            Return _bancoRemesa
        End Get
        Set(value As String)
            Dim unused = SetProperty(_bancoRemesa, value)
        End Set
    End Property

    ' NestoAPI#345: hasta qué VENCIMIENTO se cargan candidatos. Default local = siguiente día
    ' laborable (sin festivos); la propuesta del SERVIDOR (con DiasAntelacionRemesa y festivos)
    ' la refina en cuanto responde InicializarFechaSeleccionAsync.
    Private _fechaSeleccionInicializada As Boolean
    Private _fechaSeleccionHasta As Date = ProximoDiaLaborable(Today.AddDays(1))
    Public Property FechaSeleccionHasta As Date
        Get
            Return _fechaSeleccionHasta
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaSeleccionHasta, value)
        End Set
    End Property

    ' Fallback local sin festivos (solo salta fines de semana): el servidor manda cuando responde.
    Private Shared Function ProximoDiaLaborable(fecha As Date) As Date
        While fecha.DayOfWeek = DayOfWeek.Saturday OrElse fecha.DayOfWeek = DayOfWeek.Sunday
            fecha = fecha.AddDays(1)
        End While
        Return fecha
    End Function

    ' NestoAPI#345: pide al servidor la fecha propuesta (hoy + DiasAntelacionRemesa del usuario,
    ' saltando fines de semana y festivos). Solo la primera vez; si falla, queda el fallback local.
    Public Async Function InicializarFechaSeleccionAsync() As Task
        If _fechaSeleccionInicializada Then
            Return
        End If
        Try
            FechaSeleccionHasta = Await _remesasService.LeerFechaCargoPropuesta()
        Catch
            ' El fallback local (siguiente laborable) ya está puesto
        End Try
        _fechaSeleccionInicializada = True
    End Function

    ' NestoAPI#345: True (DEFAULT, criterio Carlos 22/07) = cada efecto conserva su vencimiento
    ' original (un cargo por fecha, suelo hoy); False = todos los efectos a FechaCargo.
    Private _respetarVencimientos As Boolean = True
    Public Property RespetarVencimientos As Boolean
        Get
            Return _respetarVencimientos
        End Get
        Set(value As Boolean)
            If SetProperty(_respetarVencimientos, value) Then
                OnPropertyChanged(NameOf(ForzarFechaUnica))
            End If
        End Set
    End Property

    ' Espejo de RespetarVencimientos para el par de RadioButtons del XAML (sin converters).
    Public Property ForzarFechaUnica As Boolean
        Get
            Return Not RespetarVencimientos
        End Get
        Set(value As Boolean)
            RespetarVencimientos = Not value
        End Set
    End Property

    ' NestoAPI#345: fecha de cargo (default hoy; el servidor no admite fechas pasadas).
    Private _fechaCargo As Date = Today
    Public Property FechaCargo As Date
        Get
            Return _fechaCargo
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaCargo, value)
        End Set
    End Property

    Public Property CargarCandidatosCommand As RelayCommand
    Public Property CrearRemesaCommand As RelayCommand
    Public Property MarcarTodosCommand As RelayCommand
    Public Property DesmarcarTodosCommand As RelayCommand
    ' NestoAPI#353: imprimir el informe de cualquier remesa desde la pestaña del listado.
    Public Property ImprimirRemesaCommand As RelayCommand
    Private Function CanImprimirRemesa() As Boolean
        Return remesaActual IsNot Nothing
    End Function
    Private Async Sub OnImprimirRemesa()
        Await ImprimirRemesaAsync(remesaActual.Numero)
    End Sub

    Private Async Sub OnCargarCandidatos()
        Await CargarCandidatosAsync()
    End Sub

    ' Marcar todos respeta las retenciones del servidor: solo marca los preseleccionados (los
    ' grises retenidos por el gating se pueden marcar uno a uno, como decisión consciente).
    ' Desmarcar todos desmarca TODO, para empezar de cero y elegir unos pocos.
    Private Sub OnMarcarTodos()
        If ListaCandidatos Is Nothing Then
            Return
        End If
        For Each candidato In ListaCandidatos.Where(Function(c) c.Preseleccionado)
            candidato.Seleccionado = True
        Next
    End Sub
    Private Sub OnDesmarcarTodos()
        If ListaCandidatos Is Nothing Then
            Return
        End If
        For Each candidato In ListaCandidatos
            candidato.Seleccionado = False
        Next
    End Sub
    Private Function CanCrearRemesa() As Boolean
        Return NumeroEfectosSeleccionados > 0 AndAlso Not String.IsNullOrWhiteSpace(BancoRemesa)
    End Function
    Private Async Sub OnCrearRemesa()
        Await CrearRemesaAsync()
    End Sub

    Private Property _impagadoActual As impagado
    Public Property impagadoActual As impagado
        Get
            Return _impagadoActual
        End Get
        Set(value As impagado)
            _impagadoActual = value
            If IsNothing(impagadoActual) Then
                listaImpagadosDetalle = Nothing
            Else
                ' Nesto#340 Fase 1C.14 slice 5: el detalle se lee del API (fire-and-forget;
                ' el error queda en mensajeError).
                CargarMovimientosImpagadoAsync(impagadoActual.asiento)
            End If
            OnPropertyChanged("impagadoActual")
        End Set
    End Property

    Private Property _usuarioTareas As String
    Public Property usuarioTareas As String
        Get
            Return _usuarioTareas
        End Get
        Set(value As String)
            SetProperty(_usuarioTareas, value)
        End Set
    End Property

    Private Property _listaTiposRemesa As ObservableCollection(Of tipoRemesa)
    Public Property listaTiposRemesa As ObservableCollection(Of tipoRemesa)
        Get
            Return _listaTiposRemesa
        End Get
        Set(value As ObservableCollection(Of tipoRemesa))
            _listaTiposRemesa = value
            'OnPropertyChanged("listaTiposRemesa")
        End Set
    End Property

    Private Property _tipoRemesaActual As tipoRemesa
    Public Property tipoRemesaActual As tipoRemesa
        Get
            Return _tipoRemesaActual
        End Get
        Set(value As tipoRemesa)
            _tipoRemesaActual = value
            OnPropertyChanged("tipoRemesaActual")
        End Set
    End Property

    Private Property _fechaCobro As Date
    Public Property fechaCobro As Date
        Get
            Return _fechaCobro
        End Get
        Set(value As Date)
            _fechaCobro = value
            OnPropertyChanged("fechaCobro")
        End Set
    End Property

    Private _estaOcupado As Boolean = False
    Public Property estaOcupado As Boolean
        Get
            Return _estaOcupado
        End Get
        Set(ByVal value As Boolean)
            _estaOcupado = value
            OnPropertyChanged("estaOcupado")
        End Set
    End Property

#End Region

#Region "Comandos"

    Private _cmdCrearFicheroRemesa As ICommand
    Public ReadOnly Property cmdCrearFicheroRemesa() As ICommand
        Get
            If _cmdCrearFicheroRemesa Is Nothing Then
                _cmdCrearFicheroRemesa = ComandosReevaluables.Crear(AddressOf CrearFicheroRemesa, AddressOf CanCrearFicheroRemesa)
            End If
            Return _cmdCrearFicheroRemesa
        End Get
    End Property
    Private Function CanCrearFicheroRemesa(ByVal param As Object) As Boolean
        Return Not remesaActual Is Nothing
    End Function
    Private Async Sub CrearFicheroRemesa(ByVal param As Object)
        Dim codigo As String
        codigo = tipoRemesaActual.id
        Dim nombreFichero As String = Await configuracion.leerParametro(empresaActual, Parametros.Claves.PathNorma19) + CStr(remesaActual.Numero) + ".xml"
        Try
            mensajeError = "Generando fichero..."
            estaOcupado = True
            ' Nesto#340 Fase 1C.14 slice 6: el XML SEPA lo genera el servidor (único call
            ' site del SP prdCrearRemesaIso20022); aquí solo se guarda y se copia al portapapeles.
            contenidoFichero = Await GenerarContenidoFicheroRemesa(codigo)
            contenidoFichero.Save(nombreFichero)
            Dim listaClipboard As StringCollection
            If Clipboard.ContainsFileDropList Then
                listaClipboard = Clipboard.GetFileDropList()
            Else
                listaClipboard = New StringCollection
            End If

            listaClipboard.Add(nombreFichero)
            Clipboard.SetFileDropList(listaClipboard)
            mensajeError = "Fichero " + nombreFichero + " creado correctamente (copiado al portapapeles)"
        Catch ex As Exception
            If IsNothing(ex.InnerException) Then
                mensajeError = ex.Message
            Else
                mensajeError = ex.InnerException.Message
            End If
        Finally
            estaOcupado = False
        End Try
    End Sub

    Private _cmdLeerFicheroImpagado As ICommand
    Public ReadOnly Property cmdLeerFicheroImpagado() As ICommand
        Get
            If _cmdLeerFicheroImpagado Is Nothing Then
                _cmdLeerFicheroImpagado = ComandosReevaluables.Crear(AddressOf LeerFicheroImpagado, AddressOf CanLeerFicheroImpagado)
            End If
            Return _cmdLeerFicheroImpagado
        End Get
    End Property
    Private Function CanLeerFicheroImpagado(ByVal param As Object) As Boolean
        Return True
    End Function
    Private Async Sub LeerFicheroImpagado(ByVal param As Object)
        Dim elegirFichero = New OpenFileDialog
        elegirFichero.Filter = "xml files (*.xml)|*.xml|All files (*.*)|*.*"
        elegirFichero.FilterIndex = 1
        elegirFichero.RestoreDirectory = True
        elegirFichero.InitialDirectory = Await configuracion.leerParametro(empresaActual, "PathDefectoImpagados")

        If elegirFichero.ShowDialog() Then
            Try
                contenidoFichero = XDocument.Load(elegirFichero.FileName)
                estaOcupado = True
                mensajeError = "Contabilizando..."
                ' Nesto#340 Fase 1C.14 slice 7: contabiliza el servidor (único call site del
                ' SP prdContabilizarImpagadosSepa).
                Await _remesasService.ContabilizarImpagados(contenidoFichero.ToString)
                mensajeError = "Impagados contabilizados correctamente"
            Catch ex As Exception
                If IsNothing(ex.InnerException) Then
                    mensajeError = ex.Message
                Else
                    mensajeError = ex.InnerException.Message
                End If
            Finally
                estaOcupado = False
            End Try
        End If

        ' Nesto#340 Fase 1C.14 slice 4: recarga por API tras contabilizar (selecciona el
        ' primer asiento dentro; antes usaba .First, que petaba con la lista vacía).
        Await CargarImpagadosAsync(numRemesas)

    End Sub

    Private _cmdVerTodasLasRemesas As ICommand
    Public ReadOnly Property cmdVerTodasLasRemesas() As ICommand
        Get
            If _cmdVerTodasLasRemesas Is Nothing Then
                _cmdVerTodasLasRemesas = ComandosReevaluables.Crear(AddressOf VerTodasLasRemesas, AddressOf CanVerTodasLasRemesas)
            End If
            Return _cmdVerTodasLasRemesas
        End Get
    End Property
    Private Function CanVerTodasLasRemesas(ByVal param As Object) As Boolean
        Return blnPuedeVerTodasLasRemesas
    End Function
    Private Sub VerTodasLasRemesas(ByVal param As Object)
        ' Nesto#340 Fase 1C.14 slice 2: sin top = todas las remesas, por API.
        CargarRemesasAsync(Nothing)
        blnPuedeVerTodasLasRemesas = False
    End Sub

    ' Nesto#340 Fase 1C.14 slice 8: eliminado el comando muerto cmdCrearTareasOutlook (llevaba
    ' años comentado; su sustituto es CrearTareasPlannerCommand) y su botón inerte del XAML.

    Public Property CrearTareasPlannerCommand As RelayCommand
    Private Function CanCrearTareasPlanner() As Boolean
        Return True
    End Function
    Private Async Sub OnCrearTareasPlanner()
        Const MAX_CHECKLIST_ITEMS As Integer = 20
        Dim p As New ParametrosDialogo
        Dim continuar As Boolean = False
        p.Add("message", "¿Desea crear las tareas en Planner?")
        dialogService.ShowDialog("ConfirmationDialog", p, Sub(r)
                                                              If r.Result = ResultadoBoton.OK Then
                                                                  continuar = True
                                                              End If
                                                          End Sub)

        If Not continuar Then
            Return
        End If
        Dim planId = Constantes.Planner.GestionCobro.PLAN_ID
        Dim bucketId = Constantes.Planner.GestionCobro.BUCKET_PENDIENTES
        Dim scopes = {"User.Read.All", "Group.ReadWrite.All"}
        Dim graphClient As New GraphServiceClient(InteractiveBrowserCredential, scopes)

        Dim cts As New System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2))
        Dim users As Microsoft.Graph.IGraphServiceUsersCollectionPage
        Try
            users = Await graphClient.Users.Request().GetAsync(cts.Token)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse
                                    TypeOf ex Is Azure.Identity.AuthenticationFailedException
            mensajeError = "No se han concedido los permisos de Office o se ha agotado el tiempo de espera"
            Return
        End Try

        Dim usuarios As String() = usuarioTareas.Split(New Char() {";"c})
        Dim usuariosAsignar As New List(Of String)
        For Each usuario In usuarios
            Dim usuarioAsignar = users.FirstOrDefault(Function(c) c.Mail = usuario.Trim).Id
            If Not String.IsNullOrEmpty(usuarioAsignar) Then
                usuariosAsignar.Add(usuarioAsignar)
            End If
        Next

        Dim tareasBucket = Await graphClient.Planner.Buckets(bucketId).Tasks.Request().GetAsync(cts.Token)

        ' Nesto#340 Fase 1C.14 slice 8: los datos (efectos + cliente) vienen del API, no de EF.
        Dim impagados As List(Of TareaImpagadoModel)
        Try
            impagados = Await _remesasService.LeerTareasImpagado(empresaActual, impagadoActual.asiento)
        Catch ex As Exception
            mensajeError = ex.Message
            Return
        End Try

        Dim plannerTask As PlannerTask

        Try
            For Each impagado In impagados
                Dim asignadas = New PlannerAssignments
                For Each usuario In usuariosAsignar
                    asignadas.AddAssignee(usuario)
                Next
                asignadas.ODataType = Nothing

                Dim tituloTarea = String.Format("Impagados cliente {0}", impagado.Cliente)

                Dim detallesAntiguos As PlannerTaskDetails = Nothing

                If tareasBucket.Any(Function(t) t.Title = tituloTarea) Then
                    plannerTask = tareasBucket.First(Function(t) t.Title = tituloTarea)
                    detallesAntiguos = Await graphClient.Planner.Tasks(plannerTask.Id).Details.Request().GetAsync()
                    If plannerTask.PercentComplete = 100 Then
                        Dim nuevaTask As New PlannerTask With {
                            .PercentComplete = 50, ' en curso
                            .DueDateTime = DateTime.Today
                        }
                        Await graphClient.Planner.Tasks(plannerTask.Id).Request().Header("Prefer", "return=representation").Header("If-Match", plannerTask.GetEtag).UpdateAsync(nuevaTask)
                    Else
                        Dim nuevaTask As New PlannerTask With {
                            .DueDateTime = DateTime.Today
                        }
                        Await graphClient.Planner.Tasks(plannerTask.Id).Request().Header("Prefer", "return=representation").Header("If-Match", plannerTask.GetEtag).UpdateAsync(nuevaTask)
                    End If
                Else
                    plannerTask = New PlannerTask With
                    {
                        .PlanId = planId,
                        .BucketId = bucketId,
                        .Title = tituloTarea,
                        .Assignments = asignadas
                    }
                End If

                Dim elementoCheckList As String = String.Format("Fecha {0}, importe {1} (más gastos). {2}.",
                        impagado.Fecha.ToShortDateString, FormatCurrency(impagado.Importe), impagado.Concepto)
                Dim detalles As PlannerTaskDetails = New PlannerTaskDetails()
                detalles.Checklist = New PlannerChecklistItems()
                detalles.Checklist.AddChecklistItem(Left(elementoCheckList, 100))
                detalles.Checklist.ODataType = Nothing

                'If detallesAntiguos.Checklist?.Count >= MAX_CHECKLIST_ITEMS Then
                '    Dim elementoEliminar = detallesAntiguos.Checklist.Where(Function(c) c.Value.IsChecked).OrderBy(Function(c) c.Value.LastModifiedDateTime).First
                '    detallesAntiguos.Checklist.AdditionalData.Remove(elementoEliminar.Key)
                'End If

                If IsNothing(detallesAntiguos) Then
                    Dim descripcion As String = String.Format("Llamar al cliente {0}/{1}. Vendedor: {2}. {3} en  {4}. Ruta: {5}. Empresa: {6}.",
                            impagado.Cliente, impagado.Contacto, impagado.Vendedor, impagado.NombreCliente, impagado.Direccion, impagado.Ruta, impagado.NombreEmpresa)
                    ' Carlos 23/12/26: cómo se avisó antes de girar (llamada, WhatsApp, correo estándar) y las notas, para que
                    ' quien recibe la tarea lo lea en el correo de Planner.
                    detalles.Description = TareaImpagadoModel.DescripcionConAviso(descripcion, impagado.TextoAvisoTarea())
                    detalles.PreviewType = PlannerPreviewType.Checklist
                    plannerTask.Details = detalles
                Else
                    ' La tarea del cliente ya existía (otro recibo suyo): el aviso de este se añade al final de su descripción.
                    Dim conAviso = TareaImpagadoModel.DescripcionConAviso(detallesAntiguos.Description, impagado.TextoAvisoTarea())
                    If conAviso <> detallesAntiguos.Description Then
                        detalles.Description = conAviso
                    End If
                End If

                If String.IsNullOrEmpty(plannerTask.Id) Then
                    plannerTask = Await graphClient.Planner.Tasks.Request().AddAsync(plannerTask)
                    tareasBucket.Add(plannerTask)
                Else
                    Await graphClient.Planner.Tasks(plannerTask.Id).Details.Request().Header("If-Match", detallesAntiguos.GetEtag).UpdateAsync(detalles)
                End If
            Next
            mensajeError = "Tareas del asiento " + CStr(impagadoActual.asiento) + " creadas correctamente"
        Catch ex As Exception
            If IsNothing(ex.InnerException) Then
                mensajeError = ex.Message
            Else
                mensajeError = ex.InnerException.Message
            End If
        End Try

    End Sub

#End Region

#Region "Funciones Auxiliares"
    ' Nesto#340 Fase 1C.14 slice 6: pide el XML SEPA al servidor y lo parsea (si el contenido
    ' no es XML válido, lanza y el comando muestra el error). Separado del comando para poder
    ' testearlo sin fichero ni portapapeles.
    Public Async Function GenerarContenidoFicheroRemesa(codigo As String) As Task(Of XDocument)
        Dim contenido As String = Await _remesasService.CrearFicheroRemesa(remesaActual.Numero, codigo, fechaCobro)
        Return XDocument.Parse(contenido)
    End Function
#End Region

End Class

Public Class impagado
    Public Sub New()

    End Sub

    Private Property _asiento As Integer
    Public Property asiento As Integer
        Get
            Return _asiento
        End Get
        Set(value As Integer)
            _asiento = value
        End Set
    End Property

    Private Property _fecha As Date
    Public Property fecha As Date
        Get
            Return _fecha
        End Get
        Set(value As Date)
            _fecha = value
        End Set
    End Property

    Private Property _cuenta As Integer
    Public Property cuenta As Integer
        Get
            Return _cuenta
        End Get
        Set(value As Integer)
            _cuenta = value
        End Set
    End Property

End Class


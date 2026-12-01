Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Globalization
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Services

''' <summary>
''' NestoAPI#727 y sugerencia 1522 (fin de mes de noviembre, 30/11/26; Alfredo, Facturación: «ver los pedidos agrupados antes de
''' facturar, para cambiar plazos de pago y lo que haga falta»). Pantalla «Facturar fin de mes»:
''' 1. Al abrir pide la VISTA PREVIA de las dos empresas (la 1 y la 3, en la misma pasada) y enseña los grupos (una factura cada
'''    uno) con sus pedidos y albaranes. No se factura nada hasta pulsar «Facturar» y confirmar.
''' 2. Cada grupo con su casilla (marcada por defecto), «Excluir el cliente» (va en ClientesExcluidos) y, en el cliente con varios
'''    contactos, «Juntar todos sus contactos en una factura» (PUT …/FinDeMes/Clientes/{cliente} y se vuelve a pedir la previa).
''' 3. Plazo legal de 60 días: el grupo que lo supera no se marca solo; hay que aceptarlo con su casilla y se manda en
'''    PlazoLegalAceptado, con una confirmación que los enumera.
''' 4. Al facturar, una llamada por empresa con GruposConfirmados (Clave y Huella de la previa); los facturados salen de la lista
'''    y, si alguna huella ha cambiado, se dice y se pide «Actualizar».
''' Solo Administración, Facturación, Dirección e Informática.
''' </summary>
Public Class FacturarFinDeMesDialogViewModel
    Inherits DialogoNestoBase

    Public Const NOMBRE As String = "FacturarFinDeMesDialog"
    Public Const TITULO As String = "Facturar fin de mes"
    Public Const TODAS_LAS_EMPRESAS As String = "(Todas)"
    ''' <summary>El código que la API (rama del plazo legal) pone al grupo que supera y no viene aceptado.</summary>
    Public Const CODIGO_PLAZO_LEGAL_SIN_ACEPTAR As String = "PLAZO_LEGAL_SIN_ACEPTAR"

    ''' <summary>Facturación, 30/11/26: la 1 y la 3 (Global, la espejo) van en la misma pasada. La API no tiene «todas»: una llamada por empresa.</summary>
    Public Shared ReadOnly EmpresasFinDeMes As IReadOnlyList(Of String) = New List(Of String) From {
        Constantes.Empresas.EMPRESA_DEFECTO.Trim(),
        Constantes.Empresas.EMPRESA_ESPEJO.Trim()
    }

    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly servicioFacturacion As IServicioFacturacionRutas
    Private ReadOnly abridorPedidos As IAbridorPedidos
    Private ReadOnly _clientesExcluidos As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Public Sub New(configuracion As IConfiguracion, dialogService As IServicioDialogos, servicioFacturacion As IServicioFacturacionRutas,
                   abridorPedidos As IAbridorPedidos)
        Me.dialogService = dialogService
        Me.servicioFacturacion = servicioFacturacion
        Me.abridorPedidos = abridorPedidos

        Title = TITULO
        PuedeFacturarFinDeMes = TienePermiso(configuracion)
        _fechaCorte = FechaCortePorDefecto(Date.Today)

        Grupos = New ObservableCollection(Of GrupoFinDeMesFila)()
        GruposVisibles = New ObservableCollection(Of GrupoFinDeMesFila)()
        SaltadosPrevia = New ObservableCollection(Of ClienteFinDeMesSaltadoDTO)()
        ErroresPrevia = New ObservableCollection(Of ErrorFinDeMesDTO)()
        AvisosPrevia = New ObservableCollection(Of String)()
        Facturas = New ObservableCollection(Of FacturaFinDeMesDTO)()
        Saltados = New ObservableCollection(Of ClienteFinDeMesSaltadoDTO)()
        Errores = New ObservableCollection(Of ErrorFinDeMesDTO)()
        AvisosResultado = New ObservableCollection(Of String)()
        FiltrosEmpresa = New List(Of String) From {TODAS_LAS_EMPRESAS}
        FiltrosEmpresa.AddRange(EmpresasFinDeMes)
        _filtroEmpresa = TODAS_LAS_EMPRESAS

        ActualizarCommand = New AsyncRelayCommand(AddressOf ActualizarAsync, AddressOf CanActualizar)
        FacturarFinDeMesCommand = New AsyncRelayCommand(AddressOf FacturarFinDeMesAsync, AddressOf CanFacturarFinDeMes)
        CambiarModoContactosCommand = New AsyncRelayCommand(Of GrupoFinDeMesFila)(AddressOf CambiarModoContactosAsync, AddressOf CanCambiarModoContactos)
        ExcluirClienteCommand = New RelayCommand(Of GrupoFinDeMesFila)(AddressOf CambiarExclusionCliente, Function(f) f IsNot Nothing AndAlso Not Ocupado)
        AbrirPedidoCommand = New RelayCommand(Of Object)(AddressOf AbrirPedido)
        MarcarTodosCommand = New RelayCommand(Sub() MarcarVisibles(True), Function() Not Ocupado)
        DesmarcarTodosCommand = New RelayCommand(Sub() MarcarVisibles(False), Function() Not Ocupado)
        CerrarCommand = New RelayCommand(Sub() RaiseRequestClose(ResultadoBoton.Cancel))
    End Sub

    ''' <summary>Los mismos grupos que exige la API (si no, 403).</summary>
    Public Shared Function TienePermiso(configuracion As IConfiguracion) As Boolean
        If configuracion Is Nothing Then
            Return False
        End If
        Return configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) OrElse
            configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.FACTURACION) OrElse
            configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) OrElse
            configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA)
    End Function

    ''' <summary>
    ''' La fecha de corte por defecto: hoy (la misma que pone la API si no se le manda ninguna). El fin de mes se hace el
    ''' último día laborable del mes (Carlos, 30/10/26).
    ''' </summary>
    Public Shared Function FechaCortePorDefecto(hoy As Date) As Date
        Return hoy.Date
    End Function

    Public Overrides Function CanCloseDialog() As Boolean
        Return Not Ocupado
    End Function

    ''' <summary>Al abrir, la vista previa (nada se factura todavía).</summary>
    Public Overrides Sub OnDialogOpened(parameters As ParametrosDialogo)
        If PuedeFacturarFinDeMes AndAlso ActualizarCommand.CanExecute(Nothing) Then
            ActualizarCommand.Execute(Nothing)
        End If
    End Sub

#Region "Propiedades"

    Public ReadOnly Property PuedeFacturarFinDeMes As Boolean

    Private _fechaCorte As Date?
    Public Property FechaCorte As Date?
        Get
            Return _fechaCorte
        End Get
        Set(value As Date?)
            If SetProperty(_fechaCorte, value) Then
                If PreviaCargada Then
                    PreviaDesactualizada = True
                End If
                NotificarComandos()
            End If
        End Set
    End Property

    ''' <summary>Hasta hoy: la API no admite una fecha de corte posterior.</summary>
    Public ReadOnly Property FechaMaxima As Date
        Get
            Return Date.Today
        End Get
    End Property

    ''' <summary>La fecha de corte con la que se pidió la previa que se ve (la que se manda al facturar).</summary>
    Public Property FechaCortePrevia As Date?

    Private _previaCargada As Boolean
    Public Property PreviaCargada As Boolean
        Get
            Return _previaCargada
        End Get
        Private Set(value As Boolean)
            If SetProperty(_previaCargada, value) Then
                NotificarComandos()
            End If
        End Set
    End Property

    Private _previaDesactualizada As Boolean
    ''' <summary>La lista ya no es lo que se facturaría (fecha cambiada o huellas cambiadas): hay que pulsar «Actualizar».</summary>
    Public Property PreviaDesactualizada As Boolean
        Get
            Return _previaDesactualizada
        End Get
        Private Set(value As Boolean)
            If SetProperty(_previaDesactualizada, value) Then
                NotificarComandos()
            End If
        End Set
    End Property

    Private _ocupado As Boolean
    ''' <summary>Guarda contra la doble ejecución: mientras hay algo en marcha (confirmaciones incluidas) no se lanza nada más.</summary>
    Public Property Ocupado As Boolean
        Get
            Return _ocupado
        End Get
        Private Set(value As Boolean)
            If SetProperty(_ocupado, value) Then
                OnPropertyChanged(NameOf(Libre))
                NotificarComandos()
            End If
        End Set
    End Property

    Public ReadOnly Property Libre As Boolean
        Get
            Return Not Ocupado
        End Get
    End Property

    Private _estaProcesando As Boolean
    ''' <summary>Hay una llamada a la API en marcha (indicador de trabajo).</summary>
    Public Property EstaProcesando As Boolean
        Get
            Return _estaProcesando
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_estaProcesando, value)
        End Set
    End Property

    Private _textoProceso As String
    Public Property TextoProceso As String
        Get
            Return _textoProceso
        End Get
        Private Set(value As String)
            Dim unused = SetProperty(_textoProceso, value)
        End Set
    End Property

    Private _mensajeError As String
    ''' <summary>El texto de la API cuando no da la previa o no factura (400/403…), tal cual.</summary>
    Public Property MensajeError As String
        Get
            Return _mensajeError
        End Get
        Set(value As String)
            If SetProperty(_mensajeError, value) Then
                OnPropertyChanged(NameOf(HayMensajeError))
            End If
        End Set
    End Property

    Public ReadOnly Property HayMensajeError As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(MensajeError)
        End Get
    End Property

    ''' <summary>Todos los grupos de la previa (las dos empresas) que quedan por facturar.</summary>
    Public ReadOnly Property Grupos As ObservableCollection(Of GrupoFinDeMesFila)
    ''' <summary>Los que se ven con los filtros.</summary>
    Public ReadOnly Property GruposVisibles As ObservableCollection(Of GrupoFinDeMesFila)
    ''' <summary>Lo que la previa dice que no se facturará (P.O., P.O. obligatorio, sin IVA, albaranes posteriores…). Solo lectura.</summary>
    Public ReadOnly Property SaltadosPrevia As ObservableCollection(Of ClienteFinDeMesSaltadoDTO)
    Public ReadOnly Property ErroresPrevia As ObservableCollection(Of ErrorFinDeMesDTO)
    Public ReadOnly Property AvisosPrevia As ObservableCollection(Of String)

    Public ReadOnly Property FiltrosEmpresa As List(Of String)

    Private _filtroEmpresa As String
    Public Property FiltroEmpresa As String
        Get
            Return _filtroEmpresa
        End Get
        Set(value As String)
            If SetProperty(_filtroEmpresa, value) Then
                AplicarFiltro()
            End If
        End Set
    End Property

    Private _filtroTexto As String
    ''' <summary>Cliente, nombre o pedido.</summary>
    Public Property FiltroTexto As String
        Get
            Return _filtroTexto
        End Get
        Set(value As String)
            If SetProperty(_filtroTexto, value) Then
                AplicarFiltro()
            End If
        End Set
    End Property

    Private _soloPlazoLegal As Boolean
    Public Property SoloPlazoLegal As Boolean
        Get
            Return _soloPlazoLegal
        End Get
        Set(value As Boolean)
            If SetProperty(_soloPlazoLegal, value) Then
                AplicarFiltro()
            End If
        End Set
    End Property

    Private _grupoSeleccionado As GrupoFinDeMesFila
    Public Property GrupoSeleccionado As GrupoFinDeMesFila
        Get
            Return _grupoSeleccionado
        End Get
        Set(value As GrupoFinDeMesFila)
            Dim unused = SetProperty(_grupoSeleccionado, value)
        End Set
    End Property

#Region "Totales de lo marcado"

    Public ReadOnly Property GruposMarcados As Integer
        Get
            Return Grupos.Where(Function(g) g.SeFactura).Count()
        End Get
    End Property

    Public ReadOnly Property AlbaranesMarcados As Integer
        Get
            Return Grupos.Where(Function(g) g.SeFactura).Sum(Function(g) g.NumeroAlbaranes)
        End Get
    End Property

    Public ReadOnly Property BaseMarcada As Decimal
        Get
            Return Grupos.Where(Function(g) g.SeFactura).Sum(Function(g) g.BaseImponible)
        End Get
    End Property

    Public ReadOnly Property TotalMarcado As Decimal
        Get
            Return Grupos.Where(Function(g) g.SeFactura).Sum(Function(g) g.Total)
        End Get
    End Property

    Public ReadOnly Property TextoTotales As String
        Get
            Return TextoTotalesDe(Grupos.Where(Function(g) g.SeFactura).ToList(), Grupos.Count)
        End Get
    End Property

    Public ReadOnly Property GruposQueSuperanPlazoLegal As Integer
        Get
            Return Grupos.Where(Function(g) g.SuperaPlazoLegal).Count()
        End Get
    End Property

    Public ReadOnly Property TextoPlazoLegal As String
        Get
            Dim superan As Integer = GruposQueSuperanPlazoLegal
            If superan = 0 Then
                Return Nothing
            End If
            Dim aceptados As Integer = Grupos.Where(Function(g) g.SuperaPlazoLegal AndAlso g.PlazoLegalAceptado).Count()
            Return $"{superan} {If(superan = 1, "grupo supera", "grupos superan")} el plazo legal de 60 días desde la entrega " &
                $"({aceptados} {If(aceptados = 1, "aceptado", "aceptados")} para facturar). No se facturan si no los acepta uno a uno."
        End Get
    End Property

    Public Shared Function TextoTotalesDe(marcados As IList(Of GrupoFinDeMesFila), totalGrupos As Integer) As String
        Dim base As Decimal = marcados.Sum(Function(g) g.BaseImponible)
        Dim total As Decimal = marcados.Sum(Function(g) g.Total)
        Dim albaranes As Integer = marcados.Sum(Function(g) g.NumeroAlbaranes)
        Return $"Marcados {marcados.Count} de {totalGrupos} {If(totalGrupos = 1, "grupo", "grupos")} · " &
            $"{albaranes} {If(albaranes = 1, "albarán", "albaranes")} · base {Importe(base)} · total {Importe(total)}"
    End Function

    Public Shared Function Importe(valor As Decimal) As String
        Return valor.ToString("N2", GrupoFinDeMesFila.CulturaEs) & " €"
    End Function

#End Region

#Region "Resultado"

    Public ReadOnly Property Facturas As ObservableCollection(Of FacturaFinDeMesDTO)
    ''' <summary>Los grupos que se mandaron a facturar y no se han facturado (sin los que usted dejó sin marcar o excluyó).</summary>
    Public ReadOnly Property Saltados As ObservableCollection(Of ClienteFinDeMesSaltadoDTO)
    Public ReadOnly Property Errores As ObservableCollection(Of ErrorFinDeMesDTO)
    Public ReadOnly Property AvisosResultado As ObservableCollection(Of String)

    Private _resumen As String
    ''' <summary>«N facturas, M grupos saltados, K errores» tras facturar.</summary>
    Public Property Resumen As String
        Get
            Return _resumen
        End Get
        Set(value As String)
            If SetProperty(_resumen, value) Then
                OnPropertyChanged(NameOf(HayResultado))
            End If
        End Set
    End Property

    Public ReadOnly Property HayResultado As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(Resumen)
        End Get
    End Property

    Private _hayGruposCambiados As Boolean
    ''' <summary>Algún grupo confirmado ha cambiado desde la previa (huella) o ya no estaba: hay que actualizar.</summary>
    Public Property HayGruposCambiados As Boolean
        Get
            Return _hayGruposCambiados
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_hayGruposCambiados, value)
        End Set
    End Property

    Public Const TEXTO_GRUPOS_CAMBIADOS As String = "Algún grupo ha cambiado desde la vista previa y no se ha facturado. Pulse «Actualizar» para ver cómo está ahora y revíselo antes de facturarlo."

    Public ReadOnly Property TextoGruposCambiados As String
        Get
            Return TEXTO_GRUPOS_CAMBIADOS
        End Get
    End Property

    Public Shared Function TextoResumen(facturas As Integer, saltados As Integer, errores As Integer) As String
        Return $"{facturas} {If(facturas = 1, "factura", "facturas")}, " &
            $"{saltados} {If(saltados = 1, "grupo saltado", "grupos saltados")}, " &
            $"{errores} {If(errores = 1, "error", "errores")}"
    End Function

#End Region

#End Region

#Region "Comandos"

    Public ReadOnly Property ActualizarCommand As AsyncRelayCommand
    Public ReadOnly Property FacturarFinDeMesCommand As AsyncRelayCommand
    Public ReadOnly Property CambiarModoContactosCommand As AsyncRelayCommand(Of GrupoFinDeMesFila)
    Public ReadOnly Property ExcluirClienteCommand As RelayCommand(Of GrupoFinDeMesFila)
    Public ReadOnly Property AbrirPedidoCommand As RelayCommand(Of Object)
    Public ReadOnly Property MarcarTodosCommand As RelayCommand
    Public ReadOnly Property DesmarcarTodosCommand As RelayCommand
    Public ReadOnly Property CerrarCommand As RelayCommand

    Private Sub NotificarComandos()
        ActualizarCommand?.NotifyCanExecuteChanged()
        FacturarFinDeMesCommand?.NotifyCanExecuteChanged()
        CambiarModoContactosCommand?.NotifyCanExecuteChanged()
        ExcluirClienteCommand?.NotifyCanExecuteChanged()
        MarcarTodosCommand?.NotifyCanExecuteChanged()
        DesmarcarTodosCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Function CanActualizar() As Boolean
        Return PuedeFacturarFinDeMes AndAlso Not Ocupado AndAlso FechaCorte.HasValue
    End Function

    Private Function CanFacturarFinDeMes() As Boolean
        Return PuedeFacturarFinDeMes AndAlso Not Ocupado AndAlso PreviaCargada AndAlso Not PreviaDesactualizada AndAlso
            FechaCortePrevia.HasValue AndAlso GruposMarcados > 0
    End Function

    Private Function CanCambiarModoContactos(fila As GrupoFinDeMesFila) As Boolean
        Return PuedeFacturarFinDeMes AndAlso Not Ocupado AndAlso fila IsNot Nothing AndAlso fila.PuedeCambiarModoContactos
    End Function

    ''' <summary>«Actualizar» (y al abrir): la previa de las dos empresas, conservando lo que usted haya marcado.</summary>
    Public Async Function ActualizarAsync() As Task
        If Ocupado OrElse Not CanActualizar() Then
            Return
        End If
        Ocupado = True
        Try
            Await CargarPreviaAsync()
        Catch ex As Exception
            ' Al abrir se lanza sin esperar: que nada se escape de la ventana
            MensajeError = "No se ha podido leer la vista previa: " & ex.Message
        Finally
            Ocupado = False
        End Try
    End Function

    ''' <summary>
    ''' Pide la previa de cada empresa (una no impide la otra) y rehace la lista. Lo marcado, lo aceptado (por Clave) y los
    ''' clientes excluidos se conservan; un grupo nuevo entra con su valor por defecto. Los excluidos NO se mandan a la previa:
    ''' así sus grupos siguen en la lista y se pueden volver a incluir.
    ''' </summary>
    Private Async Function CargarPreviaAsync() As Task
        Dim fecha As Date = FechaCorte.Value.Date
        EstaProcesando = True
        TextoProceso = "Pidiendo la vista previa del fin de mes…"
        MensajeError = Nothing
        Try
            Dim anteriores As Dictionary(Of String, GrupoFinDeMesFila) = Grupos _
                .Where(Function(g) Not String.IsNullOrEmpty(g.Clave)) _
                .GroupBy(Function(g) g.Clave, StringComparer.OrdinalIgnoreCase) _
                .ToDictionary(Function(g) g.Key, Function(g) g.First(), StringComparer.OrdinalIgnoreCase)

            Dim nuevos As New List(Of GrupoFinDeMesFila)
            Dim saltados As New List(Of ClienteFinDeMesSaltadoDTO)
            Dim errores As New List(Of ErrorFinDeMesDTO)
            Dim avisos As New List(Of String)
            Dim fallos As New List(Of String)

            For Each empresa As String In EmpresasFinDeMes
                Try
                    Dim previa As PreviaFinDeMesDTO = Await servicioFacturacion.PreviaFinDeMes(New FacturarFinDeMesRequestDTO With {
                        .Empresa = empresa,
                        .FechaCorte = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    })
                    If previa Is Nothing Then
                        Continue For
                    End If
                    For Each grupo In If(previa.Grupos, New List(Of GrupoPreviaFinDeMesDTO)()).Where(Function(g) g IsNot Nothing)
                        If String.IsNullOrWhiteSpace(grupo.Empresa) Then
                            grupo.Empresa = empresa
                        End If
                        nuevos.Add(New GrupoFinDeMesFila(grupo))
                    Next
                    For Each saltado In If(previa.Saltados, New List(Of ClienteFinDeMesSaltadoDTO)()).Where(Function(s) s IsNot Nothing)
                        If String.IsNullOrWhiteSpace(saltado.Empresa) Then
                            saltado.Empresa = empresa
                        End If
                        saltados.Add(saltado)
                    Next
                    For Each errorPrevia In If(previa.Errores, New List(Of ErrorFinDeMesDTO)()).Where(Function(e) e IsNot Nothing)
                        If String.IsNullOrWhiteSpace(errorPrevia.Empresa) Then
                            errorPrevia.Empresa = empresa
                        End If
                        errores.Add(errorPrevia)
                    Next
                    For Each aviso In If(previa.Avisos, New List(Of String)()).Where(Function(a) Not String.IsNullOrWhiteSpace(a))
                        avisos.Add($"Empresa {empresa}: {aviso}")
                    Next
                Catch ex As Exception
                    fallos.Add($"Empresa {empresa}: {ex.Message}")
                End Try
            Next

            ' Lo que usted había decidido, por Clave (lo aceptado antes que lo marcado: aceptar marca)
            For Each fila In nuevos
                Dim anterior As GrupoFinDeMesFila = Nothing
                If Not String.IsNullOrEmpty(fila.Clave) AndAlso anteriores.TryGetValue(fila.Clave, anterior) Then
                    fila.PlazoLegalAceptado = anterior.PlazoLegalAceptado
                    fila.Marcado = anterior.Marcado
                End If
                fila.ClienteExcluido = _clientesExcluidos.Contains(fila.ClaveCliente)
            Next
            ' Cliente con varios contactos en el fin de mes: varios grupos, o un grupo que ya reúne varios
            For Each porCliente In nuevos.GroupBy(Function(f) f.ClaveCliente, StringComparer.OrdinalIgnoreCase)
                Dim contactos As Integer = porCliente.SelectMany(Function(f) If(f.Grupo.ContactosIncluidos, New List(Of String)()).Concat({f.Contacto})) _
                    .Where(Function(c) Not String.IsNullOrWhiteSpace(c)).Select(Function(c) c.Trim()) _
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count()
                For Each fila In porCliente
                    fila.ClienteConVariosContactos = contactos > 1
                Next
            Next

            For Each fila In Grupos
                RemoveHandler fila.PropertyChanged, AddressOf AlCambiarFila
            Next
            Grupos.Clear()
            For Each fila In nuevos.OrderBy(Function(f) f.Empresa).ThenBy(Function(f) f.Cliente).ThenBy(Function(f) f.Contacto).ThenBy(Function(f) f.Clave)
                AddHandler fila.PropertyChanged, AddressOf AlCambiarFila
                Grupos.Add(fila)
            Next
            Reemplazar(SaltadosPrevia, saltados)
            Reemplazar(ErroresPrevia, errores)
            Reemplazar(AvisosPrevia, avisos)

            FechaCortePrevia = fecha
            PreviaCargada = True
            PreviaDesactualizada = False
            MensajeError = If(fallos.Any(), "No se ha podido leer la vista previa de " & String.Join(Environment.NewLine, fallos), Nothing)
            AplicarFiltro()
            RecalcularTotales()
        Finally
            EstaProcesando = False
            TextoProceso = Nothing
        End Try
    End Function

    Private Shared Sub Reemplazar(Of T)(coleccion As ObservableCollection(Of T), elementos As IEnumerable(Of T))
        coleccion.Clear()
        For Each elemento In elementos
            coleccion.Add(elemento)
        Next
    End Sub

    Private Sub AlCambiarFila(sender As Object, e As PropertyChangedEventArgs)
        If e.PropertyName = NameOf(GrupoFinDeMesFila.SeFactura) OrElse e.PropertyName = NameOf(GrupoFinDeMesFila.PlazoLegalAceptado) Then
            RecalcularTotales()
        End If
    End Sub

    Private Sub RecalcularTotales()
        OnPropertyChanged(NameOf(GruposMarcados))
        OnPropertyChanged(NameOf(AlbaranesMarcados))
        OnPropertyChanged(NameOf(BaseMarcada))
        OnPropertyChanged(NameOf(TotalMarcado))
        OnPropertyChanged(NameOf(TextoTotales))
        OnPropertyChanged(NameOf(GruposQueSuperanPlazoLegal))
        OnPropertyChanged(NameOf(TextoPlazoLegal))
        FacturarFinDeMesCommand?.NotifyCanExecuteChanged()
    End Sub

    Private Sub AplicarFiltro()
        Dim texto As String = If(FiltroTexto, String.Empty).Trim()
        Dim visibles = Grupos.Where(Function(g)
                                        If Not String.IsNullOrEmpty(FiltroEmpresa) AndAlso FiltroEmpresa <> TODAS_LAS_EMPRESAS AndAlso
                                                Not String.Equals(g.Empresa, FiltroEmpresa.Trim(), StringComparison.OrdinalIgnoreCase) Then
                                            Return False
                                        End If
                                        If SoloPlazoLegal AndAlso Not g.SuperaPlazoLegal Then
                                            Return False
                                        End If
                                        If texto.Length = 0 Then
                                            Return True
                                        End If
                                        Return g.Cliente.Equals(texto, StringComparison.OrdinalIgnoreCase) OrElse
                                            g.Nombre.IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                                            g.Pedidos.Any(Function(p) p.Pedido.ToString(CultureInfo.InvariantCulture) = texto)
                                    End Function).ToList()
        Reemplazar(GruposVisibles, visibles)
    End Sub

    Private Sub MarcarVisibles(marcar As Boolean)
        For Each fila In GruposVisibles.ToList()
            If Not marcar OrElse fila.PuedeMarcarse Then
                fila.Marcado = marcar
            End If
        Next
    End Sub

    ''' <summary>«Excluir el cliente» / «Volver a incluir el cliente»: todos sus grupos de esa empresa.</summary>
    Private Sub CambiarExclusionCliente(fila As GrupoFinDeMesFila)
        If fila Is Nothing OrElse Ocupado Then
            Return
        End If
        Dim excluir As Boolean = Not fila.ClienteExcluido
        If excluir Then
            _clientesExcluidos.Add(fila.ClaveCliente)
        Else
            _clientesExcluidos.Remove(fila.ClaveCliente)
        End If
        For Each delCliente In Grupos.Where(Function(g) String.Equals(g.ClaveCliente, fila.ClaveCliente, StringComparison.OrdinalIgnoreCase)).ToList()
            delCliente.ClienteExcluido = excluir
        Next
        RecalcularTotales()
    End Sub

    ''' <summary>Los clientes excluidos de una empresa (lo que va en ClientesExcluidos).</summary>
    Public Function ClientesExcluidos(empresa As String) As List(Of String)
        Return Grupos.Where(Function(g) g.ClienteExcluido AndAlso String.Equals(g.Empresa, If(empresa, String.Empty).Trim(), StringComparison.OrdinalIgnoreCase)) _
            .Select(Function(g) g.Cliente).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(Function(c) c).ToList()
    End Function

    ''' <summary>
    ''' Lo que se manda a facturar en una empresa: los grupos marcados con su Clave y su Huella de la previa, los clientes
    ''' excluidos y las claves de los que superan el plazo legal y usted ha aceptado. Nothing si no hay nada que facturar en ella
    ''' (la API da 400 con GruposConfirmados vacío).
    ''' </summary>
    Public Function ConstruirPeticion(empresa As String) As FacturarFinDeMesRequestDTO
        Dim empresaLimpia As String = If(empresa, String.Empty).Trim()
        Dim marcados As List(Of GrupoFinDeMesFila) = Grupos.Where(Function(g) g.SeFactura AndAlso String.Equals(g.Empresa, empresaLimpia, StringComparison.OrdinalIgnoreCase)).ToList()
        If Not marcados.Any() OrElse Not FechaCortePrevia.HasValue Then
            Return Nothing
        End If
        Dim excluidos As List(Of String) = ClientesExcluidos(empresaLimpia)
        Dim aceptados As List(Of String) = marcados.Where(Function(g) g.SuperaPlazoLegal AndAlso g.PlazoLegalAceptado).Select(Function(g) g.Clave).ToList()
        Return New FacturarFinDeMesRequestDTO With {
            .Empresa = empresaLimpia,
            .FechaCorte = FechaCortePrevia.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            .GruposConfirmados = marcados.Select(Function(g) New GrupoConfirmadoFinDeMesDTO With {.Clave = g.Clave, .Huella = g.Huella}).ToList(),
            .ClientesExcluidos = If(excluidos.Any(), excluidos, Nothing),
            .PlazoLegalAceptado = If(aceptados.Any(), aceptados, Nothing)
        }
    End Function

    ''' <summary>El texto de la confirmación de «Facturar».</summary>
    Public Function TextoConfirmacion() As String
        Dim marcados As List(Of GrupoFinDeMesFila) = Grupos.Where(Function(g) g.SeFactura).ToList()
        Dim porEmpresa As String = String.Join("; ", marcados.GroupBy(Function(g) g.Empresa).OrderBy(Function(g) g.Key) _
            .Select(Function(g) $"empresa {g.Key}: {g.Count()} {If(g.Count() = 1, "factura", "facturas")}"))
        Dim excluidos As Integer = Grupos.Where(Function(g) g.ClienteExcluido).Select(Function(g) g.ClaveCliente).Distinct().Count()
        Dim texto As String = $"Se van a facturar {marcados.Count} {If(marcados.Count = 1, "grupo", "grupos")} del fin de mes ({porEmpresa}), " &
            $"con {marcados.Sum(Function(g) g.NumeroAlbaranes)} albaranes y un total de {Importe(marcados.Sum(Function(g) g.Total))}, " &
            $"con fecha de corte {FechaCortePrevia.GetValueOrDefault():dd/MM/yyyy}."
        If excluidos > 0 Then
            texto &= $" {excluidos} {If(excluidos = 1, "cliente excluido no entra", "clientes excluidos no entran")}."
        End If
        Return texto & " Los grupos sin marcar no se tocan. ¿Continúa?"
    End Function

    ''' <summary>La segunda confirmación: los grupos que superan el plazo legal y usted ha aceptado.</summary>
    Public Function TextoConfirmacionPlazoLegal() As String
        Dim aceptados As List(Of GrupoFinDeMesFila) = Grupos.Where(Function(g) g.SeFactura AndAlso g.SuperaPlazoLegal).ToList()
        If Not aceptados.Any() Then
            Return Nothing
        End If
        Dim lineas As IEnumerable(Of String) = aceptados.Select(Function(g) $"• Empresa {g.Empresa}, cliente {g.Cliente}/{g.Contacto} {g.Nombre}: {g.TextoPlazoLegal}")
        Return $"{If(aceptados.Count = 1, "Este grupo supera", "Estos grupos superan")} el plazo legal de 60 días desde la entrega (Ley 3/2004) " &
            $"y se {If(aceptados.Count = 1, "va", "van")} a facturar igualmente porque usted lo ha aceptado:" & Environment.NewLine &
            String.Join(Environment.NewLine, lineas) & Environment.NewLine &
            "Se avisará a Administración. ¿Continúa?"
    End Function

    Private Async Function FacturarFinDeMesAsync() As Task
        If Ocupado OrElse Not CanFacturarFinDeMes() Then
            Return
        End If
        Ocupado = True ' antes de las confirmaciones: un segundo clic no lanza otra
        Try
            If Not dialogService.ShowConfirmationAnswer(TITULO, TextoConfirmacion(), True) Then
                Return
            End If
            Dim textoPlazo As String = TextoConfirmacionPlazoLegal()
            If textoPlazo IsNot Nothing AndAlso Not dialogService.ShowConfirmationAnswer(TITULO, textoPlazo, True) Then
                Return
            End If

            EstaProcesando = True
            TextoProceso = "Facturando el fin de mes…"
            MensajeError = Nothing
            Resumen = Nothing
            HayGruposCambiados = False
            Facturas.Clear()
            Saltados.Clear()
            Errores.Clear()
            AvisosResultado.Clear()

            Dim peticiones As New List(Of FacturarFinDeMesRequestDTO)
            For Each empresa As String In EmpresasFinDeMes
                Dim peticion As FacturarFinDeMesRequestDTO = ConstruirPeticion(empresa)
                If peticion IsNot Nothing Then
                    peticiones.Add(peticion)
                End If
            Next
            Dim confirmadas As New HashSet(Of String)(peticiones.SelectMany(Function(p) p.GruposConfirmados).Select(Function(g) g.Clave), StringComparer.OrdinalIgnoreCase)
            Dim fallos As New List(Of String)

            For Each peticion In peticiones
                Try
                    TextoProceso = $"Facturando el fin de mes de la empresa {peticion.Empresa}…"
                    Dim resultado As ResultadoFacturacionFinDeMesDTO = Await servicioFacturacion.FacturarFinDeMes(peticion)
                    VolcarResultado(peticion.Empresa, resultado, confirmadas)
                Catch ex As Exception
                    fallos.Add($"Empresa {peticion.Empresa}: {ex.Message}")
                    Errores.Add(New ErrorFinDeMesDTO With {.Empresa = peticion.Empresa, .Mensaje = ex.Message})
                End Try
            Next

            ' Los facturados salen de la lista
            Dim facturadas As New HashSet(Of String)(Facturas.Where(Function(f) Not String.IsNullOrEmpty(f.Clave)).Select(Function(f) f.Clave), StringComparer.OrdinalIgnoreCase)
            For Each fila In Grupos.Where(Function(g) facturadas.Contains(If(g.Clave, String.Empty))).ToList()
                RemoveHandler fila.PropertyChanged, AddressOf AlCambiarFila
                Grupos.Remove(fila)
            Next
            If HayGruposCambiados Then
                PreviaDesactualizada = True
            End If
            AplicarFiltro()
            RecalcularTotales()

            MensajeError = If(fallos.Any(), String.Join(Environment.NewLine, fallos), Nothing)
            Resumen = TextoResumen(Facturas.Count, Saltados.Count, Errores.Count) &
                If(HayGruposCambiados, ". " & TEXTO_GRUPOS_CAMBIADOS, String.Empty)
            dialogService.ShowNotification(TITULO, Resumen)
        Finally
            EstaProcesando = False
            TextoProceso = Nothing
            Ocupado = False
        End Try
    End Function

    ''' <summary>
    ''' El resultado de una empresa. De los saltados solo se enseñan los grupos que se mandaron a facturar: los que usted dejó sin
    ''' marcar o excluyó vuelven de la API como «No estaba entre los grupos confirmados» / «Excluido…» y no son ninguna sorpresa.
    ''' </summary>
    Private Sub VolcarResultado(empresa As String, resultado As ResultadoFacturacionFinDeMesDTO, confirmadas As HashSet(Of String))
        If resultado Is Nothing Then
            Return
        End If
        For Each factura In If(resultado.Facturas, New List(Of FacturaFinDeMesDTO)()).Where(Function(f) f IsNot Nothing)
            If String.IsNullOrWhiteSpace(factura.Empresa) Then
                factura.Empresa = empresa
            End If
            Facturas.Add(factura)
        Next
        For Each saltado In If(resultado.Saltados, New List(Of ClienteFinDeMesSaltadoDTO)()).Where(Function(s) s IsNot Nothing)
            If String.IsNullOrWhiteSpace(saltado.Empresa) Then
                saltado.Empresa = empresa
            End If
            If String.IsNullOrEmpty(saltado.Clave) OrElse Not confirmadas.Contains(saltado.Clave) Then
                Continue For
            End If
            Saltados.Add(saltado)
            If Not String.Equals(saltado.Codigo, CODIGO_PLAZO_LEGAL_SIN_ACEPTAR, StringComparison.OrdinalIgnoreCase) Then
                ' Confirmado y saltado sin ser por el plazo legal: la huella no coincide («Ha cambiado desde la vista previa…»)
                HayGruposCambiados = True
            End If
        Next
        For Each errorFinDeMes In If(resultado.Errores, New List(Of ErrorFinDeMesDTO)()).Where(Function(e) e IsNot Nothing)
            If String.IsNullOrWhiteSpace(errorFinDeMes.Empresa) Then
                errorFinDeMes.Empresa = empresa
            End If
            Errores.Add(errorFinDeMes)
        Next
        For Each aviso In If(resultado.Avisos, New List(Of String)()).Where(Function(a) Not String.IsNullOrWhiteSpace(a))
            AvisosResultado.Add($"Empresa {empresa}: {aviso}")
            If aviso.IndexOf("ya no está en el fin de mes", StringComparison.OrdinalIgnoreCase) >= 0 Then
                HayGruposCambiados = True
            End If
        Next
    End Sub

    ''' <summary>
    ''' «Juntar todos sus contactos en una factura» / «Una factura por contacto»: se guarda en la ficha del fin de mes del cliente
    ''' (PUT …/FinDeMes/Clientes/{cliente}, queda para los siguientes meses) y se vuelve a pedir la previa.
    ''' </summary>
    Public Async Function CambiarModoContactosAsync(fila As GrupoFinDeMesFila) As Task
        If Ocupado OrElse Not CanCambiarModoContactos(fila) Then
            Return
        End If
        Ocupado = True
        Try
            Dim juntar As Boolean = Not fila.JuntarContactos
            Dim pregunta As String = If(juntar,
                $"Desde ahora el fin de mes del cliente {fila.Cliente} (empresa {fila.Empresa}) juntará todos sus contactos en una sola factura, a la ficha principal. Queda guardado para los meses siguientes. ¿Continúa?",
                $"Desde ahora el fin de mes del cliente {fila.Cliente} (empresa {fila.Empresa}) hará una factura por contacto, cada una con su dirección y sus plazos de pago. Queda guardado para los meses siguientes. ¿Continúa?")
            If Not dialogService.ShowConfirmationAnswer(TITULO, pregunta) Then
                Return
            End If
            EstaProcesando = True
            TextoProceso = $"Guardando cómo se factura el cliente {fila.Cliente}…"
            Try
                Dim unused = Await servicioFacturacion.GuardarPreferenciaClienteFinDeMes(fila.Empresa, fila.Cliente, juntar)
            Catch ex As Exception
                MensajeError = ex.Message
                dialogService.ShowError(ex.Message)
                Return
            End Try
            Await CargarPreviaAsync()
        Finally
            EstaProcesando = False
            TextoProceso = Nothing
            Ocupado = False
        End Try
    End Function

    ''' <summary>
    ''' «Abrir pedido» (para cambiar los plazos de pago o lo que haga falta): lo abre en su pestaña de Nesto; esta ventana no
    ''' bloquea y sigue abierta. Después, «Actualizar» (las huellas cambian).
    ''' </summary>
    Private Sub AbrirPedido(parametro As Object)
        Dim empresa As String = Nothing
        Dim numero As Integer = 0
        If TypeOf parametro Is PedidoFinDeMesFila Then
            Dim pedido = DirectCast(parametro, PedidoFinDeMesFila)
            empresa = pedido.Empresa
            numero = pedido.Pedido
        ElseIf TypeOf parametro Is GrupoFinDeMesFila Then
            Dim grupo = DirectCast(parametro, GrupoFinDeMesFila)
            empresa = grupo.Empresa
            numero = grupo.PedidoDestino
        ElseIf TypeOf parametro Is ClienteFinDeMesSaltadoDTO Then
            Dim saltado = DirectCast(parametro, ClienteFinDeMesSaltadoDTO)
            empresa = saltado.Empresa
            numero = saltado.PrimerPedido
        ElseIf TypeOf parametro Is FacturaFinDeMesDTO Then
            Dim factura = DirectCast(parametro, FacturaFinDeMesDTO)
            empresa = factura.Empresa
            numero = factura.PedidoDestino
        ElseIf TypeOf parametro Is ErrorFinDeMesDTO Then
            Dim errorFinDeMes = DirectCast(parametro, ErrorFinDeMesDTO)
            empresa = errorFinDeMes.Empresa
            numero = errorFinDeMes.PedidoDestino.GetValueOrDefault()
        End If
        If numero <= 0 OrElse abridorPedidos Is Nothing Then
            Return
        End If
        abridorPedidos.Abrir(If(String.IsNullOrWhiteSpace(empresa), Constantes.Empresas.EMPRESA_DEFECTO, empresa.Trim()), numero)
    End Sub

#End Region

End Class

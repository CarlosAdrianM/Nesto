Imports System.Collections.ObjectModel
Imports ControlesUsuario
Imports ControlesUsuario.SugerenciasProductos
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services
Imports Nesto.Infrastructure.[Shared]
Imports Nesto.Modulos.Rapports.RapportsModel.SeguimientoClienteDTO
Imports CommunityToolkit.Mvvm.Input
Imports CommunityToolkit.Mvvm.Messaging

Public Class ListaRapportsViewModel
    Inherits ViewModelBasico
    Implements IReceptorNavegacion, IConActivacion

    Private ReadOnly navegacion As IServicioNavegacion
    Public Property configuracion As IConfiguracion
    Private ReadOnly servicio As IRapportService
    Private ReadOnly _dialogService As IServicioDialogos
    Private ReadOnly _messenger As IMessenger
    Private ReadOnly _empresaPorDefecto As String = Constantes.Empresas.EMPRESA_DEFECTO
    Public Property vendedor As String



    Public Sub New(navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicio As IRapportService, dialogService As IServicioDialogos, messenger As IMessenger,
                   servicioSugerenciasProductos As IServicioSugerenciasProductos)
        Me.New(navegacion, configuracion, servicio, dialogService, messenger, servicioSugerenciasProductos, Nothing)
    End Sub

    ''' <summary>NestoAPI#876 (27/11/26): el que usa el contenedor (el más largo), con la casilla «Incluir fichas equivalentes».</summary>
    Public Sub New(navegacion As IServicioNavegacion, configuracion As IConfiguracion, servicio As IRapportService, dialogService As IServicioDialogos, messenger As IMessenger,
                   servicioSugerenciasProductos As IServicioSugerenciasProductos, servicioEquivalentes As Nesto.Modulos.Cliente.IServicioClientesEquivalentes)
        Equivalentes = New Nesto.Modulos.Cliente.CasillaFichasEquivalentes(servicioEquivalentes)
        AddHandler Equivalentes.IncluirCambiado, AddressOf AlCambiarIncluirEquivalentes
        Me.navegacion = navegacion
        Me.configuracion = configuracion
        Me.servicio = servicio
        _dialogService = dialogService
        _messenger = messenger
        ' Nesto#557 (antes en RapportViewModel, Nesto#544): la misma cinta «Puede ofrecer» que la plantilla, sin carrito, con el
        ' cliente elegido en el selector de la lista. «✓ Añadir» lo mete en una plantilla de ese cliente, que es la que apunta
        ' «Anadido». Mantiene el plegado propio del rapport (SugerenciasRapportPlegadas, sugerencia 761).
        _cintaSugerencias = New CintaSugerenciasProductosViewModel(
            AddressOf PeticionSugerenciasProductos,
            leerVendedor:=Function() Me.configuracion?.leerParametro(_empresaPorDefecto, Parametros.Claves.Vendedor),
            configuracion:=configuracion,
            anadir:=AddressOf AnadirEnPlantillaAsync,
            apuntarAnadido:=False,
            clavePlegadas:=Parametros.Claves.SugerenciasRapportPlegadas) With {
            .Servicio = servicioSugerenciasProductos
        }
        _cintaSugerencias.CargarPreferenciaPlegadas()

        cmdAbrirModulo = New RelayCommand(Of Object)(AddressOf OnAbrirModulo, AddressOf CanAbrirModulo)
        FichasSinContactarCommand = New AsyncRelayCommand(AddressOf DescargarFichasSinContactarAsync) ' sugerencia 1776
        InformeClientesCommand = New RelayCommand(AddressOf OnInformeClientes) ' sugerencia 1795
        VerRapportsDeHoyCommand = New RelayCommand(AddressOf OnVerRapportsDeHoy)
        CambiarModoComparativaCommand = New RelayCommand(Of String)(Sub(valor) ModoComparativa = valor)
        CambiarAgruparPorCommand = New RelayCommand(Of String)(Sub(valor) AgruparPor = valor)
        cmdCargarListaRapports = New RelayCommand(Of Object)(AddressOf OnCargarListaRapports, AddressOf CanCargarListaRapports)
        cmdCargarListaRapportsFiltrada = New RelayCommand(AddressOf OnCargarListaRapportsFiltrada, AddressOf CanCargarListaRapportsFiltrada)
        cmdCrearRapport = New RelayCommand(Of ClienteProbabilidadVenta)(AddressOf OnCrearRapport, AddressOf CanCrearRapport)
        GenerarResumenCommand = New RelayCommand(AddressOf OnGenerarResumen, AddressOf CanGenerarResumen)
        VerDetalleVentasCommand = New RelayCommand(Of VentaClienteResumenDTO)(AddressOf OnVerDetalleVentas, AddressOf CanVerDetalleVentas)
        VolverAResumenVentasCommand = New RelayCommand(AddressOf OnVolverAResumenVentas)
        AbrirFichaProductoCommand = New RelayCommand(Of VentaClienteResumenDTO)(AddressOf OnAbrirFichaProducto, AddressOf CanAbrirFichaProducto)

        CopiarSeguimientosCommand = New RelayCommand(AddressOf OnCopiarSeguimientos, AddressOf CanCopiarSeguimientos)

        AbrirFacturaChequeCommand = New RelayCommand(Of ChequeRegaloPendiente)(AddressOf OnAbrirFacturaCheque, Function(c) c IsNot Nothing AndAlso c.TieneFactura)
        LlamarChequeCommand = New RelayCommand(Of ChequeRegaloPendiente)(AddressOf OnLlamarCheque, Function(c) c IsNot Nothing)
        WhatsAppChequeCommand = New RelayCommand(Of ChequeRegaloPendiente)(AddressOf OnWhatsAppCheque, Function(c) c IsNot Nothing)
        LlamarCuponCommand = New RelayCommand(Of CuponPendiente)(AddressOf OnLlamarCupon, Function(c) c IsNot Nothing)
        WhatsAppCuponCommand = New RelayCommand(Of CuponPendiente)(AddressOf OnWhatsAppCupon, Function(c) c IsNot Nothing)

        listaTiposRapports = servicio.CargarListaTipos()
        listaEstadosRapport = servicio.CargarListaEstados()

        Titulo = "Lista de Rapports"
    End Sub


#Region "Propiedades"
    ''' <summary>
    ''' NestoAPI#876 (27/11/26): «Incluir fichas equivalentes». Solo se ve si el cliente del selector tiene alguna; al marcarla se
    ''' recargan sus rapports con incluirEquivalentes=true y la columna «Ficha» dice de cuál es cada uno. Crear un rapport sigue siendo
    ''' del cliente del selector, y los de otra ficha se abren solo para leer.
    ''' </summary>
    Public ReadOnly Property Equivalentes As Nesto.Modulos.Cliente.CasillaFichasEquivalentes

    Private Async Sub AlCambiarIncluirEquivalentes(sender As Object, e As EventArgs)
        Try
            EstaOcupado = True
            Await CargarListaRapportsAsync()
        Catch ex As Exception
            _dialogService.ShowError("No se han podido cargar los rapports: " & ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Sub

    ' Agrupar por: "grupo", "familia" o "subgrupo"
    Private _agruparPor As String = "grupo"
    Public Property AgruparPor As String
        Get
            Return _agruparPor
        End Get
        Set(value As String)
            If SetProperty(_agruparPor, value) Then
                OnCargarResumenVentas()
                OnPropertyChanged(NameOf(IsAgruparPorGrupo))
                OnPropertyChanged(NameOf(IsAgruparPorFamilia))
                OnPropertyChanged(NameOf(IsAgruparPorSubgrupo))
            End If
        End Set
    End Property

    Private _clienteSeleccionado As String
    Public Property clienteSeleccionado As String
        Get
            Return _clienteSeleccionado
        End Get
        Set(value As String)
            If SetProperty(_clienteSeleccionado, value) Then
                MostrandoDetalleVentas = False
            End If
            cmdCargarListaRapports.NotifyCanExecuteChanged()
            CopiarSeguimientosCommand.NotifyCanExecuteChanged()
            OnPropertyChanged(NameOf(HayClienteSeleccionado))
            ActualizarCintaSugerencias() ' Nesto#557
            ' Nesto#551 (sugerencia 760): al borrar el cliente del selector vuelve la lista del día (en VB, Nothing = "" es True)
            If String.IsNullOrEmpty(_clienteSeleccionado) AndAlso Not _volviendoAHoy Then
                ClienteCompleto = Nothing
                cmdCargarListaRapports.Execute(Nothing) ' Por fecha
            End If
        End Set
    End Property

    ''' <summary>Nesto#551: hay un cliente en el selector (la lista es la suya, no la del día).</summary>
    Public ReadOnly Property HayClienteSeleccionado As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(_clienteSeleccionado)
        End Get
    End Property

    Private _clienteCompleto As Object
    ''' <summary>Nesto#444: ficha completa del cliente del selector de la izquierda, para
    ''' mostrar sus teléfonos directamente, sin cargar ni crear ningún rapport.</summary>
    Public Property ClienteCompleto As Object
        Get
            Return _clienteCompleto
        End Get
        Set(value As Object)
            Dim unused = SetProperty(_clienteCompleto, value)
        End Set
    End Property

    Private _clienteProbabilidadSeleccionado As ClienteProbabilidadVenta
    Public Property ClienteProbabilidadSeleccionado As ClienteProbabilidadVenta
        Get
            Return _clienteProbabilidadSeleccionado
        End Get
        Set(value As ClienteProbabilidadVenta)
            Dim unused = SetProperty(_clienteProbabilidadSeleccionado, value)
            If Not IsNothing(value) Then
                cmdCrearRapport.Execute(value)
            End If
        End Set
    End Property

    Private _contactoSeleccionado As String
    Public Property contactoSeleccionado As String
        Get
            Return _contactoSeleccionado
        End Get
        Set(value As String)
            If SetProperty(_contactoSeleccionado, value) Then
                ActualizarCintaSugerencias() ' Nesto#557: otro contacto, misma sesión, se vuelve a preguntar
            End If
        End Set
    End Property

    Private _estaGenerandoResumen As Boolean
    Public Property EstaGenerandoResumen As Boolean
        Get
            Return _estaGenerandoResumen
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_estaGenerandoResumen, value)
        End Set
    End Property

    Private _estaOcupado As Boolean
    Public Property EstaOcupado As Boolean
        Get
            Return _estaOcupado
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_estaOcupado, value)
        End Set
    End Property

    Private _esUsuarioElVendedor As Boolean = True
    Public Property esUsuarioElVendedor As Boolean
        Get
            Return _esUsuarioElVendedor
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_esUsuarioElVendedor, value)
        End Set
    End Property

    Private _fechaSeleccionada As Date = Date.Today
    Public Property fechaSeleccionada As Date
        Get
            Return _fechaSeleccionada
        End Get
        Set(value As Date)
            Dim unused = SetProperty(_fechaSeleccionada, value)
        End Set
    End Property

    Private _filtro As String
    Public Property Filtro As String
        Get
            Return _filtro
        End Get
        Set(value As String)
            Dim unused = SetProperty(_filtro, value)
            cmdCargarListaRapportsFiltrada.Execute(Nothing)
        End Set
    End Property


    Private _grupoSubgrupoSeleccionado As String
    Public Property GrupoSubgrupoSeleccionado As String
        Get
            Return _grupoSubgrupoSeleccionado
        End Get
        Set(value As String)
            ' Al abrir Rapports, el selector de subgrupos pone «(Todos los subgrupos)» (cadena vacía) donde había
            ' Nothing: es el mismo filtro y no se vuelve a pedir la lista (antes salían dos llamadas seguidas a
            ' api/Clientes/SugerenciasContacto, 07/10/26).
            Dim antes As String = If(_grupoSubgrupoSeleccionado, String.Empty)
            If SetProperty(_grupoSubgrupoSeleccionado, value) AndAlso If(value, String.Empty) <> antes Then
                ActualizarClientesProbabilidad(value)
            End If
        End Set
    End Property

    ' IConActivacion (la región propia, Nesto#490 4C.4): se da de alta en los mensajes de rapports mientras su pestaña está
    ' activa. Hasta el tramo 4 era también el IActiveAware de Prism (misma propiedad), con su evento IsActiveChanged.
    Private _isActive As Boolean
    Public Property IsActive As Boolean Implements IConActivacion.IsActive
        Get
            Return _isActive
        End Get
        Set(value As Boolean)
            If _isActive <> value Then
                _isActive = value

                If _isActive Then
                    OnLoaded()
                Else
                    OnUnloaded()
                End If
            End If
        End Set
    End Property
    Public Property IsAgruparPorFamilia As Boolean
        Get
            Return AgruparPor = "familia"
        End Get
        Set(value As Boolean)
            If value Then
                If AgruparPor <> "familia" Then
                    AgruparPor = "familia"
                    OnPropertyChanged(NameOf(IsAgruparPorFamilia))
                    OnPropertyChanged(NameOf(IsAgruparPorGrupo))
                    OnPropertyChanged(NameOf(IsAgruparPorSubgrupo))
                    OnPropertyChanged(NameOf(AgruparPor))
                End If
            End If
        End Set
    End Property

    Public Property IsAgruparPorGrupo As Boolean
        Get
            Return AgruparPor = "grupo"
        End Get
        Set(value As Boolean)
            If value Then
                If AgruparPor <> "grupo" Then
                    AgruparPor = "grupo"
                    OnPropertyChanged(NameOf(IsAgruparPorFamilia))
                    OnPropertyChanged(NameOf(IsAgruparPorGrupo))
                    OnPropertyChanged(NameOf(IsAgruparPorSubgrupo))
                    OnPropertyChanged(NameOf(AgruparPor))
                End If
            End If
        End Set
    End Property

    Public Property IsAgruparPorSubgrupo As Boolean
        Get
            Return AgruparPor = "subgrupo"
        End Get
        Set(value As Boolean)
            If value Then
                If AgruparPor <> "subgrupo" Then
                    AgruparPor = "subgrupo"
                    OnPropertyChanged(NameOf(IsAgruparPorFamilia))
                    OnPropertyChanged(NameOf(IsAgruparPorGrupo))
                    OnPropertyChanged(NameOf(IsAgruparPorSubgrupo))
                    OnPropertyChanged(NameOf(AgruparPor))
                End If
            End If
        End Set
    End Property
    Public Property IsComparativaAnual As Boolean
        Get
            Return ModoComparativa = "anual"
        End Get
        Set(value As Boolean)
            If value Then
                If ModoComparativa <> "anual" Then
                    ModoComparativa = "anual"
                    OnPropertyChanged(NameOf(IsComparativaAnual))
                    ' También deberías notificar el cambio de ModoComparativa si lo usas en UI
                    OnPropertyChanged(NameOf(ModoComparativa))
                End If
            Else
                If ModoComparativa = "anual" Then
                    ' Cambia a otro valor si el toggle se desmarca, por ejemplo "ultimos12meses"
                    ModoComparativa = "ultimos12meses"
                    OnPropertyChanged(NameOf(IsComparativaAnual))
                    OnPropertyChanged(NameOf(ModoComparativa))
                End If
            End If
        End Set
    End Property
    Public Property IsComparativaUltimos12Meses As Boolean
        Get
            Return ModoComparativa = "ultimos12meses"
        End Get
        Set(value As Boolean)
            If value Then
                If ModoComparativa <> "ultimos12meses" Then
                    ModoComparativa = "ultimos12meses"
                    OnPropertyChanged(NameOf(IsComparativaUltimos12Meses))
                    OnPropertyChanged(NameOf(IsComparativaAnual))
                    OnPropertyChanged(NameOf(ModoComparativa))
                End If
            End If
        End Set
    End Property

    Private _isLoadingClientesProbabilidad As Boolean
    Public Property IsLoadingClientesProbabilidad As Boolean
        Get
            Return _isLoadingClientesProbabilidad
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_isLoadingClientesProbabilidad, value)
        End Set
    End Property

    Private _listaClientesProbabilidad As ObservableCollection(Of ClienteProbabilidadVenta)
    Public Property ListaClientesProbabilidad As ObservableCollection(Of ClienteProbabilidadVenta)
        Get
            Return _listaClientesProbabilidad
        End Get
        Set(value As ObservableCollection(Of ClienteProbabilidadVenta))
            Dim unused = SetProperty(_listaClientesProbabilidad, value)
        End Set
    End Property

    Private _ritmoContacto As RitmoContactoDTO
    ''' <summary>NestoAPI#603: panel de ritmo encima de la lista; Nothing con la API antigua.</summary>
    Public Property RitmoContacto As RitmoContactoDTO
        Get
            Return _ritmoContacto
        End Get
        Set(value As RitmoContactoDTO)
            If SetProperty(_ritmoContacto, value) Then
                OnPropertyChanged(NameOf(HayRitmoContacto))
            End If
        End Set
    End Property

    Public ReadOnly Property HayRitmoContacto As Boolean
        Get
            Return _ritmoContacto IsNot Nothing
        End Get
    End Property

    Private _listaVendedoresSugerencias As New ObservableCollection(Of VendedorSugerencias)
    ''' <summary>Nesto#521: los vendedores cuyas sugerencias puede ver el usuario (el suyo, su equipo o todos).</summary>
    Public Property ListaVendedoresSugerencias As ObservableCollection(Of VendedorSugerencias)
        Get
            Return _listaVendedoresSugerencias
        End Get
        Set(value As ObservableCollection(Of VendedorSugerencias))
            If SetProperty(_listaVendedoresSugerencias, value) Then
                OnPropertyChanged(NameOf(HayVariosVendedoresSugerencias))
            End If
        End Set
    End Property

    ''' <summary>Nesto#521: el desplegable solo sale si hay de quién elegir (jefes de ventas y Dirección).</summary>
    Public ReadOnly Property HayVariosVendedoresSugerencias As Boolean
        Get
            Return _listaVendedoresSugerencias IsNot Nothing AndAlso _listaVendedoresSugerencias.Count > 1
        End Get
    End Property

    Private _vendedorSugerencias As String
    ''' <summary>
    ''' Nesto#521: de qué vendedor se ven los «clientes para contactar». Por defecto, el del usuario. Al cambiarlo se recargan
    ''' la lista, el objetivo del día, las prioridades y la frase de ese vendedor. NO cambia el vendedor de los rapports
    ''' que se crean (siguen con <see cref="vendedor"/>).
    ''' </summary>
    Public Property VendedorSugerencias As String
        Get
            Return If(String.IsNullOrWhiteSpace(_vendedorSugerencias), vendedor, _vendedorSugerencias)
        End Get
        Set(value As String)
            ' El ComboBox puede empujar Nothing al cambiar la lista: no es una elección del usuario.
            If String.IsNullOrWhiteSpace(value) Then
                Return
            End If
            Dim antes As String = VendedorSugerencias
            If SetProperty(_vendedorSugerencias, value.Trim()) AndAlso Not String.Equals(antes?.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase) Then
                ActualizarClientesProbabilidad(If(GrupoSubgrupoSeleccionado, String.Empty))
                ' NestoAPI#593: los cheques pendientes también son del vendedor elegido (si ya se han mirado).
                If _chequesPendientesCargados Then
                    ActualizarChequesPendientes()
                End If
                ' Sugerencia 1539: y los cupones pendientes (si ya se han mirado).
                If _cuponesPendientesCargados Then
                    Dim unusedCupones = CargarCuponesPendientesAsync()
                End If
            End If
        End Set
    End Property

#Region "Cheques regalo (NestoAPI#593)"
    Private _resumenChequesRegalo As ResumenChequesRegalo
    ''' <summary>
    ''' NestoAPI#593: generados, usados, pendientes y caducados por vendedor (los que puede ver el usuario: el suyo, su equipo
    ''' o todos). Nothing si no hay campaña en curso: entonces la pestaña «Cheques regalo» no sale.
    ''' </summary>
    Public Property ResumenChequesRegalo As ResumenChequesRegalo
        Get
            Return _resumenChequesRegalo
        End Get
        Set(value As ResumenChequesRegalo)
            If SetProperty(_resumenChequesRegalo, value) Then
                OnPropertyChanged(NameOf(HayCampanaChequesRegalo))
            End If
        End Set
    End Property

    Public ReadOnly Property HayCampanaChequesRegalo As Boolean
        Get
            Return _resumenChequesRegalo IsNot Nothing AndAlso _resumenChequesRegalo.Campana IsNot Nothing
        End Get
    End Property

    Private _resumenChequesVendedorSeleccionado As ResumenChequesVendedor
    ''' <summary>Al elegir una fila del resumen, la lista de pendientes (y la de clientes para contactar) pasa a ese vendedor.</summary>
    Public Property ResumenChequesVendedorSeleccionado As ResumenChequesVendedor
        Get
            Return _resumenChequesVendedorSeleccionado
        End Get
        Set(value As ResumenChequesVendedor)
            If SetProperty(_resumenChequesVendedorSeleccionado, value) AndAlso value IsNot Nothing AndAlso Not value.EsTotal AndAlso
                    Not String.IsNullOrWhiteSpace(value.Vendedor) Then
                VendedorSugerencias = value.Vendedor
            End If
        End Set
    End Property

    Private _listaChequesPendientes As New ObservableCollection(Of ChequeRegaloPendiente)
    Public Property ListaChequesPendientes As ObservableCollection(Of ChequeRegaloPendiente)
        Get
            Return _listaChequesPendientes
        End Get
        Set(value As ObservableCollection(Of ChequeRegaloPendiente))
            If SetProperty(_listaChequesPendientes, value) Then
                OnPropertyChanged(NameOf(TextoChequesPendientes))
            End If
        End Set
    End Property

    Public ReadOnly Property TextoChequesPendientes As String
        Get
            Dim n As Integer = If(_listaChequesPendientes?.Count, 0)
            Dim deQuien As String = If(String.IsNullOrWhiteSpace(VendedorSugerencias), String.Empty, $" de {VendedorSugerencias.Trim()}")
            Return If(n = 0, $"Ningún cheque sin usar{deQuien}", If(n = 1, $"1 cheque sin usar{deQuien}", $"{n} cheques sin usar{deQuien}"))
        End Get
    End Property

    Private _isLoadingChequesRegalo As Boolean
    Public Property IsLoadingChequesRegalo As Boolean
        Get
            Return _isLoadingChequesRegalo
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_isLoadingChequesRegalo, value)
        End Set
    End Property

    Private _mostrandoChequesRegalo As Boolean
    ''' <summary>La pestaña «Cheques regalo» está elegida: la primera vez se cargan los pendientes del vendedor.</summary>
    Public Property MostrandoChequesRegalo As Boolean
        Get
            Return _mostrandoChequesRegalo
        End Get
        Set(value As Boolean)
            If SetProperty(_mostrandoChequesRegalo, value) AndAlso value AndAlso Not _chequesPendientesCargados Then
                ActualizarChequesPendientes()
            End If
        End Set
    End Property

    Private _chequesPendientesCargados As Boolean
    Private _cargaChequesPendientes As Integer

    ''' <summary>Abre un fichero con el programa del sistema (el PDF de la factura) o un enlace (WhatsApp). Sustituible en pruebas.</summary>
    Public Property AbrirConElSistema As Action(Of String) = Sub(ruta) Process.Start(New ProcessStartInfo(ruta) With {.UseShellExecute = True})

    Public Property AbrirFacturaChequeCommand As RelayCommand(Of ChequeRegaloPendiente)
    Public Property LlamarChequeCommand As RelayCommand(Of ChequeRegaloPendiente)
    Public Property WhatsAppChequeCommand As RelayCommand(Of ChequeRegaloPendiente)

    Public Async Function CargarResumenChequesRegaloAsync() As Task
        Try
            ResumenChequesRegalo = Await servicio.CargarResumenChequesRegalo()
        Catch
            ResumenChequesRegalo = Nothing
        End Try
    End Function

    Private Async Sub ActualizarChequesPendientes()
        Try
            Await CargarChequesPendientesAsync()
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Los cheques sin usar del vendedor elegido en el desplegable (como los clientes para contactar), los que caducan antes
    ''' primero. Si se cambia de vendedor con una carga en marcha, solo se pinta la última.
    ''' </summary>
    Public Async Function CargarChequesPendientesAsync() As Task
        _cargaChequesPendientes += 1
        Dim estaCarga As Integer = _cargaChequesPendientes
        _chequesPendientesCargados = True
        IsLoadingChequesRegalo = True
        Try
            Dim lista = Await servicio.CargarChequesRegaloPendientes(VendedorSugerencias)
            If estaCarga <> _cargaChequesPendientes Then
                Return
            End If
            ListaChequesPendientes = New ObservableCollection(Of ChequeRegaloPendiente)(If(lista, New List(Of ChequeRegaloPendiente)))
        Finally
            If estaCarga = _cargaChequesPendientes Then
                IsLoadingChequesRegalo = False
            End If
        End Try
    End Function

    Private Async Sub OnAbrirFacturaCheque(cheque As ChequeRegaloPendiente)
        Await AbrirFacturaChequeAsync(cheque)
    End Sub

    Public Async Function AbrirFacturaChequeAsync(cheque As ChequeRegaloPendiente) As Task
        If cheque Is Nothing OrElse Not cheque.TieneFactura Then
            Return
        End If
        Try
            IsLoadingChequesRegalo = True
            Dim pdf As Byte() = Await servicio.DescargarFacturaPdf(cheque.EmpresaFactura, cheque.FacturaOrigen)
            Dim limpio As String = New String(cheque.FacturaOrigen.Trim().Select(Function(c) If(IO.Path.GetInvalidFileNameChars().Contains(c), "_"c, c)).ToArray())
            Dim ruta As String = IO.Path.Combine(IO.Path.GetTempPath(), $"Factura_{limpio}.pdf")
            IO.File.WriteAllBytes(ruta, pdf)
            AbrirConElSistema.Invoke(ruta)
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        Finally
            IsLoadingChequesRegalo = False
        End Try
    End Function

    Private Async Sub OnLlamarCheque(cheque As ChequeRegaloPendiente)
        Await LlamarChequeAsync(cheque)
    End Sub

    ''' <summary>Como al pinchar en «clientes para contactar»: abre un rapport nuevo de tipo Teléfono de ese cliente.</summary>
    Public Async Function LlamarChequeAsync(cheque As ChequeRegaloPendiente) As Task
        If cheque Is Nothing Then
            Return
        End If
        Await CrearRapportAsync(cheque.Cliente?.Trim(), cheque.Contacto?.Trim(), TIPO_RAPPORT_TELEFONO)
    End Function

    Private Async Sub OnWhatsAppCheque(cheque As ChequeRegaloPendiente)
        Await WhatsAppChequeAsync(cheque)
    End Sub

    ''' <summary>Abre el chat de WhatsApp con el móvil de la ficha (si tiene) y un rapport nuevo de tipo WhatsApp.</summary>
    Public Async Function WhatsAppChequeAsync(cheque As ChequeRegaloPendiente) As Task
        If cheque Is Nothing Then
            Return
        End If
        Await WhatsAppClienteAsync(cheque.Cliente, cheque.Contacto, cheque.Movil)
    End Function

    ''' <summary>Cheques y cupones (sugerencia 1539): abre el chat de WhatsApp con el móvil (si hay) y un rapport nuevo de tipo WhatsApp.</summary>
    Private Async Function WhatsAppClienteAsync(cliente As String, contacto As String, movil As String) As Task
        Dim enlace As String = TelefonoHelper.EnlaceWhatsApp(movil)
        If enlace IsNot Nothing Then
            Try
                AbrirConElSistema.Invoke(enlace)
            Catch ex As Exception
                _dialogService.ShowError($"No se ha podido abrir WhatsApp: {ex.Message}")
            End Try
        End If
        Await CrearRapportAsync(cliente?.Trim(), contacto?.Trim(), TIPO_RAPPORT_WHATSAPP)
    End Function

    Public Const TIPO_RAPPORT_TELEFONO As String = "T"
    Public Const TIPO_RAPPORT_WHATSAPP As String = "W"
#End Region

#Region "Cupones (sugerencia 1539)"
    ' Calca la pestaña «Cheques regalo»: resumen por vendedor (lo que deja ver la API) y los pendientes del vendedor del
    ' desplegable. A diferencia del cheque, la pestaña sale siempre (no depende de una campaña) y todo se pide la primera vez
    ' que se abre. Con 403, 404 (una API anterior) o un error, la pestaña se queda vacía con un aviso sobrio, sin ventanas de error.
    Public Const TEXTO_CUPONES_NO_DISPONIBLES As String = "Los cupones no están disponibles en este momento."

    Private _resumenCupones As ResumenCupones
    Public Property ResumenCupones As ResumenCupones
        Get
            Return _resumenCupones
        End Get
        Set(value As ResumenCupones)
            Dim unused = SetProperty(_resumenCupones, value)
        End Set
    End Property

    Private _resumenCuponesNoDisponible As Boolean
    Private _cuponesPendientesNoDisponibles As Boolean

    ''' <summary>El aviso sobrio de la pestaña cuando la API no da los cupones (403, 404 o error); vacío si todo ha ido bien.</summary>
    Public ReadOnly Property TextoAvisoCupones As String
        Get
            Return If(_resumenCuponesNoDisponible OrElse _cuponesPendientesNoDisponibles, TEXTO_CUPONES_NO_DISPONIBLES, String.Empty)
        End Get
    End Property

    Public ReadOnly Property HayAvisoCupones As Boolean
        Get
            Return Not String.IsNullOrEmpty(TextoAvisoCupones)
        End Get
    End Property

    Private _resumenCuponesVendedorSeleccionado As ResumenCuponesVendedor
    ''' <summary>Al elegir una fila del resumen, la lista de pendientes (y la de clientes para contactar) pasa a ese vendedor.</summary>
    Public Property ResumenCuponesVendedorSeleccionado As ResumenCuponesVendedor
        Get
            Return _resumenCuponesVendedorSeleccionado
        End Get
        Set(value As ResumenCuponesVendedor)
            If SetProperty(_resumenCuponesVendedorSeleccionado, value) AndAlso value IsNot Nothing AndAlso Not value.EsTotal AndAlso
                    Not String.IsNullOrWhiteSpace(value.Vendedor) Then
                VendedorSugerencias = value.Vendedor
            End If
        End Set
    End Property

    Private _listaCuponesPendientes As New ObservableCollection(Of CuponPendiente)
    Public Property ListaCuponesPendientes As ObservableCollection(Of CuponPendiente)
        Get
            Return _listaCuponesPendientes
        End Get
        Set(value As ObservableCollection(Of CuponPendiente))
            If SetProperty(_listaCuponesPendientes, value) Then
                OnPropertyChanged(NameOf(TextoCuponesPendientes))
            End If
        End Set
    End Property

    Public ReadOnly Property TextoCuponesPendientes As String
        Get
            Dim n As Integer = If(_listaCuponesPendientes?.Count, 0)
            Dim deQuien As String = If(String.IsNullOrWhiteSpace(VendedorSugerencias), String.Empty, $" de {VendedorSugerencias.Trim()}")
            Return If(n = 0, $"Ningún cupón sin gastar{deQuien}", If(n = 1, $"1 cupón sin gastar{deQuien}", $"{n} cupones sin gastar{deQuien}"))
        End Get
    End Property

    Private _isLoadingCupones As Boolean
    Public Property IsLoadingCupones As Boolean
        Get
            Return _isLoadingCupones
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_isLoadingCupones, value)
        End Set
    End Property

    Private _mostrandoCupones As Boolean
    ''' <summary>La pestaña «Cupones» está elegida: la primera vez se cargan el resumen y los pendientes del vendedor.</summary>
    Public Property MostrandoCupones As Boolean
        Get
            Return _mostrandoCupones
        End Get
        Set(value As Boolean)
            If SetProperty(_mostrandoCupones, value) AndAlso value AndAlso Not _cuponesPendientesCargados Then
                Dim unused = CargarCuponesAsync()
            End If
        End Set
    End Property

    Private _cuponesPendientesCargados As Boolean
    Private _cargaCuponesPendientes As Integer

    Public Property LlamarCuponCommand As RelayCommand(Of CuponPendiente)
    Public Property WhatsAppCuponCommand As RelayCommand(Of CuponPendiente)

    Private Sub NotificarAvisoCupones()
        OnPropertyChanged(NameOf(TextoAvisoCupones))
        OnPropertyChanged(NameOf(HayAvisoCupones))
    End Sub

    ''' <summary>El resumen y los pendientes a la vez. Nunca lanza: lo que falle deja la pestaña vacía con el aviso.</summary>
    Public Async Function CargarCuponesAsync() As Task
        Dim cargaResumen As Task = CargarResumenCuponesAsync()
        Await CargarCuponesPendientesAsync()
        Await cargaResumen
    End Function

    Public Async Function CargarResumenCuponesAsync() As Task
        Dim resumen As ResumenCupones = Nothing
        Try
            resumen = Await servicio.CargarResumenCupones()
        Catch
            resumen = Nothing
        End Try
        ResumenCupones = resumen
        _resumenCuponesNoDisponible = resumen Is Nothing
        NotificarAvisoCupones()
    End Function

    ''' <summary>
    ''' Los cupones sin gastar del vendedor elegido en el desplegable, el que caduca antes primero (lo ordena la API). Si se
    ''' cambia de vendedor con una carga en marcha, solo se pinta la última.
    ''' </summary>
    Public Async Function CargarCuponesPendientesAsync() As Task
        _cargaCuponesPendientes += 1
        Dim estaCarga As Integer = _cargaCuponesPendientes
        _cuponesPendientesCargados = True
        IsLoadingCupones = True
        Try
            Dim lista As List(Of CuponPendiente) = Nothing
            Try
                lista = Await servicio.CargarCuponesPendientes(VendedorSugerencias)
            Catch
                lista = Nothing
            End Try
            If estaCarga <> _cargaCuponesPendientes Then
                Return
            End If
            _cuponesPendientesNoDisponibles = lista Is Nothing
            ListaCuponesPendientes = New ObservableCollection(Of CuponPendiente)(If(lista, New List(Of CuponPendiente)))
            NotificarAvisoCupones()
        Finally
            If estaCarga = _cargaCuponesPendientes Then
                IsLoadingCupones = False
            End If
        End Try
    End Function

    Private Async Sub OnLlamarCupon(cupon As CuponPendiente)
        Await LlamarCuponAsync(cupon)
    End Sub

    ''' <summary>Como en los cheques: abre un rapport nuevo de tipo Teléfono de ese cliente.</summary>
    Public Async Function LlamarCuponAsync(cupon As CuponPendiente) As Task
        If cupon Is Nothing Then
            Return
        End If
        Await CrearRapportAsync(cupon.Cliente?.Trim(), cupon.Contacto?.Trim(), TIPO_RAPPORT_TELEFONO)
    End Function

    Private Async Sub OnWhatsAppCupon(cupon As CuponPendiente)
        Await WhatsAppCuponAsync(cupon)
    End Sub

    ''' <summary>Como en los cheques: WhatsApp con su móvil (si tiene) y un rapport nuevo de tipo WhatsApp.</summary>
    Public Async Function WhatsAppCuponAsync(cupon As CuponPendiente) As Task
        If cupon Is Nothing Then
            Return
        End If
        Await WhatsAppClienteAsync(cupon.Cliente, cupon.Contacto, cupon.Movil)
    End Function
#End Region

    Private _listaEstadosRapport As List(Of idShortDescripcion)
    Public Property listaEstadosRapport As List(Of idShortDescripcion)
        Get
            Return _listaEstadosRapport
        End Get
        Set(value As List(Of idShortDescripcion))
            Dim unused = SetProperty(_listaEstadosRapport, value)
        End Set
    End Property

    Private _listaRapports As ObservableCollection(Of SeguimientoClienteDTO)
    Public Property listaRapports As ObservableCollection(Of SeguimientoClienteDTO)
        Get
            Return _listaRapports
        End Get
        Set(value As ObservableCollection(Of SeguimientoClienteDTO))
            Dim unused = SetProperty(_listaRapports, value)
        End Set
    End Property

    Private _listaTiposRapports As List(Of idDescripcion)
    Public Property listaTiposRapports As List(Of idDescripcion)
        Get
            Return _listaTiposRapports
        End Get
        Set(value As List(Of idDescripcion))
            Dim unused = SetProperty(_listaTiposRapports, value)
        End Set
    End Property


    ' Modo de comparativa: "anual" o "ultimos12meses"
    Private _modoComparativa As String = "anual"
    Public Property ModoComparativa As String
        Get
            Return _modoComparativa
        End Get
        Set(value As String)
            If SetProperty(_modoComparativa, value) Then
                OnCargarResumenVentas()
                OnPropertyChanged(NameOf(IsComparativaAnual))
                OnPropertyChanged(NameOf(IsComparativaUltimos12Meses))
            End If
        End Set
    End Property

    Private _rapportSeleccionado As SeguimientoClienteDTO
    Public Property rapportSeleccionado As SeguimientoClienteDTO
        Get
            Return _rapportSeleccionado
        End Get
        Set(value As SeguimientoClienteDTO)
            Try
                SyncLock _syncLock
                    ' Nesto#445: al desmontar/remontar la pestaña o recargar la lista, el
                    ' DataGrid empuja Nothing (o reasigna el mismo rapport) por el binding;
                    ' si eso vaciara la región de detalle se perdería el rapport a medio
                    ' escribir. Solo se navega cuando se selecciona de verdad OTRO rapport.
                    If Not SetProperty(_rapportSeleccionado, value) OrElse value Is Nothing Then
                        Exit Property
                    End If
                    Application.Current.Dispatcher.Invoke(Sub()
                                                              Dim parameters As New ParametrosNavegacion From {
                                                                  {"rapportParameter", rapportSeleccionado}
                                                              }
                                                              ' NestoAPI#876: el de otra ficha equivalente se abre solo para leer
                                                              If rapportSeleccionado.EsDeOtraFicha Then
                                                                  parameters.Add(RapportViewModel.PARAMETRO_SOLO_LECTURA, Nesto.Modulos.Cliente.ReglasPantallaEquivalentes.MOTIVO_SOLO_LECTURA)
                                                              End If
                                                              ' SingleActiveRegion + IsNavigationTarget=>False acumulaba la vista de rapport
                                                              ' anterior en region.Views al cambiar de rapport seleccionado (solo
                                                              ' desactivada, no eliminada). Quitamos las previas antes de navegar.
                                                              navegacion.QuitarVistas("RapportDetailRegion")
                                                              navegacion.RequestNavigate("RapportDetailRegion", "RapportView", parameters)
                                                          End Sub)
                End SyncLock
            Catch
                _dialogService.ShowError("No se ha podido actualizar el rapport seleccionado")
            End Try
        End Set
    End Property

    Private _resumenListaRapports As String
    Public Property ResumenListaRapports As String
        Get
            Return _resumenListaRapports
        End Get
        Set(value As String)
            Dim unused = SetProperty(_resumenListaRapports, value)
        End Set
    End Property

    Private _resumenVentasCliente As ResumenVentasClienteResponse
    Public Property ResumenVentasCliente As ResumenVentasClienteResponse
        Get
            Return _resumenVentasCliente
        End Get
        Set(value As ResumenVentasClienteResponse)
            Dim unused = SetProperty(_resumenVentasCliente, value)
        End Set
    End Property

    Private _detalleVentasProductos As ResumenVentasClienteResponse
    Public Property DetalleVentasProductos As ResumenVentasClienteResponse
        Get
            Return _detalleVentasProductos
        End Get
        Set(value As ResumenVentasClienteResponse)
            Dim unused = SetProperty(_detalleVentasProductos, value)
        End Set
    End Property

    Private _mostrandoDetalleVentas As Boolean = False
    Public Property MostrandoDetalleVentas As Boolean
        Get
            Return _mostrandoDetalleVentas
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_mostrandoDetalleVentas, value)
            OnPropertyChanged(NameOf(MostrandoResumenVentas))
        End Set
    End Property

    Public ReadOnly Property MostrandoResumenVentas As Boolean
        Get
            Return Not MostrandoDetalleVentas
        End Get
    End Property

    Private _filtroDetalleVentas As String
    Public Property FiltroDetalleVentas As String
        Get
            Return _filtroDetalleVentas
        End Get
        Set(value As String)
            Dim unused = SetProperty(_filtroDetalleVentas, value)
        End Set
    End Property

    Public ReadOnly Property SubtituloResumenVentas As String
        Get
            Return If(ResumenVentasCliente IsNot Nothing,
                $"Comparado con las ventas del {ResumenVentasCliente.FechaDesdeAnterior:dd/MM/yy} al {ResumenVentasCliente.FechaHastaAnterior:dd/MM/yy}",
                String.Empty)
        End Get
    End Property

    Private _puedeCopiarSeguimientos As Boolean = False
    Public Property PuedeCopiarSeguimientos As Boolean
        Get
            Return _puedeCopiarSeguimientos
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_puedeCopiarSeguimientos, value)
        End Set
    End Property

    Private ReadOnly _syncLock As New Object()

    Private _tipoRapportSeleccionado As idDescripcion
    Public Property TipoRapportSeleccionado As idDescripcion
        Get
            Return _tipoRapportSeleccionado
        End Get
        Set(ByVal value As idDescripcion)
            If SetProperty(_tipoRapportSeleccionado, value) Then
                ActualizarClientesProbabilidad(GrupoSubgrupoSeleccionado)
                Dim unused = configuracion.GuardarParametro(_empresaPorDefecto, Parametros.Claves.UltTipoSeguimientoCliente, _tipoRapportSeleccionado.id)
            End If
        End Set
    End Property

    Public ReadOnly Property TituloResumenVentas As String
        Get
            Return If(ResumenVentasCliente IsNot Nothing,
                $"Resumen de ventas del cliente del {ResumenVentasCliente.FechaDesdeActual:dd/MM/yy} al {ResumenVentasCliente.FechaHastaActual:dd/MM/yy}",
                "Resumen de ventas del cliente")
        End Get
    End Property

#End Region

#Region "Comandos"
    ''' <summary>
    ''' Sugerencia 1776 (Sancho, Carlos 23/12/26): manda al correo del usuario el Excel (aquí Excel no tiene licencia) de las fichas de la cartera con las que cada vendedor no ha
    ''' hablado en el último mes (las llamadas «no contactado» no cuentan). Cuadra con la cobertura de cartera del correo diario de
    ''' rapports. Qué vendedores salen lo decide la API con el usuario: su equipo, o todos si puede ver los rapports de todos.
    ''' </summary>
    Public ReadOnly Property FichasSinContactarCommand As AsyncRelayCommand

    Friend Async Function DescargarFichasSinContactarAsync() As Task
        Try
            Dim correo As String = Await servicio.EnviarFichasSinContactarPorCorreo()
            _dialogService.ShowNotification("Fichas sin contactar", $"Le hemos mandado el Excel a {correo}. Llegará en un momento.")
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido mandar la lista de fichas sin contactar: " & ex.Message)
        End Try
    End Function

    ''' <summary>
    ''' Sugerencia 1795 (Sancho): el informe completo de clientes. Pregunta el periodo y se lo pide a la API, que lo prepara aparte y se lo
    ''' manda por correo al usuario (en el escritorio remoto no se abre Excel). Qué cartera sale lo decide la API con el usuario.
    ''' </summary>
    Public ReadOnly Property InformeClientesCommand As RelayCommand

    Private Sub OnInformeClientes()
        _dialogService.ShowDialog("PeriodoInformeClientesDialog", New ParametrosDialogo(), Async Sub(result)
                                                                                                If result?.Result = ResultadoBoton.OK Then
                                                                                                    Await PedirInformeClientesAsync(
                                                                                                        result.Parameters.GetValue(Of Date)(PeriodoInformeClientesDialogViewModel.DESDE),
                                                                                                        result.Parameters.GetValue(Of Date)(PeriodoInformeClientesDialogViewModel.HASTA))
                                                                                                End If
                                                                                            End Sub)
    End Sub

    Public Async Function PedirInformeClientesAsync(desde As Date, hasta As Date) As Task
        Try
            Dim mensaje As String = Await servicio.PedirInformeClientesPorCorreo(desde, hasta)
            _dialogService.ShowNotification("Informe completo de clientes", mensaje)
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido pedir el informe completo de clientes: " & ex.Message)
        End Try
    End Function

    Private _cmdAbrirModulo As RelayCommand(Of Object)
    Public Property cmdAbrirModulo As RelayCommand(Of Object)
        Get
            Return _cmdAbrirModulo
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdAbrirModulo, value)
        End Set
    End Property
    Private Function CanAbrirModulo(arg As Object) As Boolean
        Return True
    End Function
    Private Sub OnAbrirModulo(arg As Object)
        navegacion.RequestNavigate("MainRegion", "ListaRapportsView")
    End Sub


    Public Property CambiarModoComparativaCommand As RelayCommand(Of String)
    Public Property CambiarAgruparPorCommand As RelayCommand(Of String)
    Private Async Sub OnCargarResumenVentas()
        MostrandoDetalleVentas = False
        Await LlamarApiResumenVentasAsync()
    End Sub


    Private _cmdCargarListaRapports As RelayCommand(Of Object)
    Public Property cmdCargarListaRapports As RelayCommand(Of Object)
        Get
            Return _cmdCargarListaRapports
        End Get
        Private Set(value As RelayCommand(Of Object))
            Dim unused = SetProperty(_cmdCargarListaRapports, value)
        End Set
    End Property
    Private Function CanCargarListaRapports(arg As Object) As Boolean
        Return Not IsNothing(clienteSeleccionado) Or Not IsNothing(fechaSeleccionada)
    End Function
    Private Async Sub OnCargarListaRapports(arg As Object)
        Await CargarListaRapportsAsync()
    End Sub

    ''' <summary>
    ''' Nesto#488: la carga es una Function que se espera (no un Async Sub lanzado con Task.Run): así
    ''' quien la llama sabe cuándo ha terminado y todo sigue en el hilo de la UI. Con el RelayCommand de
    ''' CommunityToolkit, un NotifyCanExecuteChanged desde un hilo del pool toca los botones fuera de su hilo.
    ''' </summary>
    Public Async Function CargarListaRapportsAsync() As Task
        Await LeerAlcanceAsync() ' Sugerencia 1628: para pintar el interruptor al abrir la pantalla (una vez)
        If IsNothing(vendedor) Then
            vendedor = Await configuracion.leerParametro(_empresaPorDefecto, "Vendedor")
        End If
        ResumenListaRapports = String.Empty
        ' Nesto#551: con el selector vacío ("" o Nothing) la lista es la del día, no la de un cliente en blanco
        If Not String.IsNullOrWhiteSpace(clienteSeleccionado) Then
            ' NestoAPI#876: otro cliente → la casilla se apaga y se mira si tiene fichas equivalentes
            If Not Nesto.Modulos.Cliente.ReglasPantallaEquivalentes.MismoCliente(Equivalentes.Cliente, clienteSeleccionado) Then
                Await Equivalentes.ComprobarAsync(_empresaPorDefecto, clienteSeleccionado)
            End If
            Dim incluir As Boolean = Equivalentes.Incluir
            Dim lista As ObservableCollection(Of SeguimientoClienteDTO) = If(incluir,
                Await servicio.cargarListaRapports(_empresaPorDefecto, clienteSeleccionado, contactoSeleccionado, True),
                Await servicio.cargarListaRapports(_empresaPorDefecto, clienteSeleccionado, contactoSeleccionado))
            MarcarFichas(lista, incluir, clienteSeleccionado)
            listaRapports = lista
            Await LlamarApiResumenVentasAsync()
        Else
            If Equivalentes.Cliente IsNot Nothing Then
                Await Equivalentes.ComprobarAsync(_empresaPorDefecto, Nothing) ' sin cliente, sin casilla
            End If
            Dim parametroVendedor As String
            parametroVendedor = IIf(esUsuarioElVendedor, configuracion.usuario, vendedor)
            listaRapports = Await servicio.cargarListaRapports(parametroVendedor, fechaSeleccionada)
            rapportSeleccionado = listaRapports.FirstOrDefault
        End If
        GenerarResumenCommand.NotifyCanExecuteChangedEnUi()
    End Function

    ''' <summary>NestoAPI#876: marca los rapports de otra ficha equivalente (solo con la casilla marcada).</summary>
    Public Shared Sub MarcarFichas(lista As IEnumerable(Of SeguimientoClienteDTO), incluir As Boolean, cliente As String)
        If lista Is Nothing Then
            Return
        End If
        For Each r In lista
            If r IsNot Nothing Then
                r.EsDeOtraFicha = incluir AndAlso Nesto.Modulos.Cliente.ReglasPantallaEquivalentes.EsDeOtraFicha(r.Cliente, cliente)
            End If
        Next
    End Sub

    Private _cmdCargarListaRapportsFiltrada As RelayCommand
    Public Property cmdCargarListaRapportsFiltrada As RelayCommand
        Get
            Return _cmdCargarListaRapportsFiltrada
        End Get
        Private Set(value As RelayCommand)
            Dim unused = SetProperty(_cmdCargarListaRapportsFiltrada, value)
        End Set
    End Property
    Private Function CanCargarListaRapportsFiltrada() As Boolean
        Return Not IsNothing(Filtro)
    End Function
    Private Sub OnCargarListaRapportsFiltrada()
        UltimaBusqueda = CargarListaRapportsFiltradaAsync()
    End Sub

    ''' <summary>La última búsqueda lanzada por el comando o por el interruptor (para esperarla en las pruebas).</summary>
    Private _ultimaBusqueda As Task = Task.CompletedTask
    Public Property UltimaBusqueda As Task
        Get
            Return _ultimaBusqueda
        End Get
        Private Set(value As Task)
            _ultimaBusqueda = value
        End Set
    End Property

    ''' <summary>
    ''' Sugerencia 1628 (Carlos 10/12/26): la búsqueda por una palabra. Con la API nueva, el alcance lo decide la API con el token: los
    ''' rapports de SUS clientes (los de su equipo, aunque los escribiera el vendedor anterior) o, con el interruptor y si puede, los de
    ''' todos. Sin texto, vuelve la lista de antes (la del día o la del cliente) en vez de pedir todos los rapports. Con la API anterior
    ''' (o si no se puede saber), como siempre.
    ''' </summary>
    Public Async Function CargarListaRapportsFiltradaAsync() As Task
        Try
            EstaOcupado = True
            Await LeerAlcanceAsync()
            If _apiSinAlcance Then
                Dim todosLosClientes As String = Await configuracion.leerParametro(_empresaPorDefecto, Parametros.Claves.PermitirVerClientesTodosLosVendedores)
                listaRapports = If(Parametros.EsSi(todosLosClientes),
                    Await servicio.cargarListaRapportsFiltrada(String.Empty, Filtro),
                    Await servicio.cargarListaRapportsFiltrada(vendedor, Filtro))
            ElseIf String.IsNullOrWhiteSpace(Filtro) Then
                Await CargarListaRapportsAsync()
                Return
            Else
                listaRapports = Await servicio.BuscarRapportsConAlcance(Filtro, PuedeVerTodosLosVendedores AndAlso VerTodosLosVendedores)
            End If
            rapportSeleccionado = listaRapports?.FirstOrDefault
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Function

    Private _alcanceLeido As Boolean
    Private _apiSinAlcance As Boolean
    Private _leyendoPreferencia As Boolean

    ''' <summary>
    ''' Sugerencia 1628: una vez por pantalla, si la API deja pedir los rapports de todos los vendedores y, si deja, la posición guardada
    ''' del interruptor (parámetro RapportsVerTodosLosVendedores; sin fila o si falla, solo los suyos). Nunca lanza.
    ''' </summary>
    Friend Async Function LeerAlcanceAsync() As Task
        If _alcanceLeido Then
            Return
        End If
        _alcanceLeido = True
        Dim puede As Boolean? = Nothing
        Try
            puede = Await servicio.PuedeVerRapportsTodosLosVendedores()
        Catch
            puede = Nothing
        End Try
        If Not puede.HasValue Then
            _apiSinAlcance = True
            Return
        End If
        PuedeVerTodosLosVendedores = puede.Value
        If Not puede.Value Then
            Return
        End If
        Try
            _leyendoPreferencia = True
            VerTodosLosVendedores = Parametros.EsSi(Await configuracion.leerParametro(_empresaPorDefecto, Parametros.Claves.RapportsVerTodosLosVendedores))
        Catch
            VerTodosLosVendedores = False
        Finally
            _leyendoPreferencia = False
        End Try
    End Function

    Private _puedeVerTodosLosVendedores As Boolean
    ''' <summary>Sugerencia 1628: el interruptor «Ver rapports de todos los vendedores» solo se ve si la API dice que puede.</summary>
    Public Property PuedeVerTodosLosVendedores As Boolean
        Get
            Return _puedeVerTodosLosVendedores
        End Get
        Private Set(value As Boolean)
            Dim unused = SetProperty(_puedeVerTodosLosVendedores, value)
        End Set
    End Property

    Private _verTodosLosVendedores As Boolean
    ''' <summary>
    ''' Sugerencia 1628: el interruptor. Desmarcado (por defecto) = solo los rapports de sus clientes. Al cambiarlo se guarda por usuario y,
    ''' si hay una palabra buscada, se vuelve a buscar.
    ''' </summary>
    Public Property VerTodosLosVendedores As Boolean
        Get
            Return _verTodosLosVendedores
        End Get
        Set(value As Boolean)
            If Not SetProperty(_verTodosLosVendedores, value) OrElse _leyendoPreferencia Then
                Return
            End If
            GuardarPreferenciaVerTodos(value)
            If Not String.IsNullOrWhiteSpace(Filtro) Then
                UltimaBusqueda = CargarListaRapportsFiltradaAsync()
            End If
        End Set
    End Property

    Private Async Sub GuardarPreferenciaVerTodos(valor As Boolean)
        Try
            Await configuracion.GuardarParametro(_empresaPorDefecto, Parametros.Claves.RapportsVerTodosLosVendedores, If(valor, "1", "0"))
        Catch
            ' Es una preferencia: si no se guarda, la próxima vez sale como estaba
        End Try
    End Sub



    Private _cmdCrearRapport As RelayCommand(Of ClienteProbabilidadVenta)
    Public Property cmdCrearRapport As RelayCommand(Of ClienteProbabilidadVenta)
        Get
            Return _cmdCrearRapport
        End Get
        Private Set(value As RelayCommand(Of ClienteProbabilidadVenta))
            Dim unused = SetProperty(_cmdCrearRapport, value)
        End Set
    End Property

    Private Function CanCrearRapport(cliente As ClienteProbabilidadVenta) As Boolean
        Return True
    End Function
    Private Async Sub OnCrearRapport(cliente As ClienteProbabilidadVenta)
        Await CrearRapportAsync(cliente?.cliente, cliente?.contacto, TipoRapportSeleccionado.id)
    End Sub

    ''' <summary>
    ''' Un rapport nuevo (sin guardar) del cliente, con el vendedor del usuario y el tipo indicado; antes carga sus rapports.
    ''' NestoAPI#593: lo usan también los botones de llamar/WhatsApp de los cheques.
    ''' Nesto#551 (sugerencia 760, DLopez): sin cliente (el botón «Crear Rapport»), el rapport sale con el cliente y el contacto
    ''' que haya en el selector, como en NestoApp; sus rapports ya están cargados y no se vuelven a pedir. Sin nada en el
    ''' selector, un rapport en blanco.
    ''' </summary>
    Public Async Function CrearRapportAsync(cliente As String, contacto As String, tipo As String) As Task

        If Not IsNothing(cliente) Then
            clienteSeleccionado = cliente
            contactoSeleccionado = contacto
            Try
                ' Nesto#488: esperar la carga DE VERDAD y en el hilo de la UI. Con Task.Run(Execute) el Async Sub
                ' seguía en el pool: la lista cargada podía llegar después y pisar el rapport nuevo.
                Await CargarListaRapportsAsync()
            Catch
                _dialogService.ShowError("No se ha podido cargar la lista de rapports")
            End Try
        ElseIf HayClienteSeleccionado Then
            cliente = clienteSeleccionado.Trim()
            contacto = contactoSeleccionado?.Trim()
        End If


        Dim rapportNuevo As New SeguimientoClienteDTO With {
            .Empresa = _empresaPorDefecto,
            .Estado = SeguimientoClienteDTO.EstadoSeguimientoDTO.Vigente,
            .Fecha = IIf(fechaSeleccionada >= Today, Now, fechaSeleccionada),
            .Tipo = tipo,
            .TipoCentro = SeguimientoClienteDTO.TiposCentro.NoSeSabe,
            .Vendedor = vendedor,
            .Usuario = configuracion.usuario
        }

        If Not IsNothing(cliente) Then
            rapportNuevo.Cliente = cliente
            rapportNuevo.Contacto = contacto
        End If

        'no entiendo por qué es necesaria esta línea
        'pero si la quitamos solo crea bien un rapport de cada dos
        rapportSeleccionado = Nothing

        rapportSeleccionado = rapportNuevo
        If IsNothing(listaRapports) Then
            listaRapports = New ObservableCollection(Of SeguimientoClienteDTO)
        End If
        listaRapports.Add(rapportNuevo)
    End Function

#Region "Nesto#551: volver a los rapports del día"

    ''' <summary>
    ''' Sugerencia 760 (DLopez): al abrir Rapports salen los del día, pero en cuanto se busca un cliente solo se podían volver a
    ''' ver cerrando y abriendo la pestaña. El botón vacía el selector (cliente, contacto y ficha), pone la fecha de hoy y carga
    ''' la lista del día del usuario. Un rapport a medio escribir de otro cliente sigue en su pestaña de detalle.
    ''' </summary>
    Public Property VerRapportsDeHoyCommand As RelayCommand

    ' Mientras se vacía el selector desde aquí, su setter no lanza su propia carga (la hacemos nosotros, esperada).
    Private _volviendoAHoy As Boolean

    Private Async Sub OnVerRapportsDeHoy()
        Await VerRapportsDeHoyAsync()
    End Sub

    Public Async Function VerRapportsDeHoyAsync() As Task
        _volviendoAHoy = True
        Try
            fechaSeleccionada = Today
            clienteSeleccionado = Nothing
            contactoSeleccionado = Nothing
            ClienteCompleto = Nothing
        Finally
            _volviendoAHoy = False
        End Try
        Try
            Await CargarListaRapportsAsync()
        Catch ex As Exception
            _dialogService.ShowError("No se han podido cargar los rapports de hoy: " & ex.Message)
        End Try
    End Function

#End Region

    Public Property GenerarResumenCommand As RelayCommand
    Private Function CanGenerarResumen() As Boolean
        Return Not IsNothing(clienteSeleccionado) AndAlso listaRapports IsNot Nothing AndAlso listaRapports.Count > 10 AndAlso String.IsNullOrEmpty(ResumenListaRapports)
    End Function
    Private Async Sub OnGenerarResumen()
        If Not CanGenerarResumen() Then Exit Sub

        Try
            EstaGenerandoResumen = True
            ResumenListaRapports = If(Equivalentes.Incluir,
                Await servicio.CargarResumenRapports(_empresaPorDefecto, clienteSeleccionado, contactoSeleccionado, True),
                Await servicio.CargarResumenRapports(_empresaPorDefecto, clienteSeleccionado, contactoSeleccionado))
        Catch ex As Exception
            _dialogService.ShowError(ex.Message)
        Finally
            EstaGenerandoResumen = False
            GenerarResumenCommand.NotifyCanExecuteChanged() ' Deshabilitar el botón tras generar el resumen
        End Try
    End Sub


    Public Property VerDetalleVentasCommand As RelayCommand(Of VentaClienteResumenDTO)
    Private Function CanVerDetalleVentas(venta As VentaClienteResumenDTO) As Boolean
        Return venta IsNot Nothing AndAlso venta.Nombre <> "TOTAL"
    End Function
    Private Async Sub OnVerDetalleVentas(venta As VentaClienteResumenDTO)
        If Not CanVerDetalleVentas(venta) Then Exit Sub

        Try
            EstaOcupado = True
            FiltroDetalleVentas = venta.Nombre
            Dim detalle = Await servicio.CargarDetalleVentasProducto(clienteSeleccionado, venta.Nombre, ModoComparativa, AgruparPor)
            detalle.Datos = detalle.Datos.OrderBy(Function(x) x.Diferencia).ToList()
            AgregarLineaTotal(detalle.Datos)
            DetalleVentasProductos = detalle
            MostrandoDetalleVentas = True
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido cargar el detalle de ventas: " & ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Sub

    Public Property VolverAResumenVentasCommand As RelayCommand
    Private Sub OnVolverAResumenVentas()
        MostrandoDetalleVentas = False
    End Sub

    Public Property AbrirFichaProductoCommand As RelayCommand(Of VentaClienteResumenDTO)
    Private Function CanAbrirFichaProducto(venta As VentaClienteResumenDTO) As Boolean
        Return venta IsNot Nothing AndAlso venta.Nombre <> "TOTAL" AndAlso venta.Nombre.Contains(" - ")
    End Function
    Private Sub OnAbrirFichaProducto(venta As VentaClienteResumenDTO)
        If Not CanAbrirFichaProducto(venta) Then Exit Sub
        Dim productoId = venta.Nombre.Split({" - "}, 2, StringSplitOptions.None)(0).Trim()
        Dim parameters As New ParametrosNavegacion From {
            {"numeroProductoParameter", productoId}
        }
        navegacion.RequestNavigate("MainRegion", "ProductoView", parameters)
    End Sub

    ' Comando para actualizar SelectedAction usando RelayCommand
    Private _tipoRapportCambiaCommand As RelayCommand(Of String)
    Public ReadOnly Property TipoRapportCambiaCommand As RelayCommand(Of String)
        Get
            If _tipoRapportCambiaCommand Is Nothing Then
                _tipoRapportCambiaCommand = New RelayCommand(Of String)(AddressOf OnTipoRapportCambia)
            End If
            Return _tipoRapportCambiaCommand
        End Get
    End Property

    ' Método que se ejecuta cuando se selecciona una opción
    Private Sub OnTipoRapportCambia(selectedId As String)
        If selectedId IsNot Nothing Then
            ' Encuentra el elemento de listaTiposRapports con el id correspondiente y lo asigna a SelectedAction
            TipoRapportSeleccionado = listaTiposRapports.Single(Function(item) item.id = selectedId)
        End If
    End Sub

    ' Propiedad para verificar si un item es el seleccionado
    Public Function IsSelectedAction(itemId As String) As Boolean
        Return (Not IsNothing(TipoRapportSeleccionado)) AndAlso TipoRapportSeleccionado.id = itemId
    End Function

    Public Property CopiarSeguimientosCommand As RelayCommand
    Private Function CanCopiarSeguimientos() As Boolean
        Return Not String.IsNullOrWhiteSpace(clienteSeleccionado)
    End Function
    Private Sub OnCopiarSeguimientos()
        Dim parameters As New ParametrosDialogo From {
            {"empresa", _empresaPorDefecto},
            {"cliente", clienteSeleccionado},
            {"contacto", contactoSeleccionado}
        }
        _dialogService.ShowDialog("CopiarSeguimientosView", parameters, Sub(result)
                                                                            If result.Result = ResultadoBoton.OK Then
                                                                                cmdCargarListaRapports.Execute(Nothing)
                                                                            End If
                                                                        End Sub)
    End Sub




    Private Async Sub ActualizarClientesProbabilidad(grupoSubgrupo As String)
        ' Sin tipo todavía (el grupo ha llegado antes de que OnNavigatedTo lo lea) no se pide nada: se pide al poner el
        ' tipo. Antes salía una llamada con el tipo vacío.
        If IsNothing(TipoRapportSeleccionado.id) Then
            Exit Sub
        End If
        Await ActualizarClientesProbabilidadAsync(grupoSubgrupo)
    End Sub

    ''' <summary>
    ''' NestoAPI#603: la lista sale de GET api/Clientes/SugerenciasContacto (prioridad, cadencia, motivo y
    ''' ritmo). Las atendidas van al final, marcadas. Con la API antigua, sin prioridad ni ritmo.
    ''' </summary>
    Public Async Function ActualizarClientesProbabilidadAsync(grupoSubgrupo As String) As Task
        ' Nesto#521: al cambiar de vendedor (o de tipo o de grupo) con una carga en marcha, solo se pinta la última: la
        ' respuesta de la anterior podría llegar después y dejar en pantalla la lista de otro vendedor.
        _cargaSugerencias += 1
        Dim estaCarga As Integer = _cargaSugerencias
        IsLoadingClientesProbabilidad = True
        Try
            Dim respuesta = Await servicio.CargarSugerenciasContacto(VendedorSugerencias, TipoRapportSeleccionado.descripcion, grupoSubgrupo)
            If estaCarga <> _cargaSugerencias Then
                Return
            End If
            ' Nesto#381: defensivo ante null (el ctor de ObservableCollection peta con Nothing).
            ListaClientesProbabilidad = New ObservableCollection(Of ClienteProbabilidadVenta)(OrdenSugerenciasContacto.Ordenar(respuesta?.Sugerencias))
            RitmoContacto = respuesta?.Ritmo
        Finally
            If estaCarga = _cargaSugerencias Then
                IsLoadingClientesProbabilidad = False
            End If
        End Try
    End Function

    Private _cargaSugerencias As Integer

    ''' <summary>
    ''' Nesto#521: los vendedores del desplegable. Se piden una vez (la pestaña se reutiliza) y en paralelo a la primera
    ''' lista, que ya sale con el vendedor del usuario; cargar el desplegable no vuelve a pedir la lista.
    ''' </summary>
    Public Async Function CargarVendedoresSugerenciasAsync() As Task
        If _vendedoresSugerenciasCargados Then
            Return
        End If
        _vendedoresSugerenciasCargados = True
        Dim vendedores As List(Of VendedorSugerencias) = Nothing
        Try
            vendedores = Await servicio.CargarVendedoresSugerencias()
        Catch
            vendedores = Nothing
        End Try
        ListaVendedoresSugerencias = New ObservableCollection(Of VendedorSugerencias)(If(vendedores, New List(Of VendedorSugerencias)))
    End Function

    Private _vendedoresSugerenciasCargados As Boolean

    Private Sub OnLoaded()
        ' Suscríbete solo si no hay una suscripción activa (Nesto#490 4C.1: Messenger en vez de IEventAggregator;
        ' registrar dos veces al mismo receptor lanza, de ahí el IsRegistered).
        If Not _messenger.IsRegistered(Of RapportGuardadoMensaje)(Me) Then
            ' NestoAPI#603 c2: al guardar un rapport la lista se recarga con el grupo seleccionado (antes el 0 del
            ' aviso llegaba como grupoSubgrupo "0" por la conversión implícita de VB y se perdía el filtro).
            _messenger.Register(Of RapportGuardadoMensaje)(Me, Sub(r, m)
                                                                  Dim lista = DirectCast(r, ListaRapportsViewModel)
                                                                  lista.ActualizarClientesProbabilidad(If(lista.GrupoSubgrupoSeleccionado, String.Empty))
                                                              End Sub)
        End If
        If Not _messenger.IsRegistered(Of RapportNoGuardadoMensaje)(Me) Then
            _messenger.Register(Of RapportNoGuardadoMensaje)(Me, Sub(r, m) DirectCast(r, ListaRapportsViewModel).QuitarRapportNoGuardado(m.Value))
        End If
    End Sub

    ''' <summary>
    ''' Nesto#206: OnCrearRapport mete el rapport nuevo en la lista ANTES de guardarlo (la pantalla
    ''' de rapport se abre sobre la fila seleccionada). Si el guardado falla, la fila se quedaba
    ''' como si hubiera ido bien. Un rapport nuevo (Id = 0) que no se ha podido guardar se quita;
    ''' uno ya existente que falla al modificarse se queda, porque en la base de datos sigue.
    ''' </summary>
    Public Sub QuitarRapportNoGuardado(rapport As Object)
        Dim dto As SeguimientoClienteDTO = TryCast(rapport, SeguimientoClienteDTO)
        If dto Is Nothing OrElse dto.Id <> 0 OrElse listaRapports Is Nothing OrElse Not listaRapports.Contains(dto) Then
            Return
        End If
        listaRapports.Remove(dto)
        If Object.ReferenceEquals(rapportSeleccionado, dto) Then
            rapportSeleccionado = Nothing
        End If
    End Sub

    Private Sub OnUnloaded()
        ' Desuscribirse de los mensajes (no hace nada si no estaba suscrita)
        _messenger.Unregister(Of RapportGuardadoMensaje)(Me)
        _messenger.Unregister(Of RapportNoGuardadoMensaje)(Me)
    End Sub


    ' Nesto#490 (4C.4): la lista reutiliza su pestaña (antes IsNavigationTarget = True), así que hereda de ViewModelBasico
    ' y no de ViewModelBase (que abre una pestaña nueva cada vez). Sin INavigationAware, Prism ya reutiliza la vista abierta.
    Public Async Sub AlLlegar(parametrosNavegacion As ParametrosNavegacion) Implements IReceptorNavegacion.AlLlegar
        If IsNothing(vendedor) Then
            vendedor = Await configuracion.leerParametro(_empresaPorDefecto, Parametros.Claves.Vendedor)
        End If
        ' Nesto#521: el desplegable de vendedor se pide a la vez que la lista (que sale con el vendedor del usuario).
        Dim cargaVendedores As Task = CargarVendedoresSugerenciasAsync()
        ' NestoAPI#593: el resumen de los cheques regalo (si hay campaña sale la pestaña), también en paralelo.
        Dim cargaCheques As Task = CargarResumenChequesRegaloAsync()
        If IsNothing(TipoRapportSeleccionado) OrElse IsNothing(TipoRapportSeleccionado.id) Then
            Dim tipo = Await configuracion.leerParametro(_empresaPorDefecto, Parametros.Claves.UltTipoSeguimientoCliente)
            TipoRapportCambiaCommand.Execute(tipo)
        Else
            ActualizarClientesProbabilidad(GrupoSubgrupoSeleccionado)
        End If

        Dim permitirCopiar = Await configuracion.leerParametro(_empresaPorDefecto, Parametros.Claves.PermitirCopiarSeguimientos)
        PuedeCopiarSeguimientos = permitirCopiar = "1"
        Await cargaVendedores
        Await cargaCheques
        If _chequesPendientesCargados Then
            ActualizarChequesPendientes()
        End If
        ' Sugerencia 1539: los cupones solo si ya se han mirado (carga perezosa, al abrir su pestaña).
        If _cuponesPendientesCargados Then
            Await CargarCuponesAsync()
        End If
    End Sub

#End Region

#Region "Nesto#557: productos que puede ofrecer"

    ' La misma cinta «Puede ofrecer» que la plantilla (CintaSugerenciasProductosViewModel y CintaSugerenciasProductosView, en
    ' ControlesUsuario): «✗ No le interesa» y «🚫 Quitar» mandan la respuesta igual, con la sesión del cliente y Aplicacion =
    ' Nesto (alimentan el modelo). Aquí no hay carrito. Se pregunta con el cliente y el contacto del selector de la lista, en
    ' cuanto cambian; sin cliente, o si la API falla o no hay nada que ofrecer, la cinta no se ve y no hay errores. «✓ Añadir»
    ' lo mete en una plantilla del cliente: la abierta si la hay, si no una nueva (Nesto#544, corte 2).

    Private ReadOnly _cintaSugerencias As CintaSugerenciasProductosViewModel

    ''' <summary>La cinta «Puede ofrecer» (su DataContext en la vista).</summary>
    Public ReadOnly Property CintaSugerencias As CintaSugerenciasProductosViewModel
        Get
            Return _cintaSugerencias
        End Get
    End Property

    ''' <summary>Lo que se manda a Calcular: el cliente y el contacto del selector, sin carrito. Nothing sin cliente.</summary>
    Public Function PeticionSugerenciasProductos() As CalcularSugerenciasProductosDTO
        If String.IsNullOrWhiteSpace(clienteSeleccionado) Then
            Return Nothing
        End If
        Return New CalcularSugerenciasProductosDTO With {
            .Empresa = _empresaPorDefecto,
            .Cliente = clienteSeleccionado.Trim(),
            .Contacto = contactoSeleccionado?.Trim(),
            .Vendedor = vendedor?.Trim()
        }
    End Function

    ''' <summary>
    ''' Con otro cliente, sesión nueva y cinta vacía; con el mismo, nada se reinicia. En los dos casos se pregunta tras el
    ''' respiro (si no ha cambiado nada de lo que se manda, no sale ninguna petición).
    ''' </summary>
    Private Sub ActualizarCintaSugerencias()
        If _cintaSugerencias Is Nothing Then
            Return ' durante la construcción
        End If
        Dim peticion As CalcularSugerenciasProductosDTO = PeticionSugerenciasProductos()
        _cintaSugerencias.ReiniciarSiCambiaElCliente(If(peticion Is Nothing, Nothing, $"{peticion.Empresa}|{peticion.Cliente}"))
        _cintaSugerencias.Programar()
    End Sub

    ''' <summary>
    ''' «✓ Añadir» (Nesto#544, corte 2): pregunta por el mensajero si hay una plantilla abierta de este cliente; si contesta,
    ''' ella mete el producto y se trae al frente (True si ha entrado). Si no hay ninguna, abre una plantilla nueva con el
    ''' cliente, el contacto, el producto, la sugerencia y la sesión (True: la ficha sale de aquí; lo demás lo cuenta la
    ''' plantilla). En los dos casos «Anadido» lo apunta la plantilla, contra esta sugerencia y esta sesión.
    ''' </summary>
    Friend Async Function AnadirEnPlantillaAsync(sugerencia As SugerenciaProductoDTO) As Task(Of Boolean)
        Dim peticion As CalcularSugerenciasProductosDTO = PeticionSugerenciasProductos()
        If sugerencia Is Nothing OrElse peticion Is Nothing OrElse String.IsNullOrWhiteSpace(sugerencia.Producto) Then
            Return False
        End If
        Dim sugerido As New ProductoSugeridoParaPlantilla With {
            .Empresa = peticion.Empresa,
            .Cliente = peticion.Cliente,
            .Contacto = peticion.Contacto,
            .Producto = sugerencia.Producto.Trim(),
            .IdSugerencia = sugerencia.IdSugerencia,
            .IdSesion = _cintaSugerencias.IdSesion
        }
        Dim mensaje As New AnadirProductoSugeridoMensaje(sugerido)
        _messenger?.Send(mensaje)
        If mensaje.HasReceivedResponse Then
            Return Await mensaje.Response.ConfigureAwait(True)
        End If
        If navegacion Is Nothing Then
            Return False
        End If
        Dim parametros As New ParametrosNavegacion From {
            {ProductoSugeridoParaPlantilla.PARAMETRO_EMPRESA, sugerido.Empresa},
            {ProductoSugeridoParaPlantilla.PARAMETRO_CLIENTE, sugerido.Cliente},
            {ProductoSugeridoParaPlantilla.PARAMETRO_CONTACTO, sugerido.Contacto},
            {ProductoSugeridoParaPlantilla.PARAMETRO_PRODUCTO, sugerido.Producto},
            {ProductoSugeridoParaPlantilla.PARAMETRO_ID_SUGERENCIA, sugerido.IdSugerencia}
        }
        If sugerido.IdSesion.HasValue Then
            parametros.Add(ProductoSugeridoParaPlantilla.PARAMETRO_ID_SESION, sugerido.IdSesion.Value)
        End If
        navegacion.RequestNavigate("MainRegion", "PlantillaVentaView", parametros)
        Return True
    End Function

#End Region

#Region "Funciones Auxiliares"
    Private Sub AgregarLineaTotal(datos As List(Of VentaClienteResumenDTO))
        If datos.Count > 0 Then
            Dim total As New VentaClienteResumenDTO With {
            .Nombre = "TOTAL",
            .VentaAnnoActual = datos.Sum(Function(d) d.VentaAnnoActual),
            .VentaAnnoAnterior = datos.Sum(Function(d) d.VentaAnnoAnterior),
            .UnidadesAnnoActual = datos.Sum(Function(d) d.UnidadesAnnoActual),
            .UnidadesAnnoAnterior = datos.Sum(Function(d) d.UnidadesAnnoAnterior)
        }
            datos.Add(total)
        End If
    End Sub

    Private Async Function LlamarApiResumenVentasAsync() As Task
        If String.IsNullOrEmpty(clienteSeleccionado) Then Exit Function

        Try
            EstaOcupado = True
            Dim resumen = Await servicio.CargarResumenVentasCliente(clienteSeleccionado, ModoComparativa, AgruparPor)
            resumen.Datos = resumen.Datos.OrderBy(Function(x) x.Diferencia).ToList()
            AgregarLineaTotal(resumen.Datos)
            ResumenVentasCliente = resumen

            OnPropertyChanged(NameOf(TituloResumenVentas))
            OnPropertyChanged(NameOf(SubtituloResumenVentas))
        Catch ex As Exception
            _dialogService.ShowError("No se ha podido cargar el resumen de ventas: " & ex.Message)
        Finally
            EstaOcupado = False
        End Try
    End Function

#End Region
End Class

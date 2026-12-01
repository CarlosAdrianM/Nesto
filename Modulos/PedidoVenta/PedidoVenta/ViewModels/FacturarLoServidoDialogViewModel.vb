Imports System.Globalization
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Modulos.PedidoVenta.Models.Facturas

''' <summary>Un albarán de los que entran, para pintarlo: «Albarán 734471 del 25/11/2026: 121,00 €» y sus líneas.</summary>
Public Class AlbaranFacturarLoServidoFila
    Public Property Titulo As String
    Public Property Lineas As List(Of String) = New List(Of String)
End Class

''' <summary>
''' Carlos 01/12/26 (Dirección): la ventana de «Facturar lo servido» con el ENSAYO de la API delante: qué entra en la factura
''' (albaranes con su fecha y sus líneas, importe), qué se queda en el pedido (líneas e importe), forma y plazos de pago,
''' vencimientos previstos y, si lo hay, el aviso del plazo legal de 60 días. Si no se puede facturar, el motivo y no deja seguir.
''' Si supera los 60 días, «Facturar» solo se habilita con la casilla «Facturar aunque supere los 60 días» (y entonces se devuelve
''' <see cref="PARAMETRO_PLAZO_LEGAL_ACEPTADO"/> = True). «Cancelar» es el botón por defecto.
''' </summary>
Public Class FacturarLoServidoDialogViewModel
    Inherits DialogoNestoBase

    Public Const NOMBRE As String = "FacturarLoServidoDialog"
    Public Const PARAMETRO_ENSAYO As String = "ensayo"
    Public Const PARAMETRO_PLAZO_LEGAL_ACEPTADO As String = "plazoLegalAceptado"
    Public Const TEXTO_ACEPTAR_PLAZO_LEGAL As String = "Facturar aunque supere los 60 días; se avisará a Administración"

    Private Shared ReadOnly ES As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Public Sub New()
        Title = DetallePedidoViewModel.TITULO_FACTURAR_LO_SERVIDO
    End Sub

    Private _ensayo As FacturarLoServidoDTO
    Public ReadOnly Property Ensayo As FacturarLoServidoDTO
        Get
            Return _ensayo
        End Get
    End Property

    ''' <summary>Pone el ensayo de la API (Friend para los tests; en la aplicación llega por <see cref="OnDialogOpened"/>).</summary>
    Friend Sub Cargar(ensayo As FacturarLoServidoDTO)
        _ensayo = If(ensayo, New FacturarLoServidoDTO())
        Title = $"{DetallePedidoViewModel.TITULO_FACTURAR_LO_SERVIDO} del pedido {_ensayo.Pedido}"
        AlbaranesQueEntran = _ensayo.Albaranes.Where(Function(a) a IsNot Nothing).Select(
            Function(a) New AlbaranFacturarLoServidoFila With {
                .Titulo = TituloAlbaran(a),
                .Lineas = If(a.Lineas, New List(Of LineaFacturarLoServidoDTO)).Where(Function(l) l IsNot Nothing).Select(AddressOf TextoLinea).ToList()
            }).ToList()
        LineasQueSeQuedan = If(_ensayo.LineasPendientes, New List(Of LineaFacturarLoServidoDTO)).Where(Function(l) l IsNot Nothing).
            Select(AddressOf TextoLinea).ToList()
        _plazoLegalAceptado = False
        OnPropertyChanged(String.Empty)
        FacturarCommand.NotifyCanExecuteChanged()
    End Sub

    Public Property AlbaranesQueEntran As List(Of AlbaranFacturarLoServidoFila) = New List(Of AlbaranFacturarLoServidoFila)
    Public Property LineasQueSeQuedan As List(Of String) = New List(Of String)

    Public ReadOnly Property SePuedeFacturar As Boolean
        Get
            Return _ensayo IsNot Nothing AndAlso _ensayo.SePuedeFacturar
        End Get
    End Property

    Public ReadOnly Property NoSePuedeFacturar As Boolean
        Get
            Return Not SePuedeFacturar
        End Get
    End Property

    ''' <summary>Por qué no se puede (el Motivo de la API tal cual).</summary>
    Public ReadOnly Property Motivo As String
        Get
            If _ensayo Is Nothing Then
                Return Nothing
            End If
            Return If(String.IsNullOrWhiteSpace(_ensayo.Motivo), "No se puede facturar lo servido de este pedido.", _ensayo.Motivo.Trim())
        End Get
    End Property

    Public ReadOnly Property TextoEntra As String
        Get
            If _ensayo Is Nothing Then
                Return String.Empty
            End If
            Dim n As Integer = AlbaranesQueEntran.Count
            Return $"Entra en la factura: {n} {If(n = 1, "albarán", "albaranes")}, base imponible {Importe(_ensayo.BaseImponible)}, total {Importe(_ensayo.Total)}."
        End Get
    End Property

    Public ReadOnly Property HayLineasQueSeQuedan As Boolean
        Get
            Return LineasQueSeQuedan IsNot Nothing AndAlso LineasQueSeQuedan.Any()
        End Get
    End Property

    Public ReadOnly Property TextoSeQueda As String
        Get
            If _ensayo Is Nothing OrElse Not HayLineasQueSeQuedan Then
                Return "No se queda nada pendiente en el pedido."
            End If
            Dim n As Integer = LineasQueSeQuedan.Count
            Dim modo As String = If(String.IsNullOrWhiteSpace(_ensayo.ModoFacturacion), String.Empty, $" con su modo de facturación («{_ensayo.ModoFacturacion.Trim()}»)")
            Return $"Se queda en el pedido{modo}: {n} {If(n = 1, "línea", "líneas")}, base imponible {Importe(_ensayo.BaseImponiblePendiente)}, total {Importe(_ensayo.TotalPendiente)}."
        End Get
    End Property

    Public ReadOnly Property TextoPago As String
        Get
            If _ensayo Is Nothing Then
                Return String.Empty
            End If
            Dim texto As String = $"Forma de pago: {If(_ensayo.FormaPago?.Trim(), "—")}. Plazos de pago: {If(_ensayo.PlazosPago?.Trim(), "—")}."
            Dim vencimientos As List(Of Date) = If(_ensayo.Vencimientos, New List(Of Date))
            If vencimientos.Any() Then
                texto &= $" Vencimientos previstos: {String.Join(", ", vencimientos.Select(Function(v) v.ToString("dd/MM/yyyy", ES)))}."
            End If
            Return texto
        End Get
    End Property

    ''' <summary>El texto del plazo legal (si la API lo ha podido calcular o no); Nothing si no hay bloque.</summary>
    Public ReadOnly Property TextoPlazoLegal As String
        Get
            Return _ensayo?.PlazoLegal?.Texto?.Trim()
        End Get
    End Property

    Public ReadOnly Property HayTextoPlazoLegal As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(TextoPlazoLegal)
        End Get
    End Property

    ''' <summary>Supera los 60 días desde la entrega: aviso en naranja y la casilla para aceptarlo.</summary>
    Public ReadOnly Property SuperaPlazoLegal As Boolean
        Get
            Return _ensayo?.PlazoLegal IsNot Nothing AndAlso _ensayo.PlazoLegal.Supera
        End Get
    End Property

    Public ReadOnly Property TextoAceptarPlazoLegal As String
        Get
            Return TEXTO_ACEPTAR_PLAZO_LEGAL
        End Get
    End Property

    Public ReadOnly Property HayAvisos As Boolean
        Get
            Return _ensayo?.Avisos IsNot Nothing AndAlso _ensayo.Avisos.Any(Function(a) Not String.IsNullOrWhiteSpace(a))
        End Get
    End Property

    Public ReadOnly Property TextoAvisos As String
        Get
            Return If(HayAvisos, String.Join(vbCrLf, _ensayo.Avisos.Where(Function(a) Not String.IsNullOrWhiteSpace(a))), Nothing)
        End Get
    End Property

    Private _plazoLegalAceptado As Boolean
    Public Property PlazoLegalAceptado As Boolean
        Get
            Return _plazoLegalAceptado
        End Get
        Set(value As Boolean)
            If SetProperty(_plazoLegalAceptado, value) Then
                FacturarCommand.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    ''' <summary>Se puede facturar y, si supera los 60 días, se ha marcado la casilla.</summary>
    Public ReadOnly Property PuedeFacturar As Boolean
        Get
            Return SePuedeFacturar AndAlso (Not SuperaPlazoLegal OrElse PlazoLegalAceptado)
        End Get
    End Property

    Private _facturarCommand As RelayCommand
    Public ReadOnly Property FacturarCommand As RelayCommand
        Get
            If _facturarCommand Is Nothing Then
                _facturarCommand = New RelayCommand(
                    Sub()
                        RaiseRequestClose(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                            {PARAMETRO_PLAZO_LEGAL_ACEPTADO, SuperaPlazoLegal AndAlso PlazoLegalAceptado}
                        }))
                    End Sub,
                    Function() PuedeFacturar)
            End If
            Return _facturarCommand
        End Get
    End Property

    Private _cancelarCommand As RelayCommand
    Public ReadOnly Property CancelarCommand As RelayCommand
        Get
            If _cancelarCommand Is Nothing Then
                _cancelarCommand = New RelayCommand(Sub() RaiseRequestClose(ResultadoBoton.Cancel))
            End If
            Return _cancelarCommand
        End Get
    End Property

    Public Overrides Sub OnDialogOpened(parameters As ParametrosDialogo)
        If parameters IsNot Nothing AndAlso parameters.ContainsKey(PARAMETRO_ENSAYO) Then
            Cargar(parameters.GetValue(Of FacturarLoServidoDTO)(PARAMETRO_ENSAYO))
        End If
    End Sub

    ''' <summary>Lo que devuelve «Facturar»: True solo si supera los 60 días y el usuario lo ha aceptado.</summary>
    Public Shared Function LeerPlazoLegalAceptado(resultado As ResultadoDialogo) As Boolean
        If resultado?.Parameters Is Nothing OrElse Not resultado.Parameters.ContainsKey(PARAMETRO_PLAZO_LEGAL_ACEPTADO) Then
            Return False
        End If
        Return resultado.Parameters.GetValue(Of Boolean)(PARAMETRO_PLAZO_LEGAL_ACEPTADO)
    End Function

    Friend Shared Function TituloAlbaran(a As AlbaranFacturarLoServidoDTO) As String
        Dim numero As String = If(a.Albaran.HasValue, $"Albarán {a.Albaran.Value}", "Albarán")
        Dim fecha As String = If(a.Fecha.HasValue, $" del {a.Fecha.Value.ToString("dd/MM/yyyy", ES)}", String.Empty)
        Return $"{numero}{fecha}: {Importe(a.Total)} ({Importe(a.BaseImponible)} de base imponible)"
    End Function

    Friend Shared Function TextoLinea(l As LineaFacturarLoServidoDTO) As String
        Dim descripcion As String = If(String.IsNullOrWhiteSpace(l.Descripcion), String.Empty, " " & l.Descripcion.Trim())
        Return $"{l.Cantidad} × {l.Producto?.Trim()}{descripcion}: {Importe(l.Total)}"
    End Function

    Private Shared Function Importe(valor As Decimal) As String
        Return valor.ToString("C", ES)
    End Function
End Class

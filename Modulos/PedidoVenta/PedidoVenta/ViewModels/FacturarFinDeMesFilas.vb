Imports System.Globalization
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Modulos.PedidoVenta.Models.Facturas

''' <summary>
''' Sugerencia 1522: un grupo de la vista previa del fin de mes (una factura que se haría) tal como lo ve y lo marca Facturación.
''' Reglas de la casilla «Facturar»: por defecto marcado; si el cliente está excluido no se factura; si supera el plazo legal de
''' 60 días (PlazoLegal.Supera) NO se marca solo ni se puede marcar hasta aceptar expresamente «Facturar aunque supere los 60 días».
''' </summary>
Public Class GrupoFinDeMesFila
    Inherits ObservableObject

    Public Shared ReadOnly CulturaEs As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Public Sub New(grupo As GrupoPreviaFinDeMesDTO)
        Me.Grupo = If(grupo, New GrupoPreviaFinDeMesDTO())
        Pedidos = If(Me.Grupo.Pedidos, New List(Of PedidoPreviaFinDeMesDTO)()) _
            .Where(Function(p) p IsNot Nothing) _
            .Select(Function(p) New PedidoFinDeMesFila(Empresa, p)) _
            .ToList()
        _marcado = Not SuperaPlazoLegal
    End Sub

    Public ReadOnly Property Grupo As GrupoPreviaFinDeMesDTO

    Public ReadOnly Property Clave As String
        Get
            Return Grupo.Clave
        End Get
    End Property

    Public ReadOnly Property Huella As String
        Get
            Return Grupo.Huella
        End Get
    End Property

    Public ReadOnly Property Empresa As String
        Get
            Return If(Grupo.Empresa, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property Cliente As String
        Get
            Return If(Grupo.Cliente, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property Contacto As String
        Get
            Return If(Grupo.Contacto, String.Empty).Trim()
        End Get
    End Property

    ''' <summary>«empresa|cliente»: la exclusión y el modo de contactos son por cliente de cada empresa.</summary>
    Public ReadOnly Property ClaveCliente As String
        Get
            Return ClaveDeCliente(Empresa, Cliente)
        End Get
    End Property

    Public Shared Function ClaveDeCliente(empresa As String, cliente As String) As String
        Return $"{If(empresa, String.Empty).Trim()}|{If(cliente, String.Empty).Trim()}"
    End Function

    Public ReadOnly Property Nombre As String
        Get
            Return If(Grupo.Nombre, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property TextoDireccion As String
        Get
            Dim partes = {Grupo.Direccion, Grupo.CodigoPostal, Grupo.Poblacion, Grupo.Provincia} _
                .Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim())
            Return String.Join(" · ", partes)
        End Get
    End Property

    Public ReadOnly Property TextoContactosIncluidos As String
        Get
            Dim contactos = If(Grupo.ContactosIncluidos, New List(Of String)()).Where(Function(c) Not String.IsNullOrWhiteSpace(c)).Select(Function(c) c.Trim())
            Return String.Join(", ", contactos)
        End Get
    End Property

    Public ReadOnly Property Pedidos As IReadOnlyList(Of PedidoFinDeMesFila)

    Public ReadOnly Property NumeroPedidos As Integer
        Get
            Return Pedidos.Count
        End Get
    End Property

    ''' <summary>Los albaranes distintos de todos sus pedidos.</summary>
    Public ReadOnly Property NumeroAlbaranes As Integer
        Get
            Return Pedidos.SelectMany(Function(p) p.Albaranes).Distinct().Count()
        End Get
    End Property

    Public ReadOnly Property BaseImponible As Decimal
        Get
            Return Grupo.BaseImponible
        End Get
    End Property

    Public ReadOnly Property Total As Decimal
        Get
            Return Grupo.Total
        End Get
    End Property

    Public ReadOnly Property PedidoDestino As Integer
        Get
            Return Grupo.PedidoDestino
        End Get
    End Property

    ''' <summary>Forma y plazos de pago con los que saldría la factura (los del pedido destino).</summary>
    Public ReadOnly Property TextoPago As String
        Get
            Dim partes = {Grupo.FormaPago, Grupo.PlazosPago}.Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim())
            Return String.Join(" · ", partes)
        End Get
    End Property

    Public ReadOnly Property Aviso As String
        Get
            Return Grupo.Aviso
        End Get
    End Property

    Public ReadOnly Property HayAviso As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(Grupo.Aviso)
        End Get
    End Property

#Region "Plazo legal"

    ''' <summary>Ley 3/2004: no se puede cobrar a más de 60 días desde la entrega. False si la API no manda el bloque.</summary>
    Public ReadOnly Property SuperaPlazoLegal As Boolean
        Get
            Return Grupo.PlazoLegal IsNot Nothing AndAlso Grupo.PlazoLegal.Supera
        End Get
    End Property

    ''' <summary>El texto de la API tal cual; si no lo manda, uno nuestro con los días de exceso.</summary>
    Public ReadOnly Property TextoPlazoLegal As String
        Get
            If Not SuperaPlazoLegal Then
                Return Nothing
            End If
            If Not String.IsNullOrWhiteSpace(Grupo.PlazoLegal.Texto) Then
                Return Grupo.PlazoLegal.Texto.Trim()
            End If
            Dim exceso As String = If(Grupo.PlazoLegal.DiasDeExceso.HasValue, $" ({Grupo.PlazoLegal.DiasDeExceso.Value} días de más)", String.Empty)
            Return $"Supera el plazo legal de 60 días desde la entrega{exceso}."
        End Get
    End Property

    Private _plazoLegalAceptado As Boolean
    ''' <summary>«Facturar aunque supere los 60 días»: lo marca para facturar y lo manda en PlazoLegalAceptado. Quitarlo lo desmarca.</summary>
    Public Property PlazoLegalAceptado As Boolean
        Get
            Return _plazoLegalAceptado
        End Get
        Set(value As Boolean)
            If Not SuperaPlazoLegal Then
                value = False
            End If
            If SetProperty(_plazoLegalAceptado, value) Then
                OnPropertyChanged(NameOf(PuedeMarcarse))
                Marcado = value
                OnPropertyChanged(NameOf(SeFactura))
            End If
        End Set
    End Property

#End Region

#Region "Qué se factura"

    Private _marcado As Boolean
    ''' <summary>La casilla «Facturar». Un grupo que supera el plazo legal no se puede marcar sin aceptarlo antes.</summary>
    Public Property Marcado As Boolean
        Get
            Return _marcado
        End Get
        Set(value As Boolean)
            If value AndAlso SuperaPlazoLegal AndAlso Not PlazoLegalAceptado Then
                value = False
            End If
            If SetProperty(_marcado, value) Then
                OnPropertyChanged(NameOf(SeFactura))
            Else
                OnPropertyChanged(NameOf(Marcado)) ' la casilla vuelve a su sitio si se ha rechazado
            End If
        End Set
    End Property

    Private _clienteExcluido As Boolean
    ''' <summary>El cliente no entra en este fin de mes (va en ClientesExcluidos): ninguno de sus grupos se factura.</summary>
    Public Property ClienteExcluido As Boolean
        Get
            Return _clienteExcluido
        End Get
        Set(value As Boolean)
            If SetProperty(_clienteExcluido, value) Then
                OnPropertyChanged(NameOf(PuedeMarcarse))
                OnPropertyChanged(NameOf(PuedeAceptarPlazoLegal))
                OnPropertyChanged(NameOf(SeFactura))
                OnPropertyChanged(NameOf(TextoAccionExcluir))
            End If
        End Set
    End Property

    ''' <summary>La casilla «Facturar aunque supere los 60 días» (no con el cliente excluido).</summary>
    Public ReadOnly Property PuedeAceptarPlazoLegal As Boolean
        Get
            Return SuperaPlazoLegal AndAlso Not ClienteExcluido
        End Get
    End Property

    Public ReadOnly Property PuedeMarcarse As Boolean
        Get
            Return Not ClienteExcluido AndAlso (Not SuperaPlazoLegal OrElse PlazoLegalAceptado)
        End Get
    End Property

    ''' <summary>Lo que de verdad se manda a facturar.</summary>
    Public ReadOnly Property SeFactura As Boolean
        Get
            Return Marcado AndAlso PuedeMarcarse
        End Get
    End Property

    Public ReadOnly Property TextoAccionExcluir As String
        Get
            Return If(ClienteExcluido, "Volver a incluir el cliente", "Excluir el cliente")
        End Get
    End Property

#End Region

#Region "Contactos"

    Public ReadOnly Property JuntarContactos As Boolean
        Get
            Return Grupo.JuntarContactos
        End Get
    End Property

    Private _clienteConVariosContactos As Boolean
    ''' <summary>Lo pone la pantalla: el cliente tiene en el fin de mes más de un contacto (o ya los junta).</summary>
    Public Property ClienteConVariosContactos As Boolean
        Get
            Return _clienteConVariosContactos
        End Get
        Set(value As Boolean)
            If SetProperty(_clienteConVariosContactos, value) Then
                OnPropertyChanged(NameOf(PuedeCambiarModoContactos))
            End If
        End Set
    End Property

    Public ReadOnly Property PuedeCambiarModoContactos As Boolean
        Get
            Return ClienteConVariosContactos OrElse JuntarContactos
        End Get
    End Property

    Public ReadOnly Property TextoModoContactos As String
        Get
            Return If(JuntarContactos, "Todos sus contactos en una factura", "Una factura por contacto")
        End Get
    End Property

    Public ReadOnly Property TextoAccionContactos As String
        Get
            Return If(JuntarContactos, "Una factura por contacto", "Juntar todos sus contactos en una factura")
        End Get
    End Property

#End Region

End Class

''' <summary>Sugerencia 1522: un pedido de un grupo de la vista previa (con sus albaranes), con la empresa para poder abrirlo.</summary>
Public Class PedidoFinDeMesFila
    Public Sub New(empresa As String, pedido As PedidoPreviaFinDeMesDTO)
        Me.Empresa = empresa
        Me.Pedido = pedido.Pedido
        Contacto = If(pedido.Contacto, String.Empty).Trim()
        Albaranes = If(pedido.Albaranes, New List(Of Integer)()).ToList()
        Lineas = pedido.Lineas
        BaseImponible = pedido.BaseImponible
        Total = pedido.Total
    End Sub

    Public ReadOnly Property Empresa As String
    Public ReadOnly Property Pedido As Integer
    Public ReadOnly Property Contacto As String
    Public ReadOnly Property Albaranes As IReadOnlyList(Of Integer)
    Public ReadOnly Property Lineas As Integer
    Public ReadOnly Property BaseImponible As Decimal
    Public ReadOnly Property Total As Decimal

    Public ReadOnly Property TextoAlbaranes As String
        Get
            Return String.Join(", ", Albaranes)
        End Get
    End Property
End Class

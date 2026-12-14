Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models
Imports CommunityToolkit.Mvvm.ComponentModel

Public Class PedidoVentaModel
    Public Class ResumenPedido
        Inherits ObservableObject
        Implements IFiltrableItem
        Private _empresa As String
        Public Property empresa As String
            Get
                Return _empresa
            End Get
            Set(value As String)
                Dim unused = SetProperty(_empresa, value)
            End Set
        End Property

        ''' <summary>
        ''' Novedad 1674: es el último pedido recordado del usuario (UltNumPedidoVta), que se abre solo al entrar en «Pedidos». Si ya no
        ''' está en esa empresa se busca en la otra de la pareja 1 ↔ 3 y, si no está en ninguna, la pantalla se abre sin pedido y sin
        ''' error. Solo vale para la primera carga del detalle.
        ''' </summary>
        <Newtonsoft.Json.JsonIgnore>
        Public Property EsPedidoRecordado As Boolean

        Private _numero As Integer
        Public Property numero As Integer
            Get
                Return _numero
            End Get
            Set(value As Integer)
                Dim unused = SetProperty(_numero, value)
            End Set
        End Property

        Private _cliente As String
        Public Property cliente As String
            Get
                Return _cliente
            End Get
            Set(value As String)
                Dim unused = SetProperty(_cliente, value)
            End Set
        End Property

        Private _contacto As String
        Public Property contacto As String
            Get
                Return _contacto
            End Get
            Set(value As String)
                Dim unused = SetProperty(_contacto, value)
            End Set
        End Property

        Private _nombre As String
        Public Property nombre As String
            Get
                Return _nombre
            End Get
            Set(value As String)
                Dim unused = SetProperty(_nombre, value)
            End Set
        End Property

        Private _direccion As String
        Public Property direccion As String
            Get
                Return _direccion
            End Get
            Set(value As String)
                Dim unused = SetProperty(_direccion, value)
                OnPropertyChanged(NameOf(DireccionMostrar))
            End Set
        End Property

        Private _direccionCompleta As String
        ''' <summary>NestoAPI#874: Dirección + Dirección 2 que compone la API (con una API anterior no llega). Solo para enseñar.</summary>
        Public Property direccionCompleta As String
            Get
                Return _direccionCompleta
            End Get
            Set(value As String)
                Dim unused = SetProperty(_direccionCompleta, value)
                OnPropertyChanged(NameOf(DireccionMostrar))
            End Set
        End Property

        ''' <summary>NestoAPI#874: lo que se pinta: la completa o, si no llega, la de siempre.</summary>
        <Newtonsoft.Json.JsonIgnore>
        Public ReadOnly Property DireccionMostrar As String
            Get
                Return Nesto.Infrastructure.Shared.DireccionParaMostrar.Elegir(direccion, direccionCompleta)
            End Get
        End Property

        Private _codPostal As String
        Public Property codPostal As String
            Get
                Return _codPostal
            End Get
            Set(value As String)
                Dim unused = SetProperty(_codPostal, value)
            End Set
        End Property

        Public ReadOnly Property noTieneProductos As Boolean
            Get
                Return Not tieneProductos
            End Get
        End Property

        Private _poblacion As String
        Public Property poblacion As String
            Get
                Return _poblacion
            End Get
            Set(value As String)
                Dim unused = SetProperty(_poblacion, value)
            End Set
        End Property

        Private _provincia As String
        Public Property provincia As String
            Get
                Return _provincia
            End Get
            Set(value As String)
                Dim unused = SetProperty(_provincia, value)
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
        Private _tieneProductos As Boolean
        Public Property tieneProductos As Boolean
            Get
                Return _tieneProductos
            End Get
            Set(value As Boolean)
                If SetProperty(_tieneProductos, value) Then
                    OnPropertyChanged(NameOf(noTieneProductos))
                End If
            End Set
        End Property
        Private _tienePendientes As Boolean
        Public Property tienePendientes As Boolean
            Get
                Return _tienePendientes
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_tienePendientes, value)
            End Set
        End Property
        Private _tienePicking As Boolean
        Public Property tienePicking As Boolean
            Get
                Return _tienePicking
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_tienePicking, value)
            End Set
        End Property
        Private _tieneFechasFuturas As Boolean
        Public Property tieneFechasFuturas As Boolean
            Get
                Return _tieneFechasFuturas
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_tieneFechasFuturas, value)
            End Set
        End Property
        Private _tienePresupuesto As Boolean
        Public Property tienePresupuesto As Boolean
            Get
                Return _tienePresupuesto
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_tienePresupuesto, value)
            End Set
        End Property
        ' Sugerencia 1184: retención viva (NestoAPI#698). Lo manda la API en la lista; al cargar o guardar el pedido se recalcula.
        Private _estaRetenido As Boolean
        Public Property estaRetenido As Boolean
            Get
                Return _estaRetenido
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_estaRetenido, value)
            End Set
        End Property
        Public ReadOnly Property tieneSeguimiento As Boolean
            Get
                Return Not String.IsNullOrEmpty(ultimoSeguimiento)
            End Get
        End Property

        Private _baseImponible As Decimal
        Public Property baseImponible As Decimal
            Get
                Return _baseImponible
            End Get
            Set(value As Decimal)
                Dim unused = SetProperty(_baseImponible, value)
            End Set
        End Property
        Private _total As Decimal
        Public Property total As Decimal
            Get
                Return _total
            End Get
            Set(value As Decimal)
                Dim unused = SetProperty(_total, value)
            End Set
        End Property

        Private _vendedor As String
        Public Property vendedor As String
            Get
                Return _vendedor
            End Get
            Set(value As String)
                Dim unused = SetProperty(_vendedor, value)
            End Set
        End Property

        Private _ultimoSeguimiento As String
        Public Property ultimoSeguimiento As String
            Get
                Return _ultimoSeguimiento
            End Get
            Set(value As String)
                Dim unused = SetProperty(_ultimoSeguimiento, value)
            End Set
        End Property

        ' Sugerencia 1551 (Paloma): en la pestaña «Pedidos» de la ficha del cliente, el estado de las líneas y el día en que salió
        ' lo servido. Los textos los compone la API (GET PedidosVenta?vendedor=&cliente=); una API anterior los deja vacíos.
        ''' <summary>«Facturado», o con mezcla «Facturado (15) · En curso (1) · Pendiente (1)».</summary>
        Public Property textoEstado As String
        ''' <summary>«27/11/26», «27/11 y 01/12»…; vacío si no ha salido nada.</summary>
        Public Property textoSalio As String
        ''' <summary>Para el tooltip de «Salió»: «27/11/26: 15 líneas · 01/12/26: 1 línea».</summary>
        Public Property detalleSalio As String
        Public ReadOnly Property TooltipSalio As String
            Get
                Return If(String.IsNullOrWhiteSpace(detalleSalio), Nothing, detalleSalio)
            End Get
        End Property

        Private _estaSeleccionado As Boolean = False
        Public Property estaSeleccionado As Boolean
            Get
                Return _estaSeleccionado
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_estaSeleccionado, value)
            End Set
        End Property

        Private _esNuevo As Boolean = False
        Public Property esNuevo As Boolean
            Get
                Return _esNuevo
            End Get
            Set(value As Boolean)
                Dim unused = SetProperty(_esNuevo, value)
            End Set
        End Property

        Public Function Contains(filtro As String) As Boolean Implements IFiltrableItem.Contains
            Return (Not IsNothing(DireccionMostrar) AndAlso DireccionMostrar.ToLower.Contains(filtro.ToLower)) OrElse
                    (Not IsNothing(nombre) AndAlso nombre.ToLower.Contains(filtro.ToLower)) OrElse
                    (Not IsNothing(cliente) AndAlso cliente.Trim.ToLower.Equals(filtro.Trim.ToLower)) OrElse
                    (Not IsNothing(vendedor) AndAlso vendedor.Trim.ToLower.Equals(filtro.Trim.ToLower)) OrElse
                    (numero = convertirCadenaInteger(filtro))
        End Function

        Private Function convertirCadenaInteger(texto As String) As Integer
            Dim valor As Integer
            Return IIf(Integer.TryParse(texto, valor), valor, Nothing)
        End Function
    End Class

    Public Class Producto
        Public Property producto() As String
        Public Property nombre() As String
        Public Property precio() As Decimal
        Public Property aplicarDescuento() As Boolean
        Public Property Stock() As Integer
        Public Property CantidadReservada() As Integer
        Public Property CantidadDisponible() As Integer
        Public Property descuento() As Decimal
        Public Property iva() As String
    End Class

    Public Class EnvioAgenciaDTO
        Public Property Numero As Integer
        Public Property AgenciaId As Integer
        Public Property Fecha As Date
        Public Property AgenciaNombre As String
        Public Property EnlaceSeguimiento As String
        Public Property Estado As Short
        Public Property Retorno As Short
        ' NestoAPI#258 slice (a): identificadores por canal externo que declara la agencia en el
        ' servidor; los canales (Prestashop/Amazon) confirman envíos con esto sin parsear el enlace.
        Public Property NumeroSeguimiento As String
        Public Property TransportistaPrestashop As String
        ' NestoAPI#417: lo que debe viajar como tracking a Prestashop (para el transportista
        ' genérico 160 es el ENLACE completo sin esquema; para CEX/Sending, el número pelado)
        Public Property TrackingPrestashop As String
        Public Property CarrierNameAmazon As String
        Public Property ShippingMethodAmazon As String
        ' NestoAPI 87cfeb51: Amazon exige CarrierCode en España ("GLS", "Correos Express" u "Other")
        Public Property CarrierCodeAmazon As String
        ' NestoAPI#880: reparto propio entregado con algún bulto de menos (lo calcula la API; con una API anterior, False)
        Public Property EntregaIncompleta As Boolean
        ' NestoAPI#880: «Entregado (reparto propio): 4 de 5 bultos. Falta RP251099-5»; Nothing si no es incompleta
        Public Property DetalleEntregaIncompleta As String
    End Class

    Public Class ParametroStringIntInt
        Public Property Empresa As String
        Public Property NumeroPedidoOriginal As Integer
        Public Property NumeroPedidoAmpliacion As Integer
        ' NestoAPI#324: el usuario confirmó "unir de todas formas" tras un fallo de validación
        Public Property SinPasarValidacion As Boolean
    End Class

    Public Class ParametroStringIntPedido
        Public Property Empresa As String
        Public Property NumeroPedidoOriginal As Integer
        Public Property PedidoAmpliacion As PedidoVentaDTO
    End Class
End Class

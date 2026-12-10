Imports Nesto.Infrastructure.Contracts

''' <summary>
''' Nesto#552 (sugerencia 717, Manuel): una línea de pedido pendiente de entregar, tal y como la devuelve
''' GET api/PedidosVenta/PendientesEntregar. Filtrable con la barra de filtro de siempre.
''' Sugerencia 1627 (Paloma, 10/12/26): también el teléfono del cliente, la fecha del pedido y si es una nota de entrega.
''' </summary>
Public Class LineaPendienteEntregar
    Implements IFiltrableItem

    Public Property Pedido As Integer
    Public Property Linea As Integer
    Public Property Cliente As String
    Public Property Contacto As String
    Public Property NombreCliente As String
    Public Property Vendedor As String
    Public Property Almacen As String
    Public Property FechaEntrega As Date
    Public Property Producto As String
    Public Property Texto As String
    Public Property Cantidad As Short
    Public Property Bruto As Decimal
    Public Property Usuario As String
    ' Sugerencia 1627: aditivos (con la API anterior llegan vacíos)
    Public Property Telefono As String
    Public Property FechaPedido As Date?
    Public Property NotaEntrega As Boolean
    ''' <summary>«NE928000» si el pedido es una nota de entrega; vacío si no.</summary>
    Public Property NumeroNota As String

    Public Function Contains(filtro As String) As Boolean Implements IFiltrableItem.Contains
        If String.IsNullOrWhiteSpace(filtro) Then
            Return True
        End If
        Dim f As String = filtro.Trim().ToLower()
        Return Pedido.ToString() = f OrElse
            (Cliente IsNot Nothing AndAlso Cliente.ToLower() = f) OrElse
            (Producto IsNot Nothing AndAlso Producto.ToLower() = f) OrElse
            (NombreCliente IsNot Nothing AndAlso NombreCliente.ToLower().Contains(f)) OrElse
            (Texto IsNot Nothing AndAlso Texto.ToLower().Contains(f)) OrElse
            (Vendedor IsNot Nothing AndAlso Vendedor.ToLower() = f) OrElse
            (Almacen IsNot Nothing AndAlso Almacen.ToLower() = f) OrElse
            (Usuario IsNot Nothing AndAlso Usuario.ToLower().Contains(f)) OrElse
            (Telefono IsNot Nothing AndAlso Telefono.ToLower().Contains(f)) OrElse
            (NumeroNota IsNot Nothing AndAlso NumeroNota.ToLower() = f)
    End Function
End Class

''' <summary>
''' Sugerencia 1627 (Paloma, 10/12/26): «Una fila por pedido» en «Pendientes de entregar», tal y como la devuelve
''' GET api/PedidosVenta/PendientesEntregar/PorPedido (la API agrupa las mismas líneas). Filtrable con la barra de filtro de siempre.
''' </summary>
Public Class PedidoPendienteEntregar
    Implements IFiltrableItem

    Public Property Pedido As Integer
    Public Property Cliente As String
    Public Property Contacto As String
    Public Property NombreCliente As String
    Public Property Telefono As String
    Public Property Vendedor As String
    ''' <summary>El almacén de las líneas (si hay varios, separados por comas).</summary>
    Public Property Almacen As String
    Public Property FechaPedido As Date?
    ''' <summary>La primera fecha de entrega de sus líneas pendientes.</summary>
    Public Property FechaEntrega As Date
    Public Property NotaEntrega As Boolean
    Public Property NumeroNota As String
    Public Property NumeroLineas As Integer
    Public Property Unidades As Integer
    Public Property Bruto As Decimal

    Public Function Contains(filtro As String) As Boolean Implements IFiltrableItem.Contains
        If String.IsNullOrWhiteSpace(filtro) Then
            Return True
        End If
        Dim f As String = filtro.Trim().ToLower()
        Return Pedido.ToString() = f OrElse
            (Cliente IsNot Nothing AndAlso Cliente.ToLower() = f) OrElse
            (NombreCliente IsNot Nothing AndAlso NombreCliente.ToLower().Contains(f)) OrElse
            (Telefono IsNot Nothing AndAlso Telefono.ToLower().Contains(f)) OrElse
            (Vendedor IsNot Nothing AndAlso Vendedor.ToLower() = f) OrElse
            (Almacen IsNot Nothing AndAlso Almacen.ToLower().Contains(f)) OrElse
            (NumeroNota IsNot Nothing AndAlso NumeroNota.ToLower() = f)
    End Function
End Class

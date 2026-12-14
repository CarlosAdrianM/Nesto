Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>
''' Novedad 1674: el detalle no ha encontrado el pedido recordado (UltNumPedidoVta) ni en su empresa ni en la otra de la pareja 1 ↔ 3.
''' La lista que lo tiene elegido (el mismo objeto <see cref="Resumen"/>) quita la selección, sin enseñar ningún error.
''' </summary>
Public NotInheritable Class PedidoRecordadoNoEncontradoMensaje
    Public Sub New(resumen As ResumenPedido)
        Me.Resumen = resumen
    End Sub

    Public ReadOnly Property Resumen As ResumenPedido
End Class

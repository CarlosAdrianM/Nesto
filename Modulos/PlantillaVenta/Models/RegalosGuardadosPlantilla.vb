''' <summary>
''' Novedades 1744 y 1746 (Alberto Sancho, pedido 933707, 21/12/26): al modificar con la plantilla un pedido con picking para
''' AÑADIR productos, la plantilla decía «La línea del producto 43222 ya tiene picking en el almacén y no se puede quitar desde
''' la plantilla» sin que él hubiera quitado nada. El 43222 era un regalo de Ganavisiones con UNA unidad en Algete, la que tenía
''' reservada el propio pedido: la lista de regalos que se pueden elegir hoy (GET api/Ganavisiones/ProductosBonificables) no lo
''' traía por falta de disponible, y la plantilla solo conservaba los regalos del pedido que venían en esa lista.
'''
''' <para>LA REGLA (pura): un regalo que el pedido YA lleva guardado (idLineaPedido &lt;&gt; 0) sigue en el pedido, venga o no en
''' la lista de hoy (sin disponible, Ganavisión caducado o retirado…) y aunque hoy saliera bloqueado: es suyo, y la API lo
''' respeta igual al guardar (ValidadorGanavisiones, NestoAPI#228: solo valida las unidades nuevas). Los regalos nuevos solo
''' se pueden elegir de la lista, como siempre.</para>
''' </summary>
Public NotInheritable Class RegalosGuardadosPlantilla

    Private Const SUFIJO_BONIFICADO As String = " (BONIFICADO)"

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Pone en <paramref name="lista"/> (los regalos que se pueden elegir hoy) las cantidades de <paramref name="regalosBorrador"/>
    ''' (los del borrador o del pedido que se modifica). Los guardados que no vienen en la lista se añaden al final con sus datos
    ''' guardados (precio, IVA, texto). Devuelve los añadidos.
    ''' </summary>
    Public Shared Function Aplicar(lista As IList(Of LineaRegalo), regalosBorrador As IEnumerable(Of LineaRegalo)) As List(Of LineaRegalo)
        Dim anadidos As New List(Of LineaRegalo)
        If lista Is Nothing OrElse regalosBorrador Is Nothing Then
            Return anadidos
        End If

        For Each regaloBorrador In regalosBorrador.Where(Function(r) r IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(r.producto))
            Dim producto As String = regaloBorrador.producto.Trim()
            Dim guardado As Boolean = EsGuardado(regaloBorrador)
            Dim existente As LineaRegalo = lista.FirstOrDefault(Function(r) String.Equals(r?.producto?.Trim(), producto, StringComparison.OrdinalIgnoreCase))
            If existente IsNot Nothing Then
                If guardado AndAlso existente.bloqueado Then
                    existente.bloqueado = False ' ya lo lleva el pedido: bloqueado, la cantidad se quedaría en 0 y se caería
                End If
                existente.cantidad = regaloBorrador.cantidad
                existente.idLineaPedido = regaloBorrador.idLineaPedido ' Novedad 750: el PUT la actualiza, no la recrea
            ElseIf guardado Then
                Dim conservado As New LineaRegalo With {
                    .producto = producto,
                    .texto = TextoSinSufijo(regaloBorrador.texto),
                    .precio = regaloBorrador.precio,
                    .iva = regaloBorrador.iva,
                    .ganavisiones = regaloBorrador.ganavisiones,
                    .stocks = regaloBorrador.stocks
                }
                conservado.cantidad = regaloBorrador.cantidad
                conservado.idLineaPedido = regaloBorrador.idLineaPedido
                lista.Add(conservado)
                anadidos.Add(conservado)
            End If
        Next

        Return anadidos
    End Function

    ''' <summary>Un regalo que ya está guardado en el pedido (tiene su línea) y con unidades.</summary>
    Public Shared Function EsGuardado(regalo As LineaRegalo) As Boolean
        Return regalo IsNot Nothing AndAlso regalo.idLineaPedido <> 0 AndAlso regalo.cantidad > 0
    End Function

    ''' <summary>
    ''' El texto de la línea guardada ya lleva « (BONIFICADO)», y al guardar se vuelve a poner: se quita para no duplicarlo.
    ''' (Si venía cortado a 50, al guardar se vuelve a cortar a 50 y queda igual.)
    ''' </summary>
    Friend Shared Function TextoSinSufijo(texto As String) As String
        If texto Is Nothing Then
            Return Nothing
        End If
        Dim limpio As String = texto.TrimEnd()
        If limpio.EndsWith(SUFIJO_BONIFICADO, StringComparison.OrdinalIgnoreCase) Then
            Return limpio.Substring(0, limpio.Length - SUFIJO_BONIFICADO.Length).TrimEnd()
        End If
        Return limpio
    End Function

End Class

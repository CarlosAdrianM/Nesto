Imports Nesto.Models

''' <summary>Sugerencia 1677: lo que se sabe de lo que tiene sin guardar una pestaña «Pedidos».</summary>
Public Enum EstadoCambiosPestanaPedidos
    ''' <summary>No hay nada sin guardar: se puede cargar otro pedido en ella sin perder nada.</summary>
    SinCambios
    ''' <summary>Hay algo sin guardar (un pedido nuevo a medias, la cabecera o las líneas cambiadas…): no se toca.</summary>
    ConCambios
    ''' <summary>No se puede saber con seguridad (guardando, sin foto del pedido guardado, sin lista…): no se toca.</summary>
    NoSeSabe
End Enum

''' <summary>Sugerencia 1677: una pestaña «Pedidos» abierta, para elegir cuál se reutiliza.</summary>
Public Class PestanaPedidosCandidata
    Public Sub New(ordenActivacion As Long, estado As EstadoCambiosPestanaPedidos)
        Me.OrdenActivacion = ordenActivacion
        Me.Estado = estado
    End Sub

    ''' <summary>Cuanto mayor, más reciente fue su última activación; 0 = no se sabe (nunca se ha activado).</summary>
    Public ReadOnly Property OrdenActivacion As Long
    Public ReadOnly Property Estado As EstadoCambiosPestanaPedidos
End Class

''' <summary>
''' Sugerencia 1677 (OK de Carlos 14/12/26). LA REGLA, pura: al grabar un pedido NUEVO desde la plantilla, ¿qué pestaña «Pedidos»
''' abierta se reutiliza para enseñarlo, o ninguna (y se abre una nueva, como antes)?
''' - Solo valen las que no tienen nada sin guardar (<see cref="EstadoCambiosPestanaPedidos.SinCambios"/>): nunca se pierde trabajo.
''' - Entre ellas, la activada más recientemente; si de ninguna se sabe, la primera. Las demás no se cierran.
''' - Ninguna sin cambios (o ninguna abierta): Nothing → pestaña nueva.
''' </summary>
Public Module ReglaPestanaPedidosReutilizable

    ''' <summary>La posición en <paramref name="candidatas"/> de la pestaña que se reutiliza; -1 si ninguna.</summary>
    Public Function Elegir(candidatas As IList(Of PestanaPedidosCandidata)) As Integer
        If candidatas Is Nothing Then
            Return -1
        End If
        Dim elegida As Integer = -1
        For i = 0 To candidatas.Count - 1
            Dim c = candidatas(i)
            If c Is Nothing OrElse c.Estado <> EstadoCambiosPestanaPedidos.SinCambios Then
                Continue For
            End If
            If elegida < 0 OrElse c.OrdenActivacion > candidatas(elegida).OrdenActivacion Then
                elegida = i
            End If
        Next
        Return elegida
    End Function

    ''' <summary>
    ''' Lo que tiene sin guardar el detalle de una pestaña, con LA MISMA lógica que ya usa el detalle: <c>TieneCambiosSinGuardar</c>
    ''' (pedido nuevo sin guardar, cabecera cambiada o cupón sin guardar; Issue #254) y, para las líneas, los prepagos y los
    ''' vencimientos, el cambio del usuario de «Recargar conservando mis cambios» (Nesto#642: la foto del pedido al cargarlo o al
    ''' guardarlo frente a lo que hay en pantalla, <see cref="FusionCambiosPedido"/>).
    ''' </summary>
    ''' <param name="enPantalla">El pedido en pantalla; Nothing = no hay pedido (nada que perder).</param>
    ''' <param name="guardando">Se está guardando ahora mismo: no se sabe cómo quedará.</param>
    ''' <param name="tieneCambiosSinGuardar">El <c>TieneCambiosSinGuardar</c> del detalle.</param>
    ''' <param name="fotoAlCargar">La foto del pedido guardado; Nothing = no se sabe (p. ej. guardado con líneas nuevas).</param>
    Public Function EstadoDelDetalle(enPantalla As PedidoVentaDTO, guardando As Boolean, tieneCambiosSinGuardar As Boolean,
                                     fotoAlCargar As PedidoVentaDTO) As EstadoCambiosPestanaPedidos
        If guardando Then
            Return EstadoCambiosPestanaPedidos.NoSeSabe
        End If
        If tieneCambiosSinGuardar Then
            Return EstadoCambiosPestanaPedidos.ConCambios
        End If
        If enPantalla Is Nothing Then
            Return EstadoCambiosPestanaPedidos.SinCambios
        End If
        If fotoAlCargar Is Nothing Then
            Return EstadoCambiosPestanaPedidos.NoSeSabe
        End If
        Try
            ' El cambio del usuario: lo que «Recargar conservando mis cambios» pondría encima de un pedido que nadie ha tocado
            Dim resultado As ResultadoFusionPedido = FusionCambiosPedido.Fusionar(fotoAlCargar, enPantalla, FusionCambiosPedido.ClonarPedido(fotoAlCargar))
            If resultado.CambiosAplicados > 0 OrElse resultado.Conflictos.Count > 0 OrElse resultado.Avisos.Count > 0 Then
                Return EstadoCambiosPestanaPedidos.ConCambios
            End If
            Return EstadoCambiosPestanaPedidos.SinCambios
        Catch ex As Exception
            Return EstadoCambiosPestanaPedidos.NoSeSabe
        End Try
    End Function

    ''' <summary>
    ''' El de una pestaña entera: sin lista (aún no se ha cargado) o con la lista ocupada (cargando, uniendo pedidos, buscando) no se
    ''' sabe; si no, el peor de sus detalles. Sin ningún detalle, nada que perder si tampoco hay pedido elegido; con pedido elegido y
    ''' sin detalle a la vista, no se sabe.
    ''' </summary>
    ''' <param name="estadosDetalles">Uno por cada vista del detalle; <see cref="EstadoCambiosPestanaPedidos.NoSeSabe"/> si su ViewModel no es el del detalle.</param>
    Public Function EstadoDeLaPestana(tieneLista As Boolean, listaOcupada As Boolean, hayPedidoElegido As Boolean,
                                      estadosDetalles As IEnumerable(Of EstadoCambiosPestanaPedidos)) As EstadoCambiosPestanaPedidos
        If Not tieneLista OrElse listaOcupada Then
            Return EstadoCambiosPestanaPedidos.NoSeSabe
        End If
        Dim estados = If(estadosDetalles, Enumerable.Empty(Of EstadoCambiosPestanaPedidos)()).ToList()
        If estados.Count = 0 Then
            Return If(hayPedidoElegido, EstadoCambiosPestanaPedidos.NoSeSabe, EstadoCambiosPestanaPedidos.SinCambios)
        End If
        If estados.Contains(EstadoCambiosPestanaPedidos.ConCambios) Then
            Return EstadoCambiosPestanaPedidos.ConCambios
        End If
        If estados.Contains(EstadoCambiosPestanaPedidos.NoSeSabe) Then
            Return EstadoCambiosPestanaPedidos.NoSeSabe
        End If
        Return EstadoCambiosPestanaPedidos.SinCambios
    End Function

End Module

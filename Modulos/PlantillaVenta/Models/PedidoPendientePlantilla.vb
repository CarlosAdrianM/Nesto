Imports System.Globalization
Imports Newtonsoft.Json

''' <summary>
''' Nesto#550 / Nesto#554 (sugerencias 759 y 775, Paloma): un pedido pendiente del cliente tal y como lo devuelve
''' GET api/PlantillaVentas/PedidosPendientesDetalle. Numero = 0 es «Pedido nuevo» (la opción de no ampliar ninguno).
''' </summary>
Public Class PedidoPendientePlantilla
    Private Shared ReadOnly culturaEspanola As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Public Const TEXTO_PEDIDO_NUEVO As String = "Pedido nuevo"
    ''' <summary>Sugerencia 1693: la opción de no ampliar cuando lo que se crea es un presupuesto.</summary>
    Public Const TEXTO_PRESUPUESTO_NUEVO As String = "Presupuesto nuevo"

    Public Property Numero As Integer
    ''' <summary>Fecha del pedido.</summary>
    Public Property Fecha As DateTime?
    ''' <summary>Líneas pendientes.</summary>
    Public Property NumeroLineas As Integer
    ''' <summary>Base imponible de las líneas pendientes.</summary>
    Public Property BaseImponible As Decimal
    ''' <summary>La fecha de entrega más próxima de las líneas pendientes.</summary>
    Public Property FechaEntrega As DateTime?
    ''' <summary>Nesto#554: las notas de entrega no se pueden modificar desde la plantilla.</summary>
    Public Property NotaEntrega As Boolean
    ''' <summary>Alguna línea pendiente ya tiene picking.</summary>
    Public Property TienePicking As Boolean
    ''' <summary>Retenido «hasta nuevo aviso» (NestoAPI#698).</summary>
    Public Property Retenido As Boolean
    ''' <summary>
    ''' Sugerencia 1693 (Marta): es un presupuesto (líneas en estado -3). La API solo los manda con ?presupuestos=true; una API
    ''' anterior no conoce el parámetro, no manda esto (False) y devuelve pedidos.
    ''' </summary>
    Public Property EsPresupuesto As Boolean

    ''' <summary>Lo que se enseña en el desplegable «Ampliar en el pedido» y en el diálogo de pendientes.</summary>
    <JsonIgnore>
    Public ReadOnly Property Texto As String
        Get
            Return Describir(Me)
        End Get
    End Property

    ''' <summary>La opción «Pedido nuevo» que cierra la lista (igual que el 0 de siempre).</summary>
    Public Shared Function PedidoNuevo(Optional esPresupuesto As Boolean = False) As PedidoPendientePlantilla
        Return New PedidoPendientePlantilla With {.Numero = 0, .EsPresupuesto = esPresupuesto}
    End Function

    ''' <summary>
    ''' Sugerencia 1693: lo que se puede ampliar según lo que se crea. Con presupuestos, solo lo que trae EsPresupuesto = True (una
    ''' API anterior ignora el parámetro y devuelve pedidos: se descartan para no mezclar nunca). Con pedidos, lo que mande la API tal cual:
    ''' ahí puede venir alguno con EsPresupuesto = True (presupuesto con líneas ya en curso con picking) y no se oculta. Sin repetidos, en el
    ''' orden de la API, y «Pedido nuevo» o «Presupuesto nuevo» (Numero = 0) al final.
    ''' </summary>
    Public Shared Function ParaAmpliar(deLaApi As IEnumerable(Of PedidoPendientePlantilla), presupuestos As Boolean) As List(Of PedidoPendientePlantilla)
        Dim lista = If(deLaApi, Enumerable.Empty(Of PedidoPendientePlantilla)()).
            Where(Function(p) p IsNot Nothing AndAlso p.Numero <> 0 AndAlso (Not presupuestos OrElse p.EsPresupuesto)).
            GroupBy(Function(p) p.Numero).Select(Function(g) g.First()).ToList()
        lista.Add(PedidoNuevo(presupuestos))
        Return lista
    End Function

    ''' <summary>
    ''' Sugerencia 1693: qué es de verdad el pedido que se va a ampliar, por el estado de sus líneas: con alguna pendiente de pedido
    ''' (-1 a 1), pedido (False); si no, con alguna de presupuesto (-3), presupuesto (True); sin ninguna, no se sabe (Nothing).
    ''' </summary>
    Public Shared Function EsPresupuestoPorLineas(estados As IEnumerable(Of Short)) As Boolean?
        Dim lista = If(estados, Enumerable.Empty(Of Short)()).ToList()
        If lista.Any(Function(e) e >= -1 AndAlso e <= 1) Then
            Return False
        End If
        If lista.Any(Function(e) e = ESTADO_PRESUPUESTO) Then
            Return True
        End If
        Return Nothing
    End Function

    Private Const ESTADO_PRESUPUESTO As Short = -3

    ''' <summary>
    ''' Sugerencia 1693: el motivo para no ampliar (Nothing si se puede). Nunca un presupuesto en un pedido ni al revés: ni por lo
    ''' que dice la lista (<paramref name="elegido"/>, Nothing si no está en ella) ni por las líneas del pedido leído de la API
    ''' (<paramref name="esPresupuestoPorLineas"/>, Nothing si no se sabe).
    ''' </summary>
    Public Shared Function MotivoNoSePuedeAmpliar(numero As Integer, creandoPresupuesto As Boolean, elegido As PedidoPendientePlantilla,
                                                  esPresupuestoPorLineas As Boolean?) As String
        If numero = 0 Then
            Return Nothing
        End If
        ' Con pedidos la lista puede traer un presupuesto con líneas en curso: ahí mandan las líneas, no la marca de la lista
        Dim laListaDiceOtro As Boolean = creandoPresupuesto AndAlso elegido IsNot Nothing AndAlso Not elegido.EsPresupuesto
        Dim lasLineasDicenOtro As Boolean = esPresupuestoPorLineas.HasValue AndAlso esPresupuestoPorLineas.Value <> creandoPresupuesto
        If Not laListaDiceOtro AndAlso Not lasLineasDicenOtro Then
            Return Nothing
        End If
        If creandoPresupuesto Then
            Return $"El {numero} es un pedido y lo que está creando es un presupuesto: un presupuesto no se puede añadir a un pedido. Elija un presupuesto o «{TEXTO_PRESUPUESTO_NUEVO}», por favor."
        End If
        Return $"El {numero} es un presupuesto y lo que está creando es un pedido: un pedido no se puede añadir a un presupuesto. Elija un pedido o «{TEXTO_PEDIDO_NUEVO}», por favor."
    End Function

    ''' <summary>
    ''' Nesto#550: «928141 · del 08/10/2026 · 5 líneas · 138,10 € · entrega 09/10/2027 · retenido · con picking».
    ''' Lo que no se sabe (sin fecha, sin líneas) no se escribe. Numero = 0 → «Pedido nuevo».
    ''' </summary>
    Public Shared Function Describir(pedido As PedidoPendientePlantilla) As String
        If pedido Is Nothing Then
            Return TEXTO_PEDIDO_NUEVO
        End If
        If pedido.Numero = 0 Then
            Return If(pedido.EsPresupuesto, TEXTO_PRESUPUESTO_NUEVO, TEXTO_PEDIDO_NUEVO)
        End If

        Dim partes As New List(Of String) From {pedido.Numero.ToString(culturaEspanola)}
        If pedido.Fecha.HasValue Then
            partes.Add($"del {pedido.Fecha.Value.ToString("dd/MM/yyyy", culturaEspanola)}")
        End If
        If pedido.NumeroLineas > 0 Then
            partes.Add(If(pedido.NumeroLineas = 1, "1 línea", $"{pedido.NumeroLineas} líneas"))
            partes.Add($"{pedido.BaseImponible.ToString("N2", culturaEspanola)} €")
        End If
        If pedido.FechaEntrega.HasValue Then
            partes.Add($"entrega {pedido.FechaEntrega.Value.ToString("dd/MM/yyyy", culturaEspanola)}")
        End If
        If pedido.Retenido Then
            partes.Add("retenido")
        End If
        If pedido.TienePicking Then
            partes.Add("con picking")
        End If
        If pedido.NotaEntrega Then
            partes.Add("nota de entrega")
        End If
        Return String.Join(" · ", partes)
    End Function
End Class

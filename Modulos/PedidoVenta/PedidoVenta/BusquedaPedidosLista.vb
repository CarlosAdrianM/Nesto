Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>Qué hace la «Lista de Pedidos» con el texto del filtro cuando hay que ir más allá de los pedidos cargados (sugerencia 1557).</summary>
Public Enum TipoBusquedaLista
    ''' <summary>Vacío o sintaxis del filtro de la lista («campo:valor», «-texto», «a|b»): no se busca en la API.</summary>
    SoloFiltro
    ''' <summary>Un número de menos de 9 cifras: primero se abre como pedido (como siempre); si no existe, se busca como cliente.</summary>
    NumeroPedido
    ''' <summary>A la API (GET PedidosVenta/Buscar): número de cliente, trozo del nombre o teléfono; lo clasifica el servidor.</summary>
    Buscar
End Enum

''' <summary>
''' PURA. Sugerencia 1557 (Paloma, tiendas; decisión de Carlos 02/12/26). La lista enseña los pedidos propios; el filtro los filtra en
''' memoria. Si al pulsar Intro no queda ninguno (o se pulsa «Buscar en todos los pedidos»), se busca en la API, que decide el alcance
''' por el usuario (tiendas y oficina: los de cualquiera; el resto: los suyos). La regla, para que sea predecible:
''' <list type="number">
''' <item>«cliente:1234» busca SIEMPRE por número de cliente (también con un número que sea de un pedido).</item>
''' <item>Un número de menos de 9 cifras, con Intro: primero como número de pedido (lo de siempre); si ese pedido no existe, como
''' número de cliente.</item>
''' <item>9 cifras o más (con espacios, puntos, guiones, paréntesis o «+»): teléfono. Con letras: trozo del nombre (3 o más).</item>
''' <item>«Buscar en todos los pedidos» nunca abre un pedido por número: un número es siempre un cliente.</item>
''' <item>La sintaxis del filtro («campo:valor», «-texto», «a|b») no se busca en la API.</item>
''' </list>
''' </summary>
Public Class BusquedaPedidosLista
    Public Const PREFIJO_CLIENTE As String = "cliente:"
    ''' <summary>El máximo que devuelve la API (ReglaBusquedaPedidos.MAXIMO_RESULTADOS): más es que contesta otra cosa (API vieja).</summary>
    Public Const MAXIMO_RESULTADOS As Integer = 50
    ''' <summary>Pedidos y clientes tienen menos cifras; con 9 o más es un teléfono (como en la API).</summary>
    Public Const CIFRAS_TELEFONO As Integer = 9

    Public Property Tipo As TipoBusquedaLista
    ''' <summary>Lo que se manda a la API (sin el prefijo «cliente:»).</summary>
    Public Property Texto As String
    Public Property NumeroPedido As Integer

    ''' <param name="explicita">True con «Buscar en todos los pedidos»: un número se busca como cliente, sin abrirlo como pedido.</param>
    Public Shared Function Interpretar(filtro As String, explicita As Boolean) As BusquedaPedidosLista
        Dim texto As String = If(filtro, String.Empty).Trim()
        If texto = String.Empty Then
            Return SoloFiltro()
        End If
        If texto.StartsWith(PREFIJO_CLIENTE, StringComparison.OrdinalIgnoreCase) Then
            Dim cliente As String = texto.Substring(PREFIJO_CLIENTE.Length).Trim()
            Return If(cliente = String.Empty, SoloFiltro(), New BusquedaPedidosLista With {.Tipo = TipoBusquedaLista.Buscar, .Texto = cliente})
        End If
        If texto.StartsWith("-") OrElse texto.Contains("|") OrElse texto.Contains(":") Then
            Return SoloFiltro()
        End If
        Dim numero As Integer
        If Not explicita AndAlso texto.All(AddressOf Char.IsDigit) AndAlso texto.Length < CIFRAS_TELEFONO AndAlso
            Integer.TryParse(texto, numero) AndAlso numero > 0 Then
            Return New BusquedaPedidosLista With {.Tipo = TipoBusquedaLista.NumeroPedido, .Texto = texto, .NumeroPedido = numero}
        End If
        Return New BusquedaPedidosLista With {.Tipo = TipoBusquedaLista.Buscar, .Texto = texto}
    End Function

    Private Shared Function SoloFiltro() As BusquedaPedidosLista
        Return New BusquedaPedidosLista With {.Tipo = TipoBusquedaLista.SoloFiltro, .Texto = String.Empty}
    End Function

    ''' <summary>El texto de encima de la lista con el resultado de una búsqueda.</summary>
    Public Shared Function TextoResultado(texto As String, numeroPedidos As Integer) As String
        If numeroPedidos <= 0 Then
            Return $"No hay pedidos de {Entrecomillado(texto)} que usted pueda ver."
        End If
        Dim textoPedidos As String = If(numeroPedidos = 1, "1 pedido", $"{numeroPedidos} pedidos")
        Dim sufijo As String = If(numeroPedidos >= MAXIMO_RESULTADOS, $" (los {MAXIMO_RESULTADOS} más recientes)", String.Empty)
        Return $"Resultado de buscar {Entrecomillado(texto)}: {textoPedidos}{sufijo}"
    End Function

    ''' <summary>“texto” con comillas tipográficas (en VB no se pueden escribir dentro de un literal: cuentan como comillas rectas).</summary>
    Private Shared Function Entrecomillado(texto As String) As String
        Return ChrW(&H201C) & If(texto, String.Empty).Trim() & ChrW(&H201D)
    End Function
End Class

''' <summary>La respuesta de GET PedidosVenta/Buscar ya interpretada.</summary>
Public Class ResultadoBuscarPedidos
    ''' <summary>La API no tiene la búsqueda (404/405, o contesta otra acción con más de 50 pedidos): como antes, sin error.</summary>
    Public Property ApiSinBusqueda As Boolean
    ''' <summary>El 400 de la API (texto que no vale), de usted, para enseñarlo tal cual.</summary>
    Public Property Motivo As String
    Public Property Pedidos As List(Of ResumenPedido) = New List(Of ResumenPedido)
End Class

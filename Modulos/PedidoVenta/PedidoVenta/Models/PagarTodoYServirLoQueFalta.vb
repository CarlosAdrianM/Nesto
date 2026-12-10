''' <summary>
''' Novedad 1564 (Carlos 10/12/26): respuesta de POST api/PedidosVenta/{empresa}/{pedido}/PagarTodoYServirLoQueFalta (ensayo y de verdad).
''' La API calcula lo que se lleva hoy la clienta y lo que queda (el «recoger» de cada línea); Nesto no manda números.
''' </summary>
Public Class ResultadoPagarTodoYServirLoQueFaltaDTO
    Public Property Empresa As String
    Public Property Pedido As Integer
    Public Property Ensayo As Boolean
    Public Property Entrega As String
    Public Property Almacen As String
    Public Property Tienda As String
    Public Property RutaNota As String
    Public Property LlegadaEstimada As Date?
    Public Property UnidadesSeLleva As Integer
    Public Property UnidadesQuedan As Integer
    Public Property Lineas As List(Of LineaPagarTodoYServirLoQueFaltaDTO) = New List(Of LineaPagarTodoYServirLoQueFaltaDTO)()
    ''' <summary>De usted: en el ensayo, para confirmar; de verdad, lo que se ha hecho y el paso siguiente.</summary>
    Public Property Mensaje As String
    Public Property Avisos As List(Of String) = New List(Of String)()
End Class

''' <summary>Novedad 1564: una línea, con lo que se lleva hoy y lo que queda.</summary>
Public Class LineaPagarTodoYServirLoQueFaltaDTO
    Public Property NumeroOrden As Integer
    Public Property Producto As String
    Public Property Texto As String
    Public Property Cantidad As Integer
    Public Property Disponible As Integer
    Public Property SeLleva As Integer
    Public Property Queda As Integer
    Public Property RecogerAntes As Integer
End Class

''' <summary>Novedad 1564: las dos formas de servir lo que falta (los valores que entiende la API).</summary>
Public NotInheritable Class EntregasLoQueFalta
    Private Sub New()
    End Sub

    ''' <summary>Se le envía por ruta desde Algete en cuanto haya stock.</summary>
    Public Const RUTA As String = "Ruta"
    ''' <summary>Lo recoge en la tienda: le llega en la siguiente reposición de Algete.</summary>
    Public Const RECOGE_EN_TIENDA As String = "RecogeEnTienda"
End Class

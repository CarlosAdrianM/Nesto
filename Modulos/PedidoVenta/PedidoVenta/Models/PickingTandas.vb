''' <summary>
''' Picking por tandas y «solo online» (NestoAPI, 30/12/26): GET api/Picking/ListaDia. Con el interruptor de la API apagado, Encendido = False y la
''' ventana del picking queda como siempre.
''' </summary>
Public Class ListaDiaPicking
    Public Const MODO_SOLO_ONLINE As String = "SoloOnline"
    Public Const MODO_SIGUIENTE_TANDA As String = "SiguienteTanda"

    Public Property Encendido As Boolean
    Public Property ModoPorDefecto As String
    ''' <summary>La lista de hoy tendría que estar hecha y no se ha podido hacer: no es que no quede nada.</summary>
    Public Const ESTADO_SIN_CREAR As String = "SinCrear"

    ''' <summary>«NoToca», «SinCrear», «EnMarcha» o «Terminada». <see cref="TextoLista"/> lo dice en una frase.</summary>
    Public Property EstadoLista As String
    Public Property TextoLista As String
    Public Property PedidosPendientes As Integer
    Public Property UnidadesPendientes As Integer
    ''' <summary>Los pedidos que quedan por sacar, en su orden.</summary>
    Public Property Pendientes As New List(Of Integer)
End Class

''' <summary>GET api/Picking/SiguienteTanda. Tanda = Nothing si no ha salido ninguna (el Texto lo dice).</summary>
Public Class ResultadoSiguienteTanda
    Public Property Texto As String
    Public Property Tanda As Integer?
    Public Property Picking As Integer?
End Class

Imports Nesto.Infrastructure.Models.Alquileres

Public Interface IProductosAlquilerService
    Function LeerProductosAlquiler() As Task(Of List(Of ProductoAlquilerModel))
    Function LeerMovimientosAlquiler(empresa As String, pedido As Integer) As Task(Of List(Of MovimientoAlquilerModel))
    Function LeerComprasAlquiler(producto As String, numSerie As String) As Task(Of List(Of CompraAlquilerModel))
    Function LeerInmovilizadosAlquiler(empresa As String, numero As String) As Task(Of List(Of ExtractoInmovilizadoModel))
    ' Nesto#340 Fase 1C.3: grid principal (cabeceras editables del producto).
    Function LeerCabecerasAlquiler(empresa As String, producto As String) As Task(Of List(Of AlquilerModel))
    ' Novedad 1181: todos los alquileres de un cliente, de cualquier producto (solo consulta).
    Function LeerCabecerasAlquilerPorCliente(empresa As String, cliente As String) As Task(Of List(Of AlquilerModel))
    Function GuardarCabecerasAlquiler(empresa As String, producto As String, cabeceras As List(Of AlquilerModel)) As Task(Of List(Of AlquilerModel))
    ' NestoAPI#913 (30/12/26): los avisos de los registros de un producto o de un cliente (uno de los dos), en una llamada.
    Function LeerAvisosAparatos(producto As String, cliente As String) As Task(Of List(Of AvisosRegistroModel))
End Interface

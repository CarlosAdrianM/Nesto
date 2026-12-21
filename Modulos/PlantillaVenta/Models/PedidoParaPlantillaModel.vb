''' <summary>
''' Nesto#397: el pedido YA en forma de plantilla, tal y como lo devuelve
''' GET api/PedidosVenta/ParaPlantilla. La inversión (colapsar ofertas, clasificar Ganavisiones)
''' la hace NestoAPI; aquí solo se deserializa y se mapea a BorradorPlantillaVenta.
''' </summary>
Public Class PedidoParaPlantillaModel
    Public Property Empresa As String
    Public Property Cliente As String
    Public Property Contacto As String
    ''' <summary>Nº del pedido en edición: la plantilla guardará con PUT sobre este número.</summary>
    Public Property NumeroPedido As Integer
    Public Property EsPresupuesto As Boolean
    Public Property FormaPago As String
    Public Property PlazosPago As String
    Public Property ComentarioPicking As String
    ''' <summary>Nesto#562 (NestoAPI#723): «Su pedido / P.O.». Mientras NestoAPI no lo mande en ParaPlantilla, llega a Nothing.</summary>
    Public Property SuPedido As String
    Public Property Comentarios As String
    Public Property Ruta As String
    Public Property ServirJunto As Boolean
    Public Property ModoServicio As Byte?
    Public Property MantenerJunto As Boolean
    ''' <summary>Nesto#493: modo de facturación guardado. Nothing mientras la API no lo devuelva aquí: entonces
    ''' manda MantenerJunto y el sugerido de la API (que lee el guardado por el número) lo completa.</summary>
    Public Property ModoFacturacion As Byte?
    Public Property FechaEntrega As Date?
    Public Property Almacen As String
    Public Property Lineas As New List(Of LineaParaPlantillaModel)
    Public Property Regalos As New List(Of RegaloParaPlantillaModel)
    ''' <summary>
    ''' NestoAPI#303: nº de líneas ya en albarán/factura que el servidor NO carga en la plantilla
    ''' (no son modificables). Se usa para avisar al usuario; el PUT las conserva sin tocar.
    ''' </summary>
    Public Property LineasEnAlbaranOFactura As Integer
End Class

Public Class LineaParaPlantillaModel
    Public Property Producto As String
    Public Property Texto As String
    Public Property Cantidad As Integer
    Public Property Precio As Decimal
    ''' <summary>El descuento de LÍNEA (LinPedidoVta.Descuento), no el del producto.</summary>
    Public Property Descuento As Decimal
    ''' <summary>
    ''' Incidencia 1504 (María José, pedido 931500, 27/11/26): el descuento de PRODUCTO de la línea de pago
    ''' (LinPedidoVta.DescuentoProducto), que es donde van los de campaña y el 100 % de las muestras. ParaPlantilla
    ''' no lo manda todavía (Nothing): lo completa Nesto con el GET del pedido (<see cref="DescuentosLineaPedido.Completar"/>).
    ''' </summary>
    Public Property DescuentoProducto As Decimal?
    Public Property AplicarDescuento As Boolean
    Public Property CantidadOferta As Integer
    Public Property PersonalizarOferta As Boolean
    Public Property PrecioOferta As Decimal
    Public Property DescuentoOferta As Decimal
    ''' <summary>Ids de LinPedidoVta originales para que el PUT actualice en vez de recrear.</summary>
    Public Property IdLineaPago As Integer
    Public Property IdLineaOferta As Integer?
    ''' <summary>
    ''' Las líneas con PICKING ya están preparadas en el almacén: no se pueden modificar ni
    ''' quitar desde la plantilla (se valida contra datos frescos antes del PUT).
    ''' </summary>
    Public Property PagoTienePicking As Boolean
    Public Property OfertaTienePicking As Boolean
    ''' <summary>
    ''' Sugerencia 756 (Sancho, pedido 929207): el grupo del producto. Sin él, las líneas que ya tenía el pedido no contaban
    ''' en la base bonificable de Ganavisiones al modificar con la plantilla.
    ''' </summary>
    Public Property Grupo As String
End Class

Public Class RegaloParaPlantillaModel
    Public Property Producto As String
    Public Property Texto As String
    Public Property Cantidad As Integer
    Public Property IdLinea As Integer
    Public Property TienePicking As Boolean
    ''' <summary>Novedades 1744/1746: precio unitario e IVA con los que está guardado (0 y Nothing con una API anterior).</summary>
    Public Property Precio As Decimal
    Public Property Iva As String
End Class

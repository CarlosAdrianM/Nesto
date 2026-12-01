Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports System.Threading.Tasks

Namespace Services
    ''' <summary>
    ''' Servicio para facturación masiva de pedidos por rutas
    ''' </summary>
    Public Interface IServicioFacturacionRutas
        ''' <summary>
        ''' Factura pedidos por rutas (propia o agencias)
        ''' </summary>
        ''' <param name="request">Parámetros de facturación (tipo ruta, fecha desde)</param>
        ''' <returns>Resultado con contadores y errores</returns>
        Function FacturarRutas(request As FacturarRutasRequestDTO) As Task(Of FacturarRutasResponseDTO)

        ''' <summary>
        ''' NestoAPI#592: factura UN pedido por el mismo camino que la facturación de rutas (lo usa
        ''' «Facturar al imprimir etiqueta» de Agencias). Misma respuesta que FacturarRutas.
        ''' </summary>
        Function FacturarPedido(empresa As String, pedido As Integer) As Task(Of FacturarRutasResponseDTO)

        ''' <summary>
        ''' Nesto#586 / NestoAPI#765: lo mismo, diciendo si quien factura ya ha confirmado que una nota de entrega se salta el
        ''' packing (SaltarPacking). Sin confirmar, la API contesta con el código NOTA_SIN_PACKING en PedidosConErrores.
        ''' </summary>
        Function FacturarPedido(empresa As String, pedido As Integer, saltarPacking As Boolean) As Task(Of FacturarRutasResponseDTO)

        ''' <summary>
        ''' NestoAPI#828: «Facturar al imprimir etiqueta» con el mismo núcleo que F8 en Ariadna (POST api/FacturacionRutas/FacturarEtiqueta):
        ''' factura el pedido del envío (la ruta propia no) y devuelve su papel para imprimirlo aquí; si ya estaba facturado y el
        ''' papel pendiente, lo devuelve otra vez sin volver a facturar.
        ''' </summary>
        Function FacturarEtiqueta(empresa As String, pedido As Integer, envio As Integer?, saltarPacking As Boolean) As Task(Of FacturarEtiquetaResponseDTO)

        ''' <summary>NestoAPI#828: dice a la API si el papel del packing ha salido por la impresora de Nesto (POST DocumentosEnPapel/Impresion).</summary>
        Function ConfirmarImpresionPapel(impresion As ImpresionDocumentoEnPapelDTO) As Task

        ''' <summary>
        ''' Genera un preview (simulación) de facturación SIN crear nada en la BD.
        ''' Muestra qué albaranes, facturas y notas de entrega se crearían con sus importes.
        ''' </summary>
        ''' <param name="request">Parámetros de facturación (tipo ruta, fecha desde)</param>
        ''' <returns>Preview con contadores, bases imponibles y muestra de pedidos</returns>
        Function PreviewFacturarRutas(request As FacturarRutasRequestDTO) As Task(Of PreviewFacturacionRutasResponseDTO)

        ''' <summary>
        ''' Obtiene la lista de tipos de ruta disponibles
        ''' </summary>
        ''' <returns>Lista de tipos de ruta con ID y nombre</returns>
        Function ObtenerTiposRuta() As Task(Of List(Of TipoRutaInfoDTO))

        ''' <summary>
        ''' NestoAPI#727: reúne en un pedido del contacto principal los albaranes de fin de mes (sin P.O.) hasta la fecha de
        ''' corte y los factura (POST api/FacturacionRutas/FinDeMes). Si la API dice que no (400/403), lanza una excepción
        ''' con su texto tal cual.
        ''' </summary>
        Function FacturarFinDeMes(request As FacturarFinDeMesRequestDTO) As Task(Of ResultadoFacturacionFinDeMesDTO)

        ''' <summary>
        ''' Sugerencia 1522: vista previa del fin de mes de UNA empresa (POST api/FacturacionRutas/FinDeMes/Previa), sin escribir
        ''' nada: los grupos que se facturarían con su Clave y su Huella, los saltados y los avisos. Errores como FacturarFinDeMes.
        ''' </summary>
        Function PreviaFinDeMes(request As FacturarFinDeMesRequestDTO) As Task(Of PreviaFinDeMesDTO)

        ''' <summary>
        ''' Sugerencia 1522: PUT api/FacturacionRutas/FinDeMes/Clientes/{cliente}: si el fin de mes junta todos los contactos del
        ''' cliente en una factura (True) o hace una por contacto (False, el valor por defecto). Queda guardado para los siguientes.
        ''' </summary>
        Function GuardarPreferenciaClienteFinDeMes(empresa As String, cliente As String, juntarContactos As Boolean) As Task(Of PreferenciaClienteFinDeMesDTO)
    End Interface
End Namespace

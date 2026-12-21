Imports System.Collections.ObjectModel
Imports Nesto.Models
Imports Nesto.Modulos.Cliente
Imports Nesto.Modulos.PedidoVenta

Public Interface IPlantillaVentaService
    Function CargarCliente(empresa As String, cliente As String, contacto As String) As Task(Of ClienteCrear)
    ''' <summary>Nesto#397: el pedido ya en forma de plantilla (GET api/PedidosVenta/ParaPlantilla).</summary>
    Function CargarPedidoParaPlantilla(empresa As String, numero As Integer) As Task(Of PedidoParaPlantillaModel)
    ''' <summary>Nesto#397 (Parte 1): un PedidoVentaDTO suelto (dump de ELMAH) a forma de plantilla (POST).</summary>
    Function ConvertirPedidoAPlantilla(jsonPedido As String) As Task(Of PedidoParaPlantillaModel)
    Function CargarClientesVendedor(filtroCliente As String, vendedor As String, todosLosVendedores As Boolean) As Task(Of ICollection(Of ClienteJson))
    ''' <summary>
    ''' Nesto#550/#554: los pedidos pendientes del cliente con lo que hace falta para describirlos (GET
    ''' api/PlantillaVentas/PedidosPendientesDetalle), más «Pedido nuevo» (Numero = 0) al final, como el 0 de siempre.
    ''' Sugerencia 1693: con <paramref name="presupuestos"/>, solo los presupuestos (?presupuestos=true) y «Presupuesto nuevo»;
    ''' nunca se mezclan (con presupuestos, lo que no traiga EsPresupuesto se descarta, por si la API es anterior y no conoce el
    ''' parámetro; con pedidos, lo que mande la API tal cual, aunque alguno traiga EsPresupuesto: líneas en curso con picking).
    ''' </summary>
    Function CargarListaPendientes(empresa As String, cliente As String, presupuestos As Boolean) As Task(Of List(Of PedidoPendientePlantilla))
    Function CargarProductosPlantilla(clienteSeleccionado As ClienteJson) As Task(Of ObservableCollection(Of LineaPlantillaVenta))
    ''' <summary>
    ''' Crea el pedido (POST api/PedidosVenta). Nesto#543: además del número, los pedidos que la API haya creado
    ''' aparte (los cursos van en otro pedido, serie CV); lista vacía si no hay ninguno o la API es anterior.
    ''' </summary>
    Function CrearPedido(pedido As PedidoVentaDTO) As Task(Of RespuestaCrearPedidoPlantilla)
    ''' <summary>Feria online 11/26: ¿hay que proponer pago al contado? (POST api/PedidosVenta/AvisoCondicionesCampana). Nothing si falla.</summary>
    Function ConsultarAvisoCondicionesCampana(pedido As PedidoVentaDTO) As Task(Of AvisoCondicionesCampanaRespuesta)
    ''' <summary>NestoAPI#889 (Black Friday 2026): ¿hay algo de una campaña «solo en stock» sin stock? (POST api/PedidosVenta/AvisoCampanaSoloEnStock). Nothing si falla.</summary>
    Function ConsultarAvisoCampanaSoloEnStock(pedido As PedidoVentaDTO) As Task(Of AvisoCampanaSoloEnStockRespuesta)
    ''' <summary>
    ''' Nesto#543 / NestoAPI#691: los eventos futuros de un curso, con sus modalidades
    ''' (GET api/Eventos/PorProducto). Lista vacía si no tiene ninguno; Nothing si no se ha podido consultar.
    ''' </summary>
    Function CargarEventosProducto(empresa As String, producto As String) As Task(Of List(Of EventoCursoDTO))
    Function EnviarCobroTarjeta(cobroTarjetaCorreo As String, cobroTarjetaMovil As String, totalPedido As Decimal, pedido As String, empresa As String, cliente As String) As Task(Of ControlesUsuario.Models.RespuestaEnlacePago)
    ''' <summary>
    ''' Nesto#505: lo que el cliente tiene a su favor en el extracto (GET api/ExtractosCliente/SaldoAFavor).
    ''' Devuelve Nothing si la API falla o es anterior al endpoint: entonces no hay aviso y todo sigue como siempre.
    ''' </summary>
    Function CargarSaldoAFavor(cliente As String) As Task(Of SaldoAFavorCliente)
    ''' <summary>
    ''' NestoAPI#581: la línea de plantilla de un producto que el cliente no ha comprado nunca (la misma búsqueda que
    ''' «buscar en todos los productos», quedándose con el que tiene ese número). Nothing si no está o la API falla.
    ''' </summary>
    Function BuscarLineaProducto(empresa As String, producto As String) As Task(Of LineaPlantillaVenta)
    Function PonerStocks(lineas As ObservableCollection(Of LineaPlantillaVenta), almacen As String, Optional almacenes As List(Of String) = Nothing) As Task(Of ObservableCollection(Of LineaPlantillaVenta))
    ''' <summary>
    ''' Novedad 1215: el stock de UN producto en el almacén indicado (GET api/PlantillaVentas/CargarStocks?almacen=,
    ''' el mismo que la carga de stock de una línea). Para las líneas del pedido cuyo almacén elegido no viene en la
    ''' lista por almacén de PonerStock (no está en los almacenes del usuario). Nothing si falla.
    ''' </summary>
    Function CargarStockProducto(empresa As String, almacen As String, producto As String) As Task(Of StockProductoDTO)
    Function UnirPedidos(empresa As String, numeroPedidoOriginal As Integer, PedidoAmpliacion As PedidoVentaDTO) As Task(Of PedidoVentaDTO)
    Function CargarProductosBonificables(cliente As String, lineas As List(Of LineaPlantillaVenta)) As List(Of LineaPlantillaVenta)
    Function CargarProductosBonificablesIds() As Task(Of HashSet(Of String))
    ''' <summary>
    ''' Nesto#483 / NestoAPI#506: el modo de servicio que el servidor le pondria al pedido que se esta
    ''' montando (POST api/PedidosVenta/ModoServicioSugerido). Devuelve Nothing si la API falla o es
    ''' anterior al endpoint: entonces la plantilla se queda con su defecto de siempre.
    ''' </summary>
    Function ModoServicioSugerido(pedido As PedidoVentaDTO) As Task(Of ModoServicioSugeridoDTO)

    ''' <summary>
    ''' Nesto#493 / NestoAPI#542: el modo de facturación que rige en el pedido que se está montando y los
    ''' que se pueden elegir (POST api/PedidosVenta/ModoFacturacionSugerido; solo depende del cliente, los
    ''' plazos y el periodo, no del stock). Nothing si la API falla: el servidor valida al guardar.
    ''' </summary>
    Function ModoFacturacionSugerido(pedido As PedidoVentaDTO) As Task(Of ModoFacturacionSugeridoDTO)

    ''' <summary>
    ''' NestoAPI#688: la regla única de combinaciones (POST api/PedidosVenta/OpcionesModos): modo de servicio, modo de
    ''' facturación (y si se enseña) y la casilla «Servir lo pendiente en cuanto haya stock», en una sola pregunta. Con
    ''' una API anterior (404) se monta con ModoServicioSugerido y ModoFacturacionSugerido (EsApiAnterior). Nothing si falla.
    ''' </summary>
    Function OpcionesModos(pedido As PedidoVentaDTO) As Task(Of OpcionesModosDTO)

    ''' <summary>
    ''' Nesto#465 / NestoAPI#457: las ofertas que el pedido podria aplicar y no esta aplicando
    ''' (POST api/PedidosVenta/OfertasSugeridas). Lista vacia si la API falla: esto es una ayuda,
    ''' nunca un bloqueo para guardar el pedido.
    ''' </summary>
    Function OfertasSugeridas(pedido As PedidoVentaDTO) As Task(Of List(Of SugerenciaOfertaDTO))

    ''' <summary>
    ''' NestoAPI#466: los grupos de producto que generan Ganavisiones, segun el servidor
    ''' (GET Ganavisiones/GruposBonificables). Lista vacia si no se puede consultar o la API es
    ''' anterior al endpoint: entonces la plantilla sigue con su lista de reserva.
    ''' </summary>
    Function CargarGruposBonificables() As Task(Of List(Of String))
    ''' <summary>
    ''' Obtiene los productos bonificables para un pedido segun los Ganavisiones disponibles.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' Novedades 1744/1746: <paramref name="pedido"/> es el pedido que se está modificando (Nothing al crear); lo que ese
    ''' pedido ya tiene reservado cuenta como disponible para él.
    ''' </summary>
    Function CargarProductosBonificablesParaPedido(empresa As String, baseImponibleBonificable As Decimal, almacen As String, servirJunto As Boolean, cliente As String, Optional incluirBloqueados As Boolean = False, Optional pedido As Integer? = Nothing) As Task(Of ProductosBonificablesResponse)
    Function CalcularFechaEntrega(fecha As DateTime, ruta As String, almacen As String) As Task(Of DateTime)
    Function CargarVendedoresEquipo(jefeEquipo As String) As Task(Of List(Of VendedorDTO))
    ' ValidarServirJunto se eliminó de aquí (NestoAPI#161): ahora lo expone
    ' Nesto.Infrastructure.Services.ServirJunto.IServirJuntoService, compartido por
    ' PlantillaVenta y DetallePedido.
End Interface

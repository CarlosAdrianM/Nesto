Imports System.Collections.ObjectModel
Imports System.ComponentModel.DataAnnotations
Imports System.Net.Http
Imports System.Text
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.Cliente
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class PlantillaVentaService
    Implements IPlantillaVentaService

    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly _clienteApiFactory As IClienteApiFactory

    Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion)
        Me.configuracion = configuracion
        _servicioAutenticacion = servicioAutenticacion
        ' Nesto#369: el factory pone BaseAddress y adjunta el JWT automáticamente (AuthTokenHandler).
        _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
    End Sub

    Public Async Function EnviarCobroTarjeta(correo As String, movil As String, totalPedido As Decimal, pedido As String, empresa As String, cliente As String) As Task(Of ControlesUsuario.Models.RespuestaEnlacePago) Implements IPlantillaVentaService.EnviarCobroTarjeta
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim solicitud = New With {
                .Empresa = empresa?.Trim(),
                .Cliente = cliente?.Trim(),
                .Importe = totalPedido,
                .Descripcion = String.Format("Pago pedido {0} de Nueva Visión", pedido),
                .Correo = correo,
                .Movil = movil,
                .PedidoRelacionado = ControlesUsuario.Models.RespuestaEnlacePago.PedidoRelacionado(pedido)
            }
            ' NestoAPI#849 (01/12/26): PedidoRelacionado = el pedido del enlace, que la API guarda aunque el concepto sea texto libre

            Dim solicitudJson As String = JsonConvert.SerializeObject(solicitud)
            Dim content As New StringContent(solicitudJson, Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync("Pagos", content)

            If Not response.IsSuccessStatusCode Then
                Dim errorMsg = Await response.Content.ReadAsStringAsync()
                Throw New Exception($"Error al crear enlace de pago: {errorMsg}")
            End If

            ' La página de pago y los avisos (NestoAPI#849: PedidoNoGuardado si el pedido no se ha podido asociar; el enlace se crea igual)
            Return ControlesUsuario.Models.RespuestaEnlacePago.Leer(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    Public Async Function CargarClientesVendedor(filtroCliente As String, vendedor As String, todosLosVendedores As Boolean) As Task(Of ICollection(Of ClienteJson)) Implements IPlantillaVentaService.CargarClientesVendedor
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage


            Try
                response = If(todosLosVendedores,
                    Await client.GetAsync("Clientes?empresa=1&filtro=" + filtroCliente),
                    Await client.GetAsync("Clientes?empresa=1&vendedor=" + vendedor + "&filtro=" + filtroCliente))


                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Return JsonConvert.DeserializeObject(Of ObservableCollection(Of ClienteJson))(cadenaJson)
                Else
                    Throw New Exception("Se ha producido un error al cargar los clientes")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            Finally

            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#397: carga el pedido YA en forma de plantilla. La inversión (colapsar ofertas,
    ''' clasificar Ganavisiones) la hace NestoAPI; NestoApp consumirá el mismo endpoint.
    ''' </summary>
    Public Async Function CargarPedidoParaPlantilla(empresa As String, numero As Integer) As Task(Of PedidoParaPlantillaModel) Implements IPlantillaVentaService.CargarPedidoParaPlantilla
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/ParaPlantilla?empresa={empresa}&numero={numero}")
            If response.StatusCode = Net.HttpStatusCode.NotFound Then
                Return Nothing
            End If
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"Se ha producido un error al cargar el pedido {numero} para la plantilla")
            End If
            Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
            Return JsonConvert.DeserializeObject(Of PedidoParaPlantillaModel)(cadenaJson)
        End Using
    End Function

    ''' <summary>
    ''' Nesto#397 (Parte 1): convierte un PedidoVentaDTO SUELTO (dump JSON de ELMAH de un pedido
    ''' que no llegó a crearse) a la forma de plantilla, reutilizando la MISMA inversión del
    ''' servidor. Se manda el JSON tal cual: el pedido no existe en BD y el GET no vale.
    ''' </summary>
    Public Async Function ConvertirPedidoAPlantilla(jsonPedido As String) As Task(Of PedidoParaPlantillaModel) Implements IPlantillaVentaService.ConvertirPedidoAPlantilla
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim contenido As New StringContent(jsonPedido, Text.Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync("PedidosVenta/ParaPlantilla", contenido)
            If Not response.IsSuccessStatusCode Then
                Throw New Exception("No se pudo convertir el pedido pegado a la plantilla")
            End If
            Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
            Return JsonConvert.DeserializeObject(Of PedidoParaPlantillaModel)(cadenaJson)
        End Using
    End Function

    Public Async Function CargarCliente(empresa As String, cliente As String, contacto As String) As Task(Of ClienteCrear) Implements IPlantillaVentaService.CargarCliente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage


            Try

                response = Await client.GetAsync(String.Format("Clientes/GetClienteCrear?empresa={0}&cliente={1}&contacto={2}", empresa, cliente, contacto))

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Return JsonConvert.DeserializeObject(Of ClienteCrear)(cadenaJson)
                Else
                    Throw New Exception("Se ha producido un error al cargar los clientes")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            Finally

            End Try
        End Using
    End Function

    Public Async Function CargarProductosPlantilla(clienteSeleccionado As ClienteJson) As Task(Of ObservableCollection(Of LineaPlantillaVenta)) Implements IPlantillaVentaService.CargarProductosPlantilla
        If IsNothing(clienteSeleccionado) Then
            Return Nothing
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            client.Timeout = client.Timeout.Add(New TimeSpan(0, 5, 0)) 'cinco minutos más
            Dim response As HttpResponseMessage

            response = Await client.GetAsync("PlantillaVentas?empresa=" + clienteSeleccionado.empresa + "&cliente=" + clienteSeleccionado.cliente)

            If response.IsSuccessStatusCode Then
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ObservableCollection(Of LineaPlantillaVenta))(cadenaJson)
            Else
                Dim respuestaError = response.Content.ReadAsStringAsync().Result
                Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)
                ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)
                Throw New Exception("Se ha producido un error al cargar la plantilla" + vbCr + contenido)
            End If
        End Using
    End Function

    Public Async Function PonerStocks(lineas As ObservableCollection(Of LineaPlantillaVenta), almacen As String, Optional almacenes As List(Of String) = Nothing) As Task(Of ObservableCollection(Of LineaPlantillaVenta)) Implements IPlantillaVentaService.PonerStocks
        Dim param As New PonerStockParam With {
            .Lineas = lineas.ToList(),
            .Almacen = almacen,
            .Almacenes = almacenes
        }

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = String.Empty

            Try
                Dim urlConsulta As String = "PlantillaVentas/PonerStock"
                Dim paramJson As String = JsonConvert.SerializeObject(param)
                Dim content As New StringContent(paramJson, Encoding.UTF8, "application/json")
                response = Await client.PostAsync(urlConsulta, content)

                If response.IsSuccessStatusCode Then
                    respuesta = Await response.Content.ReadAsStringAsync()
                    Return JsonConvert.DeserializeObject(Of ObservableCollection(Of LineaPlantillaVenta))(respuesta)
                    'If reclamacion.TramitadoOK Then
                    '   EnlaceReclamarDeuda = reclamacion.Enlace
                    'End If
                Else
                    Return lineas
                End If
            Catch ex As Exception
                Throw New Exception("No se han podido poner los stocks de los productos")
            End Try
        End Using
    End Function

    Public Async Function CargarStockProducto(empresa As String, almacen As String, producto As String) As Task(Of StockProductoDTO) Implements IPlantillaVentaService.CargarStockProducto
        If String.IsNullOrWhiteSpace(almacen) OrElse String.IsNullOrWhiteSpace(producto) Then
            Return Nothing
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim url As String = "PlantillaVentas/CargarStocks?empresa=" & Uri.EscapeDataString(If(empresa, String.Empty).Trim()) &
                    "&almacen=" & Uri.EscapeDataString(almacen.Trim()) & "&productoStock=" & Uri.EscapeDataString(producto.Trim())
                Dim response = Await client.GetAsync(url)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of StockProductoDTO)(cadenaJson)
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    Public Async Function CargarSaldoAFavor(cliente As String) As Task(Of SaldoAFavorCliente) Implements IPlantillaVentaService.CargarSaldoAFavor
        If String.IsNullOrWhiteSpace(cliente) Then
            Return Nothing
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim response = Await client.GetAsync("ExtractosCliente/SaldoAFavor?cliente=" & Uri.EscapeDataString(cliente.Trim())).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Dim saldo = JsonConvert.DeserializeObject(Of SaldoAFavorCliente)(cadenaJson)
                If saldo IsNot Nothing Then
                    saldo.Cliente = cliente.Trim()
                End If
                Return saldo
            Catch ex As Exception
                ' Es un aviso: si no se puede leer, el cobro sigue como siempre
                Return Nothing
            End Try
        End Using
    End Function

    Public Async Function BuscarLineaProducto(empresa As String, producto As String) As Task(Of LineaPlantillaVenta) Implements IPlantillaVentaService.BuscarLineaProducto
        Dim numero As String = producto?.Trim()
        If String.IsNullOrEmpty(numero) OrElse numero.Length < 3 Then
            Return Nothing ' la búsqueda de la API exige 3 caracteres
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim url As String = "PlantillaVentas/BuscarProducto?empresa=" & Uri.EscapeDataString(empresa?.Trim()) & "&filtroProducto=" & Uri.EscapeDataString(numero)
                Dim response = Await client.GetAsync(url).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Dim lineas = JsonConvert.DeserializeObject(Of List(Of LineaPlantillaVenta))(cadenaJson)
                Return lineas?.FirstOrDefault(Function(l) String.Equals(l.producto?.Trim(), numero, StringComparison.OrdinalIgnoreCase))
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#550/#554 y sugerencia 1693: la URL de los pendientes. Sin presupuestos, exactamente la de siempre; con ellos, además
    ''' «&amp;presupuestos=true» (la API los devuelve del más reciente al más antiguo).
    ''' </summary>
    Friend Shared Function UrlPendientes(empresa As String, cliente As String, presupuestos As Boolean) As String
        Dim urlConsulta As String = "PlantillaVentas/PedidosPendientesDetalle?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))
        urlConsulta += "&cliente=" + Uri.EscapeDataString(If(cliente?.Trim(), String.Empty))
        If presupuestos Then
            urlConsulta += "&presupuestos=true"
        End If
        Return urlConsulta
    End Function

    Public Async Function CargarListaPendientes(empresa As String, cliente As String, presupuestos As Boolean) As Task(Of List(Of PedidoPendientePlantilla)) Implements IPlantillaVentaService.CargarListaPendientes
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            Try
                ' Nesto#550/#554: con fecha, líneas, base, entrega, nota de entrega, picking y retenido (antes solo números)
                response = Await client.GetAsync(UrlPendientes(empresa, cliente, presupuestos))

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim pedidosPendientes As List(Of PedidoPendientePlantilla) = JsonConvert.DeserializeObject(Of List(Of PedidoPendientePlantilla))(cadenaJson)
                    ' Sugerencia 1693: solo los del tipo pedido (una API anterior ignora el parámetro y devolvería pedidos)
                    Return PedidoPendientePlantilla.ParaAmpliar(pedidosPendientes, presupuestos)
                Else
                    Throw New Exception("Se ha producido un error al comprobar los pedidos pendientes del cliente")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            End Try
        End Using
    End Function

    Public Async Function CargarEventosProducto(empresa As String, producto As String) As Task(Of List(Of EventoCursoDTO)) Implements IPlantillaVentaService.CargarEventosProducto
        If String.IsNullOrWhiteSpace(producto) Then
            Return New List(Of EventoCursoDTO)
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim url As String = "Eventos/PorProducto?empresa=" & Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) &
                    "&producto=" & Uri.EscapeDataString(producto.Trim())
                Dim response = Await client.GetAsync(url).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Return If(JsonConvert.DeserializeObject(Of List(Of EventoCursoDTO))(cadenaJson), New List(Of EventoCursoDTO))
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    Public Async Function ConsultarAvisoCondicionesCampana(pedido As PedidoVentaDTO) As Task(Of AvisoCondicionesCampanaRespuesta) Implements IPlantillaVentaService.ConsultarAvisoCondicionesCampana
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Return Nothing
                End If
                Return Await AvisoCondicionesCampana.Consultar(client, pedido)
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Public Async Function ConsultarAvisoCampanaSoloEnStock(pedido As PedidoVentaDTO) As Task(Of AvisoCampanaSoloEnStockRespuesta) Implements IPlantillaVentaService.ConsultarAvisoCampanaSoloEnStock
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Return Nothing
                End If
                Return Await AvisoCampanaSoloEnStock.Consultar(client, pedido)
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Public Async Function CrearPedido(pedido As PedidoVentaDTO) As Task(Of RespuestaCrearPedidoPlantilla) Implements IPlantillaVentaService.CrearPedido
        ' TO-DO: llamar al método CrearPedido del servicio de pedidos y eliminar este código duplicado
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")

            Try
                response = Await client.PostAsync("PedidosVenta", content)

                If response.IsSuccessStatusCode Then
                    'Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    'listaProductosOriginal = JsonConvert.DeserializeObject(Of ObservableCollection(Of LineaPlantillaJson))(cadenaJson)
                    Dim pathNumeroPedido = response.Headers.Location.LocalPath
                    ' Nesto#543: el cuerpo es el pedido creado; si la API separó los cursos, trae PedidosAdicionales
                    Dim cuerpo As String = Nothing
                    Try
                        cuerpo = Await response.Content.ReadAsStringAsync()
                    Catch exCuerpo As Exception
                        cuerpo = Nothing
                    End Try
                    Return New RespuestaCrearPedidoPlantilla With {
                        .Numero = pathNumeroPedido.Substring(pathNumeroPedido.LastIndexOf("/") + 1),
                        .PedidosAdicionales = RespuestaCrearPedidoPlantilla.LeerPedidosAdicionales(cuerpo),
                        .AvisosGrabacion = RespuestaCrearPedidoPlantilla.LeerAvisosGrabacion(cuerpo)
                    }
                Else
                    Dim respuestaError = response.Content.ReadAsStringAsync().Result
                    Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)

                    ' Carlos 21/11/24: Detectar si es un error de validación de pedido (PEDIDO_VALIDACION_FALLO)
                    ' para lanzar ValidationException que el ViewModel pueda capturar
                    Dim errorCode As String = Nothing
                    If Not IsNothing(detallesError("error")) Then
                        Dim errorObj As JObject = detallesError("error")
                        errorCode = errorObj("code")?.ToString()
                    End If

                    ' Parsear el mensaje de error usando HttpErrorHelper
                    Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)

                    ' Si es error de validación de pedido, lanzar ValidationException
                    ' para que el ViewModel pueda preguntar "¿Crear sin pasar validación?"
                    If errorCode = "PEDIDO_VALIDACION_FALLO" Then
                        Throw New System.ComponentModel.DataAnnotations.ValidationException(contenido)
                    ElseIf errorCode = ModoServicioNoPermitidoException.CODIGO_ERROR Then
                        ' NestoAPI#518: el modo elegido ya no tiene sentido; la API dice cuál vale.
                        Throw ModoServicioNoPermitidoException.DesdeRespuesta(detallesError, contenido)
                    ElseIf errorCode = FechaEntregaLejanaException.CODIGO_ERROR Then
                        ' NestoAPI#712: alguna línea va a más de 60 días; el ViewModel pregunta y reintenta confirmando.
                        Throw FechaEntregaLejanaException.DesdeRespuesta(detallesError, contenido)
                    ElseIf errorCode = RestoAlContadoException.CODIGO_ERROR Then
                        ' 15/12/26: «Por entregas» con plazos partidos; el ViewModel pregunta si el resto va al contado y repite aceptando.
                        Throw RestoAlContadoException.DesdeRespuesta(detallesError, contenido)
                    Else
                        Throw New Exception(contenido)
                    End If
                End If
            Catch ex As ValidationException
                Throw
            Catch ex As ModoServicioNoPermitidoException
                Throw
            Catch ex As FechaEntregaLejanaException
                Throw ' NestoAPI#712
            Catch ex As RestoAlContadoException
                Throw ' 15/12/26: resto al contado
            Catch ex As Exception
                Throw New Exception(ex.Message)
            End Try
        End Using
    End Function

    ''' <summary>NestoAPI#518: error.details.modoSugerido del rechazo (la lógica vive en Nesto.Models, Nesto#484).</summary>
    Friend Shared Function LeerModoSugerido(detallesError As JObject) As Byte?
        Return ModoServicioNoPermitidoException.LeerModoSugerido(detallesError)
    End Function

    Public Async Function UnirPedidos(empresa As String, numeroPedidoOriginal As Integer, PedidoAmpliacion As PedidoVentaDTO) As Task(Of PedidoVentaDTO) Implements IPlantillaVentaService.UnirPedidos
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            Dim parametro As New ParametroStringIntPedido With {
                .Empresa = empresa,
                .NumeroPedidoOriginal = numeroPedidoOriginal,
                .PedidoAmpliacion = PedidoAmpliacion
            }

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(parametro), Encoding.UTF8, "application/json")

            Try
                response = Await client.PostAsync("PedidosVenta/UnirPedidos", content)

                If response.IsSuccessStatusCode Then
                    Dim respuestaString As String = Await response.Content.ReadAsStringAsync()
                    Dim pedidoRespuesta As PedidoVentaDTO = JsonConvert.DeserializeObject(Of PedidoVentaDTO)(respuestaString)
                    If Not IsNothing(pedidoRespuesta) Then
                        Return pedidoRespuesta
                    Else
                        Throw New Exception("Pedido unido no generado")
                    End If
                Else
                    ' NestoAPI#324 / Nesto#416: detectar PEDIDO_VALIDACION_FALLO igual que al CREAR el
                    ' pedido, para que el ViewModel pueda ofrecer "¿unir de todas formas?". Antes todo
                    ' error salía como Exception genérica y al ampliar nunca se preguntaba.
                    Dim respuestaError = Await response.Content.ReadAsStringAsync()
                    Throw PedidoVentaService.InterpretarRespuestaError(respuestaError)
                End If
            Catch ex As ValidationException
                ' No aplanar: el ViewModel la distingue para preguntar y reintentar
                Throw
            Catch ex As FechaEntregaLejanaException
                Throw ' NestoAPI#712: ídem con la fecha de entrega lejana
            Catch ex As PedidoEnPreparacionException
                Throw ' Caso 931007: el ViewModel pregunta (pedido nuevo o pedir a Almacén) y repite
            Catch ex As Exception
                Throw New Exception(ex.Message)
            Finally

            End Try

        End Using
    End Function

    Public Async Function CalcularFechaEntrega(fecha As Date, ruta As String, almacen As String) As Task(Of Date) Implements IPlantillaVentaService.CalcularFechaEntrega
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Try
                Dim urlConsulta As String = $"PedidosVenta/FechaAjustada?fecha={fecha:yyyy-MM-ddTHH:mm:ss.fffZ}&ruta={ruta}&almacen={almacen}"
                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim fechaAjustada As Date = JsonConvert.DeserializeObject(Of Date)(cadenaJson)
                    Return fechaAjustada
                Else
                    Throw New Exception("Se ha producido un error al calcular la fecha de entrega")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            End Try
        End Using
    End Function

    Public Async Function CargarVendedoresEquipo(jefeEquipo As String) As Task(Of List(Of VendedorDTO)) Implements IPlantillaVentaService.CargarVendedoresEquipo
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Try
                Dim urlConsulta As String = $"Vendedores?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&vendedor={jefeEquipo}"
                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim vendedoresEquipo = JsonConvert.DeserializeObject(Of List(Of VendedorDTO))(cadenaJson)
                    Return vendedoresEquipo
                Else
                    Throw New Exception("Se ha producido un error al cargar los vendedores del equipo")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            End Try
        End Using
    End Function

    Private Function CargarProductosBonificables(cliente As String, lineas As List(Of LineaPlantillaVenta)) As List(Of LineaPlantillaVenta) Implements IPlantillaVentaService.CargarProductosBonificables
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Try
                Dim parametro = (cliente, lineas)
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(parametro), Encoding.UTF8, "application/json")
                Dim urlConsulta As String = "PlantillaVentas/ProductosBonificables"
                response = client.PostAsync(urlConsulta, content).Result

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = response.Content.ReadAsStringAsync().Result
                    Dim productos As List(Of LineaPlantillaVenta) = JsonConvert.DeserializeObject(Of List(Of LineaPlantillaVenta))(cadenaJson)
                    Return productos
                Else
                    Throw New Exception("Se ha producido un error al cargar los productos bonificables")
                End If
            Catch ex As Exception
                Throw New Exception("Se ha producido un error al cargar los productos bonificables", ex)
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Obtiene los IDs de productos que estan en la tabla Ganavisiones (activos).
    ''' Issue #94: Sistema Ganavisiones - FASE 6
    ''' </summary>
    Public Async Function CargarProductosBonificablesIds() As Task(Of HashSet(Of String)) Implements IPlantillaVentaService.CargarProductosBonificablesIds
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim urlConsulta As String = $"Ganavisiones/ProductosIds?empresa={Constantes.Empresas.EMPRESA_DEFECTO}"
                Dim response = Await client.GetAsync(urlConsulta).ConfigureAwait(False)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    Dim productos = JsonConvert.DeserializeObject(Of List(Of String))(cadenaJson)
                    Return New HashSet(Of String)(productos)
                Else
                    Return New HashSet(Of String)()
                End If
            Catch ex As Exception
                Return New HashSet(Of String)()
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#483 / NestoAPI#506: el modo que el servidor le pondria al pedido que se esta montando.
    ''' Nothing si la API falla, tarda o es anterior al endpoint: preseleccionar el modo es una ayuda,
    ''' y sin respuesta la plantilla se queda con su defecto de siempre.
    ''' </summary>
    Public Async Function ModoServicioSugerido(pedido As PedidoVentaDTO) As Task(Of ModoServicioSugeridoDTO) Implements IPlantillaVentaService.ModoServicioSugerido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")
                Dim response = Await client.PostAsync("PedidosVenta/ModoServicioSugerido", content).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Return JsonConvert.DeserializeObject(Of ModoServicioSugeridoDTO)(cadenaJson)
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#493 / NestoAPI#542: POST api/PedidosVenta/ModoFacturacionSugerido. Nothing si la API falla o es
    ''' anterior al endpoint: preseleccionar el modo es una ayuda; el servidor valida al guardar.
    ''' </summary>
    Public Async Function ModoFacturacionSugerido(pedido As PedidoVentaDTO) As Task(Of ModoFacturacionSugeridoDTO) Implements IPlantillaVentaService.ModoFacturacionSugerido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")
                Dim response = Await client.PostAsync("PedidosVenta/ModoFacturacionSugerido", content).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Return JsonConvert.DeserializeObject(Of ModoFacturacionSugeridoDTO)(cadenaJson)
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    ''' <summary>
    ''' NestoAPI#688: POST api/PedidosVenta/OpcionesModos, una sola pregunta en vez de dos. Si la API todavía no lo tiene
    ''' (404), se pregunta como antes a ModoServicioSugerido (solo con líneas) y ModoFacturacionSugerido y se monta la
    ''' misma respuesta sin casilla. Nothing ante cualquier otro fallo: es una ayuda y el servidor valida al guardar.
    ''' </summary>
    Public Async Function OpcionesModos(pedido As PedidoVentaDTO) As Task(Of OpcionesModosDTO) Implements IPlantillaVentaService.OpcionesModos
        Dim apiAnterior As Boolean = False
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")
                Dim response = Await client.PostAsync("PedidosVenta/OpcionesModos", content).ConfigureAwait(False)
                If response.StatusCode = Net.HttpStatusCode.NotFound Then
                    apiAnterior = True
                ElseIf Not response.IsSuccessStatusCode Then
                    Return Nothing
                Else
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    Return JsonConvert.DeserializeObject(Of OpcionesModosDTO)(cadenaJson)
                End If
            Catch ex As Exception
                Return Nothing
            End Try
        End Using
        If Not apiAnterior Then
            Return Nothing
        End If
        Dim tareaServicio As Task(Of ModoServicioSugeridoDTO) = If(pedido?.Lineas IsNot Nothing AndAlso pedido.Lineas.Any(),
            ModoServicioSugerido(pedido), Task.FromResult(Of ModoServicioSugeridoDTO)(Nothing))
        Dim tareaFacturacion As Task(Of ModoFacturacionSugeridoDTO) = ModoFacturacionSugerido(pedido)
        Return OpcionesModosDTO.DesdeApiAnterior(Await tareaServicio.ConfigureAwait(False), Await tareaFacturacion.ConfigureAwait(False))
    End Function

    ''' <summary>
    ''' Nesto#465 / NestoAPI#457: las ofertas que el pedido podria aplicar y no esta aplicando. Lista
    ''' vacia ante cualquier fallo: el pedido se tiene que poder guardar igual.
    ''' </summary>
    Public Async Function OfertasSugeridas(pedido As PedidoVentaDTO) As Task(Of List(Of SugerenciaOfertaDTO)) Implements IPlantillaVentaService.OfertasSugeridas
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")
                Dim response = Await client.PostAsync("PedidosVenta/OfertasSugeridas", content).ConfigureAwait(False)
                If Not response.IsSuccessStatusCode Then
                    Return New List(Of SugerenciaOfertaDTO)()
                End If
                Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                Return If(JsonConvert.DeserializeObject(Of List(Of SugerenciaOfertaDTO))(cadenaJson), New List(Of SugerenciaOfertaDTO)())
            Catch ex As Exception
                Return New List(Of SugerenciaOfertaDTO)()
            End Try
        End Using
    End Function

    Public Async Function CargarGruposBonificables() As Task(Of List(Of String)) Implements IPlantillaVentaService.CargarGruposBonificables
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim response = Await client.GetAsync("Ganavisiones/GruposBonificables").ConfigureAwait(False)
                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    Return If(JsonConvert.DeserializeObject(Of List(Of String))(cadenaJson), New List(Of String)())
                End If
                ' Una API anterior a NestoAPI#466 devuelve 404: reserva.
                Return New List(Of String)()
            Catch ex As Exception
                Return New List(Of String)()
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Obtiene los productos bonificables para un pedido segun los Ganavisiones disponibles.
    ''' Issue #94: Sistema Ganavisiones - FASE 7
    ''' </summary>
    Public Async Function CargarProductosBonificablesParaPedido(empresa As String, baseImponibleBonificable As Decimal, almacen As String, servirJunto As Boolean, cliente As String, Optional incluirBloqueados As Boolean = False, Optional pedido As Integer? = Nothing) As Task(Of ProductosBonificablesResponse) Implements IPlantillaVentaService.CargarProductosBonificablesParaPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                Dim urlConsulta As String = $"Ganavisiones/ProductosBonificables?empresa={empresa}&baseImponibleBonificable={baseImponibleBonificable.ToString(Globalization.CultureInfo.InvariantCulture)}&almacen={almacen}&servirJunto={servirJunto.ToString().ToLower()}&cliente={cliente}&incluirBloqueados={incluirBloqueados.ToString().ToLower()}"
                If pedido.HasValue AndAlso pedido.Value > 0 Then
                    urlConsulta &= $"&pedido={pedido.Value}" ' Novedades 1744/1746: lo que el pedido ya tiene reservado es suyo
                End If
                Dim response = Await client.GetAsync(urlConsulta).ConfigureAwait(False)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
                    Return JsonConvert.DeserializeObject(Of ProductosBonificablesResponse)(cadenaJson)
                Else
                    Return New ProductosBonificablesResponse With {
                        .GanavisionesDisponibles = 0,
                        .BaseImponibleBonificable = baseImponibleBonificable,
                        .Productos = New List(Of ProductoBonificableDTO)()
                    }
                End If
            Catch ex As Exception
                Return New ProductosBonificablesResponse With {
                    .GanavisionesDisponibles = 0,
                    .BaseImponibleBonificable = baseImponibleBonificable,
                    .Productos = New List(Of ProductoBonificableDTO)()
                }
            End Try
        End Using
    End Function

    ' ValidarServirJunto se eliminó de aquí (NestoAPI#161): ahora lo expone
    ' Nesto.Infrastructure.Services.ServirJunto.ServirJuntoService, compartido por
    ' PlantillaVenta y DetallePedido.
End Class

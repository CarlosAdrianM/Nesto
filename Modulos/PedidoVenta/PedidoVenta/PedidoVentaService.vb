Imports System.Collections.ObjectModel
Imports System.ComponentModel.DataAnnotations
Imports System.IO
Imports System.Net.Http
Imports System.Runtime.InteropServices
Imports System.Text
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Models.Rectificativas
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class PedidoVentaService
    Implements IPedidoVentaService

    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly _clienteApiFactory As IClienteApiFactory

    Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion)
        Me.configuracion = configuracion
        _servicioAutenticacion = servicioAutenticacion
        ' Nesto#369: el factory pone BaseAddress y adjunta el JWT automáticamente (AuthTokenHandler),
        ' así el usuario sale en ELMAH sin tener que acordarse de ConfigurarAutorizacion en cada llamada.
        _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
    End Sub

    ''' <summary>
    ''' NestoAPI#453: mismo servicio, pero con el cliente HTTP inyectado. Sin esto no se puede
    ''' probar qué hace el servicio con las respuestas de error del servidor, que es justo donde
    ''' estaba el fallo del PDF de facturas.
    ''' </summary>
    Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion,
                   clienteApiFactory As IClienteApiFactory)
        Me.configuracion = configuracion
        _servicioAutenticacion = servicioAutenticacion
        _clienteApiFactory = clienteApiFactory
    End Sub

    Private Async Function cargarListaPedidos(vendedor As String, verTodosLosVendedores As Boolean, mostrarPresupuestos As Boolean, Optional soloMiCartera As Boolean = False) As Task(Of ObservableCollection(Of ResumenPedido)) Implements IPedidoVentaService.cargarListaPedidos

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""
            Dim vendedorConsulta As String = vendedor

            If verTodosLosVendedores Then
                vendedorConsulta = ""
            End If

            Try
                Dim urlConsulta As String = UrlListaPedidos(vendedorConsulta, mostrarPresupuestos, soloMiCartera)

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se ha podido recuperar la lista de pedidos")
            Finally

            End Try

            Dim listaPedidos As ObservableCollection(Of ResumenPedido) = JsonConvert.DeserializeObject(Of ObservableCollection(Of ResumenPedido))(respuesta)

            Return listaPedidos

        End Using
    End Function

    ''' <summary>
    ''' La URL de la lista de pedidos. Sugerencia 1606: «soloCartera=true» solo si se marca «Solo mi cartera»; sin marcar, la URL de
    ''' siempre (la API no lo nota).
    ''' </summary>
    Friend Shared Function UrlListaPedidos(vendedor As String, mostrarPresupuestos As Boolean, soloMiCartera As Boolean) As String
        Dim urlConsulta As String = "PedidosVenta?vendedor=" + vendedor
        If mostrarPresupuestos Then
            urlConsulta += "&estado=-3"
        End If
        If soloMiCartera Then
            urlConsulta += "&soloCartera=true"
        End If
        Return urlConsulta
    End Function
    Public Function cargarPedido(empresa As String, numero As Integer) As Task(Of PedidoVentaDTO) Implements IPedidoVentaService.cargarPedido
        Return LeerPedidoAsync(empresa, numero, nothingSiNoExiste:=False)
    End Function

    Public Function cargarPedidoSiExiste(empresa As String, numero As Integer) As Task(Of PedidoVentaDTO) Implements IPedidoVentaService.cargarPedidoSiExiste
        Return LeerPedidoAsync(empresa, numero, nothingSiNoExiste:=True)
    End Function

    Private Async Function LeerPedidoAsync(empresa As String, numero As Integer, nothingSiNoExiste As Boolean) As Task(Of PedidoVentaDTO)
        Using client As HttpClient = _clienteApiFactory.Crear()

            Try
                Dim urlConsulta As String = "PedidosVenta"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&numero=" + numero.ToString

                Dim response = Await client.GetAsync(urlConsulta)

                ' Novedad 1674: el pedido recordado puede no estar en esa empresa (se traspasó a la espejo)
                If nothingSiNoExiste AndAlso response.StatusCode = Net.HttpStatusCode.NotFound Then
                    Return Nothing
                End If

                If Not response.IsSuccessStatusCode Then
                    Throw New Exception($"No se ha podido recuperar el pedido {numero}. Código de estado: {response.StatusCode}")
                End If

                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Dim pedido As PedidoVentaDTO = JsonConvert.DeserializeObject(Of PedidoVentaDTO)(respuesta)

                If IsNothing(pedido) Then
                    Throw New Exception($"Error al deserializar el pedido {numero}. La respuesta de la API no contiene datos válidos.")
                End If

                Return pedido

            Catch ex As Exception
                Throw New Exception($"Error al cargar el pedido {numero}: {ex.Message}", ex)
            End Try

        End Using
    End Function
    ''' <summary>
    ''' Sugerencia 1557 (Carlos 02/12/26): GET api/PedidosVenta/Buscar. Con la API de antes no existe la ruta: o da 404/405, o la ruta
    ''' por convención («api/{controller}/{id}») contesta con la lista de pedidos de TODOS (más de 50): las dos cosas son «API vieja».
    ''' </summary>
    Public Async Function BuscarPedidos(empresa As String, texto As String) As Task(Of ResultadoBuscarPedidos) Implements IPedidoVentaService.BuscarPedidos
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = "PedidosVenta/Buscar?empresa=" & Uri.EscapeDataString(If(empresa, String.Empty).Trim()) &
                "&texto=" & Uri.EscapeDataString(If(texto, String.Empty).Trim())
            Dim response As HttpResponseMessage
            Try
                response = Await client.GetAsync(url)
            Catch ex As Exception
                Throw New Exception("No se han podido buscar los pedidos: " & ex.Message, ex)
            End Try
            If response.StatusCode = System.Net.HttpStatusCode.NotFound OrElse response.StatusCode = System.Net.HttpStatusCode.MethodNotAllowed Then
                Return New ResultadoBuscarPedidos With {.ApiSinBusqueda = True}
            End If
            Dim cuerpo As String = If(response.Content Is Nothing, String.Empty, Await response.Content.ReadAsStringAsync())
            If response.StatusCode = System.Net.HttpStatusCode.BadRequest Then
                Return New ResultadoBuscarPedidos With {.Motivo = ExtraerMensajeError(cuerpo)}
            End If
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(If(String.IsNullOrWhiteSpace(cuerpo),
                    $"No se han podido buscar los pedidos (el servidor ha contestado con el error {CInt(response.StatusCode)}).",
                    HttpErrorHelper.ParsearErrorHttp(cuerpo)))
            End If
            Dim pedidos As List(Of ResumenPedido) = If(JsonConvert.DeserializeObject(Of List(Of ResumenPedido))(cuerpo), New List(Of ResumenPedido))
            If pedidos.Count > BusquedaPedidosLista.MAXIMO_RESULTADOS Then
                Return New ResultadoBuscarPedidos With {.ApiSinBusqueda = True}
            End If
            Return New ResultadoBuscarPedidos With {.Pedidos = pedidos}
        End Using
    End Function

    Public Async Function cargarProducto(empresa As String, id As String, cliente As String, contacto As String, cantidad As Short) As Task(Of Producto) Implements IPedidoVentaService.cargarProducto
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            Try
                Dim urlConsulta As String = "Productos"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&id=" + id
                urlConsulta += "&cliente=" + cliente
                urlConsulta += "&contacto=" + contacto
                urlConsulta += "&cantidad=" + cantidad.ToString

                response = Await client.GetAsync(urlConsulta)
            Catch ex As Exception
                Throw New Exception("No se ha podido cargar el producto " + id)
            End Try

            ' Nesto#379: distinguir "no existe" (404) de un error del API. Antes cualquier fallo se
            ' convertía en Nothing y el usuario veía "El producto no existe" aunque fuese un 500.
            If response.StatusCode = System.Net.HttpStatusCode.NotFound Then
                Return Nothing
            End If

            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            ' Nesto#647: un código de barras de varios productos (409 con la lista) no es un error: se pregunta cuál es.
            If response.StatusCode = System.Net.HttpStatusCode.Conflict Then
                Dim candidatos = ControlesUsuario.Services.ElectorProductoCodigoBarras.LeerCandidatos(respuesta)
                If ControlesUsuario.Services.ElectorProductoCodigoBarras.HayQuePreguntar(candidatos) Then
                    Throw New ControlesUsuario.Services.CodigoBarrasDuplicadoException(candidatos)
                End If
            End If
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(respuesta))
            End If

            Dim producto As Producto = JsonConvert.DeserializeObject(Of Producto)(respuesta)

            Return producto

        End Using
    End Function

    Public Async Function modificarPedido(pedido As PedidoVentaDTO) As Task(Of List(Of AvisoPedidoModel)) Implements IPedidoVentaService.modificarPedido
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            ' Nesto#642 (NestoAPI#873, ampliación): la respuesta trae el pedido tal como ha quedado (Nº de orden de las líneas nuevas)
            Dim urlConsulta As String = URL_PEDIDOS_DEVOLVIENDO_PEDIDO
            If pedido.CrearEfectosManualmente AndAlso pedido.Efectos IsNot Nothing Then
                pedido.Efectos.ImporteTotal = pedido.Total
                pedido.Efectos.CuadrarEfectos()
            End If
            pedido.tieneFechasFuturas = Nothing ' Nesto#588: el de antes ya no vale; lo dice la respuesta
            pedido.GuardadoEnServidor = Nothing
            pedido.PedidoBorradoEnServidor = False ' NestoAPI#538: lo dice la respuesta
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")

            Try
                Dim response As HttpResponseMessage = Await client.PutAsync(urlConsulta, content)

                If response.IsSuccessStatusCode Then
                    ' Nesto#420: con avisos el PUT devuelve 200 + RespuestaModificacionPedidoDTO;
                    ' sin avisos, 204 sin cuerpo. Un cuerpo no parseable no rompe el guardado.
                    Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                    If Not String.IsNullOrWhiteSpace(respuesta) Then
                        Try
                            Dim avisos = JsonConvert.DeserializeObject(Of RespuestaModificacionPedidoModel)(respuesta)
                            pedido.PedidoBorradoEnServidor = If(avisos?.PedidoBorrado, False) ' NestoAPI#538
                            pedido.tieneFechasFuturas = avisos?.tieneFechasFuturas ' Nesto#588
                            If Not String.IsNullOrWhiteSpace(avisos?.Version) Then
                                pedido.Version = avisos.Version ' Nesto#642: para seguir guardando sin recargar
                                pedido.UltimaModificacion = avisos.UltimaModificacion ' Carlos 04/12/26: la de esa versión
                            End If
                            pedido.GuardadoEnServidor = PedidoGuardadoValido(avisos?.Pedido, pedido.numero) ' Nesto#642 (ampliación)
                            If avisos?.Avisos IsNot Nothing Then
                                Return avisos.Avisos
                            End If
                        Catch
                            ' Cuerpo inesperado: el pedido YA está guardado, no lo convertimos en error.
                        End Try
                    End If
                    Return New List(Of AvisoPedidoModel)
                Else
                    Dim respuestaError = Await response.Content.ReadAsStringAsync()
                    Throw InterpretarRespuestaError(respuestaError)
                End If

            Catch ex As ValidationException
                Throw
            Catch ex As ModoServicioNoPermitidoException
                Throw ' Nesto#484: el ViewModel lo necesita para preseleccionar el modo que vale
            Catch ex As ModoConPickingException
                Throw ' Nesto#489: el ViewModel ofrece pedirle el cambio a almacén
            Catch ex As FechaEntregaLejanaException
                Throw ' NestoAPI#712: el ViewModel pregunta si la fecha es correcta y reintenta
            Catch ex As InscripcionesEventoAnularException
                Throw ' Nesto#567 (NestoAPI#732): el ViewModel pregunta si anula las inscripciones y reintenta
            Catch ex As PedidoSinLineasException
                Throw ' NestoAPI#538: el ViewModel pregunta si lo borra y reintenta (o enseña el mensaje de la API tal cual)
            Catch ex As ProductosRepetidosException
                Throw ' 11/12/26: el ViewModel pregunta si los añade igualmente y reintenta
            Catch ex As RestoAlContadoException
                Throw ' 15/12/26: el ViewModel pregunta si acepta el resto al contado y reintenta
            Catch ex As CobroSuperaTotalException
                Throw ' 22/12/26: el ViewModel pregunta si guarda aunque sobre lo cobrado y reintenta
            Catch ex As PortesNotaEnvioException
                Throw ' Incidencia 1790: el ViewModel pregunta qué hacer con los portes de la nota y reintenta
            Catch ex As FechaEntregaAgenciaRechazadaException
                Throw ' Nesto#629: el mensaje de la API ya dice que no se ha guardado el pedido
            Catch ex As PedidoYaEnAgenciaException
                Throw ' Nesto#629: el ViewModel ofrece mandar el correo a logística
            Catch ex As PedidoCambiadoException
                Throw ' Nesto#642: el ViewModel enseña quién lo ha cambiado y ofrece recargar
            Catch ex As PedidoEnPreparacionException
                Throw ' Caso 931007: el ViewModel pregunta (pedido nuevo o pedir a Almacén) y repite
            Catch ex As PedidoAjenoException
                Throw ' Permisos de los pedidos (02/12/26): su mensaje de usted tal cual, sin «Error al modificar el pedido:» delante
            Catch ex As Exception
                Throw New Exception("Error al modificar el pedido: " + ex.Message)
            End Try
        End Using
    End Function

    ' Nesto#496 / NestoAPI#519: cambia el cliente del pedido. La API decide si se puede y lo recalcula todo.
    Public Async Function CambiarCliente(empresa As String, numero As Integer, cliente As String, contacto As String, creadoSinPasarValidacion As Boolean) As Task(Of CambiarClientePedidoRespuestaModel) Implements IPedidoVentaService.CambiarCliente
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim peticion = New With {
                .Cliente = cliente?.Trim(),
                .Contacto = contacto?.Trim(),
                .Usuario = configuracion.usuario,
                .CreadoSinPasarValidacion = creadoSinPasarValidacion
            }
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"PedidosVenta/{empresa?.Trim()}/{numero}/CambiarCliente", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se ha podido cambiar el cliente del pedido ({CInt(response.StatusCode)}).")
                End If
                ' PEDIDO_VALIDACION_FALLO llega como ValidationException, igual que al modificar
                Throw InterpretarRespuestaError(body)
            End If
            Return JsonConvert.DeserializeObject(Of CambiarClientePedidoRespuestaModel)(body)
        End Using
    End Function

    ' Nesto#588 (NestoAPI#764): la fecha mínima de la API, con el código postal de entrega (día de reparto de la ruta interna).
    Public Async Function CalcularFechaEntregaAjustada(fecha As Date, ruta As String, almacen As String, codigoPostal As String) As Task(Of Date) Implements IPedidoVentaService.CalcularFechaEntregaAjustada
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = $"PedidosVenta/FechaAjustada?fecha={fecha:yyyy-MM-ddTHH:mm:ss}" &
                "&ruta=" & Uri.EscapeDataString(If(ruta?.Trim(), String.Empty)) &
                "&almacen=" & Uri.EscapeDataString(If(almacen?.Trim(), String.Empty)) &
                "&codigoPostal=" & Uri.EscapeDataString(If(codigoPostal?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            If Not response.IsSuccessStatusCode Then
                Throw New Exception("Se ha producido un error al calcular la fecha de entrega")
            End If
            Return JsonConvert.DeserializeObject(Of Date)(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ' Nesto#562 (NestoAPI#723): la marca solo viene en la ficha (GET Clientes con empresa y cliente; sin contacto, el principal).
    Public Async Function LeerSuPedidoObligatorio(empresa As String, cliente As String) As Task(Of Boolean) Implements IPedidoVentaService.LeerSuPedidoObligatorio
        If String.IsNullOrWhiteSpace(cliente) Then
            Return False
        End If
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                Dim url As String = "Clientes?empresa=" & Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) &
                    "&cliente=" & Uri.EscapeDataString(cliente.Trim()) & "&contacto="
                Dim response As HttpResponseMessage = Await client.GetAsync(url)
                If Not response.IsSuccessStatusCode Then
                    Return False
                End If
                Dim ficha As JObject = JObject.Parse(Await response.Content.ReadAsStringAsync())
                Dim valor As JToken = ficha("suPedidoObligatorio")
                Return valor IsNot Nothing AndAlso valor.Type = JTokenType.Boolean AndAlso valor.Value(Of Boolean)()
            End Using
        Catch ex As Exception
            Return False
        End Try
    End Function

    ' Sugerencia 1554: la ficha para proponer el móvil y el correo del cobro con tarjeta. Cargo 22 si es de factura electrónica, como
    ' hace la plantilla con la misma respuesta; el resto, 14 (lo que importa para elegir es el 22).
    ' Sin empresa, cliente o contacto (en blanco o solo espacios) no se pregunta: GetClienteCrear no tiene ficha que dar (ELMAH 03/12/26,
    ' «No existe el cliente 1/41223/» con el pedido aún sin contacto); sin datos, como cualquier respuesta que no sea 200.
    Public Async Function LeerContactoCobroTarjeta(empresa As String, cliente As String, contacto As String) As Task(Of DatosContactoCobroTarjeta) Implements IPedidoVentaService.LeerContactoCobroTarjeta
        If String.IsNullOrWhiteSpace(empresa) OrElse String.IsNullOrWhiteSpace(cliente) OrElse String.IsNullOrWhiteSpace(contacto) Then
            Return Nothing
        End If
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                Dim url As String = "Clientes/GetClienteCrear?empresa=" & Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) &
                    "&cliente=" & Uri.EscapeDataString(cliente.Trim()) & "&contacto=" & Uri.EscapeDataString(If(contacto?.Trim(), String.Empty))
                Dim response As HttpResponseMessage = Await client.GetAsync(url)
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim ficha As JObject = JObject.Parse(Await response.Content.ReadAsStringAsync())
                Dim telefono As JToken = ficha.GetValue("Telefono", StringComparison.OrdinalIgnoreCase)
                Dim datos As New DatosContactoCobroTarjeta With {
                    .Telefono = If(telefono IsNot Nothing AndAlso telefono.Type = JTokenType.String, telefono.Value(Of String)(), Nothing)
                }
                Dim personas = TryCast(ficha.GetValue("PersonasContacto", StringComparison.OrdinalIgnoreCase), JArray)
                If personas IsNot Nothing Then
                    For Each persona As JObject In personas.OfType(Of JObject)()
                        Dim factura As JToken = persona.GetValue("FacturacionElectronica", StringComparison.OrdinalIgnoreCase)
                        Dim correo As JToken = persona.GetValue("CorreoElectronico", StringComparison.OrdinalIgnoreCase)
                        Dim facturaElectronica As Boolean = factura IsNot Nothing AndAlso factura.Type = JTokenType.Boolean AndAlso factura.Value(Of Boolean)()
                        datos.Personas.Add(New PersonaContactoCorreo(If(facturaElectronica, 22S, 14S),
                            If(correo IsNot Nothing AndAlso correo.Type = JTokenType.String, correo.Value(Of String)(), Nothing)))
                    Next
                End If
                Return datos
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ' Nesto#562 (NestoAPI#723): P.O. en una factura ya emitida. Solo Administración, Dirección e Informática (403 si no).
    Public Async Function PonerSuPedidoFactura(empresa As String, numeroFactura As String, suPedido As String) As Task(Of SuPedidoFacturaModel) Implements IPedidoVentaService.PonerSuPedidoFactura
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = $"Facturas/{Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))}/{Uri.EscapeDataString(If(numeroFactura?.Trim(), String.Empty))}/SuPedido"
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(New With {.SuPedido = suPedido?.Trim()}), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PutAsync(url, content)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If response.StatusCode = Net.HttpStatusCode.NotFound AndAlso String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se encuentra la factura {numeroFactura?.Trim()}.")
                End If
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"El servidor ha contestado {CInt(response.StatusCode)}.")
                End If
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(body))
            End If
            Return If(JsonConvert.DeserializeObject(Of SuPedidoFacturaModel)(body),
                New SuPedidoFacturaModel With {.Empresa = empresa, .Numero = numeroFactura, .SuPedido = suPedido?.Trim()})
        End Using
    End Function

    ' NestoAPI#698: retener el pedido hasta nuevo aviso (o hasta una fecha). La API decide si se puede.
    Public Async Function RetenerPedido(empresa As String, numero As Integer, motivo As String, hastaFecha As Date?) As Task(Of RetencionPedidoDTO) Implements IPedidoVentaService.RetenerPedido
        Dim peticion As New RetenerPedidoRequest With {
            .Motivo = motivo?.Trim(),
            .HastaFecha = hastaFecha,
            .Usuario = configuracion.usuario
        }
        Return Await EnviarRetencion($"PedidosVenta/{empresa?.Trim()}/{numero}/Retener", peticion, numero, "retener")
    End Function

    ' NestoAPI#698: liberar el pedido retenido; vuelve a su modo de servicio anterior.
    Public Async Function LiberarPedido(empresa As String, numero As Integer) As Task(Of RetencionPedidoDTO) Implements IPedidoVentaService.LiberarPedido
        Dim peticion As New LiberarPedidoRequest With {.Usuario = configuracion.usuario}
        Return Await EnviarRetencion($"PedidosVenta/{empresa?.Trim()}/{numero}/Liberar", peticion, numero, "liberar")
    End Function

    Private Async Function EnviarRetencion(url As String, peticion As Object, numero As Integer, accion As String) As Task(Of RetencionPedidoDTO)
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(url, contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If response.StatusCode = System.Net.HttpStatusCode.NotFound Then
                    Throw New Exception($"No se encuentra el pedido {numero}. ¿Está guardado?")
                End If
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se ha podido {accion} el pedido ({CInt(response.StatusCode)}).")
                End If
                Throw InterpretarRespuestaError(body) ' el 400 trae el motivo (ya retenido, sin motivo, nada pendiente...)
            End If
            Return JsonConvert.DeserializeObject(Of RetencionPedidoDTO)(body)
        End Using
    End Function

    ' NestoAPI#858 (punto 4): los pedidos «todo junto» retenidos por una falta que ve el usuario (solo los pendientes).
    Public Async Function LeerRetenidosPorFalta() As Task(Of List(Of RetencionPorFaltaModel)) Implements IPedidoVentaService.LeerRetenidosPorFalta
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response As HttpResponseMessage = Await client.GetAsync("PedidosVenta/RetenidosPorFalta")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se han podido leer los pedidos retenidos por falta ({CInt(response.StatusCode)}).")
                End If
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(body))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of RetencionPorFaltaModel))(body), New List(Of RetencionPorFaltaModel))
        End Using
    End Function

    ' NestoAPI#858 (punto 4): «ServirLoQueHay» o «Esperar». El mensaje de la API (400, 403, 409, 503) se enseña tal cual.
    Public Async Function DecidirRetencionPorFalta(empresa As String, numero As Integer, decision As String) As Task(Of RetencionPorFaltaModel) Implements IPedidoVentaService.DecidirRetencionPorFalta
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim url As String = $"PedidosVenta/{Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))}/{numero}/RetencionPorFalta/Decidir"
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(New With {.Decision = decision}), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(url, contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se ha podido decidir qué hacer con el pedido {numero} ({CInt(response.StatusCode)}).")
                End If
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(body))
            End If
            If String.IsNullOrWhiteSpace(body) Then
                Return Nothing
            End If
            Return JsonConvert.DeserializeObject(Of RetencionPorFaltaModel)(body)
        End Using
    End Function

    ' NestoAPI#698: la retención activa (204 = no está retenido).
    Public Async Function LeerRetencion(empresa As String, numero As Integer) As Task(Of RetencionPedidoDTO) Implements IPedidoVentaService.LeerRetencion
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/{empresa?.Trim()}/{numero}/Retencion")
            If response.StatusCode = System.Net.HttpStatusCode.NoContent Then
                Return Nothing
            End If
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se ha podido leer la retención del pedido ({CInt(response.StatusCode)}).")
                End If
                Throw InterpretarRespuestaError(body)
            End If
            If String.IsNullOrWhiteSpace(body) Then
                Return Nothing
            End If
            Return JsonConvert.DeserializeObject(Of RetencionPedidoDTO)(body)
        End Using
    End Function

    ' Sugerencia 396 de Novedades: los datos para que el cliente pague el pedido prepago por transferencia.
    Public Async Function LeerDatosTransferencia(empresa As String, numero As Integer) As Task(Of DatosTransferenciaPedidoModel) Implements IPedidoVentaService.LeerDatosTransferencia
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/{empresa?.Trim()}/{numero}/DatosTransferencia")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                If response.StatusCode = System.Net.HttpStatusCode.NotFound Then
                    Throw New Exception($"No se encuentra el pedido {numero}. ¿Está guardado?")
                End If
                If String.IsNullOrWhiteSpace(body) Then
                    Throw New Exception($"No se han podido leer los datos de transferencia del pedido ({CInt(response.StatusCode)}).")
                End If
                Throw New Exception(ExtraerMensajeError(body))
            End If
            Return JsonConvert.DeserializeObject(Of DatosTransferenciaPedidoModel)(body)
        End Using
    End Function

    ' Nesto#420: resta la comisión quitada del reembolso de un envío aún no tramitado.
    Public Async Function RestarReembolsoEnvio(numeroEnvio As Integer, importe As Decimal) As Task(Of Decimal) Implements IPedidoVentaService.RestarReembolsoEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim contenido As HttpContent = New StringContent(
                JsonConvert.SerializeObject(New With {.Importe = importe}), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync($"EnviosAgencias/{numeroEnvio}/RestarReembolso", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(ExtraerMensajeError(body))
            End If
            Dim resultado As JObject = JsonConvert.DeserializeObject(Of JObject)(body)
            Return resultado("Reembolso").ToObject(Of Decimal)()
        End Using
    End Function

    ''' <summary>Novedades 1283: la ruta del DELETE del pedido.</summary>
    Public Shared Function RutaBorrarPedido(empresa As String, numero As Integer, anularInscripcionesEventos As Boolean) As String
        Return $"PedidosVenta?empresa={Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))}&numero={numero}" &
            If(anularInscripcionesEventos, "&anularInscripcionesEventos=true", String.Empty)
    End Function

    ''' <summary>
    ''' Novedades 1283: el texto, de usted, de un DELETE que no ha ido bien: 404 = ya no existe; si no, el mensaje de la API tal cual
    ''' (sin JSON crudo) y, sin mensaje, el código.
    ''' </summary>
    Public Shared Function ErrorBorrarPedido(codigoHttp As Integer, cuerpo As String, numero As Integer) As Exception
        If codigoHttp = 404 Then
            Return New Exception($"El pedido {numero} ya no existe: puede que lo haya borrado otra persona.")
        End If
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return New Exception($"No se ha podido borrar el pedido {numero} (el servidor ha contestado con el error {codigoHttp}).")
        End If
        Return InterpretarRespuestaError(cuerpo)
    End Function

    Public Async Function BorrarPedido(empresa As String, numero As Integer, anularInscripcionesEventos As Boolean) As Task Implements IPedidoVentaService.BorrarPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.DeleteAsync(RutaBorrarPedido(empresa, numero, anularInscripcionesEventos))
            If response.IsSuccessStatusCode Then
                Return
            End If
            Dim cuerpo As String = If(response.Content Is Nothing, String.Empty, Await response.Content.ReadAsStringAsync())
            Throw ErrorBorrarPedido(CInt(response.StatusCode), cuerpo, numero)
        End Using
    End Function

    ' Los BadRequest de Web API llegan como {"Message":"..."}: extraer el texto legible.
    Private Shared Function ExtraerMensajeError(body As String) As String
        Try
            Dim json As JObject = JsonConvert.DeserializeObject(Of JObject)(body)
            Dim mensaje = json?("Message")?.ToString()
            If Not String.IsNullOrWhiteSpace(mensaje) Then
                Return mensaje
            End If
        Catch
        End Try
        Return body
    End Function

    ''' <summary>
    ''' Convierte el cuerpo de una respuesta de error del API en la excepción adecuada.
    ''' Detecta el código PEDIDO_VALIDACION_FALLO para lanzar ValidationException (que el
    ''' ViewModel captura para ofrecer "¿Crear sin pasar validación?"); el resto se lanza
    ''' como Exception normal con el mensaje legible.
    ''' </summary>
    Public Shared Function InterpretarRespuestaError(respuestaError As String) As Exception
        ' La respuesta de error puede ser JSON (GlobalExceptionFilter / BadRequest) o
        ' TEXTO PLANO: errorPersonalizado en NestoAPI manda StringContent sin formato JSON
        ' (p.ej. "No se puede modificar un pedido ya facturado"). NO asumir JSON: al
        ' deserializar un texto plano que empieza por 'N', Newtonsoft cree que es un NaN y
        ' lanza "Error parsing NaN value. Path '', line 1, position 1.", enmascarando el
        ' mensaje real (pedido 918386 en albarán).
        Dim errorCode As String = Nothing
        Dim detallesError As JObject = Nothing
        Try
            detallesError = JsonConvert.DeserializeObject(Of JObject)(respuestaError)
            If detallesError IsNot Nothing AndAlso Not IsNothing(detallesError("error")) Then
                Dim errorObj As JObject = detallesError("error")
                errorCode = errorObj("code")?.ToString()
            End If
        Catch
            ' No es un objeto JSON: se tratará como texto plano más abajo.
        End Try

        ' ParsearErrorHttp(String) ya cae a devolver el texto tal cual si no es JSON.
        Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(respuestaError)

        If errorCode = "PEDIDO_VALIDACION_FALLO" Then
            Return New System.ComponentModel.DataAnnotations.ValidationException(contenido)
        ElseIf errorCode = ModoServicioNoPermitidoException.CODIGO_ERROR Then
            ' Nesto#484 / NestoAPI#518: el modo elegido ya no tiene sentido; la API dice cuál vale.
            Return ModoServicioNoPermitidoException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = ModoConPickingException.CODIGO_ERROR Then
            ' Nesto#489 / NestoAPI#533: con picking el modo ya no se cambia; se puede pedir a almacén.
            Return ModoConPickingException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = FechaEntregaLejanaException.CODIGO_ERROR Then
            ' NestoAPI#712: alguna línea va a más de 60 días; se pregunta y se repite confirmando.
            Return FechaEntregaLejanaException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = InscripcionesEventoAnularException.CODIGO_ERROR Then
            ' Nesto#567 (NestoAPI#732): el pedido justifica inscripciones gratuitas por compra; se pregunta y se repite confirmando.
            Return InscripcionesEventoAnularException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PedidoSinLineasException.CODIGO_ERROR OrElse errorCode = PedidoSinLineasException.CODIGO_NO_SE_PUEDE_BORRAR Then
            ' NestoAPI#538: el pedido se queda sin líneas; si se puede borrar se pregunta y se repite con SiQuedaSinLineas = "Borrar".
            Return PedidoSinLineasException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = ProductosRepetidosException.CODIGO_ERROR Then
            ' 11/12/26 (NestoAPI ReglaProductosRepetidos): se añade otra vez un producto que el pedido ya tenía; se pregunta y se repite confirmando.
            Return ProductosRepetidosException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = RestoAlContadoException.CODIGO_ERROR Then
            ' 15/12/26 (NestoAPI ReglaRestoAlContado): «Por entregas» con plazos partidos; se pregunta si el resto va al contado y se repite aceptando.
            Return RestoAlContadoException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = CobroSuperaTotalException.CODIGO_ERROR Then
            ' 22/12/26 (NestoAPI ReglaCobroSuperaTotal): con el cambio sobra parte de lo cobrado; se pregunta y se repite confirmando.
            Return CobroSuperaTotalException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PortesNotaEnvioException.CODIGO_ERROR Then
            ' Incidencia 1790 (NestoAPI ReglaCambioEntregaNota): la nota pasa a enviarse sin llegar al mínimo; se pregunta y se repite con la opción.
            Return PortesNotaEnvioException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = FechaEntregaAgenciaRechazadaException.CODIGO_RECHAZA OrElse errorCode = FechaEntregaAgenciaRechazadaException.CODIGO_NO_RESPONDE Then
            ' Nesto#629 (NestoAPI#722): la agencia rechaza la fecha nueva o no contesta; el pedido no se ha guardado.
            Return FechaEntregaAgenciaRechazadaException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PedidoYaEnAgenciaException.CODIGO_ERROR Then
            ' Nesto#629 (NestoAPI#722): la agencia ya tiene el envío y no admite el cambio; se puede avisar a logística.
            Return PedidoYaEnAgenciaException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PedidoCambiadoException.CODIGO_ERROR Then
            ' Nesto#642 (NestoAPI#873): alguien ha guardado el pedido desde que se abrió; no se ha guardado nada.
            Return PedidoCambiadoException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PedidoEnPreparacionException.CODIGO_ERROR OrElse errorCode = PedidoEnPreparacionException.CODIGO_PICKING_CERRADO Then
            ' Caso 931007: se ha añadido algo a un pedido en preparación; se elige pedido nuevo o pedírselo a Almacén y se repite.
            Return PedidoEnPreparacionException.DesdeRespuesta(detallesError, contenido)
        ElseIf errorCode = PedidoAjenoException.CODIGO_ERROR Then
            ' Permisos de los pedidos (Carlos 02/12/26): 403 al modificar o borrar un pedido ajeno; su mensaje de usted, tal cual.
            Return PedidoAjenoException.DesdeRespuesta(detallesError, contenido)
        Else
            Return New Exception(contenido)
        End If
    End Function

    Private Async Function ObtenerMensajeError(response As HttpResponseMessage) As Task(Of String)
        Dim respuestaError As String = Await response.Content.ReadAsStringAsync()
        Dim contenido As String

        ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
        Try
            Dim detallesError As JObject = JsonConvert.DeserializeObject(Of JObject)(respuestaError)
            contenido = HttpErrorHelper.ParsearErrorHttp(detallesError)
        Catch ex As Exception
            contenido = respuestaError
        End Try

        Return contenido
    End Function

    Public Async Function sacarPickingPedido(empresa As String, numero As Integer, Optional ignorarCierreCliente As Boolean = False) As Task Implements IPedidoVentaService.sacarPickingPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                ' Agregar autenticación
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim urlConsulta As String = "Picking"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&numeroPedido=" + numero.ToString
                If ignorarCierreCliente Then
                    urlConsulta += "&ignorarCierreCliente=true"
                End If

                response = Await client.GetAsync(urlConsulta)

                respuesta = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    LanzarErrorPicking(respuesta)
                End If

            Catch ex As PickingClienteCerradoException
                Throw
            Catch ex As Exception
                Throw New Exception("No se ha podido sacar el picking del pedido " + numero.ToString + vbCr + vbCr + ex.Message)
            Finally

            End Try

        End Using
    End Function
    Public Async Function sacarPickingPedido(cliente As String) As Task Implements IPedidoVentaService.sacarPickingPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                ' Agregar autenticación
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim urlConsulta As String = "Picking"
                urlConsulta += "?cliente=" + cliente

                response = Await client.GetAsync(urlConsulta)

                respuesta = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    LanzarErrorPicking(respuesta)
                End If

            Catch ex As PickingClienteCerradoException
                Throw
            Catch ex As PickingNadaQueSacarException
                Throw
            Catch ex As Exception
                Throw New Exception("No se han podido sacar los picking del cliente " + cliente, ex)
            Finally

            End Try

        End Using
    End Function
    ''' <summary>
    ''' El error de un picking: si el servidor dice que el cliente cierra el día de la entrega
    ''' (PICKING_CLIENTE_CERRADO), una excepción propia con SOLO el mensaje, para que la pantalla pueda preguntar
    ''' si se le asigna igualmente; si en un picking de varios pedidos no sale ninguno (PICKING_NADA_QUE_SACAR),
    ''' otra para enseñarlo como aviso y no como error; si no, la de siempre.
    ''' </summary>
    Friend Shared Sub LanzarErrorPicking(respuesta As String)
        Dim codigo As String = Nothing
        Dim mensaje As String = Nothing
        Try
            Dim detalles As JObject = JsonConvert.DeserializeObject(Of JObject)(respuesta)
            Dim errorObj As JObject = TryCast(detalles?("error"), JObject)
            If errorObj IsNot Nothing Then
                codigo = errorObj("code")?.ToString()
                mensaje = errorObj("message")?.ToString()
            End If
        Catch
            ' No es JSON: se trata como siempre
        End Try
        If mensaje IsNot Nothing AndAlso codigo = PickingClienteCerradoException.CODIGO_ERROR Then
            Throw New PickingClienteCerradoException(mensaje)
        End If
        If mensaje IsNot Nothing AndAlso codigo = PickingNadaQueSacarException.CODIGO_ERROR Then
            Throw New PickingNadaQueSacarException(mensaje)
        End If
        Throw New Exception(HttpErrorHelper.ParsearErrorHttp(respuesta))
    End Sub

    Public Async Function sacarPickingPedido() As Task Implements IPedidoVentaService.sacarPickingPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                ' Agregar autenticación
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim urlConsulta As String = "Picking"

                response = Await client.GetAsync(urlConsulta)

                respuesta = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    LanzarErrorPicking(respuesta)
                End If

            Catch ex As PickingNadaQueSacarException
                Throw
            Catch ex As Exception
                Throw New Exception("No se ha podido sacar el picking de las rutas" + vbCr + vbCr + ex.Message)
            Finally

            End Try

        End Using
    End Function

    ''' <summary>
    ''' Sugerencia 854: picking de primera hora «Solo nuestra ruta». Solo los pedidos con ruta AT o 16 y entrega hasta hoy,
    ''' para que los repartidores salgan a las 9; el picking automático de las 11 saca el resto.
    ''' </summary>
    Public Async Function sacarPickingRutasPropias() As Task Implements IPedidoVentaService.sacarPickingRutasPropias
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim response As HttpResponseMessage = Await client.GetAsync("Picking/RutasPropias")
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    LanzarErrorPicking(respuesta)
                End If
            Catch ex As PickingNadaQueSacarException
                Throw
            Catch ex As Exception
                Throw New Exception("No se ha podido sacar el picking de nuestra ruta (AT y 16)" + vbCr + vbCr + ex.Message)
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Sugerencia 575 (Alfredo): GET api/Picking/SugerenciasRuta con el mismo alcance que el picking que se va a sacar.
    ''' </summary>
    Public Async Function LeerSugerenciasRutaPicking(empresa As String, numeroPedido As Integer, cliente As String) As Task(Of List(Of SugerenciaRutaPicking)) Implements IPedidoVentaService.LeerSugerenciasRutaPicking
        Dim url As String = "Picking/SugerenciasRuta"
        If numeroPedido > 0 Then
            url += $"?empresa={Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))}&numeroPedido={numeroPedido}"
        ElseIf Not String.IsNullOrWhiteSpace(cliente) Then
            url += $"?cliente={Uri.EscapeDataString(cliente.Trim())}"
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of SugerenciaRutaPicking))(cuerpo), New List(Of SugerenciaRutaPicking))
        End Using
    End Function

    ''' <summary>
    ''' Sugerencia 575: POST api/Picking/CambiarRuta con los pedidos marcados. El usuario lo pone la API (el del JWT).
    ''' </summary>
    Public Async Function CambiarRutaPedidos(cambios As IEnumerable(Of SugerenciaRutaPicking)) As Task(Of List(Of ResultadoCambioRutaPicking)) Implements IPedidoVentaService.CambiarRutaPedidos
        Dim peticion = New With {
            .Cambios = If(cambios, Enumerable.Empty(Of SugerenciaRutaPicking)()).Select(Function(c) New With {
                .Empresa = c.Empresa,
                .Pedido = c.Pedido,
                .RutaAnterior = c.RutaActual,
                .RutaNueva = c.RutaNueva
            }).ToList(),
            .Usuario = configuracion.usuario
        }
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync("Picking/CambiarRuta", content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of ResultadoCambioRutaPicking))(cuerpo), New List(Of ResultadoCambioRutaPicking))
        End Using
    End Function

    ' ===== 30/12/26: picking «solo online», por tandas y «Sale hoy (urgente)» =====

    Public Async Function LeerListaDiaPicking() As Task(Of ListaDiaPicking) Implements IPedidoVentaService.LeerListaDiaPicking
        Return JsonConvert.DeserializeObject(Of ListaDiaPicking)(Await PedirPickingAsync("Picking/ListaDia"))
    End Function

    Public Async Function SacarPickingSoloOnline() As Task(Of Integer) Implements IPedidoVentaService.SacarPickingSoloOnline
        Return JArray.Parse(Await PedirPickingAsync("Picking/SoloOnline")).Count
    End Function

    Public Async Function SacarSiguienteTanda() As Task(Of ResultadoSiguienteTanda) Implements IPedidoVentaService.SacarSiguienteTanda
        Return JsonConvert.DeserializeObject(Of ResultadoSiguienteTanda)(Await PedirPickingAsync("Picking/SiguienteTanda"))
    End Function

    Public Async Function PuedeMarcarSaleHoy() As Task(Of Boolean) Implements IPedidoVentaService.PuedeMarcarSaleHoy
        Return JsonConvert.DeserializeObject(Of Boolean)(Await PedirPickingAsync("Picking/SaleHoy/PuedeMarcar"))
    End Function

    Public Async Function MarcarSaleHoy(empresa As String, pedido As Integer) As Task(Of String) Implements IPedidoVentaService.MarcarSaleHoy
        Dim url As String = $"Picking/{Uri.EscapeDataString(If(empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO))}/{pedido}/SaleHoy"
        Return JObject.Parse(Await PedirPickingAsync(url, HttpMethod.Post))("Texto")?.ToString()
    End Function

    Public Async Function LeerAvisoSaleHoy(empresa As String, pedido As Integer) As Task(Of String) Implements IPedidoVentaService.LeerAvisoSaleHoy
        Dim url As String = $"Picking/{Uri.EscapeDataString(If(empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO))}/{pedido}/SaleHoy"
        Return JObject.Parse(Await PedirPickingAsync(url))("Aviso")?.ToString()
    End Function

    ''' <summary>El cuerpo de la respuesta; si no va bien, la excepción de siempre del picking (<see cref="LanzarErrorPicking"/>).</summary>
    Private Async Function PedirPickingAsync(url As String, Optional metodo As HttpMethod = Nothing) As Task(Of String)
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Using peticion As New HttpRequestMessage(If(metodo, HttpMethod.Get), url)
                Dim response As HttpResponseMessage = Await client.SendAsync(peticion)
                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    LanzarErrorPicking(cuerpo)
                End If
                Return cuerpo
            End Using
        End Using
    End Function

    ''' <summary>
    ''' NestoAPI#590: POST api/Picking/{empresa}/{pedido}/QuitarPicking. El 409 con lecturas no es un error: vuelve con
    ''' NecesitaConfirmar para que el usuario decida. Cualquier otro error, excepción con el motivo de la API.
    ''' </summary>
    Public Async Function QuitarPicking(empresa As String, pedido As Integer, confirmado As Boolean) As Task(Of ResultadoQuitarPicking) Implements IPedidoVentaService.QuitarPicking
        Dim url As String = $"Picking/{Uri.EscapeDataString(If(empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO))}/{pedido}/QuitarPicking"
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(New With {.Confirmado = confirmado}), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(url, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            Return InterpretarQuitarPicking(CInt(response.StatusCode), cuerpo)
        End Using
    End Function

    ''' <summary>Novedad 1146: el mismo POST con Lineas (solo esas). El 400 (línea que no vale) es un error con el motivo de la API.</summary>
    Public Async Function QuitarPickingLineas(empresa As String, pedido As Integer, confirmado As Boolean, lineas As List(Of Integer)) As Task(Of ResultadoQuitarPicking) Implements IPedidoVentaService.QuitarPickingLineas
        Dim url As String = $"Picking/{Uri.EscapeDataString(If(empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO))}/{pedido}/QuitarPicking"
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(New With {.Confirmado = confirmado, .Lineas = If(lineas, New List(Of Integer))}), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(url, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            Return InterpretarQuitarPicking(CInt(response.StatusCode), cuerpo)
        End Using
    End Function

    ''' <summary>Novedad 1146: GET api/Picking/{empresa}/{pedido}/LineasConPicking.</summary>
    Public Async Function LeerLineasConPicking(empresa As String, pedido As Integer) As Task(Of List(Of LineaConPicking)) Implements IPedidoVentaService.LeerLineasConPicking
        Dim url As String = $"Picking/{Uri.EscapeDataString(If(empresa?.Trim(), Constantes.Empresas.EMPRESA_DEFECTO))}/{pedido}/LineasConPicking"
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of LineaConPicking))(cuerpo), New List(Of LineaConPicking))
        End Using
    End Function

    ''' <summary>NestoAPI#590: separado para los tests (sin HTTP).</summary>
    Friend Shared Function InterpretarQuitarPicking(codigo As Integer, cuerpo As String) As ResultadoQuitarPicking
        Dim resultado As ResultadoQuitarPicking = Nothing
        Try
            resultado = JsonConvert.DeserializeObject(Of ResultadoQuitarPicking)(If(cuerpo, String.Empty))
        Catch ex As Exception
            resultado = Nothing
        End Try
        If codigo >= 200 AndAlso codigo < 300 Then
            Return If(resultado, New ResultadoQuitarPicking())
        End If
        If codigo = 409 AndAlso resultado IsNot Nothing AndAlso resultado.Lecturas IsNot Nothing AndAlso resultado.Lecturas.Any() Then
            resultado.NecesitaConfirmar = True
            Return resultado
        End If
        If resultado IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(resultado.Message) Then
            Throw New Exception(resultado.Message)
        End If
        Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
    End Function

    Public Async Function CargarEnlacesSeguimiento(empresa As String, numero As Integer) As Task(Of List(Of EnvioAgenciaDTO)) Implements IPedidoVentaService.CargarEnlacesSeguimiento
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                Dim urlConsulta As String = "EnviosAgencias"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&pedido=" + numero.ToString

                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    respuesta = Await response.Content.ReadAsStringAsync()
                Else
                    respuesta = ""
                    Dim objetoRespuesta As JObject
                    objetoRespuesta = JsonConvert.DeserializeObject(respuesta)
                    If Not IsNothing(objetoRespuesta("ExceptionMessage")) Then
                        Dim textoError As String = objetoRespuesta("ExceptionMessage")
                        Throw New Exception(textoError)
                    Else
                        Throw New Exception(respuesta)
                    End If
                End If

            Catch ex As Exception
                Throw New Exception("No se han podido recuperar los seguimientos del pedido " + numero.ToString + vbCr + vbCr + ex.Message)
            Finally

            End Try

            Dim seguimientos As List(Of EnvioAgenciaDTO) = JsonConvert.DeserializeObject(Of List(Of EnvioAgenciaDTO))(respuesta)

            Return seguimientos

        End Using
    End Function

    Public Async Function EnviarCobroTarjeta(correo As String, movil As String, totalPedido As Decimal, pedido As String, empresa As String, cliente As String) As Task(Of ControlesUsuario.Models.RespuestaEnlacePago) Implements IPedidoVentaService.EnviarCobroTarjeta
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

    Public Async Function CargarPedidosPendientes(empresa As String, cliente As String) As Task(Of ObservableCollection(Of Integer)) Implements IPedidoVentaService.CargarPedidosPendientes

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            Try
                Dim urlConsulta As String = "PlantillaVentas/PedidosPendientes?empresa=" + empresa
                urlConsulta += "&clientePendientes=" + cliente
                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    Dim cadenaJson As String = Await response.Content.ReadAsStringAsync()
                    Dim pedidosPendientes As ObservableCollection(Of Integer) = JsonConvert.DeserializeObject(Of ObservableCollection(Of Integer))(cadenaJson)
                    Return New ObservableCollection(Of Integer)(pedidosPendientes.OrderByDescending(Function(p) p))
                Else
                    Throw New Exception("Se ha producido un error al comprobar los pedidos pendientes del cliente")
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            End Try
        End Using
    End Function

    Public Async Function UnirPedidos(empresa As String, numeroPedidoOriginal As Integer, numeroPedidoAmpliacion As Integer, Optional sinPasarValidacion As Boolean = False) As Task(Of PedidoVentaDTO) Implements IPedidoVentaService.UnirPedidos
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            Dim parametro As New ParametroStringIntInt With {
                .Empresa = empresa,
                .NumeroPedidoOriginal = numeroPedidoOriginal,
                .NumeroPedidoAmpliacion = numeroPedidoAmpliacion,
                .SinPasarValidacion = sinPasarValidacion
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
                    ' Nesto#369/254: no asumir JSON; errorPersonalizado manda texto plano y la
                    ' deserializacion ciega lo enmascaraba como "Error parsing NaN value".
                    Dim respuestaError = Await response.Content.ReadAsStringAsync()
                    Throw InterpretarRespuestaError(respuestaError)
                End If
            Catch ex As ValidationException
                ' Nesto#416: el Catch genérico de abajo la aplanaba a Exception y se perdía el tipo,
                ' así que al unir pedidos nunca se ofrecía "¿unir de todas formas?" (sí al crear).
                Throw
            Catch ex As Exception
                Throw New Exception(ex.Message)
            Finally

            End Try

        End Using
    End Function

    Public Async Function CrearAlbaranVenta(empresa As String, numeroPedido As Integer) As Task(Of Integer) Implements IPedidoVentaService.CrearAlbaranVenta
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage

            ' Creo estas variables para que los campos .Empresa y .Usuario se creen con mayúscula
            ' (si dejo empresa, como se llama igual que el campo, lo crea con minúscula
            Dim empresaParametro = empresa
            Dim usuarioParametro = configuracion.usuario
            Dim parametro As New With {
                .Empresa = empresaParametro,
                .Pedido = numeroPedido,
                .Usuario = usuarioParametro
            }

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(parametro), Encoding.UTF8, "application/json")

            Try
                response = Await client.PostAsync("AlbaranesVenta/CrearAlbaran", content)

                If response.IsSuccessStatusCode Then
                    Dim respuestaString As String = Await response.Content.ReadAsStringAsync()
                    Dim pedidoRespuesta As Integer = JsonConvert.DeserializeObject(Of Integer)(respuestaString)
                    If Not IsNothing(pedidoRespuesta) Then
                        Return pedidoRespuesta
                    Else
                        Throw New Exception("Albarán no creado")
                    End If
                Else
                    Dim respuestaError = response.Content.ReadAsStringAsync().Result
                    Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)
                    ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                    Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)
                    Throw New Exception(contenido)
                End If
            Catch ex As Exception
                Throw New Exception(ex.Message)
            Finally

            End Try

        End Using
    End Function

    Public Async Function LeerUltimasVentasProductoCliente(empresa As String, cliente As String, producto As String) As Task(Of List(Of UltimaVentaProductoCliente)) Implements IPedidoVentaService.LeerUltimasVentasProductoCliente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = ReglasUltimasVentasAbono.UrlUltimasVentas(empresa, cliente, producto)
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of UltimaVentaProductoCliente))(cuerpo), New List(Of UltimaVentaProductoCliente))
        End Using
    End Function

    Public Async Function LeerNotasEntregaSinFecha(empresa As String, numeroPedido As Integer) As Task(Of List(Of NotaEntregaSinFecha)) Implements IPedidoVentaService.LeerNotasEntregaSinFecha
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/{empresa?.Trim()}/{numeroPedido}/NotasEntregaSinFecha")
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of NotaEntregaSinFecha))(cuerpo), New List(Of NotaEntregaSinFecha))
        End Using
    End Function

    ''' <summary>Nesto#645: lo que se lee del extracto pendiente para saber si la factura deja algo por cobrar.</summary>
    Friend Class EfectoPendienteDocumento
        Public Property Empresa As String
        Public Property Documento As String
        Public Property ImportePendiente As Decimal
    End Class

    ''' <summary>Nesto#645: la suma de lo pendiente de ese documento en esa empresa.</summary>
    Friend Shared Function SumarPendienteDocumento(efectos As IEnumerable(Of EfectoPendienteDocumento), empresa As String, documento As String) As Decimal
        If efectos Is Nothing OrElse String.IsNullOrWhiteSpace(documento) Then
            Return 0
        End If
        Return efectos.Where(Function(e) e IsNot Nothing AndAlso
                                 String.Equals(e.Documento?.Trim(), documento.Trim(), StringComparison.OrdinalIgnoreCase) AndAlso
                                 (String.IsNullOrWhiteSpace(empresa) OrElse String.Equals(e.Empresa?.Trim(), empresa.Trim(), StringComparison.OrdinalIgnoreCase))).
            Sum(Function(e) e.ImportePendiente)
    End Function

    Public Async Function LeerPendienteDocumento(empresa As String, cliente As String, documento As String) As Task(Of Decimal) Implements IPedidoVentaService.LeerPendienteDocumento
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync($"ExtractosCliente?cliente={Uri.EscapeDataString(If(cliente, String.Empty).Trim())}")
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return SumarPendienteDocumento(JsonConvert.DeserializeObject(Of List(Of EfectoPendienteDocumento))(cuerpo), empresa, documento)
        End Using
    End Function

    ' Nesto#552: GET api/PedidosVenta/PendientesEntregar[/Excel] con los filtros que haya.
    ' Sugerencia 1627: una fila por pedido = …/PendientesEntregar/PorPedido, y en Excel &porPedido=true (sin marcar, las URL de siempre).
    Friend Shared Function UrlPendientesEntregar(empresa As String, almacen As String, producto As String, vendedor As String, Optional excel As Boolean = False,
                                                 Optional porPedido As Boolean = False) As String
        Dim url As String = "PedidosVenta/PendientesEntregar" & If(excel, "/Excel", If(porPedido, "/PorPedido", "")) &
            $"?empresa={Uri.EscapeDataString(If(String.IsNullOrWhiteSpace(empresa), Constantes.Empresas.EMPRESA_DEFECTO, empresa.Trim()))}"
        If Not String.IsNullOrWhiteSpace(almacen) Then url &= $"&almacen={Uri.EscapeDataString(almacen.Trim())}"
        If Not String.IsNullOrWhiteSpace(producto) Then url &= $"&producto={Uri.EscapeDataString(producto.Trim())}"
        If Not String.IsNullOrWhiteSpace(vendedor) Then url &= $"&vendedor={Uri.EscapeDataString(vendedor.Trim())}"
        If excel AndAlso porPedido Then url &= "&porPedido=true"
        Return url
    End Function

    Public Async Function LeerPendientesEntregar(empresa As String, almacen As String, producto As String, vendedor As String) As Task(Of List(Of LineaPendienteEntregar)) Implements IPedidoVentaService.LeerPendientesEntregar
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(UrlPendientesEntregar(empresa, almacen, producto, vendedor))
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of LineaPendienteEntregar))(cuerpo), New List(Of LineaPendienteEntregar))
        End Using
    End Function

    Public Async Function LeerPendientesEntregarPorPedido(empresa As String, almacen As String, producto As String, vendedor As String) As Task(Of List(Of PedidoPendienteEntregar)) Implements IPedidoVentaService.LeerPendientesEntregarPorPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(UrlPendientesEntregar(empresa, almacen, producto, vendedor, porPedido:=True))
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of PedidoPendienteEntregar))(cuerpo), New List(Of PedidoPendienteEntregar))
        End Using
    End Function

    Public Async Function DescargarPendientesEntregarExcel(empresa As String, almacen As String, producto As String, vendedor As String, porPedido As Boolean) As Task(Of Byte()) Implements IPedidoVentaService.DescargarPendientesEntregarExcel
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(UrlPendientesEntregar(empresa, almacen, producto, vendedor, excel:=True, porPedido:=porPedido))
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(Await response.Content.ReadAsStringAsync()))
            End If
            Return Await response.Content.ReadAsByteArrayAsync()
        End Using
    End Function

    Public Async Function LeerEnTransito(empresa As String, almacen As String, productos As IEnumerable(Of String)) As Task(Of List(Of ProductoEnTransito)) Implements IPedidoVentaService.LeerEnTransito
        Dim lista As String = String.Join(",", If(productos, Enumerable.Empty(Of String)()) _
            .Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim()).Distinct())
        If String.IsNullOrEmpty(lista) OrElse String.IsNullOrWhiteSpace(almacen) Then
            Return New List(Of ProductoEnTransito)
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = $"Reposiciones/EnTransito?empresa={Uri.EscapeDataString(If(empresa?.Trim(), ""))}" &
                $"&almacen={Uri.EscapeDataString(almacen.Trim())}&productos={Uri.EscapeDataString(lista)}"
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of List(Of ProductoEnTransito))(cuerpo), New List(Of ProductoEnTransito))
        End Using
    End Function

    Public Async Function PonerFechaEntregaNota(empresa As String, nota As Integer, fechaEntrega As Date) As Task Implements IPedidoVentaService.PonerFechaEntregaNota
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim cuerpoPeticion = New With {.FechaEntrega = fechaEntrega.Date, .Usuario = configuracion.usuario}
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpoPeticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"PedidosVenta/{empresa?.Trim()}/{nota}/FechaEntrega", content)
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(Await response.Content.ReadAsStringAsync()))
            End If
        End Using
    End Function

    Public Async Function EntregarNotaAhora(empresa As String, nota As Integer) As Task Implements IPedidoVentaService.EntregarNotaAhora
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(String.Empty, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"PedidosVenta/{empresa?.Trim()}/{nota}/EntregarAhora", content)
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(Await response.Content.ReadAsStringAsync()))
            End If
        End Using
    End Function

    Public Async Function PagarTodoYServirLoQueFalta(empresa As String, pedido As Integer, entrega As String, ensayo As Boolean,
                                                     noSeLlevaHoy As IEnumerable(Of LineaNoSeLlevaHoyDTO)) As Task(Of ResultadoPagarTodoYServirLoQueFaltaDTO) Implements IPedidoVentaService.PagarTodoYServirLoQueFalta
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(CuerpoPagarTodo(entrega, ensayo, noSeLlevaHoy), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"PedidosVenta/{empresa?.Trim()}/{pedido}/PagarTodoYServirLoQueFalta", content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return JsonConvert.DeserializeObject(Of ResultadoPagarTodoYServirLoQueFaltaDTO)(cuerpo)
        End Using
    End Function

    ''' <summary>Novedad 1711: el cuerpo de «Pagar todo». Sin líneas que no se lleva hoy, el de antes ({Entrega, Ensayo}).</summary>
    Friend Shared Function CuerpoPagarTodo(entrega As String, ensayo As Boolean, noSeLlevaHoy As IEnumerable(Of LineaNoSeLlevaHoyDTO)) As String
        Dim lista As List(Of LineaNoSeLlevaHoyDTO) = If(noSeLlevaHoy, Enumerable.Empty(Of LineaNoSeLlevaHoyDTO)()).Where(Function(l) l IsNot Nothing).ToList()
        If Not lista.Any() Then
            Return JsonConvert.SerializeObject(New With {.Entrega = entrega, .Ensayo = ensayo})
        End If
        Return JsonConvert.SerializeObject(New With {.Entrega = entrega, .Ensayo = ensayo, .NoSeLlevaHoy = lista})
    End Function

    Public Function CrearFacturaVenta(empresa As String, numeroPedido As Integer) As Task(Of CrearFacturaResponseDTO) Implements IPedidoVentaService.CrearFacturaVenta
        Return CrearFacturaVenta(empresa, numeroPedido, Nothing)
    End Function

    ''' <summary>
    ''' Carlos 01/12/26 (Ley 3/2004): con <paramref name="plazoLegalAceptado"/> = False, si la factura supera los 60 días desde la
    ''' entrega la API no factura y contesta 409 PLAZO_LEGAL_SIN_ACEPTAR; con True factura y consta como aceptado; con Nothing no se
    ''' manda (como antes). Si la API no factura, <see cref="ErrorApiFacturacionException"/> con su código y su texto.
    ''' </summary>
    Public Async Function CrearFacturaVenta(empresa As String, numeroPedido As Integer, plazoLegalAceptado As Boolean?) As Task(Of CrearFacturaResponseDTO) Implements IPedidoVentaService.CrearFacturaVenta
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim parametro As Object = CuerpoCrearFactura(empresa, numeroPedido, configuracion?.usuario, plazoLegalAceptado)
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(parametro), Encoding.UTF8, "application/json")

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response As HttpResponseMessage = Await client.PostAsync("Facturas/CrearFactura", content)
            Dim respuestaString As String = If(response.Content Is Nothing, Nothing, Await response.Content.ReadAsStringAsync())
            If Not response.IsSuccessStatusCode Then
                Throw ErrorApiFacturacionException.Desde(response.StatusCode, respuestaString)
            End If
            Dim resultado As CrearFacturaResponseDTO = JsonConvert.DeserializeObject(Of CrearFacturaResponseDTO)(respuestaString)
            If IsNothing(resultado) Then
                Throw New Exception("Factura no creada")
            End If
            Return resultado
        End Using
    End Function

    ''' <summary>El cuerpo de POST api/Facturas/CrearFactura. Sin plazo legal, el de siempre (sin el campo).</summary>
    Friend Shared Function CuerpoCrearFactura(empresa As String, numeroPedido As Integer, usuario As String, plazoLegalAceptado As Boolean?) As Object
        If plazoLegalAceptado.HasValue Then
            Return New With {.Empresa = empresa, .Pedido = numeroPedido, .Usuario = usuario, .PlazoLegalAceptado = plazoLegalAceptado.Value}
        End If
        Return New With {.Empresa = empresa, .Pedido = numeroPedido, .Usuario = usuario}
    End Function

    ''' <summary>
    ''' Carlos 01/12/26: POST api/Facturas/FacturarLoServido (ensayo o de verdad). Si la API dice que no (403, 400, 404, 409),
    ''' <see cref="ErrorApiFacturacionException"/> con su código y su texto tal cual.
    ''' </summary>
    Public Async Function FacturarLoServido(peticion As FacturarLoServidoRequestDTO) As Task(Of FacturarLoServidoDTO) Implements IPedidoVentaService.FacturarLoServido
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync("Facturas/FacturarLoServido", content)
            Dim cuerpo As String = If(response.Content Is Nothing, Nothing, Await response.Content.ReadAsStringAsync())
            If Not response.IsSuccessStatusCode Then
                Throw ErrorApiFacturacionException.Desde(response.StatusCode, cuerpo)
            End If
            Return If(JsonConvert.DeserializeObject(Of FacturarLoServidoDTO)(cuerpo), New FacturarLoServidoDTO())
        End Using
    End Function

    Public Async Function CargarFactura(empresa As String, numeroFactura As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of Byte()) Implements IPedidoVentaService.CargarFactura
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As Byte()

            Try
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim urlConsulta As String = "Facturas"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&numeroFactura=" + numeroFactura
                urlConsulta += "&papelConMembrete=" + papelConMembrete.ToString().ToLower()
                urlConsulta += "&mostrarImagenes=" + mostrarImagenes.ToString().ToLower()


                response = Await client.GetAsync(urlConsulta)

                If Not response.IsSuccessStatusCode Then
                    ' NestoAPI#453: el servidor manda el motivo real en el cuerpo (texto plano en
                    ' los BadRequest de FacturasController, JSON en el resto). Antes esto devolvía
                    ' Nothing y DescargarFactura acababa haciendo New MemoryStream(Nothing), así
                    ' que el usuario veía "Value cannot be null. (Parameter buffer)" en lugar de
                    ' "No cuadran los vencimientos con el total de la factura". Un mensaje que no
                    ' dice nada cuesta más que el propio fallo: nadie sabe por dónde empezar.
                    Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                    Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
                End If

                respuesta = Await response.Content.ReadAsByteArrayAsync()

            Catch ex As HttpRequestException
                Throw New Exception("No se ha podido conectar con el servidor para descargar la factura", ex)
            Catch ex As System.Threading.Tasks.TaskCanceledException
                Throw New Exception("El servidor ha tardado demasiado en generar la factura", ex)
            End Try

            Return respuesta
        End Using
    End Function

    <DllImport("shell32")>
    Private Shared Function SHGetKnownFolderPath(ByRef rfid As Guid, ByVal dwFlags As UInteger, ByVal hToken As IntPtr, ByRef np As IntPtr) As Integer : End Function
    Public Async Function DescargarFactura(empresa As String, numeroFactura As String, cliente As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of String) Implements IPedidoVentaService.DescargarFactura
        Dim np As IntPtr
        Dim unused = SHGetKnownFolderPath(New Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, np)
        Dim path As String = Marshal.PtrToStringUni(np)
        Marshal.FreeCoTaskMem(np)


        Dim factura As Byte() = Await CargarFactura(empresa, numeroFactura, papelConMembrete, mostrarImagenes)
        If factura Is Nothing OrElse factura.Length = 0 Then
            ' NestoAPI#453: red de seguridad. Sin esto, un PDF vacío acababa en
            ' New MemoryStream(Nothing) y el usuario veía "Value cannot be null. (Parameter buffer)"
            Throw New Exception("El servidor no ha devuelto el PDF de la factura " & numeroFactura)
        End If
        Dim ms As New MemoryStream(factura)
        'write to file
        Dim nombreArchivo As String = path + "\Cliente_" + cliente + "_" + numeroFactura.ToString + ".pdf"
        Dim file As New FileStream(nombreArchivo, FileMode.Create, FileAccess.Write)
        ms.WriteTo(file)
        file.Close()
        ms.Close()
        Return nombreArchivo
    End Function

    Public Async Function CargarAlbaran(empresa As String, numeroAlbaran As Integer, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of Byte()) Implements IPedidoVentaService.CargarAlbaran
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As Byte()

            Try
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim urlConsulta As String = "AlbaranesVenta"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&numeroAlbaran=" + numeroAlbaran.ToString
                urlConsulta += "&papelConMembrete=" + papelConMembrete.ToString().ToLower()
                urlConsulta += "&mostrarImagenes=" + mostrarImagenes.ToString().ToLower()


                response = Await client.GetAsync(urlConsulta)

                If response.IsSuccessStatusCode Then
                    respuesta = Await response.Content.ReadAsByteArrayAsync()
                Else
                    Dim errorContent As String = Await response.Content.ReadAsStringAsync()
                    Throw New Exception($"Error del servidor al cargar el albarán {numeroAlbaran}: {response.StatusCode} - {errorContent}")
                End If

            Catch ex As Exception
                Throw New Exception($"No se ha podido cargar el albarán {numeroAlbaran} desde el servidor: {ex.Message}")
            Finally

            End Try

            Return respuesta
        End Using
    End Function

    Public Async Function DescargarAlbaran(empresa As String, numeroAlbaran As Integer, cliente As String, Optional papelConMembrete As Boolean = False, Optional mostrarImagenes As Boolean = False) As Task(Of String) Implements IPedidoVentaService.DescargarAlbaran
        Dim np As IntPtr
        Dim unused = SHGetKnownFolderPath(New Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, np)
        Dim path As String = Marshal.PtrToStringUni(np)
        Marshal.FreeCoTaskMem(np)


        Dim albaran As Byte() = Await CargarAlbaran(empresa, numeroAlbaran, papelConMembrete, mostrarImagenes)
        Dim ms As New MemoryStream(albaran)
        'write to file
        Dim nombreArchivo As String = path + "\Cliente_" + cliente + "_Albaran_" + numeroAlbaran.ToString + ".pdf"
        Dim file As New FileStream(nombreArchivo, FileMode.Create, FileAccess.Write)
        ms.WriteTo(file)
        file.Close()
        ms.Close()
        Return nombreArchivo
    End Function

    ''' <summary>
    ''' Nesto#588: «tieneFechasFuturas» del pedido que devuelve el POST (la regla de la lista, calculada en la API). Nothing si no
    ''' viene (API vieja) o el cuerpo no se entiende: entonces se calcula como antes. Nunca lanza.
    ''' </summary>
    ''' <summary>
    ''' Nesto#642 (NestoAPI#873, ampliación): PUT y POST con «?devolverPedido=true»: la respuesta trae además el pedido tal como ha
    ''' quedado (PUT: «Pedido» de la respuesta; POST: «PedidoGuardado» del cuerpo), con los Nº de orden de las líneas nuevas y su
    ''' versión. Una API vieja ignora el parámetro y contesta lo de siempre.
    ''' </summary>
    Friend Const URL_PEDIDOS_DEVOLVIENDO_PEDIDO As String = "PedidosVenta?devolverPedido=true"

    ''' <summary>El «PedidoGuardado» del cuerpo del POST, o Nothing.</summary>
    Friend Shared Function LeerPedidoGuardado(cuerpo As String) As PedidoVentaDTO
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim valor = TryCast(JToken.Parse(cuerpo), JObject)?("PedidoGuardado")
            If valor Is Nothing OrElse valor.Type <> JTokenType.Object Then
                Return Nothing
            End If
            Return valor.ToObject(Of PedidoVentaDTO)()
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Solo vale si es el mismo pedido, trae versión y todas sus líneas tienen Nº de orden; si no, Nothing (como antes).</summary>
    Friend Shared Function PedidoGuardadoValido(guardado As PedidoVentaDTO, numero As Integer) As PedidoVentaDTO
        If guardado Is Nothing OrElse guardado.numero <> numero OrElse String.IsNullOrWhiteSpace(guardado.Version) OrElse
            guardado.Lineas Is Nothing OrElse guardado.Lineas.Any(Function(l) l Is Nothing OrElse l.id <= 0) Then
            Return Nothing
        End If
        Return guardado
    End Function

    ''' <summary>Nesto#642 (NestoAPI#873): la «Version» del cuerpo del POST (el pedido creado), o Nothing.</summary>
    ''' <summary>Carlos 04/12/26: «UltimaModificacion» del cuerpo del POST (Nothing si no viene o no se entiende).</summary>
    Friend Shared Function LeerUltimaModificacion(cuerpo As String) As Date?
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim valor = TryCast(JToken.Parse(cuerpo), JObject)?("UltimaModificacion")
            If valor Is Nothing OrElse valor.Type <> JTokenType.Date Then
                Return Nothing
            End If
            Return valor.Value(Of Date)()
        Catch
            Return Nothing
        End Try
    End Function

    Friend Shared Function LeerVersion(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim valor = TryCast(JToken.Parse(cuerpo), JObject)?("Version")
            If valor Is Nothing OrElse valor.Type <> JTokenType.String Then
                Return Nothing
            End If
            Return valor.Value(Of String)()
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Nesto#642 (NestoAPI#873): GET api/PedidosVenta/{empresa}/{numero}/Version: la versión de ahora y quién lo tocó el último,
    ''' sin leer el pedido. Nothing si la API no contesta o no la tiene (API vieja): entonces no se avisa de nada.
    ''' </summary>
    Public Async Function LeerVersionPedido(empresa As String, numero As Integer) As Task(Of VersionPedidoModel) Implements IPedidoVentaService.LeerVersionPedido
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Return Nothing
                End If
                Dim response = Await client.GetAsync($"PedidosVenta/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{numero}/Version")
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Return JsonConvert.DeserializeObject(Of VersionPedidoModel)(Await response.Content.ReadAsStringAsync())
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Friend Shared Function LeerTieneFechasFuturas(cuerpo As String) As Boolean?
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim valor = TryCast(JToken.Parse(cuerpo), JObject)?("tieneFechasFuturas")
            If valor Is Nothing OrElse valor.Type <> JTokenType.Boolean Then
                Return Nothing
            End If
            Return valor.Value(Of Boolean)()
        Catch
            Return Nothing
        End Try
    End Function

    Public Async Function ConsultarAvisoCondicionesCampana(pedido As PedidoVentaDTO) As Task(Of AvisoCondicionesCampanaRespuesta) Implements IPedidoVentaService.ConsultarAvisoCondicionesCampana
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

    Public Async Function ConsultarAvisoCampanaSoloEnStock(pedido As PedidoVentaDTO) As Task(Of AvisoCampanaSoloEnStockRespuesta) Implements IPedidoVentaService.ConsultarAvisoCampanaSoloEnStock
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

    ''' <summary>NestoAPI#889: «AvisosGrabacion» del cuerpo del POST, sin importar mayúsculas. Nothing si no hay o no se entiende.</summary>
    Friend Shared Function LeerAvisosGrabacion(cuerpo As String) As JArray
        Try
            Dim raiz = TryCast(JToken.Parse(cuerpo), JObject)
            Return TryCast(raiz?.GetValue("AvisosGrabacion", StringComparison.OrdinalIgnoreCase), JArray)
        Catch
            Return Nothing
        End Try
    End Function

    Public Async Function CrearPedido(pedido As PedidoVentaDTO) As Task(Of Integer) Implements IPedidoVentaService.CrearPedido
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            If pedido.CrearEfectosManualmente AndAlso pedido.Efectos IsNot Nothing Then
                pedido.Efectos.ImporteTotal = pedido.Total
                pedido.Efectos.CuadrarEfectos()
            End If
            pedido.tieneFechasFuturas = Nothing ' Nesto#588: lo dice la respuesta
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(pedido), Encoding.UTF8, "application/json")

            Try
                pedido.GuardadoEnServidor = Nothing
                pedido.AvisosGrabacion = Nothing
                Dim response As HttpResponseMessage = Await client.PostAsync(URL_PEDIDOS_DEVOLVIENDO_PEDIDO, content) ' Nesto#642 (ampliación)

                If response.IsSuccessStatusCode Then
                    Dim cuerpoCreado As String = Await response.Content.ReadAsStringAsync()
                    pedido.tieneFechasFuturas = LeerTieneFechasFuturas(cuerpoCreado) ' Nesto#588
                    pedido.Version = LeerVersion(cuerpoCreado) ' Nesto#642: para poder modificarlo sin recargar
                    pedido.UltimaModificacion = LeerUltimaModificacion(cuerpoCreado) ' Carlos 04/12/26
                    ' El número del pedido viene en el Location header
                    Dim pathNumeroPedido = response.Headers.Location.LocalPath
                    Dim numeroPedidoStr = pathNumeroPedido.Substring(pathNumeroPedido.LastIndexOf("/") + 1)
                    Dim numeroCreado As Integer = Integer.Parse(numeroPedidoStr)
                    pedido.GuardadoEnServidor = PedidoGuardadoValido(LeerPedidoGuardado(cuerpoCreado), numeroCreado) ' Nesto#642 (ampliación)
                    pedido.AvisosGrabacion = LeerAvisosGrabacion(cuerpoCreado) ' NestoAPI#889
                    Return numeroCreado
                Else
                    Dim respuestaError = Await response.Content.ReadAsStringAsync()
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
                        Throw ModoServicioNoPermitidoException.DesdeRespuesta(detallesError, contenido) ' Nesto#484
                    ElseIf errorCode = FechaEntregaLejanaException.CODIGO_ERROR Then
                        Throw FechaEntregaLejanaException.DesdeRespuesta(detallesError, contenido) ' NestoAPI#712
                    ElseIf errorCode = RestoAlContadoException.CODIGO_ERROR Then
                        Throw RestoAlContadoException.DesdeRespuesta(detallesError, contenido) ' 15/12/26: resto al contado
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
                Throw ' 15/12/26: el ViewModel pregunta si acepta el resto al contado y reintenta
            Catch ex As Exception
                Throw New Exception("Error al crear el pedido: " + ex.Message)
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#489 / NestoAPI#533: pide a almacén (por correo, lo manda la API) que cambie el modo de entrega de un
    ''' pedido que ya tiene picking. Devuelve el texto de la API para enseñárselo al usuario; si la API lo rechaza,
    ''' lanza una excepción con su mensaje. Nunca promete que se pueda: lo decide almacén.
    ''' </summary>
    Public Async Function SolicitarCambioModo(empresa As String, pedido As Integer, modoDeseado As Byte, comentario As String) As Task(Of String) Implements IPedidoVentaService.SolicitarCambioModo
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim solicitud = New With {.Empresa = empresa, .Pedido = pedido, .ModoDeseado = modoDeseado, .Comentario = comentario}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(solicitud), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync("PedidosVenta/SolicitudCambioModo", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido pedir el cambio a almacén ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return LeerTextoRespuesta(body)
        End Using
    End Function

    ''' <summary>
    ''' Nesto#629 (NestoAPI#722): POST api/PedidosVenta/{empresa}/{numero}/AvisarLogisticaAplazamiento. Manda el correo a
    ''' logística para que intenten aplazar con la agencia un envío que ya tiene. Devuelve el Mensaje de la API; si falla, lanza
    ''' una excepción con el mensaje de la API.
    ''' </summary>
    Public Async Function AvisarLogisticaAplazamiento(empresa As String, numero As Integer, fecha As Date, envio As Integer?, comentario As String) As Task(Of String) Implements IPedidoVentaService.AvisarLogisticaAplazamiento
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim solicitud = New With {
                .Fecha = fecha.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture),
                .Envio = envio,
                .Usuario = configuracion?.usuario,
                .Comentario = If(String.IsNullOrWhiteSpace(comentario), Nothing, comentario.Trim())
            }
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(solicitud), Encoding.UTF8, "application/json")
            Dim url As String = $"PedidosVenta/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{numero}/AvisarLogisticaAplazamiento"
            Dim response = Await client.PostAsync(url, contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido mandar el correo a logística ({CInt(response.StatusCode)}).", mensaje))
            End If
            Dim texto As String = Nothing
            Try
                texto = JsonConvert.DeserializeObject(Of JObject)(body)?("Mensaje")?.ToString()
            Catch
                ' cuerpo inesperado: el correo ha salido igual
            End Try
            Return If(String.IsNullOrWhiteSpace(texto), "Se ha mandado el correo a logística.", texto)
        End Using
    End Function

    ''' <summary>Ok("texto") de Web API llega como una cadena JSON entre comillas; si no, el cuerpo tal cual.</summary>
    Friend Shared Function LeerTextoRespuesta(body As String) As String
        If String.IsNullOrWhiteSpace(body) Then
            Return "Se lo hemos pedido a almacén."
        End If
        Try
            Dim texto = JsonConvert.DeserializeObject(Of String)(body)
            If Not String.IsNullOrWhiteSpace(texto) Then
                Return texto
            End If
        Catch
        End Try
        Return body
    End Function

    ''' <summary>
    ''' Nesto#484 / NestoAPI#518: lo mismo que pide la plantilla (POST api/PedidosVenta/ModoServicioSugerido).
    ''' Nothing si la API falla o es anterior: es una ayuda y el pedido se tiene que poder guardar igual.
    ''' </summary>
    Public Async Function ModoServicioSugerido(pedido As PedidoVentaDTO) As Task(Of ModoServicioSugeridoDTO) Implements IPedidoVentaService.ModoServicioSugerido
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
    ''' anterior: es una ayuda y el pedido se tiene que poder guardar igual (el servidor valida al guardar).
    ''' </summary>
    Public Async Function ModoFacturacionSugerido(pedido As PedidoVentaDTO) As Task(Of ModoFacturacionSugeridoDTO) Implements IPedidoVentaService.ModoFacturacionSugerido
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
    Public Async Function OpcionesModos(pedido As PedidoVentaDTO) As Task(Of OpcionesModosDTO) Implements IPedidoVentaService.OpcionesModos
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
    ''' NestoAPI#688: la casilla de una nota de entrega no va por el PUT (la API no deja modificar una nota así): tiene
    ''' su endpoint. Marcar = la nota sale en cuanto haya stock de todo; desmarcar = vuelve a esperar a que la pida el
    ''' cliente. Solo sin picking: si no, 400 con el motivo, que se lanza tal cual para enseñarlo.
    ''' </summary>
    Public Async Function CambiarServirPendienteNota(empresa As String, nota As Integer, valor As Boolean, usuario As String) As Task Implements IPedidoVentaService.CambiarServirPendienteNota
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim cuerpo = New With {.Valor = valor, .Usuario = usuario}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync($"PedidosVenta/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{nota}/ServirPendienteAlHaberStock", contenido)
            If Not response.IsSuccessStatusCode Then
                Dim body As String = Await response.Content.ReadAsStringAsync()
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido cambiar «Servir lo pendiente en cuanto haya stock» ({CInt(response.StatusCode)}).", mensaje))
            End If
        End Using
    End Function

    Public Async Function CambiarCabeceraNotaEntrega(empresa As String, pedido As Integer, tipo As String, bultos As Integer, facturaOriginal As String) As Task(Of NotaEntregaCabeceraDTO) Implements IPedidoVentaService.CambiarCabeceraNotaEntrega
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim cuerpo = New With {.Tipo = tipo, .Bultos = bultos, .FacturaOriginal = If(String.IsNullOrWhiteSpace(facturaOriginal), Nothing, facturaOriginal.Trim())}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
            Dim response = Await client.PutAsync($"NotasEntrega/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{pedido}/Cabecera", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido cambiar la nota de entrega ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return If(String.IsNullOrWhiteSpace(body), Nothing, JsonConvert.DeserializeObject(Of NotaEntregaCabeceraDTO)(body))
        End Using
    End Function

    Public Async Function LeerTiposServicioTecnico() As Task(Of List(Of TipoServicioTecnicoDTO)) Implements IPedidoVentaService.LeerTiposServicioTecnico
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response = Await client.GetAsync("RepartoPropio/TiposServicioTecnico")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se han podido leer los tipos de servicio técnico ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return If(String.IsNullOrWhiteSpace(body), New List(Of TipoServicioTecnicoDTO)(), JsonConvert.DeserializeObject(Of List(Of TipoServicioTecnicoDTO))(body))
        End Using
    End Function

    Public Async Function LeerServicioTecnicoNota(empresa As String, pedido As Integer) As Task(Of ServicioTecnicoNotaDTO) Implements IPedidoVentaService.LeerServicioTecnicoNota
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response = Await client.GetAsync($"NotasEntrega/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{pedido}/ServicioTecnico")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido leer el servicio técnico de la nota ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return If(String.IsNullOrWhiteSpace(body), Nothing, JsonConvert.DeserializeObject(Of ServicioTecnicoNotaDTO)(body))
        End Using
    End Function

    Public Async Function CambiarServicioTecnicoNota(empresa As String, pedido As Integer, tipo As String, minutos As Integer?) As Task(Of ServicioTecnicoNotaDTO) Implements IPedidoVentaService.CambiarServicioTecnicoNota
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim nombre As String = If(String.IsNullOrWhiteSpace(tipo), Nothing, tipo.Trim())
            Dim cuerpo = New With {.TipoServicioTecnicoNombre = nombre, .MinutosServicio = If(nombre Is Nothing, CType(Nothing, Integer?), minutos)}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
            Dim response = Await client.PutAsync($"NotasEntrega/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{pedido}/ServicioTecnico", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido guardar el servicio técnico de la nota ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return If(String.IsNullOrWhiteSpace(body), Nothing, JsonConvert.DeserializeObject(Of ServicioTecnicoNotaDTO)(body))
        End Using
    End Function

    Public Async Function CargarDocumentoNotaEntrega(empresa As String, pedido As Integer) As Task(Of Byte()) Implements IPedidoVentaService.CargarDocumentoNotaEntrega
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response = Await client.GetAsync($"NotasEntrega/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{pedido}/Documento")
            If Not response.IsSuccessStatusCode Then
                Dim body As String = Await response.Content.ReadAsStringAsync()
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido obtener el documento de la nota {pedido} ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return Await response.Content.ReadAsByteArrayAsync()
        End Using
    End Function

    Public Async Function DescargarDocumentoNotaEntrega(empresa As String, pedido As Integer, cliente As String) As Task(Of String) Implements IPedidoVentaService.DescargarDocumentoNotaEntrega
        Dim np As IntPtr
        Dim unused = SHGetKnownFolderPath(New Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, np)
        Dim path As String = Marshal.PtrToStringUni(np)
        Marshal.FreeCoTaskMem(np)

        Dim documento As Byte() = Await CargarDocumentoNotaEntrega(empresa, pedido)
        Dim nombreArchivo As String = path + "\Cliente_" + If(cliente, String.Empty).Trim() + "_Nota_" + pedido.ToString() + ".pdf"
        File.WriteAllBytes(nombreArchivo, documento)
        Return nombreArchivo
    End Function

    Public Async Function ImprimirEtiquetasRecogida(empresa As String, pedido As Integer, impresora As String) As Task(Of EtiquetasRecogidaRespuestaDTO) Implements IPedidoVentaService.ImprimirEtiquetasRecogida
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim cuerpo = New With {.Impresora = If(String.IsNullOrWhiteSpace(impresora), Nothing, impresora.Trim())}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync($"NotasEntrega/{Uri.EscapeDataString(If(empresa, String.Empty).Trim())}/{pedido}/EtiquetasRecogida", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se han podido imprimir las etiquetas de recogida ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return If(String.IsNullOrWhiteSpace(body), New EtiquetasRecogidaRespuestaDTO(), JsonConvert.DeserializeObject(Of EtiquetasRecogidaRespuestaDTO)(body))
        End Using
    End Function

    Public Async Function LeerRecogida(codigo As String) As Task(Of RecogidaDTO) Implements IPedidoVentaService.LeerRecogida
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response = Await client.GetAsync($"NotasEntrega/Recogidas/{Uri.EscapeDataString(If(codigo, String.Empty).Trim())}")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido leer la recogida {codigo} ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return JsonConvert.DeserializeObject(Of RecogidaDTO)(body)
        End Using
    End Function

    Public Async Function CrearAbonoRecogida(codigo As String, forzar As Boolean) As Task(Of AbonoRecogidaDTO) Implements IPedidoVentaService.CrearAbonoRecogida
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim cuerpo = New With {.Codigo = If(codigo, String.Empty).Trim(), .Forzar = forzar}
            Dim contenido As HttpContent = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync("NotasEntrega/Recogidas/Abono", contenido)
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim noRecogida As RecogidaNoRecogidaException = LeerNoRecogida(CInt(response.StatusCode), body)
                If noRecogida IsNot Nothing Then
                    Throw noRecogida
                End If
                Dim mensaje As String = If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
                Throw New Exception(If(String.IsNullOrWhiteSpace(mensaje), $"No se ha podido crear el abono de la recogida {codigo} ({CInt(response.StatusCode)}).", mensaje))
            End If
            Return JsonConvert.DeserializeObject(Of AbonoRecogidaDTO)(body)
        End Using
    End Function

    ''' <summary>Nesto#581: el 409 { error: { code: "RECOGIDA_NO_RECOGIDA", message, details: { estado } } } de la API, o Nothing.</summary>
    Friend Shared Function LeerNoRecogida(estado As Integer, body As String) As RecogidaNoRecogidaException
        If estado <> 409 OrElse String.IsNullOrWhiteSpace(body) Then
            Return Nothing
        End If
        Try
            Dim json As JObject = JObject.Parse(body)
            Dim errorApi As JToken = json("error")
            If errorApi Is Nothing OrElse errorApi.Type <> JTokenType.Object OrElse
                Not String.Equals(errorApi.Value(Of String)("code"), RecogidaNoRecogidaException.CODIGO, StringComparison.Ordinal) Then
                Return Nothing
            End If
            Dim detalles As JToken = errorApi("details")
            Dim estadoEnvio As String = If(detalles IsNot Nothing AndAlso detalles.Type = JTokenType.Object, detalles.Value(Of String)("estado"), Nothing)
            Dim mensaje As String = If(errorApi.Value(Of String)("message"), json.Value(Of String)("Message"))
            Return New RecogidaNoRecogidaException(mensaje, estadoEnvio)
        Catch ex As Newtonsoft.Json.JsonReaderException
            Return Nothing
        End Try
    End Function

    Public Async Function CargarParametrosIva(empresa As String, ivaCabecera As String) As Task(Of List(Of ParametrosIvaBase)) Implements IPedidoVentaService.CargarParametrosIva
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                Dim urlConsulta As String = "ParametrosIva"
                urlConsulta += "?empresa=" + empresa
                urlConsulta += "&ivaCabecera=" + ivaCabecera

                response = Await client.GetAsync(urlConsulta)
                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se han podido cargar los parámetros de IVA")
            End Try

            Dim parametrosIva As List(Of ParametrosIvaBase) = JsonConvert.DeserializeObject(Of List(Of ParametrosIvaBase))(respuesta)
            Return parametrosIva
        End Using
    End Function

    ''' <summary>
    ''' Obtiene los documentos de impresión para un pedido ya facturado.
    ''' Genera PDFs con las copias y bandeja apropiadas según el tipo de ruta.
    ''' </summary>
    Public Async Function ObtenerDocumentosImpresion(empresa As String, numeroPedido As Integer, Optional numeroFactura As String = Nothing, Optional numeroAlbaran As Integer? = Nothing) As Task(Of DocumentosImpresionPedidoDTO) Implements IPedidoVentaService.ObtenerDocumentosImpresion
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                ' Construir la URL del endpoint
                ' IMPORTANTE: Usar Trim() porque empresa puede tener espacios en BD (ej: "1  ")
                Dim urlConsulta As String = $"PedidosVenta/{empresa.Trim()}/{numeroPedido}/DocumentosImpresion"

                ' Agregar parámetros opcionales si están presentes
                Dim parametros As New List(Of String)()
                If Not String.IsNullOrEmpty(numeroFactura) Then
                    parametros.Add($"numeroFactura={Uri.EscapeDataString(numeroFactura)}")
                End If
                If numeroAlbaran.HasValue Then
                    parametros.Add($"numeroAlbaran={numeroAlbaran.Value}")
                End If

                If parametros.Count > 0 Then
                    urlConsulta += "?" + String.Join("&", parametros)
                End If

                System.Diagnostics.Debug.WriteLine($"Llamando a API: {urlConsulta}")

                response = Await client.GetAsync(urlConsulta)

                If Not response.IsSuccessStatusCode Then
                    Dim errorContent = Await response.Content.ReadAsStringAsync()
                    System.Diagnostics.Debug.WriteLine($"Error de API: {response.StatusCode} - {errorContent}")
                    Throw New Exception($"Error al obtener documentos de impresión: {response.StatusCode}")
                End If

                respuesta = Await response.Content.ReadAsStringAsync()
                System.Diagnostics.Debug.WriteLine($"Respuesta recibida: {respuesta.Substring(0, Math.Min(200, respuesta.Length))}...")

            Catch ex As HttpRequestException
                Throw New Exception("Error de conexión al obtener documentos de impresión: " + ex.Message)
            Catch ex As Exception
                Throw New Exception("Error al obtener documentos de impresión: " + ex.Message)
            End Try

            Dim documentos As DocumentosImpresionPedidoDTO = JsonConvert.DeserializeObject(Of DocumentosImpresionPedidoDTO)(respuesta)
            System.Diagnostics.Debug.WriteLine($"✓ Documentos deserializados correctamente. Total para imprimir: {documentos.TotalDocumentosParaImprimir}")
            Return documentos
        End Using
    End Function

    ''' <summary>
    ''' Verifica si un pedido debe imprimir documento físico según sus comentarios.
    ''' Detecta frases como "factura física", "factura en papel", "albarán físico".
    ''' </summary>
    Public Async Function DebeImprimirDocumento(comentarios As String) As Task(Of Boolean) Implements IPedidoVentaService.DebeImprimirDocumento
        If String.IsNullOrWhiteSpace(comentarios) Then
            Return False
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                Dim urlConsulta As String = $"PedidosVenta/DebeImprimirDocumento?comentarios={Uri.EscapeDataString(comentarios)}"

                response = Await client.GetAsync(urlConsulta)

                If Not response.IsSuccessStatusCode Then
                    ' Si hay error, por defecto no imprimir
                    Return False
                End If

                respuesta = Await response.Content.ReadAsStringAsync()
                Return Boolean.Parse(respuesta)

            Catch ex As Exception
                ' Si hay error de conexión, por defecto no imprimir
                System.Diagnostics.Debug.WriteLine($"Error al verificar DebeImprimirDocumento: {ex.Message}")
                Return False
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Copia las líneas de una factura a un pedido nuevo o existente.
    ''' Issue #85
    ''' </summary>
    Public Async Function CopiarFactura(request As CopiarFacturaRequestDTO) As Task(Of CopiarFacturaResponseDTO) Implements IPedidoVentaService.CopiarFactura
        Using client As HttpClient = _clienteApiFactory.Crear()

            ' Configurar autorización
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Try
                Dim urlConsulta As String = "PedidosVenta/CopiarFactura"
                Dim jsonContent = JsonConvert.SerializeObject(request)
                Dim content = New StringContent(jsonContent, Encoding.UTF8, "application/json")

                Dim response = Await client.PostAsync(urlConsulta, content)

                If Not response.IsSuccessStatusCode Then
                    Dim respuestaError = Await response.Content.ReadAsStringAsync()
                    ' Nesto#638: los 400 de la selección (albarán o línea que no es, cantidad de más…) se leen sin el JSON
                    Throw New Exception($"Error al copiar factura: {HttpErrorHelper.ParsearErrorHttp(respuestaError)}")
                End If

                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of CopiarFacturaResponseDTO)(respuesta)

            Catch ex As Exception
                Throw New Exception($"Error al copiar factura {request.NumeroFactura}: {ex.Message}", ex)
            End Try
        End Using
    End Function

    ''' <summary>
    ''' NestoAPI#899/#863 (Nesto#638): GET PedidosVenta/CopiarFactura/Lineas. Si la API lo rechaza (404 sin factura, 400…),
    ''' una excepción con su mensaje.
    ''' </summary>
    Public Async Function LeerLineasCopiarFactura(empresa As String, factura As String) As Task(Of Models.Rectificativas.LineasFacturaParaCopiarDTO) Implements IPedidoVentaService.LeerLineasCopiarFactura
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim url As String = $"PedidosVenta/CopiarFactura/Lineas?empresa={Uri.EscapeDataString(If(empresa, String.Empty).Trim())}&factura={Uri.EscapeDataString(If(factura, String.Empty).Trim())}"
            Dim response As HttpResponseMessage = Await client.GetAsync(url)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return JsonConvert.DeserializeObject(Of Models.Rectificativas.LineasFacturaParaCopiarDTO)(cuerpo)
        End Using
    End Function

    ''' <summary>
    ''' Obtiene el cliente y empresa asociados a una factura.
    ''' Busca primero en la empresa especificada, si no encuentra busca en todas.
    ''' Issue #85
    ''' </summary>
    Public Async Function ObtenerClientePorFactura(empresa As String, numeroFactura As String) As Task(Of Models.Rectificativas.ClienteFacturaDTO) Implements IPedidoVentaService.ObtenerClientePorFactura
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorizacion")
            End If

            Try
                Dim urlConsulta As String = $"PedidosVenta/ClientePorFactura?empresa={empresa}&numeroFactura={Uri.EscapeDataString(numeroFactura)}"
                Dim response = Await client.GetAsync(urlConsulta)

                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If

                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of Models.Rectificativas.ClienteFacturaDTO)(respuesta)

            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    Public Async Function CalcularPortes(empresa As String, pedido As Integer) As Task(Of ResultadoPortesDTO) Implements IPedidoVentaService.CalcularPortes
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Try
                Dim urlConsulta As String = $"PedidosVenta/CalcularPortes?empresa={empresa}&pedido={pedido}"
                Dim response = Await client.GetAsync(urlConsulta)

                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If

                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ResultadoPortesDTO)(respuesta)

            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    Public Async Function CalcularPortesPost(input As PedidoPortesInputDTO) As Task(Of ResultadoPortesDTO) Implements IPedidoVentaService.CalcularPortesPost
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Try
                Dim content = New StringContent(JsonConvert.SerializeObject(input), Text.Encoding.UTF8, "application/json")
                Dim response = Await client.PostAsync("PedidosVenta/CalcularPortes", content)

                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If

                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ResultadoPortesDTO)(respuesta)

            Catch ex As Exception
                Return Nothing
            End Try
        End Using
    End Function

    ' NestoAPI#352: grupos de producto para el diálogo del grupo de comisión del inmovilizado.
    Public Async Function LeerGruposProducto() As Task(Of List(Of GrupoProductoDTO)) Implements IPedidoVentaService.LeerGruposProducto
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response = Await client.GetAsync($"PedidosVenta/GruposProducto?empresa={Constantes.Empresas.EMPRESA_DEFECTO}")
            Dim body As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se pudieron cargar los grupos de producto ({CInt(response.StatusCode)}): {body}")
            End If
            Return JsonConvert.DeserializeObject(Of List(Of GrupoProductoDTO))(body)
        End Using
    End Function

    Public Async Function CrearEtiquetaPendiente(empresa As String, pedido As Integer, agencia As Integer, retorno As Short) As Task Implements IPedidoVentaService.CrearEtiquetaPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim request = New With {
                .Empresa = empresa,
                .Pedido = pedido,
                .Agencia = agencia,
                .Retorno = retorno
            }
            Dim content As New StringContent(JsonConvert.SerializeObject(request), Encoding.UTF8, "application/json")
            Dim response = Await client.PostAsync("EnviosAgencias/CrearEtiquetaPendiente", content)

            If Not response.IsSuccessStatusCode Then
                ' Nesto#427: el 409 del servidor viene sin cuerpo; con el mensaje crudo el usuario
                ' no sabía qué hacer.
                If response.StatusCode = Net.HttpStatusCode.Conflict Then
                    Throw New Exception("Ya existe una etiqueta pendiente para este pedido; gestiónala desde la pantalla de Agencias.")
                End If
                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Throw New Exception("No se pudo crear la etiqueta pendiente: " & respuesta)
            End If
        End Using
    End Function

    Public Async Function EliminarEtiquetaPendiente(numeroEnvio As Integer) As Task Implements IPedidoVentaService.EliminarEtiquetaPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response = Await client.DeleteAsync("EnviosAgencias/" & numeroEnvio.ToString)

            If Not response.IsSuccessStatusCode Then
                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Throw New Exception("No se pudo eliminar la etiqueta pendiente: " & respuesta)
            End If
        End Using
    End Function
End Class

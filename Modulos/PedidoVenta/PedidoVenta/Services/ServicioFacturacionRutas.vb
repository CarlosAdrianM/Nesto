Imports System.Net.Http
Imports System.Text
Imports System.Threading.Tasks
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Newtonsoft.Json

Namespace Services
    ''' <summary>
    ''' Servicio para facturación masiva de pedidos por rutas
    ''' </summary>
    Public Class ServicioFacturacionRutas
        Implements IServicioFacturacionRutas

        Private ReadOnly configuracion As IConfiguracion
        Private ReadOnly servicioAutenticacion As IServicioAutenticacion
        Private ReadOnly _clienteApiFactory As IClienteApiFactory

        Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion)
            Me.configuracion = configuracion
            Me.servicioAutenticacion = servicioAutenticacion
            _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
        End Sub

        ''' <summary>Sugerencia 1522: con la factoría inyectada (tests de las llamadas del fin de mes).</summary>
        Friend Sub New(clienteApiFactory As IClienteApiFactory, servicioAutenticacion As IServicioAutenticacion)
            Me.servicioAutenticacion = servicioAutenticacion
            _clienteApiFactory = clienteApiFactory
        End Sub

        ''' <summary>
        ''' Factura pedidos por rutas (propia o agencias)
        ''' </summary>
        Public Function FacturarRutas(request As FacturarRutasRequestDTO) As Task(Of FacturarRutasResponseDTO) Implements IServicioFacturacionRutas.FacturarRutas
            Return PostarFacturacion("FacturacionRutas/Facturar", request, "Error al facturar rutas")
        End Function

        ''' <summary>
        ''' NestoAPI#592: factura un pedido por el mismo camino que la facturación de rutas.
        ''' </summary>
        Public Function FacturarPedido(empresa As String, pedido As Integer) As Task(Of FacturarRutasResponseDTO) Implements IServicioFacturacionRutas.FacturarPedido
            Return FacturarPedido(empresa, pedido, saltarPacking:=False)
        End Function

        ''' <summary>
        ''' Nesto#586 / NestoAPI#765: con saltarPacking, la nota de entrega se procesa aunque no haya pasado por el packing.
        ''' </summary>
        Public Function FacturarPedido(empresa As String, pedido As Integer, saltarPacking As Boolean) As Task(Of FacturarRutasResponseDTO) Implements IServicioFacturacionRutas.FacturarPedido
            Return PostarFacturacion("FacturacionRutas/FacturarPedido", New With {.Empresa = empresa, .Pedido = pedido, .SaltarPacking = saltarPacking}, $"Error al facturar el pedido {pedido}")
        End Function

        Public Function FacturarEtiqueta(empresa As String, pedido As Integer, envio As Integer?, saltarPacking As Boolean) As Task(Of FacturarEtiquetaResponseDTO) Implements IServicioFacturacionRutas.FacturarEtiqueta
            Return PostarFacturacion(Of FacturarEtiquetaResponseDTO)("FacturacionRutas/FacturarEtiqueta",
                New With {.Empresa = empresa, .Pedido = pedido, .Envio = envio, .SaltarPacking = saltarPacking}, $"Error al facturar el pedido {pedido}")
        End Function

        Public Async Function ConfirmarImpresionPapel(impresion As ImpresionDocumentoEnPapelDTO) As Task Implements IServicioFacturacionRutas.ConfirmarImpresionPapel
            Dim unused = Await PostarFacturacion(Of Object)("FacturacionRutas/DocumentosEnPapel/Impresion", impresion,
                $"Error al apuntar la impresión de {impresion?.Documento}")
        End Function

        ' Llamada común de Facturar y FacturarPedido: misma autorización, mismo timeout, misma respuesta.
        Private Function PostarFacturacion(ruta As String, request As Object, textoError As String) As Task(Of FacturarRutasResponseDTO)
            Return PostarFacturacion(Of FacturarRutasResponseDTO)(ruta, request, textoError)
        End Function

        Private Async Function PostarFacturacion(Of T)(ruta As String, request As Object, textoError As String) As Task(Of T)
            Using client As HttpClient = _clienteApiFactory.Crear()
                Try
                    ' Carlos 20/11/24: Aumentar timeout para facturación masiva de rutas (500 segundos)
                    client.Timeout = TimeSpan.FromSeconds(500)

                    ' Configurar autorización con token
                    If Not Await servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                    End If

                    Dim content As HttpContent = New StringContent(
                        JsonConvert.SerializeObject(request),
                        Encoding.UTF8,
                        "application/json")

                    Dim baseUrl As String = configuracion.servidorAPI.TrimEnd("/"c)
                    Dim response As HttpResponseMessage = Await client.PostAsync($"{baseUrl}/{ruta}", content)

                    If response.StatusCode = Net.HttpStatusCode.Unauthorized Then
                        ' Token expirado o inválido, limpiar y notificar
                        servicioAutenticacion.LimpiarToken()
                        Throw New UnauthorizedAccessException("Token de autenticación inválido")
                    End If

                    response.EnsureSuccessStatusCode()

                    Dim responseBody As String = Await response.Content.ReadAsStringAsync()
                    Return If(String.IsNullOrWhiteSpace(responseBody), Nothing, JsonConvert.DeserializeObject(Of T)(responseBody))

                Catch uex As UnauthorizedAccessException
                    Throw ' Re-lanzar excepciones de autorización
                Catch ex As Exception
                    Throw New Exception($"{textoError}: {ex.Message}", ex)
                End Try
            End Using
        End Function

        ''' <summary>
        ''' Genera un preview (simulación) de facturación SIN crear nada en la BD
        ''' </summary>
        Public Async Function PreviewFacturarRutas(request As FacturarRutasRequestDTO) As Task(Of PreviewFacturacionRutasResponseDTO) Implements IServicioFacturacionRutas.PreviewFacturarRutas
            Using client As HttpClient = _clienteApiFactory.Crear()
                Try
                    ' Carlos 20/11/24: Aumentar timeout para preview de facturación masiva (500 segundos)
                    client.Timeout = TimeSpan.FromSeconds(500)

                    ' Configurar autorización con token
                    If Not Await servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                    End If

                    ' Serializar request a JSON
                    Dim content As HttpContent = New StringContent(
                        JsonConvert.SerializeObject(request),
                        Encoding.UTF8,
                        "application/json")

                    ' Construir URL completa asegurando formato correcto
                    Dim baseUrl As String = configuracion.servidorAPI.TrimEnd("/"c)
                    Dim fullUrl As String = $"{baseUrl}/FacturacionRutas/Preview"

                    ' Llamar al endpoint de preview
                    Dim response As HttpResponseMessage = Await client.PostAsync(fullUrl, content)

                    ' Verificar respuesta exitosa
                    If response.StatusCode = Net.HttpStatusCode.Unauthorized Then
                        ' Token expirado o inválido, limpiar y notificar
                        servicioAutenticacion.LimpiarToken()
                        Throw New UnauthorizedAccessException("Token de autenticación inválido")
                    End If

                    response.EnsureSuccessStatusCode()

                    ' Deserializar respuesta
                    Dim responseBody As String = Await response.Content.ReadAsStringAsync()
                    Dim resultado As PreviewFacturacionRutasResponseDTO = JsonConvert.DeserializeObject(Of PreviewFacturacionRutasResponseDTO)(responseBody)

                    Return resultado

                Catch uex As UnauthorizedAccessException
                    Throw ' Re-lanzar excepciones de autorización
                Catch ex As Exception
                    Throw New Exception($"Error al generar preview de facturación: {ex.Message}", ex)
                End Try
            End Using
        End Function

        ''' <summary>
        ''' Obtiene la lista de tipos de ruta disponibles desde la API
        ''' </summary>
        Public Async Function ObtenerTiposRuta() As Task(Of List(Of TipoRutaInfoDTO)) Implements IServicioFacturacionRutas.ObtenerTiposRuta
            Using client As HttpClient = _clienteApiFactory.Crear()
                Try
                    ' Configurar autorización con token
                    If Not Await servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                    End If

                    ' Construir URL completa
                    Dim baseUrl As String = configuracion.servidorAPI.TrimEnd("/"c)
                    Dim fullUrl As String = $"{baseUrl}/FacturacionRutas/TiposRuta"

                    ' Llamar al endpoint
                    Dim response As HttpResponseMessage = Await client.GetAsync(fullUrl)

                    ' Verificar respuesta exitosa
                    If response.StatusCode = Net.HttpStatusCode.Unauthorized Then
                        ' Token expirado o inválido, limpiar y notificar
                        servicioAutenticacion.LimpiarToken()
                        Throw New UnauthorizedAccessException("Token de autenticación inválido")
                    End If

                    response.EnsureSuccessStatusCode()

                    ' Deserializar respuesta
                    Dim responseBody As String = Await response.Content.ReadAsStringAsync()
                    Dim tipos As List(Of TipoRutaInfoDTO) = JsonConvert.DeserializeObject(Of List(Of TipoRutaInfoDTO))(responseBody)

                    Return tipos

                Catch uex As UnauthorizedAccessException
                    Throw ' Re-lanzar excepciones de autorización
                Catch ex As Exception
                    Throw New Exception($"Error al obtener tipos de ruta: {ex.Message}", ex)
                End Try
            End Using
        End Function

        ''' <summary>
        ''' NestoAPI#727: facturar el fin de mes por la API. Los 400 (interruptor apagado, fecha no válida…) y el 403 llegan
        ''' como excepción con el texto de la API tal cual, sin adornos, para enseñárselo al usuario.
        ''' Sugerencia 1522: con GruposConfirmados solo factura esos grupos y si su huella no ha cambiado.
        ''' </summary>
        Public Async Function FacturarFinDeMes(request As FacturarFinDeMesRequestDTO) As Task(Of ResultadoFacturacionFinDeMesDTO) Implements IServicioFacturacionRutas.FacturarFinDeMes
            ' Todos los clientes de fin de mes de una vez: puede tardar bastante más que una ruta.
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Post, RUTA_FIN_DE_MES, request, TimeSpan.FromMinutes(20))
            Return If(JsonConvert.DeserializeObject(Of ResultadoFacturacionFinDeMesDTO)(body), New ResultadoFacturacionFinDeMesDTO())
        End Function

        ''' <summary>Sugerencia 1522: la vista previa del fin de mes de UNA empresa (no escribe nada).</summary>
        Public Async Function PreviaFinDeMes(request As FacturarFinDeMesRequestDTO) As Task(Of PreviaFinDeMesDTO) Implements IServicioFacturacionRutas.PreviaFinDeMes
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Post, RUTA_FIN_DE_MES & "/Previa", request, TimeSpan.FromMinutes(5))
            Return If(JsonConvert.DeserializeObject(Of PreviaFinDeMesDTO)(body), New PreviaFinDeMesDTO())
        End Function

        ''' <summary>Sugerencia 1522: guarda si el cliente junta sus contactos en una factura de fin de mes (o una por contacto).</summary>
        Public Async Function GuardarPreferenciaClienteFinDeMes(empresa As String, cliente As String, juntarContactos As Boolean) As Task(Of PreferenciaClienteFinDeMesDTO) Implements IServicioFacturacionRutas.GuardarPreferenciaClienteFinDeMes
            If String.IsNullOrWhiteSpace(cliente) Then
                Throw New ArgumentException("Falta el cliente.", NameOf(cliente))
            End If
            Dim cuerpo As New ClienteFinDeMesRequestDTO With {
                .Empresa = If(String.IsNullOrWhiteSpace(empresa), Constantes.Empresas.EMPRESA_DEFECTO, empresa.Trim()),
                .JuntarContactos = juntarContactos
            }
            Dim url As String = $"{RUTA_FIN_DE_MES}/Clientes/{Uri.EscapeDataString(cliente.Trim())}"
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Put, url, cuerpo, TimeSpan.FromMinutes(1))
            Return JsonConvert.DeserializeObject(Of PreferenciaClienteFinDeMesDTO)(body)
        End Function

        ''' <summary>Facturación, 01/12/26: cambia (o, con Ensayo, prueba) la forma y los plazos de pago de un grupo de la previa.</summary>
        Public Async Function CambiarPlazosGrupoFinDeMes(request As CambiarPlazosGrupoFinDeMesRequestDTO) As Task(Of CambioPlazosGrupoFinDeMesDTO) Implements IServicioFacturacionRutas.CambiarPlazosGrupoFinDeMes
            If request Is Nothing OrElse String.IsNullOrWhiteSpace(request.Clave) Then
                Throw New ArgumentException("Falta el grupo.", NameOf(request))
            End If
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Put, RUTA_FIN_DE_MES & "/Grupos/Plazos", request, TimeSpan.FromMinutes(2))
            Return If(JsonConvert.DeserializeObject(Of CambioPlazosGrupoFinDeMesDTO)(body), New CambioPlazosGrupoFinDeMesDTO())
        End Function

        ''' <summary>Carlos 01/12/26: retiene el cliente en el fin de mes (PUT …/FinDeMes/Retenciones/{cliente}).</summary>
        Public Async Function RetenerClienteFinDeMes(empresa As String, cliente As String, motivo As String, mes As String) As Task(Of RetenidoFinDeMesDTO) Implements IServicioFacturacionRutas.RetenerClienteFinDeMes
            If String.IsNullOrWhiteSpace(cliente) Then
                Throw New ArgumentException("Falta el cliente.", NameOf(cliente))
            End If
            Dim cuerpo As New RetencionFinDeMesRequestDTO With {
                .Empresa = EmpresaOPorDefecto(empresa),
                .Mes = If(String.IsNullOrWhiteSpace(mes), Nothing, mes.Trim()),
                .Motivo = If(motivo, String.Empty).Trim()
            }
            Dim url As String = $"{RUTA_FIN_DE_MES}/Retenciones/{Uri.EscapeDataString(cliente.Trim())}"
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Put, url, cuerpo, TimeSpan.FromMinutes(1))
            Return If(String.IsNullOrWhiteSpace(body), Nothing, JsonConvert.DeserializeObject(Of RetenidoFinDeMesDTO)(body))
        End Function

        ''' <summary>Carlos 01/12/26: levanta la retención del cliente para ese mes (DELETE …/FinDeMes/Retenciones/{cliente}).</summary>
        Public Async Function LevantarRetencionFinDeMes(empresa As String, cliente As String, mes As Date) As Task(Of String) Implements IServicioFacturacionRutas.LevantarRetencionFinDeMes
            If String.IsNullOrWhiteSpace(cliente) Then
                Throw New ArgumentException("Falta el cliente.", NameOf(cliente))
            End If
            Dim url As String = $"{RUTA_FIN_DE_MES}/Retenciones/{Uri.EscapeDataString(cliente.Trim())}" &
                $"?empresa={Uri.EscapeDataString(EmpresaOPorDefecto(empresa))}&mes={mes.ToString("yyyy-MM", Globalization.CultureInfo.InvariantCulture)}"
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Delete, url, Nothing, TimeSpan.FromMinutes(1))
            Return If(String.IsNullOrWhiteSpace(body), Nothing, HttpErrorHelper.ParsearErrorHttp(body))
        End Function

        ''' <summary>Carlos 01/12/26: los albaranes del mes anterior que siguen sin facturar (solo lectura).</summary>
        Public Async Function AlbaranesMesAnteriorSinFacturar(empresa As String, mes As String) As Task(Of InformeAlbaranesSinFacturarDTO) Implements IServicioFacturacionRutas.AlbaranesMesAnteriorSinFacturar
            Dim parametros As New List(Of String)
            If Not String.IsNullOrWhiteSpace(empresa) Then
                parametros.Add("empresa=" & Uri.EscapeDataString(empresa.Trim()))
            End If
            If Not String.IsNullOrWhiteSpace(mes) Then
                parametros.Add("mes=" & Uri.EscapeDataString(mes.Trim()))
            End If
            Dim url As String = "FacturacionRutas/AlbaranesMesAnteriorSinFacturar" & If(parametros.Any(), "?" & String.Join("&", parametros), String.Empty)
            Dim body As String = Await EnviarFinDeMes(HttpMethod.Get, url, Nothing, TimeSpan.FromMinutes(2))
            Return If(String.IsNullOrWhiteSpace(body), Nothing, JsonConvert.DeserializeObject(Of InformeAlbaranesSinFacturarDTO)(body))
        End Function

        Private Shared Function EmpresaOPorDefecto(empresa As String) As String
            Return If(String.IsNullOrWhiteSpace(empresa), Constantes.Empresas.EMPRESA_DEFECTO, empresa).Trim()
        End Function

        Friend Const RUTA_FIN_DE_MES As String = "FacturacionRutas/FinDeMes"

        ''' <summary>
        ''' Llamada común del fin de mes: por <see cref="IClienteApiFactory"/> (el token lo pone su handler) con la ruta relativa a la
        ''' API. Si la API dice que no, excepción con su texto tal cual (<see cref="MensajeErrorFinDeMes"/>).
        ''' </summary>
        Private Async Function EnviarFinDeMes(metodo As HttpMethod, url As String, cuerpo As Object, tiempoEspera As TimeSpan) As Task(Of String)
            Using client As HttpClient = _clienteApiFactory.Crear()
                client.Timeout = tiempoEspera
                Using request As New HttpRequestMessage(metodo, url)
                    If cuerpo IsNot Nothing Then
                        request.Content = New StringContent(JsonConvert.SerializeObject(cuerpo), Encoding.UTF8, "application/json")
                    End If
                    Dim response As HttpResponseMessage = Await client.SendAsync(request)
                    If response.StatusCode = Net.HttpStatusCode.Unauthorized Then
                        servicioAutenticacion?.LimpiarToken()
                        Throw New UnauthorizedAccessException("Token de autenticación inválido")
                    End If
                    Dim responseBody As String = If(response.Content Is Nothing, Nothing, Await response.Content.ReadAsStringAsync())
                    If Not response.IsSuccessStatusCode Then
                        Throw New ErrorApiFinDeMesException(response.StatusCode, MensajeErrorFinDeMes(response.StatusCode, responseBody))
                    End If
                    Return responseBody
                End Using
            End Using
        End Function

        ''' <summary>NestoAPI#727: el texto que se enseña cuando la API no factura el fin de mes.</summary>
        Public Shared Function MensajeErrorFinDeMes(estado As Net.HttpStatusCode, cuerpo As String) As String
            If String.IsNullOrWhiteSpace(cuerpo) Then
                If estado = Net.HttpStatusCode.Forbidden Then
                    Return "No tiene permiso para facturar el fin de mes: solo pueden hacerlo Administración, Facturación, Dirección e Informática."
                End If
                Return $"La API no ha podido facturar el fin de mes ({CInt(estado)} {estado})."
            End If
            Return HttpErrorHelper.ParsearErrorHttp(cuerpo)
        End Function
    End Class
End Namespace

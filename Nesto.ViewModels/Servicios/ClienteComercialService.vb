Imports System.Net.Http
Imports System.Text
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models
Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.PedidoVenta
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class ClienteComercialService
    Implements IClienteComercialService
    Public ReadOnly Property Configuracion As IConfiguracion
    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly _clienteApiFactory As IClienteApiFactory

    Public Sub New(configuracion As IConfiguracion, servicioAutenticacion As IServicioAutenticacion)
        Me.Configuracion = configuracion
        _servicioAutenticacion = servicioAutenticacion
        _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
    End Sub

    ''' <summary>Para los tests: con la API falsa.</summary>
    Friend Sub New(clienteApiFactory As IClienteApiFactory)
        _clienteApiFactory = clienteApiFactory
    End Sub

    Public Async Function ModificarExtractoCliente(extracto As ExtractoClienteDTO) As Task Implements IClienteComercialService.ModificarExtractoCliente

        If IsNothing(extracto) Then
            Throw New Exception("No se puede actualizar un extracto nulo")
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()

            ' Carlos 21/11/24: Agregar autenticación
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim urlConsulta As String = "ExtractosCliente"
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(extracto), Encoding.UTF8, "application/json")

            ' Nesto#644 (9 y 13): sin .Result (bloqueaba la pantalla), y el motivo de un 403 o un 400 de texto («No hay ningún
            ' cambio que guardar…») llega legible: antes el cuerpo se forzaba a JObject y daba un error de conversión.
            Dim response As HttpResponseMessage = Await client.PutAsync(urlConsulta, content)
            If Not response.IsSuccessStatusCode Then
                Dim respuestaError As String = Await response.Content.ReadAsStringAsync()
                ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(respuestaError))
            End If
        End Using

    End Function

    ''' <summary>
    ''' Nesto#340 (1C.8, último resto EF del VM): empresas para el combo de la cabecera.
    ''' Mismo GET Empresas que usa RemesasService.
    ''' </summary>
    Public Async Function LeerEmpresas() As Task(Of List(Of EmpresaModel)) Implements IClienteComercialService.LeerEmpresas
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response = Await client.GetAsync("Empresas")
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"Error al obtener la lista de empresas: {response.StatusCode}")
            End If

            Dim body As String = Await response.Content.ReadAsStringAsync()
            Return JsonConvert.DeserializeObject(Of List(Of EmpresaModel))(body)
        End Using
    End Function

    ''' <summary>
    ''' Nesto#340 (1C.8, slice 4): ficha completa del cliente desde la API (GET Clientes), con
    ''' VendedoresGrupoProducto y PersonasContacto. Sustituye a DbContext.Clientes en el VM.
    ''' </summary>
    Public Async Function LeerCliente(empresa As String, cliente As String, contacto As String) As Task(Of ClienteJson) Implements IClienteComercialService.LeerCliente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim urlConsulta As String = "Clientes" +
                "?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
                "&cliente=" + Uri.EscapeDataString(If(cliente?.Trim(), String.Empty)) +
                "&contacto=" + Uri.EscapeDataString(If(contacto?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)
            If response.IsSuccessStatusCode Then
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ClienteJson)(respuesta)
            Else
                Return Nothing
            End If
        End Using
    End Function

    ''' <summary>
    ''' Nesto#340 (1C.8, slice 5): CCCs del cliente/contacto desde la API. Los setters de
    ''' CCCModel marcan EsModificado al deserializar, así que se resetea antes de devolver.
    ''' </summary>
    Public Async Function LeerCCCs(empresa As String, cliente As String, contacto As String) As Task(Of List(Of CCCModel)) Implements IClienteComercialService.LeerCCCs
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim urlConsulta As String = "Clientes/CCCs" +
                "?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
                "&cliente=" + Uri.EscapeDataString(If(cliente?.Trim(), String.Empty)) +
                "&contacto=" + Uri.EscapeDataString(If(contacto?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)
            If Not response.IsSuccessStatusCode Then
                Return New List(Of CCCModel)
            End If
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            Dim cccs As List(Of CCCModel) = JsonConvert.DeserializeObject(Of List(Of CCCModel))(respuesta)
            If IsNothing(cccs) Then
                Return New List(Of CCCModel)
            End If
            For Each ccc In cccs
                ccc.EsModificado = False
            Next
            Return cccs
        End Using
    End Function

    Public Async Function LeerEstadosCCC(empresa As String) As Task(Of List(Of EstadoCCCModel)) Implements IClienteComercialService.LeerEstadosCCC
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim urlConsulta As String = "Clientes/EstadosCCC?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)
            If Not response.IsSuccessStatusCode Then
                Return New List(Of EstadoCCCModel)
            End If
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            Return If(JsonConvert.DeserializeObject(Of List(Of EstadoCCCModel))(respuesta), New List(Of EstadoCCCModel))
        End Using
    End Function

    Public Async Function LeerVendedoresEquipo(empresa As String, vendedor As String) As Task(Of List(Of VendedorDTO)) Implements IClienteComercialService.LeerVendedoresEquipo
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim urlConsulta As String = "Vendedores?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
                "&vendedor=" + Uri.EscapeDataString(If(vendedor?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)
            If Not response.IsSuccessStatusCode Then
                ' Sin equipo resoluble el combo se queda sin filtrar: el servidor sigue mandando.
                Return New List(Of VendedorDTO)
            End If
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            Return If(JsonConvert.DeserializeObject(Of List(Of VendedorDTO))(respuesta), New List(Of VendedorDTO))
        End Using
    End Function

    Public Async Function GuardarCCCs(peticion As GuardarCCCsRequest) As Task(Of GuardarCCCsRespuesta) Implements IClienteComercialService.GuardarCCCs
        If IsNothing(peticion) Then
            Throw New Exception("No se puede guardar una petición de CCCs nula")
        End If
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PutAsync("Clientes/CCCs", content)
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuesta)
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(detallesError))
            End If
            Return JsonConvert.DeserializeObject(Of GuardarCCCsRespuesta)(respuesta)
        End Using
    End Function

    Public Async Function LeerCorreoFacturas(empresa As String, numeroFactura As String) As Task(Of String) Implements IClienteComercialService.LeerCorreoFacturas
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim urlConsulta As String = "Facturas/CorreoFacturas?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
                "&numeroFactura=" + Uri.EscapeDataString(If(numeroFactura?.Trim(), String.Empty))
            Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)
            If Not response.IsSuccessStatusCode Then
                ' Solo es una propuesta: sin ella el usuario escribe el correo
                Return String.Empty
            End If
            Dim respuesta = JObject.Parse(Await response.Content.ReadAsStringAsync())
            Return If(respuesta("Correo")?.ToString(), String.Empty)
        End Using
    End Function

    Public Async Function EnviarFacturasPorCorreo(empresa As String, facturas As List(Of String), correos As String) As Task(Of ResultadoEnvioFacturasCorreo) Implements IClienteComercialService.EnviarFacturasPorCorreo
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim peticion = New With {.Empresa = empresa, .Facturas = facturas, .Correos = New List(Of String) From {correos}}
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync("Facturas/EnviarPorCorreo", content)
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            If response.IsSuccessStatusCode OrElse response.StatusCode = Net.HttpStatusCode.BadGateway Then
                ' 502: el servidor de correo no lo ha aceptado; el resultado trae el mensaje para el usuario
                Dim resultado = JsonConvert.DeserializeObject(Of ResultadoEnvioFacturasCorreo)(respuesta)
                If resultado IsNot Nothing Then
                    Return resultado
                End If
            End If
            Throw New Exception(HttpErrorHelper.ParsearErrorHttp(respuesta))
        End Using
    End Function

    Public Async Function PonerSuPedidoObligatorio(empresa As String, cliente As String, exige As Boolean) As Task Implements IClienteComercialService.PonerSuPedidoObligatorio
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim url As String = $"Clientes/{Uri.EscapeDataString(If(empresa?.Trim(), String.Empty))}/{Uri.EscapeDataString(If(cliente?.Trim(), String.Empty))}/SuPedidoObligatorio"
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(New With {.Exige = exige}), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PutAsync(url, content)
            If Not response.IsSuccessStatusCode Then
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                If String.IsNullOrWhiteSpace(respuesta) Then
                    Throw New Exception($"El servidor ha contestado {CInt(response.StatusCode)}.")
                End If
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(respuesta))
            End If
        End Using
    End Function

    Public Async Function LeerAnulacionPendiente(empresa As String, cliente As String, contacto As String) As Task(Of AnulacionPendienteCliente) Implements IClienteComercialService.LeerAnulacionPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(
                $"Clientes/AnulacionesPendientes?empresa={Escapar(empresa)}&cliente={Escapar(cliente)}&contacto={Escapar(contacto)}")
            If Not response.IsSuccessStatusCode Then
                Return Nothing
            End If
            Return JsonConvert.DeserializeObject(Of List(Of AnulacionPendienteCliente))(Await response.Content.ReadAsStringAsync())?.FirstOrDefault()
        End Using
    End Function

    Public Async Function PedirAnulacionPendiente(empresa As String, cliente As String, contacto As String, motivo As String, comentario As String) As Task(Of RespuestaAnulacionPendiente) Implements IClienteComercialService.PedirAnulacionPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Dim cuerpo As String = JsonConvert.SerializeObject(New With {.Contacto = contacto?.Trim(), .Motivo = motivo, .Comentario = comentario})
            Dim response As HttpResponseMessage = Await client.PostAsync($"Clientes/{Escapar(empresa)}/{Escapar(cliente)}/AnulacionPendiente",
                New StringContent(cuerpo, Encoding.UTF8, "application/json"))
            Await LanzarSiFalla(response)
            Return JsonConvert.DeserializeObject(Of RespuestaAnulacionPendiente)(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    Public Async Function CancelarAnulacionPendiente(empresa As String, cliente As String, id As Integer) As Task Implements IClienteComercialService.CancelarAnulacionPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()
            Await LanzarSiFalla(Await client.DeleteAsync($"Clientes/{Escapar(empresa)}/{Escapar(cliente)}/AnulacionPendiente/{id}"))
        End Using
    End Function

    Private Shared Function Escapar(valor As String) As String
        Return Uri.EscapeDataString(If(valor?.Trim(), String.Empty))
    End Function

    Private Shared Async Function LanzarSiFalla(response As HttpResponseMessage) As Task
        If response.IsSuccessStatusCode Then
            Return
        End If
        Dim respuesta As String = Await response.Content.ReadAsStringAsync()
        Throw New Exception(If(String.IsNullOrWhiteSpace(respuesta), $"El servidor ha contestado {CInt(response.StatusCode)}.", HttpErrorHelper.ParsearErrorHttp(respuesta)))
    End Function
End Class

''' <summary>Nesto#259: lo que contesta POST Facturas/EnviarPorCorreo.</summary>
Public Class ResultadoEnvioFacturasCorreo
    Public Property Enviado As Boolean
    Public Property Facturas As List(Of String) = New List(Of String)
    Public Property Omitidas As List(Of String) = New List(Of String)
    Public Property Correos As List(Of String) = New List(Of String)
    Public Property Mensaje As String
End Class

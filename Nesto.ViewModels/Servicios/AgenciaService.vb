Imports System.Collections.ObjectModel
Imports ControlesUsuario.Services
Imports System.Net.Http
Imports System.Text
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Models.Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Newtonsoft.Json

Public Class AgenciaService
    Implements IAgenciaService

    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly _dialogService As IServicioDialogos
    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly _clienteApiFactory As IClienteApiFactory
    Private ReadOnly _servicioAgencias As IServicioAgenciasMantenimiento

    Public Sub New(configuracion As IConfiguracion, dialogService As IServicioDialogos, servicioAutenticacion As IServicioAutenticacion)
        Me.configuracion = configuracion
        _dialogService = dialogService
        _servicioAutenticacion = servicioAutenticacion
        _clienteApiFactory = New ClienteApiFactory(configuracion.servidorAPI, servicioAutenticacion)
        ' Se reutiliza el cliente que ya existía de api/Agencias en vez de escribir otro:
        ' un único sitio que sepa hablar con ese endpoint.
        _servicioAgencias = New AgenciasMantenimientoService(_clienteApiFactory)
    End Sub

    ''' <summary>Solo para tests (InternalsVisibleTo "ViewModels.Tests"): permite falsear la
    ''' lectura de agencias sin levantar la API ni la configuración.</summary>
    Friend Sub New(servicioAgencias As IServicioAgenciasMantenimiento)
        _servicioAgencias = servicioAgencias
    End Sub

    ' ===== Nesto#340 (Agencias, slice A2): el CRUD de envíos va por la API =====
    ' La entidad viaja SIN navegaciones (ContractResolverSinNavegaciones): una navegación
    ' estampada (p. ej. la AgenciasTransporte de los listados A1.b) haría que el servidor
    ' intentara insertarla como entidad nueva. El PUT devuelve la RowVersion refrescada para
    ' encadenar modificaciones sobre el mismo objeto sin recargar; el DELETE lleva
    ' permitirEnCurso=true (paridad con el borrado EF antiguo, que no tenía guarda de estado)
    ' y borra también la historia de seguimiento en el servidor.

    Private Shared ReadOnly _jsonSinNavegaciones As New JsonSerializerSettings With {
        .ContractResolver = New ContractResolverSinNavegaciones()
    }

    Public Function Modificar(envio As EnviosAgencia) As IReadOnlyList(Of String) Implements IAgenciaService.Modificar
        Return PutEnvio(envio, RutaModificar(envio.Numero, Nothing))
    End Function

    ''' <summary>
    ''' NestoAPI#725 / Nesto#564: el mismo PUT, para un envío ya registrado en CTT/Innovatrans cuyo cambio NO se reenvía a la
    ''' agencia porque el usuario confirma que la agencia se lo ha confirmado por teléfono (<paramref name="confirmacionAgencia"/>:
    ''' con quién habló y cuándo). El servidor lo deja marcado en el historial del envío y en Modificaciones.
    ''' </summary>
    Public Sub ModificarConfirmadoConLaAgencia(envio As EnviosAgencia, confirmacionAgencia As String) Implements IAgenciaService.ModificarConfirmadoConLaAgencia
        If String.IsNullOrWhiteSpace(confirmacionAgencia) Then
            Throw New ArgumentException("Falta con quién ha hablado en la agencia y cuándo.", NameOf(confirmacionAgencia))
        End If
        Dim unused = PutEnvio(envio, RutaModificar(envio.Numero, confirmacionAgencia))
    End Sub

    ''' <summary>Sugerencia 906: el usuario ha quitado a mano el retorno de un envío pendiente (si no, la API lo conserva).</summary>
    Public Function ModificarQuitandoRetorno(envio As EnviosAgencia) As IReadOnlyList(Of String) Implements IAgenciaService.ModificarQuitandoRetorno
        Return PutEnvio(envio, RutaModificarQuitandoRetorno(envio.Numero))
    End Function

    Friend Shared Function RutaModificarQuitandoRetorno(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}?quitarRetorno=true"
    End Function

    ''' <summary>
    ''' NestoAPI#870: el MISMO PUT de un pendiente que la API ha parado con 409 ESPERANDO_CAJA, repetido con yaEstaAqui=true
    ''' (la persona dice que la caja del envío original ya está aquí: la API lo marca «ha vuelto» y sigue como siempre).
    ''' </summary>
    Public Function ModificarYaEstaAqui(envio As EnviosAgencia, quitarRetorno As Boolean) As IReadOnlyList(Of String) Implements IAgenciaService.ModificarYaEstaAqui
        Return PutEnvio(envio, RutaModificarYaEstaAqui(envio.Numero, quitarRetorno))
    End Function

    Friend Shared Function RutaModificarYaEstaAqui(numeroEnvio As Integer, quitarRetorno As Boolean) As String
        Return ConYaEstaAqui(If(quitarRetorno, RutaModificarQuitandoRetorno(numeroEnvio), RutaModificar(numeroEnvio, Nothing)), True)
    End Function

    ''' <summary>NestoAPI#870: añade yaEstaAqui=true a la query de una ruta (con «?» o «&amp;» según lleve ya parámetros).</summary>
    Friend Shared Function ConYaEstaAqui(ruta As String, yaEstaAqui As Boolean) As String
        Return ConParametro(ruta, "yaEstaAqui", yaEstaAqui)
    End Function

    ''' <summary>Añade nombre=true a la query de una ruta si <paramref name="valor"/>; si no, la deja igual.</summary>
    Private Shared Function ConParametro(ruta As String, nombre As String, valor As Boolean) As String
        If Not valor Then
            Return ruta
        End If
        Return ruta & If(ruta.Contains("?"), "&", "?") & nombre & "=true"
    End Function

    ''' <summary>PUT api/EnviosAgencias/{id}; con confirmación, ?confirmadoConLaAgencia=true&amp;confirmacionAgencia=... (NestoAPI#725).</summary>
    Friend Shared Function RutaModificar(numeroEnvio As Integer, confirmacionAgencia As String) As String
        Dim ruta As String = $"EnviosAgencias/{numeroEnvio}"
        If String.IsNullOrWhiteSpace(confirmacionAgencia) Then
            Return ruta
        End If
        Return $"{ruta}?confirmadoConLaAgencia=true&confirmacionAgencia={Uri.EscapeDataString(confirmacionAgencia.Trim())}"
    End Function

    Private Function PutEnvio(envio As EnviosAgencia, ruta As String) As IReadOnlyList(Of String)
        Return Task.Run(
            Async Function() As Task(Of IReadOnlyList(Of String))
                Using client As HttpClient = _clienteApiFactory.Crear()
                    If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                    End If
                    Dim json As String = JsonConvert.SerializeObject(envio, _jsonSinNavegaciones)
                    Dim content As HttpContent = New StringContent(json, Encoding.UTF8, "application/json")
                    Dim response As HttpResponseMessage = Await client.PutAsync(ruta, content)
                    Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                    Return LeerRespuestaModificar(envio, CInt(response.StatusCode), cuerpo)
                End Using
            End Function).GetAwaiter().GetResult()
    End Function

    Friend Class RespuestaModificarDto
        Public Property RowVersion As Byte()
        Public Property Reembolso As Decimal?
        Public Property Avisos As List(Of String)
    End Class

    ''' <summary>
    ''' La respuesta del PUT api/EnviosAgencias/{id}, sin HTTP (para los tests):
    ''' <list type="bullet">
    ''' <item>2xx: refresca en <paramref name="envio"/> la RowVersion y el Reembolso del cuerpo (NestoAPI#785: el reembolso
    ''' recalculado de una etiqueta pendiente; lo usa la etiqueta GLS local) y devuelve los Avisos. Con 204 sin cuerpo (API
    ''' anterior) no toca nada y devuelve una lista vacía.</item>
    ''' <item>409 CAMBIO_SIN_AGENCIA: <see cref="CambioSinAgenciaException"/> (NestoAPI#725).</item>
    ''' <item>409 ReembolsoCeroContraReembolso: <see cref="ReembolsoCeroContraReembolsoException"/> (NestoAPI#785).</item>
    ''' <item>409 ENVIO_REPARTO_PROPIO_REPETIDO: <see cref="EnvioRepartoPropioRepetidoException"/> (NestoAPI#847).</item>
    ''' <item>Cualquier otro error: Exception con el estado y el cuerpo.</item>
    ''' </list>
    ''' </summary>
    Friend Shared Function LeerRespuestaModificar(envio As EnviosAgencia, codigoEstado As Integer, cuerpo As String) As IReadOnlyList(Of String)
        If codigoEstado < 200 OrElse codigoEstado > 299 Then
            ' NestoAPI#725: el 409 CAMBIO_SIN_AGENCIA es una pregunta al usuario, no un error.
            Dim cambioSinAgencia = CambioSinAgenciaException.DesdeRespuesta(envio.Numero, codigoEstado, cuerpo)
            If cambioSinAgencia IsNot Nothing Then
                Throw cambioSinAgencia
            End If
            ' NestoAPI#870: un reenvío cuya caja no ha vuelto no pasa a en curso (no se ha guardado nada)
            Dim esperandoCaja = EsperandoCajaException.DesdeRespuesta(codigoEstado, cuerpo)
            If esperandoCaja IsNot Nothing Then
                Throw esperandoCaja
            End If
            Dim reembolsoCero = ReembolsoCeroContraReembolsoException.DesdeRespuesta(envio.Numero, codigoEstado, cuerpo)
            If reembolsoCero IsNot Nothing Then
                Throw reembolsoCero
            End If
            ' NestoAPI#847 / Novedades 1162: registrar un pendiente del reparto propio cuando el pedido ya tiene otro envío suyo
            ' (como el POST: InsertarRegistro ofrece reimprimir ese; los demás enseñan el mensaje)
            Dim repetido = EnvioRepartoPropioRepetidoException.DesdeRespuesta(codigoEstado, cuerpo)
            If repetido IsNot Nothing Then
                Throw repetido
            End If
            ' Carlos 20/11/26: cambiar el estado o la agencia de un envío del reparto propio que lleva un repartidor (o cerrarlo a mano)
            LanzarSiRepartoPropioBloqueado(codigoEstado, cuerpo)
            Throw New Exception(TextoErrorOperacion(codigoEstado, cuerpo, $"No se pudo modificar el envío {envio.Numero}"))
        End If
        Dim sinAvisos As IReadOnlyList(Of String) = New List(Of String)()
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return sinAvisos
        End If
        Dim refrescado As RespuestaModificarDto
        Try
            refrescado = JsonConvert.DeserializeObject(Of RespuestaModificarDto)(cuerpo)
        Catch ex As JsonException
            ' Ya está guardado: un cuerpo que no se entiende no puede hacer que se dé por fallido.
            Return sinAvisos
        End Try
        If refrescado Is Nothing Then
            Return sinAvisos
        End If
        If refrescado.RowVersion IsNot Nothing Then
            envio.RowVersion = refrescado.RowVersion
        End If
        If refrescado.Reembolso.HasValue Then
            envio.Reembolso = refrescado.Reembolso.Value
        End If
        If refrescado.Avisos Is Nothing Then
            Return sinAvisos
        End If
        Return refrescado.Avisos.Where(Function(a) Not String.IsNullOrWhiteSpace(a)).ToList()
    End Function

    ' Consolidación A2 (20/08/26): esto TRAGABA la excepción (ShowError y devolver como si nada)
    ' y los llamadores quitaban el envío de las listas aunque el DELETE hubiera fallado en el
    ' servidor — el grid mentía (mismo patrón que el falso "Etiqueta creada"). Ahora LANZA y
    ' cada llamador decide: mostrar el error sin tocar las listas, o tolerarlo si procede.
    Public Sub Borrar(Id As Integer) Implements IAgenciaService.Borrar
        Task.Run(
            Async Function() As Task
                Using client As HttpClient = _clienteApiFactory.Crear()
                    If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                    End If
                    Dim response As HttpResponseMessage = Await client.DeleteAsync($"EnviosAgencias/{Id}?permitirEnCurso=true")
                    If Not response.IsSuccessStatusCode Then
                        Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                        ' Carlos 20/11/26: un envío del reparto propio con la etiqueta impresa o en una furgoneta no se borra
                        LanzarSiRepartoPropioBloqueado(CInt(response.StatusCode), cuerpo)
                        Throw New Exception(TextoErrorOperacion(CInt(response.StatusCode), cuerpo, $"No se pudo borrar el envío {Id}"))
                    End If
                End Using
            End Function).GetAwaiter().GetResult()
    End Sub

    ' ===== Nesto#340 (Agencias, slice A1.b): los listados vienen de la API =====
    ' GET api/EnviosAgencias/... replica los filtros EXACTOS que tenían estas consultas EF
    ' (con tests server-side). Se deserializa sobre la ENTIDAD EnviosAgencia (POCO del EDMX)
    ' con la agencia estampada como navegación mínima: el VM y el XAML (Binding
    ' AgenciasTransporte.Nombre) no cambian, y el DbContext desaparece de los listados.
    ' Las entidades caerán con el EDMX al final de #340.

    Public Function CargarListaPendientes() As IEnumerable(Of EnvioAgenciaWrapper) Implements IAgenciaService.CargarListaPendientes
        Return LeerListadoEnvios("EnviosAgencias/Pendientes").
            Select(Function(envio) EnvioAgenciaWrapper.EnvioAgenciaAWrapper(envio)).ToList()
    End Function

    Public Function Insertar(envio As EnviosAgencia) As EnviosAgencia Implements IAgenciaService.Insertar
        Dim creado As EnviosAgencia = Task.Run(
            Async Function() As Task(Of EnviosAgencia)
                Using client As HttpClient = _clienteApiFactory.Crear()
                    If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                    End If
                    Dim json As String = JsonConvert.SerializeObject(envio, _jsonSinNavegaciones)
                    Dim content As HttpContent = New StringContent(json, Encoding.UTF8, "application/json")
                    Dim response As HttpResponseMessage = Await client.PostAsync("EnviosAgencias", content)
                    Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                    If Not response.IsSuccessStatusCode Then
                        ' NestoAPI#847: el pedido ya tiene su envío del reparto propio (se reimprime ese, no se crea otro)
                        Dim repetido = EnvioRepartoPropioRepetidoException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                        If repetido IsNot Nothing Then
                            Throw repetido
                        End If
                        Throw New Exception($"No se pudo insertar el envío ({CInt(response.StatusCode)}): {cuerpo}")
                    End If
                    Return JsonConvert.DeserializeObject(Of EnviosAgencia)(cuerpo)
                End Using
            End Function).GetAwaiter().GetResult()

        ' El Insertar EF mutaba el MISMO objeto (identity + referencias cargadas): se replica
        ' copiando lo generado por la BD y estampando las navegaciones que usan los consumidores.
        envio.Numero = creado.Numero
        envio.RowVersion = creado.RowVersion
        envio.FechaModificacion = creado.FechaModificacion
        envio.AgenciasTransporte = CargarAgencia(envio.Agencia)
        envio.Empresas = CargarEmpresa(envio.Empresa)
        Return envio
    End Function

    Public Function CargarListaReembolsos(empresa As String, agencia As Integer) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaReembolsos
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Reembolsos?empresa={Uri.EscapeDataString(empresa?.Trim())}&agencia={agencia}"))
    End Function

    Public Function CargarListaRetornos(empresa As String, agencia As Integer, tipoDeRetornoExcluido As Integer) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaRetornos
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Retornos?empresa={Uri.EscapeDataString(empresa?.Trim())}&agencia={agencia}&tipoRetornoExcluido={tipoDeRetornoExcluido}"))
    End Function

    ' #387: envíos INCIDENTADOS (estado temporal), sin filtro de fecha. Es un estado de paso: deben
    ' avanzar a Entregado o a Devuelto, y en ambos casos salen de esta lista. Los Devueltos (terminales)
    ' NO se incluyen aquí a propósito: se quedarían para siempre y la lista crecería sin fin.
    Public Function CargarListaIncidentados(empresa As String) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaIncidentados
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Incidentados?empresa={Uri.EscapeDataString(empresa?.Trim())}"))
    End Function

    ''' <summary>
    ''' Nesto#468: la pestaña Retrasados. El servidor decide qué es "retrasado" (tramitado, sin
    ''' estado terminal, más de diasUmbral días y menos del techo histórico): aquí solo se pinta.
    ''' </summary>
    Public Function CargarListaRetrasados(diasUmbral As Integer, agencia As Integer?, vendedor As String) As List(Of EnvioRetrasadoModel) Implements IAgenciaService.CargarListaRetrasados
        Dim ruta As String = RutaEnviosRetrasados(diasUmbral, agencia, vendedor)
        Return Task.Run(Async Function() As Task(Of List(Of EnvioRetrasadoModel))
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudieron cargar los envíos retrasados ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of List(Of EnvioRetrasadoModel))(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function

    ''' <summary>Aparte para fijar el contrato de nombres en un test. Los filtros vacíos no viajan:
    ''' el servidor los trata como "sin filtro".</summary>
    Friend Shared Function RutaEnviosRetrasados(diasUmbral As Integer, agencia As Integer?, vendedor As String) As String
        Dim ruta As String = $"EnviosAgencias/Retrasados?diasUmbral={diasUmbral}"
        If agencia.HasValue Then
            ruta &= $"&agencia={agencia.Value}"
        End If
        If Not String.IsNullOrWhiteSpace(vendedor) Then
            ruta &= $"&vendedor={Uri.EscapeDataString(vendedor.Trim())}"
        End If
        Return ruta
    End Function

    ' >= TRAMITADO server-side para incluir también Entregado (2) e Incidentado (3) en la pestaña
    ' de tramitados (#387): se distinguen por la columna Estado coloreada. NestoAPI#676: el servidor deja
    ' fuera los cerrados a mano (5), que ya no están vivos.
    Public Function CargarListaEnviosTramitados(empresa As String, agencia As Integer, fechaFiltro As Date) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnviosTramitados
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Tramitados?empresa={Uri.EscapeDataString(empresa?.Trim())}&agencia={agencia}&fecha={fechaFiltro:yyyy-MM-dd}"))
    End Function

    Public Function CargarListaEnviosTramitadosPorFecha(empresa As String, fechaFiltro As Date) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnviosTramitadosPorFecha
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Tramitados?empresa={Uri.EscapeDataString(empresa?.Trim())}&fecha={fechaFiltro:yyyy-MM-dd}"))
    End Function

    Public Function CargarListaEnvios(agencia As Integer) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnvios
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/EnCurso?agencia={agencia}"))
    End Function

    Public Function CargarListaEnviosTramitadosPorCliente(empresa As String, clienteFiltro As String) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnviosTramitadosPorCliente
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Tramitados?empresa={Uri.EscapeDataString(empresa?.Trim())}&cliente={Uri.EscapeDataString(clienteFiltro?.Trim())}"))
    End Function

    Public Function CargarListaEnviosTramitadosPorNombre(empresa As String, nombreFiltro As String) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnviosTramitadosPorNombre
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(
            $"EnviosAgencias/Tramitados?empresa={Uri.EscapeDataString(empresa?.Trim())}&texto={Uri.EscapeDataString(nombreFiltro)}"))
    End Function

    ' Descarga y mapeo común de los listados: DTO del API → entidad POCO con la navegación
    ' mínima que usan los grids (AgenciasTransporte.Nombre). Síncrono a propósito: los setters
    ' del VM que consumen estos métodos son síncronos (mismo patrón que las reglas de Cajas).
    ' ===== Nesto#340 (Agencias, slice A3): el PEDIDO va por la API =====
    ' Sustituye a los 4 CargarPedido* que devolvian la entidad CabPedidoVta con Include de
    ' Clientes y de sus personas de contacto. El endpoint devuelve exactamente esos datos y SIN
    ' RECORTAR: Agencias compara Empresa, Nº_Cliente y Contacto sin Trim contra listas que aun
    ' vienen de EF con el padding de la BD.
    '
    ' 404 se traduce a Nothing, que es lo que devolvia EF cuando no encontraba el pedido: los
    ' caminos de "no encontrado" del ViewModel siguen funcionando igual.

    Public Function LeerPedidoParaAgencia(empresa As String, numeroPedido As Integer?) As PedidoAgenciaModel Implements IAgenciaService.LeerPedidoParaAgencia
        If numeroPedido Is Nothing Then
            Return Nothing
        End If
        Return LeerPedido($"PedidosVenta/ParaAgencia?empresa={Uri.EscapeDataString(If(empresa, String.Empty))}&numero={numeroPedido.Value}")
    End Function

    Public Function LeerPedidoParaAgenciaPorNumero(numeroPedido As Integer, incluirEspejo As Boolean) As PedidoAgenciaModel Implements IAgenciaService.LeerPedidoParaAgenciaPorNumero
        Return LeerPedido($"PedidosVenta/ParaAgencia?numero={numeroPedido}&incluirEspejo={incluirEspejo.ToString().ToLowerInvariant()}")
    End Function

    Public Function LeerPedidoParaAgenciaPorFactura(numeroFactura As String) As PedidoAgenciaModel Implements IAgenciaService.LeerPedidoParaAgenciaPorFactura
        If String.IsNullOrWhiteSpace(numeroFactura) Then
            Return Nothing
        End If
        Return LeerPedido($"PedidosVenta/ParaAgencia?factura={Uri.EscapeDataString(numeroFactura.Trim())}")
    End Function

    ' Sustituye a CargarClientePorUnDato + navegar cliente.CabPedidoVta. Esos dos pasos hacian
    ' lazy loading sobre un DbContext ya cerrado por su Using, asi que lanzaban
    ' ObjectDisposedException en cuanto la busqueda SI encontraba cliente. Ahora es una consulta
    ' server-side: busca el cliente por nombre/direccion/telefono y devuelve su pedido mas
    ' reciente, con los mismos criterios que tenia el original.
    Public Function LeerPedidoParaAgenciaPorTextoCliente(empresa As String, texto As String) As PedidoAgenciaModel Implements IAgenciaService.LeerPedidoParaAgenciaPorTextoCliente
        If String.IsNullOrWhiteSpace(texto) Then
            Return Nothing
        End If
        Return LeerPedido($"PedidosVenta/ParaAgencia?empresa={Uri.EscapeDataString(If(empresa, String.Empty))}&textoCliente={Uri.EscapeDataString(texto)}")
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias A3): nº de factura de la primera línea facturada del pedido, o Nothing.
    ''' Lee el pedido entero de GET api/PedidosVenta (el mismo DTO que DetallePedido) y mira
    ''' LineaPedidoVentaDTO.Factura; en pedidos parciales puede haber líneas sin facturar todavía.
    ''' </summary>
    Friend Shared Function NumeroFacturaDelPedido(pedido As PedidoVentaDTO) As String
        Return pedido?.Lineas?.
            Select(Function(l) l.Factura?.Trim()).
            FirstOrDefault(Function(f) Not String.IsNullOrWhiteSpace(f))
    End Function

    Friend Shared Function RutaPedidoVenta(empresa As String, numeroPedido As Integer) As String
        Return $"PedidosVenta?empresa={Uri.EscapeDataString(If(empresa, "").Trim())}&numero={numeroPedido}"
    End Function

    Private Async Function LeerNumeroFacturaDelPedido(empresa As String, numeroPedido As Integer) As Task(Of String)
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync(RutaPedidoVenta(empresa, numeroPedido))
            If response.StatusCode = Net.HttpStatusCode.NotFound Then
                Return Nothing
            End If
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se pudo cargar el pedido {numeroPedido} ({CInt(response.StatusCode)}): {cuerpo}")
            End If
            Return NumeroFacturaDelPedido(JsonConvert.DeserializeObject(Of PedidoVentaDTO)(cuerpo))
        End Using
    End Function

    Private Function LeerPedido(ruta As String) As PedidoAgenciaModel
        Return Task.Run(Async Function() As Task(Of PedidoAgenciaModel)
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                                If response.StatusCode = Net.HttpStatusCode.NotFound Then
                                    Return Nothing
                                End If
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudo cargar el pedido ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of PedidoAgenciaModel)(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function

    ''' <summary>
    ''' Nesto#340 (slice A3): las dos preguntas que Agencias le hacia a las lineas del pedido
    ''' (HayAlgunaLineaConPicking y EsTodoElPedidoOnline) las contesta ahora el servidor. Eran
    ''' las dos ultimas consultas de este servicio que abrian un NestoEntities sobre LinPedidoVta.
    '''
    ''' No se cachea a proposito: el picking de un pedido cambia mientras el almacen trabaja, y
    ''' justo por eso se pregunta. Son dos llamadas por tramitacion, las mismas dos consultas que
    ''' hacia antes.
    '''
    ''' La empresa se manda TAL CUAL llega, con su relleno de char(3) si lo trae: la comparacion
    ''' la hace SQL Server, que lo ignora. Es la ventaja de que el filtro se quede en el servidor
    ''' y no aqui, donde &quot;1&quot; y &quot;1  &quot; no casan (Nesto#254).
    ''' </summary>
    Private Function LeerSituacionLineas(empresa As String, pedido As Integer) As SituacionLineasPedidoModel
        Dim ruta As String = $"PedidosVenta/ParaAgencia/SituacionLineas?empresa={Uri.EscapeDataString(If(empresa, String.Empty))}&numero={pedido}"
        Return Task.Run(Async Function() As Task(Of SituacionLineasPedidoModel)
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudo consultar la situación del pedido {pedido} ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of SituacionLineasPedidoModel)(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function

    Private Function LeerListadoEnvios(ruta As String) As List(Of EnviosAgencia)
        Dim dtos As List(Of EnvioAgenciaListadoDTO) =
            Task.Run(Async Function() As Task(Of List(Of EnvioAgenciaListadoDTO))
                         Using client As HttpClient = _clienteApiFactory.Crear()
                             If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                 Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                             End If
                             Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                             Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                             If Not response.IsSuccessStatusCode Then
                                 Throw New Exception($"No se pudieron cargar los envíos ({CInt(response.StatusCode)}): {cuerpo}")
                             End If
                             Return JsonConvert.DeserializeObject(Of List(Of EnvioAgenciaListadoDTO))(cuerpo)
                         End Using
                     End Function).GetAwaiter().GetResult()

        ' Nesto#448: la navegación AgenciasTransporte se estampa COMPLETA. La mínima de A1.b
        ' solo llevaba el Nombre, y los flujos de tramitación y contabilización consumen más
        ' campos (Identificador para el uidcliente de ASM/Correos Express, CuentaReembolsos...).
        Dim agencias As Dictionary(Of String, AgenciasTransporte) = CargarDiccionarioAgencias()
        Return dtos.Select(Function(dto) AEnvioAgencia(dto, agencias)).ToList()
    End Function

    ' ===== Nesto#340 (Agencias, slice A1): las agencias se leen de la API, no de EF =====
    ' Son datos maestros que apenas cambian (13 filas) y antes se releían de la base de datos en
    ' CADA listado y en CADA envío insertado. Contra la API eso serían N llamadas HTTP, así que se
    ' cachean unos minutos: acota la ventana de desfase si alguien da de alta una agencia desde la
    ' ventana de mantenimiento, sin pagar una llamada por envío.
    Private Shared ReadOnly _duracionCacheAgencias As TimeSpan = TimeSpan.FromMinutes(5)
    Private _agenciasCacheadas As List(Of AgenciasTransporte)
    Private _agenciasCacheadasHasta As Date

    Private Function CargarTodasLasAgencias() As List(Of AgenciasTransporte)
        If _agenciasCacheadas IsNot Nothing AndAlso Date.Now < _agenciasCacheadasHasta Then
            Return _agenciasCacheadas
        End If

        Dim agencias As List(Of AgenciaMantenimiento) =
            Task.Run(Function() _servicioAgencias.LeerAgencias()).GetAwaiter().GetResult()

        _agenciasCacheadas = agencias.Select(AddressOf AAgenciaTransporte).ToList()
        _agenciasCacheadasHasta = Date.Now.Add(_duracionCacheAgencias)
        Return _agenciasCacheadas
    End Function

    ''' <summary>
    ''' Compara como lo hacía SQL Server, que es de donde venían antes estas agencias: ignorando el
    ''' relleno de los char y sin distinguir mayúsculas. La API devuelve los campos ya recortados y
    ''' los llamantes siguen pasando valores con padding (Empresa es char(3)), así que un "=" pelado
    ''' dejaría de encontrar la agencia sin dar ningún error. Es el mismo tropiezo de Nesto#254.
    ''' </summary>
    Private Shared Function CampoIgual(valorAgencia As String, valorBuscado As String) As Boolean
        Return String.Equals(If(valorAgencia, "").Trim(), If(valorBuscado, "").Trim(),
                             StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Empresa es char(3) en la base de datos y la API la devuelve RECORTADA ("1"), pero el resto
    ''' de Nesto la compara con "=" pelado contra otros char(3) que siguen viniendo de Entity
    ''' Framework con su relleno ("1  "): CabPedidoVta.Empresa, Empresas.Número... Si la agencia
    ''' llegara recortada, esas comparaciones dejarían de casar.
    '''
    ''' Pasó el 28/08/2026, al día siguiente de que las agencias empezaran a leerse de la API: al
    ''' imprimir CUALQUIER etiqueta reventaba ConfigurarAgenciaPedido con "Sequence contains no
    ''' matching element". Y lo peor no era eso, sino los dos FirstOrDefault que fallaban CALLADOS
    ''' (entre ellos el ajuste del comparador del servidor: Innovatrans no se habría elegido nunca).
    '''
    ''' Por eso la entidad se devuelve con el mismo relleno que tenía cuando la leía EF: así todos
    ''' los consumidores se comportan igual que antes del cambio, incluidos los que no avisan.
    '''
    ''' Se aplica igual a EnviosAgencia.Empresa, que también es char(3) y también llega recortado
    ''' desde el slice A2: AgenciasViewModel hace listaEmpresas.Single(e.Número = envio.Empresa)
    ''' al seleccionar un envío, y ahí pasaba exactamente lo mismo.
    ''' </summary>
    Private Const LONGITUD_EMPRESA As Integer = 3

    Private Shared Function ComoCharDeLaBD(valor As String, longitud As Integer) As String
        Return If(valor Is Nothing, Nothing, valor.Trim().PadRight(longitud))
    End Function

    Private Shared Function AAgenciaTransporte(dto As AgenciaMantenimiento) As AgenciasTransporte
        ' Usuario y FechaModificacion no viajan en el DTO: son de auditoría y no los mira nadie
        ' de los que consumen estas agencias. Las navegaciones tampoco, a propósito.
        Return New AgenciasTransporte With {
            .Numero = dto.Numero,
            .Empresa = ComoCharDeLaBD(dto.Empresa, LONGITUD_EMPRESA),
            .Nombre = dto.Nombre,
            .Ruta = dto.Ruta,
            .Identificador = dto.Identificador,
            .PrefijoCodigoBarras = dto.PrefijoCodigoBarras,
            .CuentaReembolsos = dto.CuentaReembolsos,
            .EsSombra = dto.EsSombra
        }
    End Function

    Private Function CargarDiccionarioAgencias() As Dictionary(Of String, AgenciasTransporte)
        Return CargarTodasLasAgencias().
            ToDictionary(Function(a) ClaveAgencia(a.Empresa, a.Numero))
    End Function

    Private Shared Function ClaveAgencia(empresa As String, numero As Integer) As String
        Return $"{empresa?.Trim()}|{numero}"
    End Function

    Friend Shared Function AEnvioAgencia(dto As EnvioAgenciaListadoDTO, agencias As Dictionary(Of String, AgenciasTransporte)) As EnviosAgencia
        Dim agencia As AgenciasTransporte = Nothing
        If agencias IsNot Nothing Then
            Dim unused = agencias.TryGetValue(ClaveAgencia(dto.Empresa, dto.Agencia), agencia)
        End If
        Return New EnviosAgencia With {
            .Numero = dto.Numero,
            .Empresa = ComoCharDeLaBD(dto.Empresa, LONGITUD_EMPRESA),
            .Agencia = dto.Agencia,
            .Cliente = dto.Cliente,
            .Contacto = dto.Contacto,
            .Pedido = dto.Pedido,
            .Estado = dto.Estado,
            .Fecha = dto.Fecha,
            .Servicio = CByte(dto.Servicio),
            .Horario = CByte(dto.Horario),
            .Bultos = CByte(dto.Bultos),
            .Retorno = CByte(dto.Retorno),
            .Nombre = dto.Nombre,
            .Direccion = dto.Direccion,
            .CodPostal = dto.CodPostal,
            .Poblacion = dto.Poblacion,
            .Provincia = dto.Provincia,
            .Telefono = dto.Telefono,
            .Movil = dto.Movil,
            .Email = dto.Email,
            .Observaciones = dto.Observaciones,
            .Atencion = dto.Atencion,
            .Reembolso = dto.Reembolso,
            .FechaPagoReembolso = dto.FechaPagoReembolso,
            .ImporteGasto = dto.ImporteGasto,
            .CodigoBarras = dto.CodigoBarras,
            .Pais = dto.Pais,
            .FechaEntrega = dto.FechaEntrega,
            .ImporteAsegurado = dto.ImporteAsegurado,
            .Peso = dto.Peso,
            .Vendedor = dto.Vendedor,
            .FechaFactura = dto.FechaFactura,
            .Usuario = dto.Usuario,
            .FechaModificacion = dto.FechaModificacion,
            .FechaRetornoRecibido = dto.FechaRetornoRecibido,
            .NombrePlaza = dto.NombrePlaza,
            .Nemonico = dto.Nemonico,
            .TelefonoPlaza = dto.TelefonoPlaza,
            .EmailPlaza = dto.EmailPlaza,
            .RowVersion = dto.RowVersion,
            .DetalleEstado = dto.DetalleEstado,
            .EnReparto = dto.EnReparto,
            .EntregaIncompleta = dto.EntregaIncompleta,
            .AgenciasTransporte = If(agencia, New AgenciasTransporte With {
                .Empresa = ComoCharDeLaBD(dto.Empresa, LONGITUD_EMPRESA), .Numero = dto.Agencia, .Nombre = dto.NombreAgencia})
        }
    End Function

    Public Function CargarListaAgencias(empresa As String) As ObservableCollection(Of AgenciasTransporte) Implements IAgenciaService.CargarListaAgencias
        Return New ObservableCollection(Of AgenciasTransporte)(
            CargarTodasLasAgencias().Where(Function(c) CampoIgual(c.Empresa, empresa)))
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A3): los envíos del pedido (todos los estados, por número) los
    ''' sirve GET api/EnviosAgencias/PorPedido. El filtro se queda EN EL SERVIDOR, que compara
    ''' ignorando el relleno de los char (Nesto#254). La consulta de EF solo cargaba la navegación
    ''' AgenciasTransporte, que AEnvioAgencia estampa completa desde la caché de agencias.
    ''' </summary>
    Public Function CargarListaEnviosPedido(empresa As String, pedido As Integer) As ObservableCollection(Of EnviosAgencia) Implements IAgenciaService.CargarListaEnviosPedido
        Return New ObservableCollection(Of EnviosAgencia)(LeerListadoEnvios(RutaEnviosPorPedido(empresa, pedido)))
    End Function

    ''' <summary>Aparte para fijarla en un test, como RutaEnvioPendientePorPedido.</summary>
    Friend Shared Function RutaEnviosPorPedido(empresa As String, pedido As Integer) As String
        Return $"EnviosAgencias/PorPedido?empresa={Uri.EscapeDataString(If(empresa, "").Trim())}&pedido={pedido}"
    End Function

    Public Function CargarAgencia(agencia As Integer) As AgenciasTransporte Implements IAgenciaService.CargarAgencia
        ' Se mantiene SingleOrDefault (y no First): hoy el número de agencia es único entre
        ' empresas, y si algún día dejara de serlo conviene que salte en vez de elegir una a dedo.
        Return CargarTodasLasAgencias().SingleOrDefault(Function(a) a.Numero = agencia)
    End Function

    ''' <summary>
    ''' Nesto#340 (slice A3): el historial de cambios del envio lo sirve
    ''' GET api/EnviosAgencias/{id}/Historia. Era la unica consulta de Nesto sobre
    ''' EnviosHistoria, y la tabla ni siquiera estaba en el EDMX del servidor hasta el
    ''' 31/08/2026.
    '''
    ''' SOLO LECTURA. Las ESCRITURAS del historial siguen en AgenciasViewModel, dentro de las
    ''' transacciones de contabilizacion de reembolsos, y se migraran con ellas.
    '''
    ''' El servidor ordena por numero (identity), o sea por orden de los hechos. Esta consulta
    ''' no ordenaba y el orden lo decidia el plan de SQL Server.
    ''' </summary>
    Public Function CargarListaHistoriaEnvio(envio As Integer) As ObservableCollection(Of EnviosHistoria) Implements IAgenciaService.CargarListaHistoriaEnvio
        Dim filas As List(Of EnvioHistoriaModel) =
            Task.Run(Async Function() As Task(Of List(Of EnvioHistoriaModel))
                         Using client As HttpClient = _clienteApiFactory.Crear()
                             If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                 Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                             End If
                             Dim response As HttpResponseMessage = Await client.GetAsync($"EnviosAgencias/{envio}/Historia")
                             Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                             If Not response.IsSuccessStatusCode Then
                                 Throw New Exception($"No se pudo cargar el historial del envío {envio} ({CInt(response.StatusCode)}): {cuerpo}")
                             End If
                             Return JsonConvert.DeserializeObject(Of List(Of EnvioHistoriaModel))(cuerpo)
                         End Using
                     End Function).GetAwaiter().GetResult()

        Return New ObservableCollection(Of EnviosHistoria)(filas.Select(Function(f) New EnviosHistoria With {
            .Numero = f.Numero,
            .NumeroEnvio = f.NumeroEnvio,
            .Campo = f.Campo,
            .ValorAnterior = f.ValorAnterior,
            .Observaciones = f.Observaciones,
            .Usuario = f.Usuario,
            .FechaModificacion = f.FechaModificacion
        }))
    End Function

    ' ===== Nesto#340 (Agencias 1D): el saldo de la cuenta de reembolsos sale de la API, no de EF =====
    ' GET api/Contabilidades/Saldo (Debe - Haber desde el 01/01/2019, que es lo que sumaba aquí el
    ' Aggregate sobre Contabilidad). Lo consume el getter sumaContabilidad de AgenciasViewModel, que ya
    ' se traga cualquier excepción y devuelve 0. Inyectable para los tests, como LectorEmpresas.
    Friend Property LectorSaldo As Func(Of String, String, Double?) = AddressOf LeerSaldoDeLaApi

    Public Function CalcularSumaContabilidad(empresa As String, cuentaReembolsos As String) As Double? Implements IAgenciaService.CalcularSumaContabilidad
        If String.IsNullOrWhiteSpace(empresa) OrElse String.IsNullOrWhiteSpace(cuentaReembolsos) Then
            Return Nothing
        End If
        Return LectorSaldo.Invoke(empresa.Trim(), cuentaReembolsos.Trim())
    End Function

    Private Function LeerSaldoDeLaApi(empresa As String, cuenta As String) As Double?
        Return Task.Run(Async Function() As Task(Of Double?)
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim ruta As String = $"Contabilidades/Saldo?empresa={Uri.EscapeDataString(empresa)}&cuenta={Uri.EscapeDataString(cuenta)}"
                                Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudo leer el saldo de la cuenta {cuenta} ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of Double?)(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function

    ' ===== Nesto#340 (Agencias): las empresas se leen de la API, no de EF =====
    ' Mismo GET Empresas que ya usan RemesasService y ClienteComercialService. Aquí se deserializa
    ' sobre la entidad Empresas porque es el tipo de la navegación envio.Empresas y de los cinco
    ' llamantes (etiquetas de ASM y Correos Express, combo de la ventana), que no cambian.
    ' Son 2-3 filas que no cambian en toda la sesión, pero CargarEmpresa se llama por cada etiqueta
    ' que se imprime: contra la API sería una llamada HTTP por etiqueta, así que se cachean igual
    ' que las agencias.
    ' OJO: el servidor devuelve la entidad tal cual, CON el relleno de los char (Número "1  "),
    ' igual que hacía EF. CargarEmpresa compara con CampoIgual y los llamantes ya hacían Trim.
    Private Shared ReadOnly _duracionCacheEmpresas As TimeSpan = TimeSpan.FromMinutes(5)
    Private _empresasCacheadas As List(Of Empresas)
    Private _empresasCacheadasHasta As Date

    ''' <summary>Solo para tests (InternalsVisibleTo "ViewModels.Tests"): sustituye la lectura
    ''' HTTP de GET Empresas sin levantar la API.</summary>
    Friend Property LectorEmpresas As Func(Of List(Of Empresas)) = AddressOf LeerEmpresasDeLaApi

    Public Function CargarListaEmpresas() As ObservableCollection(Of Empresas) Implements IAgenciaService.CargarListaEmpresas
        If _empresasCacheadas Is Nothing OrElse Date.Now >= _empresasCacheadasHasta Then
            _empresasCacheadas = LectorEmpresas.Invoke()
            _empresasCacheadasHasta = Date.Now.Add(_duracionCacheEmpresas)
        End If
        Return New ObservableCollection(Of Empresas)(_empresasCacheadas)
    End Function

    Private Function LeerEmpresasDeLaApi() As List(Of Empresas)
        Return Task.Run(Async Function() As Task(Of List(Of Empresas))
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim response As HttpResponseMessage = Await client.GetAsync("Empresas")
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudieron cargar las empresas ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of List(Of Empresas))(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function

    ''' <summary>
    ''' Ver IAgenciaService.CargarEmpresa. Cuando CargarListaEmpresas pase a la API (Nesto#340), este
    ''' es el ÚNICO punto donde hay que mirar si la comparación aguanta, en vez de los cinco de antes.
    ''' </summary>
    Public Function CargarEmpresa(numeroEmpresa As String) As Empresas Implements IAgenciaService.CargarEmpresa
        Dim empresa As Empresas = CargarListaEmpresas().FirstOrDefault(Function(e) CampoIgual(e.Número, numeroEmpresa))
        If empresa Is Nothing Then
            ' Falla aquí y con el número delante, no tres pantallas más adelante. Los sitios que
            ' imprimen etiqueta usaban Single y reventaban con "Sequence contains no elements", que
            ' no dice de qué empresa habla; los otros dos dejaban la navegación a Nothing y el error
            ' salía luego como un NullReference en mitad de la etiqueta.
            Throw New Exception($"No se encuentra la empresa '{numeroEmpresa}' para armar el envío.")
        End If
        Return empresa
    End Function

    ''' <summary>
    ''' Nesto#340 (slice A3): lo contesta GET api/Clientes/ExistePrincipalActivo.
    '''
    ''' Antes se traia la ficha entera del cliente para mirar unicamente si era Nothing. El
    ''' endpoint lleva el MISMO filtro de estado que tenia esta consulta (cliente de alta), que
    ''' no es un detalle: el GET api/Clientes de toda la vida NO filtra por estado, y
    ''' reutilizarlo habria dejado contabilizar reembolsos contra clientes dados de baja.
    ''' </summary>
    Public Function ExisteClientePrincipalActivo(empresa As String, cliente As String) As Boolean Implements IAgenciaService.ExisteClientePrincipalActivo
        Dim ruta As String = $"Clientes/ExistePrincipalActivo?empresa={Uri.EscapeDataString(If(empresa, String.Empty))}&cliente={Uri.EscapeDataString(If(cliente, String.Empty))}"
        Return Task.Run(Async Function() As Task(Of Boolean)
                            Using client As HttpClient = _clienteApiFactory.Crear()
                                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                End If
                                Dim response As HttpResponseMessage = Await client.GetAsync(ruta)
                                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                If Not response.IsSuccessStatusCode Then
                                    Throw New Exception($"No se pudo comprobar el cliente {cliente} ({CInt(response.StatusCode)}): {cuerpo}")
                                End If
                                Return JsonConvert.DeserializeObject(Of Boolean)(cuerpo)
                            End Using
                        End Function).GetAwaiter().GetResult()
    End Function



    ''' <summary>
    ''' Nesto#340 (slice A3): lo contesta el servidor. Ver LeerSituacionLineas.
    ''' </summary>
    Public Function HayAlgunaLineaConPicking(empresa As String, pedido As Integer) As Boolean Implements IAgenciaService.HayAlgunaLineaConPicking
        Return LeerSituacionLineas(empresa, pedido).TieneAlgunaLineaConPicking
    End Function

    Public Function CargarAgenciaPorNombreYCuentaReembolsos(empresa As String, cuentaReembolsos As String, nombreAgencia As String) As AgenciasTransporte Implements IAgenciaService.CargarAgenciaPorNombreYCuentaReembolsos
        Return CargarTodasLasAgencias().SingleOrDefault(
            Function(a) CampoIgual(a.Empresa, empresa) AndAlso
                        CampoIgual(a.CuentaReembolsos, cuentaReembolsos) AndAlso
                        CampoIgual(a.Nombre, nombreAgencia))
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A3): el envío pendiente del pedido lo sirve
    ''' GET api/EnviosAgencias/PendientePorPedido. El filtro (Estado &lt; 0, empresa y pedido) se
    ''' queda EN EL SERVIDOR, que es quien compara ignorando el relleno de los char; filtrarlo aquí
    ''' en memoria reabriría el fallo mudo de Nesto#254.
    '''
    ''' De este envío salen el destino real de la etiqueta cuando la tienda online ya la había
    ''' creado (Nesto#395) y, en InsertarRegistro, la fila que se va a modificar. Por eso se estampa
    ''' también la empresa: envio.Empresas alimenta el remitente de la etiqueta de Correos Express y
    ''' el asiento del reembolso (hoy en el servidor, ConfirmarTramitacion), y Entity Framework la
    ''' traía con un Reference(...).Load().
    ''' Mismo criterio (y mismo código) que Insertar.
    ''' </summary>
    Public Function CargarEnvio(empresa As String, pedido As Integer) As EnviosAgencia Implements IAgenciaService.CargarEnvio
        Dim envio As EnviosAgencia = LeerListadoEnvios(RutaEnvioPendientePorPedido(empresa, pedido)).FirstOrDefault()
        If envio Is Nothing Then
            Return Nothing
        End If
        envio.Empresas = CargarEmpresa(envio.Empresa)
        Return envio
    End Function

    ''' <summary>La ruta del envío pendiente, aparte para poder fijarla en un test: si los nombres de
    ''' los parámetros dejaran de casar con los del endpoint, Web API no ataría el valor y la llamada
    ''' devolvería otra cosa (o un 400) sin que nada aquí lo notara.</summary>
    Friend Shared Function RutaEnvioPendientePorPedido(empresa As String, pedido As Integer) As String
        Return $"EnviosAgencias/PendientePorPedido?empresa={Uri.EscapeDataString(If(empresa, "").Trim())}&pedido={pedido}"
    End Function


    Public Function CargarAgenciaPorRuta(empresa As String, ruta As String) As AgenciasTransporte Implements IAgenciaService.CargarAgenciaPorRuta
        Dim agencias As List(Of AgenciasTransporte) = CargarTodasLasAgencias()
        Return If(empresa.Trim = Constantes.Empresas.EMPRESA_DEFECTO,
            agencias.FirstOrDefault(Function(a) CampoIgual(a.Empresa, empresa) AndAlso CampoIgual(a.Ruta, ruta)),
            agencias.FirstOrDefault(Function(a) CampoIgual(a.Empresa, empresa) AndAlso CampoIgual(a.Nombre, Constantes.Agencias.AGENCIA_REEMBOLSOS)))
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A3): la "ampliación" (el envío EN CURSO de hoy del mismo cliente,
    ''' contacto y dirección, para meter el pedido nuevo en el mismo bulto) dejó Entity Framework y
    ''' la contesta GET api/EnviosAgencias/EnCursoPorClienteYDireccion, que replica el filtro exacto
    ''' (Estado = 0, sin empresa). Como CargarEnvio, estampa la empresa: el EF la traía con un
    ''' Reference(...).Load() y de ahí salen el remitente de Correos Express y el asiento del reembolso.
    ''' </summary>
    Public Function CargarEnvioPorClienteYDireccion(cliente As String, contacto As String, direccion As String) As EnviosAgencia Implements IAgenciaService.CargarEnvioPorClienteYDireccion
        Dim envio As EnviosAgencia = LeerListadoEnvios(RutaEnvioEnCursoPorClienteYDireccion(cliente, contacto, direccion)).FirstOrDefault()
        If envio Is Nothing Then
            Return Nothing
        End If
        envio.Empresas = CargarEmpresa(envio.Empresa)
        Return envio
    End Function

    ''' <summary>Ruta aparte para fijar en un test el contrato de nombres con el endpoint. Cliente y
    ''' contacto son char en la BD (llegan con relleno); la dirección se manda tal cual, que SQL
    ''' Server ya ignora el relleno al comparar y en memoria no hay que comparar nada.</summary>
    Friend Shared Function RutaEnvioEnCursoPorClienteYDireccion(cliente As String, contacto As String, direccion As String) As String
        Return $"EnviosAgencias/EnCursoPorClienteYDireccion?cliente={Uri.EscapeDataString(If(cliente, "").Trim())}&contacto={Uri.EscapeDataString(If(contacto, "").Trim())}&direccion={Uri.EscapeDataString(If(direccion, ""))}"
    End Function

    ' ===== Nesto#340 (Agencias, slice A4.1): cerrar el envío y contabilizar su reembolso =====
    ' El servidor hace las dos cosas en una transacción (POST .../ConfirmarTramitacion) y estampa el
    ' usuario del asiento desde el JWT.
    '
    ' Se rodó detrás del parámetro de usuario TramitarEnvioPorApi (protocolo de pies de plomo del
    ' 20/08/26). Estuvo en "API" para (defecto) desde el 25/08 y el piloto se cerró el 31/08 con los
    ' tres envíos con reembolso verificados en la base de datos, así que el camino de Entity
    ' Framework llevaba diez días sin ejecutarse: se retira junto con la bandera.

    Public Function TramitarEnvio(envio As EnviosAgencia, Optional yaEstaAqui As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As String Implements IAgenciaService.TramitarEnvio
        Return TramitarEnvioPorApi(envio, yaEstaAqui, confirmarRutaAjena)
    End Function

    Friend Shared Function RutaConfirmarTramitacion(numeroEnvio As Integer, yaEstaAqui As Boolean, Optional avisaRutaAjena As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As String
        Dim ruta As String = ConYaEstaAqui($"EnviosAgencias/{numeroEnvio}/ConfirmarTramitacion", yaEstaAqui)
        Return ConParametro(ConParametro(ruta, "avisaRutaAjena", avisaRutaAjena), "confirmarRutaAjena", confirmarRutaAjena) ' Sugerencia 1773
    End Function

    ''' <summary>
    ''' Cierra el envío en el servidor. Devuelve el mismo tipo de mensaje que el camino antiguo
    ''' porque el ViewModel decide por su contenido (busca la palabra "Error").
    ''' </summary>
    Private Function TramitarEnvioPorApi(envio As EnviosAgencia, yaEstaAqui As Boolean, confirmarRutaAjena As Boolean) As String
        Try
            Return Task.Run(Async Function() As Task(Of String)
                                Using client As HttpClient = _clienteApiFactory.Crear()
                                    If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
                                    End If
                                    Dim response As HttpResponseMessage = Await client.PostAsync(
                                        RutaConfirmarTramitacion(envio.Numero, yaEstaAqui,
                                            avisaRutaAjena:=envio.Agencia = Constantes.Agencias.AGENCIA_REPARTO_PROPIO, confirmarRutaAjena:=confirmarRutaAjena), New StringContent(String.Empty, Encoding.UTF8, "application/json"))
                                    Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                                    If Not response.IsSuccessStatusCode Then
                                        Dim esperandoCaja = EsperandoCajaException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                                        If esperandoCaja IsNot Nothing Then
                                            Throw esperandoCaja
                                        End If
                                        Dim rutaAjena = RepartoPropioRutaAjenaException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                                        If rutaAjena IsNot Nothing Then
                                            Throw rutaAjena
                                        End If
                                        Throw New Exception(cuerpo)
                                    End If
                                    Dim resultado = JsonConvert.DeserializeObject(Of ResultadoTramitacionEnvioModel)(cuerpo)
                                    ' El servidor ya ha cambiado estado y fechas: se reflejan en la
                                    ' entidad que el ViewModel tiene en la mano para no recargar.
                                    envio.Estado = Constantes.Agencias.ESTADO_TRAMITADO_ENVIO
                                    envio.Fecha = Today
                                    envio.FechaEntrega = Today.AddDays(1)
                                    Return resultado.Mensaje
                                End Using
                            End Function).GetAwaiter().GetResult()
        Catch ex As EsperandoCajaException
            ' NestoAPI#870: no es un error (el envío no se ha tocado): quien tramita decide si la caja ya está aquí o lo salta.
            Throw
        Catch ex As RepartoPropioRutaAjenaException
            ' Sugerencia 1773: tampoco: quien tramita pregunta si se sigue.
            Throw
        Catch ex As Exception
            ' Nesto#448: aqui la excepcion se convierte en TEXTO de retorno, asi que el Catch del
            ' ViewModel no llega a verla y su registro en ELMAH nunca se ejecuta. Si no se registra
            ' aqui, el fallo se queda SOLO en el dialogo que ve el usuario.
            ' Paso el 28/08/2026: el error del Limit1 solo constaba por el lado del servidor.
            Dim unused = RegistrarErrorEnElmah(ex, "AgenciaService.TramitarEnvioPorApi")
            Return $"Error al tramitar pedido {envio.Pedido}: {ex.Message}"
        End Try
    End Function

    ' Best-effort: registrar el error nunca puede romper el flujo ni tapar el error de verdad.
    Private Shared Async Function RegistrarErrorEnElmah(ex As Exception, contexto As String) As Task
        Try
            Dim servicioErrores = Nesto.Infrastructure.Contracts.Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)()
            If servicioErrores IsNot Nothing Then
                Await servicioErrores.RegistrarErrorAsync(ex, contexto)
            End If
        Catch
            ' Si falla el registro, se ignora.
        End Try
    End Function


    Public Async Function EnviarCorreoEntregaAgencia(envioActual As EnvioAgenciaWrapper) As Task Implements IAgenciaService.EnviarCorreoEntregaAgencia
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try

                ' Carlos 21/11/24: Agregar autenticación
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim response As HttpResponseMessage
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(envioActual), Encoding.UTF8, "application/json")
                response = Await client.PostAsync("EnviosAgencias/EnviarCorreoEntregaAgencia", content)
            Catch ex As Exception
                Throw ex
            End Try
        End Using
    End Function

    ''' <summary>
    ''' Nesto#340 (slice A3): lo contesta el servidor. Ver LeerSituacionLineas.
    ''' </summary>
    Public Function EsTodoElPedidoOnline(empresa As String, pedido As Integer) As Boolean Implements IAgenciaService.EsTodoElPedidoOnline
        Return LeerSituacionLineas(empresa, pedido).EsTodoOnline
    End Function

    Public Async Function GuardarLlamadaAgencia(respuesta As RespuestaAgencia) As Task Implements IAgenciaService.GuardarLlamadaAgencia
        respuesta.Usuario = configuracion.usuario
        Using client As HttpClient = _clienteApiFactory.Crear()
            Try

                ' Carlos 21/11/24: Agregar autenticación
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If

                Dim response As HttpResponseMessage
                Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(respuesta), Encoding.UTF8, "application/json")
                response = Await client.PostAsync("AgenciasLlamadasWeb", content)
            Catch ex As Exception
                Throw ex
            End Try
        End Using
    End Function


    Friend Shared Function RutaTramitarRemoto(numeroEnvio As Integer, yaEstaAqui As Boolean, Optional avisaRutaAjena As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As String
        Dim ruta As String = ConYaEstaAqui($"EnviosAgencias/{numeroEnvio}/Tramitar", yaEstaAqui)
        Return ConParametro(ConParametro(ruta, "avisaRutaAjena", avisaRutaAjena), "confirmarRutaAjena", confirmarRutaAjena) ' Sugerencia 1773
    End Function

    Public Async Function TramitarEnvioRemoto(numeroEnvio As Integer, Optional yaEstaAqui As Boolean = False, Optional avisaRutaAjena As Boolean = False, Optional confirmarRutaAjena As Boolean = False) As Task(Of TramitarEnvioResultadoDto) Implements IAgenciaService.TramitarEnvioRemoto
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            ' El cuerpo va vacío: el envío ya existe (lo identifica la ruta); el servidor lo tramita.
            Dim content As HttpContent = New StringContent(String.Empty, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RutaTramitarRemoto(numeroEnvio, yaEstaAqui, avisaRutaAjena, confirmarRutaAjena), content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                ' NestoAPI#870: reenvío cuya caja no ha vuelto (no se ha registrado nada en la agencia)
                Dim esperandoCaja = EsperandoCajaException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                If esperandoCaja IsNot Nothing Then
                    Throw esperandoCaja
                End If
                ' Sugerencia 1773: Reparto propio con un pedido de otra ruta (no se ha tramitado nada)
                Dim rutaAjena = RepartoPropioRutaAjenaException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                If rutaAjena IsNot Nothing Then
                    Throw rutaAjena
                End If
                Throw New Exception(MensajeErrorTramitacion(CInt(response.StatusCode), cuerpo))
            End If

            Return JsonConvert.DeserializeObject(Of TramitarEnvioResultadoDto)(cuerpo)
        End Using
    End Function

    Public Async Function AnularEnvioRemoto(numeroEnvio As Integer) As Task Implements IAgenciaService.AnularEnvioRemoto
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            ' Cuerpo vacío: el envío lo identifica la ruta. API primero, BD después: si la agencia
            ' rechaza, el servidor no toca nada y aquí lanzamos con SU motivo tal cual.
            Dim content As HttpContent = New StringContent(String.Empty, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"EnviosAgencias/{numeroEnvio}/Anular", content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                LanzarSiRepartoPropioBloqueado(CInt(response.StatusCode), cuerpo) ' Carlos 20/11/26
                Throw New Exception(MensajeErrorAnulacion(CInt(response.StatusCode), cuerpo))
            End If
        End Using
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A4.2): la recepción del retorno la estampa el servidor
    ''' (POST EnviosAgencias/{n}/RecibirRetorno); antes era un UPDATE por Entity Framework en
    ''' AgenciasViewModel.OnRecibirRetorno. Devuelve la fecha que ha quedado grabada. Si el servidor
    ''' rechaza (retorno ya recibido por otra sesión, envío inexistente) lanza con SU motivo tal cual.
    ''' </summary>
    Public Async Function RecibirRetorno(numeroEnvio As Integer) As Task(Of Date) Implements IAgenciaService.RecibirRetorno
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(String.Empty, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RutaRecibirRetorno(numeroEnvio), content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"NestoAPI rechazó la recepción del retorno ({CInt(response.StatusCode)}): {cuerpo}")
            End If

            Return JsonConvert.DeserializeObject(Of RetornoRecibidoDto)(cuerpo).FechaRetornoRecibido
        End Using
    End Function

    ''' <summary>Ruta aparte para fijar en un test el contrato con el endpoint.</summary>
    Friend Shared Function RutaRecibirRetorno(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}/RecibirRetorno"
    End Function

    ''' <summary>
    ''' NestoAPI#676: da por cerrado un envío incidentado que la agencia nunca cerró. El servidor lo pasa a Entregado
    ''' («cerrado a mano»), lo apunta en la historia con el usuario del token y el motivo. Si lo rechaza, lanza con SU texto.
    ''' </summary>
    Public Async Function DarPorCerradoEnvio(numeroEnvio As Integer, motivo As String) As Task Implements IAgenciaService.DarPorCerradoEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(CuerpoDarPorCerrado(motivo), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RutaDarPorCerrado(numeroEnvio), content)

            If Not response.IsSuccessStatusCode Then
                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                ' Carlos 20/11/26: un envío del reparto propio no se da por cerrado (CIERRE_NO_PERMITIDO / EN_FURGONETA)
                LanzarSiRepartoPropioBloqueado(CInt(response.StatusCode), cuerpo)
                Throw New Exception(TextoErrorOperacion(CInt(response.StatusCode), cuerpo, "NestoAPI no ha dado por cerrado el envío"))
            End If
        End Using
    End Function

    ''' <summary>Carlos 20/11/26: el mismo servicio que usa la pestaña «Entrega» del pedido (una sola forma de añadir la nota).</summary>
    Public Function AnadirNotaEnvio(numeroEnvio As Integer, texto As String) As Task(Of ControlesUsuario.Services.NotaEnvioModel) Implements IAgenciaService.AnadirNotaEnvio
        Return New ControlesUsuario.Services.ServicioNotasEnvio(_clienteApiFactory).Anadir(numeroEnvio, texto)
    End Function

    ''' <summary>Carlos 20/11/26: el mismo servicio que usan la pestaña «Entrega» del pedido y las recogidas no recogidas.</summary>
    Public Function AnularRecogida(pedido As Integer, motivo As String) As Task(Of ControlesUsuario.Services.AnulacionRecogidaModel) Implements IAgenciaService.AnularRecogida
        Return New ControlesUsuario.Services.ServicioRecogidasReparto(_clienteApiFactory).Anular(pedido, motivo)
    End Function

    ''' <summary>Sugerencia 1560 (02/12/26): la llamada vive en ControlesUsuario (ServicioEntregaOficinaReparto); aquí solo se delega.</summary>
    Public Function DarPorEntregadoReparto(envioId As Integer, peticion As ControlesUsuario.Services.PeticionDarPorEntregadoReparto) As Task(Of ControlesUsuario.Services.EstadoEnvioRepartoModel) Implements IAgenciaService.DarPorEntregadoReparto
        Return New ControlesUsuario.Services.ServicioEntregaOficinaReparto(_clienteApiFactory).DarPorEntregado(envioId, peticion)
    End Function

    ' ===== NestoAPI#699 (corte 2): devueltos, «volver a enviar» y «abonar» =====

    ' Sugerencia 1356: las llamadas viven en ControlesUsuario.Services.ServicioEnviosDevueltos (las usa también el detalle del
    ' pedido); aquí solo se delega.
    Private Function ServicioDevueltos() As ServicioEnviosDevueltos
        Return New ServicioEnviosDevueltos(_clienteApiFactory)
    End Function

    Friend Shared Function RutaDevueltos(empresa As String) As String
        Return ServicioEnviosDevueltos.RutaDevueltos(empresa)
    End Function

    Friend Shared Function RutaReenviar(numeroEnvio As Integer) As String
        Return ServicioEnviosDevueltos.RutaReenviar(numeroEnvio)
    End Function

    Friend Shared Function RutaAbonarDevuelto(numeroEnvio As Integer) As String
        Return ServicioEnviosDevueltos.RutaAbonar(numeroEnvio)
    End Function

    Friend Shared Function CuerpoReenviar(peticion As ReenvioEnvioPeticion) As String
        Return ServicioEnviosDevueltos.CuerpoReenviar(peticion)
    End Function

    ''' <summary>
    ''' El texto de un error de la API para el usuario: el «Message» del JSON ({"Message": "..."} de BadRequest), la cadena
    ''' si viene una cadena JSON (los 409 de Content(Conflict, texto)) o, si no, el cuerpo tal cual.
    ''' </summary>
    Friend Shared Function MensajeErrorApi(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return String.Empty
        End If
        Try
            Dim token = Newtonsoft.Json.Linq.JToken.Parse(cuerpo)
            If token.Type = Newtonsoft.Json.Linq.JTokenType.String Then
                Return CStr(token)
            End If
            If token.Type = Newtonsoft.Json.Linq.JTokenType.Object Then
                Dim mensaje As String = CStr(token("Message"))
                If Not String.IsNullOrWhiteSpace(mensaje) Then
                    Return mensaje
                End If
            End If
        Catch ex As JsonException
            ' No es JSON: se enseña en bruto
        End Try
        Return cuerpo
    End Function

    ' Sugerencia 1552: en Devueltos solo lo que vuelve (devueltos e incidentados marcados «vuelve»).
    Public Function CargarListaDevueltos(empresa As String) As Task(Of List(Of EnvioDevueltoModel)) Implements IAgenciaService.CargarListaDevueltos
        Return ServicioDevueltos().CargarQueVuelven(empresa)
    End Function

    ' Envío «Perdido» por la agencia (encargo de Carlos, 17/12/26): las llamadas viven en ControlesUsuario.Services.ServicioEnviosPerdidos.
    Public ReadOnly Property EnviosPerdidos As IServicioEnviosPerdidos Implements IAgenciaService.EnviosPerdidos
        Get
            Return New ServicioEnviosPerdidos(_clienteApiFactory)
        End Get
    End Property

    Public Function CargarIncidentadosConDecision(empresa As String) As Task(Of List(Of EnvioDevueltoModel)) Implements IAgenciaService.CargarIncidentadosConDecision
        Return ServicioDevueltos().CargarIncidentadosConDecision(empresa)
    End Function

    Public Function MarcarVuelveEnvio(numeroEnvio As Integer) As Task(Of EnvioVuelveModel) Implements IAgenciaService.MarcarVuelveEnvio
        Return ServicioDevueltos().MarcarVuelve(numeroEnvio)
    End Function

    Public Function QuitarVuelveEnvio(numeroEnvio As Integer) As Task(Of EnvioVuelveModel) Implements IAgenciaService.QuitarVuelveEnvio
        Return ServicioDevueltos().QuitarVuelve(numeroEnvio)
    End Function

    Friend Shared Function RutaHaVuelto(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}/HaVuelto"
    End Function

    ''' <summary>
    ''' NestoAPI#870: «Ya está aquí»: la caja del envío devuelto/incidentado ha vuelto a Algete (POST api/EnviosAgencias/{id}/
    ''' HaVuelto, sin cuerpo; idempotente). Lanza con el «Message» de la API tal cual (404/409/503).
    ''' </summary>
    Public Function MarcarHaVuelto(numeroEnvio As Integer, Optional imprimirEtiqueta As Boolean = True) As Task(Of EnvioHaVueltoModel) Implements IAgenciaService.MarcarHaVuelto
        ' Incidencia 1680: con un reenvío de GLS no se pide la etiqueta (su etiqueta sale al tramitarlo)
        Return PostHaVuelto(If(imprimirEtiqueta, RutaHaVueltoImprimiendoEtiqueta(numeroEnvio), RutaHaVuelto(numeroEnvio)), String.Empty)
    End Function

    ''' <summary>
    ''' Circuito de devoluciones (NestoAPI, 02/12/26): «ha vuelto» pidiendo que, si la caja es de un reenvío que espera su etiqueta, la API
    ''' la tramite e imprima ya (en la impresora de etiquetas del usuario para esa agencia; si no puede, lo dice en MotivoSinEtiqueta).
    ''' </summary>
    Friend Shared Function RutaHaVueltoImprimiendoEtiqueta(numeroEnvio As Integer) As String
        Return RutaHaVuelto(numeroEnvio) & "?imprimirEtiqueta=true"
    End Function

    ''' <summary>Sugerencia 1329: la ruta de la lectura (la misma que usa Ariadna en Entradas › F6).</summary>
    Friend Const RUTA_HA_VUELTO_POR_LECTURA As String = "EnviosAgencias/HaVuelto"

    ''' <summary>
    ''' Sugerencia 1329: el cuerpo de la lectura, {"Codigo": "...", "ImprimirEtiqueta": true} (LecturaHaVueltoDTO de NestoAPI), sin espacios
    ''' alrededor. Circuito de devoluciones: con ImprimirEtiqueta, la etiqueta del reenvío que esperaba la caja sale ya.
    ''' </summary>
    Friend Shared Function CuerpoHaVueltoPorLectura(codigo As String, Optional imprimirEtiqueta As Boolean = True) As String
        Return JsonConvert.SerializeObject(New With {Key .Codigo = If(codigo, String.Empty).Trim(), Key .ImprimirEtiqueta = imprimirEtiqueta})
    End Function

    ''' <summary>
    ''' Sugerencia 1329: la caja de lectura de Agencias › Devueltos: código de barras de la etiqueta o número de envío
    ''' (POST api/EnviosAgencias/HaVuelto). Idempotente. Lanza con el «Message» de la API tal cual (400/404/409/503).
    ''' </summary>
    Public Function MarcarHaVueltoPorLectura(codigo As String, Optional imprimirEtiqueta As Boolean = True) As Task(Of EnvioHaVueltoModel) Implements IAgenciaService.MarcarHaVueltoPorLectura
        Return PostHaVuelto(RUTA_HA_VUELTO_POR_LECTURA, CuerpoHaVueltoPorLectura(codigo, imprimirEtiqueta))
    End Function

    Private Async Function PostHaVuelto(ruta As String, cuerpoPeticion As String) As Task(Of EnvioHaVueltoModel)
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim content As HttpContent = New StringContent(cuerpoPeticion, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(ruta, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MensajeErrorApi(cuerpo))
            End If
            Return JsonConvert.DeserializeObject(Of EnvioHaVueltoModel)(cuerpo)
        End Using
    End Function

    Public Function ReenviarEnvioDevuelto(numeroEnvio As Integer, peticion As ReenvioEnvioPeticion) As Task(Of DecisionReenvioModel) Implements IAgenciaService.ReenviarEnvioDevuelto
        Return ServicioDevueltos().Reenviar(numeroEnvio, peticion)
    End Function

    Public Function AbonarEnvioDevuelto(numeroEnvio As Integer) As Task(Of DecisionReenvioModel) Implements IAgenciaService.AbonarEnvioDevuelto
        Return ServicioDevueltos().Abonar(numeroEnvio)
    End Function

    ' Circuito de devoluciones (NestoAPI, 02/12/26): las llamadas viven en ControlesUsuario.Services.ServicioEnviosDevueltos.
    Public Function ApuntarAbonoHechoDevuelto(numeroEnvio As Integer, peticion As AbonoHechoEnvioPeticion) As Task(Of EstadoAbonoEnvioModel) Implements IAgenciaService.ApuntarAbonoHechoDevuelto
        Return ServicioDevueltos().ApuntarAbonoHecho(numeroEnvio, peticion)
    End Function

    Public Function NoProcedeAbonarDevuelto(numeroEnvio As Integer, motivo As String) As Task(Of EstadoAbonoEnvioModel) Implements IAgenciaService.NoProcedeAbonarDevuelto
        Return ServicioDevueltos().NoProcedeAbonar(numeroEnvio, motivo)
    End Function

    Public Function CambiarDecisionDevuelto(numeroEnvio As Integer, peticion As CambiarDecisionEnvioPeticion) As Task(Of CambioDecisionEnvioModel) Implements IAgenciaService.CambiarDecisionDevuelto
        Return ServicioDevueltos().CambiarDecision(numeroEnvio, peticion)
    End Function

    ' ===== Nesto#571 (NestoAPI#739): prueba de entrega; desde el 10/11/26 de cualquier agencia por el endpoint único =====

    Public Function LeerPruebaEntrega(numeroEnvio As Integer) As Task(Of ControlesUsuario.Services.PruebaEntregaEnvio) Implements IAgenciaService.LeerPruebaEntrega
        ' El mismo servicio que usa el detalle del pedido: una sola forma de pedirla.
        Return New ControlesUsuario.Services.ServicioPruebaEntregaEnvios(_clienteApiFactory).Leer(numeroEnvio)
    End Function

    Public Function LeerSeguimiento(numeroEnvio As Integer) As Task(Of ControlesUsuario.Services.SeguimientoEnvio) Implements IAgenciaService.LeerSeguimiento
        ' Novedad 1743: el mismo servicio que usa el detalle del pedido: una sola forma de pedirlo.
        Return New ControlesUsuario.Services.ServicioSeguimientoEnvios(_clienteApiFactory).Leer(numeroEnvio)
    End Function

    ''' <summary>Nesto#573 (NestoAPI#748): ruta del enlace de seguimiento de un envío.</summary>
    Friend Shared Function RutaEnlaceSeguimiento(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}/EnlaceSeguimiento"
    End Function

    ''' <summary>Nesto#573: la Url de la respuesta { Numero, Url }; Nothing si viene vacía o sin cuerpo.</summary>
    Friend Shared Function EnlaceSeguimientoDeRespuesta(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Dim respuesta = JsonConvert.DeserializeObject(Of EnlaceSeguimientoEnvioDto)(cuerpo)
        Return If(respuesta Is Nothing OrElse String.IsNullOrWhiteSpace(respuesta.Url), Nothing, respuesta.Url.Trim())
    End Function

    Public Async Function PuedeBorrarPendiente(numeroEnvio As Integer) As Task(Of PuedeBorrarPendienteModel) Implements IAgenciaService.PuedeBorrarPendiente
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Return Nothing
                End If
                Dim response As HttpResponseMessage = Await client.GetAsync($"EnviosAgencias/{numeroEnvio}/PuedeBorrarPendiente")
                If Not response.IsSuccessStatusCode OrElse response.Content Is Nothing Then
                    Return Nothing
                End If
                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                Return If(String.IsNullOrWhiteSpace(cuerpo), Nothing, JsonConvert.DeserializeObject(Of PuedeBorrarPendienteModel)(cuerpo))
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Public Async Function LeerEnlaceSeguimiento(numeroEnvio As Integer) As Task(Of String) Implements IAgenciaService.LeerEnlaceSeguimiento
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync(RutaEnlaceSeguimiento(numeroEnvio))
            If response.StatusCode = Net.HttpStatusCode.NotFound Then
                Return Nothing
            End If
            Dim cuerpo As String = If(response.Content Is Nothing, String.Empty, Await response.Content.ReadAsStringAsync())
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"NestoAPI no ha devuelto el enlace de seguimiento ({CInt(response.StatusCode)}): {cuerpo}")
            End If
            Return EnlaceSeguimientoDeRespuesta(cuerpo)
        End Using
    End Function

    ' ===== Nesto#625 (NestoAPI#726): gestión en tránsito de los envíos (hoy solo CTT) =====

    Friend Const GESTION_GESTIONES As String = "Gestiones"
    Friend Const GESTION_PARAR_EN_VUELO As String = "PararEnVuelo"
    Friend Const GESTION_RETORNO As String = "Retorno"
    Friend Const GESTION_FECHA_ENTREGA As String = "FechaEntrega"
    Friend Const GESTION_DIRECCION_ENTREGA As String = "DireccionEntrega"

    Friend Shared Function RutaGestionEnvio(numeroEnvio As Integer, operacion As String) As String
        Return $"EnviosAgencias/{numeroEnvio}/{operacion}"
    End Function

    ''' <summary>El cuerpo de FechaEntrega: { "Fecha": "yyyy-MM-dd" } (sin hora ni zona).</summary>
    Friend Shared Function CuerpoFechaEntrega(fecha As Date) As String
        Return JsonConvert.SerializeObject(New FechaEntregaEnvioPeticion With {
            .Fecha = fecha.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
        })
    End Function

    ''' <summary>El error de una gestión: en un 400 el mensaje de la API tal cual; si no, con el código.</summary>
    Friend Shared Function MensajeErrorGestion(codigoHttp As Integer, cuerpo As String) As String
        Dim mensaje As String = MensajeErrorApi(cuerpo)
        If codigoHttp = 400 AndAlso Not String.IsNullOrWhiteSpace(mensaje) Then
            Return mensaje
        End If
        If codigoHttp = 404 Then
            Return "El envío no existe."
        End If
        Return $"NestoAPI ha devuelto un error ({codigoHttp}): {mensaje}"
    End Function

    Public Async Function LeerGestionesEnvio(numeroEnvio As Integer) As Task(Of GestionesEnvioDto) Implements IAgenciaService.LeerGestionesEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync(RutaGestionEnvio(numeroEnvio, GESTION_GESTIONES))
            Dim cuerpo As String = If(response.Content Is Nothing, String.Empty, Await response.Content.ReadAsStringAsync())
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MensajeErrorGestion(CInt(response.StatusCode), cuerpo))
            End If
            Return If(JsonConvert.DeserializeObject(Of GestionesEnvioDto)(cuerpo), GestionesEnvioDto.Ninguna)
        End Using
    End Function

    Private Async Function PostGestion(Of T)(numeroEnvio As Integer, operacion As String, cuerpoJson As String) As Task(Of T)
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim content As HttpContent = New StringContent(If(cuerpoJson, String.Empty), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RutaGestionEnvio(numeroEnvio, operacion), content)
            Dim cuerpo As String = If(response.Content Is Nothing, String.Empty, Await response.Content.ReadAsStringAsync())
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MensajeErrorGestion(CInt(response.StatusCode), cuerpo))
            End If
            If String.IsNullOrWhiteSpace(cuerpo) Then
                Return Nothing
            End If
            Return JsonConvert.DeserializeObject(Of T)(cuerpo)
        End Using
    End Function

    Public Function PararEnVueloEnvio(numeroEnvio As Integer) As Task(Of MensajeGestionEnvioDto) Implements IAgenciaService.PararEnVueloEnvio
        Return PostGestion(Of MensajeGestionEnvioDto)(numeroEnvio, GESTION_PARAR_EN_VUELO, String.Empty)
    End Function

    Public Function CrearRetornoEnvio(numeroEnvio As Integer) As Task(Of RetornoEnvioDto) Implements IAgenciaService.CrearRetornoEnvio
        Return PostGestion(Of RetornoEnvioDto)(numeroEnvio, GESTION_RETORNO, String.Empty)
    End Function

    Public Function CambiarFechaEntregaEnvio(numeroEnvio As Integer, fecha As Date) As Task(Of MensajeGestionEnvioDto) Implements IAgenciaService.CambiarFechaEntregaEnvio
        Return PostGestion(Of MensajeGestionEnvioDto)(numeroEnvio, GESTION_FECHA_ENTREGA, CuerpoFechaEntrega(fecha))
    End Function

    Public Function CambiarDireccionEntregaEnvio(numeroEnvio As Integer, direccion As DireccionEntregaEnvioPeticion) As Task(Of MensajeGestionEnvioDto) Implements IAgenciaService.CambiarDireccionEntregaEnvio
        Return PostGestion(Of MensajeGestionEnvioDto)(numeroEnvio, GESTION_DIRECCION_ENTREGA, JsonConvert.SerializeObject(direccion))
    End Function

    ' ===== NestoAPI#552 (fase 4): GLS por la API (Tramitar todos y etiqueta) =====

    Friend Const RUTA_TRAMITAR_TODOS As String = "EnviosAgencias/TramitarTodos"

    ''' <summary>Tramitar todos puede tardar (una llamada a GLS por envío): más margen que los 100 s por defecto.</summary>
    Friend Shared ReadOnly ESPERA_TRAMITAR_TODOS As TimeSpan = TimeSpan.FromMinutes(5)

    Public Async Function TramitarEnviosGls(numeros As List(Of Integer), agencia As Integer) As Task(Of ResultadoTramitarEnviosGlsDto) Implements IAgenciaService.TramitarEnviosGls
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            client.Timeout = ESPERA_TRAMITAR_TODOS

            Dim content As HttpContent = New StringContent(CuerpoTramitarTodos(numeros, agencia), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RUTA_TRAMITAR_TODOS, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"NestoAPI no ha tramitado los envíos de GLS ({CInt(response.StatusCode)}): {cuerpo}")
            End If
            Return If(JsonConvert.DeserializeObject(Of ResultadoTramitarEnviosGlsDto)(cuerpo), New ResultadoTramitarEnviosGlsDto())
        End Using
    End Function

    ''' <summary>
    ''' NestoAPI#552 (fase 4): el cuerpo aparte para fijar en un test el contrato con el endpoint. Fase 5: la agencia 1 (GLS) o
    ''' la 5 (GLS de la empresa espejo).
    ''' </summary>
    Friend Shared Function CuerpoTramitarTodos(numeros As List(Of Integer), agencia As Integer) As String
        Return JsonConvert.SerializeObject(New TramitarEnviosGlsDto With {.Agencia = agencia, .Envios = numeros})
    End Function

    Friend Shared Function RutaEtiquetaGls(numeroEnvio As Integer, Optional yaEstaAqui As Boolean = False) As String
        Return ConYaEstaAqui($"EnviosAgencias/{numeroEnvio}/EtiquetaZpl", yaEstaAqui)
    End Function

    Public Async Function LeerEtiquetaGls(numeroEnvio As Integer, Optional yaEstaAqui As Boolean = False) As Task(Of EtiquetaEnvioGlsDto) Implements IAgenciaService.LeerEtiquetaGls
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync(RutaEtiquetaGls(numeroEnvio, yaEstaAqui))
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim esperandoCaja = EsperandoCajaException.DesdeRespuesta(CInt(response.StatusCode), cuerpo)
                If esperandoCaja IsNot Nothing Then
                    Throw esperandoCaja
                End If
                Throw New Exception($"NestoAPI no ha dado la etiqueta de GLS del envío {numeroEnvio} ({CInt(response.StatusCode)}): {cuerpo}")
            End If
            Return JsonConvert.DeserializeObject(Of EtiquetaEnvioGlsDto)(cuerpo)
        End Using
    End Function

    ''' <summary>NestoAPI#676: ruta y cuerpo aparte para fijar en un test el contrato con el endpoint.</summary>
    Friend Shared Function RutaDarPorCerrado(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}/DarPorCerrado"
    End Function

    Friend Shared Function CuerpoDarPorCerrado(motivo As String) As String
        Return JsonConvert.SerializeObject(New With {.Motivo = motivo})
    End Function

    ''' <summary>
    ''' Nesto#415 / Nesto#340 (Agencias, slice A4.3): el pago de reembolsos lo contabiliza el
    ''' servidor (POST EnviosAgencias/PagarReembolsos) con el usuario del JWT; antes lo hacía
    ''' AgenciasViewModel.OnContabilizarReembolso por Entity Framework. Si el servidor rechaza
    ''' (400 con el motivo: envío ya pagado, cliente inexistente...) lanza con SU texto tal cual.
    ''' </summary>
    Public Async Function PagarReembolsos(datos As PagoReembolsosDto) As Task(Of ResultadoPagoReembolsosDto) Implements IAgenciaService.PagarReembolsos
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(datos), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RUTA_PAGAR_REEMBOLSOS, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"NestoAPI rechazó el pago de reembolsos ({CInt(response.StatusCode)}): {cuerpo}")
            End If

            Return JsonConvert.DeserializeObject(Of ResultadoPagoReembolsosDto)(cuerpo)
        End Using
    End Function

    Friend Const RUTA_PAGAR_REEMBOLSOS As String = "EnviosAgencias/PagarReembolsos"

    ''' <summary>
    ''' NestoAPI#595 (slice 2): el servidor crea el envío del pedido (POST api/EnviosAgencias/DesdePedido). No lanza por
    ''' los códigos del contrato: 200 = Creado, 409 = ConPendientes (lo que hay que preguntar), 400/404 = Rechazado con el
    ''' código y el motivo del servidor. Cualquier otro código (500, 401...) lanza con el cuerpo, como el resto del servicio.
    ''' </summary>
    Public Async Function CrearEnvioDesdePedido(peticion As CrearEnvioDesdePedidoDto) As Task(Of ResultadoEnvioDesdePedidoModel) Implements IAgenciaService.CrearEnvioDesdePedido
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(peticion), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RUTA_ENVIO_DESDE_PEDIDO, content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            Return InterpretarRespuestaEnvioDesdePedido(CInt(response.StatusCode), cuerpo)
        End Using
    End Function

    Friend Const RUTA_ENVIO_DESDE_PEDIDO As String = "EnviosAgencias/DesdePedido"

    ''' <summary>NestoAPI#595 (slice 2): la respuesta de DesdePedido según su código HTTP. Aparte para probarla sin servidor.</summary>
    Friend Shared Function InterpretarRespuestaEnvioDesdePedido(codigoHttp As Integer, cuerpo As String) As ResultadoEnvioDesdePedidoModel
        Select Case codigoHttp
            Case 200
                Return New ResultadoEnvioDesdePedidoModel With {
                    .Estado = EstadoEnvioDesdePedido.Creado,
                    .Creado = JsonConvert.DeserializeObject(Of EnvioDesdePedidoDto)(cuerpo)
                }
            Case 409
                ' NestoAPI#847: el pedido ya tiene su envío del reparto propio: se reimprime ese
                Dim repetido = EnvioRepartoPropioRepetidoException.DesdeRespuesta(codigoHttp, cuerpo)
                If repetido IsNot Nothing Then
                    Throw repetido
                End If
                ' NestoAPI#870: por si la API también para aquí el pendiente de un reenvío cuya caja no ha vuelto (su texto, tal cual)
                Dim esperandoCaja = EsperandoCajaException.DesdeRespuesta(codigoHttp, cuerpo)
                If esperandoCaja IsNot Nothing Then
                    Throw esperandoCaja
                End If
                Dim conflicto =JsonConvert.DeserializeObject(Of ConflictoEnvioDesdePedidoDto)(cuerpo)
                Return New ResultadoEnvioDesdePedidoModel With {
                    .Estado = EstadoEnvioDesdePedido.ConPendientes,
                    .Pendientes = If(conflicto?.Pendientes, New List(Of AvisoEnvioDesdePedidoDto))
                }
            Case 400
                Dim errorServidor As ErrorEnvioDesdePedidoDto = Nothing
                Try
                    errorServidor = JsonConvert.DeserializeObject(Of ErrorEnvioDesdePedidoDto)(cuerpo)
                Catch
                    ' Un 400 de Web API (modelo inválido) no trae el contrato: se enseña el cuerpo tal cual.
                End Try
                Return New ResultadoEnvioDesdePedidoModel With {
                    .Estado = EstadoEnvioDesdePedido.Rechazado,
                    .CodigoError = errorServidor?.Codigo,
                    .MensajeError = If(String.IsNullOrWhiteSpace(errorServidor?.Message), cuerpo, errorServidor.Message)
                }
            Case 404
                Return New ResultadoEnvioDesdePedidoModel With {
                    .Estado = EstadoEnvioDesdePedido.Rechazado,
                    .CodigoError = ContratoEnvioDesdePedido.ERROR_NO_ENCONTRADO,
                    .MensajeError = "El servidor no encuentra el pedido."
                }
            Case Else
                Throw New Exception($"NestoAPI rechazó el envío del pedido ({codigoHttp}): {cuerpo}")
        End Select
    End Function

    ''' <summary>
    ''' Nesto#340 (Agencias, slice A4.4): la modificación de un envío tramitado la hace el servidor
    ''' (POST EnviosAgencias/{n}/ModificarDatos); antes eran modificarEnvio +
    ''' contabilizarModificacionReembolso del ViewModel por Entity Framework.
    ''' </summary>
    Public Async Function ModificarDatosEnvio(numeroEnvio As Integer, datos As ModificarDatosEnvioDto) As Task(Of ResultadoModificacionEnvioDto) Implements IAgenciaService.ModificarDatosEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(datos), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync(RutaModificarDatosEnvio(numeroEnvio), content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                LanzarSiRepartoPropioBloqueado(CInt(response.StatusCode), cuerpo) ' Carlos 20/11/26: el estado de un envío del reparto propio
                Throw New Exception(MensajeErrorModificacion(CInt(response.StatusCode), cuerpo, "la modificación del envío"))
            End If

            Return JsonConvert.DeserializeObject(Of ResultadoModificacionEnvioDto)(cuerpo)
        End Using
    End Function

    Friend Shared Function RutaModificarDatosEnvio(numeroEnvio As Integer) As String
        Return $"EnviosAgencias/{numeroEnvio}/ModificarDatos"
    End Function

    Public Async Function ModificarEnvioRemoto(numeroEnvio As Integer, datos As ModificarEnvioAgenciaDto) As Task(Of TramitarEnvioResultadoDto) Implements IAgenciaService.ModificarEnvioRemoto
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(datos), Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"EnviosAgencias/{numeroEnvio}/Modificar", content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                LanzarSiRepartoPropioBloqueado(CInt(response.StatusCode), cuerpo) ' Carlos 20/11/26
                Throw New Exception(MensajeErrorModificacion(CInt(response.StatusCode), cuerpo, "la modificación"))
            End If

            Return JsonConvert.DeserializeObject(Of TramitarEnvioResultadoDto)(cuerpo)
        End Using
    End Function

    Public Async Function ActualizarSeguimientoEnvio(numeroEnvio As Integer) As Task(Of SeguimientoActualizadoDto) Implements IAgenciaService.ActualizarSeguimientoEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()

            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización contra NestoAPI.")
            End If

            ' Cuerpo vacío: el envío lo identifica la ruta; el servidor consulta su seguimiento y persiste.
            Dim content As HttpContent = New StringContent(String.Empty, Encoding.UTF8, "application/json")
            Dim response As HttpResponseMessage = Await client.PostAsync($"EnviosAgencias/{numeroEnvio}/ActualizarSeguimiento", content)
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()

            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MensajeErrorSeguimiento(CInt(response.StatusCode), cuerpo))
            End If

            Return JsonConvert.DeserializeObject(Of SeguimientoActualizadoDto)(cuerpo)
        End Using
    End Function

    ''' <summary>NestoAPI#602: código con el que la API dice que la agencia ha cortado las consultas por cupo (429).</summary>
    Friend Const CODIGO_CUPO_AGENCIA_AGOTADO As String = "CUPO_AGENCIA_AGOTADO"

    ''' <summary>
    ''' NestoAPI#602: el texto del error de «Actualizar estado». Si la agencia ha cortado por cupo, la API ya manda un mensaje
    ''' para el usuario («CTT limita las consultas…; vuelve a intentarlo en N minutos») y se enseña tal cual; si no, como
    ''' siempre, con el código HTTP y el cuerpo.
    ''' </summary>
    Friend Shared Function MensajeErrorSeguimiento(codigoHttp As Integer, cuerpo As String) As String
        Return If(MensajeDeLaApiConCodigo(cuerpo, CODIGO_CUPO_AGENCIA_AGOTADO),
                  $"No se pudo actualizar el seguimiento ({codigoHttp}): {cuerpo}")
    End Function

    ''' <summary>Sugerencia 507: código con el que la API dice que la agencia no responde (HTTP 5xx, timeout, sin conexión).</summary>
    Friend Const CODIGO_AGENCIA_NO_RESPONDE As String = "AGENCIA_NO_RESPONDE"

    ''' <summary>
    ''' Sugerencia 507 (Alfredo, 06/10/26): el texto del error al tramitar o reimprimir la etiqueta de una agencia de
    ''' plataforma (CTT, Innovatrans). Si la agencia no responde, la API ya manda un mensaje para el usuario («CTT no
    ''' responde ahora mismo… sácalo por GLS») y se enseña tal cual, en vez de «HTTP 500» y el JSON de la agencia; si no,
    ''' como siempre, con el código HTTP y el cuerpo.
    ''' </summary>
    Friend Shared Function MensajeErrorTramitacion(codigoHttp As Integer, cuerpo As String) As String
        Return MensajeErrorOperacionAgencia(codigoHttp, cuerpo, "la tramitación")
    End Function

    ''' <summary>
    ''' Sugerencia 507 (13/10/26): como <see cref="MensajeErrorTramitacion"/>, al anular en la agencia un envío ya
    ''' registrado. Si la agencia no responde, el mensaje de la API; si no, como siempre.
    ''' </summary>
    Friend Shared Function MensajeErrorAnulacion(codigoHttp As Integer, cuerpo As String) As String
        ' Novedades 1162: el 409 del reparto propio ya es un texto para el usuario («ya está cargado en la furgoneta…»): tal cual
        If codigoHttp = 409 Then
            Dim motivo As String = TextoDeLaApi(cuerpo)
            If Not String.IsNullOrWhiteSpace(motivo) Then
                Return motivo
            End If
        End If
        Return MensajeErrorOperacionAgencia(codigoHttp, cuerpo, "la anulación")
    End Function

    ''' <summary>El texto de una respuesta que es una cadena JSON («"…"») o un error con «Message»; el cuerpo tal cual si no es JSON.</summary>
    Private Shared Function TextoDeLaApi(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim token = Newtonsoft.Json.Linq.JToken.Parse(cuerpo)
            If token.Type = Newtonsoft.Json.Linq.JTokenType.String Then
                Return CStr(token)
            End If
            If token.Type = Newtonsoft.Json.Linq.JTokenType.Object Then
                Return CStr(token("Message"))
            End If
            Return Nothing
        Catch ex As Newtonsoft.Json.JsonException
            Return cuerpo
        End Try
    End Function

    ''' <summary>
    ''' Sugerencia 507 (13/10/26): como <see cref="MensajeErrorTramitacion"/>, al modificar en la agencia un envío ya
    ''' registrado (/Modificar, la dirección; /ModificarDatos, retorno/reembolso/servicio).
    ''' </summary>
    Friend Shared Function MensajeErrorModificacion(codigoHttp As Integer, cuerpo As String, operacion As String) As String
        Return MensajeErrorOperacionAgencia(codigoHttp, cuerpo, operacion)
    End Function

    ''' <summary>«NestoAPI rechazó {operacion} ({código}): {cuerpo}», salvo que la agencia no responda (el mensaje de la API).</summary>
    Private Shared Function MensajeErrorOperacionAgencia(codigoHttp As Integer, cuerpo As String, operacion As String) As String
        Return If(MensajeDeLaApiConCodigo(cuerpo, CODIGO_AGENCIA_NO_RESPONDE),
                  TextoErrorOperacion(codigoHttp, cuerpo, $"NestoAPI rechazó {operacion}"))
    End Function

    ''' <summary>
    ''' Carlos 20/11/26: el punto común de los errores de las acciones sobre un envío. Un 400/403/404/409 que trae un JSON con
    ''' «Message» es un texto pensado para el usuario y se enseña SOLO ese texto; lo demás (5xx, sin JSON, sin Message, una cadena
    ''' JSON suelta) como siempre: «{prefijo} ({código}): {cuerpo}», para que no se pierda el detalle.
    ''' </summary>
    Friend Shared Function TextoErrorOperacion(codigoHttp As Integer, cuerpo As String, prefijo As String) As String
        If codigoHttp = 400 OrElse codigoHttp = 403 OrElse codigoHttp = 404 OrElse codigoHttp = 409 Then
            Dim mensaje As String = MensajeDeObjetoJson(cuerpo)
            If Not String.IsNullOrWhiteSpace(mensaje) Then
                Return mensaje
            End If
        End If
        Return $"{prefijo} ({codigoHttp}): {cuerpo}"
    End Function

    ''' <summary>El «Message» de un cuerpo que es un objeto JSON; Nothing si no lo es o no lo trae.</summary>
    Private Shared Function MensajeDeObjetoJson(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Try
            Dim objeto = TryCast(Newtonsoft.Json.Linq.JToken.Parse(cuerpo), Newtonsoft.Json.Linq.JObject)
            Dim mensaje = objeto?.GetValue("Message", StringComparison.OrdinalIgnoreCase)
            If mensaje Is Nothing OrElse mensaje.Type <> Newtonsoft.Json.Linq.JTokenType.String Then
                Return Nothing
            End If
            Return CStr(mensaje).Trim()
        Catch ex As Newtonsoft.Json.JsonException
            Return Nothing
        End Try
    End Function

    ''' <summary>Carlos 20/11/26: lanza <see cref="EnvioRepartoPropioBloqueadoException"/> si la respuesta es el 409 del reparto propio.</summary>
    Friend Shared Sub LanzarSiRepartoPropioBloqueado(codigoHttp As Integer, cuerpo As String)
        Dim bloqueado = EnvioRepartoPropioBloqueadoException.DesdeRespuesta(codigoHttp, cuerpo)
        If bloqueado IsNot Nothing Then
            Throw bloqueado
        End If
    End Sub

    ''' <summary>
    ''' El «Message» de un error de la API cuando trae en «Codigo» el código indicado (avisos ya pensados para el usuario);
    ''' Nothing si no es JSON, no trae ese código o no trae mensaje.
    ''' </summary>
    Private Shared Function MensajeDeLaApiConCodigo(cuerpo As String, codigo As String) As String
        Try
            Dim respuesta = Newtonsoft.Json.Linq.JObject.Parse(If(cuerpo, String.Empty))
            Dim mensaje As String = CStr(respuesta("Message"))
            If CStr(respuesta("Codigo")) = codigo AndAlso Not String.IsNullOrWhiteSpace(mensaje) Then
                Return mensaje
            End If
        Catch ex As Newtonsoft.Json.JsonException
            ' No es JSON: se enseña en bruto
        End Try
        Return Nothing
    End Function

    Public Async Function ImporteReembolso(empresa As String, pedido As Integer) As Task(Of Decimal) Implements IAgenciaService.ImporteReembolso
        Using client As HttpClient = _clienteApiFactory.Crear()

            ' Carlos 21/11/24: Agregar autenticación
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If

            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Try
                Dim urlConsulta As String = $"PedidosVenta/ImporteReembolso?empresa={empresa.Trim}&pedido={pedido}"

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se ha podido calcular el reembolso del pedido", ex)
            Finally

            End Try

            Dim importe As Decimal = JsonConvert.DeserializeObject(Of Decimal)(respuesta)

            Return importe

        End Using
    End Function

    ''' <summary>NestoAPI#569: GET PedidosVenta/PrepagosPendientes (prepagos del pedido aún sin facturar).</summary>
    Public Async Function ImportePrepagosPendientes(empresa As String, pedido As Integer) As Task(Of Decimal) Implements IAgenciaService.ImportePrepagosPendientes
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/PrepagosPendientes?empresa={empresa.Trim}&pedido={pedido}")
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se han podido leer los prepagos del pedido ({CInt(response.StatusCode)})")
            End If
            Return JsonConvert.DeserializeObject(Of Decimal)(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ''' <summary>
    ''' NestoAPI#679: GET EnviosAgencias/Propuesta y, de sus AvisosDetalle, el texto del aviso «EnlacePagoPendiente»
    ''' (enlaces de pago sin pagar en un pedido que sale contra reembolso). Nothing si no lo hay.
    ''' </summary>
    Public Async Function AvisoEnlacePagoPendiente(empresa As String, pedido As Integer) As Task(Of String) Implements IAgenciaService.AvisoEnlacePagoPendiente
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync($"EnviosAgencias/Propuesta?empresa={empresa.Trim}&pedido={pedido}")
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se ha podido leer la propuesta de envío del pedido ({CInt(response.StatusCode)})")
            End If
            Return TextoAvisoEnlacePagoPendiente(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ''' <summary>
    ''' Nesto#576 (NestoAPI#750): GET EnviosAgencias/Propuesta con el peso de la pantalla. Nothing con un 404 (el pedido no
    ''' existe); cualquier otro fallo lanza con el código, para que Agencias siga con lo de antes.
    ''' </summary>
    Public Async Function LeerPropuestaEnvio(empresa As String, pedido As Integer, peso As Decimal) As Task(Of PropuestaEnvioDto) Implements IAgenciaService.LeerPropuestaEnvio
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync(RutaPropuestaEnvio(empresa, pedido, peso))
            If response.StatusCode = Net.HttpStatusCode.NotFound Then
                Return Nothing
            End If
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se ha podido leer la propuesta de envío del pedido {pedido} ({CInt(response.StatusCode)})")
            End If
            Return PropuestaEnvioDeJson(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ''' <summary>Nesto#576: la ruta de GET EnviosAgencias/Propuesta (el peso con punto decimal, sea cual sea la cultura).</summary>
    Friend Shared Function RutaPropuestaEnvio(empresa As String, pedido As Integer, peso As Decimal) As String
        Return $"EnviosAgencias/Propuesta?empresa={If(empresa, String.Empty).Trim}&pedido={pedido}&peso={peso.ToString(Globalization.CultureInfo.InvariantCulture)}"
    End Function

    ''' <summary>Nesto#576: el cuerpo de GET EnviosAgencias/Propuesta; Nothing si viene vacío.</summary>
    Friend Shared Function PropuestaEnvioDeJson(cuerpo As String) As PropuestaEnvioDto
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Return JsonConvert.DeserializeObject(Of PropuestaEnvioDto)(cuerpo)
    End Function

    ''' <summary>
    ''' NestoAPI#686: GET PedidosVenta/AvisoReembolso, el aviso cuando el pedido es al contado con «Mantener junto» y le quedan
    ''' líneas pendientes (el envío sale sin reembolso). Más ligero que la propuesta entera, porque se pregunta en cada envío
    ''' sin reembolso. Nothing si no hay aviso.
    ''' </summary>
    Public Async Function AvisoContadoMantenerJunto(empresa As String, pedido As Integer) As Task(Of String) Implements IAgenciaService.AvisoContadoMantenerJunto
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync($"PedidosVenta/AvisoReembolso?empresa={empresa.Trim}&pedido={pedido}")
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se ha podido comprobar el reembolso del pedido ({CInt(response.StatusCode)})")
            End If
            Return TextoAvisoReembolso(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ''' <summary>NestoAPI#686: el cuerpo de GET PedidosVenta/AvisoReembolso (una cadena JSON); Nothing si viene vacía.</summary>
    Friend Shared Function TextoAvisoReembolso(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Dim texto As String = JsonConvert.DeserializeObject(Of String)(cuerpo)
        Return If(String.IsNullOrWhiteSpace(texto), Nothing, texto)
    End Function

    ''' <summary>Nesto#568 (NestoAPI#734): como <see cref="AvisoEnlacePagoPendiente"/>, pero con el aviso entero (con su Accion).</summary>
    Public Async Function AvisoEnlacePagoPendienteDetalle(empresa As String, pedido As Integer) As Task(Of AvisoEnvioDesdePedidoDto) Implements IAgenciaService.AvisoEnlacePagoPendienteDetalle
        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim response As HttpResponseMessage = Await client.GetAsync($"EnviosAgencias/Propuesta?empresa={empresa.Trim}&pedido={pedido}")
            If Not response.IsSuccessStatusCode Then
                Throw New Exception($"No se ha podido leer la propuesta de envío del pedido ({CInt(response.StatusCode)})")
            End If
            Return AvisoEnlacePagoDeLaPropuesta(Await response.Content.ReadAsStringAsync())
        End Using
    End Function

    ''' <summary>
    ''' Nesto#568: de la propuesta (JSON), el aviso «ConsultaReembolsoAbierta» si lo trae (el pedido está retenido esperando a
    ''' Administración) o, si no, «EnlacePagoPendiente». Nothing si no trae ninguno.
    ''' </summary>
    Friend Shared Function AvisoEnlacePagoDeLaPropuesta(cuerpo As String) As AvisoEnvioDesdePedidoDto
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Dim avisos = JsonConvert.DeserializeObject(Of PropuestaEnvioAvisosDto)(cuerpo)?.AvisosDetalle
        If avisos Is Nothing Then
            Return Nothing
        End If
        Dim abierta = avisos.FirstOrDefault(Function(a) a IsNot Nothing AndAlso a.Codigo = ConsultaReembolso.AVISO_CONSULTA_ABIERTA AndAlso Not String.IsNullOrWhiteSpace(a.Texto))
        Return If(abierta, avisos.FirstOrDefault(Function(a) a IsNot Nothing AndAlso a.Codigo = ContratoEnvioDesdePedido.AVISO_ENLACE_PAGO_PENDIENTE AndAlso Not String.IsNullOrWhiteSpace(a.Texto)))
    End Function

    ''' <summary>Nesto#568 (NestoAPI#734): POST api/PedidosVenta/{empresa}/{numero}/ConsultaReembolso.</summary>
    Public Function ConsultarReembolsoAdministracion(empresa As String, pedido As Integer, comentario As String) As Task(Of RespuestaConsultaReembolsoModel) Implements IAgenciaService.ConsultarReembolsoAdministracion
        Return New ConsultaReembolsoService(configuracion, _servicioAutenticacion).Consultar(empresa, pedido, comentario)
    End Function

    ''' <summary>NestoAPI#679: el texto del aviso «EnlacePagoPendiente» de la propuesta (JSON); Nothing si no lo trae.</summary>
    Friend Shared Function TextoAvisoEnlacePagoPendiente(cuerpo As String) As String
        If String.IsNullOrWhiteSpace(cuerpo) Then
            Return Nothing
        End If
        Dim propuesta = JsonConvert.DeserializeObject(Of PropuestaEnvioAvisosDto)(cuerpo)
        Dim aviso = propuesta?.AvisosDetalle?.FirstOrDefault(Function(a) a IsNot Nothing AndAlso a.Codigo = ContratoEnvioDesdePedido.AVISO_ENLACE_PAGO_PENDIENTE)
        Return If(String.IsNullOrWhiteSpace(aviso?.Texto), Nothing, aviso.Texto)
    End Function

    Public Async Function EnviarCorreoConFacturaDelPedido(empresa As String, numeroPedido As Integer, destinatario As String, asunto As String, cuerpo As String) As Task(Of (Exito As Boolean, Mensaje As String)) Implements IAgenciaService.EnviarCorreoConFacturaDelPedido
        ' Nesto#359: Canteras necesita la factura adjunta para el DUA. Buscamos la primera
        ' línea del pedido con Nº_Factura informado (en pedidos parciales puede haber líneas
        ' sin facturar todavía); si no hay ninguna, abortamos sin enviar.
        ' Nesto#340 (Agencias A3, 16/09/26): la factura sale del pedido de la API (GET api/PedidosVenta),
        ' primera línea con Factura informada, en vez de una consulta EF sobre LinPedidoVta.
        Dim numeroFactura As String = Await LeerNumeroFacturaDelPedido(empresa, numeroPedido)

        If String.IsNullOrWhiteSpace(numeroFactura) Then
            Return (False, $"El pedido {numeroPedido} no tiene factura asociada todavía. Factura primero el pedido y vuelve a tramitar el envío.")
        End If

        Using client As HttpClient = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Return (False, "No se pudo configurar la autorización contra NestoAPI.")
            End If

            Dim urlFactura As String = $"Facturas?empresa={empresa.Trim()}&numeroFactura={numeroFactura.Trim()}"
            Dim respuestaPdf As HttpResponseMessage = Await client.GetAsync(urlFactura)
            If Not respuestaPdf.IsSuccessStatusCode Then
                Return (False, $"No se pudo descargar la factura {numeroFactura.Trim()}: {CInt(respuestaPdf.StatusCode)} {respuestaPdf.ReasonPhrase}")
            End If
            Dim bytesPdf As Byte() = Await respuestaPdf.Content.ReadAsByteArrayAsync()

            ' Nesto#367: los correos a agencias salen de Logística, con copia oculta a la propia
            ' Logística para que el equipo tenga constancia en su buzón de qué se ha enviado.
            Dim payload = New With {
                Key .Remitente = "logistica@nuevavision.es",
                Key .NombreRemitente = "Logística Nueva Visión",
                Key .Destinatarios = New String() {destinatario},
                Key .CopiaOculta = New String() {"logistica@nuevavision.es"},
                Key .Asunto = asunto,
                Key .Cuerpo = cuerpo,
                Key .EsHtml = False,
                Key .Adjuntos = {
                    New With {
                        Key .Nombre = $"Factura_{numeroFactura.Trim()}.pdf",
                        Key .ContenidoBase64 = Convert.ToBase64String(bytesPdf),
                        Key .TipoMime = "application/pdf"
                    }
                }
            }

            Dim json As String = JsonConvert.SerializeObject(payload)
            Dim content As HttpContent = New StringContent(json, Encoding.UTF8, "application/json")
            Dim respuesta As HttpResponseMessage = Await client.PostAsync("Correos/Enviar", content)
            If respuesta.IsSuccessStatusCode Then
                Return (True, $"Correo enviado correctamente a {destinatario}.")
            End If

            Dim cuerpoError As String = Await respuesta.Content.ReadAsStringAsync()
            Return (False, $"NestoAPI rechazó el correo: {CInt(respuesta.StatusCode)} {respuesta.ReasonPhrase}. {cuerpoError}")
        End Using
    End Function

End Class

' Nesto#340 (Agencias, slice A2): excluye las propiedades de navegación al serializar entidades
' del EDMX hacia la API. Las navegaciones son las únicas propiedades Overridable de las
' entidades generadas, así que el criterio es genérico y aguanta columnas nuevas sin tocar nada.
Friend Class ContractResolverSinNavegaciones
    Inherits Newtonsoft.Json.Serialization.DefaultContractResolver

    Protected Overrides Function CreateProperty(member As Reflection.MemberInfo, memberSerialization As MemberSerialization) As Newtonsoft.Json.Serialization.JsonProperty
        Dim propiedad = MyBase.CreateProperty(member, memberSerialization)
        Dim info = TryCast(member, Reflection.PropertyInfo)
        Dim getter = info?.GetGetMethod()
        If getter IsNot Nothing AndAlso getter.IsVirtual AndAlso Not getter.IsFinal Then
            propiedad.ShouldSerialize = Function(o) False
        End If
        Return propiedad
    End Function
End Class

' Nesto#340 (Agencias, slice A1.b): contrato de los GET api/EnviosAgencias/* de listados
' (EnvioAgenciaListadoDTO del API). Se mapea de inmediato a la entidad EnviosAgencia, así que
' no sale de este fichero.
Friend Class EnvioAgenciaListadoDTO
    Public Property Numero As Integer
    Public Property Empresa As String
    Public Property Agencia As Integer
    Public Property NombreAgencia As String
    Public Property Cliente As String
    Public Property Contacto As String
    Public Property Pedido As Integer?
    Public Property Estado As Short
    Public Property Fecha As Date
    Public Property Servicio As Short
    Public Property Horario As Short
    Public Property Bultos As Short
    Public Property Retorno As Short
    Public Property Nombre As String
    Public Property Direccion As String
    Public Property CodPostal As String
    Public Property Poblacion As String
    Public Property Provincia As String
    Public Property Telefono As String
    Public Property Movil As String
    Public Property Email As String
    Public Property Observaciones As String
    Public Property Atencion As String
    Public Property Reembolso As Decimal
    Public Property FechaPagoReembolso As Date?
    Public Property ImporteGasto As Decimal
    Public Property CodigoBarras As String
    Public Property Pais As Integer
    Public Property FechaEntrega As Date?
    Public Property ImporteAsegurado As Decimal
    Public Property Peso As Decimal
    ' Nesto#448: columnas que faltaban — sin ellas, Modificar machacaba estos campos a NULL.
    Public Property Vendedor As String
    Public Property FechaFactura As Date?
    Public Property Usuario As String
    Public Property FechaModificacion As Date
    Public Property FechaRetornoRecibido As Date?
    Public Property NombrePlaza As String
    Public Property Nemonico As String
    Public Property TelefonoPlaza As String
    Public Property EmailPlaza As String
    Public Property RowVersion As Byte()
    ' NestoAPI#259: motivo del estado tal y como lo da la agencia. Lo escribe el poll de
    ' seguimiento del servidor; aqui es de solo lectura y alimenta la columna "Incidencia".
    Public Property DetalleEstado As String
    ' NestoAPI#516: tramitado que la agencia ya ha sacado a reparto (derivado de DetalleEstado en la API).
    ' Con una API anterior no viene y se queda en False.
    Public Property EnReparto As Boolean
    ' NestoAPI#880: reparto propio entregado con algún bulto de menos (derivado de DetalleEstado en la API).
    Public Property EntregaIncompleta As Boolean
End Class

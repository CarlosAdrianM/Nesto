Imports System.Collections.ObjectModel
Imports System.Net.Http
Imports System.Text
Imports Azure.Identity
Imports Microsoft.Graph
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.Cliente
Imports Nesto.Modulos.Rapports.RapportsModel.SeguimientoClienteDTO
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class RapportService
    Inherits ViewModelBase
    Implements IRapportService


    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly _servicioAutenticacion As IServicioAutenticacion
    Private ReadOnly _clienteApiFactory As IClienteApiFactory
    Private Property InteractiveBrowserCredential As InteractiveBrowserCredential


    Public Sub New(configuracion As IConfiguracion, interactiveBrowserCredential As InteractiveBrowserCredential, servicioAutenticacion As IServicioAutenticacion, clienteApiFactory As IClienteApiFactory)
        Me.configuracion = configuracion
        Me.InteractiveBrowserCredential = interactiveBrowserCredential
        _servicioAutenticacion = servicioAutenticacion
        _clienteApiFactory = clienteApiFactory
    End Sub



    Public Async Function cargarListaRapports(vendedor As String, fecha As Date) As Task(Of ObservableCollection(Of SeguimientoClienteDTO)) Implements IRapportService.cargarListaRapports
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""


            Try
                Dim urlConsulta As String = "SeguimientosClientes"
                If configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) Then
                    urlConsulta += "?vendedor="
                Else
                    urlConsulta += "?vendedor=" + vendedor
                End If
                urlConsulta += "&fecha=" + fecha.ToString("O").Substring(0, 19)

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se ha podido recuperar la lista de rapports del día " + fecha.ToShortDateString)
            Finally

            End Try

            Dim listaRapports As ObservableCollection(Of SeguimientoClienteDTO) = JsonConvert.DeserializeObject(Of ObservableCollection(Of SeguimientoClienteDTO))(respuesta)

            Return listaRapports

        End Using
    End Function

    Public Async Function crearRapport(rapport As SeguimientoClienteDTO) As Task(Of String) Implements IRapportService.crearRapport
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(rapport), Encoding.UTF8, "application/json")

            Try
                response = If(rapport.Id = 0,
                    Await client.PostAsync("SeguimientosClientes", content),
                    Await client.PutAsync("SeguimientosClientes", content))


                If response.IsSuccessStatusCode Then
                    If rapport.Id = 0 Then
                        Dim pathNumeroOrden = response.Headers.Location.LocalPath
                        Dim numOrdenRapport As String = pathNumeroOrden.Substring(pathNumeroOrden.LastIndexOf("/") + 1)
                        rapport.Id = Convert.ToInt32(numOrdenRapport)
                        Return "Rapport creado correctamente"
                    Else
                        Return "Rapport modificado correctamente"
                    End If
                Else
                    Dim respuestaError As String = response.Content.ReadAsStringAsync().Result
                    Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)
                    ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                    Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)
                    Throw New Exception("Se ha producido un error al crear el rapport" + vbCr + contenido)
                End If
            Catch ex As Exception
                Throw ex
            Finally

            End Try

        End Using
    End Function

    Public Async Function CrearCita(rapport As SeguimientoClienteDTO, fechaAviso As Date) As Task(Of String) Implements IRapportService.CrearCita
        Dim scopes = {"Calendars.ReadWrite"}
        Dim graphClient As New GraphServiceClient(InteractiveBrowserCredential, scopes)

        If IsNothing(rapport.Cliente) OrElse IsNothing(rapport.Contacto) Then
            Return "No se puede crear el aviso si no se especifica un cliente y un contacto"
        End If

        Dim nuevaCita As New [Event] With {
            .Subject = "Aviso del cliente " + rapport.Cliente.Trim + "/" + rapport.Contacto.Trim,
            .Body = New ItemBody With {
                .Content = rapport.Comentarios
            }
        }

        Dim dateTimeFormat As String = "yyyy-MM-ddTHH:mm:ss"

        nuevaCita.Start = New DateTimeTimeZone With {
            .DateTime = fechaAviso.ToString(dateTimeFormat),
            .TimeZone = TimeZoneInfo.Local.Id
        }

        nuevaCita.End = New DateTimeTimeZone With {
            .DateTime = fechaAviso.AddMinutes(15).ToString(dateTimeFormat),
            .TimeZone = TimeZoneInfo.Local.Id
        }

        nuevaCita.IsReminderOn = True
        nuevaCita.ReminderMinutesBeforeStart = 0
        Try
            Dim cts As New System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2))
            Dim unused = Await graphClient.Me.Calendar.Events.Request().AddAsync(nuevaCita, cts.Token)
            Return "Cita creada correctamente"
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse
                                    TypeOf ex Is Azure.Identity.AuthenticationFailedException
            Return "No se han concedido los permisos de Office o se ha agotado el tiempo de espera"
        End Try
    End Function

    Public Async Function cargarListaRapportsFiltrada(vendedor As String, filtro As String) As Task(Of ObservableCollection(Of SeguimientoClienteDTO)) Implements IRapportService.cargarListaRapportsFiltrada
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""


            Try
                Dim urlConsulta As String = "SeguimientosClientes"
                urlConsulta += "?vendedor=" + vendedor
                urlConsulta += "&filtro=" + filtro

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se ha podido recuperar la lista de rapports filtrados por " + filtro)
            Finally

            End Try

            Dim listaRapports As ObservableCollection(Of SeguimientoClienteDTO) = JsonConvert.DeserializeObject(Of ObservableCollection(Of SeguimientoClienteDTO))(respuesta)

            Return listaRapports

        End Using
    End Function

    ''' <summary>
    ''' Sugerencia 1628 (Carlos 10/12/26): la URL de la búsqueda con alcance. Sin vendedor: la API lo saca del token y decide si «todos»
    ''' está permitido.
    ''' </summary>
    Public Shared Function UrlRapportsFiltrados(filtro As String, todosLosVendedores As Boolean) As String
        Return "SeguimientosClientes?filtro=" + Uri.EscapeDataString(If(filtro, String.Empty).Trim()) +
            "&todosLosVendedores=" + If(todosLosVendedores, "true", "false")
    End Function

    Public Async Function BuscarRapportsConAlcance(filtro As String, todosLosVendedores As Boolean) As Task(Of ObservableCollection(Of SeguimientoClienteDTO)) Implements IRapportService.BuscarRapportsConAlcance
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String
            Try
                response = Await client.GetAsync(UrlRapportsFiltrados(filtro, todosLosVendedores))
                respuesta = Await response.Content.ReadAsStringAsync()
            Catch ex As Exception
                Throw New Exception("No se ha podido recuperar la lista de rapports filtrados por " + filtro)
            End Try
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MensajeDeLaApi(respuesta, "No se ha podido recuperar la lista de rapports filtrados por " + filtro))
            End If
            Return If(JsonConvert.DeserializeObject(Of ObservableCollection(Of SeguimientoClienteDTO))(respuesta), New ObservableCollection(Of SeguimientoClienteDTO))
        End Using
    End Function

    ''' <summary>Sugerencia 1628: el «Message» de la respuesta de error de la API o, si no lo trae, el texto por defecto.</summary>
    Friend Shared Function MensajeDeLaApi(respuesta As String, porDefecto As String) As String
        Try
            Dim json = JObject.Parse(respuesta)
            Dim mensaje = json("Message")?.ToString()
            Return If(String.IsNullOrWhiteSpace(mensaje), porDefecto, mensaje)
        Catch
            Return porDefecto
        End Try
    End Function

    Friend Const RUTA_FICHAS_SIN_CONTACTAR_CORREO As String = "SeguimientosClientes/SinContactar/Correo"

    Public Async Function EnviarFichasSinContactarPorCorreo() As Task(Of String) Implements IRapportService.EnviarFichasSinContactarPorCorreo
        Using client = _clienteApiFactory.Crear()
            Dim response = Await client.PostAsync(RUTA_FICHAS_SIN_CONTACTAR_CORREO, New StringContent("", Encoding.UTF8, "application/json"))
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return JObject.Parse(cuerpo).Value(Of String)("Correo")
        End Using
    End Function

    ' Sugerencia 1795
    Friend Shared Function UrlInformeClientes(desde As Date, hasta As Date) As String
        Dim cultura = Globalization.CultureInfo.InvariantCulture
        Return $"SeguimientosClientes/InformeClientes/Correo?desde={desde.ToString("yyyy-MM-dd", cultura)}&hasta={hasta.ToString("yyyy-MM-dd", cultura)}"
    End Function

    Public Async Function PedirInformeClientesPorCorreo(desde As Date, hasta As Date) As Task(Of String) Implements IRapportService.PedirInformeClientesPorCorreo
        Using client = _clienteApiFactory.Crear()
            Dim response = Await client.PostAsync(UrlInformeClientes(desde, hasta), New StringContent("", Encoding.UTF8, "application/json"))
            Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(HttpErrorHelper.ParsearErrorHttp(cuerpo))
            End If
            Return JObject.Parse(cuerpo).Value(Of String)("Mensaje")
        End Using
    End Function

    Public Async Function PuedeVerRapportsTodosLosVendedores() As Task(Of Boolean?) Implements IRapportService.PuedeVerRapportsTodosLosVendedores
        Try
            Using client = _clienteApiFactory.Crear()
                Dim response = Await client.GetAsync("SeguimientosClientes/PuedeVerTodosLosVendedores")
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Return JsonConvert.DeserializeObject(Of Boolean)(Await response.Content.ReadAsStringAsync())
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    Private Function cargarListaRapports(empresa As String, cliente As String, contacto As String) As Task(Of ObservableCollection(Of SeguimientoClienteDTO)) Implements IRapportService.cargarListaRapports
        Return cargarListaRapports(empresa, cliente, contacto, False)
    End Function

    ''' <summary>NestoAPI#876: la URL de los rapports de un cliente; con incluirEquivalentes, también los de sus fichas equivalentes.</summary>
    Public Shared Function UrlRapportsCliente(empresa As String, cliente As String, contacto As String, incluirEquivalentes As Boolean) As String
        Return "SeguimientosClientes?empresa=" + empresa + "&cliente=" + cliente + "&contacto=" + contacto +
            If(incluirEquivalentes, "&incluirEquivalentes=true", String.Empty)
    End Function

    Private Async Function cargarListaRapports(empresa As String, cliente As String, contacto As String, incluirEquivalentes As Boolean) As Task(Of ObservableCollection(Of SeguimientoClienteDTO)) Implements IRapportService.cargarListaRapports

        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""


            Try
                Dim urlConsulta As String = UrlRapportsCliente(empresa, cliente, contacto, incluirEquivalentes)

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception("No se ha podido recuperar la lista de rapports del cliente " + cliente)
            Finally

            End Try

            Dim listaRapports As ObservableCollection(Of SeguimientoClienteDTO) = JsonConvert.DeserializeObject(Of ObservableCollection(Of SeguimientoClienteDTO))(respuesta)

            Return listaRapports

        End Using
    End Function

    Public Function CargarListaEstados() As List(Of RapportsModel.SeguimientoClienteDTO.idShortDescripcion) Implements IRapportService.CargarListaEstados
        ' Hacer que lo lea de la BD
        Dim listaEstadosRapport = New List(Of idShortDescripcion) From {
            New idShortDescripcion With {
                                .id = 0,
                                .descripcion = "Vigente"},
            New idShortDescripcion With {
                                .id = 1,
                                .descripcion = "No Contactado"},
            New idShortDescripcion With {
                                .id = 2,
                                .descripcion = "Gestión Administrativa"},
            New idShortDescripcion With {
                                .id = -1,
                                .descripcion = "Nulo"}
        }
        Return listaEstadosRapport
    End Function

    Public Function CargarListaTipos() As List(Of idDescripcion) Implements IRapportService.CargarListaTipos
        Dim listaTiposRapports = New List(Of idDescripcion) From {
            New idDescripcion With {
            .id = "V",
            .descripcion = "Visita"
        },
            New idDescripcion With {
            .id = "T",
            .descripcion = "Teléfono"
        },
            New idDescripcion With {
            .id = "W",
            .descripcion = "WhatsApp"
        }
        }
        Return listaTiposRapports
    End Function

    Public Async Function CrearTareaPlanner(rapport As SeguimientoClienteDTO) As Task(Of String) Implements IRapportService.CrearTareaPlanner
        Dim planId = Constantes.Planner.GestionCobro.PLAN_ID
        Dim bucketId = Constantes.Planner.GestionCobro.BUCKET_PENDIENTES
        Dim scopes = {"User.Read.All", "Group.ReadWrite.All"}
        Dim graphClient As New GraphServiceClient(InteractiveBrowserCredential, scopes)

        Dim cts As New System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2))
        Dim users As Microsoft.Graph.IGraphServiceUsersCollectionPage
        Try
            users = Await graphClient.Users.Request().GetAsync(cts.Token)
        Catch ex As Exception When TypeOf ex Is OperationCanceledException OrElse
                                    TypeOf ex Is Azure.Identity.AuthenticationFailedException
            Return "No se han concedido los permisos de Office o se ha agotado el tiempo de espera"
        End Try

        Dim tareasBucket = Await graphClient.Planner.Buckets(bucketId).Tasks.Request().GetAsync(cts.Token)
        Dim plannerTask As PlannerTask

        Try
            Dim tituloTarea = String.Format("Impagados cliente {0}", rapport.Cliente.Trim)
            Dim etag As String
            If tareasBucket.Any(Function(t) t.Title = tituloTarea) Then
                plannerTask = tareasBucket.Where(Function(t) t.Title = tituloTarea).OrderByDescending(Function(t) t.CreatedDateTime).First
                etag = plannerTask.GetEtag
                'Else ' Si no existe, creamos la tarea
                '    Dim usuarioTareas As String = Await configuracion.leerParametro(rapport.Empresa, Parametros.Claves.UsuarioAvisoImpagadoDefecto)
                '    Dim usuarios As String() = usuarioTareas.Split(New Char() {";"c})
                '    Dim usuariosAsignar As New List(Of String)
                '    For Each nombreUsuario In usuarios
                '        Dim usuarioAsignar = users.FirstOrDefault(Function(c) c.Mail = nombreUsuario.Trim).Id
                '        If Not String.IsNullOrEmpty(usuarioAsignar) Then
                '            usuariosAsignar.Add(usuarioAsignar)
                '        End If
                '    Next
                '    Dim asignadas = New PlannerAssignments
                '    For Each nombreUsuario In usuariosAsignar
                '        asignadas.AddAssignee(nombreUsuario)
                '    Next
                '    asignadas.ODataType = Nothing
                '    plannerTask = New PlannerTask With
                '    {
                '        .PlanId = planId,
                '        .BucketId = bucketId,
                '        .Title = tituloTarea,
                '        .Assignments = asignadas
                '    }
                '    plannerTask = Await graphClient.Planner.Tasks.Request().AddAsync(plannerTask)
            Else
                Return "No se anota en planner porque no existe tarea de impagados"
            End If

            Dim plan As PlannerPlan = Await graphClient.Planner.Plans(planId).Request.GetAsync
            Dim grupoId = plan.Owner ' en beta es "Container"
            Dim hiloId = plannerTask.ConversationThreadId
            Dim post = New Post With {
                .Body = New ItemBody With {
                    .ContentType = BodyType.Text,
                    .Content = rapport.Comentarios
                }
            }
            If IsNothing(hiloId) Then
                Dim posts = New ConversationThreadPostsCollectionPage From {
                    post
                }
                Dim hilo As New ConversationThread With {
                    .Topic = $"Impagados cliente {rapport.Cliente}",
                    .Posts = posts
                }
                Dim hiloCreado = Await graphClient.Groups(grupoId).Threads().Request().AddAsync(hilo)
                Dim nuevaTask As New PlannerTask With {
                    .ConversationThreadId = hiloCreado.Id
                }
                Dim unused = Await graphClient.Planner.Tasks(plannerTask.Id).Request().Header("Prefer", "return=representation").Header("If-Match", etag).UpdateAsync(nuevaTask)
            Else
                Await graphClient.Groups(grupoId).Threads(hiloId).Reply(post).Request().PostAsync()
            End If

            Return "Comentario añadido correctamente a la tarea de planner"
        Catch ex As Exception
            Throw
        End Try
    End Function

    Public Function QuitarDeMiListado(rapport As SeguimientoClienteDTO, vendedorEstetica As String, vendedorPeluqueria As String,
                                            Optional motivoCambioEstado As String = Nothing, Optional comentarioCambioEstado As String = Nothing) As Task(Of Boolean) Implements IRapportService.QuitarDeMiListado
        Return QuitarDeMiListadoConOtrosContactos(rapport, vendedorEstetica, vendedorPeluqueria, motivoCambioEstado, comentarioCambioEstado, Nothing)
    End Function

    ''' <summary>Sugerencia 752: la URL del GET de los otros contactos que lleva el vendedor.</summary>
    Public Shared Function UrlOtrosContactosDejarDeVisitar(empresa As String, cliente As String, contacto As String, vendedor As String) As String
        Return "Clientes/DejarDeVisitar/OtrosContactos?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
            "&cliente=" + Uri.EscapeDataString(If(cliente?.Trim(), String.Empty)) +
            "&contacto=" + Uri.EscapeDataString(If(contacto?.Trim(), String.Empty)) +
            "&vendedor=" + Uri.EscapeDataString(If(vendedor?.Trim(), String.Empty))
    End Function

    Public Async Function LeerOtrosContactosDejarDeVisitar(rapport As SeguimientoClienteDTO) As Task(Of List(Of OtroContactoDejarDeVisitar)) Implements IRapportService.LeerOtrosContactosDejarDeVisitar
        Try
            If rapport Is Nothing Then
                Return Nothing
            End If
            Dim vendedorUsuario As String = Await configuracion.leerParametro(rapport.Empresa, Parametros.Claves.Vendedor)
            If String.IsNullOrWhiteSpace(vendedorUsuario) Then
                Return Nothing
            End If
            Using client = _clienteApiFactory.Crear()
                Dim response = Await client.GetAsync(UrlOtrosContactosDejarDeVisitar(rapport.Empresa, rapport.Cliente, rapport.Contacto, vendedorUsuario))
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Return JsonConvert.DeserializeObject(Of List(Of OtroContactoDejarDeVisitar))(Await response.Content.ReadAsStringAsync())
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Sugerencia 1610: si en este tiempo no contesta, se guarda como siempre (y sin reintentos).</summary>
    Public Shared ReadOnly TIEMPO_ESPERA_CONTACTO_DE_TRABAJO As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>Sugerencia 1610: la URL del GET del contacto de trabajo.</summary>
    Public Shared Function UrlContactoDeTrabajo(empresa As String, cliente As String, contacto As String) As String
        Return "SeguimientosClientes/ContactoDeTrabajo?empresa=" + Uri.EscapeDataString(If(empresa?.Trim(), String.Empty)) +
            "&cliente=" + Uri.EscapeDataString(If(cliente?.Trim(), String.Empty)) +
            "&contacto=" + Uri.EscapeDataString(If(contacto?.Trim(), String.Empty))
    End Function

    Public Async Function LeerContactoDeTrabajo(rapport As SeguimientoClienteDTO) As Task(Of ContactoDeTrabajoRespuesta) Implements IRapportService.LeerContactoDeTrabajo
        If rapport Is Nothing OrElse String.IsNullOrWhiteSpace(rapport.Cliente) OrElse rapport.Contacto Is Nothing Then
            Return Nothing
        End If
        Dim empresa As String = If(String.IsNullOrWhiteSpace(rapport.Empresa), Constantes.Empresas.EMPRESA_DEFECTO, rapport.Empresa)
        Try
            Using client = _clienteApiFactory.CrearSinReintentos(TIEMPO_ESPERA_CONTACTO_DE_TRABAJO)
                Dim response = Await client.GetAsync(UrlContactoDeTrabajo(empresa, rapport.Cliente, rapport.Contacto))
                If Not response.IsSuccessStatusCode Then
                    Return Nothing ' 404 (no existe o la API publicada no lo tiene), 401…: como siempre
                End If
                Dim respuesta = JsonConvert.DeserializeObject(Of ContactoDeTrabajoRespuesta)(Await response.Content.ReadAsStringAsync())
                Return If(respuesta Is Nothing OrElse String.IsNullOrWhiteSpace(respuesta.Accion), Nothing, respuesta)
            End Using
        Catch ex As Exception
            ' Tarda o falla: nunca se bloquea al vendedor ni se le enseña nada, pero queda rastro en ELMAH
            Try
                Dim registro = Contenedor.Actual?.Resolver(Of IServicioRegistroErrores)()
                Dim unused = registro?.RegistrarErrorAsync(New Exception(
                    $"[Rapport: contacto de trabajo, sugerencia 1610] No se ha podido consultar (cliente {rapport.Cliente?.Trim()}/{rapport.Contacto?.Trim()}): se guarda donde está.", ex),
                    "Rapport: contacto de trabajo")
            Catch
                ' El rastro nunca debe molestar al guardar
            End Try
            Return Nothing
        End Try
    End Function

    Public Async Function QuitarDeMiListadoConOtrosContactos(rapport As SeguimientoClienteDTO, vendedorEstetica As String, vendedorPeluqueria As String,
                                            motivoCambioEstado As String, comentarioCambioEstado As String, otrosContactos As List(Of String)) As Task(Of Boolean) Implements IRapportService.QuitarDeMiListadoConOtrosContactos
        Dim clienteCrear As New ClienteCrear With {
            .Empresa = rapport.Empresa,
            .Cliente = rapport.Cliente,
            .Contacto = rapport.Contacto,
            .Usuario = rapport.Usuario,
            .MotivoCambioEstado = motivoCambioEstado,
            .ComentarioCambioEstado = comentarioCambioEstado,
            .OtrosContactos = If(otrosContactos IsNot Nothing AndAlso otrosContactos.Count > 0, otrosContactos, Nothing)
        }

        Dim vendedorUsuario As String = Await configuracion.leerParametro(rapport.Empresa, Parametros.Claves.Vendedor)

        If vendedorEstetica = vendedorUsuario Then
            clienteCrear.VendedorEstetica = Constantes.Vendedores.VENDEDOR_POR_DEFECTO
        End If
        If vendedorPeluqueria = Await configuracion.leerParametro(rapport.Empresa, Parametros.Claves.Vendedor) Then
            clienteCrear.VendedorPeluqueria = Constantes.Vendedores.VENDEDOR_POR_DEFECTO
        End If

        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(clienteCrear), Encoding.UTF8, "application/json")

            Try
                response = Await client.PutAsync("Clientes/DejarDeVisitar", content)

                If Not response.IsSuccessStatusCode Then
                    Dim respuestaError As String = Await response.Content.ReadAsStringAsync()
                    ' Carlos 21/11/24: Usar HttpErrorHelper para parsear errores del API
                    Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(respuestaError)
                    If AnulacionCuandoNoDeba.SeOfrece(response.StatusCode, respuestaError) Then
                        Throw New ClienteNoAnulableException(contenido, AnulacionCuandoNoDeba.Contacto(respuestaError))
                    End If
                    Throw New Exception("Se ha producido un error al quitar el cliente del listado" + vbCr + contenido)
                End If
            Catch ex As ClienteNoAnulableException
                Throw
            Catch ex As Exception
                Throw New Exception("Se ha producido un error al quitar el cliente del listado", ex)
            End Try

        End Using
    End Function

    Public Function PedirAnulacionCuandoNoDeba(rapport As SeguimientoClienteDTO, contacto As String, motivoCambioEstado As String, comentarioCambioEstado As String) As Task(Of RespuestaAnulacionPendiente) Implements IRapportService.PedirAnulacionCuandoNoDeba
        Return AnulacionCuandoNoDeba.PedirAsync(_clienteApiFactory, rapport.Empresa, rapport.Cliente, contacto, motivoCambioEstado, comentarioCambioEstado)
    End Function

    Public Async Function CargarClientesProbabilidad(vendedor As String, tipoInteraccion As String, grupoSubgrupo As String) As Task(Of List(Of ClienteProbabilidadVenta)) Implements IRapportService.CargarClientesProbabilidad
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuesta As String = ""

            Const numeroClientes As Integer = 20

            Try
                Dim urlConsulta As String = $"Clientes/GetClientesProbabilidadVenta?vendedor={vendedor}&numeroClientes={numeroClientes}&tipoInteraccion={tipoInteraccion}&grupoSubgrupo={grupoSubgrupo}"

                response = Await client.GetAsync(urlConsulta)

                respuesta = If(response.IsSuccessStatusCode, Await response.Content.ReadAsStringAsync(), "")

            Catch ex As Exception
                Throw New Exception($"No se ha podido recuperar la lista de los {numeroClientes} clientes de {vendedor} con mayor probabilidad de hacer pedido", ex)
            Finally

            End Try

            Dim listaClientes As List(Of ClienteProbabilidadVenta) = JsonConvert.DeserializeObject(Of List(Of ClienteProbabilidadVenta))(respuesta)

            ' Nesto#381: si la respuesta no es exitosa/está vacía, DeserializeObject("") devuelve
            ' Nothing y el ViewModel petaba al construir un ObservableCollection con null. Nunca
            ' devolvemos Nothing.
            Return If(listaClientes, New List(Of ClienteProbabilidadVenta))

        End Using
    End Function

    ' NestoAPI#603: TODO quitar el fallback al endpoint antiguo (y CargarClientesProbabilidad) cuando
    ' esté publicada la API con GET api/Clientes/SugerenciasContacto.
    Public Async Function CargarSugerenciasContacto(vendedor As String, tipoInteraccion As String, grupoSubgrupo As String) As Task(Of SugerenciasContactoRespuesta) Implements IRapportService.CargarSugerenciasContacto
        Const numeroClientes As Integer = 20
        Dim respuesta As String = String.Empty

        Using client = _clienteApiFactory.Crear()
            Try
                Dim urlConsulta As String = $"Clientes/SugerenciasContacto?vendedor={Uri.EscapeDataString(If(vendedor, String.Empty))}&tipoInteraccion={Uri.EscapeDataString(If(tipoInteraccion, String.Empty))}&numero={numeroClientes}&grupoSubgrupo={Uri.EscapeDataString(If(grupoSubgrupo, String.Empty))}"
                Dim response As HttpResponseMessage = Await client.GetAsync(urlConsulta)

                If response.StatusCode = System.Net.HttpStatusCode.NotFound Then
                    respuesta = Nothing
                ElseIf response.IsSuccessStatusCode Then
                    respuesta = Await response.Content.ReadAsStringAsync()
                End If
            Catch ex As Exception
                Throw New Exception($"No se ha podido recuperar la lista de clientes para contactar de {vendedor}", ex)
            End Try
        End Using

        If respuesta Is Nothing Then
            ' La API publicada todavía no tiene el endpoint: lista antigua, sin prioridad ni ritmo.
            Dim antiguos = Await CargarClientesProbabilidad(vendedor, tipoInteraccion, grupoSubgrupo)
            Return New SugerenciasContactoRespuesta With {.Vendedor = vendedor, .Sugerencias = antiguos}
        End If

        Dim resultado As SugerenciasContactoRespuesta = Nothing
        If Not String.IsNullOrWhiteSpace(respuesta) Then
            resultado = JsonConvert.DeserializeObject(Of SugerenciasContactoRespuesta)(respuesta)
        End If
        ' Como en Nesto#381: nunca Nothing ni lista Nothing.
        If resultado Is Nothing Then
            resultado = New SugerenciasContactoRespuesta With {.Vendedor = vendedor}
        End If
        If resultado.Sugerencias Is Nothing Then
            resultado.Sugerencias = New List(Of ClienteProbabilidadVenta)
        End If
        Return resultado
    End Function

    ''' <summary>
    ''' Nesto#521: los vendedores del desplegable de «clientes para contactar». Nunca Nothing: si falla (o la API publicada
    ''' aún no tiene el endpoint) devuelve una lista vacía y la pantalla sigue como siempre, sin desplegable.
    ''' </summary>
    Public Async Function CargarVendedoresSugerencias() As Task(Of List(Of VendedorSugerencias)) Implements IRapportService.CargarVendedoresSugerencias
        Try
            Using client = _clienteApiFactory.Crear()
                Dim response As HttpResponseMessage = Await client.GetAsync($"Vendedores/VisiblesEnSugerencias?empresa={Constantes.Empresas.EMPRESA_DEFECTO}")
                If Not response.IsSuccessStatusCode Then
                    Return New List(Of VendedorSugerencias)
                End If
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                Dim vendedores = If(String.IsNullOrWhiteSpace(respuesta), Nothing, JsonConvert.DeserializeObject(Of List(Of VendedorSugerencias))(respuesta))
                Return If(vendedores, New List(Of VendedorSugerencias)).Where(Function(v) v IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(v.Vendedor)).ToList()
            End Using
        Catch ex As Exception
            Return New List(Of VendedorSugerencias)
        End Try
    End Function

    Public Function CargarResumenRapports(empresa As String, cliente As String, contacto As String) As Task(Of String) Implements IRapportService.CargarResumenRapports
        Return CargarResumenRapports(empresa, cliente, contacto, False)
    End Function

    Public Async Function CargarResumenRapports(empresa As String, cliente As String, contacto As String, incluirEquivalentes As Boolean) As Task(Of String) Implements IRapportService.CargarResumenRapports
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Dim respuestaJson As String = String.Empty

            Try
                Dim urlConsulta As String = $"SeguimientosClientes/Resumen?empresa={empresa}&cliente={cliente}&contacto={contacto}" +
                    If(incluirEquivalentes, "&incluirEquivalentes=true", String.Empty)

                response = Await client.GetAsync(urlConsulta)
                respuestaJson = Await response.Content.ReadAsStringAsync()
            Catch ex As Exception
                Throw New Exception($"No se ha podido recuperar el resumen de los rapports del cliente {cliente}/{contacto}", ex)
            End Try

            ' Sugerencia 830 (Javier): con un error del servidor se leía una respuesta vacía y salía
            ' «Object variable or With block variable not set». Ahora se enseña el motivo que manda la API.
            If Not response.IsSuccessStatusCode Then
                Throw New Exception(MotivoResumen(respuestaJson, CInt(response.StatusCode)))
            End If
            Dim resultado As Object = JsonConvert.DeserializeObject(Of Object)(respuestaJson)
            Dim resumen As String = If(resultado?("Resumen")?.ToString(), String.Empty)
            If String.IsNullOrWhiteSpace(resumen) Then
                Throw New Exception("El servidor no ha devuelto ningún resumen. Vuelva a intentarlo en un momento.")
            End If
            Return resumen
        End Using
    End Function

    Public Async Function CargarResumenVentasCliente(clienteId As String, modoComparativa As String, agruparPor As String) As Task(Of ResumenVentasClienteResponse) Implements IRapportService.CargarResumenVentasCliente
        Dim url = $"ventascliente/resumen?clienteId={clienteId}&modoComparativa={modoComparativa}&agruparPor={agruparPor}"
        Try
            Using client As New Net.Http.HttpClient()
                client.BaseAddress = New Uri(configuracion.servidorAPI)
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If
                Dim response = Await client.GetAsync(url)
                Dim unused = response.EnsureSuccessStatusCode()
                Dim json = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ResumenVentasClienteResponse)(json)
            End Using
        Catch ex As Exception
            Throw New ApplicationException("Error al cargar resumen de ventas: " & ex.Message, ex)
        End Try
    End Function

    Public Async Function CopiarSeguimientos(empresa As String, clienteOrigen As String, contactoOrigen As String, clienteDestino As String, contactoDestino As String, eliminarOrigen As Boolean) As Task(Of Integer) Implements IRapportService.CopiarSeguimientos
        Using client = _clienteApiFactory.Crear()
            If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
            End If
            Dim request = New With {
                .Empresa = empresa,
                .ClienteOrigen = clienteOrigen,
                .ContactoOrigen = contactoOrigen,
                .ClienteDestino = clienteDestino,
                .ContactoDestino = contactoDestino,
                .EliminarOrigen = eliminarOrigen
            }
            Dim content As HttpContent = New StringContent(JsonConvert.SerializeObject(request), Encoding.UTF8, "application/json")

            Dim response = Await client.PostAsync("SeguimientosClientes/Copiar", content)

            If response.IsSuccessStatusCode Then
                Dim respuesta = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of Integer)(respuesta)
            Else
                Dim respuestaError = Await response.Content.ReadAsStringAsync()
                Dim detallesError As JObject = JsonConvert.DeserializeObject(Of Object)(respuestaError)
                Dim contenido As String = HttpErrorHelper.ParsearErrorHttp(detallesError)
                Throw New Exception("Error al copiar seguimientos" + vbCr + contenido)
            End If
        End Using
    End Function

    Public Async Function CargarDetalleVentasProducto(clienteId As String, filtro As String, modoComparativa As String, agruparPor As String) As Task(Of ResumenVentasClienteResponse) Implements IRapportService.CargarDetalleVentasProducto
        Dim url = $"ventascliente/resumen/detalle?clienteId={clienteId}&filtro={Uri.EscapeDataString(filtro)}&modoComparativa={modoComparativa}&agruparPor={agruparPor}"
        Try
            Using client As New Net.Http.HttpClient()
                client.BaseAddress = New Uri(configuracion.servidorAPI)
                If Not Await _servicioAutenticacion.ConfigurarAutorizacion(client) Then
                    Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                End If
                Dim response = Await client.GetAsync(url)
                Dim unused = response.EnsureSuccessStatusCode()
                Dim json = Await response.Content.ReadAsStringAsync()
                Return JsonConvert.DeserializeObject(Of ResumenVentasClienteResponse)(json)
            End Using
        Catch ex As Exception
            Throw New ApplicationException("Error al cargar detalle de ventas por producto: " & ex.Message, ex)
        End Try
    End Function

    ''' <summary>
    ''' NestoAPI#593: GET api/ChequesRegalo/Resumen (la campaña en curso, filtrada por lo que puede ver el usuario). Nothing si
    ''' no hay campaña (404), si la API publicada aún no lo tiene o si falla: la pestaña de cheques no sale.
    ''' </summary>
    Public Async Function CargarResumenChequesRegalo() As Task(Of ResumenChequesRegalo) Implements IRapportService.CargarResumenChequesRegalo
        Try
            Using client = _clienteApiFactory.Crear()
                Dim response As HttpResponseMessage = Await client.GetAsync($"ChequesRegalo/Resumen?empresa={Constantes.Empresas.EMPRESA_DEFECTO}")
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                Return If(String.IsNullOrWhiteSpace(respuesta), Nothing, JsonConvert.DeserializeObject(Of ResumenChequesRegalo)(respuesta))
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>NestoAPI#593: GET api/ChequesRegalo/Pendientes?vendedor= (los cheques sin usar de ese vendedor). Nunca Nothing.</summary>
    Public Async Function CargarChequesRegaloPendientes(vendedor As String) As Task(Of List(Of ChequeRegaloPendiente)) Implements IRapportService.CargarChequesRegaloPendientes
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage
            Try
                response = Await client.GetAsync($"ChequesRegalo/Pendientes?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&vendedor={Uri.EscapeDataString(If(vendedor, String.Empty).Trim())}")
            Catch ex As Exception
                Throw New Exception($"No se han podido cargar los cheques regalo pendientes de {vendedor}", ex)
            End Try
            If response.StatusCode = System.Net.HttpStatusCode.NotFound Then
                Return New List(Of ChequeRegaloPendiente)
            End If
            Dim respuesta As String = Await response.Content.ReadAsStringAsync()
            If Not response.IsSuccessStatusCode Then
                Dim mensaje As String = respuesta
                Try
                    Dim detallesError As JObject = JsonConvert.DeserializeObject(Of JObject)(respuesta)
                    mensaje = HttpErrorHelper.ParsearErrorHttp(detallesError)
                Catch
                End Try
                Throw New Exception($"No se han podido cargar los cheques regalo pendientes de {vendedor}: {mensaje}")
            End If
            Dim lista = If(String.IsNullOrWhiteSpace(respuesta), Nothing, JsonConvert.DeserializeObject(Of List(Of ChequeRegaloPendiente))(respuesta))
            Return If(lista, New List(Of ChequeRegaloPendiente))
        End Using
    End Function

    ''' <summary>
    ''' Sugerencia 1539: GET api/Cupones/Resumen (todos los cupones de la empresa, filtrados por lo que puede ver el usuario).
    ''' Nothing si la API publicada aún no lo tiene (404), si no deja (403) o si falla: la pestaña «Cupones» lo dice y ya.
    ''' </summary>
    Public Async Function CargarResumenCupones() As Task(Of ResumenCupones) Implements IRapportService.CargarResumenCupones
        Try
            Using client = _clienteApiFactory.Crear()
                Dim response As HttpResponseMessage = Await client.GetAsync($"Cupones/Resumen?empresa={Constantes.Empresas.EMPRESA_DEFECTO}")
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                Return If(String.IsNullOrWhiteSpace(respuesta), Nothing, JsonConvert.DeserializeObject(Of ResumenCupones)(respuesta))
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Sugerencia 1539: GET api/Cupones/Pendientes?vendedor= (los cupones sin gastar de ese vendedor, el que caduca antes
    ''' primero). Lista vacía si no hay ninguno; Nothing si la API no lo tiene (404), no deja (403) o falla.
    ''' </summary>
    Public Async Function CargarCuponesPendientes(vendedor As String) As Task(Of List(Of CuponPendiente)) Implements IRapportService.CargarCuponesPendientes
        Try
            Using client = _clienteApiFactory.Crear()
                Dim response As HttpResponseMessage = Await client.GetAsync($"Cupones/Pendientes?empresa={Constantes.Empresas.EMPRESA_DEFECTO}&vendedor={Uri.EscapeDataString(If(vendedor, String.Empty).Trim())}")
                If Not response.IsSuccessStatusCode Then
                    Return Nothing
                End If
                Dim respuesta As String = Await response.Content.ReadAsStringAsync()
                Dim lista = If(String.IsNullOrWhiteSpace(respuesta), Nothing, JsonConvert.DeserializeObject(Of List(Of CuponPendiente))(respuesta))
                Return If(lista, New List(Of CuponPendiente))
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>NestoAPI#593: el PDF de la factura que generó el cheque (GET api/Facturas, como el extracto de cliente).</summary>
    Public Async Function DescargarFacturaPdf(empresa As String, numeroFactura As String) As Task(Of Byte()) Implements IRapportService.DescargarFacturaPdf
        Using client = _clienteApiFactory.Crear()
            Dim response As HttpResponseMessage = Await client.GetAsync(
                $"Facturas?empresa={Uri.EscapeDataString(If(empresa, String.Empty).Trim())}&numeroFactura={Uri.EscapeDataString(If(numeroFactura, String.Empty).Trim())}")
            If Not response.IsSuccessStatusCode Then
                Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                Dim mensaje As String = cuerpo
                Try
                    mensaje = HttpErrorHelper.ParsearErrorHttp(JsonConvert.DeserializeObject(Of JObject)(cuerpo))
                Catch
                End Try
                Throw New Exception($"No se ha podido obtener la factura {numeroFactura?.Trim()}: {mensaje}")
            End If
            Dim pdf As Byte() = Await response.Content.ReadAsByteArrayAsync()
            If pdf Is Nothing OrElse pdf.Length = 0 Then
                Throw New Exception($"El servidor no ha devuelto el PDF de la factura {numeroFactura?.Trim()}.")
            End If
            Return pdf
        End Using
    End Function
    ''' <summary>Sugerencia 830: el texto que manda la API en un error (cadena JSON, {Message} o texto plano), o uno genérico con el código.</summary>
    Friend Shared Function MotivoResumen(cuerpo As String, codigo As Integer) As String
        If Not String.IsNullOrWhiteSpace(cuerpo) Then
            Try
                Dim token = Newtonsoft.Json.Linq.JToken.Parse(cuerpo)
                If token.Type = Newtonsoft.Json.Linq.JTokenType.String Then Return token.ToString()
                Dim mensaje = token("Message")?.ToString()
                If Not String.IsNullOrWhiteSpace(mensaje) Then Return mensaje
            Catch
                Return cuerpo.Trim()
            End Try
        End If
        Return $"No se ha podido generar el resumen (error {codigo} del servidor)."
    End Function
End Class

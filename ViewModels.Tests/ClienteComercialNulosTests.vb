Imports System.Collections.ObjectModel
Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks
Imports ControlesUsuario.Dialogs
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta
Imports Nesto.Modulos.Rapports
Imports Nesto.ViewModels
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

' Sugerencia 1691 (Manuel, 15/12/26): los contactos en nulo (estado -1) no salían en el buscador de la ficha comercial y no
' se podían recuperar. Casilla «Ver también los nulos» (incluirNulos=true), «Nulo» en la lista y la ficha se relee tras
' guardar (al anular la API deja el vendedor en NV aunque se mande otro).
<TestClass()>
Public Class ClienteComercialNulosTests

    Private Class ApiFalsa
        Inherits HttpMessageHandler

        Public ReadOnly Peticiones As New List(Of (Metodo As String, Url As String, Cuerpo As String))
        Public Property Respuesta As Func(Of HttpRequestMessage, Task(Of HttpResponseMessage)) =
            Function(r) Task.FromResult(New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StringContent("[]")})

        Protected Overrides Async Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            Dim cuerpo As String = If(request.Content Is Nothing, Nothing, Await request.Content.ReadAsStringAsync())
            SyncLock Peticiones
                Peticiones.Add((request.Method.Method, request.RequestUri.PathAndQuery, cuerpo))
            End SyncLock
            Return Await Respuesta.Invoke(request)
        End Function

        Public Function Gets() As List(Of String)
            Return Peticiones.Where(Function(p) p.Metodo = "GET").Select(Function(p) p.Url).ToList()
        End Function

        Public Function Puts() As List(Of JObject)
            Return Peticiones.Where(Function(p) p.Metodo = "PUT").Select(Function(p) JObject.Parse(p.Cuerpo)).ToList()
        End Function
    End Class

    Private _servicio As IClienteComercialService
    Private _dialogos As IServicioDialogos
    Private _api As ApiFalsa
    Private _factoria As IClienteApiFactory
    Private _configuracion As IConfiguracion

    <TestInitialize()>
    Public Sub Initialize()
        _servicio = A.Fake(Of IClienteComercialService)()
        _dialogos = A.Fake(Of IServicioDialogos)()
        _configuracion = A.Fake(Of IConfiguracion)()
        A.CallTo(Function() _configuracion.usuario).Returns("NUEVAVISION\Manuel")
        A.CallTo(Function() _configuracion.leerParametro(A(Of String).Ignored, Parametros.Claves.PermitirVerClientesTodosLosVendedores)).Returns(Task.FromResult("1"))
        _api = New ApiFalsa()
        _factoria = A.Fake(Of IClienteApiFactory)()
        A.CallTo(Function() _factoria.Crear()).ReturnsLazily(Function() New HttpClient(_api, False) With {
            .BaseAddress = New Uri("http://localhost/api/")
        })
        A.CallTo(Sub() _dialogos.ShowDialog("ConfirmationDialog", A(Of ParametrosDialogo).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
            .Invokes(Sub(nombre As String, parametros As ParametrosDialogo, callback As Action(Of ResultadoDialogo)) callback(New ResultadoDialogo(ResultadoBoton.OK)))
    End Sub

    Private Function Comercial() As ClienteComercialViewModel
        Dim autenticacion = A.Fake(Of IServicioAutenticacion)()
        Return New ClienteComercialViewModel(_configuracion, _dialogos, _servicio, A.Fake(Of IRapportService)(), autenticacion) With {
            .ClienteApiFactory = _factoria
        }
    End Function

    ''' <summary>La búsqueda como en pantalla: el texto puesto en la barra y la búsqueda a la API.</summary>
    Private Shared Async Function Buscar(vm As ClienteComercialViewModel, texto As String) As Task
        vm.ListaClientesFiltrable.FiltrosPuestos = New ObservableCollection(Of String) From {texto}
        Await vm.BuscarClientesAsync(texto)
    End Function

    Private Shared Function Ficha(estado As Integer, vendedor As String) As ClienteJson
        Return New ClienteJson With {
            .empresa = "1", .cliente = "24971", .contacto = "0", .nombre = "PELUQUERÍA ROSA", .estado = estado, .vendedor = vendedor, .pais = "ES",
            .VendedoresGrupoProducto = New ObservableCollection(Of VendedorGrupoProductoDTO)()
        }
    End Function

    <TestMethod()>
    Public Sub LaCasilla_AlAbrir_EstaDesmarcada()
        Assert.IsFalse(Comercial().VerTambienNulos)
    End Sub

    <TestMethod()>
    Public Async Function SinLaCasilla_LaBusquedaNoPideLosNulos() As Task
        Dim vm = Comercial()
        vm.ListaClientesFiltrable = New ColeccionFiltrable()

        Await Buscar(vm, "rosa peluquería")

        Dim url As String = _api.Gets().Single()
        Assert.IsFalse(url.Contains("incluirNulos"), url)
        StringAssert.EndsWith(url, "filtro=rosa%20peluquer%C3%ADa")
    End Function

    <TestMethod()>
    Public Async Function ConLaCasilla_LaBusquedaPideLosNulos() As Task
        Dim vm = Comercial()
        vm.ListaClientesFiltrable = New ColeccionFiltrable()
        vm.VerTambienNulos = True
        Assert.IsNull(vm.BusquedaRepetida, "Sin nada buscado, marcarla no busca")

        Await Buscar(vm, "rosa")

        StringAssert.EndsWith(_api.Gets().Single(), "filtro=rosa&incluirNulos=true")
    End Function

    <TestMethod()>
    Public Async Function AlCambiarLaCasilla_ConUnTextoYaBuscado_SeRepiteLaBusqueda() As Task
        Dim vm = Comercial()
        vm.ListaClientesFiltrable = New ColeccionFiltrable()
        _api.Respuesta = Function(r)
                             Dim json As String = If(r.RequestUri.Query.Contains("incluirNulos=true"),
                                 "[{""empresa"":""1"",""cliente"":""1"",""contacto"":""0"",""estado"":0},{""empresa"":""1"",""cliente"":""24971"",""contacto"":""0"",""estado"":-1,""nombreEstado"":""Nulo""}]",
                                 "[{""empresa"":""1"",""cliente"":""1"",""contacto"":""0"",""estado"":0}]")
                             Return Task.FromResult(New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StringContent(json)})
                         End Function
        Await Buscar(vm, "rosa")
        vm.ListaClientesFiltrable.FiltrosPuestos.Add("madrid") ' un filtro puesto encima, en local

        vm.VerTambienNulos = True
        Await vm.BusquedaRepetida

        StringAssert.EndsWith(_api.Gets().Last(), "filtro=rosa&incluirNulos=true")
        Assert.AreEqual(2, vm.ListaClientesFiltrable.ListaOriginal.Count)
        Dim nulo = CType(vm.ListaClientesFiltrable.ListaOriginal.Last(), ClienteJson)
        Assert.IsTrue(nulo.EsNulo)
        Assert.AreEqual("Nulo", nulo.TextoEstadoNulo)
        CollectionAssert.AreEqual({"rosa"}, vm.ListaClientesFiltrable.FiltrosPuestos.ToArray(), "La lista vuelve a ser la de la API")

        vm.VerTambienNulos = False
        Await vm.BusquedaRepetida
        Assert.IsFalse(_api.Gets().Last().Contains("incluirNulos"))
        Assert.AreEqual(1, vm.ListaClientesFiltrable.ListaOriginal.Count)
    End Function

    ' Revisión de 8d2bde85: sin «vendedor» la API va por la acción del índice, que ignora incluirNulos. Las cuatro combinaciones.
    <TestMethod()>
    Public Sub Url_PuedeVerTodos_SinCasilla_ComoHoySinVendedor()
        Assert.AreEqual("Clientes?empresa=1&filtro=rosa", ClienteComercialViewModel.UrlBusquedaClientes(True, "PA", "rosa", False))
    End Sub

    <TestMethod()>
    Public Sub Url_PuedeVerTodos_ConCasilla_LlevaVendedorVacio()
        Assert.AreEqual("Clientes?empresa=1&vendedor=&filtro=rosa&incluirNulos=true", ClienteComercialViewModel.UrlBusquedaClientes(True, "PA", "rosa", True))
    End Sub

    <TestMethod()>
    Public Sub Url_SinPermiso_SinCasilla_ComoHoyConSuVendedor()
        Assert.AreEqual("Clientes?empresa=1&vendedor=PA&filtro=rosa", ClienteComercialViewModel.UrlBusquedaClientes(False, "PA", "rosa", False))
    End Sub

    <TestMethod()>
    Public Sub Url_SinPermiso_ConCasilla_ConSuVendedor()
        Assert.AreEqual("Clientes?empresa=1&vendedor=PA&filtro=rosa&incluirNulos=true", ClienteComercialViewModel.UrlBusquedaClientes(False, "PA", "rosa", True))
    End Sub

    <TestMethod()>
    Public Async Function ConElParametroDeVerTodos_YLaCasilla_LaBusquedaRealLlevaVendedorVacio() As Task
        Dim vm = Comercial() ' el parámetro PermitirVerClientesTodosLosVendedores = 1, como la oficina
        vm.ListaClientesFiltrable = New ColeccionFiltrable()
        vm.VerTambienNulos = True

        Await Buscar(vm, "rosa")

        StringAssert.EndsWith(_api.Gets().Single(), "/api/Clientes?empresa=1&vendedor=&filtro=rosa&incluirNulos=true")
    End Function

    <TestMethod()>
    Public Async Function TrasRecuperar_LaFilaDeLaListaDejaDeSerNula_SinPerderLaSeleccion() As Task
        Dim lecturas As Integer = 0
        A.CallTo(Function() _servicio.LeerCliente("1", "24971", "0")).ReturnsLazily(Function()
                                                                                        lecturas += 1
                                                                                        Return Task.FromResult(If(lecturas <= 2, Ficha(-1, "NV"), Ficha(0, "PA")))
                                                                                    End Function)
        Dim vm = Comercial()
        Dim fila As New ClienteJson With {.empresa = "1", .cliente = "24971", .contacto = "0", .estado = -1, .nombreEstado = "Nulo"}
        Dim avisos As New List(Of String)
        AddHandler fila.PropertyChanged, Sub(s, e) avisos.Add(e.PropertyName)
        vm.clienteActivoDTO = fila ' como al hacer clic en la lista (lanza la carga)
        Await vm.ActualizarClienteAsync("1", "24971", "0")
        vm.cargarVendedoresPorGrupo()
        Dim lecturasAntes As Integer = lecturas

        vm.clienteActivo.estado = 0
        vm.clienteServidor.vendedor = "PA"
        Await vm.GuardarFichaComercialAsync()

        Assert.AreSame(fila, vm.clienteActivoDTO, "La selección no cambia")
        Assert.AreEqual(0, fila.estado)
        Assert.IsFalse(fila.EsNulo)
        Assert.IsNull(fila.TextoEstadoNulo)
        CollectionAssert.Contains(avisos, NameOf(ClienteJson.EsNulo), "La lista se entera y repinta la fila")
        Assert.AreEqual(lecturasAntes + 1, lecturas, "Una sola relectura: no se vuelve a cargar la ficha en bucle")
    End Function

    <TestMethod()>
    Public Async Function AlCambiarLaCasilla_ConLosFiltrosQuitados_NoBusca() As Task
        Dim vm = Comercial()
        vm.ListaClientesFiltrable = New ColeccionFiltrable()
        Await Buscar(vm, "rosa")
        vm.ListaClientesFiltrable.FiltrosPuestos.Clear()

        vm.VerTambienNulos = True

        Assert.IsNull(vm.BusquedaRepetida)
        Assert.AreEqual(1, _api.Gets().Count)
    End Function

    <TestMethod()>
    Public Sub EnLaLista_ElNuloSeDistingue_YSinNombreDeLaApiPoneNulo()
        Dim nulo As New ClienteJson With {.estado = -1}
        Dim normal As New ClienteJson With {.estado = 0, .nombreEstado = "Visita presencial"}

        Assert.IsTrue(nulo.EsNulo)
        Assert.AreEqual("Nulo", nulo.TextoEstadoNulo, "Con una API anterior no llega nombreEstado")
        Assert.IsFalse(normal.EsNulo)
        Assert.IsNull(normal.TextoEstadoNulo)
    End Sub

    <TestMethod()>
    Public Sub ElNombreDelEstado_NoViajaEnElGuardado()
        Dim json As JObject = JObject.FromObject(New ClienteJson With {.estado = -1, .nombreEstado = "Nulo"})
        Assert.IsNull(json("nombreEstado"))
        Assert.IsNull(json("EsNulo"))
        Assert.IsNull(json("TextoEstadoNulo"))
    End Sub

    <TestMethod()>
    Public Async Function UnNulo_SeAbre_YSeRecuperaConEstadoYVendedor() As Task
        A.CallTo(Function() _servicio.LeerCliente("1", "24971", "0")).ReturnsLazily(Function() Task.FromResult(Ficha(-1, "NV")))
        Dim vm = Comercial()
        Await vm.ActualizarClienteAsync("1", "24971", "0")
        vm.cargarVendedoresPorGrupo()
        Assert.IsNotNull(vm.clienteActivo, "La ficha de un nulo se abre entera")
        Assert.AreEqual(-1, vm.clienteActivo.estado)
        Assert.IsTrue(vm.PuedeEditarComercial)

        vm.clienteActivo.estado = 0
        vm.clienteServidor.vendedor = "PA"
        Await vm.GuardarFichaComercialAsync()

        Dim put As JObject = _api.Puts().Single()
        Assert.AreEqual(0, CInt(put("estado")))
        Assert.AreEqual("PA", CStr(put("vendedor")))
        Assert.AreEqual(-1, CInt(put("original")("estado")))
        Assert.AreEqual("NV", CStr(put("original")("vendedor")))
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function AlRecuperarConElVendedorEnNV_NoSeBloquea() As Task
        A.CallTo(Function() _servicio.LeerCliente("1", "24971", "0")).ReturnsLazily(Function() Task.FromResult(Ficha(-1, "NV")))
        Dim vm = Comercial()
        Await vm.ActualizarClienteAsync("1", "24971", "0")
        vm.cargarVendedoresPorGrupo()

        vm.clienteActivo.estado = 0
        Await vm.GuardarFichaComercialAsync()

        Dim put As JObject = _api.Puts().Single()
        Assert.AreEqual(0, CInt(put("estado")))
        Assert.AreEqual(JTokenType.Null, put("vendedor").Type, "El vendedor no cambia: se queda NV")
        A.CallTo(Sub() _dialogos.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function TrasAnular_LaFichaEnsenaElVendedorQueHaQuedado_YElSiguienteGuardadoNoDaUn409Falso() As Task
        ' La primera lectura, como estaba; después de guardar, lo que ha dejado la API: nulo y con NV
        Dim lecturas As Integer = 0
        A.CallTo(Function() _servicio.LeerCliente("1", "24971", "0")).ReturnsLazily(Function()
                                                                                        lecturas += 1
                                                                                        Return Task.FromResult(If(lecturas = 1, Ficha(0, "PA"), Ficha(-1, "NV")))
                                                                                    End Function)
        Dim vm = Comercial()
        Await vm.ActualizarClienteAsync("1", "24971", "0")
        vm.cargarVendedoresPorGrupo()

        vm.clienteActivo.estado = -1
        Await vm.GuardarFichaComercialAsync()

        Assert.AreEqual(2, lecturas, "Tras guardar se relee la ficha")
        Assert.AreEqual("NV", vm.clienteServidor.vendedor)
        Assert.AreEqual(-1, vm.clienteActivo.estado)

        ' Se recupera: el «original» es lo que hay de verdad (NV), no el PA de antes
        vm.clienteActivo.estado = 0
        vm.clienteServidor.vendedor = "PA"
        Await vm.GuardarFichaComercialAsync()
        Dim segundo As JObject = _api.Puts().Last()
        Assert.AreEqual("NV", CStr(segundo("original")("vendedor")))
        Assert.AreEqual(-1, CInt(segundo("original")("estado")))
    End Function

    <TestMethod()>
    Public Async Function SiNoSePuedeReleerTrasGuardar_SeAvisaYNoSeVaciaLaFicha() As Task
        Dim lecturas As Integer = 0
        A.CallTo(Function() _servicio.LeerCliente("1", "24971", "0")).ReturnsLazily(Function()
                                                                                        lecturas += 1
                                                                                        Return Task.FromResult(If(lecturas = 1, Ficha(0, "PA"), Nothing))
                                                                                    End Function)
        Dim vm = Comercial()
        Await vm.ActualizarClienteAsync("1", "24971", "0")
        vm.cargarVendedoresPorGrupo()

        vm.clienteActivo.estado = -1
        Await vm.GuardarFichaComercialAsync()

        Assert.IsNotNull(vm.clienteActivo)
        StringAssert.StartsWith(vm.mensajeError, "Se ha guardado el cliente 24971, pero no se ha podido volver a leer la ficha")
    End Function
End Class

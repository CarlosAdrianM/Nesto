Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models
Imports Nesto.ViewModels

' NestoAPI#896 (Carlos, 02/12/26): apuntar la gestión hecha con cada recibo candidato a remesa (y su resultado) y el
' grupo de control. Campos aditivos: con una API anterior la pantalla queda como estaba, sin botón de apuntar.
<TestClass()>
Public Class GestionImpagosRemesaTests

    Private Shared Function Candidato(id As Integer, Optional cliente As String = "1001", Optional documento As String = "NV26/1",
                                      Optional efecto As String = "1", Optional preseleccionado As Boolean = True) As EfectoCandidatoModel
        Return New EfectoCandidatoModel With {
            .Id = id, .Cliente = cliente, .Contacto = "0", .Documento = documento, .Efecto = efecto,
            .Preseleccionado = preseleccionado, .ImportePendiente = 100D
        }
    End Function

    Private Shared Function Opciones() As OpcionesGestionImpagoModel
        Return New OpcionesGestionImpagoModel With {
            .Canales = New List(Of OpcionCanalGestionImpagoModel) From {
                New OpcionCanalGestionImpagoModel With {.Codigo = "Correo", .Texto = "Correo"},
                New OpcionCanalGestionImpagoModel With {.Codigo = "Llamada", .Texto = "Llamada"},
                New OpcionCanalGestionImpagoModel With {.Codigo = "WhatsApp", .Texto = "WhatsApp"}
            },
            .Resultados = New List(Of OpcionResultadoGestionImpagoModel) From {
                New OpcionResultadoGestionImpagoModel With {.Codigo = "NoContesta", .Texto = "No contesta", .Canales = New List(Of String) From {"Llamada"}},
                New OpcionResultadoGestionImpagoModel With {.Codigo = "Pagara", .Texto = "Dice que pagará", .Canales = New List(Of String) From {"Llamada", "WhatsApp"}},
                New OpcionResultadoGestionImpagoModel With {.Codigo = "Leido", .Texto = "Leído sin respuesta", .Canales = New List(Of String) From {"WhatsApp"}},
                New OpcionResultadoGestionImpagoModel With {.Codigo = "Otro", .Texto = "Otro", .Canales = New List(Of String) From {"Llamada", "WhatsApp", "Correo"}, .NotaObligatoria = True}
            }
        }
    End Function

    Private Shared Function Respuesta(ParamArray efectos As EfectoRiesgoImpagoModel()) As CandidatosRiesgoImpagosModel
        Return New CandidatosRiesgoImpagosModel With {
            .ConModelo = True,
            .VersionModelo = "v7",
            .Total = New TotalRiesgoImpagosModel With {.Recibos = efectos.Length, .Llamadas = 1, .WhatsApps = 0, .Control = 1},
            .Umbrales = New UmbralesRiesgoImpagosModel With {.LlamarDesde = 0.3, .WhatsAppDesde = 0.05, .ControlPorcentaje = 10},
            .Efectos = efectos.ToList(),
            .OpcionesGestion = Opciones()
        }
    End Function

    Private Shared Function Efecto(numOrden As Integer, accion As String, Optional control As Boolean = False,
                                   Optional gestion As GestionImpagoModel = Nothing, Optional gestiones As Integer? = Nothing) As EfectoRiesgoImpagoModel
        Return New EfectoRiesgoImpagoModel With {
            .NumOrden = numOrden, .Nombre = "Peluquería Ana ", .Probabilidad = 0.4, .Tramo = "≥ 30 %",
            .Accion = accion, .TextoAccion = accion & " (texto)", .GrupoControl = control,
            .AccionSinControl = If(control, "Llamar", Nothing), .Gestion = gestion, .Gestiones = gestiones
        }
    End Function

    Private Shared Function Gestion(Optional canal As String = "Llamada", Optional resultado As String = "NoContesta",
                                    Optional textoResultado As String = "No contesta", Optional nota As String = Nothing,
                                    Optional numOrden As Integer = 0) As GestionImpagoModel
        Return New GestionImpagoModel With {
            .Id = 1, .NumOrden = numOrden, .Fecha = New Date(2026, 12, 2, 10, 15, 0), .Usuario = "NUEVAVISION\Ana",
            .Canal = canal, .Resultado = resultado, .TextoResultado = textoResultado, .Nota = nota
        }
    End Function

#Region "Lectura de la API"

    <TestMethod()>
    Public Sub Json_LosCamposNuevos_SeLeen()
        Dim r = Newtonsoft.Json.JsonConvert.DeserializeObject(Of CandidatosRiesgoImpagosModel)(
            "{""ConModelo"":true,""VersionModelo"":""v7"",""Total"":{""Recibos"":2,""Control"":1},""Umbrales"":{""ControlPorcentaje"":10}," &
            """Efectos"":[{""NumOrden"":10,""Accion"":""Correo"",""GrupoControl"":true,""AccionSinControl"":""Llamar"",""Gestiones"":2," &
            """Gestion"":{""Id"":5,""Fecha"":""2026-12-02T10:15:00"",""Usuario"":""Ana"",""Canal"":""Llamada"",""Resultado"":""NoContesta""," &
            """TextoResultado"":""No contesta"",""Nota"":""Volver a llamar el lunes""}}]," &
            """OpcionesGestion"":{""Canales"":[{""Codigo"":""Llamada"",""Texto"":""Llamada""}]," &
            """Resultados"":[{""Codigo"":""Otro"",""Texto"":""Otro"",""Canales"":[""Llamada""],""NotaObligatoria"":true}]}}")

        Assert.AreEqual(1, r.Total.Control)
        Assert.AreEqual(10, r.Umbrales.ControlPorcentaje)
        Dim e = r.Efectos.Single()
        Assert.IsTrue(e.GrupoControl)
        Assert.AreEqual("Llamar", e.AccionSinControl)
        Assert.AreEqual(2, e.Gestiones)
        Assert.AreEqual(5, e.Gestion.Id)
        Assert.AreEqual("Volver a llamar el lunes", e.Gestion.Nota)
        Assert.AreEqual("Llamada", r.OpcionesGestion.Canales.Single().Codigo)
        Assert.IsTrue(r.OpcionesGestion.Resultados.Single().NotaObligatoria)
        CollectionAssert.AreEqual({"Llamada"}, r.OpcionesGestion.Resultados.Single().Canales)
    End Sub

    <TestMethod()>
    Public Sub Json_SinLosCamposNuevos_TodoVacioYNoSeOfreceApuntar()
        Dim r = Newtonsoft.Json.JsonConvert.DeserializeObject(Of CandidatosRiesgoImpagosModel)(
            "{""ConModelo"":true,""Total"":{""Recibos"":1},""Efectos"":[{""NumOrden"":10,""Probabilidad"":0.4,""Accion"":""Llamar""}]}")
        Assert.IsNull(r.OpcionesGestion)
        Assert.IsNull(r.Total.Control)
        Assert.IsFalse(r.Efectos.Single().GrupoControl)
        Assert.IsNull(r.Efectos.Single().Gestion)
        Assert.IsNull(r.Efectos.Single().Gestiones)
        Assert.IsFalse(RiesgoImpagosRemesa.HayOpcionesGestion(r.OpcionesGestion))

        Dim c = Candidato(10)
        RiesgoImpagosRemesa.Casar({c}, r)
        Assert.IsFalse(c.GrupoControl)
        Assert.IsNull(c.Gestion)
        Assert.AreEqual(0, c.NumeroGestiones)
        Assert.IsNull(c.TextoGestion)
        Assert.IsNull(c.AyudaGestion)
        Assert.IsFalse(RiesgoImpagosRemesa.ComponerResumenAcciones(r, {c}).Contains("control"))
    End Sub

    <TestMethod()>
    Public Sub HayOpcionesGestion_VacioONulo_NoSeOfrece()
        Assert.IsFalse(RiesgoImpagosRemesa.HayOpcionesGestion(Nothing))
        Assert.IsFalse(RiesgoImpagosRemesa.HayOpcionesGestion(New OpcionesGestionImpagoModel()))
        Dim sinResultados = Opciones()
        sinResultados.Resultados.Clear()
        Assert.IsFalse(RiesgoImpagosRemesa.HayOpcionesGestion(sinResultados))
        Assert.IsTrue(RiesgoImpagosRemesa.HayOpcionesGestion(Opciones()))
    End Sub

    <TestMethod()>
    Public Sub Casar_PoneControlNombreYLaUltimaGestion()
        Dim c1 = Candidato(10)
        Dim c2 = Candidato(11)
        Dim r = Respuesta(
            Efecto(10, "Correo", control:=True),
            Efecto(11, "Llamar", gestion:=Gestion(nota:="Volver a llamar el lunes"), gestiones:=3))

        RiesgoImpagosRemesa.Casar({c1, c2}, r)

        Assert.IsTrue(c1.GrupoControl)
        Assert.AreEqual("Peluquería Ana", c1.NombreCliente)
        Assert.IsNull(c1.TextoGestion)
        Assert.IsFalse(c2.GrupoControl)
        Assert.AreEqual(3, c2.NumeroGestiones)
        Assert.AreEqual("Llamada · No contesta · 02/12 10:15 · Ana", c2.TextoGestion)
        Assert.AreEqual("Volver a llamar el lunes" & Environment.NewLine & "3 gestiones", c2.AyudaGestion)
    End Sub

#End Region

#Region "Columna «Gestión»"

    <TestMethod()>
    Public Sub TextoGestion_ConLosTextosDeLaApi()
        Dim opc = Opciones()
        opc.Canales.Single(Function(c) c.Codigo = "Llamada").Texto = "Llamada de teléfono"
        Assert.AreEqual("Llamada de teléfono · No contesta · 02/12 10:15 · Ana",
                        RiesgoImpagosRemesa.ComponerTextoGestion(Gestion(), opc))

        ' Sin TextoResultado, el texto del resultado en las opciones; sin opciones, los códigos.
        Assert.AreEqual("Llamada de teléfono · Dice que pagará · 02/12 10:15 · Ana",
                        RiesgoImpagosRemesa.ComponerTextoGestion(Gestion(resultado:="Pagara", textoResultado:=Nothing), opc))
        Assert.AreEqual("Llamada · Pagara · 02/12 10:15 · Ana",
                        RiesgoImpagosRemesa.ComponerTextoGestion(Gestion(resultado:="Pagara", textoResultado:=Nothing), Nothing))
        Assert.IsNull(RiesgoImpagosRemesa.ComponerTextoGestion(Nothing, opc))
    End Sub

    <TestMethod()>
    Public Sub AyudaGestion_NotaYCuantas()
        Assert.AreEqual("Nota", RiesgoImpagosRemesa.ComponerAyudaGestion(Gestion(nota:=" Nota "), 1))
        Assert.AreEqual("2 gestiones", RiesgoImpagosRemesa.ComponerAyudaGestion(Gestion(), 2))
        Assert.IsNull(RiesgoImpagosRemesa.ComponerAyudaGestion(Gestion(), 1))
        Assert.IsNull(RiesgoImpagosRemesa.ComponerAyudaGestion(Nothing, 0))
    End Sub

#End Region

#Region "Opciones del diálogo"

    <TestMethod()>
    Public Sub ResultadosDelCanal_SoloLosPermitidos()
        Dim opc = Opciones()
        CollectionAssert.AreEqual({"NoContesta", "Pagara", "Otro"}, RiesgoImpagosRemesa.ResultadosDelCanal(opc, "Llamada").Select(Function(r) r.Codigo).ToList())
        CollectionAssert.AreEqual({"Pagara", "Leido", "Otro"}, RiesgoImpagosRemesa.ResultadosDelCanal(opc, "whatsapp").Select(Function(r) r.Codigo).ToList())
        CollectionAssert.AreEqual({"Otro"}, RiesgoImpagosRemesa.ResultadosDelCanal(opc, "Correo").Select(Function(r) r.Codigo).ToList())
        Assert.AreEqual(0, RiesgoImpagosRemesa.ResultadosDelCanal(opc, Nothing).Count)
    End Sub

    <TestMethod()>
    Public Sub CanalPorDefecto_SegunLaAccionRecomendada()
        Dim opc = Opciones()
        Assert.AreEqual("Llamada", RiesgoImpagosRemesa.CanalPorDefecto(opc, "Llamar"))
        Assert.AreEqual("WhatsApp", RiesgoImpagosRemesa.CanalPorDefecto(opc, "WhatsApp"))
        Assert.AreEqual("Correo", RiesgoImpagosRemesa.CanalPorDefecto(opc, "Correo"), "si no, el primero")
        Assert.AreEqual("Correo", RiesgoImpagosRemesa.CanalPorDefecto(opc, Nothing))
        Assert.IsNull(RiesgoImpagosRemesa.CanalPorDefecto(Nothing, "Llamar"))
    End Sub

    <TestMethod()>
    Public Sub NotaValida_ObligatoriaYLongitud()
        Dim otro = Opciones().Resultados.Single(Function(r) r.Codigo = "Otro")
        Dim noContesta = Opciones().Resultados.Single(Function(r) r.Codigo = "NoContesta")
        Assert.IsFalse(RiesgoImpagosRemesa.NotaValida(otro, "  "))
        Assert.IsTrue(RiesgoImpagosRemesa.NotaValida(otro, "Ha cambiado de banco"))
        Assert.IsTrue(RiesgoImpagosRemesa.NotaValida(noContesta, Nothing))
        Assert.IsFalse(RiesgoImpagosRemesa.NotaValida(noContesta, New String("x"c, 501)))
    End Sub

    <TestMethod()>
    Public Sub Dialogo_PreseleccionaElCanalYFiltraLosResultados()
        Dim c = Candidato(10)
        c.Accion = "Llamar"
        c.NombreCliente = "Peluquería Ana"
        Dim vm As New ApuntarGestionImpagoDialogViewModel()
        vm.Cargar(Opciones(), c, {c})

        Assert.AreEqual("Cliente 1001 · Peluquería Ana", vm.Cabecera)
        Assert.AreEqual("Llamada", vm.CanalSeleccionado)
        CollectionAssert.AreEqual({"NoContesta", "Pagara", "Otro"}, vm.Resultados.Select(Function(r) r.Codigo).ToList())
        Assert.IsFalse(vm.MostrarTodos, "con un solo recibo no hay casilla")
        Assert.IsFalse(vm.AceptarCommand.CanExecute(Nothing), "falta el resultado")

        vm.ResultadoSeleccionado = "NoContesta"
        Assert.IsTrue(vm.AceptarCommand.CanExecute(Nothing))

        ' Al pasar a WhatsApp, «No contesta» ya no vale y hay que elegir otro.
        vm.CanalSeleccionado = "WhatsApp"
        CollectionAssert.AreEqual({"Pagara", "Leido", "Otro"}, vm.Resultados.Select(Function(r) r.Codigo).ToList())
        Assert.IsNull(vm.ResultadoSeleccionado)
        Assert.IsFalse(vm.AceptarCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Sub Dialogo_NotaObligatoria()
        Dim c = Candidato(10)
        c.Accion = "WhatsApp"
        Dim vm As New ApuntarGestionImpagoDialogViewModel()
        vm.Cargar(Opciones(), c, {c})
        Assert.AreEqual("WhatsApp", vm.CanalSeleccionado)

        vm.ResultadoSeleccionado = "Otro"
        Assert.IsTrue(vm.NotaObligatoria)
        Assert.IsFalse(vm.AceptarCommand.CanExecute(Nothing))
        Assert.AreEqual("Con este resultado hace falta escribir una nota.", vm.Aviso)

        vm.Nota = "Dice que ha cambiado de banco"
        Assert.IsTrue(vm.AceptarCommand.CanExecute(Nothing))
        Assert.IsNull(vm.Aviso)
    End Sub

    <TestMethod()>
    Public Sub Dialogo_TodosLosRecibosDelCliente_YLoQueDevuelve()
        Dim c1 = Candidato(10, documento:="NV26/1")
        c1.Accion = "Llamar"
        Dim c2 = Candidato(11, documento:="NV26/2")
        Dim c3 = Candidato(12, documento:="NV26/3")
        Dim vm As New ApuntarGestionImpagoDialogViewModel()
        Dim resultado As ResultadoDialogo = Nothing
        AddHandler vm.RequestClose, Sub(r) resultado = r
        vm.OnDialogOpened(New ParametrosDialogo From {
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_OPCIONES, Opciones()},
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_CANDIDATO, c1},
            {ApuntarGestionImpagoDialogViewModel.PARAMETRO_RECIBOS_CLIENTE, New List(Of EfectoCandidatoModel) From {c1, c2, c3}}
        })

        Assert.IsTrue(vm.MostrarTodos)
        Assert.IsTrue(vm.TodosLosRecibos, "marcada por defecto")
        Assert.AreEqual("Apuntar en todos los recibos de este cliente (3)", vm.TextoTodos)
        Assert.AreEqual(3, vm.Recibos.Count)
        vm.TodosLosRecibos = False
        Assert.AreEqual(1, vm.Recibos.Count)
        StringAssert.StartsWith(vm.Recibos.Single(), "NV26/1 / 1")

        vm.ResultadoSeleccionado = "Pagara"
        vm.Nota = "  Paga el viernes  "
        vm.AceptarCommand.Execute(Nothing)

        Assert.AreEqual(ResultadoBoton.OK, resultado.Result)
        Assert.AreEqual("Llamada", resultado.Parameters.GetValue(Of String)(ApuntarGestionImpagoDialogViewModel.PARAMETRO_CANAL))
        Assert.AreEqual("Pagara", resultado.Parameters.GetValue(Of String)(ApuntarGestionImpagoDialogViewModel.PARAMETRO_RESULTADO))
        Assert.AreEqual("Paga el viernes", resultado.Parameters.GetValue(Of String)(ApuntarGestionImpagoDialogViewModel.PARAMETRO_NOTA))
        Assert.IsFalse(resultado.Parameters.GetValue(Of Boolean)(ApuntarGestionImpagoDialogViewModel.PARAMETRO_TODOS))
    End Sub

    <TestMethod()>
    Public Sub RecibosDelCliente_MismoClienteSinEspacios()
        Dim a = Candidato(1, cliente:="1001  ")
        Dim b = Candidato(2, cliente:="1001")
        Dim otro = Candidato(3, cliente:="2002")
        CollectionAssert.AreEqual({a, b}, RiesgoImpagosRemesa.RecibosDelCliente({a, otro, b}, b))
    End Sub

#End Region

#Region "Resumen y ayuda"

    <TestMethod()>
    Public Sub ResumenAcciones_ConControl_LoDice()
        Dim c = Candidato(10)
        c.Seleccionado = True
        Dim r = Respuesta(Efecto(10, "Llamar"))
        r.Total.Control = 3
        RiesgoImpagosRemesa.Casar({c}, r)
        StringAssert.EndsWith(RiesgoImpagosRemesa.ComponerResumenAcciones(r, {c}), " 3 de control (no se gestionan).")

        r.Total.Control = 0
        Assert.IsFalse(RiesgoImpagosRemesa.ComponerResumenAcciones(r, {c}).Contains("control"))
    End Sub

    <TestMethod()>
    Public Sub AyudaAcciones_ConPorcentajeDeControl()
        StringAssert.Contains(RiesgoImpagosRemesa.ComponerAyudaAcciones(Respuesta()), "Grupo de control: el 10 %")
    End Sub

#End Region

#Region "ViewModel"

    Private _servicio As IRemesasService
    Private _dialogos As IServicioDialogos
    Private _parametrosDialogo As ParametrosDialogo

    <TestInitialize()>
    Public Sub Initialize()
        _servicio = A.Fake(Of IRemesasService)()
        _dialogos = A.Fake(Of IServicioDialogos)()
        _parametrosDialogo = Nothing
        A.CallTo(Function() _servicio.LeerFechaCargoPropuesta()).Returns(Task.FromResult(#2026-11-30#))
    End Sub

    Private Sub ContestarDialogo(canal As String, resultado As String, nota As String, todos As Boolean)
        A.CallTo(Function() _dialogos.ShowDialogAsync(ApuntarGestionImpagoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)) _
            .ReturnsLazily(Function(nombre As String, p As ParametrosDialogo)
                               _parametrosDialogo = p
                               Return Task.FromResult(New ResultadoDialogo(ResultadoBoton.OK, New ParametrosDialogo From {
                                   {ApuntarGestionImpagoDialogViewModel.PARAMETRO_CANAL, canal},
                                   {ApuntarGestionImpagoDialogViewModel.PARAMETRO_RESULTADO, resultado},
                                   {ApuntarGestionImpagoDialogViewModel.PARAMETRO_NOTA, nota},
                                   {ApuntarGestionImpagoDialogViewModel.PARAMETRO_TODOS, todos}
                               }))
                           End Function)
    End Sub

    Private Async Function CargarViewModel(respuestaRiesgo As CandidatosRiesgoImpagosModel, ParamArray candidatos As EfectoCandidatoModel()) As Task(Of RemesasViewModel)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(candidatos.ToList()))
        A.CallTo(Function() _servicio.LeerRiesgoCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(respuestaRiesgo))
        Dim vm = New RemesasViewModel(A.Fake(Of IConfiguracion)(), _dialogos, _servicio)
        vm.empresaActual = "1  "
        Await vm.CargarCandidatosAsync()
        Await vm.UltimaCargaRiesgo
        Return vm
    End Function

    <TestMethod()>
    Public Async Function VM_ApuntarEnTodosLosRecibosDelCliente_ActualizaSoloEsasFilas() As Task
        Dim vm = Await CargarViewModel(
            Respuesta(Efecto(10, "Llamar"), Efecto(11, "Llamar", control:=True), Efecto(12, "WhatsApp")),
            Candidato(10), Candidato(11, documento:="NV26/2"), Candidato(12, cliente:="2002"))
        Assert.IsTrue(vm.PuedeApuntarGestion)
        Assert.IsTrue(vm.HayColumnaGestion)
        Dim fila10 = vm.ListaCandidatos.Single(Function(c) c.Id = 10)
        Dim listaAntes = vm.ListaCandidatos
        Assert.IsTrue(vm.ApuntarGestionCommand.CanExecute(fila10))

        ContestarDialogo("Llamada", "NoContesta", Nothing, True)
        Dim peticion As ApuntarGestionImpagoModel = Nothing
        A.CallTo(Function() _servicio.ApuntarGestionImpago(A(Of ApuntarGestionImpagoModel).Ignored)) _
            .ReturnsLazily(Function(p As ApuntarGestionImpagoModel)
                               peticion = p
                               Return Task.FromResult(p.Efectos.Select(Function(e) Gestion(numOrden:=e.NumOrden)).ToList())
                           End Function)

        Await vm.ApuntarGestionAsync(fila10)

        ' Al diálogo le llegan las opciones de la API y los dos recibos del cliente 1001.
        Assert.AreEqual(2, _parametrosDialogo.GetValue(Of List(Of EfectoCandidatoModel))(ApuntarGestionImpagoDialogViewModel.PARAMETRO_RECIBOS_CLIENTE).Count)
        ' El POST: empresa sin espacios, la versión del modelo, la acción que se enseñaba y el grupo de control.
        Assert.AreEqual("1", peticion.Empresa)
        Assert.AreEqual("v7", peticion.VersionModelo)
        Assert.AreEqual("Llamada", peticion.Canal)
        Assert.AreEqual("NoContesta", peticion.Resultado)
        CollectionAssert.AreEqual({10, 11}, peticion.Efectos.Select(Function(e) e.NumOrden).ToList())
        Assert.AreEqual("Llamar", peticion.Efectos(0).AccionRecomendada)
        Assert.IsTrue(peticion.Efectos(1).GrupoControl, "en uno de control también se apunta")
        Assert.AreEqual(100D, peticion.Efectos(0).Importe)
        Assert.AreEqual(0.4, peticion.Efectos(0).Probabilidad.Value, 0.0000001)

        ' Las dos filas, con su gestión; la del otro cliente, sin tocar. Sin recargar la lista.
        Assert.AreSame(listaAntes, vm.ListaCandidatos)
        Assert.AreEqual("Llamada · No contesta · 02/12 10:15 · Ana", fila10.TextoGestion)
        Assert.AreEqual(1, fila10.NumeroGestiones)
        Assert.AreEqual("Llamada · No contesta · 02/12 10:15 · Ana", vm.ListaCandidatos.Single(Function(c) c.Id = 11).TextoGestion)
        Assert.IsNull(vm.ListaCandidatos.Single(Function(c) c.Id = 12).TextoGestion)
        Assert.AreEqual("Gestión apuntada en 2 recibos.", vm.mensajeError)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function VM_SoloEsteRecibo_YSumaALasGestionesQueHabia() As Task
        Dim vm = Await CargarViewModel(
            Respuesta(Efecto(10, "Llamar", gestion:=Gestion(), gestiones:=2), Efecto(11, "Llamar")),
            Candidato(10), Candidato(11, documento:="NV26/2"))
        Dim fila10 = vm.ListaCandidatos.Single(Function(c) c.Id = 10)
        ContestarDialogo("WhatsApp", "Pagara", "Paga el viernes", False)
        A.CallTo(Function() _servicio.ApuntarGestionImpago(A(Of ApuntarGestionImpagoModel).Ignored)) _
            .ReturnsLazily(Function(p As ApuntarGestionImpagoModel)
                               Return Task.FromResult(p.Efectos.Select(Function(e) Gestion("WhatsApp", "Pagara", "Dice que pagará", "Paga el viernes", e.NumOrden)).ToList())
                           End Function)

        Await vm.ApuntarGestionAsync(fila10)

        A.CallTo(Function() _servicio.ApuntarGestionImpago(A(Of ApuntarGestionImpagoModel).That.Matches(
            Function(p) p.Efectos.Count = 1 AndAlso p.Efectos(0).NumOrden = 10 AndAlso p.Nota = "Paga el viernes"))).MustHaveHappenedOnceExactly()
        Assert.AreEqual("WhatsApp · Dice que pagará · 02/12 10:15 · Ana", fila10.TextoGestion)
        Assert.AreEqual(3, fila10.NumeroGestiones)
        Assert.AreEqual("Paga el viernes" & Environment.NewLine & "3 gestiones", fila10.AyudaGestion)
        Assert.IsNull(vm.ListaCandidatos.Single(Function(c) c.Id = 11).TextoGestion)
        Assert.AreEqual("Gestión apuntada en 1 recibo.", vm.mensajeError)
    End Function

    <TestMethod()>
    Public Async Function VM_ErrorDeLaApi_SeEnsenaSuTextoYNoSeToca() As Task
        Dim vm = Await CargarViewModel(Respuesta(Efecto(10, "Llamar")), Candidato(10))
        Dim fila10 = vm.ListaCandidatos.Single()
        ContestarDialogo("Llamada", "NoContesta", Nothing, False)
        A.CallTo(Function() _servicio.ApuntarGestionImpago(A(Of ApuntarGestionImpagoModel).Ignored)) _
            .Throws(New Exception("No tiene permiso para apuntar gestiones de remesas."))

        Await vm.ApuntarGestionAsync(fila10)

        A.CallTo(Sub() _dialogos.ShowError("No tiene permiso para apuntar gestiones de remesas.")).MustHaveHappenedOnceExactly()
        Assert.IsNull(fila10.TextoGestion)
        Assert.IsFalse(vm.estaOcupado)
    End Function

    <TestMethod()>
    Public Async Function VM_SiSeCancelaElDialogo_NoSeLlamaALaApi() As Task
        Dim vm = Await CargarViewModel(Respuesta(Efecto(10, "Llamar")), Candidato(10))
        A.CallTo(Function() _dialogos.ShowDialogAsync(ApuntarGestionImpagoDialogViewModel.NOMBRE, A(Of ParametrosDialogo).Ignored)) _
            .Returns(Task.FromResult(New ResultadoDialogo(ResultadoBoton.Cancel)))

        Await vm.ApuntarGestionAsync(vm.ListaCandidatos.Single())

        A.CallTo(Function() _servicio.ApuntarGestionImpago(A(Of ApuntarGestionImpagoModel).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function VM_ApiSinOpcionesDeGestion_NoSeOfreceApuntar() As Task
        Dim r = Respuesta(Efecto(10, "Llamar"))
        r.OpcionesGestion = Nothing
        Dim vm = Await CargarViewModel(r, Candidato(10))

        Assert.IsTrue(vm.HayAcciones)
        Assert.IsFalse(vm.PuedeApuntarGestion)
        Assert.IsFalse(vm.HayColumnaGestion)
        Assert.IsFalse(vm.ApuntarGestionCommand.CanExecute(vm.ListaCandidatos.Single()))
        Await vm.ApuntarGestionAsync(vm.ListaCandidatos.Single())
        A.CallTo(Function() _dialogos.ShowDialogAsync(A(Of String).Ignored, A(Of ParametrosDialogo).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function VM_SinFilaSeleccionada_ElBotonNoSePuedePulsar() As Task
        Dim vm = Await CargarViewModel(Respuesta(Efecto(10, "Llamar")), Candidato(10))
        Assert.IsFalse(vm.ApuntarGestionCommand.CanExecute(Nothing))
        Assert.IsTrue(vm.ApuntarGestionCommand.CanExecute(vm.ListaCandidatos.Single()))
    End Function

#End Region

End Class

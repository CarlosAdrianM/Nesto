Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports CommunityToolkit.Mvvm.Messaging
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Events
Imports Nesto.Infrastructure.Models
Imports Nesto.ViewModels

<TestClass()>
Public Class RemesasViewModelTests

    Private _dialogService As IServicioDialogos
    Private _configuracion As IConfiguracion
    Private _servicio As IRemesasService

    <TestInitialize()>
    Public Sub Initialize()
        _dialogService = A.Fake(Of IServicioDialogos)()
        _configuracion = A.Fake(Of IConfiguracion)()
        _servicio = A.Fake(Of IRemesasService)()

        A.CallTo(Function() _servicio.LeerFechaCargoPropuesta()).Returns(Task.FromResult(Date.Today))
        A.CallTo(Function() _servicio.LeerEmpresas()) _
            .Returns(Task.FromResult(New List(Of EmpresaModel)))
        ' NestoAPI#353: bytes de PDF de mentira para el informe de la remesa.
        A.CallTo(Function() _servicio.DescargarInformeRemesaPdf(A(Of String).Ignored, A(Of Integer).Ignored)) _
            .Returns(Task.FromResult(New Byte() {&H25, &H50, &H44, &H46}))
        _ficherosAbiertos = New List(Of String)
    End Sub

    ' NestoAPI#353: los tests no abren un visor de PDF real; recogen la ruta abierta.
    Private _ficherosAbiertos As List(Of String)

    Private Function CrearViewModel() As RemesasViewModel
        Dim vm = New RemesasViewModel(_configuracion, _dialogService, _servicio)
        vm.AbrirFicheroAccion = Sub(ruta) _ficherosAbiertos.Add(ruta)
        Return vm
    End Function

    <TestMethod()>
    Public Async Function CargarEmpresas_PoblaLaColeccionDesdeElServicio() As Task
        ' Nesto#340 Fase 1C.14 slice 1: las empresas se leen del API, no de EF.
        Dim empresas = New List(Of EmpresaModel) From {
            New EmpresaModel With {.Numero = "1  ", .Nombre = "Nueva Visión, S.A."},
            New EmpresaModel With {.Numero = "3  ", .Nombre = "Global"}
        }
        A.CallTo(Function() _servicio.LeerEmpresas()).Returns(Task.FromResult(empresas))

        Dim vm = CrearViewModel()
        Await vm.CargarEmpresasAsync()

        Assert.AreEqual(2, vm.listaEmpresas.Count)
        Assert.AreEqual("1  ", vm.listaEmpresas.First().Numero)
        Assert.AreEqual("Global", vm.listaEmpresas.Last().Nombre)
        A.CallTo(Function() _servicio.LeerEmpresas()).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CargarEmpresas_SiElServicioFalla_NoLanzaYDejaMensajeError() As Task
        A.CallTo(Function() _servicio.LeerEmpresas()).Throws(New Exception("API caída"))

        Dim vm = CrearViewModel()
        Await vm.CargarEmpresasAsync()

        Assert.AreEqual(0, vm.listaEmpresas.Count)
        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

    <TestMethod()>
    Public Async Function CargarRemesas_PoblaElGridYSeleccionaLaPrimera() As Task
        ' Nesto#340 Fase 1C.14 slice 2: las remesas se leen del API, no de EF.
        Dim remesas = New List(Of RemesaModel) From {
            New RemesaModel With {.Numero = 10897, .Importe = 10546.66D, .Banco = "5"},
            New RemesaModel With {.Numero = 10896, .Importe = 9420.99D, .Banco = "5"}
        }
        A.CallTo(Function() _servicio.LeerRemesas(A(Of String).Ignored, 100)).Returns(Task.FromResult(remesas))

        Dim vm = CrearViewModel()
        Await vm.CargarRemesasAsync(100)

        Assert.AreEqual(2, vm.listaRemesas.Count)
        Assert.AreEqual(10897, vm.remesaActual.Numero)
    End Function

    <TestMethod()>
    Public Async Function CargarRemesas_SinTop_PideTodasAlServicio() As Task
        ' El botón "Ver Todas" carga sin límite: el servicio debe recibir top = Nothing.
        A.CallTo(Function() _servicio.LeerRemesas(A(Of String).Ignored, Nothing)) _
            .Returns(Task.FromResult(New List(Of RemesaModel)))

        Dim vm = CrearViewModel()
        Await vm.CargarRemesasAsync(Nothing)

        A.CallTo(Function() _servicio.LeerRemesas(A(Of String).Ignored, Nothing)).MustHaveHappenedOnceExactly()
        Assert.IsNull(vm.remesaActual)
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientos_PoblaElGridDeEfectos() As Task
        ' Nesto#340 Fase 1C.14 slice 3: los efectos de la remesa se leen del API, no de EF.
        Dim movimientos = New List(Of MovimientoRemesaModel) From {
            New MovimientoRemesaModel With {.Id = 1, .Número = "15191", .Contacto = "0", .Importe = 250.5D},
            New MovimientoRemesaModel With {.Id = 2, .Número = "26985", .Contacto = "0", .Importe = 100D}
        }
        A.CallTo(Function() _servicio.LeerMovimientos(A(Of String).Ignored, 10897)).Returns(Task.FromResult(movimientos))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosAsync(10897)

        Assert.AreEqual(2, vm.listaMovimientos.Count)
        Assert.AreEqual("15191", vm.listaMovimientos.First().Número)
        Assert.AreEqual(250.5D, vm.listaMovimientos.First().Importe)
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientos_SiElServicioFalla_DejaElGridVacioYAvisa() As Task
        A.CallTo(Function() _servicio.LeerMovimientos(A(Of String).Ignored, A(Of Integer).Ignored)) _
            .Throws(New Exception("API caída"))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosAsync(10897)

        Assert.AreEqual(0, vm.listaMovimientos.Count, "El grid no puede quedarse con los datos de la remesa anterior")
        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

    <TestMethod()>
    Public Async Function CargarRemesas_SiElServicioFalla_NoLanzaYDejaMensajeError() As Task
        A.CallTo(Function() _servicio.LeerRemesas(A(Of String).Ignored, A(Of Integer?).Ignored)) _
            .Throws(New Exception("API caída"))

        Dim vm = CrearViewModel()
        Await vm.CargarRemesasAsync(100)

        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

    <TestMethod()>
    Public Async Function CargarImpagados_PoblaElGridYSeleccionaElPrimero() As Task
        ' Nesto#340 Fase 1C.14 slice 4: los impagados se leen del API, no del GROUP BY de EF.
        Dim impagados = New List(Of impagado) From {
            New impagado With {.asiento = 1195101, .fecha = New Date(2026, 7, 20), .cuenta = 3},
            New impagado With {.asiento = 1194800, .fecha = New Date(2026, 7, 15), .cuenta = 1}
        }
        A.CallTo(Function() _servicio.LeerImpagados(A(Of String).Ignored, 100)).Returns(Task.FromResult(impagados))

        Dim vm = CrearViewModel()
        Await vm.CargarImpagadosAsync(100)

        Assert.AreEqual(2, vm.listaImpagados.Count)
        Assert.AreEqual(1195101, vm.impagadoActual.asiento)
    End Function

    <TestMethod()>
    Public Async Function CargarImpagados_SiElServicioFalla_DejaElGridVacioYAvisa() As Task
        A.CallTo(Function() _servicio.LeerImpagados(A(Of String).Ignored, A(Of Integer?).Ignored)) _
            .Throws(New Exception("API caída"))

        Dim vm = CrearViewModel()
        Await vm.CargarImpagadosAsync(100)

        Assert.AreEqual(0, vm.listaImpagados.Count)
        Assert.IsNull(vm.impagadoActual)
        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientosImpagado_PoblaElGridDeDetalle() As Task
        ' Nesto#340 Fase 1C.14 slice 5: el detalle del asiento se lee del API, no de EF.
        Dim movimientos = New List(Of MovimientoRemesaModel) From {
            New MovimientoRemesaModel With {.Id = 7, .Número = "15191", .Contacto = "0",
                .Importe = 250.5D, .Fecha = New Date(2026, 7, 20)}
        }
        A.CallTo(Function() _servicio.LeerMovimientosImpagado(A(Of String).Ignored, 1195101)).Returns(Task.FromResult(movimientos))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosImpagadoAsync(1195101)

        Assert.AreEqual(1, vm.listaImpagadosDetalle.Count)
        Assert.AreEqual("15191", vm.listaImpagadosDetalle.First().Número)
        Assert.AreEqual(New Date(2026, 7, 20), vm.listaImpagadosDetalle.First().Fecha)
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientosImpagado_SiElServicioFalla_DejaElGridVacioYAvisa() As Task
        A.CallTo(Function() _servicio.LeerMovimientosImpagado(A(Of String).Ignored, A(Of Integer).Ignored)) _
            .Throws(New Exception("API caída"))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosImpagadoAsync(1195101)

        Assert.AreEqual(0, vm.listaImpagadosDetalle.Count, "El grid no puede quedarse con el detalle del asiento anterior")
        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

#Region "Aviso de cada impagado (Nesto#666)"

    <TestMethod()>
    Public Async Function CargarMovimientosImpagado_EnseñaElAvisoYLaNotaDeCadaRecibo() As Task
        Dim json = "[{""Id"":7,""Cliente"":""15191"",""Concepto"":""Devolución"",""Aviso"":{""Tipo"":""Llamada"",""Texto"":""Llamada"",""Usuario"":""Carmen""," &
            """Fecha"":""2026-12-02T10:30:00"",""Resultado"":""HabraSaldo"",""TextoResultado"":""Dice que habrá saldo: se gira"",""Nota"":""Paga el viernes""," &
            """Gestiones"":[{""Tipo"":""WhatsApp"",""Texto"":""WhatsApp"",""Usuario"":""Carmen"",""Fecha"":""2026-12-01T09:00:00"",""Resultado"":""LeidoSinRespuesta""," &
            """TextoResultado"":""Leído, sin respuesta""},{""Tipo"":""Llamada"",""Texto"":""Llamada"",""Usuario"":""Carmen"",""Fecha"":""2026-12-02T10:30:00""," &
            """Resultado"":""HabraSaldo"",""TextoResultado"":""Dice que habrá saldo: se gira"",""Nota"":""Paga el viernes""}]}}," &
            "{""Id"":8,""Cliente"":""26985"",""Aviso"":{""Tipo"":""CorreoEstandar"",""Texto"":""Correo estándar"",""Gestiones"":[]}}]"
        Dim movimientos = Newtonsoft.Json.JsonConvert.DeserializeObject(Of List(Of MovimientoRemesaModel))(json)
        A.CallTo(Function() _servicio.LeerMovimientosImpagado(A(Of String).Ignored, 1195101)).Returns(Task.FromResult(movimientos))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosImpagadoAsync(1195101)

        Dim llamada = vm.listaImpagadosDetalle(0)
        Assert.AreEqual("Llamada", llamada.TextoAviso)
        Assert.AreEqual("Paga el viernes", llamada.NotaAviso)
        StringAssert.Contains(llamada.DetalleAviso, "01/12/26 09:00 · WhatsApp · Carmen · Leído, sin respuesta")
        StringAssert.Contains(llamada.DetalleAviso, "02/12/26 10:30 · Llamada · Carmen · Dice que habrá saldo: se gira · Paga el viernes")
        Assert.IsTrue(llamada.DetalleAviso.IndexOf("WhatsApp") < llamada.DetalleAviso.IndexOf("Llamada ·"), "Por orden de fecha")

        Dim correo = vm.listaImpagadosDetalle(1)
        Assert.AreEqual("Correo estándar", correo.TextoAviso)
        Assert.AreEqual("", correo.NotaAviso)
        StringAssert.Contains(correo.DetalleAviso, "correo estándar")
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientosImpagado_ConUnaApiAnteriorSinAviso_ColumnasEnBlanco() As Task
        Dim json = "[{""Id"":7,""Cliente"":""15191"",""Contacto"":""0"",""Importe"":250.5,""Fecha"":""2026-07-20T00:00:00""}]"
        Dim movimientos = Newtonsoft.Json.JsonConvert.DeserializeObject(Of List(Of MovimientoRemesaModel))(json)
        A.CallTo(Function() _servicio.LeerMovimientosImpagado(A(Of String).Ignored, 1195101)).Returns(Task.FromResult(movimientos))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosImpagadoAsync(1195101)

        Dim fila = vm.listaImpagadosDetalle.Single()
        Assert.AreEqual("15191", fila.Número)
        Assert.IsNull(fila.Aviso)
        Assert.AreEqual("", fila.TextoAviso)
        Assert.AreEqual("", fila.NotaAviso)
        Assert.IsNull(fila.DetalleAviso, "Sin tooltip")
    End Function

    <TestMethod()>
    Public Sub MovimientoRemesa_AvisoSinGestionesQueNoEsCorreoEstandar_SinTooltip()
        Dim fila = New MovimientoRemesaModel With {.Aviso = New AvisoImpagadoModel With {.Tipo = "Llamada", .Texto = "Llamada", .Gestiones = Nothing}}

        Assert.AreEqual("Llamada", fila.TextoAviso)
        Assert.IsNull(fila.DetalleAviso)
    End Sub

    <TestMethod()>
    Public Sub MovimientoRemesa_LosCamposCalculadosNoSeSerializan()
        Dim fila = New MovimientoRemesaModel With {.Id = 1, .Aviso = New AvisoImpagadoModel With {.Tipo = "WhatsApp", .Texto = "WhatsApp"}}

        Dim json = Newtonsoft.Json.JsonConvert.SerializeObject(fila)

        Assert.IsFalse(json.Contains("TextoAviso"))
        Assert.IsFalse(json.Contains("DetalleAviso"))
    End Sub

    ' Carlos 23/12/26: el aviso de cada recibo, también en la tarea de Planner (con el JSON de la API).
    <TestMethod()>
    Public Sub TareaImpagado_TextoAvisoTarea_ConGestiones_DiceElAvisoYCadaGestionConSuNota()
        Dim json = "{""Id"":7,""Cliente"":""15191"",""Fecha"":""2026-12-15T00:00:00"",""Importe"":1234.5,""Aviso"":{""Tipo"":""Llamada"",""Texto"":""Llamada""," &
            """Gestiones"":[{""Tipo"":""WhatsApp"",""Texto"":""WhatsApp"",""Usuario"":""Carmen"",""Fecha"":""2026-12-01T09:00:00"",""TextoResultado"":""Leído, sin respuesta""}," &
            "{""Tipo"":""Llamada"",""Texto"":""Llamada"",""Usuario"":""Carmen"",""Fecha"":""2026-12-02T10:30:00"",""TextoResultado"":""Dice que habrá saldo: se gira"",""Nota"":""Paga el viernes""}]}}"
        Dim tarea = Newtonsoft.Json.JsonConvert.DeserializeObject(Of TareaImpagadoModel)(json)

        Dim texto = tarea.TextoAvisoTarea()

        StringAssert.StartsWith(texto, "Recibo del 15/12/2026 de 1.234,50 €: aviso antes de girarlo: Llamada. Gestiones:")
        StringAssert.Contains(texto, "- 01/12/26 09:00 · WhatsApp · Carmen · Leído, sin respuesta")
        StringAssert.Contains(texto, "- 02/12/26 10:30 · Llamada · Carmen · Dice que habrá saldo: se gira · Paga el viernes")
    End Sub

    <TestMethod()>
    Public Sub TareaImpagado_TextoAvisoTarea_CorreoEstandarYSinAviso()
        Dim estandar = New TareaImpagadoModel With {.Fecha = New Date(2026, 12, 15), .Importe = 80D,
            .Aviso = New AvisoImpagadoModel With {.Tipo = "CorreoEstandar", .Texto = "Correo estándar"}}

        Assert.AreEqual("Recibo del 15/12/2026 de 80,00 €: antes de girarlo solo se le mandó el correo estándar (no hay ninguna gestión apuntada).",
                        estandar.TextoAvisoTarea())
        Assert.IsNull(New TareaImpagadoModel().TextoAvisoTarea(), "Con una API anterior, la tarea como siempre")
    End Sub

    <TestMethod()>
    Public Sub TareaImpagado_DescripcionConAviso_LoAñadeAlFinalYNoLoRepite()
        Dim conAviso = TareaImpagadoModel.DescripcionConAviso("Llamar al cliente 15191/0.", "Recibo A")

        Assert.AreEqual("Llamar al cliente 15191/0." & Environment.NewLine & Environment.NewLine & "Recibo A", conAviso)
        Assert.AreEqual(conAviso, TareaImpagadoModel.DescripcionConAviso(conAviso, "Recibo A"), "Crear dos veces las tareas no lo duplica")
        Assert.AreEqual("Llamar", TareaImpagadoModel.DescripcionConAviso("Llamar", Nothing))
        Assert.AreEqual("Recibo A", TareaImpagadoModel.DescripcionConAviso(Nothing, "Recibo A"))
    End Sub

#End Region

    <TestMethod()>
    Public Sub ImpagadoActualNothing_VaciaElDetalle()
        Dim vm = CrearViewModel()
        vm.impagadoActual = Nothing

        Assert.IsNull(vm.listaImpagadosDetalle)
    End Sub

    ' NestoAPI#332: pestaña Crear Remesa (candidatos preseleccionados por el servidor + crear)

    Private Sub ConfirmarSiempre(respuestaOk As Boolean)
        Dim resultado = New ResultadoDialogo(If(respuestaOk, ResultadoBoton.OK, ResultadoBoton.Cancel))
        A.CallTo(Sub() _dialogService.ShowConfirmation(A(Of String).Ignored, A(Of String).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
         .Invokes(Sub(titulo As String, mensaje As String, callback As Action(Of ResultadoDialogo)) callback?.Invoke(resultado))
        A.CallTo(Sub() _dialogService.ShowDialog(A(Of String).Ignored, A(Of ParametrosDialogo).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
         .Invokes(Sub(nombre As String, parametros As ParametrosDialogo, callback As Action(Of ResultadoDialogo)) callback?.Invoke(resultado))
    End Sub

    Private Function Candidato(id As Integer, Optional preseleccionado As Boolean = True,
                               Optional importe As Decimal = 100D, Optional conNegativos As Boolean = False,
                               Optional cliente As String = "15191",
                               Optional forzable As Boolean = False) As EfectoCandidatoModel
        Return New EfectoCandidatoModel With {
            .Id = id, .Cliente = cliente, .ImportePendiente = importe,
            .Preseleccionado = preseleccionado, .ClienteConNegativos = conNegativos,
            .Forzable = forzable,
            .Motivo = If(preseleccionado, Nothing, "Retenido: envíos sin entregar (#172)")}
    End Function

    <TestMethod()>
    Public Async Function CargarCandidatos_MarcaLosPreseleccionadosYNoLosRetenidos() As Task
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1), Candidato(2, preseleccionado:=False)}))
        Dim vm = CrearViewModel()

        Await vm.CargarCandidatosAsync()

        Assert.AreEqual(2, vm.ListaCandidatos.Count)
        Assert.IsTrue(vm.ListaCandidatos.Single(Function(c) c.Id = 1).Seleccionado)
        Assert.IsFalse(vm.ListaCandidatos.Single(Function(c) c.Id = 2).Seleccionado, "Los retenidos no vienen marcados")
        Assert.AreEqual(100D, vm.ImporteSeleccionado)
        Assert.AreEqual(1, vm.NumeroEfectosSeleccionados)
    End Function

    <TestMethod()>
    Public Async Function ResumenSeleccionado_JuntaNumeroEImporteComoTextoCopiable() As Task
        ' #1: el XAML bindea este texto a un TextBox de solo lectura para copiar el total.
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1, importe:=40.66D), Candidato(2, importe:=29.27D)}))
        Dim vm = CrearViewModel()

        Await vm.CargarCandidatosAsync()

        Assert.AreEqual($"2 efectos, {69.93D:c}", vm.ResumenSeleccionado)
    End Function

    <TestMethod()>
    Public Async Function AplicarEfectosLiquidados_ActualizaSoloElEfectoAfectadoYNoPierdeLasMarcas() As Task
        ' Nesto#419: al liquidar en el Extracto, se actualiza EN SITIO solo el efecto afectado,
        ' SIN recargar (así no se pierden las marcas que el usuario tuviera hechas).
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1, importe:=500D, conNegativos:=True, cliente:="15191"),
                Candidato(2, importe:=100D, conNegativos:=True, cliente:="15191"),
                Candidato(3, preseleccionado:=False, importe:=80D, cliente:="40227")}))
        Dim vm = CrearViewModel()
        Await vm.CargarCandidatosAsync()
        ' El usuario marca a mano un efecto de otro cliente: trabajo que NO se debe perder.
        vm.ListaCandidatos.Single(Function(c) c.Id = 3).Seleccionado = True

        vm.AplicarEfectosLiquidados(New EfectosLiquidadosPayload With {
            .Empresa = "1", .Cliente = "15191", .ClienteSigueConNegativos = False,
            .NuevosImportesPendientes = New Dictionary(Of Integer, Decimal) From {{1, 300D}, {2, 0D}}})

        ' Efecto 1: importe actualizado en sitio; su cliente ya no tiene negativos (fuera el naranja)
        Dim efecto1 = vm.ListaCandidatos.Single(Function(c) c.Id = 1)
        Assert.AreEqual(300D, efecto1.ImportePendiente)
        Assert.IsFalse(efecto1.ClienteConNegativos)
        ' Efecto 2: saldado a 0 -> deja de ser candidato
        Assert.IsFalse(vm.ListaCandidatos.Any(Function(c) c.Id = 2), "El efecto saldado a 0 se quita de la lista")
        ' Efecto 3 (otro cliente): la marca del usuario se conserva
        Assert.IsTrue(vm.ListaCandidatos.Single(Function(c) c.Id = 3).Seleccionado, "No se pierde el trabajo del usuario")
    End Function

    <TestMethod()>
    Public Async Function MensajeEfectosLiquidados_LlegaARemesasYActualizaEnSitio() As Task
        ' Nesto#490 (4C.1): el Extracto de Cliente envía EfectosLiquidadosMensaje por el Messenger
        ' (antes EfectosLiquidadosEvent de Prism con ThreadOption.UIThread). Sin aplicación WPF
        ' (tests) DespachadorUi lo ejecuta en el acto.
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1, importe:=500D, conNegativos:=True, cliente:="15191")}))
        Dim vm = CrearViewModel()
        Await vm.CargarCandidatosAsync()
        Dim messenger As IMessenger = New WeakReferenceMessenger()
        vm.SuscribirEfectosLiquidados(messenger)

        messenger.Send(New EfectosLiquidadosMensaje(New EfectosLiquidadosPayload With {
            .Empresa = "1", .Cliente = "15191", .ClienteSigueConNegativos = False,
            .NuevosImportesPendientes = New Dictionary(Of Integer, Decimal) From {{1, 300D}}}))

        Dim efecto1 = vm.ListaCandidatos.Single(Function(c) c.Id = 1)
        Assert.AreEqual(300D, efecto1.ImportePendiente)
        Assert.IsFalse(efecto1.ClienteConNegativos)
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_Confirmada_LlamaAlServicioConLosMarcadosYRefresca() As Task
        ConfirmarSiempre(respuestaOk:=True)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111, importe:=250.5D), Candidato(222, importe:=90.5D)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10900, .Importe = 341D, .NumeroEfectos = 2}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        ' NestoAPI#380: sin clientes con negativos, el flag de aceptación viaja en False
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, "5",
            A(Of List(Of Integer)).That.Matches(Function(ids) ids.Count = 2 AndAlso ids.Contains(111) AndAlso ids.Contains(222)), A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, False)) _
            .MustHaveHappenedOnceExactly()
        StringAssert.Contains(vm.mensajeError, "10900")
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)).MustHaveHappenedTwiceExactly()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_ClienteConNegativosYUsuarioRechaza_NoLlama() As Task
        ' NestoAPI#380 + ajuste 17/08/26: cancelar el aviso significa "voy a liquidar primero"
        ' y el mensaje lo dice — NUNCA sugiere desmarcar efectos (eso dejaría recibos sin ir
        ' al banco, justo lo que no puede pasar).
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Clientes con movimientos negativos", False}})
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111, conNegativos:=True, cliente:="15191")}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(vm.mensajeError, "Liquide")
        StringAssert.Contains(vm.mensajeError, "irán al banco igualmente")
        Assert.IsFalse(vm.mensajeError.Contains("desmarque"), "No se debe sugerir desmarcar efectos: dejaría recibos sin remesar")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_ClienteConNegativos_ElAvisoMuestraElDetalleYAceptarCreaConElFlag() As Task
        ' Ajuste 17/08/26 (caso real 38429): una señal de -162 € de un curso que se facturará en
        ' septiembre no debe liquidarse contra estos recibos, pero el recibo de 119,79 € SÍ tiene
        ' que ir al banco. El aviso muestra el detalle del negativo (importe, concepto, fecha)
        ' para decidir con criterio, deja claro que los recibos se remesarán igualmente, y al
        ' aceptar la remesa se crea con el flag.
        Dim mensajes As New Dictionary(Of String, String)
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Clientes con movimientos negativos", True}, {"Crear remesa", True}, {"Imprimir remesa", False}},
            mensajes)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111, importe:=119.79D, conNegativos:=True, cliente:="38429")}))
        A.CallTo(Function() _servicio.LeerNegativosPendientes("38429")) _
            .Returns(Task.FromResult(New List(Of NegativoPendienteModel) From {
                New NegativoPendienteModel With {.Cliente = "38429", .ImportePendiente = -162D,
                    .Concepto = "S/Pago a cuenta reserva est. avanzada", .Fecha = New Date(2026, 7, 31)}}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10920, .Importe = 119.79D, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        Dim aviso = mensajes("Clientes con movimientos negativos")
        StringAssert.Contains(aviso, "162")
        StringAssert.Contains(aviso, "S/Pago a cuenta reserva est. avanzada")
        StringAssert.Contains(aviso, "31/07/2026")
        StringAssert.Contains(aviso, "IGUALMENTE")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, True)) _
            .MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_ElDetalleDeNegativosFalla_ElAvisoSaleIgualYNoImpideCrear() As Task
        ' El detalle es best-effort: si el API falla, el aviso sale con el código del cliente
        ' y la remesa se puede crear igualmente.
        Dim mensajes As New Dictionary(Of String, String)
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Clientes con movimientos negativos", True}, {"Crear remesa", True}, {"Imprimir remesa", False}},
            mensajes)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111, conNegativos:=True, cliente:="38429")}))
        A.CallTo(Function() _servicio.LeerNegativosPendientes(A(Of String).Ignored)) _
            .Throws(New Exception("API caída"))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10920, .Importe = 100D, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(mensajes("Clientes con movimientos negativos"), "38429 (sin detalle disponible)")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, True)) _
            .MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_ClienteConNegativosAceptado_LlamaConElFlag() As Task
        ' NestoAPI#380 (caso real): un pago a cuenta de -30 € de un curso de septiembre no debe
        ' obligar a liquidar para girar un efecto de 450 €. El usuario confirma el aviso y el
        ' flag viaja al servidor (que sin él seguiría bloqueando).
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Clientes con movimientos negativos", True}, {"Crear remesa", True}, {"Imprimir remesa", False}})
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111, conNegativos:=True, cliente:="15191")}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10902, .Importe = 450D, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored,
            A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, True)) _
            .MustHaveHappenedOnceExactly()
        StringAssert.Contains(vm.mensajeError, "10902")
    End Function

    ' Fallo 20/08/26 (caso real 3028653): un efecto retenido por el gating de entrega se puede
    ' FORZAR — el usuario marca la fila gris, confirma el aviso y el id viaja en EfectosForzados.
    ' Los no forzables (IBAN, DEVUELTO...) se avisan y no se llama al servidor.

    <TestMethod()>
    Public Async Function CrearRemesa_EfectoForzableMarcado_ConfirmaYViajaEnEfectosForzados() As Task
        Dim mensajes As New Dictionary(Of String, String)
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Forzar efectos retenidos", True}, {"Crear remesa", True}, {"Imprimir remesa", False}}, mensajes)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(111), Candidato(222, preseleccionado:=False, forzable:=True)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored, A(Of List(Of Integer)).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10930, .Importe = 200D, .NumeroEfectos = 2}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()
        vm.ListaCandidatos.Single(Function(c) c.Id = 222).Seleccionado = True ' el usuario marca la fila gris

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(mensajes("Forzar efectos retenidos"), "IGUALMENTE")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, "5",
            A(Of List(Of Integer)).That.Matches(Function(ids) ids.Count = 2),
            A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored,
            A(Of List(Of Integer)).That.Matches(Function(ids) ids.Count = 1 AndAlso ids.Contains(222)))) _
            .MustHaveHappenedOnceExactly()
        StringAssert.Contains(vm.mensajeError, "10930")
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_EfectoForzableMarcadoPeroRechazado_NoLlama() As Task
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Forzar efectos retenidos", False}, {"Crear remesa", True}})
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(222, preseleccionado:=False, forzable:=True)}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()
        vm.ListaCandidatos.Single().Seleccionado = True

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(vm.mensajeError, "Desmarque")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored, A(Of List(Of Integer)).Ignored)) _
            .MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_EfectoNoForzableMarcado_AvisaSinLlamarNiPreguntarMas() As Task
        ConfirmarSiempre(respuestaOk:=True)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(333, preseleccionado:=False, forzable:=False)}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()
        vm.ListaCandidatos.Single().Seleccionado = True

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(vm.mensajeError, "NO se pueden forzar")
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored, A(Of List(Of Integer)).Ignored)) _
            .MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_SiElServidorRechaza_ElMotivoLlegaAlUsuario() As Task
        ConfirmarSiempre(respuestaOk:=True)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {Candidato(111)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Throws(New Exception("El efecto 111 ya no es candidato a remesa"))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        StringAssert.Contains(vm.mensajeError, "ya no es candidato")
    End Function

    ' NestoAPI#353: informe de la remesa (imprimir al crear y desde el listado)

    ' Responde OK o Cancel según el título del diálogo (para contestar distinto a la
    ' confirmación de crear y a la pregunta de imprimir).
    ' mensajes (opcional): recoge el texto mostrado en cada diálogo, por título, para poder
    ' asertar sobre el contenido del aviso (p. ej. el detalle de los negativos, 17/08/26).
    Private Sub ResponderPorTitulo(respuestas As Dictionary(Of String, Boolean),
                                   Optional mensajes As Dictionary(Of String, String) = Nothing)
        A.CallTo(Sub() _dialogService.ShowConfirmation(A(Of String).Ignored, A(Of String).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
         .Invokes(Sub(titulo As String, mensaje As String, callback As Action(Of ResultadoDialogo))
                      If callback Is Nothing Then
                          Return
                      End If
                      If mensajes IsNot Nothing Then
                          mensajes(titulo) = mensaje
                      End If
                      Dim ok As Boolean = respuestas.ContainsKey(titulo) AndAlso respuestas(titulo)
                      callback(New ResultadoDialogo(If(ok, ResultadoBoton.OK, ResultadoBoton.Cancel)))
                  End Sub)
    End Sub

    <TestMethod()>
    Public Async Function ImprimirRemesa_DescargaElInformeYLoAbre() As Task
        Dim vm = CrearViewModel()

        Await vm.ImprimirRemesaAsync(10901)

        A.CallTo(Function() _servicio.DescargarInformeRemesaPdf(A(Of String).Ignored, 10901)) _
            .MustHaveHappenedOnceExactly()
        Assert.AreEqual(1, _ficherosAbiertos.Count)
        StringAssert.EndsWith(_ficherosAbiertos.Single(), "Remesa_10901.pdf")
    End Function

    <TestMethod()>
    Public Async Function ImprimirRemesa_SiElServicioFalla_NoLanzaYDejaMensajeError() As Task
        A.CallTo(Function() _servicio.DescargarInformeRemesaPdf(A(Of String).Ignored, A(Of Integer).Ignored)) _
            .Throws(New Exception("API caída"))
        Dim vm = CrearViewModel()

        Await vm.ImprimirRemesaAsync(10901)

        Assert.AreEqual(0, _ficherosAbiertos.Count)
        StringAssert.Contains(vm.mensajeError, "10901")
        StringAssert.Contains(vm.mensajeError, "API caída")
    End Function

    <TestMethod()>
    Public Sub ImprimirRemesaCommand_SoloActivoConRemesaSeleccionada()
        Dim vm = CrearViewModel()

        Assert.IsFalse(vm.ImprimirRemesaCommand.CanExecute(Nothing), "Sin remesa seleccionada no se puede imprimir")

        vm.remesaActual = New RemesaModel With {.Numero = 10901, .Importe = 86.29D, .Banco = "5"}
        Assert.IsTrue(vm.ImprimirRemesaCommand.CanExecute(Nothing))
    End Sub

    <TestMethod()>
    Public Async Function CrearRemesa_Confirmada_OfreceImprimirYAbreElInforme() As Task
        ConfirmarSiempre(respuestaOk:=True)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {Candidato(111)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10900, .Importe = 100D, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        A.CallTo(Function() _servicio.DescargarInformeRemesaPdf(A(Of String).Ignored, 10900)) _
            .MustHaveHappenedOnceExactly()
        Assert.AreEqual(1, _ficherosAbiertos.Count)
        StringAssert.EndsWith(_ficherosAbiertos.Single(), "Remesa_10900.pdf")
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_UsuarioNoQuiereImprimir_NoDescargaElInforme() As Task
        ResponderPorTitulo(New Dictionary(Of String, Boolean) From {
            {"Crear remesa", True}, {"Imprimir remesa", False}})
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {Candidato(111)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10900, .Importe = 100D, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .MustHaveHappenedOnceExactly()
        A.CallTo(Function() _servicio.DescargarInformeRemesaPdf(A(Of String).Ignored, A(Of Integer).Ignored)) _
            .MustNotHaveHappened()
        Assert.AreEqual(0, _ficherosAbiertos.Count)
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_UsuarioCancela_NoLlama() As Task
        ConfirmarSiempre(respuestaOk:=False)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {Candidato(111)}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function Defaults_RespetarVencimientosMarcadoYFechaSeleccionLaborable() As Task
        ' Criterio Carlos 22/07: la casilla viene MARCADA por defecto, y la fecha "hasta" es
        ' la propuesta del servidor (siguiente laborable), nunca hoy.
        Dim propuesta As Date = Date.Today.AddDays(3)
        A.CallTo(Function() _servicio.LeerFechaCargoPropuesta()).Returns(Task.FromResult(propuesta))

        Dim vm = CrearViewModel()
        Await vm.InicializarFechaSeleccionAsync()

        Assert.IsTrue(vm.RespetarVencimientos, "Respetar vencimientos debe venir marcado por defecto")
        Assert.IsFalse(vm.ForzarFechaUnica)
        Assert.AreEqual(propuesta, vm.FechaSeleccionHasta)
    End Function

    <TestMethod()>
    Public Async Function CrearRemesa_ConVencimientosRespetados_LosParametrosViajanAlServicio() As Task
        ' NestoAPI#345: el modo de vencimientos y la fecha de cargo tienen que llegar al servidor
        ConfirmarSiempre(respuestaOk:=True)
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {Candidato(111)}))
        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of Integer)).Ignored, A(Of Boolean).Ignored, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)) _
            .Returns(Task.FromResult(New CrearRemesaResponseModel With {.NumeroRemesa = 10901, .NumeroEfectos = 1}))
        Dim vm = CrearViewModel()
        vm.BancoRemesa = "5"
        vm.RespetarVencimientos = True
        Await vm.CargarCandidatosAsync()

        Await vm.CrearRemesaAsync()

        A.CallTo(Function() _servicio.CrearRemesa(A(Of String).Ignored, "5",
            A(Of List(Of Integer)).Ignored, True, A(Of Date).Ignored, A(Of Date?).Ignored, A(Of Boolean).Ignored)).MustHaveHappenedOnceExactly()
        Assert.IsFalse(vm.ForzarFechaUnica, "ForzarFechaUnica es el espejo de RespetarVencimientos")
    End Function

    ' Marcar/Desmarcar todos: en una remesa de 100 efectos no se puede ir uno a uno. Marcar
    ' todos respeta las retenciones del servidor (solo marca preseleccionados); los grises se
    ' marcan a mano como decisión consciente. Desmarcar todos limpia TODO, también los grises.
    <TestMethod()>
    Public Async Function MarcarTodos_MarcaLosPreseleccionadosYRespetaLosRetenidos() As Task
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1), Candidato(2), Candidato(3, preseleccionado:=False)}))
        Dim vm = CrearViewModel()
        Await vm.CargarCandidatosAsync()
        vm.DesmarcarTodosCommand.Execute(Nothing)
        Assert.AreEqual(0, vm.NumeroEfectosSeleccionados, "Precondición: partimos de todo desmarcado")

        vm.MarcarTodosCommand.Execute(Nothing)

        Assert.AreEqual(2, vm.NumeroEfectosSeleccionados)
        Assert.IsFalse(vm.ListaCandidatos.Single(Function(c) c.Id = 3).Seleccionado,
                       "El retenido por el servidor NO se marca en bloque")
    End Function

    <TestMethod()>
    Public Async Function DesmarcarTodos_DesmarcaTambienLosRetenidosMarcadosAMano() As Task
        A.CallTo(Function() _servicio.LeerEfectosCandidatos(A(Of String).Ignored, A(Of Date?).Ignored)) _
            .Returns(Task.FromResult(New List(Of EfectoCandidatoModel) From {
                Candidato(1), Candidato(2, preseleccionado:=False)}))
        Dim vm = CrearViewModel()
        Await vm.CargarCandidatosAsync()
        vm.ListaCandidatos.Single(Function(c) c.Id = 2).Seleccionado = True

        vm.DesmarcarTodosCommand.Execute(Nothing)

        Assert.AreEqual(0, vm.NumeroEfectosSeleccionados)
    End Function

    <TestMethod()>
    Public Sub MarcarYDesmarcarTodos_SinCandidatosCargados_NoLanzan()
        Dim vm = CrearViewModel()

        vm.MarcarTodosCommand.Execute(Nothing)
        vm.DesmarcarTodosCommand.Execute(Nothing)
    End Sub

    <TestMethod()>
    Public Async Function GenerarContenidoFicheroRemesa_PideElXmlAlServidorYLoParsea() As Task
        ' Nesto#340 Fase 1C.14 slice 6: el XML SEPA lo genera el servidor (único call site
        ' del SP); el VM solo lo parsea para guardarlo y copiarlo al portapapeles.
        A.CallTo(Function() _servicio.CrearFicheroRemesa(10897, "CORE", A(Of Date).Ignored)) _
            .Returns(Task.FromResult("<Document><CstmrDrctDbtInitn /></Document>"))

        Dim vm = CrearViewModel()
        vm.remesaActual = New RemesaModel With {.Numero = 10897}

        Dim doc = Await vm.GenerarContenidoFicheroRemesa("CORE")

        Assert.AreEqual("Document", doc.Root.Name.LocalName)
        A.CallTo(Function() _servicio.CrearFicheroRemesa(10897, "CORE", A(Of Date).Ignored)) _
            .MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function GenerarContenidoFicheroRemesa_SiElServidorNoDevuelveXml_Lanza() As Task
        ' Un contenido corrupto no puede acabar guardado como fichero de remesa: el parseo
        ' lanza y el comando muestra el error sin tocar el disco.
        A.CallTo(Function() _servicio.CrearFicheroRemesa(A(Of Integer).Ignored, A(Of String).Ignored, A(Of Date).Ignored)) _
            .Returns(Task.FromResult("esto no es xml"))

        Dim vm = CrearViewModel()
        vm.remesaActual = New RemesaModel With {.Numero = 10897}

        Await Assert.ThrowsExceptionAsync(Of Xml.XmlException)(
            Async Function()
                Dim unused = Await vm.GenerarContenidoFicheroRemesa("CORE")
            End Function)
    End Function
End Class

Imports Nesto.ViewModels
Imports FakeItEasy
Imports System.Collections.ObjectModel
Imports Nesto.Models.Nesto.Models
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.PedidoVenta
Imports System.Threading.Tasks

<TestClass()>
Public Class AgenciaViewModelTests
    Private viewModel As AgenciasViewModel

    '''<summary>
    '''Obtiene o establece el contexto de las pruebas que proporciona
    '''información y funcionalidad para la serie de pruebas actual.
    '''</summary>
    Private servicio As IAgenciaService
    Private configuracion As IConfiguracion
    Private dialogService As IServicioDialogos
    Private servicioPedidos As IPedidoVentaService
    Private servicioAutenticacion As IServicioAutenticacion

#Region "Atributos de prueba adicionales"
    '
    ' Puede usar los siguientes atributos adicionales conforme escribe las pruebas:
    '
    ' Use ClassInitialize para ejecutar el código antes de ejecutar la primera prueba en la clase
    ' <ClassInitialize()> Public Shared Sub MyClassInitialize(ByVal testContext As TestContext)
    ' End Sub
    '
    ' Use ClassCleanup para ejecutar el código después de haberse ejecutado todas las pruebas en una clase
    ' <ClassCleanup()> Public Shared Sub MyClassCleanup()
    ' End Sub
    '
    ' Usar TestInitialize para ejecutar el código antes de ejecutar cada prueba
    ' <TestInitialize()> Public Sub MyTestInitialize()
    ' End Sub
    '
    ' Use TestCleanup para ejecutar el código una vez ejecutadas todas las pruebas
    ' <TestCleanup()> Public Sub MyTestCleanup()
    ' End Sub
    '
#End Region
    <TestInitialize()>
    Public Sub Initialize()
        configuracion = A.Fake(Of IConfiguracion)
        servicio = A.Fake(Of IAgenciaService)
        dialogService = A.Fake(Of IServicioDialogos)
        servicioPedidos = A.Fake(Of IPedidoVentaService)
        servicioAutenticacion = A.Fake(Of IServicioAutenticacion)
        viewModel = Nothing
    End Sub

    'TODO:
    ' Test: si en la ventana pedidos hay un envío ya de ese pedido y lo tenemos seleccionado, al cambiar de agencia o empresa, tiene que coger el país del envío.
    ' Test: si en pendientes cambiamos la empresa, se quedan las combos sin actualizar. Probar si retornoActual, servicioActual y horarioActual son nulos.




    ' Nesto#405/Nesto#411: un EN CURSO con albarán de una agencia RegistrarAlImprimir (Innovatrans)
    ' YA está registrado en la agencia. Desde Nesto#411 se PERMITE borrarlo, pero el flujo lo anula
    ' primero en la agencia (RequiereAnulacionRemota); solo si la agencia confirma se borra la BD.
    ' En TramitarAlCerrar (ASM) el código se genera en local y borrar es directo.

    ' Envío 251983 (17/12/26): un pendiente de GLS con código (calculado en local) se borra si la API, preguntando a GLS, lo permite;
    ' con API vieja (Nothing) se comporta como siempre: no se borra.
    <TestMethod()>
    Public Sub ReglaBorrarPendiente_GlsConCodigoYLaApiLoPermite_SeBorraSinAnularEnLaAgencia()
        Dim motivo As String = Nothing
        Dim accion = ReglaBorrarPendiente.Decidir("61771000123456", False, New PuedeBorrarPendienteModel With {.PuedeBorrar = True}, motivo)
        Assert.AreEqual(AccionBorrarPendiente.Borrar, accion)
        Assert.IsNull(motivo)
    End Sub

    <TestMethod()>
    Public Sub ReglaBorrarPendiente_GlsLoTiene_NoSeBorraYSeEnsenaElMotivoDeLaApi()
        Dim motivo As String = Nothing
        Dim accion = ReglaBorrarPendiente.Decidir("61771000123456", False,
            New PuedeBorrarPendienteModel With {.PuedeBorrar = False, .Motivo = "No se puede borrar: GLS tiene el envío."}, motivo)
        Assert.AreEqual(AccionBorrarPendiente.NoSePuede, accion)
        Assert.AreEqual("No se puede borrar: GLS tiene el envío.", motivo)
    End Sub

    <TestMethod()>
    Public Sub ReglaBorrarPendiente_ApiVieja_ComoSiempre()
        Dim motivo As String = Nothing
        Dim accion = ReglaBorrarPendiente.Decidir("61771000123456", False, Nothing, motivo)
        Assert.AreEqual(AccionBorrarPendiente.NoSePuede, accion)
        StringAssert.Contains(motivo, "la agencia no permite anularlo desde Nesto")
    End Sub

    <TestMethod()>
    Public Sub ReglaBorrarPendiente_SinCodigoOConAnulacionRemota_ComoAntes()
        Dim motivo As String = Nothing
        Assert.AreEqual(AccionBorrarPendiente.Borrar, ReglaBorrarPendiente.Decidir(" ", False, Nothing, motivo))
        Assert.AreEqual(AccionBorrarPendiente.AnularEnAgenciaYBorrar, ReglaBorrarPendiente.Decidir("2470188878", True, Nothing, motivo))
    End Sub

    <TestMethod()>
    Public Sub PuedeBorrarEnvio_EnCursoConCodigoEnASM_SePermite()
        Assert.IsTrue(AgenciasViewModel.PuedeBorrarEnvio(0, "61197140246221", TipoFlujoTramitacion.TramitarAlCerrar))
    End Sub

    <TestMethod()>
    Public Sub PuedeBorrarEnvio_EnCursoConCodigoEnInnovatrans_SePermiteViaAnulacionRemota()
        ' Nesto#411: antes se bloqueaba (Nesto#405); ahora se permite porque el flujo anula primero.
        Assert.IsTrue(AgenciasViewModel.PuedeBorrarEnvio(0, "2470188878", TipoFlujoTramitacion.RegistrarAlImprimir))
        Assert.IsTrue(AgenciasViewModel.RequiereAnulacionRemota(0, "2470188878", TipoFlujoTramitacion.RegistrarAlImprimir))
    End Sub

    <TestMethod()>
    Public Sub PuedeBorrarEnvio_PendienteSinCodigoEnInnovatrans_SePermiteSinAnular()
        Assert.IsTrue(AgenciasViewModel.PuedeBorrarEnvio(-1, Nothing, TipoFlujoTramitacion.RegistrarAlImprimir))
        Assert.IsFalse(AgenciasViewModel.RequiereAnulacionRemota(-1, Nothing, TipoFlujoTramitacion.RegistrarAlImprimir))
    End Sub

    <TestMethod()>
    Public Sub PuedeBorrarEnvio_EstadoTramitado_SeBloqueaEnAmbosFlujos()
        Assert.IsFalse(AgenciasViewModel.PuedeBorrarEnvio(1, Nothing, TipoFlujoTramitacion.TramitarAlCerrar))
        Assert.IsFalse(AgenciasViewModel.PuedeBorrarEnvio(1, Nothing, TipoFlujoTramitacion.RegistrarAlImprimir))
    End Sub

    <TestMethod()>
    Public Sub PuedeBorrarEnvio_SinAgenciaResuelta_MandaSoloElEstado()
        ' Sin agencia (flujo desconocido) se vuelve al criterio clásico: Estado <= 0
        Assert.IsTrue(AgenciasViewModel.PuedeBorrarEnvio(0, "61197140246221", Nothing))
        Assert.IsFalse(AgenciasViewModel.PuedeBorrarEnvio(2, Nothing, Nothing))
    End Sub

    <TestMethod()>
    Public Sub RequiereAnulacionRemota_SoloEnRegistrarAlImprimirConAlbaran()
        ' ASM (TramitarAlCerrar): el código es local, borrar no toca a la agencia.
        Assert.IsFalse(AgenciasViewModel.RequiereAnulacionRemota(0, "61197140246221", TipoFlujoTramitacion.TramitarAlCerrar))
        ' Sin agencia resuelta no se puede anular en remoto.
        Assert.IsFalse(AgenciasViewModel.RequiereAnulacionRemota(0, "2470188878", Nothing))
        ' Pendiente CON albarán (tramitado sin cerrar el día): también exige anular primero.
        Assert.IsTrue(AgenciasViewModel.RequiereAnulacionRemota(-1, "2470188878", TipoFlujoTramitacion.RegistrarAlImprimir))
    End Sub

    ' Nesto#407: el enlace de seguimiento se calcula con la agencia DEL ENVÍO y sin depender de
    ' listaTiposRetorno (en Incidentados no está cargada y el botón quedaba desactivado siempre).

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_ConAgenciaDelEnvio_DevuelveElEnlace()
        Dim envio As New EnviosAgencia With {.CodigoBarras = "61197140246221"}
        Dim agencia = A.Fake(Of IAgencia)()
        A.CallTo(Function() agencia.EnlaceSeguimiento(envio)).Returns("https://mygls.gls-spain.es/e/61197140246221/28004")

        Dim enlace = AgenciasViewModel.CalcularEnlaceSeguimiento(envio, agencia)

        Assert.AreEqual("https://mygls.gls-spain.es/e/61197140246221/28004", enlace)
    End Sub

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_SinAgenciaResuelta_DevuelveVacio()
        Dim envio As New EnviosAgencia With {.CodigoBarras = "61197140246221"}

        Assert.AreEqual(String.Empty, AgenciasViewModel.CalcularEnlaceSeguimiento(envio, Nothing))
    End Sub

    ' NestoAPI#595 (20/10/26): Correos Express ya no tiene clase, pero sus envíos antiguos conservan el enlace.
    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_EnvioAntiguoDeCorreosExpress_ConservaElEnlace()
        Dim envio As New EnviosAgencia With {.Agencia = 8, .CodigoBarras = "9312340002469982 "}

        Assert.AreEqual("https://s.correosexpress.com/c?n=9312340002469982", AgenciasViewModel.CalcularEnlaceSeguimiento(envio, Nothing))
    End Sub

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_EnvioAntiguoDeCorreosExpressSinCodigo_DevuelveVacio()
        Dim envio As New EnviosAgencia With {.Agencia = 8, .CodigoBarras = Nothing}

        Assert.AreEqual(String.Empty, AgenciasViewModel.CalcularEnlaceSeguimiento(envio, Nothing))
    End Sub

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_SinEnvio_DevuelveVacio()
        Assert.AreEqual(String.Empty, AgenciasViewModel.CalcularEnlaceSeguimiento(Nothing, A.Fake(Of IAgencia)()))
    End Sub

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_SiLaAgenciaLanza_DevuelveVacioSinPropagar()
        ' Antes cualquier excepción del setter se tragaba en el Catch general y dejaba el enlace
        ' vacío sin rastro; el helper la aísla y el resto del setter sigue funcionando.
        Dim envio As New EnviosAgencia()
        Dim agencia = A.Fake(Of IAgencia)()
        A.CallTo(Function() agencia.EnlaceSeguimiento(envio)).Throws(New NullReferenceException())

        Assert.AreEqual(String.Empty, AgenciasViewModel.CalcularEnlaceSeguimiento(envio, agencia))
    End Sub

    <TestMethod()>
    Public Sub CalcularEnlaceSeguimiento_EnlaceNothing_DevuelveVacio()
        Dim envio As New EnviosAgencia()
        Dim agencia = A.Fake(Of IAgencia)()
        A.CallTo(Function() agencia.EnlaceSeguimiento(envio)).Returns(Nothing)

        Assert.AreEqual(String.Empty, AgenciasViewModel.CalcularEnlaceSeguimiento(envio, agencia))
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlCargarDatos_HayUnaEmpresaSeleccionada()
        'arrange
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1  ",
            .Número = 1,
            .Clientes = New ClienteAgenciaModel()
        }
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorFactura(A(Of String).Ignored)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        Dim agencia = A.Fake(Of AgenciasTransporte)
        agencia.Empresa = "1  "
        agencia.Numero = 2
        agencia.Ruta = "XXX"
        A.CallTo(Function() servicio.CargarAgenciaPorRuta(A(Of String).Ignored, A(Of String).Ignored)).Returns(agencia)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)


        'act
        viewModel.cmdCargarDatos.Execute(Nothing)

        'assert
        Assert.IsNotNull(viewModel.empresaSeleccionada)
        Assert.AreEqual("1  ", viewModel.empresaSeleccionada.Número)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlCargarDatos_HayUnaAgenciaSeleccionada()
        'arrange
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1  ",
            .Número = 1,
            .Clientes = New ClienteAgenciaModel()
        }
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorFactura(A(Of String).Ignored)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        Dim agencia = A.Fake(Of AgenciasTransporte)
        agencia.Empresa = "1  "
        agencia.Numero = 2
        agencia.Ruta = "XXX"
        agencia.Nombre = "ASM"
        A.CallTo(Function() servicio.CargarAgenciaPorRuta(A(Of String).Ignored, A(Of String).Ignored)).Returns(agencia)
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS

        'act
        viewModel.cmdCargarDatos.Execute(Nothing)

        'assert
        Assert.IsNotNull(viewModel.agenciaSeleccionada)
        Assert.AreEqual(2, viewModel.agenciaSeleccionada.Numero)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_EnTramitados_AlSeleccionarAgencia_SePueblaListaTiposRetorno()
        ' Bug: en la pestaña Tramitados NO se llamaba a ActualizarListas al seleccionar agencia, así
        ' que listaTiposRetorno quedaba a Nothing y "Rehusado" fallaba con un aviso falso ("seleccione
        ' una agencia y un envío") aunque hubiera envío y agencia seleccionados.
        'arrange
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa})
        Dim pedido = New PedidoAgenciaModel With {.Empresa = "1  ", .Número = 1, .Clientes = New ClienteAgenciaModel()}
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorFactura(A(Of String).Ignored)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        Dim agencia = A.Fake(Of AgenciasTransporte)
        agencia.Empresa = "1  "
        agencia.Numero = 2
        agencia.Nombre = "ASM"
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.TRAMITADOS

        'act
        viewModel.cmdCargarDatos.Execute(Nothing)

        'assert
        Assert.IsNotNull(viewModel.agenciaSeleccionada, "Debe seleccionarse la agencia")
        Assert.IsNotNull(viewModel.listaTiposRetorno,
            "En Tramitados listaTiposRetorno debe poblarse al seleccionar agencia; si no, Rehusado da un aviso falso")
    End Sub

    '<TestMethod>
    'Public Sub AgenciaViewModel_AlCargarDatos_ConfiguraLaAgencia()
    ' YA NO SE CARGA LA AGENCIA POR RUTA, SINO QUE SELECCIONAMOS LA DE MENOR COSTE POR BULTOS Y PESO

    '    A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
    '    A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
    '    Dim pedido = New PedidoAgenciaModel With {
    '        .Empresa = "1",
    '        .Número = 36,
    '        .Clientes = New ClienteAgenciaModel(),
    '        .Ruta = "XXX" ' El Pedido sale por ruta XXX, eso es importante
    '    }
    '    A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(A(Of Integer).Ignored, True)).Returns(pedido)
    '    Dim empresa1 = A.Fake(Of Empresas)
    '    empresa1.Número = "1"
    '    Dim empresa2 = A.Fake(Of Empresas)
    '    empresa2.Número = "2"
    '    Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
    '        empresa1, empresa2
    '    }
    '    A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
    '    Dim agencia1 = A.Fake(Of AgenciasTransporte)
    '    agencia1.Empresa = "1"
    '    agencia1.Numero = 1
    '    agencia1.Nombre = "Otra agencia"
    '    agencia1.Ruta = "XXX" ' Esta agencia es de ruta XXX pero eso no prevalece
    '    Dim agencia2 = A.Fake(Of AgenciasTransporte)
    '    agencia2.Empresa = "1"
    '    agencia2.Numero = 2
    '    agencia2.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
    '    agencia2.Ruta = "YYY"
    '    A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia2) ' Lo que prevalece es que la agencia de la ruta XXX es la 2
    '    A.CallTo(Function() servicio.CargarListaAgencias("1")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
    '    A.CallTo(Function() servicio.CargarCliente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Returns(New Clientes With {.CodPostal = "28110"})
    '    viewModel = New AgenciasViewModel(servicio, configuracion, dialogService)
    '    viewModel.PestannaNombre = Pestannas.PEDIDOS
    '    viewModel.cmdCargarDatos.Execute(Nothing)


    '    Assert.IsNotNull(viewModel.empresaSeleccionada)
    '    Assert.AreEqual("1", viewModel.empresaSeleccionada.Número)
    '    Assert.IsNotNull(viewModel.agenciaSeleccionada)
    '    Assert.AreEqual(2, viewModel.agenciaSeleccionada.Numero) ' La agencia de la ruta XXX
    'End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlCargarDatos_SoloCargaLosDatosUnaVez()
        'arrange
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("12345     ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        Dim agencia = New AgenciasTransporte With {
            .Empresa = "1  ",
            .Numero = 2,
            .Ruta = "XXX"
        }
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1  ",
            .Número = 12345,
            .Clientes = New ClienteAgenciaModel()
        }
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(A(Of Integer).Ignored, True)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        A.CallTo(Function() servicio.CargarAgenciaPorRuta(A(Of String).Ignored, A(Of String).Ignored)).Returns(agencia)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)

        'act
        viewModel.cmdCargarDatos.Execute(Nothing)

        'assert
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).MustHaveHappenedOnceExactly
        A.CallTo(Function() servicio.CargarListaEmpresas()).MustHaveHappenedOnceExactly
        A.CallTo(Function() servicio.CargarListaEnviosPedido(A(Of String).Ignored, A(Of Integer).Ignored)).MustHaveHappenedOnceExactly
        A.CallTo(Function() servicio.CargarListaPendientes()).MustNotHaveHappened
        A.CallTo(Function() servicio.CargarListaEnvios(A(Of Integer).Ignored)).MustNotHaveHappened
        A.CallTo(Function() servicio.CargarListaEnviosTramitados(A(Of String).Ignored, A(Of Integer).Ignored, A(Of Date).Ignored)).MustNotHaveHappened
        A.CallTo(Function() servicio.CargarListaReembolsos(A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened
        A.CallTo(Function() servicio.CargarListaRetornos(A(Of String).Ignored, A(Of Integer).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlSeleccionarTabPendientes_ListaPendientesNoPuedeSerNulo()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.IsNotNull(viewModel.listaPendientes)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayEtiquetasPendientesAlSeleccionarLaTabPendientes_ListaPendientesTieneAlgunRegistro()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.AreEqual(1, viewModel.listaPendientes.Count)
        A.CallTo(Function() servicio.CargarListaPendientes()).MustHaveHappenedOnceExactly
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayEtiquetasPendientesAlSeleccionarLaTabPendientes_EnvioPendienteSeleccionadoNoEsNull()
        CrearViewModelConUnEnvioEnLaListaDePendientes()

        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.IsNotNull(viewModel.EnvioPendienteSeleccionado)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayEtiquetasPendientesAntesDeSeleccionarLaTabPendientes_ListaPendientesEstaVacia()
        CrearViewModelConUnEnvioEnLaListaDePendientes()

        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)

        Assert.IsNotNull(viewModel.listaPendientes)
        Assert.AreEqual(0, viewModel.listaPendientes.Count)
    End Sub

    '' seleccionar pestaña pendientes se desactiva la combo de agencias, porque tratamos todos juntos

    <TestMethod>
    Public Sub AgenciaViewModel_AlInsertarEnvio_SiEstaPendienteCogeLaAgenciaDelPendiente()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.ETIQUETAS

        viewModel.numeroPedido = 12345

        Assert.AreEqual("Canteras", viewModel.agenciaSeleccionada.Nombre)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlSeleccionarLaTabPendientesVariasVeces_LaListaPendientesMantieneElNumeroDeRegistros()
        CrearViewModelConUnEnvioEnLaListaDePendientes()

        viewModel.PestannaNombre = Pestannas.PENDIENTES
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.AreEqual(1, viewModel.listaPendientes.Count)
        A.CallTo(Function() servicio.CargarListaPendientes()).MustHaveHappenedTwiceExactly
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiNoHayEnvioPendienteSeleccionado_ElBotonBorrarEstaInactivo()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)
        viewModel.EnvioPendienteSeleccionado = Nothing

        Assert.IsFalse(viewModel.BorrarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayEnvioPendienteSeleccionado_ElBotonBorrarEstaActivo()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        A.CallTo(Function() configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(True)
        viewModel.cmdCargarDatos.Execute(Nothing)
        viewModel.EnvioPendienteSeleccionado = A.Fake(Of EnvioAgenciaWrapper)

        Assert.IsTrue(viewModel.BorrarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiNoHayCambiosSinGuardar_ElBotonGuardarEstaInactivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.IsFalse(viewModel.GuardarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayCambiosSinGuardar_ElBotonGuardarEstaActivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        viewModel.EnvioPendienteSeleccionado.Direccion = "nombre nuevo"

        Assert.IsTrue(viewModel.GuardarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiElNuevoEstaSinGuardar_ElBotonGuardarEstaActivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.IsTrue(viewModel.GuardarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiElNuevoEstaGuardado_ElBotonGuardarEstaInactivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)
        viewModel.GuardarEnvioPendienteCommand.Execute(Nothing)

        Assert.IsFalse(viewModel.GuardarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlSeleccionarLaTabPendientes_ElBotonInsertarEstaActivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()

        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.IsTrue(viewModel.InsertarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayCambiosSinGuardar_ElBotonInsertarEstaInactivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.EnvioPendienteSeleccionado.Nombre = "Carlos"

        Assert.IsFalse(viewModel.InsertarEnvioPendienteCommand.CanExecute(Nothing))
    End Sub

    ' si se modifica alguna propiedad de EnvioPendienteSeleccionado hay que raise el guardar e insertar 

    <TestMethod>
    Public Sub AgenciasViewModel_AlInsertar_TenemosUnEnvioMas()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.AreEqual(2, viewModel.listaPendientes.Count)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlInsertar_ElNuevoEnvioEstaEnPendientes()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.AreEqual(CType(-1, Short), viewModel.EnvioPendienteSeleccionado.Estado)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlInsertar_HayUnaLlamadaPropertyChangeDeInsertar()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        Dim ejecutado As Boolean = False
        Dim seHaEjecutado = Sub()
                                ejecutado = True
                            End Sub
        AddHandler viewModel.InsertarEnvioPendienteCommand.CanExecuteChanged, seHaEjecutado

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.IsTrue(ejecutado)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlInsertar_SiNoHayAgenciaNiEmpresaLasCoge()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim envio = New EnvioAgenciaWrapper With {
            .Numero = 123,
            .Empresa = "1",
            .Agencia = 2
        }

        Dim agencia = New AgenciasTransporte With {
            .Empresa = "1",
            .Numero = 2,
            .Ruta = "XXX",
            .Nombre = "ASM"
        }
        A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia)
        Dim listaAgencias = New ObservableCollection(Of AgenciasTransporte) From {agencia}
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(listaAgencias)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.IsNotNull(viewModel.empresaSeleccionada)
        Assert.IsNotNull(viewModel.agenciaSeleccionada)
    End Sub

    ' Este test hay que actualizarlo si cambiamos la agencia por defecto.
    <TestMethod()>
    Public Sub AgenciaViewModel_AlInsertar_CogeLosValoresPorDefecto()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        Assert.AreEqual(New AgenciaASM().ServicioDefecto(), viewModel.servicioActual.ServicioId)
        Assert.AreEqual(New AgenciaASM().HorarioDefecto, viewModel.horarioActual.id)
        Assert.AreEqual(New AgenciaASM().paisDefecto, viewModel.paisActual.Id)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_CuandoNoHayEnvioPendienteSeleccionado_LosCamposDeLaTabPendientesEstanInactivos()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.EnvioPendienteSeleccionado = Nothing

        Assert.IsFalse(viewModel.HayUnEnvioPendienteSeleccionado)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_CuandoCambiaEnvioPendienteSeleccionado_SeActualizaHayUnEnvioPendienteSeleccionado()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)
        Dim vecesEjecutado As Integer = 0
        Dim seHaEjecutado = Sub(s, e)
                                If e.PropertyName = "HayUnEnvioPendienteSeleccionado" Then
                                    vecesEjecutado += 1
                                End If
                            End Sub
        AddHandler viewModel.PropertyChanged, seHaEjecutado
        viewModel.EnvioPendienteSeleccionado = Nothing

        Assert.AreEqual(1, vecesEjecutado)
    End Sub

    ' Otra forma más elegante de hacer lo mismo que en AgenciaViewModel_AlInsertar_HayUnaLlamadaPropertyChangeDeInsertar
    <TestMethod>
    Public Sub AgenciaViewModel_AlInsertar_HayUnaLlamadaPropertyChangeDeBorrar()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        Dim handler = A.Fake(Of EventHandler)
        AddHandler viewModel.BorrarEnvioPendienteCommand.CanExecuteChanged, handler

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        A.CallTo(Sub() handler.Invoke(A(Of Object).Ignored, A(Of EventArgs).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlModificarAlgunaPropiedadDelEnvioPendienteSeleccionado_HayUnaLlamadaPropertyChangeDeBorrar()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        Dim handler = A.Fake(Of EventHandler)
        AddHandler viewModel.BorrarEnvioPendienteCommand.CanExecuteChanged, handler

        viewModel.EnvioPendienteSeleccionado.Nombre = "Carlos"
        viewModel.EnvioPendienteSeleccionado.Fecha = New DateTime(2017, 10, 26)
        viewModel.EnvioPendienteSeleccionado.Horario = 2

        A.CallTo(Sub() handler.Invoke(A(Of Object).Ignored, A(Of EventArgs).Ignored)).MustHaveHappened(3, Times.Exactly)
    End Sub


    <TestMethod>
    Public Sub AgenciaViewModel_AlInsertarPendiente_HayUnaLlamadaPropertyChangeDeInsertar()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        Dim handler = A.Fake(Of EventHandler)
        AddHandler viewModel.InsertarEnvioPendienteCommand.CanExecuteChanged, handler

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        A.CallTo(Sub() handler.Invoke(A(Of Object).Ignored, A(Of EventArgs).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlBorrarPendiente_HayUnaLlamadaPropertyChangeDeBorrar()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        Dim handler = A.Fake(Of EventHandler)
        AddHandler viewModel.BorrarEnvioPendienteCommand.CanExecuteChanged, handler

        viewModel.BorrarEnvioPendienteCommand.Execute(Nothing)

        A.CallTo(Sub() handler.Invoke(A(Of Object).Ignored, A(Of EventArgs).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlBorrarPendiente_TenemosUnEnvioMenos()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.BorrarEnvioPendienteCommand.Execute(Nothing)

        Assert.AreEqual(0, viewModel.listaPendientes.Count)
    End Sub

    ' al imprimir etiqueta busca si hay etiqueta pendiente antes de crear una nueva

    <TestMethod>
    Public Sub AgenciaViewModel_SiAlBorrarEnvioPendienteNoQuedanMas_EnvioPendienteSeleccionadoTieneQueSerNulo()
        'arrange
        Dim agencia = New AgenciasTransporte With {
            .Empresa = "1  ",
            .Numero = 2,
            .Ruta = "XXX"
        }
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        'A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1  ",
            .Número = 1,
            .Clientes = New ClienteAgenciaModel()
        }
        ElUsuarioAceptaTodo()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)
        Dim horario As tipoIdDescripcion = New tipoIdDescripcion With {.id = 1, .descripcion = "horario estándar"}
        viewModel.listaHorarios = New ObservableCollection(Of tipoIdDescripcion) From {
            horario
        }
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)
        viewModel.BorrarEnvioPendienteCommand.Execute(Nothing)

        Assert.IsNull(viewModel.EnvioPendienteSeleccionado)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayUnEnvioPendienteSeleccionado_BorrarCommandEstaActivo()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        Dim vecesEjecutado As Integer = 0
        Dim seHaEjecutado = Sub()
                                vecesEjecutado += 1
                            End Sub
        AddHandler viewModel.BorrarEnvioPendienteCommand.CanExecuteChanged, seHaEjecutado
        viewModel.PestannaNombre = Pestannas.PENDIENTES

        Assert.IsTrue(viewModel.BorrarEnvioPendienteCommand.CanExecute(Nothing))
        Assert.AreEqual(1, vecesEjecutado)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_SiHayUnEnvioPendienteSeleccionadoCreandose_AlCambiarDeAgenciaCambiaLaDelEnvio()
        CrearViewModelConUnEnvioEnLaListaDePendientes()
        Dim agencia2 = New AgenciasTransporte With {
            .Empresa = "1",
            .Numero = 8,
            .Ruta = "XXX",
            .Nombre = "Canteras"
        }
        viewModel.listaAgencias.Add(agencia2)
        viewModel.PestannaNombre = Pestannas.PENDIENTES
        viewModel.InsertarEnvioPendienteCommand.Execute(Nothing)

        viewModel.agenciaSeleccionada = agencia2

        Assert.AreEqual(8, viewModel.EnvioPendienteSeleccionado.Agencia)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_AlBorrarEnvio_SeEliminaDeListaEnviosPedido()
        CrearViewModelConUnEnvioEnLaListaDePedidos()

        viewModel.envioActual = viewModel.listaEnviosPedido.Single

        viewModel.cmdBorrar.Execute(Nothing)

        Assert.AreEqual(0, viewModel.listaEnviosPedido.Count)
    End Sub


    <TestMethod>
    Public Sub AgenciaViewModel_AlCambiarDeAgenciaEnPestannaEnCurso_CambiaElEnvioActual()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("12345     ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1",
            .Número = 12345,
            .Nº_Cliente = "1",
            .Contacto = "0"
        }

        Dim cliente = New Clientes() With {
            .Empresa = "1",
            .Nº_Cliente = "1",
            .Contacto = "0",
            .Nombre = "Nombre cliente",
            .Dirección = "Dirección cliente",
            .Población = "Población cliente",
            .Provincia = "Provincia cliente",
            .CodPostal = "28001",
            .Teléfono = "911234567"
        }
        pedido.Clientes = ClienteAgencia(cliente)
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(12345, False)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim agencia1 = A.Fake(Of AgenciasTransporte)
        agencia1.Empresa = "1"
        agencia1.Numero = 1
        agencia1.Nombre = "ASM"
        agencia1.Ruta = "YYY"
        Dim agencia2 = A.Fake(Of AgenciasTransporte)
        agencia2.Empresa = "1"
        agencia2.Numero = 2
        agencia2.Nombre = "Canteras"
        agencia2.Ruta = "XXX"
        A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia2)
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
        Dim envio1 = A.Fake(Of EnviosAgencia)
        envio1.Pais = 34 ' España
        Dim envio2 = A.Fake(Of EnviosAgencia)
        envio2.Pais = 34 ' España
        A.CallTo(Function() servicio.CargarListaEnvios(1)).Returns(New ObservableCollection(Of EnviosAgencia) From {envio1})
        A.CallTo(Function() servicio.CargarListaEnvios(2)).Returns(New ObservableCollection(Of EnviosAgencia) From {envio2})

        A.CallTo(Function() servicio.CargarListaEnviosPedido("1", 12345)).Returns(New ObservableCollection(Of EnviosAgencia) From {envio1})
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.agenciaSeleccionada = agencia1
        Assert.IsNotNull(viewModel.paisActual)
        Assert.AreEqual(viewModel.envioActual.Pais, viewModel.paisActual.Id)

        viewModel.PestannaNombre = Pestannas.EN_CURSO

        viewModel.agenciaSeleccionada = agencia2
        Assert.IsNotNull(viewModel.paisActual)
        Assert.AreEqual(viewModel.envioActual.Pais, viewModel.paisActual.Id)
    End Sub

    ' 10/09/26 (Aida, ELMAH): teclear el numero de un pedido ESPEJO (empresa 3) tiraba la seleccion con
    ' "Sequence contains no matching element": las tarifas locales llevan numeros de agencia de la
    ' empresa 1 (ASM=1, CEX=8...) y la lista de agencias es la de la empresa seleccionada, asi que
    ' ninguna casaba por empresa. Los envios salen SIEMPRE por las agencias de la empresa 1 (no hay
    ' envios de la 3 desde 2020).
    <TestMethod>
    Public Sub AgenciaViewModel_PedidoDeLaEmpresaEspejo_CogeLaMismaAgenciaEnEsaEmpresaSinReventar()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        Dim empresa1 = A.Fake(Of Empresas)
        empresa1.Número = "1  "
        Dim empresa3 = A.Fake(Of Empresas)
        empresa3.Número = "3  "
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa1, empresa3})
        Dim pedidoNormal = New PedidoAgenciaModel With {.Empresa = "1  ", .Número = 12345, .Nº_Cliente = "1", .Contacto = "0"}
        pedidoNormal.Clientes = ClienteAgencia(New Clientes() With {
            .Empresa = "1  ", .Nº_Cliente = "1", .Contacto = "0", .Nombre = "Cliente normal",
            .Dirección = "Calle", .Población = "Algete", .Provincia = "Madrid", .CodPostal = "28110", .Teléfono = "911234567"})
        Dim pedidoEspejo = New PedidoAgenciaModel With {.Empresa = "3  ", .Número = 924696, .Nº_Cliente = "14532", .Contacto = "0"}
        pedidoEspejo.Clientes = ClienteAgencia(New Clientes() With {
            .Empresa = "3  ", .Nº_Cliente = "14532", .Contacto = "0", .Nombre = "Cliente espejo",
            .Dirección = "Calle", .Población = "Algete", .Provincia = "Madrid", .CodPostal = "28110", .Teléfono = "911234567"})
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(12345, False)).Returns(pedidoNormal)
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(924696, False)).Returns(Nothing)
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(924696, True)).Returns(pedidoEspejo)
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, 12345)).Returns(pedidoNormal)
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, 924696)).Returns(pedidoEspejo)
        Dim asm1 = A.Fake(Of AgenciasTransporte)
        asm1.Empresa = "1  "
        asm1.Numero = 1
        asm1.Nombre = "ASM"
        Dim cex1 = A.Fake(Of AgenciasTransporte)
        cex1.Empresa = "1  "
        cex1.Numero = 8
        cex1.Nombre = "Canteras"
        Dim asm3 = A.Fake(Of AgenciasTransporte)
        asm3.Empresa = "3  "
        asm3.Numero = 5
        asm3.Nombre = "ASM"
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).That.Matches(Function(e) e.Trim() = "1"))).Returns(New ObservableCollection(Of AgenciasTransporte) From {asm1, cex1})
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).That.Matches(Function(e) e.Trim() = "3"))).Returns(New ObservableCollection(Of AgenciasTransporte) From {asm3})
        A.CallTo(Function() servicio.CargarAgencia(1)).Returns(asm1)
        A.CallTo(Function() servicio.CargarAgencia(8)).Returns(cex1)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)
        viewModel.numeroPedido = "12345"
        ' Como en produccion: el reembolso llega por la API DESPUES de que el setter de numeroPedido
        ' haya cambiado la ventana a la empresa 3, y la agencia se elige en esa continuacion.
        Dim reembolso As New TaskCompletionSource(Of Decimal)
        A.CallTo(Function() servicio.ImporteReembolso(A(Of String).That.Matches(Function(e) e.Trim() = "3"), 924696)).Returns(reembolso.Task)

        viewModel.numeroPedido = "924696"
        reembolso.SetResult(0D)

        Assert.IsNotNull(viewModel.pedidoSeleccionado)
        Assert.AreEqual("3  ", viewModel.pedidoSeleccionado.Empresa)
        Assert.AreEqual("3  ", viewModel.empresaSeleccionada.Número, "la ventana cambia a la empresa del pedido, como siempre")
        Assert.IsNotNull(viewModel.agenciaSeleccionada, "no revienta: la agencia se elige por nombre en la empresa del pedido")
        Assert.AreEqual(5, viewModel.agenciaSeleccionada.Numero, "la misma agencia (ASM) pero la de la empresa 3")
    End Sub

    '<TestMethod>
    'Public Sub AgenciaViewModel_ConfigurarAgencia_CogeLaAgenciaQueCoincidaLaRuta()
    '    A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
    '    A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
    '    Dim empresa = A.Fake(Of Empresas)
    '    empresa.Número = "1"
    '    Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
    '        empresa
    '    }
    '    A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
    '    Dim agencia1 = A.Fake(Of AgenciasTransporte)
    '    agencia1.Empresa = "1"
    '    agencia1.Numero = 1
    '    agencia1.Nombre = "OnTime"
    '    agencia1.Ruta = "YYY"
    '    Dim agencia2 = A.Fake(Of AgenciasTransporte)
    '    agencia2.Empresa = "1"
    '    agencia2.Numero = 2
    '    agencia2.Nombre = "ASM"
    '    agencia2.Ruta = "XXX"
    '    A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia2)
    '    A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
    '    Dim pedido = A.Fake(Of CabPedidoVta)
    '    pedido.Empresa = "1"
    '    pedido.Ruta = "XXX"
    '    A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(123456, True)).Returns(pedido)
    '    viewModel = New AgenciasViewModel(servicio, configuracion, dialogService)
    '    viewModel.PestañaSeleccionada = New TabItem With {.Name = Pestannas.PEDIDOS}
    '    viewModel.cmdCargarDatos.Execute(Nothing)

    '    viewModel.numeroPedido = 123456

    '    Assert.IsNotNull(viewModel.agenciaSeleccionada)
    '    Assert.AreEqual(2, viewModel.agenciaSeleccionada.Numero)
    'End Sub

    '' Comentamos el test, porqeu ahora sacamos todo por la misma agencia
    '<TestMethod>
    'Public Sub AgenciaViewModel_ConfigurarAgencia_SiTieneReembolsoCogeLaAgenciaDeReembolso()
    '    A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
    '    A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
    '    Dim empresa = A.Fake(Of Empresas)
    '    empresa.Número = "1"
    '    Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
    '        empresa
    '    }
    '    A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
    '    Dim agencia1 = A.Fake(Of AgenciasTransporte)
    '    agencia1.Empresa = "1"
    '    agencia1.Numero = 1
    '    agencia1.Nombre = "OnTime"
    '    agencia1.Ruta = "YYY"
    '    Dim agencia2 = A.Fake(Of AgenciasTransporte)
    '    agencia2.Empresa = "1"
    '    agencia2.Numero = 2
    '    agencia2.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
    '    agencia2.Ruta = "XXX"
    '    A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "YYY")).Returns(agencia1)
    '    A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
    '    Dim pedido = A.Fake(Of CabPedidoVta)
    '    pedido.Empresa = "1"
    '    pedido.Número = 123456
    '    pedido.Ruta = "YYY"
    '    pedido.IVA = "G21"
    '    A.CallTo(Function() servicio.CargarLineasPedidoSinPicking(123456)).Returns(New List(Of LinPedidoVta) From {New LinPedidoVta With {.Total = 1}})
    '    A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(123456, True)).Returns(pedido)
    '    A.CallTo(Function() servicio.CargarEnvio("1", 123456)).Returns(Nothing)
    '    viewModel = New AgenciasViewModel(servicio, configuracion, dialogService)
    '    viewModel.PestannaNombre = Pestannas.PEDIDOS
    '    viewModel.cmdCargarDatos.Execute(Nothing)

    '    viewModel.numeroPedido = 123456

    '    Assert.IsNotNull(viewModel.agenciaSeleccionada)
    '    Assert.AreEqual(Constantes.Agencias.AGENCIA_REEMBOLSOS, viewModel.agenciaSeleccionada.Nombre)
    'End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_ConfigurarAgencia_SiNoTieneReembolsoCogeLaAgenciaPorDefecto()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim agencia1 = A.Fake(Of AgenciasTransporte)
        agencia1.Empresa = "1"
        agencia1.Numero = 1
        agencia1.Nombre = "ASM" ' Nesto#443: la agencia por defecto ya no es Sending
        agencia1.Ruta = "YYY"
        Dim agencia2 = A.Fake(Of AgenciasTransporte)
        agencia2.Empresa = "1"
        agencia2.Numero = 2
        agencia2.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
        agencia2.Ruta = "XXX"
        A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "YYY")).Returns(agencia1)
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
        ' Nesto#340 (A3): el CP del contacto viene en el pedido de la API, ya no se relee la ficha
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1",
            .Número = 123456,
            .Clientes = New ClienteAgenciaModel With {.CodPostal = "28110"}
        }
        'A.CallTo(Function() servicio.CargarLineasPedidoSinPicking(123456)).Returns(New List(Of LinPedidoVta) From {New LinPedidoVta With {.Total = 1}})
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(123456, True)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.numeroPedido = 123456
        viewModel.paisActual = New Pais(99, "NARNIA")

        Assert.IsNotNull(viewModel.agenciaSeleccionada)
        Assert.AreEqual(Constantes.Agencias.AGENCIA_DEFECTO, viewModel.agenciaSeleccionada.Nombre)
    End Sub

    '<TestMethod>
    'Public Sub AgenciaViewModel_ConfigurarAgencia_CogeLaAgenciaDeLaEmpresaCorrecta()
    ' YA NO SE SELECCIONA LA AGENCIA POR RUTA, SINO QUE LO HACEMOS POR MENOR COSTE DE BULTOS Y PESO
    '    A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
    '    A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("36")
    '    Dim empresa1 = A.Fake(Of Empresas)
    '    empresa1.Número = "1"
    '    Dim empresa2 = A.Fake(Of Empresas)
    '    empresa2.Número = "2"
    '    Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
    '        empresa1, empresa2
    '    }
    '    A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
    '    Dim agencia1 = A.Fake(Of AgenciasTransporte)
    '    agencia1.Empresa = "1"
    '    agencia1.Numero = 1
    '    agencia1.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
    '    agencia1.Ruta = "XXX"
    '    Dim agencia2 = A.Fake(Of AgenciasTransporte)
    '    agencia2.Empresa = "2"
    '    agencia2.Numero = 2
    '    agencia2.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
    '    agencia2.Ruta = "XXX"
    '    A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia1)
    '    A.CallTo(Function() servicio.CargarAgenciaPorRuta("2", "XXX")).Returns(agencia2)
    '    A.CallTo(Function() servicio.CargarListaAgencias("1")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1})
    '    A.CallTo(Function() servicio.CargarListaAgencias("2")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia2})
    '    A.CallTo(Function() servicio.CargarCliente(A(Of String).Ignored, A(Of String).Ignored, A(Of String).Ignored)).Returns(New Clientes With {.CodPostal = "28110"})
    '    Dim pedido = A.Fake(Of CabPedidoVta)
    '    pedido.Empresa = "2"
    '    pedido.Número = 123456
    '    pedido.IVA = "G21"
    '    pedido.Ruta = "XXX"
    '    A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(123456, True)).Returns(pedido)
    '    viewModel = New AgenciasViewModel(servicio, configuracion, dialogService)
    '    viewModel.PestannaNombre = Pestannas.PEDIDOS
    '    viewModel.cmdCargarDatos.Execute(Nothing)

    '    viewModel.numeroPedido = 123456

    '    Assert.IsNotNull(viewModel.empresaSeleccionada)
    '    Assert.AreEqual("2", viewModel.empresaSeleccionada.Número)
    '    Assert.IsNotNull(viewModel.agenciaSeleccionada)
    '    Assert.AreEqual(2, viewModel.agenciaSeleccionada.Numero)
    'End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_FiltrarTramitados_SiSeBuscaPorNombreLoEncuentra()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim empresa1 = A.Fake(Of Empresas)
        empresa1.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa1
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim agencia1 = A.Fake(Of AgenciasTransporte)
        agencia1.Empresa = "1"
        agencia1.Numero = 1
        agencia1.Nombre = Constantes.Agencias.AGENCIA_REEMBOLSOS
        agencia1.Ruta = "XXX"
        Dim agencia2 = A.Fake(Of AgenciasTransporte)
        agencia2.Empresa = "1"
        agencia2.Numero = 2
        agencia2.Nombre = "ASM"
        agencia2.Ruta = "XXX"
        A.CallTo(Function() servicio.CargarListaAgencias("1")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1, agencia2})
        Dim envio = A.Fake(Of EnviosAgencia)
        envio.Agencia = 2
        A.CallTo(Function() servicio.CargarListaEnviosTramitadosPorNombre("1", "Carlos")).Returns(New ObservableCollection(Of EnviosAgencia) From {envio})
        viewModel.PestannaNombre = Pestannas.TRAMITADOS
        A.CallTo(Function() servicio.CargarAgencia(2)).Returns(agencia2)
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.nombreFiltro = "Carlos"

        Assert.AreEqual(1, viewModel.listaEnviosTramitados.Count)
    End Sub



    <TestMethod>
    Public Sub AgenciaViewModel_AlSeleccionarTabIncidentados_CargaTodosLosIncidentados()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim empresa1 = A.Fake(Of Empresas)
        empresa1.Número = "1"
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa1})
        Dim agencia1 = A.Fake(Of AgenciasTransporte)
        agencia1.Empresa = "1"
        agencia1.Numero = 2
        agencia1.Nombre = "ASM"
        agencia1.Ruta = "XXX"
        A.CallTo(Function() servicio.CargarListaAgencias("1")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1})
        Dim envio = A.Fake(Of EnviosAgencia)
        envio.Estado = CShort(3) ' Incidentado
        A.CallTo(Function() servicio.CargarListaIncidentados("1")).Returns(New ObservableCollection(Of EnviosAgencia) From {envio})
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.PestannaNombre = Pestannas.INCIDENTADOS

        Assert.AreEqual(1, viewModel.listaIncidentados.Count)
        A.CallTo(Function() servicio.CargarListaIncidentados("1")).MustHaveHappened()
    End Sub

    ' Nesto#468: la pestaña Retrasados. El servidor decide qué es retrasado; el ViewModel manda
    ' el umbral (4 por defecto) y los filtros, y al seleccionar una fila materializa envioActual
    ' para que las acciones de siempre (seguimiento, actualizar estado, copiar) funcionen.

    <TestMethod>
    Public Sub AgenciaViewModel_AlSeleccionarTabRetrasados_CargaConElUmbralPorDefectoYSinFiltros()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim retrasado = New EnvioRetrasadoModel With {.Numero = 247926, .Agencia = 11, .DiasTranscurridos = 19, .DetalleEstado = "REPARTO"}
        A.CallTo(Function() servicio.CargarListaRetrasados(AgenciasViewModel.DIAS_UMBRAL_RETRASADOS_POR_DEFECTO, Nothing, Nothing)).
            Returns(New List(Of EnvioRetrasadoModel) From {retrasado})

        viewModel.PestannaNombre = Pestannas.RETRASADOS

        Assert.AreEqual(1, viewModel.listaRetrasados.Count)
        Assert.AreEqual(247926, viewModel.listaRetrasados.Single().Numero)
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_Retrasados_ConSoloAgenciaSeleccionadaYVendedor_LosMandaComoFiltro()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim empresa1 = A.Fake(Of Empresas)
        empresa1.Número = "1"
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa1})
        Dim agencia1 = A.Fake(Of AgenciasTransporte)
        agencia1.Empresa = "1"
        agencia1.Numero = 11
        agencia1.Nombre = "Innovatrans"
        A.CallTo(Function() servicio.CargarListaAgencias("1")).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia1})
        viewModel.cmdCargarDatos.Execute(Nothing)
        viewModel.agenciaSeleccionada = agencia1
        viewModel.soloAgenciaSeleccionadaRetrasados = True
        viewModel.vendedorFiltroRetrasados = "NV"
        viewModel.diasUmbralRetrasados = 7

        viewModel.cmdCargarRetrasados.Execute(Nothing)

        A.CallTo(Function() servicio.CargarListaRetrasados(7, 11, "NV")).MustHaveHappened()
    End Sub

    <TestMethod>
    Public Sub AgenciaViewModel_Retrasados_AlSeleccionarUnaFila_EnvioActualLlevaLoQueUsanLasAcciones()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1")
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim retrasado = New EnvioRetrasadoModel With {.Numero = 247926, .Empresa = "1  ", .Pedido = 925001, .Cliente = "15191",
            .Agencia = 11, .NombreAgencia = "Innovatrans", .CodigoBarras = "0123456789", .DetalleEstado = "REPARTO", .DiasTranscurridos = 19}
        Dim agencia11 = A.Fake(Of AgenciasTransporte)
        agencia11.Empresa = "1"
        agencia11.Numero = 11
        agencia11.Nombre = "Innovatrans"
        A.CallTo(Function() servicio.CargarAgencia(11)).Returns(agencia11)

        viewModel.envioRetrasadoActual = retrasado

        Assert.IsNotNull(viewModel.envioActual)
        Assert.AreEqual(247926, viewModel.envioActual.Numero)
        Assert.AreEqual(925001, viewModel.envioActual.Pedido)
        Assert.AreEqual("0123456789", viewModel.envioActual.CodigoBarras)
        Assert.AreEqual(11, viewModel.envioActual.Agencia)
        Assert.AreEqual("Innovatrans", viewModel.envioActual.AgenciasTransporte.Nombre)
        Assert.AreEqual(CShort(1), viewModel.envioActual.Estado, "Un retrasado es, por definición, un tramitado")
    End Sub

    ' Nesto#395: con un envío PENDIENTE de tienda online, el destino real (CP del pendiente) debe
    ' prevalecer sobre el CP de la ficha del cliente del pedido (el almacén) al seleccionar el pedido,
    ' para que el ImporteGasto/zona se calculen contra el destino real.
    <TestMethod>
    Public Sub AgenciaViewModel_ConEnvioPendiente_CodPostalEnvioEsElDelDestinoRealNoElDelCliente()
        'arrange
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("12345     ")

        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa})

        Dim agencia = New AgenciasTransporte With {
            .Empresa = "1",
            .Numero = 1,
            .Ruta = "NNN",
            .Nombre = Constantes.Agencias.AGENCIA_DEFECTO
        }
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        A.CallTo(Function() servicio.CargarAgenciaPorRuta(A(Of String).Ignored, A(Of String).Ignored)).Returns(agencia)

        ' Ficha del cliente del pedido: tienda online en Algete (28110) -> zona Provincial.
        Dim cliente = New Clientes() With {
            .Empresa = "1",
            .Nº_Cliente = "1",
            .Contacto = "0",
            .Nombre = "VENTAS TIENDA ONLINE",
            .Dirección = "C/ Río Tiétar, 11",
            .Población = "Algete",
            .Provincia = "Madrid",
            .CodPostal = "28110",
            .Teléfono = "911234567"
        }
        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1",
            .Número = 12345,
            .Nº_Cliente = "1",
            .Contacto = "0",
            .Clientes = ClienteAgencia(cliente)
        }
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(A(Of Integer).Ignored, True)).Returns(pedido)
        A.CallTo(Function() servicio.LeerPedidoParaAgencia("1", 12345)).Returns(pedido)
        A.CallTo(Function() servicio.ImporteReembolso("1", 12345)).Returns(Task.FromResult(0D))
        A.CallTo(Function() servicioPedidos.DebeImprimirDocumento(A(Of String).Ignored)).Returns(Task.FromResult(False))

        ' Envío PENDIENTE (tienda online) con el destino REAL: Donostia, CP 20018 -> zona Peninsular.
        Dim envioPendiente = New EnviosAgencia With {
            .Empresa = "1",
            .Pedido = 12345,
            .CodPostal = "20018",
            .Poblacion = "Donostia",
            .Provincia = "Gipuzkoa",
            .Nombre = "Cliente final",
            .AgenciasTransporte = agencia
        }
        A.CallTo(Function() servicio.CargarEnvio("1", 12345)).Returns(envioPendiente)
        A.CallTo(Function() servicio.CargarListaEnviosPedido("1", 12345)).Returns(New ObservableCollection(Of EnviosAgencia))

        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS

        'act
        viewModel.cmdCargarDatos.Execute(Nothing)

        'assert: el CP y la población usados para el coste son los del destino real, no los del cliente
        Assert.AreEqual("20018", viewModel.codPostalEnvio, "Debe usar el CP del envío pendiente (destino real), no el de la ficha del cliente (28110)")
        Assert.AreEqual("Donostia", viewModel.poblacionEnvio, "Debe usar la población del envío pendiente")
    End Sub

    ' #252: sin peso no se puede tramitar (el comparador no sabría la agencia más barata).
    <TestMethod>
    Public Sub AgenciaViewModel_AlInsertarSinPeso_NoTramitaYAvisa()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        ' Peso por defecto = 0.

        viewModel.cmdInsertar.Execute(Nothing)

        ' Sin peso no se crea el envío (se aborta antes de InsertarRegistro). Se comprueba el efecto.
        A.CallTo(Function() servicio.Insertar(A(Of EnviosAgencia).Ignored)).MustNotHaveHappened()
    End Sub

    ''' <summary>El usuario acepta todas las confirmaciones (y no teclea ningún texto).</summary>
    Private Sub ElUsuarioAceptaTodo()
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(True)
        A.CallTo(Sub() dialogService.ShowConfirmation(A(Of String).Ignored, A(Of String).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)) _
         .Invokes(Sub(titulo As String, mensaje As String, callback As Action(Of ResultadoDialogo))
                      callback?.Invoke(New ResultadoDialogo(ResultadoBoton.OK))
                  End Sub)
        A.CallTo(Function() dialogService.GetText(A(Of String).Ignored, A(Of String).Ignored)).Returns(Nothing)
    End Sub

    Private Sub CrearViewModelConUnEnvioEnLaListaDePendientes()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("12345     ")
        A.CallTo(Function() configuracion.UsuarioEnGrupo(A(Of String).Ignored)).Returns(True)

        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim envio = New EnvioAgenciaWrapper With {
            .Numero = 123,
            .Empresa = "1",
            .Agencia = 2
        }
        Dim listaEnvios = New List(Of EnvioAgenciaWrapper) From {
            envio
        }
        A.CallTo(Function() servicio.CargarListaPendientes()).Returns(listaEnvios)

        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1",
            .Número = 12345,
            .Nº_Cliente = "1",
            .Contacto = "0"
        }

        Dim cliente = New Clientes() With {
            .Empresa = "1",
            .Nº_Cliente = "1",
            .Contacto = "0",
            .Nombre = "Nombre cliente",
            .Dirección = "Dirección cliente",
            .Población = "Población cliente",
            .Provincia = "Provincia cliente",
            .CodPostal = "07001",
            .Teléfono = "911234567"
        }
        pedido.Clientes = ClienteAgencia(cliente)
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(12345, False)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)

        Dim agencia = New AgenciasTransporte With {
            .Empresa = "1",
            .Numero = 2,
            .Ruta = "XXX",
            .Nombre = "Canteras" ' NestoAPI#595: antes Correos Express (AGENCIA_REEMBOLSOS), que ya no tiene clase
        }
        Dim agencia2 = New AgenciasTransporte With {
            .Empresa = "1",
            .Numero = 1,
            .Ruta = "NNN",
            .Nombre = Constantes.Agencias.AGENCIA_DEFECTO
        }
        A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia)
        Dim listaAgencias = New ObservableCollection(Of AgenciasTransporte) From {agencia, agencia2}
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(listaAgencias)
        Dim envioSinWrapper As EnviosAgencia = envio.ToEnvioAgencia
        envioSinWrapper.AgenciasTransporte = agencia
        A.CallTo(Function() servicio.CargarEnvio("1", 12345)).Returns(envioSinWrapper)
        ElUsuarioAceptaTodo()

        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)
    End Sub

    ''' <summary>
    ''' Nesto#340 (A3): los fixtures siguen construyendo la entidad Clientes porque otros mocks
    ''' (CargarCliente...) la siguen necesitando; el pedido, en cambio, ya lleva el POCO. Esta
    ''' proyeccion evita repetir el mapeo en cada test.
    ''' </summary>
    Private Shared Function ClienteAgencia(cliente As Clientes) As ClienteAgenciaModel
        Return New ClienteAgenciaModel With {
            .Nombre = cliente.Nombre,
            .Dirección = cliente.Dirección,
            .Población = cliente.Población,
            .Provincia = cliente.Provincia,
            .CodPostal = cliente.CodPostal,
            .Teléfono = cliente.Teléfono
        }
    End Function

    Private Sub CrearViewModelConUnEnvioEnLaListaDePedidos()
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        A.CallTo(Function() configuracion.leerParametro("1", "UltNumPedidoVta")).Returns("12345     ")

        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1"
        Dim listaEmpresas = New ObservableCollection(Of Empresas) From {
            empresa
        }
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(listaEmpresas)
        Dim envio = New EnviosAgencia With {
            .Numero = 123
        }
        A.CallTo(Function() servicio.CargarEnvio("1", 12345)).Returns(Nothing)
        Dim listaEnvios = New ObservableCollection(Of EnviosAgencia) From {
            envio
        }
        A.CallTo(Function() servicio.CargarListaEnviosPedido(A(Of String).Ignored, A(Of Integer).Ignored)).Returns(listaEnvios)

        Dim pedido = New PedidoAgenciaModel With {
            .Empresa = "1",
            .Número = 12345,
            .Nº_Cliente = "1",
            .Contacto = "0"
        }

        Dim cliente = New Clientes() With {
            .Empresa = "1",
            .Nº_Cliente = "1",
            .Contacto = "0",
            .Nombre = "Nombre cliente",
            .Dirección = "Dirección cliente",
            .Población = "Población cliente",
            .Provincia = "Provincia cliente",
            .CodPostal = "28001",
            .Teléfono = "911234567"
        }
        pedido.Clientes = ClienteAgencia(cliente)
        A.CallTo(Function() servicio.LeerPedidoParaAgenciaPorNumero(12345, False)).Returns(pedido)
        ' ActualizarPedidoSeleccionado relee el pedido por empresa+numero.
        A.CallTo(Function() servicio.LeerPedidoParaAgencia(A(Of String).Ignored, A(Of Nullable(Of Integer)).Ignored)).Returns(pedido)

        Dim agencia = A.Fake(Of AgenciasTransporte)
        agencia.Empresa = "1"
        agencia.Numero = 2
        agencia.Ruta = "XXX"
        agencia.Nombre = "ASM"
        A.CallTo(Function() servicio.CargarAgenciaPorRuta("1", "XXX")).Returns(agencia)
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).Returns(New ObservableCollection(Of AgenciasTransporte) From {agencia})
        A.CallTo(Function() servicio.CargarListaEnviosTramitadosPorFecha(A(Of String).Ignored, A(Of Date).Ignored)).Returns(New ObservableCollection(Of EnviosAgencia))
        ElUsuarioAceptaTodo()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.cmdCargarDatos.Execute(Nothing)
    End Sub


    '<TestMethod>
    'Public Sub AgenciaCorreosExpress_CalcularCodigoBarras_CalculaBien()
    '    viewModel = New AgenciasViewModel(servicio, configuracion, dialogService)
    '    viewModel.envioActual = New EnviosAgencia
    '    viewModel.envioActual.Servicio = 63
    '    viewModel.envioActual.AgenciasTransporte = New AgenciasTransporte
    '    viewModel.envioActual.AgenciasTransporte.PrefijoCodigoBarras = "2218"
    '    viewModel.envioActual.Numero = 626
    '    Dim correosExpress = New AgenciaCorreosExpress

    '    Dim codigoBarras = correosExpress.calcularCodigoBarras(viewModel)

    '    Assert.AreEqual("6322180000006262", codigoBarras)
    'End Sub

    ' Nesto#359: tests mínimos de AgenciaCanteras. La factory de AgenciasViewModel la invoca
    ' al seleccionar la agencia, así que como mínimo debe construirse sin crashear, devolver
    ' "OK" en la llamada al "web service" (sin integración real) y no admitir retorno/cobro
    ' (Canteras solo entrega; reembolso lo bloquea NestoAPI).

    <TestMethod>
    Public Sub AgenciaCanteras_Constructor_NoLanzaExcepcion()
        Dim canteras = New AgenciaCanteras()

        Assert.IsNotNull(canteras.ListaPaises)
        Assert.IsNotNull(canteras.ListaTiposRetorno)
        Assert.IsNotNull(canteras.ListaServicios)
        Assert.IsNotNull(canteras.ListaHorarios)
    End Sub

    <TestMethod>
    Public Async Function AgenciaCanteras_LlamadaWebService_ConPedido_DelegaEnElServicioYPropagaExito() As Task
        Dim canteras = New AgenciaCanteras()
        Dim envio = New EnviosAgencia With {
            .Empresa = "1",
            .Pedido = 12345,
            .Nombre = "Cliente Tinerfeño S.L."
        }
        A.CallTo(Function() servicio.EnviarCorreoConFacturaDelPedido(
            A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored,
            A(Of String).Ignored, A(Of String).Ignored)) _
            .Returns(Task.FromResult(Of (Exito As Boolean, Mensaje As String))((True, "Correo enviado correctamente a recogidas.mad@canteras.com.")))

        Dim respuesta = Await canteras.LlamadaWebService(envio, servicio)

        Assert.IsTrue(respuesta.Exito)
        Assert.AreEqual("Canteras", respuesta.Agencia)
        Assert.IsTrue(respuesta.TextoRespuestaError.Contains("recogidas.mad@canteras.com"))
        A.CallTo(Function() servicio.EnviarCorreoConFacturaDelPedido(
            "1", 12345, AgenciaCanteras.CORREO_CANTERAS,
            A(Of String).That.Matches(Function(s) s.Contains("Pedido 12345") AndAlso s.Contains("Cliente Tinerfeño")),
            A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod>
    Public Async Function AgenciaCanteras_LlamadaWebService_ServicioDevuelveError_PropagaExitoFalso() As Task
        Dim canteras = New AgenciaCanteras()
        Dim envio = New EnviosAgencia With {.Empresa = "1", .Pedido = 99, .Nombre = "X"}
        A.CallTo(Function() servicio.EnviarCorreoConFacturaDelPedido(
            A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored,
            A(Of String).Ignored, A(Of String).Ignored)) _
            .Returns(Task.FromResult(Of (Exito As Boolean, Mensaje As String))((False, "El pedido 99 no tiene factura asociada todavía.")))

        Dim respuesta = Await canteras.LlamadaWebService(envio, servicio)

        Assert.IsFalse(respuesta.Exito,
            "Si el servicio reporta error (típicamente: pedido sin facturar), AgenciaCanteras debe propagarlo para que AgenciasViewModel lo muestre al usuario.")
        Assert.IsTrue(respuesta.TextoRespuestaError.Contains("no tiene factura"))
    End Function

    <TestMethod>
    Public Async Function AgenciaCanteras_LlamadaWebService_SinPedido_NoLlamaAlServicio() As Task
        Dim canteras = New AgenciaCanteras()
        Dim envio = New EnviosAgencia With {.Empresa = "1", .Pedido = Nothing}

        Dim respuesta = Await canteras.LlamadaWebService(envio, servicio)

        Assert.IsFalse(respuesta.Exito)
        Assert.IsTrue(respuesta.TextoRespuestaError.Contains("pedido"),
            "Sin pedido no podemos buscar factura ni mandar correo; debe abortar con mensaje claro.")
        A.CallTo(Function() servicio.EnviarCorreoConFacturaDelPedido(
            A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored,
            A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod>
    Public Sub AgenciaCanteras_ComponerCuerpoCorreo_IncluyeDatosClaveDelEnvio()
        Dim envio = New EnviosAgencia With {
            .Cliente = "41221",
            .Contacto = "0",
            .Nombre = "ALVAREZ MORALES MARIA JOSE",
            .Direccion = "C/ SAN CRISTOBAL VEREDA ROMERO, 169 CASA",
            .CodPostal = "38359",
            .Poblacion = "RAVELO",
            .Provincia = "SANTA CRUZ DE TENERIFE",
            .Telefono = "651018584",
            .Bultos = CByte(1),
            .Peso = 6D
        }

        Dim cuerpo = AgenciaCanteras.ComponerCuerpoCorreo(envio)

        Assert.IsTrue(cuerpo.Contains("ALVAREZ MORALES"), "Debe incluir el nombre del destinatario.")
        Assert.IsTrue(cuerpo.Contains("38359"), "Debe incluir el CP para que Canteras vea el destino.")
        Assert.IsTrue(cuerpo.Contains("RAVELO"), "Debe incluir la población.")
        Assert.IsTrue(cuerpo.Contains("SANTA CRUZ"), "Debe incluir la provincia.")
        Assert.IsTrue(cuerpo.Contains("651018584"), "Debe incluir el teléfono de contacto.")
        Assert.IsTrue(cuerpo.Contains("41221/0"), "Debe incluir cliente/contacto como identificador.")
        Assert.IsTrue(cuerpo.Contains("Adjuntamos factura"), "Debe mencionar la factura adjunta.")
        Assert.IsTrue(cuerpo.Contains("6 kgs"), "Debe incluir el peso del envío.")
    End Sub

    <TestMethod>
    Public Sub AgenciaCanteras_ComponerCuerpoCorreo_VariosBultos_LoIndicaEnPlural()
        Dim envio = New EnviosAgencia With {.Bultos = CByte(3), .Peso = 18.5D}

        Dim cuerpo = AgenciaCanteras.ComponerCuerpoCorreo(envio)

        Assert.IsTrue(cuerpo.Contains("3 bultos"), "Con varios bultos debe indicarlo (no 'un bulto').")
    End Sub

    <TestMethod>
    Public Sub AgenciaCanteras_NoAdmiteRetorno()
        Dim canteras = New AgenciaCanteras()

        Assert.AreEqual(CByte(0), canteras.retornoObligatorio,
            "Canteras nunca pide retorno (operativa manual).")
        Assert.AreEqual(CByte(0), canteras.retornoSinRetorno)
    End Sub

    <TestMethod>
    Public Sub AgenciaCanteras_PaisDefecto_EsEspanna()
        Dim canteras = New AgenciaCanteras()

        Assert.AreEqual(34, canteras.paisDefecto, "Canarias es territorio español; país por defecto = 34.")
    End Sub

    ' Regresión publicación 1.10.5.1: al seleccionar Canteras desde la pestaña EN_CURSO
    ' (o PEDIDOS / ETIQUETAS) el setter de agenciaSeleccionada ejecuta
    ' listaServicios.Single(s => s.ServicioId = ServicioDefecto). Canteras inicializaba
    ' ListaServicios vacía → InvalidOperationException ("Sequence contains no elements")
    ' → el Catch genérico mostraba el engañoso "No se encuentra la implementación de la
    ' agencia Canteras" vía dialogService.ShowError, aunque la factory SÍ la registra.
    ' El fix correcto es que AgenciaCanteras exponga al menos un ITarifaAgencia con
    ' ServicioId = ServicioDefecto para que el .Single tenga una correspondencia.

    <TestMethod>
    Public Sub AgenciaCanteras_SeleccionadaEnPestannaEnCurso_NoMuestraErrorDeImplementacionInexistente()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.PestannaNombre = Pestannas.EN_CURSO

        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras", .Numero = 11, .Empresa = "1"}

        ' Si la asignación de Canteras lanza por dentro, el catch del setter muestra un error.
        A.CallTo(Sub() dialogService.ShowError(A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    ' Nesto#359: flag PermiteEditarCodigoBarras. Canteras lo declara True para que el
    ' usuario pueda pegar el nº de envío que llega por correo. El resto de agencias
    ' debe heredar el default False (calculan el código automáticamente y pisarlo
    ' rompería el seguimiento). Comprobamos al menos una para detectar despistes.

    <TestMethod>
    Public Sub AgenciaCanteras_PermiteEditarCodigoBarras_DevuelveTrue()
        Dim canteras = New AgenciaCanteras()

        Assert.IsTrue(canteras.PermiteEditarCodigoBarras,
            "Canteras debe permitir edición manual del nº de envío (llega por correo después de tramitar).")
    End Sub

    ' Nesto#359: cmdPegarCodigoBarras. Solo habilitado si la agencia lo permite Y el
    ' CodigoBarras está vacío (para no sobreescribir tramitados/asignados). Ejecutarlo
    ' debe asignar el texto introducido y llamar a _servicio.Modificar.

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_SinEnvioActual_CanExecuteFalse()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras"}
        viewModel.envioActual = Nothing

        Assert.IsFalse(viewModel.cmdPegarCodigoBarras.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_AgenciaNoPermite_CanExecuteFalse()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "ASM"}
        viewModel.envioActual = New EnviosAgencia With {.CodigoBarras = Nothing}

        Assert.IsFalse(viewModel.cmdPegarCodigoBarras.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_CodigoBarrasYaAsignado_CanExecuteFalse()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras"}
        viewModel.envioActual = New EnviosAgencia With {.CodigoBarras = "ENV-ABC-001"}

        Assert.IsFalse(viewModel.cmdPegarCodigoBarras.CanExecute(Nothing),
            "Si CodigoBarras ya está asignado no se debe permitir editar para no perder el original.")
    End Sub

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_CanterasYCodigoVacio_CanExecuteTrue()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras"}
        viewModel.envioActual = New EnviosAgencia With {.CodigoBarras = Nothing}

        Assert.IsTrue(viewModel.cmdPegarCodigoBarras.CanExecute(Nothing))
    End Sub

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_DialogCancelado_NoLlamaAModificar()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras"}
        viewModel.envioActual = New EnviosAgencia With {.CodigoBarras = Nothing}
        ' El usuario cancela: GetText devuelve Nothing → Return temprano.
        A.CallTo(Function() dialogService.GetText(A(Of String).Ignored, A(Of String).Ignored)).Returns(Nothing)

        viewModel.cmdPegarCodigoBarras.Execute(Nothing)

        Assert.IsTrue(String.IsNullOrEmpty(viewModel.envioActual.CodigoBarras))
        A.CallTo(Sub() servicio.Modificar(A(Of EnviosAgencia).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod>
    Public Sub cmdPegarCodigoBarras_DialogConTexto_AsignaCodigoYLlamaAModificar()
        A.CallTo(Function() dialogService.GetText(A(Of String).Ignored, A(Of String).Ignored)).Returns("ENVIO-12345")

        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.agenciaSeleccionada = New AgenciasTransporte With {.Nombre = "Canteras"}
        Dim envio = New EnviosAgencia With {.CodigoBarras = Nothing, .Pedido = "12345"}
        viewModel.envioActual = envio

        viewModel.cmdPegarCodigoBarras.Execute(Nothing)

        Assert.AreEqual("ENVIO-12345", envio.CodigoBarras)
        A.CallTo(Sub() servicio.Modificar(envio)).MustHaveHappenedOnceExactly()
    End Sub

    ' Nesto#467: la tabla AgenciasTransporte tiene agencias que ya no tienen clase en el factory
    ' -Sending (retirada en Nesto#443), OnTime y Glovo (comentadas) y CTT (sin integrar)- y salian
    ' igualmente en el desplegable. Al elegir una, el setter reventaba con KeyNotFoundException y
    ' se llevaba la ventana (07/09/26, Enrique con Sending).

    Private Shared Function Agencia(numero As Integer, nombre As String, Optional esSombra As Boolean = False) As AgenciasTransporte
        Dim resultado = A.Fake(Of AgenciasTransporte)
        resultado.Empresa = "1  "
        resultado.Numero = numero
        resultado.Nombre = nombre
        resultado.EsSombra = esSombra
        Return resultado
    End Function

    Private Function ViewModelConAgencias(ParamArray agencias As AgenciasTransporte()) As AgenciasViewModel
        A.CallTo(Function() configuracion.leerParametro("1", "EmpresaPorDefecto")).Returns("1  ")
        Dim empresa = A.Fake(Of Empresas)
        empresa.Número = "1  "
        A.CallTo(Function() servicio.CargarListaEmpresas()).Returns(New ObservableCollection(Of Empresas) From {empresa})
        A.CallTo(Function() servicio.CargarListaAgencias(A(Of String).Ignored)).
            Returns(New ObservableCollection(Of AgenciasTransporte)(agencias))
        Return New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
    End Function

    <TestMethod()>
    Public Sub AgenciaViewModel_LasAgenciasSinClase_NoSeOfrecenEnElDesplegable()
        Dim viewModel = ViewModelConAgencias(Agencia(1, "ASM"), Agencia(10, "Sending"), Agencia(4, "OnTime"))

        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        Assert.AreEqual(1, viewModel.listaAgencias.Count,
            "Sending y OnTime no tienen clase que sepa calcular plaza, codigo de barras ni etiqueta")
        Assert.AreEqual("ASM", viewModel.listaAgencias.Single().Nombre)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_LasAgenciasSombra_NoSeOfrecenAunqueTenganClase()
        ' NestoAPI#493: CTT tiene clase (AgenciaCTT) pero es sombra hasta su fecha de arranque; ese
        ' dia se le quita la sombra en la tabla y aparece sin publicar Nesto.
        Dim viewModel = ViewModelConAgencias(Agencia(1, "ASM"), Agencia(13, "CTT", esSombra:=True))

        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        Assert.AreEqual(1, viewModel.listaAgencias.Count)
        Assert.AreEqual("ASM", viewModel.listaAgencias.Single().Nombre)

        Dim activada = ViewModelConAgencias(Agencia(1, "ASM"), Agencia(13, "CTT", esSombra:=False))
        activada.PestannaNombre = Pestannas.PEDIDOS
        activada.cmdCargarDatos.Execute(Nothing)
        Assert.AreEqual(2, activada.listaAgencias.Count, "Sin sombra, CTT se ofrece: tiene clase en el factory")
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_SiNingunaAgenciaTieneClase_SeEnsenanTodasIgualmente()
        ' Red de seguridad: dejar la ventana SIN agencias es peor que ensenar una que no se pueda
        ' tramitar, porque sin ninguna seleccionada crear la etiqueta revienta con NullReference.
        Dim viewModel = ViewModelConAgencias(Agencia(10, "Sending"), Agencia(4, "OnTime"))

        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        Assert.AreEqual(2, viewModel.listaAgencias.Count)
    End Sub

    <TestMethod()>
    Public Sub AgenciaViewModel_AlSeleccionarUnaAgenciaSinClase_NoRevienta()
        ' Aunque el desplegable ya no las ofrezca, aqui siguen llegando las de los envios ANTIGUOS
        ' al abrirlos en Tramitados.
        Dim viewModel = ViewModelConAgencias(Agencia(1, "ASM"))
        viewModel.PestannaNombre = Pestannas.PEDIDOS
        viewModel.cmdCargarDatos.Execute(Nothing)

        viewModel.agenciaSeleccionada = Agencia(10, "Sending")

        Assert.AreEqual(10, viewModel.agenciaSeleccionada.Numero, "La agencia se selecciona igual")
        Assert.IsNull(viewModel.numClienteContabilizar, "Pero no hay con que tramitar ni contabilizar")
    End Sub

    ' ---- Nesto#495 (NestoAPI#505/#494): servicio y retorno de CTT ----

    Private Function ViewModelConCTTSeleccionada() As AgenciasViewModel
        Dim vm = ViewModelConAgencias(Agencia(13, "CTT"))
        vm.PestannaNombre = Pestannas.PEDIDOS
        vm.cmdCargarDatos.Execute(Nothing)
        vm.agenciaSeleccionada = vm.listaAgencias.Single(Function(a) a.Numero = 13)
        Return vm
    End Function

    <TestMethod()>
    Public Sub CTT_AlSeleccionarla_ElServicioEsEl48h_YNoSePideServicioAlCalcularElCoste()
        Dim vm = ViewModelConCTTSeleccionada()

        Assert.AreEqual(CByte(48), vm.servicioActual.ServicioId)
        Assert.IsNull(vm.ServicioForzadoParaCoste(), "Sin forzar, el servidor da el coste del más barato (48 h)")
    End Sub

    <TestMethod()>
    Public Sub CTT_ConEl24hForzado_ElCosteSePideDeEseServicio()
        Dim vm = ViewModelConCTTSeleccionada()

        vm.servicioActual = vm.listaServicios.Single(Function(s) s.ServicioId = 24)

        Assert.AreEqual(CType(24, Byte?), vm.ServicioForzadoParaCoste())
    End Sub

    <TestMethod()>
    Public Sub CTT_EtiquetaPendiente_SeEnsenanSuServicioYSuRetorno()
        Dim vm = ViewModelConCTTSeleccionada()
        Dim pendiente As New EnviosAgencia With {.Agencia = 13, .Servicio = 24, .Retorno = 2}

        vm.CargarServicioYRetornoDelPendiente(pendiente)

        Assert.AreEqual(CByte(24), vm.servicioActual.ServicioId)
        Assert.AreEqual(CByte(2), vm.retornoActual.id)
    End Sub

    <TestMethod()>
    Public Sub CTT_EtiquetaPendiente_ConUnServicioQueNoEsDeCTT_SeQuedaElDefecto()
        ' Una pendiente creada con el servicio de otra agencia (p. ej. 96 de GLS) no rompe la pantalla.
        Dim vm = ViewModelConCTTSeleccionada()

        vm.CargarServicioYRetornoDelPendiente(New EnviosAgencia With {.Agencia = 13, .Servicio = 96, .Retorno = 9})

        Assert.AreEqual(CByte(48), vm.servicioActual.ServicioId)
        Assert.AreEqual(CByte(0), vm.retornoActual.id)
    End Sub

    <TestMethod()>
    Public Sub CTT_AlImprimirUnaPendiente_SeGuardanElServicioYElRetornoElegidos()
        ' Antes la rama pendiente de InsertarRegistro no tocaba el servicio: el 24 h forzado no llegaba a CTT.
        Dim vm = ViewModelConCTTSeleccionada()
        vm.servicioActual = vm.listaServicios.Single(Function(s) s.ServicioId = 24)
        vm.retornoActual = vm.listaTiposRetorno.Single(Function(r) r.id = 1)
        Dim pendiente As New EnviosAgencia With {.Agencia = 13, .Servicio = 48, .Retorno = 0}

        vm.AplicarServicioYRetornoAlPendiente(pendiente, New AgenciaCTT(), 13)

        Assert.AreEqual(CByte(24), pendiente.Servicio)
        Assert.AreEqual(CByte(1), pendiente.Retorno)
    End Sub

    ' 05/10/26 (Alfredo): «La agencia 1 no tiene gestión remota en el servidor». «Insertar e imprimir» de una
    ' etiqueta PENDIENTE de ASM (agencia 1, las crean la tienda online y Amazon) con CTT elegida en la ventana:
    ' la inserción usaba la agencia del envío (Nesto#412) pero la impresión la de la ventana, y mandaba a la API
    ' a tramitar como CTT un envío de ASM (envío 249431, pedido 927695).
    <TestMethod()>
    Public Sub AlImprimirUnEnvioDeASM_ConCTTEnLaVentana_NoSeTramitaComoCTT()
        Dim asm = Agencia(1, "ASM")
        Dim vm = ViewModelConAgencias(asm, Agencia(13, "CTT"))
        A.CallTo(Function() servicio.CargarAgencia(1)).Returns(asm)
        vm.PestannaNombre = Pestannas.PEDIDOS
        vm.cmdCargarDatos.Execute(Nothing)
        vm.envioActual = New EnviosAgencia With {.Numero = 249431, .Agencia = 1, .Empresa = "1  ", .Pedido = 927695,
            .Estado = 0, .CodigoBarras = "61197140249431", .Direccion = "C/ Mayor, 1", .CodPostal = "28001"}
        ' El comparador (asíncrono) vuelve a proponer CTT después de cargar el envío (Nesto#412)
        vm.agenciaSeleccionada = vm.listaAgencias.Single(Function(a) a.Numero = 13)

        vm.cmdImprimirEtiquetaPedido.Execute(Nothing)

        A.CallTo(Function() servicio.TramitarEnvioRemoto(A(Of Integer).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub LaAgenciaEfectivaDeUnEnvio_EsLaDelEnvio_AunqueEnLaVentanaHayaOtra()
        Dim vm = ViewModelConAgencias(Agencia(1, "ASM"), Agencia(13, "CTT"))
        vm.PestannaNombre = Pestannas.PEDIDOS
        vm.cmdCargarDatos.Execute(Nothing)
        vm.agenciaSeleccionada = vm.listaAgencias.Single(Function(a) a.Numero = 13)

        Dim efectiva = vm.AgenciaEfectivaDelEnvio(New EnviosAgencia With {.Agencia = 1})
        Dim sinAgencia = vm.AgenciaEfectivaDelEnvio(New EnviosAgencia With {.Agencia = 0})

        Assert.AreEqual(1, efectiva.Transporte.Numero)
        Assert.IsInstanceOfType(efectiva.Agencia, GetType(AgenciaASM))
        Assert.AreEqual(13, sinAgencia.Transporte.Numero, "Sin agencia en el envío, la de la ventana")
    End Sub

    <TestMethod()>
    Public Sub AlImprimirUnaPendienteDeOtraAgencia_NoSeTocanServicioNiRetorno()
        ' Nesto#412: la agencia de la inserción puede no ser la de la pantalla; las listas son de la pantalla.
        Dim vm = ViewModelConCTTSeleccionada()
        vm.servicioActual = vm.listaServicios.Single(Function(s) s.ServicioId = 24)
        Dim pendiente As New EnviosAgencia With {.Agencia = 12, .Servicio = 0, .Retorno = 0}

        vm.AplicarServicioYRetornoAlPendiente(pendiente, New AgenciaInnovatrans(), 12)
        vm.AplicarServicioYRetornoAlPendiente(pendiente, New AgenciaASM(), 13)

        Assert.AreEqual(CByte(0), pendiente.Servicio)
    End Sub

    ' NestoAPI#569 (Carlos 05/10/26): el reembolso de la etiqueta NO descuenta solo los prepagos del pedido;
    ' se avisa a quien la hace y decide él (igual no quiere descontarlo).

    <TestMethod()>
    Public Sub ReembolsoDescontandoPrepagos_RestaSinBajarDeCero()
        Assert.AreEqual(150D, AgenciasViewModel.ReembolsoDescontandoPrepagos(200D, 50D))
        Assert.AreEqual(0D, AgenciasViewModel.ReembolsoDescontandoPrepagos(200D, 250D))
        Assert.AreEqual(200D, AgenciasViewModel.ReembolsoDescontandoPrepagos(200D, 0D))
    End Sub

    <TestMethod()>
    Public Sub AlElegirUnPedidoConPrepago_SeAvisaYElReembolsoNoCambia()
        Dim pedido = PedidoParaPrepagos()
        A.CallTo(Function() servicio.ImporteReembolso("1", 12345)).Returns(Task.FromResult(200D))
        A.CallTo(Function() servicio.ImportePrepagosPendientes("1", 12345)).Returns(Task.FromResult(50D))
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)

        viewModel.pedidoSeleccionado = pedido

        Assert.AreEqual(200D, viewModel.reembolso, "No se descuenta solo")
        Assert.AreEqual(50D, viewModel.prepagosPendientes)
        Assert.IsTrue(viewModel.HayAvisoPrepagos)
        StringAssert.Contains(viewModel.AvisoPrepagos, (50D).ToString("C"))
    End Sub

    <TestMethod()>
    Public Sub SinReembolso_NoHayAvisoDePrepagos()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.reembolso = 0D
        viewModel.prepagosPendientes = 50D

        Assert.IsFalse(viewModel.HayAvisoPrepagos)
    End Sub

    <TestMethod()>
    Public Sub DescontarPrepagos_DejaElReembolsoEnLaDiferenciaYQuitaElAviso()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.reembolso = 200D
        viewModel.prepagosPendientes = 50D

        viewModel.DescontarPrepagosCommand.Execute(Nothing)

        Assert.AreEqual(150D, viewModel.reembolso)
        Assert.IsFalse(viewModel.HayAvisoPrepagos)
    End Sub

    <TestMethod()>
    Public Sub AlInsertarConPrepagoSinDecidir_PreguntaYSiDiceQueSi_Descuenta()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.reembolso = 200D
        viewModel.prepagosPendientes = 50D
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(True)

        viewModel.DecidirPrepagosAntesDeInsertar()
        viewModel.DecidirPrepagosAntesDeInsertar()

        Assert.AreEqual(150D, viewModel.reembolso)
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub AlInsertarConPrepagoSinDecidir_SiDiceQueNo_ElReembolsoSeQueda()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.reembolso = 200D
        viewModel.prepagosPendientes = 50D
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        viewModel.DecidirPrepagosAntesDeInsertar()

        Assert.AreEqual(200D, viewModel.reembolso)
        Assert.IsFalse(viewModel.HayAvisoPrepagos, "Ya ha decidido: no se le vuelve a preguntar ni a avisar")
    End Sub

    <TestMethod()>
    Public Sub AlInsertarSinPrepagos_NoPregunta()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.reembolso = 200D
        viewModel.prepagosPendientes = 0D

        viewModel.DecidirPrepagosAntesDeInsertar()

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub SiNoSePuedenLeerLosPrepagos_NoHayAvisoYNoRevienta()
        Dim pedido = PedidoParaPrepagos()
        A.CallTo(Function() servicio.ImporteReembolso("1", 12345)).Returns(Task.FromResult(200D))
        A.CallTo(Function() servicio.ImportePrepagosPendientes("1", 12345)).Throws(New Exception("sin red"))
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)

        viewModel.pedidoSeleccionado = pedido

        Assert.AreEqual(200D, viewModel.reembolso)
        Assert.IsFalse(viewModel.HayAvisoPrepagos)
    End Sub

    ' NestoAPI#679 (pedido 928521): salió contra reembolso con enlaces de pago sin pagar.

    <TestMethod()>
    Public Async Function EnlacePagoPendiente_ConReembolso_PreguntaConElTextoDelServidor() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        Const TEXTO As String = "Este pedido tiene un enlace de pago pendiente de 252,94 € (enviado el 16/10/2026): ¿seguro que sale contra reembolso?"
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Returns(Task.FromResult(New AvisoEnvioDesdePedidoDto With {.Codigo = "EnlacePagoPendiente", .Tipo = "Confirmar", .Texto = TEXTO}))
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        Dim seguir As Boolean = Await viewModel.ConfirmarEnlacesPagoPendientesAsync()

        Assert.IsFalse(seguir, "el usuario dice que no")
        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Enlace de pago pendiente", A(Of String).That.Contains(TEXTO))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function EnlacePagoPendiente_SinReembolso_NiSeConsulta() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 0D

        Assert.IsTrue(Await viewModel.ConfirmarEnlacesPagoPendientesAsync())
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle(A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function EnlacePagoPendiente_SinAvisoOSiFallaLaConsulta_SigueSinPreguntar() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Returns(Task.FromResult(Of AvisoEnvioDesdePedidoDto)(Nothing))
        Assert.IsTrue(Await viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Throws(New Exception("sin red"))
        Assert.IsTrue(Await viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    ' Nesto#568 (NestoAPI#734): con la acción «ConsultarAdministracion», «Retener y consultar a Administración» en vez del sí/no.

    Private Const TEXTO_ENLACE As String = "Este pedido tiene un enlace de pago pendiente de 252,94 €: ¿seguro que sale contra reembolso?"

    Private Shared Function AvisoConsultar() As AvisoEnvioDesdePedidoDto
        Return New AvisoEnvioDesdePedidoDto With {.Codigo = "EnlacePagoPendiente", .Tipo = "Confirmar", .Texto = TEXTO_ENLACE, .Accion = "ConsultarAdministracion"}
    End Function

    ''' <summary>El diálogo de confirmación con botones a medida contesta <paramref name="pulsaConsultar"/>.</summary>
    Private Sub DialogoConBotonesContesta(pulsaConsultar As Boolean)
        A.CallTo(Sub() dialogService.ShowDialog("ConfirmationDialog", A(Of ParametrosDialogo).Ignored, A(Of Action(Of ResultadoDialogo)).Ignored)).
            Invokes(Sub(nombre As String, parametros As ParametrosDialogo, callback As Action(Of ResultadoDialogo))
                        callback(New ResultadoDialogo(If(pulsaConsultar, ResultadoBoton.OK, ResultadoBoton.Cancel)))
                    End Sub)
    End Sub

    <TestMethod()>
    Public Async Function ConsultaReembolso_RetenerYConsultar_LlamaALaApiAvisaYNoSigue() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Returns(Task.FromResult(AvisoConsultar()))
        A.CallTo(Function() servicio.ConsultarReembolsoAdministracion("1", 12345, Nothing)).
            Returns(Task.FromResult(New RespuestaConsultaReembolsoModel With {.Avisos = New List(Of String) From {"No se ha podido avisar a Administración."}}))
        DialogoConBotonesContesta(True)

        Await Assert.ThrowsExceptionAsync(Of EnvioNoTramitadoException)(Function() viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Sub() dialogService.ShowDialog("ConfirmationDialog", A(Of ParametrosDialogo).That.Matches(
            Function(p) p.GetValue(Of String)("textoSi") = "Retener y consultar a Administración" AndAlso p.GetValue(Of String)("message").Contains(TEXTO_ENLACE)),
            A(Of Action(Of ResultadoDialogo)).Ignored)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.ConsultarReembolsoAdministracion("1", 12345, Nothing)).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification("Enlace de pago pendiente", A(Of String).That.Contains("queda retenido"))).MustHaveHappenedOnceExactly()
        A.CallTo(Sub() dialogService.ShowNotification("Enlace de pago pendiente", A(Of String).That.Contains("No se ha podido avisar"))).MustHaveHappenedOnceExactly()
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function ConsultaReembolso_NoTramitarAhora_NiConsultaNiSigue() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Returns(Task.FromResult(AvisoConsultar()))
        DialogoConBotonesContesta(False)

        Await Assert.ThrowsExceptionAsync(Of EnvioNoTramitadoException)(Function() viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Function() servicio.ConsultarReembolsoAdministracion(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function ConsultaReembolso_SiLaApiNoDeja_EnsenaSuMensaje() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).Returns(Task.FromResult(AvisoConsultar()))
        A.CallTo(Function() servicio.ConsultarReembolsoAdministracion("1", 12345, Nothing)).
            Throws(New Exception("No se ha podido consultar a Administración: Solo Almacén, Tiendas o Dirección pueden consultar a Administración si un pedido sale con reembolso."))
        DialogoConBotonesContesta(True)

        Await Assert.ThrowsExceptionAsync(Of EnvioNoTramitadoException)(Function() viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Sub() dialogService.ShowError(A(Of String).That.Contains("Solo Almacén, Tiendas o Dirección"))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function ConsultaReembolso_ConsultaAbierta_LoDiceYNoSigue() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 258.56D
        Const TEXTO As String = "El pedido está retenido: Alfredo consultó a Administración el 29/10/2026 si sale con o sin reembolso. Espere a que contesten."
        A.CallTo(Function() servicio.AvisoEnlacePagoPendienteDetalle("1", 12345)).
            Returns(Task.FromResult(New AvisoEnvioDesdePedidoDto With {.Codigo = "ConsultaReembolsoAbierta", .Tipo = "Bloqueante", .Texto = TEXTO}))

        Await Assert.ThrowsExceptionAsync(Of EnvioNoTramitadoException)(Function() viewModel.ConfirmarEnlacesPagoPendientesAsync())

        A.CallTo(Sub() dialogService.ShowNotification("Enlace de pago pendiente", TEXTO)).MustHaveHappenedOnceExactly()
        A.CallTo(Function() servicio.ConsultarReembolsoAdministracion(A(Of String).Ignored, A(Of Integer).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Sub ConsultaReembolso_LaPropuestaPrefiereLaConsultaAbiertaAlEnlace()
        Dim cuerpo As String = "{""AvisosDetalle"":[{""Codigo"":""EnlacePagoPendiente"",""Texto"":""enlace"",""Tipo"":""Confirmar"",""Accion"":""ConsultarAdministracion""}," &
            "{""Codigo"":""ConsultaReembolsoAbierta"",""Texto"":""retenido"",""Tipo"":""Bloqueante"",""Accion"":null}]}"
        Assert.AreEqual("ConsultaReembolsoAbierta", AgenciaService.AvisoEnlacePagoDeLaPropuesta(cuerpo).Codigo)

        Dim soloEnlace As String = "{""AvisosDetalle"":[{""Codigo"":""EnlacePagoPendiente"",""Texto"":""enlace"",""Tipo"":""Confirmar"",""Accion"":""ConsultarAdministracion""}]}"
        Dim aviso = AgenciaService.AvisoEnlacePagoDeLaPropuesta(soloEnlace)
        Assert.AreEqual("ConsultarAdministracion", aviso.Accion)
        Assert.IsTrue(AgenciasViewModel.EsAvisoConsultaReembolso(aviso))
        Assert.IsNull(AgenciaService.AvisoEnlacePagoDeLaPropuesta("{""AvisosDetalle"":[]}"))
    End Sub

    ' NestoAPI#686 (pedido 928220): el primer envío de un contado con «Mantener junto» salió con reembolso 0 en silencio.

    <TestMethod()>
    Public Async Function ContadoMantenerJunto_SinReembolso_PreguntaConElTextoDelServidor() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 0D
        Const TEXTO As String = "Este pedido es al contado y lleva «Mantener junto»: este envío sale sin reembolso"
        A.CallTo(Function() servicio.AvisoContadoMantenerJunto("1", 12345)).Returns(Task.FromResult(TEXTO))
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        Dim seguir As Boolean = Await viewModel.ConfirmarContadoMantenerJuntoAsync()

        Assert.IsFalse(seguir, "el usuario dice que no")
        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Contado con «Mantener junto»", A(Of String).That.Contains(TEXTO))).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function ContadoMantenerJunto_ConReembolso_NiSeConsulta() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 325.79D

        Assert.IsTrue(Await viewModel.ConfirmarContadoMantenerJuntoAsync())
        A.CallTo(Function() servicio.AvisoContadoMantenerJunto(A(Of String).Ignored, A(Of Integer).Ignored)).MustNotHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function ContadoMantenerJunto_SinAvisoOSiFallaLaConsulta_SigueSinPreguntar() As Task
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        viewModel.pedidoSeleccionado = PedidoParaPrepagos()
        viewModel.reembolso = 0D
        A.CallTo(Function() servicio.AvisoContadoMantenerJunto("1", 12345)).Returns(Task.FromResult(Of String)(Nothing))
        Assert.IsTrue(Await viewModel.ConfirmarContadoMantenerJuntoAsync())

        A.CallTo(Function() servicio.AvisoContadoMantenerJunto("1", 12345)).Throws(New Exception("sin red"))
        Assert.IsTrue(Await viewModel.ConfirmarContadoMantenerJuntoAsync())

        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
    End Function

    Private Function PedidoParaPrepagos() As PedidoAgenciaModel
        Dim cliente = New Clientes() With {.Empresa = "1", .Nº_Cliente = "1", .Contacto = "0", .Nombre = "CLIENTE", .Dirección = "C/ Uno, 1",
            .Población = "Algete", .Provincia = "Madrid", .CodPostal = "28110", .Teléfono = "911234567"}
        Dim pedido = New PedidoAgenciaModel With {.Empresa = "1", .Número = 12345, .Nº_Cliente = "1", .Contacto = "0", .Clientes = ClienteAgencia(cliente)}
        A.CallTo(Function() servicio.LeerPedidoParaAgencia("1", 12345)).Returns(pedido)
        A.CallTo(Function() servicioPedidos.DebeImprimirDocumento(A(Of String).Ignored)).Returns(Task.FromResult(False))
        A.CallTo(Function() servicio.CargarListaEnviosPedido("1", 12345)).Returns(New ObservableCollection(Of EnviosAgencia))
        Return pedido
    End Function

    ' Nesto#586 / NestoAPI#765: una nota de entrega sale con reembolso 0; antes de montar el envío se pregunta si hay que cobrar algo.

    <TestMethod()>
    Public Sub ReembolsoNotaEntrega_SinReembolso_PreguntaYSiHayQueCobrarNoSigue()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim nota As PedidoAgenciaModel = PedidoParaPrepagos()
        nota.NotaEntrega = True
        viewModel.pedidoSeleccionado = nota
        viewModel.reembolso = 0D
        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Nota de entrega", AgenciasViewModel.PREGUNTA_REEMBOLSO_NOTA)).Returns(True)

        Assert.IsFalse(viewModel.ConfirmarReembolsoNotaEntrega(), "Hay que cobrar: se para para poner el reembolso")
        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Nota de entrega", "Nota de entrega: reembolso 0. ¿Hay que cobrar algo?")).MustHaveHappenedOnceExactly()
    End Sub

    <TestMethod()>
    Public Sub ReembolsoNotaEntrega_NoHayQueCobrar_Sigue()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim nota As PedidoAgenciaModel = PedidoParaPrepagos()
        nota.NotaEntrega = True
        viewModel.pedidoSeleccionado = nota
        viewModel.reembolso = 0D
        A.CallTo(Function() dialogService.ShowConfirmationAnswer(A(Of String).Ignored, A(Of String).Ignored)).Returns(False)

        Assert.IsTrue(viewModel.ConfirmarReembolsoNotaEntrega())
    End Sub

    <TestMethod()>
    Public Sub ReembolsoNotaEntrega_ConReembolsoOPedidoNormal_NiPregunta()
        viewModel = New AgenciasViewModel(servicio, configuracion, dialogService, servicioPedidos, servicioAutenticacion)
        Dim nota As PedidoAgenciaModel = PedidoParaPrepagos()
        nota.NotaEntrega = True
        viewModel.pedidoSeleccionado = nota
        viewModel.reembolso = 30D
        Assert.IsTrue(viewModel.ConfirmarReembolsoNotaEntrega(), "Ya lleva reembolso")

        Dim pedido As PedidoAgenciaModel = PedidoParaPrepagos()
        viewModel.pedidoSeleccionado = pedido
        viewModel.reembolso = 0D
        Assert.IsTrue(viewModel.ConfirmarReembolsoNotaEntrega(), "Un pedido normal no es asunto de este aviso")

        A.CallTo(Function() dialogService.ShowConfirmationAnswer("Nota de entrega", A(Of String).Ignored)).MustNotHaveHappened()
    End Sub

    <TestMethod()>
    Public Sub PedidoAgenciaModel_LeeNotaEntregaDeLaApi()
        Dim pedido = Newtonsoft.Json.JsonConvert.DeserializeObject(Of PedidoAgenciaModel)("{""numero"":1,""notaEntrega"":true}")
        Assert.IsTrue(pedido.NotaEntrega)
        Assert.IsFalse(Newtonsoft.Json.JsonConvert.DeserializeObject(Of PedidoAgenciaModel)("{""numero"":1}").NotaEntrega, "Una API sin el campo: sin aviso")
    End Sub

End Class

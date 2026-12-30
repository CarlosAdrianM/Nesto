Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports FakeItEasy
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Models.Alquileres
Imports Nesto.ViewModels

<TestClass()>
Public Class AlquileresViewModelTests

    Private _dialogService As IServicioDialogos
    Private _configuracion As IConfiguracion
    Private _servicio As IProductosAlquilerService

    <TestInitialize()>
    Public Sub Initialize()
        _dialogService = A.Fake(Of IServicioDialogos)()
        _configuracion = A.Fake(Of IConfiguracion)()
        _servicio = A.Fake(Of IProductosAlquilerService)()

        ' Por defecto el servicio devuelve lista vacía para que el constructor no explote.
        A.CallTo(Function() _servicio.LeerProductosAlquiler()) _
            .Returns(Task.FromResult(New List(Of ProductoAlquilerModel)))
    End Sub

    Private Function CrearViewModel() As AlquileresViewModel
        Return New AlquileresViewModel(_dialogService, _configuracion, _servicio)
    End Function

    <TestMethod()>
    Public Async Function CargarProductosAlquiler_PoblaLaColeccionDesdeElServicio() As Task
        ' Nesto#340 Fase 1C.1: la lista se lee del API, no de EF.
        Dim productos = New List(Of ProductoAlquilerModel) From {
            New ProductoAlquilerModel With {.Empresa = "1", .Numero = "26780", .Nombre = "Aparato X", .Stock = 10, .StockAlquileres = 3, .Diferencia = 7},
            New ProductoAlquilerModel With {.Empresa = "1", .Numero = "26781", .Nombre = "Aparato Y", .Stock = 5, .StockAlquileres = 5, .Diferencia = 0}
        }
        A.CallTo(Function() _servicio.LeerProductosAlquiler()).Returns(Task.FromResult(productos))

        Dim vm = CrearViewModel()
        ' seleccionarUltimo:=False evita disparar la query EF de CabAlquileres del setter ProductoSeleccionado.
        Await vm.CargarProductosAlquilerAsync(seleccionarUltimo:=False)

        Assert.AreEqual(2, vm.colProductosAlquilerLista.Count)
        Assert.AreEqual("26780", vm.colProductosAlquilerLista.First().Numero)
        Assert.AreEqual(7, vm.colProductosAlquilerLista.First().Diferencia)
        A.CallTo(Function() _servicio.LeerProductosAlquiler()).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CargarMovimientos_PoblaLaColeccionDesdeElServicio() As Task
        ' Nesto#340 Fase 1C.2: los movimientos se leen del API, no de EF.
        Dim movimientos = New List(Of MovimientoAlquilerModel) From {
            New MovimientoAlquilerModel With {.NumeroOrden = 1, .Producto = "26780", .Texto = "Alquiler enero", .Cantidad = 1, .Precio = 50D, .Total = 50D, .Estado = 4},
            New MovimientoAlquilerModel With {.NumeroOrden = 2, .Producto = "26780", .Texto = "Alquiler febrero", .Cantidad = 1, .Precio = 50D, .Total = 50D, .Estado = 1}
        }
        A.CallTo(Function() _servicio.LeerMovimientosAlquiler("1", 12345)).Returns(Task.FromResult(movimientos))

        Dim vm = CrearViewModel()
        Await vm.CargarMovimientosAsync("1", 12345)

        Assert.AreEqual(2, vm.colMovimientos.Count)
        Assert.AreEqual(2, vm.colMovimientos.Last().NumeroOrden)
        A.CallTo(Function() _servicio.LeerMovimientosAlquiler("1", 12345)).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CargarCompra_PoblaLaColeccionDesdeElServicio() As Task
        ' Nesto#340 Fase 1C.2: las compras se leen del API, no de EF.
        Dim compras = New List(Of CompraAlquilerModel) From {
            New CompraAlquilerModel With {.NumeroOrden = 1, .NumeroPedido = 555, .Proveedor = "PROV1", .Producto = "26780", .NumSerie = "ABC123", .Texto = "Compra aparato", .Cantidad = 1, .Precio = 300D, .Total = 363D, .Estado = 4},
            New CompraAlquilerModel With {.NumeroOrden = 2, .NumeroPedido = 556, .Proveedor = "PROV1", .Producto = "26780", .NumSerie = "ABC123", .Texto = "Reparación", .Cantidad = 1, .Precio = 50D, .Total = 60.5D, .Estado = 1}
        }
        A.CallTo(Function() _servicio.LeerComprasAlquiler("26780", "ABC123")).Returns(Task.FromResult(compras))

        Dim vm = CrearViewModel()
        Await vm.CargarCompraAsync("26780", "ABC123")

        Assert.AreEqual(2, vm.colCompra.Count)
        Assert.AreEqual(556, vm.colCompra.Last().NumeroPedido)
        A.CallTo(Function() _servicio.LeerComprasAlquiler("26780", "ABC123")).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function CargarInmovilizados_PoblaLaColeccionDesdeElServicio() As Task
        ' Nesto#340 Fase 1C.2: el extracto del inmovilizado se lee del API, no de EF.
        Dim inmovilizados = New List(Of ExtractoInmovilizadoModel) From {
            New ExtractoInmovilizadoModel With {.NumeroOrden = 1, .Concepto = "Compra aparato", .NumeroDocumento = "555", .Importe = 300D, .ImportePendiente = 0D, .Estado = 4},
            New ExtractoInmovilizadoModel With {.NumeroOrden = 2, .Concepto = "Amortización", .NumeroDocumento = "A001", .Importe = -25D, .ImportePendiente = 0D, .Estado = 1}
        }
        A.CallTo(Function() _servicio.LeerInmovilizadosAlquiler("1", "ALQ000123")).Returns(Task.FromResult(inmovilizados))

        Dim vm = CrearViewModel()
        Await vm.CargarInmovilizadosAsync("1", "ALQ000123")

        Assert.AreEqual(2, vm.colExtractoInmovilizado.Count)
        Assert.AreEqual(2, vm.colExtractoInmovilizado.Last().NumeroOrden)
        A.CallTo(Function() _servicio.LeerInmovilizadosAlquiler("1", "ALQ000123")).MustHaveHappened()
    End Function

    ' Nesto#340 Fase 1C.3: grid principal (cabeceras editables) ya sin EF.

    <TestMethod()>
    Public Async Function CargarCabeceras_PoblaElGridYNoMarcaCambios() As Task
        Dim cabeceras = New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780", .NumeroSerie = "ABC123"},
            New AlquilerModel With {.Empresa = "1", .Número = 101, .Producto = "26780", .NumeroSerie = "ABC124"}
        }
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")).Returns(Task.FromResult(cabeceras))

        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "26780")

        Assert.AreEqual(2, vm.AlquileresCollection.Count)
        Assert.AreEqual(100, vm.AlquileresCollection.First().Número)
        Assert.IsFalse(vm.cmdGuardar.CanExecute(Nothing), "Tras cargar no debe haber cambios pendientes")
    End Function

    <TestMethod()>
    Public Async Function Anadir_AgregaFilaConElProductoYMarcaCambios() As Task
        Dim cabeceras = New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780", .NumeroSerie = "ABC123"}
        }
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")).Returns(Task.FromResult(cabeceras))

        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "26780")
        vm.LineaSeleccionada = vm.AlquileresCollection.First()

        vm.cmdAñadir.Execute(Nothing)

        Assert.AreEqual(2, vm.AlquileresCollection.Count)
        Dim nueva = vm.AlquileresCollection.Last()
        Assert.AreEqual("26780", nueva.Producto)
        Assert.AreEqual(0, nueva.Número, "El alta es Número = 0 hasta que la BD lo asigna")
        Assert.IsTrue(vm.cmdGuardar.CanExecute(Nothing), "Añadir debe marcar cambios pendientes")
    End Function

    <TestMethod()>
    Public Async Function Guardar_EnviaLasCabecerasAlServicio() As Task
        Dim cabeceras = New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780", .NumeroSerie = "ABC123"}
        }
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")).Returns(Task.FromResult(cabeceras))
        A.CallTo(Function() _servicio.GuardarCabecerasAlquiler(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of AlquilerModel)).Ignored)) _
            .Returns(Task.FromResult(New List(Of AlquilerModel)))

        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "26780")
        vm.LineaSeleccionada = vm.AlquileresCollection.First()
        vm.cmdAñadir.Execute(Nothing)

        vm.cmdGuardar.Execute(Nothing)

        A.CallTo(Function() _servicio.GuardarCabecerasAlquiler("1", "26780", A(Of List(Of AlquilerModel)).Ignored)).MustHaveHappened()
    End Function

    <TestMethod()>
    Public Async Function IntercambiarNumeroSerie_IntercambiaEnMemoriaYPersiste() As Task
        Dim cabeceras = New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780", .NumeroSerie = "AAA"},
            New AlquilerModel With {.Empresa = "1", .Número = 101, .Producto = "26780", .NumeroSerie = "BBB"}
        }
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")).Returns(Task.FromResult(cabeceras))
        A.CallTo(Function() _servicio.GuardarCabecerasAlquiler(A(Of String).Ignored, A(Of String).Ignored, A(Of List(Of AlquilerModel)).Ignored)) _
            .Returns(Task.FromResult(cabeceras))

        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "26780")
        vm.LineaSeleccionada = vm.AlquileresCollection.Single(Function(a) a.Número = 100)
        vm.numeroSerieIntercambiar = "BBB"

        vm.cmdIntercambiarNumeroSerie.Execute(Nothing)

        Assert.AreEqual("BBB", vm.AlquileresCollection.Single(Function(a) a.Número = 100).NumeroSerie)
        Assert.AreEqual("AAA", vm.AlquileresCollection.Single(Function(a) a.Número = 101).NumeroSerie)
        A.CallTo(Function() _servicio.GuardarCabecerasAlquiler("1", "26780", A(Of List(Of AlquilerModel)).Ignored)).MustHaveHappened()
    End Function

    ' Novedad 1181: alquileres de un cliente, de cualquier producto (solo consulta).

    Private Function AlquileresDelCliente() As List(Of AlquilerModel)
        Return New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780", .NumeroSerie = "ABC123", .Cliente = "15191"},
            New AlquilerModel With {.Empresa = "1", .Número = 205, .Producto = "31002", .NumeroSerie = "XYZ900", .Cliente = "15191"}
        }
    End Function

    <TestMethod()>
    Public Async Function BuscarAlquileresCliente_PoblaLaRejillaConTodosSusProductosYRecortaElCliente() As Task
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "15191")).Returns(Task.FromResult(AlquileresDelCliente()))

        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "  15191 "
        Await vm.BuscarAlquileresClienteAsync()

        Assert.AreEqual(2, vm.AlquileresCollection.Count)
        Assert.IsTrue(vm.ModoPorCliente)
        Assert.IsNull(vm.ProductoSeleccionado)
        StringAssert.Contains(vm.AvisoBusquedaCliente, "Solo consulta")
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "15191")).MustHaveHappenedOnceExactly()
    End Function

    <TestMethod()>
    Public Async Function BuscarAlquileresCliente_EnModoClienteNoSePuedeGuardarAnadirBorrarNiIntercambiar() As Task
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "15191")).Returns(Task.FromResult(AlquileresDelCliente()))

        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "15191"
        Await vm.BuscarAlquileresClienteAsync()
        vm.LineaSeleccionada = vm.AlquileresCollection.First()
        vm.LineaSeleccionada.Comentarios = "editado"
        vm.numeroSerieIntercambiar = "XYZ900"

        Assert.IsFalse(vm.cmdGuardar.CanExecute(Nothing), "Guardar reconciliaría el producto entero y borraría los de otros clientes")
        Assert.IsFalse(vm.cmdAñadir.CanExecute(Nothing))
        Assert.IsFalse(vm.cmdBorrar.CanExecute(Nothing))
        Assert.IsFalse(vm.cmdIntercambiarNumeroSerie.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function BuscarAlquileresCliente_CadaFilaDiceElEquipoYElNombreDelCliente() As Task
        Dim alquileres = AlquileresDelCliente()
        alquileres(0).ProductoNombre = "CAVITACION ODÍN"
        alquileres(0).ClienteNombre = "PELUQUERÍA EJEMPLO"
        alquileres(1).NombreProducto = "COPIA DE LA CABECERA"
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "15191")).Returns(Task.FromResult(alquileres))

        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "15191"
        Await vm.BuscarAlquileresClienteAsync()

        Dim odin = vm.AlquileresCollection.Single(Function(a) a.Número = 100)
        Assert.AreEqual("26780 CAVITACION ODÍN", odin.Equipo)
        Assert.AreEqual("PELUQUERÍA EJEMPLO", odin.ClienteNombre)
        ' Sin el nombre de la ficha, el de la copia de la cabecera; sin ninguno, solo la referencia.
        Assert.AreEqual("31002 COPIA DE LA CABECERA", vm.AlquileresCollection.Single(Function(a) a.Número = 205).Equipo)
        Assert.AreEqual("31002", New AlquilerModel With {.Producto = "31002          "}.Equipo)
    End Function

    <TestMethod()>
    Public Sub AlquilerModel_LosNombresLleganDeLaApiPeroNoViajanAlGuardar()
        Dim json As String = "{""Numero"":100,""Producto"":""26780"",""ProductoNombre"":""CAVITACION ODÍN"",""ClienteNombre"":""PELUQUERÍA EJEMPLO""}"

        Dim leido = Newtonsoft.Json.JsonConvert.DeserializeObject(Of AlquilerModel)(json)
        Dim enviado As String = Newtonsoft.Json.JsonConvert.SerializeObject(leido)

        Assert.AreEqual("CAVITACION ODÍN", leido.ProductoNombre)
        Assert.AreEqual("PELUQUERÍA EJEMPLO", leido.ClienteNombre)
        Assert.IsFalse(enviado.Contains("ProductoNombre"))
        Assert.IsFalse(enviado.Contains("ClienteNombre"))
        Assert.IsFalse(enviado.Contains("Equipo"))
        StringAssert.Contains(enviado, """Producto"":""26780""")
    End Sub

    <TestMethod()>
    Public Async Function BuscarAlquileresCliente_SinAlquileres_AvisaDeUsted() As Task
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "99999")).Returns(Task.FromResult(New List(Of AlquilerModel)))

        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "99999"
        Await vm.BuscarAlquileresClienteAsync()

        Assert.AreEqual(0, vm.AlquileresCollection.Count)
        Assert.AreEqual("El cliente 99999 no tiene ningún alquiler.", vm.AvisoBusquedaCliente)
    End Function

    <TestMethod()>
    Public Async Function BuscarAlquileresCliente_SinCliente_NoLlamaAlServicio() As Task
        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "   "

        Assert.IsFalse(vm.cmdBuscarAlquileresCliente.CanExecute(Nothing))
        Await vm.BuscarAlquileresClienteAsync()

        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente(A(Of String).Ignored, A(Of String).Ignored)).MustNotHaveHappened()
        Assert.IsFalse(vm.ModoPorCliente)
    End Function

    <TestMethod()>
    Public Async Function ElegirEquipo_TrasBuscarCliente_VuelveAlModoNormal() As Task
        A.CallTo(Function() _servicio.LeerCabecerasAlquilerPorCliente("1", "15191")).Returns(Task.FromResult(AlquileresDelCliente()))
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")) _
            .Returns(Task.FromResult(New List(Of AlquilerModel) From {New AlquilerModel With {.Empresa = "1", .Número = 100, .Producto = "26780"}}))

        Dim vm = CrearViewModel()
        vm.ClienteBuscado = "15191"
        Await vm.BuscarAlquileresClienteAsync()

        vm.ProductoSeleccionado = New ProductoAlquilerModel With {.Empresa = "1", .Numero = "26780", .Nombre = "Aparato X"}

        Assert.IsFalse(vm.ModoPorCliente)
        Assert.AreEqual("", vm.AvisoBusquedaCliente)
        Assert.IsTrue(vm.cmdAñadir.CanExecute(Nothing))
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26780")).MustHaveHappened()
    End Function

    ' NestoAPI#874: la etiqueta del pedido de alquiler lleva la Dirección 2 sin mover el resto.
    <TestMethod()>
    Public Sub LineasDireccionEtiqueta_ConDireccion2_LaPoneEnLaSegundaLineaYSubeLaProvincia()
        Dim con = AlquilerModel.LineasDireccionEtiqueta("CALLE MAYOR, 3", "LOCAL · RÓTULO: LOHÉ", "28100", "ALCOBENDAS", "MADRID")
        Dim sinD2 = AlquilerModel.LineasDireccionEtiqueta("CALLE MAYOR, 3", Nothing, "28100", "ALCOBENDAS", "MADRID")
        Dim mismaProvincia = AlquilerModel.LineasDireccionEtiqueta("CALLE MAYOR, 3", "1º D", "28001", "MADRID", "MADRID")

        CollectionAssert.AreEqual(New String() {"CALLE MAYOR, 3", "LOCAL · RÓTULO: LOHÉ", "28100 ALCOBENDAS (MADRID)"}, con)
        CollectionAssert.AreEqual(New String() {"CALLE MAYOR, 3", "28100 ALCOBENDAS", "MADRID"}, sinD2)
        CollectionAssert.AreEqual(New String() {"CALLE MAYOR, 3", "1º D", "28001 MADRID"}, mismaProvincia)
    End Sub

    ' NestoAPI#913 (corte 1): doble clic en un descuadre = ir a su registro.
    Private Async Function ConProductos() As Task(Of AlquileresViewModel)
        A.CallTo(Function() _servicio.LeerProductosAlquiler()).Returns(Task.FromResult(New List(Of ProductoAlquilerModel) From {
            New ProductoAlquilerModel With {.Empresa = "1", .Numero = "26780", .Nombre = "Aparato X"},
            New ProductoAlquilerModel With {.Empresa = "1", .Numero = "26781", .Nombre = "Aparato Y"}
        }))
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "26781")).Returns(Task.FromResult(New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Producto = "26781", .NumeroSerie = "SHE-1"},
            New AlquilerModel With {.Empresa = "1", .Producto = "26781", .NumeroSerie = "SHE-2"}
        }))
        Dim vm = CrearViewModel()
        Await vm.CargarProductosAlquilerAsync(seleccionarUltimo:=False)
        Return vm
    End Function

    <TestMethod()>
    Public Async Function IrAlRegistro_EligeElProductoYLaFilaDeEsaSerie() As Task
        Dim vm = Await ConProductos()

        Dim llegado As Boolean = Await vm.IrAlRegistroAsync("26781 ", "she-2")

        Assert.IsTrue(llegado)
        Assert.AreEqual("26781", vm.ProductoSeleccionado.Numero)
        Assert.AreEqual("SHE-2", vm.LineaSeleccionada.NumeroSerie)
    End Function

    <TestMethod()>
    Public Async Function IrAlRegistro_SinEseRegistro_LoDiceYNoSeMueveLaFila() As Task
        Dim vm = Await ConProductos()

        Assert.IsFalse(Await vm.IrAlRegistroAsync("26781", "NO-EXISTE"))
        Assert.AreEqual("El 26781 con nº de serie NO-EXISTE no tiene registro en la relación.", vm.mensajeError)
        Assert.IsNull(vm.LineaSeleccionada)

        Assert.IsFalse(Await vm.IrAlRegistroAsync("99999", "X"))
        StringAssert.Contains(vm.mensajeError, "no está en la lista de productos de alquiler")
    End Function

    <TestMethod()>
    Public Async Function IrAlRegistro_ConCambiosSinGuardar_NoSeMueve() As Task
        Dim vm = Await ConProductos()
        Await vm.IrAlRegistroAsync("26781", "SHE-1")
        vm.LineaSeleccionada.NumeroSerie = "SHE-1B" ' un cambio sin guardar

        Assert.IsFalse(Await vm.IrAlRegistroAsync("26780", "X"))
        Assert.AreEqual("26781", vm.ProductoSeleccionado.Numero)
        StringAssert.Contains(vm.mensajeError, "cambios sin guardar")
    End Function

    ' NestoAPI#913 (30/12/26): los avisos de cada registro en la rejilla (caso de los inmovilizados 1822 y 1828).
    Private Async Function ConAvisos() As Task(Of AlquileresViewModel)
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "40252")).Returns(Task.FromResult(New List(Of AlquilerModel) From {
            New AlquilerModel With {.Empresa = "1", .Número = 1716, .Producto = "40252", .NumeroSerie = "99236", .Inmovilizado = "1822"},
            New AlquilerModel With {.Empresa = "1", .Número = 1717, .Producto = "40252", .NumeroSerie = "99237"}
        }))
        A.CallTo(Function() _servicio.LeerAvisosAparatos("40252", Nothing)).Returns(Task.FromResult(New List(Of AvisosRegistroModel) From {
            New AvisosRegistroModel With {.Empresa = "1", .Registro = 1716, .Avisos = New List(Of AvisoAparatoModel) From {
                New AvisoAparatoModel With {.Motivo = "SerieRepetidaEnInmovilizado", .Texto = "La misma serie (101266) figura en el inmovilizado 1828."}}}
        }))
        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "40252")
        Await vm._cargaAvisos
        Return vm
    End Function

    <TestMethod()>
    Public Async Function Avisos_SePintanEnSuFila_YNoSonCambiosSinGuardar() As Task
        Dim vm = Await ConAvisos()

        Assert.AreEqual("Serie en dos inmovilizados", vm.AlquileresCollection(0).Aviso)
        Assert.AreEqual("La misma serie (101266) figura en el inmovilizado 1828.", vm.AlquileresCollection(0).DetalleAviso)
        Assert.IsFalse(vm.AlquileresCollection(1).TieneAviso)
        Assert.AreEqual("1 registro con aviso", vm.TextoAvisos)
        Assert.IsFalse(vm.cmdGuardar.CanExecute(Nothing))
    End Function

    <TestMethod()>
    Public Async Function Avisos_ElFiltroSoloEscondeFilas_SeGuardaLaRelacionEntera() As Task
        Dim vm = Await ConAvisos()
        Dim vista = System.Windows.Data.CollectionViewSource.GetDefaultView(vm.AlquileresCollection)

        vm.SoloConAviso = True
        Assert.AreEqual(1, vista.Cast(Of AlquilerModel)().Count())
        Assert.AreEqual(2, vm.AlquileresCollection.Count)

        vm.cmdAñadir.Execute(Nothing)
        Assert.IsFalse(vm.SoloConAviso)
        Assert.AreEqual(3, vista.Cast(Of AlquilerModel)().Count())
    End Function

    <TestMethod()>
    Public Async Function Avisos_SiFallan_LaRejillaSeQuedaYSeDice() As Task
        A.CallTo(Function() _servicio.LeerCabecerasAlquiler("1", "1")).Returns(Task.FromResult(New List(Of AlquilerModel) From {New AlquilerModel With {.Número = 1}}))
        A.CallTo(Function() _servicio.LeerAvisosAparatos("1", Nothing)).Throws(New Exception("NotFound"))
        Dim vm = CrearViewModel()
        Await vm.CargarCabecerasAsync("1", "1")
        Await vm._cargaAvisos

        Assert.AreEqual(1, vm.AlquileresCollection.Count)
        Assert.AreEqual("", vm.mensajeError)
        Assert.AreEqual("No se han podido leer los avisos de los aparatos.", vm.TextoAvisos)
    End Function

    <TestMethod()>
    Public Async Function PonerInmovilizado_EnLaFila_SinMarcarCambios() As Task
        Dim vm = Await ConAvisos()
        vm.PonerInmovilizadoEnRegistro(1717, "1829")
        Await vm._cargaAvisos
        Assert.AreEqual("1829", vm.AlquileresCollection(1).Inmovilizado)
        Assert.IsFalse(vm.cmdGuardar.CanExecute(Nothing))
    End Function

End Class

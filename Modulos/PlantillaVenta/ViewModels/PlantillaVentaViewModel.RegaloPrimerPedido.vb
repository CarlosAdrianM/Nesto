Imports Nesto.Infrastructure.Models
Imports Nesto.Infrastructure.Services
Imports Nesto.Modulos.PedidoVenta

''' <summary>
''' NestoAPI#912 (Carlos 03/12/26): en el PRIMER pedido de cada cliente se propone una unidad del producto de bienvenida al 100 %.
''' Al elegir el cliente de un pedido NUEVO (no al modificar uno con la plantilla ni al cargar un borrador), y ya con su plantilla
''' cargada, se pregunta UNA vez a la API (GET api/PedidosVenta/RegaloPrimerPedido) y, si contesta, la línea entra con 1 unidad,
''' 100 % de descuento y el motivo debajo del descuento. El vendedor la puede quitar (cantidad 0) y no vuelve sola: ni al cambiar de
''' página ni al recalcular, porque solo se pregunta al elegir otro cliente. Con otro cliente se quita la del anterior y se pregunta
''' por el nuevo. 204, API anterior, error o tiempo agotado: nada, sin avisos.
''' </summary>
Partial Public Class PlantillaVentaViewModel

    ''' <summary>Friend para los tests (en producción se crea en el constructor).</summary>
    Friend Property ServicioRegaloPrimerPedido As IServicioRegaloPrimerPedido

    Private ReadOnly _propuestaRegaloPrimerPedido As New PropuestaRegaloPrimerPedido()

    ''' <summary>La línea que ha propuesto la plantilla en este pedido (Nothing si ninguna).</summary>
    Friend Property LineaRegaloBienvenida As LineaPlantillaVenta

    ''' <summary>La frase de la cabecera mientras el regalo esté en el pedido; Nothing si no hay o si el vendedor lo ha quitado.</summary>
    Public ReadOnly Property TextoRegaloBienvenida As String
        Get
            If Not RegaloBienvenidaEnElPedido Then
                Return Nothing
            End If
            Return ReglasRegaloPrimerPedido.TextoPropuesta(_propuestaRegaloPrimerPedido.Regalo)
        End Get
    End Property

    Public ReadOnly Property HayRegaloBienvenida As Boolean
        Get
            Return TextoRegaloBienvenida IsNot Nothing
        End Get
    End Property

    ''' <summary>Sin stock del regalo: el aviso de la API, discreto, junto a la frase (Nothing si hay stock o no está en el pedido).</summary>
    Public ReadOnly Property AvisoStockRegaloBienvenida As String
        Get
            If Not RegaloBienvenidaEnElPedido Then
                Return Nothing
            End If
            Return ReglasRegaloPrimerPedido.AvisoStock(_propuestaRegaloPrimerPedido.Regalo)
        End Get
    End Property

    Public ReadOnly Property HayAvisoStockRegaloBienvenida As Boolean
        Get
            Return AvisoStockRegaloBienvenida IsNot Nothing
        End Get
    End Property

    Private ReadOnly Property RegaloBienvenidaEnElPedido As Boolean
        Get
            Dim linea As LineaPlantillaVenta = LineaRegaloBienvenida
            Return linea IsNot Nothing AndAlso linea.cantidad + linea.cantidadOferta > 0 AndAlso
                ListaFiltrableProductos?.ListaOriginal IsNot Nothing AndAlso ListaFiltrableProductos.ListaOriginal.Contains(linea)
        End Get
    End Property

    Private Sub NotificarRegaloBienvenida()
        OnPropertyChanged(NameOf(TextoRegaloBienvenida))
        OnPropertyChanged(NameOf(HayRegaloBienvenida))
        OnPropertyChanged(NameOf(AvisoStockRegaloBienvenida))
        OnPropertyChanged(NameOf(HayAvisoStockRegaloBienvenida))
    End Sub

    ''' <summary>
    ''' Lo que hacía «elegir cliente» (cargar su plantilla) y, cuando ya está cargada, la propuesta del regalo: si llegara antes,
    ''' la lista nueva la borraría. Nunca lanza.
    ''' </summary>
    Private Async Sub CargarProductosYProponerRegaloBienvenida()
        Try
            Await CargarProductosPlantillaAsync()
            Await ProponerRegaloBienvenidaAsync()
        Catch ex As Exception
            ' La propuesta es una ayuda: si algo falla, el pedido sigue como siempre
        End Try
    End Sub

    ''' <summary>
    ''' Una vez por cliente: con otro cliente quita la línea propuesta al anterior y pregunta por el nuevo; con el mismo no se vuelve a
    ''' preguntar (si la lista se ha recargado y el regalo seguía en el pedido, vuelve a su sitio). Nada al modificar un pedido.
    ''' </summary>
    Friend Async Function ProponerRegaloBienvenidaAsync() As Task
        Dim cliente As ClienteJson = clienteSeleccionado
        Dim clave As String = If(cliente Is Nothing, Nothing, ReglasRegaloPrimerPedido.Clave(cliente.empresa, cliente.cliente))
        If clave Is Nothing Then
            Return
        End If
        If String.Equals(clave, _propuestaRegaloPrimerPedido.ClavePreguntada, StringComparison.OrdinalIgnoreCase) Then
            ReponerRegaloBienvenidaTrasRecargar()
            Return
        End If

        QuitarRegaloBienvenida() ' el del cliente anterior
        Dim version As Integer
        If Not _propuestaRegaloPrimerPedido.EmpezarSiEsOtroCliente(clave, version) Then
            Return
        End If
        Dim servicioRegalo As IServicioRegaloPrimerPedido = ServicioRegaloPrimerPedido
        If servicioRegalo Is Nothing OrElse NumeroPedidoEnEdicion.HasValue OrElse EsPresupuesto Then
            Return ' modificando un pedido con la plantilla (o un presupuesto ya marcado): no se propone
        End If

        Dim regalo As RegaloPrimerPedidoDTO = Nothing
        Try
            Dim contacto As String = If(String.IsNullOrWhiteSpace(Estado.Contacto), cliente.contacto, Estado.Contacto)
            regalo = Await servicioRegalo.Leer(cliente.empresa, cliente.cliente, contacto, almacenSeleccionado?.Codigo)
        Catch ex As Exception
            regalo = Nothing
        End Try
        If Not _propuestaRegaloPrimerPedido.Aplicar(version, regalo) OrElse NumeroPedidoEnEdicion.HasValue Then
            Return ' no aplica, o mientras se preguntaba se ha elegido otro cliente u otro pedido
        End If
        Await AnadirLineaRegaloBienvenidaAsync(regalo)
    End Function

    ''' <summary>
    ''' Mete la línea por la misma ruta que si la tecleara el vendedor (precio, stock y sustituciones igual), con 1 unidad, el 100 % y
    ''' el motivo. Si el vendedor ya ha metido ese producto por su cuenta, no se toca.
    ''' </summary>
    Private Async Function AnadirLineaRegaloBienvenidaAsync(regalo As RegaloPrimerPedidoDTO) As Task
        Dim linea As LineaPlantillaVenta = Nothing
        Try
            linea = Await BuscarLineaParaAnadirAsync(regalo.Producto)
        Catch ex As Exception
            linea = Nothing
        End Try
        If linea Is Nothing Then
            linea = New LineaPlantillaVenta()
        End If
        CompletarLineaConElRegalo(linea, regalo)
        If linea.cantidad + linea.cantidadOferta > 0 AndAlso Not linea.esRegaloBienvenida Then
            Return ' ya lo lleva el pedido (lo ha metido el vendedor): no se añade otra unidad
        End If

        PrepararLineaRegaloBienvenida(linea, regalo)
        LineaRegaloBienvenida = linea
        cmdActualizarProductosPedido.Execute(linea)
        ActualizarTotales()
    End Function

    ''' <summary>Lo que falte de la ficha (producto sin plantilla y sin búsqueda), del regalo.</summary>
    Private Shared Sub CompletarLineaConElRegalo(linea As LineaPlantillaVenta, regalo As RegaloPrimerPedidoDTO)
        If String.IsNullOrWhiteSpace(linea.producto) Then
            linea.producto = regalo.Producto.Trim()
        End If
        If String.IsNullOrWhiteSpace(linea.texto) Then
            linea.texto = regalo.Texto?.Trim()
        End If
        If String.IsNullOrWhiteSpace(linea.iva) Then
            linea.iva = regalo.Iva?.Trim()
        End If
        If String.IsNullOrWhiteSpace(linea.familia) Then
            linea.familia = regalo.Familia?.Trim()
        End If
        If String.IsNullOrWhiteSpace(linea.grupo) Then
            linea.grupo = regalo.Grupo?.Trim()
        End If
        If String.IsNullOrWhiteSpace(linea.subGrupo) Then
            linea.subGrupo = regalo.Subgrupo?.Trim()
        End If
        If linea.precio = 0D Then
            linea.precio = regalo.Precio
        End If
    End Sub

    ''' <summary>La línea como la propone la API: 1 unidad, 100 % de descuento de producto, el motivo y el aviso de stock.</summary>
    Friend Shared Sub PrepararLineaRegaloBienvenida(linea As LineaPlantillaVenta, regalo As RegaloPrimerPedidoDTO)
        Dim descuento As Decimal = ReglasRegaloPrimerPedido.Descuento(regalo)
        linea.esRegaloBienvenida = True
        linea.cantidad = ReglasRegaloPrimerPedido.Cantidad(regalo)
        linea.aplicarDescuento = True
        linea.descuentoProducto = descuento
        linea.descuento = descuento
        linea.motivoDescuento = ReglasRegaloPrimerPedido.Motivo(regalo)
        linea.avisoRegaloBienvenida = ReglasRegaloPrimerPedido.AvisoStock(regalo)
    End Sub

    ''' <summary>
    ''' Al recalcular el precio (GET PlantillaVentas/CargarPrecio): el motivo es el de la API, salvo en el regalo de bienvenida, que
    ''' conserva el suyo y su descuento si el recálculo lo bajara (si lo ha bajado el vendedor a mano, manda el vendedor).
    ''' </summary>
    Friend Shared Sub AplicarMotivoTrasRecalcular(linea As LineaPlantillaVenta, motivoApi As String, descuentoAntes As Decimal)
        If linea Is Nothing Then
            Return
        End If
        If Not linea.esRegaloBienvenida Then
            linea.motivoDescuento = motivoApi
            Return
        End If
        If descuentoAntes > linea.descuento Then
            linea.descuento = descuentoAntes
        End If
    End Sub

    ''' <summary>Quita del pedido la línea propuesta (la del cliente anterior), si sigue ahí.</summary>
    Private Sub QuitarRegaloBienvenida()
        Dim linea As LineaPlantillaVenta = LineaRegaloBienvenida
        LineaRegaloBienvenida = Nothing
        If linea IsNot Nothing AndAlso linea.cantidad > 0 AndAlso Not linea.tienePicking Then
            linea.cantidad = 0
            ActualizarTotales()
        End If
        NotificarRegaloBienvenida()
    End Sub

    ''' <summary>
    ''' El mismo cliente vuelto a elegir recarga su plantilla (y con ella el pedido): si el regalo seguía en el pedido, vuelve; si
    ''' el vendedor lo había quitado, no.
    ''' </summary>
    Private Sub ReponerRegaloBienvenidaTrasRecargar()
        Dim anterior As LineaPlantillaVenta = LineaRegaloBienvenida
        Dim regalo As RegaloPrimerPedidoDTO = _propuestaRegaloPrimerPedido.Regalo
        Dim lista = ListaFiltrableProductos?.ListaOriginal
        If anterior Is Nothing OrElse regalo Is Nothing OrElse lista Is Nothing OrElse lista.Contains(anterior) OrElse
            anterior.cantidad + anterior.cantidadOferta <= 0 Then
            NotificarRegaloBienvenida()
            Return
        End If
        Dim unused = AnadirLineaRegaloBienvenidaAsync(regalo)
    End Sub

End Class

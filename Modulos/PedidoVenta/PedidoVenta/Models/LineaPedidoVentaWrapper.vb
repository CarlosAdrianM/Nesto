Imports Nesto.Models
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Infrastructure.Shared

Public Class LineaPedidoVentaWrapper
    Inherits ObservableObject
    Implements ControlesUsuario.Models.IProductoFijoEnLinea
    Implements ControlesUsuario.Models.ICondicionesPropiasEnLinea
    ''' <summary>TipoLinea de una línea de inmovilizado: en «Producto» va el número del inmovilizado («1823»).</summary>
    Public Const TIPO_LINEA_INMOVILIZADO As Byte = 3
    Public Sub New()
        ' Este constructor solo permite la entrada desde el Datagrid
        Model = New LineaPedidoVentaDTO() With {
            .Cantidad = 1,
            .tipoLinea = 1
        }
    End Sub
    Public Sub New(model As LineaPedidoVentaDTO)
        Me.Model = model
    End Sub
    Public Property Model As LineaPedidoVentaDTO
    Private _pedido As PedidoVentaWrapper
    Public Property Pedido As PedidoVentaWrapper
        Get
            Return _pedido
        End Get
        Set(value As PedidoVentaWrapper)
            Dim unused = SetProperty(_pedido, value)
        End Set
    End Property

    Public Property Almacen() As String
        Get
            Return Model.almacen
        End Get
        Set(value As String)
            Model.almacen = value
            OnPropertyChanged(NameOf(Almacen))
        End Set
    End Property

    Public Property AplicarDescuento() As Boolean
        Get
            Return Model.AplicarDescuento
        End Get
        Set(value As Boolean)
            Model.AplicarDescuento = value
            OnPropertyChanged(NameOf(AplicarDescuento))
            OnPropertyChanged(NameOf(SumaDescuentos))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property

    Public Property Cantidad() As Short
        Get
            Return Model.Cantidad
        End Get
        Set(value As Short)
            ' Issue #258: En líneas de texto (TipoLinea=0), Cantidad debe ser 0
            If tipoLinea.HasValue AndAlso tipoLinea.Value = 0 AndAlso value <> 0 Then
                Return ' No permitir cantidad distinta de 0 en líneas de texto
            End If
            Model.Cantidad = value
            OnPropertyChanged(NameOf(Cantidad))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property
    Public Property delegacion() As String
        Get
            Return Model.delegacion
        End Get
        Set(value As String)
            Model.delegacion = value
            OnPropertyChanged(NameOf(delegacion))
        End Set
    End Property
    Public Property DescuentoCliente As Decimal
        Get
            Return Model.DescuentoCliente
        End Get
        Set(value As Decimal)
            Model.DescuentoCliente = value
            OnPropertyChanged(NameOf(DescuentoCliente))
            OnPropertyChanged(NameOf(SumaDescuentos))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property
    Public Property DescuentoLinea() As Decimal
        Get
            Return Model.DescuentoLinea
        End Get
        Set(value As Decimal)
            Model.DescuentoLinea = value
            OnPropertyChanged(NameOf(DescuentoLinea))
            OnPropertyChanged(NameOf(SumaDescuentos))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property

    Public Property DescuentoProducto As Decimal
        Get
            Return Model.DescuentoProducto
        End Get
        Set(value As Decimal)
            Model.DescuentoProducto = value
            OnPropertyChanged(NameOf(DescuentoProducto))
            OnPropertyChanged(NameOf(SumaDescuentos))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property
    Private _motivoDescuento As String
    ''' <summary>
    ''' 02/12/26: de dónde sale el descuento del producto cuando no es el normal («Descuento por Outlet», «Descuento de la campaña
    ''' …»). Lo pone ProductoBehavior al añadir la línea (GET api/Productos); solo de pantalla: no se guarda y en una línea de un
    ''' pedido ya guardado no aparece.
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property MotivoDescuento As String
        Get
            Return _motivoDescuento
        End Get
        Set(value As String)
            If SetProperty(_motivoDescuento, If(String.IsNullOrWhiteSpace(value), Nothing, value.Trim())) Then
                OnPropertyChanged(NameOf(AyudaMotivoDescuento))
            End If
        End Set
    End Property

    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property AyudaMotivoDescuento As String
        Get
            If EsRegaloBienvenida Then
                Return Nesto.Infrastructure.Models.ReglasRegaloPrimerPedido.AyudaMotivo(MotivoDescuento) ' NestoAPI#912: este sí se puede quitar
            End If
            Return ControlesUsuario.Models.ProductoDTO.AyudaMotivoDescuento(MotivoDescuento)
        End Get
    End Property

    ''' <summary>
    ''' NestoAPI#912 (Carlos 03/12/26): la línea la ha propuesto el pedido nuevo como regalo de bienvenida del primer pedido del
    ''' cliente. Solo de pantalla (no se guarda).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property EsRegaloBienvenida As Boolean

    ''' <summary>
    ''' NestoAPI#912 (10/12/26): la línea del regalo no cambia de producto (ni se edita su casilla de producto ni la toca el
    ''' ProductoBehavior). Leer o elegir otro producto encima va a una línea nueva (DetallePedidoViewModel.LineaDondeCargarProducto).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property ProductoFijo As Boolean Implements ControlesUsuario.Models.IProductoFijoEnLinea.ProductoFijo
        Get
            Return EsRegaloBienvenida
        End Get
    End Property

    ''' <summary>
    ''' Sugerencia 1660 (11/12/26): una línea nueva de abono (producto en negativo, sin guardar ni albarán) lleva el precio y los
    ''' descuentos de la última venta de ese producto a ese cliente, que pone DetallePedidoViewModel; ProductoBehavior no los pisa.
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property CondicionesPropias As Boolean Implements ControlesUsuario.Models.ICondicionesPropiasEnLinea.CondicionesPropias
        Get
            Return ReglasUltimasVentasAbono.EsLineaNuevaDeAbono(Me, Cantidad)
        End Get
    End Property

    ''' <summary>
    ''' Sugerencia 1660: el producto cuyas condiciones de abono ya tiene la línea (copiadas de una venta o, si no la hubo, las de hoy).
    ''' Mientras sea el mismo producto, cambiar la cantidad no vuelve a cargar precio ni descuentos: lo que el usuario cambie a mano
    ''' se queda. Solo de pantalla.
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property ProductoCondicionesAbono As String

    ''' <summary>Sugerencia 1660: la venta cuyas condiciones se copiaron a la línea (Nothing si ninguna). Solo de pantalla.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property VentaAbonoAplicada As UltimaVentaProductoCliente

    ''' <summary>Sugerencia 1660: lo que se copió de esa venta (y si se ajustó el descuento de línea para igualar el neto). Solo de pantalla.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property CondicionesAbonoAplicadas As CondicionesAbono

    Private _avisoRegaloBienvenida As String
    ''' <summary>NestoAPI#912: el aviso de stock del regalo de bienvenida (solo si no hay); Nothing en lo demás.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property AvisoRegaloBienvenida As String
        Get
            Return _avisoRegaloBienvenida
        End Get
        Set(value As String)
            SetProperty(_avisoRegaloBienvenida, If(String.IsNullOrWhiteSpace(value), Nothing, value.Trim()))
        End Set
    End Property

    Public ReadOnly Property BaseImponible As Decimal
        Get
            Return Model.BaseImponible
        End Get
    End Property
    Public ReadOnly Property Total As Decimal
        Get
            Return Model.Total
        End Get
    End Property
    Public Property EsPresupuesto As Boolean
    Public Property estado() As Short
        Get
            Return Model.estado
        End Get
        Set(value As Short)
            Model.estado = value
            OnPropertyChanged(NameOf(estado))
        End Set
    End Property
    Public Property Factura As String
        Get
            Return Model.Factura
        End Get
        Set(value As String)
            Model.Factura = value
            OnPropertyChanged(NameOf(Factura))
        End Set
    End Property
    Public Property Albaran As Integer?
        Get
            Return Model.Albaran
        End Get
        Set(value As Integer?)
            Model.Albaran = value
            OnPropertyChanged(NameOf(Albaran))
        End Set
    End Property
    Public Property fechaEntrega() As Date
        Get
            Return Model.fechaEntrega
        End Get
        Set(value As Date)
            Model.fechaEntrega = value
            OnPropertyChanged(NameOf(fechaEntrega))
        End Set
    End Property
    Public Property formaVenta() As String
        Get
            Return Model.formaVenta
        End Get
        Set(value As String)
            Model.formaVenta = value
        End Set
    End Property

    Public Property id() As Integer
        Get
            Return Model.id
        End Get
        Set(value As Integer)
            Model.id = value
        End Set
    End Property
    Public Property iva() As String
        Get
            Return Model.iva
        End Get
        Set(value As String)
            ' Nesto#379: en pedidos nuevos ParametrosIva puede no estar cargado todavía (la carga es
            ' asíncrona al cambiar el IVA de cabecera). Sin este guard, SingleOrDefault sobre Nothing
            ' tiraba la aplicación y la línea quedaba a medio actualizar tras CargarDatosProducto.
            Dim parametroIva As ParametrosIvaBase = Nothing
            If value IsNot Nothing AndAlso Pedido?.Model?.ParametrosIva IsNot Nothing Then
                parametroIva = Pedido.Model.ParametrosIva.SingleOrDefault(Function(p) p.CodigoIvaProducto IsNot Nothing AndAlso p.CodigoIvaProducto.ToLower() = value.ToLower())
            End If
            If Not IsNothing(parametroIva) Then
                Model.iva = parametroIva.CodigoIvaProducto
                Model.PorcentajeIva = parametroIva.PorcentajeIvaProducto
                Model.PorcentajeRecargoEquivalencia = parametroIva.PorcentajeIvaRecargoEquivalencia
            Else
                Model.iva = value
                Model.PorcentajeIva = 0
                Model.PorcentajeRecargoEquivalencia = 0
            End If

            OnPropertyChanged(NameOf(iva))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property
    Public Property oferta() As Integer?
    Public Property picking() As Integer
    Public Property PrecioUnitario() As Decimal
        Get
            Return Model.PrecioUnitario
        End Get
        Set(value As Decimal)
            ' Issue #258: En líneas de texto (TipoLinea=0), Precio debe ser 0
            If tipoLinea.HasValue AndAlso tipoLinea.Value = 0 AndAlso value <> 0 Then
                Return ' No permitir precio distinto de 0 en líneas de texto
            End If
            Model.PrecioUnitario = value
            OnPropertyChanged(NameOf(PrecioUnitario))
            OnPropertyChanged(NameOf(Bruto))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(Total))
        End Set
    End Property
    Public Property Producto() As String
        Get
            Return Model.Producto
        End Get
        Set(value As String)
            ' Inmovilizados (Carlos 25/11/26): «I/1823» escrito o leído con el lector (la etiqueta de la máquina) es el
            ' inmovilizado 1823: la línea pasa a tipo inmovilizado (3) y en «Producto» queda solo el número.
            Dim numeroInmovilizado As String = Nothing
            If CodigoInmovilizado.TryLeer(value, numeroInmovilizado) Then
                If Not tipoLinea.HasValue OrElse tipoLinea.Value <> TIPO_LINEA_INMOVILIZADO Then
                    tipoLinea = TIPO_LINEA_INMOVILIZADO ' AplicarReglasTipoLinea limpia lo que hubiera de un producto
                End If
                Model.Producto = numeroInmovilizado
                OnPropertyChanged(NameOf(Producto))
                Return
            End If
            ' Issue #258: En líneas de texto (TipoLinea=0), Producto debe estar vacío
            If tipoLinea.HasValue AndAlso tipoLinea.Value = 0 Then
                If Not String.IsNullOrEmpty(value) Then
                    Return ' No permitir establecer un producto en líneas de texto
                End If
            End If
            Model.Producto = value
            OnPropertyChanged(NameOf(Producto))
        End Set
    End Property
    Public Property texto As String
        Get
            Return Model.texto
        End Get
        Set(value As String)
            Model.texto = value
            OnPropertyChanged(NameOf(texto))
        End Set
    End Property
    Public Property tipoLinea() As Nullable(Of Byte)
        Get
            Return Model.tipoLinea
        End Get
        Set(value As Nullable(Of Byte))
            Dim valorAnterior = Model.tipoLinea
            Model.tipoLinea = value
            OnPropertyChanged(NameOf(tipoLinea))

            ' Issue #258: Aplicar reglas según TipoLinea
            If value.HasValue AndAlso value.Value <> valorAnterior Then
                AplicarReglasTipoLinea(value.Value)
            End If
        End Set
    End Property

    ' Issue #258: Aplica las reglas correspondientes al cambiar el tipo de línea
    ' Esto evita estados incoherentes como tener un código de producto en una línea de cuenta contable
    Private Sub AplicarReglasTipoLinea(tipo As Byte)
        Select Case tipo
            Case 0 ' Línea de texto: solo el campo texto es válido
                Producto = String.Empty
                texto = String.Empty ' El usuario escribirá el texto que quiera
                Cantidad = 0
                PrecioUnitario = 0
                DescuentoLinea = 0
                DescuentoProducto = 0
                AplicarDescuento = False
            Case 1 ' Producto: limpiar para que el usuario busque el producto
                ' Si venía de cuenta contable (8 dígitos numéricos), limpiar
                If Not String.IsNullOrEmpty(Producto) AndAlso Producto.Length = 8 AndAlso Producto.All(Function(c) Char.IsDigit(c)) Then
                    Producto = String.Empty
                    texto = String.Empty
                    PrecioUnitario = 0
                End If
                ' Los productos sí pueden tener descuentos
                AplicarDescuento = True
            Case 2 ' Cuenta contable: limpiar datos de producto
                ' Si venía de producto, limpiar (los códigos de producto no son cuentas válidas)
                If Not String.IsNullOrEmpty(Producto) AndAlso (Producto.Length <> 8 OrElse Not Producto.All(Function(c) Char.IsDigit(c))) Then
                    Producto = String.Empty
                    texto = String.Empty
                    PrecioUnitario = 0
                End If
                ' Las cuentas contables no tienen descuentos
                DescuentoLinea = 0
                DescuentoProducto = 0
                AplicarDescuento = False
            Case 3 ' Inmovilizado: similar a cuenta contable
                If Not String.IsNullOrEmpty(Producto) AndAlso (Producto.Length <> 8 OrElse Not Producto.All(Function(c) Char.IsDigit(c))) Then
                    Producto = String.Empty
                    texto = String.Empty
                    PrecioUnitario = 0
                End If
                DescuentoLinea = 0
                DescuentoProducto = 0
                AplicarDescuento = False
        End Select
    End Sub
    Public Property Usuario() As String
        Get
            Return Model.Usuario
        End Get
        Set(value As String)
            Model.Usuario = value
            OnPropertyChanged(NameOf(Usuario))
        End Set
    End Property
    Public Property vistoBueno() As Boolean
        Get
            Return Model.vistoBueno
        End Get
        Set(value As Boolean)
            Model.vistoBueno = value
            OnPropertyChanged(NameOf(vistoBueno))
        End Set
    End Property

    Public ReadOnly Property Bruto As Decimal
        Get
            Return Model.Bruto
        End Get
    End Property

    Public ReadOnly Property estaAlbaraneada() As Boolean
        Get
            Return Model.estaAlbaraneada
        End Get
    End Property

    Public ReadOnly Property estaFacturada As Boolean
        Get
            Return Model.estaFacturada
        End Get
    End Property

    Public ReadOnly Property tienePicking As Boolean
        Get
            Return Model.tienePicking
        End Get
    End Property

    ''' <summary>Nesto#493 / NestoAPI#542 (solo lectura): unidades que no se entregan aunque se facturen.</summary>
    Public ReadOnly Property recoger As Integer
        Get
            Return Model.recoger
        End Get
    End Property

    ''' <summary>Nesto#493 / NestoAPI#542 (solo lectura): la línea ya se facturó; solo queda entregarla.</summary>
    Public ReadOnly Property yaFacturado As Boolean
        Get
            Return Model.yaFacturado
        End Get
    End Property

    Public ReadOnly Property SumaDescuentos As Decimal
        Get
            Return Model.SumaDescuentos
        End Get
    End Property

    ' Carlos 09/12/25: Issue #253/#52 - Indica si el producto es ficticio
    Public ReadOnly Property EsFicticio As Boolean
        Get
            Return Model.EsFicticio
        End Get
    End Property
End Class

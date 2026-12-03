Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Infrastructure.Contracts

Public Class LineaPlantillaVenta
    Inherits ObservableObject
    Implements IFiltrableItem, ILineaConCantidad

    Public Property producto() As String
    Public Property texto() As String
    Private _cantidad As Integer
    Public Property cantidad As Integer Implements ILineaConCantidad.cantidad
        Get
            Return _cantidad
        End Get
        Set(value As Integer)
            If CambioBloqueadoPorPicking(_cantidad <> value, NameOf(cantidad)) Then Return
            SetProperty(_cantidad, value)
            OnPropertyChanged(NameOf(colorStock))
            OnPropertyChanged(NameOf(textoColorStock))
            OnPropertyChanged(NameOf(baseImponible))
        End Set
    End Property
    Private _cantidadOferta As Integer
    Public Property cantidadOferta As Integer Implements ILineaConCantidad.cantidadOferta
        Get
            Return _cantidadOferta
        End Get
        Set(value As Integer)
            If CambioBloqueadoPorPicking(_cantidadOferta <> value, NameOf(cantidadOferta)) Then Return
            ' No permitimos sumar oferta y descuento. OJO (Nesto#401): se asigna el CAMPO privado,
            ' no la propiedad, para que poner una oferta nunca inicialice aplicarDescuentoFicha.
            ' Al recargar un borrador, Json.NET ejecuta este setter ANTES de asignar la ficha
            ' (cantidadOferta va antes en el JSON) y la dejaba False para siempre, deshabilitando
            ' el control de cantidad oferta sin forma de quitar la oferta.
            If value > 0 AndAlso cantidadOferta = 0 Then
                _aplicarDescuento = False
                OnPropertyChanged(NameOf(aplicarDescuento))
            ElseIf cantidadOferta > 0 AndAlso value = 0 AndAlso aplicarDescuentoFicha.HasValue Then
                _aplicarDescuento = aplicarDescuentoFicha.Value
                OnPropertyChanged(NameOf(aplicarDescuento))
            End If
            SetProperty(_cantidadOferta, value)
            OnPropertyChanged(NameOf(colorStock))
            OnPropertyChanged(NameOf(textoColorStock))
            OnPropertyChanged(NameOf(personalizarOfertaVisible))
            OnPropertyChanged(NameOf(personalizarInputsVisible))
            OnPropertyChanged(NameOf(puedeEditarCantidadOferta))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#371: permite que la unidad "de oferta" (cantidadOferta) no vaya gratis, sino a un precio
    ''' y descuento concretos (típico "2ª unidad al 50 %": precio de tarifa + 50 % de descuento).
    ''' Solo tiene sentido cuando cantidadOferta &gt; 0.
    ''' </summary>
    Private _personalizarOferta As Boolean
    Public Property personalizarOferta As Boolean
        Get
            Return _personalizarOferta
        End Get
        Set(value As Boolean)
            If CambioBloqueadoPorPicking(_personalizarOferta <> value, NameOf(personalizarOferta)) Then Return
            SetProperty(_personalizarOferta, value)
            ' Nesto#375 (hardening): al desmarcar, resetear precio/dto de oferta a su valor por
            ' defecto (gratis) para no dejar valores residuales si se vuelve a marcar.
            If Not value Then
                precioOferta = 0
                descuentoOferta = 0
                OnPropertyChanged(NameOf(precioOferta))
                OnPropertyChanged(NameOf(descuentoOferta))
            End If
            OnPropertyChanged(NameOf(personalizarInputsVisible))
        End Set
    End Property
    ''' <summary>Nesto#371: precio de la unidad de oferta cuando se personaliza (0 = gratis).</summary>
    Private _precioOferta As Decimal
    Public Property precioOferta As Decimal
        Get
            Return _precioOferta
        End Get
        Set(value As Decimal)
            If CambioBloqueadoPorPicking(_precioOferta <> value, NameOf(precioOferta)) Then Return
            _precioOferta = value
        End Set
    End Property
    ''' <summary>Nesto#371: descuento (0..1) de la unidad de oferta cuando se personaliza.</summary>
    Private _descuentoOferta As Decimal
    Public Property descuentoOferta As Decimal
        Get
            Return _descuentoOferta
        End Get
        Set(value As Decimal)
            If CambioBloqueadoPorPicking(_descuentoOferta <> value, NameOf(descuentoOferta)) Then Return
            _descuentoOferta = value
        End Set
    End Property
    ''' <summary>
    ''' Nesto#375: True si se personaliza la oferta pero NO aporta beneficio: la unidad de oferta
    ''' sale igual o más cara que la de pago (precio efectivo oferta &gt;= precio efectivo normal).
    ''' Una "oferta" así es falsa (p. ej. 6+6 con los 12 al mismo precio): deben meterse todas las
    ''' unidades sin oferta. Solo aplica con personalizarOferta y cantidadOferta &gt; 0.
    ''' </summary>
    Public ReadOnly Property ofertaPersonalizadaSinBeneficio As Boolean
        Get
            If Not personalizarOferta OrElse cantidadOferta <= 0 Then Return False
            Dim precioEfectivoNormal As Decimal = precio * (1D - descuento)
            Dim precioEfectivoOferta As Decimal = precioOferta * (1D - descuentoOferta)
            Return precioEfectivoOferta >= precioEfectivoNormal
        End Get
    End Property
    ''' <summary>Nesto#371: el check "personalizar oferta" solo se ve si hay cantidad de oferta.</summary>
    Public ReadOnly Property personalizarOfertaVisible As Visibility
        Get
            Return If(cantidadOferta > 0, Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property
    ''' <summary>Nesto#371: los inputs de precio/dto se ven al marcar personalizar (con cantidad oferta).</summary>
    Public ReadOnly Property personalizarInputsVisible As Visibility
        Get
            Return If(cantidadOferta > 0 AndAlso personalizarOferta, Visibility.Visible, Visibility.Collapsed)
        End Get
    End Property
    Public Property tamanno() As System.Nullable(Of Integer)
    Public Property unidadMedida() As String
    Public Property familia() As String
    Public Property subGrupo() As String
    ''' <summary>
    ''' Grupo del producto (ej: COS, ACC, PEL, APA).
    ''' Issue #94: Sistema Ganavisiones - necesario para calcular base imponible bonificable.
    ''' </summary>
    Public Property grupo() As String
    Public Property codigoBarras As String
    Public Property estado() As Integer
    Public Property yaFacturado() As Boolean
    Public Property cantidadVendida() As Integer
    Public Property cantidadAbonada() As Integer
    Public Property fechaUltimaVenta() As System.Nullable(Of DateTime)
    Public Property iva() As String
    Private _precio As Decimal
    Public Property precio() As Decimal
        Get
            Return _precio
        End Get
        Set(value As Decimal)
            If CambioBloqueadoPorPicking(_precio <> value, NameOf(precio)) Then Return
            SetProperty(_precio, value)
            OnPropertyChanged(NameOf(baseImponible))
            OnPropertyChanged(NameOf(TextoPrecioConIva))
        End Set
    End Property

    ' Sugerencia 1192: con un cliente de público final, el porcentaje de IVA del producto (0,21 = 21 %) para enseñar
    ' el precio con IVA; Nothing = no se enseña. Lo pone la plantilla; no viaja a la API ni cambia lo que se graba.
    Private _porcentajeIvaPublicoFinal As Decimal?
    <Newtonsoft.Json.JsonIgnore>
    Public Property PorcentajeIvaPublicoFinal As Decimal?
        Get
            Return _porcentajeIvaPublicoFinal
        End Get
        Set(value As Decimal?)
            If SetProperty(_porcentajeIvaPublicoFinal, value) Then
                OnPropertyChanged(NameOf(TextoPrecioConIva))
            End If
        End Set
    End Property

    ''' <summary>Sugerencia 1192: «con IVA: 83,49 €» si el cliente es de público final; Nothing si no.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property TextoPrecioConIva As String
        Get
            Return PrecioConIvaPublicoFinal.Texto(precio, PorcentajeIvaPublicoFinal)
        End Get
    End Property
    Private _aplicarDescuento As Boolean
    Public Property aplicarDescuento As Boolean
        Get
            Return _aplicarDescuento
        End Get
        Set(value As Boolean)
            If IsNothing(aplicarDescuentoFicha) Then
                'Esta línea hay que cambiarla cuando GestorPrecios funcione bien
                'aplicarDescuentoFicha = IIf(subGrupo.ToLower = "otros aparatos", False, value)
                aplicarDescuentoFicha = value
            End If
            SetProperty(_aplicarDescuento, value)
        End Set
    End Property
    Private _aplicarDescuentoFicha As Boolean?
    Public Property aplicarDescuentoFicha() As Boolean? Implements ILineaConCantidad.aplicarDescuentoFicha
        Get
            Return _aplicarDescuentoFicha
        End Get
        Set(value As Boolean?)
            Dim unused = SetProperty(_aplicarDescuentoFicha, value)
            OnPropertyChanged(NameOf(puedeEditarCantidadOferta))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#401: habilita el control de cantidad oferta. Con oferta YA puesta siempre se puede
    ''' editar (para reducirla o quitarla, que nunca añade beneficio no autorizado — la validación
    ''' del servidor sigue mandando); sin oferta, solo si la ficha del producto admite descuentos.
    ''' </summary>
    Public ReadOnly Property puedeEditarCantidadOferta As Boolean Implements ILineaConCantidad.puedeEditarCantidadOferta
        Get
            ' Nesto#543: un curso no lleva oferta (el precio es el de la modalidad)
            If EsCurso Then Return False
            If tienePicking Then Return False ' Novedad 750
            Return aplicarDescuentoFicha.GetValueOrDefault(False) OrElse cantidadOferta > 0
        End Get
    End Property

    ''' <summary>
    ''' Nesto#370: en el selector compartido enlaza IsEnabled del control de cantidad. Los productos
    ''' normales siempre se pueden seleccionar (solo los regalos bloqueados, en LineaRegalo, no).
    ''' </summary>
    Public ReadOnly Property puedeSeleccionar As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>
    ''' Nesto#370: solo aplica a regalos bloqueados (LineaRegalo). En productos siempre vacío/oculto.
    ''' </summary>
    Public ReadOnly Property textoDesbloqueo As String
        Get
            Return String.Empty
        End Get
    End Property
    Public ReadOnly Property desbloqueoVisible As Visibility
        Get
            Return Visibility.Collapsed
        End Get
    End Property
    Public Property stock As Integer
    Private _cantidadDisponible As Integer
    Public Property cantidadDisponible As Integer
        Get
            Return _cantidadDisponible
        End Get
        Set(value As Integer)
            SetProperty(_cantidadDisponible, value)
            OnPropertyChanged(NameOf(colorStock))
            OnPropertyChanged(NameOf(textoColorStock))
            ' Novedad 1215: también dependen del disponible (al cambiar de almacén se quedaban con el de antes)
            OnPropertyChanged(NameOf(textoUnidadesDisponibles))
            OnPropertyChanged(NameOf(esSobrePedido))
            OnPropertyChanged(NameOf(colorSobrePedido))
            OnPropertyChanged(NameOf(stockTotalTodosAlmacenes))
        End Set
    End Property
    Public Property cantidadPendienteRecibir As Integer
    Public Property StockDisponibleTodosLosAlmacenes As Integer
    Private _stockActualizado As Boolean
    Public Property stockActualizado As Boolean
        Get
            Return _stockActualizado
        End Get
        Set(value As Boolean)
            SetProperty(_stockActualizado, value)
            OnPropertyChanged(NameOf(colorStock))
            OnPropertyChanged(NameOf(textoColorStock))
            ' Novedad 1215: también dependen de si el stock está actualizado
            OnPropertyChanged(NameOf(textoUnidadesDisponibles))
            OnPropertyChanged(NameOf(esSobrePedido))
            OnPropertyChanged(NameOf(colorSobrePedido))
        End Set
    End Property
    Public Property fechaInsercion As DateTime = DateTime.MaxValue
    Private _descuento As Decimal
    Public Property descuento As Decimal
        Get
            Return _descuento
        End Get
        Set(value As Decimal)
            If CambioBloqueadoPorPicking(_descuento <> value, NameOf(descuento)) Then Return
            ' Nesto#462: un 500 % (le sobró un cero al teclear 50) llegaba al servidor y reventaba
            ' con el CHECK de SQL. Fuera de 0-100 % se ignora y la celda vuelve al valor anterior.
            Dim admitido As Decimal = DescuentoAdmitido(value, _descuento)
            If admitido <> value Then
                OnPropertyChanged(NameOf(descuento)) ' que el grid repinte el valor que se queda
                Return
            End If
            SetProperty(_descuento, value)
            OnPropertyChanged(NameOf(baseImponible))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#462: el descuento que se queda en la línea al teclear uno. Entre 0 y 1 (0-100 %) se
    ''' admite; fuera de ese rango se conserva el actual (CK_LinPedidoVta no admite otra cosa y
    ''' un 500 % es siempre un error de tecleo, no una intención).
    ''' </summary>
    Public Shared Function DescuentoAdmitido(tecleado As Decimal, actual As Decimal) As Decimal
        If tecleado < 0D OrElse tecleado > 1D Then
            Return actual
        End If
        Return tecleado
    End Function
    Public Property descuentoProducto As Decimal

    Private _motivoDescuento As String
    ''' <summary>
    ''' 02/12/26: de dónde sale el descuento calculado cuando no es el normal («Descuento por Outlet», «Descuento de la campaña
    ''' …»), para que el vendedor no pida que se lo quiten. Lo trae GET PlantillaVentas/CargarPrecio; solo de pantalla (no se
    ''' guarda ni viaja a la API).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property motivoDescuento As String
        Get
            Return _motivoDescuento
        End Get
        Set(value As String)
            If SetProperty(_motivoDescuento, If(String.IsNullOrWhiteSpace(value), Nothing, value.Trim())) Then
                OnPropertyChanged(NameOf(ayudaMotivoDescuento))
            End If
        End Set
    End Property

    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property ayudaMotivoDescuento As String
        Get
            If esRegaloBienvenida Then
                Return Nesto.Infrastructure.Models.ReglasRegaloPrimerPedido.AyudaMotivo(motivoDescuento) ' NestoAPI#912: este sí se puede quitar
            End If
            Return ControlesUsuario.Models.ProductoDTO.AyudaMotivoDescuento(motivoDescuento)
        End Get
    End Property

    ''' <summary>
    ''' El descuento que debe quedar en la línea cuando el servidor recalcula el descuento del
    ''' producto. Regla: un descuento que ERA el calculado sigue al calculado (si las rebajas se
    ''' acaban, baja con ellas); uno manual por encima del calculado se conserva; uno por debajo
    ''' sube al calculado; sin aplicar descuento, cero.
    '''
    ''' 02/09/26: la plantilla conservaba el 30 % de las rebajas de verano en un borrador
    ''' guardado con ellas activas, y al mandarlo tras borrarlas el servidor lo rechazaba como
    ''' descuento manual no autorizado.
    ''' </summary>
    Public Shared Function DescuentoTrasRecalcular(descuentoActual As Decimal, descuentoProductoAnterior As Decimal,
                                                   descuentoProductoNuevo As Decimal, aplicarDescuento As Boolean) As Decimal
        If Not aplicarDescuento Then
            Return 0
        End If
        If descuentoActual = descuentoProductoAnterior OrElse descuentoActual < descuentoProductoNuevo Then
            Return descuentoProductoNuevo
        End If
        Return descuentoActual
    End Function

    ''' <summary>
    ''' El descuento de esta línea es el que calculó el servidor (no lo tecleó nadie). Es el que
    ''' hay que recalcular al restaurar un borrador, porque puede haber caducado.
    ''' </summary>
    Public ReadOnly Property descuentoEsElCalculado As Boolean
        Get
            Return descuentoProducto <> 0 AndAlso descuento = descuentoProducto
        End Get
    End Property

    Public Property clasificacionMasVendidos As Integer
    ' Nesto#390: notificante para que al cambiar la preferencia de almacenes (toggle) se
    ' refresquen los textos derivados sin recargar la plantilla entera.
    Private _stocks As List(Of StockAlmacenDTO)
    Public Property stocks As List(Of StockAlmacenDTO)
        Get
            Return _stocks
        End Get
        Set(value As List(Of StockAlmacenDTO))
            SetProperty(_stocks, value)
            OnPropertyChanged(NameOf(textoStocksPorAlmacen))
            OnPropertyChanged(NameOf(stockTotalTodosAlmacenes))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#397: ids de LinPedidoVta originales cuando la plantilla está en modo edición de un
    ''' pedido existente (0/Nothing = línea nueva). Permiten que el guardado haga PUT actualizando
    ''' las líneas en vez de recrearlas. En borradores normales quedan a 0 (ignorados).
    ''' </summary>
    Public Property idLineaPedido As Integer
    Public Property idLineaPedidoOferta As Integer?

    ''' <summary>
    ''' Incidencia 1504: los descuentos con los que está grabada la línea de pago del pedido en edición (Nothing en una línea
    ''' nueva, en un pedido nuevo o si no se han podido leer). Si la línea no se toca, el PUT la manda con ellos tal cual.
    ''' Se guarda en el borrador para que, al retomar la modificación, siga igual.
    ''' </summary>
    Public Property descuentosPedido As DescuentosLineaPedido

    ''' <summary>Incidencia 1504: la línea es del pedido en edición y sigue con el precio y el descuento con los que está grabada.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property descuentosPedidoIntactos As Boolean
        Get
            Return idLineaPedido <> 0 AndAlso descuentosPedido IsNot Nothing AndAlso
                descuentosPedido.SiguenIntactos(precio, descuento, aplicarDescuento)
        End Get
    End Property

    ''' <summary>
    ''' Novedad 750: la línea (la de pago o la de oferta) del pedido en edición ya tiene PICKING: está
    ''' preparada en el almacén y no se puede cambiar ni quitar desde la plantilla. Se bloquea al
    ''' cargarla (<see cref="BloquearPorPicking"/>) para avisar en el momento de editarla, en vez de
    ''' fallar al guardar y perder el trabajo. No se serializa: un borrador de disco no la bloquea (lo
    ''' sigue protegiendo ValidarLineasConPicking antes del PUT).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property tienePicking As Boolean
        Get
            Return _tienePicking
        End Get
    End Property
    Private _tienePicking As Boolean

    ''' <summary>Novedad 750: se intentó cambiar una línea con picking; el cambio no se ha hecho.</summary>
    Public Event IntentoCambiarLineaConPicking As EventHandler

    ''' <summary>Novedad 750: deja la línea como está (con los valores ya puestos) y no admite más cambios.</summary>
    Public Sub BloquearPorPicking()
        _tienePicking = True
        OnPropertyChanged(NameOf(tienePicking))
        OnPropertyChanged(NameOf(puedeEditarCantidadOferta))
    End Sub

    ''' <summary>
    ''' Novedad 750: True si el cambio no se admite porque la línea tiene picking. La celda vuelve a
    ''' pintar el valor que se queda y se avisa (el ViewModel lo enseña).
    ''' </summary>
    Private Function CambioBloqueadoPorPicking(cambia As Boolean, propiedad As String) As Boolean
        If Not _tienePicking OrElse Not cambia Then
            Return False
        End If
        OnPropertyChanged(propiedad)
        RaiseEvent IntentoCambiarLineaConPicking(Me, EventArgs.Empty)
        Return True
    End Function
    Private _urlImagen As String
    Public Property urlImagen As String
        Get
            Return _urlImagen
        End Get
        Set(value As String)
            SetProperty(_urlImagen, value)
            OnPropertyChanged(NameOf(imagen))
            OnPropertyChanged(NameOf(imagenVisible))
        End Set
    End Property
    Public ReadOnly Property colorEstado As Brush
        Get
            Dim color As Brush
            If cantidadAbonada >= cantidadVendida Then
                color = Brushes.Red
            ElseIf fechaUltimaVenta < DateAdd(DateInterval.Year, -1, Now) Then
                color = Brushes.Orange
            ElseIf fechaUltimaVenta < DateAdd(DateInterval.Month, -6, Now) AndAlso (cantidadAbonada = 0 OrElse cantidadVendida / cantidadAbonada > 10) Then
                color = Brushes.Yellow
            ElseIf fechaUltimaVenta < DateAdd(DateInterval.Month, -2, Now) AndAlso (cantidadAbonada = 0 OrElse cantidadVendida / cantidadAbonada > 10) Then
                color = Brushes.YellowGreen
            ElseIf Not IsNothing(fechaUltimaVenta) Then
                color = Brushes.Green
            Else
                color = Brushes.Blue
            End If
            If color IsNot Brushes.Green AndAlso estado = 0 Then
                color = Brushes.DarkGreen
            End If
            ' Issue #357: productos a extinguir (estado de producto = 4) en púrpura. Prevalece sobre
            ' el histórico de ventas para que el vendedor no los meta sin ver que van a desaparecer.
            ' Aquí 'estado' es el estado del PRODUCTO (no la línea); 4 = a extinguir.
            If estado = 4 Then
                color = Brushes.Purple
            End If
            Return color
        End Get
    End Property
    Public ReadOnly Property textoUnidadesVendidas As String
        Get
            If cantidadAbonada = 0 And cantidadVendida > 1 Then
                Return String.Format("Vendidas {0} unds.", cantidadVendida)
            ElseIf cantidadAbonada = 0 And cantidadVendida = 1 Then
                Return "Vendida 1 und."
            ElseIf fechaUltimaVenta = DateTime.MinValue Then
                Return ""
            ElseIf (cantidadVendida = 0 AndAlso cantidadAbonada = 0) Then
                Return "Ninguna unidad vendida"
            Else
                Return String.Format("Vendidas {0} unds. (facturadas {1} y abonadas {2}).", cantidadVendida - cantidadAbonada, cantidadVendida, cantidadAbonada)
            End If
        End Get
    End Property
    Public ReadOnly Property textoFechaUltimaVenta As String
        Get
            If IsNothing(fechaUltimaVenta) OrElse fechaUltimaVenta = DateTime.MinValue Then
                Return ""
            Else
                Return fechaUltimaVenta.ToString
            End If
        End Get
    End Property
    Public ReadOnly Property textoNombreProducto As String
        Get
            Dim textoCompleto As String = texto
            If tamanno <> 0 Then
                textoCompleto = textoCompleto.Trim + " " + CType(tamanno, String)
            End If
            If unidadMedida <> "" Then
                textoCompleto = textoCompleto.Trim + " " + unidadMedida
            End If
            Return textoCompleto
        End Get
    End Property
    Public ReadOnly Property colorStock As Brush
        Get
            If Not stockActualizado Then
                Return Brushes.Gray
            End If
            ' Sugerencia 1555: el criterio es común con la pestaña «Kit» de la ficha de producto. Carlos (02/12/26) recuperó el azul
            ' (lo cubre lo pendiente de recibir del proveedor) y el naranja (stock físico comprometido en otros pedidos).
            Return ControlesUsuario.Models.ColorStockDisponible.Calcular(cantidad + cantidadOferta, cantidadDisponible, StockDisponibleTodosLosAlmacenes,
                StockFisicoParaColor, cantidadPendienteRecibir)
        End Get
    End Property

    ''' <summary>Qué significa el color del stock de la línea (tooltip). Vacío sin el stock leído (gris).</summary>
    Public ReadOnly Property textoColorStock As String
        Get
            If Not stockActualizado Then
                Return "Gris: todavía no se ha leído el stock de este producto."
            End If
            Return ControlesUsuario.Models.ColorStockDisponible.Explicacion(cantidad + cantidadOferta, cantidadDisponible, StockDisponibleTodosLosAlmacenes,
                StockFisicoParaColor, cantidadPendienteRecibir)
        End Get
    End Property

    ''' <summary>
    ''' El stock físico que cuenta para el naranja: el mayor entre el de mi almacén y el de todos los almacenes (si viene el desglose).
    ''' </summary>
    Friend ReadOnly Property StockFisicoParaColor As Integer
        Get
            Dim total As Integer = If(stocks Is Nothing OrElse stocks.Count = 0, 0, stocks.Where(Function(s) s IsNot Nothing).Sum(Function(s) s.stock))
            Return Math.Max(stock, total)
        End Get
    End Property
    Public ReadOnly Property imagenVisible As Visibility
        Get
            OnPropertyChanged(NameOf(clasificacionVisible))
            'Return Visibility.Visible
            If urlImagen = "" Then
                Return Visibility.Collapsed
            Else
                Return Visibility.Visible
            End If
        End Get
    End Property
    Public ReadOnly Property clasificacionVisible As Visibility
        Get
            'Return Visibility.Visible
            If urlImagen = "" Then
                Return Visibility.Visible
            Else
                Return Visibility.Collapsed
            End If
        End Get
    End Property
    Public ReadOnly Property imagen As BitmapImage
        Get
            If Not IsNothing(urlImagen) Then
                Return New BitmapImage(New Uri(urlImagen, UriKind.Absolute))
            Else
                Return Nothing
            End If
        End Get
    End Property
    Public ReadOnly Property esSobrePedido As Boolean
        Get
            Return Not (Me.estado = 0 OrElse
                (stockActualizado AndAlso cantidadDisponible >= cantidad + cantidadOferta))
        End Get
    End Property
    Public ReadOnly Property colorSobrePedido As Brush
        Get
            If Not stockActualizado Then
                Return Brushes.LightGray
            End If
            If esSobrePedido Then
                Return Brushes.Yellow
            Else
                Return Brushes.White
            End If
        End Get
    End Property
    Public ReadOnly Property precioHabilitado As Boolean
        Get
            ' Nesto#543: el precio de un curso es el importe de la modalidad y lo fija la API
            If EsCurso Then Return False
            Return aplicarDescuento OrElse subGrupo = "Productos depilación ceras"
        End Get
    End Property
    Public ReadOnly Property baseImponible As Decimal
        Get
            ' Cálculo coherente con GestorPedidosVenta.CalcularImportesLinea (Issue #242/#243)
            ' Bruto = Cantidad * Precio (sin redondear)
            ' ImporteDto = ROUND(Bruto * Descuento, 2)
            ' BaseImponible = ROUND(Bruto, 2) - ImporteDto
            Dim bruto As Decimal = cantidad * precio
            Dim importeDescuento As Decimal = Math.Round(bruto * descuento, 2, MidpointRounding.AwayFromZero)
            Return Math.Round(bruto, 2, MidpointRounding.AwayFromZero) - importeDescuento
        End Get
    End Property

    ''' <summary>
    ''' Nesto#371: base imponible que aporta la unidad de oferta cuando se personaliza (precio/dto en
    ''' vez de ir gratis). 0 si la oferta va gratis. Se calcula igual que la base de la línea cobrada,
    ''' para que los totales del pedido (base, total, portes, bonificable) la tengan en cuenta.
    ''' </summary>
    Public ReadOnly Property baseImponibleOferta As Decimal
        Get
            If Not personalizarOferta OrElse cantidadOferta <= 0 Then Return 0
            Dim bruto As Decimal = cantidadOferta * precioOferta
            Dim importeDescuento As Decimal = Math.Round(bruto * descuentoOferta, 2, MidpointRounding.AwayFromZero)
            Return Math.Round(bruto, 2, MidpointRounding.AwayFromZero) - importeDescuento
        End Get
    End Property
    Public ReadOnly Property textoUnidadesDisponibles As String
        Get
            Dim cantidadMenor As Integer = If(Not stockActualizado OrElse cantidadDisponible <= StockDisponibleTodosLosAlmacenes, cantidadDisponible, StockDisponibleTodosLosAlmacenes)
            If cantidadMenor = 0 Then
                Return String.Empty
            ElseIf cantidadMenor < 0 Then
                Return String.Format("Falta stock ({0} und.)", -cantidadMenor)
            ElseIf cantidadMenor = 1 Then
                Return "Solo 1 und. disponible"
            Else
                Return String.Format("{0} und. disponibles", cantidadMenor)
            End If
        End Get
    End Property
    Public ReadOnly Property textoStocksPorAlmacen As String
        Get
            If stocks Is Nothing OrElse stocks.Count = 0 Then
                Return String.Empty
            End If
            Return String.Join(" | ", stocks.Select(Function(s) $"{s.almacen}:{s.cantidadDisponible}"))
        End Get
    End Property
    Public ReadOnly Property stockTotalTodosAlmacenes As Integer
        Get
            If stocks Is Nothing OrElse stocks.Count = 0 Then
                Return cantidadDisponible
            End If
            Return stocks.Sum(Function(s) s.cantidadDisponible)
        End Get
    End Property

    Public Property esLineaPortes As Boolean = False

    ''' <summary>
    ''' Nesto#543 / NestoAPI#691: el producto es un curso o evento (grupo CUR, ficticio). Lo marca la búsqueda de la
    ''' plantilla. Al meterlo se elige evento y modalidad, el precio queda bloqueado y el pedido pasa a prepago.
    ''' Los cursos van en un pedido aparte (serie CV): su importe no suma para nada del pedido de productos.
    ''' </summary>
    Private _esCurso As Boolean
    Public Property EsCurso As Boolean
        Get
            Return _esCurso
        End Get
        Set(value As Boolean)
            If SetProperty(_esCurso, value) Then
                OnPropertyChanged(NameOf(precioHabilitado))
                OnPropertyChanged(NameOf(puedeEditarCantidadOferta))
            End If
        End Set
    End Property

    ''' <summary>Nesto#543: el evento elegido para el curso (Nothing hasta que se elige).</summary>
    Public Property EventoId As Integer?

    ''' <summary>Nesto#543: la modalidad elegida («Reembolsable», «NoReembolsable» o «Gratuita»).</summary>
    Public Property ModalidadEvento As String

    ''' <summary>Nesto#543: lo que se ve en la línea: fecha, tienda, formato y modalidad.</summary>
    Private _textoEvento As String
    Public Property TextoEvento As String
        Get
            Return _textoEvento
        End Get
        Set(value As String)
            If SetProperty(_textoEvento, value) Then
                OnPropertyChanged(NameOf(TextoEventoOFormacion))
            End If
        End Set
    End Property

    ''' <summary>
    ''' Incidencia 1398 (Pilar, 20/11/26): el producto es una referencia de FORMACIÓN sin evento (p. ej. 90324). La marca la
    ''' búsqueda de la plantilla (campo aditivo «EsFormacion» de la API; falso si no viene). A diferencia de los cursos (EsCurso),
    ''' se mete como una línea normal (cantidad, precio y descuento, sin evento ni modalidad); al guardar, la API la separa sola en un
    ''' pedido aparte de la serie CV.
    ''' </summary>
    Private _esFormacion As Boolean
    Public Property EsFormacion As Boolean
        Get
            Return _esFormacion
        End Get
        Set(value As Boolean)
            If SetProperty(_esFormacion, value) Then
                OnPropertyChanged(NameOf(TextoEventoOFormacion))
            End If
        End Set
    End Property

    Public Const ETIQUETA_FORMACION As String = "Formación"

    ''' <summary>Incidencia 1398: la columna «Evento» de la línea: el evento del curso o, en una de formación, «Formación».</summary>
    Public ReadOnly Property TextoEventoOFormacion As String
        Get
            If Not String.IsNullOrWhiteSpace(_textoEvento) Then
                Return _textoEvento
            End If
            Return If(EsFormacion, ETIQUETA_FORMACION, _textoEvento)
        End Get
    End Property

    ''' <summary>Nesto#543: el curso ya tiene evento y modalidad.</summary>
    Public ReadOnly Property TieneEventoElegido As Boolean
        Get
            Return EventoId.HasValue AndAlso Not String.IsNullOrWhiteSpace(ModalidadEvento)
        End Get
    End Property

    ' Issue #159: marca la línea "virtual" de comisión contra reembolso (análoga a esLineaPortes).
    Public Property esLineaReembolso As Boolean = False

    ' NestoAPI#593 (c5): la línea «virtual» del cheque regalo en el resumen del pedido (la de verdad la pone el servidor).
    Public Property esLineaChequeRegalo As Boolean = False

    ' Nesto#518: la línea «virtual» del cupón de descuento en el resumen del pedido (la de verdad, con el código, la manda PrepararPedido).
    Public Property esLineaCupon As Boolean = False

    ''' <summary>
    ''' NestoAPI#912 (Carlos 03/12/26): la línea la ha propuesto la plantilla como regalo de bienvenida del primer pedido del
    ''' cliente. Solo de pantalla: el recálculo del precio le conserva el motivo y el 100 % (ver PlantillaVentaViewModel).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property esRegaloBienvenida As Boolean

    Private _avisoRegaloBienvenida As String
    ''' <summary>NestoAPI#912: el aviso de stock del regalo de bienvenida (solo si no hay); Nothing en lo demás.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public Property avisoRegaloBienvenida As String
        Get
            Return _avisoRegaloBienvenida
        End Get
        Set(value As String)
            SetProperty(_avisoRegaloBienvenida, If(String.IsNullOrWhiteSpace(value), Nothing, value.Trim()))
        End Set
    End Property

    Public Function Contains(filtro As String) As Boolean Implements IFiltrableItem.Contains
        Return (Not IsNothing(producto) AndAlso producto.ToLower.Contains(filtro)) OrElse
                (Not IsNothing(texto) AndAlso texto.ToLower.Contains(filtro)) OrElse
                (Not IsNothing(familia) AndAlso familia.ToLower.Contains(filtro)) OrElse
                (Not IsNothing(subGrupo) AndAlso subGrupo.ToLower.Contains(filtro)) OrElse
                (Not IsNothing(codigoBarras) AndAlso codigoBarras.ToLower.Contains(filtro))
    End Function
End Class

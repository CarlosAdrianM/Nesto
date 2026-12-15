Imports Nesto.Models

''' <summary>
''' Sugerencia 1686 (María José, pedido 933217, transferencia con «Entrada y 30 días», 450 €): en la pestaña Pago, con unos plazos con
''' entrada (<see cref="DatosTransferenciaPedido.TienePlazosConEntrada"/>), el importe propuesto de «Mandar enlace pago» es solo la
''' entrada (con cualquier forma de pago), sigue siendo editable y al lado pone «Entrada de 450,00 €». La entrada la calcula la API
''' (GET PedidosVenta/{empresa}/{numero}/DatosTransferencia: Importe, TieneEntrada e ImporteTotal); con la API anterior, si falla, con
''' el pedido sin guardar o con la forma o los plazos de pago cambiados sin guardar, el total como siempre. Lo que el usuario haya
''' escrito a mano no se pisa al recalcular (solo al cargar otro pedido).
''' </summary>
Partial Public Class DetallePedidoViewModel

    ''' <summary>El último importe que ha propuesto la pantalla (Nothing = ninguno): si el de la caja es otro, lo ha escrito el usuario.</summary>
    Private _importeCobroPropuesto As Decimal?
    ''' <summary>Cada petición de la entrada lleva su número: una respuesta vieja (otro pedido, otro recálculo) se descarta.</summary>
    Private _peticionEntradaCobro As Integer

    Private _textoEntradaCobro As String
    ''' <summary>«Entrada de 450,00 €» cuando el importe propuesto es la entrada; Nothing si no.</summary>
    Public Property TextoEntradaCobro As String
        Get
            Return _textoEntradaCobro
        End Get
        Private Set(value As String)
            If SetProperty(_textoEntradaCobro, value) Then
                OnPropertyChanged(NameOf(HayEntradaCobro))
            End If
        End Set
    End Property

    Public ReadOnly Property HayEntradaCobro As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(TextoEntradaCobro)
        End Get
    End Property

    ''' <summary>El usuario ha cambiado a mano el importe del enlace (no es el último que se propuso).</summary>
    Friend ReadOnly Property ImporteCobroCambiadoAMano As Boolean
        Get
            Return _importeCobroPropuesto.HasValue AndAlso CobroTarjetaImporte <> _importeCobroPropuesto.Value
        End Get
    End Property

    ''' <summary>La forma o los plazos de pago en pantalla no son los guardados (sin foto del guardado, no se sabe: False).</summary>
    Friend ReadOnly Property FormaOPlazosPagoSinGuardar As Boolean
        Get
            If pedido Is Nothing OrElse _snapshotPedidoGuardado Is Nothing Then
                Return False
            End If
            Return Not String.Equals(pedido.formaPago?.Trim(), _snapshotPedidoGuardado.formaPago?.Trim(), StringComparison.OrdinalIgnoreCase) OrElse
                   Not String.Equals(pedido.plazosPago?.Trim(), _snapshotPedidoGuardado.plazosPago?.Trim(), StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    ''' <summary>
    ''' Pone el importe propuesto (y lo recuerda para saber luego si el usuario lo ha cambiado). El total va por el setter de
    ''' siempre; la entrada no, porque ese setter pone su importe como total de los efectos del pedido (ListaEfectos.ImporteTotal
    ''' cuadra el último efecto) y la entrada no es el total del pedido.
    ''' </summary>
    Friend Sub FijarImporteCobroPropuesto(importe As Decimal, Optional esLaEntrada As Boolean = False)
        _peticionEntradaCobro += 1
        TextoEntradaCobro = Nothing
        _importeCobroPropuesto = importe
        If Not esLaEntrada Then
            CobroTarjetaImporte = importe
            Return
        End If
        If SetProperty(_cobroTarjetaImporte, importe, NameOf(CobroTarjetaImporte)) Then
            EnviarCobroTarjetaCommand?.NotifyCanExecuteChanged()
        End If
    End Sub

    ''' <summary>
    ''' Propone el importe del enlace: el total y, si los plazos guardados tienen entrada, la entrada que dice la API. Con
    ''' <paramref name="forzar"/> (otro pedido en pantalla) siempre; si no, solo si el usuario no lo ha cambiado a mano.
    ''' </summary>
    Friend Function ProponerImporteCobroAsync(Optional forzar As Boolean = False) As Task
        If pedido Is Nothing OrElse (Not forzar AndAlso ImporteCobroCambiadoAMano) Then
            Return Task.CompletedTask
        End If
        FijarImporteCobroPropuesto(pedido.Total)
        If pedido.numero <= 0 OrElse FormaOPlazosPagoSinGuardar OrElse
            Not DatosTransferenciaPedido.TienePlazosConEntrada(PlazoPagoCompleto, pedido.plazosPago) Then
            Return Task.CompletedTask
        End If
        Return LeerEntradaCobroAsync(_peticionEntradaCobro, pedido.empresa, pedido.numero)
    End Function

    Private Async Function LeerEntradaCobroAsync(peticion As Integer, empresa As String, numero As Integer) As Task
        Dim datos As DatosTransferenciaPedidoModel
        Try
            datos = Await servicio.LeerDatosTransferencia(empresa, numero)
        Catch
            Return ' si falla, el total como siempre
        End Try
        If peticion <> _peticionEntradaCobro OrElse pedido Is Nothing OrElse pedido.numero <> numero OrElse ImporteCobroCambiadoAMano Then
            Return ' otro pedido, otro recálculo o ya lo ha cambiado el usuario
        End If
        ' GetValueOrDefault: en VB, «Nothing <> True» es Nothing y el If lo tomaría como «no salir»
        If datos Is Nothing OrElse Not datos.TieneEntrada.GetValueOrDefault() OrElse datos.Importe <= 0 Then
            Return ' API anterior (sin TieneEntrada) o sin entrada: el total
        End If
        Dim total As Decimal = If(datos.ImporteTotal.GetValueOrDefault() > 0, datos.ImporteTotal.Value, pedido.Total)
        FijarImporteCobroPropuesto(datos.Importe, esLaEntrada:=True)
        TextoEntradaCobro = DatosTransferenciaPedido.TextoEntrada(total)
    End Function

    ''' <summary>El ToolTip de «Copiar datos transferencia»: con el pedido sin guardar dice por qué está deshabilitado.</summary>
    Public ReadOnly Property ToolTipCopiarDatosTransferencia As String
        Get
            If pedido IsNot Nothing AndAlso pedido.numero <= 0 Then
                Return DatosTransferenciaPedido.GUARDE_ANTES_NUEVO
            End If
            Return "Copia al portapapeles el IBAN, el beneficiario, el concepto y el importe para que el cliente haga la transferencia"
        End Get
    End Property
End Class

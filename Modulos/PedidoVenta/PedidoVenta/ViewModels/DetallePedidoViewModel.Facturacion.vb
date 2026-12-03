Imports System.Globalization
Imports CommunityToolkit.Mvvm.Input
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Infrastructure.Shared
Imports Nesto.Models
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.PedidoVentaModel

''' <summary>
''' Carlos 01/12/26 (el fin de mes de noviembre salió mal y Dirección y Facturación no entendían los mensajes):
''' - Los 60 días (Ley 3/2004) al «Crear factura» y «Crear albarán y factura»: se manda PlazoLegalAceptado = False; si la API
'''   contesta 409 PLAZO_LEGAL_SIN_ACEPTAR, se enseña su texto y se pregunta (No por defecto); con «Sí» se repite con True.
''' - Antes de «Crear factura», qué va a entrar y qué se queda (Nesto#658), con lo que ya tiene cargado el detalle.
''' - «Facturar lo servido» (menú «Más» de la botonera): ensayo, ventana con lo que entra y lo que se queda, y factura.
''' </summary>
Partial Public Class DetallePedidoViewModel

    Public Const TITULO_PLAZO_LEGAL As String = "Plazo legal de pago (60 días)"
    Public Const PREGUNTA_PLAZO_LEGAL As String = "¿Facturar de todos modos? Se avisará a Administración."
    Public Const TITULO_FACTURAR_LO_SERVIDO As String = "Facturar lo servido"

    Private Shared ReadOnly ES As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

#Region "Plazo legal de 60 días al crear la factura del pedido"
    ''' <summary>
    ''' Crea la factura del pedido con PlazoLegalAceptado = False. Si supera los 60 días, enseña el texto de la API y pregunta
    ''' (No por defecto): con «Sí» repite con True; con «No» devuelve Nothing (no se ha facturado). Los demás errores, se lanzan.
    ''' </summary>
    Friend Async Function CrearFacturaConPlazoLegalAsync(empresa As String, numero As Integer) As Task(Of CrearFacturaResponseDTO)
        Dim sinAceptar As ErrorApiFacturacionException = Nothing
        Try
            Return Await servicio.CrearFacturaVenta(empresa, numero, False)
        Catch ex As ErrorApiFacturacionException When ex.EsPlazoLegalSinAceptar
            sinAceptar = ex
        End Try
        If Not PreguntarPlazoLegal(sinAceptar) Then
            Return Nothing
        End If
        Return Await servicio.CrearFacturaVenta(empresa, numero, True)
    End Function

    ''' <summary>El texto del 409 de los 60 días y la pregunta. True = facturar de todos modos.</summary>
    Friend Function PreguntarPlazoLegal(ex As ErrorApiFacturacionException) As Boolean
        Return dialogService.ShowConfirmationAnswer(TITULO_PLAZO_LEGAL, TextoPreguntaPlazoLegal(ex), porDefectoNo:=True)
    End Function

    Friend Shared Function TextoPreguntaPlazoLegal(ex As ErrorApiFacturacionException) As String
        Dim texto As String = If(Not String.IsNullOrWhiteSpace(ex?.PlazoLegal?.Texto), ex.PlazoLegal.Texto, ex?.TextoApi)
        Return If(String.IsNullOrWhiteSpace(texto), String.Empty, texto.Trim() & vbCrLf & vbCrLf) & PREGUNTA_PLAZO_LEGAL
    End Function

    ''' <summary>
    ''' Nesto#658 / NestoAPI#915: el texto que se enseña cuando la API no factura. El de «Al completar el pedido» con líneas sin
    ''' albarán (y el de la P.O.) ya viene redactado para el usuario: tal cual, sin nada delante. El resto, como siempre.
    ''' </summary>
    Friend Shared Function TextoErrorCrearFactura(ex As Exception) As String
        Dim errorApi = TryCast(ex, ErrorApiFacturacionException)
        If errorApi IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(errorApi.Codigo) AndAlso
            (String.Equals(errorApi.Codigo, ErrorApiFacturacionException.CODIGO_AL_COMPLETAR_CON_PENDIENTES, StringComparison.OrdinalIgnoreCase) OrElse
             String.Equals(errorApi.Codigo, ErrorApiFacturacionException.CODIGO_PO_NO_ENTERA, StringComparison.OrdinalIgnoreCase)) Then
            Return errorApi.TextoApi
        End If
        Return $"No se ha podido crear la factura:{vbCrLf} {ex?.Message}"
    End Function

    ''' <summary>Lo mismo dentro de «El albarán X se creó, pero la factura NO…»: el texto redactado de la API sin el código delante.</summary>
    Friend Shared Function TextoErrorFacturaTrasAlbaran(ex As Exception) As String
        Dim errorApi = TryCast(ex, ErrorApiFacturacionException)
        Return If(errorApi IsNot Nothing, errorApi.TextoApi, ex?.Message)
    End Function
#End Region

#Region "Nesto#658: antes de facturar, qué va a entrar"
    ''' <summary>
    ''' Nesto#658 (pedido 931867): la confirmación de «Crear factura» dice qué entra (lo que está en albarán) y, si hay líneas sin
    ''' servir, que se quedan fuera. Con lo que el detalle ya tiene cargado (sin llamada nueva). Las líneas de texto no cuentan.
    ''' </summary>
    Friend Shared Function TextoConfirmacionCrearFactura(lineas As IEnumerable(Of LineaPedidoVentaDTO)) As String
        Dim conImporte As List(Of LineaPedidoVentaDTO) = If(lineas, Enumerable.Empty(Of LineaPedidoVentaDTO)()).
            Where(Function(l) l IsNot Nothing AndAlso Not (l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 0)).ToList()
        Dim entran As List(Of LineaPedidoVentaDTO) = conImporte.Where(Function(l) l.estado = Constantes.LineasPedido.ESTADO_ALBARAN).ToList()
        Dim quedan As Integer = conImporte.Where(Function(l) l.estado >= Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE AndAlso
                                                    l.estado < Constantes.LineasPedido.ESTADO_ALBARAN).Count()
        Dim albaranes As Integer = entran.Where(Function(l) l.Albaran.HasValue AndAlso l.Albaran.Value > 0).
            Select(Function(l) l.Albaran.Value).Distinct().Count()
        Dim importe As Decimal = entran.Sum(Function(l) l.Total)
        Dim texto As String = $"Se facturarán {Plural(entran.Count, "línea", "líneas")}"
        If albaranes > 0 Then
            texto &= $" de {Plural(albaranes, "albarán", "albaranes")}"
        End If
        texto &= $" ({importe.ToString("C", ES)})."
        If quedan > 0 Then
            texto &= $" {If(quedan = 1, "Queda 1 línea sin servir que no entra", $"Quedan {quedan} líneas sin servir que no entran")} en esta factura."
        End If
        Return texto & vbCrLf & vbCrLf & "¿Desea crear la factura del pedido?"
    End Function

    ''' <summary>
    ''' Nesto#658 (comentario de Carlos del 30/11/26): «Crear albarán y factura» también dice qué hace, distinto de «Crear factura».
    ''' Al albarán van las líneas en curso con fecha de entrega hasta hoy (lo que elige prdCrearAlbaránVta); a la factura, esas y
    ''' las que ya estaban en albarán; las pendientes o con fecha posterior se quedan fuera. Con lo cargado, sin llamada nueva.
    ''' </summary>
    Friend Shared Function TextoConfirmacionCrearAlbaranYFactura(lineas As IEnumerable(Of LineaPedidoVentaDTO), hoy As Date) As String
        Dim conImporte As List(Of LineaPedidoVentaDTO) = If(lineas, Enumerable.Empty(Of LineaPedidoVentaDTO)()).
            Where(Function(l) l IsNot Nothing AndAlso Not (l.tipoLinea.HasValue AndAlso l.tipoLinea.Value = 0)).ToList()
        Dim alAlbaran As List(Of LineaPedidoVentaDTO) = conImporte.Where(Function(l) l.estado = Constantes.LineasPedido.ESTADO_LINEA_EN_CURSO AndAlso
                                                                           l.fechaEntrega.Date <= hoy.Date).ToList()
        Dim yaEnAlbaran As List(Of LineaPedidoVentaDTO) = conImporte.Where(Function(l) l.estado = Constantes.LineasPedido.ESTADO_ALBARAN).ToList()
        Dim quedan As Integer = conImporte.Where(Function(l) l.estado >= Constantes.LineasPedido.ESTADO_LINEA_PENDIENTE AndAlso
                                                    l.estado < Constantes.LineasPedido.ESTADO_ALBARAN).Count() - alAlbaran.Count
        Dim enFactura As Integer = alAlbaran.Count + yaEnAlbaran.Count
        Dim importe As Decimal = alAlbaran.Sum(Function(l) l.Total) + yaEnAlbaran.Sum(Function(l) l.Total)
        Dim texto As String = $"Primero se creará el albarán de {Plural(alAlbaran.Count, "línea en curso", "líneas en curso")} y después la factura " &
            $"de {Plural(enFactura, "línea", "líneas")} ({importe.ToString("C", ES)})"
        If yaEnAlbaran.Count > 0 Then
            texto &= $", con {If(yaEnAlbaran.Count = 1, "1 que ya estaba", $"{yaEnAlbaran.Count} que ya estaban")} en albarán"
        End If
        texto &= "."
        If quedan > 0 Then
            texto &= $" {If(quedan = 1, "Queda 1 línea pendiente o con fecha de entrega posterior que no entra",
                                    $"Quedan {quedan} líneas pendientes o con fecha de entrega posterior que no entran")} en esta factura."
        End If
        Return texto & vbCrLf & vbCrLf & "¿Desea crear el albarán y la factura del pedido?"
    End Function

    Private Shared Function Plural(n As Integer, singular As String, varios As String) As String
        Return $"{n} {If(n = 1, singular, varios)}"
    End Function
#End Region

#Region "Facturar lo servido"
    Public Property FacturarLoServidoCommand As AsyncRelayCommand

    Private _permisoFacturarLoServido As Boolean
    ''' <summary>Parámetro de usuario PermitirFacturarLoServido = 1 (la API lo vuelve a mirar: 403). Friend para los tests.</summary>
    Friend Property PermisoFacturarLoServido As Boolean
        Get
            Return _permisoFacturarLoServido
        End Get
        Set(value As Boolean)
            If _permisoFacturarLoServido <> value Then
                _permisoFacturarLoServido = value
                NotificarFacturarLoServido()
            End If
        End Set
    End Property

    Private _facturandoLoServido As Boolean

    ''' <summary>Se ve con el permiso y si el pedido tiene algo en albarán sin facturar (y no es una nota de entrega).</summary>
    Public ReadOnly Property PuedeFacturarLoServido As Boolean
        Get
            Return PermisoFacturarLoServido AndAlso pedido IsNot Nothing AndAlso Not pedido.notaEntrega AndAlso
                pedido.Lineas IsNot Nothing AndAlso pedido.Lineas.Any(Function(l) l.estado = Constantes.LineasPedido.ESTADO_ALBARAN)
        End Get
    End Property

    Private Sub InicializarFacturarLoServido()
        FacturarLoServidoCommand = New AsyncRelayCommand(AddressOf FacturarLoServidoAsync, Function() PuedeFacturarLoServido AndAlso Not _facturandoLoServido)
    End Sub

    Friend Sub NotificarFacturarLoServido()
        OnPropertyChanged(NameOf(PuedeFacturarLoServido))
        FacturarLoServidoCommand?.NotifyCanExecuteChanged()
    End Sub

    ''' <summary>Lee el permiso (sin fila, otro valor o sin red: no se ve, sin avisos).</summary>
    Friend Async Function CargarPermisoFacturarLoServidoAsync() As Task
        Try
            Dim valor As String = Await configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.PermitirFacturarLoServido)
            PermisoFacturarLoServido = Parametros.EsSi(valor)
        Catch
            PermisoFacturarLoServido = False
        End Try
    End Function

    ''' <summary>
    ''' «Facturar lo servido»: ensayo, la ventana con lo que entra y lo que se queda (y el plazo legal) y, con «Facturar», la factura
    ''' (PlazoLegalAceptado = True solo si supera y el usuario lo ha aceptado; si no, False, para que un cambio entre el ensayo y la
    ''' factura dé el 409 y se pregunte). Después recarga el pedido y hace lo mismo que «Crear factura» al terminar. Una cada vez.
    ''' </summary>
    Friend Async Function FacturarLoServidoAsync() As Task
        If _facturandoLoServido OrElse pedido Is Nothing OrElse pedido.numero <= 0 Then
            Return
        End If
        _facturandoLoServido = True
        NotificarFacturarLoServido()
        Try
            If Not Await VerificarYGuardarCambiosPendientes() Then
                Return
            End If
            Dim empresa As String = pedido.empresa?.Trim()
            Dim numero As Integer = pedido.numero
            Dim cliente As String = pedido.cliente
            Dim contacto As String = pedido.contacto

            Dim ensayo As FacturarLoServidoDTO = Nothing
            Dim fallo As Exception = Nothing
            Try
                ensayo = Await servicio.FacturarLoServido(New FacturarLoServidoRequestDTO With {.Empresa = empresa, .Pedido = numero, .Ensayo = True})
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing OrElse ensayo Is Nothing Then
                dialogService.ShowError(TextoErrorApi(fallo, "No se ha podido preparar la factura de lo servido."))
                Return
            End If

            Dim respuesta As ResultadoDialogo = Await dialogService.ShowDialogAsync(FacturarLoServidoDialogViewModel.NOMBRE, New ParametrosDialogo From {
                {FacturarLoServidoDialogViewModel.PARAMETRO_ENSAYO, ensayo}
            })
            If respuesta Is Nothing OrElse respuesta.Result <> ResultadoBoton.OK OrElse Not ensayo.SePuedeFacturar Then
                Return
            End If
            Dim aceptado As Boolean = FacturarLoServidoDialogViewModel.LeerPlazoLegalAceptado(respuesta)

            Dim resultado As FacturarLoServidoDTO = Nothing
            Try
                resultado = Await FacturarLoServidoConPlazoLegalAsync(empresa, numero, aceptado)
            Catch ex As Exception
                fallo = ex
            End Try
            If fallo IsNot Nothing Then
                dialogService.ShowError(TextoErrorApi(fallo, "No se ha podido facturar lo servido."))
                If pedido IsNot Nothing AndAlso pedido.numero = numero Then
                    Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresa, .numero = numero})
                End If
                Return
            End If
            If resultado Is Nothing Then
                Return ' no ha aceptado los 60 días: no se ha facturado nada
            End If

            Dim empresaFactura As String = If(String.IsNullOrWhiteSpace(resultado.EmpresaFactura), empresa, resultado.EmpresaFactura.Trim())
            Await CargarPedidoAsync(New ResumenPedido With {.empresa = empresaFactura, .numero = numero})
            dialogService.ShowNotification(TITULO_FACTURAR_LO_SERVIDO,
                $"Factura {resultado.NumeroFactura} creada con lo servido del pedido {numero}." &
                If(resultado.LineasPendientes IsNot Nothing AndAlso resultado.LineasPendientes.Any(),
                   $" Lo que queda sigue en el pedido ({resultado.ModoFacturacion}).", String.Empty))
            Await TrasCrearFacturaAsync(New CrearFacturaResponseDTO With {
                .NumeroFactura = resultado.NumeroFactura,
                .Empresa = empresaFactura,
                .NumeroPedido = numero,
                .Avisos = If(resultado.Avisos, New List(Of String)),
                .PlazoLegal = resultado.PlazoLegal
            }, cliente, contacto)
        Finally
            _facturandoLoServido = False
            NotificarFacturarLoServido()
            CrearFacturaVentaCommand?.NotifyCanExecuteChanged()
            CrearAlbaranYFacturaVentaCommand?.NotifyCanExecuteChanged()
        End Try
    End Function

    ''' <summary>La factura de lo servido; si vuelve el 409 de los 60 días (cambió algo desde el ensayo), se pregunta como en «Crear factura».</summary>
    Private Async Function FacturarLoServidoConPlazoLegalAsync(empresa As String, numero As Integer, aceptado As Boolean) As Task(Of FacturarLoServidoDTO)
        Dim sinAceptar As ErrorApiFacturacionException = Nothing
        Try
            Return Await servicio.FacturarLoServido(New FacturarLoServidoRequestDTO With {
                .Empresa = empresa, .Pedido = numero, .Ensayo = False, .PlazoLegalAceptado = aceptado})
        Catch ex As ErrorApiFacturacionException When ex.EsPlazoLegalSinAceptar
            sinAceptar = ex
        End Try
        If Not PreguntarPlazoLegal(sinAceptar) Then
            Return Nothing
        End If
        Return Await servicio.FacturarLoServido(New FacturarLoServidoRequestDTO With {
            .Empresa = empresa, .Pedido = numero, .Ensayo = False, .PlazoLegalAceptado = True})
    End Function

    ''' <summary>El texto de la API tal cual (sin el código delante); si no es de la API, el mensaje con lo que se hacía.</summary>
    Friend Shared Function TextoErrorApi(ex As Exception, queSeHacia As String) As String
        Dim errorApi = TryCast(ex, ErrorApiFacturacionException)
        If errorApi IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(errorApi.TextoApi) Then
            Return errorApi.TextoApi
        End If
        Return If(ex Is Nothing, queSeHacia, $"{queSeHacia}{vbCrLf}{ex.Message}")
    End Function
#End Region
End Class

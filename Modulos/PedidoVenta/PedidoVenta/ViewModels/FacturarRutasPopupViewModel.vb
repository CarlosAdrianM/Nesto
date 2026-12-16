Imports System.Collections.ObjectModel
Imports System.Net.Http
Imports ControlesUsuario.Dialogs
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Modulos.PedidoVenta.Models.Facturas
Imports Nesto.Modulos.PedidoVenta.Services
Imports Newtonsoft.Json
Imports CommunityToolkit.Mvvm.Input

''' <summary>
''' ViewModel para el popup de facturación de rutas
''' </summary>
Public Class FacturarRutasPopupViewModel
    Inherits DialogoNestoBase

    Private ReadOnly configuracion As IConfiguracion
    Private ReadOnly dialogService As IServicioDialogos
    Private ReadOnly servicioFacturacion As IServicioFacturacionRutas
    Private ReadOnly servicioImpresion As IServicioImpresionDocumentos
    Private ReadOnly resolutorReembolsos As ResolutorReembolsosDesfasados

#Region "Constructor"

    Public Sub New(configuracion As IConfiguracion, dialogService As IServicioDialogos, servicioFacturacion As IServicioFacturacionRutas, servicioImpresion As IServicioImpresionDocumentos,
                   servicioReembolsos As IServicioReembolsoEnvios)
        System.Diagnostics.Debug.WriteLine("=== FacturarRutasPopupViewModel.New() EJECUTADO ===")

        Me.configuracion = configuracion
        Me.dialogService = dialogService
        Me.servicioFacturacion = servicioFacturacion
        Me.servicioImpresion = servicioImpresion
        ' Nesto#615: el mismo núcleo que FacturadorPedido (Agencias y detalle del pedido).
        resolutorReembolsos = New ResolutorReembolsosDesfasados(servicioReembolsos, dialogService)

        ' Inicializar comandos
        VerResumenCommand = New RelayCommand(AddressOf VerResumen, AddressOf CanVerResumen)
        FacturarCommand = New RelayCommand(AddressOf FacturarRutas, AddressOf CanFacturar)
        CancelarCommand = New RelayCommand(AddressOf Cancelar)

        ' Inicializar colección vacía
        TiposRutaDisponibles = New ObservableCollection(Of TipoRutaInfoDTO)()

        Title = "Facturar Rutas"

        System.Diagnostics.Debug.WriteLine("=== FacturarRutasPopupViewModel constructor completado ===")
    End Sub

#End Region

#Region "IDialogoNesto"

    Public Overrides Async Sub OnDialogOpened(parameters As ParametrosDialogo)
        System.Diagnostics.Debug.WriteLine("=== OnDialogOpened EJECUTADO ===")
        System.Diagnostics.Debug.WriteLine($"Parameters is Nothing: {parameters Is Nothing}")

        ' Cargar tipos de ruta desde la API
        Await CargarTiposRuta()

        System.Diagnostics.Debug.WriteLine("=== OnDialogOpened COMPLETADO ===")
    End Sub

    Public Overrides Function CanCloseDialog() As Boolean
        Return Not EstaProcesando
    End Function

#End Region

#Region "Metodos Privados"

    ''' <summary>
    ''' Carga los tipos de ruta disponibles desde la API
    ''' </summary>
    Private Async Function CargarTiposRuta() As Task
        Try
            System.Diagnostics.Debug.WriteLine("=== CargarTiposRuta INICIO ===")

            ' Usar el servicio de facturación que maneja la autenticación
            Dim tipos = Await servicioFacturacion.ObtenerTiposRuta()
            System.Diagnostics.Debug.WriteLine($"Tipos de ruta obtenidos: {If(tipos Is Nothing, 0, tipos.Count)}")

            TiposRutaDisponibles.Clear()
            For Each tipo In tipos
                System.Diagnostics.Debug.WriteLine($"  - Agregando: {tipo.Id} / {tipo.DisplayText}")
                TiposRutaDisponibles.Add(tipo)
            Next

            System.Diagnostics.Debug.WriteLine($"TiposRutaDisponibles.Count = {TiposRutaDisponibles.Count}")

            ' Seleccionar el primero por defecto
            If TiposRutaDisponibles.Count > 0 Then
                TipoRutaSeleccionado = TiposRutaDisponibles(0)
                System.Diagnostics.Debug.WriteLine($"Tipo seleccionado por defecto: {TipoRutaSeleccionado.DisplayText}")
            Else
                System.Diagnostics.Debug.WriteLine("ADVERTENCIA: No hay tipos de ruta disponibles")
            End If

            System.Diagnostics.Debug.WriteLine("=== CargarTiposRuta COMPLETADO ===")

        Catch uex As UnauthorizedAccessException
            System.Diagnostics.Debug.WriteLine($"ERROR UnauthorizedAccessException: {uex.Message}")
            MensajeEstado = "Sesión expirada. Por favor, inicie sesión nuevamente."
            ColorMensaje = Brushes.Red
            dialogService.ShowError("Su sesión ha expirado. Por favor, inicie sesión nuevamente.")
        Catch ex As Exception
            System.Diagnostics.Debug.WriteLine($"ERROR en CargarTiposRuta: {ex.Message}")
            System.Diagnostics.Debug.WriteLine($"StackTrace: {ex.StackTrace}")
            MensajeEstado = $"Error al cargar tipos de ruta: {ex.Message}"
            ColorMensaje = Brushes.Red
            dialogService.ShowError($"No se pudieron cargar los tipos de ruta: {ex.Message}")
        End Try
    End Function

#End Region

#Region "Propiedades"

    Private _tiposRutaDisponibles As ObservableCollection(Of TipoRutaInfoDTO)
    ''' <summary>
    ''' Lista de tipos de ruta disponibles, cargada dinámicamente desde la API
    ''' </summary>
    Public Property TiposRutaDisponibles As ObservableCollection(Of TipoRutaInfoDTO)
        Get
            Return _tiposRutaDisponibles
        End Get
        Set(value As ObservableCollection(Of TipoRutaInfoDTO))
            Dim unused = SetProperty(_tiposRutaDisponibles, value)
        End Set
    End Property

    Private _tipoRutaSeleccionado As TipoRutaInfoDTO
    ''' <summary>
    ''' Tipo de ruta actualmente seleccionado por el usuario
    ''' </summary>
    Public Property TipoRutaSeleccionado As TipoRutaInfoDTO
        Get
            Return _tipoRutaSeleccionado
        End Get
        Set(value As TipoRutaInfoDTO)
            If SetProperty(_tipoRutaSeleccionado, value) Then
                LimpiarResumen()
                VerResumenCommand.NotifyCanExecuteChanged()
                FacturarCommand.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    Private _estaProcesando As Boolean
    Public Property EstaProcesando As Boolean
        Get
            Return _estaProcesando
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_estaProcesando, value)
            VerResumenCommand.NotifyCanExecuteChanged()
            FacturarCommand.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _mensajeEstado As String
    Public Property MensajeEstado As String
        Get
            Return _mensajeEstado
        End Get
        Set(value As String)
            Dim unused = SetProperty(_mensajeEstado, value)
        End Set
    End Property

    Private _colorMensaje As Brush = Brushes.Black
    Public Property ColorMensaje As Brush
        Get
            Return _colorMensaje
        End Get
        Set(value As Brush)
            Dim unused = SetProperty(_colorMensaje, value)
        End Set
    End Property

    Private _previewData As PreviewFacturacionRutasResponseDTO
    Public Property PreviewData As PreviewFacturacionRutasResponseDTO
        Get
            Return _previewData
        End Get
        Set(value As PreviewFacturacionRutasResponseDTO)
            Dim unused = SetProperty(_previewData, value)
            FacturarCommand.NotifyCanExecuteChanged()
        End Set
    End Property

    Private _mostrandoPreview As Boolean
    Public Property MostrandoPreview As Boolean
        Get
            Return _mostrandoPreview
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_mostrandoPreview, value)
        End Set
    End Property

#End Region

#Region "Comandos"

    Public Property VerResumenCommand As RelayCommand
    Public Property FacturarCommand As RelayCommand
    Public Property CancelarCommand As RelayCommand

    Private Function CanVerResumen() As Boolean
        Return Not EstaProcesando AndAlso TipoRutaSeleccionado IsNot Nothing
    End Function

    Private Async Sub VerResumen()
        EstaProcesando = True
        MensajeEstado = "Generando resumen..."
        ColorMensaje = Brushes.Blue
        MostrandoPreview = False

        Try
            ' Validar que hay un tipo seleccionado
            If TipoRutaSeleccionado Is Nothing Then
                MensajeEstado = "Por favor seleccione un tipo de ruta"
                ColorMensaje = Brushes.Orange
                Return
            End If

            ' Crear request con el ID del tipo seleccionado
            Dim request As New FacturarRutasRequestDTO With {
                .TipoRuta = TipoRutaSeleccionado.Id,
                .FechaEntregaDesde = Date.Today
            }

            ' Llamar al servicio de preview
            Dim preview As PreviewFacturacionRutasResponseDTO = Await servicioFacturacion.PreviewFacturarRutas(request)

            ' Guardar el preview
            PreviewData = preview

            ' Mostrar resumen del preview
            MostrarResumenPreview(preview)
            MostrandoPreview = True

        Catch ex As Exception
            MensajeEstado = $"Error al generar resumen: {ex.Message}"
            ColorMensaje = Brushes.Red
            dialogService.ShowError(ex.Message)
            PreviewData = Nothing
            MostrandoPreview = False
        Finally
            EstaProcesando = False
        End Try
    End Sub

    Private Function CanFacturar() As Boolean
        Return Not EstaProcesando AndAlso TipoRutaSeleccionado IsNot Nothing AndAlso PreviewData IsNot Nothing
    End Function

    ''' <summary>Nesto#580: pausas para que el usuario lea el resumen (los tests las ponen a 0).</summary>
    Friend Property PausaAntesDeCerrarMs As Integer = 2000
    Friend Property PausaTrasImprimirMs As Integer = 3000

    Private Async Sub FacturarRutas()
        Await FacturarRutasAsync()
    End Sub

    Friend Async Function FacturarRutasAsync() As Task
        EstaProcesando = True
        MensajeEstado = "Obteniendo pedidos..."
        ColorMensaje = Brushes.Blue

        Try
            ' Validar que hay un tipo seleccionado
            If TipoRutaSeleccionado Is Nothing Then
                MensajeEstado = "Por favor seleccione un tipo de ruta"
                ColorMensaje = Brushes.Orange
                Return
            End If

            ' Crear request con el ID del tipo seleccionado
            Dim request As New FacturarRutasRequestDTO With {
                .TipoRuta = TipoRutaSeleccionado.Id,
                .FechaEntregaDesde = Date.Today
            }

            ' Llamar al servicio
            MensajeEstado = "Facturando pedidos..."
            Dim response As FacturarRutasResponseDTO = Await servicioFacturacion.FacturarRutas(request)

            ' Mostrar resultado
            MostrarResumen(response)

            ' 15/12/26: los avisos de cada factura (resto al contado, NIF de la AEAT…) le tienen que llegar al que factura, como en
            ' Agencias y en el detalle del pedido. Antes aquí no se enseñaban.
            Dim avisosFacturas As String = TextoAvisosFacturas(response)
            If avisosFacturas IsNot Nothing Then
                dialogService.ShowNotification(TITULO_AVISOS_FACTURAS, avisosFacturas)
            End If

            ' Verificar si hay documentos para imprimir (Nesto#580: también las notas de entrega y de recogida)
            Dim totalDocumentosParaImprimir = response.TotalDocumentosParaImprimir
            If totalDocumentosParaImprimir > 0 Then
                Await PreguntarEImprimirDocumentos(response, totalDocumentosParaImprimir)
            End If

            ' Nesto#615 (NestoAPI#810): envíos del reparto propio con el reembolso desfasado de lo facturado.
            Await resolutorReembolsos.ResolverAsync(response)

            ' Si hay errores, mostrar ventana de errores
            If response.PedidosConErrores IsNot Nothing AndAlso response.PedidosConErrores.Count > 0 Then
                MostrarVentanaErrores(response.PedidosConErrores)
            Else
                ' Si todo fue exitoso y no hay documentos que imprimir, esperar 2 segundos y cerrar.
                ' Nesto#620: si la API ha impreso algo en el servidor no se cierra, para que se lea en el resumen dónde ha salido.
                ' NestoAPI#828: tampoco si hay algo del papel del packing que leer.
                If totalDocumentosParaImprimir = 0 AndAlso response.TotalDocumentosImpresosEnServidor = 0 AndAlso
                   String.IsNullOrWhiteSpace(response.ResumenPapelPacking) Then
                    Await Task.Delay(PausaAntesDeCerrarMs)
                    Cancelar()
                End If
            End If

        Catch ex As Exception
            MensajeEstado = $"Error: {ex.Message}"
            ColorMensaje = Brushes.Red
            dialogService.ShowError(ex.Message)
        Finally
            EstaProcesando = False
        End Try
    End Function

    Public Const TITULO_AVISOS_FACTURAS As String = "Avisos de la facturación"

    ''' <summary>15/12/26: los avisos de las facturas creadas, uno por renglón con su factura y su pedido; Nothing si no hay ninguno.</summary>
    Friend Shared Function TextoAvisosFacturas(response As FacturarRutasResponseDTO) As String
        Dim lineas As New List(Of String)
        For Each factura In If(response?.Facturas, New List(Of FacturaCreadaDTO))
            If factura Is Nothing Then
                Continue For
            End If
            For Each aviso In If(factura.Avisos, New List(Of String)).Where(Function(a) Not String.IsNullOrWhiteSpace(a))
                lineas.Add($"Factura {factura.NumeroFactura?.Trim()} (pedido {factura.NumeroPedido}): {aviso.Trim()}")
            Next
        Next
        Return If(lineas.Any(), String.Join(Environment.NewLine & Environment.NewLine, lineas), Nothing)
    End Function

    Private Sub MostrarResumen(response As FacturarRutasResponseDTO)
        Dim sb As New System.Text.StringBuilder()
        Dim unused7 = sb.AppendLine($"✓ Procesados: {response.PedidosProcesados}")
        Dim unused6 = sb.AppendLine($"✓ Albaranes: {response.AlbaranesCreados}")
        Dim unused5 = sb.AppendLine($"✓ Facturas: {response.FacturasCreadas}")
        Dim unused4 = sb.AppendLine($"✓ Notas de entrega: {response.NotasEntregaCreadas - response.NotasRecogidaCreadas}")
        If response.NotasRecogidaCreadas > 0 Then
            Dim unusedR = sb.AppendLine($"✓ Notas de recogida: {response.NotasRecogidaCreadas}")
        End If
        If response.EtiquetasRecogidaImpresas > 0 Then
            Dim unusedE = sb.AppendLine($"🏷 Etiquetas de recogida impresas por la Zebra: {response.EtiquetasRecogidaImpresas}")
        End If

        If response.FacturasParaImprimir > 0 Then
            Dim unused3 = sb.AppendLine($"🖨 Facturas para imprimir: {response.FacturasParaImprimir}")
        End If
        If response.AlbaranesParaImprimir > 0 Then
            Dim unused2 = sb.AppendLine($"🖨 Albaranes para imprimir: {response.AlbaranesParaImprimir}")
        End If
        If response.NotasEntregaParaImprimir > 0 Then
            Dim unusedN = sb.AppendLine($"🖨 Notas para imprimir: {response.NotasEntregaParaImprimir}")
        End If
        ' Nesto#620 (NestoAPI#806): lo que la API ya ha impreso en el servidor no se vuelve a imprimir aquí.
        If response.TotalDocumentosImpresosEnServidor > 0 Then
            Dim unusedS = sb.AppendLine($"🖨 {response.TextoImpresosEnServidor}")
        End If
        ' NestoAPI#828: lo ya impreso en el packing (no entra aquí), lo que quedó pendiente y lo que sale ahora con su envío.
        If Not String.IsNullOrWhiteSpace(response.ResumenPapelPacking) Then
            Dim unusedP = sb.AppendLine($"📦 {response.ResumenPapelPacking.Trim()}")
        End If

        If response.PedidosConErrores IsNot Nothing AndAlso response.PedidosConErrores.Count > 0 Then
            Dim unused1 = sb.AppendLine($"⚠ Errores: {response.PedidosConErrores.Count}")
            ColorMensaje = Brushes.Orange
        Else
            ColorMensaje = Brushes.Green
        End If

        Dim unused = sb.AppendLine($"Tiempo: {response.TiempoTotal.TotalSeconds:F1}s")

        MensajeEstado = sb.ToString()
    End Sub

    Private Sub MostrarVentanaErrores(errores As List(Of PedidoConErrorDTO))
        Try
            System.Diagnostics.Debug.WriteLine($"=== MostrarVentanaErrores - Recibidos {If(errores Is Nothing, 0, errores.Count)} errores ===")

            If errores Is Nothing OrElse errores.Count = 0 Then
                System.Diagnostics.Debug.WriteLine("No hay errores para mostrar")
                Return
            End If

            ' Persistir los errores PRIMERO para no perderlos si falla la ventana
            PersistirErrores(errores)

            ' Crear parámetros para el diálogo
            Dim parametros As New ParametrosDialogo From {
                {"errores", errores}
            }

            System.Diagnostics.Debug.WriteLine($"MostrarVentanaErrores - Llamando ShowDialog con {errores.Count} errores")

            ' Mostrar el diálogo de errores (modal)
            dialogService.ShowDialog("ErroresFacturacionRutasPopup", parametros, Nothing)

            System.Diagnostics.Debug.WriteLine($"MostrarVentanaErrores - ShowDialog completado")

        Catch ex As Exception
            ' Si falla, mostrar diálogo de error simple como fallback
            System.Diagnostics.Debug.WriteLine($"ERROR en MostrarVentanaErrores: {ex.Message}")

            Dim mensaje As String = String.Format("Se encontraron {0} pedidos con errores.{1}{1}", errores.Count, Environment.NewLine)
            For Each errorItem In errores.Take(5)
                mensaje &= String.Format("Pedido {0} - {1}: {2}{3}", errorItem.NumeroPedido, errorItem.TipoError, errorItem.MensajeError, Environment.NewLine)
            Next

            If errores.Count > 5 Then
                mensaje &= String.Format("... y {0} errores más", errores.Count - 5)
            End If

            mensaje &= Environment.NewLine & Environment.NewLine
            mensaje &= "NOTA: Los errores se han guardado en el archivo de log para no perderlos."

            dialogService.ShowError(mensaje)
        End Try
    End Sub

    Private Sub PersistirErrores(errores As List(Of PedidoConErrorDTO))
        Try
            System.Diagnostics.Debug.WriteLine($"PersistirErrores - Guardando {errores.Count} errores...")

            ' Guardar en AppData\Local\Nesto\ErroresFacturacion.json
            Dim appDataPath As String = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nesto")

            ' Crear directorio si no existe
            If Not System.IO.Directory.Exists(appDataPath) Then
                Dim unused = System.IO.Directory.CreateDirectory(appDataPath)
                System.Diagnostics.Debug.WriteLine($"Directorio creado: {appDataPath}")
            End If

            Dim archivoErrores As String = System.IO.Path.Combine(appDataPath, "ErroresFacturacion.json")

            ' Serializar a JSON
            Dim jsonSettings As New Newtonsoft.Json.JsonSerializerSettings With {
                .Formatting = Newtonsoft.Json.Formatting.Indented,
                .NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore
            }

            Dim json As String = Newtonsoft.Json.JsonConvert.SerializeObject(New With {
                .FechaHora = Date.Now,
                errores
            }, jsonSettings)

            ' Guardar en archivo
            System.IO.File.WriteAllText(archivoErrores, json)
            System.Diagnostics.Debug.WriteLine($"✓ Errores guardados en: {archivoErrores}")

        Catch ex As Exception
            ' Si falla la persistencia, no bloquear la aplicación
            System.Diagnostics.Debug.WriteLine($"❌ Error al persistir errores: {ex.Message}")
            System.Diagnostics.Debug.WriteLine($"StackTrace: {ex.StackTrace}")
        End Try
    End Sub

    ''' <summary>
    ''' Pregunta al usuario si desea imprimir los documentos generados.
    ''' Si acepta, imprime todos los documentos (facturas y albaranes).
    ''' </summary>
    Private Async Function PreguntarEImprimirDocumentos(response As FacturarRutasResponseDTO, totalDocumentos As Integer) As Task
        Try
            ' Preguntar al usuario
            Dim mensaje As String = MensajeDocumentosParaImprimir(response)

            If dialogService.ShowConfirmationAnswer("Imprimir documentos", mensaje) Then
                ' Imprimir documentos
                MensajeEstado = "Imprimiendo documentos..."
                ColorMensaje = Brushes.Blue

                Dim resultadoImpresion = Await servicioImpresion.ImprimirDocumentos(response)

                ' Mostrar resultado de impresión
                MostrarResultadoImpresion(resultadoImpresion)

                ' Esperar 3 segundos para que el usuario vea el mensaje
                Await Task.Delay(PausaTrasImprimirMs)
            End If

        Catch ex As Exception
            MensajeEstado = $"Error al imprimir: {ex.Message}"
            ColorMensaje = Brushes.Red
            dialogService.ShowError($"Error al imprimir documentos: {ex.Message}")
        End Try
    End Function

    ''' <summary>
    ''' El texto de la pregunta «¿Imprimir?»: facturas, albaranes y (Nesto#580) notas de entrega y de recogida.
    ''' Nesto#620: solo cuenta lo que tiene que imprimir Nesto (lo impreso en el servidor va aparte).
    ''' </summary>
    Friend Shared Function MensajeDocumentosParaImprimir(response As FacturarRutasResponseDTO) As String
        Dim mensaje As String = $"Se han generado {response.TotalDocumentosParaImprimir} documentos para imprimir:{Environment.NewLine}"

        If response.FacturasParaImprimir > 0 Then
            mensaje &= $"- {response.FacturasParaImprimir} factura(s){Environment.NewLine}"
        End If

        If response.AlbaranesParaImprimir > 0 Then
            mensaje &= $"- {response.AlbaranesParaImprimir} albarán(es){Environment.NewLine}"
        End If

        If response.NotasDeEntregaParaImprimir > 0 Then
            mensaje &= $"- {response.NotasDeEntregaParaImprimir} nota(s) de entrega{Environment.NewLine}"
        End If

        If response.NotasDeRecogidaParaImprimir > 0 Then
            mensaje &= $"- {response.NotasDeRecogidaParaImprimir} nota(s) de recogida{Environment.NewLine}"
        End If

        ' Nesto#620 (NestoAPI#806): con mezcla, se pregunta solo por los que faltan y se dice que los otros ya han salido.
        If response.TotalDocumentosImpresosEnServidor > 0 Then
            mensaje &= $"{Environment.NewLine}Además, {response.TextoImpresosEnServidor}: esos no se vuelven a imprimir.{Environment.NewLine}"
        End If

        mensaje &= $"{Environment.NewLine}¿Desea imprimirlos ahora?"
        Return mensaje
    End Function

    ''' <summary>
    ''' Muestra el resultado de la impresión de documentos
    ''' </summary>
    Private Sub MostrarResultadoImpresion(resultado As ResultadoImpresion)
        Dim sb As New System.Text.StringBuilder()

        If resultado.DocumentosImpresos > 0 Then
            Dim unused3 = sb.AppendLine($"✓ {resultado.DocumentosImpresos} documento(s) impreso(s) correctamente")
        End If

        If resultado.DocumentosConError > 0 Then
            Dim unused2 = sb.AppendLine($"ÃƒÆ’Ã‚Â¢Ãƒâ€¦Ã‚Â¡Ãƒâ€šÃ‚Â ⚠ {resultado.DocumentosConError} documento(s) con errores de impresión:")
            For Each errorItem In resultado.Errores.Take(3)
                Dim unused1 = sb.AppendLine($"  - {errorItem.TipoDocumento} {errorItem.NumeroDocumento}: {errorItem.MensajeError}")
            Next

            If resultado.Errores.Count > 3 Then
                Dim unused = sb.AppendLine($"  ... y {resultado.Errores.Count - 3} error(es) más")
            End If

            ColorMensaje = Brushes.Orange
        Else
            ColorMensaje = Brushes.Green
        End If

        MensajeEstado &= Environment.NewLine & sb.ToString()
    End Sub

    ''' <summary>
    ''' Muestra el resumen del preview de facturación
    ''' </summary>
    Private Sub MostrarResumenPreview(preview As PreviewFacturacionRutasResponseDTO)
        Dim sb As New System.Text.StringBuilder()
        Dim unused11 = sb.AppendLine("=== RESUMEN DE FACTURACIÓN ===")
        Dim unused10 = sb.AppendLine()
        Dim unused9 = sb.AppendLine($"📦 Pedidos a procesar: {preview.NumeroPedidos}")
        Dim unused8 = sb.AppendLine()

        ' Mostrar contadores
        Dim unused7 = sb.AppendLine($"🖨 Albaranes: {preview.NumeroAlbaranes}")
        If preview.NumeroAlbaranes > 0 Then
            Dim unused6 = sb.AppendLine($"   Base imponible: {preview.BaseImponibleAlbaranes:C2}")
        End If

        Dim unused5 = sb.AppendLine($"🧾 Facturas: {preview.NumeroFacturas}")
        If preview.NumeroFacturas > 0 Then
            Dim unused4 = sb.AppendLine($"   Base imponible: {preview.BaseImponibleFacturas:C2}")
        End If

        Dim unused3 = sb.AppendLine($"🖹 Notas de entrega: {preview.NumeroNotasEntrega}")
        If preview.NumeroNotasEntrega > 0 Then
            Dim unused2 = sb.AppendLine($"   Base imponible: {preview.BaseImponibleNotasEntrega:C2}")
        End If

        Dim unused1 = sb.AppendLine()

        ' Calcular totales
        Dim baseTotal As Decimal = preview.BaseImponibleAlbaranes + preview.BaseImponibleFacturas + preview.BaseImponibleNotasEntrega
        Dim unused = sb.AppendLine($"💰 Base imponible TOTAL: {baseTotal:C2}")

        MensajeEstado = sb.ToString()
        ColorMensaje = Brushes.Green
    End Sub

    Private Sub Cancelar()
        RaiseRequestClose(ResultadoBoton.Cancel)
    End Sub

    ''' <summary>
    ''' Limpia el resumen y preview cuando se cambia el tipo de ruta
    ''' </summary>
    Private Sub LimpiarResumen()
        PreviewData = Nothing
        MostrandoPreview = False
        MensajeEstado = String.Empty
        ColorMensaje = Brushes.Black
    End Sub

#End Region
End Class

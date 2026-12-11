Imports System.Collections.ObjectModel
Imports System.Net.Http
Imports System.Text
Imports Nesto.Infrastructure.Contracts
Imports Newtonsoft.Json
Imports CajasModelos = Nesto.Modulos.Cajas.Models
Imports CajasServicios = Nesto.Modulos.Cajas.Services

''' <summary>
''' «Pago de un efecto liquidado» en el ENLACE DE PAGO (Carlos 11/12/26, NestoAPI corte A6): el cliente le dice a su vendedora que va a
''' devolver un recibo que ya está girado y ella le manda un enlace de pago con tarjeta para pagarlo. En la pestaña «Deudas» de la ficha,
''' donde se eligen los efectos a pagar, la casilla «Pago de un efecto liquidado» cambia la lista a los efectos liquidados del cliente
''' (GET api/Cobros/EfectosLiquidados?cliente=&amp;meses=3, la misma que Cajas), se elige UNO, el importe propuesto es Importe +
''' GastosPrevistos (se puede cambiar) y el enlace se crea con POST api/Pagos y «EfectoLiquidado» = su nº de orden (sin «Efectos» ni
''' «ExtractoClienteId»). Va siempre por NestoPago (nuestra página): el cobro lo apunta la API al pagarse el PagoTPV, y un enlace de
''' Paygold no pasa por ahí. Errores: 400 y 409 (EFECTO_NO_LIQUIDADO, EFECTO_YA_DEVUELTO —el enlace tiene que ser del impagado—,
''' COBRO_YA_RESERVADO, importe por debajo del efecto) con su mensaje; 503 y 404, mensaje claro y se apaga la casilla.
''' Sin la casilla marcada, todo como siempre.
''' </summary>
Partial Public Class ClienteComercialViewModel

    Public Const TITULO_EFECTO_LIQUIDADO_ENLACE As String = "Pago de un efecto liquidado"

    Private _pagoEfectoLiquidadoEnlace As Boolean
    ''' <summary>La casilla «Pago de un efecto liquidado» de la pestaña «Deudas».</summary>
    Public Property PagoEfectoLiquidadoEnlace As Boolean
        Get
            Return _pagoEfectoLiquidadoEnlace
        End Get
        Set(value As Boolean)
            If SetProperty(_pagoEfectoLiquidadoEnlace, value) Then
                EfectoLiquidadoEnlaceSeleccionado = Nothing
                ListaEfectosLiquidadosEnlace = New ObservableCollection(Of CajasModelos.EfectoLiquidado)()
                OnPropertyChanged(NameOf(MostrarListaDeudasEnlace))
                If value Then
                    ImporteReclamarDeuda = 0
                    CargaEfectosLiquidadosEnlace = CargarEfectosLiquidadosEnlaceAsync()
                Else
                    ImporteReclamarDeuda = SumaDeudasSeleccionadas ' como estaba con las deudas marcadas
                    TextoEfectosLiquidadosEnlace = String.Empty
                End If
                ConfirmarReclamarDeudaCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    ''' <summary>Para los tests: la última lectura de los efectos liquidados.</summary>
    Friend Property CargaEfectosLiquidadosEnlace As Task = Task.CompletedTask

    ''' <summary>La lista de deudas de siempre (con la casilla apagada).</summary>
    Public ReadOnly Property MostrarListaDeudasEnlace As Boolean
        Get
            Return Not PagoEfectoLiquidadoEnlace
        End Get
    End Property

    Private _listaEfectosLiquidadosEnlace As New ObservableCollection(Of CajasModelos.EfectoLiquidado)()
    Public Property ListaEfectosLiquidadosEnlace As ObservableCollection(Of CajasModelos.EfectoLiquidado)
        Get
            Return _listaEfectosLiquidadosEnlace
        End Get
        Set(value As ObservableCollection(Of CajasModelos.EfectoLiquidado))
            Dim unused = SetProperty(_listaEfectosLiquidadosEnlace, value)
        End Set
    End Property

    Private _efectoLiquidadoEnlaceSeleccionado As CajasModelos.EfectoLiquidado
    ''' <summary>El recibo que paga el enlace (selección única). Propone como importe el efecto más los gastos previstos.</summary>
    Public Property EfectoLiquidadoEnlaceSeleccionado As CajasModelos.EfectoLiquidado
        Get
            Return _efectoLiquidadoEnlaceSeleccionado
        End Get
        Set(value As CajasModelos.EfectoLiquidado)
            If SetProperty(_efectoLiquidadoEnlaceSeleccionado, value) Then
                If value IsNot Nothing Then
                    ImporteReclamarDeuda = value.ImportePropuesto
                End If
                OnPropertyChanged(NameOf(TextoEfectoLiquidadoEnlace))
                ConfirmarReclamarDeudaCommand?.NotifyCanExecuteChanged()
            End If
        End Set
    End Property

    ''' <summary>Qué es el recibo elegido y lo que se propone cobrar.</summary>
    Public ReadOnly Property TextoEfectoLiquidadoEnlace As String
        Get
            Dim efecto = EfectoLiquidadoEnlaceSeleccionado
            If efecto Is Nothing Then
                Return String.Empty
            End If
            Dim texto As String = $"{efecto.TextoEstrategia} {efecto.DocumentoEfecto}: {CajasModelos.TextosEfectoLiquidado.Euros(efecto.Importe)}"
            If efecto.GastosPrevistos <> 0 Then
                texto &= $" más {CajasModelos.TextosEfectoLiquidado.Euros(efecto.GastosPrevistos)} de gastos previstos"
            End If
            If Not String.IsNullOrEmpty(efecto.TextoSituacion) Then
                texto &= $". {efecto.TextoSituacion}"
            End If
            Return texto & "."
        End Get
    End Property

    Private _textoEfectosLiquidadosEnlace As String = String.Empty
    ''' <summary>Por qué la lista está vacía.</summary>
    Public Property TextoEfectosLiquidadosEnlace As String
        Get
            Return _textoEfectosLiquidadosEnlace
        End Get
        Set(value As String)
            Dim unused = SetProperty(_textoEfectosLiquidadosEnlace, value)
        End Set
    End Property

    Friend Async Function CargarEfectosLiquidadosEnlaceAsync() As Task
        If Not PagoEfectoLiquidadoEnlace Then
            Return
        End If
        Dim cliente As String = clienteActivo?.cliente?.Trim()
        If String.IsNullOrWhiteSpace(cliente) Then
            TextoEfectosLiquidadosEnlace = "Elija el cliente."
            Return
        End If
        Dim testigo As Integer = TestigoFicha()
        Dim cuerpo As String = Nothing
        Dim errorApi As CajasServicios.CobrosApiException = Nothing
        Dim motivo As String = Nothing
        Try
            Using client As HttpClient = _clienteApiFactory.Crear()
                Dim response As HttpResponseMessage = Await client.GetAsync(
                    CajasServicios.ClientesService.UrlEfectosLiquidados(cliente, CajasViewModelMeses))
                cuerpo = Await response.Content.ReadAsStringAsync()
                If Not response.IsSuccessStatusCode Then
                    errorApi = CajasServicios.CobrosApiException.DesdeRespuesta(CInt(response.StatusCode), cuerpo, "No se han podido leer los efectos liquidados")
                End If
            End Using
        Catch ex As Exception
            motivo = MotivoExcepcion(ex)
        End Try
        If Not EsFichaActual(testigo) OrElse Not PagoEfectoLiquidadoEnlace Then
            Return ' ya es otro cliente o se ha apagado mientras tanto
        End If
        If errorApi IsNot Nothing Then
            dialogService.ShowError(CajasModelos.TextosEfectoLiquidado.ErrorEnlace(errorApi))
            PagoEfectoLiquidadoEnlace = False
            Return
        End If
        If motivo IsNot Nothing Then
            dialogService.ShowError("No se han podido leer los efectos liquidados: " & motivo)
            PagoEfectoLiquidadoEnlace = False
            Return
        End If
        Dim efectos = If(JsonConvert.DeserializeObject(Of List(Of CajasModelos.EfectoLiquidado))(cuerpo), New List(Of CajasModelos.EfectoLiquidado)())
        ListaEfectosLiquidadosEnlace = New ObservableCollection(Of CajasModelos.EfectoLiquidado)(efectos)
        TextoEfectosLiquidadosEnlace = If(efectos.Any(), String.Empty,
            $"El cliente no tiene efectos liquidados en los últimos {CajasViewModelMeses} meses.")
    End Function

    ''' <summary>Los mismos meses que Cajas.</summary>
    Private Shared ReadOnly Property CajasViewModelMeses As Integer
        Get
            Return Nesto.Modulos.Cajas.ViewModels.CajasViewModel.MESES_EFECTOS_LIQUIDADOS
        End Get
    End Property

    Private Function CanConfirmarReclamarEfectoLiquidado() As Boolean
        Return EfectoLiquidadoEnlaceSeleccionado IsNot Nothing AndAlso ImporteReclamarDeuda > 0 AndAlso
            (Not String.IsNullOrWhiteSpace(CorreoReclamarDeuda) OrElse Not String.IsNullOrWhiteSpace(MovilReclamarDeuda))
    End Function

    ''' <summary>
    ''' El cuerpo de POST api/Pagos para el enlace de un efecto liquidado: la empresa y el contacto del recibo, el cliente de la ficha, el
    ''' importe del cuadro y «EfectoLiquidado»; sin «Efectos» ni «ExtractoClienteId». Con el concepto vacío o el genérico, la API pone
    ''' «Pago recibo NV…/1».
    ''' </summary>
    Friend Function SolicitudEnlaceEfectoLiquidado(Optional confirmar As Boolean = False) As Object
        Dim efecto = EfectoLiquidadoEnlaceSeleccionado
        Dim descripcion As String = If(String.IsNullOrWhiteSpace(AsuntoReclamarDeuda), Nothing, AsuntoReclamarDeuda.Trim())
        Return New With {
            .Empresa = If(String.IsNullOrWhiteSpace(efecto.Empresa), clienteActivo?.empresa?.Trim(), efecto.Empresa.Trim()),
            .Cliente = clienteActivo?.cliente?.Trim(),
            .Contacto = If(String.IsNullOrWhiteSpace(efecto.Contacto), clienteActivo?.contacto?.Trim(), efecto.Contacto.Trim()),
            .Importe = Math.Round(ImporteReclamarDeuda, 2, MidpointRounding.AwayFromZero),
            .Descripcion = descripcion,
            .Correo = If(String.IsNullOrWhiteSpace(CorreoReclamarDeuda), Nothing, CorreoReclamarDeuda),
            .Movil = MovilReclamarDeuda,
            .EfectoLiquidado = efecto.Id,
            .Confirmar = confirmar
        }
    End Function

    ''' <summary>Crea el enlace de pago del recibo elegido (siempre NestoPago) y deja la URL en la ficha.</summary>
    Friend Async Function ReclamarEfectoLiquidadoAsync() As Task
        If EfectoLiquidadoEnlaceSeleccionado Is Nothing Then
            dialogService.ShowError("Elija el recibo ya liquidado que paga el enlace.")
            Return
        End If
        If ImporteReclamarDeuda <= 0 Then
            dialogService.ShowError("Escriba el importe del enlace.")
            Return
        End If
        Dim errorApi As CajasServicios.CobrosApiException = Nothing
        Dim errorTecnico As Exception = Nothing
        Dim confirmar As Boolean = False
        Do
            errorApi = Nothing
            errorTecnico = Nothing
            Try
                Using client As HttpClient = _clienteApiFactory.Crear()
                    If Not Await servicioAutenticacion.ConfigurarAutorizacion(client) Then
                        Throw New UnauthorizedAccessException("No se pudo configurar la autorización")
                    End If
                    Dim content As New StringContent(JsonConvert.SerializeObject(SolicitudEnlaceEfectoLiquidado(confirmar)), Encoding.UTF8, "application/json")
                    Dim response = Await client.PostAsync("Pagos", content)
                    Dim cuerpo As String = Await response.Content.ReadAsStringAsync()
                    If response.IsSuccessStatusCode Then
                        Dim resultado = JsonConvert.DeserializeObject(Of Dictionary(Of String, Object))(cuerpo)
                        If resultado IsNot Nothing AndAlso resultado.ContainsKey("UrlPaginaPago") Then
                            EnlaceReclamarDeuda = resultado("UrlPaginaPago")?.ToString()
                        End If
                    Else
                        errorApi = CajasServicios.CobrosApiException.DesdeRespuesta(CInt(response.StatusCode), cuerpo, "No se ha podido crear el enlace de pago")
                    End If
                End Using
            Catch ex As Exception
                errorTecnico = ex
            End Try
            ' Carlos 11/12/26: 409 COBRO_IMPORTE_NO_CUADRA con puedeConfirmar (importe por encima del recibo más los gastos previstos):
            ' se pregunta con las cifras y, si acepta, se repite con «Confirmar» = true. Por debajo del recibo no es pregunta: su mensaje.
            If errorApi IsNot Nothing AndAlso errorApi.EsPregunta AndAlso Not confirmar Then
                If Not dialogService.ShowConfirmationAnswer(TITULO_EFECTO_LIQUIDADO_ENLACE, CajasModelos.TextosEfectoLiquidado.PreguntaImporteEnlace(errorApi)) Then
                    Return
                End If
                confirmar = True
                Continue Do
            End If
            Exit Do
        Loop

        If errorApi IsNot Nothing Then
            ' 400/404/409/503 de la API: su mensaje, sin ELMAH (no es un error de la aplicación)
            dialogService.ShowError(CajasModelos.TextosEfectoLiquidado.ErrorEnlace(errorApi))
            If errorApi.NoDisponible Then
                PagoEfectoLiquidadoEnlace = False
            End If
            Return
        End If
        If errorTecnico IsNot Nothing Then
            Try
                If servicioErrores IsNot Nothing Then
                    Await servicioErrores.RegistrarErrorAsync(errorTecnico, "ClienteComercialViewModel.ReclamarEfectoLiquidadoAsync")
                End If
            Catch
                ' El registro de errores nunca impide avisar al usuario
            End Try
            dialogService.ShowError("No se ha podido crear el enlace de pago: " & errorTecnico.Message)
        End If
    End Function
End Class

Imports System.Globalization
Imports CommunityToolkit.Mvvm.ComponentModel
Imports Nesto.Modulos.PedidoVenta.Models.Facturas

''' <summary>
''' Sugerencia 1522: un grupo de la vista previa del fin de mes (una factura que se haría) tal como lo ve y lo marca Facturación.
''' Reglas de la casilla «Facturar»: por defecto marcado; si el cliente está excluido no se factura; si supera el plazo legal de
''' 60 días (PlazoLegal.Supera) NO se marca solo ni se puede marcar hasta aceptar expresamente «Facturar aunque supere los 60 días».
''' Facturación, 01/12/26 (decisión de Carlos): el grupo con pedidos «Al completar el pedido» sin completar (SinCompletar) sale SIN
''' marcar y señalado; se puede marcar a mano. Lo que usted marca o desmarca a mano se recuerda (MarcadoAMano) al actualizar.
''' </summary>
Public Class GrupoFinDeMesFila
    Inherits ObservableObject

    Public Shared ReadOnly CulturaEs As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Public Sub New(grupo As GrupoPreviaFinDeMesDTO)
        Me.Grupo = If(grupo, New GrupoPreviaFinDeMesDTO())
        Pedidos = If(Me.Grupo.Pedidos, New List(Of PedidoPreviaFinDeMesDTO)()) _
            .Where(Function(p) p IsNot Nothing) _
            .Select(Function(p) New PedidoFinDeMesFila(Empresa, p)) _
            .ToList()
        _marcado = MarcadoPorDefecto
    End Sub

    ''' <summary>Sin tocar nada: marcado, salvo que supere el plazo legal o tenga pedidos sin completar.</summary>
    Public ReadOnly Property MarcadoPorDefecto As Boolean
        Get
            Return Not SuperaPlazoLegal AndAlso Not SinCompletar
        End Get
    End Property

    ''' <summary>
    ''' Lo que usted decidió en la fila anterior con la misma Clave (al actualizar o al cambiar los plazos de pago): la aceptación del
    ''' plazo legal y, si lo marcó o desmarcó a mano, la casilla. Lo que no tocó vuelve a su valor por defecto (p. ej., un grupo que
    ''' ahora tiene pedidos sin completar sale sin marcar).
    ''' </summary>
    Public Sub CopiarDecisionesDe(anterior As GrupoFinDeMesFila)
        If anterior Is Nothing Then
            Return
        End If
        If anterior.PlazoLegalAceptado Then
            PlazoLegalAceptado = True
        End If
        If anterior.MarcadoAMano Then
            Marcado = anterior.Marcado
        Else
            _marcadoAMano = False
            Dim unused = SetProperty(_marcado, If(MarcadoPorDefecto, True, PlazoLegalAceptado), NameOf(Marcado))
            OnPropertyChanged(NameOf(SeFactura))
        End If
        ClienteConVariosContactos = anterior.ClienteConVariosContactos
    End Sub

    Public ReadOnly Property Grupo As GrupoPreviaFinDeMesDTO

    Public ReadOnly Property Clave As String
        Get
            Return Grupo.Clave
        End Get
    End Property

    Public ReadOnly Property Huella As String
        Get
            Return Grupo.Huella
        End Get
    End Property

    Public ReadOnly Property Empresa As String
        Get
            Return If(Grupo.Empresa, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property Cliente As String
        Get
            Return If(Grupo.Cliente, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property Contacto As String
        Get
            Return If(Grupo.Contacto, String.Empty).Trim()
        End Get
    End Property

    ''' <summary>«empresa|cliente»: la exclusión y el modo de contactos son por cliente de cada empresa.</summary>
    Public ReadOnly Property ClaveCliente As String
        Get
            Return ClaveDeCliente(Empresa, Cliente)
        End Get
    End Property

    Public Shared Function ClaveDeCliente(empresa As String, cliente As String) As String
        Return $"{If(empresa, String.Empty).Trim()}|{If(cliente, String.Empty).Trim()}"
    End Function

    Public ReadOnly Property Nombre As String
        Get
            Return If(Grupo.Nombre, String.Empty).Trim()
        End Get
    End Property

    Public ReadOnly Property TextoDireccion As String
        Get
            Dim partes = {Grupo.Direccion, Grupo.CodigoPostal, Grupo.Poblacion, Grupo.Provincia} _
                .Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim())
            Return String.Join(" · ", partes)
        End Get
    End Property

    Public ReadOnly Property TextoContactosIncluidos As String
        Get
            Dim contactos = If(Grupo.ContactosIncluidos, New List(Of String)()).Where(Function(c) Not String.IsNullOrWhiteSpace(c)).Select(Function(c) c.Trim())
            Return String.Join(", ", contactos)
        End Get
    End Property

    Public ReadOnly Property Pedidos As IReadOnlyList(Of PedidoFinDeMesFila)

    Public ReadOnly Property NumeroPedidos As Integer
        Get
            Return Pedidos.Count
        End Get
    End Property

    ''' <summary>Los albaranes distintos de todos sus pedidos.</summary>
    Public ReadOnly Property NumeroAlbaranes As Integer
        Get
            Return Pedidos.SelectMany(Function(p) p.Albaranes).Distinct().Count()
        End Get
    End Property

    Public ReadOnly Property BaseImponible As Decimal
        Get
            Return Grupo.BaseImponible
        End Get
    End Property

    Public ReadOnly Property Total As Decimal
        Get
            Return Grupo.Total
        End Get
    End Property

    Public ReadOnly Property PedidoDestino As Integer
        Get
            Return Grupo.PedidoDestino
        End Get
    End Property

    ''' <summary>Forma y plazos de pago con los que saldría la factura (los del pedido destino).</summary>
    Public ReadOnly Property TextoPago As String
        Get
            Dim partes = {Grupo.FormaPago, Grupo.PlazosPago}.Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim())
            Return String.Join(" · ", partes)
        End Get
    End Property

    Public ReadOnly Property Aviso As String
        Get
            Return Grupo.Aviso
        End Get
    End Property

    Public ReadOnly Property HayAviso As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(Grupo.Aviso)
        End Get
    End Property

#Region "Plazo legal"

    ''' <summary>Ley 3/2004: no se puede cobrar a más de 60 días desde la entrega. False si la API no manda el bloque.</summary>
    Public ReadOnly Property SuperaPlazoLegal As Boolean
        Get
            Return Grupo.PlazoLegal IsNot Nothing AndAlso Grupo.PlazoLegal.Supera
        End Get
    End Property

    ''' <summary>El texto de la API tal cual; si no lo manda, uno nuestro con los días de exceso.</summary>
    Public ReadOnly Property TextoPlazoLegal As String
        Get
            If Not SuperaPlazoLegal Then
                Return Nothing
            End If
            If Not String.IsNullOrWhiteSpace(Grupo.PlazoLegal.Texto) Then
                Return Grupo.PlazoLegal.Texto.Trim()
            End If
            Return $"Supera el plazo legal de {Grupo.PlazoLegal.DiasMaximos} días desde la entrega ({Grupo.PlazoLegal.DiasDeExceso} días de más)."
        End Get
    End Property

    ''' <summary>La API manda el bloque pero no ha podido calcularlo (sin fechas de albarán o sin vencimientos): no bloquea.</summary>
    Public ReadOnly Property PlazoLegalNoCalculable As Boolean
        Get
            Return Grupo.PlazoLegal IsNot Nothing AndAlso Not Grupo.PlazoLegal.Calculable
        End Get
    End Property

    ''' <summary>
    ''' Para el detalle del grupo: los vencimientos previstos y los días desde la entrega más antigua; o «no se ha podido calcular»
    ''' (sin bloquear). Nothing si la API no manda el bloque.
    ''' </summary>
    Public ReadOnly Property TextoDetallePlazoLegal As String
        Get
            Return TextoDetalleDe(Grupo.PlazoLegal)
        End Get
    End Property

    Public Shared Function TextoDetalleDe(plazo As PlazoLegalFinDeMesDTO) As String
        If plazo Is Nothing Then
            Return Nothing
        End If
        If Not plazo.Calculable Then
            Return "Plazo legal de pago: no se ha podido calcular (faltan fechas de albarán o vencimientos). No impide facturar."
        End If
        Dim vencimientos As List(Of DateTime) = If(plazo.Vencimientos, New List(Of DateTime)())
        Dim texto As String = If(vencimientos.Any(),
            $"Vencimientos previstos: {String.Join(", ", vencimientos.Select(Function(v) v.ToString("dd/MM/yyyy", CulturaEs)))}",
            "Sin vencimientos previstos")
        If plazo.FechaEntregaMasAntigua.HasValue Then
            Dim albaran As String = If(plazo.AlbaranMasAntiguo.HasValue, $"albarán {plazo.AlbaranMasAntiguo.Value} del ", String.Empty)
            texto &= $" · el último a {plazo.Dias} días de la entrega más antigua ({albaran}{plazo.FechaEntregaMasAntigua.Value:dd/MM/yyyy})"
        End If
        texto &= If(plazo.Supera,
            $": supera en {plazo.DiasDeExceso} días el máximo legal de {plazo.DiasMaximos}.",
            $": dentro de los {plazo.DiasMaximos} días.")
        Return texto
    End Function

    Private _plazoLegalAceptado As Boolean
    ''' <summary>«Facturar aunque supere los 60 días»: lo marca para facturar y lo manda en PlazoLegalAceptado. Quitarlo lo desmarca.</summary>
    Public Property PlazoLegalAceptado As Boolean
        Get
            Return _plazoLegalAceptado
        End Get
        Set(value As Boolean)
            If Not SuperaPlazoLegal Then
                value = False
            End If
            If SetProperty(_plazoLegalAceptado, value) Then
                OnPropertyChanged(NameOf(PuedeMarcarse))
                Marcado = value
                OnPropertyChanged(NameOf(SeFactura))
            End If
        End Set
    End Property

#End Region

#Region "Sin completar y fechas"

    ''' <summary>Algún pedido «Al completar el pedido» del grupo tiene líneas sin servir (sale sin marcar).</summary>
    Public ReadOnly Property SinCompletar As Boolean
        Get
            Return Grupo.SinCompletar OrElse If(Grupo.PedidosSinCompletar, New List(Of PedidoSinCompletarFinDeMesDTO)()).Any(Function(p) p IsNot Nothing)
        End Get
    End Property

    ''' <summary>«Pedido sin completar: quedan 3 líneas por servir en el pedido 930001.» (uno por pedido).</summary>
    Public ReadOnly Property TextoSinCompletar As String
        Get
            If Not SinCompletar Then
                Return Nothing
            End If
            Dim pedidos As List(Of PedidoSinCompletarFinDeMesDTO) = If(Grupo.PedidosSinCompletar, New List(Of PedidoSinCompletarFinDeMesDTO)()).Where(Function(p) p IsNot Nothing).ToList()
            If Not pedidos.Any() Then
                Return "Pedido sin completar: quedan líneas por servir en un pedido «Al completar el pedido»."
            End If
            Return String.Join(Environment.NewLine, pedidos.Select(Function(p)
                                                                         Return $"Pedido sin completar: {If(p.LineasPendientes = 1, "queda 1 línea", $"quedan {p.LineasPendientes} líneas")} por servir en el pedido {p.Pedido}."
                                                                     End Function))
        End Get
    End Property

    ''' <summary>La fecha del albarán más antiguo del grupo (Nothing si la API no manda las fechas).</summary>
    Public ReadOnly Property FechaAlbaranMasAntiguo As Date?
        Get
            Dim fechas = Pedidos.SelectMany(Function(p) p.AlbaranesDetalle).Where(Function(a) a.Fecha.HasValue).Select(Function(a) a.Fecha.Value)
            Return If(fechas.Any(), fechas.Min(), CType(Nothing, Date?))
        End Get
    End Property

#End Region

#Region "Qué se factura"

    Private _marcado As Boolean
    ''' <summary>La casilla «Facturar». Un grupo que supera el plazo legal no se puede marcar sin aceptarlo antes.</summary>
    Public Property Marcado As Boolean
        Get
            Return _marcado
        End Get
        Set(value As Boolean)
            If value AndAlso SuperaPlazoLegal AndAlso Not PlazoLegalAceptado Then
                value = False
            End If
            _marcadoAMano = True
            If SetProperty(_marcado, value) Then
                OnPropertyChanged(NameOf(SeFactura))
            Else
                OnPropertyChanged(NameOf(Marcado)) ' la casilla vuelve a su sitio si se ha rechazado
            End If
        End Set
    End Property

    Private _marcadoAMano As Boolean
    ''' <summary>Usted ha marcado o desmarcado la casilla (o aceptado el plazo legal): se respeta al actualizar.</summary>
    Public ReadOnly Property MarcadoAMano As Boolean
        Get
            Return _marcadoAMano
        End Get
    End Property

    Private _clienteExcluido As Boolean
    ''' <summary>El cliente no entra en este fin de mes (va en ClientesExcluidos): ninguno de sus grupos se factura.</summary>
    Public Property ClienteExcluido As Boolean
        Get
            Return _clienteExcluido
        End Get
        Set(value As Boolean)
            If SetProperty(_clienteExcluido, value) Then
                OnPropertyChanged(NameOf(PuedeMarcarse))
                OnPropertyChanged(NameOf(PuedeAceptarPlazoLegal))
                OnPropertyChanged(NameOf(SeFactura))
                OnPropertyChanged(NameOf(TextoAccionExcluir))
            End If
        End Set
    End Property

    ''' <summary>La casilla «Facturar aunque supere los 60 días» (no con el cliente excluido).</summary>
    Public ReadOnly Property PuedeAceptarPlazoLegal As Boolean
        Get
            Return SuperaPlazoLegal AndAlso Not ClienteExcluido
        End Get
    End Property

    Public ReadOnly Property PuedeMarcarse As Boolean
        Get
            Return Not ClienteExcluido AndAlso (Not SuperaPlazoLegal OrElse PlazoLegalAceptado)
        End Get
    End Property

    ''' <summary>Lo que de verdad se manda a facturar.</summary>
    Public ReadOnly Property SeFactura As Boolean
        Get
            Return Marcado AndAlso PuedeMarcarse
        End Get
    End Property

    Public ReadOnly Property TextoAccionExcluir As String
        Get
            Return If(ClienteExcluido, "Volver a incluir el cliente", "Excluir el cliente")
        End Get
    End Property

#End Region

#Region "Contactos"

    Public ReadOnly Property JuntarContactos As Boolean
        Get
            Return Grupo.JuntarContactos
        End Get
    End Property

    Private _clienteConVariosContactos As Boolean
    ''' <summary>Lo pone la pantalla: el cliente tiene en el fin de mes más de un contacto (o ya los junta).</summary>
    Public Property ClienteConVariosContactos As Boolean
        Get
            Return _clienteConVariosContactos
        End Get
        Set(value As Boolean)
            If SetProperty(_clienteConVariosContactos, value) Then
                OnPropertyChanged(NameOf(PuedeCambiarModoContactos))
            End If
        End Set
    End Property

    Public ReadOnly Property PuedeCambiarModoContactos As Boolean
        Get
            Return ClienteConVariosContactos OrElse JuntarContactos
        End Get
    End Property

    Public ReadOnly Property TextoModoContactos As String
        Get
            Return If(JuntarContactos, "Todos sus contactos en una factura", "Una factura por contacto")
        End Get
    End Property

    Public ReadOnly Property TextoAccionContactos As String
        Get
            Return If(JuntarContactos, "Una factura por contacto", "Juntar todos sus contactos en una factura")
        End Get
    End Property

#End Region

End Class

''' <summary>Sugerencia 1522: un pedido de un grupo de la vista previa (con sus albaranes), con la empresa para poder abrirlo.</summary>
Public Class PedidoFinDeMesFila
    Public Sub New(empresa As String, pedido As PedidoPreviaFinDeMesDTO)
        Me.Empresa = empresa
        Me.Pedido = pedido.Pedido
        Contacto = If(pedido.Contacto, String.Empty).Trim()
        Albaranes = If(pedido.Albaranes, New List(Of Integer)()).ToList()
        ' Con la fecha si la API la manda; los que no vengan en el detalle, sin fecha
        Dim detalle As List(Of AlbaranPreviaFinDeMesDTO) = If(pedido.AlbaranesDetalle, New List(Of AlbaranPreviaFinDeMesDTO)()).Where(Function(a) a IsNot Nothing).ToList()
        Dim sinDetalle = Albaranes.Where(Function(n) Not detalle.Any(Function(a) a.Numero = n)).Select(Function(n) New AlbaranPreviaFinDeMesDTO With {.Numero = n})
        AlbaranesDetalle = detalle.Concat(sinDetalle).OrderBy(Function(a) a.Fecha.GetValueOrDefault(Date.MaxValue)).ThenBy(Function(a) a.Numero).ToList()
        Lineas = pedido.Lineas
        BaseImponible = pedido.BaseImponible
        Total = pedido.Total
    End Sub

    Public ReadOnly Property Empresa As String
    Public ReadOnly Property Pedido As Integer
    Public ReadOnly Property Contacto As String
    Public ReadOnly Property Albaranes As IReadOnlyList(Of Integer)
    Public ReadOnly Property Lineas As Integer
    Public ReadOnly Property BaseImponible As Decimal
    Public ReadOnly Property Total As Decimal

    ''' <summary>Cada albarán con su fecha (ordenados por fecha).</summary>
    Public ReadOnly Property AlbaranesDetalle As IReadOnlyList(Of AlbaranPreviaFinDeMesDTO)

    ''' <summary>«700001 (03/11/2026), 700002 (05/11/2026)»; sin la fecha si la API no la manda.</summary>
    Public ReadOnly Property TextoAlbaranes As String
        Get
            Return String.Join(", ", AlbaranesDetalle.Select(Function(a) If(a.Fecha.HasValue, $"{a.Numero} ({a.Fecha.Value:dd/MM/yyyy})", a.Numero.ToString(CultureInfo.InvariantCulture))))
        End Get
    End Property
End Class

''' <summary>
''' Facturación, 01/12/26: «Cambiar forma y plazos de pago» de un grupo sin salir de la pantalla. Guarda lo elegido, el último
''' ensayo de la API (PUT …/FinDeMes/Grupos/Plazos con Ensayo = True) y para qué valores era, el error tal cual y si la API ha
''' dicho 409 (el grupo ha cambiado desde la vista previa: hay que «Actualizar»).
''' </summary>
Public Class EdicionPlazosFinDeMes
    Inherits ObservableObject

    Public Sub New(fila As GrupoFinDeMesFila)
        Me.Fila = fila
        FormaPagoOriginal = Limpio(fila.Grupo.FormaPago)
        PlazosPagoOriginal = Limpio(fila.Grupo.PlazosPago)
        _formaPago = FormaPagoOriginal
        _plazosPago = PlazosPagoOriginal
    End Sub

    Public ReadOnly Property Fila As GrupoFinDeMesFila
    Public ReadOnly Property FormaPagoOriginal As String
    Public ReadOnly Property PlazosPagoOriginal As String

    Public ReadOnly Property TextoTitulo As String
        Get
            Return $"Cambiar forma y plazos de pago · empresa {Fila.Empresa}, cliente {Fila.Cliente}/{Fila.Contacto} {Fila.Nombre} " &
                $"({Fila.NumeroPedidos} {If(Fila.NumeroPedidos = 1, "pedido", "pedidos")}; ahora {Fila.TextoPago})"
        End Get
    End Property

    Private _formaPago As String
    ''' <summary>La forma de pago elegida (el selector de formas de pago la escribe).</summary>
    Public Property FormaPago As String
        Get
            Return _formaPago
        End Get
        Set(value As String)
            If SetProperty(_formaPago, Limpio(value)) Then
                AlCambiarEleccion()
            End If
        End Set
    End Property

    Private _plazosPago As String
    ''' <summary>Los plazos de pago elegidos (el selector de plazos de pago los escribe).</summary>
    Public Property PlazosPago As String
        Get
            Return _plazosPago
        End Get
        Set(value As String)
            If SetProperty(_plazosPago, Limpio(value)) Then
                AlCambiarEleccion()
            End If
        End Set
    End Property

    Private Sub AlCambiarEleccion()
        OnPropertyChanged(NameOf(HayCambio))
        OnPropertyChanged(NameOf(EnsayoVigente))
        OnPropertyChanged(NameOf(TextoResultado))
    End Sub

    ''' <summary>Lo elegido es distinto de lo que tiene el grupo.</summary>
    Public ReadOnly Property HayCambio As Boolean
        Get
            Return Not String.IsNullOrEmpty(PlazosPago) AndAlso
                (Not String.Equals(FormaPago, FormaPagoOriginal, StringComparison.OrdinalIgnoreCase) OrElse
                 Not String.Equals(PlazosPago, PlazosPagoOriginal, StringComparison.OrdinalIgnoreCase))
        End Get
    End Property

    ''' <summary>La forma que se manda: Nothing si no cambia (la API la deja como está).</summary>
    Public ReadOnly Property FormaPagoAMandar As String
        Get
            Return If(String.IsNullOrEmpty(FormaPago) OrElse String.Equals(FormaPago, FormaPagoOriginal, StringComparison.OrdinalIgnoreCase), Nothing, FormaPago)
        End Get
    End Property

    Private _ensayando As Boolean
    Public Property Ensayando As Boolean
        Get
            Return _ensayando
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_ensayando, value)
        End Set
    End Property

    ''' <summary>Se ha cambiado la elección mientras había un ensayo en marcha: al terminar, se ensaya otra vez.</summary>
    Public Property EnsayoPendiente As Boolean

    Private _resultado As CambioPlazosGrupoFinDeMesDTO
    Private _formaEnsayada As String
    Private _plazosEnsayados As String

    ''' <summary>El último ensayo bueno de la API (Nothing si no hay o falló).</summary>
    Public ReadOnly Property Resultado As CambioPlazosGrupoFinDeMesDTO
        Get
            Return _resultado
        End Get
    End Property

    Public Sub FijarEnsayo(forma As String, plazos As String, resultado As CambioPlazosGrupoFinDeMesDTO)
        _formaEnsayada = Limpio(forma)
        _plazosEnsayados = Limpio(plazos)
        _resultado = resultado
        OnPropertyChanged(NameOf(Resultado))
        OnPropertyChanged(NameOf(EnsayoVigente))
        OnPropertyChanged(NameOf(TextoResultado))
    End Sub

    ''' <summary>El ensayo que se ve es el de lo que está elegido (si no, «Aplicar» no se deja).</summary>
    Public ReadOnly Property EnsayoVigente As Boolean
        Get
            Return _resultado IsNot Nothing AndAlso HayCambio AndAlso
                String.Equals(_formaEnsayada, FormaPago, StringComparison.OrdinalIgnoreCase) AndAlso
                String.Equals(_plazosEnsayados, PlazosPago, StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    ''' <summary>Cómo quedaría: vencimientos y días desde la entrega, si deja de superar (o pasa a superar) los 60 días, cada pedido y los avisos.</summary>
    Public ReadOnly Property TextoResultado As String
        Get
            If Not HayCambio Then
                Return "Elija la forma o los plazos de pago nuevos: se calculará cómo quedaría antes de aplicarlo."
            End If
            If Not EnsayoVigente Then
                Return Nothing
            End If
            Dim lineas As New List(Of String)
            Dim plazo As PlazoLegalFinDeMesDTO = _resultado.Grupo?.PlazoLegal
            Dim detalle As String = GrupoFinDeMesFila.TextoDetalleDe(plazo)
            If detalle IsNot Nothing Then
                lineas.Add("Con estos plazos: " & detalle)
            End If
            Dim superaAhora As Boolean = plazo IsNot Nothing AndAlso plazo.Supera
            If Fila.SuperaPlazoLegal AndAlso Not superaAhora AndAlso plazo IsNot Nothing AndAlso plazo.Calculable Then
                lineas.Add($"Deja de superar los {plazo.DiasMaximos} días desde la entrega.")
            ElseIf Not Fila.SuperaPlazoLegal AndAlso superaAhora Then
                lineas.Add($"Pasaría a superar los {plazo.DiasMaximos} días desde la entrega: para facturarlo habrá que aceptarlo.")
            End If
            lineas.AddRange(If(_resultado.Pedidos, New List(Of CambioPlazosPedidoFinDeMesDTO)()).Where(Function(p) p IsNot Nothing).Select(Function(p) p.TextoCambio))
            lineas.AddRange(If(_resultado.Avisos, New List(Of String)()).Where(Function(a) Not String.IsNullOrWhiteSpace(a)))
            Return String.Join(Environment.NewLine, lineas)
        End Get
    End Property

    Private _mensajeError As String
    ''' <summary>El texto de la API tal cual (400: forma o plazos que no existen, falta CCC, vencimientos a mano; 409: ha cambiado).</summary>
    Public Property MensajeError As String
        Get
            Return _mensajeError
        End Get
        Set(value As String)
            If SetProperty(_mensajeError, value) Then
                OnPropertyChanged(NameOf(HayMensajeError))
            End If
        End Set
    End Property

    Public ReadOnly Property HayMensajeError As Boolean
        Get
            Return Not String.IsNullOrWhiteSpace(MensajeError)
        End Get
    End Property

    Private _grupoCambiado As Boolean
    ''' <summary>La API ha dicho 409: el grupo ha cambiado desde la vista previa; hay que «Actualizar».</summary>
    Public Property GrupoCambiado As Boolean
        Get
            Return _grupoCambiado
        End Get
        Set(value As Boolean)
            Dim unused = SetProperty(_grupoCambiado, value)
        End Set
    End Property

    Private Shared Function Limpio(texto As String) As String
        Return If(String.IsNullOrWhiteSpace(texto), Nothing, texto.Trim())
    End Function
End Class

''' <summary>Carlos 01/12/26: un albarán del mes anterior sin facturar, para la pestaña de solo lectura (con «Abrir pedido»).</summary>
Public Class AlbaranPendienteFinDeMesFila
    Public Const TIPO_RETENIDO As String = "Retenido"
    Public Const TIPO_SIN_RETENER As String = "Sin retener"
    Public Const TIPO_BASE_CERO As String = "A 0 €"

    Public Property Tipo As String
    Public Property Empresa As String
    Public Property Cliente As String
    Public Property Nombre As String
    Public Property Albaran As Integer
    Public Property Fecha As Date?
    Public Property Pedido As Integer
    Public Property Base As Decimal
    ''' <summary>De la retención: el motivo y quién la puso (Nothing si no está retenido).</summary>
    Public Property Motivo As String
    Public Property Usuario As String

    ''' <summary>Las filas del informe: retenidos, no retenidos y, aparte, los de 0 €.</summary>
    Public Shared Function DesdeInforme(informe As InformeAlbaranesSinFacturarDTO) As List(Of AlbaranPendienteFinDeMesFila)
        Dim filas As New List(Of AlbaranPendienteFinDeMesFila)
        If informe Is Nothing Then
            Return filas
        End If
        For Each retenido As ClienteAlbaranesSinFacturarDTO In If(informe.Retenidos, New List(Of ClienteAlbaranesSinFacturarDTO)()).Where(Function(c) c IsNot Nothing)
            filas.AddRange(DeCliente(TIPO_RETENIDO, retenido))
        Next
        For Each sinRetener As ClienteAlbaranesSinFacturarDTO In If(informe.NoRetenidos, New List(Of ClienteAlbaranesSinFacturarDTO)()).Where(Function(c) c IsNot Nothing)
            filas.AddRange(DeCliente(TIPO_SIN_RETENER, sinRetener))
        Next
        For Each aCero As AlbaranSinFacturarDTO In If(informe.AlbaranesBaseCero, New List(Of AlbaranSinFacturarDTO)()).Where(Function(a) a IsNot Nothing)
            filas.Add(New AlbaranPendienteFinDeMesFila With {
                .Tipo = TIPO_BASE_CERO, .Empresa = Limpio(aCero.Empresa), .Cliente = Limpio(aCero.Cliente), .Albaran = aCero.Numero,
                .Fecha = aCero.Fecha, .Pedido = aCero.Pedido, .Base = aCero.Base})
        Next
        Return filas
    End Function

    Private Shared Function DeCliente(queEs As String, delCliente As ClienteAlbaranesSinFacturarDTO) As IEnumerable(Of AlbaranPendienteFinDeMesFila)
        Return If(delCliente.Albaranes, New List(Of AlbaranSinFacturarDTO)()).Where(Function(a) a IsNot Nothing).Select(Function(a) New AlbaranPendienteFinDeMesFila With {
            .Tipo = queEs, .Empresa = Limpio(If(a.Empresa, delCliente.Empresa)), .Cliente = Limpio(If(a.Cliente, delCliente.Cliente)), .Nombre = Limpio(delCliente.Nombre),
            .Albaran = a.Numero, .Fecha = a.Fecha, .Pedido = a.Pedido, .Base = a.Base, .Motivo = delCliente.Motivo, .Usuario = delCliente.Usuario})
    End Function

    Private Shared Function Limpio(texto As String) As String
        Return If(texto, String.Empty).Trim()
    End Function
End Class

Public Class PrepagoDTO
    ''' <summary>Medida 3 de los prepagos (NestoAPI, 01/12/26): el valor de <see cref="Origen"/> de los prepagos que crea CanalesExternos
    ''' (OrigenesPrepago.CANAL_EXTERNO de la API).</summary>
    Public Const ORIGEN_CANAL_EXTERNO As String = "CANAL_EXTERNO"

    ''' <summary>La ayuda de los prepagos automáticos en el detalle del pedido.</summary>
    Public Const TEXTO_AYUDA_AUTOMATICO As String = "Cobro automático: es lo que hay en el banco y no se puede modificar."

    Public Property Importe As Decimal
    Public Property Factura As String
    Public Property CuentaContable As String
    Public Property ConceptoAdicional As String
    Public Property Pedido As Integer

    ''' <summary>
    ''' Medida 3 de los prepagos (PrepagoDTO.Origen de NestoAPI, 01/12/26): de dónde viene. Nothing = puesto a mano; «APP», «ENLACE_TPV»,
    ''' «PAGO_PLAZOS» o «CANAL_EXTERNO» = automático (dinero que ya está en el banco: la API rechaza con 400 que se cambie su importe, cuenta
    ''' o fecha de cobro, o que se quite). Se conserva y se reenvía tal cual en el PUT; en uno que ya existe la API lo ignora.
    ''' </summary>
    Public Property Origen As String

    ''' <summary>
    ''' NestoAPI#860 (Carlos 04/12/26, en el Detalle del pedido): el día real del cobro (Prepagos.FechaCobro), con el que se contabiliza al
    ''' facturar. Nothing = sin fecha (al contabilizar, la de la factura). Se reenvía tal cual en el PUT: la API no lo cambia si es el mismo
    ''' día. Solo se puede cambiar en los puestos a mano y sin facturar (<see cref="PuedeCambiarFechaCobro"/>); nunca posterior a hoy (400).
    ''' </summary>
    Public Property FechaCobro As Date?

    ''' <summary>Carlos 21/12/26: el Id del prepago (Prepagos.Id) que trae el GET del pedido, para «Pasar al extracto». Nothing en uno nuevo.</summary>
    Public Property Id As Integer?

    ''' <summary>
    ''' Carlos 21/12/26: la API dice si este usuario puede «Pasar al extracto» este prepago (sin factura, importe distinto de 0 y
    ''' Administración, Dirección o Informática). Solo lectura: la API lo ignora al guardar.
    ''' </summary>
    Public Property PuedePasarAlExtracto As Boolean

    ''' <summary>
    ''' Carlos 04/12/26: la fecha de cobro solo se toca en un prepago puesto a mano (las transferencias que apunta Aida, para que cuadre con
    ''' el banco al conciliar) y sin facturar. Los automáticos traen la del banco y los facturados ya están contabilizados (la API rechaza
    ''' con 400 que se cambie la de unos u otros).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property PuedeCambiarFechaCobro As Boolean
        Get
            Return Not EsAutomatico AndAlso String.IsNullOrWhiteSpace(Factura)
        End Get
    End Property

    ''' <summary>Los orígenes que la API conoce (OrigenesPrepago.TODOS); uno desconocido la API lo trata como puesto a mano.</summary>
    Public Shared ReadOnly OrigenesAutomaticos As String() = {"APP", "ENLACE_TPV", "PAGO_PLAZOS", ORIGEN_CANAL_EXTERNO}

    ''' <summary>
    ''' Con un origen conocido (como ReglaPrepagoAutomatico.EsAutomatico de la API): no se puede tocar importe, cuenta ni fecha, ni quitar.
    ''' En Nesto tampoco el concepto, porque es la clave con la que la API empareja los prepagos del PUT (cambiarlo sería quitarlo).
    ''' </summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property EsAutomatico As Boolean
        Get
            Return OrigenesAutomaticos.Contains(If(Origen, String.Empty).Trim().ToUpperInvariant())
        End Get
    End Property

    ''' <summary>Lo que se enseña en la columna «Origen» del detalle del pedido (vacío si es a mano).</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property TextoOrigen As String
        Get
            Select Case If(Origen, String.Empty).Trim().ToUpperInvariant()
                Case String.Empty
                    Return String.Empty
                Case "APP"
                    Return "App"
                Case "ENLACE_TPV"
                    Return "Enlace de pago"
                Case "PAGO_PLAZOS"
                    Return "Pago a plazos"
                Case ORIGEN_CANAL_EXTERNO
                    Return "Canal externo"
                Case Else
                    Return String.Empty
            End Select
        End Get
    End Property

    ''' <summary>La ayuda de la fila: solo en los automáticos.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property AyudaOrigen As String
        Get
            Return If(EsAutomatico, TEXTO_AYUDA_AUTOMATICO, Nothing)
        End Get
    End Property
End Class

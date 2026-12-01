Imports System
Imports System.Collections.Generic
Imports Newtonsoft.Json

Namespace Models.Facturas
    ''' <summary>
    ''' NestoAPI#727: body de POST api/FacturacionRutas/FinDeMes y, sugerencia 1522, de POST api/FacturacionRutas/FinDeMes/Previa
    ''' (mismo contrato que FacturarFinDeMesRequestDTO de la API). Las listas que no se mandan van como ausentes, no como null.
    ''' </summary>
    Public Class FacturarFinDeMesRequestDTO
        ''' <summary>Por defecto (Nothing), la empresa por defecto. La API no tiene «todas»: una llamada por empresa.</summary>
        Public Property Empresa As String
        ''' <summary>yyyy-MM-dd. Entran los albaranes de ese día incluido. Nothing = hoy (todos los albaranes).</summary>
        Public Property FechaCorte As String
        ''' <summary>Opcional: solo este cliente.</summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property Cliente As String
        ''' <summary>Opcional (exige Cliente): solo los pedidos de este contacto.</summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property Contacto As String
        ''' <summary>Sugerencia 1522: clientes que no entran (salen en Saltados con «Excluido al lanzar el fin de mes»).</summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property ClientesExcluidos As List(Of String)
        ''' <summary>Sugerencia 1522 (solo al facturar): los grupos revisados en la previa, con su clave y su huella.</summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property GruposConfirmados As List(Of GrupoConfirmadoFinDeMesDTO)
        ''' <summary>
        ''' Plazo legal de 60 días (Ley 3/2004): las claves de los grupos que superan el plazo y que el usuario ha aceptado facturar
        ''' igualmente. Solo cuenta con GruposConfirmados; el que supera y no está aquí sale en Saltados con PLAZO_LEGAL_SIN_ACEPTAR.
        ''' </summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property PlazoLegalAceptado As List(Of String)
    End Class

    ''' <summary>Sugerencia 1522: un grupo de la vista previa que el usuario confirma (Clave y Huella tal cual vinieron).</summary>
    Public Class GrupoConfirmadoFinDeMesDTO
        Public Property Clave As String
        Public Property Huella As String
    End Class

    ''' <summary>Sugerencia 1522: body de PUT api/FacturacionRutas/FinDeMes/Clientes/{cliente}.</summary>
    Public Class ClienteFinDeMesRequestDTO
        Public Property Empresa As String
        ''' <summary>True = todos sus contactos en una factura a la ficha principal; False = una factura por contacto (por defecto).</summary>
        Public Property JuntarContactos As Boolean
    End Class

    ''' <summary>Sugerencia 1522: respuesta de GET/PUT api/FacturacionRutas/FinDeMes/Clientes/{cliente} (PreferenciaClienteFinDeMes).</summary>
    Public Class PreferenciaClienteFinDeMesDTO
        Public Property Empresa As String
        Public Property Cliente As String
        Public Property JuntarContactos As Boolean
        ''' <summary>True = no tiene fila: una factura por contacto.</summary>
        Public Property PorDefecto As Boolean
        Public Property Usuario As String
        Public Property Fecha As DateTime?
    End Class

    ''' <summary>
    ''' NestoAPI#727: resultado de facturar el fin de mes (ResultadoFacturacionFinDeMes de la API). Cada grupo va aislado:
    ''' un error en uno no para a los demás.
    ''' </summary>
    Public Class ResultadoFacturacionFinDeMesDTO
        Public Property Empresa As String
        Public Property FechaCorte As DateTime
        Public Property Facturas As List(Of FacturaFinDeMesDTO) = New List(Of FacturaFinDeMesDTO)
        ''' <summary>Grupos que no se han tocado y por qué (P.O. obligatorio, excluido, huella cambiada, sin confirmar…).</summary>
        Public Property Saltados As List(Of ClienteFinDeMesSaltadoDTO) = New List(Of ClienteFinDeMesSaltadoDTO)
        Public Property Errores As List(Of ErrorFinDeMesDTO) = New List(Of ErrorFinDeMesDTO)
        ''' <summary>Sugerencia 1522: avisos generales (falta la tabla de preferencias, grupos de la previa que ya no están…).</summary>
        Public Property Avisos As List(Of String) = New List(Of String)
    End Class

    Public Class FacturaFinDeMesDTO
        Public Property Empresa As String
        Public Property Cliente As String
        ''' <summary>Sugerencia 1522: el contacto a cuyo nombre sale la factura.</summary>
        Public Property Contacto As String
        ''' <summary>Sugerencia 1522: la clave del grupo (la misma que en la vista previa).</summary>
        Public Property Clave As String
        Public Property PedidoDestino As Integer
        Public Property PedidosReunidos As List(Of Integer) = New List(Of Integer)
        Public Property LineasMovidas As Integer
        Public Property NumeroFactura As String
        ''' <summary>Algo que revisar aunque la factura esté hecha (o Nothing).</summary>
        Public Property Aviso As String
        ''' <summary>Plazo legal de 60 días de la factura creada (Nothing si no lo supera o la API no lo manda).</summary>
        Public Property PlazoLegal As PlazoLegalFinDeMesDTO

        ''' <summary>El texto del plazo legal si la factura lo supera (Nothing si no).</summary>
        Public ReadOnly Property TextoPlazoLegal As String
            Get
                Return If(PlazoLegal IsNot Nothing AndAlso PlazoLegal.Supera, PlazoLegal.Texto, Nothing)
            End Get
        End Property

        Public ReadOnly Property TextoPedidosReunidos As String
            Get
                Return If(PedidosReunidos Is Nothing, String.Empty, String.Join(", ", PedidosReunidos))
            End Get
        End Property
    End Class

    Public Class ClienteFinDeMesSaltadoDTO
        Public Property Empresa As String
        Public Property Cliente As String
        ''' <summary>Sugerencia 1522: el contacto del grupo (Nothing si junta sus contactos o si es un salto por P.O.).</summary>
        Public Property Contacto As String
        ''' <summary>Sugerencia 1522: la clave del grupo (Nothing en los pedidos con P.O. de la vista previa).</summary>
        Public Property Clave As String
        Public Property Pedidos As List(Of Integer) = New List(Of Integer)
        Public Property Motivo As String
        ''' <summary>PLAZO_LEGAL_SIN_ACEPTAR (supera los 60 días y no se aceptó), RETENIDO (cliente retenido hasta el día 15) o Nothing.</summary>
        Public Property Codigo As String
        ''' <summary>Con PLAZO_LEGAL_SIN_ACEPTAR, el bloque del plazo legal del grupo.</summary>
        Public Property PlazoLegal As PlazoLegalFinDeMesDTO

        Public ReadOnly Property TextoPedidos As String
            Get
                Return If(Pedidos Is Nothing, String.Empty, String.Join(", ", Pedidos))
            End Get
        End Property

        ''' <summary>El primer pedido del salto, para «Abrir pedido» (0 si no trae ninguno).</summary>
        Public ReadOnly Property PrimerPedido As Integer
            Get
                Return If(Pedidos Is Nothing OrElse Pedidos.Count = 0, 0, Pedidos(0))
            End Get
        End Property
    End Class

    Public Class ErrorFinDeMesDTO
        Public Property Empresa As String
        Public Property Cliente As String
        ''' <summary>Sugerencia 1522: el contacto del grupo (Nothing si junta sus contactos).</summary>
        Public Property Contacto As String
        ''' <summary>Sugerencia 1522: la clave del grupo.</summary>
        Public Property Clave As String
        ''' <summary>El pedido en el que ya se han reunido los albaranes (si el error es al facturar), o Nothing.</summary>
        Public Property PedidoDestino As Integer?
        Public Property Mensaje As String
    End Class

    ''' <summary>
    ''' Sugerencia 1522: la vista previa del fin de mes (POST api/FacturacionRutas/FinDeMes/Previa, PreviaFinDeMes de la API). No
    ''' escribe nada y sale del mismo código que la ejecución.
    ''' </summary>
    Public Class PreviaFinDeMesDTO
        Public Property Empresa As String
        Public Property FechaCorte As DateTime
        ''' <summary>Una entrada por factura que se haría.</summary>
        Public Property Grupos As List(Of GrupoPreviaFinDeMesDTO) = New List(Of GrupoPreviaFinDeMesDTO)
        Public Property Saltados As List(Of ClienteFinDeMesSaltadoDTO) = New List(Of ClienteFinDeMesSaltadoDTO)
        Public Property Errores As List(Of ErrorFinDeMesDTO) = New List(Of ErrorFinDeMesDTO)
        Public Property Avisos As List(Of String) = New List(Of String)
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
        ''' <summary>Plazo legal de 60 días: cuántos grupos lo superan y sus claves (la pantalla mira PlazoLegal.Supera de cada grupo).</summary>
        Public Property GruposQueSuperanPlazoLegal As ResumenPlazoLegalFinDeMesDTO
        ''' <summary>Los grupos con pedidos «Al completar el pedido» sin completar (la pantalla los deja sin marcar).</summary>
        Public Property GruposSinCompletar As ResumenGruposFinDeMesDTO
        ''' <summary>Clientes retenidos del fin de mes (no se facturan; salen en Saltados con Codigo = RETENIDO).</summary>
        Public Property Retenidos As List(Of RetenidoFinDeMesDTO) = New List(Of RetenidoFinDeMesDTO)
    End Class

    Public Class GrupoPreviaFinDeMesDTO
        ''' <summary>Se devuelve tal cual en GruposConfirmados para facturar.</summary>
        Public Property Clave As String
        ''' <summary>Resumen de lo que se reúne: si cambia entre la previa y la ejecución, no se factura.</summary>
        Public Property Huella As String
        Public Property Empresa As String
        Public Property Cliente As String
        ''' <summary>El contacto a cuyo nombre saldría la factura.</summary>
        Public Property Contacto As String
        ''' <summary>True = el cliente junta sus contactos en una factura a la ficha principal.</summary>
        Public Property JuntarContactos As Boolean
        ''' <summary>Los contactos de los pedidos que se reúnen (uno solo si es una factura por contacto).</summary>
        Public Property ContactosIncluidos As List(Of String) = New List(Of String)
        Public Property IVA As String
        Public Property PedidoDestino As Integer
        Public Property Pedidos As List(Of PedidoPreviaFinDeMesDTO) = New List(Of PedidoPreviaFinDeMesDTO)
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
        Public Property FormaPago As String
        Public Property PlazosPago As String
        Public Property Nombre As String
        Public Property Direccion As String
        Public Property CodigoPostal As String
        Public Property Poblacion As String
        Public Property Provincia As String
        ''' <summary>Algo que revisar (o Nothing).</summary>
        Public Property Aviso As String
        ''' <summary>Plazo legal de 60 días desde la entrega (Ley 3/2004). Nothing si la API no lo manda.</summary>
        Public Property PlazoLegal As PlazoLegalFinDeMesDTO
        ''' <summary>Algún pedido del grupo es «Al completar el pedido» y tiene líneas sin servir.</summary>
        Public Property SinCompletar As Boolean
        Public Property PedidosSinCompletar As List(Of PedidoSinCompletarFinDeMesDTO) = New List(Of PedidoSinCompletarFinDeMesDTO)
    End Class

    Public Class PedidoSinCompletarFinDeMesDTO
        Public Property Pedido As Integer
        Public Property LineasPendientes As Integer
    End Class

    Public Class PedidoPreviaFinDeMesDTO
        Public Property Pedido As Integer
        Public Property Contacto As String
        ''' <summary>Los números de albarán (distintos) de las líneas que entran.</summary>
        Public Property Albaranes As List(Of Integer) = New List(Of Integer)
        ''' <summary>Cada albarán con su fecha (la más antigua de sus líneas que entran).</summary>
        Public Property AlbaranesDetalle As List(Of AlbaranPreviaFinDeMesDTO) = New List(Of AlbaranPreviaFinDeMesDTO)
        Public Property Lineas As Integer
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
    End Class

    Public Class AlbaranPreviaFinDeMesDTO
        Public Property Numero As Integer
        Public Property Fecha As DateTime?
    End Class

    ''' <summary>
    ''' Plazo legal de pago (Ley 3/2004: no más de 60 días naturales desde la entrega), PlazoLegalPago de la API: del albarán más
    ''' antiguo de la factura al último vencimiento previsto. Calculable = False: no se ha podido calcular (no bloquea).
    ''' </summary>
    Public Class PlazoLegalFinDeMesDTO
        Public Property Calculable As Boolean
        Public Property Supera As Boolean
        Public Property DiasMaximos As Integer = 60
        Public Property AlbaranMasAntiguo As Integer?
        Public Property FechaEntregaMasAntigua As DateTime?
        Public Property UltimoVencimiento As DateTime?
        Public Property Dias As Integer
        Public Property DiasDeExceso As Integer
        Public Property Vencimientos As List(Of DateTime) = New List(Of DateTime)
        Public Property FormaPago As String
        Public Property PlazosPago As String
        Public Property Texto As String
    End Class

    ''' <summary>GruposQueSuperanPlazoLegal de la previa (ResumenPlazoLegalFinDeMes de la API).</summary>
    Public Class ResumenPlazoLegalFinDeMesDTO
        Public Property Cantidad As Integer
        Public Property Claves As List(Of String) = New List(Of String)
        Public Property DiasMaximos As Integer = 60
    End Class

    ''' <summary>GruposSinCompletar de la previa (ResumenGruposFinDeMes de la API).</summary>
    Public Class ResumenGruposFinDeMesDTO
        Public Property Cantidad As Integer
        Public Property Claves As List(Of String) = New List(Of String)
    End Class

    ''' <summary>
    ''' Un cliente retenido del fin de mes: RetenidoFinDeMes de la previa y RetencionFinDeMesDTO del PUT de retenciones (que además
    ''' trae Fecha y DiasHastaTope). Mes = día 1 del mes de los albaranes retenidos; FechaTope = día 15 del mes siguiente.
    ''' </summary>
    Public Class RetenidoFinDeMesDTO
        Public Property Empresa As String
        Public Property Cliente As String
        Public Property Nombre As String
        Public Property Mes As DateTime
        Public Property Motivo As String
        Public Property Usuario As String
        Public Property Fecha As DateTime?
        Public Property FechaTope As DateTime
        Public Property DiasHastaTope As Integer?
        Public Property Albaranes As List(Of AlbaranSinFacturarDTO) = New List(Of AlbaranSinFacturarDTO)
        Public Property Base As Decimal

        Public ReadOnly Property NumeroAlbaranes As Integer
            Get
                Return If(Albaranes Is Nothing, 0, Albaranes.Count)
            End Get
        End Property

        ''' <summary>«noviembre de 2026».</summary>
        Public ReadOnly Property TextoMes As String
            Get
                Return Mes.ToString("MMMM 'de' yyyy", Globalization.CultureInfo.GetCultureInfo("es-ES"))
            End Get
        End Property
    End Class

    ''' <summary>Un albarán sin facturar (AlbaranSinFacturar de la API).</summary>
    Public Class AlbaranSinFacturarDTO
        Public Property Empresa As String
        Public Property Cliente As String
        Public Property Numero As Integer
        Public Property Fecha As DateTime?
        Public Property Pedido As Integer
        Public Property Base As Decimal
        Public Property BaseCero As Boolean
    End Class

    ''' <summary>Los albaranes sin facturar de un cliente y, si la tiene, su retención (ClienteAlbaranesSinFacturar de la API).</summary>
    Public Class ClienteAlbaranesSinFacturarDTO
        Public Property Empresa As String
        Public Property Cliente As String
        Public Property Nombre As String
        Public Property Albaranes As List(Of AlbaranSinFacturarDTO) = New List(Of AlbaranSinFacturarDTO)
        Public Property Base As Decimal
        Public Property Motivo As String
        Public Property Usuario As String
        Public Property FechaRetencion As DateTime?
        Public Property Retenido As Boolean
    End Class

    ''' <summary>
    ''' GET api/FacturacionRutas/AlbaranesMesAnteriorSinFacturar (InformeAlbaranesSinFacturar de la API): los albaranes de un mes que
    ''' siguen sin facturar, retenidos y no retenidos, y aparte los de 0 €, con el tope del día 15.
    ''' </summary>
    Public Class InformeAlbaranesSinFacturarDTO
        Public Property Mes As DateTime
        Public Property FechaTope As DateTime
        Public Property DiasHastaTope As Integer
        Public Property Texto As String
        Public Property Retenidos As List(Of ClienteAlbaranesSinFacturarDTO) = New List(Of ClienteAlbaranesSinFacturarDTO)
        Public Property NoRetenidos As List(Of ClienteAlbaranesSinFacturarDTO) = New List(Of ClienteAlbaranesSinFacturarDTO)
        Public Property AlbaranesBaseCero As List(Of AlbaranSinFacturarDTO) = New List(Of AlbaranSinFacturarDTO)
        Public Property Albaranes As Integer
        Public Property Base As Decimal
    End Class

    ''' <summary>Body de PUT api/FacturacionRutas/FinDeMes/Grupos/Plazos (CambiarPlazosGrupoFinDeMesRequestDTO de la API).</summary>
    Public Class CambiarPlazosGrupoFinDeMesRequestDTO
        Public Property Empresa As String
        ''' <summary>yyyy-MM-dd, la MISMA de la vista previa.</summary>
        Public Property FechaCorte As String
        Public Property Clave As String
        Public Property Huella As String
        ''' <summary>Nothing = no cambia la forma de pago.</summary>
        Public Property FormaPago As String
        Public Property PlazosPago As String
        ''' <summary>True = no graba nada: dice cómo quedaría el grupo.</summary>
        Public Property Ensayo As Boolean
    End Class

    ''' <summary>Respuesta de PUT …/FinDeMes/Grupos/Plazos (CambioPlazosGrupoFinDeMes de la API).</summary>
    Public Class CambioPlazosGrupoFinDeMesDTO
        Public Property Ensayo As Boolean
        ''' <summary>El grupo recalculado, con su Huella nueva y su PlazoLegal.</summary>
        Public Property Grupo As GrupoPreviaFinDeMesDTO
        Public Property Pedidos As List(Of CambioPlazosPedidoFinDeMesDTO) = New List(Of CambioPlazosPedidoFinDeMesDTO)
        Public Property Avisos As List(Of String) = New List(Of String)
    End Class

    Public Class CambioPlazosPedidoFinDeMesDTO
        Public Property Pedido As Integer
        Public Property FormaPagoAnterior As String
        Public Property PlazosPagoAnterior As String
        Public Property PrimerVencimientoAnterior As DateTime?
        Public Property FormaPago As String
        Public Property PlazosPago As String
        Public Property PrimerVencimiento As DateTime?
        Public Property CccCambiada As Boolean

        ''' <summary>«RCB 1/30 (1.er vto. 30/12/2026) → RCB 3/30/60/90 (1.er vto. 30/12/2026)», más «CCC cambiada».</summary>
        Public ReadOnly Property TextoCambio As String
            Get
                Dim antes As String = TextoPago(FormaPagoAnterior, PlazosPagoAnterior, PrimerVencimientoAnterior)
                Dim despues As String = TextoPago(FormaPago, PlazosPago, PrimerVencimiento)
                Return $"Pedido {Pedido}: {antes} → {despues}" & If(CccCambiada, " · cambia la cuenta (CCC)", String.Empty)
            End Get
        End Property

        Private Shared Function TextoPago(forma As String, plazos As String, primerVto As DateTime?) As String
            Dim texto As String = String.Join(" ", {forma, plazos}.Where(Function(p) Not String.IsNullOrWhiteSpace(p)).Select(Function(p) p.Trim()))
            If primerVto.HasValue Then
                texto &= $" (1.er vto. {primerVto.Value:dd/MM/yyyy})"
            End If
            Return texto
        End Function
    End Class

    ''' <summary>Body de PUT api/FacturacionRutas/FinDeMes/Retenciones/{cliente} (RetencionFinDeMesRequestDTO de la API).</summary>
    Public Class RetencionFinDeMesRequestDTO
        Public Property Empresa As String
        ''' <summary>yyyy-MM. Nothing = el de la API (hasta el día 15, el mes anterior; después, el actual).</summary>
        <JsonProperty(NullValueHandling:=NullValueHandling.Ignore)>
        Public Property Mes As String
        Public Property Motivo As String
    End Class
End Namespace

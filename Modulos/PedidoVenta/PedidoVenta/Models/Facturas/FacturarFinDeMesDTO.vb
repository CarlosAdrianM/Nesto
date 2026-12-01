Imports System
Imports System.Collections.Generic
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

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
        ''' Plazo legal de 60 días (Ley 3/2004; en la API, rama aún sin mezclar): las claves de los grupos que superan el plazo y
        ''' que el usuario ha aceptado facturar igualmente. Una API que no lo conozca lo ignora.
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
        ''' <summary>Plazo legal (rama de la API sin mezclar): p. ej. PLAZO_LEGAL_SIN_ACEPTAR. Nothing si la API no lo manda.</summary>
        Public Property Codigo As String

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
        ''' <summary>
        ''' Plazo legal (rama de la API sin mezclar): no se sabe aún si será un número o una lista, así que se lee sin tipo y la
        ''' pantalla no depende de él (cuenta los grupos con PlazoLegal.Supera).
        ''' </summary>
        Public Property GruposQueSuperanPlazoLegal As JToken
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
        ''' <summary>Plazo legal de 60 días (rama de la API sin mezclar): Nothing si la API no lo manda.</summary>
        Public Property PlazoLegal As PlazoLegalFinDeMesDTO
    End Class

    Public Class PedidoPreviaFinDeMesDTO
        Public Property Pedido As Integer
        Public Property Contacto As String
        ''' <summary>Los números de albarán (distintos) de las líneas que entran.</summary>
        Public Property Albaranes As List(Of Integer) = New List(Of Integer)
        Public Property Lineas As Integer
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
    End Class

    ''' <summary>
    ''' Plazo legal (Ley 3/2004: no se puede cobrar a más de 60 días desde la entrega). En la API, rama aún sin mezclar: todos
    ''' los campos opcionales, para que un nombre que llegue distinto o que no llegue no rompa la lectura.
    ''' </summary>
    Public Class PlazoLegalFinDeMesDTO
        Public Property FechaEntregaMasAntigua As DateTime?
        Public Property UltimoVencimiento As DateTime?
        Public Property Dias As Integer?
        Public Property DiasDeExceso As Integer?
        Public Property Supera As Boolean
        Public Property Texto As String
    End Class
End Namespace

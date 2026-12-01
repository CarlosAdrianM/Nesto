Imports System
Imports System.Collections.Generic
Imports Nesto.Infrastructure.Shared
Imports Newtonsoft.Json.Linq

Namespace Models.Facturas
    ''' <summary>
    ''' Carlos 01/12/26 (Dirección): cuerpo de POST api/Facturas/FacturarLoServido (FacturarLoServidoRequestDTO de la API).
    ''' </summary>
    Public Class FacturarLoServidoRequestDTO
        Public Property Empresa As String
        Public Property Pedido As Integer
        ''' <summary>True = no escribe nada: qué entraría, qué se queda y el plazo legal.</summary>
        Public Property Ensayo As Boolean
        ''' <summary>
        ''' Nothing = no se sabe confirmar (la API factura y lo apunta «sin confirmación»); False = si supera los 60 días, 409
        ''' PLAZO_LEGAL_SIN_ACEPTAR sin facturar; True = factura y consta como aceptado. Nesto manda siempre True o False.
        ''' </summary>
        Public Property PlazoLegalAceptado As Boolean?
    End Class

    ''' <summary>Una línea del pedido en «Facturar lo servido» (LineaFacturarLoServidoDTO de la API).</summary>
    Public Class LineaFacturarLoServidoDTO
        Public Property Linea As Integer
        Public Property Producto As String
        Public Property Descripcion As String
        Public Property Cantidad As Short
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
        Public Property Estado As Short
        Public Property Picking As Integer?
    End Class

    ''' <summary>Un albarán que entra en la factura, con sus líneas (AlbaranFacturarLoServidoDTO de la API).</summary>
    Public Class AlbaranFacturarLoServidoDTO
        Public Property Albaran As Integer?
        Public Property Fecha As DateTime?
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
        Public Property Lineas As List(Of LineaFacturarLoServidoDTO) = New List(Of LineaFacturarLoServidoDTO)
    End Class

    ''' <summary>
    ''' Carlos 01/12/26: respuesta de POST api/Facturas/FacturarLoServido (FacturarLoServidoDTO de la API), la misma en el ensayo y
    ''' al facturar. El plazo legal es el PlazoLegalPago de la API (el mismo bloque que en el fin de mes).
    ''' </summary>
    Public Class FacturarLoServidoDTO
        Public Property Empresa As String
        Public Property Pedido As Integer
        Public Property Ensayo As Boolean
        Public Property Cliente As String
        Public Property Contacto As String
        Public Property ModoFacturacion As String
        Public Property SePuedeFacturar As Boolean
        Public Property Motivo As String
        Public Property Albaranes As List(Of AlbaranFacturarLoServidoDTO) = New List(Of AlbaranFacturarLoServidoDTO)
        Public Property BaseImponible As Decimal
        Public Property Total As Decimal
        Public Property LineasPendientes As List(Of LineaFacturarLoServidoDTO) = New List(Of LineaFacturarLoServidoDTO)
        Public Property BaseImponiblePendiente As Decimal
        Public Property TotalPendiente As Decimal
        Public Property FormaPago As String
        Public Property PlazosPago As String
        Public Property Vencimientos As List(Of DateTime) = New List(Of DateTime)
        Public Property PlazoLegal As PlazoLegalFinDeMesDTO
        Public Property NumeroFactura As String
        Public Property EmpresaFactura As String
        Public Property Avisos As List(Of String) = New List(Of String)
    End Class

    ''' <summary>
    ''' Carlos 01/12/26: la API no ha facturado (CrearFactura o FacturarLoServido). <see cref="Exception.Message"/> es lo de siempre
    ''' (HttpErrorHelper, con el código delante); <see cref="TextoApi"/> es el texto de la API tal cual, sin nada delante;
    ''' <see cref="Codigo"/> el código del sobre de GlobalExceptionFilter (o Nothing) y, con PLAZO_LEGAL_SIN_ACEPTAR, el bloque del
    ''' plazo legal en <see cref="PlazoLegal"/> (de <c>error.details.PlazoLegal</c>).
    ''' </summary>
    Public Class ErrorApiFacturacionException
        Inherits InvalidOperationException

        Public Const CODIGO_PLAZO_LEGAL_SIN_ACEPTAR As String = "PLAZO_LEGAL_SIN_ACEPTAR"
        Public Const CODIGO_AL_COMPLETAR_CON_PENDIENTES As String = "FACTURACION_AL_COMPLETAR_CON_PENDIENTES"
        Public Const CODIGO_FACTURAR_LO_SERVIDO_NO_SE_PUEDE As String = "FACTURAR_LO_SERVIDO_NO_SE_PUEDE"
        Public Const CODIGO_PO_NO_ENTERA As String = "FACTURACION_PO_NO_ENTERA"

        Public Sub New(statusCode As Net.HttpStatusCode, mensaje As String, textoApi As String, codigo As String, plazoLegal As PlazoLegalFinDeMesDTO)
            MyBase.New(mensaje)
            Me.StatusCode = statusCode
            Me.TextoApi = If(String.IsNullOrWhiteSpace(textoApi), mensaje, textoApi)
            Me.Codigo = codigo
            Me.PlazoLegal = plazoLegal
        End Sub

        Public ReadOnly Property StatusCode As Net.HttpStatusCode
        Public ReadOnly Property TextoApi As String
        Public ReadOnly Property Codigo As String
        Public ReadOnly Property PlazoLegal As PlazoLegalFinDeMesDTO

        ''' <summary>El 409 de los 60 días: se puede repetir con PlazoLegalAceptado = True si el usuario lo acepta.</summary>
        Public ReadOnly Property EsPlazoLegalSinAceptar As Boolean
            Get
                Return String.Equals(Codigo, CODIGO_PLAZO_LEGAL_SIN_ACEPTAR, StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

        ''' <summary>
        ''' Lo que contesta la API cuando no factura: el sobre { error: { code, message, details } }, un texto JSON (403) o
        ''' { Message } (400). Nunca lanza.
        ''' </summary>
        Public Shared Function Desde(statusCode As Net.HttpStatusCode, cuerpo As String) As ErrorApiFacturacionException
            Dim mensaje As String = If(String.IsNullOrWhiteSpace(cuerpo),
                $"La API no ha podido facturar ({CInt(statusCode)} {statusCode}).",
                HttpErrorHelper.ParsearErrorHttp(cuerpo))
            Dim texto As String = mensaje
            Dim codigo As String = Nothing
            Dim plazoLegal As PlazoLegalFinDeMesDTO = Nothing
            Try
                Dim objeto = TryCast(JToken.Parse(cuerpo), JObject)
                Dim errorObj = TryCast(objeto?("error"), JObject)
                If errorObj IsNot Nothing Then
                    codigo = errorObj("code")?.ToString()
                    Dim textoSobre As String = errorObj("message")?.ToString()
                    If Not String.IsNullOrWhiteSpace(textoSobre) Then
                        texto = textoSobre
                    End If
                    Dim detalles = TryCast(errorObj("details"), JObject)
                    Dim bloque As JToken = Nothing
                    If detalles IsNot Nothing AndAlso detalles.TryGetValue("PlazoLegal", StringComparison.OrdinalIgnoreCase, bloque) AndAlso
                        bloque IsNot Nothing AndAlso bloque.Type = JTokenType.Object Then
                        plazoLegal = bloque.ToObject(Of PlazoLegalFinDeMesDTO)()
                    End If
                End If
            Catch
                ' Un cuerpo que no es JSON: el mensaje tal cual
            End Try
            Return New ErrorApiFacturacionException(statusCode, mensaje, texto, codigo, plazoLegal)
        End Function
    End Class
End Namespace

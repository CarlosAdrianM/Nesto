Imports System.Globalization
Imports Nesto.Infrastructure.Shared

''' <summary>
''' Sugerencia 1539 (Paloma, 01/12/26): GET api/Cupones/Resumen. Una fila por vendedor (el de estética de la ficha del cliente)
''' con los cupones de masterclass/evento emitidos, usados, pendientes y caducados. Calca <see cref="ResumenChequesRegalo"/>;
''' la API ya filtra por lo que puede ver el usuario (Dirección todos, jefe de ventas su equipo, el resto el suyo).
''' </summary>
Public Class ResumenCupones
    Public Property Desde As Date?
    Public Property Origen As String
    Public Property Vendedores As List(Of ResumenCuponesVendedor)
    Public Property Total As ResumenCuponesVendedor

    ''' <summary>Las filas de los vendedores y, si hay más de una, el total al final.</summary>
    Public ReadOnly Property FilasConTotal As List(Of ResumenCuponesVendedor)
        Get
            Dim filas As New List(Of ResumenCuponesVendedor)(If(Vendedores, New List(Of ResumenCuponesVendedor)))
            If filas.Count > 1 AndAlso Total IsNot Nothing Then
                Total.EsTotal = True
                filas.Add(Total)
            End If
            Return filas
        End Get
    End Property
End Class

Public Class ResumenCuponesVendedor
    Public Property Vendedor As String
    Public Property Nombre As String
    Public Property Emitidos As Integer
    Public Property Usados As Integer
    Public Property EnPedido As Integer
    Public Property Servidos As Integer
    ''' <summary>Incluye los que aún no valen.</summary>
    Public Property Pendientes As Integer
    Public Property AunNoValen As Integer
    Public Property Caducados As Integer
    Public Property Anulados As Integer
    ''' <summary>IVA incluido, de los pendientes.</summary>
    Public Property ImportePendiente As Decimal
    ''' <summary>La fila del total (en negrita, no selecciona vendedor).</summary>
    Public Property EsTotal As Boolean
End Class

''' <summary>Sugerencia 1539: GET api/Cupones/Pendientes, un cupón sin gastar con lo necesario para llamar al cliente.</summary>
Public Class CuponPendiente
    Private Shared ReadOnly es As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    ''' <summary>Quedan estos días o menos: se resalta (suave) para llamar antes de que caduque.</summary>
    Public Const DIAS_CADUCA_PRONTO As Integer = 7

    Public Property Id As Integer
    Public Property Codigo As String
    Public Property Empresa As String
    Public Property Cliente As String
    Public Property Contacto As String
    Public Property Nombre As String
    Public Property PersonaContacto As String
    Public Property Direccion As String
    Public Property CodigoPostal As String
    Public Property Poblacion As String
    Public Property Provincia As String
    Public Property Telefono As String
    Public Property Vendedor As String
    Public Property NombreVendedor As String
    ''' <summary>Pendiente o AunNoVale.</summary>
    Public Property Estado As String
    Public Property SePuedeUsar As Boolean
    Public Property AunNoVale As Boolean
    Public Property Importe As Decimal
    Public Property PedidoMinimo As Decimal
    Public Property Origen As String
    Public Property EventoId As Integer?
    Public Property Evento As String
    Public Property FechaEvento As Date?
    Public Property ValidoDesde As Date
    Public Property Caducidad As Date
    ''' <summary>0 = hoy es el último día.</summary>
    Public Property DiasParaCaducar As Integer
    Public Property Adelantado As Boolean
    Public Property FechaEmision As Date
    Public Property UsadoEnPedido As Integer?
    Public Property FechaUltimoContacto As Date?
    Public Property DiasDesdeUltimoContacto As Integer?
    Public Property FechaUltimoIntento As Date?

    Public ReadOnly Property TextoCliente As String
        Get
            Return $"{Cliente?.Trim()}/{Contacto?.Trim()} · {Nombre?.Trim()}"
        End Get
    End Property

    Public ReadOnly Property TextoImporte As String
        Get
            Dim texto As String = $"Cupón de {Importe.ToString("N2", es)} €"
            If PedidoMinimo > 0 Then
                texto &= $" · pedido mínimo {PedidoMinimo.ToString("N2", es)} €"
            End If
            Return texto
        End Get
    End Property

    Public ReadOnly Property TextoEvento As String
        Get
            If String.IsNullOrWhiteSpace(Evento) Then
                Return If(String.IsNullOrWhiteSpace(Origen), String.Empty, Origen.Trim())
            End If
            Return If(FechaEvento.HasValue, $"{Evento.Trim()} ({FechaEvento.Value.ToString("dd/MM", es)})", Evento.Trim())
        End Get
    End Property

    Public ReadOnly Property TextoVigencia As String
        Get
            If AunNoVale Then
                Return $"Vale desde el {ValidoDesde.ToString("dd/MM", es)}"
            End If
            Dim hasta As String = $"Vale hasta el {Caducidad.ToString("dd/MM", es)}"
            If DiasParaCaducar <= 0 Then
                Return $"{hasta} (último día)"
            End If
            Return If(DiasParaCaducar = 1, $"{hasta} (queda 1 día)", $"{hasta} (quedan {DiasParaCaducar} días)")
        End Get
    End Property

    ''' <summary>Se puede usar y quedan <see cref="DIAS_CADUCA_PRONTO"/> días o menos.</summary>
    Public ReadOnly Property CaducaPronto As Boolean
        Get
            Return Not AunNoVale AndAlso DiasParaCaducar <= DIAS_CADUCA_PRONTO
        End Get
    End Property

    Public ReadOnly Property TextoUltimoContacto As String
        Get
            Return TextosContactoCliente.UltimoContacto(DiasDesdeUltimoContacto)
        End Get
    End Property

    ''' <summary>El primer móvil de la ficha (para WhatsApp), o Nothing.</summary>
    Public ReadOnly Property Movil As String
        Get
            Return TelefonoHelper.PrimerMovil(Telefono)
        End Get
    End Property
End Class

''' <summary>Textos comunes de los cheques regalo y los cupones pendientes de Rapports.</summary>
Public Module TextosContactoCliente
    Public Function UltimoContacto(diasDesdeUltimoContacto As Integer?) As String
        If Not diasDesdeUltimoContacto.HasValue Then
            Return "Sin contacto reciente"
        End If
        Select Case diasDesdeUltimoContacto.Value
            Case 0
                Return "Hablasteis hoy"
            Case 1
                Return "Hablasteis ayer"
            Case Else
                Return $"Hablasteis hace {diasDesdeUltimoContacto.Value} días"
        End Select
    End Function
End Module

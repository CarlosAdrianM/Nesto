Imports System.Windows
Imports ControlesUsuario.Models
Imports Nesto.Infrastructure.Shared

''' <summary>
''' Sugerencia 396 de Novedades (Paloma): en un pedido prepago por transferencia, copiar de una vez los
''' datos para que el cliente la haga (IBAN, beneficiario, concepto e importe). Los datos y el texto los
''' decide la API (GET PedidosVenta/{empresa}/{numero}/DatosTransferencia); aquí solo cuándo se ofrece.
''' </summary>
Public NotInheritable Class DatosTransferenciaPedido
    Private Sub New()
    End Sub

    Public Const TITULO As String = "Datos de transferencia"
    Public Const MENSAJE_COPIADOS As String = "Datos de transferencia copiados al portapapeles:"

    ''' <summary>
    ''' Con forma de pago transferencia (TRN) y plazos prepago (PRE) o, desde la sugerencia 864 (Paloma), al contado
    ''' (CONTADO): en los dos casos el cliente tiene que hacer la transferencia.
    ''' </summary>
    Public Shared Function EsPrepagoPorTransferencia(formaPago As String, plazosPago As String) As Boolean
        Return EsPrepagoPorTransferencia(formaPago, plazosPago, Nothing)
    End Function

    ''' <summary>
    ''' Sugerencia 1686 (María José, pedido 933217): también con TRN y unos plazos CON ENTRADA (<see cref="TienePlazosConEntrada"/>),
    ''' porque el cliente tiene que transferir la entrada. <paramref name="plazos"/> son los datos de los plazos que ya tiene Nesto
    ''' (los del selector de plazos); sin ellos, como antes.
    ''' </summary>
    Public Shared Function EsPrepagoPorTransferencia(formaPago As String, plazosPago As String, plazos As PlazosPago) As Boolean
        Return String.Equals(formaPago?.Trim(), Constantes.FormasPago.TRANSFERENCIA, StringComparison.OrdinalIgnoreCase) AndAlso
               (String.Equals(plazosPago?.Trim(), Constantes.PlazosPago.PREPAGO, StringComparison.OrdinalIgnoreCase) OrElse
                String.Equals(plazosPago?.Trim(), Constantes.PlazosPago.CONTADO, StringComparison.OrdinalIgnoreCase) OrElse
                TienePlazosConEntrada(plazos, plazosPago))
    End Function

    ''' <summary>
    ''' Sugerencia 1686: unos plazos tienen entrada si son más de un plazo y el primero vence a 0 días y 0 meses (se decide con los
    ''' datos de los plazos, no por el código «E…»). Solo si <paramref name="plazos"/> son los del pedido (<paramref name="plazosPago"/>).
    ''' </summary>
    Public Shared Function TienePlazosConEntrada(plazos As PlazosPago, plazosPago As String) As Boolean
        Return plazos IsNot Nothing AndAlso
               Not String.IsNullOrWhiteSpace(plazosPago) AndAlso
               String.Equals(plazos.plazoPago?.Trim(), plazosPago.Trim(), StringComparison.OrdinalIgnoreCase) AndAlso
               plazos.numeroPlazos > 1 AndAlso plazos.diasPrimerPlazo = 0 AndAlso plazos.mesesPrimerPlazo = 0
    End Function

    Public Const GUARDE_ANTES_PLAZOS As String = "Guarde antes el pedido: ha cambiado la forma o los plazos de pago y los datos de la transferencia se calculan con el pedido guardado."
    Public Const GUARDE_ANTES_NUEVO As String = "Guarde antes el pedido: los datos de la transferencia llevan su número."

    ''' <summary>Sugerencia 1686: lo que se pinta al lado del importe del enlace cuando es la entrada («Entrada de 450,00 €»).</summary>
    Public Shared Function TextoEntrada(importeTotal As Decimal) As String
        Return "Entrada de " & importeTotal.ToString("N2", Globalization.CultureInfo.GetCultureInfo("es-ES")) & " €"
    End Function
End Class

''' <summary>Respuesta de GET PedidosVenta/{empresa}/{numero}/DatosTransferencia.</summary>
Public Class DatosTransferenciaPedidoModel
    Public Property Empresa As String
    Public Property Pedido As Integer
    Public Property Cliente As String
    Public Property Iban As String
    Public Property Titular As String
    Public Property Concepto As String
    ''' <summary>Lo que se paga ahora: el total o, con plazos con entrada, solo la entrada (sugerencia 1686).</summary>
    Public Property Importe As Decimal
    ''' <summary>Sugerencia 1686: si <see cref="Importe"/> es la entrada (Nothing = la API anterior, que no lo dice: es el total).</summary>
    Public Property TieneEntrada As Boolean?
    ''' <summary>Sugerencia 1686: el total del pedido (Nothing = la API anterior).</summary>
    Public Property ImporteTotal As Decimal?
    ''' <summary>Los datos listos para pegar en un correo o un WhatsApp, una línea por dato.</summary>
    Public Property Texto As String
End Class

''' <summary>Escribir texto en el portapapeles, detrás de una interfaz para probar el ViewModel sin Clipboard.</summary>
Public Interface IPortapapelesTexto
    Sub CopiarTexto(texto As String)
End Interface

Public Class PortapapelesTextoWpf
    Implements IPortapapelesTexto

    Public Sub CopiarTexto(texto As String) Implements IPortapapelesTexto.CopiarTexto
        Clipboard.SetText(texto)
    End Sub
End Class

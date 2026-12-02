Imports Newtonsoft.Json.Linq

''' <summary>
''' Permisos de los pedidos (NestoAPI, Carlos 02/12/26): la API no deja modificar ni borrar el pedido porque no es del usuario (ni su
''' vendedor, ni su jefe de equipo, ni quien lo creó, ni Tiendas ni los grupos de oficina). 403 con código PEDIDO_AJENO y el motivo de
''' usted en el mensaje («El pedido N es de V y lo creó C: solo ellos, …, pueden modificarlo.»). Solo llega con el interruptor
''' PedidoVenta.PermisosModificar a «1»; en sombra no bloquea. No se ha guardado ni borrado nada: lo tecleado sigue en pantalla.
''' </summary>
Public Class PedidoAjenoException
    Inherits Exception

    Public Const CODIGO_ERROR As String = "PEDIDO_AJENO"

    Public Sub New(mensaje As String)
        MyBase.New(mensaje)
    End Sub

    ''' <summary>Si el error de la API es PEDIDO_AJENO, la excepción con su mensaje limpio (sin el «[PEDIDO_AJENO]» delante); si no, Nothing.</summary>
    Public Shared Function DesdeRespuesta(detallesError As JObject, mensajeLegible As String) As PedidoAjenoException
        Dim errorObj As JObject = TryCast(detallesError?("error"), JObject)
        If errorObj?("code")?.ToString() <> CODIGO_ERROR Then
            Return Nothing
        End If
        Dim mensaje As String = errorObj("message")?.ToString()
        Return New PedidoAjenoException(If(String.IsNullOrWhiteSpace(mensaje), mensajeLegible, mensaje))
    End Function
End Class

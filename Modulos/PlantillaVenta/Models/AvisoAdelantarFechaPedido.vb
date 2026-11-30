Imports System.Globalization
Imports Nesto.Infrastructure.Shared

''' <summary>
''' Caso 931892 (Carlos 30/11/26): al MODIFICAR un pedido con la plantilla, la fecha que se propone es la mínima de sus líneas
''' pendientes y las líneas nuevas la heredan. Si esa fecha es posterior a la mínima que hoy da el servidor para el cliente, la
''' ruta y el almacén, el pedido sale más tarde de lo que podría sin que nadie lo haya decidido (cuatro líneas nuevas heredaron
''' un martes cuando podían salir el lunes). LA REGLA (pura): se AVISA, con un botón para adelantar; nunca se cambia sola, porque
''' no hay forma de saber si la fecha futura se eligió a propósito.
''' No se avisa: en presupuestos, con fechas de retención (año 2099 o posterior), en los pedidos de El Edén, si alguna línea ya
''' tiene picking (su fecha no se toca y adelantar partiría el pedido), sin mínima conocida o si la fecha no es posterior a ella.
''' </summary>
Public NotInheritable Class AvisoAdelantarFechaPedido
    Private Shared ReadOnly CULTURA As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    ''' <summary>Las fechas de retención de pedidos (2099…): no son una fecha de entrega de verdad.</summary>
    Public Const ANO_RETENCION As Integer = 2099

    Private Sub New()
    End Sub

    Public Shared Function HayQueAvisar(fechaPedido As Date, fechaMinima As Date, esPresupuesto As Boolean, cliente As String,
                                        hayLineasConPicking As Boolean) As Boolean
        If esPresupuesto OrElse hayLineasConPicking Then
            Return False
        End If
        If cliente?.Trim() = Constantes.Clientes.Especiales.EL_EDEN Then
            Return False
        End If
        If fechaPedido = Date.MinValue OrElse fechaMinima = Date.MinValue OrElse fechaPedido.Year >= ANO_RETENCION Then
            Return False
        End If
        Return fechaPedido.Date > fechaMinima.Date
    End Function

    ''' <summary>«Este pedido tiene fecha de entrega martes 01/12 y podría salir el lunes 30/11.»</summary>
    Public Shared Function Texto(fechaPedido As Date, fechaMinima As Date) As String
        Return $"Este pedido tiene fecha de entrega {Dia(fechaPedido)} y podría salir el {Dia(fechaMinima)}."
    End Function

    ''' <summary>«Adelantar al lunes 30/11»</summary>
    Public Shared Function TextoBoton(fechaMinima As Date) As String
        Return $"Adelantar al {Dia(fechaMinima)}"
    End Function

    Private Shared Function Dia(fecha As Date) As String
        Return fecha.ToString("dddd dd/MM", CULTURA)
    End Function
End Class

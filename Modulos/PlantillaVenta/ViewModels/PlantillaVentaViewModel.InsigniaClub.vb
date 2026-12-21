Imports Nesto.Infrastructure.Models
Imports Nesto.Modulos.PedidoVenta

''' <summary>
''' NestoAPI#918 (club Oro y Platino, en vigor el 01/01/2027): al elegir el cliente se pregunta su nivel a la API sin esperar
''' (GET api/Club/Clientes/{cliente}?empresa=) y, si es del club, se ve «Club Platino» / «Club Oro» junto a sus datos. Con el club
''' apagado, antes de la fecha de vigor, sin nivel o si la API no contesta, tarda o falla: nada, y sin molestar.
''' </summary>
Partial Public Class PlantillaVentaViewModel

    ''' <summary>Nothing hasta el constructor de producción (los tests que no la usan la dejan así).</summary>
    Public Property InsigniaClub As InsigniaClubVista

    ''' <summary>Sin esperar: lo llama el cambio de cliente; con otro cliente se cancela la pregunta anterior. Nunca lanza.</summary>
    Private Sub CargarInsigniaClub(cliente As ClienteJson)
        InsigniaClub?.Cargar(cliente?.empresa, cliente?.cliente)
    End Sub

End Class

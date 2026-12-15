Imports System.Collections.ObjectModel
Imports Nesto.Infrastructure.Contracts
Imports Nesto.Models

Public Class ClienteJson
    Implements IFiltrableItem
    Implements System.ComponentModel.INotifyPropertyChanged

    ''' <summary>Sugerencia 1691: solo avisa del estado (y lo que depende de él), para que la lista de la ficha comercial lo refresque al guardar.</summary>
    Public Event PropertyChanged As System.ComponentModel.PropertyChangedEventHandler Implements System.ComponentModel.INotifyPropertyChanged.PropertyChanged
    Public Property empresa() As String
    Public Property cliente() As String
    Public Property contacto() As String
    Public Property clientePrincipal() As Boolean
    Public Property nombre() As String
    Public Property direccion() As String
    ''' <summary>NestoAPI#879: Dirección + Dirección 2, para pantalla (la API la compone; con la API vieja no llega). Nunca se guarda.</summary>
    Public Property direccionCompleta() As String
    ''' <summary>NestoAPI#879: lo que pinta la ficha: la completa o, si no llega, la de siempre.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property DireccionMostrar As String
        Get
            Return DireccionParaMostrar.Elegir(direccion, direccionCompleta)
        End Get
    End Property
    Public Property poblacion() As String
    Public Property telefono() As String
    Public Property vendedor() As String
    Public Property comentarios() As String
    Public Property codigoPostal() As String
    Public Property cifNif() As String
    Public Property provincia() As String
    Private _estado As Integer
    Public Property estado() As Integer
        Get
            Return _estado
        End Get
        Set(value As Integer)
            If _estado = value Then
                Return
            End If
            _estado = value
            For Each nombre As String In {NameOf(estado), NameOf(EsNulo), NameOf(TextoEstadoNulo), NameOf(colorEstado)}
                RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(nombre))
            Next
        End Set
    End Property
    ''' <summary>
    ''' Nesto#656 / sugerencia 1691: el nombre del estado que pone la API en las búsquedas («Nulo» en los -1). Con una API
    ''' anterior no llega. Solo para pantalla: nunca se manda de vuelta.
    ''' </summary>
    Public Property nombreEstado() As String
    Public Function ShouldSerializenombreEstado() As Boolean
        Return False
    End Function
    ''' <summary>Sugerencia 1691: contacto anulado (estado -1). Solo salen en la búsqueda de la ficha comercial con «Ver también los nulos».</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property EsNulo As Boolean
        Get
            Return estado = ESTADO_NULO
        End Get
    End Property
    ''' <summary>Sugerencia 1691: lo que se pinta en la lista junto a un nulo: el nombre que da la API o, si no llega, «Nulo».</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property TextoEstadoNulo As String
        Get
            If Not EsNulo Then
                Return Nothing
            End If
            Return If(String.IsNullOrWhiteSpace(nombreEstado), "Nulo", nombreEstado.Trim())
        End Get
    End Property
    Public Const ESTADO_NULO As Integer = -1
    Public Property iva() As String
    Public Property grupo() As String
    Public Property periodoFacturacion() As String
    Public Property ccc() As String
    Public Property ruta() As String
    Public Property copiasAlbaran() As Integer
    Public Property copiasFactura() As Integer
    Public Property comentarioRuta() As Object
    Public Property comentarioPicking() As Object
    Public Property web() As String
    Public Property albaranValorado() As Boolean
    Public Property cadena() As Object
    Public Property noComisiona() As Double
    Public Property servirJunto() As Boolean
    Public Property mantenerJunto() As Boolean
    ''' <summary>
    ''' Nesto#562 (NestoAPI#723): el cliente exige el P.O. («Su pedido») en todos sus pedidos. Solo lo trae la ficha
    ''' (GET Clientes?empresa=&amp;cliente=&amp;contacto=), no las listas; se cambia con PUT Clientes/{empresa}/{cliente}/SuPedidoObligatorio.
    ''' </summary>
    Public Property suPedidoObligatorio() As Boolean
    ''' <summary>
    ''' NestoAPI#876: el número de cliente que tenía antes (alta con origen «Cambio de forma fiscal»). Solo lo trae la ficha
    ''' (GET Clientes?empresa=&amp;cliente=&amp;contacto=); con la API vieja o sin cliente anterior, Nothing. Nunca se manda de vuelta.
    ''' </summary>
    Public Property clienteAnterior() As String
    Public Function ShouldSerializeclienteAnterior() As Boolean
        Return False
    End Function
    ''' <summary>NestoAPI#876: «Cliente anterior: 12345» para la ficha; Nothing si no tiene.</summary>
    <Newtonsoft.Json.JsonIgnore>
    Public ReadOnly Property TextoClienteAnterior As String
        Get
            Return If(String.IsNullOrWhiteSpace(clienteAnterior), Nothing, "Cliente anterior: " & clienteAnterior.Trim())
        End Get
    End Property
    Public ReadOnly Property poblacionConCodigoPostal As String
        Get
            Return String.Format("{0} {1} ({2})", codigoPostal?.Trim(), poblacion?.Trim(), provincia?.Trim())
        End Get
    End Property
    Public Property usuario As String
    ''' <summary>
    ''' Nesto#429: país FISCAL del cliente (ISO-2, Clientes.Pais). No confundir con el país del
    ''' CCC/IBAN que enseña la ficha junto a la cuenta. Viaja en el PUT de ClienteComercial.
    ''' </summary>
    Public Property pais As String

    ''' <summary>
    ''' Nesto#558 (NestoAPI#716): por qué cambia el estado (un código de Nesto.Infrastructure.Shared.MotivoCambioEstadoCliente).
    ''' Solo viaja en el PUT de ClienteComercial cuando el estado cambia a una baja (o sale de ella); Nothing = no se manda.
    ''' </summary>
    Public Property motivoCambioEstado As String
    ''' <summary>Nesto#558 (NestoAPI#716): comentario libre del cambio de estado (200 caracteres). Nothing = no se manda.</summary>
    Public Property comentarioCambioEstado As String

    Public Overridable Property VendedoresGrupoProducto As ObservableCollection(Of VendedorGrupoProductoDTO)

    ''' <summary>
    ''' Nesto#340 (1C.8, slice 4): personas de contacto que la API devuelve en GET Clientes
    ''' (empresa/cliente/contacto). Sustituye a la nav property EF PersonasContactoCliente en la
    ''' ficha comercial (grid + correo de agencia).
    ''' </summary>
    Public Property PersonasContacto As ObservableCollection(Of PersonaContactoJson)

    Public ReadOnly Property rutaLogo As String
        Get
            If empresa = "1" OrElse empresa = "2" OrElse empresa = "4" OrElse empresa = "5" Then
                Return "pack://application:,,,/PlantillaVenta;component/Images/logo" + empresa + ".jpg"
            Else
                Return ""
            End If
        End Get
    End Property

    Public ReadOnly Property colorEstado As Brush
        Get
            If estado = ESTADO_NULO Then
                Return Brushes.DarkRed
            ElseIf estado = 5 Then
                Return Brushes.Red
            ElseIf estado = 7 Then
                Return Brushes.GreenYellow
            ElseIf estado = 0 OrElse estado = 9 Then
                Return Brushes.Green
            Else
                Return Brushes.Transparent
            End If
        End Get
    End Property

    Public Overrides Function ToString() As String
        Dim cadenaCliente As String = cliente + "/" + contacto + vbCrLf + nombre + vbCrLf + direccion + vbCr + codigoPostal + " " + poblacion + " (" + provincia + ")" + vbCr + telefono
        If Not String.IsNullOrWhiteSpace(vendedor) Then
            cadenaCliente += vbCr + "Vendedor estética: " + vendedor
        End If

        If Not IsNothing(VendedoresGrupoProducto) AndAlso Not IsNothing(VendedoresGrupoProducto.FirstOrDefault) Then
            cadenaCliente += vbCr + "Vendedor peluquería: " + VendedoresGrupoProducto.FirstOrDefault.vendedor
        End If
        Return cadenaCliente
    End Function

    Public Function Contains(filtro As String) As Boolean Implements IFiltrableItem.Contains
        Return (Not IsNothing(cliente) AndAlso cliente.ToLower.Trim = filtro.ToLower) OrElse
                (Not IsNothing(direccion) AndAlso direccion.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(direccionCompleta) AndAlso direccionCompleta.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(nombre) AndAlso nombre.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(telefono) AndAlso telefono.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(cifNif) AndAlso cifNif.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(poblacion) AndAlso poblacion.ToLower.Contains(filtro.ToLower)) OrElse
                (Not IsNothing(comentarios) AndAlso comentarios.ToLower.Contains(filtro.ToLower))
    End Function
End Class

''' <summary>
''' Nesto#340 (1C.8, slice 4): persona de contacto tal y como la devuelve la API
''' (PersonaContactoDTO de NestoAPI). Los nombres coinciden para deserializar sin mapeos.
''' Cargo 26 = agencia, 22 = factura por correo (reglas de CorreoCliente).
''' </summary>
Public Class PersonaContactoJson
    Public Property Numero As Integer
    Public Property Nombre As String
    Public Property CorreoElectronico As String
    Public Property FacturacionElectronica As Boolean
    Public Property Telefono As String
    Public Property Cargo As Short?
    Public Property CargoDescripcion As String
    Public Property Comentarios As String
    Public Property EnviarBoletin As Boolean
    Public Property Saludo As String
    Public Property Estado As Short?
End Class

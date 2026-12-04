Imports System.Collections.ObjectModel
Imports System.Collections.Specialized
Imports System.ComponentModel
Imports Nesto.Models
Imports CommunityToolkit.Mvvm.ComponentModel

Public Class PedidoVentaWrapper
    Inherits ObservableObject

    Public Event IvaCambiado(nuevoIva As String)
    Public Event PeriodoFacturacionCambiado(nuevoPeriodo As String)

    Public Sub New(pedido As PedidoVentaDTO)
        If IsNothing(pedido) Then
            Throw New ArgumentNullException(NameOf(pedido), "El pedido no puede ser Nothing")
        End If
        Model = pedido
        Lineas = New ObservableCollection(Of LineaPedidoVentaWrapper)
        AddHandler Lineas.CollectionChanged, AddressOf ContentCollectionChanged
        AddHandler Prepagos.CollectionChanged, AddressOf PrepagosCollectionChanged

        ' Novedad 1453 (pedido 931726, 26/11/26): las líneas YA están en el modelo. Antes, envolver una línea sin Nº de orden
        ' (id 0) la volvía a insertar en Model.Lineas desde ContentCollectionChanged mientras se recorría esa misma colección:
        ' «Collection was modified; enumeration operation may not execute» y la línea quedaba dos veces en el modelo. Se
        ' recorre una copia y ContentCollectionChanged no inserta lo que el modelo ya tiene.
        If Model.Lineas IsNot Nothing Then
            For Each linea In Model.Lineas.ToList()
                Dim lineaNueva As New LineaPedidoVentaWrapper(linea) With {
                    .Pedido = Me
                }
                Lineas.Add(lineaNueva)
            Next
        End If
    End Sub

    ''' <summary>Novedad 1453: si el modelo ya tiene esa misma línea (la misma instancia).</summary>
    Private Function ModeloTieneLinea(linea As LineaPedidoVentaDTO) As Boolean
        If Model?.Lineas Is Nothing OrElse linea Is Nothing Then
            Return False
        End If
        For Each existente In Model.Lineas
            If ReferenceEquals(existente, linea) Then
                Return True
            End If
        Next
        Return False
    End Function

    Public Property Model As PedidoVentaDTO

    Private _lineas As ObservableCollection(Of LineaPedidoVentaWrapper)
    Public Property Lineas As ObservableCollection(Of LineaPedidoVentaWrapper)
        Get
            Return _lineas
        End Get
        Set(value As ObservableCollection(Of LineaPedidoVentaWrapper))
            For Each detail In value
                detail.Pedido = Me
            Next
            Dim unused = SetProperty(_lineas, value)
        End Set
    End Property

    Public Property empresa() As String
        Get
            Return Model.empresa
        End Get
        Set(value As String)
            Model.empresa = value
        End Set
    End Property
    Public Property numero() As Integer
        Get
            Return Model.numero
        End Get
        Set(value As Integer)
            Model.numero = value
            OnPropertyChanged(NameOf(numero))
        End Set
    End Property

    Public Property cliente() As String
        Get
            Return Model.cliente
        End Get
        Set(value As String)
            Model.cliente = value
            OnPropertyChanged(NameOf(cliente))
        End Set
    End Property

    Public Property contacto() As String
        Get
            Return Model.contacto
        End Get
        Set(value As String)
            Model.contacto = value
            OnPropertyChanged(NameOf(contacto))
        End Set
    End Property
    Public Property fecha() As Nullable(Of System.DateTime)
        Get
            Return Model.fecha
        End Get
        Set(value As Nullable(Of System.DateTime))
            Model.fecha = value
        End Set
    End Property
    Public Property formaPago() As String
        Get
            Return Model.formaPago
        End Get
        Set(value As String)
            Model.formaPago = value
            OnPropertyChanged(NameOf(formaPago))
        End Set
    End Property
    Public Property plazosPago() As String
        Get
            Return Model.plazosPago
        End Get
        Set(value As String)
            Model.plazosPago = value
            OnPropertyChanged(NameOf(plazosPago))
        End Set
    End Property
    Public Property primerVencimiento() As Nullable(Of System.DateTime)
        Get
            Return Model.primerVencimiento
        End Get
        Set(value As Nullable(Of System.DateTime))
            Model.primerVencimiento = value
            OnPropertyChanged(NameOf(primerVencimiento))
        End Set
    End Property
    Public Property iva() As String
        Get
            Return Model.iva
        End Get
        Set(value As String)
            Model.iva = value
            OnPropertyChanged(NameOf(iva))
            RaiseEvent IvaCambiado(value)
        End Set
    End Property

    Public Property vendedor As String
        Get
            Return Model.vendedor
        End Get
        Set(value As String)
            Model.vendedor = value
            OnPropertyChanged(NameOf(vendedor))
        End Set
    End Property
    Public Property comentarios() As String
        Get
            Return Model.comentarios
        End Get
        Set(value As String)
            Model.comentarios = value
        End Set
    End Property
    Public Property comentarioPicking() As String
        Get
            Return Model.comentarioPicking
        End Get
        Set(value As String)
            Model.comentarioPicking = value
        End Set
    End Property
    ' NestoAPI#253 / Nesto#389: aviso automático con importe cuando el pedido coja picking
    Public Property avisarConImporteAlCogerPicking As Boolean
        Get
            Return Model.avisarConImporteAlCogerPicking
        End Get
        Set(value As Boolean)
            If Model.avisarConImporteAlCogerPicking <> value Then
                Model.avisarConImporteAlCogerPicking = value
                OnPropertyChanged(NameOf(avisarConImporteAlCogerPicking))
            End If
        End Set
    End Property
    Public Property suPedido() As String
        Get
            Return Model.suPedido
        End Get
        Set(value As String)
            If Not String.Equals(Model.suPedido, value) Then
                Model.suPedido = value
                OnPropertyChanged(NameOf(suPedido)) ' Nesto#562: «Poner P.O.» lo cambia desde el ViewModel y la marca de obligatorio lo mira
            End If
        End Set
    End Property
    Public Property CrearEfectosManualmente As Boolean
        Get
            Return Model.CrearEfectosManualmente
        End Get
        Set(value As Boolean)
            If Model.CrearEfectosManualmente <> value Then
                Model.CrearEfectosManualmente = value
                OnPropertyChanged(NameOf(CrearEfectosManualmente))
            End If
        End Set
    End Property
    Public Property periodoFacturacion() As String
        Get
            Return Model.periodoFacturacion
        End Get
        Set(value As String)
            If Model.periodoFacturacion <> value Then
                Model.periodoFacturacion = value
                OnPropertyChanged(NameOf(periodoFacturacion))
                RaiseEvent PeriodoFacturacionCambiado(value)
            End If
        End Set
    End Property
    Public Property ruta() As String
        Get
            Return Model.ruta
        End Get
        Set(value As String)
            Model.ruta = value
        End Set
    End Property
    ' Carlos 09/12/25: Issue #245 - Añadido OnPropertyChanged para actualizar EsSerieCursos
    Public Property serie() As String
        Get
            Return Model.serie
        End Get
        Set(value As String)
            If Model.serie <> value Then
                Model.serie = value
                OnPropertyChanged(NameOf(serie))
            End If
        End Set
    End Property
    Public Property ccc() As String
        Get
            Return Model.ccc
        End Get
        Set(value As String)
            If Model.ccc <> value Then
                Model.ccc = value
                OnPropertyChanged(NameOf(ccc))
            End If
        End Set
    End Property
    Public Property origen() As String
        Get
            Return Model.origen
        End Get
        Set(value As String)
            Model.origen = value
        End Set
    End Property
    Public Property contactoCobro() As String
        Get
            Return Model.contactoCobro
        End Get
        Set(value As String)
            Model.contactoCobro = value
        End Set
    End Property
    Public Property noComisiona() As Decimal
        Get
            Return Model.noComisiona
        End Get
        Set(value As Decimal)
            Model.noComisiona = value
        End Set
    End Property
    Public Property vistoBuenoPlazosPago() As Boolean
        Get
            Return Model.vistoBuenoPlazosPago
        End Get
        Set(value As Boolean)
            Model.vistoBuenoPlazosPago = value
        End Set
    End Property
    ''' <summary>
    ''' Nesto#493: mantenerJunto y ModoFacturacion se mantienen coherentes entre sí, como servirJunto y
    ''' ModoServicio. Marcarlo es el modo 2; desmarcarlo con el 2 puesto cae al 1 (un 3 guardado se respeta).
    ''' </summary>
    Public Property mantenerJunto() As Boolean
        Get
            Return Model.mantenerJunto
        End Get
        Set(value As Boolean)
            Model.mantenerJunto = value
            If value Then
                Model.modoFacturacion = ModosFacturacion.AL_COMPLETAR
            ElseIf Model.modoFacturacion.HasValue AndAlso ModosFacturacion.EsAlCompletar(Model.modoFacturacion.Value) Then
                Model.modoFacturacion = ModosFacturacion.POR_ENTREGAS
            End If
            OnPropertyChanged(NameOf(mantenerJunto))
            OnPropertyChanged(NameOf(ModoFacturacion))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#493 / NestoAPI#542: el modo de facturación que se enseña en el selector «Facturación». Un pedido
    ''' anterior al modo (modoFacturacion Nothing) se muestra con el que deriva de mantenerJunto. Al elegir
    ''' uno, mantenerJunto pasa a ser su derivado (solo el 2 lo marca), que es lo que sigue leyendo el Nesto viejo.
    ''' </summary>
    Public Property ModoFacturacion() As Byte
        Get
            Return ModosFacturacion.Efectivo(Model.modoFacturacion, Model.mantenerJunto)
        End Get
        Set(value As Byte)
            If ModoFacturacion = value AndAlso Model.modoFacturacion.HasValue Then
                Return
            End If
            Model.modoFacturacion = value
            Model.mantenerJunto = ModosFacturacion.EsAlCompletar(value)
            OnPropertyChanged(NameOf(ModoFacturacion))
            OnPropertyChanged(NameOf(mantenerJunto))
        End Set
    End Property

    ''' <summary>NestoAPI#542 (solo lectura): en una nota de entrega automática, el pedido del que sale.</summary>
    Public ReadOnly Property pedidoOrigen() As Integer?
        Get
            Return Model.pedidoOrigen
        End Get
    End Property

    ''' <summary>NestoAPI#542 (solo lectura): en una nota de entrega automática, el albarán del que sale.</summary>
    Public ReadOnly Property albaranOrigen() As Integer?
        Get
            Return Model.albaranOrigen
        End Get
    End Property
    ''' <summary>
    ''' Nesto#476: servirJunto y ModoServicio se mantienen coherentes entre sí. Marcar servirJunto
    ''' es el modo 1; desmarcarlo con el modo 1 puesto cae al 2 (y si ya había un modo parcial, se
    ''' respeta). Así el código que todavía habla en bool (validaciones, reversiones) sigue valiendo.
    ''' </summary>
    Public Property servirJunto() As Boolean
        Get
            Return Model.servirJunto
        End Get
        Set(value As Boolean)
            Model.servirJunto = value
            If value Then
                ' Sugerencia 1340: marcar servirJunto con el 6 puesto lo deja en el 6 (también es «todo junto»).
                If Not (Model.modoServicio.HasValue AndAlso Model.modoServicio.Value = ModosServicio.JUNTO_CON_LO_PENDIENTE) Then
                    Model.modoServicio = ModosServicio.TODO_JUNTO
                End If
            ElseIf Model.modoServicio.HasValue AndAlso ModosServicio.EsTodoJunto(Model.modoServicio.Value) Then
                Model.modoServicio = ModosServicio.SEGUN_VAYA_ENTRANDO
            End If
            OnPropertyChanged(NameOf(servirJunto))
            OnPropertyChanged(NameOf(ModoServicio))
        End Set
    End Property

    ''' <summary>
    ''' Nesto#476: el modo de servicio que se enseña en el selector. Un pedido anterior al modo
    ''' (modoServicio Nothing) se muestra con el que deriva de servirJunto.
    ''' </summary>
    Public Property ModoServicio() As Byte
        Get
            Return ModosServicio.Efectivo(Model.modoServicio, Model.servirJunto)
        End Get
        Set(value As Byte)
            If ModoServicio = value AndAlso Model.modoServicio.HasValue Then
                Return
            End If
            Model.modoServicio = value
            Model.servirJunto = ModosServicio.EsTodoJunto(value)
            OnPropertyChanged(NameOf(ModoServicio))
            OnPropertyChanged(NameOf(servirJunto))
        End Set
    End Property
    Public Property NoCobrarComisionReembolso() As Boolean
        Get
            Return Model.NoCobrarComisionReembolso
        End Get
        Set(value As Boolean)
            Model.NoCobrarComisionReembolso = value
        End Set
    End Property
    Public Property EsPresupuesto() As Boolean
        Get
            Return Model.EsPresupuesto
        End Get
        Set(value As Boolean)
            Model.EsPresupuesto = value
        End Set
    End Property
    Public Property notaEntrega As Boolean
        Get
            Return Model.notaEntrega
        End Get
        Set(value As Boolean)
            Model.notaEntrega = value
            OnPropertyChanged(NameOf(notaEntrega)) ' Nesto#579: la casilla se puede marcar en un pedido nuevo
        End Set
    End Property
    Public Property Agrupada As Boolean
        Get
            Return Model.Agrupada
        End Get
        Set(value As Boolean)
            Model.Agrupada = value
        End Set
    End Property
    Public ReadOnly Property BaseImponible As Decimal
        Get
            Return Model.BaseImponible
        End Get
    End Property
    Public ReadOnly Property Total As Decimal
        Get
            Return Model.Total
        End Get
    End Property
    Public Property DescuentoPP As Decimal
        Get
            Return Model.DescuentoPP
        End Get
        Set(value As Decimal)
            Model.DescuentoPP = value
            OnPropertyChanged(NameOf(DescuentoPP))
            OnPropertyChanged(NameOf(BaseImponible))
            OnPropertyChanged(NameOf(baseImponiblePicking))
            OnPropertyChanged(NameOf(Total))
            OnPropertyChanged(NameOf(totalPicking))
        End Set
    End Property

    Public ReadOnly Property Bruto As Decimal
        Get
            Return Model.Bruto
        End Get
    End Property

    Public ReadOnly Property baseImponiblePicking As Decimal
        Get
            Return Model.baseImponiblePicking
        End Get
    End Property

    Public ReadOnly Property brutoPicking As Decimal
        Get
            Return Model.brutoPicking
        End Get
    End Property

    Public ReadOnly Property sumaDescuentos(linea As LineaPedidoVentaDTO) As Decimal
        Get
            Return Model.sumaDescuentos(linea)
        End Get
    End Property

    Public ReadOnly Property totalPicking As Decimal
        Get
            Return Model.totalPicking
        End Get
    End Property

    Public Overridable Property Efectos As ListaEfectos
        Get
            Return Model.Efectos
        End Get
        Set(value As ListaEfectos)
            Model.Efectos = value
        End Set
    End Property
    Public Overridable Property Prepagos() As ObservableCollection(Of PrepagoDTO)
        Get
            Return Model.Prepagos
        End Get
        Set(value As ObservableCollection(Of PrepagoDTO))
            Model.Prepagos = value
        End Set
    End Property
    Public Overridable Property VendedoresGrupoProducto As ObservableCollection(Of VendedorGrupoProductoDTO)
        Get
            Return Model.VendedoresGrupoProducto
        End Get
        Set(value As ObservableCollection(Of VendedorGrupoProductoDTO))
            Model.VendedoresGrupoProducto = value
        End Set
    End Property



    Private Sub ContentCollectionChanged(sender As Object, e As NotifyCollectionChangedEventArgs)
        If e.NewItems IsNot Nothing Then
            For Each item As LineaPedidoVentaWrapper In e.NewItems
                If item IsNot Nothing Then
                    AddHandler item.PropertyChanged, AddressOf LineaOnPropertyChanged
                    If item.id = 0 Then
                        item.Pedido = Me
                        If Not ModeloTieneLinea(item.Model) Then ' novedad 1453: no duplicar la que ya está
                            Dim lista = DirectCast(Model.Lineas, IList(Of LineaPedidoVentaDTO))
                            Dim posicion As Integer = Math.Min(Math.Max(Lineas.IndexOf(item), 0), lista.Count)
                            lista.Insert(posicion, item.Model)
                        End If
                    End If
                End If
            Next
        End If

        If e.OldItems IsNot Nothing Then
            For Each item As LineaPedidoVentaWrapper In e.OldItems
                If item IsNot Nothing Then
                    RemoveHandler item.PropertyChanged, AddressOf LineaOnPropertyChanged
                    Dim unused = Model.Lineas.Remove(item.Model)
                End If
            Next
            OnPropertyChanged(String.Empty)
        End If
    End Sub

    Private Sub PrepagosCollectionChanged(sender As Object, e As NotifyCollectionChangedEventArgs)
        If e.NewItems IsNot Nothing Then
            For Each item As PrepagoDTO In e.NewItems
                RellenarPrepagoPorDefecto(item, numero, Prepagos)
            Next
        End If

        If e.OldItems IsNot Nothing Then
            'For Each item As PrepagoDTO In e.OldItems
            '    If item IsNot Nothing Then

            '    End If
            'Next
            OnPropertyChanged(String.Empty)
        End If
    End Sub

    ''' <summary>
    ''' Carlos, 28/09/26: casi todos los prepagos son transferencias a Caixabank, así que el prepago nuevo
    ''' nace con el concepto «por TRN pedido NNNNNN» y la cuenta 57200013; si es otra cosa, se cambia.
    ''' Solo rellena lo que venga vacío. El concepto es lo que identifica el prepago al guardar (la API
    ''' actualiza el que tenga el mismo concepto), así que si ya hay otro con ese texto se numera.
    ''' Carlos 04/12/26: el prepago nuevo a mano nace con la fecha de cobro de hoy, que se puede cambiar antes de guardar (la del banco).
    ''' </summary>
    Public Shared Sub RellenarPrepagoPorDefecto(prepago As PrepagoDTO, numeroPedido As Integer, prepagos As IEnumerable(Of PrepagoDTO),
                                                Optional hoy As Date? = Nothing)
        If IsNothing(prepago) Then
            Return
        End If
        If Not prepago.FechaCobro.HasValue AndAlso prepago.PuedeCambiarFechaCobro Then
            prepago.FechaCobro = If(hoy, Date.Today).Date
        End If
        If String.IsNullOrWhiteSpace(prepago.CuentaContable) Then
            prepago.CuentaContable = Global.Nesto.Infrastructure.Shared.Constantes.Cuentas.CAIXABANK
        End If
        If String.IsNullOrWhiteSpace(prepago.ConceptoAdicional) Then
            Dim concepto As String = If(numeroPedido > 0, $"por TRN pedido {numeroPedido}", "por TRN pedido")
            Dim otros = If(prepagos, Enumerable.Empty(Of PrepagoDTO)()).Where(Function(p) p IsNot prepago AndAlso p IsNot Nothing).
                Select(Function(p) p.ConceptoAdicional?.Trim()).ToList()
            Dim candidato As String = concepto
            Dim n As Integer = 2
            While otros.Contains(candidato)
                candidato = $"{concepto} ({n})"
                n += 1
            End While
            prepago.ConceptoAdicional = candidato
        End If
    End Sub

    ''' <summary>Nesto#484: los almacenes de las líneas (los modos permitidos dependen de ellos: tienda → solo «Según vaya entrando»).</summary>
    Public ReadOnly Property AlmacenesLineas As String
        Get
            Return String.Join(",", Lineas.Select(Function(l) l.Almacen?.Trim()).Distinct())
        End Get
    End Property

    Private Sub LineaOnPropertyChanged(sender As Object, e As PropertyChangedEventArgs)
        If e.PropertyName = NameOf(LineaPedidoVentaWrapper.Almacen) Then
            OnPropertyChanged(NameOf(AlmacenesLineas))
        End If
        If e.PropertyName = NameOf(BaseImponible) Then
            OnPropertyChanged(NameOf(BaseImponible))
        End If
        If e.PropertyName = NameOf(Total) Then
            OnPropertyChanged(NameOf(Total))
        End If
    End Sub


End Class

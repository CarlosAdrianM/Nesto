Imports System.Globalization
Imports Nesto.Infrastructure.Models

' NestoAPI#896 (Carlos, 27/11/26, «Enseñarlo ya a Dirección»): lógica PURA de la columna «Riesgo»
' y de la línea de resumen de la pestaña Cartera viva de Remesas. Casa cada efecto candidato con su
' riesgo (por Nº de orden, que es el Id del candidato) y compone la frase con lo SELECCIONADO en la rejilla.
' Solo informa: no toca ni Seleccionado ni Preseleccionado.
Public NotInheritable Class RiesgoImpagosRemesa

    Public Const TRAMO_MENOS_5 As String = "< 5 %"
    Public Const TRAMO_5_15 As String = "5-15 %"
    Public Const TRAMO_15_30 As String = "15-30 %"
    Public Const TRAMO_30_O_MAS As String = "≥ 30 %"

    ' Los textos se componen siempre en español, sea cual sea la cultura del equipo.
    Private Shared ReadOnly Cultura As CultureInfo = CultureInfo.GetCultureInfo("es-ES")

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Pone (o quita) el riesgo de cada candidato. Con <paramref name="respuesta"/> Nothing, o un
    ''' candidato que no viene en ella, el candidato se queda sin riesgo (columna vacía, sin color).
    ''' Casa por Nº de orden; si un efecto viniera sin Nº de orden, por empresa + cliente + documento + efecto.
    ''' </summary>
    Public Shared Sub Casar(candidatos As IEnumerable(Of EfectoCandidatoModel), respuesta As CandidatosRiesgoImpagosModel, Optional empresa As String = Nothing)
        If candidatos Is Nothing Then
            Return
        End If
        Dim efectos = If(respuesta?.Efectos, New List(Of EfectoRiesgoImpagoModel)).Where(Function(e) e IsNot Nothing).ToList()
        Dim porOrden = efectos.Where(Function(e) e.NumOrden <> 0).GroupBy(Function(e) e.NumOrden).ToDictionary(Function(g) g.Key, Function(g) g.First())
        Dim porClave = efectos.Where(Function(e) e.NumOrden = 0).GroupBy(Function(e) Clave(e.Empresa, e.Cliente, e.Documento, e.Efecto)).ToDictionary(Function(g) g.Key, Function(g) g.First())

        For Each candidato In candidatos
            If candidato Is Nothing Then
                Continue For
            End If
            Dim riesgo As EfectoRiesgoImpagoModel = Nothing
            If Not porOrden.TryGetValue(candidato.Id, riesgo) Then
                porClave.TryGetValue(Clave(empresa, candidato.Cliente, candidato.Documento, candidato.Efecto), riesgo)
            End If
            Aplicar(candidato, riesgo)
            ' 02/12/26: grupo de control y última gestión. Con una API anterior, False y vacío.
            candidato.GrupoControl = If(riesgo?.GrupoControl, False)
            candidato.NombreCliente = Limpio(riesgo?.Nombre)
            Dim numero As Integer = If(riesgo?.Gestiones, If(riesgo?.Gestion Is Nothing, 0, 1))
            AplicarGestion(candidato, riesgo?.Gestion, numero, respuesta?.OpcionesGestion)
        Next
    End Sub

    Private Shared Sub Aplicar(candidato As EfectoCandidatoModel, riesgo As EfectoRiesgoImpagoModel)
        Dim probabilidad As Double? = riesgo?.Probabilidad
        candidato.ProbabilidadDevolucion = probabilidad
        candidato.RiesgoTexto = FormatearPorcentaje(probabilidad)
        candidato.NivelRiesgo = Nivel(riesgo?.Tramo, probabilidad)
        Dim motivos = If(riesgo?.Motivos, New List(Of String)).Where(Function(m) Not String.IsNullOrWhiteSpace(m)).Select(Function(m) m.Trim()).ToList()
        candidato.MotivosRiesgo = If(motivos.Any(), String.Join(Environment.NewLine, motivos), Nothing)
        ' 01/12/26: qué hacer con el recibo. Con una API anterior no viene y todo queda a Nothing.
        Dim accion = Limpio(riesgo?.Accion)
        candidato.Accion = accion
        candidato.OrdenAccion = OrdenDeAccion(accion)
        candidato.TextoAccion = If(Limpio(riesgo?.TextoAccion), accion)
        candidato.MotivoAccion = Limpio(riesgo?.MotivoAccion)
        candidato.ImporteEnRiesgo = riesgo?.ImporteEnRiesgo
    End Sub

    Public Const ACCION_LLAMAR As String = "Llamar"
    Public Const ACCION_WHATSAPP As String = "WhatsApp"
    Public Const ACCION_CORREO As String = "Correo"

    Private Shared Function Limpio(texto As String) As String
        Return If(String.IsNullOrWhiteSpace(texto), Nothing, texto.Trim())
    End Function

    ''' <summary>Para ordenar la columna «Qué hacer»: 3 llamar, 2 WhatsApp, 1 correo, 0 sin dato (o una acción que no se conoce).</summary>
    Public Shared Function OrdenDeAccion(accion As String) As Integer
        If String.Equals(accion, ACCION_LLAMAR, StringComparison.OrdinalIgnoreCase) Then
            Return 3
        ElseIf String.Equals(accion, ACCION_WHATSAPP, StringComparison.OrdinalIgnoreCase) Then
            Return 2
        ElseIf String.Equals(accion, ACCION_CORREO, StringComparison.OrdinalIgnoreCase) Then
            Return 1
        End If
        Return 0
    End Function

    ''' <summary>True si la API ha mandado alguna acción (con una API anterior, False: no se enseña la columna «Qué hacer»).</summary>
    Public Shared Function HayAcciones(respuesta As CandidatosRiesgoImpagosModel) As Boolean
        Return If(respuesta?.Efectos, New List(Of EfectoRiesgoImpagoModel)).Any(Function(e) e IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(e.Accion))
    End Function

    ''' <summary>True si la API ha mandado el importe en riesgo de algún recibo (columna «En riesgo»).</summary>
    Public Shared Function HayImporteEnRiesgo(respuesta As CandidatosRiesgoImpagosModel) As Boolean
        Return If(respuesta?.Efectos, New List(Of EfectoRiesgoImpagoModel)).Any(Function(e) e IsNot Nothing AndAlso e.ImporteEnRiesgo.HasValue)
    End Function

    ''' <summary>
    ''' 01/12/26: la línea «Esta remesa: N llamadas (X € en riesgo), M WhatsApp. Devoluciones esperadas: D.» Nothing si la API
    ''' no manda acciones (API anterior o sin permiso). Como el resumen del riesgo, sigue a lo SELECCIONADO (ajuste de Carlos
    ''' 27/11/26): si se saca de la remesa un recibo tras llamar, deja de contar.
    ''' </summary>
    Public Shared Function ComponerResumenAcciones(respuesta As CandidatosRiesgoImpagosModel, candidatos As IEnumerable(Of EfectoCandidatoModel)) As String
        If Not HayAcciones(respuesta) Then
            Return Nothing
        End If
        Dim seleccionados = If(candidatos, Enumerable.Empty(Of EfectoCandidatoModel)()).
            Where(Function(c) c IsNot Nothing AndAlso c.Seleccionado).ToList()
        Dim llamadas = seleccionados.Where(Function(c) c.OrdenAccion = 3).ToList()
        Dim whatsapps = seleccionados.Where(Function(c) c.OrdenAccion = 2).Count()
        Dim frase = $"Esta remesa: {llamadas.Count} {If(llamadas.Count = 1, "llamada", "llamadas")}"
        If llamadas.Any(Function(c) c.ImporteEnRiesgo.HasValue) Then
            Dim enRiesgo = llamadas.Where(Function(c) c.ImporteEnRiesgo.HasValue).Sum(Function(c) c.ImporteEnRiesgo.Value)
            frase &= $" ({enRiesgo.ToString("C", Cultura)} en riesgo)"
        End If
        frase &= $", {whatsapps} WhatsApp."
        Dim conProbabilidad = seleccionados.Where(Function(c) c.ProbabilidadDevolucion.HasValue).ToList()
        If conProbabilidad.Any() Then
            Dim esperadas = Math.Round(conProbabilidad.Sum(Function(c) c.ProbabilidadDevolucion.Value), 1, MidpointRounding.AwayFromZero)
            frase &= $" Devoluciones esperadas: {esperadas.ToString("0.0", Cultura)}."
        End If
        ' 02/12/26: los recibos del grupo de control (el número lo da la API, Total.Control).
        Dim control = If(respuesta.Total?.Control, 0)
        If control > 0 Then
            frase &= $" {control} de control (no se gestionan)."
        End If
        Return frase
    End Function

    ''' <summary>
    ''' 01/12/26: la ayuda de la columna «Qué hacer», con los límites que manda la API (Umbrales); sin ellos, sin números.
    ''' </summary>
    Public Shared Function ComponerAyudaAcciones(respuesta As CandidatosRiesgoImpagosModel) As String
        Dim inicio = "Lo mínimo que conviene hacer con cada recibo antes de girarlo para evitar el mayor importe de impagados."
        Dim u = respuesta?.Umbrales
        If u Is Nothing OrElse Not u.LlamarDesde.HasValue OrElse Not u.WhatsAppDesde.HasValue Then
            Return inicio & " Es una estimación con lo que ha pasado antes con cada cliente."
        End If
        Dim llamar = $"Llamar: {Porcentaje(u.LlamarDesde.Value)} o más"
        If u.ImporteGrande.HasValue AndAlso u.LlamarImporteGrandeDesde.HasValue Then
            llamar &= $", o recibos de más de {u.ImporteGrande.Value.ToString("#,##0.##", Cultura)} € con {Porcentaje(u.LlamarImporteGrandeDesde.Value)} o más"
        End If
        Dim ayuda = inicio & Environment.NewLine & llamar & "." & Environment.NewLine &
            $"WhatsApp con confirmación de lectura: del {Porcentaje(u.WhatsAppDesde.Value)} al {Porcentaje(u.LlamarDesde.Value)}." & Environment.NewLine &
            "Los demás: solo el correo de siempre, que se envía a todos."
        ' 02/12/26: el grupo de control, si la API lo manda.
        If u.ControlPorcentaje.HasValue AndAlso u.ControlPorcentaje.Value > 0 Then
            ayuda &= Environment.NewLine & $"Grupo de control: el {u.ControlPorcentaje.Value} % de los recibos que tocaría llamar o escribir se deja solo con el correo, para medir si la gestión evita devoluciones."
        End If
        Return ayuda
    End Function

#Region "Gestiones (02/12/26)"

    ' NestoAPI#896 (Carlos, 02/12/26): apuntar la gestión hecha con cada recibo y su resultado, para que el modelo no
    ' aprenda mal cuando una llamada evita la devolución. Los canales y resultados los manda la API (OpcionesGestion):
    ' aquí no se copia ningún texto ni código.

    ''' <summary>True si la API manda con qué apuntar (al menos un canal y un resultado). Si no, no se ofrece apuntar.</summary>
    Public Shared Function HayOpcionesGestion(opciones As OpcionesGestionImpagoModel) As Boolean
        Return opciones IsNot Nothing AndAlso
            If(opciones.Canales, New List(Of OpcionCanalGestionImpagoModel)).Any(Function(c) c IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(c.Codigo)) AndAlso
            If(opciones.Resultados, New List(Of OpcionResultadoGestionImpagoModel)).Any(Function(r) r IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(r.Codigo))
    End Function

    ''' <summary>Los canales que se pueden elegir (los que traen código), en el orden de la API.</summary>
    Public Shared Function CanalesValidos(opciones As OpcionesGestionImpagoModel) As List(Of OpcionCanalGestionImpagoModel)
        Return If(opciones?.Canales, New List(Of OpcionCanalGestionImpagoModel)).
            Where(Function(c) c IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(c.Codigo)).ToList()
    End Function

    ''' <summary>
    ''' Los resultados que admite ese canal, en el orden de la API. Un resultado sin lista de canales vale para todos.
    ''' Sin canal, ninguno.
    ''' </summary>
    Public Shared Function ResultadosDelCanal(opciones As OpcionesGestionImpagoModel, canal As String) As List(Of OpcionResultadoGestionImpagoModel)
        If String.IsNullOrWhiteSpace(canal) Then
            Return New List(Of OpcionResultadoGestionImpagoModel)()
        End If
        Return If(opciones?.Resultados, New List(Of OpcionResultadoGestionImpagoModel)).
            Where(Function(r) r IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(r.Codigo) AndAlso
                (r.Canales Is Nothing OrElse Not r.Canales.Any(Function(c) Not String.IsNullOrWhiteSpace(c)) OrElse
                 r.Canales.Any(Function(c) MismoCodigo(c, canal)))).ToList()
    End Function

    ''' <summary>
    ''' El canal que sale elegido: el que corresponde a la acción recomendada (Llamar → el canal «Llamada»,
    ''' WhatsApp → «WhatsApp», buscando por código o texto) y, si no hay, el primero.
    ''' </summary>
    Public Shared Function CanalPorDefecto(opciones As OpcionesGestionImpagoModel, accion As String) As String
        Dim canales = CanalesValidos(opciones)
        If Not canales.Any() Then
            Return Nothing
        End If
        Dim buscado As String = Nothing
        If String.Equals(accion?.Trim(), ACCION_LLAMAR, StringComparison.OrdinalIgnoreCase) Then
            buscado = "Llamada"
        ElseIf String.Equals(accion?.Trim(), ACCION_WHATSAPP, StringComparison.OrdinalIgnoreCase) Then
            buscado = "WhatsApp"
        End If
        Dim elegido = If(buscado Is Nothing, Nothing,
            canales.FirstOrDefault(Function(c) MismoCodigo(c.Codigo, buscado) OrElse MismoCodigo(c.Texto, buscado)))
        Return If(elegido, canales.First()).Codigo
    End Function

    ''' <summary>True si con ese resultado la nota vale: obligatoria = no en blanco; nunca más de <paramref name="longitudMaxima"/>.</summary>
    Public Shared Function NotaValida(resultado As OpcionResultadoGestionImpagoModel, nota As String, Optional longitudMaxima As Integer = LONGITUD_NOTA) As Boolean
        Dim texto = If(nota, String.Empty).Trim()
        If texto.Length > longitudMaxima Then
            Return False
        End If
        Return Not (resultado IsNot Nothing AndAlso resultado.NotaObligatoria AndAlso texto.Length = 0)
    End Function

    Public Const LONGITUD_NOTA As Integer = 500

    ''' <summary>Los candidatos del mismo cliente que <paramref name="candidato"/> (él incluido), en el orden de la lista.</summary>
    Public Shared Function RecibosDelCliente(candidatos As IEnumerable(Of EfectoCandidatoModel), candidato As EfectoCandidatoModel) As List(Of EfectoCandidatoModel)
        If candidato Is Nothing Then
            Return New List(Of EfectoCandidatoModel)()
        End If
        Dim cliente = If(candidato.Cliente, String.Empty).Trim()
        Dim lista = If(candidatos, Enumerable.Empty(Of EfectoCandidatoModel)()).
            Where(Function(c) c IsNot Nothing AndAlso String.Equals(If(c.Cliente, String.Empty).Trim(), cliente, StringComparison.OrdinalIgnoreCase)).ToList()
        If Not lista.Contains(candidato) Then
            lista.Insert(0, candidato)
        End If
        Return lista
    End Function

    ''' <summary>El cuerpo del POST api/Remesas/ModeloImpagados/Gestiones con esos recibos.</summary>
    Public Shared Function ConstruirPeticion(empresa As String, versionModelo As String, canal As String, resultado As String, nota As String,
                                             recibos As IEnumerable(Of EfectoCandidatoModel)) As ApuntarGestionImpagoModel
        Return New ApuntarGestionImpagoModel With {
            .Empresa = empresa?.Trim(),
            .Canal = canal,
            .Resultado = resultado,
            .Nota = Limpio(nota),
            .VersionModelo = versionModelo,
            .Efectos = If(recibos, Enumerable.Empty(Of EfectoCandidatoModel)()).Where(Function(c) c IsNot Nothing).
                Select(Function(c) New EfectoGestionImpagoModel With {
                    .NumOrden = c.Id,
                    .Cliente = c.Cliente?.Trim(),
                    .Contacto = c.Contacto?.Trim(),
                    .Documento = c.Documento?.Trim(),
                    .Efecto = c.Efecto?.Trim(),
                    .Importe = c.ImportePendiente,
                    .Probabilidad = c.ProbabilidadDevolucion,
                    .AccionRecomendada = c.Accion,
                    .GrupoControl = c.GrupoControl
                }).ToList()
        }
    End Function

    ''' <summary>
    ''' Tras un POST correcto: pone en cada recibo su gestión recién creada (casa por Nº de orden) y suma una a su
    ''' cuenta, sin recargar la lista. Devuelve cuántos recibos se han actualizado.
    ''' </summary>
    Public Shared Function AplicarGestionesCreadas(candidatos As IEnumerable(Of EfectoCandidatoModel), creadas As IEnumerable(Of GestionImpagoModel),
                                                   opciones As OpcionesGestionImpagoModel) As Integer
        Dim lista = If(candidatos, Enumerable.Empty(Of EfectoCandidatoModel)()).Where(Function(c) c IsNot Nothing).ToList()
        Dim actualizados = 0
        For Each creada In If(creadas, Enumerable.Empty(Of GestionImpagoModel)()).Where(Function(g) g IsNot Nothing)
            Dim candidato = lista.FirstOrDefault(Function(c) c.Id = creada.NumOrden)
            If candidato Is Nothing Then
                Continue For
            End If
            AplicarGestion(candidato, creada, candidato.NumeroGestiones + 1, opciones)
            actualizados += 1
        Next
        Return actualizados
    End Function

    ''' <summary>Pone la gestión del recibo y compone el texto de la columna y su tooltip.</summary>
    Public Shared Sub AplicarGestion(candidato As EfectoCandidatoModel, gestion As GestionImpagoModel, numero As Integer, opciones As OpcionesGestionImpagoModel)
        If candidato Is Nothing Then
            Return
        End If
        candidato.Gestion = gestion
        candidato.NumeroGestiones = If(gestion Is Nothing, Math.Max(numero, 0), Math.Max(numero, 1))
        candidato.TextoGestion = ComponerTextoGestion(gestion, opciones)
        candidato.AyudaGestion = ComponerAyudaGestion(gestion, candidato.NumeroGestiones)
    End Sub

    ''' <summary>«Llamada · No contesta · 02/12 10:15 · Ana»; Nothing sin gestión. Los textos, los de la API.</summary>
    Public Shared Function ComponerTextoGestion(gestion As GestionImpagoModel, opciones As OpcionesGestionImpagoModel) As String
        If gestion Is Nothing Then
            Return Nothing
        End If
        Dim partes As New List(Of String)
        Dim canal = CanalesValidos(opciones).FirstOrDefault(Function(c) MismoCodigo(c.Codigo, gestion.Canal))
        Dim textoCanal = If(Limpio(canal?.Texto), Limpio(gestion.Canal))
        If textoCanal IsNot Nothing Then
            partes.Add(textoCanal)
        End If
        Dim textoResultado = Limpio(gestion.TextoResultado)
        If textoResultado Is Nothing Then
            Dim resultado = If(opciones?.Resultados, New List(Of OpcionResultadoGestionImpagoModel)).
                FirstOrDefault(Function(r) r IsNot Nothing AndAlso MismoCodigo(r.Codigo, gestion.Resultado))
            textoResultado = If(Limpio(resultado?.Texto), Limpio(gestion.Resultado))
        End If
        If textoResultado IsNot Nothing Then
            partes.Add(textoResultado)
        End If
        If gestion.Fecha <> Date.MinValue Then
            partes.Add(gestion.Fecha.ToString("dd/MM HH:mm", Cultura))
        End If
        Dim usuario = UsuarioCorto(gestion.Usuario)
        If usuario IsNot Nothing Then
            partes.Add(usuario)
        End If
        Return If(partes.Any(), String.Join(" · ", partes), Nothing)
    End Function

    ''' <summary>El tooltip: la nota y, si hay más de una gestión, «N gestiones». Nothing si no hay nada que decir.</summary>
    Public Shared Function ComponerAyudaGestion(gestion As GestionImpagoModel, numero As Integer) As String
        Dim lineas As New List(Of String)
        Dim nota = Limpio(gestion?.Nota)
        If nota IsNot Nothing Then
            lineas.Add(nota)
        End If
        If numero > 1 Then
            lineas.Add($"{numero} gestiones")
        End If
        Return If(lineas.Any(), String.Join(Environment.NewLine, lineas), Nothing)
    End Function

    ' «NUEVAVISION\Ana» → «Ana»: en la columna basta con el nombre.
    Private Shared Function UsuarioCorto(usuario As String) As String
        Dim texto = Limpio(usuario)
        If texto Is Nothing Then
            Return Nothing
        End If
        Dim barra = texto.LastIndexOf("\"c)
        Return If(barra >= 0 AndAlso barra < texto.Length - 1, texto.Substring(barra + 1), texto)
    End Function

    Private Shared Function MismoCodigo(a As String, b As String) As Boolean
        Return String.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

#End Region

    Private Shared Function Porcentaje(valor As Double) As String
        Return (valor * 100).ToString("0.#", Cultura) & " %"
    End Function

    Private Shared Function Clave(empresa As String, cliente As String, documento As String, efecto As String) As String
        Return String.Join("|", {If(empresa, ""), If(cliente, ""), If(documento, ""), If(efecto, "")}.Select(Function(s) s.Trim()))
    End Function

    ''' <summary>0,237 → «23,7 %»; Nothing → Nothing.</summary>
    Public Shared Function FormatearPorcentaje(probabilidad As Double?) As String
        If Not probabilidad.HasValue Then
            Return Nothing
        End If
        Return (probabilidad.Value * 100).ToString("0.0", Cultura) & " %"
    End Function

    ''' <summary>
    ''' El color de la celda: 0 sin color (sin dato o &lt; 5 %), 1 amarillo (5-15 %), 2 naranja (15-30 %),
    ''' 3 rojo (≥ 30 %). Manda el tramo de la API; si no lo trae, los mismos límites sobre la probabilidad.
    ''' </summary>
    Public Shared Function Nivel(tramo As String, probabilidad As Double?) As Integer
        Select Case tramo?.Trim()
            Case TRAMO_MENOS_5
                Return 0
            Case TRAMO_5_15
                Return 1
            Case TRAMO_15_30
                Return 2
            Case TRAMO_30_O_MAS
                Return 3
        End Select
        If Not probabilidad.HasValue Then
            Return 0
        End If
        Dim p = probabilidad.Value
        If p >= 0.3 Then
            Return 3
        ElseIf p >= 0.15 Then
            Return 2
        ElseIf p >= 0.05 Then
            Return 1
        End If
        Return 0
    End Function

    ''' <summary>
    ''' La línea de resumen. Nothing = no se enseña nada (sin respuesta 200). Sin modelo (ConModelo false) y con
    ''' Mensaje, el Mensaje en su lugar. Si no, se calcula sobre los candidatos SELECCIONADOS (los que irían en la
    ''' remesa; ajuste de Carlos 27/11/26: la API suma también los retenidos, que hoy no se giran), con la
    ''' probabilidad que ya les puso <see cref="Casar"/> y el importe que enseña la rejilla. Ejemplo: «Riesgo de
    ''' devolución: se esperan 4,2 devoluciones (1.830,50 € en riesgo). 3 recibos con 30 % o más, 5 entre 15 y 30 %.
    ''' Fuera de la selección hay 2 recibos con 15 % o más.»
    ''' </summary>
    Public Shared Function ComponerResumen(respuesta As CandidatosRiesgoImpagosModel, candidatos As IEnumerable(Of EfectoCandidatoModel)) As String
        If respuesta Is Nothing Then
            Return Nothing
        End If
        Dim mensaje As String = If(String.IsNullOrWhiteSpace(respuesta.Mensaje), Nothing, respuesta.Mensaje.Trim())
        If Not respuesta.ConModelo AndAlso mensaje IsNot Nothing Then
            Return mensaje
        End If

        Dim todos = If(candidatos, Enumerable.Empty(Of EfectoCandidatoModel)()).Where(Function(c) c IsNot Nothing).ToList()
        Dim seleccionados = todos.Where(Function(c) c.Seleccionado).ToList()
        Dim fuera = todos.Where(Function(c) Not c.Seleccionado AndAlso c.NivelRiesgo >= 2).Count()
        Dim fraseFuera = If(fuera = 0, "",
            $" Fuera de la selección hay {fuera} {If(fuera = 1, "recibo", "recibos")} con 15 % o más.")

        If Not seleccionados.Any() Then
            Return "No hay recibos seleccionados." & fraseFuera
        End If

        Dim conProbabilidad = seleccionados.Where(Function(c) c.ProbabilidadDevolucion.HasValue).ToList()
        Dim esperadas As Double = conProbabilidad.Sum(Function(c) c.ProbabilidadDevolucion.Value)
        Dim importeEnRiesgo As Decimal = Math.Round(
            conProbabilidad.Sum(Function(c) c.ImportePendiente * CDec(c.ProbabilidadDevolucion.Value)), 2, MidpointRounding.AwayFromZero)

        Dim textoEsperadas = Math.Round(esperadas, 1, MidpointRounding.AwayFromZero).ToString("0.0", Cultura)
        Dim frase = If(textoEsperadas = "1,0",
            $"Riesgo de devolución: se espera {textoEsperadas} devolución",
            $"Riesgo de devolución: se esperan {textoEsperadas} devoluciones")
        frase &= $" ({importeEnRiesgo.ToString("C", Cultura)} en riesgo)."

        Dim altos = seleccionados.Where(Function(c) c.NivelRiesgo = 3).Count()
        Dim medios = seleccionados.Where(Function(c) c.NivelRiesgo = 2).Count()
        If altos = 0 AndAlso medios = 0 Then
            Return frase & " Ningún recibo con 15 % o más." & fraseFuera
        End If
        Dim partes As New List(Of String)
        If altos > 0 Then
            partes.Add($"{altos} {If(altos = 1, "recibo", "recibos")} con 30 % o más")
        End If
        If medios > 0 Then
            partes.Add($"{medios} {If(altos > 0, "", If(medios = 1, "recibo ", "recibos "))}entre 15 y 30 %")
        End If
        Return frase & " " & String.Join(", ", partes) & "." & fraseFuera
    End Function

End Class

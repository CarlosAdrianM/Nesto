' Sugerencia 1356: EnvioDevueltoModel, ReenvioEnvioPeticion y DecisionReenvioModel viven ahora en ControlesUsuario.Services
' (ControlesUsuario/Services/EnviosDevueltos.cs), para que los usen Agencias › Devueltos y el detalle del pedido.

''' <summary>NestoAPI#870: la respuesta de POST api/EnviosAgencias/{id}/HaVuelto (EnvioHaVueltoDTO).</summary>
Public Class EnvioHaVueltoModel
    Public Property Envio As Integer
    Public Property Empresa As String
    Public Property Agencia As Integer
    Public Property NombreAgencia As String
    Public Property CodigoBarras As String
    Public Property Pedido As Integer?
    Public Property Cliente As String
    Public Property Contacto As String
    Public Property Nombre As String
    Public Property Poblacion As String
    Public Property Estado As Short
    Public Property Bultos As Short
    Public Property FechaHaVuelto As Date?
    Public Property UsuarioHaVuelto As String
    Public Property ComoHaVuelto As String
    Public Property YaEstabaMarcado As Boolean
    Public Property Decision As String
    Public Property EnvioNuevo As Integer?
    Public Property EstadoEnvioNuevo As Short?
    Public Property ReenvioEsperando As Boolean
    Public Property AvisoEnviadoA As String
    ''' <summary>
    ''' Circuito de devoluciones (NestoAPI, 02/12/26): qué hacer con la caja que acaba de volver: «Abonar», «Reenviar» o «SinDecidir».
    ''' Con una API anterior no llega (Nothing).
    ''' </summary>
    Public Property QueHacer As String
    ''' <summary>Circuito de devoluciones: con imprimirEtiqueta=true, la etiqueta del reenvío se ha tramitado e impreso en el servidor.</summary>
    Public Property EtiquetaImpresa As Boolean
    ''' <summary>La impresora en la que ha salido (o fallado) la etiqueta del reenvío.</summary>
    Public Property Impresora As String
    ''' <summary>Por qué no se ha impreso la etiqueta del reenvío (Nothing si se ha impreso o no había reenvío esperando).</summary>
    Public Property MotivoSinEtiqueta As String
    ''' <summary>El reenvío que sigue esperando su etiqueta (Nothing si no hay o ya se ha impreso).</summary>
    Public Property ReenvioPendienteDeEtiqueta As ReenvioPendienteDeEtiquetaModel
    ''' <summary>El texto para el usuario (de usted), tal cual.</summary>
    Public Property Mensaje As String
End Class

''' <summary>Circuito de devoluciones (NestoAPI, 02/12/26): el reenvío de una caja que acaba de volver, aún sin etiqueta (ReenvioPendienteDeEtiquetaDTO).</summary>
Public Class ReenvioPendienteDeEtiquetaModel
    ''' <summary>El número del envío nuevo (el reenvío).</summary>
    Public Property Envio As Integer
    Public Property Agencia As Integer
    Public Property NombreAgencia As String
    Public Property CodigoBarras As String
    Public Property Bultos As Short
    Public Property Estado As Short
    ''' <summary>La etiqueta de esa agencia sale de Nesto, no del servidor.</summary>
    Public Property EtiquetaEnNesto As Boolean
End Class

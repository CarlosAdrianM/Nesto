Imports System.Collections.ObjectModel
Imports Nesto.Infrastructure.Shared
Imports Nesto.Modulos.Rapports.RapportsModel.SeguimientoClienteDTO

Public Interface IRapportService
    Function cargarListaRapports(empresa As String, cliente As String, contacto As String) As Task(Of ObservableCollection(Of SeguimientoClienteDTO))
    ' NestoAPI#876 (27/11/26): con incluirEquivalentes, también los rapports de sus fichas equivalentes (cada uno dice su ficha en Cliente)
    Function cargarListaRapports(empresa As String, cliente As String, contacto As String, incluirEquivalentes As Boolean) As Task(Of ObservableCollection(Of SeguimientoClienteDTO))
    Function cargarListaRapports(vendedor As String, fecha As Date) As Task(Of ObservableCollection(Of SeguimientoClienteDTO))
    Function crearRapport(rapport As SeguimientoClienteDTO) As Task(Of String)
    Function CrearCita(rapport As SeguimientoClienteDTO, fechaAviso As Date) As Task(Of String)
    Function CrearTareaPlanner(rapport As SeguimientoClienteDTO) As Task(Of String)
    Function cargarListaRapportsFiltrada(vendedor As String, filtro As String) As Task(Of ObservableCollection(Of SeguimientoClienteDTO))
    ' Sugerencia 1628: la búsqueda por una palabra con el alcance decidido por la API con el token (sus clientes o, si puede, todos).
    ' Lanza con el mensaje de la API si no deja (403) o falla.
    Function BuscarRapportsConAlcance(filtro As String, todosLosVendedores As Boolean) As Task(Of ObservableCollection(Of SeguimientoClienteDTO))
    ' Sugerencia 1628: si el usuario puede pedir los rapports de todos los vendedores. Nothing si la API no lo tiene o falla (se busca como antes).
    Function PuedeVerRapportsTodosLosVendedores() As Task(Of Boolean?)
    ' Sugerencia 1776 (Sancho): el Excel de las fichas de la cartera con las que cada vendedor no ha hablado en el último mes (cuadra con la
    ' cobertura del correo diario de rapports). El alcance lo pone la API con el token: su equipo, o todos si puede verlos.
    ' 23/12/26 (Carlos): en el escritorio remoto Excel no tiene licencia, así que no se abre aquí: la API lo manda ADJUNTO al correo del
    ' usuario (como «Facturado en tienda») y devuelve a qué correo ha ido.
    ' Lanza con el mensaje de la API si no deja (403), si el usuario no tiene correo (400) o si falla.
    Function EnviarFichasSinContactarPorCorreo() As Task(Of String)
    ' Sugerencia 1795: pide a la API el informe completo de clientes de ese periodo (los dos días incluidos). Lo prepara aparte y lo manda
    ' al correo del usuario; devuelve el mensaje que hay que enseñar. Lanza con el mensaje de la API si no deja (403) o algo no vale (400).
    Function PedirInformeClientesPorCorreo(desde As Date, hasta As Date) As Task(Of String)
    Function CargarListaEstados() As List(Of idShortDescripcion)
    Function CargarListaTipos() As List(Of idDescripcion)
    ' Nesto#558 (NestoAPI#716): motivo y comentario opcionales del cambio de estado (PUT Clientes/DejarDeVisitar); con
    ' Nothing la API anota «DejarDeVisitar» ella sola.
    Function QuitarDeMiListado(rapport As SeguimientoClienteDTO, vendedorEstetica As String, vendedorPeluqueria As String,
                               Optional motivoCambioEstado As String = Nothing, Optional comentarioCambioEstado As String = Nothing) As Task(Of Boolean)
    ' Sugerencia 752 (14/12/26): lo mismo, quitando también los otros contactos de la ficha que el usuario ha confirmado (OtrosContactos
    ' del PUT; la API los valida y lo hace todo o nada).
    Function QuitarDeMiListadoConOtrosContactos(rapport As SeguimientoClienteDTO, vendedorEstetica As String, vendedorPeluqueria As String,
                                                motivoCambioEstado As String, comentarioCambioEstado As String, otrosContactos As List(Of String)) As Task(Of Boolean)
    ' Carlos 28/12/26: las dos de arriba lanzan ClienteNoAnulableException si el rapport dice «pasar a nulo» y la ficha tiene deuda (o productos
    ' sin servir) pero se puede pedir que se anule sola cuando no la tenga. Esta la pide (lanza con el mensaje de la API si no deja).
    Function PedirAnulacionCuandoNoDeba(rapport As SeguimientoClienteDTO, contacto As String, motivoCambioEstado As String, comentarioCambioEstado As String) As Task(Of RespuestaAnulacionPendiente)
    ' Sugerencia 752: los otros contactos del cliente del rapport que lleva el vendedor del usuario (GET
    ' api/Clientes/DejarDeVisitar/OtrosContactos). Nothing si falla o la API publicada no lo tiene: se quita solo el del rapport.
    Function LeerOtrosContactosDejarDeVisitar(rapport As SeguimientoClienteDTO) As Task(Of List(Of OtroContactoDejarDeVisitar))
    ' Sugerencia 1610 (14/12/26): GET api/SeguimientosClientes/ContactoDeTrabajo con el usuario del token, antes de guardar un rapport
    ' nuevo. Nothing si falla, tarda o la API publicada no lo tiene (se guarda como siempre; el fallo va a ELMAH, sin mensaje).
    Function LeerContactoDeTrabajo(rapport As SeguimientoClienteDTO) As Task(Of ContactoDeTrabajoRespuesta)
    Function CargarClientesProbabilidad(vendedor As String, tipoInteraccion As String, grupoSubgrupo As String) As Task(Of List(Of ClienteProbabilidadVenta))
    ' NestoAPI#603: lista por prioridad y cadencia, con el ritmo del vendedor. Si la API publicada aún no
    ' tiene el endpoint (404), cae a CargarClientesProbabilidad y devuelve Ritmo = Nothing.
    Function CargarSugerenciasContacto(vendedor As String, tipoInteraccion As String, grupoSubgrupo As String) As Task(Of SugerenciasContactoRespuesta)
    ' Nesto#521: GET api/Vendedores/VisiblesEnSugerencias. Los vendedores cuyas sugerencias puede ver el usuario (el suyo,
    ' su equipo si es jefe de ventas, todos si es Dirección). Lista vacía si falla o la API publicada no lo tiene.
    Function CargarVendedoresSugerencias() As Task(Of List(Of VendedorSugerencias))
    Function CargarResumenRapports(empresa As String, cliente As String, contacto As String) As Task(Of String)
    ' NestoAPI#876 (27/11/26): el resumen con los rapports de sus fichas equivalentes
    Function CargarResumenRapports(empresa As String, cliente As String, contacto As String, incluirEquivalentes As Boolean) As Task(Of String)
    Function CargarResumenVentasCliente(clienteId As String, modoComparativa As String, agruparPor As String) As Task(Of ResumenVentasClienteResponse)
    Function CargarDetalleVentasProducto(clienteId As String, filtro As String, modoComparativa As String, agruparPor As String) As Task(Of ResumenVentasClienteResponse)
    ' NestoAPI#593: estadística del cheque regalo. Resumen: Nothing si no hay campaña o la API no lo tiene.
    Function CargarResumenChequesRegalo() As Task(Of ResumenChequesRegalo)
    Function CargarChequesRegaloPendientes(vendedor As String) As Task(Of List(Of ChequeRegaloPendiente))
    ' Sugerencia 1539: los cupones de evento sin gastar. Nothing si la API no lo tiene (404), no deja (403) o falla.
    Function CargarResumenCupones() As Task(Of ResumenCupones)
    Function CargarCuponesPendientes(vendedor As String) As Task(Of List(Of CuponPendiente))
    Function DescargarFacturaPdf(empresa As String, numeroFactura As String) As Task(Of Byte())
    Function CopiarSeguimientos(empresa As String, clienteOrigen As String, contactoOrigen As String, clienteDestino As String, contactoDestino As String, eliminarOrigen As Boolean) As Task(Of Integer)
End Interface

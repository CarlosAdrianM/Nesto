using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cliente.ViewModels;

namespace Nesto.Modulos.Cliente
{
    public class Cliente : IModuloNesto, ICliente
    {
        public void Registrar(IRegistroNesto registro)
        {
            registro.Vista<CrearClienteView>("CrearClienteView");
            registro.Vista<Modelo347View>("Modelo347View");
            // Nesto#419: ventana de Extracto de Cliente (v1 = consultar pendientes + liquidar)
            registro.Vista<ExtractoClienteView>("ExtractoClienteView");
            registro.Transitorio<IExtractoClienteService, ExtractoClienteService>();
            // Nesto#417: clientes con NIF incorrecto para Verifactu, con corrección rápida
            registro.Vista<ClientesNifIncorrectosView>("ClientesNifIncorrectosView");
            registro.Transitorio<INifIncorrectosService, NifIncorrectosService>();
            // Nesto#442: mantenimiento de códigos postales (país, ruta, vendedores)
            registro.Vista<MantenimientoCodigosPostalesView>("MantenimientoCodigosPostalesView");
            registro.Transitorio<ICodigosPostalesService, CodigosPostalesService>();
            // NestoAPI#591: eventos con señal reembolsable (mantenimiento, lista de señales y diálogo del extracto)
            registro.Vista<MantenimientoEventosView>("MantenimientoEventosView");
            registro.Vista<SenalesEventosView>("SenalesEventosView");
            registro.Transitorio<IEventosService, EventosService>();
            // Carlos 29/10/26: copiar el enlace de pago de las inscripciones (inyectable para las pruebas)
            registro.Transitorio<ControlesUsuario.Services.IServicioPortapapeles, ControlesUsuario.Services.ServicioPortapapeles>();
            registro.RegistrarDialogo<ElegirEventoDialog, ElegirEventoDialogViewModel>(ElegirEventoDialogViewModel.NOMBRE);
            // Sugerencia 1714: el ensayo de «Desliquidar» del Extracto de Cliente
            registro.RegistrarDialogo<DesliquidarDialog, DesliquidarDialogViewModel>(DesliquidarDialogViewModel.NOMBRE);
            // Nesto#517: inscribir en un evento (desde el mantenimiento y desde la ficha del cliente)
            registro.RegistrarDialogo<InscribirEventoDialog, InscribirEventoDialogViewModel>(InscribirEventoDialogViewModel.NOMBRE);
            // Nesto#545: «Anunciar otra vez» con el reclamo del aviso
            registro.RegistrarDialogo<AnunciarEventoDialog, AnunciarEventoDialogViewModel>(AnunciarEventoDialogViewModel.NOMBRE);
            // Carlos 02/12/26: el ensayo de «Pasar el curso a cupón con IVA»
            registro.RegistrarDialogo<CursoACuponDialog, CursoACuponDialogViewModel>(CursoACuponDialogViewModel.NOMBRE);
            // Sugerencia 1777: cambiar la forma de pago de una inscripción sin pagar
            registro.RegistrarDialogo<CambiarFormaPagoDialog, CambiarFormaPagoDialogViewModel>(CambiarFormaPagoDialogViewModel.NOMBRE);
            registro.RegistrarDialogo<NotificacionTelefonoView, NotificacionTelefonoViewModel>();
            // Nesto#546 (NestoAPI#693): pedidos con la fecha prometida en riesgo (la abre la cinta y el aviso de la campana)
            registro.Vista<PedidosPromesaRiesgoView>(NotificacionBuzon.VISTA_PEDIDOS_PROMESA_RIESGO);
            registro.Transitorio<PedidosPromesaRiesgoViewModel>();
            // Novedades 1258: autorizaciones de pedidos que no pasan la validación (la abren el menú de Pedidos y la campana; la plantilla las pide)
            registro.Vista<AutorizacionesPedidoView>(NotificacionBuzon.VISTA_AUTORIZACIONES_PEDIDO);
            registro.Transitorio<AutorizacionesPedidoViewModel>();
            registro.Transitorio<IServicioAutorizacionesPedido, ServicioAutorizacionesPedido>();
            // NestoAPI#918 corte 3: club Oro y Platino (propuestas por aprobar, miembros y excepciones; la abren la cinta y la campana)
            registro.Vista<ClubOroPlatinoView>(NotificacionBuzon.VISTA_CLUB_ORO_PLATINO);
            registro.Transitorio<ClubOroPlatinoViewModel>();
            registro.Transitorio<IServicioClubOroPlatino, ServicioClubOroPlatino>();
            // Nesto#584 (NestoAPI#763): horario preferible (pestaña de la ficha y lista de propuestas por revisar)
            registro.Transitorio<IHorarioPreferibleService, HorarioPreferibleService>();
            registro.Vista<HorariosPorRevisarView>("HorariosPorRevisarView");
            // Nesto#606 (NestoAPI#799): día de reparto propio del contacto (excepción al de su código postal)
            registro.Transitorio<IDiaRepartoClienteService, DiaRepartoClienteService>();
            // NestoAPI#879 (corte 3): pestaña «Direcciones» de la ficha (facturación, entrega por defecto y cambiarla)
            registro.Transitorio<IDireccionesClienteService, DireccionesClienteService>();
            // Nesto#523 (NestoAPI#623): origen del cliente (campañas) en «Crear cliente» y en la ficha
            registro.Transitorio<IOrigenesClienteService, OrigenesClienteService>();
            // NestoAPI#623 corte 4: importar el fichero de leads de Meta
            registro.Vista<ImportarLeadsMetaView>("ImportarLeadsMetaView");
            registro.Transitorio<IImportarLeadsMetaService, ImportarLeadsMetaService>();
            registro.Transitorio<ImportarLeadsMetaViewModel>();
            registro.Transitorio<HorariosPorRevisarViewModel>();
            // Nesto#618 (NestoAPI#786): «Nueva nota de cobro» (desde la ficha del cliente y desde el detalle del pedido)
            registro.Transitorio<INotaCobroService, NotaCobroService>();
            registro.RegistrarDialogo<NotaCobroDialog, NotaCobroDialogViewModel>(NotaCobroDialogViewModel.NOMBRE);
            // NestoAPI#876 (corte nuevo): cambio de forma fiscal (copiar del cliente anterior y pasar sus pedidos; alta y ficha)
            registro.Transitorio<IServicioCambioFiscal, ServicioCambioFiscal>();
            registro.RegistrarDialogo<CambioFiscalPedidosDialog, CambioFiscalPedidosDialogViewModel>(CambioFiscalPedidosDialogViewModel.NOMBRE);
            // NestoAPI#876 (27/11/26): fichas equivalentes (pestaña de la ficha y casilla del extracto y de los rapports)
            registro.Transitorio<IServicioClientesEquivalentes, ServicioClientesEquivalentes>();

            // Nesto#490 (4C.5): lo que Unity construía sin registrar
            registro.Transitorio<ClienteMenuBar>();
            registro.Transitorio<CrearClienteViewModel>();
            // Los ViewModels de sus vistas
            registro.Transitorio<Modelo347ViewModel>();
            registro.Transitorio<ExtractoClienteViewModel>();
            registro.Transitorio<ClientesNifIncorrectosViewModel>();
            registro.Transitorio<MantenimientoCodigosPostalesViewModel>();
            registro.Transitorio<MantenimientoEventosViewModel>();
            registro.Transitorio<SenalesEventosViewModel>();
            registro.Transitorio<InscripcionesClienteViewModel>(); // Nesto#517: pestaña Eventos de la ficha
        }

        public void Inicializar(IResolutorNesto resolutor)
        {
            var view = resolutor.Resolver<ClienteMenuBar>();
            if (view != null)
            {
                resolutor.Resolver<IServicioCinta>().AnadirMenu(view);
            }
        }
    }
}

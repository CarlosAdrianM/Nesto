using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Views;

namespace Nesto.Modulos.Cajas
{
    public class Cajas : IModuloNesto, ICajas
    {
        /// <summary>El nombre con el que se navega a la ventana; la campana usa el mismo (NotificacionBuzon).</summary>
        public const string FACTURAS_PENDIENTES_VERIFACTU_VIEW = NotificacionBuzon.VISTA_FACTURAS_PENDIENTES_VERIFACTU;

        /// <summary>Nesto#261: consulta de auditoría de enlaces de pago.</summary>
        public const string AUDITORIA_ENLACES_PAGO_VIEW = "AuditoriaEnlacesPagoView";

        /// <summary>Inmovilizados (Carlos 25/11/26): consulta e impresión de la etiqueta de la máquina.</summary>
        public const string INMOVILIZADOS_VIEW = "InmovilizadosView";

        /// <summary>Proyectos (gemela de NestoAPI#901): imputar apuntes a cada curso del SEPE, feria o evento y su cuenta de explotación.</summary>
        public const string PROYECTOS_VIEW = "ProyectosView";

        /// <summary>Calidad: tablero de KPI (NestoAPI#914). De momento solo con el parámetro Calidad.VerTableroKpi = 1.</summary>
        public const string TABLERO_KPI_VIEW = "TableroKpiView";

        /// <summary>Diario: asientos manuales (Nesto#669). Solo sale si la API dice que puede usarlo.</summary>
        public const string DIARIO_CONTABLE_VIEW = "DiarioContableView";

        public void Registrar(IRegistroNesto registro)
        {
            registro.Vista<CajasView>("CajasView");
            registro.Vista<BancosView>("BancosView");
            registro.Vista<MayorCuentaView>("MayorCuentaView");
            // NestoAPI#522: facturas pendientes de Verifactu (también se abre desde la campana)
            registro.Vista<FacturasPendientesVerifactuView>(FACTURAS_PENDIENTES_VERIFACTU_VIEW);
            registro.Transitorio<Interfaces.IFacturasVerifactuService, Services.FacturasVerifactuService>();
            // Nesto#261: auditoría de enlaces de pago (solo lectura)
            registro.Vista<AuditoriaEnlacesPagoView>(AUDITORIA_ENLACES_PAGO_VIEW);
            registro.Transitorio<Interfaces.IAuditoriaEnlacesPagoService, Services.AuditoriaEnlacesPagoService>();
            // Inmovilizados (25/11/26): buscar e imprimir la etiqueta «INMOVILIZADO · NO ES STOCK»
            registro.Vista<InmovilizadosView>(INMOVILIZADOS_VIEW);
            registro.Transitorio<Interfaces.IInmovilizadosService, Services.InmovilizadosService>();
            // Proyectos (NestoAPI#901): cuenta de explotación de cada curso del SEPE, feria o evento
            registro.Vista<ProyectosView>(PROYECTOS_VIEW);
            registro.Transitorio<Interfaces.IProyectosService, Services.ProyectosService>();
            // Cursos subvencionados (Carlos 02/12/26): contabilizar las horas impartidas como ingreso proporcional
            registro.RegistrarDialogo<ContabilizarHorasProyectoDialog, ViewModels.ContabilizarHorasProyectoDialogViewModel>(ViewModels.ContabilizarHorasProyectoDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.ContabilizarHorasProyectoDialogViewModel>();
            // Concesión de un curso subvencionado (Carlos 03/12/26): datos iniciales y asiento 47080001/52200000, o adoptar la hecha a mano
            registro.RegistrarDialogo<ConcesionProyectoDialog, ViewModels.ConcesionProyectoDialogViewModel>(ViewModels.ConcesionProyectoDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.ConcesionProyectoDialogViewModel>();
            // Coste de la profesora en nómina (NestoAPI#901 corte 2c, Carlos 09/12/26): imputarlo al curso por horas
            registro.RegistrarDialogo<CosteProfesoraProyectoDialog, ViewModels.CosteProfesoraProyectoDialogViewModel>(ViewModels.CosteProfesoraProyectoDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.CosteProfesoraProyectoDialogViewModel>();
            // Calidad: tablero de KPI (NestoAPI#914), solo lectura
            registro.Vista<TableroKpiView>(TABLERO_KPI_VIEW);
            registro.Transitorio<Interfaces.ITableroKpiService, Services.TableroKpiService>();
            // Nesto#669: diario de asientos manuales
            registro.Vista<DiarioContableView>(DIARIO_CONTABLE_VIEW);
            registro.Transitorio<Interfaces.IDiarioContableService, Services.DiarioContableService>();
            registro.Transitorio<ControlesUsuario.Services.IServicioPortapapeles, ControlesUsuario.Services.ServicioPortapapeles>();
            registro.RegistrarDialogo<PegarLineasDiarioDialog, ViewModels.PegarLineasDiarioDialogViewModel>(ViewModels.PegarLineasDiarioDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.PegarLineasDiarioDialogViewModel>();
            registro.RegistrarDialogo<RepetirAsientoDialog, ViewModels.RepetirAsientoDialogViewModel>(ViewModels.RepetirAsientoDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.RepetirAsientoDialogViewModel>();
            // Nesto#645: cobro en caja de la factura recién creada en la tienda (lo abre el detalle del pedido)
            registro.RegistrarDialogo<CobroCajaDialog, ViewModels.CobroCajaDialogViewModel>(ViewModels.CobroCajaDialogViewModel.NOMBRE);
            registro.Transitorio<ViewModels.CobroCajaDialogViewModel>();

            // Nesto#490 (4C.5): lo que Unity construía sin registrar
            registro.Transitorio<CajasMenuBar>();
            registro.Transitorio<CajasMenuBarViewModel>();
            // Los ViewModels de sus vistas
            registro.Transitorio<ViewModels.CajasViewModel>();
            registro.Transitorio<ViewModels.BancosViewModel>();
            registro.Transitorio<ViewModels.MayorCuentaViewModel>();
            registro.Transitorio<ViewModels.FacturasPendientesVerifactuViewModel>();
            registro.Transitorio<ViewModels.AuditoriaEnlacesPagoViewModel>();
            registro.Transitorio<ViewModels.InmovilizadosViewModel>();
            registro.Transitorio<ViewModels.ProyectosViewModel>();
            registro.Transitorio<ViewModels.TableroKpiViewModel>();
            registro.Transitorio<ViewModels.DiarioContableViewModel>();
        }

        public void Inicializar(IResolutorNesto resolutor)
        {
            var view = resolutor.Resolver<CajasMenuBar>();
            if (view != null)
            {
                resolutor.Resolver<IServicioCinta>().AnadirMenu(view);
            }
        }
    }
}

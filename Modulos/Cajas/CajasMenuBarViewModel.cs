using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using CommunityToolkit.Mvvm.Input;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Nesto.Modulos.Cajas
{
    public class CajasMenuBarViewModel : ViewModelBase
    {
        private IServicioNavegacion Navegacion { get; }
        private IConfiguracion Configuracion { get; }
        public CajasMenuBarViewModel(IServicioNavegacion navegacion, IConfiguracion configuracion, IDiarioContableService? servicioDiario = null)
        {
            Navegacion = navegacion;
            Configuracion = configuracion;

            AbrirModuloCajasCommand = new RelayCommand(OnAbrirCajasModulo, CanAbrirModuloCajas);
            AbrirModuloBancosCommand = new RelayCommand(OnAbrirBancosModulo, CanAbrirModuloBancos);
            AbrirModuloMayorCuentaCommand = new RelayCommand(OnAbrirMayorCuentaModulo, CanAbrirModuloMayorCuenta);
            AbrirFacturasVerifactuCommand = new RelayCommand(OnAbrirFacturasVerifactu, CanAbrirFacturasVerifactu);
            AbrirAuditoriaEnlacesPagoCommand = new RelayCommand(OnAbrirAuditoriaEnlacesPago, CanAbrirAuditoriaEnlacesPago);
            AbrirInmovilizadosCommand = new RelayCommand(OnAbrirInmovilizados, CanAbrirInmovilizados);
            AbrirProyectosCommand = new RelayCommand(OnAbrirProyectos, CanAbrirProyectos);
            AbrirTableroKpiCommand = new RelayCommand(OnAbrirTableroKpi, () => PuedeVerTableroKpi);
            CargaPermisoTableroKpi = CargarPermisoTableroKpiAsync();
            AbrirDiarioCommand = new RelayCommand(() => Navegacion.RequestNavigate("MainRegion", Cajas.DIARIO_CONTABLE_VIEW), () => PuedeUsarDiario);
            CargaPermisoDiario = CargarPermisoDiarioAsync(servicioDiario);
        }

        public ICommand AbrirModuloCajasCommand { get; private set; }
        private bool CanAbrirModuloCajas()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS);
        }
        private void OnAbrirCajasModulo()
        {
            Navegacion.RequestNavigate("MainRegion", "CajasView");
        }

        public ICommand AbrirModuloBancosCommand { get; private set; }
        private bool CanAbrirModuloBancos()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION);
        }
        private void OnAbrirBancosModulo()
        {
            Navegacion.RequestNavigate("MainRegion", "BancosView");
        }

        public ICommand AbrirModuloMayorCuentaCommand { get; private set; }
        private bool CanAbrirModuloMayorCuenta()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION);
        }
        private void OnAbrirMayorCuentaModulo()
        {
            Navegacion.RequestNavigate("MainRegion", "MayorCuentaView");
        }

        // NestoAPI#522: facturas pendientes de Verifactu, para Administración y Dirección
        public ICommand AbrirFacturasVerifactuCommand { get; private set; }
        private bool CanAbrirFacturasVerifactu()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        }
        private void OnAbrirFacturasVerifactu()
        {
            Navegacion.RequestNavigate("MainRegion", Cajas.FACTURAS_PENDIENTES_VERIFACTU_VIEW);
        }

        // Nesto#261: auditoría de enlaces de pago, para Administración y Dirección (la API tampoco deja a nadie más)
        public ICommand AbrirAuditoriaEnlacesPagoCommand { get; private set; }
        private bool CanAbrirAuditoriaEnlacesPago()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION);
        }
        private void OnAbrirAuditoriaEnlacesPago()
        {
            Navegacion.RequestNavigate("MainRegion", Cajas.AUDITORIA_ENLACES_PAGO_VIEW);
        }

        // Inmovilizados (25/11/26): la etiqueta se pega en la máquina en la delegación, así que la ven también Almacén y Tiendas.
        // Quién puede imprimir lo decide la API (403 con su mensaje).
        public ICommand AbrirInmovilizadosCommand { get; private set; }
        private bool CanAbrirInmovilizados()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ALMACEN) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.TIENDAS);
        }
        private void OnAbrirInmovilizados()
        {
            Navegacion.RequestNavigate("MainRegion", Cajas.INMOVILIZADOS_VIEW);
        }

        // Proyectos (gemela de NestoAPI#901): Administración, Dirección e Informática, como la API (sus 403 se enseñan tal cual).
        public ICommand AbrirProyectosCommand { get; private set; }
        private bool CanAbrirProyectos()
        {
            return Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.ADMINISTRACION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.DIRECCION) ||
                Configuracion.UsuarioEnGrupo(Constantes.GruposSeguridad.INFORMATICA);
        }
        private void OnAbrirProyectos()
        {
            Navegacion.RequestNavigate("MainRegion", Cajas.PROYECTOS_VIEW);
        }

        // Calidad: tablero de KPI (NestoAPI#914). Carlos 30/11/26: «El tablero de dirección lo ponemos solo para mí, si puede ser. Y cuando
        // los datos estén más finos, ya pondremos a dirección y a cada usuario los suyos.» Por eso NO va por grupos: solo sale con el
        // parámetro de usuario Calidad.VerTableroKpi = 1. Sin fila, con otro valor o si no se puede leer: no sale (sin error a la vista).
        public ICommand AbrirTableroKpiCommand { get; private set; }

        /// <summary>La lectura del parámetro que se lanza al crear el menú (para los tests).</summary>
        internal Task CargaPermisoTableroKpi { get; }

        private bool _puedeVerTableroKpi;
        public bool PuedeVerTableroKpi
        {
            get => _puedeVerTableroKpi;
            private set
            {
                if (SetProperty(ref _puedeVerTableroKpi, value))
                {
                    OnPropertyChanged(nameof(TableroKpiVisible));
                    (AbrirTableroKpiCommand as RelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>El grupo «Calidad» de la cinta (y, con él, su entrada del menú lateral).</summary>
        public Visibility TableroKpiVisible => PuedeVerTableroKpi ? Visibility.Visible : Visibility.Collapsed;

        private async Task CargarPermisoTableroKpiAsync()
        {
            try
            {
                string valor = await Configuracion.leerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.CalidadVerTableroKpi);
                PuedeVerTableroKpi = ReglasTableroKpi.PuedeVerTablero(valor);
            }
            catch
            {
                PuedeVerTableroKpi = false; // sin el parámetro o sin red: no sale, y sin avisos
            }
        }

        // Nesto#669: el diario de asientos manuales. Lo decide la API (GET api/DiarioContable/PuedeUsar): de momento, solo Carlos.
        public ICommand AbrirDiarioCommand { get; private set; }

        /// <summary>La pregunta a la API que se lanza al crear el menú (para los tests).</summary>
        internal Task CargaPermisoDiario { get; }

        private bool _puedeUsarDiario;
        public bool PuedeUsarDiario
        {
            get => _puedeUsarDiario;
            private set
            {
                if (SetProperty(ref _puedeUsarDiario, value))
                {
                    OnPropertyChanged(nameof(DiarioVisible));
                    (AbrirDiarioCommand as RelayCommand)?.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>El grupo «Diario contable» de la cinta (y, con él, su entrada del menú lateral).</summary>
        public Visibility DiarioVisible => PuedeUsarDiario ? Visibility.Visible : Visibility.Collapsed;

        private async Task CargarPermisoDiarioAsync(IDiarioContableService? servicio)
        {
            try
            {
                PuedeUsarDiario = servicio != null && await servicio.PuedeUsar();
            }
            catch
            {
                PuedeUsarDiario = false; // sin red o con una API anterior: no sale, y sin avisos
            }
        }

        private void OnAbrirTableroKpi()
        {
            Navegacion.RequestNavigate("MainRegion", Cajas.TABLERO_KPI_VIEW);
        }
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>
    /// Cursos subvencionados (Carlos 02/12/26): en la pestaña «Proyectos», las horas ejecutadas del proyecto elegido (GET
    /// api/Proyectos/{id}/Ejecuciones) con sus totales, y «Adoptar un apunte ya contabilizado…» (POST …/Ejecuciones/Adoptar) para
    /// regularizar lo que se contabilizó a mano antes de que existiera esto (octubre de 2026). Contabilizar horas nuevas va en su
    /// diálogo (<see cref="ContabilizarHorasProyectoDialogViewModel"/>).
    /// </summary>
    public class EjecucionesProyectoViewModel : ObservableObject
    {
        private readonly IProyectosService _servicio;
        private readonly IServicioDialogos _dialogos;
        private int _peticion;

        public EjecucionesProyectoViewModel(IProyectosService servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            AdoptarCommand = new AsyncRelayCommand(AdoptarAsync, () => Proyecto != null && !Proyecto.EstaCerrado && !EstaOcupado);
        }

        /// <summary>Se lanza tras adoptar un apunte, para que la lista de proyectos se refresque (horas ejecutadas e ingresos).</summary>
        public event EventHandler? Cambiado;

        private ProyectoModel? _proyecto;
        /// <summary>El proyecto cuyas ejecuciones se ven; null si no hay ninguno elegido o no tiene horas.</summary>
        public ProyectoModel? Proyecto
        {
            get => _proyecto;
            private set
            {
                if (SetProperty(ref _proyecto, value))
                {
                    OnPropertyChanged(nameof(HayProyecto));
                    AdoptarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>Si se enseña el panel: hay un proyecto con horas totales o con horas ya ejecutadas.</summary>
        public bool HayProyecto => Proyecto != null;

        private EjecucionesProyectoModel? _datos;
        public EjecucionesProyectoModel? Datos
        {
            get => _datos;
            private set
            {
                if (SetProperty(ref _datos, value))
                {
                    OnPropertyChanged(nameof(TextoEjecutado));
                    OnPropertyChanged(nameof(TextoPendiente));
                    OnPropertyChanged(nameof(TextoTotales));
                }
            }
        }

        public ObservableCollection<EjecucionProyectoModel> Ejecuciones { get; } = new ObservableCollection<EjecucionProyectoModel>();

        public string TextoEjecutado => Datos != null
            ? ReglasEjecucionesProyecto.TextoEjecutado(Datos.HorasTotales, Datos.HorasEjecutadas, Datos.PorcentajeEjecutado,
                Datos.ImporteReconocido, Datos.PresupuestoIngresos)
            : Proyecto?.TextoEjecutado ?? string.Empty;

        public string TextoPendiente => Datos == null ? string.Empty : ReglasEjecucionesProyecto.TextoPendiente(Datos.HorasPendientes, Datos.ImportePendiente);

        public string TextoTotales => Datos == null ? string.Empty : ReglasEjecucionesProyecto.TextoTotales(Datos.Ejecuciones);

        private string? _error;
        /// <summary>Si no se han podido leer las ejecuciones (el mensaje de la API), en el panel sin ventana.</summary>
        public string? Error
        {
            get => _error;
            private set
            {
                if (SetProperty(ref _error, value))
                {
                    OnPropertyChanged(nameof(HayError));
                }
            }
        }

        public bool HayError => !string.IsNullOrWhiteSpace(Error);

        private bool _estaCargando;
        /// <summary>Leyendo las ejecuciones (no bloquea la pantalla: se lee al elegir cada proyecto).</summary>
        public bool EstaCargando { get => _estaCargando; private set => SetProperty(ref _estaCargando, value); }

        private bool _estaOcupado;
        /// <summary>Adoptando un apunte (bloquea la pantalla).</summary>
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    AdoptarCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// Lee las ejecuciones del proyecto si tiene horas totales o ya ejecutadas; si no, vacía el panel. Si mientras tanto se elige
        /// otro proyecto, lo que llega tarde se descarta.
        /// </summary>
        public async Task CargarAsync(ProyectoModel? proyecto)
        {
            int peticion = ++_peticion;
            bool conHoras = proyecto != null && (proyecto.TieneHoras || proyecto.HorasEjecutadas > 0);
            if (!conHoras || proyecto?.Id != Proyecto?.Id)
            {
                Ejecuciones.Clear();
                Datos = null;
                Error = null;
            }
            Proyecto = conHoras ? proyecto : null;
            if (!conHoras)
            {
                return;
            }
            try
            {
                EstaCargando = true;
                EjecucionesProyectoModel datos = await _servicio.LeerEjecuciones(proyecto!.Id);
                if (peticion != _peticion)
                {
                    return;
                }
                Ejecuciones.Clear();
                foreach (EjecucionProyectoModel e in datos?.Ejecuciones?.Where(e => e != null).OrderBy(e => e.Fecha).ThenBy(e => e.Id)
                    ?? Enumerable.Empty<EjecucionProyectoModel>())
                {
                    Ejecuciones.Add(e);
                }
                Datos = datos;
                Error = null;
            }
            catch (Exception ex)
            {
                if (peticion == _peticion)
                {
                    Error = ex.Message;
                }
            }
            finally
            {
                if (peticion == _peticion)
                {
                    EstaCargando = false;
                }
            }
        }

        // ---------- Adoptar un apunte ya contabilizado ----------

        private bool _adoptarAbierto;
        /// <summary>El formulario de adoptar desplegado (está plegado: es para regularizar lo de octubre).</summary>
        public bool AdoptarAbierto { get => _adoptarAbierto; set => SetProperty(ref _adoptarAbierto, value); }

        private int? _numeroOrdenAdoptar;
        public int? NumeroOrdenAdoptar { get => _numeroOrdenAdoptar; set => SetProperty(ref _numeroOrdenAdoptar, value); }

        private decimal? _horasAdoptar;
        public decimal? HorasAdoptar { get => _horasAdoptar; set => SetProperty(ref _horasAdoptar, value); }

        private int? _sesionesAdoptar;
        public int? SesionesAdoptar { get => _sesionesAdoptar; set => SetProperty(ref _sesionesAdoptar, value); }

        private string? _resultadoAdoptar;
        /// <summary>Lo que dijo la API al adoptar (su Mensaje).</summary>
        public string? ResultadoAdoptar { get => _resultadoAdoptar; private set => SetProperty(ref _resultadoAdoptar, value); }

        public IAsyncRelayCommand AdoptarCommand { get; }

        /// <summary>Prepara el formulario con un apunte elegido en «Apuntes por imputar».</summary>
        public void PrepararAdoptar(int numeroOrden)
        {
            NumeroOrdenAdoptar = numeroOrden;
            ResultadoAdoptar = null;
            AdoptarAbierto = true;
        }

        public async Task AdoptarAsync()
        {
            ProyectoModel? proyecto = Proyecto;
            if (proyecto == null)
            {
                return;
            }
            List<string> motivos = ReglasEjecucionesProyecto.MotivosAdoptar(NumeroOrdenAdoptar, HorasAdoptar, SesionesAdoptar);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string sesiones = SesionesAdoptar.HasValue ? $" y {SesionesAdoptar.Value} sesiones" : string.Empty;
            if (!_dialogos.ShowConfirmationAnswer(ApuntesProyectosViewModel.TITULO,
                $"¿Registrar el apunte nº {NumeroOrdenAdoptar} como {ReglasEjecucionesProyecto.Horas(HorasAdoptar!.Value)} h{sesiones} ejecutadas de {proyecto.CodigoYNombre}?"
                + Environment.NewLine + "No se contabiliza nada: el apunte ya está en la contabilidad.",
                porDefectoNo: true))
            {
                return;
            }
            ResultadoEjecucionProyectoModel resultado;
            try
            {
                EstaOcupado = true;
                resultado = await _servicio.AdoptarEjecucion(proyecto.Id, new PeticionAdoptarEjecucion
                {
                    NumeroOrdenApunte = NumeroOrdenAdoptar!.Value,
                    Horas = HorasAdoptar.Value,
                    Sesiones = SesionesAdoptar
                });
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
                return;
            }
            finally
            {
                EstaOcupado = false;
            }
            ResultadoAdoptar = TextoResultadoAdoptar(resultado, NumeroOrdenAdoptar!.Value);
            NumeroOrdenAdoptar = null;
            HorasAdoptar = null;
            SesionesAdoptar = null;
            await CargarAsync(proyecto);
            Cambiado?.Invoke(this, EventArgs.Empty);
        }

        internal static string TextoResultadoAdoptar(ResultadoEjecucionProyectoModel? resultado, int numeroOrden)
        {
            string hecho = string.IsNullOrWhiteSpace(resultado?.Mensaje) ? $"Apunte nº {numeroOrden} adoptado." : resultado!.Mensaje!.Trim();
            List<string> avisos = resultado?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
            return avisos.Count == 0 ? hecho : hecho + Environment.NewLine + string.Join(Environment.NewLine, avisos);
        }
    }
}

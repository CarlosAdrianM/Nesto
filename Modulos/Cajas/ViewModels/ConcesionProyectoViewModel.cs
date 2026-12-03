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
    /// Concesión de un curso subvencionado (gemela de NestoAPI#901 corte 2b, Carlos 03/12/26): en la pestaña «Proyectos», el bloque
    /// «Concesión» del curso elegido (GET api/Proyectos/{id}/Concesion). Registrada: sus datos, lo pendiente de ejecutar y de cobrar
    /// y los cobros. Sin registrar: «Registrar la concesión…» (el diálogo con el ensayo, <see cref="ConcesionProyectoDialogViewModel"/>)
    /// y «Adoptar una concesión hecha a mano…» (POST …/Concesion/Adoptar) para las que se contabilizaron a mano antes de existir esto.
    /// Con una API anterior (la ruta no existe) el bloque no aparece y no se vuelve a preguntar.
    /// </summary>
    public class ConcesionProyectoViewModel : ObservableObject
    {
        private readonly IProyectosService _servicio;
        private readonly IServicioDialogos _dialogos;
        private int _peticion;
        private bool _servidorSinConcesion;

        public ConcesionProyectoViewModel(IProyectosService servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            RegistrarCommand = new AsyncRelayCommand(RegistrarAsync, () => PuedeRegistrar);
            AdoptarCommand = new AsyncRelayCommand(AdoptarAsync, () => PuedeRegistrar);
        }

        /// <summary>Tras registrar o adoptar, para que la lista de proyectos se refresque (presupuesto, pendientes).</summary>
        public event EventHandler? Cambiado;

        private ProyectoModel? _proyecto;
        /// <summary>El curso cuya concesión se ve; null si no hay ninguno elegido, no es un curso subvencionado o la API es anterior.</summary>
        public ProyectoModel? Proyecto
        {
            get => _proyecto;
            private set
            {
                if (SetProperty(ref _proyecto, value))
                {
                    OnPropertyChanged(nameof(HayProyecto));
                    NotificarComandos();
                }
            }
        }

        /// <summary>Si se enseña el bloque.</summary>
        public bool HayProyecto => Proyecto != null;

        private ConcesionProyectoModel? _datos;
        public ConcesionProyectoModel? Datos
        {
            get => _datos;
            private set
            {
                if (SetProperty(ref _datos, value))
                {
                    OnPropertyChanged(nameof(Registrada));
                    OnPropertyChanged(nameof(SinRegistrar));
                    OnPropertyChanged(nameof(TextoConcesion));
                    OnPropertyChanged(nameof(TextoEjecutar));
                    OnPropertyChanged(nameof(TextoCobrar));
                    OnPropertyChanged(nameof(TextoCobros));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    NotificarComandos();
                }
            }
        }

        public bool Registrada => Datos?.Registrada == true;
        /// <summary>Leída y sin concesión: se ofrece registrarla o adoptarla.</summary>
        public bool SinRegistrar => Datos != null && !Datos.Registrada;

        public string TextoConcesion => ReglasConcesionProyecto.TextoConcesion(Datos);
        public string TextoEjecutar => ReglasConcesionProyecto.TextoEjecutar(Datos);
        public string TextoCobrar => ReglasConcesionProyecto.TextoCobrar(Datos);
        public string TextoCobros => Registrada ? ReglasConcesionProyecto.TextoCobros(Datos!.Cobros) : string.Empty;

        public ObservableCollection<CobroConcesionModel> Cobros { get; } = new ObservableCollection<CobroConcesionModel>();

        public List<string> Avisos => Datos?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
        public bool HayAvisos => Avisos.Count > 0;

        private string? _error;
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
        public bool EstaCargando { get => _estaCargando; private set => SetProperty(ref _estaCargando, value); }

        private bool _estaOcupado;
        /// <summary>Adoptando (bloquea la pantalla).</summary>
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    NotificarComandos();
                }
            }
        }

        /// <summary>Un curso abierto y leído sin concesión.</summary>
        public bool PuedeRegistrar => Proyecto != null && !Proyecto.EstaCerrado && SinRegistrar && !EstaOcupado;

        /// <summary>
        /// Lee la concesión si el proyecto es un curso subvencionado; si no, vacía el bloque. Lo que llega tarde (se eligió otro) se
        /// descarta. Con una API anterior, el bloque se queda oculto para siempre en esta pantalla.
        /// </summary>
        public async Task CargarAsync(ProyectoModel? proyecto)
        {
            int peticion = ++_peticion;
            bool esCurso = !_servidorSinConcesion && ReglasConcesionProyecto.EsCursoSubvencionado(proyecto);
            if (!esCurso || proyecto?.Id != Proyecto?.Id)
            {
                Cobros.Clear();
                Datos = null;
                Error = null;
            }
            Proyecto = esCurso ? proyecto : null;
            if (!esCurso)
            {
                return;
            }
            try
            {
                EstaCargando = true;
                ConcesionProyectoModel? datos = await _servicio.LeerConcesion(proyecto!.Id);
                if (peticion != _peticion)
                {
                    return;
                }
                if (datos == null)
                {
                    _servidorSinConcesion = true;
                    Cobros.Clear();
                    Datos = null;
                    Proyecto = null;
                    return;
                }
                Cobros.Clear();
                foreach (CobroConcesionModel c in datos.Cobros?.Where(c => c != null).OrderBy(c => c.Fecha) ?? Enumerable.Empty<CobroConcesionModel>())
                {
                    Cobros.Add(c);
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

        // ---------- Registrar (diálogo con ensayo) ----------

        public IAsyncRelayCommand RegistrarCommand { get; }

        /// <summary>«Registrar la concesión…»: el diálogo con «Ver el asiento» y «Contabilizar la concesión». Al cerrar, se refresca.</summary>
        public async Task RegistrarAsync()
        {
            ProyectoModel? proyecto = Proyecto;
            if (proyecto == null)
            {
                return;
            }
            try
            {
                await _dialogos.ShowDialogAsync(ConcesionProyectoDialogViewModel.NOMBRE,
                    new ParametrosDialogo { { ConcesionProyectoDialogViewModel.PARAMETRO_PROYECTO, proyecto } });
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
            }
            Cambiado?.Invoke(this, EventArgs.Empty);
        }

        // ---------- Adoptar una concesión hecha a mano ----------

        private bool _adoptarAbierto;
        public bool AdoptarAbierto { get => _adoptarAbierto; set => SetProperty(ref _adoptarAbierto, value); }

        private int? _numeroOrdenAdoptar;
        /// <summary>El nº de orden del apunte de la 47080001 al debe.</summary>
        public int? NumeroOrdenAdoptar { get => _numeroOrdenAdoptar; set => SetProperty(ref _numeroOrdenAdoptar, value); }

        private string? _expedienteAdoptar;
        public string? ExpedienteAdoptar { get => _expedienteAdoptar; set => SetProperty(ref _expedienteAdoptar, value); }

        private string? _resultadoAdoptar;
        public string? ResultadoAdoptar { get => _resultadoAdoptar; private set => SetProperty(ref _resultadoAdoptar, value); }

        public IAsyncRelayCommand AdoptarCommand { get; }

        public async Task AdoptarAsync()
        {
            ProyectoModel? proyecto = Proyecto;
            if (proyecto == null)
            {
                return;
            }
            List<string> motivos = ReglasConcesionProyecto.MotivosAdoptar(NumeroOrdenAdoptar, ExpedienteAdoptar);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string expediente = ExpedienteAdoptar!.Trim();
            if (!_dialogos.ShowConfirmationAnswer(ApuntesProyectosViewModel.TITULO,
                $"¿Registrar el apunte nº {NumeroOrdenAdoptar} de la 47080001 como la concesión del expediente {expediente} de {proyecto.CodigoYNombre}?"
                + Environment.NewLine + "No se contabiliza nada: la concesión ya está en la contabilidad.",
                porDefectoNo: true))
            {
                return;
            }
            ResultadoConcesionProyectoModel resultado;
            try
            {
                EstaOcupado = true;
                resultado = await _servicio.AdoptarConcesion(proyecto.Id, new PeticionAdoptarConcesion
                {
                    NumeroOrdenApunte = NumeroOrdenAdoptar!.Value,
                    Expediente = expediente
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
            ResultadoAdoptar = TextoResultado(resultado, $"Concesión del expediente {expediente} adoptada.");
            NumeroOrdenAdoptar = null;
            ExpedienteAdoptar = null;
            await CargarAsync(proyecto);
            Cambiado?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>El Mensaje de la API (o <paramref name="porDefecto"/>) y debajo sus avisos.</summary>
        internal static string TextoResultado(ResultadoConcesionProyectoModel? resultado, string porDefecto)
        {
            string hecho = string.IsNullOrWhiteSpace(resultado?.Mensaje) ? porDefecto : resultado!.Mensaje!.Trim();
            List<string> avisos = resultado?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
            return avisos.Count == 0 ? hecho : hecho + Environment.NewLine + string.Join(Environment.NewLine, avisos);
        }

        private void NotificarComandos()
        {
            OnPropertyChanged(nameof(PuedeRegistrar));
            RegistrarCommand?.NotifyCanExecuteChanged();
            AdoptarCommand?.NotifyCanExecuteChanged();
        }
    }
}

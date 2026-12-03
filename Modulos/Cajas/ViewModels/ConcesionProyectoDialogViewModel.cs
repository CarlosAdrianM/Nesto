using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>
    /// Concesión de un curso subvencionado (gemela de NestoAPI#901 corte 2b, Carlos 03/12/26: «necesito poder meter los datos
    /// iniciales en la 522, en la del grupo 4, etc. cuando nos conceden un nuevo curso»). Siempre en dos pasos, como «Contabilizar
    /// horas…»: «Ver el asiento» (POST api/Proyectos/{id}/Concesion con Ensayo = true: las dos líneas 47080001 al debe / 52200000 al
    /// haber, cómo queda el proyecto y los avisos) y, solo con ese ensayo de los mismos datos a la vista, «Contabilizar la concesión».
    /// 409 CONCESION_A_MANO: se enseña el mensaje de la API con dos salidas, «Adoptar la que ya está contabilizada» (…/Adoptar con el
    /// nº de orden que da la API) o «Contabilizar de todos modos» (repite el ensayo con Confirmar; después se contabiliza con Confirmar).
    /// El POST que contabiliza nunca se reintenta.
    /// </summary>
    public class ConcesionProyectoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "ConcesionProyectoDialog";
        public const string PARAMETRO_PROYECTO = "proyecto";
        public const string PARAMETRO_HECHO = "hecho";

        private readonly IProyectosService _servicio;
        private readonly IServicioDialogos _dialogos;
        /// <summary>Los datos con los que se hizo el ensayo que se ve (null: no hay ensayo válido).</summary>
        private string? _firmaEnsayo;
        /// <summary>Los datos para los que se eligió «Contabilizar de todos modos» (se manda Confirmar).</summary>
        private string? _firmaConfirmada;

        public ConcesionProyectoDialogViewModel(IProyectosService servicio, IServicioDialogos dialogos)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            Title = "Registrar la concesión";
            VerAsientoCommand = new AsyncRelayCommand(VerAsientoAsync, () => Proyecto != null && !EstaOcupado && !Hecho);
            ContabilizarCommand = new AsyncRelayCommand(ContabilizarAsync, () => PuedeContabilizar);
            AdoptarAManoCommand = new AsyncRelayCommand(AdoptarAManoAsync, () => PuedeAdoptarAMano);
            ContabilizarDeTodosModosCommand = new AsyncRelayCommand(ContabilizarDeTodosModosAsync, () => HayConcesionAMano && !EstaOcupado && !Hecho);
            CerrarCommand = new RelayCommand(() => RaiseRequestClose(new ResultadoDialogo(Hecho ? ResultadoBoton.OK : ResultadoBoton.Cancel,
                new ParametrosDialogo { { PARAMETRO_HECHO, Hecho } })));
        }

        public IAsyncRelayCommand VerAsientoCommand { get; }
        public IAsyncRelayCommand ContabilizarCommand { get; }
        public IAsyncRelayCommand AdoptarAManoCommand { get; }
        public IAsyncRelayCommand ContabilizarDeTodosModosCommand { get; }
        public IRelayCommand CerrarCommand { get; }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            ProyectoModel? proyecto = null;
            if (parameters != null && parameters.ContainsKey(PARAMETRO_PROYECTO))
            {
                proyecto = parameters.GetValue<ProyectoModel>(PARAMETRO_PROYECTO);
            }
            Preparar(proyecto);
        }

        /// <summary>El proyecto y lo que se propone: importe = su presupuesto de ingresos; horas, sesiones y fechas, las suyas.</summary>
        internal void Preparar(ProyectoModel? proyecto)
        {
            Proyecto = proyecto;
            Title = proyecto == null ? "Registrar la concesión" : $"Registrar la concesión de {proyecto.CodigoYNombre}";
            if (proyecto != null)
            {
                _importe = proyecto.PresupuestoIngresos;
                _horasTotales = proyecto.HorasTotales;
                _sesionesTotales = proyecto.SesionesTotales;
                _fechaDesde = proyecto.FechaDesde?.Date;
                _fechaHasta = proyecto.FechaHasta?.Date;
                OnPropertyChanged(nameof(Importe));
                OnPropertyChanged(nameof(HorasTotales));
                OnPropertyChanged(nameof(SesionesTotales));
                OnPropertyChanged(nameof(FechaDesde));
                OnPropertyChanged(nameof(FechaHasta));
                TextoPresupuestoActual = proyecto.PresupuestoIngresos.HasValue
                    ? $"Presupuesto de ingresos actual: {ReglasPantallaProyectos.Euros(proyecto.PresupuestoIngresos.Value)} (lo concedido pasa a ser el presupuesto)."
                    : "El proyecto no tiene presupuesto de ingresos: lo concedido pasará a serlo.";
            }
            NotificarComandos();
        }

        private ProyectoModel? _proyecto;
        public ProyectoModel? Proyecto { get => _proyecto; private set => SetProperty(ref _proyecto, value); }

        private string _textoPresupuestoActual = string.Empty;
        public string TextoPresupuestoActual { get => _textoPresupuestoActual; private set => SetProperty(ref _textoPresupuestoActual, value); }

        // ---------- Los datos de la concesión ----------

        private string? _expediente;
        /// <summary>«2026/9547».</summary>
        public string? Expediente { get => _expediente; set => Cambiar(ref _expediente, value); }

        private DateTime? _fecha;
        /// <summary>La de la resolución (la del asiento).</summary>
        public DateTime? Fecha { get => _fecha; set => Cambiar(ref _fecha, value); }

        private decimal? _importe;
        public decimal? Importe { get => _importe; set => Cambiar(ref _importe, value); }

        private decimal? _horasTotales;
        public decimal? HorasTotales { get => _horasTotales; set => Cambiar(ref _horasTotales, value); }

        private int? _sesionesTotales;
        public int? SesionesTotales { get => _sesionesTotales; set => Cambiar(ref _sesionesTotales, value); }

        private DateTime? _fechaDesde;
        public DateTime? FechaDesde { get => _fechaDesde; set => Cambiar(ref _fechaDesde, value); }

        private DateTime? _fechaHasta;
        public DateTime? FechaHasta { get => _fechaHasta; set => Cambiar(ref _fechaHasta, value); }

        private string? _curso;
        /// <summary>Vacío: lo propone la API (MPE0210).</summary>
        public string? Curso { get => _curso; set => Cambiar(ref _curso, value); }

        private string? _concepto;
        /// <summary>Vacío: lo propone la API («Subvención MPE0210 2026»).</summary>
        public string? Concepto { get => _concepto; set => Cambiar(ref _concepto, value); }

        private void Cambiar<T>(ref T campo, T valor, [System.Runtime.CompilerServices.CallerMemberName] string? propiedad = null)
        {
            if (SetProperty(ref campo, valor, propiedad))
            {
                DatosCambiados();
            }
        }

        /// <summary>Cualquier cambio deja sin valor el ensayo y la pregunta de la hecha a mano: hay que volver a «Ver el asiento».</summary>
        private void DatosCambiados()
        {
            if (Hecho)
            {
                return;
            }
            if (Resultado != null || HayConcesionAMano)
            {
                Resultado = null;
                _firmaEnsayo = null;
                QuitarConcesionAMano();
                Estado = "Ha cambiado los datos: pulse «Ver el asiento» otra vez antes de contabilizar.";
            }
            NotificarComandos();
        }

        /// <summary>Los datos tal como se mandan, para saber si el ensayo que se ve es de estos mismos datos.</summary>
        internal string Firma() => string.Join("|",
            Limpio(Expediente) ?? string.Empty,
            Fecha?.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? string.Empty,
            Importe?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            HorasTotales?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            SesionesTotales?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            FechaDesde?.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? string.Empty,
            FechaHasta?.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? string.Empty,
            Limpio(Curso)?.ToUpperInvariant() ?? string.Empty,
            Limpio(Concepto) ?? string.Empty);

        internal PeticionConcesionProyecto Peticion(bool ensayo, bool confirmar) => new PeticionConcesionProyecto
        {
            Expediente = Limpio(Expediente),
            Fecha = Fecha?.Date,
            Importe = Importe,
            HorasTotales = HorasTotales,
            SesionesTotales = SesionesTotales,
            FechaDesde = FechaDesde?.Date,
            FechaHasta = FechaHasta?.Date,
            Curso = Limpio(Curso)?.ToUpperInvariant(),
            Concepto = Limpio(Concepto),
            Ensayo = ensayo,
            Confirmar = confirmar ? true : (bool?)null
        };

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        // ---------- Resultado (ensayo, contabilizada o adoptada) ----------

        private ResultadoConcesionProyectoModel? _resultado;
        public ResultadoConcesionProyectoModel? Resultado
        {
            get => _resultado;
            private set
            {
                if (SetProperty(ref _resultado, value))
                {
                    OnPropertyChanged(nameof(HayResultado));
                    OnPropertyChanged(nameof(TituloResultado));
                    OnPropertyChanged(nameof(Lineas));
                    OnPropertyChanged(nameof(HayLineas));
                    OnPropertyChanged(nameof(TextoProyecto));
                    OnPropertyChanged(nameof(TextoAsiento));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    NotificarComandos();
                }
            }
        }

        public bool HayResultado => Resultado != null;

        public string TituloResultado => Resultado == null ? string.Empty
            : Resultado.YaRegistrada ? "Ya estaba registrada: no se ha hecho nada"
            : !Hecho ? "Ensayo: así quedaría (todavía no se ha contabilizado nada)"
            : string.Equals(Resultado.Origen?.Trim(), "Adoptada", StringComparison.OrdinalIgnoreCase) ? "Adoptada (no se ha contabilizado nada)"
            : "Contabilizada";

        public List<LineaAsientoProyectoModel> Lineas => Resultado?.Lineas?.Where(l => l != null).ToList() ?? new List<LineaAsientoProyectoModel>();
        public bool HayLineas => Lineas.Count > 0;

        /// <summary>Cómo queda el proyecto (presupuesto, horas, sesiones y fechas).</summary>
        public string TextoProyecto => ReglasConcesionProyecto.TextoProyectoQueda(Resultado);

        /// <summary>«Asiento nº 1210001 · fecha 03/12/2026 · documento MPE0210 · delegación ALC · «Subvención MPE0210 2026»».</summary>
        public string TextoAsiento
        {
            get
            {
                if (Resultado == null)
                {
                    return string.Empty;
                }
                var partes = new List<string>();
                if (Resultado.Asiento.HasValue)
                {
                    partes.Add($"Asiento nº {Resultado.Asiento.Value}");
                }
                partes.Add($"Expediente {Resultado.Expediente?.Trim()} · fecha {Resultado.Fecha:dd/MM/yyyy} · documento {Resultado.Documento?.Trim()} · delegación {Resultado.Delegacion?.Trim()}");
                partes.Add($"Concepto: {Resultado.Concepto?.Trim()}");
                return string.Join(Environment.NewLine, partes);
            }
        }

        public List<string> Avisos => Resultado?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
        public bool HayAvisos => Avisos.Count > 0;

        private string _estado = string.Empty;
        public string Estado { get => _estado; private set => SetProperty(ref _estado, value); }

        private bool _hecho;
        /// <summary>Contabilizada, adoptada o ya registrada en el envío de verdad: no se puede hacer nada más.</summary>
        public bool Hecho
        {
            get => _hecho;
            private set
            {
                if (SetProperty(ref _hecho, value))
                {
                    OnPropertyChanged(nameof(TituloResultado));
                    NotificarComandos();
                }
            }
        }

        private bool _estaOcupado;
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

        /// <summary>Solo tras un ensayo válido (no repetido) con los mismos datos que hay ahora en pantalla.</summary>
        public bool PuedeContabilizar => Proyecto != null && !EstaOcupado && !Hecho && Resultado != null && Resultado.Ensayo && !Resultado.YaRegistrada
            && _firmaEnsayo != null && _firmaEnsayo == Firma();

        // ---------- La concesión hecha a mano (409 CONCESION_A_MANO) ----------

        private string? _concesionAMano;
        /// <summary>El mensaje de la API: qué apunte de la 47080001 parece esta concesión.</summary>
        public string? ConcesionAMano
        {
            get => _concesionAMano;
            private set
            {
                if (SetProperty(ref _concesionAMano, value))
                {
                    OnPropertyChanged(nameof(HayConcesionAMano));
                    NotificarComandos();
                }
            }
        }

        public bool HayConcesionAMano => !string.IsNullOrWhiteSpace(ConcesionAMano);

        private int? _numeroOrdenAMano;
        /// <summary>El nº de orden del apunte hecho a mano: el NumeroOrdenApunte del 409 o, con una API anterior, el del texto del mensaje (null si no hay ninguno: entonces no se ofrece adoptar).</summary>
        public int? NumeroOrdenAMano
        {
            get => _numeroOrdenAMano;
            private set
            {
                if (SetProperty(ref _numeroOrdenAMano, value))
                {
                    NotificarComandos();
                }
            }
        }

        public bool PuedeAdoptarAMano => HayConcesionAMano && NumeroOrdenAMano.HasValue && !string.IsNullOrWhiteSpace(Expediente) && !EstaOcupado && !Hecho;

        private void QuitarConcesionAMano()
        {
            ConcesionAMano = null;
            NumeroOrdenAMano = null;
        }

        // ---------- Ver el asiento, contabilizar, adoptar ----------

        /// <summary>El ensayo: no contabiliza nada.</summary>
        public async Task VerAsientoAsync()
        {
            if (Proyecto == null || Hecho)
            {
                return;
            }
            List<string> motivos = ReglasConcesionProyecto.MotivosConcesion(Expediente, Fecha, Importe, Proyecto.PresupuestoIngresos,
                HorasTotales, SesionesTotales, FechaDesde, FechaHasta, Concepto);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string firma = Firma();
            bool confirmar = _firmaConfirmada == firma;
            QuitarConcesionAMano();
            ResultadoConcesionProyectoModel? resultado = await Enviar(ensayo: true, confirmar);
            if (resultado == null)
            {
                Resultado = null;
                _firmaEnsayo = null;
                return;
            }
            _firmaEnsayo = firma;
            Resultado = resultado;
            if (resultado.YaRegistrada)
            {
                Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? "Esta concesión ya está registrada: no hay nada que contabilizar." : resultado.Mensaje!.Trim();
                return;
            }
            string siguiente = confirmar
                ? "Revise el asiento y pulse «Contabilizar la concesión» si está bien (la hecha a mano no se adopta)."
                : "Revise el asiento y pulse «Contabilizar la concesión» si está bien.";
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? siguiente : resultado.Mensaje!.Trim() + Environment.NewLine + siguiente;
        }

        /// <summary>De verdad: solo con el ensayo de estos mismos datos a la vista.</summary>
        public async Task ContabilizarAsync()
        {
            if (Proyecto == null || Hecho)
            {
                return;
            }
            string firma = Firma();
            if (!PuedeContabilizar)
            {
                _dialogos.ShowError("Pulse «Ver el asiento» con estos datos antes de contabilizar.");
                return;
            }
            ResultadoConcesionProyectoModel? resultado = await Enviar(ensayo: false, _firmaConfirmada == firma);
            if (resultado == null)
            {
                return;
            }
            Hecho = true;
            Resultado = resultado;
            string asiento = resultado.YaRegistrada ? "Ya estaba registrada."
                : resultado.Asiento.HasValue ? $"Contabilizada en el asiento nº {resultado.Asiento.Value}." : "Contabilizada.";
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? asiento : resultado.Mensaje!.Trim();
        }

        /// <summary>«Contabilizar de todos modos»: se repite el ensayo con Confirmar y, si está bien, se contabiliza con Confirmar.</summary>
        public async Task ContabilizarDeTodosModosAsync()
        {
            if (!HayConcesionAMano || Hecho)
            {
                return;
            }
            _firmaConfirmada = Firma();
            await VerAsientoAsync();
        }

        /// <summary>«Adoptar la que ya está contabilizada»: …/Concesion/Adoptar con el nº de orden que dio la API; no contabiliza nada.</summary>
        public async Task AdoptarAManoAsync()
        {
            ProyectoModel? proyecto = Proyecto;
            int? numeroOrden = NumeroOrdenAMano;
            if (proyecto == null || !numeroOrden.HasValue || Hecho)
            {
                return;
            }
            List<string> motivos = ReglasConcesionProyecto.MotivosAdoptar(numeroOrden, Expediente);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string expediente = Expediente!.Trim();
            if (!_dialogos.ShowConfirmationAnswer(Title,
                $"¿Adoptar el apunte nº {numeroOrden.Value} de la 47080001 como la concesión del expediente {expediente} de {proyecto.CodigoYNombre}?"
                + Environment.NewLine + "No se contabiliza nada ni se cambian los datos del proyecto (presupuesto, horas, fechas).",
                porDefectoNo: true))
            {
                return;
            }
            ResultadoConcesionProyectoModel resultado;
            try
            {
                EstaOcupado = true;
                resultado = await _servicio.AdoptarConcesion(proyecto.Id, new PeticionAdoptarConcesion { NumeroOrdenApunte = numeroOrden.Value, Expediente = expediente });
            }
            catch (Exception ex)
            {
                Estado = ex.Message;
                _dialogos.ShowError(ex.Message);
                return;
            }
            finally
            {
                EstaOcupado = false;
            }
            QuitarConcesionAMano();
            Hecho = true;
            Resultado = resultado;
            string hecho = string.IsNullOrWhiteSpace(resultado?.Mensaje) ? $"Adoptado el apunte nº {numeroOrden.Value}." : resultado!.Mensaje!.Trim();
            Estado = CambianDatosDelProyecto(proyecto)
                ? hecho + Environment.NewLine + "Los datos del proyecto no se han cambiado: si hace falta, pulse «Editar» en la lista."
                : hecho;
        }

        /// <summary>Si lo escrito (importe, horas, sesiones, fechas) es distinto de lo que tiene el proyecto.</summary>
        internal bool CambianDatosDelProyecto(ProyectoModel proyecto) =>
            (Importe.HasValue && Importe != proyecto.PresupuestoIngresos)
            || (HorasTotales.HasValue && HorasTotales != proyecto.HorasTotales)
            || (SesionesTotales.HasValue && SesionesTotales != proyecto.SesionesTotales)
            || (FechaDesde.HasValue && FechaDesde.Value.Date != proyecto.FechaDesde?.Date)
            || (FechaHasta.HasValue && FechaHasta.Value.Date != proyecto.FechaHasta?.Date);

        /// <summary>
        /// La llamada (una sola: nunca se reintenta). 409 CONCESION_A_MANO sin Confirmar: no es un error, se enseña con sus dos
        /// salidas. Null si no ha salido (el error ya se ha enseñado).
        /// </summary>
        private async Task<ResultadoConcesionProyectoModel?> Enviar(bool ensayo, bool confirmar)
        {
            try
            {
                EstaOcupado = true;
                return await _servicio.RegistrarConcesion(Proyecto!.Id, Peticion(ensayo, confirmar));
            }
            catch (ProyectosApiException ex) when (!confirmar
                && string.Equals(ex.Codigo, ProyectosService.CODIGO_CONCESION_A_MANO, StringComparison.OrdinalIgnoreCase))
            {
                ConcesionAMano = ex.Message;
                NumeroOrdenAMano = ReglasConcesionProyecto.NumeroOrdenConcesionAMano(ex.NumeroOrdenApunte, ex.Message);
                Estado = NumeroOrdenAMano.HasValue
                    ? "Ya hay una concesión hecha a mano que puede ser esta: elija si la adopta o si contabiliza otra."
                    : "Ya hay una concesión hecha a mano que puede ser esta: adóptela desde «Adoptar una concesión hecha a mano» o contabilice otra.";
                return null;
            }
            catch (Exception ex)
            {
                Estado = ex.Message;
                _dialogos.ShowError(ex.Message);
                return null;
            }
            finally
            {
                EstaOcupado = false;
            }
        }

        private void NotificarComandos()
        {
            OnPropertyChanged(nameof(PuedeContabilizar));
            OnPropertyChanged(nameof(PuedeAdoptarAMano));
            VerAsientoCommand?.NotifyCanExecuteChanged();
            ContabilizarCommand?.NotifyCanExecuteChanged();
            AdoptarAManoCommand?.NotifyCanExecuteChanged();
            ContabilizarDeTodosModosCommand?.NotifyCanExecuteChanged();
        }
    }
}

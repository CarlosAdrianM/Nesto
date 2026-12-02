using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Dialogs;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>
    /// Cursos subvencionados (Carlos 02/12/26): «Contabilizar horas…» de un proyecto con presupuesto de ingresos (la subvención) y
    /// horas totales. Se dicen las horas impartidas y la API contabiliza como ingreso la parte proporcional del presupuesto (regla
    /// de tres), calcando el asiento que se hacía a mano (52200000 al debe / 74000005 al haber, documento «SUBV_MMAA»).
    /// «Calcular» hace el ensayo (POST api/Proyectos/{id}/Ejecuciones con Ensayo = true) y enseña el asiento que se hará;
    /// «Contabilizar» solo se puede tras un ensayo válido CON LOS MISMOS DATOS (cambiar cualquiera lo invalida). 409
    /// EJECUCION_REPETIDA: se pregunta y, si se dice que sí, se repite con Confirmar = true.
    /// </summary>
    public class ContabilizarHorasProyectoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "ContabilizarHorasProyectoDialog";
        public const string PARAMETRO_PROYECTO = "proyecto";
        /// <summary>Opcional: las ejecuciones ya leídas (para la cabecera sin volver a pedirlas).</summary>
        public const string PARAMETRO_EJECUCIONES = "ejecuciones";
        public const string PARAMETRO_CONTABILIZADO = "contabilizado";

        private readonly IProyectosService _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly Func<DateTime> _hoy;
        /// <summary>Los datos con los que se hizo el ensayo que se ve (null: no hay ensayo válido).</summary>
        private string? _firmaEnsayo;
        /// <summary>Los datos para los que ya se dijo «sí» a la repetida (no se vuelve a preguntar al contabilizar).</summary>
        private string? _firmaConfirmada;

        public ContabilizarHorasProyectoDialogViewModel(IProyectosService servicio, IServicioDialogos dialogos)
            : this(servicio, dialogos, null)
        {
        }

        /// <param name="hoy">Para la fecha propuesta (los tests fijan el día).</param>
        internal ContabilizarHorasProyectoDialogViewModel(IProyectosService servicio, IServicioDialogos dialogos, Func<DateTime>? hoy)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            _hoy = hoy ?? (() => DateTime.Today);
            Title = "Contabilizar horas";
            _fecha = ReglasEjecucionesProyecto.FechaPorDefecto(_hoy());
            CalcularCommand = new AsyncRelayCommand(CalcularAsync, () => Proyecto != null && !EstaOcupado && !Contabilizado);
            ContabilizarCommand = new AsyncRelayCommand(ContabilizarAsync, () => PuedeContabilizar);
            CerrarCommand = new RelayCommand(() => RaiseRequestClose(new ResultadoDialogo(Contabilizado ? ResultadoBoton.OK : ResultadoBoton.Cancel,
                new ParametrosDialogo { { PARAMETRO_CONTABILIZADO, Contabilizado } })));
        }

        public IAsyncRelayCommand CalcularCommand { get; }
        public IAsyncRelayCommand ContabilizarCommand { get; }
        public IRelayCommand CerrarCommand { get; }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            ProyectoModel? proyecto = null;
            EjecucionesProyectoModel? ejecuciones = null;
            if (parameters != null && parameters.ContainsKey(PARAMETRO_PROYECTO))
            {
                proyecto = parameters.GetValue<ProyectoModel>(PARAMETRO_PROYECTO);
            }
            if (parameters != null && parameters.ContainsKey(PARAMETRO_EJECUCIONES))
            {
                ejecuciones = parameters.GetValue<EjecucionesProyectoModel>(PARAMETRO_EJECUCIONES);
            }
            Preparar(proyecto, ejecuciones);
        }

        /// <summary>El proyecto y, si se tienen, sus ejecuciones (lo que pinta la cabecera).</summary>
        internal void Preparar(ProyectoModel? proyecto, EjecucionesProyectoModel? ejecuciones)
        {
            Proyecto = proyecto;
            Title = proyecto == null ? "Contabilizar horas" : $"Contabilizar horas de {proyecto.CodigoYNombre}";
            if (proyecto != null)
            {
                decimal? horasTotales = ejecuciones?.HorasTotales ?? proyecto.HorasTotales;
                decimal horasEjecutadas = ejecuciones?.HorasEjecutadas ?? proyecto.HorasEjecutadas;
                decimal? presupuesto = ejecuciones?.PresupuestoIngresos ?? proyecto.PresupuestoIngresos;
                decimal reconocido = ejecuciones?.ImporteReconocido ?? proyecto.ImporteReconocido;
                PonerCabecera(presupuesto, horasTotales, horasEjecutadas, reconocido,
                    ejecuciones?.HorasPendientes ?? (horasTotales.HasValue ? horasTotales.Value - horasEjecutadas : (decimal?)null),
                    ejecuciones?.ImportePendiente ?? (presupuesto.HasValue ? presupuesto.Value - reconocido : (decimal?)null));
            }
            NotificarComandos();
        }

        private ProyectoModel? _proyecto;
        public ProyectoModel? Proyecto { get => _proyecto; private set => SetProperty(ref _proyecto, value); }

        // ---------- Cabecera: cómo va el curso ----------

        private string _textoPresupuesto = string.Empty;
        public string TextoPresupuesto { get => _textoPresupuesto; private set => SetProperty(ref _textoPresupuesto, value); }

        private string _textoHoras = string.Empty;
        /// <summary>«20 de 360 h ejecutadas (5,6 %)».</summary>
        public string TextoHoras { get => _textoHoras; private set => SetProperty(ref _textoHoras, value); }

        private string _textoPendienteCabecera = string.Empty;
        public string TextoPendienteCabecera { get => _textoPendienteCabecera; private set => SetProperty(ref _textoPendienteCabecera, value); }

        private void PonerCabecera(decimal? presupuesto, decimal? horasTotales, decimal horasEjecutadas, decimal reconocido,
            decimal? horasPendientes, decimal? importePendiente)
        {
            TextoPresupuesto = presupuesto.HasValue
                ? $"{ReglasPantallaProyectos.Euros(presupuesto.Value)} (reconocido hasta ahora: {ReglasPantallaProyectos.Euros(reconocido)})"
                : "Sin presupuesto de ingresos: edite el proyecto antes de contabilizar horas.";
            if (horasTotales.HasValue && horasTotales.Value > 0)
            {
                decimal pct = Math.Round(horasEjecutadas * 100M / horasTotales.Value, 1, MidpointRounding.AwayFromZero);
                TextoHoras = $"{ReglasEjecucionesProyecto.Horas(horasEjecutadas)} de {ReglasEjecucionesProyecto.Horas(horasTotales.Value)} h ejecutadas ({ReglasEjecucionesProyecto.Porcentaje(pct)})";
            }
            else
            {
                TextoHoras = "Sin horas totales: edite el proyecto antes de contabilizar horas.";
            }
            string pendiente = ReglasEjecucionesProyecto.TextoPendiente(horasPendientes, importePendiente);
            TextoPendienteCabecera = string.IsNullOrEmpty(pendiente) ? string.Empty : pendiente;
        }

        // ---------- Lo que se contabiliza ----------

        private DateTime? _fecha;
        public DateTime? Fecha
        {
            get => _fecha;
            set
            {
                if (SetProperty(ref _fecha, value))
                {
                    DatosCambiados();
                }
            }
        }

        private decimal? _horas;
        public decimal? Horas
        {
            get => _horas;
            set
            {
                if (SetProperty(ref _horas, value))
                {
                    DatosCambiados();
                }
            }
        }

        private int? _sesiones;
        /// <summary>Opcional.</summary>
        public int? Sesiones
        {
            get => _sesiones;
            set
            {
                if (SetProperty(ref _sesiones, value))
                {
                    DatosCambiados();
                }
            }
        }

        private string? _concepto;
        /// <summary>Vacío: lo propone la API.</summary>
        public string? Concepto
        {
            get => _concepto;
            set
            {
                if (SetProperty(ref _concepto, value))
                {
                    DatosCambiados();
                }
            }
        }

        private string? _documento;
        /// <summary>Vacío: lo propone la API.</summary>
        public string? Documento
        {
            get => _documento;
            set
            {
                if (SetProperty(ref _documento, value))
                {
                    DatosCambiados();
                }
            }
        }

        /// <summary>Cualquier cambio deja el ensayo sin valor: hay que volver a «Calcular».</summary>
        private void DatosCambiados()
        {
            if (Contabilizado)
            {
                return;
            }
            if (Resultado != null)
            {
                Resultado = null;
                _firmaEnsayo = null;
                Estado = "Ha cambiado los datos: pulse «Calcular» otra vez antes de contabilizar.";
            }
            NotificarComandos();
        }

        /// <summary>Los datos tal como se mandan, para saber si el ensayo que se ve es de estos mismos datos.</summary>
        internal string Firma() => string.Join("|",
            Fecha?.Date.ToString("yyyyMMdd") ?? string.Empty,
            Horas?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            Sesiones?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            Limpio(Concepto) ?? string.Empty,
            Limpio(Documento) ?? string.Empty);

        private PeticionEjecucionProyecto Peticion(bool ensayo, bool confirmar) => new PeticionEjecucionProyecto
        {
            Fecha = Fecha!.Value.Date,
            Horas = Horas!.Value,
            Sesiones = Sesiones,
            Concepto = Limpio(Concepto),
            Documento = Limpio(Documento),
            Ensayo = ensayo,
            Confirmar = confirmar ? true : (bool?)null
        };

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        // ---------- Resultado (ensayo o asiento hecho) ----------

        private ResultadoEjecucionProyectoModel? _resultado;
        /// <summary>El último ensayo válido o, tras contabilizar, lo contabilizado.</summary>
        public ResultadoEjecucionProyectoModel? Resultado
        {
            get => _resultado;
            private set
            {
                if (SetProperty(ref _resultado, value))
                {
                    OnPropertyChanged(nameof(HayResultado));
                    OnPropertyChanged(nameof(TituloResultado));
                    OnPropertyChanged(nameof(TextoImporte));
                    OnPropertyChanged(nameof(TextoAcumulado));
                    OnPropertyChanged(nameof(TextoPorcentaje));
                    OnPropertyChanged(nameof(TextoPendienteResultado));
                    OnPropertyChanged(nameof(TextoAsiento));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    NotificarComandos();
                }
            }
        }

        public bool HayResultado => Resultado != null;

        public string TituloResultado => Resultado == null ? string.Empty
            : Contabilizado ? "Contabilizado" : "Ensayo: así quedaría (todavía no se ha contabilizado nada)";

        public string TextoImporte => Resultado == null ? string.Empty
            : $"{ReglasPantallaProyectos.Euros(Resultado.Importe)} por {ReglasEjecucionesProyecto.Horas(Resultado.Horas)} h"
              + (Resultado.Sesiones.HasValue ? $" ({Resultado.Sesiones.Value} sesiones)" : string.Empty);

        public string TextoAcumulado => Resultado == null ? string.Empty
            : $"{ReglasPantallaProyectos.Euros(Resultado.ImporteAcumulado)}"
              + (Resultado.PresupuestoIngresos.HasValue ? $" de {ReglasPantallaProyectos.Euros(Resultado.PresupuestoIngresos.Value)}" : string.Empty)
              + $" · {ReglasEjecucionesProyecto.Horas(Resultado.HorasAcumuladas)}"
              + (Resultado.HorasTotales.HasValue ? $" de {ReglasEjecucionesProyecto.Horas(Resultado.HorasTotales.Value)} h" : " h");

        public string TextoPorcentaje => Resultado?.PorcentajeEjecutado.HasValue == true
            ? ReglasEjecucionesProyecto.Porcentaje(Resultado.PorcentajeEjecutado!.Value) : string.Empty;

        public string TextoPendienteResultado => Resultado?.ImportePendiente.HasValue == true
            ? ReglasPantallaProyectos.Euros(Resultado.ImportePendiente!.Value) : string.Empty;

        /// <summary>«52200000 al debe / 74000005 al haber · documento SUBV_1126 · delegación ALG · «IMPP0108 …»».</summary>
        public string TextoAsiento
        {
            get
            {
                if (Resultado == null)
                {
                    return string.Empty;
                }
                var partes = new List<string>
                {
                    $"{Resultado.CuentaDebe?.Trim()} al debe / {Resultado.CuentaHaber?.Trim()} al haber por {ReglasPantallaProyectos.Euros(Resultado.Importe)}",
                    $"Fecha {Resultado.Fecha:dd/MM/yyyy} · documento {Resultado.Documento?.Trim()} · delegación {Resultado.Delegacion?.Trim()}",
                    $"Concepto: {Resultado.Concepto?.Trim()}"
                };
                if (Resultado.Asiento.HasValue)
                {
                    partes.Insert(0, $"Asiento nº {Resultado.Asiento.Value}");
                }
                return string.Join(Environment.NewLine, partes);
            }
        }

        public List<string> Avisos => Resultado?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
        public bool HayAvisos => Avisos.Count > 0;

        private string _estado = string.Empty;
        /// <summary>Lo que ha pasado (el Mensaje de la API, «Ha cambiado los datos…», el asiento hecho).</summary>
        public string Estado { get => _estado; private set => SetProperty(ref _estado, value); }

        private bool _contabilizado;
        public bool Contabilizado
        {
            get => _contabilizado;
            private set
            {
                if (SetProperty(ref _contabilizado, value))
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

        /// <summary>Solo tras un ensayo válido con los mismos datos que hay ahora en pantalla.</summary>
        public bool PuedeContabilizar => Proyecto != null && !EstaOcupado && !Contabilizado && Resultado != null && Resultado.Ensayo
            && _firmaEnsayo != null && _firmaEnsayo == Firma();

        // ---------- Calcular y contabilizar ----------

        /// <summary>El ensayo: no contabiliza nada.</summary>
        public async Task CalcularAsync()
        {
            if (Proyecto == null || Contabilizado)
            {
                return;
            }
            List<string> motivos = ReglasEjecucionesProyecto.MotivosEjecucion(Fecha, Horas, Sesiones);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string firma = Firma();
            ResultadoEjecucionProyectoModel? resultado = await Enviar(ensayo: true, firma);
            if (resultado == null)
            {
                Resultado = null;
                _firmaEnsayo = null;
                return;
            }
            _firmaEnsayo = firma;
            Resultado = resultado;
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje)
                ? "Revise el asiento y pulse «Contabilizar» si está bien."
                : resultado.Mensaje!.Trim();
        }

        /// <summary>De verdad: solo con el ensayo de estos mismos datos a la vista.</summary>
        public async Task ContabilizarAsync()
        {
            if (Proyecto == null || Contabilizado)
            {
                return;
            }
            string firma = Firma();
            if (Resultado == null || _firmaEnsayo != firma)
            {
                _dialogos.ShowError("Pulse «Calcular» con estos datos antes de contabilizar.");
                return;
            }
            ResultadoEjecucionProyectoModel? resultado = await Enviar(ensayo: false, firma);
            if (resultado == null)
            {
                return;
            }
            Contabilizado = true;
            Resultado = resultado;
            string asiento = resultado.Asiento.HasValue ? $"Contabilizado en el asiento nº {resultado.Asiento.Value}." : "Contabilizado.";
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? asiento : $"{asiento} {resultado.Mensaje!.Trim()}";
            PonerCabecera(resultado.PresupuestoIngresos, resultado.HorasTotales, resultado.HorasAcumuladas, resultado.ImporteAcumulado,
                resultado.HorasTotales.HasValue ? resultado.HorasTotales.Value - resultado.HorasAcumuladas : (decimal?)null,
                resultado.ImportePendiente);
        }

        /// <summary>
        /// La llamada, con la pregunta de la repetida: si la API dice EJECUCION_REPETIDA y se contesta que sí, se repite con
        /// Confirmar (y al contabilizar esos mismos datos ya no se vuelve a preguntar). Null si no ha salido (el error ya se ha enseñado).
        /// </summary>
        private async Task<ResultadoEjecucionProyectoModel?> Enviar(bool ensayo, string firma)
        {
            bool confirmar = _firmaConfirmada == firma;
            try
            {
                EstaOcupado = true;
                while (true)
                {
                    try
                    {
                        return await _servicio.ContabilizarEjecucion(Proyecto!.Id, Peticion(ensayo, confirmar));
                    }
                    catch (ProyectosApiException ex) when (!confirmar
                        && string.Equals(ex.Codigo, ProyectosService.CODIGO_EJECUCION_REPETIDA, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!_dialogos.ShowConfirmationAnswer(Title, ex.Message + Environment.NewLine + Environment.NewLine
                            + "¿Quiere contabilizarla de todos modos?", porDefectoNo: true))
                        {
                            Estado = "No se ha contabilizado: ya había horas parecidas en ese periodo.";
                            return null;
                        }
                        confirmar = true;
                        _firmaConfirmada = firma;
                    }
                }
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
            CalcularCommand?.NotifyCanExecuteChanged();
            ContabilizarCommand?.NotifyCanExecuteChanged();
        }
    }
}

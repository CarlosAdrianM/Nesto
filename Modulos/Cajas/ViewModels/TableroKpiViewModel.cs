using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>Una fila de la tabla de un indicador: un dueño (almacén, vendedor, empresa…) con su valor y su nota.</summary>
    public class FilaValorKpi
    {
        public string? Kpi { get; set; }
        public string? NombreKpi { get; set; }
        public string? TipoDueno { get; set; }
        public string? Dueno { get; set; }
        /// <summary>«Almacén ALG», «Vendedor JE»…</summary>
        public string DuenoParaMostrar => string.IsNullOrWhiteSpace(TipoDueno) ? Dueno?.Trim() ?? string.Empty : $"{TipoDueno!.Trim()} {Dueno?.Trim()}".Trim();
        public string Valor { get; set; } = string.Empty;
        public string Nota { get; set; } = string.Empty;
        /// <summary>POOR, FAIR, GOOD, FANTASTIC, «Provisional» o null: la vista elige el color con esto.</summary>
        public string? ColorNota { get; set; }
        public string? Detalle { get; set; }
        public bool EsProvisional { get; set; }
    }

    /// <summary>Un indicador en el tablero de la semana: su nombre, lo que se dice de esa semana y su tabla.</summary>
    public class KpiTableroVista
    {
        public string? Kpi { get; set; }
        public string? Nombre { get; set; }
        public string? Estado { get; set; }
        public bool HayEstado => !string.IsNullOrWhiteSpace(Estado);
        public bool EsProvisional { get; set; }
        public List<FilaValorKpi> Filas { get; set; } = new List<FilaValorKpi>();
        public bool HayFilas => Filas.Count > 0;
    }

    /// <summary>Una semana de la evolución de un indicador y un dueño.</summary>
    public class FilaSemanaKpi
    {
        public DateTime Semana { get; set; }
        public string TextoSemana { get; set; } = string.Empty;
        public string Valor { get; set; } = string.Empty;
        public string Nota { get; set; } = string.Empty;
        public string? ColorNota { get; set; }
        public string? Detalle { get; set; }
        /// <summary>El valor como número, para el gráfico (null: sin valor, hueco en la línea).</summary>
        public decimal? ValorNumerico { get; set; }
        /// <summary>Provisional o en curso: en el gráfico, punto hueco y tramo discontinuo.</summary>
        public bool EsProvisional { get; set; }
        /// <summary>La mediana del valor de los demás dueños esa semana (null: no hay o la API no la manda).</summary>
        public decimal? MedianaResto { get; set; }
        public int DuenosResto { get; set; }
        /// <summary>La mediana con el formato del valor; vacía si no hay.</summary>
        public string TextoMedianaResto { get; set; } = string.Empty;
    }

    /// <summary>
    /// Calidad: tablero de KPI (NestoAPI#914). De momento solo lo ve quien tiene Calidad.VerTableroKpi = «1» (Carlos 30/11/26: «El tablero
    /// de dirección lo ponemos solo para mí»). Solo lectura: GET api/Calidad/Tablero?semana= (todos los indicadores y dueños de una semana) y,
    /// al elegir una fila, GET api/Calidad/Tablero/{kpi}/Semanas (las últimas 12 cerradas, las provisionales aparte y los umbrales). Lo
    /// provisional y lo que va en curso se rotula como tal y nunca se pinta como nota definitiva. Los errores de la API se enseñan con su
    /// mensaje.
    /// </summary>
    public class TableroKpiViewModel : ObservableObject, IReceptorNavegacion
    {
        internal const int SEMANAS_EVOLUCION = 12;

        private readonly ITableroKpiService _servicio;
        private int _versionTablero;
        private int _versionEvolucion;
        private bool _cargadoAlLlegar;

        public TableroKpiViewModel(ITableroKpiService servicio)
        {
            _servicio = servicio;
            Titulo = "Tablero de KPI";
            Semana = ReglasTableroKpi.SemanaPorDefecto(Hoy());
            SemanaAnteriorCommand = new AsyncRelayCommand(() => IrASemanaAsync(Semana.AddDays(-7)), () => !EstaOcupado);
            SemanaSiguienteCommand = new AsyncRelayCommand(() => IrASemanaAsync(Semana.AddDays(7)), PuedeIrASemanaSiguiente);
            ActualizarCommand = new AsyncRelayCommand(() => CargarAsync(Semana), () => !EstaOcupado);
        }

        private Func<DateTime> _hoy = () => DateTime.Today;
        /// <summary>
        /// El día de hoy (sustituible en los tests). Al cambiarlo se recalcula la semana por defecto: el constructor la calcula con el
        /// reloj de verdad antes de que el inicializador de objeto ponga el de mentira, y un test que no llega a leer el tablero (un error
        /// de la API) se quedaba con la semana de hoy y no con la de su «hoy».
        /// </summary>
        internal Func<DateTime> Hoy
        {
            get => _hoy;
            set
            {
                _hoy = value ?? (() => DateTime.Today);
                Semana = ReglasTableroKpi.SemanaPorDefecto(_hoy());
            }
        }

        public string Titulo { get; }

        public AsyncRelayCommand SemanaAnteriorCommand { get; }
        public AsyncRelayCommand SemanaSiguienteCommand { get; }
        public AsyncRelayCommand ActualizarCommand { get; }

        private DateTime _semana;
        /// <summary>El lunes de la semana que se enseña.</summary>
        public DateTime Semana
        {
            get => _semana;
            private set
            {
                if (SetProperty(ref _semana, ReglasTableroKpi.LunesDe(value)))
                {
                    OnPropertyChanged(nameof(TextoSemana));
                    SemanaSiguienteCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        public string TextoSemana => ReglasTableroKpi.TextoSemana(Semana);

        private ObservableCollection<KpiTableroVista> _kpis = new ObservableCollection<KpiTableroVista>();
        public ObservableCollection<KpiTableroVista> Kpis
        {
            get => _kpis;
            private set => SetProperty(ref _kpis, value);
        }

        private string? _mensajeError;
        /// <summary>El mensaje de la API (o de la conexión) cuando no se ha podido leer el tablero.</summary>
        public string? MensajeError
        {
            get => _mensajeError;
            private set
            {
                if (SetProperty(ref _mensajeError, value))
                {
                    OnPropertyChanged(nameof(HayError));
                }
            }
        }

        public bool HayError => !string.IsNullOrWhiteSpace(MensajeError);

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    SemanaAnteriorCommand?.NotifyCanExecuteChanged();
                    SemanaSiguienteCommand?.NotifyCanExecuteChanged();
                    ActualizarCommand?.NotifyCanExecuteChanged();
                }
            }
        }

        private FilaValorKpi? _filaSeleccionada;
        /// <summary>
        /// La fila elegida en alguna de las tablas: al lado sale su evolución. Hay una tabla por indicador y la vista pasa la elegida; un
        /// null (otra tabla que pierde la selección) no borra la que hay.
        /// </summary>
        public FilaValorKpi? FilaSeleccionada
        {
            get => _filaSeleccionada;
            set
            {
                if (value == null)
                {
                    return;
                }
                if (SetProperty(ref _filaSeleccionada, value))
                {
                    _ = CargarEvolucionAsync(value);
                }
            }
        }

        #region Evolución de la fila elegida

        private string? _tituloEvolucion;
        public string? TituloEvolucion
        {
            get => _tituloEvolucion;
            private set
            {
                if (SetProperty(ref _tituloEvolucion, value))
                {
                    OnPropertyChanged(nameof(HayEvolucion));
                }
            }
        }

        public bool HayEvolucion => !string.IsNullOrWhiteSpace(TituloEvolucion);

        private ObservableCollection<FilaSemanaKpi> _semanasEvolucion = new ObservableCollection<FilaSemanaKpi>();
        /// <summary>Las semanas cerradas (hasta 12), de la más nueva a la más antigua.</summary>
        public ObservableCollection<FilaSemanaKpi> SemanasEvolucion
        {
            get => _semanasEvolucion;
            private set => SetProperty(ref _semanasEvolucion, value);
        }

        private ObservableCollection<FilaSemanaKpi> _provisionalesEvolucion = new ObservableCollection<FilaSemanaKpi>();
        /// <summary>Las semanas provisionales y la que va en curso, aparte y rotuladas.</summary>
        public ObservableCollection<FilaSemanaKpi> ProvisionalesEvolucion
        {
            get => _provisionalesEvolucion;
            private set
            {
                if (SetProperty(ref _provisionalesEvolucion, value))
                {
                    OnPropertyChanged(nameof(HayProvisionalesEvolucion));
                }
            }
        }

        public bool HayProvisionalesEvolucion => ProvisionalesEvolucion.Count > 0;

        private string? _umbralesEvolucion;
        public string? UmbralesEvolucion
        {
            get => _umbralesEvolucion;
            private set => SetProperty(ref _umbralesEvolucion, value);
        }

        private string? _avisoEvolucion;
        /// <summary>El aviso de la API sobre la evolución, o el mensaje del error al leerla.</summary>
        public string? AvisoEvolucion
        {
            get => _avisoEvolucion;
            private set
            {
                if (SetProperty(ref _avisoEvolucion, value))
                {
                    OnPropertyChanged(nameof(HayAvisoEvolucion));
                }
            }
        }

        public bool HayAvisoEvolucion => !string.IsNullOrWhiteSpace(AvisoEvolucion);

        private SerieEvolucionKpi? _serieEvolucion;
        /// <summary>
        /// Lo que dibuja el gráfico encima de la tabla (Carlos 03/12/26): las semanas cerradas de la más antigua a la más nueva y detrás las
        /// provisionales, con la unidad, el sentido, los umbrales y la mediana del resto. Null sin fila elegida o mientras se lee.
        /// </summary>
        public SerieEvolucionKpi? SerieEvolucion
        {
            get => _serieEvolucion;
            private set
            {
                if (SetProperty(ref _serieEvolucion, value))
                {
                    OnPropertyChanged(nameof(HayMedianaEvolucion));
                }
            }
        }

        /// <summary>La leyenda de la línea de la fila: el dueño elegido («Vendedor JE»), o «Usted» si no se sabe.</summary>
        private string _leyendaSerie = LEYENDA_USTED;
        public string LeyendaSerie
        {
            get => _leyendaSerie;
            private set => SetProperty(ref _leyendaSerie, value);
        }

        internal const string LEYENDA_USTED = "Usted";

        /// <summary>Hay mediana del resto en alguna semana: se pinta su línea y su leyenda.</summary>
        public bool HayMedianaEvolucion => SerieEvolucion?.Puntos.Any(p => p.MedianaResto.HasValue) == true;

        #endregion

        public void AlLlegar(ParametrosNavegacion parametros)
        {
            if (_cargadoAlLlegar)
            {
                return;
            }
            _cargadoAlLlegar = true;
            _ = CargarAsync(null);
        }

        private bool PuedeIrASemanaSiguiente() => !EstaOcupado && ReglasTableroKpi.HaySemanaSiguiente(Semana, Hoy());

        internal Task IrASemanaAsync(DateTime semana)
        {
            if (ReglasTableroKpi.LunesDe(semana) > ReglasTableroKpi.LunesDe(Hoy()))
            {
                return Task.CompletedTask; // la API no da semanas que no han empezado
            }
            return CargarAsync(semana);
        }

        /// <summary>Lee el tablero de la semana (sin semana, la pasada, como la API). Nunca lanza: el error se enseña.</summary>
        internal async Task CargarAsync(DateTime? semana)
        {
            int version = ++_versionTablero;
            if (semana.HasValue)
            {
                Semana = semana.Value;
            }
            EstaOcupado = true;
            MensajeError = null;
            LimpiarEvolucion();
            _filaSeleccionada = null;
            OnPropertyChanged(nameof(FilaSeleccionada));
            try
            {
                TableroSemanaModel tablero = await _servicio.LeerTablero(semana);
                if (version != _versionTablero)
                {
                    return; // ya se ha pedido otra semana
                }
                if (tablero != null && tablero.Semana != default)
                {
                    Semana = tablero.Semana;
                }
                Kpis = new ObservableCollection<KpiTableroVista>((tablero?.Kpis ?? new List<KpiTableroModel>()).Where(k => k != null).Select(Vista));
            }
            catch (Exception ex)
            {
                if (version != _versionTablero)
                {
                    return;
                }
                Kpis = new ObservableCollection<KpiTableroVista>();
                MensajeError = Mensaje(ex, "No se ha podido leer el tablero de KPI");
            }
            finally
            {
                if (version == _versionTablero)
                {
                    EstaOcupado = false;
                }
            }
        }

        internal static KpiTableroVista Vista(KpiTableroModel kpi)
        {
            bool provisional = kpi.Provisional;
            bool enCurso = kpi.EnCurso;
            return new KpiTableroVista
            {
                Kpi = kpi.Kpi,
                Nombre = string.IsNullOrWhiteSpace(kpi.Nombre) ? kpi.Kpi : kpi.Nombre,
                Estado = ReglasTableroKpi.EstadoKpi(kpi),
                EsProvisional = provisional || enCurso,
                Filas = (kpi.Valores ?? new List<ValorTableroModel>()).Where(v => v != null).Select(v => new FilaValorKpi
                {
                    Kpi = kpi.Kpi,
                    NombreKpi = kpi.Nombre,
                    TipoDueno = v.TipoDueno,
                    Dueno = v.Dueno,
                    Valor = ReglasTableroKpi.Valor(v.Valor, kpi.Unidad),
                    Nota = ReglasTableroKpi.TextoNota(v.Nota, v.NotaProvisional, provisional, enCurso),
                    ColorNota = ReglasTableroKpi.ColorNota(v.Nota, provisional, enCurso),
                    Detalle = v.Detalle,
                    EsProvisional = provisional || enCurso
                }).ToList()
            };
        }

        /// <summary>La evolución del indicador y el dueño de la fila: las últimas 12 cerradas, las provisionales aparte y los umbrales.</summary>
        internal async Task CargarEvolucionAsync(FilaValorKpi fila)
        {
            int version = ++_versionEvolucion;
            LimpiarEvolucion();
            if (fila == null || string.IsNullOrWhiteSpace(fila.Kpi))
            {
                return;
            }
            TituloEvolucion = $"{fila.NombreKpi ?? fila.Kpi} · {fila.DuenoParaMostrar}: últimas {SEMANAS_EVOLUCION} semanas";
            try
            {
                EvolucionKpiModel evolucion = await _servicio.LeerEvolucion(fila.Kpi!, fila.TipoDueno, fila.Dueno, SEMANAS_EVOLUCION);
                if (version != _versionEvolucion || evolucion == null)
                {
                    return;
                }
                string? unidad = evolucion.Unidad;
                SemanasEvolucion = new ObservableCollection<FilaSemanaKpi>((evolucion.Semanas ?? new List<SemanaKpiModel>())
                    .Where(s => s != null)
                    .OrderByDescending(s => s.Semana)
                    .Take(SEMANAS_EVOLUCION)
                    .Select(s => new FilaSemanaKpi
                    {
                        Semana = s.Semana,
                        TextoSemana = ReglasTableroKpi.Dia(s.Semana),
                        Valor = ReglasTableroKpi.Valor(s.Valor, unidad),
                        Nota = ReglasTableroKpi.TextoNota(s.Nota, null, false, false),
                        ColorNota = ReglasTableroKpi.ColorNota(s.Nota, false, false),
                        Detalle = s.Detalle,
                        ValorNumerico = s.Valor,
                        MedianaResto = s.MedianaResto,
                        DuenosResto = s.DuenosResto,
                        TextoMedianaResto = s.MedianaResto.HasValue ? ReglasTableroKpi.Valor(s.MedianaResto, unidad) : string.Empty
                    }));
                var provisionales = (evolucion.Provisionales ?? new List<SemanaProvisionalKpiModel>())
                    .Where(p => p != null)
                    .OrderBy(p => p.Semana)
                    .Select(p => new FilaSemanaKpi
                    {
                        Semana = p.Semana,
                        TextoSemana = ReglasTableroKpi.Dia(p.Semana),
                        Valor = ReglasTableroKpi.Valor(p.Valor, unidad),
                        Nota = ReglasTableroKpi.TextoNota(null, p.NotaProvisional, true, false),
                        ColorNota = ReglasTableroKpi.COLOR_PROVISIONAL,
                        Detalle = $"Puede cambiar hasta el {ReglasTableroKpi.Dia(p.CerradaEl)}." +
                            (string.IsNullOrWhiteSpace(p.Detalle) ? string.Empty : " " + p.Detalle!.Trim()),
                        ValorNumerico = p.Valor,
                        EsProvisional = true,
                        MedianaResto = p.MedianaResto,
                        DuenosResto = p.DuenosResto,
                        TextoMedianaResto = p.MedianaResto.HasValue ? ReglasTableroKpi.Valor(p.MedianaResto, unidad) : string.Empty
                    }).ToList();
                if (evolucion.EnCurso != null)
                {
                    ValorEnCursoKpiModel c = evolucion.EnCurso;
                    provisionales.Add(new FilaSemanaKpi
                    {
                        Semana = c.Semana,
                        TextoSemana = ReglasTableroKpi.Dia(c.Semana),
                        Valor = ReglasTableroKpi.Valor(c.Valor, unidad),
                        Nota = ReglasTableroKpi.TextoNota(null, c.NotaProvisional, false, true),
                        ColorNota = ReglasTableroKpi.COLOR_PROVISIONAL,
                        Detalle = $"Lo que va de semana, hasta el {ReglasTableroKpi.Dia(c.HastaDia)}." +
                            (string.IsNullOrWhiteSpace(c.Detalle) ? string.Empty : " " + c.Detalle!.Trim()),
                        ValorNumerico = c.Valor,
                        EsProvisional = true
                    });
                }
                ProvisionalesEvolucion = new ObservableCollection<FilaSemanaKpi>(provisionales);
                LeyendaSerie = string.IsNullOrWhiteSpace(fila.DuenoParaMostrar) ? LEYENDA_USTED : fila.DuenoParaMostrar;
                SerieEvolucion = Serie(SemanasEvolucion, ProvisionalesEvolucion, evolucion);
                UmbralesEvolucion = ReglasTableroKpi.TextoUmbrales(evolucion.Umbrales, unidad);
                AvisoEvolucion = string.IsNullOrWhiteSpace(evolucion.Aviso) ? null : evolucion.Aviso!.Trim();
            }
            catch (Exception ex)
            {
                if (version == _versionEvolucion)
                {
                    AvisoEvolucion = Mensaje(ex, "No se ha podido leer la evolución del indicador");
                }
            }
        }

        private void LimpiarEvolucion()
        {
            TituloEvolucion = null;
            SemanasEvolucion = new ObservableCollection<FilaSemanaKpi>();
            ProvisionalesEvolucion = new ObservableCollection<FilaSemanaKpi>();
            UmbralesEvolucion = null;
            AvisoEvolucion = null;
            SerieEvolucion = null;
            LeyendaSerie = LEYENDA_USTED;
        }

        /// <summary>La serie del gráfico: las cerradas en orden cronológico y detrás las provisionales (y la que va en curso).</summary>
        internal static SerieEvolucionKpi Serie(IEnumerable<FilaSemanaKpi> cerradas, IEnumerable<FilaSemanaKpi> provisionales, EvolucionKpiModel evolucion)
        {
            return new SerieEvolucionKpi
            {
                Unidad = evolucion?.Unidad,
                Sentido = evolucion?.Sentido,
                Umbrales = evolucion?.Umbrales,
                Puntos = (cerradas ?? Enumerable.Empty<FilaSemanaKpi>()).OrderBy(s => s.Semana)
                    .Concat((provisionales ?? Enumerable.Empty<FilaSemanaKpi>()).OrderBy(s => s.Semana))
                    .Where(s => s != null)
                    .Select(s => new PuntoSerieKpi
                    {
                        Semana = s.Semana,
                        Valor = s.ValorNumerico,
                        ClaveColor = s.EsProvisional ? ReglasTableroKpi.COLOR_PROVISIONAL : s.ColorNota,
                        EsProvisional = s.EsProvisional,
                        Descripcion = $"Semana del {s.TextoSemana}: {s.Valor} · {s.Nota}",
                        MedianaResto = s.MedianaResto,
                        DuenosResto = s.DuenosResto,
                        DescripcionMediana = s.MedianaResto.HasValue ? $"Mediana del resto ({s.DuenosResto}): {s.TextoMedianaResto}" : null
                    }).ToList()
            };
        }

        /// <summary>El mensaje de la API tal cual; un fallo de otro tipo (red…), con el contexto delante.</summary>
        private static string Mensaje(Exception ex, string contexto)
            => ex is ErrorApiCajasException ? ex.Message : $"{contexto}: {ex.Message}";
    }
}

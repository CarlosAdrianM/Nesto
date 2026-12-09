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
    /// Imputar el coste de la profesora en nómina a un curso subvencionado (gemela de NestoAPI#901 corte 2c, Carlos 09/12/26). Se
    /// escriben las cifras del «Resumen Nómina» del mes (Coste Cargo E, Coste SS Emp, Prorrata Mes, Hor. Trabajada) y las horas de
    /// curso (se proponen las de sus ejecuciones de ese mes). Siempre en dos pasos, como la concesión: «Ver el reparto» (POST
    /// api/Proyectos/{id}/CostesProfesora con Ensayo = true: coste hora, los tres apuntes de nómina y lo que va al curso desde cada uno)
    /// y, solo con ese ensayo de los mismos datos a la vista, «Imputar». Los 409 se enseñan con el mensaje de la API; con
    /// COSTE_YA_IMPUTADO se ofrece «Sustituir», con APUNTE_YA_IMPUTADO_AL_PROYECTO «Imputar aunque…» y con APUNTES_NOMINA_DUDOSOS los
    /// candidatos para elegir el apunte. El POST de verdad nunca se reintenta.
    /// </summary>
    public class CosteProfesoraProyectoDialogViewModel : DialogoNestoBase
    {
        public const string NOMBRE = "CosteProfesoraProyectoDialog";
        public const string PARAMETRO_PROYECTO = "proyecto";
        public const string PARAMETRO_HECHO = "hecho";

        private readonly IProyectosService _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly Func<DateTime> _hoy;
        /// <summary>Los datos con los que se hizo el ensayo que se ve (null: no hay ensayo válido).</summary>
        private string? _firmaEnsayo;
        /// <summary>Las horas de curso las ha escrito quien imputa: ya no se cambian solas al cambiar el mes.</summary>
        private bool _horasEscritas;
        private bool _poniendoHoras;

        public CosteProfesoraProyectoDialogViewModel(IProyectosService servicio, IServicioDialogos dialogos)
            : this(servicio, dialogos, null)
        {
        }

        internal CosteProfesoraProyectoDialogViewModel(IProyectosService servicio, IServicioDialogos dialogos, Func<DateTime>? hoy)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            _hoy = hoy ?? (() => DateTime.Today);
            Title = "Imputar el coste de la profesora";
            VerRepartoCommand = new AsyncRelayCommand(VerRepartoAsync, () => Proyecto != null && !EstaOcupado && !Hecho);
            ImputarCommand = new AsyncRelayCommand(ImputarAsync, () => PuedeImputar);
            UsarCandidatoCommand = new RelayCommand<ApunteNominaModel?>(UsarCandidato, c => c != null && !Hecho);
            CerrarCommand = new RelayCommand(() => RaiseRequestClose(new ResultadoDialogo(Hecho ? ResultadoBoton.OK : ResultadoBoton.Cancel,
                new ParametrosDialogo { { PARAMETRO_HECHO, Hecho } })));
        }

        public IAsyncRelayCommand VerRepartoCommand { get; }
        public IAsyncRelayCommand ImputarCommand { get; }
        public IRelayCommand<ApunteNominaModel?> UsarCandidatoCommand { get; }
        public IRelayCommand CerrarCommand { get; }

        public override void OnDialogOpened(ParametrosDialogo parameters)
        {
            ProyectoModel? proyecto = null;
            if (parameters != null && parameters.ContainsKey(PARAMETRO_PROYECTO))
            {
                proyecto = parameters.GetValue<ProyectoModel>(PARAMETRO_PROYECTO);
            }
            Preparar(proyecto);
            _ = CargarAsync();
        }

        /// <summary>El proyecto y lo que se propone: el mes anterior, la profesora y la delegación de la ficha.</summary>
        internal void Preparar(ProyectoModel? proyecto)
        {
            Proyecto = proyecto;
            Title = proyecto == null ? "Imputar el coste de la profesora" : $"Coste de la profesora · {proyecto.CodigoYNombre}";
            _mes = ReglasCosteProfesora.MesPropuesto(_hoy());
            _profesora = proyecto?.Profesora?.Trim();
            _delegacionProfesora = proyecto?.DelegacionProfesora?.Trim();
            OnPropertyChanged(nameof(Mes));
            OnPropertyChanged(nameof(Profesora));
            OnPropertyChanged(nameof(DelegacionProfesora));
            NotificarComandos();
        }

        /// <summary>Lo ya imputado y las horas por mes del curso, para proponer las horas de curso. Si falla, se escriben a mano.</summary>
        public async Task CargarAsync()
        {
            if (Proyecto == null)
            {
                return;
            }
            try
            {
                EstaOcupado = true;
                Costes = await _servicio.LeerCostesProfesora(Proyecto.Id);
                if (Costes == null)
                {
                    Estado = ProyectosService.MENSAJE_SERVIDOR_ANTIGUO;
                }
            }
            catch (Exception ex)
            {
                Estado = ex.Message;
            }
            finally
            {
                EstaOcupado = false;
            }
            if (string.IsNullOrWhiteSpace(Profesora) && !string.IsNullOrWhiteSpace(Costes?.Profesora))
            {
                _profesora = Costes!.Profesora!.Trim();
                OnPropertyChanged(nameof(Profesora));
            }
            ProponerHoras();
            OnPropertyChanged(nameof(TextoDelegacionPorDefecto));
        }

        private ProyectoModel? _proyecto;
        public ProyectoModel? Proyecto { get => _proyecto; private set => SetProperty(ref _proyecto, value); }

        private CostesProfesoraProyectoModel? _costes;
        public CostesProfesoraProyectoModel? Costes
        {
            get => _costes;
            private set
            {
                if (SetProperty(ref _costes, value))
                {
                    OnPropertyChanged(nameof(TextoYaImputado));
                    OnPropertyChanged(nameof(HayYaImputado));
                    OnPropertyChanged(nameof(OfrecerSustituir));
                }
            }
        }

        // ---------- Los datos de la nómina ----------

        private DateTime? _mes;
        /// <summary>Cualquier día del mes de la nómina (se usa el mes).</summary>
        public DateTime? Mes
        {
            get => _mes;
            set
            {
                if (SetProperty(ref _mes, value))
                {
                    ProponerHoras();
                    OnPropertyChanged(nameof(TextoYaImputado));
                    OnPropertyChanged(nameof(HayYaImputado));
                    OnPropertyChanged(nameof(OfrecerSustituir));
                    DatosCambiados();
                }
            }
        }

        private string? _profesora;
        public string? Profesora
        {
            get => _profesora;
            set
            {
                if (Cambiar(ref _profesora, value))
                {
                    OnPropertyChanged(nameof(TextoYaImputado));
                    OnPropertyChanged(nameof(HayYaImputado));
                    OnPropertyChanged(nameof(OfrecerSustituir));
                }
            }
        }

        private string? _delegacionProfesora;
        /// <summary>Vacía: la de la ficha de la profesora o la del proyecto (ALC si no hay).</summary>
        public string? DelegacionProfesora { get => _delegacionProfesora; set => Cambiar(ref _delegacionProfesora, value); }

        public string TextoDelegacionPorDefecto => string.IsNullOrWhiteSpace(Costes?.DelegacionProfesora)
            ? "Vacía: la del proyecto."
            : $"Vacía: {Costes!.DelegacionProfesora!.Trim()}.";

        private decimal? _costeCargoEmpresa;
        /// <summary>«Coste Cargo E».</summary>
        public decimal? CosteCargoEmpresa { get => _costeCargoEmpresa; set => Cambiar(ref _costeCargoEmpresa, value); }

        private decimal? _costeSSEmpresa;
        /// <summary>«Coste SS Emp».</summary>
        public decimal? CosteSSEmpresa { get => _costeSSEmpresa; set => Cambiar(ref _costeSSEmpresa, value); }

        private decimal? _prorrata;
        /// <summary>«Prorrata Mes» (vacía o 0 si no tiene).</summary>
        public decimal? Prorrata { get => _prorrata; set => Cambiar(ref _prorrata, value); }

        private decimal? _horasTrabajadas;
        /// <summary>«Hor. Trabajada».</summary>
        public decimal? HorasTrabajadas { get => _horasTrabajadas; set => Cambiar(ref _horasTrabajadas, value); }

        private decimal? _horasCurso;
        /// <summary>Las horas de este curso en el mes (se proponen las de sus ejecuciones).</summary>
        public decimal? HorasCurso
        {
            get => _horasCurso;
            set
            {
                if (Cambiar(ref _horasCurso, value) && !_poniendoHoras)
                {
                    _horasEscritas = true;
                }
            }
        }

        private string _textoHorasPropuestas = string.Empty;
        public string TextoHorasPropuestas { get => _textoHorasPropuestas; private set => SetProperty(ref _textoHorasPropuestas, value); }

        /// <summary>Las horas de las ejecuciones del mes, salvo que ya las haya escrito quien imputa.</summary>
        private void ProponerHoras()
        {
            decimal? propuestas = ReglasCosteProfesora.HorasDelMes(Costes, Mes);
            TextoHorasPropuestas = !Mes.HasValue || Costes == null ? string.Empty
                : propuestas.HasValue
                    ? $"Las ejecuciones de {ReglasCosteProfesora.TextoMes(Mes.Value)} suman {propuestas.Value.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} h."
                    : $"No hay horas ejecutadas registradas en {ReglasCosteProfesora.TextoMes(Mes.Value)}: escriba las horas de curso.";
            if (_horasEscritas)
            {
                return;
            }
            _poniendoHoras = true;
            HorasCurso = propuestas;
            _poniendoHoras = false;
        }

        /// <summary>Si ese mes ya tiene el coste de la profesora imputado al curso.</summary>
        public string TextoYaImputado
        {
            get
            {
                CosteProfesoraModel? coste = ReglasCosteProfesora.CosteDelMes(Costes, Mes, Profesora);
                return coste == null ? string.Empty
                    : $"Ya está imputado el coste de {coste.Profesora?.Trim()} de {ReglasCosteProfesora.TextoMes(coste.Mes)}: "
                      + $"{ReglasPantallaProyectos.Euros(coste.Importe)} ({coste.HorasCurso.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} h de "
                      + $"{coste.HorasTrabajadas.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))}). Para cambiarlo, marque «Sustituir lo ya imputado».";
            }
        }

        public bool HayYaImputado => !string.IsNullOrEmpty(TextoYaImputado);

        private bool _sustituir;
        /// <summary>Reemplazar el coste de esa profesora y mes ya imputado al curso.</summary>
        public bool Sustituir { get => _sustituir; set => Cambiar(ref _sustituir, value); }

        private bool _confirmar;
        /// <summary>Imputar aunque el apunte ya tenga algo imputado al curso que no viene de aquí (una imputación a mano).</summary>
        public bool Confirmar { get => _confirmar; set => Cambiar(ref _confirmar, value); }

        private bool _ofrecerConfirmar;
        /// <summary>Se enseña la casilla «Imputar aunque…» (tras un 409 APUNTE_YA_IMPUTADO_AL_PROYECTO).</summary>
        public bool OfrecerConfirmar { get => _ofrecerConfirmar; private set => SetProperty(ref _ofrecerConfirmar, value); }

        private bool _ofrecerSustituir;
        /// <summary>Se enseña la casilla «Sustituir» (ya imputado ese mes, o tras un 409 COSTE_YA_IMPUTADO).</summary>
        public bool OfrecerSustituir { get => _ofrecerSustituir || HayYaImputado; private set => SetProperty(ref _ofrecerSustituir, value); }

        // ---------- Los apuntes elegidos a mano (409 APUNTES_NOMINA_DUDOSOS) ----------

        private int? _numeroOrdenSueldo;
        public int? NumeroOrdenSueldo { get => _numeroOrdenSueldo; set => Cambiar(ref _numeroOrdenSueldo, value); }

        private int? _numeroOrdenProrrata;
        public int? NumeroOrdenProrrata { get => _numeroOrdenProrrata; set => Cambiar(ref _numeroOrdenProrrata, value); }

        private int? _numeroOrdenSS;
        public int? NumeroOrdenSS { get => _numeroOrdenSS; set => Cambiar(ref _numeroOrdenSS, value); }

        private bool _apuntesAManoAbierto;
        public bool ApuntesAManoAbierto { get => _apuntesAManoAbierto; set => SetProperty(ref _apuntesAManoAbierto, value); }

        private List<ApunteNominaModel> _candidatos = new List<ApunteNominaModel>();
        /// <summary>Los apuntes entre los que la API no ha sabido elegir.</summary>
        public List<ApunteNominaModel> Candidatos
        {
            get => _candidatos;
            private set
            {
                if (SetProperty(ref _candidatos, value ?? new List<ApunteNominaModel>()))
                {
                    OnPropertyChanged(nameof(HayCandidatos));
                }
            }
        }

        public bool HayCandidatos => Candidatos.Count > 0;

        /// <summary>«Usar este»: pone su nº de orden en la casilla de su parte (por la cuenta y el concepto si no viene la parte).</summary>
        public void UsarCandidato(ApunteNominaModel? candidato)
        {
            if (candidato == null || Hecho)
            {
                return;
            }
            string parte = candidato.Parte?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(parte))
            {
                parte = candidato.Cuenta?.Trim() == "64200000" ? ReglasCosteProfesora.PARTE_SS
                    : (candidato.Concepto?.Trim().StartsWith("Prorrata", StringComparison.OrdinalIgnoreCase) ?? false) ? ReglasCosteProfesora.PARTE_PRORRATA
                    : ReglasCosteProfesora.PARTE_SUELDO;
            }
            switch (parte)
            {
                case ReglasCosteProfesora.PARTE_SS:
                    NumeroOrdenSS = candidato.NumeroOrden;
                    break;
                case ReglasCosteProfesora.PARTE_PRORRATA:
                    NumeroOrdenProrrata = candidato.NumeroOrden;
                    break;
                default:
                    NumeroOrdenSueldo = candidato.NumeroOrden;
                    break;
            }
            ApuntesAManoAbierto = true;
            Estado = $"Elegido el apunte nº {candidato.NumeroOrden} para {ReglasCosteProfesora.NombreParte(parte)}. Pulse «Ver el reparto» otra vez.";
        }

        private bool Cambiar<T>(ref T campo, T valor, [System.Runtime.CompilerServices.CallerMemberName] string? propiedad = null)
        {
            if (SetProperty(ref campo, valor, propiedad))
            {
                DatosCambiados();
                return true;
            }
            return false;
        }

        /// <summary>Cualquier cambio deja sin valor el ensayo: hay que volver a «Ver el reparto».</summary>
        private void DatosCambiados()
        {
            if (Hecho)
            {
                return;
            }
            if (Resultado != null)
            {
                Resultado = null;
                _firmaEnsayo = null;
                Estado = "Ha cambiado los datos: pulse «Ver el reparto» otra vez antes de imputar.";
            }
            NotificarComandos();
        }

        /// <summary>Los datos tal como se mandan, para saber si el ensayo que se ve es de estos mismos datos.</summary>
        internal string Firma() => string.Join("|",
            Mes.HasValue ? Mes.Value.ToString("yyyyMM", CultureInfo.InvariantCulture) : string.Empty,
            Limpio(Profesora) ?? string.Empty,
            Limpio(DelegacionProfesora)?.ToUpperInvariant() ?? string.Empty,
            CosteCargoEmpresa?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            CosteSSEmpresa?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            Prorrata?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            HorasTrabajadas?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            HorasCurso?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            NumeroOrdenSueldo?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            NumeroOrdenProrrata?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            NumeroOrdenSS?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            Sustituir ? "S" : string.Empty,
            Confirmar ? "C" : string.Empty);

        internal PeticionCosteProfesora Peticion(bool ensayo) => new PeticionCosteProfesora
        {
            Empresa = Proyecto?.Empresa?.Trim() is { Length: > 0 } empresa ? empresa : "1",
            Mes = Mes.HasValue ? new DateTime(Mes.Value.Year, Mes.Value.Month, 1) : (DateTime?)null,
            Profesora = Limpio(Profesora),
            DelegacionProfesora = Limpio(DelegacionProfesora)?.ToUpperInvariant(),
            CosteCargoEmpresa = CosteCargoEmpresa ?? 0,
            CosteSSEmpresa = CosteSSEmpresa ?? 0,
            Prorrata = Prorrata ?? 0,
            HorasTrabajadas = HorasTrabajadas ?? 0,
            Proyectos = new List<ProyectoCosteProfesoraPedido> { new ProyectoCosteProfesoraPedido { ProyectoId = Proyecto?.Id ?? 0, HorasCurso = HorasCurso } },
            NumeroOrdenSueldo = NumeroOrdenSueldo,
            NumeroOrdenProrrata = NumeroOrdenProrrata,
            NumeroOrdenSS = NumeroOrdenSS,
            Sustituir = Sustituir ? true : (bool?)null,
            Confirmar = Confirmar ? true : (bool?)null,
            Ensayo = ensayo
        };

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        // ---------- Resultado (ensayo o imputado) ----------

        private ResultadoCosteProfesoraModel? _resultado;
        public ResultadoCosteProfesoraModel? Resultado
        {
            get => _resultado;
            private set
            {
                if (SetProperty(ref _resultado, value))
                {
                    OnPropertyChanged(nameof(HayResultado));
                    OnPropertyChanged(nameof(TituloResultado));
                    OnPropertyChanged(nameof(Apuntes));
                    OnPropertyChanged(nameof(TextoCosteHora));
                    OnPropertyChanged(nameof(TextoTotal));
                    OnPropertyChanged(nameof(Avisos));
                    OnPropertyChanged(nameof(HayAvisos));
                    NotificarComandos();
                }
            }
        }

        public bool HayResultado => Resultado != null;

        public string TituloResultado => Resultado == null ? string.Empty
            : !Hecho ? "Ensayo: así se imputaría (todavía no se ha imputado nada)"
            : "Imputado";

        public List<ApunteNominaModel> Apuntes => Resultado?.Apuntes?.Where(a => a != null).ToList() ?? new List<ApunteNominaModel>();

        public string TextoCosteHora => ReglasCosteProfesora.TextoCosteHora(Resultado);

        /// <summary>«Al curso: 337,70 € (20 h)».</summary>
        public string TextoTotal
        {
            get
            {
                if (Resultado == null)
                {
                    return string.Empty;
                }
                RepartoCosteProfesoraModel? reparto = Resultado.Proyectos?.FirstOrDefault(p => p != null);
                string horas = reparto == null ? string.Empty : $" ({reparto.HorasCurso.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} h)";
                string sustituye = reparto?.Sustituye == true ? " · sustituye lo imputado antes" : string.Empty;
                return $"Al curso: {ReglasPantallaProyectos.Euros(Resultado.Total)}{horas}{sustituye}";
            }
        }

        public List<string> Avisos => Resultado?.Avisos?.Where(a => !string.IsNullOrWhiteSpace(a)).ToList() ?? new List<string>();
        public bool HayAvisos => Avisos.Count > 0;

        private string? _problema;
        /// <summary>El mensaje de un 409 de la API (se enseña en el diálogo, no en una ventana aparte).</summary>
        public string? Problema
        {
            get => _problema;
            private set
            {
                if (SetProperty(ref _problema, value))
                {
                    OnPropertyChanged(nameof(HayProblema));
                }
            }
        }

        public bool HayProblema => !string.IsNullOrWhiteSpace(Problema);

        private string _estado = string.Empty;
        public string Estado { get => _estado; private set => SetProperty(ref _estado, value); }

        private bool _hecho;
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

        /// <summary>Solo tras un ensayo válido con los mismos datos que hay ahora en pantalla y con algo que imputar.</summary>
        public bool PuedeImputar => Proyecto != null && !EstaOcupado && !Hecho && Resultado != null && Resultado.Ensayo && Resultado.Total > 0
            && _firmaEnsayo != null && _firmaEnsayo == Firma();

        // ---------- Ver el reparto e imputar ----------

        /// <summary>El ensayo: no escribe nada.</summary>
        public async Task VerRepartoAsync()
        {
            if (Proyecto == null || Hecho)
            {
                return;
            }
            List<string> motivos = ReglasCosteProfesora.Motivos(Mes, Profesora, Proyecto.Profesora ?? Costes?.Profesora, CosteCargoEmpresa, CosteSSEmpresa,
                Prorrata, HorasTrabajadas, HorasCurso);
            if (motivos.Count > 0)
            {
                _dialogos.ShowError(string.Join(Environment.NewLine, motivos));
                return;
            }
            string firma = Firma();
            ResultadoCosteProfesoraModel? resultado = await Enviar(ensayo: true);
            if (resultado == null)
            {
                Resultado = null;
                _firmaEnsayo = null;
                return;
            }
            _firmaEnsayo = firma;
            Resultado = resultado;
            string siguiente = resultado.Total > 0
                ? "Revise el reparto y pulse «Imputar» si está bien."
                : "No hay nada que imputar con estos datos.";
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? siguiente : resultado.Mensaje!.Trim() + Environment.NewLine + siguiente;
        }

        /// <summary>De verdad: solo con el ensayo de estos mismos datos a la vista.</summary>
        public async Task ImputarAsync()
        {
            if (Proyecto == null || Hecho)
            {
                return;
            }
            if (!PuedeImputar)
            {
                _dialogos.ShowError("Pulse «Ver el reparto» con estos datos antes de imputar.");
                return;
            }
            ResultadoCosteProfesoraModel? resultado = await Enviar(ensayo: false);
            if (resultado == null)
            {
                // Lo que se veía ya no vale (otra persona, o la API ha dicho que no): hay que volver a verlo
                Resultado = null;
                _firmaEnsayo = null;
                return;
            }
            Hecho = true;
            Resultado = resultado;
            Estado = string.IsNullOrWhiteSpace(resultado.Mensaje) ? $"Imputados {ReglasPantallaProyectos.Euros(resultado.Total)}." : resultado.Mensaje!.Trim();
        }

        /// <summary>
        /// La llamada (una sola: nunca se reintenta). Un 409 no es un fallo de la pantalla: se enseña su mensaje y lo que se puede hacer
        /// (sustituir, imputar aunque…, elegir el apunte). Null si no ha salido.
        /// </summary>
        private async Task<ResultadoCosteProfesoraModel?> Enviar(bool ensayo)
        {
            Problema = null;
            Candidatos = new List<ApunteNominaModel>();
            try
            {
                EstaOcupado = true;
                return await _servicio.ImputarCosteProfesora(Proyecto!.Id, Peticion(ensayo));
            }
            catch (ProyectosApiException ex) when (ex.Estado == System.Net.HttpStatusCode.Conflict)
            {
                Problema = ex.Message;
                if (string.Equals(ex.Codigo, ProyectosService.CODIGO_COSTE_YA_IMPUTADO, StringComparison.OrdinalIgnoreCase))
                {
                    OfrecerSustituir = true;
                    Estado = "Si quiere cambiar lo ya imputado, marque «Sustituir lo ya imputado» y pulse «Ver el reparto».";
                }
                else if (string.Equals(ex.Codigo, ProyectosService.CODIGO_APUNTE_YA_IMPUTADO_AL_PROYECTO, StringComparison.OrdinalIgnoreCase))
                {
                    OfrecerConfirmar = true;
                    Estado = "Si lo imputado a mano es otra cosa, marque «Imputar aunque ya tenga algo imputado» y pulse «Ver el reparto».";
                }
                else if (string.Equals(ex.Codigo, ProyectosService.CODIGO_APUNTES_NOMINA_DUDOSOS, StringComparison.OrdinalIgnoreCase))
                {
                    Candidatos = ex.Candidatos ?? new List<ApunteNominaModel>();
                    ApuntesAManoAbierto = true;
                    Estado = HayCandidatos
                        ? "Elija el apunte con «Usar este» (o escriba su nº de orden) y pulse «Ver el reparto»."
                        : "Escriba el nº de orden de cada apunte y pulse «Ver el reparto».";
                }
                else
                {
                    Estado = "Corrija lo que dice el mensaje y pulse «Ver el reparto» otra vez.";
                }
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
            OnPropertyChanged(nameof(PuedeImputar));
            VerRepartoCommand?.NotifyCanExecuteChanged();
            ImputarCommand?.NotifyCanExecuteChanged();
            UsarCandidatoCommand?.NotifyCanExecuteChanged();
        }
    }
}

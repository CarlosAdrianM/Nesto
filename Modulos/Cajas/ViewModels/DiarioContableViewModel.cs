using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.Cajas.Interfaces;
using Nesto.Modulos.Cajas.Models;
using Nesto.Modulos.Cajas.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.Cajas.ViewModels
{
    /// <summary>Una columna en el menú «Columnas».</summary>
    public class ColumnaDiarioItem : ObservableObject
    {
        public ColumnaDiarioItem(CampoDiario campo)
        {
            Clave = campo.Clave;
            Cabecera = campo.Cabecera;
            _visible = campo.ALaVista;
        }

        public string Clave { get; }
        public string Cabecera { get; }

        private bool _visible;
        public bool Visible { get => _visible; set => SetProperty(ref _visible, value); }
    }

    /// <summary>
    /// Nesto#669: la ventana «Diario contable» (asientos manuales; sustituye al «Diario Contable» de Nesto viejo). Cada línea se guarda en el servidor
    /// al salir de ella, de una en una. Siempre hay una línea en blanco al final, que hereda de la anterior.
    /// </summary>
    public class DiarioContableViewModel : ObservableObject, IReceptorNavegacion
    {
        internal const string FALTA_LA_CUENTA = "Falta la cuenta: la línea no se guarda hasta que la tenga.";

        private readonly IDiarioContableService _servicio;
        private readonly IServicioDialogos _dialogos;
        private readonly IConfiguracion _configuracion;
        private readonly IServicioPortapapeles _portapapeles;
        private readonly IServicioCodigosMaestros? _codigos;
        private readonly Dictionary<LineaDiarioItem, Task<bool>> _guardados = new Dictionary<LineaDiarioItem, Task<bool>>();
        private readonly Dictionary<LineaDiarioItem, Task> _consultas = new Dictionary<LineaDiarioItem, Task>();
        private bool _cargado;
        private bool _enBloque;
        private bool _poniendoCuenta;
        private bool _cambiandoEmpresa;
        private string? _numeroCargado;

        public DiarioContableViewModel(IDiarioContableService servicio, IServicioDialogos dialogos, IConfiguracion configuracion, IServicioPortapapeles portapapeles,
            IServicioCodigosMaestros? codigos = null)
        {
            _servicio = servicio;
            _dialogos = dialogos;
            _configuracion = configuracion;
            _portapapeles = portapapeles;
            _codigos = codigos;
            Columnas = CamposDiario.Todos.Select(c => new ColumnaDiarioItem(c)).ToList();
            ActualizarCommand = new AsyncRelayCommand(ActualizarAsync, Libre);
            CuadrarCommand = new RelayCommand(Cuadrar, Libre);
            BorrarCommand = new AsyncRelayCommand(() => BorrarAsync(LineaActual == null ? new List<LineaDiarioItem>() : new List<LineaDiarioItem> { LineaActual }), Libre);
            PegarCommand = new AsyncRelayCommand(PegarAsync, Libre);
            RepetirCommand = new AsyncRelayCommand(RepetirAsync, Libre);
            FechaParaTodasCommand = new AsyncRelayCommand(FechaParaTodasAsync, Libre);
            ComprobarCommand = new AsyncRelayCommand(async () => { _ = await ComprobarAsync(); }, Libre);
            ContabilizarCommand = new AsyncRelayCommand(ContabilizarAsync, Libre);
        }

        public string Titulo => "Diario contable";
        public string AyudaFechas => AtajosFecha.AYUDA;

        public IAsyncRelayCommand ActualizarCommand { get; }
        public IRelayCommand CuadrarCommand { get; }
        public IAsyncRelayCommand BorrarCommand { get; }
        public IAsyncRelayCommand PegarCommand { get; }
        public IAsyncRelayCommand RepetirCommand { get; }
        public IAsyncRelayCommand FechaParaTodasCommand { get; }
        public IAsyncRelayCommand ComprobarCommand { get; }
        public IAsyncRelayCommand ContabilizarCommand { get; }

        public ObservableCollection<DiarioContableModel> Diarios { get; } = new ObservableCollection<DiarioContableModel>();
        public ObservableCollection<LineaDiarioItem> Lineas { get; } = new ObservableCollection<LineaDiarioItem>();
        public List<ColumnaDiarioItem> Columnas { get; }

        // ---- la empresa

        /// <summary>La empresa en la que se está trabajando: lo que se lee, se busca, se guarda y se contabiliza es de ella.</summary>
        public string Empresa { get; private set; } = Constantes.Empresas.EMPRESA_DEFECTO;

        /// <summary>Para el selector de empresas, que lee la lista de la API.</summary>
        public IConfiguracion Configuracion => _configuracion;

        private string _empresaElegida = Constantes.Empresas.EMPRESA_DEFECTO;
        /// <summary>Lo que marca el selector. <see cref="Empresa"/> no cambia hasta que se ha leído la nueva; si no se cambia, el selector vuelve atrás.</summary>
        public string? EmpresaElegida
        {
            get => _empresaElegida;
            set
            {
                string? nueva = Limpio(value);
                if (nueva == null || nueva == _empresaElegida)
                {
                    return;
                }
                _empresaElegida = nueva;
                OnPropertyChanged(nameof(EmpresaElegida));
                if (!_cambiandoEmpresa) // si no, al terminar el cambio en marcha el selector se pone como quede
                {
                    CambioEmpresa = CambiarEmpresaAsync(nueva);
                }
            }
        }

        private IEnumerable<Empresa>? _empresas;
        /// <summary>La lista que ha leído el selector: de ella sale el nombre de la empresa.</summary>
        public IEnumerable<Empresa>? Empresas
        {
            get => _empresas;
            set
            {
                if (value != null && SetProperty(ref _empresas, value))
                {
                    OnPropertyChanged(nameof(TextoEmpresa));
                }
            }
        }

        /// <summary>«empresa 3 (Nombre)»; sin el nombre si aún no se sabe.</summary>
        public string TextoEmpresa
        {
            get
            {
                string? nombre = Limpio(_empresas?.FirstOrDefault(e => Igual(e.empresa, Empresa))?.nombre);
                return nombre == null ? $"empresa {Empresa}" : $"empresa {Empresa} ({nombre})";
            }
        }

        private string _empresaPorDefecto = Constantes.Empresas.EMPRESA_DEFECTO;
        /// <summary>No es la suya de siempre: la cabecera lo resalta para que no se contabilice en la que no es.</summary>
        public bool EsOtraEmpresa => Empresa != _empresaPorDefecto;

        /// <summary>El último cambio de empresa (para los tests).</summary>
        internal Task CambioEmpresa { get; private set; } = Task.CompletedTask;

        private bool _estaOcupado;
        public bool EstaOcupado
        {
            get => _estaOcupado;
            private set
            {
                if (SetProperty(ref _estaOcupado, value))
                {
                    foreach (IRelayCommand comando in new IRelayCommand[] { ActualizarCommand, CuadrarCommand, BorrarCommand, PegarCommand, RepetirCommand, FechaParaTodasCommand, ComprobarCommand, ContabilizarCommand })
                    {
                        comando.NotifyCanExecuteChanged();
                    }
                }
            }
        }

        private string _mensajeOcupado = string.Empty;
        public string MensajeOcupado { get => _mensajeOcupado; private set => SetProperty(ref _mensajeOcupado, value); }

        private bool Libre() => !EstaOcupado && _numeroCargado != null;

        private DiarioContableModel? _diario;
        public DiarioContableModel? Diario
        {
            get => _diario;
            set
            {
                if (value != null && SetProperty(ref _diario, value))
                {
                    CambioDiario = CambiarDiarioAsync(value);
                }
            }
        }

        /// <summary>El último cambio de diario (para los tests).</summary>
        internal Task CambioDiario { get; private set; } = Task.CompletedTask;

        private LineaDiarioItem? _lineaActual;
        /// <summary>La línea en la que está el usuario. Al salir de una con cambios, se guarda.</summary>
        public LineaDiarioItem? LineaActual
        {
            get => _lineaActual;
            set
            {
                LineaDiarioItem? anterior = _lineaActual;
                if (!SetProperty(ref _lineaActual, value))
                {
                    return;
                }
                if (anterior != null && anterior.Modificada && Lineas.Contains(anterior))
                {
                    _ = GuardarAsync(anterior);
                }
                if (value != null && value.EsBlanco)
                {
                    HeredarEnBlanco();
                }
                AvisarTotales();
            }
        }

        /// <summary>La columna en la que está el usuario (la clave del campo).</summary>
        public string? ColumnaActual { get; set; }

        private string? _resultado;
        /// <summary>Lo que dijo la última comprobación o contabilización.</summary>
        public string? Resultado { get => _resultado; private set => SetProperty(ref _resultado, value); }

        /// <summary>
        /// Qué le pasa a cada línea marcada con ✗. Siempre a la vista: el pie solo lo dice de la línea en la que se está y no se sabía por qué otra
        /// estaba en rojo.
        /// </summary>
        public string? MotivosLineas => ReglasDiario.Motivos(Lineas);

        private string ConMotivos(string? mensaje) => MotivosLineas == null ? mensaje ?? string.Empty : mensaje + Environment.NewLine + MotivosLineas;

        private void Linea_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LineaDiarioItem.Mensaje))
            {
                OnPropertyChanged(nameof(MotivosLineas));
            }
        }

        private bool _resultadoCorrecto;
        public bool ResultadoCorrecto { get => _resultadoCorrecto; private set => SetProperty(ref _resultadoCorrecto, value); }

        // ---- totales

        private IEnumerable<LineaDiarioItem> Escritas => Lineas.Where(l => !l.EsBlanco);
        private IEnumerable<LineaDiarioItem> DelAsiento => Escritas.Where(l => l.Asiento == LineaActual?.Asiento);

        public decimal TotalDebe => Escritas.Sum(l => l.Debe);
        public decimal TotalHaber => Escritas.Sum(l => l.Haber);
        /// <summary>Con el IVA de las líneas que lo llevan y sin las que tienen contrapartida: lo mismo que mira el servidor.</summary>
        public decimal Descuadre => Escritas.Sum(l => l.ImporteEnElAsiento);
        public bool DiarioDescuadrado => Descuadre != 0;
        public decimal AsientoDebe => DelAsiento.Sum(l => l.Debe);
        public decimal AsientoHaber => DelAsiento.Sum(l => l.Haber);
        public decimal AsientoDescuadre => DelAsiento.Sum(l => l.ImporteEnElAsiento);
        public bool AsientoDescuadrado => AsientoDescuadre != 0;
        public string TituloAsiento => LineaActual?.Asiento == null ? "Asiento" : $"Asiento {LineaActual.Asiento}";
        public string NumeroLineas => Escritas.Count() == 1 ? "1 línea" : $"{Escritas.Count()} líneas";

        private void AvisarTotales()
        {
            foreach (string nombre in new[] { nameof(TotalDebe), nameof(TotalHaber), nameof(Descuadre), nameof(DiarioDescuadrado), nameof(AsientoDebe), nameof(AsientoHaber),
                nameof(AsientoDescuadre), nameof(AsientoDescuadrado), nameof(TituloAsiento), nameof(NumeroLineas), nameof(MotivosLineas) })
            {
                OnPropertyChanged(nombre);
            }
        }

        // ---- abrir y cambiar de diario

        public void AlLlegar(ParametrosNavegacion parametros)
        {
            if (!_cargado)
            {
                _cargado = true;
                _ = CargarAsync();
            }
        }

        internal async Task CargarAsync()
        {
            await OcuparAsync("Leyendo los diarios…", async () =>
            {
                _empresaPorDefecto = Limpio(await LeerParametro(Constantes.Empresas.EMPRESA_DEFECTO, Parametros.Claves.EmpresaPorDefecto)) ?? Constantes.Empresas.EMPRESA_DEFECTO;
                PonerEmpresa(_empresaPorDefecto);
                string? porDefecto = Limpio(await LeerParametro(Empresa, Parametros.Claves.DiarioPorDefecto));
                List<DiarioContableModel> diarios = await _servicio.LeerDiarios(Empresa);
                PonerDiarios(diarios);
                DiarioContableModel? suyo = Diarios.FirstOrDefault(d => Igual(d.Numero, porDefecto));
                if (suyo != null)
                {
                    _diario = suyo;
                    OnPropertyChanged(nameof(Diario));
                    await LeerLineasAsync(suyo);
                }
            });
            if (Diarios.Count == 0)
            {
                _cargado = false; // al volver a entrar, se intenta otra vez
            }
        }

        private void PonerDiarios(List<DiarioContableModel> diarios)
        {
            Diarios.Clear();
            foreach (DiarioContableModel diario in diarios)
            {
                Diarios.Add(diario);
            }
        }

        private void PonerEmpresa(string empresa)
        {
            Empresa = _empresaElegida = empresa;
            foreach (string nombre in new[] { nameof(Empresa), nameof(EmpresaElegida), nameof(TextoEmpresa), nameof(EsOtraEmpresa) })
            {
                OnPropertyChanged(nombre);
            }
            _ = LeerCodigosAsync(); // sin esperar: las casillas funcionan igual mientras llegan
        }

        /// <summary>
        /// Cambia de empresa entera o no cambia: hasta que no se han leído los diarios y las líneas de la nueva, se sigue en la de antes. Se queda en
        /// el mismo diario si la nueva también lo tiene y, si no, en el diario por defecto del usuario.
        /// </summary>
        private async Task CambiarEmpresaAsync(string nueva)
        {
            _cambiandoEmpresa = true;
            try
            {
                await Task.Yield(); // fuera del enlace del selector: mientras escribe no admite que se le devuelva a la de antes
                if (nueva == Empresa || EstaOcupado || !await PuedePerderLoPendienteAsync(
                    $"Tiene líneas sin guardar en la {TextoEmpresa} (marcadas con ✗). ¿Quiere cambiar de empresa y perderlas?"))
                {
                    return;
                }
                await OcuparAsync("Cambiando de empresa…", async () =>
                {
                    List<DiarioContableModel> diarios = await _servicio.LeerDiarios(nueva);
                    DiarioContableModel? diario = diarios.FirstOrDefault(d => Igual(d.Numero, _numeroCargado));
                    if (diario == null)
                    {
                        string? porDefecto = Limpio(await LeerParametro(nueva, Parametros.Claves.DiarioPorDefecto));
                        diario = diarios.FirstOrDefault(d => Igual(d.Numero, porDefecto));
                    }
                    List<LineaDiarioModel> lineas = diario == null ? new List<LineaDiarioModel>() : await _servicio.LeerLineas(nueva, diario.Numero);
                    PonerLineas(diario, lineas); // antes que la empresa: ninguna línea de la de antes se puede guardar en la nueva
                    PonerEmpresa(nueva);
                    PonerDiarios(diarios);
                    _diario = diario;
                    OnPropertyChanged(nameof(Diario));
                });
            }
            finally
            {
                _cambiandoEmpresa = false;
                _empresaElegida = Empresa;
                OnPropertyChanged(nameof(EmpresaElegida));
            }
        }

        /// <summary>Los códigos de los campos enlazados, todos en una llamada (y solo la primera vez en cada empresa). Null si no hay de dónde leerlos.</summary>
        private Task<CatalogoCodigosMaestros?> LeerCodigosAsync()
            => _codigos == null ? Task.FromResult<CatalogoCodigosMaestros?>(null) : _codigos.CargarAsync(Empresa, CamposDiario.Enlazados)!;

        private async Task<string?> LeerParametro(string empresa, string clave)
        {
            try
            {
                return await _configuracion.leerParametro(empresa, clave);
            }
            catch
            {
                return null; // sin el parámetro se elige el diario a mano
            }
        }

        private async Task CambiarDiarioAsync(DiarioContableModel nuevo)
        {
            if (_numeroCargado == nuevo.Numero)
            {
                return;
            }
            if (!await PuedePerderLoPendienteAsync())
            {
                VolverAlDiarioCargado();
                return;
            }
            await OcuparAsync("Leyendo el diario…", () => LeerLineasAsync(nuevo));
            if (_numeroCargado != nuevo.Numero)
            {
                VolverAlDiarioCargado();
            }
        }

        private void VolverAlDiarioCargado()
        {
            _diario = Diarios.FirstOrDefault(d => d.Numero == _numeroCargado);
            OnPropertyChanged(nameof(Diario));
        }

        internal async Task ActualizarAsync()
        {
            if (Diario != null && await PuedePerderLoPendienteAsync())
            {
                _codigos?.Vaciar(); // por si se ha dado de alta un centro de coste, una delegación…
                _ = LeerCodigosAsync();
                await OcuparAsync("Leyendo el diario…", () => LeerLineasAsync(Diario));
            }
        }

        /// <summary>Guarda lo pendiente y, si algo no se puede guardar, pregunta si se pierde.</summary>
        private async Task<bool> PuedePerderLoPendienteAsync(string? pregunta = null)
        {
            if (await GuardarTodoAsync())
            {
                return true;
            }
            int cuantas = Escritas.Count(l => l.Modificada);
            return _dialogos.ShowConfirmationAnswer("Líneas sin guardar", pregunta ??
                (cuantas == 1 ? "Hay 1 línea sin guardar" : $"Hay {cuantas} líneas sin guardar") + " (marcadas con ✗). Si continúa se pierde lo escrito en ellas. ¿Desea continuar?", true);
        }

        private async Task LeerLineasAsync(DiarioContableModel diario) => PonerLineas(diario, await _servicio.LeerLineas(Empresa, diario.Numero));

        /// <summary>Sin diario (la empresa no tiene el que se estaba usando), la rejilla se queda vacía hasta que se elija uno.</summary>
        private void PonerLineas(DiarioContableModel? diario, List<LineaDiarioModel> lineas)
        {
            foreach (LineaDiarioItem linea in Lineas)
            {
                linea.Cambiada -= Linea_Cambiada;
                linea.PropertyChanged -= Linea_PropertyChanged;
            }
            _lineaActual = null;
            OnPropertyChanged(nameof(LineaActual));
            Lineas.Clear();
            foreach (LineaDiarioModel modelo in lineas)
            {
                Anadir(new LineaDiarioItem(modelo));
            }
            ReglasDiario.NumerarLasSinAsiento(Lineas);
            _numeroCargado = diario?.Numero;
            Resultado = null;
            if (diario == null)
            {
                AvisarTotales();
                return;
            }
            AsegurarLineaEnBlanco();
            foreach (LineaDiarioItem linea in Escritas)
            {
                MostrarColumnasQueHacenFalta(linea);
            }
            if (diario.Caja)
            {
                Mostrar("CajaLiquidada");
            }
            AvisarTotales();
        }

        // ---- las líneas

        private void Anadir(LineaDiarioItem linea, int? posicion = null)
        {
            linea.Cambiada += Linea_Cambiada;
            linea.PropertyChanged += Linea_PropertyChanged;
            Lineas.Insert(posicion ?? Lineas.Count, linea);
        }

        private void AsegurarLineaEnBlanco()
        {
            if (Lineas.Count == 0 || !Lineas[Lineas.Count - 1].EsBlanco)
            {
                Anadir(new LineaDiarioItem());
            }
            HeredarEnBlanco();
        }

        private void HeredarEnBlanco()
        {
            LineaDiarioItem? blanco = Lineas.LastOrDefault();
            if (blanco != null && blanco.EsBlanco)
            {
                LineaDiarioItem? anterior = Escritas.LastOrDefault();
                ReglasDiario.Heredar(blanco, anterior, ReglasDiario.SiguienteAsiento(Lineas, anterior));
            }
        }

        private void Linea_Cambiada(LineaDiarioItem linea, string propiedad)
        {
            if (!Lineas.Contains(linea))
            {
                return;
            }
            if (!Lineas[Lineas.Count - 1].EsBlanco)
            {
                AsegurarLineaEnBlanco();
            }
            AvisarTotales();
            linea.ErrorGuardado = null; // se vuelve a intentar con lo nuevo
            if (linea.NumeradaAlAbrir is int puesto)
            {
                foreach (LineaDiarioItem suya in Lineas.Where(l => l.NumeradaAlAbrir == puesto).ToList())
                {
                    suya.GuardarNumeroPuesto(); // las de su asiento también: con una sola guardada, al volver a abrir quedaría partido
                }
            }
            if (propiedad == nameof(LineaDiarioItem.TipoCuenta))
            {
                MostrarColumnasQueHacenFalta(linea);
            }
            bool cambiaLaCuenta = propiedad == nameof(LineaDiarioItem.Cuenta) || propiedad == nameof(LineaDiarioItem.Contrapartida)
                || (propiedad == nameof(LineaDiarioItem.Contacto) && linea.TipoCuenta != LineaDiarioItem.CUENTA);
            if (cambiaLaCuenta && !_poniendoCuenta && !_enBloque && (!string.IsNullOrEmpty(linea.Cuenta) || !string.IsNullOrEmpty(linea.Contrapartida)))
            {
                _consultas[linea] = PonerNombresAsync(linea);
            }
            if (!_enBloque && !ReferenceEquals(linea, LineaActual))
            {
                _ = GuardarAsync(linea);
            }
        }

        /// <summary>Pone el nombre de la cuenta y de la contrapartida y, en clientes y proveedores, el contacto principal si no se ha dicho.</summary>
        private async Task PonerNombresAsync(LineaDiarioItem linea)
        {
            string? cuenta = linea.Cuenta, contrapartida = linea.Contrapartida, contacto = linea.Contacto, tipo = linea.TipoCuenta;
            List<CuentaDiarioConsultaModel> consulta = Consulta(new[] { linea });
            try
            {
                List<CuentaDiarioModel> encontradas = await _servicio.LeerCuentas(Empresa, consulta);
                if (linea.Cuenta != cuenta || linea.Contrapartida != contrapartida || linea.Contacto != contacto || linea.TipoCuenta != tipo)
                {
                    return; // ha seguido escribiendo: hay otra consulta en marcha
                }
                _poniendoCuenta = true;
                PonerCuentas(linea, encontradas);
            }
            catch (Exception)
            {
                // Sin nombre: al guardar, el servidor vuelve a comprobar la cuenta y dice lo que pase
            }
            finally
            {
                _poniendoCuenta = false;
            }
        }

        private static List<CuentaDiarioConsultaModel> Consulta(IEnumerable<LineaDiarioItem> lineas)
        {
            var consulta = new List<CuentaDiarioConsultaModel>();
            foreach (LineaDiarioItem linea in lineas)
            {
                if (!string.IsNullOrEmpty(linea.Cuenta))
                {
                    consulta.Add(new CuentaDiarioConsultaModel { TipoCuenta = linea.TipoCuenta, Cuenta = linea.Cuenta, Contacto = linea.TipoCuenta == LineaDiarioItem.CUENTA ? null : linea.Contacto });
                }
                if (!string.IsNullOrEmpty(linea.Contrapartida))
                {
                    consulta.Add(new CuentaDiarioConsultaModel { TipoCuenta = LineaDiarioItem.CUENTA, Cuenta = linea.Contrapartida });
                }
            }
            return consulta.GroupBy(c => (c.TipoCuenta, c.Cuenta, c.Contacto)).Select(g => g.First()).ToList();
        }

        private static CuentaDiarioModel? Buscar(List<CuentaDiarioModel> cuentas, string? tipo, string? numero, string? contacto)
            => cuentas.FirstOrDefault(c => Igual(c.TipoCuenta, tipo) && Igual(c.Cuenta, numero) && (tipo == LineaDiarioItem.CUENTA || contacto == null || Igual(c.Contacto, contacto)));

        private static bool Igual(string? a, string? b) => string.Equals(a?.Trim() ?? string.Empty, b?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        private static string? MensajeCuenta(CuentaDiarioModel? cuenta, string? numero)
            => cuenta == null ? null
                : !cuenta.Existe ? cuenta.Mensaje ?? $"No existe «{numero}»."
                : cuenta.Anulada ? cuenta.Mensaje ?? $"«{numero}» está anulada." : null;

        /// <summary>Lo que ha dicho la API de las cuentas de la línea. Devuelve lo que está mal, o null.</summary>
        private static string? PonerCuentas(LineaDiarioItem linea, List<CuentaDiarioModel> encontradas)
        {
            CuentaDiarioModel? cuenta = string.IsNullOrEmpty(linea.Cuenta) ? null : Buscar(encontradas, linea.TipoCuenta, linea.Cuenta, linea.Contacto);
            CuentaDiarioModel? contrapartida = string.IsNullOrEmpty(linea.Contrapartida) ? null : Buscar(encontradas, LineaDiarioItem.CUENTA, linea.Contrapartida, null);
            if (cuenta != null && cuenta.Existe && linea.TipoCuenta != LineaDiarioItem.CUENTA && string.IsNullOrEmpty(linea.Contacto))
            {
                linea.Contacto = cuenta.Contacto;
            }
            linea.NombreCuenta = Limpio(cuenta?.Nombre);
            linea.NombreContrapartida = Limpio(contrapartida?.Nombre);
            string mensaje = string.Join(" ", new[] { MensajeCuenta(cuenta, linea.Cuenta), MensajeCuenta(contrapartida, linea.Contrapartida) }.Where(m => m != null));
            linea.AvisoCuenta = mensaje.Length == 0 ? null : mensaje;
            return linea.AvisoCuenta;
        }

        // ---- guardar

        /// <summary>
        /// Guarda la línea. Una sola petición a la vez por línea: si mientras se guarda se escribe otra cosa, se vuelve a guardar al acabar.
        /// False si se queda sin guardar (con su motivo en la línea).
        /// </summary>
        internal Task<bool> GuardarAsync(LineaDiarioItem linea)
        {
            if (_guardados.TryGetValue(linea, out Task<bool>? enMarcha) && !enMarcha.IsCompleted)
            {
                return enMarcha;
            }
            Task<bool> guardado = GuardarUnaAsync(linea);
            _guardados[linea] = guardado;
            return guardado;
        }

        private async Task<bool> GuardarUnaAsync(LineaDiarioItem linea)
        {
            // El contacto principal lo pone la consulta de la cuenta: si está en marcha, se espera
            while (_consultas.TryGetValue(linea, out Task? consulta) && !consulta.IsCompleted)
            {
                await consulta;
            }
            while (linea.Modificada && Lineas.Contains(linea))
            {
                if (string.IsNullOrEmpty(linea.Cuenta))
                {
                    linea.ErrorGuardado = FALTA_LA_CUENTA;
                    return false;
                }
                linea.Modificada = false;
                linea.Guardando = true;
                try
                {
                    LineaDiarioModel guardada = await _servicio.Guardar(linea.AModelo(Empresa, _numeroCargado));
                    linea.Guardada(guardada);
                    linea.ErrorGuardado = null;
                }
                catch (Exception ex)
                {
                    linea.Modificada = true;
                    linea.ErrorGuardado = "No se ha guardado: " + ex.Message;
                    return false;
                }
                finally
                {
                    linea.Guardando = false;
                    AvisarTotales(); // el IVA lo calcula el servidor
                }
            }
            return true;
        }

        /// <summary>Guarda lo que quede pendiente, de una en una. False si alguna no se ha podido guardar.</summary>
        internal async Task<bool> GuardarTodoAsync()
        {
            bool bien = true;
            foreach (LineaDiarioItem linea in Escritas.Where(l => l.Modificada || l.Guardando).ToList())
            {
                bien &= await GuardarAsync(linea);
                if (linea.Modificada)
                {
                    bien &= await GuardarAsync(linea);
                }
            }
            return bien;
        }

        /// <summary>El usuario deja la rejilla (otra pestaña, otro botón…): no se espera a que cambie de línea para guardar.</summary>
        public void AlDejarLaRejilla()
        {
            if (!EstaOcupado && LineaActual != null && LineaActual.Modificada && !string.IsNullOrEmpty(LineaActual.Cuenta))
            {
                _ = GuardarAsync(LineaActual);
            }
        }

        /// <summary>Crea varias líneas al final, todas o ninguna: si una falla, borra las que ya había creado.</summary>
        private async Task<bool> CrearLineasAsync(IReadOnlyList<LineaDiarioItem> nuevas)
        {
            var creadas = new List<LineaDiarioItem>();
            for (int i = 0; i < nuevas.Count; i++)
            {
                MensajeOcupado = $"Creando la línea {i + 1} de {nuevas.Count}…";
                try
                {
                    LineaDiarioModel guardada = await _servicio.Guardar(nuevas[i].AModelo(Empresa, _numeroCargado));
                    nuevas[i].Modificada = false;
                    nuevas[i].Guardada(guardada);
                    creadas.Add(nuevas[i]);
                }
                catch (Exception ex)
                {
                    int sinBorrar = 0;
                    MensajeOcupado = "Deshaciendo…";
                    foreach (LineaDiarioItem creada in creadas)
                    {
                        try
                        {
                            await _servicio.Borrar(Empresa, creada.NumeroOrden);
                        }
                        catch (Exception)
                        {
                            sinBorrar++;
                        }
                    }
                    _dialogos.ShowError($"No se ha podido crear la línea {i + 1} de {nuevas.Count}: {ex.Message}{Environment.NewLine}"
                        + (sinBorrar == 0 ? "No se ha creado ninguna." : $"{sinBorrar} de las ya creadas no se han podido borrar: pulse «Actualizar» y bórrelas a mano."));
                    return false;
                }
            }
            foreach (LineaDiarioItem linea in creadas)
            {
                Anadir(linea, Lineas.Count > 0 && Lineas[Lineas.Count - 1].EsBlanco ? Lineas.Count - 1 : Lineas.Count);
                MostrarColumnasQueHacenFalta(linea);
            }
            AsegurarLineaEnBlanco();
            AvisarTotales();
            return true;
        }

        // ---- borrar

        internal async Task BorrarAsync(IReadOnlyCollection<LineaDiarioItem> elegidas)
        {
            List<LineaDiarioItem> lineas = elegidas.Where(l => !l.EsBlanco && Lineas.Contains(l)).ToList();
            if (EstaOcupado || lineas.Count == 0 || !_dialogos.ShowConfirmationAnswer("Borrar líneas", lineas.Count == 1
                ? $"¿Desea borrar la línea de la cuenta {lineas[0].Cuenta} del asiento {lineas[0].Asiento}?"
                : $"¿Desea borrar las {lineas.Count} líneas elegidas?", true))
            {
                return;
            }
            await OcuparAsync("Borrando…", async () =>
            {
                foreach (LineaDiarioItem linea in lineas)
                {
                    if (_guardados.TryGetValue(linea, out Task<bool>? guardando))
                    {
                        _ = await guardando;
                    }
                    if (linea.NumeroOrden != 0)
                    {
                        await _servicio.Borrar(Empresa, linea.NumeroOrden);
                    }
                    Quitar(linea);
                }
            });
            AsegurarLineaEnBlanco();
            AvisarTotales();
        }

        private void Quitar(LineaDiarioItem linea)
        {
            linea.Cambiada -= Linea_Cambiada;
            linea.PropertyChanged -= Linea_PropertyChanged;
            _ = Lineas.Remove(linea);
            _ = _guardados.Remove(linea);
            _ = _consultas.Remove(linea);
            if (ReferenceEquals(LineaActual, linea))
            {
                _lineaActual = null;
                OnPropertyChanged(nameof(LineaActual));
            }
        }

        // ---- F9, fecha para todas, repetir

        private void Cuadrar()
        {
            if (LineaActual == null)
            {
                return;
            }
            string? motivo = ReglasDiario.Cuadrar(Lineas, LineaActual);
            if (motivo != null)
            {
                _dialogos.ShowNotification("Cuadrar el asiento", motivo);
            }
        }

        internal async Task FechaParaTodasAsync()
        {
            if (!Escritas.Any())
            {
                return;
            }
            string? texto = _dialogos.GetText("Fecha para todas las líneas", $"Escriba la fecha para las {Escritas.Count()} líneas del diario.{Environment.NewLine}{AtajosFecha.AYUDA}",
                AtajosFecha.Texto(LineaActual?.Fecha ?? LineaDiarioItem.Hoy()));
            if (texto == null)
            {
                return;
            }
            if (!AtajosFecha.TryInterpretar(texto, LineaDiarioItem.Hoy(), out DateTime? fecha) || fecha == null)
            {
                _dialogos.ShowError($"No se entiende la fecha «{texto}».");
                return;
            }
            await OcuparAsync("Cambiando la fecha…", async () =>
            {
                EnBloque(() =>
                {
                    foreach (LineaDiarioItem linea in Escritas.ToList())
                    {
                        linea.Fecha = fecha;
                    }
                });
                HeredarEnBlanco();
                if (!await GuardarTodoAsync())
                {
                    _dialogos.ShowError(ConMotivos("No se ha podido guardar la fecha en todas las líneas:"));
                }
            });
        }

        internal async Task RepetirAsync()
        {
            LineaDiarioItem? actual = LineaActual;
            if (actual == null || actual.EsBlanco)
            {
                _dialogos.ShowNotification("Repetir asiento", "Sitúese en una línea del asiento que quiere repetir.");
                return;
            }
            if (!await GuardarTodoAsync())
            {
                _dialogos.ShowError(ConMotivos("Hay líneas sin guardar (marcadas con ✗). Corríjalas antes de repetir el asiento."));
                return;
            }
            List<LineaDiarioItem> asiento = Escritas.Where(l => l.Asiento == actual.Asiento).ToList();
            ResultadoDialogo respuesta = await _dialogos.ShowDialogAsync(RepetirAsientoDialogViewModel.NOMBRE, new ParametrosDialogo
            {
                { RepetirAsientoDialogViewModel.PARAMETRO_ASIENTO, actual.Asiento },
                { RepetirAsientoDialogViewModel.PARAMETRO_FECHA, asiento.Select(l => l.Fecha).FirstOrDefault(f => f != null) }
            });
            PeticionRepetirAsiento? peticion = respuesta?.Result == ResultadoBoton.OK
                ? respuesta.Parameters.GetValue<PeticionRepetirAsiento>(RepetirAsientoDialogViewModel.PARAMETRO_PETICION) : null;
            if (peticion != null && ReglasDiario.MotivoNoRepetir(peticion) == null)
            {
                await OcuparAsync("Repitiendo el asiento…", async () => { _ = await CrearLineasAsync(ReglasDiario.Repetir(asiento, peticion, ReglasDiario.UltimoAsiento(Lineas) + 1)); });
            }
        }

        private void EnBloque(Action cambios)
        {
            _enBloque = true;
            try
            {
                cambios();
            }
            finally
            {
                _enBloque = false;
            }
        }

        // ---- copiar y pegar

        /// <summary>Filas enteras, con cabeceras: sirven de plantilla en Excel y se pueden volver a pegar aquí.</summary>
        public bool CopiarLineas(IReadOnlyCollection<LineaDiarioItem> elegidas, IEnumerable<string> claves)
        {
            List<LineaDiarioItem> lineas = Lineas.Where(l => !l.EsBlanco && elegidas.Contains(l)).ToList();
            return lineas.Count > 0 && _portapapeles.Copiar(CamposDiario.TextoParaCopiar(lineas, claves));
        }

        /// <summary>El dato de una celda (o varias, sin cabeceras).</summary>
        public bool CopiarTexto(string texto) => _portapapeles.Copiar(texto);

        public bool HayFilasEnElPortapapeles() => PegadoDiario.SonFilas(_portapapeles.Leer());

        /// <summary>Borra el dato de la celda (Supr).</summary>
        public void VaciarCelda()
        {
            CampoDiario? campo = CamposDiario.PorClave(ColumnaActual);
            if (!EstaOcupado && campo != null && campo.Clave != "TipoCuenta" && LineaActual != null && !LineaActual.EsBlanco)
            {
                string? motivo = campo.Escribir(LineaActual, string.Empty);
                LineaActual.MensajeEdicion = motivo; // el asiento no se puede quedar vacío
            }
        }

        internal async Task PegarAsync()
        {
            string? texto = _portapapeles.Leer();
            if (string.IsNullOrWhiteSpace(texto))
            {
                return;
            }
            if (!PegadoDiario.SonFilas(texto))
            {
                CampoDiario? campo = CamposDiario.PorClave(ColumnaActual);
                LineaDiarioItem? linea = LineaActual;
                if (campo != null && linea != null)
                {
                    string habia = campo.Leer(linea);
                    linea.MensajeEdicion = campo.Escribir(linea, texto!.Trim());
                    if (CamposDiario.Enlazados.Contains(campo.Clave) && linea.MensajeEdicion == null && !Igual(habia, campo.Leer(linea)))
                    {
                        linea.AplicarCodigoMaestro(CamposDiario.Resolver(await LeerCodigosAsync(), linea, campo.Clave)); // como si se hubiera escrito
                    }
                }
                return;
            }
            if (!await GuardarTodoAsync())
            {
                _dialogos.ShowError(ConMotivos("Hay líneas sin guardar (marcadas con ✗). Corríjalas antes de pegar."));
                return;
            }
            CatalogoCodigosMaestros? codigos = await LeerCodigosAsync();
            ResultadoPegadoDiario pegado = PegadoDiario.Interpretar(texto, Lineas, ClavesDesdeLaCelda(), codigos);
            if (pegado.Filas.Count == 0)
            {
                _dialogos.ShowNotification("Pegar líneas", "No hay ninguna línea que pegar: solo están las cabeceras.");
                return;
            }
            bool comprobado = false;
            await OcuparAsync("Comprobando las cuentas…", async () =>
            {
                List<LineaDiarioItem> lineas = pegado.Filas.Select(f => f.Linea).ToList();
                List<CuentaDiarioConsultaModel> consulta = Consulta(lineas);
                List<CuentaDiarioModel> cuentas = consulta.Count == 0 ? new List<CuentaDiarioModel>() : await _servicio.LeerCuentas(Empresa, consulta);
                foreach (FilaPegadaDiario fila in pegado.Filas)
                {
                    string? error = PonerCuentas(fila.Linea, cuentas);
                    if (error != null)
                    {
                        fila.Errores.Add(error);
                    }
                }
                comprobado = true;
            });
            if (!comprobado)
            {
                return;
            }
            ResultadoDialogo respuesta = await _dialogos.ShowDialogAsync(PegarLineasDiarioDialogViewModel.NOMBRE,
                new ParametrosDialogo { { PegarLineasDiarioDialogViewModel.PARAMETRO_PEGADO, pegado } });
            if (respuesta?.Result == ResultadoBoton.OK && pegado.SePuedePegar)
            {
                await OcuparAsync("Pegando…", async () => { _ = await CrearLineasAsync(pegado.Filas.Select(f => f.Linea).ToList()); });
            }
        }

        private IEnumerable<string> ClavesDesdeLaCelda()
        {
            List<string> visibles = Columnas.Where(c => c.Visible).Select(c => c.Clave).ToList();
            int desde = ColumnaActual == null ? 0 : visibles.IndexOf(ColumnaActual);
            return visibles.Skip(Math.Max(desde, 0));
        }

        // ---- comprobar y contabilizar

        internal async Task<bool> ComprobarAsync()
        {
            foreach (LineaDiarioItem linea in Lineas.Where(l => l.NumeradaAlAbrir != null).ToList())
            {
                linea.GuardarNumeroPuesto(); // el servidor comprueba lo guardado
            }
            if (!await GuardarTodoAsync())
            {
                PonerResultado("Hay líneas sin guardar (marcadas con ✗). Corríjalas o bórrelas para poder contabilizar.", false);
                return false;
            }
            if (!Escritas.Any())
            {
                PonerResultado("El diario no tiene líneas.", false);
                return false;
            }
            if (Escritas.Any(l => l.MensajeEdicion != null))
            {
                PonerResultado("Hay datos que no se han entendido (marcados con ✗). Vuelva a escribirlos para poder contabilizar.", false);
                return false;
            }
            ResultadoContabilizarDiarioModel? resultado = null;
            await OcuparAsync("Comprobando el diario…", async () => resultado = await _servicio.Contabilizar(Peticion(true)));
            if (resultado == null)
            {
                return false;
            }
            Pintar(resultado);
            PonerResultado(resultado.Mensaje ?? (resultado.Correcto ? "El diario se puede contabilizar." : "El diario no se puede contabilizar."), resultado.Correcto);
            return resultado.Correcto;
        }

        internal async Task ContabilizarAsync()
        {
            if (!await ComprobarAsync())
            {
                _dialogos.ShowError(ConMotivos(Resultado ?? "No se ha podido comprobar el diario: no se ha contabilizado nada."));
                return;
            }
            string avisos = Escritas.Any(l => l.Avisos != null) ? Environment.NewLine + "Hay avisos en las líneas marcadas con «!»." : string.Empty;
            if (!_dialogos.ShowConfirmationAnswer("Contabilizar", $"¿Desea contabilizar el diario {Diario?.Texto} en la {TextoEmpresa}?{Environment.NewLine}{Resultado}{avisos}", true))
            {
                return;
            }
            ResultadoContabilizarDiarioModel? resultado = null;
            // Lo que se manda es lo que hay en pantalla: si alguien ha cambiado el diario mientras tanto, el servidor no contabiliza
            await OcuparAsync("Contabilizando…", async () =>
            {
                try
                {
                    resultado = await _servicio.Contabilizar(Peticion(false));
                }
                catch (Exception ex) when (!(ex is ErrorApiCajasException) && Diario != null)
                {
                    // Sin respuesta no se sabe si llegó a contabilizar: se vuelve a leer para que la pantalla diga la verdad
                    await LeerLineasAsync(Diario);
                    throw new ErrorApiCajasException("El servidor no ha contestado y no se sabe si el diario se ha contabilizado. Se ha vuelto a leer: compruebe si las líneas siguen ahí antes de repetirlo."
                        + Environment.NewLine + ex.Message);
                }
            });
            if (resultado == null)
            {
                return;
            }
            if (!resultado.Contabilizado)
            {
                Pintar(resultado);
                PonerResultado(resultado.Mensaje ?? "No se ha contabilizado.", false);
                _dialogos.ShowError(Resultado + (resultado.Codigo == ResultadoContabilizarDiarioModel.DIARIO_CAMBIADO ? Environment.NewLine + "Pulse «Actualizar» para ver cómo está ahora." : string.Empty));
                return;
            }
            if (Diario != null)
            {
                await OcuparAsync("Leyendo el diario…", () => LeerLineasAsync(Diario));
            }
            string mensaje = resultado.Mensaje ?? $"Contabilizado. Último asiento: {resultado.UltimoAsiento}.";
            PonerResultado(mensaje, true);
            _dialogos.ShowNotification("Contabilizar", mensaje);
        }

        private PeticionContabilizarDiarioModel Peticion(bool ensayo) => new PeticionContabilizarDiarioModel
        {
            Empresa = Empresa,
            Diario = _numeroCargado,
            Ensayo = ensayo,
            Lineas = Escritas.Select(l => new LineaEnPantallaModel { NumeroOrden = l.NumeroOrden, Version = l.Version }).ToList()
        };

        private void PonerResultado(string mensaje, bool correcto)
        {
            ResultadoCorrecto = correcto;
            Resultado = mensaje;
        }

        /// <summary>Cada error y cada aviso, en su línea; los de un asiento entero, en todas las suyas.</summary>
        private void Pintar(ResultadoContabilizarDiarioModel resultado)
        {
            static string? Textos(List<AvisoLineaDiarioModel> avisos, LineaDiarioItem linea)
            {
                string texto = string.Join(Environment.NewLine, avisos
                    .Where(a => a.NumeroOrden != 0 ? a.NumeroOrden == linea.NumeroOrden : a.Asiento != null && a.Asiento == linea.Asiento)
                    .Select(a => a.Mensaje).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct());
                return texto.Length == 0 ? null : texto;
            }
            foreach (LineaDiarioItem linea in Escritas)
            {
                linea.Errores = Textos(resultado.Errores, linea);
                linea.Avisos = Textos(resultado.Avisos, linea);
            }
        }

        // ---- columnas

        /// <summary>Con clientes y proveedores salen el tipo de apunte, la forma de pago y el vencimiento, que ahí sí importan.</summary>
        private void MostrarColumnasQueHacenFalta(LineaDiarioItem linea)
        {
            if (linea.TipoCuenta != LineaDiarioItem.CUENTA)
            {
                Mostrar("TipoApunte");
                Mostrar("FormaPago");
                Mostrar("FechaVencimiento");
            }
        }

        private void Mostrar(string clave)
        {
            ColumnaDiarioItem? columna = Columnas.FirstOrDefault(c => c.Clave == clave);
            if (columna != null)
            {
                columna.Visible = true;
            }
        }

        // ---- utilidades

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto!.Trim();

        private async Task OcuparAsync(string mensaje, Func<Task> trabajo)
        {
            MensajeOcupado = mensaje;
            EstaOcupado = true;
            try
            {
                await trabajo();
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
            }
            finally
            {
                EstaOcupado = false;
            }
        }
    }
}

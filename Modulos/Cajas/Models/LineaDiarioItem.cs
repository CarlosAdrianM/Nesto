using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Nesto.Modulos.Cajas.Models
{
    /// <summary>
    /// Nesto#669: una línea del diario en la rejilla. Las propiedades «…Texto» son lo que se escribe (importes con cuentas, fechas con
    /// atajos); si no se entiende, se queda lo que había y se dice en <see cref="MensajeEdicion"/>.
    /// </summary>
    public class LineaDiarioItem : ObservableObject
    {
        public const string CUENTA = "1";
        public const string CLIENTE = "2";
        public const string PROVEEDOR = "3";
        private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

        internal static Func<DateTime> Hoy { get; set; } = () => DateTime.Today;

        private bool _sinAvisar;

        public LineaDiarioItem()
        {
            _codigos = new CodigosMaestrosDeLinea(campo => CamposDiario.PorClave(campo)?.Leer(this), (campo, codigo) => CamposDiario.PorClave(campo)?.PonerCodigo(this, codigo));
        }

        public LineaDiarioItem(LineaDiarioModel modelo) : this()
        {
            Cargar(modelo);
        }

        /// <summary>El usuario (o el programa por él) ha cambiado algo que hay que guardar. Con el nombre de la propiedad.</summary>
        public event Action<LineaDiarioItem, string>? Cambiada;

        public int NumeroOrden { get; private set; }
        public string? Version { get; private set; }

        /// <summary>La última de la rejilla, preparada para escribir: hasta que no se toca, no cuenta ni se guarda.</summary>
        public bool EsBlanco => NumeroOrden == 0 && !Tocada;

        private bool _tocada;
        public bool Tocada { get => _tocada; private set { if (SetProperty(ref _tocada, value)) { OnPropertyChanged(nameof(EsBlanco)); } } }

        private bool _modificada;
        /// <summary>Tiene cambios sin guardar.</summary>
        public bool Modificada { get => _modificada; set { if (SetProperty(ref _modificada, value)) { AvisarEstado(); } } }

        /// <summary>
        /// El asiento que se le ha puesto al abrir porque venía a 0 o vacío. Aún no está guardado, pero no es un cambio del usuario: se guarda
        /// cuando se edite (ella u otra de su asiento) o al comprobar el diario. Null si no es el caso.
        /// </summary>
        public int? NumeradaAlAbrir { get; private set; }

        internal void NumerarAlAbrir(int asiento)
        {
            SinAvisar(() => Asiento = asiento);
            NumeradaAlAbrir = asiento;
            AvisarEstado();
        }

        /// <summary>Lo que se le puso al abrir ya es un cambio que hay que guardar.</summary>
        internal void GuardarNumeroPuesto()
        {
            NumeradaAlAbrir = null;
            Modificada = true;
        }

        private bool _guardando;
        public bool Guardando { get => _guardando; set { if (SetProperty(ref _guardando, value)) { AvisarEstado(); } } }

        // ---- lo que le pasa a la línea

        private string? _errorGuardado;
        public string? ErrorGuardado { get => _errorGuardado; set { if (SetProperty(ref _errorGuardado, value)) { AvisarEstado(); } } }

        private string? _avisoCuenta;
        /// <summary>La cuenta no existe, está anulada…</summary>
        public string? AvisoCuenta { get => _avisoCuenta; set { if (SetProperty(ref _avisoCuenta, value)) { AvisarEstado(); } } }

        private string? _mensajeEdicion;
        public string? MensajeEdicion { get => _mensajeEdicion; set { if (SetProperty(ref _mensajeEdicion, value)) { AvisarEstado(); } } }

        private string? _errores;
        /// <summary>Lo que impide contabilizarla, de la última comprobación.</summary>
        public string? Errores { get => _errores; set { if (SetProperty(ref _errores, value)) { AvisarEstado(); } } }

        private string? _avisos;
        public string? Avisos { get => _avisos; set { if (SetProperty(ref _avisos, value)) { AvisarEstado(); } } }

        // ---- los campos enlazados (centro de coste, delegación, forma de venta…)

        private readonly CodigosMaestrosDeLinea _codigos;
        private RelayCommand<ResultadoCodigoMaestro>? _codigoMaestroCommand;
        /// <summary>Lo llama la casilla (CampoMaestro) al escribir un código: lo deja como en la tabla y rellena los que trae.</summary>
        public IRelayCommand CodigoMaestroCommand => _codigoMaestroCommand ??= new RelayCommand<ResultadoCodigoMaestro>(r => AplicarCodigoMaestro(r));

        /// <param name="rellenar">Qué campos se pueden rellenar; sin él, todos los que traiga el código.</param>
        internal void AplicarCodigoMaestro(ResultadoCodigoMaestro? resultado, Func<string, bool>? rellenar = null)
        {
            _codigos.Aplicar(resultado, rellenar);
            AvisarEstado();
        }

        /// <summary>Los códigos que no existen. Como con la cuenta, se marca pero no impide escribir ni guardar.</summary>
        public string? AvisoCodigos => _codigos.NoExisten;

        public bool TieneErrores => ErrorGuardado != null || AvisoCuenta != null || AvisoCodigos != null || MensajeEdicion != null || Errores != null;
        public bool TieneAvisos => !TieneErrores && (Avisos != null || _codigos.Anulados != null);

        /// <summary>Todo lo que le pasa, para el ToolTip y el pie de la ventana. Null si nada.</summary>
        public string? Mensaje => Juntar(MensajeEdicion, ErrorGuardado, AvisoCuenta, AvisoCodigos, _codigos.Anulados, Errores, Avisos);

        /// <summary>Solo lo que la marca con ✗, sin los avisos.</summary>
        public string? MensajeErrores => Juntar(MensajeEdicion, ErrorGuardado, AvisoCuenta, AvisoCodigos, Errores);

        private static string? Juntar(params string?[] partes)
        {
            string texto = string.Join(Environment.NewLine, partes.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct());
            return texto.Length == 0 ? null : texto;
        }

        /// <summary>La primera columna: «✗» con error, «!» con aviso, «…» guardando, «●» sin guardar.</summary>
        public string Estado => EsBlanco ? "*" : TieneErrores ? "✗" : Guardando ? "…" : Modificada || NumeradaAlAbrir != null ? "●" : TieneAvisos ? "!" : string.Empty;

        private void AvisarEstado()
        {
            OnPropertyChanged(nameof(TieneErrores));
            OnPropertyChanged(nameof(TieneAvisos));
            OnPropertyChanged(nameof(Mensaje));
            OnPropertyChanged(nameof(Estado));
        }

        // ---- los datos

        private string _tipoCuenta = CUENTA;
        /// <summary>1 cuenta contable, 2 cliente, 3 proveedor. Al cambiarlo, la cuenta que hubiera ya no vale.</summary>
        public string TipoCuenta
        {
            get => _tipoCuenta;
            set
            {
                if (value == _tipoCuenta)
                {
                    return;
                }
                Poner(ref _tipoCuenta, value);
                OnPropertyChanged(nameof(TipoCuentaTexto));
                OnPropertyChanged(nameof(TipoCuentaNumero));
                Cuenta = null;
            }
        }

        /// <summary>Para el buscador de la columna de la cuenta (AutocompleteBehavior.TipoLineaActual).</summary>
        public byte? TipoCuentaNumero => byte.TryParse(TipoCuenta, out byte tipo) ? tipo : (byte?)null;

        public string TipoCuentaTexto
        {
            get => TipoCuenta switch { CUENTA => "1 Cuenta", CLIENTE => "2 Cliente", PROVEEDOR => "3 Proveedor", _ => TipoCuenta };
            set
            {
                string? tipo = LeerTipoCuenta(value);
                Entendido(tipo != null, "El tipo de cuenta es 1 (cuenta contable), 2 (cliente) o 3 (proveedor).", nameof(TipoCuentaTexto));
                if (tipo != null)
                {
                    TipoCuenta = tipo;
                }
            }
        }

        internal static string? LeerTipoCuenta(string? texto)
        {
            string t = (texto ?? string.Empty).Trim().ToLowerInvariant();
            return t.Length == 0 || t[0] == '1' || t.StartsWith("cu", StringComparison.Ordinal) ? CUENTA
                : t[0] == '2' || t.StartsWith("cl", StringComparison.Ordinal) ? CLIENTE
                : t[0] == '3' || t.StartsWith("pr", StringComparison.Ordinal) ? PROVEEDOR : null;
        }

        private string? _cuenta;
        /// <summary>En las cuentas contables, «572.13» es 57200013.</summary>
        public string? Cuenta
        {
            get => _cuenta;
            set
            {
                string? nueva = TipoCuenta == CUENTA ? Expandir(value) : Limpio(value);
                if (nueva == _cuenta)
                {
                    return;
                }
                NombreCuenta = null;
                AvisoCuenta = null;
                if (!_sinAvisar && _contacto != null)
                {
                    _contacto = null; // el contacto era de la otra ficha; va con el aviso de la cuenta, no con uno suyo
                    OnPropertyChanged(nameof(Contacto));
                }
                _ = Poner(ref _cuenta, nueva);
            }
        }

        private string? _contrapartida;
        public string? Contrapartida
        {
            get => _contrapartida;
            set
            {
                if (Poner(ref _contrapartida, Expandir(value)))
                {
                    NombreContrapartida = null;
                }
            }
        }

        internal static string? Expandir(string? cuenta)
        {
            string? limpia = Limpio(cuenta);
            return limpia != null && limpia.Contains('.') && CuentaContableHelper.TryExpandirCuenta(limpia, out string expandida) ? expandida : limpia;
        }

        private string? _nombreCuenta;
        public string? NombreCuenta { get => _nombreCuenta; set => SetProperty(ref _nombreCuenta, value); }

        private string? _nombreContrapartida;
        public string? NombreContrapartida { get => _nombreContrapartida; set => SetProperty(ref _nombreContrapartida, value); }

        private decimal _debe;
        public decimal Debe
        {
            get => _debe;
            set
            {
                if (Poner(ref _debe, value))
                {
                    OnPropertyChanged(nameof(DebeTexto));
                    ImporteIva = 0; // el IVA lo vuelve a calcular el servidor al guardar
                    if (value != 0 && !_sinAvisar)
                    {
                        Haber = 0;
                    }
                }
            }
        }

        private decimal _haber;
        public decimal Haber
        {
            get => _haber;
            set
            {
                if (Poner(ref _haber, value))
                {
                    OnPropertyChanged(nameof(HaberTexto));
                    ImporteIva = 0;
                    if (value != 0 && !_sinAvisar)
                    {
                        Debe = 0;
                    }
                }
            }
        }

        public string DebeTexto { get => Importe(Debe); set { if (LeerImporte(value, out decimal importe, nameof(DebeTexto))) { Debe = importe; } } }
        public string HaberTexto { get => Importe(Haber); set { if (LeerImporte(value, out decimal importe, nameof(HaberTexto))) { Haber = importe; } } }

        private static string Importe(decimal importe) => importe == 0 ? string.Empty : importe.ToString("N2", Espanol);

        private bool LeerImporte(string? texto, out decimal importe, string propiedad)
            => Entendido(OperacionesImporte.TryCalcular(texto, out importe), $"No se entiende el importe «{texto}».", propiedad);

        /// <summary>Lo calcula el servidor al guardar (líneas de cuenta contable con sus dos tipos de IVA).</summary>
        public decimal ImporteIva { get; private set; }

        /// <summary>Lo que suma en su asiento: Debe − Haber + IVA. Con contrapartida, nada (la línea ya cuadra sola).</summary>
        public decimal ImporteEnElAsiento => string.IsNullOrEmpty(Contrapartida) ? Debe - Haber + ImporteIva : 0;

        private DateTime? _fecha;
        public DateTime? Fecha { get => _fecha; set { if (Poner(ref _fecha, value?.Date)) { OnPropertyChanged(nameof(FechaTexto)); } } }
        public string FechaTexto { get => AtajosFecha.Texto(Fecha); set { if (LeerFecha(value, out DateTime? f, nameof(FechaTexto))) { Fecha = f; } } }

        private DateTime? _fechaVencimiento;
        public DateTime? FechaVencimiento { get => _fechaVencimiento; set { if (Poner(ref _fechaVencimiento, value?.Date)) { OnPropertyChanged(nameof(FechaVencimientoTexto)); } } }
        public string FechaVencimientoTexto { get => AtajosFecha.Texto(FechaVencimiento); set { if (LeerFecha(value, out DateTime? f, nameof(FechaVencimientoTexto))) { FechaVencimiento = f; } } }

        private DateTime? _fechaProveedor;
        public DateTime? FechaProveedor { get => _fechaProveedor; set { if (Poner(ref _fechaProveedor, value?.Date)) { OnPropertyChanged(nameof(FechaProveedorTexto)); } } }
        public string FechaProveedorTexto { get => AtajosFecha.Texto(FechaProveedor); set { if (LeerFecha(value, out DateTime? f, nameof(FechaProveedorTexto))) { FechaProveedor = f; } } }

        private bool LeerFecha(string? texto, out DateTime? fecha, string propiedad)
            => Entendido(AtajosFecha.TryInterpretar(texto, Hoy(), out fecha), $"No se entiende la fecha «{texto}».", propiedad);

        private int? _asiento;
        public int? Asiento { get => _asiento; set { if (Poner(ref _asiento, value)) { OnPropertyChanged(nameof(AsientoTexto)); } } }
        public string AsientoTexto { get => _asiento?.ToString(CultureInfo.InvariantCulture) ?? string.Empty; set { if (LeerAsiento(value, out int? n)) { Asiento = n; } } }

        /// <summary>Vacío tampoco vale: sin asiento no se puede contabilizar.</summary>
        private bool LeerAsiento(string? texto, out int? numero)
        {
            numero = null;
            return string.IsNullOrWhiteSpace(texto)
                ? Entendido(false, "El asiento no puede quedar vacío: escriba un número mayor que cero.", nameof(AsientoTexto))
                : LeerEntero(texto, out numero, nameof(AsientoTexto), "el asiento");
        }

        private int? _liquidado;
        public int? Liquidado { get => _liquidado; set { if (Poner(ref _liquidado, value)) { OnPropertyChanged(nameof(LiquidadoTexto)); } } }
        public string LiquidadoTexto { get => _liquidado?.ToString(CultureInfo.InvariantCulture) ?? string.Empty; set { if (LeerEntero(value, out int? n, nameof(LiquidadoTexto), "el movimiento que liquida")) { Liquidado = n; } } }

        private bool LeerEntero(string? texto, out int? numero, string propiedad, string que)
        {
            numero = null;
            string t = (texto ?? string.Empty).Trim();
            bool bien = t.Length == 0;
            if (!bien && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0)
            {
                numero = n;
                bien = true;
            }
            return Entendido(bien, $"No se entiende {que} «{texto}»: tiene que ser un número mayor que cero.", propiedad);
        }

        private bool _cajaLiquidada;
        public bool CajaLiquidada { get => _cajaLiquidada; set => Poner(ref _cajaLiquidada, value); }

        private bool _asientoAutomatico;
        public bool AsientoAutomatico { get => _asientoAutomatico; set => Poner(ref _asientoAutomatico, value); }

        private string? _tipoApunte;
        public string? TipoApunte { get => _tipoApunte; set => Poner(ref _tipoApunte, Limpio(value)); }

        private string? _contacto;
        public string? Contacto { get => _contacto; set => Poner(ref _contacto, Limpio(value)); }

        private string? _concepto;
        public string? Concepto { get => _concepto; set => Poner(ref _concepto, Limpio(value)); }

        private string? _documento;
        public string? Documento { get => _documento; set => Poner(ref _documento, Limpio(value)); }

        private string? _efecto;
        public string? Efecto { get => _efecto; set => Poner(ref _efecto, Limpio(value)); }

        private string? _delegacion;
        public string? Delegacion { get => _delegacion; set => Poner(ref _delegacion, Limpio(value)); }

        private string? _formaVenta;
        public string? FormaVenta { get => _formaVenta; set => Poner(ref _formaVenta, Limpio(value)); }

        private string? _departamento;
        public string? Departamento { get => _departamento; set => Poner(ref _departamento, Limpio(value)); }

        private string? _centroCoste;
        public string? CentroCoste { get => _centroCoste; set => Poner(ref _centroCoste, Limpio(value)); }

        private string? _ivaClienteProveedor;
        public string? IvaClienteProveedor { get => _ivaClienteProveedor; set => Poner(ref _ivaClienteProveedor, Limpio(value)); }

        private string? _ivaProducto;
        public string? IvaProducto { get => _ivaProducto; set => Poner(ref _ivaProducto, Limpio(value)); }

        private string? _formaPago;
        public string? FormaPago { get => _formaPago; set => Poner(ref _formaPago, Limpio(value)); }

        private string? _vendedor;
        public string? Vendedor { get => _vendedor; set => Poner(ref _vendedor, Limpio(value)); }

        private string? _ccc;
        public string? Ccc { get => _ccc; set => Poner(ref _ccc, Limpio(value)); }

        private string? _ruta;
        public string? Ruta { get => _ruta; set => Poner(ref _ruta, Limpio(value)); }

        private string? _documentoProveedor;
        public string? DocumentoProveedor { get => _documentoProveedor; set => Poner(ref _documentoProveedor, Limpio(value)); }

        private string? _origen;
        public string? Origen { get => _origen; set => Poner(ref _origen, Limpio(value)); }

        private string? _tipoRuta;
        public string? TipoRuta { get => _tipoRuta; set => Poner(ref _tipoRuta, Limpio(value)); }

        private string? _remesa;
        public string? Remesa { get => _remesa; set => Poner(ref _remesa, Limpio(value)); }

        // ---- utilidades

        private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        private bool Entendido(bool bien, string mensaje, string propiedad)
        {
            MensajeEdicion = bien ? null : mensaje;
            if (!bien)
            {
                OnPropertyChanged(propiedad); // la casilla vuelve a enseñar lo que había
            }
            return bien;
        }

        private bool Poner<T>(ref T campo, T valor, [CallerMemberName] string? propiedad = null)
        {
            if (!SetProperty(ref campo, valor, propiedad))
            {
                return false;
            }
            if (_codigos.Olvidar(propiedad!))
            {
                AvisarEstado();
            }
            if (!_sinAvisar)
            {
                Tocada = true;
                Modificada = true;
                Errores = null; // lo de la última comprobación ya no vale para esta línea
                Avisos = null;
                Cambiada?.Invoke(this, propiedad!);
            }
            return true;
        }

        /// <summary>Deja de ser la línea en blanco aunque no haya cambiado ningún dato (las pegadas y las repetidas).</summary>
        internal void Tocar()
        {
            Tocada = true;
            Modificada = true;
        }

        /// <summary>Cambia varios datos sin que cuente como que el usuario ha escrito (cargar, heredar).</summary>
        internal void SinAvisar(Action cambios)
        {
            _sinAvisar = true;
            try
            {
                cambios();
            }
            finally
            {
                _sinAvisar = false;
            }
        }

        public void Cargar(LineaDiarioModel m) => SinAvisar(() =>
        {
            NumeroOrden = m.NumeroOrden;
            Version = m.Version;
            TipoCuenta = m.TipoCuenta ?? CUENTA;
            TipoApunte = m.TipoApunte;
            Cuenta = m.Cuenta;
            Contacto = m.Contacto;
            Concepto = m.Concepto;
            Documento = m.Documento;
            Efecto = m.Efecto;
            Contrapartida = m.Contrapartida;
            Delegacion = m.Delegacion;
            FormaVenta = m.FormaVenta;
            Departamento = m.Departamento;
            CentroCoste = m.CentroCoste;
            IvaClienteProveedor = m.IvaClienteProveedor;
            IvaProducto = m.IvaProducto;
            FormaPago = m.FormaPago;
            Vendedor = m.Vendedor;
            Ccc = m.Ccc;
            Ruta = m.Ruta;
            DocumentoProveedor = m.DocumentoProveedor;
            Origen = m.Origen;
            TipoRuta = m.TipoRuta;
            Remesa = m.Remesa;
            Debe = m.Debe;
            Haber = m.Haber;
            Fecha = m.Fecha;
            Asiento = m.Asiento;
            FechaVencimiento = m.FechaVencimiento;
            FechaProveedor = m.FechaProveedor;
            Liquidado = m.Liquidado;
            CajaLiquidada = m.CajaLiquidada;
            AsientoAutomatico = m.AsientoAutomatico;
            ImporteIva = m.ImporteIva;
            NombreCuenta = Limpio(m.NombreCuenta);
            NombreContrapartida = Limpio(m.NombreContrapartida);
        });

        /// <summary>Lo guardado: el número y la versión, siempre; los datos, solo si mientras tanto no se ha escrito nada más.</summary>
        public void Guardada(LineaDiarioModel m)
        {
            if (!Modificada)
            {
                Cargar(m);
            }
            else
            {
                NumeroOrden = m.NumeroOrden;
                Version = m.Version;
            }
            NumeradaAlAbrir = null;
            Tocada = true;
            OnPropertyChanged(nameof(EsBlanco));
            AvisarEstado();
        }

        public LineaDiarioModel AModelo(string? empresa, string? diario) => new LineaDiarioModel
        {
            NumeroOrden = NumeroOrden,
            Version = Version,
            Empresa = empresa,
            Diario = diario,
            TipoCuenta = TipoCuenta,
            TipoApunte = TipoApunte,
            Cuenta = Cuenta,
            Contacto = Contacto,
            Concepto = Concepto,
            Documento = Documento,
            Efecto = Efecto,
            Contrapartida = Contrapartida,
            Delegacion = Delegacion,
            FormaVenta = FormaVenta,
            Departamento = Departamento,
            CentroCoste = CentroCoste,
            IvaClienteProveedor = IvaClienteProveedor,
            IvaProducto = IvaProducto,
            FormaPago = FormaPago,
            Vendedor = Vendedor,
            Ccc = Ccc,
            Ruta = Ruta,
            DocumentoProveedor = DocumentoProveedor,
            Origen = Origen,
            TipoRuta = TipoRuta,
            Remesa = Remesa,
            Debe = Debe,
            Haber = Haber,
            Fecha = Fecha,
            Asiento = Asiento,
            FechaVencimiento = FechaVencimiento,
            FechaProveedor = FechaProveedor,
            Liquidado = Liquidado,
            CajaLiquidada = CajaLiquidada,
            AsientoAutomatico = AsientoAutomatico,
        };
    }
}

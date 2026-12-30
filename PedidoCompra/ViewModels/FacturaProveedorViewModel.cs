using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nesto.Infrastructure.Contracts;
using Nesto.Infrastructure.Models;
using Nesto.Infrastructure.Shared;
using Nesto.Modulos.PedidoCompra.Models;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nesto.Modulos.PedidoCompra.ViewModels
{
    /// <summary>
    /// Nesto#660 (Carlos 29/12/26): contabilizar la factura de un proveedor en un paso (sustituye a «Factura rápida» de Nesto viejo). Al elegir
    /// el proveedor se proponen las líneas de su última factura; se puede pagar por banco o liquidar con un movimiento del extracto; «Comprobar»
    /// enseña el asiento y los vencimientos sin escribir nada y solo entonces se puede contabilizar, con la MISMA petición. El PDF rellena lo que
    /// se lea y se une a la factura cuando ya está creada: si eso falla, la factura se queda y el PDF se reintenta.
    /// </summary>
    public class FacturaProveedorViewModel : ObservableObject
    {
        public const string VISTA = "FacturaProveedorView";
        /// <summary>CrearAlbaranYFactura trabaja siempre en la 1.</summary>
        internal const string EMPRESA = Constantes.Empresas.EMPRESA_DEFECTO;

        private readonly IServicioFacturaProveedor _servicio;
        private readonly IPedidoCompraService _servicioPedidos;
        private readonly IServicioDialogos _dialogos;
        private readonly ISelectorMovimientoProveedor _selector;
        private readonly IConfiguracion _configuracion;
        private int _ultimaCarga;
        private bool _repartiendo;
        private string _peticionComprobada;
        private DateTime? _fechaDelVencimiento;
        private List<ImportePorTipoIvaCompra> _basesDelPdf;

        public FacturaProveedorViewModel(IServicioFacturaProveedor servicio, IPedidoCompraService servicioPedidos, IServicioDialogos dialogos,
            ISelectorMovimientoProveedor selector, IConfiguracion configuracion, ControlesUsuario.Services.IServicioCodigosMaestros codigos = null)
        {
            _servicio = servicio;
            _servicioPedidos = servicioPedidos;
            _dialogos = dialogos;
            _selector = selector;
            _configuracion = configuracion;
            Imputacion = new ImputacionLineasCompraViewModel(servicioPedidos, dialogos, codigos);
            ElegirFichero = ElegirFicheroWpf;
            ComprobarCommand = new AsyncRelayCommand(ComprobarAsync, () => !EstaOcupado && Pedido != null);
            ContabilizarCommand = new AsyncRelayCommand(ContabilizarAsync, () => !EstaOcupado && Previsualizacion?.PuedeContabilizarse == true);
            LiquidarConCommand = new AsyncRelayCommand(ElegirMovimientoAsync, () => !EstaOcupado && Pedido != null);
            QuitarMovimientoCommand = new RelayCommand(() => MovimientoLiquidar = null, () => MovimientoLiquidar != null);
            AnadirLineaCommand = new RelayCommand(() => AnadirLinea(new LineaPedidoCompraDTO()), () => Pedido != null);
            LineaSiguienteCommand = new RelayCommand(() => AnadirLinea(new LineaPedidoCompraDTO()),
                () => Pedido != null && Pedido.Lineas.LastOrDefault() is var ultima && (ultima == null || !string.IsNullOrWhiteSpace(ultima.Producto) || ultima.Importe != null));
            QuitarLineaCommand = new RelayCommand(() => _ = Pedido.Lineas.Remove(Imputacion.Linea), () => Pedido != null && Imputacion.Linea != null);
            ElegirPdfCommand = new AsyncRelayCommand(() => CargarPdfAsync(ElegirFichero?.Invoke()), () => !EstaOcupado);
            QuitarPdfCommand = new RelayCommand(QuitarPdf, () => RutaPdf != null);
            ReintentarPdfCommand = new AsyncRelayCommand<PdfPendienteDeUnir>(ReintentarPdfAsync, p => p != null && !EstaOcupado);
            LimpiarCommand = new RelayCommand(PreguntarYLimpiar, () => !EstaOcupado);
            Imputacion.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Imputacion.Linea)) { QuitarLineaCommand.NotifyCanExecuteChanged(); } };
        }

        public string Titulo => TextosFacturaProveedor.TITULO;

        /// <summary>La ruta que elige el usuario (null si cancela). Cambiable en los tests.</summary>
        public Func<string> ElegirFichero { get; set; }

        /// <summary>La última carga del proveedor lanzada por la casilla (para esperarla).</summary>
        internal Task UltimaCarga { get; private set; } = Task.CompletedTask;

        /// <summary>Las listas de delegaciones, departamentos y centros de coste, la línea elegida y la propuesta de la última factura (Nesto#663).</summary>
        public ImputacionLineasCompraViewModel Imputacion { get; }

        public AsyncRelayCommand ComprobarCommand { get; }
        public AsyncRelayCommand ContabilizarCommand { get; }
        public AsyncRelayCommand LiquidarConCommand { get; }
        public RelayCommand QuitarMovimientoCommand { get; }
        public RelayCommand AnadirLineaCommand { get; }
        /// <summary>Nesto#669: Intro al final de la última línea. Si está en blanco no se añade otra.</summary>
        public RelayCommand LineaSiguienteCommand { get; }
        public RelayCommand QuitarLineaCommand { get; }
        public AsyncRelayCommand ElegirPdfCommand { get; }
        public RelayCommand QuitarPdfCommand { get; }
        public AsyncRelayCommand<PdfPendienteDeUnir> ReintentarPdfCommand { get; }
        public RelayCommand LimpiarCommand { get; }

        // ---------------- La cabecera ----------------

        private string _proveedor;
        /// <summary>El del selector: al cambiarlo se leen sus condiciones y se proponen las líneas de su última factura.</summary>
        public string Proveedor
        {
            get => _proveedor;
            set
            {
                string limpio = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                if (SetProperty(ref _proveedor, limpio))
                {
                    MovimientoLiquidar = null;
                    AlCambiar();
                    UltimaCarga = CargarProveedorAsync(limpio);
                }
            }
        }

        private PedidoCompraWrapper _pedido;
        /// <summary>La cabecera del proveedor y las líneas (null sin proveedor).</summary>
        public PedidoCompraWrapper Pedido
        {
            get => _pedido;
            private set
            {
                if (_pedido?.Lineas != null)
                {
                    _pedido.Lineas.CollectionChanged -= LineasCambian;
                    foreach (LineaPedidoCompraWrapper linea in _pedido.Lineas)
                    {
                        linea.PropertyChanged -= LineaCambia;
                    }
                }
                _pedido = value;
                if (_pedido != null)
                {
                    _pedido.UltimoTipoLinea = Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE;
                    _pedido.Lineas.CollectionChanged += LineasCambian;
                }
                Imputacion.EstablecerPedido(_pedido);
                OnPropertyChanged(nameof(Pedido));
                OnPropertyChanged(nameof(CondicionesPago));
                ActualizarComandos();
            }
        }

        public string CondicionesPago => Pedido == null ? null : $"{Pedido.Model.Nombre?.Trim()} · forma de pago {Pedido.FormaPago} · plazos {Pedido.PlazosPago}"
            + (Pedido.TieneDescuentoPP ? $" · pronto pago {ReglaImputacionCompra.TextoPorcentaje(Pedido.DescuentoPP)}: se resta de cada base" : string.Empty);

        private string _numeroFactura;
        public string NumeroFactura { get => _numeroFactura; set => Poner(ref _numeroFactura, value?.Trim()); }

        private DateTime? _fecha;
        public DateTime? Fecha { get => _fecha; set => Poner(ref _fecha, value?.Date); }

        private decimal? _totalFactura;
        /// <summary>El total que pone la factura en papel (opcional): si no coincide con el calculado, se avisa.</summary>
        public decimal? TotalFactura { get => _totalFactura; set => Poner(ref _totalFactura, value); }

        private string _delegacion;
        /// <summary>La de toda la factura: al elegirla se pone en todas las líneas (en la rejilla se puede cambiar una suelta).</summary>
        public string Delegacion
        {
            get => _delegacion;
            set
            {
                if (value != null && Poner(ref _delegacion, value))
                {
                    foreach (LineaPedidoCompraWrapper linea in Pedido?.Lineas ?? Enumerable.Empty<LineaPedidoCompraWrapper>())
                    {
                        linea.Delegacion = value;
                    }
                }
            }
        }

        private decimal _porcentajeIrpf;
        /// <summary>En tanto por ciento (15 = 15 %), para todas las líneas.</summary>
        public decimal PorcentajeIrpf
        {
            get => _porcentajeIrpf;
            set
            {
                if (Poner(ref _porcentajeIrpf, value))
                {
                    foreach (LineaPedidoCompraWrapper linea in Pedido?.Lineas ?? Enumerable.Empty<LineaPedidoCompraWrapper>())
                    {
                        linea.PorcentajeIrpf = value / 100;
                    }
                }
            }
        }

        private bool _ivaIncluido;
        /// <summary>Lo que se escribe en cada línea es el total con IVA (tiques, facturas simplificadas): la base se saca de él.</summary>
        public bool IvaIncluido
        {
            get => _ivaIncluido;
            set
            {
                if (Poner(ref _ivaIncluido, value))
                {
                    OnPropertyChanged(nameof(CabeceraImporte));
                    CalcularBases();
                }
            }
        }
        public string CabeceraImporte => IvaIncluido ? "Total con IVA" : "Base imponible";

        // ---------------- El pago: por banco o liquidando un movimiento, nunca los dos ----------------

        private bool _pagarPorBanco;
        public bool PagarPorBanco
        {
            get => _pagarPorBanco;
            set
            {
                if (Poner(ref _pagarPorBanco, value) && value)
                {
                    MovimientoLiquidar = null;
                    FechaApunte ??= Fecha;
                }
            }
        }

        private string _banco;
        public string Banco { get => _banco; set => Poner(ref _banco, value?.Trim()); }

        private DateTime? _fechaApunte;
        public DateTime? FechaApunte { get => _fechaApunte; set => Poner(ref _fechaApunte, value?.Date); }

        private MovimientoExtractoProveedor _movimientoLiquidar;
        public MovimientoExtractoProveedor MovimientoLiquidar
        {
            get => _movimientoLiquidar;
            private set
            {
                if (Poner(ref _movimientoLiquidar, value))
                {
                    if (value != null)
                    {
                        PagarPorBanco = false;
                    }
                    OnPropertyChanged(nameof(TextoMovimiento));
                    QuitarMovimientoCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string TextoMovimiento => TextosFacturaProveedor.MovimientoElegido(MovimientoLiquidar);

        private async Task ElegirMovimientoAsync()
        {
            string proveedor = Proveedor;
            MovimientoExtractoProveedor elegido = await _selector.Elegir(proveedor, EMPRESA);
            if (elegido != null && proveedor == Proveedor)
            {
                MovimientoLiquidar = elegido;
            }
        }

        // ---------------- El proveedor y sus líneas ----------------

        private string _avisoPedidos;
        /// <summary>Los pedidos del proveedor sin facturar: la factura puede ser de uno de ellos.</summary>
        public string AvisoPedidos { get => _avisoPedidos; private set => SetProperty(ref _avisoPedidos, value); }

        private async Task CargarProveedorAsync(string proveedor)
        {
            int carga = ++_ultimaCarga;
            Pedido = null;
            AvisoPedidos = null;
            _delegacion = null;
            OnPropertyChanged(nameof(Delegacion));
            if (proveedor == null)
            {
                return;
            }
            using (Ocupar("Leyendo los datos del proveedor…"))
            {
                DateTime fecha = Fecha ?? DateTime.Today;
                PedidoCompraDTO cabecera;
                try
                {
                    cabecera = await _servicio.Cabecera(EMPRESA, proveedor, fecha);
                }
                catch (Exception ex)
                {
                    if (carga == _ultimaCarga)
                    {
                        _dialogos.ShowError(ex.Message);
                    }
                    return;
                }
                if (carga != _ultimaCarga)
                {
                    return; // mientras se leía se ha elegido otro
                }
                _fechaDelVencimiento = fecha;
                var pedido = new PedidoCompraWrapper(cabecera, _servicioPedidos);
                Pedido = pedido;
                FacturasAnterioresCompra anteriores = null;
                try
                {
                    anteriores = await Imputacion.LeerFacturasAnteriores();
                }
                catch (Exception)
                {
                    // Sin propuesta se rellena a mano; el motivo sale al elegir la cuenta (Imputacion.MensajePropuesta)
                }
                if (carga != _ultimaCarga)
                {
                    return;
                }
                AvisoPedidos = TextosFacturaProveedor.PedidosSinFacturar(anteriores?.PedidosSinFacturar);
                await ProponerLineas(anteriores?.Propuesta);
                if (carga == _ultimaCarga)
                {
                    PonerBasesDelPdf();
                }
            }
        }

        /// <summary>Las líneas de cuenta de la última factura, SIN importe (el de aquella no vale para esta). El inmovilizado, en la segunda fase.</summary>
        private async Task ProponerLineas(PropuestaFacturaCompra propuesta)
        {
            List<LineaPropuestaCompra> propuestas = (propuesta?.Lineas ?? new List<LineaPropuestaCompra>())
                .Where(l => l?.TipoLinea?.Trim() == Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE && !string.IsNullOrWhiteSpace(l.Cuenta)).ToList();
            var lineas = new List<LineaPedidoCompraWrapper>();
            foreach (LineaPropuestaCompra l in propuestas)
            {
                LineaPedidoCompraWrapper linea = AnadirLinea(new LineaPedidoCompraDTO
                {
                    Producto = l.Cuenta.Trim(),
                    Texto = ReglaImputacionCompra.Recortar(l.Texto),
                    Delegacion = ReglaImputacionCompra.Codigo(l.Delegacion),
                    FormaVenta = ReglaImputacionCompra.Codigo(l.FormaVenta),
                    Departamento = ReglaImputacionCompra.Codigo(l.Departamento),
                    CentroCoste = ReglaImputacionCompra.Codigo(l.CentroCoste)
                });
                linea.CodigoIvaProducto = l.CodigoIva;
                lineas.Add(linea);
            }
            List<string> delegaciones = lineas.Select(l => l.Delegacion ?? Constantes.Empresas.DELEGACION_DEFECTO).Distinct().ToList();
            _delegacion = delegaciones.Count == 0 ? Constantes.Empresas.DELEGACION_DEFECTO : delegaciones.Count == 1 ? delegaciones[0] : null;
            OnPropertyChanged(nameof(Delegacion));
            foreach (LineaPedidoCompraWrapper linea in lineas)
            {
                _ = await linea.ComprobarCuenta(); // su nombre, o el aviso de que ya no vale
            }
        }

        private LineaPedidoCompraWrapper AnadirLinea(LineaPedidoCompraDTO datos)
        {
            datos.TipoLinea = Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE;
            datos.Cantidad = 1;
            var linea = new LineaPedidoCompraWrapper(datos, _servicioPedidos, _dialogos);
            Pedido.Lineas.Add(linea);
            return linea;
        }

        private void LineasCambian(object sender, NotifyCollectionChangedEventArgs e)
        {
            foreach (LineaPedidoCompraWrapper linea in (e.OldItems ?? Array.Empty<object>()).OfType<LineaPedidoCompraWrapper>())
            {
                linea.PropertyChanged -= LineaCambia;
            }
            foreach (LineaPedidoCompraWrapper linea in (e.NewItems ?? Array.Empty<object>()).OfType<LineaPedidoCompraWrapper>())
            {
                // Todas nacen con lo de la cabecera
                linea.Delegacion ??= Delegacion;
                linea.PorcentajeIrpf = PorcentajeIrpf / 100;
                linea.Model.DescuentoPP = Pedido.DescuentoPP;
                linea.PropertyChanged += LineaCambia;
            }
            CalcularBases();
            AlCambiar();
        }

        private void LineaCambia(object sender, PropertyChangedEventArgs e)
        {
            if (_repartiendo)
            {
                return;
            }
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(LineaPedidoCompraWrapper.Importe) or nameof(LineaPedidoCompraWrapper.PorcentajeIva))
            {
                CalcularBases();
            }
            if (e.PropertyName is not (nameof(LineaPedidoCompraWrapper.NombreCuenta) or nameof(LineaPedidoCompraWrapper.DescripcionProducto)))
            {
                AlCambiar();
            }
        }

        /// <summary>De lo escrito en cada línea a su base (con el IVA incluido se miran todas a la vez, para que cuadre el total).</summary>
        private void CalcularBases()
        {
            if (Pedido == null || _repartiendo)
            {
                return;
            }
            _repartiendo = true;
            try
            {
                List<LineaPedidoCompraWrapper> lineas = Pedido.Lineas.Where(l => l != null).ToList();
                List<decimal> bases = ReglaImportesFactura.Bases(lineas.Select(l => (l.Importe ?? 0, l.PorcentajeIva)).ToList(), IvaIncluido);
                for (int i = 0; i < lineas.Count; i++)
                {
                    decimal precio = ReglaImportesFactura.Precio(bases[i], Pedido.DescuentoPP);
                    if (lineas[i].PrecioUnitario != precio)
                    {
                        lineas[i].PrecioUnitario = precio;
                    }
                }
            }
            finally
            {
                _repartiendo = false;
            }
        }

        // ---------------- El PDF ----------------

        private string _rutaPdf;
        public string RutaPdf
        {
            get => _rutaPdf;
            private set
            {
                if (SetProperty(ref _rutaPdf, value))
                {
                    OnPropertyChanged(nameof(NombrePdf));
                    QuitarPdfCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public string NombrePdf => RutaPdf == null ? null : Path.GetFileName(RutaPdf);

        private string _mensajePdf;
        /// <summary>Lo que hay que comprobar de lo leído del PDF.</summary>
        public string MensajePdf { get => _mensajePdf; private set => SetProperty(ref _mensajePdf, value); }

        /// <summary>Los PDF de facturas YA creadas que no se han podido unir.</summary>
        public ObservableCollection<PdfPendienteDeUnir> PdfPendientes { get; } = new();

        private static string ElegirFicheroWpf()
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog { Title = "Factura del proveedor", Filter = "PDF (*.pdf)|*.pdf", Multiselect = false };
            return dialogo.ShowDialog() == true ? dialogo.FileName : null;
        }

        /// <summary>Lo que se suelta en la ventana.</summary>
        public Task SoltarAsync(IReadOnlyList<string> rutas)
        {
            if (rutas == null || rutas.Count == 0 || EstaOcupado)
            {
                return Task.CompletedTask;
            }
            if (rutas.Count > 1)
            {
                _dialogos.ShowError(TextosFacturaProveedor.UN_SOLO_PDF);
                return Task.CompletedTask;
            }
            return CargarPdfAsync(rutas[0]);
        }

        /// <summary>Lee la factura y rellena lo que se entienda. Aunque no se entienda nada, el PDF se queda para unirlo a la factura.</summary>
        internal async Task CargarPdfAsync(string ruta)
        {
            if (string.IsNullOrWhiteSpace(ruta))
            {
                return;
            }
            try
            {
                if (!string.Equals(Path.GetExtension(ruta), ".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(TextosFacturaProveedor.SOLO_PDF);
                }
                ServicioAdjuntosApi.Validar(new[] { ruta });
            }
            catch (Exception ex)
            {
                _dialogos.ShowError(ex.Message);
                return;
            }
            RutaPdf = ruta;
            MensajePdf = null;
            _basesDelPdf = null;
            using (Ocupar("Leyendo la factura…"))
            {
                LecturaFacturaPdf lectura;
                try
                {
                    lectura = await _servicio.LeerPdf(ruta);
                }
                catch (Exception ex)
                {
                    MensajePdf = $"{ex.Message} Rellene usted los datos: el PDF se unirá igualmente a la factura.";
                    return;
                }
                MensajePdf = lectura?.Mensaje;
                if (lectura?.Estado == LecturaFacturaPdf.LEIDA)
                {
                    await Rellenar(lectura);
                }
            }
        }

        private async Task Rellenar(LecturaFacturaPdf l)
        {
            // Lo que no se ha leído se vacía: si no, quedaría el dato de la factura anterior como si fuera de esta
            NumeroFactura = l.NumeroFactura?.Valor;
            Fecha = l.Fecha?.Valor;
            TotalFactura = l.Total?.Valor;
            _basesDelPdf = l.ImportesPorTipoIva != null && l.ImportesPorTipoIva.Any() ? l.ImportesPorTipoIva : null;
            string proveedor = string.IsNullOrWhiteSpace(l.Proveedor?.Valor) ? null : l.Proveedor.Valor.Trim();
            if (proveedor == null || proveedor == Proveedor)
            {
                PonerBasesDelPdf();
                return;
            }
            Proveedor = proveedor;
            await UltimaCarga;
        }

        /// <summary>Las bases del PDF en las líneas, si está claro en cuál va cada una. Si aún no hay proveedor, esperan a que se elija.</summary>
        private void PonerBasesDelPdf()
        {
            if (Pedido == null || _basesDelPdf == null)
            {
                return;
            }
            List<ImportePorTipoIvaCompra> bases = _basesDelPdf;
            _basesDelPdf = null;
            IvaIncluido = false;
            List<LineaPedidoCompraWrapper> lineas = Pedido.Lineas.Where(l => l != null).ToList();
            foreach (LineaPedidoCompraWrapper linea in lineas)
            {
                linea.Importe = null;
            }
            var avisos = new List<string>();
            foreach (ImportePorTipoIvaCompra tipo in bases.Where(b => b.BaseImponible != 0))
            {
                List<LineaPedidoCompraWrapper> suyas = lineas.Where(l => !string.IsNullOrWhiteSpace(l.CodigoIvaProducto) && l.PorcentajeIva == tipo.PorcentajeIva).ToList();
                if (suyas.Count == 1)
                {
                    suyas[0].Importe = tipo.BaseImponible;
                    continue;
                }
                if (suyas.Count > 1)
                {
                    avisos.Add(TextosFacturaProveedor.Reparta(tipo, suyas.Count));
                    continue;
                }
                bool esLaUnica = lineas.Count == 1 && bases.Count == 1;
                bool teniaIva = esLaUnica && !string.IsNullOrWhiteSpace(lineas[0].CodigoIvaProducto);
                LineaPedidoCompraWrapper linea = esLaUnica ? lineas[0] : AnadirLinea(new LineaPedidoCompraDTO());
                linea.CodigoIvaProducto = ReglaFacturaProveedor.CodigoIva(Pedido.Model.ParametrosIva, tipo.PorcentajeIva);
                linea.Importe = tipo.BaseImponible;
                if (!esLaUnica)
                {
                    avisos.Add(TextosFacturaProveedor.EsDeOtraLinea(tipo));
                }
                else if (teniaIva)
                {
                    avisos.Add(linea.PorcentajeIva == tipo.PorcentajeIva ? TextosFacturaProveedor.IvaCambiado(tipo) : TextosFacturaProveedor.IvaSinElegir(tipo));
                }
            }
            if (avisos.Any())
            {
                MensajePdf = string.Join("\n", new[] { MensajePdf }.Concat(avisos).Where(m => !string.IsNullOrWhiteSpace(m)));
            }
        }

        private void QuitarPdf()
        {
            RutaPdf = null;
            MensajePdf = null;
            _basesDelPdf = null;
        }

        /// <summary>Null si se ha unido; si no, por qué (y queda para reintentarlo).</summary>
        private async Task<string> UnirPdfAsync(string ruta, int factura)
        {
            PdfPendienteDeUnir anterior = PdfPendientes.FirstOrDefault(p => p.Factura == factura && p.Ruta == ruta);
            try
            {
                await _servicio.UnirPdf(EMPRESA, factura, ruta);
                if (anterior != null)
                {
                    _ = PdfPendientes.Remove(anterior);
                }
                return null;
            }
            catch (Exception ex)
            {
                if (anterior == null)
                {
                    PdfPendientes.Add(new PdfPendienteDeUnir { Ruta = ruta, Factura = factura });
                }
                return ex.Message;
            }
        }

        private async Task ReintentarPdfAsync(PdfPendienteDeUnir pendiente)
        {
            string error;
            using (Ocupar("Uniendo el PDF…"))
            {
                error = await UnirPdfAsync(pendiente.Ruta, pendiente.Factura);
            }
            if (error == null)
            {
                _dialogos.ShowNotification($"El PDF ha quedado unido a la factura {pendiente.Factura}.");
            }
            else
            {
                _dialogos.ShowError(error);
            }
        }

        // ---------------- Comprobar y contabilizar ----------------

        private PrevisualizacionFacturaCompra _previsualizacion;
        /// <summary>Cómo quedaría la factura, según la API; null si no se ha comprobado o ha cambiado algo desde entonces.</summary>
        public PrevisualizacionFacturaCompra Previsualizacion
        {
            get => _previsualizacion;
            private set
            {
                if (SetProperty(ref _previsualizacion, value))
                {
                    OnPropertyChanged(nameof(HayPrevisualizacion));
                    OnPropertyChanged(nameof(HayAsientoPago));
                    OnPropertyChanged(nameof(TextoPago));
                    OnPropertyChanged(nameof(TextoLineasSinImporte));
                    ContabilizarCommand.NotifyCanExecuteChanged();
                }
            }
        }
        public bool HayPrevisualizacion => Previsualizacion != null;
        public bool HayAsientoPago => Previsualizacion?.Pago?.Asiento?.Any() == true;
        public string TextoPago => Previsualizacion == null ? null : TextosFacturaProveedor.Pago(Previsualizacion.Pago);
        public string TextoLineasSinImporte => Previsualizacion == null ? null
            : TextosFacturaProveedor.LineasSinImporte((Pedido?.Lineas.Count(l => l != null && !string.IsNullOrWhiteSpace(l.Producto)) ?? 0)
                - ReglaFacturaProveedor.LineasConImporte(Pedido).Count(l => !string.IsNullOrWhiteSpace(l.Producto)));

        internal CrearFacturaCmpRequest CrearPeticion(bool ensayo)
        {
            PedidoCompraDTO m = Pedido.Model;
            DateTime fecha = Fecha.Value;
            List<LineaPedidoCompraWrapper> lineas = ReglaFacturaProveedor.LineasConImporte(Pedido);
            foreach (LineaPedidoCompraWrapper linea in lineas)
            {
                linea.Model.Texto = ReglaImputacionCompra.Recortar(linea.Model.Texto);
                linea.Model.FechaRecepcion = fecha;
                linea.Model.Enviado = true; // la factura ya está aquí: que nadie envíe este pedido al proveedor
            }
            return new CrearFacturaCmpRequest
            {
                Ensayo = ensayo,
                FechaFactura = fecha, // sin ella, el albarán iría con la fecha de hoy
                TotalEsperado = TotalFactura ?? (IvaIncluido ? lineas.Sum(l => l.Importe) : null),
                Banco = PagarPorBanco ? Banco : null,
                FechaApunte = PagarPorBanco ? FechaApunte : null,
                LiquidarConOrden = MovimientoLiquidar?.Id,
                Pedido = new PedidoCompraDTO
                {
                    Empresa = EMPRESA,
                    Proveedor = m.Proveedor,
                    Contacto = m.Contacto,
                    Fecha = fecha,
                    FormaPago = m.FormaPago,
                    PlazosPago = m.PlazosPago,
                    PrimerVencimiento = m.PrimerVencimiento,
                    DiasEnServir = m.DiasEnServir,
                    CodigoIvaProveedor = m.CodigoIvaProveedor,
                    PeriodoFacturacion = m.PeriodoFacturacion,
                    FacturaProveedor = NumeroFactura,
                    Nombre = m.Nombre,
                    Direccion = m.Direccion,
                    ParametrosIva = m.ParametrosIva,
                    DescuentoPP = m.DescuentoPP,
                    Usuario = _configuracion.usuario,
                    Lineas = lineas.Select(l => l.Model).ToList()
                }
            };
        }

        internal async Task ComprobarAsync()
        {
            List<string> errores = ReglaFacturaProveedor.Errores(new DatosFacturaProveedor
            {
                Pedido = Pedido, NumeroFactura = NumeroFactura, Fecha = Fecha, PorcentajeIrpf = PorcentajeIrpf,
                PagarPorBanco = PagarPorBanco, Banco = Banco, FechaApunte = FechaApunte
            });
            if (errores.Any())
            {
                _dialogos.ShowError(string.Join("\n", errores));
                return;
            }
            CrearFacturaCmpResponse respuesta;
            using (Ocupar("Comprobando la factura…"))
            {
                try
                {
                    if (_fechaDelVencimiento != Fecha)
                    {
                        PedidoCompraDTO cabecera = await _servicio.Cabecera(EMPRESA, Proveedor, Fecha.Value);
                        Pedido.Model.PrimerVencimiento = cabecera.PrimerVencimiento;
                        _fechaDelVencimiento = Fecha;
                    }
                    respuesta = await EnsayarAsync();
                    DateTime? propuesta = respuesta?.Previsualizacion?.FechaPropuestaPorCierre;
                    if (propuesta.HasValue && propuesta != Fecha
                        && _dialogos.ShowConfirmationAnswer(Titulo, TextosFacturaCompra.PreguntaFechaPropuesta(Fecha.Value, propuesta.Value)))
                    {
                        Fecha = propuesta;
                        _fechaDelVencimiento = propuesta; // solo cambia la fecha contable: el vencimiento sigue contado desde la de la factura
                        respuesta = await EnsayarAsync();
                    }
                }
                catch (Exception ex)
                {
                    Previsualizacion = null;
                    _dialogos.ShowError(ex.Message);
                    return;
                }
            }
            if (respuesta?.YaExistia == true && respuesta.Factura > 0 && RutaPdf != null)
            {
                await OfrecerUnirPdf(respuesta.Factura);
            }
        }

        private async Task<CrearFacturaCmpResponse> EnsayarAsync()
        {
            Previsualizacion = null;
            string comprobada = Huella();
            CrearFacturaCmpResponse respuesta = await _servicio.Contabilizar(CrearPeticion(ensayo: true));
            _peticionComprobada = comprobada;
            Previsualizacion = respuesta?.Previsualizacion;
            return respuesta;
        }

        /// <summary>Lo que se contabilizaría ahora mismo: tiene que ser exactamente lo que se comprobó.</summary>
        private string Huella() => JsonConvert.SerializeObject(CrearPeticion(ensayo: false));

        private async Task OfrecerUnirPdf(int factura)
        {
            if (!_dialogos.ShowConfirmationAnswer(Titulo, TextosFacturaProveedor.PreguntaUnirPdf(factura), true))
            {
                return;
            }
            string error;
            using (Ocupar("Uniendo el PDF…"))
            {
                error = await UnirPdfAsync(RutaPdf, factura);
            }
            if (error != null)
            {
                _dialogos.ShowError(error);
                return;
            }
            Limpiar();
            _dialogos.ShowNotification($"El PDF ha quedado unido a la factura {factura}.");
        }

        internal async Task ContabilizarAsync()
        {
            PrevisualizacionFacturaCompra previsualizacion = Previsualizacion;
            if (previsualizacion?.PuedeContabilizarse != true || Pedido == null || Fecha == null)
            {
                return;
            }
            if (Huella() != _peticionComprobada)
            {
                Previsualizacion = null;
                _dialogos.ShowError(TextosFacturaProveedor.HA_CAMBIADO);
                return;
            }
            if (!_dialogos.ShowConfirmationAnswer(Titulo, TextosFacturaProveedor.Confirmacion(Proveedor, NumeroFactura, previsualizacion, NombrePdf), true))
            {
                return;
            }
            CrearFacturaCmpResponse respuesta;
            string errorPdf = null;
            string pdf = RutaPdf;
            using (Ocupar("Contabilizando la factura…"))
            {
                try
                {
                    respuesta = await _servicio.Contabilizar(CrearPeticion(ensayo: false));
                }
                catch (Exception ex)
                {
                    Previsualizacion = null; // se tiene que volver a comprobar antes de repetir
                    // Un 502, 503 o 504 lo contesta el servidor web, no la API: tampoco se sabe si la ha creado
                    bool haContestado = ex is FechaCompraNoPermitidaException || (ex is FacturaCompraApiException { Estado: { } estado } && (int)estado <= 500);
                    _dialogos.ShowError(haContestado ? ex.Message : TextosFacturaProveedor.SinRespuesta(ex.Message));
                    return;
                }
                if (respuesta?.Exito == true && !respuesta.YaExistia && pdf != null)
                {
                    errorPdf = await UnirPdfAsync(pdf, respuesta.Factura);
                }
            }
            if (respuesta?.Exito != true)
            {
                Previsualizacion = null;
                _dialogos.ShowError("El servidor no ha creado la factura. Vuelva a pulsar «Comprobar».");
                return;
            }
            if (respuesta.YaExistia)
            {
                Previsualizacion = null;
                _dialogos.ShowNotification(Titulo, TextosFacturaProveedor.YaRegistrada(respuesta.Factura));
                return;
            }
            string mensaje = TextosFacturaProveedor.Creada(respuesta, NumeroFactura, pdf != null, errorPdf);
            Limpiar(); // antes de decirlo: que lo contabilizado no se pueda volver a mandar
            _dialogos.ShowNotification(Titulo, mensaje);
        }

        private void PreguntarYLimpiar()
        {
            bool hayAlgo = RutaPdf != null || ReglaFacturaProveedor.LineasConImporte(Pedido).Any();
            if (!hayAlgo || _dialogos.ShowConfirmationAnswer(Titulo, "¿Desea vaciar la ventana y empezar otra factura?"))
            {
                Limpiar();
            }
        }

        private void Limpiar()
        {
            QuitarPdf();
            Proveedor = null;
            NumeroFactura = null;
            Fecha = null;
            TotalFactura = null;
            PorcentajeIrpf = 0;
            IvaIncluido = false;
            PagarPorBanco = false;
            Banco = null;
            FechaApunte = null;
        }

        // ---------------- Común ----------------

        private bool Poner<T>(ref T campo, T valor, [System.Runtime.CompilerServices.CallerMemberName] string propiedad = null)
        {
            if (!SetProperty(ref campo, valor, propiedad))
            {
                return false;
            }
            AlCambiar();
            return true;
        }

        /// <summary>Cualquier cambio deja sin valor la comprobación.</summary>
        private void AlCambiar() => Previsualizacion = null;

        private int _ocupaciones;
        public bool EstaOcupado => _ocupaciones > 0;
        private string _mensajeOcupado;
        public string MensajeOcupado { get => _mensajeOcupado; private set => SetProperty(ref _mensajeOcupado, value); }

        private Ocupacion Ocupar(string mensaje)
        {
            MensajeOcupado = mensaje;
            _ocupaciones++;
            AvisarOcupacion();
            return new Ocupacion(this);
        }

        private void AvisarOcupacion()
        {
            OnPropertyChanged(nameof(EstaOcupado));
            ActualizarComandos();
        }

        private sealed class Ocupacion : IDisposable
        {
            private readonly FacturaProveedorViewModel _vm;
            public Ocupacion(FacturaProveedorViewModel vm) => _vm = vm;
            public void Dispose()
            {
                _vm._ocupaciones--;
                _vm.AvisarOcupacion();
            }
        }

        private void ActualizarComandos()
        {
            foreach (IRelayCommand comando in new IRelayCommand[] { ComprobarCommand, ContabilizarCommand, LiquidarConCommand, AnadirLineaCommand,
                QuitarLineaCommand, ElegirPdfCommand, ReintentarPdfCommand, LimpiarCommand })
            {
                comando.NotifyCanExecuteChanged();
            }
        }
    }
}

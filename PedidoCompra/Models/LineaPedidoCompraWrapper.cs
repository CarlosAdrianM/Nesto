using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlesUsuario.Behaviors;
using ControlesUsuario.Models;
using ControlesUsuario.Services;
using Nesto.Infrastructure.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Nesto.Infrastructure.Shared;

namespace Nesto.Modulos.PedidoCompra.Models
{
    public class LineaPedidoCompraWrapper : ObservableObject
    {
        IPedidoCompraService Servicio;
        
        public LineaPedidoCompraWrapper()
        {
            // Este constructor solo vale para que permita ingresar desde el Datagrid
            var container = Contenedor.Actual;
            Servicio = container.Resolver<IPedidoCompraService>();
            Model = new LineaPedidoCompraDTO
            {
                Cantidad = 1
            };
            _cantidadOriginal = Model.StockMaximo - Model.Stock + Model.PendienteEntregar - Model.PendienteRecibir;
        }
        
        public LineaPedidoCompraWrapper(LineaPedidoCompraDTO linea, IPedidoCompraService servicio, IServicioDialogos dialogos = null)
        {
            Servicio = servicio;
            _dialogos = dialogos;
            Model = linea;
            _cantidadOriginal = Model.StockMaximo - Model.Stock + Model.PendienteEntregar - Model.PendienteRecibir;
        }

        public LineaPedidoCompraDTO Model { get; set; }

        private PedidoCompraWrapper _pedido;
        public PedidoCompraWrapper Pedido
        {
            get => _pedido;
            set
            {
                SetProperty(ref _pedido, value);
                if (Estado == 0)
                {
                    Estado = Pedido.EstadoDefecto;
                }
                if (TipoLinea == null)
                {
                    TipoLinea = Pedido.UltimoTipoLinea;
                }
                if (FechaRecepcion == DateTime.MinValue)
                {
                    FechaRecepcion = Pedido.UltimaFechaRecepcion;
                }
                if (TipoLinea == Constantes.LineasPedido.TiposLinea.PRODUCTO && Pedido.Model.ParametrosIva != null && Pedido.Model.ParametrosIva.Any(p => p.CodigoIvaProducto == CodigoIvaProducto))
                {
                    PorcentajeIva = Pedido.Model.ParametrosIva.Single(p => p.CodigoIvaProducto == CodigoIvaProducto).PorcentajeIvaProducto;
                }
            }
        }

        public int Id
        {
            get => Model.Id;
            set
            {
                Model.Id = value;
                OnPropertyChanged(nameof(Id));
            }
        }

        public int Estado
        {
            get => Model.Estado;
            set
            {
                Model.Estado = value;
                OnPropertyChanged(nameof(Estado));
                OnPropertyChanged(nameof(EsModificable));
                OnPropertyChanged(nameof(MotivoNoModificable));
            }
        }
        /// <summary>Nesto#662: la línea ya tiene albarán o factura; la API no la cambia ni la borra (se ve en gris y no se edita).</summary>
        public bool EsModificable => MotivoNoModificable == null;
        /// <summary>Nesto#662: por qué no se puede cambiar ni borrar (null si se puede).</summary>
        public string MotivoNoModificable => Model == null ? null : TextosGuardarPedidoCompra.MotivoLineaNoModificable(Model.Estado);

        public int EstadoProducto
        {
            get => Model.EstadoProducto;
            set
            {
                Model.EstadoProducto = value;
                OnPropertyChanged(nameof(EstadoProducto));
            }
        }
        public string TipoLinea
        {
            get => Model.TipoLinea;
            set
            {
                var tipoLineaAnterior = Model.TipoLinea;
                if (value == null && tipoLineaAnterior != null)
                {
                    return; // el desplegable sin nada elegido no quita el tipo
                }
                Model.TipoLinea = value;
                OnPropertyChanged(nameof(TipoLinea));
                OnPropertyChanged(nameof(TipoLineaNumero));
                OnPropertyChanged(nameof(EsDeCuenta));
                if (Pedido != null)
                {
                    Pedido.UltimoTipoLinea = value;
                }
                if (tipoLineaAnterior != null && value == Constantes.LineasPedido.TiposLinea.PRODUCTO && value != tipoLineaAnterior)
                {
                    CargarProducto(Producto);
                }
                if (tipoLineaAnterior != null && value == Constantes.LineasPedido.TiposLinea.LINEA_TEXTO && value != tipoLineaAnterior)
                {
                    Cantidad = 0;
                }
                if (tipoLineaAnterior != null && value != tipoLineaAnterior)
                {
                    AlCambiarDeTipo(value);
                }
            }
        }
        public string Producto
        {
            get => Model.Producto;
            set
            {
                if (EsCuentaContable)
                {
                    PonerCuenta(value);
                    return;
                }
                Model.Producto = value;
                OnPropertyChanged(nameof(Producto));
                UltimaCarga = CargarProducto(value);
            }
        }

        // ---------- Nesto#663: la línea de cuenta contable ----------

        /// <summary>El tipo como número, para el buscador de productos y cuentas (AutocompleteBehavior).</summary>
        public byte? TipoLineaNumero => byte.TryParse(Model?.TipoLinea?.Trim(), out byte tipo) ? tipo : null;
        /// <summary>Cuenta contable o inmovilizado: lleva delegación, forma de venta, departamento y centro de coste.</summary>
        public bool EsDeCuenta => ReglaImputacionCompra.EsDeCuenta(Model?.TipoLinea);
        private bool EsCuentaContable => Model?.TipoLinea?.Trim() == Constantes.LineasPedido.TiposLinea.CUENTA_CONTABLE;

        private string _nombreCuenta;
        /// <summary>El nombre de la cuenta en el plan de cuentas (null si no se sabe).</summary>
        public string NombreCuenta
        {
            get => _nombreCuenta;
            private set
            {
                if (SetProperty(ref _nombreCuenta, value))
                {
                    OnPropertyChanged(nameof(DescripcionProducto));
                }
            }
        }

        private string _avisoCuenta;
        /// <summary>Por qué la cuenta no vale (no existe o está anulada, mal escrita); null si vale o no es una línea de cuenta.</summary>
        public string AvisoCuenta
        {
            get => _avisoCuenta;
            private set
            {
                if (SetProperty(ref _avisoCuenta, value))
                {
                    OnPropertyChanged(nameof(TieneAvisoCuenta));
                    OnPropertyChanged(nameof(DescripcionProducto));
                }
            }
        }
        public bool TieneAvisoCuenta => !string.IsNullOrEmpty(AvisoCuenta);
        /// <summary>La descripción emergente de la casilla: el aviso o el nombre de la cuenta (null si no hay: sin globo vacío).</summary>
        public string DescripcionProducto => AvisoCuenta ?? NombreCuenta;

        public string Delegacion
        {
            get => Model.Delegacion?.Trim();
            set => PonerCodigo(Model.Delegacion, value, v => Model.Delegacion = v);
        }
        public string FormaVenta
        {
            get => Model.FormaVenta?.Trim();
            set => PonerCodigo(Model.FormaVenta, value, v => Model.FormaVenta = v);
        }
        public string Departamento
        {
            get => Model.Departamento?.Trim();
            set => PonerCodigo(Model.Departamento, value, v => Model.Departamento = v);
        }
        public string CentroCoste
        {
            get => Model.CentroCoste?.Trim();
            set => PonerCodigo(Model.CentroCoste, value, v => Model.CentroCoste = v);
        }

        // ---------- Nesto#669: la imputación, enlazada con sus tablas ----------

        private CodigosMaestrosDeLinea _codigos;
        private CodigosMaestrosDeLinea Codigos => _codigos ??= new CodigosMaestrosDeLinea(LeerCodigo, PonerCodigoDeTabla);
        private RelayCommand<ResultadoCodigoMaestro> _codigoMaestroCommand;
        /// <summary>Lo llama la casilla (CampoMaestro): deja el código como en su tabla y, el centro de coste, rellena su delegación y su departamento.</summary>
        public IRelayCommand CodigoMaestroCommand => _codigoMaestroCommand ??= new RelayCommand<ResultadoCodigoMaestro>(AplicarCodigoMaestro);

        /// <summary>Los códigos de imputación que no existen o están anulados. No impide guardar.</summary>
        public string AvisoCodigos => string.Join(" ", new[] { Codigos.NoExisten, Codigos.Anulados }.Where(t => t != null));

        private void AplicarCodigoMaestro(ResultadoCodigoMaestro resultado)
        {
            if (resultado == null || !EsModificable)
            {
                return;
            }
            Pedido?.AntesDePonerCodigos?.Invoke(resultado);
            Codigos.Aplicar(resultado);
            OnPropertyChanged(nameof(AvisoCodigos));
        }

        private string LeerCodigo(string campo) => campo switch
        {
            CamposMaestros.CENTRO_COSTE => CentroCoste,
            CamposMaestros.DELEGACION => Delegacion,
            CamposMaestros.DEPARTAMENTO => Departamento,
            CamposMaestros.FORMA_VENTA => FormaVenta,
            _ => null
        };

        private void PonerCodigoDeTabla(string campo, string codigo)
        {
            switch (campo)
            {
                case CamposMaestros.CENTRO_COSTE: CentroCoste = codigo; break;
                case CamposMaestros.DELEGACION: Delegacion = codigo; break;
                case CamposMaestros.DEPARTAMENTO: Departamento = codigo; break;
                case CamposMaestros.FORMA_VENTA: FormaVenta = codigo; break;
            }
        }

        // ---------- Nesto#660: la línea en la ventana «Factura de proveedor» ----------

        private decimal? _importe;
        /// <summary>Lo que se escribe en la factura: la base o, con «IVA incluido», el total. El precio lo pone la ventana (ReglaImportesFactura).</summary>
        public decimal? Importe
        {
            get => _importe;
            set => SetProperty(ref _importe, value);
        }

        /// <summary>Tanto por uno. Lo pone la cabecera de la factura en todas las líneas.</summary>
        internal decimal PorcentajeIrpf
        {
            get => Model.PorcentajeIrpf;
            set
            {
                if (Model.PorcentajeIrpf != value)
                {
                    Model.PorcentajeIrpf = value;
                    OnPropertyChanged(nameof(Total));
                }
            }
        }

        private void PonerCodigo(string actual, string nuevo, Action<string> poner, [System.Runtime.CompilerServices.CallerMemberName] string propiedad = null)
        {
            string codigo = ReglaImputacionCompra.Codigo(nuevo);
            if (ReglaImputacionCompra.Codigo(actual) == codigo)
            {
                return;
            }
            poner(codigo);
            OnPropertyChanged(propiedad);
            if (Codigos.Olvidar(propiedad))
            {
                OnPropertyChanged(nameof(AvisoCodigos));
            }
        }

        private void AlCambiarDeTipo(string tipo)
        {
            NombreCuenta = null;
            AvisoCuenta = null;
            if (EsCuentaContable)
            {
                string escrito = Model.Producto;
                bool eraCuenta = ReglaImputacionCompra.PareceCuenta(escrito);
                // La referencia de un producto no es una cuenta: se quita con su nombre (si ya se había escrito la cuenta, se queda)
                Model.Producto = string.Empty;
                OnPropertyChanged(nameof(Producto));
                if (!eraCuenta && !string.IsNullOrWhiteSpace(escrito))
                {
                    Texto = null;
                    Model.Descuentos = null;
                    Model.Ofertas = null;
                    Model.Grupo = null;
                    Model.Subgrupo = null;
                    Model.QuitarOfertaManual();
                    DescuentoProducto = 0;
                    NotificarCambioDeOferta();
                }
                if (Cantidad == 0)
                {
                    Cantidad = 1; // venía de ser una línea de texto; con 0 unidades la rejilla la esconde
                }
                if (eraCuenta)
                {
                    PonerCuenta(escrito);
                }
            }
        }

        private void PonerCuenta(string escrita)
        {
            string cuenta = ReglaImputacionCompra.Cuenta(escrita) ?? string.Empty;
            bool cambia = cuenta != (Model.Producto?.Trim() ?? string.Empty);
            Model.Producto = cuenta;
            OnPropertyChanged(nameof(Producto));
            if (cambia)
            {
                UltimaCarga = CargarCuenta(cuenta);
            }
        }

        /// <summary>
        /// Busca la cuenta en el plan: si existe, su nombre va al texto (si estaba vacío o era el nombre de la anterior) y su IVA a la línea
        /// (si no tenía); después se completa con la última factura del proveedor. Si no, el aviso; la cuenta escrita se queda.
        /// </summary>
        private async Task CargarCuenta(string cuenta)
        {
            string nombreAnterior = NombreCuenta;
            if (!await ComprobarCuenta() || Producto != cuenta)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(Texto) || Texto.Trim() == ReglaImputacionCompra.Recortar(nombreAnterior))
            {
                Texto = ReglaImputacionCompra.Recortar(NombreCuenta);
            }
            if (string.IsNullOrWhiteSpace(CodigoIvaProducto))
            {
                CodigoIvaProducto = _ivaCuenta;
                IvaPuestoPorLaCuenta = !string.IsNullOrWhiteSpace(CodigoIvaProducto);
            }
            if (Pedido?.AlElegirCuenta != null)
            {
                await Pedido.AlElegirCuenta(this);
            }
        }

        private string _ivaCuenta;
        /// <summary>El IVA de la línea lo ha puesto la cuenta y nadie lo ha tocado: la última factura del proveedor lo puede cambiar.</summary>
        internal bool IvaPuestoPorLaCuenta { get; private set; }

        /// <summary>Lee el nombre de la cuenta o pone el aviso, sin tocar la línea. True si la cuenta vale. Nunca lanza.</summary>
        internal async Task<bool> ComprobarCuenta()
        {
            string cuenta = Producto?.Trim();
            NombreCuenta = null;
            AvisoCuenta = null;
            _ivaCuenta = null;
            if (!EsCuentaContable || string.IsNullOrEmpty(cuenta))
            {
                return false;
            }
            if (!CuentaContableHelper.EsCuentaValida(cuenta))
            {
                AvisoCuenta = TextosImputacionCompra.CuentaMalEscrita(cuenta);
                return false;
            }
            CuentaContableDTO encontrada;
            try
            {
                encontrada = await Servicio.BuscarCuenta(Pedido?.Model?.Empresa, cuenta);
            }
            catch (Exception)
            {
                if (EsCuentaContable && Producto?.Trim() == cuenta)
                {
                    AvisoCuenta = TextosImputacionCompra.CUENTA_SIN_COMPROBAR;
                }
                return false;
            }
            if (!EsCuentaContable || Producto?.Trim() != cuenta)
            {
                return false; // mientras se buscaba se ha escrito otra
            }
            if (string.IsNullOrWhiteSpace(encontrada?.Cuenta))
            {
                AvisoCuenta = CuentaContableBehavior.MENSAJE_CUENTA_NO_ENCONTRADA;
                return false;
            }
            NombreCuenta = encontrada.Nombre?.Trim();
            _ivaCuenta = encontrada.Iva?.Trim();
            return true;
        }

        /// <summary>
        /// Pone lo que propone la última factura del proveedor. Con <paramref name="sobrescribir"/> false (al elegir la cuenta) solo rellena
        /// lo vacío; con true (el botón) cambia también lo que hubiera.
        /// </summary>
        internal void AplicarPropuesta(LineaPropuestaCompra propuesta, bool sobrescribir)
        {
            if (propuesta == null || !EsModificable)
            {
                return;
            }
            string Elegir(string actual, string propuesto) =>
                string.IsNullOrWhiteSpace(propuesto) || (!sobrescribir && !string.IsNullOrWhiteSpace(actual)) ? actual : propuesto;
            Delegacion = Elegir(Delegacion, propuesta.Delegacion);
            FormaVenta = Elegir(FormaVenta, propuesta.FormaVenta);
            Departamento = Elegir(Departamento, propuesta.Departamento);
            CentroCoste = Elegir(CentroCoste, propuesta.CentroCoste);
            if (!string.IsNullOrWhiteSpace(propuesta.CodigoIva) && (sobrescribir || IvaPuestoPorLaCuenta || string.IsNullOrWhiteSpace(CodigoIvaProducto)))
            {
                CodigoIvaProducto = propuesta.CodigoIva;
            }
            // Al elegir la cuenta el texto ya es el nombre de la cuenta: el de la última factura («Cuota 2025») solo si se pide
            if (sobrescribir && !string.IsNullOrWhiteSpace(propuesta.Texto))
            {
                Texto = ReglaImputacionCompra.Recortar(propuesta.Texto);
            }
        }

        private IServicioDialogos _dialogos;
        /// <summary>Nesto#647: para preguntar cuál es si el código de barras es de varios productos (del contenedor si no se da).</summary>
        private IServicioDialogos Dialogos
        {
            get
            {
                if (_dialogos == null)
                {
                    try
                    {
                        _dialogos = Contenedor.Actual?.Resolver<IServicioDialogos>();
                    }
                    catch
                    {
                        // sin selector: un código de varios productos no se carga
                    }
                }
                return _dialogos;
            }
        }

        /// <summary>La última carga del producto lanzada por la casilla (para esperarla en las pruebas).</summary>
        internal Task UltimaCarga { get; private set; } = Task.CompletedTask;

        private async Task CargarProducto(string value)
        {
            if (Model.TipoLinea == Constantes.LineasPedido.TiposLinea.PRODUCTO)
            {
                var lineaProducto = await Servicio.LeerProducto(Pedido.Model.Empresa, Producto, Pedido.Model.Proveedor, Pedido.Model.CodigoIvaProveedor);
                if (lineaProducto == null)
                {
                    // Nesto#647 (Carlos 26/11/26): lo tecleado o leído no es una referencia: si es un código de barras, su producto;
                    // si es de varios, se pregunta cuál (el núcleo común); cancelar = la línea se queda como estaba
                    string elegido = await ElectorProductoCodigoBarras.ReferenciaDeLoTecleadoAsync(Dialogos, value,
                        codigo => Servicio.BuscarProductosPorCodigoBarras(Pedido.Model.Empresa, codigo));
                    if (!string.IsNullOrWhiteSpace(elegido) && !string.Equals(elegido.Trim(), value?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        Producto = elegido.Trim();
                        await UltimaCarga;
                    }
                    return;
                }
                lineaProducto.Id = -2; // para diferenciar de las que crean en la API que son -1
                var posicion = (Pedido.Model.Lineas as List<LineaPedidoCompraDTO>).IndexOf(Model);
                Model = lineaProducto;
                (Pedido.Model.Lineas as List<LineaPedidoCompraDTO>)[posicion] = Model;
                OnPropertyChanged(string.Empty);
            }
        }

        public string Texto
        {
            get => Model.Texto;
            set
            {
                Model.Texto = value;
                OnPropertyChanged(nameof(Texto));
            }
        }
        public DateTime FechaRecepcion
        {
            get => Model.FechaRecepcion;
            set
            {
                Model.FechaRecepcion = value;
                OnPropertyChanged(nameof(FechaRecepcion));
                if (Pedido != null)
                {
                    Pedido.UltimaFechaRecepcion= value;
                }
            }
        }
        public int Cantidad
        {
            get => Model.Cantidad;
            set
            {
                Model.Cantidad = value;
                OnPropertyChanged(nameof(Cantidad));
                OnPropertyChanged(nameof(CantidadCobrada));
                OnPropertyChanged(nameof(CantidadRegalo));
                OnPropertyChanged(nameof(PrecioUnitario));
                OnPropertyChanged(nameof(DescuentoProducto));
                OnPropertyChanged(nameof(SumaDescuentos));
                OnPropertyChanged(nameof(Bruto));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        private int _cantidadOriginal;
        public int CantidadOriginal
        {
            get => _cantidadOriginal;
        }
        public string CodigoIvaProducto
        {
            get => Model.CodigoIvaProducto?.Trim();
            set
            {
                // Vacío (el desplegable sin nada elegido) o un código que no es de este proveedor: se queda como estaba
                var parametroIva = string.IsNullOrWhiteSpace(value) ? null
                    : Pedido?.Model?.ParametrosIva?.FirstOrDefault(p => string.Equals(p.CodigoIvaProducto?.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase));
                if (parametroIva == null)
                {
                    OnPropertyChanged(nameof(CodigoIvaProducto));
                    return;
                }
                IvaPuestoPorLaCuenta = false;
                Model.CodigoIvaProducto = parametroIva.CodigoIvaProducto;
                Model.PorcentajeIva = parametroIva.PorcentajeIvaProducto;
                OnPropertyChanged(nameof(CodigoIvaProducto));
                OnPropertyChanged(nameof(PorcentajeIva));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }

        public decimal PrecioUnitario
        {
            get => Model.PrecioUnitario;
            set
            {
                Model.PrecioUnitario = value;
                OnPropertyChanged(nameof(PrecioUnitario));
                OnPropertyChanged(nameof(Bruto));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        public decimal DescuentoLinea
        {
            get => Model.DescuentoLinea;
            set
            {
                Model.DescuentoLinea = value;
                OnPropertyChanged(nameof(DescuentoLinea));
                OnPropertyChanged(nameof(SumaDescuentos));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        public decimal DescuentoProveedor
        {
            get => Model.DescuentoProveedor;
            set
            {
                Model.DescuentoProveedor = value;
                OnPropertyChanged(nameof(DescuentoProveedor));
                OnPropertyChanged(nameof(SumaDescuentos));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        public decimal DescuentoProducto
        {
            get => Model.DescuentoProducto;
            set
            {
                Model.DescuentoProducto = value;
                OnPropertyChanged(nameof(DescuentoProducto));
                OnPropertyChanged(nameof(SumaDescuentos));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        /*
        public List<DescuentoCantidadCompra> Descuentos
        {
            get => Model.Descuentos;
            set
            {
                Model.Descuentos = value;
                OnPropertyChanged(nameof(Descuentos));
            }
        }

        public List<OfertaCompra> Ofertas
        {
            get => Model.Ofertas;
            set
            {
                Model.Ofertas = value;
                OnPropertyChanged(nameof(Ofertas));
            }
        }
        */

        public bool AplicarDescuento
        {
            get => Model.AplicarDescuento;
            set
            {
                Model.AplicarDescuento = value;
                OnPropertyChanged(nameof(AplicarDescuento));
                OnPropertyChanged(nameof(SumaDescuentos));
                OnPropertyChanged(nameof(ImporteDescuento));
                OnPropertyChanged(nameof(BaseImponible));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }
        public decimal PorcentajeIva
        {
            get => Model.PorcentajeIva;
            set
            {
                Model.PorcentajeIva = value;
                OnPropertyChanged(nameof(PorcentajeIva));
                OnPropertyChanged(nameof(ImporteIva));
                OnPropertyChanged(nameof(Total));
            }
        }


        public decimal Bruto { get => Model.Bruto; }
        public decimal SumaDescuentos { get => Model.SumaDescuentos; }
        public decimal ImporteDescuento { get => Model.ImporteDescuento; }
        public decimal BaseImponible { get => Model.BaseImponible; }
        public decimal ImporteIva { get => Model.ImporteIva; }
        public decimal Total { get => Model.Total; }
        // Nesto#403: editables para reflejar ofertas puntuales del proveedor solo para este
        // pedido (sin pasar por OfertasProveedores). La coherencia Cobradas + Regalo = Cantidad
        // la garantiza el modelo; vaciar cualquiera de los dos vuelve al automático de la tabla.
        public int? CantidadCobrada
        {
            get => Model.CantidadCobrada;
            set
            {
                Model.PonerCobradasManual(value);
                NotificarCambioDeOferta();
            }
        }
        public int? CantidadRegalo
        {
            get => Model.CantidadRegalo;
            set
            {
                Model.PonerRegaloManual(value);
                NotificarCambioDeOferta();
            }
        }

        private void NotificarCambioDeOferta()
        {
            OnPropertyChanged(nameof(CantidadCobrada));
            OnPropertyChanged(nameof(CantidadRegalo));
            OnPropertyChanged(nameof(Bruto));
            OnPropertyChanged(nameof(ImporteDescuento));
            OnPropertyChanged(nameof(BaseImponible));
            OnPropertyChanged(nameof(ImporteIva));
            OnPropertyChanged(nameof(Total));
        }
    }
}

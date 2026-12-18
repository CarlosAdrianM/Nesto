using CommunityToolkit.Mvvm.ComponentModel;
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
                Model.TipoLinea = value;
                OnPropertyChanged(nameof(TipoLinea));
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

            }
        }
        public string Producto
        {
            get => Model.Producto;
            set
            {
                Model.Producto = value;
                OnPropertyChanged(nameof(Producto));
                UltimaCarga = CargarProducto(value);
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
            get => Model.CodigoIvaProducto;
            set
            {
                var parametroIva = Pedido.Model.ParametrosIva.Single(p => p.CodigoIvaProducto.ToLower() == value.ToLower());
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
